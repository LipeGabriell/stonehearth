using System.Collections.Generic;
using Hearth.Voxels;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>The numbers of the predators' ecology: wolf packs that live off the prey of their
    /// territory and bears that keep to theirs.</summary>
    public static class FaunaRules
    {
        public static int Packs(WorldSize size) => size switch { WorldSize.Small => 1, WorldSize.Large => 3, _ => 2 };
        public static int Bears(WorldSize size) => size == WorldSize.Large ? 2 : 1;

        /// <summary>A wolf den lies in the woods at least this far from the banner.</summary>
        public const float PackDenFromBanner = 60f;
        /// <summary>And at least this far from another den and from the orc camp.</summary>
        public const float DenSpacing = 50f;
        public const int PackStart = 3, PackMost = 5;
        /// <summary>The pack's territory around its den, whose regions feed it.</summary>
        public const float PackTerritory = 45f;
        /// <summary>A wolf more every three days, while the territory holds this much prey.</summary>
        public const float GrowthDays = 3f;
        public const int GrowthPrey = 4;
        /// <summary>A hungry pack goes this far from its den after a flock or a lone villager.</summary>
        public const float HungryReach = 90f;
        /// <summary>A lone villager is only a hungry pack's quarry this far from the banner.</summary>
        public const float LoneFromBanner = 20f;
        /// <summary>Nobody else this near: the villager is alone (the radius a fighter or shepherd
        /// protects a flock within, see WildMovementJob).</summary>
        public const float AloneRadius = 8f;
        public const float NewPackMinDays = 10f, NewPackMaxDays = 15f;
        /// <summary>A pack hungry with nothing in reach loses a wolf every three such days, down
        /// to two.</summary>
        public const int StarvingDays = 3, StarvingFewest = 2;
        /// <summary>At night a pack that is not hungry rests this close to its den.</summary>
        public const float DenRestRadius = 3f;

        public const float BearDenFromBanner = 80f;
        /// <summary>A bear never leaves this much ground around its den.</summary>
        public const float BearTerritory = 30f;
        public const float NewBearMinDays = 15f, NewBearMaxDays = 20f;

        /// <summary>Every three days a region over half full of deer sends one or two to a
        /// neighbour that has fewer.</summary>
        public const int MigrationDays = 3;
        public const int MigrantsFewest = 1, MigrantsMost = 2;
        /// <summary>Deer are born in a region only while it holds at least this many.</summary>
        public const int DeerToBreed = 2;

        /// <summary>The woods (Flora.ForestAt above 0) for a wolf den; their heart (above 0.3), or
        /// rocky high ground, for a bear's.</summary>
        public const float Woods = 0f, ThickWoods = 0.3f;
        /// <summary>A villager this near a den finds it (how far a villager on the ground sees).</summary>
        public const float DenSeen = 22f;

        // ------------------------------------------------------------ EXTRA-1 E · male and female

        /// <summary>One wild male covers this many females; with fewer males, fewer births.</summary>
        public const int FemalesPerWildMale = 8;
        /// <summary>Young a day for each covered female. Not in the spec: chosen so a half-full
        /// region of grassland grows back about as fast as it did before sexes (one every other day).</summary>
        public const float RabbitBirthsPerFemale = 0.15f, DeerBirthsPerFemale = 0.15f;
        /// <summary>A sow with her cub in spring goes for whoever comes this near (a bear's own reach is in its sheet).</summary>
        public const float SowWithCubReach = 20f;

        // ------------------------------------------------------------ EXTRA-1 D · the guard wolf

        /// <summary>A guard wolf's measure in a fight (a wild wolf's is in its sheet, Fichas/combate/lutadores/feras.json).</summary>
        public const float WolfHealth = 10f, WolfAttack = 1.5f, WolfDefense = 0.5f;
        /// <summary>A named guard wolf hits this much harder.</summary>
        public const float GuardNamedAttack = 0.5f;
        /// <summary>It fights wild wolves, bears and orcs this near its post, and whoever attacks its
        /// keeper this near the keeper; it keeps within <see cref="GuardLeash"/> of its post.</summary>
        public const float GuardReach = 16f, GuardLeash = 20f;
        /// <summary>An enemy this near the keeper is attacking them.</summary>
        public const float KeeperAttackedReach = 3f;
        /// <summary>Below this share of its health it falls back to its keeper or post.</summary>
        public const float GuardRetreat = 0.3f;
        /// <summary>Health it gets back a day (twice as much the day it is treated with a bandage).</summary>
        public const float GuardHealPerDay = 0.15f, GuardTreatedFactor = 2f;
        /// <summary>Meat it eats a day, brought by its keeper; days without before it leaves.</summary>
        public const int GuardMeatPerDay = 1, GuardStarveDays = 3;
        /// <summary>Seconds to hand it its meat, and to bandage it.</summary>
        public const float GuardFeedSeconds = 2f, GuardTreatSeconds = 10f;
        /// <summary>Guard wolves a keeper can have.</summary>
        public const int GuardsPerKeeper = 2;
        /// <summary>A guard couple at one post has a pup every so many days; it grows up in so many.</summary>
        public const int GuardPupDays = 15, GuardPupGrowDays = 8;
        /// <summary>Days a guard waits at its post for a new keeper before it leaves.</summary>
        public const int GuardKeeperlessDays = 3;
        /// <summary>Two guards this near each other share a post.</summary>
        public const float GuardSamePost = 2f;
    }

    /// <summary>A den: a wolf pack or a bear, counted whether or not its animals have a body.
    /// The animals take a body only where the ground is loaded.</summary>
    [InternalBufferCapacity(0)]
    public struct PredatorLair : IBufferElementData
    {
        /// <summary>1, 2, ...: <see cref="WildAnimal.Lair"/> of its animals.</summary>
        public int Id;
        public WildAnimalKind Kind;
        /// <summary>The den's feet cell (from the generator until the ground there loads).</summary>
        public int3 At;
        /// <summary>Wolves in the pack, or 1 for a bear; 0: the den stands empty.</summary>
        public int Count;
        public bool Hungry;
        public int DaysUnfed;
        public double NextGrowth;
        /// <summary>Empty den: when a new pack or bear moves in.</summary>
        public double ReturnAt;
        /// <summary>Its mark is on the ground; a villager has found it.</summary>
        public bool Marked, Found;
        /// <summary>The last night it howled (night index + 1).</summary>
        public int HowlNight;
        /// <summary>Hungry nights in a row with no flock or lone villager in reach.</summary>
        public int IdleHungryDays;
        /// <summary>Since the last day's meal: it had a quarry in reach; it killed stock (that is the meal).</summary>
        public bool QuarrySeen, AteStock;
        /// <summary>H4-3: os bichos dela (<see cref="FaunaVariant"/>): a matilha de lobos-das-neves, o urso-gigante.</summary>
        public byte Variant;
        /// <summary>Not saved: tonight's quarry of a hungry pack, refreshed every few seconds.</summary>
        public bool Raiding;
        public float3 Quarry;
        /// <summary>Não vai ao save: está atrás de uma presa que se vê (WildFaunaSystem, Hunts).</summary>
        public bool Hunting;

        public float Territory => Variant == FaunaVariant.Giant ? MassifFaunaRules.GiantChase : Kind == WildAnimalKind.Bear ? FaunaRules.BearTerritory : FaunaRules.PackTerritory;
        public float3 Centre => VillagerBody.Centre(At);
    }

    public static class Lairs
    {
        /// <summary>X-006: até quantas células (na maior das duas direções) da célula da toca o modelo
        /// dela chega: o de lobos e o de urso vão a 1,4 bloco do centro (frontier.py).</summary>
        public const int ModelCells = 1;
        /// <summary>X-006: a altura (células) acima e abaixo da toca em que o modelo conta.</summary>
        public const int ModelHeight = 2;
        /// <summary>X-006: a quantas células da toca, para o lado da vila (a boca), os bichos nascem.</summary>
        public const int MouthCells = ModelCells + 2;
        /// <summary>X-006: em repouso, os bichos ficam a partir desta distância do meio da toca (fora do modelo, também nos cantos).</summary>
        public const float RestNear = 2.3f;
        /// <summary>X-006: quantos lugares em volta da boca se tentam por bicho antes de desistir neste passo.</summary>
        public const int SpawnTries = 6;

        /// <summary>X-006: uma célula dentro do modelo da toca (ninguém nasce ali).</summary>
        public static bool InsideModel(int3 den, int3 cell) =>
            math.cmax(math.abs(cell.xz - den.xz)) <= ModelCells && math.abs(cell.y - den.y) <= ModelHeight;

        /// <summary>X-006: o lado da boca: para onde o modelo se vira (o da vila, como em DenArt).</summary>
        public static int2 MouthDirection(int3 den, float2 village) => OrcCamps.Facing(den, village) switch
        {
            1 => new int2(1, 0),
            2 => new int2(0, -1),
            3 => new int2(-1, 0),
            _ => new int2(0, 1),
        };

        public static DynamicBuffer<PredatorLair> Of(EntityManager em, Entity colony) =>
            em.HasBuffer<PredatorLair>(colony) ? em.GetBuffer<PredatorLair>(colony) : em.AddBuffer<PredatorLair>(colony);

        public static bool Find(EntityManager em, Entity colony, int id, out PredatorLair lair)
        {
            lair = default;
            if (id == 0 || !em.HasBuffer<PredatorLair>(colony)) return false;
            foreach (PredatorLair l in em.GetBuffer<PredatorLair>(colony))
                if (l.Id == id) { lair = l; return true; }
            return false;
        }

        public static void Set(EntityManager em, Entity colony, in PredatorLair lair)
        {
            DynamicBuffer<PredatorLair> all = Of(em, colony);
            for (int i = 0; i < all.Length; i++)
                if (all[i].Id == lair.Id) { all[i] = lair; return; }
        }

        /// <summary>A den with its animals (a bear's count is 1).</summary>
        public static int Add(EntityManager em, Entity colony, WildAnimalKind kind, int3 feet, int count, double now)
        {
            // H4-6: matilha de lobos não se instala no território do dragão.
            if (kind == WildAnimalKind.Wolf && Dragon.InTerritory(em, feet)) return -1;
            DynamicBuffer<PredatorLair> all = Of(em, colony);
            int id = 1;
            foreach (PredatorLair l in all) id = math.max(id, l.Id + 1);
            all.Add(new PredatorLair
            {
                Id = id, Kind = kind, At = feet, Count = count,
                NextGrowth = now + FaunaRules.GrowthDays * WorldTime.DayLength,
            });
            return id;
        }

        /// <summary>The dens of a new world, chosen from the generator alone (the ground there need
        /// not be loaded): bears first, then the packs, each away from the others.</summary>
        public static void Place(EntityManager em, Entity colony, int3 banner, double now)
        {
            DynamicBuffer<PredatorLair> created = Of(em, colony);
            using var q = em.CreateEntityQuery(typeof(VoxelWorldConfig));
            if (q.IsEmpty) return;
            VoxelWorldConfig config = q.GetSingleton<VoxelWorldConfig>();
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            WorldSize size = WorldSizes.Scale(config);
            int2 extent = config.WorldSizeInColumns * config.SubchunkSize.xz;
            int2? camp = em.HasComponent<OrcCamp>(colony) ? em.GetComponentData<OrcCamp>(colony).Location : null;
            var random = Random.CreateFromIndex((uint)(config.Seed ^ (config.Seed >> 32)) ^ 0x5EEDu);
            var dens = new List<int2>();
            foreach (PredatorLair l in created) dens.Add(l.At.xz);
            for (int i = 0; i < FaunaRules.Bears(size); i++)
                if (TryPick(WildAnimalKind.Bear, banner.xz, extent, camp, dens, ctx, ref random, out int3 at))
                {
                    Add(em, colony, WildAnimalKind.Bear, at, 1, now);
                    dens.Add(at.xz);
                }
            for (int i = 0; i < FaunaRules.Packs(size); i++)
                if (TryPick(WildAnimalKind.Wolf, banner.xz, extent, camp, dens, ctx, ref random, out int3 at))
                {
                    Add(em, colony, WildAnimalKind.Wolf, at, FaunaRules.PackStart, now);
                    dens.Add(at.xz);
                }
            MassifFauna.PlaceLairs(em, colony, now); // H4-3: a toca do urso-gigante e a matilha do maciço
        }

        const int PlaceTries = 96;

        static bool TryPick(WildAnimalKind kind, int2 banner, int2 extent, int2? camp, List<int2> dens, in TerrainContext ctx, ref Random random, out int3 feet)
        {
            feet = default;
            int margin = 8;
            if (math.any(extent <= margin * 2)) return false;
            for (int attempt = 0; attempt < PlaceTries; attempt++)
            {
                int2 at = random.NextInt2(new int2(margin), extent - margin);
                if (Suits(kind, at, banner, camp, dens, -1, ctx, out feet)) return true;
            }
            return false;
        }

        /// <summary>Whether a column can hold a den of a kind: its ground, and its distances from the
        /// banner, the orc camp and the other dens (but the one at <paramref name="skip"/>).</summary>
        static bool Suits(WildAnimalKind kind, int2 at, int2 banner, int2? camp, List<int2> dens, int skip, in TerrainContext ctx, out int3 feet)
        {
            feet = default;
            bool bear = kind == WildAnimalKind.Bear;
            float fromBanner = bear ? FaunaRules.BearDenFromBanner : FaunaRules.PackDenFromBanner;
            if (math.distance((float2)at, banner) < fromBanner) return false;
            if (!bear)
            {
                if (camp.HasValue && math.distance((float2)at, camp.Value) < FaunaRules.DenSpacing) return false;
                for (int i = 0; i < dens.Count; i++)
                    if (i != skip && math.distance((float2)at, dens[i]) < FaunaRules.DenSpacing) return false;
            }
            TerrainColumn column = TerrainGenerator.Column(at.x, at.y, ctx);
            if (column.WaterTop > column.Surface || column.Beach || column.Boulder) return false;
            float woods = Flora.ForestAt(at, ctx);
            bool fits = bear ? woods >= FaunaRules.ThickWoods || (column.Rocky && !column.SnowCap) : woods >= FaunaRules.Woods;
            if (!fits) return false;
            feet = new int3(at.x, column.Surface + 1, at.y);
            return true;
        }

        /// <summary>Built over: the den moves to the nearest place that suits it.</summary>
        public static bool Move(EntityManager em, Entity colony, ref PredatorLair lair, int3 banner)
        {
            using var q = em.CreateEntityQuery(typeof(VoxelWorldConfig));
            if (q.IsEmpty) return false;
            VoxelWorldConfig config = q.GetSingleton<VoxelWorldConfig>();
            int2 extent = config.WorldSizeInColumns * config.SubchunkSize.xz;
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            int2? camp = em.HasComponent<OrcCamp>(colony) ? em.GetComponentData<OrcCamp>(colony).Location : null;
            var dens = new List<int2>();
            int skip = -1;
            foreach (PredatorLair l in Of(em, colony))
            {
                if (l.Id == lair.Id) skip = dens.Count;
                dens.Add(l.At.xz);
            }
            var reader = VoxelReader.Create(em);
            for (int r = 4; r <= 60; r += 4)
            for (int s = 0; s < 16; s++)
            {
                float angle = s * (math.PI * 2f / 16f);
                int2 at = lair.At.xz + (int2)math.round(new float2(math.cos(angle), math.sin(angle)) * r);
                if (math.any(at < 8) || math.any(at >= extent - 8)) continue;
                if (!Suits(lair.Kind, at, banner.xz, camp, dens, skip, ctx, out int3 feet)) continue;
                if (reader.IsLoaded(feet) && Nav.TryStandNear(ref reader, at, feet.y, 6, out int3 stand))
                {
                    if (BuiltOver(ref reader, stand)) continue;
                    feet = stand;
                }
                lair.At = feet;
                lair.Marked = false;
                return true;
            }
            return false;
        }

        public static bool BuiltOver(ref VoxelReader reader, int3 feet) =>
            reader.IsSolid(feet) || reader.IsSolid(feet + new int3(0, 1, 0)) || reader.IsSolid(feet + new int3(0, 2, 0));

        /// <summary>The den's mark on the ground, once it is loaded: a patch of bare earth for wolves,
        /// of stone for a bear. The den itself is its model (frontier/wolf_den, bear_den), drawn by
        /// the client where the den is marked (DenArt); it puts no block up.</summary>
        public static void Mark(EntityManager em, in PredatorLair lair)
        {
            var reader = VoxelReader.Create(em);
            bool bear = lair.Kind == WildAnimalKind.Bear;
            ushort ground = bear ? BlockIds.Stone : BlockIds.Dirt;
            for (int dx = -1; dx <= 1; dx++)
            for (int dz = -1; dz <= 1; dz++)
            {
                int3 under = lair.At + new int3(dx, -1, dz);
                if (reader.IsSolid(under) && !reader.IsSolid(under + new int3(0, 1, 0))) VoxelWorldBootstrap.RequestEdit(em, under, ground);
            }
        }

        /// <summary>One of its animals died: the den empties when the last one goes, and another
        /// pack or bear moves in some days later.</summary>
        public static void Lost(EntityManager em, Entity colony, int id, double now)
        {
            if (!Find(em, colony, id, out PredatorLair lair) || lair.Count <= 0) return;
            lair.Count--;
            if (lair.Count == 0)
            {
                var random = Random.CreateFromIndex((uint)id * 7919u + (uint)(now * 4.0));
                bool bear = lair.Kind == WildAnimalKind.Bear;
                float days = lair.Variant == FaunaVariant.Giant ? MassifFaunaRules.GiantReturnDays // H4-3: outro ocupa a toca em 20 dias
                    : bear ? random.NextFloat(FaunaRules.NewBearMinDays, FaunaRules.NewBearMaxDays)
                                  : random.NextFloat(FaunaRules.NewPackMinDays, FaunaRules.NewPackMaxDays);
                lair.ReturnAt = now + days * WorldTime.DayLength;
                lair.Hungry = false;
                lair.DaysUnfed = 0;
                lair.Raiding = false;
            }
            Set(em, colony, lair);
        }

        /// <summary>The pack killed a farm animal: that is its meal for the day.</summary>
        public static void Fed(EntityManager em, Entity colony, int id)
        {
            if (!Find(em, colony, id, out PredatorLair lair)) return;
            lair.AteStock = true;
            lair.Hungry = false;
            lair.DaysUnfed = 0;
            lair.IdleHungryDays = 0;
            lair.Raiding = false;
            Set(em, colony, lair);
        }

        /// <summary>Whether a farm animal stands in a pen closed to wild animals: flooding out at its
        /// feet, stopped by anything solid, fences and shut gates, does not get past a pen's size.</summary>
        public static bool PenClosed(EntityManager em, int3 feet)
        {
            VoxelReader w = VoxelReader.Create(em);
            w.Barred = true;
            bool Blocked(int3 c) => w.IsSolid(c) || w.HasObject(c);
            if (Blocked(feet)) return false;
            var seen = new HashSet<int2> { feet.xz };
            var queue = new Queue<int2>();
            queue.Enqueue(feet.xz);
            int2[] sides = { new int2(1, 0), new int2(-1, 0), new int2(0, 1), new int2(0, -1) };
            while (queue.Count > 0)
            {
                int2 at = queue.Dequeue();
                foreach (int2 d in sides)
                {
                    int2 next = at + d;
                    if (seen.Contains(next) || Blocked(new int3(next.x, feet.y, next.y))) continue;
                    seen.Add(next);
                    if (seen.Count > Enclosures.MostCells) return false;
                    queue.Enqueue(next);
                }
            }
            return true;
        }

        /// <summary>An empty den whose time has come: a new pack of three, or a new bear.</summary>
        public static bool Reoccupy(ref PredatorLair lair, double now)
        {
            if (lair.Count > 0 || lair.ReturnAt <= 0 || now < lair.ReturnAt) return false;
            lair.Count = lair.Kind == WildAnimalKind.Bear ? 1 : FaunaRules.PackStart;
            lair.ReturnAt = 0;
            lair.Hungry = false;
            lair.DaysUnfed = 0;
            lair.NextGrowth = now + FaunaRules.GrowthDays * WorldTime.DayLength;
            return true;
        }

        /// <summary>The regions a territory reaches into (inside the world).</summary>
        public static void TerritoryRegions(EntityManager em, float3 centre, float radius, List<int2> regions)
        {
            regions.Clear();
            int2 lo = Regions.Of((int2)math.floor(centre.xz - radius)), hi = Regions.Of((int2)math.floor(centre.xz + radius));
            int2 count = new int2(int.MaxValue);
            using (var q = em.CreateEntityQuery(typeof(VoxelWorldConfig)))
                if (!q.IsEmpty)
                {
                    VoxelWorldConfig c = q.GetSingleton<VoxelWorldConfig>();
                    count = (c.WorldSizeInColumns * c.SubchunkSize.xz + Regions.Size - 1) / Regions.Size;
                }
            for (int x = math.max(0, lo.x); x <= math.min(hi.x, count.x - 1); x++)
            for (int z = math.max(0, lo.y); z <= math.min(hi.y, count.y - 1); z++)
            {
                float2 min = new float2(x, z) * Regions.Size, max = min + Regions.Size;
                float2 nearest = math.clamp(centre.xz, min, max);
                if (math.distancesq(nearest, centre.xz) <= radius * radius) regions.Add(new int2(x, z));
            }
        }

        /// <summary>The prey (deer and rabbits) in a pack's territory.</summary>
        public static int Prey(EntityManager em, Entity colony, in PredatorLair lair, List<int2> regions)
        {
            TerritoryRegions(em, lair.Centre, lair.Territory, regions);
            int prey = 0;
            foreach (int2 r in regions)
            {
                FaunaPopulation p = Fauna.Get(em, colony, r);
                prey += p.Deer + p.Rabbits;
            }
            return prey;
        }

        /// <summary>A day: each pack eats one animal of its territory, or goes hungry; and grows by a
        /// wolf every three days while there is prey enough.</summary>
        public static void Day(EntityManager em, Entity colony, double now)
        {
            if (!em.HasBuffer<PredatorLair>(colony)) return;
            var regions = new List<int2>();
            int n = em.GetBuffer<PredatorLair>(colony).Length;
            for (int i = 0; i < n; i++)
            {
                PredatorLair lair = em.GetBuffer<PredatorLair>(colony)[i];
                if (lair.Kind != WildAnimalKind.Wolf || lair.Count <= 0) continue;
                int prey = Prey(em, colony, lair, regions);
                if (now >= lair.NextGrowth)
                {
                    lair.NextGrowth = now + FaunaRules.GrowthDays * WorldTime.DayLength;
                    if (prey >= FaunaRules.GrowthPrey && lair.Count < FaunaRules.PackMost) lair.Count++;
                }
                bool wasHungry = lair.Hungry;
                bool ate = lair.AteStock;
                if (!ate)
                {
                    int2 best = default;
                    int most = 0;
                    // Só o que passa do piso: a matilha nunca acaba com os bichos de uma região.
                    foreach (int2 r in regions)
                    {
                        FaunaPopulation p = Fauna.Get(em, colony, r);
                        int spare = math.max(0, p.Deer - HuntRules.PreyFloor) + math.max(0, p.Rabbits - HuntRules.PreyFloor);
                        if (spare > most) { most = spare; best = r; }
                    }
                    if (most > 0)
                    {
                        FaunaPopulation p = Fauna.Get(em, colony, best);
                        ate = Fauna.Take(em, colony, best, p.Deer > p.Rabbits);
                    }
                }
                lair.Hungry = !ate;
                lair.DaysUnfed = ate ? 0 : lair.DaysUnfed + 1;
                if (ate) lair.IdleHungryDays = 0;
                else if (wasHungry)
                {
                    // A hungry night with nothing in reach; every third one a wolf goes.
                    lair.IdleHungryDays = lair.QuarrySeen ? 0 : lair.IdleHungryDays + 1;
                    if (lair.IdleHungryDays >= FaunaRules.StarvingDays)
                    {
                        lair.IdleHungryDays = 0;
                        if (lair.Count > FaunaRules.StarvingFewest) lair.Count--;
                    }
                }
                lair.AteStock = false;
                lair.QuarrySeen = false;
                DynamicBuffer<PredatorLair> after = em.GetBuffer<PredatorLair>(colony);
                after[i] = lair;
            }
        }

        /// <summary>The night a moment belongs to (a night that starts at 21h runs into the next day).</summary>
        public static int Night(in WorldTime time) => time.Hour >= 12f ? time.Day : time.Day - 1;

        /// <summary>Where a place lies from the banner, as the log says it.</summary>
        public static string Direction(int3 banner, float3 at)
        {
            float2 d = at.xz - (float2)banner.xz;
            if (math.lengthsq(d) < 1f) return "aqui perto";
            float angle = math.degrees(math.atan2(d.x, d.y)); // 0 north (+z), 90 east (+x)
            int sector = (int)math.round((angle + 360f) % 360f / 45f) % 8;
            return sector switch
            {
                0 => "ao norte", 1 => "a nordeste", 2 => "a leste", 3 => "a sudeste",
                4 => "ao sul", 5 => "a sudoeste", 6 => "a oeste", _ => "a noroeste",
            };
        }
    }
}
