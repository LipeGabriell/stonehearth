using UnityEngine;
using UnityEngine.Rendering;

namespace Hearth.Client
{
    /// <summary>
    /// Square clouds, up high: blocky heaps (a wide flat base, narrower tiers stacked on it, like
    /// a child's drawing of a cloud made of boxes) drifting with the wind at Base, above the
    /// highest peaks, where the camera reaches if it climbs. One tile of clouds is built into a
    /// mesh once; it repeats around the camera and slides with the wind, so the sky full of them
    /// costs a handful of draws a frame. Shaded by face, tinted by the sky (DayNight sets the
    /// colours), faded into the fog far away.
    /// </summary>
    public class Clouds : MonoBehaviour
    {
        public Camera Camera;

        /// <summary>Height of the clouds' undersides.</summary>
        public const float Base = 122f;
        /// <summary>Blocks per side of the tile that repeats.</summary>
        public const int Tile = 288;
        /// <summary>A cloud cell: 2 x 3 x 2 blocks (tiers taller than they are wide, so the heap shows).</summary>
        const int Cell = 2, CellHeight = 3;
        const int Cells = Tile / Cell, Tiers = 5;
        /// <summary>Clouds in one tile (about an eighth of the sky covered).</summary>
        const int Count = 38;
        /// <summary>How far the clouds have drifted: they go with the wind (its direction as it turns,
        /// faster when it blows harder), and so do their shadows (DayNight reads this).</summary>
        public static Vector2 Drift;

        /// <summary>Blocks a second the clouds travel in a given wind strength.</summary>
        public static float Speed(float strength) => 0.6f + 2.6f * strength;

        Mesh _mesh, _stormMesh;
        Material _material, _stormMaterial;
        static readonly int FadeId = Shader.PropertyToID("_Fade"), NearId = Shader.PropertyToID("_Near");
        /// <summary>Com a câmera olhando um chão desta altura para cima (blocos), as nuvens entre ela e o
        /// chão somem: começa na primeira e é inteiro na segunda. Mais baixo, ela sobe nas nuvens como sempre.</summary>
        const float PeakFrom = 45f, PeakFull = 62f;
        /// <summary>A storm's clouds: a dense heavy layer below the usual ones, brought in square by square.</summary>
        const int StormCount = 130;
        const float StormBelow = 14f;
        static readonly int LightId = Shader.PropertyToID("_CloudLight"), ShadeId = Shader.PropertyToID("_CloudShade");

        /// <summary>Set by DayNight: the colours the clouds take now.</summary>
        public static Color Lit = Color.white, Shaded = new Color(0.86f, 0.9f, 0.96f);

        void Start()
        {
            Material template = Resources.Load<Material>("Sky/Cloud");
            if (template == null) { enabled = false; return; }
            _material = new Material(template) { name = "Clouds (runtime)", hideFlags = HideFlags.DontSave };
            _mesh = Build(11, Count);
            _stormMaterial = new Material(template) { name = "Storm clouds (runtime)", hideFlags = HideFlags.DontSave };
            _stormMesh = Build(29, StormCount);
        }

        void OnDestroy()
        {
            if (_mesh != null) Destroy(_mesh);
            if (_material != null) Destroy(_material);
            if (_stormMesh != null) Destroy(_stormMesh);
            if (_stormMaterial != null) Destroy(_stormMaterial);
        }

        void LateUpdate()
        {
            if (_mesh == null || Camera == null || !GameSettings.Clouds) return;
            _material.SetColor(LightId, Lit);
            _material.SetColor(ShadeId, Shaded);
            Drift += Wind.Direction * (Speed(Wind.Strength) * Time.deltaTime);
            Vector2 drift = Drift;
            Vector3 eye = Camera.transform.position;
            // Junto de um cume, nada de nuvem até um pouco além do ponto que a câmera olha.
            float near = 0f;
            if (Camera.TryGetComponent(out CameraRig rig))
                near = Mathf.InverseLerp(PeakFrom, PeakFull, rig.Focus.y) * (rig.Distance + 30f);
            _material.SetFloat(NearId, near);
            _stormMaterial.SetFloat(NearId, near);
            var rp = new RenderParams(_material) { shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false };
            float ox = Mathf.Floor((eye.x - drift.x) / Tile), oz = Mathf.Floor((eye.z - drift.y) / Tile);
            for (int j = -1; j <= 1; j++)
            for (int i = -1; i <= 1; i++)
            {
                var at = new Vector3((ox + i) * Tile + drift.x, Base, (oz + j) * Tile + drift.y);
                Graphics.RenderMesh(rp, _mesh, 0, Matrix4x4.Translate(at));
            }
            float storm = Mathf.Max(DayNight.Storm, DayNight.Blizzard);
            if (storm > 0.01f && _stormMesh != null)
            {
                _stormMaterial.SetColor(LightId, Shaded * 1.15f);
                _stormMaterial.SetColor(ShadeId, Shaded * 0.8f);
                _stormMaterial.SetFloat(FadeId, storm);
                var srp = new RenderParams(_stormMaterial) { shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false };
                // The storm layer drifts a little faster than the clouds above it.
                Vector2 low = drift * 1.3f;
                float sx = Mathf.Floor((eye.x - low.x) / Tile), sz = Mathf.Floor((eye.z - low.y) / Tile);
                for (int j = -1; j <= 1; j++)
                for (int i = -1; i <= 1; i++)
                    Graphics.RenderMesh(srp, _stormMesh, 0, Matrix4x4.Translate(new Vector3((sx + i) * Tile + low.x, Base - StormBelow, (sz + j) * Tile + low.y)));
            }
        }

