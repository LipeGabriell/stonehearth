using System;
using System.Collections.Generic;
using System.Text;

namespace Hearth.Sheets
{
    /// <summary>Uma linha do conferidor: onde, em que ficha, o quê.</summary>
    public readonly struct SheetIssue
    {
        public readonly bool Error;
        public readonly string File, Id, Text;
        public readonly int Line;

        public SheetIssue(bool error, string file, int line, string id, string text)
        {
            Error = error; File = file; Line = line; Id = id ?? ""; Text = text;
        }

        /// <summary>"combate/lutadores/rubro.json, linha 14, rubro.mergulho: campo desconhecido..."</summary>
        public override string ToString() =>
            File + (Line > 0 ? ", linha " + Line : "") + (Id.Length > 0 ? ", " + Id : "") + ": " + Text;
    }

    /// <summary>O que o conferidor achou. Com um erro, nenhuma ficha entra; aviso só é listado.</summary>
    public sealed class SheetReport
    {
        public readonly List<SheetIssue> Errors = new List<SheetIssue>(), Warnings = new List<SheetIssue>();
        /// <summary>Contas para mostrar no fim (quantas fichas, quantos campos herdados faltam).</summary>
        public readonly List<string> Notes = new List<string>();

        public bool Ok => Errors.Count == 0;

        public void Error(string file, int line, string id, string text) => Errors.Add(new SheetIssue(true, file, line, id, text));
        public void Warn(string file, int line, string id, string text) => Warnings.Add(new SheetIssue(false, file, line, id, text));
        public void Error(SheetNode at, string id, string text) => Error(at.File, at.Line, id, text);
        public void Warn(SheetNode at, string id, string text) => Warn(at.File, at.Line, id, text);

        public string Text(int most = int.MaxValue)
        {
            var sb = new StringBuilder();
            void Part(string title, List<SheetIssue> list)
            {
                if (list.Count == 0) return;
                sb.Append(sb.Length > 0 ? "\n" : "").Append(list.Count).Append(' ').Append(title).Append(list.Count == 1 ? ":" : "s:");
                for (int i = 0; i < list.Count && i < most; i++) sb.Append("\n  ").Append(list[i]);
                if (list.Count > most) sb.Append("\n  e mais ").Append(list.Count - most);
            }
            Part("erro", Errors);
            Part("aviso", Warnings);
            foreach (string n in Notes) sb.Append(sb.Length > 0 ? "\n" : "").Append(n);
            return sb.ToString();
        }

        // ------------------------------------------------------------------ "você quis dizer"

        /// <summary>O nome mais parecido com o que foi escrito, se houver um perto o bastante (senão null).</summary>
        public static string Nearest(string wrong, IEnumerable<string> right)
        {
            string best = null;
            int least = Math.Max(2, wrong.Length / 3) + 1;
            foreach (string r in right)
            {
                int d = Distance(wrong.ToLowerInvariant(), r.ToLowerInvariant());
                if (d < least || (d == least && best != null && string.CompareOrdinal(r, best) < 0)) { least = d; best = r; }
            }
            return best;
        }

        public static string Suggest(string wrong, IEnumerable<string> right)
        {
            string near = Nearest(wrong, right);
            return near == null ? "" : $" Você quis dizer \"{near}\"?";
        }

        static int Distance(string a, string b)
        {
            var row = new int[b.Length + 1];
            for (int j = 0; j <= b.Length; j++) row[j] = j;
            for (int i = 1; i <= a.Length; i++)
            {
                int diagonal = row[0];
                row[0] = i;
                for (int j = 1; j <= b.Length; j++)
                {
                    int up = row[j];
                    row[j] = Math.Min(Math.Min(row[j] + 1, row[j - 1] + 1), diagonal + (a[i - 1] == b[j - 1] ? 0 : 1));
                    diagonal = up;
                }
            }
            return row[b.Length];
        }
    }
}
