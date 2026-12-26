using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Client
{
    /// <summary>What the village sees: raiders and predators are drawn (and can be picked) only
    /// within sight of a villager. A lookout on watch sees farther, the higher the post.</summary>
    public static class Sight
    {
        /// <summary>How far a villager on the ground sees, in blocks.</summary>
        public const float Reach = 22f;
        /// <summary>What each block of height adds for a lookout on watch, and the most it adds.</summary>
        public const float PerBlockOfHeight = 2.5f, MostFromHeight = 30f;

        static readonly List<(float3 at, float reachSq)> s_eyes = new List<(float3, float)>();
        static int s_frame = -1;
        static ulong s_world;

        public static float LookoutReach(int height) => Reach + math.min(MostFromHeight, height * PerBlockOfHeight);

        /// <summary>Bancada de depuração (ver-tudo): desenha orcs e predadores fora da vista dos aldeões.</summary>
        public static bool SeeAll;

        public static bool Sees(EntityManager em, float3 at)
        {
            if (SeeAll) return true;
            if (s_frame != Time.frameCount || s_world != em.World.SequenceNumber) Refresh(em);
            foreach (var eye in s_eyes)
                if (math.distancesq(eye.at, at) <= eye.reachSq) return true;
            return false;
        }

        static void Refresh(EntityManager em)
        {
            s_frame = Time.frameCount;
            s_world = em.World.SequenceNumber;
            s_eyes.Clear();
            using var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerBody));
            if (q.IsEmpty) return;
            using var all = q.ToEntityArray(Allocator.Temp);
            VoxelReader world = default;
            bool hasWorld = false;
            foreach (Entity v in all)
            {
                if (em.GetComponentData<Villager>(v).IsTrader || em.HasComponent<Away>(v) || em.HasComponent<Captive>(v)) continue;
                float reach = Reach;
                if (em.HasComponent<VillagerTask>(v) && Lookouts.OnWatch(em, v, out int3 post))
                {
                    if (!hasWorld) { world = VoxelReader.Create(em); hasWorld = true; }
                    reach = LookoutReach(Lookouts.Height(ref world, post));
                }
                s_eyes.Add((em.GetComponentData<VillagerBody>(v).Position, reach * reach));
            }
        }
    }
}
