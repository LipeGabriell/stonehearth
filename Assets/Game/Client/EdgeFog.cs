using UnityEngine;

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
        /// <summary>Na nevasca a neve no ar fecha a vista antes ainda.</summary>
        public const float BlizzardStart = 18f, BlizzardEnd = 105f;
        /// <summary>Where the weather's fog sits on a clear day when there is no camera to measure by.</summary>
        public const float WeatherClearReach = 900f;

        /// <summary>The drawn radius in blocks: the camera anchor's radius, without its margin.</summary>
        public static float DrawnRadius(int viewRadiusColumns) => viewRadiusColumns * BlocksPerColumn;
    }

    /// <summary>
    /// The fog at the edge of what is drawn (BASE-1): measured flat, across the ground, from the
    /// point the camera looks at (the camera anchor's centre), so it stays on the ground as the
    /// camera turns. Once a frame it hands the shaders the centre, where the fog starts and where
    /// it closes (HearthFog.hlsl does the rest). The fog floor is the sky's: below the horizon it
    /// is the fog's colour, flat (Sky.shader), as an endless plane of fog under the eye looks, so
    /// past the drawn world there is fog, never the sky underneath nor the void under the land.
    /// </summary>
    [DefaultExecutionOrder(100)] // after DayNight, which sets the fog's colour for the frame
    public class EdgeFog : MonoBehaviour
    {
        public Camera Camera;

        static readonly int AreaId = Shader.PropertyToID("_HearthFogArea"), ColorId = Shader.PropertyToID("_HearthFogColor");
        CameraRig _rig;

        /// <summary>Tests: the centre, start and end handed to the shaders this frame.</summary>
        public static Vector4 Area { get; private set; }

        void OnDisable()
        {
            // Nothing else draws with it (a capture's own camera, the next scene): no edge fog left behind.
            Area = Vector4.zero;
            Shader.SetGlobalVector(AreaId, Vector4.zero);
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
        }
    }
}
