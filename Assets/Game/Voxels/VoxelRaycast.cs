using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels
{
    public struct VoxelHit
    {
        /// <summary>The solid voxel the ray hit.</summary>
        public int3 Voxel;
        /// <summary>Outward normal of the face that was hit; Voxel + Normal is the empty cell in front of it.</summary>
        public int3 Normal;
        public float Distance;
    }

    /// <summary>Voxel-grid ray traversal (Amanatides and Woo) over loaded subchunks. Unloaded space
    /// counts as empty. Main-thread helper for tools and debugging.</summary>
    public static class VoxelRaycast
    {
        public static bool Cast(EntityManager em, float3 origin, float3 direction, float maxDistance, out VoxelHit hit)
        {
            hit = default;
            using var configQuery = em.CreateEntityQuery(typeof(VoxelWorldConfig));
            using var stateQuery = em.CreateEntityQuery(typeof(VoxelWorldState));
            if (configQuery.IsEmpty || stateQuery.IsEmpty || math.lengthsq(direction) < 1e-12f)
                return false;
            var config = configQuery.GetSingleton<VoxelWorldConfig>();
            var state = stateQuery.GetSingleton<VoxelWorldState>();

            float3 dir = math.normalize(direction);
            int3 voxel = (int3)math.floor(origin);
            int3 step = (int3)math.sign(dir);
            var infinity = new float3(float.PositiveInfinity);
            bool3 parallel = dir == 0f;
            float3 tDelta = math.select(math.abs(1f / dir), infinity, parallel);
            float3 nextBoundary = (float3)voxel + math.select(float3.zero, new float3(1f), dir > 0f);
            float3 tMax = math.select((nextBoundary - origin) / dir, infinity, parallel);

            int3 lastNormal = int3.zero;
            float t = 0f;
            while (t <= maxDistance)
            {
                if (IsSolid(em, config, state, voxel))
                {
                    hit = new VoxelHit { Voxel = voxel, Normal = lastNormal, Distance = t };
                    return true;
                }

                if (tMax.x < tMax.y && tMax.x < tMax.z)
                {
                    t = tMax.x; tMax.x += tDelta.x; voxel.x += step.x; lastNormal = new int3(-step.x, 0, 0);
                }
                else if (tMax.y < tMax.z)
                {
                    t = tMax.y; tMax.y += tDelta.y; voxel.y += step.y; lastNormal = new int3(0, -step.y, 0);
                }
                else
                {
                    t = tMax.z; tMax.z += tDelta.z; voxel.z += step.z; lastNormal = new int3(0, 0, -step.z);
                }
            }
            return false;
        }

        static bool IsSolid(EntityManager em, in VoxelWorldConfig config, in VoxelWorldState state, int3 voxel)
        {
            if (!VoxelMath.IsVoxelInWorld(voxel, config))
                return false;
            if (voxel.y > ViewSlice.Level || BuildingView.Hides(voxel))
                return false; // cut away from the view: the pointer goes through it
            int3 sub = VoxelMath.WorldToSubchunk(voxel, config.SubchunkSize);
            if (!state.LoadedSubchunks.TryGetValue(sub, out Entity entity))
                return false;
            int local = VoxelMath.LocalIndex(VoxelMath.WorldToLocal(voxel, config.SubchunkSize), config.SubchunkSize);
            return em.GetBuffer<VoxelCell>(entity, true)[local].Block != BlockIds.Air;
        }
    }
}
