using System;
using System.Collections.Generic;
using System.Globalization;

namespace Hearth.Sheets
{
    /// <summary>
    /// O conferidor: lê os arquivos, confere cada campo pelo desenho do tipo, liga heranças e
    /// referências, e chama as regras de cada tipo. Um só caminho para o jogo, o comando da bancada e o
    /// teste. Não para no primeiro erro: quem escreve a ficha vê a lista inteira de uma vez.
    /// </summary>
    public static class SheetCheck
    {
        /// <summary>Quantas fichas acima uma pode herdar (duas: dá para achar de onde veio um número).</summary>
        public const int MostLevels = 2;

        /// <summary>Confere e liga os arquivos (caminho a partir da pasta das fichas, com barras; texto).
        /// As fichas voltam mesmo com erro, para a mensagem; só valem com <see cref="SheetReport.Ok"/>.</summary>
        public static SheetSet Run(IEnumerable<(string File, string Text)> files, IReadOnlyList<SheetKind> kinds, SheetReport report)
        {
            var set = new SheetSet();
            var all = new List<Sheet>();
            uint print = 2166136261u;
            foreach ((string file, string text) in files)
            {
                foreach (char c in file) print = (print ^ c) * 16777619u;
                foreach (char c in text) if (c != '\r') print = (print ^ c) * 16777619u;
                SheetKind kind = KindOf(file, kinds);
                if (kind == null) { report.Error(file, 0, "", "nenhum tipo de ficha mora aqui." + Places(kinds)); continue; }
                SheetNode root = SheetReader.Read(file, text, report);
                if (root == null) continue;
                if (root.Kind == SheetNodeKind.List) foreach (SheetNode n in root.Items) Collect(set, all, kind, n, null, kinds, report);
                else Collect(set, all, kind, root, null, kinds, report);
            }
            set.Fingerprint = print;
            set.Number();
            foreach (SheetKind k in kinds)
                if (k.Ids != null)
                    foreach (string id in k.Ids())
                        if (set.Find(k.Name, id) == null) report.Error(k.Paths[0], 0, id, $"falta a ficha de {k.Name} deste nome do código");
            foreach (Sheet s in all) Inherit(set, s, report);
            foreach (Sheet s in all)
            {
                Required(s.Full, s.Kind.Shape, s, "", report);
                References(set, s.Own, s.Kind.Shape, s, report);
            }
            // As regras de cada tipo contam com fichas bem formadas.
            if (report.Ok) foreach (Sheet s in all) s.Kind.Check?.Invoke(set, s, report);
            return set;
        }

        static bool Contains(IReadOnlyCollection<string> all, string one)
        {
            foreach (string a in all) if (a == one) return true;
            return false;
        }

        static SheetKind KindOf(string file, IReadOnlyList<SheetKind> kinds)
        {
            SheetKind best = null;
            int longest = -1;
            foreach (SheetKind k in kinds)
                foreach (string p in k.Paths)
                    if ((p.EndsWith("/", StringComparison.Ordinal) ? file.StartsWith(p, StringComparison.Ordinal) : file == p) && p.Length > longest) { best = k; longest = p.Length; }
            return best;
        }

        static string Places(IReadOnlyList<SheetKind> kinds)
        {
            var list = new List<string>();
            foreach (SheetKind k in kinds) list.AddRange(k.Paths);
            return list.Count == 0 ? "" : " Lugares: " + string.Join(", ", list) + ".";
        }

        static SheetKind Named(IReadOnlyList<SheetKind> kinds, string name)
        {
            foreach (SheetKind k in kinds) if (k.Name == name) return k;
            throw new InvalidOperationException($"o desenho cita o tipo de ficha {name}, que ninguém registrou");
        }

        // ------------------------------------------------------------------ juntar

