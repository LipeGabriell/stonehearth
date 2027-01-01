using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// A prancha de um mundo, para julgar com os olhos se um lugar de verdade seria assim: relevo sombreado, água,
    /// temperatura, umidade e biomas, lado a lado, do mesmo mapa. O contorno dos lugares da planta vem da forma deles.
    /// </summary>
    public static class WorldBoard
    {
        public const int Side = 640, Panels = 5, Gap = 8;
        public static int Width => Panels * Side + (Panels - 1) * Gap;

        /// <summary>Os pixels da prancha, de baixo para cima (o norte em cima).</summary>
        public static Color32[] Paint(in WorldMap map, in TerrainContext ctx)
        {
            var picture = new Color32[Width * Side];
            for (int i = 0; i < picture.Length; i++) picture[i] = new Color32(24, 22, 20, 255);
            float step = map.Size.x * WorldMap.CellSize / (float)Side;
            var columns = new TerrainColumn[Side * Side];
            int whole = math.max(1, (int)step);
            // A grade do gerador anda em passos inteiros: amostra nela e lê o ponto mais perto.
            int2 count = map.Size * WorldMap.CellSize / whole;
            using (NativeArray<TerrainColumn> grid = TerrainPreview.ComputeColumns(ctx, int2.zero, count, whole, Allocator.TempJob))
                for (int z = 0; z < Side; z++)
                for (int x = 0; x < Side; x++)
                {
                    int2 g = math.min((int2)(new float2(x, z) * step / whole), count - 1);
                    columns[x + z * Side] = grid[g.x + g.y * count.x];
                }
            TerrainColumn At(int x, int z) => columns[math.clamp(x, 0, Side - 1) + math.clamp(z, 0, Side - 1) * Side];

            for (int z = 0; z < Side; z++)
            for (int x = 0; x < Side; x++)
            {
                TerrainColumn c = At(x, z);
                float2 p = (new float2(x, z) + 0.5f) * step;
                // Luz do noroeste, sobre o chão (ou a flor d'água).
                float slope = (Top(At(x + 1, z - 1)) - Top(At(x - 1, z + 1))) / step;
                float light = math.clamp(1f - slope * 0.35f, 0.45f, 1.35f);
                TerrainGenerator.ClimateAt(p, c.Surface, 0f, ctx, out float temperature, out float humidity, out _);
                float3 water = c.Surface < WorldMap.SeaLevel ? new float3(.16f, .3f, .5f) : new float3(.18f, .42f, .78f);

                Put(0, c.HasWater ? water : Relief(c.Surface) * light);
                Put(1, c.HasWater ? water : math.lerp(new float3(.93f), Relief(c.Surface), .25f) * (0.75f + 0.25f * light));
                Put(2, c.HasWater ? water * .8f : Ramp(temperature, new float3(.2f, .35f, .85f), new float3(.92f, .92f, .85f), new float3(.85f, .25f, .12f)) * light);
                Put(3, c.HasWater ? water * .8f : Ramp(humidity, new float3(.78f, .6f, .3f), new float3(.85f, .87f, .75f), new float3(.05f, .45f, .4f)) * light);
                Put(4, (c.HasWater ? water : Biomes(c)) * (c.HasWater ? 1f : light));

                void Put(int panel, float3 colour) => picture[panel * (Side + Gap) + x + z * Width] = (Color)new Color(math.saturate(colour.x), math.saturate(colour.y), math.saturate(colour.z));
            }

            // Água: os rios pela vazão, e a nascente de cada um.
            var fed = new bool[map.Height.Length];
            for (int i = 0; i < fed.Length; i++) if (map.IsRiver(i)) fed[map.Downstream[i]] = true;
            for (int i = 0; i < fed.Length; i++)
            {
                if (!map.IsRiver(i)) continue;
                TerrainGenerator.RiverSegment(map, i, ctx.SeedOffset, out float2 a, out float2 b);
                for (int k = 0; k <= 8; k++) Dot(1, math.lerp(a, b, k / 8f), (int)math.round(math.log2(map.Flow[i] / map.MinRiverFlow + 1f) * 0.6f), new Color32(20, 70, 170, 255));
                if (!fed[i]) Dot(1, a, 2, map.Height[i] < SenseRules.SourceHeight ? new Color32(220, 30, 30, 255) : new Color32(20, 150, 60, 255));
            }
            // O contorno dos lugares, em todos os painéis.
            foreach (PlanPlace q in map.Plan)
            {
                if (q.IsTown) { for (int panel = 0; panel < Panels; panel++) Dot(panel, q.Centre, 3, new Color32(255, 140, 0, 255)); continue; }
                var ink = q.Kind == PlaceKind.Cradle ? new Color32(255, 235, 60, 255) : new Color32(30, 10, 10, 255);
                int2 lo = math.max((int2)((q.Centre - q.Shape.Reach) / step) - 2, 0), hi = math.min((int2)((q.Centre + q.Shape.Reach) / step) + 2, Side - 2);
                for (int z = lo.y; z <= hi.y; z++)
                for (int x = lo.x; x <= hi.x; x++)
                {
                    bool here = q.Shape.Contains(new float2(x, z) * step);
                    if (here == q.Shape.Contains(new float2(x + 1, z) * step) && here == q.Shape.Contains(new float2(x, z + 1) * step)) continue;
                    for (int panel = 0; panel < Panels; panel++) picture[panel * (Side + Gap) + x + z * Width] = ink;
                }
            }
            return picture;

            void Dot(int panel, float2 at, int r, Color32 ink)
            {
                int2 m = (int2)(at / step);
                for (int dz = -r; dz <= r; dz++)
                for (int dx = -r; dx <= r; dx++)
                    if (math.all(m + new int2(dx, dz) >= 0) && math.all(m + new int2(dx, dz) < Side))
                        picture[panel * (Side + Gap) + m.x + dx + (m.y + dz) * Width] = ink;
            }
        }

        static float Top(in TerrainColumn c) => math.max(c.Surface, c.HasWater ? c.WaterTop : c.Surface);

        /// <summary>A cor da altura: baixada verde, colina clara, serra parda, alto cinza.</summary>
        static float3 Relief(int h)
        {
            float3 low = new float3(.35f, .55f, .3f), hill = new float3(.72f, .74f, .45f), range = new float3(.58f, .43f, .3f), top = new float3(.86f, .85f, .84f);
            return h < 24 ? math.lerp(low, hill, math.saturate((h + 13f) / 37f)) : h < 60 ? math.lerp(hill, range, (h - 24f) / 36f) : math.lerp(range, top, math.saturate((h - 60f) / 50f));
        }

        static float3 Ramp(float v, float3 low, float3 middle, float3 high) =>
            v < 0.5f ? math.lerp(low, middle, math.saturate(v * 2f)) : math.lerp(middle, high, math.saturate(v * 2f - 1f));

        static float3 Biomes(in TerrainColumn c)
        {
            float3 colour = c.Volcano == VolcanoShape.Crater ? new float3(.9f, .25f, .05f) : c.Volcano == VolcanoShape.Cone ? new float3(.22f, .2f, .22f)
                : c.Volcano == VolcanoShape.Ring ? new float3(.42f, .4f, .4f) : c.Swamp != 0 ? new float3(.38f, .32f, .18f)
                : c.SnowCap ? new float3(.97f, .98f, 1f)
                : c.Beach ? new float3(.95f, .9f, .7f)
                : c.Biome == Biome.Desert ? new float3(.9f, .78f, .45f) : c.Biome == Biome.Cold ? new float3(.62f, .8f, .85f)
                : c.Mossy ? new float3(.12f, .38f, .2f) : new float3(.42f, .66f, .3f);
            return c.Rocky && !c.SnowCap && c.Volcano == 0 ? math.lerp(colour, new float3(.55f), .6f) : colour;
        }
    }
}
