using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// Os cinco níveis de todo ofício, inclusive os militares (decisão de 22/12,
    /// specs/MECANICAS-APROVADAS-ASTRA.md): Aprendiz, Praticante, Experiente, Especialista e Mestre,
    /// pela experiência acumulada no ofício (guardada por ofício em TradeExperience).
    ///
    /// Os limiares de 200 e 600 são os das duas faixas de antes (experiente e especialista): o que
    /// pedia a faixa 1 pede Praticante, o que pedia a faixa 2 pede Experiente. Os benefícios que já
    /// existiam ficam no mesmo limiar de experiência e os que tinham degraus seguem pelas cinco
    /// faixas, sem baixar (o Mestre nunca abaixo do melhor de antes, o Aprendiz igual ao pior).
    /// As chances de qualidade de cada nível estão em CraftQualities.Chances.
    /// </summary>
    public static class TradeLevels
    {
        public const int Apprentice = 0, Practitioner = 1, Experienced = 2, Specialist = 3, Master = 4;
        public const int Count = 5;

        /// <summary>Experiência acumulada em que cada nível começa (números de teste, sem balanceamento final).</summary>
        public const int PractitionerAt = 200, ExperiencedAt = 600, SpecialistAt = 1500, MasterAt = 3500;

        public static int XpAt(int level) => level switch
        {
            Practitioner => PractitionerAt,
            Experienced => ExperiencedAt,
            Specialist => SpecialistAt,
            Master => MasterAt,
            _ => 0,
        };

        public static int Of(int experience) =>
            experience >= MasterAt ? Master : experience >= SpecialistAt ? Specialist
            : experience >= ExperiencedAt ? Experienced : experience >= PractitionerAt ? Practitioner : Apprentice;

        public static string Name(int level) => level switch
        {
            Practitioner => "praticante",
            Experienced => "experiente",
            Specialist => "especialista",
            Master => "mestre",
            _ => "aprendiz",
        };

        /// <summary>A experiência do próximo nível (0 no Mestre).</summary>
        public static int Next(int experience)
        {
            int level = Of(experience);
            return level >= Master ? 0 : XpAt(level + 1);
        }

        // ------------------------------------------------------------------ benefícios por nível
        // Um valor por nível, de Aprendiz a Mestre. Onde antes havia degraus, eles seguem até o
        // último que existia e param ali (nenhum benefício novo inventado).

        /// <summary>Faixa de qualidade dos móveis (Qualities.Roll, regra de antes, intocada até
        /// conciliar obra-prima e o título Artesão dedicado): 0 iniciante, 1, 2 no máximo.</summary>
        static readonly int[] FurnitureBand = { 0, 1, 2, 2, 2 };

        /// <summary>Degraus do Engenheiro (montagem −10% e alcance +5% por degrau, até 3). Antes o
        /// terceiro era o "mestre" assumido de 1 200 de experiência; agora é o Especialista.</summary>
        static readonly int[] EngineerRank = { 0, 1, 2, 3, 3 };

        /// <summary>Degraus de Guarda da milícia (+0,25 de ataque por degrau, até 3), pela experiência de Guarda guardada.</summary>
        static readonly int[] MilitiaRank = { 0, 1, 2, 3, 3 };

        /// <summary>Manejo de máquina de cerco: recarga +15% por degrau (antes, até a faixa 2).</summary>
        static readonly int[] HandlingRank = { 0, 1, 2, 2, 2 };

        /// <summary>Experiência de arqueiro na balista: +1 de alcance por degrau (antes, até a faixa 2).</summary>
        static readonly int[] ArcheryRank = { 0, 1, 2, 2, 2 };

        static int At(int[] table, int level) => table[math.clamp(level, 0, Count - 1)];

        public static int Furniture(int level) => At(FurnitureBand, level);
        public static int Engineer(int experience) => At(EngineerRank, Of(experience));
        public static int Militia(int experience) => At(MilitiaRank, Of(experience));
        public static int Handling(int experience) => At(HandlingRank, Of(experience));
        public static int Archery(int experience) => At(ArcheryRank, Of(experience));

        // Limiares que já existiam, pelo nome do nível em que caem agora.
        /// <summary>Promoção a ofício avançado (cozinheiro, pastor, cartógrafo, curtidor, arqueiro, engenheiro).</summary>
        public const int PromotionLevel = Practitioner;
        /// <summary>Promoção a cavaleiro (do guarda).</summary>
        public const int KnightLevel = Experienced;
        /// <summary>Aposentar-se, ensinar no treino (dobro) e a marca Mestre de antes.</summary>
        public const int SeniorLevel = Experienced;
        /// <summary>O treino no boneco ou no banco não leva além do Praticante.</summary>
        public const int TrainingCapXp = ExperiencedAt - 1;
    }
}
