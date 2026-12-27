using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// Colher e Zonas (interface lote 8; pranchas colher e zonas-*): uma linha de ferramentas no tecido verde da
    /// família, e as opções da zona escolhida num cartão que se abre acima dela. O cartão do pasto mostra a
    /// área e quantos bichos cabem enquanto se arrasta, para ovelhas ou gado.
    /// </summary>
    public partial class GameUI
    {
        /// <summary>The zone chosen in the zones submenu ("" for none yet).</summary>
        string _zoneKind = "";
        /// <summary>Onde se abrem as opções acima do tecido.</summary>
        VisualElement _acima;

        /// <summary>O tecido, ou a madeira, de cada menu; e o cartão de cima vazio (chamado a cada abertura).</summary>
        void VestirMenu(string kind)
        {
            _acima?.Clear();
            if (_recolhido != null && _recolhido != kind) _recolhido = null;
            if (_pano == null) return;
            _pano.SemPano = kind is "construir" or "colocar";
            _pano.Cor = kind is "colher" ? Cozy.Familia.Colher : kind is "zonas" ? Cozy.Familia.Zonas : (Cozy.Familia?)null;
        }

        /// <summary>O menu fechou: o cartão de cima vai com ele, e o próximo abre inteiro.</summary>
        void DespirMenu()
        {
            _acima?.Clear();
            _recolhido = null;
        }

        void PorAcima(VisualElement card)
        {
            if (_acima == null)
            {
                _acima = new VisualElement { name = "menu-acima", pickingMode = PickingMode.Ignore };
                _acima.style.alignItems = Align.Center;
                VisualElement bottom = _submenu.parent;
                bottom.Insert(bottom.IndexOf(_submenu), _acima);
            }
            _acima.Add(card);
        }

        /// <summary>O corpo de um menu de tecido: o título à esquerda, o estado à direita, a linha de botões.</summary>
        VisualElement ClothMenu(string title, string note, float width, out VisualElement tiles)
        {
            var body = Cozy.Column();
            body.style.width = width;
            var head = Cozy.Row(0);
            head.style.marginBottom = 8;
            Label t = Cozy.Heading(title, 24f, Cozy.Hex(0xFFF2C2));
            t.style.flexGrow = 1;
            head.Add(t);
            Label n = Cozy.Txt(note ?? "", 15f, Cozy.Hex(0xFFF0C9));
            n.name = "menu-nota";
            head.Add(n);
            body.Add(head);
            tiles = Cozy.Row(0);
            tiles.style.marginBottom = 0;
            body.Add(tiles);
            _submenu.Add(body);
            return body;
        }

        // ------------------------------------------------------------------ colher

        void HarvestMenu()
        {
            Tool now = ToolController.Instance != null ? ToolController.Instance.Current : Tool.Select;
            ColonyStock stock = Colony.Stock(Em);
            int saplings = stock.Get(Item.Sapling), herbs = stock.Get(Item.Herbs);
            string note = now == Tool.HerbArea ? (herbs == 1 ? "1 erva no estoque" : $"{herbs} ervas no estoque") : saplings == 1 ? "1 muda no estoque" : $"{saplings} mudas no estoque";
            ClothMenu("Colher", note, 1090f, out VisualElement tiles);
            void Put(string key, string icon, string label, Tool tool, string tip, GameAction? shortcut = null, bool last = false)
            {
                string keys = shortcut.HasValue ? KeyBindings.Label(shortcut.Value) : "";
                VisualElement b = Cozy.BotaoTecido(icon, label, now == tool, () => { PickTool(tool); OpenSubmenu("colher"); }, tip + (keys.Length > 0 ? $" Atalho: {keys}." : ""), last, 42f, 15f);
                b.name = "colher-" + key;
                tiles.Add(b);
            }
            Put("priorizar", "urgente", "Priorizar", Tool.PriorityHaul, "Arraste sobre os itens no chão para recolhê-los primeiro.");
            Put("cortar", "cortar", "Cortar árvores", Tool.Chop, "Clique nas árvores, ou arraste: os lenhadores cortam e as toras vão ao estoque.", GameAction.Chop);
            Put("frutos", "frutos", "Colher frutos", Tool.Forage, "Arbustos, cogumelos e frutíferas maduras: os moradores colhem e levam ao estoque.");
            Put("ervas", "ervas", "Ervas", Tool.HerbArea, "Arraste a área onde o herborista colhe ervas primeiro.");
            Put("escavar", "escavar", "Escavar", Tool.Mine, $"Arraste uma caixa: os mineradores escavam. A rocha dá 1 pedra a cada {BuildCredit.RockPerStone} blocos.", GameAction.Mine);
            Put("plantar", "muda", "Plantar árvore", Tool.PlantTree, "Clique no chão: um fazendeiro praticante planta uma muda do estoque.", last: true);
        }

        // ------------------------------------------------------------------ zonas

        /// <summary>Captures: the zones submenu with one zone chosen.</summary>
        void ZonesFor(string kind)
        {
            _zoneKind = kind;
            OpenSubmenu("zonas");
        }

        void ZonesMenu()
        {
            EntityManager em = Em;
            ToolController tools = ToolController.Instance;
            Tool now = tools != null ? tools.Current : Tool.Select;
            _zoneKind = now switch { Tool.Stockpile => "estoque", Tool.Field => "campo", Tool.Pasture => "pasto", Tool.Coop => "galinheiro", Tool.HuntingArea => "caca", _ => _zoneKind };
            Entity colony = Colony.Ensure(em);
            WorldTime time = em.GetComponentData<WorldTime>(colony);
            Weather weather = WeatherSystem.Of(em);
            float rain = WeatherSystem.GrowthFactor(weather, time.Seconds);

            string wet = weather.Raining ? "Chovendo" : rain > 1f ? "Chão molhado" : rain < 1f ? "Seco" : "Sem chuva";
            ClothMenu("Zonas", $"{WorldTime.SeasonName(time.Season)} · {wet}" + (rain != 1f ? $" ({Cozy.Change(rain)} de crescimento)" : ""), 926f, out VisualElement tiles);
            Label note = _submenu.Q<Label>("menu-nota");
            note.tooltip = "Na chuva e por 6 h depois, as plantações crescem 50% mais rápido. Após 3 dias sem chuva, 30% mais devagar.";
            note.pickingMode = PickingMode.Position;
            bool cattle = tools != null && tools.PastureKind == AnimalKind.Cattle;
            void Zone(string key, string label, string icon, Tool tool, GameAction? shortcut = null, bool last = false)
            {
                string keys = shortcut.HasValue ? KeyBindings.Label(shortcut.Value) : "";
                VisualElement b = Cozy.BotaoTecido(icon, label, _zoneKind == key, () => { _zoneKind = key; PickTool(tool); OpenSubmenu("zonas"); }, keys.Length > 0 ? $"Atalho: {keys}" : null, last);
                b.name = "zona-" + key;
                tiles.Add(b);
            }
            Zone("estoque", "Estoque", "estoque", Tool.Stockpile, GameAction.Stockpile);
            Zone("campo", "Campo", "campo", Tool.Field, GameAction.Field);
            Zone("pasto", "Pasto", cattle ? "gado" : "pasto", Tool.Pasture);
            Zone("galinheiro", "Galinheiro", "galinheiro", Tool.Coop);
            Zone("caca", "Caça", "caca", Tool.HuntingArea, last: true);

            switch (_zoneKind)
            {
                case "estoque": PorAcima(StockCardAbove(tools)); break;
                case "campo": PorAcima(CropCard(tools, time, rain)); break;
                case "pasto":
                case "galinheiro": PorAcima(PenCard(tools, _zoneKind == "galinheiro" ? AnimalKind.Hen : tools.PastureKind)); break;
                case "caca": PorAcima(HuntCard(em, colony)); break;
            }
        }

        static VisualElement AboveHead(string title, string icon, string note, out VisualElement row)
        {
            row = Cozy.Row(0);
            row.style.marginBottom = 9;
            if (icon != null)
            {
                VisualElement i = Cozy.Icone(icon, 36f);
                i.style.marginRight = 10;
                row.Add(i);
            }
            Label t = Cozy.Heading(title, 21f);
            t.style.flexGrow = 1;
            row.Add(t);
            if (note != null) row.Add(Cozy.Txt(note, 15f, Cozy.Creme));
            return row;
        }

        /// <summary>O estoque que vai ser marcado: tudo, ou só um tipo de item (dá para mudar depois na ficha dele).</summary>
        VisualElement StockCardAbove(ToolController tools)
        {
            VisualElement card = Cozy.CartaoAcima(990f);
            card.name = "zona-opcoes";
            int2 most = ToolController.MaxSize(Tool.Stockpile).Value;
            card.Add(AboveHead("Estoque", "estoque", $"{Stockpile.SlotCapacity} itens por quadrado · até {most.x} × {most.y}", out _));
            var grid = Cozy.Row(0);
            grid.style.flexWrap = Wrap.Wrap;
            grid.style.marginBottom = -5;
            for (int k = -1; k < ItemKinds.All.Length; k++)
            {
                ItemKind? kind = k < 0 ? (ItemKind?)null : ItemKinds.All[k];
                Button b = Cozy.BotaoGuia(k < 0 ? "Tudo" : ItemKinds.Name(ItemKinds.All[k]), () => { tools.StockKind = kind; PickTool(Tool.Stockpile); OpenSubmenu("zonas"); },
                    tools.StockKind.Equals(kind) ? Cozy.BotaoTipo.Escolhido : Cozy.BotaoTipo.Normal, altura: 36f, tamanho: 14f);
                b.name = "estoque-de-" + (k < 0 ? "tudo" : ItemKinds.All[k].ToString());
                b.style.width = Length.Percent(19.4f);
                b.style.paddingLeft = b.style.paddingRight = 2;
                b.style.marginRight = (k + 1) % 5 == 4 ? 0 : Length.Percent(0.75f);
                b.style.marginBottom = 5;
                grid.Add(b);
            }
            card.Add(grid);
            return card;
        }

        VisualElement CropCard(ToolController tools, in WorldTime time, float rain)
        {
            VisualElement card = Cozy.CartaoAcima(1120f);
            card.name = "zona-opcoes";
            card.Add(AboveHead("Cultura", "campo", null, out VisualElement head));
            head.Add(Cozy.Icon("icons/estrela", Cozy.Mel, 18f));
            Label liked = Cozy.Txt($"Cresce 50% mais rápido {(time.Season == Season.Spring ? "na primavera" : time.Season == Season.Summer ? "no verão" : time.Season == Season.Autumn ? "no outono" : "no inverno")}", 15f);
            liked.style.marginLeft = 7;
            head.Add(liked);
            var row = Cozy.Row(0);
            row.style.marginBottom = 0;
            row.style.alignItems = Align.Stretch;
            float growth = Seasons.Growth(time.Season) * rain;
            for (int c = 0; c < Crops.Count; c++)
            {
                var crop = (Crop)c;
                Item yield = Crops.Yield(crop, out int count);
                bool fallow = crop == Crop.Fallow, likes = !fallow && Crops.Likes(crop) == time.Season;
                float days = growth <= 0f ? 0f : Crops.DaysToGrow(crop) / (growth * (likes ? 1.5f : 1f));
                Texture2D look = fallow ? VoxPortrait.Model("props/furrow") : VoxPortrait.Model("props/" + Crops.Model(crop) + "_ripe");
                VisualElement cell = Cozy.Peca(look != null ? Cozy.Imagem(look, 84f) : Cozy.ItemIcon(yield, 60f), Capital(Crops.Name(crop)), tools.FieldCrop == crop, false, () =>
                {
                    tools.FieldCrop = crop;
                    PickTool(Tool.Field);
                    OpenSubmenu("zonas");
                }, 15f);
                cell.name = "cultura-" + crop;
                cell.style.flexGrow = 1;
                cell.style.flexShrink = 1;
                cell.style.flexBasis = 0;
                cell.style.marginRight = c < Crops.Count - 1 ? 6 : 0;
                var when = Cozy.Row(0);
                when.style.marginBottom = 0;
                when.pickingMode = PickingMode.Ignore;
                if (likes && growth > 0f)
                {
                    VisualElement star = Cozy.Icon("icons/estrela", Cozy.Mel, 15f);
                    star.style.marginRight = 4;
                    when.Add(star);
                }
                string wait = fallow ? "Descanso" : growth <= 0f ? "Não cresce" : $"{days.ToString("0.#", PtBr)} {(days <= 1f ? "dia" : "dias")}";
                when.Add(Cozy.Txt(wait, 14f, growth <= 0f && !fallow ? Cozy.Falta : Cozy.Hex(0xEAC688)));
                cell.Add(when);
                if (!fallow) cell.Add(Cozy.Txt($"Rende {count}", 13f, Cozy.CremeSuave));
                cell.tooltip = fallow ? "O campo descansa: nada é plantado nem colhido."
                    : $"Rende {ItemCatalog.CountName(yield, count)} por quadrado. Prefere {WorldTime.SeasonName(Crops.Likes(crop)).ToLowerInvariant()}.";
                row.Add(cell);
            }
            card.Add(row);
            return card;
        }

        /// <summary>O pasto (ovelhas ou gado) e o galinheiro: o tamanho que dá, a área que se arrasta e quantos cabem.</summary>
        VisualElement PenCard(ToolController tools, AnimalKind kind)
        {
            VisualElement card = Cozy.CartaoAcima(990f);
            card.name = "zona-opcoes";
            bool hens = kind == AnimalKind.Hen, cattle = kind == AnimalKind.Cattle;
            if (!hens)
            {
                card.Add(AboveHead("Pasto", null, null, out VisualElement head));
                foreach (AnimalKind k in new[] { AnimalKind.Sheep, AnimalKind.Cattle })
                {
                    AnimalKind pick = k;
                    bool on = k == kind;
                    Button b = Cozy.BotaoGuia(k == AnimalKind.Cattle ? "Gado" : "Ovelhas", () => { tools.PastureKind = pick; PickTool(Tool.Pasture); OpenSubmenu("zonas"); }, on ? Cozy.BotaoTipo.Escolhido : Cozy.BotaoTipo.Normal, altura: 46f);
                    b.name = "pasto-" + k;
                    b.style.minWidth = 150;
                    b.style.marginLeft = 9;
                    VisualElement icon = Cozy.Icone(k == AnimalKind.Cattle ? "gado" : "pasto", 36f);
                    icon.style.marginRight = 9;
                    b.Insert(0, icon);
                    head.Add(b);
                }
                head.style.paddingBottom = 9;
                head.style.borderBottomWidth = 2;
                head.style.borderBottomColor = Cozy.Hex(0x795433);
            }
            var row = Cozy.Row(0);
            row.style.marginBottom = 0;
            // (O gado ainda não tem o modelo dele no mundo: o desenho é o aprovado da interface.)
            VisualElement art = cattle ? Cozy.Icone("gado", 72f) : Cozy.Imagem(VoxPortrait.Animal(hens ? "chicken" : "sheep"), 88f);
            art.style.marginLeft = 8;
            art.style.marginRight = 18;
            row.Add(art);
            var words = Cozy.Column();
            words.style.flexGrow = 1;
            words.style.flexShrink = 1;
            words.style.flexBasis = 0;
            words.Add(Cozy.Heading(hens ? "Galinheiro" : cattle ? "Vacas, bois e bezerros" : "Ovelhas", 20f));
            words.Add(Cozy.Txt($"De {HerdRules.SmallestSide(kind)} a {Pens.LongestSide} blocos por lado, {HerdRules.CellsPerHead(kind)} blocos por animal", 15f, Cozy.CremeSuave, wrap: true));
            words.Add(Cozy.Txt(hens ? "Ovos" : cattle ? "Leite, e o boi puxa o arado e a carroça" : "Lã", 15f, Cozy.Ganho, wrap: true));
            bool couple = Pens.StartsWithCouple(Em, kind);
            Label start = Cozy.Txt(couple ? "Começa com um casal, dado por um vizinho" : cattle && !AnyPenOf(kind) ? "Começa vazio: conheça antes uma vila de pastores, que dá o primeiro casal" : "Começa vazio: traga os animais de outro cercado", 15f, couple ? Cozy.CremeSuave : Cozy.Falta, wrap: true);
            start.name = "pasto-comeco";
            words.Add(start);
            row.Add(words);
            Label Measure(string title, string name)
            {
                var box = Cozy.Column();
                box.style.width = 168;
                box.style.flexShrink = 0;
                box.style.borderLeftWidth = 2;
                box.style.borderLeftColor = Cozy.Hex(0x765637);
                box.style.paddingLeft = 16;
                box.Add(Cozy.Txt(title, 15f, Cozy.CremeSuave));
                Label value = Cozy.Heading("", 21f);
                value.name = name;
                box.Add(value);
                row.Add(box);
                return value;
            }
            Label area = Measure("Área selecionada", "pasto-area"), cap = Measure("Capacidade", "pasto-capacidade");
            int2 shown = new int2(-1);
            void Refresh()
            {
                int2 size = tools.Dragging ? tools.DragSize : default;
                if (size.Equals(shown)) return;
                shown = size;
                bool none = size.x == 0, small = !none && math.any(size < HerdRules.SmallestSide(kind));
                area.text = none ? "Arraste" : $"{size.x} × {size.y}";
                cap.text = none || small ? "" : ToolController.Heads(kind, ToolController.PenCap(kind, size));
                if (small) cap.text = "Pequeno";
                area.style.color = none ? Cozy.CremeSuave : Cozy.Mel;
                cap.style.color = small ? Cozy.Falta : Cozy.Mel;
                if (none) cap.text = $"Até {ToolController.PenCap(kind, new int2(Pens.LongestSide))}";
            }
            Refresh();
            card.schedule.Execute(Refresh).Every(60);
            card.Add(row);
            Label tip = Cozy.Txt("Arraste no chão, ou clique dentro de uma cerca fechada para usar o cercado inteiro.", 14f, Cozy.CremeSuave, wrap: true);
            tip.style.marginTop = 7;
            tip.style.marginLeft = 8;
            card.Add(tip);
            return card;
        }

        static bool AnyPenOf(AnimalKind kind)
        {
            using var q = Em.CreateEntityQuery(typeof(Pen));
            using var pens = q.ToComponentDataArray<Pen>(Unity.Collections.Allocator.Temp);
            foreach (Pen p in pens) if (p.Kind == kind) return true;
            return false;
        }

        VisualElement HuntCard(EntityManager em, Entity colony)
        {
            VisualElement card = Cozy.CartaoAcima(990f);
            card.name = "zona-opcoes";
            bool marked = em.HasComponent<HuntingArea>(colony);
            HuntingArea area = marked ? em.GetComponentData<HuntingArea>(colony) : default;
            var row = Cozy.Row(0);
            row.style.marginBottom = 0;
            VisualElement icon = Cozy.Icone("caca", 48f);
            icon.style.marginRight = 12;
            row.Add(icon);
            var words = Cozy.Column();
            words.style.flexGrow = 1;
            words.style.flexShrink = 1;
            words.style.flexBasis = 0;
            words.Add(Cozy.Heading("Área de caça", 20f));
            bool onlyFemales = false;
            string line = marked ? Hunting.RegionLine(em, colony, area, out onlyFemales) : "Nenhuma marcada: arraste no chão";
            words.Add(Cozy.Txt(marked && area.SpareFemales && onlyFemales ? line + ". Só restam fêmeas: ninguém caça" : line, 15f, marked && area.SpareFemales && onlyFemales ? Cozy.Falta : Cozy.CremeSuave, wrap: true));
            string blocked = Hunting.Blocked(em);
            if (blocked != null) words.Add(Cozy.Txt(Capital(blocked), 15f, Cozy.Falta, wrap: true));
            row.Add(words);
            if (marked)
            {
                Button spare = Cozy.BotaoGuia("Poupar fêmeas", () =>
                {
                    HuntingArea h = Em.GetComponentData<HuntingArea>(colony);
                    h.SpareFemales = !h.SpareFemales;
                    Em.SetComponentData(colony, h);
                    OpenSubmenu("zonas");
                }, area.SpareFemales ? Cozy.BotaoTipo.Escolhido : Cozy.BotaoTipo.Normal, antes: area.SpareFemales ? Cozy.Sinal.Certo : (Cozy.Sinal?)null, altura: 40f);
                spare.name = "caca-poupar";
                spare.style.marginLeft = 9;
                row.Add(spare);
                Button remove = Cozy.BotaoGuia("Remover área", () =>
                {
                    if (Em.HasComponent<HuntingArea>(colony)) Em.RemoveComponent<HuntingArea>(colony);
                    OpenSubmenu("zonas");
                }, altura: 40f);
                remove.name = "caca-remover";
                remove.style.marginLeft = 9;
                row.Add(remove);
            }
            card.Add(row);
            return card;
        }
    }
}
