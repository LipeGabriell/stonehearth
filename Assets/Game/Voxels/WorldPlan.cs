using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Mathematics;

namespace Hearth.Voxels
{
    /// <summary>What a place of the world plan is (BASE-4).</summary>
    public enum PlaceKind : byte
    {
        /// <summary>The habitable land round the middle, where the banner goes.</summary>
        Cradle = 0,
        Swamp = 1,
        FrozenMassif = 2,
        AncientForest = 3,
        Volcano = 4,
        /// <summary>A neighbouring town of the near ring (found first) or the far one.</summary>
        NearTown = 5,
        FarTown = 6,
        /// <summary>O deserto do mundo (garantias de 22/12): só clima e chão baixo, sem conteúdo próprio.</summary>
        Desert = 7,
    }

    /// <summary>One place of the plan: a centre, a radius and what it is.</summary>
    public struct PlanPlace
    {
        /// <summary>O contorno: quem pergunta se um ponto está dentro pergunta a ele.</summary>
        public PlaceShape Shape;
        public float2 Centre { get => Shape.Centre; set => Shape.Centre = value; }
        public float Radius { get => Shape.Radius; set => Shape.Radius = value; }
        /// <summary>The volcano's dragon territory (its radius); 0 for every other place.</summary>
        public float Territory;
        public PlaceKind Kind;
        /// <summary>The special places' sector round the cradle (0..3); -1 for the others.</summary>
        public sbyte Sector;

        public bool IsSpecial => Kind >= PlaceKind.Swamp && Kind <= PlaceKind.Volcano;
        public bool IsTown => Kind == PlaceKind.NearTown || Kind == PlaceKind.FarTown;
        /// <summary>How far round it others keep out: the dragon's territory for the volcano.</summary>
        public float Keep => math.max(Radius, Territory);
    }

    /// <summary>The numbers of the world plan (BASE-4), by world size where they change with it.</summary>
    public static class WorldPlanRules
    {
        static int I(WorldSize size) => math.clamp((int)size, 0, 2);

        static readonly float[] s_cradleRadius = { 260f, 320f, 380f };
        static readonly int[] s_nearTowns = { 2, 3, 4 };
        static readonly int[] s_farTowns = { 1, 2, 3 };
        static readonly float2[] s_nearRing = { new float2(420f, 600f), new float2(520f, 780f), new float2(620f, 950f) };
        static readonly float2[] s_farRing = { new float2(650f, 900f), new float2(900f, 1300f), new float2(1100f, 1700f) };
        static readonly float[] s_swampRadius = { 110f, 140f, 170f };
        static readonly float[] s_massifRadius = { 120f, 160f, 190f };
        static readonly float[] s_forestRadius = { 130f, 170f, 210f };
        static readonly float[] s_volcanoRadius = { 110f, 130f, 150f };
        static readonly float[] s_desertRadius = { 90f, 120f, 150f };
        static readonly float[] s_dragonTerritory = { 220f, 280f, 340f };
        static readonly float2[] s_middleRing = { new float2(480f, 640f), new float2(650f, 900f), new float2(800f, 1100f) };
        static readonly float2[] s_forestRing = { new float2(600f, 800f), new float2(900f, 1250f), new float2(1200f, 1650f) };
        static readonly float2[] s_volcanoRing = { new float2(650f, 850f), new float2(1000f, 1350f), new float2(1300f, 1750f) };
        static readonly float[] s_specialSeparation = { 450f, 620f, 800f };

        public static float CradleRadius(WorldSize size) => s_cradleRadius[I(size)];
        public static int NearTowns(WorldSize size) => s_nearTowns[I(size)];
        public static int FarTowns(WorldSize size) => s_farTowns[I(size)];
        /// <summary>From the cradle's centre to a town's, min (x) to max (y), by ring.</summary>
        public static float2 NearRing(WorldSize size) => s_nearRing[I(size)];
        public static float2 FarRing(WorldSize size) => s_farRing[I(size)];
        /// <summary>Least distance between two special places' centres.</summary>
        public static float SpecialSeparation(WorldSize size) => s_specialSeparation[I(size)];
        public static float DragonTerritory(WorldSize size) => s_dragonTerritory[I(size)];

        public static float Radius(PlaceKind kind, WorldSize size) => kind switch
        {
            PlaceKind.Cradle => s_cradleRadius[I(size)],
            PlaceKind.Swamp => s_swampRadius[I(size)],
            PlaceKind.FrozenMassif => s_massifRadius[I(size)],
            PlaceKind.AncientForest => s_forestRadius[I(size)],
            PlaceKind.Volcano => s_volcanoRadius[I(size)],
            PlaceKind.Desert => s_desertRadius[I(size)],
            _ => TownRadius,
        };

        /// <summary>From the cradle's centre to a special place's, min (x) to max (y).</summary>
        public static float2 Ring(PlaceKind kind, WorldSize size) => kind switch
        {
            PlaceKind.Swamp or PlaceKind.FrozenMassif => s_middleRing[I(size)],
            PlaceKind.AncientForest => s_forestRing[I(size)],
            PlaceKind.Volcano => s_volcanoRing[I(size)],
            PlaceKind.NearTown => s_nearRing[I(size)],
            PlaceKind.FarTown => s_farRing[I(size)],
            _ => float2.zero,
        };

