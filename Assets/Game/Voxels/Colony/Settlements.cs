using System;
using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    public enum SettlementKind : byte
    {
        Village,
        Outpost,
        /// <summary>An abandoned outpost (H2-1): its area is nobody's, no anchor keeps it.</summary>
        Ruin,
        /// <summary>An outpost taken by the orcs (H2-4): nobody's, but still a live area (its anchor stays).</summary>
        Taken,
        /// <summary>H3-1: um posto com carta, a cidade (raio maior, prefeito, diretriz).</summary>
        City,
    }

    /// <summary>
    /// A place that keeps its own people and things (BASE-3): the village (on the colony entity,
    /// centred on the banner) or an outpost (an entity of its own, H2-1). Its area is its load
    /// anchor's: the subchunk columns within <see cref="Radius"/> of the one <see cref="Centre"/>
    /// is in. Areas never overlap; anywhere outside every outpost belongs to the village.
    /// </summary>
    public struct Settlement : IComponentData
    {
        public int3 Centre;
        /// <summary>In subchunk columns round Centre's (a square, like the anchor's).</summary>
        public int Radius;
        public SettlementKind Kind;
    }

    /// <summary>The settlement a villager lives in and works for (absent: the village).</summary>
    public struct Home : IComponentData
    {
        public Entity Settlement;
    }

    public static class SettlementRules
    {
        public const int VillageRadius = StreamRules.BannerRadius;
        public const int OutpostRadius = StreamRules.OutpostRadius;
        /// <summary>H3-1: a cidade tem área maior que o posto.</summary>
        public const int CityRadius = StreamRules.CityRadius;
        /// <summary>Column width used before a world exists (tests without terrain).</summary>
        public const int FallbackColumnSize = 16;

        public static int RadiusOf(SettlementKind kind) => kind switch
        {
            SettlementKind.Village => VillageRadius,
            SettlementKind.City => CityRadius,
            _ => OutpostRadius,
        };

        /// <summary>Um posto ou uma cidade, do jogador (não ruína, não tomado).</summary>
        public static bool Lived(SettlementKind kind) => kind is SettlementKind.Outpost or SettlementKind.City;
    }

    /// <summary>
    /// The settlements as they stand, for many lookups in one frame: whose area a spot is in.
    /// With only the village (<see cref="Single"/>) every spot is the village's and nothing is read.
    /// </summary>
    public sealed class SettlementMap
    {
        public Entity Village { get; private set; }
        readonly List<Entity> _outposts = new List<Entity>();
        readonly List<int2> _columns = new List<int2>();
        readonly List<int> _radii = new List<int>();
        int2 _columnSize = new int2(SettlementRules.FallbackColumnSize);

        public bool Single => _outposts.Count == 0;
        public int OutpostCount => _outposts.Count;
        public Entity Outpost(int i) => _outposts[i];

        public void Refresh(EntityManager em)
        {
            Village = Colony.Ensure(em);
            _outposts.Clear();
            _columns.Clear();
            _radii.Clear();
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Settlement>());
            if (q.CalculateEntityCount() <= 1) return; // the village alone
            _columnSize = Settlements.ColumnSize(em);
            using var entities = q.ToEntityArray(Allocator.Temp);
            using var data = q.ToComponentDataArray<Settlement>(Allocator.Temp);
            for (int i = 0; i < entities.Length; i++)
            {
                if (data[i].Kind == SettlementKind.Village) continue;
                _outposts.Add(entities[i]);
                _columns.Add(Settlements.ColumnOf(data[i].Centre, _columnSize));
                _radii.Add(data[i].Radius);
            }
        }

        public Entity Of(float3 position) => Single ? Village : OfColumn(Settlements.ColumnOf(position, _columnSize));

        public Entity OfColumn(int2 column)
        {
            for (int i = 0; i < _outposts.Count; i++)
                if (math.cmax(math.abs(column - _columns[i])) <= _radii[i]) return _outposts[i];
            return Village;
        }
    }

    /// <summary>
    /// The stocks a system works on in one update, read on first use and written back at the end
    /// (the village's always, as when there was a single stock).
    /// </summary>
    public sealed class StockBook
    {
        readonly SettlementMap _map = new SettlementMap();
        readonly Dictionary<Entity, ColonyStock> _held = new Dictionary<Entity, ColonyStock>();
        EntityManager _em;

        public void Begin(EntityManager em)
        {
            _em = em;
            _map.Refresh(em);
            _held.Clear();
            Get(_map.Village);
        }

        public Entity OwnerOf(float3 at) => _map.Of(at);

        public ColonyStock Get(Entity settlement)
        {
            if (!_held.TryGetValue(settlement, out ColonyStock stock))
            {
                stock = Settlements.Stock(_em, settlement);
                _held[settlement] = stock;
            }
            return stock;
        }

        public void Put(Entity settlement, ColonyStock stock) => _held[settlement] = stock;

        public void End()
        {
            foreach (var pair in _held) Settlements.SetStock(_em, pair.Key, pair.Value);
            _held.Clear();
        }
    }

    /// <summary>Who owns what, and each settlement's stock (BASE-3).</summary>
    public static class Settlements
    {
        public static Entity Village(EntityManager em) => Colony.Ensure(em);

        public static int2 ColumnSize(EntityManager em)
        {
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<VoxelWorldConfig>());
            return q.IsEmpty ? new int2(SettlementRules.FallbackColumnSize) : q.GetSingleton<VoxelWorldConfig>().SubchunkSize.xz;
        }

        public static int2 ColumnOf(float3 position, int2 size) =>
            new int2((int)math.floor(position.x / size.x), (int)math.floor(position.z / size.y));

        /// <summary>The settlement whose area a spot is in (outside every outpost: the village).</summary>
        public static Entity Of(EntityManager em, float3 position)
        {
            var map = new SettlementMap();
            map.Refresh(em);
            return map.Of(position);
        }

        /// <summary>Of these stockpiles, the ones in a settlement's area (all of them with the village alone).</summary>
        public static List<Entity> PilesOf(EntityManager em, NativeArray<Entity> piles, Entity settlement)
        {
            var map = new SettlementMap();
            map.Refresh(em);
            var list = new List<Entity>(piles.Length);
            foreach (Entity p in piles)
                if (map.Single || map.Of(em.GetComponentData<Stockpile>(p).Min) == settlement) list.Add(p);
            return list;
        }

        /// <summary>The settlement a villager belongs to; Entity.Null while on the road (BASE-2),
        /// where nobody belongs anywhere until they arrive. Whoever still has to fetch things for the
        /// journey (TravelPacks) belongs to the place they leave from, whose stock those come from.</summary>
        public static Entity HomeOf(EntityManager em, Entity villager)
        {
            if (em.HasComponent<Travelling>(villager) || em.HasComponent<OnJourney>(villager)) return TravelPacks.PlaceToPack(em, villager);
            if (em.HasComponent<Home>(villager))
            {
                Entity home = em.GetComponentData<Home>(villager).Settlement;
                if (home != Entity.Null && em.Exists(home) && em.HasComponent<Settlement>(home)) return home;
            }
            return Village(em);
        }

        public static void SetHome(EntityManager em, Entity villager, Entity settlement)
        {
            Entity from = em.HasComponent<Home>(villager) ? em.GetComponentData<Home>(villager).Settlement : Entity.Null;
            if (from == Entity.Null || !em.Exists(from)) from = Village(em);
            var home = new Home { Settlement = settlement };
            if (em.HasComponent<Home>(villager)) em.SetComponentData(villager, home);
            else em.AddComponentData(villager, home);
            Pieces.Moved(em, villager, from); // Ofícios: a peça na mão muda de lugar com ele
        }

        public static ColonyStock Stock(EntityManager em, Entity settlement) =>
            settlement != Entity.Null && em.Exists(settlement) && em.HasComponent<ColonyStock>(settlement)
                ? em.GetComponentData<ColonyStock>(settlement) : default;

        public static void SetStock(EntityManager em, Entity settlement, ColonyStock stock)
        {
            if (settlement != Entity.Null && em.Exists(settlement) && em.HasComponent<ColonyStock>(settlement))
                em.SetComponentData(settlement, stock);
        }

        public static void AddToStock(EntityManager em, Entity settlement, Item item, int amount)
        {
            ColonyStock stock = Stock(em, settlement);
            stock.Add(item, amount);
            SetStock(em, settlement, stock);
        }

        /// <summary>An outpost settlement at a spot with its load anchor (BASE-1); Entity.Null when
        /// the world already has <see cref="StreamRules.MaxOutposts"/>.</summary>
        public static Entity Found(EntityManager em, int3 centre)
        {
            Entity e = em.CreateEntity(typeof(Settlement), typeof(ColonyStock), typeof(Piece));
            em.SetName(e, "Settlement");
            em.SetComponentData(e, new Settlement { Centre = centre, Radius = SettlementRules.OutpostRadius, Kind = SettlementKind.Outpost });
            if (StreamAnchors.Put(em, e, AnchorKind.Outpost, ColumnOf(centre, ColumnSize(em)))) return e;
            em.DestroyEntity(e);
            return Entity.Null;
        }

        /// <summary>An abandoned outpost becomes a ruin (H2-1): its anchor goes, and what lies in
        /// its area stays there belonging to nobody (no one's home is a ruin).</summary>
        public static void MakeRuin(EntityManager em, Entity settlement)
        {
            if (!em.Exists(settlement) || !em.HasComponent<Settlement>(settlement)) return;
            Settlement s = em.GetComponentData<Settlement>(settlement);
            if (s.Kind != SettlementKind.Outpost && s.Kind != SettlementKind.Taken && s.Kind != SettlementKind.City) return;
            StreamAnchors.Remove(em, settlement, AnchorKind.Outpost);
            if (em.HasComponent<SettlementRally>(settlement)) em.RemoveComponent<SettlementRally>(settlement);
            s.Kind = SettlementKind.Ruin;
            em.SetComponentData(settlement, s);
        }

        /// <summary>An outpost taken by the orcs (H2-4), or retaken (back to an outpost): the anchor
        /// stays either way, the area being live before, during and after.</summary>
        public static void SetTaken(EntityManager em, Entity settlement, bool taken)
        {
            if (!em.Exists(settlement) || !em.HasComponent<Settlement>(settlement)) return;
            Settlement s = em.GetComponentData<Settlement>(settlement);
            if (s.Kind != SettlementKind.Outpost && s.Kind != SettlementKind.Taken && s.Kind != SettlementKind.City) return;
            // H3-1: a cidade tomada e retomada volta a ser cidade (a carta fica no posto).
            Entity post = Outposts.OfPlace(em, settlement);
            bool city = post != Entity.Null && em.HasComponent<City>(post);
            s.Kind = taken ? SettlementKind.Taken : city ? SettlementKind.City : SettlementKind.Outpost;
            em.SetComponentData(settlement, s);
        }

        /// <summary>H3-1: o posto vira cidade (true) ou volta a ser posto: muda o tipo, o raio da área e o da âncora.</summary>
        public static void SetCity(EntityManager em, Entity settlement, bool city)
        {
            if (!em.Exists(settlement) || !em.HasComponent<Settlement>(settlement)) return;
            Settlement s = em.GetComponentData<Settlement>(settlement);
            if (!SettlementRules.Lived(s.Kind)) return;
            s.Kind = city ? SettlementKind.City : SettlementKind.Outpost;
            s.Radius = SettlementRules.RadiusOf(s.Kind);
            em.SetComponentData(settlement, s);
            StreamAnchors.SetRadius(em, settlement, AnchorKind.Outpost, s.Radius);
        }

        /// <summary>A ruin back from a save: its area, no anchor.</summary>
        static Entity Ruin(EntityManager em, int3 centre, int radius)
        {
            Entity e = em.CreateEntity(typeof(Settlement), typeof(ColonyStock), typeof(Piece));
            em.SetName(e, "Ruin");
            em.SetComponentData(e, new Settlement { Centre = centre, Radius = radius, Kind = SettlementKind.Ruin });
            return e;
        }

        /// <summary>An outpost settlement goes (abandoned, H2-1): its anchor goes with it. What
        /// lies in its area stays on the ground.</summary>
        public static void Remove(EntityManager em, Entity settlement)
        {
            if (!em.Exists(settlement) || !em.HasComponent<Settlement>(settlement)
                || em.GetComponentData<Settlement>(settlement).Kind == SettlementKind.Village) return;
            if (em.GetComponentData<Settlement>(settlement).Kind is SettlementKind.Outpost or SettlementKind.Taken or SettlementKind.City)
                StreamAnchors.Remove(em, settlement, AnchorKind.Outpost);
            foreach (Piece p in Pieces.Of(em, settlement)) Pieces.Add(em, Village(em), p); // Ofícios: a área volta à vila com as peças
            em.DestroyEntity(settlement);
        }

        /// <summary>The village's centre follows the banner.</summary>
        public static void SyncVillage(EntityManager em, Entity colony)
        {
            if (!em.HasComponent<ColonyBanner>(colony) || !em.HasComponent<Settlement>(colony)) return;
            Settlement s = em.GetComponentData<Settlement>(colony);
            int3 banner = em.GetComponentData<ColonyBanner>(colony).Cell;
            if (s.Centre.Equals(banner)) return;
            s.Centre = banner;
            em.SetComponentData(colony, s);
        }

        /// <summary>The settlement the camera looks at: the one holding the centre of the view
        /// (outside all of them, or with no camera, the village).</summary>
        public static Entity Watched(EntityManager em)
        {
            var map = new SettlementMap();
            map.Refresh(em);
            if (map.Single) return map.Village;
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<StreamCamera>());
            if (q.IsEmpty) return map.Village;
            StreamCamera camera = q.GetSingleton<StreamCamera>();
            return camera.Active ? map.OfColumn(camera.Column) : map.Village;
        }

        /// <summary>What the player calls a settlement.</summary>
        public static string Name(EntityManager em, Entity settlement)
        {
            if (settlement == Village(em))
            {
                string village = VillageName.Of(em);
                return string.IsNullOrEmpty(village) ? "Vila" : village;
            }
            return Outposts.NameOf(em, settlement);
        }

        // ------------------------------------------------------------------ save

        [Serializable]
        public sealed class SettlementSave
        {
            public int kind, radius;
            public GameSave.V3 centre;
            /// <summary>Counts by item (index), as the stock held them.</summary>
            public List<int> stock = new List<int>();
            /// <summary>O ponto de reunião marcado lá, e o crédito de material de um posto ou cidade (o da vila vai com a colônia).</summary>
            public bool hasRally;
            public GameSave.V3 rally;
            public int[] credit;
        }

        /// <summary>Every settlement, the village first, and its stock. A villager's home is saved
        /// as an index into this list.</summary>
        public static List<SettlementSave> Capture(EntityManager em, out List<Entity> order)
        {
            order = Ordered(em);
            var list = new List<SettlementSave>(order.Count);
            foreach (Entity e in order)
            {
                Settlement s = em.GetComponentData<Settlement>(e);
                ColonyStock stock = Stock(em, e);
                var dto = new SettlementSave { kind = (int)s.Kind, radius = s.Radius, centre = new GameSave.V3(s.Centre) };
                for (int i = 0; i < ColonyStock.ItemCount; i++) dto.stock.Add(stock.Get((Item)i));
                if (em.HasComponent<SettlementRally>(e)) { dto.hasRally = true; dto.rally = new GameSave.V3(em.GetComponentData<SettlementRally>(e).At); }
                if (list.Count > 0 && em.HasComponent<BuildCredit>(e)) dto.credit = em.GetComponentData<BuildCredit>(e).Capture();
                list.Add(dto);
            }
            return list;
        }

        /// <summary>The village first, then the outposts in a fixed order (by entity).</summary>
        public static List<Entity> Ordered(EntityManager em)
        {
            Entity village = Village(em);
            var order = new List<Entity> { village };
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Settlement>());
            using var all = q.ToEntityArray(Allocator.Temp);
            var posts = new List<Entity>();
            foreach (Entity e in all) if (e != village) posts.Add(e);
            posts.Sort((a, b) => a.Index.CompareTo(b.Index));
            order.AddRange(posts);
            return order;
        }

        /// <summary>Settlements back from a save (the village's stock onto the colony); returns them
        /// in the saved order, for homes. Outposts that no longer fit an anchor are left out.</summary>
        public static List<Entity> Restore(EntityManager em, List<SettlementSave> saved)
        {
            Entity village = Village(em);
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<Settlement>()))
            using (var old = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in old) if (e != village) Remove(em, e);
            var order = new List<Entity>();
            if (saved == null) return order;
            for (int n = 0; n < saved.Count; n++)
            {
                SettlementSave dto = saved[n];
                Entity e = n == 0 ? village
                    : (SettlementKind)dto.kind == SettlementKind.Ruin ? Ruin(em, dto.centre.I, dto.radius) : Found(em, dto.centre.I);
                order.Add(e);
                if (e == Entity.Null) continue;
                if ((SettlementKind)dto.kind == SettlementKind.Taken) SetTaken(em, e, true);
                if ((SettlementKind)dto.kind == SettlementKind.City) SetCity(em, e, true); // H3-1
                var stock = new ColonyStock();
                if (dto.stock != null)
                    for (int i = 0; i < dto.stock.Count && i < ColonyStock.ItemCount; i++)
                        if (dto.stock[i] != 0) stock.Set((Item)i, dto.stock[i]);
                SetStock(em, e, stock);
                if (dto.hasRally && n > 0) em.AddComponentData(e, new SettlementRally { At = dto.rally.I });
                if (dto.credit != null && dto.credit.Length > 0 && n > 0) BuildCredit.Save(em, BuildCredit.Restore(dto.credit), e);
            }
            return order;
        }
    }
}
