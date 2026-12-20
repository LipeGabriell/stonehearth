using System;
using System.Collections;
using System.Collections.Generic;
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
    /// As telas escolhidas em mockup em 20/12, ligadas no jogo: uma vila só, carregada uma vez,
    /// e uma captura por tela (specs/mockups/&lt;Nome&gt;.dc.html para comparar).
    /// </summary>
    public partial class GameDemoCapture
    {
        [UnityTest, Timeout(1500000)]
        public IEnumerator Telas20_12()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing);
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            int3 banner = UnityEngine.Object.FindAnyObjectByType<GameBootstrap>().Banner;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGB32);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            Camera.main.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
            for (int i = 0; i < 60; i++) yield return null;
            var people = new List<Entity>();
            using (var q = em.CreateEntityQuery(typeof(Villager)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity v in all) people.Add(v);
            GameUI ui = GameUI.Instance;
            var failed = new List<string>();
            Entity cart = Entity.Null, barrier = Entity.Null;

            var steps = new List<(string file, Action setup)>
            {
                ("receita-regra.png", () => ui.OpenWindow("oficina", "Receitas")),
                ("alquimia-B.png", () => ui.OpenWindow("alquimia")),
                ("estoque-A.png", () =>
                {
                    Entity post = Outposts.FoundForTests(em, banner + new int3(170, 0, 0), people.GetRange(0, Mathf.Min(2, people.Count)));
                    if (post != Entity.Null) Outposts.Rename(em, post, "Pedra Funda");
                    ui.SelectTab("Estoque");
                }),
                ("carroca-B.png", () =>
                {
                    cart = Carts.Make(em, banner + new int3(4, 0, -3), harness: true);
                    Carts.Put(em, cart, Item.Log, 32);
                    Carts.Put(em, cart, Item.Bread, 15);
                    Carts.Make(em, banner + new int3(-4, 0, -3));
                    // A marca no pé de um desnível de 2 ou mais perto da vila (o que uma carroça não sobe).
                    TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
                    int3 foot = banner + new int3(12, 0, 0);
                    for (int r = 4; r < 80 && foot.Equals(banner + new int3(12, 0, 0)); r++)
                    for (int dx = -r; dx <= r; dx++)
                    {
                        int x = banner.x + dx, z = banner.z + r;
                        int h = TerrainGenerator.SurfaceHeight(x, z, ctx), up = TerrainGenerator.SurfaceHeight(x + 1, z, ctx);
                        if (up - h < 2 || up - h > 6) continue;
                        foot = new int3(x, h + 1, z);
                        break;
                    }
                    barrier = em.CreateEntity(typeof(CartBarrier));
                    em.SetComponentData(barrier, new CartBarrier { Cell = foot, Bridge = false, Cart = cart });
                    ui.SelectTab("Transporte");
                }),
                ("carroca-A.png", () => ui.OpenCart(cart)),
                ("caminho-A.png", () => ui.OpenBarrier(barrier)),
                ("frente-obra-A.png", () =>
                {
                    if (!ui.BuildBarrier(barrier))
                    {
                        foreach (Entity w in RoadWorks.All(em)) { ui.OpenRoadWork(w); return; }
                        throw new Exception("sem obra de caminho para mostrar");
                    }
                }),
                ("mapa-grupos-A.png", () => ui.SelectTab("Mapa")),
                ("expedicao-B.png", () => ui.ShowExpeditionAt(Regions.Of(banner.xz) + new int2(2, 1))),
                ("moradores-doentes-A.png", () =>
                {
                    double now = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;
                    if (people.Count > 2) em.AddComponentData(people[2], Colds.Fever(1));
                    if (people.Count > 3) em.AddComponentData(people[3], Colds.Cold(now));
                    ui.ShowCitizens(1, family: false);
                }),
                ("moradores-familia-A.png", () => ui.ShowCitizens(0, family: true)),
                ("caca-A.png", () =>
                {
                    em.AddComponentData(Colony.Ensure(em), new HuntingArea { Min = banner + new int3(-30, 0, 10), Max = banner + new int3(-10, 0, 30), SpareFemales = true });
                    ui.OpenHunting();
                }),
                ("lobo-A.png", () =>
                {
                    int keeper = em.GetComponentData<Villager>(people[0]).Id;
                    Entity wolf = em.CreateEntity(typeof(WildAnimal));
                    float3 at = VillagerBody.Centre(banner + new int3(5, 0, 5));
                    em.SetComponentData(wolf, new WildAnimal
                    {
                        Kind = WildAnimalKind.Wolf, State = WildAnimalState.Roam, Tamed = true, KeeperId = keeper, Name = 1, DaysUnfed = 1,
                        Position = at, Den = at, WanderTarget = at, Health = FaunaRules.WolfHealth * 0.64f, MaxHealth = FaunaRules.WolfHealth,
                    });
                    ui.OpenWildAnimal(wolf);
                }),
                ("livro-vila-A.png", () =>
                {
                    if (people.Count > 4) Lives.OnDeath(em, people[4], "de febre");
                    ui.OpenVillageBook();
                }),
                ("quarta-marca-A.png", () =>
                {
                    Entity v = people[1];
                    Marks.Give(em, v, VillagerMark.Veteran);
                    Marks.Give(em, v, VillagerMark.Travelled);
                    Marks.Give(em, v, VillagerMark.HungerHardened);
                    Marks.Give(em, v, VillagerMark.Parent);
                    ui.OpenFourthMark(v);
                }),
                ("conhecimento-A.png", () =>
                {
                    DeepKnowledge.Set(em, new DeepFinds { TabletsOut = 3, TabletsIn = 2 });
                    ui.OpenTablets();
                }),
                ("porta-ruina-A.png", () => ui.ConfirmRuinDoor(2, null)),
                ("ficha-efeitos-A.png", () =>
                {
                    Entity v = people[0];
                    double now = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;
                    em.AddComponentData(v, new PotionEffect { Kind = Potion.Oil, Until = now + WorldTime.DayLength / 18.0 });
                    Alchemy.Carry(em, v, Potion.Healing, 1);
                    em.AddComponentData(v, new Hangover { From = now, Until = now + WorldTime.DayLength / 36.0 });
                    em.AddComponentData(v, new Candle { Left = 0.125f, Lit = true });
                    ui.OpenSheet(v);
                }),
                ("luz-A.png", () =>
                {
                    ViewSlice.Set(em, banner.y - 6);
                    if (!LightOverlayRenderSystem.On) ui.ToggleLight();
                }),
            };
            foreach ((string file, Action setup) in steps)
            {
                ui.CloseWindow();
                for (int i = 0; i < 3; i++) yield return null;
                try { setup(); }
                catch (Exception e) { failed.Add($"{file}: {e.Message}"); Debug.LogWarning($"[Telas] {file}: {e}"); }
                for (int i = 0; i < 10; i++) yield return null;
                yield return Capture(file);
            }
            if (LightOverlayRenderSystem.On) ui.ToggleLight();
            ViewSlice.Set(em, ViewSlice.Off);
            Assert.IsEmpty(failed, string.Join("\n", failed));
        }
    }
}