        static void Collect(SheetSet set, List<Sheet> all, SheetKind kind, SheetNode node, Sheet owner, IReadOnlyList<SheetKind> kinds, SheetReport report)
        {
            if (node.Kind != SheetNodeKind.Object) { report.Error(node, owner?.Id, $"aqui devia haver uma ficha de {kind.Name} entre chaves, e há {Seen(node)}"); return; }
            SheetNode id = node.Get("id");
            if (id == null || id.Kind != SheetNodeKind.Text) { report.Error(node, owner?.Id, $"falta o id desta ficha de {kind.Name}"); return; }
            string problem = kind.Ids == null ? kind.IdProblem?.Invoke(id.Text)
                : Contains(kind.Ids(), id.Text) ? null : $"o código não tem {kind.Name} \"{id.Text}\".{SheetReport.Suggest(id.Text, kind.Ids())}";
            if (problem != null) { report.Error(id, id.Text, problem); return; }
            var sheet = new Sheet { Kind = kind, Id = id.Text, Own = node, Full = node, Owner = owner };
            Sheet first = set.Find(kind.Name, sheet.Id);
            if (first != null) { report.Error(id, sheet.Id, $"já existe {kind.Name} com este id em {first.File}, linha {first.Line}"); return; }
            set.Add(sheet);
            all.Add(sheet);
            Object(node, kind.Shape, sheet, "", true, (field, items) =>
            {
                SheetKind inside = Named(kinds, field.Kind);
                foreach (SheetNode n in items) Collect(set, all, inside, n, sheet, kinds, report);
            }, report);
        }

        // ------------------------------------------------------------------ campos

        static void Object(SheetNode node, SheetShape shape, Sheet sheet, string path, bool root, Action<SheetField, List<SheetNode>> nested, SheetReport report)
        {
            foreach (KeyValuePair<string, SheetNode> pair in node.Fields)
            {
                string at = path + pair.Key;
                if (root && pair.Key == "id") continue;
                if (root && pair.Key == "base" && sheet.Kind.Inherits)
                {
                    if (pair.Value.Kind != SheetNodeKind.Text) report.Error(pair.Value, sheet.Id, "o campo \"base\" espera o id da ficha de onde copiar");
                    continue;
                }
                if (!root && pair.Key == "tipo" && shape.Find("tipo") == null) continue; // quem escolheu este desenho
                SheetField field = shape.Find(pair.Key);
                if (field == null)
                {
                    var names = new List<string>();
                    foreach (SheetField f in shape.Fields) names.Add(f.Name);
                    if (root && sheet.Kind.Inherits) names.Add("base");
                    report.Error(pair.Value, sheet.Id, $"campo desconhecido \"{at}\" em {shape.Name}.{SheetReport.Suggest(pair.Key, names)}");
                    continue;
                }
                if (field.List)
                {
                    if (pair.Value.Kind != SheetNodeKind.List) { report.Error(pair.Value, sheet.Id, $"\"{at}\" espera uma lista entre colchetes, e há {Seen(pair.Value)}"); continue; }
                    if (field.Type == SheetFieldType.Sheets) { nested?.Invoke(field, pair.Value.Items); continue; }
                    foreach (SheetNode i in pair.Value.Items) Value(i, field, sheet, at, nested, report);
                }
                else Value(pair.Value, field, sheet, at, nested, report);
            }
        }

