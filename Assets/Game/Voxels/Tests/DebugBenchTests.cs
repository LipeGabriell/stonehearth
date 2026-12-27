using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels.Tests
{
    /// <summary>A bancada de depuração (Tools/cenas/LEIA-ME.md): todo comando tem ajuda e roda sem
    /// exceção num mundo de teste (pode recusar, com texto); com a chave desligada nada executa.</summary>
    public class DebugBenchTests
    {
        sealed class Land : System.IDisposable
        {
            public readonly World World;
            public EntityManager Em => World.EntityManager;
            readonly SystemHandle _streaming, _edit;
            readonly List<SystemBase> _managed = new List<SystemBase>();
            public int3 Banner;

            public Land()
            {
                World = new World("Bancada");
                World.CreateSystem<BlockRegistrySystem>();
                _streaming = World.CreateSystem<SubchunkStreamingSystem>();
                _managed.Add(World.CreateSystemManaged<ConstructionSystem>());
                _managed.Add(World.CreateSystemManaged<StockSystem>());
                _managed.Add(World.CreateSystemManaged<VillagerSystem>());
                _edit = World.CreateSystem<VoxelEditSystem>();
                _managed.Add(World.CreateSystemManaged<TownSystem>());
                _managed.Add(World.CreateSystemManaged<MechanicsSystem>());
                _managed.Add(World.CreateSystemManaged<RaidSystem>());
                _managed.Add(World.CreateSystemManaged<Hearth.Fighting.CombatSystem>());
                VoxelWorldConfig config = VoxelWorldBootstrap.DefaultConfig(12345);
                VoxelWorldBootstrap.CreateWorld(Em, config);
                TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(Em);
                Banner = new int3(192, TerrainGenerator.SurfaceHeight(192, 368, ctx) + 1, 368);
                VoxelWorldBootstrap.RequestLoadAroundSurface(Em, config, Banner.xz / 16 - 2, Banner.xz / 16 + 2, 1);
                Tick();
                ColonySetup.StartColony(Em, Banner, 3, villagers: 6);
                Tick();
            }

            public void Tick(int times = 1)
            {
                for (int i = 0; i < times; i++)
                {
                    _streaming.Update(World.Unmanaged);
                    _managed[0].Update();
                    _managed[1].Update();
                    _managed[2].Update();
                    _edit.Update(World.Unmanaged);
                    _managed[3].Update();
                    _managed[4].Update();
                    _managed[5].Update();
                    _managed[6].Update();
                }
            }

            public void Dispose() => World.Dispose();
        }

        /// <summary>Linhas de exemplo com parâmetros (além de cada comando sozinho).</summary>
        static readonly string[] Samples =
        {
            "velocidade x=2", "pular horas=3", "pular dias=1", "hora h=22", "estacao nome=inverno", "dia n=4", "clima tipo=nevasca horas=6", "clima tipo=seca",
            "vila aldeoes=10 comida=50 tora=20", "aldeoes n=2 oficio=ferreiro nivel=2 em=vila", "dar item=Bread n=30", "dar item=Chair n=2 qualidade=fina", "tirar item=Bread n=5",
            "encher quem=todos", "adoecer quem=2 tipo=febre", "curar", "ferir quem=3", "crianca quem=4", "idoso quem=5", "xp quem=1 n=600",
            "milicia acao=chamar", "milicia acao=dispensar", "por tipo=Workbench em=vila de=leste dist=6", "por tipo=Bed em=vila de=sul dist=6 forcar=sim",
            "comodo em=vila de=oeste dist=12 largura=5 fundo=4", "posto em=vila de=norte dist=60 moradores=1", "cidade em=vila de=sul dist=70 moradores=2",
            "criar tipo=lobo n=2 em=vila de=leste dist=20", "criar tipo=ovelha n=3 em=vila de=oeste dist=8", "criar tipo=orc em=vila de=norte dist=30",
            "criar tipo=troll em=vila", "criar tipo=elemental-gelo em=vila", "criar tipo=salamandra em=vila vida=10", "criar tipo=aranha em=vila",
            "criar tipo=guardiao em=vila", "criar tipo=espirito", "criar tipo=rastejante", "criar tipo=chefe em=10,10",
            "orcs atacar n=6 de=norte dist=40", "orcs acampamento em=vila de=leste dist=120", "orcs patrulha", "orcs estrada", "orcs posto n=2", "orcs vizinha vila=1 n=3",
            "dragao estado=pousado vida=300 ira=50", "remover raio=200 em=vila",
            "camera olhar=vila distancia=40", "revelar", "carregar em=vila raio=2", "bloco tipo=pedra em=vila de=leste dist=3 n=2", "bloco tipo=ar em=vila de=leste dist=3",
            "agua em=vila de=sul dist=5", "lava em=vila de=sul dist=9 n=10", "fogo em=vila de=sul dist=9",
            "ataque n=3", "emboscada", "posto-atacado", "seca horas=10", "doenca n=2 tipo=febre", "evento tipo=meteoros fase=evento", "evento fase=fim",
            "favor n=80", "mancha raio=20", "relacao vila=1 valor=0.7", "guerra vila=1", "paz vila=1", "nivel n=3", "governo tipo=reinado",
            "postura tipo=fortaleza", "caminho tipo=bastiao", "druida quem=1 forma=lobo", "mago quem=2", "mago quem=2 poder=muro em=vila",
            "estrada vila=1", "estrada para=vila passando=ultimo", "enviar carroca vila=1", "enviar enviado vila=1 proposta=tratado", "enviar expedicao de=norte", "enviar caravana vila=1", "enviar assalto objetivo=totem",
            "ver-tudo sim", "ver-tudo nao", "corte em=vila acima=3", "corte desligar=sim", "posto em=vila de=leste dist=30 livre=sim moradores=1", "camera olhar=ultimo", "enviar assalto quem=lutadores n=2", "enviar carroca vila=acampamento",
            "cacada em=vila de=leste dist=20", "cacada presa=coelho lobos=1 longe=8 em=vila", "cacada presa=lobo",
            "fichas", "fichas filtro=javali", "ficha id=javali-rei", "ficha id=javali-rei.investida", "ficha id=vila", "ficha id=nao-existe", "fichas conferir", "fichas recarregar",
            "criar ficha=javali-rei em=vila de=leste dist=12", "criar ficha=boneco n=3 em=vila de=leste dist=16 camadas=patente.veterano-de-teste", "criar ficha=nao-existe",
            "golpe id=boneco.circulo quem=boneco", "perigo", "perigo mostrar sim", "perigo mostrar nao", "golpe id=javali-rei.investida quem=javali-rei em=vila", "golpe id=nada", "golpes livres sim", "golpes livres nao",
            "fase id=ferido quem=javali-rei", "fase id=nada quem=javali-rei", "estado id=veneno-de-aranha em=javali-rei seg=5", "estado id=queimadura em=1", "estado id=nada",
            "duelo a=guarda b=javali-de-treino n=3", "duelo a=javali-rei b=guarda nb=10 n=1", "duelo a=javali-de-treino na=10 b=javali-rei nb=2 n=1", "conta de=javali-rei em=1", "conta de=1 em=javali-rei", "conta de=boneco em=javali-rei golpe=boneco.cone", "conta de=nada",
            "estado", "estoque", "aldeao quem=todos", "criaturas raio=200", "eventos", "despejar arquivo=bancada-teste.txt", "ajuda", "ajuda criar",
            "comando-que-nao-existe", "criar tipo=unicornio", "dar item=nada", "hora h=abc", "camera olhar=marte",
        };

        [TearDown]
        public void Off() { DebugBench.Enabled = false; DebugBench.OutputDir = null; UnityEngine.Time.timeScale = 1f; }

        [Test]
        public void EveryCommand_HasHelp_AndRunsWithoutAnException()
        {
            var names = new List<string>();
            foreach (BenchCommand c in DebugBench.Commands)
            {
                Assert.IsFalse(string.IsNullOrWhiteSpace(c.Help), $"{c.Name}: ajuda");
                Assert.IsNotNull(c.Usage, $"{c.Name}: uso");
                Assert.IsFalse(string.IsNullOrWhiteSpace(c.Family), $"{c.Name}: família");
                names.Add(c.Name);
            }
            Assert.GreaterOrEqual(names.Count, 50, "the families are there");

            using var land = new Land();
            DebugBench.Enabled = true;
            DebugBench.OutputDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "bancada-testes");
            var refused = new List<string>();
            void Line(string line)
            {
                BenchResult r = DebugBench.Run(land.Em, line, (float3)land.Banner);
                Assert.IsNull(r.Error, $"\"{line}\" lançou: {r.Error}");
                Assert.IsNotNull(r.Text, line);
                if (!r.Ok) refused.Add($"{line} → {r.Text}");
                land.Tick(2);
            }
            foreach (string name in names) Line(name);
            foreach (string line in Samples) Line(line);
            UnityEngine.Debug.Log("[Bancada] recusados (com texto, sem exceção):\n" + string.Join("\n", refused));
            Assert.IsTrue(DebugBench.Marked(land.Em), "the world is marked as a test world");
            Assert.IsTrue(refused.Exists(s => s.StartsWith("comando-que-nao-existe")), "an unknown command is refused");
        }

        [Test]
        public void SwitchedOff_NoCommandRuns_AndTheWorldIsNotMarked()
        {
            using var land = new Land();
            DebugBench.Enabled = false;
            int before = BenchCall.All<Villager>(land.Em).Count;
            foreach (BenchCommand c in DebugBench.Commands)
            {
                BenchResult r = DebugBench.Run(land.Em, c.Name + " n=3", (float3)land.Banner);
                Assert.IsFalse(r.Ok, c.Name);
            }
            Assert.IsFalse(DebugBench.Run(land.Em, "aldeoes n=5").Ok);
            land.Tick(2);
            Assert.AreEqual(before, BenchCall.All<Villager>(land.Em).Count, "nobody was made");
            Assert.IsFalse(DebugBench.Marked(land.Em), "not a test world");
        }

        [Test]
        public void TheMark_GoesInTheSave_AndInTheWorldsList()
        {
            string root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "aconchego-bancada-" + System.Guid.NewGuid().ToString("N"));
            try
            {
                using var land = new Land();
                SaveSlots.Save(land.Em, root, "Vila Limpa");
                DebugBench.Enabled = true;
                Assert.IsTrue(DebugBench.Run(land.Em, "dar item=Log n=5").Ok);
                SaveSlots.Save(land.Em, root, "Vila Testada");
                var list = SaveSlots.List(root);
                Assert.IsFalse(list.Find(s => s.Village == "Vila Limpa").Test, "a clean world is not marked");
                Assert.IsTrue(list.Find(s => s.Village == "Vila Testada").Test, "the test world is");
                string json = System.IO.File.ReadAllText(System.IO.Path.Combine(SaveSlots.FolderFor(root, "Vila Testada"), "colony.json"));
                GameSave.ColonyDto dto = UnityEngine.JsonUtility.FromJson<GameSave.ColonyDto>(json);
                Assert.IsTrue(dto.benchWorld, "the save keeps the mark");
            }
            finally { if (System.IO.Directory.Exists(root)) System.IO.Directory.Delete(root, true); }
        }
    }
}
