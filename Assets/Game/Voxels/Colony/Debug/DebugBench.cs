using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Marca na colônia: a bancada de depuração mexeu neste mundo ("mundo de testes"). Vai no save.</summary>
    public struct BenchWorld : IComponentData { }

    /// <summary>O que um comando devolveu: deu certo, o texto para mostrar, e a exceção se uma escapou.</summary>
    public readonly struct BenchResult
    {
        public readonly bool Ok;
        public readonly string Text;
        public readonly Exception Error;
        public BenchResult(bool ok, string text, Exception error = null) { Ok = ok; Text = text; Error = error; }
        public override string ToString() => (Ok ? "" : "ERRO: ") + Text;
    }

    /// <summary>Um comando recusado (parâmetro ruim, nada no lugar): vira texto, não exceção.</summary>
    public sealed class BenchError : Exception
    {
        public BenchError(string message) : base(message) { }
    }

    /// <summary>Um comando da bancada: nome (uma ou duas palavras), família, uso, uma linha de ajuda.</summary>
    public sealed class BenchCommand
    {
        public string Name, Family, Usage, Help;
        /// <summary>Os parâmetros com nome, para o autocompletar.</summary>
        public string[] Params;
        /// <summary>Muda o mundo (marca como mundo de testes). Os de leitura não marcam.</summary>
        public bool Changes = true;
        public Func<BenchCall, string> Run;
    }

    /// <summary>
    /// A bancada de depuração: comandos nomeados que montam situações usando as APIs do jogo que já
    /// existem (não mudam regra nenhuma). Ficam atrás de <see cref="Enabled"/>, desligada por padrão;
    /// liga com <c>-bancada</c> na linha de comando, pela opção nas configurações ou pelos testes.
    /// Com a chave desligada, <see cref="Run"/> não executa nada. Nada aqui roda por quadro.
    /// Manual: Tools/cenas/LEIA-ME.md.
    /// </summary>
    public static class DebugBench
    {
        /// <summary>A chave. Desligada, nenhum comando executa e o console não abre.</summary>
        public static bool Enabled;

        /// <summary>Liga a chave se o jogo foi aberto com <c>-bancada</c>.</summary>
        public static bool ReadCommandLine()
        {
            foreach (string a in Environment.GetCommandLineArgs())
                if (string.Equals(a, "-bancada", StringComparison.OrdinalIgnoreCase)) { Enabled = true; return true; }
            return false;
        }

        // --------------------------------------------------------------- ganchos do cliente
        // Postos pelo cliente (câmera, clima na tela); sem cliente (testes EditMode), ficam nulos
        // e os comandos que dependem deles dizem isso.

        /// <summary>As cenas prendem a câmera na altura do lugar pedido; no console, ela segue o chão como sempre.</summary>
        public static bool HoldCameraHeight;
        /// <summary>Câmera: foco, giro, inclinação, distância (NaN = manter).</summary>
        public static Action<float3, float, float, float> CameraHook;
        /// <summary>Seguir um ponto que anda (null: parar de seguir).</summary>
        public static Action<Func<float3?>> FollowHook;
        /// <summary>Onde a câmera olha agora (o "aqui" do roteiro).</summary>
        public static Func<float3?> CameraFocusHook;
        /// <summary>Depois de mudar o clima ou a hora: o céu e o vento sem transição.</summary>
        public static Action AfterSkyHook;
        /// <summary>Ver tudo: orcs e predadores desenhados fora da vista dos aldeões (só a tela).</summary>
        public static Action<bool> SeeAllHook;
        /// <summary>O aldeão escolhido na tela (para quem=sel).</summary>
        public static Func<Entity> SelectedHook;
        /// <summary>O último lugar que um comando criou ou mexeu (o lugar "ultimo"): orcs, posto, peça, trecho...</summary>
        public static int3? LastSpot;
        /// <summary>Pasta onde despejar/arquivos saem (o corredor de cenas põe a dele).</summary>
        public static string OutputDir;

        // --------------------------------------------------------------- registro

        static readonly Dictionary<string, BenchCommand> s_commands = new Dictionary<string, BenchCommand>();
        static bool s_registered;

        public static IEnumerable<BenchCommand> Commands { get { EnsureRegistered(); return s_commands.Values; } }

        public static void Register(BenchCommand c) => s_commands[Normalize(c.Name)] = c;

        public static void Register(string family, string name, string usage, string help, Func<BenchCall, string> run, bool changes = true)
        {
            var ps = new List<string>();
            foreach (string t in (usage ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string p = t.Trim('[', ']');
                int eq = p.IndexOf('=');
                if (eq > 0) ps.Add(p.Substring(0, eq + 1));
            }
            Register(new BenchCommand { Family = family, Name = name, Usage = usage, Help = help, Run = run, Changes = changes, Params = ps.ToArray() });
        }

        static void EnsureRegistered()
        {
            if (s_registered) return;
            s_registered = true;
            BenchTime.Register();
            BenchVillage.Register();
            BenchCreatures.Register();
            Hearth.Fighting.CombatBench.Register();
            BenchWorldCommands.Register();
            BenchSystems.Register();
            BenchRead.Register();
            Register("ajuda", "ajuda", "[comando]", "Lista os comandos, ou a ajuda de um.", c => HelpText(c.Positional(0, "")), changes: false);
        }

        public static BenchCommand Find(string name)
        {
            EnsureRegistered();
            return s_commands.TryGetValue(Normalize(name), out BenchCommand c) ? c : null;
        }

        /// <summary>Nomes de comandos que começam com o que foi digitado (e, depois do nome, os parâmetros).</summary>
        public static List<string> Complete(string typed)
        {
            EnsureRegistered();
            var found = new List<string>();
            string t = Normalize(typed ?? "");
            foreach (BenchCommand c in s_commands.Values)
            {
                string n = Normalize(c.Name);
                if (n.StartsWith(t, StringComparison.Ordinal)) found.Add(c.Name);
                else if (t.StartsWith(n + " ", StringComparison.Ordinal))
                {
                    string rest = typed.Substring(Math.Min(typed.Length, c.Name.Length)).TrimStart();
                    int space = rest.LastIndexOf(' ');
                    string last = space >= 0 ? rest.Substring(space + 1) : rest;
                    string head = typed.Substring(0, typed.Length - last.Length);
                    foreach (string p in c.Params)
                        if (p.StartsWith(Normalize(last), StringComparison.Ordinal) && !rest.Contains(p)) found.Add(head + p);
                }
            }
            found.Sort(StringComparer.Ordinal);
            return found;
        }

        static string HelpText(string about)
        {
            var sb = new StringBuilder();
            if (!string.IsNullOrEmpty(about))
            {
                BenchCommand c = Find(about);
                if (c == null) return $"Não há comando \"{about}\".";
                return $"{c.Name} {c.Usage}\n  {c.Help}";
            }
            var families = new SortedDictionary<string, List<BenchCommand>>(StringComparer.Ordinal);
            foreach (BenchCommand c in s_commands.Values)
            {
                if (!families.TryGetValue(c.Family, out var list)) families[c.Family] = list = new List<BenchCommand>();
                list.Add(c);
            }
            foreach (var pair in families)
            {
                pair.Value.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
                sb.Append('[').Append(pair.Key).Append("] ");
                for (int i = 0; i < pair.Value.Count; i++) sb.Append(i > 0 ? ", " : "").Append(pair.Value[i].Name);
                sb.Append('\n');
            }
            sb.Append("ajuda <comando> para os parâmetros.");
            return sb.ToString();
        }

        // --------------------------------------------------------------- execução

        /// <summary>Roda uma linha ("criar lobo n=3 em=aqui"). <paramref name="here"/> é o "aqui"
        /// (o ponto sob o cursor, ou onde a câmera olha). Com a chave desligada, não faz nada.</summary>
        public static BenchResult Run(EntityManager em, string line, float3? here = null)
        {
            if (!Enabled) return new BenchResult(false, "A bancada está desligada.");
            EnsureRegistered();
            line = (line ?? "").Trim();
            if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal)) return new BenchResult(true, "");
            List<string> tokens = Tokenize(line);
            BenchCommand cmd = null;
            int used = 0;
            if (tokens.Count >= 2 && s_commands.TryGetValue(Normalize(tokens[0] + " " + tokens[1]), out cmd)) used = 2;
            else if (s_commands.TryGetValue(Normalize(tokens[0]), out cmd)) used = 1;
            if (cmd == null) return new BenchResult(false, $"Comando desconhecido: \"{tokens[0]}\". Digite ajuda.");
            var call = new BenchCall(em, tokens.GetRange(used, tokens.Count - used), here ?? CameraFocusHook?.Invoke());
            try
            {
                string text = cmd.Run(call);
                if (cmd.Changes) Mark(em);
                return new BenchResult(true, text ?? "ok");
            }
            catch (BenchError e) { return new BenchResult(false, e.Message); }
            catch (FormatException) { return new BenchResult(false, $"{cmd.Name} {cmd.Usage}: um número não foi entendido."); }
            catch (Exception e) { return new BenchResult(false, $"{cmd.Name}: {e.GetType().Name}: {e.Message}", e); }
        }

        /// <summary>Marca o mundo como de testes (uma vez; vai no save e aparece na tela de mundos).</summary>
        public static void Mark(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            if (!em.HasComponent<BenchWorld>(colony)) em.AddComponent<BenchWorld>(colony);
        }

        public static bool Marked(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            return em.HasComponent<BenchWorld>(colony);
        }

        static List<string> Tokenize(string line)
        {
            var list = new List<string>();
            var sb = new StringBuilder();
            bool quoted = false;
            foreach (char ch in line)
            {
                if (ch == '"') { quoted = !quoted; continue; }
                if (char.IsWhiteSpace(ch) && !quoted)
                {
                    if (sb.Length > 0) { list.Add(sb.ToString()); sb.Clear(); }
                    continue;
                }
                sb.Append(ch);
            }
            if (sb.Length > 0) list.Add(sb.ToString());
            return list;
        }

        /// <summary>Minúsculas e sem acentos ("Platôs" → "platos"): nomes digitados batem com os do jogo.</summary>
        public static string Normalize(string s)
        {
            string d = (s ?? "").Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(d.Length);
            foreach (char ch in d)
                if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark) sb.Append(ch == '_' ? '-' : ch);
            return sb.ToString();
        }

        /// <summary>Escreve um arquivo na pasta de saída (ou na temporária).</summary>
        public static string WriteOut(string file, string text)
        {
            string dir = !string.IsNullOrEmpty(OutputDir) ? OutputDir : Environment.GetEnvironmentVariable("HEARTH_CAPTURE_DIR");
            if (string.IsNullOrEmpty(dir)) dir = Path.GetTempPath();
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, Path.GetFileName(file));
            File.WriteAllText(path, text, new UTF8Encoding(false));
            return path;
        }

        // --------------------------------------------------------------- condições de espera (roteiros)

        /// <summary>Uma condição para "esperar ate=…": combate, orcs, sem-orcs, noite, dia, evento,
        /// evento-depois, dragao-voando, nevasca, seca, chuva, caido, cacada-persegue, cacada-come, sem-cacada, fera-e-orc. Desconhecida: lança BenchError.</summary>
        public static bool Condition(EntityManager em, string name)
        {
            string n = Normalize(name);
            Entity colony = Colony.Ensure(em);
            WorldTime time = em.GetComponentData<WorldTime>(colony);
            switch (n)
            {
                case "combate": return Count<Raider>(em) > 0 && (Defense.RaidersAround(em) || Count<KnockedOut>(em) > 0 || AnyRaiderNear(em, 50f));
                case "assalto": return CampAssaults.Has(em, out _, out CampAssault assault) && assault.Phase == AssaultPhase.Fighting;
                case "sem-rampa": return Count<CartBarrier>(em) > 0;
                case "caminho-aberto": return Count<CartBarrier>(em) == 0;
                case "encontro": return Count<TravelMeeting>(em) > 0;
                case "orcs": return Count<Raider>(em) > 0;
                case "fim-da-luta": return em.World.GetExistingSystemManaged<VillagerSystem>()?.Tally is { Seconds: > 1f, Quiet: > 1.5f };
                case "sem-orcs": return Count<Raider>(em) == 0 || !AnyRaiderNear(em, 80f);
                case "caido": return Count<KnockedOut>(em) > 0;
                case "cacada-persegue": return Hunting(em, HuntPhase.Chase);
                case "cacada-come": return Hunting(em, HuntPhase.Eat);
                case "sem-cacada": return (em.World.GetExistingSystemManaged<WildFaunaSystem>()?.HuntCount ?? 0) == 0;
                case "fera-e-orc":
                    {
                        WildFaunaSystem fauna = em.World.GetExistingSystemManaged<WildFaunaSystem>();
                        if (fauna == null) return false;
                        foreach (Entity r in BenchCall.All<Raider>(em)) if (fauna.HoldsRaider(r, out _, out _)) return true;
                        return false;
                    }
                case "acampamento": return OrcCamps.Has(em, out _, out OrcCamp camp) && camp.Built;
                case "meteoros":
                    {
                        DynamicBuffer<MeteorCrater> craters = Meteors.Craters(em);
                        for (int i = 0; i < craters.Length; i++) if (craters[i].Fallen) return true;
                        return false;
                    }
                case "noite": return time.IsNight;
                case "dia": return !time.IsNight;
                case "evento": return WorldEvents.Of(em).Phase == WorldEventPhase.Event;
                case "evento-depois": return WorldEvents.Of(em).Phase is WorldEventPhase.After or WorldEventPhase.Idle;
                case "dragao-voando": return Dragon.State(em).InAir || WanderingDragon.Of(em).InAir;
                case "nevasca": return WeatherSystem.Of(em).Kind == WeatherKind.Blizzard;
                case "seca": return WeatherRules.InDrought(em);
                case "chuva": return WeatherSystem.Of(em).Kind is WeatherKind.Rain or WeatherKind.Storm;
                default: throw new BenchError($"Condição desconhecida: {name}");
            }
        }

        static bool Hunting(EntityManager em, HuntPhase phase) => em.World.GetExistingSystemManaged<WildFaunaSystem>()?.AnyHuntIn(phase) == true;

        public static int Count<T>(EntityManager em) where T : unmanaged, IComponentData
        {
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<T>());
            return q.CalculateEntityCount();
        }

        static bool AnyRaiderNear(EntityManager em, float reach)
        {
            Entity colony = Colony.Ensure(em);
            if (!em.HasComponent<ColonyBanner>(colony)) return false;
            float3 banner = em.GetComponentData<ColonyBanner>(colony).Cell;
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Raider>());
            using var all = q.ToComponentDataArray<Raider>(Unity.Collections.Allocator.Temp);
            foreach (Raider r in all) if (math.distance(r.Position.xz, banner.xz) <= reach) return true;
            return false;
        }
    }
}
