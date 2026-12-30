using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// Outposts (H2-1), twice a second: the founders leave once the cart is loaded and found the
    /// post where a founder raised the marker; whoever was sent or called changes home on getting
    /// there; residents with nothing to eat walk home and an empty post is abandoned; a lookout at
    /// the post sees orc bands on the road. And the cart: it goes alone between the gate and the
    /// marker (H2-2 gives it a driver), waits at each end for people to unload and load it (an
    /// hour at most), and sets off from the village when the post needs something or has plenty
    /// to send home.
    /// </summary>
    [UpdateInGroup(typeof(VoxelWorldSystemGroup))]
    [UpdateAfter(typeof(StockSystem))]
    [UpdateAfter(typeof(VillagerSystem))]
    [UpdateAfter(typeof(TravelSystem))]
    [UpdateBefore(typeof(VoxelEditSystem))]
    public partial class OutpostSystem : SystemBase
    {
        EntityQuery _posts, _config, _state, _map, _blocks, _groups;
        BufferLookup<VoxelCell> _cells;
        BufferLookup<WaterCell> _water;
        double _next = double.MinValue;
        readonly SettlementMap _places = new SettlementMap();
        /// <summary>Orc bands already seen from a post (by group), so each is told once.</summary>
        readonly HashSet<Entity> _seen = new HashSet<Entity>();
        readonly List<int3> _route = new List<int3>();
        /// <summary>Why the founders could not leave, said once until it changes.</summary>
        readonly Dictionary<Entity, string> _toldWhy = new Dictionary<Entity, string>();
        public const double Step = 0.5;

        protected override void OnCreate()
        {
            _posts = GetEntityQuery(typeof(Outpost), typeof(OutpostCargo));
            _config = GetEntityQuery(typeof(VoxelWorldConfig));
            _state = GetEntityQuery(typeof(VoxelWorldState));
            _map = GetEntityQuery(typeof(WorldMapData));
            _blocks = GetEntityQuery(typeof(BlockRegistry));
            _groups = GetEntityQuery(typeof(TravelGroup), typeof(TravelStep), typeof(TravelMember));
            _cells = GetBufferLookup<VoxelCell>(true);
            _water = GetBufferLookup<WaterCell>(true);
            RequireForUpdate(_posts);
            RequireForUpdate<ColonyBanner>();
        }

        // ------------------------------------------------------------------ roads

        bool CanPlan => !_config.IsEmpty && !_state.IsEmpty && !_map.IsEmpty && !_blocks.IsEmpty;

        CartSurface Surface()
        {
            VoxelReader.Invalidate(); // como em TravelSystem.Surface
            _cells.Update(this);
            _water.Update(this);
            VoxelWorldState world = _state.GetSingleton<VoxelWorldState>();
            return new CartSurface
            {
                Config = _config.GetSingleton<VoxelWorldConfig>(), Map = _map.GetSingleton<WorldMapData>().Map,
                Blocks = _blocks.GetSingleton<BlockRegistry>().Value, Edits = world.Deltas,
                Loaded = world.LoadedSubchunks, WaterKept = world.WaterKept, Cells = _cells, Water = _water,
            };
        }

        /// <summary>A cart road between two spots (each moved to the cart's ground there); into route when given.</summary>
        public bool CartRoute(int3 from, int3 to, List<int3> route)
        {
            route?.Clear();
            if (!CanPlan) return false;
            EntityManager.CompleteAllTrackedJobs();
            CartSurface surface = Surface();
            int start = surface.StandableOnFoot(from) ? from.y : surface.FootHeight(from.xz, from.y);
            int end = surface.StandableOnFoot(to) ? to.y : surface.FootHeight(to.xz, to.y);
            if (start == CartSurface.Blocked || end == CartSurface.Blocked) return false;
            var requests = new NativeArray<CartRouteRequest>(1, Allocator.TempJob);
            // H2-2: o perfil da carroça (rampa de 1, degrau de 2 em terra aberto, vau; custo em tempo).
            requests[0] = new CartRouteRequest { Start = new int3(from.x, start, from.z), End = new int3(to.x, end, to.z), Cart = true,
                CartStepMs = (int)(1000f / (RoadIndex.Has(EntityManager) ? CartRules.RoadSpeed : CartRules.NaturalSpeed)) };
            using var paths = new NativeArray<int3>(CartRouteJob.MaxRoute, Allocator.TempJob);
            using var lengths = new NativeArray<int>(1, Allocator.TempJob);
            new CartRouteJob { Surface = surface, Requests = requests, Paths = paths, Lengths = lengths }.Schedule(1, 1).Complete();
            requests.Dispose();
            if (route != null) for (int i = 0; i < lengths[0]; i++) route.Add(paths[i]);
            return lengths[0] > 0;
        }

        /// <summary>Firm, dry ground where nothing is loaded (the generated ground with its edits).</summary>
        public bool DryGround(int3 feet)
        {
            if (!CanPlan) return false;
            EntityManager.CompleteAllTrackedJobs();
            CartSurface surface = Surface();
            return surface.StandableOnFoot(feet) && !surface.Wet(feet);
        }

        // ------------------------------------------------------------------ update

        protected override void OnUpdate()
        {
            EntityManager em = EntityManager;
            Entity colony = SystemAPI.GetSingletonEntity<ColonyBanner>();
            if (em.HasComponent<ColonyDefeat>(colony)) return;
            double now = em.GetComponentData<WorldTime>(colony).Seconds;
            if (now < _next && now >= _next - Step * 2) return;
            _next = now + Step;
            _places.Refresh(em);
            foreach (Entity e in Outposts.All(em))
            {
                if (!em.Exists(e)) continue;
                Travellers(e);
                switch (em.GetComponentData<Outpost>(e).Phase)
                {
                    case OutpostPhase.Loading: Depart(e, now); break;
                    case OutpostPhase.Travelling: Arrive(e, now); break;
                    case OutpostPhase.Founded:
                        Hunger(e, now);
                        if (em.Exists(e) && em.GetComponentData<Outpost>(e).Phase == OutpostPhase.Founded) Lookout(e, now);
                        if (em.Exists(e)) PostRaids.ReliefLife(em, e, now); // H2-4: o reforço
                        break;
                    case OutpostPhase.Taken: // H2-4: a guarnição, a retomada, a ruína no sexto dia
                        PostRaids.TakenLife(em, e, now);
                        if (em.Exists(e)) PostRaids.ReliefLife(em, e, now);
                        break;
                    case OutpostPhase.Ruin: Fall(e); Leftovers(e); PostRaids.ReliefOver(em, e); break;
                }
                if (em.Exists(e)) Cart(e, now);
            }
        }

        Outpost Get(Entity e) => EntityManager.GetComponentData<Outpost>(e);
        void Set(Entity e, in Outpost p) => EntityManager.SetComponentData(e, p);

        // ------------------------------------------------------------------ people

        /// <summary>Whoever was on the road to or from the post and got there: their home changes.
        /// Back where they started (turned round): nothing changes.</summary>
        void Travellers(Entity e)
        {
            EntityManager em = EntityManager;
            var list = new List<OutpostTraveller>();
            foreach (OutpostTraveller t in em.GetBuffer<OutpostTraveller>(e, true)) list.Add(t);
            if (list.Count == 0) return;
            Outpost p = Get(e);
            Entity village = Settlements.Village(em);
            var keep = new List<OutpostTraveller>();
            var stray = new List<Entity>();
            foreach (OutpostTraveller t in list)
            {
                Entity v = t.Villager;
                if (!em.Exists(v) || !em.HasComponent<VillagerBody>(v)) continue;
                if (em.HasComponent<OnJourney>(v)) { keep.Add(t); continue; }
                Entity at = _places.Of(em.GetComponentData<VillagerBody>(v).Position);
                if (t.ToPost && p.Phase == OutpostPhase.Founded && at == p.Place)
                {
                    Lives.MoveByOrder(em, v, p.Place);
                    ColonyLog.Post(em, $"{em.GetComponentData<Villager>(v).Name} agora mora em {Outposts.Name(em, e)}.", MessageKind.Villager, p.Site, v);
                    FollowParents(e, keep);
                }
                else if (!t.ToPost && at == village)
                {
                    Settlements.SetHome(em, v, village);
                    ColonyLog.Post(em, $"{em.GetComponentData<Villager>(v).Name} voltou para a vila.", MessageKind.Villager, null, v);
                }
                else if (t.ToPost && p.Phase == OutpostPhase.Ruin && at == p.Place) stray.Add(v); // M-002: chegou com o posto já desfeito
            }
            DynamicBuffer<OutpostTraveller> buffer = em.GetBuffer<OutpostTraveller>(e);
            buffer.Clear();
            foreach (OutpostTraveller t in keep) buffer.Add(t);
            foreach (Entity v in stray) Outposts.GoHome(em, e, v, out _, byGame: true);
        }

        /// <summary>Children whose home moved with a parent's (Lives.MoveByOrder) travel there too.</summary>
        void FollowParents(Entity e, List<OutpostTraveller> keep)
        {
            EntityManager em = EntityManager;
            Outpost p = Get(e);
            var kids = new List<Entity>();
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<Child>(), ComponentType.ReadOnly<Home>(), ComponentType.ReadOnly<VillagerBody>()))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity c in all) kids.Add(c);
            foreach (Entity c in kids)
            {
                if (em.GetComponentData<Home>(c).Settlement != p.Place || em.HasComponent<OnJourney>(c)) continue;
                if (_places.Of(em.GetComponentData<VillagerBody>(c).Position) == p.Place) continue;
                bool listed = false;
                foreach (OutpostTraveller t in keep) if (t.Villager == c) listed = true;
                if (listed) continue;
                if (Travel.Send(em, new List<Entity> { c }, p.Site, TravelFaction.Village, Outposts.Name(em, e), TravelErrand.None, out Entity kid, out _))
                {
                    Travel.ByGame(em, kid);
                    keep.Add(new OutpostTraveller { Villager = c, ToPost = true });
                }
            }
        }

        /// <summary>Founding: once the cart is loaded (or has waited its hour), the founders set off
        /// with it, at its pace.</summary>
        void Depart(Entity e, double now)
        {
            EntityManager em = EntityManager;
            Outpost p = Get(e);
            List<Entity> founders = Founders(e);
            if (founders.Count == 0)
            {
                p.Phase = OutpostPhase.Lost;
                p.NoFounderSince = now;
                Set(e, p);
                Outposts.CartHome(em, e);
                ColonyLog.Post(em, $"Ninguém do grupo de {Outposts.Name(em, e)} pode partir: a fundação foi desfeita.", MessageKind.Danger, p.Site);
                return;
            }
            if (ManifestCount(e) > 0 && now - p.LegSince < OutpostRules.LoadWait) return;
            if (now < p.NextRoute) return;
            // H2-2: a rota da carroça é conferida em segundo plano antes de o grupo sair.
            TravelSystem travel = World.GetExistingSystemManaged<TravelSystem>();
            Entity cart = CartOf(e);
            if (cart == Entity.Null) { Tell(e, "sem carroça livre", p.Site); return; }
            p = Get(e);
            RouteAnswer answer = travel != null ? travel.RouteLater(e, em.GetComponentData<Cart>(cart).Cell, p.Site, _route, cart: true) : RouteAnswer.None;
            if (answer == RouteAnswer.Waiting) return;
            p.NextRoute = now + OutpostRules.RetryRoute;
            Set(e, p);
            if (answer != RouteAnswer.Found)
            {
                p.RouteBlocked = true;
                Set(e, p);
                Tell(e, "sem caminho para a carroça", p.Site);
                return;
            }
            // EXTRA-8: a mesma conta das linhas, antes de o grupo sair: ir com a carga e voltar vazia.
            Cart mine = em.GetComponentData<Cart>(cart);
            float wear = travel.EmptyWear(_route) * (CartCare.Strain(em, cart) + CartCare.Strain(em, cart, 0));
            if (mine.Broken || (!mine.Anyway && CartCare.State(mine) < wear))
            {
                mine.Need = wear;
                mine.Hold = mine.Broken ? CartHold.Broken : CartHold.NeedsMending;
                em.SetComponentData(cart, mine);
                Tell(e, "a carroça precisa de conserto", p.Site);
                return;
            }
            var going = new List<Entity>();
            foreach (Entity v in founders)
                if (!em.HasComponent<OnJourney>(v) && !em.HasComponent<Captive>(v) && !em.HasComponent<KnockedOut>(v)) going.Add(v);
            if (going.Count == 0) return;
            // O grupo vai com a carroça (o primeiro conduz), no passo dela.
            if (!Carts.Go(em, p.Cart, p.Site, going, e, TravelErrand.None, Outposts.Name(em, e), out Entity group, out string why))
            {
                Tell(e, why, p.Site);
                return;
            }
            p = Get(e);
            p.Phase = OutpostPhase.Travelling;
            p.RouteBlocked = false;
            p.NoFounderSince = 0;
            em.GetBuffer<OutpostManifest>(e).Clear();
            DynamicBuffer<OutpostRoad> road = em.GetBuffer<OutpostRoad>(e);
            road.Clear();
            foreach (int3 c in _route) road.Add(new OutpostRoad { Cell = c });
            p.Leg = CartLeg.Going;
            p.CartAt = CartEnd.Post;
            p.Trip = 1;
            p.Progress = 0;
            p.LastTravel = now;
            p.CartCell = _route.Count > 0 ? _route[0] : p.CartCell;
            Set(e, p);
            _toldWhy.Remove(e);
            ColonyLog.Post(em, $"O grupo de {Outposts.Name(em, e)} partiu com a carroça.", MessageKind.Villager, p.Gate);
        }

        void Tell(Entity e, string why, int3 at)
        {
            if (_toldWhy.TryGetValue(e, out string told) && told == why) return;
            _toldWhy[e] = why;
            ColonyLog.Post(EntityManager, $"O grupo de {Outposts.Name(EntityManager, e)} não pode partir: {why}.", MessageKind.Danger, at);
        }

        /// <summary>The founders still alive (the dead are dropped from the list).</summary>
        List<Entity> Founders(Entity e)
        {
            EntityManager em = EntityManager;
            var list = new List<Entity>();
            DynamicBuffer<OutpostFounder> buffer = em.GetBuffer<OutpostFounder>(e);
            for (int i = buffer.Length - 1; i >= 0; i--)
                if (!em.Exists(buffer[i].Villager) || !em.HasComponent<VillagerBody>(buffer[i].Villager)) buffer.RemoveAt(i);
            foreach (OutpostFounder f in buffer) list.Add(f.Villager);
            return list;
        }

        /// <summary>A founder there: at the marker, off the road.</summary>
        public static bool AtSite(EntityManager em, Entity v, int3 site) =>
            !em.HasComponent<OnJourney>(v) && em.HasComponent<VillagerBody>(v)
            && math.distance(em.GetComponentData<VillagerBody>(v).Position.xz, VillagerBody.Centre(site).xz) <= OutpostRules.ArriveReach;

        /// <summary>On the way: founders arrive; the first there raises the marker (their work); then
        /// the post is founded. With no founder on the way or there for a day, the plan is given up.</summary>
        void Arrive(Entity e, double now)
        {
            EntityManager em = EntityManager;
            Outpost p = Get(e);
            var there = new List<Entity>();
            var coming = new List<Entity>();
            var gone = new List<Entity>();
            foreach (Entity v in Founders(e))
            {
                if (AtSite(em, v, p.Site)) there.Add(v);
                else if (Travel.InGroup(em, v, out _, out TravelGroup t) && !t.Homeward) coming.Add(v);
                else if (!em.HasComponent<OnJourney>(v)) gone.Add(v); // turned round and home (or never left)
            }
            if (gone.Count > 0)
            {
                DynamicBuffer<OutpostFounder> buffer = em.GetBuffer<OutpostFounder>(e);
                for (int i = buffer.Length - 1; i >= 0; i--) if (gone.Contains(buffer[i].Villager)) buffer.RemoveAt(i);
            }
            if (there.Count == 0 && coming.Count == 0)
            {
                if (p.NoFounderSince <= 0) p.NoFounderSince = now;
                else if (now - p.NoFounderSince >= OutpostRules.NoFounderPatience)
                {
                    // The cart stays where it is, with its load.
                    p.Phase = OutpostPhase.Lost;
                    if (p.Leg == CartLeg.Going)
                    {
                        p.Leg = CartLeg.Parked;
                        p.Trip = 0;
                        em.GetBuffer<OutpostRoad>(e).Clear();
                    }
                    em.GetBuffer<OutpostFounder>(e).Clear();
                    Set(e, p);
                    ColonyLog.Post(em, $"Ninguém chegou para erguer o marco de {Outposts.Name(em, e)}: o posto planejado foi desfeito.", MessageKind.Danger, p.Site);
                    return;
                }
                Set(e, p);
                return;
            }
            p.NoFounderSince = 0;
            if (there.Count > 0 && !p.SiteBlocked)
            {
                VoxelReader reader = VoxelReader.Create(em);
                if (reader.IsLoaded(p.Site) && (!Nav.IsStandable(ref reader, p.Site) || reader.Water(p.Site) != 0))
                {
                    p.SiteBlocked = true;
                    Set(e, p);
                    Outposts.Pause(em, $"O lugar do marco de {Outposts.Name(em, e)} está ocupado ou alagado: escolha outro ponto perto ou mande o grupo voltar.", p.Site);
                    return;
                }
            }
            Set(e, p);
            if (p.Raise >= OutpostRules.RaiseSeconds) Found(e, there, coming);
        }

        /// <summary>The marker is up: the post is a settlement with its anchor, a first stockpile by
        /// the marker, and the founders there live in it (those still coming, once they get there).</summary>
        void Found(Entity e, List<Entity> there, List<Entity> coming)
        {
            EntityManager em = EntityManager;
            Outpost p = Get(e);
            // On a ruin: the new post takes its place (what stands there is reused).
            foreach (Entity other in Outposts.All(em))
            {
                if (other == e || !em.Exists(other)) continue;
                Outpost o = Get(other);
                if (o.Phase != OutpostPhase.Ruin || o.Place == Entity.Null || !em.Exists(o.Place)) continue;
                if (_places.Of(VillagerBody.Centre(p.Site)) != o.Place) continue;
                Settlements.Remove(em, o.Place);
                o.Place = Entity.Null;
                Set(other, o);
                if (o.CartRetired) { Outposts.FreeCart(em, other); em.DestroyEntity(other); }
            }
            Entity place = Settlements.Found(em, p.Site);
            if (place == Entity.Null)
            {
                ColonyLog.Post(em, $"Não cabe mais um posto: {Outposts.Name(em, e)} não pôde ser fundado.", MessageKind.Danger, p.Site, cue: MessageCue.Refused);
                return;
            }
            p.Place = place;
            p.Phase = OutpostPhase.Founded;
            p.Hungry = false;
            Set(e, p);
            // H3-1: a idade do posto, as entregas e quem o ergueu (o Fundador, se virar cidade).
            var founders = new List<Entity>(there);
            founders.AddRange(coming);
            Cities.OnPostFounded(em, e, founders);
            FirstPile(p.Site);
            _places.Refresh(em);
            foreach (Entity v in there) Lives.MoveByOrder(em, v, place);
            DynamicBuffer<OutpostTraveller> travellers = em.GetBuffer<OutpostTraveller>(e);
            foreach (Entity v in coming) travellers.Add(new OutpostTraveller { Villager = v, ToPost = true });
            em.GetBuffer<OutpostFounder>(e).Clear();
            ColonyLog.Post(em, $"O marco foi erguido: {Outposts.Name(em, e)} foi fundado.", MessageKind.Goal, p.Site);
        }

        /// <summary>A 3 × 3 stockpile on level ground by the marker (none where there is no room:
        /// the cart unloads on the ground there).</summary>
        void FirstPile(int3 site)
        {
            EntityManager em = EntityManager;
            VoxelReader reader = VoxelReader.Create(em);
            int size = OutpostRules.FirstPile;
            for (int r = 2; r <= 6; r++)
            for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
            {
                if (math.max(math.abs(dx), math.abs(dz)) != r) continue;
                for (int dy = -1; dy <= 1; dy++)
                {
                    int3 min = site + new int3(dx, dy, dz);
                    bool fits = true;
                    for (int z = 0; z < size && fits; z++)
                    for (int x = 0; x < size && fits; x++)
                    {
                        int3 c = min + new int3(x, 0, z);
                        fits = (c.x != site.x || c.z != site.z) && Nav.IsStandable(ref reader, c) && reader.Water(c) == 0;
                    }
                    if (!fits) continue;
                    StockpileOps.Create(em, min, new int2(size, size));
                    return;
                }
            }
        }

        /// <summary>An abandoned post's area becomes a ruin (its anchor goes) once nobody is still
        /// walking out of it to take the road.</summary>
        void Fall(Entity e)
        {
            EntityManager em = EntityManager;
            Outpost p = Get(e);
            if (p.Place == Entity.Null || !em.Exists(p.Place) || !SettlementRules.Lived(em.GetComponentData<Settlement>(p.Place).Kind)) return;
            // H2-4: abandonado durante o ataque, a área fica viva enquanto o bando estiver nela.
            if (PostRaids.OrcsIn(em, p.Place, _places) > 0) return;
            foreach (OutpostTraveller t in em.GetBuffer<OutpostTraveller>(e, true))
                if (!t.ToPost && em.Exists(t.Villager) && em.HasComponent<OnJourney>(t.Villager) && !em.HasComponent<Travelling>(t.Villager)
                    && _places.Of(em.GetComponentData<VillagerBody>(t.Villager).Position) == p.Place) return;
            Settlements.MakeRuin(em, p.Place);
        }

        /// <summary>
        /// F-016: a ruína com alguma coisa nas pilhas pergunta ao jogador se manda buscar (uma vez:
        /// Asked fica até ele escolher). Sem nada lá (buscado, ou refundado em cima), a decisão
        /// acaba; a carroça que estava indo dá a volta.
        /// </summary>
        void Leftovers(Entity e)
        {
            EntityManager em = EntityManager;
            Outpost p = Get(e);
            bool any = Outposts.RuinLeft(em, e).Count > 0;
            if (any && p.Leftovers == RuinChoice.None)
            {
                p.Leftovers = RuinChoice.Asked;
                Set(e, p);
                ColonyLog.Post(em, $"Sobrou carga em {Outposts.Name(em, e)}.", MessageKind.Work, p.Site);
                return;
            }
            if (any || p.Leftovers == RuinChoice.None) return;
            bool fetching = p.Leftovers == RuinChoice.Fetch;
            if (fetching && !p.CartRetired && p.CartAt == CartEnd.Post && p.Leg == CartLeg.Going)
            {
                // Nada mais lá (refundado em cima, ou buscado por outro caminho): a carroça a caminho dá a volta.
                Outposts.IgnoreRuin(em, e);
                p = Get(e);
            }
            p.Leftovers = RuinChoice.None;
            Set(e, p);
            // Nada mais a carregar lá: quem estava carregando volta com o que já está na carroça.
            if (fetching && !p.CartRetired && p.CartAt == CartEnd.Post && p.Leg == CartLeg.Loading)
                em.GetBuffer<OutpostManifest>(e).Clear();
        }

        // ------------------------------------------------------------------ hunger and the lookout

        /// <summary>Nothing to eat at the post: told once; a resident hungrier than LeaveHunger with
        /// nothing on them walks home. An empty post is abandoned.</summary>
        void Hunger(Entity e, double now)
        {
            EntityManager em = EntityManager;
            Outpost p = Get(e);
            if (p.Place == Entity.Null || !em.Exists(p.Place)) return;
            List<Entity> residents = Outposts.Residents(em, e);
            int food = Settlements.Stock(em, p.Place).Food;
            if (food > 0)
            {
                if (p.Hungry) { p.Hungry = false; Set(e, p); }
            }
            else
            {
                bool hungry = false;
                foreach (Entity v in residents)
                    if (!em.HasComponent<OnJourney>(v) && em.GetComponentData<VillagerNeeds>(v).Food < VillagerRules.EatBelow(em, v)) hungry = true;
                if (hungry && !p.Hungry)
                {
                    p.Hungry = true;
                    Set(e, p);
                    Outposts.Pause(em, $"Falta comida em {Outposts.Name(em, e)}.", p.Site);
                }
                foreach (Entity v in residents)
                {
                    if (em.HasComponent<OnJourney>(v) || em.HasComponent<Captive>(v) || em.HasComponent<KnockedOut>(v)) continue;
                    if (em.GetComponentData<VillagerNeeds>(v).Food >= OutpostRules.LeaveHunger || CarriesFood(v)) continue;
                    if (!Outposts.GoHome(em, e, v, out _, byGame: true)) continue;
                    Marks.OnLeftPostForHunger(em, v, p.Place);
                    Thoughts.Add(em, v, ThoughtKind.StarvedAtPost, now);
                    ColonyLog.Post(em, $"{em.GetComponentData<Villager>(v).Name} passou fome em {Outposts.Name(em, e)} e voltou para a vila.", MessageKind.Danger, p.Site, v);
                }
            }
            int headcount = Outposts.Headcount(em, e);
            p = Get(e);
            if (headcount > 0 && !p.Peopled) { p.Peopled = true; Set(e, p); }
            else if (headcount == 0 && p.Peopled && !PostRaids.Waiting(em, e, now)) Outposts.Abandon(em, e, hungry: true); // H2-4: retomado, espera um dia
        }

        bool CarriesFood(Entity v)
        {
            EntityManager em = EntityManager;
            if (em.HasComponent<Carrying>(v))
            {
                Carrying c = em.GetComponentData<Carrying>(v);
                if (c.Count > 0 && ItemCatalog.IsFood(c.Item)) return true;
            }
            if (em.HasComponent<Lunch>(v))
            {
                Lunch l = em.GetComponentData<Lunch>(v);
                if (l.Count > 0 && ItemCatalog.IsFood(l.Food)) return true;
            }
            return false;
        }

        /// <summary>A lookout on watch at the post sees an orc band on the road within
        /// OutpostRules.LookoutReach of the marker: the village is told, with when it will be there.</summary>
        void Lookout(Entity e, double now)
        {
            EntityManager em = EntityManager;
            if (_groups.IsEmpty) return;
            Outpost p = Get(e);
            bool watching = false;
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<Villager>(), ComponentType.ReadOnly<VillagerTask>(), ComponentType.ReadOnly<VillagerBody>()))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity v in all)
                    if (Lookouts.OnWatch(em, v, out int3 post) && _places.Of(VillagerBody.Centre(post)) == p.Place) { watching = true; break; }
            if (!watching) return;
            using NativeArray<Entity> groups = _groups.ToEntityArray(Allocator.Temp);
            foreach (Entity g in groups)
            {
                TravelGroup t = em.GetComponentData<TravelGroup>(g);
                if (t.Faction != TravelFaction.Orcs || t.Errand != TravelErrand.Raid || t.Homeward || _seen.Contains(g)) continue;
                DynamicBuffer<TravelStep> route = em.GetBuffer<TravelStep>(g, true);
                if (route.Length == 0) continue;
                int lead = math.clamp((int)t.Progress, 0, route.Length - 1);
                int3 at = route[lead].Cell;
                if (math.distance((float2)at.xz, p.Site.xz) > OutpostRules.LookoutReach) continue;
                _seen.Add(g);
                int last = math.max(lead, t.Arrive);
                double eta = now + math.max(0f, last - t.Progress) / math.max(0.1f, t.Speed);
                int strength = em.GetBuffer<TravelMember>(g, true).Length;
                // H2-4: um bando a caminho de um posto: aviso com pausa e o tempo até chegar.
                Entity target = PostRaids.PostAt(em, t.To, OutpostRules.ArriveReach);
                if (target != Entity.Null)
                {
                    PostThreat threat = PostRaids.Threat(em, target);
                    threat.ToldComing = true;
                    PostRaids.SetThreat(em, target, threat);
                    int minutes = math.max(1, (int)math.round((float)(eta - now) / (WorldTime.DayLength / 1440f)));
                    Outposts.Pause(em, $"O vigia de {Outposts.Name(em, e)} avistou {strength} {(strength == 1 ? "orc" : "orcs")} a caminho de {Outposts.Name(em, target)}: chegam em uns {minutes} minutos.", at);
                    continue;
                }
                Entity colony = Colony.Ensure(em);
                if (em.HasComponent<RaidWarning>(colony))
                {
                    RaidWarning w = em.GetComponentData<RaidWarning>(colony);
                    w.ArriveAt = eta;
                    em.SetComponentData(colony, w);
                }
                else em.AddComponentData(colony, new RaidWarning { ArriveAt = eta, Strength = strength });
                float hours = (float)((eta - now) / (WorldTime.DayLength / 24.0));
                ColonyLog.Attack(em, $"O vigia de {Outposts.Name(em, e)} avistou {strength} {(strength == 1 ? "orc" : "orcs")} a caminho da vila: chegam em umas {hours:0} horas.", at);
            }
            _seen.RemoveWhere(g => !em.Exists(g));
        }

        // ------------------------------------------------------------------ the cart

        void Cart(Entity e, double now)
        {
            Outpost p = Get(e);
            if (p.CartRetired) return;
            switch (p.Leg)
            {
                case CartLeg.Going: Drive(e, now); break;
                case CartLeg.Unloading: Unloading(e, now); break;
                case CartLeg.Loading: if (p.Phase != OutpostPhase.Loading) Loading(e, now); break;
                case CartLeg.Parked: Parked(e, now); break;
            }
        }

        public static int CargoCount(EntityManager em, Entity e)
        {
            int n = 0;
            foreach (OutpostCargo c in em.GetBuffer<OutpostCargo>(e, true)) n += c.Count;
            return n;
        }

        public static int ManifestCount(EntityManager em, Entity e)
        {
            int n = 0;
            foreach (OutpostManifest m in em.GetBuffer<OutpostManifest>(e, true)) n += m.Count;
            return n;
        }

        int CargoCount(Entity e) => CargoCount(EntityManager, e);
        int ManifestCount(Entity e) => ManifestCount(EntityManager, e);

        void Unloading(Entity e, double now)
        {
            EntityManager em = EntityManager;
            Outpost p = Get(e);
            if (p.CartAt == CartEnd.Post && p.Phase == OutpostPhase.Ruin && p.Leftovers == RuinChoice.Fetch)
            {
                // F-016: na ruína, quem trouxe a carroça a carrega com o que sobrou (VillagerSystem.RuinFetch).
                p.Leg = CartLeg.Loading;
                p.LegSince = now;
                Set(e, p);
                SetManifest(e, RuinLoad(e));
                return;
            }
            if (p.CartAt == CartEnd.Post && p.Phase != OutpostPhase.Founded)
            {
                // Nobody lives there yet to unload it: the wait starts once the post is founded.
                if (p.Phase == OutpostPhase.Travelling) { p.LegSince = now; Set(e, p); return; }
                Outposts.CartHome(em, e);
                return;
            }
            bool done = CargoCount(e) == 0 || (!p.FoundingLoad && now - p.LegSince >= OutpostRules.LoadWait);
            if (!done) return;
            p.FoundingLoad = false;
            if (p.CartAt == CartEnd.Post)
            {
                p.Leg = CartLeg.Loading;
                p.LegSince = now;
                Set(e, p);
                SetManifest(e, BringBack(e));
                return;
            }
            p.Leg = CartLeg.Parked;
            p.Trip = 0;
            p.NextRoute = now;
            if (p.Phase == OutpostPhase.Ruin && p.Leftovers == RuinChoice.Fetch && Outposts.RuinLeft(em, e).Count > 0)
            {
                // F-016: ainda sobrou lá (não coube, ou a hora de carregar acabou): ela volta.
                p.Leg = CartLeg.Going;
                p.CartAt = CartEnd.Post;
                p.Trip = 1;
                p.Progress = 0f;
                p.NextRoute = now;
                em.GetBuffer<OutpostRoad>(e).Clear();
                Set(e, p);
                return;
            }
            if (p.Phase is OutpostPhase.Ruin or OutpostPhase.Lost)
            {
                p.Fetcher = Entity.Null;
                p.CartRetired = true;
                Set(e, p);
                Outposts.FreeCart(em, e);
                if (p.Phase == OutpostPhase.Lost) em.DestroyEntity(e);
                return;
            }
            Set(e, p);
        }

        /// <summary>F-016: o que a carroça leva da ruína: tudo o que sobrou nas pilhas, até onde cabe.</summary>
        List<(Item Item, int Count)> RuinLoad(Entity e)
        {
            EntityManager em = EntityManager;
            var load = new List<(Item Item, int Count)>();
            int room = Carts.Capacity(em, Get(e).Cart) - Outposts.Stacks(CargoList(e));
            foreach (var (item, count) in Outposts.RuinLeft(em, e))
            {
                int n = math.min(count, room * OutpostRules.StackSize);
                if (n <= 0) break;
                load.Add((item, n));
                room -= Outposts.Stacks(n);
            }
            return load;
        }

        List<(Item Item, int Count)> CargoList(Entity e)
        {
            var list = new List<(Item, int)>();
            foreach (OutpostCargo c in EntityManager.GetBuffer<OutpostCargo>(e, true)) list.Add((c.Item, c.Count));
            return list;
        }

        void Loading(Entity e, double now)
        {
            Outpost p = Get(e);
            bool done = ManifestCount(e) == 0 || now - p.LegSince >= OutpostRules.LoadWait;
            if (!done || now < p.HoldUntil) return; // EXTRA-4: chamada de volta, a linha espera
            EntityManager.GetBuffer<OutpostManifest>(e).Clear();
            if (p.CartAt == CartEnd.Post && p.Phase == OutpostPhase.Ruin && p.Leftovers == RuinChoice.Fetch && CargoCount(e) == 0
                && Outposts.RuinLeft(EntityManager, e).Count > 0)
            {
                // F-016: a hora passou sem nada na carroça (ninguém chegou às pilhas): ela volta e a
                // decisão volta para o jogador, em vez de ir e vir vazia.
                p.Leftovers = RuinChoice.Asked;
                ColonyLog.Post(EntityManager, $"Não deu para carregar nada em {Outposts.Name(EntityManager, e)}.", MessageKind.Work, p.Site);
            }
            if (p.CartAt == CartEnd.Village && CargoCount(e) == 0 && BringBackStacks(e) < OutpostRules.BringBackStacks)
            {
                // Nothing was put in after all: it stays.
                p.Leg = CartLeg.Parked;
                p.NextRoute = now + OutpostRules.RetryRoute;
                Set(e, p);
                return;
            }
            if (p.CartAt == CartEnd.Village)
            {
                Day(ref p, now);
                p.TripsToday++;
            }
            else if (p.Phase != OutpostPhase.Ruin) Cities.LoadTax(EntityManager, e); // H3-1: o cofre da cidade vai com a carga
            p.Leg = CartLeg.Going;
            p.CartAt = p.CartAt == CartEnd.Village ? CartEnd.Post : CartEnd.Village;
            p.Trip = (byte)(p.CartAt == CartEnd.Post ? 1 : 2);
            p.NextRoute = 0;
            p.BlockedSince = 0;
            EntityManager.GetBuffer<OutpostRoad>(e).Clear();
            Set(e, p);
        }

        static void Day(ref Outpost p, double now)
        {
            int day = (int)math.floor(now / WorldTime.DayLength);
            if (day == p.TripsDay) return;
            p.TripsDay = day;
            p.TripsToday = 0;
        }

        /// <summary>At the village: off when the post needs something or has plenty to send home
        /// (at most twice a day).</summary>
        void Parked(Entity e, double now)
        {
            Outpost p = Get(e);
            if (p.Phase != OutpostPhase.Founded || p.CartAt != CartEnd.Village || now < p.NextRoute || now < p.HoldUntil) return;
            EntityManager em = EntityManager;
            // EXTRA-8: não carrega o que não vai levar: espera o conserto (ou a ordem de ir assim mesmo).
            if (p.Cart != Entity.Null && em.Exists(p.Cart) && em.HasComponent<Cart>(p.Cart) && (em.GetComponentData<Cart>(p.Cart).Broken || CartCare.MustMend(em.GetComponentData<Cart>(p.Cart)))) return;
            Day(ref p, now);
            p.NextRoute = now + Step * 4;
            if (p.TripsToday >= OutpostRules.MostTripsPerDay) { Set(e, p); return; }
            List<(Item Item, int Count)> supply = Supply(e);
            if (supply.Count == 0 && BringBackStacks(e) < OutpostRules.BringBackStacks) { Set(e, p); return; }
            p.Leg = CartLeg.Loading;
            p.LegSince = now;
            Set(e, p);
            SetManifest(e, supply);
        }

        void SetManifest(Entity e, List<(Item Item, int Count)> load)
        {
            DynamicBuffer<OutpostManifest> manifest = EntityManager.GetBuffer<OutpostManifest>(e);
            manifest.Clear();
            foreach (var (item, count) in load) if (count > 0) manifest.Add(new OutpostManifest { Item = item, Count = count });
        }

        /// <summary>What the cart takes to the post by the rules: food up to so much a resident (the
        /// village keeping its reserve), a pick and an axe while the post has fewer than two, and
        /// whatever the post is to keep. As much as fits.</summary>
        public List<(Item Item, int Count)> Supply(Entity e) => Supply(EntityManager, e);

        public static List<(Item Item, int Count)> Supply(EntityManager em, Entity e)
        {
            Outpost p = em.GetComponentData<Outpost>(e);
            var load = new List<(Item Item, int Count)>();
            if (p.Phase != OutpostPhase.Founded || p.Place == Entity.Null) return load;
            ColonyStock post = Settlements.Stock(em, p.Place);
            ColonyStock village = Settlements.Stock(em, Settlements.Village(em));
            int stacks = 0;
            int Take(Item item, int count)
            {
                count = math.min(count, village.Get(item));
                count = math.min(count, (Carts.Capacity(em, em.GetComponentData<Outpost>(e).Cart) - stacks) * OutpostRules.StackSize);
                if (count <= 0) return 0;
                load.Add((item, count));
                village.Add(item, -count);
                stacks += Outposts.Stacks(count);
                return count;
            }
            int need = math.min(p.FoodPerResident * Outposts.Headcount(em, e) - post.Food, village.Food - OutpostRules.VillageFoodReserve);
            foreach (Item food in ItemCatalog.Foods)
            {
                if (need <= 0) break;
                need -= Take(food, need);
            }
            if (p.BringPickaxe && post.Get(Item.Pickaxe) + post.Get(Item.IronPickaxe) < OutpostRules.ToolsKept) Take(Item.Pickaxe, 1);
            if (p.BringAxe && post.Get(Item.Axe) + post.Get(Item.IronAxe) < OutpostRules.ToolsKept) Take(Item.Axe, 1);
            foreach (OutpostRule r in em.GetBuffer<OutpostRule>(e, true))
                if (r.Keep > post.Get(r.Item)) Take(r.Item, r.Keep - post.Get(r.Item));
            return load;
        }

        /// <summary>What goes home from the post: everything but food, tools, what is kept and what is marked to stay. As much as fits.</summary>
        public static List<(Item Item, int Count)> BringBack(EntityManager em, Entity e)
        {
            Outpost p = em.GetComponentData<Outpost>(e);
            var load = new List<(Item Item, int Count)>();
            if (p.Place == Entity.Null || !em.Exists(p.Place)) return load;
            ColonyStock post = Settlements.Stock(em, p.Place);
            int stacks = 0;
            for (int i = 0; i < ColonyStock.ItemCount; i++)
            {
                Item item = (Item)i;
                int have = post.Get(item);
                if (have <= 0) continue;
                OutpostRule rule = Outposts.RuleFor(em, e, item);
                if (!Outposts.Brought(rule)) continue;
                int count = math.min(have - rule.Keep, (Carts.Capacity(em, em.GetComponentData<Outpost>(e).Cart) - stacks) * OutpostRules.StackSize);
                if (count <= 0) continue;
                load.Add((item, count));
                stacks += Outposts.Stacks(count);
            }
            return load;
        }

        List<(Item Item, int Count)> BringBack(Entity e) => BringBack(EntityManager, e);

        int BringBackStacks(Entity e) => Outposts.Stacks(BringBack(e));

        /// <summary>
        /// A carroça da linha anda com um condutor (H2-2): parte com quem estiver livre perto dela (o
        /// fixado, se houver; a escolta vai junto), como um grupo (BASE-2) no passo de cada trecho, e
        /// abre os degraus de terra pelo caminho. Chegou: descarregam. Sem rota, tenta de novo mais
        /// tarde e, depois de um dia, volta com a carga. Orcs na estrada a param (Threat).
        /// </summary>
        void Drive(Entity e, double now)
        {
            EntityManager em = EntityManager;
            Outpost p = Get(e);
            if (p.LastTravel > now) p.LastTravel = now;
            bool fetching = p.Phase == OutpostPhase.Ruin && p.Leftovers == RuinChoice.Fetch; // F-016
            if (p.CartAt == CartEnd.Post && (p.Phase is OutpostPhase.Ruin or OutpostPhase.Lost) && !fetching)
            {
                Set(e, p);
                Outposts.CartHome(em, e);
                p = Get(e);
            }
            Entity cart = CartOf(e);
            p = Get(e);
            if (cart == Entity.Null)
            {
                p.RouteBlocked = true;
                Set(e, p);
                return;
            }
            Cart c = em.GetComponentData<Cart>(cart);
            p.CartCell = c.Cell;
            p.LastTravel = now;
            // Orcs na estrada: a emboscada é um encontro do grupo da carroça (H2-3, TravelSystem).
            if (c.Group != Entity.Null && em.Exists(c.Group) && em.HasComponent<TravelGroup>(c.Group))
            {
                TravelGroup t = em.GetComponentData<TravelGroup>(c.Group);
                p.RouteBlocked = t.Blocked;
                p.Progress = t.Progress;
                Set(e, p);
                return;
            }
            int3 target = p.CartAt == CartEnd.Post ? p.Site : p.Gate;
            int3 origin = p.CartAt == CartEnd.Post ? p.Gate : p.Site;
            if (em.HasComponent<CartArrived>(cart))
            {
                CartArrived arrived = em.GetComponentData<CartArrived>(cart);
                em.RemoveComponent<CartArrived>(cart);
                if (Near(arrived.Cell, target))
                {
                    if (p.CalledBack)
                    {
                        // EXTRA-4: chamada de volta: não é entrega nem ligação, e o imposto volta para o cofre.
                        p.CalledBack = false;
                        if (p.CartAt == CartEnd.Post) Cities.TaxBack(em, e);
                    }
                    else if (p.Phase != OutpostPhase.Ruin) Cities.OnCartArrived(em, e, p.CartAt == CartEnd.Village, CargoCount(e), now); // H3-1: entrega, ligação, imposto
                    em.GetBuffer<OutpostRoad>(e).Clear();
                    p.RouteBlocked = false;
                    p.BlockedSince = 0;
                    p.Leg = CartLeg.Unloading;
                    p.LegSince = now;
                    p.Trip = 0;
                    Set(e, p);
                    return;
                }
                if (Near(arrived.Cell, origin))
                {
                    // Não saiu (sem rota) ou voltou: tenta de novo mais tarde; depois de um dia, desiste.
                    Blocked(ref p, now);
                    Set(e, p);
                    return;
                }
                // Parada no caminho (o condutor caiu): fica ali; alguém vem buscá-la (CartSystem).
            }
            if (c.Broken || CartCare.MustMend(c))
            {
                // EXTRA-8: quebrada, espera uma ordem ou o Engenheiro; sem aguentar a viagem, o conserto.
                p.RouteBlocked = true;
                Set(e, p);
                return;
            }
            if (now < p.NextRoute) { Set(e, p); return; }
            p.NextRoute = now + OutpostRules.RetryRoute;
            Set(e, p);
            // A escolta da carroça (H2-3) vai junto: Carts.Go a acrescenta. F-016: à ruína e de volta,
            // com quem foi mandado buscar (escolhido na saída da vila: o condutor dela).
            List<Entity> crew = p.Phase == OutpostPhase.Ruin && Carts.CanDrive(em, p.Fetcher) ? new List<Entity> { p.Fetcher } : null;
            if (Carts.Go(em, cart, target, crew, e, TravelErrand.None, Outposts.Name(em, e), out Entity group, out string why))
            {
                p = Get(e);
                p.RouteBlocked = false;
                p.Progress = 0;
                if (fetching && p.CartAt == CartEnd.Post && group != Entity.Null && em.Exists(group) && em.GetBuffer<TravelMember>(group).Length > 0)
                    p.Fetcher = em.GetBuffer<TravelMember>(group)[0].Member;
                Set(e, p);
                return;
            }
            p = Get(e);
            p.RouteBlocked = true;
            if (p.BlockedSince <= 0) p.BlockedSince = now;
            Set(e, p);
            if (why != null && (!_toldWhy.TryGetValue(e, out string told) || told != why))
            {
                _toldWhy[e] = why;
                ColonyLog.Post(em, $"A carroça de {Outposts.Name(em, e)} não partiu: {why}.", MessageKind.Danger, c.Cell);
            }
        }

        static bool Near(int3 a, int3 b) => math.distance((float3)a, (float3)b) <= OutpostRules.ArriveReach;

        /// <summary>A carroça da linha; uma livre da vila se ela ainda não tem (save antigo, carroça desfeita).</summary>
        Entity CartOf(Entity e)
        {
            EntityManager em = EntityManager;
            Outpost p = Get(e);
            if (p.Cart != Entity.Null && em.Exists(p.Cart) && em.HasComponent<Cart>(p.Cart)) return p.Cart;
            Entity free = Carts.Free(em, p.Gate);
            if (free == Entity.Null) return Entity.Null;
            Carts.Claim(em, free, e);
            p.Cart = free;
            Set(e, p);
            return free;
        }

        /// <summary>No road: try again later; after a day, back where it came from with its load.</summary>
        void Blocked(ref Outpost p, double now)
        {
            p.RouteBlocked = true;
            p.NextRoute = now + OutpostRules.RetryRoute;
            if (p.BlockedSince <= 0) { p.BlockedSince = now; return; }
            if (now - p.BlockedSince < OutpostRules.BlockedPatience) return;
            p.BlockedSince = 0;
            p.CartAt = p.CartAt == CartEnd.Post ? CartEnd.Village : CartEnd.Post;
            p.Trip = (byte)(p.CartAt == CartEnd.Post ? 1 : 2);
            p.NextRoute = now;
            ColonyLog.Post(EntityManager, "A carroça do posto ficou um dia sem caminho e volta com a carga.", MessageKind.Danger, p.CartCell);
        }
    }
}
