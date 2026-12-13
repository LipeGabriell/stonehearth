using Hearth.Voxels;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Client
{
    /// <summary>
    /// The current, as the water's look sees it: a small texture over the whole world, a texel a map
    /// cell, holding which way and how fast the river there runs (bigger rivers faster); still water
    /// (lakes, the sea, the land) none. The water shader slides its ripples and flecks of foam along
    /// it, in half-block steps. Made once a world (it costs a few milliseconds).
    /// </summary>
    public static class WaterFlowMap
    {
        static readonly int FlowTex = Shader.PropertyToID("_WaterFlow"), FlowSize = Shader.PropertyToID("_WaterFlowSize");
        static Texture2D s_texture;
        static ulong s_seed;
        static int2 s_size;
        static bool s_made;

        /// <summary>Most speed, in voxels a second (the texture holds -Most..Most).</summary>
        const float Most = 4f;

        public static void Ensure(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(VoxelWorldConfig), typeof(WorldMapData));
            if (q.IsEmpty) { if (s_made) Shader.SetGlobalVector(FlowSize, Vector4.zero); s_made = false; return; }
            VoxelWorldConfig config = q.GetSingleton<VoxelWorldConfig>();
            WorldMap map = q.GetSingleton<WorldMapData>().Map;
            if (s_made && s_seed == config.Seed && s_size.Equals(map.Size)) return;
            s_seed = config.Seed;
            s_size = map.Size;
            s_made = true;
            if (s_texture == null || s_texture.width != map.Size.x || s_texture.height != map.Size.y)
            {
                if (s_texture != null) Object.Destroy(s_texture);
                s_texture = new Texture2D(map.Size.x, map.Size.y, TextureFormat.RGBA32, false, true)
                {
                    name = "Water flow", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave,
                };
            }
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            var pixels = new Color32[map.Size.x * map.Size.y];
            for (int i = 0; i < pixels.Length; i++)
            {
                float2 flow = float2.zero;
                if (map.IsRiver(i) && map.Downstream[i] >= 0 && !map.IsSea(i))
                {
                    TerrainGenerator.RiverSegment(map, i, ctx.SeedOffset, out float2 a, out float2 b);
                    float speed = math.clamp(0.8f + math.sqrt(map.Flow[i]) * 0.08f, 0.8f, 3f);
                    flow = math.normalizesafe(b - a) * speed;
                }
                pixels[i] = new Color32(Encode(flow.x), Encode(flow.y), 0, 255);
            }
            s_texture.SetPixels32(pixels);
            s_texture.Apply(false);
            Shader.SetGlobalTexture(FlowTex, s_texture);
            Shader.SetGlobalVector(FlowSize, new Vector4(map.Size.x * WorldMap.CellSize, map.Size.y * WorldMap.CellSize, Most, 1f));
        }

        static byte Encode(float v) => (byte)math.clamp(math.round((v / Most * 0.5f + 0.5f) * 255f), 0f, 255f);
    }
}
