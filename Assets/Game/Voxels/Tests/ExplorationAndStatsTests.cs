using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using Item = Hearth.Voxels.Construction.Item;

namespace Hearth.Voxels.Tests
{
    /// <summary>Villager attributes, and caves hidden until explored plus the cut view.</summary>
    public class ExplorationAndStatsTests
    {
        // ------------------------------------------------------------------ items

        /// <summary>Every item has its own name, colour and value (a missing case logs an error,
        /// which fails the test), the catalog counts them all, and the stock has room for many more.</summary>
        [Test]
        public void EveryItem_HasItsOwnEntry_AndTheStockHasRoomForMore()
        {
            var items = (Hearth.Voxels.Construction.Item[])System.Enum.GetValues(typeof(Hearth.Voxels.Construction.Item));
            Assert.AreEqual((int)items[items.Length - 1] + 1, Hearth.Voxels.Construction.ItemCatalog.Count, "ItemCatalog.Last is the last item");
            Assert.AreEqual(Hearth.Voxels.Construction.ItemCatalog.Count, Hearth.Voxels.Construction.ColonyStock.ItemCount);
            var names = new HashSet<string>();
            foreach (var item in items)
            {
                string name = Hearth.Voxels.Construction.ItemCatalog.Name(item);
                Assert.IsTrue(names.Add(name), $"{item} has a name of its own, not {name}");
                Hearth.Voxels.Construction.ItemCatalog.Color(item);
                Assert.Greater(Hearth.Voxels.Construction.ItemCatalog.Value(item), 0, $"{item} is worth something");
            }
            var stock = new Hearth.Voxels.Construction.ColonyStock();
            stock.Set((Hearth.Voxels.Construction.Item)32, 5);
            stock.Add((Hearth.Voxels.Construction.Item)100, 2);
            Assert.AreEqual(5, stock.Get((Hearth.Voxels.Construction.Item)32), "item 32 fits");
            Assert.AreEqual(2, stock.Get((Hearth.Voxels.Construction.Item)100));
        }

        /// <summary>Piles grow with the count: more items never show fewer models, a full cell of
        /// logs stands in more rows than a few, and the strongbox shows 0 to 3 coin piles.</summary>
        [Test]
        public void Piles_GrowWithTheirCount_InTheirOwnShape()
        {
            var places = new List<StackPlace>();
            foreach (StackStyle style in System.Enum.GetValues(typeof(StackStyle)))
            {
                int last = 0;
                for (int count = 1; count <= Stockpile.SlotCapacity; count++)
                {
                    int n = StackLayout.Models(style, count);
                    Assert.GreaterOrEqual(n, last, $"{style}: {count} items show no fewer models than {count - 1}");
                    last = n;
                }
                Assert.AreEqual(StackLayout.MostModels(style), last, $"{style}: a full cell shows them all");
            }
            int Layers(int count)
            {
                StackLayout.Layout(StackStyle.Pyramid, count, places);
                int top = 0;
                foreach (StackPlace p in places) top = math.max(top, p.Layer);
                return top + 1;
            }
            Assert.Greater(Layers(20), Layers(4), "twenty logs make more rows than four");
            Assert.AreEqual(StackStyle.Pyramid, StackLayout.StyleOf(Hearth.Voxels.Construction.Item.Log));
            Assert.AreEqual(0, StackLayout.CoinPiles(10));
            Assert.AreEqual(1, StackLayout.CoinPiles(60));
            Assert.AreEqual(2, StackLayout.CoinPiles(250));
            Assert.AreEqual(3, StackLayout.CoinPiles(9000));
        }

