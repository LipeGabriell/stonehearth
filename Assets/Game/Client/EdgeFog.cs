using UnityEngine;
using UnityEngine.Rendering;

namespace Hearth.Client
{
    /// <summary>How the fog at the edge of what is drawn falls (BASE-1), and the weather's fog.</summary>
    public static class FogRules
    {
        /// <summary>Blocks in a column of chunks: the view radius counts these.</summary>
        public const int BlocksPerColumn = 16;
        /// <summary>No fog up to this share of the drawn radius, from the point the camera looks at.</summary>
        public const float ClearShare = 0.7f;
        /// <summary>Closed from this share on: nothing of the world is seen past it.</summary>
        public const float ClosedShare = 1f;
        /// <summary>A fog day: from the eye, the fog starts and closes at these distances (blocks).</summary>
        public const float WeatherStart = 25f, WeatherEnd = 130f;
        /// <summary>Where the weather's fog sits on a clear day when there is no camera to measure by.</summary>
        public const float WeatherClearReach = 900f;

        /// <summary>The drawn radius in blocks: the camera anchor's radius, without its margin.</summary>
        public static float DrawnRadius(int viewRadiusColumns) => viewRadiusColumns * BlocksPerColumn;
    }

    /// <summary>
    /// The fog at the edge of what is drawn (BASE-1): measured flat, across the ground, from the
    /// point the camera looks at (the camera anchor's centre), so it stays on the ground as the
    /// camera turns. Once a frame it hands the shaders the centre, where the fog starts and where
    /// it closes (HearthFog.hlsl does the rest), and draws the fog floor: an endless plane of the
    /// fog's colour under the eye, behind everything, so past the drawn world there is fog, never
    /// the sky underneath nor the void under the land. Endless rather than at sea level: from any
    /// eye above the sea the two look the same (a plane's far edge is the horizon), and a camera
    /// down in a cave never finds the fog over its head.
    /// </summary>
    [DefaultExecutionOrder(100)] // after DayNight, which sets the fog's colour for the frame
    public class EdgeFog : MonoBehaviour
    {
        public Camera Camera;

        static readonly int AreaId = Shader.PropertyToID("_HearthFogArea"), ColorId = Shader.PropertyToID("_HearthFogColor");
        Material _floor;
        Mesh _quad;
        CameraRig _rig;

        /// <summary>Tests: the centre, start and end handed to the shaders this frame.</summary>
        public static Vector4 Area { get; private set; }

        void Start()
        {
            Shader shader = Resources.Load<Shader>("Sky/FogFloor");
            if (shader != null) _floor = new Material(shader) { name = "Fog floor (runtime)", hideFlags = HideFlags.DontSave };
            else Debug.LogWarning("EdgeFog: Resources/Sky/FogFloor.shader is missing.");
            // One triangle over the whole screen, its corners already in clip space (the shader
            // finds where each pixel looks).
            _quad = new Mesh { name = "Fog floor", hideFlags = HideFlags.DontSave };
            _quad.vertices = new[] { new Vector3(-1f, -1f, 0f), new Vector3(3f, -1f, 0f), new Vector3(-1f, 3f, 0f) };
            _quad.triangles = new[] { 0, 1, 2 };
        }

        void OnDisable()
        {
            // Nothing else draws with it (a capture's own camera, the next scene): no edge fog left behind.
            Area = Vector4.zero;
            Shader.SetGlobalVector(AreaId, Vector4.zero);
        }

        void OnDestroy()
        {
            if (_floor != null) Destroy(_floor);
            if (_quad != null) Destroy(_quad);
        }

        void LateUpdate()
        {
            if (Camera == null) return;
            if (_rig == null) _rig = Camera.GetComponent<CameraRig>();
            Vector3 centre = _rig != null ? _rig.Focus : Camera.transform.position;
            float radius = FogRules.DrawnRadius(GameSettings.ViewRadius);
            Area = new Vector4(centre.x, centre.z, radius * FogRules.ClearShare, radius * FogRules.ClosedShare);
            Shader.SetGlobalVector(AreaId, Area);
            Shader.SetGlobalVector(ColorId, RenderSettings.fogColor.linear);
            DrawFloor();
        }

        /// <summary>The fog floor: one triangle over the screen; its shader puts it at the back of
        /// the depth, so whatever is drawn stands in front of it.</summary>
        void DrawFloor()
        {
            if (_floor == null || _quad == null) return;
            Transform eye = Camera.transform;
            var rp = new RenderParams(_floor)
            {
                camera = Camera,
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false,
                // Somewhere in view, so it is never culled (its true place is the whole screen).
                worldBounds = new Bounds(eye.position + eye.forward * (Camera.nearClipPlane + 1f), Vector3.one),
            };
            Graphics.RenderMesh(rp, _quad, 0, Matrix4x4.identity);
        }
    }
}
