using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>O caçador no pântano (H4-4): lagarto e sapo na zona de caça são presa como as outras. Bicho do
    /// pântano só tem corpo perto de gente: com a zona no pântano e nenhum à vista, ele vai até lá e espreita.</summary>
    public partial class VillagerSystem
    {
        /// <summary>Quanto espreita num lugar do pântano, e quanto espera para tentar de novo.</summary>
        const float LurkSeconds = 20f;
        const double LurkAgain = 45.0;
        /// <summary>Os bichos aparecem em volta de quem está lá, não nele: vale o que chega a tantos blocos da zona.</summary>
        const int SwampZoneMargin = 16;

        static bool IsSwampPrey(in SwampCreature c, HuntingArea? area) =>
            c.Kind is SwampCreatureKind.Lizard or SwampCreatureKind.Frog && c.Health > 0f && area is HuntingArea zone
            && new HuntingArea { Min = zone.Min - SwampZoneMargin, Max = zone.Max + SwampZoneMargin }.Contains(c.Position);

        /// <summary>A presa do pântano mais perto dentro da zona; ou, sem nenhuma, um lugar de lá para espreitar.</summary>
        bool TryHuntSwamp(Entity v, HuntingArea? area)
        {
            EntityManager em = EntityManager;
            if (area == null) return false;
            float3 at = em.GetComponentData<VillagerBody>(v).Position;
            Entity target = Entity.Null;
            float best = float.MaxValue;
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<SwampCreature>()))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                {
                    SwampCreature c = em.GetComponentData<SwampCreature>(e);
                    if (!IsSwampPrey(c, area) || Unreachable((int3)math.floor(c.Position))) continue;
                    if (_objectUse.TryGetValue(e, out Entity other) && em.Exists(other) && other != v) continue;
                    float d = math.distancesq(c.Position, at);
                    if (d < best) { best = d; target = e; }
                }
            if (target != Entity.Null)
            {
                _objectUse[target] = v;
                Begin(v, new VillagerTask { Kind = TaskKind.Hunt, Entity = target }, "caçando no pântano");
                return true;
            }
            SwampState s = Swamps.Of(em);
            if (s.Lizards + s.Frogs <= 0) return false;
            HuntingArea zone = area.Value;
            for (int tries = 0; tries < 6; tries++)
            {
                int2 column = _random.NextInt2(zone.Min.xz, zone.Max.xz + 1);
                if (!Swamps.InSwamp(em, new float3(column.x + 0.5f, zone.Min.y, column.y + 0.5f))) continue;
                if (!Nav.TryStandNear(ref _w, column, zone.Min.y, 8, out int3 spot) || _w.Water(spot) > 0 || Unreachable(spot)) continue;
                Begin(v, new VillagerTask { Kind = TaskKind.Hunt, Target = spot }, "indo caçar no pântano");
                return true;
            }
            return false;
        }

        /// <summary>A caçada no pântano: espreita (sem presa ainda), ou segue o bicho até o alcance do arco e o acerta
        /// de lá (as flechas são do SwampSystem, como em toda luta com eles).</summary>
        void DoHuntSwamp(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            HuntingArea? area = Hunting.Area(em, _colony);
            if (task.Entity == Entity.Null)
            {
                if (area == null || !Hunting.Eligible(em, v, _rules)) { Finish(v); return; }
                if (task.Step == 0)
                {
                    if (!StartWalk(v, task.Target)) { Fail(v, task.Target, "sem caminho até o pântano"); return; }
                    Next(v, ref task, 1, LurkSeconds);
                    SetStatus(v, "indo caçar no pântano");
                    return;
                }
                SetStatus(v, "de espreita no pântano");
                using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<SwampCreature>()))
                using (var all = q.ToComponentDataArray<SwampCreature>(Allocator.Temp))
                    foreach (SwampCreature c in all) if (IsSwampPrey(c, area)) { Finish(v); return; } // apareceu: a próxima escolha é ele
                task.Timer -= _dt;
                em.SetComponentData(v, task);
                if (task.Timer > 0f) return;
                _needCooldown[(v, TaskKind.Hunt)] = _now + LurkAgain;
                Finish(v);
                return;
            }
            if (!em.Exists(task.Entity) || !em.HasComponent<SwampCreature>(task.Entity))
            {
                if (task.Step == 1) GainExperience(v); // caiu sob as flechas dele
                Finish(v);
                return;
            }
            SwampCreature prey = em.GetComponentData<SwampCreature>(task.Entity);
            if (!IsSwampPrey(prey, area) || !Hunting.Eligible(em, v, _rules)) { Finish(v); return; }
            if (!InSwampRange(v, prey))
            {
                int3 cell = (int3)math.floor(prey.Position);
                if (Nav.Expansions > PathBudget) return;
                if (++task.Index > 5 || !StartWalk(v, cell)) { Fail(v, cell, "presa fora de alcance"); return; }
                task.Step = 0;
                task.Target = cell;
                Begin(v, task, "seguindo a presa");
                return;
            }
            if (task.Step == 0) { task.Step = 1; task.Index = 0; em.SetComponentData(v, task); SetStatus(v, "atirando na presa"); }
            VillagerBody b = em.GetComponentData<VillagerBody>(v);
            float3 to = prey.Position - b.Position;
            if (math.lengthsq(to.xz) > 0.01f) b.Heading = math.atan2(to.x, to.z);
            b.Working = true;
            em.SetComponentData(v, b);
        }

        bool InSwampRange(Entity v, in SwampCreature c)
        {
            float3 at = EntityManager.GetComponentData<VillagerBody>(v).Position;
            return math.distance(at, c.Position) <= Combat.BowReach - 0.5f && Combat.Sees(ref _w, at, c.Position);
        }

        /// <summary>Andando para a caça: já dá para atirar, ou a presa não é mais presa.</summary>
        bool HuntWalkOver(Entity v)
        {
            EntityManager em = EntityManager;
            Entity target = em.GetComponentData<VillagerTask>(v).Entity;
            if (target == Entity.Null) return false; // indo espreitar
            if (em.Exists(target) && em.HasComponent<SwampCreature>(target))
            {
                SwampCreature c = em.GetComponentData<SwampCreature>(target);
                return !IsSwampPrey(c, Hunting.Area(em, _colony)) || InSwampRange(v, c);
            }
            return !HuntActive(v, target) || InHuntingRange(v, em.GetComponentData<WildAnimal>(target));
        }
    }
}
