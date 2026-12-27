using Hearth.Village;
using Hearth.Voxels.Construction;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using L = Hearth.Voxels.Tests.LegacyCombat;
using Folha = Hearth.Voxels.Tests.OuroDeCombate.Folha;

namespace Hearth.Voxels.Tests
{
    /// <summary>As cenas fixas do guardião, das regiões e da fauna (C6 a C11).</summary>
    static partial class CenasDeOuro
    {
        static Folha Guardiao()
        {
            using var f = new AncientForestTests.Forest("C6", Longo);
            EntityManager em = f.Em;
            f.RunVillagers = false;
            var o = new OuroDeCombate("C6-guardiao", "Hostil (golpe, e quem o fere), Arisca (desarme) e o do pacto contra um orc (D3, D12, D27)", Longo);
            f.Favor = -60;
            Entity colony = Colony.Ensure(em);
            ForestGuardian g = em.GetBuffer<ForestGuardian>(colony)[0];
            f.Load(g.Home.xz, 24);
            f.Tick(2);
            float lado = f.Map.Forest.Contains(g.Home.xz + new float2(6f, 0f)) ? 1f : -1f;
            int id = 201;
            Entity Alguem(string nome, float2 longe, L.Person p)
            {
                Entity v = ArenaDeCombate.Gente(em, nome, f.Feet(g.Home.xz + longe), p, id++);
                o.Gente(em, nome, v);
                return v;
            }
            Alguem("civil", new float2(5f * lado, 0f), P(L.Trade.Worker));
            Alguem("guarda de pele de pedra", new float2(5f * lado, 1f), Petrea());
            Alguem("druida urso", new float2(6f * lado, -1f), Druida(L.Form.Bear));
            Alguem("miliciano", new float2(6f * lado, 1f), Miliciano(L.Militia.Spear));
            void Corpo(string nome, bool pacto) => o.Acompanhar(nome, () =>
            {
                using var q = em.CreateEntityQuery(typeof(ForestCreature));
                using var all = q.ToComponentDataArray<ForestCreature>(Allocator.Temp);
                foreach (ForestCreature c in all)
                    if (c.Kind == ForestCreatureKind.Guardian && c.Pact == pacto && (pacto || c.Id == g.Id)) return c.Health / ForestRules.GuardianHealth;
                return float.NaN;
            });
            Corpo("guardião", false);
            Corpo("guardião do pacto", true);
            o.Observar("sem a ferramenta", () => Quem<Disarmed>(em));
            o.Chao(em);
            void Passos(float segundos) { for (int i = 0; i < (int)(segundos / Longo); i++) { f.Tick(); o.Olhar(); } }
            Passos(60f);
            // Arisca, com alguém cortando: a ferramenta no chão, sem ferir.
            f.Favor = -20;
            Entity lenhador = Alguem("lenhador", new float2(4f * lado, 3f), P(L.Trade.Worker));
            em.SetComponentData(lenhador, new VillagerTask { Kind = TaskKind.Chop, Target = em.GetComponentData<VillagerBody>(lenhador).Feet + new int3(2, 0, 0) });
            Passos(20f);
            // O pacto: outro guardião, já no lugar, contra um chefe orc parado.
            em.SetComponentData(lenhador, new VillagerTask());
            f.Favor = 50;
            float3 posto = VillagerBody.Centre(f.Feet(g.Home.xz + new float2(-4f * lado, 8f)));
            DynamicBuffer<ForestGuardian> guards = em.GetBuffer<ForestGuardian>(colony);
            ForestGuardian outro = guards[1];
            outro.Away = true; outro.AwayAt = posto; outro.Arrives = f.Now; outro.Health = ForestRules.GuardianHealth;
            guards[1] = outro;
            Entity orc = em.CreateEntity(typeof(Raider));
            float health = Combat.RaiderHealth(RaiderKind.Chief);
            em.SetComponentData(orc, new Raider { Kind = RaiderKind.Chief, Position = posto + new float3(1.2f, 0f, 0f), Health = health, MaxHealth = health });
            o.Acompanhar("chefe orc", () => em.Exists(orc) ? em.GetComponentData<Raider>(orc).Health / health : float.NaN);
            Passos(20f);
            return o.Fechar();
        }

