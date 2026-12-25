using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>H4-6: a ordem de tirar uma peça do tesouro do dragão.</summary>
    public struct StealOrder : IComponentData { }

    /// <summary>H4-6: a ordem de amarrar um animal de rebanho no poste de oferenda.</summary>
    public struct TieOrder : IComponentData { public Entity Post; }

    /// <summary>H4-6: a ordem do rito (o aldeão escolhido, o altar).</summary>
    public struct RiteOrder : IComponentData { public Entity Altar; }

    /// <summary>H4-6: o rito em curso: desde quando, e onde fica o altar (o save acha a peça pela posição).</summary>
    public struct RiteState : IComponentData
    {
        public double Since;
        public int3 Altar;
        public bool Suited;
    }

    /// <summary>H4-6: um poder do Mago com alvo (a ordem do jogador).</summary>
    public struct MageOrder : IComponentData
    {
        public MagePower Power;
        public int3 Target;
        public Entity TargetEntity;
    }

    public enum MagePower : byte { Lance, Wall, Cool, Call, Calm }

    /// <summary>
    /// H4-6, as ordens físicas do vulcão: entrar no ninho e tirar uma peça do tesouro; levar um
    /// animal ao poste de oferenda; ficar 3 dias junto ao altar (o rito); um poder do Mago (andar
    /// até o alcance e lançar).
    /// </summary>
    public partial class VillagerSystem
    {
        Unity.Mathematics.Random _volcanoRandom = new Unity.Mathematics.Random(0x51A7u);

        bool TryVolcanoOrder(Entity v)
        {
            EntityManager em = EntityManager;
            if (em.HasComponent<RiteState>(v) && em.GetComponentData<VillagerTask>(v).Kind != TaskKind.Rite)
            {
                RiteState r = em.GetComponentData<RiteState>(v);
                Begin(v, new VillagerTask { Kind = TaskKind.Rite, Target = r.Altar, Step = 2 }, "no rito, junto ao altar ígneo");
                return true;
            }
            if (em.HasComponent<StealOrder>(v))
            {
                em.RemoveComponent<StealOrder>(v);
                DragonData d = Dragon.State(em);
                if (!d.Set || Dragon.Treasure(em).Pieces == 0) return false;
                Begin(v, new VillagerTask { Kind = TaskKind.StealTreasure, Target = d.Nest }, "entrando no ninho do dragão");
                return true;
            }
            if (em.HasComponent<TieOrder>(v))
            {
                Entity post = em.GetComponentData<TieOrder>(v).Post;
                em.RemoveComponent<TieOrder>(v);
                if (!em.Exists(post)) return false;
                Begin(v, new VillagerTask { Kind = TaskKind.TieOffering, Entity = post, Target = em.GetComponentData<MechanicalPart>(post).Anchor }, "levando um animal ao poste de oferenda");
                return true;
            }
            if (em.HasComponent<RiteOrder>(v))
            {
                Entity altar = em.GetComponentData<RiteOrder>(v).Altar;
                // Antes de ir, veste o traje de salamandra que houver no estoque (sem ele o rito falha).
                if (!Heat.Suited(em, v) && Available(v, Item.SalamanderSuit, 1))
                {
                    if (CoolingDown(v, TaskKind.Equip)) return false;
                    Begin(v, new VillagerTask { Kind = TaskKind.Equip, Item = Item.SalamanderSuit, Count = 1 }, "vestindo o traje de salamandra");
                    return true;
                }
                em.RemoveComponent<RiteOrder>(v);
                if (!em.Exists(altar)) return false;
                Begin(v, new VillagerTask { Kind = TaskKind.Rite, Entity = altar, Target = em.GetComponentData<MechanicalPart>(altar).Anchor }, "indo ao altar ígneo");
                return true;
            }
            if (em.HasComponent<MageOrder>(v) && FireMage.Is(em, v))
            {
                MageOrder o = em.GetComponentData<MageOrder>(v);
                Begin(v, new VillagerTask { Kind = TaskKind.MagePower, Index = (int)o.Power, Target = o.Target, Entity = o.TargetEntity }, "o Mago vai lançar " + FireMages.PowerName(o.Power).ToLowerInvariant());
                em.RemoveComponent<MageOrder>(v);
                return true;
            }
            return false;
        }

        /// <summary>A ordem de roubar: anda até o tesouro, tira uma peça (que pode acordá-lo) e a leva ao estoque.</summary>
        void DoSteal(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (task.Step <= 1)
            {
                if (!Nav.TryStandNear(ref _w, task.Target.xz + new int2(2, 0), task.Target.y, 4, out int3 spot) || !StartWalk(v, spot))
                { Fail(v, task.Target, "sem caminho até o tesouro"); return; }
                Next(v, ref task, 2, 4f);
                SetStatus(v, "tirando uma peça do tesouro");
                return;
            }
            if (!Work(v, ref task, task.Target)) return;
            if (!Dragon.Steal(em, out Item item, out bool woke, ref _volcanoRandom)) { Finish(v); return; }
            SetCarried(v, item, 1);
            if (woke) ColonyLog.Post(em, $"{em.GetComponentData<Villager>(v).Name} acordou o dragão!", MessageKind.Danger, task.Target, v);
            Begin(v, new VillagerTask { Kind = TaskKind.Haul, Step = 2 }, "guardando " + ItemCatalog.Name(item).ToLowerInvariant());
        }

        /// <summary>Leva o animal do cercado mais perto ao poste e o amarra lá.</summary>
        void DoTieOffering(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (!em.Exists(task.Entity)) { Finish(v); return; }
            if (task.Step <= 1)
            {
                if (!WalkToStation(v, task.Entity, task.Target)) { Fail(v, task.Target, "sem caminho até o poste"); return; }
                Next(v, ref task, 2, 4f);
                SetStatus(v, "amarrando o animal no poste");
                return;
            }
            if (!Work(v, ref task, task.Target)) return;
            if (!Dragon.TieOffering(em, task.Entity, out string why))
                ColonyLog.Post(em, "Oferenda não amarrada: " + why + ".", MessageKind.Work, task.Target, v);
            Finish(v);
        }

        /// <summary>
        /// O rito: o escolhido deixa o ofício, leva 6 de comida e fica 3 dias junto ao altar. Sem o
        /// traje de salamandra, falha no primeiro dia e sai com 20% de vida; com ele, vira Mago de Fogo.
        /// </summary>
        void DoRite(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (task.Step <= 1)
            {
                if (!Altar.CanStartRite(em, task.Entity, out string why)) { Fail(v, task.Target, why); return; }
                if (!Fetch(v, ref task, BestFood(v), MageRules.RiteFood)) return;
                Next(v, ref task, 2);
                return;
            }
            if (!em.HasComponent<RiteState>(v))
            {
                if (!Nav.TryStandNear(ref _w, task.Target.xz + new int2(1, -1), task.Target.y, 4, out int3 spot) || !StartWalk(v, spot))
                { Fail(v, task.Target, "sem caminho até o altar"); return; }
                Altar.BeginRite(em, v, task.Target, _now);
                return;
            }
            SetStatus(v, "no rito, junto ao altar ígneo");
            if (Altar.Advance(em, v, _now)) Finish(v);
        }

        Item BestFood(Entity v)
        {
            foreach (Item food in ItemCatalog.Foods)
                if (Available(v, food, MageRules.RiteFood)) return food;
            return Item.Bread;
        }

        /// <summary>Um poder: anda até ter o alvo ao alcance e lança (a Brasa sai na hora).</summary>
        void DoMagePower(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            MagePower power = (MagePower)task.Index;
            float reach = FireMages.Reach(power);
            float3 at = em.GetComponentData<VillagerBody>(v).Position;
            if (task.Step <= 1)
            {
                if (math.distance(at, (float3)task.Target) > reach
                    && (!Nav.TryStandNear(ref _w, task.Target.xz, task.Target.y, 6, out int3 spot) || !StartWalk(v, spot)))
                { Fail(v, task.Target, "sem caminho até o alvo"); return; }
                Next(v, ref task, 2, 0.5f);
                SetStatus(v, "o Mago lança " + FireMages.PowerName(power).ToLowerInvariant());
                return;
            }
            if (!Work(v, ref task, task.Target)) return;
            if (!FireMages.Cast(em, v, power, task.Target, task.Entity, _now, out string why))
                ColonyLog.Post(em, $"{FireMages.PowerName(power)}: {why}.", MessageKind.Work, task.Target, v);
            Finish(v);
        }
    }
}
