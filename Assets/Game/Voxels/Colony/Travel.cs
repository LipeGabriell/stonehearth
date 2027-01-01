using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>What a travelling group is doing on the road.</summary>
    public enum TravelState : byte { Going, Stopped, Meeting, Arrived, Planning }

    /// <summary>A resposta de uma rota pedida em segundo plano (TravelSystem.RouteLater).</summary>
    public enum RouteAnswer : byte { Waiting, Found, None }

    /// <summary>Whose group it is: the village's, the orcs', a neighbour's.</summary>
    public enum TravelFaction : byte { Village, Orcs, Neighbour }

    /// <summary>What the group goes to do there: the village's fighters go to attack the orc camp
    /// (Assault, H1-3) and come home from it (Home); an orc band goes to raid the village (Raid)
    /// and its orcs come home to the camp (Return); a cart takes a delivery to a neighbour (Deliver)
    /// and a works crew goes to build a ramp, bridge or road (Works), H2-2; an expedition goes out to
    /// explore and comes back (Expedition, H2-6). H2-3: o bando de estrada
    /// vai ficar de tocaia num trecho (Ambush), lutadores vão em ajuda a um encontro (Help), e a
    /// caravana de uma vila vizinha vem visitar (Visit).
    /// H3-2: o enviado vizinho vem ao estandarte (Envoy), o emissário do jogador leva uma proposta (Embassy),
    /// os guardas aliados vêm ajudar (Ally), o socorro do jogador vai a uma vila vizinha (Rescue) e o bando
    /// de guerra de uma vila inimiga ataca (WarBand).</summary>
    public enum TravelErrand : byte { None, Assault, Raid, Return, Home, Deliver, Works, Expedition, Ambush, Help, Visit, Envoy, Embassy, Ally, Rescue, WarBand, Tribute,
        /// <summary>H4-7: o clã orc que migra de uma borda para o lugar do novo acampamento.</summary>
        Migration,
        /// <summary>EXTRA-8: o Engenheiro que vai consertar uma carroça quebrada na estrada.</summary>
        Mend,
        /// <summary>EXTRA-8: outra carroça que busca a carga de uma quebrada, ou traz para casa a que ficou na estrada.</summary>
        Salvage }

    /// <summary>Where a member is: walking (in the world) to where the group joins the road, on
    /// the road (no body in the world), or walking on its own again (arrived, or at a meeting).</summary>
    public enum TravelStage : byte { ToStart, OnRoad, Afoot }

    /// <summary>
    /// On the road between two live areas (BASE-2): not in the loaded world, no anchor of its own,
    /// its place worked out from the group's route. Needs still run.
    /// </summary>
    public struct Travelling : IComponentData
    {
        public Entity Group;
        /// <summary>Place in the line: a member is this many blocks behind the group's progress.</summary>
        public int Slot;
    }

    /// <summary>One of a travelling group's members, for the whole journey (on the road or not).</summary>
    public struct OnJourney : IComponentData
    {
        public Entity Group;
    }

    /// <summary>A group travelling between live areas, along its route (<see cref="TravelStep"/>).</summary>
    public struct TravelGroup : IComponentData
    {
        public int3 From, To;
        /// <summary>Blocks walked along the route (an index into it).</summary>
        public float Progress;
        /// <summary>Blocks a second: the slowest member's.</summary>
        public float Speed;
        public TravelState State;
        public TravelFaction Faction;
        public TravelErrand Errand;
        /// <summary>Route index where the members join the road (leaving their area, after a
        /// live area on the way, after a meeting).</summary>
        public int Board;
        /// <summary>First route index inside the destination's live area.</summary>
        public int Arrive;
        /// <summary>Route index where the group came into a live area on the way (-1: none).</summary>
        public int Entry;
        /// <summary>When the road was found cut (for turning back).</summary>
        public double Since;
        /// <summary>Stopped to eat until then.</summary>
        public double MealUntil;
        /// <summary>The meeting on the road it is in (its anchor's owner), or Null.</summary>
        public Entity Meeting;
        [MarshalAs(UnmanagedType.U1)] public bool Asleep;
        [MarshalAs(UnmanagedType.U1)] public bool Blocked;
        /// <summary>On the way back (the errand is settled, or the trip was given up).</summary>
        [MarshalAs(UnmanagedType.U1)] public bool Homeward;
        /// <summary>Called back by the player: turns round as soon as everyone is on the road.</summary>
        [MarshalAs(UnmanagedType.U1)] public bool Recalled;
        /// <summary>Members walking back to the road at Board (past an area, after a meeting): from
        /// there once all are on it.</summary>
        [MarshalAs(UnmanagedType.U1)] public bool Rejoin;
        /// <summary>Putting up the ladder of the step ahead (route index Progress to the next).</summary>
        [MarshalAs(UnmanagedType.U1)] public bool Building;
        /// <summary>Stopped because the wood for a ladder ran out (Blocked too).</summary>
        [MarshalAs(UnmanagedType.U1)] public bool NoWood;
        /// <summary>Ladder cells of the step ahead gone through (put up or found standing), and new blocks put up.</summary>
        public int Placed, Laid;
        /// <summary>Blocos de escada já pagos pela última tora e ainda não postos: valem mesmo que a rota mude no meio.</summary>
        public int Paid;
        /// <summary>Seconds of work towards the next ladder block.</summary>
        public float Work;
        /// <summary>A new road being looked for (the old one was cut): the group waits for it.</summary>
        [MarshalAs(UnmanagedType.U1)] public bool Replanning;
        public FixedString32Bytes Destination;
    }

    /// <summary>A travelling group's route, cell by cell (4-connected, like a cart's).</summary>
    [InternalBufferCapacity(0)]
    public struct TravelStep : IBufferElementData
    {
        public int3 Cell;
    }

    [InternalBufferCapacity(5)]
    public struct TravelMember : IBufferElementData
    {
        public Entity Member;
        public int Slot;
        public TravelStage Stage;
        /// <summary>Antes de partir: desde quando algo o impede de ir (TravelPacks.HeldBy; 0: nada).</summary>
        public double HeldSince;
    }

    /// <summary>Voxels edited since the last look (filled by VoxelEditSystem): routes over them are checked again.</summary>
    [InternalBufferCapacity(0)]
    public struct TravelRoadEdit : IBufferElementData
    {
        public int3 Cell;
    }

    /// <summary>Two enemy groups that crossed on the road: the encounter anchor's owner.</summary>
    public struct TravelMeeting : IComponentData
    {
        public int3 Cell;
        public Entity A, B;
        /// <summary>Since when no enemy has stood near (0: someone has).</summary>
        public double QuietSince;
        /// <summary>The ground is loaded and the members are in the world.</summary>
        [MarshalAs(UnmanagedType.U1)] public bool Ready;
    }

    /// <summary>The numbers of travel on the road (BASE-2).</summary>
    public static class TravelRules
    {
        /// <summary>Two enemy groups this close (blocks) on the road meet.</summary>
        public const float MeetReach = 10f;
        /// <summary>A meeting ends once no enemy has stood this near its spot (blocks)...</summary>
        public const float QuietReach = 20f;
        /// <summary>...for this long (seconds).</summary>
        public const float QuietSeconds = 10f;
        /// <summary>Blocks round the midpoint searched for ground to meet on (not water, not a cliff).</summary>
        public const int MeetSearch = 8;
        /// <summary>Meetings, cut roads and needs are looked at this often (seconds).</summary>
        public const float CheckEvery = 1f;
        /// <summary>A road cut with no way round: the group turns back after this long stopped.</summary>
        public const double BlockedPatience = WorldTime.DayLength / 2.0;
        /// <summary>A meal on the road stops the group this long (the eat task's 4 seconds).</summary>
        public const float MealSeconds = 4f;
        /// <summary>A member this near (blocks, across) the cell where the group joins the road joins it.</summary>
        public const float BoardReach = 1.5f;
        /// <summary>A member walking to the road is told again this often if they wander off (seconds).</summary>
        public const float ReorderSeconds = 5f;
        /// <summary>Quem não acha caminho até onde entra na estrada vai por ela aos pedaços: tantos passos da
        /// rota de cada vez, a metade a cada nova falha, até o menor; depois disso não há saída.</summary>
        public const int BoardHop = 48, ShortestHop = 6;
        /// <summary>Sem saída já na estrada: tenta tudo de novo a cada tantos segundos.</summary>
        public const double BoardAgainSeconds = 60.0;
        /// <summary>O mesmo "não partiu" volta ao diário só depois de tanto (duas horas do jogo): quem tenta de
        /// novo sozinho não enche o diário, e o jogador que manda outra vez mais tarde ainda tem resposta.</summary>
        public const double TellAgain = WorldTime.DayLength / 12.0;
        /// <summary>Waking on the road, as in bed (DoSleep): rested at this, or by day past WakeByDay.</summary>
        public const float WakeFull = 0.99f, WakeByDay = 0.65f;

        /// <summary>Ladder blocks one log makes (a ladder's logs are rounded up).</summary>
        public const int LadderBlocksPerLog = 4;
        /// <summary>Seconds of work a ladder block takes, shared among the members on their feet.</summary>
        public const float LadderSecondsPerBlock = 4f;
        /// <summary>In the search, a new ladder block weighs as this many steps of walking. Weighing it
        /// above any detour (the fewest blocks always) makes the search walk every cell within reach
        /// before it tries a ladder, and it runs out of room on open land: see the report of 18/12.</summary>
        public const int LadderBlockWeight = 10;
        /// <summary>A route with ladders may be at most this many times the straight distance.</summary>
        public const int LadderDetour = 3;
        /// <summary>Logs lying or stored this near (blocks, across) a ladder being put up are used first.</summary>
        public const int SiteReach = 4;
        /// <summary>Cells a search on foot may expand (the orcs' climbing keeps the usual 60 000). Measured
        /// 19/12 on 32 lines of 300 blocks: 60 000 found 5 (every other failed on this budget, none
        /// on the ground's reading), 600 000 found all 32, in 0.1 to 1 s on the Natural relief.</summary>
        public const int WalkSearchBudget = 600000;
        /// <summary>Quem vai até onde der (o bando orc): trechos tentados antes da busca inteira.</summary>
        public const int NearLegTries = 4;
        /// <summary>Cells one route of the cart's planner holds (a walk in two levels has no such limit).</summary>
        public const int OneRouteCells = CartRouteJob.MaxRoute;
        /// <summary>A route this long or shorter (blocks, straight) is one search; longer ones go in two levels (WalkPlanJob).</summary>
        public const float DirectBlocks = 384f;
        /// <summary>About how far each leg of a long route reaches (blocks): from one coarse cell to another this far along.</summary>
        public const int SegmentBlocks = 256;
        /// <summary>Steps a leg may take past LadderDetour times its distance (short legs bend round more).</summary>
        public const int LegSlack = 16;
        /// <summary>On the coarse route, a rise between neighbouring map cells past this (blocks) is weighed as a wall.</summary>
        public const int CoarseWall = 4;
        /// <summary>The highest wall a ladder is planned up (blocks): a bound on the search, not a rule of play.</summary>
        public const int MostLadder = 32;

        /// <summary>Logs a ladder of so many new blocks takes.</summary>
        public static int LogsFor(int blocks) => (blocks + LadderBlocksPerLog - 1) / LadderBlocksPerLog;

        /// <summary>A member's walking speed: an orc's, or a villager's.</summary>
        public static float SpeedOf(EntityManager em, Entity e) => em.HasComponent<Raider>(e) ? Combat.RaiderSpeed : VillagerRules.WalkSpeed;

        /// <summary>Do these sides fight when they cross?</summary>
        public static bool Enemies(TravelFaction a, TravelFaction b) => (a == TravelFaction.Orcs) != (b == TravelFaction.Orcs);

        /// <summary>Errands to the orc camp: the group turns back if the camp is gone on the way.</summary>
        public static bool ToTheCamp(TravelErrand e) => e is TravelErrand.Assault or TravelErrand.Tribute;

        /// <summary>Do these two groups fight when they cross? H3-3: the orcs let the tribute's cart by.</summary>
        public static bool Fight(in TravelGroup a, in TravelGroup b) =>
            Enemies(a.Faction, b.Faction) && !(a.Errand == TravelErrand.Tribute && a.Faction != TravelFaction.Orcs) && !(b.Errand == TravelErrand.Tribute && b.Faction != TravelFaction.Orcs);

        /// <summary>
        /// Orcs board the road where they stand, keep to it past other live areas, and leave it near
        /// where they go (the village: CampRules.EnterVillageReach; the camp: CampRules.EnterCampReach).
        /// </summary>
        public static bool OrcRoad(TravelFaction f) => f == TravelFaction.Orcs;

        /// <summary>Who puts up ladders on the road (BASE-2): the village and the neighbours. The orcs
        /// do not, and climb no wall either (F-001, 22/12: up and down MaxClimb, like the villagers).</summary>
        public static bool BuildsLadders(TravelFaction f) => f != TravelFaction.Orcs;

        /// <summary>Uma rota de bando orc que não chega (F-001: muralha sem abertura) vai até onde a
        /// caminhada chega mais perto, a qualquer distância do alvo; de lá o bando entra
        /// a pé no mundo (portão, muralha, fosso: RaidSystem.Besiege). 0 para os outros grupos.</summary>
        public static float NearWithin(in TravelGroup t) =>
            t.Faction == TravelFaction.Orcs && !t.Homeward && t.Errand is TravelErrand.Raid or TravelErrand.WarBand ? CampRules.AnyDistance : 0f;

        /// <summary>Each block climbed on a ladder takes as long as walking this many blocks.</summary>
        public const float LadderWalkPerBlock = 3f;
    }

    /// <summary>
    /// Travel without terrain (BASE-2): sending a group off, calling it back, and what other
    /// systems ask about travellers. The road itself is <see cref="TravelSystem"/>'s.
    /// </summary>
    public static class Travel
    {
        /// <summary>
        /// Send members (villagers or orcs, standing in the world) to a spot. Same live area as
        /// where the first of them stands, and no errand: an ordinary walk (no group, group Null).
        /// No way there on foot: false, and why ("sem caminho").
        /// </summary>
        public static bool Send(EntityManager em, IReadOnlyList<Entity> members, int3 to, TravelFaction faction,
            string destination, TravelErrand errand, out Entity group, out string why)
        {
            group = Entity.Null;
            why = null;
            TravelSystem system = em.World.GetExistingSystemManaged<TravelSystem>();
            if (system == null) { why = "sem caminho"; return false; }
            if (members == null || members.Count == 0) { why = "ninguém para mandar"; return false; }
            foreach (Entity m in members)
                if (!em.Exists(m) || em.HasComponent<OnJourney>(m)) { why = "já está em viagem"; return false; }
            if (!system.Send(members, to, faction, destination, errand, out group, out why)) return false;
            if (faction == TravelFaction.Village && errand is TravelErrand.Assault or TravelErrand.Help or TravelErrand.Rescue or TravelErrand.Expedition)
                GroupPotions.Pack(em, group, members, errand == TravelErrand.Expedition); // H4-2: as poções do grupo
            return true;
        }

        /// <summary>The player calls a group back: it turns round where it is.</summary>
        public static void Recall(EntityManager em, Entity group)
        {
            if (!em.Exists(group) || !em.HasComponent<TravelGroup>(group)) return;
            TravelGroup t = em.GetComponentData<TravelGroup>(group);
            if (t.Homeward) return;
            t.Recalled = true;
            em.SetComponentData(group, t);
        }

        /// <summary>EXTRA-4: o grupo foi mandado pelo jogo, não pelo jogador (o pino dele não tem "Chamar de volta").</summary>
        public static void ByGame(EntityManager em, Entity group, bool home = false)
        {
            if (group == Entity.Null || !em.Exists(group)) return;
            if (em.HasComponent<SentByGame>(group)) em.SetComponentData(group, new SentByGame { Home = home });
            else em.AddComponentData(group, new SentByGame { Home = home });
        }

        public static bool InGroup(EntityManager em, Entity e, out Entity group, out TravelGroup t)
        {
            group = Entity.Null;
            t = default;
            if (!em.HasComponent<OnJourney>(e)) return false;
            group = em.GetComponentData<OnJourney>(e).Group;
            if (!em.Exists(group) || !em.HasComponent<TravelGroup>(group)) return false;
            t = em.GetComponentData<TravelGroup>(group);
            return true;
        }

        /// <summary>A member at a meeting on the road, in the world: stays with the group (a fighter
        /// fights the enemy in reach, nobody goes back to work).</summary>
        public static bool Holding(EntityManager em, Entity v) =>
            !em.HasComponent<Travelling>(v) && InGroup(em, v, out _, out TravelGroup t) && t.State == TravelState.Meeting;

        /// <summary>EXTRA-4: o grupo deste morador largou a luta e ele ainda anda até a estrada.</summary>
        public static bool Escaping(EntityManager em, Entity v)
        {
            if (!em.HasComponent<OnJourney>(v)) return false;
            Entity g = em.GetComponentData<OnJourney>(v).Group;
            return em.Exists(g) && em.HasComponent<Escaping>(g);
        }

        /// <summary>The fraction of the way done (0 to 1).</summary>
        public static float Fraction(EntityManager em, Entity group)
        {
            if (!em.HasBuffer<TravelStep>(group)) return 0f;
            int last = em.GetBuffer<TravelStep>(group).Length - 1;
            return last <= 0 ? 1f : math.saturate(em.GetComponentData<TravelGroup>(group).Progress / last);
        }

        /// <summary>What a traveller is doing, for the status line and the sheet.</summary>
        public static string Status(EntityManager em, Entity v)
        {
            if (!InGroup(em, v, out Entity group, out TravelGroup t)) return "em viagem";
            if (t.State == TravelState.Planning) return "planejando o caminho";
            if (t.State == TravelState.Meeting) return "em encontro na estrada";
            if (t.Replanning) return "procurando outro caminho";
            if (t.Asleep) return "dormindo na estrada";
            if (t.NoWood) return "parado: acabou a madeira da escada";
            if (t.Blocked) return "parado: caminho cortado";
            if (t.Building) return "construindo uma escada na estrada";
            double now = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;
            if (now < t.MealUntil) return "comendo na estrada";
            if (em.HasComponent<Escaping>(group)) return "largando a luta";
            if (t.State == TravelState.Stopped && em.HasComponent<TravelTent>(group) && em.GetComponentData<TravelTent>(group).Pitched)
                return "na tenda, esperando a nevasca passar"; // H4-3
            if (t.State == TravelState.Stopped && WeatherSystem.KindNow(em) == WeatherKind.Blizzard) return "parado pela nevasca";
            // EXTRA-2: com pontos, o ponto para onde vai.
            if (em.HasBuffer<TravelVia>(group) && em.GetBuffer<TravelVia>(group).Length > 0)
            {
                int points = em.GetBuffer<TravelVia>(group).Length, passed = Routes.Passed(em, group);
                if (passed < points) return $"em viagem para {t.Destination}, ponto {passed + 1} de {points}";
            }
            return $"em viagem para {t.Destination} ({Fraction(em, group) * 100f:0}%)";
        }

        /// <summary>Is a traveller's spot within what the camera draws? (Off it, it is not drawn.)</summary>
        public static bool Drawn(EntityManager em, Entity e, float3 position)
        {
            if (!em.HasComponent<Travelling>(e)) return true;
            using var cameras = em.CreateEntityQuery(typeof(StreamCamera));
            if (cameras.IsEmpty) return true;
            StreamCamera camera = cameras.GetSingleton<StreamCamera>();
            if (!camera.Active) return true;
            using var configs = em.CreateEntityQuery(typeof(VoxelWorldConfig));
            if (configs.IsEmpty) return true;
            int2 column = StreamAnchors.ColumnOf(position, configs.GetSingleton<VoxelWorldConfig>());
            return math.cmax(math.abs(column - camera.Column)) <= camera.Radius + StreamRules.CameraUnloadMargin;
        }

        /// <summary>
        /// An orc of a travelling group in the world: where it should go instead of its own plans.
        /// Walking to the road: the cell where the group joins it. At a meeting: the nearest enemy
        /// standing (or where it stands, holding, if there is none). False otherwise.
        /// </summary>
        public static bool Steer(EntityManager em, Entity orc, float3 at, out int3 goal)
        {
            goal = (int3)math.floor(at + new float3(0f, 0.01f, 0f));
            if (em.HasComponent<Travelling>(orc) || !InGroup(em, orc, out Entity group, out TravelGroup t)) return false;
            DynamicBuffer<TravelMember> members = em.GetBuffer<TravelMember>(group, true);
            TravelStage stage = TravelStage.Afoot;
            foreach (TravelMember m in members) if (m.Member == orc) stage = m.Stage;
            DynamicBuffer<TravelStep> route = em.GetBuffer<TravelStep>(group, true);
            if (stage == TravelStage.ToStart && route.Length > 0)
            {
                goal = route[math.clamp(t.Board, 0, route.Length - 1)].Cell;
                return true;
            }
            if (t.State != TravelState.Meeting || !em.Exists(t.Meeting)) return false;
            // Os inimigos de todos os lados do encontro (H2-3: pode haver mais de dois grupos).
            var sides = new List<Entity>();
            Ambushes.Sides(em, t.Meeting, sides);
            float best = TravelRules.QuietReach;
            foreach (Entity foe in sides)
            {
                if (foe == group || !TravelRules.Enemies(t.Faction, em.GetComponentData<TravelGroup>(foe).Faction)) continue;
                foreach (TravelMember m in em.GetBuffer<TravelMember>(foe, true))
                {
                    if (!Standing(em, m.Member) || !em.HasComponent<VillagerBody>(m.Member)) continue;
                    float3 p = em.GetComponentData<VillagerBody>(m.Member).Position;
                    float d = math.distance(p, at);
                    if (d >= best) continue;
                    best = d;
                    goal = em.GetComponentData<VillagerBody>(m.Member).Feet;
                }
            }
            // EXTRA-4: quem largou a luta é perseguido até FleeChase do lugar dela.
            using var fled = em.CreateEntityQuery(ComponentType.ReadOnly<Escaping>(), ComponentType.ReadOnly<FledFrom>(), ComponentType.ReadOnly<TravelMember>());
            if (fled.IsEmpty) return true;
            float3 spot = VillagerBody.Centre(em.GetComponentData<TravelMeeting>(t.Meeting).Cell);
            using var runners = fled.ToEntityArray(Allocator.Temp);
            foreach (Entity g in runners)
            {
                bool ours = false;
                foreach (FledFrom f in em.GetBuffer<FledFrom>(g, true)) ours |= f.Group == group;
                if (!ours) continue;
                foreach (TravelMember m in em.GetBuffer<TravelMember>(g, true))
                {
                    if (!Standing(em, m.Member) || !em.HasComponent<VillagerBody>(m.Member)) continue;
                    float3 p = em.GetComponentData<VillagerBody>(m.Member).Position;
                    float d = math.distance(p, at);
                    if (d >= best || math.distance(p.xz, spot.xz) > MapRules.FleeChase) continue;
                    best = d;
                    goal = em.GetComponentData<VillagerBody>(m.Member).Feet;
                }
            }
            return true;
        }

        /// <summary>A member in the world and able to fight on (an orc not fallen, a villager not down nor carried off).</summary>
        public static bool Standing(EntityManager em, Entity e)
        {
            if (!em.Exists(e) || em.HasComponent<Travelling>(e)) return false;
            if (em.HasComponent<Raider>(e)) return em.GetComponentData<Raider>(e).Health > 0f;
            return em.HasComponent<VillagerBody>(e) && !em.HasComponent<KnockedOut>(e) && !em.HasComponent<Captive>(e);
        }

        /// <summary>
        /// Blocks walked from one cell of a route to the next. Routes go in single steps (like a
        /// cart's); a step that turns from the one before or after it is part of a diagonal and
        /// counts 1/√2, so a staircase takes as long as walking straight across.
        /// </summary>
        public static float StepLength(int3 before, int3 from, int3 to, int3 after)
        {
            int2 step = to.xz - from.xz;
            bool turns = (!before.Equals(from) && !(from.xz - before.xz).Equals(step)) || (!after.Equals(to) && !(after.xz - to.xz).Equals(step));
            // Up a ladder (a rise past a step): each block up takes its own time.
            int up = to.y - from.y;
            float climb = up > CharacterScale.MaxClimb ? up * TravelRules.LadderWalkPerBlock : 0f;
            return (turns ? math.SQRT2 * 0.5f : 1f) + climb;
        }

        /// <summary>A route's length in blocks, as a group walks it.</summary>
        public static float Length(List<int3> route)
        {
            float blocks = 0f;
            for (int i = 0; i + 1 < route.Count; i++)
                blocks += StepLength(route[math.max(i - 1, 0)], route[i], route[i + 1], route[math.min(i + 2, route.Count - 1)]);
            return blocks;
        }

        /// <summary>A destination's name as the group keeps it (cut to fit).</summary>
        public static FixedString32Bytes Label(string text)
        {
            FixedString32Bytes label = default;
            label.CopyFromTruncated(text ?? "");
            return label;
        }

        public static FixedString64Bytes Label64(string text)
        {
            FixedString64Bytes label = default;
            label.CopyFromTruncated(text ?? "");
            return label;
        }

        public static float3 PositionOf(EntityManager em, Entity e) =>
            em.HasComponent<Raider>(e) ? em.GetComponentData<Raider>(e).Position :
            em.HasComponent<VillagerBody>(e) ? em.GetComponentData<VillagerBody>(e).Position : float3.zero;

        // ------------------------------------------------------------------ save

        [Serializable]
        public sealed class MemberSave
        {
            /// <summary>The villager's id, or 0 for an orc.</summary>
            public int villager;
            /// <summary>The orc's place in the saved raiders (-1: a villager).</summary>
            public int raider = -1;
            public int slot, stage;
            public double heldSince;
            /// <summary>EXTRA-4: caído levado para fora da luta: o número de quem o leva.</summary>
            public int carrier;
        }

        [Serializable]
        public sealed class GroupSave
        {
            public GameSave.V3 from, to;
            public float progress, speed;
            public int state, faction, errand, board, arrive, entry;
            public double since, mealUntil;
            public bool asleep, blocked, homeward, recalled, rejoin, building, noWood, replanning;
            public int placed, laid, paid;
            public float work;
            public string destination;
            public List<GameSave.V3> route = new List<GameSave.V3>();
            public List<MemberSave> members = new List<MemberSave>();
            /// <summary>In a meeting: its spot, its quiet clock, whether it is under way, and the other group (index, -1 none).</summary>
            public bool meeting, meetingReady;
            public GameSave.V3 meetingCell;
            public double quietSince;
            public int meetingWith = -1;
            /// <summary>Com carroça (H2-2): o número dela, a quem serve (1 vila vizinha, 2 posto, e o nome),
            /// o degrau sendo aberto, a parada e as obras da frente de obra (números).</summary>
            public int cart, ownerKind;
            public string ownerName;
            public float cartWork;
            public bool opening;
            /// <summary>EXTRA-8: o remendo pela metade; o conserto na estrada (a carroça, o que leva, o trabalho); a carga a buscar.</summary>
            public float patch, mendWork, fetchWork;
            public int mendCart, mendLogs, mendIron, fetchFrom, fetchMoved;
            public double holdUntil;
            public List<int> works = new List<int>();
            /// <summary>H2-3: o condutor (número do morador; 0 nenhum) e, no bando de estrada, o ponto de tocaia,
            /// desde quando espera, as pilhas levadas e se o encontro já começou.</summary>
            public int driver;
            public bool ambush, ambushMet;
            public GameSave.V3 ambushSpot;
            public double ambushSince;
            public int ambushTaken;
            /// <summary>H4-3: a tenda que o grupo leva (-1: nenhuma; senão as toras), armada, e o fogo até quando.</summary>
            public int tentLogs = -1; public bool tentPitched; public double tentFire;
            /// <summary>EXTRA-2: os pontos de passagem e o índice da rota de cada um (-1: ainda não planejado).</summary>
            public List<GameSave.V3> via = new List<GameSave.V3>();
            public List<int> viaIndex = new List<int>();
            public bool fastReturn;
            /// <summary>Lacunas M-003 a M-005: o que os membros ainda vão buscar no estoque antes de partir.</summary>
            public List<PackSave> packs = new List<PackSave>();
            /// <summary>EXTRA-4: mandado pelo jogo (1; 2 indo para casa); chamado de volta pela rota mais rápida; saindo da
            /// luta; de quem fugiu (o índice do grupo) e até quando; e onde e quando os nossos o viram.</summary>
            public int byGame;
            public bool recallFast, escaping;
            public List<int> fled = new List<int>();
            public List<double> fledUntil = new List<double>();
            public MapSeen.Save seen = new MapSeen.Save();
        }

        /// <summary>Every travelling group. Orcs are referred to by their place among the raiders as the save lists them.</summary>
        public static List<GroupSave> Capture(EntityManager em, List<Entity> raiders)
        {
            var list = new List<GroupSave>();
            using var q = em.CreateEntityQuery(typeof(TravelGroup));
            using var all = q.ToEntityArray(Allocator.Temp);
            // A caravana vizinha (H2-3) é salva à parte, com seus personagens (Ambushes).
            var groups = new List<Entity>();
            // H3-2: os grupos da facção Vizinho (enviado, guardas aliados) também (DiplomacySave).
            foreach (Entity g in all) if (!em.HasComponent<NeighbourCaravan>(g) && !DiplomacySave.FolkGroup(em, g)) groups.Add(g);
            var index = new Dictionary<Entity, int>();
            for (int i = 0; i < groups.Count; i++) index[groups[i]] = i;
            foreach (Entity g in groups)
            {
                TravelGroup t = em.GetComponentData<TravelGroup>(g);
                var dto = new GroupSave
                {
                    from = new GameSave.V3(t.From), to = new GameSave.V3(t.To), progress = t.Progress, speed = t.Speed,
                    state = (int)t.State, faction = (int)t.Faction, errand = (int)t.Errand, board = t.Board, arrive = t.Arrive, entry = t.Entry,
                    since = t.Since, mealUntil = t.MealUntil, asleep = t.Asleep, blocked = t.Blocked, homeward = t.Homeward, recalled = t.Recalled, rejoin = t.Rejoin,
                    building = t.Building, noWood = t.NoWood, replanning = t.Replanning, placed = t.Placed, laid = t.Laid, paid = t.Paid, work = t.Work,
                    destination = t.Destination.ToString(),
                };
                foreach (TravelStep s in em.GetBuffer<TravelStep>(g)) dto.route.Add(new GameSave.V3(s.Cell));
                if (em.HasBuffer<TravelVia>(g))
                    foreach (TravelVia v in em.GetBuffer<TravelVia>(g)) { dto.via.Add(new GameSave.V3(v.Cell)); dto.viaIndex.Add(v.Index); }
                dto.fastReturn = em.HasComponent<RouteFastReturn>(g);
                if (em.HasComponent<SentByGame>(g)) dto.byGame = em.GetComponentData<SentByGame>(g).Home ? 2 : 1;
                dto.recallFast = em.HasComponent<RecallFast>(g);
                dto.escaping = em.HasComponent<Escaping>(g);
                if (em.HasBuffer<FledFrom>(g))
                    foreach (FledFrom fled in em.GetBuffer<FledFrom>(g))
                        if (index.TryGetValue(fled.Group, out int from)) { dto.fled.Add(from); dto.fledUntil.Add(fled.Until); }
                dto.seen = MapSeen.Capture(em, g);
                dto.packs = TravelPacks.Capture(em, g);
                if (em.HasComponent<TravelTent>(g))
                {
                    TravelTent tent = em.GetComponentData<TravelTent>(g);
                    dto.tentLogs = tent.Logs; dto.tentPitched = tent.Pitched; dto.tentFire = tent.FireUntil;
                }
                if (em.HasComponent<TravelCart>(g))
                {
                    TravelCart tc = em.GetComponentData<TravelCart>(g);
                    dto.cart = Carts.IdOf(em, tc.Cart);
                    TravelSystem.OwnerOf(em, tc.Owner, out dto.ownerKind, out dto.ownerName);
                    dto.cartWork = tc.Work;
                    dto.opening = tc.Opening;
                    dto.holdUntil = tc.HoldUntil;
                    dto.patch = tc.Patch;
                    dto.driver = tc.Driver != Entity.Null && em.Exists(tc.Driver) && em.HasComponent<Villager>(tc.Driver) ? em.GetComponentData<Villager>(tc.Driver).Id : 0;
                }
                if (em.HasComponent<FieldMend>(g))
                {
                    FieldMend f = em.GetComponentData<FieldMend>(g);
                    dto.mendCart = Carts.IdOf(em, f.Cart); dto.mendLogs = f.Logs; dto.mendIron = f.Iron; dto.mendWork = f.Work;
                }
                if (em.HasComponent<LoadFetch>(g))
                {
                    LoadFetch f = em.GetComponentData<LoadFetch>(g);
                    dto.fetchFrom = Carts.IdOf(em, f.Broken); dto.fetchWork = f.Work; dto.fetchMoved = f.Moved;
                }
                if (em.HasComponent<RoadAmbush>(g))
                {
                    RoadAmbush a = em.GetComponentData<RoadAmbush>(g);
                    dto.ambush = true;
                    dto.ambushSpot = new GameSave.V3(a.Spot);
                    dto.ambushSince = a.WaitSince;
                    dto.ambushTaken = a.Taken;
                    dto.ambushMet = a.Met;
                }
                if (em.HasBuffer<CrewJob>(g))
                    foreach (CrewJob j in em.GetBuffer<CrewJob>(g)) if (em.Exists(j.Work) && em.HasComponent<RoadWork>(j.Work)) dto.works.Add(em.GetComponentData<RoadWork>(j.Work).Id);
                foreach (TravelMember m in em.GetBuffer<TravelMember>(g))
                {
                    var saved = new MemberSave { slot = m.Slot, stage = (int)m.Stage, heldSince = m.HeldSince };
                    if (em.HasComponent<Villager>(m.Member)) saved.villager = em.GetComponentData<Villager>(m.Member).Id;
                    else saved.raider = raiders.IndexOf(m.Member);
                    if (saved.villager == 0 && saved.raider < 0) continue;
                    if (em.HasComponent<CarriedOut>(m.Member))
                    {
                        Entity carrier = em.GetComponentData<CarriedOut>(m.Member).Carrier;
                        if (em.Exists(carrier) && em.HasComponent<Villager>(carrier)) saved.carrier = em.GetComponentData<Villager>(carrier).Id;
                    }
                    dto.members.Add(saved);
                }
                if (em.Exists(t.Meeting) && em.HasComponent<TravelMeeting>(t.Meeting))
                {
                    TravelMeeting meeting = em.GetComponentData<TravelMeeting>(t.Meeting);
                    dto.meeting = true;
                    dto.meetingReady = meeting.Ready;
                    dto.meetingCell = new GameSave.V3(meeting.Cell);
                    dto.quietSince = meeting.QuietSince;
                    // A outra ponta; os outros lados (H2-3) apontam para A e entram no mesmo encontro.
                    Entity other = meeting.A == g ? meeting.B : meeting.A;
                    if (meeting.A != g && meeting.B != g) other = meeting.A;
                    if (!index.ContainsKey(other)) other = meeting.A != g && index.ContainsKey(meeting.A) ? meeting.A : meeting.B != g && index.ContainsKey(meeting.B) ? meeting.B : Entity.Null;
                    dto.meetingWith = other != Entity.Null && index.TryGetValue(other, out int at) ? at : -1;
                }
                list.Add(dto);
            }
            return list;
        }

        /// <summary>The groups back, their members marked again, and each meeting's anchor put back.</summary>
        public static void Restore(EntityManager em, List<GroupSave> saved, List<Entity> raiders)
        {
            if (saved == null || saved.Count == 0) return;
            var groups = new List<Entity>();
            foreach (GroupSave dto in saved)
            {
                Entity g = em.CreateEntity(typeof(TravelGroup), typeof(TravelStep), typeof(TravelMember));
                em.SetName(g, "TravelGroup");
                groups.Add(g);
                var t = new TravelGroup
                {
                    From = dto.from.I, To = dto.to.I, Progress = dto.progress, Speed = dto.speed,
                    State = (TravelState)dto.state, Faction = (TravelFaction)dto.faction, Errand = (TravelErrand)dto.errand,
                    Board = dto.board, Arrive = dto.arrive, Entry = dto.entry, Since = dto.since, MealUntil = dto.mealUntil,
                    Asleep = dto.asleep, Blocked = dto.blocked, Homeward = dto.homeward, Recalled = dto.recalled, Rejoin = dto.rejoin,
                    Building = dto.building, NoWood = dto.noWood, Replanning = dto.replanning, Placed = dto.placed, Laid = dto.laid, Paid = dto.paid, Work = dto.work,
                    Destination = Travel.Label(dto.destination),
                };
                em.SetComponentData(g, t);
                DynamicBuffer<TravelStep> route = em.GetBuffer<TravelStep>(g);
                foreach (GameSave.V3 c in dto.route) route.Add(new TravelStep { Cell = c.I });
                if (dto.via != null && dto.via.Count > 0)
                {
                    DynamicBuffer<TravelVia> via = em.AddBuffer<TravelVia>(g);
                    for (int i = 0; i < dto.via.Count; i++)
                        via.Add(new TravelVia { Cell = dto.via[i].I, Index = dto.viaIndex != null && i < dto.viaIndex.Count ? dto.viaIndex[i] : -1 });
                }
                if (dto.fastReturn) em.AddComponent<RouteFastReturn>(g);
                if (dto.byGame > 0) em.AddComponentData(g, new SentByGame { Home = dto.byGame == 2 });
                if (dto.recallFast) em.AddComponent<RecallFast>(g);
                if (dto.escaping) em.AddComponent<Escaping>(g);
                MapSeen.Restore(em, g, dto.seen);
                if (dto.tentLogs >= 0) em.AddComponentData(g, new TravelTent { Logs = dto.tentLogs, Pitched = dto.tentPitched, FireUntil = dto.tentFire });
                if (dto.mendCart > 0) em.AddComponentData(g, new FieldMend { Cart = Carts.ById(em, dto.mendCart), Logs = dto.mendLogs, Iron = dto.mendIron, Work = dto.mendWork });
                if (dto.fetchFrom > 0) em.AddComponentData(g, new LoadFetch { Broken = Carts.ById(em, dto.fetchFrom), Work = dto.fetchWork, Moved = dto.fetchMoved });
                Entity cart = Carts.ById(em, dto.cart);
                if (cart != Entity.Null)
                {
                    em.AddComponentData(g, new TravelCart
                    {
                        Cart = cart, Owner = TravelSystem.FindOwner(em, dto.ownerKind, dto.ownerName), Work = dto.cartWork,
                        Opening = dto.opening, HoldUntil = dto.holdUntil, PaceDirty = true, Driver = ColonyLog.Find(em, dto.driver),
                        Strain = 1f, Patch = dto.patch,
                    });
                    em.AddBuffer<CartPace>(g);
                    Cart c = em.GetComponentData<Cart>(cart);
                    c.Group = g;
                    Entity owner = em.GetComponentData<TravelCart>(g).Owner;
                    c.Owner = owner != Entity.Null ? owner : (TravelErrand)dto.errand == TravelErrand.Works ? g : c.Owner;
                    em.SetComponentData(cart, c);
                }
                if (dto.ambush)
                    em.AddComponentData(g, new RoadAmbush { Spot = dto.ambushSpot.I, WaitSince = dto.ambushSince, Taken = dto.ambushTaken, Met = dto.ambushMet });
                if (dto.works != null && dto.works.Count > 0)
                {
                    DynamicBuffer<CrewJob> jobs = em.AddBuffer<CrewJob>(g);
                    foreach (int id in dto.works)
                    {
                        Entity w = RoadWorks.ById(em, id);
                        if (w == Entity.Null) continue;
                        jobs.Add(new CrewJob { Work = w });
                        RoadWork rw = em.GetComponentData<RoadWork>(w);
                        rw.Crew = g;
                        em.SetComponentData(w, rw);
                    }
                }
                var members = new List<TravelMember>();
                foreach (MemberSave m in dto.members)
                {
                    Entity e = m.villager > 0 ? ColonyLog.Find(em, m.villager)
                        : m.raider >= 0 && raiders != null && m.raider < raiders.Count ? raiders[m.raider] : Entity.Null;
                    if (e == Entity.Null || !em.Exists(e)) continue;
                    members.Add(new TravelMember { Member = e, Slot = m.slot, Stage = (TravelStage)m.stage, HeldSince = m.heldSince });
                }
                foreach (TravelMember m in members)
                {
                    em.AddComponentData(m.Member, new OnJourney { Group = g });
                    if (m.Stage == TravelStage.OnRoad) em.AddComponentData(m.Member, new Travelling { Group = g, Slot = m.Slot });
                }
                foreach (MemberSave m in dto.members)
                {
                    if (m.carrier <= 0) continue;
                    Entity fallen = ColonyLog.Find(em, m.villager), carrier = ColonyLog.Find(em, m.carrier);
                    if (fallen != Entity.Null && carrier != Entity.Null) em.AddComponentData(fallen, new CarriedOut { Carrier = carrier });
                }
                DynamicBuffer<TravelMember> list = em.GetBuffer<TravelMember>(g);
                foreach (TravelMember m in members) list.Add(m);
                TravelPacks.Restore(em, g, dto.packs);
            }
            EnsureEdits(em);
            for (int i = 0; i < saved.Count; i++)
            {
                if (saved[i].fled == null || saved[i].fled.Count == 0) continue;
                DynamicBuffer<FledFrom> fled = em.AddBuffer<FledFrom>(groups[i]);
                for (int k = 0; k < saved[i].fled.Count; k++)
                    if (saved[i].fled[k] >= 0 && saved[i].fled[k] < groups.Count && k < saved[i].fledUntil.Count)
                        fled.Add(new FledFrom { Group = groups[saved[i].fled[k]], Until = saved[i].fledUntil[k] });
            }
            // Meetings: one owner for both groups, its anchor put down again.
            for (int i = 0; i < saved.Count; i++)
            {
                GroupSave dto = saved[i];
                if (!dto.meeting) continue;
                Entity g = groups[i];
                if (em.GetComponentData<TravelGroup>(g).Meeting != Entity.Null) continue;
                Entity other = dto.meetingWith >= 0 && dto.meetingWith < groups.Count ? groups[dto.meetingWith] : Entity.Null;
                if (other != Entity.Null && em.GetComponentData<TravelGroup>(other).Meeting != Entity.Null)
                {
                    // Um terceiro lado (H2-3): entra no encontro que a outra ponta já tem.
                    Entity joined = em.GetComponentData<TravelGroup>(other).Meeting;
                    if (!em.HasBuffer<TravelMeetingSide>(joined)) em.AddBuffer<TravelMeetingSide>(joined);
                    em.GetBuffer<TravelMeetingSide>(joined).Add(new TravelMeetingSide { Group = g });
                    TravelGroup tg = em.GetComponentData<TravelGroup>(g);
                    tg.Meeting = joined;
                    em.SetComponentData(g, tg);
                    continue;
                }
                Entity meeting = em.CreateEntity(typeof(TravelMeeting));
                em.SetName(meeting, "TravelMeeting");
                em.SetComponentData(meeting, new TravelMeeting { Cell = dto.meetingCell.I, A = g, B = other, QuietSince = dto.quietSince, Ready = dto.meetingReady });
                foreach (Entity side in new[] { g, other })
                {
                    if (side == Entity.Null) continue;
                    TravelGroup t = em.GetComponentData<TravelGroup>(side);
                    t.Meeting = meeting;
                    em.SetComponentData(side, t);
                }
                using var configs = em.CreateEntityQuery(typeof(VoxelWorldConfig));
                if (!configs.IsEmpty)
                    StreamAnchors.Put(em, meeting, AnchorKind.Encounter, StreamAnchors.ColumnOf(dto.meetingCell.I, configs.GetSingleton<VoxelWorldConfig>()));
            }
        }

        /// <summary>The list of edited voxels the travel system reads (VoxelEditSystem fills it when it exists).</summary>
        internal static void EnsureEdits(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(VoxelWorldState));
            if (q.IsEmpty) return;
            Entity state = q.GetSingletonEntity();
            if (!em.HasBuffer<TravelRoadEdit>(state)) em.AddBuffer<TravelRoadEdit>(state);
        }
    }

    /// <summary>
    /// Groups on the road (BASE-2). Each frame: members walking to the road join it at its cell;
    /// the group moves along its route at the slowest member's pace, stopping together to sleep
    /// and to eat (by the group's average need); in a live area on the way the members walk
    /// through it in the world and join the road again past it; at the destination's area they
    /// come out and walk on. Once a second: enemy groups that cross meet (an encounter anchor,
    /// the fight by the ordinary rules, the road again when it is quiet), roads cut by an edit
    /// are planned again (or the group stops, and turns back after half a day), and errands
    /// that settle on arrival (rescue, clearing the camp) are settled.
    /// </summary>
    [UpdateInGroup(typeof(VoxelWorldSystemGroup))]
    [UpdateAfter(typeof(VillagerSystem))]
    [UpdateBefore(typeof(VoxelEditSystem))]
    public partial class TravelSystem : SystemBase
    {
        EntityQuery _groups, _meetings, _config, _state, _map, _blocks;
        BufferLookup<VoxelCell> _cells;
        BufferLookup<WaterCell> _water;
        float _check;
        readonly Dictionary<Entity, double> _ordered = new Dictionary<Entity, double>();
        /// <summary>Where a villager was sent to join the road at a cell (beside it, when the cell is taken).</summary>
        readonly Dictionary<Entity, (int3 Board, int3 Target)> _targets = new Dictionary<Entity, (int3, int3)>();
        readonly List<int3> _plan = new List<int3>();
        readonly List<StreamAnchor> _anchors = new List<StreamAnchor>();
        /// <summary>Columns edited since the roads were last looked at.</summary>
        NativeHashSet<int2> _changed;

        protected override void OnDestroy()
        {
            if (_changed.IsCreated) _changed.Dispose();
            foreach (Pending p in _pending.Values) p.Dispose();
            _pending.Clear();
            foreach (Pending p in _orphans) p.Dispose();
            _orphans.Clear();
            foreach (Pending p in _queries.Values) p.Dispose();
            _queries.Clear();
            foreach (Flood f in _floods.Values) f.Dispose();
            _floods.Clear();
            DisposePreview(); // EXTRA-2
        }

        protected override void OnCreate()
        {
            _groups = GetEntityQuery(typeof(TravelGroup), typeof(TravelStep), typeof(TravelMember));
            _meetings = GetEntityQuery(typeof(TravelMeeting));
            _config = GetEntityQuery(typeof(VoxelWorldConfig));
            _state = GetEntityQuery(typeof(VoxelWorldState));
            _map = GetEntityQuery(typeof(WorldMapData));
            _blocks = GetEntityQuery(typeof(BlockRegistry));
            _cells = GetBufferLookup<VoxelCell>(true);
            _water = GetBufferLookup<WaterCell>(true);
            _changed = new NativeHashSet<int2>(64, Allocator.Persistent);
            RequireForUpdate<VoxelWorldConfig>();
            RequireForUpdate<VoxelWorldState>();
        }

        // ------------------------------------------------------------------ planning

        CartSurface Surface()
        {
            VoxelReader.Invalidate(); // quem chama completou os jobs (CompleteAllTrackedJobs): os buffers lidos antes não valem mais
            _cells.Update(this);
            _water.Update(this);
            VoxelWorldState world = _state.GetSingleton<VoxelWorldState>();
            return new CartSurface
            {
                Config = _config.GetSingleton<VoxelWorldConfig>(), Map = _map.GetSingleton<WorldMapData>().Map,
                Blocks = _blocks.GetSingleton<BlockRegistry>().Value, Edits = world.Deltas,
                Loaded = world.LoadedSubchunks, WaterKept = world.WaterKept, Cells = _cells, Water = _water,
            };
        }

        bool CanPlan => !_config.IsEmpty && !_state.IsEmpty && !_map.IsEmpty && !_blocks.IsEmpty;

        /// <summary>A route on foot (the cart's planner, walking profile): without new ladders if
        /// there is one at all; else, when the group may build (ladders), the one with the fewest
        /// ladder blocks within LadderDetour times the distance.</summary>
        bool PlanOnFoot(int3 from, int3 to, List<int3> route, bool nearest = false, bool ladders = false)
        {
            if (!nearest)
            {
                // The game's search (two levels), here and now.
                route.Clear();
                if (!CanPlan) return false;
                EntityManager.CompleteAllTrackedJobs();
                using var cells = new NativeList<int3>(1024, Allocator.TempJob);
                using var result = new NativeArray<int>(WalkPlanJob.Size, Allocator.TempJob);
                using var none = new NativeArray<int3>(0, Allocator.TempJob);
                using var stretches = new NativeArray<RouteStretch>(0, Allocator.TempJob);
                new WalkPlanJob { Surface = Surface(), From = from, To = to, Ladders = ladders, Route = cells, Result = result,
                    Via = none, Stretches = stretches }.Schedule().Complete();
                if (result[WalkPlanJob.Found] == 0) return false;
                for (int i = 0; i < cells.Length; i++) route.Add(cells[i]);
                return true;
            }
            if (PlanOnce(from, to, route, nearest, false, 0)) return true;
            if (!ladders) return false;
            int most = (int)math.ceil(TravelRules.LadderDetour * math.distance((float2)from.xz, (float2)to.xz)) + 1;
            return PlanOnce(from, to, route, nearest, true, most);
        }

        bool PlanOnce(int3 from, int3 to, List<int3> route, bool nearest, bool ladders, int mostSteps)
        {
            route.Clear();
            if (!CanPlan) return false;
            EntityManager.CompleteAllTrackedJobs();
            CartSurface surface = Surface();
            var requests = new NativeArray<CartRouteRequest>(1, Allocator.TempJob);
            requests[0] = new CartRouteRequest { Start = from, End = to, Walk = true, Nearest = nearest, Ladders = ladders, MostSteps = mostSteps,
                Budget = TravelRules.WalkSearchBudget };
            using var paths = new NativeArray<int3>(CartRouteJob.MaxRoute, Allocator.TempJob);
            using var lengths = new NativeArray<int>(1, Allocator.TempJob);
            new CartRouteJob { Surface = surface, Requests = requests, Paths = paths, Lengths = lengths }.Schedule(1, 1).Complete();
            requests.Dispose();
            for (int i = 0; i < lengths[0]; i++) route.Add(paths[i]);
            return route.Count > 0;
        }

        /// <summary>A route on foot between two spots, as a group would take it (empty when there is
        /// none); with nearest, the way to the cell it could reach nearest the spot instead.</summary>
        public bool RouteOnFoot(int3 from, int3 to, List<int3> route, bool nearest = false, bool ladders = false) =>
            PlanOnFoot(from, to, route, nearest, ladders);

        /// <summary>Ground to stand on near a spot (the loaded world first, else the generated one with its edits).</summary>
        public bool GroundAt(int3 near, out int3 feet) => Ground(near, out feet);
        /// <summary>New ladder blocks a route still asks for from a cell on, and the logs they take.</summary>
        public int LadderBlocks(List<int3> route, int from, out int logs)
        {
            logs = 0;
            if (!CanPlan) return 0;
            EntityManager.CompleteAllTrackedJobs();
            CartSurface surface = Surface();
            int blocks = 0;
            for (int i = math.max(from, 0); i + 1 < route.Count; i++)
            {
                int n = surface.LadderBlocks(route[i], route[i + 1]);
                if (n <= 0) continue;
                blocks += n;
                logs += TravelRules.LogsFor(n);
            }
            return blocks;
        }

        /// <summary>Can someone stand here on foot (loaded ground, or the generated one with its edits)?</summary>
        public bool StandsOnFoot(int3 feet)
        {
            if (!CanPlan) return false;
            EntityManager.CompleteAllTrackedJobs();
            return Surface().StandableOnFoot(feet);
        }

        /// <summary>Ground to stand on at a spot: the loaded world first, else the generated one (with edits).</summary>
        bool Ground(int3 near, out int3 feet)
        {
            VoxelReader reader = VoxelReader.Create(EntityManager);
            if (reader.IsLoaded(near) && Nav.TryStandNear(ref reader, near.xz, near.y, 12, out feet)) return true;
            feet = near;
            if (!CanPlan) return false;
            EntityManager.CompleteAllTrackedJobs();
            CartSurface surface = Surface();
            if (surface.StandableOnFoot(near)) return true;
            int y = surface.FootHeight(near.xz, near.y);
            if (y == CartSurface.Blocked) y = surface.FootHeight(near.xz, CartSurface.Blocked);
            if (y == CartSurface.Blocked) return false;
            feet = new int3(near.x, y, near.z);
            return true;
        }

        internal bool Send(IReadOnlyList<Entity> members, int3 to, TravelFaction faction, string destination,
            TravelErrand errand, out Entity group, out string why)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            bool sent = SendNow(members, to, faction, destination, errand, Entity.Null, Entity.Null, out group, out why);
            if (!PlanAtOnce) WorstFrameMs = math.max(WorstFrameMs, clock.Elapsed.TotalMilliseconds);
            return sent;
        }

        bool SendNow(IReadOnlyList<Entity> members, int3 to, TravelFaction faction, string destination,
            TravelErrand errand, Entity cart, Entity owner, out Entity group, out string why)
        {
            EntityManager em = EntityManager;
            group = Entity.Null;
            why = null;
            // Com carroça (H2-2), a rota sai de onde ela está; o condutor anda até ela.
            int3 from = cart != Entity.Null ? em.GetComponentData<Cart>(cart).Cell
                : (int3)math.floor(Travel.PositionOf(em, members[0]) + new float3(0f, 0.01f, 0f));
            // O bando orc vai mesmo sem chão de pé no alvo: chega perto e abre caminho (RaidSystem.Besiege).
            int3 wanted = to;
            if (!Ground(to, out to))
            {
                if (faction != TravelFaction.Orcs || errand != TravelErrand.Raid) { why = "sem caminho"; return false; }
                to = wanted;
            }
            LoadAnchors();
            VoxelWorldConfig config = _config.GetSingleton<VoxelWorldConfig>();
            if (cart == Entity.Null && errand == TravelErrand.None && SameArea(from, to, config))
            {
                // Within one live area there is no journey: an ordinary walk.
                VillagerSystem villagers = World.GetExistingSystemManaged<VillagerSystem>();
                foreach (Entity m in members)
                    if (em.HasComponent<Villager>(m) && villagers != null) villagers.OrderMove(m, to);
                return true;
            }
            // The group is made now and plans its road in the background (WalkPlanJob): "no way" and
            // missing logs come back with the plan, as the group's reason.
            group = em.CreateEntity(typeof(TravelGroup), typeof(TravelStep), typeof(TravelMember));
            em.SetName(group, "TravelGroup");
            var t = new TravelGroup
            {
                From = from, To = to, State = TravelState.Planning, Faction = faction,
                Errand = errand, Entry = -1, Destination = Travel.Label(destination),
            };
            em.SetComponentData(group, t);
            var list = new NativeArray<TravelMember>(members.Count, Allocator.Temp);
            for (int i = 0; i < members.Count; i++) list[i] = new TravelMember { Member = members[i], Slot = i, Stage = TravelStage.ToStart };
            em.GetBuffer<TravelMember>(group).AddRange(list);
            list.Dispose();
            foreach (Entity m in members) em.AddComponentData(m, new OnJourney { Group = group });
            if (cart != Entity.Null) BoardCart(group, cart, owner, members[0]);
            else if (faction == TravelFaction.Village) Frost.PackTent(em, group); // H4-3: a tenda vai com o grupo a pé
            if (faction == TravelFaction.Village) AttachVia(group, members, owner, errand); // EXTRA-2: os pontos de passagem
            Travel.EnsureEdits(em);
            Schedule(group, from, to, faction, -1);
            if (PlanAtOnce)
            {
                why = Finish(group, ref t, EntityManager.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds);
                if (why != null) { group = Entity.Null; return false; }
                em.SetComponentData(group, t);
            }
            return true;
        }

        // ------------------------------------------------------------------ planning in the background

        /// <summary>A road being planned for a group (its job and what it reads and writes).</summary>
        sealed class Pending
        {
            public JobHandle Handle;
            public NativeList<int3> Route;
            public NativeArray<int> Result;
            public NativeHashMap<VoxelDeltaKey, ushort> Edits;
            public NativeHashMap<VoxelDeltaKey, byte> Water;
            public NativeHashMap<int3, Entity> Loaded;
            /// <summary>-1: the first road; else the route index the new road starts from (a cut road).</summary>
            public int Tail;
            /// <summary>EXTRA-2: os pontos que a busca passa (os do grupo a partir de FirstVia) e os trechos achados.</summary>
            public NativeArray<int3> Via;
            public NativeArray<RouteStretch> Stretches;
            public int FirstVia;
            /// <summary>EXTRA-2: caminho cortado num grupo com pontos: só até o próximo ponto, que está neste
            /// índice da rota velha; o resto da rota fica (-1: a rota toda é nova).</summary>
            public int Splice = -1;
            /// <summary>EXTRA-2: com Splice, o ponto do grupo em que a rota nova acaba (o resto da velha segue dele).</summary>
            public int Target = -1;

            public void Dispose()
            {
                Handle.Complete();
                if (Via.IsCreated) Via.Dispose();
                if (Stretches.IsCreated) Stretches.Dispose();
                if (Route.IsCreated) Route.Dispose();
                if (Result.IsCreated) Result.Dispose();
                if (Edits.IsCreated) Edits.Dispose();
                if (Water.IsCreated) Water.Dispose();
                if (Loaded.IsCreated) Loaded.Dispose();
            }
        }

        readonly Dictionary<Entity, Pending> _pending = new Dictionary<Entity, Pending>();
        /// <summary>Plans no one waits for any more (the group is gone): freed once their job is done,
        /// never waited on (that would hold the frame for the rest of the search).</summary>
        readonly List<Pending> _orphans = new List<Pending>();

        void Drop(Entity g)
        {
            if (!_pending.TryGetValue(g, out Pending p)) return;
            _pending.Remove(g);
            if (p.Handle.IsCompleted) p.Dispose();
            else _orphans.Add(p);
        }

        /// <summary>Tests: a road is planned within Send (and a cut road at once), as before.</summary>
        public bool PlanAtOnce;

        /// <summary>Measures: the longest this system has kept the main thread in one frame (ms).</summary>
        public double WorstFrameMs;

        /// <summary>
        /// Start planning a group's road. The job reads a copy of the world's edits and kept water,
        /// and no loaded subchunk (they are the generated ground with those edits), so nothing
        /// waits on it and nothing it reads changes under it.
        /// </summary>
        void Schedule(Entity g, int3 from, int3 to, TravelFaction faction, int tail)
        {
            int cutAt = _cutAt; // EXTRA-2: onde o caminho foi achado cortado (só para esta busca)
            _cutAt = int.MaxValue;
            Drop(g);
            if (!CanPlan) return;
            bool cart = EntityManager.HasComponent<TravelCart>(g);
            float near = EntityManager.HasComponent<TravelGroup>(g) ? TravelRules.NearWithin(EntityManager.GetComponentData<TravelGroup>(g)) : 0f;
            // EXTRA-2: com pontos, a busca passa pelos que faltam (ou, num corte, só vai até o próximo).
            PlanVia(g, tail, cutAt, ref to, _via, out int first, out int splice, out int target);
            Pending p = Start(from, to, TravelRules.BuildsLadders(faction) && !cart, cart, tail, near, _via);
            p.FirstVia = first;
            p.Splice = splice;
            p.Target = target;
            _pending[g] = p;
        }

        /// <summary>Uma busca em segundo plano (a pé ou de carroça) sobre uma cópia das edições.</summary>
        Pending Start(int3 from, int3 to, bool ladders, bool cart, int tail, float nearWithin = 0f, List<int3> via = null, bool stats = false, bool natural = false)
        {
            EntityManager.CompleteAllTrackedJobs();
            int points = via?.Count ?? 0;
            var p = new Pending
            {
                Route = new NativeList<int3>(1024, Allocator.Persistent),
                Result = new NativeArray<int>(WalkPlanJob.Size, Allocator.Persistent),
                Tail = tail,
                Via = new NativeArray<int3>(points, Allocator.Persistent),
                Stretches = new NativeArray<RouteStretch>(points > 0 || stats ? points + 1 : 0, Allocator.Persistent),
            };
            for (int i = 0; i < points; i++) p.Via[i] = via[i];
            CartSurface surface = Surface();
            if (!PlanAtOnce || natural)
            {
                p.Edits = new NativeHashMap<VoxelDeltaKey, ushort>(math.max(16, surface.Edits.Count), Allocator.Persistent);
                if (!natural) foreach (var pair in surface.Edits) p.Edits.TryAdd(pair.Key, pair.Value);
                p.Water = new NativeHashMap<VoxelDeltaKey, byte>(math.max(16, surface.WaterKept.Count), Allocator.Persistent);
                foreach (var pair in surface.WaterKept) p.Water.TryAdd(pair.Key, pair.Value);
                p.Loaded = new NativeHashMap<int3, Entity>(1, Allocator.Persistent);
                surface.Edits = p.Edits;
                surface.WaterKept = p.Water;
                surface.Loaded = p.Loaded;
            }
            p.Handle = new WalkPlanJob { Surface = surface, From = from, To = to, NearWithin = nearWithin, Ladders = ladders, Cart = cart, CartStepMs = CartStepMs(),
                Route = p.Route, Result = p.Result, Via = p.Via, Stretches = p.Stretches, Stats = stats }.Schedule();
            if (PlanAtOnce) p.Handle.Complete();
            return p;
        }

        /// <summary>Rotas pedidas por quem não é grupo (o bando que se reúne, H1-1), uma por quem pede.</summary>
        readonly Dictionary<Entity, Pending> _queries = new Dictionary<Entity, Pending>();

        /// <summary>
        /// Uma rota pedida em segundo plano: Waiting enquanto a busca corre (pergunte de novo nos
        /// quadros seguintes, com o mesmo asker), depois Found (com a rota) ou None. Uma pergunta
        /// por asker; a resposta é a da busca começada na primeira pergunta. Com PlanAtOnce
        /// (testes), responde já. Com nearWithin, sem caminho até to vale a rota até onde a caminhada
        /// chega mais perto, a até tantos blocos de to (WalkPlanJob.NearWithin). Com natural, o terreno
        /// gerado, sem as obras de ninguém.
        /// </summary>
        public RouteAnswer RouteLater(Entity asker, int3 from, int3 to, List<int3> route, bool ladders = false, bool cart = false, float nearWithin = 0f, bool natural = false) =>
            RouteLater(asker, from, to, route, out _, ladders, cart, nearWithin, natural);

        /// <summary>O mesmo, dizendo quantas toras as escadas novas da rota pedem.</summary>
        public RouteAnswer RouteLater(Entity asker, int3 from, int3 to, List<int3> route, out int logs, bool ladders = false, bool cart = false, float nearWithin = 0f, bool natural = false)
        {
            logs = 0;
            route.Clear();
            if (!_queries.TryGetValue(asker, out Pending p))
            {
                if (!CanPlan) return RouteAnswer.None;
                p = Start(from, to, ladders, cart, -1, nearWithin, natural: natural);
                _queries[asker] = p;
            }
            if (!p.Handle.IsCompleted) return RouteAnswer.Waiting;
            _queries.Remove(asker);
            p.Handle.Complete();
            bool found = p.Result[WalkPlanJob.Found] != 0;
            if (found) for (int i = 0; i < p.Route.Length; i++) route.Add(p.Route[i]);
            if (found) logs = p.Result[WalkPlanJob.Logs];
            p.Dispose();
            return found ? RouteAnswer.Found : RouteAnswer.None;
        }

        /// <summary>
        /// A group's road is planned: the first one, and the group sets off (or does not, and says
        /// why: no way, or the logs its ladders need); or a new one past a cut, joined to the road
        /// walked so far. Null when all is well, else the reason. The group itself is not written
        /// (the caller does), unless it is dissolved.
        /// </summary>
        string Finish(Entity g, ref TravelGroup t, double now)
        {
            if (!_pending.TryGetValue(g, out Pending p)) return null;
            _pending.Remove(g);
            p.Handle.Complete();
            EntityManager em = EntityManager;
            bool found = p.Result[WalkPlanJob.Found] != 0;
            _plan.Clear();
            for (int i = 0; i < p.Route.Length; i++) _plan.Add(p.Route[i]);
            int tail = p.Tail;
            int3 nearest = new int3(p.Result[WalkPlanJob.NearestX], p.Result[WalkPlanJob.NearestY], p.Result[WalkPlanJob.NearestZ]);
            TakeVia(p); // EXTRA-2: os pontos achados e onde cada trecho acaba
            int planLogs = p.Result[WalkPlanJob.Logs]; // contadas no job, fora do quadro
            p.Dispose();
            VoxelWorldConfig config = _config.GetSingleton<VoxelWorldConfig>();
            LoadAnchors();
            if (tail < 0)
            {
                var members = new List<Entity>();
                foreach (TravelMember m in em.GetBuffer<TravelMember>(g)) members.Add(m.Member);
                bool cart = em.HasComponent<TravelCart>(g);
                string why = found ? null : cart && _viaFailedReason != WalkPlanJob.NoGround ? NoCartWay(g, t, nearest) : "sem caminho";
                NoRoute missing = found ? NoRoute.None
                    : cart && _viaFailedReason != WalkPlanJob.NoGround ? _barrierBridge ? NoRoute.Bridge : NoRoute.Ramp
                    : _viaPoints > 0 && _viaFailed > 0 && _viaFailedReason == WalkPlanJob.NoGround ? NoRoute.NoGround : NoRoute.NoWay;
                if (!found) why = StretchWhy(why); // EXTRA-2: o trecho que falhou
                if (found && t.Faction == TravelFaction.Village && !cart)
                {
                    int logs = planLogs;
                    if (logs > 0) TakeWood(g, members, logs, out why);
                }
                if (found && cart && !t.Homeward && TooWorn(g, t, out why))
                {
                    // EXTRA-8: a viagem gasta mais do que resta à carroça.
                    NotLeaving($"{Capital(CartCare.NameOf(em, em.GetComponentData<TravelCart>(g).Cart))} não partiu: {why}.", t.From, now);
                    Dissolve(g, setOff: false);
                    return why;
                }
                if (why != null)
                {
                    if (t.Faction == TravelFaction.Village && (!cart || !CartStopTold(g, t, why, missing, now)))
                        NotLeaving($"{(cart ? "A carroça" : "O grupo")} para {t.Destination} não partiu: {WhatToDo(why, missing)}.", cart ? CartBarrierCell(g, t.From) : t.From, now);
                    else UnityEngine.Debug.LogWarning($"[Travel] a group ({t.Faction}) for {t.Destination} did not set off: {why}");
                    if (cart) Carts.NoWay(em, em.GetComponentData<TravelCart>(g).Cart, why);
                    Dissolve(g, setOff: false);
                    return why;
                }
                DynamicBuffer<TravelStep> route = em.GetBuffer<TravelStep>(g);
                route.Clear();
                foreach (int3 c in _plan) route.Add(new TravelStep { Cell = c });
                ViaPlanned(g, 0, -1, 0); // EXTRA-2: onde cada ponto cai na rota
                route = em.GetBuffer<TravelStep>(g);
                // Where they leave from: the last cell of the route still in the live area they stand in, or the
                // foot (or the top) of its first new ladder, which only a group on the road puts up (Build).
                int depart = 0, wall = int.MaxValue;
                if (!TravelRules.OrcRoad(t.Faction) && !cart) { Tall(_plan); wall = Wall(last: false); }
                if (cart) ClearBarrier(em.GetComponentData<TravelCart>(g).Cart);
                route = em.GetBuffer<TravelStep>(g);
                var origin = new List<StreamAnchor>();
                Covering(t.From, config, origin, encounters: false);
                if (origin.Count > 0 && !TravelRules.OrcRoad(t.Faction) && !cart)
                    while (depart < wall && depart + 1 < _plan.Count && Covers(origin, _plan[depart + 1], config)) depart++;
                float speed = float.MaxValue;
                foreach (Entity m in members) speed = math.min(speed, TravelRules.SpeedOf(em, m));
                speed *= Marks.TravelFactor(em, members); // H3-4: someone travelled leads the way
                if (members.Count == 1 && !cart) Druids.TravelAsDeer(em, members[0]); // EXTRA-13: no automático
                // H4-5: o Druida em forma de cervo, viajando sozinho, vai a ×1,8 (fixado na partida).
                if (members.Count == 1 && !cart && Druids.Form(em, members[0]) == DruidForm.Deer) speed *= ForestRules.DeerWalk;
                t.Speed = speed;
                t.Progress = depart;
                t.Board = depart;
                t.State = TravelState.Going;
                t.Arrive = ArriveIndex(route, t, config, g);
                if (cart) PaceChanged(g);
                return null;
            }
            // A new road past a cut.
            t.Replanning = false;
            DynamicBuffer<TravelStep> road = em.GetBuffer<TravelStep>(g);
            int3 from = road[math.clamp(tail, 0, road.Length - 1)].Cell;
            // EXTRA-2: a volta mais rápida, pedida ao cumprir o recado. Sem rota livre (ou com escada que
            // pede mais tora do que levam), segue por onde veio, com a rota que já tem.
            bool home = t.Homeward && em.HasComponent<RouteFastReturn>(g);
            if (home && (!found || planLogs > WoodCarried(g)))
            {
                em.RemoveComponent<RouteFastReturn>(g);
                KeepOldRoad(g, ref t, config); // M-016: sem rota até o outro lugar, a volta de sempre
                return null;
            }
            if (found && _plan.Count > 0 && _plan[0].Equals(from))
            {
                // EXTRA-2: num corte com pontos, a rota nova vai só até o próximo ponto e o resto fica.
                if (!Spliced(g, ref t, tail)) return null;
                if (home) em.RemoveComponent<RouteFastReturn>(g);
                road = em.GetBuffer<TravelStep>(g);
                t.Blocked = false;
                t.NoWood = false;
                t.Building = false;
                t.Placed = t.Laid = 0;
                // The new road's ladders: wood enough with them, or the group stops (and turns back later).
                int logs = planLogs;
                int carried = WoodCarried(g);
                if (em.HasComponent<TravelCart>(g)) { PaceChanged(g); logs = 0; }
                if (logs > carried && t.Paid > 0) logs -= PaidAhead(g, tail, t.Paid);
                if (t.Faction == TravelFaction.Village && logs > carried)
                {
                    t.Blocked = t.NoWood = true;
                    t.Since = now;
                    ColonyLog.Post(em, $"O caminho mudou e a escada pede {logs} toras; o grupo leva {carried}. Parou.", MessageKind.Danger, from);
                }
                t.Arrive = ArriveIndex(em.GetBuffer<TravelStep>(g), t, config, g); // looked up again after the ladder count
                return null;
            }
            if (t.Blocked) return null;
            t.Blocked = true;
            t.Since = now;
            if (t.Faction == TravelFaction.Village)
                ColonyLog.Post(em, $"O caminho para {t.Destination} foi cortado e não há volta por perto: o grupo parou.", MessageKind.Danger, from);
            return null;
        }

        /// <summary>The route index the last in line stands at (where a new road starts from).</summary>
        int Tail(Entity g, in TravelGroup t) => TailOf(EntityManager, g, t.Progress);

        /// <summary>The route index the last in line stands at, the first being at progress.</summary>
        public static int TailOf(EntityManager em, Entity g, float progress)
        {
            if (!em.HasBuffer<TravelStep>(g) || !em.HasBuffer<TravelMember>(g)) return 0;
            int most = 0;
            foreach (TravelMember m in em.GetBuffer<TravelMember>(g)) most = math.max(most, m.Slot);
            return math.clamp((int)progress - most, 0, math.max(0, em.GetBuffer<TravelStep>(g).Length - 1));
        }

        public static int TailOf(EntityManager em, Entity g) =>
            em.HasComponent<TravelGroup>(g) ? TailOf(em, g, em.GetComponentData<TravelGroup>(g).Progress) : 0;

        /// <summary>Plans that are done are taken in; groups waiting for one (loaded from a save) get one started.</summary>
        void Plans(double now)
        {
            EntityManager em = EntityManager;
            if (_pending.Count > 0)
            {
                var done = new List<Entity>();
                foreach (var pair in _pending) if (pair.Value.Handle.IsCompleted) done.Add(pair.Key);
                foreach (Entity g in done)
                {
                    if (!em.Exists(g) || !em.HasComponent<TravelGroup>(g)) { Drop(g); continue; }
                    TravelGroup t = em.GetComponentData<TravelGroup>(g);
                    Finish(g, ref t, now);
                    if (em.Exists(g)) em.SetComponentData(g, t);
                }
            }
            using NativeArray<Entity> groups = _groups.ToEntityArray(Allocator.Temp);
            foreach (Entity g in groups)
            {
                if (_pending.ContainsKey(g)) continue;
                TravelGroup t = em.GetComponentData<TravelGroup>(g);
                if (t.State == TravelState.Planning) Schedule(g, t.From, t.To, t.Faction, -1);
                else if (t.Replanning && em.GetBuffer<TravelStep>(g).Length > 0)
                {
                    int tail = Tail(g, t);
                    Schedule(g, em.GetBuffer<TravelStep>(g)[tail].Cell, t.To, t.Faction, tail);
                }
            }
        }

        /// <summary>
        /// The logs the ladders on the way take, from the stock of the settlement they leave, carried
        /// by the members (a pile each, by those carrying nothing else). Not enough: no journey, and
        /// how many are missing. (With a cart, H2-2, the logs go on the cart instead.)
        /// Lacuna M-003: nada sai do estoque aqui; cada um anda até a pilha e pega a sua parte antes
        /// de ir para a estrada (TravelPacks; o que já está reservado por outro grupo não conta).
        /// </summary>
        bool TakeWood(Entity g, IReadOnlyList<Entity> members, int logs, out string why)
        {
            why = null;
            EntityManager em = EntityManager;
            Entity place = TravelPacks.PlaceOf(em, members[0]);
            int stock = TravelPacks.Free(em, Item.Log, place);
            if (stock < logs) { why = MissingLogs(logs - stock); return false; }
            int hands = 0;
            foreach (Entity m in members)
                if (em.HasComponent<Carrying>(m) && em.GetComponentData<Carrying>(m).Count == 0) hands += ItemCatalog.CarryLimit(Item.Log);
            if (hands < logs) { why = $"o grupo não leva as {logs} toras da escada (mãos livres para {hands})"; return false; }
            int left = logs;
            foreach (Entity m in members)
            {
                if (left == 0) break;
                if (!em.HasComponent<Carrying>(m) || em.GetComponentData<Carrying>(m).Count != 0) continue;
                int n = math.min(left, ItemCatalog.CarryLimit(Item.Log));
                TravelPacks.Add(em, g, m, place, Item.Log, n, PackInto.Hands);
                left -= n;
            }
            return true;
        }

        /// <summary>Logs the group has with it (in the members' hands; a cart's load joins with H2-2).</summary>
        int WoodCarried(Entity g)
        {
            EntityManager em = EntityManager;
            int logs = 0;
            foreach (TravelMember m in em.GetBuffer<TravelMember>(g))
                if (em.HasComponent<Carrying>(m.Member) && em.GetComponentData<Carrying>(m.Member).Item == Item.Log)
                    logs += em.GetComponentData<Carrying>(m.Member).Count;
            return logs;
        }

        /// <summary>One log for a ladder at a spot: logs lying there or a stockpile of the player's
        /// there first, then what the members carry (false when there is none).</summary>
        bool UseLog(Entity g, int3 at)
        {
            EntityManager em = EntityManager;
            using (var q = em.CreateEntityQuery(typeof(GroundItem)))
            using (var items = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in items)
                {
                    GroundItem item = em.GetComponentData<GroundItem>(e);
                    if (item.Item != Item.Log || item.Count <= 0 || item.ReservedBy != Entity.Null || !NearSite(item.Cell, at)) continue;
                    item.Count--;
                    if (item.Count == 0) em.DestroyEntity(e);
                    else em.SetComponentData(e, item);
                    return true;
                }
            using (var q = em.CreateEntityQuery(typeof(Stockpile), typeof(StockpileSlot)))
            using (var piles = q.ToEntityArray(Allocator.Temp))
                foreach (Entity p in piles)
                {
                    Stockpile pile = em.GetComponentData<Stockpile>(p);
                    int3 nearest = new int3(math.clamp(at.x, pile.Min.x, pile.Min.x + pile.Size.x - 1), pile.Min.y, math.clamp(at.z, pile.Min.z, pile.Min.z + pile.Size.y - 1));
                    if (!NearSite(nearest, at) || StockpileOps.Withdraw(em.GetBuffer<StockpileSlot>(p), Item.Log, 1) != 1) continue;
                    StockFlows.TakeFrom(em, p, Item.Log, FlowCause.Works, 1);
                    return true;
                }
            foreach (TravelMember m in em.GetBuffer<TravelMember>(g))
            {
                if (!em.HasComponent<Carrying>(m.Member)) continue;
                Carrying c = em.GetComponentData<Carrying>(m.Member);
                if (c.Item != Item.Log || c.Count <= 0) continue;
                c.Count--;
                if (c.Count == 0) c = new Carrying();
                em.SetComponentData(m.Member, c);
                return true;
            }
            return false;
        }

        /// <summary>Within reach of a ladder being put up: TravelRules.SiteReach across, MostLadder up or down.</summary>
        static bool NearSite(int3 cell, int3 at) =>
            math.cmax(math.abs(cell.xz - at.xz)) <= TravelRules.SiteReach && math.abs(cell.y - at.y) <= TravelRules.MostLadder;

        // ------------------------------------------------------------------ live areas

        static bool Live(AnchorKind kind) => kind == AnchorKind.Banner || kind == AnchorKind.OrcCamp || kind == AnchorKind.Outpost || kind == AnchorKind.Encounter;

        void LoadAnchors()
        {
            _anchors.Clear();
            Entity e = StreamAnchors.Ensure(EntityManager);
            foreach (StreamAnchor a in EntityManager.GetBuffer<StreamAnchor>(e, true))
                if (Live(a.Kind)) _anchors.Add(a);
        }

        static bool Covers(in StreamAnchor a, int3 cell, in VoxelWorldConfig config) =>
            math.cmax(math.abs(StreamAnchors.ColumnOf(cell, config) - a.Column)) <= a.Radius;

        static bool Covers(List<StreamAnchor> anchors, int3 cell, in VoxelWorldConfig config)
        {
            foreach (StreamAnchor a in anchors) if (Covers(a, cell, config)) return true;
            return false;
        }

        void Covering(int3 cell, in VoxelWorldConfig config, List<StreamAnchor> into, bool encounters)
        {
            into.Clear();
            foreach (StreamAnchor a in _anchors)
                if ((encounters || a.Kind != AnchorKind.Encounter) && Covers(a, cell, config)) into.Add(a);
        }

        bool SameArea(int3 a, int3 b, in VoxelWorldConfig config)
        {
            foreach (StreamAnchor anchor in _anchors)
                if (anchor.Kind != AnchorKind.Encounter && Covers(anchor, a, config) && Covers(anchor, b, config)) return true;
            return false;
        }

        readonly List<StreamAnchor> _destination = new List<StreamAnchor>();

        /// <summary>The first cell of the route, from where the group is, inside its destination's live area (the last when there is none).</summary>
        int ArriveIndex(DynamicBuffer<TravelStep> route, in TravelGroup t, in VoxelWorldConfig config, Entity g)
        {
            int last = route.Length - 1;
            if (EntityManager.HasComponent<TravelCart>(g)) return last; // a carroça vai até o fim da rota
            if (t.Errand == TravelErrand.Mend && !t.Homeward) return last; // EXTRA-8: até a carroça, pela estrada
            if (t.Errand == TravelErrand.Ambush && !t.Homeward) return last; // H2-3: o bando de estrada fica de tocaia no ponto, na estrada
            Covering(t.To, config, _destination, encounters: false);
            if (_destination.Count == 0) return last;
            int first = last;
            for (int i = math.clamp(math.max(t.Board, (int)t.Progress), 0, last); i <= last; i++)
                if (Covers(_destination, route[i].Cell, config)) { first = i; break; }
            if (!TravelRules.OrcRoad(t.Faction)) return PastWalls(route, first);
            if (t.Errand != TravelErrand.Raid && t.Errand != TravelErrand.Return) return first;
            // An orc band keeps to the road until near the village; orcs coming home, until by the totem.
            float reach = t.Errand == TravelErrand.Raid && !t.Homeward ? CampRules.EnterVillageReach : CampRules.EnterCampReach;
            while (first < last && math.distance((float3)route[first].Cell, (float3)t.To) > reach) first++;
            return first;
        }

        /// <summary>Is the cell in a live area on the way (not the destination's, not its own meeting)?</summary>
        bool OnTheWay(int3 cell, in TravelGroup t, in VoxelWorldConfig config)
        {
            Covering(t.To, config, _destination, encounters: false);
            foreach (StreamAnchor a in _anchors)
            {
                if (a.Owner == t.Meeting && a.Kind == AnchorKind.Encounter) continue;
                if (!Covers(a, cell, config)) continue;
                bool destination = false;
                foreach (StreamAnchor d in _destination) if (d.Owner == a.Owner && d.Kind == a.Kind) destination = true;
                if (!destination) return true;
            }
            return false;
        }

        // ------------------------------------------------------------------ the road

        protected override void OnUpdate()
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            Advance();
            WorstFrameMs = math.max(WorstFrameMs, clock.Elapsed.TotalMilliseconds);
        }

        double _barriersAt;

        void Advance()
        {
            EntityManager em = EntityManager;
            Entity stateEntity = _state.GetSingletonEntity();
            // Edits gathered until the next look at the roads (once a second).
            if (em.HasBuffer<TravelRoadEdit>(stateEntity))
            {
                DynamicBuffer<TravelRoadEdit> edits = em.GetBuffer<TravelRoadEdit>(stateEntity);
                foreach (TravelRoadEdit edit in edits) _changed.Add(edit.Cell.xz);
                if (Edited.Count > MostEdited) Edited.Clear();
                foreach (TravelRoadEdit edit in edits) Edited.Add(edit.Cell.xz);
                edits.Clear();
            }
            // H2-3: os de fora mortos na estrada somem agora.
            using (var dead = em.CreateEntityQuery(ComponentType.ReadOnly<NeighbourDead>())) if (!dead.IsEmpty) em.DestroyEntity(dead);
            for (int i = _orphans.Count - 1; i >= 0; i--)
                if (_orphans[i].Handle.IsCompleted) { _orphans[i].Dispose(); _orphans.RemoveAt(i); }
            double clockNow = em.HasComponent<WorldTime>(Colony.Ensure(em)) ? em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds : 0;
            if (_barriersAt > clockNow) _barriersAt = 0;
            if (!_changed.IsEmpty || clockNow - _barriersAt >= TravelRules.CheckEvery)
            {
                _barriersAt = clockNow;
                WatchBarriers(clockNow, _changed);
            }
            if (_groups.IsEmpty && _meetings.IsEmpty && !AnyHelp()) { _ordered.Clear(); _targets.Clear(); _changed.Clear(); return; }
            Entity colony = Colony.Ensure(em);
            Plans(em.GetComponentData<WorldTime>(colony).Seconds);
            float dt = em.GetComponentData<ColonyClock>(colony).DeltaTime(SystemAPI.Time.DeltaTime);
            if (dt <= 0f) return;
            WorldTime time = em.GetComponentData<WorldTime>(colony);
            double now = time.Seconds;
            _check -= dt;
            bool check = _check <= 0f;
            if (check) _check = TravelRules.CheckEvery;
            LoadAnchors();
            VoxelWorldConfig config = _config.GetSingleton<VoxelWorldConfig>();
            using NativeArray<Entity> groups = _groups.ToEntityArray(Allocator.Temp);
            foreach (Entity g in groups)
                if (em.Exists(g)) Step(g, dt, now, time.IsNight, check, _changed, config);
            if (check)
            {
                Meet(now, config);
                _changed.Clear();
            }
        }

        void Step(Entity g, float dt, double now, bool night, bool check, NativeHashSet<int2> changed, in VoxelWorldConfig config)
        {
            EntityManager em = EntityManager;
            // Members who died on the way leave it; nobody left, no group.
            DynamicBuffer<TravelMember> members = em.GetBuffer<TravelMember>(g);
            for (int i = members.Length - 1; i >= 0; i--)
                if (!em.Exists(members[i].Member)) members.RemoveAt(i);
            if (members.Length == 0) { Dissolve(g); return; }
            TravelGroup t = em.GetComponentData<TravelGroup>(g);
            if (t.State == TravelState.Meeting || t.State == TravelState.Planning) return; // the meeting runs it (Meet); a plan, Plans
            if (em.HasComponent<GroupHeld>(g)) return; // H4-7: o clã parado na luta de passagem (fora da estrada)
            int last = em.GetBuffer<TravelStep>(g).Length - 1;
            if (last < 0) { Dissolve(g); return; }

            // Joining the road: whoever reached the cell gets on it; the others are sent there. Someone
            // lying wounded is carried along, if anyone of the group is on their feet to carry them.
            int3 board = em.GetBuffer<TravelStep>(g)[math.clamp(t.Board, 0, last)].Cell;
            bool carried = false;
            foreach (TravelMember m in em.GetBuffer<TravelMember>(g))
                if (!em.HasComponent<KnockedOut>(m.Member)) carried = true;
            bool waiting = false;
            bool escaping = em.HasComponent<Escaping>(g); // EXTRA-4: largaram a luta e andam até a estrada
            // Lacunas M-003 a M-005: quem ainda tem o que buscar no estoque vai à pilha antes da estrada.
            if (em.HasBuffer<TravelPack>(g))
            {
                TravelPacks.Forget(em, g);
                string giveUp = t.Faction == TravelFaction.Village ? TravelPacks.GiveUp(em, g, now) : null;
                if (giveUp != null)
                {
                    ColonyLog.Post(em, $"O grupo para {t.Destination} não partiu: {giveUp}.", MessageKind.Danger, board);
                    Dissolve(g, setOff: false);
                    return;
                }
            }
            for (int i = 0; i < em.GetBuffer<TravelMember>(g).Length; i++)
            {
                TravelMember m = em.GetBuffer<TravelMember>(g)[i];
                if (m.Stage != TravelStage.ToStart) continue;
                if (escaping && FleeStep(g, i, out bool gone))
                {
                    if (gone) i--;
                    else if (em.GetBuffer<TravelMember>(g)[i].Stage == TravelStage.ToStart) waiting = true;
                    continue;
                }
                if (TravelPacks.Packing(em, g, m.Member))
                {
                    waiting = true;
                    if (Held(g, i, t, now, board)) return;
                    if (check) World.GetExistingSystemManaged<VillagerSystem>()?.OrderPack(m.Member);
                    continue;
                }
                // H2-3: os de fora da caravana vizinha não recebem ordem de andar: voltam à estrada direto.
                if (AtBoard(m.Member, board) || (carried && em.HasComponent<KnockedOut>(m.Member)) || em.HasComponent<NeighbourFolk>(m.Member))
                {
                    GetOn(g, i);
                    continue;
                }
                waiting = true;
                if (Held(g, i, t, now, board)) return;
                if (check && Board(g, t, m.Member, now)) return; // sem saída: o grupo desistiu
            }
            if (escaping && em.GetBuffer<TravelMember>(g).Length == 0) { Dissolve(g); return; } // todos caíram na saída
            if (escaping && waiting && em.HasComponent<TravelCart>(g)) { CartFollows(g); return; }
            if (waiting) { Place(g, t); return; }
            if (escaping) em.RemoveComponent<Escaping>(g);
            if (t.Rejoin)
            {
                // Everyone is back on the road past the area (or the meeting): on from there.
                t.Progress = t.Board;
                t.Rejoin = false;
                t.Meeting = Entity.Null;
            }
            if (t.Entry >= 0)
            {
                // Coming into a live area on the way: off the road once its ground is loaded.
                if (TryGetOff(g, t, em.GetBuffer<TravelStep>(g)[t.Entry].Cell, TravelStage.ToStart))
                {
                    t.Entry = -1;
                    t.Rejoin = true;
                }
                em.SetComponentData(g, t);
                return;
            }

            if (em.HasComponent<TravelCart>(g))
            {
                long began = System.Diagnostics.Stopwatch.GetTimestamp();
                if (check) Restrain(g);
                bool down = BrokenDown(g, ref t, dt, now, config);
                WearMs += Elapsed(began);
                if (down)
                {
                    // EXTRA-8: parada na estrada; quem está com ela come e dorme como sempre.
                    if (check) Needs(g, ref t, now, night);
                    em.SetComponentData(g, t);
                    Place(g, t);
                    return;
                }
            }
            if (t.Recalled)
            {
                t.Recalled = false;
                TurnBack(g, ref t, "a vila", config);
            }
            if (t.Homeward && em.HasComponent<RecallFast>(g)) FastHome(g, ref t); // EXTRA-4: a volta mais rápida
            if (check)
            {
                if (TravelRules.ToTheCamp(t.Errand) && !t.Homeward && !Defense.CampStands(em, t.Errand == TravelErrand.Assault && CampAssaults.Has(em, out _, out CampAssault assault) ? assault.CampId : t.Errand == TravelErrand.Tribute ? Governance.Of(em).TributeCamp : 0))
                {
                    ColonyLog.Post(em, "O acampamento orc não existe mais. O grupo volta para a vila.", MessageKind.Villager);
                    TurnBack(g, ref t, "a vila", config);
                }
                if (PostGone(g, t, out string gone))
                {
                    ColonyLog.Post(em, $"{gone} não existe mais. O grupo a caminho volta.", MessageKind.Villager, t.To);
                    TurnBack(g, ref t, BackTo(t.From), config); // M-002
                }
                SeekRefuge(g, ref t); // M-016
                Needs(g, ref t, now, night);
                Edits(g, ref t, changed, now, config);
                if (t.Blocked && now - t.Since >= (em.HasComponent<TravelCart>(g) ? CartRules.BlockedPatience : TravelRules.BlockedPatience))
                {
                    if (t.Faction == TravelFaction.Village) ColonyLog.Post(em, "Sem caminho há meio dia: o grupo desistiu e volta.", MessageKind.Danger, em.GetBuffer<TravelStep>(g)[(int)t.Progress].Cell);
                    TurnBack(g, ref t, t.Faction == TravelFaction.Orcs ? "o acampamento" : "a vila", config);
                }
                t.Arrive = ArriveIndex(em.GetBuffer<TravelStep>(g), t, config, g);
            }
            last = em.GetBuffer<TravelStep>(g).Length - 1;
            bool cart = em.HasComponent<TravelCart>(g);
            if (!t.Asleep && !t.Blocked && now >= t.MealUntil)
            {
                if (cart) Open(g, ref t, dt, now);
                else Build(g, ref t, dt, now);
            }
            bool stopped = t.Asleep || t.Blocked || t.Building || t.Replanning || now < t.MealUntil || (cart && CartHeld(g, now))
                || (t.Faction == TravelFaction.Village && Frost.HoldsGroup(em, g, t.Progress, now)); // H4-3: a nevasca
            t.State = stopped ? TravelState.Stopped : TravelState.Going;
            int before = (int)t.Progress;
            if (!stopped) t.Progress = cart ? AdvanceCart(g, t.Progress, dt) : Advance(em.GetBuffer<TravelStep>(g), t.Progress, t.Speed * dt);
            int lead = (int)t.Progress;
            if (lead != before && t.Faction == TravelFaction.Village) Tread(g, before, lead); // a trilha pisada (H2-2)
            if (lead != before && RivalTurnsBack(g, ref t, lead, config))
            {
                // H3-2: a patrulha de uma vila rival manda de volta quem entra na área de interesse dela.
                em.SetComponentData(g, t);
                Place(g, t);
                return;
            }

            if (lead >= t.Arrive)
            {
                t.Progress = math.min(t.Progress, t.Arrive);
                if (t.Errand == TravelErrand.Expedition && !t.Homeward)
                {
                    // H2-6: a expedição explora meio dia no destino, na estrada, e volta.
                    if (Journeys.Explore(em, g, now)) TurnHome(g, ref t, "a vila", config);
                    em.SetComponentData(g, t);
                    Place(g, t);
                    return;
                }
                if (MendThere(g, ref t, dt, now, config))
                {
                    // EXTRA-8: o Engenheiro conserta a carroça ali e volta.
                    if (!em.Exists(g)) return;
                    em.SetComponentData(g, t);
                    Place(g, t);
                    return;
                }
                if (EmissaryThere(g, ref t, now, config))
                {
                    // H3-2: o emissário fala com a vila vizinha e volta.
                    em.SetComponentData(g, t);
                    Place(g, t);
                    return;
                }
                if (Waits(g, ref t, now))
                {
                    // O bando de estrada fica de tocaia no fim da rota (H2-3).
                    em.SetComponentData(g, t);
                    Place(g, t);
                    return;
                }
                if (cart && CartThere(g, ref t, dt, now, config))
                {
                    if (!em.Exists(g)) return;
                    em.SetComponentData(g, t);
                    Place(g, t);
                    return;
                }
                em.SetComponentData(g, t);
                Arrive(g, t);
                return;
            }
            // A carroça e a caravana vizinha (H2-3) ficam na estrada ao passar por outra área viva.
            if (lead != before && lead > t.Board && !TravelRules.OrcRoad(t.Faction) && !cart && !em.HasComponent<NeighbourCaravan>(g))
            {
                DynamicBuffer<TravelStep> route = em.GetBuffer<TravelStep>(g);
                bool through = OnTheWay(route[lead].Cell, t, config);
                // Only as far as the next new ladder, and not at all right at one: it is put up from the road (Build).
                int wall = through ? NextWall(g, lead) : int.MaxValue;
                route = em.GetBuffer<TravelStep>(g);
                if (through && wall > lead)
                {
                    // A live area on the way: walk through it in the world, back on the road past it.
                    int exit = lead;
                    while (exit < wall && exit + 1 < t.Arrive && OnTheWay(route[exit + 1].Cell, t, config)) exit++;
                    if (exit < wall && exit + 1 >= t.Arrive)
                    {
                        // It runs into the destination's: this is the arrival.
                        t.Arrive = lead;
                        em.SetComponentData(g, t);
                        if (t.Errand is TravelErrand.Expedition or TravelErrand.Embassy && !t.Homeward) { Place(g, t); return; } // H2-6: explora antes; H3-2: o emissário fala lá
                        Arrive(g, t);
                        return;
                    }
                    t.Entry = lead;
                    t.Board = exit;
                    t.Progress = lead;
                    if (TryGetOff(g, t, route[lead].Cell, TravelStage.ToStart))
                    {
                        t.Entry = -1;
                        t.Rejoin = true;
                    }
                    em.SetComponentData(g, t);
                    return;
                }
            }
            em.SetComponentData(g, t);
            Place(g, t);
        }

        /// <summary>Along the route by so many blocks: a staircase of single steps is walked as the
        /// diagonal it stands for (Travel.StepLength).</summary>
        static float Advance(DynamicBuffer<TravelStep> route, float progress, float blocks)
        {
            int last = route.Length - 1;
            while (blocks > 0f && progress < last)
            {
                int i = (int)progress;
                float length = Travel.StepLength(route[math.max(i - 1, 0)].Cell, route[i].Cell, route[i + 1].Cell, route[math.min(i + 2, last)].Cell);
                float left = (i + 1 - progress) * length;
                if (blocks < left) return progress + blocks / length;
                blocks -= left;
                progress = i + 1;
            }
            return math.min(progress, last);
        }

        /// <summary>
        /// The step ahead is a wall: its ladder is put up before anyone climbs it, a block at a time
        /// (LadderSecondsPerBlock, shared among those on their feet), from the side they come from
        /// (bottom up from below, top down from above). Cells already ladder cost nothing; a log
        /// goes on every LadderBlocksPerLog new blocks. No wood left: the group stops, says so, and
        /// turns back after half a day (as on a cut road). The blocks are world edits, kept like
        /// any other (in the deltas where nothing is loaded), so the ladder stays for whoever comes.
        /// </summary>
        void Build(Entity g, ref TravelGroup t, float dt, double now)
        {
            EntityManager em = EntityManager;
            DynamicBuffer<TravelStep> route = em.GetBuffer<TravelStep>(g);
            int i = (int)t.Progress;
            // Only those who build put up ladders (not the orcs, F-001: their road has no wall).
            if (!TravelRules.BuildsLadders(t.Faction) || i + 1 >= route.Length || math.abs(route[i + 1].Cell.y - route[i].Cell.y) <= CharacterScale.MaxClimb)
            {
                t.Building = false;
                return;
            }
            int3 a = route[i].Cell, b = route[i + 1].Cell;
            if (!CanPlan) return;
            EntityManager.CompleteAllTrackedJobs();
            CartSurface surface = Surface();
            if (!t.Building)
            {
                if (surface.LadderBlocks(a, b) <= 0) return; // standing already (or no room: walked as planned)
                t.Building = true;
                t.Placed = t.Laid = 0;
                t.Work = 0f;
            }
            t.Progress = i; // nobody climbs before it is up
            int standing = 0;
            foreach (TravelMember m in em.GetBuffer<TravelMember>(g))
                if (m.Stage == TravelStage.OnRoad && !em.HasComponent<KnockedOut>(m.Member)) standing++;
            if (standing == 0) return;
            t.Work += dt * standing;
            bool up = a.y < b.y;
            int3 low = up ? a : b, high = up ? b : a;
            int count = high.y - low.y + 1;
            while (t.Placed < count)
            {
                int y = up ? low.y + t.Placed : high.y - t.Placed;
                int3 cell = new int3(low.x, y, low.z);
                if (surface.BlockOf(cell) == BlockIds.Ladder) { t.Placed++; continue; }
                if (t.Work < TravelRules.LadderSecondsPerBlock) return;
                if (t.Faction == TravelFaction.Village && t.Paid <= 0 && !UseLog(g, cell))
                {
                    t.Building = false;
                    t.Blocked = t.NoWood = true;
                    t.Since = now;
                    ColonyLog.Post(em, $"A madeira da escada acabou a caminho de {t.Destination}: o grupo parou.", MessageKind.Danger, cell);
                    return;
                }
                t.Work -= TravelRules.LadderSecondsPerBlock;
                VoxelWorldBootstrap.RequestEdit(em, cell, BlockIds.Ladder);
                t.Paid = t.Paid > 0 ? t.Paid - 1 : TravelRules.LadderBlocksPerLog - 1;
                t.Laid++;
                t.Placed++;
            }
            t.Building = false;
            t.Placed = t.Laid = 0;
            t.Work = 0f;
        }

        /// <summary>Has a member walking to the road reached where it joins (or the spot they were sent to)?</summary>
        bool AtBoard(Entity member, int3 board)
        {
            float3 at = Travel.PositionOf(EntityManager, member);
            // Também pela célula em que está: um orc fora do meio da sua, na diagonal da entrada, já não
            // tem para onde andar (GoTo chega às células em volta) e o grupo o esperaria para sempre.
            float2 middle = math.floor(at.xz) + 0.5f;
            bool Near(int3 cell) => math.min(math.distance(at.xz, VillagerBody.Centre(cell).xz), math.distance(middle, VillagerBody.Centre(cell).xz)) <= TravelRules.BoardReach
                && math.abs(at.y - cell.y) <= CharacterScale.MaxClimb + 0.5f;
            return Near(board) || (_targets.TryGetValue(member, out var sent) && sent.Board.Equals(board) && Near(sent.Target));
        }

        /// <summary>A member steps on the road: out of the world, no anchor, placed by the group.</summary>
        void GetOn(Entity g, int index)
        {
            EntityManager em = EntityManager;
            DynamicBuffer<TravelMember> members = em.GetBuffer<TravelMember>(g);
            TravelMember m = members[index];
            m.Stage = TravelStage.OnRoad;
            members[index] = m;
            _ordered.Remove(m.Member);
            _targets.Remove(m.Member);
            Boarded(m.Member);
            if (em.HasComponent<Travelling>(m.Member)) em.SetComponentData(m.Member, new Travelling { Group = g, Slot = m.Slot });
            else em.AddComponentData(m.Member, new Travelling { Group = g, Slot = m.Slot });
            if (em.HasComponent<PathState>(m.Member)) em.SetComponentData(m.Member, new PathState());
            if (em.HasComponent<VillagerBody>(m.Member))
            {
                VillagerBody body = em.GetComponentData<VillagerBody>(m.Member);
                body.Sleeping = body.Working = false;
                em.SetComponentData(m.Member, body);
            }
            if (em.HasComponent<Raider>(m.Member))
            {
                Raider r = em.GetComponentData<Raider>(m.Member);
                r.HasPath = false;
                r.Moving = false;
                em.SetComponentData(m.Member, r);
            }
        }

        /// <summary>A member steps off the road into the world at a cell (or near it), walking on as told.</summary>
        void GetOff(Entity g, int index, int3 cell, TravelStage stage)
        {
            EntityManager em = EntityManager;
            DynamicBuffer<TravelMember> members = em.GetBuffer<TravelMember>(g);
            TravelMember m = members[index];
            m.Stage = stage;
            members[index] = m;
            if (em.HasComponent<Travelling>(m.Member)) em.RemoveComponent<Travelling>(m.Member);
            VoxelReader reader = VoxelReader.Create(em);
            int3 feet = cell;
            if (reader.IsLoaded(cell) && !Nav.IsStandable(ref reader, cell) && Nav.TryStandNear(ref reader, cell.xz, cell.y, 4, out int3 near)) feet = near;
            feet = OwnCell(ref reader, feet);
            if (em.HasComponent<VillagerBody>(m.Member))
            {
                VillagerBody body = em.GetComponentData<VillagerBody>(m.Member);
                body.Position = VillagerBody.Centre(feet);
                body.Sleeping = false;
                em.SetComponentData(m.Member, body);
                em.SetComponentData(m.Member, new PathState());
            }
            if (em.HasComponent<Raider>(m.Member))
            {
                Raider r = em.GetComponentData<Raider>(m.Member);
                r.Position = VillagerBody.Centre(feet);
                r.HasPath = false;
                r.Next = 0;
                em.SetComponentData(m.Member, r);
                em.GetBuffer<RaiderStep>(m.Member).Clear();
            }
        }

        /// <summary>Everyone on the road steps off at a cell, once its ground is loaded. True when they did.</summary>
        bool TryGetOff(Entity g, in TravelGroup t, int3 cell, TravelStage stage)
        {
            EntityManager em = EntityManager;
            VoxelReader reader = VoxelReader.Create(em);
            if (!reader.IsLoaded(cell)) { Place(g, t); return false; }
            _landed.Clear();
            for (int i = 0; i < em.GetBuffer<TravelMember>(g).Length; i++)
                if (em.GetBuffer<TravelMember>(g)[i].Stage == TravelStage.OnRoad) GetOff(g, i, cell, stage);
            return true;
        }

        /// <summary>A villager walking to where the group joins the road is told (again) to go there,
        /// unless busy eating or asleep (then later). Orcs are steered by the raid system.</summary>
        void SendTo(Entity member, int3 cell, double now)
        {
            EntityManager em = EntityManager;
            if (!em.HasComponent<VillagerTask>(member)) return;
            VillagerTask task = em.GetComponentData<VillagerTask>(member);
            int3 target = cell;
            if (_targets.TryGetValue(member, out var sent) && sent.Board.Equals(cell)) target = sent.Target;
            else
            {
                // The road's cell as the villagers' own paths see it (an object or a ladder there: beside it).
                VoxelReader reader = VoxelReader.Create(em);
                if (reader.IsLoaded(cell) && !Nav.IsStandable(ref reader, cell) && Nav.TryStandNear(ref reader, cell.xz, cell.y, 3, out int3 near)) target = near;
                _targets[member] = (cell, target);
            }
            if (task.Kind == TaskKind.MoveOrder && task.Target.Equals(target)) return;
            if (task.Kind is TaskKind.Eat or TaskKind.Sleep or TaskKind.Craft or TaskKind.TendStall or TaskKind.HelpUp) return;
            if (_ordered.TryGetValue(member, out double at) && now - at < TravelRules.ReorderSeconds) return;
            _ordered[member] = now;
            World.GetExistingSystemManaged<VillagerSystem>()?.OrderMove(member, target, quiet: true);
        }

        /// <summary>Members on the road where their place in the line is.</summary>
        void Place(Entity g, in TravelGroup t)
        {
            EntityManager em = EntityManager;
            DynamicBuffer<TravelStep> route = em.GetBuffer<TravelStep>(g);
            int last = route.Length - 1;
            if (last < 0) return;
            if (em.HasComponent<TravelCart>(g)) PlaceCart(g, t);
            route = em.GetBuffer<TravelStep>(g);
            foreach (TravelMember m in em.GetBuffer<TravelMember>(g))
            {
                if (m.Stage != TravelStage.OnRoad || !em.Exists(m.Member)) continue;
                float at = math.clamp(t.Progress - m.Slot, 0f, last);
                int i = (int)at;
                int j = math.min(i + 1, last);
                float3 a = VillagerBody.Centre(route[i].Cell), b = VillagerBody.Centre(route[j].Cell);
                float3 p = math.lerp(a, b, at - i);
                float heading = math.lengthsq((b - a).xz) > 1e-6f ? math.atan2(b.x - a.x, b.z - a.z) : float.NaN;
                if (em.HasComponent<VillagerBody>(m.Member))
                {
                    VillagerBody body = em.GetComponentData<VillagerBody>(m.Member);
                    bool moving = !t.Asleep && math.distancesq(body.Position, p) > 1e-8f;
                    if (moving) body.Walk += math.distance(body.Position, p) * 3.4f;
                    body.Position = p;
                    if (!float.IsNaN(heading)) body.Heading = heading;
                    body.Sleeping = t.Asleep;
                    em.SetComponentData(m.Member, body);
                }
                else if (em.HasComponent<Raider>(m.Member))
                {
                    Raider r = em.GetComponentData<Raider>(m.Member);
                    r.Moving = math.distancesq(r.Position, p) > 1e-8f;
                    if (r.Moving) r.Stride += math.distance(r.Position, p) * 3.4f;
                    r.Position = p;
                    if (!float.IsNaN(heading)) r.Heading = heading;
                    em.SetComponentData(m.Member, r);
                }
            }
        }

        /// <summary>At the destination's area: everyone comes out at its first cell and walks on to
        /// the destination; the group is done.</summary>
        void Arrive(Entity g, in TravelGroup t)
        {
            EntityManager em = EntityManager;
            int3 cell = em.GetBuffer<TravelStep>(g)[math.clamp(t.Arrive, 0, em.GetBuffer<TravelStep>(g).Length - 1)].Cell;
            // Ground kept by an anchor is waited for; a spot no anchor keeps loads round whoever arrives.
            VoxelWorldConfig config = _config.GetSingleton<VoxelWorldConfig>();
            if (Covers(_anchors, cell, config) && !TryGetOff(g, t, cell, TravelStage.Afoot)) return;
            _landed.Clear();
            for (int i = 0; i < em.GetBuffer<TravelMember>(g).Length; i++)
                if (em.GetBuffer<TravelMember>(g)[i].Stage == TravelStage.OnRoad) GetOff(g, i, cell, TravelStage.Afoot);
            if (CaravanArrives(g, cell)) return; // H2-3: a caravana vizinha chegou (a visita, como hoje)
            if (DiplomacyArrives(g, cell)) return; // H3-2: o enviado vizinho; os guardas aliados de volta em casa
            var walkers = new List<Entity>();
            foreach (TravelMember m in em.GetBuffer<TravelMember>(g)) walkers.Add(m.Member);
            if (em.HasComponent<TravelCart>(g)) CartHome(g, t, cell);
            KeepReturn(g, t, walkers); // EXTRA-2: quem chegou por pontos volta por eles
            Frost.UnpackTent(em, g, cell); // H4-3: a tenda fica onde o grupo chegou
            VillagerSystem villagers = World.GetExistingSystemManaged<VillagerSystem>();
            foreach (Entity m in walkers)
            {
                if (!em.Exists(m)) continue;
                if (em.HasComponent<OnJourney>(m)) em.RemoveComponent<OnJourney>(m);
                if (em.HasComponent<Villager>(m) && villagers != null && !cell.Equals(t.To)) villagers.OrderMove(m, t.To);
            }
            em.DestroyEntity(g);
        }

        /// <summary>The group is no more (everyone gone): marks off whoever is left, and away.</summary>
        /// <summary>
        /// Alguém do grupo, ainda antes de partir, impedido de ir (de cama com febre, com os orcs, caído):
        /// conta desde quando e, passado PackRules.GiveUpSeconds, desfaz o grupo com o motivo no diário
        /// (true) e solta o que ele reservou. Comer e dormir não contam.
        /// </summary>
        bool Held(Entity g, int index, in TravelGroup t, double now, int3 board)
        {
            EntityManager em = EntityManager;
            if (t.Faction != TravelFaction.Village || t.Rejoin || em.HasComponent<TravelCart>(g)) return false;
            TravelMember m = em.GetBuffer<TravelMember>(g)[index];
            string why = TravelPacks.HeldBy(em, m.Member);
            double since = why == null ? 0 : m.HeldSince > 0 ? m.HeldSince : now;
            if (since != m.HeldSince)
            {
                m.HeldSince = since;
                DynamicBuffer<TravelMember> list = em.GetBuffer<TravelMember>(g);
                list[index] = m;
            }
            if (why == null || now - since < PackRules.GiveUpSeconds) return false;
            ColonyLog.Post(em, $"O grupo para {t.Destination} não partiu: {em.GetComponentData<Villager>(m.Member).Name} {why}.", MessageKind.Danger, board, m.Member);
            Dissolve(g, setOff: false);
            return true;
        }

        /// <param name="setOff">Falso: o grupo desistiu antes de partir (mesmo com alguém já à espera no começo da
        /// estrada), e o que já tinham buscado fica com quem buscou, no chão, para o estoque.</param>
        void Dissolve(Entity g, bool setOff = true)
        {
            EntityManager em = EntityManager;
            Drop(g);
            // O ataque que não saiu acaba aqui: sem isto, um grupo desfeito contava como chegado ao acampamento.
            if (!setOff && em.GetComponentData<TravelGroup>(g).Errand == TravelErrand.Assault) CampAssaults.CallOff(em);
            if (em.HasComponent<TravelCart>(g)) CartStops(g, setOff);
            DropRepair(g, setOff); // EXTRA-8
            if (setOff && em.GetBuffer<TravelStep>(g).Length > 0)
                Frost.UnpackTent(em, g, em.GetBuffer<TravelStep>(g)[math.clamp((int)em.GetComponentData<TravelGroup>(g).Progress, 0, em.GetBuffer<TravelStep>(g).Length - 1)].Cell); // H4-3
            else if (em.HasComponent<TravelTent>(g))
            {
                // Ainda não partiu: a tenda já buscada fica aos pés de quem a trouxe.
                Entity carrier = Entity.Null;
                foreach (TravelMember m in em.GetBuffer<TravelMember>(g))
                    if (carrier == Entity.Null && em.Exists(m.Member) && em.HasComponent<VillagerBody>(m.Member)) carrier = m.Member;
                if (carrier != Entity.Null) Frost.UnpackTent(em, g, em.GetComponentData<VillagerBody>(carrier).Feet);
            }
            bool expedition = em.GetComponentData<TravelGroup>(g).Errand == TravelErrand.Expedition;
            var left = new List<Entity>();
            foreach (TravelMember m in em.GetBuffer<TravelMember>(g)) left.Add(m.Member);
            foreach (Entity m in left)
            {
                if (!em.Exists(m)) continue;
                if (expedition && !setOff) TravelPacks.Unpack(em, m); // não partiu: as provisões voltam
                if (em.HasComponent<Travelling>(m)) em.RemoveComponent<Travelling>(m);
                if (em.HasComponent<OnJourney>(m)) em.RemoveComponent<OnJourney>(m);
            }
            em.DestroyEntity(g);
        }

        /// <summary>
        /// Back the way it came, from where it is (the player called it back, the errand is
        /// settled, the destination is gone, the road stayed cut). Everyone keeps their spot.
        /// </summary>
        void TurnBack(Entity g, ref TravelGroup t, string destination, in VoxelWorldConfig config)
        {
            EntityManager em = EntityManager;
            DynamicBuffer<TravelStep> route = em.GetBuffer<TravelStep>(g);
            int lead = math.clamp((int)t.Progress, 0, route.Length - 1);
            var back = new NativeArray<TravelStep>(lead + 1, Allocator.Temp);
            for (int i = 0; i <= lead; i++) back[i] = route[lead - i];
            route.Clear();
            route.AddRange(back);
            back.Dispose();
            ViaTurned(g, lead); // EXTRA-2: os pontos passados, agora em ordem inversa
            int most = 0;
            DynamicBuffer<TravelMember> members = em.GetBuffer<TravelMember>(g);
            foreach (TravelMember m in members) most = math.max(most, m.Slot);
            for (int i = 0; i < members.Length; i++)
            {
                TravelMember m = members[i];
                m.Slot = most - m.Slot;
                members[i] = m;
                if (em.HasComponent<Travelling>(m.Member)) em.SetComponentData(m.Member, new Travelling { Group = g, Slot = m.Slot });
            }
            route = em.GetBuffer<TravelStep>(g);
            t.To = t.From;
            t.From = route[0].Cell;
            t.Progress = most;
            t.Board = math.min(most, route.Length - 1);
            t.Entry = -1;
            t.Blocked = false;
            t.NoWood = false;
            t.Building = false;
            t.Placed = t.Laid = 0;
            t.Work = 0f;
            t.Homeward = true;
            t.Destination = Travel.Label(destination);
            t.Arrive = ArriveIndex(route, t, config, g);
            if (em.HasComponent<TravelCart>(g)) PaceChanged(g);
        }

        // ------------------------------------------------------------------ needs on the road

        /// <summary>
        /// Nobody stops alone: the group sleeps when the average energy is under the sleep line or
        /// more than half are under their own, and wakes as a villager in bed would (on the
        /// average); it eats when the average food is under the eating line, sharing what everyone
        /// carries, the hungriest first, until each is full or it runs out.
        /// </summary>
        void Needs(Entity g, ref TravelGroup t, double now, bool night)
        {
            EntityManager em = EntityManager;
            var people = new List<Entity>();
            foreach (TravelMember m in em.GetBuffer<TravelMember>(g))
                if (m.Stage == TravelStage.OnRoad && em.HasComponent<VillagerNeeds>(m.Member)) people.Add(m.Member);
            if (people.Count == 0) return;
            float food = 0f, eat = 0f, energy = 0f, sleep = 0f;
            int tired = 0;
            foreach (Entity v in people)
            {
                VillagerNeeds n = em.GetComponentData<VillagerNeeds>(v);
                float below = VillagerRules.SleepBelow(em, v);
                food += n.Food;
                eat += VillagerRules.EatBelow(em, v);
                energy += n.Energy;
                sleep += below;
                if (n.Energy < below) tired++;
            }
            food /= people.Count; eat /= people.Count; energy /= people.Count; sleep /= people.Count;
            if (t.Asleep)
            {
                if (energy >= TravelRules.WakeFull || (!night && energy > TravelRules.WakeByDay)) t.Asleep = false;
            }
            else if (energy < sleep || tired * 2 > people.Count)
            {
                t.Asleep = true;
                t.MealUntil = 0;
                // H3-2: perto de uma vila amiga, dorme lá, como em cama (1 moeda por pessoa).
                if (Lodging(g, t, people)) foreach (Entity v in people) if (em.HasBuffer<Thought>(v)) Thoughts.Add(em, v, ThoughtKind.SleptInBed, now);
            }
            foreach (Entity v in people)
            {
                VillagerBody body = em.GetComponentData<VillagerBody>(v);
                if (body.Sleeping == t.Asleep) continue;
                body.Sleeping = t.Asleep;
                em.SetComponentData(v, body);
            }
            if (t.Asleep || now < t.MealUntil || food >= eat) return;
            if (Lodging(g, t, people))
            {
                // H3-2: perto de uma vila amiga, come lá, sem gastar provisão.
                foreach (Entity v in people)
                {
                    VillagerNeeds n = em.GetComponentData<VillagerNeeds>(v);
                    n.Food = 1f;
                    em.SetComponentData(v, n);
                }
                t.MealUntil = now + TravelRules.MealSeconds;
                return;
            }
            if (Share(people)) t.MealUntil = now + TravelRules.MealSeconds;
        }

        /// <summary>What the members carry, eaten together: one piece at a time to whoever is hungriest
        /// and not yet full. False when there was nothing to eat.</summary>
        bool Share(List<Entity> people)
        {
            EntityManager em = EntityManager;
            bool ate = false, rationing = Governance.DecreeOn(em, Decree.Rationing); // H3-3: o Racionamento vale na estrada também
            for (int guard = 0; guard < 256; guard++)
            {
                Entity hungriest = Entity.Null;
                float least = 1f;
                foreach (Entity v in people)
                {
                    float f = em.GetComponentData<VillagerNeeds>(v).Food;
                    if (f < least) { least = f; hungriest = v; }
                }
                if (hungriest == Entity.Null || !TakeFood(people, out Item item, out Entity from)) break;
                VillagerNeeds n = em.GetComponentData<VillagerNeeds>(hungriest);
                // Ofícios: a refeição de qualidade do farnel vale quando se come.
                n.Food = math.min(1f, n.Food + ItemCatalog.FoodValue(item) * Governance.MealFactor(rationing && Governance.OfVillage(em, hungriest)) * (from == Entity.Null ? 1f : CraftQualities.Effect(Pieces.Use(em, from, item))));
                em.SetComponentData(hungriest, n);
                ate = true;
            }
            return ate;
        }

        bool TakeFood(List<Entity> people, out Item item, out Entity from)
        {
            EntityManager em = EntityManager;
            from = Entity.Null;
            foreach (Entity v in people)
            {
                from = v;
                if (em.HasComponent<Lunch>(v))
                {
                    Lunch lunch = em.GetComponentData<Lunch>(v);
                    if (lunch.Count > 0 && ItemCatalog.IsFood(lunch.Food))
                    {
                        item = lunch.Food;
                        lunch.Count--;
                        em.SetComponentData(v, lunch);
                        return true;
                    }
                }
                if (em.HasComponent<Carrying>(v))
                {
                    Carrying c = em.GetComponentData<Carrying>(v);
                    if (c.Count > 0 && ItemCatalog.IsFood(c.Item))
                    {
                        item = c.Item;
                        c.Count--;
                        em.SetComponentData(v, c);
                        return true;
                    }
                }
            }
            from = Entity.Null;
            return TakeCartFood(people, out item); // a frente de obra come do que leva na carroça
        }

        // ------------------------------------------------------------------ cut roads

        /// <summary>An edit on the road ahead that leaves it unwalkable: planned again from the last
        /// in line; no way round, the group stops and says so (and tries again at the next edit).</summary>
        void Edits(Entity g, ref TravelGroup t, NativeHashSet<int2> changed, double now, in VoxelWorldConfig config)
        {
            if (changed.IsEmpty) return;
            EntityManager em = EntityManager;
            DynamicBuffer<TravelStep> route = em.GetBuffer<TravelStep>(g);
            int most = 0;
            foreach (TravelMember m in em.GetBuffer<TravelMember>(g)) most = math.max(most, m.Slot);
            int tail = math.clamp((int)t.Progress - most, 0, route.Length - 1);
            bool cut = t.Blocked;
            int cutIndex = int.MaxValue;
            if (cut)
            {
                // Stopped on a cut road: worth another try only for an edit between it and where it goes.
                int2 low = math.min(route[tail].Cell.xz, t.To.xz) - 8, high = math.max(route[tail].Cell.xz, t.To.xz) + 8;
                bool near = false;
                foreach (int2 c in changed) if (math.all(c >= low) && math.all(c <= high)) { near = true; break; }
                if (!near) return;
            }
            else
            {
                bool touched = false;
                for (int i = tail; i < route.Length && !touched; i++) touched = changed.Contains(route[i].Cell.xz);
                if (!touched) return;
                EntityManager.CompleteAllTrackedJobs();
                CartSurface surface = Surface();
                route = em.GetBuffer<TravelStep>(g); // looked up again after completing the jobs
                for (int i = math.max(tail, 1); i < route.Length && !cut; i++)
                {
                    if (!changed.Contains(route[i].Cell.xz) && !changed.Contains(route[i - 1].Cell.xz)) continue;
                    // O degrau em que eles mesmos estão pondo a escada não é um corte (Build diz se não couber): o pé dela
                    // pode já não servir de chão no mundo carregado (água que correu), e a rota nova seria a mesma.
                    if (t.Building && i == (int)t.Progress + 1) continue;
                    cut = !surface.StandableOnFoot(route[i].Cell)
                        || (em.HasComponent<TravelCart>(g) ? surface.CartStep(route[i - 1].Cell, route[i].Cell) == CartSurface.CartNone
                            : !surface.FootStep(route[i - 1].Cell, route[i].Cell) && (TravelRules.BuildsLadders(t.Faction) ? surface.LadderBlocks(route[i - 1].Cell, route[i].Cell) < 0 : surface.LadderBlocks(route[i - 1].Cell, route[i].Cell) != 0));
                    if (cut) cutIndex = i; // EXTRA-2: com pontos, só o trecho cortado é planejado de novo
                }
                if (!cut) return;
                UnityEngine.Debug.Log($"[Travel] the road to {t.Destination} is cut at step {cutIndex} ({route[cutIndex - 1].Cell} to {route[cutIndex].Cell}; standable {surface.StandableOnFoot(route[cutIndex].Cell)}, ladder {surface.LadderBlocks(route[cutIndex - 1].Cell, route[cutIndex].Cell)}, block {surface.BlockOf(route[cutIndex].Cell)}, over it {surface.BlockOf(route[cutIndex].Cell + new int3(0, 1, 0))}, wet {surface.Wet(route[cutIndex].Cell + new int3(0, 1, 0))}); the first is at {t.Progress:0.0}");
            }
            // A new road from the last in line, planned in the background; the group waits for it.
            if (_pending.ContainsKey(g)) return;
            t.Replanning = true;
            _cutAt = cutIndex;
            Schedule(g, route[tail].Cell, t.To, t.Faction, tail);
            if (PlanAtOnce) Finish(g, ref t, now);
        }

        // ------------------------------------------------------------------ meetings

        void Meet(double now, in VoxelWorldConfig config)
        {
            EntityManager em = EntityManager;
            using NativeArray<Entity> groups = _groups.ToEntityArray(Allocator.Temp);
            // Enemy groups on the road that cross.
            for (int a = 0; a < groups.Length; a++)
            for (int b = a + 1; b < groups.Length; b++)
            {
                Entity ga = groups[a], gb = groups[b];
                if (!em.Exists(ga) || !em.Exists(gb)) continue;
                TravelGroup ta = em.GetComponentData<TravelGroup>(ga), tb = em.GetComponentData<TravelGroup>(gb);
                if (!TravelRules.Fight(ta, tb) || !OnTheRoad(ga, ta) || !OnTheRoad(gb, tb) || Fled(em, ga, gb, now)) continue;
                int3 la = Lead(ga, ta), lb = Lead(gb, tb);
                if (math.distance((float3)la, (float3)lb) > TravelRules.MeetReach) continue;
                if (!MeetingGround((la + lb) / 2, out int3 spot)) continue; // water or cliff all round: they pass
                Entity meeting = em.CreateEntity(typeof(TravelMeeting));
                em.SetName(meeting, "TravelMeeting");
                em.SetComponentData(meeting, new TravelMeeting { Cell = spot, A = ga, B = gb });
                StreamAnchors.Put(em, meeting, AnchorKind.Encounter, StreamAnchors.ColumnOf(spot, config));
                StartMeeting(ga, ref ta, meeting);
                StartMeeting(gb, ref tb, meeting);
                TellMeeting(ga, ta, gb, tb, spot);
            }
            JoinMeetings(groups, now);

            using NativeArray<Entity> meetings = _meetings.ToEntityArray(Allocator.Temp);
            VoxelReader reader = VoxelReader.Create(em);
            foreach (Entity e in meetings)
            {
                TravelMeeting meeting = em.GetComponentData<TravelMeeting>(e);
                Ambushes.Sides(em, e, _sides);
                if (_sides.Count == 0)
                {
                    StreamAnchors.Remove(em, e, AnchorKind.Encounter);
                    em.DestroyEntity(e);
                    continue;
                }
                if (!meeting.Ready)
                {
                    // The ground loads round the spot; then both groups come off the road there.
                    if (!reader.IsLoaded(meeting.Cell)) continue;
                    foreach (Entity side in _sides) ComeOff(side);
                    meeting.Ready = true;
                    em.SetComponentData(e, meeting);
                    continue;
                }
                // Luta enquanto houver gente de pé dos dois lados (orcs e os outros) perto do ponto.
                bool orcs = false, others = false, band = false;
                foreach (Entity side in _sides)
                {
                    // H2-3: o bando de estrada no mundo (lutando, pegando carga) segura o encontro até ir embora.
                    if (em.HasComponent<RoadAmbush>(side) && em.GetBuffer<TravelMember>(side).Length > 0) band = true;
                    if (!Stands(side, meeting.Cell)) continue;
                    if (em.GetComponentData<TravelGroup>(side).Faction == TravelFaction.Orcs) orcs = true;
                    else others = true;
                }
                bool fight = (orcs && others) || band;
                if (fight) meeting.QuietSince = 0;
                else if (meeting.QuietSince <= 0) meeting.QuietSince = now;
                else if (now - meeting.QuietSince >= TravelRules.QuietSeconds)
                {
                    // Quiet: whoever is left goes back to the road where they left it.
                    foreach (Entity side in new List<Entity>(_sides)) Resume(side);
                    meeting.QuietSince = 0;
                }
                em.SetComponentData(e, meeting);
            }
            Ambush(now);
            Helpers(now);
        }

        bool OnTheRoad(Entity g, in TravelGroup t)
        {
            if (t.State == TravelState.Meeting || t.Meeting != Entity.Null || t.Entry >= 0) return false;
            foreach (TravelMember m in EntityManager.GetBuffer<TravelMember>(g)) if (m.Stage != TravelStage.OnRoad) return false;
            return true;
        }

        int3 Lead(Entity g, in TravelGroup t)
        {
            DynamicBuffer<TravelStep> route = EntityManager.GetBuffer<TravelStep>(g);
            return route[math.clamp((int)t.Progress, 0, route.Length - 1)].Cell;
        }

        /// <summary>Ground to meet on: the standable cell nearest the midpoint, within MeetSearch.</summary>
        bool MeetingGround(int3 mid, out int3 spot)
        {
            spot = mid;
            if (!CanPlan) return false;
            EntityManager.CompleteAllTrackedJobs();
            CartSurface surface = Surface();
            for (int r = 0; r <= TravelRules.MeetSearch; r++)
            for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
            {
                if (math.max(math.abs(dx), math.abs(dz)) != r) continue;
                int2 xz = mid.xz + new int2(dx, dz);
                int y = surface.FootHeight(xz, mid.y);
                if (y == CartSurface.Blocked) y = surface.FootHeight(xz, CartSurface.Blocked);
                if (y == CartSurface.Blocked) continue;
                spot = new int3(xz.x, y, xz.y);
                return true;
            }
            return false;
        }

        void StartMeeting(Entity g, ref TravelGroup t, Entity meeting)
        {
            EntityManager em = EntityManager;
            t.State = TravelState.Meeting;
            t.Meeting = meeting;
            t.Board = math.clamp((int)t.Progress, 0, em.GetBuffer<TravelStep>(g).Length - 1);
            t.Asleep = false;
            t.MealUntil = 0;
            em.SetComponentData(g, t);
            Place(g, t);
        }

        /// <summary>Everyone on the road comes into the world at their own spot (as near as stands).</summary>
        void ComeOff(Entity g)
        {
            EntityManager em = EntityManager;
            TravelGroup t = em.GetComponentData<TravelGroup>(g);
            Place(g, t);
            _landed.Clear();
            for (int i = 0; i < em.GetBuffer<TravelMember>(g).Length; i++)
            {
                TravelMember m = em.GetBuffer<TravelMember>(g)[i];
                if (m.Stage != TravelStage.OnRoad) continue;
                GetOff(g, i, (int3)math.floor(Travel.PositionOf(em, m.Member) + new float3(0f, 0.01f, 0f)), TravelStage.Afoot);
            }
        }

        /// <summary>Has this side anyone standing within reach of the meeting's spot?</summary>
        bool Stands(Entity g, int3 cell)
        {
            EntityManager em = EntityManager;
            foreach (TravelMember m in em.GetBuffer<TravelMember>(g))
                if (Travel.Standing(em, m.Member) && math.distance(Travel.PositionOf(em, m.Member), (float3)cell) <= TravelRules.QuietReach)
                    return true;
            return false;
        }

        /// <summary>After the meeting: those carried off are no longer the group's; whoever lies
        /// wounded is carried along; the rest walk back to the road.</summary>
        void Resume(Entity g)
        {
            EntityManager em = EntityManager;
            DynamicBuffer<TravelMember> members = em.GetBuffer<TravelMember>(g);
            var gone = new List<Entity>();
            for (int i = members.Length - 1; i >= 0; i--)
            {
                TravelMember m = members[i];
                if (em.HasComponent<Captive>(m.Member)) { gone.Add(m.Member); members.RemoveAt(i); continue; }
                if (m.Stage == TravelStage.Afoot) { m.Stage = TravelStage.ToStart; members[i] = m; }
            }
            foreach (Entity v in gone) if (em.HasComponent<OnJourney>(v)) em.RemoveComponent<OnJourney>(v);
            TravelGroup t = em.GetComponentData<TravelGroup>(g);
            t.State = TravelState.Going;
            t.Rejoin = true;
            em.SetComponentData(g, t);
        }
    }
}