        static Folha Vulcao()
        {
            using var a = new ArenaDeCombate("C7", Curto);
            EntityManager em = a.Em;
            a.Luta<VolcanoLifeSystem>();
            var o = new OuroDeCombate("C7-vulcao", "salamandra e a queimadura, escaravelho que encolhe, elemental de fogo e a madeira (D3, D5, D9, D19)", Curto);
            Pessoas(a, o, ("guarda", Em(20, 20), Guarda(espada: true, elmo: true)), ("civil da salamandra", Em(19, 21), P(L.Trade.Worker)),
                ("miliciano com óleo", Em(30, 20), Miliciano(L.Militia.Spear, oleo: true)), ("cavaleiro", Em(31, 21), P(L.Trade.Knight)), ("druida lobo", Em(30, 21), Druida(L.Form.Wolf)),
                ("guarda que se defende", Em(41, 25), Guarda(defende: true, estelar: true)), ("arqueira", Em(44, 27), P(L.Trade.Archer)));
            a.Bloco(new int3(40, Floor, 26), BlockIds.Planks);
            a.Terreno();
            void Bicho(string nome, VolcanoCreatureKind k, int3 pes)
            {
                Entity e = VolcanoLifeSystem.SpawnNow(em, k, VillagerBody.Centre(pes));
                o.Acompanhar(nome, () => em.Exists(e) ? em.GetComponentData<VolcanoCreature>(e).Health / em.GetComponentData<VolcanoCreature>(e).MaxHealth : float.NaN);
                if (k == VolcanoCreatureKind.Beetle)
                    o.Observar("escaravelho encolhido", () => em.Exists(e) && em.GetComponentData<VolcanoCreature>(e).CurledUntil > a.Now ? "sim" : "");
            }
            Bicho("salamandra", VolcanoCreatureKind.Salamander, Em(19, 20));
            Bicho("salamandra do civil", VolcanoCreatureKind.Salamander, Em(17, 22));
            Bicho("escaravelho", VolcanoCreatureKind.Beetle, Em(31, 20));
            Bicho("elemental de fogo", VolcanoCreatureKind.FireElemental, Em(39, 24));
            o.Observar("a tábua", () => VoxelWorldBootstrap.TryGetBlock(em, new int3(40, Floor, 26), out ushort b) && b == BlockIds.Planks ? "de pé" : "");
            o.Chao(em);
            Correr(a, o, 60f);
            return o.Fechar();
        }

        static Folha Macico()
        {
            using var a = new ArenaDeCombate("C8", Curto);
            EntityManager em = a.Em;
            MassifSystem sistema = a.Luta<MassifSystem>();
            var o = new OuroDeCombate("C8-macico", "troll: soco, pedra e cura; elemental de gelo e o Calor (D3, D8, D9, D23, D25)", Curto);
            Massif.SetSite(em, new float2(32f, 24f), 120f, new int3(44, Floor + 1, 24), default);
            L.Person velho = Guarda(espada: true); velho.Retired = true;
            L.Person oleado = Guarda(); oleado.Oil = true;
            Pessoas(a, o, ("minerador", Em(34, 24), P(L.Trade.Worker, 60)), ("ao lado dele", Em(35, 24), P(L.Trade.Worker)), ("guarda com óleo", Em(41, 24), oleado),
                ("aposentado", Em(41, 23), velho), ("miliciano", Em(41, 25), Miliciano(L.Militia.Spear)), ("besteiro", Em(38, 18), Besteiro()));
            sistema.LookNow();
            a.Passo();
            Entity troll = Entity.Null;
            using (var q = em.CreateEntityQuery(typeof(MassifCreature))) if (!q.IsEmpty) troll = q.GetSingletonEntity();
            Assert.AreNotEqual(Entity.Null, troll, "o troll nasceu junto à mesa");
            float Vida(Entity e) => em.Exists(e) ? em.GetComponentData<MassifCreature>(e).Health / em.GetComponentData<MassifCreature>(e).MaxHealth : float.NaN;
            o.Acompanhar("troll", () => Vida(troll));
            o.Observar("alvo do troll", () => em.Exists(troll) && em.GetComponentData<MassifCreature>(troll).Target != 0 ? em.GetComponentData<MassifCreature>(troll).Target.ToString() : "");
            o.Chao(em);
            Correr(a, o, 60f);
            // Na nevasca: um elemental junto a um guarda e a um civil.
            WeatherSystem.Set(em, WeatherKind.Blizzard, 20f);
            Pessoas(a, o, ("guarda na nevasca", Em(20, 20), Guarda(elmo: true)), ("civil na nevasca", Em(21, 21), P(L.Trade.Worker)));
            Entity gelo = em.CreateEntity(typeof(MassifCreature));
            float3 canto = VillagerBody.Centre(Em(19, 21));
            em.SetComponentData(gelo, new MassifCreature { Kind = MassifCreatureKind.IceElemental, Position = canto, Home = canto,
                Health = MassifCreatureRules.ElementalHealth, MaxHealth = MassifCreatureRules.ElementalHealth });
            o.Acompanhar("elemental de gelo", () => Vida(gelo));
            Correr(a, o, 30f);
            return o.Fechar();
        }

