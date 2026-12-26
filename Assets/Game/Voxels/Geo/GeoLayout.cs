using System.Collections.Generic;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace Hearth.Voxels.Geo
{
    /// <summary>
    /// A planta do mundo novo, tirada do mundo pronto: onde cada lugar ficou, com o contorno que o terreno deu a ele, o
    /// deserto e as vilas (em chão plano, perto de água doce e, quando dá, na beira de um lugar especial, que lhes dá o tema).
    /// O resto do jogo lê esta planta como lia a antiga.
    /// </summary>
    public static class GeoLayout
    {
        public static List<PlanPlace> Lay(GeoWorld w, in GeoBlocks b, NativeArray<byte> seen)
        {
            WorldSize size = WorldSizes.OfVoxels((int)w.Plan.Side);
            var places = new List<PlanPlace> { new PlanPlace { Shape = new PlaceShape(w.Plan.Cradle, w.Plan.CradleRadius), Kind = PlaceKind.Cradle, Sector = -1 } };
            Add(PlaceKind.Swamp, i => w.Place[i] == (byte)GeoPlace.Swamp, null);
            Add(PlaceKind.FrozenMassif, i => w.Place[i] == (byte)GeoPlace.Massif, null);
            Add(PlaceKind.AncientForest, i => w.Place[i] == (byte)GeoPlace.Forest, null);
            Add(PlaceKind.Volcano, i => w.Place[i] == (byte)GeoPlace.Volcano || w.Place[i] == (byte)GeoPlace.Crater, w.Plan.Volcano);

            void Add(PlaceKind kind, System.Func<int, bool> inside, float2? centre)
            {
                if (!Fit(w, inside, centre, out PlaceShape shape)) return;
                var place = new PlanPlace { Shape = shape, Kind = kind, Sector = (sbyte)((int)kind - 1) };
                // O dragão não reina sobre o berço.
                if (kind == PlaceKind.Volcano)
                    place.Territory = math.min(WorldPlanRules.DragonTerritory(size), math.distance(shape.Centre, w.Plan.Cradle) - w.Plan.CradleRadius - DragonClear);
                places.Add(place);
            }

            Towns(w, b, seen, size, places);
            Desert(w, size, places);
            return places;
        }

        const float DragonClear = 12f;

        /// <summary>O contorno de um lugar nas células: o meio é o ponto mais fundo dele, e a borda, a de cada direção.</summary>
        static bool Fit(GeoWorld w, System.Func<int, bool> inside, float2? centre, out PlaceShape shape)
        {
            int n = w.Height.Length;
            using var deep = new NativeArray<float>(n, Allocator.TempJob);
            NativeArray<float> d = deep;
            // O meio fica no seco: a árvore-mãe e o coração do pântano nascem nele.
            for (int i = 0; i < n; i++) d[i] = inside(i) && w.Water[i] <= w.Height[i] ? 1e6f : 0f;
            ClimateJob.Spread(d, w.Size, w.Cell);
            int best = 0;
            for (int i = 0; i < n; i++) if (d[i] > d[best]) best = i;
            shape = default;
            if (d[best] <= 0f) return false;
            float2 c = centre ?? w.Centre(best);
            var rim = new float[PlaceShape.Directions];
            float sum = 0f;
            for (int k = 0; k < rim.Length; k++)
            {
                float a = k * 2f * math.PI / rim.Length;
                float2 way = new float2(math.cos(a), math.sin(a));
                // Até a borda, passando por cima de um rio ou de uma falha estreita.
                float last = w.Cell, gap = 0f;
                for (float r = w.Cell; r < w.Plan.Side && gap <= 14f; r += w.Cell * 0.5f)
                {
                    float2 p = c + way * r;
                    if (math.any(p < 0f) || math.any(p >= w.Plan.Side)) break;
                    if (inside((int)(p.x / w.Cell) + (int)(p.y / w.Cell) * w.Size)) { last = r; gap = 0f; }
                    else gap += w.Cell * 0.5f;
                }
                rim[k] = last;
                sum += last * last;
            }
            shape = new PlaceShape(c, math.sqrt(sum / rim.Length));
            for (int k = 0; k < rim.Length; k++) shape.SetRim(k, rim[k]);
            return true;
        }

        static void Desert(GeoWorld w, WorldSize size, List<PlanPlace> places)
        {
            int n = w.Height.Length;
            using var deep = new NativeArray<float>(n, Allocator.TempJob);
            NativeArray<float> d = deep;
            for (int i = 0; i < n; i++) d[i] = w.Biome[i] == (byte)GeoBiome.Desert && w.Place[i] == 0 && w.Water[i] <= w.Height[i] ? 1e6f : 0f;
            ClimateJob.Spread(d, w.Size, w.Cell);
            int best = -1;
            float most = 0f;
            for (int i = 0; i < n; i++)
            {
                float room = math.min(d[i], WorldPlanRules.Radius(PlaceKind.Desert, size));
                float2 p = w.Centre(i);
                foreach (PlanPlace q in places) room = math.min(room, math.distance(p, q.Centre) - math.max(q.IsTown ? q.Radius : 0f, q.Shape.Rim(p - q.Centre)));
                if (room > most) { most = room; best = i; }
            }
            if (best >= 0) places.Add(new PlanPlace { Shape = new PlaceShape(w.Centre(best), most), Kind = PlaceKind.Desert, Sector = -1 });
        }

        // ------------------------------------------------------------------ as vilas

        /// <summary>De quanto em quanto se olha um lugar de vila; o desnível do chão dela; e quanto dela pode ser água.</summary>
        const int TownStep = 24, TownUneven = 3;
        const float TownWet = 0.06f, TownFlat = 0.72f;

        static void Towns(GeoWorld w, in GeoBlocks b, NativeArray<byte> seen, WorldSize size, List<PlanPlace> places)
        {
            int near = WorldPlanRules.NearTowns(size), far = WorldPlanRules.FarTowns(size), side = b.Side;
            float radius = WorldPlanRules.TownRadius;
            var random = Random.CreateFromIndex(w.Plan.Seed ^ 0x70E5u);
            var spots = new List<(float2 At, float Score, float Far)>();
            for (int z = TownStep * 4; z < side - TownStep * 4; z += TownStep)
            for (int x = TownStep * 4; x < side - TownStep * 4; x += TownStep)
            {
                float2 at = new float2(x, z);
                int middle = b.Index(new int2(x, z));
                if (seen[middle] == 0 || b.Water[middle] > b.Ground[middle]) continue;
                float home = math.distance(at, w.Plan.Cradle);
                if (home < w.Plan.CradleRadius + radius) continue;
                bool free = true;
                float special = 1e6f;
                foreach (PlanPlace q in places)
                {
                    float clear = math.distance(at, q.Centre) - math.max(q.Kind == PlaceKind.Volcano ? q.Territory : 0f, q.Shape.Rim(at - q.Centre)) - radius;
                    clear = math.min(clear, math.distance(at, q.Centre) - q.Keep - radius);
                    free &= clear >= 0f;
                    if (q.IsSpecial && q.Kind != PlaceKind.Volcano) special = math.min(special, clear);
                }
                if (!free) continue;
                int all = 0, flat = 0, wet = 0;
                bool sea = false;
                for (int k = 0; k < 169; k++)
                {
                    int2 o = new int2(k % 13 - 6, k / 13 - 6) * 10;
                    if (math.lengthsq((float2)o) > radius * radius) continue;
                    int i = b.Index(new int2(x, z) + o);
                    all++;
                    if (b.Ground[i] < WorldMap.SeaLevel) sea = true;
                    if (b.Water[i] > b.Ground[i]) wet++;
                    else if (math.abs(b.Ground[i] - b.Ground[middle]) <= TownUneven) flat++;
                }
                if (sea || wet > all * TownWet * 2f || flat < all * TownFlat) continue;
                // Água doce a uma caminhada curta.
                float fresh = 1e6f;
                for (int k = 0; k < 24; k++)
                for (float r = 20f; r < 170f && r < fresh; r += 5f)
                {
                    int i = b.Index((int2)(at + new float2(math.cos(k * 0.2618f), math.sin(k * 0.2618f)) * r));
                    if (b.Water[i] > b.Ground[i]) { fresh = r; break; }
                }
                float score = 2f * flat / all + (fresh < 120f ? 1f : fresh < 170f ? 0.5f : 0f) + (special < 110f ? 0.8f : 0f) + random.NextFloat(0f, 0.5f);
                spots.Add((at, score, home));
            }
            spots.Sort((p, q) => q.Score.CompareTo(p.Score));
            for (int t = 0; t < near + far; t++)
            {
                bool close = t < near;
                float2 ring = close ? WorldPlanRules.NearRing(size) : WorldPlanRules.FarRing(size);
                bool done = false;
                // No anel dela; sem lugar, mais perto ou mais longe e, por fim, um pouco menos longe das outras.
                for (int pass = 0; pass < 5 && !done; pass++)
                {
                    float2 range = ring + new float2(-60f, 90f) * pass;
                    float apart = WorldPlanRules.TownSeparation * (pass < 3 ? 1f : 0.7f);
                    foreach ((float2 at, _, float home) in spots)
                    {
                        if (home < range.x || home > range.y) continue;
                        bool free = true;
                        foreach (PlanPlace q in places) if (q.IsTown && math.distance(q.Centre, at) < apart) free = false;
                        if (!free) continue;
                        places.Add(new PlanPlace { Shape = new PlaceShape(at, radius), Kind = close ? PlaceKind.NearTown : PlaceKind.FarTown, Sector = -1 });
                        done = true;
                        break;
                    }
                }
            }
        }
    }
}
