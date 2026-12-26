using Hearth.Voxels.Geo;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Voxels.Tests
{
    /// <summary>A prancha de um mundo da geração nova, com os mesmos cinco painéis de WorldBoard: relevo sombreado, água,
    /// temperatura, umidade e biomas com os lugares.</summary>
    public static class GeoBoard
    {
        public const int Panels = 5, Gap = 8;

        /// <summary>Os pixels, de baixo para cima, com `side` pixels por painel.</summary>
        public static Color32[] Paint(GeoWorld w, int side)
        {
            int width = Panels * side + (Panels - 1) * Gap;
            var picture = new Color32[width * side];
            for (int i = 0; i < picture.Length; i++) picture[i] = new Color32(24, 22, 20, 255);
            float per = w.Size / (float)side;
            int Id(int x, int z) => math.clamp(x, 0, w.Size - 1) + math.clamp(z, 0, w.Size - 1) * w.Size;
            for (int z = 0; z < side; z++)
            for (int x = 0; x < side; x++)
            {
                float2 g = (new float2(x, z) + 0.5f) * per - 0.5f;
                int i = Id((int)math.round(g.x), (int)math.round(g.y));
                float h = Smooth(w, g);
                float e = 0.75f;
                float slope = (Smooth(w, g + new float2(e, -e)) - Smooth(w, g + new float2(-e, e))) / (2f * e * w.Cell);
                float light = math.clamp(1f - slope * 1.15f, 0.35f, 1.45f);
                bool sea = w.Height[i] < 0f, wet = !sea && w.Water[i] > w.Height[i];
                float3 water = sea ? math.lerp(new float3(.24f, .45f, .66f), new float3(.12f, .24f, .44f), math.saturate(-w.Height[i] / 26f))
                    : w.River[i] > 0f ? new float3(.16f, .4f, .8f) : new float3(.22f, .52f, .85f);
                bool any = sea || wet;
                Put(0, any ? water : Relief(h) * light);
                Put(1, any ? water : math.lerp(new float3(.94f), Relief(h), .22f) * (0.8f + 0.2f * light));
                Put(2, any ? water * .85f : Ramp(w.Temperature[i], new float3(.2f, .35f, .85f), new float3(.92f, .92f, .85f), new float3(.85f, .25f, .12f)) * light);
                Put(3, any ? water * .85f : Ramp(w.Humidity[i], new float3(.78f, .6f, .3f), new float3(.85f, .87f, .75f), new float3(.05f, .45f, .4f)) * light);
                Put(4, any ? water : Land(w, i, h) * light);

                void Put(int panel, float3 c)
                {
                    c = math.saturate(c) * 255f;
                    picture[panel * (side + Gap) + x + z * width] = new Color32((byte)c.x, (byte)c.y, (byte)c.z, 255);
                }
            }
            // Os rios, pela linha do meio deles: num painel menor que o mapa os finos se perderiam.
            for (int i = 0; i < w.Line.Length; i++)
            {
                if (w.Line[i] == 0 || w.Water[i] <= w.Height[i]) continue;
                int2 at = (int2)((new float2(i % w.Size, i / w.Size) + 0.5f) / per);
                if (math.any(at < 0) || math.any(at >= side)) continue;
                for (int panel = 0; panel < Panels; panel++) picture[panel * (side + Gap) + at.x + at.y * width] = new Color32(41, 102, 204, 255);
            }
            return picture;
        }

        /// <summary>O berço de perto: `side` pixels para um quadrado de tantos blocos em volta do meio dele, com relevo, água,
        /// mata, pedra e a borda do berço.</summary>
        public static Color32[] Home(GeoWorld w, int side, float blocks)
        {
            var picture = new Color32[side * side];
            float per = blocks / side;
            float2 from = w.Plan.Cradle - blocks * 0.5f;
            for (int z = 0; z < side; z++)
            for (int x = 0; x < side; x++)
            {
                float2 p = from + (new float2(x, z) + 0.5f) * per, g = p / w.Cell - 0.5f;
                int2 c = math.clamp((int2)math.round(g), 0, w.Size - 1);
                int i = c.x + c.y * w.Size;
                float h = Smooth(w, g), slope = (Smooth(w, g + new float2(.6f, -.6f)) - Smooth(w, g - new float2(.6f, -.6f))) / (1.2f * w.Cell);
                float light = math.clamp(1f - slope * 1.3f, 0.35f, 1.5f);
                float3 k = w.Biome[i] == (byte)GeoBiome.Sea ? new float3(.2f, .4f, .62f) : w.Water[i] > w.Height[i] ? new float3(.2f, .48f, .86f) : Land(w, i, h) * light;
                if (w.Biome[i] != (byte)GeoBiome.Sea && w.Water[i] <= w.Height[i])
                {
                    // As curvas de nível dos patamares.
                    float level = h / 6f;
                    if (math.abs(level - math.round(level)) < 0.035f) k *= 0.86f;
                    if (w.Rock[i] > 128) k = new float3(.62f, .6f, .57f) * light;
                    uint dot = math.hash(new int2((int)(p.x / 7f), (int)(p.y / 7f)));
                    float2 at = (math.floor(p / 7f) + 0.3f + new float2(dot & 7u, (dot >> 3) & 7u) * 0.055f) * 7f;
                    if (((dot >> 8) & 255u) < w.Woods[i] * 0.8f && math.distance(p, at) < 2.7f) k = new float3(.12f, .33f, .13f) * light;
                }
                if (math.abs(math.distance(p, w.Plan.Cradle) - w.Plan.CradleRadius) < per * 0.6f) k = math.lerp(k, new float3(1f, .95f, .3f), .6f);
                k = math.saturate(k) * 255f;
                picture[x + z * side] = new Color32((byte)k.x, (byte)k.y, (byte)k.z, 255);
            }
            return picture;
        }

        static float Smooth(GeoWorld w, float2 g)
        {
            var c = (int2)math.floor(g);
            float2 f = g - c;
            float H(int x, int z) => math.max(0f, w.Height[math.clamp(x, 0, w.Size - 1) + math.clamp(z, 0, w.Size - 1) * w.Size]);
            return math.lerp(math.lerp(H(c.x, c.y), H(c.x + 1, c.y), f.x), math.lerp(H(c.x, c.y + 1), H(c.x + 1, c.y + 1), f.x), f.y);
        }

        static float3 Relief(float h)
        {
            float3 low = new float3(.36f, .56f, .31f), hill = new float3(.72f, .74f, .45f), range = new float3(.58f, .43f, .3f), top = new float3(.9f, .89f, .88f);
            return h < 26f ? math.lerp(low, hill, h / 26f) : h < 62f ? math.lerp(hill, range, (h - 26f) / 36f) : math.lerp(range, top, math.saturate((h - 62f) / 50f));
        }

        static float3 Ramp(float v, float3 low, float3 middle, float3 high) =>
            v < 0.5f ? math.lerp(low, middle, math.saturate(v * 2f)) : math.lerp(middle, high, math.saturate(v * 2f - 1f));

        static float3 Land(GeoWorld w, int i, float h)
        {
            var biome = (GeoBiome)w.Biome[i];
            float3 c = biome == GeoBiome.Desert ? new float3(.9f, .78f, .45f) : biome == GeoBiome.Cold ? new float3(.62f, .8f, .85f)
                : math.lerp(new float3(.55f, .7f, .33f), new float3(.3f, .56f, .27f), math.saturate((w.Humidity[i] - .3f) / .4f));
            if (h > 66f) c = math.lerp(c, new float3(.55f), .6f);
            if (h > 78f && biome == GeoBiome.Cold) c = new float3(.97f, .98f, 1f);
            return (GeoPlace)w.Place[i] switch
            {
                GeoPlace.Crater => new float3(.92f, .3f, .06f),
                GeoPlace.Volcano => new float3(.24f, .21f, .23f),
                GeoPlace.Ash => math.lerp(c, new float3(.42f, .4f, .4f), .85f),
                GeoPlace.Swamp => new float3(.38f, .33f, .19f),
                GeoPlace.Forest => new float3(.1f, .36f, .19f),
                GeoPlace.Massif => h > 78f ? new float3(.97f, .98f, 1f) : math.lerp(c, new float3(.72f, .78f, .9f), .55f),
                _ => c,
            };
        }
    }
}

