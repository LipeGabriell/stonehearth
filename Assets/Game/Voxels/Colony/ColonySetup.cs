using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Starting a colony and adding villagers.</summary>
    public static class ColonySetup
    {
        static readonly string[] Names =
        {
            "Aurora", "Bento", "Cecília", "Dario", "Elisa", "Fausto", "Glória", "Heitor", "Íris", "Joaquim",
            "Lia", "Matias", "Nina", "Otávio", "Pietra", "Quitéria", "Rosa", "Simão", "Teodora", "Ulisses",
            "Vera", "Zeca", "Benedita", "Caetano", "Dalva", "Emílio", "Flora", "Gaspar", "Helena", "Inácio",
        };

        static int s_nextId = 1;

        public static string RandomName(ref Random random) => Names[random.NextInt(Names.Length)];

        /// <summary>Mark the trees nearest the banner for chopping, so the first woodcutter has work:
        /// one order per standing tree, at its trunk's corner (however many log blocks it has), up
        /// to `count` trees or until they give about `logs` (a big tree gives 10 or 20: a few of
        /// them would fill the stockpile with logs and leave no room for planks). Fruit trees are
        /// left standing (the player can still mark one).</summary>
        public static int MarkNearbyTrees(EntityManager em, int3 banner, int count, int logs = int.MaxValue)
        {
            VoxelReader reader = VoxelReader.Create(em);
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            DynamicBuffer<HarvestOrder> orders = em.GetBuffer<HarvestOrder>(Colony.Ensure(em));
            int2 c0 = (int2)math.floor((float2)(banner.xz - 40) / Flora.Grid), c1 = (int2)math.floor((float2)(banner.xz + 40) / Flora.Grid);
            var found = new System.Collections.Generic.List<TreeSite>();
            // (Each tree on its own, the quick way: its foot log in the world tells it stands; if
            // that log is a neighbour's, felling finds the right tree from it.)
            foreach (TreeSite t in TreeScanJob.Scan(ctx, c0, c1, alone: true))
                if (!t.BearsFruit && reader.IsLoaded(t.Base) && reader.Block(t.Base) == BlockIds.Log) found.Add(t); // standing; fruit trees are spared
            found.Sort((a, b) => math.lengthsq(a.Base - banner).CompareTo(math.lengthsq(b.Base - banner)));
            int marked = 0, wood = 0;
            foreach (TreeSite t in found)
            {
                if (marked >= count || wood >= logs) break;
                bool known = false;
                for (int i = 0; i < orders.Length; i++) known |= orders[i].Voxel.Equals(t.Base);
                if (known) continue;
                orders.Add(new HarvestOrder { Kind = HarvestKind.Tree, Voxel = t.Base });
                marked++;
                wood += t.Logs;
            }
            return marked;
        }

        /// <summary>Mark the fruit trees with fruit on them nearest a spot for picking.</summary>
        public static int MarkNearbyFruitTrees(EntityManager em, int3 around, int count)
        {
            VoxelReader reader = VoxelReader.Create(em);
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            DynamicBuffer<HarvestOrder> orders = em.GetBuffer<HarvestOrder>(Colony.Ensure(em));
            int2 c0 = (int2)math.floor((float2)(around.xz - 40) / Flora.Grid), c1 = (int2)math.floor((float2)(around.xz + 40) / Flora.Grid);
            var found = new System.Collections.Generic.List<TreeSite>();
            var cells = new System.Collections.Generic.List<int3>();
            // (The quick way, each tree on its own: one with fruit hanging in the world is real.)
            foreach (TreeSite t in TreeScanJob.Scan(ctx, c0, c1, alone: true))
            {
                if (!t.BearsFruit || !reader.IsLoaded(t.Base) || reader.Block(t.Base) != BlockIds.Log) continue;
                Flora.FruitCells(t, cells);
                bool any = false;
                foreach (int3 c in cells) any |= reader.Block(c) == BlockIds.Fruit;
                if (any) found.Add(t);
            }
            found.Sort((a, b) => math.lengthsq(a.Base - around).CompareTo(math.lengthsq(b.Base - around)));
            int marked = 0;
            foreach (TreeSite t in found)
            {
                if (marked >= count) break;
                bool known = false;
                for (int i = 0; i < orders.Length; i++) known |= orders[i].Voxel.Equals(t.Base);
                if (known) continue;
                orders.Add(new HarvestOrder { Kind = HarvestKind.Fruit, Voxel = t.Base });
                marked++;
            }
            return marked;
        }

        /// <summary>Mark the berry bushes nearest a spot for picking.</summary>
        public static int MarkNearbyBushes(EntityManager em, int3 around, int count)
        {
            VoxelReader reader = VoxelReader.Create(em);
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            DynamicBuffer<HarvestOrder> orders = em.GetBuffer<HarvestOrder>(Colony.Ensure(em));
            int2 c0 = (int2)math.floor((float2)(around.xz - 40) / Flora.Grid), c1 = (int2)math.floor((float2)(around.xz + 40) / Flora.Grid);
            var found = BushScanJob.Scan(ctx, c0, c1);
            found.RemoveAll(bush => reader.Block(bush) != BlockIds.BerryBush); // picked or built over
            found.Sort((a, b) => math.lengthsq(a - around).CompareTo(math.lengthsq(b - around)));
            int marked = 0;
            foreach (int3 v in found)
            {
                if (marked >= count) break;
                bool known = false;
                for (int i = 0; i < orders.Length; i++) known |= orders[i].Voxel.Equals(v);
                if (known) continue;
                orders.Add(new HarvestOrder { Kind = HarvestKind.Bush, Voxel = v });
                marked++;
            }
            return marked;
        }

        public static Entity SpawnVillager(EntityManager em, string name, int3 feet, Profession profession, uint look, bool trader = false)
        {
            Entity v = em.CreateEntity(typeof(Villager), typeof(VillagerNeeds), typeof(VillagerBody), typeof(VillagerTask),
                typeof(Carrying), typeof(PathStep), typeof(PathState), typeof(QueuedCraft), typeof(VillagerStatus),
                typeof(CraftBag), typeof(ProfessionRequest));
            em.SetName(v, name);
            var fixedName = new FixedString32Bytes();
            fixedName.CopyFromTruncated(name);
            em.SetComponentData(v, new Villager
            {
                Name = fixedName,
                Id = s_nextId++,
                Profession = profession,
                Look = look,
                CanHaul = true,
                CanBuild = true,
                IsTrader = trader,
                Stats = VillagerStats.FromLook(look),
            });
            em.SetComponentData(v, new VillagerNeeds { Food = 0.8f, Energy = 0.9f, Mood = 0.6f, Health = 1f });
            em.SetComponentData(v, new VillagerBody { Position = VillagerBody.Centre(feet), Heading = 0f });
            return v;
        }

        /// <summary>
        /// Start the colony at a banner voxel (feet level, on flat ground): villagers do the work,
        /// a stockpile next to the banner holds the starting kit (food, the first tools, some
        /// wood and stone), and four villagers arrive. Returns the stockpile.
        /// </summary>
        /// <summary>Someone who could join the first settlers: name, looks and trait.</summary>
        public struct Candidate
        {
            public string Name;
            public uint Look;
            public Trait Trait;
            public VillagerStats Stats => VillagerStats.FromLook(Look);
        }

        /// <summary>Settlers to choose the first villagers from (the notebook: roll, then pick four).</summary>
        public static System.Collections.Generic.List<Candidate> RollCandidates(uint seed, int count)
        {
            var random = new Random(seed * 7919u + 13u | 1);
            var list = new System.Collections.Generic.List<Candidate>();
            var used = new System.Collections.Generic.HashSet<string>();
            // Traits dealt from a shuffled deck, so candidates differ.
            var deck = new System.Collections.Generic.List<Trait>();
            for (int t = 1; t < Traits.Count; t++) deck.Add((Trait)t);
            for (int i = deck.Count - 1; i > 0; i--)
            {
                int j = random.NextInt(i + 1);
                (deck[i], deck[j]) = (deck[j], deck[i]);
            }
            while (list.Count < count)
            {
                string name = RandomName(ref random);
                if (!used.Add(name)) continue;
                list.Add(new Candidate { Name = name, Look = random.NextUInt(), Trait = deck[list.Count % deck.Count] });
            }
            return list;
        }

        public static Entity StartColony(EntityManager em, int3 banner, uint seed, int villagers = 4,
            System.Collections.Generic.IList<Candidate> settlers = null)
        {
            Entity colony = Colony.Ensure(em);
            if (!em.HasComponent<ColonyRules>(colony)) em.AddComponent<ColonyRules>(colony);
            em.SetComponentData(colony, new ColonyRules { VillagersDoTheWork = true });
            if (!em.HasComponent<ColonyBanner>(colony)) em.AddComponent<ColonyBanner>(colony);
            em.SetComponentData(colony, new ColonyBanner { Cell = banner });
            em.SetComponentData(colony, new Treasury { Coins = 60 });

            // The player plants the banner wherever the ground holds it, so the kit, the bench and
            // the settlers take the usual spots when they fit and the nearest ones that do when not.
            var pileSize = new int2(5, 4);
            VoxelReader reader = VoxelReader.Create(em);
            int3 pileMin = PileSpot(ref reader, banner, pileSize);
            Entity pile = StockpileOps.Create(em, pileMin, pileSize);
            DynamicBuffer<StockpileSlot> slots = em.GetBuffer<StockpileSlot>(pile);
            StockpileOps.Deposit(slots, Item.Bread, 16);
            StockpileOps.Deposit(slots, Item.Berries, 10);
            StockpileOps.Deposit(slots, Item.Plank, 60);
            StockpileOps.Deposit(slots, Item.Log, 10);
            StockpileOps.Deposit(slots, Item.Stone, 20);
            StockpileOps.Deposit(slots, Item.Axe, 1);
            StockpileOps.Deposit(slots, Item.Pickaxe, 1);
            StockpileOps.Deposit(slots, Item.Hoe, 1);
            StockpileOps.Deposit(slots, Item.Saw, 1);

            // A workbench to start with, so wood can become planks from day one.
            using (var mechanics = em.CreateEntityQuery(typeof(Hearth.Voxels.Mechanics.MechanicsState)))
            {
                if (!mechanics.IsEmpty)
                    PlaceWorkbench(em, ref reader, banner, pileMin, pileSize);
            }

            settlers ??= RollCandidates(seed, villagers);
            reader = VoxelReader.Create(em);
            for (int i = 0; i < settlers.Count; i++)
            {
                int3 feet = StandSpot(ref reader, banner + new int3(-1 - i % 2, 0, i / 2 - 1), banner.y);
                Entity v = SpawnVillager(em, settlers[i].Name, feet, Profession.Worker, settlers[i].Look);
                Villager villager = em.GetComponentData<Villager>(v);
                villager.Trait = settlers[i].Trait;
                em.SetComponentData(v, villager);
            }
            MarkNearbyTrees(em, banner, 8, logs: 30);
            ColonyLog.Post(em, "Os primeiros moradores chegaram.");
            return pile;
        }

        /// <summary>Squares around a spot, nearest ring first (the spot itself is ring 0).</summary>
        static System.Collections.Generic.IEnumerable<int2> Rings(int2 centre, int radius)
        {
            yield return centre;
            for (int r = 1; r <= radius; r++)
            for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
                if (math.max(math.abs(dx), math.abs(dz)) == r)
                    yield return centre + new int2(dx, dz);
        }

        /// <summary>Heights to try around a level: the level, then one up, one down, and so on.</summary>
        static int Level(int y, int k) => y + ((k & 1) == 0 ? k / 2 : -(k + 1) / 2);

        /// <summary>The stockpile's corner: next to the banner on ground that is flat under all of
        /// it (solid below, room above), the nearest such place if the usual one is not.</summary>
        static int3 PileSpot(ref VoxelReader w, int3 banner, int2 size)
        {
            int3 usual = banner + new int3(2, 0, -2);
            if (!w.IsLoaded(banner) || PileFits(ref w, usual, size, banner)) return usual;
            foreach (int2 c in Rings(usual.xz, 10))
            for (int k = 0; k <= 6; k++)
            {
                var min = new int3(c.x, Level(banner.y, k), c.y);
                if (PileFits(ref w, min, size, banner)) return min;
            }
            return usual;
        }

        static bool PileFits(ref VoxelReader w, int3 min, int2 size, int3 banner)
        {
            for (int z = 0; z < size.y; z++)
            for (int x = 0; x < size.x; x++)
            {
                int3 cell = min + new int3(x, 0, z);
                if (cell.x == banner.x && cell.z == banner.z) return false;
                if (!w.IsLoaded(cell) || w.IsSolid(cell) || !w.IsSolid(cell - new int3(0, 1, 0))) return false;
                ushort below = w.Block(cell - new int3(0, 1, 0));
                if (below == BlockIds.Log || below == BlockIds.OakLeaves || below == BlockIds.PineLeaves) return false;
            }
            return true;
        }

        /// <summary>The first workbench: its usual place by the banner, or the nearest one that fits
        /// clear of the banner and the stockpile.</summary>
        static void PlaceWorkbench(EntityManager em, ref VoxelReader w, int3 banner, int3 pileMin, int2 pileSize)
        {
            const Hearth.Voxels.Mechanics.PartKind kind = Hearth.Voxels.Mechanics.PartKind.Workbench;
            int3 usual = banner + new int3(-3, 0, -3);
            if (Hearth.Voxels.Mechanics.MechanicsApi.TryPlace(em, kind, usual, 0, out _) == Hearth.Voxels.Mechanics.PlaceError.None
                || !w.IsLoaded(banner))
                return;
            var cells = new NativeList<int3>(16, Allocator.Temp);
            foreach (int2 c in Rings(usual.xz, 8))
            {
                if (!Nav.TryStandNear(ref w, c, banner.y, 4, out int3 anchor)) continue;
                cells.Clear();
                Hearth.Voxels.Mechanics.PartCatalog.Footprint(kind, anchor, 0, cells);
                bool clear = true;
                foreach (int3 cell in cells)
                {
                    bool inPile = math.all(cell.xz >= pileMin.xz - 1) && math.all(cell.xz <= pileMin.xz + pileSize);
                    bool atBanner = math.abs(cell.x - banner.x) <= 1 && math.abs(cell.z - banner.z) <= 1;
                    clear &= !inPile && !atBanner;
                }
                if (clear && Hearth.Voxels.Mechanics.MechanicsApi.TryPlace(em, kind, anchor, 0, out _) == Hearth.Voxels.Mechanics.PlaceError.None)
                    break;
            }
            cells.Dispose();
        }

        /// <summary>Somewhere a villager can stand: the spot itself, or the nearest walkable one.</summary>
        static int3 StandSpot(ref VoxelReader w, int3 spot, int level)
        {
            if (!w.IsLoaded(spot) || Nav.IsWalkable(ref w, spot)) return spot;
            foreach (int2 c in Rings(spot.xz, 8))
                if (Nav.TryStandNear(ref w, c, level, 4, out int3 feet)) return feet;
            return spot;
        }
    }
}
