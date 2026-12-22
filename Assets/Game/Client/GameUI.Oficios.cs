using System.Text;
using Hearth.Village;
using Hearth.Voxels.Construction;
using Unity.Entities;

namespace Hearth.Client
{
    /// <summary>
    /// Ofícios (lote 1), o mínimo de tela para a mecânica ser usável e testável enquanto a tela
    /// nova de Ofícios é refeita por outra pessoa: a qualidade e o autor das peças onde a peça já
    /// aparece (dica da pilha, ficha do aldeão). Provisório (specs/PENDENCIAS-TELA-E-ARTE.md).
    /// </summary>
    public partial class GameUI
    {
        /// <summary>As peças notáveis de um item que um guardião tem, uma por linha ("" sem nenhuma).</summary>
        static string PiecesNote(EntityManager em, Entity holder, Item item)
        {
            if (!Pieces.Has(em, holder)) return "";
            var sb = new StringBuilder();
            foreach (Piece p in Pieces.Of(em, holder))
            {
                if (p.Item != item && item != default) continue;
                if (item == default && !CraftQualities.IsGear(p.Item)) continue;
                sb.Append('\n').Append(p.Count > 1 ? $"{p.Count}× " : "").Append(Pieces.Describe(p));
            }
            return sb.ToString();
        }
    }
}
