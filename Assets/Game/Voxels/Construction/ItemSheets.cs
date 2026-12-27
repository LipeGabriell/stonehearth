using System;
using System.Collections.Generic;
using System.Globalization;
using Hearth.Sheets;
using Hearth.Village;

namespace Hearth.Voxels.Construction
{
    /// <summary>O que a ficha de um item diz.</summary>
    public struct ItemSheet
    {
        /// <summary>O nome; e como se conta ("1 pão", "2 pães").</summary>
        public string Name, One, Many;
        public UnityEngine.Color32 Color;
        public int Value, Carry;
        /// <summary>Quanto da fome uma porção mata (0: não se come), o lugar dela na ordem de comer, se é crua, e o ânimo do prato.</summary>
        public float Food;
        public int FoodOrder;
        public bool Raw;
        public BuffKind Dish;
        public float SpoilPerDay;
        public bool OnlyCold, SurvivesLava;
        public StackStyle Stack;
        /// <summary>O grupo dele nas telas que procuram ou guardam.</summary>
        public ItemKind Kind;
        public ItemGear Gear;
        public bool Fruit, Ore, Fuel, Furniture, BackToStock;
        /// <summary>Quanto acelera a mineração ou o corte (1: nada).</summary>
        public float ToolSpeed;
        /// <summary>De onde vem o que nenhuma receita faz, ou null.</summary>
        public string Source;
        /// <summary>O desenho emprestado enquanto não há um próprio, ou null.</summary>
        public string SpareIcon;
        public UnityEngine.Color32 SpareTint;
    }

    /// <summary>Como se usa: arma, roupa e ferramenta duram, mudam de mão e guardam autor e qualidade; a munição se gasta.</summary>
    public enum ItemGear : byte { None, Weapon, Clothing, Tool, Ammo }

    /// <summary>Um conjunto de itens em números, para levar a um job.</summary>
    public struct ItemSet
    {
        ulong _a, _b, _c, _d;

        public bool Has(Item item)
        {
            int i = (int)item;
            ulong part = i < 64 ? _a : i < 128 ? _b : i < 192 ? _c : _d;
            return (part & 1ul << (i & 63)) != 0;
        }

        public void Add(Item item)
        {
            int i = (int)item;
            ulong bit = 1ul << (i & 63);
            if (i < 64) _a |= bit; else if (i < 128) _b |= bit; else if (i < 192) _c |= bit; else _d |= bit;
        }
    }

    /// <summary>
    /// As fichas de item (BASE-6): uma por <see cref="Item"/>, com os fatos que antes estavam em dezenas de
    /// listas. O que o item faz (beber, vestir, acender, plantar) continua em código.
    /// </summary>
    public static class ItemSheets
    {
        public const string Kind = "item";

        static readonly string[] s_dishes = { "trabalho", "passo" };
        static readonly string[] s_stacks = { "lado-a-lado", "toras", "sacos" };
        /// <summary>Na ordem de <see cref="ItemKind"/> e de <see cref="ItemGear"/>.</summary>
        static readonly string[] s_kinds = { "comida", "madeira", "pedra", "tecido", "ferramenta", "roupa", "pocao", "movel", "outro" };
        static readonly string[] s_gear = { "arma", "roupa", "ferramenta", "municao" };

        static readonly SheetShape s_food = new SheetShape("comida", "Só no que se come.")
            .Number("mata_fome", "A parte da fome que uma porção mata.", required: true, aboveMin: true, max: 1)
            .Whole("ordem", "O lugar na ordem de escolher o que comer: o menor vem antes. Os crus ficam no fim.", required: true)
            .Bool("cru", "Só se come quando não há outra comida.")
            .Choice("prato", "O que um prato quente melhora até a pessoa dormir.", () => s_dishes)
            .Bool("fruta", "Dá-se de presente a um amigo.");

