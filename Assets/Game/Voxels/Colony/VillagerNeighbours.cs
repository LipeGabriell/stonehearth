using Hearth.Voxels;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    public partial class VillagerSystem
    {
        /// <summary>
        /// Um personagem da caravana vizinha (H2-3) fora da estrada, num encontro: o guarda vai no orc
        /// de pé mais perto do ponto e luta (os golpes são do RaidSystem); o mercador espera ali.
        /// </summary>
        static readonly float3[] Sides = { new float3(1f, 0f, 0f), new float3(-1f, 0f, 0f), new float3(0f, 0f, 1f), new float3(0f, 0f, -1f) };

        void NeighbourFight(Entity v)
        {
            EntityManager em = EntityManager;
            Villager who = em.GetComponentData<Villager>(v);
            float3 at = em.GetComponentData<VillagerBody>(v).Position;
            if (Professions.Fights(who.Profession))
            {
                Entity target = Entity.Null;
                // H3-2: em socorro numa vila vizinha (ou guarda dela), procura os orcs que atacam a vila mais longe.
                float best = TravelRules.QuietReach * (em.HasComponent<TownRescue>(v) || em.HasComponent<TownFigurant>(v) ? 3f : 1.5f);
                float3 targetAt = default;
                using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<Raider>(), ComponentType.Exclude<Travelling>(), ComponentType.Exclude<AtCamp>()))
                using (var orcs = q.ToEntityArray(Allocator.Temp))
                    foreach (Entity orc in orcs)
                    {
                        Raider r = em.GetComponentData<Raider>(orc);
                        if (r.Health <= 0f) continue;
                        float d = math.distance(r.Position, at) * (Ambushes.Looting(em, orc) ? 0.5f : 1f);
                        if (d >= best) continue;
                        best = d;
                        target = orc;
                        targetAt = r.Position;
                    }
                if (target != Entity.Null)
                {
                    float reach = Combat.Ranged(who.Profession) ? Combat.Reach(who.Profession) - 1f : Combat.MeleeReach - 0.4f;
                    int3 rf = (int3)math.floor(targetAt + new float3(0f, 0.01f, 0f));
                    if (math.distance(targetAt, at) > reach)
                    {
                        // Ao lado de onde o orc está de fato (ele pode estar parado fora do centro da
                        // célula, preso na luta): as quatro células a 1 bloco dele, a mais perto primeiro.
                        _goals.Clear();
                        foreach (float3 step in Sides)
                        {
                            int3 c = (int3)math.floor(targetAt + step + new float3(0f, 0.01f, 0f));
                            if (Nav.IsStandable(ref _w, c) && !_goals.Contains(c)) _goals.Add(c);
                        }
                        _goals.Sort((p, q) => math.distancesq(VillagerBody.Centre(p), at).CompareTo(math.distancesq(VillagerBody.Centre(q), at)));
                        if (_goals.Count == 0) Nav.WorkSpots(ref _w, rf, _goals);
                        if (_goals.Count == 0 || !StartWalk(v, _goals)) { Wait(v); return; }
                    }
                    Begin(v, new VillagerTask { Kind = TaskKind.Defend, Entity = target, Target = rf, Extra = (int3)math.floor(at), Timer = 1.5f }, "defendendo a caravana");
                    return;
                }
            }
            // H3-2: o guarda aliado, sem orc por perto, fica junto do estandarte da vila que veio ajudar.
            if (em.HasComponent<AllyGuard>(v))
            {
                int3 banner = Banners.HomeCell(em);
                if (math.distance(at, VillagerBody.Centre(banner)) > 10f && Nav.TryStandNear(ref _w, banner.xz + new int2(3, 3), banner.y, 6, out int3 spot) && StartWalk(v, spot))
                {
                    Begin(v, new VillagerTask { Kind = TaskKind.Wander, Target = spot, Timer = 1f }, "indo ao estandarte");
                    return;
                }
            }
            Wait(v);

            void Wait(Entity x) =>
                Begin(x, new VillagerTask { Kind = TaskKind.Wander, Target = em.GetComponentData<VillagerBody>(x).Feet, Timer = 1f }, "esperando na estrada");
        }
    }
}
