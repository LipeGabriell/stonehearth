namespace Hearth.Voxels.Construction
{
    /// <summary>De que tipo é um item, para quem procura ou guarda. Só apresentação e filtro: nada é salvo com este número.</summary>
    public enum ItemKind : byte { Food, Wood, Stone, Cloth, Tool, Clothing, Potion, Furniture, Other }

    /// <summary>
    /// A classificação dos itens, uma só para o jogo todo: o estoque da Cidade e a janela do armazém
    /// mostram os mesmos grupos. Item novo entra aqui; sem lugar, dá erro no registro e os testes
    /// falham (ErrosDeConteudoTests varre todos).
    /// </summary>
    public static class ItemKinds
    {
        public static readonly ItemKind[] All = (ItemKind[])System.Enum.GetValues(typeof(ItemKind));

        public static string Name(ItemKind kind) => kind switch
        {
            ItemKind.Food => "Comida",
            ItemKind.Wood => "Madeira e plantas",
            ItemKind.Stone => "Pedra e metal",
            ItemKind.Cloth => "Tecido e couro",
            ItemKind.Tool => "Ferramentas e armas",
            ItemKind.Clothing => "Roupas e armaduras",
            ItemKind.Potion => "Poções e ingredientes",
            ItemKind.Furniture => "Móveis e objetos",
            _ => "Outros",
        };

        /// <summary>O tipo de um item; false quando ninguém disse qual é (e ele cai em Outros).</summary>
        public static bool TryOf(Item item, out ItemKind kind)
        {
            if (ItemCatalog.IsFood(item)) { kind = ItemKind.Food; return true; }
            if (ItemCatalog.IsFurniture(item)) { kind = ItemKind.Furniture; return true; }
            ItemKind? found = item switch
            {
                Item.Grain or Item.Flour => ItemKind.Food,

                Item.Log or Item.Sapling or Item.AncientLog or Item.AncientSapling or Item.Resin or Item.Sap or Item.Wax => ItemKind.Wood,

                Item.Stone or Item.StoneBrick or Item.DarkStone or Item.Sandstone or Item.Clay or Item.ClayBrick
                    or Item.Coal or Item.CopperOre or Item.IronOre or Item.GoldOre or Item.TinOre or Item.SilverOre or Item.BlackIronOre or Item.SkyIronOre
                    or Item.IronBar or Item.CopperBar or Item.BronzeBar or Item.SilverBar or Item.GoldBar or Item.BlackSteelBar or Item.SkyIronBar
                    or Item.Crystal or Item.GlacialCrystal or Item.IgneousCrystal or Item.Obsidian or Item.Sulfur or Item.Ash or Item.Peat or Item.Ice => ItemKind.Stone,

                Item.Flax or Item.Wool or Item.Silk or Item.Cloth or Item.Dye or Item.Hide or Item.Leather or Item.ThickPelt or Item.GiantBearPelt
                    or Item.SalamanderHide or Item.ScaledHide or Item.DragonScale => ItemKind.Cloth,

                Item.Axe or Item.Pickaxe or Item.Hoe or Item.Saw or Item.Ladle or Item.Hammer or Item.Chisel or Item.FishingRod or Item.Crook or Item.Snare
                    or Item.Compass or Item.Spindle or Item.Smoker or Item.Lute or Item.TanningKnife or Item.EngineerSquare or Item.Mortar or Item.DruidStaff
                    or Item.Bandage or Item.IronPickaxe or Item.IronAxe or Item.BlackPickaxe or Item.BlackAxe
                    or Item.Plough or Item.Wheelbarrow or Item.Cart or Item.Harness
                    or Item.Sword or Item.WoodenSword or Item.BlackSword or Item.StarBlade or Item.Bow or Item.Longbow or Item.Crossbow or Item.CrystalLens
                    or Item.Sling or Item.MilitiaSpear or Item.ObsidianArrow or Item.FirePot => ItemKind.Tool,

                Item.Helmet or Item.Shield or Item.Vest or Item.FurCoat or Item.SalamanderSuit or Item.ScaleArmor or Item.ScaleVest or Item.HerbMask => ItemKind.Clothing,

                Item.Herbs or Item.HerbalTea or Item.Flask or Item.HealingPotion or Item.FeverTonic or Item.SightElixir or Item.CrawlerOil or Item.VigorTonic
                    or Item.StoneskinPotion or Item.Fertilizer or Item.WarmthElixir or Item.MoonTea or Item.SapBalm or Item.Antidote or Item.RepellentIncense
                    or Item.BladePoison or Item.BloodTonic or Item.GlowMushroom or Item.CrawlerGland or Item.Snowflower or Item.Moonflower or Item.SwampFlower
                    or Item.ToxicFungus or Item.WitchWeed or Item.Essence or Item.StoneHeart or Item.Catalyst or Item.IgneousCore or Item.StarShard => ItemKind.Potion,

                Item.Vase or Item.Pot or Item.Candle or Item.Lantern or Item.Chain or Item.Trophy => ItemKind.Furniture,

                Item.Relic or Item.Tablet or Item.Jewel or Item.WhiteAntler => ItemKind.Other,
                _ => null,
            };
            kind = found ?? ItemKind.Other;
            return found.HasValue;
        }

        public static ItemKind Of(Item item)
        {
            if (!TryOf(item, out ItemKind kind)) UnityEngine.Debug.LogError($"ItemKinds: item {item} ({(int)item}) não tem tipo.");
            return kind;
        }
    }
}
