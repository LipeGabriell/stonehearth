using Hearth.Fighting;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Burst;
using Unity.Jobs;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>H4-5: o cervo-branco e o javali-de-musgo, só na floresta ancestral (a população fica
    /// na floresta, AncientForests).</summary>
    public enum WildAnimalKind : byte { Deer, Wolf, Bear, Rabbit, WhiteDeer, MossBoar }
    public enum WildAnimalState : byte { Roam, Flee, Hunt, Eat }

    /// <summary>
    /// A physical wild animal in the world, backed by <see cref="FaunaPopulation"/>.
    /// Deer flee villagers and wolves; wolves hunt unprotected livestock or lone villagers;
    /// bears guard their territory.
    /// </summary>
    [System.Serializable]
    public struct WildAnimal : IComponentData
    {
        public WildAnimalKind Kind;
        public WildAnimalState State;
        public float3 Position;
        public float Heading, Stride;
        public bool Moving, Marked, Taming, Tamed;
        [System.NonSerialized] public bool FollowingRoute;
        /// <summary>Há quantos segundos quer andar e há outro corpo na frente (BodySpace).</summary>
        [System.NonSerialized] public float Held;
        /// <summary>H4-3: o bicho do maciço gelado (<see cref="FaunaVariant"/>): lebre-das-neves e
        /// lobo-das-neves (Snow), cabra-montês (Goat, num cervo), urso-gigante (Giant, num urso).</summary>
        public byte Variant;
        /// <summary>H4-3: a pele grossa da cabra e do lobo-das-neves; a do urso-gigante (uma).</summary>
        public int Pelts => Variant == FaunaVariant.Giant || Variant == FaunaVariant.Goat || (Variant == FaunaVariant.Snow && Kind == WildAnimalKind.Wolf) ? 1 : 0;
        public Item Pelt => Variant == FaunaVariant.Giant ? Item.GiantBearPelt : Item.ThickPelt;
        public bool Prey => Kind == WildAnimalKind.Deer || Kind == WildAnimalKind.Rabbit || Kind == WildAnimalKind.WhiteDeer;
        public int Meat => Kind == WildAnimalKind.Bear ? (Variant == FaunaVariant.Giant ? MassifFaunaRules.GiantMeat : 4) : Kind == WildAnimalKind.Rabbit ? 1
            : Kind == WildAnimalKind.WhiteDeer ? ForestRules.WhiteDeerMeat : Kind == WildAnimalKind.MossBoar ? ForestRules.BoarMeat : 2;
        /// <summary>Peles (o javali-de-musgo deixa couro, ver <see cref="HideItem"/>; o cervo-branco, a galhada).</summary>
        public int Hides => Variant != FaunaVariant.Normal && Kind != WildAnimalKind.Rabbit ? 0 : Kind == WildAnimalKind.Bear ? 2 : Kind == WildAnimalKind.Wolf ? 0 : 1;
        public Item HideItem => Kind == WildAnimalKind.MossBoar ? Item.Leather : Kind == WildAnimalKind.WhiteDeer ? Item.WhiteAntler : Item.Hide;
        /// <summary>H4-5: um bicho da floresta ancestral (a conta dele é da floresta, não da região).</summary>
        public bool OfTheForest => Kind == WildAnimalKind.WhiteDeer || Kind == WildAnimalKind.MossBoar;
        /// <summary>H4-5: acalmado pelo Druida até este momento: não ataca e vai embora; um lobo acalmado se doma na hora.</summary>
        public double CalmUntil;
        /// <summary>EXTRA-13: onde o lobo acalmado que vai ser domado espera (só vale com Taming).</summary>
        public float3 CalmAt;
        /// <summary>H4-5: o cervo-branco com a floresta Amiga não foge.</summary>
        public bool Unafraid;
        public float Health;
        public float MaxHealth;
        public int2 HomeRegion;
        public float3 WanderTarget, Den;
        public double NextDecision, NextWarning, NextBite, BackOffUntil;
        public float AtPen;
        /// <summary>The den it belongs to (<see cref="PredatorLair.Id"/>); 0: none (a tamed wolf).</summary>
        public int Lair;
        /// <summary>EXTRA-1 E: drawn when its body appears, by its region's share of females (a
        /// bear's by its den). Not counted animal by animal.</summary>
        public bool Female;
        /// <summary>A pelagem (0, 1, 2: as A, B e C aprovadas), sorteada pelo lugar em que nasceu (<see cref="WildCoats"/>):
        /// um bando, uma matilha e a cria têm a mesma. Só se vê; não muda regra nenhuma.</summary>
        public byte Coat;
        /// <summary>A sow with her cub, in spring (the cub is only seen, never a target).</summary>
        public bool Cub;
        // EXTRA-1 D · the guard wolf.
        /// <summary>Villager.Id of its keeper (who tamed it, or took it over).</summary>
        public int KeeperId;
        public float Friendship;
        /// <summary>Its name (HerdNames), 0: none. Named, it fights a little harder.</summary>
        public byte Name;
        /// <summary>Days since it last ate; the day it ate; the day it was bandaged; the day of its last pup.</summary>
        public byte DaysUnfed;
        public int FedDay, TreatedDay, PupDay;
        /// <summary>Days it has waited at its post without a keeper.</summary>
        public byte KeeperlessDays;
        /// <summary>A pup: days until it is grown (it does not fight).</summary>
        public byte Grow;
        /// <summary>Hook (BASE-2): goes with its keeper on a journey, as one more fighter. Not wired
        /// to the travel groups yet.</summary>
        public bool Follows;
        /// <summary>Not saved: the guard steering has set where it goes this frame.</summary>
        [System.NonSerialized] public bool Guarding;
        // EXTRA-3 · o mascote (Pets): um bicho domado com Pet = a espécie (PetSpeciesId) e KeeperId = o dono.
        /// <summary>A espécie de mascote (PetRules.Species), 0: não é mascote.</summary>
        public byte Pet;
        /// <summary>O nome (PetRules.Names, mais um); o que faz (PetState).</summary>
        public byte PetName, PetState;
        /// <summary>Villager.Id de quem vem adotá-lo (com Taming); de quem brinca com ele agora.</summary>
        public int AdoptBy, PlayBy;
        /// <summary>As tentativas de adotar já feitas (a ordem em andamento).</summary>
        public byte AdoptTry;
        /// <summary>Na estrada com o dono (BASE-2): fora do mundo até ele sair dela.</summary>
        public bool Aboard;
        /// <summary>Na estrada sem o dono (ficou para trás, ou o dono morreu lá): quando chega ao lado do
        /// dono, no tempo de andar até ele; 0, vai com o dono.</summary>
        public double RoadUntil;
        /// <summary>Onde viu o dono pela última vez (é até ali que anda para pegar a estrada com ele).</summary>
        public float3 Trail;
        /// <summary>A presa: carne que os lobos do caçador comeram dela (sai do que cai no chão).</summary>
        public byte Eaten;
        /// <summary>Não salvos: o passo que a conta do mascote pediu; o dono; a presa ou o refúgio para onde vai.</summary>
        [System.NonSerialized] public float SteerSpeed;
        [System.NonSerialized] public Entity Owner;
        [System.NonSerialized] public bool Charging, OwnerHere;
        [System.NonSerialized] public float3 ChargeAt;
        /// <summary>Desde quando está longe do dono sem caminho a pé até ele (0: não está).</summary>
        [System.NonSerialized] public double ApartSince;
        // BASE-5, 3.14 · a caça.
        /// <summary>O fôlego já gasto na arrancada (0: inteiro; 1: acabou).</summary>
        public float Winded;
        /// <summary>Não salvos: está na arrancada; viu a fera com os próprios olhos; até quando ainda corre do susto.</summary>
        [System.NonSerialized] public bool Running, Scared;
        [System.NonSerialized] public double ScaredUntil;
    }

    /// <summary>
    /// A pelagem de cada bicho selvagem. Cervo: canela no temperado (mel em um lugar a cada três), mel no deserto,
    /// castanho no frio. Coelho: canela, nuvem ou pingo pelo lugar. Lobo: cinza, ou castanho em uma toca a cada três.
    /// Urso: pardo, ou preto em duas a cada cinco. Os do maciço (lebre, lobo, urso-gigante) têm uma só.
    /// </summary>
    public static class WildCoats
    {
        /// <summary>A cria de uma loba-das-neves: a pelagem dela, sem ser do maciço nas regras.</summary>
        public const byte SnowWolf = 2;

        public static byte Of(EntityManager em, WildAnimalKind kind, byte variant, int2 place, float3 at)
        {
            if (variant != FaunaVariant.Normal) return 0;
            uint roll = math.hash(new int3(place, 0xC0A7 + (int)kind)) >> 8;
            switch (kind)
            {
                case WildAnimalKind.Deer:
                    Biome biome = BiomeAt(em, at);
                    return biome == Biome.Cold ? (byte)2 : biome == Biome.Desert || roll % 3 == 0 ? (byte)1 : (byte)0;
                case WildAnimalKind.Rabbit: return (byte)(roll % 3);
                case WildAnimalKind.Wolf: return roll % 3 == 0 ? (byte)1 : (byte)0;
                case WildAnimalKind.Bear: return roll % 5 < 2 ? (byte)1 : (byte)0;
                default: return 0;
            }
        }

        static Biome BiomeAt(EntityManager em, float3 at)
        {
            using var world = em.CreateEntityQuery(typeof(VoxelWorldConfig), typeof(WorldMapData));
            if (world.IsEmpty) return Biome.Temperate;
            return TerrainGenerator.Column((int)math.floor(at.x), (int)math.floor(at.z), VoxelWorldBootstrap.TerrainContextOf(em)).Biome;
        }
    }

    /// <summary>What its den asks of a wolf or bear this frame (see PredatorLair).</summary>
    struct PredatorOrder
    {
        public const byte None = 0, Roam = 1, Home = 2, Raid = 3, Leash = 4, Hunt = 5;
        public byte Mode;
        /// <summary>Na caça: o ponto em que ela está, na arrancada ou não, o passo pedido (0: o do estado) e para onde olhar parado.</summary>
        public HuntPhase Phase;
        public bool Running;
        public float Speed;
        public float3 Look;
        /// <summary>Há uma fera ou um orc a enfrentar: Quarry é o lugar diante dele.</summary>
        public bool Foe;
        public float3 Den, PackCentre, Quarry;
        public float Range;
    }

    public struct HuntingArea : IComponentData
    {
        public int3 Min, Max;
        /// <summary>EXTRA-1 E: the hunter takes only males (fewer targets, more young later).</summary>
        public bool SpareFemales;

        public bool Contains(float3 position)
        {
            int2 cell = (int2)math.floor(position.xz);
            return math.all(cell >= Min.xz) && math.all(cell <= Max.xz);
        }
    }

    [InternalBufferCapacity(0)]
    public struct PatrolStep : IBufferElementData { public int3 Cell; }

    /// <summary>Taming a wolf into a guard wolf (EXTRA-1 D). Hook (H4-5): a wild wolf the Druid
    /// has calmed can be tamed at once, and is then a guard wolf like any other (GuardWolves.Tamed).</summary>
    public static class WolfTraining
    {
        public static bool Patrol(EntityManager em, Entity wolf, int3 goal)
        {
            if (!em.HasComponent<WildAnimal>(wolf)) return false;
            var a = em.GetComponentData<WildAnimal>(wolf);
            if (!a.Tamed || a.Health <= 0) return false;
            var world = VoxelReader.Create(em);
            var path = new System.Collections.Generic.List<int3>();
            if (!Nav.IsStandable(ref world, goal) ||
                !Nav.FindPath(ref world, (int3)math.floor(a.Position), new[] { goal }, path)) return false;
            var route = em.HasBuffer<PatrolStep>(wolf) ? em.GetBuffer<PatrolStep>(wolf) : em.AddBuffer<PatrolStep>(wolf);
            route.Clear();
            for (int i = path.Count - 1; i >= 0; i--) route.Add(new PatrolStep { Cell = path[i] });
            a.Den = VillagerBody.Centre(goal);
            a.NextDecision = 0;
            a.WanderTarget = a.Den;
            em.SetComponentData(wolf, a);
            return true;
        }

        public static bool Qualified(in Villager who) =>
            (who.Profession == Profession.Trapper || who.Profession == Profession.Shepherd) &&
            Professions.Level(who.Experience) >= TradeLevels.Experienced && !who.IsTrader && !who.Retired;

        public static bool Available(EntityManager em)
        {
            var rules = WorkRules.Rules(em);
            using var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerBody));
            using var people = q.ToEntityArray(Allocator.Temp);
            foreach (var v in people)
            {
                var who = em.GetComponentData<Villager>(v);
                if (Qualified(who) && VillagerSystem.CanDirect(em, v) && !em.HasComponent<Child>(v)
                    && WorkRules.Allowed(who, rules, WorkKind.Trade) && GuardWolves.Count(em, who.Id) < FaunaRules.GuardsPerKeeper) return true;
            }
            return false;
        }

        public static bool Request(EntityManager em, Entity wolf, bool tame)
        {
            if (!em.HasComponent<WildAnimal>(wolf)) return false;
            var a = em.GetComponentData<WildAnimal>(wolf);
            if (a.Kind != WildAnimalKind.Wolf || a.Health <= 0 || a.Tamed || (tame && !Available(em))) return false;
            a.Taming = tame;
            if (tame) a.Marked = false;
            em.SetComponentData(wolf, a);
            if (tame) em.World.GetExistingSystemManaged<VillagerSystem>()?.RequestRecheck();
            return true;
        }
    }

    public static class Hunting
    {
        public static bool IsTarget(in WildAnimal animal, HuntingArea? area) =>
            animal.Health > 0f && !(animal.Prey && animal.Female && Spares(area)) && !animal.Tamed && !animal.Taming && // EXTRA-3: nem mascote nem o que está sendo adotado

            (animal.Prey && (animal.Marked || area?.Contains(animal.Position) == true) ||
                animal.Kind == WildAnimalKind.Wolf && animal.Marked && !animal.Tamed && !animal.Taming);

        /// <summary>"Poupar fêmeas" is on: the hunter takes only males.</summary>
        public static bool Spares(HuntingArea? area) => area?.SpareFemales == true;

        /// <summary>The zone's line on what the hunter finds: the region's males and females, and
        /// "só fêmeas por aqui" when sparing them leaves no target (fewer than one male for eight).</summary>
        public static string RegionLine(EntityManager em, Entity colony, HuntingArea area, out bool onlyFemales)
        {
            int2 region = Regions.Of((int2)math.floor((float2)(area.Min.xz + area.Max.xz) * 0.5f));
            FaunaPopulation p = Fauna.Get(em, colony, region);
            int females = p.Females(false) + p.Females(true), total = p.Total(false) + p.Total(true);
            onlyFemales = p.FewMales(false) && p.FewMales(true);
            return $"Na região: {total - females} machos, {females} fêmeas";
        }

        public static HuntingArea? Area(EntityManager em, Entity colony) =>
            em.HasComponent<HuntingArea>(colony) ? em.GetComponentData<HuntingArea>(colony) : null;

        public static bool Eligible(EntityManager em, Entity v, in ColonyRules rules)
        {
            Villager who = em.GetComponentData<Villager>(v);
            return who.Profession == Profession.Trapper && !who.IsTrader && !who.Retired
                && !em.HasComponent<Child>(v) && !em.HasComponent<Travelling>(v)
                && !em.HasComponent<KnockedOut>(v) && !em.HasComponent<Captive>(v)
                && WorkRules.Allowed(who, rules, WorkKind.Trade);
        }

        public static string Blocked(EntityManager em)
        {
            var rules = WorkRules.Rules(em);
            using var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerBody));
            using var people = q.ToEntityArray(Allocator.Temp);
            bool trained = false;
            foreach (Entity v in people)
            {
                if (em.GetComponentData<Villager>(v).Profession != Profession.Trapper) continue;
                trained = true;
                if (Eligible(em, v, rules)) return null;
            }
            return trained ? "Nenhum caçador disponível." : "Atribua o ofício de caçador a um morador.";
        }

        public static bool Mark(EntityManager em, Entity target, bool mark)
        {
            if (!em.HasComponent<WildAnimal>(target)) return false;
            var a = em.GetComponentData<WildAnimal>(target);
            if ((!a.Prey && a.Kind != WildAnimalKind.Wolf) || a.Tamed || a.Taming || a.Health <= 0f || (mark && Blocked(em) != null)) return false;
            a.Marked = mark;
            em.SetComponentData(target, a);
            return true;
        }
    }

    // Cell width is the largest sight radius. Each animal reads only the surrounding nine cells.
    struct FaunaContact
    {
        public Entity Id;
        public float3 At;
        public Profession Job;
        public Entity Training;
        public bool Watchdog, HasBait;
        /// <summary>Uma fera, para quem é presa: 1 quieta ou de espreita, 2 correndo.</summary>
        public byte Beast;
        /// <summary>Uma presa que viu a fera e foge para Dir: assusta as outras.</summary>
        public bool Alarm;
        public float2 Dir;
        /// <summary>O ataque do ofício com a arma que ele tem (Combat.Armed), e o que a flecha soma.</summary>
        public float Attack, Arrow;
        /// <summary>H4-2: óleo de rastejante na arma (+1 de ataque contra lobo e urso).</summary>
        public bool Oil;
        /// <summary>Ofícios: o fator da qualidade da melhor arma que ele leva.</summary>
        public float Weapon;

        /// <summary>Quem bate, nos números da conta única. O ofício decide: o miliciano e o Druida ficam de fora daqui (D3, D5).</summary>
        public CombatNumbers Numbers()
        {
            CombatNumbers n = CombatNumbers.Plain(1f, Job == Profession.Trapper ? SwampCreatureRules.HunterAttack : Attack, 0f);
            n.Traits = CombatTraits.Person | (Job == Profession.Trapper ? CombatTraits.Hunter : 0);
            n.WeaponFactor = Weapon;
            n.Ammo = Arrow;
            n.Oil = Oil ? AlchemyRules.OilAttack : 0f;
            return n;
        }

        public static int2 Cell(float3 at) => (int2)math.floor(at.xz / 12f);
    }

    [BurstCompile]
    [WithNone(typeof(Captive), typeof(KnockedOut), typeof(Travelling))]
    partial struct IndexVillagersJob : IJobEntity
    {
        public NativeParallelMultiHashMap<int2, FaunaContact>.ParallelWriter Grid;
        [ReadOnly] public ComponentLookup<PotionEffect> Effects;
        [ReadOnly] public ComponentLookup<Equipment> Gear;
        [ReadOnly] public BufferLookup<Piece> Worn;
        /// <summary>Quais itens são armas (das fichas).</summary>
        public ItemSet Weapons;
        void Execute(Entity e, in Villager who, in VillagerBody body, in VillagerNeeds needs, in VillagerTask task)
        {
            Equipment gear = Gear.HasComponent(e) ? Gear[e] : default;
            if (!who.IsTrader)
                Grid.Add(FaunaContact.Cell(body.Position), new FaunaContact { Id = e, At = body.Position, Job = who.Profession,
                    Attack = Combat.Armed(who.Profession, who.IronSword, gear), Arrow = Combat.ArrowBonus(who.Profession, gear),
                    Oil = Effects.HasComponent(e) && Effects[e].Kind == Potion.Oil,
                    Weapon = Worn.TryGetBuffer(e, out DynamicBuffer<Piece> worn) ? GearQuality.Best(worn, Weapons, Combat.BladeOf(who.Profession, gear)) : 1f,
                    Training = task.Kind == TaskKind.Tame ? task.Entity : Entity.Null, HasBait = task.Step >= 2 });
        }
    }

    [BurstCompile]
    partial struct IndexLivestockJob : IJobEntity
    {
        public NativeParallelMultiHashMap<int2, FaunaContact>.ParallelWriter Grid;
        void Execute(Entity e, in Animal animal)
        {
            Grid.Add(FaunaContact.Cell(animal.Position), new FaunaContact { Id = e, At = animal.Position });
        }
    }

    struct FaunaContactResult
    {
        public Entity Hurt, Livestock;
        public bool Warn;
    }

    [BurstCompile]
    struct WildMovementJob : IJobParallelFor
    {
        [ReadOnly] public VoxelReader.JobView Terrain;
        [ReadOnly] public NativeParallelMultiHashMap<int2, FaunaContact> Grid;
        [ReadOnly] public NativeParallelMultiHashMap<int2, FaunaContact> Flock;
        [ReadOnly] public NativeArray<Entity> Ids;
        [ReadOnly] public NativeArray<PredatorOrder> Orders;
        /// <summary>As fichas dos bichos (Beasts.IndexOf).</summary>
        [ReadOnly] public NativeArray<BeastCard> Cards;
        /// <summary>O espaço de uma pessoa.</summary>
        public BodyShape Person;
        /// <summary>Segundos do relógio do jogo por segundo de ficha: os prazos do bicho são guardados no relógio do jogo.</summary>
        public float Rate;
        /// <summary>H4-4: o incenso aceso (lobos não chegam a menos de 10 blocos dele).</summary>
        [ReadOnly] public NativeArray<float3> Incense;
        public float3 PackCenter;
        public int Wolves;
        public NativeArray<WildAnimal> Animals;
        [WriteOnly] public NativeArray<FaunaContactResult> Events;
        public float Dt;
        public double Now;
        public uint Seed;

        public void Execute(int index)
        {
            WildAnimal a = Animals[index];
            PredatorOrder order = Orders[index];
            BeastCard card = Cards[Beasts.IndexOf(a.Kind, a.Variant)];
            FaunaContactResult result = default;
            Events[index] = result;
            if (a.Health <= 0f || a.Aboard) return; // EXTRA-3: o mascote na estrada com o dono
            var world = Terrain.Open();
            // A shut door or gate keeps wild animals out; a tamed wolf goes through like the villagers.
            world.Barred = !a.Tamed;
            var random = Random.CreateFromIndex(Seed + (uint)index);
            a.Moving = false;
            FaunaContact nearest = default;
            // A bear goes for whoever comes near; a sow with her cub, from further (EXTRA-1 E).
            float aggro = a.Prey ? 12f : a.Cub && a.Variant != FaunaVariant.Giant ? FaunaRules.SowWithCubReach : card.Notice;
            // H4-5: o javali-de-musgo ataca quem chega a 4 blocos, ou quem já o feriu (de qualquer distância a que o veja).
            if (a.Kind == WildAnimalKind.MossBoar && a.Health < a.MaxHealth) aggro = 12f;
            bool calmed = Now < a.CalmUntil;
            float best = math.max(144f, aggro * aggro);
            int span = aggro > 12f ? 2 : 1;
            bool protectedFlock = false, calming = false;
            // O susto da presa: a fera mais perto que ela percebe, e quem do bando já foge.
            float fright = float.MaxValue, flockAt = float.MaxValue;
            float3 beast = default;
            float2 herd = default;
            a.Running = a.Scared = false;
            // Umas presas são mais atentas que outras (sempre a mesma: sai do lugar em que nasceu, não de sorteio).
            float wary = HuntRules.LeastWary + (HuntRules.MostWary - HuntRules.LeastWary) * (math.hash(math.floor(a.Den)) & 0xFFFF) / 65535f;
            int2 cell = FaunaContact.Cell(a.Position);
            for (int dx = -span; dx <= span; dx++)
            for (int dz = -span; dz <= span; dz++)
            {
                if (!Grid.TryGetFirstValue(cell + new int2(dx, dz), out var person, out var iterator)) continue;
                do
                {
                    float d = math.distancesq(a.Position, person.At);
                    if (person.Beast != 0)
                    {
                        float sees = person.Beast == 2 ? card.Prey.Sees : card.Prey.SeesStalker * wary;
                        if (a.Prey && !a.Tamed && d < sees * sees && d < fright) { fright = d; beast = person.At; }
                        continue;
                    }
                    if (person.Alarm)
                    {
                        if (a.Prey && !a.Tamed && person.Id != Ids[index] && d < card.Prey.Herd * card.Prey.Herd && d < flockAt) { flockAt = d; herd = person.Dir; }
                        continue;
                    }
                    if (person.Watchdog) { if (d < 64f) protectedFlock = true; continue; }
                    bool handler = a.Taming && person.Training == Ids[index];
                    if (handler && person.HasBait && d <= 144f) { calming = true; continue; }
                    if (d < best || (d == best && person.Id.Index < nearest.Id.Index)) { nearest = person; best = d; }
                    if (a.Prey || a.Tamed || handler) continue;
                    Profession p = person.Job;
                    bool fighter = Professions.Fights(p);
                    if (d < 64 && (fighter || p == Profession.Shepherd || p == Profession.Trapper)) protectedFlock = true;
                    float reach = p == Profession.Trapper ? Combat.BowReach : fighter ? Combat.Reach(p) : 0f;
                    if (reach > 0 && (Person.Radius > 0 ? CombatBodies.Bite(person.At, a.Position, a.Heading, card.Shape) <= reach : d <= reach * reach))
                        a.Health -= CombatMath.Resolve(person.Numbers(), card.Numbers, new Blow { Weight = Dt }).Points;
                } while (Grid.TryGetNextValue(out person, ref iterator));
            }
            if (a.Health <= 0f) { Animals[index] = a; return; }

            // Wolves give the village time to bring a shepherd or guard to an exposed pen.
            FaunaContact victim = default;
            if (a.Kind == WildAnimalKind.Wolf && !protectedFlock && !a.Tamed && !calming)
            {
                for (int dx = -1; dx <= 1; dx++)
                for (int dz = -1; dz <= 1; dz++)
                {
                    if (!Flock.TryGetFirstValue(cell + new int2(dx, dz), out var sheep, out var it)) continue;
                    do
                    {
                        float d = math.distancesq(a.Position, sheep.At);
                        if (d < best || (d == best && sheep.Id.Index < victim.Id.Index)) { best = d; victim = sheep; }
                    } while (Flock.TryGetNextValue(out sheep, ref it));
                }
            }
            bool huntingStock = victim.Id != Entity.Null;
            // A mordida alcança do focinho; e ele para com o focinho no outro, sem entrar no corpo dele.
            float3 mark = huntingStock ? victim.At : nearest.At;
            bool touches = Person.Radius > 0 && best < float.MaxValue && math.lengthsq(mark) > 0f && CombatBodies.Bite(mark, a.Position, a.Heading, card.Shape) <= card.Reach;
            // Em cima dele, morde de qualquer jeito; do comprimento do corpo, só o que está diante da boca.
            bool close = best <= card.Reach * card.Reach || (touches && CombatBodies.Faces(a.Position.xz, a.Heading, mark.xz));
            float stand = card.Shape.Front + Person.Radius + CombatSeats.Touch;
            if (!close || !huntingStock) a.AtPen = 0f;
            if (a.Tamed || calming)
            {
                // A guard wolf the steering sent somewhere (a foe, its keeper, back to its post) runs.
                a.State = a.Guarding && a.Pet == 0 ? WildAnimalState.Hunt : WildAnimalState.Roam;
                if (calming) a.WanderTarget = a.Position;
                else if (!a.FollowingRoute && !a.Guarding && (Now >= a.NextDecision || math.distancesq(a.Position, a.Den) > 36f))
                {
                    a.WanderTarget = a.Den;
                    if (math.distancesq(a.Position, a.Den) <= 36f)
                        a.WanderTarget += new float3(random.NextFloat(-3, 3), 0, random.NextFloat(-3, 3));
                    a.NextDecision = Now + 4;
                }
            }
            else if (calmed && !a.Prey)
            {
                // H4-5: acalmado pelo Druida: para de atacar e vai embora, para longe de quem estiver perto.
                a.State = WildAnimalState.Roam;
                float3 away = math.normalizesafe(a.Position - nearest.At, new float3(1, 0, 0));
                if (a.Taming && a.Kind == WildAnimalKind.Wolf) a.WanderTarget = math.any(a.CalmAt != default) ? a.CalmAt : a.Position;
                else
                {
                    // EXTRA-13: para, abaixa a cabeça, vira e só então sai (a cena aprovada).
                    float since = (float)(ForestRules.CalmSeconds - (a.CalmUntil - Now)) / Rate;
                    if (since < ForestRules.CalmLeaveAt)
                    {
                        a.WanderTarget = a.Position;
                        if (since >= ForestRules.CalmTurnAt && best < 400f)
                        {
                            float turn = math.atan2(away.x, away.z) - a.Heading;
                            turn -= 2f * math.PI * math.round(turn / (2f * math.PI));
                            float most = math.PI / (ForestRules.CalmLeaveAt - ForestRules.CalmTurnAt) * Dt;
                            a.Heading += math.clamp(turn, -most, most);
                        }
                    }
                    else if (best < 400f) a.WanderTarget = a.Position + away * 6f;
                }
            }
            else if (a.Prey && (fright < float.MaxValue || flockAt < float.MaxValue || Now < a.ScaredUntil))
            {
                // Foge da fera: para longe dela, ou para onde vai o bando; e ainda um pouco depois de perdê-la de vista.
                a.State = WildAnimalState.Flee;
                a.Scared = fright < float.MaxValue;
                float2 away = a.Scared ? math.normalizesafe(a.Position.xz - beast.xz, new float2(1f, 0f)) : flockAt < float.MaxValue ? herd : new float2(math.sin(a.Heading), math.cos(a.Heading));
                if (best < 64f) away = math.normalizesafe(away + math.normalizesafe(a.Position.xz - nearest.At.xz) * 0.7f, away);
                if (a.Scared || flockAt < float.MaxValue) a.ScaredUntil = Now + HuntRules.ScaredFor * Rate;
                a.WanderTarget = a.Position + new float3(away.x, 0f, away.y) * 6f;
                a.Running = card.Run > 0f;
            }
            else if (a.Prey && best < 25f && !a.Unafraid)
            {
                a.State = WildAnimalState.Flee;
                float3 away = math.normalizesafe(a.Position - nearest.At, new float3(1, 0, 0));
                a.WanderTarget = a.Position + away * 6f;
            }
            else if (order.Mode == PredatorOrder.Hunt && best > 16f)
            {
                // Na caça não liga para gente, a não ser em cima dela.
                a.State = order.Phase == HuntPhase.Eat ? WildAnimalState.Eat : order.Phase == HuntPhase.Stalk ? WildAnimalState.Roam : WildAnimalState.Hunt;
                a.WanderTarget = order.Quarry;
                a.Running = order.Running && card.Run > 0f;
                a.NextDecision = 0;
            }
            else if (!a.Prey && best < aggro * aggro)
            {
                a.State = WildAnimalState.Hunt;
                a.WanderTarget = Person.Radius == 0 ? mark : mark + math.normalizesafe(a.Position - mark, new float3(1f, 0f, 0f)) * stand;
                if (huntingStock && Now >= a.NextWarning)
                {
                    a.NextWarning = Now + 30;
                    result.Warn = true;
                }
                if (!huntingStock && a.Kind == WildAnimalKind.Wolf)
                {
                    float3 away = math.normalizesafe(a.Position - nearest.At, new float3(1,0,0));
                    if (close && Now >= a.NextBite)
                    {
                        result.Hurt = nearest.Id;
                        a.NextBite = Now + card.Every * Rate;
                        a.BackOffUntil = Now + card.Back * Rate;
                    }
                    if (Now < a.BackOffUntil) a.WanderTarget = a.Position + away * 2.5f; // recua
                    else if (Now < a.NextBite) a.WanderTarget = nearest.At + away * (Person.Radius == 0 ? 2.6f : stand + 0.9f);
                    else if (!close) a.WanderTarget = nearest.At + away * (Person.Radius == 0 ? 1.1f : stand);
                }
                // Outro da matilha na frente: dá a volta e chega por outro lado.
                if (a.Held > 0.2f && !close && Now >= a.BackOffUntil)
                {
                    float2 from = a.Position.xz - mark.xz;
                    math.sincos(math.atan2(from.x, from.y) + ((Ids[index].Index & 1) == 0 ? 0.9f : -0.9f), out float sin, out float cos);
                    a.WanderTarget = mark + new float3(sin, 0f, cos) * (stand + 0.5f);
                }
                else if (close && (huntingStock || a.Kind != WildAnimalKind.Wolf))
                {
                    if (!huntingStock) result.Hurt = nearest.Id;
                    else if ((a.AtPen += Dt) >= 10f) { result.Livestock = victim.Id; a.AtPen = 0; }
                }
            }
            else if (order.Foe)
            {
                a.State = WildAnimalState.Hunt;
                a.WanderTarget = order.Quarry;
                a.NextDecision = 0;
            }
            else if (order.Mode == PredatorOrder.Raid)
            {
                // A hungry pack out at night: straight for its quarry.
                a.State = WildAnimalState.Hunt;
                a.WanderTarget = order.Quarry;
            }
            else if (Now >= a.NextDecision || a.State == WildAnimalState.Hunt)
            {
                a.State = WildAnimalState.Roam;
                a.NextDecision = Now + random.NextFloat(4f, 9f);
                float ang = random.NextFloat(0f, 6.283f);
                float3 origin = a.Position;
                float near = 4f, far = 10f;
                if (order.Mode == PredatorOrder.Home)
                {
                    origin = order.Den;
                    near = Lairs.RestNear; far = FaunaRules.DenRestRadius;
                }
                else if (order.Mode == PredatorOrder.Roam)
                    origin = math.distancesq(order.PackCentre.xz, order.Den.xz) <= order.Range * order.Range ? order.PackCentre : order.Den;
                else if (a.Kind == WildAnimalKind.Bear)
                {
                    if (!math.any(a.Den != 0f)) a.Den = a.Position; // pre-territory save
                    if (math.distancesq(a.Position, a.Den) > 16f * 16f) origin = a.Den;
                }
                else if (a.Kind == WildAnimalKind.Wolf && Wolves > 1)
                    origin = PackCenter;
                a.WanderTarget = origin + new float3(math.cos(ang), 0, math.sin(ang)) * random.NextFloat(near, far);
            }
            // H4-4: o incenso repelente: o lobo não chega a menos de 10 blocos dele (nem morde quem está lá).
            if (a.Kind == WildAnimalKind.Wolf && !a.Tamed)
                for (int k = 0; k < Incense.Length; k++)
                {
                    float3 burn = Incense[k];
                    float reach = Hearth.Voxels.SwampRules.IncenseReach + 0.5f;
                    if (math.distancesq(a.Position.xz, burn.xz) < reach * reach)
                    {
                        float2 out_ = math.normalizesafe(a.Position.xz - burn.xz, new float2(1, 0));
                        a.WanderTarget = new float3(burn.x + out_.x * (reach + 1f), a.Position.y, burn.z + out_.y * (reach + 1f));
                        result.Hurt = Entity.Null;
                    }
                    else if (math.distancesq(a.WanderTarget.xz, burn.xz) < reach * reach)
                    {
                        float2 out_ = math.normalizesafe(a.WanderTarget.xz - burn.xz, math.normalizesafe(a.Position.xz - burn.xz, new float2(1, 0)));
                        a.WanderTarget.xz = burn.xz + out_ * reach;
                    }
                }
            if (order.Mode == PredatorOrder.Leash)
            {
                // A bear never leaves its territory, whatever it is after.
                float2 off = a.WanderTarget.xz - order.Den.xz;
                if (math.lengthsq(off) > order.Range * order.Range)
                    a.WanderTarget.xz = order.Den.xz + math.normalize(off) * order.Range;
            }

            // EXTRA-3: o mascote anda no passo que a conta dele pediu (o da espécie).
            float speed = a.SteerSpeed > 0f ? a.SteerSpeed : order.Mode == PredatorOrder.Hunt && order.Speed > 0f && a.State != WildAnimalState.Flee ? order.Speed : a.State == WildAnimalState.Roam ? card.Calm : card.Pace;
            if (a.Running)
            {
                // A arrancada gasta o fôlego; sem ele, o passo cai.
                speed = a.Winded < 1f ? card.Run : card.Run * HuntRules.WindedPace;
                a.Winded = math.min(1f, a.Winded + Dt / card.Breath);
            }
            else if (a.Winded > 0f) a.Winded = math.max(0f, a.Winded - Dt / (4f * math.max(0.1f, card.Breath)));
            if (a.Prey && a.Running && a.Health <= a.MaxHealth * 0.5f) speed *= card.Prey.HurtTimes;
            float3 delta = a.WanderTarget - a.Position;
            delta.y = 0f;
            float distance = math.length(delta);
            if (distance > 0.25f)
            {
                float step = math.min(distance, speed * Dt);
                float3 next = a.Position + delta / distance * step;
                bool leashed = order.Mode == PredatorOrder.Leash && math.distancesq(next.xz, order.Den.xz) > order.Range * order.Range;
                // X-006: ninguém atravessa o modelo da toca: contorna pelo lado do alvo.
                int3 den = (int3)math.floor(order.Den);
                if (order.Mode != PredatorOrder.None && Lairs.InsideModel(den, (int3)math.floor(next)) && !Lairs.InsideModel(den, (int3)math.floor(a.Position)))
                {
                    float2 outward = math.normalizesafe(a.Position.xz - order.Den.xz, new float2(1f, 0f));
                    var side = new float2(-outward.y, outward.x);
                    if (math.dot(side, delta.xz) < 0f) side = -side;
                    next.xz = a.Position.xz + math.normalize(side + outward * 0.5f) * step;
                    leashed = leashed || Lairs.InsideModel(den, (int3)math.floor(next));
                }
                // H4-3: a cabra-montês sobe degraus de 3, onde aldeão e lobo não sobem.
                int3 ground = default;
                int climb = a.Variant == FaunaVariant.Goat ? MassifFaunaRules.GoatClimb : Nav.MaxClimb;
                bool stands = !leashed && Nav.TryStandNear(ref world, (int2)math.floor(next.xz), (int)math.floor(a.Position.y), climb, out ground);
                // Correndo, desvia do que está na frente em vez de parar nele.
                for (int k = 0; k < 4 && !stands && !leashed && a.Running; k++)
                {
                    float turn = (k % 2 == 0 ? 1f : -1f) * (k < 2 ? 0.9f : 1.7f);
                    math.sincos(turn, out float s, out float c);
                    var bent = new float2(delta.x * c - delta.z * s, delta.x * s + delta.z * c) / distance;
                    next = a.Position + new float3(bent.x, 0f, bent.y) * step;
                    stands = Nav.TryStandNear(ref world, (int2)math.floor(next.xz), (int)math.floor(a.Position.y), climb, out ground);
                    if (stands) delta = new float3(bent.x, 0f, bent.y) * distance;
                }
                if (stands)
                {
                    next.y = ground.y;
                    a.Position = next;
                    a.Moving = true;
                    a.Stride += step * (a.Kind == WildAnimalKind.Rabbit ? 5f : 3.6f);
                    a.Heading = math.atan2(delta.x, delta.z);
                }
                else a.NextDecision = 0;
            }
            // Parado diante de quem enfrenta, ou da presa caída: de frente para ela.
            bool ordered = order.Foe || (order.Mode == PredatorOrder.Hunt && order.Phase == HuntPhase.Eat);
            float3 look = ordered ? order.Look : mark;
            if (!a.Moving && (ordered || (touches && a.State == WildAnimalState.Hunt)) && math.distancesq(look.xz, a.Position.xz) > 0.01f)
                a.Heading = math.atan2(look.x - a.Position.x, look.z - a.Position.z);
            Animals[index] = a;
            Events[index] = result;
        }
    }

    [UpdateInGroup(typeof(SimulationSystemGroup))]
    public partial class WildFaunaSystem : SystemBase
    {
        Random _random = new Random(9187);
        double _nextSpawnCheck, _nextPetThink;

        protected override void OnCreate()
        {
            RequireForUpdate<ColonyBanner>();
            RequireForUpdate<WorldTime>();
            RequireForUpdate<VoxelWorldState>();
        }

        protected override void OnUpdate()
        {
            EntityManager em = EntityManager;
            Entity colony = Colony.Ensure(em);
            float dt = em.GetComponentData<ColonyClock>(colony).DeltaTime(SystemAPI.Time.DeltaTime);
            if (dt <= 0f) return;
            double now = em.GetComponentData<WorldTime>(colony).Seconds;

            if (now >= _nextSpawnCheck)
            {
                _nextSpawnCheck = now + 4.0;
                EnsureLocalFauna(em, colony, SystemAPI.GetSingleton<ColonyBanner>().Cell);
            }

            UpdateAnimals(em, dt, now);
        }

        void EnsureLocalFauna(EntityManager em, Entity colony, int3 banner)
        {
            using var q = em.CreateEntityQuery(typeof(WildAnimal));
            using var all = q.ToEntityArray(Allocator.Temp);
            using var people = em.CreateEntityQuery(typeof(Villager), typeof(VillagerBody));
            using var villagers = people.ToEntityArray(Allocator.Temp);
            var nearby = new System.Collections.Generic.List<float3>();
            foreach (Entity v in villagers)
                if (!em.GetComponentData<Villager>(v).IsTrader && !em.HasComponent<Captive>(v) && !em.HasComponent<Travelling>(v))
                    nearby.Add(em.GetComponentData<VillagerBody>(v).Position);

            int prey = 0;
            var counts = new System.Collections.Generic.Dictionary<int2, int2>();
            foreach (Entity e in all)
            {
                WildAnimal a = em.GetComponentData<WildAnimal>(e);
                if (a.Health <= 0f || a.Tamed) continue;
                if (!a.Prey || a.OfTheForest) continue; // H4-5: os da floresta, a floresta cuida
                bool near = a.Marked || a.Taming; // EXTRA-3: o que alguém vem adotar fica
                foreach (float3 pos in nearby)
                    if (math.distancesq(pos, a.Position) < 45*45) { near = true; break; }
                if (!near) { em.DestroyEntity(e); continue; }
                counts.TryGetValue(a.HomeRegion, out int2 n);
                counts[a.HomeRegion] = n + (a.Kind == WildAnimalKind.Deer ? new int2(0, 1) : new int2(1, 0));
                prey++;
            }

            VoxelReader world = VoxelReader.Create(em);
            var ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            for (int attempt = 0; attempt < 12 && prey < 10 && nearby.Count != 0; attempt++)
            {
                float3 around = nearby[_random.NextInt(nearby.Count)];
                bool deer = _random.NextFloat() < 0.35f;
                var kind = deer ? WildAnimalKind.Deer : WildAnimalKind.Rabbit;
                if (!TrySpot(ref world, around, 28f, kind, ctx, out float3 spot)) continue;
                int2 region = Regions.Of((int2)math.floor(spot.xz));
                var pop = Fauna.Get(em, colony, region);
                counts.TryGetValue(region, out int2 count);
                if (deer ? count.y >= pop.Deer : count.x >= pop.Rabbits) continue;
                counts[region] = count + (deer ? new int2(0, 1) : new int2(1, 0));
                // H4-3: no maciço gelado, o coelho é lebre-das-neves e o cervo, cabra-montês.
                byte variant = MassifFauna.InMassif(em, spot.xz) ? (deer ? FaunaVariant.Goat : FaunaVariant.Snow) : FaunaVariant.Normal;
                Entity body = Spawn(em, region, kind, spot, variant);
                // Its sex by the region's share of females (EXTRA-1 E): not kept animal by animal.
                WildAnimal drawn = em.GetComponentData<WildAnimal>(body);
                drawn.Female = (math.hash(new float4(spot, (float)em.GetComponentData<WorldTime>(colony).Seconds)) & 0xFFFF) / 65536f < pop.FemaleShare(deer);
                em.SetComponentData(body, drawn);
                prey++;
            }
            KeepDens(em, colony, banner, villagers);
        }

        // ------------------------------------------------------------------ dens

        readonly System.Collections.Generic.Dictionary<int, int> _bodies = new System.Collections.Generic.Dictionary<int, int>();

        /// <summary>The dens' animals: the count is kept by the den; a body is given to each where
        /// the ground of the den (or, for a hungry pack out at night, of its quarry) is loaded, and
        /// taken back where the ground is not.</summary>
        void KeepDens(EntityManager em, Entity colony, int3 banner, NativeArray<Entity> villagers)
        {
            WorldTime time = em.GetComponentData<WorldTime>(colony);
            double now = time.Seconds;
            if (!em.HasBuffer<PredatorLair>(colony)) Lairs.Place(em, colony, banner, now);
            VoxelReader world = VoxelReader.Create(em);

            _bodies.Clear();
            using (var q = em.CreateEntityQuery(typeof(WildAnimal)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                {
                    WildAnimal a = em.GetComponentData<WildAnimal>(e);
                    if (a.Lair == 0 || a.Health <= 0f) continue;
                    if (a.Tamed)
                    {
                        // Tamed by the shepherd: no longer one of the pack.
                        Lairs.Lost(em, colony, a.Lair, now);
                        a.Lair = 0;
                        em.SetComponentData(e, a);
                        continue;
                    }
                    if (!a.Marked && !a.Taming && !world.IsLoaded((int3)math.floor(a.Position)))
                    {
                        em.DestroyEntity(e); // still counted by its den
                        continue;
                    }
                    _bodies.TryGetValue(a.Lair, out int n);
                    _bodies[a.Lair] = n + 1;
                }

            bool night = time.IsNight;
            int tonight = Lairs.Night(time) + 1;
            int lairs = Lairs.Of(em, colony).Length;
            for (int i = 0; i < lairs; i++)
            {
                PredatorLair lair = Lairs.Of(em, colony)[i];
                if (lair.Count <= 0 && !Lairs.Reoccupy(ref lair, now)) continue;
                bool loaded = world.IsLoaded(lair.At);
                if (loaded)
                {
                    if (night && lair.Marked && Lairs.BuiltOver(ref world, lair.At)) Lairs.Move(em, colony, ref lair, banner);
                    else if (!lair.Marked && Nav.TryStandNear(ref world, lair.At.xz, lair.At.y, 8, out int3 feet) && !Lairs.BuiltOver(ref world, feet))
                    {
                        lair.At = feet;
                        lair.Marked = true;
                        Lairs.Mark(em, lair);
                    }
                }
                if (!lair.Found)
                    foreach (Entity v in villagers)
                        if (!em.GetComponentData<Villager>(v).IsTrader && !em.HasComponent<Travelling>(v)
                            && math.distancesq(em.GetComponentData<VillagerBody>(v).Position, lair.Centre) <= FaunaRules.DenSeen * FaunaRules.DenSeen)
                        {
                            lair.Found = true;
                            ColonyLog.Post(em, lair.Kind == WildAnimalKind.Bear ? "Toca de urso encontrada." : "Toca de lobos encontrada.", MessageKind.Danger, lair.At);
                            break;
                        }

                lair.Raiding = false;
                if (lair.Kind == WildAnimalKind.Wolf && lair.Hungry && night)
                {
                    if (lair.HowlNight != tonight)
                    {
                        lair.HowlNight = tonight;
                        ColonyLog.Post(em, $"Uivos de lobos {Lairs.Direction(banner, lair.Centre)}.", MessageKind.Danger);
                    }
                    if (Quarry(em, lair, banner, villagers, out float3 quarry)) { lair.Raiding = true; lair.QuarrySeen = true; lair.Quarry = quarry; }
                }
                DynamicBuffer<PredatorLair> dens = Lairs.Of(em, colony);
                dens[i] = lair;

                _bodies.TryGetValue(lair.Id, out int bodies);
                if (bodies > lair.Count) Thin(em, lair.Id, bodies - lair.Count);
                if (bodies >= lair.Count) continue;
                bool place = false;
                int3 from = default;
                // X-006: na toca, nascem diante da boca (para o lado da vila), fora do modelo dela.
                bool atDen = false;
                if (loaded && Nav.TryStandNear(ref world, lair.At.xz + Lairs.MouthDirection(lair.At, banner.xz) * Lairs.MouthCells, lair.At.y, 8, out from)) place = atDen = true;
                else if (lair.Raiding || lair.Hunting) place = EdgeToward(ref world, lair, out from);
                if (!place) continue;
                for (int n = bodies; n < lair.Count; n++)
                {
                    int3 spot = from;
                    bool found = !atDen || !Lairs.InsideModel(lair.At, from);
                    for (int tries = 0; tries < Lairs.SpawnTries; tries++)
                    {
                        int2 offset = new int2(_random.NextInt(-2, 3), _random.NextInt(-2, 3));
                        if (!Nav.TryStandNear(ref world, from.xz + offset, from.y, 3, out int3 near) || (atDen && Lairs.InsideModel(lair.At, near))) continue;
                        spot = near;
                        found = true;
                        break;
                    }
                    if (!found) break; // só lugar dentro da toca agora: tentam no próximo passo
                    Entity body = Spawn(em, Regions.Of(spot.xz), lair.Kind, VillagerBody.Centre(spot), lair.Variant);
                    WildAnimal a = em.GetComponentData<WildAnimal>(body);
                    a.Lair = lair.Id;
                    a.Den = lair.Centre;
                    a.Coat = WildCoats.Of(em, lair.Kind, lair.Variant, new int2(lair.Id, 0x1A1), a.Position);
                    // A den's bear is a sow or a boar (half the dens each); a wolf's sex is not shown.
                    // (Drawn from a hash, so the den's other draws stay as they were.)
                    a.Female = lair.Kind == WildAnimalKind.Bear ? (math.hash(new int2(lair.Id, 0x5011)) & 1) == 0 : (math.hash(new int3(lair.Id, n, (int)now)) & 1) == 0;
                    em.SetComponentData(body, a);
                }
            }
        }

        /// <summary>A pack that shrank by hunger: its extra bodies go.</summary>
        static void Thin(EntityManager em, int lair, int extra)
        {
            using var q = em.CreateEntityQuery(typeof(WildAnimal));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                if (extra <= 0) return;
                WildAnimal a = em.GetComponentData<WildAnimal>(e);
                if (a.Lair != lair || a.Tamed || a.Health <= 0f) continue;
                em.DestroyEntity(e);
                extra--;
            }
        }

        /// <summary>A hungry pack's quarry, within reach of its den: the nearest farm animal outside
        /// a closed pen; failing that, the nearest villager alone far enough from the banner.</summary>
        bool Quarry(EntityManager em, in PredatorLair lair, int3 banner, NativeArray<Entity> villagers, out float3 quarry)
        {
            quarry = default;
            float best = FaunaRules.HungryReach * FaunaRules.HungryReach;
            bool found = false;
            float3 den = lair.Centre;
            var pens = new System.Collections.Generic.Dictionary<Entity, bool>();
            using (var q = em.CreateEntityQuery(typeof(Animal)))
            using (var stock = q.ToComponentDataArray<Animal>(Allocator.Temp))
                foreach (Animal s in stock)
                {
                    float d = math.distancesq(s.Position.xz, den.xz);
                    if (d >= best) continue;
                    bool closed;
                    if (s.Pen == Entity.Null || !pens.TryGetValue(s.Pen, out closed))
                    {
                        closed = Lairs.PenClosed(em, (int3)math.floor(s.Position));
                        if (s.Pen != Entity.Null) pens[s.Pen] = closed;
                    }
                    if (closed) continue;
                    best = d; quarry = s.Position; found = true;
                }
            if (found) return true;
            best = FaunaRules.HungryReach * FaunaRules.HungryReach;
            float lone = FaunaRules.LoneFromBanner * FaunaRules.LoneFromBanner, alone = FaunaRules.AloneRadius * FaunaRules.AloneRadius;
            foreach (Entity v in villagers)
            {
                if (em.GetComponentData<Villager>(v).IsTrader || em.HasComponent<Captive>(v) || em.HasComponent<KnockedOut>(v) || em.HasComponent<Travelling>(v)) continue;
                float3 at = em.GetComponentData<VillagerBody>(v).Position;
                float d = math.distancesq(at.xz, den.xz);
                if (d >= best || math.distancesq(at.xz, (float2)banner.xz) <= lone) continue;
                bool company = false;
                foreach (Entity o in villagers)
                    if (o != v && !em.HasComponent<Travelling>(o) && math.distancesq(em.GetComponentData<VillagerBody>(o).Position, at) <= alone) { company = true; break; }
                if (company) continue;
                best = d; quarry = at; found = true;
            }
            return found;
        }

        /// <summary>Where a pack whose den lies in unloaded ground comes into the loaded ground, on
        /// its way from the den to its quarry.</summary>
        static bool EdgeToward(ref VoxelReader world, in PredatorLair lair, out int3 feet)
        {
            feet = default;
            float3 from = lair.Centre;
            float2 way = lair.Quarry.xz - from.xz;
            float length = math.length(way);
            if (length < 1f) return false;
            float2 dir = way / length;
            for (float t = 0f; t < length; t += 2f)
            {
                int2 column = (int2)math.floor(from.xz + dir * t);
                int y = (int)math.floor(math.lerp(from.y, lair.Quarry.y, t / length));
                if (!world.IsLoaded(new int3(column.x, y, column.y))) continue;
                if (Nav.TryStandNear(ref world, column, y, 16, out feet)) return true;
            }
            return false;
        }

        /// <summary>
        /// Where an animal of a kind turns up: of a few grassy spots around, the one its habitat
        /// suits best. Rabbits keep to the open meadows by the woods (cover a hop away); deer to the
        /// woods' edge and the water's margin, where most wild things are found (the edge effect).
        /// </summary>
        bool TrySpot(ref VoxelReader reader, float3 around, float radius, WildAnimalKind kind, in TerrainContext ctx, out float3 spot)
        {
            spot = default;
            float best = -1f;
            for (int attempt = 0; attempt < 8; attempt++)
            {
                float2 offset = _random.NextFloat2Direction() * _random.NextFloat(8f, radius);
                var column = new int2((int)math.floor(around.x + offset.x), (int)math.floor(around.z + offset.y));
                if (!Hearth.Village.Nav.TryStandNear(ref reader, column, (int)around.y, 14, out int3 feet)
                    || reader.IsSolid(feet) || !(reader.Block(feet - new int3(0, 1, 0)) is BlockIds.Grass or BlockIds.GrassDark or BlockIds.ColdGrass or BlockIds.Snow or BlockIds.Moss))
                    continue;
                float fit = Habitat(kind, feet.xz, ctx);
                fit += _random.NextFloat(0f, 0.25f); // not always the very best spot
                if (fit > best) { best = fit; spot = new float3(feet.x + 0.5f, feet.y, feet.z + 0.5f); }
            }
            return best >= 0.15f;
        }

        /// <summary>How well a place suits a kind, 0..1.</summary>
        static float Habitat(WildAnimalKind kind, int2 at, in TerrainContext ctx)
        {
            float forest = Flora.ForestAt(at, ctx);
            float water = TerrainGenerator.Column(at.x, at.y, ctx).Riparian / 255f;
            if (kind == WildAnimalKind.Rabbit)
                return math.saturate(1f - math.abs(forest + 0.15f) * 2.2f) * 0.85f + 0.15f * (1f - water); // the meadow by the woods
            float edge = math.saturate(1f - math.abs(forest - 0.15f) * 3f);                                 // the woods' edge
            return math.max(edge, water * 0.9f);                                                              // or the water's margin
        }

        public static Entity Spawn(EntityManager em, int2 region, WildAnimalKind kind, float3 at, float heading, byte variant = FaunaVariant.Normal)
        {
            float hp = Beasts.Health(kind, variant);
            Entity e = em.CreateEntity(typeof(WildAnimal));
            em.SetName(e, kind.ToString());
            em.SetComponentData(e, new WildAnimal
            {
                Kind = kind,
                Variant = variant,
                State = WildAnimalState.Roam,
                Position = at,
                Health = hp,
                MaxHealth = hp,
                HomeRegion = region,
                Coat = WildCoats.Of(em, kind, variant, region, at),
                WanderTarget = at, Den = at,
                Heading = heading,
            });
            return e;
        }

        Entity Spawn(EntityManager em, int2 region, WildAnimalKind kind, float3 at, byte variant = FaunaVariant.Normal) => Spawn(em, region, kind, at, _random.NextFloat(0f, 6.283f), variant);

        /// <summary>Each animal's den order: a bear held to its territory; a pack roaming its own,
        /// resting at the den at night, or out after its quarry on a hungry night.</summary>
        static NativeArray<PredatorOrder> Orders(EntityManager em, NativeArray<WildAnimal> animals)
        {
            var orders = new NativeArray<PredatorOrder>(animals.Length, Allocator.TempJob);
            Entity colony = Colony.Ensure(em);
            if (!em.HasBuffer<PredatorLair>(colony)) return orders;
            DynamicBuffer<PredatorLair> lairs = em.GetBuffer<PredatorLair>(colony);
            if (lairs.Length == 0) return orders;
            bool night = em.GetComponentData<WorldTime>(colony).IsNight;
            var centres = new System.Collections.Generic.Dictionary<int, float4>();
            foreach (WildAnimal a in animals)
                if (a.Lair != 0 && !a.Tamed && a.Health > 0f)
                {
                    centres.TryGetValue(a.Lair, out float4 sum);
                    centres[a.Lair] = sum + new float4(a.Position, 1f);
                }
            for (int i = 0; i < animals.Length; i++)
            {
                WildAnimal a = animals[i];
                if (a.Lair == 0 || a.Tamed) continue;
                PredatorLair lair = default;
                bool found = false;
                foreach (PredatorLair l in lairs) if (l.Id == a.Lair) { lair = l; found = true; break; }
                if (!found) continue;
                centres.TryGetValue(a.Lair, out float4 c);
                var order = new PredatorOrder
                {
                    Den = lair.Centre, Range = lair.Territory, Quarry = lair.Quarry,
                    PackCentre = c.w > 0f ? c.xyz / c.w : a.Position,
                };
                if (lair.Kind == WildAnimalKind.Bear) order.Mode = PredatorOrder.Leash;
                else if (lair.Raiding) order.Mode = PredatorOrder.Raid;
                else if (night && !lair.Hungry) order.Mode = PredatorOrder.Home;
                else order.Mode = PredatorOrder.Roam;
                orders[i] = order;
            }
            return orders;
        }

        void UpdateAnimals(EntityManager em, float dt, double now)
        {
            using var q = em.CreateEntityQuery(typeof(WildAnimal));
            if (q.IsEmpty) return;
            using var entities = q.ToEntityArray(Allocator.TempJob);

            using var people = em.CreateEntityQuery(typeof(Villager));
            using var stock = em.CreateEntityQuery(typeof(Animal));
            using var flock = new NativeParallelMultiHashMap<int2, FaunaContact>(math.max(1, stock.CalculateEntityCount()), Allocator.TempJob);
            using var snapshot = q.ToComponentDataArray<WildAnimal>(Allocator.TempJob);
            var animals = snapshot;
            using var grid = new NativeParallelMultiHashMap<int2, FaunaContact>(math.max(1, people.CalculateEntityCount() + animals.Length * 2), Allocator.TempJob);
            int wolves = 0;
            float3 center = default;
            NativeArray<BeastCard> cards = Beasts.Table;
            float rate = CombatClock.Rate(em);
            Entity colony = Colony.Ensure(em);
            ThinkHunts(em, colony, entities, animals, em.GetComponentData<WorldTime>(colony), now / rate, dt);
            ThinkFoes(em, colony, entities, animals, now / rate);
            using var orders = Orders(em, animals);
            HuntOrders(entities, animals, orders);
            FoeOrders(em, entities, animals, orders);
            // In spring a sow walks with her cub, and is the fiercer for it.
            bool spring = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Season == Season.Spring;
            for (int i = 0; i < animals.Length; i++)
            {
                var a = animals[i];
                // Quem é presa percebe a fera (a que corre, de mais longe) e o bando que já foge.
                if (a.Prey) { if (a.Scared && a.Health > 0f) grid.Add(FaunaContact.Cell(a.Position), new FaunaContact { Id = entities[i], At = a.Position, Alarm = true, Dir = new float2(math.sin(a.Heading), math.cos(a.Heading)) }); }
                else if (!a.Tamed && a.Health > 0f) grid.Add(FaunaContact.Cell(a.Position), new FaunaContact { Id = entities[i], At = a.Position, Beast = (byte)(a.Running || a.State == WildAnimalState.Hunt ? 2 : 1) });
                if (a.Kind == WildAnimalKind.Bear) { a.Cub = a.Female && spring && !a.Tamed; animals[i] = a; continue; }
                if (a.Kind != WildAnimalKind.Wolf || a.Health <= 0 || a.Pet != 0) continue; // EXTRA-3: o lobo-mascote anda pela conta do mascote
                if (!a.Tamed) { if (a.Lair == 0) { wolves++; center += a.Position; } continue; }
                grid.Add(FaunaContact.Cell(a.Position), new FaunaContact { At = a.Position, Watchdog = true });
                // Rebuild the path once for a newly trained wolf or after loading a save.
                if (!em.HasBuffer<PatrolStep>(entities[i]) && math.distancesq(a.Position, a.Den) > 36f)
                {
                    if (WolfTraining.Patrol(em, entities[i], (int3)math.floor(a.Den)))
                        a = em.GetComponentData<WildAnimal>(entities[i]);
                    else em.AddBuffer<PatrolStep>(entities[i]);
                }
                a.FollowingRoute = false;
                if (em.HasBuffer<PatrolStep>(entities[i]))
                {
                    var route = em.GetBuffer<PatrolStep>(entities[i]);
                    while (route.Length > 0)
                    {
                        var next = VillagerBody.Centre(route[route.Length - 1].Cell);
                        if (math.distancesq(a.Position.xz, next.xz) > .07f)
                        {
                            a.FollowingRoute = true;
                            a.WanderTarget = next;
                            break;
                        }
                        route.RemoveAt(route.Length - 1);
                    }
                }
                animals[i] = a;
            }
            // EXTRA-3: os mascotes (o dono, a cama, o caminho; a conta de cada um a cada segundo).
            bool think = now >= _nextPetThink;
            if (think) _nextPetThink = now + PetRules.ThinkEvery;
            VoxelReader petWorld = VoxelReader.Create(em);
            if (think) Pets.Think(em, entities, animals, now, ref petWorld);
            em.CompleteDependencyBeforeRO<VillagerBody>();
            em.CompleteDependencyBeforeRW<PatrolStep>();
            Pets.Steer(entities, animals, GetComponentLookup<VillagerBody>(true), GetBufferLookup<PatrolStep>());
            GuardWolves.Steer(em, animals);
            using var events = new NativeArray<FaunaContactResult>(animals.Length, Allocator.TempJob);
            var view = VoxelReader.Create(em).ForJobs(GetBufferLookup<VoxelCell>(true));
            JobHandle indexed = new IndexVillagersJob { Weapons = ItemSheets.Weapons, Grid = grid.AsParallelWriter(), Effects = GetComponentLookup<PotionEffect>(true), Gear = GetComponentLookup<Equipment>(true), Worn = GetBufferLookup<Piece>(true) }.ScheduleParallel(Dependency);
            JobHandle livestock = stock.IsEmpty ? Dependency :
                new IndexLivestockJob { Grid = flock.AsParallelWriter() }.ScheduleParallel(Dependency);
            // EXTRA-3: o mascote que é presa é alvo do lobo selvagem como bicho de cercado.
            for (int i = 0; i < animals.Length; i++)
            {
                WildAnimal p = animals[i];
                if (!Pets.IsPet(p) || p.Aboard || PetRules.Of(p.Pet)?.Prey != true) continue;
                livestock.Complete();
                flock.Add(FaunaContact.Cell(p.Position), new FaunaContact { Id = entities[i], At = p.Position });
            }
            using var incense = Hearth.Village.Incense.Burning(em, now, Allocator.TempJob); // H4-4
            new WildMovementJob
            {
                Ids = entities, Orders = orders, Grid = grid, Animals = animals, Flock = flock, Wolves = wolves, PackCenter = center / math.max(1, wolves), Events = events,
                Terrain = view, Cards = cards, Person = World.GetExistingSystemManaged<BodySpaceSystem>() == null ? default : CombatBodies.Table.Villager, Rate = rate, Dt = dt, Now = now, Seed = _random.NextUInt(), Incense = incense,
            }.Schedule(animals.Length, 4, JobHandle.CombineDependencies(indexed, livestock)).Complete();
            // The guard wolves' fights, and the oxen that butt the wolves at them (EXTRA-1 C and D).
            GuardWolves.Fight(em, animals, dt);
            GuardWolves.OxenFightBack(em, animals, dt);
            HuntBites(entities, animals, now, rate);
            FoeBlows(em, entities, animals, dt, now, rate);

            // Resolve competing claims in one place. Two wolves cannot take the same sheep twice.
            System.Collections.Generic.List<Entity> carried = null;
            for (int i = 0; i < entities.Length; i++)
            {
                Entity e = entities[i];
                WildAnimal a = animals[i];
                int3 at = (int3)math.floor(a.Position);
                if (a.Health <= 0f)
                {
                    if (TakenByAPack(em, colony, e, a, entities, animals, now / rate)) { em.DestroyEntity(e); continue; }
                    if (a.Lair != 0) Lairs.Lost(em, Colony.Ensure(em), a.Lair, now);
                    if (a.Pet != 0 && a.Tamed) Pets.Died(em, a, at);
                    else if (a.Tamed) GuardWolves.Died(em, a, at);
                    else if (!a.Prey || a.OfTheForest || Fauna.Take(em, Colony.Ensure(em), a.HomeRegion, a.Kind == WildAnimalKind.Deer, a.Female))
                    {
                        if (a.Meat > a.Eaten) StockpileOps.Drop(em, Item.Meat, a.Meat - a.Eaten, at); // EXTRA-3: o que os lobos do caçador comeram
                        if (a.Hides > 0) StockpileOps.Drop(em, a.HideItem, a.Hides, at); // H4-5: couro do javali, galhada do cervo-branco
                        if (a.Pelts > 0) StockpileOps.Drop(em, a.Pelt, a.Pelts, at); // H4-3
                    }
                    if (!a.Tamed) AncientForests.AnimalKilled(em, a.Kind, a.Position); // H4-5: caçar dentro da floresta
                    em.DestroyEntity(e);
                    continue;
                }
                em.SetComponentData(e, a);
                var ev = events[i];
                if (ev.Warn) ColonyLog.Post(em, "Lobo perto do rebanho. Envie um pastor ou um guarda.", MessageKind.Danger, at);
                // A grown ox is not carried off: it fights (OxenFightBack).
                if (ev.Livestock != Entity.Null && em.HasComponent<Animal>(ev.Livestock) && !GuardWolves.StandsItsGround(em, ev.Livestock))
                {
                    Animal taken = em.GetComponentData<Animal>(ev.Livestock);
                    if (a.Lair != 0) Lairs.Fed(em, Colony.Ensure(em), a.Lair);
                    if (taken.Plough) Ploughing.Release(em, ev.Livestock);
                    em.DestroyEntity(ev.Livestock);
                    ColonyLog.Post(em, $"Um lobo levou {AnimalSheets.Of(taken.Kind).NounOf(taken).A}.", MessageKind.Danger, at);
                    HerdNames.Gone(em, taken.KeeperId, taken.Name, killed: true, at);
                }
                else if (ev.Livestock != Entity.Null && em.HasComponent<WildAnimal>(ev.Livestock))
                {
                    // EXTRA-3: um lobo levou um mascote (depois do laço: a entidade pode vir mais adiante).
                    if (a.Lair != 0) Lairs.Fed(em, Colony.Ensure(em), a.Lair);
                    carried ??= new System.Collections.Generic.List<Entity>();
                    carried.Add(ev.Livestock);
                }
                Entity v = ev.Hurt;
                if (v == Entity.Null || em.HasComponent<KnockedOut>(v)) continue;
                VillagerNeeds n = em.GetComponentData<VillagerNeeds>(v);
                var who = em.GetComponentData<Villager>(v);
                bool boar = a.Kind == WildAnimalKind.MossBoar;
                bool bear = a.Kind == WildAnimalKind.Bear || boar;
                Defense.WarnVictim(em, v, a.Position, boar ? "um javali-de-musgo" : a.Variant == FaunaVariant.Giant ? "o urso-gigante" : bear ? "um urso" : "um lobo", now);
                BeastCard card = cards[Beasts.IndexOf(a.Kind, a.Variant)];
                Blow blow = card.Blow(dt);
                if (!Professions.Fights(who.Profession) && who.Profession != Profession.Trapper && Defense.FacesThreat(em, v))
                {
                    a.Health -= 0.65f * blow.Weight;
                    em.SetComponentData(e, a);
                }
                CombatNumbers him = CombatVillagers.NumbersOf(em, v);
                him.Exposure = Defense.Exposure(em, v, now);
                n.Health = CombatMath.PersonAfter(n.Health, CombatMath.Resolve(card.Numbers, him, blow).Share, 0.1f, false, out bool falls);
                em.SetComponentData(v, n);
                if (falls) Defense.KnockDown(em, v, now);
            }
            if (carried != null) foreach (Entity pet in carried) Pets.CarriedOff(em, pet);
        }
    }
}
