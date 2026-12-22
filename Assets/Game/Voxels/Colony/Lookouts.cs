using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>A lookout post the player marked, high up (on a tower they built): an archer goes
    /// up there and keeps watch. On the colony.</summary>
    [InternalBufferCapacity(4)]
    public struct LookoutPost : IBufferElementData
    {
        /// <summary>Where the archer stands (the cell over the block clicked).</summary>
        public int3 Cell;
    }

    /// <summary>
    /// Watchtowers are built, not made: the player raises a tower of blocks as they like, marks a
    /// lookout post on top, and an archer climbs up there and keeps watch. Only by a real way up:
    /// a ladder, stairs, a slope (like any walk; nobody climbs a wall), or they say they cannot
    /// get there. The higher the post above the ground around it, the earlier a raid is seen and
    /// the farther the archer up there shoots.
    /// </summary>
    public static class Lookouts
    {
        public const int Most = 6;
        /// <summary>Blocks of height for each extra share of warning: 6 blocks up, twice the warning; 12, three times.</summary>
        public const float BlocksPerWarning = 6f;
        public const float MostWarningFactor = 3f;
        /// <summary>The bow reaches this much farther for each block the archer stands above the ground around.</summary>
        public const float ReachPerBlock = 0.6f;
        public const float MostReachBonus = 6f;
        /// <summary>How long an archer keeps watch before seeing to themselves (eating, sleeping).</summary>
        public const float WatchSeconds = WorldTime.DayLength / 24f;

        public static DynamicBuffer<LookoutPost> Of(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            if (!em.HasBuffer<LookoutPost>(colony)) em.AddBuffer<LookoutPost>(colony);
            return em.GetBuffer<LookoutPost>(colony);
        }

        public static bool IsPost(EntityManager em, int3 cell)
        {
            foreach (LookoutPost p in Of(em)) if (p.Cell.Equals(cell)) return true;
            return false;
        }

        /// <summary>Mark a post there, or take away the one there. False when there are already the most.</summary>
        public static bool Toggle(EntityManager em, int3 cell, out bool added)
        {
            DynamicBuffer<LookoutPost> posts = Of(em);
            for (int i = 0; i < posts.Length; i++)
                if (posts[i].Cell.Equals(cell)) { posts.RemoveAt(i); added = false; return true; }
            added = true;
            if (posts.Length >= Most) return false;
            posts.Add(new LookoutPost { Cell = cell });
            return true;
        }

        /// <summary>
        /// How high a post stands above the ground around it: the drop to the lowest of the
        /// grounds three blocks off on each side (the tower's foot, a cliff below it).
        /// </summary>
        public static int Height(ref VoxelReader w, int3 post)
        {
            int lowest = post.y;
            foreach (int3 side in new[] { new int3(3, 0, 0), new int3(-3, 0, 0), new int3(0, 0, 3), new int3(0, 0, -3) })
            {
                int3 c = post + side;
                int y = c.y;
                // Down to the first solid ground (a little way at most).
                while (y > post.y - 32 && !w.IsSolid(new int3(c.x, y - 1, c.z))) y--;
                lowest = math.min(lowest, y);
            }
            return math.max(0, post.y - lowest);
        }

        /// <summary>How many times earlier a raid is seen with a lookout this many blocks up.</summary>
        public static float WarningFactor(int height) => math.min(MostWarningFactor, 1f + height / BlocksPerWarning);

        public static float ReachBonus(int height) => math.min(MostReachBonus, height * ReachPerBlock);

        /// <summary>Is this villager keeping watch at a post now (up there, the watch begun)?</summary>
        public static bool OnWatch(EntityManager em, Entity v, out int3 post)
        {
            post = default;
            if (!em.HasComponent<VillagerTask>(v)) return false;
            VillagerTask t = em.GetComponentData<VillagerTask>(v);
            if (t.Kind != TaskKind.Lookout || t.Step < 2) return false;
            post = t.Target;
            return em.GetComponentData<VillagerBody>(v).Feet.Equals(post);
        }
    }

    [System.Serializable]
    public struct PatrolPoint : IBufferElementData
    {
        public int Group;
        public bool Watch;
        public byte Policy; // 0 follow village, 1 attack, 2 hold, 3 withdraw
        public int3 Cell;
    }

    public static class Patrols
    {
        public static DynamicBuffer<PatrolPoint> Points(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            return em.HasBuffer<PatrolPoint>(colony) ? em.GetBuffer<PatrolPoint>(colony) : em.AddBuffer<PatrolPoint>(colony);
        }

        /// <summary>Pode andar a ronda: lutador de ofício, ou (EXTRA-2) miliciano convocado.</summary>
        public static bool Eligible(EntityManager em, Entity e)
        {
            if (!em.HasComponent<Villager>(e)) return false;
            Villager who = em.GetComponentData<Villager>(e);
            if (who.IsTrader || who.Retired) return false;
            return Professions.Fights(who.Profession) || Militia.Mustered(em, e);
        }

        /// <summary>EXTRA-2: miliciano (não lutador de ofício) posto na ronda.</summary>
        public static bool MilitiaOnPatrol(EntityManager em, Entity e) =>
            em.HasComponent<Villager>(e) && em.GetComponentData<Villager>(e).PatrolGroup > 0 && !Professions.Fights(em.GetComponentData<Villager>(e).Profession);

        public static void Assign(EntityManager em, Entity e, int group, bool night, bool always = false)
        {
            if (!em.HasComponent<Villager>(e)) return;
            var who = em.GetComponentData<Villager>(e);
            if (group > 0 && !Eligible(em, e)) return;
            if (who.IsTrader || who.Retired) return;
            who.PatrolGroup = group;
            who.PatrolNext = 0;
            who.NightDuty = group > 0 && night;
            who.AlwaysDuty = group > 0 && always;
            em.SetComponentData(e, who);
            if (em.GetComponentData<VillagerTask>(e).Kind == TaskKind.Patrol)
            {
                em.SetComponentData(e, new VillagerTask());
                em.SetComponentData(e, new PathState());
            }
        }

        public static bool Toggle(EntityManager em, int group, int3 cell)
        {
            var points = Points(em);
            for (int i = 0; i < points.Length; i++)
                if (points[i].Group == group && points[i].Cell.Equals(cell))
                {
                    points.RemoveAt(i);
                    return false;
                }
            points.Add(new PatrolPoint { Group = group, Cell = cell });
            return true;
        }

        public static bool OnShift(in Villager who, bool night) => who.AlwaysDuty || who.NightDuty == night;

        public static PatrolPoint Assigned(EntityManager em, in Villager who)
        {
            if (who.PatrolGroup == 0) return default;
            var colony = Colony.Ensure(em);
            if (!em.HasBuffer<PatrolPoint>(colony)) return default;
            var points = em.GetBuffer<PatrolPoint>(colony, true);
            PatrolPoint first = default;
            int count = 0;
            foreach (var p in points)
            {
                if (p.Group != who.PatrolGroup) continue;
                if (count == 0) first = p;
                if (count++ == who.PatrolNext) return p;
            }
            return first;
        }

        /// <summary>O próximo ponto da ronda de quem pode andá-la (o lutador de ofício; EXTRA-2: o miliciano
        /// só enquanto convocado, e dispensado ele sai dela).</summary>
        public static bool Next(EntityManager em, Entity v, in Villager who, out int3 point)
        {
            point = default;
            if (who.PatrolGroup > 0 && !Professions.Fights(who.Profession) && Militia.Mustered(em, v)) return Points(em, who, out point);
            return Next(em, who, out point);
        }

        public static bool Next(EntityManager em, in Villager who, out int3 point)
        {
            point = default;
            if (who.PatrolGroup <= 0 || !Professions.Fights(who.Profession)) return false;
            return Points(em, who, out point);
        }

        static bool Points(EntityManager em, in Villager who, out int3 point)
        {
            point = default;
            Entity colony = Colony.Ensure(em);
            if (!em.HasBuffer<PatrolPoint>(colony)) return false;
            var points = em.GetBuffer<PatrolPoint>(colony,true);
            int count = 0;
            foreach (var p in points)
            {
                if (p.Group != who.PatrolGroup) continue;
                if (count == 0) point = p.Cell;
                if (count++ == who.PatrolNext) { point = p.Cell; return true; }
            }
            return count > 0;
        }
    }
}
