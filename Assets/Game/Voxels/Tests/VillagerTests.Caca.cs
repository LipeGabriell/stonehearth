using System.Collections.Generic;
using Hearth.Fighting;
using Hearth.Village;
using Hearth.Voxels.Construction;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels.Tests
{
    /// <summary>BASE-5, fase 2, lote 3 (3.14): a caça que se vê, a mesma presa da conta do dia, e cada um no seu território.</summary>
    public partial class VillagerTests
    {
        const float Passo = 1f / 15f;
        WildFaunaSystem _bichos;

        /// <summary>A manhã de um dia, um passo curto no relógio do jogo em 1x, alguém longe para a presa ter corpo, e a região com bichos.</summary>
        Entity Manha(float hora = 7f, byte cervos = 6, byte coelhos = 6)
        {
            RaidWorld(new int3(17, Floor, 17));
            Entity colony = Colony.Ensure(_em);
            Colony.SetClock(_em, new ColonyClock { FixedDeltaTime = Passo, TimeScale = 1f, CalendarRate = WorldTime.DefaultCalendarRate });
            SetClock(At(2, hora));
            for (int x = 0; x < 4; x++) for (int z = 0; z < 4; z++)
                Fauna.Set(_em, colony, new FaunaPopulation { Region = new int2(x, z), Deer = cervos, DeerFemales = (byte)(cervos / 2), Rabbits = coelhos, RabbitFemales = (byte)(coelhos / 2) });
            _bichos = _world.CreateSystemManaged<WildFaunaSystem>();
            return Villager(new int3(47, Floor, 16));
        }

        void PassoDaFauna(int vezes = 1)
        {
            for (int i = 0; i < vezes; i++)
            {
                SetClock(_em.GetComponentData<WorldTime>(Colony.Ensure(_em)).Seconds + Passo * WorldTime.DefaultCalendarRate);
                _bichos.Update();
            }
        }

        Entity Bicho(WildAnimalKind kind, int3 at, int lair = 0, bool marcado = true)
        {
            Entity e = WildFaunaSystem.Spawn(_em, Regions.Of(at.xz), kind, VillagerBody.Centre(at), 0f);
            WildAnimal a = _em.GetComponentData<WildAnimal>(e);
            a.Marked = marcado;
            a.Lair = lair;
            _em.SetComponentData(e, a);
            return e;
        }

        int Toca(int3 at, int lobos)
        {
            Entity colony = Colony.Ensure(_em);
            int id = Lairs.Add(_em, colony, WildAnimalKind.Wolf, at, lobos, _em.GetComponentData<WorldTime>(colony).Seconds);
            for (int i = 0; i < lobos; i++) Bicho(WildAnimalKind.Wolf, at + new int3(3, 0, i - 1), id, false);
            return id;
        }

        int Cervos(int3 at) => Fauna.Get(_em, Colony.Ensure(_em), Regions.Of(at.xz)).Deer;
        int NoChaoDe(Item item)
        {
            int n = 0;
            using var q = _em.CreateEntityQuery(typeof(GroundItem));
            using var all = q.ToComponentDataArray<GroundItem>(Allocator.Temp);
            foreach (GroundItem g in all) if (g.Item == item) n += g.Count;
            return n;
        }

        [Test]
        public void Caca_AMatilhaEspreitaPersegueMordeEComeNoLugar_EContaUmaPresaSo()
        {
            Manha();
            var onde = new int3(38, Floor, 26);
            Entity cervo = Bicho(WildAnimalKind.Deer, onde);
            int toca = Toca(new int3(20, Floor, 24), 3), antes = Cervos(onde);
            var fases = new HashSet<HuntPhase>();
            bool fugiu = false, ferido = false;
            float3 caiu = default;
            for (int i = 0; i < 15 * 90 && !fases.Contains(HuntPhase.Eat); i++)
            {
                PassoDaFauna();
                if (_bichos.HuntOf(toca, out _, out HuntPhase fase)) fases.Add(fase);
                if (!_em.Exists(cervo)) continue;
                WildAnimal c = _em.GetComponentData<WildAnimal>(cervo);
                fugiu |= c.State == WildAnimalState.Flee;
                ferido |= c.Health < c.MaxHealth;
                caiu = c.Position;
            }
            CollectionAssert.IsSubsetOf(new[] { HuntPhase.Stalk, HuntPhase.Chase, HuntPhase.Eat }, fases, "espreita, perseguição e refeição");
            Assert.IsTrue(fugiu && ferido, "a presa correu, e foi mordida antes de cair");
            Assert.IsFalse(_em.Exists(cervo), "caiu");
            Assert.AreEqual(antes - 1, Cervos(onde), "saiu da conta da região");
            Assert.IsTrue(Den(toca).AteStock, "é a refeição do dia da matilha");
            Assert.AreEqual(0, NoChaoDe(Item.Meat), "enquanto comem, nada no chão para pegar");

            PassoDaFauna(15 * 6);
            using (var q = _em.CreateEntityQuery(typeof(Carcass))) caiu = q.GetSingleton<Carcass>().Position;
            int comendo = 0;
            float perto = Beasts.Of(WildAnimalKind.Deer).Front + Beasts.Of(WildAnimalKind.Wolf).Front;
            foreach (Entity lobo in Pack(toca))
            {
                WildAnimal a = _em.GetComponentData<WildAnimal>(lobo);
                if (a.State == WildAnimalState.Eat) comendo++;
                float d = math.distance(a.Position.xz, caiu.xz);
                Assert.That(d, Is.InRange(perto - 0.35f, perto + 1.2f), "em volta da presa, sem entrar nela");
            }
            Assert.AreEqual(3, comendo);

            PassoDaFauna(15 * 10);
            Assert.AreEqual(1, NoChaoDe(Item.Meat), "sobra carne para quem chegar antes");
            Assert.AreEqual(1, NoChaoDe(Item.Hide));
            using (var q = _em.CreateEntityQuery(typeof(Carcass))) Assert.IsTrue(q.IsEmpty);
            Assert.AreEqual(0, _bichos.HuntCount, "uma caçada por dia");
            Lairs.Day(_em, Colony.Ensure(_em), At(3, 0f));
            Assert.AreEqual(antes - 1, Cervos(onde), "a virada do dia não tira outra: a que se viu é a mesma da conta");
            Assert.IsFalse(Den(toca).Hungry);
        }

        [Test]
        public void Caca_QuemNaoDerruba_Desiste_EDescansaAntesDeTentarDeNovo()
        {
            Manha();
            Entity cervo = Bicho(WildAnimalKind.Deer, new int3(40, Floor, 24));
            int toca = Toca(new int3(20, Floor, 24), 1);
            WildAnimal forte = _em.GetComponentData<WildAnimal>(cervo);
            forte.Health = forte.MaxHealth = 1000f; // o salão do teste é pequeno para ela fugir de verdade: aqui ela só não cai
            _em.SetComponentData(cervo, forte);
            _bichos.Send(toca, cervo);
            int perseguiu = 0, passos = 0;
            for (; passos < 15 * 120 && _bichos.HuntCount > 0; passos++)
            {
                PassoDaFauna();
                if (_bichos.HuntOf(toca, out _, out HuntPhase f) && f == HuntPhase.Chase) perseguiu++;
            }
            Assert.AreEqual(Beasts.Of(WildAnimalKind.Wolf).Hunt.GivesUp, perseguiu * Passo, 0.5f, "persegue pelo tempo da ficha");
            Assert.IsTrue(_em.Exists(cervo), "a presa ficou de pé");
            Assert.IsFalse(Den(toca).AteStock, "e a matilha não comeu");
            PassoDaFauna(15 * 20);
            Assert.AreEqual(0, _bichos.HuntCount, "descansa antes de tentar de novo");
            WildAnimal volta = _em.GetComponentData<WildAnimal>(cervo);
            volta.Position = VillagerBody.Centre(new int3(32, Floor, 28)); // longe de gente outra vez
            _em.SetComponentData(cervo, volta);
            for (int i = 0; i < 15 * 40 && _bichos.HuntCount == 0; i++) PassoDaFauna();
            Assert.AreEqual(1, _bichos.HuntCount, "e tenta de novo");
        }

        /// <summary>A arrancada acaba: quem dispara de longe não alcança um cervo descansado em campo aberto; de perto, sim.</summary>
        [TestCase(4f, true)]
        [TestCase(14f, false)]
        public void Caca_AVantagemDaPresa_EVerDeLonge(float distancia, bool alcanca)
        {
            BeastCard lobo = Beasts.Of(WildAnimalKind.Wolf), cervo = Beasts.Of(WildAnimalKind.Deer);
            float Passos(in BeastCard b, float t) => t < b.Breath ? b.Run : b.Run * HuntRules.WindedPace;
            float falta = distancia;
            bool chegou = false;
            for (float t = 0f; t < lobo.Hunt.GivesUp && !chegou; t += Passo)
            {
                falta -= (Passos(lobo, t) - Passos(cervo, t)) * Passo;
                chegou = falta <= 0f;
            }
            Assert.AreEqual(alcanca, chegou, $"a {distancia} blocos do focinho dela, em linha reta");
        }

        [TestCase(12f, 6, 38, false, TestName = "Caca_NaoAoMeioDia")]
        [TestCase(7f, 6, 38, true, TestName = "Caca_DeManhaSim")]
        [TestCase(7f, HuntRules.PreyFloor, 38, false, TestName = "Caca_NaoNoFimDaPopulacao")]
        [TestCase(7f, 6, 44, false, TestName = "Caca_NaoPertoDeGente")]
        public void Caca_SoQuandoDeve(float hora, int cervos, int x, bool caca)
        {
            Manha(hora, (byte)cervos, 0);
            Bicho(WildAnimalKind.Deer, new int3(x, Floor, x > 40 ? 18 : 26));
            Toca(new int3(20, Floor, 24), 3);
            PassoDaFauna(15 * 3);
            Assert.AreEqual(caca ? 1 : 0, _bichos.HuntCount);
        }

        [Test]
        public void Caca_NuncaEsvaziaARegiao_NemNaContaDoDia()
        {
            Manha(12f, 3, 3);
            Entity colony = Colony.Ensure(_em);
            int toca = Lairs.Add(_em, colony, WildAnimalKind.Wolf, new int3(24, Floor, 24), 4, At(2, 0f));
            for (int dia = 3; dia < 40; dia++) Lairs.Day(_em, colony, At(dia, 0f));
            foreach (FaunaPopulation p in _em.GetBuffer<FaunaPopulation>(colony))
            {
                Assert.GreaterOrEqual(p.Deer, HuntRules.PreyFloor, $"cervos em {p.Region}");
                Assert.GreaterOrEqual(p.Rabbits, HuntRules.PreyFloor, $"coelhos em {p.Region}");
            }
            Assert.IsTrue(Den(toca).Hungry, "quem fica com fome é a matilha");
            Assert.Less(Den(toca).Count, 5, "e ela não cresce");
        }

        [Test]
        public void Caca_OBandoCorreJunto()
        {
            Manha();
            Entity perto = Bicho(WildAnimalKind.Deer, new int3(28, Floor, 24)), outro = Bicho(WildAnimalKind.Deer, new int3(33, Floor, 24));
            Bicho(WildAnimalKind.Wolf, new int3(26, Floor, 24));
            float antes = _em.GetComponentData<WildAnimal>(outro).Position.x;
            bool viu = false, seguiu = false;
            for (int i = 0; i < 30; i++)
            {
                PassoDaFauna();
                viu |= _em.GetComponentData<WildAnimal>(perto).Scared;
                WildAnimal o = _em.GetComponentData<WildAnimal>(outro);
                seguiu |= o.State == WildAnimalState.Flee && !o.Scared;
            }
            Assert.IsTrue(viu, "o que está perto vê o lobo");
            Assert.IsTrue(seguiu, "o outro corre porque ele correu");
            Assert.Greater(_em.GetComponentData<WildAnimal>(outro).Position.x, antes + 1f, "para o mesmo lado");
        }

        // ------------------------------------------------------------------ território

        [Test]
        public void Territorio_OUrsoEnfrentaOsOrcs_SemMeritoParaAVila()
        {
            RaidSystem ataques = null;
            Manha(12f);
            ataques = _world.GetExistingSystemManaged<RaidSystem>();
            Entity urso = Bicho(WildAnimalKind.Bear, new int3(30, Floor, 24));
            var orcs = new List<Entity>();
            for (int i = 0; i < 3; i++) orcs.Add(ataques.Spawn(new int3(35, Floor, 22 + 2 * i), RaiderKind.Raider));
            float vidaDoUrso = 24f, menorOrc = 24f;
            bool parou = false;
            for (int i = 0; i < 15 * 40 && _em.Exists(urso); i++)
            {
                PassoDaFauna();
                ataques.Update();
                if (_em.Exists(urso)) vidaDoUrso = _em.GetComponentData<WildAnimal>(urso).Health;
                foreach (Entity o in orcs) if (_em.Exists(o)) { menorOrc = math.min(menorOrc, _em.GetComponentData<Raider>(o).Health); parou |= _bichos.HoldsRaider(o, out _, out _); }
            }
            Assert.Less(vidaDoUrso, 24f, "os orcs revidam");
            Assert.Less(menorOrc, 24f, "o urso fere");
            Assert.IsTrue(parou, "o orc para e luta");
            Assert.IsFalse(_em.Exists(urso), "três orcs vencem um urso");
            int vivos = 0;
            foreach (Entity o in orcs) if (_em.Exists(o)) vivos++;
            Assert.GreaterOrEqual(vivos, 2, "e o bando segue");
        }

        [Test]
        public void Territorio_OBandoQuePassaLonge_NaoEIncomodado()
        {
            Manha(12f);
            RaidSystem ataques = _world.GetExistingSystemManaged<RaidSystem>();
            Entity urso = Bicho(WildAnimalKind.Bear, new int3(18, Floor, 30));
            Entity orc = ataques.Spawn(new int3(44, Floor, 24), RaiderKind.Raider);
            PassoDaFauna(15);
            Assert.IsFalse(_bichos.HoldsRaider(orc, out _, out _));
            Assert.AreEqual(24f, _em.GetComponentData<WildAnimal>(urso).Health);
        }

        [Test]
        public void Territorio_OUrsoPoeOLoboParaFora()
        {
            Manha(12f);
            Entity urso = Bicho(WildAnimalKind.Bear, new int3(28, Floor, 24)), lobo = Bicho(WildAnimalKind.Wolf, new int3(33, Floor, 24));
            for (int i = 0; i < 15 * 20 && _em.Exists(lobo); i++) PassoDaFauna();
            Assert.IsTrue(!_em.Exists(lobo) || _em.GetComponentData<WildAnimal>(lobo).Health < 10f, "o lobo apanha");
            Assert.IsTrue(_em.Exists(urso));
        }
    }
}
