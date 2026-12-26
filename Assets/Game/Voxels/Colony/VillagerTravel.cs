using Hearth.Voxels;
using Unity.Entities;

namespace Hearth.Village
{
    public partial class VillagerSystem
    {
        bool _anyJourney;

        /// <summary>
        /// A villager of a travelling group (BASE-2). On the road: out of the world like someone
        /// away, except that food and sleep run (the group stops for them together, TravelSystem)
        /// and health does not mend. At a meeting on the road: stays with the group, a fighter
        /// taking on the enemy in reach. True when handled (nothing else to do this frame).
        /// </summary>
        bool Journey(Entity v)
        {
            EntityManager em = EntityManager;
            if (em.HasComponent<Travelling>(v))
            {
                FlushWalks();
                DropTask(v);
                float health = em.GetComponentData<VillagerNeeds>(v).Health;
                UpdateNeeds(v);
                if (!em.Exists(v)) return true;
                VillagerNeeds needs = em.GetComponentData<VillagerNeeds>(v);
                if (needs.Health > health)
                {
                    needs.Health = health;
                    em.SetComponentData(v, needs);
                }
                SetStatus(v, Travel.Status(em, v));
                return true;
            }
            if (Travel.Escaping(em, v) && !em.HasComponent<KnockedOut>(v) && em.GetComponentData<VillagerTask>(v).Kind is TaskKind.None or TaskKind.Defend)
            {
                // EXTRA-4: largou a luta: só anda até a estrada (a ordem vem do grupo), sem voltar a ela.
                FlushWalks();
                DropTask(v);
                em.SetComponentData(v, new PathState());
                UpdateNeeds(v);
                if (em.Exists(v)) SetStatus(v, Travel.Status(em, v));
                return true;
            }
            if (!Travel.Holding(em, v) || em.HasComponent<KnockedOut>(v)) return false;
            if (Professions.Fights(em.GetComponentData<Villager>(v).Profession) && _localEnemies.Count > 0) return false;
            FlushWalks();
            DropTask(v);
            UpdateNeeds(v);
            if (em.Exists(v)) SetStatus(v, Travel.Status(em, v));
            return true;
        }
    }
}