        /// <summary>The cradle's centre lies at most this share of the world's side from its middle.</summary>
        public const float CradleOffset = 0.10f;
        public const float TownRadius = 60f;
        /// <summary>Least distance between two towns' centres.</summary>
        public const float TownSeparation = 350f;
        /// <summary>A town this near the edge of a special place is that place's climate town.</summary>
        public const float TownEdgeReach = 150f;
        /// <summary>A place's push is whole inside its radius and fades out by this many radii.</summary>
        public const float PushReach = 1.5f;
        public const int MaxAttempts = 8;
        /// <summary>Plantas sorteadas numa tentativa até todos os lugares caberem.</summary>
        public const int LayTries = 40;

        // O conserto (garantias, 22/12): quando as tentativas se esgotam, a melhor é refeita e consertada.
        /// <summary>Vezes que o relevo é consertado e a água corre de novo por cima dele.</summary>
        public const int MendPasses = 3;
        /// <summary>A terra que faltava fica tanto acima do mar.</summary>
        public const float MendLand = 2f;
        /// <summary>O pico do maciço: a altura no meio, quanto cai por bloco para fora, e a aspereza dele.</summary>
        public const float MendPeak = 116f, MendPeakSlope = 0.4f, MendPeakRough = 6f;
        /// <summary>O riacho do berço engrossa tanto por célula.</summary>
        public const float MendRiverGrowth = 0.5f;

        // The check after erosion.
        /// <summary>Share of every place's disc that must be dry land.</summary>
        public const float LandShare = 0.7f;
        /// <summary>A river must run this near the cradle's centre.</summary>
        public const float RiverReach = 200f;
        /// <summary>The massif must rise above this (snow), and its peak, as the acceptance asks, above MassifPeak.</summary>
        public const float MassifHeight = 81f, MassifPeak = 95f;
        /// <summary>This share of the swamp lies less than SwampAbove blocks above the sea.</summary>
        public const float SwampShare = 0.6f, SwampAbove = 4f;

        // Climate pushes (temperature and humidity fields run 0..1).
        public const float CradleTemperature = 0.5f, CradleHumidity = 0.55f;
        public const float SwampHumidity = 0.5f;
        public const float MassifTemperature = -0.5f;
        public const float ForestTemperature = 0.5f, ForestHumidity = 0.3f;
        public const float VolcanoTemperature = 0.2f, VolcanoHumidity = -0.3f;
        /// <summary>O pântano nunca fica mais seco que isto no meio (o bioma pede 0,72), nem a floresta
        /// ancestral (o musgo não nasce no deserto).</summary>
        public const float SwampWet = 0.9f, ForestWet = 0.6f;
        /// <summary>O deserto: pelo menos esta temperatura e no máximo esta umidade (o bioma pede acima de 0,45
        /// e abaixo de 0,38). Onde o clima já é assim, o empurrão não muda nada.</summary>
        public const float DesertTemperature = 0.62f, DesertHumidity = 0.24f;
        /// <summary>O frio em volta do maciço: no máximo esta temperatura (o bioma pede abaixo de 0,24), inteiro
        /// até tantos raios e sumindo até tantos, para sobrar encosta baixa de bioma Frio onde cabe um posto.</summary>
        public const float ColdTemperature = 0.1f, ColdWhole = 1.25f, ColdReach = 1.6f;

        // Relief pushes, before erosion.
        /// <summary>The cradle's hills stay within this many blocks of its own height, which is the
        /// natural height at its centre kept between CradleLowest and CradleHighest.</summary>
        public const float CradleHills = 14f, CradleLowest = WorldMap.SeaLevel + 6f, CradleHighest = TerrainGenerator.MountainBase - 2f;
        /// <summary>The ancient forest rolls within ForestHills of its height (kept between its
        /// lowest and highest), with a slow swell of ForestRoll on top.</summary>
        public const float ForestHills = 22f, ForestRoll = 5f, ForestLowest = WorldMap.SeaLevel + 8f, ForestHighest = TerrainGenerator.MountainRockFrom - 16f;
        public const float ForestRollScale = 0.012f;
        /// <summary>The swamp lies this many blocks above the sea, lowest to highest.</summary>
        public const float SwampLow = 1f, SwampHigh = 4f;
        public const float SwampWaveScale = 0.02f;
        /// <summary>The swamp's way out to the sea (WorldMap's DrainSwamp) starts this far under its top.</summary>
        public const float SwampOutletBelow = 0.5f;
        /// <summary>A planned world's least drop per cell downstream (a test world's is 0.01).</summary>
        public const float LeastDrop = 0.002f;
        /// <summary>The massif's range: its floor height and how far its ridges rise above it.</summary>
        public const float MassifBase = 70f, MassifRise = 55f;
        /// <summary>Garantias (22/12): a serra do maciço é erguida para a crista mais alta dentro desta parte do
        /// raio chegar inteira (a crista do ruído pode passar por fora do disco), no máximo tantas vezes.</summary>
        public const float MassifCrestShare = 0.75f, MassifCrestMost = 4f;
        /// <summary>O deserto fica baixo (sem rocha nua): o que passa de DesertHighest é amassado em
        /// DesertHills, e nada desce de DesertLowest.</summary>
        public const float DesertHighest = 34f, DesertHills = 10f, DesertLowest = WorldMap.SeaLevel + 6f;

