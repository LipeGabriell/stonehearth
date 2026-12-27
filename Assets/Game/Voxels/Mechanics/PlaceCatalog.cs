using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels.Construction;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels.Mechanics
{
    /// <summary>
    /// O que o jogador pode pôr no mundo, e por onde: os grupos do menu Colocar, os materiais do menu
    /// Construir e o motivo de uma peça não poder ser posta. O menu desenha daqui, e a varredura dos
    /// testes (PlaceCatalogTests) confere daqui que nenhuma peça ou bloco com custo fica sem botão:
    /// uma peça nova entra num grupo, ou em <see cref="NotInMenu"/> com o porquê.
    /// </summary>
    public static class PlaceCatalog
    {
        public static readonly string[] Categories = { "Oficinas", "Treino", "Criação", "Defesa", "Praça", "Móveis", "Enfeites", "Engenharia" };
        public const int Workshops = 0, Furniture = 5, Ornaments = 6, Engineering = 7;

        static readonly PartKind[][] s_kinds =
        {
            new[] { PartKind.Workbench, PartKind.Oven, PartKind.Millstone, PartKind.Smelter, PartKind.Forge, PartKind.Anvil, PartKind.MasonBench, PartKind.Loom, PartKind.Kiln, PartKind.AlchemyBench },
            new[] { PartKind.TrainingDummy, PartKind.ApprenticeBench },
            new[] { PartKind.Fence, PartKind.Gate, PartKind.Beehive, PartKind.Well },
            new[] { PartKind.Trap, PartKind.Ballista, PartKind.Catapult, PartKind.TrophyStand, PartKind.WeaponRack },
            new[] { PartKind.Statue, PartKind.Fountain, PartKind.DragonSkull, PartKind.OfferingPost, PartKind.IgneousAltar },
            new[] { PartKind.Bed, PartKind.Table, PartKind.SideTable, PartKind.Chair, PartKind.Chest, PartKind.Crate, PartKind.IceBox, PartKind.ColdChamber, PartKind.Strongbox, PartKind.MarketStall, PartKind.MayorDesk, PartKind.Tent },
            new[] { PartKind.Rug, PartKind.FurRug, PartKind.FlowerPot, PartKind.Lamp, PartKind.LampPost, PartKind.Vase, PartKind.ClothBanner, PartKind.AntlerTrophy, PartKind.CrystalLamp, PartKind.Pedestal, PartKind.SilverBell, PartKind.StandingStone, PartKind.ContainmentMarker, PartKind.Astrolabe },
            new[] { PartKind.WaterWheel, PartKind.Windmill, PartKind.Windmill2, PartKind.Windmill3, PartKind.Windmill4, PartKind.Shaft, PartKind.VerticalShaft, PartKind.Gearbox, PartKind.HandCrank, PartKind.ChainSprocket },
        };

        /// <summary>As peças de um grupo, todas.</summary>
        public static PartKind[] All(int category) => s_kinds[category];

        /// <summary>As que o menu mostra agora (H4-2: a bancada de alquimia só depois da tábua do alambique).</summary>
        public static PartKind[] Shown(EntityManager em, int category) =>
            DeepKnowledge.AlchemyUnlocked(em) ? s_kinds[category] : System.Array.FindAll(s_kinds[category], k => k != PartKind.AlchemyBench);

        /// <summary>As peças fora do menu Colocar, com o porquê.</summary>
        public static readonly IReadOnlyDictionary<PartKind, string> NotInMenu = new Dictionary<PartKind, string>
        {
            { PartKind.Door, "Construir › Porta: vai no vão de uma parede" },
            { PartKind.Window, "Construir › Janela: vai no vão de uma parede" },
            { PartKind.VillageHearth, "a vila já começa com a fogueira, que sobe de nível por obra (VillageFires)" },
        };

        // ------------------------------------------------------------------ materiais

        /// <summary>Um material do menu: o nome, o bloco (0 nas paredes: a casa de madeira) e o item da figura.</summary>
        public static readonly (string name, ushort block, Item picture)[] Walls =
        {
            ("Madeira", 0, Item.Log), ("Tijolo de pedra", BlockIds.StoneBrick, Item.StoneBrick), ("Pedra escura", BlockIds.StoneBrickDark, Item.DarkStone),
            ("Arenito", BlockIds.SandstoneBrick, Item.Sandstone), ("Tijolo de barro", BlockIds.ClayBrick, Item.ClayBrick),
            ("Enxaimel", BlockIds.Plaster, Item.Clay), ("Sapê", BlockIds.Thatch, Item.Grain),
            ("Obsidiana", BlockIds.Obsidian, Item.Obsidian), ("Madeira ancestral (a lava não queima)", BlockIds.AncientPlanks, Item.AncientLog),
        };

        public static readonly (string name, ushort block, Item picture)[] Floors =
        {
            ("Tijolo de pedra", BlockIds.StoneBrick, Item.StoneBrick), ("Tábuas", BlockIds.Planks, Item.Log), ("Pedra escura", BlockIds.StoneBrickDark, Item.DarkStone),
            ("Arenito", BlockIds.SandstoneBrick, Item.Sandstone), ("Tijolo de barro", BlockIds.ClayBrick, Item.ClayBrick),
            ("Obsidiana", BlockIds.Obsidian, Item.Obsidian), ("Madeira ancestral (a lava não queima)", BlockIds.AncientPlanks, Item.AncientLog),
        };

        public static readonly (string name, ushort block, Item picture)[] Covers =
        {
            ("Telhas de madeira", BlockIds.RoofTiles, Item.Log), ("Sapê (trigo)", BlockIds.Thatch, Item.Grain),
        };

        /// <summary>A ferramenta Blocos (o último tira o que está lá).</summary>
        public static readonly (string name, ushort block, Item picture)[] Blocks =
        {
            ("Tijolo de pedra", BlockIds.StoneBrick, Item.StoneBrick), ("Pedra escura", BlockIds.StoneBrickDark, Item.DarkStone), ("Arenito", BlockIds.SandstoneBrick, Item.Sandstone),
            ("Tijolo de barro", BlockIds.ClayBrick, Item.ClayBrick), ("Madeira", BlockIds.Planks, Item.Log), ("Reboco", BlockIds.Plaster, Item.Clay),
            ("Sapê", BlockIds.Thatch, Item.Grain), ("Obsidiana", BlockIds.Obsidian, Item.Obsidian),
            ("Madeira ancestral (a lava não queima)", BlockIds.AncientPlanks, Item.AncientLog), ("Tirar", BlockIds.Air, Item.Log),
        };

        /// <summary>Blocos com custo que não são escolhidos numa lista de materiais, com o porquê.</summary>
        public static readonly IReadOnlyDictionary<ushort, string> NotAMaterial = new Dictionary<ushort, string>
        {
            { BlockIds.DarkWood, "as vigas da parede de enxaimel (BuildPlanner)" },
            { BlockIds.Ladder, "Construir › Escada de mão" },
            { BlockIds.Road, "Construir › Estrada e Rampa" },
            { BlockIds.BridgeDeck, "Construir › Ponte" },
            { BlockIds.BridgePile, "Construir › Ponte (as estacas)" },
            { BlockIds.Boardwalk, "Construir › Passadiço" },
            { BlockIds.Stone, "rocha do terreno: só o mundo gera" },
            { BlockIds.StoneDark, "rocha do terreno: só o mundo gera" },
            { BlockIds.Sandstone, "rocha do terreno: só o mundo gera" },
            { BlockIds.SandstoneDark, "rocha do terreno: só o mundo gera" },
        };

        /// <summary>H4-5: peças que se podem pedir em madeira ancestral (a escolha "Madeira" no menu).</summary>
        public static bool AncientChoice(PartKind kind) => kind == PartKind.Door || kind == PartKind.Gate;

        // ------------------------------------------------------------------ motivos

        /// <summary>O que falta ao mundo para esta peça existir (null: nada além do material).</summary>
        public static string Blocked(EntityManager em, PartKind kind)
        {
            switch (kind)
            {
                case PartKind.IgneousAltar:
                    return Altar.Placed(em) ? "já há um altar ígneo no mundo" : null;
                case PartKind.DragonSkull:
                {
                    if (Colony.Stock(em).Get(Item.DragonSkull) > 0) return null;
                    DragonState state = Dragon.State(em).State;
                    return state == DragonState.Dead ? null : state == DragonState.Fled ? "o dragão fugiu: não deixou crânio" : "só depois de matar o dragão";
                }
                default: return null;
            }
        }

        /// <summary>Por que não dá para pôr a peça ali, dito ao jogador.</summary>
        public static string Why(PlaceError error, PartKind kind) => error switch
        {
            PlaceError.None => null,
            PlaceError.Blocked => "há um bloco no caminho",
            PlaceError.Occupied => "já há um objeto ali",
            PlaceError.NotLoaded => "longe demais",
            PlaceError.NeedsLava => $"precisa estar a até {MageRules.AltarLavaReach} blocos de lava",
            PlaceError.NeedsSky => "precisa de céu aberto",
            PlaceError.OnePerPlace => kind == PartKind.IgneousAltar ? "já há um altar ígneo no mundo" : "já há uma mesa do prefeito neste lugar",
            PlaceError.NeedsWall => "precisa de uma parede de 2 × 2 blocos atrás",
            PlaceError.TooHigh => "fica alto demais para alguém pendurar",
            PlaceError.LowCeiling => $"teto baixo, precisa de {PartCatalog.Headroom(kind)} blocos de altura",
            PlaceError.LinkedPart => "desconecte a corrente antes",
            _ => "não cabe virada assim",
        };

        /// <summary>Um erro que é regra da peça, e não falta de espaço: o cursor diz o motivo antes do clique.</summary>
        public static bool IsRule(PlaceError error) => error is PlaceError.NeedsLava or PlaceError.NeedsSky or PlaceError.OnePerPlace or PlaceError.NeedsWall or PlaceError.TooHigh or PlaceError.LowCeiling;

        /// <summary>A peça cabe ali, mas não vai servir (null: serve).</summary>
        public static string Warning(EntityManager em, PartKind kind, int3 at) =>
            kind == PartKind.OfferingPost && !Dragon.InTerritory(em, at) ? "fora do território do dragão: ele não vem buscar" : null;
    }
}
