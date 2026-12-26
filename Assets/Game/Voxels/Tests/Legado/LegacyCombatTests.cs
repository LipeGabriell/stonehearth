using System;
using System.Collections.Generic;
using System.Reflection;
using Hearth.Village;
using Hearth.Voxels.Construction;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using L = Hearth.Voxels.Tests.LegacyCombat;
using Person = Hearth.Voxels.Tests.LegacyCombat.Person;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// A régua é fiel? Veste um aldeão do jogo com cada combinação de equipamento, qualidade, poção,
    /// marca, forma e postura, deixa o sistema antigo bater (ou apanhar) uma vez, e compara com a conta
    /// copiada em LegacyCombat. Cada teste sai na fase em que o sistema dele migra.
    /// </summary>
    public class LegacyCombatTests
    {
        /// <summary>Trinta e duas pessoas sorteadas uma vez (gerador com semente fixa) e as pontas da tabela.</summary>
        internal static List<Person> Gente()
        {
            var r = new Unity.Mathematics.Random(0xBA5E5u);
            float[] q = { 1f, 1.1f, 1.2f, 1.35f, 1.5f };
            var list = new List<Person>();
            for (int i = 0; i < 32; i++)
            {
                var p = new Person
                {
                    Trade = (L.Trade)r.NextInt(0, 5), Better = r.NextBool(), StarBlade = r.NextInt(3) == 0, Helmet = r.NextBool(), Vest = r.NextBool(), ScaleVest = r.NextInt(4) == 0,
                    Scales = r.NextInt(4) == 0, WeaponQuality = q[r.NextInt(5)], ArmorQuality = q[r.NextInt(5)], Scar = r.NextBool(), OrcTitle = r.NextBool(), FreedMark = r.NextBool(),
                    Guarding = r.NextBool(), Retired = r.NextInt(4) == 0, Stamina = r.NextInt(30, 70),
                };
                if (p.Trade == L.Trade.Worker)
                {
                    int k = r.NextInt(4);
                    if (k == 1) p.Militia = L.Militia.Spear; else if (k == 2) p.Militia = L.Militia.Sling; else if (k == 3) p.Form = r.NextBool() ? L.Form.Wolf : L.Form.Bear;
                }
                int potion = r.NextInt(4);
                p.BlackSword = i % 3 == 0; p.ObsidianArrow = i % 2 == 0;
                p.Oil = potion == 1; p.Stoneskin = potion == 2; p.BladePoison = potion == 3;
                list.Add(p);
            }
            // As armas de 26/12: a qualidade é a da lâmina na mão, a espada guardada não conta, e a flecha soma por cima.
            Person Com(L.Trade t, float mao, float guardada = 1f)
            {
                Person p = Person.Of(t);
                p.Better = true; p.WeaponQuality = mao; p.StoredSword = guardada;
                return p;
            }
            foreach ((float mao, float guardada) in new[] { (1f, 1f), (1.35f, 1f), (1f, 1.5f), (1.2f, 1.5f) })
            {
                Person estelar = Com(L.Trade.Guard, mao, guardada), negra = estelar;
                estelar.StarBlade = true;
                negra.BlackSword = true;
                list.Add(estelar);
                list.Add(negra);
            }
            foreach (float arco in new[] { 1f, 1.5f })
            {
                Person flecha = Com(L.Trade.Archer, arco);
                flecha.ObsidianArrow = true;
                list.Add(flecha);
                flecha.Oil = true; // a flecha e o óleo somam
                list.Add(flecha);
            }
            return list;
        }

        static void Perto(float esperado, float achado, string o)
        {
            Assert.AreEqual(esperado, achado, math.max(2e-5f, math.abs(esperado) * 2e-3f), o);
        }

        static float Vida(EntityManager em, Entity v) => em.GetComponentData<VillagerNeeds>(v).Health;

        static void Inteiro(EntityManager em, Entity v, in Person p)
        {
            if (em.HasComponent<KnockedOut>(v)) em.RemoveComponent<KnockedOut>(v);
            ArenaDeCombate.Vestir(em, v, p);
        }

        static MethodInfo Privado(Type t, string nome) => t.GetMethod(nome, BindingFlags.Static | BindingFlags.NonPublic) ?? throw new MissingMethodException(t.Name, nome);

        // ------------------------------------------------------------------ o aldeão apanha

        [Test]
        public void OQueOAldeaoPerde_EOMesmoNosSeteSistemas()
        {
            using var a = new ArenaDeCombate("Apanha", 0.25f);
            EntityManager em = a.Em;
            Entity v = a.Gente("vítima", new int3(30, ArenaDeCombate.Floor, 24), Person.Of(L.Trade.Worker));
            MethodInfo vulcao = Privado(typeof(VolcanoLifeSystem), "Wound"), macico = Privado(typeof(MassifSystem), "Wound"), dragao = Privado(typeof(DragonSystem), "Wound"),
                floresta = Privado(typeof(AncientForestSystem), "Hurt"), pantano = Privado(typeof(SwampSystem), "Hurt"), caverna = Privado(typeof(DeepCaveSystem), "Hurt");
            float3 longe = new float3(40.5f, ArenaDeCombate.Floor, 24.5f);
            int n = 0;
            foreach (Person p in Gente())
            {
                string quem = $"pessoa {n++} ({p.Trade}, {p.Form}, {p.Militia})";
                void Golpe(string o, float esperado, Action bater)
                {
                    Inteiro(em, v, p);
                    bater();
                    Perto(math.min(0.9f, esperado), 1f - Vida(em, v), $"{quem}: {o}");
                    Assert.AreEqual(1f - esperado <= 0.1f, em.HasComponent<KnockedOut>(v), $"{quem}: {o} derruba");
                }
                Golpe("salamandra", L.PersonFromVolcano(p, false), () => vulcao.Invoke(null, new object[] { em, v, 2.5f, a.Now, "x" }));
                Golpe("elemental de fogo", L.PersonFromVolcano(p, true), () => vulcao.Invoke(null, new object[] { em, v, 4f, a.Now, "x" }));
                Golpe("troll", L.PersonFromMassif(p, 4f, 1f), () => macico.Invoke(null, new object[] { em, v, 4f, 1f, a.Now, "x" }));
                Golpe("pedra do troll", L.PersonFromMassif(p, 3.5f, 2f), () => macico.Invoke(null, new object[] { em, v, 3.5f, 2f, a.Now, "x" }));
                Golpe("mordida do Rubro", L.PersonFromRubro(p, false), () => dragao.Invoke(null, new object[] { em, v, 8f, a.Now }));
                Golpe("cauda do Rubro", L.PersonFromRubro(p, true), () => dragao.Invoke(null, new object[] { em, v, 4f, a.Now }));
                Golpe("guardião", L.PersonFromGuardian(p), () => floresta.Invoke(null, new object[] { em, v, longe, a.Now }));
                foreach (L.Swamp s in Enum.GetValues(typeof(L.Swamp)))
                    Golpe(s.ToString(), L.PersonFromSwamp(p, s), () => pantano.Invoke(null, new object[] { em, v, new SwampCreature { Kind = (SwampCreatureKind)(int)s, Position = longe }, a.Now }));
                Golpe("rastejante", L.PersonFromCave(p, false), () => caverna.Invoke(null, new object[] { em, v, longe, "x", 2f, 1.8f, a.Now }));
                Golpe("sentinela", L.PersonFromCave(p, true), () => caverna.Invoke(null, new object[] { em, v, longe, "x", 4f, 1.8f, a.Now }));
                // O sopro no chão: fração da vida, sem piso de 10%.
                Inteiro(em, v, p);
                DragonSystem.Cone(em, em.GetComponentData<VillagerBody>(v).Position - new float3(4f, 0f, 0f), new float2(1f, 0f), a.Now);
                Perto(L.PersonFromDragonFire(p, 0.4f), 1f - Vida(em, v), quem + ": sopro");
            }
        }

        // ------------------------------------------------------------------ o aldeão bate, e a troca com orcs e bichos

        [Test]
        public void OQueOAldeaoTira_EATrocaComOrcsEBichos()
        {
            const float Dt = 0.25f;
            using var a = new ArenaDeCombate("Bate", Dt);
            EntityManager em = a.Em;
            Defense.SetRules(em, new DefenseRules { Difficulty = Difficulty.Peaceful });
            var raids = a.World.CreateSystemManaged<RaidSystem>();
            var bichos = a.World.CreateSystemManaged<WildFaunaSystem>();
            var vulcao = a.World.CreateSystemManaged<VolcanoLifeSystem>();
            var macico = a.World.CreateSystemManaged<MassifSystem>();
            var pes = new int3(30, ArenaDeCombate.Floor, 24);
            Entity v = a.Gente("lutador", pes, Person.Of(L.Trade.Guard));
            float3 aqui = VillagerBody.Centre(pes), perto = aqui + new float3(1f, 0f, 0f);
            const float Muita = 1000f;
            int n = 0;
            foreach (Person p in Gente())
            {
                string quem = $"pessoa {n++} ({p.Trade}, {p.Form}, {p.Militia})";
                foreach ((RaiderKind k, bool soldado) in new[] { (RaiderKind.Raider, false), (RaiderKind.Chief, false), (RaiderKind.Captor, false), (RaiderKind.Raider, true) })
                {
                    Inteiro(em, v, p);
                    Entity e = em.CreateEntity(typeof(Raider), typeof(RaiderStep));
                    em.SetComponentData(e, new Raider { Kind = k, Position = perto, Health = Muita, MaxHealth = Muita, Home = pes });
                    if (soldado) em.AddComponentData(e, new NeighbourSoldier());
                    raids.Update();
                    bool luta = p.Fights || p.MilitiaFights || p.DruidFights;
                    var ko = (L.Orc)(int)k;
                    Perto(luta ? L.OrcFromFighter(p, ko, soldado, false) * Dt : 0f, Muita - em.GetComponentData<Raider>(e).Health, $"{quem} em {k}, soldado {soldado}");
                    Perto((luta ? L.FighterFromOrc(p, ko, soldado) : L.BystanderFromOrc(p, ko)) * Dt, 1f - Vida(em, v), $"{k} em {quem}, soldado {soldado}");
                    em.DestroyEntity(e);
                }
                foreach ((WildAnimalKind k, byte variante, L.Beast b) in new[] { (WildAnimalKind.Wolf, FaunaVariant.Normal, L.Beast.Wolf), (WildAnimalKind.Wolf, FaunaVariant.Snow, L.Beast.SnowWolf),
                    (WildAnimalKind.Bear, FaunaVariant.Normal, L.Beast.Bear), (WildAnimalKind.Bear, FaunaVariant.Giant, L.Beast.GiantBear), (WildAnimalKind.MossBoar, FaunaVariant.Normal, L.Beast.MossBoar) })
                {
                    Inteiro(em, v, p);
                    Entity e = WildFaunaSystem.Spawn(em, Regions.Of(pes.xz), k, perto, 0f, variante);
                    WildAnimal w = em.GetComponentData<WildAnimal>(e);
                    w.Health = w.MaxHealth = Muita; w.Marked = true;
                    em.SetComponentData(e, w);
                    bichos.Update();
                    float peso = k == WildAnimalKind.Wolf ? 1.8f : Dt;
                    float revide = !p.Fights && p.Trade != L.Trade.Trapper && (p.MilitiaFights || p.DruidFights) ? L.BeastRetort(peso) : 0f;
                    Perto(L.BeastFromPerson(p, b) * Dt + revide, Muita - em.GetComponentData<WildAnimal>(e).Health, $"{quem} em {b}");
                    Perto(math.min(0.9f, L.PersonFromBeast(p, b, peso)), 1f - Vida(em, v), $"{b} em {quem}");
                    em.DestroyEntity(e);
                }
                foreach (L.Volcano k in Enum.GetValues(typeof(L.Volcano)))
                {
                    Inteiro(em, v, p);
                    Entity e = VolcanoLifeSystem.SpawnNow(em, k == L.Volcano.Salamander ? VolcanoCreatureKind.Salamander : k == L.Volcano.FireElemental ? VolcanoCreatureKind.FireElemental : VolcanoCreatureKind.Beetle, perto);
                    VolcanoCreature c = em.GetComponentData<VolcanoCreature>(e);
                    c.Health = c.MaxHealth = Muita; c.NextBlow = a.Now + 100; c.CurledUntil = k == L.Volcano.BeetleCurled ? a.Now + 100 : 0; c.LastHit = a.Now;
                    em.SetComponentData(e, c);
                    vulcao.Update();
                    vulcao.Update(); // a primeira volta só olha quem está perto (uma vez a cada 0,5 s)
                    vulcao.Update();
                    c = em.GetComponentData<VolcanoCreature>(e);
                    float passos = (Muita - c.Health) / math.max(1e-6f, L.VolcanoFromPerson(p, k) * Dt);
                    if (L.VolcanoFromPerson(p, k) > 0f) Assert.AreEqual(math.round(passos), passos, 0.01f, $"{quem} em {k}: {passos} golpes inteiros");
                    else Assert.AreEqual(Muita, c.Health, 1e-3f, $"{quem} em {k}: nada");
                    Assert.Greater(passos, L.VolcanoFromPerson(p, k) > 0f ? 0.9f : -1f, $"{quem} em {k}");
                    em.DestroyEntity(e);
                }
                foreach (MassifCreatureKind k in new[] { MassifCreatureKind.Troll, MassifCreatureKind.IceElemental })
                {
                    if (k == MassifCreatureKind.IceElemental && WeatherSystem.Of(em).Kind != WeatherKind.Blizzard) WeatherSystem.Set(em, WeatherKind.Blizzard, 500f);
                    Inteiro(em, v, p);
                    Entity e = em.CreateEntity(typeof(MassifCreature));
                    em.SetComponentData(e, new MassifCreature { Kind = k, Position = perto, Home = perto, Health = Muita, MaxHealth = Muita, NextBlow = a.Now + 100, LastHit = a.Now });
                    macico.LookNow();
                    macico.Update();
                    Perto(L.MassifFromPerson(p, k == MassifCreatureKind.Troll) * Dt, Muita - em.GetComponentData<MassifCreature>(e).Health, $"{quem} em {k}");
                    em.DestroyEntity(e);
                }
            }
        }

        [Test]
        public void ContraOsDragoes_EADoLoboDeGuarda()
        {
            const float Dt = 0.25f;
            using var a = new ArenaDeCombate("Dragoes", Dt);
            EntityManager em = a.Em;
            var pes = new int3(30, ArenaDeCombate.Floor, 24);
            Entity v = a.Gente("lutador", pes, Person.Of(L.Trade.Guard));
            float3 perto = VillagerBody.Centre(pes) + new float3(2f, 0f, 0f);
            Dragon.SetSite(em, new float2(40f, 28f), 200f, new int3(44, ArenaDeCombate.Floor, 28), 3);
            var rubro = a.World.CreateSystemManaged<DragonSystem>();
            int n = 0;
            foreach (Person p in Gente())
            {
                string quem = $"pessoa {n++} ({p.Trade}, {p.Form}, {p.Militia})";
                Inteiro(em, v, p);
                DragonData d = Dragon.State(em);
                d.State = DragonState.Grounded; d.Position = perto; d.Heading = 0f; d.Health = 590f; d.WoundedThisFight = true; d.GroundedUntil = a.Now + 100;
                d.NextBite = 0; d.NextBreath = a.Now + 100; d.NextRoutine = double.MaxValue;
                Dragon.Save(em, d);
                rubro.Update();
                Perto(L.RubroFromPerson(p) * Dt, 590f - Dragon.State(em).Health, $"{quem} no Rubro");
                Perto(math.min(0.9f, L.PersonFromRubro(p, false)), 1f - Vida(em, v), $"o Rubro em {quem}");
            }
            // O errante, uma vez por segundo.
            WorldEvents.Set(em, new WorldEventState { Kind = WorldEventKind.WanderingDragon, Phase = WorldEventPhase.Event, EventAt = a.Now - 10, EventEnds = a.Now + 1000 });
            for (int i = 0; i < 5; i++) WanderingDragon.Stops(em).Add(new WandererStop { At = perto });
            foreach (Person p in Gente())
            {
                Inteiro(em, v, p);
                WanderingDragon.Save(em, new WandererData { Set = true, Position = perto, Health = 590f, Grounded = true, GroundedUntil = a.Now + 100, WoundedThisFight = true });
                WanderingDragon.During(em, a.Now);
                Perto(L.WandererFromPerson(p), 590f - WanderingDragon.Of(em).Health, $"{p.Trade}, {p.Form}, {p.Militia} no errante");
                Perto(math.min(0.9f, L.PersonFromWanderer(p)), 1f - Vida(em, v), $"o errante em {p.Trade}, {p.Form}");
            }
            // O lobo de guarda contra bicho e orc, e o boi.
            using var trio = new NativeArray<WildAnimal>(2, Allocator.Temp);
            foreach (bool nome in new[] { false, true })
            foreach (bool urso in new[] { false, true })
            {
                NativeArray<WildAnimal> par = trio;
                par[0] = new WildAnimal { Kind = WildAnimalKind.Wolf, Tamed = true, Name = (byte)(nome ? 1 : 0), Health = 100f, MaxHealth = 100f, Position = perto };
                par[1] = new WildAnimal { Kind = urso ? WildAnimalKind.Bear : WildAnimalKind.Wolf, Health = 100f, MaxHealth = 100f, Position = perto + new float3(1f, 0f, 0f) };
                GuardWolves.Fight(em, par, Dt);
                Perto(L.GuardWolfFromBeast(urso) * Dt, 100f - par[0].Health, "o bicho no lobo de guarda");
                Perto(L.BeastFromGuardWolf(nome) * Dt, 100f - par[1].Health, "o lobo de guarda no bicho");
            }
            foreach (RaiderKind k in new[] { RaiderKind.Raider, RaiderKind.Chief, RaiderKind.Captor })
            {
                NativeArray<WildAnimal> par = trio;
                par[0] = new WildAnimal { Kind = WildAnimalKind.Wolf, Tamed = true, Health = 100f, MaxHealth = 100f, Position = perto };
                par[1] = default;
                Entity e = em.CreateEntity(typeof(Raider));
                em.SetComponentData(e, new Raider { Kind = k, Position = perto, Health = 100f, MaxHealth = 100f });
                GuardWolves.Fight(em, par, Dt);
                Perto(L.GuardWolfFromOrc((L.Orc)(int)k) * Dt, 100f - par[0].Health, $"{k} no lobo de guarda");
                Perto(L.OrcFromGuardWolf(false, (L.Orc)(int)k) * Dt, 100f - em.GetComponentData<Raider>(e).Health, $"o lobo de guarda em {k}");
                em.DestroyEntity(e);
            }
            {
                NativeArray<WildAnimal> par = trio;
                par[0] = new WildAnimal { Kind = WildAnimalKind.Wolf, Health = 100f, MaxHealth = 100f, Position = perto };
                par[1] = default;
                Entity boi = em.CreateEntity(typeof(Animal));
                em.SetComponentData(boi, new Animal { Kind = AnimalKind.Cattle, Position = perto, Health = 40f });
                GuardWolves.OxenFightBack(em, par, Dt);
                Perto(L.OxFromWolf() * Dt, 40f - em.GetComponentData<Animal>(boi).Health, "o lobo no boi");
                Perto(L.WolfFromOx() * Dt, 100f - par[0].Health, "o boi no lobo");
            }
        }

        [Test]
        public void NaFloresta_NoPantanoENaCaverna()
        {
            const float Dt = 0.25f;
            const float Muita = 1000f;
            List<Person> gente = Gente();
            using (var f = new AncientForestTests.Forest("Bate na floresta", Dt))
            {
                EntityManager em = f.Em;
                f.RunVillagers = false;
                f.Favor = -60;
                ForestGuardian g = em.GetBuffer<ForestGuardian>(Colony.Ensure(em))[0];
                f.Load(g.Home.xz, 16);
                f.Tick(2);
                Entity corpo;
                using (var q = em.CreateEntityQuery(typeof(ForestCreature))) corpo = q.GetSingletonEntity();
                Entity v = ArenaDeCombate.Gente(em, "lutador", f.Feet(em.GetComponentData<ForestCreature>(corpo).Position.xz + new float2(1f, 0f)), gente[0], 901);
                foreach (Person p in gente)
                {
                    Inteiro(em, v, p);
                    ForestCreature c = em.GetComponentData<ForestCreature>(corpo);
                    c.Position = em.GetComponentData<VillagerBody>(v).Position + new float3(1f, 0f, 0f);
                    c.Health = Muita; c.Awake = true; c.NextHit = double.MaxValue;
                    em.SetComponentData(corpo, c);
                    f.Tick();
                    Perto(L.GuardianFromPerson(p) * Dt, Muita - em.GetComponentData<ForestCreature>(corpo).Health, $"{p.Trade}, {p.Form}, {p.Militia} no guardião");
                }
            }
            using (var f = new SwampTests.Marsh("Bate no pântano", Dt))
            {
                EntityManager em = f.Em;
                f.RunVillagers = false;
                float2 lugar = f.Heart + new float2(70f, 10f);
                f.Load(lugar, 16);
                f.SetHour(3, 23f);
                Entity v = ArenaDeCombate.Gente(em, "lutador", f.Feet(lugar), gente[0], 902);
                foreach (Person p in gente)
                foreach (L.Swamp s in Enum.GetValues(typeof(L.Swamp)))
                {
                    Inteiro(em, v, p);
                    Entity e = SwampCreatures.Spawn(em, (SwampCreatureKind)(int)s, em.GetComponentData<VillagerBody>(v).Position + new float3(1f, 0f, 0f), 0, false, f.Now);
                    SwampCreature c = em.GetComponentData<SwampCreature>(e);
                    c.Health = Muita; c.NextHit = double.MaxValue;
                    em.SetComponentData(e, c);
                    f.Tick();
                    Perto(L.SwampFromPerson(p, s) * Dt, Muita - em.GetComponentData<SwampCreature>(e).Health, $"{p.Trade}, {p.Form}, {p.Militia} em {s}");
                    em.DestroyEntity(e);
                }
            }
            using (var c = new DeepCaveTests.Deep("Bate na caverna"))
            {
                c.RunVillagers = false;
                c.Create();
                EntityManager em = c.Em;
                c.Tick(8);
                DeepHallState s = c.State;
                s.Crawlers = 1; s.Sentinel = SentinelState.Awake; s.RuinOpen = true;
                c.State = s;
                c.Tick(8);
                Entity v = ArenaDeCombate.Gente(em, "lutador", c.DarkSpot(minFromGlow: 8f), gente[0], 903);
                foreach (Person p in gente)
                foreach (bool pedra in new[] { false, true })
                {
                    Inteiro(em, v, p);
                    var corpos = c.Creatures(pedra ? DeepCreatureKind.Sentinel : DeepCreatureKind.Crawler);
                    Assert.Greater(corpos.Count, 0, pedra ? "sentinela" : "rastejante");
                    float3 aqui = em.GetComponentData<VillagerBody>(v).Position;
                    foreach (DeepCreatureKind k in new[] { DeepCreatureKind.Sentinel, DeepCreatureKind.Crawler })
                        foreach (var (e, d0) in c.Creatures(k))
                        {
                            DeepCreature d = d0;
                            d.Position = aqui + (e == corpos[0].E ? new float3(1f, 0f, 0f) : new float3(30f, 0f, 0f));
                            d.Health = d.MaxHealth = Muita; d.NextBite = double.MaxValue;
                            em.SetComponentData(e, d);
                        }
                    c.Tick();
                    Perto(L.CaveFromPerson(p, pedra) * Dt, Muita - em.GetComponentData<DeepCreature>(corpos[0].E).Health, $"{p.Trade}, {p.Form}, {p.Militia} em {(pedra ? "sentinela" : "rastejante")}");
                }
            }
        }
    }
}
