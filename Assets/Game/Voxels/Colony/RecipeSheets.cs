using System;
using System.Collections.Generic;
using Hearth.Sheets;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Entities;

namespace Hearth.Village
{
    /// <summary>O que falta para uma receita aparecer numa vila: a regra (<see cref="RecipeLocks"/>) e o que ela pede.</summary>
    public readonly struct RecipeLock
    {
        public readonly byte Rule;
        public readonly int Arg;
        public RecipeLock(int rule, int arg) { Rule = (byte)rule; Arg = arg; }
    }

    /// <summary>
    /// As regras que uma ficha de receita cita em <c>liberada_por</c>: "tabua:Alembic", "bruxa:Antidote",
    /// "meteoros". A ficha diz o nome; saber se já está liberada é código. Na ordem em que o motivo é dito.
    /// </summary>
    public static class RecipeLocks
    {
        sealed class Rule
        {
            public string Name;
            /// <summary>O que pode vir depois dos dois pontos, e o número de cada um. Vazio: a regra não pede nada.</summary>
            public (string Name, int Arg)[] Args = Array.Empty<(string, int)>();
            public Func<EntityManager, int, bool> Open;
            public Func<int, string> Why;
        }

        static readonly Rule[] s_rules =
        {
            // H4-1: a tábua de uma ruína.
            new Rule
            {
                Name = "tabua", Args = Array.ConvertAll(SheetNames<Knowledge>.AllBut(Knowledge.None), n => (n, (int)SheetNames<Knowledge>.Of(n))),
                Open = (em, a) => DeepKnowledge.Has(em, (Knowledge)a), Why = a => $"pede a {DeepKnowledge.Name((Knowledge)a).ToLowerInvariant()}, de uma ruína",
            },
            // H4-5: o espírito da floresta ensina (o bit em ForestState.Taught).
            new Rule
            {
                Name = "espirito", Args = new[] { (nameof(Item.MoonTea), 1), (nameof(Item.SapBalm), 2) },
                Open = (em, a) => AncientForests.Taught(em, (byte)a), Why = _ => "o espírito da floresta ainda não a ensinou",
            },
            // H4-4: a bruxa do brejo ensina, paga (o bit em SwampState.Taught).
            new Rule
            {
                Name = "bruxa", Args = new[] { (nameof(Item.Antidote), (int)Swamps.AntidoteBit), (nameof(Item.RepellentIncense), Swamps.IncenseBit), (nameof(Item.BladePoison), Swamps.PoisonBit), (nameof(Item.BloodTonic), Swamps.TonicBit) },
                Open = (em, a) => Swamps.Taught(em, (byte)a), Why = _ => "só a bruxa do brejo ensina esta receita",
            },
            // H4-7: depois da primeira chuva de meteoros.
            new Rule { Name = "meteoros", Open = (em, _) => WorldEvents.SkyIronKnown(em), Why = _ => "só depois de uma chuva de meteoros" },
            // A receita de uma origem só.
            new Rule
            {
                Name = "origem", Args = Array.ConvertAll(SheetNames<ColonySetup.Origin>.All, n => (n, (int)SheetNames<ColonySetup.Origin>.Of(n))),
                Open = (em, a) => (int)ColonyOrigin.Of(em) == a, Why = _ => "é uma receita de outra origem",
            },
        };

        /// <summary>Entende "regra" ou "regra:o que ela pede"; com erro, diz qual.</summary>
        public static bool TryRead(string text, out RecipeLock key, out string error)
        {
            key = default;
            int colon = text.IndexOf(':');
            string name = colon < 0 ? text : text.Substring(0, colon), arg = colon < 0 ? "" : text.Substring(colon + 1);
            int rule = Array.FindIndex(s_rules, r => r.Name == name);
            if (rule < 0) { error = $"não conhece \"{name}\". Opções: {string.Join(", ", Names)}"; return false; }
            (string Name, int Arg)[] args = s_rules[rule].Args;
            if (args.Length == 0) { error = arg.Length > 0 ? $"\"{name}\" não pede nada depois dos dois pontos" : null; key = new RecipeLock(rule, 0); return error == null; }
            int at = Array.FindIndex(args, a => a.Name == arg);
            error = at >= 0 ? null : $"\"{name}:\" espera um destes: {string.Join(", ", Array.ConvertAll(args, a => a.Name))}";
            if (at >= 0) key = new RecipeLock(rule, args[at].Arg);
            return at >= 0;
        }

