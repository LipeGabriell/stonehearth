using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// O que os menus sobre a barra têm em comum: o painel do HUD, a ferramenta que fica na mão, a descrição e
    /// o ícone de cada peça e as amostras de material. Cada menu está no seu arquivo: GameUI.Obras.cs,
    /// GameUI.Colocar.cs, GameUI.Colher.cs e a Defesa em GameUI.Strips.cs.
    /// </summary>
    public partial class GameUI
    {
        /// <summary>The panel the submenus not redrawn yet put their buttons in.</summary>
        VisualElement _subRow;

        /// <summary>A wood panel of the HUD: madeira in a 4 px moldura frame, square.</summary>
        static VisualElement HudPanel(VisualElement e, float padX = 14f, float padY = 12f)
        {
            // The guide's HUD panel: dark wood, a 4 px contorno and the light line inside it.
            Cozy.Moldura4(e, Cozy.HudFundo, Cozy.HudContorno, Cozy.HudBrilho);
            e.style.paddingLeft = e.style.paddingRight = padX + 3f;
            e.style.paddingTop = e.style.paddingBottom = padY + 3f;
            e.style.marginBottom = 0;
            e.pickingMode = PickingMode.Position;
            return e;
        }

        /// <summary>Set a tool and keep the submenu open (its options stay at hand).</summary>
        void PickTool(Tool tool)
        {
            ToolController.Instance?.SetTool(tool);
            _refresh = 0f;
        }

        // ------------------------------------------------------------------ peças

        static string PlaceIcon(PartKind kind) => kind switch
        {
            PartKind.Workbench or PartKind.Anvil or PartKind.ApprenticeBench => "items/hammer",
            PartKind.Oven or PartKind.Smelter or PartKind.Kiln => "uiicons/forno",
            PartKind.AlchemyBench => "icons/heart",
            PartKind.Millstone => "icons/farm",
            PartKind.Forge => "icons/campfire",
            PartKind.MasonBench => "uiicons/bloco",
            PartKind.Loom => "itemicons/cloth",
            PartKind.TrainingDummy or PartKind.WeaponRack => "uiicons/espadas",
            PartKind.Fence or PartKind.Gate => "uiicons/cerca",
            PartKind.Beehive => "uiicons/berries",
            PartKind.Trap => "itemicons/snare",
            PartKind.TrophyStand => "itemicons/trophy",
            PartKind.Ballista or PartKind.Catapult => "icons/tower",
            PartKind.Statue => "uiicons/estrela",
            PartKind.Fountain or PartKind.Well => "uiicons/gota",
            PartKind.Bed => "itemicons/bed",
            PartKind.Table or PartKind.SideTable or PartKind.MayorDesk => "itemicons/table",
            PartKind.Chair => "itemicons/chair",
            PartKind.Chest => "itemicons/chest",
            PartKind.Crate => "itemicons/crate",
            PartKind.Strongbox => "icons/pouch",
            PartKind.MarketStall => "icons/coins",
            PartKind.Rug => "uiicons/folha",
            PartKind.FlowerPot => "itemicons/pot",
            PartKind.Lamp or PartKind.LampPost or PartKind.CrystalLamp => "uiicons/vela",
            PartKind.Pedestal or PartKind.StandingStone or PartKind.ContainmentMarker or PartKind.Astrolabe => "uiicons/bloco",
            PartKind.SilverBell or PartKind.AntlerTrophy => "icons/award",
            PartKind.Vase => "itemicons/vase",
            PartKind.ClothBanner or PartKind.Tent => "icons/flag",
            // H4-3 e H4-6, provisórios até o ícone próprio.
            PartKind.IceBox => "itemicons/crate",
            PartKind.ColdChamber => "itemicons/chest",
            PartKind.FurRug => "uiicons/folha",
            PartKind.OfferingPost => "uiicons/cerca",
            PartKind.IgneousAltar => "icons/campfire",
            PartKind.DragonSkull => "icons/award",
            _ => "uiicons/engrenagem",
        };

        static string PlaceDescription(PartKind kind) => kind switch
        {
            PartKind.Workbench => "O carpinteiro usa para fazer ferramentas e móveis de madeira.",
            PartKind.Oven => "O cozinheiro assa pão e prepara refeições.",
            PartKind.Millstone => "Transforma trigo em farinha. Com energia, mói até 3 vezes mais rápido.",
            PartKind.Smelter => "O ferreiro usa toras para fundir ferro e cobre. Cobre e estanho viram bronze.",
            PartKind.Forge => "O ferreiro aquece o metal aqui antes de trabalhá-lo na bigorna.",
            PartKind.Anvil => "O ferreiro fabrica ferramentas, armas e armaduras; precisa de uma forja por perto.",
            PartKind.MasonBench => "O artesão de pedra transforma pedra em tijolos.",
            PartKind.Loom => "O tecelão transforma linho ou lã em tecido.",
            PartKind.Kiln => "O artesão de pedra queima argila aqui e faz peças de cerâmica.",
            PartKind.AlchemyBench => "Precisa de teto.",
            PartKind.TrainingDummy => "Lenhadores, mineiros e agricultores praticam seus ofícios aqui.",
            PartKind.ApprenticeBench => "Artesãos praticam o próprio ofício nesta bancada.",
            PartKind.Fence => "Cerca baixa: impede a passagem de moradores e animais.",
            PartKind.Gate => "Moradores passam pelo portão; animais e invasores ficam do lado de fora.",
            PartKind.Beehive => "Abelhas produzem mel e cera perto de flores; o agricultor recolhe os dois.",
            PartKind.Well => $"Balde para regar em qualquer lugar: {WeatherRules.WellSeconds:0} s por balde, {WeatherRules.WellDroughtSeconds:0} s na seca. Não enche canal nem roda.",
            PartKind.Trap => "Fica escondida no chão e derruba por um tempo o invasor que pisa nela.",
            PartKind.TrophyStand => "Exibe o troféu do chefe orc e deixa o cômodo mais bonito.",
            PartKind.Ballista => "Atira nos orcs a até 12 blocos. Só o engenheiro monta.",
            PartKind.WeaponRack => $"Guarda até {MilitiaRules.RackSlots} armas de milícia (lanças e fundas).",
            PartKind.Catapult => "Arremessa pedras nos orcs entre 4 e 16 blocos. Só o engenheiro monta.",
            PartKind.Statue => "Enfeita a praça e custa moedas do tesouro além dos materiais.",
            PartKind.Fountain => "Enfeita a praça e custa moedas do tesouro além dos materiais.",
            PartKind.Bed => "Um morador usa esta cama para dormir; quartos bonitos melhoram o ânimo.",
            PartKind.Table => "Mesa de 2 × 2 blocos.",
            PartKind.SideTable => "Mesa de 1 × 1 bloco.",
            PartKind.Chair => "Parte da mobília de um quarto; ajuda a deixá-lo mais bonito.",
            PartKind.Chest => "Guarda itens fora da chuva; alimentos estragam mais devagar aqui.",
            PartKind.Crate => "Um pequeno espaço fechado para guardar itens.",
            PartKind.Strongbox => "Mostra as moedas do tesouro da vila; não guarda itens.",
            PartKind.MarketStall => "Itens colocados à venda aqui podem ser comprados por viajantes.",
            PartKind.Tent => $"Teto de {FrostRules.TentReach * 2 + 1} × {FrostRules.TentReach * 2 + 1}. Com 1 tora, fogo por meio dia.",
            PartKind.IceBox => $"Com gelo, a comida a até {ColdStoreRules.IceBoxReach:0} blocos não estraga. Gasta 1 gelo a cada {ColdStoreRules.IceDays:0} dias.",
            PartKind.ColdChamber => $"A comida a até {ColdStoreRules.ChamberReach:0} blocos não estraga.",
            PartKind.OfferingPost => $"No território do dragão: um animal amarrado aqui tira {DragonRules.IreOffering:0} de Ira no próximo voo.",
            PartKind.IgneousAltar => $"A até {MageRules.AltarLavaReach} blocos de lava, um por mundo. O rito de {MageRules.RiteDays:0} dias faz o Mago de Fogo.",
            PartKind.DragonSkull => $"+{DragonRules.SkullRank} no rank da vila.",
            PartKind.Rug or PartKind.FurRug or PartKind.FlowerPot or PartKind.Vase or PartKind.ClothBanner => "Enfeite que deixa o cômodo mais bonito.",
            PartKind.AntlerTrophy => $"Clique numa parede para pendurar. Beleza {PartCatalog.Beauty(PartKind.AntlerTrophy):0}.",
            PartKind.Lamp => "Ilumina um cômodo depois que escurece.",
            PartKind.LampPost => "Ilumina o lado de fora à noite; quem trabalha perto mantém o ritmo do dia.",
            PartKind.CrystalLamp => $"Luz de {CaveRules.CrystalLampRadius:0} blocos.",
            PartKind.Pedestal => $"Com uma relíquia: +{CaveRules.PedestalRank} no rank da vila.",
            PartKind.SilverBell => "Sino do vigia.",
            PartKind.MayorDesk => "Cada cidade tem uma só. Precisa de teto e não pode ficar dentro de uma casa.",
            PartKind.StandingStone => $"O Vigor do Druida se refaz aqui quando há {ForestRules.GroveTrees} árvores vivas a até {ForestRules.GroveReach:0} blocos e uma delas é a muda ancestral crescida.",
            PartKind.ContainmentMarker => $"A mancha não avança a menos de {SwampRules.HoldReach:0} blocos dele.",
            PartKind.Astrolabe => $"Precisa de céu aberto. Mostra os sinais dos eventos {WorldEventRules.AstrolabeEarlierDays:0} dias antes e a previsão do tempo de {WorldEventRules.ForecastDaysAstrolabe} dias.",
            PartKind.WaterWheel => "Gera energia quando água cai sobre a roda; deixe espaço livre para as pás girarem.",
            PartKind.Windmill or PartKind.Windmill2 or PartKind.Windmill3 or PartKind.Windmill4 => $"Gera energia com o vento. As pás ocupam {PartCatalog.SailRadiusOf(kind) * 2 + 1} × {PartCatalog.SailRadiusOf(kind) * 2 + 1} blocos ao girar.",
            PartKind.Shaft or PartKind.VerticalShaft => "Leva energia entre máquinas alinhadas.",
            PartKind.Gearbox => "Liga eixos; pode mudar a direção ou dividir a energia.",
            PartKind.HandCrank => "Um morador gira a manivela para fornecer energia às máquinas.",
            PartKind.ChainSprocket => "Duas rodas dentadas ligadas por corrente levam energia entre eixos distantes.",
            _ => "",
        };

        static string SeasonIcon(Season s) => s switch
        {
            Season.Summer => "icons/sol",
            Season.Autumn => "icons/folha",
            Season.Winter => "icons/neve",
            _ => "icons/planta",
        };

        /// <summary>Materials as swatches (the item's picture), the chosen one framed; the tooltip
        /// says what it is, what one costs and what the stock holds.</summary>
        static VisualElement Swatches((string name, ushort block, Item picture)[] items, ushort chosen, ColonyStock stock, System.Action<ushort> pick, bool allowRemoval = false)
        {
            var row = Cozy.Row(0);
            row.style.flexWrap = Wrap.Wrap;
            foreach ((string name, ushort block, Item picture) in items)
            {
                ushort b = block;
                bool remove = allowRemoval && block == BlockIds.Air;
                bool on = chosen == block;
                VisualElement tile = Cozy.Tile(38f, 38f, () => pick(b), chosen: on, fill: Cozy.Fundo);
                tile.name = "material-" + block;
                tile.style.marginRight = 4;
                tile.style.marginBottom = 2;
                VisualElement pic = remove ? Cozy.Icon("icons/lixeira", Color.white, 22f)
                    // Sem ícone próprio, um bloco na cor do material (o genérico é uma picareta ou um machado).
                    : Cozy.Sprite("itemicons/" + picture.ToString().ToLowerInvariant()) == null ? Cozy.Icon("uiicons/bloco", Color.Lerp(ItemCatalog.Color(picture), Color.white, 0.35f), 24f)
                    : Cozy.ItemIcon(picture, 24f);
                pic.pickingMode = PickingMode.Ignore;
                tile.Add(pic);
                Item cost = block == 0 ? Item.Log : Colony.CostOf(block, out Item c) ? c : Item.Log;
                bool hasCost = !remove && (block == 0 || Colony.CostOf(block, out _));
                tile.tooltip = remove ? $"{name}: o material volta (1 a cada {BuildCredit.BlocksPerResource} blocos)"
                    : hasCost ? $"{name}\n1 {ItemCatalog.Name(cost).ToLowerInvariant()} a cada {BuildCredit.BlocksPerResource} blocos · no estoque: {stock.Get(cost)}" : name;
                if (hasCost && stock.Get(cost) == 0) tile.style.opacity = 0.55f;
                row.Add(tile);
            }
            return row;
        }

        /// <summary>Materials to choose from (the swatches of the palette).</summary>
        static VisualElement MaterialGrid((string name, ushort block, Item picture)[] items, ushort chosen, ColonyStock stock, System.Action<ushort> pick, bool allowRemoval = false) =>
            Swatches(items, chosen, stock, pick, allowRemoval);

        /// <summary>The four walls as bars round a house: a click opens or closes one (open:
        /// only the corner posts and a beam stand there).</summary>
        VisualElement OpenSides(byte open)
        {
            var box = new VisualElement();
            box.style.width = box.style.height = 84;
            box.style.backgroundColor = Cozy.Fundo;
            Cozy.Border(box, Cozy.Moldura, 2f);
            VisualElement house = Cozy.Icon("icons/house", Color.white, 28f);
            house.style.position = Position.Absolute;
            house.style.left = house.style.top = 26;
            box.Add(house);
            string[] names = { "Frente", "Direita", "Fundos", "Esquerda" };
            for (int side = 0; side < 4; side++)
            {
                int bit = 1 << side;
                bool isOpen = (open & bit) != 0;
                var bar = new VisualElement();
                bar.style.position = Position.Absolute;
                bool across = side == 0 || side == 2;
                bar.style.width = across ? 60 : 8;
                bar.style.height = across ? 8 : 60;
                if (side == 0) { bar.style.left = 10; bar.style.bottom = 6; }
                else if (side == 2) { bar.style.left = 10; bar.style.top = 6; }
                else if (side == 3) { bar.style.left = 6; bar.style.top = 10; }
                else { bar.style.right = 6; bar.style.top = 10; }
                bar.style.backgroundColor = isOpen ? new Color(0, 0, 0, 0) : Cozy.Wood;
                if (isOpen)
                {
                    // An open side: a dashed line in mel.
                    bar.style.flexDirection = across ? FlexDirection.Row : FlexDirection.Column;
                    for (int d = 0; d < 6; d++)
                    {
                        var dash = new VisualElement { pickingMode = PickingMode.Ignore };
                        dash.style.width = across ? 6 : 8;
                        dash.style.height = across ? 8 : 6;
                        dash.style.marginRight = across ? 4 : 0;
                        dash.style.marginBottom = across ? 0 : 4;
                        dash.style.backgroundColor = Cozy.Mel;
                        bar.Add(dash);
                    }
                }
                bar.tooltip = $"{names[side]}: {(isOpen ? "aberto" : "fechado")}";
                bar.RegisterCallback<ClickEvent>(_ =>
                {
                    Sounds.Ui("click", 0.3f);
                    ToolController.Instance.HouseOpenSides ^= (byte)bit;
                    OpenSubmenu("construir");
                });
                box.Add(bar);
            }
            return box;
        }
    }
}
