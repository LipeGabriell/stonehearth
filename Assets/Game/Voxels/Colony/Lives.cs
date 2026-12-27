using System;
using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    [Flags]
    public enum LifeFlags : byte
    {
        None = 0,
        /// <summary>Fought in the raid going on now (counted when it ends).</summary>
        FoughtThisRaid = 1 << 0,
        /// <summary>A scar not yet through a fight: they fall back sooner in the next one.</summary>
        ScarFresh = 1 << 1,
        /// <summary>Sent to another settlement by the player (not by their own will).</summary>
        OrderedAway = 1 << 2,
        /// <summary>Fought with the fresh scar in this raid: through the first fight when it ends.</summary>
        ScarTested = 1 << 3,
    }

    /// <summary>
    /// A villager's life story (H3-4): surname, parents, the counts that lead to marks, and what is
    /// still pending (a fresh scar, a raid fought, days without pairing). Saved.
    /// </summary>
    public struct VillagerLife : IComponentData
    {
        /// <summary>Index into FamilyRules.Surnames, plus one (0: none yet).</summary>
        public ushort Surname;
        /// <summary>Villager.Id of each parent (0 for whoever came from outside).</summary>
        public int ParentA, ParentB;
        public byte RaidsWon, Expeditions, EnvoyTrips, ChildrenRaised;
        public LifeFlags Flags;
        /// <summary>Marks already given or offered (each is earned once).</summary>
        public VillagerMark Offered;
        /// <summary>No new pair before this day (widowed, in mourning).</summary>
        public int NoPairUntilDay;
        /// <summary>An orphan: the id of one of the couple who took them in.</summary>
        public int GuardianId;
        /// <summary>The post they left for hunger (H2-1 hook).</summary>
        public Entity LeftPost;
    }

    /// <summary>The numbers of the family.</summary>
    public static class FamilyRules
    {
        public const float LineageBonus = 1.08f, StrongLineageBonus = 1.12f;
        /// <summary>Two happy single friends pair up with a tie this strong.</summary>
        public const int PairBondAt = 60;
        /// <summary>Chance the child has the first parent's personality, and the second's (the rest drawn).</summary>
        public const float ParentTraitChance = 0.25f;
        /// <summary>Each main stat: the parents' average, give or take this.</summary>
        public const int StatSpread = 1;
        /// <summary>A child taking a parent's trade starts with this much of the parent's experience.</summary>
        public const float LearnedAtHome = 0.25f;
        public const int FamilyNearby = 5, FarFromFamily = -8;
        public const int FamilyMourning = -15; public const float FamilyMourningDays = 5f;
        public const int TookInAChild = 5; public const float TookInAChildDays = 5f;
        public const int WidowedDays = 10;

        public static readonly string[] Surnames =
        {
            "Ferreira", "Moleiro", "Pedreira", "Carvalho", "Ribeiro", "Pinheiro", "Fontes", "Serrano",
            "Vales", "Outeiro", "Barreiro", "Lagoa", "Matos", "Brandão", "Couto", "Penedo",
            "Vinhal", "Azenha", "Teixo", "Granjo", "Souto", "Bouças", "Lameira", "Castanho",
            "Rochedo", "Seixas", "Faial", "Medronho", "Junqueira", "Choupal", "Arieiro", "Freixo",
            "Cerqueira", "Tojal", "Giesta", "Azevinho", "Mourão", "Codeço", "Aveleira", "Sobral",
        };
    }

    /// <summary>
    /// Lives (H3-4): who counts as a resident, surnames, parents and kin, and what happens to a
    /// villager and their people when something happens to them (death, capture, rescue, a fall,
    /// a cure, growing up, a trade, an order to move).
    /// </summary>
    public static class Lives
    {
        /// <summary>A villager of the village: not a trader, a traveller passing or a craftsman lent for days.</summary>
        public static bool IsResident(EntityManager em, Entity v) =>
            em.HasComponent<Villager>(v) && !em.GetComponentData<Villager>(v).IsTrader
            && !em.HasComponent<Traveller>(v) && !em.HasComponent<Lent>(v);

        public static VillagerLife Life(EntityManager em, Entity v) => em.HasComponent<VillagerLife>(v) ? em.GetComponentData<VillagerLife>(v) : default;

        public static void SetLife(EntityManager em, Entity v, VillagerLife life)
        {
            if (em.HasComponent<VillagerLife>(v)) em.SetComponentData(v, life);
            else em.AddComponentData(v, life);
        }

        public static bool HasFlag(EntityManager em, Entity v, LifeFlags flag) => (Life(em, v).Flags & flag) != 0;

        public static void SetFlag(EntityManager em, Entity v, LifeFlags flag, bool on)
        {
            if (!em.HasComponent<VillagerLife>(v)) return;
            VillagerLife life = em.GetComponentData<VillagerLife>(v);
            LifeFlags flags = on ? life.Flags | flag : life.Flags & ~flag;
            if (flags == life.Flags) return;
            life.Flags = flags;
            em.SetComponentData(v, life);
        }

        public static Entity Find(EntityManager em, int id) => ColonyLog.Find(em, id);

        static double Now(EntityManager em) => em.HasComponent<WorldTime>(Colony.Ensure(em)) ? em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds : 0.0;
        static int Today(EntityManager em) => em.HasComponent<WorldTime>(Colony.Ensure(em)) ? em.GetComponentData<WorldTime>(Colony.Ensure(em)).Day : 1;

        /// <summary>Every resident by id, for many lookups.</summary>
        public static Dictionary<int, Entity> ById(EntityManager em)
        {
            var map = new Dictionary<int, Entity>();
            using var q = em.CreateEntityQuery(typeof(Villager));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all) map[em.GetComponentData<Villager>(e).Id] = e;
            return map;
        }

        // ------------------------------------------------------------------ surnames

        public static string SurnameName(ushort surname) =>
            surname > 0 && surname <= FamilyRules.Surnames.Length ? FamilyRules.Surnames[surname - 1] : "";

        public static string Surname(EntityManager em, Entity v) => SurnameName(Life(em, v).Surname);

        /// <summary>Name and surname, as the sheet and the lists show them.</summary>
        public static string FullName(EntityManager em, Entity v)
        {
            string name = em.GetComponentData<Villager>(v).Name.ToString();
            string surname = Surname(em, v);
            return surname.Length > 0 ? name + " " + surname : name;
        }

        /// <summary>An adult arriving (founder, newcomer): a surname from the list, one nobody in the
        /// village has while any is free. Nothing for someone who already has one.</summary>
        public static void GiveSurname(EntityManager em, Entity v)
        {
            if (!IsResident(em, v) || em.HasComponent<Child>(v)) return;
            VillagerLife life = Life(em, v);
            if (life.Surname != 0) return;
            var used = new HashSet<int>();
            using (var q = em.CreateEntityQuery(typeof(VillagerLife)))
            using (var lives = q.ToComponentDataArray<VillagerLife>(Allocator.Temp))
                foreach (VillagerLife l in lives) if (l.Surname != 0) used.Add(l.Surname);
            Villager villager = em.GetComponentData<Villager>(v);
            var random = Unity.Mathematics.Random.CreateFromIndex((uint)villager.Id * 7919u ^ villager.Look);
            int count = FamilyRules.Surnames.Length;
            int free = count - used.Count;
            if (free <= 0) life.Surname = (ushort)(random.NextInt(count) + 1); // all in use: one repeats
            else
            {
                int pick = random.NextInt(free);
                for (int s = 1; s <= count; s++)
                {
                    if (used.Contains(s)) continue;
                    if (pick-- == 0) { life.Surname = (ushort)s; break; }
                }
            }
            SetLife(em, v, life);
        }

        // ------------------------------------------------------------------ kin

        /// <summary>The parents of someone, alive or in the village's book.</summary>
        static (int, int) ParentsOf(EntityManager em, int id, Dictionary<int, Entity> byId)
        {
            if (id == 0) return (0, 0);
            if (byId.TryGetValue(id, out Entity e) && em.HasComponent<VillagerLife>(e))
            {
                VillagerLife l = em.GetComponentData<VillagerLife>(e);
                return (l.ParentA, l.ParentB);
            }
            return VillageRecord.ParentsOf(em, id);
        }

        static void Ancestors(EntityManager em, int id, Dictionary<int, Entity> byId, Dictionary<int, int> depth)
        {
            depth.Clear();
            depth[id] = 0;
            var (a, b) = ParentsOf(em, id, byId);
            foreach (int p in new[] { a, b })
            {
                if (p == 0) continue;
                if (!depth.ContainsKey(p)) depth[p] = 1;
                var (ga, gb) = ParentsOf(em, p, byId);
                if (ga != 0 && !depth.ContainsKey(ga)) depth[ga] = 2;
                if (gb != 0 && !depth.ContainsKey(gb)) depth[gb] = 2;
            }
        }

        static readonly Dictionary<int, int> s_kinA = new Dictionary<int, int>(), s_kinB = new Dictionary<int, int>();

        /// <summary>Kin up to cousins: one an ancestor of the other up to grandparents, or a shared
        /// parent or grandparent (siblings, uncles and nephews, cousins). These never pair up.</summary>
        public static bool Kin(EntityManager em, int a, int b, Dictionary<int, Entity> byId)
        {
            if (a == 0 || b == 0) return false;
            Ancestors(em, a, byId, s_kinA);
            Ancestors(em, b, byId, s_kinB);
            foreach (var pair in s_kinA)
                if (s_kinB.ContainsKey(pair.Key)) return true;
            return false;
        }

        /// <summary>Partner, parents and children of someone (ids; alive or not).</summary>
        public static void Close(EntityManager em, Entity v, Dictionary<int, Entity> byId, List<int> ids)
        {
            ids.Clear();
            int me = em.GetComponentData<Villager>(v).Id;
            if (em.HasComponent<Family>(v)) ids.Add(em.GetComponentData<Family>(v).PartnerId);
            VillagerLife life = Life(em, v);
            if (life.ParentA != 0) ids.Add(life.ParentA);
            if (life.ParentB != 0) ids.Add(life.ParentB);
            foreach (var pair in byId)
            {
                if (pair.Key == me || !em.HasComponent<VillagerLife>(pair.Value)) continue;
                VillagerLife l = em.GetComponentData<VillagerLife>(pair.Value);
                if ((l.ParentA == me || l.ParentB == me) && !ids.Contains(pair.Key)) ids.Add(pair.Key);
            }
        }

        // ------------------------------------------------------------------ fighting

        /// <summary>The courage a fighter falls back by now: their own, a veteran's ten more, a fresh
        /// scar's fifteen less, five more with a veteran (another) or a friend within six blocks.</summary>
        public static int FightCourage(EntityManager em, Entity v, in Villager villager)
        {
            int courage = villager.Stats.Courage;
            if (Marks.Has(villager, VillagerMark.Veteran)) courage += MarkRules.VeteranCourage;
            if (Marks.Has(villager, VillagerMark.DragonSlayer)) courage += (int)DragonRules.SlayerCourage; // H4-6
            if (HasFlag(em, v, LifeFlags.ScarFresh)) courage += MarkRules.FreshScarCourage;
            if (!em.HasComponent<VillagerBody>(v)) return courage;
            float3 at = em.GetComponentData<VillagerBody>(v).Position;
            bool veteranNear = false, friendNear = false;
            List<int> friends = null;
            using (var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerBody)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity o in all)
                {
                    if (o == v || em.HasComponent<KnockedOut>(o) || em.HasComponent<Captive>(o) || em.HasComponent<Away>(o)) continue;
                    float d2 = math.distancesq(at, em.GetComponentData<VillagerBody>(o).Position);
                    Villager other = em.GetComponentData<Villager>(o);
                    if (!veteranNear && d2 <= MarkRules.VeteranReach * MarkRules.VeteranReach && Marks.Has(other, VillagerMark.Veteran)) veteranNear = true;
                    if (!friendNear && d2 <= BondRules.Reach * BondRules.Reach)
                    {
                        friends ??= Bonds.Friends(em, v);
                        if (friends.Contains(other.Id)) friendNear = true;
                    }
                }
            if (veteranNear) courage += MarkRules.NearVeteranCourage;
            if (friendNear) courage += BondRules.FriendCourage;
            return courage;
        }

        /// <summary>A friend lying fallen within sight (in reach, a clear line), nearest first; or Null.</summary>
        public static Entity FallenFriendInSight(EntityManager em, Entity v, ref VoxelReader world)
        {
            List<int> friends = Bonds.Friends(em, v);
            if (friends.Count == 0) return Entity.Null;
            float3 at = em.GetComponentData<VillagerBody>(v).Position;
            Entity best = Entity.Null;
            float bestD = BondRules.FallenFriendReach * BondRules.FallenFriendReach;
            using var q = em.CreateEntityQuery(typeof(KnockedOut), typeof(VillagerBody), typeof(Villager));
            using var down = q.ToEntityArray(Allocator.Temp);
            foreach (Entity d in down)
            {
                if (d == v || !friends.Contains(em.GetComponentData<Villager>(d).Id)) continue;
                float3 there = em.GetComponentData<VillagerBody>(d).Position;
                float d2 = math.distancesq(at, there);
                if (d2 > bestD || !Combat.Sees(ref world, at, there)) continue;
                bestD = d2;
                best = d;
            }
            return best;
        }

        // ------------------------------------------------------------------ what happens to them

        /// <summary>A fallen villager got up, treated by someone: the scar, and a tie with them.</summary>
        public static void OnRaisedUp(EntityManager em, Entity v, Entity helper)
        {
            Marks.Give(em, v, VillagerMark.Scar);
            if (helper != Entity.Null && em.Exists(helper)) Bonds.Add(em, v, helper, BondRules.CaredFor, Now(em));
        }

        /// <summary>A fever cured by someone: a tie with them (the mark comes with the cure itself).</summary>
        public static void OnCuredBy(EntityManager em, Entity patient, Entity carer)
        {
            if (carer != Entity.Null && em.Exists(carer)) Bonds.Add(em, patient, carer, BondRules.CaredFor, Now(em));
        }

        /// <summary>Carried off by the orcs: their friends feel the loss.</summary>
        public static void OnTaken(EntityManager em, Entity v)
        {
            double now = Now(em);
            foreach (int id in Bonds.Friends(em, v))
            {
                Entity f = Find(em, id);
                if (f != Entity.Null) Thoughts.Add(em, f, ThoughtKind.LostAFriend, now);
            }
        }

        /// <summary>Captives back (ransomed, or freed by a party): each is Freed, their friends are
        /// glad, and each of the party is tied to each of them.</summary>
        public static void OnCaptivesFreed(EntityManager em, IReadOnlyList<Entity> party, IReadOnlyList<Entity> freed)
        {
            double now = Now(em);
            foreach (Entity c in freed)
            {
                if (!em.Exists(c)) continue;
                Marks.Give(em, c, VillagerMark.Freed);
                foreach (int id in Bonds.Friends(em, c))
                {
                    Entity f = Find(em, id);
                    if (f != Entity.Null) Thoughts.Add(em, f, ThoughtKind.FriendCameBack, now);
                }
                if (party == null) continue;
                foreach (Entity rescuer in party) Bonds.Add(em, c, rescuer, BondRules.Rescued, now);
            }
        }

        /// <summary>
        /// Someone dies (before their entity goes): into the village's book; partner, parents and
        /// children mourn as a family and are marked Mourner (the partner may not pair again for ten
        /// days); friends lose a friend; every tie with them goes.
        /// </summary>
        public static void OnDeath(EntityManager em, Entity v, string how)
        {
            if (!em.HasComponent<Villager>(v) || !IsResident(em, v)) return;
            Villager me = em.GetComponentData<Villager>(v);
            double now = Now(em);
            int today = Today(em);
            string cause = em.HasComponent<Captive>(v) ? "levado pelos orcs" : how;
            VillageRecord.Add(em, v, today, cause);
            Pets.OwnerGone(em, v); // EXTRA-3: o mascote passa ao parceiro ou a um filho, ou espera 3 dias
            Dictionary<int, Entity> byId = ById(em);
            var close = new List<int>();
            Close(em, v, byId, close);
            int partner = em.HasComponent<Family>(v) ? em.GetComponentData<Family>(v).PartnerId : 0;
            foreach (int id in close)
            {
                if (!byId.TryGetValue(id, out Entity kin) || kin == v || !IsResident(em, kin)) continue;
                Thoughts.Add(em, kin, ThoughtKind.FamilyMourning, now);
                bool mourner = Marks.Give(em, kin, VillagerMark.Mourner) || Marks.Has(em.GetComponentData<Villager>(kin), VillagerMark.Mourner);
                if (id != partner && !mourner) continue;
                VillagerLife life = Life(em, kin);
                int days = id == partner ? math.max(FamilyRules.WidowedDays, MarkRules.MournerNoPairDays) : MarkRules.MournerNoPairDays;
                life.NoPairUntilDay = math.max(life.NoPairUntilDay, today + days);
                SetLife(em, kin, life);
            }
            foreach (int id in Bonds.Friends(em, v, byId))
                if (byId.TryGetValue(id, out Entity f)) Thoughts.Add(em, f, ThoughtKind.LostAFriend, now);
            Bonds.Forget(em, me.Id);
        }

        /// <summary>A child grew up: each living parent has raised one more (two make them Parent).</summary>
        public static void OnGrownUp(EntityManager em, Entity child)
        {
            VillagerLife life = Life(em, child);
            foreach (int id in new[] { life.ParentA, life.ParentB })
            {
                if (id == 0) continue;
                Entity parent = Find(em, id);
                if (parent == Entity.Null || !em.HasComponent<VillagerLife>(parent)) continue;
                VillagerLife p = em.GetComponentData<VillagerLife>(parent);
                p.ChildrenRaised = (byte)math.min(255, p.ChildrenRaised + 1);
                em.SetComponentData(parent, p);
                if (p.ChildrenRaised >= MarkRules.ParentChildren) Marks.Give(em, parent, VillagerMark.Parent);
            }
        }

        /// <summary>Took up a trade one of their parents has: starting from nothing in it, they begin
        /// with a quarter of that parent's experience ("learned at home"; a dead parent's from the book).</summary>
        public static void OnTookTrade(EntityManager em, Entity v)
        {
            if (!em.HasComponent<VillagerLife>(v)) return;
            Villager villager = em.GetComponentData<Villager>(v);
            if (villager.Profession == Profession.Worker || villager.Experience > 0) return;
            VillagerLife life = em.GetComponentData<VillagerLife>(v);
            int best = 0;
            foreach (int id in new[] { life.ParentA, life.ParentB })
            {
                if (id == 0) continue;
                best = math.max(best, ExperienceOf(em, id, villager.Profession));
            }
            int learned = (int)math.floor(best * FamilyRules.LearnedAtHome);
            if (learned <= 0) return;
            villager.Experience = learned;
            em.SetComponentData(v, villager);
            ColonyLog.Post(em, $"{villager.Name} aprendeu em casa: começa {Professions.Name(villager.Profession).ToLowerInvariant()} com {learned} de experiência.", MessageKind.Villager, null, v);
        }

        /// <summary>Someone's experience in a trade: alive, from their own; dead, from the book.</summary>
        public static int ExperienceOf(EntityManager em, int id, Profession p)
        {
            Entity e = Find(em, id);
            if (e != Entity.Null)
            {
                Villager who = em.GetComponentData<Villager>(e);
                if (who.Profession == p) return who.Experience;
                return em.HasComponent<TradeExperience>(e) ? em.GetComponentData<TradeExperience>(e).Get(p) : 0;
            }
            return VillageRecord.ExperienceOf(em, id, p);
        }

        /// <summary>
        /// The player sends someone to live in another settlement (an outpost, H2-1). Their friends
        /// elsewhere and they miss each other; their children who are still children go along when
        /// the partner goes too or there is none. Only who belongs where: the walk is H2-1's.
        /// </summary>
        public static void MoveByOrder(EntityManager em, Entity v, Entity settlement)
        {
            Settlements.SetHome(em, v, settlement);
            SetFlag(em, v, LifeFlags.OrderedAway, true);
            Dictionary<int, Entity> byId = ById(em);
            double now = Now(em);
            Entity mine = HomeEntity(em, v);
            foreach (int id in Bonds.Friends(em, v, byId))
            {
                if (!byId.TryGetValue(id, out Entity f) || HomeEntity(em, f) == mine) continue;
                Thoughts.Add(em, v, ThoughtKind.FarFromFriend, now);
                Thoughts.Add(em, f, ThoughtKind.FarFromFriend, now);
            }
            int me = em.GetComponentData<Villager>(v).Id;
            int partnerId = em.HasComponent<Family>(v) ? em.GetComponentData<Family>(v).PartnerId : 0;
            bool partnerGoes = partnerId == 0 || !byId.TryGetValue(partnerId, out Entity partner) || HomeEntity(em, partner) == mine;
            if (!partnerGoes) return; // the children stay with whoever stays
            foreach (var pair in byId)
            {
                Entity c = pair.Value;
                if (!em.HasComponent<Child>(c) || !em.HasComponent<VillagerLife>(c)) continue;
                VillagerLife l = em.GetComponentData<VillagerLife>(c);
                if (l.ParentA == me || l.ParentB == me) Settlements.SetHome(em, c, settlement);
            }
        }

        /// <summary>The settlement someone lives in by their Home (the village without one), on the road too.</summary>
        public static Entity HomeEntity(EntityManager em, Entity v)
        {
            if (em.HasComponent<Home>(v))
            {
                Entity h = em.GetComponentData<Home>(v).Settlement;
                if (h != Entity.Null && em.Exists(h)) return h;
            }
            return Colony.Ensure(em);
        }

        // ------------------------------------------------------------------ an hour, a day

        static readonly List<int> s_close = new List<int>();

        /// <summary>The thoughts that come from where one's people are: friends near, family near or
        /// kept away, a child near a parent of family, the captivity remembered under a raid warning.</summary>
        public static void HourThoughts(EntityManager em)
        {
            Dictionary<int, Entity> byId = ById(em);
            bool warning = em.HasComponent<RaidWarning>(Colony.Ensure(em));
            var homes = new Dictionary<Entity, Entity>();
            // Each one's children, gathered once (not a search per parent).
            var childrenOf = new Dictionary<int, List<Entity>>();
            foreach (var pair in byId)
            {
                homes[pair.Value] = HomeEntity(em, pair.Value);
                if (!em.HasComponent<VillagerLife>(pair.Value)) continue;
                VillagerLife l = em.GetComponentData<VillagerLife>(pair.Value);
                foreach (int parent in new[] { l.ParentA, l.ParentB })
                {
                    if (parent == 0) continue;
                    if (!childrenOf.TryGetValue(parent, out List<Entity> kids)) childrenOf[parent] = kids = new List<Entity>();
                    kids.Add(pair.Value);
                }
            }
            foreach (var pair in byId)
            {
                Entity v = pair.Value;
                if (!IsResident(em, v) || !em.HasBuffer<Thought>(v)) continue;
                Villager villager = em.GetComponentData<Villager>(v);
                Entity home = homes[v];
                int friendsNear = 0;
                foreach (int id in Bonds.Friends(em, v, byId))
                    if (byId.TryGetValue(id, out Entity f) && homes[f] == home) friendsNear++;
                int family = 0, apart = 0;
                bool orderedApart = HasFlag(em, v, LifeFlags.OrderedAway);
                bool childNear = false;
                if (!em.HasComponent<Child>(v))
                {
                    int me = villager.Id;
                    int partnerId = em.HasComponent<Family>(v) ? em.GetComponentData<Family>(v).PartnerId : 0;
                    void Count(Entity k)
                    {
                        family++;
                        if (homes[k] == home) return;
                        apart++;
                        orderedApart |= HasFlag(em, k, LifeFlags.OrderedAway);
                    }
                    if (partnerId != 0 && byId.TryGetValue(partnerId, out Entity partner)) Count(partner);
                    if (childrenOf.TryGetValue(me, out List<Entity> kids))
                        foreach (Entity kid in kids)
                        {
                            if (homes[kid] == home) childNear = true;
                            if (em.HasComponent<Child>(kid)) Count(kid);
                        }
                }
                DynamicBuffer<Thought> thoughts = em.GetBuffer<Thought>(v);
                Thoughts.SetValue(thoughts, ThoughtKind.FriendNearby, math.min(BondRules.MostFriendNearby, BondRules.FriendNearby * friendsNear));
                Thoughts.Set(thoughts, ThoughtKind.FamilyNearby, family > 0 && apart == 0);
                Thoughts.Set(thoughts, ThoughtKind.FarFromFamily, apart > 0 && orderedApart);
                Thoughts.Set(thoughts, ThoughtKind.ChildNearby, childNear && Marks.Has(villager, VillagerMark.Parent));
                Thoughts.Set(thoughts, ThoughtKind.RemembersCaptivity, warning && Marks.Has(villager, VillagerMark.Freed));
            }
        }

        /// <summary>A day: ties fade, orphans are taken in, masters are found.</summary>
        public static void Day(EntityManager em)
        {
            Bonds.Fade(em);
            Dictionary<int, Entity> byId = ById(em);
            foreach (var pair in byId)
            {
                Entity v = pair.Value;
                if (IsResident(em, v)) Marks.CheckMaster(em, v);
            }
            TakeInOrphans(em, byId);
        }

        /// <summary>A child with neither parent alive is taken in by the happiest couple of their
        /// settlement (keeping their own surname).</summary>
        static void TakeInOrphans(EntityManager em, Dictionary<int, Entity> byId)
        {
            double now = Now(em);
            foreach (var pair in byId)
            {
                Entity c = pair.Value;
                if (!em.HasComponent<Child>(c) || !em.HasComponent<VillagerLife>(c)) continue;
                VillagerLife life = em.GetComponentData<VillagerLife>(c);
                if (byId.ContainsKey(life.ParentA) || byId.ContainsKey(life.ParentB)) continue;
                if (life.GuardianId != 0 && byId.ContainsKey(life.GuardianId)) continue;
                Entity home = HomeEntity(em, c);
                Entity best = Entity.Null, bestPartner = Entity.Null;
                float happiest = -1f;
                foreach (var other in byId)
                {
                    Entity a = other.Value;
                    if (!em.HasComponent<Family>(a) || em.HasComponent<Child>(a) || HomeEntity(em, a) != home) continue;
                    int partnerId = em.GetComponentData<Family>(a).PartnerId;
                    if (partnerId < other.Key || !byId.TryGetValue(partnerId, out Entity b)) continue; // each couple once
                    float mood = em.GetComponentData<VillagerNeeds>(a).Mood + em.GetComponentData<VillagerNeeds>(b).Mood;
                    if (mood > happiest) { happiest = mood; best = a; bestPartner = b; }
                }
                if (best == Entity.Null) continue;
                life.GuardianId = em.GetComponentData<Villager>(best).Id;
                em.SetComponentData(c, life);
                Thoughts.Add(em, best, ThoughtKind.TookInAChild, now);
                Thoughts.Add(em, bestPartner, ThoughtKind.TookInAChild, now);
                ColonyLog.Post(em, $"{em.GetComponentData<Villager>(best).Name} e {em.GetComponentData<Villager>(bestPartner).Name} acolheram {em.GetComponentData<Villager>(c).Name}.", MessageKind.Villager, null, c);
            }
        }

        // ------------------------------------------------------------------ houses

        /// <summary>The name of a house a couple sleeps in (no name given): "Casa dos [Sobrenome]",
        /// with both surnames when they differ. Null when its sleepers are not a couple.</summary>
        public static string CoupleHouseName(EntityManager em, List<int> sleepers)
        {
            foreach (int a in sleepers)
            {
                Entity ea = Find(em, a);
                if (ea == Entity.Null || !em.HasComponent<Family>(ea)) continue;
                int b = em.GetComponentData<Family>(ea).PartnerId;
                if (!sleepers.Contains(b)) continue;
                Entity eb = Find(em, b);
                if (eb == Entity.Null) continue;
                string sa = Surname(em, ea), sb = Surname(em, eb);
                if (sa.Length == 0 && sb.Length == 0) return null;
                if (sa.Length == 0 || sb.Length == 0 || sa == sb) return "Casa dos " + (sa.Length > 0 ? sa : sb);
                return $"Casa dos {sa} e {sb}";
            }
            return null;
        }
    }

    /// <summary>
    /// Lives over time: an hour of company and its thoughts; a day of fading ties, orphans and
    /// masters; and raids watched for who fights in them (three won make a veteran, the first
    /// fight after a scar is the scared one, fighting side by side ties people).
    /// </summary>
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    public partial class LivesSystem : SystemBase
    {
        long _lastHour = -1;
        int _lastDay = -1;
        bool _raid, _warned;
        double _nextLook;
        readonly HashSet<long> _foughtSideBySide = new HashSet<long>();
        readonly List<(Entity v, float3 at, int id)> _fighting = new List<(Entity, float3, int)>();

        /// <summary>Tests: the time the last hour of company took, in milliseconds.</summary>
        public double LastHourMs { get; private set; }
        public double TotalMs { get; private set; }

        EntityQuery _raiders, _colony;

        protected override void OnCreate()
        {
            RequireForUpdate<WorldTime>();
            // A raid on the village: orcs that are neither a patrol, a group on the road nor at their camp (as Defense.RaidersAround).
            _raiders = GetEntityQuery(ComponentType.ReadOnly<Raider>(), ComponentType.Exclude<OrcPatrol>(), ComponentType.Exclude<OnJourney>(),
                ComponentType.Exclude<AtCamp>());
            _colony = GetEntityQuery(ComponentType.ReadOnly<ColonyClock>());
        }

        protected override void OnUpdate()
        {
            long started = System.Diagnostics.Stopwatch.GetTimestamp();
            EntityManager em = EntityManager;
            WorldTime time = SystemAPI.GetSingleton<WorldTime>();
            double now = time.Seconds;
            WatchRaid(em, now);
            long hour = (long)(now / (WorldTime.DayLength / 24.0));
            if (_lastHour < 0) _lastHour = hour;
            if (_lastDay < 0) _lastDay = time.Day;
            if (time.Day != _lastDay)
            {
                _lastDay = time.Day;
                Lives.Day(em);
            }
            if (hour != _lastHour)
            {
                _lastHour = hour;
                long hourStart = System.Diagnostics.Stopwatch.GetTimestamp();
                Bonds.Hour(em, now);
                Lives.HourThoughts(em);
                LastHourMs = (System.Diagnostics.Stopwatch.GetTimestamp() - hourStart) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            }
            TotalMs += (System.Diagnostics.Stopwatch.GetTimestamp() - started) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        }

        /// <summary>Who is fighting a raid (on a raider), a few times a second of game; when the raid
        /// ends without the banner taken, it counts as won for them.</summary>
        void WatchRaid(EntityManager em, double now)
        {
            if (_colony.IsEmpty) return;
            Entity colony = _colony.GetSingletonEntity();
            bool warned = em.HasComponent<RaidWarning>(colony);
            if (warned != _warned)
            {
                _warned = warned;
                Lives.HourThoughts(em); // the captivity remembered as the warning comes, and gone with it
            }
            bool raid = !_raiders.IsEmpty;
            if (raid && !_raid) { _raid = true; _foughtSideBySide.Clear(); }
            if (raid)
            {
                if (now < _nextLook) return;
                _nextLook = now + 0.5;
                _fighting.Clear();
                using var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerTask), typeof(VillagerBody));
                using var all = q.ToEntityArray(Allocator.Temp);
                foreach (Entity v in all)
                {
                    VillagerTask task = em.GetComponentData<VillagerTask>(v);
                    if (task.Kind != TaskKind.Defend || task.Entity == Entity.Null || !em.Exists(task.Entity) || !em.HasComponent<Raider>(task.Entity)) continue;
                    if (Defense.AwayFromTheVillage(em, task.Entity) || !Lives.IsResident(em, v)) continue;
                    Lives.SetFlag(em, v, LifeFlags.FoughtThisRaid, true);
                    if (Lives.HasFlag(em, v, LifeFlags.ScarFresh)) Lives.SetFlag(em, v, LifeFlags.ScarTested, true);
                    _fighting.Add((v, em.GetComponentData<VillagerBody>(v).Position, em.GetComponentData<Villager>(v).Id));
                }
                for (int i = 0; i < _fighting.Count; i++)
                for (int j = i + 1; j < _fighting.Count; j++)
                {
                    if (math.distancesq(_fighting[i].at, _fighting[j].at) > BondRules.Reach * BondRules.Reach) continue;
                    int lo = math.min(_fighting[i].id, _fighting[j].id), hi = math.max(_fighting[i].id, _fighting[j].id);
                    if (!_foughtSideBySide.Add(((long)lo << 32) | (uint)hi)) continue;
                    Bonds.Add(em, _fighting[i].v, _fighting[j].v, BondRules.FoughtTogether, now);
                }
                return;
            }
            if (!_raid) return;
            _raid = false;
            EndRaid(em, !em.HasComponent<ColonyDefeat>(colony));
        }

        /// <summary>The raid is over: those who fought count it (if won) and are through their first fight.</summary>
        public static void EndRaid(EntityManager em, bool won)
        {
            using var q = em.CreateEntityQuery(typeof(VillagerLife), typeof(Villager));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in all)
            {
                VillagerLife life = em.GetComponentData<VillagerLife>(v);
                if ((life.Flags & LifeFlags.FoughtThisRaid) == 0) continue;
                if ((life.Flags & LifeFlags.ScarTested) != 0) life.Flags &= ~(LifeFlags.ScarFresh | LifeFlags.ScarTested);
                life.Flags &= ~LifeFlags.FoughtThisRaid;
                Combat.SpendArrow(em, v); // H4-6
                if (won) life.RaidsWon = (byte)math.min(255, life.RaidsWon + 1);
                em.SetComponentData(v, life);
                if (won && life.RaidsWon >= MarkRules.VeteranRaids) Marks.Give(em, v, VillagerMark.Veteran);
            }
        }
    }
}
