using System.Collections.Generic;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;

namespace Hearth.Voxels.Construction
{
    // One entry per gesture, including changes to neighbours and merged freehand sites.
    public sealed class DraftHistory
    {
        sealed class Snapshot
        {
            public Entity Id;
            public ConstructionSite Site;
            public BuildingSpec? Building;
            public BuildTask[] Tasks;
            public ManualWall[] Walls;
            public SiteOpening[] Openings;
            public SiteFixture[] Fixtures;

            static T[] Copy<T>(EntityManager em, Entity e) where T : unmanaged, IBufferElementData =>
                em.HasBuffer<T>(e) ? em.GetBuffer<T>(e, true).AsNativeArray().ToArray() : null;

            public Snapshot(EntityManager em, Entity e, ConstructionSite site)
            {
                Id = e;
                Site = site;
                if (em.HasComponent<BuildingSpec>(e)) Building = em.GetComponentData<BuildingSpec>(e);
                Tasks = Copy<BuildTask>(em, e);
                Walls = Copy<ManualWall>(em, e);
                Openings = Copy<SiteOpening>(em, e);
                Fixtures = Copy<SiteFixture>(em, e);
            }

            void Put<T>(EntityManager em, T[] values) where T : unmanaged, IBufferElementData
            {
                if (values == null) { if (em.HasBuffer<T>(Id)) em.RemoveComponent<T>(Id); return; }
                var buffer = em.HasBuffer<T>(Id) ? em.GetBuffer<T>(Id) : em.AddBuffer<T>(Id);
                buffer.CopyFrom(values);
            }

            public void Restore(EntityManager em)
            {
                if (!em.Exists(Id)) Id = em.CreateEntity(typeof(ConstructionSite), typeof(ScaffoldTower));
                em.SetComponentData(Id, Site);
                if (Building.HasValue) em.AddComponentData(Id, Building.Value);
                else if (em.HasComponent<BuildingSpec>(Id)) em.RemoveComponent<BuildingSpec>(Id);
                Put(em, Tasks);
                Put(em, Walls);
                Put(em, Openings);
                Put(em, Fixtures);
            }
        }

        readonly List<List<Snapshot>> steps = new();
        List<Snapshot> current;
        World world;

        // Reuse immutable copies for drafts untouched by the gesture.
        List<Snapshot> Read(EntityManager em)
        {
            var result = new List<Snapshot>();
            using var q = em.CreateEntityQuery(typeof(ConstructionSite), typeof(BuildTask));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                var site = em.GetComponentData<ConstructionSite>(e);
                if (!site.Draft) continue;
                var old = current?.Find(s => s.Id == e && s.Site.Version == site.Version &&
                    (s.Fixtures?.Length ?? 0) == (em.HasBuffer<SiteFixture>(e) ? em.GetBuffer<SiteFixture>(e).Length : 0));
                result.Add(old ?? new Snapshot(em, e, site));
            }
            return result;
        }

        bool Matches(List<Snapshot> other) => current != null && current.Count == other.Count && other.TrueForAll(current.Contains);

        public void Begin(EntityManager em)
        {
            if (world != em.World) { current = null; world = em.World; }
            var before = Read(em);
            if (!Matches(before)) steps.Clear();
            current = before;
        }

        public void End(EntityManager em)
        {
            var after = Read(em);
            if (Matches(after)) return;
            steps.Add(current);
            if (steps.Count > 32) steps.RemoveAt(0);
            current = after;
        }

        public bool Undo(EntityManager em)
        {
            Begin(em); // Invalidate after confirmation, deletion or loading another world.
            if (steps.Count == 0) return false;
            var before = steps[steps.Count - 1];
            steps.RemoveAt(steps.Count - 1);
            foreach (var s in current)
                if (!before.Exists(old => old.Id == s.Id)) em.DestroyEntity(s.Id);
            foreach (var s in before)
            {
                if (current.Contains(s)) continue;
                Entity previous = s.Id;
                s.Restore(em);
                if (previous != s.Id)
                    foreach (var step in steps)
                        foreach (var older in step)
                            if (older.Id == previous) older.Id = s.Id;
            }
            current = before;
            return true;
        }
    }
}
