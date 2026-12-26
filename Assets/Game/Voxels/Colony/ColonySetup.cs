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
            "Amélia", "Baltasar", "Celeste", "Damião", "Estela", "Feliciano", "Graça", "Horácio", "Isaura", "Jacinto",
            "Laura", "Mateus", "Noémia", "Olavo", "Priscila", "Raimundo", "Serafina", "Tobias", "Valéria", "Xavier",
        };

        /// <summary>For a big village, once every first name is taken: "Aurora do Vale".</summary>
        static readonly string[] Surnames =
        {
            "do Vale", "da Ponte", "do Moinho", "da Colina", "do Bosque", "da Fonte", "do Rio", "da Serra",
        };

        /// <summary>A name nobody in `used` has yet: a first name while any is free, then first name
        /// and surname, then a number (never loops forever, however many are asked for).</summary>
        static string UniqueName(ref Random random, System.Collections.Generic.HashSet<string> used)
        {
            for (int tries = 0; tries < 16; tries++)
            {
                string name = RandomName(ref random);
                if (used.Add(name)) return name;
            }
            foreach (string first in Names) if (used.Add(first)) return first;
            for (int tries = 0; tries < 16; tries++)
            {
                string name = RandomName(ref random) + " " + Surnames[random.NextInt(Surnames.Length)];
                if (used.Add(name)) return name;
            }
            for (int n = 2; ; n++)
            {
                string name = RandomName(ref random) + " " + n;
                if (used.Add(name)) return name;
            }
        }

        static int s_nextId = 1;

        /// <summary>A loaded villager keeps its saved id; new ones are numbered after it.</summary>
        public static void KeepId(int id) => s_nextId = math.max(s_nextId, id + 1);

        public static string RandomName(ref Random random) => Names[random.NextInt(Names.Length)];

        /// <summary>O nome seguinte da lista que ainda não é de ninguém ali (o mesmo, se nenhum sobra).</summary>
        public static string NextFreeName(string name, System.Func<string, bool> taken)
        {
            int from = math.max(0, System.Array.IndexOf(Names, name));
            for (int k = 0; k < Names.Length; k++)
            {
                string other = Names[(from + k) % Names.Length];
                if (!taken(other)) return other;
            }
            return name;
        }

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
        /// <summary>Mark the berry bushes inside an area (the herbalist's ground) for picking.</summary>
        public static int MarkBushesIn(EntityManager em, int3 min, int3 max, int count)
        {
            int3 centre = (min + max) / 2;
            VoxelReader reader = VoxelReader.Create(em);
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            DynamicBuffer<HarvestOrder> orders = em.GetBuffer<HarvestOrder>(Colony.Ensure(em));
            int2 c0 = (int2)math.floor((float2)min.xz / Flora.Grid) - 1, c1 = (int2)math.floor((float2)max.xz / Flora.Grid) + 1;
            var found = BushScanJob.Scan(ctx, c0, c1);
            found.RemoveAll(bush => reader.Block(bush) != BlockIds.BerryBush || bush.x < min.x || bush.x > max.x || bush.z < min.z || bush.z > max.z);
            found.Sort((a, b) => math.lengthsq(a - centre).CompareTo(math.lengthsq(b - centre)));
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
            Entity v = em.CreateEntity(typeof(Villager), typeof(Piece), typeof(VillagerNeeds), typeof(VillagerBody), typeof(VillagerTask),
                typeof(Carrying), typeof(ExtraLoad), typeof(PathStep), typeof(PathState), typeof(QueuedCraft), typeof(VillagerStatus),
                typeof(CraftBag), typeof(ProfessionRequest), typeof(Thought), typeof(HaulGear), typeof(VillagerPolicy), typeof(Lunch), typeof(MealMemory), typeof(MealBuff), typeof(Tastes), typeof(MoodHistory), typeof(TradeExperience), typeof(ToolGrade),
                typeof(VillagerDeed), typeof(VillagerTitles), // deeds are counted mid-task: no adding later
                typeof(VillagerLife), typeof(Bond), // H3-4: likewise for ties and marks
                typeof(Militiaman)); // H2-6: a marca de milícia
            em.SetName(v, name);
            var fixedName = new FixedString32Bytes();
            fixedName.CopyFromTruncated(name);
            em.SetComponentData(v, new Villager
            {
                Name = fixedName,
                Id = s_nextId++,
                Profession = profession,
                Look = look,
                Face = Appearance.FromLook(look),
                CanHaul = true,
                CanBuild = true,
                IsTrader = trader,
                Stats = VillagerStats.FromLook(look),
            });
            em.SetComponentData(v, new VillagerNeeds { Food = 0.8f, Energy = 0.9f, Mood = 0.6f, Health = 1f });
            em.SetComponentData(v, Tastes.Roll(look ^ 0x9E3779B9u));
            em.SetComponentData(v, new VillagerBody { Position = VillagerBody.Centre(feet), Heading = 0f });
            Militia.OnArrived(em, v); // H2-6: Coragem alta, já marcado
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
            /// <summary>Their looks, editable on the embark screen (the attributes stay with Look).</summary>
            public uint Face;
            public Trait Trait;
            public FamilyTrait Lineage;
            public VillagerMerit Merit;
            public VillagerStats Stats => VillagerStats.FromLook(Look);
            /// <summary>A veteran of a former village (new expedition): their trade and experience come along.</summary>
            public bool Veteran;
            public Profession Profession;
            public int Experience;
        }

        /// <summary>One more candidate, for re-rolling a single one on the embark screen.</summary>
        public static Candidate RollOne(uint seed, System.Collections.Generic.IList<Candidate> others)
        {
            var random = new Random(math.max(1u, seed));
            for (int tries = 0; tries < 20; tries++)
            {
                string name = RandomName(ref random);
                bool taken = false;
                foreach (Candidate c in others) taken |= c.Name == name;
                if (taken) continue;
                uint look = random.NextUInt();
                return new Candidate { Name = name, Look = look, Face = Appearance.FromLook(look), Trait = (Trait)random.NextInt(1, Traits.Count) };
            }
            uint fallback = random.NextUInt();
            return new Candidate { Name = RandomName(ref random), Look = fallback, Face = Appearance.FromLook(fallback), Trait = Trait.None };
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
                string name = UniqueName(ref random, used);
                uint look = random.NextUInt();
                list.Add(new Candidate { Name = name, Look = look, Face = Appearance.FromLook(look), Trait = deck[list.Count % deck.Count] });
            }
            return list;
        }

        /// <summary>Where the settlers come from (the Stonehearth's kingdoms, our own): it changes
        /// the kit, the colour of their trousers, a small bonus and a recipe of their own.</summary>
        public enum Origin : byte
        {
            /// <summary>Gente do vale: farmers work a fifth faster; the valley stew.</summary>
            Valley = 0,
            /// <summary>Gente das montanhas: miners dig a fifth faster; more stone; a stone pickaxe.</summary>
            Mountain = 1,
            /// <summary>Gente da costa: traders come more often and pay a little more; more coins.</summary>
            Coast = 2,
        }

        public static string OriginName(Origin o) => o switch
        {
            Origin.Mountain => "Gente das montanhas",
            Origin.Coast => "Gente da costa",
            _ => "Gente do vale",
        };

        public static string OriginDescription(Origin o) => o switch
        {
            Origin.Mountain => "Mineração 20% mais rápida.",
            Origin.Coast => "Mercadores visitam mais vezes e oferecem preços melhores.",
            _ => "Trabalho agrícola 20% mais rápido e receita de ensopado.",
        };

        /// <summary>What an origin adds on top of the chosen kit (items and coins).</summary>
        static void OriginKit(System.Collections.Generic.List<(Item item, int count)> items, Origin o, ref int coins)
        {
            switch (o)
            {
                case Origin.Mountain: items.Add((Item.Stone, 5)); items.Add((Item.Coal, 2)); break;
                case Origin.Coast: coins += 20; break;
                default: items.Add((Item.Grain, 3)); items.Add((Item.Berries, 2)); break;
            }
        }

        /// <summary>The starting kits to choose from (as Stonehearth offers three): what the
        /// first stockpile holds and the coins.</summary>
        public enum StartKit : byte
        {
            /// <summary>The usual mix: food, the first tools, wood and stone.</summary>
            Balanced = 0,
            /// <summary>Plenty of food, fewer tools.</summary>
            Plenty = 1,
            /// <summary>Tools for every trade and more logs, less food.</summary>
            Workshop = 2,
            /// <summary>A purse of coins to trade with, less of the rest.</summary>
            Purse = 3,
        }

        public static string KitName(StartKit kit) => kit switch
        {
            StartKit.Plenty => "Fartura",
            StartKit.Workshop => "Oficina",
            StartKit.Purse => "Bolsa cheia",
            _ => "Equilibrado",
        };

        public static string KitDescription(StartKit kit) => kit switch
        {
            StartKit.Plenty => "Mais comida, menos ferramentas.",
            StartKit.Workshop => "Mais ferramentas e materiais, menos comida.",
            StartKit.Purse => "Mais moedas para negociar, menos provisões.",
            _ => "Comida, ferramentas e materiais para começar.",
        };

        static void FillKit(System.Collections.Generic.List<(Item item, int count)> items, StartKit kit, out int coins)
        {
            items.Add((Item.Workbench, 1));
            items.Add((Item.Saw, 1));
            switch (kit)
            {
                case StartKit.Plenty:
                    coins = 15;
                    items.Add((Item.Bread, 9));
                    items.Add((Item.Berries, 4));
                    items.Add((Item.Apple, 2));
                    items.Add((Item.Log, 4));
                    items.Add((Item.Stone, 2));
                    items.Add((Item.Axe, 1));
                    break;
                case StartKit.Workshop:
                    coins = 15;
                    items.Add((Item.Bread, 4));
                    items.Add((Item.Berries, 2));
                    items.Add((Item.Log, 9));
                    items.Add((Item.Stone, 8));
                    items.Add((Item.Axe, 1));
                    items.Add((Item.Pickaxe, 1));
                    items.Add((Item.Hoe, 1));
                    items.Add((Item.Ladle, 1));
                    break;
                case StartKit.Purse:
                    coins = 65;
                    items.Add((Item.Bread, 4));
                    items.Add((Item.Berries, 2));
                    items.Add((Item.Log, 3));
                    items.Add((Item.Stone, 2));
                    items.Add((Item.Axe, 1));
                    break;
                default:
                    coins = 20;
                    items.Add((Item.Bread, 5));
                    items.Add((Item.Berries, 3));
                    items.Add((Item.Log, 6));
                    items.Add((Item.Stone, 4));
                    items.Add((Item.Axe, 1));
                    items.Add((Item.Pickaxe, 1));
                    items.Add((Item.Hoe, 1));
                    break;
            }
        }

        /// <summary>Everything the first stockpile holds for a kit and an origin, in order, with the
        /// coins (shown on the new-world screen; the same list is put in the stockpile).</summary>
        public static System.Collections.Generic.List<(Item item, int count)> KitContents(StartKit kit, Origin origin, out int coins)
        {
            var items = new System.Collections.Generic.List<(Item item, int count)>();
            FillKit(items, kit, out coins);
            OriginKit(items, origin, ref coins);
            return items;
        }

        /// <summary>Only what an origin adds (items, and extra coins).</summary>
        public static System.Collections.Generic.List<(Item item, int count)> OriginContents(Origin origin, out int coins)
        {
            var items = new System.Collections.Generic.List<(Item item, int count)>();
            coins = 0;
            OriginKit(items, origin, ref coins);
            return items;
        }

        public static Entity StartColony(EntityManager em, int3 banner, uint seed, int villagers = 4,
            System.Collections.Generic.IList<Candidate> settlers = null, StartKit kit = StartKit.Balanced, Origin origin = Origin.Valley)
        {
            Entity colony = Colony.Ensure(em);
            if (!em.HasComponent<ColonyRules>(colony)) em.AddComponent<ColonyRules>(colony);
            em.SetComponentData(colony, new ColonyRules { VillagersDoTheWork = true });
            if (!em.HasComponent<ColonyBanner>(colony)) em.AddComponent<ColonyBanner>(colony);
            em.SetComponentData(colony, new ColonyBanner { Cell = banner });
            em.SetComponentData(colony, new Treasury { Coins = 60 });

            // The kit and settlers take the usual spots when they fit, and the nearest clear ones otherwise.
            var pileSize = new int2(5, 4);
            VoxelReader reader = VoxelReader.Create(em);
            int3 pileMin = PileSpot(ref reader, banner, pileSize);
            Entity pile = StockpileOps.Create(em, pileMin, pileSize);
            DynamicBuffer<StockpileSlot> slots = em.GetBuffer<StockpileSlot>(pile);
            var kitItems = KitContents(kit, origin, out int coins);
            foreach ((Item item, int count) in kitItems) StockpileOps.Deposit(slots, item, count);
            em.SetComponentData(colony, new Treasury { Coins = coins });
            if (em.HasComponent<ColonyOrigin>(colony)) em.SetComponentData(colony, new ColonyOrigin { Origin = origin });
            else em.AddComponentData(colony, new ColonyOrigin { Origin = origin });

            settlers ??= RollCandidates(seed, villagers);
            reader = VoxelReader.Create(em);
            for (int i = 0; i < settlers.Count; i++)
            {
                int3 feet = StandSpot(ref reader, banner + new int3(-1 - i % 2, 0, i / 2 - 1), banner.y);
                Entity v = SpawnVillager(em, settlers[i].Name, feet, Profession.Worker, settlers[i].Look);
                Villager villager = em.GetComponentData<Villager>(v);
                villager.Trait = settlers[i].Trait;
                villager.Lineage = settlers[i].Lineage;
                villager.Merit = settlers[i].Merit;
                if (settlers[i].Face != 0) villager.Face = settlers[i].Face; // as edited on the embark screen
                if (settlers[i].Veteran)
                {
                    // A veteran keeps their trade and what they knew, and brings the tool along.
                    villager.Profession = settlers[i].Profession;
                    villager.Experience = settlers[i].Experience;
                    // A villager was just made (a structural change): the pile's buffer is looked up again.
                    if (Professions.Tool(villager.Profession, out Item tool)) StockpileOps.Deposit(em.GetBuffer<StockpileSlot>(pile), tool, 1);
                }
                em.SetComponentData(v, villager);
                Lives.GiveSurname(em, v);
            }
            MarkNearbyTrees(em, banner, 2, logs: 5);
            ColonyLog.Post(em, "Os primeiros moradores chegaram.", MessageKind.Villager, banner);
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
