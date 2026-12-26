using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Newtonsoft.Json;

namespace Hearth.Sheets
{
    public enum SheetNodeKind : byte { Null, Text, Number, Bool, List, Object }

    /// <summary>
    /// Um pedaço de ficha já lido, com o arquivo e a linha de onde veio. A herança copia estes nós de uma
    /// ficha para a outra sem trocar a origem, e é assim que se responde "de onde veio este número".
    /// </summary>
    public sealed class SheetNode
    {
        public SheetNodeKind Kind;
        public string Text = "";
        public double Number;
        public bool Bool;
        /// <summary>O número foi escrito sem casa decimal.</summary>
        public bool Whole;
        public List<SheetNode> Items;
        /// <summary>Os campos, na ordem do arquivo.</summary>
        public List<KeyValuePair<string, SheetNode>> Fields;
        public string File = "";
        public int Line;

        public bool Has(string field) => Get(field) != null;

        public SheetNode Get(string field)
        {
            if (Fields == null) return null;
            foreach (KeyValuePair<string, SheetNode> f in Fields) if (f.Key == field) return f.Value;
            return null;
        }

        public void Set(string field, SheetNode value)
        {
            for (int i = 0; i < Fields.Count; i++)
                if (Fields[i].Key == field) { Fields[i] = new KeyValuePair<string, SheetNode>(field, value); return; }
            Fields.Add(new KeyValuePair<string, SheetNode>(field, value));
        }

        /// <summary>Uma cópia que se pode mexer (os filhos também), com a mesma origem.</summary>
        public SheetNode Clone()
        {
            var n = (SheetNode)MemberwiseClone();
            if (Items != null) { n.Items = new List<SheetNode>(Items.Count); foreach (SheetNode i in Items) n.Items.Add(i.Clone()); }
            if (Fields != null)
            {
                n.Fields = new List<KeyValuePair<string, SheetNode>>(Fields.Count);
                foreach (KeyValuePair<string, SheetNode> f in Fields) n.Fields.Add(new KeyValuePair<string, SheetNode>(f.Key, f.Value.Clone()));
            }
            return n;
        }

        /// <summary>O valor como se escreve na ficha (numa linha só).</summary>
        public override string ToString()
        {
            switch (Kind)
            {
                case SheetNodeKind.Text: return "\"" + Text + "\"";
                case SheetNodeKind.Number: return Number.ToString("0.######", CultureInfo.InvariantCulture);
                case SheetNodeKind.Bool: return Bool ? "true" : "false";
                case SheetNodeKind.List:
                case SheetNodeKind.Object:
                {
                    bool list = Kind == SheetNodeKind.List;
                    int n = list ? Items.Count : Fields.Count;
                    var sb = new StringBuilder(list ? "[" : "{");
                    for (int i = 0; i < n; i++)
                    {
                        sb.Append(i > 0 ? ", " : list ? "" : " ");
                        if (list) sb.Append(Items[i]); else sb.Append('"').Append(Fields[i].Key).Append("\": ").Append(Fields[i].Value);
                    }
                    return sb.Append(list ? "]" : n > 0 ? " }" : "}").ToString();
                }
                default: return "null";
            }
        }
    }

    /// <summary>
    /// Lê um arquivo de ficha: JSON puro, sem as folgas que o leitor do Newtonsoft aceita (aspas simples,
    /// nome sem aspas, comentário, NaN, campo repetido, vírgula sobrando). Cada folga vira erro com a linha.
    /// </summary>
    public static class SheetReader
    {
        /// <summary>O nó da raiz, ou null com o erro anotado no relatório.</summary>
        public static SheetNode Read(string file, string text, SheetReport report)
        {
            int spare = SpareComma(text);
            if (spare > 0) { report.Error(file, spare, "", "sobrou uma vírgula antes de fechar"); return null; }
            using var reader = new JsonTextReader(new StringReader(text)) { DateParseHandling = DateParseHandling.None, FloatParseHandling = FloatParseHandling.Double, MaxDepth = 32 };
            try
            {
                if (!reader.Read()) { report.Error(file, 1, "", "o arquivo está vazio"); return null; }
                SheetNode root = Value(reader, file, report);
                while (reader.Read())
                    if (reader.TokenType != JsonToken.None) { report.Error(file, reader.LineNumber, "", "sobrou texto depois do fim da ficha"); return null; }
                return root;
            }
            catch (JsonReaderException e)
            {
                report.Error(file, AtLeastOne(e.LineNumber), "", "não é um JSON válido: " + Portuguese(e, text));
                return null;
            }
            catch (SheetSyntax e)
            {
                report.Error(file, e.Line, "", e.Message);
                return null;
            }
        }