        // Laying the places out.
        /// <summary>Kept clear of the world's land edges, in blocks.</summary>
        public const float EdgeMargin = 32f;
        /// <summary>Kept clear of the coast: this share of the coastal band, plus the shore's wobble.</summary>
        public const float CoastLandShare = 0.6f;
        /// <summary>A special place's own spot in its sector: the middle share of it the first try may use.</summary>
        public const float SectorSpread = 0.6f;
        /// <summary>Spots tried across a sector, and round the cradle for a town.</summary>
        public const int SectorAngles = 13, TownAngles = 72;
        /// <summary>Distances tried, this far apart.</summary>
        public const float DistanceStep = 16f;
        /// <summary>O deserto: direções e distâncias tentadas em volta do berço, e as folgas (em raios dele) até o
        /// berço e os lugares especiais, e (em blocos) até uma vila.</summary>
        public const int DesertAngles = 60;
        public const float DesertStep = 24f, DesertClear = 1.25f, DesertTownGap = 20f;
        /// <summary>Sem espaço, o deserto encolhe até esta parte do raio e, por fim, entra no território do dragão
        /// (nunca no anel de cinza).</summary>
        public const float DesertSmallest = 0.8f;
    }

    /// <summary>Testes: quantas tentativas contam como falhas mesmo tendo passado (as 8 levam ao conserto), e a
    /// planta sem empurrar o relevo (o conserto recebe um mundo quebrado de verdade). Só lido fora de Burst.</summary>
    public static class WorldPlanTest
    {
        public static int FailTries;
        public static bool NoPush;
    }

    /// <summary>
    /// The world plan (BASE-4): from the seed and size, before the relief, a handful of places
    /// (centre, radius, kind): the cradle round the middle, where the banner goes; the four special
    /// places, one to a sector of the circle round it; and the neighbouring towns, in two rings in
    /// the gaps between them. The plan stamps nothing: it pushes the fields the generator already
    /// uses (relief before erosion, temperature and humidity), whole within each radius and fading
    /// out by 1.5 radii. After erosion it is checked (land, a river by the cradle, a way over land,
    /// the massif and the swamp), and the finished world counted against the table of guarantees
    /// (WorldGuarantees); it is laid again with a sub-seed if it fails, up to 8 times, and then the
    /// best try is mended.
    /// Test worlds (any width but the three sizes) have no plan.
    /// </summary>
    public static class WorldPlan
    {
        /// <summary>A check that failed (WorldMap.PlanFailures).</summary>
        public const int FailLand = 1, FailRiver = 2, FailPath = 4, FailMassif = 8, FailSwamp = 16, FailLayout = 32;
        /// <summary>O mundo pronto não tem tudo o que a tabela de garantias pede (WorldGuarantees).</summary>
        public const int FailGuarantee = 64;

        public static readonly PlaceKind[] Specials = { PlaceKind.Swamp, PlaceKind.FrozenMassif, PlaceKind.AncientForest, PlaceKind.Volcano };

        /// <summary>The plan of one attempt.</summary>
        public sealed class Layout
        {
            public PlanPlace[] Places;
            /// <summary>Where the first sector starts, in radians.</summary>
            public float SectorAngle;
            /// <summary>Every place found a spot that keeps every rule.</summary>
            public bool Fitted;
        }

        /// <summary>The coastal band's width for a side of the world (as WorldMap shapes the sea).</summary>
        static float CoastClearance(int coastSide, float2 extent) =>
            WorldPlanRules.CoastLandShare * WorldMap.CoastBand(coastSide < 2 ? extent.x : extent.y) + WorldMap.ShoreWobble;

        /// <summary>How far a point is from the coastal edge.</summary>
        static float FromCoast(float2 p, int coastSide, float2 extent) => coastSide switch
        {
            0 => p.x,
            1 => extent.x - p.x,
            2 => p.y,
            _ => extent.y - p.y,
        };

        /// <summary>A disc that lies inside the land: clear of the world's edges and of the sea's band.</summary>
        static bool InLand(float2 c, float r, int coastSide, float2 extent) =>
            math.all(c - r >= WorldPlanRules.EdgeMargin) && math.all(c + r <= extent - WorldPlanRules.EdgeMargin)
            && FromCoast(c, coastSide, extent) - r >= CoastClearance(coastSide, extent);

        static float2 Direction(float angle) => new float2(math.cos(angle), math.sin(angle));

        static float AngleGap(float a, float b)
        {
            float d = math.abs(a - b) % (2f * math.PI);
            return math.min(d, 2f * math.PI - d);
        }

