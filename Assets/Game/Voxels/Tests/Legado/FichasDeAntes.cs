using System.Collections.Generic;
using Hearth.Fighting;
using Hearth.Sheets;
using NUnit.Framework;
using Unity.Mathematics;
using L = Hearth.Voxels.Tests.LegacyCombat;
using Person = Hearth.Voxels.Tests.LegacyCombat.Person;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// Os lutadores de hoje escritos como ficha, com o bloco "herdado" que repete cada esquisitice da
    /// tabela 2.4. Existem só no teste: nenhum lutador do jogo migra antes da fase dele. Quando migrar, o
    /// bloco sai daqui para a ficha.
    /// </summary>
    static class FichasDeAntes
    {
        const string Texto = @"[
{ 'id': 'orc', 'nome': 'Orc', 'lado': 'orcs', 'vida': 24, 'ataque': 2, 'defesa': 1, 'golpes': ['orc.golpe'], 'herdado': { 'ignora_defender_se': true, 'defesa_do_civil': 1 },
  'definicoes': [ { 'id': 'orc.golpe', 'nome': 'Golpe', 'continuo': true, 'forma': { 'tipo': 'corpo-a-corpo' }, 'efeitos': [ { 'tipo': 'dano' } ] } ] },
{ 'id': 'chefe', 'base': 'orc', 'nome': 'Chefe', 'vida': 60, 'ataque': 3, 'defesa': 2, 'herdado': { 'ignora_defender_se': true, 'defesa_do_civil': 1 } },
{ 'id': 'sequestrador', 'base': 'orc', 'nome': 'Sequestrador', 'vida': 30, 'ataque': 1.5, 'defesa': 1.5, 'herdado': { 'ignora_defender_se': true, 'defesa_do_civil': 1 } },
{ 'id': 'soldado', 'base': 'orc', 'nome': 'Soldado', 'lado': 'inimigos', 'ataque': 3, 'defesa': 1.5,
  'herdado': { 'ignora_defender_se': true, 'defesa_do_civil': 1, 'ataque_contra_civil': 2, 'conta_como_orc': true, 'ataque_contra_animais': 2, 'defesa_contra_animais': 1 } },
{ 'id': 'lobo', 'nome': 'Lobo', 'lado': 'feras', 'vida': 10, 'ataque': 1.5, 'defesa': 0.5, 'golpes': ['lobo.mordida'],
  'herdado': { 'defesa_do_alvo': 1, 'milicia': 'de-fora', 'druida': 'de-fora', 'sem_lamina_estelar': true, 'cacador_sem_oleo': true },
  'definicoes': [ { 'id': 'lobo.mordida', 'nome': 'Mordida', 'recarga': 2.4, 'forma': { 'tipo': 'corpo-a-corpo' }, 'efeitos': [ { 'tipo': 'dano', 'peso': 1.8 } ] } ] },
{ 'id': 'lobo-das-neves', 'base': 'lobo', 'nome': 'Lobo-das-neves', 'vida': 13, 'ataque': 1.95,
  'herdado': { 'defesa_do_alvo': 1, 'milicia': 'de-fora', 'druida': 'de-fora', 'sem_lamina_estelar': true, 'cacador_sem_oleo': true, 'ataque_contra_animais': 1.5 } },
{ 'id': 'urso', 'nome': 'Urso', 'lado': 'feras', 'vida': 24, 'ataque': 2.5, 'defesa': 0.5, 'golpes': ['urso.patada'],
  'herdado': { 'defesa_do_alvo': 1, 'milicia': 'de-fora', 'druida': 'de-fora', 'sem_lamina_estelar': true, 'cacador_sem_oleo': true },
  'definicoes': [ { 'id': 'urso.patada', 'nome': 'Patada', 'continuo': true, 'forma': { 'tipo': 'corpo-a-corpo' }, 'efeitos': [ { 'tipo': 'dano' } ] } ] },
{ 'id': 'urso-gigante', 'base': 'urso', 'nome': 'Urso-gigante', 'vida': 120, 'ataque': 5, 'defesa': 1.5,
  'herdado': { 'defesa_do_alvo': 1, 'milicia': 'de-fora', 'druida': 'de-fora', 'sem_lamina_estelar': true, 'cacador_sem_oleo': true, 'defesa_usada': 0.5, 'ataque_contra_animais': 2.5 } },
{ 'id': 'javali-de-musgo', 'base': 'urso', 'nome': 'Javali-de-musgo', 'vida': 28, 'ataque': 3, 'defesa': 1,
  'herdado': { 'defesa_do_alvo': 1, 'milicia': 'de-fora', 'druida': 'de-fora', 'sem_lamina_estelar': true, 'cacador_sem_oleo': true } },
{ 'id': 'guardiao', 'nome': 'Guardião', 'lado': 'floresta', 'vida': 100, 'ataque': 4, 'defesa': 2, 'golpes': ['guardiao.pancada'],
  'herdado': { 'milicia': 'de-fora', 'sem_lamina_estelar': true, 'sem_cicatriz': true },
  'definicoes': [ { 'id': 'guardiao.pancada', 'nome': 'Pancada', 'recarga': 2.4, 'forma': { 'tipo': 'corpo-a-corpo' }, 'efeitos': [ { 'tipo': 'dano', 'peso': 1.8 } ] } ] },
{ 'id': 'lagarto', 'nome': 'Lagarto', 'lado': 'pantano', 'vida': 22, 'ataque': 2.5, 'defesa': 1, 'golpes': ['pantano.golpe'],
  'herdado': { 'milicia': 'bate-zero', 'sem_lamina_estelar': true, 'sem_cicatriz': true },
  'definicoes': [ { 'id': 'pantano.golpe', 'nome': 'Golpe', 'recarga': 2.4, 'forma': { 'tipo': 'corpo-a-corpo' }, 'efeitos': [ { 'tipo': 'dano', 'peso': 2.4 } ] } ] },
{ 'id': 'sapo', 'base': 'lagarto', 'nome': 'Sapo gigante', 'vida': 30, 'ataque': 2, 'defesa': 0.5, 'herdado': { 'milicia': 'bate-zero', 'sem_lamina_estelar': true, 'sem_cicatriz': true } },
{ 'id': 'aranha', 'base': 'lagarto', 'nome': 'Aranha', 'vida': 26, 'ataque': 2, 'herdado': { 'milicia': 'bate-zero', 'sem_lamina_estelar': true, 'sem_cicatriz': true } },
{ 'id': 'afogado', 'base': 'aranha', 'nome': 'Afogado', 'vida': 30, 'natureza': 'morto', 'herdado': { 'milicia': 'bate-zero', 'sem_lamina_estelar': true, 'sem_cicatriz': true } },
{ 'id': 'rastejante', 'nome': 'Rastejante', 'lado': 'pedra', 'vida': 16, 'ataque': 2, 'defesa': 0.5, 'golpes': ['caverna.mordida'],
  'herdado': { 'milicia': 'de-fora', 'druida': 'de-fora', 'sem_lamina_estelar': true, 'sem_cicatriz': true, 'sem_forma': true },
  'definicoes': [ { 'id': 'caverna.mordida', 'nome': 'Mordida', 'recarga': 2.4, 'forma': { 'tipo': 'corpo-a-corpo' }, 'efeitos': [ { 'tipo': 'dano', 'peso': 1.8 } ] } ] },
{ 'id': 'sentinela', 'base': 'rastejante', 'nome': 'Sentinela', 'natureza': 'pedra', 'vida': 80, 'ataque': 4, 'defesa': 3,
  'herdado': { 'milicia': 'de-fora', 'druida': 'de-fora', 'sem_lamina_estelar': true, 'sem_cicatriz': true, 'sem_forma': true } },
{ 'id': 'troll', 'nome': 'Troll', 'lado': 'pedra', 'vida': 150, 'ataque': 4, 'defesa': 2, 'golpes': ['troll.soco'],
  'herdado': { 'milicia': 'de-fora', 'druida': 'de-fora', 'sem_lamina_estelar': true, 'sem_aposentado': true, 'ignora_defender_se': true, 'sem_cicatriz': true, 'sem_forma': true },
  'definicoes': [ { 'id': 'troll.soco', 'nome': 'Soco', 'recarga': 1, 'forma': { 'tipo': 'corpo-a-corpo' }, 'efeitos': [ { 'tipo': 'dano' } ] } ] },
{ 'id': 'elemental-de-gelo', 'base': 'troll', 'nome': 'Elemental de gelo', 'natureza': 'gelo', 'lado': 'gelo', 'vida': 40, 'ataque': 3, 'defesa': 1, 'golpes': ['gelo.golpe'],
  'herdado': { 'milicia': 'de-fora', 'druida': 'de-fora', 'sem_lamina_estelar': true, 'sem_aposentado': true, 'ignora_defender_se': true, 'sem_cicatriz': true, 'sem_forma': true },
  'definicoes': [ { 'id': 'gelo.golpe', 'nome': 'Golpe', 'recarga': 2, 'forma': { 'tipo': 'corpo-a-corpo' }, 'efeitos': [ { 'tipo': 'dano', 'peso': 2 } ] } ] },
{ 'id': 'salamandra', 'nome': 'Salamandra', 'lado': 'lava', 'vida': 18, 'ataque': 2.5, 'defesa': 1, 'golpes': ['vulcao.golpe'],
  'herdado': { 'milicia': 'bate-zero', 'druida': 'bate-zero', 'sem_lamina_estelar': true, 'ignora_defender_se': true, 'sem_cicatriz': true, 'sem_forma': true },
  'definicoes': [ { 'id': 'vulcao.golpe', 'nome': 'Golpe', 'recarga': 1.5, 'forma': { 'tipo': 'corpo-a-corpo' }, 'efeitos': [ { 'tipo': 'dano' } ] } ] },
{ 'id': 'escaravelho', 'base': 'salamandra', 'nome': 'Escaravelho', 'vida': 30, 'ataque': 1.5, 'defesa': 3,
  'herdado': { 'milicia': 'bate-zero', 'druida': 'bate-zero', 'sem_lamina_estelar': true } },
{ 'id': 'elemental-de-fogo', 'base': 'salamandra', 'nome': 'Elemental de fogo', 'vida': 50, 'ataque': 4,
  'herdado': { 'milicia': 'bate-zero', 'druida': 'bate-zero', 'sem_lamina_estelar': true, 'ignora_defender_se': true, 'sem_cicatriz': true, 'sem_forma': true } },
{ 'id': 'rubro', 'nome': 'Dragão do vulcão', 'lado': 'dragao', 'vida': 600, 'ataque': 8, 'defesa': 4, 'golpes': ['rubro.mordida', 'rubro.sopro-no-chao'],
  'herdado': { 'milicia': 'bate-zero', 'druida': 'bate-zero', 'sem_lamina_estelar': true, 'ignora_defender_se': true, 'sem_cicatriz': true, 'sem_forma': true },
  'definicoes': [ { 'id': 'rubro.mordida', 'nome': 'Mordida', 'recarga': 1.5, 'forma': { 'tipo': 'corpo-a-corpo' }, 'efeitos': [ { 'tipo': 'dano' } ] },
    { 'id': 'rubro.sopro-no-chao', 'nome': 'Sopro', 'recarga': 12, 'forma': { 'tipo': 'cone', 'comprimento': 10 }, 'efeitos': [ { 'tipo': 'dano', 'elemento': 'fogo', 'fracao': 0.4, 'cai_em': 0.02 } ] } ] },
{ 'id': 'errante', 'nome': 'Dragão errante', 'lado': 'dragao', 'vida': 600, 'ataque': 8, 'defesa': 4, 'golpes': ['errante.mordida'],
  'herdado': { 'ignora_defender_se': true, 'sem_cicatriz': true, 'sem_pele_de_pedra': true, 'sem_forma': true },
  'definicoes': [ { 'id': 'errante.mordida', 'nome': 'Mordida', 'recarga': 1.5, 'forma': { 'tipo': 'corpo-a-corpo' }, 'efeitos': [ { 'tipo': 'dano', 'peso': 1.5 } ] } ] },
{ 'id': 'lobo-de-guarda', 'nome': 'Lobo de guarda', 'lado': 'vila', 'vida': 10, 'ataque': 1.5, 'defesa': 0.5, 'golpes': ['urso.patada'] },
{ 'id': 'boi', 'nome': 'Boi', 'lado': 'vila', 'vida': 40, 'ataque': 3, 'defesa': 0.5, 'golpes': ['urso.patada'] },
{ 'id': 'mago', 'nome': 'Mago', 'lado': 'vila', 'vida': 42, 'ataque': 3, 'defesa': 1, 'golpes': ['mago.lanca'],
  'definicoes': [ { 'id': 'mago.lanca', 'nome': 'Lança de fogo', 'recarga': 1.5, 'forma': { 'tipo': 'projetil', 'velocidade': 0, 'raio': 0.5 }, 'efeitos': [ { 'tipo': 'dano', 'elemento': 'fogo', 'ignora_defesa': true } ] } ] },
{ 'id': 'balista', 'nome': 'Balista', 'lado': 'vila', 'vida': 100, 'ataque': 4, 'defesa': 1, 'golpes': ['balista.virote'],
  'definicoes': [ { 'id': 'balista.virote', 'nome': 'Virote', 'recarga': 4, 'forma': { 'tipo': 'projetil', 'velocidade': 30 }, 'efeitos': [ { 'tipo': 'dano', 'peso': 4 } ] } ] },
{ 'id': 'catapulta', 'nome': 'Catapulta', 'lado': 'vila', 'vida': 100, 'ataque': 3.5, 'defesa': 1, 'golpes': ['catapulta.pedra'],
  'definicoes': [ { 'id': 'catapulta.pedra', 'nome': 'Pedra', 'recarga': 9, 'forma': { 'tipo': 'projetil', 'velocidade': 13, 'raio': 2.5, 'por_cima': true }, 'efeitos': [ { 'tipo': 'dano', 'peso': 4.5 } ] } ] }
]";

        /// <summary>As fichas lidas pelo carregador de verdade, com os lados e estados do jogo.</summary>
        public static SheetSet Ler(IEnumerable<(string File, string Text)> jogo, SheetReport report)
        {
            var files = new List<(string, string)> { ("combate/lutadores/de-antes.json", Texto.Replace('\'', '"')) };
            foreach ((string file, string text) in jogo) if (!file.Contains("/bancada/")) files.Add((file, text));
            return SheetCheck.Run(files, SheetLibrary.Kinds, report);
        }

        /// <summary>A pessoa da conta antiga nos números da conta nova (sem passar pelo jogo).</summary>
        public static CombatNumbers Numeros(in Person p)
        {
            CombatNumbers n = CombatNumbers.Plain(p.Stamina * 1.2f * L.FormHealth(p), 0f, L.FormDefense(p));
            n.Traits = CombatTraits.Person;
            if (p.Fights) n.Attack = p.Trade == L.Trade.Guard && p.StarBlade ? 6.5f : L.TradeAttack(p);
            else if (p.DruidFights) { n.Attack = L.DruidAttack(p); n.Traits |= CombatTraits.DruidForm; }
            else if (p.MilitiaFights)
            {
                n.Attack = p.Militia == L.Militia.Sling ? 1f : 1.5f;
                n.AttackStep = L.MilitiaAttack(p) - n.Attack;
                n.Traits |= CombatTraits.Militia;
            }
            else if (p.Trade == L.Trade.Trapper) { n.Attack = 1.5f; n.Traits |= CombatTraits.Hunter; }
            else n.Traits |= CombatTraits.Civilian;
            if (p.Retired) n.Traits |= CombatTraits.Retired;
            n.TradeAttack = p.Trade == L.Trade.Trapper ? 1.5f : L.TradeAttack(p);
            n.TradeDefense = L.TradeDefense(p);
            n.FormFactor = L.FormHealth(p);
            n.WeaponFactor = p.WeaponQuality;
            n.ArmorFactor = p.ArmorQuality;
            n.Oil = p.Oil ? 1f : 0f;
            n.Stoneskin = p.Stoneskin ? 1.5f : 0f;
            n.Scar = p.Scar ? 0.25f : 0f;
            n.AttackOnOrcs = (p.OrcTitle ? 0.5f : 0f) + (p.FreedMark ? 0.5f : 0f);
            n.Exposure = p.Guarding ? 0.5f : 1f;
            n.Resist = new float4(1f, p.Scales ? 0.5f : 1f, 1f, 1f);
            return n;
        }
    }

    /// <summary>
    /// BASE-5, fase 1, lote 2: a conta única contra cada conta antiga, com todo atacante, todo alvo e
    /// todas as combinações de peça, qualidade, poção, marca, forma e "Defender-se". Diferença relativa
    /// de até 0,00001, com o bloco herdado de cada ficha dentro.
    /// </summary>
    public class CombatMathTests
    {
        const double Tolerancia = 1e-5;
        SheetSet _set;
        long _contas;
        double _pior;

        SheetSet Fichas
        {
            get
            {
                if (_set != null) return _set;
                var report = new SheetReport();
                _set = FichasDeAntes.Ler(SheetLibrary.ReadFolder(SheetLibrary.Folder), report);
                Assert.IsTrue(report.Ok, report.Text());
                return _set;
            }
        }

        /// <summary>Todas as pessoas: 5 ofícios, milícia e formas, cruzados com cada peça, qualidade, poção,
        /// marca e postura que muda alguma conta.</summary>
        internal static IEnumerable<Person> Todos()
        {
            float[] qualidades = { 1f, 1.1f, 1.2f, 1.35f, 1.5f };
            var quem = new List<Person>();
            foreach (L.Trade t in new[] { L.Trade.Worker, L.Trade.Guard, L.Trade.Archer, L.Trade.Knight, L.Trade.Trapper })
                foreach (bool melhor in t == L.Trade.Guard || t == L.Trade.Archer ? new[] { false, true } : new[] { false }) quem.Add(new Person { Trade = t, Better = melhor });
            quem.Add(new Person { Trade = L.Trade.Guard, Better = true, StarBlade = true });
            quem.Add(new Person { Trade = L.Trade.Guard, Retired = true });
            foreach (L.Militia m in new[] { L.Militia.Spear, L.Militia.Sling })
                foreach (int rank in new[] { 0, 3 }) quem.Add(new Person { Militia = m, MilitiaRank = rank, RecruitDecree = rank > 0 });
            quem.Add(new Person { Form = L.Form.Wolf });
            quem.Add(new Person { Form = L.Form.Bear });
            foreach (Person p0 in quem)
            foreach (float arma in qualidades)
            foreach (float peca in qualidades)
            for (int gear = 0; gear < 16; gear++)
            for (int pocao = 0; pocao < 4; pocao++)
            for (int marca = 0; marca < 8; marca++)
            foreach (bool defende in new[] { false, true })
            {
                Person p = p0;
                p.WeaponQuality = arma; p.ArmorQuality = peca; p.Guarding = defende; p.Stamina = 28 + (gear * 7 + marca * 3) % 40;
                p.Helmet = (gear & 1) != 0; p.Vest = (gear & 2) != 0; p.ScaleVest = (gear & 4) != 0; p.Scales = (gear & 8) != 0;
                p.Oil = pocao == 1; p.Stoneskin = pocao == 2; p.BladePoison = pocao == 3;
                p.Scar = (marca & 1) != 0; p.OrcTitle = (marca & 2) != 0; p.FreedMark = (marca & 4) != 0;
                yield return p;
            }
        }

        internal struct Ficha
        {
            public CombatNumbers N;
            public Blow Golpe;
        }

        internal Ficha De(string id, int golpe = 0)
        {
            Sheet s = Fichas.Find(CombatSheets.Fighter, id);
            Assert.IsNotNull(s, id);
            SheetView v = s.View;
            var f = new Ficha { N = CombatNumbers.Plain(v.Num("vida"), v.Num("ataque"), v.Num("defesa")) };
            f.N.Nature = v.Str("natureza") switch { "pedra" => Nature.Stone, "gelo" => Nature.Ice, "morto" => Nature.Dead, _ => Nature.Living };
            f.N.Inherited = CombatSheets.InheritedOf(v);
            if (v.Str("lado") == "orcs") f.N.Traits = CombatTraits.Orc;
            if (id == "lobo-de-guarda" || id == "boi") f.N.Traits = CombatTraits.Animal;
            SheetView dano = default;
            foreach (SheetView e in Fichas.Find(CombatSheets.Strike, new List<string>(v.Strs("golpes"))[golpe]).View.List("efeitos")) { dano = e; break; }
            f.Golpe = new Blow { Weight = dano.Num("peso"), Share = dano.Num("fracao"), IgnoresDefense = dano.Flag("ignora_defesa"), Element = dano.Str("elemento") == "fogo" ? Element.Fire : Element.Physical };
            return f;
        }

        void Igual(double antiga, double nova, string o, in Person p)
        {
            _contas++;
            double diferenca = System.Math.Abs(nova - antiga) / System.Math.Max(System.Math.Abs(antiga), 1e-9);
            if (antiga == 0.0 && nova == 0.0) return;
            if (diferenca > _pior) _pior = diferenca;
            if (diferenca > Tolerancia)
                Assert.Fail($"{o}: {antiga:R} na conta antiga, {nova:R} na nova. {p.Trade}, melhor {p.Better}, estelar {p.StarBlade}, milícia {p.Militia} {p.MilitiaRank}, forma {p.Form}, aposentado {p.Retired}, elmo {p.Helmet}, colete {p.Vest}/{p.ScaleVest}, escamas {p.Scales}, óleo {p.Oil}, pedra {p.Stoneskin}, defende {p.Guarding}, cicatriz {p.Scar}, qualidades {p.WeaponQuality}/{p.ArmorQuality}");
        }

        [Test]
        public void TodoMundoContraTodoMundo_DaOMesmoQueAsContasAntigas() => Comparar();

        internal (long Contas, double Pior) Comparar()
        {
            _contas = 0;
            _pior = 0;
            var fichas = new Dictionary<string, Ficha>();
            foreach (string id in new[] { "orc", "chefe", "sequestrador", "soldado", "lobo", "lobo-das-neves", "urso", "urso-gigante", "javali-de-musgo", "guardiao", "lagarto", "sapo", "aranha", "afogado",
                "rastejante", "sentinela", "troll", "elemental-de-gelo", "salamandra", "escaravelho", "elemental-de-fogo", "rubro", "errante" }) fichas[id] = De(id);
            Ficha elmo = fichas["soldado"];
            elmo.N.DefensePlus = 1.5f; // a camada de elmo
            Ficha encolhido = fichas["escaravelho"];
            encolhido.N.DefensePlus = 2f; // o estado encolhido
            Ficha sopro = De("rubro", 1);
            var segundo = new Blow { Weight = 1f };
            const float Passo = 1f / 30f;
            Blow continuo = new Blow { Weight = Passo };
            foreach (Person p in Todos())
            {
                CombatNumbers eu = FichasDeAntes.Numeros(p);
                double Bato(in Ficha f) => CombatMath.Resolve(eu, f.N, segundo).Points;
                double Apanho(in Ficha f) => CombatMath.Resolve(f.N, eu, f.Golpe).Share;
                bool luta = p.Fights || p.MilitiaFights || p.DruidFights;

                foreach ((string id, L.Orc k) in new[] { ("orc", L.Orc.Raider), ("chefe", L.Orc.Chief), ("sequestrador", L.Orc.Captor) })
                {
                    Ficha f = fichas[id];
                    if (luta) Igual(L.OrcFromFighter(p, k, false, false), Bato(f), "bate em " + id, p);
                    if (luta) Igual(L.FighterFromOrc(p, k, false), Apanho(f), "apanha de " + id, p);
                    // Quem não luta não tem o botão "Defender-se": só a defesa fixa muda a conta.
                    if (!luta && !p.Guarding && p.Trade == L.Trade.Worker) Igual(L.BystanderFromOrc(p, k), Apanho(f), "civil apanha de " + id, p);
                }
                if (luta)
                {
                    Igual(L.OrcFromFighter(p, L.Orc.Raider, true, false), Bato(fichas["soldado"]), "bate no soldado", p);
                    Igual(L.OrcFromFighter(p, L.Orc.Raider, true, true), Bato(elmo), "bate no soldado de elmo", p);
                    Igual(L.FighterFromOrc(p, L.Orc.Raider, true), Apanho(fichas["soldado"]), "apanha do soldado", p);
                }
                if (!luta && !p.Guarding && p.Trade == L.Trade.Worker) Igual(L.BystanderFromOrc(p, L.Orc.Raider), Apanho(fichas["soldado"]), "civil apanha do soldado", p);
                foreach ((string id, L.Beast b) in new[] { ("lobo", L.Beast.Wolf), ("lobo-das-neves", L.Beast.SnowWolf), ("urso", L.Beast.Bear), ("urso-gigante", L.Beast.GiantBear), ("javali-de-musgo", L.Beast.MossBoar) })
                {
                    Ficha f = fichas[id];
                    if (luta || p.Trade == L.Trade.Trapper) Igual(L.BeastFromPerson(p, b), Bato(f), "bate em " + id, p);
                    Igual(L.PersonFromBeast(p, b, f.Golpe.Weight), Apanho(f), "apanha de " + id, p);
                }
                if (luta) Igual(L.GuardianFromPerson(p), Bato(fichas["guardiao"]), "bate no guardião", p);
                Igual(L.PersonFromGuardian(p), Apanho(fichas["guardiao"]), "apanha do guardião", p);
                foreach ((string id, L.Swamp s) in new[] { ("lagarto", L.Swamp.Lizard), ("sapo", L.Swamp.Frog), ("aranha", L.Swamp.Spider), ("afogado", L.Swamp.Drowned) })
                {
                    // O veneno de lâmina (D13) é um estado, 1 ponto por segundo por fora da conta do golpe.
                    float veneno = p.BladePoison && s != L.Swamp.Drowned ? 1f : 0f;
                    bool cacador = p.Trade == L.Trade.Trapper && (s == L.Swamp.Lizard || s == L.Swamp.Frog);
                    if (luta || cacador) Igual(L.SwampFromPerson(p, s), Bato(fichas[id]) + veneno, "bate em " + id, p);
                    Igual(L.PersonFromSwamp(p, s), Apanho(fichas[id]), "apanha de " + id, p);
                }
                foreach ((string id, bool pedra) in new[] { ("rastejante", false), ("sentinela", true) })
                {
                    if (luta || p.Trade == L.Trade.Trapper) Igual(L.CaveFromPerson(p, pedra), Bato(fichas[id]), "bate em " + id, p);
                    Igual(L.PersonFromCave(p, pedra), Apanho(fichas[id]), "apanha de " + id, p);
                }
                if (luta) Igual(L.MassifFromPerson(p, true), Bato(fichas["troll"]), "bate no troll", p);
                if (luta) Igual(L.MassifFromPerson(p, false), Bato(fichas["elemental-de-gelo"]), "bate no elemental de gelo", p);
                Igual(L.PersonFromMassif(p, 4f, 1f), Apanho(fichas["troll"]), "apanha do troll", p);
                Igual(L.PersonFromMassif(p, 3f, 2f), Apanho(fichas["elemental-de-gelo"]), "apanha do elemental de gelo", p);
                if (luta)
                {
                    Igual(L.VolcanoFromPerson(p, L.Volcano.Salamander), Bato(fichas["salamandra"]), "bate na salamandra", p);
                    Igual(L.VolcanoFromPerson(p, L.Volcano.Beetle), Bato(fichas["escaravelho"]), "bate no escaravelho", p);
                    Igual(L.VolcanoFromPerson(p, L.Volcano.BeetleCurled), Bato(encolhido), "bate no escaravelho encolhido", p);
                    Igual(L.VolcanoFromPerson(p, L.Volcano.FireElemental), Bato(fichas["elemental-de-fogo"]), "bate no elemental de fogo", p);
                    Igual(L.RubroFromPerson(p), Bato(fichas["rubro"]), "bate no Rubro", p);
                    Igual(L.WandererFromPerson(p), Bato(fichas["errante"]), "bate no errante", p);
                    // O dano contínuo com o tempo do quadro como peso.
                    Igual(L.OrcFromFighter(p, L.Orc.Raider, false, false) * Passo, CombatMath.Resolve(eu, fichas["orc"].N, continuo).Points, "um quadro no orc", p);
                }
                Igual(L.PersonFromVolcano(p, false), Apanho(fichas["salamandra"]), "apanha da salamandra", p);
                Igual(L.PersonFromVolcano(p, true), Apanho(fichas["elemental-de-fogo"]), "apanha do elemental de fogo", p);
                Igual(L.PersonFromRubro(p, false), Apanho(fichas["rubro"]), "apanha do Rubro", p);
                Igual(L.PersonFromDragonFire(p, 0.4f), CombatMath.Resolve(sopro.N, eu, sopro.Golpe).Share, "sopro", p);
                Igual(L.PersonFromWanderer(p), Apanho(fichas["errante"]), "apanha do errante", p);
            }
            return (_contas, _pior);
        }

        [Test]
        public void BichosMaquinasEMago_DaoOMesmo()
        {
            Person ninguem = Person.Of(L.Trade.Worker);
            var segundo = new Blow { Weight = 1f };
            double R(string de, string em, Blow? b = null) { Ficha a = De(de); return CombatMath.Resolve(a.N, De(em).N, b ?? a.Golpe).Points; }
            Ficha comNome = De("lobo-de-guarda");
            comNome.N.AttackPlus = 0.5f;
            foreach ((string id, bool urso) in new[] { ("lobo", false), ("lobo-das-neves", false), ("urso", true), ("urso-gigante", true) })
            {
                Igual(L.GuardWolfFromBeast(urso), R(id, "lobo-de-guarda", segundo), id + " no lobo de guarda", ninguem);
                Igual(L.BeastFromGuardWolf(false), R("lobo-de-guarda", id), "lobo de guarda em " + id, ninguem);
                Igual(L.BeastFromGuardWolf(true), CombatMath.Resolve(comNome.N, De(id).N, segundo).Points, "lobo de guarda com nome em " + id, ninguem);
            }
            Igual(L.OxFromWolf(), R("lobo", "boi", segundo), "lobo no boi", ninguem);
            Igual(L.WolfFromOx(), R("boi", "lobo"), "boi no lobo", ninguem);
            foreach ((string id, L.Orc k) in new[] { ("orc", L.Orc.Raider), ("chefe", L.Orc.Chief), ("sequestrador", L.Orc.Captor), ("soldado", L.Orc.Raider) })
            {
                bool soldado = id == "soldado";
                Igual(L.GuardWolfFromOrc(k), R(id, "lobo-de-guarda"), id + " no lobo de guarda", ninguem);
                Igual(L.OrcFromGuardWolf(false, k), R("lobo-de-guarda", id), "lobo de guarda em " + id, ninguem);
                Igual(L.OrcFromEngine(false, k, soldado, false), R("balista", id), "virote em " + id, ninguem);
                Igual(L.OrcFromEngine(true, k, soldado, false), R("catapulta", id), "pedra em " + id, ninguem);
                Igual(L.Lance, R("mago", id), "lança em " + id, ninguem);
                if (soldado) continue;
                Igual(L.OrcFromGuardian(k), R("guardiao", id, segundo), "guardião do pacto em " + id, ninguem);
                Igual(L.GuardianFromOrc(k), R(id, "guardiao") * 0.5, id + " no guardião do pacto (metade, D27)", ninguem);
            }
        }

        [Test]
        public void OsPisosEAsQuedas_SaoOsDeAntes()
        {
            for (float vida = 0.02f; vida <= 1f; vida += 0.07f)
            for (float perda = 0f; perda <= 1.2f; perda += 0.05f)
            {
                Assert.AreEqual(L.AfterBlow(vida, perda, out bool cai), CombatMath.PersonAfter(vida, perda, 0.1f, false, out bool caiu), 1e-7f);
                Assert.AreEqual(cai, caiu);
                Assert.AreEqual(L.AfterDragonFire(vida, perda, out cai), CombatMath.PersonAfter(vida, perda, 0.02f, true, out caiu), 1e-7f);
                Assert.AreEqual(cai, caiu);
                Assert.AreEqual(L.AfterAilment(vida, perda), CombatMath.AfterAilment(vida, perda, 0.05f), 1e-7f);
            }
        }

        /// <summary>Sem o bloco herdado, vale a conta inteira: é assim que ficha nova luta.</summary>
        [Test]
        public void SemOBlocoHerdado_ArmaduraPocaoETituloValem()
        {
            CombatNumbers fera = CombatNumbers.Plain(160f, 4f, 2f), guarda = FichasDeAntes.Numeros(new Person { Trade = L.Trade.Guard, StarBlade = true, Stamina = 35, WeaponQuality = 1f, ArmorQuality = 1f });
            var golpe = new Blow { Weight = 1f };
            Assert.AreEqual(6.5f * 2f / 3f, CombatMath.Resolve(guarda, fera, golpe).Points, 1e-5f, "a lâmina estelar vale");
            float semNada = CombatMath.Resolve(fera, guarda, golpe).Share;
            CombatNumbers armado = guarda;
            armado.Defense += 1.5f;
            Assert.Less(CombatMath.Resolve(fera, armado, golpe).Share, semNada, "o elmo vale");
            armado = guarda;
            armado.Exposure = 0.5f;
            Assert.AreEqual(semNada / 2f, CombatMath.Resolve(fera, armado, golpe).Share, 1e-6f, "\"Defender-se\" corta pela metade");
            CombatNumbers orc = fera;
            orc.Traits = CombatTraits.Orc;
            guarda.AttackOnOrcs = 1f;
            Assert.AreEqual(7.5f * 2f / 3f, CombatMath.Resolve(guarda, orc, golpe).Points, 1e-5f, "o título, só contra orc");
            Assert.AreEqual(6.5f * 2f / 3f, CombatMath.Resolve(guarda, fera, golpe).Points, 1e-5f);
            CombatNumbers deFogo = fera;
            deFogo.Resist = new float4(1f, 0.5f, 1f, 1f);
            Assert.AreEqual(16f * 0.5f, CombatMath.Resolve(guarda, deFogo, new Blow { Share = 0.1f, Element = Element.Fire }).Points, 1e-4f, "a resistência ao elemento");
        }
    }
}
