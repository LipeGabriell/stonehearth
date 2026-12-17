using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;

namespace Hearth.Village
{
    [UpdateInGroup(typeof(VoxelWorldSystemGroup))]
    [UpdateAfter(typeof(StockSystem))]
    [UpdateAfter(typeof(VillagerSystem))]
    [UpdateBefore(typeof(VoxelEditSystem))]
    public partial class OutpostSystem : SystemBase
    {
        EntityQuery _settlements;
        double _next;

        struct Delivery
        {
            public int3 At;
            public Item Item;
            public int Count;
        }

        protected override void OnCreate()
        {
            _settlements = GetEntityQuery(typeof(Outpost));
            RequireForUpdate(_settlements);
            RequireForUpdate<ColonyBanner>();
            RequireForUpdate<WorldMapData>();
            RequireForUpdate<VoxelWorldState>();
            RequireForUpdate<BlockRegistry>();
        }

        protected override void OnUpdate()
        {
            EntityManager em = EntityManager;
            Entity colony = SystemAPI.GetSingletonEntity<ColonyBanner>();
            if (em.HasComponent<ColonyDefeat>(colony)) return;
            double now = SystemAPI.GetSingleton<WorldTime>().Seconds;
            if (now < _next) return;
            _next = now + 0.5;
            VoxelWorldConfig config = SystemAPI.GetSingleton<VoxelWorldConfig>();
            WorldMap map = SystemAPI.GetSingleton<WorldMapData>().Map;
            VoxelWorldState world = SystemAPI.GetSingleton<VoxelWorldState>();
            DynamicBuffer<VoxelEditRequest> edits = SystemAPI.GetSingletonBuffer<VoxelEditRequest>();
            var surface = new CartSurface
            {
                Config = config, Map = map, Blocks = SystemAPI.GetSingleton<BlockRegistry>().Value,
                Edits = world.Deltas, Loaded = world.LoadedSubchunks, WaterKept = world.WaterKept,
                Cells = SystemAPI.GetBufferLookup<VoxelCell>(true), Water = SystemAPI.GetBufferLookup<WaterCell>(true)
            };
            TerrainContext terrain = TerrainContext.For(config.Seed, map);
            using var entities = _settlements.ToEntityArray(Allocator.Temp);
            using var requests = new NativeList<CartRouteRequest>(entities.Length, Allocator.TempJob);
            using var waiting = new NativeList<Entity>(entities.Length, Allocator.Temp);
            using var deliveries = new NativeList<Delivery>(Allocator.Temp);
            foreach (Entity e in entities)
            {
                Outpost post = em.GetComponentData<Outpost>(e);
                if (post.LastTravel > now) post.LastTravel = now;
                int crew = Crew(em, e, ref post);
                Threat(em, colony, e, now, ref post);
                if (now >= post.NextWork)
                {
                    post.NextWork = now + Outposts.WorkInterval;
                    Work(e, crew, config, terrain, world, edits, ref post);
                }

                var road = em.GetBuffer<OutpostRoad>(e);
                if (road.Length > 0)
                {
                    if (!post.Contested && post.AmbushUntil == 0) Advance(e, now, surface, road, deliveries, ref post);
                    else post.LastTravel = now;
                }
                else if (!post.Contested && post.AmbushUntil == 0 && now >= post.NextRoute && (post.Trip != 0 || crew > 0))
                {
                    int3 target = post.Trip == 2 ? post.Gate : post.Site;
                    int start = surface.Standable(post.CartCell) ? post.CartCell.y : surface.Height(post.CartCell.xz, post.CartCell.y);
                    int arrival = surface.Standable(target) ? target.y : surface.Height(target.xz, target.y);
                    if (start != CartSurface.Blocked && arrival != CartSurface.Blocked)
                    {
                        post.CartCell.y = start;
                        target.y = arrival;
                        waiting.Add(e);
                        requests.Add(new CartRouteRequest { Start = post.CartCell, End = target });
                    }
                    else post.RouteBlocked = true;
                    post.NextRoute = now + Outposts.SupplyInterval;
                }
                em.SetComponentData(e, post);
            }

            if (waiting.Length > 0) Plan(now, surface, requests, waiting);
            foreach (Delivery delivery in deliveries)
                StockpileOps.Drop(em, delivery.Item, delivery.Count, delivery.At);
        }