        /// <summary>The plan of a world: attempt 0 first, then the sub-seeds (seed, attempt).</summary>
        public static Layout Lay(ulong seed, WorldSize size, int attempt, int coastSide, int2 extentInVoxels)
        {
            float2 extent = extentInVoxels;
            var random = Random.CreateFromIndex(math.hash(new uint4((uint)seed, (uint)(seed >> 32), (uint)attempt, 0x504C414Eu)));
            bool fitted = true;

            // Everything rolled up front, in one order, so a search never changes what follows.
            float cradleShift = math.sqrt(random.NextFloat()), cradleAngle = random.NextFloat(0f, 2f * math.PI);
            float sectorAngle = random.NextFloat(0f, 2f * math.PI);
            int[] sectorOf = { 0, 1, 2, 3 };
            for (int i = 3; i > 0; i--)
            {
                int j = random.NextInt(0, i + 1);
                (sectorOf[i], sectorOf[j]) = (sectorOf[j], sectorOf[i]);
            }
            var angleRoll = new float[4];
            var distanceRoll = new float[4];
            for (int s = 0; s < 4; s++)
            {
                angleRoll[s] = random.NextFloat(-0.5f, 0.5f);
                distanceRoll[s] = random.NextFloat();
            }
            int near = WorldPlanRules.NearTowns(size), far = WorldPlanRules.FarTowns(size);
            var townRoll = new float[near + far];
            for (int t = 0; t < townRoll.Length; t++) townRoll[t] = random.NextFloat();
            float townAngleOffset = random.NextFloat(0f, 2f * math.PI / WorldPlanRules.TownAngles);

            // The cradle: near the middle, clear of the sea.
            float cradleRadius = WorldPlanRules.CradleRadius(size);
            float2 middle = extent * 0.5f;
            float2 cradle = middle + Direction(cradleAngle) * cradleShift * WorldPlanRules.CradleOffset * extent.x;
            for (int i = 0; i < 16 && !InLand(cradle, cradleRadius, coastSide, extent); i++) cradle = math.lerp(cradle, middle, 0.25f);
            if (!InLand(cradle, cradleRadius, coastSide, extent))
            {
                cradle = middle;
                fitted = false;
            }
            var places = new List<PlanPlace> { new PlanPlace { Centre = cradle, Radius = cradleRadius, Kind = PlaceKind.Cradle, Sector = -1 } };

            // The special places: each its sector, in the rolled order; if one does not fit there,
            // the sectors are swapped (the next order that fits all four).
            PlanPlace[] specials = null;
            foreach (int[] order in Orders(sectorOf))
            {
                specials = PlaceSpecials(order, false);
                if (specials != null) break;
            }
            if (specials == null)
            {
                specials = PlaceSpecials(sectorOf, true);
                fitted = false;
            }
            places.AddRange(specials);

            // The towns: the near ring, then the far one, each in the widest gap left.
            for (int t = 0; t < near + far; t++)
            {
                PlaceKind kind = t < near ? PlaceKind.NearTown : PlaceKind.FarTown;
                if (!PlaceTown(kind, townRoll[t], out PlanPlace town)) fitted = false;
                places.Add(town);
            }

            // O deserto, no fim (não desloca ninguém): onde cabe e o clima já é mais perto de deserto.
            if (PlaceDesert(out PlanPlace desert)) places.Add(desert);
            else fitted = false;

            return new Layout { Places = places.ToArray(), SectorAngle = sectorAngle, Fitted = fitted };

            PlanPlace[] PlaceSpecials(int[] order, bool anyway)
            {
                var placed = new PlanPlace[4];
                for (int s = 0; s < 4; s++)
                {
                    PlaceKind kind = Specials[s];
                    float radius = WorldPlanRules.Radius(kind, size);
                    float territory = kind == PlaceKind.Volcano ? WorldPlanRules.DragonTerritory(size) : 0f;
                    float2 ring = WorldPlanRules.Ring(kind, size);
                    float start = sectorAngle + order[s] * 0.5f * math.PI;
                    float preferredAngle = start + 0.25f * math.PI + angleRoll[s] * WorldPlanRules.SectorSpread * 0.5f * math.PI;
                    float preferred = math.lerp(ring.x, ring.y, distanceRoll[s]);
                    // Pulled in at most to where its push stays clear of the cradle (the dragon's
                    // territory never touching it).
                    float floor = cradleRadius + math.max(radius * WorldPlanRules.PushReach, territory);
                    var angles = new List<float>();
                    for (int j = 0; j < WorldPlanRules.SectorAngles; j++) angles.Add(start + (j + 0.5f) / WorldPlanRules.SectorAngles * 0.5f * math.PI);
                    angles.Sort((a, b) => math.abs(a - preferredAngle).CompareTo(math.abs(b - preferredAngle)));
                    bool found = false;
                    foreach (float d in Distances(preferred, ring, floor))
                    {
                        foreach (float a in angles)
                        {
                            float2 c = cradle + Direction(a) * d;
                            if (!SpecialFits(c, radius, territory, s)) continue;
                            placed[s] = new PlanPlace { Centre = c, Radius = radius, Territory = territory, Kind = kind, Sector = (sbyte)order[s] };
                            found = true;
                            break;
                        }
                        if (found) break;
                    }
                    if (found) continue;
                    if (!anyway) return null;
                    float2 at = cradle + Direction(preferredAngle) * preferred;
                    placed[s] = new PlanPlace { Centre = math.clamp(at, radius, extent - radius), Radius = radius, Territory = territory, Kind = kind, Sector = (sbyte)order[s] };
                }
                return placed;

                bool SpecialFits(float2 c, float radius, float territory, int s)
                {
                    if (!InLand(c, radius, coastSide, extent)) return false;
                    if (math.distance(c, cradle) < cradleRadius + math.max(radius * WorldPlanRules.PushReach, territory) - 0.5f) return false;
                    for (int k = 0; k < s; k++)
                        if (math.distance(c, placed[k].Centre) < WorldPlanRules.SpecialSeparation(size)) return false;
                    return true;
                }
            }

            bool PlaceTown(PlaceKind kind, float roll, out PlanPlace town)
            {
                float2 ring = WorldPlanRules.Ring(kind, size);
                float preferred = math.lerp(ring.x, ring.y, roll);
                float radius = WorldPlanRules.TownRadius;
                // In the gaps: the spots round the cradle farthest, by angle, from the special places
                // and the towns already laid.
                var angles = new List<(float angle, float gap, int index)>();
                for (int j = 0; j < WorldPlanRules.TownAngles; j++)
                {
                    float a = townAngleOffset + j * 2f * math.PI / WorldPlanRules.TownAngles;
                    float gap = float.MaxValue;
                    foreach (PlanPlace q in places)
                    {
                        if (q.Kind == PlaceKind.Cradle) continue;
                        float2 to = q.Centre - cradle;
                        gap = math.min(gap, AngleGap(a, math.atan2(to.y, to.x)));
                    }
                    angles.Add((a, gap, j));
                }
                angles.Sort((x, y) => x.gap != y.gap ? y.gap.CompareTo(x.gap) : x.index.CompareTo(y.index));
                float floor = cradleRadius + radius;
                foreach (bool pulled in new[] { false, true })
                {
                    foreach ((float a, _, _) in angles)
                    {
                        foreach (float d in Distances(preferred, ring, floor))
                        {
                            bool inRing = d >= ring.x - 0.5f;
                            if (inRing == pulled) continue;
                            float2 c = cradle + Direction(a) * d;
                            if (!TownFits(c, radius)) continue;
                            town = new PlanPlace { Centre = c, Radius = radius, Kind = kind, Sector = -1 };
                            return true;
                        }
                    }
                }
                float2 at = math.clamp(cradle + Direction(angles[0].angle) * preferred, radius, extent - radius);
                town = new PlanPlace { Centre = at, Radius = radius, Kind = kind, Sector = -1 };
                return false;
            }

            bool PlaceDesert(out PlanPlace desert)
            {
                float2 seedOffset = TerrainGenerator.SeedOffset(seed);
                float whole = WorldPlanRules.Radius(PlaceKind.Desert, size);
                desert = default;
                for (int pass = 0; pass < 4; pass++)
                {
                    float radius = (pass & 1) == 0 ? whole : whole * WorldPlanRules.DesertSmallest;
                    float best = float.MaxValue;
                    for (int j = 0; j < WorldPlanRules.DesertAngles; j++)
                    for (float d = cradleRadius + radius * WorldPlanRules.DesertClear; d < extent.x; d += WorldPlanRules.DesertStep)
                    {
                        float2 c = cradle + Direction(townAngleOffset + j * 2f * math.PI / WorldPlanRules.DesertAngles) * d;
                        if (!DesertFits(c, radius, pass >= 2)) continue;
                        float cost = PlanPush.DesertCost(c, radius, seedOffset, coastSide, extent);
                        if (cost >= best) continue;
                        best = cost;
                        desert = new PlanPlace { Centre = c, Radius = radius, Kind = PlaceKind.Desert, Sector = -1 };
                    }
                    if (best < float.MaxValue) return true;
                }
                return false;
            }

            bool DesertFits(float2 c, float radius, bool byTheDragon)
            {
                if (!InLand(c, radius, coastSide, extent)) return false;
                foreach (PlanPlace q in places)
                {
                    float least = q.IsTown ? q.Radius + radius + WorldPlanRules.DesertTownGap
                        : q.Kind == PlaceKind.Volcano ? (byTheDragon ? q.Radius + VolcanoRules.AshRing : q.Territory) + radius
                        : q.Radius + radius * WorldPlanRules.DesertClear;
                    // O frio do maciço passa do raio dele.
                    if (q.Kind == PlaceKind.FrozenMassif) least = math.max(least, q.Radius * WorldPlanRules.ColdWhole + radius);
                    if (math.distance(c, q.Centre) < least) return false;
                }
                return true;
            }

            bool TownFits(float2 c, float radius)
            {
                if (!InLand(c, radius, coastSide, extent)) return false;
                foreach (PlanPlace q in places)
                {
                    float d = math.distance(c, q.Centre);
                    if (q.IsTown && d < WorldPlanRules.TownSeparation) return false;
                    if (!q.IsTown && d < q.Keep + radius) return false;
                }
                return true;
            }
        }