        /// <summary>A linha de uma vírgula seguida de } ou ] (o Newtonsoft deixa passar), ou 0.</summary>
        static int SpareComma(string text)
        {
            int line = 1, comma = 0;
            bool quoted = false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '\n') line++;
                if (quoted) { if (c == '\\') i++; else if (c == '"') quoted = false; continue; }
                if (char.IsWhiteSpace(c)) continue;
                if ((c == '}' || c == ']') && comma > 0) return comma;
                comma = c == ',' ? line : 0;
                quoted = c == '"';
            }
            return 0;
        }

        static int AtLeastOne(int line) => line < 1 ? 1 : line;

        /// <summary>O leitor explica em inglês; as causas comuns ganham frase nossa.</summary>
        static string Portuguese(JsonReaderException e, string text)
        {
            string m = e.Message;
            if (m.Contains("After parsing a value")) return "falta uma vírgula, ou sobra um valor, antes daqui";
            if (m.Contains("Unexpected end")) return "o arquivo acaba antes de fechar uma chave ou um colchete";
            if (m.Contains("Unterminated string")) return "um texto abriu aspas e não fechou";
            if (m.Contains("Invalid property identifier")) return "aqui devia vir o nome de um campo entre aspas; confira se sobrou uma vírgula";
            if (m.Contains("Invalid character after parsing property name")) return "falta o sinal de dois pontos depois do nome do campo";
            if (m.Contains("Unexpected character encountered while parsing value")) return "este valor não é número, texto entre aspas, true nem false";
            if (m.Contains("not a valid")) return "este número não foi entendido";
            return "o leitor disse: " + m;
        }

        sealed class SheetSyntax : Exception
        {
            public readonly int Line;
            public SheetSyntax(int line, string message) : base(message) => Line = line;
        }

        static SheetNode Value(JsonTextReader r, string file, SheetReport report)
        {
            var n = new SheetNode { File = file, Line = r.LineNumber };
            switch (r.TokenType)
            {
                case JsonToken.String:
                    if (r.QuoteChar != '"') throw new SheetSyntax(r.LineNumber, "texto entre aspas simples; use aspas duplas");
                    n.Kind = SheetNodeKind.Text;
                    n.Text = (string)r.Value;
                    return n;
                case JsonToken.Integer:
                    n.Kind = SheetNodeKind.Number;
                    n.Whole = true;
                    n.Number = Convert.ToDouble(r.Value, CultureInfo.InvariantCulture);
                    return n;
                case JsonToken.Float:
                    n.Kind = SheetNodeKind.Number;
                    n.Number = (double)r.Value;
                    if (double.IsNaN(n.Number) || double.IsInfinity(n.Number)) throw new SheetSyntax(r.LineNumber, "NaN e infinito não são números de ficha");
                    return n;
                case JsonToken.Boolean:
                    n.Kind = SheetNodeKind.Bool;
                    n.Bool = (bool)r.Value;
                    return n;
                case JsonToken.Null:
                    throw new SheetSyntax(r.LineNumber, "null não diz nada; apague o campo para usar o padrão");
                case JsonToken.StartArray:
                    n.Kind = SheetNodeKind.List;
                    n.Items = new List<SheetNode>();
                    while (Next(r) && r.TokenType != JsonToken.EndArray) n.Items.Add(Value(r, file, report));
                    return n;
                case JsonToken.StartObject:
                    n.Kind = SheetNodeKind.Object;
                    n.Fields = new List<KeyValuePair<string, SheetNode>>();
                    while (Next(r) && r.TokenType != JsonToken.EndObject)
                    {
                        string name = (string)r.Value;
                        int line = r.LineNumber;
                        if (r.QuoteChar != '"') throw new SheetSyntax(line, $"o nome do campo {name} precisa de aspas duplas");
                        if (n.Has(name)) throw new SheetSyntax(line, $"o campo \"{name}\" aparece duas vezes");
                        if (!Next(r)) break;
                        SheetNode v = Value(r, file, report);
                        v.Line = line; // a linha do nome, que é onde se procura
                        n.Fields.Add(new KeyValuePair<string, SheetNode>(name, v));
                    }
                    return n;
                case JsonToken.Comment:
                    throw new SheetSyntax(r.LineNumber, "JSON não tem comentário; ponha a explicação na especificação");
                default:
                    throw new SheetSyntax(r.LineNumber, "valor que não se entende (" + r.TokenType + ")");
            }
        }

        static bool Next(JsonTextReader r)
        {
            if (!r.Read()) throw new SheetSyntax(AtLeastOne(r.LineNumber), "o arquivo acaba antes de fechar uma chave ou um colchete");
            if (r.TokenType == JsonToken.Comment) throw new SheetSyntax(r.LineNumber, "JSON não tem comentário; ponha a explicação na especificação");
            return true;
        }
    }
}
