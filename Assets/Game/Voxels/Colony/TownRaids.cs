using System.Collections.Generic;
using System.Runtime.InteropServices;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Um bando orc a caminho de uma vila vizinha (H3-2): quando chega, quantos, e o socorro.</summary>
    public struct TownRaid : IComponentData
    {
        /// <summary>O acampamento de onde o bando saiu (0: o de frente).</summary>
        public int CampId;
        public Entity Town;
        public double ArriveAt;
        public int Orcs;
        /// <summary>A área da vila estava carregada quando o bando chegou: a luta é de verdade.</summary>
        [MarshalAs(UnmanagedType.U1)] public bool Real;
        /// <summary>O jogador mandou socorro; alguém do socorro chegou à vila antes de a luta acabar.</summary>
        [MarshalAs(UnmanagedType.U1)] public bool HelpSent, HelpArrived;
        /// <summary>Na luta de verdade: desde quando nenhum defensor está de pé na vila.</summary>
        public double QuietSince;
    }

    /// <summary>Um orc do bando que ataca uma vila vizinha, no mundo (a luta de verdade).</summary>
    public struct TownRaider : IComponentData
    {
        public Entity Town;
    }

    /// <summary>Um lutador do jogador mandado em socorro a uma vila vizinha.</summary>
    public struct TownRescue : IComponentData
    {
        public Entity Town;
        /// <summary>Um grupo de ataque a uma vila inimiga (volta quando ela é arrasada), não um socorro.</summary>
        [MarshalAs(UnmanagedType.U1)] public bool Assault;
    }

    /// <summary>
    /// Ataque de orcs a um vizinho (H3-2): o acampamento com 6 guerreiros ou mais manda um bando de 3
    /// a 5 contra uma vila a até 250 blocos, a cada 8 a 12 dias (outro bando, que conta nos que estão
    /// fora). A vila pede socorro por enviado. Com a área carregada, a luta é de verdade; sem
    /// ninguém lá, resolvida por conta: 30% + 15% por guarda de resistir.
    /// </summary>
    public static class TownRaids
    {
        /// <summary>Tests: a rolagem de resistir (null: do hash).</summary>
        public static float? ForcedRoll;

        public static bool Of(EntityManager em, Entity town, out TownRaid raid)
        {
            raid = default;
            using var q = em.CreateEntityQuery(typeof(TownRaid));
            using var all = q.ToComponentDataArray<TownRaid>(Allocator.Temp);
            foreach (TownRaid r in all) if (r.Town == town) { raid = r; return true; }
            return false;
        }

        static Entity EntityOf(EntityManager em, Entity town)
        {
            using var q = em.CreateEntityQuery(typeof(TownRaid));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all) if (em.GetComponentData<TownRaid>(e).Town == town) return e;
            return Entity.Null;
        }

        /// <summary>Guerreiros fora num bando contra vizinho (os que ainda não estão no mundo).</summary>
        public static int OrcsOut(EntityManager em, int campId)
        {
            int n = 0;
            using (var q = em.CreateEntityQuery(typeof(TownRaid)))
            using (var all = q.ToComponentDataArray<TownRaid>(Allocator.Temp))
                foreach (TownRaid r in all) if (!r.Real && OrcCamps.Same(em, r.CampId, campId)) n += r.Orcs;
            using (var q = em.CreateEntityQuery(typeof(TownRaider), typeof(Raider)))
            using (var all = q.ToComponentDataArray<Raider>(Allocator.Temp))
                foreach (Raider r in all) if (OrcCamps.Same(em, r.CampId, campId)) n++;
            return n;
        }

        /// <summary>A chance de a vila resistir sem ninguém do jogador lá.</summary>
        public static float Resist(int guards) => math.saturate(DiplomacyRules.ResistBase + DiplomacyRules.ResistPerGuard * guards);

        /// <summary>O dia: um bando novo, se o acampamento pode e chegou a hora da vila; e a vila arrasada que volta.</summary>
        public static void Daily(EntityManager em, Entity town, double now)
        {
            Town t = em.GetComponentData<Town>(town);
            TownDiplomacy d = Diplomacy.Of(em, town);
            if (d.RuinUntil > 0 && now >= d.RuinUntil)
            {
                // Arrasada pelos orcs: volta com população 8 e relação 0 (inimiga continua inimiga).
                d.RuinUntil = 0;
                Diplomacy.Set(em, town, d);
                t.Population = DiplomacyRules.RazedBackPopulation;
                if (!d.Enemy) t.Relation = 0f;
                em.SetComponentData(town, t);
                ColonyLog.Post(em, $"{t.Name} voltou a ter gente.", MessageKind.Trade);
                return;
            }
            if (d.Destroyed || now < d.RuinUntil || Of(em, town, out _)) return;
            // Cada acampamento ao alcance tem o seu relógio para esta vila; ela só sofre um ataque por vez.
            foreach (Entity e in OrcCamps.All(em))
            {
                OrcCamp camp = em.GetComponentData<OrcCamp>(e);
                if (!camp.Built || CampRules.Near(camp, t.Location) > DiplomacyRules.OrcRaidReach) continue;
                double next = Next(em, e, camp, town);
                if (next <= 0) { SetNext(em, e, camp, town, now + Every(t, now, camp.Front ? 0 : camp.CampId)); continue; }
                if (now < next || camp.Warriors - OrcsOut(em, camp.CampId) < DiplomacyRules.OrcRaidWarriors) continue;
                SetNext(em, e, camp, town, now + Every(t, now, camp.Front ? 0 : camp.CampId));
                var random = new Random(math.max(1u, math.hash(new int3(t.Location, (int)(now / 60.0)))));
                int orcs = random.NextInt(DiplomacyRules.OrcRaidLeast, DiplomacyRules.OrcRaidMost + 1);
                Start(em, town, orcs, now, camp.CampId);
                return;
            }
        }

        static double Next(EntityManager em, Entity camp, in OrcCamp c, Entity town)
        {
            if (c.Front) return Diplomacy.Of(em, town).NextOrcRaid;
            if (em.HasBuffer<CampTownRaid>(camp))
                foreach (CampTownRaid r in em.GetBuffer<CampTownRaid>(camp, true)) if (r.Town == town) return r.Next;
            return 0;
        }

        static void SetNext(EntityManager em, Entity camp, in OrcCamp c, Entity town, double at)
        {
            if (c.Front)
            {
                TownDiplomacy d = Diplomacy.Of(em, town);
                d.NextOrcRaid = at;
                Diplomacy.Set(em, town, d);
                return;
            }
            DynamicBuffer<CampTownRaid> all = em.HasBuffer<CampTownRaid>(camp) ? em.GetBuffer<CampTownRaid>(camp) : em.AddBuffer<CampTownRaid>(camp);
            for (int i = 0; i < all.Length; i++) if (all[i].Town == town) { all[i] = new CampTownRaid { Town = town, Next = at }; return; }
            all.Add(new CampTownRaid { Town = town, Next = at });
        }

        static double Every(in Town t, double now, int camp)
        {
            var random = new Random(math.max(1u, math.hash(new int3(t.Location, (int)(now / 97.0) + 11 + camp * 131))));
            return random.NextFloat(DiplomacyRules.OrcRaidEveryLeast, DiplomacyRules.OrcRaidEveryMost) * WorldTime.DayLength;
        }

        /// <summary>Um bando parte do acampamento contra a vila: chega no tempo da caminhada. Ela pede socorro se pode.</summary>
        public static Entity Start(EntityManager em, Entity town, int orcs, double now, int campId = 0)
        {
            Town t = em.GetComponentData<Town>(town);
            float blocks = OrcCamps.Of(em, campId, out _, out OrcCamp camp) ? math.distance((float2)camp.Center.xz, (float2)t.Location) : 200f;
            Entity e = em.CreateEntity(typeof(TownRaid));
            em.SetName(e, "TownRaid");
            em.SetComponentData(e, new TownRaid { CampId = OrcCamps.IdOf(em, campId), Town = town, Orcs = orcs, ArriveAt = now + blocks / Combat.RaiderSpeed });
            // Pede socorro se a relação é 0 ou mais e viu o bando a tempo (com 2 guardas ou mais).
            if (t.Known && t.Relation >= 0f && !Diplomacy.Enemy(em, town) && NeighbourCaravans.Guards(t.Population) >= DiplomacyRules.HelpCallGuards)
                Envoys.Request(em, town, EnvoyKind.HelpCall);
            return e;
        }

        /// <summary>A resposta ao pedido de socorro: mandar os lutadores livres da vila, ou ignorar.</summary>
        public static void Answer(EntityManager em, Entity town, bool help, double now)
        {
            Entity raid = EntityOf(em, town);
            TownDiplomacy d = Diplomacy.Of(em, town);
            Town t = em.GetComponentData<Town>(town);
            if (!help || raid == Entity.Null)
            {
                Diplomacy.Change(em, town, -(d.Alliance ? DiplomacyRules.HelpIgnoredAlly : DiplomacyRules.HelpIgnored));
                return;
            }
            if (SendHelp(em, town, out string why))
            {
                TownRaid r = em.GetComponentData<TownRaid>(raid);
                r.HelpSent = true;
                em.SetComponentData(raid, r);
            }
            else
            {
                ColonyLog.Post(em, $"O socorro a {t.Name} não partiu: {why}.", MessageKind.Danger);
                Diplomacy.Change(em, town, -(d.Alliance ? DiplomacyRules.HelpIgnoredAlly : DiplomacyRules.HelpIgnored));
            }
        }

        /// <summary>A vila a que um grupo de socorro vai (Null: o grupo vai atacar uma vila, ou não é socorro).</summary>
        static Entity HelpedBy(EntityManager em, Entity group)
        {
            foreach (TravelMember m in em.GetBuffer<TravelMember>(group, true))
            {
                if (!em.Exists(m.Member) || !em.HasComponent<TownRescue>(m.Member)) continue;
                TownRescue r = em.GetComponentData<TownRescue>(m.Member);
                return r.Assault || !em.Exists(r.Town) || !em.HasComponent<Town>(r.Town) ? Entity.Null : r.Town;
            }
            return Entity.Null;
        }

        /// <summary>EXTRA-4: a relação que cai se este socorro for chamado de volta: a do socorro ignorado.</summary>
        public static float IgnoredCost(EntityManager em, Entity group)
        {
            Entity town = HelpedBy(em, group);
            return town == Entity.Null ? 0f : Diplomacy.Of(em, town).Alliance ? DiplomacyRules.HelpIgnoredAlly : DiplomacyRules.HelpIgnored;
        }

        /// <summary>EXTRA-4: o socorro foi chamado de volta: conta como ignorado, e no fim do ataque não conta outra vez.</summary>
        internal static void CalledBack(EntityManager em, Entity group)
        {
            Entity town = HelpedBy(em, group);
            float cost = IgnoredCost(em, group);
            var members = new List<Entity>();
            foreach (TravelMember m in em.GetBuffer<TravelMember>(group, true)) if (em.Exists(m.Member) && em.HasComponent<TownRescue>(m.Member)) members.Add(m.Member);
            foreach (Entity v in members) em.RemoveComponent<TownRescue>(v);
            if (town == Entity.Null) return;
            Diplomacy.Change(em, town, -cost);
            Entity raid = EntityOf(em, town);
            if (raid == Entity.Null) return;
            TownRaid r = em.GetComponentData<TownRaid>(raid);
            r.HelpSent = false;
            em.SetComponentData(raid, r);
        }

        /// <summary>Os lutadores livres da vila (de pé, em casa, de ofício de luta) vão à vila vizinha em viagem.</summary>
        public static bool SendHelp(EntityManager em, Entity town, out string why)
        {
            why = null;
            var going = new List<Entity>();
            Entity village = Settlements.Village(em);
            using (var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerBody)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity v in all)
                {
                    Villager villager = em.GetComponentData<Villager>(v);
                    if (villager.IsTrader || !Professions.Fights(villager.Profession) || em.HasComponent<OnJourney>(v) || em.HasComponent<KnockedOut>(v)
                        || em.HasComponent<Captive>(v) || em.HasComponent<Away>(v) || Settlements.HomeOf(em, v) != village) continue;
                    going.Add(v);
                }
            if (going.Count == 0) { why = "nenhum lutador livre"; return false; }
            Town t = em.GetComponentData<Town>(town);
            if (!Travel.Send(em, going, Trade.TownGate(em, t), TravelFaction.Village, t.Name.ToString(), TravelErrand.Rescue, out _, out why)) return false;
            foreach (Entity v in going) em.AddComponentData(v, new TownRescue { Town = town });
            ColonyLog.Post(em, $"{going.Count} {(going.Count == 1 ? "lutador partiu" : "lutadores partiram")} em socorro de {t.Name}.", MessageKind.Danger);
            return true;
        }

        /// <summary>
        /// Cada quadro: o bando que chega (luta de verdade com a área carregada; senão, por conta), a
        /// luta de verdade até acabar, o socorro que chegou, e quem foi em socorro voltando para casa.
        /// </summary>
        public static void Update(EntityManager em, RaidSystem raids, double now)
        {
            using (var q = em.CreateEntityQuery(typeof(TownRaid)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                {
                    TownRaid r = em.GetComponentData<TownRaid>(e);
                    if (!em.Exists(r.Town) || !em.HasComponent<Town>(r.Town)) { em.DestroyEntity(e); continue; }
                    Town t = em.GetComponentData<Town>(r.Town);
                    if (!r.HelpArrived && r.HelpSent && RescuersThere(em, r.Town, t)) r.HelpArrived = true;
                    if (!r.Real)
                    {
                        if (now < r.ArriveAt) { em.SetComponentData(e, r); continue; }
                        var reader = VoxelReader.Create(em);
                        int3 gate = Trade.TownGate(em, t);
                        if (raids != null && reader.IsLoaded(gate) && Spawn(em, raids, r, t, gate))
                        {
                            r.Real = true;
                            em.SetComponentData(e, r);
                            ColonyLog.Attack(em, $"Os orcs chegaram a {t.Name}!", gate);
                            continue;
                        }
                        var random = new Random(math.max(1u, math.hash(new int3(t.Location, (int)now))));
                        float roll = ForcedRoll ?? random.NextFloat();
                        bool resisted = roll < Resist(NeighbourCaravans.Guards(t.Population));
                        em.SetComponentData(e, r);
                        End(em, e, resisted, now, resisted ? random.NextInt(1, 3) : 0);
                        continue;
                    }
                    // A luta de verdade: acaba com os orcs mortos, ou sem defensor de pé por 10 s.
                    int left = 0;
                    using (var oq = em.CreateEntityQuery(typeof(TownRaider), typeof(Raider)))
                    using (var orcs = oq.ToEntityArray(Allocator.Temp))
                        foreach (Entity o in orcs) if (em.GetComponentData<TownRaider>(o).Town == r.Town) left++;
                    if (left == 0)
                    {
                        em.SetComponentData(e, r);
                        End(em, e, true, now, 0);
                        continue;
                    }
                    if (Defenders(em, r.Town, t) > 0) r.QuietSince = 0;
                    else if (r.QuietSince <= 0) r.QuietSince = now;
                    em.SetComponentData(e, r);
                    if (r.QuietSince > 0 && now - r.QuietSince >= TravelRules.QuietSeconds)
                    {
                        // Ninguém defende mais: os orcs saqueiam e vão embora.
                        var gone = new List<Entity>();
                        using (var oq = em.CreateEntityQuery(typeof(TownRaider), typeof(Raider)))
                        using (var orcs = oq.ToEntityArray(Allocator.Temp))
                            foreach (Entity o in orcs) if (em.GetComponentData<TownRaider>(o).Town == r.Town) gone.Add(o);
                        foreach (Entity o in gone) em.DestroyEntity(o);
                        End(em, e, false, now, 0);
                    }
                }
            SendRescuersHome(em);
        }

        static bool Spawn(EntityManager em, RaidSystem raids, in TownRaid r, in Town t, int3 gate)
        {
            float2 from = OrcCamps.Of(em, r.CampId, out _, out OrcCamp camp) ? math.normalizesafe((float2)(camp.Center.xz - t.Location), new float2(1, 0)) : new float2(1, 0);
            var reader = VoxelReader.Create(em);
            int2 edge = t.Location + (int2)math.round(from * 24f);
            if (!Nav.TryStandNear(ref reader, edge, gate.y, 12, out int3 at) && !Nav.TryStandNear(ref reader, gate.xz, gate.y, 12, out at)) return false;
            for (int i = 0; i < r.Orcs; i++)
            {
                Entity o = raids.Spawn(at, RaiderKind.Raider, r.CampId);
                em.AddComponentData(o, new TownRaider { Town = r.Town });
            }
            return true;
        }

        /// <summary>Defensores de pé na vila: guardas dela à vista e o socorro do jogador lá.</summary>
        static int Defenders(EntityManager em, Entity town, in Town t)
        {
            int n = 0;
            float3 centre = new float3(t.Location.x, 0f, t.Location.y);
            using var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerBody));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in all)
            {
                bool guard = em.HasComponent<NeighbourFolk>(v) && em.GetComponentData<NeighbourFolk>(v).Town == town && em.GetComponentData<NeighbourFolk>(v).Guard;
                bool rescuer = em.HasComponent<TownRescue>(v) && em.GetComponentData<TownRescue>(v).Town == town;
                if ((!guard && !rescuer) || em.HasComponent<KnockedOut>(v) || em.HasComponent<Travelling>(v)) continue;
                float3 p = em.GetComponentData<VillagerBody>(v).Position;
                if (math.distance(p.xz, centre.xz) <= TravelRules.QuietReach * 2f) n++;
            }
            return n;
        }

        static bool RescuersThere(EntityManager em, Entity town, in Town t)
        {
            using var q = em.CreateEntityQuery(typeof(TownRescue), typeof(VillagerBody));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in all)
            {
                if (em.GetComponentData<TownRescue>(v).Town != town || em.HasComponent<Travelling>(v)) continue;
                if (math.distance(em.GetComponentData<VillagerBody>(v).Position.xz, (float2)t.Location) <= TravelRules.QuietReach * 3f) return true;
            }
            return false;
        }

        /// <summary>
        /// O ataque acabou. Resistiu: 1 ou 2 orcs mortos (por conta). Perdeu: população −2 (cada perda
        /// pode ser um morador conhecido), prosperidade −0,2, sem mascate por 2 dias, saque +20 de
        /// Suprimento; abaixo de 6, arrasada por 15 dias. O socorro: +0,20 se chegou a tempo; mandado
        /// e não chegou, vale como ignorado pela metade.
        /// </summary>
        public static void End(EntityManager em, Entity raidEntity, bool resisted, double now, int orcsKilled)
        {
            TownRaid r = em.GetComponentData<TownRaid>(raidEntity);
            em.DestroyEntity(raidEntity);
            if (!em.Exists(r.Town) || !em.HasComponent<Town>(r.Town)) return;
            Town t = em.GetComponentData<Town>(r.Town);
            TownDiplomacy d = Diplomacy.Of(em, r.Town);
            if (orcsKilled > 0)
                for (int i = 0; i < orcsKilled; i++) OrcCamps.Fallen(em, RaiderKind.Raider, now, r.CampId);
            if (resisted) ColonyLog.Post(em, $"{t.Name} resistiu ao ataque dos orcs.", MessageKind.Trade);
            else
            {
                int loss = math.min(DiplomacyRules.OrcRaidPopulationLoss, t.Population);
                t.Population -= loss;
                t.Prosperity = math.max(0f, t.Prosperity - DiplomacyRules.OrcRaidProsperityLoss);
                em.SetComponentData(r.Town, t);
                Residents.Lose(em, r.Town, loss, now, LossRolls);
                d = Diplomacy.Of(em, r.Town);
                d.NoTraderUntil = now + DiplomacyRules.OrcRaidNoTraderDays * WorldTime.DayLength;
                if (t.Population < DiplomacyRules.RazedBelow) d.RuinUntil = now + DiplomacyRules.RazedDays * WorldTime.DayLength;
                Diplomacy.Set(em, r.Town, d);
                if (OrcCamps.Of(em, r.CampId, out Entity home, out OrcCamp camp))
                {
                    OrcCamps.AddSupply(ref camp, DiplomacyRules.OrcRaidSupply);
                    em.SetComponentData(home, camp);
                }
                ColonyLog.Post(em, d.RuinUntil > now ? $"Os orcs arrasaram {t.Name}." : $"Os orcs saquearam {t.Name}.", MessageKind.Danger);
            }
            if (r.HelpArrived) Diplomacy.Change(em, r.Town, DiplomacyRules.HelpInTime);
            else if (r.HelpSent) Diplomacy.Change(em, r.Town, -(d.Alliance ? DiplomacyRules.LateHelpAlly : DiplomacyRules.LateHelp));
        }

        /// <summary>Tests: as rolagens de quem morre entre as perdas (null: do hash).</summary>
        public static float[] LossRolls;

        /// <summary>Quem foi em socorro e está na vila vizinha sem ataque lá: volta para casa.</summary>
        static void SendRescuersHome(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(TownRescue));
            if (q.IsEmpty) return;
            using var all = q.ToEntityArray(Allocator.Temp);
            var byTown = new Dictionary<Entity, List<Entity>>();
            foreach (Entity v in all)
            {
                TownRescue rescue = em.GetComponentData<TownRescue>(v);
                Entity town = rescue.Town;
                if (em.HasComponent<OnJourney>(v)) continue; // ainda na estrada
                if (em.Exists(town) && !rescue.Assault && Of(em, town, out _)) continue; // a luta não acabou
                if (em.Exists(town) && rescue.Assault && !Diplomacy.Of(em, town).Destroyed) continue; // o ataque segue até arrasar
                if (!byTown.TryGetValue(town, out var list)) byTown[town] = list = new List<Entity>();
                list.Add(v);
            }
            int3 banner = Banners.HomeCell(em);
            foreach (var pair in byTown)
            {
                foreach (Entity v in pair.Value) em.RemoveComponent<TownRescue>(v);
                var standing = new List<Entity>();
                foreach (Entity v in pair.Value) if (!em.HasComponent<KnockedOut>(v)) standing.Add(v);
                if (standing.Count > 0) Travel.Send(em, standing, banner, TravelFaction.Village, "a vila", TravelErrand.Home, out _, out _);
            }
        }
    }

    public partial class VillagerSystem
    {
        /// <summary>H3-2: mandado em socorro a uma vila vizinha, lá: luta contra os orcs por perto, ou espera.</summary>
        bool TownRescueWork(Entity v)
        {
            EntityManager em = EntityManager;
            if (!em.HasComponent<TownRescue>(v) || em.HasComponent<OnJourney>(v)) return false;
            NeighbourFight(v);
            return true;
        }
    }

    public partial class RaidSystem
    {
        /// <summary>H3-2: um orc do bando que ataca uma vila vizinha: vai no defensor de pé mais perto, ou ao meio da vila.</summary>
        void TownRaidWalk(Entity e, ref Raider r, float dt, double now, ref VoxelReader world)
        {
            EntityManager em = EntityManager;
            Entity town = em.GetComponentData<TownRaider>(e).Town;
            if (!em.Exists(town) || !em.HasComponent<Town>(town)) { r.State = RaiderState.Gone; return; }
            Town t = em.GetComponentData<Town>(town);
            int3 goal = Trade.TownGate(em, t);
            float best = TravelRules.QuietReach * 2f;
            using (var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerBody)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity v in all)
                {
                    bool guard = em.HasComponent<NeighbourFolk>(v) && em.GetComponentData<NeighbourFolk>(v).Town == town;
                    bool rescuer = em.HasComponent<TownRescue>(v);
                    if ((!guard && !rescuer) || em.HasComponent<KnockedOut>(v) || em.HasComponent<Travelling>(v)) continue;
                    VillagerBody b = em.GetComponentData<VillagerBody>(v);
                    float d = math.distance(b.Position, r.Position);
                    if (d >= best) continue;
                    best = d;
                    goal = b.Feet;
                }
            GoTo(e, ref r, goal, dt, now, ref world);
        }
    }
}
