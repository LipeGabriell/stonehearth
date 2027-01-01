using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels
{
    /// <summary>Os números da lava (H4-6, Parte A).</summary>
    public static class LavaRules
    {
        /// <summary>Unidades numa célula cheia (como a água).</summary>
        public const byte Max = 64;
        /// <summary>A lava só anda de lado com 12 unidades de diferença: anda devagar e deixa camada grossa.</summary>
        public const int MinSideDiff = 12;
        public const float StepsPerSecond = 1f;
        public const int MaxCellsPerStep = 2048;
        /// <summary>Célula com tanto ou menos, sem receber lava nova por CoolDays, vira basalto.</summary>
        public const int ThinAmount = 12;
        public const float CoolDays = 1f;
        /// <summary>Célula cheia que não se mexe por tantos dias cria crosta de basalto por cima.</summary>
        public const float CrustDays = 3f;
        /// <summary>A boca do fundo da cratera: fraca (unidades por passo), só repõe se a célula não está cheia.</summary>
        public const byte CraterVentRate = 4;
        /// <summary>A boca chamada pelo Mago (ou aberta numa erupção): tanto por passo.</summary>
        public const byte OpenVentRate = 8;
        /// <summary>A madeira a até tanto de uma célula de lava pega fogo, arde por BurnSeconds e some.</summary>
        public const int BurnReach = 1;
        public const float BurnSeconds = 10f;
        /// <summary>Quem está numa célula com lava perde tanto da vida por segundo.</summary>
        public const float HurtPerSecond = 0.3f;
        /// <summary>A até tanto de lava (e no interior do vulcão) o lugar é quente.</summary>
        public const int HeatReach = 3;
        /// <summary>Fornalha, forja e forno a até tanto de lava trabalham sem combustível.</summary>
        public const int FuelReach = 2;
        /// <summary>Lava a até tanto de uma casa conta como fogo aceso para o frio.</summary>
        public const int HouseFireReach = 6;
        /// <summary>A cada tanto de lava (segundos) olha o que esfria; e quantas células a varredura vê por passo.</summary>
        public const float CoolLookSeconds = 60f;
        public const int SweepPerStep = 512;
        /// <summary>Uma célula conta como "com lava" para o caminho e o calor com ao menos uma unidade.</summary>
        public const int Present = 1;
    }

    /// <summary>A lava numa célula: quanto (0..64), quando recebeu lava nova e quando mudou pela última vez
    /// (segundos do relógio da lava): o que decide quando ela esfria.</summary>
    public struct LavaCell
    {
        public byte Amount;
        public double Fed;
        public double Moved;
    }

    /// <summary>Uma boca de lava: repõe a célula dela (nunca além de cheia) a tanto por passo. A da cratera
    /// fica sempre aberta (Until &lt; 0); as das encostas só até Until (erupção, Mago).</summary>
    public struct LavaVent
    {
        public int3 Voxel;
        public byte RatePerStep;
        /// <summary>Aberta para sempre (a boca do fundo da cratera).</summary>
        public bool Always;
        /// <summary>Aberta até este momento do relógio da lava (0: adormecida).</summary>
        public double Until;

        public bool Open(double now) => Always || Until > now;
    }

    /// <summary>Uma célula em chamas: madeira que a lava (ou o fogo do Mago, o pote, o sopro) tocou.
    /// Some no fim; o que era fica dito (para o diário e a floresta).</summary>
    public struct LavaBurning
    {
        public int3 Voxel;
        public double Until;
        public ushort Block;
    }

    /// <summary>Um bloco que a lava mudou ou queimou, para a colônia ler (diário, Favor da floresta, a madeira que some).</summary>
    public struct LavaEvent
    {
        public int3 Voxel;
        public ushort Was;
        public LavaEventKind Kind;
    }

    public enum LavaEventKind : byte
    {
        /// <summary>Madeira acabou de queimar (bloco).</summary>
        Burned,
        /// <summary>A lava encontrou água: obsidiana.</summary>
        Obsidian,
        /// <summary>A lava esfriou em basalto (ou caiu no mar).</summary>
        Basalt,
        /// <summary>Crosta por cima de lava parada.</summary>
        Crust,
    }

    /// <summary>Ajustes da simulação da lava (criados com os padrões por LavaSimulationSystem).</summary>
    public struct LavaSettings : IComponentData
    {
        public float StepsPerSecond;
        /// <summary>Acima de zero: exatamente tantos passos por atualização (testes).</summary>
        public int FixedStepsPerUpdate;
        public int MaxCellsPerStep;

        public static LavaSettings Default => new LavaSettings
        {
            StepsPerSecond = LavaRules.StepsPerSecond,
            MaxCellsPerStep = LavaRules.MaxCellsPerStep,
        };
    }

    /// <summary>
    /// O estado da lava, de LavaSimulationSystem. A lava fica num mapa por célula (não num buffer de
    /// subchunk como a água): ela é pouca e rara no mundo, e o mapa continua valendo quando o
    /// subchunk sai da memória (lá ela fica parada como estava).
    /// </summary>
    public struct LavaState : IComponentData
    {
        public NativeHashMap<int3, LavaCell> Cells;
        public NativeParallelHashSet<int3> Active;
        public NativeList<LavaVent> Vents;
        public NativeHashMap<int3, LavaBurning> Burning;
        /// <summary>O que mudou desde que a colônia leu (ela esvazia).</summary>
        public NativeList<LavaEvent> Events;
        /// <summary>Subchunks cuja lava mudou desde o último desenho (o cliente esvazia).</summary>
        public NativeParallelHashSet<int3> Changed;
        /// <summary>Pedidos de lava (ferramentas, testes, o Mago): pôr tanto numa célula.</summary>
        public NativeList<LavaRequest> Requests;
        /// <summary>Gelo e neve que a lava derreteu: viram água assim que o bloco vira ar.</summary>
        public NativeList<int3> Melted;
        public long Step;
        /// <summary>O relógio da lava em segundos (o mundo, quando há colônia; senão, os passos).</summary>
        public double Now;
        /// <summary>A lava gerada do vulcão já foi posta no mapa (um save a traz pronta).</summary>
        public bool Seeded;
        public int SweepCursor;
        public double NextCoolLook;
    }

    public enum LavaRequestKind : byte
    {
        /// <summary>Pôr tanto de lava numa célula (0 tira).</summary>
        Set,
        /// <summary>Toda lava num raio vira basalto (o Mago esfria a lava).</summary>
        Solidify,
        /// <summary>Uma boca adormecida a até Radius repõe até Until (o Mago chama a lava; uma erupção).</summary>
        OpenVent,
        /// <summary>A madeira de uma célula pega fogo (o Mago, o pote incendiário, o sopro do dragão).</summary>
        Ignite,
        /// <summary>Uma boca nova (testes, ferramentas): sempre aberta se Until &lt; 0.</summary>
        AddVent,
    }

    public struct LavaRequest
    {
        public int3 Voxel;
        public byte Amount;
        public LavaRequestKind Kind;
        public int Radius;
        public double Until;
    }

    /// <summary>A lava para quem lê de fora (a colônia, o cliente, os testes).</summary>
    [BurstCompile]
    public static class Lava
    {
        public static bool TryState(EntityManager em, out LavaState state)
        {
            using var q = Lookup.Of<LavaState>(em);
            if (q.IsEmpty) { state = default; return false; }
            state = q.GetSingleton<LavaState>();
            return state.Cells.IsCreated;
        }

        public static byte At(EntityManager em, int3 voxel) =>
            TryState(em, out LavaState s) && s.Cells.TryGetValue(voxel, out LavaCell c) ? c.Amount : (byte)0;

        /// <summary>Pôr lava numa célula (0 tira); a simulação aplica na próxima atualização.</summary>
        public static void Request(EntityManager em, int3 voxel, byte amount)
        {
            if (!TryState(em, out LavaState s)) return;
            s.Requests.Add(new LavaRequest { Voxel = voxel, Amount = (byte)math.min((int)amount, LavaRules.Max) });
        }

        /// <summary>Um pedido de outro tipo (esfriar, chamar uma boca, acender madeira, pôr uma boca).</summary>
        public static void Request(EntityManager em, in LavaRequest request)
        {
            if (!TryState(em, out LavaState s)) return;
            s.Requests.Add(request);
        }

        /// <summary>Há lava a até reach (em cada eixo) de algum ponto da caixa [min, max]?</summary>
        public static bool Near(in NativeHashMap<int3, LavaCell> cells, int3 min, int3 max, int reach) =>
            cells.IsCreated && !cells.IsEmpty && AnyIn(cells, min - reach, max + reach) != 0;

        /// <summary>A procura em si, compilada: perguntada por pessoa e por quadro (o calor, o frio da casa).</summary>
        [BurstCompile(DisableSafetyChecks = true)]
        static int AnyIn(in NativeHashMap<int3, LavaCell> cells, in int3 lo, in int3 hi)
        {
            // Muita célula a olhar e pouca lava: percorre a lava.
            long volume = (long)(hi.x - lo.x + 1) * (hi.y - lo.y + 1) * (hi.z - lo.z + 1);
            if (volume > cells.Count)
            {
                foreach (KVPair<int3, LavaCell> pair in cells)
                {
                    int3 p = pair.Key;
                    if (pair.Value.Amount >= LavaRules.Present && math.all(p >= lo) && math.all(p <= hi)) return 1;
                }
                return 0;
            }
            for (int y = lo.y; y <= hi.y; y++)
            for (int z = lo.z; z <= hi.z; z++)
            for (int x = lo.x; x <= hi.x; x++)
                if (cells.TryGetValue(new int3(x, y, z), out LavaCell c) && c.Amount >= LavaRules.Present) return 1;
            return 0;
        }

        public static bool Near(EntityManager em, int3 at, int reach) =>
            TryState(em, out LavaState s) && Near(s.Cells, at, at, reach);

        public static bool Near(EntityManager em, int3 min, int3 max, int reach) =>
            TryState(em, out LavaState s) && Near(s.Cells, min, max, reach);

        /// <summary>A célula de lava mais perto (a até reach), para o calor e o desenho.</summary>
        public static bool Nearest(EntityManager em, float3 at, int reach, out int3 cell)
        {
            cell = default;
            if (!TryState(em, out LavaState s) || s.Cells.Count == 0) return false;
            int3 c = (int3)math.floor(at);
            float best = float.MaxValue;
            for (int y = -reach; y <= reach; y++)
            for (int z = -reach; z <= reach; z++)
            for (int x = -reach; x <= reach; x++)
            {
                int3 p = c + new int3(x, y, z);
                if (!s.Cells.TryGetValue(p, out LavaCell lc) || lc.Amount < LavaRules.Present) continue;
                float d = math.lengthsq(new float3(x, y, z));
                if (d < best) { best = d; cell = p; }
            }
            return best < float.MaxValue;
        }

        public static long Total(EntityManager em)
        {
            if (!TryState(em, out LavaState s)) return 0;
            long total = 0;
            foreach (KVPair<int3, LavaCell> pair in s.Cells) total += pair.Value.Amount;
            return total;
        }

        /// <summary>Blocos que a lava queima (H4-6: tábua, madeira escura, tora, palha, andaime, escada,
        /// folha, tronco, telhado de tabuinhas, ponte). A madeira ancestral (H4-5) não está aqui.</summary>
        public static bool Burns(ushort block) =>
            block == BlockIds.Planks || block == BlockIds.DarkWood || block == BlockIds.Log || block == BlockIds.Thatch
            || block == BlockIds.Scaffold || block == BlockIds.Ladder || block == BlockIds.OakLeaves || block == BlockIds.PineLeaves
            || block == BlockIds.RoofTiles || block == BlockIds.BridgeDeck || block == BlockIds.BridgePile;

        /// <summary>Lavoura, flor e arbusto somem onde a lava passa (o chão vira terra).</summary>
        public static bool Withers(ushort block) =>
            block == BlockIds.BerryBush || block == BlockIds.Snowflower || block == BlockIds.Mushroom || block == BlockIds.GlowMushroom
            || block == BlockIds.Fruit || block == BlockIds.FruitFlower || block == BlockIds.FruitGreen;

        /// <summary>Chão vivo que vira terra sob a lava.</summary>
        public static bool Scorches(ushort block) =>
            block == BlockIds.Grass || block == BlockIds.GrassDark || block == BlockIds.ColdGrass || block == BlockIds.Farmland || block == BlockIds.Trail;

        /// <summary>Gelo e neve viram água ao tocar a lava.</summary>
        public static bool Melts(ushort block) => block == BlockIds.Ice || block == BlockIds.Snow;
    }
}
