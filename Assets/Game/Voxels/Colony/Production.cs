using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;

namespace Hearth.Village
{
    /// <summary>One recipe: who makes it, where, from what, and how long it takes by hand. Vem da ficha
    /// (StreamingAssets/Fichas/receitas, <see cref="RecipeSheets"/>).</summary>
    public struct RecipeDef
    {
        /// <summary>O id da ficha: a identidade da receita, que o save guarda.</summary>
        public string Id;
        public string Name;
        public Profession Profession;
        /// <summary>The station it is made at; a machine (the millstone) works faster with power.</summary>
        public PartKind Station;
        public Item In1;
        public int N1;
        public Item In2;
        public int N2;
        public Item Out;
        public int OutCount;
        public float Seconds;
        /// <summary>O nível (TradeLevels) que o artesão precisa: 0 qualquer, 1 Praticante, 2 Experiente.</summary>
        public int MinLevel;
        /// <summary>Forged (Smithing): made at the anvil with a forge near it, the metal heated in
        /// the forge, shaped on the anvil and quenched in the forge's water.</summary>
        public bool Forged;
        /// <summary>H4-2: uma poção, que gasta 1 frasco por dose (e o Experiente tira 1 dose a mais).</summary>
        public bool Alchemy;
        /// <summary>O que falta para ela aparecer na vila (nenhum: sempre aparece).</summary>
        public RecipeLock[] Locks;
    }

    public static class Recipes
    {
        /// <summary>Is this part a station some recipe is made at (workbench, oven, millstone…)?</summary>
        public static Entity StationFor(EntityManager em, PartKind kind, int owner)
        {
            using var q = em.CreateEntityQuery(typeof(MechanicalPart));
            using var parts = q.ToEntityArray(Allocator.Temp);
            Entity shared = Entity.Null;
            foreach (var e in parts)
            {
                var part = em.GetComponentData<MechanicalPart>(e);
                if (part.Kind != kind || !MechanicsSystem.IsBuilt(em, e)) continue;
                if (owner > 0 && part.OwnerId == owner) return e;
                if (part.OwnerId == 0) shared = e;
            }
            return shared;
        }

        public static void AssignStation(EntityManager em, Entity station, int id)
        {
            if (!em.HasComponent<MechanicalPart>(station)) return;
            var part = em.GetComponentData<MechanicalPart>(station);
            if (!IsStation(part.Kind)) return;
            using var q = em.CreateEntityQuery(typeof(MechanicalPart));
            using var all = q.ToEntityArray(Allocator.Temp);
            if (id > 0)
                foreach (var e in all)
                {
                    var other = em.GetComponentData<MechanicalPart>(e);
                    if (other.Kind != part.Kind || other.OwnerId != id) continue;
                    other.OwnerId = 0;
                    em.SetComponentData(e, other);
                }
            part.OwnerId = id;
            em.SetComponentData(station, part);
        }

        public static bool IsStation(PartKind kind)
        {
            foreach (RecipeDef r in All)
                if (r.Station == kind) return true;
            return false;
        }

        /// <summary>Every recipe, in list order. O número de uma receita vale enquanto o jogo está aberto (os
        /// pedidos o usam); o que se guarda é o id. Costs follow Stonehearth's: logs are used whole
        /// (there are no planks), and most things take one to three of something.</summary>
        public static RecipeDef[] All => RecipeSheets.All;

        /// <summary>O número de uma receita pelo id da ficha, ou -1.</summary>
        public static int IndexOf(string id)
        {
            RecipeDef[] all = All;
            for (int i = 0; i < all.Length; i++) if (all[i].Id == id) return i;
            return -1;
        }

        /// <summary>H4-2: as doses que um lote rende a quem o faz (do nível Experiente em diante, uma a mais).</summary>
        public static int Doses(in RecipeDef r, int experience) =>
            r.OutCount + (r.Alchemy && Professions.Level(experience) >= AlchemyRules.BonusDoseLevel ? 1 : 0);

        /// <summary>H4-2: os frascos que um lote gasta (um por dose).</summary>
        public static int Flasks(in RecipeDef r, int experience) => r.Alchemy ? Doses(r, experience) : 0;

