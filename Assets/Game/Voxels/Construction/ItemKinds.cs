namespace Hearth.Voxels.Construction
{
    /// <summary>De que tipo é um item, para quem procura ou guarda. Só apresentação e filtro: nada é salvo com este número.</summary>
    public enum ItemKind : byte { Food, Wood, Stone, Cloth, Tool, Clothing, Potion, Furniture, Other }

    /// <summary>
    /// A classificação dos itens, uma só para o jogo todo: o estoque da Cidade e a janela do armazém
    /// mostram os mesmos grupos. O tipo é obrigatório na ficha (<see cref="ItemSheets"/>).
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

        /// <summary>O tipo de um item, da ficha dele; false para um número que não é item nenhum.</summary>
        public static bool TryOf(Item item, out ItemKind kind)
        {
            ref readonly ItemSheet s = ref ItemSheets.Of(item);
            kind = s.Kind;
            return s.Name != null;
        }

        public static ItemKind Of(Item item)
        {
            if (!TryOf(item, out ItemKind kind)) UnityEngine.Debug.LogError($"ItemKinds: item {item} ({(int)item}) não tem tipo.");
            return kind;
        }
    }
}