        void Plan(double now, in CartSurface surface, NativeList<CartRouteRequest> requests, NativeList<Entity> waiting)
        {
            EntityManager em = EntityManager;
            using var paths = new NativeArray<int3>(waiting.Length * CartRouteJob.MaxRoute, Allocator.TempJob);
            using var lengths = new NativeArray<int>(waiting.Length, Allocator.TempJob);
            new CartRouteJob { Surface = surface, Requests = requests.AsArray(), Paths = paths, Lengths = lengths }
                .Schedule(waiting.Length, 1).Complete();
            for (int i = 0; i < waiting.Length; i++)
            {
                Entity e = waiting[i];
                Outpost post = em.GetComponentData<Outpost>(e);
                post.RouteBlocked = lengths[i] == 0;
                if (!post.RouteBlocked)
                {
                    if (post.Trip == 0)
                    {
                        if (!Load(e, ref post))
                        {
                            em.SetComponentData(e, post);
                            continue;
                        }
                        post.Trip = 1;
                    }
                    var route = em.GetBuffer<OutpostRoad>(e);
                    for (int j = 0; j < lengths[i]; j++) route.Add(new OutpostRoad { Cell = paths[i * CartRouteJob.MaxRoute + j] });
                    post.Progress = 0;
                    post.LastTravel = now;
                }
                em.SetComponentData(e, post);
            }
        }

        static int Crew(EntityManager em, Entity e, ref Outpost post)
        {
            if (post.Escort != Entity.Null && !Outposts.CanEscort(em, e, post.Escort)) post.Escort = Entity.Null;
            var crew = em.GetBuffer<OutpostCrew>(e);
            for (int i = crew.Length - 1; i >= 0; i--)
                if (!em.Exists(crew[i].Villager)) crew.RemoveAt(i);
            for (int i = 0; i < crew.Length; i++)
            {
                Entity v = crew[i].Villager;
                VillagerBody body = em.GetComponentData<VillagerBody>(v);
                int3 seat = v == post.Escort && post.Trip != 0 ? post.CartCell + new int3(1,0,0)
                    : post.Site + new int3(i % 3 - 1, 0, 2 + i / 3);
                if (body.Feet.Equals(seat)) continue;
                body.Position = VillagerBody.Centre(seat);
                body.Sleeping = body.Working = false;
                em.SetComponentData(v, body);
            }
            if (post.Satellite && !em.Exists(post.Mayor) && crew.Length > 0) post.Mayor = crew[0].Villager;
            return crew.Length;
        }

