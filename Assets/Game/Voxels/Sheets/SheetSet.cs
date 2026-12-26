using System;
using System.Collections.Generic;

namespace Hearth.Sheets
{
    /// <summary>Uma ficha pronta: a herança resolvida, com a origem de cada valor.</summary>
    public sealed class Sheet
    {
        public SheetKind Kind;
        public string Id;
        /// <summary>A posição entre as fichas do tipo, em ordem alfabética do id. Vale só nesta carga.</summary>
        public ushort Index;
        /// <summary>Como está no arquivo dela, e com a base por baixo.</summary>
        public SheetNode Own, Full;
        /// <summary>A ficha dentro da qual foi escrita (o lutador do golpe), ou null.</summary>
        public Sheet Owner;
        /// <summary>De quem herda, ou null.</summary>
        public Sheet Base;
        public string File => Own.File;
        public int Line => Own.Line;
        public SheetView View => new SheetView(Full, Kind.Shape);
    }

    /// <summary>
    /// Leitura de uma ficha já conferida: o valor escrito, ou o padrão do desenho. Os padrões ficam num
    /// lugar só. Pedir um campo que o desenho não tem é erro de programação, e lança.
    /// </summary>
    public readonly struct SheetView
    {
        readonly SheetNode _node;
        readonly SheetShape _shape;

        public SheetView(SheetNode node, SheetShape shape) { _node = node; _shape = shape; }

        public SheetNode Node => _node;
        public bool Has(string field) => _node != null && _node.Has(field);

        SheetField Field(string name) => _shape.Find(name) ?? throw new InvalidOperationException($"{_shape.Name} não tem o campo {name}");

        public float Num(string field)
        {
            SheetNode n = _node?.Get(field);
            return n != null ? (float)n.Number : Convert.ToSingle(Field(field).Default ?? 0);
        }

        public int Int(string field)
        {
            SheetNode n = _node?.Get(field);
            return n != null ? (int)n.Number : Convert.ToInt32(Field(field).Default ?? 0);
        }

        public bool Flag(string field)
        {
            SheetNode n = _node?.Get(field);
            return n != null ? n.Bool : (bool)(Field(field).Default ?? false);
        }

        public string Str(string field)
        {
            SheetNode n = _node?.Get(field);
            return n != null ? n.Text : (string)Field(field).Default ?? "";
        }

        /// <summary>Um objeto dentro da ficha (vazio, com os padrões, se não está escrito).</summary>
        public SheetView Sub(string field)
        {
            SheetField f = Field(field);
            SheetNode n = _node?.Get(field);
            return new SheetView(n, f.Type == SheetFieldType.Variant ? VariantOf(f, n) : f.Shape);
        }

        /// <summary>Os itens de uma lista (nenhum, se não está escrita).</summary>
        public IEnumerable<SheetView> List(string field)
        {
            SheetField f = Field(field);
            SheetNode n = _node?.Get(field);
            if (n == null) yield break;
            foreach (SheetNode i in n.Items) yield return new SheetView(i, f.Type == SheetFieldType.Variant ? VariantOf(f, i) : f.Shape);
        }

        public IEnumerable<string> Strs(string field)
        {
            SheetNode n = _node?.Get(field);
            if (n == null) yield break;
            foreach (SheetNode i in n.Items) yield return i.Text;
        }

        public IEnumerable<KeyValuePair<string, SheetNode>> Pairs(string field)
        {
            SheetNode n = _node?.Get(field);
            if (n == null) yield break;
            foreach (KeyValuePair<string, SheetNode> p in n.Fields) yield return p;
        }

        internal static SheetShape VariantOf(SheetField f, SheetNode n)
        {
            string type = n?.Get("tipo")?.Text;
            foreach (SheetShape v in f.Variants) if (v.Name == type) return v;
            return null;
        }
    }

    /// <summary>Todas as fichas de uma carga, por tipo e por id.</summary>
    public sealed class SheetSet
    {
        readonly Dictionary<string, List<Sheet>> _byKind = new Dictionary<string, List<Sheet>>();
        readonly Dictionary<(string, string), Sheet> _byId = new Dictionary<(string, string), Sheet>();
        static readonly List<Sheet> s_none = new List<Sheet>();

        /// <summary>Muda a cada carga que entra.</summary>
        public int Version { get; internal set; }
        /// <summary>As fichas são as que vieram com o jogo? (texto de todas, resumido; o save guarda)</summary>
        public uint Fingerprint { get; internal set; }

        public IReadOnlyList<Sheet> All(string kind) => _byKind.TryGetValue(kind, out List<Sheet> l) ? l : s_none;
        public Sheet Find(string kind, string id) => id != null && _byId.TryGetValue((kind, id), out Sheet s) ? s : null;
        public ushort IndexOf(string kind, string id) => Find(kind, id)?.Index ?? SheetIds.None;
        /// <summary>O id de um índice desta carga ("" se não existe).</summary>
        public string IdOf(string kind, ushort index) { IReadOnlyList<Sheet> l = All(kind); return index < l.Count ? l[index].Id : ""; }

        public IEnumerable<string> Ids(string kind) { foreach (Sheet s in All(kind)) yield return s.Id; }

        internal bool Add(Sheet s)
        {
            if (!_byId.TryAdd((s.Kind.Name, s.Id), s)) return false;
            if (!_byKind.TryGetValue(s.Kind.Name, out List<Sheet> l)) _byKind[s.Kind.Name] = l = new List<Sheet>();
            l.Add(s);
            return true;
        }

        /// <summary>Em ordem alfabética, com os índices: a mesma pasta dá sempre os mesmos números.</summary>
        internal void Number()
        {
            foreach (List<Sheet> l in _byKind.Values)
            {
                l.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
                for (int i = 0; i < l.Count; i++) l[i].Index = (ushort)i;
            }
        }
    }
}
