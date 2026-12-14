using Hearth.Village;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using System.Globalization;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// The market stall's window: which sides are ways in and which have a shelf. Laid out as the
    /// stall is seen on screen (the sides turn with the camera); the counter's side is fixed.
    /// </summary>
    public partial class GameUI
    {
        Entity _stall;
        Item? _expandedMarketItem;

        public void OpenStall(Entity stall)
        {
            _stall = stall;
            _expandedMarketItem = null;
            _windowTab = "Balcão";
            ColonyRenderSystem.Selected = Entity.Null;
            OpenWindow("barraca", "Balcão");
        }

        void StallWindow()
        {
            EntityManager em = Em;
            _windowTitle.text = "Barraca de venda";
            Tabs(new[] { "Balcão", "Preços" });
            _window.style.width = _windowTab == "Preços" ? 820 : 420;
            if (_stall == Entity.Null || !em.Exists(_stall) || !em.HasComponent<MechanicalPart>(_stall))
            {
                Add(Cozy.Text("Clique numa barraca de venda.", 13f, Cozy.InkSoft));
                return;
            }
            if (_windowTab == "Preços") { StallPrices(em); return; }
            MechanicalPart part = em.GetComponentData<MechanicalPart>(_stall);
            var hint = Cozy.Text("Lado aberto é entrada. Lado fechado ganha prateleira.", 13f, Cozy.Ink);
            hint.style.whiteSpace = WhiteSpace.Normal;
            hint.style.marginBottom = 8;
            Add(hint);

            // A 3 x 3 compass: the four sides where they face on screen, the stall in the middle.
            var grid = new VisualElement();
            grid.style.width = 3 * 124;
            grid.style.height = 3 * 68;
            grid.style.alignSelf = Align.Center;
            grid.style.position = Position.Relative;
            float yaw = Camera.main != null ? Camera.main.transform.eulerAngles.y : 0f;
            foreach (byte local in new[] { Stalls.Front, (byte)0, (byte)4, (byte)6 })
            {
                int3 o = Stalls.Outward(part, local);
                Vector3 seen = Quaternion.Euler(0f, -Mathf.Round(yaw / 90f) * 90f, 0f) * new Vector3(o.x, 0f, o.z);
                int col = 1 + Mathf.RoundToInt(seen.x), row = 1 - Mathf.RoundToInt(seen.z);
                VisualElement cell = local == Stalls.Front ? CounterTile() : StallSideButton(part, local);
                cell.style.position = Position.Absolute;
                cell.style.left = col * 124;
                cell.style.top = row * 68;
                grid.Add(cell);
            }
            var middle = Cozy.Text("barraca", 13f, Cozy.InkSoft, bold: true);
            middle.style.position = Position.Absolute;
            middle.style.left = 124 + 34;
            middle.style.top = 68 + 22;
            grid.Add(middle);
            Add(grid);

            var presets = Cozy.Row(8);
            presets.style.justifyContent = Justify.Center;
            presets.style.marginTop = 10;
            presets.Add(Cozy.Button("Tudo aberto", () => SetStallClosed(0), Cozy.CreamDark, 13f));
            Button back = Cozy.Button("Só o fundo aberto", () => SetStallClosed((ushort)((1 << 0) | (1 << 4))), Cozy.CreamDark, 13f);
            back.tooltip = "Prateleiras dos dois lados: para barracas lado a lado, numa feirinha.";
            presets.Add(back);
            Add(presets);
        }

        void StallPrices(EntityManager em)
        {
            Entity pile = Entity.Null;
            using (var q = em.CreateEntityQuery(typeof(Stockpile), typeof(StockpileSlot)))
            using (var all = q.ToEntityArray(Unity.Collections.Allocator.Temp))
                foreach (Entity p in all)
                    if (em.GetComponentData<Stockpile>(p).Container == _stall) { pile = p; break; }

            if (pile == Entity.Null)
            {
                Add(Cozy.Text("A barraca ainda não tem estoque. Coloque nela os produtos que quer vender.", 13f, Cozy.InkSoft));
                return;
            }

            var intro = Cozy.Text("Toque num produto para ver o histórico e ajustar o preço pedido.", 13f, Cozy.InkSoft);
            intro.style.whiteSpace = WhiteSpace.Normal;
            intro.style.marginBottom = 10;
            Add(intro);
            DynamicBuffer<StockpileSlot> slots = em.GetBuffer<StockpileSlot>(pile, true);
            bool any = false;
            var grid = new VisualElement();
            grid.style.flexDirection = FlexDirection.Row;
            grid.style.flexWrap = Wrap.Wrap;
            grid.style.justifyContent = Justify.FlexStart;
            Item? selected = _expandedMarketItem;
            bool selectedStillOnSale = false;
            for (int i = 0; i < slots.Length; i++)
            {
                StockpileSlot slot = slots[i];
                if (slot.Count <= 0) continue;
                bool seen = false;
                for (int j = 0; j < i; j++) seen |= slots[j].Count > 0 && slots[j].Item == slot.Item;
                if (seen) continue;
                any = true;
                Item item = slot.Item;
                selectedStillOnSale |= selected.HasValue && selected.Value == item;
                float cost = StockpileOps.AverageUnitCost(slots, item);
                int ask = MarketExchange.AskPrice(em, item, cost);
                float quote = MarketExchange.Price(em, item);
                bool expanded = selected.HasValue && selected.Value == item;

                var card = Cozy.Panel(Cozy.Column(), 9f);
                card.style.width = Length.Percent(expanded ? 100f : 31.8f);
                card.style.minWidth = expanded ? 0 : 225;
                card.style.marginBottom = 8;
                card.style.marginRight = expanded ? 0 : 8;
                card.style.backgroundColor = expanded ? Cozy.Paper : Cozy.Fundo;
                Button select = Cozy.Button("", () =>
                {
                    _expandedMarketItem = expanded ? (Item?)null : item;
                    RenderWindow();
                }, Cozy.CreamDark, 12f);
                select.style.width = Length.Percent(100f);
                select.style.paddingTop = 7;
                select.style.paddingBottom = 7;
                select.style.marginBottom = 0;
                var summary = Cozy.Column();
                summary.style.alignItems = Align.Center;
                summary.Add(Cozy.ItemIcon(item, 38f));
                var title = Cozy.Row(6f);
                title.style.width = Length.Percent(100f);
                title.style.justifyContent = Justify.Center;
                title.Add(Cozy.Text(ItemCatalog.Name(item), 14f, Cozy.Ink, bold: true));
                title.Add(Cozy.Text($"×{StockpileOps.Count(slots, item)}", 11f, Cozy.InkSoft));
                summary.Add(title);

                var prices = Cozy.Row(2f);
                prices.style.width = Length.Percent(100f);
                prices.style.justifyContent = Justify.SpaceAround;
                prices.Add(PriceCell("CUSTO", Money(cost), Cozy.InkSoft));
                prices.Add(PriceCell("MUNDO", Money(quote), Cozy.Ceu));
                prices.Add(PriceCell("PEDIDO", Money(ask), Cozy.Mel));
                summary.Add(prices);
                summary.Add(Cozy.Text(expanded ? "Fechar detalhes ▴" : "Ver mercado ▾", 10f, Cozy.InkSoft));
                select.Add(summary);
                card.Add(select);

                if (expanded)
                {
                    int margin = MarketExchange.Margin(em, item);
                    float[] history = MarketExchange.History(em, item, 14);
                    card.Add(Cozy.Text("Cotação global · últimos 14 dias", 12f, Cozy.InkSoft, bold: true));
                    card.Add(MarketChart(history));
                    var dates = Cozy.Row(4f);
                    dates.style.justifyContent = Justify.SpaceBetween;
                    dates.Add(Cozy.Text("14 dias atrás", 9f, Cozy.InkSoft));
                    dates.Add(Cozy.Text("Hoje", 9f, Cozy.InkSoft));
                    card.Add(dates);
                    var controls = Cozy.Row(8f);
                    controls.style.alignItems = Align.Center;
                    Button lower = Cozy.Button("−5%", () => { MarketExchange.SetMargin(Em, item, margin - 5); RenderWindow(); }, Cozy.CreamDark, 12f);
                    lower.tooltip = "Reduz a margem desejada em 5 pontos percentuais.";
                    controls.Add(lower);
                    controls.Add(Cozy.Text($"Margem {margin}%  ·  pedido {ask} moedas", 13f, Cozy.Ink, bold: true));
                    Button higher = Cozy.Button("+5%", () => { MarketExchange.SetMargin(Em, item, margin + 5); RenderWindow(); }, Cozy.Sage, 12f);
                    higher.tooltip = "Aumenta a margem desejada em 5 pontos percentuais.";
                    controls.Add(higher);
                    card.Add(controls);
                    var note = Cozy.Text("O vendedor tenta esse preço. A habilidade de Espírito influencia a negociação; se o pedido for alto demais, o comprador pode recusar ou fazer uma oferta menor.", 11f, Cozy.InkSoft);
                    note.style.whiteSpace = WhiteSpace.Normal;
                    card.Add(note);
                }
                grid.Add(card);
            }
            if (any) Add(grid);
            if (!selectedStillOnSale) _expandedMarketItem = null;
            if (!any) Add(Cozy.Text("A prateleira está vazia. Os preços aparecem quando houver produtos para vender.", 13f, Cozy.InkSoft));
        }

        VisualElement PriceCell(string label, string value, Color color)
        {
            var cell = Cozy.Column();
            cell.style.flexGrow = 1;
            cell.style.alignItems = Align.Center;
            cell.Add(Cozy.Text(label, 9f, Cozy.InkSoft, bold: true));
            cell.Add(Cozy.Text(value, 14f, color, bold: true));
            return cell;
        }

        static string Money(float value) => value.ToString("0.0", CultureInfo.GetCultureInfo("pt-BR"));

        static VisualElement MarketChart(float[] values)
        {
            var chart = new VisualElement();
            chart.style.flexDirection = FlexDirection.Row;
            chart.style.height = 108;
            chart.style.marginTop = 6;
            chart.style.marginBottom = 8;
            float min = values != null && values.Length > 0 ? values[0] : 0f;
            float max = min;
            if (values != null) for (int i = 1; i < values.Length; i++) { min = Mathf.Min(min, values[i]); max = Mathf.Max(max, values[i]); }
            float pad = Mathf.Max(0.25f, (max - min) * 0.2f);
            min = Mathf.Max(0f, min - pad); max += pad;
            var axis = Cozy.Column();
            axis.style.width = 40;
            axis.style.justifyContent = Justify.SpaceBetween;
            axis.Add(Cozy.Text(Money(max), 8f, Cozy.InkSoft));
            axis.Add(Cozy.Text(Money((min + max) * 0.5f), 8f, Cozy.InkSoft));
            axis.Add(Cozy.Text(Money(min), 8f, Cozy.InkSoft));
            chart.Add(axis);
            var plot = new VisualElement();
            plot.style.flexGrow = 1;
            plot.style.backgroundColor = Cozy.Fundo;
            plot.style.borderTopLeftRadius = plot.style.borderTopRightRadius = 4;
            plot.style.borderBottomLeftRadius = plot.style.borderBottomRightRadius = 4;
            plot.generateVisualContent += context =>
            {
                if (values == null || values.Length == 0) return;
                var painter = context.painter2D;
                float width = plot.contentRect.width;
                float height = plot.contentRect.height;
                const float left = 5f, right = 7f, top = 10f, bottom = 9f;
                float plotW = Mathf.Max(1f, width - left - right);
                float plotH = Mathf.Max(1f, height - top - bottom);
                for (int line = 0; line < 3; line++)
                {
                    float y = top + plotH * line / 2f;
                    painter.strokeColor = new Color(Cozy.Moldura.r, Cozy.Moldura.g, Cozy.Moldura.b, 0.55f);
                    painter.lineWidth = 1f;
                    painter.BeginPath(); painter.MoveTo(new Vector2(left, y)); painter.LineTo(new Vector2(left + plotW, y)); painter.Stroke();
                }
                painter.strokeColor = Cozy.Broto;
                painter.lineWidth = 2.5f;
                painter.lineCap = LineCap.Round;
                painter.lineJoin = LineJoin.Round;
                painter.BeginPath();
                for (int i = 0; i < values.Length; i++)
                {
                    float x = left + (values.Length <= 1 ? 0f : plotW * i / (values.Length - 1));
                    float y = top + (max - values[i]) / Mathf.Max(0.001f, max - min) * plotH;
                    if (i == 0) painter.MoveTo(new Vector2(x, y)); else painter.LineTo(new Vector2(x, y));
                }
                painter.Stroke();
            };
            chart.Add(plot);
            return chart;
        }

        static VisualElement CounterTile()
        {
            var tile = Cozy.Text("balcão", 13f, Cozy.WoodDark, bold: true);
            tile.style.width = 120;
            tile.style.height = 60;
            tile.style.unityTextAlign = TextAnchor.MiddleCenter;
            tile.style.backgroundColor = Cozy.Paper;
            tile.tooltip = "A frente da barraca: o balcão fica sempre aqui.";
            return tile;
        }

        Button StallSideButton(MechanicalPart part, byte local)
        {
            bool shelf = Stalls.HasShelf(part, local);
            Button b = Cozy.Button(shelf ? "prateleira" : "entrada", () => SetStallClosed((ushort)(part.Closed ^ (1 << local))),
                shelf ? Cozy.CreamDark : Cozy.Sage, 13f);
            b.style.width = 120;
            b.style.height = 60;
            b.tooltip = shelf ? "Clique para abrir: vira entrada" : "Clique para fechar com uma prateleira";
            return b;
        }

        void SetStallClosed(ushort closed)
        {
            MechanicsApi.SetClosed(Em, _stall, closed);
            Sounds.Ui("select", 0.35f);
            _refresh = 0f;
            RenderWindow();
        }
    }
}