        static Folha Pantano()
        {
            using var f = new SwampTests.Marsh("C9", Longo);
            EntityManager em = f.Em;
            f.RunVillagers = false;
            var o = new OuroDeCombate("C9-pantano", "lagarto e quem anda só, língua do sapo, aranha e o veneno, afogado e o Miasma (D3, D6, D13)", Longo);
            float2 lugar = f.Heart + new float2(70f, 10f);
            f.Load(lugar, 24);
            int id = 301;
            Entity Alguem(string nome, float2 onde, L.Person p)
            {
                Entity v = ArenaDeCombate.Gente(em, nome, f.Feet(onde), p, id++);
                o.Gente(em, nome, v);
                return v;
            }
            void Bicho(string nome, SwampCreatureKind k, Entity perto, float2 longe)
            {
                float3 at = em.GetComponentData<VillagerBody>(perto).Position;
                Entity e = SwampCreatures.Spawn(em, k, VillagerBody.Centre(f.Feet(at.xz + longe)), 0, false, f.Now);
                float cheia = em.GetComponentData<SwampCreature>(e).Health;
                o.Acompanhar(nome, () => em.Exists(e) ? em.GetComponentData<SwampCreature>(e).Health / cheia : float.NaN);
            }
            L.Person venenosa = Guarda(); venenosa.BladePoison = true;
            Entity so = Alguem("quem anda só", lugar + new float2(-14f, 0f), P(L.Trade.Worker, 45));
            Entity guarda = Alguem("guarda da lâmina envenenada", lugar + new float2(0f, -12f), venenosa);
            Entity urso = Alguem("druida urso", lugar + new float2(12f, 0f), Druida(L.Form.Bear));
            Alguem("miliciano com óleo", lugar + new float2(12f, 2f), Miliciano(L.Militia.Spear, oleo: true));
            Entity cacador = Alguem("caçador", lugar + new float2(0f, 12f), P(L.Trade.Trapper));
            Bicho("lagarto", SwampCreatureKind.Lizard, so, new float2(2f, 0f));
            Bicho("sapo", SwampCreatureKind.Frog, cacador, new float2(3f, 0f));
            Bicho("aranha", SwampCreatureKind.Spider, guarda, new float2(2f, 0f));
            Bicho("aranha do urso", SwampCreatureKind.Spider, urso, new float2(2f, 0f));
            o.Observar("envenenados", () => Quem<SpiderPoison>(em));
            o.Observar("puxados pela língua", () => Quem<Tongued>(em));
            o.Chao(em);
            void Passos(float segundos) { for (int i = 0; i < (int)(segundos / Longo); i++) { f.Tick(); o.Olhar(); } }
            Passos(60f);
            // De noite, na mancha, junto de uma raiz: um afogado e o Miasma do golpe dele.
            float2 mancha = (float2)f.Site.Roots[0] + new float2(5f, 3f);
            f.Load(mancha, 20);
            f.SetHour(f.Day + 1, 23f);
            Entity cortador = Alguem("quem corta a raiz", mancha, P(L.Trade.Worker));
            Alguem("guarda na mancha", mancha + new float2(1f, 1f), Guarda(elmo: true));
            Bicho("afogado", SwampCreatureKind.Drowned, cortador, new float2(2f, 0f));
            Passos(30f);
            return o.Fechar();
        }

