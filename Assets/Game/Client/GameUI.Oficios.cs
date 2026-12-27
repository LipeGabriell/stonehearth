using System.Collections.Generic;
using System.Text;
using Hearth.Village;
using Hearth.Voxels.Construction;
using Unity.Entities;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// A qualidade e o autor das peças onde a peça já aparece: a dica da pilha, a da arma e a da
    /// ferramenta na ficha, e o estoque na janela da oficina.
    /// </summary>
    public partial class GameUI
    {
        /// <summary>Quanto uma picareta ou um machado acelera o trabalho dele, com a qualidade ("" no resto).</summary>
        static string ToolNote(Item item, CraftQuality q = CraftQuality.Common)
        {
            float speed = Professions.ToolSpeed(item);
            return speed == 1f ? "" : (CraftQualities.ToolFor(item, TaskKind.Mine) ? "mineração " : "corte ") + Cozy.Change(speed * CraftQualities.ToolEffect(q));
        }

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
                string gain = ToolNote(p.Item, p.Quality);
                if (gain.Length > 0) sb.Append(" · ").Append(gain);
            }
            return sb.ToString();
        }
    }
}
