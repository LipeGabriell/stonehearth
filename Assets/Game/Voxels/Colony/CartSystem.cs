using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// As carroças da vila (H2-2), uma vez por segundo: a carroça e o arreio feitos na bancada
    /// saem do estoque e viram carroça estacionada perto do estandarte (o arreio vai na primeira
    /// sem); a carroça de uma entrega na estrada é seguida (onde está, emboscada perto do
    /// acampamento orc); o boi atrelado come na estrada; alguém vai buscar a carroça parada longe
    /// sem condutor; e as obras marcadas fora da vila ganham uma frente de obra quando há
    /// carroça, gente e material.
    /// </summary>
    [UpdateInGroup(typeof(VoxelWorldSystemGroup))]
    [UpdateAfter(typeof(TravelSystem))]
    [UpdateBefore(typeof(VoxelEditSystem))]
    public partial class CartSystem : SystemBase
    {
        double _next = double.MinValue, _nextCrew;
        /// <summary>Quem foi mandado buscar cada carroça (não salvo: depois de carregar, outro é mandado).</summary>
        readonly Dictionary<Entity, Entity> _fetchers = new Dictionary<Entity, Entity>();
        /// <summary>Desde quando cada carroça ocupada espera parada sem condutor.</summary>
        readonly Dictionary<Entity, double> _idle = new Dictionary<Entity, double>();

        /// <summary>Segundos que uma carroça ocupada espera sem condutor antes de alguém ser mandado buscá-la.</summary>
        public const double FetchAfter = 10.0;

        protected override void OnCreate()
        {
            RequireForUpdate<ColonyBanner>();
            RequireForUpdate<WorldTime>();
        }

        protected override void OnUpdate()
        {
            EntityManager em = EntityManager;
            Entity colony = SystemAPI.GetSingletonEntity<ColonyBanner>();
            double now = em.GetComponentData<WorldTime>(colony).Seconds;
            if (now < _next && now >= _next - 2.0) return;
            _next = now + 1.0;
            Made();
            Deliveries(colony, now);
            Oxen(now);
            Fetch(now);
            if (now >= _nextCrew || now < _nextCrew - CartRules.CrewRetry * 2)
            {
                _nextCrew = now + CartRules.CrewRetry;
                Crews(now);
            }
        }

        /// <summary>Carroças e arreios feitos: do estoque para a vila.</summary>
        void Made()
        {
            EntityManager em = EntityManager;
            ColonyStock stock = Colony.Stock(em);
            if (stock.Get(Item.Cart) <= 0 && stock.Get(Item.Harness) <= 0) return;
            while (Trade.TakeFromStock(em, Item.Cart, 1))
            {
                Entity cart = Carts.Make(em, Carts.ParkingSpot(em));
                ColonyLog.Post(em, "Uma carroça nova está estacionada perto do estandarte.", MessageKind.Work, em.GetComponentData<Cart>(cart).Cell);
            }
            foreach (Entity cart in Carts.All(em))
            {
                Cart c = em.GetComponentData<Cart>(cart);
                if (c.Harness) continue;
                if (!Trade.TakeFromStock(em, Item.Harness, 1)) break;
                c.Harness = true;
                em.SetComponentData(cart, c);
                ColonyLog.Post(em, $"A carroça {c.Id} ganhou um arreio: leva {Carts.Capacity(em, cart)} pilhas.", MessageKind.Work, c.Cell);
            }
        }

        /// <summary>A entrega na estrada: onde a carroça está (o desenho e a lista da vila vizinha) e a emboscada perto do acampamento.</summary>
        void Deliveries(Entity colony, double now)
        {
            EntityManager em = EntityManager;
            using var q = em.CreateEntityQuery(typeof(Town));
            using var towns = q.ToEntityArray(Allocator.Temp);
            List<Entity> carts = null;
            foreach (Entity e in towns)
            {
                Town t = em.GetComponentData<Town>(e);
                if (!t.OnRoad) continue;
                carts ??= Carts.All(em);
                Entity cart = Entity.Null;
                foreach (Entity c in carts) if (em.GetComponentData<Cart>(c).Owner == e) cart = c;
                if (cart == Entity.Null) { Trade.CartBack(em, e); continue; }
                Cart data = em.GetComponentData<Cart>(cart);
                t.CartCell = data.Cell;
                if (data.Group == Entity.Null || !em.Exists(data.Group))
                {
                    // Parada no caminho (o condutor caiu): segue para a vila vizinha com quem vier buscá-la.
                    if (em.HasComponent<CartArrived>(cart)) em.RemoveComponent<CartArrived>(cart);
                    em.SetComponentData(e, t);
                    Carts.Go(em, cart, Trade.TownGate(em, t), null, e, TravelErrand.Deliver, t.Name.ToString(), out _, out _);
                    continue;
                }
                t.RoadBlocked = data.Group != Entity.Null && em.Exists(data.Group) && em.GetComponentData<TravelGroup>(data.Group).Blocked;
                if (data.Group != Entity.Null && em.Exists(data.Group) && !em.GetComponentData<TravelGroup>(data.Group).Homeward
                    && !t.PassedPatrol && (t.AmbushUntil > 0 || RoadFight.Dangerous(em, colony, t.CartCell)))
                {
                    TravelCart tc = em.GetComponentData<TravelCart>(data.Group);
                    tc.HoldUntil = now + 2.0;
                    em.SetComponentData(data.Group, tc);
                    if (t.Fight.Repelled(em, t.CartCell, Entity.Null, now, ref t.AmbushUntil)) t.PassedPatrol = true;
                    else if (now >= t.AmbushUntil)
                    {
                        t.PassedPatrol = true;
                        int load = Carts.Count(em, cart, t.RequestItem);
                        int lost = load - load / 2;
                        Carts.Take(em, cart, t.RequestItem, lost);
                        ColonyLog.Post(em, $"Caravana de {t.Name} saqueada. Restam {load - lost} unidades.", MessageKind.Danger, t.CartCell);
                    }
                    if (t.PassedPatrol)
                    {
                        t.AmbushUntil = 0;
                        tc.HoldUntil = 0;
                        em.SetComponentData(data.Group, tc);
                    }
                }
                em.SetComponentData(e, t);
            }
        }

        /// <summary>O boi na estrada: pasta nas paradas onde há grama; senão come 2 grãos da carga por dia; sem, anda na metade.</summary>
        void Oxen(double now)
        {
            if (!HerdRules.CartEnabled) return;
            EntityManager em = EntityManager;
            int day = (int)math.floor(now / WorldTime.DayLength);
            foreach (Entity cart in Carts.All(em))
            {
                Cart c = em.GetComponentData<Cart>(cart);
                if (!Carts.HasOx(em, c)) continue;
                if (c.Group == Entity.Null || !em.Exists(c.Group)) { c.OxDay = day; c.OxHungry = 0f; em.SetComponentData(cart, c); continue; }
                if (day <= c.OxDay) continue;
                c.OxDay = day;
                TravelSystem travel = World.GetExistingSystemManaged<TravelSystem>();
                bool grass = travel != null && travel.BlockAt(c.Cell - new int3(0, 1, 0)) is BlockIds.Grass or BlockIds.GrassDark or BlockIds.ColdGrass;
                if (grass || Carts.Take(em, cart, Item.Grain, HerdRules.OxRoadGrain) == HerdRules.OxRoadGrain) c.OxHungry = 0f;
                else c.OxHungry += 1f;
                em.SetComponentData(cart, c);
            }
        }

        /// <summary>Uma carroça ocupada, parada longe e sem ninguém perto para conduzir: o trabalhador livre mais perto vai buscá-la.</summary>
        void Fetch(double now)
        {
            EntityManager em = EntityManager;
            foreach (Entity cart in Carts.All(em))
            {
                Cart c = em.GetComponentData<Cart>(cart);
                if (c.Owner != Entity.Null && !em.Exists(c.Owner))
                {
                    // Quem a usava acabou (a frente de obra toda caiu): fica livre onde está, com a carga.
                    c.Owner = Entity.Null;
                    em.SetComponentData(cart, c);
                }
                if (c.Group != Entity.Null && !em.Exists(c.Group))
                {
                    c.Group = Entity.Null;
                    em.SetComponentData(cart, c);
                }
                bool waiting = c.Owner != Entity.Null && c.Group == Entity.Null && c.Why.Length > 0 && c.Why.ToString().Contains("perto");
                if (!waiting) { _idle.Remove(cart); _fetchers.Remove(cart); continue; }
                if (!_idle.TryGetValue(cart, out double since)) { _idle[cart] = now; continue; }
                if (now - since < FetchAfter) continue;
                if (_fetchers.TryGetValue(cart, out Entity sent) && em.Exists(sent) && (em.HasComponent<OnJourney>(sent) || Near(em, sent, c.Cell))) continue;
                Entity best = Entity.Null;
                float d = float.MaxValue;
                using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<Villager>(), ComponentType.ReadOnly<VillagerBody>()))
                using (var all = q.ToEntityArray(Allocator.Temp))
                    foreach (Entity v in all)
                    {
                        if (!Carts.CanDrive(em, v)) continue;
                        float here = math.distancesq(em.GetComponentData<VillagerBody>(v).Position, VillagerBody.Centre(c.Cell));
                        if (here >= d) continue;
                        d = here;
                        best = v;
                    }
                if (best == Entity.Null) continue;
                if (Travel.Send(em, new List<Entity> { best }, c.Cell, TravelFaction.Village, "a carroça", TravelErrand.None, out _, out _))
                {
                    _fetchers[cart] = best;
                    ColonyLog.Post(em, $"{em.GetComponentData<Villager>(best).Name} foi buscar a carroça parada.", MessageKind.Villager, c.Cell, best);
                }
            }
        }

        static bool Near(EntityManager em, Entity v, int3 cell) =>
            em.HasComponent<VillagerBody>(v) && math.distance(em.GetComponentData<VillagerBody>(v).Position, VillagerBody.Centre(cell)) <= CartRules.DriverReach;

        // ------------------------------------------------------------------ frente de obra

        /// <summary>
        /// As obras marcadas fora da vila que ninguém está fazendo: a mais perto da vila, e com ela as
        /// que estão a até CrewReach dela (no mesmo caminho), vão numa frente só, da mais perto para a
        /// mais longe. Pede uma carroça livre, de 2 a 4 moradores livres, o material e a comida para
        /// ida, obra e volta; faltando algo, espera e diz o quê (uma vez).
        /// </summary>
        void Crews(double now)
        {
            EntityManager em = EntityManager;
            var waiting = new List<Entity>();
            foreach (Entity w in RoadWorks.All(em))
            {
                RoadWork rw = em.GetComponentData<RoadWork>(w);
                if (!rw.Done && (rw.Crew == Entity.Null || !em.Exists(rw.Crew))) waiting.Add(w);
            }
            if (waiting.Count == 0) return;
            int3 banner = em.GetComponentData<ColonyBanner>(SystemAPI.GetSingletonEntity<ColonyBanner>()).Cell;
            waiting.Sort((a, b) => math.distancesq((float3)em.GetComponentData<RoadWork>(a).Stand, (float3)banner)
                .CompareTo(math.distancesq((float3)em.GetComponentData<RoadWork>(b).Stand, (float3)banner)));
            var jobs = new List<Entity> { waiting[0] };
            for (int i = 1; i < waiting.Count; i++)
            {
                int3 at = em.GetComponentData<RoadWork>(waiting[i]).Stand;
                foreach (Entity j in jobs)
                    if (math.distance((float3)at, (float3)em.GetComponentData<RoadWork>(j).Stand) <= CrewReach) { jobs.Add(waiting[i]); break; }
            }
            string why = Send(jobs, banner, now);
            if (why != null) Say($"A frente de obra não saiu: {why}.", em.GetComponentData<RoadWork>(jobs[0]).Stand);
        }

        /// <summary>Obras a até tantos blocos uma da outra vão na mesma frente.</summary>
        public const float CrewReach = 96f;

        string _said;

        void Say(string text, int3 at)
        {
            if (text == _said) return;
            _said = text;
            ColonyLog.Post(EntityManager, text, MessageKind.Work, at);
        }

        /// <summary>Monta e manda a frente de obra (null quando saiu; senão o que falta).</summary>
        public string Send(List<Entity> jobs, int3 banner, double now)
        {
            EntityManager em = EntityManager;
            Entity cart = Carts.Free(em, banner);
            if (cart == Entity.Null) return "sem carroça livre";
            var crew = new List<Entity>();
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<Villager>(), ComponentType.ReadOnly<VillagerBody>()))
            using (var all = q.ToEntityArray(Allocator.Temp))
            {
                var free = new List<(Entity v, float d)>();
                foreach (Entity v in all)
                {
                    if (!Carts.CanDrive(em, v)) continue;
                    if (em.HasComponent<VillagerTask>(v) && em.GetComponentData<VillagerTask>(v).Kind is TaskKind.Sleep or TaskKind.Eat or TaskKind.TendStall or TaskKind.HelpUp) continue;
                    float d = math.distance(em.GetComponentData<VillagerBody>(v).Position, VillagerBody.Centre(em.GetComponentData<Cart>(cart).Cell));
                    if (d <= CartRules.DriverReach) free.Add((v, d));
                }
                free.Sort((a, b) => a.d.CompareTo(b.d));
                for (int i = 0; i < free.Count && crew.Count < CartRules.CrewMost; i++) crew.Add(free[i].v);
            }
            if (crew.Count < CartRules.CrewFewest) return $"faltam moradores livres (de {CartRules.CrewFewest} a {CartRules.CrewMost})";
            // O material de todas as obras, e a comida de ida, obra e volta.
            var need = new Dictionary<Item, int>();
            int blocks = 0;
            float far = 0f;
            foreach (Entity j in jobs)
            {
                foreach (var pair in RoadWorks.Needs(em, j))
                {
                    need.TryGetValue(pair.Key, out int n);
                    need[pair.Key] = n + pair.Value;
                }
                foreach (RoadWorkCell c in em.GetBuffer<RoadWorkCell>(j, true)) if (!c.Done) blocks++;
                far = math.max(far, math.distance((float3)em.GetComponentData<RoadWork>(j).Stand, (float3)banner));
            }
            float seconds = 2f * far * 1.5f / CartRules.NaturalSpeed + blocks * CartRules.CrewSecondsPerBlock / crew.Count;
            int food = (int)math.ceil(crew.Count * VillagerRules.FoodPerDay * seconds / WorldTime.DayLength / ItemCatalog.FoodValue(Item.Bread));
            food = math.max(food, crew.Count);
            ColonyStock stock = Colony.Stock(em);
            foreach (var pair in need)
                if (stock.Get(pair.Key) < pair.Value) return $"faltam {pair.Value - stock.Get(pair.Key)} de {ItemCatalog.Name(pair.Key).ToLowerInvariant()}";
            int stacks = 0;
            foreach (var pair in need) stacks += Outposts.Stacks(pair.Value);
            stacks += Outposts.Stacks(food);
            if (stacks > Carts.Capacity(em, cart)) return $"a carroça leva {Carts.Capacity(em, cart)} pilhas";
            int foodLeft = food;
            var takenFood = new List<(Item, int)>();
            foreach (Item f in ItemCatalog.Foods)
            {
                if (foodLeft <= 0) break;
                int have = stock.Get(f);
                int n = math.min(have, foodLeft);
                if (n <= 0 || !Trade.TakeFromStock(em, f, n)) continue;
                takenFood.Add((f, n));
                foodLeft -= n;
            }
            if (foodLeft > 0)
            {
                foreach (var (f, n) in takenFood) StockpileOps.Drop(em, f, n, em.GetComponentData<Cart>(cart).Cell);
                return $"faltam {foodLeft} de comida para a viagem";
            }
            foreach (var pair in need) Trade.TakeFromStock(em, pair.Key, pair.Value);
            foreach (var pair in need) Carts.Put(em, cart, pair.Key, pair.Value);
            foreach (var (f, n) in takenFood) Carts.Put(em, cart, f, n);
            int3 to = em.GetComponentData<RoadWork>(jobs[0]).Stand;
            if (!Carts.Go(em, cart, to, crew, Entity.Null, TravelErrand.Works, "a obra", out Entity group, out string why))
            {
                if (em.Exists(cart) && em.GetComponentData<Cart>(cart).Group == Entity.Null) Carts.Unload(em, cart, em.GetComponentData<Cart>(cart).Cell);
                return why ?? "sem caminho";
            }
            if (group == Entity.Null || !em.Exists(group)) return null;
            DynamicBuffer<CrewJob> list = em.HasBuffer<CrewJob>(group) ? em.GetBuffer<CrewJob>(group) : em.AddBuffer<CrewJob>(group);
            foreach (Entity j in jobs)
            {
                list = em.GetBuffer<CrewJob>(group);
                list.Add(new CrewJob { Work = j });
                RoadWork rw = em.GetComponentData<RoadWork>(j);
                rw.Crew = group;
                em.SetComponentData(j, rw);
            }
            Carts.Claim(em, cart, group);
            _said = null;
            ColonyLog.Post(em, $"A frente de obra saiu com {crew.Count} moradores para {jobs.Count} {(jobs.Count == 1 ? "obra" : "obras")}.", MessageKind.Work, to);
            return null;
        }
    }
}
