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

        static readonly SheetShape s_food = new SheetShape("comida", "Só no que se come.")
            .Number("mata_fome", "A parte da fome que uma porção mata.", required: true, aboveMin: true, max: 1)
            .Whole("ordem", "O lugar na ordem de escolher o que comer: o menor vem antes. Os crus ficam no fim.", required: true)
            .Bool("cru", "Só se come quando não há outra comida.")
            .Choice("prato", "O que um prato quente melhora até a pessoa dormir.", () => s_dishes);

        static readonly SheetShape s_shape = new SheetShape("item", "O que se carrega, guarda, fabrica ou vende. O que ele faz é código.")
            .Text("nome", "O que o jogador lê.", required: true)
            .Text("um", "Como se conta um: \"1 pote de mel\". Sem ele, o nome em minúsculas.")
            .Text("plural", "Como se contam dois ou mais: \"2 potes de mel\".", required: true)
            .Whole("valor", "Quanto vale, em moedas.", required: true)
            .Whole("carga", "Quantos uma pessoa leva por viagem.", required: true, min: 1)
            .Text("cor", "A cor do volume dele no mundo e nas telas, em seis dígitos: RRGGBB.", required: true)
            .Object("comida", "Só no que se come.", s_food)
            .Number("estraga", "Parte do frescor que se perde por dia numa pilha aberta. Em 1, some num dia.", max: 1)
            .Bool("so_no_frio", "Baú e pote não ajudam a conservar: só a caixa de gelo e a câmara fria.")
            .Choice("pilha", "Como se empilha no estoque.", () => s_stacks, "lado-a-lado")
            .Bool("resiste_a_lava", "Não queima no chão tomado pela lava.");

        static readonly string[] s_ids = SheetNames<Item>.All;

        public static SheetDomain Domain() => new SheetDomain
        {
            Name = "itens",
            About = "Um item novo pede o nome no fim do enum `Item` (e em `ItemCatalog.Last`), a ficha aqui e o modelo `items/nome`. O arquivo é só arrumação: vale o que está na ficha.",
            Kinds = new[] { new SheetKind { Name = Kind, Paths = new[] { "itens/" }, Shape = s_shape, Ids = () => s_ids, Check = Check } },
            Build = Build,
        };

        static void Check(SheetSet set, Sheet s, SheetReport report)
        {
            if (!Hex(s.View.Str("cor"), out _)) report.Error(s.Full.Get("cor"), s.Id, $"\"cor\" espera seis dígitos RRGGBB, e há \"{s.View.Str("cor")}\"");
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
        static Item[] s_foods;
        static ItemSheet s_missing = new ItemSheet { Name = "?", One = "?", Many = "?", Color = new UnityEngine.Color32(255, 0, 255, 255), Value = 1, Carry = 1 };

        /// <summary>No lugar da ficha de um número que não é item nenhum.</summary>
        public static ref readonly ItemSheet Missing => ref s_missing;

        static Action Build(SheetSet set, SheetReport report)
        {
            var rows = new ItemSheet[256];
            for (int i = 0; i < rows.Length; i++) rows[i].Carry = 10;
            var foods = new List<Item>();
            foreach (Sheet s in set.All(Kind))
            {
                SheetView v = s.View, food = v.Sub("comida");
                Item item = SheetNames<Item>.Of(s.Id);
                Hex(v.Str("cor"), out UnityEngine.Color32 color);
                bool eaten = v.Has("comida");
                rows[(int)item] = new ItemSheet
                {
                    Name = v.Str("nome"), One = v.Has("um") ? v.Str("um") : v.Str("nome").ToLowerInvariant(), Many = v.Str("plural"),
                    Color = color, Value = v.Int("valor"), Carry = v.Int("carga"),
                    Food = eaten ? food.Num("mata_fome") : 0f, FoodOrder = eaten ? food.Int("ordem") : 0, Raw = eaten && food.Flag("cru"),
                    Dish = !eaten || !food.Has("prato") ? BuffKind.None : food.Str("prato") == "passo" ? BuffKind.Walk : BuffKind.Work,
                    SpoilPerDay = v.Num("estraga"), OnlyCold = v.Flag("so_no_frio"), SurvivesLava = v.Flag("resiste_a_lava"),
                    Stack = v.Str("pilha") switch { "toras" => StackStyle.Pyramid, "sacos" => StackStyle.Mound, _ => StackStyle.Heap },
                };
                if (eaten) foods.Add(item);
            }
            foods.Sort((a, b) => rows[(int)a].FoodOrder != rows[(int)b].FoodOrder ? rows[(int)a].FoodOrder.CompareTo(rows[(int)b].FoodOrder) : a.CompareTo(b));
            Item[] eat = foods.ToArray();
            return () => { s_rows = rows; s_foods = eat; };
        }

        /// <summary>A ficha de um item (vazia, com <c>Name</c> nulo, para um número sem item).</summary>
        public static ref readonly ItemSheet Of(Item item)
        {
            if (s_rows == null) SheetLibrary.Need("item");
            return ref s_rows[(int)item];
        }

        /// <summary>Tudo que se come, na ordem de escolher.</summary>
        public static Item[] Foods { get { if (s_foods == null) SheetLibrary.Need("item"); return s_foods; } }
    }
}
