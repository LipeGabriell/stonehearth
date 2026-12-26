using UnityEngine;
using UnityEngine.Rendering;

namespace Hearth.Client
{
    /// <summary>
    /// Rain and snow, drawn by the GPU (Resources/Sky/Precipitation.shader): one mesh of little
    /// boxes, each with its own random place and phase, made once; every frame only the centre
    /// (where the camera looks), the amount falling, the wind and the colour go to the shader, so
    /// thousands of drops cost no work here. A storm's rain is dense and slanted by the wind; snow
    /// drifts down slowly, swaying.
    /// </summary>
    public class Precipitation : MonoBehaviour
    {
        public Camera Camera;

        /// <summary>Drops in the mesh: the most that fall at once, in the heaviest storm.</summary>
        const int Drops = 9000;
        const float Area = 96f, Height = 44f;

        Mesh _mesh;
        Material _rain, _snow, _blizzard;
        static readonly int ColorId = Shader.PropertyToID("_Color"), CenterId = Shader.PropertyToID("_Center"),
            AmountId = Shader.PropertyToID("_Amount"), WindId = Shader.PropertyToID("_Wind");
        static readonly Color RainColor = new Color(0.72f, 0.82f, 0.92f), SnowColor = new Color(0.96f, 0.97f, 1f);

        void Start()
        {
            Shader shader = Resources.Load<Shader>("Sky/Precipitation");
            if (shader == null) { enabled = false; return; }
            _rain = new Material(shader) { name = "Rain (runtime)", hideFlags = HideFlags.DontSave };
            _rain.SetFloat("_Area", Area);
            _rain.SetFloat("_Height", Height);
            _rain.SetFloat("_Speed", 22f);
            _rain.SetVector("_Size", new Vector4(0.06f, 0.5f, 0.06f, 0f));
            _rain.SetFloat("_Sway", 0f);
            _snow = new Material(shader) { name = "Snow (runtime)", hideFlags = HideFlags.DontSave };
            _snow.SetFloat("_Area", Area);
            _snow.SetFloat("_Height", Height);
            _snow.SetFloat("_Speed", 2.2f);
            _snow.SetVector("_Size", new Vector4(0.14f, 0.14f, 0.14f, 0f));
            _snow.SetFloat("_Sway", 0.6f);
            _snow.SetColor(ColorId, SnowColor);
            // A nevasca: a neve comum e, por cima, flocos maiores e rápidos, quase de lado.
            _blizzard = new Material(shader) { name = "Blizzard (runtime)", hideFlags = HideFlags.DontSave };
            _blizzard.SetFloat("_Area", Area);
            _blizzard.SetFloat("_Height", Height);
            _blizzard.SetFloat("_Speed", 11f);
            _blizzard.SetVector("_Size", new Vector4(0.2f, 0.16f, 0.2f, 0f));
            _blizzard.SetFloat("_Sway", 0.9f);
            _blizzard.SetFloat("_Near", 5f);
            _blizzard.SetColor(ColorId, Color.white);
            _mesh = Build(Drops, 7);
        }

        void OnDestroy()
        {
            if (_mesh != null) Destroy(_mesh);
            if (_rain != null) Destroy(_rain);
            if (_snow != null) Destroy(_snow);
            if (_blizzard != null) Destroy(_blizzard);
        }