namespace Hearth.Voxels.Tests
{
    /// <summary>O mundo novo já em blocos, visto de cima: um pixel por bloco, com a luz dos degraus.</summary>
    public static class GeoBlockBoard
    {
        public static UnityEngine.Color32[] Paint(in GeoBlocks b, int2 from, int side)
        {
            var picture = new UnityEngine.Color32[side * side];
            for (int z = 0; z < side; z++)
            for (int x = 0; x < side; x++)
            {
                int2 c = from + new int2(x, z);
                int i = b.Index(c);
                int g = b.Ground[i], w = b.Water[i];
                ushort cover = b.Cover[i];
                float3 k;
                if (w > g)
                {
                    int depth = w - g;
                    k = w <= WorldMap.SeaWaterTop ? new float3(.2f, .42f, .66f) - math.min(depth, 20) * 0.012f : new float3(.3f, .6f, .9f) - depth * 0.07f;
                    if ((cover & GeoBlocks.Ford) != 0) k = new float3(.5f, .7f, .8f);
                    int down = math.min(math.min(Top(b, c + new int2(1, 0)), Top(b, c - new int2(1, 0))), math.min(Top(b, c + new int2(0, 1)), Top(b, c - new int2(0, 1))));
                    if (w > WorldMap.SeaWaterTop && down < w) k = new float3(.95f, .97f, 1f); // a água cai aqui
                }
                else
                {
                    Biome biome = GeoBlocks.BiomeOf(cover);
                    k = biome == Biome.Desert ? new float3(.9f, .78f, .45f) : biome == Biome.Cold ? new float3(.66f, .82f, .86f) : new float3(.45f, .68f, .33f);
                    k = GeoBlocks.PlaceOf(cover) switch
                    {
                        GeoPlace.Swamp => new float3(.4f, .35f, .2f), GeoPlace.Forest => new float3(.2f, .45f, .24f), GeoPlace.Volcano => new float3(.27f, .24f, .26f),
                        GeoPlace.Crater => new float3(.9f, .35f, .1f), GeoPlace.Ash => new float3(.45f, .43f, .43f), _ => k,
                    };
                    if ((cover & GeoBlocks.Beach) != 0) k = new float3(.93f, .88f, .66f);
                    if (g >= TerrainRock || (cover & (GeoBlocks.Rock | GeoBlocks.Stone)) != 0) k = new float3(.62f, .61f, .6f);
                    if (biome == Biome.Cold && g >= 62) k = new float3(.97f, .98f, 1f);
                    uint tree = math.hash(c / 5);
                    if ((tree & 255u) < GeoBlocks.WoodsOf(cover) * 26u && math.all(math.abs(c % 5 - 2) <= 1)) k = new float3(.13f, .34f, .14f);
                    k *= 0.62f + 0.012f * math.min(45, g + 13);
                    int rise = Top(b, c + new int2(-1, 1)) - g, fall = g - Top(b, c + new int2(1, -1));
                    k *= math.clamp(1f - 0.11f * math.max(0, fall) + 0.05f * math.max(0, rise), 0.35f, 1.3f);
                    k *= math.clamp(1f - 0.09f * math.max(0, rise), 0.4f, 1f);
                }
                k = math.saturate(k) * 255f;
                picture[x + z * side] = new UnityEngine.Color32((byte)k.x, (byte)k.y, (byte)k.z, 255);
            }
            return picture;
        }

        const int TerrainRock = 56;
        static int Top(in GeoBlocks b, int2 c) { int i = b.Index(c); return math.max(b.Ground[i], b.Water[i]); }
    }
}
