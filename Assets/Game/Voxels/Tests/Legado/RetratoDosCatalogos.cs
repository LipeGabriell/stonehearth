using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using Hearth.Sheets;
using Hearth.Voxels.Construction;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// BASE-6, F2: o retrato de todos os catálogos. Chama toda função pública do jogo que só pede nomes de
    /// enum (ItemCatalog.Name, PartCatalog.Beauty, Thoughts.Value...) para todos os valores, e escreve o
    /// que cada uma respondeu. As funções são achadas sozinhas: catálogo novo entra no retrato sem uma
    /// linha aqui. Também entram as listas fixas de nomes (ItemCatalog.Foods, a ordem conta) e as receitas.
    /// </summary>
    public static class RetratoDosCatalogos
    {
        /// <summary>Quem não é catálogo (a resposta depende do teclado de cada um) e o combate, que tem a
        /// régua dele (OuroDeCombateTests).</summary>
        static readonly HashSet<string> s_fora = new HashSet<string> { "KeyMap", "GameSpeed", "Combat", "Beasts", "CombatBrains" };

        /// <summary>Função → resposta → nomes que a dão, na ordem do enum.</summary>
        public static SortedDictionary<string, List<(string Nome, string Valor)>> Tirar()
        {
            var tudo = new SortedDictionary<string, List<(string, string)>>(StringComparer.Ordinal);
            foreach (Type t in typeof(ItemCatalog).Assembly.GetTypes())
            {
                if (!t.IsPublic || t.IsEnum || t.ContainsGenericParameters || s_fora.Contains(t.Name)) continue;
                foreach (MethodInfo m in t.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)) Funcao(t, m, tudo);
                foreach (FieldInfo f in t.GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly))
                    if (Lista(f.FieldType)) tudo[t.Name + "." + f.Name] = Itens((Array)f.GetValue(null));
                foreach (PropertyInfo p in t.GetProperties(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly))
                    if (Lista(p.PropertyType) && p.GetIndexParameters().Length == 0) tudo[t.Name + "." + p.Name] = Itens((Array)p.GetValue(null));
            }
            // As contas com a quantidade: 1, 2 e 5 de cada.
            foreach (int n in new[] { 1, 2, 5 })
            {
                var l = new List<(string, string)>();
                foreach (Item i in Enum.GetValues(typeof(Item))) l.Add((i.ToString(), ItemCatalog.CountName(i, n)));
                tudo["ItemCatalog.CountName " + n] = l;
            }
            Receitas(tudo);
            return tudo;
        }

        static bool Lista(Type t) => t.IsArray && t.GetElementType().IsEnum;

        static List<(string, string)> Itens(Array a)
        {
            var l = new List<(string, string)>();
            for (int i = 0; i < a.Length; i++) l.Add((i.ToString("000"), a.GetValue(i).ToString()));
            return l;
        }

        static void Funcao(Type t, MethodInfo m, SortedDictionary<string, List<(string, string)>> tudo)
        {
            if (m.ReturnType == typeof(void) || m.IsGenericMethod || m.IsSpecialName) return;
            ParameterInfo[] ps = m.GetParameters();
            var enums = new List<int>();
            for (int i = 0; i < ps.Length; i++)
            {
                if (ps[i].ParameterType.IsEnum) enums.Add(i);
                else if (!ps[i].IsOut && !ps[i].HasDefaultValue) return;
            }
            if (enums.Count is 0 or > 2 || !Legivel(m.ReturnType, 0)) return;
            Array a = Enum.GetValues(ps[enums[0]].ParameterType), b = enums.Count > 1 ? Enum.GetValues(ps[enums[1]].ParameterType) : new object[] { null };
            var l = new List<(string, string)>();
            foreach (object x in a)
            {
                int primeiro = l.Count;
                foreach (object y in b)
                {
                    var args = new object[ps.Length];
                    for (int i = 0; i < ps.Length; i++) args[i] = ps[i].HasDefaultValue ? Padrao(ps[i]) : null;
                    args[enums[0]] = x;
                    if (y != null) args[enums[1]] = y;
                    var sb = new StringBuilder();
                    try
                    {
                        Texto(sb, m.Invoke(null, args), 0);
                        for (int i = 0; i < ps.Length; i++) if (ps[i].IsOut) { sb.Append(" | "); Texto(sb, args[i], 0); }
                    }
                    catch (TargetInvocationException e) { sb.Clear().Append("erro ").Append(e.InnerException.GetType().Name); }
                    l.Add((y == null ? x.ToString() : x + "+" + y, sb.ToString()));
                }
                // Dois nomes: quem responde o mesmo para todos os segundos fica numa linha só ("Log+*").
                if (enums.Count < 2) continue;
                string um = l[primeiro].Item2;
                if (!l.GetRange(primeiro, l.Count - primeiro).TrueForAll(k => k.Item2 == um)) continue;
                l.RemoveRange(primeiro, l.Count - primeiro);
                l.Add((x + "+*", um));
            }
            string nome = t.Name + "." + m.Name;
            if (tudo.ContainsKey(nome)) nome += " de " + string.Join(" e ", enums.ConvertAll(i => ps[i].ParameterType.Name));
            tudo[nome] = l;
        }

        static object Padrao(ParameterInfo p) => p.DefaultValue ?? (p.ParameterType.IsValueType ? Activator.CreateInstance(p.ParameterType) : null);

        /// <summary>O que se escreve em texto: números, nomes, textos, e listas e estruturas disso.</summary>
        static bool Legivel(Type t, int nivel)
        {
            if (t.IsPrimitive || t.IsEnum || t == typeof(string) || t == typeof(Unity.Entities.Entity)) return true;
            if (nivel > 3 || typeof(Delegate).IsAssignableFrom(t) || t.IsPointer || t.IsByRef) return false;
            if (t.IsArray) return Legivel(t.GetElementType(), nivel + 1);
            if (Nullable.GetUnderlyingType(t) is Type n) return Legivel(n, nivel + 1);
            if (t.IsGenericType) return t.GetGenericTypeDefinition() == typeof(List<>) && Legivel(t.GetGenericArguments()[0], nivel + 1);
            foreach (FieldInfo f in t.GetFields(BindingFlags.Public | BindingFlags.Instance)) if (!Legivel(f.FieldType, nivel + 1)) return false;
            return t.GetFields(BindingFlags.Public | BindingFlags.Instance).Length > 0;
        }

        static void Texto(StringBuilder sb, object v, int nivel)
        {
            switch (v)
            {
                case null: sb.Append("nada"); return;
                case string s: sb.Append(s); return;
                case bool b: sb.Append(b ? "sim" : "nao"); return;
                case Enum e: sb.Append(e); return;
                case float f: sb.Append(N(f)); return;
                case IFormattable p when v.GetType().IsPrimitive: sb.Append(p.ToString(null, CultureInfo.InvariantCulture)); return;
                case IEnumerable many:
                {
                    sb.Append('[');
                    bool um = true;
                    foreach (object o in many) { if (!um) sb.Append(", "); um = false; Texto(sb, o, nivel + 1); }
                    sb.Append(']');
                    return;
                }
            }
            bool primeiro = true;
            sb.Append('(');
            foreach (FieldInfo f in v.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                if (f.FieldType == typeof(Unity.Entities.Entity)) continue;
                if (!primeiro) sb.Append(", ");
                primeiro = false;
                sb.Append(f.Name).Append(' ');
                Texto(sb, f.GetValue(v), nivel + 1);
            }
            sb.Append(')');
        }

        static string N(float v) => v.ToString("0.######", CultureInfo.InvariantCulture);

        /// <summary>As receitas na ordem da lista, com o que as libera dito sempre do mesmo jeito.</summary>
        static void Receitas(SortedDictionary<string, List<(string, string)>> tudo)
        {
            var l = new List<(string, string)>();
            for (int i = 0; i < Hearth.Village.Recipes.All.Length; i++)
            {
                Hearth.Village.RecipeDef r = Hearth.Village.Recipes.All[i];
                var sb = new StringBuilder();
                sb.Append(r.Name).Append(": ").Append(r.Profession).Append(" em ").Append(r.Station).Append(", ").Append(r.N1).Append(' ').Append(r.In1);
                if (r.N2 > 0) sb.Append(" e ").Append(r.N2).Append(' ').Append(r.In2);
                sb.Append(" viram ").Append(r.OutCount).Append(' ').Append(r.Out).Append(" em ").Append(N(r.Seconds)).Append(" s, nivel ").Append(r.MinLevel);
                if (r.Forged) sb.Append(", forjada");
                if (r.Alchemy) sb.Append(", frasco");
                // O que a libera, dito como antes das fichas (o espírito e a bruxa pelo bit deles).
                foreach (Hearth.Village.RecipeLock key in r.Locks)
                {
                    string[] dito = Hearth.Village.RecipeLocks.Text(key).Split(':');
                    sb.Append(", ").Append(dito[0]);
                    if (dito.Length > 1) sb.Append(' ').Append(dito[0] is "espirito" or "bruxa" ? key.Arg.ToString() : dito[1]);
                }
                l.Add((i.ToString("000"), sb.ToString()));
            }
            tudo["Receitas"] = l;
        }

        // ------------------------------------------------------------------ o arquivo

        public static string Escrever(SortedDictionary<string, List<(string Nome, string Valor)>> tudo)
        {
            var sb = new StringBuilder("{");
            bool primeira = true;
            foreach (KeyValuePair<string, List<(string Nome, string Valor)>> f in tudo)
            {
                sb.Append(primeira ? "\n" : ",\n").Append("  ").Append(Aspas(f.Key)).Append(": {");
                primeira = false;
                // Uma linha por resposta, com os nomes que a dão: menos linhas, e a diferença se lê.
                var ordem = new List<string>();
                var quem = new Dictionary<string, StringBuilder>();
                foreach ((string nome, string valor) in f.Value)
                {
                    if (!quem.TryGetValue(valor, out StringBuilder l)) { quem[valor] = l = new StringBuilder(); ordem.Add(valor); }
                    l.Append(l.Length > 0 ? " " : "").Append(nome);
                }
                for (int i = 0; i < ordem.Count; i++) sb.Append(i > 0 ? ",\n    " : "\n    ").Append(Aspas(ordem[i])).Append(": ").Append(Aspas(quem[ordem[i]].ToString()));
                sb.Append("\n  }");
            }
            return sb.Append("\n}\n").ToString();
        }

        static string Aspas(string s) => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n") + "\"";

        /// <summary>O que mudou do retrato guardado para o de agora, uma linha por função. Nome novo (item,
        /// peça, pensamento) e função nova passam: o retrato prova que o que havia não mudou.</summary>
        public static List<string> Comparar(string guardado, SortedDictionary<string, List<(string Nome, string Valor)>> agora)
        {
            var mudou = new List<string>();
            var report = new SheetReport();
            SheetNode antes = SheetReader.Read("catalogos.json", guardado, report);
            if (antes == null) { mudou.Add(report.Text()); return mudou; }
            foreach (KeyValuePair<string, SheetNode> f in antes.Fields)
            {
                if (!agora.TryGetValue(f.Key, out List<(string Nome, string Valor)> l)) { mudou.Add(f.Key + ": a função sumiu"); continue; }
                var hoje = new Dictionary<string, string>();
                foreach ((string nome, string valor) in l) hoje[nome] = valor;
                var linhas = new List<string>();
                foreach (KeyValuePair<string, SheetNode> r in f.Value.Fields)
                    foreach (string nome in r.Value.Text.Split(' '))
                    {
                        if (nome.Length == 0) continue;
                        if (!hoje.TryGetValue(nome, out string valor)) linhas.Add($"{nome} sumiu");
                        else if (valor != r.Key) linhas.Add($"{nome} era \"{r.Key}\" e é \"{valor}\"");
                    }
                if (linhas.Count > 0) mudou.Add($"{f.Key}: {string.Join("; ", linhas.GetRange(0, Math.Min(6, linhas.Count)))}{(linhas.Count > 6 ? $"; e mais {linhas.Count - 6}" : "")}");
            }
            return mudou;
        }
    }
}
