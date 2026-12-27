namespace Hearth.Village
{
    /// <summary>Os números do dragão e das criaturas do vulcão (H4-6, Parte C).</summary>
    public static class DragonRules
    {
        public const float Health = 600f, Attack = 8f, Defense = 4f;
        /// <summary>A cauda: quem está a até tanto atrás dele (4 de dano, derruba por 3 s).</summary>
        public const float TailAttack = 4f, TailReach = 3f, TailDownSeconds = 3f;
        /// <summary>O sopro no chão: cone de tanto, a cada tanto.</summary>
        public const float GroundBreathReach = 10f, GroundBreathSeconds = 12f;
        public const float BiteReach = 3f;
        /// <summary>Visto de qualquer lugar a até tanto da câmera, em voo (a exceção à regra de vista).</summary>
        public const float SeenFrom = 400f;
        /// <summary>Dorme 3 dias em cada 4; voa no quarto.</summary>
        public const int CycleDays = 4, SleepDays = 3;
        public const int LapsMin = 2, LapsMax = 3;
        /// <summary>Uma volta pelo território dura tanto (horas de jogo); a altura do voo sobre o chão.</summary>
        public const float LapHours = 1f, FlyHeight = 40f;
        /// <summary>Presa selvagem a até tanto do vulcão; sem ela, um animal de cercado; sem isso, Ira +5.</summary>
        public const float HuntReach = 150f;
        public const float HungryIre = 5f;
        // A Ira.
        public const float MaxIre = 100f, IreFallPerDay = 5f;
        public const float AngryAt = 60f, FuriousAt = 90f;
        public const float IreVisitorPerHour = 2f, IreCrystal = 10f, IreTreasure = 30f, IreWounded = 50f, IreTownPerDay = 1f, IreElemental = 5f;
        public const int TownPeople = 6;
        public const float IreOffering = 20f, IreCalm = 20f, IreAfterAttack = 30f;
        /// <summary>Irado: vai ao assentamento mais perto no território ou a até tanto além dele.</summary>
        public const float AttackBeyond = 150f;
        public const int Passes = 3;
        /// <summary>O sopro em voo: uma faixa de tanto por tanto, tira tanto da vida de quem está nela.</summary>
        public const float BreathLength = 12f, BreathWidth = 3f, BreathHurt = 0.4f;
        /// <summary>Caravana no território com ele voando: chance de ser atacada.</summary>
        public const float CaravanChance = 0.2f;
        /// <summary>No ar: com tanto de dano de balista num voo, cai por tanto tempo.</summary>
        public const float FallDamage = 120f, FallSeconds = 60f;
        /// <summary>Derrubado, o tempo de despencar e se pôr de pé, em que não morde nem sopra.</summary>
        public const float GetsUpSeconds = 5f;
        /// <summary>Com tanto da vida, foge (e deixa o mundo); dormindo, recupera tanto por dia.</summary>
        public const float FleeAt = 0.25f, SleepMendPerDay = 0.05f;
        /// <summary>Roubar dormindo: chance de acordar por peça tirada.</summary>
        public const float WakeChance = 0.15f;
        // O tesouro.
        public const int TreasureGold = 40, TreasureJewels = 6, TreasureRelics = 2, TreasureCrystals = 6, TreasureCores = 2;
        public const int ScalesDead = 8, ScalesFled = 2;
        /// <summary>O crânio: pontos de rank, o pensamento por tantos dias, a Coragem do Matador.</summary>
        public const int SkullRank = 100;
        public const int SlayerThought = 10;
        public const float SlayerThoughtDays = 10f;
        public const float SlayerCourage = 15f;
        /// <summary>A armadura de escamas: defesa +3.</summary>
        public const float ScaleDefense = 3f;
        public const int ArmorScales = 4, ArmorBars = 2;
        /// <summary>O ritmo de olhar a rotina, a Ira e o território (uma vez por hora de jogo).</summary>
        public const float RoutineHours = 1f;
        public const float FlySpeed = 18f, GroundSpeed = 3f;
    }

    /// <summary>Os números das criaturas menores do vulcão (H4-6, Parte C).</summary>
    public static class VolcanoCreatureRules
    {
        public const float BeetleHealth = 30f, BeetleAttack = 1.5f, BeetleDefense = 3f, BeetleCurled = 5f, BeetleCurlSeconds = 5f;
        public const int BeetleMeat = 2, BeetleObsidian = 1;
        public const float SalamanderHealth = 18f, SalamanderAttack = 2.5f, SalamanderDefense = 1f;
        public const float SalamanderReach = 5f, SalamanderBurnPerSecond = 0.05f, SalamanderBurnSeconds = 4f;
        public const int SalamandersMin = 6, SalamandersMax = 10;
        public const float ElementalHealth = 50f, ElementalAttack = 4f, ElementalDefense = 1f;
        public const float ElementalEveryDays = 3f;
        public const int ElementalsMax = 3;
        /// <summary>Não entra em água nem a até tanto dela; na chuva perde tanto da vida por segundo.</summary>
        public const float ElementalWaterReach = 2f, ElementalRainHurt = 0.02f;
        public const int ElementalCoreOneIn = 3;
        public const int SulfurRegrowDays = 6;
        /// <summary>A fumarola: um jato de tanto a cada 20 a 40 s; quem está em cima perde tanto; um instante antes ela avisa.</summary>
        public const float JetSeconds = 3f, JetEveryMin = 20f, JetEveryMax = 40f, JetHurt = 0.1f, JetWarnSeconds = 1f;
        public const float Speed = 2f, Melee = 1.8f, SeenReach = 24f, LookSeconds = 0.5f;
    }
}

namespace Hearth.Village
{
    /// <summary>As receitas do vulcão (H4-6, Parte B).</summary>
    public static class VolcanoRecipes
    {
        /// <summary>Traje de salamandra: 3 couros (Curtidor).</summary>
        public const int SuitHides = 3;
        /// <summary>Flechas de obsidiana: 1 obsidiana e 1 tora dão 20; o Arqueiro que as tem ataca com +1.</summary>
        public const int Arrows = 20;
        public const float ArrowAttack = 1f;
        /// <summary>Pote incendiário: 1 enxofre e 1 cera dão 2 (o vaso da spec fica fora: a receita tem dois insumos).</summary>
        public const int Pots = 2;
        public const int PotBurnRadius = 2;
        public const float PotHurtPerSecond = 0.2f, PotHurtSeconds = 3f;
        /// <summary>Poste de oferenda: 2 toras (Carpinteiro).</summary>
        public const int PostLogs = 2;
        /// <summary>Ferramenta de aço negro trabalha a tanto (a de ferro, 1,3); a espada dá ao Guarda tanto de ataque.</summary>
        public const float BlackToolSpeed = 1.5f, BlackSwordAttack = 5.5f;
        /// <summary>Cinza como adubo: 1 por canteiro de 9 blocos, a próxima colheita cresce tanto mais rápido.</summary>
        public const int AshPerPlot = 1, AshPlotBlocks = 9;
        public const float AshGrowth = 1.25f;
    }
}
