using System.Runtime.InteropServices;
using Hearth.Village;
using Hearth.Voxels;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;

namespace Hearth.Fighting
{
    /// <summary>
    /// A esquiva (BASE-5, 3.15). Não há sorte: quem saiu da área antes de ela cair não é atingido. O que muda com
    /// a experiência é quando percebe, por onde sai, a pressa e quanto demora a voltar. Tempos em segundos da
    /// ficha, um valor por nível, de Aprendiz a Mestre.
    /// </summary>
    public static class DodgeRules
    {
        static readonly float[] s_notices = { 1.5f, 1.2f, 0.9f, 0.6f, 0.4f };
        static readonly float[] s_rush = { 1f, 1.1f, 1.2f, 1.3f, 1.4f };
        static readonly float[] s_back = { 1.5f, 1.2f, 0.8f, 0.4f, 0f };

        /// <summary>Quanto demora a perceber que está numa área marcada.</summary>
        public static float Notices(int level) => s_notices[math.clamp(level, 0, 4)];
        /// <summary>Multiplica o passo enquanto sai.</summary>
        public static float Rush(int level) => s_rush[math.clamp(level, 0, 4)];
        /// <summary>Quanto demora a voltar à luta depois.</summary>
        public static float Back(int level) => s_back[math.clamp(level, 0, 4)];

        /// <summary>Ferido, doente ou exausto percebe mais tarde; quem é rápido, antes.</summary>
        public const float WeakTimes = 1.3f, SwiftTimes = 0.9f;
        /// <summary>A partir deste nível avisa: os aliados a até tantos blocos percebem tantos segundos antes.</summary>
        public const int WarnsFrom = TradeLevels.Specialist;
        public const float WarnReach = 6f, WarnsBy = 0.3f;
        /// <summary>O Especialista e o Mestre andam até tantos blocos a mais para ficar ao alcance do inimigo.</summary>
        public const float ExtraSteps = 3f;
        /// <summary>Saiu com menos que isto de sobra: foi por pouco, e ensina.</summary>
        public const float CloseCall = 0.6f;
        public const int CloseCallExperience = 2;
        /// <summary>O caminho da saída tem no máximo tantas células.</summary>
        public const int MostSteps = 14;
        /// <summary>A partir deste nível não anda para dentro de uma área marcada.</summary>
        public const int KeepsOutFrom = TradeLevels.Experienced;

        /// <summary>Do nível e do estado ao tempo de perceber.</summary>
        public static float ReflexOf(int level, bool weak, bool swift) => Notices(level) * (weak ? WeakTimes : 1f) * (swift ? SwiftTimes : 1f);
    }

    /// <summary>
    /// O gesto da saída, para o desenho. As três poses aprovadas chegam com a arte; o ponto de ligação é
    /// <c>DodgePoses.Apply</c>, no cliente, que por ora deixa a corrida de sempre.
    /// </summary>
    public enum DodgePose : byte { None, SideStep, SideLeap, LowExit }

    /// <summary>Alguém que pode ter de sair do lugar.</summary>
    public struct Dodger
    {
        public int Id;
        public float3 At;
        public byte Level;
        /// <summary>Quanto demora a perceber (já com ferida, doença e pressa).</summary>
        public float Notices;
        /// <summary>Quem ele enfrenta, e de quão longe o alcança (0: ninguém).</summary>
        public float3 Foe;
        public float Reach;
        /// <summary>Ordem de ficar (do jogador): não sai.</summary>
        [MarshalAs(UnmanagedType.U1)] public bool Ordered;
        [MarshalAs(UnmanagedType.U1)] public bool Shield;
    }

    /// <summary>O que cada um sabe do perigo, de um quadro para o outro.</summary>
    public struct DodgeMind
    {
        /// <summary>Quando entrou (ou a marca apareceu), quando reage, quando a área cai.</summary>
        public double Saw, Acts, Lands;
        [MarshalAs(UnmanagedType.U1)] public bool Acted, Warned, Inside;
        /// <summary>Quando saiu (0: ainda não).</summary>
        public double Left;
    }

    public enum DodgeWhat : byte { Runs, Braces, Crouches, Stays, CloseCall, Warns, /* só para a conta da luta: */ Escaped }

    public struct DodgeOrder
    {
        public int Who;
        public DodgeWhat What;
        public double Lands;
        public DodgePose Pose;
        /// <summary>O caminho da saída, célula a célula.</summary>
        public FixedList512Bytes<int3> Path;
    }

    /// <summary>Quem está dentro de uma área marcada percebe, escolhe por onde sai e sai, em ordem de id.</summary>
    [BurstCompile]
    public struct DodgeJob : IJob
    {
        [ReadOnly] public BlobAssetReference<CombatBlob> Db;
        public DangerField Danger;
        [ReadOnly] public NativeArray<Dodger> People;
        /// <summary>Os inimigos no chão (lugar e raio): ninguém sai por dentro deles.</summary>
        [ReadOnly] public NativeArray<float4> Walls;
        public NativeHashMap<int, DodgeMind> Minds;
        public NativeList<DodgeOrder> Orders;
        [ReadOnly] public VoxelReader.JobView Terrain;
        [MarshalAs(UnmanagedType.U1)] public bool Flat;
        public byte Side;
        public double Now;