        public static string[] Names => Array.ConvertAll(s_rules, r => r.Args.Length > 0 ? r.Name + ":" : r.Name);

        public static bool Open(EntityManager em, in RecipeLock key) => s_rules[key.Rule].Open(em, key.Arg);

        /// <summary>O motivo que o jogador lê.</summary>
        public static string Why(in RecipeLock key) => s_rules[key.Rule].Why(key.Arg);

        /// <summary>Como a ficha a escreve.</summary>
        public static string Text(in RecipeLock key)
        {
            Rule r = s_rules[key.Rule];
            int arg = key.Arg;
            return r.Args.Length == 0 ? r.Name : r.Name + ":" + Array.Find(r.Args, a => a.Arg == arg).Name;
        }
    }

    /// <summary>
    /// As fichas de receita (BASE-6, I3). O id é a identidade dela (o save o guarda); o número em
    /// <see cref="Recipes.All"/> vale só enquanto o jogo está aberto, e uma recarga não o muda.
    /// </summary>
    public static class RecipeSheets
    {
        public const string Kind = "receita";

        static readonly string[] s_trades = SheetNames<Profession>.AllBut(Profession.Worker), s_items = SheetNames<Item>.All, s_parts = SheetNames<PartKind>.All;

        static readonly SheetShape s_shape = new SheetShape("receita", "Quem faz, onde, com o quê e em quanto tempo.")
            .Text("nome", "O que o jogador lê.", required: true)
            .Whole("ordem", "O lugar nas listas; a primeira que faz um item é a dos pedidos automáticos. Sem ela, vai para o fim.", 100000)
            .Choice("oficio", "O nome do ofício no código.", () => s_trades, required: true)
            .Choice("oficina", "O nome da peça onde se faz, no código.", () => s_parts, required: true)
            .Numbers("usa", "Um ou dois materiais, e quantos de cada.", () => s_items, 1, required: true)
            .Numbers("faz", "O que sai, e quantos por lote.", () => s_items, 1, required: true)
            .Number("segundos", "Quanto demora à mão. A máquina com força é mais rápida.", required: true, aboveMin: true, max: 600)
            .Whole("nivel", "O nível do ofício que ela pede: 0 qualquer, 1 Praticante, 2 Experiente, 3 e 4 os seguintes.", max: 4)
            .Bool("forjada", "Na bigorna, com uma forja perto.")
            .Bool("frasco", "Uma poção: gasta um frasco por dose, e do Experiente em diante sai uma dose a mais.")
            .Texts("liberada_por", "Só aparece quando tudo isto valer: tabua:Alembic (a tábua de uma ruína), espirito:MoonTea, bruxa:Antidote, meteoros, origem:Valley.");

        public static SheetDomain Domain() => new SheetDomain
        {
            Name = "receitas",
            About = "Uma receita nova pede só a ficha aqui (e o item que ela faz, se for novo). Um arquivo por ofício.",
            Kinds = new[] { new SheetKind { Name = Kind, Paths = new[] { "receitas/" }, Shape = s_shape, Check = Check } },
            Build = Build,
        };

