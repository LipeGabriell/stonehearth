using Hearth.Village;
using Hearth.Voxels;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Client
{
    /// <summary>
    /// The predators' dens (H1-5) with their models (approved 19/12): the wolves' hollow under a
    /// rock bank and the bear's cave mouth, drawn where the den is marked on the ground, its mouth
    /// turned to the village. An empty den still stands.
    /// </summary>
    public static class DenArt
    {
        const string Wolf = "frontier/wolf_den", Bear = "frontier/bear_den";

        public static void Draw(EntityManager em)
        {
            if (!VoxArt.Ready) return;
            using var q = em.CreateEntityQuery(typeof(PredatorLair), typeof(ColonyBanner));
            if (q.IsEmpty) return;
            Entity colony = q.GetSingletonEntity();
            float2 village = em.GetComponentData<ColonyBanner>(colony).Cell.xz;
            foreach (PredatorLair den in em.GetBuffer<PredatorLair>(colony, true))
            {
                if (!den.Marked || ViewSlice.HidesThingAt(den.At.y)) continue;
                int quarter = OrcCamps.Facing(den.At, village);
                var at = Matrix4x4.TRS(new Vector3(den.At.x + 0.5f, den.At.y + VoxMesher.VoxelSize * 0.5f, den.At.z + 0.5f),
                    Quaternion.Euler(0f, quarter * 90f, 0f), Vector3.one);
                VoxArt.Draw(den.Kind == WildAnimalKind.Bear ? Bear : Wolf, at);
            }
        }
    }
}
