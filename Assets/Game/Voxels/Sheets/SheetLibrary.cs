using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Hearth.Sheets
{
    /// <summary>
    /// Uma área do jogo que usa fichas (o combate, os pensamentos): os tipos dela, e o
    /// que fazer com as fichas quando entram. <see cref="Build"/> pode recusar (anota o erro e devolve
    /// null); só quando todas as áreas aceitam é que o que devolveram é chamado.
    /// </summary>
    public sealed class SheetDomain
    {
        public string Name;
        public SheetKind[] Kinds;
        public Func<SheetSet, SheetReport, Action> Build;
        /// <summary>O que falta de arte ou de som, para o comando <c>fichas conferir</c> (procura arquivo por arquivo: não roda ao abrir o jogo).</summary>
        public Func<SheetSet, string> Lacks;
        /// <summary>Um texto de abertura para o LEIA-ME da pasta.</summary>
        public string About;
    }

    /// <summary>
    /// As fichas em uso. Carrega uma vez, na primeira vez que alguém pede, da pasta StreamingAssets/Fichas
    /// (arquivos comuns, no editor e ao lado do executável). <see cref="Reload"/> confere tudo antes de
    /// trocar: com erro, ficam as que estavam. Durante a luta, nada aqui é lido.
    /// </summary>
    public static class SheetLibrary
    {
        static readonly List<SheetDomain> s_domains = new List<SheetDomain>();
        static bool s_tried;
        static int s_version;

        /// <summary>As fichas em uso, ou null se nunca entraram.</summary>
        public static SheetSet Current { get; private set; }
        /// <summary>O relatório da última tentativa (com os avisos, se entrou).</summary>
        public static SheetReport LastReport { get; private set; }

        static string s_folder;
        public static string Folder => s_folder ??= Path.Combine(UnityEngine.Application.streamingAssetsPath, "Fichas");

        public static IReadOnlyList<SheetDomain> Domains
        {
            get
            {
                if (s_domains.Count == 0) SheetDomains.Register(s_domains);
                return s_domains;
            }
        }

        public static List<SheetKind> Kinds
        {
            get
            {
                var list = new List<SheetKind>();
                foreach (SheetDomain d in Domains) list.AddRange(d.Kinds);
                return list;
            }
        }

        /// <summary>Carrega se ainda não tentou. Falso, com o relatório em <see cref="LastReport"/>, se as fichas têm erro.</summary>
        public static bool EnsureLoaded()
        {
            if (!s_tried) Reload(out _);
            return Current != null;
        }

        /// <summary>Para quem não tem o que fazer sem as fichas (o nome de um item, o preço): carrega, ou para com o relatório.</summary>
        public static void Need(string what)
        {
            if (!EnsureLoaded()) throw new InvalidOperationException($"As fichas de {what} não carregaram:\n{LastReport?.Text(10)}");
        }

        /// <summary>Lê, confere e troca. Com erro, as fichas em uso continuam.</summary>
        public static bool Reload(out SheetReport report) => Use(ReadFolder(Folder), out report);

        /// <summary>O mesmo, com os arquivos dados (os testes, ou uma pasta de fora).</summary>
        public static bool Use(IEnumerable<(string File, string Text)> files, out SheetReport report)
        {
            s_tried = true;
            report = LastReport = new SheetReport();
            SheetSet set = SheetCheck.Run(files, Kinds, report);
            var commits = new List<Action>();
            if (report.Ok)
                foreach (SheetDomain d in Domains)
                {
                    Action commit = d.Build?.Invoke(set, report);
                    if (commit != null) commits.Add(commit);
                }
            if (!report.Ok) return false;
            set.Version = ++s_version;
            Current = set;
            foreach (Action c in commits) c();
            return true;
        }

        /// <summary>Só confere (o comando e o teste): nada entra em uso.</summary>
        public static SheetReport Check(IEnumerable<(string File, string Text)> files, out SheetSet set)
        {
            var report = new SheetReport();
            set = SheetCheck.Run(files, Kinds, report);
            return report;
        }

        /// <summary>Os .json da pasta, com o caminho a partir dela, em ordem alfabética.</summary>
        public static List<(string File, string Text)> ReadFolder(string folder)
        {
            var list = new List<(string, string)>();
            if (!Directory.Exists(folder)) return list;
            foreach (string path in Directory.GetFiles(folder, "*.json", SearchOption.AllDirectories))
                list.Add((path.Substring(folder.Length).TrimStart('/', '\\').Replace('\\', '/'), File.ReadAllText(path, Encoding.UTF8)));
            list.Sort((a, b) => string.CompareOrdinal(a.Item1, b.Item1));
            return list;
        }
    }

    /// <summary>
    /// O LEIA-ME das fichas, escrito a partir dos desenhos: cada tipo, onde mora, cada campo com o
    /// padrão e o que faz. Nunca se edita à mão; o teste FichasTests confere que está em dia.
    /// </summary>
    public static class SheetReadme
    {
        public static string Write(SheetDomain d)
        {
            var sb = new StringBuilder();
            sb.Append("# Fichas: ").Append(d.Name).Append("\n\nEste arquivo é gerado a partir dos desenhos das fichas. Não edite: mude o desenho e rode o teste `FichasTests`.\n\n").Append(d.About).Append('\n');
            sb.Append("\nVale para toda ficha: JSON sem comentário, campo que não está aqui é erro, distâncias em blocos e tempos em segundos na tela com o jogo em 1x (a pausa e a velocidade valem sozinhas). ")
              .Append("O id não muda depois de publicado. No console da bancada (F10), `fichas conferir` mostra os erros e `fichas recarregar` põe as mudanças no jogo aberto.\n");
            var written = new HashSet<SheetShape>();
            foreach (SheetKind k in d.Kinds)
            {
                sb.Append("\n## ").Append(char.ToUpperInvariant(k.Name[0])).Append(k.Name.Substring(1)).Append("\n\n").Append(k.Shape.Doc).Append('\n');
                sb.Append(k.Paths.Length > 0 ? "\nOnde: `" + string.Join("`, `", k.Paths) + "`. Um arquivo pode ter uma ficha ou uma lista delas.\n" : "\nEscrito dentro de outra ficha.\n");
                if (k.Ids != null) sb.Append("\nO `id` é o nome no código, e todo nome do código tem de ter a sua ficha.\n");
                if (k.Inherits) sb.Append("\nAceita `\"base\": \"outra-ficha\"`: copia tudo dela").Append(k.NotInherited.Length > 0 ? " (menos " + string.Join(", ", k.NotInherited) + ")" : "")
                    .Append(" e troca só o que estiver escrito, em até ").Append(SheetCheck.MostLevels).Append(" níveis.\n");
                Table(sb, k.Shape, written);
            }
            return sb.ToString();
        }

        static void Table(StringBuilder sb, SheetShape shape, HashSet<SheetShape> written)
        {
            if (!written.Add(shape)) return;
            if (shape.Fields.Count == 0) return;
            sb.Append("\n| Campo | Valor | Padrão | O que faz |\n| --- | --- | --- | --- |\n");
            var next = new List<(string, SheetShape)>();
            foreach (SheetField f in shape.Fields)
            {
                sb.Append("| `").Append(f.Name).Append("` | ").Append(What(f)).Append(" | ").Append(f.Required ? "obrigatório" : f.DefaultText.Length > 0 ? "`" + f.DefaultText + "`" : "").Append(" | ").Append(f.Doc).Append(" |\n");
                if (f.Shape != null) next.Add((f.Name, f.Shape));
                if (f.Variants != null) foreach (SheetShape v in f.Variants) next.Add(($"{f.Name}: `{v.Name}`", v));
            }
            foreach ((string name, SheetShape s) in next)
            {
                if (written.Contains(s)) continue;
                sb.Append("\n### ").Append(name).Append("\n\n").Append(s.Doc).Append('\n');
                Table(sb, s, written);
            }
        }

        static string What(SheetField f)
        {
            string one = f.Type switch
            {
                SheetFieldType.Text => "texto",
                SheetFieldType.Number => "número",
                SheetFieldType.Whole => "número inteiro",
                SheetFieldType.Bool => "`true` ou `false`",
                SheetFieldType.Choice => Options(f.Options()),
                SheetFieldType.Ref => "id de " + f.Kind,
                SheetFieldType.Object => "objeto",
                SheetFieldType.Variant => "objeto com `tipo`",
                SheetFieldType.Sheets => "fichas de " + f.Kind,
                _ => (f.Kind != null ? "id de " + f.Kind : Options(f.Options())) + ", cada um com " + (f.ValueOptions != null ? Options(f.ValueOptions()) : "um número"),
            };
            return f.List && f.Type != SheetFieldType.Sheets ? "lista de " + one : one;
        }

        static string Options(IReadOnlyCollection<string> o) => o.Count > 16 ? "um nome do jogo" : "`" + string.Join("`, `", o) + "`";
    }
}