        /// <summary>The distances to try: within the range, nearest the preferred first; then
        /// pulled in below it, step by step, down to the floor.</summary>
        static IEnumerable<float> Distances(float preferred, float2 range, float floor)
        {
            var inRange = new List<float>();
            for (float d = range.x; d <= range.y + 0.01f; d += WorldPlanRules.DistanceStep) inRange.Add(d);
            inRange.Add(preferred);
            inRange.Sort((a, b) => math.abs(a - preferred).CompareTo(math.abs(b - preferred)));
            foreach (float d in inRange) yield return d;
            for (float d = range.x - WorldPlanRules.DistanceStep; d >= floor; d -= WorldPlanRules.DistanceStep) yield return d;
        }

        /// <summary>The order the sectors were rolled in, then every other one, always the same way.</summary>
        static IEnumerable<int[]> Orders(int[] first)
        {
            yield return first;
            var all = new List<int[]>();
            Permute(new[] { 0, 1, 2, 3 }, 0, all);
            foreach (int[] order in all)
            {
                bool same = true;
                for (int i = 0; i < 4; i++) same &= order[i] == first[i];
                if (!same) yield return order;
            }
        }

        static void Permute(int[] a, int k, List<int[]> into)
        {
            if (k == a.Length) { into.Add((int[])a.Clone()); return; }
            for (int i = k; i < a.Length; i++)
            {
                (a[k], a[i]) = (a[i], a[k]);
                Permute(a, k + 1, into);
                (a[k], a[i]) = (a[i], a[k]);
            }
        }

        /// <summary>The first place of a kind in a plan; false if it has none.</summary>
        public static bool TryFind(in NativeArray<PlanPlace> plan, PlaceKind kind, out PlanPlace place)
        {
            for (int i = 0; plan.IsCreated && i < plan.Length; i++)
                if (plan[i].Kind == kind) { place = plan[i]; return true; }
            place = default;
            return false;
        }

        /// <summary>The place a point belongs to: the one with the nearest centre among those whose
        /// radius holds it; -1 for none.</summary>
        public static int PlaceAt(float2 p, in NativeArray<PlanPlace> plan)
        {
            int best = -1;
            float nearest = float.MaxValue;
            for (int i = 0; plan.IsCreated && i < plan.Length; i++)
            {
                float d = plan[i].Shape.Far(p);
                if (d > plan[i].Radius || d >= nearest) continue;
                nearest = d;
                best = i;
            }
            return best;
        }

