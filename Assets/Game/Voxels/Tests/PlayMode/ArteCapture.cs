using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Hearth.Client;
using Hearth.Village;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// Capturas da arte aprovada integrada (specs/ARTE-controle.md), no jogo de verdade: cada peça
    /// do lote em repouso e em uso, num chão plano de grama ao lado da vila, com aldeões ao lado
    /// para a escala. Salvas em HEARTH_CAPTURE_DIR (grupo arte do testar.ps1). Explícito.
    /// </summary>
    [Explicit("Capturas da arte aprovada, para olhar.")]
    public class ArteCapture
    {
        RenderTexture _scene;
        GameObject _camera;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            GameBootstrap.AutoStartSeed = null;
            Time.captureFramerate = 0;
            if (_camera != null) UnityEngine.Object.Destroy(_camera);
            if (_scene != null) _scene.Release();
            foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
                UnityEngine.Object.Destroy(root);
            yield return null;
            GameBootstrap.ResetWorld();
            yield return null;
        }

        /// <summary>Lote A: a lavoura do lote 7 (as sete culturas nas quatro fases, a terra seca,
        /// normal e regada), a lança B na mão em estocada e deitada na pilha, o suporte vazio e
        /// com 1 a 4 lanças, o poço 07A.</summary>
        [UnityTest, Timeout(900000)]
        public IEnumerator LoteA()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "the game started");
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            Estudio.PararVila(em);
            {
                // Meio-dia, para a luz não mudar entre as capturas.
                Entity colony = Colony.Ensure(em);
                WorldTime noon = em.GetComponentData<WorldTime>(colony);
                noon.Seconds = (noon.Day - 1) * WorldTime.DayLength + WorldTime.DayLength * 12.5 / 24.0;
                em.SetComponentData(colony, noon);
            }
            int3 banner = UnityEngine.Object.FindAnyObjectByType<GameBootstrap>().Banner;
            // Um chão de grama com ar em cima, ao lado da vila (como o do AnimationClipTests).
            int3 o = banner + new int3(0, 10, 26);
            for (int x = -6; x <= 40; x++)
            for (int z = -6; z <= 20; z++)
            {
                VoxelWorldBootstrap.RequestEdit(em, o + new int3(x, -1, z), BlockIds.Grass);
                for (int y = 0; y <= 8; y++) VoxelWorldBootstrap.RequestEdit(em, o + new int3(x, y, z), BlockIds.Air);
            }
            // As lavouras: uma por cultura, quatro células ao longo de x (as quatro fases), sobre Farmland.
            const int Crops = 7;
            for (int c = 0; c < Crops; c++)
            for (int x = 0; x < 4; x++)
                VoxelWorldBootstrap.RequestEdit(em, o + new int3(x, -1, c * 2), BlockIds.Farmland);
            for (int x = 0; x < 3; x++) // a terra seca, normal e regada
                VoxelWorldBootstrap.RequestEdit(em, o + new int3(6 + x, -1, 0), BlockIds.Farmland);
            VoxelReader reader = default;
            for (int i = 0; i < 600; i++)
            {
                yield return null;
                reader = VoxelReader.Create(em);
                if (reader.IsSolid(o + new int3(40, -1, 20)) && reader.Block(o + new int3(6, -1, 0)) == BlockIds.Farmland) break;
            }
            Assert.IsTrue(reader.IsSolid(o + new int3(40, -1, 20)), "the floor is in place");

            var fields = new List<Entity>();
            for (int c = 0; c < Crops; c++)
            {
                Entity f = em.CreateEntity(typeof(Field), typeof(FieldCell));
                em.SetComponentData(f, new Field { Min = o + new int3(0, -1, c * 2), Size = new int2(4, 1), Crop = (Crop)c });
                em.GetBuffer<FieldCell>(f).ResizeUninitialized(4);
                fields.Add(f);
            }
            Entity soil = em.CreateEntity(typeof(Field), typeof(FieldCell));
            em.SetComponentData(soil, new Field { Min = o + new int3(6, -1, 0), Size = new int2(3, 1), Crop = Crop.Wheat });
            em.GetBuffer<FieldCell>(soil).ResizeUninitialized(3);
            void Grow()
            {
                // As fases (broto, jovem, desenvolvida, para colher) e a umidade, postas a cada quadro.
                foreach (Entity f in fields)
                {
                    DynamicBuffer<FieldCell> cells = em.GetBuffer<FieldCell>(f);
                    cells[0] = new FieldCell { Stage = CropStage.Growing, Growth = 0.1f };
                    cells[1] = new FieldCell { Stage = CropStage.Growing, Growth = 0.5f };
                    cells[2] = new FieldCell { Stage = CropStage.Growing, Growth = 0.8f };
                    cells[3] = new FieldCell { Stage = CropStage.Ripe, Growth = 1f };
                }
                DynamicBuffer<FieldCell> bare = em.GetBuffer<FieldCell>(soil);
                bare[0] = new FieldCell { Stage = CropStage.Tilled, NeedsWater = true };
                bare[1] = new FieldCell { Stage = CropStage.Tilled };
                bare[2] = new FieldCell { Stage = CropStage.Tilled, WaterDays = 1f };
            }

            // Os suportes, vazio e com 1 a 4 lanças, a 4 blocos um do outro (o modelo tem 2,7 de largura).
            for (int n = 0; n <= MilitiaRules.RackSlots; n++)
            {
                Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(em, PartKind.WeaponRack, o + new int3(14 + n * 4, 0, 2), 0, out Entity rack, built: true));
                // F-004: com 3 e 4 armas, uma e duas são fundas penduradas.
                int slings = math.max(0, n - 2);
                Militia.SetRack(em, rack, new WeaponRack { Spears = (byte)(n - slings), Slings = (byte)slings });
            }
            // O poço, que ocupa 2 x 2 (F-003, 22/12), num espaço livre.
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(em, PartKind.Well, o + new int3(16, 0, 12), 0, out Entity well, built: true));
            // Lanças deitadas numa pilha no chão (o item, reduzido).
            StockpileOps.Drop(em, Item.MilitiaSpear, 3, o + new int3(24, 0, 12));

            // Aldeões: um miliciano com a lança em estocada, um de pé ao lado de cada peça.
            var poses = new List<(Entity v, float3 at, float heading, bool working)>();
            Entity spearman = ColonySetup.SpawnVillager(em, "Lanca", o, Profession.Worker, 33u);
            em.SetComponentData(spearman, new Militiaman { Marked = true, Weapon = MilitiaWeapon.Spear });
            poses.Add((spearman, o + new float3(30.5f, 0, 6.5f), math.PI / 2f, true));
            poses.Add((ColonySetup.SpawnVillager(em, "Lavrador", o, Profession.Farmer, 7u), o + new float3(-1.5f, 0, 6.5f), math.PI / 2f, false));
            poses.Add((ColonySetup.SpawnVillager(em, "Suporte", o, Profession.Worker, 9u), o + new float3(12.5f, 0, 2.5f), 0f, false));
            // Quem tira água, onde o jogo o põe (F-003a): à frente do poço, virado para ele.
            var wellSpots = new List<int3>();
            VoxelReader ground = VoxelReader.Create(em);
            Workplaces.Spots(em, ref ground, well, wellSpots);
            Assert.Greater(wellSpots.Count, 0, "um lugar de onde se tira água");
            int3 faced = Workplaces.Facing(em, well, wellSpots[0]);
            poses.Add((ColonySetup.SpawnVillager(em, "Poco", o, Profession.Worker, 11u), Workplaces.WellStandPoint(wellSpots[0], faced),
                math.atan2(faced.x - wellSpots[0].x, faced.z - wellSpots[0].z), true));
            void Pose()
            {
                Grow();
                foreach (var p in poses)
                {
                    VillagerBody b = em.GetComponentData<VillagerBody>(p.v);
                    b.Position = p.at; b.Heading = p.heading; b.Working = p.working; b.Sleeping = false;
                    em.SetComponentData(p.v, b);
                    em.SetComponentData(p.v, em.GetComponentData<Villager>(p.v).Name.ToString() == "Poco"
                        ? new VillagerTask { Kind = TaskKind.WaterField, Step = 1, Block = 1, Extra = faced, Timer = 9999f } // a tarefa do jogo: de pé ao poço
                        : new VillagerTask { Kind = TaskKind.Wander, Timer = 9999f });
                }
            }

            // Uma câmera própria (a do jogo segue o chão do terreno, não o piso de teste no ar),
            // com as mesmas opções de imagem da principal.
            Camera main = Camera.main;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGB32);
            _camera = UnityEngine.Object.Instantiate(main.gameObject);
            foreach (MonoBehaviour mb in _camera.GetComponents<MonoBehaviour>())
                if (!(mb is UnityEngine.Rendering.Universal.UniversalAdditionalCameraData)) mb.enabled = false;
            if (_camera.GetComponent<AudioListener>() != null) UnityEngine.Object.Destroy(_camera.GetComponent<AudioListener>());
            Camera cam = _camera.GetComponent<Camera>();
            cam.targetTexture = _scene;
            cam.fieldOfView = 40f;
            main.enabled = false;
            Time.captureFramerate = 15;
            IEnumerator Shot(Vector3 focus, float yaw, float pitch, float distance, string file)
            {
                Quaternion turn = Quaternion.Euler(pitch, yaw, 0f);
                _camera.transform.SetPositionAndRotation(focus - turn * Vector3.forward * distance, turn);
                for (int i = 0; i < 20; i++) { Pose(); yield return null; }
                Debug.Log($"[ArteCapture] {file}: foco {focus}, câmera {_camera.transform.position}");
                yield return Capture(file);
            }
            Vector3 At(float x, float y, float z) => new Vector3(o.x + x, o.y + y, o.z + z);

            yield return Shot(At(2f, 0.5f, 6.5f), 30f, 40f, 16f, "arte-a-lavoura.png");
            yield return Shot(At(2f, 0.5f, 1.5f), 20f, 32f, 7f, "arte-a-lavoura-perto-1.png");
            yield return Shot(At(2f, 0.5f, 7.5f), 20f, 32f, 7f, "arte-a-lavoura-perto-2.png");
            yield return Shot(At(2f, 0.5f, 11.5f), 20f, 32f, 7f, "arte-a-lavoura-perto-3.png");
            yield return Shot(At(7.5f, 0.2f, 0.5f), 15f, 45f, 5f, "arte-a-terra-umidade.png");
            yield return Shot(At(22.5f, 1.2f, 2.5f), 195f, 25f, 16f, "arte-a-suporte.png");
            yield return Shot(At(28f, 1.4f, 2.5f), 180f, 12f, 7f, "arte-a-suporte-fundas.png");
            yield return Shot(At(16.5f, 1.2f, 12.5f), 210f, 25f, 8f, "arte-a-poco.png");
            yield return Shot(At(16.5f, 1.4f, 12.5f), 100f, 12f, 8f, "arte-a-poco-lado.png");
            yield return Shot(At(24.5f, 0.2f, 12.5f), 30f, 45f, 4f, "arte-a-lancas-no-chao.png");
            // A estocada em três momentos (a cada 0,25 s de jogo: o golpe leva 0,77 s).
            for (int k = 0; k < 3; k++)
            {
                yield return Shot(At(32.5f, 1f, 6.5f), 200f, 15f, 8f, $"arte-a-estocada-{k + 1}.png");
                for (int i = 0; i < 4; i++) { Pose(); yield return null; }
            }
        }

        /// <summary>22/12, o cerco: um bando diante de uma muralha de tábuas, abrindo caminho; e a passagem de
        /// toras sobre um fosso de água.</summary>
        [UnityTest, Timeout(900000)]
        public IEnumerator Cerco()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "the game started");
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            Entity colony = Colony.Ensure(em);
            WorldTime noon = em.GetComponentData<WorldTime>(colony);
            noon.Seconds = (noon.Day - 1) * WorldTime.DayLength + WorldTime.DayLength * 12.5 / 24.0;
            em.SetComponentData(colony, noon);
            int3 o = UnityEngine.Object.FindAnyObjectByType<GameBootstrap>().Banner + new int3(0, 12, 26);
            void Put(int3 min, int3 max, ushort block)
            {
                for (int x = min.x; x <= max.x; x++)
                for (int y = min.y; y <= max.y; y++)
                for (int z = min.z; z <= max.z; z++) VoxelWorldBootstrap.RequestEdit(em, o + new int3(x, y, z), block);
            }
            Put(new int3(0, 0, 0), new int3(40, 9, 18), BlockIds.Air);
            Put(new int3(0, -5, 0), new int3(40, -1, 18), BlockIds.Dirt);
            Put(new int3(0, -1, 0), new int3(40, -1, 18), BlockIds.Grass);
            Put(new int3(0, 0, -1), new int3(40, 6, -1), BlockIds.StoneBrick); // os lados fechados: só pela frente
            Put(new int3(0, 0, 19), new int3(40, 6, 19), BlockIds.StoneBrick);
            Put(new int3(16, 0, 0), new int3(16, 4, 18), BlockIds.Planks);
            Put(new int3(24, -4, 0), new int3(28, -1, 18), BlockIds.Air);
            for (int i = 0; i < 60; i++) yield return null;
            for (int x = 24; x <= 28; x++)
            for (int z = 0; z <= 18; z++)
            for (int y = -4; y <= -1; y++) VoxelWorldBootstrap.RequestWater(em, o + new int3(x, y, z), Water.Max);
            Entity pile = StockpileOps.Create(em, o + new int3(35, 0, 8), new int2(2, 2));
            StockpileOps.Deposit(em.GetBuffer<StockpileSlot>(pile), Item.IronBar, 20);
            RaidSystem raids = World.DefaultGameObjectInjectionWorld.GetExistingSystemManaged<RaidSystem>();
            var band = new List<Entity>();
            RaiderKind[] kinds = { RaiderKind.Raider, RaiderKind.Climber, RaiderKind.Captor, RaiderKind.Raider };
            for (int i = 0; i < 4; i++) band.Add(raids.Spawn(o + new int3(6, 0, 6 + 2 * i), kinds[i]));

            Camera main = Camera.main;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGB32);
            _camera = UnityEngine.Object.Instantiate(main.gameObject);
            foreach (MonoBehaviour mb in _camera.GetComponents<MonoBehaviour>())
                if (!(mb is UnityEngine.Rendering.Universal.UniversalAdditionalCameraData)) mb.enabled = false;
            if (_camera.GetComponent<AudioListener>() != null) UnityEngine.Object.Destroy(_camera.GetComponent<AudioListener>());
            Camera cam = _camera.GetComponent<Camera>();
            cam.targetTexture = _scene;
            cam.fieldOfView = 40f;
            main.enabled = false;
            void Look(float x, float y, float yaw, float pitch, float distance)
            {
                Quaternion turn = Quaternion.Euler(pitch, yaw, 0f);
                _camera.transform.SetPositionAndRotation(new Vector3(o.x + x, o.y + y, o.z + 9f) - turn * Vector3.forward * distance, turn);
            }
            // Um morador de sentinela no alto do muro do lado: sem ninguém que veja, orc não se desenha. E os
            // avisos do ataque pausam o jogo: a captura o solta.
            Entity watcher = ColonySetup.SpawnVillager(em, "Sentinela", o + new int3(20, 7, 19), Profession.Worker, 41u);
            void Keep()
            {
                VillagerBody b = em.GetComponentData<VillagerBody>(watcher);
                b.Position = new float3(o.x + 20.5f, o.y + 7f, o.z + 19.5f);
                em.SetComponentData(watcher, b);
                em.SetComponentData(watcher, new VillagerTask { Kind = TaskKind.Wander, Timer = 9999f });
                if (em.GetComponentData<ColonyClock>(colony).TimeScale != 1f) GameSpeed.Set(em, 1f);
            }
            float Front()
            {
                Keep();
                float most = -99f;
                foreach (Entity e in band) if (em.Exists(e)) most = math.max(most, em.GetComponentData<Raider>(e).Position.x - o.x);
                return most;
            }
            Time.captureFramerate = 15;
            Look(13f, 1.5f, 50f, 28f, 17f);
            for (int i = 0; i < 3000 && Front() < 14f; i++) yield return null;
            for (int i = 0; i < 40; i++) { Keep(); yield return null; }
            yield return Capture("cerco-muralha.png");
            Look(22f, 0f, 40f, 35f, 19f);
            for (int i = 0; i < 6000 && Front() < 25.5f; i++) yield return null;
            Assert.GreaterOrEqual(Front(), 25.5f, "passaram a muralha e estão sobre a água");
            yield return Capture("cerco-passagem.png");
            for (int i = 0; i < 6000 && Front() < 30f; i++) yield return null;
            yield return Capture("cerco-dentro.png");
        }

        /// <summary>Desenha, a cada quadro antes de a imagem sair, o que não vem do mundo (as criaturas
        /// postas à mão nas capturas).</summary>
        sealed class Drawer : MonoBehaviour
        {
            public System.Action Draw;
            void LateUpdate() => Draw?.Invoke();
        }

        /// <summary>Adendo H4: o Druida (traje A2, as quatro formas do Bosque A) e o Mago de fogo C2,
        /// parados e com o cajado em estocada, ao lado de um aldeão comum; o dragão Rubro em terra e de
        /// asas abertas (escala 1,55) ao lado de um aldeão; fadas, corujas, cervo-branco, os três
        /// espíritos (1,32), abutre, escaravelho (aberto e enrolado), salamandras, o elemental B3 e o
        /// grande guardião B8 (1,32), cada um com um aldeão para a escala.</summary>
        [UnityTest, Timeout(900000)]
        public IEnumerator LoteH4()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "the game started");
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            Estudio.PararVila(em);
            {
                Entity colony = Colony.Ensure(em);
                WorldTime noon = em.GetComponentData<WorldTime>(colony);
                noon.Seconds = (noon.Day - 1) * WorldTime.DayLength + WorldTime.DayLength * 12.5 / 24.0;
                em.SetComponentData(colony, noon);
            }
            int3 banner = UnityEngine.Object.FindAnyObjectByType<GameBootstrap>().Banner;
            int3 o = banner + new int3(0, 10, 26);
            for (int x = -6; x <= 66; x++)
            for (int z = -6; z <= 40; z++)
            {
                VoxelWorldBootstrap.RequestEdit(em, o + new int3(x, -1, z), BlockIds.Grass);
                for (int y = 0; y <= 9; y++) VoxelWorldBootstrap.RequestEdit(em, o + new int3(x, y, z), BlockIds.Air);
            }
            VoxelReader reader = default;
            for (int i = 0; i < 900; i++)
            {
                yield return null;
                reader = VoxelReader.Create(em);
                if (reader.IsSolid(o + new int3(66, -1, 40)) && reader.Block(o + new int3(-6, 9, -6)) == BlockIds.Air) break;
            }
            Assert.IsTrue(reader.IsSolid(o + new int3(66, -1, 40)), "the floor is in place");
            Vector3 At(float x, float y, float z) => new Vector3(o.x + x, o.y + y, o.z + z);

            // Aldeões: um comum para a escala; o Druida e o Mago parados (cabelos e barbas diferentes)
            // e trabalhando; as quatro formas do Druida; um aldeão ao lado de cada criatura.
            var poses = new List<(Entity v, float3 at, float heading, bool working, bool moving)>();
            Entity Spawn(string name, Profession job, int style, bool beard, float x, float z, float heading, bool working, bool moving = false)
            {
                Entity v = ColonySetup.SpawnVillager(em, name, o, job, (uint)(70 + poses.Count));
                Villager who = em.GetComponentData<Villager>(v);
                who.Face = Appearance.Make(1 + poses.Count % 3, 1 + poses.Count % 6, style, beard, 0);
                em.SetComponentData(v, who);
                poses.Add((v, o + new float3(x, 0f, z), heading, working, moving));
                return v;
            }
            Spawn("Comum", Profession.Worker, 0, false, 0.5f, 2.5f, 0f, false);
            Spawn("Druida", Profession.Druid, 0, false, 3f, 2.5f, 0f, false);
            Spawn("DruidaBarba", Profession.Druid, 1, true, 5.5f, 2.5f, 0f, false);
            Spawn("Mago", Profession.FireMage, 2, false, 8f, 2.5f, 0f, false);
            Spawn("MagoBarba", Profession.FireMage, 4, true, 10.5f, 2.5f, 0f, false);
            Spawn("DruidaTrabalha", Profession.Druid, 3, false, 14.5f, 2.5f, math.PI / 2f, true);
            Spawn("MagoTrabalha", Profession.FireMage, 0, true, 14.5f, 6.5f, math.PI / 2f, true);
            var forms = new[] { DruidForm.Wolf, DruidForm.Bear, DruidForm.Deer, DruidForm.Owl, DruidForm.Owl };
            for (int k = 0; k < forms.Length; k++)
            {
                Entity d = Spawn($"Forma{k}", Profession.Druid, 0, false, 2.5f + k * 5f, 14.5f, 0f, false, k == 4);
                em.AddComponentData(d, new Druid { Form = forms[k] });
                if (k == 4) em.AddComponentData(d, new PathState { Active = true });
            }
            Spawn("EscalaForma", Profession.Worker, 0, false, -1.5f, 14.5f, 0f, false);
            Spawn("EscalaDragao", Profession.Worker, 0, false, 32.5f, 2.5f, 0f, false);
            Spawn("EscalaVoo", Profession.Worker, 0, false, 44.5f, 6.5f, 0f, false);
            Spawn("EscalaFauna", Profession.Worker, 0, false, -1.5f, 28.5f, 0f, false);
            Spawn("EscalaGrandes", Profession.Worker, 0, false, 30.5f, 28.5f, 0f, false);
            Spawn("EscalaGuardiao", Profession.Worker, 0, false, 23.5f, 20.5f, 0f, false);
            void Pose()
            {
                foreach (var p in poses)
                {
                    VillagerBody b = em.GetComponentData<VillagerBody>(p.v);
                    b.Position = p.at; b.Heading = p.heading; b.Working = p.working; b.Sleeping = false;
                    em.SetComponentData(p.v, b);
                    em.SetComponentData(p.v, new VillagerTask { Kind = TaskKind.Wander, Timer = 9999f });
                    if (p.moving) em.SetComponentData(p.v, new PathState { Active = true });
                }
            }

            // As criaturas, desenhadas à mão a cada quadro.
            bool fury = false; // as brasas da Fúria nos dois Rubros
            var drawer = new GameObject("ArteH4").AddComponent<Drawer>();
            drawer.Draw = () =>
            {
                float t = Time.time;
                var landed = new DragonData { Set = true, Position = At(30f, 0f, 12f), Heading = math.PI / 2f, State = DragonState.Sleeping };
                var flying = new DragonData { Set = true, Position = At(54f, 2f, 14f), Heading = 0f, State = DragonState.Flying };
                // Dois ao mesmo tempo: cada um com a sua chave (as brasas saem do último desenhado).
                DragonArt.Draw(false, landed.Position, landed.Heading, false, DragonPose.Of(DragonAct.Sleep, t, 0f, false), DragonArt.Rubro, t);
                if (fury) DragonFuryRenderSystem.ScaleFire(landed, t, t);
                DragonArt.Draw(false, flying.Position, flying.Heading, true, DragonPose.Of(DragonAct.Fly, t, 0f, true), DragonArt.Rubro + 100, t);
                for (int k = 0; k < 3; k++)
                {
                    Vector3 p = At(1.5f + k * 2f, 1.2f + (k % 2) * 0.4f, 25.5f);
                    VoxArt.Draw("fauna/fairy_" + (char)('a' + k), Matrix4x4.TRS(p, Quaternion.Euler(0f, 20f, 0f), Vector3.one));
                }
                for (int k = 0; k < 3; k++) ForestRenderSystem.DrawOwl(Matrix4x4.TRS(At(8.5f + k * 2.5f, 0f, 28.5f), Quaternion.Euler(0f, 0f, 0f), Vector3.one), k);
                Wildlife.DrawWhiteDeer(Matrix4x4.TRS(At(18.5f, 0f, 28.5f), Quaternion.Euler(0f, 90f, 0f), Vector3.one), true, t * 4f);
                for (int k = 0; k < 3; k++)
                    ForestRenderSystem.Spirit(new ForestCreature { Kind = ForestCreatureKind.Spirit, Position = At(41.5f + k * 7f, 0f, 30.5f) }, (ForestSpiritKind)k, 0f);
                var vulture = Matrix4x4.TRS(At(26.5f, 0f, 28.5f), Quaternion.Euler(0f, 0f, 0f), Vector3.one);
                VoxArt.Draw("fauna/vulture", vulture);
                VoxArt.Draw("fauna/vulture_wing_r", vulture * Matrix4x4.TRS(new Vector3(5f, 15f, -3f) * VoxMesher.VoxelSize, Quaternion.identity, Vector3.one));
                VoxArt.Draw("fauna/vulture_wing_l", vulture * Matrix4x4.TRS(new Vector3(-5f, 15f, -3f) * VoxMesher.VoxelSize, Quaternion.identity, Vector3.one));
                VolcanoRenderSystem.Creature(new VolcanoCreature { Kind = VolcanoCreatureKind.Beetle, Position = At(2.5f, 0f, 36.5f) }, t);
                VolcanoRenderSystem.Creature(new VolcanoCreature { Kind = VolcanoCreatureKind.Beetle, Position = At(5.5f, 0f, 36.5f), CurledUntil = 1e9 }, t);
                for (int k = 0; k < 3; k++)
                {
                    // A casa decide a variante: procura uma que dê A, B e C.
                    float3 home = default;
                    for (int h = 0; h < 64; h++) { home = new float3(h, 0, 0); if (math.hash(math.asuint(home)) % 3u == (uint)k) break; }
                    VolcanoRenderSystem.Creature(new VolcanoCreature { Kind = VolcanoCreatureKind.Salamander, Position = At(9.5f + k * 3f, 0f, 36.5f), Home = home, Heading = math.PI / 2f }, t);
                }
                VolcanoRenderSystem.Creature(new VolcanoCreature { Kind = VolcanoCreatureKind.FireElemental, Position = At(22.5f, 0f, 36.5f) }, t);
                ForestRenderSystem.DrawGreatGuardian(Matrix4x4.TRS(At(30.5f, 0f, 24.5f), Quaternion.Euler(0f, 180f, 0f), Vector3.one));
            };

            Camera main = Camera.main;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGB32);
            _camera = UnityEngine.Object.Instantiate(main.gameObject);
            foreach (MonoBehaviour mb in _camera.GetComponents<MonoBehaviour>())
                if (!(mb is UnityEngine.Rendering.Universal.UniversalAdditionalCameraData)) mb.enabled = false;
            if (_camera.GetComponent<AudioListener>() != null) UnityEngine.Object.Destroy(_camera.GetComponent<AudioListener>());
            Camera cam = _camera.GetComponent<Camera>();
            cam.targetTexture = _scene;
            cam.fieldOfView = 40f;
            main.enabled = false;
            Time.captureFramerate = 15;
            IEnumerator Shot(Vector3 focus, float yaw, float pitch, float distance, string file)
            {
                Quaternion turn = Quaternion.Euler(pitch, yaw, 0f);
                _camera.transform.SetPositionAndRotation(focus - turn * Vector3.forward * distance, turn);
                for (int i = 0; i < 20; i++) { Pose(); yield return null; }
                Debug.Log($"[ArteCapture] {file}: foco {focus}, câmera {_camera.transform.position}");
                yield return Capture(file);
            }

            try
            {
                yield return Shot(At(5.5f, 1.3f, 2.5f), 180f, 12f, 9f, "arte-h4-druida-mago-frente.png");
                yield return Shot(At(5.5f, 1.3f, 2.5f), 0f, 14f, 9f, "arte-h4-druida-mago-costas.png");
                yield return Shot(At(5.5f, 1.3f, 2.5f), 140f, 25f, 6f, "arte-h4-druida-mago-perto.png");
                for (int k = 0; k < 3; k++)
                {
                    yield return Shot(At(15.5f, 1.2f, 4.5f), 200f, 18f, 9f, $"arte-h4-cajado-estocada-{k + 1}.png");
                    for (int i = 0; i < 4; i++) { Pose(); yield return null; }
                }
                yield return Shot(At(10f, 1.5f, 14.5f), 160f, 20f, 18f, "arte-h4-formas-druida.png");
                yield return Shot(At(28f, 3f, 8f), 145f, 22f, 26f, "arte-h4-dragao-terra.png");
                yield return Shot(At(50f, 3f, 10f), 160f, 35f, 30f, "arte-h4-dragao-asas.png");
                fury = true;
                yield return Shot(At(28f, 3f, 8f), 145f, 22f, 26f, "arte-h4-dragao-furia-terra.png");
                yield return Shot(At(50f, 3f, 10f), 160f, 35f, 30f, "arte-h4-dragao-furia-asas.png");
                fury = false;
                yield return Shot(At(10f, 1f, 28.5f), 170f, 20f, 18f, "arte-h4-fauna-floresta.png");
                yield return Shot(At(48f, 2f, 30.5f), 180f, 20f, 20f, "arte-h4-espiritos.png");
                yield return Shot(At(28f, 3f, 23f), 200f, 22f, 24f, "arte-h4-guardiao.png");
                yield return Shot(At(12f, 1.5f, 36.5f), 170f, 20f, 18f, "arte-h4-fauna-vulcao.png");
                yield return Shot(At(30.5f, 0.5f, 24.5f), 90f, 4f, 16f, "arte-h4-guardiao-raizes.png");
            }
            finally { UnityEngine.Object.Destroy(drawer.gameObject); }

            // Os retratos (o busto das fichas) do Druida e do Mago, com e sem barba, e de um aldeão comum.
            string busts = Environment.GetEnvironmentVariable("HEARTH_CAPTURE_DIR");
            if (string.IsNullOrEmpty(busts)) busts = Application.temporaryCachePath;
            foreach (var (name, job, style, beard) in new[] { ("comum", Profession.Worker, 0, false), ("druida", Profession.Druid, 0, false),
                ("druida-barba", Profession.Druid, 1, true), ("mago", Profession.FireMage, 2, false), ("mago-barba", Profession.FireMage, 4, true) })
            {
                Texture2D bust = VoxPortrait.Get(Appearance.Make(1, 2, style, beard, 0), job, false);
                Assert.IsNotNull(bust, "the bust of " + name);
                // O busto não fica legível na CPU: copiado por uma textura de render, 4 vezes maior, ponto a ponto.
                var rt = RenderTexture.GetTemporary(bust.width * 4, bust.height * 4, 0, RenderTextureFormat.ARGB32);
                rt.filterMode = FilterMode.Point;
                FilterMode was = bust.filterMode;
                bust.filterMode = FilterMode.Point;
                Graphics.Blit(bust, rt);
                bust.filterMode = was;
                var previous = RenderTexture.active;
                RenderTexture.active = rt;
                var big = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
                big.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                big.Apply();
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(rt);
                File.WriteAllBytes(Path.Combine(busts, $"arte-h4-retrato-{name}.png"), big.EncodeToPNG());
                UnityEngine.Object.Destroy(big);
            }
        }

        IEnumerator Capture(string fileName)
        {
            for (int frame = 0; frame < 3; frame++) yield return null;
            var previous = RenderTexture.active;
            RenderTexture.active = _scene;
            var image = new Texture2D(_scene.width, _scene.height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, _scene.width, _scene.height), 0, 0);
            image.Apply();
            RenderTexture.active = previous;
            string dir = Environment.GetEnvironmentVariable("HEARTH_CAPTURE_DIR");
            if (string.IsNullOrEmpty(dir)) dir = Application.temporaryCachePath;
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, fileName);
            File.WriteAllBytes(path, image.EncodeToPNG());
            UnityEngine.Object.Destroy(image);
            Debug.Log($"[ArteCapture] Saved {path}");
        }
    }
}