        static void Value(SheetNode n, SheetField f, Sheet sheet, string at, Action<SheetField, List<SheetNode>> nested, SheetReport report)
        {
            void Wrong(string wanted) => report.Error(n, sheet.Id, $"\"{at}\" espera {wanted}, e há {Seen(n)}");
            switch (f.Type)
            {
                case SheetFieldType.Text:
                case SheetFieldType.Ref:
                    if (n.Kind != SheetNodeKind.Text) Wrong(f.Type == SheetFieldType.Ref ? $"o id de {f.Kind}" : "um texto entre aspas");
                    else if (n.Text.Length == 0) report.Error(n, sheet.Id, $"\"{at}\" está vazio");
                    break;
                case SheetFieldType.Number:
                case SheetFieldType.Whole:
                    if (n.Kind != SheetNodeKind.Number) { Wrong(f.Type == SheetFieldType.Whole ? "um número inteiro" : "um número"); break; }
                    if (f.Type == SheetFieldType.Whole && n.Number != Math.Floor(n.Number)) { Wrong("um número inteiro"); break; }
                    Range(n, f, sheet, at, report);
                    break;
                case SheetFieldType.Bool:
                    if (n.Kind != SheetNodeKind.Bool) Wrong("true ou false");
                    break;
                case SheetFieldType.Choice:
                    if (n.Kind != SheetNodeKind.Text) { Wrong("uma destas opções: " + string.Join(", ", f.Options())); break; }
                    Option(n, n.Text, f.Options(), sheet, at, report);
                    break;
                case SheetFieldType.Object:
                    if (n.Kind != SheetNodeKind.Object) { Wrong("um objeto entre chaves"); break; }
                    Object(n, f.Shape, sheet, at + ".", false, nested, report);
                    break;
                case SheetFieldType.Variant:
                {
                    if (n.Kind != SheetNodeKind.Object) { Wrong("um objeto entre chaves"); break; }
                    var names = new List<string>();
                    foreach (SheetShape v in f.Variants) names.Add(v.Name);
                    SheetNode type = n.Get("tipo");
                    if (type == null || type.Kind != SheetNodeKind.Text) { report.Error(n, sheet.Id, $"falta \"{at}.tipo\". Opções: {string.Join(", ", names)}"); break; }
                    SheetShape shape = SheetView.VariantOf(f, n);
                    if (shape == null) { Option(type, type.Text, names, sheet, at + ".tipo", report); break; }
                    Object(n, shape, sheet, at + ".", false, nested, report);
                    break;
                }
                case SheetFieldType.Map:
                    if (n.Kind != SheetNodeKind.Object) { Wrong("pares entre chaves"); break; }
                    foreach (KeyValuePair<string, SheetNode> p in n.Fields)
                    {
                        if (f.Options != null) Option(p.Value, p.Key, f.Options(), sheet, at, report);
                        if (f.ValueOptions != null)
                        {
                            if (p.Value.Kind != SheetNodeKind.Text) report.Error(p.Value, sheet.Id, $"\"{at}.{p.Key}\" espera uma destas opções: {string.Join(", ", f.ValueOptions())}");
                            else Option(p.Value, p.Value.Text, f.ValueOptions(), sheet, at + "." + p.Key, report);
                        }
                        else if (p.Value.Kind != SheetNodeKind.Number) report.Error(p.Value, sheet.Id, $"\"{at}.{p.Key}\" espera um número, e há {Seen(p.Value)}");
                        else Range(p.Value, f, sheet, at + "." + p.Key, report);
                    }
                    break;
            }
        }

        static void Range(SheetNode n, SheetField f, Sheet sheet, string at, SheetReport report)
        {
            string N(double v) => v.ToString("0.######", CultureInfo.InvariantCulture);
            if (f.AboveMin && n.Number <= f.Min) report.Error(n, sheet.Id, $"\"{at}\" é {N(n.Number)}, e tem de ser maior que {N(f.Min)}");
            else if (n.Number < f.Min) report.Error(n, sheet.Id, $"\"{at}\" é {N(n.Number)}, e o menor valor é {N(f.Min)}");
            else if (n.Number > f.Max) report.Error(n, sheet.Id, $"\"{at}\" é {N(n.Number)}, e o maior valor é {N(f.Max)}");
        }

        static void Option(SheetNode where, string value, IReadOnlyCollection<string> options, Sheet sheet, string at, SheetReport report)
        {
            foreach (string o in options) if (o == value) return;
            string near = SheetReport.Suggest(value, options);
            report.Error(where, sheet.Id, $"\"{at}\" não conhece \"{value}\"." + (near.Length > 0 ? near : options.Count <= 16 ? " Opções: " + string.Join(", ", options) + "." : ""));
        }

        static string Seen(SheetNode n) => n.Kind switch
        {
            SheetNodeKind.Text => $"o texto \"{n.Text}\"",
            SheetNodeKind.Number => $"o número {n}",
            SheetNodeKind.Bool => n.Bool ? "true" : "false",
            SheetNodeKind.List => "uma lista",
            _ => "um objeto",
        };

        // ------------------------------------------------------------------ herança

