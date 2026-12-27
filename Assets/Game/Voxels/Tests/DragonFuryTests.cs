using Hearth.Village;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// H4-6 · a Fúria Vulcânica (aprovada em 22/12): o limiar de 50%, a independência da Ira, a queda
    /// por balista durante a fase, o ninho bloqueado, a fuga, a preparação de cada especial, o magma
    /// marcado, a queda, o empurrão, a intimidação, o sopro mais frequente e o save no meio de uma
    /// preparação. Num chão aberto de pedra (y 85, x 16..47, z 16..31), como o DragonTests; o
    /// VillagerSystem não roda (os aldeões ficam onde o teste os põe).
    /// </summary>
    public class DragonFuryTests
    {
        const int Floor = 85;
        const float Dt = 0.25f;
        static readonly float3 Town = new float3(24.5f, Floor, 24.5f);

        public sealed class Den : System.IDisposable
        {
            public readonly Unity.Entities.World World;
            public EntityManager Em => World.EntityManager;
            readonly SystemHandle _streaming, _edit, _water, _lava;
            readonly MechanicsSystem _mechanics;
            readonly LavaFireSystem _fire;
            public readonly DragonSystem Dragon;
            readonly ConstructionSystem _construction;
            readonly StockSystem _stock;
            /// <summary>Com villagers: o VillagerSystem decide (o recuo do intimidado).</summary>
            public readonly VillagerSystem Villagers;
            public static readonly int3 Nest = new int3(40, Floor, 28);

            public Den(string name, float dt = Dt, bool villagers = false)
            {
                World = new Unity.Entities.World(name);
                World.CreateSystem<BlockRegistrySystem>();
                _streaming = World.CreateSystem<SubchunkStreamingSystem>();
                if (villagers)
                {
                    _construction = World.CreateSystemManaged<ConstructionSystem>();
                    _stock = World.CreateSystemManaged<StockSystem>();
                    Villagers = World.CreateSystemManaged<VillagerSystem>();
                }
                _edit = World.CreateSystem<VoxelEditSystem>();
                _water = World.CreateSystem<WaterSimulationSystem>();
                _lava = World.CreateSystem<LavaSimulationSystem>();
                _mechanics = World.CreateSystemManaged<MechanicsSystem>();
                _fire = World.CreateSystemManaged<LavaFireSystem>();
                Dragon = World.CreateSystemManaged<DragonSystem>();
                var config = VoxelWorldBootstrap.DefaultConfig(5);
                config.WorldSizeInColumns = new int2(4, 4);
                VoxelWorldBootstrap.CreateWorld(Em, config);
                Entity colony = Colony.Ensure(Em);
                Colony.SetClock(Em, new ColonyClock { FixedDeltaTime = dt, TimeScale = 1f });
                Em.AddComponentData(colony, new ColonyRules { VillagersDoTheWork = true });
                using (var q = Em.CreateEntityQuery(typeof(LavaSettings)))
                {
                    var s = q.GetSingleton<LavaSettings>();
                    s.FixedStepsPerUpdate = 1;
                    q.SetSingleton(s);
                }
                for (int sx = 1; sx <= 2; sx++) VoxelWorldBootstrap.RequestLoad(Em, new int3(sx, 5, 1));
                Tick();
                for (int x = 16; x <= 47; x++)
                for (int z = 16; z <= 31; z++)
                {
                    VoxelWorldBootstrap.RequestEdit(Em, new int3(x, Floor - 1, z), BlockIds.Stone);
                    for (int y = Floor; y <= 95; y++) VoxelWorldBootstrap.RequestEdit(Em, new int3(x, y, z), BlockIds.Air);
                }
                Tick();
                for (int x = 16; x <= 47; x++)
                for (int z = 16; z <= 31; z++)
                for (int y = Floor - 1; y <= 95; y++)
                    VoxelWorldBootstrap.RequestWater(Em, new int3(x, y, z), 0);
                Tick();
                if (villagers) StockpileOps.Create(Em, new int3(17, Floor, 17), new int2(4, 3));
                SetDay(1, 8f);
                Hearth.Village.Dragon.SetSite(Em, new float2(40f, 28f), 200f, Nest, 3);
                Em.AddComponentData(colony, new ColonyBanner { Cell = (int3)math.floor(Town) });
            }

            public void SetDay(int day, float hour) =>
                Em.SetComponentData(Colony.Ensure(Em), new WorldTime { Seconds = (day - 1) * (double)WorldTime.DayLength + hour * (WorldTime.DayLength / 24.0) });

            public double Now => Em.GetComponentData<WorldTime>(Colony.Ensure(Em)).Seconds;

            public void Advance(double seconds)
            {
                WorldTime t = Em.GetComponentData<WorldTime>(Colony.Ensure(Em));
                t.Seconds += seconds;
                Em.SetComponentData(Colony.Ensure(Em), t);
            }

            public void Tick(int times = 1)
            {
                for (int i = 0; i < times; i++)
                {
                    _streaming.Update(World.Unmanaged);
                    if (Villagers != null)
                    {
                        _construction.Update();
                        _stock.Update();
                        Villagers.Update();
                    }
                    _edit.Update(World.Unmanaged);
                    _water.Update(World.Unmanaged);
                    _lava.Update(World.Unmanaged);
                    _mechanics.Update();
                    _fire.Update();
                    if (Dragon != null && Dragon.Enabled) Dragon.Update();
                    Advance(Dt);
                }
            }

            /// <summary>Só o dragão (as medições de desempenho).</summary>
            public void TickDragon() => Dragon.Update();

            public DragonData D => Hearth.Village.Dragon.State(Em);
            public void SetD(DragonData d) => Hearth.Village.Dragon.Save(Em, d);
            public DragonFuryState F => DragonFury.Get(Em);

            public Entity Villager(int3 feet, Profession p = Profession.Worker) => ColonySetup.SpawnVillager(Em, "Teste", feet, p, 7);

            public float Health(Entity v) => Em.GetComponentData<VillagerNeeds>(v).Health;

            public void Place(Entity v, int3 feet)
            {
                VillagerBody b = Em.GetComponentData<VillagerBody>(v);
                b.Position = VillagerBody.Centre(feet);
                Em.SetComponentData(v, b);
            }

            public void Heal(Entity v)
            {
                VillagerNeeds n = Em.GetComponentData<VillagerNeeds>(v);
                n.Health = 1f; n.Food = 1f; n.Energy = 1f;
                Em.SetComponentData(v, n);
            }

            /// <summary>Na fúria (vida 290, sem a Ira de ferir).</summary>
            public void Furious(DragonState state, float3 at)
            {
                DragonData d = D;
                d.WoundedThisFight = true;
                d.Health = 290f;
                d.Fury = true;
                d.FurySince = Now;
                d.State = state;
                d.Since = Now;
                d.Passes = 0;
                d.Target = state == DragonState.Raiding ? Town : at;
                d.Position = state == DragonState.Raiding ? Town + new float3(0f, 8f, 0f) : at;
                d.GroundedUntil = state == DragonState.Grounded ? Now + DragonRules.FallSeconds : 0;
                d.FlightEnds = Now + 2000;
                d.NextRoutine = double.MaxValue;
                SetD(d);
            }

            public int Messages(string part)
            {
                using var q = Em.CreateEntityQuery(typeof(ColonyMessage));
                if (q.IsEmpty) return 0;
                int n = 0;
                foreach (ColonyMessage m in Em.GetBuffer<ColonyMessage>(q.GetSingletonEntity()))
                    if (m.Text.ToString().Contains(part)) n++;
                return n;
            }

            public int Trail() => Em.HasBuffer<DragonFireTrail>(Colony.Ensure(Em)) ? Em.GetBuffer<DragonFireTrail>(Colony.Ensure(Em)).Length : 0;
            public int Marks() => Em.HasBuffer<DragonMagmaMark>(Colony.Ensure(Em)) ? Em.GetBuffer<DragonMagmaMark>(Colony.Ensure(Em)).Length : 0;

            /// <summary>Corre até o especial começar a preparação (ou falha).</summary>
            public DragonFuryState UntilPreparing(DragonSpecial s, int max = 400)
            {
                for (int i = 0; i < max && F.Special != s; i++) Tick();
                Assert.AreEqual(s, F.Special, $"começou a preparar {s}");
                return F;
            }

            public void Dispose()
            {
                DragonFury.ForcedPick = null;
                if (World.IsCreated) World.Dispose();
            }
        }

        static float Warn(DragonSpecial s) => s switch
        {
            DragonSpecial.Roar => DragonFuryRules.RoarWarn,
            DragonSpecial.Dive => DragonFuryRules.DiveWarn,
            DragonSpecial.Magma => DragonFuryRules.MagmaWarn,
            DragonSpecial.WingBeat => DragonFuryRules.WingWarn,
            _ => DragonFuryRules.BreathWarn,
        };

        // ------------------------------------------------------------------ (1) o limiar

        [Test]
        public void PassingFiftyPercent_TurnsTheFuryOn_OnlyOnce()
        {
            using var den = new Den("Limiar");
            DragonData d = den.D;
            d.WoundedThisFight = true;
            den.SetD(d);
            Hearth.Village.Dragon.Hurt(den.Em, DragonRules.Health - (DragonRules.Health * DragonFuryRules.FuryAt + 1f));
            Assert.IsFalse(den.D.Fury, "301 de vida: ainda não");
            Hearth.Village.Dragon.Hurt(den.Em, 1f);
            Assert.AreEqual(DragonRules.Health * DragonFuryRules.FuryAt, den.D.Health, 1e-3f);
            Assert.IsTrue(den.D.Fury, "com 300 de 600 liga");
            double since = den.D.FurySince;
            Assert.AreEqual(den.Now, since, 1e-6);
            Assert.AreEqual(1, den.Messages("Fúria Vulcânica"), "um aviso");
            den.Advance(5);
            Hearth.Village.Dragon.Hurt(den.Em, 20f);
            // Curado acima de 50% (dormindo) e ferido de novo: não liga de novo.
            d = den.D;
            d.Health = 400f;
            den.SetD(d);
            Hearth.Village.Dragon.Hurt(den.Em, 120f);
            Assert.IsTrue(den.D.Fury);
            Assert.AreEqual(since, den.D.FurySince, 1e-6, "a fase não recomeça");
            Assert.AreEqual(1, den.Messages("Fúria Vulcânica"), "só uma vez");
        }

        // ------------------------------------------------------------------ (2) a Ira não entra

        [Test]
        public void TheFuryIgnoresTheIre_AndTheIreStillRulesTheRaids()
        {
            // Ira baixa: a vida liga a fase.
            using (var den = new Den("IraBaixa"))
            {
                DragonData d = den.D;
                d.WoundedThisFight = true;
                d.Ire = 5f;
                den.SetD(d);
                Hearth.Village.Dragon.Hurt(den.Em, 320f);
                Assert.IsTrue(den.D.Fury, "Ira 5, vida 280: na fúria");
                Assert.AreEqual(5f, den.D.Ire, 1e-3f, "a fase não mexe na Ira");
                // Na fúria e com a Ira abaixo de 60, o fim do voo não é ataque.
                d = den.D;
                d.NextRoutine = double.MaxValue;
                d.NextFlight = den.Now;
                den.SetD(d);
                for (int i = 0; i < 40 && den.D.State == DragonState.Sleeping; i++) den.Tick();
                Assert.AreEqual(DragonState.Flying, den.D.State, "decolou (depois das asas)");
                den.Advance(den.D.FlightEnds - den.Now + 1);
                den.Tick();
                Assert.AreEqual(DragonState.Sleeping, den.D.State, "Ira baixa: sem ataque, mesmo na fúria");
            }
            // Ira 95 com a vida cheia: voa todo dia e ataca, e a fase não liga.
            using (var den = new Den("IraAlta"))
            {
                Hearth.Village.Dragon.AddIre(den.Em, 95f, "teste");
                DragonData d = den.D;
                Assert.IsFalse(d.Fury, "Ira 95: a fase é pela vida");
                Assert.Less(d.NextFlight - den.Now, WorldTime.DayLength + 1.0, "com 90 voa todo dia");
                d.NextRoutine = double.MaxValue;
                d.NextFlight = den.Now;
                den.SetD(d);
                den.Tick();
                Assert.AreEqual(DragonState.Flying, den.D.State, "fora da fúria decola na hora");
                den.Advance(den.D.FlightEnds - den.Now + 1);
                den.Tick();
                Assert.AreEqual(DragonState.Raiding, den.D.State, "Ira 60+: ataca");
                for (int i = 0; i < 3 * 15 * 4 + 8 && den.D.State == DragonState.Raiding; i++)
                {
                    den.Tick();
                    Assert.IsFalse(den.D.Fury, "o ataque não liga a fase");
                    Assert.AreEqual(DragonSpecial.None, den.F.Special, "nenhum especial fora da fúria");
                }
                Assert.AreEqual(DragonState.Sleeping, den.D.State, "3 passagens (fora da fúria) e volta");
            }
        }

        // ------------------------------------------------------------------ (3) caído pela balista

        [Test]
        public void BroughtDownByTheBallistaDuringTheFury_NoAirAttackUntilItMayFlyAgain()
        {
            using var den = new Den("Caido");
            Entity v = den.Villager(new int3(27, Floor, 24));
            den.Furious(DragonState.Raiding, Town);
            for (int i = 0; i < 40 && !(den.F.Special != DragonSpecial.None && den.F.Air); i++) den.Tick();
            Assert.IsTrue(den.F.Air, $"preparava algo do ar ({den.F.Special})");
            DragonData d = den.D;
            d.FlightDamage = 0f;
            den.SetD(d);
            Hearth.Village.Dragon.BallistaHit(den.Em, DragonRules.FallDamage);
            Assert.AreEqual(DragonState.Grounded, den.D.State, "caiu");
            den.Tick();
            Assert.AreEqual(DragonSpecial.None, den.F.Special, "o especial do ar foi cancelado");
            Assert.AreEqual(0, den.Marks(), "sem área de magma marcada");
            int passes = den.D.Passes, trail = den.Trail();
            double until = den.D.GroundedUntil;
            for (int i = 0; i < 1000 && den.Now < until; i++)
            {
                den.Heal(v);
                den.Tick();
                DragonFuryState now = den.F;
                if (den.Now >= until) break;
                Assert.AreEqual(DragonState.Grounded, den.D.State, "60 s no chão");
                Assert.IsFalse(now.Air, $"nada do ar enquanto caído ({now.Special})");
                Assert.AreNotEqual(DragonSpecial.WingBeat, now.Special, "nem a decolagem antes do prazo");
                Assert.AreEqual(passes, den.D.Passes, "nenhuma passagem de sopro");
                Assert.AreEqual(trail, den.Trail(), "nenhuma queda");
                Assert.AreEqual(0, den.Marks(), "nenhum magma");
            }
            bool wings = false;
            for (int i = 0; i < 200 && den.D.State == DragonState.Grounded; i++)
            {
                den.Tick();
                if (den.F.Special == DragonSpecial.WingBeat) { wings = true; Assert.GreaterOrEqual(den.F.Starts, until - 1e-6, "as asas só depois do prazo"); }
            }
            Assert.IsTrue(wings, "abriu as asas para decolar");
            Assert.AreEqual(DragonState.Flying, den.D.State, "e decolou");
        }

        /// <summary>Derrubado por balista ele fica no chão, onde a espada chega: antes "caía" 8 blocos acima dele.
        /// Sobre uma casa, escorrega para o lado, e não para em cima do telhado.</summary>
        [Test]
        public void BroughtDownByTheBallista_ItLandsWhereSwordsReachIt([Values(false, true)] bool overAHouse)
        {
            using var den = new Den(overAHouse ? "Telhado" : "Baque");
            if (overAHouse)
            {
                for (int x = 22; x <= 26; x++) for (int z = 22; z <= 26; z++)
                {
                    VoxelWorldBootstrap.RequestEdit(den.Em, new int3(x, Floor + 4, z), BlockIds.Stone);
                    if (x == 22 || x == 26 || z == 22 || z == 26) for (int y = 0; y < 4; y++) VoxelWorldBootstrap.RequestEdit(den.Em, new int3(x, Floor + y, z), BlockIds.Stone);
                }
                den.Tick();
            }
            den.Furious(DragonState.Raiding, Town);
            DragonData d = den.D;
            d.Fury = false;
            d.FlightDamage = 0f;
            den.SetD(d);
            Hearth.Village.Dragon.BallistaHit(den.Em, DragonRules.FallDamage);
            d = den.D;
            Assert.AreEqual(DragonState.Grounded, d.State, "caiu");
            Assert.AreEqual(Town.y, d.Position.y, 1e-3f, "no chão");
            Assert.LessOrEqual(math.distance(d.Position.xz, Town.xz), overAHouse ? 5f : 1e-3f, "embaixo de onde voava");
            if (overAHouse) Assert.Greater(math.cmax(math.abs(d.Position.xz - Town.xz)), 2.5f, "fora da casa");
            Entity guard = den.Villager((int3)math.floor(d.Position) + new int3(overAHouse ? 0 : 2, 0, overAHouse ? -2 : 0), Profession.Guard);
            float health = d.Health;
            for (int i = 0; i < 8; i++) { den.Heal(guard); den.Tick(); }
            Assert.Less(den.D.Health, health, "a espada chega nele");
        }

        // ------------------------------------------------------------------ (4) ninho bloqueado e (5) a fuga

        [Test]
        public void InTheFury_TheBlockedNestStillTrapsIt_AndAtTwentyFivePercentItStillFlees()
        {
            using (var den = new Den("Preso"))
            {
                Entity guard = den.Villager(new int3(36, Floor, 28), Profession.Guard);
                den.Furious(DragonState.Awake, VillagerBody.Centre(Den.Nest));
                DragonData d = den.D;
                d.Trapped = true;
                den.SetD(d);
                for (int i = 0; i < 120; i++)
                {
                    den.Heal(guard);
                    den.Tick();
                    Assert.IsFalse(den.F.Air, "preso no ninho: nada do ar");
                    Assert.AreNotEqual(DragonSpecial.WingBeat, den.F.Special, "nem decola");
                }
                Hearth.Village.Dragon.Hurt(den.Em, den.D.Health - 60f);
                Assert.AreEqual(60f, den.D.Health, 1e-3f);
                Assert.IsTrue(den.D.Alive, "preso, abaixo de 25% não foge");
                Assert.IsTrue(den.D.Fury);
                Hearth.Village.Dragon.Hurt(den.Em, 100f);
                Assert.AreEqual(DragonState.Dead, den.D.State, "luta até morrer");
            }
            using (var den = new Den("Foge"))
            {
                den.Furious(DragonState.Grounded, new float3(30.5f, Floor, 24.5f));
                Hearth.Village.Dragon.Hurt(den.Em, den.D.Health - DragonRules.Health * DragonRules.FleeAt - 1f);
                Assert.IsTrue(den.D.Alive, "acima de 25%");
                Hearth.Village.Dragon.Hurt(den.Em, 2f);
                Assert.AreEqual(DragonState.Fled, den.D.State, "com 25%, foge (na fúria também)");
                den.Tick();
                Assert.AreEqual(DragonSpecial.None, den.F.Special, "foi embora: nada em preparação");
            }
        }

        // ------------------------------------------------------------------ (6) a preparação

        /// <summary>Cada especial: a preparação dura o aviso, e nada acontece antes do fim dela.</summary>
        [Test]
        public void EverySpecial_WarnsForItsTime_AndDoesNothingBeforeTheEnd()
        {
            Check(DragonSpecial.Roar, DragonState.Grounded, new int3(34, Floor, 24), Profession.Guard,
                (den, v) => DragonFury.Dreaded(den.Em, v, den.Now));
            Check(DragonSpecial.Breath, DragonState.Grounded, new int3(36, Floor, 24), Profession.Worker,
                (den, v) => den.Health(v) < 0.99f);
            Check(DragonSpecial.Dive, DragonState.Raiding, new int3(28, Floor, 24), Profession.Worker,
                (den, v) => den.Health(v) < 0.99f && den.Trail() > 0);
            Check(DragonSpecial.Magma, DragonState.Raiding, new int3(26, Floor, 21), Profession.Worker,
                (den, v) => den.Health(v) < 0.99f);
            Check(DragonSpecial.Breath, DragonState.Raiding, (int3)math.floor(Town), Profession.Worker,
                (den, v) => den.Health(v) < 0.99f);
            Check(DragonSpecial.WingBeat, DragonState.Grounded, new int3(35, Floor, 24), Profession.Worker,
                (den, v) => !den.Em.GetComponentData<VillagerBody>(v).Feet.Equals(new int3(35, Floor, 24)));
        }

        static void Check(DragonSpecial s, DragonState state, int3 at, Profession p, System.Func<Den, Entity, bool> done)
        {
            using var den = new Den("Aviso" + s);
            Entity v = den.Villager(at, p);
            den.Furious(state, new float3(30.5f, Floor, 24.5f));
            DragonData d = den.D;
            if (s == DragonSpecial.WingBeat) d.GroundedUntil = den.Now; // pronto para decolar
            if (s == DragonSpecial.Breath && state == DragonState.Raiding) d.Since = den.Now - 20;
            den.SetD(d);
            if (s != DragonSpecial.WingBeat) DragonFury.ForcedPick = s;
            DragonFuryState f = den.UntilPreparing(s);
            Assert.AreEqual(Warn(s), f.Ends - f.Starts, 1e-6, $"{s}: o aviso");
            Assert.AreEqual(state == DragonState.Raiding && s != DragonSpecial.Roar, f.Air, $"{s}: do ar só no ataque");
            StringAssert.Contains("prepara", den.D.Doing.ToString(), "a ficha mostra a preparação");
            while (den.Now + Dt < f.Ends)
            {
                den.Tick();
                Assert.AreEqual(s, den.F.Special, $"{s}: ainda preparando");
                Assert.IsFalse(done(den, v), $"{s}: nada antes do fim do aviso ({den.Now - f.Starts:0.00} s)");
                Assert.AreEqual(1f, den.Health(v), 1e-4f, $"{s}: nenhum dano antes do fim");
            }
            for (int i = 0; i < 4 && !done(den, v); i++) den.Tick();
            Assert.IsTrue(done(den, v), $"{s}: fez efeito no fim do aviso");
            Assert.GreaterOrEqual(den.Now, f.Ends, $"{s}: depois do aviso");
        }

        // ------------------------------------------------------------------ (7) o magma marcado

        [Test]
        public void TheMagmaAreasAreMarkedBeforeTheyFall_AndWhoeverLeavesIsUnhurt()
        {
            using var den = new Den("Magma");
            Entity stays = den.Villager(new int3(26, Floor, 22));
            Entity leaves = den.Villager(new int3(23, Floor, 26));
            den.Furious(DragonState.Raiding, Town);
            DragonFury.ForcedPick = DragonSpecial.Magma;
            DragonFuryState f = den.UntilPreparing(DragonSpecial.Magma);
            DynamicBuffer<DragonMagmaMark> marks = den.Em.GetBuffer<DragonMagmaMark>(Colony.Ensure(den.Em));
            Assert.AreEqual(DragonFuryRules.MagmaCount, marks.Length, "as três áreas marcadas");
            bool onStays = false, onLeaves = false;
            foreach (DragonMagmaMark m in marks)
            {
                Assert.AreEqual(f.Ends, m.LandsAt, 1e-6, "cai no fim do aviso");
                Assert.Greater(m.LandsAt, den.Now, "marcada antes do impacto");
                Assert.AreEqual(DragonFuryRules.MagmaRadius, m.Radius, 1e-6f);
                onStays |= math.distance(m.Centre.xz, den.Em.GetComponentData<VillagerBody>(stays).Position.xz) < 0.5f;
                onLeaves |= math.distance(m.Centre.xz, den.Em.GetComponentData<VillagerBody>(leaves).Position.xz) < 0.5f;
            }
            Assert.IsTrue(onStays && onLeaves, "as áreas caem onde as pessoas estavam");
            // Um deles sai da área a tempo (para um canto fora de todas); o outro fica.
            int3 safe = default;
            bool found = false;
            foreach (int3 spot in new[] { new int3(17, Floor, 30), new int3(46, Floor, 17), new int3(17, Floor, 17), new int3(46, Floor, 30) })
            {
                bool clear = true;
                foreach (DragonMagmaMark m in marks) clear &= math.distance(m.Centre.xz, VillagerBody.Centre(spot).xz) > m.Radius + 1f;
                if (clear) { safe = spot; found = true; break; }
            }
            Assert.IsTrue(found);
            float3 stayAt = den.Em.GetComponentData<VillagerBody>(stays).Position;
            int hits = 0;
            foreach (DragonMagmaMark m in marks) if (math.distance(m.Centre.xz, stayAt.xz) <= m.Radius) hits++;
            den.Place(leaves, safe);
            for (int i = 0; i < 40 && den.Marks() > 0; i++) den.Tick();
            Assert.AreEqual(0, den.Marks(), "caíram");
            Assert.AreEqual(1f, den.Health(leaves), 1e-4f, "quem saiu não levou dano");
            Assert.AreEqual(math.max(0f, 1f - DragonFuryRules.MagmaHurt * hits), den.Health(stays), 1e-3f, "quem ficou levou");
        }

        // ------------------------------------------------------------------ (8) a queda

        /// <summary>O cone do alto queima a madeira do chão marcado, deixa a pedra e fere quem está nele; o
        /// chão arde até pouco depois do baque.</summary>
        [Test]
        public void TheDiveCone_BurnsWood_AndLeavesStone()
        {
            using var den = new Den("Cone");
            EntityManager em = den.Em;
            // A linha do cone corre em x a partir de quem ele escolhe (28, a leste do alvo): de 24,5 a 32,5.
            for (int x = 25; x <= 26; x++) VoxelWorldBootstrap.RequestEdit(em, new int3(x, Floor, 24), BlockIds.Planks);
            for (int x = 30; x <= 31; x++) VoxelWorldBootstrap.RequestEdit(em, new int3(x, Floor, 23), BlockIds.Stone);
            den.Tick();
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(em, PartKind.Chair, new int3(31, Floor, 25), 0, out Entity chair, built: true, check: false));
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(em, PartKind.Chair, new int3(36, Floor, 24), 0, out Entity far, built: true, check: false));
            int burned = Fire.BurnedCount;
            Entity v = den.Villager(new int3(28, Floor, 24));
            den.Furious(DragonState.Raiding, Town);
            DragonFury.ForcedPick = DragonSpecial.Dive;
            DragonFuryState f = den.UntilPreparing(DragonSpecial.Dive);
            Assert.AreEqual(1f, math.abs(f.Dir.x), 0.05f, "o cone corre ao longo de x");
            Assert.IsTrue(DragonFury.InDiveCone(new float2(32f, 27.5f), f.At, f.Dir), "abre na ponta");
            Assert.IsFalse(DragonFury.InDiveCone(new float2(25f, 27.5f), f.At, f.Dir), "e é estreito do lado dele");
            for (int i = 0; i < 40 && den.Trail() == 0; i++) den.Tick();
            Assert.Greater(den.Trail(), 25, "o chão do cone em fogo");
            Assert.LessOrEqual(den.Trail(), 80);
            Assert.IsTrue(!em.Exists(chair) || em.HasComponent<BurningPart>(chair), "a cadeira no cone pega fogo");
            Assert.IsFalse(em.HasComponent<BurningPart>(far), "a de fora, não");
            Assert.AreEqual(1f - DragonFuryRules.DiveHurt, den.Health(v), 1e-3f, "quem estava no cone levou o sopro");
            Assert.AreEqual(DragonState.Raiding, den.D.State, "ainda no alto");
            // Quem fica no fogo se queima; quem sai, não.
            float before = den.Health(v);
            den.Tick(4);
            Assert.Less(den.Health(v), before, "o chão em fogo queima quem fica");
            den.Place(v, new int3(20, Floor, 30));
            before = den.Health(v);
            den.Tick((int)(DragonFuryRules.TrailSeconds / Dt) + 4);
            Assert.AreEqual(before, den.Health(v), 1e-4f, "saiu a tempo: nem o fogo nem o baque");
            Assert.AreEqual(0, den.Trail(), "o fogo apaga no prazo");
            DragonFury.ForcedPick = DragonSpecial.Roar;
            den.Tick((int)(12f / Dt));
            int planks = 0, stone = 0;
            for (int x = 25; x <= 26; x++) if (VoxelWorldBootstrap.TryGetBlock(em, new int3(x, Floor, 24), out ushort b) && b == BlockIds.Planks) planks++;
            for (int x = 30; x <= 31; x++) if (VoxelWorldBootstrap.TryGetBlock(em, new int3(x, Floor, 23), out ushort b) && b == BlockIds.Stone) stone++;
            Assert.AreEqual(0, planks, "a madeira queimou");
            Assert.AreEqual(2, stone, "a pedra ficou");
            Assert.IsTrue(VoxelWorldBootstrap.TryGetBlock(em, new int3(28, Floor - 1, 24), out ushort floor) && floor == BlockIds.Stone, "o chão de pedra ficou");
            Assert.Greater(Fire.BurnedCount, burned + 1, "pelo ponto único do fogo");
            Assert.IsFalse(em.Exists(chair), "a cadeira queimou");
        }

        /// <summary>A queda inteira: sobe onde está, sopra parado, despenca no ponto marcado, arremessa quem está
        /// embaixo (sem ferir duas vezes quem o cone já feriu), fica 4 s de relógio sem atacar nem se virar e
        /// segue no chão, sem voltar a voar logo.</summary>
        [Test]
        public void TheDive_RisesBlowsFallsAndLeavesItStunnedOnTheGround()
        {
            using var den = new Den("Queda");
            EntityManager em = den.Em;
            Entity v = den.Villager(new int3(28, Floor, 24));
            // Fora do cone (ao lado), dentro do círculo do baque, e mais longe do Rubro que o alvo: ele mira no mais perto.
            Entity behind = den.Villager(new int3(27, Floor, 27), Profession.Guard);
            den.Furious(DragonState.Raiding, Town);
            DragonFury.ForcedPick = DragonSpecial.Dive;
            DragonFuryState f = den.UntilPreparing(DragonSpecial.Dive);
            Assert.IsFalse(DragonFury.InDiveCone(em.GetComponentData<VillagerBody>(behind).Position.xz, f.At, f.Dir, 0.5f), "o guarda está fora do cone");
            Assert.LessOrEqual(math.distance(em.GetComponentData<VillagerBody>(behind).Position.xz, f.At.xz), DragonFuryRules.DiveCrashReach, "e dentro do círculo");
            double marked = f.Starts;
            float highest = 0f;
            while (den.F.FallsAt <= 0)
            {
                den.Tick();
                if (den.F.FallsAt <= 0) { Assert.AreEqual(Town.x, den.D.Position.x, 1e-3f, "sobe no mesmo lugar"); Assert.AreEqual(1f, den.Health(v), 1e-4f, "nada no aviso"); }
                highest = math.max(highest, den.D.Position.y);
            }
            Assert.AreEqual(1f - DragonFuryRules.DiveHurt, den.Health(v), 1e-3f, "o cone");
            Assert.AreEqual(1f, den.Health(behind), 1e-4f, "fora do cone, nada ainda");
            double falls = den.F.FallsAt;
            while (den.Now < falls) { den.Heal(v); den.Tick(); Assert.AreEqual(Town.x, den.D.Position.x, 1e-3f, "sopra parado no alto"); highest = math.max(highest, den.D.Position.y); }
            Assert.Greater(highest, Town.y + 8f + DragonFuryRules.DiveRise - 1f, "subiu");
            float y = den.D.Position.y;
            for (int i = 0; i < 40 && den.D.State == DragonState.Raiding; i++)
            {
                den.Heal(v);
                den.Tick();
                Assert.LessOrEqual(den.D.Position.y, y + 1e-3f, "só desce");
                y = den.D.Position.y;
            }
            DragonData d = den.D;
            Assert.AreEqual(DragonState.Grounded, d.State, "caiu e ficou no chão");
            Assert.AreEqual(f.At.x, d.Position.x, 1e-3f); Assert.AreEqual(f.At.y, d.Position.y, 1e-3f); Assert.AreEqual(f.At.z, d.Position.z, 1e-3f);
            Assert.GreaterOrEqual(den.Now - marked, DragonFuryRules.DiveWarn + DragonFuryRules.DiveBlow + DragonFuryRules.DiveFall, "o círculo ficou marcado o tempo todo");
            Assert.GreaterOrEqual(den.Health(v), 1f - DragonFuryRules.TrailHurtPerSecond * Dt - 1e-4f, "o cone já o tinha ferido: o baque só o arremessa (o chão ainda queima)");
            Assert.AreEqual(1f - DragonFuryRules.DiveHurt, den.Health(behind), 1e-3f, "embaixo dele, os mesmos 25%");
            foreach (Entity e in new[] { v, behind })
            {
                Assert.IsTrue(em.HasComponent<DragonShoved>(e), "arremessado: larga o que fazia");
                Assert.Greater(math.distance(em.GetComponentData<VillagerBody>(e).Position.xz, f.At.xz), 2.5f, "para longe dele");
            }
            Assert.AreEqual(2, em.GetBuffer<DragonToss>(Colony.Ensure(em)).Length, "o desenho sabe de onde cada um voou");
            // Desorientado: apanha, não ataca, não se vira, não prepara nada.
            Assert.AreEqual(DragonFuryRules.DiveStun, d.StunnedUntil - den.Now, Dt + 1e-3);
            // O guarda chega perto quando o chão já apagou: o que o ferisse ali seria o fogo, não a mordida.
            while (den.Now <= marked + DragonFuryRules.DiveWarn + DragonFuryRules.TrailSeconds + Dt) { den.Heal(v); den.Heal(behind); den.Tick(); }
            Assert.Less(den.Now + 1.0, d.StunnedUntil, "ainda desorientado");
            den.Heal(behind);
            float heading = den.D.Heading, health = den.D.Health;
            den.Place(behind, new int3(29, Floor, 25));
            DragonFury.ForcedPick = null;
            while (den.Now + Dt < d.StunnedUntil)
            {
                den.Heal(v); den.Heal(behind);
                den.Tick();
                Assert.AreEqual(1f, den.Health(behind), 1e-4f, "desorientado, não morde");
                Assert.AreEqual(DragonSpecial.None, den.F.Special, "nem prepara nada");
                Assert.AreEqual(heading, den.D.Heading, 1e-5f, "nem se vira");
            }
            Assert.Less(den.D.Health, health, "a abertura: o guarda bate nele");
            bool fights = false;
            for (int i = 0; i < 60 && !fights; i++) { den.Heal(v); den.Tick(); fights = den.Health(behind) < 1f || den.F.Special != DragonSpecial.None; den.Heal(behind); }
            Assert.IsTrue(fights, "passado o prazo, a luta segue");
            Assert.AreEqual(DragonState.Grounded, den.D.State, "no chão: não volta a voar em seguida");
            Assert.GreaterOrEqual(den.D.GroundedUntil - den.D.StunnedUntil, DragonRules.FallSeconds - 1e-3);
        }

        /// <summary>Sob um teto ninguém é escolhido para a queda (ele não atravessa a casa); e, depois dela, o voo
        /// seguinte termina no ninho: o ataque já foi.</summary>
        [Test]
        public void TheDive_WantsSomeoneInTheOpen_AndEndsTheRaid()
        {
            using var den = new Den("Teto");
            EntityManager em = den.Em;
            for (int x = 26; x <= 30; x++) for (int z = 22; z <= 26; z++)
            {
                VoxelWorldBootstrap.RequestEdit(em, new int3(x, Floor + 4, z), BlockIds.Stone);
                if (x == 26 || x == 30 || z == 22 || z == 26) for (int y = 0; y < 4; y++) VoxelWorldBootstrap.RequestEdit(em, new int3(x, Floor + y, z), BlockIds.Stone);
            }
            den.Tick();
            Entity v = den.Villager(new int3(28, Floor, 24));
            den.Furious(DragonState.Raiding, Town);
            DragonFury.ForcedPick = DragonSpecial.Dive;
            for (int i = 0; i < 60; i++) { den.Tick(); Assert.AreEqual(DragonSpecial.None, den.F.Special, "ninguém ao relento: sem queda"); }
            den.Place(v, new int3(22, Floor, 28));
            for (int i = 0; i < 100 && den.D.State == DragonState.Raiding; i++) { den.Heal(v); den.Tick(); }
            Assert.AreEqual(DragonState.Grounded, den.D.State);
            DragonData d = den.D;
            d.Ire = 100f;
            d.GroundedUntil = den.Now;
            den.SetD(d);
            for (int i = 0; i < 60 && den.D.State == DragonState.Grounded; i++) { den.Heal(v); den.Tick(); }
            Assert.AreEqual(DragonState.Flying, den.D.State, "decolou, com as asas");
            d = den.D;
            d.FlightEnds = den.Now;
            den.SetD(d);
            den.Tick();
            Assert.AreEqual(DragonState.Sleeping, den.D.State, "volta ao ninho, mesmo irado");
            Assert.AreEqual(100f - DragonRules.IreAfterAttack, den.D.Ire, 1e-3f, "o ataque contou");
        }

        /// <summary>O save no meio da queda: continua de onde estava, e o desorientado também.</summary>
        [Test]
        public void SavedInTheMiddleOfTheDive_ItStillFalls()
        {
            using var den = new Den("SaveQueda");
            Entity v = den.Villager(new int3(28, Floor, 24));
            den.Furious(DragonState.Raiding, Town);
            DragonFury.ForcedPick = DragonSpecial.Dive;
            den.UntilPreparing(DragonSpecial.Dive);
            while (den.F.FallsAt <= 0 || den.Now < den.F.FallsAt + 1) den.Tick();
            DragonFuryState f = den.F;
            Assert.AreEqual(1, f.Burned.Length);
            var dto = UnityEngine.JsonUtility.FromJson<GameSave.ColonyDto>(UnityEngine.JsonUtility.ToJson(GameSave.Capture(den.Em)));
            using var after = new Den("SaveQuedaDepois");
            GameSave.RestoreColony(after.Em, dto);
            Colony.SetClock(after.Em, new ColonyClock { FixedDeltaTime = Dt, TimeScale = 1f });
            Assert.AreEqual(f.FallsAt, after.F.FallsAt, 1e-6);
            Assert.AreEqual(1, after.F.Burned.Length, "quem o cone já feriu");
            Assert.AreEqual(f.Burned[0], after.F.Burned[0]);
            for (int i = 0; i < 40 && after.D.State == DragonState.Raiding; i++) after.Tick();
            Assert.AreEqual(DragonState.Grounded, after.D.State, "caiu no mundo carregado");
            Assert.Greater(after.D.StunnedUntil, after.Now);
            dto = UnityEngine.JsonUtility.FromJson<GameSave.ColonyDto>(UnityEngine.JsonUtility.ToJson(GameSave.Capture(after.Em)));
            using var again = new Den("SaveQuedaDeNovo");
            GameSave.RestoreColony(again.Em, dto);
            Assert.AreEqual(after.D.StunnedUntil, again.D.StunnedUntil, 1e-6, "ainda desorientado");
            Assert.IsTrue(again.D.Struck);
        }

        // ------------------------------------------------------------------ (9) o empurrão

        [Test]
        public void TheWingBeat_PushesPeopleAway_ButNotThroughAWall()
        {
            using var den = new Den("Asas");
            EntityManager em = den.Em;
            for (int z = 22; z <= 26; z++)
                for (int y = Floor; y <= Floor + 3; y++)
                    VoxelWorldBootstrap.RequestEdit(em, new int3(36, y, z), BlockIds.Stone);
            den.Tick();
            Entity walled = den.Villager(new int3(34, Floor, 24));
            Entity open = den.Villager(new int3(30, Floor, 20));
            // Um orc no chão ao alcance: as asas empurram qualquer unidade, pela mesma regra.
            Entity orc = em.CreateEntity(typeof(Raider));
            em.SetComponentData(orc, new Raider { Kind = RaiderKind.Raider, State = RaiderState.Approach, Position = VillagerBody.Centre(new int3(26, Floor, 24)), Health = 10f, MaxHealth = 10f });
            den.Furious(DragonState.Grounded, new float3(30.5f, Floor, 24.5f));
            DragonData d = den.D;
            d.GroundedUntil = den.Now;
            den.SetD(d);
            den.UntilPreparing(DragonSpecial.WingBeat);
            Assert.AreEqual(new int3(34, Floor, 24), em.GetComponentData<VillagerBody>(walled).Feet, "parado durante o aviso");
            for (int i = 0; i < 20 && den.D.State == DragonState.Grounded; i++) den.Tick();
            Assert.AreEqual(DragonState.Flying, den.D.State, "decolou");
            int3 w = em.GetComponentData<VillagerBody>(walled).Feet;
            int3 o = em.GetComponentData<VillagerBody>(open).Feet;
            Assert.AreEqual(new int3(35, Floor, 24), w, "contra a parede, para nela (não passa)");
            Assert.AreEqual(30, o.x, "empurrado para longe dele");
            Assert.AreEqual(20 - DragonFuryRules.WingPushCells, o.z, "4 passos no aberto");
            Assert.IsTrue(em.HasComponent<DragonShoved>(open), "larga o que fazia");
            int3 r = (int3)math.floor(em.GetComponentData<Raider>(orc).Position + new float3(0f, 0.01f, 0f));
            Assert.AreEqual(new int3(26 - DragonFuryRules.WingPushCells, Floor, 24), r, "o orc também, para longe dele");
            Assert.IsFalse(em.GetComponentData<Raider>(orc).HasPath, "e refaz o caminho");
        }

        // ------------------------------------------------------------------ (10) a intimidação

        [Test]
        public void TheRoarIntimidates_TheFrightenedDoNotStrike_AndItEndsOnTime()
        {
            using var den = new Den("Rugido");
            EntityManager em = den.Em;
            Entity guard = den.Villager(new int3(32, Floor, 24), Profession.Guard);
            den.Furious(DragonState.Grounded, new float3(30.5f, Floor, 24.5f));
            DragonFury.ForcedPick = DragonSpecial.Roar;
            DragonFuryState f = den.UntilPreparing(DragonSpecial.Roar);
            for (int i = 0; i < 40 && !DragonFury.Dreaded(em, guard, den.Now); i++) { den.Heal(guard); den.Tick(); }
            Assert.IsTrue(DragonFury.Dreaded(em, guard, den.Now), "intimidado");
            double until = DragonFury.DreadUntil(em, guard);
            Villager who = em.GetComponentData<Villager>(guard);
            float expected = DragonFuryRules.DreadSeconds * (Lives.FightCourage(em, guard, who) >= DragonFuryRules.BraveCourage ? DragonFuryRules.BraveShare : 1f);
            Assert.AreEqual(f.Ends + expected, until, Dt + 1e-3, "pelo prazo da intimidação");
            bool thought = false;
            foreach (Thought t in em.GetBuffer<Thought>(guard)) thought |= t.Kind == ThoughtKind.DragonRoar;
            Assert.IsTrue(thought, "pensa no rugido");
            DragonFury.ForcedPick = DragonSpecial.Roar; // o sopro não entra (o guarda fica inteiro)
            float health = den.D.Health;
            while (den.Now + Dt < until)
            {
                den.Heal(guard);
                den.Tick();
                Assert.IsTrue(DragonFury.Dreaded(em, guard, den.Now), "intimidado até o prazo");
            }
            Assert.AreEqual(health, den.D.Health, 1e-3f, "intimidado, não bate no dragão");
            for (int i = 0; i < 3; i++) { den.Heal(guard); den.Tick(); }
            Assert.AreEqual(0.0, DragonFury.DreadUntil(em, guard), "a intimidação acabou no prazo (saiu da lista)");
            for (int i = 0; i < 8; i++) { den.Heal(guard); den.Tick(); }
            Assert.Less(den.D.Health, health, "e ele volta a bater");
        }

        /// <summary>O intimidado, com o VillagerSystem decidindo: larga a luta, se afasta do dragão
        /// enquanto dura e, passado o prazo, não recua mais e volta a bater nele.</summary>
        [Test]
        public void TheFrightenedGuard_BacksAwayFromTheDragon_AndFightsAgainAfterTheDread()
        {
            using var den = new Den("Recuo", villagers: true);
            EntityManager em = den.Em;
            var lair = new float3(20.5f, Floor, 24.5f);
            Entity guard = den.Villager(new int3(23, Floor, 24), Profession.Guard);
            den.Furious(DragonState.Grounded, lair);
            DragonFury.ForcedPick = DragonSpecial.Roar;
            den.UntilPreparing(DragonSpecial.Roar);
            for (int i = 0; i < 40 && !DragonFury.Dreaded(em, guard, den.Now); i++) { den.Heal(guard); den.Tick(); }
            Assert.IsTrue(DragonFury.Dreaded(em, guard, den.Now), "intimidado");
            double until = DragonFury.DreadUntil(em, guard);
            // Onde estava quando o rugido o pegou (ele anda enquanto o prazo dura; com muita Coragem, só 5 s).
            float start = math.distance(em.GetComponentData<VillagerBody>(guard).Position.xz, lair.xz), far = 0f;
            bool backing = false;
            while (den.Now + Dt < until)
            {
                den.Heal(guard);
                den.Tick();
                far = math.max(far, math.distance(em.GetComponentData<VillagerBody>(guard).Position.xz, lair.xz));
                backing |= em.GetComponentData<VillagerStatus>(guard).Text.ToString().Contains("dragão");
            }
            Assert.IsTrue(backing, "recua do dragão (o estado diz)");
            Assert.Greater(far, start + 4f, $"se afastou dele (de {start:0.0} a {far:0.0} blocos; agora '{em.GetComponentData<VillagerStatus>(guard).Text}', {em.GetComponentData<VillagerTask>(guard).Kind}, em {em.GetComponentData<VillagerBody>(guard).Position}, caminho {em.GetComponentData<PathState>(guard).Active})");
            // Passado o prazo: não recua mais; posto de novo junto dele (uma ordem), bate.
            for (int i = 0; i < 4; i++) { den.Heal(guard); den.Tick(); }
            Assert.AreEqual(0.0, DragonFury.DreadUntil(em, guard), "a intimidação acabou");
            float health = den.D.Health;
            bool hit = false;
            for (int i = 0; i < 40 && !hit; i++)
            {
                den.Heal(guard);
                den.Place(guard, new int3(22, Floor, 24));
                em.SetComponentData(guard, new PathState());
                den.Tick();
                hit = den.D.Health < health;
                Assert.IsFalse(em.GetComponentData<VillagerStatus>(guard).Text.ToString().Contains("recuando do dragão"), "não recua mais");
            }
            Assert.IsTrue(hit, "volta a bater no dragão");
        }

        // ------------------------------------------------------------------ o errante (H4-7) e o ataque sem ninguém

        /// <summary>Sem aldeão ao alcance, na fúria só sobra a passagem de sopro sobre a vila (nenhum
        /// rugido, queda ou magma) e o ataque termina; o dragão novo que fica com o ninho
        /// (SetSite, como o errante de H4-7) começa sem a fúria do outro.</summary>
        [Test]
        public void WithNobodyInReach_OnlyTheBreathPasses_AndANewDragonInTheNestStartsCalm()
        {
            using var den = new Den("Vazio");
            den.Furious(DragonState.Raiding, Town);
            for (int i = 0; i < 400 && den.D.State == DragonState.Raiding; i++)
            {
                den.Tick();
                Assert.That(den.F.Special, Is.EqualTo(DragonSpecial.None).Or.EqualTo(DragonSpecial.Breath), "sem ninguém, nada mira ninguém");
            }
            Assert.AreEqual(DragonState.Sleeping, den.D.State, "o ataque termina (não trava)");
            den.Villager(new int3(27, Floor, 24));
            den.Furious(DragonState.Raiding, Town);
            DragonFury.ForcedPick = DragonSpecial.Magma;
            den.UntilPreparing(DragonSpecial.Magma);
            Hearth.Village.Dragon.SetSite(den.Em, new float2(40f, 28f), 200f, Den.Nest, 4);
            Assert.IsFalse(den.D.Fury, "outro dragão: sem fúria");
            Assert.AreEqual(DragonSpecial.None, den.F.Special, "nem o especial do antigo");
            Assert.AreEqual(0, den.Marks(), "nem as áreas marcadas");
        }

        // ------------------------------------------------------------------ (11) o sopro mais frequente

        [Test]
        public void InTheFury_TheBreathComesMoreOften()
        {
            int Passes(bool fury)
            {
                using var den = new Den(fury ? "SoproFuria" : "SoproNormal");
                den.Furious(DragonState.Raiding, Town);
                DragonData d = den.D;
                d.Fury = fury;
                d.Ire = 80f;
                den.SetD(d);
                double start = den.Now;
                int warned = 0;
                bool was = false;
                while (den.Now < start + 44.0)
                {
                    den.Tick();
                    bool preparing = den.F.Special == DragonSpecial.Breath;
                    if (preparing && !was) warned++;
                    was = preparing;
                }
                if (fury) Assert.AreEqual(warned, den.D.Passes, "cada passagem da fúria teve o aviso");
                return den.D.Passes;
            }
            int normal = Passes(false), furious = Passes(true);
            Assert.AreEqual(2, normal, "fora da fúria: a cada 15 s");
            Assert.GreaterOrEqual(furious, 4, "na fúria: a cada 9 s mais o aviso");
            Assert.Greater(furious, normal);
            Assert.Less(DragonFuryRules.FuryGroundBreathSeconds + DragonFuryRules.BreathWarn, DragonRules.GroundBreathSeconds, "no chão também");
        }

        // ------------------------------------------------------------------ (12) o save

        [Test]
        public void SavedInTheMiddleOfAPreparation_EverythingComesBack()
        {
            using var den = new Den("SaveFuria");
            EntityManager em = den.Em;
            Entity a = den.Villager(new int3(26, Floor, 22));
            Entity guard = den.Villager(new int3(20, Floor, 28), Profession.Guard);
            den.Furious(DragonState.Raiding, Town);
            // Um rastro aceso e um intimidado.
            var lit = new DragonFuryState { At = new float3(30.5f, Floor, 18.5f), Dir = new float2(1f, 0f) };
            DragonFury.DiveCone(em, ref lit, den.Now);
            DragonFury.Frighten(em, guard, den.Now + 7.0);
            DragonFury.ForcedPick = DragonSpecial.Magma;
            den.UntilPreparing(DragonSpecial.Magma);
            den.Tick(4); // no meio do aviso
            DragonFuryState f = den.F;
            Assert.AreEqual(DragonSpecial.Magma, f.Special);
            Assert.Less(den.Now, f.Ends, "no meio");
            DragonData d = den.D;
            var marks = em.GetBuffer<DragonMagmaMark>(Colony.Ensure(em)).ToNativeArray(Allocator.Temp);
            int trail = den.Trail();
            var dto = UnityEngine.JsonUtility.FromJson<GameSave.ColonyDto>(UnityEngine.JsonUtility.ToJson(GameSave.Capture(em)));

            using var after = new Den("SaveFuriaDepois");
            after.Dragon.Enabled = false;
            GameSave.RestoreColony(after.Em, dto);
            Assert.IsTrue(after.D.Fury, "na fúria");
            Assert.AreEqual(d.FurySince, after.D.FurySince, 1e-6);
            DragonFuryState g = after.F;
            Assert.AreEqual(DragonSpecial.Magma, g.Special, "o especial em preparação");
            Assert.IsTrue(g.Air);
            Assert.AreEqual(f.Starts, g.Starts, 1e-6);
            Assert.AreEqual(f.Ends, g.Ends, 1e-6, "quanto falta");
            Assert.AreEqual(f.At.x, g.At.x, 1e-4f); Assert.AreEqual(f.At.z, g.At.z, 1e-4f);
            Assert.AreEqual(f.NextDive, g.NextDive, 1e-6); Assert.AreEqual(f.NextRoar, g.NextRoar, 1e-6); Assert.AreEqual(f.NextMagma, g.NextMagma, 1e-6);
            Assert.AreEqual(f.Rolls, g.Rolls, "o sorteio da fase segue de onde estava");
            Assert.AreEqual(marks.Length, after.Marks(), "as áreas marcadas");
            DynamicBuffer<DragonMagmaMark> back = after.Em.GetBuffer<DragonMagmaMark>(Colony.Ensure(after.Em));
            for (int i = 0; i < marks.Length; i++)
            {
                Assert.AreEqual(marks[i].Centre.x, back[i].Centre.x, 1e-4f);
                Assert.AreEqual(marks[i].Centre.z, back[i].Centre.z, 1e-4f);
                Assert.AreEqual(marks[i].LandsAt, back[i].LandsAt, 1e-6);
            }
            marks.Dispose();
            Assert.AreEqual(trail, after.Trail(), "o rastro aceso");
            Entity guard2 = ColonyLog.Find(after.Em, em.GetComponentData<Villager>(guard).Id);
            Assert.Greater(DragonFury.DreadUntil(after.Em, guard2), after.Now, "o intimidado");
            Assert.AreEqual(DragonFury.DreadUntil(em, guard), DragonFury.DreadUntil(after.Em, guard2), 1e-6);
            // Continua de onde parou: o magma cai na hora marcada, em quem ficou.
            Assert.AreEqual(den.Now, after.Now, 1e-6, "o relógio");
            Entity a2 = ColonyLog.Find(after.Em, em.GetComponentData<Villager>(a).Id);
            after.Dragon.Enabled = true;
            // O passo fixo do teste (o save guarda a velocidade, não o passo).
            Colony.SetClock(after.Em, new ColonyClock { FixedDeltaTime = Dt, TimeScale = 1f });
            DragonFury.ForcedPick = DragonSpecial.Roar;
            for (int i = 0; i < 40 && after.Marks() > 0; i++)
            {
                Assert.AreEqual(1f, after.Health(a2), 1e-4f, "nada antes da hora");
                after.Tick();
            }
            Assert.AreEqual(0, after.Marks());
            Assert.GreaterOrEqual(after.Now, f.Ends);
            Assert.Less(after.Health(a2), 1f, "o magma caiu onde estava marcado");
        }
    }

    /// <summary>H4-6 · a Fúria Vulcânica por quadro: ataque com 24 aldeões no assentamento, o rastro
    /// de vários cones aceso, as áreas de magma marcadas e os especiais se sucedendo, a 60
    /// quadros por segundo de jogo. Mede só o sistema do dragão (a fúria corre nele).</summary>
    public class DragonFuryPerformanceTests
    {
        [Test]
        public void AFuriousRaidWithTrailsAndMagma_CostsLittleAFrame()
        {
            // A mesma luta (os sorteios são por hash) três vezes: o custo de cada quadro é o menor das
            // três, para tirar da conta o que não é da fúria (a compilação da primeira vez, a coleta, o
            // resto da máquina). O pior quadro cru de cada rodada vai no log.
            var rounds = new Round[3];
            for (int r = 0; r < rounds.Length; r++) rounds[r] = Raid("FuriaCusto" + r);
            int frames = rounds[0].Ms.Length, at = 0;
            double worst = 0, total = 0;
            for (int f = 60; f < frames; f++)
            {
                double ms = double.MaxValue;
                foreach (Round r in rounds) ms = math.min(ms, r.Ms[f]);
                total += ms;
                if (ms > worst) { worst = ms; at = f; }
            }
            double average = total / (frames - 60);
            var raw = new System.Text.StringBuilder();
            foreach (Round r in rounds) raw.Append(" [").Append(r.Tops).Append(']');
            UnityEngine.Debug.Log($"[Fúria] 24 aldeões, {Parts} peças de madeira, {rounds[0].Cells} células em fogo, {rounds[0].Specials} especiais em 40 s: média {average:0.000} ms, pior quadro {worst:0.00} ms (quadro {at}). Crus, por rodada:{raw}");
            foreach (Round r in rounds)
            {
                Assert.AreEqual(rounds[0].Specials, r.Specials, "a mesma luta nas três rodadas");
            }
            Assert.Greater(rounds[0].Specials, 3, "os especiais se sucederam");
            Assert.Less(average, 0.5, "a fúria não passa de 0,5 ms por quadro em média");
            Assert.Less(worst, 3.0, "nenhum quadro passa de 3 ms");
        }

        const int Parts = 600;

        sealed class Round
        {
            public double[] Ms;
            public string Tops;
            public int Specials, Cells;
            public DragonState State;
        }

        static Round Raid(string name)
        {
            const float frame = 1f / 60f;
            const int frames = 60 * 40;
            using var den = new DragonFuryTests.Den(name, frame);
            EntityManager em = den.Em;
            // Uma vila de madeira: chão de tábuas e muitas peças (acender percorre todas).
            for (int x = 18; x <= 34; x++)
                for (int z = 18; z <= 30; z++) VoxelWorldBootstrap.RequestEdit(em, new int3(x, 84, z), BlockIds.Planks);
            den.Tick();
            var people = new System.Collections.Generic.List<Entity>();
            for (int k = 0; k < 24; k++)
                people.Add(den.Villager(new int3(18 + (k % 8) * 3, 85, 18 + (k / 8) * 5), k % 3 == 0 ? Profession.Guard : Profession.Worker));
            for (int k = 0; k < Parts; k++)
            {
                Entity part = em.CreateEntity(typeof(MechanicalPart));
                em.SetComponentData(part, new MechanicalPart { Kind = PartKind.Chair, Anchor = new int3(10 + k % 40, 85, 10 + k / 40) });
            }
            den.Furious(DragonState.Raiding, new float3(24.5f, 85, 24.5f));
            for (int k = 0; k < 4; k++)
            {
                var lit = new DragonFuryState { At = new float3(22.5f + k * 6, 85, 19.5f + (k % 2) * 7), Dir = math.normalize(new float2(1f, 0.3f * (k - 2))) };
                DragonFury.DiveCone(em, ref lit, den.Now);
            }
            // O fogo fica aceso o teste inteiro.
            DynamicBuffer<DragonFireTrail> trail = em.GetBuffer<DragonFireTrail>(Colony.Ensure(em));
            for (int i = 0; i < trail.Length; i++) { DragonFireTrail t = trail[i]; t.Until = den.Now + 10000; trail[i] = t; }
            var round = new Round { Ms = new double[frames], Cells = trail.Length };
            var what = new (DragonSpecial was, DragonSpecial now, int gc)[frames];
            DragonSpecial last = DragonSpecial.None;
            var clock = new System.Diagnostics.Stopwatch();
            System.GC.Collect();
            for (int f = 0; f < frames; f++)
            {
                // Ninguém cai (o custo é o da fúria com gente, não o de um campo vazio).
                foreach (Entity v in people) den.Heal(v);
                DragonData d = den.D;
                if (d.Passes >= DragonFuryRules.FuryPasses - 1) { d.Passes = 0; den.SetD(d); }
                // A queda o deixa no chão: levanta logo, para a medida seguir com todos os especiais do ar.
                if (d.State == DragonState.Grounded && den.Now > d.StunnedUntil && den.F.Special == DragonSpecial.None) { d.State = DragonState.Raiding; d.Passes = 0; d.Target = new float3(24.5f, 85, 24.5f); den.SetD(d); }
                int gc = System.GC.CollectionCount(0);
                clock.Restart();
                den.TickDragon();
                round.Ms[f] = clock.Elapsed.TotalMilliseconds;
                gc = System.GC.CollectionCount(0) - gc;
                den.Advance(frame);
                DragonSpecial s = den.F.Special;
                what[f] = (last, s, gc);
                if (s != DragonSpecial.None && s != last) round.Specials++;
                last = s;
            }
            var order = new int[frames - 60];
            for (int i = 0; i < order.Length; i++) order[i] = i + 60;
            System.Array.Sort(order, (a, b) => round.Ms[b].CompareTo(round.Ms[a]));
            var tops = new System.Text.StringBuilder();
            for (int i = 0; i < 6; i++) tops.Append($"{round.Ms[order[i]]:0.00} ms q{order[i]} {what[order[i]].was}->{what[order[i]].now}{(what[order[i]].gc > 0 ? " coleta" : "")}; ");
            round.Tops = tops.ToString();
            round.State = den.D.State;
            return round;
        }
    }
}