        /// <summary>Is a point inside the cradle (always true in a world without a plan)?</summary>
        public static bool InCradle(float2 p, in NativeArray<PlanPlace> plan)
        {
            if (!TryFind(plan, PlaceKind.Cradle, out PlanPlace cradle)) return true;
            return cradle.Shape.Far(p) <= cradle.Radius;
        }

        /// <summary>Os lugares do mundo numa linha, para quem escolhe onde começar (sem dizer onde ficam).</summary>
        public static string Summary(in NativeArray<PlanPlace> plan)
        {
            var names = new List<string>();
            int towns = 0;
            for (int i = 0; plan.IsCreated && i < plan.Length; i++)
                if (plan[i].IsTown) towns++;
                else if (plan[i].Kind != PlaceKind.Cradle) names.Add(Name(plan[i].Kind));
            if (towns > 0) names.Add($"{towns} vilas");
            return names.Count == 0 ? null : string.Join(" · ", names);
        }

        public static string Name(PlaceKind kind) => kind switch
        {
            PlaceKind.Cradle => "Berço",
            PlaceKind.Swamp => "Pântano",
            PlaceKind.FrozenMassif => "Maciço gelado",
            PlaceKind.AncientForest => "Floresta ancestral",
            PlaceKind.Volcano => "Vulcão",
            PlaceKind.Desert => "Deserto",
            PlaceKind.NearTown => "Vila (perto)",
            _ => "Vila (longe)",
        };
    }

    /// <summary>The plan's pushes on the generator's fields, read inside Burst jobs (kept apart
    /// from WorldPlan, whose managed tables Burst must not touch).</summary>
    public static class PlanPush
    {
        /// <summary>How much of a place's push reaches a point at this distance from its centre:
        /// whole within the radius, fading out (cubic) by PushReach radii.</summary>
        public static float Weight(float distance, float radius) =>
            1f - math.smoothstep(radius, radius * WorldPlanRules.PushReach, distance);

        /// <summary>The place whose push holds at a point: of those reaching it, the one with the
        /// nearest centre (towns push nothing; the desert has its own push, below); -1 for none.</summary>
        public static int PushingAt(float2 p, in NativeArray<PlanPlace> plan, out float weight)
        {
            int best = -1;
            float nearest = float.MaxValue;
            weight = 0f;
            for (int i = 0; i < plan.Length; i++)
            {
                PlanPlace q = plan[i];
                if (q.IsTown || q.Kind == PlaceKind.Desert) continue;
                float d = q.Shape.Far(p);
                if (d >= q.Radius * WorldPlanRules.PushReach || d >= nearest) continue;
                nearest = d;
                best = i;
                weight = Weight(d, q.Radius);
            }
            return best;
        }

        /// <summary>A crista da serra do maciço num ponto (0..1).</summary>
        static float Ridge(float2 p, float2 seedOffset)
        {
            float2 warp = new float2(noise.snoise(p * 0.004f + seedOffset * 2.9f + 3.1f), noise.snoise(p * 0.004f + seedOffset * 3.3f + 8.7f)) * 30f;
            float ridge = 1f - math.abs(noise.snoise((p + warp) * 0.0034f + seedOffset * 1.53f + 23.9f));
            return math.pow(math.saturate(ridge), 1.4f);
        }

        /// <summary>Quanto a serra é multiplicada para a crista mais alta de dentro do maciço chegar a 1.</summary>
        public static float MassifCrest(in PlanPlace massif, float2 seedOffset)
        {
            float most = 0f, r = massif.Shape.Reach * WorldPlanRules.MassifCrestShare, within = massif.Radius * WorldPlanRules.MassifCrestShare;
            for (float z = -r; z <= r; z += WorldMap.CellSize)
            for (float x = -r; x <= r; x += WorldMap.CellSize)
                if (massif.Shape.Far(massif.Centre + new float2(x, z)) <= within) most = math.max(most, Ridge(massif.Centre + new float2(x, z), seedOffset));
            return math.clamp(1f / math.max(most, 0.01f), 1f, WorldPlanRules.MassifCrestMost);
        }

        /// <summary>Quanto do deserto chega a um ponto: o peso dele, menos o que outro lugar já empurra ali.</summary>
        static float DesertWeight(float2 p, in NativeArray<PlanPlace> plan, float taken)
        {
            for (int i = 0; i < plan.Length; i++)
                if (plan[i].Kind == PlaceKind.Desert) return Weight(plan[i].Shape.Far(p), plan[i].Radius) * (1f - math.saturate(taken));
            return 0f;
        }

        /// <summary>O quanto o clima e o chão de um lugar estão longe de um deserto (0: já é um).</summary>
        public static float DesertCost(float2 c, float radius, float2 seedOffset, int coastSide, float2 extent)
        {
            float cost = 0f;
            for (int i = 0; i < 5; i++)
            {
                float2 p = c + (i == 0 ? float2.zero : i == 1 ? new float2(1f, 0f) : i == 2 ? new float2(-1f, 0f) : i == 3 ? new float2(0f, 1f) : new float2(0f, -1f)) * radius * 0.6f;
                float h = BuildWorldMapJob.MacroHeight(p, extent, coastSide, seedOffset);
                TerrainGenerator.Climate(p, math.max(0f, h), seedOffset, out float temperature, out float humidity);
                cost += math.max(0f, WorldPlanRules.DesertTemperature - temperature) + math.max(0f, humidity - WorldPlanRules.DesertHumidity)
                        + math.max(0f, h - WorldPlanRules.DesertHighest) * 0.01f;
            }
            return cost;
        }