        public void Execute()
        {
            Orders.Clear();
            var ground = new CombatGround { Flat = Flat, World = Flat ? default : Terrain.Open() };
            ref CombatBlob db = ref Db.Value;
            var inside = new NativeArray<int>(People.Length, Allocator.Temp);
            var taken = new NativeHashSet<int3>(People.Length * 2, Allocator.Temp);
            for (int i = 0; i < People.Length; i++) taken.Add(CombatGround.Feet(People[i].At));
            var walls = new NativeHashSet<int3>(Walls.Length * 9 + 1, Allocator.Temp);
            for (int i = 0; i < Walls.Length; i++)
            {
                int r = (int)math.ceil(Walls[i].w);
                int3 c = CombatGround.Feet(Walls[i].xyz);
                for (int z = -r; z <= r; z++)
                    for (int x = -r; x <= r; x++)
                        if (math.distance(CombatGround.Centre(c + new int3(x, 0, z)).xz, Walls[i].xz) < Walls[i].w)
                            for (int y = -1; y <= 1; y++) walls.Add(c + new int3(x, y, z));
            }
            // Quem entrou numa área começa a contar; quem saiu, respira.
            for (int i = 0; i < People.Length; i++)
            {
                Dodger p = People[i];
                int area = Danger.Inside(p.At, Side, ref db);
                inside[i] = area;
                bool known = Minds.TryGetValue(p.Id, out DodgeMind m);
                if (area < 0)
                {
                    if (!known) continue;
                    if (m.Inside)
                    {
                        // A área que caiu some do campo: quem ainda estava dentro levou o golpe.
                        if (Now >= m.Lands - 1e-6) { Minds.Remove(p.Id); Danger.Release(p.Id); continue; }
                        m.Inside = false; m.Left = Now; Minds[p.Id] = m;
                    }
                    if (Now < m.Lands) continue;
                    if (m.Left < m.Lands) Orders.Add(new DodgeOrder { Who = i, What = DodgeWhat.Escaped });
                    // A área caiu e ele não estava mais lá: por pouco, aprende.
                    if (m.Acted && m.Lands - m.Left < DodgeRules.CloseCall && m.Left < m.Lands) Orders.Add(new DodgeOrder { Who = i, What = DodgeWhat.CloseCall });
                    Minds.Remove(p.Id);
                    Danger.Release(p.Id);
                    continue;
                }
                double lands = Danger.Areas[area].Lands;
                if (!known || (m.Acted && !m.Inside) || Now > m.Lands + 0.05 || m.Saw > Now + 1.0) m = new DodgeMind { Saw = Now, Acts = Now + p.Notices };
                m.Inside = true;
                m.Lands = lands;
                m.Left = 0;
                Minds[p.Id] = m;
            }
            // Quem já percebeu avisa os de perto, uma vez.
            for (int i = 0; i < People.Length; i++)
            {
                Dodger p = People[i];
                if (inside[i] < 0 || p.Level < DodgeRules.WarnsFrom || !Minds.TryGetValue(p.Id, out DodgeMind m) || m.Warned || Now < m.Acts) continue;
                m.Warned = true;
                Minds[p.Id] = m;
                bool heard = false;
                for (int k = 0; k < People.Length; k++)
                {
                    if (k == i || inside[k] < 0 || math.distancesq(People[k].At, p.At) > DodgeRules.WarnReach * DodgeRules.WarnReach || !Minds.TryGetValue(People[k].Id, out DodgeMind o) || o.Acted) continue;
                    o.Acts = math.max(Now, o.Acts - DodgeRules.WarnsBy);
                    Minds[People[k].Id] = o;
                    heard = true;
                }
                if (heard) Orders.Add(new DodgeOrder { Who = i, What = DodgeWhat.Warns });
            }
            for (int i = 0; i < People.Length; i++)
            {
                Dodger p = People[i];
                if (inside[i] < 0 || !Minds.TryGetValue(p.Id, out DodgeMind m) || m.Acted || Now < m.Acts) continue;
                m.Acted = true;
                Minds[p.Id] = m;
                var order = new DodgeOrder { Who = i, Lands = m.Lands };
                if (p.Ordered) { order.What = DodgeWhat.Stays; Orders.Add(order); continue; }
                int3 feet = CombatGround.Feet(p.At);
                taken.Remove(feet);
                DangerAnswer way = Danger.Ask(ref ground, p, Side, Now, ref db, taken, walls, ref order.Path);
                taken.Add(feet);
                order.What = way.HasExit ? DodgeWhat.Runs : p.Shield ? DodgeWhat.Braces : DodgeWhat.Crouches;
                order.Pose = !way.HasExit ? DodgePose.None : way.Steps <= 1.6f ? DodgePose.SideStep : m.Lands - Now < 0.8 ? DodgePose.LowExit : DodgePose.SideLeap;
                Orders.Add(order);
            }
        }
    }
}
