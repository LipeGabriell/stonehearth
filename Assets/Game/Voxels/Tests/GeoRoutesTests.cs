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
        /// <summary>A busca completa do jogo (a do bando orc), chegando mesmo ao fim. A de viagem, em dois níveis, corta cada
        /// trecho a três vezes a reta e às vezes desiste de um caminho que existe serra acima.</summary>
        static bool Whole(TravelWorld w, int3 from, int3 to, List<int3> route)
        {
            Unity.Entities.Entity asker = w.Em.CreateEntity();
            bool found = w.Travel.RouteLater(asker, from, to, route, nearWithin: CampRules.AnyDistance) == RouteAnswer.Found
                && route.Count > 0 && route[route.Count - 1].Equals(to);
            w.Em.DestroyEntity(asker);
            return found;
        }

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
                int3 end = TravelMeasures.Stand(w, (int2)math.round(place.IsTown ? place.Centre : place.Kind == PlaceKind.FrozenMassif ? (float2)Geo.GeoBridge.DenFoot(w.Context.Map.Massif) : place.Shape.Toward(back, 1f)), middle);
                bool quick = w.Travel.RouteOnFoot(home, end, route), walk = quick || Whole(w, home, end, route);
                string line = $"{name}: a pé {(walk ? $"{route.Count} células{(quick ? "" : " (só pela busca completa)")}" : "NÃO")}";
                if (!walk) bad.Add($"{name}: sem caminho a pé");
                if (!Whole(w, end, home, route)) bad.Add($"{name}: os orcs não chegam à vila");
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
    
        /// <summary>
        /// O acampamento orc a uns 170 blocos do estandarte, nunca a menos de 150 (Felipe, 26/12), no relevo novo: nos três
        /// tamanhos e com três estandartes no berço, há direções de sobra em terra e de onde se chega a pé à vila, e a
        /// caminhada não dá volta demais.
        /// </summary>
        [Test, Timeout(1800000)]
        public void TheOrcCamp_Fits170BlocksAway_AndWalksToTheVillage(
            [Values(WorldSize.Small, WorldSize.Medium, WorldSize.Large)] WorldSize size, [Values(3u, 12u, 26u)] uint seed)
        {
            const float Distance = 170f;
            const int Angles = 24, Enough = 8;
            VoxelWorldConfig config = VoxelWorldBootstrap.ConfigFor(seed, size);
            config.TerrainStyle = TerrainStyles.Geo;
            using var w = new TravelWorld("GeoCamp", road: false, config: config);
            Geo.GeoBlocks blocks = w.Context.Map.Blocks;
            Assert.IsTrue(WorldPlan.TryFind(w.Context.Map.Plan, PlaceKind.Cradle, out PlanPlace cradle));
            int2 middle = (int2)math.round(cradle.Centre);
            var route = new List<int3>();
            foreach (int2 off in new[] { new int2(0, 0), new int2(40, 24), new int2(-32, 40) })
            {
                int3 home = TravelMeasures.Stand(w, middle + off, middle + new int2(64, 0));
                using NativeArray<byte> seen = Geo.GeoBridge.Walk(blocks, home.xz);
                int fits = 0, direct = 0;
                for (int k = 0; k < Angles; k++)
                {
                    float a = k * 2f * math.PI / Angles;
                    int2 at = home.xz + (int2)math.round(new float2(math.cos(a), math.sin(a)) * Distance);
                    if (math.any(at < 5) || math.any(at >= blocks.Side - 5)) continue;
                    int i = blocks.Index(at);
                    if (blocks.Water[i] > blocks.Ground[i] || seen[i] == 0) continue;
                    fits++;
                    if (k % 4 == 0 && w.Travel.RouteOnFoot(w.Feet(at), home, route) && route.Count <= CampRules.SiteDetour * Distance) direct++;
                }
                Debug.Log($"[GeoAcampamento] {size} {seed} estandarte {home}: {fits} de {Angles} direções servem; {direct} de 6 rotas sem volta demais");
                Assert.GreaterOrEqual(fits, Enough, "direções de onde se chega à vila");
                Assert.Greater(direct, 0, "uma rota sem volta demais");
            }
        }
}
}
