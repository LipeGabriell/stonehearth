using System;
using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    // Stored on the cart, independent of village raids and their victory conditions.
    [System.Serializable]
    public struct RoadFight
    {
        public float Health, Heading;
        public double LastHit, StrikeUntil;
        // Two blocks off the cart whichever way it heads (its shaft reaches 1.2): nothing overlaps.
        public static float3 Position(int3 cell) => VillagerBody.Centre(cell) + new float3(0,0,2f);

        // Where a helper stands: beside the orc, within a blade's reach, clear of the cart.
        static readonly int3[] HelpSpots = { new int3(1,0,3), new int3(-1,0,3), new int3(0,0,3) };

        public static Entity SendHelp(EntityManager em, int3 cell)
        {
            var system = em.World.GetExistingSystemManaged<VillagerSystem>();
            if (system == null) return Entity.Null;
            using var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerTask), typeof(VillagerBody), typeof(VillagerNeeds));
            using var people = q.ToEntityArray(Allocator.Temp);
            Entity best = Entity.Null;
            float distance = float.MaxValue;
            foreach (var e in people)
            {
                if (!VillagerSystem.CanDirect(em, e)) continue;
                var v = em.GetComponentData<Villager>(e);
                if (!Professions.Fights(v.Profession) || v.Retired || em.GetComponentData<VillagerNeeds>(e).Health <= 0.2f) continue;
                if (em.GetComponentData<VillagerTask>(e).Kind is TaskKind.TendStall or TaskKind.Craft or TaskKind.Sleep or TaskKind.Eat or TaskKind.HelpUp) continue;
                float d = math.distancesq(em.GetComponentData<VillagerBody>(e).Position, Position(cell));
                if (d >= distance) continue;
                best = e;
                distance = d;
            }
            if (best == Entity.Null) return Entity.Null;
            VoxelReader reader = VoxelReader.Create(em);
            int3 stand = cell;
            bool found = false;
            foreach (int3 spot in HelpSpots)
            {
                for (int dy = 0; dy <= 2 && !found; dy++)
                {
                    int3 feet = cell + spot + new int3(0, dy == 2 ? -1 : dy, 0);
                    if (!Nav.IsStandable(ref reader, feet)) continue;
                    stand = feet;
                    found = true;
                }
                if (found) break;
            }
            return system.OrderMove(best, stand, true) ? best : Entity.Null;
        }

        public static bool Dangerous(EntityManager em, Entity colony, int3 cell)
        {
            if (!em.HasComponent<OrcCamp>(colony)) return false;
            var camp = em.GetComponentData<OrcCamp>(colony);
            return camp.Built && !camp.Cleared && math.distancesq((float2)cell.xz, camp.Location) <= 144 &&
                (!em.HasComponent<DefenseRules>(colony) || em.GetComponentData<DefenseRules>(colony).Difficulty != Difficulty.Peaceful);
        }

        // Range, armour and the weapon equipped matter. A wounded escort withdraws
        // instead of going down where the village's healers cannot reach them.
        public bool Repelled(EntityManager em, int3 cell, Entity escort, double now, ref double until)
        {
            float guard = 0;
            return Repelled(em,cell,escort,now,ref until,false,ref guard);
        }

        public bool Repelled(EntityManager em, int3 cell, Entity escort, double now, ref double until, bool visiting, ref float guard)
        {
            if (until == 0)
            {
                until = now + WorldTime.DayLength / 24;
                Health = Combat.AmbushHealth;
                LastHit = now;
                ColonyLog.Post(em, "Emboscada! Envie combatentes à carroça antes que o orc leve a carga.", MessageKind.Danger, cell);
                return false;
            }
            if (Health <= 0) Health = Combat.AmbushHealth;
            float dt = (float)math.clamp(math.min(now, until) - LastHit, 0.0, 1.0);
            LastHit = now;
            if (dt <= 0) return false;
            using var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerBody), typeof(VillagerNeeds));
            using var people = q.ToEntityArray(Allocator.Temp);
            Entity target = Entity.Null;
            float nearest = Combat.MeleeReach;
            float3 at = Position(cell);
            float damage = 0;
            foreach (Entity e in people)
            {
                if ((e != escort && em.HasComponent<Away>(e)) || em.HasComponent<KnockedOut>(e) || em.HasComponent<Captive>(e) || em.HasComponent<Travelling>(e)) continue;
                var v = em.GetComponentData<Villager>(e);
                if (v.IsTrader || v.Retired || !Professions.Fights(v.Profession) || em.GetComponentData<VillagerNeeds>(e).Health <= 0.2f) continue;
                float3 delta = em.GetComponentData<VillagerBody>(e).Position - at;
                // The escort walks with the cart: at the orc as soon as it shows itself.
                float distance = e == escort ? math.min(math.length(delta), 1f) : math.length(delta);
                if (distance > Combat.Reach(v.Profession, v.IronSword)) continue;
                damage += Combat.Hit(Combat.Attack(v.Profession, v.IronSword), Combat.RaiderDefense(RaiderKind.Raider));
                if (distance > nearest) continue;
                nearest = distance;
                target = e;
                Heading = math.atan2(delta.x, delta.z);
            }
            if (visiting && guard > 0)
            {
                // The caravan guard holds the line for eight seconds. A lone guard cannot win.
                float duration = math.min(dt,guard * 8);
                guard = math.max(0,guard-duration/8);
                Health -= duration;
                target = Entity.Null;
                StrikeUntil = now + 0.25;
            }
            Health -= damage * dt;
            if (Health <= 0)
            {
                ColonyLog.Post(em, "O orc caiu. A carroça pode seguir viagem.", MessageKind.Trade, cell);
                return true;
            }
            if (target != Entity.Null)
            {
                var equipment = em.HasComponent<Equipment>(target) ? em.GetComponentData<Equipment>(target) : default;
                var v = em.GetComponentData<Villager>(target);
                var needs = em.GetComponentData<VillagerNeeds>(target);
                needs.Health = math.max(0.2f, needs.Health - dt * Combat.WoundRate(Combat.RaiderAttack(RaiderKind.Raider),
                    Combat.Defense(v.Profession, equipment), v.Stats.MaxHealth));
                em.SetComponentData(target, needs);
                StrikeUntil = now + 0.6;
            }
            return false;
        }
    }

    public struct Outpost : IComponentData
    {
        public int3 Site, Gate, CartCell;
        public double NextWork, NextRoute, LastTravel;
        public float Progress;
        public int Food, Tools, ToolWear, CargoFood, CargoTools, Delivered, Deliveries, MiningCursor;
        public byte Trip; // 0 at home, 1 outbound, 2 returning
        public bool Satellite, Contested, RouteBlocked, DepositEmpty;
        public Entity Mayor, Escort;
        public RoadFight Fight;
        public double AmbushUntil;
        public bool PassedPatrol;
        public int LostCargo;
    }

    public struct OutpostResident : IComponentData
    {
        public Entity Settlement;
    }

    [InternalBufferCapacity(4)]
    public struct OutpostCrew : IBufferElementData
    {
        public Entity Villager;
    }

    [InternalBufferCapacity(0)]
    [System.Serializable]
    public struct OutpostRoad : IBufferElementData
    {
        public int3 Cell;
        public bool Ferry;
    }

    [InternalBufferCapacity(6)]
    public struct OutpostGoods : IBufferElementData
    {
        public Item Item;
        public int Stored, Cargo;
    }

    [Serializable]
    public sealed class OutpostSave
    {
        public GameSave.V3 site, gate, cartCell;
        public double nextWork, nextRoute, lastTravel;
        public float progress;
        public int food, tools, toolWear, cargoFood, cargoTools, delivered, deliveries, miningCursor, trip, mayor;
        public int escort, lostCargo;
        public RoadFight fight;
        public double ambushUntil;
        public bool passedPatrol;
        public bool satellite, contested, routeBlocked, depositEmpty;
        public List<int> crew = new List<int>();
        public List<GameSave.V3> road = new List<GameSave.V3>();
        public List<Goods> goods = new List<Goods>();

        [Serializable]
        public sealed class Goods
        {
            public int item, stored, cargo;
        }
    }

    public static class Outposts
    {
        public const int BuildLogs = 12, CharterLogs = 16, CharterStone = 12;
        public const int CharterCrew = 3, CharterDeliveries = 3, CharterOre = 16;
        public const int FoodLoad = 20, ToolUses = 12;
        public const double SupplyInterval = WorldTime.DayLength / 12.0;
        public const double WorkInterval = WorldTime.DayLength / 3.0;
        const double AssignedUntilRecalled = 1e15;

        public static int2 Region(in Outpost post) => Regions.Of(post.Site.xz);

        public static bool CanCartStep(int3 from, int3 to) =>
            math.csum(math.abs(from.xz - to.xz)) == 1 && math.abs(from.y - to.y) <= 1;

        public static int SatelliteCount(EntityManager em)
        {
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Outpost>());
            using var posts = q.ToComponentDataArray<Outpost>(Allocator.Temp);
            int n = 0;
            foreach (Outpost post in posts) if (post.Satellite && !post.Contested && !post.RouteBlocked) n++;
            return n;
        }

        public static Entity AtRegion(EntityManager em, int2 region)
        {
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Outpost>());
            using var posts = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in posts) if (Region(em.GetComponentData<Outpost>(e)).Equals(region)) return e;
            return Entity.Null;
        }

        public static bool TrySite(EntityManager em, int2 region, out int3 site, out string why)
        {
            site = default;
            why = null;
            Entity colony = Colony.Ensure(em);
            if (!em.HasComponent<ColonyBanner>(colony)) { why = "Finque o estandarte."; return false; }
            int3 home = em.GetComponentData<ColonyBanner>(colony).Cell;
            if (Regions.Of(home.xz).Equals(region) || !Journeys.Known(em, colony, region))
            { why = "Escolha uma região mapeada pelo cartógrafo."; return false; }
            if (AtRegion(em, region) != Entity.Null) { why = "A região já tem um posto."; return false; }
            using var cfg = em.CreateEntityQuery(typeof(VoxelWorldConfig), typeof(WorldMapData));
            if (cfg.IsEmpty) { why = "Mapa indisponível."; return false; }
            VoxelWorldConfig config = cfg.GetSingleton<VoxelWorldConfig>();
            TerrainContext ctx = TerrainContext.For(config.Seed, cfg.GetSingleton<WorldMapData>().Map);
            int2 size = config.WorldSizeInColumns * config.SubchunkSize.xz;
            int2 min = region * Regions.Size;
            int2 max = math.min(min + Regions.Size, size);
            if (math.any(min < 0) || math.any(max - min < 12)) { why = "Fora do terreno jogável."; return false; }
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<Town>()))
            using (var towns = q.ToComponentDataArray<Town>(Allocator.Temp))
                foreach (Town town in towns)
                    if (Regions.Of(town.Location).Equals(region)) { why = "Já há um povoado nessa região."; return false; }
            int best = int.MaxValue;
            for (int z = min.y + 6; z < max.y - 6; z += 4)
            for (int x = min.x + 6; x < max.x - 6; x += 4)
            {
                int distance = math.csum(math.abs(new int2(x, z) - home.xz));
                if (distance >= best || distance < 32) continue;
                TerrainColumn c = TerrainGenerator.Column(x, z, ctx);
                if (c.HasWater || c.Surface - config.MinY < 16 || c.Surface + 5 >= config.MaxY) continue;
                if (!Flat(x, z, c.Surface, ctx)) continue;
                site = new int3(x, c.Surface + 1, z);
                best = distance;
            }
            if (best == int.MaxValue) { why = "Sem terreno seco com espaço para o posto."; return false; }
            return true;
        }

        static bool Flat(int x, int z, int y, in TerrainContext terrain)
        {
            for (int dz = -3; dz <= 3; dz += 3)
            for (int dx = -3; dx <= 3; dx += 3)
            {
                if (dx == 0 && dz == 0) continue;
                TerrainColumn c = TerrainGenerator.Column(x + dx, z + dz, terrain);
                if (c.HasWater || math.abs(c.Surface - y) > 1) return false;
            }
            return true;
        }

        public static bool Found(EntityManager em, int2 region, out Entity settlement, out string why)
        {
            settlement = Entity.Null;
            if (!TrySite(em, region, out int3 site, out why)) return false;
            if (Have(em, Item.Wheelbarrow) < 1 || Have(em, Item.Log) < BuildLogs)
            { why = $"A obra precisa de {BuildLogs} toras e 1 carrinho de mão para montar a carroça."; return false; }
            Entity colony = Colony.Ensure(em);
            int3 banner = em.GetComponentData<ColonyBanner>(colony).Cell;
            VoxelReader world = VoxelReader.Create(em);
            int3 gate = default;
            int score = int.MaxValue;
            for (int z = -6; z <= 6; z++)
            for (int x = -6; x <= 6; x++)
            {
                if (math.max(math.abs(x), math.abs(z)) < 3) continue;
                int2 column = banner.xz + new int2(x, z);
                int distance = math.csum(math.abs(column - site.xz));
                if (distance >= score || !Nav.TryStandNear(ref world, column, banner.y, 2, out int3 candidate)) continue;
                if (world.Water(candidate) != 0) continue;
                gate = candidate;
                score = distance;
            }
            if (score == int.MaxValue) { why = "Falta uma saída seca perto do estandarte."; return false; }
            Trade.TakeFromStock(em, Item.Log, BuildLogs);
            Trade.TakeFromStock(em, Item.Wheelbarrow, 1);
            double now = em.GetComponentData<WorldTime>(colony).Seconds;
            settlement = Make(em, new Outpost { Site = site, Gate = gate, CartCell = gate, NextWork = now + WorkInterval });
            ColonyLog.Post(em, "Posto mineiro fundado. Escolha a equipe para iniciar o abastecimento.", MessageKind.Goal, site);
            return true;
        }

        static Entity Make(EntityManager em, in Outpost post)
        {
            Entity e = em.CreateEntity(typeof(Outpost), typeof(OutpostCrew), typeof(OutpostRoad), typeof(OutpostGoods));
            em.SetName(e, "Posto mineiro");
            em.SetComponentData(e, post);
            return e;
        }

        public static bool CanAssign(EntityManager em, Entity v)
        {
            if (!em.Exists(v) || !em.HasComponent<Villager>(v) || !em.HasComponent<VillagerBody>(v)
                || em.HasComponent<Away>(v) || em.HasComponent<Captive>(v) || em.HasComponent<KnockedOut>(v) || em.HasComponent<Child>(v) || em.HasComponent<OnJourney>(v)
                || em.HasComponent<OutpostResident>(v)) return false;
            Villager who = em.GetComponentData<Villager>(v);
            return !who.IsTrader && !who.Retired && who.Id > 0;
        }

        public static bool Assign(EntityManager em, Entity post, Entity v)
        {
            if (!em.Exists(post) || !em.HasComponent<Outpost>(post) || !CanAssign(em, v)) return false;
            Outpost data = em.GetComponentData<Outpost>(post);
            if (em.GetBuffer<OutpostCrew>(post).Length >= (data.Satellite ? 6 : 4)) return false;
            em.GetBuffer<OutpostCrew>(post).Add(new OutpostCrew { Villager = v });
            em.AddComponentData(v, new OutpostResident { Settlement = post });
            em.AddComponentData(v, new Away { ReturnAt = AssignedUntilRecalled, Gate = data.Gate, Region = Region(data) });
            em.SetComponentData(v, new PathState());
            if (em.HasComponent<VillagerStatus>(v))
                em.SetComponentData(v, new VillagerStatus { Text = "a serviço no posto mineiro" });
            return true;
        }

        public static bool CanEscort(EntityManager em, Entity post, Entity v) =>
            em.HasComponent<OutpostResident>(v) && em.GetComponentData<OutpostResident>(v).Settlement == post
            && em.HasComponent<Villager>(v) && Professions.Fights(em.GetComponentData<Villager>(v).Profession)
            && !em.HasComponent<KnockedOut>(v) && !em.HasComponent<Captive>(v);

        public static bool SetEscort(EntityManager em, Entity post, Entity v)
        {
            if (!em.HasComponent<Outpost>(post)) return false;
            var p = em.GetComponentData<Outpost>(post);
            if (p.Trip != 0 || (v != Entity.Null && !CanEscort(em, post, v))) return false;
            p.Escort = v;
            em.SetComponentData(post, p);
            return true;
        }

        public static bool Recall(EntityManager em, Entity post, Entity v)
        {
            if (!em.Exists(post) || !em.HasComponent<Outpost>(post) || !em.Exists(v) ||
                !em.HasComponent<OutpostResident>(v) || em.GetComponentData<OutpostResident>(v).Settlement != post) return false;
            Outpost data = em.GetComponentData<Outpost>(post);
            if (data.Escort == v && data.Trip != 0) return false;
            if (data.Escort == v) data.Escort = Entity.Null;
            if (data.Mayor == v) data.Mayor = Entity.Null;
            var crew = em.GetBuffer<OutpostCrew>(post);
            for (int i = crew.Length - 1; i >= 0; i--) if (crew[i].Villager == v) crew.RemoveAt(i);
            em.RemoveComponent<OutpostResident>(v);
            em.RemoveComponent<Away>(v);
            VillagerBody body = em.GetComponentData<VillagerBody>(v);
            VoxelReader world = VoxelReader.Create(em);
            Nav.TryRescue(ref world, data.Gate, out int3 home);
            body.Position = VillagerBody.Centre(home);
            em.SetComponentData(v, body);
            em.SetComponentData(v, new PathState());
            em.SetComponentData(post, data);
            return true;
        }

        public static string CharterBlocked(EntityManager em, Entity e)
        {
            Outpost d = em.GetComponentData<Outpost>(e);
            if (d.Satellite) return "O posto já é uma cidade satélite.";
            if (d.Contested || d.RouteBlocked) return "A cidade precisa de uma rota segura e em operação.";
            if (em.GetBuffer<OutpostCrew>(e).Length < CharterCrew || d.Deliveries < CharterDeliveries || d.Delivered < CharterOre)
                return $"Precisa de {CharterCrew} moradores, {CharterDeliveries} entregas e {CharterOre} recursos extraídos.";
            if (Have(em, Item.Log) < CharterLogs || Have(em, Item.Stone) < CharterStone)
                return $"A sede precisa de {CharterLogs} toras e {CharterStone} pedras no estoque.";
            return null;
        }

        public static bool Charter(EntityManager em, Entity e, out string why)
        {
            why = CharterBlocked(em, e);
            if (why != null) return false;
            Trade.TakeFromStock(em, Item.Log, CharterLogs);
            Trade.TakeFromStock(em, Item.Stone, CharterStone);
            Outpost post = em.GetComponentData<Outpost>(e);
            post.Satellite = true;
            post.Mayor = em.GetBuffer<OutpostCrew>(e)[0].Villager;
            em.SetComponentData(e, post);
            em.SetName(e, "Cidade satélite");
            ColonyLog.Post(em, "O posto mineiro virou cidade satélite. Sua equipe escolheu um prefeito.", MessageKind.Goal, post.Site, post.Mayor);
            return true;
        }

        public static bool Appoint(EntityManager em, Entity post, Entity v)
        {
            if (!em.Exists(v) || !em.HasComponent<OutpostResident>(v) || em.GetComponentData<OutpostResident>(v).Settlement != post) return false;
            Outpost data = em.GetComponentData<Outpost>(post);
            if (!data.Satellite) return false;
            data.Mayor = v;
            em.SetComponentData(post, data);
            return true;
        }

        static int Have(EntityManager em, Item item)
        {
            using var query = em.CreateEntityQuery(typeof(Stockpile), typeof(StockpileSlot));
            using var all = query.ToEntityArray(Allocator.Temp);
            var piles = Settlements.PilesOf(em, all, Settlements.Village(em)); // the village's (BASE-3)
            int count = 0;
            foreach (Entity p in piles) count += StockpileOps.Count(em.GetBuffer<StockpileSlot>(p, true), item);
            return count;
        }

        internal static int LoadFood(EntityManager em, int desired)
        {
            if (desired <= 0) return 0;
            using var query = em.CreateEntityQuery(typeof(Stockpile), typeof(StockpileSlot));
            using var all = query.ToEntityArray(Allocator.Temp);
            var piles = Settlements.PilesOf(em, all, Settlements.Village(em)); // the village's (BASE-3)
            int available = 0;
            foreach (Entity pile in piles)
                foreach (StockpileSlot slot in em.GetBuffer<StockpileSlot>(pile, true))
                    if (slot.Count > 0 && ItemCatalog.IsFood(slot.Item)) available += slot.Count;
            int left = math.clamp(available - 4, 0, desired);
            int total = left;
            foreach (Entity pile in piles)
            {
                var slots = em.GetBuffer<StockpileSlot>(pile);
                for (int i = 0; i < slots.Length && left > 0; i++)
                {
                    StockpileSlot slot = slots[i];
                    if (slot.Count <= 0 || !ItemCatalog.IsFood(slot.Item)) continue;
                    int taken = math.min(slot.Count, left);
                    slot.Count -= taken;
                    slots[i] = slot;
                    left -= taken;
                }
                if (left == 0) break;
            }
            return total - left;
        }

        public static List<OutpostSave> Capture(EntityManager em)
        {
            var result = new List<OutpostSave>();
            using var q = em.CreateEntityQuery(typeof(Outpost));
            using var entities = q.ToEntityArray(Allocator.Temp);
            foreach (Entity entity in entities)
            {
                Outpost p = em.GetComponentData<Outpost>(entity);
                var dto = new OutpostSave
                {
                    site = new GameSave.V3(p.Site), gate = new GameSave.V3(p.Gate), cartCell = new GameSave.V3(p.CartCell),
                    nextWork = p.NextWork, nextRoute = p.NextRoute, lastTravel = p.LastTravel, progress = p.Progress,
                    food = p.Food, tools = p.Tools, toolWear = p.ToolWear, cargoFood = p.CargoFood, cargoTools = p.CargoTools,
                    delivered = p.Delivered, deliveries = p.Deliveries, miningCursor = p.MiningCursor, trip = p.Trip,
                    passedPatrol = p.PassedPatrol, ambushUntil = p.AmbushUntil, fight = p.Fight, lostCargo = p.LostCargo,
                    satellite = p.Satellite, contested = p.Contested, routeBlocked = p.RouteBlocked, depositEmpty = p.DepositEmpty
                };
                if (CanEscort(em, entity, p.Escort)) dto.escort = em.GetComponentData<Villager>(p.Escort).Id;
                if (em.Exists(p.Mayor) && em.HasComponent<Villager>(p.Mayor)) dto.mayor = em.GetComponentData<Villager>(p.Mayor).Id;
                foreach (OutpostCrew member in em.GetBuffer<OutpostCrew>(entity, true))
                    if (em.Exists(member.Villager)) dto.crew.Add(em.GetComponentData<Villager>(member.Villager).Id);
                foreach (OutpostRoad step in em.GetBuffer<OutpostRoad>(entity, true)) dto.road.Add(new GameSave.V3(step.Cell));
                foreach (OutpostGoods g in em.GetBuffer<OutpostGoods>(entity, true))
                    dto.goods.Add(new OutpostSave.Goods { item = (int)g.Item, stored = g.Stored, cargo = g.Cargo });
                result.Add(dto);
            }
            return result;
        }

        public static void Restore(EntityManager em, List<OutpostSave> saved)
        {
            using var posts = em.CreateEntityQuery(typeof(Outpost));
            em.DestroyEntity(posts);
            using var residents = em.CreateEntityQuery(typeof(OutpostResident));
            using (var oldResidents = residents.ToEntityArray(Allocator.Temp))
                foreach (Entity e in oldResidents)
                {
                    em.RemoveComponent<OutpostResident>(e);
                    em.RemoveComponent<Away>(e);
                }
            if (saved == null || saved.Count == 0) return;

            using var peopleQuery = em.CreateEntityQuery(ComponentType.ReadOnly<Villager>());
            using var people = peopleQuery.ToEntityArray(Allocator.Temp);
            var byId = new Dictionary<int, Entity>(people.Length);
            foreach (Entity e in people)
            {
                Villager v = em.GetComponentData<Villager>(e);
                if (v.Id > 0) byId[v.Id] = e;
            }
            foreach (OutpostSave dto in saved)
            {
                if (dto == null) continue;
                var p = new Outpost
                {
                    Site = dto.site.I, Gate = dto.gate.I, CartCell = dto.cartCell.I,
                    NextWork = dto.nextWork, NextRoute = dto.nextRoute, LastTravel = dto.lastTravel, Progress = dto.progress,
                    Food = dto.food, Tools = dto.tools, ToolWear = dto.toolWear, CargoFood = dto.cargoFood, CargoTools = dto.cargoTools,
                    Delivered = dto.delivered, Deliveries = dto.deliveries, MiningCursor = dto.miningCursor, Trip = (byte)dto.trip,
                    PassedPatrol = dto.passedPatrol, AmbushUntil = dto.ambushUntil, Fight = dto.fight, LostCargo = dto.lostCargo,
                    Satellite = dto.satellite, Contested = dto.contested, RouteBlocked = dto.routeBlocked, DepositEmpty = dto.depositEmpty
                };
                Entity e = Make(em, p);
                if (dto.crew != null)
                    foreach (int id in dto.crew)
                    {
                        if (!byId.TryGetValue(id, out Entity v) || em.HasComponent<OutpostResident>(v)) continue;
                        em.GetBuffer<OutpostCrew>(e).Add(new OutpostCrew { Villager = v });
                        em.AddComponentData(v, new OutpostResident { Settlement = e });
                        var away = new Away { ReturnAt = AssignedUntilRecalled, Gate = p.Gate, Region = Region(p) };
                        if (em.HasComponent<Away>(v)) em.SetComponentData(v, away);
                        else em.AddComponentData(v, away);
                        if (id == dto.escort && CanEscort(em, e, v)) p.Escort = v;
                        if (id == dto.mayor) p.Mayor = v;
                    }
                if (dto.road != null)
                {
                    var road = em.GetBuffer<OutpostRoad>(e);
                    foreach (GameSave.V3 step in dto.road) road.Add(new OutpostRoad { Cell = step.I });
                }
                if (dto.goods != null)
                {
                    var goods = em.GetBuffer<OutpostGoods>(e);
                    foreach (OutpostSave.Goods item in dto.goods)
                        if (ItemCatalog.IsDefined((Item)item.item))
                            goods.Add(new OutpostGoods { Item = (Item)item.item, Stored = item.stored, Cargo = item.cargo });
                }
                em.SetComponentData(e, p);
            }
        }
    }
}
