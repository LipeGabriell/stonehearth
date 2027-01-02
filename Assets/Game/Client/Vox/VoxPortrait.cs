using System.Collections.Generic;
using Hearth.Village;
using UnityEngine;

namespace Hearth.Client
{
    /// <summary>
    /// Villager busts for the interface, drawn from the very voxel-art meshes the 3D villager is
    /// made of (head, hair, beard, hat, torso, hands) with their own palette, by a small software
    /// rasteriser: a three-quarter view from the front, lit from the side, transparent around.
    /// So the face in a card is the face walking around, with no extra camera.
    /// </summary>
    public static class VoxPortrait
    {
        public const int Size = 96;

        static readonly Dictionary<string, Texture2D> s_cache = new Dictionary<string, Texture2D>();

        struct Part
        {
            public Mesh Mesh;
            public Matrix4x4 Matrix;
        }

        /// <summary>The bust, or null when the voxel art is not available.</summary>
        public static Texture2D Get(uint look, Profession job, bool trader)
        {
            string key = $"{look}:{(int)job}:{trader}";
            if (s_cache.TryGetValue(key, out Texture2D t) && t != null) return t;
            if (!VoxArt.EnsureData()) return null;
            t = Render(look, job, trader);
            if (t != null) s_cache[key] = t;
            return t;
        }

        static Texture2D Render(uint look, Profession job, bool trader)
        {
            var parts = new List<Part>();
            void Add(string path, Matrix4x4 m)
            {
                Mesh mesh = VoxArt.Mesh(path);
                if (mesh != null && mesh.isReadable) parts.Add(new Part { Mesh = mesh, Matrix = m });
            }
            const float V = VoxMesher.VoxelSize;
            Matrix4x4 torso = Matrix4x4.Translate(new Vector3(0, 5.5f, 0) * V);
            Matrix4x4 head = Matrix4x4.Translate(new Vector3(0, 14.5f, 0) * V) * Matrix4x4.Rotate(Quaternion.Euler(0, 0, -3f));
            string hat = VillagerModel.HatName(job, trader);
            // O traje do Druida e do Mago (arte H4): o manto, as mãos por fora dele, o cabelo comprido preso.
            bool robe = !trader && (job == Profession.Druid || job == Profession.FireMage);
            float hands = robe ? 9f + VillagerModel.RobeHands : 9f;
            int style = VillagerModel.HairStyleOf(look, job, trader);
            Add(VillagerModel.TorsoPath(job, trader, look), torso);
            Add("villager/hand", Matrix4x4.Translate(new Vector3(hands, 8.5f, 1f) * V));
            Add("villager/hand_left", Matrix4x4.Translate(new Vector3(-hands, 8.5f, 1f) * V));
            Add("villager/head", head);
            Add("villager/hair_" + VillagerModel.HairName(style) + (hat != null ? "_hat" : ""), head);
            if (VillagerLooks.Beard(look)) Add(style == 1 ? "villager/beard_long" : "villager/beard", head);
            if (hat != null) Add("villager/hat_" + hat, head);
            else if (job == Profession.Druid && !trader) Add("villager/crown_druid", head);
            if (parts.Count < 3) return null;

            // A galhada do Druida passa da cabeça para cima e para os lados: o busto dele recua um pouco.
            bool antlers = job == Profession.Druid && !trader;
            return RasterParts(parts, VillagerModel.PaletteOf(look, job, trader), new Vector3(0, antlers ? 2.2f : 2.1f, 0), antlers ? 3.5f : 2.05f, 200f);
        }

        public static Texture2D Animal(string model)
        {
            if (s_cache.TryGetValue(model, out var image) && image != null) return image;
            if (!VoxArt.EnsureData()) return null;
            var parts = new List<Part>();
            void Add(string suffix, float x, float y, float z)
            {
                Mesh mesh = VoxArt.Mesh((model.Contains("/") ? "" : "animals/") + model + suffix);
                if (mesh != null && mesh.isReadable)
                    parts.Add(new Part { Mesh = mesh, Matrix = Matrix4x4.Translate(new Vector3(x, y, z) * VoxMesher.VoxelSize) });
            }
            if (model == "bear") Add("_head", 0, 0, 0); // o javali-de-musgo, provisório
            else Add("", 0, 0, 0);
            if (parts.Count == 0) return null;
            Bounds bounds = parts[0].Mesh.bounds;
            foreach (Part p in parts)
            {
                var box = p.Mesh.bounds;
                box.center = p.Matrix.MultiplyPoint3x4(box.center);
                bounds.Encapsulate(box);
            }
            Vector3 size = bounds.size;
            float span = Mathf.Max(size.y + 0.16f * size.z, size.x * 0.84f + size.z * 0.55f);
            return s_cache[model] = RasterParts(parts, VoxArt.BasePalette, bounds.center, span * 1.08f, 213f);
        }