        /// <summary>Is a recipe made in this village (an origin's own recipe only in that origin's; the ones
        /// something has to teach or open, only after it)?</summary>
        public static bool ForVillage(EntityManager em, int recipe)
        {
            foreach (RecipeLock key in All[recipe].Locks) if (!RecipeLocks.Open(em, key)) return false;
            return true;
        }

        static string LevelWord(int level) => TradeLevels.Name(level);

        /// <summary>What stops a recipe being made in the village now, said plainly ("precisa de uma
        /// bigorna", "precisa de um ferreiro praticante"); null when nothing does.</summary>
        public static string Missing(EntityManager em, int recipe)
        {
            RecipeDef r = All[recipe];
            foreach (RecipeLock key in r.Locks) if (!RecipeLocks.Open(em, key)) return RecipeLocks.Why(key);
            bool any = false, skilled = false;
            using (var q = em.CreateEntityQuery(typeof(Villager)))
            using (var all = q.ToComponentDataArray<Villager>(Allocator.Temp))
                foreach (Villager v in all)
                {
                    if (v.IsTrader || v.Retired || v.Profession != r.Profession) continue;
                    any = true;
                    skilled |= Professions.Level(v.Experience) >= r.MinLevel;
                }
            string who = Professions.Name(r.Profession).ToLowerInvariant();
            if (!any) return $"precisa de um {who}";
            if (!skilled) return $"precisa de um {who} {LevelWord(r.MinLevel)}";
            bool station = false;
            using (var q = em.CreateEntityQuery(typeof(MechanicalPart)))
            using (var parts = q.ToEntityArray(Allocator.Temp))
                foreach (Entity p in parts)
                    station |= em.GetComponentData<MechanicalPart>(p).Kind == r.Station && MechanicsSystem.IsBuilt(em, p);
            if (!station) return $"precisa de {Article(r.Station)} {PartCatalog.Name(r.Station)}";
            if (r.Forged && !AnvilWithForge(em)) return "precisa de uma forja perto da bigorna";
            if (r.Station == PartKind.AlchemyBench && !Alchemy.AnyBenchRoofed(em)) return AlchemyRules.NoRoof;
            if (r.Alchemy && Colony.Stock(em).Get(Item.Flask) < r.OutCount) return AlchemyRules.NoFlask;
            return null;
        }

        /// <summary>Is there a built anvil with a forge near enough to it (Smithing)?</summary>
        public static bool AnvilWithForge(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(MechanicalPart));
            using var parts = q.ToEntityArray(Allocator.Temp);
            foreach (Entity p in parts)
                if (em.GetComponentData<MechanicalPart>(p).Kind == PartKind.Anvil && MechanicsSystem.IsBuilt(em, p)
                    && Smithing.ForgeNear(em, p) != Entity.Null) return true;
            return false;
        }

        static string Article(PartKind kind) => PartCatalog.Name(kind).Split(' ')[0].EndsWith("a") ? "uma" : "um";

        /// <summary>A receita é da oficina aberta: do ofício e da estação escolhidos (null: qualquer).
        /// É o filtro da janela da oficina, das receitas e dos pedidos.</summary>
        public static bool InWorkshop(in RecipeDef r, Profession? trade, PartKind? station) =>
            (!trade.HasValue || r.Profession == trade.Value) && (!station.HasValue || r.Station == station.Value);

