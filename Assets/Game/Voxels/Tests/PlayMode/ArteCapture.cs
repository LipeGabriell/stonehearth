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
            Colony.SetClock(em, new ColonyClock { TimeScale = 0f });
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
                Militia.SetRack(em, rack, new WeaponRack { Spears = (byte)n });
            }
            // O poço, no meio de um espaço livre de 3 x 3 (o modelo tem 2 x 2 e a peça, 1 bloco).
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(em, PartKind.Well, o + new int3(16, 0, 12), 0, out _, built: true));
            // Lanças deitadas numa pilha no chão (o item, reduzido).
            StockpileOps.Drop(em, Item.MilitiaSpear, 3, o + new int3(24, 0, 12));

            // Aldeões: um miliciano com a lança em estocada, um de pé ao lado de cada peça.
            var poses = new List<(Entity v, float3 at, float heading, bool working)>();
            Entity spearman = ColonySetup.SpawnVillager(em, "Lanca", o, Profession.Worker, 33u);
            em.SetComponentData(spearman, new Militiaman { Marked = true, Weapon = MilitiaWeapon.Spear });
            poses.Add((spearman, o + new float3(30.5f, 0, 6.5f), math.PI / 2f, true));
            poses.Add((ColonySetup.SpawnVillager(em, "Lavrador", o, Profession.Farmer, 7u), o + new float3(-1.5f, 0, 6.5f), math.PI / 2f, false));
            poses.Add((ColonySetup.SpawnVillager(em, "Suporte", o, Profession.Worker, 9u), o + new float3(12.5f, 0, 2.5f), 0f, false));
            poses.Add((ColonySetup.SpawnVillager(em, "Poco", o, Profession.Worker, 11u), o + new float3(14.5f, 0, 12.5f), 0f, false));
            void Pose()
            {
                Grow();
                foreach (var p in poses)
                {
                    VillagerBody b = em.GetComponentData<VillagerBody>(p.v);
                    b.Position = p.at; b.Heading = p.heading; b.Working = p.working; b.Sleeping = false;
                    em.SetComponentData(p.v, b);
                    em.SetComponentData(p.v, new VillagerTask { Kind = TaskKind.Wander, Timer = 9999f });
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
            yield return Shot(At(16.5f, 1.2f, 12.5f), 210f, 25f, 8f, "arte-a-poco.png");
            yield return Shot(At(24.5f, 0.2f, 12.5f), 30f, 45f, 4f, "arte-a-lancas-no-chao.png");
            // A estocada em três momentos (a cada 0,25 s de jogo: o golpe leva 0,77 s).
            for (int k = 0; k < 3; k++)
            {
                yield return Shot(At(32.5f, 1f, 6.5f), 200f, 15f, 8f, $"arte-a-estocada-{k + 1}.png");
                for (int i = 0; i < 4; i++) { Pose(); yield return null; }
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
