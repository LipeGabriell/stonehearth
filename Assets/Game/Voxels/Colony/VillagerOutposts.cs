using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// H2-1: the work an outpost gives people. Its cart is loaded and unloaded by hand, pile by
    /// pile, by whoever lives at the end it stands at (the founders load the founding cart); the
    /// first founder at the marker raises it.
    /// </summary>
    public partial class VillagerSystem
    {
        readonly List<Entity> _outposts = new List<Entity>();
        double _outpostsAt = -1;

        List<Entity> OutpostList()
        {
            if (_outpostsAt == _now) return _outposts;
            _outpostsAt = _now;
            _outposts.Clear();
            _outposts.AddRange(Outposts.All(EntityManager));
            return _outposts;
        }

        /// <summary>How much of an item villagers are already bringing to (or taking from) a cart.</summary>
        int InFlight(Entity post, TaskKind kind, Item item)
        {
            EntityManager em = EntityManager;
            using NativeArray<Entity> all = _villagers.ToEntityArray(Allocator.Temp);
            int n = 0;
            foreach (Entity o in all)
            {
                VillagerTask t = em.GetComponentData<VillagerTask>(o);
                if (t.Kind == kind && t.Entity == post && (kind == TaskKind.RaiseMarker || t.Item == item)) n += math.max(1, t.Count);
            }
            return n;
        }

        static bool IsFounder(EntityManager em, Entity post, Entity v)
        {
            foreach (OutpostFounder f in em.GetBuffer<OutpostFounder>(post, true)) if (f.Villager == v) return true;
            return false;
        }

        /// <summary>
        /// Leaving an outpost or a ruin on a journey (BASE-2), on the way to where the group takes
        /// the road: nothing there is theirs any more (they belong nowhere until they arrive), so
        /// they do not stop to look for food or a bed there; the group eats and sleeps on the road.
        /// </summary>
        bool LeavingAPost(Entity v)
        {
            EntityManager em = EntityManager;
            if (_places.Single || !em.HasComponent<OnJourney>(v) || em.HasComponent<Travelling>(v) || Travel.Holding(em, v)) return false;
            if (_places.Of(em.GetComponentData<VillagerBody>(v).Position) == _colony) return false;
            Begin(v, new VillagerTask { Kind = TaskKind.Wander, Target = em.GetComponentData<VillagerBody>(v).Feet, Timer = 1f }, "a caminho da estrada");
            return true;
        }

        /// <summary>A founder at the marker before the post exists: raises it, or waits by it (the
        /// village's work, a long way off, is not theirs any more).</summary>
        bool TryOutpostFounder(Entity v)
        {
            EntityManager em = EntityManager;
            List<Entity> posts = OutpostList();
            if (posts.Count == 0) return false;
            foreach (Entity post in posts)
            {
                if (!em.Exists(post)) continue;
                Outpost p = em.GetComponentData<Outpost>(post);
                if (p.Phase != OutpostPhase.Travelling || !IsFounder(em, post, v) || !OutpostSystem.AtSite(em, v, p.Site)) continue;
                if (!p.SiteBlocked && p.Raise < OutpostRules.RaiseSeconds && InFlight(post, TaskKind.RaiseMarker, default) == 0)
                {
                    Begin(v, new VillagerTask { Kind = TaskKind.RaiseMarker, Entity = post, Target = p.Site, Count = 1 }, "erguendo o marco do posto");
                    return true;
                }
                Begin(v, new VillagerTask { Kind = TaskKind.Wander, Target = em.GetComponentData<VillagerBody>(v).Feet, Timer = 2f },
                    p.SiteBlocked ? "esperando outro lugar para o marco" : "esperando no marco");
                return true;
            }
            return false;
        }

        /// <summary>
        /// F-016: quem foi mandado buscar o que sobrou numa ruína, lá (fora da viagem): carrega a
        /// carroça com o que está nas pilhas de lá, pilha a pilha, e espera junto dela até ela
        /// partir de volta (a viagem de volta é com ele). Nada mais antes disso.
        /// </summary>
        bool RuinFetch(Entity v)
        {
            EntityManager em = EntityManager;
            if (_places.Single || em.HasComponent<OnJourney>(v) || em.HasComponent<Travelling>(v)) return false;
            List<Entity> posts = OutpostList();
            foreach (Entity post in posts)
            {
                if (!em.Exists(post)) continue;
                Outpost p = em.GetComponentData<Outpost>(post);
                if (p.Fetcher != v || p.Phase != OutpostPhase.Ruin || p.Leftovers != RuinChoice.Fetch || p.CartRetired || p.CartAt != CartEnd.Post) continue;
                if (p.Place == Entity.Null || _places.Of(em.GetComponentData<VillagerBody>(v).Position) != p.Place) return false;
                if (p.Leg == CartLeg.Loading)
                {
                    foreach (OutpostManifest m in em.GetBuffer<OutpostManifest>(post, true))
                    {
                        int left = m.Count - InFlight(post, TaskKind.LoadCart, m.Item);
                        int count = math.min(left, CarryLimitFor(v, m.Item));
                        if (count <= 0 || !RuinSlotWith(v, p.Place, m.Item, out _, out _)) continue;
                        Begin(v, new VillagerTask { Kind = TaskKind.LoadCart, Entity = post, Item = m.Item, Count = count, Target = p.CartCell, Block = RuinLoadTask },
                            "carregando a carroça na ruína");
                        return true;
                    }
                }
                Begin(v, new VillagerTask { Kind = TaskKind.Wander, Target = em.GetComponentData<VillagerBody>(v).Feet, Timer = 2f }, "esperando a carroça na ruína");
                return true;
            }
            return false;
        }

        /// <summary>VillagerTask.Block de LoadCart: a carga vem das pilhas da ruína (de ninguém), não do estoque de casa.</summary>
        const ushort RuinLoadTask = 1;

        /// <summary>F-016: a pilha da ruína mais perto com o item.</summary>
        bool RuinSlotWith(Entity v, Entity ruin, Item item, out Entity pile, out int slot)
        {
            pile = Entity.Null;
            slot = -1;
            EntityManager em = EntityManager;
            float3 at = em.GetComponentData<VillagerBody>(v).Position;
            float best = float.MaxValue;
            using NativeArray<Entity> piles = _stockpiles.ToEntityArray(Allocator.Temp);
            foreach (Entity p in piles)
            {
                Stockpile sp = em.GetComponentData<Stockpile>(p);
                if (_places.Of(sp.Min) != ruin) continue;
                int s = StockpileOps.SlotWith(em.GetBuffer<StockpileSlot>(p, true), item);
                if (s < 0) continue;
                float d = math.distancesq(at, sp.SlotCell(s));
                if (d >= best || Unreachable(sp.SlotCell(s))) continue;
                best = d;
                pile = p;
                slot = s;
            }
            return pile != Entity.Null;
        }

        /// <summary>F-016: buscar na pilha da ruína (como Fetch, só que nas pilhas de lá).</summary>
        bool FetchFromRuin(Entity v, ref VillagerTask task, Entity ruin)
        {
            EntityManager em = EntityManager;
            Carrying carried = Carried(v);
            if (carried.Count > 0 && carried.Item == task.Item && carried.Count >= task.Count) return true;
            if (task.Step == 0)
            {
                if (carried.Count > 0 && carried.Item != task.Item)
                {
                    StockpileOps.Drop(em, carried.Item, carried.Count, em.GetComponentData<VillagerBody>(v).Feet, carried.From);
                    SetCarried(v, task.Item, 0);
                }
                if (!RuinSlotWith(v, ruin, task.Item, out Entity pile, out int slot)) { Finish(v); return false; }
                int3 cell = em.GetComponentData<Stockpile>(pile).SlotCell(slot);
                if (!WalkToPile(v, pile, cell)) { MarkUnreachable(cell); Finish(v); return false; }
                task.Step = 1;
                task.Extra = cell;
                SetStatus(v, "buscando " + ItemCatalog.Name(task.Item).ToLowerInvariant() + " na ruína");
                em.SetComponentData(v, task);
                return false;
            }
            Entity here = PileAt(task.Extra);
            int have = carried.Item == task.Item ? carried.Count : 0;
            int got = here == Entity.Null ? 0 : StockpileOps.Withdraw(em.GetBuffer<StockpileSlot>(here), task.Item, task.Count - have);
            if (got > 0) StockFlows.Take(em, ruin, task.Item, FlowCause.CartOut, got);
            if (have + got <= 0) { task.Step = 0; em.SetComponentData(v, task); return false; }
            SetCarried(v, task.Item, have + got);
            task.Count = have + got; // o que deu para pegar: vai assim para a carroça
            return true;
        }

        /// <summary>The cart of an outpost standing here, being loaded or unloaded: a pile to bring or to take.</summary>
        bool TryCartWork(Entity v)
        {
            EntityManager em = EntityManager;
            List<Entity> posts = OutpostList();
            if (posts.Count == 0) return false;
            Entity home = HomeOf(v);
            foreach (Entity post in posts)
            {
                if (!em.Exists(post)) continue;
                Outpost p = em.GetComponentData<Outpost>(post);
                if (p.CartRetired || (p.Leg != CartLeg.Loading && p.Leg != CartLeg.Unloading)) continue;
                if (p.CartAt == CartEnd.Post && p.Phase != OutpostPhase.Founded) continue;
                Entity place = p.CartAt == CartEnd.Village ? _colony : p.Place;
                if (place != home) continue;
                if (p.Phase == OutpostPhase.Loading && !IsFounder(em, post, v)) continue; // the group loads its own cart
                if (p.Leg == CartLeg.Loading)
                {
                    foreach (OutpostManifest m in em.GetBuffer<OutpostManifest>(post, true))
                    {
                        int left = m.Count - InFlight(post, TaskKind.LoadCart, m.Item);
                        int have = StockOf(home).Get(m.Item);
                        int count = math.min(left, math.min(have, CarryLimitFor(v, m.Item)));
                        if (count <= 0) continue;
                        Begin(v, new VillagerTask { Kind = TaskKind.LoadCart, Entity = post, Item = m.Item, Count = count, Target = p.CartCell },
                            "carregando a carroça do posto");
                        return true;
                    }
                }
                else
                {
                    foreach (OutpostCargo c in em.GetBuffer<OutpostCargo>(post, true))
                    {
                        int left = c.Count - InFlight(post, TaskKind.UnloadCart, c.Item);
                        int count = math.min(left, CarryLimitFor(v, c.Item));
                        if (count <= 0) continue;
                        Begin(v, new VillagerTask { Kind = TaskKind.UnloadCart, Entity = post, Item = c.Item, Count = count, Target = p.CartCell },
                            "descarregando a carroça do posto");
                        return true;
                    }
                }
            }
            return false;
        }

        /// <summary>Is the cart still where the task found it, doing the same?</summary>
        bool CartStill(in VillagerTask task, CartLeg leg, out Outpost p)
        {
            p = default;
            if (!EntityManager.Exists(task.Entity) || !EntityManager.HasComponent<Outpost>(task.Entity)) return false;
            p = EntityManager.GetComponentData<Outpost>(task.Entity);
            return p.Leg == leg && p.CartCell.Equals(task.Target) && !p.CartRetired;
        }

        /// <summary>Loading: fetch the item from the stock, walk to the cart, put it in.</summary>
        void DoLoadCart(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (!CartStill(task, CartLeg.Loading, out Outpost p)) { Finish(v); return; }
            if (task.Step <= 1)
            {
                if (!(task.Block == RuinLoadTask ? FetchFromRuin(v, ref task, p.Place) : Fetch(v, ref task, task.Item, task.Count))) return;
                Next(v, ref task, 2);
                return;
            }
            if (task.Step == 2)
            {
                if (!WalkToWork(v, p.CartCell, includeTarget: true)) { Fail(v, p.CartCell, "sem caminho até a carroça"); return; }
                SetStatus(v, "levando " + ItemCatalog.Name(task.Item).ToLowerInvariant() + " para a carroça");
                Next(v, ref task, 3, 1f);
                return;
            }
            if (!Work(v, ref task, p.CartCell)) return;
            Carrying c = Carried(v);
            if (c.Count > 0 && c.Item == task.Item)
            {
                DynamicBuffer<OutpostCargo> cargo = em.GetBuffer<OutpostCargo>(task.Entity);
                bool added = false;
                for (int i = 0; i < cargo.Length && !added; i++)
                {
                    if (cargo[i].Item != c.Item) continue;
                    OutpostCargo g = cargo[i];
                    g.Count += c.Count;
                    cargo[i] = g;
                    added = true;
                }
                if (!added) cargo.Add(new OutpostCargo { Item = c.Item, Count = c.Count });
                DynamicBuffer<OutpostManifest> manifest = em.GetBuffer<OutpostManifest>(task.Entity);
                for (int i = manifest.Length - 1; i >= 0; i--)
                {
                    if (manifest[i].Item != c.Item) continue;
                    OutpostManifest m = manifest[i];
                    m.Count -= c.Count;
                    if (m.Count <= 0) manifest.RemoveAt(i);
                    else manifest[i] = m;
                    break;
                }
                SetCarried(v, c.Item, 0);
                Pieces.Settle(em, HomeOf(v), task.Entity, c.Item); // Ofícios: as peças vão na carga
            }
            Finish(v);
        }

        /// <summary>Unloading: walk to the cart, take a load of the item, and store it like anything hauled
        /// (no pile to take it: on the ground by the cart).</summary>
        void DoUnloadCart(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (!CartStill(task, CartLeg.Unloading, out Outpost p)) { Finish(v); return; }
            if (task.Step == 0)
            {
                if (!WalkToWork(v, p.CartCell, includeTarget: true)) { Fail(v, p.CartCell, "sem caminho até a carroça"); return; }
                Next(v, ref task, 1, 1f);
                return;
            }
            if (!Work(v, ref task, p.CartCell)) return;
            Carrying carried = Carried(v);
            if (carried.Count > 0 && carried.Item != task.Item)
            {
                StockpileOps.Drop(em, carried.Item, carried.Count, em.GetComponentData<VillagerBody>(v).Feet, carried.From);
                carried = default;
            }
            DynamicBuffer<OutpostCargo> cargo = em.GetBuffer<OutpostCargo>(task.Entity);
            int taken = 0;
            for (int i = 0; i < cargo.Length; i++)
            {
                if (cargo[i].Item != task.Item) continue;
                OutpostCargo g = cargo[i];
                taken = math.min(g.Count, math.min(task.Count, CarryLimitFor(v, task.Item) - carried.Count));
                g.Count -= taken;
                if (g.Count <= 0) cargo.RemoveAt(i);
                else cargo[i] = g;
                break;
            }
            if (taken <= 0) { Finish(v); return; }
            SetCarried(v, task.Item, carried.Count + taken);
            CarriedFrom(v, FlowCause.CartIn);
            Pieces.Settle(em, task.Entity, HomeOf(v), task.Item); // Ofícios: as peças descem com a carga
            task.Kind = TaskKind.Haul;
            task.Entity = Entity.Null;
            Next(v, ref task, 2);
        }

        /// <summary>Close enough to the marker's spot to raise it from where one stands (blocks).</summary>
        const float RaiseReach = 2.5f;

        /// <summary>Raising the marker: beside it, OutpostRules.RaiseSeconds of work all told.</summary>
        void DoRaiseMarker(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (!em.Exists(task.Entity) || !em.HasComponent<Outpost>(task.Entity)) { Finish(v); return; }
            Outpost p = em.GetComponentData<Outpost>(task.Entity);
            // H2-4: também o marco de um posto tomado, erguido de novo por quem o retoma.
            if ((p.Phase != OutpostPhase.Travelling && p.Phase != OutpostPhase.Taken) || p.SiteBlocked || p.Raise >= OutpostRules.RaiseSeconds) { Finish(v); return; }
            if (task.Step == 0)
            {
                if (!_w.IsLoaded(p.Site)) { Finish(v); return; } // the ground there is still loading
                // Beside the marker (or on its spot); right by it already, they set to work there.
                bool near = math.distance(em.GetComponentData<VillagerBody>(v).Position.xz, VillagerBody.Centre(p.Site).xz) <= RaiseReach;
                if (!near && !WalkToWork(v, p.Site, includeTarget: true)
                    && !(Nav.TryStandNear(ref _w, p.Site.xz, p.Site.y, 3, out int3 spot) && StartWalk(v, spot)))
                {
                    SetStatus(v, "sem caminho até o marco");
                    Finish(v);
                    return;
                }
                Next(v, ref task, 1, OutpostRules.RaiseSeconds - p.Raise);
                return;
            }
            float before = task.Timer;
            bool done = Work(v, ref task, p.Site);
            p.Raise = math.min(OutpostRules.RaiseSeconds, p.Raise + math.max(0f, before - task.Timer));
            if (done) p.Raise = OutpostRules.RaiseSeconds;
            em.SetComponentData(task.Entity, p);
            if (done) Finish(v);
        }
    }
}
