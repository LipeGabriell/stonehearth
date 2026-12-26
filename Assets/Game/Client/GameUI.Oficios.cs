using System.Collections.Generic;
using System.Text;
using Hearth.Village;
using Hearth.Voxels.Construction;
using Unity.Entities;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// Ofícios (lote 1), o mínimo de tela para a mecânica ser usável e testável enquanto a tela
    /// nova de Ofícios é refeita por outra pessoa: a qualidade e o autor das peças onde a peça já
    /// aparece (dica da pilha, ficha do aldeão) e, em cada pedido da aba de pedidos, quem o faz
    /// (Automático ou um artesão, com as chances de cada um), os insumos que faltam em vermelho e
    /// as quantidades parciais. Provisório (specs/PENDENCIAS-TELA-E-ARTE.md).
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

        /// <summary>Na linha de um pedido: os insumos do lote (o que falta em vermelho, "1/2") e o
        /// artesão (Automático ou o escolhido; cada clique passa ao próximo apto).</summary>
        void OrderCraftLine(VisualElement text, VisualElement row, Entity order, in ProductionOrder o)
        {
            EntityManager em = Em;
            if (o.Finished) return;
            var inputs = Cozy.Row(6);
            inputs.style.flexWrap = Wrap.Wrap;
            foreach ((Item item, int have, int need) in OrderArtisans.Inputs(em, order))
                inputs.Add(Cozy.LinhaCusto(item, need, have, 18f, 12f)); // o que falta em terracota, parcial "1/2"
            text.Add(inputs);

            List<OrderArtisans.Candidate> able = OrderArtisans.Candidates(em, order);
            string current = o.ArtisanId == 0 ? "Automático" : o.ArtisanName.ToString();
            Button who = Cozy.Button(current, () =>
            {
                if (!Em.Exists(order)) return;
                ProductionOrder now = Em.GetComponentData<ProductionOrder>(order);
                List<OrderArtisans.Candidate> list = OrderArtisans.Candidates(Em, order);
                int at = list.FindIndex(c => c.Id == now.ArtisanId);
                int next = now.ArtisanId == 0 ? 0 : at + 1;
                OrderArtisans.Reserve(Em, order, next < list.Count ? list[next].Id : 0, next < list.Count ? list[next].Name : null);
                RenderWindow();
            }, o.ArtisanId == 0 ? Cozy.CreamDark : Cozy.Honey, 12f);
            var tip = new StringBuilder();
            foreach (OrderArtisans.Candidate c in able)
            {
                if (tip.Length > 0) tip.Append('\n');
                tip.Append($"{c.Name} ({TradeLevels.Name(c.Level)})");
                for (int q = 0; q < c.Chances.Length; q++)
                    tip.Append(q == 0 ? ": " : " · ").Append($"{CraftQualities.Name((CraftQuality)q)} {UnityEngine.Mathf.RoundToInt(c.Chances[q] * 100f)}%");
            }
            who.tooltip = tip.ToString();
            row.Add(who);
        }
    }
}
