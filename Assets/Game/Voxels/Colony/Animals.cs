using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>The herd's kinds. Saved as its number: new kinds at the end. The goat waits for H4-3
    /// (<see cref="HerdRules.GoatEnabled"/>).</summary>
    public enum AnimalKind : byte { Hen, Sheep, Cattle, Goat }

    /// <summary>What a pen does with animals over its cap (the shepherd's choice; selling is the default).</summary>
    public enum SurplusPolicy : byte { Sell, Slaughter, Release }

    /// <summary>A fenced pen: a coop for hens, a pasture for sheep or cattle. Feed is the grain in its trough.</summary>
    public struct Pen : IComponentData
    {
        public int3 Min;
        public int2 Size;
        public AnimalKind Kind;
        public int Feed;
        public SurplusPolicy Policy;
        /// <summary>An outbreak: no eggs, wool nor young until it is over.</summary>
        public bool Sick;
        /// <summary>Why it fell sick (PenCause): short of feed, over its cap, or caught from a pen near it.</summary>
        public byte Cause;
        /// <summary>The day it fell sick.</summary>
        public int SickSince;
        /// <summary>The day a keeper treated it with tea (it is well the next morning); 0: not treated.</summary>
        public int TreatedDay;
        /// <summary>Mornings in a row it has been fed and within its cap while sick.</summary>
        public byte WellMornings;
        /// <summary>A coop with the brood on: half the eggs are kept to brood, and the hens have chicks.</summary>
        public bool Brood;
        /// <summary>Males the surplus keeps (0: one for every six females).</summary>
        public byte KeepMales;
        /// <summary>Grass cells left this morning, after the grazing.</summary>
        public short Grass;
        /// <summary>Grain the herd asked of the trough this morning (eaten or not); -1 before its first morning.</summary>
        public short GrainNeed;
        /// <summary>The player asked to move the herd to the next pen (the shepherd sees to it).</summary>
        public bool MoveOrder;
        /// <summary>Why the order to move the herd to the next pen is stuck (Rotation), 0: not stuck.</summary>
        public byte MoveBlocked;

        /// <summary>The most animals it keeps (young count half).</summary>
        public int Cap => math.max(1, Size.x * Size.y / HerdRules.CellsPerHead(Kind));

        public bool Contains(int3 cell) => cell.x >= Min.x && cell.x < Min.x + Size.x && cell.z >= Min.z && cell.z < Min.z + Size.y;
        public bool Contains(float3 at) => at.x >= Min.x && at.x <= Min.x + Size.x && at.z >= Min.z && at.z <= Min.z + Size.y;
        public float3 Centre => new float3(Min.x + Size.x * 0.5f, Min.y, Min.z + Size.y * 0.5f);
        public bool IsSick => Sick;

        /// <summary>Days it has been sick, today included as the first.</summary>
        public int DaysSick(int day) => Sick ? day - SickSince + 1 : 0;
    }

    /// <summary>Why a pen fell sick.</summary>
    public static class PenCause
    {
        public const byte Hunger = 0, Crowding = 1, Contagion = 2;

        public static string Name(byte cause) => cause == Crowding ? "aperto" : cause == Contagion ? "contágio" : "fome";
    }

    /// <summary>A farm animal: a light body that wanders inside its pen (simpler than a villager's).</summary>
    public struct Animal : IComponentData
    {
        public AnimalKind Kind;
        public Entity Pen;
        public float3 Position;
        public float3 Target;
        public float Heading;
        public float Wait;
        /// <summary>Fed today (pasture or a ration from the trough this morning).</summary>
        public bool Fed;
        /// <summary>Wool grown since the last shearing (sheep), 0..1.</summary>
        public float Wool;
        /// <summary>Villager.Id of who last tended it (fed its pen, sheared it); 0: nobody yet.</summary>
        public int KeeperId;
        /// <summary>How friendly it is with that keeper, 0..1: it grows as they tend it and fades
        /// a little each day. A friendly hen now and then lays a second egg; a friendly sheep
        /// grows its wool faster; at 0.8 it gets a name.</summary>
        public float Friendship;
        /// <summary>EXTRA-1 A: female (eggs, milk, young) or male.</summary>
        public bool Female;
        /// <summary>Days until it is grown (0: grown). A young one gives nothing.</summary>
        public byte Grow;
        /// <summary>The day it was born (0: came from elsewhere); the surplus takes the newest first.</summary>
        public int Born;
        /// <summary>A grown female's days toward her next young.</summary>
        public byte Breed;
        /// <summary>Its name (HerdNames), 0: none. A named animal never goes by the pen's policy.</summary>
        public byte Name;
        /// <summary>A grown ox's use (EXTRA-1 C).</summary>
        public OxUse Use;
        /// <summary>Cattle's wounds: health left (a grown ox fights back); 0 for the others.</summary>
        public float Health;
        /// <summary>A cow with milk waiting for the shepherd.</summary>
        public bool Milk;
        /// <summary>An ox with the plough on.</summary>
        public bool Plough;
        /// <summary>The farmer an ox at the plough walks beside (not saved: at night it is home).</summary>
        public Entity Yoke;
        /// <summary>H4-6: levado por Yoke ao poste de oferenda (TieOrder); sem quem o leve, volta ao cercado.</summary>
        public bool Offered;
        /// <summary>Walking to another pen through the gate <see cref="Via"/> (rotation).</summary>
        public bool Herding;
        public float3 Via;
        /// <summary>What it ate this morning: 0 nothing, 1 pasture, 2 grain.</summary>
        public byte Ate;
        /// <summary>A pelagem, para a vida toda (HerdRules.CattleCoats; 0 nos outros bichos).</summary>
        public byte Coat;

        public bool Adult => Grow == 0;
        public bool IsOx => Kind == AnimalKind.Cattle && !Female && Grow == 0;

        /// <summary>Tended by a villager: a new keeper starts with half of what the last one had.</summary>
        public void Tend(int keeperId, float gain)
        {
            if (KeeperId != keeperId)
            {
                KeeperId = keeperId;
                Friendship *= 0.5f;
            }
            Friendship = math.min(1f, Friendship + gain);
        }
    }

    /// <summary>Pens and their animals: wandering inside, grazing the grass of the pen and, failing
    /// that, a ration of grain each morning; an egg a day from each fed hen, milk from each fed cow;
    /// young only from a couple (EXTRA-1). Nobody starves: unfed animals only stop giving. A pen short
    /// of feed or over its cap falls sick; it passes to pens near it, and from its fourth day
    /// untreated it loses an animal a day, until a keeper brings tea or it has been fed and within
    /// its cap two mornings running.</summary>
    public static class Pens
    {
        public const float Speed = 1.2f;
        /// <summary>Puxado pela corda acompanha o passo de quem o leva (o aldeão anda a 3).</summary>
        public const float LedSpeed = 4.5f;
        /// <summary>The shortest and the longest side of a pen.</summary>
        public const int SmallestSide = 2, LongestSide = 16;

        /// <summary>A keeper has treated the pen with tea, beside it: well the next morning.</summary>
        public static void Treated(EntityManager em, Entity pen, int day)
        {
            if (!em.Exists(pen) || !em.HasComponent<Pen>(pen)) return;
            Pen p = em.GetComponentData<Pen>(pen);
            if (!p.Sick) return;
            p.TreatedDay = day;
            em.SetComponentData(pen, p);
        }

        /// <summary>H4-2: o tônico de febre cura o cercado de uma vez, na hora.</summary>
        public static void CuredNow(EntityManager em, Entity pen)
        {
            if (!em.Exists(pen) || !em.HasComponent<Pen>(pen)) return;
            Pen p = em.GetComponentData<Pen>(pen);
            if (!p.Sick) return;
            Heal(ref p);
            em.SetComponentData(pen, p);
        }

        static void Heal(ref Pen p)
        {
            p.Sick = false;
            p.Cause = PenCause.Hunger;
            p.TreatedDay = 0;
            p.WellMornings = 0;
        }

        /// <summary>A herders' town the village knows, that gives the first cattle.</summary>
        static bool KnowsHerders(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(Town));
            using var towns = q.ToComponentDataArray<Town>(Allocator.Temp);
            // A town keeps no kind of its own: the herders are the ones that make their goods.
            TownKinds.Goods herders = TownKinds.GoodsOf(TownKind.Herders);
            foreach (Town t in towns)
                if (t.Known && t.Produces1 == herders.P1 && t.Produces2 == herders.P2) return true;
            return false;
        }

        /// <summary>Um cercado novo deste bicho já começa com um casal? (O primeiro de cada um; o do gado, só com uma
        /// vila de pastores conhecida.) A tela diz antes de marcar.</summary>
        public static bool StartsWithCouple(EntityManager em, AnimalKind kind)
        {
            using (var q = em.CreateEntityQuery(typeof(Pen)))
            using (var pens = q.ToComponentDataArray<Pen>(Allocator.Temp))
                foreach (Pen other in pens) if (other.Kind == kind) return false;
            return kind != AnimalKind.Cattle || KnowsHerders(em);
        }

        /// <summary>Open a pen. The first of each kind: a neighbour gives a couple to start with
        /// (cattle only from a herders' town the village knows; otherwise they are bought).</summary>
        public static Entity Found(EntityManager em, int3 min, int2 size, AnimalKind kind)
        {
            bool first = true;
            using (var q = em.CreateEntityQuery(typeof(Pen)))
            using (var pens = q.ToComponentDataArray<Pen>(Allocator.Temp))
                foreach (Pen other in pens) if (other.Kind == kind) first = false;
            Entity pen = Create(em, min, size, kind);
            if (!first) return pen;
            if (kind == AnimalKind.Cattle && !KnowsHerders(em))
            {
                // Hook: buying live animals from the trader (Herd.Buy) is not in the game yet.
                ColonyLog.Post(em, "Pasto de gado pronto e vazio: o primeiro casal só vem de uma vila de pastores já conhecida quando o pasto é feito.", MessageKind.Villager, min);
                return pen;
            }
            // O casal sai sorteado pelo lugar e pela hora: cada pasto de gado começa com as suas pelagens.
            uint luck = math.hash(new int4(min, (int)(em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds * 10.0))) | 1u;
            Add(em, pen, kind, kind == AnimalKind.Cattle ? luck : 11u, female: true);
            Add(em, pen, kind, kind == AnimalKind.Cattle ? luck ^ 0x5BD1E995u : 29u, female: false);
            ColonyLog.Post(em, kind switch
            {
                AnimalKind.Hen => "Galinheiro pronto: um vizinho deu um galo e uma galinha para começar.",
                AnimalKind.Cattle => "Pasto de gado pronto: os pastores deram um boi e uma vaca para começar.",
                _ => "Pasto pronto: um vizinho deu um carneiro e uma ovelha para começar.",
            }, MessageKind.Villager, min);
            return pen;
        }

        /// <summary>Close a pen: its animals go off into the wild, and its bare ground is grass again.</summary>
        public static void Remove(EntityManager em, Entity pen)
        {
            using (var q = em.CreateEntityQuery(typeof(Animal)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity a in all)
                {
                    Animal animal = em.GetComponentData<Animal>(a);
                    if (animal.Pen != pen) continue;
                    if (animal.Plough) Ploughing.Release(em, a);
                    em.DestroyEntity(a);
                }
            Pasture.Restore(em, pen);
            em.DestroyEntity(pen);
        }

        public static string KindName(AnimalKind kind) => kind switch
        {
            AnimalKind.Hen => "Coop",
            AnimalKind.Cattle => "Cattle pasture",
            AnimalKind.Goat => "Goat pasture",
            _ => "Pasture",
        };

        public static Entity Create(EntityManager em, int3 min, int2 size, AnimalKind kind)
        {
            Entity e = em.CreateEntity(typeof(Pen));
            em.SetName(e, KindName(kind));
            em.SetComponentData(e, new Pen { Min = min, Size = size, Kind = kind, GrainNeed = -1 });
            em.AddBuffer<ShornCell>(e);
            return e;
        }

        /// <summary>An animal in a pen: grown and female unless said otherwise.</summary>
        public static Entity Add(EntityManager em, Entity pen, AnimalKind kind, uint seed, bool female = true, byte grow = 0, int born = 0)
        {
            Pen p = em.GetComponentData<Pen>(pen);
            var random = Random.CreateFromIndex(seed);
            float3 at = new float3(p.Min.x + random.NextFloat(0.3f, p.Size.x - 0.3f), p.Min.y, p.Min.z + random.NextFloat(0.3f, p.Size.y - 0.3f));
            Entity a = em.CreateEntity(typeof(Animal));
            em.SetName(a, kind.ToString());
            var animal = new Animal
            {
                Kind = kind, Pen = pen, Position = at, Target = at, Heading = random.NextFloat(0f, 6.28f),
                Female = female, Grow = grow, Born = born,
            };
            if (kind == AnimalKind.Cattle)
            {
                animal.Health = HerdRules.OxHealth;
                animal.Coat = FounderCoat(seed);
            }
            em.SetComponentData(a, animal);
            return a;
        }

        public static int Count(EntityManager em, Entity pen)
        {
            int n = 0;
            using var q = em.CreateEntityQuery(typeof(Animal));
            using var all = q.ToComponentDataArray<Animal>(Allocator.Temp);
            foreach (Animal a in all) if (a.Pen == pen) n++;
            return n;
        }

        /// <summary>A newborn's sex: half and half, from the day, the pen and the birth.</summary>
        public static bool NewbornFemale(int day, Entity pen, int birth) =>
            Random.CreateFromIndex((uint)(day * 7919 + pen.Index * 104729 + birth * 31 + 1)).NextBool();

        /// <summary>A pelagem de quem não nasceu na vila: sorteada, as três com a mesma chance.</summary>
        public static byte FounderCoat(uint seed) =>
            (byte)Random.CreateFromIndex(math.hash(new uint2(seed, 0xC0A7u))).NextInt(HerdRules.CattleCoats);

        /// <summary>A pelagem do bezerro: a da mãe ou a do pai, metade de chance para cada uma.</summary>
        public static byte NewbornCoat(byte mother, byte father, int day, Entity pen, int birth) =>
            Random.CreateFromIndex(math.hash(new int4(day, pen.Index, birth, 0x3A11))).NextBool() ? mother : father;

        /// <summary>Walk each animal toward a spot of its pen; pick a new one after a pause. An ox at
        /// the plough walks beside its farmer; a herd being moved goes through the gate first; one
        /// out of its pen walks back in.</summary>
        public static void Wander(EntityManager em, float dt, ref Random random)
        {
            using var q = em.CreateEntityQuery(typeof(Animal));
            using var animals = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in animals)
            {
                Animal a = em.GetComponentData<Animal>(e);
                if (!em.Exists(a.Pen)) { em.DestroyEntity(e); continue; }
                Pen p = em.GetComponentData<Pen>(a.Pen);
                bool loose = false;
                if (a.Offered && !Dragon.StillLeading(em, a.Yoke, e)) { a.Offered = false; a.Yoke = Entity.Null; }
                if (a.Yoke != Entity.Null)
                {
                    if (em.Exists(a.Yoke) && em.HasComponent<VillagerBody>(a.Yoke))
                    {
                        // Beside the farmer, a step behind.
                        VillagerBody body = em.GetComponentData<VillagerBody>(a.Yoke);
                        a.Target = body.Position + new float3(-1.2f, 0f, 0f);
                        a.Wait = 0f;
                        loose = true;
                    }
                    else a.Yoke = Entity.Null;
                }
                else if (a.Herding)
                {
                    loose = true;
                    if (math.distancesq(a.Position.xz, a.Via.xz) < 0.09f) a.Via = p.Centre;
                    a.Target = a.Via;
                    if (p.Contains(a.Position) && math.distancesq(a.Via.xz, p.Centre.xz) < 0.01f) a.Herding = false;
                }
                else if (!p.Contains(a.Position))
                {
                    loose = true; // back from the plough: home first
                    a.Target = p.Centre;
                }
                float3 d = a.Target - a.Position;
                d.y = 0f;
                float dist = math.length(d);
                if (dist < 0.05f)
                {
                    a.Wait -= dt;
                    if (a.Wait <= 0f && !loose)
                    {
                        a.Target = new float3(p.Min.x + random.NextFloat(0.3f, p.Size.x - 0.3f), p.Min.y, p.Min.z + random.NextFloat(0.3f, p.Size.y - 0.3f));
                        a.Wait = random.NextFloat(1.5f, 6f);
                    }
                }
                else
                {
                    float step = math.min(dist, (a.Offered ? LedSpeed : Speed * (loose ? 2f : 1f)) * dt);
                    a.Position += d / dist * step;
                    a.Heading = math.atan2(d.x, d.z);
                }
                if (loose)
                {
                    if (a.Yoke != Entity.Null && em.Exists(a.Yoke)) a.Position.y = em.GetComponentData<VillagerBody>(a.Yoke).Position.y;
                }
                else
                {
                    // Inside the fence, whatever happens.
                    a.Position.x = math.clamp(a.Position.x, p.Min.x + 0.2f, p.Min.x + p.Size.x - 0.2f);
                    a.Position.z = math.clamp(a.Position.z, p.Min.z + 0.2f, p.Min.z + p.Size.y - 0.2f);
                    a.Position.y = p.Min.y;
                }
                em.SetComponentData(e, a);
            }
        }

        /// <summary>The morning round: grass grows back; each grown grazer eats the pasture of the
        /// pen or, failing that, a ration from the trough; fed hens lay an egg, fed sheep grow wool,
        /// fed cows have milk; each fed female with a male to cover her has young every few days,
        /// while there is room; the young grow.</summary>
        public static void Morning(EntityManager em, int day)
        {
            using var pq = em.CreateEntityQuery(typeof(Pen));
            using var pens = pq.ToEntityArray(Allocator.Temp);
            using var aq = em.CreateEntityQuery(typeof(Animal));
            var grass = new NativeList<int3>(64, Allocator.Temp);
            var herd = new List<Entity>();
            var sires = new List<byte>(); // as pelagens dos machos que cobrem hoje
            foreach (Entity pen in pens)
            {
                Pen p = em.GetComponentData<Pen>(pen);
                bool sick = p.Sick;
                Pasture.Regrow(em, pen, day);
                Pasture.Grass(em, pen, p, grass);
                herd.Clear();
                using (var animals = aq.ToEntityArray(Allocator.Temp))
                    foreach (Entity e in animals)
                        if (em.GetComponentData<Animal>(e).Pen == pen) herd.Add(e);

                int adults = 0, fedAdults = 0, grainNeed = 0, males = 0;
                float load = 0f;
                bool cock = false;
                sires.Clear();
                // Eating: the pasture first, then the trough.
                foreach (Entity e in herd)
                {
                    Animal a = em.GetComponentData<Animal>(e);
                    a.Friendship = math.max(0f, a.Friendship - HerdRules.FriendshipFade);
                    if (a.Friendship >= HerdRules.NameFriendship && a.Name == 0 && a.KeeperId != 0)
                    {
                        a.Name = HerdNames.Pick((uint)(e.Index * 131 + day));
                        ColonyLog.Post(em, $"Um animal do cercado ganhou nome: {HerdNames.Of(a.Name)}.", MessageKind.Villager, p.Min);
                    }
                    if (!a.Adult)
                    {
                        // The young give nothing and grow, whatever the trough holds.
                        a.Grow--;
                        a.Fed = true;
                        a.Ate = 0;
                        load += a.Grow == 0 ? 1f : HerdRules.YoungLoad;
                        em.SetComponentData(e, a);
                        continue;
                    }
                    adults++;
                    load += 1f;
                    int graze = HerdRules.GrazeCells(a.Kind);
                    int ration = HerdRules.GrainPerDay(a.Kind);
                    a.Ate = 0;
                    if (graze > 0 && grass.Length >= graze)
                    {
                        for (int g = 0; g < graze; g++)
                        {
                            Pasture.Graze(em, pen, grass[grass.Length - 1], day);
                            grass.RemoveAt(grass.Length - 1);
                        }
                        a.Ate = 1;
                    }
                    else
                    {
                        grainNeed += ration;
                        if (p.Feed >= ration) { p.Feed -= ration; a.Ate = 2; }
                    }
                    a.Fed = a.Ate != 0;
                    if (a.Fed) fedAdults++;
                    if (a.Fed && !a.Female) { males++; sires.Add(a.Coat); if (a.Kind == AnimalKind.Hen) cock = true; }
                    a.Milk = false;
                    em.SetComponentData(e, a);
                }
                p.Grass = (short)math.min(short.MaxValue, grass.Length);
                p.GrainNeed = (short)math.min(short.MaxValue, grainNeed);
                // Giving: eggs, wool, milk; and young, from a couple.
                int covered = males * HerdRules.FemalesPerMale, births = 0;
                bool breeds = !sick && (p.Kind != AnimalKind.Hen || p.Brood);
                foreach (Entity e in herd)
                {
                    Animal a = em.GetComponentData<Animal>(e);
                    if (!a.Adult || !a.Fed || sick) continue;
                    if (a.Kind == AnimalKind.Hen && a.Female)
                    {
                        // A friendly hen now and then lays a second egg; with the brood on (and a
                        // cock) one egg in two is kept to brood.
                        bool second = (math.hash(new int2(day, e.Index)) & 0xFF) / 255f < a.Friendship * 0.5f;
                        int eggs = second ? 2 : 1;
                        if (p.Brood && cock && (day + e.Index) % HerdRules.BroodShare == 0) eggs--;
                        if (eggs > 0) StockpileOps.Drop(em, Item.Egg, eggs, (int3)math.floor(a.Position));
                    }
                    else if (a.Kind == AnimalKind.Sheep)
                        a.Wool = math.min(1f, a.Wool + 0.34f * (1f + 0.5f * a.Friendship));
                    else if (a.Kind == AnimalKind.Cattle && a.Female)
                        a.Milk = true;
                    if (a.Female && breeds && covered > 0)
                    {
                        covered--;
                        a.Breed = (byte)math.min(255, a.Breed + 1);
                        if (a.Breed >= HerdRules.DaysPerYoung(a.Kind) && load + HerdRules.YoungLoad <= p.Cap)
                        {
                            a.Breed = 0;
                            load += HerdRules.YoungLoad;
                            Entity young = Add(em, pen, p.Kind, (uint)(day * 977 + pen.Index * 13 + births), NewbornFemale(day, pen, births),
                                (byte)HerdRules.DaysToGrow(p.Kind), day);
                            if (p.Kind == AnimalKind.Cattle)
                            {
                                // O pai é o macho da vez: um cobre até seis fêmeas, na ordem delas.
                                Animal calf = em.GetComponentData<Animal>(young);
                                byte sire = sires[(males * HerdRules.FemalesPerMale - covered - 1) / HerdRules.FemalesPerMale];
                                calf.Coat = NewbornCoat(a.Coat, sire, day, pen, births);
                                em.SetComponentData(young, calf);
                            }
                            births++;
                        }
                    }
                    em.SetComponentData(e, a);
                }

                int count = herd.Count;
                bool stressed = fedAdults < adults || load > p.Cap;
                if (sick)
                {
                    if (p.TreatedDay > 0 && day > p.TreatedDay) Heal(ref p); // treated yesterday: well today
                    else
                    {
                        p.WellMornings = (byte)(stressed ? 0 : math.min(255, p.WellMornings + 1));
                        if (p.WellMornings >= IllnessRules.PenWellMornings) Heal(ref p);
                        else if (p.TreatedDay == 0)
                        {
                            int days = p.DaysSick(day);
                            if (days == IllnessRules.PenWarnAfterDays + 1)
                                Alerts.Warn(em, $"Um cercado está doente há {IllnessRules.PenWarnAfterDays} dias ({PenCause.Name(p.Cause)}). Sem chá, começa a perder animais.", p.Min);
                            if (days > IllnessRules.PenDaysBeforeLosses && count > 0 && LoseOne(em, pen))
                            {
                                count--;
                                ColonyLog.Post(em, p.Kind switch
                                {
                                    AnimalKind.Hen => "Uma galinha morreu da doença do cercado.",
                                    AnimalKind.Cattle => "Uma cabeça de gado morreu da doença do cercado.",
                                    _ => "Uma ovelha morreu da doença do cercado.",
                                }, MessageKind.Danger, p.Min);
                            }
                        }
                    }
                }
                else if (count >= 2 && stressed && (fedAdults == 0 || math.hash(new int4(p.Min, day)) % 4 == 0))
                {
                    FallSick(ref p, day, load > p.Cap ? PenCause.Crowding : PenCause.Hunger);
                    ColonyLog.Post(em, "Os animais adoeceram num cercado. Garanta espaço e ração; o curandeiro ou o pastor trata com chá.", MessageKind.Danger, p.Min);
                }
                em.SetComponentData(pen, p);
            }
            grass.Dispose();
            Spread(em, pens, day);
        }

        static void FallSick(ref Pen p, int day, byte cause)
        {
            p.Sick = true;
            p.Cause = cause;
            p.SickSince = day;
            p.TreatedDay = 0;
            p.WellMornings = 0;
        }

        /// <summary>One animal of the pen dies (a named one is mourned by its keeper).</summary>
        static bool LoseOne(EntityManager em, Entity pen)
        {
            using var q = em.CreateEntityQuery(typeof(Animal));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity a in all)
            {
                Animal animal = em.GetComponentData<Animal>(a);
                if (animal.Pen != pen) continue;
                HerdNames.Gone(em, animal.KeeperId, animal.Name, killed: true);
                if (animal.Plough) Ploughing.Release(em, a);
                em.DestroyEntity(a);
                return true;
            }
            return false;
        }

        /// <summary>Blocks between two pens' fences (0: touching).</summary>
        public static int Gap(in Pen a, in Pen b)
        {
            int dx = math.max(0, math.max(b.Min.x - (a.Min.x + a.Size.x), a.Min.x - (b.Min.x + b.Size.x)));
            int dz = math.max(0, math.max(b.Min.z - (a.Min.z + a.Size.y), a.Min.z - (b.Min.z + b.Size.y)));
            return math.max(dx, dz);
        }

        /// <summary>Each pen sick since before today may pass it to a well one near it (of two animals or more).</summary>
        static void Spread(EntityManager em, NativeArray<Entity> pens, int day)
        {
            foreach (Entity from in pens)
            {
                if (!em.Exists(from)) continue;
                Pen source = em.GetComponentData<Pen>(from);
                if (!source.Sick || source.SickSince >= day) continue;
                foreach (Entity to in pens)
                {
                    if (to == from || !em.Exists(to)) continue;
                    Pen target = em.GetComponentData<Pen>(to);
                    if (target.Sick || Gap(source, target) > IllnessRules.PenSpreadReach || Count(em, to) < 2) continue;
                    if ((math.hash(new int4(target.Min.xz, from.Index, day)) & 0xFFFF) / 65535f >= IllnessRules.PenSpreadChance) continue;
                    FallSick(ref target, day, PenCause.Contagion);
                    em.SetComponentData(to, target);
                    ColonyLog.Post(em, "A doença passou para um cercado vizinho.", MessageKind.Danger, target.Min);
                }
            }
        }
    }

    public static class Surplus
    {
        /// <summary>Coins a trader pays for an animal.</summary>
        public static int Price(AnimalKind kind) => HerdRules.SellPrice(kind);

        /// <summary>Animals over a pen's cap (young count half), or over the settlement's
        /// <see cref="HerdRules.MostPerSettlement"/>, go by the pen's policy: sold to a trader who is
        /// in the village (the default: otherwise they wait for one), slaughtered for meat (and wool,
        /// hides), or let go. The males past those the pen keeps go first, then the newest females;
        /// a named animal never goes. Returns how many went.</summary>
        public static int Settle(EntityManager em)
        {
            int gone = 0;
            bool trader;
            using (var tq = em.CreateEntityQuery(typeof(TraderVisit))) trader = !tq.IsEmpty;
            using var pq = em.CreateEntityQuery(typeof(Pen));
            using var pens = pq.ToEntityArray(Allocator.Temp);
            using var aq = em.CreateEntityQuery(typeof(Animal));
            // Heads in each settlement, for its cap.
            var heads = new Dictionary<Entity, int>();
            var homeOf = new Dictionary<Entity, Entity>();
            foreach (Entity pen in pens)
            {
                Entity home = Settlements.Of(em, em.GetComponentData<Pen>(pen).Centre);
                homeOf[pen] = home;
                heads.TryGetValue(home, out int n);
                heads[home] = n + Pens.Count(em, pen);
            }
            var herd = new List<Entity>();
            foreach (Entity pen in pens)
            {
                Pen p = em.GetComponentData<Pen>(pen);
                Entity home = homeOf[pen];
                if (p.Policy == SurplusPolicy.Sell && !trader) continue;
                herd.Clear();
                using (var animals = aq.ToEntityArray(Allocator.Temp))
                    foreach (Entity e in animals) if (em.GetComponentData<Animal>(e).Pen == pen) herd.Add(e);
                HerdCount count = HerdCount.Of(em, pen);
                float load = count.Load;
                int keep = HerdCount.KeepMales(p, count.Females);
                while (load > p.Cap || heads[home] > HerdRules.MostPerSettlement)
                {
                    Entity next = NextToGo(em, herd, keep);
                    if (next == Entity.Null) break;
                    Animal a = em.GetComponentData<Animal>(next);
                    load -= a.Adult ? 1f : HerdRules.YoungLoad;
                    heads[home]--;
                    herd.Remove(next);
                    var at = (int3)math.floor(a.Position);
                    switch (p.Policy)
                    {
                        case SurplusPolicy.Sell:
                            Entity colony = Colony.Ensure(em);
                            Treasury t = em.GetComponentData<Treasury>(colony);
                            t.Coins += Price(a.Kind);
                            em.SetComponentData(colony, t);
                            break;
                        case SurplusPolicy.Slaughter:
                            int2 gives = HerdRules.Slaughter(a.Kind);
                            StockpileOps.Drop(em, Item.Meat, gives.x, at);
                            if (gives.y > 0) StockpileOps.Drop(em, Item.Hide, gives.y, at);
                            if (a.Wool >= 0.5f) StockpileOps.Drop(em, Item.Wool, 1, at);
                            break;
                    }
                    if (a.Plough) Ploughing.Release(em, next);
                    em.DestroyEntity(next);
                    gone++;
                }
            }
            if (gone > 0)
                ColonyLog.Post(em, $"O cercado estava cheio demais e ficou com {gone} {(gone == 1 ? "animal" : "animais")} a menos.", MessageKind.Work);
            return gone;
        }

        /// <summary>Who leaves first: a male past the oldest <paramref name="keep"/> grown males (the
        /// newest first), then the newest female; never a named one nor an ox at work.</summary>
        static Entity NextToGo(EntityManager em, List<Entity> herd, int keep)
        {
            // The males kept: the oldest grown ones.
            var kept = new List<Entity>();
            var grown = new List<Entity>();
            foreach (Entity e in herd)
            {
                Animal a = em.GetComponentData<Animal>(e);
                if (!a.Female && a.Adult) grown.Add(e);
            }
            grown.Sort((x, y) => em.GetComponentData<Animal>(x).Born.CompareTo(em.GetComponentData<Animal>(y).Born));
            for (int i = 0; i < grown.Count && kept.Count < keep; i++) kept.Add(grown[i]);
            Entity male = Entity.Null, female = Entity.Null;
            int maleBorn = int.MinValue, femaleBorn = int.MinValue;
            foreach (Entity e in herd)
            {
                Animal a = em.GetComponentData<Animal>(e);
                if (a.Name != 0 || a.Yoke != Entity.Null || kept.Contains(e)) continue;
                if (!a.Female) { if (a.Born > maleBorn || male == Entity.Null) { male = e; maleBorn = a.Born; } }
                else if (a.Born > femaleBorn || female == Entity.Null) { female = e; femaleBorn = a.Born; }
            }
            return male != Entity.Null ? male : female;
        }
    }

    /// <summary>Animals wander every frame; once a day, in the morning, they eat and give.</summary>
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    public partial class AnimalSystem : SystemBase
    {
        int _lastDay = -1;
        float _settle = 30f;
        Random _random = new Random(4242);

        protected override void OnCreate() => RequireForUpdate<WorldTime>();

        protected override void OnUpdate()
        {
            EntityManager em = EntityManager;
            Entity colony = SystemAPI.GetSingletonEntity<WorldTime>();
            float dt = em.HasComponent<ColonyClock>(colony) ? em.GetComponentData<ColonyClock>(colony).DeltaTime(SystemAPI.Time.DeltaTime) : 0f;
            WorldTime time = SystemAPI.GetSingleton<WorldTime>();
            if (dt > 0f)
            {
                Ploughing.ReleaseIdle(em, time.IsNight);
                Pens.Wander(em, dt, ref _random);
            }
            // Every half minute, the surplus (a trader may have come in the meantime).
            _settle -= dt;
            if (_settle <= 0f)
            {
                _settle = 30f;
                Surplus.Settle(em);
            }
            if (time.Hour < WorldTime.NightEnds) return;
            int day = time.Day;
            if (_lastDay < 0) { _lastDay = day; return; }
            if (day == _lastDay) return;
            _lastDay = day;
            Pens.Morning(em, day);
        }
    }
}
