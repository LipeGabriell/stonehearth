using System.Collections.Generic;
using Hearth.Fighting;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// The guard wolf (EXTRA-1 D): a tamed wolf is an animal of its own. It belongs to whoever tamed
    /// it (a shepherd or trapper of level 2, its keeper), keeps to its post (a pen, or a patrol
    /// point), fights wild wolves, bears and orcs that come near the post or attack its keeper,
    /// falls back when badly hurt and may die. It eats a meat a day brought by its keeper and leaves
    /// after three days without; without a keeper it waits three days for another. Two of them at
    /// one post have a pup now and then. Few of them at once: the steering and the blows are plain
    /// code, outside the movement job.
    /// </summary>
    public static class GuardWolves
    {
        /// <summary>EXTRA-3: o lobo-mascote do Caçador (Pet) é outro papel do mesmo bicho domado: não é guarda.</summary>
        public static bool IsGuard(in WildAnimal a) => a.Kind == WildAnimalKind.Wolf && a.Tamed && a.Pet == 0 && a.Health > 0f;

        /// <summary>Guard wolves a keeper has.</summary>
        public static int Count(EntityManager em, int keeperId)
        {
            if (keeperId == 0) return 0;
            int n = 0;
            using var q = em.CreateEntityQuery(typeof(WildAnimal));
            using var all = q.ToComponentDataArray<WildAnimal>(Allocator.Temp);
            foreach (WildAnimal a in all) if (IsGuard(a) && a.KeeperId == keeperId) n++;
            return n;
        }

        public static float Attack(in WildAnimal a) => FaunaRules.WolfAttack + (a.Name != 0 ? FaunaRules.GuardNamedAttack : 0f);

        /// <summary>O lobo de guarda nos números da conta única.</summary>
        static CombatNumbers Numbers(in WildAnimal a) => Beasts.Tame(Attack(a), FaunaRules.WolfDefense, a.MaxHealth);

        static bool Retreating(in WildAnimal a) => a.Health < a.MaxHealth * FaunaRules.GuardRetreat;

        static bool Beast(in WildAnimal a) => !a.Tamed && a.Health > 0f && (a.Kind == WildAnimalKind.Wolf || a.Kind == WildAnimalKind.Bear);

        static Dictionary<int, float3> Keepers(EntityManager em)
        {
            var keepers = new Dictionary<int, float3>();
            using var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerBody));
            using var people = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in people)
            {
                if (em.HasComponent<Travelling>(v)) continue;
                keepers[em.GetComponentData<Villager>(v).Id] = em.GetComponentData<VillagerBody>(v).Position;
            }
            return keepers;
        }

        /// <summary>Before the movement job: where each guard goes. Badly hurt, to its keeper (or its
        /// post); else after the nearest beast or orc near its post, or near its keeper and at them;
        /// and never far from its post.</summary>
        public static void Steer(EntityManager em, NativeArray<WildAnimal> animals)
        {
            Dictionary<int, float3> keepers = null;
            List<float3> orcs = null;
            for (int i = 0; i < animals.Length; i++)
            {
                WildAnimal a = animals[i];
                if (!IsGuard(a)) continue;
                keepers ??= Keepers(em);
                if (orcs == null)
                {
                    orcs = new List<float3>();
                    using var rq = em.CreateEntityQuery(typeof(Raider));
                    using var raiders = rq.ToComponentDataArray<Raider>(Allocator.Temp);
                    foreach (Raider r in raiders) if (r.Health > 0f && r.State != RaiderState.Gone) orcs.Add(r.Position);
                }
                a.Guarding = false;
                bool keeper = keepers.TryGetValue(a.KeeperId, out float3 keeperAt);
                if (Retreating(a))
                {
                    a.WanderTarget = keeper ? keeperAt : a.Den;
                    a.Guarding = true;
                    animals[i] = a;
                    continue;
                }
                if (a.Grow == 0)
                {
                    float best = float.MaxValue;
                    float3 foe = default;
                    bool spatial = em.World.GetExistingSystemManaged<BodySpaceSystem>() != null;
                    void Consider(float3 at, float heading, BodyShape body)
                    {
                        bool post = math.distance(at.xz, a.Den.xz) <= FaunaRules.GuardReach;
                        bool atKeeper = keeper && math.distance(at.xz, keeperAt.xz) <= FaunaRules.KeeperAttackedReach
                                        && math.distance(a.Position.xz, keeperAt.xz) <= FaunaRules.GuardReach;
                        if (!post && !atKeeper) return;
                        float d = math.distancesq(at, a.Position);
                        if (d < best) { best = d; float2 from = math.normalizesafe(a.Position.xz - at.xz, new float2(1f, 0f)); foe = at; if (!spatial) return; foe.xz += from * (CombatBodies.Contact(Beasts.Of(a).Shape, body, heading, from) + HuntRules.Gap); }
                    }
                    for (int j = 0; j < animals.Length; j++) if (Beast(animals[j])) Consider(animals[j].Position, animals[j].Heading, Beasts.Of(animals[j]).Shape);
                    foreach (float3 orc in orcs) Consider(orc, 0f, CombatBodies.Table.Orc);
                    if (best < float.MaxValue)
                    {
                        a.WanderTarget = foe;
                        a.Guarding = true;
                        animals[i] = a;
                        continue;
                    }
                }
                // On its way to a new post along its route: the route leads it there.
                if (!a.FollowingRoute && math.distance(a.Position.xz, a.Den.xz) > FaunaRules.GuardLeash)
                {
                    a.WanderTarget = a.Den;
                    a.Guarding = true;
                }
                animals[i] = a;
            }
        }

        /// <summary>Encostados, sem um corpo dentro do outro, já dá para morder; cada um só o que está diante da boca.</summary>
        static bool Meets(in WildAnimal g, float3 at, float heading, in BodyShape other) => math.abs(g.Position.y - at.y) < BodySpace.Tall
            && CombatBodies.Gap(g.Position.xz, g.Heading, Beasts.Of(g).Shape, at.xz, heading, other) <= HuntRules.StrikeSlack;

        /// <summary>After the movement job: blows with whatever beast or orc stands within reach of a
        /// guard. They all bite it; it bites the nearest back, unless it is falling back.</summary>
        public static void Fight(EntityManager em, NativeArray<WildAnimal> animals, float dt)
        {
            bool spatial = em.World.GetExistingSystemManaged<BodySpaceSystem>() != null;
            float reach = Combat.MeleeReach * Combat.MeleeReach;
            NativeArray<Entity> raiderIds = default;
            NativeArray<Raider> raiders = default;
            try
            {
                for (int i = 0; i < animals.Length; i++)
                {
                    WildAnimal g = animals[i];
                    // EXTRA-3: o lobo do Caçador luta pela mesma regra (na caça, com a presa que revida).
                    if (!(IsGuard(g) || Pets.Fights(g)) || g.Grow > 0) continue;
                    bool back = Retreating(g);
                    int target = -1;
                    float best = float.MaxValue;
                    for (int j = 0; j < animals.Length; j++)
                    {
                        WildAnimal w = animals[j];
                        if (j == i || !Beast(w)) continue;
                        float d = math.distancesq(w.Position, g.Position);
                        bool on = d <= reach, meets = on || spatial && Meets(g, w.Position, w.Heading, Beasts.Of(w).Shape);
                        if (!meets) continue;
                        bool faces = CombatBodies.Faces(w.Position.xz, w.Heading, g.Position.xz);
                        if (!faces && w.State != WildAnimalState.Hunt)
                        {
                            // Atacado de lado, vira-se para quem o morde.
                            w.Heading = math.atan2(g.Position.x - w.Position.x, g.Position.z - w.Position.z);
                            animals[j] = w;
                        }
                        if (on || faces) g.Health -= CombatMath.Resolve(Beasts.Of(w).Numbers, Numbers(g), new Blow { Weight = dt }).Points;
                        if (d < best && (on || CombatBodies.Faces(g.Position.xz, g.Heading, w.Position.xz))) { best = d; target = j; }
                    }
                    if (!raiders.IsCreated)
                    {
                        using var rq = em.CreateEntityQuery(typeof(Raider));
                        raiderIds = rq.ToEntityArray(Allocator.Temp);
                        raiders = rq.ToComponentDataArray<Raider>(Allocator.Temp);
                    }
                    int orc = -1;
                    for (int r = 0; r < raiders.Length; r++)
                    {
                        Raider o = raiders[r];
                        if (o.Health <= 0f || o.State == RaiderState.Gone) continue;
                        float d = math.distancesq(o.Position, g.Position);
                        if (d > reach && (!spatial || !Meets(g, o.Position, o.Heading, CombatBodies.Of(CombatBodies.Table, o.Kind)))) continue;
                        g.Health -= Combat.Hit(Combat.RaiderAttack(o.Kind), FaunaRules.WolfDefense) * dt;
                        if (d < best && (d <= reach || CombatBodies.Faces(g.Position.xz, g.Heading, o.Position.xz))) { best = d; orc = r; target = -1; }
                    }
                    if (!back)
                    {
                        if (target >= 0)
                        {
                            WildAnimal w = animals[target];
                            w.Health -= CombatMath.Resolve(Numbers(g), Beasts.Of(w).Numbers, new Blow { Weight = dt }).Points;
                            animals[target] = w;
                        }
                        else if (orc >= 0)
                        {
                            Raider o = raiders[orc];
                            o.Health -= Combat.Hit(Attack(g), Combat.RaiderDefense(o.Kind)) * dt;
                            raiders[orc] = o;
                            em.SetComponentData(raiderIds[orc], o);
                        }
                    }
                    animals[i] = g;
                }
            }
            finally
            {
                if (raiders.IsCreated) raiders.Dispose();
                if (raiderIds.IsCreated) raiderIds.Dispose();
            }
        }

        /// <summary>A grown ox fights back the wolves at it (EXTRA-1 C): they bite it, it butts the
        /// nearest. Two wolves do not bring down an ox; an ox brought down is lost.</summary>
        public static void OxenFightBack(EntityManager em, NativeArray<WildAnimal> animals, float dt)
        {
            bool spatial = em.World.GetExistingSystemManaged<BodySpaceSystem>() != null;
            using var q = em.CreateEntityQuery(typeof(Animal));
            if (q.IsEmpty) return;
            using var stock = q.ToEntityArray(Allocator.Temp);
            float reach = Combat.MeleeReach * Combat.MeleeReach;
            foreach (Entity e in stock)
            {
                Animal ox = em.GetComponentData<Animal>(e);
                if (!ox.IsOx) continue;
                int target = -1;
                float best = float.MaxValue;
                bool bitten = false;
                for (int j = 0; j < animals.Length; j++)
                {
                    WildAnimal w = animals[j];
                    if (w.Kind != WildAnimalKind.Wolf || w.Tamed || w.Health <= 0f) continue;
                    float d = math.distancesq(w.Position, ox.Position);
                    if (d > reach && (!spatial || CombatBodies.Bite(ox.Position, w.Position, w.Heading, Beasts.Of(w).Shape) > Combat.MeleeReach)) continue; // do focinho, e não do meio do lobo
                    bitten = true;
                    ox.Health -= CombatMath.Resolve(Beasts.Of(w).Numbers, Beasts.Tame(HerdRules.OxAttack, HerdRules.OxDefense, HerdRules.OxHealth), new Blow { Weight = dt }).Points;
                    if (d < best) { best = d; target = j; }
                }
                if (!bitten) continue;
                if (target >= 0)
                {
                    WildAnimal w = animals[target];
                    w.Health -= CombatMath.Resolve(Beasts.Tame(HerdRules.OxAttack, HerdRules.OxDefense, HerdRules.OxHealth), Beasts.Of(w).Numbers, new Blow { Weight = dt }).Points;
                    animals[target] = w;
                }
                if (ox.Health > 0f) { em.SetComponentData(e, ox); continue; }
                HerdNames.Gone(em, ox.KeeperId, ox.Name, killed: true, (int3)math.floor(ox.Position));
                ColonyLog.Post(em, "Os lobos derrubaram um boi.", MessageKind.Danger, (int3)math.floor(ox.Position));
                if (ox.Plough) Ploughing.Release(em, e);
                em.DestroyEntity(e);
            }
        }

        /// <summary>Whether a farm animal is one the wolves cannot carry off (a grown ox fights instead).</summary>
        public static bool StandsItsGround(EntityManager em, Entity livestock) =>
            em.HasComponent<Animal>(livestock) && em.GetComponentData<Animal>(livestock).IsOx;

        /// <summary>A guard wolf fell.</summary>
        public static void Died(EntityManager em, in WildAnimal a, int3 at)
        {
            string name = HerdNames.Of(a.Name);
            ColonyLog.Post(em, name.Length > 0 ? $"{name}, o lobo de guarda, morreu lutando." : "Um lobo de guarda morreu lutando.", MessageKind.Danger, at);
            if (a.Name != 0)
            {
                Entity keeper = a.KeeperId != 0 ? ColonyLog.Find(em, a.KeeperId) : Entity.Null;
                if (keeper != Entity.Null && em.Exists(keeper))
                    Thoughts.Add(em, keeper, ThoughtKind.LostAnAnimal, em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds);
            }
        }

        /// <summary>Tamed by a keeper: its post is the nearest pen, or where it stands.</summary>
        public static void Tamed(EntityManager em, ref WildAnimal a, int keeperId, int day)
        {
            a.Tamed = true;
            a.Taming = false;
            a.KeeperId = keeperId;
            a.DaysUnfed = 0;
            a.KeeperlessDays = 0;
            a.PupDay = day;
            a.FedDay = day;
        }

        /// <summary>Its keeper brought it its meat (a villager of the trade with no guard's keeper
        /// takes it over).</summary>
        public static void Fed(EntityManager em, Entity wolf, int keeperId, int day)
        {
            WildAnimal a = em.GetComponentData<WildAnimal>(wolf);
            TakeOver(ref a, keeperId);
            a.DaysUnfed = 0;
            a.FedDay = day;
            a.Friendship = math.min(1f, a.Friendship + HerdRules.FeedGain);
            em.SetComponentData(wolf, a);
        }

        /// <summary>Its keeper bandaged it: it heals twice as fast tomorrow.</summary>
        public static void Treated(EntityManager em, Entity wolf, int keeperId, int day)
        {
            WildAnimal a = em.GetComponentData<WildAnimal>(wolf);
            TakeOver(ref a, keeperId);
            a.TreatedDay = day;
            a.Friendship = math.min(1f, a.Friendship + HerdRules.FeedGain);
            em.SetComponentData(wolf, a);
        }

        static void TakeOver(ref WildAnimal a, int keeperId)
        {
            if (a.KeeperId == keeperId) return;
            a.KeeperId = keeperId;
            a.Friendship *= 0.5f;
            a.KeeperlessDays = 0;
        }

        /// <summary>Whether a villager is still this guard's keeper (alive, of the trade).</summary>
        public static bool HasKeeper(EntityManager em, in WildAnimal a)
        {
            if (a.KeeperId == 0) return false;
            Entity keeper = ColonyLog.Find(em, a.KeeperId);
            return keeper != Entity.Null && em.Exists(keeper) && em.HasComponent<Villager>(keeper)
                && WolfTraining.Qualified(em.GetComponentData<Villager>(keeper));
        }

        /// <summary>A guard leaves: wild again.</summary>
        static void Leave(EntityManager em, Entity e, ref WildAnimal a, string why)
        {
            string name = HerdNames.Of(a.Name);
            ColonyLog.Post(em, (name.Length > 0 ? $"{name}, o lobo de guarda, foi embora" : "Um lobo de guarda foi embora") + $": {why}.", MessageKind.Danger, (int3)math.floor(a.Position));
            a.Tamed = false;
            a.KeeperId = 0;
            a.Name = 0;
            a.Friendship = 0f;
            a.Guarding = false;
            a.Lair = 0;
            a.State = WildAnimalState.Roam;
            a.Den = a.Position;
            a.WanderTarget = a.Position;
            if (em.HasBuffer<PatrolStep>(e)) em.RemoveComponent<PatrolStep>(e);
        }

        /// <summary>A day for every guard: hungrier unless fed, healing (more if bandaged), its keeper
        /// still there or not, friendship fading and the name it earns, a pup growing, and a pup for
        /// a couple at one post.</summary>
        public static void Day(EntityManager em, int day)
        {
            using var q = em.CreateEntityQuery(typeof(WildAnimal));
            using var all = q.ToEntityArray(Allocator.Temp);
            var guards = new List<Entity>();
            foreach (Entity e in all)
            {
                WildAnimal a = em.GetComponentData<WildAnimal>(e);
                if (!IsGuard(a)) continue;
                if (a.FedDay != day - 1 && a.FedDay != day) a.DaysUnfed = (byte)math.min(255, a.DaysUnfed + 1);
                if (a.DaysUnfed >= FaunaRules.GuardStarveDays) { Leave(em, e, ref a, "três dias sem carne"); em.SetComponentData(e, a); continue; }
                if (HasKeeper(em, a)) a.KeeperlessDays = 0;
                else if (++a.KeeperlessDays >= FaunaRules.GuardKeeperlessDays) { Leave(em, e, ref a, "ninguém assumiu o tratador"); em.SetComponentData(e, a); continue; }
                float heal = a.MaxHealth * FaunaRules.GuardHealPerDay * (a.TreatedDay == day - 1 ? FaunaRules.GuardTreatedFactor : 1f);
                a.Health = math.min(a.MaxHealth, a.Health + heal);
                a.Friendship = math.max(0f, a.Friendship - HerdRules.FriendshipFade);
                if (a.Friendship >= HerdRules.NameFriendship && a.Name == 0)
                {
                    a.Name = HerdNames.Pick((uint)(e.Index * 131 + day));
                    ColonyLog.Post(em, $"O lobo de guarda ganhou nome: {HerdNames.Of(a.Name)}.", MessageKind.Villager, (int3)math.floor(a.Position));
                }
                if (a.Grow > 0) a.Grow--;
                em.SetComponentData(e, a);
                guards.Add(e);
            }
            // A couple at one post: a pup every so many days, while the keeper has room for one.
            foreach (Entity mother in guards)
            {
                WildAnimal m = em.GetComponentData<WildAnimal>(mother);
                if (!m.Female || m.Grow > 0 || day - m.PupDay < FaunaRules.GuardPupDays) continue;
                bool father = false;
                foreach (Entity other in guards)
                {
                    WildAnimal f = em.GetComponentData<WildAnimal>(other);
                    if (other != mother && !f.Female && f.Grow == 0 && math.distance(f.Den.xz, m.Den.xz) <= FaunaRules.GuardSamePost) father = true;
                }
                if (!father || Count(em, m.KeeperId) >= FaunaRules.GuardsPerKeeper) continue;
                m.PupDay = day;
                em.SetComponentData(mother, m);
                Entity pup = em.CreateEntity(typeof(WildAnimal));
                em.SetName(pup, "Wolf");
                em.SetComponentData(pup, new WildAnimal
                {
                    Kind = WildAnimalKind.Wolf, State = WildAnimalState.Roam, Tamed = true, KeeperId = m.KeeperId,
                    Position = m.Position, WanderTarget = m.Den, Den = m.Den, HomeRegion = m.HomeRegion, Coat = m.Variant == FaunaVariant.Snow ? WildCoats.SnowWolf : m.Coat,
                    Health = FaunaRules.WolfHealth, MaxHealth = FaunaRules.WolfHealth, Grow = (byte)FaunaRules.GuardPupGrowDays,
                    Female = Random.CreateFromIndex((uint)(day * 7919 + mother.Index)).NextBool(), PupDay = day, FedDay = day,
                });
                ColonyLog.Post(em, "Nasceu um filhote de lobo de guarda.", MessageKind.Villager, (int3)math.floor(m.Position));
            }
        }
    }
}
