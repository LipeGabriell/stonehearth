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

        /// <summary>Mark the trees nearest the banner for chopping, so the first woodcutter has work.</summary>
        public static int MarkNearbyTrees(EntityManager em, int3 banner, int count)
        {
            VoxelReader reader = VoxelReader.Create(em);
            DynamicBuffer<HarvestOrder> orders = em.GetBuffer<HarvestOrder>(Colony.Ensure(em));
            var found = new System.Collections.Generic.List<int3>();
            for (int z = banner.z - 40; z <= banner.z + 40; z++)
            for (int x = banner.x - 40; x <= banner.x + 40; x++)
            for (int y = banner.y - 4; y <= banner.y + 4; y++)
            {
                var v = new int3(x, y, z);
                if (reader.Block(v) == BlockIds.Log && reader.Block(v - new int3(0, 1, 0)) != BlockIds.Log && reader.IsSolid(v - new int3(0, 1, 0)))
                    found.Add(v);
            }
            found.Sort((a, b) => math.lengthsq(a - banner).CompareTo(math.lengthsq(b - banner)));
            int marked = 0;
            foreach (int3 v in found)
            {
                if (marked >= count) break;
                bool known = false;
                for (int i = 0; i < orders.Length; i++) known |= orders[i].Voxel.Equals(v);
                if (known) continue;
                orders.Add(new HarvestOrder { Kind = HarvestKind.Tree, Voxel = v });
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

            Entity pile = StockpileOps.Create(em, banner + new int3(2, 0, -2), new int2(5, 4));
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
                    Hearth.Voxels.Mechanics.MechanicsApi.TryPlace(em, Hearth.Voxels.Mechanics.PartKind.Workbench, banner + new int3(-3, 0, -3), 0, out _);
            }

            settlers ??= RollCandidates(seed, villagers);
            for (int i = 0; i < settlers.Count; i++)
            {
                int3 feet = banner + new int3(-1 - i % 2, 0, i / 2 - 1);
                Entity v = SpawnVillager(em, settlers[i].Name, feet, Profession.Worker, settlers[i].Look);
                Villager villager = em.GetComponentData<Villager>(v);
                villager.Trait = settlers[i].Trait;
                em.SetComponentData(v, villager);
            }
            MarkNearbyTrees(em, banner, 8);
            ColonyLog.Post(em, "Os primeiros moradores chegaram.");
            return pile;
        }
    }
}
