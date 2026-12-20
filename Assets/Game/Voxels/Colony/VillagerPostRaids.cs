using System.Collections.Generic;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// H2-4, do lado dos aldeões: num posto atacado quem não luta se abriga (como no alerta da
    /// vila); o inimigo perto de um posto só chama os lutadores de lá; e quem foi mandado a um
    /// posto (reforço ou retomada) luta lá e, com o posto tomado e sem orc de pé, ergue o marco.
    /// </summary>
    public partial class VillagerSystem
    {
        /// <summary>Os assentamentos com o bando dos orcs dentro agora.</summary>
        readonly HashSet<Entity> _postsAttacked = new HashSet<Entity>();

        void RefreshPostsAttacked()
        {
            _postsAttacked.Clear();
            if (_places.Single) return;
            EntityManager em = EntityManager;
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Raider>(), ComponentType.ReadOnly<PostRaider>(), ComponentType.Exclude<Travelling>());
            using var all = q.ToComponentDataArray<Raider>(Allocator.Temp);
            foreach (Raider r in all)
            {
                Entity place = _places.Of(r.Position);
                if (place != _colony) _postsAttacked.Add(place);
            }
        }

        /// <summary>O posto onde este aldeão mora está sob ataque?</summary>
        bool PostAttacked(Entity v) => _postsAttacked.Count > 0 && _postsAttacked.Contains(HomeOf(v));

        /// <summary>O lugar por que este aldeão responde: o posto a que foi mandado, ou a casa dele.</summary>
        Entity DefendsPlace(Entity v)
        {
            EntityManager em = EntityManager;
            if (!_places.Single && em.HasComponent<PostRelief>(v))
            {
                Entity post = PostRaids.PostAt(em, em.GetComponentData<PostRelief>(v).Site);
                if (post != Entity.Null) return em.GetComponentData<Outpost>(post).Place;
            }
            return HomeOf(v);
        }

        /// <summary>Há inimigo à vista no assentamento deste lutador (com um só, qualquer um)?</summary>
        bool LocalEnemyFor(Entity v)
        {
            if (_localEnemies.Count == 0) return false;
            if (_places.Single) return true;
            Entity place = DefendsPlace(v);
            foreach (Entity e in _localEnemies)
                if (EnemyPosition(e, out float3 at) && _places.Of(at) == place) return true;
            return false;
        }

        /// <summary>
        /// Um lutador mandado a um posto (H2-4), já lá: vai atrás do orc mais perto; sem orc, com o
        /// posto tomado, um deles ergue o marco de novo (10 s) e os outros guardam; senão guarda o
        /// marco. Nada mais (comida e cama são de casa). Na estrada, a viagem cuida dele (false).
        /// </summary>
        bool Relief(Entity v)
        {
            EntityManager em = EntityManager;
            if (!em.HasComponent<PostRelief>(v) || em.HasComponent<OnJourney>(v)) return false;
            Entity post = PostRaids.PostAt(em, em.GetComponentData<PostRelief>(v).Site);
            if (post == Entity.Null)
            {
                em.RemoveComponent<PostRelief>(v);
                return false;
            }
            Outpost p = em.GetComponentData<Outpost>(post);
            if (p.Place == Entity.Null || (p.Phase != OutpostPhase.Founded && p.Phase != OutpostPhase.Taken)) return false;
            float3 at = em.GetComponentData<VillagerBody>(v).Position;
            if (_places.Of(at) != p.Place) return false; // ainda não chegou
            Villager villager = em.GetComponentData<Villager>(v);
            bool retake = p.Phase == OutpostPhase.Taken;
            if (ReliefTarget(at, p.Place, out Entity orc, out float3 orcAt))
            {
                float reach = Combat.Ranged(villager.Profession) ? Combat.Reach(villager.Profession) - 1f : Combat.MeleeReach - 0.4f;
                int3 rf = (int3)math.floor(orcAt + new float3(0f, 0.01f, 0f));
                if (math.distance(at, orcAt) > reach)
                {
                    Nav.WorkSpots(ref _w, rf, _goals);
                    if (_goals.Count == 0 || !StartWalk(v, _goals)) { Begin(v, new VillagerTask { Kind = TaskKind.Defend, Timer = 1f }, "sem caminho até o orc"); return true; }
                }
                Begin(v, new VillagerTask { Kind = TaskKind.Defend, Entity = orc, Target = rf, Extra = (int3)math.floor(at), Timer = 1.5f },
                    retake ? "retomando o posto" : "defendendo o posto");
                return true;
            }
            if (retake && p.Raise < OutpostRules.RaiseSeconds && InFlight(post, TaskKind.RaiseMarker, default) == 0)
            {
                Begin(v, new VillagerTask { Kind = TaskKind.RaiseMarker, Entity = post, Target = p.Site, Count = 1 }, "erguendo o marco de novo");
                return true;
            }
            if (math.distance(at.xz, VillagerBody.Centre(p.Site).xz) > 6f)
            {
                int2 around = p.Site.xz + new int2((v.Index % 5) - 2, (v.Index / 5 % 5) - 2);
                if (Nav.TryStandNear(ref _w, around, p.Site.y, 3, out int3 guard)) StartWalk(v, guard);
            }
            Begin(v, new VillagerTask { Kind = TaskKind.Defend, Target = p.Site, Timer = 2f }, retake ? "guardando o marco" : "guardando o posto");
            return true;
        }

        /// <summary>O orc de pé mais perto na área do posto (ou a até ReliefSight), o menos atacado primeiro.</summary>
        bool ReliefTarget(float3 at, Entity place, out Entity target, out float3 position)
        {
            EntityManager em = EntityManager;
            target = Entity.Null;
            position = default;
            float bestScore = float.MaxValue;
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Raider>(), ComponentType.Exclude<Travelling>());
            using var orcs = q.ToEntityArray(Allocator.Temp);
            if (orcs.Length == 0) return false;
            using var tq = em.CreateEntityQuery(typeof(VillagerTask), typeof(PostRelief));
            using var tasks = tq.ToComponentDataArray<VillagerTask>(Allocator.Temp);
            foreach (Entity o in orcs)
            {
                Raider r = em.GetComponentData<Raider>(o);
                if (r.Health <= 0f || r.State == RaiderState.Gone) continue;
                float d = math.distance(r.Position, at);
                if (d > OutpostRules.ReliefSight && _places.Of(r.Position) != place) continue;
                int takenBy = 0;
                foreach (VillagerTask t in tasks) if (t.Kind == TaskKind.Defend && t.Entity == o) takenBy++;
                float score = (d * d + 1f) * (1f + 2f * takenBy);
                if (score >= bestScore) continue;
                bestScore = score;
                target = o;
                position = r.Position;
            }
            return target != Entity.Null;
        }
    }
}