        static void Inherit(SheetSet set, Sheet s, SheetReport report)
        {
            SheetNode named = s.Kind.Inherits ? s.Own.Get("base") : null;
            if (named == null || named.Kind != SheetNodeKind.Text) return;
            var chain = new List<Sheet> { s };
            for (Sheet at = s; ;)
            {
                SheetNode b = at.Own.Get("base");
                if (b == null || b.Kind != SheetNodeKind.Text) break;
                Sheet up = set.Find(s.Kind.Name, b.Text);
                if (up == null)
                {
                    if (at == s) report.Error(b, s.Id, $"a base \"{b.Text}\" não existe.{SheetReport.Suggest(b.Text, set.Ids(s.Kind.Name))}");
                    break;
                }
                if (chain.Contains(up))
                {
                    chain.Add(up);
                    report.Error(named, s.Id, "a herança anda em círculo: " + string.Join(", depois ", chain.ConvertAll(c => c.Id)));
                    return;
                }
                chain.Add(up);
                at = up;
            }
            if (chain.Count - 1 > MostLevels)
            {
                report.Error(named, s.Id, $"são {chain.Count - 1} níveis de herança ({string.Join(", de ", chain.ConvertAll(c => c.Id))}), e o máximo é {MostLevels}");
                return;
            }
            if (chain.Count > 1) s.Base = chain[1];
            SheetNode full = chain[chain.Count - 1].Own.Clone();
            for (int i = chain.Count - 2; i >= 0; i--)
            {
                foreach (string gone in s.Kind.NotInherited) full.Fields.RemoveAll(f => f.Key == gone);
                Overlay(full, chain[i].Own);
            }
            s.Full = full;
        }

        /// <summary>O que a filha escreveu por cima da base. Objeto junta campo a campo, salvo o que tem
        /// "tipo" (outra forma é outra coisa); lista e valor trocam inteiros.</summary>
        static void Overlay(SheetNode under, SheetNode over)
        {
            under.File = over.File;
            under.Line = over.Line;
            foreach (KeyValuePair<string, SheetNode> f in over.Fields)
            {
                SheetNode old = under.Get(f.Key);
                if (old != null && old.Kind == SheetNodeKind.Object && f.Value.Kind == SheetNodeKind.Object && !f.Value.Has("tipo")) Overlay(old, f.Value);
                else under.Set(f.Key, f.Value.Clone());
            }
        }

        static void Required(SheetNode n, SheetShape shape, Sheet sheet, string path, SheetReport report)
        {
            if (n == null || n.Kind != SheetNodeKind.Object || shape == null) return;
            foreach (SheetField f in shape.Fields)
            {
                SheetNode v = n.Get(f.Name);
                if (v == null)
                {
                    if (f.Required) report.Error(n, sheet.Id, $"falta o campo obrigatório \"{path}{f.Name}\" ({f.Doc})");
                    continue;
                }
                if (f.Type != SheetFieldType.Object && f.Type != SheetFieldType.Variant) continue;
                if (v.Kind == SheetNodeKind.List) foreach (SheetNode i in v.Items) Required(i, f.Type == SheetFieldType.Variant ? SheetView.VariantOf(f, i) : f.Shape, sheet, path + f.Name + ".", report);
                else Required(v, f.Type == SheetFieldType.Variant ? SheetView.VariantOf(f, v) : f.Shape, sheet, path + f.Name + ".", report);
            }
        }

        static void References(SheetSet set, SheetNode n, SheetShape shape, Sheet sheet, SheetReport report)
        {
            if (n == null || n.Kind != SheetNodeKind.Object || shape == null) return;
            void Look(SheetNode at, string kind, string id)
            {
                if (set.Find(kind, id) == null) report.Error(at, sheet.Id, $"não existe {kind} \"{id}\".{SheetReport.Suggest(id, set.Ids(kind))}");
            }
            foreach (SheetField f in shape.Fields)
            {
                SheetNode v = n.Get(f.Name);
                if (v == null) continue;
                List<SheetNode> items = v.Kind == SheetNodeKind.List ? v.Items : new List<SheetNode> { v };
                switch (f.Type)
                {
                    case SheetFieldType.Ref:
                        foreach (SheetNode i in items) if (i.Kind == SheetNodeKind.Text && i.Text.Length > 0) Look(i, f.Kind, i.Text);
                        break;
                    case SheetFieldType.Map:
                        if (f.Kind != null && v.Kind == SheetNodeKind.Object) foreach (KeyValuePair<string, SheetNode> p in v.Fields) Look(p.Value, f.Kind, p.Key);
                        break;
                    case SheetFieldType.Object:
                        foreach (SheetNode i in items) References(set, i, f.Shape, sheet, report);
                        break;
                    case SheetFieldType.Variant:
                        foreach (SheetNode i in items) References(set, i, SheetView.VariantOf(f, i), sheet, report);
                        break;
                }
            }
        }
    }
}