        [Test]
        public void EveryTrait_HasItsOwnName_AndNoneIsHarmful()
        {
            var names = new HashSet<string>();
            foreach (Trait t in System.Enum.GetValues(typeof(Trait)))
            {
                Assert.IsTrue(names.Add(Traits.Name(t)), $"{t} has a name of its own");
                Assert.IsNotEmpty(Traits.Description(t));
            }
            Assert.AreEqual(Traits.Count, names.Count, "Traits.Count counts them all");
            // The weather and a cold may weigh a little (the notebook: a light thought, never more);
            // everything else from the traits on is a good thought.
            var mild = new HashSet<ThoughtKind> { ThoughtKind.ColdOutside, ThoughtKind.HasACold };
            // H3-4: what happens to one's people weighs, exactly as the spec gives it (and no more).
            var lives = new Dictionary<ThoughtKind, int>
            {
                { ThoughtKind.RemembersCaptivity, -5 }, { ThoughtKind.FarFromFriend, -4 }, { ThoughtKind.LostAFriend, -10 },
                { ThoughtKind.FarFromFamily, -8 }, { ThoughtKind.FamilyMourning, -15 },
                // EXTRA-1: a named animal sold or slaughtered, or killed.
                { ThoughtKind.AnimalTaken, -5 }, { ThoughtKind.LostAnAnimal, -8 },
                // H2-1: left an outpost for hunger (the value is provisional: the spec gives none).
                { ThoughtKind.StarvedAtPost, OutpostRules.StarvedAtPostMood },
                // H4-1: na caverna fora do claro.
                { ThoughtKind.InTheDark, -5 },
                // H1-4: the banner out of its place.
                { ThoughtKind.LostTheBanner, -15 },
                // H2-4: the outpost was taken by the orcs ("Perdemos [posto]", −10 for 3 days).
                { ThoughtKind.LostPost, OutpostRules.LostPostMood },
                // H2-6: mais de 4 horas na milícia convocada.
                { ThoughtKind.LongVigil, MilitiaRules.LongVigilMood },
                // H3-2: a vila vizinha de onde veio virou inimiga.
                { ThoughtKind.HomelandAtWar, DiplomacyRules.HomelandMood },
                // H4-3: o frio ("Com frio" e "Gelando").
                { ThoughtKind.ColdOutside, -5 }, { ThoughtKind.Freezing, -10 },
                // H4-6: o dragão vencido (para todos) e o sopro sobre a vila.
                { ThoughtKind.DragonSlain, DragonRules.SlayerThought }, { ThoughtKind.DragonFire, -10 },
                // H3-3: tempos incertos (reforma, rei sem herdeiro), decreto duro (o valor base; o Mutirão põe −5), promessa quebrada.
                { ThoughtKind.UncertainTimes, GovernmentRules.UnrestMood }, { ThoughtKind.HardDecree, GovernmentRules.RationingMood },
                { ThoughtKind.PromiseBroken, -GovernmentRules.PromiseMood },
                // H4-4: enjoado (Miasma de 50 a 99).
                { ThoughtKind.Nauseous, SwampRules.NauseousMood },
                // H4-7: a terra tremeu (sinais da erupção) e a cinza no ar (−3 cada).
                { ThoughtKind.EarthShook, -3 }, { ThoughtKind.AshInTheAir, -3 },
                // H4-6 Fúria Vulcânica: o rugido do dragão (valor de teste).
                { ThoughtKind.DragonRoar, -6 },
                // BASE-6: a febre e a podridão com o seu pensamento, no mesmo peso do resfriado (que as duas mostravam).
                { ThoughtKind.HasAFever, -4 }, { ThoughtKind.HasRot, -4 },
            };
            foreach (ThoughtKind k in System.Enum.GetValues(typeof(ThoughtKind)))
            {
                if (k < ThoughtKind.EnjoyingSolitude) continue;
                if (lives.TryGetValue(k, out int weight))
                {
                    Assert.AreEqual(weight, Thoughts.Value(k), $"{k}");
                    continue;
                }
                if (k == ThoughtKind.Mourning)
                {
                    // Grief for someone the orcs killed: heavy, but it passes.
                    Assert.Less(Thoughts.Value(k), 0);
                    Assert.Greater(Thoughts.DurationDays(k), 0f, "mourning passes");
                    continue;
                }
                if (mild.Contains(k)) Assert.GreaterOrEqual(Thoughts.Value(k), -5, $"{k}: only a light thought");
                else Assert.Greater(Thoughts.Value(k), 0, $"{k}: trait thoughts are only good ones");
            }
        }

        [TestCase(Hearth.Voxels.Construction.SiteStatus.Complete)]
        [TestCase(Hearth.Voxels.Construction.SiteStatus.Building)]
        public void BuildingView_TakesOffTheRoof_ThenTheWalls_ThenPutsThemBack(Hearth.Voxels.Construction.SiteStatus status)
        {
            using var world = new Unity.Entities.World("BuildingView");
            EntityManager em = world.EntityManager;
            Entity site = em.CreateEntity(typeof(Hearth.Voxels.Construction.ConstructionSite));
            em.SetComponentData(site, new Hearth.Voxels.Construction.ConstructionSite { Status = status });
            DynamicBuffer<Hearth.Voxels.Construction.BuildTask> tasks = em.AddBuffer<Hearth.Voxels.Construction.BuildTask>(site);
            void Add(int y, Hearth.Voxels.Construction.BuildStage stage) =>
                tasks.Add(new Hearth.Voxels.Construction.BuildTask { Voxel = new int3(5, y, 5), Block = BlockIds.Planks, Stage = stage, Done = true });
            Add(10, Hearth.Voxels.Construction.BuildStage.Foundation);
            Add(11, Hearth.Voxels.Construction.BuildStage.Walls);
            Add(12, Hearth.Voxels.Construction.BuildStage.Walls);
            Add(13, Hearth.Voxels.Construction.BuildStage.Walls);
            Add(14, Hearth.Voxels.Construction.BuildStage.Roof);
            try
            {
                BuildingViewMode mode = BuildingView.Next(BuildingViewMode.Whole);
                Assert.AreEqual(BuildingViewMode.NoRoof, mode, "first V: no roofs");
                BuildingView.Set(em, mode);
                Assert.IsTrue(BuildingView.Hides(new int3(5, 14, 5)), "the roof is off");
                Assert.IsFalse(BuildingView.Hides(new int3(5, 13, 5)), "the walls stay");

                mode = BuildingView.Next(mode);
                Assert.AreEqual(BuildingViewMode.LowWalls, mode, "second V: low walls");
                BuildingView.Set(em, mode);
                Assert.IsTrue(BuildingView.Hides(new int3(5, 13, 5)));
                Assert.IsTrue(BuildingView.Hides(new int3(5, 12, 5)));
                Assert.IsFalse(BuildingView.Hides(new int3(5, 11, 5)), "the first row of the walls stays");
                Assert.IsFalse(BuildingView.Hides(new int3(5, 10, 5)), "and the floor");

                mode = BuildingView.Next(mode);
                Assert.AreEqual(BuildingViewMode.Whole, mode, "third V: back to normal");
                BuildingView.Set(em, mode);
                Assert.IsFalse(BuildingView.Hides(new int3(5, 14, 5)));
                Assert.IsFalse(BuildingView.Active);
            }
            finally
            {
                BuildingView.Dispose();
            }
        }

