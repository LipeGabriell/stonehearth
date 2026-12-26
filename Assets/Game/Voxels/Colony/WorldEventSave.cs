using System;
using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// O save dos eventos mundiais (H4-7): o relógio, o último evento, o evento em curso e a fase,
    /// com tudo o que ele tem (bocas, caminho da lava, cinza; surto e semente; dragão errante;
    /// clã em viagem e o segundo acampamento; crateras e a corrida). Os orcs dos eventos vão pela
    /// posição na lista de invasores do save (como os grupos em viagem).
    /// </summary>
    [Serializable]
    public class WorldEventSave
    {
        [Serializable] public class CraterSave { public int x, z, ore, oreStart, bottom, taken, shower; public float radius; public double fallAt, orcsAt, townAt; public bool fallen, carved, lake, shard, shardLying, orcsDone, townDone, orcsHere, contest; public string town; }
        [Serializable] public class OreSave { public int crater; public GameSave.V3 cell; }
        [Serializable] public class FlowSave { public int x, z, vent; public float along; public bool reached, applied; }
        [Serializable] public class VeinSave { public int x, z, block; public bool applied; }
        [Serializable] public class RegionSave { public int x, z, rabbits, deer; }
        [Serializable] public class OrcSave { public int raider, kind, index, clan; public double quiet; public bool clanRaider; }
        [Serializable] public class TownRaidSave { public string town; public double next; }

        // O relógio e o evento em curso.
        public bool started, skyIron, unknown, forced;
        public double gap, counted, signsAt, eventAt, eventEnds, afterEnds;
        public int kind, last, phase, count, hour, day;
        public float whereX, whereZ;
        // Meteoros.
        public List<CraterSave> craters = new List<CraterSave>();
        public List<OreSave> ores = new List<OreSave>();
        // Erupção.
        public bool eruption, veinsOn, bonus;
        public float volX, volZ, baseRadius, front, longest;
        public double ashUntil, ashSlowUntil;
        public List<GameSave.V3> vents = new List<GameSave.V3>();
        public List<FlowSave> flow = new List<FlowSave>();
        public List<VeinSave> veins = new List<VeinSave>();
        // Surto e semente.
        public bool surge, seed, surging, receding, endNow, seedCore, seedAlive, seedOrdered, seedInForest, heartMoved;
        public float baseBlight, withered, seedX, seedZ, seedRadius, seedWork;
        public int pulseDay, seedBase, heartX, heartZ, heartBase;
        public double seedBorn, seedWorkAt;
        public string seedTown;
        public int[] roots = new int[6];
        public int[] rootBases = new int[3];
        public List<int> contaminated = new List<int>();
        // Dragão errante.
        public bool wanderer, wSet, wInAir, wGrounded, wRaiding, wWounded, wFought, wGone, wDead, wTookNest, wNestEmpty;
        public string wName;
        public GameSave.V3 wPos; public float wPosX, wPosY, wPosZ;
        public float wHeading, wHealth, wFlightDamage;
        public int wLeg, wPasses;
        public double wGroundedUntil, wNextBite, wNextBreath, wNextHunt, wPassAt, wVolcanoIreUntil;
        public float wTargetX, wTargetY, wTargetZ;
        public List<GameSave.V3> wStops = new List<GameSave.V3>();
        public List<RegionSave> wRegions = new List<RegionSave>();
        // Migração e o segundo acampamento.
        public bool migration, mDeparted, mArrived, mDispersed, mNumbers, mHeld, mPlanned;
        public int mClan, mEdgeX, mEdgeZ, mDestX, mDestZ, mStart, mFallen, mCarts, mTries, mSpareEdgeX, mSpareEdgeZ, mSpareX, mSpareZ;
        public float mSpareGap;
        public bool mLastResort, mIsolated;
        public float mDays, mSpeed, mLength;
        public double mDepartAt, mQuiet, mHeldSince;
        public List<GameSave.V3> route = new List<GameSave.V3>();
        public bool camp, campCleared, campBandPending, campBandOut;
        public int campClan, campX, campZ, campWarriors, campLastDay;
        public GameSave.V3 campCenter;
        public float campSupply, campAlert, campTotemWork;
        public double campGrowAt, campFounded, campTotemAt;
        public List<TownRaidSave> campRaids = new List<TownRaidSave>();
        public List<string> pacts = new List<string>();
        public List<OrcSave> orcs = new List<OrcSave>();

        static string NameOf(EntityManager em, Entity town) =>
            town != Entity.Null && em.Exists(town) && em.HasComponent<Town>(town) ? em.GetComponentData<Town>(town).Name.ToString() : null;

        static Entity TownNamed(EntityManager em, string name)
        {
            if (string.IsNullOrEmpty(name)) return Entity.Null;
            using var q = em.CreateEntityQuery(typeof(Town));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all) if (em.GetComponentData<Town>(e).Name.ToString() == name) return e;
            return Entity.Null;
        }

        public static WorldEventSave Capture(EntityManager em, List<Entity> raiders)
        {
            Entity colony = Colony.Ensure(em);
            var save = new WorldEventSave();
            WorldEventState s = WorldEvents.Of(em);
            save.started = s.Started; save.gap = s.Gap; save.counted = s.Counted; save.kind = (int)s.Kind; save.last = (int)s.Last; save.phase = (int)s.Phase;
            save.signsAt = s.SignsAt; save.eventAt = s.EventAt; save.eventEnds = s.EventEnds; save.afterEnds = s.AfterEnds; save.count = s.Count;
            save.skyIron = s.SkyIron; save.whereX = s.Where.x; save.whereZ = s.Where.y; save.unknown = s.Unknown; save.forced = s.Forced; save.hour = s.Hour; save.day = s.Day;

            if (em.HasBuffer<MeteorCrater>(colony))
                foreach (MeteorCrater c in em.GetBuffer<MeteorCrater>(colony))
                    save.craters.Add(new CraterSave
                    {
                        x = c.Column.x, z = c.Column.y, shower = c.Shower, radius = c.Radius, fallAt = c.FallAt, fallen = c.Fallen, carved = c.Carved, lake = c.Lake,
                        ore = c.Ore, oreStart = c.OreStart, shard = c.Shard, shardLying = c.ShardLying, bottom = c.Bottom, orcsAt = c.OrcsAt, townAt = c.TownAt,
                        town = NameOf(em, c.Town), orcsDone = c.OrcsDone, townDone = c.TownDone, orcsHere = c.OrcsHere, contest = c.Contest, taken = (int)c.Taken,
                    });
            if (em.HasBuffer<MeteorOre>(colony))
                foreach (MeteorOre o in em.GetBuffer<MeteorOre>(colony)) save.ores.Add(new OreSave { crater = o.Crater, cell = new GameSave.V3(o.Cell) });

            if (em.HasComponent<EruptionState>(colony))
            {
                EruptionState e = em.GetComponentData<EruptionState>(colony);
                save.eruption = true; save.volX = e.Volcano.x; save.volZ = e.Volcano.y; save.baseRadius = e.BaseRadius; save.ashUntil = e.AshUntil; save.ashSlowUntil = e.AshSlowUntil;
                save.front = e.Front; save.longest = e.Longest; save.veinsOn = e.Veins; save.bonus = e.Bonus;
                foreach (EruptionVent v in Eruption.Vents(em)) save.vents.Add(new GameSave.V3(v.Cell));
                foreach (LavaFlowPoint p in Eruption.Flow(em)) save.flow.Add(new FlowSave { x = p.Column.x, z = p.Column.y, vent = p.Vent, along = p.Along, reached = p.Reached, applied = p.Applied });
                foreach (EruptionVein v in Eruption.Veins(em)) save.veins.Add(new VeinSave { x = v.Column.x, z = v.Column.y, block = v.Block, applied = v.Applied });
            }

            if (em.HasComponent<SurgeState>(colony))
            {
                SurgeState g = em.GetComponentData<SurgeState>(colony);
                save.surge = true; save.seed = g.Seed; save.baseBlight = g.BaseRadius; save.surging = g.Surging; save.receding = g.Receding; save.endNow = g.EndNow;
                save.withered = g.Withered; save.pulseDay = g.PulseDay; save.seedX = g.SeedAt.x; save.seedZ = g.SeedAt.y; save.seedBase = g.SeedBase; save.seedRadius = g.SeedRadius;
                save.seedCore = g.SeedCore; save.seedAlive = g.SeedAlive; save.seedOrdered = g.SeedOrdered; save.seedInForest = g.SeedInForest;
                save.seedBorn = g.SeedBorn; save.seedWorkAt = g.SeedWorkAt; save.seedWork = g.SeedWork; save.seedTown = NameOf(em, g.SeedTown);
                save.heartMoved = g.HeartMoved; save.heartX = g.Heart.x; save.heartZ = g.Heart.y; save.heartBase = g.HeartBase;
                save.roots = new[] { g.Root0.x, g.Root0.y, g.Root1.x, g.Root1.y, g.Root2.x, g.Root2.y };
                save.rootBases = new[] { g.RootBase0, g.RootBase1, g.RootBase2 };
                if (em.HasBuffer<ContaminatedCell>(colony)) foreach (ContaminatedCell c in em.GetBuffer<ContaminatedCell>(colony)) save.contaminated.Add(c.Index);
            }

            if (em.HasComponent<WandererData>(colony))
            {
                WandererData d = em.GetComponentData<WandererData>(colony);
                save.wanderer = true; save.wSet = d.Set; save.wName = d.Name.ToString(); save.wPosX = d.Position.x; save.wPosY = d.Position.y; save.wPosZ = d.Position.z;
                save.wHeading = d.Heading; save.wHealth = d.Health; save.wFlightDamage = d.FlightDamage; save.wLeg = d.Leg; save.wInAir = d.InAir; save.wGrounded = d.Grounded;
                save.wGroundedUntil = d.GroundedUntil; save.wNextBite = d.NextBite; save.wNextBreath = d.NextBreath; save.wNextHunt = d.NextHunt;
                save.wRaiding = d.Raiding; save.wTargetX = d.Target.x; save.wTargetY = d.Target.y; save.wTargetZ = d.Target.z; save.wPasses = d.Passes; save.wPassAt = d.PassAt;
                save.wWounded = d.WoundedThisFight; save.wFought = d.Fought; save.wVolcanoIreUntil = d.VolcanoIreUntil; save.wGone = d.Gone; save.wDead = d.Dead;
                save.wTookNest = d.TookNest; save.wNestEmpty = d.NestEmpty;
                foreach (WandererStop p in WanderingDragon.Stops(em)) save.wStops.Add(new GameSave.V3((int3)math.round(p.At)));
                foreach (WandererRegion r in WanderingDragon.Regions(em)) save.wRegions.Add(new RegionSave { x = r.Region.x, z = r.Region.y, rabbits = r.Rabbits, deer = r.Deer });
            }

            if (em.HasComponent<MigrationState>(colony))
            {
                MigrationState m = em.GetComponentData<MigrationState>(colony);
                save.migration = true; save.mClan = m.Clan; save.mEdgeX = m.Edge.x; save.mEdgeZ = m.Edge.y; save.mDestX = m.Destination.x; save.mDestZ = m.Destination.y;
                save.mStart = m.Start; save.mFallen = m.Fallen; save.mCarts = m.Carts; save.mDays = m.Days; save.mSpeed = m.Speed; save.mLength = m.Length;
                save.mDepartAt = m.DepartAt; save.mDeparted = m.Departed; save.mArrived = m.Arrived; save.mDispersed = m.Dispersed; save.mNumbers = m.Numbers; save.mPlanned = m.Planned; save.mTries = m.Tries;
                save.mSpareEdgeX = m.SpareEdge.x; save.mSpareEdgeZ = m.SpareEdge.y; save.mSpareX = m.SpareDestination.x; save.mSpareZ = m.SpareDestination.y; save.mSpareGap = m.SpareGap; save.mLastResort = m.LastResort; save.mIsolated = m.Isolated;
                save.mQuiet = m.QuietSince;
                save.mHeld = m.Group != Entity.Null && em.Exists(m.Group) && em.HasComponent<GroupHeld>(m.Group);
                if (save.mHeld) save.mHeldSince = em.GetComponentData<GroupHeld>(m.Group).Since;
                foreach (ClanRoute c in Migration.Route(em)) save.route.Add(new GameSave.V3(c.Cell));
            }
            Entity ce = Migration.ClanCampEntity(em);
            if (ce != Entity.Null)
            {
                ClanCamp c = em.GetComponentData<ClanCamp>(ce);
                save.camp = true; save.campClan = c.Clan; save.campX = c.Location.x; save.campZ = c.Location.y; save.campCenter = new GameSave.V3(c.Center);
                save.campWarriors = c.Warriors; save.campSupply = c.Supply; save.campAlert = c.Alert; save.campGrowAt = c.GrowAt; save.campFounded = c.Founded;
                save.campCleared = c.Cleared; save.campTotemWork = c.TotemWork; save.campTotemAt = c.TotemAt; save.campBandPending = false; save.campBandOut = c.BandOut;
                save.campLastDay = c.LastDay;
                if (em.HasBuffer<ClanTownRaid>(ce)) foreach (ClanTownRaid r in em.GetBuffer<ClanTownRaid>(ce)) save.campRaids.Add(new TownRaidSave { town = NameOf(em, r.Town), next = r.Next });
            }
            if (em.HasBuffer<ClanPact>(colony)) foreach (ClanPact p in em.GetBuffer<ClanPact>(colony)) { string n = NameOf(em, p.Town); if (n != null) save.pacts.Add(n); }

            // Os orcs dos eventos (pela posição na lista de invasores do save).
            for (int i = 0; i < raiders.Count; i++)
            {
                Entity e = raiders[i];
                if (!em.Exists(e)) continue;
                if (em.HasComponent<EventOrc>(e))
                {
                    EventOrc o = em.GetComponentData<EventOrc>(e);
                    save.orcs.Add(new OrcSave { raider = i, kind = (int)o.Kind, index = o.Index, clan = o.Clan, quiet = o.QuietSince });
                }
                else if (em.HasComponent<ClanRaider>(e))
                    save.orcs.Add(new OrcSave { raider = i, clanRaider = true, clan = em.GetComponentData<ClanRaider>(e).Clan });
            }
            return save;
        }

        public static void Restore(EntityManager em, WorldEventSave save, List<Entity> raiders)
        {
            if (save == null) return;
            Entity colony = Colony.Ensure(em);
            WorldEvents.Set(em, new WorldEventState
            {
                Started = save.started, Gap = save.gap, Counted = save.counted, Kind = (WorldEventKind)save.kind, Last = (WorldEventKind)save.last, Phase = (WorldEventPhase)save.phase,
                SignsAt = save.signsAt, EventAt = save.eventAt, EventEnds = save.eventEnds, AfterEnds = save.afterEnds, Count = save.count, SkyIron = save.skyIron,
                Where = new float2(save.whereX, save.whereZ), Unknown = save.unknown, Forced = save.forced, Hour = save.hour, Day = save.day,
            });

            DynamicBuffer<MeteorCrater> craters = Meteors.Craters(em);
            craters.Clear();
            foreach (CraterSave c in save.craters)
            {
                craters = Meteors.Craters(em);
                craters.Add(new MeteorCrater
                {
                    Column = new int2(c.x, c.z), Shower = c.shower, Radius = c.radius, FallAt = c.fallAt, Fallen = c.fallen, Carved = c.carved, Lake = c.lake, Ore = c.ore, OreStart = c.oreStart,
                    Shard = c.shard, ShardLying = c.shardLying, Bottom = c.bottom, OrcsAt = c.orcsAt, TownAt = c.townAt, Town = TownNamed(em, c.town),
                    OrcsDone = c.orcsDone, TownDone = c.townDone, OrcsHere = c.orcsHere, Contest = c.contest, Taken = (CraterTaker)c.taken,
                });
            }
            DynamicBuffer<MeteorOre> ores = Meteors.Ores(em);
            ores.Clear();
            foreach (OreSave o in save.ores) ores.Add(new MeteorOre { Crater = o.crater, Cell = o.cell.I });

            if (save.eruption)
            {
                Eruption.Set(em, new EruptionState
                {
                    Volcano = new float2(save.volX, save.volZ), BaseRadius = save.baseRadius, AshUntil = save.ashUntil, AshSlowUntil = save.ashSlowUntil,
                    Front = save.front, Longest = save.longest, Veins = save.veinsOn, Bonus = save.bonus,
                });
                DynamicBuffer<EruptionVent> vents = Eruption.Vents(em);
                vents.Clear();
                foreach (GameSave.V3 v in save.vents) vents.Add(new EruptionVent { Cell = v.I });
                DynamicBuffer<LavaFlowPoint> flow = Eruption.Flow(em);
                flow.Clear();
                foreach (FlowSave p in save.flow) flow.Add(new LavaFlowPoint { Column = new int2(p.x, p.z), Vent = (byte)p.vent, Along = p.along, Reached = p.reached, Applied = p.applied });
                DynamicBuffer<EruptionVein> veins = Eruption.Veins(em);
                veins.Clear();
                foreach (VeinSave v in save.veins) veins.Add(new EruptionVein { Column = new int2(v.x, v.z), Block = (ushort)v.block, Applied = v.applied });
            }

            if (save.surge)
            {
                int[] r = save.roots != null && save.roots.Length >= 6 ? save.roots : new int[6];
                int[] b = save.rootBases != null && save.rootBases.Length >= 3 ? save.rootBases : new int[3];
                Surge.Set(em, new SurgeState
                {
                    Seed = save.seed, BaseRadius = save.baseBlight, Surging = save.surging, Receding = save.receding, EndNow = save.endNow, Withered = save.withered,
                    PulseDay = save.pulseDay, SeedAt = new float2(save.seedX, save.seedZ), SeedBase = save.seedBase, SeedRadius = save.seedRadius, SeedCore = save.seedCore,
                    SeedAlive = save.seedAlive, SeedOrdered = save.seedOrdered, SeedInForest = save.seedInForest, SeedBorn = save.seedBorn, SeedWorkAt = save.seedWorkAt,
                    SeedWork = save.seedWork, SeedTown = TownNamed(em, save.seedTown), HeartMoved = save.heartMoved, Heart = new int2(save.heartX, save.heartZ),
                    HeartBase = save.heartBase, Root0 = new int2(r[0], r[1]), Root1 = new int2(r[2], r[3]), Root2 = new int2(r[4], r[5]),
                    RootBase0 = b[0], RootBase1 = b[1], RootBase2 = b[2],
                });
                DynamicBuffer<ContaminatedCell> cells = WorldEvents.Buffer<ContaminatedCell>(em);
                cells.Clear();
                foreach (int i in save.contaminated) cells.Add(new ContaminatedCell { Index = i });
                Swamps.Apply(em);
            }

            if (save.wanderer)
            {
                var d = new WandererData
                {
                    Set = save.wSet, Position = new float3(save.wPosX, save.wPosY, save.wPosZ), Heading = save.wHeading, Health = save.wHealth, FlightDamage = save.wFlightDamage,
                    Leg = save.wLeg, InAir = save.wInAir, Grounded = save.wGrounded, GroundedUntil = save.wGroundedUntil, NextBite = save.wNextBite, NextBreath = save.wNextBreath,
                    NextHunt = save.wNextHunt, Raiding = save.wRaiding, Target = new float3(save.wTargetX, save.wTargetY, save.wTargetZ), Passes = save.wPasses, PassAt = save.wPassAt,
                    WoundedThisFight = save.wWounded, Fought = save.wFought, VolcanoIreUntil = save.wVolcanoIreUntil, Gone = save.wGone, Dead = save.wDead,
                    TookNest = save.wTookNest, NestEmpty = save.wNestEmpty,
                };
                d.Name.CopyFromTruncated(save.wName ?? "");
                WanderingDragon.Save(em, d);
                DynamicBuffer<WandererStop> stops = WanderingDragon.Stops(em);
                stops.Clear();
                foreach (GameSave.V3 p in save.wStops) stops.Add(new WandererStop { At = (float3)p.I });
                DynamicBuffer<WandererRegion> regions = WanderingDragon.Regions(em);
                regions.Clear();
                foreach (RegionSave g in save.wRegions) regions.Add(new WandererRegion { Region = new int2(g.x, g.z), Rabbits = (byte)g.rabbits, Deer = (byte)g.deer });
            }

            Entity group = Entity.Null;
            if (save.migration)
            {
                // O clã em viagem volta com os grupos (Travel.Restore): é o grupo da migração.
                using (var q = em.CreateEntityQuery(typeof(TravelGroup)))
                using (var all = q.ToEntityArray(Allocator.Temp))
                    foreach (Entity g in all) if (em.GetComponentData<TravelGroup>(g).Errand == TravelErrand.Migration) group = g;
                if (group != Entity.Null && save.mHeld && !em.HasComponent<GroupHeld>(group)) em.AddComponentData(group, new GroupHeld { Since = save.mHeldSince });
                Migration.Set(em, new MigrationState
                {
                    Clan = save.mClan, Edge = new int2(save.mEdgeX, save.mEdgeZ), Destination = new int2(save.mDestX, save.mDestZ), Start = save.mStart, Fallen = save.mFallen,
                    Carts = save.mCarts, Days = save.mDays, Speed = save.mSpeed, Length = save.mLength, DepartAt = save.mDepartAt, Group = group,
                    Departed = save.mDeparted, Arrived = save.mArrived, Dispersed = save.mDispersed, Numbers = save.mNumbers || (save.mDeparted && !save.mArrived && !save.mDispersed && group == Entity.Null && !AnyClanOrc(save)),
                    QuietSince = save.mQuiet, Planned = save.mPlanned, Tries = save.mTries,
                    SpareEdge = new int2(save.mSpareEdgeX, save.mSpareEdgeZ), SpareDestination = new int2(save.mSpareX, save.mSpareZ), SpareGap = save.mSpareGap, LastResort = save.mLastResort, Isolated = save.mIsolated,
                });
                DynamicBuffer<ClanRoute> route = Migration.Route(em);
                route.Clear();
                foreach (GameSave.V3 c in save.route) route.Add(new ClanRoute { Cell = c.I });
            }
            if (save.camp)
            {
                Entity e = em.CreateEntity(typeof(ClanCamp));
                em.SetName(e, "ClanCamp");
                em.SetComponentData(e, new ClanCamp
                {
                    Clan = save.campClan, Location = new int2(save.campX, save.campZ), Center = save.campCenter.I, Warriors = save.campWarriors, Supply = save.campSupply,
                    Alert = save.campAlert, GrowAt = save.campGrowAt, Founded = save.campFounded, Cleared = save.campCleared, TotemWork = save.campTotemWork,
                    TotemAt = save.campTotemAt, BandOut = save.campBandOut, LastDay = save.campLastDay,
                });
                DynamicBuffer<ClanTownRaid> raids = em.AddBuffer<ClanTownRaid>(e);
                foreach (TownRaidSave r in save.campRaids)
                {
                    Entity t = TownNamed(em, r.town);
                    if (t != Entity.Null) raids.Add(new ClanTownRaid { Town = t, Next = r.next });
                }
            }
            DynamicBuffer<ClanPact> pacts = WorldEvents.Buffer<ClanPact>(em);
            pacts.Clear();
            foreach (string n in save.pacts)
            {
                Entity t = TownNamed(em, n);
                if (t != Entity.Null) { pacts = WorldEvents.Buffer<ClanPact>(em); pacts.Add(new ClanPact { Town = t }); }
            }
            foreach (OrcSave o in save.orcs)
            {
                if (raiders == null || o.raider < 0 || o.raider >= raiders.Count || !em.Exists(raiders[o.raider])) continue;
                Entity e = raiders[o.raider];
                if (o.clanRaider) { if (!em.HasComponent<ClanRaider>(e)) em.AddComponentData(e, new ClanRaider { Clan = o.clan }); continue; }
                var eo = new EventOrc { Kind = (EventOrcKind)o.kind, Index = o.index, Clan = o.clan, QuietSince = o.quiet };
                if (em.HasComponent<EventOrc>(e)) em.SetComponentData(e, eo); else em.AddComponentData(e, eo);
            }
        }

        static bool AnyClanOrc(WorldEventSave save)
        {
            foreach (OrcSave o in save.orcs) if (!o.clanRaider && o.kind == (int)EventOrcKind.Clan) return true;
            return false;
        }
    }
}
