using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Inputs a crafter has already brought to its station, and the order it works for.</summary>
    public struct CraftBag : IComponentData
    {
        public Entity Order;
        public Item A;
        public int NA;
        public Item B;
        public int NB;
    }

    /// <summary>The player asked this villager to take up a profession (it fetches the tool).</summary>
    public struct ProfessionRequest : IComponentData
    {
        public Profession Wanted;
        public bool Pending;
    }

    public partial class VillagerSystem
    {
        // ================================================================== decisions

        void Decide(Entity v)
        {
            EntityManager em = EntityManager;
            Villager villager = em.GetComponentData<Villager>(v);
            if (villager.IsTrader)
            {
                Visit(v);
                return;
            }
            VillagerNeeds needs = em.GetComponentData<VillagerNeeds>(v);
            Carrying carried = Carried(v);

            if (needs.Food < VillagerRules.HungryBelow && TryEat(v)) return;
            if ((needs.Energy < VillagerRules.TiredBelow || (_time.IsNight && needs.Energy < 0.9f)) && TrySleep(v)) return;
            if (TryTakeProfession(v)) return;
            if (carried.Count > 0)
            {
                bool material = carried.Item == Item.Plank || carried.Item == Item.Stone;
                if (villager.CanBuild && material && TryBuild(v)) return;
                if (TryStore(v)) return;
            }
            if (TryCraft(v)) return;
            if (TryShutter(v)) return;
            switch (villager.Profession)
            {
                case Profession.Woodcutter: if (TryChop(v)) return; break;
                case Profession.Miner: if (TryMine(v)) return; break;
                case Profession.Farmer: if (TryFarm(v)) return; break;
            }
            if (villager.CanBuild && (TryBuildObject(v) || TryBuild(v))) return;
            if (TryForage(v)) return;
            if (villager.CanHaul && TryHaul(v)) return;
            Wander(v);
        }

        void Begin(Entity v, VillagerTask task, string status)
        {
            EntityManager.SetComponentData(v, task);
            SetStatus(v, status);
        }

        // ================================================================== execution

        void Execute(Entity v)
        {
            VillagerTask task = EntityManager.GetComponentData<VillagerTask>(v);
            switch (task.Kind)
            {
                case TaskKind.Wander: DoWander(v, task); break;
                case TaskKind.Eat: DoEat(v, task); break;
                case TaskKind.Sleep: DoSleep(v, task); break;
                case TaskKind.Haul: DoHaul(v, task); break;
                case TaskKind.Build:
                case TaskKind.Mine: DoBuild(v, task); break;
                case TaskKind.Scaffold: DoScaffold(v, task); break;
                case TaskKind.TakeDown: DoTakeDown(v, task); break;
                case TaskKind.Chop:
                case TaskKind.Forage: DoHarvest(v, task); break;
                case TaskKind.Till:
                case TaskKind.Plant:
                case TaskKind.Harvest: DoFarm(v, task); break;
                case TaskKind.Craft: DoCraft(v, task); break;
                case TaskKind.BuildObject: DoBuildObject(v, task); break;
                case TaskKind.TakeProfession: DoTakeProfession(v, task); break;
                case TaskKind.Visit: DoVisit(v, task); break;
                case TaskKind.Shutter: DoShutter(v, task); break;
                default: Finish(v); break;
            }
        }

        /// <summary>Count a work timer down; true when done.</summary>
        bool Work(Entity v, ref VillagerTask task, int3 target)
        {
            Face(v, target);
            task.Timer -= _dt * WorkSpeed(v);
            EntityManager.SetComponentData(v, task);
            return task.Timer <= 0f;
        }

        void Next(Entity v, ref VillagerTask task, byte step, float timer = 0f)
        {
            task.Step = step;
            task.Timer = timer;
            EntityManager.SetComponentData(v, task);
        }

        /// <summary>Walk to a free cell beside a placed object's footprint (Workplaces), not into it;
        /// if no side is free, as close as the old rule allows.</summary>
        bool WalkToStation(Entity v, Entity station, int3 target)
        {
            if (!EntityManager.Exists(station) || !EntityManager.HasComponent<MechanicalPart>(station))
                return WalkToWork(v, target, includeTarget: true);
            Workplaces.Spots(EntityManager, ref _w, station, _goals);
            return _goals.Count > 0 ? StartWalk(v, _goals) : WalkToWork(v, target);
        }

        /// <summary>The footprint cell of a station to face while working at it.</summary>
        int3 StationFacing(Entity v, Entity station, int3 target) =>
            EntityManager.Exists(station) && EntityManager.HasComponent<MechanicalPart>(station)
                ? Workplaces.Facing(EntityManager, station, EntityManager.GetComponentData<VillagerBody>(v).Feet)
                : target;

        bool WalkToWork(Entity v, int3 target, bool includeTarget = false)
        {
            Nav.WorkSpots(ref _w, target, _goals);
            if (includeTarget && Nav.IsWalkable(ref _w, target)) _goals.Add(target);
            return _goals.Count > 0 && StartWalk(v, _goals);
        }

        // ------------------------------------------------------------------ idle

        void Wander(Entity v)
        {
            EntityManager em = EntityManager;
            int3 home = em.GetComponentData<VillagerBody>(v).Feet;
            using (var bannerQuery = em.CreateEntityQuery(typeof(ColonyBanner)))
                if (!bannerQuery.IsEmpty) home = bannerQuery.GetSingleton<ColonyBanner>().Cell;
            int2 offset = _random.NextInt2(-7, 8);
            if (Nav.TryStandNear(ref _w, home.xz + offset, home.y, 4, out int3 spot) && StartWalk(v, spot))
            {
                Begin(v, new VillagerTask { Kind = TaskKind.Wander, Step = 1, Timer = _random.NextFloat(2f, 6f) }, "à toa");
                return;
            }
            SetStatus(v, "à toa");
        }

        void DoWander(Entity v, VillagerTask task)
        {
            task.Timer -= _dt;
            EntityManager.SetComponentData(v, task);
            if (task.Timer <= 0f) Finish(v);
        }

        // ------------------------------------------------------------------ windows

        EntityQuery _windows;

        /// <summary>Windows stand open by day (6:30 to 20:00) and shut at night and in the rain.</summary>
        bool WindowsWantOpen => _time.Hour >= 6.5f && _time.Hour < 20f && !WeatherSystem.IsRaining(EntityManager);

        /// <summary>Whoever is free sees to a window that is not as it should be: walks to it from
        /// inside the house and opens or shuts it.</summary>
        bool TryShutter(Entity v)
        {
            EntityManager em = EntityManager;
            if (_windows == default) _windows = em.CreateEntityQuery(typeof(MechanicalPart), typeof(Hinged));
            if (_windows.IsEmpty) return false;
            bool open = WindowsWantOpen;
            int3 feet = em.GetComponentData<VillagerBody>(v).Feet;
            using NativeArray<Entity> windows = _windows.ToEntityArray(Allocator.Temp);
            Entity best = Entity.Null;
            float bestDistance = float.MaxValue;
            foreach (Entity w in windows)
            {
                if (em.GetComponentData<MechanicalPart>(w).Kind != PartKind.Window) continue; // doors open by themselves
                if (em.GetComponentData<Hinged>(w).Open == open) continue;
                if (_objectUse.TryGetValue(w, out Entity user) && user != v && em.Exists(user)) continue;
                float d = math.lengthsq(em.GetComponentData<MechanicalPart>(w).Anchor - feet);
                if (d < bestDistance) { bestDistance = d; best = w; }
            }
            if (best == Entity.Null) return false;
            MechanicalPart window = em.GetComponentData<MechanicalPart>(best);
            PartCatalog.WindowStand(window.Anchor, window.Orientation, out int3 stand, out _);
            if (!StartWalk(v, stand)) return false;
            _objectUse[best] = v;
            Begin(v, new VillagerTask { Kind = TaskKind.Shutter, Entity = best, Index = open ? 1 : 0, Target = stand },
                open ? "abrindo a janela" : "fechando a janela");
            return true;
        }

        void DoShutter(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (!em.Exists(task.Entity) || !em.HasComponent<Hinged>(task.Entity)) { Finish(v); return; }
            if (task.Step == 0)
            {
                // Arrived inside, in front of it: face it and reach out.
                MechanicalPart window = em.GetComponentData<MechanicalPart>(task.Entity);
                PartCatalog.WindowStand(window.Anchor, window.Orientation, out _, out float heading);
                VillagerBody body = em.GetComponentData<VillagerBody>(v);
                body.Position = PartCatalog.WindowStandPoint(window.Anchor, window.Orientation); // in front of its middle
                body.Heading = heading;
                body.Working = true;
                em.SetComponentData(v, body);
                Next(v, ref task, 1, 1.2f);
                return;
            }
            task.Timer -= _dt;
            em.SetComponentData(v, task);
            if (task.Timer > 0f) return;
            em.SetComponentData(task.Entity, new Hinged { Open = task.Index == 1 });
            Finish(v);
        }

        // ------------------------------------------------------------------ food and sleep

        bool CoolingDown(Entity v, TaskKind kind) => _needCooldown.TryGetValue((v, kind), out double until) && until > _now;

        bool TryEat(Entity v)
        {
            if (CoolingDown(v, TaskKind.Eat)) return false;
            Item food = default;
            foreach (Item f in ItemCatalog.Foods)
                if (Available(v, f, 1)) { food = f; break; } // the best there is
            if (!ItemCatalog.IsFood(food) || !Available(v, food, 1))
            {
                SetStatus(v, "com fome, sem comida");
                return false;
            }
            Begin(v, new VillagerTask { Kind = TaskKind.Eat, Item = food, Count = 1 }, "indo comer");
            return true;
        }

        void DoEat(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (task.Step <= 1)
            {
                if (!Fetch(v, ref task, task.Item, 1)) return;
                // A chair at a table, if there is a free one; otherwise eat here.
                task.Index = 0;
                Entity chair = FreeObject(PartKind.Chair, v, requireTable: true);
                if (chair != Entity.Null && StartWalk(v, em.GetComponentData<MechanicalPart>(chair).Anchor))
                {
                    _objectUse[chair] = v;
                    task.Index = 1;
                    task.Entity = chair;
                }
                Next(v, ref task, 2, 4f);
                SetStatus(v, "comendo");
                return;
            }
            if (task.Index == 1 && em.Exists(task.Entity) && em.HasComponent<MechanicalPart>(task.Entity))
            {
                // Seated on the chair's use spot, facing as it does.
                MechanicalPart chairPart = em.GetComponentData<MechanicalPart>(task.Entity);
                VillagerBody seated = em.GetComponentData<VillagerBody>(v);
                PartCatalog.UseInWorld(chairPart.Kind, chairPart.Anchor, chairPart.Orientation, out seated.Position, out seated.Heading, out _);
                seated.Working = true;
                em.SetComponentData(v, seated);
                task.Timer -= _dt * WorkSpeed(v);
                em.SetComponentData(v, task);
                if (task.Timer > 0f) return;
            }
            else if (!Work(v, ref task, em.GetComponentData<VillagerBody>(v).Feet + new int3(0, 0, 1))) return;
            Carrying c = Carried(v);
            if (c.Item == task.Item && c.Count > 0) SetCarried(v, c.Item, c.Count - 1);
            VillagerNeeds needs = em.GetComponentData<VillagerNeeds>(v);
            needs.Food = math.min(1f, needs.Food + ItemCatalog.FoodValue(task.Item));
            if (task.Index == 1) needs.TableComfort = 1f;
            em.SetComponentData(v, needs);
            Finish(v);
        }

        bool TrySleep(Entity v)
        {
            if (CoolingDown(v, TaskKind.Sleep)) return false;
            Entity bed = FreeObject(PartKind.Bed, v);
            if (bed != Entity.Null) _objectUse[bed] = v;
            Begin(v, new VillagerTask { Kind = TaskKind.Sleep, Entity = bed }, "indo dormir");
            return true;
        }

        void DoSleep(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (task.Step == 0)
            {
                if (task.Entity != Entity.Null && em.Exists(task.Entity)
                    && StartWalk(v, em.GetComponentData<MechanicalPart>(task.Entity).Anchor))
                {
                    Next(v, ref task, 1);
                    return;
                }
                task.Entity = Entity.Null;
                Next(v, ref task, 1);
                return;
            }
            VillagerBody body = em.GetComponentData<VillagerBody>(v);
            body.Sleeping = true;
            if (task.Entity != Entity.Null && em.Exists(task.Entity))
            {
                // Laid in the bed's use spot (the drawing lays them down from there).
                MechanicalPart bed = em.GetComponentData<MechanicalPart>(task.Entity);
                PartCatalog.UseInWorld(bed.Kind, bed.Anchor, bed.Orientation, out body.Position, out body.Heading, out _);
            }
            em.SetComponentData(v, body);
            SetStatus(v, task.Entity != Entity.Null ? "dormindo na cama" : "dormindo no chão");
            VillagerNeeds needs = em.GetComponentData<VillagerNeeds>(v);
            bool rested = needs.Energy >= 0.99f || (!_time.IsNight && needs.Energy > 0.65f);
            if (!rested) return;
            if (task.Entity != Entity.Null) needs.BedComfort = 1f;
            em.SetComponentData(v, needs);
            body.Sleeping = false;
            body.Position = VillagerBody.Centre(body.Feet);
            em.SetComponentData(v, body);
            Finish(v);
        }

        /// <summary>A built object of a kind nobody else is using (a chair: next to a table), nearest first.</summary>
        Entity FreeObject(PartKind kind, Entity v, bool requireTable = false)
        {
            EntityManager em = EntityManager;
            float3 at = em.GetComponentData<VillagerBody>(v).Position;
            Entity best = Entity.Null;
            float bestDistance = float.MaxValue;
            using NativeArray<Entity> objects = _objects.ToEntityArray(Allocator.Temp);
            foreach (Entity o in objects)
            {
                MechanicalPart part = em.GetComponentData<MechanicalPart>(o);
                if (part.Kind != kind || !MechanicsSystem.IsBuilt(em, o)) continue;
                if (_objectUse.TryGetValue(o, out Entity user) && user != v && em.Exists(user)) continue;
                if (Unreachable(part.Anchor)) continue;
                if (requireTable && !NextTo(PartKind.Table, part.Anchor)) continue;
                float d = math.distancesq(at, part.Anchor);
                if (d < bestDistance) { bestDistance = d; best = o; }
            }
            return best;
        }

        bool NextTo(PartKind kind, int3 cell)
        {
            using NativeArray<MechanicalPart> parts = _objects.ToComponentDataArray<MechanicalPart>(Allocator.Temp);
            foreach (MechanicalPart p in parts)
                if (p.Kind == kind && math.cmax(math.abs(p.Anchor - cell)) <= 1) return true;
            return false;
        }

        // ------------------------------------------------------------------ professions

        bool TryTakeProfession(Entity v)
        {
            EntityManager em = EntityManager;
            if (!em.HasComponent<ProfessionRequest>(v)) return false;
            ProfessionRequest request = em.GetComponentData<ProfessionRequest>(v);
            if (!request.Pending) return false;
            Villager villager = em.GetComponentData<Villager>(v);
            if (villager.Profession == request.Wanted)
            {
                em.SetComponentData(v, new ProfessionRequest());
                return false;
            }
            if (!Professions.Tool(request.Wanted, out Item tool))
            {
                // Back to worker: the old tool goes back to the stock.
                if (Professions.Tool(villager.Profession, out Item old))
                    StockpileOps.Drop(em, old, 1, em.GetComponentData<VillagerBody>(v).Feet);
                villager.Profession = Profession.Worker;
                villager.Experience = 0;
                em.SetComponentData(v, villager);
                em.SetComponentData(v, new ProfessionRequest());
                return false;
            }
            if (!Available(v, tool, 1))
            {
                SetStatus(v, "esperando " + ItemCatalog.Name(tool).ToLowerInvariant());
                return false;
            }
            Begin(v, new VillagerTask { Kind = TaskKind.TakeProfession, Item = tool, Count = 1 }, "buscando ferramenta");
            return true;
        }

        void DoTakeProfession(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (!Fetch(v, ref task, task.Item, 1)) return;
            ProfessionRequest request = em.GetComponentData<ProfessionRequest>(v);
            Villager villager = em.GetComponentData<Villager>(v);
            if (Professions.Tool(villager.Profession, out Item old))
                StockpileOps.Drop(em, old, 1, em.GetComponentData<VillagerBody>(v).Feet);
            villager.Profession = request.Wanted;
            villager.Experience = 0;
            em.SetComponentData(v, villager);
            em.SetComponentData(v, new ProfessionRequest());
            Carrying c = Carried(v);
            SetCarried(v, c.Item, c.Count - 1);
            ColonyLog.Post(em, $"{villager.Name} agora é {Professions.Name(villager.Profession).ToLowerInvariant()}.");
            Finish(v);
        }

        // ------------------------------------------------------------------ hauling

        bool TryStore(Entity v)
        {
            Carrying c = Carried(v);
            if (c.Count <= 0) return false;
            if (!FindSlotFor(v, c.Item, out _, out _))
            {
                StockpileOps.Drop(EntityManager, c.Item, c.Count, EntityManager.GetComponentData<VillagerBody>(v).Feet);
                SetCarried(v, c.Item, 0);
                SetStatus(v, "estoque cheio");
                return false;
            }
            Begin(v, new VillagerTask { Kind = TaskKind.Haul, Step = 2 }, "guardando " + ItemCatalog.Name(c.Item).ToLowerInvariant());
            return true;
        }

        bool TryHaul(Entity v)
        {
            if (!HasStockpiles) return false;
            EntityManager em = EntityManager;
            float3 at = em.GetComponentData<VillagerBody>(v).Position;
            Entity best = Entity.Null;
            float bestDistance = float.MaxValue;
            using NativeArray<Entity> items = _groundItems.ToEntityArray(Allocator.Temp);
            foreach (Entity e in items)
            {
                GroundItem g = em.GetComponentData<GroundItem>(e);
                if (g.ReservedBy != Entity.Null && g.ReservedBy != v && em.Exists(g.ReservedBy)) continue;
                if (Unreachable(g.Cell) || PileAt(g.Cell) != Entity.Null) continue;
                float d = math.distancesq(at, g.Cell);
                if (d < bestDistance && FindSlotFor(v, g.Item, out _, out _)) { bestDistance = d; best = e; }
            }
            if (best == Entity.Null) return false;
            GroundItem item = em.GetComponentData<GroundItem>(best);
            item.ReservedBy = v;
            em.SetComponentData(best, item);
            Begin(v, new VillagerTask { Kind = TaskKind.Haul, Entity = best, Target = item.Cell }, "carregando " + ItemCatalog.Name(item.Item).ToLowerInvariant());
            return true;
        }

        void DoHaul(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            switch (task.Step)
            {
                case 0:
                    if (!em.Exists(task.Entity)) { Finish(v); return; }
                    if (!WalkToWork(v, task.Target, includeTarget: true))
                    {
                        Release(task.Entity, v);
                        Fail(v, task.Target, "sem caminho até o item");
                        return;
                    }
                    Next(v, ref task, 1);
                    return;
                case 1:
                {
                    if (!em.Exists(task.Entity)) { Finish(v); return; }
                    GroundItem g = em.GetComponentData<GroundItem>(task.Entity);
                    Carrying c = Carried(v);
                    if (c.Count > 0 && c.Item != g.Item)
                    {
                        StockpileOps.Drop(em, c.Item, c.Count, em.GetComponentData<VillagerBody>(v).Feet);
                        c = default;
                    }
                    int take = math.min(g.Count, ItemCatalog.CarryLimit(g.Item) - c.Count);
                    SetCarried(v, g.Item, c.Count + take);
                    g.Count -= take;
                    g.ReservedBy = Entity.Null;
                    if (g.Count <= 0) em.DestroyEntity(task.Entity);
                    else em.SetComponentData(task.Entity, g);
                    task.Entity = Entity.Null;
                    Next(v, ref task, 2);
                    return;
                }
                case 2:
                {
                    Carrying c = Carried(v);
                    if (c.Count <= 0) { Finish(v); return; }
                    if (!FindSlotFor(v, c.Item, out Entity pile, out int slot))
                    {
                        StockpileOps.Drop(em, c.Item, c.Count, em.GetComponentData<VillagerBody>(v).Feet);
                        SetCarried(v, c.Item, 0);
                        SetStatus(v, "estoque cheio");
                        Finish(v);
                        return;
                    }
                    int3 cell = em.GetComponentData<Stockpile>(pile).SlotCell(slot);
                    if (!StartWalk(v, cell))
                    {
                        MarkUnreachable(cell);
                        SetStatus(v, "sem caminho até o estoque");
                        Finish(v);
                        return;
                    }
                    task.Extra = cell;
                    Next(v, ref task, 3);
                    return;
                }
                default:
                {
                    Carrying c = Carried(v);
                    Entity pile = PileAt(task.Extra);
                    if (pile != Entity.Null && c.Count > 0)
                    {
                        int put = StockpileOps.Deposit(em.GetBuffer<StockpileSlot>(pile), c.Item, c.Count);
                        SetCarried(v, c.Item, c.Count - put);
                    }
                    if (Carried(v).Count > 0) { Next(v, ref task, 2); return; }
                    Finish(v);
                    return;
                }
            }
        }

        void Release(Entity item, Entity v)
        {
            if (!EntityManager.Exists(item) || !EntityManager.HasComponent<GroundItem>(item)) return;
            GroundItem g = EntityManager.GetComponentData<GroundItem>(item);
            if (g.ReservedBy != v) return;
            g.ReservedBy = Entity.Null;
            EntityManager.SetComponentData(item, g);
        }

        // ------------------------------------------------------------------ construction and mining

        bool TryBuild(Entity v) => TrySites(v, mining: false);

        bool TryMine(Entity v) => TrySites(v, mining: true);

        /// <summary>Is anyone up on a site (on its walls, roof or scaffolding, above its floor)? Its
        /// scaffolds stay up until they are down: they may be their only way down.</summary>
        bool SomeoneUpOn(Entity site)
        {
            DynamicBuffer<BuildTask> tasks = EntityManager.GetBuffer<BuildTask>(site);
            if (tasks.Length == 0) return false;
            int3 lo = tasks[0].Voxel, hi = lo;
            for (int i = 1; i < tasks.Length; i++) { lo = math.min(lo, tasks[i].Voxel); hi = math.max(hi, tasks[i].Voxel); }
            foreach (int3 f in _feet)
                if (f.y > lo.y + 3 && f.x >= lo.x - 2 && f.x <= hi.x + 2 && f.z >= lo.z - 2 && f.z <= hi.z + 2)
                    return true;
            return false;
        }

        bool TrySites(Entity v, bool mining)
        {
            if (_construction == null) return false;
            EntityManager em = EntityManager;
            using NativeArray<Entity> sites = _sites.ToEntityArray(Allocator.Temp);
            foreach (Entity site in sites)
            {
                ConstructionSite s = em.GetComponentData<ConstructionSite>(site);
                if (s.Status == SiteStatus.Complete || s.Builders > 0 || s.Mining != mining) continue;

                if (!mining && !SomeoneUpOn(site) && _construction.FindTakeDown(site, out ConstructionSystem.SiteWork down) && Reserve(down.TowerBase, v))
                {
                    Begin(v, new VillagerTask { Kind = TaskKind.TakeDown, Entity = site, Target = down.TowerBase }, "desmontando andaime");
                    return true;
                }

                _construction.Candidates(site, voxel => IsReserved(voxel, v) || _occupied.Contains(voxel), _candidates, 8);
                if (_candidates.Count == 0) continue;
                DynamicBuffer<BuildTask> tasks = em.GetBuffer<BuildTask>(site);
                int3 firstStuck = default;
                bool anyStuck = false, noMaterial = false;
                int tried = 0;
                foreach (var (index, spots) in _candidates)
                {
                    BuildTask t = tasks[index];
                    bool needs = Colony.CostOf(t.Block, out Item cost) && t.Block != BlockIds.Air;
                    if (needs && !Available(v, cost, 1)) { noMaterial = true; continue; }
                    if (spots.Count == 0 || Unreachable(t.Voxel))
                    {
                        if (!anyStuck) { anyStuck = true; firstStuck = t.Voxel; }
                        continue;
                    }
                    if (tried++ >= 3) break;
                    if (!Nav.FindPath(ref _w, em.GetComponentData<VillagerBody>(v).Feet, spots, _path))
                    {
                        if (!anyStuck) { anyStuck = true; firstStuck = t.Voxel; }
                        continue;
                    }
                    if (!Reserve(t.Voxel, v)) continue;
                    Begin(v, new VillagerTask
                    {
                        Kind = mining ? TaskKind.Mine : TaskKind.Build,
                        Entity = site,
                        Index = index,
                        Target = t.Voxel,
                        Block = t.Block,
                        Item = needs ? cost : default,
                        Count = needs ? 1 : 0,
                        Step = needs ? (byte)0 : (byte)2,
                    }, mining ? "escavando" : "construindo");
                    return true;
                }

                ConstructionSystem.SiteWork scaffold = default;
                bool canScaffold = false;
                if (anyStuck && !mining)
                {
                    canScaffold = _construction.PlanScaffoldFor(site, firstStuck, out scaffold);
                    if (!canScaffold)
                    {
                        // Out of reach of any column: put one up as a way onto the work instead. The
                        // way up can be anywhere the stand spots connect to on foot (a roof's eave
                        // for its ridge).
                        var spots = new List<int3>();
                        _construction.StandSpots(site, firstStuck, spots);
                        canScaffold = _construction.PlanAccessScaffold(site, spots, out scaffold);
                        if (!canScaffold && spots.Count > 0)
                        {
                            var region = new List<int3>();
                            Nav.Flood(ref _w, spots, 160, region);
                            region.Sort((a, b) => a.y.CompareTo(b.y));
                            if (region.Count > 60) region.RemoveRange(60, region.Count - 60);
                            canScaffold = _construction.PlanAccessScaffold(site, region, out scaffold);
                        }
                    }
                }
                if (canScaffold)
                {
                    bool newTower = scaffold.TowerIndex < 0;
                    if (newTower && !Available(v, Item.Plank, 1))
                    {
                        _construction.ReportBlocked(site, BlockReason.NoScaffoldMaterial, firstStuck);
                        continue;
                    }
                    if (!Reserve(scaffold.TowerBase, v)) continue;
                    Begin(v, new VillagerTask
                    {
                        Kind = TaskKind.Scaffold,
                        Entity = site,
                        Target = scaffold.TowerBase,
                        Count = scaffold.TowerTop,
                        Index = scaffold.TowerIndex,
                        Item = Item.Plank,
                        Step = newTower ? (byte)0 : (byte)2,
                    }, "montando andaime");
                    return true;
                }
                if (noMaterial) _construction.ReportBlocked(site, BlockReason.NoMaterial, tasks[_candidates[0].Index].Voxel);
                else if (anyStuck) _construction.ReportBlocked(site, BlockReason.Unreachable, firstStuck);
            }
            return false;
        }

        void DoBuild(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (!em.Exists(task.Entity)) { Finish(v); return; }
            DynamicBuffer<BuildTask> tasks = em.GetBuffer<BuildTask>(task.Entity);
            if (task.Index >= tasks.Length || tasks[task.Index].Done) { Finish(v); return; }
            if (task.Step <= 1)
            {
                if (task.Count > 0 && !Fetch(v, ref task, task.Item, 1)) return;
                Next(v, ref task, 2);
                return;
            }
            if (task.Step == 2)
            {
                var spots = new List<int3>();
                _construction.StandSpots(task.Entity, task.Target, spots);
                if (spots.Count == 0 || !StartWalk(v, spots))
                {
                    Fail(v, task.Target, "não alcança a obra");
                    return;
                }
                Next(v, ref task, 3, task.Kind == TaskKind.Mine ? 2.5f : 1.2f);
                return;
            }
            if (!Work(v, ref task, task.Target)) return;
            ushort before = _construction.CurrentBlock(task.Target);
            if (task.Kind == TaskKind.Build && task.Count > 0)
            {
                Carrying c = Carried(v);
                if (c.Item != task.Item || c.Count <= 0) { Next(v, ref task, 0); return; }
                SetCarried(v, c.Item, c.Count - 1);
            }
            _construction.CompletePlace(task.Entity, task.Index);
            if (task.Kind == TaskKind.Mine)
            {
                Item? drop = DropFor(before);
                if (drop.HasValue) StockpileOps.Drop(em, drop.Value, 1, em.GetComponentData<VillagerBody>(v).Feet);
                GainExperience(v);
            }
            Finish(v);
        }

        static Item? DropFor(ushort block) => block switch
        {
            BlockIds.Stone or BlockIds.StoneDark or BlockIds.Sandstone or BlockIds.SandstoneDark or BlockIds.StoneBrick => Item.Stone,
            BlockIds.Log => Item.Log,
            BlockIds.Planks => Item.Plank,
            _ => null,
        };

        void DoScaffold(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (!em.Exists(task.Entity)) { Finish(v); return; }
            bool newTower = task.Index < 0;
            if (task.Step <= 1)
            {
                if (newTower && !Fetch(v, ref task, Item.Plank, 1)) return;
                Next(v, ref task, 2);
                return;
            }
            if (task.Step == 2)
            {
                if (!WalkToWork(v, task.Target))
                {
                    if (task.Index < 0) _construction.RejectScaffoldBase(task.Target);
                    Fail(v, task.Target, "sem lugar para o andaime");
                    return;
                }
                Next(v, ref task, 3, 3f);
                return;
            }
            if (!Work(v, ref task, task.Target)) return;
            if (newTower)
            {
                Carrying c = Carried(v);
                if (c.Item != Item.Plank || c.Count <= 0) { Next(v, ref task, 0); return; }
                SetCarried(v, c.Item, c.Count - 1);
            }
            _construction.CompleteScaffold(task.Entity, new ConstructionSystem.SiteWork
            {
                Kind = ConstructionSystem.WorkKind.Scaffold,
                TowerBase = task.Target,
                TowerTop = task.Count,
                TowerIndex = task.Index,
            });
            Finish(v);
        }

        void DoTakeDown(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (!em.Exists(task.Entity)) { Finish(v); return; }
            if (task.Step == 0)
            {
                if (!WalkToWork(v, task.Target)) { Fail(v, task.Target, "não alcança o andaime"); return; }
                Next(v, ref task, 1, 3f);
                return;
            }
            if (!Work(v, ref task, task.Target)) return;
            DynamicBuffer<ScaffoldTower> towers = em.GetBuffer<ScaffoldTower>(task.Entity);
            for (int i = 0; i < towers.Length; i++)
            {
                if (!towers[i].Base.Equals(task.Target)) continue;
                _construction.CompleteTakeDown(task.Entity, i);
                Carrying c = Carried(v);
                if (c.Count > 0 && c.Item != Item.Plank)
                    StockpileOps.Drop(em, c.Item, c.Count, em.GetComponentData<VillagerBody>(v).Feet);
                SetCarried(v, Item.Plank, (c.Item == Item.Plank ? c.Count : 0) + 1);
                break;
            }
            Finish(v);
        }

        // ------------------------------------------------------------------ trees and bushes

        double _nextAutoMark;

        /// <summary>Marked trees first; with none marked and wood running low, the woodcutter picks
        /// the nearest trees itself.</summary>
        bool TryChop(Entity v)
        {
            if (TryHarvestOrder(v, HarvestKind.Tree)) return true;
            if (_now < _nextAutoMark || _stock.Get(Item.Log) >= 6) return false;
            _nextAutoMark = _now + 15.0;
            int marked = ColonySetup.MarkNearbyTrees(EntityManager, EntityManager.GetComponentData<VillagerBody>(v).Feet, 3, logs: 12);
            if (marked > 0) ColonyLog.Post(EntityManager, $"{EntityManager.GetComponentData<Villager>(v).Name} foi buscar mais madeira.");
            return marked > 0 && TryHarvestOrder(v, HarvestKind.Tree);
        }

        double _nextAutoForage;

        /// <summary>Marked bushes and fruit trees; with none marked and food running low, villagers
        /// pick the nearest ones.</summary>
        bool TryForage(Entity v)
        {
            if (TryHarvestOrder(v, HarvestKind.Bush) || TryHarvestOrder(v, HarvestKind.Fruit)) return true;
            int food = _stock.Food;
            if (_now < _nextAutoForage || food >= _villagers.CalculateEntityCount() * 3) return false;
            _nextAutoForage = _now + 20.0;
            int3 feet = EntityManager.GetComponentData<VillagerBody>(v).Feet;
            int marked = ColonySetup.MarkNearbyBushes(EntityManager, feet, 4) + ColonySetup.MarkNearbyFruitTrees(EntityManager, feet, 2);
            if (marked > 0) ColonyLog.Post(EntityManager, "A comida está acabando: os aldeões foram colher frutas.");
            return marked > 0 && (TryHarvestOrder(v, HarvestKind.Bush) || TryHarvestOrder(v, HarvestKind.Fruit));
        }

        bool TryHarvestOrder(Entity v, HarvestKind kind)
        {
            EntityManager em = EntityManager;
            DynamicBuffer<HarvestOrder> orders = em.GetBuffer<HarvestOrder>(_colony);
            float3 at = em.GetComponentData<VillagerBody>(v).Position;
            int best = -1;
            float bestDistance = float.MaxValue;
            for (int i = orders.Length - 1; i >= 0; i--)
            {
                HarvestOrder o = orders[i];
                if (o.Kind != kind) continue;
                ushort block = _w.Block(o.Voxel);
                bool present = kind == HarvestKind.Bush ? block == BlockIds.BerryBush : block == BlockIds.Log;
                if (!present && _w.IsLoaded(o.Voxel))
                {
                    orders.RemoveAt(i);
                    if (best > i) best--;
                    continue;
                }
                if (IsReserved(o.Voxel, v) || Unreachable(o.Voxel)) continue;
                float d = math.distancesq(at, o.Voxel);
                if (d < bestDistance) { bestDistance = d; best = i; }
            }
            if (best < 0) return false;
            HarvestOrder chosen = orders[best];
            if (!Reserve(chosen.Voxel, v)) return false;
            Begin(v, new VillagerTask
            {
                Kind = kind == HarvestKind.Tree ? TaskKind.Chop : TaskKind.Forage,
                Target = chosen.Voxel,
            }, kind == HarvestKind.Tree ? "cortando árvore" : kind == HarvestKind.Fruit ? "colhendo frutas" : "colhendo frutinhas");
            return true;
        }

        void DoHarvest(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (task.Step == 0)
            {
                if (!WalkToWork(v, task.Target)) { Fail(v, task.Target, "sem caminho até a árvore"); return; }
                Next(v, ref task, 1, task.Kind == TaskKind.Chop ? 6f : 2f);
                return;
            }
            if (!Work(v, ref task, task.Target)) return;
            DynamicBuffer<VoxelEditRequest> edits = em.GetBuffer<VoxelEditRequest>(SystemAPI.GetSingletonEntity<VoxelWorldState>());
            int3 feet = em.GetComponentData<VillagerBody>(v).Feet;
            if (task.Kind == TaskKind.Forage)
            {
                if (_w.Block(task.Target) == BlockIds.BerryBush)
                {
                    edits.Add(new VoxelEditRequest { Voxel = task.Target, Block = BlockIds.Air });
                    StockpileOps.Drop(em, Item.Berries, 4, feet);
                }
                else if (_w.Block(task.Target) == BlockIds.Log)
                {
                    int picked = PickFruit(task.Target, edits, out Item fruit);
                    if (picked > 0) StockpileOps.Drop(em, fruit, picked, feet);
                }
            }
            else
            {
                int logs = Fell(task.Target, edits);
                StockpileOps.Drop(em, Item.Log, math.max(1, logs), feet);
                GainExperience(v);
            }
            RemoveHarvestOrder(task.Target);
            Finish(v);
        }

        /// <summary>Pick every fruit still hanging on the fruit tree standing at this trunk corner.</summary>
        int PickFruit(int3 trunkBase, DynamicBuffer<VoxelEditRequest> edits, out Item fruit)
        {
            fruit = Item.Apple;
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(EntityManager);
            if (!Flora.TryStandingTreeAt(trunkBase, ctx, out TreeSite tree) || !tree.BearsFruit) return 0;
            fruit = tree.Kind == TreeKind.Orange ? Item.Orange : Item.Apple;
            Flora.FruitCells(tree, _fruitCells);
            int picked = 0;
            foreach (int3 c in _fruitCells)
            {
                if (_w.Block(c) != BlockIds.Fruit) continue;
                edits.Add(new VoxelEditRequest { Voxel = c, Block = BlockIds.Air });
                picked++;
            }
            return picked;
        }

        readonly List<int3> _fruitCells = new List<int3>();
        readonly HashSet<int3> _felled = new HashSet<int3>();

        /// <summary>Remove a tree: its own trunk and crown if it is a generated one (giving the wood
        /// its size gives: 2, 5, 10 or 20 logs), else the log column.</summary>
        int Fell(int3 trunkVoxel, DynamicBuffer<VoxelEditRequest> edits)
        {
            int logs = 0;
            int3 trunkBase = trunkVoxel;
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(EntityManager);
            // Orders stand at a tree's trunk corner: found straight away; any other log of a tree
            // (a root, a branch) takes a look round.
            // (The quick way first: its foot log in the world says it stands.)
            if (Flora.TryStandingTreeAt(trunkVoxel, ctx, out TreeSite tree) || Flora.TryTreeContaining(trunkVoxel, ctx, out tree))
            {
                // Its own boxes, block by block: what is still there of it goes.
                _felled.Clear();
                for (int i = 0, n = Flora.BoxCount(tree); i < n; i++)
                {
                    Flora.Box(tree, i, out int3 lo, out int3 hi, out ushort block);
                    for (int y = lo.y; y <= hi.y; y++)
                    for (int z = lo.z; z <= hi.z; z++)
                    for (int x = lo.x; x <= hi.x; x++)
                    {
                        var p = new int3(x, y, z);
                        if (_w.Block(p) == block && _felled.Add(p))
                            edits.Add(new VoxelEditRequest { Voxel = p, Block = BlockIds.Air });
                    }
                }
                return tree.Logs;
            }
            for (int3 p = trunkBase; _w.Block(p) == BlockIds.Log; p.y++)
            {
                edits.Add(new VoxelEditRequest { Voxel = p, Block = BlockIds.Air });
                logs++;
            }
            return logs;
        }

        void RemoveHarvestOrder(int3 voxel)
        {
            DynamicBuffer<HarvestOrder> orders = EntityManager.GetBuffer<HarvestOrder>(_colony);
            for (int i = orders.Length - 1; i >= 0; i--)
                if (orders[i].Voxel.Equals(voxel)) orders.RemoveAt(i);
        }

        // ------------------------------------------------------------------ farming

        public void GrowCrops()
        {
            EntityManager em = EntityManager;
            float growth = _dt / (Farming.DaysToGrow * WorldTime.DayLength);
            using NativeArray<Entity> fields = _fields.ToEntityArray(Allocator.Temp);
            foreach (Entity f in fields)
            {
                DynamicBuffer<FieldCell> cells = em.GetBuffer<FieldCell>(f);
                for (int i = 0; i < cells.Length; i++)
                {
                    FieldCell c = cells[i];
                    if (c.Stage != CropStage.Growing) continue;
                    c.Growth += growth;
                    if (c.Growth >= 1f) { c.Growth = 1f; c.Stage = CropStage.Ripe; }
                    cells[i] = c;
                }
            }
        }

        bool TryFarm(Entity v)
        {
            EntityManager em = EntityManager;
            float3 at = em.GetComponentData<VillagerBody>(v).Position;
            using NativeArray<Entity> fields = _fields.ToEntityArray(Allocator.Temp);
            Entity bestField = Entity.Null;
            int bestCell = -1, bestRank = int.MaxValue;
            float bestDistance = float.MaxValue;
            foreach (Entity f in fields)
            {
                Field field = em.GetComponentData<Field>(f);
                DynamicBuffer<FieldCell> cells = em.GetBuffer<FieldCell>(f, true);
                for (int i = 0; i < cells.Length; i++)
                {
                    CropStage stage = cells[i].Stage;
                    int rank = stage == CropStage.Ripe ? 0 : stage == CropStage.Tilled ? 1 : stage == CropStage.Untilled ? 2 : int.MaxValue;
                    if (rank == int.MaxValue) continue;
                    int3 ground = field.Ground(i);
                    if (IsReserved(ground, v) || Unreachable(ground)) continue;
                    float d = math.distancesq(at, ground);
                    if (rank < bestRank || (rank == bestRank && d < bestDistance))
                    {
                        bestRank = rank;
                        bestDistance = d;
                        bestField = f;
                        bestCell = i;
                    }
                }
            }
            if (bestField == Entity.Null) return false;
            int3 cell = em.GetComponentData<Field>(bestField).Ground(bestCell);
            if (!Reserve(cell, v)) return false;
            TaskKind kind = bestRank == 0 ? TaskKind.Harvest : bestRank == 1 ? TaskKind.Plant : TaskKind.Till;
            Begin(v, new VillagerTask { Kind = kind, Entity = bestField, Index = bestCell, Target = cell },
                kind == TaskKind.Harvest ? "colhendo trigo" : kind == TaskKind.Plant ? "plantando" : "arando");
            return true;
        }

        void DoFarm(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (!em.Exists(task.Entity)) { Finish(v); return; }
            if (task.Step == 0)
            {
                int3 above = task.Target + new int3(0, 1, 0);
                if (!WalkToWork(v, above, includeTarget: true)) { Fail(v, task.Target, "sem caminho até o campo"); return; }
                Next(v, ref task, 1, task.Kind == TaskKind.Plant ? 1.5f : 2f);
                return;
            }
            if (!Work(v, ref task, task.Target)) return;
            DynamicBuffer<FieldCell> cells = em.GetBuffer<FieldCell>(task.Entity);
            FieldCell cell = cells[task.Index];
            switch (task.Kind)
            {
                case TaskKind.Till:
                {
                    ushort ground = _w.Block(task.Target);
                    bool soil = ground == BlockIds.Grass || ground == BlockIds.GrassDark || ground == BlockIds.Dirt
                                || ground == BlockIds.ColdGrass || ground == BlockIds.Farmland || ground == BlockIds.Sand || ground == BlockIds.SandDark;
                    if (!soil) { Fail(v, task.Target, "chão que não dá para arar"); return; }
                    em.GetBuffer<VoxelEditRequest>(SystemAPI.GetSingletonEntity<VoxelWorldState>())
                        .Add(new VoxelEditRequest { Voxel = task.Target, Block = BlockIds.Farmland });
                    cell.Stage = CropStage.Tilled;
                    break;
                }
                case TaskKind.Plant:
                    cell.Stage = CropStage.Growing;
                    cell.Growth = 0f;
                    break;
                default:
                    if (cell.Stage == CropStage.Ripe)
                    {
                        StockpileOps.Drop(em, Item.Grain, Farming.GrainPerCell, task.Target + new int3(0, 1, 0));
                        cell.Stage = CropStage.Tilled;
                        cell.Growth = 0f;
                    }
                    break;
            }
            cells[task.Index] = cell;
            GainExperience(v);
            Finish(v);
        }

        // ------------------------------------------------------------------ placed objects

        bool TryBuildObject(Entity v)
        {
            EntityManager em = EntityManager;
            using NativeArray<Entity> objects = _objects.ToEntityArray(Allocator.Temp);
            foreach (Entity o in objects)
            {
                if (!em.HasComponent<ObjectBuild>(o)) continue;
                ObjectBuild b = em.GetComponentData<ObjectBuild>(o);
                if (b.Built || (b.ReservedBy != Entity.Null && b.ReservedBy != v && em.Exists(b.ReservedBy))) continue;
                int3 anchor = em.GetComponentData<MechanicalPart>(o).Anchor;
                if (Unreachable(anchor)) continue;
                bool needOne = b.Have1 < b.Need1, needTwo = b.Have2 < b.Need2;
                if (needOne && !Available(v, b.Cost1, 1)) continue;
                if (!needOne && needTwo && !Available(v, b.Cost2, 1)) continue;
                b.ReservedBy = v;
                em.SetComponentData(o, b);
                Begin(v, new VillagerTask { Kind = TaskKind.BuildObject, Entity = o, Target = anchor }, "montando " + PartCatalog.Name(em.GetComponentData<MechanicalPart>(o).Kind));
                return true;
            }
            return false;
        }

        void DoBuildObject(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (!em.Exists(task.Entity)) { Finish(v); return; }
            ObjectBuild b = em.GetComponentData<ObjectBuild>(task.Entity);
            if (b.Built) { Finish(v); return; }
            bool needOne = b.Have1 < b.Need1, needTwo = b.Have2 < b.Need2;
            if (task.Step <= 1)
            {
                if (!needOne && !needTwo) { Next(v, ref task, 2); return; }
                Item item = needOne ? b.Cost1 : b.Cost2;
                int count = math.min(needOne ? b.Need1 - b.Have1 : b.Need2 - b.Have2, ItemCatalog.CarryLimit(item));
                if (!Fetch(v, ref task, item, count)) return;
                Next(v, ref task, 2);
                return;
            }
            if (task.Step == 2)
            {
                if (!WalkToStation(v, task.Entity, task.Target)) { UnreserveObject(task.Entity, v); Fail(v, task.Target, "sem caminho até a obra"); return; }
                Next(v, ref task, 3, 3f);
                return;
            }
            if (task.Step == 3)
            {
                // Hand over what was brought.
                Carrying c = Carried(v);
                if (needOne && c.Item == b.Cost1)
                {
                    int put = math.min(c.Count, b.Need1 - b.Have1);
                    b.Have1 += put;
                    SetCarried(v, c.Item, c.Count - put);
                }
                else if (needTwo && c.Item == b.Cost2)
                {
                    int put = math.min(c.Count, b.Need2 - b.Have2);
                    b.Have2 += put;
                    SetCarried(v, c.Item, c.Count - put);
                }
                em.SetComponentData(task.Entity, b);
                if (b.Have1 < b.Need1 || b.Have2 < b.Need2) { Next(v, ref task, 0); return; }
                Next(v, ref task, 4, 3f);
                return;
            }
            if (!Work(v, ref task, StationFacing(v, task.Entity, task.Target))) return;
            b.Built = true;
            b.ReservedBy = Entity.Null;
            em.SetComponentData(task.Entity, b);
            using (var stateQuery = em.CreateEntityQuery(typeof(MechanicsState)))
            {
                if (!stateQuery.IsEmpty)
                {
                    Entity se = stateQuery.GetSingletonEntity();
                    MechanicsState state = em.GetComponentData<MechanicsState>(se);
                    state.Dirty = true;
                    em.SetComponentData(se, state);
                }
            }
            Finish(v);
        }

        void UnreserveObject(Entity o, Entity v)
        {
            if (!EntityManager.Exists(o)) return;
            ObjectBuild b = EntityManager.GetComponentData<ObjectBuild>(o);
            if (b.ReservedBy != v) return;
            b.ReservedBy = Entity.Null;
            EntityManager.SetComponentData(o, b);
        }

        // ------------------------------------------------------------------ crafting

        Entity Station(PartKind kind, Entity v)
        {
            EntityManager em = EntityManager;
            float3 at = em.GetComponentData<VillagerBody>(v).Position;
            Entity best = Entity.Null;
            float bestDistance = float.MaxValue;
            using NativeArray<Entity> objects = _objects.ToEntityArray(Allocator.Temp);
            foreach (Entity o in objects)
            {
                MechanicalPart part = em.GetComponentData<MechanicalPart>(o);
                if (part.Kind != kind || !MechanicsSystem.IsBuilt(em, o)) continue;
                if (_objectUse.TryGetValue(o, out Entity user) && user != v && em.Exists(user)) continue;
                if (Unreachable(part.Anchor)) continue;
                float d = math.distancesq(at, part.Anchor);
                if (d < bestDistance) { bestDistance = d; best = o; }
            }
            return best;
        }

        bool StationExists(PartKind kind)
        {
            using NativeArray<Entity> objects = _objects.ToEntityArray(Allocator.Temp);
            foreach (Entity o in objects)
                if (EntityManager.GetComponentData<MechanicalPart>(o).Kind == kind && MechanicsSystem.IsBuilt(EntityManager, o)) return true;
            return false;
        }

        bool TryCraft(Entity v)
        {
            EntityManager em = EntityManager;
            DynamicBuffer<QueuedCraft> queue = em.GetBuffer<QueuedCraft>(v);
            for (int i = 0; i < queue.Length; i++)
            {
                QueuedCraft job = queue[i];
                if (!em.Exists(job.Order)) { queue.RemoveAt(i); i--; continue; }
                RecipeDef r = Recipes.All[job.Recipe];
                if (em.GetComponentData<Villager>(v).Profession != r.Profession) { queue.RemoveAt(i); i--; CraftReleased(job.Order); continue; }
                Entity station = Station(r.Station, v);
                if (station == Entity.Null) continue; // paused: keeps its place in the queue
                if (!Available(v, r.In1, r.N1) || (r.N2 > 0 && !Available(v, r.In2, r.N2))) continue;
                queue.RemoveAt(i);
                _objectUse[station] = v;
                em.SetComponentData(v, new CraftBag { Order = job.Order, A = r.In1, B = r.In2 });
                Begin(v, new VillagerTask { Kind = TaskKind.Craft, Entity = station, Index = job.Recipe, Target = em.GetComponentData<MechanicalPart>(station).Anchor },
                    "fazendo " + r.Name.ToLowerInvariant());
                return true;
            }
            return false;
        }

        void DoCraft(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (!em.Exists(task.Entity)) { Fail(v, task.Target, "oficina sumiu"); return; }
            RecipeDef r = Recipes.All[task.Index];
            CraftBag bag = em.GetComponentData<CraftBag>(v);
            switch (task.Step)
            {
                case 0:
                case 1:
                {
                    bool missA = bag.NA < r.N1, missB = r.N2 > 0 && bag.NB < r.N2;
                    if (!missA && !missB) { Next(v, ref task, 4); return; }
                    Item item = missA ? r.In1 : r.In2;
                    int count = missA ? r.N1 - bag.NA : r.N2 - bag.NB;
                    if (!Fetch(v, ref task, item, count)) return;
                    Next(v, ref task, 2);
                    return;
                }
                case 2:
                    if (!WalkToStation(v, task.Entity, task.Target)) { Fail(v, task.Target, "sem caminho até a oficina"); return; }
                    Next(v, ref task, 3);
                    return;
                case 3:
                {
                    Carrying c = Carried(v);
                    if (c.Item == r.In1 && bag.NA < r.N1) { int put = math.min(c.Count, r.N1 - bag.NA); bag.NA += put; c.Count -= put; }
                    if (r.N2 > 0 && c.Item == r.In2 && bag.NB < r.N2) { int put = math.min(c.Count, r.N2 - bag.NB); bag.NB += put; c.Count -= put; }
                    SetCarried(v, c.Item, c.Count);
                    em.SetComponentData(v, bag);
                    Next(v, ref task, 0);
                    return;
                }
                case 4:
                    if (!WalkToStation(v, task.Entity, task.Target)) { Fail(v, task.Target, "sem caminho até a oficina"); return; }
                    Next(v, ref task, 5, r.Seconds);
                    return;
                case 5:
                {
                    float boost = 1f;
                    if (em.HasComponent<Machine>(task.Entity))
                    {
                        Machine machine = em.GetComponentData<Machine>(task.Entity);
                        boost = 1f + 2f * machine.Satisfaction; // manual 1x, full power 3x
                        machine.HasWork = true;
                        em.SetComponentData(task.Entity, machine);
                    }
                    task.Timer -= _dt * (boost - 1f) * WorkSpeed(v); // the extra speed from power
                    if (!Work(v, ref task, StationFacing(v, task.Entity, task.Target))) return;
                    // Done: the output goes to the stockpile.
                    Carrying c = Carried(v);
                    if (c.Count > 0 && c.Item != r.Out)
                        StockpileOps.Drop(em, c.Item, c.Count, em.GetComponentData<VillagerBody>(v).Feet);
                    SetCarried(v, r.Out, (c.Item == r.Out ? c.Count : 0) + r.OutCount);
                    em.SetComponentData(v, new CraftBag());
                    CraftDone(bag.Order, task.Index);
                    if (em.HasComponent<Machine>(task.Entity))
                    {
                        Machine machine = em.GetComponentData<Machine>(task.Entity);
                        machine.Produced++;
                        em.SetComponentData(task.Entity, machine);
                    }
                    GainExperience(v);
                    ReleaseAll(v);
                    Begin(v, new VillagerTask { Kind = TaskKind.Haul, Step = 2 }, "guardando " + ItemCatalog.Name(r.Out).ToLowerInvariant());
                    return;
                }
            }
        }

        void CraftDone(Entity order, int recipe)
        {
            EntityManager em = EntityManager;
            if (!em.Exists(order)) return;
            ProductionOrder o = em.GetComponentData<ProductionOrder>(order);
            o.Made++;
            o.Assigned = math.max(0, o.Assigned - 1);
            if (o.Mode == OrderMode.Once && o.Made >= o.Amount)
            {
                o.Finished = true;
                if (!o.Automatic) ColonyLog.Post(em, $"Pedido pronto: {Recipes.All[recipe].Name} ×{o.Made}.");
            }
            em.SetComponentData(order, o);
        }

        void CraftReleased(Entity order)
        {
            if (!EntityManager.Exists(order)) return;
            ProductionOrder o = EntityManager.GetComponentData<ProductionOrder>(order);
            o.Assigned = math.max(0, o.Assigned - 1);
            EntityManager.SetComponentData(order, o);
        }

        void CraftFailed(Entity v, in VillagerTask task)
        {
            EntityManager em = EntityManager;
            CraftBag bag = em.GetComponentData<CraftBag>(v);
            int3 at = em.GetComponentData<VillagerBody>(v).Feet;
            StockpileOps.Drop(em, bag.A, bag.NA, at);
            StockpileOps.Drop(em, bag.B, bag.NB, at);
            em.SetComponentData(v, new CraftBag());
            CraftReleased(bag.Order);
        }

        /// <summary>
        /// Hands production orders to qualified villagers' queues. An order waits, with the reason
        /// shown, when nobody has the profession, its station is missing, or inputs are short; a
        /// missing input that can be made gets an automatic order of its own.
        /// </summary>
        void ScheduleOrders()
        {
            EntityManager em = EntityManager;
            RequestBuildingMaterials();
            using NativeArray<Entity> orders = _orders.ToEntityArray(Allocator.Temp);
            if (orders.Length == 0) return;
            using NativeArray<Entity> villagers = _villagers.ToEntityArray(Allocator.Temp);
            foreach (Entity e in orders)
            {
                ProductionOrder o = em.GetComponentData<ProductionOrder>(e);
                if (o.Finished)
                {
                    if (o.Automatic && o.Assigned == 0) em.DestroyEntity(e);
                    continue;
                }
                RecipeDef r = Recipes.All[o.Recipe];
                string blocked = "";
                Entity worker = Entity.Null;
                int shortest = int.MaxValue;
                bool anyQualified = false;
                foreach (Entity v in villagers)
                {
                    Villager villager = em.GetComponentData<Villager>(v);
                    if (villager.IsTrader || villager.Profession != r.Profession) continue;
                    anyQualified = true;
                    int length = em.GetBuffer<QueuedCraft>(v).Length;
                    if (length < VillagerRules.QueueLimit && length < shortest) { shortest = length; worker = v; }
                }
                if (!anyQualified) blocked = "precisa de " + Professions.Name(r.Profession).ToLowerInvariant();
                else if (!StationExists(r.Station)) blocked = "precisa de " + PartCatalog.Name(r.Station);
                else if (!o.Wants(_stock)) blocked = "";
                else if (_stock.Get(r.In1) < r.N1) { blocked = "esperando " + ItemCatalog.Name(r.In1).ToLowerInvariant(); RequestInput(r.In1, r.N1 - _stock.Get(r.In1)); }
                else if (r.N2 > 0 && _stock.Get(r.In2) < r.N2) { blocked = "esperando " + ItemCatalog.Name(r.In2).ToLowerInvariant(); RequestInput(r.In2, r.N2 - _stock.Get(r.In2)); }
                else if (worker == Entity.Null) blocked = "trabalhadores ocupados";
                else
                {
                    em.GetBuffer<QueuedCraft>(worker).Add(new QueuedCraft { Order = e, Recipe = o.Recipe });
                    o.Assigned++;
                    // Reserve the inputs against the next orders this round.
                    _stock.Add(r.In1, -r.N1);
                    if (r.N2 > 0) _stock.Add(r.In2, -r.N2);
                }
                o.Blocked = default;
                o.Blocked.CopyFromTruncated(blocked);
                em.SetComponentData(e, o);
            }
        }

        /// <summary>Sites (and objects being built) short of material ask for it: an automatic
        /// order to the profession that makes it, if the colony can make it at all.</summary>
        void RequestBuildingMaterials()
        {
            EntityManager em = EntityManager;
            var need = new Dictionary<Item, int>();
            using (NativeArray<Entity> sites = _sites.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity site in sites)
                {
                    ConstructionSite s = em.GetComponentData<ConstructionSite>(site);
                    if (s.Status == SiteStatus.Complete || s.Builders > 0 || s.Mining) continue;
                    DynamicBuffer<BuildTask> tasks = em.GetBuffer<BuildTask>(site, true);
                    for (int i = 0; i < tasks.Length; i++)
                    {
                        if (tasks[i].Done || !Colony.CostOf(tasks[i].Block, out Item cost)) continue;
                        need.TryGetValue(cost, out int n);
                        need[cost] = n + 1;
                    }
                }
            }
            using (NativeArray<Entity> objects = _objects.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity o in objects)
                {
                    if (!em.HasComponent<ObjectBuild>(o)) continue;
                    ObjectBuild b = em.GetComponentData<ObjectBuild>(o);
                    if (b.Built) continue;
                    need.TryGetValue(b.Cost1, out int n1);
                    need[b.Cost1] = n1 + b.Need1 - b.Have1;
                    if (b.Need2 > 0)
                    {
                        need.TryGetValue(b.Cost2, out int n2);
                        need[b.Cost2] = n2 + b.Need2 - b.Have2;
                    }
                }
            }
            foreach (var pair in need)
            {
                int missing = pair.Value - _stock.Get(pair.Key);
                if (missing > 0) RequestInput(pair.Key, math.min(missing, 24));
            }
        }

        void RequestInput(Item item, int missing)
        {
            int recipe = Recipes.Making(item);
            if (recipe < 0 || missing <= 0) return;
            EntityManager em = EntityManager;
            using NativeArray<ProductionOrder> existing = _orders.ToComponentDataArray<ProductionOrder>(Allocator.Temp);
            foreach (ProductionOrder o in existing)
                if (!o.Finished && Recipes.All[o.Recipe].Out == item) return;
            int batches = (missing + Recipes.All[recipe].OutCount - 1) / Recipes.All[recipe].OutCount;
            ProductionApi.AddOrder(em, recipe, OrderMode.Once, batches, automatic: true);
        }

        // ------------------------------------------------------------------ visitors

        void Visit(Entity v)
        {
            Begin(v, new VillagerTask { Kind = TaskKind.Visit }, "visitando");
        }

        void DoVisit(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (!em.HasComponent<TraderVisit>(v)) { Finish(v); return; }
            TraderVisit visit = em.GetComponentData<TraderVisit>(v);
            if (visit.Leaving)
            {
                if (task.Step < 10)
                {
                    if (!StartWalk(v, visit.Exit)) { em.DestroyEntity(v); return; }
                    Next(v, ref task, 10);
                    SetStatus(v, "voltando para casa");
                    return;
                }
                em.DestroyEntity(v);
                return;
            }
            if (task.Step == 0)
            {
                int3 banner = em.GetComponentData<ColonyBanner>(_colony).Cell;
                if (!Nav.TryStandNear(ref _w, banner.xz + new int2(-2, 2), banner.y, 4, out int3 spot) || !StartWalk(v, spot))
                {
                    visit.Leaving = true;
                    em.SetComponentData(v, visit);
                    return;
                }
                Next(v, ref task, 1);
                SetStatus(v, "a caminho da vila");
                return;
            }
            if (!visit.Arrived)
            {
                visit.Arrived = true;
                em.SetComponentData(v, visit);
                string town = em.Exists(visit.Town) ? em.GetComponentData<Town>(visit.Town).Name.ToString() : "longe";
                ColonyLog.Post(em, $"Chegou um comerciante de {town}.");
            }
            SetStatus(v, "negociando");
            Face(v, em.GetComponentData<ColonyBanner>(_colony).Cell);
        }
    }
}
