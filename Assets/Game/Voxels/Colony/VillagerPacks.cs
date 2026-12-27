using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// Lacunas "tudo é físico" (specs/LACUNAS.md, lote 2): o que sai do estoque sai na mão de alguém.
    /// M-003 a M-005: antes de pegar a estrada, cada membro do grupo a pé anda até a pilha e busca
    /// o que a lista do grupo manda (as toras da escada, a tenda e as toras dela, as provisões); o
    /// grupo não sai enquanto falta. M-012: o arreio feito é levado por um carregador até a carroça
    /// parada sem arreio e posto ali.
    /// </summary>
    public partial class VillagerSystem
    {
        readonly HashSet<Entity> _packOrders = new HashSet<Entity>();

        /// <summary>Uma busca parada (sem o item, sem caminho) é tentada de novo depois de tantos segundos
        /// de jogo; enquanto isso, quem espera come, dorme e trabalha como sempre.</summary>
        const double PackRetrySeconds = 10.0;

        /// <summary>O grupo chama um membro para buscar o que falta antes da estrada (larga o que faz).</summary>
        public bool OrderPack(Entity v)
        {
            if (!CanDirect(EntityManager, v)) return false;
            _packOrders.Add(v);
            return true;
        }

        void ApplyPackOrders()
        {
            EntityManager em = EntityManager;
            foreach (Entity v in _packOrders)
            {
                if (!em.Exists(v) || !CanDirect(em, v)) continue;
                VillagerTask task = em.GetComponentData<VillagerTask>(v);
                if (task.Kind == TaskKind.PackForJourney || CoolingDown(v, TaskKind.PackForJourney)) continue;
                // Comendo, dormindo, no ofício ou ajudando alguém a levantar: termina antes (o grupo chama de novo).
                if (task.Kind is TaskKind.TendStall or TaskKind.Craft or TaskKind.Sleep or TaskKind.Eat or TaskKind.HelpUp) continue;
                if (task.Kind == TaskKind.Haul) Release(task.Entity, v);
                if (task.Kind == TaskKind.BuildObject) UnreserveObject(task.Entity, v);
                Finish(v);
                em.SetComponentData(v, new PathState());
                TryPack(v);
            }
            _packOrders.Clear();
        }

        /// <summary>Membro de um grupo ainda no lugar de partida com o que buscar no estoque: vai buscar.</summary>
        bool TryPack(Entity v)
        {
            EntityManager em = EntityManager;
            if (!_anyJourney || !em.HasComponent<OnJourney>(v) || em.HasComponent<Travelling>(v) || CoolingDown(v, TaskKind.PackForJourney)) return false;
            if (Colds.HasFever(em, v)) return false; // de cama: o grupo espera, e desiste depois de um tempo
            Entity group = em.GetComponentData<OnJourney>(v).Group;
            if (!TravelPacks.Next(em, group, v, out _, out TravelPack p)) return false;
            Begin(v, new VillagerTask { Kind = TaskKind.PackForJourney, Entity = group, Target = em.GetComponentData<VillagerBody>(v).Feet },
                "buscando " + ItemCatalog.Name(p.Item).ToLowerInvariant() + " para a viagem");
            return true;
        }

        /// <summary>A busca: anda até a pilha, tira e põe onde a lista manda (mão, farnel, tenda).</summary>
        void DoPackForJourney(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            Entity group = task.Entity;
            if (!em.Exists(group) || !TravelPacks.Next(em, group, v, out int index, out TravelPack p)) { Finish(v); return; }
            if (task.Step == 0)
            {
                if (p.Into == PackInto.Dose && (em.HasComponent<CarriedPotion>(v) || StockOf(HomeOf(v)).Get(p.Item) <= Alchemy.Reserve(em, Potion.Healing)))
                {
                    // Já leva uma poção, ou só resta a reserva da vila.
                    TravelPacks.Drop(em, group, index);
                    Finish(v);
                    return;
                }
                Carrying hand = Carried(v);
                int have = hand.Item == p.Item ? hand.Count : 0;
                int there = StockOf(HomeOf(v)).Get(p.Item);
                // O que vai na mão vem de uma vez (o que já está na mão é desta busca); o resto, aos poucos.
                bool short_ = p.Into == PackInto.Hands ? have + there < p.Count : have < p.Count && !Available(v, p.Item, 1);
                if (short_)
                {
                    // Não há mais no estoque.
                    if (p.Into is PackInto.Tent or PackInto.TentLogs)
                    {
                        // A tenda é de quem tem: sem ela (ou sem a lenha dela) o grupo vai sem.
                        DropTent(group, v, p.Into == PackInto.Tent);
                        Finish(v);
                        return;
                    }
                    if (p.Into is PackInto.Dose or PackInto.Potion)
                    {
                        TravelPacks.Drop(em, group, index); // a dose é de quem tem: vai sem
                        Finish(v);
                        return;
                    }
                    if (p.Into == PackInto.Lunch)
                    {
                        Item other = Journeys.PlentifulFood(em, p.Place, out int most);
                        // O farnel é de uma comida só: a que ele já pegou volta (TravelPacks.Took), e a outra
                        // tem de dar para a parte inteira.
                        Lunch had = em.GetComponentData<Lunch>(v);
                        int whole = p.Count + (had.Count > 0 && had.Food == p.Item ? had.Count : 0);
                        if (most >= whole && other != p.Item && Available(v, other, 1))
                        {
                            p.Item = other;
                            p.Count = whole;
                            TravelPacks.Set(em, group, index, p);
                            Finish(v);
                            return;
                        }
                    }
                    Stuck(v, group, index, p, PackBlock.Missing);
                    return;
                }
                if (p.Into == PackInto.TentLogs && !em.HasComponent<TravelTent>(group)) { DropTent(group, v, true); Finish(v); return; }
                task.Item = p.Item;
                // O que há agora (o resto, na próxima ida).
                task.Count = p.Into == PackInto.Hands ? p.Count : math.min(p.Count, have + there);
                em.SetComponentData(v, task);
            }
            if (!Fetch(v, ref task, task.Item, task.Count))
            {
                // Fetch encerra a tarefa quando não acha caminho até a pilha.
                if (em.GetComponentData<VillagerTask>(v).Kind == TaskKind.None && Available(v, p.Item, 1))
                {
                    if (p.Into is PackInto.Dose or PackInto.Potion) TravelPacks.Drop(em, group, index); // sem ela também se viaja
                    else Stuck(v, group, index, p, PackBlock.NoWay);
                }
                return;
            }
            Carrying got = Carried(v);
            int taken = got.Item == p.Item ? math.min(got.Count, p.Count) : 0;
            TravelPacks.Took(em, group, v, index, taken);
            Finish(v);
        }

        /// <summary>A busca não anda: o motivo no balão e, na primeira vez, no diário (o grupo desiste depois de um tempo).</summary>
        void Stuck(Entity v, Entity group, int index, TravelPack p, PackBlock why)
        {
            EntityManager em = EntityManager;
            bool first = p.Blocked == PackBlock.None;
            if (first || p.Blocked != why)
            {
                p.Blocked = why;
                if (first) p.BlockedSince = _now;
                TravelPacks.Set(em, group, index, p);
            }
            string reason = TravelPacks.Why(p);
            _needCooldown[(v, TaskKind.PackForJourney)] = _now + PackRetrySeconds;
            if (first) ColonyLog.Post(em, $"{em.GetComponentData<Villager>(v).Name} espera para viajar: {reason}.", MessageKind.Danger, em.GetComponentData<VillagerBody>(v).Feet, v);
            if (em.GetComponentData<VillagerTask>(v).Kind != TaskKind.None) Finish(v);
            SetStatus(v, "esperando: " + reason, why == PackBlock.NoWay ? IdleReason.NoPath : IdleReason.None);
        }

        /// <summary>A tenda não vem: sai da lista com a lenha dela (withLogs); ou só a lenha que faltou.</summary>
        void DropTent(Entity group, Entity v, bool withLogs)
        {
            EntityManager em = EntityManager;
            DynamicBuffer<TravelPack> list = em.GetBuffer<TravelPack>(group);
            for (int i = list.Length - 1; i >= 0; i--)
            {
                TravelPack p = list[i];
                if (p.Member != v) continue;
                bool drop = withLogs ? p.Into is PackInto.Tent or PackInto.TentLogs : p.Into == PackInto.TentLogs;
                if (drop) list.RemoveAt(i);
            }
        }

        // ------------------------------------------------------------------ M-012: o arreio

        /// <summary>Um carregador livre leva o arreio do estoque à carroça parada sem arreio (uma por vez).</summary>
        bool TryHarnessCart(Entity v)
        {
            EntityManager em = EntityManager;
            if (HomeOf(v) != _colony || !Available(v, Item.Harness, 1)) return false;
            foreach (Entity cart in Carts.All(em))
            {
                Cart c = em.GetComponentData<Cart>(cart);
                if (c.Harness || Carts.InUse(em, cart) || HarnessOnTheWay(cart, v)) continue;
                if (Unreachable(c.Cell)) continue;
                Begin(v, new VillagerTask { Kind = TaskKind.HarnessCart, Entity = cart, Item = Item.Harness, Count = 1, Target = c.Cell },
                    "levando o arreio para a carroça");
                return true;
            }
            return false;
        }

        /// <summary>Outro já leva um arreio para esta carroça.</summary>
        bool HarnessOnTheWay(Entity cart, Entity me)
        {
            EntityManager em = EntityManager;
            using NativeArray<Entity> all = _villagers.ToEntityArray(Allocator.Temp);
            foreach (Entity o in all)
            {
                if (o == me) continue;
                VillagerTask t = em.GetComponentData<VillagerTask>(o);
                if (t.Kind == TaskKind.HarnessCart && t.Entity == cart) return true;
            }
            return false;
        }

        /// <summary>Busca o arreio, anda até a carroça e o põe (CartRules.HarnessSeconds).</summary>
        void DoHarnessCart(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            Entity cart = task.Entity;
            if (!em.Exists(cart) || !em.HasComponent<Cart>(cart) || em.GetComponentData<Cart>(cart).Harness || Carts.InUse(em, cart))
            {
                Finish(v); // a carroça saiu ou já tem arreio: o arreio na mão vai de volta ao estoque com o carregador
                return;
            }
            Cart c = em.GetComponentData<Cart>(cart);
            if (task.Step <= 1)
            {
                if (!Fetch(v, ref task, Item.Harness, 1)) return;
                Next(v, ref task, 2);
                return;
            }
            if (task.Step == 2)
            {
                if (!WalkToWork(v, c.Cell, includeTarget: true)) { Fail(v, c.Cell, "sem caminho até a carroça"); return; }
                SetStatus(v, "pondo o arreio na carroça");
                Next(v, ref task, 3, CartRules.HarnessSeconds);
                return;
            }
            if (!Work(v, ref task, c.Cell)) return;
            Carrying hand = Carried(v);
            if (hand.Item != Item.Harness || hand.Count <= 0) { Finish(v); return; }
            SetCarried(v, Item.Harness, hand.Count - 1);
            c.Harness = true;
            em.SetComponentData(cart, c);
            ColonyLog.Post(em, $"A carroça {c.Id} ganhou um arreio: leva {Carts.Capacity(em, cart)} pilhas.", MessageKind.Work, c.Cell);
            Finish(v);
        }
    }
}
