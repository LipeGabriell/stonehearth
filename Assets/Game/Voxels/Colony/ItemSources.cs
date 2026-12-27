using Hearth.Voxels;
using Hearth.Voxels.Construction;

namespace Hearth.Village
{
    /// <summary>
    /// De onde vem o que nenhuma receita faz (a aba "Como fazer"). O mercador só negocia o que a vila dele
    /// produz e mais pão, tora, cama e concha: "compre no mercado" não é resposta para o resto. É o campo
    /// <c>vem_de</c> da ficha do item; um insumo novo sem ele falha na varredura (PlaceCatalogTests).
    /// </summary>
    public static class ItemSources
    {
        public static string Hint(Item item) => ItemSheets.Of(item).Source;

        /// <summary>A primeira ferramenta de um ofício que só o próprio ofício faz (hoje, o serrote): vem no
        /// estoque inicial de toda vila, e quem deixa o ofício a devolve. Null com ela no estoque.</summary>
        public static string FirstTool(Item tool, int inStock) => inStock > 0 ? null
            : $"{ItemCatalog.Name(tool)} do estoque inicial não está mais na vila; só um carpinteiro faz outro.";
    }
}
