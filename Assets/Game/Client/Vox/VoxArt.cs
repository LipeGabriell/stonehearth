using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Hearth.Client
{
    /// <summary>
    /// The voxel art at run time: the shared cozy palette (Resources/Vox/palette.txt), models
    /// (Resources/Vox/&lt;group&gt;/&lt;name&gt;.vox, imported as meshes) and drawing them. A palette
    /// texture has a column per palette entry and four rows of corner shading; villagers get their
    /// own copy with the swappable slots (skin, hair, clothes) repainted.
    /// </summary>
    public static class VoxArt
    {
        static readonly Dictionary<string, Mesh> s_meshes = new Dictionary<string, Mesh>();
        static readonly Dictionary<string, int> s_index = new Dictionary<string, int>();
        static Color32[] s_base;
        static Texture2D s_baseTexture;
        static Material s_material, s_ghost;
        static MaterialPropertyBlock s_props;
        static readonly int BaseMap = Shader.PropertyToID("_BaseMap");

        /// <summary>Brightness of the four shading rows, most enclosed corner first.</summary>
        static readonly float[] Shade = { 0.58f, 0.74f, 0.88f, 1f };

        public static bool Ready => s_material != null;

        /// <summary>Load the palette (no material needed): enough for portraits before the world exists.</summary>
        public static bool EnsureData()
        {
            if (s_base == null)
            {
                LoadPalette();
                s_baseTexture = MakeTexture(s_base, "Vox palette");
            }
            return s_index.Count > 0;
        }

        public static void Init(Material terrain)
        {
            if (s_material != null || terrain == null) return;
            EnsureData();
            s_material = new Material(terrain) { name = "VoxArt (runtime)", hideFlags = HideFlags.DontSave, enableInstancing = true };
            s_material.SetTexture(BaseMap, s_baseTexture);
            s_material.SetColor("_BaseColor", Color.white);
            s_ghost = Hearth.Voxels.SubchunkRenderSystem.CreateTransparent(s_material, new Color(0.85f, 0.95f, 1f, 0.45f), "VoxArt ghost (runtime)");
            s_props = new MaterialPropertyBlock();
        }

        static void LoadPalette()
        {
            s_base = new Color32[256];
            for (int i = 0; i < 256; i++) s_base[i] = new Color32(255, 0, 255, 255);
            TextAsset text = Resources.Load<TextAsset>("Vox/palette");
            if (text == null)
            {
                Debug.LogWarning("Resources/Vox/palette.txt is missing: voxel art has no colours.");
                return;
            }
            foreach (string line in text.text.Split('\n'))
            {
                string l = line.Trim();
                if (l.Length == 0 || l[0] == '#') continue;
                string[] parts = l.Split(' ');
                if (parts.Length < 3 || !int.TryParse(parts[0], out int index) || index < 0 || index > 255) continue;
                s_base[index] = Hex(parts[1]);
                s_index[parts[2]] = index;
            }
        }

        static Color32 Hex(string hex)
        {
            int rgb = System.Convert.ToInt32(hex, 16);
            return new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
        }

        /// <summary>Palette index of a named colour (or -1).</summary>
        public static int Index(string name) => s_index.TryGetValue(name, out int i) ? i : -1;

        static Texture2D MakeTexture(Color32[] palette, string name)
        {
            var texture = new Texture2D(256, VoxMesher.AoLevels, TextureFormat.RGBA32, false)
            {
                name = name,
                filterMode = FilterMode.Bilinear, // smooth shading down a face; u sits on a texel centre
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave,
            };
            var pixels = new Color32[256 * VoxMesher.AoLevels];
            for (int row = 0; row < VoxMesher.AoLevels; row++)
            for (int i = 0; i < 256; i++)
            {
                Color c = palette[i];
                pixels[i + row * 256] = (Color)new Color(c.r * Shade[row], c.g * Shade[row], c.b * Shade[row], 1f);
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, false);
            return texture;
        }

        /// <summary>A palette with some named slots repainted (cached by the caller's key).</summary>
        public static Texture2D Palette(string key, IReadOnlyDictionary<string, Color> slots)
        {
            if (s_palettes.TryGetValue(key, out Texture2D t) && t != null) return t;
            EnsureData();
            var colors = (Color32[])s_base.Clone();
            foreach (var pair in slots)
                if (s_index.TryGetValue(pair.Key, out int i)) colors[i] = pair.Value;
            t = MakeTexture(colors, "Vox palette " + key);
            s_palettes[key] = t;
            return t;
        }

        static readonly Dictionary<string, Texture2D> s_palettes = new Dictionary<string, Texture2D>();
        static readonly Dictionary<Mesh, string> s_paths = new Dictionary<Mesh, string>();

        static readonly Dictionary<string, bool> s_has = new Dictionary<string, bool>();

        /// <summary>Is there a model at this path (asked once; no warning when there is none)?</summary>
        public static bool Has(string path)
        {
            if (s_meshes.TryGetValue(path, out Mesh known)) return known != null;
            if (!s_has.TryGetValue(path, out bool has)) s_has[path] = has = Resources.Load<Mesh>("Vox/" + path) != null;
            return has;
        }

        /// <summary>A model by path under Resources/Vox ("villager/head"); null if missing.</summary>
        public static Mesh Mesh(string path)
        {
            if (s_meshes.TryGetValue(path, out Mesh mesh)) return mesh;
            mesh = Resources.Load<Mesh>("Vox/" + path);
            if (mesh == null) Debug.LogWarning($"Voxel model Resources/Vox/{path}.vox is missing.");
            s_meshes[path] = mesh;
            if (mesh != null) s_paths[mesh] = path;
            return mesh;
        }

        /// <summary>Draw a model with the shared palette, or a villager's palette when given.</summary>
        public static void Draw(Mesh mesh, Matrix4x4 matrix, Texture2D palette = null, bool shadows = true)
        {
            if (mesh == null || s_material == null) return;
            if (Hearth.Voxels.ViewSlice.HidesThingAt(matrix.m13)) return;
            if (ClipProbe.Recording && s_paths.TryGetValue(mesh, out string path)) ClipProbe.Note(path, matrix);
            s_props.SetTexture(BaseMap, palette != null ? palette : s_baseTexture);
            var rp = new RenderParams(s_material)
            {
                matProps = s_props,
                shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off,
                receiveShadows = true,
            };
            Graphics.RenderMesh(rp, mesh, 0, matrix);
        }

        public static void Draw(string path, Matrix4x4 matrix, Texture2D palette = null, bool shadows = true) =>
            Draw(Mesh(path), matrix, palette, shadows);

        /// <summary>Many copies of one model with the shared palette, in batches (trees, bushes).</summary>
        public static void DrawInstanced(Mesh mesh, List<Matrix4x4> matrices)
        {
            if (mesh == null || s_material == null || matrices.Count == 0) return;
            if (ClipProbe.Recording && s_paths.TryGetValue(mesh, out string path))
                foreach (Matrix4x4 m in matrices) ClipProbe.Note(path, m);
            s_props.SetTexture(BaseMap, s_baseTexture);
            var rp = new RenderParams(s_material) { matProps = s_props, shadowCastingMode = ShadowCastingMode.On, receiveShadows = true };
            for (int start = 0; start < matrices.Count; start += 1023)
                Graphics.RenderMeshInstanced(rp, mesh, 0, matrices, Mathf.Min(1023, matrices.Count - start), start);
        }

        /// <summary>A see-through version, for things planned but not built yet.</summary>
        public static void DrawGhost(Mesh mesh, Matrix4x4 matrix)
        {
            if (mesh == null || s_ghost == null) return;
            if (Hearth.Voxels.ViewSlice.HidesThingAt(matrix.m13)) return;
            s_props.SetTexture(BaseMap, s_baseTexture);
            var rp = new RenderParams(s_ghost) { matProps = s_props, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false };
            Graphics.RenderMesh(rp, mesh, 0, matrix);
        }
    }
}
