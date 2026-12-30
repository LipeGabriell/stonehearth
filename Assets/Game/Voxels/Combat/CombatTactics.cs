using System.Runtime.InteropServices;
using Hearth.Voxels;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace Hearth.Fighting
{
    /// <summary>O papel de quem luta (BASE-5, 3.16): sai do que ele leva e de como está, e não do nome do ofício.</summary>
    public enum FightRole : byte { None, Front, Attack, Ranged, Support }

    /// <summary>Os chamados. Cada um muda o que outro faz; o balão só mostra.</summary>
    public enum FightCall : byte { None, Swap, Watch, Here, Hurt, FallBack }

    public enum FightMove : byte
    {
        /// <summary>Cada um por si: o mais perto, pelo lado em que está.</summary>
        Free,
        /// <summary>Encosta no alvo pelo lado que lhe cabe.</summary>
        Engage,
        /// <summary>Atira de um lugar com a linha livre.</summary>
        Shoot,
        /// <summary>Espera, perto, a linha de frente segurar o inimigo.</summary>
        Wait,
        /// <summary>Atrás de todos: o apoio, e o ferido que foi até ele.</summary>
        Behind,
        /// <summary>Junta-se aos seus antes de avançar.</summary>
        Gather,
        /// <summary>Levou um golpe e se assustou: uns passos para trás, até se refazer.</summary>
        Flinch,
        /// <summary>O grupo inteiro volta.</summary>
        Leave,
    }

    /// <summary>Os números da coordenação. São de teste.</summary>
    public static class TacticsRules
    {
        /// <summary>A luta em grupo ligada: papéis, troca, chamados e esquadrões (entrega B). Desligada, cada um luta como antes, e as telas dos esquadrões não aparecem.</summary>
        public static bool On = true;

        /// <summary>Quanto o nível e o entrosamento pesam na coordenação de uma pessoa (de 0 a 1).</summary>
        public const float LevelShare = 0.65f, BondShare = 0.35f;
        /// <summary>A partir de tanta coordenação ele respeita o papel; abaixo, luta por conta própria.</summary>
        public const float Together = 0.3f;
        /// <summary>Entra na luta quem tem inimigo a até tantos blocos.</summary>
        public const float InFight = 22f;
        /// <summary>A vida em que a linha de frente pede troca, em que se sai da luta, e em que se volta.</summary>
        public const float SwapAt = 0.6f, OutAt = 0.3f, BackAt = 0.6f;
        /// <summary>Um chamado se ouve a até tantos blocos.</summary>
        public const float CallReach = 8f;
        /// <summary>No máximo tantos chamados por vez no mesmo grupo, e quanto um dura; a mesma pessoa espera tanto para chamar de novo.</summary>
        public const int CallsAtOnce = 2;
        public const float CallLasts = 1.6f, CallAgain = 4f;
        /// <summary>Quem não tem coordenação nenhuma demora tantos segundos a atender um chamado.</summary>
        public const float SlowestAnswer = 1.6f;
        /// <summary>O ataque espera a frente chegar por no máximo tantos segundos, a tantos blocos.</summary>
        public const float WaitMost = 3f, WaitAt = 4.2f;
        /// <summary>Junta-se quem está mais espalhado que isto, com o inimigo mais longe que isto, por no máximo tantos segundos.</summary>
        public const float SpreadMost = 5f, GatherFrom = 13f, GatherMost = 10f;
        /// <summary>Quem atira não deixa inimigo chegar a menos que isto; o apoio, a menos que isto.</summary>
        public const float ShooterKeeps = 4.9f, SupportKeeps = 8.5f;
        /// <summary>Um aliado a tanto da linha de tiro está na frente dela.</summary>
        public const float LineWidth = 0.75f;
        /// <summary>Mais desta parte do grupo ferida: todos voltam.</summary>
        public const float LeaveShare = 0.5f, LeaveHealth = 0.35f;
        /// <summary>O apoio devolve esta parte da vida por segundo a quem está ao lado dele, fora da luta, até tanto.</summary>
        public const float CarePerSecond = 0.06f, CareReach = 2.4f, CareUpTo = 0.7f;
        /// <summary>De um atirador a outro.</summary>
        public const float ShootersApart = 2.4f;
        /// <summary>Quanto mais perto o inimigo "vê" quem está na linha de frente (blocos, com toda a coordenação).</summary>
        public const float Threat = 0.6f;

        static readonly float[] s_looks = { 2.4f, 1f, 0.4f, 0.15f, 0f };
        /// <summary>Quanto demora a achar outro alvo depois que o dele cai, por nível (regra do jogo, e não atraso de conta). Com inimigo em cima, ninguém demora.</summary>
        public static float Look(int level) => s_looks[math.clamp(level, 0, 4)];
        static readonly float[] s_flinch = { 0.7f, 0.4f, 0.1f, 0f, 0f }, s_flinchFor = { 2.4f, 1.6f, 0.8f, 0f, 0f };
        /// <summary>Ao perder mais um quarto da vida, a chance de largar a luta por um instante, e por quantos segundos, por nível.</summary>
        public static float FlinchChance(int level) => s_flinch[math.clamp(level, 0, 4)];
        public static float FlinchFor(int level) => s_flinchFor[math.clamp(level, 0, 4)];
        /// <summary>Quanto se anda por segundo na luta, para saber se ainda se chega a tempo.</summary>
        public const float Pace = 3.4f;

        /// <summary>A partir de tanta coordenação, quem segura o inimigo se cobre com o escudo o tempo todo; antes disso, só ferido.</summary>
        public const float Covers = 0.6f;

        public static float Skill(int level, float bond) => LevelShare * math.saturate(level / 4f) + BondShare * math.saturate(bond / 100f);
    }

    /// <summary>Os números da coordenação que a medida varre (os outros estão em TacticsRules).</summary>
    public struct TacticsTuning
    {
        /// <summary>Quantos lutam de perto para cada alvo do grupo.</summary>
        public float PerTarget;
        /// <summary>O ataque espera a frente chegar por no máximo tantos segundos.</summary>
        public float WaitMost;
        /// <summary>Quantos blocos o alvo do grupo "vale", e o que a frente já segura: anda-se até tanto a mais por ele.</summary>
        public float Pull, HeldPull;
        /// <summary>A vida em que a frente pede troca, em que se sai da luta e em que se volta.</summary>
        public float SwapAt, OutAt, BackAt;
        /// <summary>A partir de tanta coordenação, quem segura o inimigo se cobre com o escudo o tempo todo.</summary>
        public float Covers;
        /// <summary>Quantos blocos a mais se anda para não ser mais um em cima do mesmo inimigo pequeno.</summary>
        public float Spreads;
        /// <summary>1: encostado num inimigo, o experiente não o larga até cair.</summary>
        public float Sticks;
        /// <summary>1: todo experiente que apanha se cobre com o escudo, e não só a linha de frente.</summary>
        public float CoverAll;
        /// <summary>1: o experiente não vai em quem os outros já derrubam antes de ele chegar.</summary>
        public float Foresees;
        /// <summary>Os lados e as costas só contra um grande (0), ou contra todos (1).</summary>
        public float FlankSmall;

        public static TacticsTuning Default => new TacticsTuning { PerTarget = 2f, WaitMost = TacticsRules.WaitMost, Foresees = 1f, Sticks = 1f, Spreads = 1.5f, CoverAll = 1f, FlankSmall = 0f, Pull = 1f, HeldPull = 1f, SwapAt = TacticsRules.SwapAt, OutAt = TacticsRules.OutAt, BackAt = TacticsRules.BackAt, Covers = TacticsRules.Covers };
    }

    /// <summary>Um dos nossos, como a tática o vê.</summary>
    public struct Soldier
    {
        public int Id;
        /// <summary>O esquadrão (0: nenhum; luta com quem estiver por perto).</summary>
        public int Squad;
        public float3 At;
        public BodyShape Shape;
        /// <summary>A vida de agora (0 a 1) e a resistência somada: pontos de vida vezes defesa.</summary>
        public float Health, Tough;
        public float Reach;
        /// <summary>Coordenação (TacticsRules.Skill) e nível.</summary>
        public float Skill;
        public byte Level;
        /// <summary>O papel que o jogador fixou.</summary>
        public FightRole Fixed;
        [MarshalAs(UnmanagedType.U1)] public bool Ranged, Heals, Down;
        /// <summary>Ocupado com outra coisa agora (saindo de uma área, ordem do jogador): não recebe tarefa.</summary>
        [MarshalAs(UnmanagedType.U1)] public bool Busy;
        /// <summary>Quem ele enfrenta agora, e quem o feriu há pouco (0: ninguém).</summary>
        public int Aim, HurtBy;
        /// <summary>Quantos pontos tira por segundo de um inimigo comum.</summary>
        public float Hits;
        /// <summary>Quanto da coragem dele desloca o limite de sair (positivo: aguenta mais).</summary>
        public float Nerve;
    }

    public struct FoeSeen
    {
        public int Id;
        public float3 At;
        public float Heading;
        public BodyShape Shape;
        /// <summary>Pontos de vida que restam, e o alcance de perto.</summary>
        public float Health, Reach;
        [MarshalAs(UnmanagedType.U1)] public bool Big;
    }

    /// <summary>O que cada um faz agora. Fica de um quadro para o outro: ninguém troca de ideia à toa.</summary>
    public struct SoldierMind
    {
        public FightRole Role;
        public FightMove Move;
        public int Foe;
        public float3 Stand;
        /// <summary>O lado do alvo que lhe cabe.</summary>
        public float Side;
        [MarshalAs(UnmanagedType.U1)] public bool HasSide, HasStand;
        /// <summary>Saiu ferido: só volta com a vida refeita.</summary>
        [MarshalAs(UnmanagedType.U1)] public bool Out;
        /// <summary>Acabou de perder o alvo e olha em volta, até quando.</summary>
        [MarshalAs(UnmanagedType.U1)] public bool Looking;
        public double LooksUntil;
        /// <summary>Assume o lugar deste (0: de ninguém), e quando atende.</summary>
        public int Relieves;
        public double AnswersAt, NextStand, NextCall, Blocked, FlinchUntil;
        /// <summary>Quando escolheu o alvo de agora.</summary>
        public double PickedAt;
        /// <summary>Quantos quartos da vida já perdeu nesta luta.</summary>
        public byte Quarters;
        /// <summary>Atende o chamado de quem está sendo atacado: este inimigo, até quando.</summary>
        public int Helps;
        public double HelpsUntil;
    }

    public struct SquadMind
    {
        /// <summary>Quem o grupo ataca agora: um alvo por vez para cada par (ou um só, se é grande), até cair.</summary>
        public FixedList32Bytes<int> Marks;
        public double Since, NearSince, Seen;
        public FixedList64Bytes<double> Calls;
        [MarshalAs(UnmanagedType.U1)] public bool Gathering, Gathered, Leaving;
    }

    public struct CallMade
    {
        public int Who;
        public FightCall Call;
    }

    /// <summary>
    /// A cabeça do grupo: papel, alvo e lugar de cada um, a troca de quem se feriu, e os chamados. Um job só, em
    /// ordem de id, todo quadro: quem luta não espera para decidir. A diferença entre novatos e veteranos está só
    /// aqui e na esquiva; o dano é o mesmo.
    /// </summary>
    [BurstCompile]
    public struct TacticsJob : IJob
    {
        [ReadOnly] public NativeList<Soldier> Us;
        [ReadOnly] public NativeList<FoeSeen> Foes;
        public NativeHashMap<int, SoldierMind> Minds;
        public NativeHashMap<int, SquadMind> Squads;
        public NativeList<CallMade> Calls;
        [ReadOnly] public VoxelReader.JobView Terrain;
        [MarshalAs(UnmanagedType.U1)] public bool Flat;
        public double Now;
        public TacticsTuning Tuning;

        // Só vivem dentro do Execute.
        [Unity.Collections.LowLevel.Unsafe.NativeDisableContainerSafetyRestriction] NativeArray<SoldierMind> _m;
        [Unity.Collections.LowLevel.Unsafe.NativeDisableContainerSafetyRestriction] NativeArray<float> _near;
        [Unity.Collections.LowLevel.Unsafe.NativeDisableContainerSafetyRestriction] NativeArray<int> _nearest;
        [Unity.Collections.LowLevel.Unsafe.NativeDisableContainerSafetyRestriction] NativeArray<float3> _allies;

        public void Execute()
        {
            Calls.Clear();
            int n = Us.Length;
            if (n == 0) return;
            var ground = new CombatGround { Flat = Flat, World = Flat ? default : Terrain.Open() };
            _m = new NativeArray<SoldierMind>(n, Allocator.Temp);
            _near = new NativeArray<float>(n, Allocator.Temp);
            _nearest = new NativeArray<int>(n, Allocator.Temp);
            _allies = new NativeArray<float3>(n, Allocator.Temp);
            for (int i = 0; i < n; i++) _allies[i] = Us[i].Down ? new float3(1e6f) : Us[i].At;
            var done = new NativeHashSet<int>(8, Allocator.Temp);
            for (int i = 0; i < n; i++)
            {
                Minds.TryGetValue(Us[i].Id, out SoldierMind m);
                _m[i] = m;
                _near[i] = float.MaxValue;
                _nearest[i] = -1;
                for (int f = 0; f < Foes.Length; f++)
                {
                    float d = math.distance(Us[i].At, Foes[f].At);
                    if (d < _near[i]) { _near[i] = d; _nearest[i] = f; }
                }
            }
            for (int i = 0; i < n; i++) if (done.Add(Us[i].Squad)) Lead(ref ground, Us[i].Squad);
            Minds.Clear();
            for (int i = 0; i < n; i++) if (_near[i] <= TacticsRules.InFight) Minds.TryAdd(Us[i].Id, _m[i]);
        }

        bool Member(int i, int squad) => Us[i].Squad == squad && _near[i] <= TacticsRules.InFight;
        bool Fit(int i) => !Us[i].Down && !Us[i].Busy;
        int FoeAt(int id) { for (int f = 0; f < Foes.Length; f++) if (Foes[f].Id == id) return f; return -1; }
        int Index(int id) { for (int i = 0; i < Us.Length; i++) if (Us[i].Id == id) return i; return -1; }

        void Lead(ref CombatGround ground, int squad)
        {
            int n = Us.Length, members = 0, standing = 0, hurt = 0;
            float3 centre = default;
            float skill = 0f, nearest = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                if (!Member(i, squad)) continue;
                members++;
                if (Us[i].Down) { hurt++; continue; }
                standing++;
                centre += Us[i].At;
                skill += Us[i].Skill;
                nearest = math.min(nearest, _near[i]);
                if (Us[i].Health < TacticsRules.LeaveHealth) hurt++;
            }
            if (standing == 0) return;
            centre /= standing;
            skill /= standing;
            Squads.TryGetValue(squad, out SquadMind s);
            if (Now - s.Seen > 6.0 || s.Seen > Now + 1.0) s = new SquadMind { Since = Now };
            s.Seen = Now;
            for (int k = s.Calls.Length - 1; k >= 0; k--) if (Now - s.Calls[k] > TacticsRules.CallLasts) s.Calls.RemoveAt(k);
            bool together = skill >= TacticsRules.Together;

            Roles(squad, standing);

            // Todos voltam, a frente por último, quando mais da metade está mal (só grupo que se entende).
            if (!s.Leaving && together && members >= 4 && hurt > members * TacticsRules.LeaveShare)
            {
                s.Leaving = true;
                Call(ref s, Leader(squad), FightCall.FallBack);
            }
            if (s.Leaving && hurt <= members * 0.25f) s.Leaving = false;

            // Antes do primeiro golpe, o grupo que se entende chega junto.
            float spread = 0f;
            for (int i = 0; i < n; i++) if (Member(i, squad) && !Us[i].Down) spread = math.max(spread, math.distance(Us[i].At.xz, centre.xz));
            if (!s.Gathered && together && standing >= 3 && nearest > TacticsRules.GatherFrom && spread > TacticsRules.SpreadMost && Now - s.Since < TacticsRules.GatherMost) s.Gathering = true;
            else { if (s.Gathering || nearest <= TacticsRules.GatherFrom) s.Gathered = true; s.Gathering = false; }
            if (nearest > 9f) s.NearSince = 0; else if (s.NearSince == 0) s.NearSince = Now;

            Mark(squad, centre, together, ref s);
            Listen(squad, ref s);
            Swaps(squad, ref s);

            int flank = 0, front = 0;
            for (int i = 0; i < n; i++)
            {
                if (!Member(i, squad)) continue;
                SoldierMind m = _m[i];
                Soldier me = Us[i];
                m.HasSide = false;
                if (!Fit(i)) { _m[i] = m; continue; }
                if (m.Out && me.Health >= Tuning.BackAt) m.Out = false;
                bool his = me.Skill >= TacticsRules.Together;
                if (his && me.Health < Tuning.OutAt - me.Nerve && !Cornered(i)) m.Out = true;
                if (m.Role == FightRole.Support || (his && m.Out)) { Back(ref ground, i, squad, ref m); _m[i] = m; continue; }
                // O alvo caiu: o menos experiente ainda olha em volta antes de achar outro.
                if (m.Foe != 0 && FoeAt(m.Foe) < 0) { m.Foe = 0; m.LooksUntil = Now + TacticsRules.Look(me.Level); }
                m.Looking = Now < m.LooksUntil && m.LooksUntil < Now + 5.0 && (!his || _near[i] > 3.2f);
                // Mais um quarto da vida perdido: o novato larga a luta por um instante; o veterano nem pisca.
                byte quarters = (byte)math.clamp((int)((1f - me.Health) * 4f), 0, 3);
                if (quarters > m.Quarters && (math.hash(new uint3((uint)me.Id, quarters, (uint)(s.Since * 10.0))) & 0xFF) / 255f < TacticsRules.FlinchChance(me.Level)) m.FlinchUntil = Now + TacticsRules.FlinchFor(me.Level);
                m.Quarters = quarters;
                // Sem formação, dê espaço para procurar o próximo alvo fora do tumulto.
                bool regroup = !his && m.Looking && !me.Ranged && (_near[i] < 3.2f || m.Move == FightMove.Flinch);
                if ((regroup || (Now < m.FlinchUntil && m.FlinchUntil < Now + 5.0)) && _nearest[i] >= 0)
                {
                    float2 back = math.normalizesafe(me.At.xz - Foes[_nearest[i]].At.xz, new float2(0f, 1f));
                    if (m.Move != FightMove.Flinch) m.Stand = Feet(ref ground, me.At + new float3(back.x, 0f, back.y) * 4.5f, me.At);
                    m.Move = FightMove.Flinch;
                    m.HasStand = true;
                    _m[i] = m;
                    continue;
                }
                if (!his)
                {
                    m.Move = FightMove.Free;
                    m.HasStand = false;
                    // Sem um chamado, mudar de alvo também exige tempo para se orientar.
                    if (!m.Looking)
                    {
                        bool helping = m.Helps != 0 && Now < m.HelpsUntil && FoeAt(m.Helps) >= 0;
                        int next = helping ? m.Helps : Alone(i, m.Foe);
                        if (!helping && next != 0 && next != m.Foe && m.Foe != 0)
                        {
                            m.LooksUntil = Now + 0.5f * TacticsRules.Look(me.Level);
                            m.Looking = true;
                        }
                        m.Foe = next;
                    }
                    _m[i] = m;
                    continue;
                }
                if (s.Leaving && (m.Role != FightRole.Front || OthersGone(squad))) { m.Move = FightMove.Leave; m.HasStand = false; _m[i] = m; continue; }
                if (s.Gathering) { m.Move = FightMove.Gather; m.Stand = Gathering(ref ground, i, squad, centre); m.HasStand = true; _m[i] = m; continue; }

                int target = Pick(i, squad, s, ref m);
                if (target < 0) { m.Move = FightMove.Free; m.Foe = 0; _m[i] = m; continue; }
                FoeSeen foe = Foes[target];
                m.Foe = foe.Id;
                float2 ours = math.normalizesafe(Ours(squad, target, centre).xz - foe.At.xz, math.normalizesafe(me.At.xz - foe.At.xz, new float2(0f, 1f)));
                float facing = math.atan2(ours.x, ours.y);
                switch (m.Role)
                {
                    case FightRole.Ranged:
                        Shoot(ref ground, i, squad, target, facing, ref m);
                        break;
                    case FightRole.Front:
                    {
                        // De frente para o inimigo, entre ele e os outros.
                        int k = SameFoe(i, squad, FightRole.Front, foe.Id);
                        m.Move = FightMove.Engage;
                        m.HasSide = foe.Big || Tuning.FlankSmall > 0f;
                        m.Side = facing + (k == 0 ? 0f : (k % 2 == 1 ? 1f : -1f) * 0.9f * ((k + 1) / 2));
                        front++;
                        break;
                    }
                    default:
                    {
                        bool sides = foe.Big || Tuning.FlankSmall > 0f;
                        if (sides && FrontComing(squad, target) && math.distance(me.At, foe.At) < 8f && (s.NearSince == 0 || Now - s.NearSince < Tuning.WaitMost))
                        {
                            m.Move = FightMove.Wait;
                            m.HasStand = true;
                            float a = facing + (flank % 2 == 0 ? 0.6f : -0.6f) * (1 + flank / 2);
                            math.sincos(a, out float sin, out float cos);
                            m.Stand = Feet(ref ground, foe.At + new float3(sin, 0f, cos) * (TacticsRules.WaitAt + foe.Shape.Most), me.At);
                        }
                        else
                        {
                            // Pelos lados e por trás de quem a frente segura.
                            // Pelo lado em que já está, sem dar a volta à toa: só sai da frente dela.
                            int k = SameFoe(i, squad, FightRole.Attack, foe.Id);
                            float2 from = me.At.xz - foe.At.xz;
                            float rel = math.atan2(from.x, from.y) - facing;
                            rel -= math.round(rel / (2f * math.PI)) * 2f * math.PI;
                            float hand = math.abs(rel) < 0.35f ? (k % 2 == 0 ? 1f : -1f) : math.sign(rel);
                            m.Move = FightMove.Engage;
                            m.HasSide = sides; // contra um pequeno, pelo lado em que já está: não se dá a volta à toa
                            m.Side = facing + hand * math.clamp(math.abs(rel), foe.Big ? 1.5f : 1.15f, 2.6f);
                        }
                        flank++;
                        break;
                    }
                }
                _m[i] = m;
            }
            Squads[squad] = s;
        }

        // ------------------------------------------------------------------ papéis

        void Roles(int squad, int standing)
        {
            int melee = 0, foes = 0;
            bool big = false;
            for (int f = 0; f < Foes.Length; f++)
            {
                bool near = false;
                for (int i = 0; i < Us.Length && !near; i++) near = Member(i, squad) && math.distance(Us[i].At, Foes[f].At) <= TacticsRules.InFight;
                if (near) { foes++; big |= Foes[f].Big; }
            }
            for (int i = 0; i < Us.Length; i++)
            {
                if (!Member(i, squad)) continue;
                SoldierMind m = _m[i];
                FightRole natural = Us[i].Heals ? FightRole.Support : Us[i].Ranged ? FightRole.Ranged : FightRole.Attack;
                if (Us[i].Fixed != FightRole.None && !(Us[i].Fixed == FightRole.Ranged && !Us[i].Ranged)) natural = Us[i].Fixed;
                if (natural != FightRole.Attack) m.Role = natural;
                else if (m.Role != FightRole.Front) m.Role = FightRole.Attack;
                if (m.Role == FightRole.Front && natural == FightRole.Attack && (Us[i].Ranged || Us[i].Heals)) m.Role = natural;
                _m[i] = m;
                if (natural is FightRole.Attack or FightRole.Front) melee++;
            }
            // Contra um grande só, de um a três na frente; contra vários, um da frente para cada alvo do grupo.
            int want = melee == 0 ? 0 : foes <= 1 || big ? math.clamp(1 + (melee >= 4 ? 1 : 0) + (melee >= 7 ? 1 : 0), 1, melee) : math.min(Teams(melee), math.max(1, foes));
            int have = 0;
            for (int i = 0; i < Us.Length; i++) if (Member(i, squad) && _m[i].Role == FightRole.Front && Able(i)) have++;
            for (; have < want; have++)
            {
                int best = -1;
                for (int i = 0; i < Us.Length; i++)
                    if (Member(i, squad) && _m[i].Role == FightRole.Attack && Us[i].Fixed == FightRole.None && Able(i) && (best < 0 || Worth(i) > Worth(best))) best = i;
                if (best < 0) break;
                Set(best, FightRole.Front);
            }
            for (; have > want; have--)
            {
                int worst = -1;
                for (int i = 0; i < Us.Length; i++)
                    if (Member(i, squad) && _m[i].Role == FightRole.Front && Us[i].Fixed == FightRole.None && Able(i) && (worst < 0 || Worth(i) < Worth(worst))) worst = i;
                if (worst < 0) break;
                Set(worst, FightRole.Attack);
            }
            // Alguém bem mais resistente que o da frente toma o lugar dele.
            int weak = -1, strong = -1;
            for (int i = 0; i < Us.Length; i++)
            {
                if (!Member(i, squad) || Us[i].Fixed != FightRole.None || !Able(i)) continue;
                if (_m[i].Role == FightRole.Front && (weak < 0 || Worth(i) < Worth(weak))) weak = i;
                if (_m[i].Role == FightRole.Attack && (strong < 0 || Worth(i) > Worth(strong))) strong = i;
            }
            if (weak >= 0 && strong >= 0 && Worth(strong) > Worth(weak) * 1.35f && _m[weak].Relieves == 0) { Set(weak, FightRole.Attack); Set(strong, FightRole.Front); }
        }

        bool Able(int i) => !Us[i].Down && !_m[i].Out;
        float Worth(int i) => Us[i].Tough * (0.35f + 0.65f * Us[i].Health);
        void Set(int i, FightRole r) { SoldierMind m = _m[i]; m.Role = r; _m[i] = m; }

        int Leader(int squad)
        {
            int best = -1;
            for (int i = 0; i < Us.Length; i++) if (Member(i, squad) && !Us[i].Down && (best < 0 || Us[i].Level > Us[best].Level)) best = i;
            return best;
        }

        // ------------------------------------------------------------------ alvos

        /// <summary>Quantos alvos o grupo ataca de uma vez: um para cada dois que lutam de perto.</summary>
        int Teams(int melee) => math.clamp((int)math.ceil(melee / Tuning.PerTarget - 0.01f), 1, 6);

        /// <summary>
        /// Os alvos do grupo: cada um fica marcado até cair, e todos passam juntos ao seguinte. Poucos por vez, e vários
        /// em cima de cada: o inimigo que ninguém enfrenta não fere ninguém, e o que cai depressa fere pouco.
        /// </summary>
        void Mark(int squad, float3 centre, bool together, ref SquadMind s)
        {
            if (!together) { s.Marks.Clear(); return; }
            for (int k = s.Marks.Length - 1; k >= 0; k--)
            {
                int f = FoeAt(s.Marks[k]);
                if (f < 0 || math.distance(Foes[f].At, centre) > TacticsRules.InFight) s.Marks.RemoveAt(k);
            }
            int melee = 0;
            for (int i = 0; i < Us.Length; i++) if (Member(i, squad) && Able(i) && _m[i].Role is FightRole.Front or FightRole.Attack) melee++;
            bool big = false;
            for (int f = 0; f < Foes.Length; f++) big |= Foes[f].Big && math.distance(Foes[f].At, centre) <= TacticsRules.InFight;
            int want = big ? 1 : Teams(math.max(1, melee));
            while (s.Marks.Length > want) s.Marks.RemoveAt(s.Marks.Length - 1);
            while (s.Marks.Length < want)
            {
                int best = -1;
                float least = float.MaxValue;
                for (int f = 0; f < Foes.Length; f++)
                {
                    float d = math.distance(Foes[f].At, centre);
                    if (d > TacticsRules.InFight || Marked(s, Foes[f].Id)) continue;
                    // O mais perto de alguém nosso que esteja sem alvo; o que já nos alcançou, antes.
                    float near = float.MaxValue;
                    for (int i = 0; i < Us.Length; i++) if (Member(i, squad) && Able(i) && !Us[i].Ranged && !Us[i].Heals) near = math.min(near, math.distance(Us[i].At, Foes[f].At) + (Marked(s, _m[i].Foe) ? 3f : 0f));
                    float score = near + 0.25f * d + Foes[f].Health * 0.05f - (Foes[f].Big ? 20f : 0f);
                    if (score < least) { least = score; best = f; }
                }
                if (best < 0) break;
                s.Marks.Add(Foes[best].Id);
            }
        }

        static bool Marked(in SquadMind s, int foe) { for (int k = 0; k < s.Marks.Length; k++) if (s.Marks[k] == foe) return true; return false; }

        /// <summary>Alguém dos nossos já está encostado nele.</summary>
        bool Held(int squad, int foe)
        {
            for (int i = 0; i < Us.Length; i++)
                if (Member(i, squad) && !Us[i].Down && !Us[i].Ranged && !Us[i].Heals && math.distance(Us[i].At, Foes[foe].At) <= Foes[foe].Shape.Most + Us[i].Shape.Front + 0.6f) return true;
            return false;
        }

        /// <summary>Alguém da linha de frente vai nele e ainda não chegou, mas está perto.</summary>
        bool FrontComing(int squad, int foe)
        {
            bool coming = false;
            for (int i = 0; i < Us.Length; i++)
            {
                if (!Member(i, squad) || _m[i].Role != FightRole.Front || !Able(i) || !Fit(i) || _m[i].Foe != Foes[foe].Id) continue;
                float d = math.distance(Us[i].At, Foes[foe].At) - Foes[foe].Shape.Most - Us[i].Shape.Front;
                if (d <= 0.6f) return false; // já segura
                coming |= d < 8f;
            }
            return coming;
        }

        /// <summary>Quantos do mesmo papel, de id menor, já vão nele.</summary>
        int SameFoe(int me, int squad, FightRole role, int foe)
        {
            int n = 0;
            for (int i = 0; i < me; i++) if (Member(i, squad) && Able(i) && _m[i].Role == role && _m[i].Foe == foe) n++;
            return n;
        }

        int Going(int me, int squad, int foe, bool front)
        {
            int n = 0;
            for (int i = 0; i < Us.Length; i++)
                if (i != me && Member(i, squad) && Able(i) && !Us[i].Ranged && _m[i].Foe == foe && (!front || _m[i].Role == FightRole.Front) && _m[i].Role != FightRole.Support) n++;
            return n;
        }

        /// <summary>Quem não se entende com os outros vai no mais perto, e fica nele.</summary>
        int Alone(int i, int now)
        {
            int f = now != 0 ? FoeAt(now) : -1;
            // Sem coordenação o lutador só mantém o alvo se já estiver em contato.
            if (f >= 0 && Touches(i, f)) return now;
            return _nearest[i] >= 0 ? Foes[_nearest[i]].Id : 0;
        }

        int Pick(int i, int squad, in SquadMind s, ref SoldierMind m)
        {
            Soldier me = Us[i];
            if (m.Helps != 0 && Now < m.HelpsUntil && Now >= m.AnswersAt) { int help = FoeAt(m.Helps); if (help >= 0) return help; }
            if (m.Relieves != 0)
            {
                int who = Index(m.Relieves);
                int his = who >= 0 ? FoeAt(_m[who].Foe) : -1;
                if (his >= 0) return his;
                m.Relieves = 0;
            }
            int now = m.Foe != 0 ? FoeAt(m.Foe) : -1;
            bool front = m.Role == FightRole.Front;
            if (m.Role == FightRole.Ranged)
            {
                // Aproveita uma linha desimpedida em vez de atravessar a frente aliada.
                int visible = -1;
                float scoreShot = float.MaxValue;
                for (int k = 0; k < Foes.Length; k++)
                {
                    float dist = math.distance(me.At, Foes[k].At);
                    if (dist > me.Reach - 0.15f || dist < 4f || InTheWay(i, me.At, Foes[k].At, 0.9f + Foes[k].Shape.Most)) continue;
                    float priority = dist - (Marked(s, Foes[k].Id) ? 3f : 0f) - (k == now ? 1f : 0f);
                    if (priority < scoreShot) { scoreShot = priority; visible = k; }
                }
                if (visible >= 0) return visible;
                // Atira no alvo do grupo que alcança andando pouco; senão, no mais perto.
                int shot = -1;
                float close = me.Reach + 4f;
                for (int k = 0; k < s.Marks.Length; k++)
                {
                    int f = FoeAt(s.Marks[k]);
                    if (f < 0) continue;
                    float d = math.distance(Foes[f].At, me.At) - (f == now ? 2.5f : 0f) - (Foes[f].Big ? 8f : 0f);
                    if (d < close) { close = d; shot = f; }
                }
                return shot >= 0 ? shot : _nearest[i];
            }
            // Encostado em alguém, fica nele até cair: largar um inimigo ao alcance é tempo perdido e costas viradas.
            if (Tuning.Sticks > 0f)
            {
                if (now >= 0 && Touches(i, now)) return now;
                int hand = -1;
                float close = float.MaxValue;
                for (int f = 0; f < Foes.Length; f++) if (Touches(i, f) && math.distance(Foes[f].At, me.At) < close) { close = math.distance(Foes[f].At, me.At); hand = f; }
                if (hand >= 0) return hand;
                // A caminho, não muda de ideia a cada passo; só se um outro ficou bem mais perto.
                if (now >= 0 && Now - m.PickedAt < 0.6 && m.PickedAt <= Now && math.distance(Foes[now].At, me.At) < _near[i] + 1.5f) return now;
            }
            // O que está à mão, puxando para os alvos do grupo: a frente segura um cada, e o ataque vai em cima de quem
            // ela já segura. Ninguém atravessa o campo por um alvo melhor.
            int next = -1;
            float lowest = float.MaxValue;
            for (int f = 0; f < Foes.Length; f++)
            {
                float d = math.distance(Foes[f].At, me.At);
                if (d > TacticsRules.InFight) continue;
                int there = Going(i, squad, Foes[f].Id, front);
                if (!front && f != now && Going(i, squad, Foes[f].Id, front: false) >= Room(f)) continue;
                // Cai antes de ele chegar: já vai no seguinte.
                if (Tuning.Foresees > 0f && !Foes[f].Big && Foes[f].Health <= Falling(i, squad, f) * (math.max(0f, d - 1.8f) / TacticsRules.Pace + 0.2f)) continue;
                float score = d - (Marked(s, Foes[f].Id) ? Foes[f].Big ? 14f : Tuning.Pull : 0f) - (f == now ? 2f : 0f) + (Foes[f].Big ? 0f : front ? 2f * there : Tuning.Spreads * Going(i, squad, Foes[f].Id, front: false)) - (!front && Held(squad, f) ? Tuning.HeldPull : 0f);
                if (score < lowest) { lowest = score; next = f; }
            }
            if (next < 0) next = _nearest[i];
            if (next != now) m.PickedAt = Now;
            return next;
        }

        bool Touches(int i, int foe) => math.distance(Us[i].At, Foes[foe].At) <= Foes[foe].Shape.Most + Us[i].Shape.Front + 0.3f;

        /// <summary>Quantos pontos por segundo os outros já tiram dele.</summary>
        float Falling(int me, int squad, int foe)
        {
            float sum = 0f;
            for (int i = 0; i < Us.Length; i++)
                if (i != me && Member(i, squad) && !Us[i].Down && _m[i].Foe == Foes[foe].Id && math.distance(Us[i].At, Foes[foe].At) <= (Us[i].Ranged ? Us[i].Reach : Foes[foe].Shape.Most + Us[i].Shape.Front + 0.6f)) sum += Us[i].Hits;
            return sum;
        }

        /// <summary>Quantos cabem encostados nele.</summary>
        int Room(int foe) => math.clamp((int)math.floor(2f * math.PI * (Foes[foe].Shape.Most + 0.8f) / 2.7f), 3, 8);

        float3 Ours(int squad, int foe, float3 centre)
        {
            float3 sum = default;
            int n = 0;
            for (int i = 0; i < Us.Length; i++)
                if (Member(i, squad) && !Us[i].Down && (_m[i].Role is FightRole.Ranged or FightRole.Support) && math.distance(Us[i].At, Foes[foe].At) < 20f) { sum += Us[i].At; n++; }
            return n > 0 ? sum / n : centre;
        }

        bool Cornered(int i)
        {
            for (int k = 0; k < Us.Length; k++) if (Us[k].Down && math.distance(Us[k].At, Us[i].At) < 2.5f) return true; // defendendo alguém caído
            return false;
        }

        bool OthersGone(int squad)
        {
            for (int i = 0; i < Us.Length; i++) if (Member(i, squad) && Fit(i) && _m[i].Role != FightRole.Front && _near[i] < 6f) return false;
            return true;
        }

        // ------------------------------------------------------------------ chamados

        bool Call(ref SquadMind s, int who, FightCall call)
        {
            if (who < 0 || s.Calls.Length >= TacticsRules.CallsAtOnce) return false;
            SoldierMind m = _m[who];
            if (Now < m.NextCall && m.NextCall < Now + 60.0) return false;
            // O Aprendiz quase não chama.
            uint roll = math.hash(new uint3((uint)Us[who].Id, (uint)call, (uint)(Now * 0.5)));
            if ((roll & 0xFF) / 255f > 0.15f + 0.85f * Us[who].Level / 3f) { m.NextCall = Now + 1.0; _m[who] = m; return false; }
            m.NextCall = Now + TacticsRules.CallAgain;
            _m[who] = m;
            s.Calls.Add(Now);
            Calls.Add(new CallMade { Who = Us[who].Id, Call = call });
            return true;
        }

        double Answer(int who) => Now + TacticsRules.SlowestAnswer * (1f - Us[who].Skill);

        /// <summary>"Aqui!" de quem apanha sem ajuda, e "Ferido!" de quem está ao lado de um caído.</summary>
        void Listen(int squad, ref SquadMind s)
        {
            for (int i = 0; i < Us.Length; i++)
            {
                if (!Member(i, squad) || Us[i].Down) continue;
                if (Us[i].HurtBy != 0 && _m[i].Role != FightRole.Front)
                {
                    int foe = FoeAt(Us[i].HurtBy);
                    if (foe >= 0 && math.distance(Foes[foe].At, Us[i].At) < 4f && !Helped(i, squad, Us[i].HurtBy))
                    {
                        int near = Nearest(i, squad, foe);
                        if (near >= 0 && Call(ref s, i, FightCall.Here)) Send(near, Us[i].HurtBy);
                    }
                }
                for (int k = 0; k < Us.Length; k++)
                {
                    if (!Us[k].Down || !Member(k, squad) || math.distance(Us[k].At, Us[i].At) > 4f) continue;
                    int foe = -1;
                    float d = 6f;
                    for (int f = 0; f < Foes.Length; f++) if (math.distance(Foes[f].At, Us[k].At) < d) { d = math.distance(Foes[f].At, Us[k].At); foe = f; }
                    if (foe < 0 || Helped(k, squad, Foes[foe].Id)) break;
                    int cover = Nearest(k, squad, foe);
                    if (cover >= 0 && Call(ref s, i, FightCall.Hurt)) Send(cover, Foes[foe].Id);
                    break;
                }
            }
        }

        bool Helped(int me, int squad, int foe)
        {
            for (int i = 0; i < Us.Length; i++) if (i != me && Member(i, squad) && Able(i) && !Us[i].Ranged && !Us[i].Heals && (_m[i].Foe == foe || Us[i].Aim == foe || (_m[i].Helps == foe && Now < _m[i].HelpsUntil))) return true;
            return false;
        }

        int Nearest(int me, int squad, int foe)
        {
            int best = -1;
            float d = TacticsRules.CallReach;
            for (int i = 0; i < Us.Length; i++)
            {
                if (i == me || !Member(i, squad) || !Fit(i) || !Able(i) || _m[i].Role is FightRole.Ranged or FightRole.Support || Us[i].Health < Tuning.OutAt) continue;
                float far = math.distance(Us[i].At, Us[me].At);
                if (far < d) { d = far; best = i; }
            }
            return best;
        }

        void Send(int who, int foe)
        {
            SoldierMind m = _m[who];
            m.Helps = foe;
            m.AnswersAt = Answer(who);
            m.HelpsUntil = m.AnswersAt + 6.0;
            _m[who] = m;
        }

        /// <summary>"Troca!": o mais resistente disponível chega primeiro, e só então o ferido sai.</summary>
        void Swaps(int squad, ref SquadMind s)
        {
            for (int i = 0; i < Us.Length; i++)
            {
                if (!Member(i, squad)) continue;
                SoldierMind m = _m[i];
                if (m.Relieves != 0)
                {
                    int hurt = Index(m.Relieves);
                    bool still = hurt >= 0 && !Us[hurt].Down && Us[hurt].Health < Tuning.BackAt && Able(i) && _m[hurt].Role == FightRole.Front;
                    if (!still) { m.Relieves = 0; _m[i] = m; continue; }
                    int foe = FoeAt(_m[hurt].Foe);
                    if (foe >= 0 && Now >= m.AnswersAt && math.distance(Us[i].At, Foes[foe].At) <= Foes[foe].Shape.Most + Us[i].Shape.Front + 0.7f)
                    {
                        // Chegou: assume, e o ferido sai coberto.
                        m.Role = FightRole.Front;
                        m.Foe = Foes[foe].Id;
                        m.Relieves = 0;
                        _m[i] = m;
                        SoldierMind h = _m[hurt];
                        h.Role = FightRole.Attack;
                        h.Out = true;
                        _m[hurt] = h;
                    }
                    continue;
                }
                if (m.Role != FightRole.Front || Us[i].Down || Us[i].Skill < TacticsRules.Together || Us[i].Health >= Tuning.SwapAt || Us[i].Fixed == FightRole.Front || Relieved(Us[i].Id)) continue;
                int best = -1;
                for (int k = 0; k < Us.Length; k++)
                    if (k != i && Member(k, squad) && Fit(k) && Able(k) && _m[k].Role == FightRole.Attack && _m[k].Relieves == 0 && Us[k].Skill >= TacticsRules.Together && Us[k].Health > Tuning.SwapAt
                        && math.distance(Us[k].At, Us[i].At) <= 12f && (best < 0 || Worth(k) > Worth(best))) best = k;
                if (best < 0 || !Call(ref s, i, FightCall.Swap)) continue;
                SoldierMind b = _m[best];
                b.Relieves = Us[i].Id;
                b.AnswersAt = Answer(best);
                _m[best] = b;
            }
        }

        bool Relieved(int id) { for (int i = 0; i < _m.Length; i++) if (_m[i].Relieves == id) return true; return false; }

        // ------------------------------------------------------------------ lugares

        static float3 Feet(ref CombatGround ground, float3 want, float3 or)
        {
            if (!ground.Stand((int2)math.floor(want.xz), (int)math.floor(want.y + 0.01f), 3, out int3 feet)) return or;
            return new float3(want.x, feet.y, want.z);
        }

        float3 Gathering(ref CombatGround ground, int i, int squad, float3 centre)
        {
            // Em volta do meio do grupo, cada um no seu lugar.
            int k = 0;
            for (int j = 0; j < i; j++) if (Member(j, squad)) k++;
            float a = k * 2.4f, r = 1.4f * math.sqrt(k + 0.5f);
            math.sincos(a, out float s, out float c);
            return Feet(ref ground, centre + new float3(s, 0f, c) * r, Us[i].At);
        }

        bool Apart(int me, float3 at, float apart)
        {
            for (int i = 0; i < Us.Length; i++)
            {
                if (i == me || Us[i].Down) continue;
                float3 o = _m[i].HasStand && _near[i] <= TacticsRules.InFight ? _m[i].Stand : Us[i].At;
                if (math.distancesq(o.xz, at.xz) < apart * apart) return false;
            }
            return true;
        }

        /// <summary>Um aliado entre os dois, fora os últimos passos junto do alvo.</summary>
        public static bool Blocked(NativeArray<float3> allies, int me, float3 from, float3 to, float beside = 1.6f)
        {
            float2 d = to.xz - from.xz;
            float l = math.length(d);
            if (l < 2f) return false;
            d /= l;
            for (int i = 0; i < allies.Length; i++)
            {
                if (i == me) continue;
                float2 r = allies[i].xz - from.xz;
                float along = math.dot(r, d);
                if (along < 0.6f || along > l - beside || math.abs(allies[i].y - from.y) > 2f) continue;
                if (math.abs(r.x * d.y - r.y * d.x) < TacticsRules.LineWidth) return true;
            }
            return false;
        }

        bool InTheWay(int me, float3 from, float3 to, float beside)
        {
            return Blocked(_allies, me, from, to, beside);
        }

        void Shoot(ref CombatGround ground, int i, int squad, int target, float facing, ref SoldierMind m)
        {
            Soldier me = Us[i];
            FoeSeen foe = Foes[target];
            m.Move = FightMove.Shoot;
            if (_nearest[i] >= 0 && _near[i] < 4.5f)
            {
                float2 away = math.normalizesafe(me.At.xz - Foes[_nearest[i]].At.xz, new float2(1,0));
                m.Stand = Feet(ref ground, me.At + new float3(away.x,0,away.y) * 2.5f, me.At);
                m.HasStand = true;
                m.NextStand = Now;
                return;
            }
            // Contra um alvo grande e visível, não atravesse a linha para ocupar outra vaga.
            if (foe.Big && _near[i] >= TacticsRules.ShooterKeeps && math.distance(me.At, foe.At) < me.Reach - 0.2f
                && !InTheWay(i, me.At, foe.At, 0.9f + foe.Shape.Most) && ground.Sees(me.At, foe.At))
            {
                m.Stand = me.At;
                m.HasStand = true;
                m.Blocked = 0;
                return;
            }
            float d = m.HasStand ? math.distance(m.Stand, foe.At) : float.MaxValue;
            bool line = m.HasStand && !InTheWay(i, me.At, foe.At, 0.9f + foe.Shape.Most);
            if (line || !m.HasStand) m.Blocked = 0; else if (m.Blocked == 0) m.Blocked = Now;
            bool good = m.HasStand && d <= me.Reach - 0.4f && d >= TacticsRules.ShooterKeeps - 0.5f && _near[i] > TacticsRules.ShooterKeeps - 0.4f && (line || Now - m.Blocked < 0.2);
            if (good || (m.HasStand && Now < m.NextStand && m.NextStand < Now + 5.0)) return;
            m.NextStand = Now + 0.2;
            float best = float.MaxValue;
            float3 found = me.At;
            for (int ring = 0; ring < 3; ring++)
            {
                float r = me.Reach - 0.55f - 0.8f * ring;
                if (r < TacticsRules.ShooterKeeps) break;
                for (int k = 0; k < 13; k++)
                {
                    float turn = ((k & 1) == 1 ? 1f : -1f) * ((k + 1) / 2) * 0.26f;
                    math.sincos(facing + turn, out float s, out float c);
                    float3 at = foe.At + new float3(s, 0f, c) * r;
                    if (!ground.Stand((int2)math.floor(at.xz), (int)math.floor(foe.At.y + 0.01f), 4, out int3 feet)) continue;
                    at.y = feet.y;
                    if (!Apart(i, at, TacticsRules.ShootersApart)) continue;
                    float close = float.MaxValue;
                    for (int f = 0; f < Foes.Length; f++) close = math.min(close, math.distance(Foes[f].At, at));
                    if (close < TacticsRules.ShooterKeeps) continue;
                    float score = math.distance(at.xz, me.At.xz) + 1.5f * math.abs(turn) - 1.2f * math.max(0f, at.y - foe.At.y) + ring * 0.8f;
                    if (score >= best || !ground.Sees(at, foe.At) || InTheWay(i, at, foe.At, 0.9f + foe.Shape.Most)) continue;
                    best = score;
                    found = at;
                }
            }
            if (best == float.MaxValue && !m.HasStand) { m.Move = FightMove.Free; return; }
            if (best < float.MaxValue) { m.Stand = found; m.HasStand = true; m.Blocked = 0; }
        }

        /// <summary>Atrás de todos: o apoio junto do mais ferido que saiu, longe de todo inimigo; e o ferido, junto do apoio.</summary>
        void Back(ref CombatGround ground, int i, int squad, ref SoldierMind m)
        {
            Soldier me = Us[i];
            bool support = m.Role == FightRole.Support;
            m.Move = FightMove.Behind;
            m.Foe = 0;
            // Se o inimigo avançou, o primeiro passo é para longe dele, antes de procurar o ferido.
            if (support && _nearest[i] >= 0 && _near[i] < (Foes[_nearest[i]].Big ? TacticsRules.SupportKeeps : me.Skill >= TacticsRules.Together ? 7f : 5.5f))
            {
                float2 retreat = math.normalizesafe(me.At.xz - Foes[_nearest[i]].At.xz, new float2(1, 0));
                float3 safe = Feet(ref ground, me.At + new float3(retreat.x, 0, retreat.y) * 2.5f, me.At);
                if (math.distancesq(safe.xz, me.At.xz) > 0.25f)
                {
                    m.Stand = safe;
                    m.HasStand = true;
                    m.NextStand = Now;
                    return;
                }
            }
            if (m.HasStand && Now < m.NextStand && m.NextStand < Now + 5.0) return;
            m.NextStand = Now + 0.25;
            float3 anchor = me.At;
            int with = -1;
            float score = float.MaxValue;
            for (int k = 0; k < Us.Length; k++)
            {
                if (k == i || !Member(k, squad) || Us[k].Down) continue;
                bool fits = support ? _m[k].Out && Us[k].Health < TacticsRules.CareUpTo : _m[k].Role == FightRole.Support;
                if (!fits) continue;
                float v = support ? Us[k].Health * 20f + math.distance(Us[k].At, me.At) : math.distance(Us[k].At, me.At);
                if (v < score) { score = v; with = k; }
            }
            if (with >= 0) anchor = support ? Us[with].At : _m[with].HasStand ? _m[with].Stand : Us[with].At;
            else if (support)
            {
                // Sem ferido: perto do meio dos seus.
                float3 sum = default;
                int n = 0;
                for (int k = 0; k < Us.Length; k++) if (k != i && Member(k, squad) && !Us[k].Down) { sum += Us[k].At; n++; }
                if (n > 0) anchor = sum / n;
            }
            // Para longe dos inimigos, a partir dali.
            float2 away = default;
            for (int f = 0; f < Foes.Length; f++)
            {
                float2 d = anchor.xz - Foes[f].At.xz;
                float l = math.length(d);
                if (l > 0.1f && l < 24f) away += d / (l * l);
            }
            away = math.normalizesafe(away, new float2(0f, 1f));
            float angle = math.atan2(away.x, away.y);
            float best = float.MaxValue;
            float3 found = me.At;
            bool any = false;
            for (int ring = 0; ring < 5; ring++)
            for (int k = 0; k < 9; k++)
            {
                float turn = ((k & 1) == 1 ? 1f : -1f) * ((k + 1) / 2) * 0.4f, r = (with >= 0 ? 1.7f : 3f) + ring * 2.2f;
                math.sincos(angle + turn, out float s, out float c);
                float3 at = anchor + new float3(s, 0f, c) * r;
                if (!ground.Stand((int2)math.floor(at.xz), (int)math.floor(anchor.y + 0.01f), 3, out int3 feet)) continue;
                at.y = feet.y;
                float close = float.MaxValue;
                for (int f = 0; f < Foes.Length; f++) close = math.min(close, math.distance(Foes[f].At, at) - Foes[f].Reach);
                float missing = math.max(0f, TacticsRules.SupportKeeps - close);
                // Um destino seguro do outro lado da luta ainda expõe o curandeiro na travessia.
                if (support)
                {
                    float2 route = at.xz - me.At.xz;
                    float lengthSq = math.max(1e-5f, math.lengthsq(route));
                    for (int f = 0; f < Foes.Length; f++)
                    {
                        float2 delta = Foes[f].At.xz - me.At.xz;
                        float progress = math.saturate(math.dot(delta, route) / lengthSq);
                        float clearance = math.length(delta - route * progress);
                        missing += 3f * math.max(0f, math.min(6f, math.length(delta)) - clearance);
                    }
                }
                float cost = 6f * missing + 0.6f * r + 0.25f * math.distance(at.xz, me.At.xz) + (Apart(i, at, 1.6f) ? 0f : 4f);
                if (cost < best) { best = cost; found = at; any = true; }
            }
            if (any) { m.Stand = found; m.HasStand = true; }
        }
    }
}
