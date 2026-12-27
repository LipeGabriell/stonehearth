using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>The numbers of the camp's patrol and its scout (H1-2).</summary>
    public static class PatrolRules
    {
        /// <summary>Orcs in the patrol, taken from the camp's warriors (they count in the number).</summary>
        public const int Size = 2;
        /// <summary>A patrol goes out only while the camp has at least this many warriors.</summary>
        public const int MinWarriors = 4;
        /// <summary>A patrol orc killed: no patrol leaves again before this many days.</summary>
        public const float ReformDays = 1f;
        /// <summary>Blocks round the camp the patrol walks in.</summary>
        public const float Territory = 40f;
        /// <summary>Its points are this far from the camp at least (blocks).</summary>
        public const float NearestPoint = 10f;
        /// <summary>Points drawn for an outing (half of them on the village's side).</summary>
        public const int FewestPoints = 4, MostPoints = 6;
        /// <summary>Tries for each point to find reachable ground.</summary>
        public const int PointTries = 8;
        /// <summary>Seconds stopped at each point.</summary>
        public const float PauseSeconds = 20f;
        /// <summary>It leaves at dawn and at this hour.</summary>
        public const float MiddayHour = 12f;
        /// <summary>How far a patrol orc or the scout sees (with a clear line).</summary>
        public const float SightReach = 14f;
        /// <summary>A villager is chased this far from where the chase began, no farther.</summary>
        public const float ChaseReach = 30f;
        /// <summary>A villager is alone with nobody else standing this near.</summary>
        public const float AloneReach = 6f;
        /// <summary>Seconds a patrol looks at a work it went to see.</summary>
        public const float LookSeconds = 15f;
        /// <summary>It looks at a work from this near.</summary>
        public const float LookReach = 4f;
        /// <summary>A stockpile this near the work it looked at may be taken...</summary>
        public const float PileReach = 10f;
        /// <summary>...if no fighter stands this near it.</summary>
        public const float GuardReach = Combat.DefendRadius;
        /// <summary>Seconds without a way to what it goes for (a villager behind a shut door, a
        /// catch, a pile, a work) before it gives up.</summary>
        public const float GiveUpSeconds = 20f;
        /// <summary>A point not reached in this long is passed by (it was out of reach after all).</summary>
        public const float LegSeconds = 60f;
        /// <summary>An orc this near a point is at it.</summary>
        public const float PointReach = 2.5f;
        /// <summary>Patrol orcs plan their way again this often (seconds)...</summary>
        public const float RepathSeconds = 1.5f;
        /// <summary>...and, having found none, look again after this long.</summary>
        public const float NoWaySeconds = 5f;
        /// <summary>Alert the patrol brings home when it fell back before fighters.</summary>
        public const float AlertPerRetreat = 5f;
        /// <summary>Meat on an animal of a pen taken as a catch.</summary>
        public const int HerdMeat = 1;

        /// <summary>The scout goes out once a day while the alert is at least this (and under CampRules.GatherAlert).</summary>
        public const float ScoutAlert = 25f;
        /// <summary>It looks at the village from this far from the banner...</summary>
        public const float ScoutReach = 20f;
        /// <summary>...for this many seconds...</summary>
        public const float ScoutLookSeconds = 30f;
        /// <summary>...and runs from any fighter this near.</summary>
        public const float ScoutFleeReach = 10f;
        /// <summary>Alert a scout brings home after looking.</summary>
        public const float AlertPerScout = 15f;

        /// <summary>Orcs walking leave a track every this many blocks...</summary>
        public const float TrackEvery = 6f;
        /// <summary>...that lasts this many days.</summary>
        public const float TrackDays = 1f;
        /// <summary>The most tracks kept at once (the oldest go).</summary>
        public const int MostTracks = 512;
        /// <summary>Blocks from a map edge that orcs fleeing a fallen camp make for.</summary>
        public const int EdgeMargin = 2;
    }

    /// <summary>What the patrol is doing as a whole: at the camp, walking its points, stopped at
    /// one, chasing a villager, looking at a work, falling back before fighters, or going home.</summary>
    public enum PatrolState : byte { Home, Walking, Pausing, Chasing, Investigating, Retreating, Returning,
        /// <summary>Em viagem até o ponto de ronda (o acampamento longe da vila).</summary>
        Marching }

    /// <summary>What one patrol orc does apart from the rest: nothing (with the patrol), hunting a
    /// catch, going for a pile, or carrying either home.</summary>
    public enum PatrolDuty : byte { With, Hunting, Stealing, Carrying }

    /// <summary>An orc of the camp's patrol, out of the camp (H1-2): one of its warriors.</summary>
    public struct OrcPatrol : IComponentData
    {
        /// <summary>The camp's place.</summary>
        public int2 Home;
        public PatrolDuty Duty;
        /// <summary>The animal it hunts.</summary>
        public Entity Quarry;
        /// <summary>The pile it goes for.</summary>
        public int3 Pile;
        /// <summary>What it carries is a catch (else a pile).</summary>
        [MarshalAs(UnmanagedType.U1)] public bool Catch;
        /// <summary>Last time it had a way to what it goes for.</summary>
        public double Since;
    }

    /// <summary>The camp's patrol as a whole (one per camp, its own entity: the owner of the
    /// anchor it carries while out). Its points are <see cref="OrcWaypoint"/>; the works it saw on
    /// this outing, <see cref="OrcWorkSeen"/>.</summary>
    public struct PatrolParty : IComponentData
    {
        /// <summary>O acampamento dela.</summary>
        public int CampId;
        public PatrolState State;
        /// <summary>The point it walks to.</summary>
        public int Index;
        /// <summary>When the stop at a point, or the look at a work, ends (0: not begun).</summary>
        public double Until;
        /// <summary>Walking: when it set off for the point. Chasing, looking: last time it had a way.</summary>
        public double Since;
        /// <summary>When it next leaves (dawn or midday), and not before then after a patrol orc fell.</summary>
        public double NextOutAt, FormAt;
        /// <summary>The villager it chases.</summary>
        public Entity Quarry;
        /// <summary>The work it looks at.</summary>
        public int3 Target;
        /// <summary>Where the chase began.</summary>
        public float3 ChaseFrom;
        /// <summary>The day of its last catch, and of the scout's last outing.</summary>
        public int HuntDay, ScoutDay;
        /// <summary>Alert it brings home (a villager seen, fighters it fell back from).</summary>
        public float News;
        /// <summary>A villager was seen on this outing (counted once).</summary>
        [MarshalAs(UnmanagedType.U1)] public bool Sighted;
    }

    [InternalBufferCapacity(0)]
    public struct OrcWaypoint : IBufferElementData
    {
        public int3 Cell;
    }

    [InternalBufferCapacity(0)]
    public struct OrcWorkSeen : IBufferElementData
    {
        public int3 Cell;
    }

    /// <summary>The camp's scout: walks to near the village, looks, and comes home.</summary>
    public struct OrcScout : IComponentData
    {
        public int3 Spot;
        /// <summary>When its look ends (0: not begun).</summary>
        public double LookUntil;
        /// <summary>Since when it has had no way to its spot (0: it has one).</summary>
        public double Since;
        [MarshalAs(UnmanagedType.U1)] public bool Looked;
        [MarshalAs(UnmanagedType.U1)] public bool Homeward;
    }

    /// <summary>Whose track it is. Only the orcs leave them for now; predators (H1-5) can add theirs.</summary>
    public enum TrackKind : byte { Orc }

    /// <summary>A mark on the ground (not saved: it fades in a day anyway).</summary>
    [InternalBufferCapacity(0)]
    public struct Track : IBufferElementData
    {
        public int3 Cell;
        public double At;
        public TrackKind Kind;
        /// <summary>EXTRA-4: um morador passou por perto e viu: vai para o mapa enquanto durar.</summary>
        [MarshalAs(UnmanagedType.U1)] public bool Seen;
    }

    /// <summary>The tracks' entity: the day a villager last told of one.</summary>
    public struct TrackLog : IComponentData
    {
        public int ReportedDay;
    }

    /// <summary>Marks on the ground left by whoever walks by (H1-2: the orcs).</summary>
    public static class Tracks
    {
        public static Entity Ensure(EntityManager em)
        {
            using (var q = em.CreateEntityQuery(typeof(TrackLog)))
                if (!q.IsEmpty) return q.GetSingletonEntity();
            Entity e = em.CreateEntity(typeof(TrackLog), typeof(Track));
            em.SetName(e, "Tracks");
            return e;
        }

        /// <summary>A mark at a cell (feet), now.</summary>
        public static void Leave(EntityManager em, TrackKind kind, int3 cell, double now)
        {
            DynamicBuffer<Track> all = em.GetBuffer<Track>(Ensure(em));
            if (all.Length >= PatrolRules.MostTracks) all.RemoveAt(0);
            all.Add(new Track { Cell = cell, At = now, Kind = kind });
        }

        /// <summary>Marks older than a day are gone.</summary>
        public static void Expire(EntityManager em, double now)
        {
            DynamicBuffer<Track> all = em.GetBuffer<Track>(Ensure(em));
            double oldest = now - PatrolRules.TrackDays * WorldTime.DayLength;
            int gone = 0;
            while (gone < all.Length && (all[gone].At < oldest || all[gone].At > now + 1.0)) gone++;
            if (gone > 0) all.RemoveRange(0, gone);
        }

        /// <summary>The marks of a kind standing now, for the tests and the fauna.</summary>
        public static int Count(EntityManager em, TrackKind kind)
        {
            int n = 0;
            foreach (Track t in em.GetBuffer<Track>(Ensure(em))) if (t.Kind == kind) n++;
            return n;
        }
    }

    /// <summary>The camp's patrol and scout from outside: what the save, the strip and the tests ask.</summary>
    public static class OrcPatrols
    {
        /// <summary>The patrol of a camp (0: the front one's).</summary>
        public static bool Party(EntityManager em, out Entity e, out PatrolParty p, int campId = 0)
        {
            e = Entity.Null;
            p = default;
            using var q = em.CreateEntityQuery(typeof(PatrolParty));
            if (q.IsEmpty) return false;
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity x in all)
            {
                p = em.GetComponentData<PatrolParty>(x);
                if (!OrcCamps.Same(em, p.CampId, campId)) continue;
                e = x;
                return true;
            }
            p = default;
            return false;
        }

        public static Entity NewParty(EntityManager em, in PatrolParty p)
        {
            Entity e = em.CreateEntity(typeof(PatrolParty), typeof(OrcWaypoint), typeof(OrcWorkSeen));
            em.SetName(e, "OrcPatrol");
            em.SetComponentData(e, p);
            return e;
        }

        /// <summary>The patrol orcs out of a camp (0: of any).</summary>
        public static List<Entity> Members(EntityManager em, int campId = 0)
        {
            var list = new List<Entity>();
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Raider>(), ComponentType.ReadOnly<OrcPatrol>());
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all) if (campId == 0 || OrcCamps.Same(em, em.GetComponentData<Raider>(e).CampId, campId)) list.Add(e);
            return list;
        }

        public static bool Out(EntityManager em, int campId = 0) => Any<OrcPatrol>(em, campId);

        public static bool ScoutOut(EntityManager em, int campId = 0) => Any<OrcScout>(em, campId);

        static bool Any<T>(EntityManager em, int campId) where T : unmanaged, IComponentData
        {
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Raider>(), ComponentType.ReadOnly<T>());
            if (q.IsEmpty) return false;
            if (campId == 0) return true;
            using var all = q.ToComponentDataArray<Raider>(Allocator.Temp);
            foreach (Raider r in all) if (OrcCamps.Same(em, r.CampId, campId)) return true;
            return false;
        }

        /// <summary>For the camp's line: the patrol out, or everyone at the camp (null otherwise).</summary>
        public static string Status(EntityManager em, int campId)
        {
            if (Out(em, campId)) return "patrulha fora";
            if (ScoutOut(em, campId) || OrcCamps.BandOut(em, campId).Count > 0) return null;
            if (Any<RoadBand>(em, campId)) return null; // H2-3
            return "todos no acampamento";
        }

        /// <summary>
        /// The camp is gone (H1-3): its patrol and scout out, and with everyone also the orcs at the
        /// camp and the band, run for the nearest edge of the map (on the road, BASE-2; where there
        /// is no way they are simply gone), and the patrol is no more. An orc already on the road
        /// is gone at once.
        /// </summary>
        public static void Scatter(EntityManager em, int campId, bool everyone = false)
        {
            if (Party(em, out Entity party, out _, campId)) em.DestroyEntity(party);
            var orcs = new List<Entity>();
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<Raider>()))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                    if (OrcCamps.Same(em, em.GetComponentData<Raider>(e).CampId, campId) && !em.HasComponent<NeighbourSoldier>(e)
                        && !(em.HasComponent<EventOrc>(e) && Migration.OfClan(em.GetComponentData<EventOrc>(e).Kind))) // o clã em viagem não é dele
                    if (everyone || em.HasComponent<OrcPatrol>(e) || em.HasComponent<OrcScout>(e) || em.HasComponent<RoadBand>(e)) orcs.Add(e);
            var one = new List<Entity>(1);
            foreach (Entity e in orcs)
            {
                if (em.HasComponent<OrcPatrol>(e)) em.RemoveComponent<OrcPatrol>(e);
                if (em.HasComponent<OrcScout>(e)) em.RemoveComponent<OrcScout>(e);
                if (em.HasComponent<AtCamp>(e)) em.RemoveComponent<AtCamp>(e);
                if (em.HasComponent<Warband>(e)) em.RemoveComponent<Warband>(e);
                if (em.HasComponent<RoadBand>(e)) em.RemoveComponent<RoadBand>(e); // H2-3: o bando de estrada foge também
                if (everyone && em.HasComponent<Travelling>(e))
                {
                    em.DestroyEntity(e); // out of sight on the road: gone
                    Pieces.OrcsGone(em); // Ofícios: com o que levava
                    continue;
                }
                Raider r = em.GetComponentData<Raider>(e);
                r.State = RaiderState.Flee;
                r.HasPath = false;
                r.Home = Edge(em, r.Feet);
                em.SetComponentData(e, r);
                if (em.HasComponent<OnJourney>(e)) continue;
                one.Clear();
                one.Add(e);
                Travel.Send(em, one, r.Home, TravelFaction.Orcs, "longe", TravelErrand.None, out _, out _);
            }
        }

        /// <summary>The nearest spot by the edge of the map.</summary>
        static int3 Edge(EntityManager em, int3 from)
        {
            using var q = em.CreateEntityQuery(typeof(VoxelWorldConfig));
            if (q.IsEmpty) return from;
            VoxelWorldConfig cfg = q.GetSingleton<VoxelWorldConfig>();
            int2 size = cfg.WorldSizeInColumns * cfg.SubchunkSize.xz;
            int m = PatrolRules.EdgeMargin;
            int west = from.x, east = size.x - 1 - from.x, south = from.z, north = size.y - 1 - from.z;
            int least = math.min(math.min(west, east), math.min(south, north));
            int2 xz = least == west ? new int2(m, from.z) : least == east ? new int2(size.x - 1 - m, from.z)
                : least == south ? new int2(from.x, m) : new int2(from.x, size.y - 1 - m);
            return new int3(xz.x, from.y, xz.y);
        }

        // ------------------------------------------------------------------ save

        /// <summary>The patrol as a whole (each orc's part is in the raiders' save).</summary>
        [Serializable]
        public sealed class PartySave
        {
            public bool has;
            public int camp;
            public int state, index, huntDay, scoutDay, quarryId;
            public double until, since, nextOutAt, formAt;
            public GameSave.V3 target;
            public float chaseX, chaseY, chaseZ, news;
            public bool sighted;
            public List<GameSave.V3> points = new List<GameSave.V3>();
            public List<GameSave.V3> seen = new List<GameSave.V3>();
            /// <summary>EXTRA-4: onde e quando os nossos viram a patrulha.</summary>
            public MapSeen.Save spotted = new MapSeen.Save();
        }

        /// <summary>As patrulhas de todos os acampamentos.</summary>
        public static List<PartySave> CaptureAll(EntityManager em)
        {
            var list = new List<PartySave>();
            using var q = em.CreateEntityQuery(typeof(PatrolParty));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all) list.Add(Capture(em, e));
            return list;
        }

        static PartySave Capture(EntityManager em, Entity e)
        {
            PatrolParty p = em.GetComponentData<PatrolParty>(e);
            var dto = new PartySave { has = true, camp = OrcCamps.IdOf(em, p.CampId) };
            dto.state = (int)p.State;
            dto.index = p.Index;
            dto.until = p.Until;
            dto.since = p.Since;
            dto.nextOutAt = p.NextOutAt;
            dto.formAt = p.FormAt;
            dto.quarryId = p.Quarry != Entity.Null && em.Exists(p.Quarry) && em.HasComponent<Villager>(p.Quarry) ? em.GetComponentData<Villager>(p.Quarry).Id : 0;
            dto.target = new GameSave.V3(p.Target);
            dto.chaseX = p.ChaseFrom.x; dto.chaseY = p.ChaseFrom.y; dto.chaseZ = p.ChaseFrom.z;
            dto.huntDay = p.HuntDay;
            dto.scoutDay = p.ScoutDay;
            dto.news = p.News;
            dto.sighted = p.Sighted;
            foreach (OrcWaypoint w in em.GetBuffer<OrcWaypoint>(e)) dto.points.Add(new GameSave.V3(w.Cell));
            foreach (OrcWorkSeen w in em.GetBuffer<OrcWorkSeen>(e)) dto.seen.Add(new GameSave.V3(w.Cell));
            dto.spotted = MapSeen.Capture(em, e);
            return dto;
        }

        /// <summary>The patrol back (after the villagers, whom a chase refers to). Its anchor is put down again as it walks.</summary>
        public static void Restore(EntityManager em, PartySave dto)
        {
            if (dto == null || !dto.has) return;
            Entity e = NewParty(em, new PatrolParty
            {
                CampId = dto.camp, State = (PatrolState)dto.state, Index = dto.index, Until = dto.until, Since = dto.since,
                NextOutAt = dto.nextOutAt, FormAt = dto.formAt, Quarry = ColonyLog.Find(em, dto.quarryId), Target = dto.target.I,
                ChaseFrom = new float3(dto.chaseX, dto.chaseY, dto.chaseZ), HuntDay = dto.huntDay, ScoutDay = dto.scoutDay,
                News = dto.news, Sighted = dto.sighted,
            });
            if (dto.points != null) foreach (GameSave.V3 c in dto.points) em.GetBuffer<OrcWaypoint>(e).Add(new OrcWaypoint { Cell = c.I });
            if (dto.seen != null) foreach (GameSave.V3 c in dto.seen) em.GetBuffer<OrcWorkSeen>(e).Add(new OrcWorkSeen { Cell = c.I });
            MapSeen.Restore(em, e, dto.spotted);
        }
    }

    /// <summary>
    /// The camp's patrol and scout (H1-2). Two warriors leave the camp at dawn and at midday, walk
    /// four to six points of its territory (half on the village's side), stop at each, and come
    /// home; at night everyone is at the fire. What they see they bring home: a villager alone
    /// they chase (alert), fighters as many as they are they fall back from (alert), a work they go
    /// and look at (alert, and a pile near it unguarded is carried off), a deer or a rabbit they
    /// kill and carry (supply). Nothing counts until an orc of the patrol is back at the camp.
    /// The scout walks to near the village on the road (BASE-2), looks, and comes home (alert).
    /// Orcs walking leave tracks; the first villager who sees one each day tells of it.
    /// </summary>
    public partial class RaidSystem
    {
        readonly List<Entity> _patrolOut = new List<Entity>();
        /// <summary>As obras que a patrulha de cada acampamento pode notar.</summary>
        readonly Dictionary<int, List<int3>> _worksOf = new Dictionary<int, List<int3>>();
        readonly List<(float angle, int3 cell)> _points = new List<(float, int3)>();
        readonly Dictionary<Entity, float3> _trackFrom = new Dictionary<Entity, float3>();
        readonly Dictionary<Entity, float> _trackRoad = new Dictionary<Entity, float>();
        double _nextTrackLook;

        enum Way : byte { There, Going, NoWay }

        Entity PartyEntity(int campId) => OrcPatrols.Party(EntityManager, out Entity e, out _, campId) ? e : Entity.Null;

        /// <summary>The next time the patrol leaves: dawn or midday, whichever comes first after now.</summary>
        static double NextSlot(in WorldTime time)
        {
            double hour = WorldTime.DayLength / 24.0;
            double day = math.floor(time.Seconds / WorldTime.DayLength) * WorldTime.DayLength;
            for (int d = 0; d <= 1; d++)
            {
                double start = day + d * WorldTime.DayLength;
                var then = new WorldTime { Seconds = start };
                double dawn = start + WorldTime.NightEndsIn(then.Season) * hour, noon = start + PatrolRules.MiddayHour * hour;
                if (dawn > time.Seconds) return dawn;
                if (noon > time.Seconds) return noon;
            }
            return time.Seconds + WorldTime.DayLength;
        }

        /// <summary>The camp's warriors at home and free (not gathering for a band), nearest the totem first.</summary>
        List<Entity> Residents(in OrcCamp camp)
        {
            EntityManager em = EntityManager;
            var list = new List<(Entity e, float d)>();
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<Raider>(), ComponentType.ReadOnly<AtCamp>(), ComponentType.Exclude<Warband>()))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                {
                    Raider r = em.GetComponentData<Raider>(e);
                    if (r.Kind == RaiderKind.Chief || !OrcCamps.Same(em, r.CampId, camp.CampId)) continue;
                    list.Add((e, math.distance(r.Position, VillagerBody.Centre(camp.Center))));
                }
            list.Sort((a, b) => a.d.CompareTo(b.d));
            var result = new List<Entity>(list.Count);
            foreach (var x in list) result.Add(x.e);
            return result;
        }

        /// <summary>
        /// The patrol and the scout, once a frame: the patrol leaves at its hour (two warriors, with
        /// at least four in the camp, a day after one of it last fell, never at night), carries its
        /// anchor while out, goes home at nightfall, and moves on from point to point; the scout
        /// leaves once a day while the camp is watchful but not gathering.
        /// </summary>
        void PatrolLife(Entity home, int3 banner, in WorldTime time)
        {
            EntityManager em = EntityManager;
            OrcCamp camp = em.GetComponentData<OrcCamp>(home);
            if (!camp.Built || !camp.Started || camp.Cleared) return;
            double now = time.Seconds;
            Entity pe = PartyEntity(camp.CampId);
            if (pe == Entity.Null) pe = OrcPatrols.NewParty(em, new PatrolParty { CampId = camp.CampId, NextOutAt = NextSlot(time) });
            PatrolParty p = em.GetComponentData<PatrolParty>(pe);

            _patrolOut.Clear();
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<Raider>(), ComponentType.ReadOnly<OrcPatrol>(), ComponentType.Exclude<Travelling>()))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all) if (OrcCamps.Same(em, em.GetComponentData<Raider>(e).CampId, camp.CampId)) _patrolOut.Add(e);
            Works(camp, p.State != PatrolState.Home);

            if (p.State == PatrolState.Home)
            {
                if (_patrolOut.Count > 0) p.State = PatrolState.Returning; // out with nobody leading them: home
                else if (now >= p.NextOutAt)
                {
                    if (!CampRules.Resting(camp, now) && !time.IsNight && now >= p.FormAt && camp.Warriors >= PatrolRules.MinWarriors) SetOut(pe, ref p, camp, banner, now);
                    p.NextOutAt = NextSlot(time);
                }
            }
            else if (_patrolOut.Count == 0 && !OrcPatrols.Out(em, camp.CampId))
            {
                // Everyone home (or fallen): the outing is over.
                p.State = PatrolState.Home;
                p.Quarry = Entity.Null;
                p.News = 0f;
                em.GetBuffer<OrcWorkSeen>(pe).Clear();
                StreamAnchors.Remove(em, pe, AnchorKind.Encounter);
                StreamAnchors.Remove(em, pe, AnchorKind.Patrol);
            }
            else
            {
                if (CampRules.FarBeat(camp)) KeepBeat(em, pe, camp);
                if (_patrolOut.Count == 0) { em.SetComponentData(pe, p); ScoutLife(pe, home, banner, camp, time); RoadBandLife( camp, time); return; } // os dois na estrada
                using (var configs = em.CreateEntityQuery(typeof(VoxelWorldConfig)))
                    if (!configs.IsEmpty)
                        StreamAnchors.Put(em, pe, AnchorKind.Encounter, StreamAnchors.ColumnOf(em.GetComponentData<Raider>(_patrolOut[0]).Position, configs.GetSingleton<VoxelWorldConfig>()));
                if (p.State == PatrolState.Marching) StartBeat(pe, ref p, camp, banner, now);
                if (time.IsNight && p.State != PatrolState.Retreating) p.State = PatrolState.Returning;
                Advance(pe, ref p, camp, now);
                if (now >= p.NextOutAt) p.NextOutAt = NextSlot(time); // its hour came while it was still out
            }
            em.SetComponentData(pe, p);
            ScoutLife(pe, home, banner, camp, time);
            RoadBandLife( camp, time); // H2-3
        }

        /// <summary>O chão em volta do ponto de ronda fica carregado enquanto a patrulha está fora.</summary>
        static void KeepBeat(EntityManager em, Entity pe, in OrcCamp camp)
        {
            using var configs = em.CreateEntityQuery(typeof(VoxelWorldConfig));
            if (!configs.IsEmpty) StreamAnchors.Put(em, pe, AnchorKind.Patrol, StreamAnchors.ColumnOf(camp.Beat, configs.GetSingleton<VoxelWorldConfig>()));
        }

        /// <summary>Two warriors leave the camp for points drawn in its territory (from a far camp, for
        /// its beat on the road to the village first).</summary>
        void SetOut(Entity pe, ref PatrolParty p, in OrcCamp camp, int3 banner, double now)
        {
            EntityManager em = EntityManager;
            List<Entity> free = Residents(camp);
            if (free.Count < PatrolRules.Size) return;
            bool march = CampRules.FarBeat(camp);
            em.GetBuffer<OrcWaypoint>(pe).Clear();
            if (!march && !DrawPoints(pe, camp.Center, HomeFeet(camp), banner))
            {
                UnityEngine.Debug.LogWarning($"[Orcs] no point to walk to round the camp at {camp.Center}: no patrol");
                return;
            }
            em.GetBuffer<OrcWorkSeen>(pe).Clear();
            for (int i = 0; i < PatrolRules.Size; i++)
            {
                Entity e = free[i];
                em.RemoveComponent<AtCamp>(e);
                em.AddComponentData(e, new OrcPatrol { Home = camp.Location, Since = now });
                Raider r = em.GetComponentData<Raider>(e);
                r.HasPath = false;
                r.RepathAt = now;
                r.State = RaiderState.Approach;
                r.Home = camp.Center;
                em.SetComponentData(e, r);
            }
            p.State = march ? PatrolState.Marching : PatrolState.Walking;
            p.Index = 0;
            p.Since = now;
            p.Until = 0;
            p.Quarry = Entity.Null;
            p.News = 0f;
            p.Sighted = false;
            if (!march) return;
            // Em viagem até o ponto de ronda; sem caminho, ficam em casa até a próxima hora.
            var two = new List<Entity> { free[0], free[1] };
            if (Travel.Send(em, two, camp.Beat, TravelFaction.Orcs, "a ronda", TravelErrand.None, out _, out string why)) return;
            UnityEngine.Debug.LogWarning($"[Orcs] the patrol has no way from the camp at {camp.Center} to its beat at {camp.Beat} ({why}): it stays");
            foreach (Entity e in two)
            {
                em.RemoveComponent<OrcPatrol>(e);
                em.AddComponentData(e, new AtCamp { Spot = em.GetComponentData<Raider>(e).Feet, NextAt = now });
            }
            p.State = PatrolState.Home;
        }

        /// <summary>Os pontos da saída, em volta de um centro (o acampamento, ou o ponto de ronda).</summary>
        bool DrawPoints(Entity pe, int3 centre, int3 from, int3 banner)
        {
            if (!ChoosePoints(centre, from, banner)) return false;
            DynamicBuffer<OrcWaypoint> points = EntityManager.GetBuffer<OrcWaypoint>(pe);
            points.Clear();
            foreach (var point in _points) points.Add(new OrcWaypoint { Cell = point.cell });
            return true;
        }

        /// <summary>Chegaram ao ponto de ronda: com o chão carregado, sorteiam os pontos dali e começam a andar.</summary>
        void StartBeat(Entity pe, ref PatrolParty p, in OrcCamp camp, int3 banner, double now)
        {
            EntityManager em = EntityManager;
            Entity first = Entity.Null;
            foreach (Entity e in _patrolOut) if (!em.HasComponent<OnJourney>(e)) { first = e; break; }
            if (first == Entity.Null) return; // ainda a caminho
            VoxelReader world = VoxelReader.Create(em);
            int3 feet = em.GetComponentData<Raider>(first).Feet;
            bool ready = world.IsLoaded(camp.Beat) && world.IsLoaded(feet);
            if (ready && DrawPoints(pe, camp.Beat, feet, banner))
            {
                p.State = PatrolState.Walking;
                p.Index = 0;
                p.Since = now;
            }
            else if (now - p.Since > PatrolRules.LegSeconds * 5f) p.State = PatrolState.Returning; // o chão não veio, ou nenhum ponto
        }

        /// <summary>
        /// Four to six points the patrol can walk to in the territory, half of them on the village's
        /// side, in order round the camp. False when there is none.
        /// </summary>
        bool ChoosePoints(int3 centre, int3 from, int3 banner)
        {
            _points.Clear();
            float2 toVillage = math.normalizesafe((float2)(banner.xz - centre.xz), new float2(1, 0));
            float facing = math.atan2(toVillage.y, toVillage.x);
            int count = _random.NextInt(PatrolRules.FewestPoints, PatrolRules.MostPoints + 1);
            int villageSide = (count + 1) / 2;
            for (int i = 0; i < count; i++)
            {
                for (int tries = 0; tries < PatrolRules.PointTries; tries++)
                {
                    float off = _random.NextFloat(-math.PI / 2f, math.PI / 2f) + (i < villageSide ? 0f : math.PI);
                    off = math.atan2(math.sin(off), math.cos(off));
                    float d = _random.NextFloat(PatrolRules.NearestPoint, PatrolRules.Territory);
                    float a = facing + off;
                    int2 xz = centre.xz + (int2)math.round(new float2(math.cos(a), math.sin(a)) * d);
                    VoxelReader world = VoxelReader.Create(EntityManager);
                    if (!PointAt(ref world, new int3(xz.x, centre.y, xz.y), from, out int3 cell)) continue;
                    if (Dragon.InTerritory(EntityManager, cell)) continue; // H4-6: nenhuma patrulha entra no território do dragão
                    _points.Add((off, cell));
                    break;
                }
            }
            _points.Sort((x, y) => x.angle.CompareTo(y.angle));
            return _points.Count > 0;
        }

        /// <summary>
        /// Ground at a spot that can be walked to from the camp, on foot through the loaded world.
        /// Only where the ground is loaded (the camp's anchor keeps 32 to 47 blocks round it, so
        /// most of the territory): over the unloaded ground neither the walk can be checked cheaply
        /// (the road's route planner costs far too much for this) nor the height trusted (natural
        /// relief has walls a patrol cannot climb).
        /// </summary>
        bool PointAt(ref VoxelReader world, int3 near, int3 from, out int3 cell)
        {
            cell = near;
            if (!world.IsLoaded(near) || !Nav.TryStandNear(ref world, near.xz, near.y, 3, out cell)) return false;
            _goals.Clear();
            _goals.Add(cell);
            return Nav.FindPath(ref world, from, _goals, _path);
        }

        /// <summary>Works, roads and outposts within the territory the patrol may look at (once each).
        /// Roads, ramps and bridges marked outside the village (H2-2: RoadWork, feitas ou não) contam como obra.</summary>
        void Works(in OrcCamp camp, bool lookout)
        {
            EntityManager em = EntityManager;
            if (!_worksOf.TryGetValue(camp.CampId, out List<int3> _works)) _worksOf[camp.CampId] = _works = new List<int3>();
            _works.Clear();
            if (!lookout) return; // ninguém fora para ver
            float reach = CampRules.WorkReach;
            float2 beat = CampRules.BeatOf(camp);
            using (var q = em.CreateEntityQuery(typeof(ConstructionSite), typeof(BuildTask)))
            using (var sites = q.ToEntityArray(Allocator.Temp))
                foreach (Entity s in sites)
                {
                    if (em.GetComponentData<ConstructionSite>(s).Draft) continue;
                    DynamicBuffer<BuildTask> tasks = em.GetBuffer<BuildTask>(s, true);
                    if (tasks.Length > 0 && math.distance((float2)tasks[0].Voxel.xz, beat) <= reach) _works.Add(tasks[0].Voxel);
                }
            // H2-4: o marco de um posto que a patrulha possa ver de onde anda (o território e mais o que ela enxerga).
            float postReach = math.max(reach, PatrolRules.Territory + CampRules.PostSeenReach);
            using (var q = em.CreateEntityQuery(typeof(Outpost)))
            using (var posts = q.ToComponentDataArray<Outpost>(Allocator.Temp))
                foreach (Outpost post in posts)
                    if (math.distance((float2)post.Site.xz, beat) <= (post.Phase == OutpostPhase.Founded ? postReach : reach)) _works.Add(post.Site);
            using (var q = em.CreateEntityQuery(typeof(RoadWork)))
            using (var roads = q.ToComponentDataArray<RoadWork>(Allocator.Temp))
                foreach (RoadWork road in roads)
                    if (math.distance((float2)road.Stand.xz, beat) <= reach) _works.Add(road.Stand);
        }

        bool Known(Entity pe, int3 cell)
        {
            EntityManager em = EntityManager;
            if (OrcCamps.Of(em, em.GetComponentData<PatrolParty>(pe).CampId, out Entity home, out _))
                foreach (CampNotice n in em.GetBuffer<CampNotice>(home)) if (n.Cell.Equals(cell)) return true;
            foreach (OrcWorkSeen w in em.GetBuffer<OrcWorkSeen>(pe)) if (w.Cell.Equals(cell)) return true;
            return false;
        }

        bool At(Entity e, int3 cell, float reach)
        {
            float3 at = EntityManager.GetComponentData<Raider>(e).Position;
            return math.distance(at.xz, VillagerBody.Centre(cell).xz) <= reach && math.abs(at.y - cell.y) <= 2.5f;
        }

        /// <summary>The patrol moves on: at a point everyone stops a while, then the next, then home;
        /// a chase or a look ends and it walks on.</summary>
        void Advance(Entity pe, ref PatrolParty p, in OrcCamp camp, double now)
        {
            EntityManager em = EntityManager;
            DynamicBuffer<OrcWaypoint> points = em.GetBuffer<OrcWaypoint>(pe);
            switch (p.State)
            {
                case PatrolState.Walking:
                {
                    if (p.Index >= points.Length) { p.State = PatrolState.Returning; break; }
                    int3 goal = points[p.Index].Cell;
                    int with = 0;
                    bool all = true;
                    foreach (Entity e in _patrolOut)
                    {
                        if (em.GetComponentData<OrcPatrol>(e).Duty != PatrolDuty.With) continue;
                        with++;
                        all &= At(e, goal, PatrolRules.PointReach);
                    }
                    if ((with > 0 && all) || now - p.Since > PatrolRules.LegSeconds)
                    {
                        p.State = PatrolState.Pausing;
                        p.Until = now + PatrolRules.PauseSeconds;
                    }
                    break;
                }
                case PatrolState.Pausing:
                    if (now < p.Until) break;
                    p.Index++;
                    p.Since = now;
                    p.Until = 0;
                    p.State = p.Index >= points.Length ? PatrolState.Returning : PatrolState.Walking;
                    break;
                case PatrolState.Chasing:
                {
                    Entity v = p.Quarry;
                    bool there = v != Entity.Null && em.Exists(v) && em.HasComponent<VillagerBody>(v) && !em.HasComponent<KnockedOut>(v)
                        && !em.HasComponent<Captive>(v) && !em.HasComponent<Travelling>(v) && !em.HasComponent<Away>(v);
                    if (!there || math.distance(em.GetComponentData<VillagerBody>(v).Position, p.ChaseFrom) > PatrolRules.ChaseReach
                        || now - p.Since > PatrolRules.GiveUpSeconds)
                        WalkOn(ref p, now);
                    break;
                }
                case PatrolState.Investigating:
                    if (p.Until > 0)
                    {
                        if (now < p.Until) break;
                        if (!Known(pe, p.Target)) em.GetBuffer<OrcWorkSeen>(pe).Add(new OrcWorkSeen { Cell = p.Target });
                        TakeAPile(p.Target, now);
                        WalkOn(ref p, now);
                        break;
                    }
                    foreach (Entity e in _patrolOut)
                        if (em.GetComponentData<OrcPatrol>(e).Duty == PatrolDuty.With && At(e, p.Target, PatrolRules.LookReach))
                        {
                            p.Until = now + PatrolRules.LookSeconds;
                            break;
                        }
                    if (p.Until == 0 && now - p.Since > PatrolRules.GiveUpSeconds) WalkOn(ref p, now);
                    break;
            }
        }

        static void WalkOn(ref PatrolParty p, double now)
        {
            p.State = PatrolState.Walking;
            p.Since = now;
            p.Until = 0;
            p.Quarry = Entity.Null;
        }

        /// <summary>After looking at a work: the nearest pile with something in it near the work and
        /// no fighter by it, and the patrol orc nearest it goes for it.</summary>
        void TakeAPile(int3 work, double now)
        {
            EntityManager em = EntityManager;
            Entity pile = NearestPileWithItems(VillagerBody.Centre(work), out int3 cell);
            if (pile == Entity.Null || math.distance((float3)cell, (float3)work) > PatrolRules.PileReach) return;
            foreach (var s in _standing)
                if (Professions.Fights(em.GetComponentData<Villager>(s.v).Profession) && math.distance(s.at, VillagerBody.Centre(cell)) <= PatrolRules.GuardReach) return;
            Entity taker = Entity.Null;
            float best = float.MaxValue;
            foreach (Entity e in _patrolOut)
            {
                if (!em.Exists(e) || em.GetComponentData<OrcPatrol>(e).Duty != PatrolDuty.With) continue;
                float d = math.distance(em.GetComponentData<Raider>(e).Position, VillagerBody.Centre(cell));
                if (d < best) { best = d; taker = e; }
            }
            if (taker == Entity.Null) return;
            OrcPatrol o = em.GetComponentData<OrcPatrol>(taker);
            o.Duty = PatrolDuty.Stealing;
            o.Pile = cell;
            o.Since = now;
            em.SetComponentData(taker, o);
        }

        /// <summary>A patrol orc (not in a fight): its own errand if it has one (a catch, a pile,
        /// carrying home), else with the patrol: what it sees, and where the patrol goes.</summary>
        void PatrolWalk(Entity e, ref Raider r, Entity colony, float dt, double now, ref VoxelReader world)
        {
            EntityManager em = EntityManager;
            if (em.HasComponent<OnJourney>(e))
            {
                if (Travel.Steer(em, e, r.Position, out int3 board)) GoTo(e, ref r, board, dt, now, ref world);
                return;
            }
            Entity pe = PartyEntity(r.CampId);
            if (pe == Entity.Null) return; // a patrol orc without its camp's patrol (a test's): it stands
            OrcPatrol o = em.GetComponentData<OrcPatrol>(e);
            PatrolParty p = em.GetComponentData<PatrolParty>(pe);
            switch (o.Duty)
            {
                case PatrolDuty.Carrying:
                    WalkHome(e, ref r, dt, now, ref world);
                    return;
                case PatrolDuty.Hunting:
                    HuntCatch(e, ref r, ref o, colony, dt, now, ref world);
                    em.SetComponentData(e, o);
                    return;
                case PatrolDuty.Stealing:
                    GoForPile(e, ref r, ref o, dt, now, ref world);
                    em.SetComponentData(e, o);
                    return;
            }
            if (r.State == RaiderState.Flee || p.State is PatrolState.Home or PatrolState.Returning or PatrolState.Retreating)
            {
                WalkHome(e, ref r, dt, now, ref world); // badly hurt, or the patrol is going home
                return;
            }
            if (Look(e, ref r, ref o, ref p, colony, now, ref world))
            {
                em.SetComponentData(pe, p);
                em.SetComponentData(e, o);
                return;
            }
            Way way;
            switch (p.State)
            {
                case PatrolState.Chasing:
                    way = em.Exists(p.Quarry) && em.HasComponent<VillagerBody>(p.Quarry)
                        ? Toward(e, ref r, em.GetComponentData<VillagerBody>(p.Quarry).Feet, Combat.MeleeReach * 0.8f, dt, now, ref world) : Way.NoWay;
                    if (way != Way.NoWay) p.Since = now;
                    em.SetComponentData(pe, p);
                    break;
                case PatrolState.Investigating:
                    way = Toward(e, ref r, p.Target, PatrolRules.LookReach - 1f, dt, now, ref world);
                    if (way != Way.NoWay && p.Until == 0) { p.Since = now; em.SetComponentData(pe, p); }
                    break;
                default:
                {
                    DynamicBuffer<OrcWaypoint> points = em.GetBuffer<OrcWaypoint>(pe);
                    if (p.Index < points.Length) Toward(e, ref r, points[p.Index].Cell, PatrolRules.PointReach - 1f, dt, now, ref world);
                    break;
                }
            }
        }

        /// <summary>
        /// What a patrol orc sees (within reach, with a clear line), in order: fighters as many as
        /// the patrol or more, and the patrol falls back; walking its points: a villager alone who
        /// does not fight, and it chases them; a work in the territory not yet seen, and it goes to
        /// look; once a day, a deer, a rabbit or an animal out of its pen, and this orc hunts it.
        /// True when the patrol (or this orc) took something up.
        /// </summary>
        bool Look(Entity e, ref Raider r, ref OrcPatrol o, ref PatrolParty p, Entity colony, double now, ref VoxelReader world)
        {
            EntityManager em = EntityManager;
            SeeCarts(r, ref world, now); // H2-3: uma carroça em viagem à vista marca o trecho

            int fighters = 0;
            Entity lone = Entity.Null;
            float loneD = PatrolRules.SightReach;
            foreach (var s in _standing)
            {
                float d = math.distance(s.at, r.Position);
                if (d > PatrolRules.SightReach || !Combat.Sees(ref world, r.Position, s.at)) continue;
                if (Professions.Fights(em.GetComponentData<Villager>(s.v).Profession)) { fighters++; continue; }
                if (d < loneD && Alone(s.v, s.at)) { loneD = d; lone = s.v; }
            }
            if (fighters > 0 && fighters >= OrcPatrols.Members(em, r.CampId).Count)
            {
                p.State = PatrolState.Retreating;
                p.News += PatrolRules.AlertPerRetreat;
                return true;
            }
            if (p.State != PatrolState.Walking && p.State != PatrolState.Pausing) return false;
            if (lone != Entity.Null)
            {
                p.State = PatrolState.Chasing;
                p.Quarry = lone;
                p.ChaseFrom = r.Position;
                p.Since = now;
                p.Until = 0;
                if (!p.Sighted)
                {
                    p.Sighted = true;
                    p.News += CampRules.AlertPerSighting;
                }
                return true;
            }
            Entity pe = PartyEntity(r.CampId);
            if (_worksOf.TryGetValue(OrcCamps.IdOf(em, r.CampId), out List<int3> works))
            foreach (int3 work in works)
            {
                float3 at = VillagerBody.Centre(work);
                if (math.distance(at, r.Position) > PatrolRules.SightReach || Known(pe, work) || !Combat.Sees(ref world, r.Position, at)) continue;
                p.State = PatrolState.Investigating;
                p.Target = work;
                p.Since = now;
                p.Until = 0;
                return true;
            }
            int day = em.GetComponentData<WorldTime>(colony).Day;
            if (p.HuntDay != day && Prey(r, ref world, out Entity prey))
            {
                p.HuntDay = day;
                o.Duty = PatrolDuty.Hunting;
                o.Quarry = prey;
                o.Since = now;
                return true;
            }
            return false;
        }

        /// <summary>Nobody else standing near this villager.</summary>
        bool Alone(Entity v, float3 at)
        {
            foreach (var s in _standing)
                if (s.v != v && math.distance(s.at, at) <= PatrolRules.AloneReach) return false;
            return true;
        }

        bool InTerritory(float3 at, int campId)
        {
            if (!OrcCamps.Of(EntityManager, campId, out _, out OrcCamp camp)) return false;
            return math.distance(at.xz, (float2)CampRules.BeatOf(camp)) <= PatrolRules.Territory;
        }

        /// <summary>A deer or rabbit in the territory in sight, or a herd animal out of its pen.</summary>
        bool Prey(in Raider r, ref VoxelReader world, out Entity prey)
        {
            EntityManager em = EntityManager;
            float3 from = r.Position;
            prey = Entity.Null;
            float best = PatrolRules.SightReach;
            using (var q = em.CreateEntityQuery(typeof(WildAnimal)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity a in all)
                {
                    WildAnimal w = em.GetComponentData<WildAnimal>(a);
                    if (!w.Prey || w.Tamed || w.Taming || w.Health <= 0f) continue;
                    float d = math.distance(w.Position, from);
                    if (d >= best || !InTerritory(w.Position, r.CampId) || !Combat.Sees(ref world, from, w.Position)) continue;
                    best = d;
                    prey = a;
                }
            using (var q = em.CreateEntityQuery(typeof(Animal)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity a in all)
                {
                    Animal h = em.GetComponentData<Animal>(a);
                    if (!OutOfPen(h)) continue;
                    float d = math.distance(h.Position, from);
                    if (d >= best || !InTerritory(h.Position, r.CampId) || !Combat.Sees(ref world, from, h.Position)) continue;
                    best = d;
                    prey = a;
                }
            return prey != Entity.Null;
        }

        bool OutOfPen(in Animal a)
        {
            EntityManager em = EntityManager;
            if (a.Pen == Entity.Null || !em.Exists(a.Pen) || !em.HasComponent<Pen>(a.Pen)) return true;
            Pen pen = em.GetComponentData<Pen>(a.Pen);
            int2 cell = (int2)math.floor(a.Position.xz);
            return math.any(cell < pen.Min.xz) || math.any(cell >= pen.Min.xz + pen.Size);
        }

        /// <summary>The hunter goes for its catch; at it, the animal is killed (one less in its
        /// region) and carried home as meat. Gone, or out of reach for long: back with the patrol.</summary>
        void HuntCatch(Entity e, ref Raider r, ref OrcPatrol o, Entity colony, float dt, double now, ref VoxelReader world)
        {
            EntityManager em = EntityManager;
            Entity a = o.Quarry;
            bool wild = a != Entity.Null && em.Exists(a) && em.HasComponent<WildAnimal>(a);
            bool herd = a != Entity.Null && em.Exists(a) && em.HasComponent<Animal>(a);
            if (!wild && !herd) { o.Duty = PatrolDuty.With; o.Quarry = Entity.Null; return; }
            float3 at = wild ? em.GetComponentData<WildAnimal>(a).Position : em.GetComponentData<Animal>(a).Position;
            Way way = Toward(e, ref r, (int3)math.floor(at + new float3(0f, 0.01f, 0f)), Combat.MeleeReach, dt, now, ref world);
            if (way == Way.There)
            {
                int meat;
                if (wild)
                {
                    WildAnimal w = em.GetComponentData<WildAnimal>(a);
                    Fauna.Take(em, colony, w.HomeRegion, w.Kind == WildAnimalKind.Deer);
                    meat = w.Meat;
                }
                else meat = PatrolRules.HerdMeat;
                em.DestroyEntity(a);
                FaceAndStrike(ref r, at, now);
                r.Loot = Item.Meat;
                r.LootCount = meat;
                r.HasPath = false;
                o.Duty = PatrolDuty.Carrying;
                o.Catch = true;
                o.Quarry = Entity.Null;
                return;
            }
            if (way != Way.NoWay) o.Since = now;
            else if (now - o.Since > PatrolRules.GiveUpSeconds) { o.Duty = PatrolDuty.With; o.Quarry = Entity.Null; }
        }

        /// <summary>To the pile; there, it takes what it can carry and goes home with it.</summary>
        void GoForPile(Entity e, ref Raider r, ref OrcPatrol o, float dt, double now, ref VoxelReader world)
        {
            Way way = Toward(e, ref r, o.Pile, 1.8f, dt, now, ref world);
            if (way == Way.There)
            {
                Entity pile = NearestPileWithItems(r.Position, out int3 cell);
                if (pile != Entity.Null && math.distance((float3)cell, (float3)o.Pile) <= 1.5f)
                {
                    Steal(ref r, pile);
                    r.State = RaiderState.Approach;
                }
                o.Duty = r.LootCount > 0 ? PatrolDuty.Carrying : PatrolDuty.With;
                o.Catch = false;
                return;
            }
            if (way != Way.NoWay) o.Since = now;
            else if (now - o.Since > PatrolRules.GiveUpSeconds) o.Duty = PatrolDuty.With;
        }

        /// <summary>Back to the camp on foot; inside it, home.</summary>
        void WalkHome(Entity e, ref Raider r, float dt, double now, ref VoxelReader world)
        {
            EntityManager em = EntityManager;
            if (!OrcCamps.Of(em, r.CampId, out _, out OrcCamp camp) || !camp.Built) return;
            if (ByTheCamp(r))
            {
                PatrolHome(e, ref r, now);
                return;
            }
            // Longe demais para a ronda de sempre: volta em viagem (do ponto de ronda, ou de uma perseguição).
            if (math.distance(r.Position.xz, (float2)camp.Location) > CampRules.BeatTravel && CampRules.FarBeat(camp))
            {
                if (now < r.RepathAt && r.HasPath) { Toward(e, ref r, HomeFeet(camp), PatrolRules.PointReach, dt, now, ref world); return; }
                r.RepathAt = now + 10.0;
                r.HasPath = true;
                em.GetBuffer<RaiderStep>(e).Clear();
                r.Next = 0;
                em.SetComponentData(e, r);
                bool sent = Travel.Send(em, new List<Entity> { e }, HomeFeet(camp), TravelFaction.Orcs, "o acampamento", TravelErrand.Return, out Entity group, out _) && group != Entity.Null;
                r = em.GetComponentData<Raider>(e);
                if (sent) return;
                world = VoxelReader.Create(em);
                world.Barred = true;
            }
            Toward(e, ref r, HomeFeet(camp), PatrolRules.PointReach, dt, now, ref world);
        }

        /// <summary>
        /// A patrol orc is back at the camp: what the patrol saw counts now (a villager seen, fighters
        /// it fell back from, each work it looked at, kept as noticed), what it carries is the camp's
        /// (a catch's supply; a pile's supply, kept in the depot), and it is one of the camp's again.
        /// </summary>
        void PatrolHome(Entity e, ref Raider r, double now)
        {
            EntityManager em = EntityManager;
            OrcPatrol o = em.GetComponentData<OrcPatrol>(e);
            if (OrcCamps.Of(em, r.CampId, out Entity home, out OrcCamp camp))
            {
                Entity pe = PartyEntity(r.CampId);
                if (pe != Entity.Null)
                {
                    PatrolParty p = em.GetComponentData<PatrolParty>(pe);
                    float alert = p.News;
                    var seen = em.GetBuffer<OrcWorkSeen>(pe).ToNativeArray(Allocator.Temp);
                    foreach (OrcWorkSeen w in seen)
                    {
                        alert += CampRules.AlertPerWork;
                        bool known = false;
                        foreach (CampNotice n in em.GetBuffer<CampNotice>(home)) known |= n.Cell.Equals(w.Cell);
                        if (!known) em.GetBuffer<CampNotice>(home).Add(new CampNotice { Cell = w.Cell });
                        PostRaids.DiscoverAt(em, w.Cell, r.CampId); // H2-4: era o marco de um posto
                    }
                    seen.Dispose();
                    em.GetBuffer<OrcWorkSeen>(pe).Clear();
                    p.News = 0f;
                    em.SetComponentData(pe, p);
                    OrcCamps.AddAlert(ref camp, alert);
                }
                if (r.LootCount > 0)
                {
                    if (o.Catch) OrcCamps.AddSupply(ref camp, CampRules.SupplyPerHunt);
                    else
                    {
                        OrcCamps.AddSupply(ref camp, CampRules.SupplyPerPile);
                        OrcCamps.Keep(em, r.Loot, r.LootCount, r.CampId);
                    }
                }
                em.SetComponentData(home, camp);
            }
            r.LootCount = 0;
            r.State = RaiderState.Approach;
            r.HasPath = false;
            em.GetBuffer<RaiderStep>(e).Clear();
            em.SetComponentData(e, r);
            em.RemoveComponent<OrcPatrol>(e);
            em.AddComponentData(e, new AtCamp { Spot = r.Feet, NextAt = now });
        }

        /// <summary>A patrol orc fell: no patrol leaves again before a day has passed.</summary>
        void PatrolFell(double now, int campId)
        {
            Entity pe = PartyEntity(campId);
            if (pe == Entity.Null) return;
            PatrolParty p = EntityManager.GetComponentData<PatrolParty>(pe);
            p.FormAt = now + PatrolRules.ReformDays * WorldTime.DayLength;
            EntityManager.SetComponentData(pe, p);
        }

        /// <summary>
        /// Walks to a cell (or, while the ground there is not loaded yet, to a spot short of it on
        /// the way), planning again when the way runs out or the cell moved. There: within reach of it.
        /// </summary>
        Way Toward(Entity e, ref Raider r, int3 goal, float reach, float dt, double now, ref VoxelReader world)
        {
            DynamicBuffer<RaiderStep> steps = EntityManager.GetBuffer<RaiderStep>(e);
            if (math.distance(r.Position.xz, VillagerBody.Centre(goal).xz) <= reach && math.abs(r.Position.y - goal.y) <= 2.5f) return Way.There;
            bool loaded = world.IsLoaded(goal);
            bool stale = !r.HasPath || r.Next >= steps.Length
                || (loaded && math.distance((float3)steps[steps.Length - 1].Cell, (float3)goal) > reach + 1.5f);
            if (stale && now >= r.RepathAt)
            {
                r.RepathAt = now + PatrolRules.RepathSeconds;
                _goals.Clear();
                Nav.WorkSpots(ref world, goal, _goals);
                _goals.Add(goal);
                bool found = loaded ? FindPath(r.Feet, ref world, steps, ref r) : ComeCloser(ref r, goal, steps, ref world);
                if (!found)
                {
                    r.HasPath = false;
                    r.RepathAt = now + PatrolRules.NoWaySeconds;
                    return Way.NoWay;
                }
            }
            if (r.HasPath && r.Next < steps.Length) Step(ref r, steps, dt);
            return r.HasPath ? Way.Going : Way.NoWay;
        }

        // ------------------------------------------------------------------ the scout

        /// <summary>Once a day, by day, with the camp watchful but not gathering: a warrior goes to
        /// look at the village from near it, on the road (BASE-2).</summary>
        void ScoutLife(Entity pe, Entity home, int3 banner, in OrcCamp camp, in WorldTime time)
        {
            EntityManager em = EntityManager;
            PatrolParty p = em.GetComponentData<PatrolParty>(pe);
            if (CampRules.Resting(camp, time.Seconds) || time.IsNight || p.ScoutDay == time.Day || camp.Band != BandPhase.None) return;
            if (camp.Alert < PatrolRules.ScoutAlert || camp.Alert >= CampRules.GatherAlert || OrcPatrols.ScoutOut(em, camp.CampId)) return;
            List<Entity> free = Residents(camp);
            if (free.Count == 0) return;
            p.ScoutDay = time.Day;
            em.SetComponentData(pe, p);
            TravelSystem travel = World.GetExistingSystemManaged<TravelSystem>();
            // H2-4: a vila, ou um posto ao alcance ainda não descoberto (um dia sim, outro não).
            if (travel == null || !ScoutGoal(home, camp, banner, travel, out int3 spot, out string destination)) return;
            Entity orc = free[0];
            em.RemoveComponent<AtCamp>(orc);
            em.AddComponentData(orc, new OrcScout { Spot = spot });
            Raider r = em.GetComponentData<Raider>(orc);
            r.HasPath = false;
            r.State = RaiderState.Approach;
            r.Home = camp.Center;
            em.SetComponentData(orc, r);
            if (Travel.Send(em, new List<Entity> { orc }, spot, TravelFaction.Orcs, destination, TravelErrand.None, out _, out string why)) return;
            UnityEngine.Debug.LogWarning($"[Orcs] the scout has no way from the camp at {camp.Center} to the village ({why}): it stays");
            em.RemoveComponent<OrcScout>(orc);
            em.AddComponentData(orc, new AtCamp { Spot = r.Feet, NextAt = time.Seconds });
        }

        /// <summary>The scout in the world: to its spot, a look, and home on the road; any fighter
        /// near and it runs home at once (bringing nothing).</summary>
        void ScoutWalk(Entity e, ref Raider r, float dt, double now, ref VoxelReader world)
        {
            EntityManager em = EntityManager;
            if (em.HasComponent<OnJourney>(e))
            {
                if (Travel.Steer(em, e, r.Position, out int3 board)) GoTo(e, ref r, board, dt, now, ref world);
                return;
            }
            OrcScout s = em.GetComponentData<OrcScout>(e);
            SeeCarts(r, ref world, now); // H2-3
            if (!s.Homeward)
            {
                foreach (var v in _standing)
                    if (Professions.Fights(em.GetComponentData<Villager>(v.v).Profession) && math.distance(v.at, r.Position) < PatrolRules.ScoutFleeReach)
                    {
                        s.Homeward = true;
                        break;
                    }
            }
            if (!s.Homeward)
            {
                Way way = Toward(e, ref r, s.Spot, PatrolRules.PointReach, dt, now, ref world);
                if (way == Way.There)
                {
                    if (s.LookUntil == 0) s.LookUntil = now + PatrolRules.ScoutLookSeconds;
                    else if (now >= s.LookUntil) { s.Looked = true; s.Homeward = true; }
                }
                if (way != Way.NoWay) s.Since = 0;
                else if (s.Since == 0) s.Since = now;
                else if (now - s.Since > PatrolRules.GiveUpSeconds)
                {
                    s.Homeward = true;
                    // H2-4: sem caminho até o ponto, mas já na área do posto: viu o posto daqui.
                    s.Looked |= PostRaids.SeesPostFrom(em, s.Spot, r.Position);
                }
                em.SetComponentData(e, s);
                if (!s.Homeward) return;
                r.RepathAt = now;
            }
            em.SetComponentData(e, s);
            if (!OrcCamps.Of(em, r.CampId, out Entity home_, out OrcCamp camp) || !camp.Built) return;
            if (ByTheCamp(r))
            {
                // Home: what it saw counts now (H2-4: a post it looked at is found).
                if (s.Looked && !PostRaids.ScoutedPost(em, s.Spot))
                {
                    OrcCamps.AddAlert(ref camp, PatrolRules.AlertPerScout);
                    em.SetComponentData(home_, camp);
                }
                r.State = RaiderState.Approach;
                r.HasPath = false;
                em.GetBuffer<RaiderStep>(e).Clear();
                em.SetComponentData(e, r);
                em.RemoveComponent<OrcScout>(e);
                em.AddComponentData(e, new AtCamp { Spot = r.Feet, NextAt = now });
                return;
            }
            if (now < r.RepathAt) return;
            r.RepathAt = now + 10.0;
            em.SetComponentData(e, r);
            int3 home = HomeFeet(camp);
            if (Travel.Send(em, new List<Entity> { e }, home, TravelFaction.Orcs, "o acampamento", TravelErrand.Return, out Entity group, out _) && group != Entity.Null)
            {
                r = em.GetComponentData<Raider>(e);
                return;
            }
            r = em.GetComponentData<Raider>(e);
            world = VoxelReader.Create(em);
            world.Barred = true;
            Toward(e, ref r, home, PatrolRules.PointReach, dt, now, ref world);
        }

        // ------------------------------------------------------------------ tracks

        /// <summary>The patrol, the scout and the band leave a mark every few blocks they walk, in
        /// the world and on the road; marks fade after a day; the first villager who sees one each
        /// day tells of it, with where it lies from the banner.</summary>
        void TrackLife(int3 banner, double now)
        {
            EntityManager em = EntityManager;
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<Raider>(), ComponentType.Exclude<Travelling>(), ComponentType.Exclude<AtCamp>()))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                {
                    if (!em.HasComponent<OrcPatrol>(e) && !em.HasComponent<OrcScout>(e) && !em.HasComponent<Warband>(e)) continue;
                    float3 at = em.GetComponentData<Raider>(e).Position;
                    if (!_trackFrom.TryGetValue(e, out float3 from)) { _trackFrom[e] = at; continue; }
                    if (math.distance(from, at) < PatrolRules.TrackEvery) continue;
                    _trackFrom[e] = at;
                    Tracks.Leave(em, TrackKind.Orc, (int3)math.floor(at + new float3(0f, 0.01f, 0f)), now);
                }
            using (var q = em.CreateEntityQuery(typeof(TravelGroup), typeof(TravelStep)))
            using (var groups = q.ToEntityArray(Allocator.Temp))
                foreach (Entity g in groups)
                {
                    TravelGroup t = em.GetComponentData<TravelGroup>(g);
                    if (t.Faction != TravelFaction.Orcs) continue;
                    if (!_trackRoad.TryGetValue(g, out float last)) { _trackRoad[g] = t.Progress; continue; }
                    if (math.abs(t.Progress - last) < PatrolRules.TrackEvery) continue;
                    _trackRoad[g] = t.Progress;
                    DynamicBuffer<TravelStep> route = em.GetBuffer<TravelStep>(g, true);
                    // H2-3: o bando de estrada deixa rastros só nos últimos blocos antes do ponto de tocaia.
                    if (em.HasComponent<RoadAmbush>(g) && !t.Homeward && route.Length - 1 - t.Progress > CampRules.RoadBandTracks) continue;
                    if (route.Length > 0) Tracks.Leave(em, TrackKind.Orc, route[math.clamp((int)t.Progress, 0, route.Length - 1)].Cell, now);
                }
            if (_trackFrom.Count > 64) Forget(_trackFrom);
            if (_trackRoad.Count > 64) Forget(_trackRoad);

            if (now < _nextTrackLook && now > _nextTrackLook - 2.0) return;
            _nextTrackLook = now + 1.0;
            Tracks.Expire(em, now);
            Entity log = Tracks.Ensure(em);
            int day = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Day;
            if (em.GetComponentData<TrackLog>(log).ReportedDay == day) return;
            DynamicBuffer<Track> marks = em.GetBuffer<Track>(log);
            if (marks.Length == 0) return;
            using var vq = em.CreateEntityQuery(ComponentType.ReadOnly<Villager>(), ComponentType.ReadOnly<VillagerBody>(),
                ComponentType.Exclude<Away>(), ComponentType.Exclude<Captive>(), ComponentType.Exclude<Travelling>());
            using var bodies = vq.ToComponentDataArray<VillagerBody>(Allocator.Temp);
            using var people = vq.ToComponentDataArray<Villager>(Allocator.Temp);
            for (int i = 0; i < bodies.Length; i++)
            {
                if (people[i].IsTrader) continue;
                for (int m = marks.Length - 1; m >= 0; m--)
                {
                    Track t = marks[m];
                    if (t.Kind != TrackKind.Orc || math.distance(bodies[i].Position, VillagerBody.Centre(t.Cell)) > CampRules.SeenReach) continue;
                    em.SetComponentData(log, new TrackLog { ReportedDay = day });
                    ColonyLog.Post(em, $"Rastros de orc {Lairs.Direction(banner, VillagerBody.Centre(t.Cell))}.", MessageKind.Danger, t.Cell);
                    return;
                }
            }
        }

        void Forget<T>(Dictionary<Entity, T> map)
        {
            var gone = new List<Entity>();
            foreach (var pair in map) if (!EntityManager.Exists(pair.Key)) gone.Add(pair.Key);
            foreach (Entity e in gone) map.Remove(e);
        }
    }
}
