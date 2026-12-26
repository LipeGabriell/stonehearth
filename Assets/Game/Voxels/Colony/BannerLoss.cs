using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Where the village's banner is (H1-4): in its place, carried off by the orc chief,
    /// lying on the ground, staked by the totem of the orc camp, or carried home by a villager.
    /// H3-2: levado por um soldado de vila inimiga (Chief, com Town), guardado na vila inimiga (Town).</summary>
    public enum BannerPlace : byte { Home, Chief, Ground, Camp, Villager, Town }

    /// <summary>
    /// The village's banner (H1-4), on the colony: the capture meter while it is in its place, and
    /// where it is when it is not. Its place is <see cref="ColonyBanner"/>'s cell, which does not
    /// move while the banner is out.
    /// </summary>
    public struct BannerState : IComponentData
    {
        public BannerPlace Place;
        /// <summary>O acampamento onde está fincado, ou o do chefe que o leva.</summary>
        public int CampId;
        /// <summary>The capture meter, in seconds (0 to Combat.BannerCaptureSeconds).</summary>
        public float Capture;
        /// <summary>The villager carrying it (Place Villager). The chief carrying it is the camp's only chief.</summary>
        public Entity Carrier;
        /// <summary>Where it lies (Ground) or stands (Camp).</summary>
        public int3 Cell;
        /// <summary>Where whoever carries it was last seen: where it drops if they are gone.</summary>
        public float3 At;
        /// <summary>H3-2: a vila inimiga que o tomou (o soldado que o leva, ou onde está guardado).</summary>
        public Entity Town;
        /// <summary>When the village falls with the banner at the camp (0: no time running). Set when it
        /// first reaches the camp; stopped only when it is home again or the camp is destroyed.</summary>
        public double Deadline;
        /// <summary>Since when it lies on the ground.</summary>
        public double GroundSince;
        /// <summary>Seconds of work pulling it out at the camp, and of raising it in its place.</summary>
        public float Work, Raise;
        /// <summary>What was said already (BannerTold bits), and the days left last said.</summary>
        public int Told, DaysTold;
    }

    /// <summary>What has been said about the banner this time (bits of BannerState.Told).</summary>
    public static class BannerTold
    {
        public const int ChiefInVillage = 1, Taking = 2, Half = 4, Most = 8;
    }

    /// <summary>
    /// The banner (H1-4): where it is, whether the village has lost it and what that holds back,
    /// and the moves of it (taken, dropped, picked up, staked at the camp, raised again). The meter
    /// and the clock of it run in <see cref="RaidSystem"/> (BannerLife); the villagers' part in
    /// VillagerSystem (VillagerBanner.cs).
    /// </summary>
    public static class Banners
    {
        public static BannerState Of(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            return em.HasComponent<BannerState>(colony) ? em.GetComponentData<BannerState>(colony) : default;
        }

        public static void Set(EntityManager em, in BannerState s)
        {
            Entity colony = Colony.Ensure(em);
            if (em.HasComponent<BannerState>(colony)) em.SetComponentData(colony, s);
            else em.AddComponentData(colony, s);
        }

        public static bool AtHome(EntityManager em) => Of(em).Place == BannerPlace.Home;

        /// <summary>Is the banner out of its place? (Everyone's mood, no newcomers, no title, the camp kept alert.)</summary>
        public static bool Lost(EntityManager em) => Of(em).Place != BannerPlace.Home;

        /// <summary>Its place (where it is raised again).</summary>
        public static int3 HomeCell(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(ColonyBanner));
            return q.IsEmpty ? int3.zero : q.GetSingleton<ColonyBanner>().Cell;
        }

        /// <summary>Why the banner's place cannot be moved now (null: it can).</summary>
        public static string MoveBlocked(EntityManager em) => Lost(em) ? "o estandarte está fora do lugar" : null;

        /// <summary>The meter a second, by who stands within Combat.CaptureReach of the banner: up with the
        /// chief at it and no defender on their feet; held with the chief and a defender; down with only
        /// defenders or nobody. The chief near but not at it, alone: held.</summary>
        public static float Rate(bool chiefNear, bool chiefAt, bool defender)
        {
            // H3-2: "chefe" é quem toma: o chefe orc, ou o bando de guerra vizinho com 4 soldados ou mais junto dele (SoldiersTake).
            if (!chiefNear) return -Combat.CaptureDown;
            if (defender) return 0f;
            return chiefAt ? Combat.CaptureUp : 0f;
        }

        /// <summary>H3-2: o bando de guerra vizinho segura o estandarte só com 4 soldados ou mais a até 4 blocos (BannerSoldiersReach).</summary>
        public static bool SoldiersTake(int soldiersAt) => soldiersAt >= DiplomacyRules.BannerSoldiers;

        /// <summary>Is a spot within an orc camp (as far as its orcs defend it)?</summary>
        public static bool NearCamp(EntityManager em, int3 cell) => OrcCamps.At(em, cell.xz, 2f, out _, out _);

        /// <summary>Is the banner at the orc camp, staked there or lying in it (H1-3's objective "Retomar o estandarte")?</summary>
        public static bool AtTheCamp(EntityManager em, int campId = 0)
        {
            BannerState s = Of(em);
            if (s.Place == BannerPlace.Camp) return campId == 0 || OrcCamps.Same(em, s.CampId, campId);
            return s.Place == BannerPlace.Ground && OrcCamps.At(em, s.Cell.xz, 2f, out _, out OrcCamp near) && (campId == 0 || near.CampId == campId);
        }

        /// <summary>Where the orcs stake it: beside the totem, on the village's side.</summary>
        public static int3 CampSpot(EntityManager em, int campId = 0)
        {
            if (!OrcCamps.Of(em, campId, out _, out OrcCamp camp)) return int3.zero;
            int3 totem = OrcCamps.Structure(em, CampStructureKind.Totem, out CampStructure t, camp.CampId) ? t.Cell : camp.Center;
            float2 forward = math.normalizesafe((float2)(HomeCell(em).xz - totem.xz), new float2(1, 0));
            int2 xz = totem.xz + (int2)math.round(forward * CampRules.BannerFromTotem);
            return new int3(xz.x, totem.y, xz.y);
        }

        /// <summary>H3-2: quem leva o estandarte tomado: o soldado vizinho que o arrancou, ou o chefe orc.</summary>
        public static Entity Taker(EntityManager em)
        {
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<Raider>(), ComponentType.ReadOnly<BannerTaker>()))
                if (!q.IsEmpty) return q.ToEntityArray(Allocator.Temp)[0];
            return Chief(em, Of(em).CampId);
        }

        /// <summary>H3-2: o soldado vizinho que arrancou o estandarte, ou Null.</summary>
        public static Entity SoldierTaker(EntityManager em)
        {
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Raider>(), ComponentType.ReadOnly<BannerTaker>());
            if (q.IsEmpty) return Entity.Null;
            using var all = q.ToEntityArray(Allocator.Temp);
            return all[0];
        }

        /// <summary>The chief of a camp (0: any camp's, whoever is out of it first), or Null.</summary>
        public static Entity Chief(EntityManager em, int campId = 0)
        {
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Raider>());
            using var all = q.ToEntityArray(Allocator.Temp);
            Entity home = Entity.Null;
            foreach (Entity e in all)
            {
                Raider r = em.GetComponentData<Raider>(e);
                if (r.Kind != RaiderKind.Chief || (campId != 0 && !OrcCamps.Same(em, r.CampId, campId))) continue;
                if (!em.HasComponent<AtCamp>(e)) return e;
                if (home == Entity.Null) home = e;
            }
            return home;
        }

        // ------------------------------------------------------------------ moves

        /// <summary>It falls to the ground at a cell (its carrier fell, or the camp did).</summary>
        public static void Drop(EntityManager em, int3 cell, double now)
        {
            BannerState s = Of(em);
            Drop(em, ref s, cell, now);
            Set(em, s);
        }

        internal static void Drop(EntityManager em, ref BannerState s, int3 cell, double now)
        {
            ColonyLog.Post(em, NearCamp(em, cell) ? "O estandarte caiu no chão do acampamento orc." : "O estandarte caiu no chão! Um morador vai buscá-lo.", MessageKind.Danger, cell);
            s.Place = BannerPlace.Ground;
            s.Cell = cell;
            s.Carrier = Entity.Null;
            s.GroundSince = now;
            s.Work = 0f;
            s.Raise = 0f;
        }

        /// <summary>The chief fell (H1-4: RaidSystem.Defeated): carrying the banner, it drops where it fell.</summary>
        public static void ChiefFell(EntityManager em, int3 at, double now)
        {
            if (Of(em).Place != BannerPlace.Chief) return;
            Drop(em, at, now);
        }

        /// <summary>A villager takes it up (from the ground, or pulled out at the camp) to carry it home.</summary>
        public static void PickUp(EntityManager em, Entity v, double now)
        {
            BannerState s = Of(em);
            s.Place = BannerPlace.Villager;
            s.Carrier = v;
            s.At = em.GetComponentData<VillagerBody>(v).Position;
            s.Work = 0f;
            s.Raise = 0f;
            Set(em, s);
            ColonyLog.Post(em, $"{em.GetComponentData<Villager>(v).Name} pegou o estandarte e o leva de volta.", MessageKind.Goal, null, v);
        }

        /// <summary>Raised in its place again: everything is as before.</summary>
        public static void Raised(EntityManager em, string text = "O estandarte voltou ao seu lugar.")
        {
            Set(em, new BannerState());
            ColonyLog.Post(em, text, MessageKind.Goal, HomeCell(em));
        }

        /// <summary>The orcs stake it by the totem. The days start running the first time.</summary>
        internal static void Stake(EntityManager em, ref BannerState s, double now)
        {
            s.Place = BannerPlace.Camp;
            s.CampId = OrcCamps.IdOf(em, s.CampId);
            s.Cell = CampSpot(em, s.CampId);
            s.Carrier = Entity.Null;
            s.Work = 0f;
            s.Raise = 0f;
            bool first = s.Deadline <= 0.0;
            float days = Combat.BannerDays;
            if (first)
            {
                OrcCamps.Of(em, s.CampId, out _, out OrcCamp camp);
                days = CampRules.BannerDays(em, camp);
                s.Deadline = now + days * WorldTime.DayLength;
                s.DaysTold = (int)math.ceil(days);
            }
            ColonyLog.Post(em, first ? $"Os orcs fincaram o estandarte no acampamento. A vila tem {math.floor(days):0} dias para retomá-lo, ou cai."
                : "Os orcs fincaram o estandarte de novo no acampamento.", MessageKind.Danger, s.Cell);
        }

        /// <summary>The camp is destroyed (H1-3) with the banner there: the time stops; a fighter of the
        /// group on their feet takes it, else it lies on the ground there.</summary>
        public static void CampFell(EntityManager em, List<Entity> party, double now, int campId = 0)
        {
            if (!AtTheCamp(em, campId)) return;
            BannerState s = Of(em);
            s.Deadline = 0.0;
            s.DaysTold = 0;
            Set(em, s);
            if (party != null)
                foreach (Entity v in party)
                {
                    if (!em.Exists(v) || !em.HasComponent<Assaulting>(v) || em.GetComponentData<Assaulting>(v).Freed || em.HasComponent<KnockedOut>(v)) continue;
                    PickUp(em, v, now);
                    return;
                }
            if (s.Place != BannerPlace.Ground) Drop(em, s.Cell, now);
        }

        /// <summary>The village falls: the game is over, time stops.</summary>
        public static void Defeat(EntityManager em, double now, string text)
        {
            Entity colony = Colony.Ensure(em);
            if (em.HasComponent<ColonyDefeat>(colony)) return;
            em.AddComponentData(colony, new ColonyDefeat { At = now });
            ColonyClock clock = em.GetComponentData<ColonyClock>(colony);
            clock.TimeScale = 0f;
            em.SetComponentData(colony, clock);
            ColonyLog.Post(em, text, MessageKind.Danger, HomeCell(em));
        }

        /// <summary>A line for the defence strip: the meter, or where the banner is (null: in its place, nobody at it).</summary>
        public static string Summary(EntityManager em, double now)
        {
            BannerState s = Of(em);
            switch (s.Place)
            {
                case BannerPlace.Home:
                    return s.Capture > 0f ? $"Estandarte sendo tomado: {s.Capture / Combat.BannerCaptureSeconds * 100f:0}%." : null;
                case BannerPlace.Chief:
                    return s.Town != Entity.Null && em.Exists(s.Town) ? $"Estandarte: com um soldado de {em.GetComponentData<Town>(s.Town).Name}, a caminho de lá."
                        : "Estandarte: com o chefe orc, a caminho do acampamento.";
                case BannerPlace.Town:
                {
                    int left = (int)math.ceil(math.max(0.0, s.Deadline - now) / WorldTime.DayLength);
                    string where = s.Town != Entity.Null && em.Exists(s.Town) ? em.GetComponentData<Town>(s.Town).Name.ToString() : "na vila inimiga";
                    return $"Estandarte em {where}: {(left == 1 ? "falta 1 dia" : $"faltam {left} dias")}.";
                }
                case BannerPlace.Ground: return NearCamp(em, s.Cell) ? "Estandarte: no chão do acampamento orc." : "Estandarte: no chão, esperando quem o busque.";
                case BannerPlace.Villager:
                    string who = s.Carrier != Entity.Null && em.Exists(s.Carrier) && em.HasComponent<Villager>(s.Carrier) ? em.GetComponentData<Villager>(s.Carrier).Name.ToString() : "um morador";
                    return $"Estandarte: com {who}, de volta para casa.";
                default:
                    int days = (int)math.ceil(math.max(0.0, s.Deadline - now) / WorldTime.DayLength);
                    return $"Estandarte no acampamento orc: {(days == 1 ? "falta 1 dia" : $"faltam {days} dias")}.";
            }
        }

        // ------------------------------------------------------------------ save

        [System.Serializable]
        public class BannerSave
        {
            public int place, carrierId, told, daysTold, camp;
            public float capture, work, raise;
            public int cx, cy, cz;
            public float3 at;
            public double deadline, groundSince;
            public bool defeated;
            public double defeatAt;
            /// <summary>H3-2: a vila inimiga (nome) que o tomou.</summary>
            public string town;
        }

        public static BannerSave Capture(EntityManager em)
        {
            BannerState s = Of(em);
            Entity colony = Colony.Ensure(em);
            bool defeated = em.HasComponent<ColonyDefeat>(colony);
            return new BannerSave
            {
                place = (int)s.Place, camp = s.CampId, capture = s.Capture, work = s.Work, raise = s.Raise, told = s.Told, daysTold = s.DaysTold,
                carrierId = s.Carrier != Entity.Null && em.Exists(s.Carrier) && em.HasComponent<Villager>(s.Carrier) ? em.GetComponentData<Villager>(s.Carrier).Id : 0,
                cx = s.Cell.x, cy = s.Cell.y, cz = s.Cell.z, at = s.At, deadline = s.Deadline, groundSince = s.GroundSince,
                defeated = defeated, defeatAt = defeated ? em.GetComponentData<ColonyDefeat>(colony).At : 0,
                town = s.Town != Entity.Null && em.Exists(s.Town) && em.HasComponent<Town>(s.Town) ? em.GetComponentData<Town>(s.Town).Name.ToString() : null,
            };
        }

        /// <summary>Back from a save (after the villagers: the carrier is found by id). A defeat stays a defeat, time stopped.</summary>
        static Entity TownNamed(EntityManager em, string name)
        {
            if (string.IsNullOrEmpty(name)) return Entity.Null;
            using var q = em.CreateEntityQuery(typeof(Town));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all) if (em.GetComponentData<Town>(e).Name.ToString() == name) return e;
            return Entity.Null;
        }

        public static void Restore(EntityManager em, BannerSave saved)
        {
            if (saved == null) return;
            Set(em, new BannerState
            {
                Place = (BannerPlace)saved.place, CampId = saved.camp, Capture = saved.capture, Work = saved.work, Raise = saved.raise, Told = saved.told, DaysTold = saved.daysTold,
                Carrier = ColonyLog.Find(em, saved.carrierId), Cell = new int3(saved.cx, saved.cy, saved.cz), At = saved.at,
                Deadline = saved.deadline, GroundSince = saved.groundSince, Town = TownNamed(em, saved.town),
            });
            if (!saved.defeated) return;
            Entity colony = Colony.Ensure(em);
            if (!em.HasComponent<ColonyDefeat>(colony)) em.AddComponentData(colony, new ColonyDefeat { At = saved.defeatAt });
            ColonyClock clock = em.GetComponentData<ColonyClock>(colony);
            clock.TimeScale = 0f;
            em.SetComponentData(colony, clock);
        }
    }

    public partial class RaidSystem
    {
        /// <summary>
        /// The banner (H1-4), each moment: in its place, the capture meter by who stands round it
        /// (Banners.Rate), its warnings, and the taking (Challenging: the village falls; Normal: the
        /// chief pulls it out and runs for the camp with it). Out of its place: following whoever
        /// carries it (gone or fallen, it drops), staked at the camp when the chief gets there, the
        /// days running there (a line each day, a pause with 3 and 1 left, the fall at the end), and
        /// on the ground with nobody picking it up for a day it is back in its place. While it is
        /// out, the camp's alert stays at Combat.LostBannerAlert or above.
        /// </summary>
        void BannerLife(Entity colony, int3 home, DefenseRules rules, float dt, double now)
        {
            EntityManager em = EntityManager;
            BannerState s = Banners.Of(em);
            switch (s.Place)
            {
                case BannerPlace.Home:
                    if (s.Capture <= 0f && s.Told == 0 && !Defense.RaidersAround(em)) return; // nothing going on
                    CaptureMeter(ref s, home, rules, dt, now);
                    break;
                case BannerPlace.Chief:
                {
                    // H3-2: levado por um soldado vizinho, quem leva é só ele (não o chefe orc).
                    Entity chief = s.Town != Entity.Null ? Banners.SoldierTaker(em) : Banners.Taker(em);
                    if (chief == Entity.Null && s.Town != Entity.Null && em.Exists(s.Town))
                    {
                        // H3-2: o soldado saiu da área com ele: fica guardado na vila inimiga, e os 10 dias correm.
                        s.Place = BannerPlace.Town;
                        s.Carrier = Entity.Null;
                        if (s.Deadline <= 0.0)
                        {
                            s.Deadline = now + Combat.BannerDays * WorldTime.DayLength;
                            s.DaysTold = (int)Combat.BannerDays;
                        }
                        ColonyLog.Attack(em, $"O estandarte foi levado para {em.GetComponentData<Town>(s.Town).Name}. A vila tem {Combat.BannerDays:0} dias para buscá-lo lá, ou cai.", Trade.TownGate(em, em.GetComponentData<Town>(s.Town)));
                    }
                    else if (chief == Entity.Null)
                    {
                        // Gone off the map's edge with it (no road home): at the camp, if there is one.
                        if (OrcCamps.Stands(em, s.CampId)) Banners.Stake(em, ref s, now);
                        else Banners.Drop(em, ref s, (int3)math.floor(s.At + new float3(0f, 0.01f, 0f)), now);
                    }
                    else if (em.HasComponent<AtCamp>(chief) && !em.HasComponent<NeighbourSoldier>(chief)) Banners.Stake(em, ref s, now);
                    else s.At = em.GetComponentData<Raider>(chief).Position;
                    break;
                }
                case BannerPlace.Villager:
                {
                    Entity v = s.Carrier;
                    if (v == Entity.Null || !em.Exists(v) || !em.HasComponent<VillagerBody>(v))
                        Banners.Drop(em, ref s, (int3)math.floor(s.At + new float3(0f, 0.01f, 0f)), now);
                    else if (em.HasComponent<KnockedOut>(v) || em.HasComponent<Captive>(v))
                        Banners.Drop(em, ref s, em.GetComponentData<VillagerBody>(v).Feet, now);
                    else s.At = em.GetComponentData<VillagerBody>(v).Position;
                    break;
                }
                case BannerPlace.Ground:
                    if (Banners.NearCamp(em, s.Cell))
                    {
                        // Lying in the camp: the orcs stake it again, unless the village's group is there fighting for it.
                        bool contested = CampAssaults.Has(em, out _, out CampAssault a) && a.Phase == AssaultPhase.Fighting;
                        if (!contested && OrcCamps.At(em, s.Cell.xz, 2f, out _, out OrcCamp lies)) { s.CampId = lies.CampId; Banners.Stake(em, ref s, now); }
                    }
                    else if (now - s.GroundSince >= Combat.BannerGroundDays * WorldTime.DayLength)
                    {
                        Banners.Raised(em, "O estandarte caído foi encontrado e voltou ao seu lugar.");
                        return;
                    }
                    break;
                case BannerPlace.Town:
                {
                    // H3-2: guardado na vila inimiga: arrasada, volta (War.Raze); passado o prazo, a vila cai.
                    if (s.Town == Entity.Null || !em.Exists(s.Town) || Diplomacy.Of(em, s.Town).Destroyed)
                    {
                        Banners.Raised(em, "O estandarte foi recuperado e voltou ao seu lugar.");
                        return;
                    }
                    string where = em.GetComponentData<Town>(s.Town).Name.ToString();
                    if (s.Deadline > 0.0 && now >= s.Deadline)
                    {
                        Banners.Set(em, s);
                        Banners.Defeat(em, now, $"Passaram-se {Combat.BannerDays:0} dias com o estandarte em {where}. A vila caiu.");
                        return;
                    }
                    int left = (int)math.ceil((s.Deadline - now) / WorldTime.DayLength);
                    if (s.Deadline > 0.0 && left >= 1 && left < s.DaysTold)
                    {
                        s.DaysTold = left;
                        string text = $"O estandarte segue em {where}: {(left == 1 ? "falta 1 dia" : $"faltam {left} dias")} para a vila cair.";
                        if (left == 3 || left == 1) ColonyLog.Attack(em, text, Trade.TownGate(em, em.GetComponentData<Town>(s.Town)));
                        else ColonyLog.Post(em, text, MessageKind.Danger);
                    }
                    break;
                }
                case BannerPlace.Camp:
                    if (!OrcCamps.Stands(em, s.CampId))
                    {
                        s.Deadline = 0.0;
                        Banners.Drop(em, ref s, s.Cell, now);
                        break;
                    }
                    if (s.Deadline > 0.0 && now >= s.Deadline)
                    {
                        Banners.Set(em, s);
                        Banners.Defeat(em, now, "O prazo para retomar o estandarte do acampamento orc acabou. A vila caiu.");
                        return;
                    }
                    int days = (int)math.ceil((s.Deadline - now) / WorldTime.DayLength);
                    if (s.Deadline > 0.0 && days >= 1 && days < s.DaysTold)
                    {
                        s.DaysTold = days;
                        string text = $"O estandarte segue no acampamento orc: {(days == 1 ? "falta 1 dia" : $"faltam {days} dias")} para a vila cair.";
                        if (days == 3 || days == 1) ColonyLog.Attack(em, text, s.Cell);
                        else ColonyLog.Post(em, text, MessageKind.Danger, s.Cell);
                    }
                    break;
            }
            if (em.HasComponent<ColonyDefeat>(colony)) return;
            Banners.Set(em, s);
            if (s.Place != BannerPlace.Home && OrcCamps.Of(em, s.CampId, out Entity home_, out OrcCamp camp) && camp.Alert < Combat.LostBannerAlert)
            {
                camp.Alert = Combat.LostBannerAlert;
                em.SetComponentData(home_, camp);
            }
        }

        /// <summary>The meter, the chief's warnings, and the taking.</summary>
        void CaptureMeter(ref BannerState s, int3 home, DefenseRules rules, float dt, double now)
        {
            EntityManager em = EntityManager;
            float3 banner = VillagerBody.Centre(home);
            Entity chief = Entity.Null;
            float d = float.MaxValue;
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<Raider>(), ComponentType.Exclude<Travelling>(), ComponentType.Exclude<AtCamp>()))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                {
                    Raider r = em.GetComponentData<Raider>(e);
                    if (r.Kind != RaiderKind.Chief || r.Health <= 0f) continue;
                    chief = e;
                    d = math.distance(r.Position, banner);
                }
            // H3-2: o bando de guerra vizinho toma pelas mesmas regras, com 4 soldados ou mais a até 4 blocos.
            Entity soldier = Entity.Null;
            float sd = float.MaxValue;
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<Raider>(), ComponentType.ReadOnly<NeighbourSoldier>(), ComponentType.Exclude<Travelling>()))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                {
                    Raider r = em.GetComponentData<Raider>(e);
                    if (r.Health <= 0f || em.GetComponentData<NeighbourSoldier>(e).AtHome) continue;
                    float x = math.distance(r.Position, banner);
                    if (x < sd) { sd = x; soldier = e; }
                }
            int soldiersAt = soldier == Entity.Null ? 0 : War.SoldiersNear(em, banner, DiplomacyRules.BannerSoldiersReach);
            bool takerNear = d <= Combat.CaptureReach || sd <= Combat.CaptureReach;
            bool takerAt = d <= Combat.ChiefAtBanner || Banners.SoldiersTake(soldiersAt);
            bool defender = false;
            if (takerNear)
            {
                using var vq = em.CreateEntityQuery(ComponentType.ReadOnly<Villager>(), ComponentType.ReadOnly<VillagerBody>(),
                    ComponentType.Exclude<KnockedOut>(), ComponentType.Exclude<Captive>(), ComponentType.Exclude<Away>(), ComponentType.Exclude<Travelling>());
                using var people = vq.ToEntityArray(Allocator.Temp);
                foreach (Entity v in people)
                {
                    if (em.GetComponentData<Villager>(v).IsTrader || !Defense.FacesThreat(em, v)) continue;
                    if (math.distance(em.GetComponentData<VillagerBody>(v).Position, banner) > Combat.CaptureReach) continue;
                    defender = true;
                    break;
                }
            }
            // The chief in the village: the second of its warnings, once while it is about.
            if (chief != Entity.Null && d <= Combat.ChiefInVillage && (s.Told & BannerTold.ChiefInVillage) == 0)
            {
                s.Told |= BannerTold.ChiefInVillage;
                ColonyLog.Attack(em, "O chefe orc entrou na vila! Ponha gente junto do estandarte.", em.GetComponentData<Raider>(chief).Feet);
            }
            else if ((chief == Entity.Null || d > Combat.ChiefInVillage + 10f) && s.Capture <= 0f) s.Told &= ~BannerTold.ChiefInVillage;

            float rate = Banners.Rate(takerNear, takerAt, defender);
            float before = s.Capture;
            s.Capture = math.clamp(s.Capture + rate * dt, 0f, Combat.BannerCaptureSeconds);
            float full = Combat.BannerCaptureSeconds;
            if (before <= 0f && s.Capture > 0f && (s.Told & BannerTold.Taking) == 0)
            {
                s.Told |= BannerTold.Taking;
                ColonyLog.Attack(em, "O estandarte está sendo tomado! Ponha alguém de pé junto dele para segurar o chefe.", home);
            }
            if (s.Capture >= full * Combat.CaptureHalf && (s.Told & BannerTold.Half) == 0)
            {
                s.Told |= BannerTold.Half;
                ColonyLog.Post(em, "O chefe já tomou metade do estandarte.", MessageKind.Danger, home);
            }
            if (s.Capture >= full * Combat.CaptureMost && (s.Told & BannerTold.Most) == 0)
            {
                s.Told |= BannerTold.Most;
                ColonyLog.Post(em, "O estandarte está quase tomado!", MessageKind.Danger, home);
            }
            if (s.Capture <= 0f) s.Told &= BannerTold.ChiefInVillage;
            if (chief != Entity.Null)
            {
                // The chief's pose: pulling at the banner while the meter rises (ColonyRenderSystem.DrawOrc).
                Raider r = em.GetComponentData<Raider>(chief);
                r.CaptureSeconds = rate > 0f ? s.Capture : 0f;
                em.SetComponentData(chief, r);
            }
            bool byChief = chief != Entity.Null && d <= Combat.ChiefAtBanner;
            if (s.Capture < full || (chief == Entity.Null && soldier == Entity.Null)) return;

            if (rules.Difficulty == Difficulty.Challenging)
            {
                Banners.Set(em, s);
                Banners.Defeat(em, now, "O estandarte foi tomado pelos orcs. A vila caiu.");
                return;
            }
            if (!byChief && soldier != Entity.Null)
            {
                // H3-2: o soldado mais perto arranca o estandarte e foge com ele para a vila dele.
                Raider st = em.GetComponentData<Raider>(soldier);
                st.State = RaiderState.Flee;
                st.HasPath = false;
                em.SetComponentData(soldier, st);
                em.AddComponent<BannerTaker>(soldier);
                Entity enemy = em.GetComponentData<NeighbourSoldier>(soldier).Town;
                s = new BannerState { Place = BannerPlace.Chief, At = st.Position, Deadline = s.Deadline, Town = enemy };
                ColonyLog.Attack(em, $"Um soldado de {em.GetComponentData<Town>(enemy).Name} arrancou o estandarte e foge com ele! Derrube-o antes que saia da vila.", st.Feet);
                return;
            }
            if (chief == Entity.Null) return;
            // Normal: the chief pulls it out and walks it home to the camp; the game goes on.
            Raider taker = em.GetComponentData<Raider>(chief);
            taker.CaptureSeconds = 0f;
            taker.State = RaiderState.Flee;
            taker.HasPath = false;
            em.SetComponentData(chief, taker);
            s = new BannerState { Place = BannerPlace.Chief, CampId = OrcCamps.IdOf(em, taker.CampId), At = taker.Position, Deadline = s.Deadline };
            ColonyLog.Attack(em, "O chefe arrancou o estandarte e o leva para o acampamento! Derrube-o antes que chegue lá.", taker.Feet);
        }
    }
}
