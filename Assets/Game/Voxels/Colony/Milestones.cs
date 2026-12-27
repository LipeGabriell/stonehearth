using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;

namespace Hearth.Village
{
    /// <summary>Goals reached so far (one bit per goal in Milestones.All). Once reached, kept.</summary>
    public struct ColonyMilestones : IComponentData
    {
        public int Reached;
        public bool Has(int goal) => (Reached & (1 << goal)) != 0;
    }

    /// <summary>
    /// Optional goals that guide a new village from camp to a small working town (the notebook's
    /// "marcos opcionais"): each pays a few coins and a line in the diary when first reached.
    /// </summary>
    public static class Milestones
    {
        public struct Goal
        {
            public string Name;
            public string Hint;
            public int Reward;
            /// <summary>Shown as "???" until reached (a surprise for the player).</summary>
            public bool Hidden;
        }

        /// <summary>A rescue party brought captives home (for the hidden goal).</summary>
        public static void MarkRescue(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            if (!em.HasComponent<ColonyUnlocks>(colony)) em.AddComponentData(colony, new ColonyUnlocks()); // an older save's colony
            ColonyUnlocks u = em.GetComponentData<ColonyUnlocks>(colony);
            u.Flags |= RescueFlag;
            em.SetComponentData(colony, u);
        }

        public const int RescueFlag = 2;

        public static readonly Goal[] All =
        {
            new Goal { Name = "Madeira e plantio", Hint = "Guarde toras e designe um fazendeiro.", Reward = 10 },
            new Goal { Name = "Primeira casa", Hint = "Conclua um cômodo com paredes e telhado.", Reward = 20 },
            new Goal { Name = "Primeira colheita", Hint = "Colha a primeira safra de um campo.", Reward = 15 },
            new Goal { Name = "Uma cama para dormir", Hint = "O carpinteiro faz a cama; coloque-a em Móveis.", Reward = 15 },
            new Goal { Name = "Primeiro pão", Hint = "Um cozinheiro (concha), um moinho e um forno.", Reward = 25 },
            new Goal { Name = "Amizade com os vizinhos", Hint = "Negocie com os comerciantes ou atenda um pedido.", Reward = 20 },
            new Goal { Name = "Seis moradores", Hint = "Uma vila feliz e bem alimentada atrai gente.", Reward = 30 },
            new Goal { Name = "A roda d'água gira", Hint = "Uma roda sob água que cai, ligada por eixos.", Reward = 40 },
            new Goal { Name = "Um título na vila", Hint = "Um morador ganhou um título pelo que fez.", Reward = 30, Hidden = true },
            new Goal { Name = "Ninguém fica para trás", Hint = "Os lutadores trouxeram de volta quem os orcs levaram.", Reward = 50, Hidden = true },
            new Goal { Name = "A praça da vila", Hint = "Uma estátua e um chafariz de pé.", Reward = 60, Hidden = true },
        };

