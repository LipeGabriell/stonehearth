using System.Collections.Generic;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// H3-1: o que o prefeito decide à mesa, uma decisão por vez, sempre na mesma ordem: milícia,
    /// ofício a quem chega, comida, casa, ferramenta, e por fim a diretriz. Cada linha que age gasta
    /// a decisão. Ele nunca cava, corta fora de lote, derruba, põe peça de máquina, muda a diretriz,
    /// nem manda ou chama gente: só convoca e dispensa a milícia, dá ofício, enfileira receitas da
    /// cidade, ajusta a linha de suprimento e planeja casas nos lotes.
    /// </summary>
    public static class CityMayor
    {
        /// <summary>Linhas da tabela que só agem uma vez por despacho (bits em City.RowsUsed).</summary>
        const byte MilitiaRow = 1, FoodRow = 4, ToolRow = 16, DirectiveRow = 32, WorkshopRow = 64;

        public static void Decide(EntityManager em, Entity post, double now)
        {
            City c = Cities.Get(em, post);
            Entity place = em.GetComponentData<Outpost>(post).Place;
            if (place == Entity.Null || !em.Exists(place)) return;
            var map = new SettlementMap();
            map.Refresh(em);
            List<Entity> residents = Outposts.Residents(em, post);
            byte used = c.RowsUsed;
            byte row = 0;
            if ((used & MilitiaRow) == 0 && CallMilitia(em, post, place, map)) row = MilitiaRow;
            else if (Trade(em, post, place, map, residents)) row = 2;
            else if ((used & FoodRow) == 0 && Food(em, post, place, map)) row = FoodRow;
            else if (House(em, post, place, map, residents, now, spare: false)) row = 8;
            else if ((used & WorkshopRow) == 0 && Workshop(em, post, place, map, residents, now)) row = WorkshopRow; // H3-3: Conselho de Fronteira
            else if ((used & ToolRow) == 0 && Tool(em, post, place, map, residents)) row = ToolRow;
            else if ((used & DirectiveRow) == 0 && Cities.IsCity(em, post) && Directive(em, post, place, map, residents, now)) row = DirectiveRow; // H3-3: o posto do Conselho, sem diretriz
            c = Cities.Get(em, post);
            c.RowsUsed |= row;
            Cities.Put(em, post, c);
        }

        static string Name(EntityManager em, Entity v) => em.GetComponentData<Villager>(v).Name.ToString();

        // ------------------------------------------------------------------ 1 · a milícia

        /// <summary>Aviso de ataque à cidade: o bando a caminho já avistado, sob ataque, ou orc na área.</summary>
        public static bool Threat(EntityManager em, Entity post, Entity place, SettlementMap map)
        {
            if (PostRaids.UnderAttack(em, post)) return true;
            PostThreat t = PostRaids.Threat(em, post);
            if (PostRaids.Threatened(em, post) && (t.ToldComing || t.ToldAttack)) return true;
            return PostRaids.OrcsIn(em, place, map) > 0;
        }

        static bool CallMilitia(EntityManager em, Entity post, Entity place, SettlementMap map)
        {
            bool threat = Threat(em, post, place, map);
            bool called = em.HasComponent<MilitiaCall>(place);
            City c = Cities.Get(em, post);
            if (threat && !called)
            {
                if (Militia.CannotCall(em, place) != null) return false;
                if (!Militia.Call(em, place, out _)) return false;
                c = Cities.Get(em, post);
                c.MilitiaByMayor = true;
                Cities.Put(em, post, c);
                Cities.Note(em, post, "Convocou a milícia");
                return true;
            }
            if (!threat && called && c.MilitiaByMayor)
            {
                Militia.Dismiss(em, place);
                c = Cities.Get(em, post);
                c.MilitiaByMayor = false;
                Cities.Put(em, post, c);
                Cities.Note(em, post, "Dispensou a milícia");
                return true;
            }
            return false;
        }

        // ------------------------------------------------------------------ 2 · ofício a quem chega

        static bool Pending(EntityManager em, Entity v, out Profession wanted)
        {
            ProfessionRequest r = em.GetComponentData<ProfessionRequest>(v);
            wanted = r.Wanted;
            return r.Pending;
        }

        /// <summary>Quantos moradores têm (ou vão tomar) este ofício.</summary>
        static int Holding(EntityManager em, List<Entity> residents, Profession p)
        {
            int n = 0;
            foreach (Entity v in residents)
                if (em.GetComponentData<Villager>(v).Profession == p || (Pending(em, v, out Profession w) && w == p)) n++;
            return n;
        }

        /// <summary>Morador adulto sem ofício (Trabalhador), que não é o prefeito nem tem pedido de ofício.</summary>
        static Entity Newcomer(EntityManager em, Entity post, List<Entity> residents)
        {
            int mayor = Cities.Get(em, post).MayorId;
            foreach (Entity v in residents)
            {
                if (em.HasComponent<Child>(v)) continue;
                Villager who = em.GetComponentData<Villager>(v);
                if (who.Id == mayor || who.Retired || who.IsTrader || who.Profession != Profession.Worker || Pending(em, v, out _)) continue;
                return v;
            }
            return Entity.Null;
        }

        /// <summary>O ofício que a diretriz pede para quem chega (Worker: nenhum).</summary>
        public static Profession Wanted(EntityManager em, Entity post, Entity place, SettlementMap map, List<Entity> residents)
        {
            switch (Cities.Get(em, post).Directive)
            {
                case CityDirective.Grow:
                    // Fazendeiro, depois Construtor: o Trabalhador é quem constrói.
                    return Holding(em, residents, Profession.Farmer) == 0 ? Profession.Farmer : Profession.Worker;
                case CityDirective.Produce:
                    foreach (PartKind kind in Cities.Stations(em, place, map))
                    {
                        List<Profession> trades = Cities.TradesAt(kind);
                        bool staffed = false;
                        foreach (Profession p in trades) if (Holding(em, residents, p) > 0) staffed = true;
                        if (!staffed && trades.Count > 0) return trades[0];
                    }
                    return Profession.Worker;
                case CityDirective.Defend:
                    return Holding(em, residents, Profession.Guard) < residents.Count / CityRules.ResidentsPerGuard ? Profession.Guard : Profession.Worker;
                default:
                    return Profession.Worker;
            }
        }

        /// <summary>Ferramentas do ofício no estoque da cidade, menos as que outro pedido já vai buscar.</summary>
        static int ToolsFree(EntityManager em, Entity place, List<Entity> residents, Item tool)
        {
            int n = Settlements.Stock(em, place).Get(tool);
            foreach (Entity v in residents)
                if (Pending(em, v, out Profession w) && Professions.Tool(w, out Item t) && t == tool) n--;
            return n;
        }

        static bool Trade(EntityManager em, Entity post, Entity place, SettlementMap map, List<Entity> residents)
        {
            Entity v = Newcomer(em, post, residents);
            if (v == Entity.Null) return false;
            Profession want = Wanted(em, post, place, map, residents);
            if (want == Profession.Worker || !Professions.Tool(want, out Item tool)) return false;
            if (ToolsFree(em, place, residents, tool) <= 0) return false;
            Villager who = em.GetComponentData<Villager>(v);
            TradeExperience kept = em.HasComponent<TradeExperience>(v) ? em.GetComponentData<TradeExperience>(v) : default;
            if (Professions.Requirement(want, who, kept) != null || !Deeds.Known(em, want)) return false;
            em.SetComponentData(v, new ProfessionRequest { Wanted = want, Pending = true });
            Cities.Note(em, post, $"Deu o ofício de {Professions.Name(want)} a {Name(em, v)}");
            return true;
        }

        // ------------------------------------------------------------------ 3 · comida

        static bool OrderPending(EntityManager em, Entity place, int recipe)
        {
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<ProductionOrder>());
            using var orders = q.ToComponentDataArray<ProductionOrder>(Allocator.Temp);
            foreach (ProductionOrder o in orders)
                if (o.Recipe == recipe && o.Settlement == place && !o.Finished && (o.Mode != OrderMode.Once || o.Made < o.Amount)) return true;
            return false;
        }

        static bool Food(EntityManager em, Entity post, Entity place, SettlementMap map)
        {
            if (Outposts.FoodDays(em, post) >= CityRules.LowFoodDays) return false;
            List<PartKind> stations = Cities.Stations(em, place, map);
            ColonyStock stock = Settlements.Stock(em, place);
            var queued = new List<string>();
            for (int i = 0; i < Recipes.All.Length; i++)
            {
                RecipeDef r = Recipes.All[i];
                if (!ItemCatalog.IsFood(r.Out) || !stations.Contains(r.Station) || OrderPending(em, place, i)) continue;
                if (r.N1 > 0 && stock.Get(r.In1) < r.N1) continue;
                if (r.N2 > 0 && stock.Get(r.In2) < r.N2) continue;
                ProductionApi.AddOrder(em, i, OrderMode.Once, 1, settlement: place);
                queued.Add(r.Name.ToLowerInvariant());
            }
            Outpost p = em.GetComponentData<Outpost>(post);
            int before = p.FoodPerResident;
            Outposts.SetFoodPerResident(em, post, before + CityRules.FoodRuleStep);
            int after = em.GetComponentData<Outpost>(post).FoodPerResident;
            if (queued.Count == 0 && after == before) return false;
            string text = queued.Count > 0 ? $"Pouca comida: fila de {string.Join(", ", queued)}" : "Pouca comida";
            if (after != before) text += $"; carroça traz {after} por morador";
            Cities.Note(em, post, text);
            return true;
        }

        // ------------------------------------------------------------------ 4 · casa

        static bool House(EntityManager em, Entity post, Entity place, SettlementMap map, List<Entity> residents, double now, bool spare)
        {
            int beds = Cities.Beds(em, place, map);
            int need = residents.Count + (spare ? 1 : 0);
            if (beds >= need) return false;
            City c = Cities.Get(em, post);
            foreach (Entity lot in Cities.Lots(em, place))
            {
                if (!Cities.Free(em, lot, now) || Cities.IsWorkshopLot(em, lot)) continue; // H3-3: o lote de oficina não vira casa
                if (!Cities.PlanHouse(em, lot, out _)) continue;
                c = Cities.Get(em, post);
                c.NoLot = false;
                Cities.Put(em, post, c);
                string bp = em.GetComponentData<CityLot>(lot).Blueprint.ToString();
                Cities.Note(em, post, spare ? $"Crescer: casa a mais no lote (“{bp}”)" : $"Planejou uma casa no lote (“{bp}”)");
                return true;
            }
            c = Cities.Get(em, post);
            c.NoLot = true;
            Cities.Put(em, post, c);
            return false;
        }

        // ------------------------------------------------------------------ 4b · oficina (H3-3, Conselho de Fronteira)

        /// <summary>
        /// Prefeitos fortes: com um ofício com gente e sem oficina na cidade (nem planejada), o
        /// prefeito planeja a oficina dele num lote de oficina livre. Com outro governo, nunca.
        /// </summary>
        static bool Workshop(EntityManager em, Entity post, Entity place, SettlementMap map, List<Entity> residents, double now)
        {
            if (Governance.Kind(em) != TownGovernment.FrontierCouncil) return false;
            List<PartKind> built = Cities.Stations(em, place, map);
            List<PartKind> planned = Cities.PlannedStations(em, place);
            PartKind wanted = default;
            Profession trade = Profession.Worker;
            foreach (Entity v in residents)
            {
                Villager who = em.GetComponentData<Villager>(v);
                if (who.Profession == Profession.Worker || who.Retired || !Cities.StationOf(who.Profession, out PartKind station)) continue;
                if (built.Contains(station) || planned.Contains(station)) continue;
                wanted = station;
                trade = who.Profession;
                break;
            }
            if (trade == Profession.Worker) return false;
            foreach (Entity lot in Cities.Lots(em, place))
            {
                if (!Cities.IsWorkshopLot(em, lot) || !Cities.Free(em, lot, now)) continue;
                if (!Cities.PlanLot(em, lot, wanted, out _)) continue;
                string bp = em.GetComponentData<CityLot>(lot).Blueprint.ToString();
                Cities.Note(em, post, $"Planejou a oficina de {Professions.Name(trade)} no lote (“{bp}”)");
                return true;
            }
            return false;
        }

        // ------------------------------------------------------------------ 5 · ferramenta

        /// <summary>A ferramenta que falta para um ofício em uso: o pedido de ofício de um morador sem a
        /// ferramenta no estoque, ou o ofício que a diretriz quer dar a quem chega.</summary>
        static bool MissingTool(EntityManager em, Entity post, Entity place, SettlementMap map, List<Entity> residents, out Item tool)
        {
            tool = default;
            foreach (Entity v in residents)
                if (Pending(em, v, out Profession w) && Professions.Tool(w, out Item t) && ToolsFree(em, place, residents, t) < 0) { tool = t; return true; }
            if (Newcomer(em, post, residents) == Entity.Null) return false;
            Profession want = Wanted(em, post, place, map, residents);
            if (want == Profession.Worker || !Professions.Tool(want, out Item need) || ToolsFree(em, place, residents, need) > 0) return false;
            tool = need;
            return true;
        }

        static bool Tool(EntityManager em, Entity post, Entity place, SettlementMap map, List<Entity> residents)
        {
            if (!MissingTool(em, post, place, map, residents, out Item tool)) return false;
            int recipe = Recipes.Making(tool);
            if (recipe >= 0 && Cities.Stations(em, place, map).Contains(Recipes.All[recipe].Station))
            {
                if (OrderPending(em, place, recipe)) return false;
                ProductionApi.AddOrder(em, recipe, OrderMode.Once, 1, settlement: place);
                Cities.Note(em, post, $"Encomendou {ItemCatalog.Name(tool).ToLowerInvariant()} na oficina");
                return true;
            }
            OutpostRule rule = Outposts.RuleFor(em, post, tool);
            if (rule.Keep >= 1) return false;
            Outposts.SetRule(em, post, tool, 1, rule.NoBring);
            Cities.Note(em, post, $"Pediu {ItemCatalog.Name(tool).ToLowerInvariant()} pela carroça");
            return true;
        }

        // ------------------------------------------------------------------ 6 · a diretriz

        static bool Directive(EntityManager em, Entity post, Entity place, SettlementMap map, List<Entity> residents, double now)
        {
            City c = Cities.Get(em, post);
            switch (c.Directive)
            {
                case CityDirective.Grow:
                    return residents.Count < CityRules.MostResidents && House(em, post, place, map, residents, now, spare: true);
                case CityDirective.Produce:
                {
                    if (c.Product < 0 || c.Product >= Recipes.All.Length) return false;
                    RecipeDef r = Recipes.All[c.Product];
                    if (!Cities.Stations(em, place, map).Contains(r.Station) || OrderPending(em, place, c.Product)) return false;
                    ProductionApi.AddOrder(em, c.Product, OrderMode.Once, 1, settlement: place);
                    Cities.Note(em, post, $"Produzir: {r.Name.ToLowerInvariant()} na fila");
                    return true;
                }
                case CityDirective.Defend:
                {
                    Militia.Tally t = Militia.Count(em, place);
                    ColonyStock stock = Settlements.Stock(em, place);
                    int spears = t.Spears + stock.Get(Item.MilitiaSpear), slings = t.Slings + stock.Get(Item.Sling);
                    int weapons = spears + slings + t.Armed;
                    if (weapons >= t.Marked) return false;
                    List<PartKind> stations = Cities.Stations(em, place, map);
                    Item first = spears <= slings ? Item.MilitiaSpear : Item.Sling;
                    foreach (Item item in new[] { first, first == Item.MilitiaSpear ? Item.Sling : Item.MilitiaSpear })
                    {
                        int recipe = Recipes.Making(item);
                        if (recipe < 0 || !stations.Contains(Recipes.All[recipe].Station) || OrderPending(em, place, recipe)) continue;
                        ProductionApi.AddOrder(em, recipe, OrderMode.Once, 1, settlement: place);
                        Cities.Note(em, post, $"Defender: {ItemCatalog.Name(item).ToLowerInvariant()} na fila");
                        return true;
                    }
                    return false;
                }
                default:
                    return false;
            }
        }
    }
}