        /// <summary>O retrato de um bicho de corpo inteiro (WildArt), na pelagem dele.</summary>
        public static Texture2D Body(string rig, bool other)
        {
            string key = "corpo:" + rig + (other ? "+" : "");
            if (s_cache.TryGetValue(key, out var image) && image != null) return image;
            if (!VoxArt.EnsureData()) return null;
            Mesh mesh = SkinnedBody.Rest(rig, other);
            if (mesh == null) return null;
            Vector3 size = mesh.bounds.size;
            float span = Mathf.Max(size.y + 0.16f * size.z, size.x * 0.84f + size.z * 0.55f);
            return s_cache[key] = RasterParts(new List<Part> { new Part { Mesh = mesh, Matrix = Matrix4x4.identity } }, VoxArt.BasePalette, mesh.bounds.center, span * 1.08f, 213f);
        }

        /// <summary>A miniatura de uma peça, de uma planta ou de uma máquina, dos próprios modelos dela (os que faltam
        /// ficam de fora; null sem nenhum), vista de cima e de lado como na prancha do guia.</summary>
        public static Texture2D Model(params string[] models)
        {
            string key = "peca:" + string.Join("+", models);
            if (s_cache.TryGetValue(key, out var image) && image != null) return image;
            if (!VoxArt.EnsureData()) return null;
            var parts = new List<Part>();
            foreach (string model in models)
            {
                Mesh mesh = model != null && VoxArt.Has(model) ? VoxArt.Mesh(model) : null;
                if (mesh != null && mesh.isReadable) parts.Add(new Part { Mesh = mesh, Matrix = Matrix4x4.identity });
            }
            if (parts.Count == 0) return null;
            Bounds bounds = parts[0].Mesh.bounds;
            foreach (Part p in parts) bounds.Encapsulate(p.Mesh.bounds);
            const float yaw = 213f, pitch = 26f;
            // O quadro que cabe a caixa inteira vista dali.
            Quaternion view = Quaternion.Inverse(Quaternion.Euler(pitch, yaw, 0f));
            float half = 0.01f;
            for (int c = 0; c < 8; c++)
            {
                Vector3 corner = view * Vector3.Scale(bounds.extents, new Vector3((c & 1) == 0 ? 1 : -1, (c & 2) == 0 ? 1 : -1, (c & 4) == 0 ? 1 : -1));
                half = Mathf.Max(half, Mathf.Max(Mathf.Abs(corner.x), Mathf.Abs(corner.y)));
            }
            return s_cache[key] = RasterParts(parts, VoxArt.BasePalette, bounds.center, half * 2.08f, yaw, pitch, 3);
        }

        /// <summary>O lado, em pontos, da prévia de corpo inteiro.</summary>
        public const int PersonSize = 176;

