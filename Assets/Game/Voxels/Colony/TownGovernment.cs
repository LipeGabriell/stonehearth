using Unity.Entities;

namespace Hearth.Village
{
    /// <summary>
    /// The form of government, chosen once the village is a City (H3-3; before, the regional
    /// centre), and changed only by a reform (<see cref="Governance.Reform"/>). Values are saved.
    /// </summary>
    public enum TownGovernment : byte { None, Kingdom, Republic, Federation, FrontierCouncil }

    public static class TownGovernments
    {
        public const int Count = 4;
        public const int AdditionalShippingUnits = 4;

        public static TownGovernment Of(EntityManager em) => TownPaths.Of(em).Government;

        /// <summary>H3-3: o governo é oferecido ao chegar a Cidade.</summary>
        public static bool CanChoose(EntityManager em) =>
            TownRanks.Of(em).Rank >= TownRanks.City && Of(em) == TownGovernment.None;

        public static bool Choose(EntityManager em, TownGovernment government)
        {
            if ((int)government < 1 || (int)government > Count || !CanChoose(em)) return false;
            ColonyPaths paths = TownPaths.Of(em);
            paths.Government = government;
            TownPaths.Set(em, paths);
            Governance.OnChosen(em, government, em.GetComponentData<WorldTime>(Hearth.Voxels.Construction.Colony.Ensure(em)).Seconds);
            ColonyLog.Post(em, $"A vila adotou {Name(government)}. {Effect(government)} Ação de governo: {Action(government)}.", MessageKind.Goal);
            return true;
        }

        public static string Name(TownGovernment government) => government switch
        {
            TownGovernment.Kingdom => "Reinado",
            TownGovernment.Republic => "República",
            TownGovernment.Federation => "Federação Comercial",
            TownGovernment.FrontierCouncil => "Conselho de Fronteira",
            _ => "Sem governo",
        };

        /// <summary>H3-3: a ação que só esse governo tem.</summary>
        public static string Action(TownGovernment government) => government switch
        {
            TownGovernment.Kingdom => "Decreto",
            TownGovernment.Republic => "Assembleia",
            TownGovernment.Federation => "Contratos",
            TownGovernment.FrontierCouncil => "Prefeitos fortes",
            _ => "",
        };

        /// <summary>H3-3: o que a ação abre, com o custo e o intervalo.</summary>
        public static string ActionDetail(TownGovernment government) => government switch
        {
            TownGovernment.Kingdom => $"um decreto por {GovernmentRules.DecreeDays:0} dias, {GovernmentRules.DecreeGapDays:0} dias entre um e outro; o governante é para a vida toda e o filho herda",
            TownGovernment.Republic => $"assembleia a cada {GovernmentRules.AssemblyEveryDays:0} dias: promessa de {GovernmentRules.PromiseDays:0} dias, ±{GovernmentRules.PromiseMood} de humor; reeleição a cada {GovernmentRules.ReelectEveryDays:0} dias",
            TownGovernment.Federation => $"até {GovernmentRules.MostContracts} contratos com vilas cordiais: {GovernmentRules.ContractDeliveries} entregas a cada {GovernmentRules.ContractEveryDays:0} dias, preço +{(GovernmentRules.ContractPremium - 1f) * 100f:0}% travado",
            TownGovernment.FrontierCouncil => $"+{GovernmentRules.CouncilDecisions} decisão por despacho, oficinas nos lotes, imposto {GovernmentRules.CouncilTaxPerAdultDay} por adulto",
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
