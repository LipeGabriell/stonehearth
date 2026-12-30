using System.Collections.Generic;
using Hearth.Fighting;
using Hearth.Sheets;
using Hearth.Village;
using Hearth.Voxels.Construction;
using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels.Tests
{
    /// <summary>BASE-5, 3.15: sair da área marcada, pior ou melhor conforme a experiência. As marcas são as do magma do
    /// Rubro, pelo adaptador de leitura; ninguém as faz cair aqui: o teste olha quem ainda está dentro na hora.</summary>
    public partial class VillagerTests
    {
        const float Curto = 1f / 30f;
        CombatSystem _perigo;

        double Agora => _em.GetComponentData<WorldTime>(Colony.Ensure(_em)).Seconds;

        void PracaMarcada()
        {
            ChaoLiso();
            RaidWorld(new int3(20, Floor, 24));
            Colony.SetClock(_em, new ColonyClock { FixedDeltaTime = Curto, TimeScale = 1f, CalendarRate = WorldTime.DefaultCalendarRate });
            _perigo = _world.CreateSystemManaged<CombatSystem>();
            Assert.IsTrue(CombatSheets.Ready, SheetLibrary.LastReport?.Text());
        }

        /// <summary>Marca as áreas (centro e raio) que caem daqui a tantos segundos de tela.</summary>
        double Marca(float segundos, params (float2 at, float raio)[] areas)
        {
            Entity colony = Colony.Ensure(_em);
            double cai = Agora + segundos * WorldTime.DefaultCalendarRate;
            if (!_em.HasBuffer<DragonMagmaMark>(colony)) _em.AddBuffer<DragonMagmaMark>(colony);
            DynamicBuffer<DragonMagmaMark> marcas = _em.GetBuffer<DragonMagmaMark>(colony);
            marcas.Clear();
            foreach ((float2 at, float raio) in areas) marcas.Add(new DragonMagmaMark { Centre = new float3(at.x, Floor, at.y), Radius = raio, LandsAt = cai });
            DragonFury.Set(_em, new DragonFuryState { Special = DragonSpecial.Magma, Air = true, Starts = Agora, Ends = cai });
            _perigo.Update();
            return cai;
        }

        void Limpa()
        {
            DragonFury.Reset(_em);
            _perigo.Update();
        }

        void PassoDoPerigo()
        {
            _perigo.Update();
            Tick(); // o relógio anda aqui dentro (StockSystem)
        }

        void Nivel(Entity v, int nivel)
        {
            Villager w = _em.GetComponentData<Villager>(v);
            w.Experience = TradeLevels.XpAt(nivel);
            w.Trait = default;
            w.Stats = new VillagerStats { Mind = 3, Body = 3, Spirit = 3 };
            _em.SetComponentData(v, w);
        }

        void Poe(Entity v, float2 at)
        {
            VillagerBody b = _em.GetComponentData<VillagerBody>(v);
            b.Position = new float3(at.x, Floor, at.y);
            _em.SetComponentData(v, b);
            _em.SetComponentData(v, new PathState());
            _em.SetComponentData(v, new VillagerTask { Kind = TaskKind.Defend, Timer = 1000f }); // de guarda, parado: não sai a passeio no meio do caso
            VillagerNeeds n = _em.GetComponentData<VillagerNeeds>(v);
            n.Food = n.Energy = n.Health = 1f;
            _em.SetComponentData(v, n);
        }

        /// <summary>As próximas células do caminho dele e quanto andou no último passo.</summary>
        string Andou(Entity v)
        {
            float3 a = Lugar(v);
            PassoDoPerigo();
            string s = $"{math.distance(a, Lugar(v)):0.000} num passo";
            foreach (PathStep p in _em.GetBuffer<PathStep>(v)) s += $" {p.Cell.x},{p.Cell.y},{p.Cell.z}";
            return s;
        }

        static bool Dentro(float3 p, float2 at, float raio) => math.distance(p.xz, at) <= raio;

        [Test]
        public void Esquiva_OMestreSaiSempre_OExperienteQuaseSempre_OAprendizSoPertoDaBorda()
        {
            PracaMarcada();
            Entity v = Fighter(new int3(32, Floor, 24));
            var meio = new float2(32.5f, 24.5f);
            var saiu = new int[TradeLevels.Count];
            var longe = new int[TradeLevels.Count];
            int casos = 0;
            string rastro = "";
            for (int nivel = 0; nivel < TradeLevels.Count; nivel++)
            {
                Nivel(v, nivel);
                casos = 0;
                for (int k = 0; k < 8; k++)
                    foreach (float r in new[] { 0.3f, 1f, 1.7f, 2.3f })
                    {
                        math.sincos(k * math.PI / 4f + 0.2f, out float s, out float c);
                        Poe(v, meio + new float2(s, c) * r);
                        double cai = Marca(2f, (meio, 2.5f));
                        double desde = Agora, saindo = 0, passou = 0;
                        while (Agora < cai - 1e-6)
                        {
                            PassoDoPerigo();
                            if (saindo == 0 && Faz(v) == TaskKind.Dodge) saindo = Agora;
                            if (nivel == 2 && k == 0 && r < 0.5f && saindo > 0) { PathState p = _em.GetComponentData<PathState>(v); rastro += $"{Faz(v)} {p.Active} {p.Next}/{_em.GetBuffer<PathStep>(v).Length} {Lugar(v).x - meio.x:0.00},{Lugar(v).z - meio.y:0.00}; "; }
                            if (passou == 0 && !Dentro(Lugar(v), meio, 2.5f)) passou = Agora;
                        }
                        bool fora = !Dentro(Lugar(v), meio, 2.5f);
                        if (fora) saiu[nivel]++;
                        else if (nivel >= 2) UnityEngine.Debug.Log($"[esquiva] nível {nivel}, volta {k}, a {r}: reagiu em {(saindo - desde) / 2:0.00} s, passou da borda em {(passou - desde) / 2:0.00} s, ficou em {Lugar(v).xz - meio}, passo ×{_villagers.LastPace:0.00}, vida {_em.GetComponentData<VillagerNeeds>(v).Health:0.00}, doente {_em.HasComponent<Illness>(v)}, anda {Andou(v)}");
                        if (fora && r < 1.5f) longe[nivel]++;
                        casos++;
                        Limpa();
                        for (int i = 0; i < 6; i++) PassoDoPerigo();
                        Nivel(v, nivel); // escapar por pouco ensina: volta à experiência do caso
                    }
            }
            UnityEngine.Debug.Log("[esquiva] rastro " + rastro);
            UnityEngine.Debug.Log($"[esquiva] saíram, de {casos}: aprendiz {saiu[0]}, praticante {saiu[1]}, experiente {saiu[2]}, especialista {saiu[3]}, mestre {saiu[4]}");
            Assert.AreEqual(casos, saiu[4], "o Mestre sai sempre");
            Assert.AreEqual(casos, saiu[3], "o Especialista também");
            Assert.GreaterOrEqual(saiu[2], casos * 9 / 10, "o Experiente quase sempre");
            Assert.LessOrEqual(longe[0], casos / 16, "o Aprendiz que está no meio não sai a tempo");
            Assert.GreaterOrEqual(saiu[0], 4, "mas perto da borda, sai");
            Assert.LessOrEqual(saiu[0], saiu[1]);
            Assert.LessOrEqual(saiu[1], saiu[2]);
        }

        [Test]
        public void Esquiva_VinteSaemSemSeEmpilhar()
        {
            PracaMarcada();
            BodySpaceSystem espaco = Espaco;
            var gente = new List<Entity>();
            for (int i = 0; i < 20; i++) { Entity v = Fighter(new int3(28 + i % 5 * 2, Floor, 20 + i / 5 * 3)); Nivel(v, TradeLevels.Experienced); gente.Add(v); }
            var meio = new float2(32.5f, 24.5f);
            double cai = Marca(4f, (meio, 6f));
            while (Agora < cai - 1e-6) { PassoDoPerigo(); espaco.Update(); }
            var celulas = new HashSet<int3>();
            int dentro = 0;
            foreach (Entity v in gente)
            {
                if (Dentro(Lugar(v), meio, 6f)) dentro++;
                Assert.IsTrue(celulas.Add(_em.GetComponentData<VillagerBody>(v).Feet), "cada um na sua célula");
            }
            Assert.LessOrEqual(dentro, 1, "saíram");
        }

        [Test]
        public void Esquiva_DoExperienteEmDiante_NinguemSaiParaDentroDeOutraArea()
        {
            PracaMarcada();
            Entity v = Fighter(new int3(32, Floor, 24));
            // Encostado na borda que dá para outra área: a saída mais curta é a errada.
            (float2 at, float raio) uma = (new float2(32.5f, 24.5f), 3f), outra = (new float2(38f, 24.5f), 3f);
            for (int nivel = 0; nivel < TradeLevels.Count; nivel++)
            {
                Nivel(v, nivel);
                Poe(v, new float2(34.6f, 24.5f));
                double cai = Marca(3.5f, uma, outra);
                bool entrou = false;
                while (Agora < cai - 1e-6) { PassoDoPerigo(); entrou |= Dentro(Lugar(v), outra.at, outra.raio) && !Dentro(Lugar(v), uma.at, uma.raio); }
                if (nivel < TradeLevels.Experienced) Assert.IsTrue(entrou, $"nível {nivel}: vai para a borda sem ver a outra");
                else
                {
                    Assert.IsFalse(Dentro(Lugar(v), uma.at, uma.raio) || Dentro(Lugar(v), outra.at, outra.raio), $"nível {nivel}: fora das duas");
                    Assert.IsFalse(entrou, $"nível {nivel}: nem passou por dentro da outra");
                }
                Limpa();
                for (int i = 0; i < 10; i++) PassoDoPerigo();
            }
        }

        [Test]
        public void Esquiva_QuemTemOrdemDeFicar_Fica()
        {
            PracaMarcada();
            Entity v = Fighter(new int3(32, Floor, 24));
            Nivel(v, TradeLevels.Master);
            Poe(v, new float2(32.5f, 24.5f));
            _em.SetComponentData(v, new VillagerTask { Kind = TaskKind.MoveOrder, Target = new int3(32, Floor, 24), Timer = 100f });
            double cai = Marca(2f, (new float2(32.5f, 24.5f), 2.5f));
            string disse = "";
            while (Agora < cai - 1e-6) { PassoDoPerigo(); disse += _em.GetComponentData<VillagerStatus>(v).Text.ToString(); }
            Assert.IsTrue(Dentro(Lugar(v), new float2(32.5f, 24.5f), 2.5f), "ficou");
            StringAssert.Contains("a ordem é ficar", disse, "e a ficha dele avisa");
        }

        [Test]
        public void Esquiva_OMestreAvisa_EQuemEstaPertoPercebeAntes()
        {
            PracaMarcada();
            float Demora(bool mestre)
            {
                Entity novato = Fighter(new int3(32, Floor, 24)), outro = Fighter(new int3(34, Floor, 24));
                Nivel(novato, TradeLevels.Apprentice);
                Nivel(outro, mestre ? TradeLevels.Master : TradeLevels.Apprentice);
                Poe(novato, new float2(32.5f, 24.5f));
                Poe(outro, new float2(34.5f, 24.5f));
                double desde = Agora;
                Marca(4f, (new float2(33.5f, 24.5f), 4f));
                float quando = -1f;
                for (int i = 0; i < 110 && quando < 0f; i++) { PassoDoPerigo(); if (Faz(novato) == TaskKind.Dodge) quando = (float)((Agora - desde) / WorldTime.DefaultCalendarRate); }
                Limpa();
                _em.DestroyEntity(novato);
                _em.DestroyEntity(outro);
                return quando;
            }
            float sozinho = Demora(false), avisado = Demora(true);
            Assert.AreEqual(1.5f, sozinho, 0.15f, "o Aprendiz percebe em 1,5 s");
            Assert.AreEqual(1.2f, avisado, 0.15f, "avisado, 0,3 s antes");
        }

        [Test]
        public void Esquiva_SalvarNoMeioDoAviso_DaOMesmoResultado()
        {
            PracaMarcada();
            Entity v = Fighter(new int3(32, Floor, 24));
            Nivel(v, TradeLevels.Practitioner);
            float2 Corre(float corte)
            {
                Poe(v, new float2(33f, 24.5f));
                double comeco = Agora, cai = Marca(3f, (new float2(32.5f, 24.5f), 2.5f));
                bool cortou = corte <= 0f;
                while (Agora < cai - 1e-6)
                {
                    PassoDoPerigo();
                    if (cortou || Agora - comeco < corte * WorldTime.DefaultCalendarRate) continue;
                    // Salvar e carregar: a cabeça de cada um vai e volta; a tarefa e o caminho não.
                    cortou = true;
                    var save = UnityEngine.JsonUtility.FromJson<CombatSave>(UnityEngine.JsonUtility.ToJson(CombatSave.Capture(_em)));
                    _villagers.LoadDodges(new List<CombatSave.DodgeDto>());
                    CombatSave.Restore(_em, save);
                    _em.SetComponentData(v, new VillagerTask { Kind = TaskKind.Defend, Timer = 1000f });
                    _em.SetComponentData(v, new PathState());
                }
                float2 fim = Lugar(v).xz;
                Limpa();
                for (int i = 0; i < 60; i++) PassoDoPerigo();
                Nivel(v, TradeLevels.Practitioner);
                return fim;
            }
            float2 inteiro = Corre(0f);
            Assert.IsFalse(math.distance(inteiro, new float2(32.5f, 24.5f)) <= 2.5f);
            foreach (float corte in new[] { 0.6f, 1.4f }) Assert.Less(math.distance(inteiro, Corre(corte)), 0.35f, $"salvo aos {corte} s");
        }

        [Test]
        public void Esquiva_QuemLuta_SaiEVoltaALutar_OMaisExperienteVoltaAntes()
        {
            RaidSystem ataques = Praca();
            _perigo = _world.CreateSystemManaged<CombatSystem>();
            float Volta(int nivel)
            {
                Entity v = Fighter(new int3(31, Floor, 24));
                Nivel(v, nivel);
                Entity orc = ataques.Spawn(new int3(33, Floor, 24), RaiderKind.Chief);
                float batia = -1f, voltou = -1f;
                double cai = 0, desde = 0;
                for (int i = 0; i < 15 * 20 && voltou < 0f; i++)
                {
                    VillagerNeeds n = _em.GetComponentData<VillagerNeeds>(v); n.Health = 1f; _em.SetComponentData(v, n);
                    Raider r = _em.GetComponentData<Raider>(orc);
                    r.Health = r.MaxHealth;
                    r.Position = new float3(33.5f, Floor, 24.5f);
                    _em.SetComponentData(orc, r);
                    _perigo.Update();
                    PassoDaLuta(ataques, new[] { v });
                    bool bate = Faz(v) == TaskKind.Defend && CombatBodies.Reach(Lugar(v), _em.GetComponentData<Raider>(orc).Position, _em.GetComponentData<Raider>(orc).Heading, CombatBodies.Table.Chief) - CombatBodies.Thick(CombatBodies.Table.Chief) <= Combat.MeleeReach;
                    if (batia < 0f && bate) { batia = 1f; desde = Agora; cai = Marca(3f, (new float2(32.5f, 24.5f), 2.5f)); }
                    else if (batia > 0f && Agora >= cai) { Limpa(); if (bate) voltou = (float)((Agora - cai) / WorldTime.DefaultCalendarRate); }
                }
                if (voltou < 0f) UnityEngine.Debug.Log($"[esquiva] nível {nivel} não voltou: {Faz(v)} em {Lugar(v)}, batia {batia}, {_em.GetComponentData<VillagerStatus>(v).Text}, {(_villagers.OrderOf(v, out SoldierMind o) ? $"{o.Role} {o.Move}" : "sem ordem")}, esperando {_em.GetComponentData<VillagerBody>(v).Held:0.0}, a {math.distance(Lugar(v), _em.GetComponentData<Raider>(orc).Position):0.00} do orc");
                _em.DestroyEntity(v);
                _em.DestroyEntity(orc);
                Limpa();
                return voltou;
            }
            float novato = Volta(TradeLevels.Practitioner), mestre = Volta(TradeLevels.Master);
            UnityEngine.Debug.Log($"[esquiva] volta a bater depois de a área cair: praticante {novato:0.0} s, mestre {mestre:0.0} s");
            Assert.GreaterOrEqual(mestre, 0f, "o Mestre volta");
            Assert.GreaterOrEqual(novato, 0f, "o Praticante também");
            Assert.Less(mestre, novato - 0.3f, "e o Mestre antes");
        }
    }
}
