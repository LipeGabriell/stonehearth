using System.Collections.Generic;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>A tie with someone (H3-4): who (Villager.Id) and how strong (0 to 100). The same on
    /// both sides. Fed: something added to it today (one that gets nothing in a day fades).</summary>
    [InternalBufferCapacity(6)]
    public struct Bond : IBufferElementData
    {
        public int Id;
        public byte Value;
        public byte Fed;
        /// <summary>World seconds it began: of two equal ties, the older one ranks first.</summary>
        public double Since;
    }

    /// <summary>The numbers of friendship.</summary>
    public static class BondRules
    {
        public const int MostBonds = 6;
        public const int Max = 100;
        /// <summary>Blocks: who is this near counts as company.</summary>
        public const float Reach = 6f;
        /// <summary>A tie an hour: near, working together, at the same leisure, on the same trip.</summary>
        public const int Near = 1, SameWork = 2, SameLeisure = 2, SameTrip = 2;
        /// <summary>Once each: fought in the same raid this near, one got the other up or cured them, one freed the other.</summary>
        public const int FoughtTogether = 10, CaredFor = 20, Rescued = 30;
        public const int DailyFade = 1;
        /// <summary>With the list full, a new tie only goes in in place of the weakest under this.</summary>
        public const int ReplaceBelow = 5;
        public const int FriendAt = 40;
        public const int MostFriends = 3;
        public const int FriendNearby = 3, MostFriendNearby = 6;
        public const int FarFromFriend = -4; public const float FarFromFriendDays = 5f;
        public const int LostAFriend = -10; public const float LostAFriendDays = 5f;
        public const int FriendCameBack = 8; public const float FriendCameBackDays = 3f;
        /// <summary>Courage a fighter has with a friend this near.</summary>
        public const int FriendCourage = 5;
        /// <summary>A fallen friend this near, in sight, is helped up before anything else.</summary>
        public const float FallenFriendReach = 16f;
    }

    /// <summary>
    /// Friendship by living together (H3-4): ties grow with company, an hour at a time, and with
    /// what two people go through together; a friend is a tie of 40 or more among one's three
    /// strongest, both ways. Friendship never changes how fast anyone works.
    /// </summary>
    public static class Bonds
    {
        public static int Of(EntityManager em, Entity v, int otherId)
        {
            if (!em.HasBuffer<Bond>(v)) return 0;
            foreach (Bond b in em.GetBuffer<Bond>(v)) if (b.Id == otherId) return b.Value;
            return 0;
        }

        /// <summary>Add to the tie between two villagers (both sides). A new tie needs room on both
        /// sides: a free place, or the weakest under ReplaceBelow, which goes (from both sides).</summary>
        public static void Add(EntityManager em, Entity a, Entity b, int amount, double now)
        {
            if (amount <= 0 || a == b || !em.Exists(a) || !em.Exists(b) || !em.HasBuffer<Bond>(a) || !em.HasBuffer<Bond>(b)) return;
            if (!Lives.IsResident(em, a) || !Lives.IsResident(em, b)) return;
            int ia = em.GetComponentData<Villager>(a).Id, ib = em.GetComponentData<Villager>(b).Id;
            int at = IndexOf(em.GetBuffer<Bond>(a), ib), bt = IndexOf(em.GetBuffer<Bond>(b), ia);
            if (at < 0 || bt < 0)
            {
                if (at >= 0) em.GetBuffer<Bond>(a).RemoveAt(at); // a half tie (should not be): start again
                if (bt >= 0) em.GetBuffer<Bond>(b).RemoveAt(bt);
                if (!MakeRoom(em, a) || !MakeRoom(em, b)) return;
                em.GetBuffer<Bond>(a).Add(new Bond { Id = ib, Since = now });
                em.GetBuffer<Bond>(b).Add(new Bond { Id = ia, Since = now });
                at = em.GetBuffer<Bond>(a).Length - 1;
                bt = em.GetBuffer<Bond>(b).Length - 1;
            }
            Raise(em.GetBuffer<Bond>(a), at, amount);
            Raise(em.GetBuffer<Bond>(b), bt, amount);
        }

        static void Raise(DynamicBuffer<Bond> bonds, int i, int amount)
        {
            Bond bond = bonds[i];
            bond.Value = (byte)math.min(BondRules.Max, bond.Value + amount);
            bond.Fed = 1;
            bonds[i] = bond;
        }

        static int IndexOf(DynamicBuffer<Bond> bonds, int id)
        {
            for (int i = 0; i < bonds.Length; i++) if (bonds[i].Id == id) return i;
            return -1;
        }

        static bool MakeRoom(EntityManager em, Entity v)
        {
            DynamicBuffer<Bond> bonds = em.GetBuffer<Bond>(v);
            if (bonds.Length < BondRules.MostBonds) return true;
            int weakest = -1;
            for (int i = 0; i < bonds.Length; i++)
                if (weakest < 0 || bonds[i].Value < bonds[weakest].Value) weakest = i;
            if (weakest < 0 || bonds[weakest].Value >= BondRules.ReplaceBelow) return false;
            int gone = bonds[weakest].Id;
            bonds.RemoveAt(weakest);
            Entity other = Lives.Find(em, gone);
            int me = em.GetComponentData<Villager>(v).Id;
            if (other != Entity.Null && em.HasBuffer<Bond>(other))
            {
                DynamicBuffer<Bond> theirs = em.GetBuffer<Bond>(other);
                int j = IndexOf(theirs, me);
                if (j >= 0) theirs.RemoveAt(j);
            }
            return true;
        }

        /// <summary>Remove every tie with someone (they died, or left for good).</summary>
        public static void Forget(EntityManager em, int id)
        {
            using var q = em.CreateEntityQuery(typeof(Bond));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                DynamicBuffer<Bond> bonds = em.GetBuffer<Bond>(e);
                int i = IndexOf(bonds, id);
                if (i >= 0) bonds.RemoveAt(i);
            }
        }

        /// <summary>A day passed: ties that got nothing fade by one (and go at 0).</summary>
        public static void Fade(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(Bond));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                DynamicBuffer<Bond> bonds = em.GetBuffer<Bond>(e);
                for (int i = bonds.Length - 1; i >= 0; i--)
                {
                    Bond b = bonds[i];
                    if (b.Fed == 0) b.Value = (byte)math.max(0, b.Value - BondRules.DailyFade);
                    b.Fed = 0;
                    if (b.Value == 0) bonds.RemoveAt(i);
                    else bonds[i] = b;
                }
            }
        }

        /// <summary>One's own three strongest ties of 40 or more (an older tie first when equal).</summary>
        public static void Top(DynamicBuffer<Bond> bonds, List<int> ids)
        {
            ids.Clear();
            for (int pick = 0; pick < BondRules.MostFriends; pick++)
            {
                int best = -1;
                for (int i = 0; i < bonds.Length; i++)
                {
                    Bond b = bonds[i];
                    if (b.Value < BondRules.FriendAt || ids.Contains(b.Id)) continue;
                    if (best < 0 || b.Value > bonds[best].Value || (b.Value == bonds[best].Value && b.Since < bonds[best].Since)) best = i;
                }
                if (best < 0) break;
                ids.Add(bonds[best].Id);
            }
        }

        static readonly List<int> s_mine = new List<int>(), s_theirs = new List<int>();

        /// <summary>Their friends (ids): each has the other among their three, both ways. At most three.</summary>
        public static List<int> Friends(EntityManager em, Entity v, Dictionary<int, Entity> byId = null)
        {
            var friends = new List<int>();
            if (!em.HasBuffer<Bond>(v)) return friends;
            Top(em.GetBuffer<Bond>(v), s_mine);
            int me = em.GetComponentData<Villager>(v).Id;
            foreach (int id in s_mine)
            {
                Entity other = byId != null ? (byId.TryGetValue(id, out Entity o) ? o : Entity.Null) : Lives.Find(em, id);
                if (other == Entity.Null || !em.HasBuffer<Bond>(other)) continue;
                Top(em.GetBuffer<Bond>(other), s_theirs);
                if (s_theirs.Contains(me)) friends.Add(id);
            }
            return friends;
        }

        public static bool AreFriends(EntityManager em, Entity a, Entity b)
        {
            if (!em.Exists(a) || !em.Exists(b) || !em.HasComponent<Villager>(b)) return false;
            return Friends(em, a).Contains(em.GetComponentData<Villager>(b).Id);
        }

        // ------------------------------------------------------------------ an hour of company

        struct Person
        {
            public Entity E;
            public int Id;
            public float3 At;
            public Entity Home;
            public Entity Trip;
            public bool Child;
            public TaskKind Task;
            public Entity TaskEntity;
            public int Leisure;
            public int ParentA, ParentB;
        }

        static readonly List<Person> s_people = new List<Person>();
        static readonly Dictionary<long, List<int>> s_grid = new Dictionary<long, List<int>>();
        static readonly Stack<List<int>> s_spare = new Stack<List<int>>();

        static long Cell(float3 at) => ((long)(int)math.floor(at.x / BondRules.Reach) << 32) ^ (uint)(int)math.floor(at.z / BondRules.Reach);

        /// <summary>An hour of company: everyone awake adds to the tie with whoever is within six
        /// blocks in the same settlement, or in the same travelling group (a grid of six-block
        /// cells finds who is near). Children only with children and their own parents.</summary>
        public static void Hour(EntityManager em, double now)
        {
            s_people.Clear();
            foreach (var list in s_grid.Values) { list.Clear(); s_spare.Push(list); }
            s_grid.Clear();
            using (var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerBody), typeof(Bond)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                {
                    if (!Lives.IsResident(em, e)) continue;
                    VillagerBody body = em.GetComponentData<VillagerBody>(e);
                    if (body.Sleeping || em.HasComponent<Captive>(e) || em.HasComponent<KnockedOut>(e) || em.HasComponent<Away>(e)) continue;
                    VillagerTask task = em.GetComponentData<VillagerTask>(e);
                    VillagerLife life = em.HasComponent<VillagerLife>(e) ? em.GetComponentData<VillagerLife>(e) : default;
                    var p = new Person
                    {
                        E = e, Id = em.GetComponentData<Villager>(e).Id, At = body.Position,
                        Home = em.HasComponent<Home>(e) ? em.GetComponentData<Home>(e).Settlement : Entity.Null,
                        Trip = em.HasComponent<OnJourney>(e) ? em.GetComponentData<OnJourney>(e).Group : Entity.Null,
                        Child = em.HasComponent<Child>(e), Task = task.Kind, TaskEntity = task.Entity, Leisure = task.Index,
                        ParentA = life.ParentA, ParentB = life.ParentB,
                    };
                    int index = s_people.Count;
                    s_people.Add(p);
                    if (p.Trip != Entity.Null) continue; // on the road: counted with the group, not by place
                    long cell = Cell(p.At);
                    if (!s_grid.TryGetValue(cell, out List<int> here))
                    {
                        here = s_spare.Count > 0 ? s_spare.Pop() : new List<int>();
                        s_grid[cell] = here;
                    }
                    here.Add(index);
                }
            Entity village = Hearth.Voxels.Construction.Colony.Ensure(em);
            for (int i = 0; i < s_people.Count; i++)
            {
                Person p = s_people[i];
                if (p.Home == Entity.Null) { p.Home = village; s_people[i] = p; }
            }
            float reach2 = BondRules.Reach * BondRules.Reach;
            for (int i = 0; i < s_people.Count; i++)
            {
                Person a = s_people[i];
                if (a.Trip != Entity.Null)
                {
                    for (int j = i + 1; j < s_people.Count; j++)
                        if (s_people[j].Trip == a.Trip && MayBond(a, s_people[j])) Add(em, a.E, s_people[j].E, BondRules.SameTrip, now);
                    continue;
                }
                int cx = (int)math.floor(a.At.x / BondRules.Reach), cz = (int)math.floor(a.At.z / BondRules.Reach);
                for (int dx = -1; dx <= 1; dx++)
                for (int dz = -1; dz <= 1; dz++)
                {
                    long cell = ((long)(cx + dx) << 32) ^ (uint)(cz + dz);
                    if (!s_grid.TryGetValue(cell, out List<int> near)) continue;
                    foreach (int j in near)
                    {
                        if (j <= i) continue; // each pair once
                        Person b = s_people[j];
                        if (a.Home != b.Home || math.distancesq(a.At, b.At) > reach2 || !MayBond(a, b)) continue;
                        Add(em, a.E, b.E, Gain(a, b), now);
                    }
                }
            }
        }

        static bool MayBond(in Person a, in Person b)
        {
            if (!a.Child && !b.Child) return true;
            if (a.Child && b.Child) return true;
            Person child = a.Child ? a : b, adult = a.Child ? b : a;
            return adult.Id != 0 && (child.ParentA == adult.Id || child.ParentB == adult.Id);
        }

        static bool Working(TaskKind k) => k is TaskKind.Craft or TaskKind.Build or TaskKind.Scaffold or TaskKind.TakeDown or TaskKind.BuildObject or TaskKind.BuildFire;

        /// <summary>Working at the same workshop or site, or at the same leisure: two a tie; else one.</summary>
        static int Gain(in Person a, in Person b)
        {
            // Crafting side by side is the same workshop; building, the same site (or object).
            if (Working(a.Task) && Working(b.Task) && ((a.Task == TaskKind.Craft && b.Task == TaskKind.Craft) || a.TaskEntity == b.TaskEntity))
                return BondRules.SameWork;
            if (a.Task == TaskKind.Leisure && b.Task == TaskKind.Leisure && a.Leisure == b.Leisure) return BondRules.SameLeisure;
            return BondRules.Near;
        }
    }
}
