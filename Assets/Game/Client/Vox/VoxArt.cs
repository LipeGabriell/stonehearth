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
        static Material s_material, s_ghost, s_ghostBad;
        static MaterialPropertyBlock s_props;
        static readonly int BaseMap = Shader.PropertyToID("_BaseMap");

        /// <summary>Brightness of the four shading rows, most enclosed corner first.</summary>
        static readonly float[] Shade = { 0.58f, 0.74f, 0.88f, 1f };

        internal static Texture2D BasePalette => s_baseTexture;

        /// <summary>Enquanto não é null, Draw não desenha: anota aqui o que desenharia (a transformação do Druida
        /// parte dos voxels do aldeão como ele está).</summary>
        internal static List<(Mesh mesh, Matrix4x4 matrix, Texture2D palette)> Collect;

        /// <summary>O material dos modelos com outra textura no lugar da paleta.</summary>
        internal static Material MaterialWith(Texture2D texture, string name)
        {
            var m = new Material(s_material) { name = name, hideFlags = HideFlags.DontSave };
            m.SetTexture(BaseMap, texture);
            return m;
        }

        /// <summary>As 256 cores de uma paleta (null: a de todos), sem sombra.</summary>
        internal static Color32[] Colors(Texture2D palette)
        {
            EnsureData();
            if (palette == null || palette == s_baseTexture) return s_base;
            var colors = new Color32[256];
            System.Array.Copy(palette.GetPixels32(), 256 * (VoxMesher.AoLevels - 1), colors, 0, 256);
            return colors;
        }
        public static bool Ready => s_material != null;
        /// <summary>O material dos modelos, para quem desenha uma malha dobrada na placa de vídeo (SkinnedBody).</summary>
        public static Material Material => s_material;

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
            RenderPipelineManager.beginContextRendering += (context, cameras) => Flush();
            EnsureData();
            s_material = new Material(terrain) { name = "VoxArt (runtime)", hideFlags = HideFlags.DontSave, enableInstancing = true };
            s_material.SetTexture(BaseMap, s_baseTexture);
            s_material.SetTexture(Hearth.Voxels.NightPalette.MapId, null); // the terrain's night colours are its own
            s_plants = new MaterialPropertyBlock();
            s_nightPlants = NightTexture(s_base);
            s_material.SetColor("_BaseColor", Color.white);
            s_ghost = Hearth.Voxels.SubchunkRenderSystem.CreateTransparent(s_material, new Color(0.85f, 0.95f, 1f, 0.45f), "VoxArt ghost (runtime)");
            s_ghostBad = Hearth.Voxels.SubchunkRenderSystem.CreateTransparent(s_material, new Color(1f, 0.45f, 0.4f, 0.5f), "VoxArt ghost, does not fit (runtime)");
            s_props = new MaterialPropertyBlock();
            Highlight.Init();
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

        // ---- batching: every model drawn this frame waits in a list by mesh, palette kind and
        // shadows, and goes in one instanced draw (up to 1023 copies a call) just before the frame
        // is rendered. The villagers' own palettes sit in one atlas, a slot each, the slot passed
        // per copy (the Block Lit shader's _PALETTE_ATLAS), so the same part of everyone goes
        // together: one draw for all the hands, one for all the heads.

        /// <summary>A palette's slot in the atlas is this many texel rows: the four shading rows and
        /// a copy of the first and last on either side (smooth shading never reaches the next slot).
        /// Matches PALETTE_SLOT_ROWS and PALETTE_SLOTS in BlockLitForwardPass.hlsl.</summary>
        const int SlotRows = 6, Slots = 512; // 22/12: 100 na vila mais as cidades, cada troca de ofício uma paleta (era 128)
        static Texture2D s_atlas;
        static Material s_atlasMaterial;
        static MaterialPropertyBlock s_atlasProps;
        static bool s_atlasDirty;
        static readonly Dictionary<Texture2D, int> s_slots = new Dictionary<Texture2D, int>();
        static readonly int PaletteRow = Shader.PropertyToID("_PaletteRow");
        static readonly float[] s_rows = new float[MostCopies];

        struct BatchKey : System.IEquatable<BatchKey>
        {
            public Mesh Mesh;
            public bool Shadows, Atlas;
            public bool Equals(BatchKey o) => Mesh == o.Mesh && Shadows == o.Shadows && Atlas == o.Atlas;
            public override bool Equals(object o) => o is BatchKey k && Equals(k);
            public override int GetHashCode() => (Mesh != null ? Mesh.GetHashCode() : 0) * 4 + (Shadows ? 2 : 0) + (Atlas ? 1 : 0);
        }

        sealed class Batch
        {
            /// <summary>A caixa do modelo (para a sombra que ele faz na luz do fogo).</summary>
            public Bounds Box;
            public readonly List<Matrix4x4> Matrices = new List<Matrix4x4>();
            public readonly List<float> Slots = new List<float>();
        }

        static readonly Dictionary<BatchKey, Batch> s_batches = new Dictionary<BatchKey, Batch>();
        static int s_collecting = -1, s_flushed = -1;

        /// <summary>The palette's slot in the atlas (copied in the first time), or -1 if it is full.</summary>
        static int SlotOf(Texture2D palette)
        {
            if (s_slots.TryGetValue(palette, out int slot)) return slot;
            if (s_slots.Count >= Slots || !palette.isReadable) return -1;
            if (s_atlas == null)
            {
                s_atlas = new Texture2D(256, Slots * SlotRows, TextureFormat.RGBA32, false)
                {
                    name = "Villager palettes", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave,
                };
                s_atlasMaterial = new Material(s_material) { name = "VoxArt atlas (runtime)", hideFlags = HideFlags.DontSave, enableInstancing = true };
                s_atlasMaterial.SetTexture(BaseMap, s_atlas);
                s_atlasMaterial.EnableKeyword("_PALETTE_ATLAS");
                s_atlasProps = new MaterialPropertyBlock();
            }
            slot = s_slots.Count;
            Color32[] source = palette.GetPixels32();
            int rows = source.Length / 256;
            var block = new Color32[256 * SlotRows];
            for (int r = 0; r < SlotRows; r++)
            {
                int from = Mathf.Clamp(r - 1, 0, rows - 1);
                System.Array.Copy(source, from * 256, block, r * 256, 256);
            }
            s_atlas.SetPixels32(0, slot * SlotRows, 256, SlotRows, block);
            s_atlasDirty = true;
            s_slots[palette] = slot;
            return slot;
        }

        /// <summary>Draw a model with the shared palette, or a villager's palette when given (in this
        /// frame's batches; see Flush).</summary>
        public static void Draw(Mesh mesh, Matrix4x4 matrix, Texture2D palette = null, bool shadows = true)
        {
            if (mesh == null || s_material == null) return;
            if (Collect != null) { Collect.Add((mesh, matrix, palette)); return; }
            if (Hearth.Voxels.ViewSlice.HidesThingAt(matrix.m13)) return;
            bool own = palette != null && palette != s_baseTexture;
            if (Into != null && !own) { Into.Add(mesh, matrix, shadows); return; }
            if (Highlight.Capturing) Highlight.Add(mesh, matrix);
            if (ClipProbe.Recording) Note(mesh, matrix);
            int slot = own ? SlotOf(palette) : -2;
            if (slot == -1)
            {
                // The atlas is full (a great many villagers): this one goes on its own.
                s_props.SetTexture(BaseMap, palette);
                Graphics.RenderMesh(new RenderParams(s_material) { matProps = s_props, shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off, receiveShadows = true }, mesh, 0, matrix);
                Hearth.Voxels.DrawCounts.Parts++;
                return;
            }
            Collecting();
            var key = new BatchKey { Mesh = mesh, Shadows = shadows, Atlas = slot >= 0 };
            if (!s_batches.TryGetValue(key, out Batch batch)) s_batches[key] = batch = new Batch { Box = mesh.bounds };
            batch.Matrices.Add(matrix);
            if (slot >= 0) batch.Slots.Add(slot);
            Hearth.Voxels.DrawCounts.Parts++;
        }

        static readonly Unity.Profiling.ProfilerMarker s_marker = new Unity.Profiling.ProfilerMarker("Hearth.VoxArt.Render");

        /// <summary>A frame whose lists were never drawn (nothing rendered it): they start again.</summary>
        static void Collecting()
        {
            int frame = Time.frameCount;
            if (s_collecting == frame) return;
            if (s_collecting != s_flushed) ClearBatches();
            s_collecting = frame;
        }

        static void ClearBatches()
        {
            foreach (Batch b in s_batches.Values) { b.Matrices.Clear(); b.Slots.Clear(); }
            s_stills.Clear();
            s_swaying.Clear();
        }

        /// <summary>Enquanto não é null, o que Draw desenharia fica guardado aqui (Stills.Same).</summary>
        internal static Stills Into;

        static readonly List<Stills> s_stills = new List<Stills>();
        static readonly List<SwaySet> s_swaying = new List<SwaySet>();

        /// <summary>As coisas paradas entram neste quadro, das listas que já têm prontas.</summary>
        internal static void Show(Stills stills)
        {
            if (s_material == null) return;
            Collecting();
            if (!s_stills.Contains(stills)) s_stills.Add(stills);
        }

        /// <summary>O que balança entra neste quadro; as matrizes ficam prontas até Flush.</summary>
        internal static void Show(SwaySet set)
        {
            if (s_material == null) return;
            Collecting();
            if (!s_swaying.Contains(set)) s_swaying.Add(set);
            if (!ClipProbe.Recording) return;
            foreach (SwaySet.Kind kind in set.Kinds)
                for (int i = 0; i < kind.Matrices.Length; i++) Note(kind.Mesh, kind.Matrices[i]);
        }

        internal static void Forget(SwaySet set) => s_swaying.Remove(set);

        internal static void Note(Mesh mesh, Matrix4x4 matrix)
        {
            if (s_paths.TryGetValue(mesh, out string path)) ClipProbe.Note(path, matrix);
        }

        /// <summary>Everything drawn this frame, each model in instanced draws (called just before
        /// the frame renders).</summary>
        public static void Flush()
        {
            if (s_material == null) return;
            using var _ = s_marker.Auto();
            if (s_atlasDirty && s_atlas != null) { s_atlas.Apply(false, false); s_atlasDirty = false; }
            if (FireLights.WantsBoxes)
            {
                foreach (KeyValuePair<BatchKey, Batch> pair in s_batches)
                    if (pair.Key.Shadows && pair.Value.Matrices.Count > 0) FireLights.Boxes(pair.Value.Box, pair.Value.Matrices);
                foreach (Stills stills in s_stills)
                    foreach (Stills.Pile pile in stills.Piles)
                        if (pile.Shadows && pile.Matrices.Count > 0) FireLights.Boxes(pile.Box, pile.Matrices);
                foreach (SwaySet set in s_swaying)
                    if (!set.Plants)
                        foreach (SwaySet.Kind kind in set.Kinds) FireLights.Boxes(kind.Box, kind.Matrices.AsArray());
                FireLights.SendBoxes();
            }
            foreach (KeyValuePair<BatchKey, Batch> pair in s_batches)
            {
                Batch b = pair.Value;
                int count = b.Matrices.Count;
                if (count == 0) continue;
                var rp = new RenderParams(pair.Key.Atlas ? s_atlasMaterial : s_material)
                {
                    shadowCastingMode = pair.Key.Shadows ? ShadowCastingMode.On : ShadowCastingMode.Off,
                    receiveShadows = true,
                };
                for (int start = 0; start < count; start += MostCopies)
                {
                    int n = Mathf.Min(MostCopies, count - start);
                    if (pair.Key.Atlas)
                    {
                        for (int i = 0; i < n; i++) s_rows[i] = b.Slots[start + i];
                        s_atlasProps.SetFloatArray(PaletteRow, s_rows);
                        rp.matProps = s_atlasProps;
                    }
                    Graphics.RenderMeshInstanced(rp, pair.Key.Mesh, 0, b.Matrices, n, start);
                    Hearth.Voxels.DrawCounts.Batches++;
                }
                b.Matrices.Clear();
                b.Slots.Clear();
            }
            foreach (Stills stills in s_stills)
                foreach (Stills.Pile pile in stills.Piles)
                {
                    var rp = new RenderParams(s_material) { shadowCastingMode = pile.Shadows ? ShadowCastingMode.On : ShadowCastingMode.Off, receiveShadows = true };
                    for (int start = 0, count = pile.Matrices.Count; start < count; start += MostCopies)
                    {
                        Graphics.RenderMeshInstanced(rp, pile.Mesh, 0, pile.Matrices, Mathf.Min(MostCopies, count - start), start);
                        Hearth.Voxels.DrawCounts.Batches++;
                    }
                }
            s_stills.Clear();
            foreach (SwaySet set in s_swaying)
            {
                var rp = new RenderParams(s_material) { matProps = set.Plants ? PlantColours() : null, shadowCastingMode = ShadowCastingMode.On, receiveShadows = true };
                foreach (SwaySet.Kind kind in set.Kinds)
                {
                    var matrices = kind.Matrices.AsArray().Reinterpret<Matrix4x4>();
                    for (int start = 0; start < matrices.Length; start += MostCopies)
                    {
                        Graphics.RenderMeshInstanced(rp, kind.Mesh, 0, matrices, Mathf.Min(MostCopies, matrices.Length - start), start);
                        Hearth.Voxels.DrawCounts.Batches++;
                    }
                }
            }
            s_swaying.Clear();
            s_flushed = s_collecting;
        }

        /// <summary>Most copies of a model in one instanced draw.</summary>
        const int MostCopies = 1023;

        /// <summary>A paleta da vegetação agora: seca ou não, e as cores dela à noite.</summary>
        static MaterialPropertyBlock PlantColours()
        {
            s_plants.SetTexture(BaseMap, s_dryness > 0f && s_dryTexture != null ? s_dryTexture : s_baseTexture);
            if (s_nightPlants != null) s_plants.SetTexture(Hearth.Voxels.NightPalette.MapId, s_nightPlants);
            return s_plants;
        }

        public static void Draw(string path, Matrix4x4 matrix, Texture2D palette = null, bool shadows = true) =>
            Draw(Mesh(path), matrix, palette, shadows);

        /// <summary>A paleta inteira multiplicada por uma cor (o lobo espiritual).</summary>
        public static Texture2D Tinted(Color by, string name)
        {
            Color32[] px = s_baseTexture.GetPixels32();
            for (int i = 0; i < px.Length; i++)
            {
                Color c = px[i];
                px[i] = new Color(Mathf.Min(1f, c.r * by.r), Mathf.Min(1f, c.g * by.g), Mathf.Min(1f, c.b * by.b), c.a);
            }
            Texture2D made = Object.Instantiate(s_baseTexture);
            made.name = name;
            made.SetPixels32(px);
            made.Apply(false, false);
            return made;
        }

        static Texture2D s_dryTexture, s_nightPlants;
        static MaterialPropertyBlock s_plants;

        /// <summary>As cores da vegetação à noite (NightPalette): só os SwaySet de plantas as usam.</summary>
        static Texture2D NightTexture(Color32[] day)
        {
            var colors = (Color32[])day.Clone();
            foreach (var pair in s_index) colors[pair.Value] = Hearth.Voxels.NightPalette.Plant(pair.Key, colors[pair.Value]);
            return MakeTexture(colors, "Vox palette, plants at night");
        }

        static float s_dryness;

        /// <summary>
        /// A vegetação (os SwaySet de plantas: árvores, moitas, tufos) acompanha a secura:
        /// os verdes da paleta dela vão para a palha, os do pinheiro bem menos; flor, fruta e casca ficam.
        /// A paleta de todos os outros modelos não muda.
        /// </summary>
        public static void SetDryness(float dry)
        {
            dry = Mathf.Clamp01(dry);
            if (dry == s_dryness || (Mathf.Abs(dry - s_dryness) < 0.03f && dry > 0f && dry < 1f)) return;
            s_dryness = dry;
            if (!EnsureData()) return;
            if (dry <= 0f)
            {
                if (s_nightPlants != null) { Object.Destroy(s_nightPlants); s_nightPlants = NightTexture(s_base); }
                return;
            }
            var colors = (Color32[])s_base.Clone();
            var straw = new Color(0.80f, 0.66f, 0.36f);
            foreach (var pair in s_index)
            {
                Color c = s_base[pair.Value];
                if (c.g <= c.r * 1.03f || c.g <= c.b * 1.08f || pair.Key.StartsWith("SAGE") || pair.Key.StartsWith("SHIRT")) continue; // só os verdes de folha
                float amount = pair.Key.StartsWith("PINE") ? 0.3f : pair.Key.StartsWith("LEAF") ? 0.8f : 0.62f;
                float light = Mathf.Max(c.r, c.g, c.b) / 0.8f * 1.08f;
                colors[pair.Value] = Color.Lerp(c, new Color(straw.r * light, straw.g * light, straw.b * light, 1f), amount * dry);
            }
            if (s_nightPlants != null)
            {
                Texture2D night = NightTexture(colors);
                s_nightPlants.SetPixels32(night.GetPixels32());
                s_nightPlants.Apply(false, false);
                Object.Destroy(night);
            }
            Texture2D made = MakeTexture(colors, "Vox palette, dry plants");
            if (s_dryTexture == null) { s_dryTexture = made; return; }
            s_dryTexture.SetPixels32(made.GetPixels32());
            s_dryTexture.Apply(false, false);
            Object.Destroy(made);
        }

        /// <summary>Many copies of one model with the plants' palette, where they are this frame (the fish).</summary>
        public static void DrawInstanced(Mesh mesh, List<Matrix4x4> matrices)
        {
            if (mesh == null || s_material == null || matrices.Count == 0) return;
            if (ClipProbe.Recording) foreach (Matrix4x4 m in matrices) Note(mesh, m);
            var rp = new RenderParams(s_material) { matProps = PlantColours(), shadowCastingMode = ShadowCastingMode.On, receiveShadows = true };
            for (int start = 0; start < matrices.Count; start += MostCopies)
            {
                Graphics.RenderMeshInstanced(rp, mesh, 0, matrices, Mathf.Min(MostCopies, matrices.Count - start), start);
                Hearth.Voxels.DrawCounts.Batches++;
            }
        }

        /// <summary>A see-through version, for things planned but not built yet.</summary>
        public static void DrawGhost(Mesh mesh, Matrix4x4 matrix) => DrawGhost(mesh, matrix, true);

        /// <summary>See-through, in red when it would not fit (a placement's preview).</summary>
        public static void DrawGhost(Mesh mesh, Matrix4x4 matrix, bool fits)
        {
            if (mesh == null || s_ghost == null) return;
            if (Hearth.Voxels.ViewSlice.HidesThingAt(matrix.m13)) return;
            s_props.SetTexture(BaseMap, s_baseTexture);
            var rp = new RenderParams(fits ? s_ghost : s_ghostBad) { matProps = s_props, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false };
            Graphics.RenderMesh(rp, mesh, 0, matrix);
        }
    }
}