        [Test]
        public void Keys_CanBeChanged_ConflictsSwap_AndTheChoiceIsKept()
        {
            var map = new KeyMap();
            Assert.AreEqual("C", map.Get(GameAction.Citizens), "today's keys are the defaults");
            var seen = new HashSet<string>();
            foreach (GameAction a in System.Enum.GetValues(typeof(GameAction)))
            {
                Assert.IsTrue(seen.Add(map.Get(a)), $"{a}: no two actions share a default key");
                Assert.IsNotEmpty(KeyMap.Label(a));
            }

            // Citizens from C to N: N was "show all names", which takes C instead (and says so).
            GameAction? taken = map.Set(GameAction.Citizens, "N");
            Assert.AreEqual(GameAction.Names, taken, "the conflict is reported");
            Assert.AreEqual("N", map.Get(GameAction.Citizens));
            Assert.AreEqual("C", map.Get(GameAction.Names), "the two swapped");

            KeyMap again = KeyMap.Load(map.Save());
            Assert.AreEqual("N", again.Get(GameAction.Citizens), "kept in the preferences text");
            Assert.AreEqual("C", again.Get(GameAction.Names));
            Assert.AreEqual("I", again.Get(GameAction.City), "the rest stays at the defaults");
            Assert.AreEqual("1", KeyMap.KeyLabel("Digit1"));
            Assert.AreEqual("[", KeyMap.KeyLabel("LeftBracket"));

            again.Reset();
            Assert.AreEqual("C", again.Get(GameAction.Citizens));
            Assert.AreEqual("", again.Save(), "nothing to keep when everything is the default");
            Assert.AreEqual("I", KeyMap.Load("City=;Nonsense=X;=Y").Get(GameAction.City), "rubbish is ignored");
        }

        [Test]
        public void PinnedItems_AreKept_UpToSix_AndUnpinAgain()
        {
            var pins = ItemPins.Parse("");
            Assert.IsTrue(ItemPins.Toggle(pins, Item.Log));
            Assert.IsTrue(ItemPins.Toggle(pins, Item.Bread));
            Assert.AreEqual(new[] { Item.Log, Item.Bread }, pins.ToArray());
            // Kept as text in the preferences, and read back the same.
            List<Item> again = ItemPins.Parse(ItemPins.Format(pins));
            Assert.AreEqual(pins, again);
            Assert.IsTrue(ItemPins.Toggle(again, Item.Log), "a second click unpins");
            Assert.AreEqual(new[] { Item.Bread }, again.ToArray());

            for (int i = 0; again.Count < ItemPins.Max; i++)
                if ((Item)i != Item.Bread) ItemPins.Toggle(again, (Item)i);
            Assert.IsFalse(ItemPins.Toggle(again, Item.ApplePie), "no seventh pin");
            Assert.AreEqual(ItemPins.Max, again.Count);

            // Rubbish or items that no longer exist in an old preferences text are dropped.
            Assert.AreEqual(new[] { Item.Stone }, ItemPins.Parse("x, 999, -1, 2, 2").ToArray());
        }

        [Test]
        public void ChangingTheLooks_KeepsTheAttributes_AndOldSavesKeepTheirColours()
        {
            const uint look = 123456789u;
            uint face = Appearance.FromLook(look);
            uint redder = Appearance.With(face, hair: Appearance.Hairs - 1);
            Assert.AreEqual(Appearance.Hairs - 1, Appearance.Hair(redder));
            Assert.AreEqual(Appearance.Style(face), Appearance.Style(redder), "only the hair changed");
            var villager = new Hearth.Village.Villager { Look = look, Face = redder };
            Assert.AreEqual(VillagerStats.FromLook(look), VillagerStats.FromLook(villager.Look), "the attributes come from the look, not the face");
            Assert.AreEqual(redder, villager.VisualLook);

            // A villager from an older save has no face: the looks are derived as they always were.
            var old = new Hearth.Village.Villager { Look = look };
            Assert.AreEqual(look, old.VisualLook);
            Assert.AreEqual((int)((look >> 4) % Appearance.OldHairs), Appearance.Hair(old.VisualLook));

            int reds = 0;
            for (uint l = 1; l < 2000; l++) if (Appearance.Hair(Appearance.FromLook(l * 2654435761u)) >= Appearance.OldHairs) reds++;
            Assert.Greater(reds, 50, "red hair turns up among new villagers");
        }

        // ------------------------------------------------------------------ attributes