        void LateUpdate()
        {
            if (_mesh == null || Camera == null) return;
            float rain = DayNight.Rain, snow = DayNight.Snow, blizzard = DayNight.Blizzard;
            if (rain <= 0.01f && snow <= 0.01f) return;
            Vector3 focus = Camera.TryGetComponent(out CameraRig rig) ? rig.Focus : Camera.transform.position;
            // Centred a little above where the camera looks, so the drops fall past the ground there.
            var centre = new Vector4(focus.x, focus.y + Height * 0.3f, focus.z, 0f);
            var bounds = new Bounds(focus, new Vector3(Area + 40f, Height + 40f, Area + 40f));
            if (rain > 0.01f)
            {
                // A shower: a third of the drops; a storm (Rain 1.6) all of them, slanted by its wind.
                _rain.SetVector(CenterId, centre);
                // Plain rain is light (about a fifth of the drops); only a storm fills the air.
                float amount = rain <= 1f ? rain * 0.2f : Mathf.Lerp(0.2f, 1f, (rain - 1f) / 0.6f);
                _rain.SetFloat(AmountId, Mathf.Clamp01(amount) * GameSettings.ParticleShare);
                _rain.SetVector(WindId, new Vector4(Wind.Direction.x, Wind.Direction.y, 0.05f + 0.12f * Wind.Strength, 0f));
                // Drops take the sky's grey (lighter than it), and the flash's white.
                Color tint = Color.Lerp(Color.Lerp(RenderSettings.fogColor, RainColor, 0.4f), Color.white, 0.25f);
                _rain.SetColor(ColorId, Color.Lerp(tint, Color.white, DayNight.Flash * 0.8f));
                Graphics.RenderMesh(new RenderParams(_rain) { worldBounds = bounds, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false }, _mesh, 0, Matrix4x4.identity);
            }
            if (snow > 0.01f)
            {
                _snow.SetVector(CenterId, centre);
                _snow.SetFloat(AmountId, Mathf.Clamp01(snow) * Mathf.Lerp(0.4f, 0.7f, blizzard) * GameSettings.ParticleShare);
                _snow.SetVector(WindId, new Vector4(Wind.Direction.x, Wind.Direction.y, 0.15f * Wind.Strength, 0f));
                Graphics.RenderMesh(new RenderParams(_snow) { worldBounds = bounds, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false }, _mesh, 0, Matrix4x4.identity);
            }
            if (blizzard > 0.01f)
            {
                _blizzard.SetVector(CenterId, centre);
                _blizzard.SetFloat(AmountId, Mathf.Clamp01(blizzard) * GameSettings.ParticleShare);
                _blizzard.SetVector(WindId, new Vector4(Wind.Direction.x, Wind.Direction.y, 0.7f + 0.4f * Wind.Strength, 0f));
                Graphics.RenderMesh(new RenderParams(_blizzard) { worldBounds = bounds, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false }, _mesh, 0, Matrix4x4.identity);
            }
        }

        /// <summary>The drops: a unit box each (8 corners, 12 triangles), its random x, z, phase and
        /// the share of the amount from which it falls in its uv.</summary>
        static Mesh Build(int count, int seed)
        {
            var random = new System.Random(seed);
            var vertices = new Vector3[count * 8];
            var drops = new Vector4[count * 8];
            var indices = new int[count * 36];
            int[] box =
            {
                0, 2, 1, 1, 2, 3,   4, 5, 6, 5, 7, 6,   // -z, +z
                0, 1, 4, 1, 5, 4,   2, 6, 3, 3, 6, 7,   // -y, +y
                0, 4, 2, 2, 4, 6,   1, 3, 5, 3, 7, 5,   // -x, +x
            };
            for (int d = 0; d < count; d++)
            {
                var drop = new Vector4((float)random.NextDouble(), (float)random.NextDouble(), (float)random.NextDouble(), (float)random.NextDouble());
                for (int k = 0; k < 8; k++)
                {
                    vertices[d * 8 + k] = new Vector3((k & 1) != 0 ? 0.5f : -0.5f, (k & 2) != 0 ? 0.5f : -0.5f, (k & 4) != 0 ? 0.5f : -0.5f);
                    drops[d * 8 + k] = drop;
                }
                for (int i = 0; i < 36; i++) indices[d * 36 + i] = d * 8 + box[i];
            }
            var mesh = new Mesh { name = "Drops", hideFlags = HideFlags.DontSave, indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, drops);
            mesh.SetTriangles(indices, 0, false);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 100000f); // placed by the shader
            mesh.UploadMeshData(true);
            return mesh;
        }
    }
}
