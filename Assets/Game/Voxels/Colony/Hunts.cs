using System.Collections.Generic;
using Hearth.Fighting;
using Hearth.Sheets;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Em que ponto está uma caçada: a caminho, de espreita, na perseguição, comendo.</summary>
    public enum HuntPhase : byte { Travel, Stalk, Chase, Eat }

    /// <summary>A presa caída enquanto a matilha come. Some quando ela acaba, e o que sobrou fica no chão.</summary>
    public struct Carcass : IComponentData
    {
        public WildAnimalKind Kind;
        public byte Variant;
        /// <summary>A pelagem e o sexo, para o desenho.</summary>
        public byte Coat;
        public bool Female;
        public float3 Position;
        public float Heading;
        /// <summary>Quando caiu e até quando comem (relógio das fichas).</summary>
        public double Fell, Until;
        /// <summary>O que sobra quando a matilha acaba.</summary>
        public int Meat, Hides, Pelts;
        public Item HideItem, Pelt;
    }

    /// <summary>As regras da caça que não são de um bicho só (o resto está nas fichas: "caca" e "presa").</summary>
    public static class HuntRules
    {
        /// <summary>A matilha sai para caçar de manhã cedo e no fim da tarde (horas do dia).</summary>
        public const float DawnFrom = 5f, DawnTo = 9.5f, DuskFrom = 15.5f, DuskTo = 20.5f;
        /// <summary>Uma região não perde mais que tantas presas por dia para as caçadas que se veem, e com tantas ou menos
        /// de uma espécie ela não é mais caçada.</summary>
        public const int PerRegionADay = 2, PreyFloor = 2;
        /// <summary>De quanto em quanto tempo se pensa: começar uma caçada, e escolher quem enfrentar (segundos da ficha).</summary>
        public const float LookEvery = 1f, FoesEvery = 0.35f;
        /// <summary>A quanto da presa a matilha deixa de trotar e passa a espreitar; a quanto a perde de vista.</summary>
        public const float StalkFrom = 20f, LostAt = 24f;
        /// <summary>Quem não chega à presa em tantos segundos desiste do caminho.</summary>
        public const float TravelMost = 70f, StalkMost = 25f;
        /// <summary>Uma presa por perto é preferida; ferida, mais ainda; e com a matilha faminta qualquer coelho serve.</summary>
        public const float RabbitWorse = 1.6f, HurtBetter = 0.4f;
        /// <summary>O fôlego acaba: o passo cai para tanto da arrancada.</summary>
        public const float WindedPace = 0.62f;
        /// <summary>Depois de ver a fera, a presa ainda corre tanto tempo.</summary>
        public const float ScaredFor = 2f;
        /// <summary>Uma presa percebe quem espreita de 0,6 a 2,2 vezes a distância da ficha: a mais atenta foge antes do bote.</summary>
        public const float LeastWary = 0.6f, MostWary = 2.2f;
        /// <summary>O orc a tanto da fera que enfrenta um dos seus vai ajudar.</summary>
        public const float OrcsHelp = 7f;
        /// <summary>De quem luta fica do focinho do outro, e a folga em que o golpe ainda pega. Um orc ocupa tanto para a frente.</summary>
        public const float Gap = 0.1f, StrikeSlack = 0.4f, OrcFront = 0.45f;
        /// <summary>Lobo de outra toca a tanto da toca é posto para fora.</summary>
        public const float RivalsNear = 14f;

        /// <summary>Entre a mordida de um e a do outro na mesma presa: ela é ferida, fraqueja e cai, e não some de uma vez.</summary>
        public const float BiteGap = 0.6f;
        /// <summary>Os lugares em volta da presa caída.</summary>
        public const int Seats = 8;
        /// <summary>Quanto mais longe ficam para comer do que para morder: caída, ela ocupa mais chão.</summary>
        public const float SeatGap = 0.2f;

        public static bool HuntingHour(float hour) => (hour >= DawnFrom && hour < DawnTo) || (hour >= DuskFrom && hour < DuskTo);
    }

    /// <summary>
    /// A caça de verdade (BASE-5, 3.14): uma matilha com fome escolhe uma presa, chega de espreita, dispara, cerca, morde e
    /// come ali. A presa que se vê cair é a mesma que a matilha comeria no número na virada do dia, nunca as duas. Sem presa
    /// à vista de ninguém não há corpo, e a conta do dia vale sozinha. Quem anda é o job da fauna; aqui só se decide, e devagar:
    /// uma vez por segundo se começa caçada, três por segundo se escolhe quem enfrentar.
    /// </summary>
    public partial class WildFaunaSystem
    {
        sealed class Hunt
        {
            public int Lair;
            public Entity Prey;
            public WildAnimalKind Kind;
            public byte Variant;
            public HuntPhase Phase;
            public double Since;
            public float3 At, Pace;
            public Entity Carcass;
            /// <summary>Quando outro pode morder; e o lugar de cada um em volta dela, caída.</summary>
            public double NextBite;
            public readonly Dictionary<Entity, float3> Seats = new Dictionary<Entity, float3>();
        }

        struct PackDay { public int Day, Tries; public double Next; public bool Told; }

        readonly List<Hunt> _hunts = new List<Hunt>();
        readonly Dictionary<int, PackDay> _packs = new Dictionary<int, PackDay>();
        readonly Dictionary<int2, int> _taken = new Dictionary<int2, int>();
        readonly Dictionary<Entity, Entity> _foes = new Dictionary<Entity, Entity>();
        /// <summary>Os orcs que uma fera enfrenta agora, e onde ela está (o RaidSystem os para ali).</summary>
        readonly Dictionary<Entity, float4> _held = new Dictionary<Entity, float4>();
        int _takenDay;
        double _nextHunts, _nextFoes;

        /// <summary>As caçadas ligadas (os testes de desempenho medem sem elas).</summary>
        public bool HuntsOn = true;
        /// <summary>As caçadas em curso, para a bancada e os testes.</summary>
        public int HuntCount => _hunts.Count;
        public bool AnyHuntIn(HuntPhase phase)
        {
            foreach (Hunt h in _hunts) if (h.Phase == phase) return true;
            return false;
        }
        public bool HuntOf(int lair, out Entity prey, out HuntPhase phase)
        {
            foreach (Hunt h in _hunts) if (h.Lair == lair) { prey = h.Prey; phase = h.Phase; return true; }
            prey = Entity.Null;
            phase = default;
            return false;
        }

        /// <summary>Onde está a presa da primeira caçada em curso (a câmera da bancada).</summary>
        public bool HuntSpot(out float3 at)
        {
            at = _hunts.Count > 0 ? _hunts[0].At : default;
            return _hunts.Count > 0;
        }

        /// <summary>Manda uma matilha caçar esta presa agora, sem olhar hora, fome nem distância (a bancada).</summary>
        public bool Send(int lair, Entity prey)
        {
            if (!EntityManager.HasComponent<WildAnimal>(prey)) return false;
            _hunts.RemoveAll(h => h.Lair == lair);
            _hunts.Add(NewHunt(lair, prey, EntityManager.GetComponentData<WildAnimal>(prey), CombatClock.Now(EntityManager)));
            return true;
        }

        static Hunt NewHunt(int lair, Entity prey, in WildAnimal p, double now) => new Hunt { Lair = lair, Prey = prey, Kind = p.Kind, Variant = p.Variant, Since = now, At = p.Position };

        static int Find(NativeArray<Entity> entities, Entity e)
        {
            for (int i = 0; i < entities.Length; i++) if (entities[i] == e) return i;
            return -1;
        }

        static bool OfPack(in WildAnimal a, int lair) => a.Kind == WildAnimalKind.Wolf && !a.Tamed && a.Health > 0f && a.Lair == lair;

        /// <summary>Antes do passo: começa, conduz e encerra as caçadas. O relógio é o das fichas.</summary>
        void ThinkHunts(EntityManager em, Entity colony, NativeArray<Entity> entities, NativeArray<WildAnimal> animals, in WorldTime time, double now, float dt)
        {
            if (!HuntsOn) { _hunts.Clear(); return; }
            if (now >= _nextHunts || _nextHunts > now + 10.0)
            {
                _nextHunts = now + HuntRules.LookEvery;
                if (HuntRules.HuntingHour(time.Hour)) StartHunts(em, colony, entities, animals, time.Day, now);
            }
            for (int i = _hunts.Count - 1; i >= 0; i--)
                if (!Lead(em, colony, _hunts[i], entities, animals, now, dt, time.Day)) _hunts.RemoveAt(i);
        }

        void StartHunts(EntityManager em, Entity colony, NativeArray<Entity> entities, NativeArray<WildAnimal> animals, int day, double now)
        {
            if (!em.HasBuffer<PredatorLair>(colony)) return;
            if (_takenDay != day) { _takenDay = day; _taken.Clear(); }
            int n = em.GetBuffer<PredatorLair>(colony).Length;
            for (int i = 0; i < n; i++)
            {
                PredatorLair lair = em.GetBuffer<PredatorLair>(colony)[i];
                // Uma refeição por dia: a mesma que a virada do dia tiraria do número.
                if (lair.Kind != WildAnimalKind.Wolf || lair.Count <= 0 || lair.AteStock || lair.Raiding || HuntOf(lair.Id, out _, out _)) continue;
                HuntBlob rules = Beasts.Of(WildAnimalKind.Wolf, lair.Variant).Hunt;
                _packs.TryGetValue(lair.Id, out PackDay today);
                if (today.Day != day) today = new PackDay { Day = day };
                if (rules.Reach <= 0f || today.Tries >= rules.Tries || now < today.Next) continue;
                int prey = PickPrey(em, colony, lair, rules, entities, animals);
                if (prey < 0) continue;
                today.Tries++;
                _packs[lair.Id] = today;
                _hunts.Add(NewHunt(lair.Id, entities[prey], animals[prey], now));
                lair.Hunting = true;
                lair.Quarry = animals[prey].Position;
                Lairs.Set(em, colony, lair);
            }
        }

        /// <summary>A presa que vale a pena: perto da toca, longe de gente, de uma região que ainda tem de sobra.</summary>
        int PickPrey(EntityManager em, Entity colony, in PredatorLair lair, in HuntBlob rules, NativeArray<Entity> entities, NativeArray<WildAnimal> animals)
        {
            ref CombatBlob db = ref CombatSheets.Blob.Value;
            byte side = Beasts.Of(WildAnimalKind.Wolf, lair.Variant).Side;
            int best = -1;
            float bestScore = float.MaxValue;
            NativeArray<VillagerBody> people = default;
            for (int i = 0; i < animals.Length; i++)
            {
                WildAnimal a = animals[i];
                if (!a.Prey || a.Tamed || a.Taming || a.OfTheForest || a.Health <= 0f || db.Answer(side, Beasts.Of(a).Side) != SideAnswer.Hunts) continue;
                float d = math.distance(a.Position.xz, lair.Centre.xz);
                if (d > rules.Reach) continue;
                float score = d * (a.Kind == WildAnimalKind.Rabbit && !lair.Hungry ? HuntRules.RabbitWorse : 1f) * (a.Health < a.MaxHealth ? HuntRules.HurtBetter : 1f);
                if (score >= bestScore) continue;
                bool deer = a.Kind == WildAnimalKind.Deer;
                if (Fauna.Get(em, colony, a.HomeRegion).Total(deer) <= HuntRules.PreyFloor) continue;
                if (_taken.TryGetValue(a.HomeRegion, out int gone) && gone >= HuntRules.PerRegionADay) continue;
                if (!people.IsCreated)
                {
                    using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Villager>(), ComponentType.ReadOnly<VillagerBody>(), ComponentType.Exclude<Away>(), ComponentType.Exclude<Travelling>());
                    people = q.ToComponentDataArray<VillagerBody>(Allocator.Temp);
                }
                bool near = false;
                for (int k = 0; k < people.Length && !near; k++) near = math.distancesq(people[k].Position, a.Position) < rules.KeepsFrom * rules.KeepsFrom;
                if (near) continue;
                best = i;
                bestScore = score;
            }
            if (people.IsCreated) people.Dispose();
            return best;
        }

        /// <summary>Um passo de uma caçada: em que ponto está. Falso quando acabou.</summary>
        bool Lead(EntityManager em, Entity colony, Hunt h, NativeArray<Entity> entities, NativeArray<WildAnimal> animals, double now, float dt, int day)
        {
            if (h.Phase == HuntPhase.Eat)
            {
                if (em.Exists(h.Carcass) && now < em.GetComponentData<Carcass>(h.Carcass).Until) return true;
                FinishMeal(em, h.Carcass);
                return Done(em, colony, h);
            }
            int prey = Find(entities, h.Prey);
            if (prey < 0 || animals[prey].Health <= 0f) return Fail(em, colony, h, now, day);
            WildAnimal p = animals[prey];
            if (dt > 0f) h.Pace = (p.Position - h.At) / dt;
            h.At = p.Position;
            float nearest = float.MaxValue;
            for (int i = 0; i < animals.Length; i++)
                if (OfPack(animals[i], h.Lair)) nearest = math.min(nearest, math.distance(animals[i].Position.xz, p.Position.xz));
            HuntBlob rules = Beasts.Of(WildAnimalKind.Wolf).Hunt;
            double spent = now - h.Since;
            switch (h.Phase)
            {
                case HuntPhase.Travel:
                    if (nearest <= HuntRules.StalkFrom) { h.Phase = HuntPhase.Stalk; h.Since = now; }
                    else if (spent > HuntRules.TravelMost) return Fail(em, colony, h, now, day);
                    break;
                case HuntPhase.Stalk:
                    // Dispara ao chegar perto, ou quando a presa se espanta com a matilha já por ali.
                    if (nearest <= rules.Pounce || (p.State == WildAnimalState.Flee && nearest <= rules.Pounce * 2f)) { h.Phase = HuntPhase.Chase; h.Since = now; Tell(em, h, p, day); }
                    else if (spent > HuntRules.StalkMost || nearest > HuntRules.LostAt) return Fail(em, colony, h, now, day);
                    break;
                case HuntPhase.Chase:
                    if (spent > rules.GivesUp || nearest > HuntRules.LostAt) return Fail(em, colony, h, now, day);
                    break;
            }
            return true;
        }

        /// <summary>Uma linha no diário na primeira perseguição do dia de cada matilha: o jogador vê de onde vem, sem aviso de perigo.</summary>
        void Tell(EntityManager em, Hunt h, in WildAnimal p, int day)
        {
            _packs.TryGetValue(h.Lair, out PackDay today);
            if (today.Told && today.Day == day) return;
            today.Day = day;
            today.Told = true;
            _packs[h.Lair] = today;
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<ColonyBanner>());
            string where = q.IsEmpty ? "" : " " + Lairs.Direction(q.GetSingleton<ColonyBanner>().Cell, p.Position);
            ColonyLog.Post(em, $"Lobos perseguem {Named(p)}{where}.", MessageKind.Info, (int3)math.floor(p.Position));
        }

        static string Named(in WildAnimal a) => a.Kind == WildAnimalKind.Rabbit ? (a.Variant == FaunaVariant.Snow ? "uma lebre-das-neves" : "um coelho")
            : a.Variant == FaunaVariant.Goat ? "uma cabra-montês" : "um cervo";

        bool Fail(EntityManager em, Entity colony, Hunt h, double now, int day)
        {
            _packs.TryGetValue(h.Lair, out PackDay today);
            today.Next = now + Beasts.Of(WildAnimalKind.Wolf).Hunt.Rest;
            if (today.Day == 0) today.Day = day;
            _packs[h.Lair] = today;
            return Done(em, colony, h);
        }

        static bool Done(EntityManager em, Entity colony, Hunt h)
        {
            if (Lairs.Find(em, colony, h.Lair, out PredatorLair lair) && lair.Hunting) { lair.Hunting = false; Lairs.Set(em, colony, lair); }
            return false;
        }

        /// <summary>O que cada lobo da matilha faz agora: o primeiro vai à presa, os outros fecham os lados e a frente dela.</summary>
        void HuntOrders(NativeArray<Entity> entities, NativeArray<WildAnimal> animals, NativeArray<PredatorOrder> orders)
        {
            foreach (Hunt h in _hunts)
            {
                BeastCard prey = Beasts.Of(h.Kind, h.Variant);
                int slot = 0;
                float2 first = default;
                float2 along = math.normalizesafe(h.Pace.xz);
                for (int i = 0; i < animals.Length; i++)
                {
                    WildAnimal a = animals[i];
                    if (!OfPack(a, h.Lair)) continue;
                    BeastCard me = Beasts.Of(a);
                    PredatorOrder o = orders[i];
                    o.Mode = PredatorOrder.Hunt;
                    o.Phase = h.Phase;
                    o.Look = h.At;
                    float2 from = math.normalizesafe(a.Position.xz - h.At.xz, new float2(1f, 0f)), side = new float2(-from.y, from.x) * (slot % 2 == 1 ? 1f : -1f);
                    // Perto dela, um de cada lado: o primeiro onde está, os outros a 60 graus uns dos outros.
                    if (slot == 0) first = from;
                    float around = (slot % 2 == 1 ? 1f : -1f) * ((slot + 1) / 2) * math.PI / 3f;
                    math.sincos(around, out float turnS, out float turnC);
                    var mine = new float2(first.x * turnC - first.y * turnS, first.x * turnS + first.y * turnC);
                    float gap = math.distance(a.Position.xz, h.At.xz), touch = prey.Front + me.Front + HuntRules.Gap;
                    if (gap < touch + 2f)
                    {
                        // Já junto dela: contorna, em vez de passar por cima para chegar ao seu lado.
                        float turn = math.clamp(math.atan2(from.x * mine.y - from.y * mine.x, math.dot(from, mine)), -0.6f, 0.6f);
                        math.sincos(turn, out float ts, out float tc);
                        mine = new float2(from.x * tc - from.y * ts, from.x * ts + from.y * tc);
                    }
                    float2 goal = h.At.xz + mine * touch;
                    switch (h.Phase)
                    {
                        case HuntPhase.Travel:
                            o.Speed = me.Pace;
                            goal = h.At.xz + side * math.min(5f, ((slot + 1) / 2) * 2.4f);
                            break;
                        case HuntPhase.Stalk:
                            // Em leque: cada um chega por um lado.
                            o.Speed = me.Hunt.Stalk;
                            if (slot > 0) goal = h.At.xz + math.normalizesafe(from + side * 1.1f) * me.Hunt.Pounce * 0.8f;
                            break;
                        case HuntPhase.Chase:
                            o.Running = true;
                            // Quem não é o primeiro corta a frente até ficar perto; daí, todos nela.
                            if (gap > 4f) goal = h.At.xz + (slot == 0 ? h.Pace.xz * 0.35f : along * math.min(5f, gap * 0.6f) + side * (1.2f + 1.4f * ((slot + 1) / 2)));
                            break;
                        case HuntPhase.Eat:
                            // Em volta da presa caída, cada um no seu lado, sem encostar o corpo nela.
                            o.Speed = me.Calm * 1.4f;
                            if (h.Seats.TryGetValue(entities[i], out float3 seat)) goal = seat.xz;
                            break;
                    }
                    o.Quarry = new float3(goal.x, h.At.y, goal.y);
                    orders[i] = o;
                    slot++;
                }
            }
        }

        /// <summary>Depois do passo: quem alcançou a presa morde, pela conta única.</summary>
        void HuntBites(NativeArray<Entity> entities, NativeArray<WildAnimal> animals, double clock, float rate)
        {
            foreach (Hunt h in _hunts)
            {
                if (h.Phase != HuntPhase.Chase || clock < h.NextBite) continue;
                int prey = Find(entities, h.Prey);
                if (prey < 0) continue;
                WildAnimal p = animals[prey];
                BeastCard its = Beasts.Of(p);
                for (int i = 0; i < animals.Length; i++)
                {
                    WildAnimal a = animals[i];
                    if (!OfPack(a, h.Lair) || clock < a.NextBite) continue;
                    BeastCard me = Beasts.Of(a);
                    if (math.distance(a.Position, p.Position) > me.Front + its.Front + HuntRules.StrikeSlack) continue;
                    p.Health -= CombatMath.Resolve(me.Numbers, its.Numbers, new Blow { Weight = me.Weight }).Points;
                    a.NextBite = clock + me.Every * rate;
                    animals[i] = a;
                    h.NextBite = clock + HuntRules.BiteGap * rate;
                    break;
                }
                animals[prey] = p;
            }
        }

        /// <summary>A presa que caiu era de uma matilha: sai da conta da região (a mesma presa do dia) e fica ali enquanto comem.</summary>
        bool TakenByAPack(EntityManager em, Entity colony, Entity e, in WildAnimal a, NativeArray<Entity> entities, NativeArray<WildAnimal> animals, double now)
        {
            if (!a.Prey) return false;
            foreach (Hunt h in _hunts)
            {
                if (h.Prey != e || h.Phase == HuntPhase.Eat) continue;
                Fauna.Take(em, colony, a.HomeRegion, a.Kind == WildAnimalKind.Deer, a.Female);
                _taken.TryGetValue(a.HomeRegion, out int gone);
                _taken[a.HomeRegion] = gone + 1;
                Lairs.Fed(em, colony, h.Lair);
                HuntBlob rules = Beasts.Of(WildAnimalKind.Wolf).Hunt;
                h.Phase = HuntPhase.Eat;
                h.Since = now;
                h.At = a.Position;
                h.Pace = default;
                SeatPack(em, h, entities, animals);
                h.Carcass = em.CreateEntity(typeof(Carcass));
                em.SetName(h.Carcass, "Presa caída");
                em.SetComponentData(h.Carcass, new Carcass
                {
                    Kind = a.Kind, Variant = a.Variant, Coat = a.Coat, Female = a.Female, Position = a.Position, Heading = a.Heading, Fell = now, Until = now + rules.Eats,
                    // A matilha come uma parte; do coelho não sobra nada.
                    Meat = math.max(0, a.Meat - 1), Hides = a.Kind == WildAnimalKind.Rabbit ? 0 : a.Hides, Pelts = a.Pelts, HideItem = a.HideItem, Pelt = a.Pelt,
                });
                return true;
            }
            return false;
        }

        /// <summary>Um lugar para cada um em volta da presa caída: onde dá para ficar de pé, o livre mais perto dele.</summary>
        static void SeatPack(EntityManager em, Hunt h, NativeArray<Entity> entities, NativeArray<WildAnimal> animals)
        {
            h.Seats.Clear();
            VoxelReader world = VoxelReader.Create(em);
            var free = new List<float3>();
            float touch = Beasts.Of(h.Kind, h.Variant).Front + Beasts.Of(WildAnimalKind.Wolf).Front + HuntRules.Gap + HuntRules.SeatGap;
            for (int k = 0; k < HuntRules.Seats; k++)
            {
                math.sincos(k * 2f * math.PI / HuntRules.Seats, out float s, out float c);
                float2 at = h.At.xz + new float2(s, c) * touch;
                if (Nav.TryStandNear(ref world, (int2)math.floor(at), (int)math.floor(h.At.y + 0.01f), 1, out int3 feet)) free.Add(new float3(at.x, feet.y, at.y));
            }
            for (int i = 0; i < animals.Length && free.Count > 0; i++)
            {
                if (!OfPack(animals[i], h.Lair)) continue;
                int best = 0;
                for (int k = 1; k < free.Count; k++) if (math.distancesq(free[k], animals[i].Position) < math.distancesq(free[best], animals[i].Position)) best = k;
                h.Seats[entities[i]] = free[best];
                free.RemoveAt(best);
            }
        }

        /// <summary>A matilha acabou: o que sobrou fica no chão, para quem chegar antes.</summary>
        static void FinishMeal(EntityManager em, Entity carcass)
        {
            if (!em.Exists(carcass)) return;
            Carcass c = em.GetComponentData<Carcass>(carcass);
            int3 at = (int3)math.floor(c.Position);
            em.DestroyEntity(carcass);
            if (c.Meat > 0) StockpileOps.Drop(em, Item.Meat, c.Meat, at);
            if (c.Hides > 0) StockpileOps.Drop(em, c.HideItem, c.Hides, at);
            if (c.Pelts > 0) StockpileOps.Drop(em, c.Pelt, c.Pelts, at);
        }

        // ------------------------------------------------------------------ cada um defende o seu lugar

        /// <summary>Quem cada fera enfrenta: o orc ou a fera inimiga (tabela de lados) que chegou perto dela, no território dela.
        /// Três vezes por segundo; entre uma e outra, vale a escolha de antes.</summary>
        void ThinkFoes(EntityManager em, Entity colony, NativeArray<Entity> entities, NativeArray<WildAnimal> animals, double now)
        {
            if (now < _nextFoes && _nextFoes <= now + 10.0) return;
            _nextFoes = now + HuntRules.FoesEvery;
            _foes.Clear();
            if (!HuntsOn) return;
            ref CombatBlob db = ref CombatSheets.Blob.Value;
            byte orcs = (byte)CombatSheets.IndexOf(CombatSheets.Side, "orcs");
            NativeArray<Entity> bands = default;
            NativeArray<Raider> raiders = default;
            for (int i = 0; i < animals.Length; i++)
            {
                WildAnimal a = animals[i];
                if (a.Tamed || a.Prey || a.Health <= 0f || Beasts.Of(a).FoesNear <= 0f) continue;
                BeastCard me = Beasts.Of(a);
                bool den = a.Lair != 0 && Lairs.Find(em, colony, a.Lair, out _);
                float3 home = a.Den;
                Lairs.Find(em, colony, a.Lair, out PredatorLair lair);
                float ground = den ? lair.Territory : 30f;
                Entity foe = Entity.Null;
                float best = me.FoesNear;
                for (int j = 0; j < animals.Length; j++)
                {
                    WildAnimal b = animals[j];
                    if (j == i || b.Tamed || b.Prey || b.Health <= 0f) continue;
                    bool rival = a.Kind == WildAnimalKind.Wolf && b.Kind == WildAnimalKind.Wolf && den && b.Lair != 0 && b.Lair != a.Lair && math.distance(b.Position.xz, lair.Centre.xz) <= HuntRules.RivalsNear;
                    if (!rival && !db.Hostile(me.Side, Beasts.Of(b).Side)) continue;
                    float d = math.distance(a.Position, b.Position);
                    if (d < best && math.distance(b.Position.xz, home.xz) <= ground) { best = d; foe = entities[j]; }
                }
                if (db.Hostile(me.Side, orcs))
                {
                    if (!raiders.IsCreated)
                    {
                        using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Raider>(), ComponentType.Exclude<Travelling>());
                        bands = q.ToEntityArray(Allocator.Temp);
                        raiders = q.ToComponentDataArray<Raider>(Allocator.Temp);
                    }
                    for (int j = 0; j < raiders.Length; j++)
                    {
                        if (raiders[j].Health <= 0f || raiders[j].State == RaiderState.Gone) continue;
                        float d = math.distance(a.Position, raiders[j].Position);
                        if (d < best && math.distance(raiders[j].Position.xz, home.xz) <= ground) { best = d; foe = bands[j]; }
                    }
                }
                if (foe != Entity.Null) _foes[entities[i]] = foe;
            }
            if (raiders.IsCreated) { raiders.Dispose(); bands.Dispose(); }
        }

        bool FoeAt(EntityManager em, Entity foe, NativeArray<Entity> entities, NativeArray<WildAnimal> animals, out float3 at, out int index)
        {
            at = default;
            index = -1;
            if (!em.Exists(foe)) return false;
            if (em.HasComponent<Raider>(foe))
            {
                Raider r = em.GetComponentData<Raider>(foe);
                at = r.Position;
                return r.Health > 0f;
            }
            index = Find(entities, foe);
            if (index < 0) return false;
            at = animals[index].Position;
            return animals[index].Health > 0f;
        }

        static float FrontOf(int animal, NativeArray<WildAnimal> animals) => animal >= 0 ? Beasts.Of(animals[animal]).Front : HuntRules.OrcFront;

        void FoeOrders(EntityManager em, NativeArray<Entity> entities, NativeArray<WildAnimal> animals, NativeArray<PredatorOrder> orders)
        {
            if (_foes.Count == 0) return;
            for (int i = 0; i < entities.Length; i++)
            {
                if (!_foes.TryGetValue(entities[i], out Entity foe) || orders[i].Mode == PredatorOrder.Hunt || !FoeAt(em, foe, entities, animals, out float3 at, out int other)) continue;
                PredatorOrder o = orders[i];
                o.Foe = true;
                // Para de frente para ele, sem entrar no corpo dele.
                o.Look = at;
                o.Quarry = at + math.normalizesafe(animals[i].Position - at, new float3(1f, 0f, 0f)) * (Beasts.Of(animals[i]).Front + FrontOf(other, animals) + HuntRules.Gap);
                orders[i] = o;
            }
        }

        /// <summary>As trocas de golpe entre feras e com orcs, pela conta única. O orc que uma fera enfrenta para e revida; os
        /// que estão perto ajudam.</summary>
        void FoeBlows(EntityManager em, NativeArray<Entity> entities, NativeArray<WildAnimal> animals, float dt, double clock, float rate)
        {
            _held.Clear();
            if (_foes.Count == 0) return;
            NativeArray<Entity> bands = default;
            NativeArray<Raider> raiders = default;
            for (int i = 0; i < entities.Length; i++)
            {
                if (!_foes.TryGetValue(entities[i], out Entity foe) || !FoeAt(em, foe, entities, animals, out float3 at, out int other)) continue;
                WildAnimal a = animals[i];
                if (a.Health <= 0f) continue;
                BeastCard me = Beasts.Of(a);
                bool strikes = math.distance(a.Position, at) <= me.Front + FrontOf(other, animals) + HuntRules.StrikeSlack && (me.Continuous || clock >= a.NextBite);
                if (other >= 0)
                {
                    if (!strikes) continue;
                    WildAnimal b = animals[other];
                    b.Health -= CombatMath.Resolve(me.Numbers, Beasts.Of(b).Numbers, me.Blow(dt)).Points;
                    animals[other] = b;
                }
                else
                {
                    if (!raiders.IsCreated)
                    {
                        using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Raider>(), ComponentType.Exclude<Travelling>());
                        bands = q.ToEntityArray(Allocator.Temp);
                        raiders = q.ToComponentDataArray<Raider>(Allocator.Temp);
                    }
                    for (int j = 0; j < raiders.Length; j++)
                    {
                        Raider r = raiders[j];
                        float d = math.distance(r.Position, a.Position);
                        if (r.Health <= 0f || r.State == RaiderState.Gone || (bands[j] != foe && d > HuntRules.OrcsHelp)) continue;
                        float touch = me.Front + HuntRules.OrcFront + HuntRules.StrikeSlack;
                        _held[bands[j]] = new float4(a.Position, touch);
                        CombatNumbers his = OrcNumbers(em, bands[j], r);
                        if (d <= touch && clock >= r.StunnedUntil) a.Health -= CombatMath.Resolve(his, me.Numbers, new Blow { Weight = dt }).Points;
                        if (bands[j] != foe || !strikes) continue;
                        r.Health -= CombatMath.Resolve(me.Numbers, his, me.Blow(dt)).Points;
                        if (r.Health <= 0f) { r.StruckBy = Entity.Null; r.FellToABeast = true; }
                        raiders[j] = r;
                        em.SetComponentData(bands[j], r);
                    }
                }
                if (strikes && !me.Continuous) a.NextBite = clock + me.Every * rate;
                animals[i] = a;
            }
            if (raiders.IsCreated) { raiders.Dispose(); bands.Dispose(); }
        }

        /// <summary>O orc nos números da conta única (até ele ter ficha, na fase 6 da BASE-5).</summary>
        static CombatNumbers OrcNumbers(EntityManager em, Entity e, in Raider r)
        {
            CombatNumbers n = CombatNumbers.Plain(math.max(1f, r.MaxHealth), War.RaiderAttack(em, e, r.Kind), War.RaiderDefense(em, e, r.Kind));
            n.Traits = CombatTraits.Orc;
            return n;
        }

        /// <summary>Uma fera está em cima deste orc (ou de um dos dele, ali perto): onde ela está e de quão perto ele a acerta.</summary>
        public bool HoldsRaider(Entity raider, out float3 beast, out float reach)
        {
            bool held = _held.TryGetValue(raider, out float4 at);
            beast = at.xyz;
            reach = at.w;
            return held;
        }
    }
}
