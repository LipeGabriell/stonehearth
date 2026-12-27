using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// Construir (interface lote 6; pranchas construir-comodo e construir-janela): as categorias, a ferramenta
    /// ao lado e as opções dela no pergaminho; no pé, o projeto com a conta do material. Com uma ferramenta na
    /// mão, sair do painel para o mundo o recolhe numa faixa (o chão fica livre para desenhar), e "Opções" o
    /// abre de novo.
    /// </summary>
    public partial class GameUI
    {
        /// <summary>O menu recolhido numa faixa ("construir" ou "colocar"), ou null.</summary>
        string _recolhido;

        /// <summary>A altura do corpo de um painel sobre a barra (menos a faixa, o pé e as bordas).</summary>
        float ObraHeight(float foot, float most = 420f)
        {
            float h = _hud.layout.height;
            if (float.IsNaN(h) || h <= 0f) h = 900f;
            return Mathf.Clamp(h - TopoLivre - BaseLivre - 12f - 59f - 36f - foot, 260f, most);
        }

        /// <summary>Recolhe o painel quando o ponteiro sai dele para o mundo com uma ferramenta na mão.</summary>
        void FoldOnLeave(VisualElement panel, string kind)
        {
            panel.RegisterCallback<PointerLeaveEvent>(e =>
            {
                Rect r = panel.worldBound;
                Vector2 p = e.position;
                if (panel.panel == null || ToolController.Instance == null || ToolController.Instance.Current == Tool.Select) return;
                if (r.Contains(p) || p.y >= r.yMax - 2f) return; // para a barra não recolhe
                panel.schedule.Execute(() => { if (_submenuKind == kind) Fold(kind); });
            });
        }

        void Fold(string kind) { _recolhido = kind; OpenSubmenu(kind); }
        void Unfold(string kind) { _recolhido = null; OpenSubmenu(kind); }

        /// <summary>A faixa recolhida some quando a ferramenta volta a ser a de escolher (com projeto esperando, fica).</summary>
        void WatchFolded(VisualElement strip, string kind)
        {
            strip.schedule.Execute(() =>
            {
                if (_submenuKind != kind || _recolhido != kind || ToolController.Instance == null || ToolController.Instance.Current != Tool.Select) return;
                if (kind == "construir" && ConstructionApi.Drafts(Em, _draftCost) > 0) return;
                CloseSubmenu();
            }).Every(150);
        }

        /// <summary>A faixa de um menu recolhido: o que está na mão, o que dizer dele, abrir de novo e largar.</summary>
        VisualElement FoldedStrip(string kind, VisualElement art, string name, out VisualElement body, string reopen)
        {
            var strip = Cozy.Moldura4(Cozy.Column());
            strip.name = "menu-recolhido";
            strip.style.width = 900;
            strip.style.paddingLeft = strip.style.paddingRight = 16;
            strip.style.paddingTop = strip.style.paddingBottom = 10;
            strip.pickingMode = PickingMode.Position;
            var row = Cozy.Row(0);
            row.style.marginBottom = 0;
            art.style.marginRight = 13;
            row.Add(art);
            body = Cozy.Column();
            body.style.flexGrow = 1;
            body.style.flexShrink = 1;
            body.style.flexBasis = 0;
            body.Add(Cozy.Heading(name, 19f));
            row.Add(body);
            Button open = Cozy.BotaoGuia(reopen, () => Unfold(kind), altura: 36f, tamanho: 15f);
            open.name = "menu-abrir";
            open.style.marginLeft = 12;
            row.Add(open);
            Button drop = Cozy.BotaoGuia("", () => { CloseSubmenu(); ToolController.Instance?.SetTool(Tool.Select); }, altura: 36f);
            drop.Add(Cozy.Simbolo(Cozy.Sinal.Fechar, Cozy.Creme, 13f));
            drop.name = "menu-largar";
            drop.tooltip = "Largar (Esc)";
            drop.style.marginLeft = 7;
            row.Add(drop);
            strip.Add(row);
            WatchFolded(strip, kind);
            return strip;
        }

        // ------------------------------------------------------------------ as ferramentas

        /// <summary>A building tool: its key, name, picture, what it sets the tool controller to, and what to do with it.</summary>
        struct BuildTool
        {
            public string Key, Label, Icon, Tip, Shortcut;
            public int Group;
            public Tool Tool;
            public System.Action Setup;
        }

        string _buildTool = "comodo";

        static readonly (string Name, string Icon)[] BuildGroups =
        {
            ("Cômodos", "icones/house"), ("Aberturas", "icons/porta"), ("Paredes e blocos", "icons/bloco"), ("Caminhos", "icons/layers"), ("Plantas", "icones/notepad"),
        };

        List<BuildTool> BuildTools()
        {
            ToolController t = ToolController.Instance;
            var list = new List<BuildTool>();
            void Add(int group, string key, string label, string icon, Tool tool, string tip, System.Action setup = null, string shortcut = null) =>
                list.Add(new BuildTool { Group = group, Key = key, Label = label, Icon = icon, Tool = tool, Tip = tip, Setup = setup, Shortcut = shortcut });
            Add(0, "comodo", "Cômodo", "icones/house", Tool.House, "Arraste no chão para desenhar o cômodo", () => t.HouseStoreys = 1);
            Add(0, "sobrado", "Sobrado", "icons/layers", Tool.House, "Arraste no chão: dois andares, com a escada dentro", () => t.HouseStoreys = 2);
            Add(0, "telhado", "Telhado", "icons/telhado", Tool.Roof, "Clique no topo das paredes, ou arraste a área");
            Add(1, "porta", "Porta", "icons/porta", Tool.AddOpening, "Clique na parede pronta ou em planta", () => t.OpeningIsWindow = false);
            Add(1, "janela", "Janela", "icons/janela", Tool.AddOpening, "Clique na parede pronta ou em planta", () => t.OpeningIsWindow = true);
            Add(1, "fechar", "Fechar", "icons/parede", Tool.CloseOpening, "Clique numa porta ou janela: a parede fecha");
            Add(2, "parede", "Parede", "icons/parede", Tool.Wall, "Clique em cada quina; o botão direito encerra");
            Add(2, "piso", "Piso", "icons/bloco", Tool.Floor, "Arraste no chão");
            Add(2, "degraus", "Escadaria", "icons/escada", Tool.Stairs, $"Clique onde começa; {KeyBindings.Label(GameAction.Rotate)} gira");
            Add(2, "blocos", "Blocos", "icons/bloco", Tool.Blocks, "Clique para marcar, Ctrl+Z desfaz, Enter manda construir");
            Add(2, "desmontar", "Desmontar", "icons/lixeira", Tool.RemoveWall, "Clique numa parede feita com Parede: o material volta");
            Add(3, "estrada", "Estrada", "icons/estrada", Tool.Road, "Arraste no chão");
            Add(3, "rampa", "Rampa", "icons/telhado", Tool.Ramp, "Clique no pé e no topo do desnível");
            Add(3, "ponte", "Ponte", "icons/planks", Tool.Bridge, "Clique numa margem e na outra");
            Add(3, "passadico", "Passadiço", "icons/planks", Tool.Boardwalk, "Clique no começo e no fim: tábuas sobre a lama e as poças"); // H4-4
            Add(3, "escada", "Escada de mão", "icons/escada", Tool.Ladder, "Clique na parede ou no barranco", null, KeyBindings.Label(GameAction.Ladder));
            Add(4, "plantas", "Plantas", "icones/notepad", Tool.Blueprint, $"Clique no chão; {KeyBindings.Label(GameAction.Rotate)} gira");
            return list;
        }

        void UseBuildTool(BuildTool tool)
        {
            _buildTool = tool.Key;
            if (ToolController.Instance == null) return;
            tool.Setup?.Invoke();
            if (tool.Key == "plantas")
            {
                // The first saved blueprint in hand (the others are chosen in the palette).
                ToolController t = ToolController.Instance;
                if (t.ChosenBlueprint == null) foreach ((string _, Blueprint bp) in Blueprints.List()) { t.ChosenBlueprint = bp; break; }
                if (t.ChosenBlueprint == null) { t.SetTool(Tool.Select); OpenSubmenu("construir"); return; }
            }
            PickTool(tool.Tool);
            OpenSubmenu("construir");
        }

        /// <summary>Captures: the building menu with one of its tools in hand.</summary>
        void ShowBuildTool(string key)
        {
            foreach (BuildTool tool in BuildTools()) if (tool.Key == key) { UseBuildTool(tool); return; }
        }

        /// <summary>A ferramenta que o menu mostra: a da mão, quando é de construir.</summary>
        BuildTool CurrentBuildTool()
        {
            List<BuildTool> all = BuildTools();
            ToolController t = ToolController.Instance;
            foreach (BuildTool tool in all)
                if (t != null && tool.Tool == t.Current && (tool.Tool != Tool.House || (tool.Key == "sobrado") == (t.HouseStoreys == 2)) && (tool.Tool != Tool.AddOpening || (tool.Key == "janela") == t.OpeningIsWindow))
                {
                    _buildTool = tool.Key;
                    return tool;
                }
            foreach (BuildTool tool in all) if (tool.Key == _buildTool) return tool;
            return all[0];
        }

        // ------------------------------------------------------------------ o menu

        void BuildMenu()
        {
            ToolController tools = ToolController.Instance;
            BuildTool now = CurrentBuildTool();
            bool inHand = tools.Current == now.Tool;
            if (_recolhido == "construir")
            {
                VisualElement strip = FoldedStrip("construir", Cozy.IconeOu(now.Icon, Color.white, 40f), inHand ? now.Label : "Projeto", out VisualElement words, "Opções");
                if (inHand) words.Add(Cozy.Txt(now.Tip, 15f, Cozy.CremeSuave, wrap: true));
                strip.Add(ProjectBar(Em));
                _submenu.Add(strip);
                return;
            }
            VisualElement panel = Cozy.PainelObra("Construir", "house", Cozy.Familia.Construir, 1165f, CloseSubmenu, out _);
            panel.name = "construction-menu";
            FoldOnLeave(panel, "construir");
            var cols = Cozy.Row(0);
            cols.style.marginBottom = 0;
            cols.style.alignItems = Align.Stretch;
            cols.style.height = ObraHeight(58f, 462f);
            VisualElement groups = Cozy.Trilho(222f), list = Cozy.Trilho(194f);
            for (int g = 0; g < BuildGroups.Length; g++)
            {
                int group = g;
                VisualElement item = Cozy.ItemTrilho(Cozy.IconeOu(BuildGroups[g].Icon, Color.white, 34f), BuildGroups[g].Name, g == now.Group, () =>
                {
                    foreach (BuildTool t in BuildTools()) if (t.Group == group) { UseBuildTool(t); return; }
                }, 52f);
                item.name = "construir-grupo-" + g;
                groups.Add(item);
            }
            foreach (BuildTool t in BuildTools())
            {
                if (t.Group != now.Group) continue;
                BuildTool pick = t;
                VisualElement item = Cozy.ItemTrilho(Cozy.IconeOu(t.Icon, Color.white, 34f), t.Label, t.Key == now.Key, () => UseBuildTool(pick), 52f);
                item.name = "construir-" + t.Key;
                item.tooltip = string.IsNullOrEmpty(t.Shortcut) ? null : "Atalho: " + t.Shortcut;
                list.Add(item);
            }
            cols.Add(groups);
            cols.Add(list);
            VisualElement paper = Cozy.FolhaOpcoes();
            paper.name = "construir-opcoes";
            BuildOptions(paper, now, tools, Colony.Stock(Em));
            cols.Add(paper);
            panel.Add(cols);
            var foot = Cozy.Row(0);
            foot.style.marginTop = 9;
            foot.style.marginBottom = 0;
            foot.style.minHeight = 38;
            Label tip = Cozy.Txt(now.Tip + ".", 15f, Cozy.Hex(0xF7DEAE), wrap: true);
            tip.name = "construir-dica";
            tip.style.flexShrink = 1;
            tip.style.flexGrow = 1;
            tip.style.flexBasis = 0;
            tip.style.marginRight = 12;
            foot.Add(tip);
            foot.Add(ProjectBar(Em));
            panel.Add(foot);
            _submenu.Add(panel);
        }

        // ------------------------------------------------------------------ o pergaminho

        /// <summary>O que o cômodo está escolhendo agora: 0 paredes, 1 piso, 2 cobertura, 3 lados abertos.</summary>
        int _roomPart;

        static Label PaperTitle(string text, float size = 17f)
        {
            Label l = Cozy.Heading(text, size, Cozy.PapelTitulo);
            l.style.textShadow = new TextShadow();
            return l;
        }

        static Label PaperText(string text, float size = 15f, Color? color = null) => Cozy.Txt(text, size, color ?? Cozy.PapelNota, wrap: true);

        /// <summary>Uma linha de escolhas do mesmo tamanho, a escolhida em mel.</summary>
        VisualElement PaperChoices(string name, string[] labels, int chosen, System.Action<int> pick, float height = 42f, float size = 15f)
        {
            var row = Cozy.Row(0);
            row.name = name;
            row.style.marginBottom = 10;
            for (int i = 0; i < labels.Length; i++)
            {
                int at = i;
                Button b = Cozy.BotaoGuia(labels[i], () => { pick(at); OpenSubmenu("construir"); }, i == chosen ? Cozy.BotaoTipo.Escolhido : Cozy.BotaoTipo.Normal, altura: height, tamanho: size);
                b.name = name + "-" + i;
                b.style.flexGrow = 1;
                b.style.flexShrink = 1;
                b.style.flexBasis = 0;
                b.style.paddingLeft = b.style.paddingRight = 4;
                b.style.marginRight = i < labels.Length - 1 ? 7 : 0;
                row.Add(b);
            }
            return row;
        }

        void BuildOptions(VisualElement paper, BuildTool tool, ToolController tools, ColonyStock stock)
        {
            // O título, com o tamanho que dá para desenhar, e a altura das paredes à direita.
            var head = Cozy.Row(0);
            head.style.marginBottom = 8;
            head.style.flexShrink = 0;
            VisualElement icon = Cozy.IconeOu(tool.Icon, Color.white, 44f);
            icon.style.marginRight = 12;
            head.Add(icon);
            var words = Cozy.Column();
            words.style.flexGrow = 1;
            words.style.flexShrink = 1;
            words.Add(PaperTitle(tool.Label, 24f));
            int2? most = ToolController.MaxSize(tool.Tool);
            string size = tool.Key switch
            {
                "comodo" => $"{RoomSpec.MinDrag} a {RoomSpec.MaxDrag} blocos por lado",
                "sobrado" => $"Um lado de {tools.HouseWallHeight + 3} a {RoomSpec.MaxDrag} blocos, para caber a escada",
                "telhado" or "piso" or "estrada" => $"Até {most.Value.x} × {most.Value.y}",
                "degraus" => $"{tools.HouseWallHeight + 1} degraus",
                _ => null,
            };
            if (size != null) words.Add(PaperText(size));
            head.Add(words);
            if (tool.Key is "comodo" or "sobrado" or "parede" or "degraus")
            {
                Label l = Cozy.Txt("Altura", 16f, Cozy.PapelTexto);
                l.style.marginRight = 9;
                head.Add(l);
                void Step(string name, string sign, int by)
                {
                    Button b = Cozy.BotaoGuia(sign, () => { tools.HouseWallHeight = math.clamp(tools.HouseWallHeight + by, 5, 8); OpenSubmenu("construir"); }, altura: 38f, ligado: tools.HouseWallHeight + by is >= 5 and <= 8);
                    b.name = name;
                    head.Add(b);
                }
                Step("altura-menos", "−", -1);
                Label n = Cozy.Txt(tools.HouseWallHeight.ToString(), 17f, Cozy.PapelTexto);
                n.name = "altura";
                n.style.width = 34;
                n.style.unityTextAlign = TextAnchor.MiddleCenter;
                head.Add(n);
                Step("altura-mais", "+", 1);
            }
            paper.Add(head);
            ScrollView body = InnerScroll("construir-rolagem");
            paper.Add(body);

            void Shapes()
            {
                RoofStyle[] styles = { RoofStyle.Gable, RoofStyle.Hip, RoofStyle.Flat, RoofStyle.None };
                body.Add(PaperTitle("Telhado"));
                body.Add(PaperChoices("telhado", new[] { "Duas águas", "Quatro águas", "Plano", "Sem teto" }, System.Array.IndexOf(styles, tools.HouseRoof), i => tools.HouseRoof = styles[i], 38f));
            }
            void Walls() => Materials(body, PlaceCatalog.Walls, tools.HouseWall, stock, b => tools.HouseWall = b);
            void Floors() => Materials(body, PlaceCatalog.Floors, tools.FloorMaterial, stock, b => tools.FloorMaterial = b);
            void Covers() => Materials(body, PlaceCatalog.Covers, tools.HouseRoofBlock, stock, b => tools.HouseRoofBlock = b);
            void PerBlock(Item item, string what) => body.Add(PaperText($"1 {ItemCatalog.Name(item).ToLowerInvariant()} a cada {BuildCredit.BlocksPerResource} {what}, {stock.Get(item)} no estoque"));

            switch (tool.Key)
            {
                case "comodo":
                case "sobrado":
                    Shapes();
                    body.Add(PaperChoices("comodo-parte", new[] { "Paredes", "Piso", "Cobertura", "Lados abertos" }, _roomPart, i => _roomPart = i, 36f));
                    if (_roomPart == 0) Walls();
                    else if (_roomPart == 1) Floors();
                    else if (_roomPart == 2) Covers();
                    else
                    {
                        var row = Cozy.Row(0);
                        row.style.marginBottom = 0;
                        row.Add(OpenSides(tools.HouseOpenSides));
                        Label l = PaperText("Clique num lado para deixá-lo aberto: varanda ou galpão, só com os pilares e uma viga.", 16f);
                        l.style.marginLeft = 18;
                        l.style.flexShrink = 1;
                        row.Add(l);
                        body.Add(row);
                    }
                    break;
                case "telhado":
                    Shapes();
                    body.Add(PaperTitle("Cobertura"));
                    Covers();
                    break;
                case "parede":
                    body.Add(PaperTitle("Material"));
                    Walls();
                    break;
                case "piso":
                case "degraus":
                    body.Add(PaperTitle("Material"));
                    Floors();
                    break;
                case "blocos":
                    body.Add(PaperTitle("Material"));
                    Materials(body, PlaceCatalog.Blocks, tools.Current == Tool.Blocks ? tools.BlockMaterial : (ushort)0xFFFF, stock, b => { tools.BlockMaterial = b; PickTool(Tool.Blocks); });
                    break;
                case "desmontar":
                    body.Add(PaperText($"Volta 1 a cada {BuildCredit.BlocksPerResource} blocos. Para uma casa inteira, clique nela e use Desmontar.", 16f));
                    break;
                case "escada": PerBlock(Item.Log, "degraus"); break;
                case "estrada":
                    PerBlock(Item.Stone, "blocos");
                    body.Add(PaperText($"A carroça faz {CartRules.RoadSpeed.ToString("0.#", PtBr)} blocos por segundo nela e {CartRules.NaturalSpeed.ToString("0.#", PtBr)} no chão natural; quem anda a pé também vai mais rápido."));
                    break;
                case "rampa":
                    body.Add(PaperText("O aterro usa primeiro a terra do corte. No que faltar:"));
                    PerBlock(Item.Stone, "blocos");
                    break;
                case "ponte": // o custo é outro que o das paredes (BridgeCost)
                    body.Add(PaperText($"1 tora a cada {BridgeCost.DeckPerLog} blocos de tabuleiro e 1 a cada {BridgeCost.PileBlocks} de estaca, {stock.Get(Item.Log)} no estoque"));
                    break;
                case "passadico":
                    body.Add(PaperText($"1 tora e 1 resina a cada {BridgeCost.BoardwalkPerUnit} blocos, {stock.Get(Item.Log)} e {stock.Get(Item.Resin)} no estoque"));
                    break;
                case "porta":
                    body.Add(PaperTitle("Batente"));
                    body.Add(PaperChoices("batente", new[] { "Simples", "Talhada", "Pedra", "Trabalhada" }, tools.DoorStyle, i => tools.DoorStyle = (byte)i));
                    body.Add(PaperTitle("Folha"));
                    body.Add(PaperChoices("folha", new[] { "Tábuas", "Almofada", "Nó", "Losango", "Arco", "Reforçada" }, tools.DoorLeaf, i => tools.DoorLeaf = (byte)i, size: 14f));
                    AncientChoice(body, tools, () => OpenSubmenu("construir"));
                    if (tools.DoorLeaf == PartStyles.ReinforcedLeaf) body.Add(PaperText("Reforçada: aguenta o dobro contra arrombamento."));
                    PaperBill(body, ObjectCosts.For(PartKind.Door, tools.DoorInHand), stock);
                    break;
                case "janela":
                {
                    var row = Cozy.Row(0);
                    row.style.marginBottom = 8;
                    string[] models = { "furniture/window_frame", "furniture/window_lattice", "furniture/window_stone" };
                    string[] names = { "Cruz", "Treliça", "Pedra" };
                    for (int i = 0; i < 3; i++)
                    {
                        int at = i;
                        VisualElement cell = Cozy.Peca(Cozy.Imagem(VoxPortrait.Model(models[i]), 116f), names[i], tools.WindowStyle == i, false, () => { tools.WindowStyle = (byte)at; OpenSubmenu("construir"); }, 16f);
                        cell.name = "janela-" + i;
                        cell.style.flexGrow = 1;
                        cell.style.flexBasis = 0;
                        cell.style.height = 160;
                        cell.style.marginRight = i < 2 ? 9 : 0;
                        row.Add(cell);
                    }
                    body.Add(row);
                    PaperBill(body, ObjectCosts.For(PartKind.Window, tools.WindowStyle), stock);
                    break;
                }
                case "plantas":
                {
                    var row = Cozy.Row(0);
                    row.style.flexWrap = Wrap.Wrap;
                    int count = 0;
                    foreach ((string _, Blueprint bp) in Blueprints.List())
                    {
                        Blueprint chosen = bp;
                        bool on = tools.ChosenBlueprint != null && tools.ChosenBlueprint.name == bp.name;
                        Button b = Cozy.BotaoGuia(bp.name, () => { tools.ChosenBlueprint = chosen; PickTool(Tool.Blueprint); OpenSubmenu("construir"); }, on ? Cozy.BotaoTipo.Escolhido : Cozy.BotaoTipo.Normal, altura: 40f);
                        b.name = "planta-" + count;
                        b.tooltip = bp.rooms.Count == 1 ? "1 cômodo" : $"{bp.rooms.Count} cômodos";
                        b.style.marginRight = b.style.marginBottom = 7;
                        row.Add(b);
                        count++;
                    }
                    if (count > 0) body.Add(row);
                    else body.Add(PaperText("Nenhuma planta salva. Clique numa casa pronta e use Salvar planta.", 16f));
                    break;
                }
            }
        }

        /// <summary>O custo de uma peça no pergaminho: o que falta em vermelho.</summary>
        static void PaperBill(VisualElement into, ObjectBuild bill, ColonyStock stock)
        {
            var row = Cozy.Row(0);
            row.name = "custo";
            row.style.marginTop = 4;
            row.style.marginBottom = 0;
            void One(Item item, int need)
            {
                if (need <= 0) return;
                int have = stock.Get(item);
                VisualElement icon = Cozy.ItemIcon(item, 26f);
                icon.style.marginRight = 6;
                row.Add(icon);
                Label l = Cozy.Txt($"{ItemCatalog.CountName(item, need)}, {have} no estoque", 15f, have >= need ? Cozy.PapelTexto : Cozy.PapelFalta);
                l.style.marginRight = 18;
                row.Add(l);
            }
            One(bill.Cost1, bill.Need1);
            One(bill.Cost2, bill.Need2);
            into.Add(row);
        }

        /// <summary>H4-5: a madeira da porta e do portão: comum, ou ancestral (com o que custa e o que dá).</summary>
        void AncientChoice(VisualElement into, ToolController tools, System.Action redraw)
        {
            var row = Cozy.Row(0);
            row.name = "ancient-choice";
            row.style.marginBottom = 8;
            for (int i = 0; i < 2; i++)
            {
                bool ancient = i == 1;
                Button b = Cozy.BotaoGuia(ancient ? "Madeira ancestral" : "Madeira comum", () => { tools.AncientWood = ancient; redraw(); }, tools.AncientWood == ancient ? Cozy.BotaoTipo.Escolhido : Cozy.BotaoTipo.Normal, altura: 36f, tamanho: 15f);
                b.name = ancient ? "madeira-ancestral" : "madeira-comum";
                b.style.marginRight = 7;
                row.Add(b);
            }
            into.Add(row);
        }

        /// <summary>Os materiais como células, com a miniatura do bloco; a linha de baixo diz o custo do escolhido.</summary>
        void Materials(VisualElement into, (string name, ushort block, Item picture)[] items, ushort chosen, ColonyStock stock, System.Action<ushort> pick)
        {
            var grid = Cozy.Row(0);
            grid.style.flexWrap = Wrap.Wrap;
            grid.style.alignItems = Align.Stretch;
            grid.style.marginTop = 3;
            grid.style.marginBottom = 2;
            string about = null;
            bool missing = false;
            for (int i = 0; i < items.Length; i++)
            {
                (string name, ushort block, Item picture) = items[i];
                bool remove = block == BlockIds.Air && name == "Tirar";
                Item cost = block == 0 && !remove ? Item.Log : Colony.CostOf(block, out Item c) ? c : Item.Log;
                int have = stock.Get(cost), cut = name.IndexOf(" (");
                bool on = chosen == block;
                VisualElement art = remove ? Cozy.Icon("icons/lixeira", Color.white, 40f)
                    // Sem ícone próprio, um bloco na cor do material (o genérico é uma picareta ou um machado).
                    : Cozy.Sprite("itemicons/" + picture.ToString().ToLowerInvariant()) == null ? Cozy.Icon("uiicons/bloco", Color.Lerp(ItemCatalog.Color(picture), Color.white, 0.35f), 42f)
                    : Cozy.ItemIcon(picture, 44f);
                VisualElement cell = Cozy.Peca(art, cut > 0 ? name.Substring(0, cut) : name, on, !remove && have == 0, () => { pick(block); OpenSubmenu("construir"); });
                cell.name = "material-" + block;
                cell.style.width = Length.Percent(19.2f);
                cell.style.height = 84;
                cell.style.marginRight = i % 5 == 4 ? 0 : Length.Percent(1f);
                cell.style.marginBottom = 6;
                grid.Add(cell);
                if (!on) continue;
                missing = !remove && have == 0;
                about = remove ? $"O material volta: 1 a cada {BuildCredit.BlocksPerResource} blocos"
                    : $"1 {ItemCatalog.Name(cost).ToLowerInvariant()} a cada {BuildCredit.BlocksPerResource} blocos, {have} no estoque" + (cut > 0 ? " · " + name.Substring(cut + 2).TrimEnd(')') : "");
            }
            into.Add(grid);
            if (about == null) return;
            Label l = PaperText(about, 15f, missing ? Cozy.PapelFalta : Cozy.PapelTexto);
            l.name = "material-custo";
            into.Add(l);
        }

        // ------------------------------------------------------------------ o projeto

        readonly Dictionary<Item, int> _draftCost = new Dictionary<Item, int>();

        /// <summary>Redraw the building menu if it is open (a blueprint was drawn).</summary>
        public void RefreshBuildMenu()
        {
            if (_submenuKind == "construir" && _submenu.style.display == DisplayStyle.Flex) OpenSubmenu("construir");
        }

        /// <summary>The blueprint, as in Stonehearth: what is drawn stays a plan (in blue) until
        /// Construir; its bill; planning can be switched off; and the floor being looked at.</summary>
        VisualElement ProjectBar(EntityManager em)
        {
            var bar = Cozy.Row(0);
            bar.name = "projeto";
            bar.style.marginBottom = 0;
            bar.style.flexShrink = 0;
            bool folded = _recolhido == "construir";
            if (folded) { bar.style.marginTop = 9; bar.style.justifyContent = Justify.FlexEnd; }
            Button Put(string name, string label, System.Action act, string tip = null, Cozy.BotaoTipo kind = Cozy.BotaoTipo.Normal, Cozy.Sinal? sign = null)
            {
                Button b = Cozy.BotaoGuia(label, act, kind, antes: sign, altura: 36f, tamanho: 15f);
                b.name = name;
                b.tooltip = tip;
                b.style.marginLeft = 6;
                bar.Add(b);
                return b;
            }
            int drafts = ConstructionApi.Drafts(em, _draftCost);
            if (drafts > 0)
            {
                ColonyStock stock = Colony.Stock(em);
                foreach (var pair in _draftCost)
                {
                    int have = stock.Get(pair.Key);
                    VisualElement i = Cozy.ItemIcon(pair.Key, 26f);
                    i.style.marginLeft = 8;
                    i.style.marginRight = 4;
                    i.tooltip = $"{ItemCatalog.Name(pair.Key)}: precisa {pair.Value}, tem {have}";
                    i.pickingMode = PickingMode.Position;
                    bar.Add(i);
                    bar.Add(Cozy.Parcial(pair.Value, have, 15f));
                }
                Put("projeto-desfazer", "Desfazer", () => ToolController.Instance?.UndoDraft(), "Ctrl+Z");
                Put("projeto-descartar", "Descartar", () => { ConstructionApi.DiscardDrafts(Em); OpenSubmenu("construir"); }, "Remove todos os projetos em espera");
                Put("projeto-construir", drafts == 1 ? "Construir" : $"Construir ({drafts})", () => { ConstructionApi.BuildDrafts(Em); OpenSubmenu("construir"); }, "Os moradores levam os materiais até a obra", Cozy.BotaoTipo.Confirmar);
            }
            Put("projeto-modo", ToolController.PlanMode ? "Projeto" : "Direto", () => { ToolController.PlanMode = !ToolController.PlanMode; OpenSubmenu("construir"); },
                ToolController.PlanMode ? "O desenho espera a sua ordem, com a conta do material." : "Os moradores começam assim que você marca.");
            Put("andar-abaixo", "", () => { Rig?.StepLayer(-1, true); OpenSubmenu("construir"); }, "Um andar abaixo (Shift+PageDown): para ver e mobiliar o de baixo", sign: Cozy.Sinal.Baixo);
            Label level = Cozy.Txt(Rig != null ? Rig.LayerName() : "", 14f, Cozy.CremeSuave);
            level.style.minWidth = 78;
            level.style.unityTextAlign = TextAnchor.MiddleCenter;
            level.style.marginLeft = 6;
            bar.Add(level);
            Put("andar-acima", "", () => { Rig?.StepLayer(+1, true); OpenSubmenu("construir"); }, "Um andar acima (Shift+PageUp)", sign: Cozy.Sinal.Cima);
            return bar;
        }
    }
}
