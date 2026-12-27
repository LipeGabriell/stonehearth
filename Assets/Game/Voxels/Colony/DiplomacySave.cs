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
    /// O save da diplomacia (H3-2): o estado de cada vila (chefe, guerra, aliança, queixa, rixa,
    /// soldados, ruínas), os ataques de orcs a vizinhos, o enviado e os guardas aliados na estrada
    /// ou na vila, o emissário (a proposta que leva), o socorro, o bando de guerra (as marcas nos
    /// invasores salvos) e quem se mudou de uma vila. A lista de moradores vai com a vila (GameSave).
    /// </summary>
    [Serializable]
    public sealed class DiplomacySave
    {
        [Serializable]
        public sealed class TownSave
        {
            public string town, chief, feudWith;
            public int temper, complaint, tradeVisit, day, soldiersDown, envoyPending, giftItem, giftCount;
            public bool alliance, enemy, destroyed, mediated, feudGift, warBandPending, collectorPending;
            public double treatySince, ruinUntil, noTraderUntil, compassionAt, ignoredSince, ultimatumUntil, shareNext, feudUntil, nextWarBand, soldiersBackAt, nextOrcRaid, doorAt;
            public float doorWork;
            public GameSave.V3 site;
        }

        [Serializable]
        public sealed class RaidSave
        {
            public string town;
            public double arriveAt, quietSince;
            public int orcs;
            public bool real, helpSent, helpArrived; public int camp;
        }

        [Serializable]
        public sealed class FolkSave
        {
            public string town, name;
            public uint look;
            public int who;
            public bool guard, ally;
            public float health;
            /// <summary>No mundo: onde está. O enviado: o recado, por onde sai, até quando espera.</summary>
            public GameSave.V3 at, exit;
            public int envoyKind;
            public double until;
            public bool envoy, arrived, leaving;
            /// <summary>Lacuna M-028, quem busca a parte da divisão: o que leva, quanto falta e já pôs na carroça, onde ela está, e o que tem na mão.</summary>
            public bool collector, standSet;
            public int shareItem, shareDue, shareLoaded, hand;
            public GameSave.V3 stand;
        }

        [Serializable]
        public sealed class GroupSave
        {
            public string town;
            public int errand, envoyKind;
            public float progress;
            public bool homeward, home;
            public List<GameSave.V3> route = new List<GameSave.V3>();
            public List<FolkSave> members = new List<FolkSave>();
            /// <summary>EXTRA-4: onde e quando os nossos o viram.</summary>
            public MapSeen.Save seen = new MapSeen.Save();
        }

        [Serializable]
        public sealed class MarkSave
        {
            /// <summary>O lugar do invasor entre os salvos (soldado, bando contra vizinho), ou o morador (id).</summary>
            public int raider = -1, villager;
            public string town;
            public bool atHome, taker, assault;
            public int proposal;
        }

        public List<TownSave> towns = new List<TownSave>();
        public List<RaidSave> raids = new List<RaidSave>();
        public List<GroupSave> groups = new List<GroupSave>();
        public List<FolkSave> folk = new List<FolkSave>();
        public List<MarkSave> soldiers = new List<MarkSave>();
        public List<MarkSave> townRaiders = new List<MarkSave>();
        public List<MarkSave> rescuers = new List<MarkSave>();
        public List<MarkSave> movedFrom = new List<MarkSave>();
        public List<MarkSave> emissaries = new List<MarkSave>();
        public List<MarkSave> allyCalls = new List<MarkSave>();
        public double nextFeud;

        /// <summary>Um grupo da facção Vizinho com gente de fora (enviado, guardas aliados): salvo aqui, não pela viagem.</summary>
        public static bool FolkGroup(EntityManager em, Entity g)
        {
            if (em.HasComponent<NeighbourCaravan>(g) || em.GetComponentData<TravelGroup>(g).Faction != TravelFaction.Neighbour) return false;
            foreach (TravelMember m in em.GetBuffer<TravelMember>(g, true))
                if (em.Exists(m.Member) && em.HasComponent<NeighbourFolk>(m.Member)) return true;
            return false;
        }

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

        static FolkSave Folk(EntityManager em, Entity v)
        {
            NeighbourFolk f = em.GetComponentData<NeighbourFolk>(v);
            Villager villager = em.GetComponentData<Villager>(v);
            var dto = new FolkSave
            {
                town = NameOf(em, f.Town), name = villager.Name.ToString(), look = villager.Look, who = f.Who, guard = f.Guard,
                ally = em.HasComponent<AllyGuard>(v), health = em.GetComponentData<VillagerNeeds>(v).Health,
                at = new GameSave.V3(em.GetComponentData<VillagerBody>(v).Feet),
            };
            if (em.HasComponent<Envoy>(v))
            {
                Envoy e = em.GetComponentData<Envoy>(v);
                dto.envoy = true;
                dto.envoyKind = (int)e.Kind;
                dto.exit = new GameSave.V3(e.Exit);
                dto.until = e.Until;
                dto.arrived = e.Arrived;
                dto.leaving = e.Leaving;
            }
            if (em.HasComponent<ShareCollector>(v))
            {
                ShareCollector c = em.GetComponentData<ShareCollector>(v);
                dto.collector = true;
                dto.shareItem = (int)c.Item; dto.shareDue = c.Due; dto.shareLoaded = c.Loaded;
                dto.stand = new GameSave.V3(c.Stand); dto.standSet = c.StandSet;
                Carrying hand = em.GetComponentData<Carrying>(v);
                dto.hand = hand.Item == c.Item ? hand.Count : 0;
            }
            return dto;
        }

        public static DiplomacySave Capture(EntityManager em, List<Entity> raiders)
        {
            var save = new DiplomacySave();
            Entity colony = Colony.Ensure(em);
            if (em.HasComponent<FeudClock>(colony)) save.nextFeud = em.GetComponentData<FeudClock>(colony).Next;
            using (var q = em.CreateEntityQuery(typeof(Town), typeof(TownDiplomacy)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                {
                    TownDiplomacy d = em.GetComponentData<TownDiplomacy>(e);
                    save.towns.Add(new TownSave
                    {
                        town = NameOf(em, e), chief = d.Chief.ToString(), temper = (int)d.Temper, treatySince = d.TreatySince, alliance = d.Alliance,
                        enemy = d.Enemy, destroyed = d.Destroyed, ruinUntil = d.RuinUntil, noTraderUntil = d.NoTraderUntil, tradeVisit = d.TradeVisitCounted,
                        compassionAt = d.CompassionAt, day = d.Day, complaint = (int)d.Complaint, site = new GameSave.V3(d.ComplaintSite),
                        ignoredSince = d.IgnoredSince, ultimatumUntil = d.UltimatumUntil, shareNext = d.ShareNext, feudWith = NameOf(em, d.FeudWith),
                        feudUntil = d.FeudUntil, mediated = d.Mediated, feudGift = d.FeudGift, nextWarBand = d.NextWarBand, soldiersDown = d.SoldiersDown,
                        soldiersBackAt = d.SoldiersBackAt, nextOrcRaid = d.NextOrcRaid, warBandPending = d.WarBandPending, doorWork = d.DoorWork, doorAt = d.DoorAt,
                        envoyPending = (int)d.EnvoyPending, collectorPending = d.CollectorPending, giftItem = (int)d.GiftItem, giftCount = d.GiftCount,
                    });
                }
            using (var q = em.CreateEntityQuery(typeof(TownRaid)))
            using (var all = q.ToComponentDataArray<TownRaid>(Allocator.Temp))
                foreach (TownRaid r in all)
                    save.raids.Add(new RaidSave { camp = r.CampId, town = NameOf(em, r.Town), arriveAt = r.ArriveAt, quietSince = r.QuietSince, orcs = r.Orcs, real = r.Real, helpSent = r.HelpSent, helpArrived = r.HelpArrived });
            // Os grupos da facção Vizinho na estrada (o enviado; os guardas aliados indo ou voltando).
            using (var q = em.CreateEntityQuery(typeof(TravelGroup)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity g in all)
                {
                    TravelGroup t = em.GetComponentData<TravelGroup>(g);
                    if (!FolkGroup(em, g)) continue;
                    var dto = new GroupSave { errand = (int)t.Errand, progress = t.Progress, homeward = t.Homeward, home = em.HasComponent<NeighbourHome>(g), seen = MapSeen.Capture(em, g) };
                    if (em.HasComponent<EnvoyTrip>(g))
                    {
                        dto.town = NameOf(em, em.GetComponentData<EnvoyTrip>(g).Town);
                        dto.envoyKind = (int)em.GetComponentData<EnvoyTrip>(g).Kind;
                    }
                    else if (em.HasComponent<NeighbourHome>(g)) dto.town = NameOf(em, em.GetComponentData<NeighbourHome>(g).Town);
                    foreach (TravelStep s in em.GetBuffer<TravelStep>(g)) dto.route.Add(new GameSave.V3(s.Cell));
                    foreach (TravelMember m in em.GetBuffer<TravelMember>(g))
                        if (em.Exists(m.Member) && em.HasComponent<NeighbourFolk>(m.Member)) dto.members.Add(Folk(em, m.Member));
                    if (dto.town == null && dto.members.Count > 0) dto.town = dto.members[0].town;
                    if (dto.members.Count > 0 && dto.route.Count > 1) save.groups.Add(dto);
                }
            // No mundo: o enviado e os guardas aliados (os figurantes não: voltam sozinhos).
            using (var q = em.CreateEntityQuery(typeof(NeighbourFolk), typeof(Villager)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity v in all)
                {
                    if (em.HasComponent<OnJourney>(v) || em.HasComponent<TownFigurant>(v) || em.HasComponent<NeighbourDead>(v)) continue;
                    if (!em.HasComponent<Envoy>(v) && !em.HasComponent<AllyGuard>(v)) continue;
                    save.folk.Add(Folk(em, v));
                }
            // As marcas nos invasores salvos (pelo lugar deles na lista).
            for (int i = 0; i < raiders.Count; i++)
            {
                Entity r = raiders[i];
                if (!em.Exists(r)) continue;
                if (em.HasComponent<NeighbourSoldier>(r))
                {
                    NeighbourSoldier s = em.GetComponentData<NeighbourSoldier>(r);
                    save.soldiers.Add(new MarkSave { raider = i, town = NameOf(em, s.Town), atHome = s.AtHome, taker = em.HasComponent<BannerTaker>(r) });
                }
                if (em.HasComponent<TownRaider>(r)) save.townRaiders.Add(new MarkSave { raider = i, town = NameOf(em, em.GetComponentData<TownRaider>(r).Town) });
            }
            using (var q = em.CreateEntityQuery(typeof(TownRescue), typeof(Villager)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity v in all)
                    save.rescuers.Add(new MarkSave { villager = em.GetComponentData<Villager>(v).Id, town = NameOf(em, em.GetComponentData<TownRescue>(v).Town), assault = em.GetComponentData<TownRescue>(v).Assault });
            using (var q = em.CreateEntityQuery(typeof(MovedFrom), typeof(Villager)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity v in all)
                    save.movedFrom.Add(new MarkSave { villager = em.GetComponentData<Villager>(v).Id, town = NameOf(em, em.GetComponentData<MovedFrom>(v).Town) });
            // O emissário: a proposta vai no grupo dele (salvo pela viagem); aqui, quem leva e o quê.
            using (var q = em.CreateEntityQuery(typeof(EmissaryTrip), typeof(TravelMember)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity g in all)
                {
                    EmissaryTrip trip = em.GetComponentData<EmissaryTrip>(g);
                    foreach (TravelMember m in em.GetBuffer<TravelMember>(g))
                        if (em.Exists(m.Member) && em.HasComponent<Villager>(m.Member))
                        {
                            save.emissaries.Add(new MarkSave { villager = em.GetComponentData<Villager>(m.Member).Id, town = NameOf(em, trip.Town), proposal = (int)trip.Proposal });
                            break;
                        }
                }
            using (var q = em.CreateEntityQuery(typeof(AllyCall)))
            using (var all = q.ToComponentDataArray<AllyCall>(Allocator.Temp))
                foreach (AllyCall c in all)
                    save.allyCalls.Add(new MarkSave { town = NameOf(em, c.Town), atHome = c.Sent, raider = c.Target.x, villager = c.Target.z, proposal = c.Target.y });
            return save;
        }

        static Entity Spawn(EntityManager em, FolkSave f, Entity town, int3 at)
        {
            Entity v = NeighbourCaravans.Spawn(em, town, f.name, at, f.guard ? Profession.Guard : Profession.Worker, f.look, f.guard, f.who);
            em.SetComponentData(v, new VillagerNeeds { Food = 1f, Energy = 1f, Mood = 1f, Health = math.max(0.11f, f.health) });
            if (f.ally) em.AddComponentData(v, new AllyGuard { Town = town });
            return v;
        }

        public static void Restore(EntityManager em, DiplomacySave save, List<Entity> raiders)
        {
            if (save == null) return;
            Entity colony = Colony.Ensure(em);
            if (save.nextFeud > 0)
            {
                if (em.HasComponent<FeudClock>(colony)) em.SetComponentData(colony, new FeudClock { Next = save.nextFeud });
                else em.AddComponentData(colony, new FeudClock { Next = save.nextFeud });
            }
            foreach (TownSave t in save.towns)
            {
                Entity town = TownNamed(em, t.town);
                if (town == Entity.Null) continue;
                var d = new TownDiplomacy
                {
                    Temper = (Temperament)t.temper, TreatySince = t.treatySince, Alliance = t.alliance, Enemy = t.enemy, Destroyed = t.destroyed,
                    RuinUntil = t.ruinUntil, NoTraderUntil = t.noTraderUntil, TradeVisitCounted = t.tradeVisit, CompassionAt = t.compassionAt, Day = t.day,
                    Complaint = (ComplaintState)t.complaint, ComplaintSite = t.site.I, IgnoredSince = t.ignoredSince, UltimatumUntil = t.ultimatumUntil,
                    ShareNext = t.shareNext, FeudWith = TownNamed(em, t.feudWith), FeudUntil = t.feudUntil, Mediated = t.mediated, FeudGift = t.feudGift,
                    NextWarBand = t.nextWarBand, SoldiersDown = t.soldiersDown, SoldiersBackAt = t.soldiersBackAt, NextOrcRaid = t.nextOrcRaid,
                    WarBandPending = t.warBandPending, DoorWork = t.doorWork, DoorAt = t.doorAt, EnvoyPending = (EnvoyKind)t.envoyPending,
                    GiftItem = (Item)t.giftItem, GiftCount = t.giftCount, CollectorPending = t.collectorPending,
                };
                d.Chief.CopyFromTruncated(t.chief ?? "");
                Diplomacy.Set(em, town, d);
            }
            foreach (RaidSave r in save.raids)
            {
                Entity town = TownNamed(em, r.town);
                if (town == Entity.Null) continue;
                Entity e = em.CreateEntity(typeof(TownRaid));
                em.SetName(e, "TownRaid");
                em.SetComponentData(e, new TownRaid { CampId = r.camp, Town = town, ArriveAt = r.arriveAt, QuietSince = r.quietSince, Orcs = r.orcs, Real = r.real, HelpSent = r.helpSent, HelpArrived = r.helpArrived });
            }
            TravelSystem travel = em.World.GetExistingSystemManaged<TravelSystem>();
            foreach (GroupSave g in save.groups)
            {
                Entity town = TownNamed(em, g.town);
                if (town == Entity.Null || travel == null || g.route.Count < 2) continue;
                var route = new List<int3>();
                foreach (GameSave.V3 c in g.route) route.Add(c.I);
                int3 at = route[math.clamp((int)g.progress, 0, route.Count - 1)];
                var members = new List<Entity>();
                foreach (FolkSave f in g.members) members.Add(Spawn(em, f, em.Exists(TownNamed(em, f.town)) ? TownNamed(em, f.town) : town, at));
                Entity group = travel.RestoreFromAfar(members, route, g.progress, TravelFaction.Neighbour, (TravelErrand)g.errand, g.home ? "a vila deles" : "a vila", g.homeward);
                if (group == Entity.Null) { foreach (Entity v in members) em.DestroyEntity(v); continue; }
                if ((TravelErrand)g.errand == TravelErrand.Envoy) em.AddComponentData(group, new EnvoyTrip { Town = town, Kind = (EnvoyKind)g.envoyKind });
                if (g.home) em.AddComponentData(group, new NeighbourHome { Town = town });
                MapSeen.Restore(em, group, g.seen);
            }
            foreach (FolkSave f in save.folk)
            {
                Entity town = TownNamed(em, f.town);
                if (town == Entity.Null) continue;
                Entity v = Spawn(em, f, town, f.at.I);
                if (f.envoy)
                {
                    em.AddComponentData(v, new Envoy { Town = town, Kind = (EnvoyKind)f.envoyKind, Exit = f.exit.I, Until = f.until, Arrived = f.arrived, Leaving = f.leaving });
                    em.SetComponentData(v, new VillagerTask { Kind = TaskKind.Visit });
                    if (f.collector)
                    {
                        em.AddComponentData(v, new ShareCollector { Item = (Item)f.shareItem, Due = f.shareDue, Loaded = f.shareLoaded, Stand = f.stand.I, StandSet = f.standSet });
                        if (f.hand > 0) em.SetComponentData(v, new Carrying { Item = (Item)f.shareItem, Count = f.hand, UnitCost = ItemCatalog.Value((Item)f.shareItem) });
                    }
                }
            }
            foreach (MarkSave m in save.soldiers)
            {
                if (m.raider < 0 || m.raider >= raiders.Count || !em.Exists(raiders[m.raider])) continue;
                Entity town = TownNamed(em, m.town);
                em.AddComponentData(raiders[m.raider], new NeighbourSoldier { Town = town, AtHome = m.atHome });
                if (m.taker) em.AddComponent<BannerTaker>(raiders[m.raider]);
            }
            foreach (MarkSave m in save.townRaiders)
                if (m.raider >= 0 && m.raider < raiders.Count && em.Exists(raiders[m.raider]))
                    em.AddComponentData(raiders[m.raider], new TownRaider { Town = TownNamed(em, m.town) });
            foreach (MarkSave m in save.rescuers)
            {
                Entity v = ColonyLog.Find(em, m.villager);
                if (v != Entity.Null) em.AddComponentData(v, new TownRescue { Town = TownNamed(em, m.town), Assault = m.assault });
            }
            foreach (MarkSave m in save.movedFrom)
            {
                Entity v = ColonyLog.Find(em, m.villager);
                if (v != Entity.Null) em.AddComponentData(v, new MovedFrom { Town = TownNamed(em, m.town) });
            }
            foreach (MarkSave m in save.emissaries)
            {
                Entity v = ColonyLog.Find(em, m.villager);
                if (v == Entity.Null || !em.HasComponent<OnJourney>(v)) continue;
                Entity g = em.GetComponentData<OnJourney>(v).Group;
                if (em.Exists(g) && !em.HasComponent<EmissaryTrip>(g)) em.AddComponentData(g, new EmissaryTrip { Town = TownNamed(em, m.town), Proposal = (Proposal)m.proposal });
            }
            foreach (MarkSave m in save.allyCalls)
            {
                Entity e = em.CreateEntity(typeof(AllyCall));
                em.SetName(e, "AllyCall");
                em.SetComponentData(e, new AllyCall { Town = TownNamed(em, m.town), Sent = m.atHome, Target = new int3(m.raider, m.proposal, m.villager) });
            }
        }
    }
}
