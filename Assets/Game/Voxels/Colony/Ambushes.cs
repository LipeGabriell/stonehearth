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
    /// <summary>Os números da emboscada na estrada (H2-3), do lado dos orcs.</summary>
    public static partial class CampRules
    {
        /// <summary>Uma patrulha ou batedor que vê uma carroça em viagem: Alerta.</summary>
        public const float AlertPerCartSeen = 3f;
        /// <summary>O bando de estrada sai com o Alerta entre isto e GatherAlert (sem incluir).</summary>
        public const float RoadBandAlert = 50f;
        /// <summary>...com ao menos tantos guerreiros...</summary>
        public const int RoadBandWarriors = 4;
        /// <summary>...e um trecho conhecido a até tantos blocos do acampamento.</summary>
        public const float RoadBandReach = 80f;
        /// <summary>Orcs do bando de estrada: 2; 3 com ao menos RoadBandBigWarriors guerreiros.</summary>
        public const int RoadBandSize = 2, RoadBandBigSize = 3, RoadBandBigWarriors = 6;
        /// <summary>No máximo um bando de estrada a cada tantos dias.</summary>
        public const float RoadBandEveryDays = 2f;
        /// <summary>De tocaia no trecho por até tantos dias; sem carroça, volta e o trecho deixa de ser conhecido.</summary>
        public const float RoadBandWaitDays = 1f;
        /// <summary>O bando deixa rastros só nos últimos tantos blocos antes do ponto.</summary>
        public const float RoadBandTracks = 20f;
        /// <summary>Segundos que um orc leva para pegar uma pilha da carroça.</summary>
        public const float TakePileSeconds = 5f;
        /// <summary>Um orc pega a carroça (ou um caído) a até tantos blocos.</summary>
        public const float TakeReach = 2f;
    }

    /// <summary>Os números da emboscada na estrada (H2-3), do lado da carroça.</summary>
    public static partial class CartRules
    {
        /// <summary>Escolta de uma carroça: de 0 a tantos moradores que lutam.</summary>
        public const int EscortMost = 3;
        /// <summary>Uma rota passa por um trecho conhecido quando chega a tantos blocos do ponto visto.</summary>
        public const float KnownReach = 16f;
        /// <summary>Caravana vizinha em apuros a até tantos blocos de um assentamento do jogador: o jogador é avisado.</summary>
        public const float NeighbourHelpReach = 100f;
        /// <summary>Guardas da caravana vizinha: 1, mais 1 a cada tantos de população da vila de origem, até MostGuards.</summary>
        public const int GuardsPerPopulation = 40, MostGuards = 3;
        /// <summary>A caravana vizinha salva com ajuda mandada pelo jogador: relação com a vila de origem.</summary>
        public const float HelpRelation = 0.1f;
        /// <summary>A ajuda que chegou e não acha luta espera um caído ser socorrido no máximo tanto (segundos).
        /// PROVISÓRIO: a spec não dá número.</summary>
        public const double HelpWait = WorldTime.DayLength / 12.0;
        /// <summary>O que a caravana vizinha leva para vender: tantas pilhas do que a vila produz. PROVISÓRIO.</summary>
        public const int CaravanStacks = 4;
    }

    /// <summary>Um trecho de rota que os orcs conhecem (no colony): o ponto onde viram a carroça.</summary>
    [InternalBufferCapacity(0)]
    public struct OrcRoadKnown : IBufferElementData
    {
        public int3 Cell;
        public double At;
    }

    /// <summary>Quando saiu o último bando de estrada (no colony).</summary>
    public struct RoadBandLog : IComponentData
    {
        public double LastOut;
    }

    /// <summary>O que faz um orc do bando de estrada: espera (na viagem, de tocaia), luta, pega carga, ou vai embora.</summary>
    public enum RoadBandRole : byte { Wait, Fight, Loot, Leave }

    /// <summary>Um orc do bando de estrada (H2-3): um dos guerreiros do acampamento, fora dele.</summary>
    public struct RoadBand : IComponentData
    {
        public RoadBandRole Role;
        /// <summary>Segundos pegando a pilha (ou o caído).</summary>
        public float Work;
        /// <summary>Leva o boi da carroça (EXTRA-1): Suprimento ao chegar.</summary>
        [MarshalAs(UnmanagedType.U1)] public bool Ox;
    }

    /// <summary>No grupo de viagem do bando de estrada: o ponto de tocaia e desde quando espera ali (0: ainda indo).</summary>
    public struct RoadAmbush : IComponentData
    {
        public int3 Spot;
        public double WaitSince;
        /// <summary>Pilhas já levadas neste encontro (para o aviso).</summary>
        public int Taken;
        /// <summary>Os papéis já foram dados (o encontro começou).</summary>
        [MarshalAs(UnmanagedType.U1)] public bool Met;
    }

    /// <summary>A escolta de uma carroça (até CartRules.EscortMost): viaja e volta com ela.</summary>
    [InternalBufferCapacity(3)]
    public struct CartEscort : IBufferElementData
    {
        public Entity Villager;
    }

    /// <summary>Num morador mandado em ajuda a um encontro na estrada: o ponto e desde quando chegou (0: a caminho).</summary>
    public struct AmbushHelp : IComponentData
    {
        public int3 Spot;
        public double Since;
    }

    /// <summary>Os outros grupos de um encontro, além de A e B (dois grupos de carroça chegam juntos à tocaia).</summary>
    [InternalBufferCapacity(0)]
    public struct TravelMeetingSide : IBufferElementData
    {
        public Entity Group;
    }

    /// <summary>A emboscada na estrada (H2-3): trechos conhecidos, escolta, pilhas, ajuda.</summary>
    public static class Ambushes
    {
        // ------------------------------------------------------------------ trechos conhecidos

        public static DynamicBuffer<OrcRoadKnown> Known(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            if (!em.HasBuffer<OrcRoadKnown>(colony)) em.AddBuffer<OrcRoadKnown>(colony);
            return em.GetBuffer<OrcRoadKnown>(colony);
        }

        /// <summary>O trecho conhecido a até reach de um ponto (o mais perto), ou falso.</summary>
        public static bool KnownNear(EntityManager em, int3 cell, float reach, out int3 known)
        {
            known = default;
            float best = reach;
            bool found = false;
            foreach (OrcRoadKnown k in Known(em))
            {
                float d = math.distance((float2)k.Cell.xz, (float2)cell.xz);
                if (d > best) continue;
                best = d;
                known = k.Cell;
                found = true;
            }
            return found;
        }

        public static void Know(EntityManager em, int3 cell, double now)
        {
            if (KnownNear(em, cell, CartRules.KnownReach * 0.5f, out _)) return;
            Known(em).Add(new OrcRoadKnown { Cell = cell, At = now });
        }

        /// <summary>O trecho perto de um ponto deixa de ser conhecido (o bando esperou à toa).</summary>
        public static void Forget(EntityManager em, int3 cell)
        {
            DynamicBuffer<OrcRoadKnown> known = Known(em);
            for (int i = known.Length - 1; i >= 0; i--)
                if (math.distance((float2)known[i].Cell.xz, (float2)cell.xz) <= CartRules.KnownReach * 0.5f) known.RemoveAt(i);
        }

        /// <summary>Uma rota passa por algum trecho conhecido?</summary>
        public static bool RouteKnown(EntityManager em, DynamicBuffer<TravelStep> route)
        {
            DynamicBuffer<OrcRoadKnown> known = Known(em);
            if (known.Length == 0) return false;
            foreach (TravelStep s in route)
                foreach (OrcRoadKnown k in known)
                    if (math.distance((float2)s.Cell.xz, (float2)k.Cell.xz) <= CartRules.KnownReach) return true;
            return false;
        }

        /// <summary>
        /// Uma patrulha ou o batedor viu uma carroça em viagem ali: o trecho fica conhecido, o Alerta
        /// sobe e o jogador é avisado (uma vez por trecho). Falso quando o trecho já era conhecido.
        /// </summary>
        public static bool SawCart(EntityManager em, int3 cell, double now)
        {
            if (KnownNear(em, cell, CartRules.KnownReach * 0.5f, out _)) return false;
            Know(em, cell, now);
            if (OrcCamps.Has(em, out Entity colony, out OrcCamp camp))
            {
                OrcCamps.AddAlert(ref camp, CampRules.AlertPerCartSeen);
                em.SetComponentData(colony, camp);
            }
            ColonyLog.Post(em, "Uma patrulha orc viu nossa carroça.", MessageKind.Danger, cell);
            return true;
        }

        // ------------------------------------------------------------------ a escolta

        /// <summary>Pode escoltar: morador adulto que luta, não caído nem preso.</summary>
        public static bool CanEscort(EntityManager em, Entity v)
        {
            if (!em.Exists(v) || !em.HasComponent<Villager>(v) || em.HasComponent<Child>(v)) return false;
            Villager who = em.GetComponentData<Villager>(v);
            return Professions.Fights(who.Profession) && !who.IsTrader && !who.Retired && who.Id > 0
                && !em.HasComponent<KnockedOut>(v) && !em.HasComponent<Captive>(v);
        }

        public static List<Entity> Escort(EntityManager em, Entity cart)
        {
            var list = new List<Entity>();
            if (!em.Exists(cart) || !em.HasBuffer<CartEscort>(cart)) return list;
            foreach (CartEscort e in em.GetBuffer<CartEscort>(cart, true)) if (em.Exists(e.Villager)) list.Add(e.Villager);
            return list;
        }

        /// <summary>Põe ou tira alguém da escolta de uma carroça (no máximo CartRules.EscortMost). Falso quando não dá.</summary>
        public static bool SetEscort(EntityManager em, Entity cart, Entity v, bool on)
        {
            if (!em.Exists(cart) || !em.HasComponent<Cart>(cart)) return false;
            if (!em.HasBuffer<CartEscort>(cart)) em.AddBuffer<CartEscort>(cart);
            DynamicBuffer<CartEscort> escort = em.GetBuffer<CartEscort>(cart);
            for (int i = escort.Length - 1; i >= 0; i--) if (!em.Exists(escort[i].Villager)) escort.RemoveAt(i);
            int at = -1;
            for (int i = 0; i < escort.Length; i++) if (escort[i].Villager == v) at = i;
            if (!on)
            {
                if (at >= 0) escort.RemoveAt(at);
                return at >= 0;
            }
            if (at >= 0) return true;
            if (escort.Length >= CartRules.EscortMost || !CanEscort(em, v)) return false;
            // Escolta de uma carroça só: sai da de outra.
            foreach (Entity other in Carts.All(em))
            {
                if (other == cart || !em.HasBuffer<CartEscort>(other)) continue;
                DynamicBuffer<CartEscort> list = em.GetBuffer<CartEscort>(other);
                for (int i = list.Length - 1; i >= 0; i--) if (list[i].Villager == v) list.RemoveAt(i);
            }
            em.GetBuffer<CartEscort>(cart).Add(new CartEscort { Villager = v });
            return true;
        }

        /// <summary>A carroça que alguém escolta, ou Null.</summary>
        public static Entity EscortOf(EntityManager em, Entity v)
        {
            foreach (Entity cart in Carts.All(em))
                if (em.HasBuffer<CartEscort>(cart))
                    foreach (CartEscort e in em.GetBuffer<CartEscort>(cart, true)) if (e.Villager == v) return cart;
            return Entity.Null;
        }

        // ------------------------------------------------------------------ a carga

        /// <summary>Pilhas na carroça: a carga dela, ou a do posto que a ocupa.</summary>
        public static int Piles(EntityManager em, Entity cart)
        {
            if (!em.Exists(cart) || !em.HasComponent<Cart>(cart)) return 0;
            Entity owner = em.GetComponentData<Cart>(cart).Owner;
            int n = 0;
            if (owner != Entity.Null && em.Exists(owner) && em.HasBuffer<OutpostCargo>(owner))
                foreach (OutpostCargo c in em.GetBuffer<OutpostCargo>(owner, true)) n += Outposts.Stacks(c.Count);
            foreach (CartLoad l in em.GetBuffer<CartLoad>(cart, true)) n += Outposts.Stacks(l.Count);
            return n;
        }

        /// <summary>Tira uma pilha da carroça (até uma pilha de um item, o de que há mais). Falso quando vazia.</summary>
        public static bool TakePile(EntityManager em, Entity cart, out Item item, out int count)
        {
            item = default;
            count = 0;
            if (!em.Exists(cart) || !em.HasComponent<Cart>(cart)) return false;
            Entity owner = em.GetComponentData<Cart>(cart).Owner;
            if (owner != Entity.Null && em.Exists(owner) && em.HasBuffer<OutpostCargo>(owner))
            {
                DynamicBuffer<OutpostCargo> goods = em.GetBuffer<OutpostCargo>(owner);
                int best = -1;
                for (int i = 0; i < goods.Length; i++) if (goods[i].Count > 0 && (best < 0 || goods[i].Count > goods[best].Count)) best = i;
                if (best >= 0)
                {
                    OutpostCargo g = goods[best];
                    item = g.Item;
                    count = math.min(g.Count, OutpostRules.StackSize);
                    g.Count -= count;
                    if (g.Count <= 0) goods.RemoveAt(best);
                    else goods[best] = g;
                    return true;
                }
            }
            DynamicBuffer<CartLoad> load = em.GetBuffer<CartLoad>(cart);
            int most = -1;
            for (int i = 0; i < load.Length; i++) if (load[i].Count > 0 && (most < 0 || load[i].Count > load[most].Count)) most = i;
            if (most < 0) return false;
            CartLoad l = load[most];
            item = l.Item;
            count = math.min(l.Count, OutpostRules.StackSize);
            l.Count -= count;
            if (l.Count <= 0) load.RemoveAt(most);
            else load[most] = l;
            return true;
        }

        /// <summary>Um orc do bando de estrada pegando carga ou levando-a: a escolta vai nele primeiro.</summary>
        public static bool Looting(EntityManager em, Entity orc)
        {
            if (!em.Exists(orc) || !em.HasComponent<RoadBand>(orc) || !em.HasComponent<Raider>(orc)) return false;
            return em.GetComponentData<RoadBand>(orc).Role == RoadBandRole.Loot || em.GetComponentData<Raider>(orc).LootCount > 0;
        }

        // ------------------------------------------------------------------ o encontro

        /// <summary>O encontro na estrada em que há um bando de estrada ou um grupo de carroça (para os avisos e a tela).</summary>
        public static List<Entity> Meetings(EntityManager em)
        {
            var list = new List<Entity>();
            using var q = em.CreateEntityQuery(typeof(TravelMeeting));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity m in all) list.Add(m);
            return list;
        }

        /// <summary>Os grupos de um encontro que ainda estão nele.</summary>
        public static void Sides(EntityManager em, Entity meeting, List<Entity> into)
        {
            into.Clear();
            if (!em.Exists(meeting) || !em.HasComponent<TravelMeeting>(meeting)) return;
            TravelMeeting m = em.GetComponentData<TravelMeeting>(meeting);
            void Add(Entity g)
            {
                if (g == Entity.Null || into.Contains(g) || !em.Exists(g) || !em.HasComponent<TravelGroup>(g)) return;
                if (em.GetComponentData<TravelGroup>(g).Meeting != meeting) return;
                into.Add(g);
            }
            Add(m.A);
            Add(m.B);
            if (em.HasBuffer<TravelMeetingSide>(meeting))
                foreach (TravelMeetingSide s in em.GetBuffer<TravelMeetingSide>(meeting, true)) Add(s.Group);
        }

        /// <summary>O encontro em que uma carroça está (o do grupo dela), ou Null.</summary>
        public static Entity MeetingOf(EntityManager em, Entity cart)
        {
            if (!em.Exists(cart) || !em.HasComponent<Cart>(cart)) return Entity.Null;
            Entity g = em.GetComponentData<Cart>(cart).Group;
            if (g == Entity.Null || !em.Exists(g) || !em.HasComponent<TravelGroup>(g)) return Entity.Null;
            Entity m = em.GetComponentData<TravelGroup>(g).Meeting;
            return m != Entity.Null && em.Exists(m) && em.HasComponent<TravelMeeting>(m) ? m : Entity.Null;
        }

        /// <summary>O encontro com orcs mais perto de um ponto (a até QuietReach), ou Null.</summary>
        public static Entity MeetingNear(EntityManager em, int3 cell)
        {
            Entity best = Entity.Null;
            float d = TravelRules.QuietReach * 2f;
            foreach (Entity m in Meetings(em))
            {
                float here = math.distance((float3)em.GetComponentData<TravelMeeting>(m).Cell, (float3)cell);
                if (here >= d) continue;
                d = here;
                best = m;
            }
            return best;
        }

        // ------------------------------------------------------------------ mandar ajuda

        /// <summary>Quem pode ser mandado em ajuda: os que lutam, livres, de um assentamento (Null: todos).</summary>
        public static List<Entity> Helpers(EntityManager em, Entity settlement)
        {
            var list = new List<Entity>();
            var map = new SettlementMap();
            map.Refresh(em);
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Villager>(), ComponentType.ReadOnly<VillagerBody>());
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in all)
            {
                if (!Carts.CanDrive(em, v) || !Professions.Fights(em.GetComponentData<Villager>(v).Profession)) continue;
                if (em.HasComponent<AmbushHelp>(v)) continue;
                if (settlement != Entity.Null && map.Of(em.GetComponentData<VillagerBody>(v).Position) != settlement) continue;
                list.Add(v);
            }
            list.Sort((a, b) => em.GetComponentData<Villager>(a).Id.CompareTo(em.GetComponentData<Villager>(b).Id));
            return list;
        }

        /// <summary>Um lutador que pode ir ajudar: de onde sai e em quantos minutos do jogo chega.</summary>
        public struct HelpOption
        {
            public Entity Villager, From;
            public float Minutes;
        }

        /// <summary>Quanto a estrada alonga o caminho em linha reta (para a estimativa de chegada).</summary>
        public const float RouteStretch = 1.25f;

        /// <summary>Minutos do jogo andando de um ponto a outro (a estimativa da janela).</summary>
        public static float WalkMinutes(float3 from, float3 to) =>
            math.distance(from.xz, to.xz) * RouteStretch / VillagerRules.WalkSpeed / (WorldTime.DayLength / 1440f);

        /// <summary>
        /// Escolher quem vai (Emboscada B): todos os lutadores livres, de qualquer assentamento, com
        /// o lugar de onde saem e o tempo até o ponto, o mais perto primeiro. A janela marca quem vai
        /// e manda só esses (SendHelp).
        /// </summary>
        public static List<HelpOption> HelpOptions(EntityManager em, int3 spot)
        {
            var list = new List<HelpOption>();
            var map = new SettlementMap();
            map.Refresh(em);
            float3 at = VillagerBody.Centre(spot);
            foreach (Entity v in Helpers(em, Entity.Null))
            {
                float3 p = em.GetComponentData<VillagerBody>(v).Position;
                list.Add(new HelpOption { Villager = v, From = map.Of(p), Minutes = WalkMinutes(p, at) });
            }
            list.Sort((a, b) => a.Minutes.CompareTo(b.Minutes));
            return list;
        }

        /// <summary>
        /// Mandar ajuda: os lutadores escolhidos viajam até o ponto (BASE-2) e entram na luta ao
        /// chegar. Chegam quando chegarem; a luta não espera. Falso, e por quê, quando ninguém vai.
        /// </summary>
        public static bool SendHelp(EntityManager em, int3 spot, IReadOnlyList<Entity> fighters, out string why)
        {
            why = null;
            var going = new List<Entity>();
            if (fighters != null)
                foreach (Entity v in fighters)
                    if (Carts.CanDrive(em, v) && Professions.Fights(em.GetComponentData<Villager>(v).Profession) && !going.Contains(v)) going.Add(v);
            if (going.Count == 0) { why = "nenhum lutador livre"; return false; }
            if (!Travel.Send(em, going, spot, TravelFaction.Village, "a emboscada", TravelErrand.Help, out _, out why)) return false;
            foreach (Entity v in going)
            {
                var help = new AmbushHelp { Spot = spot, Since = 0 };
                if (em.HasComponent<AmbushHelp>(v)) em.SetComponentData(v, help);
                else em.AddComponentData(v, help);
            }
            Entity meeting = MeetingNear(em, spot);
            if (meeting != Entity.Null)
            {
                var sides = new List<Entity>();
                Sides(em, meeting, sides);
                foreach (Entity g in sides)
                {
                    if (!em.HasComponent<NeighbourCaravan>(g)) continue;
                    NeighbourCaravan c = em.GetComponentData<NeighbourCaravan>(g);
                    c.Helped = true;
                    em.SetComponentData(g, c);
                }
            }
            ColonyLog.Post(em, going.Count == 1 ? $"{em.GetComponentData<Villager>(going[0]).Name} foi mandado(a) em ajuda à estrada."
                : $"{going.Count} lutadores foram mandados em ajuda à estrada.", MessageKind.Danger, spot);
            return true;
        }

        /// <summary>O assentamento do jogador mais perto de um ponto (o seu centro), para quem foge.</summary>
        public static int3 NearestSettlement(EntityManager em, float3 at, out string name)
        {
            Entity colony = Colony.Ensure(em);
            int3 best = em.HasComponent<ColonyBanner>(colony) ? em.GetComponentData<ColonyBanner>(colony).Cell : (int3)math.floor(at);
            name = "a vila";
            float d = math.distance((float3)best, at);
            foreach (Entity post in Outposts.All(em))
            {
                Outpost p = em.GetComponentData<Outpost>(post);
                if (p.Phase != OutpostPhase.Founded) continue;
                float here = math.distance((float3)p.Site, at);
                if (here >= d) continue;
                d = here;
                best = p.Site;
                name = p.Name.ToString();
            }
            return best;
        }

        /// <summary>A distância do assentamento do jogador mais perto.</summary>
        public static float SettlementDistance(EntityManager em, float3 at)
        {
            int3 near = NearestSettlement(em, at, out _);
            return math.distance(((float3)near).xz, at.xz);
        }

        // ------------------------------------------------------------------ save

        [Serializable]
        public sealed class AmbushSave
        {
            /// <summary>Trechos conhecidos: o ponto e quando foi visto.</summary>
            public List<GameSave.V3> known = new List<GameSave.V3>();
            public List<double> knownAt = new List<double>();
            public double lastOut;
            /// <summary>Os orcs do bando de estrada: o lugar na lista salva dos orcs, o papel, o trabalho, o boi.</summary>
            public List<BandSave> band = new List<BandSave>();
            /// <summary>A escolta de cada carroça: número da carroça e os moradores.</summary>
            public List<EscortSave> escorts = new List<EscortSave>();
            /// <summary>Quem foi mandado em ajuda: morador, ponto, desde quando chegou.</summary>
            public List<HelpSave> help = new List<HelpSave>();
            /// <summary>As caravanas vizinhas na estrada.</summary>
            public List<NeighbourCaravans.CaravanSave> caravans = new List<NeighbourCaravans.CaravanSave>();

            [Serializable] public sealed class BandSave { public int raider, role; public float work; public bool ox; }
            [Serializable] public sealed class EscortSave { public int cart; public List<int> villagers = new List<int>(); }
            [Serializable] public sealed class HelpSave { public int villager; public GameSave.V3 spot; public double since; }
        }

        public static AmbushSave Capture(EntityManager em, List<Entity> raiders)
        {
            var dto = new AmbushSave();
            Entity colony = Colony.Ensure(em);
            if (em.HasBuffer<OrcRoadKnown>(colony))
                foreach (OrcRoadKnown k in em.GetBuffer<OrcRoadKnown>(colony)) { dto.known.Add(new GameSave.V3(k.Cell)); dto.knownAt.Add(k.At); }
            if (em.HasComponent<RoadBandLog>(colony)) dto.lastOut = em.GetComponentData<RoadBandLog>(colony).LastOut;
            for (int i = 0; raiders != null && i < raiders.Count; i++)
            {
                if (!em.Exists(raiders[i]) || !em.HasComponent<RoadBand>(raiders[i])) continue;
                RoadBand b = em.GetComponentData<RoadBand>(raiders[i]);
                dto.band.Add(new AmbushSave.BandSave { raider = i, role = (int)b.Role, work = b.Work, ox = b.Ox });
            }
            foreach (Entity cart in Carts.All(em))
            {
                if (!em.HasBuffer<CartEscort>(cart)) continue;
                var e = new AmbushSave.EscortSave { cart = em.GetComponentData<Cart>(cart).Id };
                foreach (CartEscort x in em.GetBuffer<CartEscort>(cart, true))
                    if (em.Exists(x.Villager) && em.HasComponent<Villager>(x.Villager)) e.villagers.Add(em.GetComponentData<Villager>(x.Villager).Id);
                if (e.villagers.Count > 0) dto.escorts.Add(e);
            }
            using (var q = em.CreateEntityQuery(typeof(AmbushHelp), typeof(Villager)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity v in all)
                {
                    AmbushHelp h = em.GetComponentData<AmbushHelp>(v);
                    dto.help.Add(new AmbushSave.HelpSave { villager = em.GetComponentData<Villager>(v).Id, spot = new GameSave.V3(h.Spot), since = h.Since });
                }
            dto.caravans = NeighbourCaravans.Capture(em);
            return dto;
        }

        /// <summary>De volta (depois dos orcs, das carroças e dos grupos de viagem).</summary>
        public static void Restore(EntityManager em, AmbushSave dto, List<Entity> raiders)
        {
            if (dto == null) return;
            Entity colony = Colony.Ensure(em);
            if (!em.HasBuffer<OrcRoadKnown>(colony)) em.AddBuffer<OrcRoadKnown>(colony);
            DynamicBuffer<OrcRoadKnown> known = em.GetBuffer<OrcRoadKnown>(colony);
            known.Clear();
            for (int i = 0; dto.known != null && i < dto.known.Count; i++)
                known.Add(new OrcRoadKnown { Cell = dto.known[i].I, At = dto.knownAt != null && i < dto.knownAt.Count ? dto.knownAt[i] : 0 });
            var log = new RoadBandLog { LastOut = dto.lastOut };
            if (em.HasComponent<RoadBandLog>(colony)) em.SetComponentData(colony, log);
            else em.AddComponentData(colony, log);
            if (dto.band != null && raiders != null)
                foreach (AmbushSave.BandSave b in dto.band)
                {
                    if (b.raider < 0 || b.raider >= raiders.Count || !em.Exists(raiders[b.raider])) continue;
                    em.AddComponentData(raiders[b.raider], new RoadBand { Role = (RoadBandRole)b.role, Work = b.work, Ox = b.ox });
                }
            if (dto.escorts != null)
                foreach (AmbushSave.EscortSave e in dto.escorts)
                {
                    Entity cart = Carts.ById(em, e.cart);
                    if (cart == Entity.Null) continue;
                    if (!em.HasBuffer<CartEscort>(cart)) em.AddBuffer<CartEscort>(cart);
                    foreach (int id in e.villagers)
                    {
                        Entity v = ColonyLog.Find(em, id);
                        if (v != Entity.Null) em.GetBuffer<CartEscort>(cart).Add(new CartEscort { Villager = v });
                    }
                }
            if (dto.help != null)
                foreach (AmbushSave.HelpSave h in dto.help)
                {
                    Entity v = ColonyLog.Find(em, h.villager);
                    if (v != Entity.Null) em.AddComponentData(v, new AmbushHelp { Spot = h.spot.I, Since = h.since });
                }
            NeighbourCaravans.Restore(em, dto.caravans);
        }
    }
}
