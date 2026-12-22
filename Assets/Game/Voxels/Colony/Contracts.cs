using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// H3-3 · Federação Comercial: um contrato com uma vila vizinha (na colônia). Entregar Count de
    /// um item que a vila quer a cada 5 dias, 5 vezes, pelo preço do dia em que foi firmado +30%
    /// (Price, por unidade, travado). Due: até quando a próxima entrega tem de chegar.
    /// </summary>
    [InternalBufferCapacity(0)]
    public struct TradeContract : IBufferElementData
    {
        public Entity Town;
        public Item Item;
        public int Count, Price, Done;
        public double Signed, Due;
        /// <summary>A carroça desta entrega está na estrada.</summary>
        public bool OnRoad;
    }

    /// <summary>H3-3: contrato rompido com uma vila: nenhum novo com ela até então.</summary>
    [InternalBufferCapacity(0)]
    public struct ContractBan : IBufferElementData
    {
        public Entity Town;
        public double Until;
    }

    /// <summary>
    /// H3-3: os contratos da Federação Comercial. Firmados por emissário (Envoys, Proposal.Contract)
    /// com vilas cordiais ou melhores, até 2; cada entrega vai de carroça, como qualquer entrega
    /// (Trade.SendCart). Entrega que não chega no prazo rompe o contrato (−0,10 e 10 dias sem novo
    /// com aquela vila); cumprido até o fim, +0,10 e 50 moedas.
    /// </summary>
    public static class Contracts
    {
        static double Now(EntityManager em) => em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;
        static double Days(float days) => days * (double)WorldTime.DayLength;

        public static List<TradeContract> All(EntityManager em)
        {
            var list = new List<TradeContract>();
            Entity colony = Colony.Ensure(em);
            if (!em.HasBuffer<TradeContract>(colony)) return list;
            foreach (TradeContract c in em.GetBuffer<TradeContract>(colony, true)) list.Add(c);
            return list;
        }

        public static int Count(EntityManager em) => All(em).Count;

        public static bool With(EntityManager em, Entity town, out TradeContract found)
        {
            found = default;
            foreach (TradeContract c in All(em)) if (c.Town == town) { found = c; return true; }
            return false;
        }

        static DynamicBuffer<TradeContract> Buffer(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            return em.HasBuffer<TradeContract>(colony) ? em.GetBuffer<TradeContract>(colony) : em.AddBuffer<TradeContract>(colony);
        }

        static DynamicBuffer<ContractBan> Bans(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            return em.HasBuffer<ContractBan>(colony) ? em.GetBuffer<ContractBan>(colony) : em.AddBuffer<ContractBan>(colony);
        }

        public static double BannedUntil(EntityManager em, Entity town)
        {
            Entity colony = Colony.Ensure(em);
            if (!em.HasBuffer<ContractBan>(colony)) return 0;
            foreach (ContractBan b in em.GetBuffer<ContractBan>(colony, true)) if (b.Town == town) return b.Until;
            return 0;
        }

        /// <summary>O que a vila pede: o primeiro item que ela quer.</summary>
        public static Item ItemFor(in Town t) => t.Wants1;

        /// <summary>Unidades por entrega: de 8 a 16, sorteadas pelo lugar da vila e o dia (sem tocar no sorteio dos outros sistemas).</summary>
        public static int AmountFor(in Town t, int day)
        {
            uint h = math.hash(new int3(t.Location.x, t.Location.y, day));
            return GovernmentRules.ContractLeast + (int)(h % (uint)(GovernmentRules.ContractMost - GovernmentRules.ContractLeast + 1));
        }

        /// <summary>O preço travado por unidade: o que o mascate pagaria hoje, +30%.</summary>
        public static int PriceFor(EntityManager em, in Town t, Item item) =>
            (int)math.round(Trade.SellPrice(em, t, item) * GovernmentRules.ContractPremium);

        /// <summary>Por que a vila não firmaria um contrato agora (null: firmaria) — vale na chegada do emissário.</summary>
        public static string Refusal(EntityManager em, Entity town, double now)
        {
            if (Governance.Kind(em) != TownGovernment.Federation) return "só na Federação Comercial";
            if (Diplomacy.Band(em, town) < TownBand.Cordial) return "relação abaixo de cordial";
            if (With(em, town, out _)) return "já há contrato";
            if (Count(em) >= GovernmentRules.MostContracts) return $"já há {GovernmentRules.MostContracts} contratos";
            double ban = BannedUntil(em, town);
            if (now < ban) return $"contrato rompido: novo em {Governance.DaysLeft(ban - now)} dias";
            return null;
        }

        /// <summary>Por que não dá para mandar a proposta agora (null: dá): a de cima, mais a ação de governo.</summary>
        public static string CannotPropose(EntityManager em, Entity town)
        {
            string no = Refusal(em, town, Now(em));
            return no ?? Governance.ActionProblem(em);
        }

        /// <summary>Manda o emissário propor um contrato (Envoys.Send).</summary>
        public static bool Propose(EntityManager em, Entity town, Entity who, out string why)
        {
            why = CannotPropose(em, town);
            if (why != null) return false;
            return Envoys.Send(em, town, who, Proposal.Contract, out why);
        }

        /// <summary>O emissário chegou e a vila aceitou: o contrato vale daqui, com a primeira entrega em 5 dias.</summary>
        public static void Sign(EntityManager em, Entity town, double now)
        {
            Town t = em.GetComponentData<Town>(town);
            Item item = ItemFor(t);
            int day = (int)(now / WorldTime.DayLength);
            var c = new TradeContract
            {
                Town = town, Item = item, Count = AmountFor(t, day), Price = PriceFor(em, t, item),
                Signed = now, Due = now + Days(GovernmentRules.ContractEveryDays),
            };
            Buffer(em).Add(c);
            ColonyLog.Post(em, $"Contrato com {t.Name}: {c.Count} {ItemCatalog.Name(item).ToLowerInvariant()} a cada {GovernmentRules.ContractEveryDays:0} dias, {GovernmentRules.ContractDeliveries} vezes, a {c.Price} moedas cada.", MessageKind.Trade);
        }

        /// <summary>Por que a entrega não pode sair agora (null: pode).</summary>
        public static string CannotDeliver(EntityManager em, Entity town)
        {
            if (!With(em, town, out TradeContract c)) return "sem contrato";
            if (c.OnRoad || em.GetComponentData<Town>(town).OnRoad) return "a carroça está na estrada";
            if (Trade.Count(em, c.Item) < c.Count) return $"faltam {ItemCatalog.Name(c.Item).ToLowerInvariant()} ({Trade.Count(em, c.Item)}/{c.Count})";
            return null;
        }

        /// <summary>A entrega do contrato sai de carroça (com condutor), como qualquer entrega.</summary>
        public static bool Deliver(EntityManager em, Entity town, out string why)
        {
            why = CannotDeliver(em, town);
            if (why != null) return false;
            With(em, town, out TradeContract c);
            if (!Trade.SendCart(em, town, c.Item, c.Count, false, out why)) return false;
            SetOnRoad(em, town, true);
            return true;
        }

        static void SetOnRoad(EntityManager em, Entity town, bool on)
        {
            DynamicBuffer<TradeContract> list = Buffer(em);
            for (int i = 0; i < list.Length; i++)
            {
                if (list[i].Town != town) continue;
                TradeContract c = list[i];
                c.OnRoad = on;
                list[i] = c;
            }
        }

        /// <summary>A carroça que chega a esta vila é a do contrato?</summary>
        public static bool Arriving(EntityManager em, Entity town) => With(em, town, out TradeContract c) && c.OnRoad;

        /// <summary>
        /// A entrega chegou: paga pelo preço travado o que chegou; a próxima vence 5 dias depois desta.
        /// A quinta fecha o contrato: +0,10 e 50 moedas.
        /// </summary>
        public static void Arrived(EntityManager em, Entity town, Entity cart, double now)
        {
            DynamicBuffer<TradeContract> list = Buffer(em);
            for (int i = 0; i < list.Length; i++)
            {
                if (list[i].Town != town) continue;
                TradeContract c = list[i];
                int came = Carts.Take(em, cart, c.Item, c.Count, town);
                c.OnRoad = false;
                Entity colony = Colony.Ensure(em);
                Treasury money = em.GetComponentData<Treasury>(colony);
                money.Coins += came * c.Price;
                em.SetComponentData(colony, money);
                Town t = em.GetComponentData<Town>(town);
                if (came <= 0)
                {
                    list[i] = c;
                    return;
                }
                c.Done++;
                c.Due += Days(GovernmentRules.ContractEveryDays);
                if (c.Done >= GovernmentRules.ContractDeliveries)
                {
                    list.RemoveAt(i);
                    money = em.GetComponentData<Treasury>(colony);
                    money.Coins += GovernmentRules.ContractBonus;
                    em.SetComponentData(colony, money);
                    Diplomacy.Change(em, town, GovernmentRules.ContractKept);
                    ColonyLog.Post(em, $"Contrato com {t.Name} cumprido: +{came * c.Price} moedas e +{GovernmentRules.ContractBonus} de bônus.", MessageKind.Goal);
                    return;
                }
                list[i] = c;
                ColonyLog.Post(em, $"Entrega do contrato em {t.Name} ({c.Done}/{GovernmentRules.ContractDeliveries}): +{came * c.Price} moedas.", MessageKind.Trade);
                return;
            }
        }

        /// <summary>A carroça voltou sem entregar (rota cortada, nem saiu): a entrega pode sair de novo.</summary>
        internal static void CartBack(EntityManager em, Entity town)
        {
            if (Arriving(em, town)) SetOnRoad(em, town, false);
        }

        /// <summary>Rompe um contrato (prazo vencido): −0,10 e nenhum novo com aquela vila por 10 dias.</summary>
        static void Break(EntityManager em, int index, double now)
        {
            DynamicBuffer<TradeContract> list = Buffer(em);
            TradeContract c = list[index];
            list.RemoveAt(index);
            DynamicBuffer<ContractBan> bans = Bans(em);
            for (int i = bans.Length - 1; i >= 0; i--) if (bans[i].Town == c.Town) bans.RemoveAt(i);
            bans.Add(new ContractBan { Town = c.Town, Until = now + Days(GovernmentRules.ContractPauseDays) });
            if (!em.Exists(c.Town) || !em.HasComponent<Town>(c.Town)) return;
            Diplomacy.Change(em, c.Town, -GovernmentRules.ContractBroken);
            ColonyLog.Post(em, $"Contrato com {em.GetComponentData<Town>(c.Town).Name} rompido: a entrega não chegou a tempo.", MessageKind.Danger);
        }

        /// <summary>Os prazos: entrega vencida rompe o contrato; vila que deixou de existir também; bans vencidos saem.</summary>
        public static void Tick(EntityManager em, double now)
        {
            Entity colony = Colony.Ensure(em);
            if (em.HasBuffer<TradeContract>(colony))
            {
                DynamicBuffer<TradeContract> list = em.GetBuffer<TradeContract>(colony);
                for (int i = list.Length - 1; i >= 0; i--)
                {
                    TradeContract c = list[i];
                    bool gone = !em.Exists(c.Town) || !em.HasComponent<Town>(c.Town);
                    if (!gone && now <= c.Due) continue;
                    Break(em, i, now);
                    list = em.GetBuffer<TradeContract>(colony);
                }
            }
            if (em.HasBuffer<ContractBan>(colony))
            {
                DynamicBuffer<ContractBan> bans = em.GetBuffer<ContractBan>(colony);
                for (int i = bans.Length - 1; i >= 0; i--) if (bans[i].Until <= now) bans.RemoveAt(i);
            }
        }
    }
}
