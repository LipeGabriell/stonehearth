using Unity.Entities;

namespace Hearth.Village
{
    /// <summary>The permanent form of government chosen by a regional center. Values are saved.</summary>
    public enum TownGovernment : byte { None, Kingdom, Republic, Federation, FrontierCouncil }

    public static class TownGovernments
    {
        public const int Count = 4;
        public const int AdditionalShippingUnits = 4;

        public static TownGovernment Of(EntityManager em) => TownPaths.Of(em).Government;

        public static bool CanChoose(EntityManager em) =>
            TownRanks.Of(em).Rank >= TownRanks.RegionalCenter && Of(em) == TownGovernment.None;

        public static bool Choose(EntityManager em, TownGovernment government)
        {
            if ((int)government < 1 || (int)government > Count || !CanChoose(em)) return false;
            ColonyPaths paths = TownPaths.Of(em);
            paths.Government = government;
            TownPaths.Set(em, paths);
            ColonyLog.Post(em, $"O Centro Regional adotou {Name(government)}. {Effect(government)}", MessageKind.Goal);
            return true;
        }

        public static bool Aligns(TownGovernment government, TownStance stance) => government switch
        {
            TownGovernment.Kingdom => stance == TownStance.Stronghold,
            TownGovernment.Republic => stance == TownStance.Peaceful,
            TownGovernment.Federation => stance == TownStance.Merchant,
            TownGovernment.FrontierCouncil => stance is TownStance.Merchant or TownStance.Stronghold,
            _ => false,
        };

        public static string Name(TownGovernment government) => government switch
        {
            TownGovernment.Kingdom => "Reinado",
            TownGovernment.Republic => "República",
            TownGovernment.Federation => "Federação Comercial",
            TownGovernment.FrontierCouncil => "Conselho de Fronteira",
            _ => "Sem governo regional",
        };

        public static string Ambition(TownGovernment government) => government switch
        {
            TownGovernment.Kingdom => "Bastião",
            TownGovernment.Republic => "Comunidade",
            TownGovernment.Federation => "Comércio",
            TownGovernment.FrontierCouncil => "Expansão",
            _ => "",
        };

        public static string Effect(TownGovernment government) => government switch
        {
            TownGovernment.Kingdom => "Vitórias sobre os orcs dão +5 pontos de amizade com todas as cidades conhecidas.",
            TownGovernment.Republic => "Ganhos de amizade com os vizinhos aumentam em 25%.",
            TownGovernment.Federation => "Compra 5% mais barato e vende 5% mais caro.",
            TownGovernment.FrontierCouncil => $"Cada ciclo de suprimento dos postos pode levar mais {AdditionalShippingUnits} unidades.",
            _ => "",
        };

        public static float VictoryBonus(TownGovernment government) => government == TownGovernment.Kingdom ? 0.05f : 0f;
        public static float RelationFactor(TownGovernment government) => government == TownGovernment.Republic ? 1.25f : 1f;
        public static float BuyFactor(TownGovernment government) => government == TownGovernment.Federation ? 0.95f : 1f;
        public static float SellFactor(TownGovernment government) => government == TownGovernment.Federation ? 1.05f : 1f;

        public static int OutpostShippingBudgetBonus(EntityManager em) =>
            Of(em) == TownGovernment.FrontierCouncil ? AdditionalShippingUnits : 0;
    }
}
