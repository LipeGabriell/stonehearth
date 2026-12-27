using Hearth.Voxels;
using Hearth.Voxels.Construction;

namespace Hearth.Village
{
    /// <summary>
    /// De onde vem o que nenhuma receita faz (a aba "Como fazer"). O mercador só negocia o que a vila dele
    /// produz e mais pão, tora, cama e concha: "compre no mercado" não é resposta para o resto. Um insumo
    /// novo sem linha aqui falha na varredura (PlaceCatalogTests).
    /// </summary>
    public static class ItemSources
    {
        public static string Hint(Item item) => item switch
        {
            Item.Log => "Marque árvores para cortar.",
            Item.Stone => $"Escave rocha ({BuildCredit.RockPerStone} blocos) ou junte {BuildCredit.LoosePerStone} fragmentos.",
            Item.IronOre or Item.TinOre or Item.CopperOre or Item.Coal or Item.SilverOre or Item.GoldOre => "Escave um veio desse minério.",
            Item.Clay => "Escave argila.",
            Item.Grain => "Fazendeiro · plante trigo.",
            Item.Dye => "Fazendeiro · plante flor de tinta.",
            Item.Flax or Item.Pumpkin or Item.Carrot or Item.Turnip => "Fazendeiro · plante em um campo.",
            Item.Hide => "Caçador · cace animais que fornecem pele.",
            Item.Wool => "Pastor · crie ovelhas.",
            Item.Egg => "Pastor · crie galinhas.",
            Item.Milk => "Pastor · ordenhe as vacas.",
            Item.Fish => "Pescador · pesque na água.",
            Item.Wax or Item.Honey => "Fazendeiro · colha nas colmeias.",
            Item.Apple => "Colha numa macieira.",
            Item.Herbs or Item.Berries => "Colha em arbustos de frutinhas.",
            Item.Mushroom => "Colha cogumelos.",
            // H4-1
            Item.Crystal => "Cavernas profundas · picareta de ferro.",
            Item.GlowMushroom => "Cavernas profundas · na beira dos lagos.",
            Item.BlindFish => "Pescador · nos lagos das cavernas profundas.",
            Item.CrawlerGland => "Cavernas profundas · rastejantes.",
            Item.StoneHeart => "Cavernas profundas · a sentinela de uma ruína.",
            // H4-3
            Item.ThickPelt => "Montanha gelada · cabra-montês e lobo-das-neves.",
            Item.GiantBearPelt => "Montanha gelada · o urso-gigante.",
            Item.GlacialCrystal => "Montanha gelada · picareta de ferro.",
            Item.Snowflower => "Montanha gelada · colha na encosta.",
            // H4-6
            Item.Obsidian => "Vulcão · picareta de ferro na encosta, ou leve água até a lava.",
            Item.Sulfur => "Vulcão · junto às fumarolas.",
            Item.BlackIronOre => "Vulcão · picareta de ferro nos túneis.",
            Item.IgneousCrystal => "Vulcão · picareta de ferro no ninho e nos túneis fundos.",
            Item.IgneousCore => "Vulcão · elemental de fogo, ou o tesouro do dragão.",
            Item.SalamanderHide => "Vulcão · salamandras na beira da lava.",
            Item.DragonScale => "Vença o dragão.",
            // H4-5
            Item.AncientLog => "Floresta ancestral · galhos caídos, ou derrube uma árvore ancestral.",
            Item.Sap => "Floresta ancestral · sangre uma árvore ancestral.",
            Item.Moonflower => "Floresta ancestral · colha à noite.",
            // H4-4
            Item.ScaledHide => "Pântano · lagarto-do-brejo.",
            Item.Silk => "Pântano · aranha gigante.",
            Item.Resin => "Pântano · sangre um salgueiro.",
            Item.Peat => "Pântano · escave sob a lama.",
            Item.SwampFlower => "Pântano · na beira d'água.",
            Item.ToxicFungus or Item.WitchWeed => "Pântano · dentro da mancha.",
            Item.Essence => "Pântano · criaturas corrompidas.",
            // H4-7
            Item.SkyIronOre => "Cratera de meteoro · escave.",
            Item.StarShard => "Cratera de meteoro · no centro.",
            _ => null,
        };

        /// <summary>A primeira ferramenta de um ofício que só o próprio ofício faz (hoje, o serrote): vem no
        /// estoque inicial de toda vila, e quem deixa o ofício a devolve. Null com ela no estoque.</summary>
        public static string FirstTool(Item tool, int inStock) => inStock > 0 ? null
            : $"{ItemCatalog.Name(tool)} do estoque inicial não está mais na vila; só um carpinteiro faz outro.";
    }
}
