using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// Colocar (interface lote 7; pranchas colocar-oficinas e colocar-cercas): as categorias à esquerda, as
    /// peças com a miniatura do próprio modelo e o custo de verdade (o que falta em vermelho, o parcial como
    /// 1/2). Uma peça escolhida recolhe o menu numa faixa com o que ela faz, o custo e como girar.
    /// </summary>
    public partial class GameUI
    {
        /// <summary>The category the place menu shows.</summary>
        int _placeCat;
        string _placeSearch = "";

        static string[] PlaceCats => PlaceCatalog.Categories;
        static readonly string[] PlaceCatIcons = { "icones/hammer", "icones/espadas", "icons/cerca", "icones/sword", "icons/estrela", "icones/chair", "icones/award", "icons/engrenagem" };

        /// <summary>A miniatura de uma peça: o desenho aprovado do item dela, ou o próprio modelo, visto de cima e
        /// de lado; sem nenhum dos dois, o ícone do tipo.</summary>
        static VisualElement PieceArt(PartKind kind, float size, byte style = 0)
        {
            Item item = ObjectCosts.For(kind).Cost1;
            if (style == 0 && Recipes.Making(item) >= 0 && ItemCatalog.IsFurniture(item) && kind != PartKind.SideTable && Cozy.Sprite("itemicons/" + item.ToString().ToLowerInvariant()) != null)
                return Cozy.ItemIcon(item, size);
            Texture2D own = VoxPortrait.Model(ObjectArtRenderSystem.ModelsOf(kind, style));
            return own != null ? Cozy.Imagem(own, size) : Cozy.Icon(PlaceIcon(kind), Color.white, size * 0.8f);
        }

        /// <summary>O custo de uma peça em figuras: o número, e o que falta como "tem/precisa" em vermelho.</summary>
        static VisualElement Price(ObjectBuild cost, int coins, ColonyStock stock, int treasury, float icon = 24f, float text = 15f)
        {
            var row = Cozy.Row(0);
            row.name = "preco";
            row.style.marginBottom = 0;
            row.style.justifyContent = Justify.Center;
            row.pickingMode = PickingMode.Ignore;
            void One(VisualElement picture, int need, int have, string what)
            {
                if (need <= 0) return;
                picture.style.marginLeft = row.childCount > 0 ? 9 : 0;
                picture.style.marginRight = 4;
                row.Add(picture);
                Label l = Cozy.Txt(have >= need ? need.ToString() : $"{have}/{need}", text, have >= need ? Cozy.Creme : Cozy.Falta);
                l.tooltip = $"{what}: precisa {need}, tem {have}";
                row.Add(l);
            }
            One(Cozy.ItemIcon(cost.Cost1, icon), cost.Need1, stock.Get(cost.Cost1), ItemCatalog.Name(cost.Cost1));
            One(Cozy.ItemIcon(cost.Cost2, icon), cost.Need2, stock.Get(cost.Cost2), ItemCatalog.Name(cost.Cost2));
            One(Cozy.Icone("coins", icon), coins, treasury, "Moedas");
            return row;
        }

        /// <summary>O que falta para esta peça, numa frase curta (null: nada).</summary>
        static string Lacking(PartKind kind, byte style, ColonyStock stock, int treasury)
        {
            string blocked = PlaceCatalog.Blocked(Em, kind);
            if (blocked != null) return Capital(blocked);
            ObjectBuild cost = ObjectCosts.For(kind, style);
            var missing = new List<string>();
            if (stock.Get(cost.Cost1) < cost.Need1) missing.Add(ItemCatalog.CountName(cost.Cost1, cost.Need1 - stock.Get(cost.Cost1)));
            if (cost.Need2 > 0 && stock.Get(cost.Cost2) < cost.Need2) missing.Add(ItemCatalog.CountName(cost.Cost2, cost.Need2 - stock.Get(cost.Cost2)));
            int coins = PartCatalog.CoinCost(kind) - treasury;
            if (coins > 0) missing.Add($"{coins} moedas");
            return missing.Count == 0 ? null : "Falta " + string.Join(" e ", missing);
        }

        void PlaceMenu()
        {
            ToolController tools = ToolController.Instance;
            PartKind? inHand = tools != null && tools.Current == Tool.Place ? tools.PlaceKind : (PartKind?)null;
            if (_recolhido == "colocar" && inHand.HasValue)
            {
                VisualElement strip = FoldedStrip("colocar", PieceArt(inHand.Value, 64f, tools.StyleInHand), Capital(PartCatalog.Name(inHand.Value)), out VisualElement words, "Trocar peça");
                PieceCard(words, inHand.Value, tools);
                _submenu.Add(strip);
                return;
            }
            _recolhido = null;
            _placeCat = Mathf.Clamp(_placeCat, 0, PlaceCats.Length - 1);
            VisualElement panel = Cozy.PainelObra("Colocar", "chair", Cozy.Familia.Colocar, 1165f, CloseSubmenu, out VisualElement extra);
            panel.name = "colocar-menu";
            extra.Add(Cozy.Txt(VillageName.Of(Em), 15f, Cozy.FaixaNota));

            var cols = Cozy.Row(0);
            cols.style.marginBottom = 0;
            cols.style.alignItems = Align.Stretch;
            // O pé cresce com as escolhas da peça na mão (o modelo, a madeira): a grade cede o lugar.
            float below = !inHand.HasValue ? _placeCat == PlaceCatalog.Engineering ? 54f : 12f
                : 112f + (PartStyles.HasTiers(inHand.Value) ? 42f : 0f) + (PlaceCatalog.AncientChoice(inHand.Value) ? tools.AncientWood ? 76f : 52f : 0f);
            cols.style.height = ObraHeight(below);
            VisualElement rail = Cozy.Trilho(222f);
            for (int c = 0; c < PlaceCats.Length; c++)
            {
                int cat = c;
                VisualElement item = Cozy.ItemTrilho(Cozy.IconeOu(PlaceCatIcons[c], Color.white, 30f), PlaceCats[c], c == _placeCat && _placeSearch.Length == 0, () => { _placeCat = cat; _placeSearch = ""; OpenSubmenu("colocar"); }, 44f);
                item.name = "colocar-grupo-" + c;
                rail.Add(item);
            }
            cols.Add(rail);
            var right = Cozy.Trilho(100f);
            right.style.width = StyleKeyword.Auto;
            right.style.flexGrow = 1;
            right.style.flexShrink = 1;
            right.style.flexBasis = 0;
            right.style.minWidth = 0;
            right.style.marginRight = 0;
            right.style.paddingLeft = 12;
            var head = Cozy.Row(0);
            head.style.marginBottom = 8;
            head.style.flexShrink = 0;
            Label title = Cozy.Heading(PlaceCats[_placeCat], 20f);
            title.style.flexGrow = 1;
            head.Add(title);
            TypeBox search = SearchBox(_placeSearch, "Buscar peça", 210f, null, 36f);
            search.name = "colocar-busca";
            search.style.backgroundColor = Cozy.PocoFundo;
            search.style.marginRight = 8;
            head.Add(search);
            bool moving = tools != null && tools.Current == Tool.MovePart;
            Button move = Cozy.BotaoGuia(moving ? "Cancelar" : "Mover peça", () => UseTool(moving ? Tool.Select : Tool.MovePart), moving ? Cozy.BotaoTipo.Escolhido : Cozy.BotaoTipo.Normal, altura: 36f, tamanho: 15f);
            move.name = "colocar-mover";
            move.tooltip = "Clique numa peça já colocada para levá-la a outro lugar";
            head.Add(move);
            right.Add(head);
            ScrollView scroll = InnerScroll("colocar-rolagem");
            var grid = Cozy.Row(0);
            grid.name = "colocar-grade";
            grid.style.flexWrap = Wrap.Wrap;
            grid.style.alignItems = Align.Stretch;
            grid.style.marginBottom = 0;
            scroll.Add(grid);
            right.Add(scroll);
            cols.Add(right);
            panel.Add(cols);
            void Fill()
            {
                title.text = _placeSearch.Length > 0 ? "Busca" : PlaceCats[_placeCat];
                FillPlaceGrid(grid);
            }
            Fill();
            search.Changed += v => { _placeSearch = v ?? ""; Fill(); };

            // O pé: a peça na mão, ou o que ainda dá para fazer nesta categoria.
            if (inHand.HasValue)
            {
                var card = Cozy.Column();
                card.style.marginTop = 9;
                card.Add(Cozy.Heading(Capital(PartCatalog.Name(inHand.Value)), 18f));
                PieceCard(card, inHand.Value, tools);
                panel.Add(card);
            }
            else if (_placeCat == PlaceCatalog.Engineering)
            {
                var foot = Cozy.Row(0);
                foot.style.marginTop = 9;
                foot.style.marginBottom = 0;
                foot.Add(Cozy.Txt($"Corrente no estoque: {Colony.Stock(Em).Get(Item.Chain)}", 15f, Cozy.CremeSuave));
                foot.Add(Cozy.Grow());
                Button chain = Cozy.BotaoGuia("Ligar rodas dentadas", () => UseTool(Tool.Chain), altura: 36f, tamanho: 15f);
                chain.name = "colocar-corrente";
                chain.tooltip = $"Clique numa roda dentada e depois na outra. Os eixos precisam ser paralelos, no mesmo plano, a até {Chains.Reach} blocos e sem obstáculo entre eles. Gasta 1 corrente.";
                foot.Add(chain);
                panel.Add(foot);
            }
            _submenu.Add(panel);
        }

        void FillPlaceGrid(VisualElement grid)
        {
            grid.Clear();
            ToolController tools = ToolController.Instance;
            ColonyStock stock = Colony.Stock(Em);
            int coins = Em.GetComponentData<Treasury>(Colony.Ensure(Em)).Coins;
            var kinds = new List<PartKind>();
            if (_placeSearch.Length == 0) kinds.AddRange(PlaceCatalog.Shown(Em, _placeCat));
            else
                for (int c = 0; c < PlaceCats.Length; c++)
                    foreach (PartKind k in PlaceCatalog.Shown(Em, c))
                        if (PtBr.CompareInfo.IndexOf(PartCatalog.Name(k), _placeSearch, System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace) >= 0) kinds.Add(k);
            PartKind? inHand = tools != null && tools.Current == Tool.Place ? tools.PlaceKind : (PartKind?)null;
            const int across = 5;
            for (int i = 0; i < kinds.Count; i++)
            {
                PartKind kind = kinds[i];
                string lacking = Lacking(kind, 0, stock, coins);
                VisualElement cell = Cozy.Peca(PieceArt(kind, 74f), Capital(PartCatalog.Name(kind)), inHand == kind, PlaceCatalog.Blocked(Em, kind) != null, () => TakePiece(kind));
                cell.name = "place-" + kind;
                cell.style.width = Length.Percent(19.2f);
                cell.style.minHeight = 142;
                cell.style.marginRight = i % across == across - 1 ? 0 : Length.Percent(1f);
                cell.style.marginBottom = 7;
                VisualElement price = Price(ObjectCosts.For(kind), PartCatalog.CoinCost(kind), stock, coins);
                price.style.marginTop = 4;
                cell.Add(price);
                string what = PlaceDescription(kind);
                cell.tooltip = what + (what.Length > 0 && lacking != null ? "\n" : "") + (lacking != null ? lacking + "." : "");
                grid.Add(cell);
            }
            if (kinds.Count == 0) grid.Add(Cozy.Txt("Nenhuma peça encontrada", 16f, Cozy.CremeSuave));
        }

        /// <summary>Uma peça na mão: o menu se recolhe e o mundo fica livre.</summary>
        void TakePiece(PartKind kind)
        {
            ToolController tools = ToolController.Instance;
            if (tools == null) return;
            tools.PlaceKind = kind;
            tools.Orientation = 0;
            PickTool(Tool.Place);
            Fold("colocar");
        }

        /// <summary>O que dizer de uma peça na mão: o que faz, o custo, o que falta (com o caminho para fazer), as
        /// escolhas dela e as teclas.</summary>
        void PieceCard(VisualElement into, PartKind kind, ToolController tools)
        {
            ColonyStock stock = Colony.Stock(Em);
            int coins = Em.GetComponentData<Treasury>(Colony.Ensure(Em)).Coins;
            byte style = tools.StyleInHand;
            ObjectBuild cost = ObjectCosts.For(kind, style);
            var card = Cozy.Column();
            card.name = "place-card";
            into.Add(card);
            string what = PlaceDescription(kind);
            if (what.Length > 0) card.Add(Cozy.Txt(what, 15f, Cozy.CremeSuave, wrap: true));
            var line = Cozy.Row(0);
            line.style.flexWrap = Wrap.Wrap;
            line.style.marginTop = 5;
            line.style.marginBottom = 0;
            void Put(VisualElement e, float gap = 16f) { e.style.marginRight = gap; line.Add(e); }
            Put(Price(cost, PartCatalog.CoinCost(kind), stock, coins, 26f, 16f));
            string lacking = Lacking(kind, style, stock, coins);
            if (lacking != null) Put(Cozy.Txt(lacking, 15f, Cozy.Falta));
            int recipe = Recipes.Making(cost.Cost1);
            if (lacking != null && recipe >= 0 && stock.Get(cost.Cost1) < cost.Need1)
            {
                Button how = Cozy.BotaoGuia("Como fazer", () => ShowRecipeTree(recipe), altura: 32f, tamanho: 14f);
                how.name = "colocar-como-fazer";
                Put(how);
            }
            Put(Cozy.Key(KeyBindings.Label(GameAction.Rotate)), 6f);
            Put(Cozy.Txt("Girar", 15f));
            if (kind == PartKind.Fence)
            {
                Put(Cozy.Key("Shift"), 6f);
                Put(Cozy.Txt("e arrastar: cercado retangular", 15f));
            }
            card.Add(line);
            if (PartStyles.HasTiers(kind))
            {
                // Tosco, comum e fino (PartStyles): o que muda é o custo e a beleza.
                byte[] tiers = { PartStyles.Rough, PartStyles.Common, PartStyles.Fine };
                string[] names = { "Tosco", "Comum", "Fino" };
                var row = Cozy.Row(0);
                row.name = "colocar-modelo";
                row.style.marginTop = 6;
                row.style.marginBottom = 0;
                for (int i = 0; i < tiers.Length; i++)
                {
                    byte tier = tiers[i];
                    VisualElement f = Cozy.Filtro($"{names[i]} · beleza {PartCatalog.Beauty(kind, tier).ToString("0.#", PtBr)}", tools.PlaceStyle == tier, () => { tools.PlaceStyle = tier; OpenSubmenu("colocar"); }, altura: 32f, tamanho: 14f);
                    f.name = "modelo-" + i;
                    row.Add(f);
                }
                card.Add(row);
            }
            if (PlaceCatalog.AncientChoice(kind))
            {
                var choice = Cozy.Column();
                choice.style.marginTop = 6;
                AncientChoice(choice, tools, () => OpenSubmenu("colocar"));
                if (tools.AncientWood) choice.Add(Cozy.Txt("Aguenta o dobro contra arrombamento, e a lava não queima", 15f, Cozy.CremeSuave, wrap: true));
                card.Add(choice);
            }
        }
    }
}
