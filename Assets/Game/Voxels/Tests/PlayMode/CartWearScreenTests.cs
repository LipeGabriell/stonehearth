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
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Hearth.Voxels.Tests
{
    /// <summary>EXTRA-8 na tela: a ficha da carroça parada, a que não aguenta a viagem, na estrada com a conta, quebrada com
    /// as três ordens, largada no mapa, e as linhas em Travando.</summary>
    public class CartWearScreenTests : TelasBase
    {
        static CameraRig Rig => Camera.main.GetComponent<CameraRig>();

        Entity Person(string name, Profession trade, int dx, uint look)
        {
            int3 banner = _em.GetComponentData<ColonyBanner>(Colony.Ensure(_em)).Cell;
            VoxelReader reader = VoxelReader.Create(_em);
            Assert.IsTrue(Nav.TryStandNear(ref reader, banner.xz + new int2(dx, 3), banner.y, 6, out int3 at));
            return ColonySetup.SpawnVillager(_em, name, at, trade, look);
        }

        Cart Of(Entity cart) => _em.GetComponentData<Cart>(cart);

        void Change(Entity cart, System.Func<Cart, Cart> change) => _em.SetComponentData(cart, change(Of(cart)));

        /// <summary>A ficha relida (duas vezes por segundo) e no lugar.</summary>
        static IEnumerator Settle() { yield return new WaitForSecondsRealtime(1.2f); yield return Frames(6); }

        /// <summary>A câmera na carroça pelo lado em que nada a tapa: num degrau do terreno, o platô da frente a esconde inteira.</summary>
        void LookAt(Entity cart, float distance)
        {
            int3 cell = Of(cart).Cell;
            VoxelReader reader = VoxelReader.Create(_em);
            float best = 45f;
            int fewest = int.MaxValue;
            foreach (float yaw in new[] { 45f, 135f, 225f, 315f })
            {
                Vector3 back = Quaternion.Euler(45f, yaw, 0f) * Vector3.back;
                int hidden = 0;
                for (int side = -1; side <= 1; side++)
                for (float d = 1f; d < distance; d += 0.5f)
                    if (reader.IsSolid((int3)math.floor((float3)((Vector3)VillagerBody.Centre(cell) + Vector3.up + Quaternion.Euler(0f, yaw, 0f) * Vector3.right * side * 1.5f + back * d)))) hidden++;
                if (hidden >= fewest) continue;
                fewest = hidden;
                best = yaw;
            }
            Rig.JumpTo((float3)cell);
            Rig.SetView(best, 45f, distance);
            Debug.Log($"[Medida] EXTRA-8: a carroça vista de {best} graus, com {fewest} pontos tapados");
        }

        IEnumerator Shot2(string name, List<string> wrong)
        {
            yield return Settle();
            VisualElement sheet = _root.Q("grupo-ficha");
            Assert.IsNotNull(sheet, name + ": the sheet");
            Rect whole = sheet.worldBound;
            sheet.Query<Label>().ForEach(l =>
            {
                if (l.resolvedStyle.display == DisplayStyle.None || l.worldBound.width <= 0f || string.IsNullOrEmpty(l.text)) return;
                if (l.worldBound.xMax > whole.xMax + 1f || l.worldBound.xMin < whole.xMin - 1f) wrong.Add($"{name}: \"{l.text}\" passa da ficha");
            });
            yield return Capture(name);
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator TheCartsSheet_Parked_ShortOfState_OnTheRoad_Broken_AndLeft()
        {
            var wrong = new List<string>();
            yield return StartVillage();
            _em.World.GetExistingSystemManaged<TravelSystem>().PlanAtOnce = true;
            Entity engineer = Person("Olavo", Profession.Engineer, 4, 91), driver = Person("Caetano", Profession.Worker, 5, 92);
            int3 parking = Carts.ParkingSpot(_em);
            Entity pile = StockpileOps.Create(_em, parking + new int3(6, 0, 0), new int2(3, 3));
            StockpileOps.Deposit(_em.GetBuffer<StockpileSlot>(pile), Item.Log, 12);
            StockpileOps.Deposit(_em.GetBuffer<StockpileSlot>(pile), Item.IronBar, 2);
            StockpileOps.Deposit(_em.GetBuffer<StockpileSlot>(pile), Item.BronzeBar, 1);
            Entity cart = Carts.Make(_em, parking);
            Change(cart, c => { c.Worn = 52f; return c; });
            GameSpeed.Set(_em, 0f);

            GameUI.Instance.AbrirCarroca(cart);
            yield return Shot2("carroca-parada-na-vila", wrong);
            yield return Press("carroca-limite-mais");
            Assert.AreEqual(CartWear.KeepAbove + CartWear.KeepStep, Of(cart).Keep, "the limit goes up");
            yield return Press("carroca-bronze");
            Assert.IsTrue(Of(cart).WantsBronze, "the axle is ordered");
            Change(cart, c => { c.WantsBronze = false; c.Worn = 88f; c.Hold = CartHold.NeedsMending; c.Need = 40f; return c; });
            yield return Shot2("carroca-precisa-de-conserto", wrong);
            yield return Press("carroca-assim-mesmo");
            Assert.IsTrue(Of(cart).Anyway, "sent anyway");
            Assert.IsFalse(CartCare.MustMend(Of(cart)));

            // Na estrada, com a conta; e quebrada, com as ordens.
            TravelSystem travel = _em.World.GetExistingSystemManaged<TravelSystem>();
            TerrainContext context = VoxelWorldBootstrap.TerrainContextOf(_em);
            var route = new List<int3>();
            int3 to = default;
            for (int k = 0; k < 36 && route.Count < 100; k++)
            {
                float a = k * math.PI / 6f, far = 170f - k / 12 * 30f;
                int2 xz = parking.xz + (int2)(new float2(math.cos(a), math.sin(a)) * far);
                TerrainColumn column = TerrainGenerator.Column(xz.x, xz.y, context);
                if (column.HasWater) continue;
                to = new int3(xz.x, column.Surface + 1, xz.y);
                if (!travel.CartRouteNow(parking, to, route)) route.Clear();
            }
            Assert.Greater(route.Count, 99, "a cart road somewhere");
            Change(cart, c => { c.Worn = 40f; c.Hold = CartHold.None; return c; });
            Carts.Put(_em, cart, Item.Bread, 60);
            Carts.Put(_em, cart, Item.Log, 45);
            Assert.IsTrue(Carts.Go(_em, cart, to, new List<Entity> { driver }, Entity.Null, TravelErrand.None, "a ponta", out Entity g, out string why), why);
            GameSpeed.Set(_em, 3f);
            for (int i = 0; i < 6000 && _em.GetBuffer<TravelMember>(g)[0].Stage != TravelStage.OnRoad; i++) yield return null;
            TravelGroup t = _em.GetComponentData<TravelGroup>(g);
            // Um ponto a céu aberto (a rota pode passar por baixo de um morro), longe da vila e do fim.
            DynamicBuffer<TravelStep> steps = _em.GetBuffer<TravelStep>(g);
            int open = steps.Length / 2, best = int.MaxValue;
            for (int i = steps.Length / 3; i < steps.Length * 3 / 4; i++)
            {
                int3 cell = steps[i].Cell;
                if (TerrainGenerator.SurfaceHeight(cell.x, cell.z, context) != cell.y - 1 || math.abs(i - steps.Length / 2) >= best) continue;
                best = math.abs(i - steps.Length / 2);
                open = i;
            }
            Debug.Log($"[Medida] EXTRA-8: a rota tem {steps.Length} passos; parada no {open}, em {steps[open].Cell} (chão {TerrainGenerator.SurfaceHeight(steps[open].Cell.x, steps[open].Cell.z, context)}); no meio, {steps[steps.Length / 2].Cell} (chão {TerrainGenerator.SurfaceHeight(steps[steps.Length / 2].Cell.x, steps[steps.Length / 2].Cell.z, context)})");
            t.Progress = open;
            _em.SetComponentData(g, t);
            yield return Frames(4);
            GameSpeed.Set(_em, 0f);
            LookAt(cart, 26f);
            GameUI.Instance.AbrirCarroca(cart);
            yield return Shot2("carroca-na-estrada", wrong);
            StringAssert.Contains("gasta", _root.Q<Label>("carroca-conta").text);

            Change(cart, c => { c.Worn = 99.99f; c.Patched = true; return c; });
            GameSpeed.Set(_em, 1f);
            for (int i = 0; i < 600 && !Of(cart).Broken; i++) yield return null;
            Assert.IsTrue(Of(cart).Broken, "it broke");
            GameSpeed.Set(_em, 0f);
            LookAt(cart, 20f);
            GameUI.Instance.AbrirCarroca(cart);
            yield return Shot2("carroca-quebrada", wrong);
            Assert.IsNotNull(_root.Q("quebrada-conserto"));
            Assert.IsNull(_root.Q("grupo-chamar"), "the orders take the place of calling back");
            Assert.IsFalse(_root.Q("quebrada-carga").enabledSelf, "no other cart");
            Assert.IsTrue(_root.Q("quebrada-largar").enabledSelf);

            yield return Press("quebrada-largar");
            GameSpeed.Set(_em, 1f);
            for (int i = 0; i < 600 && Of(cart).Group != Entity.Null; i++) yield return null;
            Assert.AreEqual(Entity.Null, Of(cart).Group, "left there");
            GameSpeed.Set(_em, 0f);
            Change(cart, c => { c.BrokenSince -= WorldTime.DayLength * 3.0; return c; });
            GameUI.Instance.AbrirCarroca(cart);
            yield return Shot2("carroca-largada", wrong);
            yield return Press("quebrada-conserto");
            Assert.IsTrue(_em.HasComponent<OnJourney>(engineer), "the engineer goes");
            yield return Shot2("carroca-conserto-a-caminho", wrong);
            GameUI.Instance.CloseWindow();

            GameUI.Instance.SelectTab("Mapa");
            yield return Settle();
            yield return Capture("carroca-no-mapa");
            GameUI.Instance.SelectTab("Travando");
            yield return Settle();
            yield return Capture("carroca-travando");
            GameUI.Instance.CloseWindow();
            Assert.IsEmpty(wrong, string.Join("\n", wrong));
        }
    }
}
