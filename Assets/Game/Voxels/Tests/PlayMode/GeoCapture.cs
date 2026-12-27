using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Hearth.Client;
using Hearth.Village;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// A geração nova dentro do jogo, na altura da câmera, ao lado do mesmo tipo de lugar na geração de hoje: berço,
    /// serra, costa, cachoeira, vau e a borda de cada região, na mesma semente.
    /// </summary>
    [Explicit("Capturas da geração nova, para olhar.")]
    public class GeoCapture
    {
        RenderTexture _scene;
        int _viewDistance;
        bool _clouds;
        byte _style;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _viewDistance = GameSettings.ViewDistance;
            _clouds = GameSettings.Clouds;
            _style = GameBootstrap.AutoStartStyle;
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            GameSettings.ViewDistance = _viewDistance;
            GameSettings.Clouds = _clouds;
            GameBootstrap.AutoStartStyle = _style;
            GameBootstrap.AutoStartSeed = null;
            GameBootstrap.AutoStartSize = null;
            if (_scene != null) _scene.Release();
            foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects()) UnityEngine.Object.Destroy(root);
            yield return null;
            GameBootstrap.ResetWorld();
            yield return null;
        }

        struct Spot { public string Name; public float2 At; public float Yaw, Pitch, Distance; }

        [UnityTest, Timeout(3600000)]
        public IEnumerator Views([Values(3L, 6L, 20L)] long seed, [Values(TerrainStyles.Geo, TerrainStyles.Highlands)] byte style)
        {
            GameBootstrap.AutoStartSeed = seed;
            GameBootstrap.AutoStartStyle = style;
            GameBootstrap.AutoStartSize = WorldSize.Medium;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 12000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "o jogo começou");
            Debug.Log($"[GeoCapture] mundo {seed} relevo {style}: {WorldMapTimes.Last}; {Geo.GeoDraft.Times}");
            Debug.Log($"[GeoCapture] memória {seed} {(style == TerrainStyles.Geo ? "nova" : "hoje")}: {UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() / (1024 * 1024)} MB");
            GameSettings.ViewDistance = 3;
            GameSettings.Clouds = false;
            Camera cam = Camera.main;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = _scene;
            DevControls.SetHour(10f);
            DevControls.SetWeather(WeatherKind.Clear);
            var rig = cam.GetComponent<CameraRig>();
            rig.HoldHeight = true;
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            bool first = true;
            foreach (Spot s in Spots(ctx))
            {
                int2 c = (int2)math.floor(s.At);
                TerrainColumn ground = TerrainGenerator.Column(c.x, c.y, ctx);
                rig.JumpTo(new Vector3(s.At.x, math.max(ground.Surface, ground.HasWater ? ground.WaterTop : ground.Surface) + 1f, s.At.y));
                rig.SetView(s.Yaw, s.Pitch, s.Distance);
                yield return new WaitForSecondsRealtime(first ? 50f : 28f); // a primeira ainda carrega o mundo em volta
                first = false;
                DevControls.SetHour(10f);
                // O quadro médio e o pior de 3 s, com a vista já carregada.
                float slow = 0f, start = Time.realtimeSinceStartup;
                int frames = 0;
                while (Time.realtimeSinceStartup - start < 3f) { yield return null; frames++; slow = math.max(slow, Time.unscaledDeltaTime); }
                Debug.Log($"[GeoCapture] quadro {seed} {(style == TerrainStyles.Geo ? "nova" : "hoje")} {s.Name}: {(Time.realtimeSinceStartup - start) * 1000f / frames:F1} ms em média, {slow * 1000f:F1} o pior");
                yield return Capture($"{seed}-{s.Name}-{(style == TerrainStyles.Geo ? "nova" : "hoje")}.png");
            }
        }

        /// <summary>Os lugares para olhar, achados no próprio mundo (os dois relevos pela mesma regra).</summary>
        static List<Spot> Spots(TerrainContext ctx)
        {
            const int Step = 4;
            int2 count = ctx.Map.Size * WorldMap.CellSize / Step;
            using NativeArray<TerrainColumn> grid = TerrainPreview.ComputeColumns(ctx, int2.zero, count, Step, Allocator.TempJob);
            TerrainColumn[] g = grid.ToArray();
            WorldPlan.TryFind(ctx.Map.Plan, PlaceKind.Cradle, out PlanPlace cradle);
            float2 home = cradle.Centre;
            var spots = new List<Spot> { new Spot { Name = "1-berco", At = home, Yaw = 45f, Pitch = 34f, Distance = 130f }, new Spot { Name = "2-berco-de-perto", At = home, Yaw = 200f, Pitch = 24f, Distance = 60f } };

            TerrainColumn At(int x, int z) => g[math.clamp(x, 0, count.x - 1) + math.clamp(z, 0, count.y - 1) * count.x];
            // O ponto mais perto do berço em que a condição vale, olhando de um lado para o outro dela.
            void Nearest(string name, Func<int, int, bool> fits, float pitch, float distance, Func<int, int, float2> look, float away = 0f)
            {
                float best = float.MaxValue;
                int2 found = default;
                for (int z = 8; z < count.y - 8; z++)
                for (int x = 8; x < count.x - 8; x++)
                {
                    float d = math.abs(math.distance(new float2(x, z) * Step, home) - away);
                    if (d >= best || !fits(x, z)) continue;
                    best = d;
                    found = new int2(x, z);
                }
                if (best == float.MaxValue) { Debug.Log($"[GeoCapture] sem {name}"); return; }
                float2 to = look(found.x, found.y);
                spots.Add(new Spot { Name = name, At = (float2)found * Step, Yaw = math.degrees(math.atan2(to.x, to.y)), Pitch = pitch, Distance = distance });
            }
            // Para onde o chão sobe (a câmera olha a subida de frente).
            float2 Uphill(int x, int z) => math.normalizesafe(new float2(At(x + 6, z).Surface - At(x - 6, z).Surface, At(x, z + 6).Surface - At(x, z - 6).Surface), new float2(1f, 0f));
            float2 Along(int x, int z) { float2 u = Uphill(x, z); return new float2(-u.y, u.x); }
            bool Edge(int x, int z, Func<TerrainColumn, bool> a, Func<TerrainColumn, bool> b)
            {
                int n = 0, m = 0;
                for (int k = -5; k <= 5; k++) { if (a(At(x + k, z))) n++; if (b(At(x + k, z))) m++; if (a(At(x, z + k))) n++; if (b(At(x, z + k))) m++; }
                return n >= 7 && m >= 7;
            }

            // Para o meio de uma região.
            float2 Toward(int x, int z, Func<TerrainColumn, bool> inside)
            {
                float2 sum = 0f;
                int n = 0;
                for (int dz = -60; dz <= 60; dz += 3)
                for (int dx = -60; dx <= 60; dx += 3)
                    if (inside(At(x + dx, z + dz))) { sum += new float2(dx, dz); n++; }
                return n == 0 ? new float2(1f, 0f) : math.normalizesafe(sum / n, new float2(1f, 0f));
            }

            int top = 0;
            for (int i = 0; i < g.Length; i++) if (g[i].Volcano == 0 && g[i].Surface > g[top].Surface) top = i;
            float2 peak = new float2(top % count.x, top / count.x) * Step, from = math.normalizesafe(home - peak);
            spots.Add(new Spot { Name = "3-serra", At = peak + from * 70f, Yaw = math.degrees(math.atan2(-from.x, -from.y)), Pitch = 32f, Distance = 190f });
            bool Sea(TerrainColumn c) => c.HasWater && c.WaterTop <= WorldMap.SeaWaterTop && c.Surface < WorldMap.SeaLevel - 5;
            bool Dry(TerrainColumn c) => !c.HasWater;
            Nearest("4-costa", (x, z) => Edge(x, z, c => c.HasWater && c.WaterTop <= WorldMap.SeaWaterTop, Dry) && (Sea(At(x + 12, z)) || Sea(At(x - 12, z)) || Sea(At(x, z + 12)) || Sea(At(x, z - 12))), 26f, 110f, Along);
            Nearest("5-cachoeira", (x, z) =>
            {
                TerrainColumn c = At(x, z);
                if (!c.HasWater || Sea(c)) return false;
                for (int k = 0; k < 4; k++)
                {
                    TerrainColumn o = At(x + (k == 0 ? 1 : k == 1 ? -1 : 0), z + (k == 2 ? 1 : k == 3 ? -1 : 0));
                    if (o.HasWater && c.WaterTop - o.WaterTop >= 4) return true;
                }
                return false;
            }, 24f, 60f, Uphill);
            // No mundo novo os blocos estão à mão: a queda mais alta, com um pouco de peso para a mais perto.
            if (ctx.Map.Blocks.Made)
            {
                Geo.GeoBlocks b = ctx.Map.Blocks;
                float score = 0f;
                float2 at = default, to = default;
                for (int z = 40; z < b.Side - 40; z++)
                for (int x = 40; x < b.Side - 40; x++)
                {
                    int i = x + z * b.Side;
                    if (b.Water[i] <= b.Ground[i]) continue;
                    for (int k = 0; k < 4; k++)
                    {
                        int2 way = k == 0 ? new int2(1, 0) : k == 1 ? new int2(-1, 0) : k == 2 ? new int2(0, 1) : new int2(0, -1);
                        int j = i + way.x + way.y * b.Side;
                        if (b.Water[j] <= b.Ground[j]) continue;
                        if (b.Water[i] - b.Water[j] < 8) continue;
                        // Larga e alta, e das mais perto do berço.
                        int wide = 0;
                        for (int n = -8; n <= 8; n++)
                        for (int m = -3; m <= 3; m++)
                        {
                            int o = i + way.y * n + way.x * n * b.Side + (way.x + way.y * b.Side) * m, q = o + way.x + way.y * b.Side;
                            if (b.Water[o] > b.Ground[o] && b.Water[q] > b.Ground[q] && b.Water[o] - b.Water[q] >= 8) wide++;
                        }
                        float value = math.min(20, b.Water[i] - b.Water[j]) + 3f * math.min(8, wide) - math.distance(new float2(x, z), home) / 50f;
                        if (value + 100f <= score) continue;
                        score = value + 100f;
                        at = new float2(x, z);
                        to = -(float2)way; // olhando rio acima, de frente para a queda
                    }
                }
                spots.RemoveAll(s => s.Name == "5-cachoeira");
                if (score > 0f) spots.Add(new Spot { Name = "5-cachoeira", At = at, Yaw = math.degrees(math.atan2(to.x, to.y)) + 20f, Pitch = 20f, Distance = 70f });
            }
            Nearest("6-rio-e-vau", (x, z) =>
            {
                TerrainColumn c = At(x, z);
                if (!c.HasWater || Sea(c) || !At(x + 1, z).HasWater && !At(x, z + 1).HasWater) return false;
                return !ctx.Map.Blocks.Made || (ctx.Map.Blocks.Cover[ctx.Map.Blocks.Index(new int2(x, z) * Step)] & Geo.GeoBlocks.Ford) != 0;
            }, 30f, 60f, Along);
            Nearest("7-borda-frio", (x, z) => Edge(x, z, c => c.Biome == Biome.Cold && !c.HasWater, c => c.Biome == Biome.Temperate && !c.HasWater), 28f, 120f, (x, z) => Toward(x, z, c => c.Biome == Biome.Cold));
            Nearest("8-borda-deserto", (x, z) => Edge(x, z, c => c.Biome == Biome.Desert && !c.HasWater, c => c.Biome == Biome.Temperate && !c.HasWater), 28f, 120f, (x, z) => Toward(x, z, c => c.Biome == Biome.Desert));
            // Um paredão verde com topo largo, visto de baixo.
            Nearest("13-plato", (x, z) =>
            {
                TerrainColumn c = At(x, z);
                if (c.HasWater || c.Biome != Biome.Temperate) return false;
                float2 u = Uphill(x, z);
                int2 w = (int2)math.round(u * 2f);
                TerrainColumn top = At(x + w.x, z + w.y);
                return !top.HasWater && top.Surface - c.Surface >= 9 && top.Surface - c.Surface <= 26 && At(x + w.x * 4, z + w.y * 4).Surface == top.Surface && At(x + w.x * 6, z + w.y * 6).Surface == top.Surface
                    && At(x - w.x * 4, z - w.y * 4).Surface == c.Surface;
            }, 24f, 95f, Uphill, 140f);
            Nearest("9-deserto", (x, z) => Edge(x, z, c => c.Biome == Biome.Desert && c.Volcano == 0 && !c.HasWater, c => c.Biome == Biome.Desert) && At(x + 14, z).Biome == Biome.Desert && At(x - 14, z).Biome == Biome.Desert && At(x, z + 14).Biome == Biome.Desert && At(x, z - 14).Biome == Biome.Desert, 22f, 90f, Along);
            Nearest("10-borda-pantano", (x, z) => Edge(x, z, c => c.Swamp != 0, c => c.Swamp == 0 && !c.HasWater), 30f, 100f, (x, z) => Toward(x, z, c => c.Swamp != 0));
            Nearest("11-borda-floresta", (x, z) => Edge(x, z, c => c.Mossy, c => !c.Mossy && !c.HasWater), 30f, 110f, (x, z) => Toward(x, z, c => c.Mossy));
            Nearest("12-vulcao", (x, z) => Edge(x, z, c => c.Volcano == VolcanoShape.Ring, c => c.Volcano == 0 && !c.HasWater), 16f, 190f, (x, z) => Toward(x, z, c => c.Volcano >= VolcanoShape.Cone));
            if (ctx.Map.Blocks.Made && Geo.GeoBridge.LastTables != null)
            {
                // Os platôs de dois andares perto do miolo, vistos do lado da vila.
                spots.RemoveAll(q => q.Name == "13-plato");
                int tall = 0;
                foreach (Geo.GeoTable t in Geo.GeoBridge.LastTables)
                {
                    if (t.Extra == 0 || t.Kind != Geo.GeoTable.Green || tall == 2 || math.distance(t.At, home) > cradle.Radius * 1.7f) continue;
                    float2 look = math.normalizesafe(t.At - home);
                    spots.Add(new Spot { Name = tall++ == 0 ? "13-plato" : "23-plato", At = t.At - look * math.cmin(t.Radii) * 1.1f, Yaw = math.degrees(math.atan2(look.x, look.y)), Pitch = 16f, Distance = 95f });
                }
            }
            // O que cada lugar tem dentro.
            WorldMap map = ctx.Map;
            void From(string name, float2 at, float2 look, float pitch, float distance) =>
                spots.Add(new Spot { Name = name, At = at, Yaw = math.degrees(math.atan2(look.x, look.y)), Pitch = pitch, Distance = distance });
            if (map.Blocks.Made && Geo.GeoBridge.LastHeaps != null)
                for (int h = 0; h < math.min(2, Geo.GeoBridge.LastHeaps.Length); h++)
                {
                    // A encosta aberta num morro sem subida, vista do pé dela.
                    int2 heap = Geo.GeoBridge.LastHeaps[h];
                    float2 toward = new float2(0f, 1f);
                    int most = int.MinValue;
                    for (int k = 0; k < 16; k++)
                    {
                        var d = new float2(math.cos(k * math.PI / 8f), math.sin(k * math.PI / 8f));
                        int rise = map.Blocks.Ground[map.Blocks.Index(heap + (int2)(d * 6f))] - map.Blocks.Ground[map.Blocks.Index(heap - (int2)(d * 10f))];
                        if (rise > most) { most = rise; toward = d; }
                    }
                    From(h == 0 ? "24-encosta" : "25-encosta", heap, toward, 28f, 60f);
                }
            if (map.Volcano.Has)
            {
                From("14-cratera", map.Volcano.Centre, map.Volcano.Notch, 38f, 120f);
                float3 mouth = map.Volcano.Tunnels[0].A;
                From("15-boca-do-ninho", mouth.xz, math.normalizesafe(map.Volcano.Centre - mouth.xz), 14f, 40f);
            }
            if (map.Swamp.Exists) From("16-coracao-do-pantano", map.Swamp.HeartCentre, new float2(0.4f, 1f), 26f, 60f);
            if (map.Forest.Exists) From("17-arvore-mae", (float2)map.Forest.Spirit.xz, new float2(1f, 0.3f), 18f, 80f);
            if (map.Massif.Has) From("18-toca", (float2)map.Massif.DenMouth.xz, math.normalizesafe((float2)(map.Massif.Den.xz - map.Massif.DenMouth.xz)), 18f, 45f);
            int town = 0;
            foreach (PlanPlace q in map.Plan)
                if (q.IsTown && town++ < 2) From($"{18 + town}-vila-{town}", q.Centre, math.normalizesafe(q.Centre - home), 32f, 110f);
            foreach (Cavern cave in map.Caverns)
                if (cave.SkyRadius > 0f) { From("21-claraboia", cave.Skylight, new float2(1f, 1f), 80f, 70f); break; }
            if (map.Blocks.Made)
            {
                // A estrada a meio caminho da primeira vila.
                foreach (PlanPlace q in map.Plan)
                {
                    if (!q.IsTown) continue;
                    float2 half = math.lerp(home, q.Centre, 0.6f);
                    float least = float.MaxValue;
                    float2 best = half;
                    for (int z = -90; z <= 90; z++)
                    for (int x = -90; x <= 90; x++)
                    {
                        float2 c = half + new float2(x, z);
                        if (!map.Blocks.IsRoad(map.Blocks.Index((int2)c)) || math.lengthsq(new float2(x, z)) >= least) continue;
                        least = math.lengthsq(new float2(x, z));
                        best = c;
                    }
                    From("22-estrada", best, math.normalizesafe(q.Centre - home), 24f, 70f);
                    break;
                }
            }
            return spots;
        }

        IEnumerator Capture(string fileName)
        {
            for (int frame = 0; frame < 4; frame++) yield return null;
            var previous = RenderTexture.active;
            RenderTexture.active = _scene;
            var picture = new Texture2D(_scene.width, _scene.height, TextureFormat.RGBA32, false);
            picture.ReadPixels(new Rect(0, 0, _scene.width, _scene.height), 0, 0);
            picture.Apply();
            RenderTexture.active = previous;
            string dir = Environment.GetEnvironmentVariable("HEARTH_CAPTURE_DIR");
            if (string.IsNullOrEmpty(dir)) dir = Application.temporaryCachePath;
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, fileName), picture.EncodeToPNG());
            UnityEngine.Object.Destroy(picture);
            Debug.Log($"[GeoCapture] {fileName}");
        }
    }
}
