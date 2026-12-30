using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>What a neighbouring town of the plan lives off, from where it stands (BASE-4).</summary>
    public enum TownKind : byte
    {
        Miners, Farmers, Woodcutters, Fishers, Herders,
        /// <summary>The climate towns, at the edge of a special place: off until their goods exist (H4).</summary>
        Frost, Bog, OldWood,
    }

    /// <summary>
    /// The neighbouring towns of a planned world (BASE-4): each on its place of the plan, its kind
    /// read from the land round it (rock, a river on the flat, thick woods, the coast, open hills),
    /// a kind used twice only when the town's land allows no other, and a name drawn from the seed
    /// without repeating.
    /// </summary>
    public static class TownKinds
    {
        /// <summary>Starting people of a near and a far town (min, max excluded).</summary>
        public static readonly int2 NearPopulation = new int2(30, 70), FarPopulation = new int2(50, 110);

        // Reading the land round a town (within the plan's town radius).
        /// <summary>Columns looked at, this far apart; and every this many tree cells.</summary>
        public const int SampleStep = 8, TreeStep = 2;
        /// <summary>Sea this near the centre: a coast town (the plan keeps towns off the coastal
        /// band, so this reaches past it); a river this near: a riverside one.</summary>
        public const float CoastReach = 200f, RiverReach = 80f;
        /// <summary>Mining country: this share of bare rock, or this much height between its lowest and highest ground.</summary>
        public const float MinersRock = 0.2f, MinersRelief = 30f;
        /// <summary>Farmland: no more height than this across it (a plain).</summary>
        public const float FarmersRelief = 16f;
        /// <summary>Thick woods: this share of tree spots holds a tree.</summary>
        public const float WoodcuttersTrees = 0.25f;
        /// <summary>Pasture: hills of at least this much height, few trees, little rock.</summary>
        public const float HerdersRelief = 8f;

        public struct Goods { public Item P1, P2, W1, W2; }

        /// <summary>The kinds whose goods exist in the game; the climate towns wait for theirs (pelts,
        /// ice, peat, resin, moonflower).</summary>
        public static bool Enabled(TownKind kind) => kind <= TownKind.Herders;

        /// <summary>What it makes and what it wants. Fishers and herders want "a tool": the axe,
        /// until the specification names one; the fishers' second good is roast fish (neither salt
        /// nor rope exists).</summary>
        public static Goods GoodsOf(TownKind kind) => kind switch
        {
            TownKind.Miners => new Goods { P1 = Item.Stone, P2 = Item.Pickaxe, W1 = Item.Bread, W2 = Item.Log },
            TownKind.Farmers => new Goods { P1 = Item.Grain, P2 = Item.Flour, W1 = Item.Log, W2 = Item.Table },
            TownKind.Woodcutters => new Goods { P1 = Item.Log, P2 = Item.Chair, W1 = Item.Stone, W2 = Item.Bread },
            TownKind.Fishers => new Goods { P1 = Item.Fish, P2 = Item.RoastFish, W1 = Item.Grain, W2 = Item.Axe },
            TownKind.Herders => new Goods { P1 = Item.Wool, P2 = Item.Cloth, W1 = Item.Grain, W2 = Item.Axe },
            // Not made yet (see Enabled): what they want is known, their goods are not.
            TownKind.Frost => new Goods { P1 = Item.Hide, P2 = Item.Hide, W1 = Item.Bread, W2 = Item.Log },
            TownKind.Bog => new Goods { P1 = Item.Herbs, P2 = Item.Herbs, W1 = Item.Bread, W2 = Item.Cloth },
            _ => new Goods { P1 = Item.Honey, P2 = Item.Honey, W1 = Item.Axe, W2 = Item.Cloth },
        };

        /// <summary>Quem mora nela, no plural: "os pastores".</summary>
        public static string Folk(TownKind kind) => kind switch
        {
            TownKind.Miners => "mineiros",
            TownKind.Farmers => "lavradores",
            TownKind.Woodcutters => "lenhadores",
            TownKind.Fishers => "pescadores",
            TownKind.Herders => "pastores",
            TownKind.Frost => "moradores do frio",
            TownKind.Bog => "moradores do brejo",
            _ => "moradores da mata",
        };

        public static string Description(TownKind kind) => kind switch
        {
            TownKind.Miners => "vila de mineiros nas montanhas",
            TownKind.Farmers => "aldeia de lavradores à beira do rio",
            TownKind.Woodcutters => "vila de lenhadores entre os pinheiros",
            TownKind.Fishers => "vila de pescadores na costa",
            TownKind.Herders => "aldeia de pastores nas colinas",
            TownKind.Frost => "vila do frio, ao pé do maciço",
            TownKind.Bog => "vila do brejo",
            _ => "vila da mata antiga",
        };

        /// <summary>The towns' names: the three of before and the rest, drawn without repeating.</summary>
        public static readonly string[] Names =
        {
            "Pedravale", "Ribeirão do Sol", "Bosque Alto", "Vau das Garças", "Pedra Furada", "Campina Velha",
            "Monte Claro", "Lagoa Funda", "Arraial do Vento", "Vale do Musgo", "Porto das Redes", "Serra Fria",
            "Cerro Azul", "Sítio das Pedras", "Fonte Clara", "Brejo Manso", "Colina dos Carneiros", "Passo Largo",
            "Toca da Raposa", "Barra do Junco", "Campo Dourado", "Santa Lenha", "Penedo", "Mata Escura",
            "Ponte de Cal", "Alto do Moinho",
        };

        public struct Planned
        {
            public string Name;
            public int2 Location;
            public TownKind Kind;
            public bool Far;
        }

        /// <summary>The towns of a planned world, in the plan's order (near ring first); empty without a plan.</summary>
        public static List<Planned> Lay(in TerrainContext ctx, ulong seed)
        {
            var towns = new List<Planned>();
            if (!ctx.Map.HasPlan) return towns;
            var names = new List<string>(Names);
            var random = Random.CreateFromIndex(math.hash(new uint3((uint)seed, (uint)(seed >> 32), 0x4E414D45u)));
            for (int i = names.Count - 1; i > 0; i--)
            {
                int j = random.NextInt(0, i + 1);
                (names[i], names[j]) = (names[j], names[i]);
            }
            var used = new HashSet<TownKind>();
            for (int i = 0; i < ctx.Map.Plan.Length; i++)
            {
                PlanPlace place = ctx.Map.Plan[i];
                if (!place.IsTown) continue;
                TownKind kind = Choose(place.Centre, ctx, used);
                used.Add(kind);
                towns.Add(new Planned
                {
                    Name = names[towns.Count % names.Count],
                    Location = (int2)math.round(place.Centre),
                    Kind = kind,
                    Far = place.Kind == PlaceKind.FarTown,
                });
            }
            KeepHerders(towns, ctx);
            return towns;
        }

        /// <summary>Garantias (22/12): todo mundo tem uma vila de pastores (dela vem o gado). Se o terreno não deu
        /// nenhuma, vira de pastores a que repete o tipo de outra ou, sem repetida, a que menos combina com o seu.</summary>
        static void KeepHerders(List<Planned> towns, in TerrainContext ctx)
        {
            int pick = -1;
            float least = float.MaxValue;
            for (int i = 0; i < towns.Count; i++)
            {
                if (towns[i].Kind == TownKind.Herders) return;
                bool twice = false;
                for (int j = 0; j < towns.Count; j++) twice |= j != i && towns[j].Kind == towns[i].Kind;
                float fit = (twice ? 0f : UniqueKind) + Scores((float2)towns[i].Location, ctx)[(int)towns[i].Kind];
                if (fit >= least) continue;
                least = fit;
                pick = i;
            }
            if (pick < 0) return;
            Planned town = towns[pick];
            town.Kind = TownKind.Herders;
            towns[pick] = town;
        }

        /// <summary>Quanto pesa uma vila ser a única do tipo dela (mais que qualquer nota de terreno).</summary>
        const float UniqueKind = 100f;

        /// <summary>The kind of a town standing here, given the kinds already taken.</summary>
        public static TownKind Choose(float2 at, in TerrainContext ctx, ICollection<TownKind> taken)
        {
            // At the edge of a special place: that place's town, once its goods exist.
            TownKind? climate = Climate(at, ctx.Map);
            if (climate.HasValue && Enabled(climate.Value) && !taken.Contains(climate.Value)) return climate.Value;

            float[] score = Scores(at, ctx);
            TownKind best = TownKind.Miners;
            float bestScore = float.MinValue;
            // An unused kind the land allows; then a used one it allows; then any unused one.
            for (int pass = 0; pass < 3; pass++)
            {
                for (int k = 0; k <= (int)TownKind.Herders; k++)
                {
                    var kind = (TownKind)k;
                    bool possible = score[k] > 0f;
                    bool fresh = !taken.Contains(kind);
                    bool ok = pass == 0 ? possible && fresh : pass == 1 ? possible : fresh;
                    if (!ok) continue;
                    if (score[k] > bestScore) { bestScore = score[k]; best = kind; }
                }
                if (bestScore > float.MinValue) return best;
            }
            return best;
        }

        /// <summary>The special place whose edge a town stands within reach of, as a town kind.</summary>
        public static TownKind? Climate(float2 at, in WorldMap map)
        {
            for (int i = 0; map.HasPlan && i < map.Plan.Length; i++)
            {
                PlanPlace q = map.Plan[i];
                if (!q.IsSpecial || math.distance(at, q.Centre) - q.Radius > WorldPlanRules.TownEdgeReach) continue;
                switch (q.Kind)
                {
                    case PlaceKind.FrozenMassif: return TownKind.Frost;
                    case PlaceKind.Swamp: return TownKind.Bog;
                    case PlaceKind.AncientForest: return TownKind.OldWood;
                }
            }
            return null;
        }

        /// <summary>How well the land round a spot suits each kind (index by TownKind, up to
        /// Herders); 0 or less where it does not suit it at all.</summary>
        public static float[] Scores(float2 at, in TerrainContext ctx)
        {
            float radius = WorldPlanRules.TownRadius;
            int land = 0, rocky = 0;
            int lo = int.MaxValue, hi = int.MinValue;
            for (float z = -radius; z <= radius; z += SampleStep)
            for (float x = -radius; x <= radius; x += SampleStep)
            {
                if (x * x + z * z > radius * radius) continue;
                int2 p = (int2)math.round(at + new float2(x, z));
                TerrainColumn c = TerrainGenerator.Column(p.x, p.y, ctx);
                if (c.HasWater) continue;
                land++;
                if (c.Rocky) rocky++;
                lo = math.min(lo, c.Surface);
                hi = math.max(hi, c.Surface);
            }
            int spots = 0, trees = 0;
            int2 first = (int2)math.floor((at - radius) / Flora.Grid), last = (int2)math.floor((at + radius) / Flora.Grid);
            for (int z = first.y; z <= last.y; z += TreeStep)
            for (int x = first.x; x <= last.x; x += TreeStep)
            {
                if (math.distance(((float2)new int2(x, z) + 0.5f) * Flora.Grid, at) > radius) continue;
                spots++;
                if (Flora.TryTreeAlone(new int2(x, z), ctx, out _)) trees++;
            }
            bool sea = false, river = false;
            WorldMap map = ctx.Map;
            int2 a = math.max(WorldMap.CellOf(at - CoastReach), 0), b = math.min(WorldMap.CellOf(at + CoastReach), map.Size - 1);
            for (int z = a.y; z <= b.y; z++)
            for (int x = a.x; x <= b.x; x++)
            {
                int i = map.Index(new int2(x, z));
                float d = math.distance(WorldMap.CellCentre(new int2(x, z)), at);
                if (d <= CoastReach && map.IsSea(i)) sea = true;
                if (d <= RiverReach && map.IsRiver(i)) river = true;
            }

            float rock = land > 0 ? rocky / (float)land : 0f;
            float relief = land > 0 ? hi - lo : 0f;
            float wooded = spots > 0 ? trees / (float)spots : 0f;
            var score = new float[(int)TownKind.Herders + 1];
            score[(int)TownKind.Miners] = rock >= MinersRock || relief >= MinersRelief ? rock + relief / MinersRelief : 0f;
            score[(int)TownKind.Farmers] = river && relief <= FarmersRelief ? 1f + (1f - relief / FarmersRelief) : 0f;
            score[(int)TownKind.Woodcutters] = wooded >= WoodcuttersTrees ? wooded / WoodcuttersTrees : 0f;
            score[(int)TownKind.Fishers] = sea ? 1.5f : 0f;
            score[(int)TownKind.Herders] = relief >= HerdersRelief && relief < MinersRelief && wooded < WoodcuttersTrees && rock < MinersRock ? 1f : 0f;
            return score;
        }
    }
}
