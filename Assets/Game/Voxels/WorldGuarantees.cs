using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace Hearth.Voxels
{
    /// <summary>O que o jogador quer fazer no mundo: cada objetivo tem de ser possível em todo mundo
    /// (BASE-4, garantias de 22/12).</summary>
    public enum WorldGoal : byte { Base, Swamp, Druid, FireMage, Mountains, Caves, Events }

    /// <summary>Uma coisa que o mundo tem de ter: o índice dela na conta de WorldGuarantees.</summary>
    public enum WorldNeed : byte
    {
        // A base de tudo.
        Cradle, River, Coast, DesertArea, DesertSpot, ColdArea, ColdSpot,
        Coal, Copper, Tin, Iron, Gold, Silver, Clay, Trees, FruitTrees, Bushes, Caverns, Towns, Apart,
        // Pântano.
        Mud, Heart, Roots, Huts, Willows, Pools, SwampFlowers, ToxicFungus, WitchWeed,
        // Floresta ancestral e o Druida.
        AncientTrees, MotherTree, Stones, Spirit, Moonflowers,
        // Vulcão, dragão e Mago de Fogo.
        Volcano, NestTunnel, AltarSpot, IgneousCrystal, Obsidian, BlackIron, Sulfur,
        // Montanhas congeladas.
        Snow, Ice, GlacialCrystal, Snowflowers, BearDen, TrollTable, ShallowSilver, GoatGround,
        // Cavernas profundas e alquimia.
        Ruins, OpenRuins, Crystal, GlowMushrooms, Nests, BlindFish,
        // Eventos mundiais.
        MeteorGround, ClanGround, ClanEdge, SeedGround,
    }

    /// <summary>
    /// As garantias do mundo: a tabela do que todo mundo de jogo tem de ter, por objetivo do jogador,
    /// com o mínimo de cada coisa pelo tamanho, e a conta do que um mapa pronto tem de fato e que se
    /// alcança por terra a partir do berço (com as obras do jogador: escada, rampa, ponte, passadiço).
    /// Quem gera (WorldMap) refaz ou conserta o mundo até <see cref="Missing"/> ficar vazia.
    /// </summary>
    public static class WorldGuarantees
    {
        public struct Line
        {
            public WorldNeed Need;
            public WorldGoal Goal;
            public string Name;
            /// <summary>O mínimo no Pequeno, no Médio e no Grande.</summary>
            public int Small, Medium, Large;

            public int Least(WorldSize size) => size switch { WorldSize.Small => Small, WorldSize.Large => Large, _ => Medium };
        }

        static Line L(WorldNeed need, WorldGoal goal, string name, int small, int medium, int large) =>
            new Line { Need = need, Goal = goal, Name = name, Small = small, Medium = medium, Large = large };
        static Line L(WorldNeed need, WorldGoal goal, string name, int least) => L(need, goal, name, least, least, least);

        /// <summary>A tabela, na ordem de <see cref="WorldNeed"/>. Áreas em colunas (blocos quadrados).</summary>
        public static readonly Line[] Table =
        {
            L(WorldNeed.Cradle, WorldGoal.Base, "berço temperado e seco (% do disco)", 40),
            L(WorldNeed.River, WorldGoal.Base, "rio perto do berço (peixe, barro)", 1),
            L(WorldNeed.Coast, WorldGoal.Base, "costa alcançável (células de praia)", 20),
            L(WorldNeed.DesertArea, WorldGoal.Base, "deserto (área)", 12000, 20000, 30000),
            L(WorldNeed.DesertSpot, WorldGoal.Base, "deserto: lugar para um posto", 1),
            L(WorldNeed.ColdArea, WorldGoal.Base, "bioma Frio (área)", 20000, 30000, 40000),
            L(WorldNeed.ColdSpot, WorldGoal.Base, "bioma Frio: lugar para um posto", 1),
            L(WorldNeed.Coal, WorldGoal.Base, "carvão no berço (blocos)", 200),
            L(WorldNeed.Copper, WorldGoal.Base, "cobre no berço (blocos)", 200),
            L(WorldNeed.Tin, WorldGoal.Base, "estanho no berço (blocos)", 100),
            L(WorldNeed.Iron, WorldGoal.Base, "ferro no berço (blocos)", 200),
            L(WorldNeed.Gold, WorldGoal.Base, "ouro no berço (blocos)", 40),
            L(WorldNeed.Silver, WorldGoal.Base, "prata no berço (blocos)", 40),
            L(WorldNeed.Clay, WorldGoal.Base, "argila no berço (colunas)", 60),
            L(WorldNeed.Trees, WorldGoal.Base, "árvores no berço", 200),
            L(WorldNeed.FruitTrees, WorldGoal.Base, "árvores de fruta no berço", 5),
            L(WorldNeed.Bushes, WorldGoal.Base, "arbustos (frutinhas e ervas) no berço", 20),
            L(WorldNeed.Caverns, WorldGoal.Base, "cavernas comuns com entrada aberta", 3, 5, 8),
            L(WorldNeed.Towns, WorldGoal.Base, "vilas vizinhas em terra alcançável", 3, 5, 7),
            L(WorldNeed.Apart, WorldGoal.Base, "nenhum lugar em cima de outro", 1),

            L(WorldNeed.Mud, WorldGoal.Swamp, "lama e turfa (área)", 6000, 10000, 15000),
            L(WorldNeed.Heart, WorldGoal.Swamp, "coração", 1),
            L(WorldNeed.Roots, WorldGoal.Swamp, "raízes alcançáveis", 3),
            L(WorldNeed.Huts, WorldGoal.Swamp, "beiras da palafita da bruxa", 2),
            L(WorldNeed.Willows, WorldGoal.Swamp, "salgueiros (resina)", 15),
            L(WorldNeed.Pools, WorldGoal.Swamp, "poças (área)", 1000),
            L(WorldNeed.SwampFlowers, WorldGoal.Swamp, "flores-do-brejo", 20),
            L(WorldNeed.ToxicFungus, WorldGoal.Swamp, "fungos tóxicos", 10),
            L(WorldNeed.WitchWeed, WorldGoal.Swamp, "ervas-de-bruxa", 10),

            L(WorldNeed.AncientTrees, WorldGoal.Druid, "árvores ancestrais", 25),
            L(WorldNeed.MotherTree, WorldGoal.Druid, "árvore-mãe em chão firme", 1),
            L(WorldNeed.Stones, WorldGoal.Druid, "pedras de pé no seco", 7),
            L(WorldNeed.Spirit, WorldGoal.Druid, "o lugar do espírito", 1),
            L(WorldNeed.Moonflowers, WorldGoal.Druid, "flores-da-lua", 20),

            L(WorldNeed.Volcano, WorldGoal.FireMage, "vulcão alcançável", 1),
            L(WorldNeed.NestTunnel, WorldGoal.FireMage, "túnel do ninho aberto na encosta", 1),
            L(WorldNeed.AltarSpot, WorldGoal.FireMage, "lugares para o altar junto à lava", 1),
            L(WorldNeed.IgneousCrystal, WorldGoal.FireMage, "cristais ígneos", 8),
            L(WorldNeed.Obsidian, WorldGoal.FireMage, "obsidiana (blocos)", 12),
            L(WorldNeed.BlackIron, WorldGoal.FireMage, "ferro negro (blocos)", 8),
            L(WorldNeed.Sulfur, WorldGoal.FireMage, "enxofre à mostra (blocos)", 12),

            L(WorldNeed.Snow, WorldGoal.Mountains, "neve eterna (área)", 1500),
            L(WorldNeed.Ice, WorldGoal.Mountains, "gelo (blocos da toca)", 12),
            L(WorldNeed.GlacialCrystal, WorldGoal.Mountains, "cristal glacial (blocos)", 4),
            L(WorldNeed.Snowflowers, WorldGoal.Mountains, "flores-da-neve", 10),
            L(WorldNeed.BearDen, WorldGoal.Mountains, "toca (urso-gigante e lobos: pele grossa)", 1),
            L(WorldNeed.TrollTable, WorldGoal.Mountains, "mesa do troll", 1),
            L(WorldNeed.ShallowSilver, WorldGoal.Mountains, "prata rasa (blocos)", 20),
            L(WorldNeed.GoatGround, WorldGoal.Mountains, "chão de cabra-montês e lebre (área)", 6000),

            L(WorldNeed.Ruins, WorldGoal.Caves, "ruínas (uma tábua cada; são 6 tábuas)", 6, 8, 10),
            L(WorldNeed.OpenRuins, WorldGoal.Caves, "ruínas com descida a pé desde a superfície", 6),
            L(WorldNeed.Crystal, WorldGoal.Caves, "cristal (blocos)", 60),
            L(WorldNeed.GlowMushrooms, WorldGoal.Caves, "cogumelos luminosos", 20),
            L(WorldNeed.Nests, WorldGoal.Caves, "ninhos de rastejante (glândula)", 2),
            L(WorldNeed.BlindFish, WorldGoal.Caves, "lagos profundos (peixe cego)", 2),

            L(WorldNeed.MeteorGround, WorldGoal.Events, "chão para as crateras (% do mundo)", 25),
            L(WorldNeed.ClanGround, WorldGoal.Events, "chão para o acampamento do clã (% do anel)", 8),
            L(WorldNeed.ClanEdge, WorldGoal.Events, "borda de terra para o clã entrar (%)", 20),
            L(WorldNeed.SeedGround, WorldGoal.Events, "chão para a semente da corrupção (% do anel)", 15),
        };

        public static readonly WorldGoal[] Goals =
            { WorldGoal.Base, WorldGoal.Swamp, WorldGoal.Druid, WorldGoal.FireMage, WorldGoal.Mountains, WorldGoal.Caves, WorldGoal.Events };

        public static string Name(WorldGoal goal) => goal switch
        {
            WorldGoal.Base => "Base",
            WorldGoal.Swamp => "Pântano",
            WorldGoal.Druid => "Druida",
            WorldGoal.FireMage => "Mago de Fogo e dragão",
            WorldGoal.Mountains => "Montanhas",
            WorldGoal.Caves => "Cavernas profundas e alquimia",
            _ => "Eventos mundiais",
        };

        /// <summary>O que falta a uma conta: as linhas da tabela abaixo do mínimo do tamanho.</summary>
        public static List<Line> Missing(int[] found, WorldSize size)
        {
            var missing = new List<Line>();
            foreach (Line line in Table)
                if (found[(int)line.Need] < line.Least(size)) missing.Add(line);
            return missing;
        }

        /// <summary>O que falta a um mapa, numa linha (o motivo de recusar uma semente).</summary>
        public static string Describe(in WorldMap map, float2 seedOffset)
        {
            var names = new List<string>();
            if (TerrainStyles.UsesNaturalLevels(map.Style) && map.HasPlan)
                foreach (Line line in Missing(Measure(map, seedOffset), WorldSizes.OfVoxels(map.Size * WorldMap.CellSize))) names.Add(line.Name);
            return names.Count > 0 ? "falta " + string.Join(", ", names) : "a planta do mundo não coube";
        }

        /// <summary>A conta de um mapa inteiro (relevo natural, mundo com planta), por WorldNeed.</summary>
        public static int[] Measure(in WorldMap map, float2 seedOffset)
        {
            var ctx = new TerrainContext { SeedOffset = seedOffset, Map = map };
            using var found = new NativeArray<int>(Table.Length, Allocator.TempJob);
            using var reached = new NativeArray<byte>(map.Height.Length, Allocator.TempJob);
            NativeKeyValueArrays<int3, ushort> props = map.DeepProps.GetKeyValueArrays(Allocator.TempJob);
            int2 count = map.Size * WorldMap.CellSize / WorldMeasure.GridStep;
            JobHandle flood = new ReachJob { Height = map.Height, Plan = map.Plan, Size = map.Size, Reached = reached }.Schedule();
            using NativeArray<TerrainColumn> grid = TerrainPreview.ComputeColumns(ctx, new int2(WorldMeasure.GridStep / 2), count, WorldMeasure.GridStep, Allocator.TempJob);
            TerrainContext withSites = ctx.WithSites(int2.zero, int2.zero, Allocator.TempJob);
            new MeasureJob
            {
                Ctx = withSites, Reached = reached, Grid = grid, GridWidth = count.x, PropAt = props.Keys, PropBlock = props.Values, Found = found,
                MiddleRing = WorldPlanRules.Ring(PlaceKind.Swamp, WorldSizes.OfVoxels(map.Size * WorldMap.CellSize)),
            }.Schedule(MeasureJob.Parts, 1, flood).Complete();
            withSites.Sites.Dispose();
            props.Dispose();
            return found.ToArray();
        }
    }

    /// <summary>Os números da conta (lidos em Burst: fora da classe das tabelas gerenciadas).</summary>
    public static class WorldMeasure
    {
        /// <summary>A grade grossa do mundo inteiro.</summary>
        public const int GridStep = 16;
        /// <summary>Um posto cabe onde a coluna e pelo menos tantas das 8 em volta (a 16) são do bioma, secas, sem
        /// rocha nua e a até tantos blocos de altura uma da outra.</summary>
        public const int SpotNeighbours = 7, SpotUneven = 8;
        /// <summary>Colunas do berço olhadas para argila, uma a cada tantas; e células de árvore, uma a cada tantas.</summary>
        public const int ClayStep = 4, TreeStep = 4;
        /// <summary>Minério: uma coluna de veio a cada tantas, até tanto de fundo.</summary>
        public const int OreEvery = 4, OreReach = 64;
        /// <summary>Prata rasa: até tanto de fundo dentro do maciço.</summary>
        public const int ShallowReach = 22;
        /// <summary>O maciço, o pântano e a flor-da-lua, uma coluna a cada tantas.</summary>
        public const int MassifStep = 6, SwampStep = 3, MoonStep = 2;
        /// <summary>As perguntas dos eventos em volta do berço.</summary>
        public const int RingAngles = 72, RingSteps = 6, EdgeSpots = 40;
        public const float MeteorKeepAway = 80f, ClanKeepAway = 120f, ClanDragonMargin = 30f;
        /// <summary>O meio do ninho, onde fica o tesouro (meio lado): lá não cabe o altar.</summary>
        public const int TreasureHalf = 4;
    }

    /// <summary>As células de terra a que se chega do centro do berço sem atravessar o mar (rio, lago e
    /// paredão se vencem com as obras do jogador).</summary>
    [BurstCompile]
    struct ReachJob : IJob
    {
        [ReadOnly] public NativeArray<float> Height;
        [ReadOnly] public NativeArray<PlanPlace> Plan;
        public int2 Size;
        public NativeArray<byte> Reached;

        public void Execute()
        {
            for (int k = 0; k < Plan.Length; k++)
                if (Plan[k].Kind == PlaceKind.Cradle) { Flood(Height, Size, Plan[k].Centre, Reached); return; }
        }

        /// <summary>O ponto, ou uma célula vizinha dele, é terra alcançada.</summary>
        public static bool At(in WorldMap map, NativeArray<byte> reached, float2 p)
        {
            int2 c = WorldMap.CellOf(p);
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int2 n = c + new int2(dx, dz);
                if (map.InBounds(n) && reached[map.Index(n)] != 0) return true;
            }
            return false;
        }

        public static void Flood(NativeArray<float> height, int2 size, float2 from, NativeArray<byte> reached)
        {
            var queue = new NativeList<int>(height.Length / 4, Allocator.Temp);
            int2 start = math.clamp(WorldMap.CellOf(from), 0, size - 1);
            int first = start.x + start.y * size.x;
            if (height[first] >= WorldMap.SeaLevel) { reached[first] = 1; queue.Add(first); }
            for (int head = 0; head < queue.Length; head++)
            {
                int i = queue[head];
                int2 c = new int2(i % size.x, i / size.x);
                for (int d = 0; d < 4; d++)
                {
                    int2 nc = c + (d == 0 ? new int2(1, 0) : d == 1 ? new int2(-1, 0) : d == 2 ? new int2(0, 1) : new int2(0, -1));
                    if (math.any(nc < 0) || math.any(nc >= size)) continue;
                    int j = nc.x + nc.y * size.x;
                    if (reached[j] != 0 || height[j] < WorldMap.SeaLevel) continue;
                    reached[j] = 1;
                    queue.Add(j);
                }
            }
            queue.Dispose();
        }
    }

    /// <summary>A conta das garantias, uma parte por índice (cada uma escreve só as suas linhas).</summary>
    [BurstCompile]
    struct MeasureJob : IJobParallelFor
    {
        public const int Parts = 10;

        [ReadOnly] public TerrainContext Ctx;
        [ReadOnly] public NativeArray<byte> Reached;
        [ReadOnly] public NativeArray<TerrainColumn> Grid;
        public int GridWidth;
        /// <summary>O anel do meio da planta (onde caem o clã e a semente da corrupção).</summary>
        public float2 MiddleRing;
        [ReadOnly] public NativeArray<int3> PropAt;
        [ReadOnly] public NativeArray<ushort> PropBlock;
        [NativeDisableParallelForRestriction, WriteOnly] public NativeArray<int> Found;

        void Set(WorldNeed need, int value) => Found[(int)need] = value;

        bool Reach(float2 p) => ReachJob.At(Ctx.Map, Reached, p);

        TerrainColumn Col(int2 p) => TerrainGenerator.Column(p.x, p.y, Ctx);

        bool Place(PlaceKind kind, out PlanPlace place)
        {
            for (int i = 0; i < Ctx.Map.Plan.Length; i++)
                if (Ctx.Map.Plan[i].Kind == kind) { place = Ctx.Map.Plan[i]; return true; }
            place = default;
            return false;
        }

        public void Execute(int part)
        {
            switch (part)
            {
                case 0: Biomes(); break;
                case 1: CradleGround(); break;
                case 2: CradleWoods(); break;
                case 3: Ores(); break;
                case 4: Places(); break;
                case 5: SwampPart(); break;
                case 6: ForestPart(); break;
                case 7: VolcanoPart(); break;
                case 8: MassifPart(); break;
                default: CavesPart(); break;
            }
        }

        // ------------------------------------------------------------------ base

        /// <summary>Deserto e Frio, na grade grossa: a área alcançável e um lugar onde cabe um posto (o do
        /// deserto fora do território do dragão). E a costa.</summary>
        void Biomes()
        {
            int area = WorldMeasure.GridStep * WorldMeasure.GridStep;
            int height = Grid.Length / GridWidth;
            int desert = 0, cold = 0, desertSpot = 0, coldSpot = 0;
            bool volcano = Place(PlaceKind.Volcano, out PlanPlace v);
            for (int z = 0; z < height; z++)
            for (int x = 0; x < GridWidth; x++)
            {
                TerrainColumn c = Grid[x + z * GridWidth];
                if (c.Biome == Biome.Temperate || c.HasWater || c.Volcano != 0) continue;
                float2 p = (new float2(x, z) + 0.5f) * WorldMeasure.GridStep;
                if (!Reach(p)) continue;
                if (c.Biome == Biome.Desert) desert++; else cold++;
                if (c.Rocky || x == 0 || z == 0 || x == GridWidth - 1 || z == height - 1) continue;
                if (c.Biome == Biome.Desert && volcano && math.distance(p, v.Centre) < v.Territory) continue;
                int same = 0;
                for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    TerrainColumn n = Grid[x + dx + (z + dz) * GridWidth];
                    if ((dx != 0 || dz != 0) && n.Biome == c.Biome && !n.HasWater && !n.Rocky && math.abs(n.Surface - c.Surface) <= WorldMeasure.SpotUneven) same++;
                }
                if (same < WorldMeasure.SpotNeighbours) continue;
                if (c.Biome == Biome.Desert) desertSpot++; else coldSpot++;
            }
            Set(WorldNeed.DesertArea, desert * area);
            Set(WorldNeed.DesertSpot, desertSpot);
            Set(WorldNeed.ColdArea, cold * area);
            Set(WorldNeed.ColdSpot, coldSpot);

            int coast = 0;
            for (int i = 0; i < Reached.Length; i++)
            {
                if (Reached[i] == 0) continue;
                int2 c = Ctx.Map.CellOfIndex(i);
                bool sea = false;
                for (int d = 0; d < 4 && !sea; d++)
                {
                    int2 n = c + (d == 0 ? new int2(1, 0) : d == 1 ? new int2(-1, 0) : d == 2 ? new int2(0, 1) : new int2(0, -1));
                    sea = Ctx.Map.InBounds(n) && Ctx.Map.IsSea(Ctx.Map.Index(n));
                }
                if (sea) coast++;
            }
            Set(WorldNeed.Coast, coast);
        }

        /// <summary>O berço seco e temperado, a argila das margens e o rio.</summary>
        void CradleGround()
        {
            if (!Place(PlaceKind.Cradle, out PlanPlace cradle)) return;
            int total = 0, good = 0, clay = 0;
            for (float z = -cradle.Shape.Reach; z <= cradle.Shape.Reach; z += WorldMeasure.ClayStep)
            for (float x = -cradle.Shape.Reach; x <= cradle.Shape.Reach; x += WorldMeasure.ClayStep)
            {
                float2 p = cradle.Centre + new float2(x, z);
                if (!cradle.Shape.Contains(p)) continue;
                TerrainColumn c = Col((int2)math.floor(p));
                total++;
                if (c.Clay && !c.Rocky) clay++;
                if (c.Biome == Biome.Temperate && !c.HasWater && !c.Rocky && Reach(p)) good++;
            }
            Set(WorldNeed.Cradle, total == 0 ? 0 : good * 100 / total);
            Set(WorldNeed.Clay, clay * WorldMeasure.ClayStep * WorldMeasure.ClayStep);
            bool river = false;
            for (int i = 0; i < Reached.Length && !river; i++)
                river = Ctx.Map.IsRiver(i) && math.distance(WorldMap.CellCentre(Ctx.Map.CellOfIndex(i)), cradle.Centre) <= WorldPlanRules.RiverReach;
            Set(WorldNeed.River, river ? 1 : 0);
        }

        void CradleWoods()
        {
            if (!Place(PlaceKind.Cradle, out PlanPlace cradle)) return;
            int2 lo = (int2)math.floor((cradle.Centre - cradle.Shape.Reach) / Flora.Grid), hi = (int2)math.floor((cradle.Centre + cradle.Shape.Reach) / Flora.Grid);
            int trees = 0, fruit = 0, bushes = 0;
            for (int z = lo.y; z <= hi.y; z++)
            for (int x = lo.x; x <= hi.x; x++)
            {
                var cell = new int2(x, z);
                if (!cradle.Shape.Contains(((float2)cell + 0.5f) * Flora.Grid)) continue;
                if (Flora.TryBush(cell, Ctx, out _)) bushes++;
                if (x % WorldMeasure.TreeStep != 0 || z % WorldMeasure.TreeStep != 0 || !Flora.TryTreeAlone(cell, Ctx, out TreeSite tree)) continue;
                trees++;
                if (tree.BearsFruit) fruit++;
            }
            int each = WorldMeasure.TreeStep * WorldMeasure.TreeStep;
            Set(WorldNeed.Trees, trees * each);
            Set(WorldNeed.FruitTrees, fruit * each);
            Set(WorldNeed.Bushes, bushes);
        }

        void Ores()
        {
            if (!Place(PlaceKind.Cradle, out PlanPlace cradle)) return;
            var kinds = new NativeArray<int>(6, Allocator.Temp);
            int each = WorldMeasure.OreEvery * WorldMeasure.OreEvery * Geology.Grain * Geology.Grain * Geology.Grain;
            Count(cradle, WorldMeasure.OreReach, WorldMeasure.OreEvery, kinds);
            Set(WorldNeed.Coal, kinds[0] * each);
            Set(WorldNeed.Copper, kinds[1] * each);
            Set(WorldNeed.Iron, kinds[2] * each);
            Set(WorldNeed.Gold, kinds[3] * each);
            Set(WorldNeed.Tin, kinds[4] * each);
            Set(WorldNeed.Silver, kinds[5] * each);
            for (int i = 0; i < 6; i++) kinds[i] = 0;
            if (Place(PlaceKind.FrozenMassif, out PlanPlace massif))
            {
                Count(massif, WorldMeasure.ShallowReach, WorldMeasure.OreEvery, kinds);
                // São poucos bolsões: a amostra pode não cair em nenhum. Aí contam-se todas as colunas.
                if (kinds[5] == 0)
                {
                    each = Geology.Grain * Geology.Grain * Geology.Grain;
                    Count(massif, WorldMeasure.ShallowReach, 1, kinds);
                }
            }
            Set(WorldNeed.ShallowSilver, kinds[5] * each);
            kinds.Dispose();
        }

        void Count(in PlanPlace place, int reach, int every, NativeArray<int> kinds)
        {
            int2 lo = (int2)math.floor((place.Centre - place.Shape.Reach) / Geology.Cell), hi = (int2)math.floor((place.Centre + place.Shape.Reach) / Geology.Cell);
            for (int z = lo.y; z <= hi.y; z += every)
            for (int x = lo.x; x <= hi.x; x += every)
                if (place.Shape.Contains(((float2)new int2(x, z) + 0.5f) * Geology.Cell))
                    Geology.CountColumn(new int2(x, z), reach, Ctx, kinds);
        }

        /// <summary>As vilas em terra alcançável, os lugares sem se sobrepor, e o chão dos eventos.</summary>
        void Places()
        {
            NativeArray<PlanPlace> plan = Ctx.Map.Plan;
            int towns = 0;
            bool apart = true;
            for (int i = 0; i < plan.Length; i++)
            {
                PlanPlace a = plan[i];
                if (a.IsTown && Reach(a.Centre) && Ctx.Map.HeightAt(a.Centre) >= WorldMap.SeaLevel) towns++;
                for (int j = i + 1; j < plan.Length; j++)
                {
                    PlanPlace b = plan[j];
                    float d = math.distance(a.Centre, b.Centre);
                    // Nenhum contorno em cima de outro; vila nenhuma no território do dragão.
                    float2 to = b.Centre - a.Centre;
                    float least = a.Shape.Rim(to) + b.Shape.Rim(-to);
                    if (a.IsTown || b.IsTown) least = math.max(least, a.Keep + b.Keep);
                    if (d < least - 1f) apart = false;
                }
            }
            Set(WorldNeed.Towns, towns);
            Set(WorldNeed.Apart, apart ? 1 : 0);

            if (!Place(PlaceKind.Cradle, out PlanPlace cradle)) return;
            float2 extent = (float2)Ctx.Map.Size * WorldMap.CellSize;
            // Crateras: terra alcançável a mais de 80 das vilas e do meio do berço.
            int meteor = 0;
            for (int i = 0; i < Reached.Length; i++)
            {
                if (Reached[i] == 0) continue;
                float2 p = WorldMap.CellCentre(Ctx.Map.CellOfIndex(i));
                if (math.distance(p, cradle.Centre) >= WorldMeasure.MeteorKeepAway && FarFromTowns(p, WorldMeasure.MeteorKeepAway)) meteor++;
            }
            Set(WorldNeed.MeteorGround, (int)(meteor * 100L / Reached.Length));

            // O clã e a semente da corrupção: o anel do meio.
            float2 ring = MiddleRing;
            float2 seedRing = new float2(math.max(ring.x, cradle.Radius + Hearth.Village.WorldEventRules.SeedFromCradle), 0f);
            seedRing.y = math.max(ring.y, seedRing.x + 40f);
            bool volcano = Place(PlaceKind.Volcano, out PlanPlace v);
            int clan = 0, seed = 0, spots = 0;
            for (int a = 0; a < WorldMeasure.RingAngles; a++)
            for (int s = 0; s < WorldMeasure.RingSteps; s++)
            {
                float angle = a * 2f * math.PI / WorldMeasure.RingAngles, t = (s + 0.5f) / WorldMeasure.RingSteps;
                float2 dir = new float2(math.cos(angle), math.sin(angle));
                spots++;
                float2 p = cradle.Centre + dir * math.lerp(ring.x, ring.y, t);
                if (math.all(p >= 24f) && math.all(p <= extent - 24f) && Reach(p) && Dry(p) && FarFromTowns(p, WorldMeasure.ClanKeepAway)
                    && (!volcano || math.distance(p, v.Centre) >= v.Territory + WorldMeasure.ClanDragonMargin)) clan++;
                p = cradle.Centre + dir * math.lerp(seedRing.x, seedRing.y, t);
                if (math.all(p >= 16f) && math.all(p <= extent - 16f) && Reach(p) && Dry(p)) seed++;
            }
            Set(WorldNeed.ClanGround, clan * 100 / spots);
            Set(WorldNeed.SeedGround, seed * 100 / spots);
            int edge = 0, edges = 0;
            for (int side = 0; side < 4; side++)
            {
                if (side == Ctx.Map.CoastSide) continue;
                for (int k = 0; k < WorldMeasure.EdgeSpots; k++)
                {
                    float u = math.lerp(0.2f, 0.8f, (k + 0.5f) / WorldMeasure.EdgeSpots);
                    float2 p = side switch
                    {
                        0 => new float2(6f, u * extent.y),
                        1 => new float2(extent.x - 7f, u * extent.y),
                        2 => new float2(u * extent.x, 6f),
                        _ => new float2(u * extent.x, extent.y - 7f),
                    };
                    edges++;
                    if (Ctx.Map.Blocks.Made && !Geo.GeoBridge.Landing(Ctx.Map, side, u, out p)) continue;
                    if (Reach(p) && Col((int2)math.floor(p)).Surface > WorldMap.SeaLevel) edge++;
                }
            }
            Set(WorldNeed.ClanEdge, edge * 100 / edges);
        }

        bool Dry(float2 p) => !Col((int2)math.floor(p)).HasWater;

        bool FarFromTowns(float2 p, float keep)
        {
            for (int i = 0; i < Ctx.Map.Plan.Length; i++)
                if (Ctx.Map.Plan[i].IsTown && math.distance(p, Ctx.Map.Plan[i].Centre) < keep) return false;
            return true;
        }

        // ------------------------------------------------------------------ pântano

        void SwampPart()
        {
            SwampSite s = Ctx.Map.Swamp;
            if (!s.Exists) return;
            int step = WorldMeasure.SwampStep, area = step * step;
            int mud = 0, pools = 0, flowers = 0, fungus = 0, weed = 0;
            for (float z = -s.Shape.Reach; z <= s.Shape.Reach; z += step)
            for (float x = -s.Shape.Reach; x <= s.Shape.Reach; x += step)
            {
                int2 p = (int2)math.floor(s.Centre + new float2(x, z));
                TerrainColumn c = Col(p);
                if (c.Swamp == SwampGround.None || !Reach(p)) continue;
                if (c.Swamp == SwampGround.Pool) pools++;
                if (c.Swamp != SwampGround.Islet) mud++;
                if (Swamp.PlantAt(s, c, p, Ctx.SeedOffset) == BlockIds.SwampFlower) flowers++;
            }
            int b = (int)math.ceil(s.Blight);
            int2 heart = (int2)math.floor(s.HeartCentre);
            for (int z = -b; z <= b; z++)
            for (int x = -b; x <= b; x++)
            {
                int2 p = heart + new int2(x, z);
                if (!Swamp.Blighted(s, (float2)p + 0.5f)) continue;
                TerrainColumn c = Col(p);
                if (c.Swamp == SwampGround.None) continue;
                ushort plant = Swamp.PlantAt(s, c, p, Ctx.SeedOffset);
                if (plant == BlockIds.ToxicFungus) fungus++;
                else if (plant == BlockIds.WitchWeed) weed++;
            }
            int willows = 0;
            int2 lo = (int2)math.floor((s.Centre - s.Shape.Reach) / SwampRules.WillowGrid), hi = (int2)math.floor((s.Centre + s.Shape.Reach) / SwampRules.WillowGrid);
            for (int z = lo.y; z <= hi.y; z++)
            for (int x = lo.x; x <= hi.x; x++)
            {
                if (!Swamp.WillowOfCell(s, new int2(x, z), Ctx.SeedOffset, out int2 trunk, out _, out _)) continue;
                TerrainColumn c = Col(trunk);
                if (c.Swamp != SwampGround.None && c.Swamp != SwampGround.Pool && Reach(trunk)) willows++;
            }
            int roots = 0;
            for (int i = 0; i < s.Roots.Length; i++)
            {
                TerrainColumn c = Col(s.Roots[i]);
                if (!c.HasWater && c.Surface == s.RootBase[i] && Reach(s.Roots[i])) roots++;
            }
            TerrainColumn h = Col(s.Heart + 1);
            Set(WorldNeed.Heart, !h.HasWater && Reach(s.HeartCentre) ? 1 : 0);
            Set(WorldNeed.Roots, roots);
            Set(WorldNeed.Huts, (Hut(s.HutA) ? 1 : 0) + (Hut(s.HutB) ? 1 : 0));
            Set(WorldNeed.Mud, mud * area);
            Set(WorldNeed.Pools, pools * area);
            Set(WorldNeed.SwampFlowers, flowers * area);
            Set(WorldNeed.ToxicFungus, fungus);
            Set(WorldNeed.WitchWeed, weed);
            Set(WorldNeed.Willows, willows);
        }

        /// <summary>A palafita em chão seco, alcançável, dentro do pântano ou na beira dele.</summary>
        bool Hut(int2 at) => !Col(at).HasWater && Reach(at)
            && Ctx.Map.Swamp.Shape.Edge(at) <= SwampRules.EdgeWobble + SwampRules.BlightBeyond;

        // ------------------------------------------------------------------ floresta

        void ForestPart()
        {
            if (!AncientGrove.Any(Ctx.Map)) return;
            ForestSite f = Ctx.Map.Forest;
            int trees = 0;
            for (int i = 0; i < Ctx.Map.AncientTrees.Length; i++)
                if (Reach(Ctx.Map.AncientTrees[i].Centre)) trees++;
            Set(WorldNeed.AncientTrees, trees);
            AncientTree mother = Ctx.Map.AncientTrees[f.Mother];
            Set(WorldNeed.MotherTree, AncientGrove.Stands(mother, Ctx) && Reach(mother.Centre) ? 1 : 0);
            int stones = 0;
            for (int i = 0; i < f.Stones.Length; i++)
                if (!Col(f.Stones[i]).HasWater && !Col(f.Stones[i] + 1).HasWater) stones++;
            Set(WorldNeed.Stones, stones);
            Set(WorldNeed.Spirit, !Col(f.Spirit.xz).HasWater && Reach(f.Spirit.xz) ? 1 : 0);
            int moon = 0;
            for (float z = -f.Shape.Reach; z <= f.Shape.Reach; z += WorldMeasure.MoonStep)
            for (float x = -f.Shape.Reach; x <= f.Shape.Reach; x += WorldMeasure.MoonStep)
            {
                int2 p = (int2)math.floor(f.Centre + new float2(x, z));
                if (!AncientGrove.MoonflowerAt(Ctx.Map, p, Ctx.SeedOffset)) continue;
                TerrainColumn c = Col(p);
                if (c.Mossy && !c.HasWater && !c.Rocky) moon++;
            }
            Set(WorldNeed.Moonflowers, moon * WorldMeasure.MoonStep * WorldMeasure.MoonStep);
        }

        // ------------------------------------------------------------------ vulcão

        void VolcanoPart()
        {
            VolcanoSite s = Ctx.Map.Volcano;
            if (!s.Has) return;
            bool way = false;
            for (int a = 0; a < 24 && !way; a++)
            {
                float angle = a * 2f * math.PI / 24f;
                way = Reach(s.Shape.Toward(new float2(math.cos(angle), math.sin(angle)), 1f));
            }
            Set(WorldNeed.Volcano, way && s.LakeTop > s.CraterFloor ? 1 : 0);
            int open = 0;
            for (int i = 0; i < s.Tunnels.Length; i++)
            {
                VolcanoTunnel t = s.Tunnels[i];
                if (t.ToNest && VolcanoShape.TunnelOpen(t, Ctx)) open++;
            }
            Set(WorldNeed.NestTunnel, open);
            Set(WorldNeed.AltarSpot, AltarSpots(s));
            int crystal = 0, obsidian = 0, iron = 0, sulfur = 0;
            for (int i = 0; i < PropAt.Length; i++)
            {
                int3 v = PropAt[i];
                switch (PropBlock[i])
                {
                    case BlockIds.IgneousCrystal: crystal++; break;
                    case BlockIds.BlackIron: iron++; break;
                    case BlockIds.Obsidian: obsidian++; break;
                    case BlockIds.Sulfur: if (Col(v.xz).Surface <= v.y) sulfur++; break;
                }
            }
            Set(WorldNeed.IgneousCrystal, crystal);
            Set(WorldNeed.Obsidian, obsidian);
            Set(WorldNeed.BlackIron, iron);
            Set(WorldNeed.Sulfur, sulfur);
        }

        /// <summary>Lugares de 3 × 3 no chão do ninho, a até 2 blocos de uma poça de lava, com chão debaixo e ar em cima.</summary>
        int AltarSpots(in VolcanoSite s)
        {
            int spots = 0, r = (int)s.NestRadius;
            for (int z = -r; z <= r; z += 2)
            for (int x = -r; x <= r; x += 2)
            {
                var at = new int3(s.Nest.x + x, s.Nest.y, s.Nest.z + z);
                if (math.abs(x) <= WorldMeasure.TreasureHalf && math.abs(z) <= WorldMeasure.TreasureHalf) continue;
                bool fits = true, lava = false;
                for (int dz = -3; dz <= 3; dz++)
                for (int dx = -3; dx <= 3; dx++)
                {
                    int3 v = at + new int3(dx, 0, dz);
                    bool pool = VolcanoShape.InNestPool(s, v - new int3(0, 1, 0), out _);
                    lava |= pool;
                    if (math.abs(dx) > 1 || math.abs(dz) > 1) continue;
                    if (pool || !VolcanoShape.InNest(s, v)
                        || TerrainGenerator.BlockAt(v.y - 1, Col(v.xz), VoxelWorldBootstrap.DefaultMinY) == BlockIds.Air) fits = false;
                }
                if (fits && lava) spots++;
            }
            return spots;
        }

        // ------------------------------------------------------------------ maciço

        void MassifPart()
        {
            MassifSite s = Ctx.Map.Massif;
            if (!s.Has) return;
            int step = WorldMeasure.MassifStep, area = step * step, snow = 0, goats = 0;
            for (float z = -s.Shape.Reach; z <= s.Shape.Reach; z += step)
            for (float x = -s.Shape.Reach; x <= s.Shape.Reach; x += step)
            {
                float2 p = s.Centre + new float2(x, z);
                if (!s.Shape.Contains(p)) continue;
                TerrainColumn c = Col((int2)math.floor(p));
                if (c.HasWater || !Reach(p)) continue;
                if (c.SnowCap) snow++;
                if (!c.Boulder) goats++;
            }
            Set(WorldNeed.Snow, snow * area);
            Set(WorldNeed.GoatGround, goats * area);
            int ice = 0, glacial = 0, flowers = 0;
            for (int i = 0; i < PropAt.Length; i++)
                switch (PropBlock[i])
                {
                    case BlockIds.Ice: ice++; break;
                    case BlockIds.GlacialCrystal: glacial++; break;
                    case BlockIds.Snowflower: if (Reach(PropAt[i].xz)) flowers++; break;
                }
            Set(WorldNeed.Ice, ice);
            Set(WorldNeed.GlacialCrystal, glacial);
            Set(WorldNeed.Snowflowers, flowers);
            Set(WorldNeed.BearDen, !s.Den.Equals(default(int3)) && Reach(s.DenMouth.xz) ? 1 : 0);
            Set(WorldNeed.TrollTable, !s.Table.Equals(default(int3)) && Reach(s.Table.xz) ? 1 : 0);
        }

        // ------------------------------------------------------------------ cavernas

        void CavesPart()
        {
            var open = new NativeArray<bool>(Ctx.Map.Caverns.Length, Allocator.Temp);
            CaveWays.OpenCaverns(Ctx.Map, Reached, open);
            int caverns = 0;
            for (int i = 0; i < open.Length; i++)
                if (open[i]) caverns++;
            Set(WorldNeed.Caverns, caverns);
            var way = new NativeArray<bool>(Ctx.Map.DeepHalls.Length, Allocator.Temp);
            CaveWays.OpenHalls(Ctx.Map, open, way);
            int ruins = 0, openRuins = 0, nests = 0, lakes = 0;
            for (int i = 0; i < way.Length; i++)
            {
                DeepHall h = Ctx.Map.DeepHalls[i];
                if (h.HasRuin) { ruins++; if (way[i]) openRuins++; }
                if (!way[i]) continue;
                if (h.HasNest) nests++;
                if (h.Wet) lakes++;
            }
            int crystal = 0, glow = 0;
            for (int i = 0; i < PropAt.Length; i++)
                if (PropBlock[i] == BlockIds.Crystal) crystal++;
                else if (PropBlock[i] == BlockIds.GlowMushroom) glow++;
            Set(WorldNeed.Ruins, ruins);
            Set(WorldNeed.OpenRuins, openRuins);
            Set(WorldNeed.Nests, nests);
            Set(WorldNeed.BlindFish, lakes);
            Set(WorldNeed.Crystal, crystal);
            Set(WorldNeed.GlowMushrooms, glow);
            open.Dispose();
            way.Dispose();
        }
    }

    /// <summary>Por onde se entra no subsolo: a claraboia ou a boca de encosta de um salão de cima, os
    /// túneis entre eles, a fenda até os profundos e os túneis entre os profundos.</summary>
    public static class CaveWays
    {
        /// <summary>O cone do vulcão apaga os salões de cima debaixo dele.</summary>
        static bool Buried(in WorldMap map, float2 p)
        {
            for (int i = 0; i < map.Plan.Length; i++)
                if (map.Plan[i].Kind == PlaceKind.Volcano && math.distance(p, map.Plan[i].Centre) < map.Plan[i].Radius) return true;
            return false;
        }

        /// <summary>O salão de cima cujo centro é este ponto (-1: nenhum).</summary>
        static int CavernAt(in WorldMap map, float2 p)
        {
            for (int i = 0; i < map.Caverns.Length; i++)
                if (math.distancesq(map.Caverns[i].Centre, p) < 1f) return i;
            return -1;
        }

        /// <summary>Os salões de cima abertos e os profundos com caminho a pé desde a superfície, num mundo pronto.</summary>
        public static void FromTheSurface(in WorldMap map, NativeArray<bool> open, NativeArray<bool> way)
        {
            var reached = new NativeArray<byte>(map.Height.Length, Allocator.Temp);
            for (int k = 0; k < map.Plan.Length; k++)
                if (map.Plan[k].Kind == PlaceKind.Cradle) ReachJob.Flood(map.Height, map.Size, map.Plan[k].Centre, reached);
            OpenCaverns(map, reached, open);
            OpenHalls(map, open, way);
            reached.Dispose();
        }

        /// <summary>Os salões de cima a que se chega da superfície sem cavar: por uma claraboia ou boca em terra
        /// alcançada desde o berço, ou por túnel de um desses (debaixo da terra não importa o que há em cima).</summary>
        public static void OpenCaverns(in WorldMap map, NativeArray<byte> reached, NativeArray<bool> open)
        {
            var a = new NativeArray<int>(map.Tunnels.Length, Allocator.Temp);
            var b = new NativeArray<int>(map.Tunnels.Length, Allocator.Temp);
            for (int t = 0; t < a.Length; t++)
            {
                CaveTunnel k = map.Tunnels[t];
                a[t] = CavernAt(map, k.A);
                b[t] = CavernAt(map, k.B);
                if (a[t] >= 0 && b[t] < 0 && !Buried(map, k.A) && !Buried(map, k.B) && ReachJob.At(map, reached, k.B)) open[a[t]] = true; // a boca na encosta
            }
            for (int i = 0; i < open.Length; i++)
                if (map.Caverns[i].SkyRadius > 0f && !Buried(map, map.Caverns[i].Centre) && ReachJob.At(map, reached, map.Caverns[i].Skylight)) open[i] = true;
            for (int pass = 0; pass < open.Length; pass++)
            {
                bool changed = false;
                for (int t = 0; t < a.Length; t++)
                {
                    if (a[t] < 0 || b[t] < 0 || open[a[t]] == open[b[t]]) continue;
                    if (Buried(map, map.Caverns[a[t]].Centre) || Buried(map, map.Caverns[b[t]].Centre)) continue;
                    open[a[t]] = true;
                    open[b[t]] = true;
                    changed = true;
                }
                if (!changed) break;
            }
            a.Dispose();
            b.Dispose();
        }

        /// <summary>Os salões profundos a que se desce a pé: pela fenda de um salão de cima aberto, ou por
        /// túnel de outro profundo a que se desce.</summary>
        public static void OpenHalls(in WorldMap map, NativeArray<bool> open, NativeArray<bool> way)
        {
            for (int i = 0; i < way.Length; i++) way[i] = map.DeepHalls[i].Upper >= 0 && open[map.DeepHalls[i].Upper];
            for (int pass = 0; pass < way.Length; pass++)
            {
                bool changed = false;
                for (int t = 0; t < map.DeepTunnels.Length; t++)
                {
                    DeepTunnel k = map.DeepTunnels[t];
                    if (k.HallA < 0 || k.HallB < 0 || way[k.HallA] == way[k.HallB]) continue;
                    way[k.HallA] = true;
                    way[k.HallB] = true;
                    changed = true;
                }
                if (!changed) break;
            }
        }
    }
}
