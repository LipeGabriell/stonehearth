using System.Collections.Generic;
using Hearth.Fighting;
using Hearth.Village;
using Hearth.Voxels.Construction;
using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels.Tests
{
    /// <summary>BASE-5: ninguém dentro de ninguém, com a vila de verdade: guardas, orcs e feras, na praça, na porta e no corredor.</summary>
    public partial class VillagerTests
    {
        BodySpaceSystem Espaco => _world.GetExistingSystemManaged<BodySpaceSystem>() ?? _world.CreateSystemManaged<BodySpaceSystem>();

        /// <summary>Um passo da luta com orcs, feras e a vila, no relógio do jogo em 1x.</summary>
        void PassoDaLuta(RaidSystem ataques, IEnumerable<Entity> gente = null)
        {
            if (gente != null) foreach (Entity v in gente) if (_em.Exists(v)) FeedAndRest(v);
            Tick(); // o relógio anda aqui dentro (StockSystem)
            ataques?.Update();
            _bichos?.Update();
            Espaco.Update();
        }

        /// <summary>Pedra lisa no salão inteiro: o chão da caverna atrasa o passo da gente, e não o dos orcs.</summary>
        void ChaoLiso()
        {
            VoxelReader antes = VoxelReader.Create(_em);
            ushort era = antes.Block(new int3(32, Floor - 1, 24));
            UnityEngine.Debug.Log($"[corpos] o chão do salão era {era}, passo ×{1f / NavCore.FloorFactor(era):0.00}");
            for (int x = HallMin.x; x <= HallMax.x; x++)
            for (int z = HallMin.z; z <= HallMax.z; z++) VoxelWorldBootstrap.RequestEdit(_em, new int3(x, Floor - 1, z), BlockIds.Stone);
            Tick(2);
        }

        RaidSystem Praca()
        {
            ChaoLiso();
            _bichos = null;
            RaidSystem ataques = RaidWorld(new int3(20, Floor, 24));
            Colony.SetClock(_em, new ColonyClock { FixedDeltaTime = Passo, TimeScale = 1f, CalendarRate = WorldTime.DefaultCalendarRate });
            Defense.SetRules(_em, new DefenseRules { Difficulty = Difficulty.Normal, Stance = Stance.Aggressive });
            return ataques;
        }

        [Test]
        public void Corpos_DezGuardasEDezOrcs_LutamSemUmDentroDoOutro()
        {
            RaidSystem ataques = Praca();
            var guardas = new List<Entity>();
            for (int i = 0; i < 10; i++) guardas.Add(Fighter(new int3(22 + i / 5 * 2, Floor, 18 + i % 5 * 3)));
            var orcs = new List<Entity>();
            for (int i = 0; i < 10; i++) orcs.Add(ataques.Spawn(new int3(36 + i / 5 * 2, Floor, 18 + i % 5 * 3), RaiderKind.Raider));
            float pior = 0f;
            string onde = "";
            int juntos = 0, quadros = 0;
            for (int i = 0; i < 15 * 60; i++)
            {
                PassoDaLuta(ataques, guardas);
                if (i < 15) continue;
                quadros++;
                float f = CorposTests.Menor(Espaco, out string quem);
                if (f < -0.12f) juntos++;
                if (f < pior) { pior = f; onde = $"passo {i}: {quem}"; }
            }
            int vivos = 0;
            foreach (Entity o in orcs) if (_em.Exists(o)) vivos++;
            UnityEngine.Debug.Log($"[corpos] pior folga {pior:0.00} ({onde}); {juntos} de {quadros} passos com alguém 0,12 para dentro; {vivos} orcs de pé");
            Assert.Less(vivos, 10, "a luta acontece");
            Assert.Greater(pior, -0.35f, onde);
            Assert.LessOrEqual(juntos, quadros / 50, "quase nunca, e só de raspão");
        }

        string Passos(Entity v)
        {
            var s = new System.Text.StringBuilder();
            DynamicBuffer<PathStep> l = _em.GetBuffer<PathStep>(v, true);
            for (int i = _em.GetComponentData<PathState>(v).Next; i < l.Length && i < _em.GetComponentData<PathState>(v).Next + 4; i++) s.Append($"({l[i].Cell.x};{l[i].Cell.z})");
            return s.ToString();
        }

        /// <summary>A fila não pode depender de um número certo: vale com quem tem a vez cedendo pouco ou muito.</summary>
        [Test]
        public void Corpos_NaPortaDeUmaCelula_FazemFila_ETodosPassam([Values(0.05f, 0.15f, 0.3f, 0.6f)] float cede)
        {
            RaidSystem ataques = Praca();
            BodyTuning numeros = BodyTuning.Default;
            numeros.Turn = cede;
            Espaco.Tuning = numeros;
            // Um muro de uma ponta à outra, com uma porta de uma célula.
            for (int z = 16; z <= 31; z++)
                if (z != 24)
                    for (int y = 0; y < 5; y++) VoxelWorldBootstrap.RequestEdit(_em, new int3(32, Floor + y, z), BlockIds.Stone);
            Tick(2);
            var guardas = new List<Entity>();
            for (int i = 0; i < 6; i++) guardas.Add(Fighter(new int3(24 + i / 3 * 2, Floor, 21 + i % 3 * 3)));
            Entity orc = ataques.Spawn(new int3(42, Floor, 24), RaiderKind.Chief);
            Raider forte = _em.GetComponentData<Raider>(orc);
            forte.Health = forte.MaxHealth = 5000f;
            _em.SetComponentData(orc, forte);
            var passou = new HashSet<Entity>();
            float pior = 0f;
            string onde = "";
            for (int i = 0; i < 15 * 60 && passou.Count < 6; i++)
            {
                foreach (Entity g in guardas) { VillagerNeeds n = _em.GetComponentData<VillagerNeeds>(g); n.Health = 1f; _em.SetComponentData(g, n); }
                forte = _em.GetComponentData<Raider>(orc);
                forte.Position = new float3(42.5f, Floor, 24.5f);
                _em.SetComponentData(orc, forte);
                PassoDaLuta(ataques, guardas);
                foreach (Entity g in guardas) if (Lugar(g).x > 33.2f) passou.Add(g);
                if (i < 15) continue;
                float f = CorposTests.Menor(Espaco, out string quem);
                if (f < pior) { pior = f; onde = $"passo {i}: {quem}"; }
            }
            foreach (Entity g in guardas) if (!passou.Contains(g)) UnityEngine.Debug.Log($"[corpos] porta: ficou {Faz(g)} em {Lugar(g)}, {_em.GetComponentData<VillagerStatus>(g).Text}, caminho {_em.GetComponentData<PathState>(g).Active}, esperando {_em.GetComponentData<VillagerBody>(g).Held:0.0} s{Espaco.Narrows.Tell(g)}, passos {Passos(g)}");
            UnityEngine.Debug.Log($"[corpos] porta: pior folga {pior:0.00} ({onde}); {passou.Count} passaram");
            Assert.AreEqual(6, passou.Count, "ninguém fica preso na porta");
            Assert.Greater(pior, -0.35f, onde);
        }

        [Test]
        public void Corpos_DoisGuardasDeFrenteNumCorredor_NaoFicamPresos()
        {
            RaidSystem ataques = Praca();
            // O inimigo longe do corredor só mantém a luta acesa.
            Entity orc = ataques.Spawn(new int3(46, Floor, 30), RaiderKind.Raider);
            for (int x = 22; x <= 32; x++)
            for (int y = 0; y < 5; y++)
            {
                VoxelWorldBootstrap.RequestEdit(_em, new int3(x, Floor + y, 19), BlockIds.Stone);
                VoxelWorldBootstrap.RequestEdit(_em, new int3(x, Floor + y, 21), BlockIds.Stone);
            }
            Tick(2);
            Entity a = Fighter(new int3(21, Floor, 20)), b = Fighter(new int3(33, Floor, 20));
            void Anda(Entity v, int3 para)
            {
                VillagerTask t = _em.GetComponentData<VillagerTask>(v);
                if (t.Kind == TaskKind.Defend && t.Entity == Entity.Null && _em.GetComponentData<PathState>(v).Active) return;
                _em.SetComponentData(v, new VillagerTask { Kind = TaskKind.Defend, Timer = 1000f });
                _villagers.WalkForTests(v, para);
            }
            bool chegaram = false;
            for (int i = 0; i < 15 * 25 && !chegaram; i++)
            {
                if (_em.Exists(orc)) { Raider r = _em.GetComponentData<Raider>(orc); r.Position = new float3(46.5f, Floor, 30.5f); _em.SetComponentData(orc, r); }
                Anda(a, new int3(34, Floor, 20));
                Anda(b, new int3(20, Floor, 20));
                PassoDaLuta(ataques, new[] { a, b });
                chegaram = Lugar(a).x > 32f && Lugar(b).x < 22f;
            }
            Assert.IsTrue(chegaram, $"um passa pelo outro: {Lugar(a)} e {Lugar(b)}");
        }

        /// <summary>O segundo da matilha não fica preso atrás do primeiro: dá a volta e também morde.</summary>
        [Test]
        public void Corpos_DoisLobosNoMesmoCivil_OsDoisMordem()
        {
            ChaoLiso();
            Manha(12f);
            Entity civil = Villager(new int3(30, Floor, 24));
            var lobos = new[] { Bicho(WildAnimalKind.Wolf, new int3(38, Floor, 24)), Bicho(WildAnimalKind.Wolf, new int3(42, Floor, 24)) };
            var mordidas = new int[2];
            var proxima = new double[2];
            for (int i = 0; i < 15 * 20; i++)
            {
                _em.SetComponentData(civil, new VillagerNeeds { Food = 1f, Energy = 1f, Mood = 1f, Health = 1f });
                VillagerBody b = _em.GetComponentData<VillagerBody>(civil);
                b.Position = VillagerBody.Centre(new int3(30, Floor, 24)); // parado
                _em.SetComponentData(civil, b);
                PassoDaLuta(null);
                for (int k = 0; k < 2; k++)
                {
                    double n = _em.GetComponentData<WildAnimal>(lobos[k]).NextBite;
                    if (n > proxima[k]) mordidas[k]++;
                    proxima[k] = n;
                }
            }
            UnityEngine.Debug.Log($"[corpos] dois lobos num civil, 20 s: {mordidas[0]} e {mordidas[1]} mordidas; em {_em.GetComponentData<WildAnimal>(lobos[0]).Position} e {_em.GetComponentData<WildAnimal>(lobos[1]).Position}");
            Assert.GreaterOrEqual(math.min(mordidas[0], mordidas[1]), 3, "os dois mordem");
            Assert.LessOrEqual(math.max(mordidas[0], mordidas[1]), 3 * math.min(mordidas[0], mordidas[1]), "quase por igual");
        }

        [Test]
        public void Corpos_OUrsoEOsOrcs_NinguemDentroDeNinguem()
        {
            Manha(12f);
            RaidSystem ataques = _world.GetExistingSystemManaged<RaidSystem>();
            Entity urso = Bicho(WildAnimalKind.Bear, new int3(30, Floor, 24));
            for (int i = 0; i < 3; i++) ataques.Spawn(new int3(36, Floor, 21 + 3 * i), RaiderKind.Raider);
            float pior = 0f;
            string onde = "";
            for (int i = 0; i < 15 * 30 && _em.Exists(urso); i++)
            {
                PassoDaFauna();
                ataques.Update();
                Espaco.Update();
                if (i < 15) continue;
                float f = CorposTests.Menor(Espaco, out string quem);
                if (f < pior) { pior = f; onde = $"passo {i}: {quem}"; }
            }
            UnityEngine.Debug.Log($"[corpos] urso e orcs: pior folga {pior:0.00} ({onde})");
            Assert.IsFalse(_em.Exists(urso), "a luta acontece como antes");
            Assert.Greater(pior, -0.35f, onde);
        }

        [Test]
        public void Corpos_AMatilhaEOsGuardas_NinguemDentroDeNinguem()
        {
            Manha(12f);
            var guardas = new List<Entity>();
            for (int i = 0; i < 4; i++) guardas.Add(Fighter(new int3(24, Floor, 19 + 3 * i)));
            var lobos = new List<Entity>();
            for (int i = 0; i < 5; i++) lobos.Add(Bicho(WildAnimalKind.Wolf, new int3(33, Floor, 18 + 3 * i)));
            float pior = 0f;
            string onde = "";
            for (int i = 0; i < 15 * 30; i++)
            {
                PassoDaLuta(null, guardas);
                if (i < 15) continue;
                float f = CorposTests.Menor(Espaco, out string quem);
                if (f < pior) { pior = f; onde = $"passo {i}: {quem}"; }
            }
            float vida = 0f, nossa = 0f;
            foreach (Entity l in lobos) if (_em.Exists(l)) vida += _em.GetComponentData<WildAnimal>(l).Health;
            foreach (Entity g in guardas) if (_em.Exists(g)) nossa += _em.GetComponentData<VillagerNeeds>(g).Health;
            UnityEngine.Debug.Log($"[corpos] matilha: pior folga {pior:0.00} ({onde}); sobram {vida:0} de 50 pontos dos lobos e {nossa:0.0} de 4 vidas dos guardas");
            Assert.Less(vida, 40f, "os guardas alcançam os lobos");
            Assert.Greater(pior, -0.35f, onde);
        }
    }
}
