using System.Collections.Generic;
using System.Runtime.InteropServices;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>What the attackers do at the orc camp (H1-3; the banner taken back, H1-4).</summary>
    public enum CampObjective : byte { FreeCaptives, Loot, BurnDepot, Totem, Banner }

    /// <summary>Where the attack is: on the road there, at the camp, or on the way home.</summary>
    public enum AssaultPhase : byte { Going, Fighting, Homeward }

    /// <summary>
    /// The village's attack on the orc camp (H1-3), on the colony while it lasts: the objective,
    /// where the group is, who works the objective now. The members carry <see cref="Assaulting"/>.
    /// </summary>
    public struct CampAssault : IComponentData
    {
        /// <summary>O acampamento atacado.</summary>
        public int CampId;
        public CampObjective Objective;
        public AssaultPhase Phase;
        /// <summary>The player called the group back (acted on at the next look).</summary>
        [MarshalAs(UnmanagedType.U1)] public bool RetreatOrdered;
        /// <summary>Homeward beaten (not with the objective done).</summary>
        [MarshalAs(UnmanagedType.U1)] public bool Retreating;
        /// <summary>The road there was found (the plan is made in the background: without one the group never leaves).</summary>
        [MarshalAs(UnmanagedType.U1)] public bool Departed;
        /// <summary>The fighter working the objective now (Null: nobody, orcs too near).</summary>
        public Entity Worker;
        /// <summary>Not before then: going home again (no way was found) or telling again that the totem waits for the chief.</summary>
        public double RetryAt, ToldChiefAt;
    }

    /// <summary>A villager of the attack on the camp: a fighter, or a captive freed who walks home with them.</summary>
    public struct Assaulting : IComponentData
    {
        [MarshalAs(UnmanagedType.U1)] public bool Freed;
        /// <summary>Health at the last look: less now, and they were struck (their work stops).</summary>
        public float LastHealth;
    }

    /// <summary>
    /// The attack on the orc camp (H1-3): who may go, sending them, the objective and the retreat;
    /// what each objective does when done; the camp destroyed. The fight itself is the village's
    /// (RaidSystem); the attackers' steps are the villagers' (VillagerSystem.Assault); the clock of
    /// it all is <see cref="CampAssaultSystem"/>.
    /// </summary>
    public static partial class CampAssaults
    {
        public static bool Has(EntityManager em, out Entity colony, out CampAssault a)
        {
            colony = Colony.Ensure(em);
            a = default;
            if (!em.HasComponent<CampAssault>(colony)) return false;
            a = em.GetComponentData<CampAssault>(colony);
            return true;
        }

        public static bool Out(EntityManager em) => em.HasComponent<CampAssault>(Colony.Ensure(em));

        public static List<Entity> Members(EntityManager em)
        {
            var list = new List<Entity>();
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Assaulting>(), ComponentType.ReadOnly<Villager>());
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all) list.Add(e);
            return list;
        }

        public static string Name(CampObjective o) => o switch
        {
            CampObjective.FreeCaptives => "soltar os cativos",
            CampObjective.Loot => "recuperar o saque",
            CampObjective.BurnDepot => "queimar o depósito",
            CampObjective.Banner => "retomar o estandarte",
            _ => "derrubar o totem",
        };

        static string Doing(CampObjective o) => o switch
        {
            CampObjective.FreeCaptives => "abrindo a jaula",
            CampObjective.Loot => "pegando o saque",
            CampObjective.BurnDepot => "pondo fogo no depósito",
            CampObjective.Banner => "arrancando o estandarte",
            _ => "derrubando o totem",
        };

        /// <summary>Seconds of work an objective takes (the loot: none, each takes a pile).</summary>
        public static float Seconds(CampObjective o, CampTier tier = CampTier.Small) => o switch
        {
            CampObjective.FreeCaptives => CampRules.FreeSeconds,
            CampObjective.BurnDepot => CampRules.BurnSeconds,
            CampObjective.Totem => CampTiers.TotemSeconds(tier),
            CampObjective.Banner => CampRules.RetakeSeconds,
            _ => 0f,
        };

        static CampStructureKind Where(CampObjective o) => o switch
        {
            CampObjective.FreeCaptives => CampStructureKind.Cage,
            CampObjective.Totem => CampStructureKind.Totem,
            CampObjective.Banner => CampStructureKind.Totem, // staked beside it (Banners.CampSpot)
            _ => CampStructureKind.Depot,
        };

        /// <summary>O acampamento de que se fala: o pedido, o atacado agora ou o de frente.</summary>
        static int Camp(EntityManager em, int campId) => campId != 0 ? campId : Has(em, out _, out CampAssault a) && a.CampId != 0 ? a.CampId : OrcCamps.FrontCamp(em).CampId;

        /// <summary>The cell an objective is worked at: its structure's, or where the banner stands or lies in the camp.</summary>
        public static bool Spot(EntityManager em, CampObjective o, out int3 cell, int campId = 0)
        {
            cell = default;
            if (o == CampObjective.Banner)
            {
                if (!Banners.AtTheCamp(em, Camp(em, campId))) return false;
                cell = Banners.Of(em).Cell;
                return true;
            }
            if (!Target(em, o, out _, out CampStructure s, campId)) return false;
            cell = s.Cell;
            return true;
        }

        /// <summary>How far the objective's work is (0 to 1; the loot has none).</summary>
        public static float Progress(EntityManager em, CampObjective o)
        {
            float need = Seconds(o, OrcCamps.Of(em, Camp(em, 0), out _, out OrcCamp at) ? at.Tier : CampTier.Small);
            if (need <= 0f) return 0f;
            if (o == CampObjective.Banner) return math.saturate(Banners.Of(em).Work / need);
            return Target(em, o, out _, out CampStructure s) ? math.saturate(s.Work / need) : 0f;
        }

        /// <summary>The structure an objective is worked at.</summary>
        public static bool Target(EntityManager em, CampObjective o, out Entity e, out CampStructure s, int campId = 0)
        {
            campId = Camp(em, campId);
            e = Entity.Null;
            s = default;
            using var q = em.CreateEntityQuery(typeof(CampStructure));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity c in all)
            {
                CampStructure cs = em.GetComponentData<CampStructure>(c);
                if (cs.Kind != Where(o) || cs.CampId != campId) continue;
                e = c;
                s = cs;
                return true;
            }
            return false;
        }

        /// <summary>Why a fighter cannot go (null: they can).</summary>
        public static string Unfit(EntityManager em, Entity v)
        {
            Villager who = em.GetComponentData<Villager>(v);
            if (!Professions.Fights(who.Profession) || who.IsTrader || em.HasComponent<Child>(v)) return "não luta";
            if (em.HasComponent<KnockedOut>(v)) return "precisa de tratamento";
            if (em.HasComponent<Captive>(v)) return "em cativeiro";
            if (em.HasComponent<OnJourney>(v)) return "fora";
            if (em.HasComponent<Assaulting>(v)) return "no ataque";
            VillagerNeeds n = em.GetComponentData<VillagerNeeds>(v);
            if (n.Food < CampRules.MinNeedToGo) return "com fome";
            if (n.Energy < CampRules.MinNeedToGo) return "com sono";
            return null;
        }

        /// <summary>Every fighter of the village, and why each cannot go (null: ready).</summary>
        public static List<(Entity v, string why)> Fighters(EntityManager em)
        {
            var list = new List<(Entity, string)>();
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Villager>(), ComponentType.ReadOnly<VillagerBody>(), ComponentType.ReadOnly<VillagerNeeds>());
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in all)
            {
                Villager who = em.GetComponentData<Villager>(v);
                if (who.IsTrader || !Professions.Fights(who.Profession) || em.HasComponent<Child>(v)) continue;
                list.Add((v, Unfit(em, v)));
            }
            return list;
        }

        /// <summary>The fighters ready to go: everyone ticked by default (H1-3).</summary>
        public static List<Entity> Ready(EntityManager em)
        {
            var list = new List<Entity>();
            foreach (var (v, why) in Fighters(em)) if (why == null && list.Count < CampTiers.MostAttackers) list.Add(v);
            return list;
        }

        /// <summary>Why no attack can be sent now (null: it can), whoever goes.</summary>
        public static string Blocked(EntityManager em, int campId = 0)
        {
            if (!OrcCamps.Of(em, campId, out _, out OrcCamp camp) || !camp.Built) return "não há acampamento";
            if (Out(em)) return "já há um grupo no acampamento";
            if (Defense.RaidersAround(em)) return "invasores na vila";
            if (Ready(em).Count == 0) return "ninguém em condição de lutar";
            return null;
        }

        /// <summary>Why an objective cannot be taken up now (null: it can).</summary>
        public static string Unworkable(EntityManager em, CampObjective o, int campId = 0)
        {
            campId = Camp(em, campId);
            switch (o)
            {
                case CampObjective.FreeCaptives:
                    return Defense.Captives(em, campId).Count == 0 ? "ninguém na jaula" : null;
                case CampObjective.Loot:
                    return LootPiles(em, campId) == 0 ? "nada no depósito" : null;
                case CampObjective.BurnDepot:
                    return Target(em, o, out _, out CampStructure depot, campId) && depot.Burnt ? "o depósito já queimou" : null;
                case CampObjective.Banner:
                    return Banners.AtTheCamp(em, campId) ? null : "o estandarte não está lá"; // the chief alive or not (H1-4)
            }
            return null;
        }

        /// <summary>The totem waits for the chief: "the chief is at the camp" (null when it may fall).</summary>
        public static string TotemBlock(EntityManager em, int campId = 0) => ChiefAtCamp(em, campId) ? "totem: o chefe está no acampamento" : null;

        /// <summary>Is the chief alive at its camp (not out with the band)?</summary>
        public static bool ChiefAtCamp(EntityManager em, int campId = 0)
        {
            if (!OrcCamps.Of(em, Camp(em, campId), out _, out OrcCamp camp) || !camp.Built) return false;
            float3 totem = VillagerBody.Centre(camp.Center);
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Raider>(), ComponentType.Exclude<Travelling>());
            using var all = q.ToComponentDataArray<Raider>(Allocator.Temp);
            foreach (Raider r in all)
                if (r.Kind == RaiderKind.Chief && r.Health > 0f && OrcCamps.Same(em, r.CampId, camp.CampId) && math.distance(r.Position.xz, totem.xz) <= camp.Radius + CampRules.ChaseBlocks)
                    return true;
            return false;
        }

        /// <summary>Piles in the depot: each kind of loot is taken a carry's worth at a time.</summary>
        public static int LootPiles(EntityManager em, int campId = 0)
        {
            if (!OrcCamps.Of(em, Camp(em, campId), out Entity home, out _)) return 0;
            int n = 0;
            foreach (CampLoot l in em.GetBuffer<CampLoot>(home))
                if (l.Count > 0) n += (l.Count + ItemCatalog.CarryLimit(l.Item) - 1) / ItemCatalog.CarryLimit(l.Item);
            return n;
        }

        /// <summary>
        /// Send fighters to attack the camp with an objective. They walk there as a group on the
        /// road (BASE-2), to the camp's edge on the village's side. False, and why, when it cannot
        /// be: no camp, a group already out, raiders in the village, someone unfit, no way there.
        /// </summary>
        public static bool Send(EntityManager em, List<Entity> who, CampObjective objective, out string why, int campId = 0)
        {
            why = null;
            Entity colony = Colony.Ensure(em);
            if (!OrcCamps.Of(em, campId, out _, out OrcCamp camp) || !camp.Built) { why = "não há acampamento"; return false; }
            if (Out(em)) { why = "já há um grupo no acampamento"; return false; }
            if (Defense.RaidersAround(em)) { why = "invasores na vila"; return false; }
            if (who == null || who.Count == 0) { why = "ninguém em condição de lutar"; return false; }
            if (who.Count > CampTiers.MostAttackers) { why = $"no máximo {CampTiers.MostAttackers} lutadores"; return false; }
            foreach (Entity v in who)
            {
                string unfit = Unfit(em, v);
                if (unfit != null) { why = $"{em.GetComponentData<Villager>(v).Name}: {unfit}"; return false; }
            }
            why = Unworkable(em, objective, camp.CampId);
            if (why != null) return false;
            if (!Travel.Send(em, who, Approach(em, camp), TravelFaction.Village, "o acampamento orc", TravelErrand.Assault, out _, out why)) return false;
            em.AddComponentData(colony, new CampAssault { CampId = camp.CampId, Objective = objective, Phase = AssaultPhase.Going });
            foreach (Entity v in who)
                em.AddComponentData(v, new Assaulting { LastHealth = em.GetComponentData<VillagerNeeds>(v).Health });
            ColonyLog.Post(em, $"{who.Count} {(who.Count == 1 ? "lutador partiu" : "lutadores partiram")} para atacar o acampamento do clã {ClanRules.Name(camp.Clan)}: {Name(objective)}.", MessageKind.Danger, camp.Center);
            return true;
        }

        /// <summary>Where the group walks to: the camp's edge on the village's side.</summary>
        public static int3 Approach(EntityManager em, in OrcCamp camp)
        {
            int3 banner = Defense.RallyPoint(em);
            float2 forward = math.normalizesafe((float2)(banner.xz - camp.Center.xz), new float2(1, 0));
            int2 xz = camp.Center.xz + (int2)math.round(forward * camp.Radius);
            return new int3(xz.x, camp.Center.y, xz.y);
        }

        /// <summary>The player changes the objective (at any time). False, and why, when it cannot be taken up.</summary>
        public static bool Choose(EntityManager em, CampObjective objective, out string why)
        {
            why = null;
            if (!Has(em, out Entity colony, out CampAssault a)) { why = "não há grupo no acampamento"; return false; }
            if (a.Phase == AssaultPhase.Homeward) { why = "o grupo já está voltando"; return false; }
            why = Unworkable(em, objective);
            if (why != null) return false;
            a.Objective = objective;
            a.Worker = Entity.Null;
            em.SetComponentData(colony, a);
            return true;
        }

        /// <summary>The player calls the group back.</summary>
        public static void Retreat(EntityManager em)
        {
            if (!Has(em, out Entity colony, out CampAssault a) || a.Phase == AssaultPhase.Homeward) return;
            a.RetreatOrdered = true;
            em.SetComponentData(colony, a);
        }

        /// <summary>O ataque não saiu (a viagem já disse por quê, uma vez): ninguém mais é dele.</summary>
        public static void CallOff(EntityManager em)
        {
            foreach (Entity v in Members(em)) em.RemoveComponent<Assaulting>(v);
            Entity colony = Colony.Ensure(em);
            if (em.HasComponent<CampAssault>(colony)) em.RemoveComponent<CampAssault>(colony);
        }

        /// <summary>Is this fighter below the line they fall back at (the village's own, by Courage)?</summary>
        public static bool Spent(EntityManager em, Entity v)
        {
            if (em.HasComponent<KnockedOut>(v)) return true;
            Villager who = em.GetComponentData<Villager>(v);
            float below = 0.25f + (1f - math.saturate(Lives.FightCourage(em, v, who) / 100f)) * 0.25f;
            return em.GetComponentData<VillagerNeeds>(v).Health < below;
        }

        /// <summary>A fighter of the attack takes a pile from the depot (a carry's worth of one kind):
        /// the camp's supply drops for it. False when there is none.</summary>
        public static bool TakePile(EntityManager em, Entity v)
        {
            if (!OrcCamps.Of(em, Camp(em, 0), out Entity home, out OrcCamp camp)) return false;
            if (em.GetComponentData<Carrying>(v).Count > 0) return false;
            DynamicBuffer<CampLoot> loot = em.GetBuffer<CampLoot>(home);
            for (int i = 0; i < loot.Length; i++)
            {
                CampLoot l = loot[i];
                if (l.Count <= 0) continue;
                int n = math.min(l.Count, ItemCatalog.CarryLimit(l.Item));
                l.Count -= n;
                if (l.Count == 0) loot.RemoveAt(i);
                else loot[i] = l;
                em.SetComponentData(v, new Carrying { Item = l.Item, Count = n, UnitCost = ItemCatalog.Value(l.Item) });
                Pieces.Recovered(em, l.Item, n, Settlements.HomeOf(em, v)); // Ofícios: o saque recuperado volta com a peça
                OrcCamps.AddSupply(ref camp, -CampRules.SupplyPerPile);
                em.SetComponentData(home, camp);
                return true;
            }
            return false;
        }

        /// <summary>What the worker is doing, for their status line.</summary>
        public static string DoingOf(CampObjective o) => Doing(o);

        // ------------------------------------------------------------------ the objectives done

        /// <summary>The captives in the cage are let out: they walk home with the group.</summary>
        public static void FreeCaptives(EntityManager em, List<Entity> party, double now, int campId = 0)
        {
            List<Entity> captives = Defense.Captives(em, Camp(em, campId));
            if (captives.Count == 0) return;
            foreach (Entity c in captives)
            {
                if (em.HasComponent<Captive>(c)) em.RemoveComponent<Captive>(c);
                if (em.HasComponent<KnockedOut>(c)) em.RemoveComponent<KnockedOut>(c);
                VillagerNeeds n = em.GetComponentData<VillagerNeeds>(c);
                n.Health = math.max(n.Health, 0.3f);
                n.Food = math.max(n.Food, 0.3f);
                em.SetComponentData(c, n);
                VillagerBody b = em.GetComponentData<VillagerBody>(c);
                b.Sleeping = false;
                em.SetComponentData(c, b);
                em.SetComponentData(c, new PathState());
                var freed = new Assaulting { Freed = true, LastHealth = n.Health };
                if (em.HasComponent<Assaulting>(c)) em.SetComponentData(c, freed);
                else em.AddComponentData(c, freed);
            }
            if (party != null)
                foreach (Entity rescuer in party)
                {
                    if (!em.Exists(rescuer) || em.GetComponentData<Assaulting>(rescuer).Freed) continue;
                    Deeds.Add(em, rescuer, DeedKind.Rescued);
                    Thoughts.Add(em, rescuer, ThoughtKind.BroughtCaptivesHome, now);
                }
            Lives.OnCaptivesFreed(em, party, captives); // H3-4
            Milestones.MarkRescue(em);
            TownStances.OnVictory(em);
            ColonyLog.Post(em, $"{captives.Count} {(captives.Count == 1 ? "morador saiu da jaula e volta" : "moradores saíram da jaula e voltam")} com o grupo.", MessageKind.Goal);
        }

        /// <summary>The depot burns with what it held: the camp's supply falls, the loot is lost.</summary>
        public static void Burn(EntityManager em, Entity depot)
        {
            CampStructure s = em.GetComponentData<CampStructure>(depot);
            if (!OrcCamps.Of(em, s.CampId, out Entity home, out OrcCamp camp)) return;
            float lost = CampTiers.MostSupply(camp.Tier) * CampTiers.BurnShare;
            OrcCamps.AddSupply(ref camp, -lost);
            bool shrank = CampTiers.Burnt(ref camp, em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds);
            em.SetComponentData(home, camp);
            em.GetBuffer<CampLoot>(home).Clear();
            Entity orcs = Pieces.Orcs(em); // Ofícios: as peças queimam com o saque
            foreach (Piece p in Pieces.Of(em, orcs)) Pieces.Trim(em, orcs, p.Item);
            s.Burnt = true;
            s.Level = 0;
            em.SetComponentData(depot, s);
            ColonyLog.Post(em, $"O depósito do acampamento queimou com tudo o que havia dentro (suprimento −{lost:0}).", MessageKind.Goal, s.Cell);
            if (shrank) ColonyLog.Post(em, $"O acampamento do clã {ClanRules.Name(camp.Clan)} encolheu.", MessageKind.Goal, s.Cell);
        }

        /// <summary>
        /// The camp is destroyed (its totem down): the orcs left run for the edge of the map and are
        /// gone, the band and the patrol out too; the loot left in the depot lies on the ground; the
        /// captives come out; the structures stay as ruins, the totem fallen; another band settles
        /// elsewhere in some days (the camp's ReturnAt).
        /// </summary>
        public static void Destroy(EntityManager em, double now, int campId = 0)
        {
            if (!OrcCamps.Of(em, campId, out Entity home, out OrcCamp camp)) return;
            campId = camp.CampId;
            Entity colony = Colony.Ensure(em);
            bool attack = Has(em, out _, out CampAssault a) && OrcCamps.Same(em, a.CampId, campId);
            if (attack) Fame.Win(em, NotorietyRules.PerCamp);
            // H1-4: the village's banner there: the days stop, and the group takes it (or it lies on the ground).
            Banners.CampFell(em, attack && a.Phase == AssaultPhase.Fighting ? Members(em) : null, now, campId);
            int3 banner = Defense.RallyPoint(em);
            // The ruins.
            int3 depotCell = camp.Center;
            using (var q = em.CreateEntityQuery(typeof(CampStructure)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                {
                    CampStructure s = em.GetComponentData<CampStructure>(e);
                    if (s.CampId != campId) continue;
                    if (s.Kind == CampStructureKind.Depot) depotCell = s.Cell;
                    float2 facing = s.Kind == CampStructureKind.Totem ? (float2)banner.xz : (float2)camp.Center.xz;
                    Entity ruin = em.CreateEntity(typeof(CampRuin));
                    em.SetName(ruin, "CampRuin");
                    em.SetComponentData(ruin, new CampRuin { Kind = s.Kind, Cell = s.Cell, Slot = s.Slot, Level = s.Level, Burnt = s.Burnt, Facing = OrcCamps.Facing(s.Cell, facing) });
                    em.DestroyEntity(e);
                }
            // What was left in the depot lies on the ground, to be fetched.
            {
                using NativeArray<CampLoot> loot = em.GetBuffer<CampLoot>(home).ToNativeArray(Allocator.Temp);
                em.GetBuffer<CampLoot>(home).Clear();
                foreach (CampLoot l in loot) if (l.Count > 0) StockpileOps.Drop(em, l.Item, l.Count, depotCell, FlowCause.Found);
                foreach (CampLoot l in loot) if (l.Count > 0) Pieces.Recovered(em, l.Item, l.Count, Settlements.Of(em, (float3)depotCell)); // Ofícios
            }
            em.GetBuffer<CampNotice>(home).Clear();
            // The captives come out: with the group if there is one, else home.
            var held = new List<Entity>();
            using (var q = em.CreateEntityQuery(typeof(Captive)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity v in all) if (OrcCamps.Same(em, em.GetComponentData<Captive>(v).CampId, campId)) held.Add(v);
            foreach (Entity v in held)
            {
                Captive c = em.GetComponentData<Captive>(v);
                if (c.Carrier != Entity.Null && em.Exists(c.Carrier) && em.HasComponent<Raider>(c.Carrier))
                {
                    Raider carrier = em.GetComponentData<Raider>(c.Carrier);
                    carrier.Carrying = Entity.Null;
                    em.SetComponentData(c.Carrier, carrier);
                }
                if (attack && a.Phase == AssaultPhase.Fighting && c.AtCamp) continue; // freed below, with the group
                Defense.Release(em, v);
            }
            if (attack && a.Phase == AssaultPhase.Fighting) FreeCaptives(em, Members(em), now, campId);
            // The orcs run, the patrol and the band with them.
            if (em.HasComponent<RaidWarning>(colony) && OrcCamps.Same(em, em.GetComponentData<RaidWarning>(colony).CampId, campId)) em.RemoveComponent<RaidWarning>(colony);
            if (em.HasComponent<PostBand>(colony) && OrcCamps.Same(em, em.GetComponentData<PostBand>(colony).CampId, campId)) em.RemoveComponent<PostBand>(colony);
            // Com outro acampamento do clã de pé, quem está fora vai para o mais perto (EXTRA-11, 11); sem nenhum, foge.
            OrcCamps.Rehome(em, camp);
            OrcPatrols.Scatter(em, campId, everyone: true);
            camp.Cleared = true;
            camp.Band = BandPhase.None;
            camp.BandArrived = false;
            var random = Random.CreateFromIndex((uint)(now * 7.0) + 17u);
            camp.ReturnAt = now + random.NextFloat(CampRules.ReturnMinDays, CampRules.ReturnMaxDays) * WorldTime.DayLength;
            em.SetComponentData(home, camp);
            if (camp.Far)
            {
                em.DestroyEntity(home); // o de um clã que migrou não volta
                Migration.CampFell(em, camp, now);
            }
            TownStances.OnVictory(em);
            ColonyLog.Post(em, $"O acampamento do clã {ClanRules.Name(camp.Clan)} foi destruído! Os orcs que sobraram fugiram, e a região está livre por ora.", MessageKind.Goal, depotCell);
        }
    }

    /// <summary>
    /// The attack on the camp as it goes (H1-3): the group arriving, the objective worked when no
    /// orc is within reach of it (stopped while the worker is struck, taken up where it was left),
    /// the retreat (ordered, or on its own when half the group is down or spent), and who comes
    /// home: each fighter on their feet carries one who fell; the others are taken to the cage.
    /// </summary>
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(RaidSystem))]
    public partial class CampAssaultSystem : SystemBase
    {
        readonly List<Entity> _members = new List<Entity>();

        protected override void OnCreate()
        {
            RequireForUpdate<WorldTime>();
        }

        protected override void OnUpdate()
        {
            EntityManager em = EntityManager;
            if (!CampAssaults.Has(em, out Entity colony, out CampAssault a)) return;
            float dt = em.GetComponentData<ColonyClock>(colony).DeltaTime(SystemAPI.Time.DeltaTime);
            if (dt <= 0f) return;
            double now = em.GetComponentData<WorldTime>(colony).Seconds;
            _members.Clear();
            _members.AddRange(CampAssaults.Members(em));
            if (_members.Count == 0)
            {
                em.RemoveComponent<CampAssault>(colony);
                return;
            }
            // Who was struck since the last look.
            var struck = new HashSet<Entity>();
            foreach (Entity v in _members)
            {
                Assaulting me = em.GetComponentData<Assaulting>(v);
                float health = em.GetComponentData<VillagerNeeds>(v).Health;
                if (health < me.LastHealth - 1e-5f) struck.Add(v);
                me.LastHealth = health;
                em.SetComponentData(v, me);
            }
            switch (a.Phase)
            {
                case AssaultPhase.Going:
                    Going(colony, ref a, now);
                    break;
                case AssaultPhase.Fighting:
                    Fighting(colony, ref a, dt, now, struck);
                    break;
                case AssaultPhase.Homeward:
                    Homeward(colony, ref a, now);
                    break;
            }
            if (em.HasComponent<CampAssault>(colony)) em.SetComponentData(colony, a);
        }

        /// <summary>On the road: arrived once nobody is on it any more; called back, the road turns round.</summary>
        void Going(Entity colony, ref CampAssault a, double now)
        {
            EntityManager em = EntityManager;
            bool onRoad = false;
            foreach (Entity v in _members)
            {
                if (!Travel.InGroup(em, v, out _, out TravelGroup t)) continue;
                onRoad = true;
                if (t.State != TravelState.Planning) a.Departed = true;
                // Voltando antes de chegar (sem caminho há meio dia, chamado de volta): já é a volta para casa.
                if (t.Homeward) a.Phase = AssaultPhase.Homeward;
            }
            if (a.Phase == AssaultPhase.Homeward) { a.Retreating = true; return; }
            if (!onRoad && !a.Departed)
            {
                // No way there (the road planner said so, and the log too): the attack never left.
                foreach (Entity v in _members) em.RemoveComponent<Assaulting>(v);
                em.RemoveComponent<CampAssault>(colony);
                return;
            }
            if (!OrcCamps.Of(em, a.CampId, out _, out OrcCamp camp) || a.RetreatOrdered)
            {
                foreach (Entity v in _members)
                    if (Travel.InGroup(em, v, out Entity g, out _)) Travel.Recall(em, g);
                a.Phase = AssaultPhase.Homeward;
                a.Retreating = true;
                a.RetreatOrdered = false;
                if (!onRoad) GoHome(ref a, retreat: true, now);
                return;
            }
            if (onRoad) return;
            a.Phase = AssaultPhase.Fighting;
            ColonyLog.Post(em, "O grupo chegou ao acampamento orc.", MessageKind.Danger, camp.Center);
            // The patrol and the scout out run home when the fight starts (they come later).
            if (OrcPatrols.Party(em, out Entity pe, out PatrolParty p, a.CampId) && OrcPatrols.Out(em, a.CampId))
            {
                p.State = PatrolState.Retreating;
                em.SetComponentData(pe, p);
            }
            using var q = em.CreateEntityQuery(typeof(OrcScout));
            using var scouts = q.ToEntityArray(Allocator.Temp);
            foreach (Entity s in scouts)
            {
                if (!OrcCamps.Same(em, em.GetComponentData<Raider>(s).CampId, a.CampId)) continue;
                OrcScout scout = em.GetComponentData<OrcScout>(s);
                scout.Homeward = true;
                em.SetComponentData(s, scout);
            }
        }

        void Fighting(Entity colony, ref CampAssault a, float dt, double now, HashSet<Entity> struck)
        {
            EntityManager em = EntityManager;
            if (!OrcCamps.Of(em, a.CampId, out _, out OrcCamp camp))
            {
                GoHome(ref a, retreat: false, now); // the camp is gone (its totem fell)
                return;
            }
            int fighters = 0, down = 0;
            foreach (Entity v in _members)
            {
                if (em.GetComponentData<Assaulting>(v).Freed) continue;
                fighters++;
                if (CampAssaults.Spent(em, v)) down++;
            }
            if (fighters == 0 || down * 2 >= fighters || a.RetreatOrdered)
            {
                if (!a.RetreatOrdered) ColonyLog.Post(em, "Metade do grupo caiu ou não aguenta mais: o grupo recua do acampamento.", MessageKind.Danger, camp.Center);
                a.RetreatOrdered = false;
                GoHome(ref a, retreat: true, now);
                return;
            }
            bool banner = a.Objective == CampObjective.Banner;
            Entity target = Entity.Null;
            CampStructure s = default;
            if (!CampAssaults.Spot(em, a.Objective, out int3 cell) || (!banner && !CampAssaults.Target(em, a.Objective, out target, out s)))
            {
                ObjectiveDone(ref a, now);
                return;
            }
            float3 spot = VillagerBody.Centre(cell);
            bool orcNear = false;
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<Raider>(), ComponentType.Exclude<Travelling>()))
            using (var orcs = q.ToComponentDataArray<Raider>(Allocator.Temp))
                foreach (Raider r in orcs)
                    if (r.Health > 0f && math.distance(r.Position, spot) <= CampRules.ObjectiveClear) { orcNear = true; break; }
            if (orcNear) { a.Worker = Entity.Null; return; }

            if (a.Objective == CampObjective.Loot)
            {
                // Each fighter on their feet takes a pile (VillagerSystem.Assault): done once all have one or the depot is empty.
                bool handsFree = false;
                foreach (Entity v in _members)
                    if (!em.GetComponentData<Assaulting>(v).Freed && !em.HasComponent<KnockedOut>(v) && em.GetComponentData<Carrying>(v).Count == 0) handsFree = true;
                if (!handsFree || CampAssaults.LootPiles(em) == 0) ObjectiveDone(ref a, now);
                return;
            }
            if (a.Objective == CampObjective.Totem && CampAssaults.ChiefAtCamp(em, a.CampId))
            {
                a.Worker = Entity.Null;
                if (now >= a.ToldChiefAt)
                {
                    a.ToldChiefAt = now + WorldTime.DayLength;
                    ColonyLog.Post(em, "O totem não cai com o chefe no acampamento: derrube o chefe primeiro.", MessageKind.Danger, cell);
                }
                return;
            }
            // The worker: who was at it, else the fighter on their feet nearest it.
            if (a.Worker == Entity.Null || !_members.Contains(a.Worker) || em.HasComponent<KnockedOut>(a.Worker) || em.GetComponentData<Assaulting>(a.Worker).Freed)
            {
                a.Worker = Entity.Null;
                float best = float.MaxValue;
                foreach (Entity v in _members)
                {
                    if (em.GetComponentData<Assaulting>(v).Freed || em.HasComponent<KnockedOut>(v)) continue;
                    float d = math.distance(em.GetComponentData<VillagerBody>(v).Position, spot);
                    if (d < best) { best = d; a.Worker = v; }
                }
            }
            if (a.Worker == Entity.Null) return;
            float3 at = em.GetComponentData<VillagerBody>(a.Worker).Position;
            if (math.distance(at.xz, spot.xz) > CampRules.WorkerReach || math.abs(at.y - spot.y) > 2.5f || struck.Contains(a.Worker)) return;
            if (banner)
            {
                // H1-4: pulled out, the worker carries it home with the group (dropped where they fall).
                BannerState b = Banners.Of(em);
                b.Work += dt;
                Banners.Set(em, b);
                if (b.Work < CampAssaults.Seconds(a.Objective)) return;
                Banners.PickUp(em, a.Worker, now);
                ObjectiveDone(ref a, now);
                return;
            }
            s.Work += dt;
            em.SetComponentData(target, s);
            if (s.Work < CampAssaults.Seconds(a.Objective, camp.Tier)) return;
            s.Work = 0f;
            em.SetComponentData(target, s);
            switch (a.Objective)
            {
                case CampObjective.FreeCaptives:
                    CampAssaults.FreeCaptives(em, _members, now);
                    _members.Clear();
                    _members.AddRange(CampAssaults.Members(em));
                    break;
                case CampObjective.BurnDepot:
                    CampAssaults.Burn(em, target);
                    break;
                case CampObjective.Totem:
                    a.Phase = AssaultPhase.Fighting; // Destroy frees the captives to the group
                    em.SetComponentData(colony, a);
                    CampAssaults.Destroy(em, now, a.CampId);
                    _members.Clear();
                    _members.AddRange(CampAssaults.Members(em));
                    break;
            }
            ObjectiveDone(ref a, now);
        }

        void ObjectiveDone(ref CampAssault a, double now)
        {
            ColonyLog.Post(EntityManager, $"Objetivo cumprido: {CampAssaults.Name(a.Objective)}. O grupo volta para a vila.", MessageKind.Goal);
            GoHome(ref a, retreat: false, now);
        }

        /// <summary>
        /// Home on the road (BASE-2): everyone on their feet, each fighter carrying one who fell (the
        /// nearest); whoever fell and is not carried is taken to the cage, as a captive (the usual
        /// time to ransom them). Everyone down: all of them.
        /// </summary>
        void GoHome(ref CampAssault a, bool retreat, double now)
        {
            EntityManager em = EntityManager;
            if (now < a.RetryAt) return;
            var standing = new List<Entity>();
            var fallen = new List<Entity>();
            var going = new List<Entity>();
            int carriers = 0;
            foreach (Entity v in _members)
            {
                if (!em.Exists(v) || em.HasComponent<OnJourney>(v)) continue;
                bool freed = em.GetComponentData<Assaulting>(v).Freed;
                if (em.HasComponent<KnockedOut>(v)) fallen.Add(v);
                else
                {
                    standing.Add(v);
                    if (!freed) carriers++;
                }
            }
            if (carriers == 0)
            {
                // Nobody left to fight: everyone there is taken.
                fallen.AddRange(standing);
                standing.Clear();
            }
            float3 middle = float3.zero;
            foreach (Entity v in standing) middle += em.GetComponentData<VillagerBody>(v).Position / standing.Count;
            if (standing.Count > 0)
                fallen.Sort((x, y) => math.distance(em.GetComponentData<VillagerBody>(x).Position, middle).CompareTo(math.distance(em.GetComponentData<VillagerBody>(y).Position, middle)));
            bool campStands = OrcCamps.Of(em, a.CampId, out _, out _);
            going.AddRange(standing);
            for (int i = 0; i < fallen.Count; i++)
            {
                if (i < carriers || !campStands) going.Add(fallen[i]);
                else TakenToTheCage(fallen[i], now, a.CampId);
            }
            a.Retreating = retreat;
            a.Worker = Entity.Null;
            if (going.Count == 0)
            {
                ColonyLog.Post(em, "Todo o grupo caiu no acampamento orc e foi levado para a jaula. Pague o resgate ou mande outro grupo.", MessageKind.Danger);
                em.RemoveComponent<CampAssault>(Colony.Ensure(em));
                return;
            }
            if (standing.Count == 0)
            {
                // Only the fallen left, and no orc to take them (the camp fell): they are found and brought home.
                foreach (Entity v in going)
                {
                    em.RemoveComponent<Assaulting>(v);
                    Defense.Release(em, v);
                }
                em.RemoveComponent<CampAssault>(Colony.Ensure(em));
                return;
            }
            int3 home = Defense.RallyPoint(em);
            if (!Travel.Send(em, going, home, TravelFaction.Village, "a vila", TravelErrand.Home, out _, out string why))
            {
                // No way home now: stay, and try again shortly.
                UnityEngine.Debug.LogWarning($"[Assault] the group at the camp has no way home now ({why}): it tries again");
                a.Phase = AssaultPhase.Fighting;
                a.RetryAt = now + 10.0;
                return;
            }
            a.Phase = AssaultPhase.Homeward;
            if (retreat) ColonyLog.Post(em, "O grupo recua do acampamento orc.", MessageKind.Danger);
        }

        /// <summary>A fallen attacker left behind: into the cage, as a captive.</summary>
        void TakenToTheCage(Entity v, double now, int campId)
        {
            EntityManager em = EntityManager;
            em.RemoveComponent<Assaulting>(v);
            if (em.HasComponent<KnockedOut>(v)) em.RemoveComponent<KnockedOut>(v);
            em.SetComponentData(v, new PathState());
            int hours = OrcCamps.Hold(em, v, now, campId);
            Alchemy.Lose(em, v); // H4-2
            VillagerBody b = em.GetComponentData<VillagerBody>(v);
            b.Position = VillagerBody.Centre(OrcCamps.CageCell(em, campId));
            b.Sleeping = false;
            em.SetComponentData(v, b);
            ColonyLog.Post(em, $"{em.GetComponentData<Villager>(v).Name} caiu no acampamento e foi parar na jaula! Pague o resgate ({Defense.Ransom(em, v)} moedas) ou volte em até {hours} horas.", MessageKind.Danger, null, v);
        }

        /// <summary>On the way home: each member who is back (off the road) is out of the attack; then it is over.</summary>
        void Homeward(Entity colony, ref CampAssault a, double now)
        {
            EntityManager em = EntityManager;
            foreach (Entity v in _members)
                if (!em.HasComponent<OnJourney>(v)) em.RemoveComponent<Assaulting>(v);
            if (CampAssaults.Members(em).Count == 0) em.RemoveComponent<CampAssault>(colony);
        }
    }
}
