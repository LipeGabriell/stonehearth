using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace Hearth.Voxels
{
    /// <summary>O que a tabela de vizinhanças separa.</summary>
    public enum LandKind : byte
    {
        /// <summary>O bioma Frio.</summary>
        Cold,
        /// <summary>Um pico branco (neve pela altura), seja qual for o bioma embaixo.</summary>
        Snow,
        Desert,
        /// <summary>O cone do vulcão e a cinza em volta.</summary>
        Volcano,
        /// <summary>Lama, poças e ilhotas.</summary>
        Swamp,
        /// <summary>A floresta ancestral.</summary>
        AncientForest,
        /// <summary>O maciço gelado (o contorno dele).</summary>
        Massif,
    }

    /// <summary>O que contradiz a geografia, contado num mundo pronto.</summary>
    public enum Nonsense : byte
    {
        /// <summary>Trechos de rio em que a água sobe.</summary>
        RiverClimbs,
        /// <summary>Rios que começam em terra baixa, sem serra nem lago na nascente.</summary>
        RiverWithoutSource,
        /// <summary>Rios que acabam antes do mar.</summary>
        RiverWithoutMouth,
        /// <summary>Trechos de rio que o cone do vulcão cobre.</summary>
        RiverUnderVolcano,
        /// <summary>Rios que entram no maciço vindos de fora e passam pelo miolo dele.</summary>
        RiverOverMassif,
        /// <summary>Lagos com chão mais baixo na beira (a água correria).</summary>
        LakeOnSlope,
        /// <summary>Parte (%) do contorno do pântano que não é lama nem água: chão alto ou seco demais.</summary>
        SwampNotLow,
        /// <summary>1 se nenhum rio nem lago chega perto do pântano, nem o mar.</summary>
        SwampWithoutWater,
        /// <summary>Parte (%) do deserto a poucos blocos de rio ou lago.</summary>
        DesertByWater,
        /// <summary>Rios que atravessam o deserto da planta, além do primeiro.</summary>
        DesertRivers,
        /// <summary>Colunas brancas onde não faz frio ao nível do mar.</summary>
        HotSnow,
        Count,
    }

    /// <summary>
    /// O mundo faz sentido? A tabela das vizinhanças proibidas, com a distância mínima entre um e outro, e os
    /// medidores da água, do pântano, do deserto e da neve. Só mede: quem gera decide o que fazer com isso.
    /// </summary>
    public static class WorldSense
    {
        /// <summary>Duas terras que não se encostam: a menor distância permitida, em blocos, por tamanho de mundo.</summary>
        public readonly struct Rule
        {
            public readonly LandKind A, B;
            public readonly int Small, Medium, Large;
            public readonly string Name;

            public Rule(LandKind a, LandKind b, int small, int medium, int large, string name)
            {
                A = a; B = b; Small = small; Medium = medium; Large = large; Name = name;
            }

            public int Least(WorldSize size) => size == WorldSize.Small ? Small : size == WorldSize.Medium ? Medium : Large;
        }

        public static readonly Rule[] Rules =
        {
            // A faixa temperada entre o frio e o quente: larga o bastante para se ver andando.
            new Rule(LandKind.Cold, LandKind.Desert, 96, 128, 160, "Frio e deserto"),
            new Rule(LandKind.Snow, LandKind.Desert, 96, 128, 160, "neve e deserto"),
            new Rule(LandKind.Cold, LandKind.Volcano, 96, 128, 160, "Frio e vulcão"),
            new Rule(LandKind.Snow, LandKind.Volcano, 96, 128, 160, "neve e vulcão"),
            new Rule(LandKind.Massif, LandKind.Desert, 160, 220, 280, "maciço gelado e deserto"),
            new Rule(LandKind.Massif, LandKind.Volcano, 200, 280, 360, "maciço gelado e vulcão"),
            // O pântano é baixada temperada e úmida.
            new Rule(LandKind.Swamp, LandKind.Desert, 32, 40, 48, "pântano e deserto"),
            new Rule(LandKind.Swamp, LandKind.Cold, 32, 40, 48, "pântano e Frio"),
            new Rule(LandKind.Swamp, LandKind.Snow, 32, 40, 48, "pântano e neve"),
            new Rule(LandKind.Swamp, LandKind.Volcano, 48, 64, 80, "pântano e cinza"),
            // A floresta ancestral, vale temperado e úmido.
            new Rule(LandKind.AncientForest, LandKind.Desert, 32, 40, 48, "floresta ancestral e deserto"),
            new Rule(LandKind.AncientForest, LandKind.Volcano, 48, 64, 80, "floresta ancestral e cinza"),
            new Rule(LandKind.AncientForest, LandKind.Snow, 32, 40, 48, "floresta ancestral e neve"),
        };

        /// <summary>Quanto de cada absurdo ainda se aceita (o resto da lista: nenhum).</summary>
        public static int Most(Nonsense what) => what switch
        {
            Nonsense.SwampNotLow => 40,
            Nonsense.DesertByWater => 5,
            _ => 0,
        };

        public static string Name(Nonsense what) => what switch
        {
            Nonsense.RiverClimbs => "trechos de rio que sobem",
            Nonsense.RiverWithoutSource => "rios que nascem em terra baixa, sem lago",
            Nonsense.RiverWithoutMouth => "rios sem foz",
            Nonsense.RiverUnderVolcano => "trechos de rio debaixo do vulcão",
            Nonsense.RiverOverMassif => "rios que atravessam o maciço",
            Nonsense.LakeOnSlope => "lagos fora de bacia",
            Nonsense.SwampNotLow => "pântano em chão alto ou seco (%)",
            Nonsense.SwampWithoutWater => "pântano sem rio, lago nem mar por perto",
            Nonsense.DesertByWater => "deserto na beira da água doce (%)",
            Nonsense.DesertRivers => "rios a mais no deserto",
            _ => "colunas de neve em lugar quente",
        };

        public sealed class Report
        {
            public WorldSize Size;
            /// <summary>A menor distância vista de cada regra, em blocos (int.MaxValue: falta um dos dois).</summary>
            public int[] Nearest;
            public int[] Found;

            public bool Breaks(int rule) => Nearest[rule] < Rules[rule].Least(Size);
            public bool Breaks(Nonsense what) => Found[(int)what] > Most(what);

            /// <summary>Tudo o que está fora do lugar, uma linha por item.</summary>
            public List<string> Problems()
            {
                var list = new List<string>();
                for (int i = 0; i < Rules.Length; i++)
                    if (Breaks(i)) list.Add($"{Rules[i].Name}: a {Nearest[i]} blocos (mínimo {Rules[i].Least(Size)})");
                for (int k = 0; k < (int)Nonsense.Count; k++)
                    if (Breaks((Nonsense)k)) list.Add($"{Name((Nonsense)k)}: {Found[k]}");
                return list;
            }
        }

        /// <summary>A grade da medida: uma coluna por célula do mapa.</summary>
        public const int Step = WorldMap.CellSize;

        /// <summary>Mede um mundo pronto (com planta).</summary>
        public static Report Measure(in WorldMap map, float2 seedOffset)
        {
            var ctx = new TerrainContext { SeedOffset = seedOffset, Map = map };
            using NativeArray<TerrainColumn> grid = TerrainPreview.ComputeColumns(ctx, new int2(Step / 2), map.Size, Step, Allocator.TempJob);
            using var nearest = new NativeArray<int>(Rules.Length, Allocator.TempJob);
            using var found = new NativeArray<int>((int)Nonsense.Count, Allocator.TempJob);
            var pairs = new NativeArray<int2>(Rules.Length, Allocator.TempJob);
            for (int i = 0; i < pairs.Length; i++) pairs[i] = new int2((int)Rules[i].A, (int)Rules[i].B);
            TerrainContext withSites = ctx.WithSites(int2.zero, int2.zero, Allocator.TempJob);
            JobHandle near = new NeighbourJob { Map = map, Grid = grid, Pairs = pairs, Nearest = nearest }.Schedule();
            JobHandle water = new SenseJob { Ctx = withSites, Grid = grid, Found = found }.Schedule();
            JobHandle.CombineDependencies(near, water).Complete();
            withSites.Sites.Dispose();
            pairs.Dispose();
            return new Report { Size = WorldSizes.OfVoxels(map.Size * WorldMap.CellSize), Nearest = nearest.ToArray(), Found = found.ToArray() };
        }
    }

    /// <summary>Os números dos medidores (lidos em Burst).</summary>
    public static class SenseRules
    {
        /// <summary>Deserto na beira da água: a menos disto de um rio ou lago.</summary>
        public const int DesertWater = 24;
        /// <summary>O corte do rio no terreno: o chão a menos disto do canal é dele.</summary>
        public const int RiverNotch = 8;
        /// <summary>A água de um pântano: rio, lago ou mar a menos disto do contorno dele.</summary>
        public const int SwampWater = 24;
        /// <summary>O miolo do maciço: esta parte do caminho até a borda.</summary>
        public const float MassifHeart = 0.6f;
        /// <summary>Não faz frio: a temperatura ao nível do mar (0 a 1) acima disto.</summary>
        public const float Warm = 0.45f;
        /// <summary>Uma nascente é de serra acima desta altura.</summary>
        public const float SourceHeight = 18f;
        /// <summary>A nascente de um lago: a água dele a menos disto.</summary>
        public const float SourceLake = 12f;
    }

    /// <summary>A menor distância entre cada par de terras da tabela, na grade: a transformada de distância exata
    /// de uma (duas varreduras) lida nas células da outra.</summary>
    [BurstCompile]
    struct NeighbourJob : IJob
    {
        [ReadOnly] public WorldMap Map;
        [ReadOnly] public NativeArray<TerrainColumn> Grid;
        [ReadOnly] public NativeArray<int2> Pairs;
        public NativeArray<int> Nearest;

        const float None = 1e12f;

        bool Is(int i, LandKind kind)
        {
            TerrainColumn c = Grid[i];
            float2 p = WorldMap.CellCentre(Map.CellOfIndex(i));
            switch (kind)
            {
                case LandKind.Cold: return c.Biome == Biome.Cold && !c.HasWater && c.Volcano == 0;
                case LandKind.Snow: return c.SnowCap;
                case LandKind.Desert: return c.Biome == Biome.Desert && !c.HasWater && c.Volcano == 0;
                case LandKind.Volcano: return c.Volcano != VolcanoShape.None && !c.HasWater;
                case LandKind.Swamp: return c.Swamp != SwampGround.None;
                case LandKind.AncientForest: return Map.Forest.Contains(p) && !c.HasWater;
                default: return Map.Massif.Has && Map.Massif.Shape.Contains(p) && !c.HasWater;
            }
        }

        public void Execute()
        {
            int2 size = Map.Size;
            var far = new NativeArray<float>(Grid.Length, Allocator.Temp);
            var line = new NativeArray<float>(math.cmax(size), Allocator.Temp);
            var made = new NativeArray<float>(math.cmax(size), Allocator.Temp);
            var at = new NativeArray<int>(math.cmax(size), Allocator.Temp);
            var from = new NativeArray<float>(math.cmax(size) + 1, Allocator.Temp);
            int last = -1;
            for (int r = 0; r < Pairs.Length; r++)
            {
                // As regras vêm agrupadas; a distância é tirada da segunda terra, repetida quando dá.
                if (Pairs[r].y != last)
                {
                    last = Pairs[r].y;
                    for (int i = 0; i < far.Length; i++) far[i] = Is(i, (LandKind)last) ? 0f : None;
                    for (int x = 0; x < size.x; x++)
                    {
                        for (int z = 0; z < size.y; z++) line[z] = far[x + z * size.x];
                        Pass(line, size.y, made, at, from);
                        for (int z = 0; z < size.y; z++) far[x + z * size.x] = made[z];
                    }
                    for (int z = 0; z < size.y; z++)
                    {
                        for (int x = 0; x < size.x; x++) line[x] = far[x + z * size.x];
                        Pass(line, size.x, made, at, from);
                        for (int x = 0; x < size.x; x++) far[x + z * size.x] = made[x];
                    }
                }
                float best = None;
                for (int i = 0; i < far.Length; i++)
                    if (far[i] < best && Is(i, (LandKind)Pairs[r].x)) best = far[i];
                Nearest[r] = best >= None ? int.MaxValue : (int)math.round(math.sqrt(best) * WorldMap.CellSize);
            }
        }

        /// <summary>Uma linha da transformada: o envelope de baixo das parábolas (Felzenszwalb).</summary>
        static void Pass(NativeArray<float> f, int n, NativeArray<float> into, NativeArray<int> v, NativeArray<float> z)
        {
            int k = -1;
            for (int q = 0; q < n; q++)
            {
                if (f[q] >= None) continue;
                float s = float.NegativeInfinity;
                while (k >= 0)
                {
                    s = (f[q] + (float)q * q - (f[v[k]] + (float)v[k] * v[k])) / (2f * (q - v[k]));
                    if (s > z[k]) break;
                    k--;
                }
                if (k < 0) s = float.NegativeInfinity;
                k++;
                v[k] = q;
                z[k] = s;
            }
            if (k < 0)
            {
                for (int q = 0; q < n; q++) into[q] = None;
                return;
            }
            z[k + 1] = float.PositiveInfinity;
            int j = 0;
            for (int q = 0; q < n; q++)
            {
                while (z[j + 1] < q) j++;
                into[q] = (float)(q - v[j]) * (q - v[j]) + f[v[j]];
            }
        }
    }

    /// <summary>Os medidores de água, pântano, deserto e neve.</summary>
    [BurstCompile]
    struct SenseJob : IJob
    {
        [ReadOnly] public TerrainContext Ctx;
        [ReadOnly] public NativeArray<TerrainColumn> Grid;
        public NativeArray<int> Found;

        void Add(Nonsense what, int n) => Found[(int)what] += n;

        public void Execute()
        {
            for (int i = 0; i < Found.Length; i++) Found[i] = 0;
            Rivers();
            Lakes();
            SwampGrounds();
            Deserts();
            Snow();
        }

        bool Lake(float2 p, float reach)
        {
            for (int i = 0; i < Ctx.Map.Lakes.Length; i++)
            {
                Lake lake = Ctx.Map.Lakes[i];
                if (math.distance(p, lake.Centre) < TerrainGenerator.LakeReach(lake.Radius) + reach
                    && TerrainGenerator.LakeEdge(p, lake, Ctx.SeedOffset) < reach) return true;
            }
            return false;
        }

        void Rivers()
        {
            int n = Ctx.Map.Height.Length;
            var fed = new NativeArray<bool>(n, Allocator.Temp);
            for (int i = 0; i < n; i++)
            {
                if (!Ctx.Map.IsRiver(i)) continue;
                int d = Ctx.Map.Downstream[i];
                fed[d] = true;
                bool climbs = Ctx.Map.Height[d] > Ctx.Map.Height[i] || Ctx.Map.RiverOut[i] > Ctx.Map.RiverIn[i];
                if (Ctx.Map.IsRiver(d)) climbs |= Ctx.Map.RiverIn[d] > Ctx.Map.RiverOut[i];
                if (climbs) Add(Nonsense.RiverClimbs, 1);
                if (!Ctx.Map.IsRiver(d) && !Ctx.Map.IsSea(d)) Add(Nonsense.RiverWithoutMouth, 1);
                float2 p = WorldMap.CellCentre(Ctx.Map.CellOfIndex(i));
                if (VolcanoShape.ZoneAt(Ctx.Map.Volcano, p) >= VolcanoShape.Cone) Add(Nonsense.RiverUnderVolcano, 1);
            }
            for (int i = 0; i < n; i++)
            {
                if (!Ctx.Map.IsRiver(i) || fed[i]) continue;
                TerrainGenerator.RiverSegment(Ctx.Map, i, Ctx.SeedOffset, out float2 source, out _);
                if (Ctx.Map.Height[i] < SenseRules.SourceHeight && !Lake(source, SenseRules.SourceLake)) Add(Nonsense.RiverWithoutSource, 1);
                if (Ctx.Map.Massif.Has && !Ctx.Map.Massif.Shape.Contains(source) && Through(i, Ctx.Map.Massif.Shape, SenseRules.MassifHeart)) Add(Nonsense.RiverOverMassif, 1);
            }
            fed.Dispose();
        }

        /// <summary>O rio que nasce aqui passa pelo miolo da forma (esta parte do caminho até a borda).</summary>
        bool Through(int river, in PlaceShape shape, float share)
        {
            for (int j = river; j >= 0 && Ctx.Map.IsRiver(j); j = Ctx.Map.Downstream[j])
                if (shape.Far(WorldMap.CellCentre(Ctx.Map.CellOfIndex(j))) < shape.Radius * share) return true;
            return false;
        }

        void Lakes()
        {
            for (int i = 0; i < Ctx.Map.Lakes.Length; i++)
            {
                Lake lake = Ctx.Map.Lakes[i];
                bool spills = false;
                for (int a = 0; a < 24 && !spills; a++)
                {
                    float angle = a * 2f * math.PI / 24f;
                    var way = new float2(math.cos(angle), math.sin(angle));
                    // O primeiro chão seco nesta direção.
                    for (float r = lake.Radius * 0.5f; r < TerrainGenerator.LakeReach(lake.Radius); r += 1f)
                    {
                        int2 p = (int2)math.floor(lake.Centre + way * r);
                        TerrainColumn c = TerrainGenerator.Column(p.x, p.y, Ctx);
                        if (c.HasWater) continue;
                        // Na saída do rio (a cachoeira) o chão é mesmo mais baixo.
                        spills = c.Surface < lake.Level - 1 && Ctx.Map.RiverNear[Ctx.Map.Index(WorldMap.CellOf(p))] >= SenseRules.RiverNotch;
                        break;
                    }
                }
                if (spills) Add(Nonsense.LakeOnSlope, 1);
            }
        }

        void SwampGrounds()
        {
            if (!Ctx.Map.Swamp.Exists) return;
            int all = 0, low = 0;
            bool water = false;
            for (int i = 0; i < Grid.Length; i++)
            {
                float2 p = WorldMap.CellCentre(Ctx.Map.CellOfIndex(i));
                float edge = Ctx.Map.Swamp.Shape.Edge(p);
                if (edge < SenseRules.SwampWater && (Ctx.Map.IsRiver(i) || Ctx.Map.IsSea(i))) water = true;
                if (edge > 0f) continue;
                all++;
                if (Grid[i].Swamp != SwampGround.None || Grid[i].HasWater) low++;
            }
            for (int i = 0; i < Ctx.Map.Lakes.Length && !water; i++)
                water = Ctx.Map.Swamp.Shape.Edge(Ctx.Map.Lakes[i].Centre) < SenseRules.SwampWater + Ctx.Map.Lakes[i].Radius;
            Add(Nonsense.SwampNotLow, all == 0 ? 100 : (all - low) * 100 / all);
            Add(Nonsense.SwampWithoutWater, water ? 0 : 1);
        }

        void Deserts()
        {
            int all = 0, wet = 0;
            for (int i = 0; i < Grid.Length; i++)
            {
                TerrainColumn c = Grid[i];
                if (c.Biome != Biome.Desert || c.HasWater || c.Volcano != 0) continue;
                all++;
                float2 p = WorldMap.CellCentre(Ctx.Map.CellOfIndex(i));
                if (Ctx.Map.RiverNear[i] < SenseRules.DesertWater || Lake(p, SenseRules.DesertWater)) wet++;
            }
            Add(Nonsense.DesertByWater, all == 0 ? 0 : wet * 100 / all);
            if (!WorldPlan.TryFind(Ctx.Map.Plan, PlaceKind.Desert, out PlanPlace desert)) return;
            // Rios que entram nele: uma célula de fora que corre para dentro. Um só pode atravessar.
            int entering = 0;
            for (int i = 0; i < Grid.Length; i++)
            {
                if (!Ctx.Map.IsRiver(i)) continue;
                float2 here = WorldMap.CellCentre(Ctx.Map.CellOfIndex(i)), next = WorldMap.CellCentre(Ctx.Map.CellOfIndex(Ctx.Map.Downstream[i]));
                if (!desert.Shape.Contains(here) && desert.Shape.Contains(next)) entering++;
            }
            Add(Nonsense.DesertRivers, math.max(0, entering - 1));
        }

        void Snow()
        {
            int hot = 0;
            for (int i = 0; i < Grid.Length; i++)
            {
                if (!Grid[i].SnowCap || Ctx.Map.Blocks.Made) continue; // lá a neve só cai onde é Frio
                TerrainGenerator.ClimateAt(WorldMap.CellCentre(Ctx.Map.CellOfIndex(i)), 0, 0f, Ctx, out float temperature, out _, out _);
                if (temperature > SenseRules.Warm) hot++;
            }
            Add(Nonsense.HotSnow, hot);
        }
    }
}