        static bool HelpNearby(EntityManager em, int3 cell)
        {
            using var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerBody));
            using var people = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in people)
            {
                if (em.HasComponent<Away>(v) || em.HasComponent<KnockedOut>(v) || em.HasComponent<Captive>(v)) continue;
                var who = em.GetComponentData<Villager>(v);
                if (!who.IsTrader && !who.Retired && Professions.Fights(who.Profession)
                    && math.distancesq((float3)cell, em.GetComponentData<VillagerBody>(v).Position) <= 100) return true;
            }
            return false;
        }

        // One encounter per leg. The deadline and the outcome survive saving and rerouting.
        static void Intercept(EntityManager em, Entity e, double now, ref Outpost post)
        {
            if (post.PassedPatrol || post.Trip == 0) return;
            var goods = em.GetBuffer<OutpostGoods>(e);
            int cargo = post.CargoFood + post.CargoTools;
            foreach (var g in goods) cargo += g.Cargo;
            if (cargo == 0) return;
            if (post.Escort != Entity.Null || HelpNearby(em, post.CartCell))
            {
                post.AmbushUntil = 0;
                post.PassedPatrol = true;
                ColonyLog.Post(em, "A patrulha orc recuou. A carga está a salvo.", MessageKind.Trade, post.CartCell);
                return;
            }
            if (post.AmbushUntil == 0)
            {
                post.AmbushUntil = now + WorldTime.DayLength / 24;
                ColonyLog.Post(em, "Orcs cercaram a carroça! Leve um combatente até ela em uma hora para salvar a carga.", MessageKind.Danger, post.CartCell);
                return;
            }
            if (now < post.AmbushUntil) return;
            int lost = (cargo + 1) / 2;
            int left = lost;
            int Take(int amount)
            {
                int n = math.min(left, amount);
                left -= n;
                return amount - n;
            }
            post.CargoFood = Take(post.CargoFood);
            post.CargoTools = Take(post.CargoTools);
            for (int i = 0; i < goods.Length && left > 0; i++)
            {
                var g = goods[i];
                g.Cargo = Take(g.Cargo);
                goods[i] = g;
            }
            post.LostCargo += lost;
            post.AmbushUntil = 0;
            post.PassedPatrol = true;
            ColonyLog.Post(em, $"Os orcs saquearam a carroça. Perdas na viagem: {lost} de {cargo}.", MessageKind.Danger, post.CartCell);
        }

        static void Threat(EntityManager em, Entity colony, Entity e, double now, ref Outpost post)
        {
            post.Contested = false;
            if (!em.HasComponent<OrcCamp>(colony) || em.GetComponentData<OrcCamp>(colony).Cleared ||
                (em.HasComponent<DefenseRules>(colony) && em.GetComponentData<DefenseRules>(colony).Difficulty == Difficulty.Peaceful))
            {
                post.AmbushUntil = 0;
                return;
            }
            OrcCamp camp = em.GetComponentData<OrcCamp>(colony);
            post.Contested = math.distancesq((float2)post.Site.xz, camp.Location) <= 30 * 30;
            if (!post.Contested)
            {
                if (!camp.Built || post.Trip == 0 || math.distancesq((float2)post.CartCell.xz, camp.Location) > 12 * 12)
                {
                    post.AmbushUntil = 0;
                    return;
                }
                Intercept(em, e, now, ref post);
            }
            if (camp.Provoked || now < camp.NextRaid) return;
            camp.Provoked = true;
            camp.NextRaid = now + WorldTime.DayLength / 8.0;
            em.SetComponentData(colony, camp);
        }

        bool Load(Entity e, ref Outpost post)
        {
            EntityManager em = EntityManager;
            int crew = em.GetBuffer<OutpostCrew>(e, true).Length;
            int limit = Outposts.FoodLoad + TownGovernments.OutpostShippingBudgetBonus(em);
            if (crew > 0)
            {
                post.CargoFood = Outposts.LoadFood(em, math.min(limit, math.max(0, 5 * crew - post.Food)));
                if (post.Tools < 2 && Trade.TakeFromStock(em, Item.Pickaxe, 1)) post.CargoTools = 1;
            }
            foreach (OutpostGoods goods in em.GetBuffer<OutpostGoods>(e, true))
                if (goods.Stored > 0) return true;
            return post.CargoFood > 0 || post.CargoTools > 0;
        }

        void Work(Entity e, int crew, in VoxelWorldConfig config, in TerrainContext terrain, in VoxelWorldState state,
            DynamicBuffer<VoxelEditRequest> edits, ref Outpost post)
        {
            if (crew == 0) return;
            int fed = math.min(crew, post.Food);
            post.Food -= fed;
            EntityManager em = EntityManager;
            var members = em.GetBuffer<OutpostCrew>(e, true);
            for (int i = 0; i < members.Length; i++)
            {
                Entity member = members[i].Villager;
                VillagerNeeds needs = em.GetComponentData<VillagerNeeds>(member);
                needs.Food = i < fed ? 0.8f : math.max(0f, needs.Food - 0.25f);
                needs.Energy = math.max(needs.Energy, 0.55f);
                em.SetComponentData(member, needs);
            }
            if (post.Contested || post.DepositEmpty) return;
            for (int i = 0; i < fed && post.Tools > 0; i++)
            {
                if (post.Trip != 0 && members[i].Villager == post.Escort) continue;
                if (!Mine(e, config, terrain, state, edits, ref post)) break;
                if (++post.ToolWear < Outposts.ToolUses) continue;
                post.ToolWear = 0;
                post.Tools--;
            }
        }

        bool Mine(Entity e, in VoxelWorldConfig config, in TerrainContext terrain, in VoxelWorldState state,
            DynamicBuffer<VoxelEditRequest> edits, ref Outpost post)
        {
            const int Width = 11, Depth = 9, Limit = Width * Width * Depth;
            EntityManager em = EntityManager;
            for (int attempt = 0; attempt < 30 && post.MiningCursor < Limit; attempt++)
            {
                int n = post.MiningCursor++;
                int column = (n % (Width * Width)) * 43 % (Width * Width);
                int2 p = post.Site.xz + new int2(column % Width - Width / 2, column / Width - Width / 2);
                TerrainColumn c = TerrainGenerator.Column(p.x, p.y, terrain);
                int3 at = new int3(p.x, c.Surface - 7 - n / (Width * Width), p.y);
                if (!VoxelMath.IsVoxelInWorld(at, config) || c.HasWater) continue;
                int3 sub = VoxelMath.WorldToSubchunk(at, config.SubchunkSize);
                int index = VoxelMath.LocalIndex(at - sub * config.SubchunkSize, config.SubchunkSize);
                if (state.Deltas.ContainsKey(new VoxelDeltaKey(sub, index))) continue;
                bool pending = false;
                foreach (VoxelEditRequest edit in edits)
                    if (edit.Voxel.Equals(at)) { pending = true; break; }
                if (pending) continue;
                ushort block = TerrainGenerator.BlockAt(at.y, c, config.MinY);
                if (!Geology.IsHostRock(block)) continue;
                ushort ore = Geology.OreAt(at, terrain);
                if (ore != BlockIds.Air) block = ore;
                Item item = BlockIds.IsOre(block) ? ItemCatalog.OreOf(block) : Item.Stone;
                edits.Add(new VoxelEditRequest { Voxel = at, Block = BlockIds.Air });
                var goods = em.GetBuffer<OutpostGoods>(e);
                for (int i = 0; i < goods.Length; i++)
                {
                    var g = goods[i];
                    if (g.Item != item) continue;
                    g.Stored++;
                    goods[i] = g;
                    return true;
                }
                goods.Add(new OutpostGoods { Item = item, Stored = 1 });
                return true;
            }
            post.DepositEmpty = post.MiningCursor >= Limit;
            return false;
        }

        void Advance(Entity e, double now, in CartSurface surface, DynamicBuffer<OutpostRoad> road,
            NativeList<Delivery> deliveries, ref Outpost post)
        {
            float end = math.min(road.Length - 1, post.Progress + (float)math.max(0.0, now - post.LastTravel) * 2.4f);
            post.LastTravel = now;
            int current = math.clamp((int)post.Progress, 0, road.Length - 1);
            int last = math.min((int)math.ceil(end), road.Length - 1);
            for (int i = current + 1; i <= last; i++)
            {
                if (surface.Standable(road[i].Cell) && Outposts.CanCartStep(road[i - 1].Cell, road[i].Cell)) continue;
                post.CartCell = road[i - 1].Cell;
                post.RouteBlocked = true;
                post.NextRoute = now + Outposts.SupplyInterval;
                road.Clear();
                return;
            }
            post.Progress = end;
            post.CartCell = road[(int)end].Cell;
            if (end < road.Length - 1) return;
            road.Clear();
            post.PassedPatrol = false;
            post.NextRoute = now;
            if (post.Trip == 1)
            {
                post.Food += post.CargoFood;
                post.Tools += post.CargoTools;
                post.CargoFood = post.CargoTools = 0;
                var stored = EntityManager.GetBuffer<OutpostGoods>(e);
                int capacity = 24 + TownGovernments.OutpostShippingBudgetBonus(EntityManager);
                for (int i = 0; i < stored.Length && capacity > 0; i++)
                {
                    var goods = stored[i];
                    int load = math.min(goods.Stored, capacity);
                    goods.Cargo += load;
                    goods.Stored -= load;
                    capacity -= load;
                    stored[i] = goods;
                }
                post.Trip = 2;
                return;
            }

            var returning = EntityManager.GetBuffer<OutpostGoods>(e);
            int delivered = 0;
            for (int i = 0; i < returning.Length; i++)
            {
                var goods = returning[i];
                if (goods.Cargo <= 0) continue;
                deliveries.Add(new Delivery { At = post.CartCell, Item = goods.Item, Count = goods.Cargo });
                delivered += goods.Cargo;
                goods.Cargo = 0;
                returning[i] = goods;
            }
            if (delivered > 0)
            {
                post.Deliveries++;
                post.Delivered += delivered;
            }
            post.Trip = 0;
            post.NextRoute = now + Outposts.SupplyInterval;
        }
    }
}
