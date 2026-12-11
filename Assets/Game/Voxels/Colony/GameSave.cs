using System;
using System.Collections.Generic;
using System.IO;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Village
{
    /// <summary>
    /// Saving and loading a whole game: the voxel world (seed and edits, VoxelWorldSave's binary
    /// format) plus the colony as JSON — villagers, stockpiles, items, fields, sites, placed
    /// objects, orders, towns and the clock. What is rebuilt rather than saved: paths and current
    /// tasks (villagers decide again), visiting traders, water that moved (known limit).
    /// </summary>
    public static class GameSave
    {
        public const int Version = 1;

        [Serializable] public struct V3 { public int x, y, z; public V3(int3 v) { x = v.x; y = v.y; z = v.z; } public int3 I => new int3(x, y, z); }

        [Serializable] public class SlotDto { public int item, count; }
        [Serializable] public class StockpileDto { public V3 min; public int sx, sz; public List<SlotDto> slots = new List<SlotDto>(); }
        [Serializable] public class GroundDto { public int item, count; public V3 cell; }
        [Serializable] public class HarvestDto { public int kind; public V3 voxel; }
        [Serializable] public class CellDto { public int stage; public float growth; }
        [Serializable] public class FieldDto { public V3 min; public int sx, sz; public List<CellDto> cells = new List<CellDto>(); }
        [Serializable] public class VillagerDto
        {
            public string name; public int id, profession, experience, trait; public uint look; public bool haul, build;
            public float food, energy, mood, bed, table, health, x, y, z, heading; public int carryItem, carryCount;
        }
        [Serializable] public class TaskDto { public V3 v; public int block, stage; public bool done; }
        [Serializable] public class TowerDto { public V3 b; public int h; }
        [Serializable] public class SiteDto
        {
            public int builders; public float seconds; public bool mining; public int total;
            public List<TaskDto> tasks = new List<TaskDto>(); public List<TowerDto> towers = new List<TowerDto>();
        }
        [Serializable] public class PartDto
        {
            public int kind, orientation; public V3 anchor; public bool hasBuild, built; public int have1, have2, produced;
            public int closed; // gearbox sides that refuse to connect (MechanicalPart.Closed)
            public bool open;  // a window's shutters (Hinged)
        }
        [Serializable] public class OrderDto { public int recipe, mode, amount, made; public bool automatic, finished; }
        [Serializable] public class TownDto
        {
            public string name, description; public int lx, lz, population; public float relation, prosperity;
            public int p1, p2, w1, w2, requestItem, requestCount, requestReward; public double nextTrader, requestUntil, nextDay;
        }
        [Serializable] public class ColonyDto
        {
            public int version = Version;
            public double time; public float timeScale; public int coins; public V3 banner; public int milestones;
            public bool raining; public double weatherUntil; public uint weatherSeed;
            /// <summary>Underground regions the villagers have seen (see Exploration).</summary>
            public List<V3> explored = new List<V3>();
            public List<HarvestDto> harvest = new List<HarvestDto>();
            public List<StockpileDto> stockpiles = new List<StockpileDto>();
            public List<GroundDto> ground = new List<GroundDto>();
            public List<FieldDto> fields = new List<FieldDto>();
            public List<VillagerDto> villagers = new List<VillagerDto>();
            public List<SiteDto> sites = new List<SiteDto>();
            public List<PartDto> parts = new List<PartDto>();
            public List<OrderDto> orders = new List<OrderDto>();
            public List<TownDto> towns = new List<TownDto>();
            public List<string> log = new List<string>();
        }

        public static string Folder => Path.Combine(Application.persistentDataPath, "aconchego");
        static string WorldFile(string folder) => Path.Combine(folder, "world.vox");
        static string ColonyFile(string folder) => Path.Combine(folder, "colony.json");

        public static bool Exists(string folder = null) =>
            File.Exists(WorldFile(folder ?? Folder)) && File.Exists(ColonyFile(folder ?? Folder));

        // ------------------------------------------------------------------ save

        public static void Save(EntityManager em, string folder = null)
        {
            folder ??= Folder;
            Directory.CreateDirectory(folder);
            VoxelWorldSave.WriteFile(WorldFile(folder), VoxelWorldSave.Capture(em));
            File.WriteAllText(ColonyFile(folder), JsonUtility.ToJson(Capture(em), prettyPrint: false));
        }

        public static ColonyDto Capture(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            var dto = new ColonyDto
            {
                time = em.GetComponentData<WorldTime>(colony).Seconds,
                raining = em.HasComponent<Weather>(colony) && em.GetComponentData<Weather>(colony).Raining,
                weatherUntil = em.HasComponent<Weather>(colony) ? em.GetComponentData<Weather>(colony).Until : 0,
                weatherSeed = em.HasComponent<Weather>(colony) ? em.GetComponentData<Weather>(colony).Seed : 0,
                timeScale = math.max(1f, em.GetComponentData<ColonyClock>(colony).TimeScale),
                coins = em.GetComponentData<Treasury>(colony).Coins,
                banner = em.HasComponent<ColonyBanner>(colony) ? new V3(em.GetComponentData<ColonyBanner>(colony).Cell) : default,
                milestones = em.HasComponent<ColonyMilestones>(colony) ? em.GetComponentData<ColonyMilestones>(colony).Reached : 0,
            };
            using (var stateQuery = em.CreateEntityQuery(typeof(VoxelWorldState)))
            {
                if (!stateQuery.IsEmpty)
                {
                    VoxelWorldState state = stateQuery.GetSingleton<VoxelWorldState>();
                    if (state.Explored.IsCreated)
                        foreach (int3 region in state.Explored) dto.explored.Add(new V3(region));
                }
            }
            foreach (HarvestOrder h in em.GetBuffer<HarvestOrder>(colony))
                dto.harvest.Add(new HarvestDto { kind = (int)h.Kind, voxel = new V3(h.Voxel) });
            foreach (ColonyMessage m in em.GetBuffer<ColonyMessage>(colony))
                dto.log.Add(m.Text.ToString());

            foreach (Entity e in All(em, typeof(Stockpile)))
            {
                Stockpile p = em.GetComponentData<Stockpile>(e);
                var s = new StockpileDto { min = new V3(p.Min), sx = p.Size.x, sz = p.Size.y };
                foreach (StockpileSlot slot in em.GetBuffer<StockpileSlot>(e))
                    s.slots.Add(new SlotDto { item = (int)slot.Item, count = slot.Count });
                dto.stockpiles.Add(s);
            }
            foreach (Entity e in All(em, typeof(GroundItem)))
            {
                GroundItem g = em.GetComponentData<GroundItem>(e);
                dto.ground.Add(new GroundDto { item = (int)g.Item, count = g.Count, cell = new V3(g.Cell) });
            }
            foreach (Entity e in All(em, typeof(Field)))
            {
                Field f = em.GetComponentData<Field>(e);
                var fd = new FieldDto { min = new V3(f.Min), sx = f.Size.x, sz = f.Size.y };
                foreach (FieldCell c in em.GetBuffer<FieldCell>(e))
                    fd.cells.Add(new CellDto { stage = (int)c.Stage, growth = c.Growth });
                dto.fields.Add(fd);
            }
            foreach (Entity e in All(em, typeof(Villager)))
            {
                Villager v = em.GetComponentData<Villager>(e);
                if (v.IsTrader) continue;
                VillagerNeeds n = em.GetComponentData<VillagerNeeds>(e);
                VillagerBody b = em.GetComponentData<VillagerBody>(e);
                Carrying c = em.GetComponentData<Carrying>(e);
                CraftBag bag = em.GetComponentData<CraftBag>(e);
                // Whatever was brought to a station but not yet used comes back as carried items.
                if (c.Count == 0 && bag.NA > 0) c = new Carrying { Item = bag.A, Count = bag.NA };
                float3 p = VillagerBody.Centre(b.Feet);
                dto.villagers.Add(new VillagerDto
                {
                    name = v.Name.ToString(), id = v.Id, profession = (int)v.Profession, experience = v.Experience, look = v.Look, trait = (int)v.Trait,
                    haul = v.CanHaul, build = v.CanBuild, food = n.Food, energy = n.Energy, mood = n.Mood, health = n.Health,
                    bed = n.BedComfort, table = n.TableComfort, x = p.x, y = p.y, z = p.z, heading = b.Heading,
                    carryItem = (int)c.Item, carryCount = c.Count,
                });
            }
            foreach (Entity e in All(em, typeof(ConstructionSite)))
            {
                ConstructionSite s = em.GetComponentData<ConstructionSite>(e);
                if (s.Status == SiteStatus.Complete) continue;
                var sd = new SiteDto { builders = s.Builders, seconds = s.SecondsPerVoxel, mining = s.Mining, total = s.Total };
                foreach (BuildTask t in em.GetBuffer<BuildTask>(e))
                    sd.tasks.Add(new TaskDto { v = new V3(t.Voxel), block = t.Block, stage = (int)t.Stage, done = t.Done });
                foreach (ScaffoldTower t in em.GetBuffer<ScaffoldTower>(e))
                    sd.towers.Add(new TowerDto { b = new V3(t.Base), h = t.Height });
                dto.sites.Add(sd);
            }
            foreach (Entity e in All(em, typeof(MechanicalPart)))
            {
                MechanicalPart part = em.GetComponentData<MechanicalPart>(e);
                var pd = new PartDto { kind = (int)part.Kind, orientation = part.Orientation, anchor = new V3(part.Anchor), closed = part.Closed,
                    open = em.HasComponent<Hearth.Voxels.Mechanics.Hinged>(e) && em.GetComponentData<Hearth.Voxels.Mechanics.Hinged>(e).Open };
                if (em.HasComponent<ObjectBuild>(e))
                {
                    ObjectBuild ob = em.GetComponentData<ObjectBuild>(e);
                    pd.hasBuild = true;
                    pd.built = ob.Built;
                    pd.have1 = ob.Have1;
                    pd.have2 = ob.Have2;
                }
                if (em.HasComponent<Machine>(e)) pd.produced = em.GetComponentData<Machine>(e).Produced;
                dto.parts.Add(pd);
            }
            foreach (Entity e in All(em, typeof(ProductionOrder)))
            {
                ProductionOrder o = em.GetComponentData<ProductionOrder>(e);
                if (o.Finished && o.Automatic) continue;
                dto.orders.Add(new OrderDto { recipe = o.Recipe, mode = (int)o.Mode, amount = o.Amount, made = o.Made, automatic = o.Automatic, finished = o.Finished });
            }
            foreach (Entity e in All(em, typeof(Town)))
            {
                Town t = em.GetComponentData<Town>(e);
                dto.towns.Add(new TownDto
                {
                    name = t.Name.ToString(), description = t.Description.ToString(), lx = t.Location.x, lz = t.Location.y,
                    population = t.Population, relation = t.Relation, prosperity = t.Prosperity,
                    p1 = (int)t.Produces1, p2 = (int)t.Produces2, w1 = (int)t.Wants1, w2 = (int)t.Wants2,
                    requestItem = (int)t.RequestItem, requestCount = t.RequestCount, requestReward = t.RequestReward,
                    nextTrader = t.NextTrader, requestUntil = t.RequestUntil, nextDay = t.NextDay,
                });
            }
            return dto;
        }

        static List<Entity> All(EntityManager em, Type type)
        {
            using var query = em.CreateEntityQuery(type);
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            return new List<Entity>(entities.ToArray());
        }

        // ------------------------------------------------------------------ load

        /// <summary>First half of loading: create the world from the save (edits are queued).
        /// Load the area around the returned banner, let it stream in, then call RestoreColony.</summary>
        public static ColonyDto BeginLoad(EntityManager em, string folder = null)
        {
            folder ??= Folder;
            VoxelWorldSave.Restore(em, VoxelWorldSave.ReadFile(WorldFile(folder)));
            ColonyDto dto = JsonUtility.FromJson<ColonyDto>(File.ReadAllText(ColonyFile(folder)));
            if (dto == null || dto.version != Version)
                throw new InvalidDataException("Save from another version of the game.");
            return dto;
        }

        public static void RestoreColony(EntityManager em, ColonyDto dto)
        {
            Entity colony = Colony.Ensure(em);
            if (!em.HasComponent<ColonyRules>(colony)) em.AddComponent<ColonyRules>(colony);
            em.SetComponentData(colony, new ColonyRules { VillagersDoTheWork = true });
            if (!em.HasComponent<ColonyBanner>(colony)) em.AddComponent<ColonyBanner>(colony);
            em.SetComponentData(colony, new ColonyBanner { Cell = dto.banner.I });
            em.SetComponentData(colony, new Treasury { Coins = dto.coins });
            em.SetComponentData(colony, new WorldTime { Seconds = dto.time });
            if (dto.weatherUntil > 0)
                em.AddComponentData(colony, new Weather { Raining = dto.raining, Until = dto.weatherUntil, Seed = dto.weatherSeed });
            em.SetComponentData(colony, new ColonyClock { TimeScale = dto.timeScale });
            if (!em.HasComponent<ColonyMilestones>(colony)) em.AddComponent<ColonyMilestones>(colony);
            em.SetComponentData(colony, new ColonyMilestones { Reached = dto.milestones });
            using (var stateQuery = em.CreateEntityQuery(typeof(VoxelWorldState)))
            {
                VoxelWorldState state = stateQuery.GetSingleton<VoxelWorldState>();
                if (state.Explored.IsCreated && dto.explored != null && dto.explored.Count > 0)
                {
                    foreach (V3 region in dto.explored) state.Explored.Add(region.I);
                    foreach (var pair in state.LoadedSubchunks)
                        if (em.HasComponent<MeshDirty>(pair.Value)) em.SetComponentEnabled<MeshDirty>(pair.Value, true);
                }
            }
            DynamicBuffer<HarvestOrder> harvest = em.GetBuffer<HarvestOrder>(colony);
            foreach (HarvestDto h in dto.harvest) harvest.Add(new HarvestOrder { Kind = (HarvestKind)h.kind, Voxel = h.voxel.I });
            foreach (string line in dto.log)
            {
                var text = new FixedString128Bytes();
                text.CopyFromTruncated(line);
                em.GetBuffer<ColonyMessage>(colony).Add(new ColonyMessage { Text = text, Time = dto.time });
            }

            foreach (StockpileDto s in dto.stockpiles)
            {
                Entity pile = StockpileOps.Create(em, s.min.I, new int2(s.sx, s.sz));
                DynamicBuffer<StockpileSlot> slots = em.GetBuffer<StockpileSlot>(pile);
                for (int i = 0; i < slots.Length && i < s.slots.Count; i++)
                    slots[i] = new StockpileSlot { Item = (Item)s.slots[i].item, Count = s.slots[i].count };
            }
            foreach (GroundDto g in dto.ground)
            {
                Entity e = em.CreateEntity(typeof(GroundItem));
                em.SetComponentData(e, new GroundItem { Item = (Item)g.item, Count = g.count, Cell = g.cell.I });
            }
            foreach (FieldDto f in dto.fields)
            {
                Entity e = em.CreateEntity(typeof(Field), typeof(FieldCell));
                em.SetName(e, "Field");
                em.SetComponentData(e, new Field { Min = f.min.I, Size = new int2(f.sx, f.sz) });
                DynamicBuffer<FieldCell> cells = em.GetBuffer<FieldCell>(e);
                foreach (CellDto c in f.cells) cells.Add(new FieldCell { Stage = (CropStage)c.stage, Growth = c.growth });
            }
            foreach (VillagerDto v in dto.villagers)
            {
                var feet = (int3)math.floor(new float3(v.x, v.y + 0.01f, v.z));
                Entity e = ColonySetup.SpawnVillager(em, v.name, feet, (Profession)v.profession, v.look);
                Villager villager = em.GetComponentData<Villager>(e);
                villager.Experience = v.experience;
                villager.Trait = (Trait)v.trait;
                villager.CanHaul = v.haul;
                villager.CanBuild = v.build;
                em.SetComponentData(e, villager);
                em.SetComponentData(e, new VillagerNeeds { Food = v.food, Energy = v.energy, Mood = v.mood, BedComfort = v.bed, TableComfort = v.table,
                    Health = v.health > 0f ? v.health : 1f /* saves from before health */ });
                em.SetComponentData(e, new VillagerBody { Position = new float3(v.x, v.y, v.z), Heading = v.heading });
                em.SetComponentData(e, new Carrying { Item = (Item)v.carryItem, Count = v.carryCount });
            }
            foreach (SiteDto s in dto.sites)
            {
                Entity site = em.CreateEntity(typeof(ConstructionSite), typeof(BuildTask), typeof(ScaffoldTower));
                em.SetName(site, s.mining ? "DigSite" : "ConstructionSite");
                int remaining = 0;
                DynamicBuffer<BuildTask> tasks = em.GetBuffer<BuildTask>(site);
                foreach (TaskDto t in s.tasks)
                {
                    tasks.Add(new BuildTask { Voxel = t.v.I, Block = (ushort)t.block, Stage = (BuildStage)t.stage, Done = t.done });
                    if (!t.done) remaining++;
                }
                DynamicBuffer<ScaffoldTower> towers = em.GetBuffer<ScaffoldTower>(site);
                foreach (TowerDto t in s.towers) towers.Add(new ScaffoldTower { Base = t.b.I, Height = t.h });
                em.SetComponentData(site, new ConstructionSite
                {
                    Builders = s.builders, SecondsPerVoxel = s.seconds, Mining = s.mining,
                    Total = s.total, Remaining = remaining, Version = 1,
                });
            }
            foreach (PartDto p in dto.parts)
            {
                if (MechanicsApi.TryPlace(em, (PartKind)p.kind, p.anchor.I, (byte)p.orientation, out Entity part, built: !p.hasBuild, check: false) != PlaceError.None)
                    continue;
                if (p.hasBuild)
                {
                    ObjectBuild ob = em.GetComponentData<ObjectBuild>(part);
                    ob.Built = p.built;
                    ob.Have1 = p.have1;
                    ob.Have2 = p.have2;
                    em.SetComponentData(part, ob);
                }
                if (p.closed != 0) MechanicsApi.SetClosed(em, part, (ushort)p.closed);
                if (p.open && em.HasComponent<Hinged>(part)) em.SetComponentData(part, new Hinged { Open = true });
                if (em.HasComponent<Machine>(part))
                {
                    Machine m = em.GetComponentData<Machine>(part);
                    m.Produced = p.produced;
                    em.SetComponentData(part, m);
                }
            }
            foreach (OrderDto o in dto.orders)
            {
                Entity e = ProductionApi.AddOrder(em, o.recipe, (OrderMode)o.mode, o.amount, o.automatic);
                ProductionOrder order = em.GetComponentData<ProductionOrder>(e);
                order.Made = o.made;
                order.Finished = o.finished;
                em.SetComponentData(e, order);
            }
            foreach (TownDto t in dto.towns)
            {
                Entity e = em.CreateEntity(typeof(Town));
                em.SetName(e, t.name);
                var town = new Town
                {
                    Location = new int2(t.lx, t.lz), Population = t.population, Relation = t.relation, Prosperity = t.prosperity,
                    Produces1 = (Item)t.p1, Produces2 = (Item)t.p2, Wants1 = (Item)t.w1, Wants2 = (Item)t.w2,
                    RequestItem = (Item)t.requestItem, RequestCount = t.requestCount, RequestReward = t.requestReward,
                    NextTrader = t.nextTrader, RequestUntil = t.requestUntil, NextDay = t.nextDay,
                };
                town.Name.CopyFromTruncated(t.name);
                town.Description.CopyFromTruncated(t.description);
                em.SetComponentData(e, town);
            }
        }
    }
}