        static readonly SheetShape s_shape = new SheetShape("item", "O que se carrega, guarda, fabrica ou vende. O que ele faz é código.")
            .Text("nome", "O que o jogador lê.", required: true)
            .Text("um", "Como se conta um: \"1 pote de mel\". Sem ele, o nome em minúsculas.")
            .Text("plural", "Como se contam dois ou mais: \"2 potes de mel\".", required: true)
            .Choice("tipo", "O grupo dele no estoque da Cidade, no armazém e nas receitas.", () => s_kinds, required: true)
            .Whole("valor", "Quanto vale, em moedas.", required: true)
            .Whole("carga", "Quantos uma pessoa leva por viagem.", required: true, min: 1)
            .Text("cor", "A cor do volume dele no mundo e nas telas, em seis dígitos: RRGGBB.", required: true)
            .Object("comida", "Só no que se come.", s_food)
            .Number("estraga", "Parte do frescor que se perde por dia numa pilha aberta. Em 1, some num dia.", max: 1)
            .Bool("so_no_frio", "Baú e pote não ajudam a conservar: só a caixa de gelo e a câmara fria.")
            .Choice("pilha", "Como se empilha no estoque.", () => s_stacks, "lado-a-lado")
            .Bool("resiste_a_lava", "Não queima no chão tomado pela lava.")
            .Bool("minerio", "Sai de um veio da rocha comum.")
            .Bool("combustivel", "Numa receita da fornalha, da forja ou do forno, a lava por perto o dispensa.")
            .Bool("movel", "Um móvel inteiro: tem qualidade, cabem dois num carrinho e volta ao estoque.")
            .Bool("volta_ao_estoque", "A peça posta com ele o devolve ao ser desmontada. Todo móvel já volta.")
            .Choice("equipamento", "Arma, roupa e ferramenta duram e guardam autor e qualidade; munição se gasta.", () => s_gear)
            .Number("acelera", "Multiplica a velocidade de minerar (picareta) ou de cortar (machado).", 1, min: 1, max: 10)
            .Text("vem_de", "De onde vem o que nenhuma receita faz (a aba Como fazer). {rocha} e {fragmentos}: quantos dão uma pedra.")
            .Text("icone_provisorio", "O desenho emprestado de um item que ainda não tem o seu.")
            .Text("cor_provisoria", "A cor desse desenho, se não for a do item.");

        static readonly string[] s_ids = SheetNames<Item>.All;

        public static SheetDomain Domain() => new SheetDomain
        {
            Name = "itens",
            About = "Um item novo pede o nome no fim do enum `Item` (e em `ItemCatalog.Last`), a ficha aqui e o modelo `items/nome`. O arquivo é só arrumação: vale o que está na ficha.",
            Kinds = new[] { new SheetKind { Name = Kind, Paths = new[] { "itens/" }, Shape = s_shape, Ids = () => s_ids, Check = Check } },
            Build = Build,
            Lacks = Lacks,
        };

        static void Check(SheetSet set, Sheet s, SheetReport report)
        {
            if (!Hex(s.View.Str("cor"), out _)) report.Error(s.Full.Get("cor"), s.Id, $"\"cor\" espera seis dígitos RRGGBB, e há \"{s.View.Str("cor")}\"");
            SheetView v = s.View;
            string kind = v.Str("tipo");
            if (v.Has("comida") && kind != "comida") report.Error(s.Full.Get("tipo"), s.Id, $"o que se come é do tipo comida, e o tipo escrito é {kind}");
            if (v.Flag("movel") && kind != "movel") report.Error(s.Full.Get("tipo"), s.Id, $"um móvel inteiro é do tipo movel, e o tipo escrito é {kind}");
            if (v.Has("cor_provisoria") && !v.Has("icone_provisorio")) report.Error(s.Full.Get("cor_provisoria"), s.Id, "\"cor_provisoria\" só vale com \"icone_provisorio\"");
            else if (v.Has("cor_provisoria") && !Hex(v.Str("cor_provisoria"), out _)) report.Error(s.Full.Get("cor_provisoria"), s.Id, $"\"cor_provisoria\" espera seis dígitos RRGGBB, e há \"{v.Str("cor_provisoria")}\"");
            if (s.View.Flag("so_no_frio") && s.View.Num("estraga") <= 0f) report.Error(s.Full.Get("so_no_frio"), s.Id, "\"so_no_frio\" só vale no que estraga");
        }

        static bool Hex(string text, out UnityEngine.Color32 color)
        {
            color = default;
            if (text.Length != 6 || !uint.TryParse(text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint v)) return false;
            color = new UnityEngine.Color32((byte)(v >> 16), (byte)(v >> 8), (byte)v, 255);
            return true;
        }

        // ------------------------------------------------------------------ em uso

        static ItemSheet[] s_rows;
        static Item[] s_foods, s_ores;
        static ItemSet s_weapons, s_clothing;
        static ItemSheet s_missing = new ItemSheet { Name = "?", One = "?", Many = "?", ToolSpeed = 1f, Kind = ItemKind.Other, Color = new UnityEngine.Color32(255, 0, 255, 255), Value = 1, Carry = 1 };

        /// <summary>No lugar da ficha de um número que não é item nenhum.</summary>
        public static ref readonly ItemSheet Missing => ref s_missing;