        static Folha Caverna()
        {
            using var c = new DeepCaveTests.Deep("C10");
            c.RunVillagers = false;
            c.Create();
            EntityManager em = c.Em;
            var o = new OuroDeCombate("C10-caverna", "rastejante no escuro, que foge do tiro, e a sentinela de pedra (D3, D5, D6)", Longo);
            c.Tick(8);
            DeepHallState s = c.State;
            s.Crawlers = 2;
            c.State = s;
            foreach (var (e, _) in c.Creatures(DeepCreatureKind.Crawler)) em.DestroyEntity(e);
            c.Tick(8);
            int id = 401;
            var bichos = c.Creatures(DeepCreatureKind.Crawler);
            Assert.AreEqual(2, bichos.Count, "dois rastejantes no salão");
            for (int i = 0; i < 2; i++)
            {
                int3 pes = c.DarkSpot(minFromGlow: 8f, skip: i * 6);
                string nome = i == 0 ? "civil no escuro" : "arqueira no escuro";
                o.Gente(em, nome, ArenaDeCombate.Gente(em, nome, pes, P(i == 0 ? L.Trade.Worker : L.Trade.Archer), id++));
                Entity bicho = bichos[i].E;
                DeepCreature d = bichos[i].C;
                int3? perto = c.Floor(pes.xz + new int2(4, 0)) ?? c.Floor(pes.xz + new int2(-4, 0)) ?? c.Floor(pes.xz + new int2(0, 4)) ?? c.Floor(pes.xz + new int2(0, -4));
                if (perto.HasValue) d.Position = d.Goal = VillagerBody.Centre(perto.Value);
                em.SetComponentData(bicho, d);
                float vida = d.MaxHealth;
                o.Acompanhar($"rastejante {i + 1}", () => em.Exists(bicho) ? em.GetComponentData<DeepCreature>(bicho).Health / vida : float.NaN);
            }
            void Passos(float segundos) { for (int i = 0; i < (int)(segundos / Longo); i++) { c.Tick(); o.Olhar(); } }
            Passos(40f);
            // A ruína aberta: a sentinela acorda, com um guarda de óleo (que não vale na pedra) e um Druida urso junto dela.
            var pedra = c.Creatures(DeepCreatureKind.Sentinel);
            Assert.AreEqual(1, pedra.Count, "a sentinela está na ruína");
            Entity sentinela = pedra[0].E;
            float cheia = pedra[0].C.MaxHealth;
            o.Acompanhar("sentinela", () => em.Exists(sentinela) ? em.GetComponentData<DeepCreature>(sentinela).Health / cheia : float.NaN);
            L.Person oleado = Guarda(espada: true, elmo: true); oleado.Oil = true;
            int3 junto = (int3)math.floor(pedra[0].C.Position);
            VoxelReader w = c.Reader;
            int n = 0;
            for (int dx = -2; dx <= 2 && n < 2; dx++)
            for (int dz = -2; dz <= 2 && n < 2; dz++)
            {
                if (dx == 0 && dz == 0) continue;
                int3 pes = junto + new int3(dx, 0, dz);
                if (math.length(new float2(dx, dz)) > 1.6f || !Nav.IsStandable(ref w, pes)) continue;
                string nome = n == 0 ? "guarda com óleo" : "druida urso";
                o.Gente(em, nome, ArenaDeCombate.Gente(em, nome, pes, n == 0 ? oleado : Druida(L.Form.Bear), id++));
                w = c.Reader;
                n++;
            }
            Assert.AreEqual(2, n, "dois lugares junto da sentinela");
            VoxelWorldBootstrap.RequestEdit(em, c.Hall.RuinDoor, BlockIds.Air);
            VoxelWorldBootstrap.RequestEdit(em, c.Hall.RuinDoor + new int3(0, 1, 0), BlockIds.Air);
            o.Chao(em);
            Passos(60f);
            return o.Fechar();
        }

