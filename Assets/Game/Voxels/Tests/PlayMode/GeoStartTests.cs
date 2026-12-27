using System.Collections;
using System.IO;
using Hearth.Client;
using Hearth.Village;
using Hearth.Voxels.Construction;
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
    /// Um começo de partida na geração nova, pelo caminho do jogador: gerar o mundo, fincar o estandarte, uns dias de jogo com
    /// os aldeões soltos e os orcs escolhendo o acampamento, salvar e abrir de novo. Qualquer erro do jogo no log reprova.
    /// </summary>
    public class GeoStartTests
    {
        const float PlaySeconds = 150f, Speed = 4f;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            GameBootstrap.ChooseBannerSeed = null;
            GameBootstrap.AutoStartSize = null;
            GameBootstrap.AutoStartStyle = TerrainStyles.Natural;
            foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects()) Object.Destroy(root);
            yield return null;
            GameBootstrap.ResetWorld();
            yield return null;
        }

        [UnityTest, Timeout(1800000)]
        public IEnumerator ANewGame_StartsAndPlays([Values(WorldSize.Small, WorldSize.Medium, WorldSize.Large)] WorldSize size)
        {
            long seed = size == WorldSize.Small ? 10 : size == WorldSize.Medium ? 3 : 6;
            GameBootstrap.ChooseBannerSeed = seed;
            GameBootstrap.AutoStartSize = size;
            GameBootstrap.AutoStartStyle = TerrainStyles.Geo;
            SceneManager.LoadScene("Game");
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (!GameBootstrap.Choosing && clock.Elapsed.TotalSeconds < 600) yield return null;
            Assert.IsTrue(GameBootstrap.Choosing, "o mundo abriu, com o estandarte na mão");
            Debug.Log($"[GeoPartida] {size} semente {seed}: câmera livre em {clock.Elapsed.TotalSeconds:F1} s; mapa em {WorldMapTimes.Last.Total / 1000:F1} s");
            for (int i = 0; i < 30; i++) yield return null;

            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            Assert.IsTrue(ctx.Map.Blocks.Made, "o mundo é da geração nova");
            var rig = Camera.main.GetComponent<CameraRig>();
            var focus = new int2((int)math.floor(rig.Focus.x), (int)math.floor(rig.Focus.z));
            bool found = false;
            int3 spot = default;
            for (int r = 0; r <= 30 && !found; r++)
            for (int dz = -r; dz <= r && !found; dz++)
            for (int dx = -r; dx <= r && !found; dx++)
            {
                if (math.max(math.abs(dx), math.abs(dz)) != r) continue;
                int2 c = focus + new int2(dx, dz);
                var feet = new int3(c.x, TerrainGenerator.SurfaceHeight(c.x, c.y, ctx) + 1, c.y);
                if (GameBootstrap.CanPlant(em, feet, out _)) { spot = feet; found = true; }
            }
            Assert.IsTrue(found && GameBootstrap.Instance.Plant(spot), "o estandarte perto da câmera");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "a partida começou");

            em = World.DefaultGameObjectInjectionWorld.EntityManager;
            using var people = em.CreateEntityQuery(typeof(Villager), typeof(VillagerBody));
            int settlers = people.CalculateEntityCount();
            Assert.GreaterOrEqual(settlers, 4, "os colonos chegaram");
            Colony.SetClock(em, new ColonyClock { TimeScale = Speed, CalendarRate = WorldTime.DefaultCalendarRate });
            double from = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;
            float start = Time.realtimeSinceStartup, walked = 0f;
            int frames = 0;
            var last = new System.Collections.Generic.Dictionary<Entity, int3>();
            while (Time.realtimeSinceStartup - start < PlaySeconds)
            {
                yield return null;
                if (++frames % 20 != 0) continue;
                using NativeArray<Entity> all = people.ToEntityArray(Allocator.Temp);
                foreach (Entity e in all)
                {
                    int3 at = em.GetComponentData<VillagerBody>(e).Feet;
                    if (last.TryGetValue(e, out int3 was)) walked += math.distance((float3)at, (float3)was);
                    last[e] = at;
                }
            }
            double days = (em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds - from) / WorldTime.DayLength;
            int alive = people.CalculateEntityCount();
            bool camp = OrcCamps.FrontEntity(em) != Entity.Null;
            float away = camp ? math.distance((float2)OrcCamps.FrontCamp(em).Location, (float2)spot.xz) : 0f;
            Debug.Log($"[GeoPartida] {size} semente {seed}: {days:F1} dias, {alive} de {settlers} aldeões, {walked:F0} blocos andados, acampamento {(camp ? $"a {away:F0} blocos" : "nenhum")}, quadro {PlaySeconds * 1000f / frames:F1} ms em média a {Speed}×");
            Assert.GreaterOrEqual(alive, settlers, "ninguém se perdeu");
            Assert.Greater(walked, 50f, "os aldeões andam");
            Assert.IsTrue(camp, "o acampamento orc achou lugar");
            Assert.GreaterOrEqual(away, 150f);

            // Salvar e abrir: o mesmo mundo.
            string root = Path.Combine(Application.temporaryCachePath, "geo-partida");
            if (Directory.Exists(root)) Directory.Delete(root, true);
            string folder = SaveSlots.Save(em, root, "teste");
            uint before = Mark(ctx.Map.Blocks);
            foreach (GameObject o in SceneManager.GetActiveScene().GetRootGameObjects()) Object.Destroy(o);
            yield return null;
            GameBootstrap.ResetWorld();
            yield return null;
            clock.Restart();
            em = World.DefaultGameObjectInjectionWorld.EntityManager;
            GameSave.ColonyDto dto = GameSave.BeginLoad(em, folder);
            Debug.Log($"[GeoPartida] {size} semente {seed}: o salvamento abre em {clock.Elapsed.TotalSeconds:F1} s");
            Assert.AreEqual(spot, dto.banner.I);
            Assert.AreEqual(before, Mark(VoxelWorldBootstrap.TerrainContextOf(em).Map.Blocks), "o mesmo chão, bloco a bloco");
            Directory.Delete(root, true);
        }

        static uint Mark(Geo.GeoBlocks b)
        {
            uint h = 17;
            for (int i = 0; i < b.Ground.Length; i++) h = h * 31 + (uint)(b.Ground[i] * 7 + b.Water[i]);
            return h;
        }
    }
}