        [Test]
        public void Stats_FollowTheMainStatsPlusABonus_AndVary()
        {
            var best = new HashSet<Profession>();
            for (uint look = 1; look < 400; look++)
            {
                VillagerStats s = VillagerStats.FromLook(look * 2654435761u);
                Assert.AreEqual(13, s.Mind + s.Body + s.Spirit, "everyone gets the same number of points");
                for (int i = 0; i < VillagerStats.Count; i++) Assert.That(s[i], Is.InRange(1, VillagerStats.MaxMain));
                Assert.That(s.Diligence - 10 * s.Mind, Is.InRange(1, 9));
                Assert.That(s.Curiosity - 10 * s.Mind, Is.InRange(1, 9));
                Assert.That(s.Muscle - 10 * s.Body, Is.InRange(1, 9));
                Assert.That(s.Stamina - 10 * s.Body, Is.InRange(1, 9));
                Assert.That(s.Speed - 77 - 3 * s.Body, Is.InRange(0, 5));
                Assert.That(s.Courage - 10 * s.Spirit, Is.InRange(1, 9));
                Assert.That(s.Willpower - 10 * s.Spirit, Is.InRange(1, 9));
                Assert.That(s.Compassion - 10 * s.Spirit, Is.InRange(1, 9));
                Assert.AreEqual(s.Stamina, s.MaxHealth, "one hit point per point of stamina");
                Assert.AreEqual(s.Muscle, VillagerStats.FromLook(look * 2654435761u).Muscle, "same looks, same stats");
                best.Add(s.BestProfession());
            }
            Assert.GreaterOrEqual(best.Count, 4, "different people suit different professions");
        }

        [Test]
        public void Stats_ChangeHowFastEachJobGoes()
        {
            var strong = new VillagerStats { Mind = 1, Body = 6, Spirit = 3, MuscleBonus = 9 };
            var clever = new VillagerStats { Mind = 6, Body = 1, Spirit = 3, MuscleBonus = 1 };
            Assert.Greater(strong.ForTask(TaskKind.Chop), clever.ForTask(TaskKind.Chop));
            Assert.Greater(strong.ForTask(TaskKind.Mine), clever.ForTask(TaskKind.Mine));
            Assert.Greater(clever.ForTask(TaskKind.Craft), strong.ForTask(TaskKind.Craft));
            Assert.Greater(strong.WalkFactor, clever.WalkFactor, "body makes villagers quicker on their feet");
            Assert.AreEqual(1f, VillagerStats.FromMain(3), 1e-5f, "an average main stat changes nothing");
            Assert.AreEqual(1f, VillagerStats.FromAttribute(35), 1e-5f, "an average attribute changes nothing");
            Assert.AreEqual(Profession.Knight, strong.BestProfession());
            Assert.AreEqual(Profession.Carpenter, new VillagerStats { Mind = 6, Body = 1, Spirit = 3, DiligenceBonus = 9 }.BestProfession());
        }

        // ------------------------------------------------------------------ hidden faces

        [Test]
        public void BlockColours_StayClearOfTheStrataBands_AndTheUnknownColour()
        {
            Assert.LessOrEqual(BlockIds.Count * 3, BlockCatalog.StrataBase, "three colours a block, below the strata bands");
            Assert.Less(BlockCatalog.StrataIndex(BlockIds.SandstoneDark, 2), BlockCatalog.UnknownIndex(BlockFace.Top));
        }

        [Test]
        public void Seasons_FollowTheDays_AndWinterRestsTheFields()
        {
            WorldTime At(int day, float hour) => new WorldTime { Seconds = WorldTime.DayLength * (day - 1 + hour / 24.0) };
            Assert.AreEqual(Season.Spring, At(1, 10).Season);
            Assert.AreEqual(Season.Spring, At(6, 10).Season);
            Assert.AreEqual(Season.Summer, At(7, 10).Season, "day 7 is summer");
            Assert.AreEqual(Season.Winter, At(19, 10).Season);
            Assert.AreEqual(Season.Spring, At(25, 10).Season, "and round again");
            Assert.AreEqual(0f, Seasons.Growth(Season.Winter));
            Assert.IsFalse(Seasons.CanSow(Season.Winter));
            Assert.IsTrue(At(19, 19.5f).IsNight, "winter nights come early");
            Assert.IsFalse(At(7, 21.5f).IsNight, "summer evenings are long");
            Assert.IsTrue(At(1, 21.5f).IsNight, "spring: from nine");
            Assert.Greater(Seasons.DryHours(Season.Summer).x, Seasons.DryHours(Season.Spring).x, "spring rains more often");
        }

