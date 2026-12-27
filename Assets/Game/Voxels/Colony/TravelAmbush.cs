using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// A emboscada na estrada (H2-3), do lado da viagem: o bando de estrada fica parado de tocaia
    /// no fim da rota; no encontro, os orcs recebem os papéis (metade luta, metade pega carga), o
    /// condutor que não luta foge sem escolta de pé; outro grupo da vila que chega junto entra no
    /// mesmo encontro; quem foi mandado em ajuda volta para casa quando não há mais o que fazer; e
    /// a caravana vizinha anda como grupo da facção Vizinho.
    /// </summary>
    public partial class TravelSystem
    {
        readonly List<Entity> _sides = new List<Entity>();
        EntityQuery _helpers;
        bool _helpersReady;

        /// <summary>Há alguém mandado em ajuda (os que já chegaram são vistos mesmo sem grupo na estrada).</summary>
        bool AnyHelp()
        {
            if (!_helpersReady)
            {
                _helpers = GetEntityQuery(ComponentType.ReadOnly<AmbushHelp>());
                _helpersReady = true;
            }
            return !_helpers.IsEmpty;
        }

        /// <summary>O bando de estrada no fim da rota: fica ali parado, de tocaia (não chega).</summary>
        bool Waits(Entity g, ref TravelGroup t, double now)
        {
            EntityManager em = EntityManager;
            if (t.Homeward || !em.HasComponent<RoadAmbush>(g)) return false;
            RoadAmbush a = em.GetComponentData<RoadAmbush>(g);
            if (a.WaitSince <= 0)
            {
                a.WaitSince = now;
                em.SetComponentData(g, a);
            }
            t.State = TravelState.Stopped;
            return true;
        }

        /// <summary>O bando de estrada volta ao acampamento pela mesma rota (esperou à toa).</summary>
        public void SendHome(Entity g)
        {
            EntityManager em = EntityManager;
            if (!em.Exists(g) || !em.HasComponent<TravelGroup>(g)) return;
            TravelGroup t = em.GetComponentData<TravelGroup>(g);
            if (t.Homeward || t.State == TravelState.Meeting || t.State == TravelState.Planning) return;
            if (em.HasComponent<RoadAmbush>(g)) em.RemoveComponent<RoadAmbush>(g);
            t.Errand = TravelErrand.Return;
            TurnBack(g, ref t, "o acampamento", _config.GetSingleton<VoxelWorldConfig>());
            em.SetComponentData(g, t);
        }

        /// <summary>Tira alguém do grupo (sem desfazê-lo): deixa de viajar com ele.</summary>
        internal void Leave(Entity g, Entity member)
        {
            EntityManager em = EntityManager;
            if (em.Exists(g) && em.HasBuffer<TravelMember>(g))
            {
                DynamicBuffer<TravelMember> members = em.GetBuffer<TravelMember>(g);
                for (int i = members.Length - 1; i >= 0; i--) if (members[i].Member == member) members.RemoveAt(i);
            }
            if (!em.Exists(member)) return;
            if (em.HasComponent<Travelling>(member)) em.RemoveComponent<Travelling>(member);
            if (em.HasComponent<OnJourney>(member) && em.GetComponentData<OnJourney>(member).Group == g) em.RemoveComponent<OnJourney>(member);
            _targets.Remove(member);
            _ordered.Remove(member);
        }

        // ------------------------------------------------------------------ o encontro

        /// <summary>
        /// Um grupo da vila (ou vizinho) que chega a um encontro com orcs em andamento entra nele:
        /// dois grupos de carroça que chegam juntos à tocaia fazem um encontro só.
        /// </summary>
        void JoinMeetings(NativeArray<Entity> groups, double now)
        {
            EntityManager em = EntityManager;
            using NativeArray<Entity> meetings = _meetings.ToEntityArray(Allocator.Temp);
            if (meetings.Length == 0) return;
            foreach (Entity g in groups)
            {
                if (!em.Exists(g)) continue;
                TravelGroup t = em.GetComponentData<TravelGroup>(g);
                if (t.Faction == TravelFaction.Orcs || t.Errand == TravelErrand.Tribute || !OnTheRoad(g, t)) continue; // H3-3: o tributo passa
                int3 lead = Lead(g, t);
                foreach (Entity m in meetings)
                {
                    if (!em.Exists(m)) continue;
                    TravelMeeting meeting = em.GetComponentData<TravelMeeting>(m);
                    if (math.distance((float3)lead, (float3)meeting.Cell) > TravelRules.MeetReach) continue;
                    Ambushes.Sides(em, m, _sides);
                    bool foe = false;
                    foreach (Entity s in _sides) foe |= TravelRules.Enemies(t.Faction, em.GetComponentData<TravelGroup>(s).Faction);
                    if (!foe) continue;
                    bool fled = false; // EXTRA-4: acabou de largar esta luta
                    foreach (Entity s in _sides) fled |= Fled(em, g, s, now);
                    if (fled) continue;
                    if (!em.HasBuffer<TravelMeetingSide>(m)) em.AddBuffer<TravelMeetingSide>(m);
                    em.GetBuffer<TravelMeetingSide>(m).Add(new TravelMeetingSide { Group = g });
                    StartMeeting(g, ref t, m);
                    if (meeting.Ready) ComeOff(g);
                    break;
                }
            }
        }

        /// <summary>O aviso de um encontro novo: emboscada (com pausa), caravana vizinha em apuros perto da vila, ou o de BASE-2.</summary>
        void TellMeeting(Entity ga, in TravelGroup ta, Entity gb, in TravelGroup tb, int3 spot)
        {
            EntityManager em = EntityManager;
            bool ambush = em.HasComponent<RoadAmbush>(ga) || em.HasComponent<RoadAmbush>(gb);
            Entity caravan = em.HasComponent<NeighbourCaravan>(ga) ? ga : em.HasComponent<NeighbourCaravan>(gb) ? gb : Entity.Null;
            if (caravan != Entity.Null)
            {
                if (Ambushes.SettlementDistance(em, VillagerBody.Centre(spot)) > CartRules.NeighbourHelpReach) return;
                Entity town = em.GetComponentData<NeighbourCaravan>(caravan).Town;
                string name = em.Exists(town) && em.HasComponent<Town>(town) ? em.GetComponentData<Town>(town).Name.ToString() : "uma vila vizinha";
                ColonyLog.Attack(em, $"A caravana de {name} está em apuros na estrada!", spot);
                return;
            }
            if (ta.Faction != TravelFaction.Village && tb.Faction != TravelFaction.Village) return;
            if (ambush) ColonyLog.Attack(em, "Emboscada na estrada!", spot);
            else ColonyLog.Attack(em, "Um grupo da vila cruzou com orcs na estrada!", spot);
        }

        /// <summary>
        /// Uma vez por segundo, em cada encontro em andamento: o bando de estrada recebe os papéis
        /// (a metade, arredondando para cima, luta; os outros vão à carroça), e o condutor que não
        /// luta, sem escolta de pé, foge para o assentamento mais perto.
        /// </summary>
        void Ambush(double now)
        {
            EntityManager em = EntityManager;
            using NativeArray<Entity> meetings = _meetings.ToEntityArray(Allocator.Temp);
            foreach (Entity m in meetings)
            {
                if (!em.Exists(m)) continue;
                TravelMeeting meeting = em.GetComponentData<TravelMeeting>(m);
                if (!meeting.Ready) continue;
                Ambushes.Sides(em, m, _sides);
                bool band = false;
                foreach (Entity g in _sides)
                {
                    if (!em.HasComponent<RoadAmbush>(g)) continue;
                    band = true;
                    RoadAmbush a = em.GetComponentData<RoadAmbush>(g);
                    if (a.Met) continue;
                    a.Met = true;
                    em.SetComponentData(g, a);
                    // Metade (para cima) luta, na ordem da fila; os outros vão à carroça.
                    DynamicBuffer<TravelMember> members = em.GetBuffer<TravelMember>(g);
                    int fight = (members.Length + 1) / 2, n = 0;
                    var order = new List<TravelMember>();
                    foreach (TravelMember x in members) order.Add(x);
                    order.Sort((p, q) => p.Slot.CompareTo(q.Slot));
                    foreach (TravelMember x in order)
                    {
                        if (!em.HasComponent<RoadBand>(x.Member)) continue;
                        RoadBand b = em.GetComponentData<RoadBand>(x.Member);
                        b.Role = n++ < fight ? RoadBandRole.Fight : RoadBandRole.Loot;
                        b.Work = 0f;
                        em.SetComponentData(x.Member, b);
                    }
                }
                if (!band) continue;
                foreach (Entity g in new List<Entity>(_sides)) Flee(g, meeting.Cell);
            }
        }

        /// <summary>O condutor que não luta (ofício de combate ou Coragem 50), sem escolta de pé: foge, em viagem, para o assentamento mais perto.</summary>
        void Flee(Entity g, int3 spot) => Flee(g, spot, always: false);

        /// <summary>O dragão atacou a carroça: o condutor foge mesmo se luta; com escolta de pé, ela segue com a carroça.</summary>
        public void DriverRuns(Entity g, int3 spot) => Flee(g, spot, always: true);

        void Flee(Entity g, int3 spot, bool always)
        {
            EntityManager em = EntityManager;
            if (!em.Exists(g) || !em.HasComponent<TravelCart>(g)) return;
            TravelCart tc = em.GetComponentData<TravelCart>(g);
            Entity driver = tc.Driver;
            // No encontro os corpos estão no chão; na estrada (o dragão), todos ainda viajam.
            bool Up(Entity e) => Travel.Standing(em, e) || (always && em.Exists(e) && em.HasComponent<Travelling>(e) && !em.HasComponent<KnockedOut>(e));
            if (driver == Entity.Null || !Up(driver) || !em.HasComponent<Villager>(driver) || (!always && Defense.FacesThreat(em, driver))) return;
            bool member = false, escort = false;
            foreach (TravelMember x in em.GetBuffer<TravelMember>(g))
            {
                if (x.Member == driver) { member = true; continue; }
                if (Up(x.Member) && em.HasComponent<Villager>(x.Member) && Professions.Fights(em.GetComponentData<Villager>(x.Member).Profession)) escort = true;
            }
            if (!member || escort) return;
            Leave(g, driver);
            tc.Driver = Entity.Null;
            em.SetComponentData(g, tc);
            int3 home = Ambushes.NearestSettlement(em, em.GetComponentData<VillagerBody>(driver).Position, out string name);
            if (Travel.Send(em, new List<Entity> { driver }, home, TravelFaction.Village, name, TravelErrand.None, out Entity runs, out _)) Travel.ByGame(em, runs, home: true);
            ColonyLog.Post(em, $"{em.GetComponentData<Villager>(driver).Name} largou a carroça e fugiu para {name}.", MessageKind.Danger, spot, driver);
        }

        // ------------------------------------------------------------------ quem foi mandado em ajuda

        /// <summary>
        /// Quem foi mandado em ajuda e já chegou: fica enquanto há orc no lugar ou caído por socorrer
        /// (no máximo CartRules.HelpWait); depois volta para o assentamento de onde é.
        /// </summary>
        void Helpers(double now)
        {
            EntityManager em = EntityManager;
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<AmbushHelp>(), ComponentType.ReadOnly<VillagerBody>());
            if (q.IsEmpty) return;
            using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
            var home = new Dictionary<int3, List<Entity>>();
            foreach (Entity v in all)
            {
                if (em.HasComponent<OnJourney>(v)) continue; // ainda a caminho
                AmbushHelp h = em.GetComponentData<AmbushHelp>(v);
                if (h.Since <= 0)
                {
                    h.Since = now;
                    em.SetComponentData(v, h);
                }
                if (em.HasComponent<KnockedOut>(v) || em.HasComponent<Captive>(v)) continue;
                float3 at = VillagerBody.Centre(h.Spot);
                if (OrcNear(at)) continue;
                if (now - h.Since < CartRules.HelpWait && FallenNear(at)) continue;
                em.RemoveComponent<AmbushHelp>(v);
                int3 to = Ambushes.NearestSettlement(em, em.GetComponentData<VillagerBody>(v).Position, out _);
                if (!home.TryGetValue(to, out List<Entity> list)) home[to] = list = new List<Entity>();
                list.Add(v);
            }
            foreach (var pair in home)
            {
                int3 near = Ambushes.NearestSettlement(em, VillagerBody.Centre(pair.Key), out string name);
                if (Travel.Send(em, pair.Value, near, TravelFaction.Village, name, TravelErrand.None, out Entity back, out _)) Travel.ByGame(em, back, home: true);
            }
        }

        bool OrcNear(float3 at)
        {
            EntityManager em = EntityManager;
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Raider>(), ComponentType.Exclude<Travelling>());
            using var orcs = q.ToComponentDataArray<Raider>(Allocator.Temp);
            foreach (Raider r in orcs) if (r.Health > 0f && math.distance(r.Position, at) <= TravelRules.QuietReach) return true;
            return false;
        }

        bool FallenNear(float3 at)
        {
            EntityManager em = EntityManager;
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<KnockedOut>(), ComponentType.ReadOnly<VillagerBody>());
            using var bodies = q.ToComponentDataArray<VillagerBody>(Allocator.Temp);
            foreach (VillagerBody b in bodies) if (math.distance(b.Position, at) <= TravelRules.QuietReach) return true;
            return false;
        }

        // ------------------------------------------------------------------ a caravana vizinha

        /// <summary>
        /// A caravana de uma vila vizinha sai pela rota de carroça entre as duas vilas (a nossa ponta
        /// primeiro, como a entrega a abriu): o mercador e os guardas, personagens da facção Vizinho,
        /// já na estrada. Null quando não há rota.
        /// </summary>
        internal Entity SendCaravan(Entity town, IReadOnlyList<Entity> members, Item goods)
        {
            EntityManager em = EntityManager;
            if (!em.HasBuffer<OutpostRoad>(town) || members.Count == 0 || _config.IsEmpty) return Entity.Null;
            LoadAnchors(); // antes de tomar os buffers (pode criar a entidade das âncoras)
            DynamicBuffer<OutpostRoad> road = em.GetBuffer<OutpostRoad>(town, true);
            if (road.Length < 2) return Entity.Null;
            var cells = new NativeArray<TravelStep>(road.Length, Allocator.Temp);
            for (int i = 0; i < road.Length; i++) cells[i] = new TravelStep { Cell = road[road.Length - 1 - i].Cell };
            Entity g = em.CreateEntity(typeof(TravelGroup), typeof(TravelStep), typeof(TravelMember));
            em.SetName(g, "TravelGroup");
            em.GetBuffer<TravelStep>(g).AddRange(cells);
            cells.Dispose();
            DynamicBuffer<TravelStep> route = em.GetBuffer<TravelStep>(g);
            var t = new TravelGroup
            {
                From = route[0].Cell, To = route[route.Length - 1].Cell, State = TravelState.Going, Faction = TravelFaction.Neighbour,
                Errand = TravelErrand.Visit, Entry = -1, Destination = Travel.Label("a vila"), Speed = VillagerRules.WalkSpeed,
            };
            t.Arrive = ArriveIndex(route, t, _config.GetSingleton<VoxelWorldConfig>(), g);
            em.SetComponentData(g, t);
            em.AddComponentData(g, new NeighbourCaravan { Town = town, Goods = goods, Stacks = CartRules.CaravanStacks });
            for (int i = 0; i < members.Count; i++)
            {
                em.GetBuffer<TravelMember>(g).Add(new TravelMember { Member = members[i], Slot = i, Stage = TravelStage.OnRoad });
                em.AddComponentData(members[i], new OnJourney { Group = g });
                em.AddComponentData(members[i], new Travelling { Group = g, Slot = i });
            }
            Place(g, t);
            return g;
        }

        /// <summary>A caravana vizinha chegou à área da vila: a visita acontece como hoje (o comerciante entra a pé ali).</summary>
        bool CaravanArrives(Entity g, int3 cell)
        {
            EntityManager em = EntityManager;
            if (!em.HasComponent<NeighbourCaravan>(g)) return false;
            NeighbourCaravans.Arrived(em, g, cell);
            return true;
        }

        /// <summary>Uma caravana vizinha voltando do save: o grupo, na estrada, no mesmo ponto.</summary>
        internal Entity RestoreCaravan(Entity town, IReadOnlyList<Entity> members, List<int3> route, float progress, NeighbourCaravan data)
        {
            EntityManager em = EntityManager;
            if (route == null || route.Count < 2 || members.Count == 0) return Entity.Null;
            Entity g = em.CreateEntity(typeof(TravelGroup), typeof(TravelStep), typeof(TravelMember));
            em.SetName(g, "TravelGroup");
            foreach (int3 c in route) em.GetBuffer<TravelStep>(g).Add(new TravelStep { Cell = c });
            var t = new TravelGroup
            {
                From = route[0], To = route[route.Count - 1], State = TravelState.Going, Faction = TravelFaction.Neighbour,
                Errand = TravelErrand.Visit, Entry = -1, Destination = Travel.Label("a vila"), Speed = VillagerRules.WalkSpeed,
                Progress = progress, Board = (int)progress,
            };
            if (!_config.IsEmpty)
            {
                LoadAnchors();
                t.Arrive = ArriveIndex(em.GetBuffer<TravelStep>(g), t, _config.GetSingleton<VoxelWorldConfig>(), g);
            }
            else t.Arrive = route.Count - 1;
            em.SetComponentData(g, t);
            data.Town = town;
            em.AddComponentData(g, data);
            for (int i = 0; i < members.Count; i++)
            {
                em.GetBuffer<TravelMember>(g).Add(new TravelMember { Member = members[i], Slot = i, Stage = TravelStage.OnRoad });
                em.AddComponentData(members[i], new OnJourney { Group = g });
                em.AddComponentData(members[i], new Travelling { Group = g, Slot = i });
            }
            return g;
        }
    }
}
