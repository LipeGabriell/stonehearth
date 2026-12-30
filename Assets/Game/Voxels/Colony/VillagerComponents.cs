using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    public struct Villager : IComponentData
    {
        public FixedString32Bytes Name;
        public int Id;
        public int PatrolGroup, PatrolNext;
        public bool NightDuty, AlwaysDuty;
        public Profession Profession;
        public int Experience;
        /// <summary>Seed for the attributes (and, without a Face, the looks).</summary>
        public uint Look;
        /// <summary>The looks as chosen (Appearance); 0 to derive them from Look.</summary>
        public uint Face;
        /// <summary>What to draw them with: the face if they have one, else the look.</summary>
        public uint VisualLook => Face != 0 ? Face : Look;
        /// <summary>General work the player allows this villager to take.</summary>
        public bool CanHaul;
        public bool CanBuild;
        /// <summary>Work the player turned off for this villager (bits of WorkKind; 0 in older saves means all enabled).</summary>
        public byte WorkOff;
        /// <summary>A visiting trader, not a member of the colony.</summary>
        public bool IsTrader;
        /// <summary>A specialist the player let retire: only leisure from now on, and a little lift
        /// for whoever still works their trade.</summary>
        public bool Retired;
        /// <summary>Carries a lantern: at night the work goes at the day's pace anywhere.</summary>
        public bool Lantern, IronSword;
        public Trait Trait;
        public FamilyTrait Lineage;
        /// <summary>Both parents had the same tradition: its bonus is the strong one (H3-4).</summary>
        [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.U1)]
        public bool StrongLineage;
        public VillagerMerit Merit;
        /// <summary>Titles earned (a bit per DeedKind): each one a bonus at its work (H3-4).</summary>
        public ushort Titles;
        /// <summary>What happened to them (at most MarkRules.Most at a time).</summary>
        public VillagerMark Marks;
        /// <summary>Mind, body and spirit, and the attributes that come from them.</summary>
        public VillagerStats Stats;
    }

    /// <summary>
    /// What a villager is made of: three main stats (mind, body, spirit) and eight attributes
    /// worked out from them, each 10 x its main stat plus a bonus rolled at birth (1 to 9; speed
    /// is 77 + 3 x body plus 0 to 5). Mind helps crafters, body workers, farmers and fighters,
    /// spirit herders and healers (the classic hearth-game scheme).
    /// </summary>
    public struct VillagerStats
    {
        public byte Mind, Body, Spirit;
        /// <summary>Rolled bonuses, one per attribute, in <see cref="Attribute"/> order.</summary>
        public byte DiligenceBonus, CuriosityBonus, MuscleBonus, SpeedBonus, StaminaBonus, CourageBonus, WillpowerBonus, CompassionBonus;

        public const int Count = 3;
        public const int MaxMain = 6;

        // ---- main stats

        public int this[int i] => i switch { 0 => Mind, 1 => Body, _ => Spirit };

        public static string Name(int i) => i switch { 0 => "Mente", 1 => "Corpo", _ => "Espírito" };

        public static string Effect(int i) => i switch
        {
            0 => "acelera a fabricação de itens e influencia a aptidão de carpinteiros, cozinheiros e tecelões",
            1 => "acelera a construção e o trabalho no campo; também influencia a aptidão de vários ofícios físicos",
            _ => "influencia a aptidão de pescadores, pastores e curandeiros",
        };

        // ---- attributes

        public enum Attribute { Diligence, Curiosity, Muscle, Speed, Stamina, Courage, Willpower, Compassion }
        public const int AttributeCount = 8;

        public int Diligence => 10 * Mind + DiligenceBonus;
        public int Curiosity => 10 * Mind + CuriosityBonus;
        public int Muscle => 10 * Body + MuscleBonus;
        public int Speed => 77 + 3 * Body + SpeedBonus;
        public int Stamina => 10 * Body + StaminaBonus;
        public int Courage => 10 * Spirit + CourageBonus;
        public int Willpower => 10 * Spirit + WillpowerBonus;
        public int Compassion => 10 * Spirit + CompassionBonus;

        public int Value(Attribute a) => a switch
        {
            Attribute.Diligence => Diligence,
            Attribute.Curiosity => Curiosity,
            Attribute.Muscle => Muscle,
            Attribute.Speed => Speed,
            Attribute.Stamina => Stamina,
            Attribute.Courage => Courage,
            Attribute.Willpower => Willpower,
            _ => Compassion,
        };

        public static string Name(Attribute a) => a switch
        {
            Attribute.Diligence => "Diligência",
            Attribute.Curiosity => "Curiosidade",
            Attribute.Muscle => "Músculo",
            Attribute.Speed => "Velocidade",
            Attribute.Stamina => "Resistência",
            Attribute.Courage => "Coragem",
            Attribute.Willpower => "Força de vontade",
            _ => "Compaixão",
        };

        /// <summary>Main stat an attribute comes from (0 mind, 1 body, 2 spirit).</summary>
        public static int MainOf(Attribute a) => a <= Attribute.Curiosity ? 0 : a <= Attribute.Stamina ? 1 : 2;

        public static string Effect(Attribute a) => a switch
        {
            Attribute.Diligence => "recupera energia mais rápido enquanto dorme",
            Attribute.Curiosity => "dá chance de ganhar 1 ponto de experiência extra ao aprender",
            Attribute.Muscle => "aumenta o ritmo ao cortar árvores, minerar e carregar itens",
            Attribute.Speed => "muda a velocidade ao andar; 90 pontos é o ritmo normal",
            Attribute.Stamina => "cada ponto vale 1 ponto de vida máxima",
            Attribute.Courage => "faz lutadores recuarem só quando estão mais feridos",
            Attribute.Willpower => "aumenta o ritmo de recuperação da vida",
            _ => "influencia a aptidão de cozinheiros, pastores e curandeiros e a escolha do prefeito",
        };

        /// <summary>
        /// Stats a villager is born with, fixed by their looks seed: the three main stats get
        /// 1 each plus 10 more points dealt at random (at most 6 in one), so everyone has a
        /// strength and the total stays fair; every attribute gets its own 1..9 bonus (speed 0..5).
        /// </summary>
        /// <summary>Main stat by index (0 mind, 1 body, 2 spirit).</summary>
        public void SetMain(int i, int value)
        {
            byte b = (byte)math.clamp(value, 1, MaxMain);
            if (i == 0) Mind = b; else if (i == 1) Body = b; else Spirit = b;
        }

        public static VillagerStats FromLook(uint look)
        {
            var random = new Random(look * 2654435761u + 97u | 1);
            var main = new int3(1);
            for (int dealt = 0; dealt < 10;)
            {
                int i = random.NextInt(3);
                if (main[i] >= MaxMain) continue;
                main[i]++;
                dealt++;
            }
            byte Bonus() => (byte)random.NextInt(1, 10);
            return new VillagerStats
            {
                Mind = (byte)main.x,
                Body = (byte)main.y,
                Spirit = (byte)main.z,
                DiligenceBonus = Bonus(),
                CuriosityBonus = Bonus(),
                MuscleBonus = Bonus(),
                SpeedBonus = (byte)random.NextInt(0, 6),
                StaminaBonus = Bonus(),
                CourageBonus = Bonus(),
                WillpowerBonus = Bonus(),
                CompassionBonus = Bonus(),
            };
        }

        // ---- effects (an average villager, main stats around 3, gets 1.0 everywhere)

        /// <summary>Speed multiplier from an attribute: 35 (average) is 1.0, 69 about 1.17, 11 about 0.88.</summary>
        public static float FromAttribute(int value) => 0.825f + 0.005f * value;

        /// <summary>Speed multiplier from a main stat: 3 is 1.0, 6 is 1.15, 1 is 0.9.</summary>
        public static float FromMain(int value) => 0.85f + 0.05f * value;

        /// <summary>Walking speed multiplier: Speed / 90 (90 is about average).</summary>
        public float WalkFactor => Speed / 90f;

        /// <summary>How fast rest refills energy: from diligence.</summary>
        public float RestFactor => FromAttribute(Diligence);

        /// <summary>How fast health mends: from willpower.</summary>
        public float MendFactor => FromAttribute(Willpower);

        /// <summary>Hit points at full health: one per point of stamina.</summary>
        public int MaxHealth => math.max(1, Stamina);

        /// <summary>The stat a task leans on, as a work speed multiplier.</summary>
        public float ForTask(TaskKind kind) => kind switch
        {
            TaskKind.Chop or TaskKind.Mine or TaskKind.Haul => FromAttribute(Muscle),
            TaskKind.Build or TaskKind.Scaffold or TaskKind.TakeDown or TaskKind.BuildFire => FromMain(Body),
            TaskKind.Till or TaskKind.Plant or TaskKind.Harvest or TaskKind.Forage => FromMain(Body),
            TaskKind.Craft or TaskKind.BuildObject => FromMain(Mind),
            _ => 1f,
        };

        /// <summary>Chance (0..1) that a bit of experience comes with one more: curiosity / 100.</summary>
        public float BonusExperienceChance => math.saturate(Curiosity / 100f);

        /// <summary>How well suited someone is to a profession.</summary>
        public float Aptitude(Profession p) => p switch
        {
            Profession.Farmer => Body * 10 + Stamina * 0.3f + Willpower * 0.2f,
            Profession.Carpenter => Mind * 10 + Diligence * 0.3f + Curiosity * 0.2f,
            Profession.Cook => Mind * 10 + Curiosity * 0.3f + Compassion * 0.2f,
            Profession.Smith => Body * 10 + Muscle * 0.3f + Willpower * 0.2f,
            Profession.Mason => Body * 10 + Diligence * 0.3f + Stamina * 0.2f,
            Profession.Fisher => Spirit * 10 + Willpower * 0.3f + Curiosity * 0.2f,
            Profession.Shepherd => Spirit * 10 + Compassion * 0.3f + Stamina * 0.2f,
            Profession.Trapper => Body * 10 + Curiosity * 0.3f + Stamina * 0.2f,
            Profession.Guard => Body * 10 + Courage * 0.4f + Muscle * 0.2f,
            Profession.Archer => Body * 10 + Courage * 0.3f + Curiosity * 0.2f,
            Profession.Knight => Body * 10 + Courage * 0.4f + Stamina * 0.3f,
            Profession.Healer => Spirit * 10 + Compassion * 0.5f,
            Profession.Cartographer => Mind * 10 + Curiosity * 0.5f,
            Profession.Weaver => Mind * 10 + Diligence * 0.4f + Compassion * 0.1f,
            Profession.Bard => Spirit * 10 + Compassion * 0.3f + Curiosity * 0.2f,
            Profession.Tanner => Body * 10 + Diligence * 0.3f + Stamina * 0.2f,
            Profession.Engineer => Mind * 10 + Diligence * 0.3f + Courage * 0.2f,
            Profession.Alchemist => Mind * 10 + Curiosity * 0.3f + Diligence * 0.2f,
            Profession.Druid => 0f, // H4-5: não se escolhe por aptidão
            _ => 0f,
        };

        /// <summary>The profession these stats suit best.</summary>
        public Profession BestProfession()
        {
            Profession best = Profession.Farmer;
            for (int p = 1; p < Professions.Count; p++)
                if (Professions.Selectable((Profession)p) && Aptitude((Profession)p) > Aptitude(best)) best = (Profession)p;
            return best;
        }
    }

    /// <summary>A gentle personality trait: small bonuses and quirks, never crises (notebook rule).</summary>
    public enum Trait : byte
    {
        None,
        Diligent,
        Hearty,
        Sleepyhead,
        Cheerful,
        Nimble,
        GreenThumb,
        // Saved as their number: new ones at the end.
        Loner,
        EarlyRiser,
        Glutton,
        NatureLover,
        Artist,
        Timid,
    }

    public static class Traits
    {
        public const int Count = 13;

        public static string Name(Trait t) => t switch
        {
            Trait.Diligent => "Caprichoso",
            Trait.Hearty => "Bom de garfo",
            Trait.Sleepyhead => "Dorminhoco",
            Trait.Cheerful => "Alegre",
            Trait.Nimble => "Ligeiro",
            Trait.GreenThumb => "Mão verde",
            Trait.Loner => "Solitário",
            Trait.EarlyRiser => "Madrugador",
            Trait.Glutton => "Glutão",
            Trait.NatureLover => "Amante da natureza",
            Trait.Artist => "Artista",
            Trait.Timid => "Medroso",
            _ => "Tranquilo",
        };

        public static string Description(Trait t) => t switch
        {
            Trait.Diligent => "trabalha 15% mais rápido",
            Trait.Hearty => "sente fome 25% mais devagar",
            Trait.Sleepyhead => "cansa 25% mais rápido, mas recupera energia ao dormir 30% mais rápido",
            Trait.Cheerful => "mantém o ânimo um pouco mais alto",
            Trait.Nimble => "anda 20% mais rápido",
            Trait.GreenThumb => "planta e colhe 2 vezes mais rápido",
            Trait.Loner => "fica mais animado quando passa um tempo sozinho",
            Trait.EarlyRiser => "dorme e acorda mais cedo",
            Trait.Glutton => "gosta muito de pão e fica mais animado ao comê-lo",
            Trait.NatureLover => "fica mais animado ao trabalhar ao ar livre, perto de plantas e árvores",
            Trait.Artist => "a beleza do quarto conta 50% mais para o ânimo",
            Trait.Timid => "à noite, fica mais animado quando está perto da fogueira",
            _ => "sem manias",
        };
    }

    /// <summary>0..1 each; 1 is full / rested / happy.</summary>
    public struct VillagerNeeds : IComponentData
    {
        public float Food;
        public float Energy;
        /// <summary>What the villager's thoughts add up to (Thoughts.Mood), kept here for quick reading.</summary>
        public float Mood;
        /// <summary>0..1. Falls while starving or exhausted, mends with food and sleep (faster with
        /// vigour). Never lethal: a weak villager just works and walks slowly.</summary>
        public float Health;
    }

    /// <summary>Pelo caminho traçado; direto, um passo de cada vez, junto do inimigo; ou parado atrás de alguém.</summary>
    public enum VillagerGait : byte { Path, Stepping, Waiting }

    /// <summary>Where the villager is: feet position in world units (voxel centre at +0.5 on x and z).</summary>
    public struct VillagerBody : IComponentData
    {
        public float3 Position;
        public float Heading;
        /// <summary>Walking animation phase.</summary>
        public float Walk;
        public double ThreatUntil;
        public double GuardUntil;
        public bool Sleeping;
        public bool Working;
        /// <summary>Como anda na luta (sem caminho traçado), para o desenho; e há quantos segundos quer andar e tem alguém na frente (BodySpace). Não vão ao save.</summary>
        public VillagerGait Gait;
        public float Held;
        /// <summary>Quanto o desenho ainda está abaixo (negativo) ou acima do degrau em que ele já pisa.</summary>
        public float Rise;
        /// <summary>O gesto da esquiva em curso e quando começou, para o desenho. Não vai ao save.</summary>
        public Hearth.Fighting.DodgePose Dodge;
        public double DodgeAt;

        public int3 Feet => (int3)math.floor(Position + new float3(0f, 0.01f, 0f));

        public static float3 Centre(int3 feet) => new float3(feet.x + 0.5f, feet.y, feet.z + 0.5f);
    }

    public enum TaskKind : byte
    {
        None,
        Wander,
        Eat,
        Sleep,
        Haul,
        Build,
        Scaffold,
        TakeDown,
        Mine,
        Chop,
        Forage,
        Till,
        Plant,
        Harvest,
        Craft,
        BuildObject,
        TakeProfession,
        Visit,
        /// <summary>Opening or shutting a window (Index 1 opens, 0 shuts).</summary>
        Shutter,
        /// <summary>Moving items from one stockpile to a better one (higher priority, or one that
        /// takes them when the first no longer does). Entity: the source pile; Index: its slot.</summary>
        Restock,
        /// <summary>Fetching a wheelbarrow from the stock to haul with.</summary>
        TakeCart,
        /// <summary>Taking a bite along before going back to work far from the stock.</summary>
        TakeLunch,
        /// <summary>Free time: Index is the activity (Leisure.Chat, Campfire, Stretch, GiveFruit),
        /// Entity the partner when there is one.</summary>
        Leisure,
        /// <summary>Practising the trade at a training dummy or an apprentice's bench (Entity).</summary>
        Train,
        /// <summary>Waiting out a storm under a roof (Target the covered cell).</summary>
        Shelter,
        /// <summary>Planting a sapling at a marked spot (Target the spot).</summary>
        PlantTree,
        /// <summary>Fishing from the bank (Target the water voxel, the walk ends beside it).</summary>
        Fish,
        /// <summary>Gathering honey and wax from a beehive (Entity).</summary>
        GatherHoney,
        /// <summary>A villager with a cold drinks herbal tea from the stock (and is well again).</summary>
        DrinkTea,
        /// <summary>Filling a pen's trough with grain (Entity the pen).</summary>
        FeedAnimals,
        /// <summary>Shearing a sheep (Entity the animal).</summary>
        Shear,
        /// <summary>Checking the snares out in the wild (Target the spot).</summary>
        CheckSnares,
        /// <summary>A fighter going for a raider, or holding round the rally point (Entity the raider, or none).</summary>
        Defend,
        /// <summary>Helping a knocked-down villager up (Entity them).</summary>
        HelpUp,
        /// <summary>A fighter picking up a helmet or vest from the stock (Item).</summary>
        Equip,
        /// <summary>Selling at a market stall (Entity): in by a way in, behind the counter in the
        /// middle while a traveller may come to buy, then out again.</summary>
        TendStall,
        /// <summary>An archer keeping watch at a lookout post high up (Target the post).</summary>
        Lookout,
        Hunt,
        MoveOrder,
        Patrol,
        Tame,
        WaterField,
        /// <summary>At a siege engine, as its crew, while a raid or the alert lasts.</summary>
        Operate,
        /// <summary>Taking herbal tea to someone with a fever and treating them beside their bed (Entity them).</summary>
        TreatPatient,
        /// <summary>Taking herbal tea to a sick pen and treating its animals (Entity the pen).</summary>
        TreatPen,
        /// <summary>Taking a food from the stock to someone in bed with a fever, far from any (Entity them).</summary>
        BringFood,
        /// <summary>EXTRA-1: milking a cow (Entity the cow).</summary>
        Milk,
        /// <summary>EXTRA-1: seeing a pen's herd through the gate to the next pen (Entity the pen, Target the gate).</summary>
        MoveHerd,
        /// <summary>EXTRA-1: taking a guard wolf its meat, or bandaging it (Entity the wolf, Item which).</summary>
        TendWolf,
        /// <summary>EXTRA-1: putting an ox to the plough (Entity the ox).</summary>
        Yoke,
        /// <summary>H2-1: fetching an item from the stock and putting it in an outpost's cart (Entity the outpost, Target the cart).</summary>
        LoadCart,
        /// <summary>H2-1: taking an item out of an outpost's cart and storing it (Entity the outpost, Target the cart).</summary>
        UnloadCart,
        /// <summary>H2-1: a founder raising the outpost's marker (Entity the outpost, Target the marker).</summary>
        RaiseMarker,
        /// <summary>H1-4: going to the village's banner lying on the ground and picking it up (Target where it lies).</summary>
        FetchBanner,
        /// <summary>H1-4: carrying the banner back to its place and raising it there (Target its place).</summary>
        RaiseBanner,
        /// <summary>H4-2: pegar uma poção (Item) e beber, ou passar na arma (Index 0); beber a que leva
        /// (Index 1); pegar uma para levar (Index 2).</summary>
        DrinkPotion,
        /// <summary>H4-2: levar uma poção (Item) a alguém e dar a ele (Entity).</summary>
        GivePotion,
        /// <summary>H4-2: levar o adubo alquímico a um canteiro marcado (Entity) e espalhar.</summary>
        Fertilize,
        /// <summary>H2-6: a milícia no suporte de armas (Entity) ou numa arma no chão: pegar (Index 0),
        /// devolver (1), ou um carregador levar lança ou funda (Item) ao suporte (2).</summary>
        Militia,
        /// <summary>H3-1: o prefeito à mesa do prefeito (Entity a mesa), 20 s de despacho.</summary>
        Dispatch,
        /// <summary>H4-3: ir se aquecer junto ao fogo (Index 1) ou sob teto (0), voltar para casa na
        /// hipotermia sem nenhum ao alcance (2), ou levar uma tora ao fogo da tenda (3, Entity a tenda).</summary>
        WarmUp,
        /// <summary>H4-3: levar gelo do estoque a uma caixa de gelo (Entity) que tem lugar.</summary>
        FillIceBox,
        /// <summary>H4-3: levar 10 de comida (Item) à mesa do troll e deixar como oferenda (Target a mesa).</summary>
        Offering,
        /// <summary>H4-6: entrar no ninho e tirar uma peça do tesouro do dragão (Target o tesouro).</summary>
        StealTreasure,
        /// <summary>H4-6: levar um animal de rebanho e amarrá-lo no poste de oferenda (Entity o poste).</summary>
        TieOffering,
        /// <summary>H4-6: o rito do Mago de Fogo junto ao altar ígneo (Entity o altar), 3 dias.</summary>
        Rite,
        /// <summary>H4-6: um poder do Mago de Fogo (Index o poder, Target o alvo).</summary>
        MagePower,
        /// <summary>H4-5: ir ao círculo de pedras falar com o espírito (com a oferenda, se houver).</summary>
        TalkToSpirit,
        /// <summary>H4-5: sangrar uma árvore ancestral (Index a árvore).</summary>
        TapSap,
        /// <summary>H4-5: colher uma flor-da-lua (Target), só à noite.</summary>
        PickMoonflower,
        /// <summary>H4-5: o Druida cumpre uma ordem de poder (DruidOrder).</summary>
        DruidPower,
        /// <summary>H4-5: plantar a muda ancestral (Target o lugar).</summary>
        PlantAncient,
        /// <summary>H4-5: perdido na floresta ou levado para fora: anda até a borda.</summary>
        LeaveForest,
        /// <summary>H3-3: o governante proclamando no estandarte (Index 0), um adulto na assembleia (1),
        /// o treino da Fortaleza junto ao suporte de armas (2, Entity o suporte).</summary>
        Govern,
        // H4-4 · pântano corrompido (74 a 78).
        /// <summary>Ir à palafita negociar com a bruxa (Index o serviço, Count a essência levada, Extra.x o argumento, Extra.y o pagamento).</summary>
        VisitWitch,
        /// <summary>Cortar a corrupção: uma raiz (Index 0..2), o núcleo do coração (−1) ou um ninho de aranhas (100 + ninho).</summary>
        CutCorruption,
        /// <summary>Sangrar um salgueiro-do-brejo (Target o pé do tronco).</summary>
        TapWillow,
        /// <summary>Colher uma planta do pântano (Target): junco, flor-do-brejo, fungo tóxico, erva-de-bruxa.</summary>
        PickSwamp,
        /// <summary>Acender incenso repelente numa lamparina, poste ou fogueira (Entity a peça).</summary>
        BurnIncense,
        // Lacunas (79 e 80).
        /// <summary>Lacunas M-003 a M-005: antes de pegar a estrada, buscar na pilha o que a viagem leva
        /// (Entity o grupo; a busca vem da lista dele, TravelPacks).</summary>
        PackForJourney,
        /// <summary>Lacuna M-012: levar um arreio do estoque à carroça parada sem arreio e pôr (Entity a carroça).</summary>
        HarnessCart,
        /// <summary>EXTRA-10: a obra da fogueira: levar um material (Index 0 a 2, Item) ou trabalhar no lugar (Index 3). Entity a peça dela.</summary>
        BuildFire = 81,
        /// <summary>EXTRA-10: levar uma aliança (uma joia de ouro) ao par (Entity).</summary>
        GiveRing = 82,
        /// <summary>EXTRA-8: o Engenheiro conserta a carroça parada (Entity a carroça).</summary>
        MendCart = 83,
        /// <summary>EXTRA-7: pôr a corda num animal comprado (Entity) e levá-lo ao cercado. (83 é do conserto da carroça, EXTRA-8.)</summary>
        LeadAnimal = 84,
        /// <summary>BASE-5, 3.15: sair de uma área marcada (Target a saída, Index o nível, Entity quem ele enfrentava).</summary>
        Dodge = 85,
    }

    /// <summary>Practice when there is nothing else to do: a little experience, up to
    /// "experienced"; twice as fast with an expert of the trade working near.</summary>
    public static class Training
    {
        /// <summary>Game seconds of practice for one point of experience.</summary>
        public const float SecondsPerPoint = 60f;
        /// <summary>Practice stops counting here: being an expert takes real work.</summary>
        public const int Cap = TradeLevels.TrainingCapXp;
        public const float MentorReach = 8f;

        /// <summary>Which practice piece suits a trade: the dummy for the field trades, the bench for crafts.</summary>
        public static Hearth.Voxels.Mechanics.PartKind PieceFor(Profession p) =>
            p is Profession.Carpenter or Profession.Cook or Profession.Smith or Profession.Mason
                ? Hearth.Voxels.Mechanics.PartKind.ApprenticeBench : Hearth.Voxels.Mechanics.PartKind.TrainingDummy;

        public static bool CanTrain(in Villager v) => !v.IsTrader && !v.Retired && v.Profession != Profession.Worker && v.Experience < Cap;
    }

    /// <summary>What villagers do with free time, instead of wandering about.</summary>
    public static class Leisure
    {
        /// <summary>EXTRA-3: PetPlay, brincar com o mascote (Entity o mascote).</summary>
        public const int Chat = 0, Campfire = 1, Stretch = 2, GiveFruit = 3, Music = 4, PetPlay = 5;
        /// <summary>How near (cells) a villager must be to hear the bard.</summary>
        public const float MusicRadius = 8f;
        /// <summary>How near (cells) another idle villager must be to start a chat.</summary>
        public const float PairRadius = 8f;
    }

    /// <summary>
    /// A villager's tastes (the Stonehearth's likes and dislikes): a favourite food, a favourite
    /// piece of furniture or decoration, and a food they would rather not eat. Found out as they
    /// meet them (Known bits); shown as "?" until then. A dislike only takes a meal's good
    /// thoughts away; it never weighs on the mood.
    /// </summary>
    public struct Tastes : IComponentData
    {
        public Item LovesFood;
        public PartKind LovesThing;
        public Item DislikesFood;
        public byte Known;

        public const byte KnowsFood = 1, KnowsThing = 2, KnowsDislike = 4;

        static readonly Item[] Foods = { Item.Bread, Item.Apple, Item.Orange, Item.Berries, Item.Stew, Item.ApplePie };
        static readonly PartKind[] Things = { PartKind.Table, PartKind.Chair, PartKind.Rug, PartKind.FlowerPot, PartKind.Lamp, PartKind.Chest, PartKind.Window };

        /// <summary>Tastes rolled from a seed (the villager's look and id), never the same food liked and disliked.</summary>
        public static Tastes Roll(uint seed)
        {
            uint h = Unity.Mathematics.math.hash(new Unity.Mathematics.uint2(seed, 0x7A57E5u));
            Item loves = Foods[h % (uint)Foods.Length];
            Item dislikes = Foods[(h >> 8) % (uint)Foods.Length];
            if (dislikes == loves) dislikes = Foods[((h >> 8) + 1) % (uint)Foods.Length];
            return new Tastes { LovesFood = loves, DislikesFood = dislikes, LovesThing = Things[(h >> 16) % (uint)Things.Length] };
        }
    }

    /// <summary>Experience kept for each trade (indexed by Profession), so changing trade and
    /// coming back loses nothing. Villager.Experience is always the current trade's.</summary>
    public struct TradeExperience : IComponentData
    {
        // Room for every trade (a 32-byte list held only 15, fewer than Professions.Count).
        public FixedList64Bytes<ushort> ByProfession;

        public int Get(Profession p) => (int)p < ByProfession.Length ? ByProfession[(int)p] : 0;

        public void Set(Profession p, int experience)
        {
            while (ByProfession.Length <= (int)p) ByProfession.Add(0);
            ByProfession[(int)p] = (ushort)math.clamp(experience, 0, ushort.MaxValue);
        }

        /// <summary>Change trade: what they had in the old one is kept, what they had in the new one comes back.</summary>
        public static void Switch(ref Villager villager, ref TradeExperience kept, Profession to)
        {
            kept.Set(villager.Profession, villager.Experience);
            villager.Profession = to;
            villager.Experience = kept.Get(to);
        }
    }

    /// <summary>A picareta e o machado que o aldeão leva para os trabalhos de todos: um de cada, o melhor que achou.</summary>
    public struct ToolGrade : IComponentData
    {
        public bool IronPickaxe, IronAxe;
        /// <summary>As comuns (madeira e pedra), até achar melhor.</summary>
        public bool Pickaxe, Axe;
        /// <summary>H4-6: as de aço negro (no lugar das de ferro, que voltam ao estoque).</summary>
        public bool BlackPickaxe, BlackAxe;
        /// <summary>Tira o que pede picareta de ferro (cristal, obsidiana…): a de ferro ou a de aço negro.</summary>
        public bool HardPick => IronPickaxe || BlackPickaxe;

        public bool Has(Item tool) => tool switch
        {
            Item.Pickaxe => Pickaxe,
            Item.Axe => Axe,
            Item.IronPickaxe => IronPickaxe,
            Item.IronAxe => IronAxe,
            Item.BlackPickaxe => BlackPickaxe,
            Item.BlackAxe => BlackAxe,
            _ => false,
        };

        /// <summary>A picareta (ou o machado) dele; default sem nenhuma.</summary>
        public Item Best(bool mining) => mining
            ? BlackPickaxe ? Item.BlackPickaxe : IronPickaxe ? Item.IronPickaxe : Pickaxe ? Item.Pickaxe : default
            : BlackAxe ? Item.BlackAxe : IronAxe ? Item.IronAxe : Axe ? Item.Axe : default;

        /// <summary>Quanto a ferramenta dele acelera a mineração (ou o corte): nenhuma 1, comum 1,15, ferro 1,3, aço negro 1,5.</summary>
        public float Speed(bool mining) => Professions.ToolSpeed(Best(mining));

        /// <summary>Fica com esta no lugar da que tinha para o mesmo trabalho; devolve a que largou (default: nenhuma).</summary>
        public Item Take(Item tool)
        {
            bool mining = tool is Item.Pickaxe or Item.IronPickaxe or Item.BlackPickaxe;
            Item old = Best(mining);
            if (mining) { Pickaxe = tool == Item.Pickaxe; IronPickaxe = tool == Item.IronPickaxe; BlackPickaxe = tool == Item.BlackPickaxe; }
            else { Axe = tool == Item.Axe; IronAxe = tool == Item.IronAxe; BlackAxe = tool == Item.BlackAxe; }
            return old == tool ? default : old;
        }
    }

    public static class Retirement
    {
        /// <summary>A specialist in a trade may retire.</summary>
        public static bool CanRetire(in Villager v) => !v.IsTrader && v.Profession != Profession.Worker && Professions.Level(v.Experience) >= TradeLevels.SeniorLevel;

        /// <summary>Each retired villager of the same trade adds 5% to the work of those still in it, up to 30%.</summary>
        public static float Bonus(int retiredInTrade) => 1f + 0.05f * math.min(6, retiredInTrade);
    }

    /// <summary>On a bed: whose it is (Villager.Id; 0 for nobody's). The first free bed becomes a
    /// villager's own, and they go back to it every night.</summary>
    public struct BedOwner : IComponentData
    {
        public int OwnerId;
    }

    public enum BuffKind : byte { None = 0, Work = 1, Walk = 2 }

    /// <summary>A cooked dish's lift: a little faster at work (stew) or on foot (pie), until the
    /// villager next wakes from sleep, or a day at most. One at a time.</summary>
    public struct MealBuff : IComponentData
    {
        public BuffKind Kind;
        public double Until;

        public const float Bonus = 1.1f;

        public static BuffKind Of(Item dish) => dish == Item.Stew ? BuffKind.Work : dish == Item.ApplePie ? BuffKind.Walk : BuffKind.None;

        /// <summary>The speed factor this lift gives to work or to walking, now.</summary>
        public static float Factor(in MealBuff b, BuffKind kind, double now) => b.Kind == kind && now < b.Until ? Bonus : 1f;

        public static string Describe(BuffKind kind) => kind == BuffKind.Work ? "+10% de trabalho (até dormir)" : kind == BuffKind.Walk ? "+10% de passo (até dormir)" : "";
    }

    /// <summary>The last five things a villager ate, newest last: they pick something different
    /// when they can, and enjoy a varied menu.</summary>
    [InternalBufferCapacity(5)]
    public struct MealMemory : IBufferElementData
    {
        public Item Food;
    }

    public static class Meals
    {
        public const int Remembered = 5;
        /// <summary>How much a repeat in the last five meals lowers a food's appeal: enough that
        /// with bread, apples and berries in stock three meals in a row are three different foods.</summary>
        public const float RepeatPenalty = 0.36f;
        /// <summary>Carne e peixe crus ficam abaixo de qualquer outra comida: só na falta de tudo.</summary>
        public const float RawPenalty = 10f;

        /// <summary>How much a villager fancies a food now: its filling value, less for each time it
        /// was eaten in the last five meals.</summary>
        public static float Appeal(Item food, DynamicBuffer<MealMemory> memory) => Appeal(food, memory, default);

        /// <summary>With tastes: a favourite is fancied more, a disliked food less (still eaten
        /// when it is all there is).</summary>
        public static float Appeal(Item food, DynamicBuffer<MealMemory> memory, in Tastes tastes)
        {
            int repeats = 0;
            for (int i = 0; i < memory.Length; i++) if (memory[i].Food == food) repeats++;
            float taste = tastes.LovesFood == food && food != default ? 0.2f : tastes.DislikesFood == food && food != default ? -0.4f : 0f;
            return ItemCatalog.FoodValue(food) - RepeatPenalty * repeats + taste - (ItemCatalog.IsRaw(food) ? RawPenalty : 0f);
        }

        public static void Remember(DynamicBuffer<MealMemory> memory, Item food)
        {
            memory.Add(new MealMemory { Food = food });
            while (memory.Length > Remembered) memory.RemoveAt(0);
        }

        /// <summary>How many different foods the last meals had.</summary>
        public static int Variety(DynamicBuffer<MealMemory> memory)
        {
            int kinds = 0;
            for (int i = 0; i < memory.Length; i++)
            {
                bool seen = false;
                for (int j = 0; j < i; j++) seen |= memory[j].Food == memory[i].Food;
                if (!seen) kinds++;
            }
            return kinds;
        }
    }

    /// <summary>Food a villager took along to eat where they work, far from the stock.</summary>
    public struct Lunch : IComponentData
    {
        public Item Food;
        public byte Count;
    }

    /// <summary>The village's rule for when to stop work to eat and to sleep (food or energy
    /// below these). Choices in the interface: early, normal, late, only when out.</summary>
    public struct NeedsPolicy : IComponentData
    {
        public float EatBelow;
        public float SleepBelow;

        public static readonly float[] Choices = { 0.5f, 0.35f, 0.25f, 0.02f };
        public static readonly float[] SleepChoices = { 0.4f, 0.22f, 0.12f, 0.02f };
        public static string ChoiceName(int i) => i switch { 0 => "50%", 1 => "65% (padrão)", 2 => "75%", _ => "100%" };

        public static NeedsPolicy Default => new NeedsPolicy { EatBelow = VillagerRules.HungryBelow, SleepBelow = VillagerRules.TiredBelow };

        public static NeedsPolicy Of(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(NeedsPolicy));
            return q.IsEmpty ? Default : q.GetSingleton<NeedsPolicy>();
        }

        public static void Set(EntityManager em, NeedsPolicy policy)
        {
            Entity colony = Hearth.Voxels.Construction.Colony.Ensure(em);
            if (em.HasComponent<NeedsPolicy>(colony)) em.SetComponentData(colony, policy);
            else em.AddComponentData(colony, policy);
        }
    }

    /// <summary>One villager's own thresholds; 0 follows the village's NeedsPolicy.</summary>
    public struct VillagerPolicy : IComponentData
    {
        public float EatBelow;
        public float SleepBelow;
    }

    /// <summary>A hauler's wheelbarrow: more of a heavy item per trip (6 instead of 4) and two
    /// pieces of furniture instead of one. Only general workers keep one.</summary>
    public struct HaulGear : IComponentData
    {
        public bool Cart;
    }

    /// <summary>What a villager is doing: a small state machine. Step counts up through the
    /// task's phases (fetch, walk, work, deliver), each waiting for the walk to finish.</summary>
    public struct VillagerTask : IComponentData
    {
        public bool IsArrival;
        public TaskKind Kind;
        public byte Step;
        public float Timer;
        public int3 Target;
        public Entity Entity;
        public int Index;
        public Item Item;
        public int Count;
        public ushort Block;
        public int3 Extra;
    }

    [InternalBufferCapacity(2)]
    public struct ExtraLoad : IBufferElementData
    {
        public Item Item;
        public int Count;
        /// <summary>H3-5 B: de onde veio (GroundItem.From).</summary>
        public FlowCause From;

        public static void Unload(EntityManager em, Entity v, int3 cell)
        {
            if (!em.HasBuffer<ExtraLoad>(v)) return;
            var loads = em.GetBuffer<ExtraLoad>(v);
            if (loads.Length == 0) return;
            var first = loads[0];
            var second = loads.Length > 1 ? loads[1] : default;
            loads.Clear();
            StockpileOps.Drop(em, first.Item, first.Count, cell, first.From);
            StockpileOps.Drop(em, second.Item, second.Count, cell, second.From);
        }
    }

    public struct Carrying : IComponentData
    {
        public Item Item;
        public int Count;
        public float UnitCost;
        /// <summary>H3-5 B: de onde veio (GroundItem.From; Moved: saiu de uma pilha daqui).</summary>
        public FlowCause From;
    }

    [InternalBufferCapacity(16)]
    public struct PathStep : IBufferElementData
    {
        public int3 Cell;
    }

    public struct PathState : IComponentData
    {
        public int Next;
        public bool Active;
    }

    /// <summary>A craft job from a production order, in the villager's queue (at most seven).</summary>
    [InternalBufferCapacity(7)]
    public struct QueuedCraft : IBufferElementData
    {
        public Entity Order;
        public int Recipe;
    }

    /// <summary>What the villager is doing and why it is waiting, for the interface.</summary>
    /// <summary>Why a villager is not getting on with the work, shown over their head and in the
    /// citizens list. Not saved: worked out again as they decide.</summary>
    public enum IdleReason : byte
    {
        None = 0,
        /// <summary>Nothing to do (not a problem; shown in the list only).</summary>
        NoWork = 1,
        NoFood = 2,
        NoTool = 3,
        StockFull = 4,
        NoPath = 5,
        Lost = 6,
    }

    public struct VillagerStatus : IComponentData
    {
        public FixedString64Bytes Text;
        /// <summary>Why the current status is a standstill (None while working).</summary>
        public IdleReason Idle;
        /// <summary>Hungry with no food anywhere: stays on whatever else they do until they eat
        /// or food turns up.</summary>
        public bool NoFood;

        /// <summary>The reason to show: hunger without food first.</summary>
        public IdleReason Shown => NoFood ? IdleReason.NoFood : Idle;

        /// <summary>A reason the player should look at (not just a quiet moment).</summary>
        public bool IsProblem => Shown != IdleReason.None && Shown != IdleReason.NoWork;
    }

    public static class IdleReasons
    {
        public static string Name(IdleReason reason) => reason switch
        {
            IdleReason.NoWork => "sem trabalho",
            IdleReason.NoFood => "sem comida",
            IdleReason.NoTool => "sem ferramenta",
            IdleReason.StockFull => "estoque cheio",
            IdleReason.NoPath => "sem caminho",
            IdleReason.Lost => "perdido",
            _ => "",
        };
    }

    public static class VillagerRules
    {
        /// <summary>Voxels per second.</summary>
        public const float WalkSpeed = 3f;
        /// <summary>Food and energy used per game day.</summary>
        public const float FoodPerDay = 1.1f;
        public const float EnergyPerDay = 0.9f;
        public const float SleepPerDay = 3.2f;
        public const float HungryBelow = 0.35f;
        /// <summary>At meal times (Stonehearth's breakfast, lunch and supper) a villager not quite
        /// full eats, even before hunger stops their work.</summary>
        public const float MealBelow = 0.7f;
        public static bool MealTime(float hour) => (hour >= 7f && hour < 8f) || (hour >= 12f && hour < 13f) || (hour >= 19f && hour < 20f);
        public const float TiredBelow = 0.22f;

        /// <summary>Work this far (cells) from the nearest stockpile is "far": a villager not quite
        /// full (food below LunchBelow) takes a lunch along. A field so tests can shorten it.</summary>
        public static float LunchDistance = 40f;
        public const float LunchBelow = 0.7f;

        /// <summary>Food or energy at which villagers stop work for a meal or a nap: the villager's
        /// own setting if it has one, else the village's (the notebook's accepted policy).</summary>
        public static float EatBelow(EntityManager em, Entity v)
        {
            if (em.HasComponent<VillagerPolicy>(v) && em.GetComponentData<VillagerPolicy>(v).EatBelow > 0f)
                return em.GetComponentData<VillagerPolicy>(v).EatBelow;
            return NeedsPolicy.Of(em).EatBelow;
        }

        public static float SleepBelow(EntityManager em, Entity v)
        {
            if (em.HasComponent<VillagerPolicy>(v) && em.GetComponentData<VillagerPolicy>(v).SleepBelow > 0f)
                return em.GetComponentData<VillagerPolicy>(v).SleepBelow;
            return NeedsPolicy.Of(em).SleepBelow;
        }
        /// <summary>Health lost per day while starving or exhausted, and mended per day otherwise.</summary>
        public const float HurtPerDay = 0.6f;
        public const float MendPerDay = 0.5f;
        /// <summary>Below this health a villager is weak: slower at everything.</summary>
        public const float WeakBelow = 0.35f;
    }

    /// <summary>Building state of a placed object (workshop, furniture, mechanical part).</summary>
    public struct ObjectBuild : IComponentData
    {
        public bool Built;
        public Item Cost1;
        public int Need1;
        public int Have1;
        public Item Cost2;
        public int Need2;
        public int Have2;
        public Entity ReservedBy;
    }

    /// <summary>Rules switch: in the real game villagers carry and craft; without it the construction
    /// and machine placeholders (abstract builders, instant hauling) run.</summary>
    public struct ColonyRules : IComponentData
    {
        public bool VillagersDoTheWork;
        /// <summary>Kinds of work suspended for the whole village (bits of WorkKind): "stop
        /// building" without touching anyone's own boxes.</summary>
        public byte Suspended;
    }

    /// <summary>The columns of the jobs table: general work and a trade's own.</summary>
    public enum WorkKind : byte
    {
        Haul = 0,
        Build = 1,
        /// <summary>Digging (miners only).</summary>
        Mine = 2,
        /// <summary>The trade's own work: chopping, farming, making things at a station.</summary>
        Trade = 3,
        /// <summary>Cutting marked trees and bringing their logs to the stockpile.</summary>
        Chop = 4,
    }

    public static class WorkRules
    {
        public const int Count = 5;

        public static string Name(WorkKind kind) => kind switch
        {
            WorkKind.Haul => "Carregar",
            WorkKind.Build => "Construir",
            WorkKind.Mine => "Minerar",
            WorkKind.Chop => "Cortar árvores",
            _ => "Ofício",
        };

        public static byte Bit(WorkKind kind) => (byte)(1 << (int)kind);

        /// <summary>Why a villager can never take this work (their trade), or null if they can.</summary>
        public static string CannotBecause(in Villager villager, WorkKind kind) => kind switch
        {
            WorkKind.Trade when villager.Profession == Profession.Worker => "Trabalhador não tem ofício próprio",
            _ => null,
        };

        /// <summary>The villager's own box for this work (ticked when allowed).</summary>
        public static bool Own(in Villager villager, WorkKind kind) => kind switch
        {
            WorkKind.Haul => villager.CanHaul,
            WorkKind.Build => villager.CanBuild,
            _ => (villager.WorkOff & Bit(kind)) == 0,
        };

        public static void SetOwn(ref Villager villager, WorkKind kind, bool on)
        {
            switch (kind)
            {
                case WorkKind.Haul: villager.CanHaul = on; break;
                case WorkKind.Build: villager.CanBuild = on; break;
                default:
                    if (on) villager.WorkOff &= (byte)~Bit(kind);
                    else villager.WorkOff |= Bit(kind);
                    break;
            }
        }

        public static bool Suspended(in ColonyRules rules, WorkKind kind) => (rules.Suspended & Bit(kind)) != 0;

        /// <summary>Whether the villager takes this work now: their box, their trade and the village's switch.</summary>
        public static bool Allowed(in Villager villager, in ColonyRules rules, WorkKind kind) =>
            CannotBecause(villager, kind) == null && Own(villager, kind) && !Suspended(rules, kind);

        public static ColonyRules Rules(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(ColonyRules));
            return q.IsEmpty ? default : q.GetSingleton<ColonyRules>();
        }

        /// <summary>Suspend or resume a kind of work for everyone.</summary>
        public static void SetSuspended(EntityManager em, WorkKind kind, bool suspended)
        {
            Entity colony = Hearth.Voxels.Construction.Colony.Ensure(em);
            ColonyRules rules = em.HasComponent<ColonyRules>(colony) ? em.GetComponentData<ColonyRules>(colony) : default;
            if (suspended) rules.Suspended |= Bit(kind);
            else rules.Suspended &= (byte)~Bit(kind);
            if (em.HasComponent<ColonyRules>(colony)) em.SetComponentData(colony, rules);
            else em.AddComponentData(colony, rules);
        }
    }

    /// <summary>What a well takes.</summary>
    public static class WellCost
    {
        public const int Stone = 6, Logs = 1;
    }

    public static class ObjectCosts
    {
        /// <summary>H4-5: as toras ancestrais de uma porta ou de um portão.</summary>
        public const int AncientLogs = 2;

        /// <summary>What villagers must bring to build a placed object (Stonehearth's measure: one
        /// to three of something; wood is whole logs).</summary>
        /// <summary>The same for a piece of a given design (PartStyles). Every tier of furniture
        /// takes the carpenter's piece: the rough one that alone, the common one a log more to
        /// finish it, the fine one cloth. A reinforced door takes iron.</summary>
        public static ObjectBuild For(PartKind kind, byte style)
        {
            if (PartStyles.Reinforced(kind, style)) return PartStyles.IsAncient(kind, style) ? Cost(Item.IronBar, 1, Item.AncientLog, AncientLogs) : Cost(Item.IronBar, 1);
            if (PartStyles.IsAncient(kind, style)) return Cost(Item.AncientLog, AncientLogs); // H4-5: a porta e o portão ancestrais
            byte tier = PartStyles.Tier(kind, style);
            ObjectBuild bill = For(kind);
            if (!PartStyles.HasTiers(kind) || tier == PartStyles.Rough) return bill;
            bill.Cost2 = tier == PartStyles.Fine ? Item.Cloth : Item.Log;
            bill.Need2 = 1;
            return bill;
        }

        public static ObjectBuild For(PartKind kind) => kind switch
        {
            PartKind.Workbench => Cost(Item.Workbench, 1),
            PartKind.Oven => Cost(Item.Oven, 1),
            PartKind.Bed => Cost(Item.Bed, 1),
            PartKind.Table or PartKind.SideTable => Cost(Item.Table, 1),
            PartKind.Chair => Cost(Item.Chair, 1),
            PartKind.Chest => Cost(Item.Chest, 1),
            PartKind.Crate => Cost(Item.Crate, 1),
            PartKind.Strongbox => Cost(Item.Strongbox, 1),
            PartKind.MarketStall => Cost(Item.MarketStall, 1),
            PartKind.Forge => Cost(Item.Forge, 1),
            PartKind.ChainSprocket => Cost(Item.Log, 1, Item.IronBar, 1),
            PartKind.Anvil => Cost(Item.Anvil, 1),
            PartKind.MasonBench => Cost(Item.MasonBench, 1),
            PartKind.TrainingDummy => Cost(Item.TrainingDummy, 1),
            PartKind.ApprenticeBench => Cost(Item.ApprenticeBench, 1),
            PartKind.LampPost => Cost(Item.LampPost, 1),
            PartKind.CrystalLamp => Cost(Item.CrystalLamp, 1),
            PartKind.Pedestal => Cost(Item.Pedestal, 1),
            PartKind.SilverBell => Cost(Item.SilverBell, 1),
            PartKind.StandingStone => Cost(Item.StandingStone, 1), // H4-5
            PartKind.ContainmentMarker => Cost(Item.ContainmentMarker, 1), // H4-4
            PartKind.Astrolabe => Cost(Item.Astrolabe, 1), // H4-7: a peça do Engenheiro, pronta do estoque
            // H4-2: a peça do carpinteiro (3 toras e 1 cristal), montada com 1 vaso.
            PartKind.AlchemyBench => Cost(Item.AlchemyBench, 1, Item.Vase, 1),
            PartKind.WeaponRack => Cost(Item.WeaponRack, 1), // H2-6: a peça do carpinteiro
            PartKind.MayorDesk => Cost(Item.MayorDesk, 1), // H3-1: a peça do carpinteiro
            // H4-3: a tenda vem armada do estoque; a caixa de gelo, a câmara fria e o tapete de pele, prontos.
            PartKind.Tent => Cost(Item.Tent, 1),
            PartKind.IceBox => Cost(Item.IceBox, 1),
            PartKind.ColdChamber => Cost(Item.ColdChamber, 1),
            PartKind.FurRug => Cost(Item.FurRug, 1),
            // H4-6: o poste do carpinteiro, o altar do pedreiro, o crânio do dragão: prontos do estoque.
            PartKind.OfferingPost => Cost(Item.OfferingPost, 1),
            PartKind.IgneousAltar => Cost(Item.IgneousAltar, 1),
            PartKind.DragonSkull => Cost(Item.DragonSkull, 1),
            PartKind.AntlerTrophy => Cost(Item.WhiteAntler, 1, Item.Log, 1), // EXTRA-10
            PartKind.Beehive => Cost(Item.Log, 1, Item.Grain, 1),
            PartKind.Well => Cost(Item.Stone, WellCost.Stone, Item.Log, WellCost.Logs), // stone first: the mason builds it
            PartKind.Fence => Cost(Item.Log, 1),
            PartKind.Gate => Cost(Item.Log, 1),
            PartKind.Trap => Cost(Item.Log, 1, Item.Snare, 1),
            PartKind.TrophyStand => Cost(Item.Trophy, 1, Item.Log, 1),
            PartKind.Ballista => Cost(Item.Log, 3, Item.IronBar, 1),
            PartKind.Catapult => Cost(Item.Log, 4, Item.Stone, 3),
            PartKind.Statue => Cost(Item.Stone, 14),
            PartKind.Fountain => Cost(Item.Stone, 12, Item.IronBar, 1), // the pipe
            PartKind.Loom => Cost(Item.Loom, 1),
            PartKind.Kiln => Cost(Item.Kiln, 1),
            PartKind.Smelter => Cost(Item.Smelter, 1),
            PartKind.Vase => Cost(Item.Vase, 1),
            PartKind.ClothBanner => Cost(Item.ClothBanner, 1),
            PartKind.Rug => Cost(Item.Rug, 1),
            PartKind.FlowerPot => Cost(Item.FlowerPot, 1),
            PartKind.Lamp => Cost(Item.Lamp, 1),
            PartKind.Shaft or PartKind.VerticalShaft => Cost(Item.Log, 1),
            PartKind.Gearbox => Cost(Item.Log, 1, Item.Stone, 1),
            PartKind.HandCrank => Cost(Item.Log, 1),
            PartKind.WaterWheel => Cost(Item.Log, 2),
            PartKind.Windmill => Cost(Item.Log, 2, Item.Cloth, 4), // a wooden frame, cloth sails
            PartKind.Windmill2 => Cost(Item.Log, 3, Item.Cloth, 6),
            PartKind.Windmill3 => Cost(Item.Log, 4, Item.Cloth, 10),
            PartKind.Windmill4 => Cost(Item.Log, 7, Item.Cloth, 16),
            PartKind.Millstone => Cost(Item.Millstone, 1),
            _ => Cost(Item.Log, 1),
        };

        static ObjectBuild Cost(Item a, int na, Item b = default, int nb = 0) =>
            new ObjectBuild { Cost1 = a, Need1 = na, Cost2 = b, Need2 = nb };
    }
}