        [Test]
        public void TheForecast_MatchesTheWeatherThatComes_AndSnowOnlyFallsInWinter()
        {
            const float Hour = WorldTime.DayLength / 24f;
            int checkedDays = 0, snowOutOfWinter = 0, snowInWinter = 0;
            var w = new Weather { Until = 10 * Hour, Seed = 0x9E3779B9u };
            var forecast = new WeatherKind[3];
            double t = 0;
            for (int day = 0; day < 48; day++)
            {
                double morning = day * WorldTime.DayLength;
                // Bring the weather up to this morning, then tell the next three days.
                while (w.Until <= morning) WeatherSystem.Advance(ref w, w.Until);
                WeatherSystem.Forecast(w, morning, forecast);
                // Live the three days and see what they were, by the same rule.
                Weather live = w;
                var seen = new WeatherKind[3];
                var wetSeen = new bool[3];
                double at = morning;
                for (int step = 0; step < 3 * 24 * 60; step++, at += Hour / 60)
                {
                    while (live.Until <= at) WeatherSystem.Advance(ref live, live.Until);
                    int d = (int)((at - morning) / WorldTime.DayLength);
                    double hour = (at - morning - d * WorldTime.DayLength) / Hour;
                    bool wet = live.Raining || live.Kind == WeatherKind.Snow || live.Kind == WeatherKind.Blizzard;
                    if (live.Kind == WeatherKind.Snow)
                    {
                        if (new WorldTime { Seconds = at }.Season == Season.Winter) snowInWinter++;
                        else snowOutOfWinter++;
                    }
                    if (hour >= 6 && hour < 20 && wet)
                    {
                        if (!wetSeen[d] || Rank(live.Kind) > Rank(seen[d])) seen[d] = live.Kind;
                        wetSeen[d] = true;
                    }
                    else if (System.Math.Abs(hour - 12) < 1e-6 && !wetSeen[d]) seen[d] = live.Kind;
                }
                for (int d = 0; d < 3; d++)
                {
                    if (!wetSeen[d] && IsWetKind(seen[d])) continue;
                    Assert.AreEqual(seen[d], forecast[d], $"day {day + 1} + {d}: the forecast told {forecast[d]}, it was {seen[d]}");
                    checkedDays++;
                }
            }
            Assert.Greater(checkedDays, 100);
            Assert.AreEqual(0, snowOutOfWinter, "snow only in winter");
            Assert.Greater(snowInWinter, 0, "and some in winter");

            static int Rank(WeatherKind k) => k == WeatherKind.Blizzard ? 4 : k == WeatherKind.Storm ? 3 : k == WeatherKind.Snow ? 2 : k == WeatherKind.Rain ? 1 : 0;
            static bool IsWetKind(WeatherKind k) => k == WeatherKind.Rain || k == WeatherKind.Storm || k == WeatherKind.Snow || k == WeatherKind.Blizzard;
        }

        [Test]
        public void Spring_RainsMoreThanSummer_OverFortyDays()
        {
            _world = new Unity.Entities.World("Seasons");
            _em = _world.EntityManager;
            Entity colony = Hearth.Voxels.Construction.Colony.Ensure(_em);
            WeatherSystem weather = _world.CreateSystemManaged<WeatherSystem>();
            var rainHours = new float[4];
            for (int h = 0; h < 40 * 24 * 4; h++)
            {
                var time = new WorldTime { Seconds = h * WorldTime.DayLength / 96.0 }; // quarter hours
                _em.SetComponentData(colony, time);
                weather.Update();
                if (WeatherSystem.IsRaining(_em)) rainHours[(int)time.Season] += 0.25f;
            }
            UnityEngine.Debug.Log($"[Seasons] rain hours in 40 days: spring {rainHours[0]}, summer {rainHours[1]}, autumn {rainHours[2]}, winter {rainHours[3]}");
            Assert.Greater(rainHours[0], rainHours[1], "spring is wetter than summer");
        }

        [Test]
        public void HiddenFace_IsDrawnInTheUnknownColour()
        {
            var size = new int3(4, 4, 4);
            int3 ps = GreedyMesher.PaddedSize(size);
            var padded = new NativeArray<ushort>(ps.x * ps.y * ps.z, Allocator.Temp);
            var hidden = new NativeArray<bool>(padded.Length, Allocator.Temp);
            padded[GreedyMesher.PaddedIndex(new int3(1, 1, 1), size)] = BlockIds.Stone;
            hidden[GreedyMesher.PaddedIndex(new int3(1, 2, 1), size)] = true; // only the space above is unexplored
            var blocks = BlockCatalog.CreateDefault(Allocator.Temp);
            var vertices = new NativeList<VoxelVertex>(Allocator.Temp);
            var indices = new NativeList<uint>(Allocator.Temp);
            GreedyMesher.Build(padded, hidden, size, ref blocks.Value, vertices, indices);
            int unknown = 0;
            foreach (VoxelVertex v in vertices)
                if (math.all(math.abs(v.Uv - UvOf(BlockCatalog.UnknownIndex(BlockFace.Top))) < 1e-5f)) unknown++;
            Assert.AreEqual(24, vertices.Length);
            Assert.AreEqual(4, unknown, "just the top face looks into the unexplored space");
            blocks.Dispose();
        }

        static float2 UvOf(int index) => new float2(
            (index % BlockCatalog.PaletteWidth + 0.5f) / BlockCatalog.PaletteWidth,
            (index / BlockCatalog.PaletteWidth + 0.5f) / BlockCatalog.PaletteHeight);

        // ------------------------------------------------------------------ a cave in a world

        Unity.Entities.World _world;
        EntityManager _em;
        SystemHandle _streaming, _edit;
        SubchunkRenderSystem _render;

        static readonly int3 CaveSub = new int3(1, -8, 1);
        static readonly int3 RoofSub = new int3(1, -7, 1);
        static readonly int3 CaveMin = new int3(20, -124, 20);
        static readonly int3 CaveMax = new int3(22, -122, 22);

        void CreateWorldWithCave()
        {
            _world = new Unity.Entities.World("ExplorationTests");
            _em = _world.EntityManager;
            _world.CreateSystem<BlockRegistrySystem>();
            _streaming = _world.CreateSystem<SubchunkStreamingSystem>();
            _edit = _world.CreateSystem<VoxelEditSystem>();
            _render = _world.CreateSystemManaged<SubchunkRenderSystem>();
            var config = VoxelWorldBootstrap.DefaultConfig(5);
            config.WorldSizeInColumns = new int2(4, 4);
            VoxelWorldBootstrap.CreateWorld(_em, config);
            // Deep rock (stone for any seed), with more rock above it: a cave nobody has seen.
            VoxelWorldBootstrap.RequestLoad(_em, CaveSub);
            VoxelWorldBootstrap.RequestLoad(_em, RoofSub);
            Tick();
            for (int x = CaveMin.x; x <= CaveMax.x; x++)
            for (int y = CaveMin.y; y <= CaveMax.y; y++)
            for (int z = CaveMin.z; z <= CaveMax.z; z++)
                VoxelWorldBootstrap.RequestEdit(_em, new int3(x, y, z), BlockIds.Air);
            Tick();
            Tick();
        }