        /// <summary>
        /// The relief's push at a point (before erosion): the places' own, then the desert's (kept low,
        /// with no bare rock).
        /// </summary>
        public static float PushRelief(float2 p, float h, in NativeArray<PlanPlace> plan, float2 seedOffset, float cradleAnchor, float forestAnchor, float massifCrest)
        {
            float pushed = PushPlaces(p, h, plan, seedOffset, cradleAnchor, forestAnchor, massifCrest, out float taken);
            float dry = DesertWeight(p, plan, taken);
            if (dry <= 0f) return pushed;
            float low = pushed <= WorldPlanRules.DesertHighest ? pushed
                : WorldPlanRules.DesertHighest + WorldPlanRules.DesertHills * math.tanh((pushed - WorldPlanRules.DesertHighest) / WorldPlanRules.DesertHills);
            return math.lerp(pushed, math.max(low, WorldPlanRules.DesertLowest), dry);
        }

        /// <summary>
        /// The relief's push at a point (before erosion): the cradle and the ancient forest pressed
        /// into low hills round their own height (no walls), the swamp flattened just above the sea,
        /// the massif lifted into a range. The volcano's cone is not this push (H4-6, after erosion).
        /// </summary>
        static float PushPlaces(float2 p, float h, in NativeArray<PlanPlace> plan, float2 seedOffset, float cradleAnchor, float forestAnchor, float massifCrest, out float w)
        {
            int at = PushingAt(p, plan, out w);
            if (at < 0 || w <= 0f) return h;
            switch (plan[at].Kind)
            {
                case PlaceKind.Cradle:
                    return math.lerp(h, cradleAnchor + WorldPlanRules.CradleHills * math.tanh((h - cradleAnchor) / WorldPlanRules.CradleHills), w);
                case PlaceKind.AncientForest:
                {
                    float roll = noise.snoise(p * WorldPlanRules.ForestRollScale + seedOffset * 1.9f + 71.3f) * WorldPlanRules.ForestRoll;
                    return math.lerp(h, forestAnchor + roll + WorldPlanRules.ForestHills * math.tanh((h - forestAnchor) / WorldPlanRules.ForestHills), w);
                }
                case PlaceKind.Swamp:
                {
                    float wave = noise.snoise(p * WorldPlanRules.SwampWaveScale + seedOffset * 2.3f + 19.7f) * 0.5f + 0.5f;
                    float floor = WorldMap.SeaLevel + math.lerp(WorldPlanRules.SwampLow, WorldPlanRules.SwampHigh, wave);
                    return math.lerp(h, floor, w);
                }
                case PlaceKind.FrozenMassif:
                {
                    float range = WorldPlanRules.MassifBase + WorldPlanRules.MassifRise * math.min(1f, Ridge(p, seedOffset) * massifCrest);
                    return math.max(h, math.lerp(h, range, w));
                }
                default:
                    return h;
            }
        }

        /// <summary>The climate's push at a point: temperature and humidity pulled toward the
        /// place's or shifted by it. Inside the cradle the cradle's always holds (no cold, no desert there).</summary>
        public static void PushClimate(float2 p, in NativeArray<PlanPlace> plan, ref float temperature, ref float humidity, out bool inCradle)
        {
            inCradle = false;
            for (int i = 0; i < plan.Length; i++)
            {
                if (plan[i].Kind != PlaceKind.Cradle || !plan[i].Shape.Contains(p)) continue;
                inCradle = true;
                temperature = WorldPlanRules.CradleTemperature;
                humidity = WorldPlanRules.CradleHumidity;
                return;
            }
            int at = PushingAt(p, plan, out float w);
            // As garantias (22/12): o deserto, e o frio do maciço até a encosta baixa dele.
            float dry = DesertWeight(p, plan, w);
            if (dry > 0f)
            {
                temperature = math.lerp(temperature, math.max(temperature, WorldPlanRules.DesertTemperature), dry);
                humidity = math.lerp(humidity, math.min(humidity, WorldPlanRules.DesertHumidity), dry);
            }
            for (int i = 0; i < plan.Length; i++)
            {
                if (plan[i].Kind != PlaceKind.FrozenMassif) continue;
                float cold = 1f - math.smoothstep(plan[i].Radius * WorldPlanRules.ColdWhole, plan[i].Radius * WorldPlanRules.ColdReach, plan[i].Shape.Far(p));
                if (cold > 0f) temperature = math.lerp(temperature, math.min(temperature, WorldPlanRules.ColdTemperature), cold);
            }
            if (at < 0 || w <= 0f) return;
            switch (plan[at].Kind)
            {
                case PlaceKind.Cradle:
                    temperature = math.lerp(temperature, WorldPlanRules.CradleTemperature, w);
                    humidity = math.lerp(humidity, WorldPlanRules.CradleHumidity, w);
                    break;
                case PlaceKind.Swamp:
                    humidity = math.max(humidity + WorldPlanRules.SwampHumidity * w, math.lerp(humidity, WorldPlanRules.SwampWet, w));
                    break;
                case PlaceKind.FrozenMassif:
                    temperature += WorldPlanRules.MassifTemperature * w;
                    break;
                case PlaceKind.AncientForest:
                    temperature = math.lerp(temperature, WorldPlanRules.ForestTemperature, w);
                    humidity = math.max(humidity + WorldPlanRules.ForestHumidity * w, math.lerp(humidity, WorldPlanRules.ForestWet, w));
                    break;
                case PlaceKind.Volcano:
                    temperature += WorldPlanRules.VolcanoTemperature * w;
                    humidity += WorldPlanRules.VolcanoHumidity * w;
                    break;
            }
        }

    }

