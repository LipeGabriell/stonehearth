using System.Collections.Generic;
using Hearth.Village;
using NUnit.Framework;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// Quem anda no mundo da geração nova, com as buscas do próprio jogo: da vila do jogador até cada vila vizinha, a pé e
    /// sem escada, e de carroça sem ter de abrir degrau; até cada lugar da planta, a pé; e de cada um deles, os orcs de volta
    /// ao berço (a vila nunca fica fora de alcance).
    /// </summary>
    public class GeoRoutesTests
    {
        [Test, Timeout(1800000)]
        public void EveryTown_IsReachedOnFootAndByCart_AndTheOrcsReachHome(
            [Values(WorldSize.Small, WorldSize.Medium)] WorldSize size, [Values(3u, 12u, 26u)] uint seed)
        {
            VoxelWorldConfig config = VoxelWorldBootstrap.ConfigFor(seed, size);
            config.TerrainStyle = TerrainStyles.Geo;
            using var w = new TravelWorld("GeoRoutes", road: false, config: config);
            Assert.IsTrue(w.Context.Map.Blocks.Made, "o mundo é da geração nova");
            Assert.IsTrue(WorldPlan.TryFind(w.Context.Map.Plan, PlaceKind.Cradle, out PlanPlace cradle));
            int2 middle = (int2)math.round(cradle.Centre);
            int3 home = TravelMeasures.Stand(w, middle, middle);
            var route = new List<int3>();
            var bad = new List<string>();
            // Por onde uma caravana anda: um bloco por passo, sem abrir caminho.
            using var carts = new NativeArray<byte>(w.Context.Map.Blocks.Ground.Length, Allocator.TempJob);
            new Geo.ReachJob { Blocks = w.Context.Map.Blocks, From = home.xz, Seen = carts, Cart = true }.Schedule().Complete();
            foreach (PlanPlace place in w.Context.Map.Plan)
            {
                if (place.Kind == PlaceKind.Cradle) continue;
                string name = $"{WorldPlan.Name(place.Kind)} em {(int2)place.Centre}";
                float2 back = math.normalizesafe(cradle.Centre - place.Centre);
                int3 end = TravelMeasures.Stand(w, (int2)math.round(place.IsTown ? place.Centre : place.Kind == PlaceKind.FrozenMassif ? (float2)w.Context.Map.Massif.DenMouth.xz : place.Shape.Toward(back, 1f)), middle);
                bool walk = w.Travel.RouteOnFoot(home, end, route);
                string line = $"{name}: a pé {(walk ? $"{route.Count} células" : "NÃO")}";
                if (!walk) bad.Add($"{name}: sem caminho a pé");
                if (!w.Travel.RouteOnFoot(end, home, route, climb: true)) bad.Add($"{name}: os orcs não chegam à vila");
                if (place.IsTown)
                {
                    bool cart = w.Travel.CartRouteNow(home, end, route);
                    int opens = 0;
                    if (cart) w.Travel.CartSeconds(route, out opens);
                    line += cart ? $", carroça {route.Count} células, {opens} degraus a abrir" : ", carroça NÃO";
                    if (!cart) bad.Add($"{name}: sem caminho de carroça");
                    bool caravan = false;
                    for (int k = 0; k < 441 && !caravan; k++) caravan = carts[w.Context.Map.Blocks.Index((int2)place.Centre + new int2(k % 21 - 10, k / 21 - 10))] != 0;
                    if (!caravan) bad.Add($"{name}: a caravana não passa");
                }
                Debug.Log($"[GeoRotas] {size} {seed} {line}");
            }
            Assert.IsEmpty(bad);
        }
    }
}