        [TearDown]
        public void TearDown()
        {
            ViewSlice.Reset();
            if (_world != null && _world.IsCreated)
                _world.Dispose();
            _world = null;
        }

        void Tick()
        {
            _streaming.Update(_world.Unmanaged);
            _edit.Update(_world.Unmanaged);
            _render.Update();
        }

        /// <summary>Vertices drawn in the unknown colour, optionally only where <paramref name="where"/> holds
        /// (positions local to the subchunk).</summary>
        int UnknownVertices(int3 coord, System.Func<Vector3, bool> where = null)
        {
            Assert.IsTrue(_render.TryGetMesh(coord, out Mesh mesh), $"no mesh for {coord}");
            var unknown = new List<Vector2>();
            for (int f = 0; f < 3; f++) unknown.Add((Vector2)(float2)UvOf(BlockCatalog.UnknownIndex((BlockFace)f)));
            int count = 0;
            Vector2[] uvs = mesh.uv;
            Vector3[] positions = mesh.vertices;
            for (int i = 0; i < uvs.Length; i++)
            {
                if (where != null && !where(positions[i])) continue;
                foreach (Vector2 u in unknown)
                    if ((uvs[i] - u).sqrMagnitude < 1e-8f) count++;
            }
            return count;
        }

        /// <summary>On the walls of the cave (local coordinates of the cave's box).</summary>
        static bool InCave(Vector3 p)
        {
            Vector3 min = (float3)(CaveMin - CaveSub * 16);
            Vector3 max = (float3)(CaveMax - CaveSub * 16 + 1);
            return p.x >= min.x - 1e-4f && p.x <= max.x + 1e-4f && p.y >= min.y - 1e-4f && p.y <= max.y + 1e-4f
                && p.z >= min.z - 1e-4f && p.z <= max.z + 1e-4f;
        }

        /// <summary>Cutting the view floor by floor: up from no cut shows the ground floor, Shift
        /// steps a floor, past the tallest building the cut goes; down goes under the ground.</summary>
        [Test]
        public void ViewCut_StepsThroughTheFloors_AndUnderTheGround()
        {
            const int surface = 10, top = 22;
            int up = ViewSlice.Step(ViewSlice.Off, surface, +1, false, top);
            Assert.AreEqual(surface + 1, up, "up from no cut: just above the ground");
            Assert.AreEqual("Térreo", ViewSlice.Describe(up, surface));
            Assert.AreEqual(up + 1, ViewSlice.Step(up, surface, +1, false, top));
            int floor = ViewSlice.Step(up, surface, +1, true, top);
            Assert.AreEqual(up + ViewSlice.FloorHeight, floor, "Shift steps a whole floor");
            Assert.AreEqual("1º andar", ViewSlice.Describe(floor, surface));
            Assert.AreEqual(ViewSlice.Off, ViewSlice.Step(top, surface, +1, false, top), "past the buildings the cut goes");
            Assert.AreEqual(ViewSlice.Off, ViewSlice.Step(surface + 1, surface, +1, false, int.MinValue), "with no building, one step up is the end");
            int down = ViewSlice.Step(ViewSlice.Off, surface, -1, false, top);
            Assert.AreEqual(surface - 2, down, "down from no cut lifts off the grass and topsoil");
            Assert.AreEqual("Subsolo 2", ViewSlice.Describe(down, surface));
            Assert.AreEqual("Superfície", ViewSlice.Describe(ViewSlice.Off, surface));
        }

        [Test]
        public void UnexploredCave_LooksLikeRock_UntilAVillagerSeesIt()
        {
            CreateWorldWithCave();
            Assert.AreEqual(0, CaveVertices(), "a cave nobody has seen is not drawn at all: the ground looks whole");

            VoxelReader reader = VoxelReader.Create(_em);
            Assert.IsTrue(Exploration.IsUnderground(ref reader, new int3(21, -122, 21)));
            int revealed = Exploration.Reveal(_em, ref reader, new int3(21, -123, 21));
            Assert.Greater(revealed, 0);
            Tick();
            Assert.Greater(CaveVertices(), 0, "once seen, its walls are drawn");
            Assert.AreEqual(0, UnknownVertices(CaveSub, InCave), "in their real colours");
        }

