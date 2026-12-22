using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// H4-6, Fúria Vulcânica, no aldeão: quem as asas empurraram larga o que fazia (o corpo já foi
    /// posto onde o empurrão parou); o lutador intimidado pelo rugido se afasta do dragão e não
    /// bate nele até a intimidação passar.
    /// </summary>
    public partial class VillagerSystem
    {
        void UpdateDragonShove(Entity v)
        {
            EntityManager em = EntityManager;
            if (em.HasComponent<DragonShoved>(v))
            {
                DropTask(v);
                em.SetComponentData(v, new PathState());
                em.RemoveComponent<DragonShoved>(v);
            }
            // O lutador intimidado larga o que fazia (a luta, o caminho) e decide de novo: recua.
            if (!DragonFury.Dreaded(em, v, _now) || !Combat.Fighter(em, v)) return;
            VillagerTask task = em.GetComponentData<VillagerTask>(v);
            if ((task.Kind == TaskKind.Defend && task.Entity == Entity.Null) || task.Kind == TaskKind.MoveOrder || task.Kind == TaskKind.None) return; // já recuando
            DropTask(v);
            em.SetComponentData(v, new PathState());
        }

        /// <summary>Intimidado: vai para longe do dragão (a até 18 dele) e fica lá de guarda.</summary>
        bool TryCower(Entity v)
        {
            EntityManager em = EntityManager;
            if (!DragonFury.Dreaded(em, v, _now) || !em.HasComponent<DragonData>(_colony)) return false;
            DragonData d = em.GetComponentData<DragonData>(_colony);
            if (!d.Alive) return false;
            float3 at = em.GetComponentData<VillagerBody>(v).Position;
            float2 away = at.xz - d.Position.xz;
            float dist = math.length(away);
            if (dist < DragonFuryRules.CowerDistance)
            {
                float2 dir = dist > 0.01f ? away / dist : new float2(1f, 0f);
                int2 col = (int2)math.floor(at.xz + dir * (DragonFuryRules.CowerDistance - dist + 1f));
                if (Nav.TryStandNear(ref _w, col, (int)math.floor(at.y + 0.01f), 6, out int3 spot) && StartWalk(v, spot))
                {
                    Begin(v, new VillagerTask { Kind = TaskKind.Defend, Timer = 2f }, "recuando do dragão");
                    return true;
                }
            }
            Begin(v, new VillagerTask { Kind = TaskKind.Defend, Timer = 2f }, "intimidado pelo dragão");
            return true;
        }
    }
}
