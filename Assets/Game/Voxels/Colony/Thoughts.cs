using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>What a villager is thinking about: each thought has a reason the player can read
    /// and a value for the mood. Saved as its number: add new kinds at the end.</summary>
    public enum ThoughtKind : byte
    {
        None = 0,
        // States: on while their condition holds.
        WellFed = 1,
        Hungry = 2,
        Starving = 3,
        Rested = 4,
        Tired = 5,
        Exhausted = 6,
        Weak = 7,
        HasATrade = 8,
        GoodAtTheirTrade = 9,
        Cheerful = 10,
        // Memories: last a while after something happened.
        SleptInBed = 11,
        AteAtTable = 12,
        // Traits.
        EnjoyingSolitude = 13,
        SavoredAMeal = 14,
        TimeInNature = 15,
        VariedMenu = 16,
        SleptInOwnBed = 17,
        // Beauty (Rooms): only good thoughts, in levels.
        AteInANicePlace = 18,
        AteInALovelyPlace = 19,
        SleptInACozyRoom = 20,
        SleptInALovelyRoom = 21,
        SleptInOwnRoom = 22,
        // Free time.
        HadAChat = 23,
        SatByTheFire = 24,
        GotAFruit = 25,
        HasAMayor = 26,
        AteFavouriteFood = 27,
        FavouriteThingNearby = 28,
        SatInAFineChair = 29,
        Festival = 30,
        CozyVillage = 31,
        /// <summary>H4-3: "Com frio" (Calor de 25 a 49). Era "frio ao relento", que saiu.</summary>
        ColdOutside = 32,
        HasACold = 33,
        PlayedWithPet = 34,
        HasAFamily = 35,
        /// <summary>Someone from the village died (the orcs): heavy, and it lasts days.</summary>
        Mourning = 36,
        /// <summary>Passed by the square's statue or fountain.</summary>
        LovelySquare = 37,
        /// <summary>Listened to the bard play.</summary>
        HeardMusic = 38,
        ReturnedFromJourney = 39,
        BroughtCaptivesHome = 40,
        // H3-4: marks, friends and family.
        RemembersCaptivity = 41,
        /// <summary>A friend lives in the same settlement (value 3 a friend, up to 6).</summary>
        FriendNearby = 42,
        FarFromFriend = 43,
        LostAFriend = 44,
        FriendCameBack = 45,
        FamilyNearby = 46,
        FarFromFamily = 47,
        FamilyMourning = 48,
        TookInAChild = 49,
        /// <summary>A parent of a family (the mark) with a child in the same settlement.</summary>
        ChildNearby = 50,
        /// <summary>A founder living in the city they founded (hook: cities are H3-1).</summary>
        FounderAtHome = 51,
        /// <summary>EXTRA-1: a named animal of theirs was sold or slaughtered.</summary>
        AnimalTaken = 52,
        /// <summary>EXTRA-1: a named animal or guard wolf of theirs was killed.</summary>
        LostAnAnimal = 53,
        /// <summary>Left an outpost for hunger (H2-1).</summary>
        StarvedAtPost = 54,
        /// <summary>H4-1: na caverna, fora do claro (estado).</summary>
        InTheDark = 55,
        /// <summary>H4-1: passou por uma relíquia exposta num pedestal (uma vez por dia).</summary>
        SawARelic = 56,
        /// <summary>H1-4: the village's banner is out of its place (a state, on while it lasts).</summary>
        LostTheBanner = 57,
        /// <summary>Their outpost was taken by the orcs (H2-4): "Perdemos [posto]".</summary>
        LostPost = 58,
        /// <summary>H2-6: mais de 4 horas na milícia convocada (renovado a cada hora).</summary>
        LongVigil = 59,
        /// <summary>H2-6: a milícia lutou e ninguém do assentamento morreu nem foi levado.</summary>
        DefendedTheVillage = 60,
        /// <summary>H3-2: a vila vizinha de onde veio virou inimiga.</summary>
        HomelandAtWar = 61,
        /// <summary>H4-3: "Gelando" (Calor abaixo de 25, e a hipotermia).</summary>
        Freezing = 70,
        /// <summary>H4-6: "A vila venceu o dragão" (+10 para todos por 10 dias, com o crânio).</summary>
        DragonSlain = 80,
        /// <summary>H4-6: o dragão queimou o assentamento (o sopro).</summary>
        DragonFire = 81,
        // H4-5: faixa 75 a 79 (as outras frentes dos Horizontes usam as de antes).
        /// <summary>Passou perto da muda ancestral crescida.</summary>
        ShadeOfOldTree = 75,
        /// <summary>Viu o cervo-branco (uma vez por aldeão a cada 10 dias).</summary>
        SawWhiteDeer = 76,
        /// <summary>Bebeu o chá da lua antes de dormir.</summary>
        DreamtWell = 77,
        // H3-3 (85 a 89: os números de 62 a 84 estão reservados por outros ramos).
        /// <summary>H3-3: "Tempos incertos" — reforma do governo, ou o Reinado sem herdeiro.</summary>
        UncertainTimes = 85,
        /// <summary>H3-3: um decreto duro do Reinado (Mutirão −5, Racionamento −8), enquanto dura.</summary>
        HardDecree = 86,
        /// <summary>H3-3: o decreto Festa do reino (+10), enquanto dura.</summary>
        RoyalFeast = 87,
        /// <summary>H3-3: a promessa da assembleia cumprida (+8 por 5 dias).</summary>
        PromiseKept = 88,
        /// <summary>H3-3: a promessa da assembleia quebrada (−8 por 5 dias).</summary>
        PromiseBroken = 89,
        // H4-4 (90 em diante).
        /// <summary>H4-4: "Enjoado" (Miasma de 50 a 99).</summary>
        Nauseous = 90,
        // H4-7 (91 em diante).
        /// <summary>H4-7: a terra tremeu (sinais da erupção, a até 400 blocos do vulcão).</summary>
        EarthShook = 91,
        /// <summary>H4-7: ao relento sob a cinza da erupção.</summary>
        AshInTheAir = 92,
        // H4-6 Fúria Vulcânica (95 em diante: 91 a 94 estão com outros ramos).
        /// <summary>H4-6: intimidado pelo rugido do dragão na Fúria Vulcânica.</summary>
        DragonRoar = 95,
        // EXTRA-10 (110 em diante).
        /// <summary>EXTRA-10: usa a aliança de um casamento que dura.</summary>
        WearsAWeddingRing = 110,
        /// <summary>De cama com febre (estado). O resfriado é <see cref="HasACold"/>.</summary>
        HasAFever = 111,
        /// <summary>De cama com a podridão do pântano (estado).</summary>
        HasRot = 112,
    }

    /// <summary>
    /// One thought in a villager's mind. Value is in hundredths of mood (+10 = +0.10). A memory
    /// lasts until Until (world seconds); a state lasts while its condition holds
    /// (Until = infinity), removed when it stops.
    /// </summary>
    [InternalBufferCapacity(8)]
    public struct Thought : IBufferElementData
    {
        public ThoughtKind Kind;
        public sbyte Value;
        public double Until;
    }

    /// <summary>
    /// The catalogue of thoughts and the mood they add up to: 0.5 plus the sum of the values,
    /// kept between a floor and 1. Thoughts explain the mood; no thought makes a villager refuse
    /// work (the notebook's rule), and the floor keeps a bad day from going lower.
    /// </summary>
    public static class Thoughts
    {
        public const float Base = 0.5f;
        /// <summary>Mood never goes below this, whatever the thoughts.</summary>
        public const float Floor = 0.2f;

        public static string Name(ThoughtKind kind) => kind switch
        {
            ThoughtKind.WellFed => "De barriga cheia",
            ThoughtKind.Hungry => "Com fome",
            ThoughtKind.Starving => "Faminto",
            ThoughtKind.Rested => "Descansado",
            ThoughtKind.Tired => "Cansado",
            ThoughtKind.Exhausted => "Exausto",
            ThoughtKind.Weak => "Fraco, precisa comer e dormir",
            ThoughtKind.HasATrade => "Tem um ofício",
            ThoughtKind.GoodAtTheirTrade => "Leva jeito para o ofício",
            ThoughtKind.Cheerful => "Alegre por natureza",
            ThoughtKind.SleptInBed => "Dormiu numa cama",
            ThoughtKind.AteAtTable => "Comeu à mesa",
            ThoughtKind.EnjoyingSolitude => "Passou um tempo sozinho",
            ThoughtKind.SavoredAMeal => "Comeu um prato bem feito",
            ThoughtKind.TimeInNature => "Passou um tempo na natureza",
            ThoughtKind.VariedMenu => "Cardápio variado",
            ThoughtKind.SleptInOwnBed => "Dormiu na própria cama",
            ThoughtKind.AteInANicePlace => "Comeu num lugar bonito",
            ThoughtKind.AteInALovelyPlace => "Comeu num lugar lindo",
            ThoughtKind.SleptInACozyRoom => "Dormiu num quarto aconchegante",
            ThoughtKind.SleptInALovelyRoom => "Dormiu num quarto lindo",
            ThoughtKind.SleptInOwnRoom => "Tem um quarto só seu",
            ThoughtKind.HadAChat => "Conversou com um amigo",
            ThoughtKind.SatByTheFire => "Sentou perto da fogueira",
            ThoughtKind.GotAFruit => "Ganhou uma fruta",
            ThoughtKind.HasAMayor => "A vila tem prefeito",
            ThoughtKind.AteFavouriteFood => "Comeu a comida favorita",
            ThoughtKind.FavouriteThingNearby => "Perto do objeto favorito",
            ThoughtKind.SatInAFineChair => "Comeu numa cadeira bem feita",
            ThoughtKind.Festival => "Festa da colheita!",
            ThoughtKind.CozyVillage => "Vive numa vila aconchegante",
            ThoughtKind.ColdOutside => "Com frio",
            ThoughtKind.Freezing => "Gelando",
            ThoughtKind.Nauseous => "Enjoado",
            ThoughtKind.DragonSlain => "A vila venceu o dragão",
            ThoughtKind.DragonFire => "O dragão queimou a vila",
            ThoughtKind.DragonRoar => "O rugido do dragão",
            ThoughtKind.HasACold => "Está resfriado",
            ThoughtKind.HasAFever => "Está com febre",
            ThoughtKind.HasRot => "Está com podridão",
            ThoughtKind.WearsAWeddingRing => "Usa a aliança do casamento",
            ThoughtKind.PlayedWithPet => "Brincou com o mascote",
            ThoughtKind.HasAFamily => "Tem uma família",
            ThoughtKind.Mourning => "De luto",
            ThoughtKind.LovelySquare => "Passou pela praça",
            ThoughtKind.HeardMusic => "Ouviu o bardo tocar",
            ThoughtKind.ReturnedFromJourney => "Completou uma expedição",
            ThoughtKind.BroughtCaptivesHome => "Trouxe aldeões para casa",
            ThoughtKind.RemembersCaptivity => "Lembra do cativeiro",
            ThoughtKind.FriendNearby => "Amigo por perto",
            ThoughtKind.FarFromFriend => "Longe de um amigo",
            ThoughtKind.LostAFriend => "Perdeu um amigo",
            ThoughtKind.FriendCameBack => "Um amigo voltou",
            ThoughtKind.FamilyNearby => "Família por perto",
            ThoughtKind.FarFromFamily => "Longe da família",
            ThoughtKind.FamilyMourning => "Luto na família",
            ThoughtKind.TookInAChild => "Acolheu uma criança",
            ThoughtKind.ChildNearby => "Um filho mora perto",
            ThoughtKind.FounderAtHome => "Mora na cidade que fundou",
            ThoughtKind.AnimalTaken => "Levaram um animal querido",
            ThoughtKind.LostAnAnimal => "Perdeu um animal querido",
            ThoughtKind.StarvedAtPost => "Passou fome no posto",
            ThoughtKind.InTheDark => "No escuro",
            ThoughtKind.SawARelic => "Viu uma relíquia",
            ThoughtKind.LostTheBanner => "A vila perdeu o estandarte",
            ThoughtKind.LostPost => "A vila perdeu o posto",
            ThoughtKind.LongVigil => "Vigília longa",
            ThoughtKind.DefendedTheVillage => "Defendeu a vila",
            ThoughtKind.HomelandAtWar => "A terra natal virou inimiga",
            ThoughtKind.ShadeOfOldTree => "Sombra da árvore antiga",
            ThoughtKind.SawWhiteDeer => "Viu o cervo-branco",
            ThoughtKind.DreamtWell => "Sonhou bem",
            ThoughtKind.UncertainTimes => "Tempos incertos",
            ThoughtKind.HardDecree => "Decreto do reino",
            ThoughtKind.RoyalFeast => "Festa do reino",
            ThoughtKind.PromiseKept => "Promessa cumprida",
            ThoughtKind.PromiseBroken => "Promessa quebrada",
            ThoughtKind.EarthShook => "A terra tremeu",
            ThoughtKind.AshInTheAir => "Cinza no ar",
            _ => "",
        };

        /// <summary>What a villager might say about a thought in the diary (a praise for a good
        /// one, a mild complaint for a bad one).</summary>
        public static string Comment(ThoughtKind kind) => kind switch
        {
            ThoughtKind.SleptInBed or ThoughtKind.SleptInOwnBed => "Dormi bem, a cama é boa.",
            ThoughtKind.AteAtTable or ThoughtKind.AteInANicePlace or ThoughtKind.AteInALovelyPlace => "Hoje deu para comer à mesa.",
            ThoughtKind.SavoredAMeal or ThoughtKind.AteFavouriteFood => "A comida de hoje estava boa.",
            ThoughtKind.VariedMenu => "Ainda bem que a comida mudou, eu já estava enjoando.",
            ThoughtKind.HadAChat => "Foi bom conversar com os vizinhos.",
            ThoughtKind.SatByTheFire => "Passei a noite perto da fogueira.",
            ThoughtKind.HasATrade or ThoughtKind.GoodAtTheirTrade => "Gosto do meu ofício.",
            ThoughtKind.HasAMayor => "A vila anda melhor com um prefeito.",
            ThoughtKind.SleptInACozyRoom or ThoughtKind.SleptInALovelyRoom or ThoughtKind.SleptInOwnRoom or ThoughtKind.FavouriteThingNearby => "Meu quarto está ficando bonito.",
            ThoughtKind.TimeInNature => "O ar livre faz bem.",
            ThoughtKind.EnjoyingSolitude => "Consegui um tempo só para mim.",
            ThoughtKind.GotAFruit => "Ganhei uma fruta hoje.",
            ThoughtKind.Hungry or ThoughtKind.Starving => "Estou com fome.",
            ThoughtKind.Tired or ThoughtKind.Exhausted => "Preciso descansar um pouco.",
            ThoughtKind.Weak => "Estou sem forças.",
            ThoughtKind.Mourning => "Sinto falta de quem se foi.",
            ThoughtKind.LovelySquare => "A praça ficou bonita.",
            ThoughtKind.HeardMusic => "Gostei da música do bardo.",
            ThoughtKind.ReturnedFromJourney => "Vi terras que eu não conhecia.",
            ThoughtKind.BroughtCaptivesHome => "Trouxemos nossa gente de volta.",
            ThoughtKind.FriendNearby => "Bom ter amigos por perto.",
            ThoughtKind.FriendCameBack => "Meu amigo voltou!",
            ThoughtKind.FamilyNearby => "É bom ter a família por perto.",
            ThoughtKind.FarFromFriend or ThoughtKind.LostAFriend => "Sinto falta de um amigo.",
            ThoughtKind.FarFromFamily => "Queria estar com a minha família.",
            ThoughtKind.FamilyMourning => "A casa ficou vazia.",
            ThoughtKind.WearsAWeddingRing => "Olho para a aliança e fico contente.",
            ThoughtKind.InTheDark => "Não se enxerga nada lá embaixo.",
            ThoughtKind.SawARelic => "Parei para olhar a relíquia do pedestal.",
            ThoughtKind.LostTheBanner => "Sem o estandarte, a vila não parece nossa.",
            ThoughtKind.ColdOutside or ThoughtKind.Freezing => "Estou com frio e preciso de um fogo.",
            ThoughtKind.Nauseous => "O ar do pântano me deu enjoo.",
            ThoughtKind.ShadeOfOldTree => "Descansei na sombra da árvore antiga.",
            ThoughtKind.SawWhiteDeer => "Vi um cervo branco no meio das árvores.",
            ThoughtKind.DreamtWell => "Dormi como nunca.",
            ThoughtKind.EarthShook => "O chão balançou de novo.",
            ThoughtKind.AshInTheAir => "Essa cinza não deixa respirar.",
            ThoughtKind.WellFed => "Hoje comi bem, estou de barriga cheia.",
            ThoughtKind.Rested => "Acordei com o corpo descansado.",
            ThoughtKind.Cheerful => "Acordei de bom humor.",
            ThoughtKind.SatInAFineChair => "Aquela cadeira é boa de sentar.",
            ThoughtKind.Festival => "Hoje tem festa da colheita!",
            ThoughtKind.CozyVillage => "Dá gosto morar nesta vila.",
            ThoughtKind.HasACold => "Esse resfriado não me larga.",
            ThoughtKind.HasAFever => "Estou ardendo em febre e não consigo sair da cama.",
            ThoughtKind.HasRot => "Essa podridão do pântano está me consumindo.",
            ThoughtKind.PlayedWithPet => "Brinquei com o bicho até cansar.",
            ThoughtKind.HasAFamily => "Tenho para quem voltar no fim do dia.",
            ThoughtKind.RemembersCaptivity => "Ainda sonho com o cativeiro.",
            ThoughtKind.TookInAChild => "A casa ganhou vida com a criança.",
            ThoughtKind.ChildNearby => "É bom ter os filhos por perto.",
            ThoughtKind.FounderAtHome => "Eu vi esta cidade nascer.",
            ThoughtKind.AnimalTaken => "Levaram um animal de que eu gostava muito.",
            ThoughtKind.LostAnAnimal => "Mataram um animal de que eu gostava muito.",
            ThoughtKind.StarvedAtPost => "Passei fome naquele posto e não quero voltar para lá.",
            ThoughtKind.LostPost => "Os orcs tomaram o nosso posto.",
            ThoughtKind.LongVigil => "Faz horas que estou de vigia e quero voltar para casa.",
            ThoughtKind.DefendedTheVillage => "Lutamos e ninguém da vila se perdeu.",
            ThoughtKind.HomelandAtWar => "A minha terra agora é inimiga, e isso dói.",
            ThoughtKind.DragonSlain => "Vencemos o dragão, e eu estava aqui para ver!",
            ThoughtKind.DragonFire => "O dragão queimou a nossa vila.",
            ThoughtKind.DragonRoar => "O rugido do dragão me gelou o sangue.",
            ThoughtKind.UncertainTimes => "Ninguém sabe quem vai mandar amanhã.",
            ThoughtKind.HardDecree => "Esse decreto pesa nas nossas costas.",
            ThoughtKind.RoyalFeast => "Tem festa no reino!",
            ThoughtKind.PromiseKept => "Prometeram na assembleia e cumpriram.",
            ThoughtKind.PromiseBroken => "Prometeram na assembleia e não cumpriram.",
            _ => "", // um pensamento sem fala não vai ao diário (ErrosDeConteudoTests varre todos)
        };

        /// <summary>Mood change, in hundredths.</summary>
        public static sbyte Value(ThoughtKind kind) => kind switch
        {
            ThoughtKind.WellFed => 8,
            ThoughtKind.Hungry => -10,
            ThoughtKind.Starving => -25,
            ThoughtKind.Rested => 5,
            ThoughtKind.Tired => -8,
            ThoughtKind.Exhausted => -20,
            ThoughtKind.Weak => -8,
            ThoughtKind.HasATrade => 6,
            ThoughtKind.GoodAtTheirTrade => 6,
            ThoughtKind.Cheerful => 10,
            ThoughtKind.SleptInBed => 10,
            ThoughtKind.AteAtTable => 8,
            ThoughtKind.EnjoyingSolitude => 5,
            ThoughtKind.SavoredAMeal => 6,
            ThoughtKind.TimeInNature => 6,
            ThoughtKind.VariedMenu => 6,
            ThoughtKind.SleptInOwnBed => 4,
            ThoughtKind.AteInANicePlace => 4,
            ThoughtKind.AteInALovelyPlace => 8,
            ThoughtKind.SleptInACozyRoom => 5,
            ThoughtKind.SleptInALovelyRoom => 9,
            ThoughtKind.SleptInOwnRoom => 5,
            ThoughtKind.HadAChat => 5,
            ThoughtKind.SatByTheFire => 4,
            ThoughtKind.GotAFruit => 4,
            ThoughtKind.HasAMayor => 5,
            ThoughtKind.AteFavouriteFood => 6,
            ThoughtKind.FavouriteThingNearby => 4,
            ThoughtKind.SatInAFineChair => 3,
            ThoughtKind.Festival => 15,
            ThoughtKind.CozyVillage => 5,
            ThoughtKind.ColdOutside => -5,
            ThoughtKind.Freezing => -10,
            ThoughtKind.Nauseous => Hearth.Voxels.SwampRules.NauseousMood,
            ThoughtKind.DragonSlain => DragonRules.SlayerThought,
            ThoughtKind.DragonFire => -10,
            ThoughtKind.DragonRoar => -6,
            ThoughtKind.HasACold or ThoughtKind.HasAFever or ThoughtKind.HasRot => -4,
            ThoughtKind.WearsAWeddingRing => RingRules.Mood,
            ThoughtKind.PlayedWithPet => PetRules.PlayMood, // EXTRA-3 (a espécie pode trocar: Pets.Played)
            ThoughtKind.HasAFamily => 3,
            ThoughtKind.Mourning => -12,
            ThoughtKind.LovelySquare => 5,
            ThoughtKind.HeardMusic => 6,
            ThoughtKind.ReturnedFromJourney => 8,
            ThoughtKind.BroughtCaptivesHome => 12,
            ThoughtKind.RemembersCaptivity => MarkRules.RemembersCaptivity,
            ThoughtKind.FriendNearby => BondRules.FriendNearby,
            ThoughtKind.FarFromFriend => BondRules.FarFromFriend,
            ThoughtKind.LostAFriend => BondRules.LostAFriend,
            ThoughtKind.FriendCameBack => BondRules.FriendCameBack,
            ThoughtKind.FamilyNearby => FamilyRules.FamilyNearby,
            ThoughtKind.FarFromFamily => FamilyRules.FarFromFamily,
            ThoughtKind.FamilyMourning => FamilyRules.FamilyMourning,
            ThoughtKind.TookInAChild => FamilyRules.TookInAChild,
            ThoughtKind.ChildNearby => MarkRules.ParentChildNearby,
            ThoughtKind.FounderAtHome => MarkRules.FounderAtHome,
            ThoughtKind.AnimalTaken => HerdRules.AnimalTakenMood,
            ThoughtKind.LostAnAnimal => HerdRules.LostAnimalMood,
            ThoughtKind.StarvedAtPost => OutpostRules.StarvedAtPostMood,
            ThoughtKind.InTheDark => -5,
            ThoughtKind.SawARelic => 3,
            ThoughtKind.LostTheBanner => Combat.LostBannerMood,
            ThoughtKind.LostPost => OutpostRules.LostPostMood,
            ThoughtKind.LongVigil => MilitiaRules.LongVigilMood,
            ThoughtKind.DefendedTheVillage => MilitiaRules.DefendedMood,
            ThoughtKind.HomelandAtWar => DiplomacyRules.HomelandMood,
            ThoughtKind.ShadeOfOldTree => 3,
            ThoughtKind.SawWhiteDeer => 5,
            ThoughtKind.DreamtWell => 5,
            ThoughtKind.UncertainTimes => GovernmentRules.UnrestMood,
            ThoughtKind.HardDecree => GovernmentRules.RationingMood,
            ThoughtKind.RoyalFeast => GovernmentRules.FeastMood,
            ThoughtKind.PromiseKept => GovernmentRules.PromiseMood,
            ThoughtKind.PromiseBroken => (sbyte)-GovernmentRules.PromiseMood,
            ThoughtKind.EarthShook => WorldEventRules.QuakeMood,
            ThoughtKind.AshInTheAir => WorldEventRules.AshMood,
            _ => 0,
        };

        /// <summary>How long a memory lasts, in days (0 for states).</summary>
        public static float DurationDays(ThoughtKind kind) => kind switch
        {
            ThoughtKind.SleptInBed => 1f,
            ThoughtKind.AteAtTable => 0.5f,
            ThoughtKind.EnjoyingSolitude => 0.25f,
            ThoughtKind.SavoredAMeal => 0.5f,
            ThoughtKind.TimeInNature => 0.5f,
            ThoughtKind.VariedMenu => 1f,
            ThoughtKind.SleptInOwnBed => 1f,
            ThoughtKind.AteInANicePlace or ThoughtKind.AteInALovelyPlace => 0.5f,
            ThoughtKind.SleptInACozyRoom or ThoughtKind.SleptInALovelyRoom or ThoughtKind.SleptInOwnRoom => 1f,
            ThoughtKind.HadAChat or ThoughtKind.SatByTheFire or ThoughtKind.GotAFruit => 0.5f,
            ThoughtKind.AteFavouriteFood => 0.5f,
            ThoughtKind.FavouriteThingNearby => 1f,
            ThoughtKind.SatInAFineChair => 0.5f,
            ThoughtKind.PlayedWithPet => 0.5f,
            ThoughtKind.Mourning => 3f,
            ThoughtKind.LovelySquare => 0.5f,
            ThoughtKind.HeardMusic => 0.5f,
            ThoughtKind.ReturnedFromJourney or ThoughtKind.BroughtCaptivesHome => 2f,
            ThoughtKind.FarFromFriend => BondRules.FarFromFriendDays,
            ThoughtKind.LostAFriend => BondRules.LostAFriendDays,
            ThoughtKind.FriendCameBack => BondRules.FriendCameBackDays,
            ThoughtKind.FamilyMourning => FamilyRules.FamilyMourningDays,
            ThoughtKind.TookInAChild => FamilyRules.TookInAChildDays,
            ThoughtKind.AnimalTaken or ThoughtKind.LostAnAnimal => HerdRules.GoneThoughtDays,
            ThoughtKind.StarvedAtPost => OutpostRules.StarvedAtPostDays,
            ThoughtKind.SawARelic => 1f,
            ThoughtKind.LostPost => OutpostRules.LostPostDays,
            ThoughtKind.LongVigil => MilitiaRules.LongVigilDays,
            ThoughtKind.DefendedTheVillage => MilitiaRules.DefendedDays,
            ThoughtKind.HomelandAtWar => DiplomacyRules.HomelandDays,
            ThoughtKind.DragonSlain => DragonRules.SlayerThoughtDays,
            ThoughtKind.DragonFire => 3f,
            ThoughtKind.DragonRoar => 0.5f,
            ThoughtKind.ShadeOfOldTree => 0.5f,
            ThoughtKind.SawWhiteDeer or ThoughtKind.DreamtWell => 1f,
            ThoughtKind.UncertainTimes => GovernmentRules.ReformUnrestDays,
            ThoughtKind.HardDecree or ThoughtKind.RoyalFeast => GovernmentRules.DecreeDays,
            ThoughtKind.PromiseKept or ThoughtKind.PromiseBroken => GovernmentRules.PromiseMoodDays,
            ThoughtKind.EarthShook or ThoughtKind.AshInTheAir => WorldEventRules.MoodHours / 24f,
            _ => 0f,
        };

        public static bool IsState(ThoughtKind kind) => DurationDays(kind) <= 0f;

        /// <summary>Remember something that happened: a thought of that kind already there is
        /// renewed, not doubled.</summary>
        public static void Add(DynamicBuffer<Thought> thoughts, ThoughtKind kind, double now)
        {
            double until = IsState(kind) ? double.PositiveInfinity : now + DurationDays(kind) * WorldTime.DayLength;
            for (int i = 0; i < thoughts.Length; i++)
            {
                if (thoughts[i].Kind != kind) continue;
                Thought t = thoughts[i];
                t.Value = Value(kind);
                t.Until = math.max(t.Until, until);
                thoughts[i] = t;
                return;
            }
            thoughts.Add(new Thought { Kind = kind, Value = Value(kind), Until = until });
        }

        public static void Add(EntityManager em, Entity v, ThoughtKind kind, double now)
        {
            if (!em.HasBuffer<Thought>(v)) return;
            // EXTRA-3: com o mascote no mesmo assentamento, o luto e o amigo morto duram menos.
            if (kind == ThoughtKind.FamilyMourning || kind == ThoughtKind.LostAFriend) now -= Pets.MourningCut(em, v) * WorldTime.DayLength;
            Add(em.GetBuffer<Thought>(v), kind, now);
        }

        /// <summary>A state thought on while its condition holds, gone when it does not.</summary>
        public static void Set(DynamicBuffer<Thought> thoughts, ThoughtKind kind, bool on)
        {
            for (int i = 0; i < thoughts.Length; i++)
            {
                if (thoughts[i].Kind != kind) continue;
                if (!on) thoughts.RemoveAt(i);
                return;
            }
            if (on) thoughts.Add(new Thought { Kind = kind, Value = Value(kind), Until = double.PositiveInfinity });
        }

        public static bool Has(DynamicBuffer<Thought> thoughts, ThoughtKind kind)
        {
            for (int i = 0; i < thoughts.Length; i++)
                if (thoughts[i].Kind == kind) return true;
            return false;
        }

        /// <summary>Forget memories whose time is up.</summary>
        public static void Expire(DynamicBuffer<Thought> thoughts, double now)
        {
            for (int i = thoughts.Length - 1; i >= 0; i--)
                if (thoughts[i].Until <= now) thoughts.RemoveAt(i);
        }

        /// <summary>The mood the thoughts add up to.</summary>
        public static float Mood(DynamicBuffer<Thought> thoughts)
        {
            int sum = 0;
            for (int i = 0; i < thoughts.Length; i++) sum += thoughts[i].Value;
            return Mood(sum);
        }

        public static float Mood(int sumOfValues) => math.clamp(Base + sumOfValues / 100f, Floor, 1f);

        /// <summary>The mood with bad thoughts weighed by a factor (the mourner's mark: less).</summary>
        public static float Mood(DynamicBuffer<Thought> thoughts, float badWeight)
        {
            if (badWeight == 1f) return Mood(thoughts);
            float sum = 0f;
            for (int i = 0; i < thoughts.Length; i++) sum += thoughts[i].Value < 0 ? thoughts[i].Value * badWeight : thoughts[i].Value;
            return math.clamp(Base + sum / 100f, Floor, 1f);
        }

        /// <summary>H3-3: uma lembrança com valor e prazo dados (o decreto, os tempos incertos): renovada, não somada.</summary>
        public static void AddFor(EntityManager em, Entity v, ThoughtKind kind, int value, double until)
        {
            if (!em.HasBuffer<Thought>(v)) return;
            DynamicBuffer<Thought> thoughts = em.GetBuffer<Thought>(v);
            for (int i = 0; i < thoughts.Length; i++)
            {
                if (thoughts[i].Kind != kind) continue;
                Thought t = thoughts[i];
                t.Value = (sbyte)value;
                t.Until = math.max(t.Until, until);
                thoughts[i] = t;
                return;
            }
            thoughts.Add(new Thought { Kind = kind, Value = (sbyte)value, Until = until });
        }

        /// <summary>H3-3: tira uma lembrança (o decreto que acabou antes do prazo).</summary>
        public static void Remove(EntityManager em, Entity v, ThoughtKind kind)
        {
            if (!em.HasBuffer<Thought>(v)) return;
            DynamicBuffer<Thought> thoughts = em.GetBuffer<Thought>(v);
            for (int i = thoughts.Length - 1; i >= 0; i--) if (thoughts[i].Kind == kind) thoughts.RemoveAt(i);
        }

        /// <summary>A state thought whose value varies (friends nearby): on with that value, off at 0.</summary>
        public static void SetValue(DynamicBuffer<Thought> thoughts, ThoughtKind kind, int value)
        {
            for (int i = 0; i < thoughts.Length; i++)
            {
                if (thoughts[i].Kind != kind) continue;
                if (value == 0) { thoughts.RemoveAt(i); return; }
                Thought t = thoughts[i];
                t.Value = (sbyte)value;
                thoughts[i] = t;
                return;
            }
            if (value != 0) thoughts.Add(new Thought { Kind = kind, Value = (sbyte)value, Until = double.PositiveInfinity });
        }

        /// <summary>Hours left of a memory, for the sheet; -1 for a state.</summary>
        public static float HoursLeft(in Thought t, double now) =>
            double.IsPositiveInfinity(t.Until) ? -1f : (float)math.max(0.0, (t.Until - now) / WorldTime.DayLength * 24.0);
    }

    /// <summary>Five steps of mood, shown the same way everywhere (the villager's frame, the
    /// citizens list, the sheet and the town's average), as the Stonehearth does.</summary>
    public enum MoodLevel : byte
    {
        Sad = 0,
        Down = 1,
        Content = 2,
        Happy = 3,
        Radiant = 4,
    }

    public static class MoodLevels
    {
        public const int Count = 5;

        /// <summary>Where each level starts: a villager with no thoughts (0.5) is content.</summary>
        public const float DownFrom = 0.35f, ContentFrom = 0.48f, HappyFrom = 0.64f, RadiantFrom = 0.8f;

        public static MoodLevel Of(float mood) =>
            mood >= RadiantFrom ? MoodLevel.Radiant
            : mood >= HappyFrom ? MoodLevel.Happy
            : mood >= ContentFrom ? MoodLevel.Content
            : mood >= DownFrom ? MoodLevel.Down
            : MoodLevel.Sad;

        public static string Name(MoodLevel level) => level switch
        {
            MoodLevel.Sad => "Triste",
            MoodLevel.Down => "Desanimado",
            MoodLevel.Content => "Contente",
            MoodLevel.Happy => "Alegre",
            _ => "Radiante",
        };

        /// <summary>Which way the mood is going: +1 up, -1 down, 0 steady (a change under 0.02 is steady).</summary>
        public static int Trend(float before, float now) => now - before > 0.02f ? 1 : before - now > 0.02f ? -1 : 0;
    }

    /// <summary>The mood an hour or two ago, sampled every game hour, for the sheet's trend arrow.</summary>
    public struct MoodHistory : IComponentData
    {
        /// <summary>The mood at the sample before the last one.</summary>
        public float HourAgo;
        public float LastSample;
        public double SampledAt;

        public const double Every = WorldTime.DayLength / 24.0;

        /// <summary>Take a sample when an hour has passed since the last.</summary>
        public void Sample(float mood, double now)
        {
            if (SampledAt > 0.0 && now - SampledAt < Every) return;
            HourAgo = SampledAt > 0.0 ? LastSample : mood;
            LastSample = mood;
            SampledAt = now;
        }
    }
}