        static void Check(SheetSet set, Sheet s, SheetReport report)
        {
            SheetNode uses = s.Full.Get("usa"), makes = s.Full.Get("faz");
            if (uses.Fields.Count is 0 or > 2) report.Error(uses, s.Id, $"\"usa\" tem {uses.Fields.Count} materiais, e uma receita pede um ou dois");
            if (makes.Fields.Count != 1) report.Error(makes, s.Id, $"\"faz\" tem {makes.Fields.Count} itens, e uma receita faz um");
            foreach (SheetNode n in new[] { uses, makes })
                foreach (KeyValuePair<string, SheetNode> p in n.Fields)
                    if (p.Value.Number != Math.Floor(p.Value.Number)) report.Error(p.Value, s.Id, $"\"{p.Key}\" espera um número inteiro, e há {p.Value}");
            foreach (KeyValuePair<string, SheetNode> p in uses.Fields)
                if (!Made(set, p.Key) && set.Find(ItemSheets.Kind, p.Key)?.Full.Has("vem_de") != true)
                    report.Error(p.Value, s.Id, $"nenhuma receita faz {p.Key}, e a ficha dele não diz de onde vem (\"vem_de\")");
            if (s.Full.Get("liberada_por") is SheetNode locks)
                foreach (SheetNode n in locks.Items)
                    if (!RecipeLocks.TryRead(n.Text, out _, out string error)) report.Error(n, s.Id, "\"liberada_por\": " + error);
        }

        static bool Made(SheetSet set, string item)
        {
            foreach (Sheet r in set.All(Kind)) if (r.Full.Get("faz")?.Has(item) == true) return true;
            return false;
        }

        // ------------------------------------------------------------------ em uso

        static RecipeDef[] s_all;

        /// <summary>Todas, na ordem das listas.</summary>
        public static RecipeDef[] All { get { if (s_all == null) SheetLibrary.Need("receita"); return s_all; } }

        /// <summary>Esquece os números desta sessão: a próxima carga numera do zero (só para os testes).</summary>
        public static void Forget() => s_all = null;

        static Action Build(SheetSet set, SheetReport report)
        {
            var sheets = new List<Sheet>(set.All(Kind)); // já em ordem de id
            var place = new Dictionary<Sheet, int>();
            foreach (Sheet s in sheets) place[s] = s.View.Int("ordem");
            sheets.Sort((a, b) => place[a] != place[b] ? place[a].CompareTo(place[b]) : string.CompareOrdinal(a.Id, b.Id));
            var rows = new List<RecipeDef>();
            // Com o jogo aberto, os pedidos citam a receita pelo número: quem já tinha número fica com ele.
            if (s_all != null)
                foreach (RecipeDef old in s_all)
                {
                    Sheet s = set.Find(Kind, old.Id);
                    rows.Add(s != null ? Read(s) : old);
                    if (s != null) sheets.Remove(s);
                    else report.Notes.Add($"A receita {old.Id} não tem mais ficha; ela só some quando o jogo abrir de novo.");
                }
            foreach (Sheet s in sheets) rows.Add(Read(s));
            RecipeDef[] all = rows.ToArray();
            return () => s_all = all;
        }

        static RecipeDef Read(Sheet s)
        {
            SheetView v = s.View;
            List<KeyValuePair<string, SheetNode>> uses = v.Node.Get("usa").Fields, makes = v.Node.Get("faz").Fields;
            var locks = new List<RecipeLock>();
            foreach (string text in v.Strs("liberada_por")) if (RecipeLocks.TryRead(text, out RecipeLock key, out _)) locks.Add(key);
            locks.Sort((a, b) => a.Rule.CompareTo(b.Rule));
            return new RecipeDef
            {
                Id = s.Id, Name = v.Str("nome"), Profession = SheetNames<Profession>.Of(v.Str("oficio")), Station = SheetNames<PartKind>.Of(v.Str("oficina")),
                In1 = SheetNames<Item>.Of(uses[0].Key), N1 = (int)uses[0].Value.Number,
                In2 = uses.Count > 1 ? SheetNames<Item>.Of(uses[1].Key) : default, N2 = uses.Count > 1 ? (int)uses[1].Value.Number : 0,
                Out = SheetNames<Item>.Of(makes[0].Key), OutCount = (int)makes[0].Value.Number,
                Seconds = v.Num("segundos"), MinLevel = v.Int("nivel"), Forged = v.Flag("forjada"), Alchemy = v.Flag("frasco"), Locks = locks.ToArray(),
            };
        }
    }
}
