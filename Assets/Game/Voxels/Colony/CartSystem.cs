using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// As carroças da vila (H2-2), uma vez por segundo: a carroça feita na bancada sai do estoque
    /// e vira carroça estacionada perto do estandarte (o arreio, um carregador leva até a primeira
    /// sem: VillagerPacks); a carroça de uma entrega na estrada é seguida (onde está; a emboscada é um encontro
    /// na estrada, H2-3); o boi atrelado come na estrada; alguém vai buscar a carroça parada longe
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
            Edited();
            Made();
            Deliveries(now);
            Oxen(now);
            Stranded(now);
            Fetch(now);
            if (now >= _nextCrew || now < _nextCrew - CartRules.CrewRetry * 2)
            {
                _nextCrew = now + CartRules.CrewRetry;
                Crews(now);
            }
        }

        /// <summary>Carroças feitas: do estoque para a vila.</summary>
        void Made()
        {
            EntityManager em = EntityManager;
            ColonyStock stock = Colony.Stock(em);
            if (stock.Get(Item.Cart) <= 0) return;
            while (Trade.TakeFromStock(em, Item.Cart, 1))
            {
                Entity cart = Carts.Make(em, Carts.ParkingSpot(em));
                ColonyLog.Post(em, "Uma carroça nova está estacionada perto do estandarte.", MessageKind.Work, em.GetComponentData<Cart>(cart).Cell);
            }
            // Lacuna M-012: o arreio não entra sozinho; um carregador o leva do estoque à carroça
            // parada sem arreio e o põe (VillagerSystem.TryHarnessCart).
        }

        /// <summary>A entrega na estrada: onde a carroça está (o desenho e a lista da vila vizinha).</summary>
        void Deliveries(double now)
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
                if (data.Broken && (data.Group == Entity.Null || !em.Exists(data.Group)))
                {
                    // EXTRA-8: largada na estrada: espera uma ordem; depois de uns dias, a vila vizinha não espera mais.
                    t.RoadBlocked = true;
                    em.SetComponentData(e, t);
                    if (now - data.BrokenSince < CartWear.AbandonDays * WorldTime.DayLength) continue;
                    Trade.CartBack(em, e);
                    Carts.Release(em, cart);
                    continue;
                }
                if (data.Group == Entity.Null || !em.Exists(data.Group))
                {
                    // Parada no caminho (o condutor caiu): segue para a vila vizinha com quem vier buscá-la.
                    if (em.HasComponent<CartArrived>(cart)) em.RemoveComponent<CartArrived>(cart);
                    em.SetComponentData(e, t);
                    Carts.Go(em, cart, Trade.TownGate(em, t), null, e, TravelErrand.Deliver, t.Name.ToString(), out _, out _);
                    continue;
                }
                t.RoadBlocked = data.Group != Entity.Null && em.Exists(data.Group) && em.GetComponentData<TravelGroup>(data.Group).Blocked;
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
                bool grass = travel != null && travel.BlockAt(c.Cell - new int3(0, 1, 0)) is BlockIds.Grass or BlockIds.GrassDark or BlockIds.ColdGrass or BlockIds.Moss;
                if (grass || Carts.Take(em, cart, Item.Grain, HerdRules.OxRoadGrain) == HerdRules.OxRoadGrain) c.OxHungry = 0f;
                else c.OxHungry += 1f;
                em.SetComponentData(cart, c);
            }
        }

        /// <summary>
        /// EXTRA-8: as quebradas na estrada: o que há nelas só se sabe quando alguém da vila está perto; e um
        /// grupo orc que volta ao acampamento e passa por uma sem ninguém leva 1 pilha por orc.
        /// </summary>
        void Stranded(double now)
        {
            EntityManager em = EntityManager;
            foreach (Entity cart in Carts.All(em))
            {
                Cart c = em.GetComponentData<Cart>(cart);
                if (!c.Broken) continue;
                bool alone = c.Group == Entity.Null || !em.Exists(c.Group);
                float3 at = VillagerBody.Centre(c.Cell);
                if (alone) Pillage(cart, at);
                if (alone && !Watched(at)) continue;
                int piles = Ambushes.Piles(em, cart);
                if (piles == c.SeenPiles) continue;
                c = em.GetComponentData<Cart>(cart);
                c.SeenPiles = piles;
                em.SetComponentData(cart, c);
            }
        }

        /// <summary>Alguém da vila, no chão ou na estrada, a até SightReach dali.</summary>
        bool Watched(float3 at)
        {
            EntityManager em = EntityManager;
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Villager>(), ComponentType.ReadOnly<VillagerBody>());
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in all)
                if (!em.GetComponentData<Villager>(v).IsTrader && !em.HasComponent<Captive>(v) && math.distance(Travel.PositionOf(em, v), at) <= MapRules.SightReach) return true;
            return false;
        }

        void Pillage(Entity cart, float3 at)
        {
            EntityManager em = EntityManager;
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<TravelGroup>(), ComponentType.ReadOnly<TravelMember>(), ComponentType.ReadOnly<TravelStep>());
            using var groups = q.ToEntityArray(Allocator.Temp);
            foreach (Entity g in groups)
            {
                TravelGroup t = em.GetComponentData<TravelGroup>(g);
                if (t.Faction != TravelFaction.Orcs || t.State == TravelState.Planning || !(t.Homeward || t.Errand == TravelErrand.Return)) continue;
                if (math.distance(MapPins.PlaceOf(em, g, t), at) > CartWear.LootReach) continue;
                var orcs = new List<Entity>();
                foreach (TravelMember m in em.GetBuffer<TravelMember>(g, true)) if (em.Exists(m.Member) && em.HasComponent<Raider>(m.Member)) orcs.Add(m.Member);
                foreach (Entity o in orcs)
                {
                    Raider r = em.GetComponentData<Raider>(o);
                    if (r.LootCount > 0 || r.Carrying != Entity.Null) continue; // uma vez cada um
                    if (!Ambushes.TakePile(em, cart, out Item item, out int count)) return;
                    r.Loot = item;
                    r.LootCount = count;
                    em.SetComponentData(o, r);
                }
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
                bool waiting = c.Owner != Entity.Null && c.Group == Entity.Null && c.Hold == CartHold.NoDriverNear;
                if (!waiting) { _idle.Remove(cart); _fetchers.Remove(cart); _fetchWait.Remove(cart); continue; }
                if (!_idle.TryGetValue(cart, out double since)) { _idle[cart] = now; continue; }
                if (now - since < FetchAfter) continue;
                if (_fetchers.TryGetValue(cart, out Entity sent))
                {
                    if (em.Exists(sent) && (em.HasComponent<OnJourney>(sent) || Near(em, sent, c.Cell))) continue;
                    // Foi e não chegou: a espera dobra a cada vez, e acaba quando o terreno muda ali.
                    _fetchers.Remove(cart);
                    int strikes = (_fetchWait.TryGetValue(cart, out var was) ? was.Strikes : 0) + 1;
                    _fetchWait[cart] = (now, now + math.min(FetchAgain * (1 << math.min(strikes - 1, 6)), WorldTime.DayLength), strikes);
                }
                if (_fetchWait.TryGetValue(cart, out var wait) && now < wait.Until && (now - wait.Failed < FetchAgain || !Changed(c.Cell, c.Cell))) continue;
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
                bool sentNow = Travel.Send(em, new List<Entity> { best }, c.Cell, TravelFaction.Village, "a carroça", TravelErrand.None, out Entity fetching, out _);
                if (sentNow) Travel.ByGame(em, fetching);
                _fetchers[cart] = best; // e, se não partiu, a próxima olhada conta a falha
                if (sentNow)
                {
                    ColonyLog.Post(em, $"{em.GetComponentData<Villager>(best).Name} foi buscar a carroça parada.", MessageKind.Villager, c.Cell, best);
                }
            }
        }

        /// <summary>Segundos até mandar de novo quem não conseguiu chegar à carroça parada (dobra a cada falha).</summary>
        public const double FetchAgain = 60.0;
        readonly Dictionary<Entity, (double Failed, double Until, int Strikes)> _fetchWait = new Dictionary<Entity, (double, double, int)>();

        // ------------------------------------------------------------------ o caminho até a obra

        /// <summary>A última resposta sobre o caminho até cada obra: de onde, se há, quando foi vista e se o terreno
        /// mudou desde então.</summary>
        readonly Dictionary<Entity, (int3 From, bool Found, double At, bool Stale)> _ways = new Dictionary<Entity, (int3, bool, double, bool)>();
        /// <summary>As colunas mexidas desde a última olhada (uma vez por segundo).</summary>
        readonly HashSet<int2> _edited = new HashSet<int2>();
        /// <summary>Uma mudança no terreno a até tantos blocos do trecho entre a carroça e a obra vale outra olhada.</summary>
        public const int WayMargin = 64;
        /// <summary>Uma resposta vale para uma carroça a até tantos blocos de onde ela foi pedida.</summary>
        public const float WaySamePlace = 8f;

        void Edited()
        {
            _edited.Clear();
            TravelSystem travel = World.GetExistingSystemManaged<TravelSystem>();
            if (travel == null) return;
            _edited.UnionWith(travel.Edited);
            travel.Edited.Clear();
            if (_edited.Count == 0 || _ways.Count == 0) return;
            var stale = new List<Entity>();
            foreach (var pair in _ways)
                if (!pair.Value.Stale && (!EntityManager.Exists(pair.Key) || Changed(pair.Value.From, EntityManager.GetComponentData<RoadWork>(pair.Key).Stand))) stale.Add(pair.Key);
            foreach (Entity e in stale)
            {
                if (!EntityManager.Exists(e)) { _ways.Remove(e); continue; }
                var way = _ways[e];
                way.Stale = true;
                _ways[e] = way;
            }
        }

        bool Changed(int3 a, int3 b)
        {
            int2 low = math.min(a.xz, b.xz) - WayMargin, high = math.max(a.xz, b.xz) + WayMargin;
            foreach (int2 c in _edited) if (math.all(c >= low) && math.all(c <= high)) return true;
            return false;
        }

        /// <summary>
        /// Há caminho de carroça até a obra? Perguntado antes de tirar qualquer coisa do estoque, em
        /// segundo plano, e guardado até o terreno mudar (e, com obras mexendo no chão o tempo todo, no
        /// máximo uma busca por CrewRetry). A que não tem caminho é olhada de novo uma vez por dia: um rio
        /// que seca não mexe em bloco nenhum.
        /// </summary>
        RouteAnswer WayTo(Entity work, int3 from, double now)
        {
            if (_ways.TryGetValue(work, out var known) && math.distance((float3)known.From, (float3)from) <= WaySamePlace
                && (known.Found || now - known.At < WorldTime.DayLength) && (!known.Stale || now - known.At < CartRules.CrewRetry))
                return known.Found ? RouteAnswer.Found : RouteAnswer.None;
            TravelSystem travel = World.GetExistingSystemManaged<TravelSystem>();
            if (travel == null) return RouteAnswer.Waiting;
            Travel.EnsureEdits(EntityManager);
            RouteAnswer answer = travel.CartWay(work, from, EntityManager.GetComponentData<RoadWork>(work).Stand, _wayRoute);
            if (answer == RouteAnswer.Waiting) return answer;
            _ways[work] = (from, answer == RouteAnswer.Found, now, false);
            RoadWork w = EntityManager.GetComponentData<RoadWork>(work);
            bool blocked = answer != RouteAnswer.Found;
            if (blocked && !w.NoWay)
                ColonyLog.Post(EntityManager, $"A carroça não tem caminho até {(w.Kind == RoadWorkKind.Boardwalk ? "o passadiço marcado" : "a " + RoadWorks.Name(w.Kind) + " marcada")}. A obra espera até o terreno mudar.", MessageKind.Work, w.Stand);
            if (w.NoWay != blocked) { w.NoWay = blocked; EntityManager.SetComponentData(work, w); }
            return answer;
        }

        readonly List<int3> _wayRoute = new List<int3>();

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
                if (rw.Done || now < rw.WaitUntil || (rw.Crew != Entity.Null && em.Exists(rw.Crew))) continue;
                if (rw.Crew != Entity.Null) { rw.Crew = Entity.Null; em.SetComponentData(w, rw); _ways.Remove(w); } // a frente acabou sem fazer: o caminho é visto de novo
                waiting.Add(w);
            }
            if (waiting.Count == 0) return;
            // A rota antes do material: sem caminho, nada sai do estoque, e a obra marcada não é tentada de novo à toa.
            Entity cart = Carts.Free(em, em.GetComponentData<ColonyBanner>(SystemAPI.GetSingletonEntity<ColonyBanner>()).Cell);
            if (cart != Entity.Null)
            {
                int3 from = em.GetComponentData<Cart>(cart).Cell;
                bool asking = false;
                for (int i = waiting.Count - 1; i >= 0; i--)
                {
                    RouteAnswer way = WayTo(waiting[i], from, now);
                    if (way == RouteAnswer.Waiting) asking = true;
                    if (way != RouteAnswer.Found) waiting.RemoveAt(i);
                }
                if (asking) _nextCrew = now; // a resposta vem nos próximos segundos
                if (waiting.Count == 0) return;
            }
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
                if (n <= 0 || !Trade.TakeFromStock(em, f, n, FlowCause.CartOut)) continue;
                takenFood.Add((f, n));
                foodLeft -= n;
            }
            if (foodLeft > 0)
            {
                foreach (var (f, n) in takenFood) StockpileOps.Drop(em, f, n, em.GetComponentData<Cart>(cart).Cell, FlowCause.Moved);
                return $"faltam {foodLeft} de comida para a viagem";
            }
            foreach (var pair in need) Trade.TakeFromStock(em, pair.Key, pair.Value, FlowCause.CartOut);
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