    /// <summary>
    /// The plan's check after erosion (BASE-4): every place mostly dry land; a river near the
    /// cradle's centre; a way over land from there to each place's edge; the massif above the snow
    /// line; most of the swamp just above the sea. Writes the failed checks' flags to Result[0].
    /// </summary>
    [BurstCompile]
    struct CheckPlanJob : Unity.Jobs.IJob
    {
        [ReadOnly] public NativeArray<float> Height;
        [ReadOnly] public NativeArray<float> Flow;
        [ReadOnly] public NativeArray<int> Downstream;
        [ReadOnly] public NativeArray<PlanPlace> Plan;
        public int2 Size;
        public float MinRiverFlow;
        public NativeArray<int> Result;

        bool Land(int i) => Height[i] >= WorldMap.SeaLevel;

        public void Execute()
        {
            int failures = 0;
            int cradleIndex = -1;
            for (int k = 0; k < Plan.Length; k++)
                if (Plan[k].Kind == PlaceKind.Cradle) cradleIndex = k;
            if (cradleIndex < 0) { Result[0] = WorldPlan.FailLayout; return; }
            PlanPlace cradle = Plan[cradleIndex];

            // 1. Land, and 4. the massif and the swamp.
            for (int k = 0; k < Plan.Length; k++)
            {
                PlanPlace q = Plan[k];
                int2 lo = WorldMap.CellOf(q.Centre - q.Shape.Reach), hi = WorldMap.CellOf(q.Centre + q.Shape.Reach);
                int total = 0, land = 0, low = 0;
                float top = float.MinValue;
                for (int z = lo.y; z <= hi.y; z++)
                for (int x = lo.x; x <= hi.x; x++)
                {
                    var cell = new int2(x, z);
                    if (q.Shape.Far(WorldMap.CellCentre(cell)) > q.Radius) continue;
                    total++;
                    if (math.any(cell < 0) || math.any(cell >= Size)) continue;
                    int i = x + z * Size.x;
                    if (!Land(i)) continue;
                    land++;
                    if (Height[i] < WorldMap.SeaLevel + WorldPlanRules.SwampAbove) low++;
                    top = math.max(top, Height[i]);
                }
                if (total == 0 || land < total * WorldPlanRules.LandShare) failures |= WorldPlan.FailLand;
                if (q.Kind == PlaceKind.FrozenMassif && top <= WorldPlanRules.MassifHeight) failures |= WorldPlan.FailMassif;
                if (q.Kind == PlaceKind.Swamp && (total == 0 || low < total * WorldPlanRules.SwampShare)) failures |= WorldPlan.FailSwamp;
            }

            // 2. A river near the cradle's centre.
            bool river = false;
            {
                int2 lo = math.max(WorldMap.CellOf(cradle.Centre - WorldPlanRules.RiverReach), 0);
                int2 hi = math.min(WorldMap.CellOf(cradle.Centre + WorldPlanRules.RiverReach), Size - 1);
                for (int z = lo.y; z <= hi.y && !river; z++)
                for (int x = lo.x; x <= hi.x && !river; x++)
                {
                    int i = x + z * Size.x;
                    if (math.distance(WorldMap.CellCentre(new int2(x, z)), cradle.Centre) > WorldPlanRules.RiverReach) continue;
                    river = Flow[i] >= MinRiverFlow && Land(i) && Downstream[i] >= 0;
                }
            }
            if (!river) failures |= WorldPlan.FailRiver;

            // 3. Over land from the cradle's centre to every place's edge (rivers are crossed).
            int n = Size.x * Size.y;
            var reached = new NativeArray<byte>(n, Allocator.Temp);
            var queue = new NativeList<int>(n / 4, Allocator.Temp);
            int2 start = math.clamp(WorldMap.CellOf(cradle.Centre), 0, Size - 1);
            int first = start.x + start.y * Size.x;
            if (Land(first)) { reached[first] = 1; queue.Add(first); }
            for (int head = 0; head < queue.Length; head++)
            {
                int i = queue[head];
                int2 c = new int2(i % Size.x, i / Size.x);
                for (int d = 0; d < 4; d++)
                {
                    int2 nc = c + (d == 0 ? new int2(1, 0) : d == 1 ? new int2(-1, 0) : d == 2 ? new int2(0, 1) : new int2(0, -1));
                    if (math.any(nc < 0) || math.any(nc >= Size)) continue;
                    int j = nc.x + nc.y * Size.x;
                    if (reached[j] != 0 || !Land(j)) continue;
                    reached[j] = 1;
                    queue.Add(j);
                }
            }
            for (int k = 0; k < Plan.Length; k++)
            {
                if (k == cradleIndex) continue;
                PlanPlace q = Plan[k];
                int2 lo = math.max(WorldMap.CellOf(q.Centre - q.Shape.Reach), 0), hi = math.min(WorldMap.CellOf(q.Centre + q.Shape.Reach), Size - 1);
                bool way = false;
                for (int z = lo.y; z <= hi.y && !way; z++)
                for (int x = lo.x; x <= hi.x && !way; x++)
                    way = reached[x + z * Size.x] != 0 && q.Shape.Far(WorldMap.CellCentre(new int2(x, z))) <= q.Radius;
                if (!way) failures |= WorldPlan.FailPath;
            }
            reached.Dispose();
            queue.Dispose();
            Result[0] = failures;
        }
    }
}
