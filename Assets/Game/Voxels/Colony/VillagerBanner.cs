using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    public partial class VillagerSystem
    {
        bool _bannerOut;

        /// <summary>How near its place the carrier raises the banner (blocks, across).</summary>
        const float BannerRaiseReach = 2f;

        /// <summary>
        /// The banner out of its place (H1-4): whoever carries it takes it home and raises it there;
        /// lying on the ground near the village (not in the orc camp), the first villager free to go
        /// fetches it (one at a time). True when that is what they do now.
        /// </summary>
        bool TryBanner(Entity v)
        {
            EntityManager em = EntityManager;
            BannerState s = Banners.Of(em);
            if (s.Place == BannerPlace.Villager)
            {
                if (s.Carrier != v) return false;
                Begin(v, new VillagerTask { Kind = TaskKind.RaiseBanner, Target = Banners.HomeCell(em) }, "levando o estandarte de volta");
                return true;
            }
            if (s.Place != BannerPlace.Ground || em.HasComponent<Child>(v) || Banners.NearCamp(em, s.Cell)) return false;
            if (math.distance((float3)s.Cell, (float3)Banners.HomeCell(em)) > Combat.BannerFetchReach || !_w.IsLoaded(s.Cell)) return false;
            using (NativeArray<Entity> all = _villagers.ToEntityArray(Allocator.Temp))
                foreach (Entity other in all)
                    if (other != v && em.GetComponentData<VillagerTask>(other).Kind == TaskKind.FetchBanner) return false;
            Begin(v, new VillagerTask { Kind = TaskKind.FetchBanner, Target = s.Cell }, "indo buscar o estandarte");
            return true;
        }

        /// <summary>To the banner on the ground; there, picked up (then TryBanner takes it home).</summary>
        void DoFetchBanner(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            BannerState s = Banners.Of(em);
            if (s.Place != BannerPlace.Ground || !s.Cell.Equals(task.Target)) { Finish(v); return; }
            if (task.Step == 0)
            {
                bool near = math.distance(em.GetComponentData<VillagerBody>(v).Position.xz, VillagerBody.Centre(task.Target).xz) <= BannerRaiseReach;
                if (!near && !WalkToWork(v, task.Target, includeTarget: true)
                    && !(Nav.TryStandNear(ref _w, task.Target.xz, task.Target.y, 3, out int3 spot) && StartWalk(v, spot)))
                {
                    SetStatus(v, "sem caminho até o estandarte");
                    Finish(v);
                    return;
                }
                Next(v, ref task, 1, Combat.BannerPickUpSeconds);
                return;
            }
            if (math.distance(em.GetComponentData<VillagerBody>(v).Position.xz, VillagerBody.Centre(task.Target).xz) > BannerRaiseReach + 1f)
            {
                Finish(v); // could not get near: try again
                return;
            }
            if (!Work(v, ref task, task.Target)) return;
            Banners.PickUp(em, v, _now);
            Finish(v);
        }

        /// <summary>The carrier to the banner's place; there, raising it (the work kept if interrupted).</summary>
        void DoRaiseBanner(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            BannerState s = Banners.Of(em);
            if (s.Place != BannerPlace.Villager || s.Carrier != v) { Finish(v); return; }
            int3 home = task.Target;
            bool near = math.distance(em.GetComponentData<VillagerBody>(v).Position.xz, VillagerBody.Centre(home).xz) <= BannerRaiseReach
                && math.abs(em.GetComponentData<VillagerBody>(v).Position.y - home.y) <= 2.5f;
            if (task.Step == 0)
            {
                if (!near && !WalkToWork(v, home, includeTarget: true)
                    && !(Nav.TryStandNear(ref _w, home.xz, home.y, 3, out int3 spot) && StartWalk(v, spot)))
                {
                    SetStatus(v, "sem caminho até o lugar do estandarte");
                    Finish(v);
                    return;
                }
                Next(v, ref task, 1, math.max(0.01f, Combat.BannerRaiseSeconds - s.Raise));
                return;
            }
            if (!near) { Finish(v); return; } // not there after all: walk again
            SetStatus(v, "erguendo o estandarte");
            float before = task.Timer;
            bool done = Work(v, ref task, home);
            s.Raise = math.min(Combat.BannerRaiseSeconds, s.Raise + math.max(0f, before - task.Timer));
            if (!done)
            {
                Banners.Set(em, s);
                return;
            }
            Banners.Raised(em);
            Finish(v);
        }
    }
}
