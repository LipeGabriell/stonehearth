using System.Collections.Generic;
using Hearth.Fighting;
using Hearth.Sheets;
using Hearth.Village;
using Hearth.Voxels.Construction;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using L = Hearth.Voxels.Tests.LegacyCombat;
using Person = Hearth.Voxels.Tests.LegacyCombat.Person;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// BASE-5, fase 1, lote 3: os golpes das fichas em jogo, com o javali-rei e o boneco de treino. Num
    /// mundo sem terreno (chão plano) quando a parede não importa; na arena de pedra, quando importa.
    /// </summary>
    public class CombateTests
    {
        /// <summary>Um mundo só com a luta: chão plano, relógio fixo.</summary>
        internal sealed class Ringue : System.IDisposable
        {
            public readonly World World;
            public readonly CombatSystem Combat;
            public readonly BodySpaceSystem Espaco;
            public EntityManager Em => World.EntityManager;
            public readonly float Dt;

            public Ringue(string name = "Ringue", float dt = 1f / 30f)
            {
                Assert.IsTrue(CombatSheets.Ready, SheetLibrary.LastReport?.Text());
                Dt = dt;
                World = new World(name);
                Colony.Ensure(Em);
                // Como no jogo em 1x: o relógio anda dois segundos por segundo na tela, e a ficha não vê isso.
                Colony.SetClock(Em, new ColonyClock { FixedDeltaTime = dt, TimeScale = 1f, CalendarRate = WorldTime.DefaultCalendarRate });
                Em.SetComponentData(Colony.Ensure(Em), new WorldTime { Seconds = 1000 });
                Combat = World.CreateSystemManaged<CombatSystem>();
                Espaco = World.CreateSystemManaged<BodySpaceSystem>();
            }

            public double Now => CombatClock.Now(Em);

            public void Passo(int vezes = 1)
            {
                for (int i = 0; i < vezes; i++)
                {
                    Combat.Update();
                    Espaco.Update();
                    WorldTime t = Em.GetComponentData<WorldTime>(Colony.Ensure(Em));
                    t.Seconds += Dt * WorldTime.DefaultCalendarRate;
                    Em.SetComponentData(Colony.Ensure(Em), t);
                }
            }

            public void Segundos(float s) => Passo((int)math.round(s / Dt));
            public Entity Criar(string ficha, float x, float z, float rumo = 0f, params string[] camadas) => CombateTests.Criar(Em, ficha, new float3(x, 0f, z), rumo, camadas);
            public Entity Gente(string nome, int x, int z, in Person p, int id) => ArenaDeCombate.Gente(Em, nome, new int3(x, 0, z), p, id);
            public void Dispose() => World.Dispose();
        }

        static Entity Criar(EntityManager em, string ficha, float3 at, float rumo = 0f, params string[] camadas)
        {
            Entity e = CombatFighters.Spawn(em, ficha, at, rumo, out string why, camadas);
            Assert.AreNotEqual(Entity.Null, e, why);
            return e;
        }

        static float Vida(EntityManager em, Entity e) => em.Exists(e) ? em.GetComponentData<Vitals>(e).Health : 0f;
        static float3 Onde(EntityManager em, Entity e) => em.GetComponentData<CombatBody>(e).Position;
        static Casting Golpe(EntityManager em, Entity e) => em.GetComponentData<Casting>(e);
        static bool Tem(EntityManager em, Entity e, string estado) { foreach (ActiveState s in em.GetBuffer<ActiveState>(e)) if (s.State == Estado(estado)) return true; return false; }
        static ushort Id(string golpe) { ushort i = CombatSheets.IndexOf(CombatSheets.Strike, golpe); Assert.AreNotEqual(SheetIds.None, i, golpe); return i; }
        static ushort Estado(string s) { ushort i = CombatSheets.IndexOf(CombatSheets.State, s); Assert.AreNotEqual(SheetIds.None, i, s); return i; }
        static List<Entity> Todos(EntityManager em, string ficha)
        {
            var l = new List<Entity>();
            foreach (Entity e in BenchCall.All<Fighter>(em)) if (CombatSheets.IdOf(CombatSheets.Fighter, em.GetComponentData<Fighter>(e).Sheet) == ficha) l.Add(e);
            return l;
        }
        static int NoChao(EntityManager em, Item item) { int n = 0; foreach (Entity e in BenchCall.All<GroundItem>(em)) { GroundItem g = em.GetComponentData<GroundItem>(e); if (g.Item == item) n += g.Count; } return n; }

        [OneTimeSetUp] public void Fichas() => Assert.IsTrue(SheetLibrary.Reload(out SheetReport r), r.Text());
        [TearDown] public void DeVolta() { if (SheetLibrary.LastReport == null || !SheetLibrary.LastReport.Ok) SheetLibrary.Reload(out _); }

        // ------------------------------------------------------------------ o javali-rei, só com o arquivo dele

        [Test]
        public void OJavaliRei_Investe_Fere_Empurra_ESoNoFimDoAviso()
        {
            using var r = new Ringue();
            Entity rei = r.Criar("javali-rei", 0f, 0f), boneco = r.Criar("boneco", 7f, 0f);
            float cheia = Vida(r.Em, boneco);
            r.Passo();
            Assert.AreEqual(Id("javali-rei.investida"), Golpe(r.Em, rei).Strike, "com o alvo a 7 blocos, escolhe a investida no primeiro quadro");
            double cai = Golpe(r.Em, rei).Ends;
            Assert.AreEqual(1.5, cai - r.Now, 2 * r.Dt, "1,5 s de aviso");
            while (r.Now < cai - 1e-6)
            {
                Assert.AreEqual(cheia, Vida(r.Em, boneco), "no aviso, nada fere");
                Assert.AreEqual(0f, Onde(r.Em, rei).x, 1e-4f, "e ele não sai do lugar");
                r.Passo();
            }
            r.Segundos(1f);
            // Peso 3 contra defesa 1: 4 × 2 ÷ 2 × 3 = 12 pontos, uma vez só, por mais que os dois andem juntos.
            Assert.AreEqual(cheia - 12f, Vida(r.Em, boneco), 1e-3f, "um acerto");
            Assert.AreEqual(3f, Onde(r.Em, boneco).x - 7f, 0.75f, "3 blocos para a frente da faixa");
            Assert.Greater(Onde(r.Em, rei).x, 8f, "percorreu a faixa");
            Assert.IsFalse(Tem(r.Em, rei, "atordoado"), "sem parede, não se atordoa");
        }

        /// <summary>Um segundo de ficha é um segundo na tela em 1x: na velocidade 2 passa na metade, em pausa não passa,
        /// e o ritmo do calendário não muda nada.</summary>
        [Test]
        public void OAvisoDaFicha_ContaNaTela_ERespeitaPausaEVelocidade([Values(1f, 2f)] float calendario)
        {
            int Quadros(float velocidade)
            {
                using var r = new Ringue();
                Colony.SetClock(r.Em, new ColonyClock { FixedDeltaTime = r.Dt, TimeScale = velocidade, CalendarRate = calendario });
                Entity rei = r.Criar("javali-rei", 0f, 0f), boneco = r.Criar("boneco", 7f, 0f);
                float cheia = Vida(r.Em, boneco);
                for (int i = 1; i < 400; i++)
                {
                    r.Combat.Update();
                    WorldTime t = r.Em.GetComponentData<WorldTime>(Colony.Ensure(r.Em));
                    t.Seconds += r.Dt * velocidade * calendario;
                    r.Em.SetComponentData(Colony.Ensure(r.Em), t);
                    if (Golpe(r.Em, rei).Advancing) return i;
                }
                Assert.AreEqual(cheia, Vida(r.Em, boneco), "parado, nada acontece");
                return -1;
            }
            Assert.AreEqual(45, Quadros(1f), 2, "1,5 s de aviso a 30 quadros por segundo");
            Assert.AreEqual(23, Quadros(2f), 2, "na velocidade 2, a metade");
            Assert.AreEqual(-1, Quadros(0f), "em pausa, nunca");
        }

        [Test]
        public void OJavaliRei_BateNaParede_EFicaAtordoado3Segundos()
        {
            using var a = new ArenaDeCombate("Parede", 1f / 30f);
            EntityManager em = a.Em;
            a.Luta<CombatSystem>();
            const int F = ArenaDeCombate.Floor;
            for (int z = 20; z <= 28; z++) for (int y = 0; y < 4; y++) a.Bloco(new int3(31, F + y, z), BlockIds.Stone);
            a.Terreno();
            Entity rei = Criar(em, "javali-rei", new float3(24.5f, F, 24.5f));
            CombatFighters.Order(em, rei, Id("javali-rei.investida"), new float3(35.5f, F, 24.5f));
            int passos = 0;
            while (!Tem(em, rei, "atordoado") && passos++ < 120) a.Passo();
            Assert.IsTrue(Tem(em, rei, "atordoado"), "parou no muro e ficou atordoado");
            Assert.Less(Onde(em, rei).x, 31f, "do lado de cá");
            Assert.Greater(Onde(em, rei).x, 29f, "encostado nele");
            Entity boneco = Criar(em, "boneco", Onde(em, rei) - new float3(1.5f, 0f, 0f));
            float cheia = Vida(em, boneco);
            int parado = 0;
            while (Tem(em, rei, "atordoado")) { a.Passo(); parado++; Assert.AreEqual(cheia, Vida(em, boneco), "atordoado, não bate"); Assert.Less(parado, 200); }
            Assert.AreEqual(90, parado, 3, "3 segundos");
            for (int i = 0; i < 60; i++) a.Passo();
            Assert.Less(Vida(em, boneco), cheia, "depois, volta a lutar");
        }

        [Test]
        public void OJavaliRei_ComMetadeDaVida_ChamaDois_UmaVez_RecarregaMaisRapido_ELargaOSaque()
        {
            using var r = new Ringue();
            EntityManager em = r.Em;
            Entity rei = r.Criar("javali-rei", 0f, 0f);
            r.Criar("boneco", 1.5f, 0f);
            void Ferir(Entity e, float vida) { Vitals v = em.GetComponentData<Vitals>(e); v.Health = vida; em.SetComponentData(e, v); }
            r.Passo(5);
            Ferir(rei, 81f);
            r.Segundos(3f);
            Assert.AreEqual(0, Todos(em, "javali-de-treino").Count, "com 81 de 160, ainda não");
            Ferir(rei, 80f);
            r.Segundos(2.5f);
            List<Entity> chamados = Todos(em, "javali-de-treino");
            Assert.AreEqual(2, chamados.Count, "chamou dois");
            Assert.AreEqual(em.GetComponentData<Fighter>(rei).Id, em.GetComponentData<Fighter>(chamados[0]).Owner);
            foreach (Entity c in chamados) Assert.LessOrEqual(math.distance(Onde(em, c), Onde(em, rei)), 8f, "perto dele");
            Assert.AreEqual(0.6f, em.GetComponentData<Fighter>(rei).CooldownTimes, 1e-6f);
            foreach (Entity c in chamados) Ferir(c, 0f);
            Ferir(rei, 150f);
            r.Segundos(1f);
            Ferir(rei, 40f);
            r.Segundos(4f);
            Assert.AreEqual(0, Todos(em, "javali-de-treino").Count, "uma vez só, mesmo curado e ferido de novo");
            int carne = NoChao(em, Item.Meat), peles = NoChao(em, Item.ThickPelt);
            Assert.AreEqual((6, 0), (carne, peles), "a carne dos dois chamados");
            Ferir(rei, 0f);
            r.Passo();
            Assert.IsFalse(em.Exists(rei));
            Assert.AreEqual((carne + 8, 3), (NoChao(em, Item.Meat), NoChao(em, Item.ThickPelt)), "8 carnes e 3 peles grossas");
        }

        // ------------------------------------------------------------------ as formas e os efeitos, no boneco

        [Test]
        public void QuemSaiDaArea_NaoEFerido_EQuemEntra_E()
        {
            using var r = new Ringue();
            EntityManager em = r.Em;
            Entity fera = r.Criar("javali-de-treino", 0f, 0f), sai = r.Criar("boneco", 5f, 0f), entra = r.Criar("boneco", 9f, 0f);
            float cheia = Vida(em, sai);
            void Ir(Entity e, float x) { CombatBody b = em.GetComponentData<CombatBody>(e); b.Position = new float3(x, 0f, 0f); em.SetComponentData(e, b); }
            CombatFighters.Order(em, fera, Id("boneco.circulo"));
            r.Segundos(1.9f);
            Assert.IsTrue(Golpe(em, fera).Active);
            Ir(sai, 6.2f);
            Ir(entra, 5.8f);
            r.Segundos(0.3f);
            Assert.AreEqual(cheia, Vida(em, sai), "6,2 está fora de um círculo de 6");
            Assert.Less(Vida(em, entra), cheia, "5,8 está dentro");
            Assert.Greater(Onde(em, entra).x, 8.5f, "e foi empurrado para fora");
        }

        [Test]
        public void CadaForma_FereSoQuemEstaNela()
        {
            using var r = new Ringue();
            EntityManager em = r.Em;
            Entity fera = r.Criar("javali-rei", 0f, 0f);
            CombatBody corpo = em.GetComponentData<CombatBody>(fera);
            corpo.Home = new float3(500f, 0f, 0f); // o território dele é longe: só bate quando mandam
            em.SetComponentData(fera, corpo);
            var bonecos = new Dictionary<int2, Entity>();
            for (int x = -10; x <= 14; x += 2) for (int z = -10; z <= 10; z += 2) if (x != 0 || z != 0) bonecos[new int2(x, z)] = r.Criar("boneco", x, z);
            foreach (string golpe in new[] { "boneco.cone", "boneco.linha", "boneco.circulo", "boneco.pedra", "boneco.flecha" })
            {
                foreach (var p in bonecos)
                {
                    CombatBody b = em.GetComponentData<CombatBody>(p.Value);
                    b.Position = new float3(p.Key.x, 0f, p.Key.y);
                    em.SetComponentData(p.Value, b);
                    em.SetComponentData(p.Value, new Vitals { Health = 400f, MaxHealth = 400f });
                    em.GetBuffer<ActiveState>(p.Value).Clear();
                }
                CombatBody reset = em.GetComponentData<CombatBody>(fera);
                reset.Position = 0f;
                em.SetComponentData(fera, reset);
                var alvo = new float3(6f, 0f, 0f);
                CombatFighters.Order(em, fera, Id(golpe), alvo);
                StrikeBlob s = CombatSheets.Blob.Value.Strikes[Id(golpe)];
                r.Passo();
                StrikeArea area = StrikeArea.Of(s, Golpe(em, fera).At, Golpe(em, fera).Dir);
                r.Segundos(s.Warn + (s.Speed > 0f ? 6f / s.Speed : 0f) + 0.2f);
                int dentro = 0;
                foreach (var p in bonecos)
                {
                    bool na = area.Contains(new float3(p.Key.x, 0f, p.Key.y));
                    if (na) dentro++;
                    Assert.AreEqual(na, Vida(em, p.Value) < 400f, $"{golpe}: o boneco em {p.Key} ({area.Kind}, centro {area.At}, rumo {area.Dir})");
                }
                Assert.Greater(dentro, 0, golpe + " pegou alguém");
                foreach (Entity z in BenchCall.All<GroundZone>(em)) em.DestroyEntity(z);
            }
        }

        [Test]
        public void VeneNoEFogo_CorremNoPrazo_ParamNoPiso_ERespeitamAResistencia()
        {
            using var r = new Ringue();
            EntityManager em = r.Em;
            Entity a = r.Criar("boneco", 0f, 0f), b = r.Criar("boneco", 5f, 0f), rei = r.Criar("javali-rei", 40f, 0f);
            CombatFighters.AddState(em, a, Estado("veneno-de-aranha"), r.Now + 20);
            CombatFighters.AddState(em, b, Estado("queimadura"), r.Now + 4);
            CombatFighters.AddState(em, rei, Estado("queimadura"), r.Now + 4);
            r.Segundos(10f);
            Assert.AreEqual(400f - 40f, Vida(em, a), 0.3f, "1% por segundo");
            Assert.AreEqual(400f * (1f - 0.05f * 4f * 1.5f), Vida(em, b), 1.5f, "5% por segundo durante 4 s, e o boneco sofre 1,5 com fogo");
            Assert.AreEqual(160f * 0.8f, Vida(em, rei), 0.6f);
            Assert.IsFalse(Tem(em, b, "queimadura"), "passou");
            em.SetComponentData(a, new Vitals { Health = 22f, MaxHealth = 400f });
            r.Segundos(9f);
            Assert.AreEqual(20f, Vida(em, a), 0.01f, "para em 5% e não derruba");
            // Pôr de novo estica o prazo, sem somar.
            CombatFighters.AddState(em, b, Estado("queimadura"), r.Now + 4);
            CombatFighters.AddState(em, b, Estado("queimadura"), r.Now + 2);
            Assert.AreEqual(1, em.GetBuffer<ActiveState>(b).Length);
            Assert.AreEqual(r.Now + 4, em.GetBuffer<ActiveState>(b)[0].Until, 1e-6);
        }

        [Test]
        public void OFogoNoChao_PegaQuemPisa_SoSeForInimigo_EApagaNoPrazo()
        {
            using var r = new Ringue();
            EntityManager em = r.Em;
            Entity rei = r.Criar("javali-rei", 0f, 0.5f), amigo = r.Criar("javali-de-treino", 30f, 30f);
            CombatFighters.Order(em, rei, Id("boneco.linha"), new float3(8f, 0f, 0.5f));
            r.Segundos(2.2f);
            List<Entity> zonas = BenchCall.All<GroundZone>(em);
            Assert.AreEqual(1, zonas.Count);
            DynamicBuffer<ZoneCell> cells = em.GetBuffer<ZoneCell>(zonas[0]);
            Assert.That(cells.Length, Is.InRange(11, 13), "uma célula de largura por 12 de comprimento");
            float3 fogo = CombatGround.Centre(cells[cells.Length - 1].Cell);
            Entity pisa = Criar(em, "boneco", fogo);
            CombatBody b = em.GetComponentData<CombatBody>(amigo);
            b.Position = b.Home = CombatGround.Centre(cells[0].Cell);
            em.SetComponentData(amigo, b);
            r.Passo(2);
            Assert.IsTrue(Tem(em, pisa, "queimadura"));
            Assert.IsFalse(Tem(em, amigo, "queimadura"), "a área do próprio lado não fere aliado");
            r.Segundos(10.2f);
            Assert.AreEqual(0, BenchCall.All<GroundZone>(em).Count, "apagou");
        }

        [Test]
        public void AParede_ProtegeDaFlecha_NaoDaPedra_EOTeto_DaChuva()
        {
            using var a = new ArenaDeCombate("Abrigo", 1f / 30f);
            EntityManager em = a.Em;
            a.Luta<CombatSystem>();
            const int F = ArenaDeCombate.Floor;
            for (int z = 18; z <= 30; z++) for (int y = 0; y < 5; y++) a.Bloco(new int3(28, F + y, z), BlockIds.Stone);
            for (int x = 40; x <= 44; x++) for (int z = 20; z <= 24; z++) a.Bloco(new int3(x, F + 4, z), BlockIds.StoneBrick);
            a.Terreno();
            Entity fera = Criar(em, "javali-de-treino", new float3(24.5f, F, 24.5f)), atras = Criar(em, "boneco", new float3(31.5f, F, 24.5f)), debaixo = Criar(em, "boneco", new float3(42.5f, F, 22.5f));
            CombatBody b = em.GetComponentData<CombatBody>(fera);
            b.Home = new float3(500f, F, 0f);
            em.SetComponentData(fera, b);
            void Mandar(string golpe, float3 em_)
            {
                b = em.GetComponentData<CombatBody>(fera);
                b.Position = new float3(24.5f, F, 24.5f);
                em.SetComponentData(fera, b);
                CombatFighters.Order(em, fera, Id(golpe), em_);
                for (int i = 0; i < 120; i++) a.Passo();
            }
            Mandar("boneco.cone", new float3(31.5f, F, 24.5f));
            Assert.AreEqual(400f, Vida(em, atras), "o sopro não atravessa a parede");
            Mandar("boneco.pedra", new float3(31.5f, F, 24.5f));
            Assert.Less(Vida(em, atras), 400f, "a pedra passa por cima");
            Mandar("boneco.chuva", new float3(42.5f, F, 22.5f));
            Assert.AreEqual(400f, Vida(em, debaixo), "o teto protege da chuva");
        }

        // ------------------------------------------------------------------ aldeões contra uma ficha

        [Test]
        public void OsAldeoes_BatemEApanham_PelaContaInteira()
        {
            using var r = new Ringue();
            EntityManager em = r.Em;
            var p = new Person { Trade = L.Trade.Guard, StarBlade = true, Helmet = true, Stamina = 40, WeaponQuality = 1.2f, ArmorQuality = 1.1f, Scar = true };
            Entity guarda = r.Gente("Guarda", 0, 0, p, 11), civil = r.Gente("Civil", 6, 6, Person.Of(L.Trade.Worker), 12);
            Entity rei = r.Criar("javali-rei", 1.9f, 0.5f);
            CombatNumbers eu = FichasDeAntes.Numeros(p), ele = em.GetComponentData<FighterNumbers>(rei).Value;
            r.Passo();
            Assert.AreEqual(CombatMath.Resolve(eu, ele, new Blow { Weight = r.Dt }).Points, 160f - Vida(em, rei), 1e-4f, "a lâmina estelar, com a qualidade, vale contra ficha nova");
            float antes = em.GetComponentData<VillagerNeeds>(guarda).Health;
            for (int i = 0; i < 10 && em.GetComponentData<VillagerNeeds>(guarda).Health == antes; i++) r.Passo();
            Assert.AreEqual(CombatMath.Resolve(ele, eu, new Blow { Weight = 1.5f }).Share, antes - em.GetComponentData<VillagerNeeds>(guarda).Health, 1e-5f, "as presas, com elmo, qualidade e cicatriz contando");
            Assert.AreEqual(1f, em.GetComponentData<VillagerNeeds>(civil).Health, "o civil longe não apanha nem bate");
            // Até cair: derruba em 10%, e quem caiu deixa de ser alvo no mesmo quadro.
            for (int i = 0; i < 6000 && !em.HasComponent<KnockedOut>(guarda) && em.Exists(rei); i++)
            {
                if (em.Exists(rei)) em.SetComponentData(rei, new Vitals { Health = 160f, MaxHealth = 160f });
                r.Passo();
            }
            Assert.IsTrue(em.HasComponent<KnockedOut>(guarda), "caiu");
            Assert.AreEqual(0.1f, em.GetComponentData<VillagerNeeds>(guarda).Health, 1e-4f);
            r.Passo();
            Assert.AreNotEqual(11, em.GetComponentData<CombatIntent>(rei).Target, "não bate em quem está caído");
        }

        /// <summary>A flecha de obsidiana soma 1 por cima da qualidade, vale contra ficha nova e só se gasta no fim do
        /// ataque à vila em que ele lutou, como contra os bichos de hoje.</summary>
        [Test]
        public void AFlechaDeObsidiana_Soma_EGastaNoFimDoAtaque()
        {
            using var r = new Ringue();
            EntityManager em = r.Em;
            var p = new Person { Trade = L.Trade.Archer, ObsidianArrow = true, Stamina = 40, WeaponQuality = 1.2f, ArmorQuality = 1f };
            Entity arqueira = r.Gente("Arqueira", 0, 0, p, 31);
            Entity boneco = r.Criar("boneco", 5f, 0f);
            Fighter f = em.GetComponentData<Fighter>(boneco);
            f.Side = (byte)CombatSheets.IndexOf(CombatSheets.Side, "feras");
            em.SetComponentData(boneco, f);
            float defesa = em.GetComponentData<FighterNumbers>(boneco).Value.PlainDefense;
            float Passo()
            {
                float antes = Vida(em, boneco);
                r.Passo();
                return antes - Vida(em, boneco);
            }
            Passo();
            Assert.AreEqual((2f * 1.2f + 1f) * 2f / (1f + defesa) * r.Dt, Passo(), 1e-4f, "arco raro e a flecha");
            r.Segundos(3f);
            Assert.IsTrue(em.GetComponentData<Equipment>(arqueira).ObsidianArrow, "uma luta fora do ataque à vila não a gasta");
            VillagerLife vida = em.GetComponentData<VillagerLife>(arqueira);
            vida.Flags |= LifeFlags.FoughtThisRaid;
            em.SetComponentData(arqueira, vida);
            LivesSystem.EndRaid(em, true);
            Assert.IsFalse(em.GetComponentData<Equipment>(arqueira).ObsidianArrow, "acabou o ataque em que ela lutou");
            r.Segundos(1f); // o que ela leva é relido de meio em meio segundo
            Assert.AreEqual(2f * 1.2f * 2f / (1f + defesa) * r.Dt, Passo(), 1e-4f, "sem a flecha");
        }

        /// <summary>O aldeão do jogo vira os mesmos números que a tabela de golpes usa.</summary>
        [Test]
        public void OAldeaoDoJogo_ViraOsMesmosNumerosDaTabela()
        {
            using var r = new Ringue();
            Entity v = r.Gente("Alguém", 0, 0, Person.Of(L.Trade.Worker), 21);
            foreach (Person p in LegacyCombatTests.Gente())
            {
                ArenaDeCombate.Vestir(r.Em, v, p);
                CombatNumbers t = FichasDeAntes.Numeros(p), j = CombatVillagers.NumbersOf(r.Em, v);
                j.Exposure = t.Exposure; // "Defender-se" é lido a cada quadro, por fora
                string quem = $"{p.Trade}, {p.Form}, {p.Militia}";
                Assert.AreEqual((t.Attack, t.AttackStep, t.WeaponFactor, t.Ammo, t.AttackOnOrcs, t.Oil), (j.Attack, j.AttackStep, j.WeaponFactor, j.Ammo, j.AttackOnOrcs, j.Oil), quem);
                Assert.AreEqual((t.Defense, t.ArmorFactor, t.Scar, t.Stoneskin), (j.Defense, j.ArmorFactor, j.Scar, j.Stoneskin), quem);
                Assert.AreEqual(t.Points, j.Points, 1e-3f, quem);
                Assert.AreEqual((t.TradeDefense, t.FormFactor, t.Traits), (j.TradeDefense, j.FormFactor, j.Traits), quem);
                Assert.AreEqual(t.Resist, j.Resist, quem);
                FighterStats s = CombatVillagers.StatsOf(r.Em, v);
                Assert.AreEqual(t.Points, s.Health, 1e-3f);
                Assert.AreEqual(t.PlainDefense, s.Defense, 1e-4f);
                Assert.Greater(s.Pace, 0f);
                Assert.AreEqual(p.Fights || p.MilitiaFights || p.DruidFights || p.Trade == L.Trade.Trapper, s.Reach > 0f && s.Damage > 0f, quem);
            }
        }

        [Test]
        public void OsAtributosSomados_SaemDaFichaEDasCamadas()
        {
            using var r = new Ringue();
            Entity rei = r.Criar("javali-rei", 0f, 0f), velho = r.Criar("javali-rei", 9f, 0f, 0f, "patente.veterano-de-teste");
            FighterStats a = r.Em.GetComponentData<FighterStats>(rei), b = r.Em.GetComponentData<FighterStats>(velho);
            Assert.AreEqual((160f, 2f, 2.6f, 2.6f, 0f), (a.Health, a.Defense, a.Reach, a.Pace, a.Heal));
            Assert.AreEqual(8f, a.Damage, 1e-4f, "as presas: 1,5 s de golpe a cada 1,5 s");
            Assert.AreEqual((224f, 2.5f), (b.Health, b.Defense), "vida × 1,4 e defesa + 0,5");
            Assert.AreEqual(224f, Vida(r.Em, velho), 1e-3f);
            Assert.AreEqual(Entity.Null, CombatFighters.Spawn(r.Em, "javali-rey", 0f, 0f, out string why));
            StringAssert.Contains("Você quis dizer \"javali-rei\"?", why);
        }

        // ------------------------------------------------------------------ a decisão não espera

        [Test]
        public void ApanharOuPerderOAlvo_AcordaADecisaoNoMesmoQuadro()
        {
            using var r = new Ringue();
            EntityManager em = r.Em;
            Entity fera = r.Criar("javali-de-treino", 0f, 0f), um = r.Criar("boneco", 1.5f, 0f), dois = r.Criar("boneco", 0f, 8f);
            CombatIntent Quer() => em.GetComponentData<CombatIntent>(fera);
            int IdDe(Entity e) => em.GetComponentData<Fighter>(e).Id;
            r.Passo();
            Assert.AreEqual(IdDe(um), Quer().Target);
            // O alvo cai: no mesmo passo em que a vida dele acaba, já há outro. O próximo relógio estava longe.
            CombatIntent i = Quer();
            i.NextLook = r.Now + 100;
            em.SetComponentData(fera, i);
            em.SetComponentData(um, new Vitals { Health = 0.01f, MaxHealth = 400f });
            r.Passo();
            Assert.IsFalse(em.Exists(um), "o golpe contínuo o matou neste passo");
            Assert.AreEqual(IdDe(dois), Quer().Target, "e o alvo novo saiu no mesmo passo");
            // Apanhar de outro: idem.
            i = Quer();
            i.NextLook = r.Now + 100;
            em.SetComponentData(fera, i);
            Entity arqueira = r.Gente("Arqueira", 0, -5, Person.Of(L.Trade.Archer), 31);
            r.Passo();
            Assert.AreEqual(em.GetComponentData<Villager>(arqueira).Id, Quer().Target, "vira para quem o feriu, no mesmo passo");
            // Uma área marcada em cima dele acorda a decisão.
            Entity mestre = r.Criar("boneco", -4f, 0f);
            CombatFighters.Order(em, mestre, Id("boneco.circulo"));
            r.Passo(2);
            Assert.IsTrue(Quer().InDanger, "sabe que está numa área marcada");
        }

        [Test]
        public void DezNoMesmoAlvo_FicamEmVolta_SemUmDentroDoOutro()
        {
            using var a = new ArenaDeCombate("Roda", 1f / 30f);
            EntityManager em = a.Em;
            a.Luta<CombatSystem>();
            var espaco = a.Luta<BodySpaceSystem>();
            const int F = ArenaDeCombate.Floor;
            Entity boneco = Criar(em, "boneco", new float3(31.5f, F, 24.5f), 0f, "patente.veterano-de-teste");
            var feras = new List<Entity>();
            for (int i = 0; i < 10; i++) feras.Add(Criar(em, "javali-de-treino", new float3(24.5f + 1.3f * (i % 5), F, 17.5f + 3f * (i / 5))));
            foreach (Entity e in feras) { CombatBody b = em.GetComponentData<CombatBody>(e); b.Home = new float3(31.5f, F, 24.5f); em.SetComponentData(e, b); }
            for (int i = 0; i < 180; i++) { a.Passo(); em.SetComponentData(boneco, new Vitals { Health = 560f, MaxHealth = 560f }); }
            Assert.Greater(CorposTests.Menor(espaco, out string quem), -0.03f, "nenhum corpo dentro de outro: " + quem);
            int batendo = 0;
            foreach (Entity e in feras) if (em.GetComponentData<CombatIntent>(e).Seat is { Has: true, Ring: 0 } && math.distance(Onde(em, e), Onde(em, boneco)) <= 2.2f) batendo++;
            Assert.That(batendo, Is.InRange(5, 8), "encosta quem cabe em volta dele");
            foreach (Entity e in feras) Assert.Less(math.distance(Onde(em, e), Onde(em, boneco)), 7f, "e os outros esperam logo atrás");
        }

        // ------------------------------------------------------------------ onde é perigoso e por onde se sai

        [Test]
        public void OPerigo_DizQuandoCai_DeQueLadoE_EASaidaMaisPerto()
        {
            using var r = new Ringue();
            EntityManager em = r.Em;
            Entity rei = r.Criar("javali-rei", 0.5f, 0.5f);
            CombatBody b = em.GetComponentData<CombatBody>(rei);
            b.Home = new float3(500f, 0f, 0f);
            em.SetComponentData(rei, b);
            Entity dentro = r.Gente("Dentro", 3, 0, Person.Of(L.Trade.Worker), 41), fora = r.Gente("Fora", 12, 0, Person.Of(L.Trade.Worker), 42);
            Entity amigo = r.Criar("javali-de-treino", 2.5f, 2.5f);
            CombatFighters.Order(em, rei, Id("boneco.circulo")); // raio 6 em volta dele
            r.Passo(2);
            var respostas = new List<DangerAnswer>();
            r.Combat.Ask(new[] { dentro, fora, amigo }, respostas);
            DangerAnswer d = respostas[0];
            Assert.IsTrue(d.Inside);
            Assert.AreEqual(Golpe(em, rei).Ends, d.Lands, 1e-6);
            Assert.AreEqual((em.GetComponentData<Fighter>(rei).Side, em.GetComponentData<Fighter>(rei).Id), (d.Side, d.Owner), "de que lado é, e de quem");
            Assert.AreEqual(1f, d.Away.x, 1e-4f, "para longe do meio dela");
            Assert.IsTrue(d.HasExit);
            Assert.IsFalse(r.Combat.Dangers[0].Area.Contains(CombatGround.Centre(d.Exit)));
            Assert.GreaterOrEqual(d.Exit.x, 6, "a borda mais perto, do lado em que está");
            Assert.LessOrEqual(d.Steps, 4f, "em linha reta seriam 4 passos");
            Assert.IsFalse(respostas[1].Inside, "a 12 blocos, não");
            Assert.IsFalse(respostas[2].Inside, "a área do próprio lado não é perigo");
            r.Combat.Ask(new[] { dentro }, respostas);
            Assert.AreEqual(d.Exit, respostas[0].Exit, "perguntar de novo dá a mesma saída");
        }

        [Test]
        public void VinteNaMesmaArea_SaemPorVinteCelulas_ENuncaParaDentroDeOutra()
        {
            using var r = new Ringue();
            EntityManager em = r.Em;
            Entity rei = r.Criar("javali-rei", 0.5f, 0.5f), outro = r.Criar("javali-rei", 11.5f, 0.5f);
            foreach (Entity e in new[] { rei, outro }) { CombatBody b = em.GetComponentData<CombatBody>(e); b.Home = new float3(500f, 0f, 0f); em.SetComponentData(e, b); CombatFighters.Order(em, e, Id("boneco.circulo")); }
            var gente = new List<Entity>();
            for (int i = 0; i < 20; i++) gente.Add(r.Gente("G" + i, i % 5, i / 5 - 2, Person.Of(L.Trade.Worker), 60 + i));
            r.Passo(2);
            var respostas = new List<DangerAnswer>();
            r.Combat.Ask(gente, respostas);
            var saidas = new HashSet<int3>();
            for (int i = 0; i < 20; i++)
            {
                Assert.IsTrue(respostas[i].Inside && respostas[i].HasExit, $"pessoa {i}");
                Assert.IsTrue(saidas.Add(respostas[i].Exit), "uma célula para cada um");
                foreach (DangerArea a in r.Combat.Dangers) Assert.IsFalse(a.Area.Contains(CombatGround.Centre(respostas[i].Exit)), $"a saída {respostas[i].Exit} não cai em outra área");
            }
        }

        [Test]
        public void ASaida_NaoAtravessaParede_ESemSaida_Diz()
        {
            using var a = new ArenaDeCombate("Saídas", 1f / 30f);
            EntityManager em = a.Em;
            CombatSystem luta = a.Luta<CombatSystem>();
            const int F = ArenaDeCombate.Floor;
            // Um corredor fechado de um lado: a borda perto é atrás da parede; a saída a pé é para o outro.
            for (int x = 28; x <= 36; x++) for (int z = 22; z <= 26; z++) for (int y = 0; y < 4; y++)
                if (z == 22 || z == 26 || x == 36) a.Bloco(new int3(x, F + y, z), BlockIds.Stone);
            // E uma caixa fechada.
            for (int x = 39; x <= 41; x++) for (int z = 22; z <= 24; z++) for (int y = 0; y < 4; y++)
                if (x != 40 || z != 23) a.Bloco(new int3(x, F + y, z), BlockIds.Stone);
            a.Terreno();
            Entity no = a.Gente("no corredor", new int3(34, F, 24), Person.Of(L.Trade.Worker)), preso = a.Gente("preso", new int3(40, F, 23), Person.Of(L.Trade.Worker));
            Entity rei = Criar(em, "javali-rei", new float3(35.5f, F, 18.5f));
            CombatBody b = em.GetComponentData<CombatBody>(rei);
            b.Home = new float3(500f, F, 0f);
            b.Position = new float3(35.5f, F, 24.5f);
            em.SetComponentData(rei, b);
            CombatFighters.Order(em, rei, Id("boneco.circulo"));
            a.Passo(); a.Passo();
            var respostas = new List<DangerAnswer>();
            luta.Ask(new[] { no, preso }, respostas);
            Assert.IsTrue(respostas[0].Inside && respostas[0].HasExit);
            Assert.LessOrEqual(respostas[0].Exit.x, 29, "pelo corredor, para longe do fundo");
            Assert.Greater(respostas[0].Steps, 4f);
            Assert.IsTrue(respostas[1].Inside);
            Assert.IsFalse(respostas[1].HasExit, "sem saída, a resposta diz");
        }

        // ------------------------------------------------------------------ save, recarga, repetição

        /// <summary>Duas lutas salvas são a mesma: o mesmo texto fora dos números quebrados, e estes iguais a menos de
        /// <paramref name="folga"/>. O JsonUtility perde o último bit de um número ao gravar e ler, então texto igual não serve.</summary>
        static void MesmaLuta(string a, string b, double folga, string quando)
        {
            const string Quebrado = @"-?\d+(\.\d+)?(E-?\d+)?(?=[,}\]])";
            Assert.AreEqual(System.Text.RegularExpressions.Regex.Replace(a, Quebrado, "#"), System.Text.RegularExpressions.Regex.Replace(b, Quebrado, "#"), quando);
            var na = System.Text.RegularExpressions.Regex.Matches(a, Quebrado);
            var nb = System.Text.RegularExpressions.Regex.Matches(b, Quebrado);
            for (int i = 0; i < na.Count; i++)
            {
                double x = double.Parse(na[i].Value, System.Globalization.CultureInfo.InvariantCulture), y = double.Parse(nb[i].Value, System.Globalization.CultureInfo.InvariantCulture);
                Assert.AreEqual(x, y, folga, $"{quando}: perto de {a.Substring(System.Math.Max(0, na[i].Index - 30), 30)}");
            }
        }

        [Test]
        public void SalvarNoMeioDoAviso_ComEstadoRecargaAreaEFase_VoltaDoMesmoPonto()
        {
            Ringue Montar()
            {
                var r = new Ringue();
                Entity rei = r.Criar("javali-rei", 0f, 0f, 0f, "patente.veterano-de-teste"), boneco = r.Criar("boneco", 7f, 0f);
                r.Gente("Guarda", 0, 3, Person.Of(L.Trade.Guard), 51);
                Vitals v = r.Em.GetComponentData<Vitals>(rei);
                v.Health = 100f;
                r.Em.SetComponentData(rei, v);
                CombatFighters.AddState(r.Em, boneco, Estado("veneno-de-aranha"), r.Now + 12);
                CombatFighters.Order(r.Em, boneco, Id("boneco.linha"), new float3(2f, 0f, 0f));
                r.Segundos(2.6f); // o fogo no chão, a fase ligada, o chamado feito ou a caminho
                CombatFighters.Order(r.Em, rei, Id("boneco.chuva"), new float3(7f, 0f, 0f));
                r.Segundos(1.2f);
                return r;
            }
            string Foto(EntityManager em) => UnityEngine.JsonUtility.ToJson(CombatSave.Capture(em));
            using Ringue a = Montar();
            string meio = Foto(a.Em);
            StringAssert.Contains("boneco.chuva", meio, "salvo no meio do aviso");
            StringAssert.Contains("veneno-de-aranha", meio);
            StringAssert.Contains("fogo-no-chao", meio);
            StringAssert.Contains("patente.veterano-de-teste", meio);
            using var b = new Ringue("Carregado");
            WorldTime t = a.Em.GetComponentData<WorldTime>(Colony.Ensure(a.Em));
            b.Em.SetComponentData(Colony.Ensure(b.Em), t);
            Entity guarda = b.Gente("Guarda", 0, 3, Person.Of(L.Trade.Guard), 51);
            b.Em.SetComponentData(guarda, a.Em.GetComponentData<VillagerNeeds>(BenchCall.All<Villager>(a.Em)[0]));
            b.Em.SetComponentData(guarda, a.Em.GetComponentData<VillagerBody>(BenchCall.All<Villager>(a.Em)[0]));
            CombatSave.Restore(b.Em, UnityEngine.JsonUtility.FromJson<CombatSave>(meio));
            MesmaLuta(meio, Foto(b.Em), 1e-5, "o que entrou é o que saiu");
            for (int i = 0; i < 20; i++)
            {
                a.Segundos(0.5f);
                b.Segundos(0.5f);
                MesmaLuta(Foto(a.Em), Foto(b.Em), 1e-3, $"{(i + 1) * 0.5f} s depois, as duas lutas são a mesma");
            }
        }

        [Test]
        public void UmaFichaQueSumiu_NaoVolta_EOLogDizQual()
        {
            using var r = new Ringue();
            r.Criar("javali-rei", 0f, 0f);
            CombatSave save = CombatSave.Capture(r.Em);
            save.fighters[0].sheet = "monstro-antigo";
            using var b = new Ringue("Sem a ficha");
            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Warning, new System.Text.RegularExpressions.Regex("não existe mais lutador \"monstro-antigo\""));
            CombatSave.Restore(b.Em, save);
            Assert.AreEqual(0, BenchCall.All<Fighter>(b.Em).Count);
        }

        [Test]
        public void RecarregarComALutaEmCurso_MudaOProximoGolpe_ESemReiniciarNada()
        {
            using var r = new Ringue();
            EntityManager em = r.Em;
            Entity rei = r.Criar("javali-rei", 0f, 0f), lado = r.Criar("boneco", 7f, 3f), alvo = r.Criar("boneco", 7f, 0f);
            CombatBody b = em.GetComponentData<CombatBody>(rei);
            b.Home = new float3(500f, 0f, 0f);
            em.SetComponentData(rei, b);
            em.SetComponentData(rei, new Vitals { Health = 120f, MaxHealth = 160f });
            void Investir() { b = em.GetComponentData<CombatBody>(rei); b.Position = 0f; em.SetComponentData(rei, b); CombatFighters.Order(em, rei, Id("javali-rei.investida"), new float3(7f, 0f, 0f)); r.Segundos(3.2f); }
            Investir();
            Assert.AreEqual(400f, Vida(em, lado), "a 3 do meio de uma faixa de 2, não pega");
            Assert.Less(Vida(em, alvo), 400f);
            try
            {
                List<(string File, string Text)> files = SheetLibrary.ReadFolder(SheetLibrary.Folder);
                for (int i = 0; i < files.Count; i++) files[i] = (files[i].File, files[i].Text.Replace("\"largura\": 2, \"altura\": 2", "\"largura\": 6, \"altura\": 2").Replace("\"vida\": 160", "\"vida\": 320"));
                files.Add(("combate/bancada/aaa.json", "{ \"id\": \"aaa\", \"nome\": \"A\", \"lado\": \"feras\", \"vida\": 1, \"defesa\": 0, \"golpes\": [\"aaa.golpe\"], \"definicoes\": [ { \"id\": \"aaa.golpe\", \"nome\": \"G\", \"continuo\": true, \"forma\": { \"tipo\": \"corpo-a-corpo\" }, \"efeitos\": [ { \"tipo\": \"dano\" } ] } ] }"));
                Assert.IsTrue(SheetLibrary.Use(files, out SheetReport report), report.Text());
                r.Passo();
                Assert.AreEqual("javali-rei", CombatSheets.IdOf(CombatSheets.Fighter, em.GetComponentData<Fighter>(rei).Sheet), "o índice mudou, a ficha é a mesma");
                Assert.AreEqual(240f, Vida(em, rei), 0.5f, "a vida guarda a parte: três quartos de 320");
                Investir();
                Assert.Less(Vida(em, lado), 400f, "a faixa de 6 pega quem está a 3");
            }
            finally { SheetLibrary.Reload(out _); }
        }

        /// <summary>A mesma luta grande, com todos os golpes sorteados, dá o mesmo resultado sempre, com uma thread ou com todas.</summary>
        [Test]
        public void AMesmaLuta_DaOMesmo_EmTresRodadas_ComUmaECom8Threads()
        {
            string Rodar(int threads)
            {
                int antes = Unity.Jobs.LowLevel.Unsafe.JobsUtility.JobWorkerCount;
                Unity.Jobs.LowLevel.Unsafe.JobsUtility.JobWorkerCount = math.min(threads, Unity.Jobs.LowLevel.Unsafe.JobsUtility.JobWorkerMaximumCount);
                try
                {
                    using Ringue r = Grupo(10, 14);
                    r.Segundos(25f);
                    var gente = new System.Text.StringBuilder(UnityEngine.JsonUtility.ToJson(CombatSave.Capture(r.Em)));
                    foreach (Entity v in BenchCall.All<Villager>(r.Em)) gente.Append('|').Append(r.Em.GetComponentData<VillagerNeeds>(v).Health.ToString("R")).Append(r.Em.HasComponent<KnockedOut>(v));
                    return gente.ToString();
                }
                finally { Unity.Jobs.LowLevel.Unsafe.JobsUtility.JobWorkerCount = antes; }
            }
            string uma = Rodar(8);
            Assert.AreEqual(uma, Rodar(8));
            Assert.AreEqual(uma, Rodar(8));
            Assert.AreEqual(uma, Rodar(1), "com uma thread só");
        }

        /// <summary>Um grupo de guerreiros (um quarto de arqueiros) contra feras, em linhas a 6 blocos.</summary>
        internal static Ringue Grupo(int guerreiros, int feras, float dt = 1f / 30f)
        {
            var r = new Ringue($"{guerreiros} contra {feras}", dt);
            for (int i = 0; i < guerreiros; i++)
            {
                Person p = Person.Of(i % 4 == 3 ? L.Trade.Archer : L.Trade.Guard, 30 + i % 11);
                p.Helmet = i % 2 == 0;
                r.Gente("G" + i, i % 20, -(i / 20) * 2, p, 100 + i);
            }
            for (int i = 0; i < feras; i++)
            {
                Entity e = r.Criar(i % 7 == 0 ? "javali-rei" : "javali-de-treino", i % 20, 6f + 2f * (i / 20));
                CombatBody b = r.Em.GetComponentData<CombatBody>(e);
                b.Home = new float3(i % 20, 0f, 0f);
                r.Em.SetComponentData(e, b);
            }
            return r;
        }

        [Test]
        public void SemFichaNoMundo_OSistemaNaoFazNada()
        {
            using var r = new Ringue();
            Entity v = r.Gente("Alguém", 0, 0, Person.Of(L.Trade.Guard), 71);
            VillagerNeeds antes = r.Em.GetComponentData<VillagerNeeds>(v);
            r.Passo(30);
            Assert.AreEqual(antes.Health, r.Em.GetComponentData<VillagerNeeds>(v).Health);
            using var q = r.Em.CreateEntityQuery(typeof(CombatWorld));
            Assert.IsTrue(q.IsEmpty, "nem a entidade da luta é criada");
        }
    }

    /// <summary>O tempo da luta das fichas, nos mesmos tamanhos da medida da luta de hoje (LutaDeHojePerformanceTests).</summary>
    [Category("Stress")]
    public class CombatePerformanceTests
    {
        [TestCase(10, 14)]
        [TestCase(30, 40)]
        [TestCase(100, 40)]
        public void GuerreirosContraFeras(int guerreiros, int feras)
        {
            using CombateTests.Ringue r = CombateTests.Grupo(guerreiros, feras, 1f / 60f);
            EntityManager em = r.Em;
            void Curar()
            {
                foreach (Entity v in BenchCall.All<Villager>(em)) { VillagerNeeds n = em.GetComponentData<VillagerNeeds>(v); n.Health = 1f; em.SetComponentData(v, n); }
                foreach (Entity e in BenchCall.All<Fighter>(em)) { Vitals v = em.GetComponentData<Vitals>(e); v.Health = v.MaxHealth; em.SetComponentData(e, v); }
            }
            for (int i = 0; i < 180; i++) { r.Passo(); if (i % 10 == 0) Curar(); }
            const int Quadros = 400;
            var total = new double[Quadros];
            var dela = new double[Quadros];
            UnityEngine.Profiling.Recorder alocacoes = UnityEngine.Profiling.Recorder.Get("GC.Alloc");
            alocacoes.FilterToCurrentThread();
            int alocou = 0, quadrosQueAlocaram = 0;
            for (int i = 0; i < Quadros; i++)
            {
                if (i % 10 == 0) Curar();
                alocacoes.enabled = false;
                alocacoes.enabled = true;
                r.Combat.Update();
                alocacoes.enabled = false;
                if (alocacoes.sampleBlockCount > 0) { alocou += alocacoes.sampleBlockCount; quadrosQueAlocaram++; }
                total[i] = r.Combat.LastMs;
                dela[i] = r.Combat.LastMainMs;
                WorldTime t = em.GetComponentData<WorldTime>(Colony.Ensure(em));
                t.Seconds += r.Dt * WorldTime.DefaultCalendarRate;
                em.SetComponentData(Colony.Ensure(em), t);
            }
            string Conta(double[] ms) { System.Array.Sort(ms); double soma = 0; foreach (double m in ms) soma += m; return $"média {soma / ms.Length:0.000} ms, mediana {ms[ms.Length / 2]:0.000}, p99 {ms[ms.Length * 99 / 100]:0.000}"; }
            UnityEngine.Debug.Log($"[LutaDasFichas] {guerreiros} guerreiros contra {feras} feras: com a espera pelos jobs, {Conta(total)}; só a thread principal, {Conta(dela)}; {alocou} alocações em {quadrosQueAlocaram} de {Quadros} quadros");
        }

        [Test]
        public void AConta_PorChamada()
        {
            CombatNumbers a = CombatNumbers.Plain(42f, 4.5f, 3.75f), b = CombatNumbers.Plain(160f, 4f, 2f);
            var golpe = new Blow { Weight = 1f / 60f };
            using var soma = new NativeArray<float>(1, Allocator.TempJob);
            const int N = 1000000;
            var job = new ContaJob { A = a, B = b, Golpe = golpe, N = N, Soma = soma };
            job.Run();
            var relogio = System.Diagnostics.Stopwatch.StartNew();
            job.Run();
            relogio.Stop();
            UnityEngine.Debug.Log($"[LutaDasFichas] CombatMath.Resolve em Burst: {relogio.Elapsed.TotalMilliseconds * 1e6 / N:0.0} ns por conta ({soma[0]:0.0})");
        }

        [Unity.Burst.BurstCompile]
        struct ContaJob : Unity.Jobs.IJob
        {
            public CombatNumbers A, B;
            public Blow Golpe;
            public int N;
            public NativeArray<float> Soma;
            public void Execute()
            {
                float s = 0f;
                for (int i = 0; i < N; i++) { A.Attack = 1f + (i & 7); s += CombatMath.Resolve(A, B, Golpe).Points; }
                Soma[0] = s;
            }
        }
    }
}
