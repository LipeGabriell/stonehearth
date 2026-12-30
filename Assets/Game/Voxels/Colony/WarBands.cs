using System.Collections.Generic;
using System.Runtime.InteropServices;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// Um soldado de uma vila inimiga (H3-2): no bando de guerra ou de guarda em casa. Anda e luta
    /// como invasor (RaidSystem), com força de guarda; não leva cativo.
    /// </summary>
    public struct NeighbourSoldier : IComponentData
    {
        public Entity Town;
        /// <summary>De guarda na vila dele (não no bando).</summary>
        [MarshalAs(UnmanagedType.U1)] public bool AtHome;
    }

    /// <summary>O soldado que arrancou o estandarte e o leva para a vila dele (H1-4 com a regra da H3-2).</summary>
    public struct BannerTaker : IComponentData { }

    public static partial class War
    {
        /// <summary>Tests: o bando sai já (sem esperar a rota em segundo plano: TravelSystem.PlanAtOnce responde já).</summary>
        public static bool HasBandOut(EntityManager em, Entity town)
        {
            using var q = em.CreateEntityQuery(typeof(NeighbourSoldier));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                NeighbourSoldier s = em.GetComponentData<NeighbourSoldier>(e);
                if (s.Town == town && !s.AtHome) return true;
            }
            return false;
        }

        /// <summary>Soldados que a vila ainda tem (os mortos voltam em 5 dias).</summary>
        public static int Available(in Town t, in TownDiplomacy d) => math.max(0, BandSize(t.Population) - d.SoldiersDown);

        /// <summary>O ataque e a defesa de um invasor: o soldado vizinho tem força de guarda (e elmo com prosperidade 0,6).</summary>
        public static float RaiderAttack(EntityManager em, Entity e, RaiderKind kind) =>
            em.HasComponent<NeighbourSoldier>(e) ? DiplomacyRules.SoldierAttack : Combat.RaiderAttack(kind);

        public static float RaiderDefense(EntityManager em, Entity e, RaiderKind kind)
        {
            if (!em.HasComponent<NeighbourSoldier>(e)) return Combat.RaiderDefense(kind);
            Entity town = em.GetComponentData<NeighbourSoldier>(e).Town;
            bool helm = em.Exists(town) && em.HasComponent<Town>(town) && em.GetComponentData<Town>(town).Prosperity >= DiplomacyRules.SoldierHelmFrom;
            return DiplomacyRules.SoldierDefense + (helm ? DiplomacyRules.SoldierHelm : 0f);
        }

        /// <summary>
        /// O dia: os mortos voltam em 5 dias; chegada a hora e sem bando na rua, a vila manda o
        /// próximo (2 soldados, mais 1 a cada 20 de população, até 6), se tem soldado.
        /// </summary>
        static void DailyBand(EntityManager em, Entity town, double now, Difficulty difficulty)
        {
            TownDiplomacy d = Diplomacy.Of(em, town);
            if (!d.Enemy || d.Destroyed) return;
            Town t = em.GetComponentData<Town>(town);
            if (d.SoldiersDown > 0 && now >= d.SoldiersBackAt) d.SoldiersDown = 0;
            if (d.NextWarBand <= 0) d.NextWarBand = now + NextBand(t, now);
            if (difficulty != Difficulty.Peaceful && now >= d.NextWarBand && !HasBandOut(em, town) && Available(t, d) > 0 && now >= d.RuinUntil)
            {
                d.WarBandPending = true;
                d.NextWarBand = now + NextBand(t, now);
            }
            Diplomacy.Set(em, town, d);
        }

        static void UpdateBands(EntityManager em, TravelSystem travel, RaidSystem raids, double now, List<int3> scratch)
        {
            using var q = em.CreateEntityQuery(typeof(Town), typeof(TownDiplomacy));
            using var towns = q.ToEntityArray(Allocator.Temp);
            foreach (Entity town in towns)
            {
                TownDiplomacy d = em.GetComponentData<TownDiplomacy>(town);
                if (!d.Enemy) continue;
                if (d.WarBandPending && travel != null && raids != null) Depart(em, town, travel, raids, now, scratch);
                if (!d.Destroyed) Assault(em, town, now);
            }
        }

        /// <summary>O bando sai quando a rota da vila dele ao estandarte fica pronta: soldados (invasores com a marca da vila), em viagem.</summary>
        static void Depart(EntityManager em, Entity town, TravelSystem travel, RaidSystem raids, double now, List<int3> scratch)
        {
            if (!Threats.BigFree(em, now)) return; // sem vaga, o bando espera pronto (EXTRA-11, 7.1)
            Town t = em.GetComponentData<Town>(town);
            int3 banner = Banners.HomeCell(em);
            RouteAnswer answer = travel.RouteLater(town, Trade.TownGate(em, t), banner, scratch, nearWithin: CampRules.AnyDistance); // F-001: sem escalar
            if (answer == RouteAnswer.Waiting) return;
            TownDiplomacy d = Diplomacy.Of(em, town);
            d.WarBandPending = false;
            Diplomacy.Set(em, town, d);
            if (answer != RouteAnswer.Found) return;
            if (scratch.Count == 1) scratch.Add(scratch[0]); // cercados em casa: abrem caminho dali
            int size = math.min(BandSize(t.Population), Available(t, d));
            var members = new List<Entity>();
            for (int i = 0; i < size; i++)
            {
                Entity o = raids.Spawn(scratch[0], RaiderKind.Raider);
                em.AddComponentData(o, new NeighbourSoldier { Town = town });
                members.Add(o);
            }
            Entity g = travel.SendFromAfar(members, scratch, TravelFaction.Orcs, TravelErrand.WarBand, "a vila");
            if (g == Entity.Null) { foreach (Entity o in members) em.DestroyEntity(o); return; }
            ColonyLog.Attack(em, $"Um bando de guerra de {t.Name} ({size} soldados) vem para a vila!", banner);
        }

        /// <summary>O bando chegou à área da vila: de onde foge depois é dali (não da vila deles, longe).</summary>
        internal static void Arrived(EntityManager em, Entity g, int3 cell)
        {
            foreach (TravelMember m in em.GetBuffer<TravelMember>(g))
            {
                if (!em.Exists(m.Member) || !em.HasComponent<NeighbourSoldier>(m.Member)) continue;
                Raider r = em.GetComponentData<Raider>(m.Member);
                r.Home = cell;
                em.SetComponentData(m.Member, r);
            }
        }

        /// <summary>Soldados do bando no mundo, a até tantos blocos de um ponto.</summary>
        public static int SoldiersNear(EntityManager em, float3 at, float reach)
        {
            int n = 0;
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<NeighbourSoldier>(), ComponentType.ReadOnly<Raider>(), ComponentType.Exclude<Travelling>());
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                if (em.GetComponentData<NeighbourSoldier>(e).AtHome) continue;
                Raider r = em.GetComponentData<Raider>(e);
                if (r.Health > 0f && math.distance(r.Position, at) <= reach) n++;
            }
            return n;
        }

        /// <summary>Soldados do bando de uma vila de pé no mundo (não em casa).</summary>
        public static int BandInWorld(EntityManager em, Entity town)
        {
            int n = 0;
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<NeighbourSoldier>(), ComponentType.ReadOnly<Raider>(), ComponentType.Exclude<Travelling>());
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                NeighbourSoldier s = em.GetComponentData<NeighbourSoldier>(e);
                if (s.Town == town && !s.AtHome && em.GetComponentData<Raider>(e).Health > 0f) n++;
            }
            return n;
        }

        /// <summary>Um soldado caiu: −1 de população da vila dele, que não o repõe antes de 5 dias.</summary>
        public static void SoldierFell(EntityManager em, Entity soldier, int3 at, double now)
        {
            Entity town = em.GetComponentData<NeighbourSoldier>(soldier).Town;
            if (!em.Exists(town) || !em.HasComponent<Town>(town)) return;
            Town t = em.GetComponentData<Town>(town);
            t.Population = math.max(0, t.Population - 1);
            em.SetComponentData(town, t);
            TownDiplomacy d = Diplomacy.Of(em, town);
            d.SoldiersDown++;
            d.SoldiersBackAt = now + DiplomacyRules.SoldierBackDays * WorldTime.DayLength;
            Diplomacy.Set(em, town, d);
            ColonyLog.Post(em, $"Um soldado de {t.Name} foi morto.", MessageKind.Danger, at);
        }

        // ------------------------------------------------------------------ a vila inimiga atacada

        /// <summary>A porta da casa do chefe: a frente da primeira casa erguida.</summary>
        public static int3 ChiefDoor(EntityManager em, in Town t)
        {
            int3 house = TownFolk.House(VoxelWorldBootstrap.TerrainContextOf(em), t, 0);
            return house + new int3(0, 0, -2);
        }

        /// <summary>
        /// A vila inimiga com a área carregada: os soldados que ela tem ficam de guarda em casa (como
        /// invasores, que a gente do jogador combate). Com todos caídos, quem está à porta da casa do
        /// chefe a quebra (10 s) e a vila fica arrasada para sempre.
        /// </summary>
        static void Assault(EntityManager em, Entity town, double now)
        {
            Town t = em.GetComponentData<Town>(town);
            int3 gate = Trade.TownGate(em, t);
            var reader = VoxelReader.Create(em);
            if (!reader.IsLoaded(gate)) { HomeGuards(em, town, 0); return; }
            TownDiplomacy d = Diplomacy.Of(em, town);
            int home = HasBandOut(em, town) ? 0 : Available(t, d);
            HomeGuards(em, town, home);
            if (home > 0 || CountHome(em, town) > 0) { d.DoorWork = 0f; Diplomacy.Set(em, town, d); return; }
            int3 door = ChiefDoor(em, t);
            bool at = false;
            using (var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerBody)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity v in all)
                {
                    if (em.GetComponentData<Villager>(v).IsTrader || em.HasComponent<KnockedOut>(v) || em.HasComponent<Travelling>(v)) continue;
                    if (math.distance(em.GetComponentData<VillagerBody>(v).Position.xz, VillagerBody.Centre(door).xz) <= DoorReach) at = true;
                }
            if (!at) return;
            d.DoorWork += (float)math.max(0.0, now - (d.DoorAt > 0 ? d.DoorAt : now));
            d.DoorAt = now;
            Diplomacy.Set(em, town, d);
            if (d.DoorWork >= DoorSeconds) Raze(em, town, now);
        }

        public const float DoorSeconds = 10f, DoorReach = 3f;

        static int CountHome(EntityManager em, Entity town)
        {
            int n = 0;
            using var q = em.CreateEntityQuery(typeof(NeighbourSoldier), typeof(Raider));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                NeighbourSoldier s = em.GetComponentData<NeighbourSoldier>(e);
                if (s.Town == town && s.AtHome) n++;
            }
            return n;
        }

        /// <summary>Tantos soldados de guarda na vila (entram os que faltam, saem os que sobram).</summary>
        static void HomeGuards(EntityManager em, Entity town, int want)
        {
            var have = new List<Entity>();
            using (var q = em.CreateEntityQuery(typeof(NeighbourSoldier), typeof(Raider)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                {
                    NeighbourSoldier s = em.GetComponentData<NeighbourSoldier>(e);
                    if (s.Town == town && s.AtHome) have.Add(e);
                }
            if (want <= 0) { foreach (Entity e in have) if (em.GetComponentData<Raider>(e).Health >= em.GetComponentData<Raider>(e).MaxHealth) em.DestroyEntity(e); return; }
            if (have.Count >= want) return;
            RaidSystem raids = em.World.GetExistingSystemManaged<RaidSystem>();
            if (raids == null) return;
            Town t = em.GetComponentData<Town>(town);
            var reader = VoxelReader.Create(em);
            int3 gate = Trade.TownGate(em, t);
            if (!Nav.TryStandNear(ref reader, gate.xz, gate.y, 8, out int3 at)) return;
            for (int i = have.Count; i < want; i++)
            {
                Entity o = raids.Spawn(at, RaiderKind.Raider);
                em.AddComponentData(o, new NeighbourSoldier { Town = town, AtHome = true });
            }
        }

        /// <summary>
        /// A vila inimiga arrasada para sempre: fica a ruína, os figurantes somem, os bandos param; no
        /// chão, 20 de cada item que ela produzia; um estandarte do jogador guardado lá volta; as outras
        /// vilas dão −0,10.
        /// </summary>
        public static void Raze(EntityManager em, Entity town, double now)
        {
            TownDiplomacy d = Diplomacy.Of(em, town);
            if (d.Destroyed) return;
            d.Destroyed = true;
            d.WarBandPending = false;
            Diplomacy.Set(em, town, d);
            Town t = em.GetComponentData<Town>(town);
            t.Population = 0;
            em.SetComponentData(town, t);
            int3 gate = Trade.TownGate(em, t);
            StockpileOps.Drop(em, t.Produces1, DiplomacyRules.RuinGoods, gate, FlowCause.Found);
            if (t.Produces2 != t.Produces1) StockpileOps.Drop(em, t.Produces2, DiplomacyRules.RuinGoods, gate, FlowCause.Found);
            using (var q = em.CreateEntityQuery(typeof(Town)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity other in all)
                    if (other != town && em.GetComponentData<Town>(other).Known) Diplomacy.Change(em, other, -DiplomacyRules.RazedForeverOthers);
            ColonyLog.Post(em, $"{t.Name} foi arrasada. A guerra acabou.", MessageKind.Goal, gate);
            BannerState s = Banners.Of(em);
            if (s.Place == BannerPlace.Town && s.Town == town) Banners.Raised(em, "O estandarte foi recuperado na vila arrasada e voltou ao seu lugar.");
        }

        /// <summary>
        /// Atacar a vila inimiga (como em H1-3): os lutadores livres da vila vão em viagem até ela e
        /// lutam com os soldados de guarda; caídos todos, quebram a porta da casa do chefe.
        /// </summary>
        public static bool SendAssault(EntityManager em, Entity town, out string why)
        {
            why = null;
            if (!Diplomacy.Enemy(em, town) || Diplomacy.Of(em, town).Destroyed) { why = "não é inimiga"; return false; }
            if (!TownRaids.SendHelp(em, town, out why)) return false;
            using var q = em.CreateEntityQuery(typeof(TownRescue));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in all)
            {
                TownRescue r = em.GetComponentData<TownRescue>(v);
                if (r.Town != town) continue;
                r.Assault = true;
                em.SetComponentData(v, r);
            }
            return true;
        }
    }

    public partial class RaidSystem
    {
        /// <summary>
        /// H3-2: um soldado de uma vila inimiga. De guarda em casa: vai em quem do jogador chega perto, ou
        /// fica no meio da vila. No bando: com 4 ou mais de pé, vai ao estandarte (a regra de H1-4); com
        /// menos, saqueia como invasor. O que arrancou o estandarte foge com ele.
        /// </summary>
        bool SoldierWalk(Entity e, ref Raider r, Entity colony, int3 banner, float dt, double now, ref VoxelReader world, bool bannerHome)
        {
            EntityManager em = EntityManager;
            NeighbourSoldier s = em.GetComponentData<NeighbourSoldier>(e);
            if (s.AtHome)
            {
                if (!em.Exists(s.Town) || !em.HasComponent<Town>(s.Town)) { r.State = RaiderState.Gone; return true; }
                int3 goal = Trade.TownGate(em, em.GetComponentData<Town>(s.Town));
                float best = TravelRules.QuietReach;
                using (var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerBody)))
                using (var all = q.ToEntityArray(Allocator.Temp))
                    foreach (Entity v in all)
                    {
                        if (em.GetComponentData<Villager>(v).IsTrader || em.HasComponent<KnockedOut>(v) || em.HasComponent<Travelling>(v)) continue;
                        VillagerBody b = em.GetComponentData<VillagerBody>(v);
                        float d = math.distance(b.Position, r.Position);
                        if (d >= best) continue;
                        best = d;
                        goal = b.Feet;
                    }
                r.State = RaiderState.Approach;
                GoTo(e, ref r, goal, dt, now, ref world);
                return true;
            }
            if (em.HasComponent<OnJourney>(e)) return false;
            if (r.State == RaiderState.Approach && bannerHome && War.BandInWorld(em, s.Town) >= DiplomacyRules.BannerSoldiers)
            {
                TakeBanner(e, ref r, banner, dt, now, ref world);
                return true;
            }
            return false; // saqueia como invasor (Walk)
        }
    }
}
