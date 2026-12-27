using System;
using System.Collections.Generic;
using Hearth.Voxels;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// Num grupo dos outros (bando, patrulha, caravana, enviado, clã): onde e quando alguém do jogador o viu
    /// pela última vez (EXTRA-4, regra de H3-5). O mapa mostra este lugar, nunca onde ele está sem ninguém
    /// ver, e por MapRules.OtherFade. Na colônia: o bando a pé, que já não é grupo de viagem.
    /// </summary>
    public struct MapSeen : IComponentData
    {
        public int3 Cell;
        public double At;
        public int People;

        [Serializable]
        public sealed class Save
        {
            public bool has;
            public GameSave.V3 cell;
            public double at;
            public int people;
        }

        public static Save Capture(EntityManager em, Entity e)
        {
            var dto = new Save();
            if (!em.HasComponent<MapSeen>(e)) return dto;
            MapSeen s = em.GetComponentData<MapSeen>(e);
            dto.has = true;
            dto.cell = new GameSave.V3(s.Cell);
            dto.at = s.At;
            dto.people = s.People;
            return dto;
        }

        public static void Restore(EntityManager em, Entity e, Save dto)
        {
            if (dto == null || !dto.has || e == Entity.Null) return;
            Set(em, e, new MapSeen { Cell = dto.cell.I, At = dto.at, People = dto.people });
        }

        public static void Set(EntityManager em, Entity e, MapSeen seen)
        {
            if (em.HasComponent<MapSeen>(e)) em.SetComponentData(e, seen);
            else em.AddComponentData(e, seen);
        }

        /// <summary>Ainda vale no mapa.</summary>
        public bool Fresh(double now) => now - At <= MapRules.OtherFade;
    }

    /// <summary>
    /// Quem os nossos veem (EXTRA-4), uma vez por segundo de jogo: cada morador acordado e de pé vê a até
    /// MapRules.SightReach; de vigia no posto, a até OutpostRules.LookoutReach. Olha os grupos dos outros na
    /// estrada, a patrulha, os orcs a pé fora do acampamento e os rastros.
    /// </summary>
    [UpdateInGroup(typeof(VoxelWorldSystemGroup))]
    [UpdateAfter(typeof(TravelSystem))]
    [UpdateBefore(typeof(VoxelEditSystem))]
    public partial class MapSightSystem : SystemBase
    {
        double _next = double.MinValue;
        int _track;
        EntityQuery _eyes, _groups, _loose;
        readonly List<(float3 At, float Reach)> _seers = new List<(float3, float)>();

        /// <summary>Rastros olhados de cada vez.</summary>
        const int TracksPerLook = 64;

        protected override void OnCreate()
        {
            _eyes = GetEntityQuery(ComponentType.ReadOnly<Villager>(), ComponentType.ReadOnly<VillagerBody>(),
                ComponentType.Exclude<NeighbourFolk>(), ComponentType.Exclude<Captive>(), ComponentType.Exclude<KnockedOut>());
            _groups = GetEntityQuery(ComponentType.ReadOnly<TravelGroup>(), ComponentType.ReadOnly<TravelStep>());
            _loose = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Raider>() },
                None = new[] { ComponentType.ReadOnly<Travelling>(), ComponentType.ReadOnly<OnJourney>(), ComponentType.ReadOnly<AtCamp>(), ComponentType.ReadOnly<OrcPatrol>(),
                    ComponentType.ReadOnly<OrcGarrison>(), ComponentType.ReadOnly<NeighbourSoldier>() },
            });
            RequireForUpdate<WorldTime>();
        }

        protected override void OnUpdate()
        {
            EntityManager em = EntityManager;
            Entity colony = Hearth.Voxels.Construction.Colony.Ensure(em);
            double now = em.GetComponentData<WorldTime>(colony).Seconds;
            if (now < _next && now >= _next - 2.0) return;
            _next = now + 1.0;
            bool patrol = OrcPatrols.Party(em, out Entity party, out _);
            if (_groups.IsEmpty && _loose.IsEmpty && !patrol && !em.HasComponent<MapSeen>(colony)) return;

            _seers.Clear();
            using (var people = _eyes.ToEntityArray(Allocator.Temp))
                foreach (Entity v in people)
                {
                    VillagerBody body = em.GetComponentData<VillagerBody>(v);
                    if (body.Sleeping || em.GetComponentData<Villager>(v).IsTrader) continue;
                    _seers.Add((body.Position, Lookouts.OnWatch(em, v, out _) ? OutpostRules.LookoutReach : MapRules.SightReach));
                }

            using (var groups = _groups.ToEntityArray(Allocator.Temp))
                foreach (Entity g in groups)
                {
                    TravelGroup t = em.GetComponentData<TravelGroup>(g);
                    if (t.Faction == TravelFaction.Village || t.State == TravelState.Planning) continue;
                    int3 at = MapPins.CellOf(em, g, t);
                    if (Sees(VillagerBody.Centre(at))) MapSeen.Set(em, g, new MapSeen { Cell = at, At = now, People = em.GetBuffer<TravelMember>(g, true).Length });
                }

            if (patrol)
            {
                List<Entity> orcs = OrcPatrols.Members(em);
                if (orcs.Count == 0) { if (em.HasComponent<MapSeen>(party)) em.RemoveComponent<MapSeen>(party); }
                else
                    foreach (Entity o in orcs)
                    {
                        float3 at = em.GetComponentData<Raider>(o).Position;
                        if (!Sees(at)) continue;
                        MapSeen.Set(em, party, new MapSeen { Cell = (int3)math.floor(at + new float3(0f, 0.01f, 0f)), At = now, People = orcs.Count });
                        break;
                    }
            }
            Loose(colony, now);
            SeeTracks();
        }

        bool Sees(float3 at)
        {
            foreach ((float3 from, float reach) in _seers) if (math.distancesq(from.xz, at.xz) <= reach * reach) return true;
            return false;
        }

        /// <summary>O bando a pé (atacando a vila ou um posto, ou fugindo): o primeiro visto, e quantos andam com ele.</summary>
        void Loose(Entity colony, double now)
        {
            EntityManager em = EntityManager;
            using var orcs = _loose.ToComponentDataArray<Raider>(Allocator.Temp);
            int alive = 0;
            foreach (Raider r in orcs) if (r.Health > 0f) alive++;
            if (alive == 0)
            {
                if (em.HasComponent<MapSeen>(colony)) em.RemoveComponent<MapSeen>(colony);
                return;
            }
            foreach (Raider r in orcs)
            {
                if (r.Health <= 0f || !Sees(r.Position)) continue;
                int with = 0;
                foreach (Raider o in orcs) if (o.Health > 0f && math.distance(o.Position.xz, r.Position.xz) <= TravelRules.QuietReach) with++;
                MapSeen.Set(em, colony, new MapSeen { Cell = r.Feet, At = now, People = with });
                return;
            }
        }

        void SeeTracks()
        {
            EntityManager em = EntityManager;
            DynamicBuffer<Track> tracks = em.GetBuffer<Track>(Tracks.Ensure(em));
            for (int k = 0; k < math.min(TracksPerLook, tracks.Length); k++)
            {
                _track = (_track + 1) % tracks.Length;
                Track t = tracks[_track];
                if (t.Seen) continue;
                float3 at = VillagerBody.Centre(t.Cell);
                foreach ((float3 from, float _) in _seers)
                {
                    if (math.distancesq(from, at) > CampRules.SeenReach * CampRules.SeenReach) continue;
                    t.Seen = true;
                    tracks[_track] = t;
                    break;
                }
            }
        }
    }
}