        /// <summary>One tile of clouds: heaps of stacked boxes on a grid of cells, wrapping round
        /// the tile's edges so tiles join without a seam; faces only where a cell meets the open sky.</summary>
        static Mesh Build(int seed, int count)
        {
            var filled = new bool[Cells, Tiers, Cells];
            var random = new System.Random(seed);
            for (int c = 0; c < count; c++)
            {
                int cx = random.Next(Cells), cz = random.Next(Cells);
                int length = 6 + random.Next(11), width = 4 + random.Next(5);
                bool alongX = random.Next(2) == 0;
                int lx = alongX ? length : width, lz = alongX ? width : length;
                // Tiers: each narrower than the one under it, shifted a little; a bump or two on the side.
                int x0 = cx - lx / 2, z0 = cz - lz / 2, x1 = x0 + lx, z1 = z0 + lz;
                int tiers = 2 + random.Next(3);
                for (int t = 0; t < tiers && x1 - x0 >= 2 && z1 - z0 >= 2; t++)
                {
                    Fill(filled, x0, t, z0, x1, z1);
                    int shrinkX = 1 + (x1 - x0) / 6 + random.Next(Mathf.Max(1, (x1 - x0) / 5)), shrinkZ = 1 + (z1 - z0) / 6 + random.Next(Mathf.Max(1, (z1 - z0) / 5));
                    int shift = random.Next(3) - 1;
                    x0 += shrinkX + (alongX ? shift : 0);
                    x1 -= shrinkX - (alongX ? shift : 0);
                    z0 += shrinkZ;
                    z1 -= shrinkZ;
                }
                int bumps = random.Next(3);
                for (int b = 0; b < bumps; b++)
                {
                    int bx = cx + random.Next(-lx / 2, lx / 2), bz = cz + random.Next(-lz / 2, lz / 2);
                    int bs = 2 + random.Next(3);
                    Fill(filled, bx - bs / 2, 1, bz - bs / 2, bx + bs / 2 + 1, bz + bs / 2 + 1);
                }
            }

            var vertices = new System.Collections.Generic.List<Vector3>();
            var normals = new System.Collections.Generic.List<Vector3>();
            var indices = new System.Collections.Generic.List<int>();
            Vector3Int[] dirs = { new Vector3Int(1, 0, 0), new Vector3Int(-1, 0, 0), new Vector3Int(0, 1, 0), new Vector3Int(0, -1, 0), new Vector3Int(0, 0, 1), new Vector3Int(0, 0, -1) };
            for (int x = 0; x < Cells; x++)
            for (int y = 0; y < Tiers; y++)
            for (int z = 0; z < Cells; z++)
            {
                if (!filled[x, y, z]) continue;
                foreach (Vector3Int d in dirs)
                {
                    int ny = y + d.y;
                    bool open = ny < 0 || ny >= Tiers || !filled[Wrap(x + d.x), ny, Wrap(z + d.z)];
                    if (open) Face(vertices, normals, indices, new Vector3(x * Cell, y * CellHeight, z * Cell), d);
                }
            }
            var mesh = new Mesh { name = "Cloud tile", hideFlags = HideFlags.DontSave, indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetTriangles(indices, 0);
            // Bounds the size of the tile (and a cloud's height), so culling sees it whole.
            mesh.bounds = new Bounds(new Vector3(Tile * 0.5f, Tiers * CellHeight * 0.5f, Tile * 0.5f), new Vector3(Tile + 2 * Cell * 20, Tiers * CellHeight, Tile + 2 * Cell * 20));
            return mesh;
        }

        static int Wrap(int i) => ((i % Cells) + Cells) % Cells;

        static void Fill(bool[,,] filled, int x0, int y, int z0, int x1, int z1)
        {
            if (y < 0 || y >= Tiers) return;
            for (int x = x0; x < x1; x++)
            for (int z = z0; z < z1; z++)
                filled[Wrap(x), y, Wrap(z)] = true;
        }

        static void Face(System.Collections.Generic.List<Vector3> v, System.Collections.Generic.List<Vector3> n, System.Collections.Generic.List<int> idx, Vector3 cell, Vector3Int d)
        {
            var size = new Vector3(Cell, CellHeight, Cell);
            Vector3 normal = d;
            // The face's four corners, counter-clockwise seen from outside.
            Vector3 centre = cell + Vector3.Scale(size, new Vector3(0.5f, 0.5f, 0.5f)) + Vector3.Scale(size, normal) * 0.5f;
            Vector3 u = d.x != 0 ? new Vector3(0, 0, size.z * 0.5f) : new Vector3(size.x * 0.5f, 0, 0);
            Vector3 w = d.y != 0 ? new Vector3(0, 0, size.z * 0.5f) : new Vector3(0, size.y * 0.5f, 0);
            if (Vector3.Dot(Vector3.Cross(u, w), normal) < 0) { Vector3 s = u; u = w; w = s; }
            int first = v.Count;
            v.Add(centre - u - w); v.Add(centre + u - w); v.Add(centre + u + w); v.Add(centre - u + w);
            for (int k = 0; k < 4; k++) n.Add(normal);
            idx.Add(first); idx.Add(first + 2); idx.Add(first + 1);
            idx.Add(first); idx.Add(first + 3); idx.Add(first + 2);
        }
    }
}
