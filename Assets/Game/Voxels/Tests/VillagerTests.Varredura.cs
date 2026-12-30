using System.Collections;
using System.Collections.Generic;
using System.Text;
using Hearth.Fighting;
using Hearth.Village;
using Hearth.Voxels.Construction;
using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine.TestTools;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// Medidas, e não aprovação: cada uma roda muitas combinações dos números de uma vez e imprime uma tabela por
    /// cena, para escolher por ela. Só rodam pedidas pelo nome (testar.ps1 -Filtro).
    /// </summary>
    public partial class VillagerTests
    {
        struct Medida { public float Pior, Segundos, Vida, Custo; public int Juntos, Quadros, Fim; public string Onde; }

        /// <summary>
        /// A memória que o Unity e o C# seguram, dita e conferida: acima de 4 GB o teste para. Num teste só, tudo o que os sistemas pedem
        /// com Allocator.Temp fica preso até o quadro do editor acabar; por isso cada combinação termina com um quadro.
        /// </summary>
        static string Memoria(string onde)
        {
            // O tamanho do processo não serve: neste Mono PrivateMemorySize64 devolve zero.
            double gb = (UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() + UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong()) / 1073741824.0;
            Assert.Greater(gb, 0.0, "a medida da memória não funciona aqui");
            Assert.Less(gb, 4.0, $"memória demais em {onde}: {gb:0.00} GB");
            return $"{gb:0.00} GB";
        }

        RaidSystem _ataquesDaCena;

        /// <summary>O chão e as paredes de uma cena, uma vez para todas as combinações.</summary>
        void Monta(string cena)
        {
            TearDown();
            SetUp();
            _ataquesDaCena = null;
            if (cena is "dez por dez" or "porta") _ataquesDaCena = Praca();
            else
            {
                ChaoLiso();
                Manha(12f);
                if (cena == "urso e orcs") _ataquesDaCena = _world.GetExistingSystemManaged<RaidSystem>();
            }
            if (cena != "porta") return;
            for (int z = 16; z <= 31; z++)
                if (z != 24)
                    for (int y = 0; y < 5; y++) VoxelWorldBootstrap.RequestEdit(_em, new int3(32, Floor + y, z), BlockIds.Stone);
            Tick(2);
        }

        /// <summary>Tira todos os que lutaram e deixa a luta acabar para os sistemas.</summary>
        void Limpa(RaidSystem ataques)
        {
            using (var q = _em.CreateEntityQuery(typeof(Villager))) _em.DestroyEntity(q);
            using (var q = _em.CreateEntityQuery(typeof(Raider))) _em.DestroyEntity(q);
            using (var q = _em.CreateEntityQuery(typeof(WildAnimal))) _em.DestroyEntity(q);
            using (var q = _em.CreateEntityQuery(typeof(GroundItem))) _em.DestroyEntity(q);
            for (int i = 0; i < 15 * 6; i++) PassoDaLuta(ataques);
        }

        /// <summary>Uma cena, medida: a pior sobreposição, quantos quadros com alguém 0,12 para dentro, o tempo e a vida perdida.</summary>
        Medida Cena(string cena, BodyTuning t)
        {
            var m = new Medida();
            RaidSystem ataques = _ataquesDaCena;
            var nossos = new List<Entity>();
            var deles = new List<Entity>();
            int limite = 15 * 45;
            switch (cena)
            {
                case "dez por dez":
                    for (int i = 0; i < 10; i++) nossos.Add(Fighter(new int3(22 + i / 5 * 2, Floor, 18 + i % 5 * 3)));
                    for (int i = 0; i < 10; i++) deles.Add(ataques.Spawn(new int3(36 + i / 5 * 2, Floor, 18 + i % 5 * 3), RaiderKind.Raider));
                    break;
                case "porta":
                    for (int i = 0; i < 6; i++) nossos.Add(Fighter(new int3(24 + i / 3 * 2, Floor, 21 + i % 3 * 3)));
                    deles.Add(ataques.Spawn(new int3(42, Floor, 24), RaiderKind.Chief));
                    break;
                case "matilha":
                    for (int i = 0; i < 4; i++) nossos.Add(Fighter(new int3(24, Floor, 19 + 3 * i)));
                    for (int i = 0; i < 5; i++) deles.Add(Bicho(WildAnimalKind.Wolf, new int3(33, Floor, 18 + 3 * i)));
                    limite = 15 * 30;
                    break;
                case "urso e orcs":
                    deles.Add(Bicho(WildAnimalKind.Bear, new int3(30, Floor, 24)));
                    for (int i = 0; i < 3; i++) nossos.Add(ataques.Spawn(new int3(36, Floor, 21 + 3 * i), RaiderKind.Raider));
                    limite = 15 * 30;
                    break;
            }
            Espaco.Tuning = t;
            var vida = new Dictionary<Entity, float>();
            var passou = new HashSet<Entity>();
            for (int i = 0; i < limite; i++)
            {
                foreach (Entity v in nossos) if (_em.Exists(v) && _em.HasComponent<Villager>(v)) FeedAndRest(v);
                if (cena == "porta")
                {
                    Raider r = _em.GetComponentData<Raider>(deles[0]);
                    r.Position = new float3(42.5f, Floor, 24.5f);
                    r.Health = r.MaxHealth = 5000f;
                    _em.SetComponentData(deles[0], r);
                    foreach (Entity v in nossos) { VillagerNeeds n = _em.GetComponentData<VillagerNeeds>(v); n.Health = 1f; _em.SetComponentData(v, n); if (Lugar(v).x > 33.2f) passou.Add(v); }
                    if (passou.Count == nossos.Count) break;
                }
                PassoDaLuta(ataques);
                m.Quadros++;
                m.Custo += (float)Espaco.LastMs;
                m.Segundos = m.Quadros * Passo;
                foreach (Entity v in nossos)
                {
                    float agora = !_em.Exists(v) ? 0f : _em.HasComponent<Villager>(v) ? _em.GetComponentData<VillagerNeeds>(v).Health : _em.GetComponentData<Raider>(v).Health / 24f;
                    if (vida.TryGetValue(v, out float antes) && agora < antes) m.Vida += antes - agora;
                    vida[v] = agora;
                }
                int deTe = 0;
                foreach (Entity e in deles) if (_em.Exists(e) && (!_em.HasComponent<Raider>(e) || _em.GetComponentData<Raider>(e).State == RaiderState.Approach)) deTe++;
                m.Fim = deTe;
                if (i >= 15)
                {
                    float f = CorposTests.Menor(Espaco, out string quem);
                    if (f < -0.12f) m.Juntos++;
                    if (f < m.Pior) { m.Pior = f; m.Onde = $"passo {i}: {quem}"; }
                }
                if (deTe == 0) break;
            }
            if (cena == "porta") m.Fim = nossos.Count - passou.Count;
            Espaco.Tuning = BodyTuning.Default;
            Limpa(ataques);
            return m;
        }

        [UnityTest, Explicit("medida")]
        public IEnumerator Varredura_Corpos()
        {
            BodyTuning b = BodyTuning.Default;
            BodyTuning Com(System.Func<BodyTuning, BodyTuning> f) => f(b);
            var combos = new List<(string, BodyTuning)>
            {
                ("escolhida", b),
                ("antes (vez 0,05, sai a 6)", Com(t => { t.Turn = 0.05f; t.Unstick = 6f; t.Still = 0.3f; t.Planted = 0.04f; t.Turns = 16; return t; })),
                ("vez 0,15", Com(t => { t.Turn = 0.15f; t.Unstick = 8f; t.Still = 0.3f; t.Planted = 0.04f; t.Turns = 16; return t; })),
                ("vez 0,2", Com(t => { t.Turn = 0.2f; t.Unstick = 8f; t.Still = 0.3f; t.Planted = 0.04f; t.Turns = 16; return t; })),
                ("vez 0,4", Com(t => { t.Turn = 0.4f; t.Unstick = 8f; t.Still = 0.3f; t.Planted = 0.04f; t.Turns = 16; return t; })),
                ("sai a 7", Com(t => { t.Turn = 0.3f; t.Unstick = 7f; t.Still = 0.3f; t.Planted = 0.04f; t.Turns = 16; return t; })),
                ("sai a 9", Com(t => { t.Turn = 0.3f; t.Unstick = 9f; t.Still = 0.3f; t.Planted = 0.04f; t.Turns = 16; return t; })),
                ("firme 0,02", Com(t => { t.Turn = 0.3f; t.Unstick = 8f; t.Still = 0.3f; t.Planted = 0.02f; t.Turns = 16; return t; })),
                ("firme 0,08", Com(t => { t.Turn = 0.3f; t.Unstick = 8f; t.Still = 0.3f; t.Planted = 0.08f; t.Turns = 16; return t; })),
                ("12 voltas", Com(t => { t.Turn = 0.3f; t.Unstick = 8f; t.Still = 0.3f; t.Planted = 0.04f; t.Turns = 12; return t; })),
                ("parado 0,5", Com(t => { t.Turn = 0.3f; t.Unstick = 8f; t.Still = 0.5f; t.Planted = 0.04f; t.Turns = 16; return t; })),
            };
            foreach (string cena in new[] { "dez por dez", "porta", "matilha", "urso e orcs" })
            {
                Monta(cena);
                var s = new StringBuilder($"[varredura] {cena}\nnumeros | pior folga | quadros com 0,12 | segundos | vida perdida | {(cena == "porta" ? "presos na porta" : "inimigos de pé")} | ms da separação\n");
                foreach ((string nome, BodyTuning t) in combos)
                {
                    Medida m = Cena(cena, t);
                    s.AppendLine($"{nome} | {m.Pior:0.00} | {m.Juntos}/{m.Quadros} | {m.Segundos:0} | {m.Vida:0.0} | {m.Fim} | {m.Custo / m.Quadros:0.00} | {m.Onde} | {Memoria(cena + ", " + nome)}");
                    yield return null;
                }
                UnityEngine.Debug.Log(s.ToString());
            }
        }

        /// <summary>Três combinações, para ver se a memória fica parada antes de rodar as outras.</summary>
        [UnityTest, Explicit("medida")]
        public IEnumerator Varredura_Esquadrao_TresParaAMemoria() => VarreEsquadrao("orcs", 3);

        [UnityTest, Explicit("medida")]
        public IEnumerator Varredura_Esquadrao_ContraOrcs() => VarreEsquadrao("orcs", 99);

        [UnityTest, Explicit("medida")]
        public IEnumerator Varredura_Esquadrao_ContraOJavaliRei() => VarreEsquadrao("javali-rei", 99);

        /// <summary>Os números da coordenação: novatos, praticantes e veteranos uma vez, e os veteranos com cada combinação. A praça é uma só.</summary>
        IEnumerator VarreEsquadrao(string contra, int quantas)
        {
            string ficha = contra == "orcs" ? null : contra;
            int orcs = ficha == null ? 14 : 0;
            const int sementes = 4;
            RaidSystem ataques = Praca();
            _villagers.TacticsOn = true;
            var s = new StringBuilder($"[varredura] esquadrão contra {contra}\nnumeros | segundos | vida perdida | caidos | bate/persegue/chega/sem alvo/parou | trocou de alvo | no lugar | tiros com aliado na linha | golpes em area | desviados | trocas | chamados | vencidos | memoria\n");
            TacticsTuning b = TacticsTuning.Default;
            TacticsTuning Com(System.Func<TacticsTuning, TacticsTuning> f) => f(b);
            var combos = new List<(string Nome, int Nivel, float Entrosamento, TacticsTuning Numeros)>
            {
                ("NOVATOS", TradeLevels.Apprentice, 5f, b),
                ("PRATICANTES", TradeLevels.Practitioner, 40f, b),
                ("VETERANOS", TradeLevels.Master, 90f, b),
                ("um por alvo", TradeLevels.Master, 90f, Com(t => { t.PerTarget = 1f; return t; })),
                ("espalha 0", TradeLevels.Master, 90f, Com(t => { t.Spreads = 0f; return t; })),
                ("espalha 4", TradeLevels.Master, 90f, Com(t => { t.Spreads = 4f; return t; })),
                ("um por alvo, sem puxar, espalha 4", TradeLevels.Master, 90f, Com(t => { t.PerTarget = 1f; t.Pull = t.HeldPull = 0f; t.Spreads = 4f; return t; })),
            };
            foreach ((string nome, int nivel, float entrosamento, TacticsTuning numeros) in combos)
            {
                if (quantas-- <= 0) break;
                _villagers.Tactics = numeros;
                var l = new List<Conta>();
                for (uint k = 1; k <= sementes; k++)
                {
                    l.Add(Batalha(ataques, nivel, entrosamento, k, orcs, ficha));
                    string antes = Memoria(nome);
                    yield return null;
                    if (sementes == k) UnityEngine.Debug.Log($"[memoria] {contra}, {nome}: {antes} antes do quadro, {Memoria(nome)} depois");
                }
                Conta m = Media(l);
                if (nome == nome.ToUpperInvariant()) UnityEngine.Debug.Log($"[linha] {contra}, {nome} (i inimigos, p pontos deles, b batem, t atiram, a andam, e esperam):\n1:{l[0].Linha}\n2:{l[1].Linha}");
                s.AppendLine($"{nome} | {m.Segundos:0.0} | {m.VidaPerdida:0.00} | {m.Caidos} | {m.Tempos}% | {m.Mudou} | {m.NoLugar * 100f:0}% | {(m.Tiros > 0f ? m.TirosNoAliado / m.Tiros * 100f : 0f):0}% | {m.Areas} | {m.Desviados} | {m.Trocas} | {m.Chamados} | {m.Vencidos}/{m.Inimigos} | {Memoria(nome)}");
            }
            UnityEngine.Debug.Log(s.ToString());
        }

        [UnityTest, Explicit("medida")]
        public IEnumerator Varredura_Esquiva()
        {
            PracaMarcada();
            Entity v = Fighter(new int3(32, Floor, 24));
            var meio = new float2(32.5f, 24.5f);
            foreach ((float aviso, float raio) in new[] { (1f, 2.5f), (1.5f, 1.5f), (1.5f, 2.5f), (2f, 1.5f), (2f, 2.5f), (2f, 4f), (3f, 2.5f), (3f, 4f), (4f, 6f) })
            {
                var s = new StringBuilder($"[varredura] aviso {aviso} s, raio {raio}: ");
                for (int nivel = 0; nivel < TradeLevels.Count; nivel++)
                {
                    int saiu = 0, casos = 0;
                    float sobra = 0f;
                    for (int k = 0; k < 6; k++)
                        foreach (float parte in new[] { 0.1f, 0.4f, 0.7f, 0.92f })
                        {
                            math.sincos(k * math.PI / 3f + 0.2f, out float sin, out float cos);
                            Nivel(v, nivel);
                            Poe(v, meio + new float2(sin, cos) * raio * parte);
                            double cai = Marca(aviso, (meio, raio)), fora = -1;
                            while (Agora < cai - 1e-6) { PassoDoPerigo(); if (Dentro(Lugar(v), meio, raio)) fora = -1; else if (fora < 0) fora = Agora; }
                            casos++;
                            if (fora >= 0) { saiu++; sobra += (float)((cai - fora) / WorldTime.DefaultCalendarRate); }
                            Limpa();
                            for (int i = 0; i < 6; i++) PassoDoPerigo();
                        }
                    Memoria("esquiva");
                    yield return null;
                    s.Append($"{TradeLevels.Name(nivel)} {saiu}/{casos} (sobra {(saiu > 0 ? sobra / saiu : 0f):0.0} s) | ");
                }
                UnityEngine.Debug.Log(s.ToString());
            }
        }
    }
}