        static Folha Fauna()
        {
            using var a = new ArenaDeCombate("C11", Curto);
            EntityManager em = a.Em;
            a.Luta<WildFaunaSystem>().HuntsOn = false; // a cena guarda a conta da mordida; a caça e as brigas entre feras (BASE-5, 3.14) têm os testes delas
            var o = new OuroDeCombate("C11-fauna", "matilha, urso, urso-gigante, javali, lobo de guarda e boi (D1, D2, D3, D5, D8, D14)", Curto);
            void Bicho(string nome, WildAnimalKind k, int3 pes, byte variante = FaunaVariant.Normal, bool guarda = false, byte apelido = 0)
            {
                Entity e = WildFaunaSystem.Spawn(em, Regions.Of(pes.xz), k, VillagerBody.Centre(pes), 0f, variante);
                WildAnimal w = em.GetComponentData<WildAnimal>(e);
                w.Marked = !guarda;
                if (guarda) { w.Tamed = true; w.Name = apelido; w.FedDay = 2; }
                em.SetComponentData(e, w);
                if (guarda) em.AddBuffer<PatrolStep>(e);
                float cheia = w.MaxHealth;
                o.Acompanhar(nome, () => em.Exists(e) ? em.GetComponentData<WildAnimal>(e).Health / cheia : float.NaN);
            }
            L.Person oleado = Guarda(espada: true, elmo: true, colete: true, peca: 1.35f); oleado.Oil = true;
            Pessoas(a, o, ("civil", Em(18, 18), P(L.Trade.Worker)), ("guarda equipado", Em(24, 29), oleado), ("miliciano", Em(31, 18), Miliciano(L.Militia.Spear)),
                ("druida urso", Em(38, 18), Druida(L.Form.Bear)), ("caçador", Em(45, 30), P(L.Trade.Trapper)), ("que se defende", Em(46, 18), Guarda(estelar: true, defende: true)));
            Bicho("lobo 1", WildAnimalKind.Wolf, Em(20, 19));
            Bicho("lobo 2", WildAnimalKind.Wolf, Em(19, 20));
            Bicho("lobo-das-neves", WildAnimalKind.Wolf, Em(32, 19), FaunaVariant.Snow);
            Bicho("urso", WildAnimalKind.Bear, Em(25, 30));
            Bicho("javali-de-musgo", WildAnimalKind.MossBoar, Em(39, 19));
            Bicho("urso-gigante", WildAnimalKind.Bear, Em(45, 19), FaunaVariant.Giant);
            Bicho("lobo de guarda com nome", WildAnimalKind.Wolf, Em(31, 28), guarda: true, apelido: 1);
            Bicho("lobo do lobo de guarda", WildAnimalKind.Wolf, Em(32, 29));
            Entity boi = em.CreateEntity(typeof(Animal));
            em.SetComponentData(boi, new Animal { Kind = AnimalKind.Cattle, Position = VillagerBody.Centre(Em(38, 28)), Target = VillagerBody.Centre(Em(38, 28)), Health = 40f });
            o.Acompanhar("boi", () => em.Exists(boi) ? em.GetComponentData<Animal>(boi).Health / 40f : float.NaN);
            Bicho("lobo do boi", WildAnimalKind.Wolf, Em(39, 28));
            Entity orc = em.CreateEntity(typeof(Raider));
            em.SetComponentData(orc, new Raider { Position = VillagerBody.Centre(Em(31, 27)), Health = 24f, MaxHealth = 24f });
            o.Acompanhar("orc do lobo de guarda", () => em.Exists(orc) ? em.GetComponentData<Raider>(orc).Health / 24f : float.NaN);
            Correr(a, o, 60f);
            return o.Fechar();
        }
    }
}
