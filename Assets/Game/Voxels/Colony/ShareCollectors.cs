using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// Lacuna M-028 (H3-2, "a cada 3 dias, a caravana deles vem buscar"): quem veio com a carroça da
    /// vila vizinha buscar a parte da divisão. Para a carroça perto do estandarte e vai e volta à
    /// pilha com o que uma pessoa leva, até a parte estar na carroça; depois vai embora com ela.
    /// </summary>
    public struct ShareCollector : IComponentData
    {
        public Item Item;
        /// <summary>A parte deles (contada ao chegar), e o que já está na carroça.</summary>
        public int Due, Loaded;
        public int3 Stand;
        [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.U1)] public bool StandSet;
    }

    public static class ShareCollectors
    {
        /// <summary>Quem busca a parte desta vila: na estrada (o grupo) ou na nossa vila (a pessoa), ou Null.</summary>
        public static Entity Of(EntityManager em, Entity town)
        {
            using (var q = em.CreateEntityQuery(typeof(EnvoyTrip)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity g in all)
                {
                    EnvoyTrip trip = em.GetComponentData<EnvoyTrip>(g);
                    if (trip.Town == town && trip.Kind == EnvoyKind.Collect) return g;
                }
            using (var q = em.CreateEntityQuery(typeof(Envoy)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity v in all)
                {
                    Envoy e = em.GetComponentData<Envoy>(v);
                    if (e.Town == town && e.Kind == EnvoyKind.Collect) return v;
                }
            return Entity.Null;
        }

        /// <summary>O que ele tinha na mão e na carroça fica no chão (caiu, ou a divisão acabou no meio).</summary>
        public static void DropLoad(EntityManager em, Entity v)
        {
            if (!em.HasComponent<ShareCollector>(v)) return;
            ShareCollector c = em.GetComponentData<ShareCollector>(v);
            int3 feet = em.GetComponentData<VillagerBody>(v).Feet;
            Carrying hand = em.GetComponentData<Carrying>(v);
            bool leaving = em.HasComponent<Envoy>(v) && em.GetComponentData<Envoy>(v).Leaving;
            int loaded = c.Loaded;
            c.Loaded = 0;
            em.SetComponentData(v, c);
            em.SetComponentData(v, new Carrying());
            if (hand.Count > 0) StockpileOps.Drop(em, hand.Item, hand.Count, feet);
            if (loaded > 0) StockpileOps.Drop(em, c.Item, loaded, c.StandSet && !leaving ? c.Stand : feet);
        }
    }

    public partial class VillagerSystem
    {
        // Os passos de quem busca a parte (VillagerTask.Step); de 10 em diante, a saída (DoEnvoy).
        const byte CollectStart = 0, CollectAtCart = 1, CollectUnload = 2, CollectAtPile = 3, CollectPick = 4;

        void DoCollectShare(Entity v, Envoy e, VillagerTask task)
        {
            EntityManager em = EntityManager;
            bool stands = em.Exists(e.Town) && em.HasComponent<Town>(e.Town);
            TownDiplomacy d = stands ? Diplomacy.Of(em, e.Town) : default;
            if (!stands || d.Enemy || d.Destroyed || d.Complaint != ComplaintState.Share)
            {
                ShareCollectors.DropLoad(em, v); // a divisão acabou: vai embora sem nada
                CollectorLeaves(v, e);
                return;
            }
            // Durante um ataque à vila, espera onde está até acabar.
            if (Defense.RaidersAround(em)) { SetStatus(v, "esperando o ataque acabar"); return; }
            if (!em.HasComponent<ShareCollector>(v))
            {
                Land.Due(em, e.Town, out Item item, out int due);
                em.AddComponentData(v, new ShareCollector { Item = item, Due = due });
            }
            ShareCollector c = em.GetComponentData<ShareCollector>(v);
            int left = c.Due - c.Loaded;
            Carrying hand = Carried(v);
            switch (task.Step)
            {
                case CollectStart:
                {
                    // A carroça fica junto do estandarte; carregado um save, ele volta a ela.
                    if (!c.StandSet)
                    {
                        int3 banner = em.GetComponentData<ColonyBanner>(_colony).Cell;
                        if (!Nav.TryStandNear(ref _w, banner.xz + new int2(-3, -3), banner.y, 4, out c.Stand)) { CollectorDone(v, e, c, "sem caminho até a vila"); return; }
                    }
                    if (!StartWalk(v, c.Stand)) { CollectorDone(v, e, c, "sem caminho até a vila"); return; }
                    em.SetComponentData(v, c);
                    SetStatus(v, "buscando a parte da divisão");
                    Next(v, ref task, CollectAtCart);
                    return;
                }
                case CollectAtCart:
                    if (!c.StandSet) { c.StandSet = true; em.SetComponentData(v, c); }
                    Next(v, ref task, CollectUnload, hand.Count > 0 ? DiplomacyRules.ShareLoadSeconds : 0f);
                    return;
                case CollectUnload:
                {
                    if (!Work(v, ref task, c.Stand)) return;
                    if (hand.Count > 0 && hand.Item == c.Item)
                    {
                        c.Loaded += hand.Count;
                        left -= hand.Count;
                        em.SetComponentData(v, c);
                        int given = hand.Count;
                        SetCarried(v, c.Item, 0);
                        Pieces.Pass(em, Settlements.Village(em), e.Town, c.Item, given); // Ofícios: a peça vai com a parte deles
                    }
                    if (left <= 0) { CollectorDone(v, e, c, null); return; }
                    if (!FindSlotWith(v, c.Item, out Entity pile, out int slot)) { CollectorDone(v, e, c, "o estoque acabou"); return; }
                    int3 cell = em.GetComponentData<Stockpile>(pile).SlotCell(slot);
                    if (!WalkToPile(v, pile, cell))
                    {
                        MarkUnreachable(cell);
                        CollectorDone(v, e, c, "sem caminho até o estoque");
                        return;
                    }
                    task.Extra = cell;
                    SetStatus(v, "buscando " + ItemCatalog.Name(c.Item).ToLowerInvariant() + " da divisão");
                    Next(v, ref task, CollectAtPile);
                    return;
                }
                case CollectAtPile:
                    Next(v, ref task, CollectPick, DiplomacyRules.ShareLoadSeconds);
                    return;
                default:
                {
                    if (!Work(v, ref task, task.Extra)) return;
                    Entity here = PileAt(task.Extra);
                    int got = here == Entity.Null ? 0 : StockpileOps.Withdraw(em.GetBuffer<StockpileSlot>(here), c.Item, math.min(left, ItemCatalog.CarryLimit(c.Item)));
                    if (got > 0)
                    {
                        ContainerUse.Touch(em.GetComponentData<Stockpile>(here).Container);
                        StockFlows.Take(em, _places.Of(em.GetComponentData<Stockpile>(here).Min), c.Item, FlowCause.Sold, got);
                        SetCarried(v, c.Item, got);
                        SetStatus(v, "levando " + ItemCatalog.Name(c.Item).ToLowerInvariant() + " para a carroça deles");
                    }
                    Next(v, ref task, CollectStart); // volta à carroça (de mãos vazias, procura outra pilha de lá)
                    return;
                }
            }
        }

        /// <summary>Fim da busca: o que está na carroça é a coleta (e soma na relação); nada, com o motivo no diário.</summary>
        void CollectorDone(Entity v, in Envoy e, in ShareCollector c, string why)
        {
            EntityManager em = EntityManager;
            int3 feet = em.GetComponentData<VillagerBody>(v).Feet;
            string town = em.GetComponentData<Town>(e.Town).Name.ToString();
            if (Carried(v).Count > 0) ColonyDrop(v, feet);
            if (c.Loaded > 0)
            {
                ColonyLog.Post(em, $"{town} levou a parte dela: {ItemCatalog.CountName(c.Item, c.Loaded)}.", MessageKind.Trade, feet, v);
                Diplomacy.Change(em, e.Town, DiplomacyRules.ShareGain);
            }
            else ColonyLog.Post(em, $"{town} não levou a parte dela{(why != null ? ": " + why : "")}.", MessageKind.Trade, feet, v);
            CollectorLeaves(v, e);
        }

        void ColonyDrop(Entity v, int3 feet)
        {
            Carrying hand = Carried(v);
            StockpileOps.Drop(EntityManager, hand.Item, hand.Count, feet);
            EntityManager.SetComponentData(v, new Carrying());
        }

        void CollectorLeaves(Entity v, Envoy e)
        {
            e.Leaving = true;
            EntityManager.SetComponentData(v, e);
            EntityManager.SetComponentData(v, new PathState());
            EntityManager.SetComponentData(v, new VillagerTask { Kind = TaskKind.Visit });
        }
    }
}
