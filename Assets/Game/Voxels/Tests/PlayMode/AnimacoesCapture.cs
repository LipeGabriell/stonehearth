using System;
using System.Collections;
using System.IO;
using Hearth.Client;
using Hearth.Village;
using Hearth.Voxels.Construction;
using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// As animações aprovadas em 26/12, quadro a quadro, no desenho do jogo e com a câmera da prévia do Astra
    /// (ortográfica, os mesmos ângulos): uma folha por movimento, com os mesmos segundos dos vídeos, para pôr
    /// lado a lado (specs/ARTE-controle.md). A prévia mostra o modelo espelhado (o eixo z dela vem para quem
    /// olha): a folha já sai espelhada, para comparar direto. Salvas em HEARTH_CAPTURE_DIR. Explícito.
    /// </summary>
    [Explicit("Folhas das animações aprovadas, para olhar.")]
    public class AnimacoesCapture
    {
        const int W = 480, H = 270, Columns = 6;
        RenderTexture _tile;
        GameObject _camera;
        Vector3 _at;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            GameBootstrap.AutoStartSeed = null;
            Time.captureFramerate = 0;
            if (_camera != null) UnityEngine.Object.Destroy(_camera);
            if (_tile != null) _tile.Release();
            foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects()) UnityEngine.Object.Destroy(root);
            yield return null;
            GameBootstrap.ResetWorld();
            yield return null;
        }

        /// <summary>O jogo aberto ao meio-dia, a vila parada, e um chão plano no alto ao lado dela.</summary>
        IEnumerator Studio(int half)
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "the game started");
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            Estudio.PararVila(em);
            Entity colony = Colony.Ensure(em);
            WorldTime noon = em.GetComponentData<WorldTime>(colony);
            noon.Seconds = (noon.Day - 1) * WorldTime.DayLength + WorldTime.DayLength * 12.5 / 24.0;
            em.SetComponentData(colony, noon);
            int3 o = UnityEngine.Object.FindAnyObjectByType<GameBootstrap>().Banner + new int3(0, 16, half + 12);
            for (int x = -half; x <= half; x++)
            for (int z = -half; z <= half; z++)
            {
                VoxelWorldBootstrap.RequestEdit(em, o + new int3(x, -1, z), BlockIds.Stone);
                for (int y = 0; y <= 12; y++) VoxelWorldBootstrap.RequestEdit(em, o + new int3(x, y, z), BlockIds.Air);
            }
            for (int i = 0; i < 600; i++)
            {
                yield return null;
                VoxelReader reader = VoxelReader.Create(em);
                if (reader.IsSolid(o + new int3(half, -1, half)) && reader.Block(o + new int3(-half, 12, -half)) == BlockIds.Air) break;
            }
            for (int i = 0; i < 60; i++) yield return null;
            _at = new Vector3(o.x + 0.5f, o.y, o.z + 0.5f);
            Camera main = Camera.main;
            _tile = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32);
            _camera = UnityEngine.Object.Instantiate(main.gameObject);
            foreach (MonoBehaviour mb in _camera.GetComponents<MonoBehaviour>())
                if (!(mb is UnityEngine.Rendering.Universal.UniversalAdditionalCameraData)) mb.enabled = false;
            if (_camera.GetComponent<AudioListener>() != null) UnityEngine.Object.Destroy(_camera.GetComponent<AudioListener>());
            Camera cam = _camera.GetComponent<Camera>();
            cam.targetTexture = _tile;
            cam.orthographic = true;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 400f;
            main.enabled = false;
        }

        /// <summary>
        /// Uma folha: um quadro para cada instante. `scale` são os pixels por voxel da prévia (em 960 × 540),
        /// `cx` e `cy` onde ela põe a origem, `yaw` e `pitch` os ângulos dela, `unit` um voxel em blocos.
        /// </summary>
        IEnumerator Sheet(string file, float[] times, Action<float> draw, float scale, Func<float, Vector2> origin, float yaw, float pitch, float unit)
        {
            int rows = (times.Length + Columns - 1) / Columns;
            var sheet = new Texture2D(W * Mathf.Min(Columns, times.Length), H * rows, TextureFormat.RGB24, false);
            sheet.SetPixels32(new Color32[sheet.width * sheet.height]);
            Camera cam = _camera.GetComponent<Camera>();
            // Um pixel da prévia em blocos.
            float pixel = unit / scale;
            cam.orthographicSize = 270f * pixel;
            // De onde a prévia olha: a terceira linha de X(pitch) · Y(yaw).
            float a = yaw * Mathf.Deg2Rad, b = pitch * Mathf.Deg2Rad;
            var back = new Vector3(-Mathf.Sin(a) * Mathf.Cos(b), Mathf.Sin(b), Mathf.Cos(a) * Mathf.Cos(b));
            for (int i = 0; i < times.Length; i++)
            {
                Vector2 c = origin(times[i]);
                Quaternion turn = Quaternion.LookRotation(-back, Vector3.up);
                // O centro da imagem fica em (480, 270) da prévia; a imagem sai espelhada em x.
                Vector3 focus = _at + turn * new Vector3(-(480f - c.x), c.y - 270f, 0f) * pixel;
                _camera.transform.SetPositionAndRotation(focus + back * 45f, turn);
                float t = times[i];
                // O que se desenha num quadro aparece no fim dele: lê-se no seguinte (em batchmode o fim do quadro não avisa).
                for (int k = 0; k < 3; k++) { draw(t); yield return null; }
                var previous = RenderTexture.active;
                RenderTexture.active = _tile;
                var tile = new Texture2D(W, H, TextureFormat.RGB24, false);
                tile.ReadPixels(new Rect(0, 0, W, H), 0, 0);
                RenderTexture.active = previous;
                Color32[] px = tile.GetPixels32();
                for (int y = 0; y < H; y++) Array.Reverse(px, y * W, W);
                sheet.SetPixels32(i % Columns * W, (rows - 1 - i / Columns) * H, W, H, px);
                UnityEngine.Object.Destroy(tile);
            }
            string dir = Environment.GetEnvironmentVariable("HEARTH_CAPTURE_DIR");
            if (string.IsNullOrEmpty(dir)) dir = Application.temporaryCachePath;
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, file), sheet.EncodeToPNG());
            Debug.Log($"[AnimacoesCapture] {Path.Combine(dir, file)}");
            UnityEngine.Object.Destroy(sheet);
        }

        static float Phase(float t, float a, float b) => Curve.Smooth(t, a, b);

        /// <summary>O Rubro (e o errante no voo): rugido, sopro, golpe de asas, queda e voo.</summary>
        [UnityTest, Timeout(900000)]
        public IEnumerator Rubro()
        {
            yield return Studio(20);
            const float unit = VoxMesher.VoxelSize * DragonArt.Scale;
            void Dragon(DragonAct act, float t, float s, bool air, Vector3 offset, bool leaves = false, bool wanderer = false)
            {
                DragonPose pose = DragonPose.Of(act, t, s, air, leaves);
                DragonArt.Draw(wanderer, _at + offset * unit, 0f, true, pose, wanderer ? DragonArt.Wanderer : DragonArt.Rubro, planted: false);
            }
            yield return Sheet("anim-rubro-rugido.png", new[] { 6 / 30f, 39 / 30f, 60 / 30f, 70 / 30f, 75 / 30f, 79 / 30f, 84 / 30f, 90 / 30f, 96 / 30f, 102 / 30f, 111 / 30f, 120 / 30f },
                t => Dragon(DragonAct.Roar, t, t - 2.5f, false, Vector3.zero), 4.18f, _ => new Vector2(465f, 365f), 51f, 16f, unit);
            yield return Sheet("anim-rubro-sopro.png", new[] { 3 / 30f, 21 / 30f, 36 / 30f, 43 / 30f, 48 / 30f, 52 / 30f, 58 / 30f, 66 / 30f, 72 / 30f, 78 / 30f, 84 / 30f, 90 / 30f },
                t => Dragon(DragonAct.Breath, t, t - 1.5f, false, Vector3.zero), 4.7f, _ => new Vector2(360f, 351f), 58f, 17f, unit);
            yield return Sheet("anim-rubro-asas.png", new[] { 0f, 12 / 30f, 20 / 30f, 28 / 30f, 31 / 30f, 36 / 30f, 45 / 30f, 55 / 30f, 62 / 30f, 66 / 30f, 71 / 30f, 78 / 30f, 90 / 30f, 105 / 30f, 125 / 30f, 143 / 30f },
                t => Dragon(DragonAct.WingBeat, t, t, false, Vector3.zero), 3.86f, t => new Vector2(480f, 360f - 25f * Phase(t, 1.85f, 2.66f)), 7f, 20f, unit);
            // A câmera da prévia se aproxima; aqui ela fica, e o dragão vem até ela (dois planos).
            yield return Sheet("anim-rubro-queda.png", new[] { 15 / 30f, 30 / 30f, 45 / 30f, 60 / 30f, 72 / 30f, 100 / 30f, 120 / 30f, 135 / 30f, 150 / 30f, 160 / 30f, 168 / 30f, 173 / 30f },
                t =>
                {
                    float q = math.min(1f, math.max(0f, t - DragonPose.DiveFall) / 1.44f);
                    Dragon(DragonAct.Dive, t, t, true, new Vector3(0f, 18f + 71f * Phase(t, 0f, 1.98f) - 89f * q * q, 154f * q * q));
                }, 2.03f, _ => new Vector2(227f, 378f), 59f, 15f, unit);
            yield return Sheet("anim-rubro-baque.png", new[] { 176 / 30f, 180 / 30f, 190 / 30f, 205 / 30f, 225 / 30f, 262 / 30f },
                t => Dragon(DragonAct.Dive, t, t, true, new Vector3(0f, 0f, 154f)), 3.71f, _ => new Vector2(19f, 290f), 59f, 15f, unit);
            yield return Sheet("anim-rubro-voo.png", new[] { 0f, 5 / 30f, 10 / 30f, 15 / 30f, 20 / 30f, 25 / 30f, 30 / 30f, 35 / 30f, 40 / 30f, 45 / 30f, 50 / 30f, 53 / 30f },
                t => Dragon(DragonAct.Fly, t, 0f, true, new Vector3(0f, 7f, 0f)), 4.04f, _ => new Vector2(471f, 382f), 46f, 13f, unit);
            yield return Sheet("anim-errante-voo.png", new[] { 0f, 10 / 30f, 20 / 30f, 30 / 30f, 40 / 30f, 50 / 30f },
                t => Dragon(DragonAct.Fly, t, 0f, true, new Vector3(0f, 7f, 0f), wanderer: true), 4.04f, _ => new Vector2(471f, 382f), 46f, 13f, unit);
            yield return Sheet("anim-rubro-decolagem.png", new[] { 2.16f, 2.6f, 2.9f, 3.2f, 3.6f, 4f },
                t => Dragon(DragonAct.WingBeat, t, t, false, Vector3.zero, leaves: true), 3.16f, _ => new Vector2(471f, 430f), 25f, 15f, unit);
        }

        /// <summary>O instante `t` do vídeo do Druida numa pose de cada forma (os mesmos tempos da prévia).</summary>
        static BeastPose Beast(int kind, float t)
        {
            float Pulse(float a, float b, float c, float d) => Curve.Wave(t, a, b, c, d);
            var p = new BeastPose { Kind = kind, Time = t < 4.8f ? t - 2.1f : t };
            if (kind == BeastPose.Owl) p.Move = Pulse(4.86f, 5.42f, 8f, 8.53f);
            else
            {
                float period = kind == 0 ? 0.67f : kind == 1 ? 1.08f : 0.79f;
                float Ramp(float x) => x <= 0f ? 0f : x < 0.4f ? x * x / 0.8f : x - 0.2f;
                p.Move = Pulse(4.8f, 5.25f, 8.03f, 8.56f);
                p.Cycle = (Ramp(t - 4.8f) - Ramp(t - 8.15f)) / period;
            }
            float hit = t - 8.6f;
            if (hit <= 0f) return p;
            if (kind == BeastPose.Owl) { p.Blow = BeastBlow.Talons; p.Into = hit; }
            else if (hit < 1.75f) { p.Blow = kind == BeastPose.Deer ? BeastBlow.Horns : BeastBlow.Bite; p.Into = hit; }
            else if (hit > 2.56f && kind != BeastPose.Wolf) { p.Blow = kind == BeastPose.Bear ? BeastBlow.Rear : BeastBlow.Kick; p.Into = hit - 2.56f; }
            return p;
        }

        /// <summary>As quatro formas do Druida: repouso, passo e golpes; e a transformação, do gesto ao bicho.</summary>
        [UnityTest, Timeout(900000)]
        public IEnumerator Druida()
        {
            yield return Studio(12);
            const float unit = VoxMesher.VoxelSize;
            var bones = new Bone[BeastPose.Bones];
            string[] names = { "lobo", "urso", "cervo", "coruja" };
            for (int kind = 0; kind < 4; kind++)
            {
                int k = kind;
                float yaw = k < 3 ? 62f : 34f, scale = k == 0 ? 11.6f : k == 1 ? 7.55f : k == 2 ? 10.3f : 11.4f;
                var origin = new Vector2(480f, k == 3 ? 400f : 440f);
                yield return Sheet($"anim-druida-{names[k]}.png", new[] { 2.4f, 2.9f, 3.4f, 3.8f, 4.2f, 4.6f, 5.4f, 5.6f, 5.8f, 6f, 6.2f, 6.4f, 8.9f, 9.2f, 9.4667f, 9.6667f, 9.8667f, 10.1f, 11.4f, 11.7f, 12f, 12.3f, 12.6f, 12.9f },
                    t => BeastArt.Draw(Beast(k, t), Matrix4x4.Translate(_at), 950 + k, bones), scale, _ => origin, yaw, 14f, unit);
            }
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            float clock = 5000f;
            for (int kind = 0; kind < 4; kind++)
            {
                Entity d = ColonySetup.SpawnVillager(em, "Druida", (int3)math.floor((float3)_at), Profession.Druid, 60u);
                em.AddComponentData(d, new Druid());
                VillagerBody b = em.GetComponentData<VillagerBody>(d);
                b.Position = (float3)_at + new float3(0f, 0f, 0f);
                b.Heading = 0f;
                em.SetComponentData(d, b);
                // Os sistemas do jogo também o desenhariam, longe do instante pedido.
                em.AddComponentData(d, new Travelling());
                float start = clock += 100f;
                BeastArt.Draw(em, d, start - 0.05f);
                em.SetComponentData(d, new Druid { Form = (DruidForm)(kind + 1) });
                BeastArt.Draw(em, d, start);
                Entity who = d;
                yield return Sheet($"anim-druida-transformacao-{names[kind]}.png", new[] { 0f, 0.3f, 0.6f, 0.8f, 1f, 1.2f, 1.35f, 1.5f, 1.7f, 1.9f, 2.1f, 2.2f },
                    t => { if (!BeastArt.Draw(em, who, start + t)) VillagerModel.Draw(em, who, start + t, false); }, kind == 1 ? 7.55f : 10f, _ => new Vector2(480f, 440f), kind < 3 ? 62f : 34f, 14f, unit);
                em.DestroyEntity(d);
            }
            BeastArt.Clear();
        }

        /// <summary>A fauna do lote G: cada corpo no ângulo das pranchas aprovadas (parado, de frente, pastando, mordendo ou
        /// olhando em volta) e de perfil, a passo e a galope.</summary>
        [UnityTest, Timeout(1800000)]
        public IEnumerator Fauna()
        {
            yield return Studio(10);
            foreach ((string name, WildArt.Look found) in WildArt.Every())
            {
                WildArt.Look look = found;
                look.Back = 0f; // o modelo no ponto dele, como na prancha
                bool hop = look.Kind == WildArt.Rabbit;
                float scale = look.Kind == BeastPose.Bear && look.Frame.Size >= 1f ? 8.5f : look.Kind == BeastPose.Deer && look.Frame.Size >= 1f ? 8.5f : 11f;
                void Posed(float turn, float time, float move, float run, float feed, float bite)
                {
                    Matrix4x4 at = Matrix4x4.TRS(_at, Quaternion.Euler(0f, turn, 0f), Vector3.one);
                    if (hop) WildArt.Draw(look, new HopPose { Time = time, Move = move, Cycle = time, Feed = feed }, at, 7900);
                    else WildArt.Draw(look, new BeastPose { Time = time, Move = move, Run = run, Cycle = time, Feed = feed, Blow = bite > 0f ? BeastBlow.Bite : BeastBlow.None, Into = bite }, at, 7900);
                }
                bool bites = !hop && look.Kind != BeastPose.Deer && look.Frame.Size >= 1f;
                yield return Sheet($"anim-fauna-{name}-a.png", new[] { 0f, 1f, 2f, 3f }, k =>
                    Posed(0f, k < 2.5f ? 0f : hop ? 4.8f : 1.2f, 0f, 0f, k == 2f ? 1f : 0f, k == 3f && bites ? 0.94f : 0f), scale, _ => new Vector2(480f, 440f), 39f, 12f, VoxMesher.VoxelSize);
                yield return Sheet($"anim-fauna-{name}-b.png", new[] { 0f, 1f, 2f, 3f, 4f, 5f, 6f, 7f, 8f, 9f, 10f, 11f }, k =>
                    Posed(0f, k % 6f / 6f, 1f, k >= 6f ? 1f : 0f, 0f, 0f), scale, _ => new Vector2(480f, 440f), 90f, 7f, VoxMesher.VoxelSize);
            }
            WildArt.Clear();
            yield return Sheet("anim-fauna-peixes.png", new[] { 0f, 1f, 2f, 3f, 4f, 5f, 6f, 7f, 8f }, k => VoxArt.Draw("fauna/fish_" + (int)k, Matrix4x4.Translate(_at + Vector3.up * 1.2f)), 21f, _ => new Vector2(480f, 520f), -20f, 15f, VoxMesher.VoxelSize);
        }

        /// <summary>As 21 poses de combate, com os ângulos das folhas aprovadas.</summary>
        [UnityTest, Timeout(900000)]
        public IEnumerator Combate()
        {
            yield return Studio(8);
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            float[] angle = { -40f, 38f, 12f, -42f, 54f, -38f, -23f };
            float clock = 9000f;
            foreach (string name in CombatPose.Names)
            {
                CombatPose.Named(name, out CombatMove move, out _);
                Profession job = move == CombatMove.Bow ? Profession.Archer : move == CombatMove.Aid ? Profession.Healer : Profession.Guard;
                Entity e = ColonySetup.SpawnVillager(em, "Pose", (int3)math.floor((float3)_at), job, 60u);
                Villager who = em.GetComponentData<Villager>(e);
                who.Face = Appearance.Make(1, 1, 0, false, 0);
                em.SetComponentData(e, who);
                em.AddComponentData(e, new Travelling());
                VillagerBody b = em.GetComponentData<VillagerBody>(e);
                b.Position = _at;
                b.Heading = 0f;
                em.SetComponentData(e, b);
                BenchPoses.Ask(who.Id, name);
                float start = clock += 100f, length = CombatPose.Seconds(move);
                float[] at = move == CombatMove.Bow ? new[] { 0.107f, 0.286f, 0.5f, 0.571f, 0.643f, 0.786f } : new[] { 0.12f, 0.3f, 0.42f, 0.5f, 0.6f, 0.8f };
                VillagerModel.Draw(em, e, start, false);
                yield return Sheet($"anim-combate-{name}.png", at, t => VillagerModel.Draw(em, e, start + t * length, false), 14f, _ => new Vector2(480f, 440f), angle[(int)move], move == CombatMove.Aid ? 22f : 13f, VoxMesher.VoxelSize);
                BenchPoses.Clear();
                em.DestroyEntity(e);
            }
        }
    }
}
