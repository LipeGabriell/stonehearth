using Hearth.Village;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Client
{
    /// <summary>
    /// The developer's controls (the F9 panel, and the tests and captures through the same calls):
    /// the weather, the hour, the wind and a lightning strike, all at once with no easing in; items
    /// dropped where the camera looks. Nothing here waits: what is set shows on the next frame.
    /// </summary>
    public static class DevControls
    {
        static EntityManager Em => World.DefaultGameObjectInjectionWorld.EntityManager;

        static bool Ready
        {
            get
            {
                var world = World.DefaultGameObjectInjectionWorld;
                if (world == null) return false;
                using var q = world.EntityManager.CreateEntityQuery(typeof(WorldTime));
                return !q.IsEmpty;
            }
        }

        /// <summary>This weather now, for a game day, with the sky, the clouds, the rain and the
        /// wind taking it at once.</summary>
        public static void SetWeather(WeatherKind kind)
        {
            if (!Ready) return;
            WeatherSystem.Set(Em, kind, 24f);
            DayNight.Snap();
            WindSystem.Snap = true;
        }

        /// <summary>This hour of the day (0..24), the same day.</summary>
        public static void SetHour(float hour)
        {
            if (!Ready) return;
            Entity colony = Colony.Ensure(Em);
            WorldTime time = Em.GetComponentData<WorldTime>(colony);
            time.Seconds = (time.Day - 1) * WorldTime.DayLength + WorldTime.DayLength * math.clamp(hour, 0f, 23.99f) / 24.0;
            Em.SetComponentData(colony, time);
        }

        /// <summary>Hold the wind (strength 0..1.6, blowing toward an angle in radians), or let the
        /// weather decide again (null).</summary>
        public static void SetWind(float? strength, float angle = 0f)
        {
            WindSimSystem.Forced = strength.HasValue ? new WindState { Angle = angle, Strength = strength.Value } : (WindState?)null;
            WindSystem.Snap = true;
        }

        /// <summary>A bolt of lightning now, in front of where the camera looks.</summary>
        public static void Strike()
        {
            if (!Ready || !TryGround(30f, out int3 cell)) return;
            Lightning.StrikeAt(new Vector3(cell.x + 0.5f, cell.y, cell.z + 0.5f));
        }

        /// <summary>Items on the ground where the camera looks, as a pile someone dropped.</summary>
        public static bool Drop(Item item, int count)
        {
            if (!Ready || count <= 0 || !TryGround(0f, out int3 cell)) return false;
            StockpileOps.Drop(Em, item, count, cell);
            return true;
        }

        /// <summary>The first open cell on the ground where the camera looks (ahead of it by some blocks).</summary>
        static bool TryGround(float ahead, out int3 cell)
        {
            cell = default;
            Camera cam = Camera.main;
            if (cam == null) return false;
            Vector3 at = cam.TryGetComponent(out CameraRig rig) ? rig.Focus : cam.transform.position;
            Vector3 forward = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up);
            if (forward.sqrMagnitude > 1e-4f) at += forward.normalized * ahead;
            var column = new int2((int)math.floor(at.x), (int)math.floor(at.z));
            VoxelReader reader = VoxelReader.Create(Em);
            int top = (int)math.floor(at.y) + 24;
            for (int y = top; y > top - 80; y--)
            {
                var p = new int3(column.x, y, column.y);
                if (!reader.IsLoaded(p)) continue;
                if (reader.IsSolid(p - new int3(0, 1, 0)) && !reader.IsSolid(p)) { cell = p; return true; }
            }
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(Em);
            cell = new int3(column.x, TerrainGenerator.SurfaceHeight(column.x, column.y, ctx) + 1, column.y);
            return true;
        }
    }
}