        /// <summary>Alguém de corpo inteiro com o que veste e a arma na mão (a prévia da aba Equipamentos), dos mesmos
        /// modelos do mundo.</summary>
        public static Texture2D Person(uint look, Profession job, bool trader, in VillagerModel.Gear gear)
        {
            string key = $"pessoa:{look}:{(int)job}:{trader}:{gear.Head}:{gear.Body}:{gear.Face}:{gear.MainHand}:{gear.OffHand}:{gear.Back}";
            if (s_cache.TryGetValue(key, out Texture2D t) && t != null) return t;
            if (!VoxArt.EnsureData()) return null;
            var parts = new List<Part>();
            void Add(string path, Matrix4x4 m)
            {
                Mesh mesh = path == null || !VoxArt.Has(path) ? null : VoxArt.Mesh(path);
                if (mesh != null && mesh.isReadable) parts.Add(new Part { Mesh = mesh, Matrix = m });
            }
            const float V = VoxMesher.VoxelSize;
            Matrix4x4 torso = Matrix4x4.Translate(new Vector3(0, 5.5f, 0) * V);
            Matrix4x4 head = Matrix4x4.Translate(new Vector3(0, 14.5f, 0) * V) * Matrix4x4.Rotate(Quaternion.Euler(0, 0, -2f));
            bool robe = !trader && (job == Profession.Druid || job == Profession.FireMage);
            bool broad = VillagerModel.BroadBody(gear);
            float reach = robe || broad ? 9f + VillagerModel.RobeHands : 9f;
            string hat = VillagerModel.HatName(job, trader);
            int style = VillagerModel.HairStyleOf(look, job, trader);
            Add("villager/boot", Matrix4x4.Translate(new Vector3(3f, 1.5f, 0f) * V));
            Add("villager/boot_left", Matrix4x4.Translate(new Vector3(-3f, 1.5f, 0f) * V));
            if (broad && style == 1) style = 3;
            Add(VillagerModel.BodyPath(gear, look) ?? VillagerModel.TorsoPath(job, trader, look), torso);
            // A arma erguida ao lado, a mão livre um pouco à frente (o escudo nela, ou o arco).
            Matrix4x4 right = Matrix4x4.TRS(new Vector3(reach + 1f, 8.5f, 3f) * V, Quaternion.Euler(-72f, 0f, 0f), Vector3.one);
            Matrix4x4 left = Matrix4x4.Translate(new Vector3(-reach - 0.5f, 8.5f, gear.TwoHanded ? 4f : 2f) * V);
            Add("villager/hand", right);
            Add("villager/hand_left", left);
            Add(gear.MainHand, gear.TwoHanded ? left : right);
            if (!gear.TwoHanded) Add(gear.OffHand, left);
            Add(gear.Back, torso);
            Add("villager/head", head);
            if (gear.Head == null) Add("villager/hair_" + VillagerModel.HairName(style) + (hat != null ? "_hat" : ""), head);
            if (gear.Face != null) Add(gear.Face, head);
            else if (VillagerLooks.Beard(look)) Add(style == 1 ? "villager/beard_long" : "villager/beard", head);
            if (gear.Head != null) Add(gear.Head, head);
            else if (hat != null) Add("villager/hat_" + hat, head);
            else if (job == Profession.Druid && !trader) Add("villager/crown_druid", head);
            if (parts.Count < 5) return null;
            bool antlers = job == Profession.Druid && !trader;
            return s_cache[key] = RasterParts(parts, VillagerModel.PaletteOf(look, job, trader), new Vector3(0, antlers ? 1.9f : 1.58f, 0), antlers ? 4.4f : 3.6f, 200f, size: PersonSize);
        }

        static Texture2D RasterParts(List<Part> parts, Texture2D paletteTexture, Vector3 centre, float span, float yaw, float pitch = 8f, int fine = 1, int size = Size)
        {
            // Desenhado fine vezes maior e reduzido: uma pá ou um eixo fino não some entre dois pontos.
            int side = size * fine;
            Color32[] palette = paletteTexture.GetPixels32();
            int rows = VoxMesher.AoLevels;
            Quaternion view = Quaternion.Inverse(Quaternion.Euler(pitch, yaw, 0f));
            Vector3 light = new Vector3(-0.45f, 0.7f, -0.55f).normalized;
            float scale = side / span;

            var colour = new Color32[side * side];
            var depth = new float[side * side];
            for (int i = 0; i < depth.Length; i++) depth[i] = float.NegativeInfinity;

            var screen = new Vector3[3];
            var uvs = new Vector2[3];
            foreach (Part part in parts)
            {
                Vector3[] verts = part.Mesh.vertices;
                Vector3[] normals = part.Mesh.normals;
                Vector2[] uv = part.Mesh.uv;
                int[] tris = part.Mesh.triangles;
                for (int t = 0; t < tris.Length; t += 3)
                {
                    for (int k = 0; k < 3; k++)
                    {
                        Vector3 w = part.Matrix.MultiplyPoint3x4(verts[tris[t + k]]) - centre;
                        Vector3 v = view * w;
                        // Camera looks along +z in view space; nearer is smaller z.
                        screen[k] = new Vector3(side * 0.5f + v.x * scale, side * 0.5f + v.y * scale, -v.z);
                        uvs[k] = uv[tris[t + k]];
                    }
                    Vector3 n = Vector3.Cross(screen[1] - screen[0], screen[2] - screen[0]);
                    if (n.z >= 0f) continue; // facing away (Unity winds front faces clockwise on screen)
                    Vector3 normal = (view * part.Matrix.MultiplyVector(normals[tris[t]])).normalized;
                    float lit = 0.7f + 0.4f * Mathf.Max(0f, Vector3.Dot(normal, light));
                    int index = Mathf.Clamp((int)(uvs[0].x * 256f), 0, 255);
                    Raster(screen, uvs, index, lit, palette, rows, colour, depth, side);
                }
            }

            if (fine > 1)
            {
                var small = new Color32[size * size];
                for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    int red = 0, green = 0, blue = 0, hits = 0;
                    for (int dy = 0; dy < fine; dy++)
                    for (int dx = 0; dx < fine; dx++)
                    {
                        Color32 c = colour[x * fine + dx + (y * fine + dy) * side];
                        if (c.a == 0) continue;
                        red += c.r; green += c.g; blue += c.b; hits++;
                    }
                    if (hits * 3 >= fine * fine) small[x + y * size] = new Color32((byte)(red / hits), (byte)(green / hits), (byte)(blue / hits), 255);
                }
                colour = small;
            }

