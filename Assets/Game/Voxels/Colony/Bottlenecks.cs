using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>What a line of "O que está travando" is about (H3-5 A), most serious first.</summary>
    public enum BottleneckKind : byte
    {
        NoFood,
        NoBed,
        SiteStopped,
        OrdersStopped,
        Idle,
        NoPlace,
        CartStopped,
        PenNoCouple,
        PastureEnding,
        /// <summary>H3-1: uma cidade que não está ligada à capital.</summary>
        CityUnlinked,
        /// <summary>H4-3: gente gelando (Calor abaixo de 25) num lugar.</summary>
        Freezing,
        /// <summary>H4-6: "Lava a N blocos de [construção]".</summary>
        LavaNear,
        /// <summary>H4-4: "A mancha chega a [lugar] em N dias" (10 ou menos, um assentamento ou uma lavoura).</summary>
        BlightNear,
        /// <summary>H4-7: "Lava a N blocos de [lugar]" (a frente da erupção chegando a um assentamento).</summary>
        LavaComing,
        /// <summary>H4-7: "Cinza sobre a lavoura por N dias".</summary>
        AshOnCrops,
        /// <summary>H3-5 C: a carga que há mais tempo espera alguém carregar.</summary>
        WaitingLoad,
        /// <summary>H3-5 B: um item de consumo que dura menos de 2 dias.</summary>
        RunningOut,
        /// <summary>EXTRA-8: a carroça quebrada, a que não aguenta a viagem, e a falta de Engenheiro para ela.</summary>
        CartWorn = 17,
        /// <summary>EXTRA-7: um animal comprado amarrado, sem cercado que o receba. (17 é da carroça gasta, EXTRA-8.)</summary>
        AnimalTied = 18,
    }

    /// <summary>
    /// H3-5 A, na colônia e no save: desde quando uma coisa está parada (At), ou até quando uma linha
    /// está silenciada. A chave é estável entre jogos carregados (lugar e célula, nunca a entidade).
    /// </summary>
    [InternalBufferCapacity(0)]
    public struct StuckTime : IBufferElementData
    {
        public FixedString128Bytes Key;
        public double At;
        public bool Silenced;
    }

    /// <summary>One line of the panel: what is stuck, where, and what a click on it goes to.</summary>
    public struct Bottleneck
    {
        public BottleneckKind Kind;
        /// <summary>The settlement it is in (the village or an outpost's place).</summary>
        public Entity Place;
        public string Title, Detail;
        public bool Grave;
        /// <summary>Where a click takes the camera (HasSpot), and the thing it is about (a site, a pen, an outpost).</summary>
        public int3 Spot;
        public bool HasSpot;
        public Entity Target;
        public Item Item;
        /// <summary>Same problem, same place: the same key (silencing goes by it).</summary>
        public string Key;
    }

    /// <summary>The panel's numbers (H3-5 A).</summary>
    public static class BottleneckRules
    {
        /// <summary>Quanto a conta da hora ocupa de um quadro antes de deixar o resto para o próximo (ms).</summary>
        public const double SliceMs = 0.75;
        /// <summary>Food for less than this many days in a place.</summary>
        public const float FoodDays = 2f;
        /// <summary>A site not getting on for this long (days).</summary>
        public const float SiteDays = 1f;
        /// <summary>An order stopped, an item with no place, a cart held: this long (hours).</summary>
        public const float OrderHours = 6f, NoPlaceHours = 6f, CartHours = 6f;
        /// <summary>A load waiting for someone to carry it: this long (hours).</summary>
        public const float WaitingHours = 12f;
        /// <summary>Idle for the same reason: this many (5 with nothing to do).</summary>
        public const int IdleSame = 3, IdleNoWork = 5;
        /// <summary>A line silenced by the player stays away this many days.</summary>
        public const float SilenceDays = 3f;
        /// <summary>The panel is worked out again once an hour of the game (and when it opens).</summary>
        public const float EveryHours = 1f;
    }

    /// <summary>
    /// "O que está travando" (H3-5 A, Gargalos B chosen on 19/12): worked out once an hour of the
    /// game from what the game already keeps (no simulation of its own). Things that must last a
    /// while before they count (a site, an order, an item on the ground, a cart) are timed from
    /// when they were first seen stuck; the times and the silenced lines are the colony's
    /// (StuckTime) and go in the save.
    /// </summary>
    public sealed class Bottlenecks
    {
        /// <summary>H4-6: a distância (em blocos, a maior das três) até a lava mais perto, até reach; int.MaxValue sem lava.</summary>
        public static int LavaDistance(in NativeHashMap<int3, LavaCell> lava, int3 at, int reach)
        {
            if (!Lava.Near(lava, at, at, reach)) return int.MaxValue;
            int best = int.MaxValue;
            for (int y = -reach; y <= reach; y++)
            for (int z = -reach; z <= reach; z++)
            for (int x = -reach; x <= reach; x++)
            {
                int d = math.max(math.abs(x), math.max(math.abs(y), math.abs(z)));
                if (d >= best || !lava.TryGetValue(at + new int3(x, y, z), out LavaCell c) || c.Amount < LavaRules.Present) continue;
                best = d;
            }
            return best;
        }

        public readonly List<Bottleneck> Lines = new List<Bottleneck>();
        /// <summary>As que estão sendo contadas agora, em fatias; os lugares e a gente delas.</summary>
        readonly List<Bottleneck> _next = new List<Bottleneck>();
        IEnumerator<bool> _steps;
        List<Entity> _places;
        Dictionary<Entity, List<Entity>> _people;
        /// <summary>Uma conta em fatias está no meio.</summary>
        public bool Working => _steps != null;
        /// <summary>O tempo de cada fatia (com 0, um passo por chamada: a medida de cada um).</summary>
        public double SliceMs = BottleneckRules.SliceMs;
        /// <summary>Os tempos lidos da colônia, enquanto as linhas são refeitas.</summary>
        readonly Dictionary<string, double> _since = new Dictionary<string, double>();
        EntityManager _em;
        ulong _world;
        double _workedAt = double.NegativeInfinity;

        /// <summary>Quando as linhas foram refeitas (segundos do mundo).</summary>
        public double WorkedAt => double.IsNegativeInfinity(_workedAt) ? 0 : _workedAt;

        static double Hour => WorldTime.DayLength / 24.0;

        /// <summary>The lines not silenced.</summary>
        public int Count
        {
            get
            {
                int n = 0;
                foreach (Bottleneck b in Lines) if (!IsSilenced(b.Key)) n++;
                return n;
            }
        }

        double _now;

        /// <summary>Uma chave no tamanho que se guarda.</summary>
        public static FixedString128Bytes KeyOf(string key)
        {
            var fixedKey = new FixedString128Bytes();
            fixedKey.CopyFromTruncated(key);
            return fixedKey;
        }

        public bool IsSilenced(string key)
        {
            if (_world == 0) return false;
            Entity colony = Colony.Ensure(_em);
            if (!_em.HasBuffer<StuckTime>(colony)) return false;
            FixedString128Bytes wanted = KeyOf(key);
            foreach (StuckTime t in _em.GetBuffer<StuckTime>(colony, true))
                if (t.Silenced && t.At > _now && t.Key.Equals(wanted)) return true;
            return false;
        }

        public void Silence(string key)
        {
            if (_world == 0) return;
            DynamicBuffer<StuckTime> times = Times();
            FixedString128Bytes wanted = KeyOf(key);
            for (int i = times.Length - 1; i >= 0; i--) if (times[i].Silenced && times[i].Key.Equals(wanted)) times.RemoveAt(i);
            times.Add(new StuckTime { Key = wanted, At = _now + BottleneckRules.SilenceDays * WorldTime.DayLength, Silenced = true });
        }

        DynamicBuffer<StuckTime> Times()
        {
            Entity colony = Colony.Ensure(_em);
            return _em.HasBuffer<StuckTime>(colony) ? _em.GetBuffer<StuckTime>(colony) : _em.AddBuffer<StuckTime>(colony);
        }

        /// <summary>Forget the lines (a new or loaded game; its times are the colony's).</summary>
        public void Reset()
        {
            Lines.Clear();
            _steps = null;
            _workedAt = double.NegativeInfinity;
        }

        /// <summary>
        /// Work the lines out again if an hour of the game went by: aos poucos, cada chamada por
        /// BottleneckRules.SliceMs no máximo (mais o resto do passo em que está). Com force, tudo agora (a aba aberta).
        /// </summary>
        public void Refresh(EntityManager em, bool force = false)
        {
            Entity colony = Colony.Ensure(em);
            if (!em.HasComponent<WorldTime>(colony)) return;
            double now = em.GetComponentData<WorldTime>(colony).Seconds;
            if (now < _workedAt || _world != em.WorldUnmanaged.SequenceNumber) Reset(); // the clock went back, or another world: another game
            _em = em;
            _world = em.WorldUnmanaged.SequenceNumber;
            _now = now;
            if (_steps != null && !StillThere(em)) { _steps = null; _workedAt = double.NegativeInfinity; } // um lugar acabou no meio: do começo
            if (force || (_steps == null && now - _workedAt >= BottleneckRules.EveryHours * Hour))
            {
                _workedAt = now;
                _steps = Work(em, now);
            }
            if (_steps == null) return;
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            while (_steps.MoveNext())
                if (!force && (System.Diagnostics.Stopwatch.GetTimestamp() - start) * 1000.0 / System.Diagnostics.Stopwatch.Frequency >= SliceMs) return;
            _steps = null;
        }

        /// <summary>Entre uma fatia e outra: tira quem não existe mais. Falso se um dos lugares sumiu.</summary>
        bool StillThere(EntityManager em)
        {
            if (_places == null || _people == null) return true;
            foreach (Entity p in _places) if (!em.Exists(p)) return false;
            foreach (List<Entity> list in _people.Values) list.RemoveAll(v => !em.Exists(v) || !em.HasComponent<Villager>(v));
            return true;
        }

        /// <summary>How long this has been so (first seen now when new).</summary>
        double Lasting(string key, double now, HashSet<string> seen)
        {
            seen.Add(key);
            if (!_since.TryGetValue(key, out double since)) _since[key] = since = now;
            return now - since;
        }

        /// <summary>
        /// A conta inteira, em fatias: cada parada é um ponto em que ela pode seguir em outro quadro (o que vem antes
        /// já virou linha). As linhas novas só aparecem no fim, todas juntas.
        /// </summary>
        IEnumerator<bool> Work(EntityManager em, double now)
        {
            _next.Clear();
            var seen = new HashSet<string>();
            _since.Clear();
            DynamicBuffer<StuckTime> kept = Times();
            for (int i = kept.Length - 1; i >= 0; i--)
            {
                if (!kept[i].Silenced) _since[kept[i].Key.ToString()] = kept[i].At;
                else if (kept[i].At <= now) kept.RemoveAt(i);
            }
            var map = new SettlementMap();
            map.Refresh(em);
            Entity village = map.Village;
            var places = new List<Entity> { village };
            for (int i = 0; i < map.OutpostCount; i++) places.Add(map.Outpost(i));
            _places = places;

            // The people of each place: grown-ups at home (not on the road, not held by the orcs).
            var people = new Dictionary<Entity, List<Entity>>();
            _people = people;
            foreach (Entity p in places) people[p] = new List<Entity>();
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<Villager>(), ComponentType.ReadOnly<VillagerBody>()))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity v in all)
                {
                    if (em.GetComponentData<Villager>(v).IsTrader || em.HasComponent<Captive>(v)) continue;
                    Entity home = Settlements.HomeOf(em, v);
                    if (home == Entity.Null || !people.ContainsKey(home)) continue;
                    people[home].Add(v);
                }

            yield return true;
            // 1. Food for less than two days.
            foreach (Entity place in places)
            {
                int eaters = people[place].Count;
                if (eaters == 0) continue;
                ColonyStock stock = Settlements.Stock(em, place);
                float meals = 0f;
                foreach (Item food in ItemCatalog.Foods) meals += stock.Get(food) * ItemCatalog.FoodValue(food);
                float days = meals / eaters / VillagerRules.FoodPerDay;
                if (days >= BottleneckRules.FoodDays) continue;
                string name = Settlements.Name(em, place);
                _next.Add(new Bottleneck
                {
                    Kind = BottleneckKind.NoFood, Place = place, Grave = true, Item = Item.Bread,
                    Title = "Falta comida", Detail = days > 0f ? $"{name} · {Days(days)}" : $"{name} · sem estoque", Key = Key("comida", place),
                });
            }

            yield return true;
            // 2. Grown-ups without a bed of their own.
            var bedded = new HashSet<int>();
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<BedOwner>(), ComponentType.ReadOnly<MechanicalPart>()))
            using (var beds = q.ToComponentDataArray<BedOwner>(Allocator.Temp))
                foreach (BedOwner b in beds) if (b.OwnerId != 0) bedded.Add(b.OwnerId);
            foreach (Entity place in places)
            {
                int n = 0;
                Entity first = Entity.Null;
                foreach (Entity v in people[place])
                {
                    if (Families.IsChild(em, v) || bedded.Contains(em.GetComponentData<Villager>(v).Id)) continue;
                    if (n++ == 0) first = v;
                }
                if (n == 0) continue;
                _next.Add(new Bottleneck
                {
                    Kind = BottleneckKind.NoBed, Place = place, Grave = true, Item = Item.Bed,
                    Title = $"{n} sem cama", Detail = Settlements.Name(em, place), Key = Key("cama", place),
                    Spot = em.GetComponentData<VillagerBody>(first).Feet, HasSpot = true, Target = first,
                });
            }

            yield return true;
            // 3. Sites that have not got on for a day.
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<ConstructionSite>(), ComponentType.ReadOnly<BuildTask>()))
            using (var sites = q.ToEntityArray(Allocator.Temp))
                foreach (Entity site in sites)
                {
                    ConstructionSite s = em.GetComponentData<ConstructionSite>(site);
                    if (s.Draft || s.Paused || s.Status == SiteStatus.Complete) continue;
                    DynamicBuffer<BuildTask> tasks = em.GetBuffer<BuildTask>(site, true);
                    string id = SiteKey(s, tasks);
                    double still = Lasting(id + ":" + s.Remaining, now, seen); // avançou: outra chave, o tempo recomeça
                    if (still < BottleneckRules.SiteDays * WorldTime.DayLength) continue;
                    int3 at = s.Status == SiteStatus.Blocked && s.Reason != BlockReason.None ? s.ReasonVoxel : tasks.Length > 0 ? tasks[0].Voxel : int3.zero;
                    Entity place = map.Of(at);
                    string why = s.Status == SiteStatus.Blocked && s.Reason != BlockReason.None ? ConstructionSite.ReasonText(s.Reason) : "sem avançar";
                    int days = (int)math.floor(still / WorldTime.DayLength);
                    _next.Add(new Bottleneck
                    {
                        Kind = BottleneckKind.SiteStopped, Place = place, Target = site,
                        Title = "Obra parada: " + SiteName(em, site, s), Detail = $"{why} · há {days} {(days == 1 ? "dia" : "dias")}",
                        Spot = at, HasSpot = tasks.Length > 0, Key = id,
                    });
                }
            // As obras de caminho fora da vila a que a carroça não chega: esperam o terreno mudar.
            foreach (Entity w in RoadWorks.All(em))
            {
                RoadWork rw = em.GetComponentData<RoadWork>(w);
                if (rw.Done || !rw.NoWay) continue;
                _next.Add(new Bottleneck
                {
                    Kind = BottleneckKind.SiteStopped, Place = village, Title = "Obra parada: " + RoadWorks.Name(rw.Kind),
                    Detail = "a carroça não tem caminho até lá", Spot = rw.Stand, HasSpot = true, Key = "obra-de-caminho:" + rw.Id,
                });
            }

            yield return true;
            // 4. Orders stopped for six hours, by place, with the commonest reason.
            var orders = new Dictionary<Entity, Dictionary<string, int>>();
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<ProductionOrder>()))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                {
                    ProductionOrder o = em.GetComponentData<ProductionOrder>(e);
                    string why = o.Blocked.ToString();
                    if (o.Finished || o.Paused || why.Length == 0) continue;
                    Entity place = o.Settlement != Entity.Null && people.ContainsKey(o.Settlement) ? o.Settlement : village;
                    if (Lasting(Key("pedido:" + o.Recipe + ":" + o.Sequence, place), now, seen) < BottleneckRules.OrderHours * Hour) continue;
                    if (!orders.TryGetValue(place, out var reasons)) orders[place] = reasons = new Dictionary<string, int>();
                    reasons.TryGetValue(why, out int n);
                    reasons[why] = n + 1;
                }
            foreach (var pair in orders)
            {
                int total = 0;
                foreach (int n in pair.Value.Values) total += n;
                _next.Add(new Bottleneck
                {
                    Kind = BottleneckKind.OrdersStopped, Place = pair.Key,
                    Title = total == 1 ? "1 pedido parado" : $"{total} pedidos parados", Detail = Commonest(pair.Value),
                    Key = Key("pedidos", pair.Key),
                });
            }

            yield return true;
            // 5. Idle: three for the same reason, or five with nothing to do.
            foreach (Entity place in places)
            {
                var reasons = new Dictionary<IdleReason, int>();
                foreach (Entity v in people[place])
                {
                    if (Families.IsChild(em, v) || !em.HasComponent<VillagerStatus>(v)) continue;
                    IdleReason r = em.GetComponentData<VillagerStatus>(v).Shown;
                    if (r == IdleReason.None) continue;
                    reasons.TryGetValue(r, out int n);
                    reasons[r] = n + 1;
                }
                IdleReason worst = IdleReason.None;
                int most = 0, idle = 0;
                foreach (var pair in reasons)
                {
                    bool counts = pair.Key == IdleReason.NoWork ? pair.Value >= BottleneckRules.IdleNoWork : pair.Value >= BottleneckRules.IdleSame;
                    if (!counts) continue;
                    idle += pair.Value;
                    if (pair.Value > most || (pair.Value == most && worst == IdleReason.NoWork)) { most = pair.Value; worst = pair.Key; }
                }
                if (idle == 0) continue;
                _next.Add(new Bottleneck
                {
                    Kind = BottleneckKind.Idle, Place = place,
                    Title = $"{idle} à toa", Detail = IdleReasons.Name(worst), Key = Key("toa", place),
                });
            }

            yield return true;
            // 6. Things on the ground with no pile that takes them, for six hours.
            var piles = new List<(Stockpile pile, Entity e, Entity place)>();
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<Stockpile>(), ComponentType.ReadOnly<StockpileSlot>()))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                {
                    Stockpile sp = em.GetComponentData<Stockpile>(e);
                    piles.Add((sp, e, map.Of(sp.Min)));
                }
            var ground = new Dictionary<(Entity place, Item item), (int count, int3 at)>();
            var full = new HashSet<(Entity place, Item item)>();
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<GroundItem>()))
            using (var all = q.ToComponentDataArray<GroundItem>(Allocator.Temp))
                foreach (GroundItem g in all)
                {
                    if (g.ReservedBy != Entity.Null) continue;
                    Entity place = map.Of(g.Cell);
                    if (!people.ContainsKey(place)) continue;
                    var key = (place, g.Item);
                    ground.TryGetValue(key, out var had);
                    ground[key] = (had.count + g.Count, had.count == 0 ? g.Cell : had.at);
                }
            foreach (var pair in ground)
            {
                bool room = false;
                foreach ((Stockpile sp, Entity e, Entity place) in piles)
                {
                    if (place != pair.Key.place || !sp.Accepts(pair.Key.item)) continue;
                    if (StockpileOps.SlotFor(em.GetBuffer<StockpileSlot>(e, true), pair.Key.item, sp.PerSlot) >= 0) { room = true; break; }
                }
                if (room) continue;
                string key = Key("chao:" + (int)pair.Key.item, pair.Key.place);
                full.Add(pair.Key);
                if (Lasting(key, now, seen) < BottleneckRules.NoPlaceHours * Hour) continue;
                _next.Add(new Bottleneck
                {
                    Kind = BottleneckKind.NoPlace, Place = pair.Key.place, Item = pair.Key.item,
                    Title = $"{ItemCatalog.Name(pair.Key.item)} sem lugar", Detail = $"{pair.Value.count} no chão · {Settlements.Name(em, pair.Key.place)}",
                    Spot = pair.Value.at, HasSpot = true, Key = key,
                });
            }

            yield return true;
            Waiting(em, now, seen, map, people, piles, full);
            yield return true;
            RunningOut(em, places, people);

            yield return true;
            // 7. An outpost's cart held on its way for six hours.
            foreach (Entity post in Outposts.All(em))
            {
                Outpost p = em.GetComponentData<Outpost>(post);
                if (p.Phase != OutpostPhase.Founded || p.CartRetired || !p.RouteBlocked) continue;
                if (p.Cart != Entity.Null && em.Exists(p.Cart) && em.HasComponent<Cart>(p.Cart) && (em.GetComponentData<Cart>(p.Cart).Broken || CartCare.MustMend(em.GetComponentData<Cart>(p.Cart)))) continue; // CartWorn diz
                string key = "carroca:" + At(p.Site);
                if (Lasting(key, now, seen) < BottleneckRules.CartHours * Hour) continue;
                Entity place = p.Place != Entity.Null && people.ContainsKey(p.Place) ? p.Place : village;
                _next.Add(new Bottleneck
                {
                    Kind = BottleneckKind.CartStopped, Place = place, Target = post,
                    Title = "Carroça parada: " + Outposts.CartStatus(p), Detail = Outposts.Name(em, post),
                    Spot = p.CartCell, HasSpot = true, Key = key,
                });
            }

            // EXTRA-8: a carroça quebrada, a que espera conserto para partir, e a falta de quem conserte.
            bool engineer = Engineers.Any(em);
            foreach (Entity cart in Carts.All(em))
            {
                Cart c = em.GetComponentData<Cart>(cart);
                bool must = CartCare.MustMend(c), worn = CartCare.State(c) < c.Keep;
                if (!c.Broken && !must && !(worn && !engineer)) continue;
                string name = CartCare.NameOf(em, cart);
                name = char.ToUpperInvariant(name[0]) + name.Substring(1);
                int left = c.Broken ? c.SeenPiles : 0;
                _next.Add(new Bottleneck
                {
                    Kind = BottleneckKind.CartWorn, Place = c.Owner != Entity.Null && em.Exists(c.Owner) && em.HasComponent<Outpost>(c.Owner) && people.ContainsKey(em.GetComponentData<Outpost>(c.Owner).Place) ? em.GetComponentData<Outpost>(c.Owner).Place : village,
                    Target = cart, Grave = c.Broken, Spot = c.Cell, HasSpot = true, Key = "conserto:" + c.Id,
                    Title = c.Broken ? name + " está quebrada na estrada" : must ? name + " precisa de conserto" : "Sem Engenheiro para a carroça",
                    Detail = c.Broken ? $"{left} {(left == 1 ? "pilha" : "pilhas")} nela" : must && !engineer ? "Sem Engenheiro" : $"estado {CartCare.Shown(c)}",
                });
            }

            // H3-1: a cidade desligada (sem prefeito, tomada, ou sem carroça há 3 dias).
            foreach (Entity post in Cities.All(em))
            {
                Outpost p = em.GetComponentData<Outpost>(post);
                if (Cities.Linked(em, post, now, out string why)) continue;
                Entity place = p.Place != Entity.Null && people.ContainsKey(p.Place) ? p.Place : village;
                _next.Add(new Bottleneck
                {
                    Kind = BottleneckKind.CityUnlinked, Place = place, Target = post, Grave = true,
                    Title = "Cidade desligada: " + why, Detail = Outposts.Name(em, post),
                    Spot = p.Site, HasSpot = true, Key = "cidade:" + At(p.Site),
                });
            }

            yield return true;
            // H4-3: "[N] gelando em [lugar]" (Calor abaixo de 25, e a hipotermia).
            foreach (Entity place in places)
            {
                int n = 0;
                Entity first = Entity.Null;
                foreach (Entity v in people[place])
                {
                    if (!em.HasComponent<Warmth>(v) || Frost.Band(em.GetComponentData<Warmth>(v).Value) < WarmthBand.Freezing) continue;
                    if (n++ == 0) first = v;
                }
                if (n == 0) continue;
                string name = Settlements.Name(em, place);
                _next.Add(new Bottleneck
                {
                    Kind = BottleneckKind.Freezing, Place = place, Grave = true, Target = first,
                    Title = $"{n} gelando", Detail = name, Key = Key("gelando", place),
                    Spot = em.GetComponentData<VillagerBody>(first).Feet, HasSpot = true,
                });
            }

            yield return true;
            // H4-6: "Lava a N blocos de [construção]" (obras e casas, e as peças de madeira).
            if (Lava.TryState(em, out LavaState lava) && lava.Cells.Count > 0)
            {
                using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<ConstructionSite>(), ComponentType.ReadOnly<BuildTask>()))
                using (var sites = q.ToEntityArray(Allocator.Temp))
                    foreach (Entity site in sites)
                    {
                        ConstructionSite s = em.GetComponentData<ConstructionSite>(site);
                        if (s.Draft) continue;
                        DynamicBuffer<BuildTask> tasks = em.GetBuffer<BuildTask>(site, true);
                        int best = int.MaxValue;
                        int3 at = default;
                        for (int i = 0; i < tasks.Length; i += math.max(1, tasks.Length / 32))
                        {
                            int d = LavaDistance(lava.Cells, tasks[i].Voxel, LavaRules.HouseFireReach);
                            if (d < best) { best = d; at = tasks[i].Voxel; }
                        }
                        if (best == int.MaxValue) continue;
                        _next.Add(new Bottleneck
                        {
                            Kind = BottleneckKind.LavaNear, Place = map.Of(at), Target = site, Grave = best <= LavaRules.BurnReach,
                            Title = $"Lava a {best} {(best == 1 ? "bloco" : "blocos")} de {SiteName(em, site, s)}", Detail = Settlements.Name(em, map.Of(at)),
                            Spot = at, HasSpot = true, Key = "lava:" + SiteKey(s, tasks),
                        });
                    }
                using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<MechanicalPart>()))
                using (var parts = q.ToEntityArray(Allocator.Temp))
                    foreach (Entity e in parts)
                    {
                        MechanicalPart p = em.GetComponentData<MechanicalPart>(e);
                        if (!Fire.Wooden(p)) continue;
                        int d = LavaDistance(lava.Cells, p.Anchor, LavaRules.HouseFireReach);
                        if (d == int.MaxValue) continue;
                        _next.Add(new Bottleneck
                        {
                            Kind = BottleneckKind.LavaNear, Place = map.Of(p.Anchor), Target = e, Grave = d <= LavaRules.BurnReach,
                            Title = $"Lava a {d} {(d == 1 ? "bloco" : "blocos")} de {PartCatalog.Name(p.Kind)}", Detail = Settlements.Name(em, map.Of(p.Anchor)),
                            Spot = p.Anchor, HasSpot = true, Key = "lava:" + At(p.Anchor),
                        });
                    }
            }

            yield return true;
            // H4-4: "A mancha chega a [lugar] em N dias", com 10 dias ou menos para um assentamento ou uma lavoura.
            if (Swamps.Has(em) && Swamps.Exists(em) && !Swamps.Of(em).HeartDead)
            {
                using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<Settlement>()))
                using (var swampPlaces = q.ToEntityArray(Allocator.Temp))
                    foreach (Entity place in swampPlaces)
                    {
                        int3 c = em.GetComponentData<Settlement>(place).Centre;
                        int days = Swamps.DaysTo(em, new float2(c.x + 0.5f, c.z + 0.5f));
                        if (days < 1 || days > SwampRules.WarnDays) continue;
                        string name = Settlements.Name(em, place);
                        _next.Add(new Bottleneck
                        {
                            Kind = BottleneckKind.BlightNear, Place = place, Grave = days <= SwampRules.WarnDays / 2, Target = place,
                            Title = $"A mancha chega a {name} em {days} {(days == 1 ? "dia" : "dias")}", Detail = name, Spot = c, HasSpot = true, Key = Key("mancha", place),
                        });
                    }
                using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<Field>()))
                using (var fields = q.ToEntityArray(Allocator.Temp))
                    foreach (Entity f in fields)
                    {
                        Field field = em.GetComponentData<Field>(f);
                        float2 mid = new float2(field.Min.x + field.Size.x * 0.5f, field.Min.z + field.Size.y * 0.5f);
                        int days = Swamps.DaysTo(em, mid);
                        if (days < 1 || days > SwampRules.WarnDays) continue;
                        Entity place = map.Of(field.Min);
                        _next.Add(new Bottleneck
                        {
                            Kind = BottleneckKind.BlightNear, Place = place, Grave = days <= SwampRules.WarnDays / 2, Target = f,
                            Title = $"A mancha chega à lavoura em {days} {(days == 1 ? "dia" : "dias")}", Detail = Settlements.Name(em, place),
                            Spot = field.Min, HasSpot = true, Key = "mancha:" + At(field.Min),
                        });
                    }
            }

            yield return true;
            // H4-7: a frente da lava da erupção chegando a um assentamento; a cinza sobre a lavoura.
            if (WorldEvents.In(em, WorldEventKind.Eruption, WorldEventPhase.Event))
            {
                using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Settlement>());
                using var lavaPlaces = q.ToEntityArray(Allocator.Temp);
                foreach (Entity place in lavaPlaces)
                {
                    int3 c = place == village && em.HasComponent<ColonyBanner>(village) ? em.GetComponentData<ColonyBanner>(village).Cell : em.GetComponentData<Settlement>(place).Centre;
                    float d = Eruption.LavaDistance(em, new float2(c.x + 0.5f, c.z + 0.5f));
                    if (d < 0f || d > WorldEventRules.LavaWarnReach) continue;
                    int n = (int)math.round(d);
                    string name = Settlements.Name(em, place);
                    _next.Add(new Bottleneck
                    {
                        Kind = BottleneckKind.LavaComing, Place = place, Grave = d <= WorldEventRules.LavaWarnReach / 2f, Target = place,
                        Title = $"Lava a {n} {(n == 1 ? "bloco" : "blocos")} de {name}", Detail = name, Spot = c, HasSpot = true, Key = Key("lava-erupcao", place),
                    });
                }
            }
            if (Eruption.SlowsCrops(em, now, out float2 volcano))
            {
                double ends = Eruption.Of(em).AshSlowUntil;
                int ashDays = WorldEvents.DaysTo(now, ends);
                using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Field>());
                using var ashFields = q.ToEntityArray(Allocator.Temp);
                foreach (Entity f in ashFields)
                {
                    Field field = em.GetComponentData<Field>(f);
                    float2 mid = new float2(field.Min.x + field.Size.x * 0.5f, field.Min.z + field.Size.y * 0.5f);
                    if (math.distance(mid, volcano) > WorldEventRules.AshRadius) continue;
                    Entity place = map.Of(field.Min);
                    _next.Add(new Bottleneck
                    {
                        Kind = BottleneckKind.AshOnCrops, Place = place, Target = f,
                        Title = $"Cinza sobre a lavoura por {ashDays} {(ashDays == 1 ? "dia" : "dias")}", Detail = Settlements.Name(em, place),
                        Spot = field.Min, HasSpot = true, Key = "cinza:" + At(field.Min),
                    });
                }
            }

            // EXTRA-7: o animal comprado que não tem para onde ir, um por espécie e lugar.
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<Animal>(), ComponentType.ReadOnly<AnimalDelivery>()))
            using (var all = q.ToEntityArray(Allocator.Temp))
            {
                var told = new HashSet<(AnimalKind, Entity)>();
                foreach (Entity e in all)
                {
                    if (em.GetComponentData<AnimalDelivery>(e).Stage != DeliveryStage.Tied || AnimalRoad.PenFor(em, e) != Entity.Null) continue;
                    Animal a = em.GetComponentData<Animal>(e);
                    Entity place = map.Of(a.Position);
                    if (!told.Add((a.Kind, place))) continue;
                    AnimalSpecies species = AnimalSheets.Of(a.Kind);
                    _next.Add(new Bottleneck
                    {
                        Kind = BottleneckKind.AnimalTied, Place = place, Target = e, Title = $"{species.NounOf(a).Name} sem {species.PenName.ToLowerInvariant()}",
                        Detail = "Espera vaga num cercado", Spot = (int3)math.floor(a.Position), HasSpot = true, Key = Key("amarrado:" + a.Kind, place),
                    });
                }
            }

            yield return true;
            // 8. Pens with no couple, and pasture running out (EXTRA-1).
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<Pen>()))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity pen in all)
                {
                    Pen p = em.GetComponentData<Pen>(pen);
                    HerdCount herd = HerdCount.Of(em, pen);
                    var at = (int3)math.floor(p.Centre);
                    Entity place = map.Of(p.Centre);
                    string name = AnimalSheets.Of(p.Kind).PenName;
                    // Vazio e sem ninguém conhecido que venda, não há o que destravar (EXTRA-7): o motivo está na ficha dele.
                    if (!herd.Couple && (herd.Heads > 0 || AnimalTrade.Seller(em, p.Kind, out _) == SellerState.Known))
                        _next.Add(new Bottleneck
                        {
                            Kind = BottleneckKind.PenNoCouple, Place = place, Target = pen,
                            Title = $"{name} sem casal", Detail = Settlements.Name(em, place), Spot = at, HasSpot = true,
                            Key = "casal:" + At(p.Min),
                        });
                    float pasture = Pasture.DaysLeft(p, herd.Males + herd.Females);
                    if (pasture >= 0f && pasture < BottleneckRules.FoodDays)
                        _next.Add(new Bottleneck
                        {
                            Kind = BottleneckKind.PastureEnding, Place = place, Target = pen,
                            Title = PastureTitle(pasture), Detail = name, Spot = at, HasSpot = true,
                            Key = "pasto:" + At(p.Min),
                        });
                }

            // Most serious first; what is no longer so forgets its time.
            _next.Sort((a, b) => Rank(a.Kind).CompareTo(Rank(b.Kind)));
            DynamicBuffer<StuckTime> times = Times();
            for (int i = times.Length - 1; i >= 0; i--) if (!times[i].Silenced) times.RemoveAt(i);
            foreach (string key in seen) times.Add(new StuckTime { Key = KeyOf(key), At = _since[key] });
            Lines.Clear();
            Lines.AddRange(_next);
        }

        /// <summary>A ordem da tabela da H3-5: a carga que espera antes do item sem lugar, e o que acaba antes da carroça.</summary>
        static int Rank(BottleneckKind kind) => kind switch
        {
            BottleneckKind.WaitingLoad => 2 * (int)BottleneckKind.NoPlace - 1,
            BottleneckKind.RunningOut => 2 * (int)BottleneckKind.CartStopped - 1,
            BottleneckKind.AnimalTied => 2 * (int)BottleneckKind.PenNoCouple - 1,
            _ => 2 * (int)kind,
        };

        /// <summary>
        /// H3-5 C: a carga que espera alguém há mais tempo, uma linha por lugar, passadas 12 horas: o que
        /// está no chão, o material de uma peça com o item no estoque, a carga marcada para a carroça. O que
        /// não tem pilha que aceite fica fora: já é a linha "sem lugar".
        /// </summary>
        void Waiting(EntityManager em, double now, HashSet<string> seen, SettlementMap map, Dictionary<Entity, List<Entity>> people,
            List<(Stockpile pile, Entity e, Entity place)> piles, HashSet<(Entity place, Item item)> full)
        {
            var worst = new Dictionary<Entity, (Item item, int count, double since, int3 at)>();
            void Waits(Entity place, Item item, int count, double since, int3 at)
            {
                if (!worst.TryGetValue(place, out var had) || since < had.since) worst[place] = (item, count, since, at);
            }
            if (piles.Count > 0)
            {
                // O que ficou longe, em área descarregada, ninguém daqui busca: não é carga esperando.
                bool world;
                using (var w = em.CreateEntityQuery(typeof(VoxelWorldState))) world = !w.IsEmpty;
                VoxelReader reader = world ? VoxelReader.Create(em) : default;
                using var q = em.CreateEntityQuery(ComponentType.ReadOnly<GroundItem>());
                using var all = q.ToEntityArray(Allocator.Temp);
                foreach (Entity e in all)
                {
                    GroundItem g = em.GetComponentData<GroundItem>(e);
                    Entity place = map.Of(g.Cell);
                    if (g.Count <= 0 || !people.ContainsKey(place) || full.Contains((place, g.Item))) continue;
                    if (world && !reader.IsLoaded(g.Cell)) continue;
                    if (g.WaitingSince <= 0) { g.WaitingSince = now; em.SetComponentData(e, g); }
                    Waits(place, g.Item, g.Count, g.WaitingSince, g.Cell);
                }
            }
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<ObjectBuild>(), ComponentType.ReadOnly<MechanicalPart>()))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                {
                    ObjectBuild b = em.GetComponentData<ObjectBuild>(e);
                    if (b.Built) continue;
                    int3 at = em.GetComponentData<MechanicalPart>(e).Anchor;
                    Entity place = map.Of(at);
                    if (!people.ContainsKey(place)) continue;
                    ColonyStock stock = Settlements.Stock(em, place);
                    bool first = b.Need1 > b.Have1 && stock.Get(b.Cost1) > 0, second = b.Need2 > b.Have2 && stock.Get(b.Cost2) > 0;
                    if (!first && !second) continue; // falta o item, não quem carregue
                    // Chegou uma parte: outra chave, a espera recomeça.
                    double lasting = Lasting("peca:" + At(at) + ":" + (b.Have1 + b.Have2), now, seen);
                    Waits(place, first ? b.Cost1 : b.Cost2, first ? b.Need1 - b.Have1 : b.Need2 - b.Have2, now - lasting, at);
                }
            foreach (Entity post in Outposts.All(em))
            {
                Outpost p = em.GetComponentData<Outpost>(post);
                if (p.CartRetired || p.Leg != CartLeg.Loading || !em.HasBuffer<OutpostManifest>(post)) continue;
                Entity place = p.CartAt == CartEnd.Village ? map.Village : p.Place;
                if (!people.ContainsKey(place)) continue;
                ColonyStock stock = Settlements.Stock(em, place);
                foreach (OutpostManifest m in em.GetBuffer<OutpostManifest>(post, true))
                {
                    if (m.Count <= 0 || stock.Get(m.Item) <= 0) continue;
                    double lasting = Lasting("carga:" + At(p.Site) + ":" + (int)m.Item + ":" + m.Count, now, seen);
                    Waits(place, m.Item, m.Count, now - lasting, p.CartCell);
                }
            }
            foreach (var pair in worst)
            {
                double waited = now - pair.Value.since;
                if (waited < BottleneckRules.WaitingHours * Hour) continue;
                bool carriers = false;
                foreach (Entity v in people[pair.Key]) carriers |= !Families.IsChild(em, v) && em.GetComponentData<Villager>(v).CanHaul;
                int hours = (int)(waited / Hour), days = hours / 24;
                _next.Add(new Bottleneck
                {
                    Kind = BottleneckKind.WaitingLoad, Place = pair.Key, Item = pair.Value.item, Spot = pair.Value.at, HasSpot = true,
                    Title = "Carga esperando há " + (days >= 2 ? $"{days} dias" : $"{hours} horas"),
                    Detail = $"{Settlements.Name(em, pair.Key)} · {ItemCatalog.CountName(pair.Value.item, pair.Value.count)}" + (carriers ? "" : " · ninguém carrega"),
                    Key = Key("espera", pair.Key),
                });
            }
        }

        /// <summary>H3-5 B: os itens de consumo do lugar que duram menos de 2 dias no ritmo dos últimos dias.</summary>
        void RunningOut(EntityManager em, List<Entity> places, Dictionary<Entity, List<Entity>> people)
        {
            foreach (Entity place in places)
            {
                if (people[place].Count == 0) continue;
                ColonyStock stock = Settlements.Stock(em, place);
                string name = Settlements.Name(em, place);
                foreach (var pair in StockFlows.Summaries(em, place))
                {
                    int have = stock.Get(pair.Key);
                    if (!StockFlows.Consumed(pair.Key, pair.Value) || !pair.Value.RunningOut(have)) continue;
                    _next.Add(new Bottleneck
                    {
                        Kind = BottleneckKind.RunningOut, Place = place, Item = pair.Key,
                        Title = $"{ItemCatalog.Name(pair.Key)} acabando", Detail = have > 0 ? $"{name} · {Days(pair.Value.Lasts(have))}" : $"{name} · sem estoque",
                        Key = Key("acaba:" + (int)pair.Key, place),
                    });
                }
            }
        }

        /// <summary>Uma célula, para a chave.</summary>
        static string At(int3 cell) => cell.x + "," + cell.y + "," + cell.z;

        /// <summary>A obra pela primeira célula do plano (que não muda) e pelo tipo.</summary>
        static string SiteKey(in ConstructionSite s, DynamicBuffer<BuildTask> tasks) =>
            (s.Mining ? "escava:" : s.Refund ? "desmonta:" : "obra:") + (tasks.Length > 0 ? At(tasks[0].Voxel) : "-") + ":" + s.Total;

        /// <summary>A mesma linha no mesmo lugar: a vila, ou o centro do assentamento (que não muda).</summary>
        string Key(string what, Entity place) =>
            what + "@" + (place == Colony.Ensure(_em) || !_em.HasComponent<Settlement>(place) ? "vila" : At(_em.GetComponentData<Settlement>(place).Centre));

        /// <summary>O menor tempo que a aba escreve com uma casa (abaixo dele, "menos de 0,1 dia").</summary>
        const float LeastDays = 0.05f;

        /// <summary>Days with one decimal, the Brazilian way ("0,8 dia", "1,5 dias"); a sliver, "menos de 0,1 dia".</summary>
        public static string Days(float days)
        {
            if (days < LeastDays) return "menos de 0,1 dia";
            string n = days.ToString("0.0", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));
            return n + (days < 2f ? " dia" : " dias");
        }

        /// <summary>X-003: a linha do pasto: acabou (grama nenhuma) ou quanto falta.</summary>
        public static string PastureTitle(float days) => days <= 0f ? "Pasto acabou" : $"Pasto acaba em {Days(days)}";

        static string Commonest(Dictionary<string, int> counts)
        {
            string best = "";
            int most = 0;
            foreach (var pair in counts)
                if (pair.Value > most || (pair.Value == most && string.CompareOrdinal(pair.Key, best) < 0)) { most = pair.Value; best = pair.Key; }
            return best;
        }

        /// <summary>A site as the panel names it: the house by its size, or what it is.</summary>
        static string SiteName(EntityManager em, Entity site, in ConstructionSite s)
        {
            if (em.HasComponent<BuildingSpec>(site))
            {
                BuildingSpec spec = em.GetComponentData<BuildingSpec>(site);
                return (spec.Storeys >= 2 ? "Sobrado" : "Casa") + $" {spec.Room.Size.x}×{spec.Room.Size.y}";
            }
            return s.Mining ? "Escavação" : s.Refund ? "Desmontagem" : "Construção";
        }
    }
}
