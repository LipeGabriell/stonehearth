using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Um guarda de uma vila aliada mandado em ajuda (H3-2): morto, a vila perde 1 de população e −0,05 de relação.</summary>
    public struct AllyGuard : IComponentData
    {
        public Entity Town;
    }

    /// <summary>
    /// O pedido de ajuda a uma vila aliada por um aviso de ataque (H3-2): a rota da vila dela ao
    /// assentamento atacado é planejada em segundo plano; os guardas saem quando ela fica pronta.
    /// </summary>
    public struct AllyCall : IComponentData
    {
        public Entity Town;
        public int3 Target;
        public bool Sent;
    }

    /// <summary>
    /// A diplomacia com as vilas vizinhas (H3-2), a cada quadro: os moradores à vista, os enviados
    /// que saem, a conta do dia de cada vila (terra, ataque de orcs, bando de guerra), as rixas, os
    /// ataques de orcs a vizinhos e a ajuda dos aliados.
    /// </summary>
    [UpdateInGroup(typeof(VoxelWorldSystemGroup))]
    [UpdateAfter(typeof(TownSystem))]
    public partial class DiplomacySystem : SystemBase
    {
        EntityQuery _towns;
        double _folkAt;
        readonly List<Entity> _scratch = new List<Entity>();
        readonly List<int3> _route = new List<int3>();

        protected override void OnCreate()
        {
            _towns = GetEntityQuery(typeof(Town));
            RequireForUpdate<ColonyBanner>();
            RequireForUpdate<VoxelWorldConfig>();
        }

        protected override void OnUpdate()
        {
            EntityManager em = EntityManager;
            Entity colony = Colony.Ensure(em);
            if (em.HasComponent<ColonyDefeat>(colony)) return;
            WorldTime time = em.GetComponentData<WorldTime>(colony);
            double now = time.Seconds;
            if (_towns.IsEmpty) return;
            TravelSystem travel = World.GetExistingSystemManaged<TravelSystem>();
            RaidSystem raids = World.GetExistingSystemManaged<RaidSystem>();
            Difficulty difficulty = Defense.Rules(em).Difficulty;
            using NativeArray<Entity> towns = _towns.ToEntityArray(Allocator.Temp);

            // Os moradores à vista: olhados a cada 2 s (não a cada quadro).
            if (now >= _folkAt || now < _folkAt - DiplomacyRules.FolkCheckSeconds * 2)
            {
                _folkAt = now + DiplomacyRules.FolkCheckSeconds;
                TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
                var reader = VoxelReader.Create(em);
                foreach (Entity e in towns)
                {
                    Town t = em.GetComponentData<Town>(e);
                    int3 gate = new int3(t.Location.x, TerrainGenerator.Column(t.Location.x, t.Location.y, ctx).Surface + 1, t.Location.y);
                    TownFolk.Keep(em, e, reader.IsLoaded(gate), ctx, _scratch);
                }
            }

            bool newDay = false;
            var known = new List<Entity>();
            foreach (Entity e in towns)
            {
                Town t = em.GetComponentData<Town>(e);
                if (!t.Known) continue;
                known.Add(e);
                TownDiplomacy d = Diplomacy.Of(em, e);
                if (d.Enemy || d.Destroyed) d.EnvoyPending = EnvoyKind.None;
                if (d.CollectorPending && (d.Enemy || d.Destroyed || d.Complaint != ComplaintState.Share))
                {
                    d.CollectorPending = false; // a divisão acabou antes de ele sair
                    Diplomacy.Set(em, e, d);
                }
                Envoys.Dispatch(em, e, travel, _route);
                d = Diplomacy.Of(em, e);
                if (d.Day == time.Day) continue;
                bool first = d.Day == 0;
                d.Day = time.Day;
                // A aliança cai junto com o tratado (CheckTreaty desfaz o tratado; H3-2).
                if (!t.Treaty) { d.Alliance = false; d.TreatySince = 0; }
                Diplomacy.Set(em, e, d);
                newDay = true;
                if (first) continue; // o primeiro dia só marca a conta
                Land.Daily(em, e, now, difficulty);
                TownRaids.Daily(em, e, now);
                War.Daily(em, e, now, difficulty);
            }
            if (newDay) Feuds.Daily(em, now, known);
            TownRaids.Update(em, raids, now);
            War.Update(em, travel, raids, now, _route);
            Allies(em, travel, now, towns);
        }

        /// <summary>
        /// Aviso de ataque à vila: cada vila aliada a até 400 blocos manda seus guardas menos um (no
        /// mínimo 1) em viagem; lutam ao chegar e voltam quando não há mais ataque.
        /// </summary>
        void Allies(EntityManager em, TravelSystem travel, double now, NativeArray<Entity> towns)
        {
            Entity colony = Colony.Ensure(em);
            bool warned = em.HasComponent<RaidWarning>(colony);
            int3 banner = em.GetComponentData<ColonyBanner>(colony).Cell;
            using (var q = em.CreateEntityQuery(typeof(AllyCall)))
            using (var calls = q.ToEntityArray(Allocator.Temp))
            {
                if (warned && calls.Length == 0)
                {
                    foreach (Entity e in towns)
                    {
                        TownDiplomacy d = Diplomacy.Of(em, e);
                        Town t = em.GetComponentData<Town>(e);
                        if (!t.Known || !d.Alliance || d.Enemy || d.Destroyed || now < d.RuinUntil) continue;
                        if (math.distance((float2)t.Location, (float2)banner.xz) > DiplomacyRules.AllianceHelpReach) continue;
                        Entity call = em.CreateEntity(typeof(AllyCall));
                        em.SetName(call, "AllyCall");
                        em.SetComponentData(call, new AllyCall { Town = e, Target = banner });
                    }
                }
                foreach (Entity call in calls)
                {
                    AllyCall c = em.GetComponentData<AllyCall>(call);
                    if (!em.Exists(c.Town) || !em.HasComponent<Town>(c.Town)) { em.DestroyEntity(call); continue; }
                    if (!c.Sent)
                    {
                        if (travel == null) continue;
                        Town t = em.GetComponentData<Town>(c.Town);
                        RouteAnswer answer = travel.RouteLater(call, Trade.TownGate(em, t), c.Target, _route);
                        if (answer == RouteAnswer.Waiting) continue;
                        c.Sent = true;
                        em.SetComponentData(call, c);
                        if (answer == RouteAnswer.Found) SendGuards(em, travel, c.Town, _route);
                        continue;
                    }
                    if (warned || Defense.RaidersAround(em)) continue;
                    // Acabou o ataque: os guardas aliados voltam para casa.
                    var back = new List<Entity>();
                    using (var gq = em.CreateEntityQuery(typeof(AllyGuard)))
                    using (var guards = gq.ToEntityArray(Allocator.Temp))
                        foreach (Entity g in guards)
                            if (em.GetComponentData<AllyGuard>(g).Town == c.Town && !em.HasComponent<OnJourney>(g)) back.Add(g);
                    bool onRoad = false;
                    using (var gq = em.CreateEntityQuery(typeof(AllyGuard), typeof(OnJourney)))
                    using (var guards = gq.ToEntityArray(Allocator.Temp))
                        foreach (Entity g in guards)
                            if (em.GetComponentData<AllyGuard>(g).Town == c.Town && em.GetComponentData<TravelGroup>(em.GetComponentData<OnJourney>(g).Group).Errand == TravelErrand.Ally) onRoad = true;
                    if (onRoad) continue; // ainda chegando
                    if (back.Count > 0 && travel != null && travel.SendNeighboursHome(back, Trade.TownGate(em, em.GetComponentData<Town>(c.Town)), c.Town) == Entity.Null)
                        foreach (Entity g in back) em.DestroyEntity(g);
                    em.DestroyEntity(call);
                }
            }
        }

        static void SendGuards(EntityManager em, TravelSystem travel, Entity town, List<int3> route)
        {
            Residents.Ensure(em, town);
            Town t = em.GetComponentData<Town>(town);
            int want = math.max(1, NeighbourCaravans.Guards(t.Population) - 1);
            var members = new List<Entity>();
            DynamicBuffer<TownResident> list = em.GetBuffer<TownResident>(town);
            var picks = new List<int>();
            for (int i = 0; i < list.Length && picks.Count < want; i++)
                if (list[i].Role == ResidentRole.Guard && !list[i].Gone && !TownFolk.Away(em, town, i)) picks.Add(i);
            foreach (int i in picks)
            {
                TownResident r = em.GetBuffer<TownResident>(town)[i];
                Entity v = NeighbourCaravans.Spawn(em, town, r.Name.ToString(), route[0], Profession.Guard, r.Look, true, i + 1);
                em.AddComponentData(v, new AllyGuard { Town = town });
                members.Add(v);
            }
            if (members.Count == 0) return;
            // Os figurantes deles somem da vila (estão na estrada agora).
            TownFolk.Of(em, town, new List<Entity>());
            Entity g = travel.SendFromAfar(members, route, TravelFaction.Neighbour, TravelErrand.Ally, "a vila");
            if (g == Entity.Null) { foreach (Entity v in members) em.DestroyEntity(v); return; }
            ColonyLog.Post(em, $"{t.Name} mandou {members.Count} {(members.Count == 1 ? "guarda" : "guardas")} em ajuda.", MessageKind.Goal);
        }
    }
}
