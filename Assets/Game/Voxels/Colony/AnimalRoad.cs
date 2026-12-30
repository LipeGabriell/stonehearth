using System;
using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Onde está um animal comprado que ainda não entrou no rebanho. Valores salvos.</summary>
    public enum DeliveryStage : byte
    {
        /// <summary>Com o mascate, a pé pelo vale (With: ele).</summary>
        Peddler = 0,
        /// <summary>Com a carroça que o foi buscar (With: ela).</summary>
        Cart = 1,
        /// <summary>Amarrado onde chegou, esperando quem o leve a um cercado.</summary>
        Tied = 2,
        /// <summary>Na corda de um aldeão, a caminho do cercado (With: ele).</summary>
        Led = 3,
    }

    /// <summary>Num animal comprado, até entrar num cercado. Enquanto o tem, ele não é de cercado nenhum (Animal.Pen nulo).</summary>
    public struct AnimalDelivery : IComponentData
    {
        public DeliveryStage Stage;
        public Entity With;
        /// <summary>O lugar dele em volta de quem o leva.</summary>
        public byte Slot;
    }

    /// <summary>Em quem leva animais (o mascate ou um aldeão): o passo que eles deixam.</summary>
    public struct LeadingAnimals : IComponentData { public float Pace; }

    /// <summary>Num orc do bando de estrada que leva um animal: o Suprimento que ele vale no acampamento.</summary>
    public struct StolenAnimal : IComponentData
    {
        public float Supply;

        /// <summary>O que este orc entrega ao chegar (o boi da carroça vale pela ficha do gado).</summary>
        public static float SupplyOf(EntityManager em, Entity orc)
        {
            if (!em.HasComponent<StolenAnimal>(orc)) return AnimalSheets.Of(AnimalKind.Cattle).StolenSupply;
            float supply = em.GetComponentData<StolenAnimal>(orc).Supply;
            em.RemoveComponent<StolenAnimal>(orc);
            return supply;
        }
    }

    /// <summary>
    /// O animal comprado, da vila que o vendeu até o cercado (EXTRA-7): anda com o mascate ou com a carroça, fica
    /// amarrado onde chega, e o pastor ou um carregador o leva na corda. Só então entra no rebanho.
    /// </summary>
    public static class AnimalRoad
    {
        /// <summary>Uma vaga em volta de quem leva; a gaiola vai às costas ou na carroça.</summary>
        static readonly float3[] s_beside = { new float3(-1.2f, 0f, 0f), new float3(1.2f, 0f, 0f), new float3(-1.2f, 0f, -1.4f), new float3(1.2f, 0f, -1.4f) };
        /// <summary>Mais longe que isto de quem o leva (que saltou pela estrada), o animal aparece ao lado.</summary>
        const float Leash = 8f;
        /// <summary>Galinhas da mesma gaiola: amarradas a até tanto uma da outra, vão juntas ao galinheiro.</summary>
        const float SameCage = 3f;

        /// <summary>Um animal comprado, adulto.</summary>
        public static Entity Make(EntityManager em, AnimalKind kind, bool female, byte coat, float3 at, AnimalDelivery delivery)
        {
            Entity e = em.CreateEntity(typeof(Animal), typeof(AnimalDelivery));
            em.SetName(e, kind.ToString());
            em.SetComponentData(e, new Animal { Kind = kind, Female = female, Coat = coat, Health = AnimalSheets.Of(kind).Health, Position = at, Target = at, Fed = true });
            em.SetComponentData(e, delivery);
            return e;
        }

        static List<Entity> All(EntityManager em)
        {
            var list = new List<Entity>();
            using var q = em.CreateEntityQuery(typeof(Animal), typeof(AnimalDelivery));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all) list.Add(e);
            return list;
        }

        /// <summary>Os animais que andam com uma carroça.</summary>
        public static List<Entity> WithCart(EntityManager em, Entity cart)
        {
            List<Entity> list = All(em);
            list.RemoveAll(e => { AnimalDelivery d = em.GetComponentData<AnimalDelivery>(e); return d.Stage != DeliveryStage.Cart || d.With != cart; });
            return list;
        }

        /// <summary>O assentamento para onde o animal vai: o da carroça, o de onde está amarrado, ou a vila.</summary>
        public static Entity HomeOf(EntityManager em, Entity animal)
        {
            AnimalDelivery d = em.GetComponentData<AnimalDelivery>(animal);
            if (d.Stage == DeliveryStage.Peddler) return Settlements.Village(em);
            if (d.Stage == DeliveryStage.Cart && em.Exists(d.With) && em.HasComponent<CartFetch>(d.With)) return em.GetComponentData<CartFetch>(d.With).Home;
            return Settlements.Of(em, em.GetComponentData<Animal>(animal).Position);
        }

        // ------------------------------------------------------------------ andar

        /// <summary>Um quadro de um animal comprado (Pens.Wander o chama no lugar de vagar no cercado).</summary>
        public static void Step(EntityManager em, Entity e, ref Animal a, float dt)
        {
            AnimalDelivery d = em.GetComponentData<AnimalDelivery>(e);
            if (d.Stage != DeliveryStage.Tied && !StillWith(em, e, d))
            {
                Tie(em, e, ref a);
                return;
            }
            if (d.Stage == DeliveryStage.Tied) { a.Target = a.Position; return; }
            float3 lead;
            float heading;
            Entity who = d.Stage == DeliveryStage.Cart ? DriverOf(em, d.With) : d.With;
            if (who != Entity.Null)
            {
                VillagerBody body = em.GetComponentData<VillagerBody>(who);
                lead = body.Position;
                heading = body.Heading;
            }
            else
            {
                lead = VillagerBody.Centre(em.GetComponentData<Cart>(d.With).Cell); // parada no caminho: ficam com ela
                heading = a.Heading;
            }
            if (AnimalSheets.Of(a.Kind).Caged)
            {
                // PROVISÓRIO: sem o modelo da gaiola, a galinha vai em pé às costas de quem leva, ou em cima da carroça.
                a.Position = lead + new float3(0.25f * (d.Slot % 4) - 0.4f, d.Stage == DeliveryStage.Cart ? 1.2f : 2.2f, 0f);
                a.Target = a.Position;
                a.Heading = heading;
                return;
            }
            a.Target = lead + s_beside[d.Slot % s_beside.Length];
            float3 way = a.Target - a.Position;
            way.y = 0f;
            float dist = math.length(way);
            if (dist > Leash) { a.Position = a.Target; a.Heading = heading; return; }
            if (dist > 0.05f)
            {
                a.Position += way / dist * math.min(dist, Pens.LedSpeed * dt);
                a.Heading = math.atan2(way.x, way.z);
            }
            a.Position.y = lead.y;
        }

        /// <summary>Quem o leva ainda o leva: o mascate que não chegou, a carroça em viagem, o aldeão nesta tarefa.</summary>
        static bool StillWith(EntityManager em, Entity animal, in AnimalDelivery d)
        {
            if (!em.Exists(d.With)) return false;
            switch (d.Stage)
            {
                case DeliveryStage.Peddler:
                    if (!em.HasComponent<TraderVisit>(d.With) || em.HasComponent<KnockedOut>(d.With)) return false;
                    TraderVisit visit = em.GetComponentData<TraderVisit>(d.With);
                    return !visit.Arrived && !visit.Leaving;
                case DeliveryStage.Cart:
                    return em.HasComponent<Cart>(d.With) && em.HasComponent<CartFetch>(d.With);
                default:
                    if (!em.HasComponent<VillagerTask>(d.With) || em.HasComponent<KnockedOut>(d.With) || em.HasComponent<Captive>(d.With)) return false;
                    return em.GetComponentData<VillagerTask>(d.With).Kind == TaskKind.LeadAnimal && em.HasComponent<LeadingAnimals>(d.With);
            }
        }

        static Entity DriverOf(EntityManager em, Entity cart)
        {
            Entity g = em.GetComponentData<Cart>(cart).Group;
            if (g == Entity.Null || !em.Exists(g) || !em.HasComponent<TravelCart>(g)) return Entity.Null;
            Entity driver = em.GetComponentData<TravelCart>(g).Driver;
            return driver != Entity.Null && em.Exists(driver) && em.HasComponent<VillagerBody>(driver) ? driver : Entity.Null;
        }

        /// <summary>Amarrado ali mesmo.</summary>
        static void Tie(EntityManager em, Entity e, ref Animal a)
        {
            AnimalDelivery d = em.GetComponentData<AnimalDelivery>(e);
            Entity with = d.With;
            // Quem vinha às costas ou em cima da carroça desce ao chão de quem o trazia.
            if (AnimalSheets.Of(a.Kind).Caged) a.Position.y -= d.Stage == DeliveryStage.Cart ? 1.2f : d.Stage == DeliveryStage.Tied ? 0f : 2.2f;
            a.Target = a.Position;
            em.SetComponentData(e, new AnimalDelivery { Stage = DeliveryStage.Tied, Slot = d.Slot });
            if (with != Entity.Null && em.Exists(with) && em.HasComponent<LeadingAnimals>(with)) em.RemoveComponent<LeadingAnimals>(with);
        }

        // ------------------------------------------------------------------ na carroça

        /// <summary>O passo do grupo por causa dos animais: 0,9 com gado, metade sem comida.</summary>
        public static void SetPace(EntityManager em, Entity cart)
        {
            if (!em.HasComponent<CartFetch>(cart)) return;
            CartFetch f = em.GetComponentData<CartFetch>(cart);
            f.Pace = 1f;
            List<Entity> herd = WithCart(em, cart);
            foreach (Entity e in herd) f.Pace = math.min(f.Pace, AnimalSheets.Of(em.GetComponentData<Animal>(e).Kind).LedPace);
            if (herd.Count > 0 && f.Hungry) f.Pace *= AnimalTradeRules.UnfedPace;
            em.SetComponentData(cart, f);
        }

        public static float CartPace(EntityManager em, Entity cart) => em.HasComponent<CartFetch>(cart) ? em.GetComponentData<CartFetch>(cart).Pace : 1f;

        /// <summary>A carroça voltou, ou nem saiu: os animais ficam amarrados ali, e ela não busca mais nada.</summary>
        public static void CartHome(EntityManager em, Entity cart, int3 cell)
        {
            if (!em.HasComponent<CartFetch>(cart)) return;
            int i = 0;
            foreach (Entity e in WithCart(em, cart))
            {
                Animal a = em.GetComponentData<Animal>(e);
                a.Position = a.Target = VillagerBody.Centre(cell) + s_beside[i++ % s_beside.Length];
                em.SetComponentData(e, a);
                em.SetComponentData(e, new AnimalDelivery { Stage = DeliveryStage.Tied });
            }
            AnimalTrade.Forget(em, cart);
        }

        /// <summary>Uma vez por dia na estrada: pastam onde há capim; sem ele, comem da carga; sem nada, o grupo anda na metade.</summary>
        public static void Feed(EntityManager em, Entity cart, int day)
        {
            CartFetch f = em.GetComponentData<CartFetch>(cart);
            Cart c = em.GetComponentData<Cart>(cart);
            if (day <= f.FedDay || c.Group == Entity.Null || !em.Exists(c.Group)) return;
            List<Entity> herd = WithCart(em, cart);
            if (herd.Count == 0) return;
            TravelSystem travel = em.World.GetExistingSystemManaged<TravelSystem>();
            ushort ground = travel != null ? travel.BlockAt(c.Cell - new int3(0, 1, 0)) : BlockIds.Air;
            bool grass = ground is BlockIds.Grass or BlockIds.GrassDark or BlockIds.ColdGrass or BlockIds.Moss;
            int grain = 0;
            foreach (Entity e in herd)
            {
                AnimalKind kind = em.GetComponentData<Animal>(e).Kind;
                if (!grass || HerdRules.GrazeCells(kind) == 0) grain += HerdRules.GrainPerDay(kind);
            }
            f.Hungry = grain > 0 && Carts.Take(em, cart, Item.Grain, grain) < grain;
            f.FedDay = day;
            em.SetComponentData(cart, f);
            SetPace(em, cart);
        }

        // ------------------------------------------------------------------ ao cercado

        /// <summary>O cercado da espécie com vaga mais perto do animal, no assentamento dele (contando os que já vão na corda para lá).</summary>
        public static Entity PenFor(EntityManager em, Entity animal)
        {
            Animal a = em.GetComponentData<Animal>(animal);
            Entity home = Settlements.Of(em, a.Position), best = Entity.Null;
            float least = float.MaxValue;
            int led = 0;
            AnimalDelivery self = em.GetComponentData<AnimalDelivery>(animal);
            Entity mine = self.Stage == DeliveryStage.Led ? self.With : Entity.Null;
            foreach (Entity e in All(em))
                {
                AnimalDelivery d = em.GetComponentData<AnimalDelivery>(e);
                if (d.Stage == DeliveryStage.Led && d.With != mine && em.GetComponentData<Animal>(e).Kind == a.Kind) led++;
            }
            using var q = em.CreateEntityQuery(typeof(Pen));
            using var pens = q.ToEntityArray(Allocator.Temp);
            foreach (Entity pen in pens)
            {
                Pen p = em.GetComponentData<Pen>(pen);
                if (p.Kind != a.Kind || Settlements.Of(em, p.Centre) != home) continue;
                float room = p.Cap - HerdCount.Of(em, pen).Load;
                if (room < 1f) continue;
                if (led >= room) { led -= (int)room; continue; }
                float far = math.distancesq(p.Centre, a.Position);
                if (far >= least) continue;
                least = far;
                best = pen;
            }
            return best;
        }

        /// <summary>Os que vão na mesma viagem: só ele, ou as galinhas da mesma gaiola.</summary>
        public static List<Entity> Together(EntityManager em, Entity animal)
        {
            var list = new List<Entity> { animal };
            Animal a = em.GetComponentData<Animal>(animal);
            int cage = AnimalSheets.Of(a.Kind).PerCage;
            if (cage <= 1) return list;
            foreach (Entity e in All(em))
            {
                if (list.Count >= cage) break;
                if (e == animal || em.GetComponentData<AnimalDelivery>(e).Stage != DeliveryStage.Tied) continue;
                Animal b = em.GetComponentData<Animal>(e);
                if (b.Kind == a.Kind && math.distance(b.Position, a.Position) <= SameCage) list.Add(e);
            }
            return list;
        }

        /// <summary>A corda posta: o aldeão o leva.</summary>
        public static void Lead(EntityManager em, Entity animal, Entity villager)
        {
            float pace = 1f;
            byte slot = 0;
            foreach (Entity e in Together(em, animal))
            {
                em.SetComponentData(e, new AnimalDelivery { Stage = DeliveryStage.Led, With = villager, Slot = slot++ });
                pace = math.min(pace, AnimalSheets.Of(em.GetComponentData<Animal>(e).Kind).LedPace);
            }
            var leading = new LeadingAnimals { Pace = pace };
            if (em.HasComponent<LeadingAnimals>(villager)) em.SetComponentData(villager, leading); else em.AddComponentData(villager, leading);
        }

        public static List<Entity> LedBy(EntityManager em, Entity villager)
        {
            List<Entity> list = All(em);
            list.RemoveAll(e => { AnimalDelivery d = em.GetComponentData<AnimalDelivery>(e); return d.Stage != DeliveryStage.Led || d.With != villager; });
            return list;
        }

        /// <summary>A corda tirada: os que cabem entram no rebanho (o resto fica amarrado ali).</summary>
        public static void Enter(EntityManager em, Entity villager, Entity pen)
        {
            Pen p = em.GetComponentData<Pen>(pen);
            var noun = default(AnimalNoun);
            int females = 0, males = 0;
            foreach (Entity e in LedBy(em, villager))
            {
                Animal a = em.GetComponentData<Animal>(e);
                if (HerdCount.Of(em, pen).Load + 1f > p.Cap) { Tie(em, e, ref a); em.SetComponentData(e, a); continue; }
                noun = AnimalSheets.Of(a.Kind).NounOf(a);
                if (a.Female) females++; else males++;
                a.Pen = pen;
                a.Position.y = p.Min.y;
                a.Target = p.Centre;
                a.Tend(em.GetComponentData<Villager>(villager).Id, HerdRules.FeedGain);
                em.SetComponentData(e, a);
                em.RemoveComponent<AnimalDelivery>(e);
            }
            if (em.HasComponent<LeadingAnimals>(villager)) em.RemoveComponent<LeadingAnimals>(villager);
            int n = females + males;
            if (n == 0) return;
            string name = AnimalSheets.Of(p.Kind).PenName.ToLowerInvariant();
            ColonyLog.Post(em, n == 1 ? $"{noun.AtStart} chegou ao {name}." : $"{AnimalSheets.Of(p.Kind).Noun.Count(n)} chegaram ao {name}.", MessageKind.Villager, p.Min, villager);
        }

        // ------------------------------------------------------------------ emboscada

        /// <summary>Um orc de mãos livres leva um animal da carroça ou da caravana daquele encontro (e o Suprimento dele).</summary>
        public static bool Steal(EntityManager em, Entity orc, float3 centre)
        {
            foreach (Entity e in All(em))
            {
                AnimalDelivery d = em.GetComponentData<AnimalDelivery>(e);
                if (d.Stage != DeliveryStage.Cart || !em.Exists(d.With)) continue;
                int3 cell = em.GetComponentData<Cart>(d.With).Cell;
                if (math.distance(VillagerBody.Centre(cell), centre) > TravelRules.QuietReach) continue;
                Animal a = em.GetComponentData<Animal>(e);
                AnimalSpecies s = AnimalSheets.Of(a.Kind);
                Carry(em, orc, s);
                em.DestroyEntity(e);
                SetPace(em, d.With);
                ColonyLog.Post(em, $"Os orcs levaram {s.NounOf(a).A} da carroça.", MessageKind.Danger, cell);
                return true;
            }
            using var q = em.CreateEntityQuery(typeof(NeighbourCaravan), typeof(TravelGroup), typeof(TravelStep));
            using var groups = q.ToEntityArray(Allocator.Temp);
            foreach (Entity g in groups)
            {
                Entity town = em.GetComponentData<NeighbourCaravan>(g).Town;
                DynamicBuffer<TravelStep> route = em.GetBuffer<TravelStep>(g, true);
                if (!em.Exists(town) || !em.HasBuffer<AnimalOrder>(town) || route.Length == 0) continue;
                int3 cell = route[math.clamp((int)em.GetComponentData<TravelGroup>(g).Progress, 0, route.Length - 1)].Cell;
                if (math.distance(VillagerBody.Centre(cell), centre) > TravelRules.QuietReach) continue;
                DynamicBuffer<AnimalOrder> orders = em.GetBuffer<AnimalOrder>(town);
                for (int i = 0; i < orders.Length; i++)
                {
                    if (!orders[i].Aboard) continue;
                    AnimalOrder o = orders[i];
                    orders.RemoveAt(i);
                    AnimalSpecies s = AnimalSheets.Of(o.Kind);
                    Carry(em, orc, s);
                    Entity colony = Colony.Ensure(em);
                    Treasury t = em.GetComponentData<Treasury>(colony);
                    t.Coins += o.Paid;
                    em.SetComponentData(colony, t);
                    ColonyLog.Post(em, $"Os orcs levaram {s.NounOf(o.Female, true).A} da caravana de {em.GetComponentData<Town>(town).Name}: {o.Paid} moedas de volta.", MessageKind.Danger, cell);
                    return true;
                }
            }
            return false;
        }

        static void Carry(EntityManager em, Entity orc, AnimalSpecies s)
        {
            var stolen = new StolenAnimal { Supply = s.StolenSupply };
            if (em.HasComponent<StolenAnimal>(orc)) em.SetComponentData(orc, stolen); else em.AddComponentData(orc, stolen);
        }

        // ------------------------------------------------------------------ save

        [Serializable]
        public sealed class Save
        {
            public int bought;
            public List<TownSave> towns = new List<TownSave>();
            public List<FetchSave> carts = new List<FetchSave>();
            public List<AnimalSave> animals = new List<AnimalSave>();
            public List<StolenSave> stolen = new List<StolenSave>();

            [Serializable] public sealed class TownSave { public string name; public List<OrderSave> orders = new List<OrderSave>(); public List<SoldSave> sold = new List<SoldSave>(); }
            [Serializable] public sealed class OrderSave { public int kind, coat, paid; public bool female, aboard; }
            [Serializable] public sealed class SoldSave { public int kind; public double backAt; }
            [Serializable] public sealed class FetchSave { public int cart, fedDay; public string town; public GameSave.V3 home; public bool delivers, hungry; public List<int> kinds = new List<int>(), counts = new List<int>(); }
            /// <summary>Um animal na estrada, amarrado ou na corda. O mascate e a tarefa do aldeão não vão no save: quem
            /// estava com eles volta amarrado onde estava, e alguém o leva.</summary>
            [Serializable] public sealed class AnimalSave { public int kind, coat, stage, cart, slot; public bool female; public float health, x, y, z; }
            [Serializable] public sealed class StolenSave { public int raider; public float supply; }
        }

        public static Save Capture(EntityManager em, List<Entity> raiders)
        {
            var dto = new Save();
            Entity colony = Colony.Ensure(em);
            if (em.HasComponent<AnimalTradeLog>(colony)) dto.bought = em.GetComponentData<AnimalTradeLog>(colony).Bought;
            using (var q = em.CreateEntityQuery(typeof(Town)))
            using (var towns = q.ToEntityArray(Allocator.Temp))
                foreach (Entity t in towns)
                {
                    var town = new Save.TownSave { name = em.GetComponentData<Town>(t).Name.ToString() };
                    if (em.HasBuffer<AnimalOrder>(t))
                        foreach (AnimalOrder o in em.GetBuffer<AnimalOrder>(t, true))
                            town.orders.Add(new Save.OrderSave { kind = (int)o.Kind, coat = o.Coat, paid = o.Paid, female = o.Female, aboard = o.Aboard });
                    if (em.HasBuffer<AnimalSold>(t))
                        foreach (AnimalSold s in em.GetBuffer<AnimalSold>(t, true)) town.sold.Add(new Save.SoldSave { kind = (int)s.Kind, backAt = s.BackAt });
                    if (town.orders.Count + town.sold.Count > 0) dto.towns.Add(town);
                }
            foreach (Entity cart in Carts.All(em))
            {
                if (!em.HasComponent<CartFetch>(cart)) continue;
                CartFetch f = em.GetComponentData<CartFetch>(cart);
                var c = new Save.FetchSave
                {
                    cart = em.GetComponentData<Cart>(cart).Id, fedDay = f.FedDay, delivers = f.Delivers, hungry = f.Hungry,
                    town = em.Exists(f.Town) ? em.GetComponentData<Town>(f.Town).Name.ToString() : "", home = new GameSave.V3(PlaceCell(em, f.Home)),
                };
                if (em.HasBuffer<CartWish>(cart)) foreach (CartWish w in em.GetBuffer<CartWish>(cart, true)) { c.kinds.Add((int)w.Kind); c.counts.Add(w.Count); }
                dto.carts.Add(c);
            }
            foreach (Entity e in All(em))
            {
                Animal a = em.GetComponentData<Animal>(e);
                AnimalDelivery d = em.GetComponentData<AnimalDelivery>(e);
                bool cart = d.Stage == DeliveryStage.Cart;
                if (!cart) Tie(em, a.Kind, d.Stage, ref a.Position);
                dto.animals.Add(new Save.AnimalSave
                {
                    kind = (int)a.Kind, coat = a.Coat, female = a.Female, health = a.Health, x = a.Position.x, y = a.Position.y, z = a.Position.z,
                    stage = (int)(cart ? DeliveryStage.Cart : DeliveryStage.Tied), cart = cart ? Carts.IdOf(em, d.With) : 0, slot = d.Slot,
                });
            }
            for (int i = 0; raiders != null && i < raiders.Count; i++)
                if (em.Exists(raiders[i]) && em.HasComponent<StolenAnimal>(raiders[i])) dto.stolen.Add(new Save.StolenSave { raider = i, supply = em.GetComponentData<StolenAnimal>(raiders[i]).Supply });
            return dto;
        }

        /// <summary>O chão de quem vinha às costas.</summary>
        static void Tie(EntityManager em, AnimalKind kind, DeliveryStage from, ref float3 at)
        {
            if (AnimalSheets.Of(kind).Caged && from != DeliveryStage.Tied) at.y -= 2.2f;
        }

        static int3 PlaceCell(EntityManager em, Entity settlement)
        {
            if (settlement != Entity.Null && em.Exists(settlement) && em.HasComponent<Outpost>(settlement)) return em.GetComponentData<Outpost>(settlement).Site;
            Entity colony = Colony.Ensure(em);
            return em.HasComponent<ColonyBanner>(colony) ? em.GetComponentData<ColonyBanner>(colony).Cell : default;
        }

        /// <summary>De volta, depois das vilas, dos postos, das carroças, dos grupos em viagem e dos orcs.</summary>
        public static void Restore(EntityManager em, Save dto, List<Entity> raiders)
        {
            using (var q = em.CreateEntityQuery(typeof(AnimalDelivery))) em.DestroyEntity(q);
            if (dto == null) return;
            Entity colony = Colony.Ensure(em);
            if (em.HasComponent<AnimalTradeLog>(colony)) em.SetComponentData(colony, new AnimalTradeLog { Bought = dto.bought });
            else em.AddComponentData(colony, new AnimalTradeLog { Bought = dto.bought });
            foreach (Save.TownSave t in dto.towns)
            {
                Entity town = TravelSystem.FindOwner(em, 1, t.name);
                if (town == Entity.Null) continue;
                DynamicBuffer<AnimalOrder> orders = em.HasBuffer<AnimalOrder>(town) ? em.GetBuffer<AnimalOrder>(town) : em.AddBuffer<AnimalOrder>(town);
                orders.Clear();
                foreach (Save.OrderSave o in t.orders) orders.Add(new AnimalOrder { Kind = (AnimalKind)o.kind, Coat = (byte)o.coat, Paid = o.paid, Female = o.female, Aboard = o.aboard });
                DynamicBuffer<AnimalSold> sold = em.HasBuffer<AnimalSold>(town) ? em.GetBuffer<AnimalSold>(town) : em.AddBuffer<AnimalSold>(town);
                sold.Clear();
                foreach (Save.SoldSave s in t.sold) sold.Add(new AnimalSold { Kind = (AnimalKind)s.kind, BackAt = s.backAt });
                AnimalTrade.SetCaravanPace(em, NeighbourCaravans.GroupOf(em, town), town);
            }
            foreach (Save.FetchSave c in dto.carts)
            {
                Entity cart = Carts.ById(em, c.cart);
                if (cart == Entity.Null) continue;
                em.AddComponentData(cart, new CartFetch { Town = TravelSystem.FindOwner(em, 1, c.town), Home = Settlements.Of(em, VillagerBody.Centre(c.home.I)), Delivers = c.delivers, FedDay = c.fedDay, Hungry = c.hungry, Pace = 1f });
                DynamicBuffer<CartWish> wishes = em.AddBuffer<CartWish>(cart);
                for (int i = 0; i < c.kinds.Count && i < c.counts.Count; i++) wishes.Add(new CartWish { Kind = (AnimalKind)c.kinds[i], Count = c.counts[i] });
            }
            foreach (Save.AnimalSave a in dto.animals)
            {
                Entity cart = a.stage == (int)DeliveryStage.Cart ? Carts.ById(em, a.cart) : Entity.Null;
                Entity e = Make(em, (AnimalKind)a.kind, a.female, (byte)a.coat, new float3(a.x, a.y, a.z),
                    new AnimalDelivery { Stage = cart != Entity.Null ? DeliveryStage.Cart : DeliveryStage.Tied, With = cart, Slot = (byte)a.slot });
                Animal animal = em.GetComponentData<Animal>(e);
                animal.Health = a.health;
                em.SetComponentData(e, animal);
            }
            foreach (Save.FetchSave c in dto.carts) SetPace(em, Carts.ById(em, c.cart));
            foreach (Save.StolenSave s in dto.stolen)
                if (raiders != null && s.raider >= 0 && s.raider < raiders.Count && em.Exists(raiders[s.raider])) em.AddComponentData(raiders[s.raider], new StolenAnimal { Supply = s.supply });
        }
    }

    /// <summary>Uma vez por segundo: a comida dos animais na estrada, e as encomendas de uma vila que deixou de negociar.</summary>
    [UpdateInGroup(typeof(VoxelWorldSystemGroup))]
    [UpdateAfter(typeof(CartSystem))]
    public partial class AnimalTradeSystem : SystemBase
    {
        double _next = double.MinValue;

        protected override void OnCreate()
        {
            RequireForUpdate<ColonyBanner>();
            RequireForUpdate<WorldTime>();
        }

        protected override void OnUpdate()
        {
            EntityManager em = EntityManager;
            double now = SystemAPI.GetSingleton<WorldTime>().Seconds;
            if (now < _next && now >= _next - 2.0) return;
            _next = now + 1.0;
            using (var q = em.CreateEntityQuery(typeof(CartFetch)))
            using (var carts = q.ToEntityArray(Allocator.Temp))
                foreach (Entity cart in carts) AnimalRoad.Feed(em, cart, (int)math.floor(now / WorldTime.DayLength));
            using (var q = em.CreateEntityQuery(typeof(Town), typeof(AnimalOrder)))
            using (var towns = q.ToEntityArray(Allocator.Temp))
                foreach (Entity t in towns)
                {
                    if (em.GetBuffer<AnimalOrder>(t, true).Length == 0 || !Diplomacy.Closed(em, t, now)) continue;
                    int coins = AnimalTrade.Refund(em, t, aboard: false);
                    ColonyLog.Post(em, $"{em.GetComponentData<Town>(t).Name} não negocia mais conosco: a encomenda foi desfeita e {coins} moedas voltaram.", MessageKind.Trade);
                }
        }
    }

    public partial class VillagerSystem
    {
        /// <summary>EXTRA-7: um animal comprado, amarrado e com cercado que o receba: o pastor ou um carregador o leva.</summary>
        bool TryLeadAnimal(Entity v)
        {
            EntityManager em = EntityManager;
            if (CoolingDown(v, TaskKind.LeadAnimal)) return false;
            using var q = em.CreateEntityQuery(typeof(Animal), typeof(AnimalDelivery));
            if (q.IsEmpty) return false;
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                if (em.GetComponentData<AnimalDelivery>(e).Stage != DeliveryStage.Tied) continue;
                float3 at = em.GetComponentData<Animal>(e).Position;
                int3 cell = (int3)math.floor(at + new float3(0f, 0.01f, 0f));
                if (!Ours(v, at) || Unreachable(cell) || IsReserved(cell, v) || AnimalRoad.PenFor(em, e) == Entity.Null) continue;
                if (_objectUse.TryGetValue(e, out Entity other) && other != v && em.Exists(other) && em.GetComponentData<VillagerTask>(other).Kind == TaskKind.LeadAnimal) continue;
                _objectUse[e] = v;
                Begin(v, new VillagerTask { Kind = TaskKind.LeadAnimal, Entity = e, Target = cell }, "buscando um animal comprado");
                return true;
            }
            return false;
        }

        /// <summary>Vai até ele, põe a corda, anda com ele ao lado até o cercado e a tira.</summary>
        void DoLeadAnimal(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            Entity e = task.Entity;
            if (!em.Exists(e) || !em.HasComponent<AnimalDelivery>(e)) { Finish(v); return; }
            AnimalDelivery d = em.GetComponentData<AnimalDelivery>(e);
            bool mine = d.Stage == DeliveryStage.Led && d.With == v;
            if (!mine && (d.Stage != DeliveryStage.Tied || task.Step >= 2)) { Finish(v); return; }
            Entity pen = AnimalRoad.PenFor(em, e);
            if (pen == Entity.Null) { _needCooldown[(v, TaskKind.LeadAnimal)] = _now + 20.0; Finish(v); return; }
            Animal a = em.GetComponentData<Animal>(e);
            int3 at = (int3)math.floor(a.Position + new float3(0f, 0.01f, 0f));
            if (task.Step == 0)
            {
                if (!Nav.TryStandNear(ref _w, at.xz, at.y, 3, out int3 spot) || !StartWalk(v, spot)) { Fail(v, at, "sem caminho até o animal"); return; }
                Next(v, ref task, 1, AnimalTradeRules.LeadSeconds);
                return;
            }
            if (task.Step == 1)
            {
                if (!Work(v, ref task, at)) return;
                AnimalRoad.Lead(em, e, v);
                Next(v, ref task, 2);
                return;
            }
            Pen p = em.GetComponentData<Pen>(pen);
            if (task.Step == 2)
            {
                if (!Nav.TryStandNear(ref _w, p.Min.xz - 1, p.Min.y, 3, out int3 spot) || !StartWalk(v, spot))
                { _needCooldown[(v, TaskKind.LeadAnimal)] = _now + 20.0; Fail(v, p.Min, "sem caminho até o cercado"); return; }
                Next(v, ref task, 3, AnimalTradeRules.LeadSeconds);
                SetStatus(v, "levando um animal ao cercado");
                return;
            }
            if (!Work(v, ref task, p.Min)) return;
            AnimalRoad.Enter(em, v, pen);
            GainExperience(v);
            Finish(v);
        }
    }
}
