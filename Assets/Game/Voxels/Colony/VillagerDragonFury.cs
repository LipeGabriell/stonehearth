using System.Collections.Generic;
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
            if (em.HasComponent<DragonShoved>(v) && DruidSpells.HasOak(em, v)) em.RemoveComponent<DragonShoved>(v); // EXTRA-13: pele de carvalho, pé firme
            if (em.HasComponent<DragonShoved>(v))
            {
                DropTask(v);
                em.SetComponentData(v, new PathState());
                em.RemoveComponent<DragonShoved>(v);
            }
            if (!Combat.Fighter(em, v)) return;
            VillagerTask task = em.GetComponentData<VillagerTask>(v);
            bool cowering = task.Kind == TaskKind.Defend && task.Index == CowerMark;
            bool dreaded = DragonFury.Dreaded(em, v, _now);
            // O lutador intimidado larga o que fazia (a luta, o caminho) e decide já: recua. Uma ordem
            // de andar do jogador vale mais. Passado o prazo, larga o recuo e volta à vida dele.
            if (dreaded == cowering || task.Kind == TaskKind.None || task.Kind == TaskKind.MoveOrder) return;
            DropTask(v);
            em.SetComponentData(v, new PathState());
            _think[v] = 0f;
        }

        /// <summary>A marca (em VillagerTask.Index) de quem recua do rugido.</summary>
        const int CowerMark = -7;

        /// <summary>Intimidado: vai para longe do dragão (a 18 dele, ou o mais longe que der) e fica lá de guarda.</summary>
        bool TryCower(Entity v)
        {
            EntityManager em = EntityManager;
            if (!DragonFury.Dreaded(em, v, _now) || !em.HasComponent<DragonData>(_colony)) return false;
            DragonData d = em.GetComponentData<DragonData>(_colony);
            if (!d.Alive) return false;
            float3 at = em.GetComponentData<VillagerBody>(v).Position;
            float2 away = at.xz - d.Position.xz;
            float dist = math.length(away);
            var cower = new VillagerTask { Kind = TaskKind.Defend, Index = CowerMark, Timer = 2f };
            float angle = dist > 0.01f ? math.atan2(away.y, away.x) : 0f;
            // Do mais longe ao mais perto; em cada distância, um leque de até 90 graus para cada lado (reto
            // para trás pode ser parede, água ou beira). Lugar sem ligação é recusado sem busca (as ilhas).
            for (float reach = DragonFuryRules.CowerDistance; reach >= dist + 2f; reach -= 3f)
            {
                var goals = new List<int3>(7);
                for (int k = -3; k <= 3; k++)
                {
                    float a = angle + k * math.PI / 6f;
                    int2 col = (int2)math.floor(d.Position.xz + new float2(math.cos(a), math.sin(a)) * reach);
                    if (Nav.TryStandNear(ref _w, col, (int)math.floor(at.y + 0.01f), 4, out int3 spot)) goals.Add(spot);
                }
                if (goals.Count == 0 || !StartWalk(v, goals)) continue;
                Begin(v, cower, "recuando do dragão");
                return true;
            }
            Begin(v, cower, "intimidado pelo dragão");
            return true;
        }
    }
}