        /// <summary>Is a goal met right now?</summary>
        public static bool Met(EntityManager em, int goal)
        {
            switch (goal)
            {
                case 0: return Colony.Stock(em).Get(Item.Log) > 0 && HasProfession(em, Profession.Farmer);
                case 1:
                {
                    using var q = em.CreateEntityQuery(typeof(ConstructionSite));
                    using var sites = q.ToEntityArray(Allocator.Temp);
                    foreach (Entity e in sites)
                    {
                        ConstructionSite s = em.GetComponentData<ConstructionSite>(e);
                        if (s.Mining || s.Refund || s.Status != SiteStatus.Complete) continue;
                        if (em.HasComponent<BuildingSpec>(e) && em.GetComponentData<BuildingSpec>(e).Room.RoofStyle != RoofStyle.None) return true;
                        if (!em.HasBuffer<ManualWall>(e) || em.GetBuffer<ManualWall>(e).Length < 4) continue;
                        foreach (var t in em.GetBuffer<BuildTask>(e, true)) if (t.Stage == BuildStage.Roof && t.Done) return true;
                    }
                    return false;
                }
                case 2:
                {
                    using var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerDeed));
                    using var people = q.ToEntityArray(Allocator.Temp);
                    foreach (Entity v in people)
                        if (Deeds.Count(em, v, DeedKind.Harvested) > 0) return true;
                    return false;
                }
                case 3: return BuiltObject(em, PartKind.Bed);
                case 4:
                {
                    using var q = em.CreateEntityQuery(typeof(ProductionOrder));
                    using var orders = q.ToComponentDataArray<ProductionOrder>(Allocator.Temp);
                    foreach (ProductionOrder o in orders)
                        if (Recipes.All[o.Recipe].Out == Item.Bread && o.Made > 0) return true;
                    return false;
                }
                case 5:
                {
                    using var q = em.CreateEntityQuery(typeof(Town));
                    using var towns = q.ToComponentDataArray<Town>(Allocator.Temp);
                    foreach (Town t in towns)
                        if (t.Known && t.Relation >= 0.25f) return true;
                    return false;
                }
                case 6:
                {
                    using var q = em.CreateEntityQuery(typeof(Villager));
                    using var all = q.ToComponentDataArray<Villager>(Allocator.Temp);
                    int people = 0;
                    foreach (Villager v in all) if (!v.IsTrader) people++;
                    return people >= 6;
                }
                case 8:
                {
                    using var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerDeed));
                    using var people = q.ToEntityArray(Allocator.Temp);
                    foreach (Entity v in people) if (Deeds.TitleOf(em, v) != null) return true;
                    return false;
                }
                case 9:
                {
                    Entity colony = Colony.Ensure(em);
                    return em.HasComponent<ColonyUnlocks>(colony) && (em.GetComponentData<ColonyUnlocks>(colony).Flags & RescueFlag) != 0;
                }
                case 10: return BuiltObject(em, PartKind.Statue) && BuiltObject(em, PartKind.Fountain);
                default:
                {
                    using var q = em.CreateEntityQuery(typeof(MechanicalPart), typeof(PowerSource));
                    using var parts = q.ToComponentDataArray<MechanicalPart>(Allocator.Temp);
                    using var sources = q.ToComponentDataArray<PowerSource>(Allocator.Temp);
                    for (int i = 0; i < parts.Length; i++)
                        if (parts[i].Kind == PartKind.WaterWheel && sources[i].Output > 0.5f) return true;
                    return false;
                }
            }
        }

        static bool HasProfession(EntityManager em, Profession p)
        {
            using var q = em.CreateEntityQuery(typeof(Villager));
            using var all = q.ToComponentDataArray<Villager>(Allocator.Temp);
            foreach (Villager v in all) if (v.Profession == p && !v.IsTrader) return true;
            return false;
        }

        static bool BuiltObject(EntityManager em, PartKind kind)
        {
            using var q = em.CreateEntityQuery(typeof(MechanicalPart));
            using var entities = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in entities)
                if (em.GetComponentData<MechanicalPart>(e).Kind == kind && MechanicsSystem.IsBuilt(em, e)) return true;
            return false;
        }
    }

    /// <summary>Checks the goals every couple of seconds and rewards the ones newly reached.</summary>
    [UpdateInGroup(typeof(VoxelWorldSystemGroup))]
    [UpdateAfter(typeof(TownSystem))]
    public partial class MilestoneSystem : SystemBase
    {
        int _frames;

        protected override void OnCreate() => RequireForUpdate<ColonyBanner>();

        protected override void OnUpdate()
        {
            if (_frames++ % 30 != 0) return; // a couple of times a second is plenty
            EntityManager em = EntityManager;
            Entity colony = Colony.Ensure(em);
            if (!em.HasComponent<ColonyMilestones>(colony)) em.AddComponent<ColonyMilestones>(colony);
            ColonyMilestones reached = em.GetComponentData<ColonyMilestones>(colony);
            for (int g = 0; g < Milestones.All.Length; g++)
            {
                if (reached.Has(g) || !Milestones.Met(em, g)) continue;
                reached.Reached |= 1 << g;
                Treasury money = em.GetComponentData<Treasury>(colony);
                money.Coins += Milestones.All[g].Reward;
                em.SetComponentData(colony, money);
                ColonyLog.Post(em, $"Meta cumprida: {Milestones.All[g].Name}! (+{Milestones.All[g].Reward} moedas)", MessageKind.Goal, cue: MessageCue.GoalMet);
            }
            em.SetComponentData(colony, reached);
        }
    }
}
