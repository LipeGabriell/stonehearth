using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Hearth.Sheets
{
    public enum SheetFieldType : byte
    {
        Text, Number, Whole, Bool,
        /// <summary>Um nome de uma lista fechada (<see cref="SheetField.Options"/>).</summary>
        Choice,
        /// <summary>O id de outra ficha (<see cref="SheetField.Kind"/>).</summary>
        Ref,
        /// <summary>Um objeto com os campos de <see cref="SheetField.Shape"/>.</summary>
        Object,
        /// <summary>Um objeto cujos campos dependem do campo "tipo" (<see cref="SheetField.Variants"/>).</summary>
        Variant,
        /// <summary>Fichas de outro tipo escritas ali dentro (os golpes de um lutador).</summary>
        Sheets,
        /// <summary>Pares nome: valor, com os nomes de <see cref="SheetField.Options"/> ou os ids de <see cref="SheetField.Kind"/>.</summary>
        Map,
    }

    /// <summary>Um campo que uma ficha pode ter: o tipo, o padrão, os limites e a linha dele no LEIA-ME.</summary>
    public sealed class SheetField
    {
        public string Name, Doc;
        public SheetFieldType Type;
        /// <summary>Uma lista de valores deste tipo, em vez de um só.</summary>
        public bool List;
        public bool Required;
        /// <summary>O valor quando o campo não está escrito (número, texto ou sim e não).</summary>
        public object Default;
        public double Min = double.NegativeInfinity, Max = double.PositiveInfinity;
        /// <summary>O próprio limite de baixo não vale (tempo ou alcance zero).</summary>
        public bool AboveMin;
        public Func<IReadOnlyCollection<string>> Options;
        /// <summary>O tipo de ficha citado (Ref, Sheets, Map).</summary>
        public string Kind;
        public SheetShape Shape;
        public SheetShape[] Variants;
        /// <summary>Num Map de escolhas: o valor é uma destas opções (senão, é número).</summary>
        public Func<IReadOnlyCollection<string>> ValueOptions;

        public string DefaultText => Default switch
        {
            null => "",
            bool b => b ? "true" : "false",
            string s => s,
            IFormattable f => f.ToString("0.######", CultureInfo.InvariantCulture),
            _ => Default.ToString(),
        };
    }

    /// <summary>
    /// O desenho de uma ficha (ou de um objeto dentro dela): os campos que existem. É a única descrição
    /// do formato: o conferidor recusa por ela, a leitura tira dela os padrões, e o LEIA-ME sai dela.
    /// </summary>
    public sealed class SheetShape
    {
        public readonly string Name, Doc;
        public readonly List<SheetField> Fields = new List<SheetField>();

        public SheetShape(string name, string doc) { Name = name; Doc = doc; }

        public SheetField Find(string name)
        {
            foreach (SheetField f in Fields) if (f.Name == name) return f;
            return null;
        }

        SheetShape Add(SheetField f) { Fields.Add(f); return this; }

        public SheetShape Text(string name, string doc, bool required = false, string or = "") =>
            Add(new SheetField { Name = name, Doc = doc, Type = SheetFieldType.Text, Required = required, Default = or });

        /// <summary>Uma lista de textos.</summary>
        public SheetShape Texts(string name, string doc) =>
            Add(new SheetField { Name = name, Doc = doc, Type = SheetFieldType.Text, List = true });

        /// <summary>Um número. <paramref name="min"/> 0 por padrão: negativo só onde a ficha disser.</summary>
        public SheetShape Number(string name, string doc, double or = 0, bool required = false, double min = 0, double max = double.PositiveInfinity, bool aboveMin = false) =>
            Add(new SheetField { Name = name, Doc = doc, Type = SheetFieldType.Number, Required = required, Default = or, Min = min, Max = max, AboveMin = aboveMin });

        public SheetShape Whole(string name, string doc, int or = 0, bool required = false, double min = 0, double max = double.PositiveInfinity) =>
            Add(new SheetField { Name = name, Doc = doc, Type = SheetFieldType.Whole, Required = required, Default = or, Min = min, Max = max });

        public SheetShape Bool(string name, string doc, bool or = false) =>
            Add(new SheetField { Name = name, Doc = doc, Type = SheetFieldType.Bool, Default = or });

        public SheetShape Choice(string name, string doc, Func<IReadOnlyCollection<string>> options, string or = null, bool required = false) =>
            Add(new SheetField { Name = name, Doc = doc, Type = SheetFieldType.Choice, Options = options, Default = or, Required = required });

        public SheetShape Ref(string name, string doc, string kind, bool required = false, bool list = false) =>
            Add(new SheetField { Name = name, Doc = doc, Type = SheetFieldType.Ref, Kind = kind, Required = required, List = list });

        public SheetShape Object(string name, string doc, SheetShape shape, bool required = false, bool list = false) =>
            Add(new SheetField { Name = name, Doc = doc, Type = SheetFieldType.Object, Shape = shape, Required = required, List = list });

        public SheetShape Variant(string name, string doc, SheetShape[] variants, bool required = false, bool list = false) =>
            Add(new SheetField { Name = name, Doc = doc, Type = SheetFieldType.Variant, Variants = variants, Required = required, List = list });

        public SheetShape Sheets(string name, string doc, string kind) =>
            Add(new SheetField { Name = name, Doc = doc, Type = SheetFieldType.Sheets, Kind = kind, List = true });

        /// <summary>Pares nome: número, com os nomes de uma lista fechada.</summary>
        public SheetShape Numbers(string name, string doc, Func<IReadOnlyCollection<string>> keys, double min = 0, bool required = false) =>
            Add(new SheetField { Name = name, Doc = doc, Type = SheetFieldType.Map, Options = keys, Min = min, Required = required });

        /// <summary>Pares id de ficha: escolha.</summary>
        public SheetShape Choices(string name, string doc, string kind, Func<IReadOnlyCollection<string>> values) =>
            Add(new SheetField { Name = name, Doc = doc, Type = SheetFieldType.Map, Kind = kind, ValueOptions = values });
    }

    /// <summary>Um tipo de ficha: o nome, onde mora, o desenho e as regras que só ele tem.</summary>
    public sealed class SheetKind
    {
        /// <summary>Como se chama nas mensagens ("lutador", "golpe").</summary>
        public string Name;
        /// <summary>Pastas (com barra no fim) ou arquivos, a partir da pasta das fichas. Vazio: só existe dentro de outra ficha.</summary>
        public string[] Paths = Array.Empty<string>();
        public SheetShape Shape;
        /// <summary>Aceita "base": copia a ficha citada e troca só o que estiver escrito.</summary>
        public bool Inherits;
        /// <summary>Campos que não passam da base para a filha.</summary>
        public string[] NotInherited = Array.Empty<string>();
        /// <summary>O que há de errado com um id deste tipo (null: nada). O padrão é <see cref="SheetIds.Problem"/>.</summary>
        public Func<string, string> IdProblem = SheetIds.Problem;
        /// <summary>Os ids de um tipo que o código cita pelo nome (os valores de um enum): outro nome é erro, e
        /// nome sem ficha também. Null: o tipo só existe nas fichas, e o id é livre.</summary>
        public Func<IReadOnlyCollection<string>> Ids;
        /// <summary>Regras deste tipo, com todas as fichas já ligadas: erros e avisos vão no relatório.</summary>
        public Action<SheetSet, Sheet, SheetReport> Check;
    }

    /// <summary>Os nomes de um enum do jogo, para os ids e as escolhas das fichas.</summary>
    public static class SheetNames<T> where T : struct, Enum
    {
        static string[] s_all;

        /// <summary>Todos, na ordem do código.</summary>
        public static string[] All => s_all ??= Enum.GetNames(typeof(T));
        /// <summary>Todos menos um (o "nenhum" do enum).</summary>
        public static string[] AllBut(T none) => Array.FindAll(All, n => n != none.ToString());
        /// <summary>O valor de um nome já conferido.</summary>
        public static T Of(string name) => (T)Enum.Parse(typeof(T), name);
    }

    /// <summary>
    /// Ids de ficha: texto minúsculo, sem acento, com hífen; ponto separa o dono da parte
    /// ("rubro.mergulho"). Save, teste e comando usam sempre o texto. O índice é a posição na lista em
    /// ordem alfabética e vale só para a carga em que foi feito.
    /// </summary>
    public static class SheetIds
    {
        public const ushort None = ushort.MaxValue;

        public static string Problem(string id)
        {
            if (string.IsNullOrEmpty(id)) return "o id está vazio";
            char last = '-';
            foreach (char c in id)
            {
                bool letter = c >= 'a' && c <= 'z' || c >= '0' && c <= '9';
                if (!letter && c != '-' && c != '.') return $"o id \"{id}\" tem \"{c}\"; use só letras minúsculas sem acento, números, hífen e ponto";
                if (!letter && (last == '-' || last == '.')) return $"o id \"{id}\" tem hífen ou ponto sobrando";
                last = c;
            }
            return last == '-' || last == '.' ? $"o id \"{id}\" tem hífen ou ponto sobrando" : null;
        }
    }
}
