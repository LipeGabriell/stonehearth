using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// EXTRA-8: o Engenheiro conserta a carroça parada no lugar onde ele mora: leva as toras (e a barra) do
    /// estoque até junto dela e trabalha ali. O material entregue e o trabalho feito ficam na carroça
    /// (CartMend): outro Engenheiro continua.
    /// </summary>
    public partial class VillagerSystem
    {
        /// <summary>Experiência ganha fora do trabalho comum (o conserto na estrada).</summary>
        internal void Learned(Entity v, int amount) => GainExperience(v, amount);

        /// <summary>Com invasor, ninguém conserta.</summary>
        bool TryMendCart(Entity v)
        {
            if (_raid || _localEnemies.Count > 0 || !EngineerFree(v) || CoolingDown(v, TaskKind.MendCart)) return false;
            EntityManager em = EntityManager;
            Entity home = HomeOf(v);
            foreach (Entity cart in Carts.All(em))
            {
                Cart c = em.GetComponentData<Cart>(cart);
                if ((c.Group != Entity.Null && em.Exists(c.Group)) || !CartCare.Wants(c) || Unreachable(c.Cell) || MendingCart(cart, v)) continue;
                Entity place = CartCare.PlaceOf(em, cart);
                if (place == Entity.Null || place != (home == _colony ? Settlements.Village(em) : home)) continue;
                CartMend m = Bill(cart, c);
                if (!m.Ready && !Available(v, Lacking(m, out _), 1)) continue;
                Begin(v, new VillagerTask { Kind = TaskKind.MendCart, Entity = cart, Target = c.Cell }, "consertando a carroça");
                return true;
            }
            return false;
        }

        /// <summary>A conta de agora, com o que já foi entregue (a carroça pode ter viajado entre uma ida e outra).</summary>
        CartMend Bill(Entity cart, in Cart c)
        {
            CartMend bill = CartCare.Bill(c);
            if (!EntityManager.HasComponent<CartMend>(cart)) return bill;
            CartMend had = EntityManager.GetComponentData<CartMend>(cart);
            bill.LogsHave = had.LogsHave;
            bill.IronHave = had.IronHave;
            bill.BronzeHave = had.BronzeHave;
            bill.Work = had.Work;
            return bill;
        }

        static Item Lacking(in CartMend m, out int count)
        {
            if (m.LogsHave < m.Logs) { count = m.Logs - m.LogsHave; return Item.Log; }
            if (m.IronHave < m.Iron) { count = m.Iron - m.IronHave; return Item.IronBar; }
            count = m.Bronze - m.BronzeHave;
            return Item.BronzeBar;
        }

        bool MendingCart(Entity cart, Entity me)
        {
            using NativeArray<Entity> all = _villagers.ToEntityArray(Allocator.Temp);
            foreach (Entity o in all)
            {
                if (o == me) continue;
                VillagerTask t = EntityManager.GetComponentData<VillagerTask>(o);
                if (t.Kind == TaskKind.MendCart && t.Entity == cart) return true;
            }
            return false;
        }

        void DoMendCart(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            Entity cart = task.Entity;
            if (!em.Exists(cart) || !em.HasComponent<Cart>(cart)) { Finish(v); return; }
            Cart c = em.GetComponentData<Cart>(cart);
            if ((c.Group != Entity.Null && em.Exists(c.Group)) || !CartCare.Wants(c)) { Finish(v); return; } // saiu, ou outro já a consertou
            CartMend m = Bill(cart, c);
            if (task.Step <= 1)
            {
                if (!m.Ready)
                {
                    Item item = Lacking(m, out int count);
                    if (!Available(v, item, 1)) { _needCooldown[(v, TaskKind.MendCart)] = _now + PackRetrySeconds; Finish(v); return; }
                    if (!Fetch(v, ref task, item, math.min(count, CarryLimitFor(v, item)))) return;
                }
                Next(v, ref task, 2);
                return;
            }
            if (task.Step == 2)
            {
                if (!WalkToWork(v, c.Cell, includeTarget: false)) { Fail(v, c.Cell, "sem caminho até a carroça"); return; }
                Next(v, ref task, 3, 1f);
                return;
            }
            if (task.Step == 3)
            {
                if (!Work(v, ref task, c.Cell)) return;
                if (!m.Ready)
                {
                    Item item = Lacking(m, out int count);
                    Carrying hand = Carried(v);
                    if (hand.Item == item && hand.Count > 0)
                    {
                        int put = math.min(hand.Count, count);
                        if (item == Item.Log) m.LogsHave += put; else if (item == Item.IronBar) m.IronHave += put; else m.BronzeHave += put;
                        SetCarried(v, item, hand.Count - put);
                    }
                }
                Keep(cart, m);
                Next(v, ref task, (byte)(m.Ready ? 4 : 0));
                return;
            }
            if (!m.Ready) { Next(v, ref task, 0); return; }
            Face(v, c.Cell);
            m.Work += _dt / math.max(5f, CartCare.MendTime(c, EngineerRules.Rank(em.GetComponentData<Villager>(v).Experience)));
            if (m.Work < 1f) { Keep(cart, m); return; }
            bool bronze = c.WantsBronze && !c.Bronze;
            string name = CartCare.NameOf(em, cart);
            CartCare.Mended(em, cart);
            GainExperience(v, EngineerRules.MendExperience);
            ColonyLog.PostQuiet(em, $"{em.GetComponentData<Villager>(v).Name} consertou {name}{(bronze ? " e pôs o eixo de bronze" : "")}.", MessageKind.Work, c.Cell);
            Finish(v);
        }

        void Keep(Entity cart, in CartMend m)
        {
            if (EntityManager.HasComponent<CartMend>(cart)) EntityManager.SetComponentData(cart, m);
            else EntityManager.AddComponentData(cart, m);
        }
    }
}
