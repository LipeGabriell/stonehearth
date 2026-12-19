using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    public partial class VillagerSystem
    {
        bool _anyAssault;

        /// <summary>
        /// A villager of the attack on the orc camp (H1-3), at the camp: a fighter goes for the
        /// nearest orc in sight; with none, they go to the objective (the one picked works it, the
        /// others stand guard by it; for the loot each takes a pile from the depot). A captive freed
        /// waits there for the group to leave. Nothing else (no meal, no bed, no work) until home.
        /// On the road the journey runs them (false here). True when handled.
        /// </summary>
        bool Assault(Entity v)
        {
            EntityManager em = EntityManager;
            if (!em.HasComponent<Assaulting>(v) || em.HasComponent<OnJourney>(v)) return false;
            if (!CampAssaults.Has(em, out _, out CampAssault a) || a.Phase != AssaultPhase.Fighting) return false;
            float3 at = em.GetComponentData<VillagerBody>(v).Position;
            if (em.GetComponentData<Assaulting>(v).Freed)
            {
                Begin(v, new VillagerTask { Kind = TaskKind.Defend, Timer = 2f }, "esperando o grupo para voltar");
                return true;
            }
            Villager villager = em.GetComponentData<Villager>(v);
            if (AssaultTarget(v, at, out Entity orc, out float3 orcAt))
            {
                float reach = Combat.Ranged(villager.Profession) ? Combat.Reach(villager.Profession) - 1f : Combat.MeleeReach - 0.4f;
                int3 rf = (int3)math.floor(orcAt + new float3(0f, 0.01f, 0f));
                if (math.distance(at, orcAt) > reach)
                {
                    Nav.WorkSpots(ref _w, rf, _goals);
                    if (_goals.Count == 0 || !StartWalk(v, _goals)) { Begin(v, new VillagerTask { Kind = TaskKind.Defend, Timer = 1f }, "sem caminho até o orc"); return true; }
                }
                Begin(v, new VillagerTask { Kind = TaskKind.Defend, Entity = orc, Target = rf, Extra = (int3)math.floor(at), Timer = 1.5f },
                    Combat.Ranged(villager.Profession) ? "atirando nos orcs do acampamento" : "atacando o acampamento");
                return true;
            }
            if (!CampAssaults.Target(em, a.Objective, out _, out CampStructure s))
            {
                Begin(v, new VillagerTask { Kind = TaskKind.Defend, Timer = 2f }, "esperando no acampamento");
                return true;
            }
            float3 spot = VillagerBody.Centre(s.Cell);
            bool worker = a.Worker == v;
            string doing = worker ? CampAssaults.DoingOf(a.Objective) : "guardando o objetivo";
            if (a.Objective == CampObjective.Loot && Carried(v).Count == 0 && CampAssaults.LootPiles(em) > 0)
            {
                worker = true;
                doing = "pegando o saque";
                if (math.distance(at.xz, spot.xz) <= CampRules.WorkerReach && math.abs(at.y - spot.y) <= 2.5f && CampAssaults.TakePile(em, v))
                    doing = "levando o saque";
            }
            else if (a.Objective == CampObjective.Loot) doing = Carried(v).Count > 0 ? "levando o saque" : doing;
            // The worker stands at the structure, the others round it.
            float stay = worker ? CampRules.WorkerReach - 0.6f : CampRules.ObjectiveClear - 2f;
            if (math.distance(at.xz, spot.xz) > stay || math.abs(at.y - spot.y) > 2.5f)
            {
                bool walking;
                if (worker)
                {
                    Nav.WorkSpots(ref _w, s.Cell, _goals);
                    walking = _goals.Count > 0 && StartWalk(v, _goals);
                }
                else
                {
                    int2 around = s.Cell.xz + new int2((v.Index % 5) - 2, (v.Index / 5 % 5) - 2);
                    walking = Nav.TryStandNear(ref _w, around, s.Cell.y, 3, out int3 guard) && StartWalk(v, guard);
                }
                if (!walking) doing = "sem caminho até o objetivo";
            }
            Begin(v, new VillagerTask { Kind = TaskKind.Defend, Target = s.Cell, Timer = 1f }, doing);
            return true;
        }

        /// <summary>The nearest orc in the world within sight of an attacker, the less taken first (as at home).</summary>
        bool AssaultTarget(Entity v, float3 at, out Entity target, out float3 position)
        {
            EntityManager em = EntityManager;
            target = Entity.Null;
            position = default;
            float bestScore = float.MaxValue;
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Raider>(), ComponentType.Exclude<Travelling>());
            using var orcs = q.ToEntityArray(Allocator.Temp);
            if (orcs.Length == 0) return false;
            using var tq = em.CreateEntityQuery(typeof(VillagerTask), typeof(Assaulting));
            using var tasks = tq.ToComponentDataArray<VillagerTask>(Allocator.Temp);
            foreach (Entity o in orcs)
            {
                Raider r = em.GetComponentData<Raider>(o);
                if (r.Health <= 0f || r.State == RaiderState.Gone) continue;
                float d = math.distance(r.Position, at);
                if (d > CampRules.AssaultSight) continue;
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