        /// <summary>A cave closed under the ground is dark; a shaft dug down into it from the top
        /// lets the sky in: under the shaft it is lit, beside it half-lit (CaveLight), and the
        /// cave's subchunk is redrawn by the dig itself.</summary>
        [Test]
        public void ACave_IsDark_UntilAShaftLetsTheSkyIn()
        {
            CreateWorldWithCave();
            VoxelReader reader = VoxelReader.Create(_em);
            Exploration.Reveal(_em, ref reader, new int3(21, -123, 21));
            Tick();
            int[] closed = DarkLevels(CaveSub, InCave);
            Assert.Greater(closed[3], 0, "its walls are drawn");
            Assert.AreEqual(0, closed[0] + closed[1] + closed[2], "and all in the dark");

            int roofTop = RoofSub.y * 16 + 15;
            for (int y = roofTop; y > CaveMax.y; y--)
                VoxelWorldBootstrap.RequestEdit(_em, new int3(21, y, 21), BlockIds.Air);
            Tick();
            Tick();
            int[] open = DarkLevels(CaveSub, InCave);
            Assert.Greater(open[0], 0, "under the shaft, the sky's light");
            Assert.Greater(open[1], 0, "beside it, half the light");
            Assert.AreEqual(0, open[3], "no wall of so small a cave is far from it");
            int[] floor = DarkLevels(CaveSub, p => InCave(p) && math.abs(p.y - (CaveMin.y - CaveSub.y * 16)) < 1e-4f
                && p.x > 21 - 16 - 1e-4f && p.x < 22 - 16 + 1e-4f && p.z > 21 - 16 - 1e-4f && p.z < 22 - 16 + 1e-4f);
            Assert.Greater(floor[0], 0, "the floor right under it is lit");
        }

        /// <summary>How many of a subchunk's vertices carry each darkness (the whole part of their u),
        /// optionally only where <paramref name="where"/> holds.</summary>
        int[] DarkLevels(int3 coord, System.Func<Vector3, bool> where = null)
        {
            Assert.IsTrue(_render.TryGetMesh(coord, out Mesh mesh), $"no mesh for {coord}");
            var levels = new int[4];
            Vector2[] uvs = mesh.uv;
            Vector3[] positions = mesh.vertices;
            for (int i = 0; i < uvs.Length; i++)
                if (where == null || where(positions[i]))
                    levels[math.clamp((int)math.floor(uvs[i].x), 0, 3)]++;
            return levels;
        }

        /// <summary>Vertices of the cave sub's mesh inside the cave's box (its walls).</summary>
        int CaveVertices()
        {
            Assert.IsTrue(_render.TryGetMesh(CaveSub, out Mesh mesh), $"no mesh for {CaveSub}");
            int n = 0;
            foreach (Vector3 v in mesh.vertices) if (InCave(v)) n++;
            return n;
        }

        [Test]
        public void ReachingACave_IsToldExactlyOnce()
        {
            _world = new Unity.Entities.World("CaveFound");
            _em = _world.EntityManager;
            // A whole map (a tiny one is all sea): its caves are where the generator puts them.
            VoxelWorldBootstrap.CreateWorld(_em, VoxelWorldBootstrap.DefaultConfig(5));
            Entity colony = Hearth.Voxels.Construction.Colony.Ensure(_em);
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(_em);
            FeatureSite cave = default;
            bool any = false;
            for (ulong seed = 5; seed < 40 && !any; seed++)
            {
                if (seed > 5)
                {
                    _world.Dispose();
                    _world = new Unity.Entities.World("CaveFound");
                    _em = _world.EntityManager;
                    VoxelWorldBootstrap.CreateWorld(_em, VoxelWorldBootstrap.DefaultConfig(seed));
                    colony = Hearth.Voxels.Construction.Colony.Ensure(_em);
                    ctx = VoxelWorldBootstrap.TerrainContextOf(_em);
                }
                for (int cz = 0; cz < 3 && !any; cz++)
                for (int cx = 0; cx < 3 && !any; cx++)
                    if (TerrainGenerator.TryGetFeatureSite(new int2(cx, cz), ctx, out FeatureSite s) && (s.Kind == FeatureKind.Cavern || s.Kind == FeatureKind.CaveMouth))
                    { cave = s; any = true; }
            }
            Assert.IsTrue(any, "a cavern somewhere");
            var inside = new int3((int)cave.ChamberCentre.x, cave.LowerLevel + 2, (int)cave.ChamberCentre.y);
            int before = ColonyLog.Count(_em);
            Assert.IsTrue(CaveDiscovery.Discover(_em, colony, inside), "the first sight of it");
            Assert.IsFalse(CaveDiscovery.Discover(_em, colony, inside + new int3(2, 0, 1)), "the same cave again: nothing new");
            Assert.AreEqual(before + 1, ColonyLog.Count(_em), "exactly one message");
            Assert.IsFalse(CaveDiscovery.Discover(_em, colony, new int3(-5000, 0, -5000)), "far from any cave");
            Assert.AreEqual(1, CaveDiscovery.Count(_em, colony));
        }

