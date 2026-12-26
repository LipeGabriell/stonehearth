using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Hearth.Village;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// O diário de uma cena fixa: quem se feriu, quando e quanto, quem caiu, quem morreu, os especiais
    /// (começo, lugar, fim), o que ficou no chão e a vida no fim. Só olha: nada aqui muda a cena.
    /// Uma ferida que vem de um golpe só dura um passo; dano contínuo vira um trecho (do passo tal ao
    /// passo tal, tanto perdido), que se fecha quando a perda por passo muda de tamanho.
    /// </summary>
    public sealed class OuroDeCombate
    {
        [Serializable] public class Evento
        {
            /// <summary>Do passo tal ao passo tal.</summary>
            public int de, ate;
            public string quem, que;
            public float quanto;
        }
        [Serializable] public class Vida { public string quem; public float vida; }
        [Serializable] public class Folha
        {
            public string cena, cobre;
            public float passosPorSegundo;
            public int passos;
            public List<Evento> eventos = new List<Evento>();
            public List<Vida> vidas = new List<Vida>();
        }

        sealed class Ator
        {
            public string Nome;
            /// <summary>A vida em parte da máxima (NaN: não existe mais).</summary>
            public Func<float> Vida;
            public Func<bool> Caido;
            public float Antes = float.NaN, Perda;
            public bool Caiu;
            public Evento Trecho;
        }

        sealed class Estado
        {
            public string Nome;
            public Func<string> Ler;
            public string Antes;
            public Evento Aberto;
        }

        public readonly Folha Papel;
        readonly List<Ator> _atores = new List<Ator>();
        readonly List<Estado> _estados = new List<Estado>();
        int _passo;

        public OuroDeCombate(string cena, string cobre, float dt)
        {
            Papel = new Folha { cena = cena, cobre = cobre, passosPorSegundo = 1f / dt };
        }

        public void Acompanhar(string nome, Func<float> vida, Func<bool> caido = null) =>
            _atores.Add(new Ator { Nome = nome, Vida = vida, Caido = caido, Antes = vida() });

        /// <summary>Um texto que muda (o especial em preparação, o que está no chão): cada valor vira um evento, do começo ao fim.</summary>
        public void Observar(string nome, Func<string> ler) => _estados.Add(new Estado { Nome = nome, Ler = ler, Antes = "" });

        public void Gente(EntityManager em, string nome, Entity v) => Acompanhar(nome,
            () => em.Exists(v) ? em.GetComponentData<VillagerNeeds>(v).Health : float.NaN, () => em.Exists(v) && em.HasComponent<KnockedOut>(v));

        /// <summary>Tudo o que está no chão, somado por item: é por aqui que se vê o saque cair.</summary>
        public void Chao(EntityManager em) => Observar("chão", () =>
        {
            var soma = new SortedDictionary<string, int>(StringComparer.Ordinal);
            using var q = em.CreateEntityQuery(typeof(GroundItem));
            using var all = q.ToComponentDataArray<GroundItem>(Allocator.Temp);
            foreach (GroundItem g in all) { soma.TryGetValue(g.Item.ToString(), out int n); soma[g.Item.ToString()] = n + g.Count; }
            var sb = new StringBuilder();
            foreach (var pair in soma) sb.Append(sb.Length > 0 ? ", " : "").Append(pair.Value).Append(' ').Append(pair.Key);
            return sb.ToString();
        });

        /// <summary>Depois de cada passo.</summary>
        public void Olhar()
        {
            _passo++;
            foreach (Ator a in _atores)
            {
                float agora = a.Vida();
                if (float.IsNaN(agora))
                {
                    if (!float.IsNaN(a.Antes)) { a.Trecho = null; Anotar(a.Nome, "morreu", 0f); }
                    a.Antes = agora;
                    continue;
                }
                float perda = float.IsNaN(a.Antes) ? 0f : a.Antes - agora;
                if (math.abs(perda) <= 1e-7f) { a.Trecho = null; a.Perda = 0f; }
                else
                {
                    bool mesmo = a.Trecho != null && math.sign(perda) == math.sign(a.Perda)
                        && math.abs(perda) < math.abs(a.Perda) * 1.3f && math.abs(perda) > math.abs(a.Perda) / 1.3f;
                    if (!mesmo) a.Trecho = Anotar(a.Nome, perda > 0f ? "ferido" : "sarou", 0f);
                    a.Trecho.ate = _passo;
                    a.Trecho.quanto += math.abs(perda);
                    a.Perda = perda;
                }
                a.Antes = agora;
                bool caido = a.Caido != null && a.Caido();
                if (caido && !a.Caiu) Anotar(a.Nome, "caiu", 0f);
                a.Caiu = caido;
            }
            foreach (Estado s in _estados)
            {
                string agora = s.Ler() ?? "";
                if (agora == s.Antes) { if (s.Aberto != null) s.Aberto.ate = _passo; continue; }
                s.Antes = agora;
                s.Aberto = agora.Length > 0 ? Anotar(s.Nome, agora, 0f) : null;
            }
        }

        Evento Anotar(string quem, string que, float quanto)
        {
            var e = new Evento { de = _passo, ate = _passo, quem = quem, que = que, quanto = quanto };
            Papel.eventos.Add(e);
            return e;
        }

        public Folha Fechar()
        {
            Papel.passos = _passo;
            foreach (Ator a in _atores) { float v = a.Vida(); Papel.vidas.Add(new Vida { quem = a.Nome, vida = float.IsNaN(v) ? -1f : v }); }
            return Papel;
        }

        // ------------------------------------------------------------------ comparar

        /// <summary>
        /// Mesmos eventos, na mesma ordem, com até <paramref name="passos"/> de diferença no tempo, e a
        /// vida (de cada ferida e a final) a até <paramref name="vida"/>. Devolve a primeira diferença, ou null.
        /// </summary>
        public static string Comparar(Folha ouro, Folha agora, int passos = 1, float vida = 0.005f)
        {
            int n = math.min(ouro.eventos.Count, agora.eventos.Count);
            for (int i = 0; i < n; i++)
            {
                Evento a = ouro.eventos[i], b = agora.eventos[i];
                if (a.quem != b.quem || a.que != b.que || math.abs(a.de - b.de) > passos || math.abs(a.ate - b.ate) > passos || math.abs(a.quanto - b.quanto) > vida)
                    return $"{ouro.cena}, evento {i}: no ouro {Texto(a)}; agora {Texto(b)}";
            }
            if (ouro.eventos.Count != agora.eventos.Count)
                return $"{ouro.cena}: {ouro.eventos.Count} eventos no ouro, {agora.eventos.Count} agora; o primeiro a mais: {Texto(ouro.eventos.Count > n ? ouro.eventos[n] : agora.eventos[n])}";
            for (int i = 0; i < ouro.vidas.Count && i < agora.vidas.Count; i++)
                if (ouro.vidas[i].quem != agora.vidas[i].quem || math.abs(ouro.vidas[i].vida - agora.vidas[i].vida) > vida)
                    return $"{ouro.cena}, vida final de {ouro.vidas[i].quem}: {ouro.vidas[i].vida:0.0000} no ouro, {agora.vidas[i].vida:0.0000} agora";
            return ouro.vidas.Count != agora.vidas.Count ? $"{ouro.cena}: outra gente na cena" : null;
        }

        static string Texto(Evento e) => $"\"{e.quem} {e.que}\" do passo {e.de} ao {e.ate} ({e.quanto:0.0000})";

        // ------------------------------------------------------------------ arquivo

        public static string Pasta => Path.Combine(UnityEngine.Application.dataPath, "Game/Voxels/Tests/Ouro");

        /// <summary>Um evento por linha, para o git mostrar o que mudou.</summary>
        public static string Escrever(Folha f)
        {
            var c = System.Globalization.CultureInfo.InvariantCulture;
            string S(string s) => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
            var sb = new StringBuilder();
            sb.Append("{\n  \"cena\": ").Append(S(f.cena)).Append(",\n  \"cobre\": ").Append(S(f.cobre));
            sb.Append(",\n  \"passosPorSegundo\": ").Append(f.passosPorSegundo.ToString("R", c)).Append(",\n  \"passos\": ").Append(f.passos).Append(",\n  \"eventos\": [");
            for (int i = 0; i < f.eventos.Count; i++)
            {
                Evento e = f.eventos[i];
                sb.Append(i > 0 ? ",\n" : "\n").Append("    { \"de\": ").Append(e.de).Append(", \"ate\": ").Append(e.ate).Append(", \"quem\": ").Append(S(e.quem))
                    .Append(", \"que\": ").Append(S(e.que)).Append(", \"quanto\": ").Append(e.quanto.ToString("0.######", c)).Append(" }");
            }
            sb.Append("\n  ],\n  \"vidas\": [");
            for (int i = 0; i < f.vidas.Count; i++)
                sb.Append(i > 0 ? ",\n" : "\n").Append("    { \"quem\": ").Append(S(f.vidas[i].quem)).Append(", \"vida\": ").Append(f.vidas[i].vida.ToString("0.######", c)).Append(" }");
            sb.Append("\n  ]\n}\n");
            return sb.ToString();
        }

        public static Folha Ler(string cena)
        {
            string path = Path.Combine(Pasta, cena + ".json");
            return File.Exists(path) ? UnityEngine.JsonUtility.FromJson<Folha>(File.ReadAllText(path)) : null;
        }
    }
}
