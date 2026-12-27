using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// H3-3: o que só cada postura faz. Pacífica: o tributo aos orcs (um emissário leva 30 de comida
    /// de carroça ao acampamento descoberto; os orcs não o atacam no caminho). Mercante: a feira (em 2
    /// dias as vilas cordiais mandam o mascate no mesmo dia, e o jogador revende de uma para outra).
    /// Fortaleza: o treino (a milícia e os lutadores de ofício treinam 1 hora por dia junto ao suporte
    /// de armas: VillagerSystem.TryDrill).
    /// Assume um acampamento só, o que foi descoberto (CLAS-ORCS: com vários clãs, o tributo vai a um).
    /// </summary>
    public static class StanceActions
    {
        static double Now(EntityManager em) => em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;
        static double Days(float days) => days * (double)WorldTime.DayLength;

        // ------------------------------------------------------------------ Pacífica · tributo

        /// <summary>O tributo na estrada (um grupo de carroça com essa missão).</summary>
        public static bool TributeOnRoad(EntityManager em)
        {
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<TravelGroup>());
            using var all = q.ToComponentDataArray<TravelGroup>(Allocator.Temp);
            foreach (TravelGroup t in all) if (t.Errand == TravelErrand.Tribute && t.Faction == TravelFaction.Village && !t.Homeward) return true;
            return false;
        }

        /// <summary>Comida da vila no estoque, para o tributo.</summary>
        static int Food(EntityManager em)
        {
            int n = 0;
            foreach (Item f in ItemCatalog.Foods) n += Trade.Count(em, f);
            return n;
        }

        /// <summary>Por que o tributo não pode sair agora (null: pode).</summary>
        public static string CannotTribute(EntityManager em, int campId = 0)
        {
            if (TownStances.Of(em) != TownStance.Peaceful) return "só na postura Pacífica";
            if (!OrcCamps.Of(em, campId, out _, out OrcCamp camp)) return "sem acampamento orc";
            if (camp.SeenAt <= 0) return "acampamento não descoberto";
            ColonyGovernment g = Governance.Of(em);
            double now = Now(em);
            double ready = g.TributeAt > 0 ? g.TributeAt + Days(GovernmentRules.TributeEveryDays) : 0;
            if (now < ready) return $"novo tributo em {Governance.DaysLeft(ready - now)} dias";
            if (TributeOnRoad(em)) return "o tributo está a caminho";
            if (Food(em) < GovernmentRules.TributeFood) return $"falta comida ({GovernmentRules.TributeFood})";
            return null;
        }

        /// <summary>
        /// O tributo: 30 de comida do estoque na carroça, o emissário (who; sem ninguém, o condutor
        /// livre mais perto) a conduz até a beira do acampamento. Entregue: o Alerta cai 20 e o
        /// Suprimento sobe 30 (<see cref="TributeArrived"/>). Uma vez a cada 6 dias, contados da saída.
        /// </summary>
        public static bool SendTribute(EntityManager em, Entity who, out string why, int campId = 0)
        {
            why = CannotTribute(em, campId);
            if (why != null) return false;
            OrcCamps.Of(em, campId, out _, out OrcCamp camp);
            Entity colony = Colony.Ensure(em);
            int3 banner = em.GetComponentData<ColonyBanner>(colony).Cell;
            Entity cart = Carts.Free(em, banner);
            if (cart == Entity.Null) { why = "sem carroça livre"; return false; }
            if (who != Entity.Null && !Carts.CanDrive(em, who)) { why = "quem leva não está livre"; return false; }
            // A comida: os itens de que há mais primeiro.
            var foods = new List<(Item item, int n)>();
            foreach (Item f in ItemCatalog.Foods) { int n = Trade.Count(em, f); if (n > 0) foods.Add((f, n)); }
            foods.Sort((a, b) => b.n != a.n ? b.n.CompareTo(a.n) : a.item.CompareTo(b.item));
            int left = GovernmentRules.TributeFood;
            var taken = new List<(Item item, int n)>();
            foreach ((Item item, int n) in foods)
            {
                if (left <= 0) break;
                int take = math.min(n, left);
                if (Trade.Take(em, item, take, FlowCause.CartOut) < take) continue;
                Carts.Put(em, cart, item, take);
                taken.Add((item, take));
                left -= take;
            }
            Carts.Claim(em, cart, colony);
            var members = who != Entity.Null ? new List<Entity> { who } : null;
            string no = left > 0 ? $"falta comida ({GovernmentRules.TributeFood})" : null;
            if (no == null && !Carts.Go(em, cart, CampAssaults.Approach(em, camp), members, Entity.Null, TravelErrand.Tribute, "o acampamento orc", out _, out no))
                no ??= em.GetComponentData<Cart>(cart).Why.ToString();
            if (no != null || em.GetComponentData<Cart>(cart).Group == Entity.Null)
            {
                // Não partiu: a comida volta ao estoque e a carroça fica livre.
                if (em.Exists(cart) && em.GetComponentData<Cart>(cart).Group == Entity.Null)
                {
                    Carts.Unload(em, cart, em.GetComponentData<Cart>(cart).Cell);
                    Carts.Release(em, cart);
                }
                why = string.IsNullOrEmpty(no) ? "sem caminho" : no;
                return false;
            }
            ColonyGovernment g = Governance.Of(em);
            g.TributeAt = Now(em);
            g.TributeCamp = camp.CampId;
            Governance.Set(em, g);
            ColonyLog.Post(em, $"O tributo partiu para o acampamento do clã {ClanRules.Name(camp.Clan)}: {GovernmentRules.TributeFood} de comida.", MessageKind.Trade);
            return true;
        }

        /// <summary>A carroça do tributo chegou à beira do acampamento: a comida fica com os orcs; Alerta −20, Suprimento +30.</summary>
        public static void TributeArrived(EntityManager em, Entity cart)
        {
            int given = 0;
            foreach (Item f in ItemCatalog.Foods) given += Carts.Take(em, cart, f, int.MaxValue);
            if (given <= 0 || !OrcCamps.Of(em, Governance.Of(em).TributeCamp, out Entity home, out OrcCamp camp)) return;
            OrcCamps.AddAlert(ref camp, -GovernmentRules.TributeAlert);
            OrcCamps.AddSupply(ref camp, GovernmentRules.TributeSupply);
            em.SetComponentData(home, camp);
            ColonyLog.Post(em, $"Os orcs aceitaram o tributo ({given} de comida): o alerta deles caiu.", MessageKind.Goal, camp.Center);
        }

        /// <summary>O tributo nem saiu (sem rota a planejar): o prazo de 6 dias não conta.</summary>
        internal static void TributeDidNotLeave(EntityManager em)
        {
            ColonyGovernment g = Governance.Of(em);
            g.TributeAt = 0;
            Governance.Set(em, g);
        }

        // ------------------------------------------------------------------ Mercante · feira

        /// <summary>A feira de hoje está aberta (os mascates vieram ou estão vindo).</summary>
        public static bool FairDay(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            if (!em.HasComponent<ColonyGovernment>(colony)) return false;
            ColonyGovernment g = em.GetComponentData<ColonyGovernment>(colony);
            return g.FairOpened && Now(em) < g.FairAt + WorldTime.DayLength;
        }

        public static string CannotFair(EntityManager em)
        {
            if (TownStances.Of(em) != TownStance.Merchant) return "só na postura Mercante";
            ColonyGovernment g = Governance.Of(em);
            double now = Now(em);
            if (g.FairAt > 0) return now < g.FairAt ? $"feira em {Governance.DaysLeft(g.FairAt - now)} dias" : "feira hoje";
            double ready = g.FairMarkedAt > 0 ? g.FairMarkedAt + Days(GovernmentRules.FairEveryDays) : 0;
            if (now < ready) return $"nova feira em {Governance.DaysLeft(ready - now)} dias";
            return null;
        }

        /// <summary>Marca a feira no estandarte: daqui a 2 dias.</summary>
        public static bool MarkFair(EntityManager em, out string why)
        {
            why = CannotFair(em);
            if (why != null) return false;
            double now = Now(em);
            ColonyGovernment g = Governance.Of(em);
            g.FairAt = now + Days(GovernmentRules.FairInDays);
            g.FairMarkedAt = now;
            g.FairOpened = false;
            Governance.Set(em, g);
            ColonyLog.Post(em, $"Feira marcada no estandarte: em {GovernmentRules.FairInDays:0} dias as vilas cordiais mandam o mascate.", MessageKind.Trade);
            return true;
        }

        /// <summary>Vila que vem à feira: conhecida, aberta ao comércio, cordial ou melhor.</summary>
        public static bool Invited(EntityManager em, Entity town, double now)
        {
            Town t = em.GetComponentData<Town>(town);
            return t.Known && !Diplomacy.Closed(em, town, now) && Diplomacy.Band(em, town) >= TownBand.Cordial;
        }

        /// <summary>
        /// A feira no dia: abre chamando o mascate de cada vila cordial (a visita sai agora); cada
        /// mascate que chega dá +0,03 de relação; no fim do dia a feira acaba.
        /// </summary>
        public static void Tick(EntityManager em, double now)
        {
            Entity colony = Colony.Ensure(em);
            if (!em.HasComponent<ColonyGovernment>(colony)) return;
            ColonyGovernment g = em.GetComponentData<ColonyGovernment>(colony);
            if (g.FairAt <= 0 || now < g.FairAt) return;
            if (!em.HasBuffer<FairGuest>(colony)) em.AddBuffer<FairGuest>(colony);
            if (!g.FairOpened)
            {
                g.FairOpened = true;
                em.SetComponentData(colony, g);
                em.GetBuffer<FairGuest>(colony).Clear();
                int asked = 0;
                using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<Town>()))
                using (var towns = q.ToEntityArray(Allocator.Temp))
                    foreach (Entity e in towns)
                    {
                        if (!Invited(em, e, now)) continue;
                        Town t = em.GetComponentData<Town>(e);
                        if (t.Trader == Entity.Null || !em.Exists(t.Trader))
                        {
                            t.NextTrader = math.min(t.NextTrader, now);
                            em.SetComponentData(e, t);
                        }
                        em.GetBuffer<FairGuest>(colony).Add(new FairGuest { Town = e });
                        asked++;
                    }
                ColonyLog.Post(em, asked > 0 ? $"Dia de feira: {asked} {(asked == 1 ? "vila manda" : "vilas mandam")} o mascate." : "Dia de feira, mas nenhuma vila cordial para vir.", MessageKind.Trade);
                return;
            }
            DynamicBuffer<FairGuest> guests = em.GetBuffer<FairGuest>(colony);
            for (int i = guests.Length - 1; i >= 0; i--)
            {
                Entity town = guests[i].Town;
                if (!em.Exists(town) || !em.HasComponent<Town>(town)) { guests.RemoveAt(i); continue; }
                if (!Trade.TraderPresent(em, town)) continue;
                guests.RemoveAt(i);
                Diplomacy.Change(em, town, GovernmentRules.FairRelation);
                guests = em.GetBuffer<FairGuest>(colony);
            }
            if (now < g.FairAt + WorldTime.DayLength) return;
            em.GetBuffer<FairGuest>(colony).Clear();
            g.FairAt = 0;
            g.FairOpened = false;
            em.SetComponentData(colony, g);
        }

        /// <summary>O preço de comprar de uma vila e vender a outra, por unidade (ganho: venda − compra).</summary>
        public static void ResellPrice(EntityManager em, Entity from, Entity to, Item item, out int buy, out int sell)
        {
            buy = Trade.BuyPrice(em, from, em.GetComponentData<Town>(from), item);
            sell = Trade.SellPrice(em, em.GetComponentData<Town>(to), item);
        }

        /// <summary>
        /// Na feira, as vilas compram umas das outras pelo jogador: ele compra de uma e revende na
        /// hora à outra (a mercadoria não passa pelo estoque). Os dois mascates precisam estar aqui.
        /// </summary>
        public static bool Resell(EntityManager em, Entity from, Entity to, Item item, int count, out string why)
        {
            why = null;
            if (!FairDay(em)) why = "só no dia da feira";
            else if (from == to || !Trade.TraderPresent(em, from) || !Trade.TraderPresent(em, to)) why = "os dois mascates precisam estar na feira";
            else if (Residents.OffTrade(em, from, item)) why = "não vendem isso agora";
            if (why != null) return false;
            ResellPrice(em, from, to, item, out int buy, out int sell);
            Entity colony = Colony.Ensure(em);
            Treasury money = em.GetComponentData<Treasury>(colony);
            if (money.Coins < buy * count) { why = $"faltam moedas ({buy * count})"; return false; }
            money.Coins += (sell - buy) * count;
            em.SetComponentData(colony, money);
            foreach (Entity e in new[] { from, to })
            {
                Town t = em.GetComponentData<Town>(e);
                t.Prosperity += 0.02f * count;
                em.SetComponentData(e, t);
            }
            ColonyLog.Post(em, $"Feira: {ItemCatalog.CountName(item, count)} de {em.GetComponentData<Town>(from).Name} para {em.GetComponentData<Town>(to).Name} ({(sell - buy) * count:+0;−0;0} moedas).", MessageKind.Trade);
            return true;
        }

        // ------------------------------------------------------------------ Fortaleza · treino

        public static string CannotTrain(EntityManager em)
        {
            if (TownStances.Of(em) != TownStance.Stronghold) return "só na postura Fortaleza";
            if (Militia.Racks(em, Settlements.Village(em)).Count == 0) return "sem suporte de armas";
            return null;
        }

        public static bool Training(EntityManager em) => TownStances.Of(em) == TownStance.Stronghold && Governance.Of(em).Training;

        public static bool SetTraining(EntityManager em, bool on, out string why)
        {
            why = on ? CannotTrain(em) : null;
            if (why != null) return false;
            ColonyGovernment g = Governance.Of(em);
            g.Training = on;
            Governance.Set(em, g);
            return true;
        }

        /// <summary>Quem treina: miliciano marcado ou lutador de ofício, adulto, da vila.</summary>
        public static bool Drills(EntityManager em, Entity v, in Villager who)
        {
            if (who.IsTrader || who.Retired || em.HasComponent<Child>(v)) return false;
            return Professions.Fights(who.Profession) || Militia.Member(em, v);
        }

        /// <summary>
        /// Uma hora de treino feita: o miliciano guarda experiência de Guarda como se tivesse lutado
        /// 30 s; o lutador de ofício ganha a mesma experiência no ofício dele.
        /// </summary>
        public static void Drilled(EntityManager em, Entity v)
        {
            Villager who = em.GetComponentData<Villager>(v);
            if (Professions.Fights(who.Profession))
            {
                who.Experience += (int)(GovernmentRules.TrainFightSeconds * MilitiaRules.PracticePerSecond);
                em.SetComponentData(v, who);
                return;
            }
            Militia.Practise(em, v, GovernmentRules.TrainFightSeconds, Entity.Null);
        }
    }
}