        /// <summary>The first recipe that makes an item (for automatic sub-orders), or -1.</summary>
        public static int Making(Item item)
        {
            for (int i = 0; i < All.Length; i++)
                if (All[i].Out == item) return i;
            return -1;
        }
    }

    public enum OrderMode : byte
    {
        /// <summary>Make Amount, then the order is done.</summary>
        Once,
        /// <summary>Make one batch after another, forever.</summary>
        Repeat,
        /// <summary>Keep at least Amount of the output in stock.</summary>
        KeepStock,
    }

    /// <summary>A production order from the colony's central panel.</summary>
    public struct ProductionOrder : IComponentData
    {
        public int Recipe;
        public OrderMode Mode;
        public int Amount;
        public int Made;
        /// <summary>Batches assigned to villagers' queues and not finished yet.</summary>
        public int Assigned;
        public bool Finished;
        /// <summary>Created to supply another order's missing input.</summary>
        public bool Automatic;
        /// <summary>Put on hold by the player: no new batches, queued ones wait in place.</summary>
        public bool Paused;
        /// <summary>Its place in the order list (lower first); the player moves orders up and down.</summary>
        public int Sequence;
        /// <summary>Wanted now (the notebook's temporary priority): its batches go to the front
        /// of a qualified worker's queue, ahead of repeating work, which carries on afterwards.</summary>
        public bool Urgent;
        public FixedString64Bytes Blocked;
        /// <summary>The settlement whose workers, stations and stock it uses (BASE-3); null: the village.</summary>
        public Entity Settlement;
        /// <summary>Ofícios: o artesão a quem o pedido está reservado (Villager.Id; 0: Automático) e o
        /// nome dele, para dizer o motivo mesmo depois que ele se for (OrderArtisans).</summary>
        public int ArtisanId;
        public FixedString32Bytes ArtisanName;
        /// <summary>O aviso de "parado: o escolhido não pode" já foi ao diário.</summary>
        public bool ArtisanWarned;

        public bool Wants(in ColonyStock stock)
        {
            if (Finished || Paused) return false;
            RecipeDef r = Recipes.All[Recipe];
            return Mode switch
            {
                OrderMode.Once => Made + Assigned < Amount,
                OrderMode.Repeat => Assigned == 0,
                _ => stock.Get(r.Out) + Assigned * r.OutCount < Amount,
            };
        }
    }

    public static class ProductionApi
    {
        /// <summary>The orders in list order: urgent ones first, then by Sequence.</summary>
        public static System.Collections.Generic.List<Entity> InOrder(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(ProductionOrder));
            using var all = q.ToEntityArray(Allocator.Temp);
            var list = new System.Collections.Generic.List<Entity>(all.Length);
            foreach (Entity e in all) list.Add(e);
            list.Sort((a, b) =>
            {
                ProductionOrder x = em.GetComponentData<ProductionOrder>(a), y = em.GetComponentData<ProductionOrder>(b);
                if (x.Urgent != y.Urgent) return x.Urgent ? -1 : 1;
                return x.Sequence.CompareTo(y.Sequence);
            });
            return list;
        }

        /// <summary>Move an order up (-1) or down (+1) the list, or to the top (int.MinValue).</summary>
        public static void Move(EntityManager em, Entity order, int step)
        {
            if (!em.Exists(order)) return;
            var list = InOrder(em);
            int i = list.IndexOf(order);
            if (i < 0) return;
            ProductionOrder o = em.GetComponentData<ProductionOrder>(order);
            if (step == int.MinValue)
            {
                int first = int.MaxValue;
                foreach (Entity e in list) first = System.Math.Min(first, em.GetComponentData<ProductionOrder>(e).Sequence);
                o.Sequence = first - 1;
                em.SetComponentData(order, o);
                return;
            }
            int j = i + step;
            if (j < 0 || j >= list.Count) return;
            ProductionOrder other = em.GetComponentData<ProductionOrder>(list[j]);
            (o.Sequence, other.Sequence) = (other.Sequence, o.Sequence);
            if (o.Sequence == other.Sequence) o.Sequence += step;
            em.SetComponentData(order, o);
            em.SetComponentData(list[j], other);
        }

        /// <summary>Põe um pedido logo antes (ou depois) de outro da lista: é o arrastar da fila. Os
        /// urgentes continuam na frente dos outros.</summary>
        public static void Place(EntityManager em, Entity order, Entity other, bool after)
        {
            if (order == other || !em.Exists(order) || !em.Exists(other)) return;
            var list = InOrder(em);
            if (!list.Remove(order)) return;
            int at = list.IndexOf(other);
            if (at < 0) return;
            list.Insert(after ? at + 1 : at, order);
            for (int i = 0; i < list.Count; i++)
            {
                ProductionOrder o = em.GetComponentData<ProductionOrder>(list[i]);
                o.Sequence = i + 1;
                em.SetComponentData(list[i], o);
            }
        }

        /// <summary>A menor quantidade que um pedido aceita: o que já saiu e o que está sendo feito
        /// (pelo menos mais um lote, senão ele não teria como acabar).</summary>
        public static int LeastAmount(in ProductionOrder o) =>
            o.Mode == OrderMode.Once ? System.Math.Max(1, o.Made + System.Math.Max(1, o.Assigned)) : 1;

        /// <summary>Muda a quantidade de um pedido em andamento (lotes, ou unidades a manter no estoque).</summary>
        public static void SetAmount(EntityManager em, Entity order, int amount)
        {
            if (!em.Exists(order)) return;
            ProductionOrder o = em.GetComponentData<ProductionOrder>(order);
            if (o.Finished || o.Mode == OrderMode.Repeat) return;
            int least = LeastAmount(o);
            o.Amount = System.Math.Max(least, System.Math.Min(System.Math.Max(99, least), amount));
            em.SetComponentData(order, o);
        }

        /// <summary>Mark an order urgent (or not). Being urgent never replaces the trade, tool or
        /// station it needs: without them it stays blocked, saying what is missing.</summary>
        public static void SetUrgent(EntityManager em, Entity order, bool urgent)
        {
            if (!em.Exists(order)) return;
            ProductionOrder o = em.GetComponentData<ProductionOrder>(order);
            o.Urgent = urgent;
            if (urgent) em.World.GetExistingSystemManaged<VillagerSystem>()?.RequestRecheck();
            em.SetComponentData(order, o);
        }

        /// <summary>Hold an order or let it go on. Batches already queued keep their place.</summary>
        public static void SetPaused(EntityManager em, Entity order, bool paused)
        {
            if (!em.Exists(order)) return;
            ProductionOrder o = em.GetComponentData<ProductionOrder>(order);
            o.Paused = paused;
            em.SetComponentData(order, o);
        }

        /// <summary>Move a job in a villager's queue (the first is done first). Returns false if
        /// either place is out of the queue.</summary>
        public static bool MoveInQueue(DynamicBuffer<QueuedCraft> queue, int from, int to)
        {
            if (from < 0 || from >= queue.Length || to < 0 || to >= queue.Length) return false;
            if (from == to) return true;
            QueuedCraft job = queue[from];
            queue.RemoveAt(from);
            queue.Insert(to, job);
            return true;
        }

        public static bool ToolOnOrder(EntityManager em, int recipe)
        {
            using var q = em.CreateEntityQuery(typeof(ProductionOrder));
            using var orders = q.ToComponentDataArray<ProductionOrder>(Allocator.Temp);
            foreach (var order in orders)
                if (order.Recipe == recipe && !order.Paused &&
                    (order.Mode != OrderMode.Once || order.Made < order.Amount)) return true;
            return false;
        }

        public static bool RequestTool(EntityManager em, Profession trade)
        {
            if (!Professions.Tool(trade, out Item tool) || Colony.Stock(em).Get(tool) > 0) return false;
            int recipe = Recipes.Making(tool);
            if (recipe < 0 || ToolOnOrder(em, recipe)) return false;
            AddOrder(em, recipe, OrderMode.Once, 1);
            return true;
        }

        public static Entity AddOrder(EntityManager em, int recipe, OrderMode mode, int amount, bool automatic = false, Entity settlement = default)
        {
            int last = 0;
            using (var q = em.CreateEntityQuery(typeof(ProductionOrder)))
            using (var all = q.ToComponentDataArray<ProductionOrder>(Allocator.Temp))
                foreach (ProductionOrder o in all) last = System.Math.Max(last, o.Sequence);
            Entity e = em.CreateEntity(typeof(ProductionOrder));
            em.SetName(e, "Order " + Recipes.All[recipe].Name);
            em.SetComponentData(e, new ProductionOrder { Recipe = recipe, Mode = mode, Amount = amount, Automatic = automatic, Sequence = last + 1, Settlement = settlement });
            return e;
        }
    }
}