        [Test]
        public void OreOnACliff_LooksLikeRock_UntilAVillagerPassesBy()
        {
            _world = new Unity.Entities.World("OreSeen");
            _em = _world.EntityManager;
            _world.CreateSystem<BlockRegistrySystem>();
            _streaming = _world.CreateSystem<SubchunkStreamingSystem>();
            _edit = _world.CreateSystem<VoxelEditSystem>();
            _render = _world.CreateSystemManaged<SubchunkRenderSystem>();
            var config = VoxelWorldBootstrap.DefaultConfig(5);
            config.WorldSizeInColumns = new int2(4, 4);
            VoxelWorldBootstrap.CreateWorld(_em, config);
            // One deep block of rock with nothing loaded above it: a pit open to the sky (not underground).
            var sub = new int3(2, -8, 2);
            VoxelWorldBootstrap.RequestLoad(_em, sub);
            Tick();
            int top = sub.y * 16 + 15;
            for (int x = 36; x <= 39; x++)
            for (int y = top - 5; y <= top; y++)
            for (int z = 36; z <= 39; z++)
                VoxelWorldBootstrap.RequestEdit(_em, new int3(x, y, z), BlockIds.Air);
            var oreAt = new int3(35, top - 3, 37); // in the pit's west wall, facing the open pit
            VoxelWorldBootstrap.RequestEdit(_em, oreAt, BlockIds.Iron);
            Tick();
            Tick();
            int IronVertices()
            {
                Assert.IsTrue(_render.TryGetMesh(sub, out Mesh mesh));
                var iron = new List<Vector2>();
                for (int f = 0; f < 3; f++) iron.Add((Vector2)(float2)UvOf(BlockCatalog.PaletteIndex(BlockIds.Iron, (BlockFace)f)));
                int n = 0;
                foreach (Vector2 uv in mesh.uv)
                    foreach (Vector2 u in iron)
                        if ((uv - u).sqrMagnitude < 1e-8f) n++;
                return n;
            }
            VoxelReader reader = VoxelReader.Create(_em);
            Assert.IsFalse(Exploration.IsUnderground(ref reader, new int3(37, top - 3, 37)), "open to the sky");
            Assert.AreEqual(0, IronVertices(), "nobody has been here: the vein looks like rock");
            Assert.Greater(Exploration.Reveal(_em, ref reader, new int3(37, top - 3, 37)), 0);
            Tick();
            Assert.Greater(IronVertices(), 0, "a villager stood in the pit: the iron shows");
        }

        [Test]
        public void CutView_LeavesOutEverythingAboveTheLevel()
        {
            CreateWorldWithCave();
            Assert.IsTrue(_render.TryGetMesh(CaveSub, out Mesh whole));
            float topBefore = whole.bounds.max.y;
            int level = -123;
            ViewSlice.Set(_em, level);
            Tick();
            Assert.IsTrue(_render.TryGetMesh(CaveSub, out Mesh cut));
            float highest = float.MinValue;
            foreach (Vector3 v in cut.vertices) highest = Mathf.Max(highest, v.y);
            float localTop = level - CaveSub.y * 16 + 1; // top of the highest voxel still drawn
            Assert.LessOrEqual(highest, localTop + 1e-4f, "nothing above the cut");
            Assert.Greater(UnknownVertices(CaveSub, p => Mathf.Abs(p.y - localTop) < 1e-4f), 0,
                "the cut through unexplored rock shows as unknown");

            ViewSlice.Set(_em, ViewSlice.Off);
            Tick();
            Assert.IsTrue(_render.TryGetMesh(CaveSub, out Mesh again));
            float highestAgain = float.MinValue;
            foreach (Vector3 v in again.vertices) highestAgain = Mathf.Max(highestAgain, v.y);
            Assert.Greater(highestAgain, localTop, "back to the whole world");
            Assert.AreEqual(topBefore, whole.bounds.max.y);
        }

        /// <summary>Clay is the soil along the rivers: never in the desert, never under water,
        /// nearly always a short walk from the water.</summary>
        [Test]
        public void Clay_LiesAlongTheRivers()
        {
            using var terrain = new TestTerrain(12345, 512);
            TerrainContext ctx = terrain.WithSites(int2.zero, new int2(512, 512));
            int clay = 0, nearWater = 0;
            for (int z = 8; z < 504; z += 3)
            for (int x = 8; x < 504; x += 3)
            {
                TerrainColumn c = TerrainGenerator.Column(x, z, ctx);
                if (!c.Clay) continue;
                clay++;
                Assert.AreNotEqual(Biome.Desert, c.Biome, "no clay in the desert");
                Assert.IsFalse(c.HasWater, "nor under the water");
                Assert.AreEqual(BlockIds.Clay, TerrainGenerator.BlockAt(c.Surface - 1, c, -128), "the soil under the grass");
                bool near = false;
                for (int dz = -8; dz <= 8 && !near; dz += 2)
                for (int dx = -8; dx <= 8 && !near; dx += 2)
                    near = TerrainGenerator.Column(x + dx, z + dz, ctx).HasWater;
                if (near) nearWater++;
            }
            UnityEngine.Debug.Log($"[Clay] {clay} clay columns sampled, {nearWater} by the water");
            Assert.Greater(clay, 30, "there is clay to dig");
            Assert.GreaterOrEqual(nearWater, clay * 3 / 4, "by the rivers");
        }

        /// <summary>A big village never runs out of names (rolling 40 settlers used to loop forever
        /// with 30 first names): every name differs and fits the villager's name field.</summary>
        [Test]
        public void RollingMoreSettlersThanNames_StillGivesEveryoneADifferentName()
        {
            var list = ColonySetup.RollCandidates(9, 150);
            Assert.AreEqual(150, list.Count);
            var names = new System.Collections.Generic.HashSet<string>();
            foreach (ColonySetup.Candidate c in list)
            {
                Assert.IsTrue(names.Add(c.Name), $"{c.Name} twice");
                Assert.LessOrEqual(System.Text.Encoding.UTF8.GetByteCount(c.Name), 29, $"{c.Name} fits the name field");
            }
        }
    }
}