            // A soft dark outline around the figure, like the cards' other art.
            var outlined = (Color32[])colour.Clone();
            var ink = new Color32(58, 45, 34, 255);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                if (colour[x + y * size].a != 0) continue;
                bool edge = false;
                for (int k = 0; k < 4 && !edge; k++)
                {
                    int nx = x + (k == 0 ? 1 : k == 1 ? -1 : 0), ny = y + (k == 2 ? 1 : k == 3 ? -1 : 0);
                    if (nx < 0 || ny < 0 || nx >= size || ny >= size) continue;
                    edge = colour[nx + ny * size].a != 0;
                }
                if (edge) outlined[x + y * size] = ink;
            }

            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Voxel portrait",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave,
            };
            texture.SetPixels32(outlined);
            texture.Apply(false, true);
            return texture;
        }

        static void Raster(Vector3[] p, Vector2[] uv, int index, float lit, Color32[] palette, int rows, Color32[] colour, float[] depth, int side)
        {
            int minX = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(p[0].x, Mathf.Min(p[1].x, p[2].x))));
            int maxX = Mathf.Min(side - 1, Mathf.CeilToInt(Mathf.Max(p[0].x, Mathf.Max(p[1].x, p[2].x))));
            int minY = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(p[0].y, Mathf.Min(p[1].y, p[2].y))));
            int maxY = Mathf.Min(side - 1, Mathf.CeilToInt(Mathf.Max(p[0].y, Mathf.Max(p[1].y, p[2].y))));
            float area = (p[1].x - p[0].x) * (p[2].y - p[0].y) - (p[2].x - p[0].x) * (p[1].y - p[0].y);
            if (Mathf.Abs(area) < 1e-6f) return;
            for (int y = minY; y <= maxY; y++)
            for (int x = minX; x <= maxX; x++)
            {
                float px = x + 0.5f, py = y + 0.5f;
                float w0 = ((p[1].x - px) * (p[2].y - py) - (p[2].x - px) * (p[1].y - py)) / area;
                float w1 = ((p[2].x - px) * (p[0].y - py) - (p[0].x - px) * (p[2].y - py)) / area;
                float w2 = 1f - w0 - w1;
                if (w0 < -1e-4f || w1 < -1e-4f || w2 < -1e-4f) continue;
                float z = w0 * p[0].z + w1 * p[1].z + w2 * p[2].z;
                int i = x + y * side;
                if (z <= depth[i]) continue;
                depth[i] = z;
                float v = w0 * uv[0].y + w1 * uv[1].y + w2 * uv[2].y;
                float row = Mathf.Clamp(v * rows - 0.5f, 0f, rows - 1);
                int r0 = Mathf.FloorToInt(row), r1 = Mathf.Min(rows - 1, r0 + 1);
                Color c = Color.Lerp(palette[index + r0 * 256], palette[index + r1 * 256], row - r0) * lit;
                c.a = 1f;
                colour[i] = c;
            }
        }
    }
}
