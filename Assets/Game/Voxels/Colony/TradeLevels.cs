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
        // Um valor por nível, de Aprendiz a Mestre. Decisão do Felipe (22/12): para quem não
        // fabrica, Especialista e Mestre ganham um e dois degraus a mais do bônus que o ofício já
        // dá por nível, com o mesmo passo (quem fabrica tem a tabela de qualidade).

        /// <summary>Faixa de qualidade dos móveis (Qualities.Roll, a regra de antes, separada da
        /// qualidade nova por decisão do Felipe): 0 iniciante, 1, 2 no máximo.</summary>
        static readonly int[] FurnitureBand = { 0, 1, 2, 2, 2 };

        /// <summary>Degraus do Engenheiro (montagem −10% e alcance +5% por degrau).</summary>
        static readonly int[] EngineerRank = { 0, 1, 2, 3, 4 };

        /// <summary>Degraus de Guarda da milícia (+0,25 de ataque por degrau), pela experiência de Guarda guardada.</summary>
        static readonly int[] MilitiaRank = { 0, 1, 2, 3, 4 };

        /// <summary>Manejo de máquina de cerco: recarga +15% por degrau.</summary>
        static readonly int[] HandlingRank = { 0, 1, 2, 3, 4 };

        /// <summary>Experiência de arqueiro na balista: +1 de alcance por degrau.</summary>
        static readonly int[] ArcheryRank = { 0, 1, 2, 3, 4 };

        /// <summary>Ofício que não fabrica e não tinha bônus por nível: degraus do fator de
        /// trabalho geral (Especialista +1, Mestre +2 sobre o Experiente).</summary>
        static readonly int[] WorkRank = { 0, 0, 0, 1, 2 };

        /// <summary>O passo de cada degrau do fator de trabalho geral: o mesmo 10% por degrau que a
        /// montagem do Engenheiro usa. VALOR DE TESTE.</summary>
        public const float WorkStep = 0.1f;

        static int At(int[] table, int level) => table[math.clamp(level, 0, Count - 1)];

        public static int Furniture(int level) => At(FurnitureBand, level);
        public static int Engineer(int experience) => At(EngineerRank, Of(experience));
        public static int Militia(int experience) => At(MilitiaRank, Of(experience));
        public static int Handling(int experience) => At(HandlingRank, Of(experience));
        public static int Archery(int experience) => At(ArcheryRank, Of(experience));

        /// <summary>Ofícios que fabricam com qualidade (a tabela de qualidade é o benefício deles; o artesão de pedra não, e entra no fator geral) ou que já têm tabela própria
        /// por nível, ou especiais (Mago de Fogo, Druida): sem o fator de trabalho geral.</summary>
        public static bool HasOwnLevelBonus(Profession p) => p is Profession.Carpenter or Profession.Smith
            or Profession.Cook or Profession.Weaver or Profession.Tanner or Profession.Alchemist or Profession.Engineer
            or Profession.FireMage or Profession.Druid;

        /// <summary>O fator de trabalho geral pelo nível no ofício (1 até o Experiente; 1,1 e 1,2 no Especialista e no Mestre).</summary>
        public static float WorkFactor(Profession p, int experience) =>
            HasOwnLevelBonus(p) ? 1f : 1f + WorkStep * At(WorkRank, Of(experience));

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