        static Action Build(SheetSet set, SheetReport report)
        {
            var rows = new ItemSheet[256];
            for (int i = 0; i < rows.Length; i++) { rows[i].Carry = 10; rows[i].ToolSpeed = 1f; rows[i].Kind = ItemKind.Other; }
            ItemSet weapons = default, clothing = default;
            List<Item> foods = new List<Item>(), ores = new List<Item>();
            foreach (Sheet s in set.All(Kind))
            {
                SheetView v = s.View, food = v.Sub("comida");
                Item item = SheetNames<Item>.Of(s.Id);
                Hex(v.Str("cor"), out UnityEngine.Color32 color);
                UnityEngine.Color32 tint = color;
                if (v.Has("cor_provisoria")) Hex(v.Str("cor_provisoria"), out tint);
                bool eaten = v.Has("comida");
                rows[(int)item] = new ItemSheet
                {
                    Name = v.Str("nome"), One = v.Has("um") ? v.Str("um") : v.Str("nome").ToLowerInvariant(), Many = v.Str("plural"),
                    Color = color, Value = v.Int("valor"), Carry = v.Int("carga"),
                    Food = eaten ? food.Num("mata_fome") : 0f, FoodOrder = eaten ? food.Int("ordem") : 0, Raw = eaten && food.Flag("cru"),
                    Dish = !eaten || !food.Has("prato") ? BuffKind.None : food.Str("prato") == "passo" ? BuffKind.Walk : BuffKind.Work,
                    SpoilPerDay = v.Num("estraga"), OnlyCold = v.Flag("so_no_frio"), SurvivesLava = v.Flag("resiste_a_lava"),
                    Stack = v.Str("pilha") switch { "toras" => StackStyle.Pyramid, "sacos" => StackStyle.Mound, _ => StackStyle.Heap },
                    Kind = (ItemKind)Array.IndexOf(s_kinds, v.Str("tipo")), Gear = (ItemGear)(1 + Array.IndexOf(s_gear, v.Str("equipamento"))),
                    Fruit = eaten && food.Flag("fruta"), Ore = v.Flag("minerio"), Fuel = v.Flag("combustivel"),
                    Furniture = v.Flag("movel"), BackToStock = v.Flag("movel") || v.Flag("volta_ao_estoque"), ToolSpeed = v.Num("acelera"),
                    Source = v.Has("vem_de") ? v.Str("vem_de").Replace("{rocha}", BuildCredit.RockPerStone.ToString()).Replace("{fragmentos}", BuildCredit.LoosePerStone.ToString()) : null,
                    SpareIcon = v.Has("icone_provisorio") ? v.Str("icone_provisorio") : null, SpareTint = tint,
                };
                if (eaten) foods.Add(item);
                if (v.Flag("minerio")) ores.Add(item);
                if (rows[(int)item].Gear == ItemGear.Weapon) weapons.Add(item);
                if (rows[(int)item].Gear == ItemGear.Clothing) clothing.Add(item);
            }
            foods.Sort((a, b) => rows[(int)a].FoodOrder != rows[(int)b].FoodOrder ? rows[(int)a].FoodOrder.CompareTo(rows[(int)b].FoodOrder) : a.CompareTo(b));
            ores.Sort();
            Item[] eat = foods.ToArray(), dig = ores.ToArray();
            return () => { s_rows = rows; s_foods = eat; s_ores = dig; s_weapons = weapons; s_clothing = clothing; };
        }

        /// <summary>A arte que falta (o comando <c>fichas conferir</c>): sem ícone próprio, sem modelo, e o empréstimo que já não precisa.</summary>
        static string Lacks(SheetSet set)
        {
            bool Has(string path) => UnityEngine.Resources.Load(path) != null;
            List<string> icons = new List<string>(), models = new List<string>(), spare = new List<string>();
            foreach (Sheet s in set.All(Kind))
            {
                string name = s.Id.ToLowerInvariant();
                bool icon = Has("Sprites/itemicons/" + name);
                if (!icon) icons.Add(s.Id);
                else if (s.View.Has("icone_provisorio")) spare.Add(s.Id);
                if (!Has("Vox/items/" + name) && !Has("Vox/furniture/" + name) && !Has("Vox/furniture/" + name + "_whole")) models.Add(s.Id);
            }
            string text = $"Itens sem ícone próprio ({icons.Count}): {string.Join(", ", icons)}\nItens sem modelo ({models.Count}): {string.Join(", ", models)}";
            return spare.Count == 0 ? text : text + $"\nJá têm ícone, tire o provisório ({spare.Count}): {string.Join(", ", spare)}";
        }

        /// <summary>A ficha de um item (vazia, com <c>Name</c> nulo, para um número sem item).</summary>
        public static ref readonly ItemSheet Of(Item item)
        {
            if (s_rows == null) SheetLibrary.Need("item");
            return ref s_rows[(int)item];
        }

        /// <summary>Tudo que se come, na ordem de escolher.</summary>
        public static Item[] Foods { get { if (s_foods == null) SheetLibrary.Need("item"); return s_foods; } }

        /// <summary>As armas e as roupas, para quem não pode ler a ficha (os jobs em Burst).</summary>
        public static ItemSet Weapons { get { if (s_rows == null) SheetLibrary.Need("item"); return s_weapons; } }
        public static ItemSet Clothing { get { if (s_rows == null) SheetLibrary.Need("item"); return s_clothing; } }

        /// <summary>O que sai dos veios da rocha comum, na ordem do enum.</summary>
        public static Item[] Ores { get { if (s_ores == null) SheetLibrary.Need("item"); return s_ores; } }
    }
}
