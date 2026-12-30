using System;
using System.Collections.Generic;
using Hearth.Sheets;
using Hearth.Village;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Fighting
{
    /// <summary>
    /// As fichas de combate: o desenho de cada tipo, as regras que só elas têm, e a troca do texto pelo
    /// blob que a luta lê. O texto (nomes, avisos, desenho e som) fica aqui, por índice, para as telas.
    /// </summary>
    public static class CombatSheets
    {
        public const string Fighter = "lutador", Strike = "golpe", State = "estado", Zone = "area", Side = "lado", Layer = "camada", Size = "tamanho";

        // ------------------------------------------------------------------ nomes fechados

        static readonly string[] s_natures = { "vivo", "pedra", "gelo", "morto" };
        static readonly string[] s_elements = { "fisico", "fogo", "gelo", "veneno" };
        static readonly string[] s_answers = { "ignora", "revida", "ataca", "caca" };
        static readonly string[] s_centres = { "eu", "alvo", "alvos" };
        static readonly string[] s_whom = { "hostis", "todos" };
        static readonly string[] s_sums = { "renova" };
        static readonly string[] s_counts = { "conta", "bate-zero", "de-fora" };
        /// <summary>As partículas em cubinhos que uma ficha pode pedir (o desenhista liga cada nome ao CubeFx).</summary>
        public static readonly string[] Particles = { "fogo", "fumaca", "fagulhas", "pedra", "veneno", "aura" };
        static string[] s_items;

        static string[] Items
        {
            get
            {
                if (s_items != null) return s_items;
                var l = new List<string>();
                foreach (Item i in Enum.GetValues(typeof(Item))) if ((int)i > 0 && (int)i < ItemCatalog.Count) l.Add(i.ToString());
                return s_items = l.ToArray();
            }
        }

        // ------------------------------------------------------------------ desenhos

        static readonly SheetShape s_when = new SheetShape("quando", "Quando o golpe pode ser escolhido.")
            .Number("alvo_de", "Só com o alvo a pelo menos tantos blocos.")
            .Number("alvo_ate", "Só com o alvo a até tantos blocos, mais o raio do corpo dele. Zero: o alcance da forma.");

        static readonly SheetShape s_warn = new SheetShape("aviso", "O tempo entre marcar e acertar. O alvo e a área ficam fixos no começo dele.")
            .Number("segundos", "Quanto dura.", required: true, aboveMin: true, max: 30);

        static readonly SheetShape[] s_forms =
        {
            new SheetShape("eu", "Só quem golpeia."),
            new SheetShape("corpo-a-corpo", "Um alvo só, de perto.")
                .Number("alcance", "Blocos, mais o raio do corpo do alvo.", 1.7, aboveMin: true),
            new SheetShape("projetil", "Vai de quem golpeia até onde o alvo estava.")
                .Number("velocidade", "Blocos por segundo. Zero: chega na hora.", 20)
                .Number("raio", "Fere quem estiver a tanto de onde cai.", 1.2, aboveMin: true)
                .Number("altura", "Diferença de altura que ainda conta.", 3, aboveMin: true)
                .Bool("por_cima", "Faz um arco e passa por cima do que há no meio."),
            new SheetShape("cone", "À frente de quem golpeia.")
                .Number("comprimento", "Blocos.", required: true, aboveMin: true)
                .Number("abertura", "Graus, de uma borda à outra.", 90, aboveMin: true, max: 360)
                .Number("altura", "Diferença de altura que ainda conta.", 3, aboveMin: true),
            new SheetShape("circulo", "Uma ou várias áreas redondas.")
                .Choice("centro", "Onde fica: em quem golpeia, no alvo, ou uma em cada um dos alvos mais perto.", () => s_centres, "eu")
                .Number("raio", "Blocos.", required: true, aboveMin: true)
                .Number("altura", "Diferença de altura que ainda conta.", 3, aboveMin: true)
                .Whole("quantos", "Quantas áreas.", 1, min: 1, max: 8)
                .Number("espalhar", "As áreas que sobram caem a até tanto do alvo."),
            new SheetShape("linha", "Uma faixa.")
                .Choice("centro", "Começa em quem golpeia e vai na direção do alvo, ou passa pelo alvo.", () => new[] { "eu", "alvo" }, "eu")
                .Number("comprimento", "Blocos.", required: true, aboveMin: true)
                .Number("largura", "Blocos.", required: true, aboveMin: true)
                .Number("altura", "Diferença de altura que ainda conta.", 3, aboveMin: true)
                .Number("folga", "Blocos a mais em cada borda.", 0.5),
        };

        static readonly SheetShape s_hits = new SheetShape("acerta", "Quem é ferido por estar na forma.")
            .Choice("quem", "Os inimigos, ou todos (também o próprio lado).", () => s_whom, "hostis")
            .Bool("parede_protege", "Quem está atrás de parede não é ferido.", true)
            .Bool("abrigo_protege", "Quem está debaixo de teto não é ferido.");

        static readonly SheetShape s_bump = new SheetShape("ao_bater", "O que acontece se um bloco o parar no meio.")
            .Ref("estado", "O estado que ele ganha.", State, required: true)
            .Number("segundos", "Por quanto tempo. Zero: o tempo da ficha do estado.");

        static readonly SheetShape[] s_moves =
        {
            new SheetShape("avanca-na-forma", "Depois do aviso, quem golpeia percorre a faixa, pelas regras de andar do jogo, e fere quem alcança.")
                .Number("passo", "Blocos por segundo.", required: true, aboveMin: true)
                .Object("ao_bater", "Se um bloco o parar.", s_bump),
        };

        static readonly SheetShape[] s_effects =
        {
            new SheetShape("dano", "Tira vida.")
                .Number("peso", "Quantos segundos de golpe o acerto vale (ataque × 2 ÷ (1 + defesa), por segundo).", 1)
                .Number("fracao", "Em vez do peso: esta parte da vida máxima, sem olhar a defesa.", max: 1)
                .Choice("elemento", "Para as resistências.", () => s_elements, "fisico")
                .Bool("ignora_defesa", "A defesa do alvo não conta.")
                .Number("cai_em", "A vida (de 0 a 1) em que o aldeão cai. O golpe por peso para ali; o por fração pode ir a zero.", 0.1, max: 1),
            new SheetShape("estado", "Põe um estado em quem foi atingido.")
                .Ref("estado", "Qual.", State, required: true)
                .Number("segundos", "Por quanto tempo. Zero: o tempo da ficha do estado."),
            new SheetShape("empurrar", "Anda passo a passo para longe, pelas regras do jogo: para em parede e não sobe.")
                .Number("blocos", "Até quantos.", required: true, aboveMin: true, max: 16),
            new SheetShape("invocar", "Cria outros lutadores em volta.")
                .Ref("ficha", "Qual.", Fighter, required: true)
                .Whole("n", "Quantos.", 1, min: 1, max: 20)
                .Number("raio", "A até tantos blocos.", 4, aboveMin: true, max: 20)
                .Whole("teto", "No máximo tantos vivos de uma vez, deste dono.", required: true, min: 1, max: 40),
            new SheetShape("area", "Deixa uma área no chão, por onde a forma passou.")
                .Ref("area", "Qual.", Zone, required: true)
                .Number("segundos", "Quanto dura.", required: true, aboveMin: true)
                .Number("largura", "Blocos (só na linha).", 1, aboveMin: true)
                .Whole("teto_de_celulas", "No máximo tantas células.", 64, min: 1, max: 256),
        };

        static readonly SheetShape s_look = new SheetShape("desenho", "Como se vê e se ouve.")
            .Text("animacao", "O nome da animação no modelo.", or: "golpe")
            .Choice("particula", "Cubinhos na hora do acerto.", () => Particles)
            .Text("som", "Na hora do acerto: um nome da pasta de sons, sem o número do fim (mine toca mine_0, mine_1 ou mine_2).");

        static readonly SheetShape s_strike = new SheetShape("golpe", "Uma forma, os efeitos dela e as regras de uso. Um golpe pode ser citado por qualquer lutador ou camada.")
            .Text("nome", "O que o jogador lê.", required: true)
            .Object("quando", "Quando pode ser escolhido.", s_when)
            .Object("aviso", "Sem ele, acerta na hora.", s_warn)
            .Number("recarga", "Segundos até poder de novo, contados do acerto.")
            .Number("recuo", "Segundos que o bicho recua depois de acertar.", max: 10)
            .Whole("prioridade", "Entre os prontos, o maior vai primeiro; empate é sorteado.", max: 100)
            .Bool("continuo", "Fere pelo tempo enquanto o alvo está ao alcance, sem marcar cada acerto.")
            .Variant("forma", "Onde pega.", s_forms, required: true)
            .Object("acerta", "Quem é ferido.", s_hits)
            .Variant("movimento", "Se quem golpeia sai do lugar.", s_moves)
            .Variant("efeitos", "O que acontece, na ordem.", s_effects, required: true, list: true)
            .Object("desenho", "Como se vê e se ouve.", s_look);

        static readonly SheetShape s_body = new SheetShape("corpo", "O tamanho e o passo.")
            .Number("raio", "Quem bate nele alcança tanto a mais.", 0.4, aboveMin: true, max: 8)
            .Number("frente", "Do meio do corpo ao focinho, em blocos: ninguém chega mais perto que isso (bichos).", 0.4, aboveMin: true, max: 8)
            .Number("lado", "Do meio do corpo ao ombro, em quem anda em pé e é mais largo que fundo. Zero: o raio.", max: 8)
            .Number("passo", "Blocos por segundo, atrás de alguém.", 2.4, max: 30)
            .Number("calmo", "Blocos por segundo, só passeando (bichos).", 1.6, max: 30)
            .Number("correr", "Blocos por segundo na arrancada, caçando ou fugindo (bichos). Zero: não arranca.", max: 30)
            .Number("folego", "Quantos segundos de arrancada aguenta. Descansa quatro vezes mais devagar.", 6, aboveMin: true, max: 60);

        static readonly SheetShape s_ground = new SheetShape("territorio", "Para o cérebro de território.")
            .Number("raio", "Ataca quem chega a tanto do lugar dele.", 12)
            .Number("persegue_ate", "Larga o alvo a tanto do lugar dele.", 24)
            .Number("feras", "Ataca o orc ou a fera inimiga que chega a tanto dele (bichos). Zero: não liga.", max: 30);

        static readonly SheetShape s_preyed = new SheetShape("presa", "Para o bicho que é caçado.")
            .Number("percebe", "Vê a fera que corre a até tantos blocos.", 8, max: 30)
            .Number("percebe_espreita", "Vê a que se aproxima devagar a até tantos, em média (umas são mais atentas que outras).", 4, max: 30)
            .Number("bando", "Foge junto quando outro foge a até tantos.", 6, max: 30)
            .Number("ferida_x", "Multiplica o passo dela com metade da vida ou menos.", 0.75, aboveMin: true, max: 1);

        static readonly SheetShape s_hunts = new SheetShape("caca", "Para o bicho que caça para comer: só o que a tabela de lados diz (\"caca\"), uma refeição por dia.")
            .Number("alcance", "Procura presa a até tanto da toca.", 90, aboveMin: true, max: 200)
            .Number("espreita", "Blocos por segundo, chegando devagar.", 1.9, aboveMin: true, max: 30)
            .Number("bote", "Dispara quando chega a tanto dela.", 7, aboveMin: true, max: 30)
            .Number("desiste_em", "Segundos de perseguição.", 18, aboveMin: true, max: 120)
            .Number("descanso", "Segundos até tentar de novo.", 45, aboveMin: true, max: 600)
            .Whole("tentativas", "Quantas perseguições por dia.", 3, min: 1, max: 20)
            .Number("longe_de_gente", "Só escolhe presa a mais que tanto de qualquer pessoa.", 12, max: 60)
            .Number("come_em", "Segundos comendo.", 12, aboveMin: true, max: 120);

        static readonly SheetShape s_trigger = new SheetShape("gatilho", "O que liga a fase.")
            .Number("vida_ate", "A vida (de 0 a 1) em que começa.", required: true, aboveMin: true, max: 1);

        static readonly SheetShape s_phase = new SheetShape("fase", "Muda o lutador no meio da luta. Não volta atrás.")
            .Text("id", "O nome da fase, para o save e o comando.", required: true)
            .Object("gatilho", "Quando começa.", s_trigger, required: true)
            .Bool("uma_vez", "Falso: curado acima do gatilho e ferido de novo, ela acontece outra vez.", true)
            .Text("aviso", "A frase que o jogador lê. {nome} vira o nome do lutador.")
            .Ref("usa", "Um golpe usado na hora.", Strike)
            .Number("recarga_x", "Multiplica as recargas dali em diante.", 1, aboveMin: true);

        static readonly SheetShape s_drop = new SheetShape("queda", "O que fica no chão.")
            .Choice("item", "O nome do item no código.", () => Items, required: true)
            .Whole("n", "Quantos.", 1, min: 1, max: 99);

        static readonly SheetShape s_death = new SheetShape("ao_morrer", "Quando a vida acaba.")
            .Object("queda", "O que fica no chão.", s_drop, list: true);

        static readonly SheetShape s_inherited = new SheetShape("herdado", "Só nas fichas que vieram de antes: repete uma diferença da conta antiga, para a luta não mudar na migração. A fase 7 da BASE-5 apaga estes campos.")
            .Number("defesa_do_alvo", "Bate em gente como se todos tivessem esta defesa (D1).", -1)
            .Number("defesa_do_civil", "O mesmo, só contra quem não luta (D1).", -1)
            .Number("ataque_contra_civil", "O ataque dele em quem não luta (D12).", -1)
            .Bool("ignora_defender_se", "O botão \"Defender-se\" não ajuda contra ele (D9).")
            .Bool("sem_cicatriz", "A defesa da cicatriz não conta contra ele (D10).")
            .Bool("sem_pele_de_pedra", "A poção de pele de pedra não conta contra ele (D15).")
            .Bool("sem_forma", "A forma do Druida não conta na defesa nem na vida (D5).")
            .Choice("milicia", "Como o miliciano entra na conta contra ele (D3).", () => s_counts, "conta")
            .Choice("druida", "Como o Druida em forma de luta entra na conta contra ele (D5).", () => s_counts, "conta")
            .Bool("sem_aposentado", "Lutador aposentado não bate nele (D23).")
            .Bool("cacador_sem_oleo", "O óleo do caçador não vale contra ele.")
            .Bool("conta_como_orc", "O título e a marca contra orcs valem contra ele (D11).")
            .Number("defesa_usada", "A defesa que a conta antiga usava no lugar da escrita (D14).", -1)
            .Number("ataque_contra_animais", "O ataque dele em lobo de guarda, boi e mascote (D12, D14).", -1)
            .Number("defesa_contra_animais", "A defesa dele quando esses batem (D12).", -1);

        static readonly SheetShape s_fighter = new SheetShape("lutador", "Um monstro, orc, bicho ou classe: vida, ataque, defesa, golpes, fases e o que deixa ao morrer.")
            .Text("nome", "O que o jogador lê.", required: true)
            .Ref("lado", "De que lado está.", Side, required: true)
            .Choice("natureza", "De que é feito. O óleo só vale em quem é vivo.", () => s_natures, "vivo")
            .Choice("cerebro", "O código que decide para onde ir e quem atacar.", () => CombatBrains.Names, "parado")
            .Number("vida", "Pontos.", required: true, aboveMin: true)
            .Number("ataque", "Entra na conta: ataque × 2 ÷ (1 + defesa), por segundo.")
            .Number("defesa", "Idem.", required: true)
            .Object("corpo", "O tamanho e o passo.", s_body)
            .Object("territorio", "Para o cérebro de território.", s_ground)
            .Object("presa", "Só em bicho que é caçado.", s_preyed)
            .Object("caca", "Só em bicho que caça.", s_hunts)
            .Numbers("resistencias", "Multiplica o dano de cada elemento (0.5: metade).", () => s_elements)
            .Ref("golpes", "Os golpes que tem. A lista pode ser vazia.", Strike, required: true, list: true)
            .Object("fases", "Mudanças no meio da luta (até 8).", s_phase, list: true)
            .Object("ao_morrer", "O que fica.", s_death)
            .Text("modelo", "O nome do modelo.")
            .Number("porte", "O tamanho do desenho (1: o do modelo).", 1, aboveMin: true, max: 6)
            .Sheets("definicoes", "Os golpes escritos junto com ele.", Strike)
            .Object("herdado", "Só em ficha que veio de antes.", s_inherited);

        static readonly SheetShape s_layer = new SheetShape("camada", "Um pedaço que se soma a um lutador na hora de criar: patente, clã, elmo.")
            .Text("nome", "O que o jogador lê.", required: true)
            .Number("vida_x", "Multiplica a vida.", 1, aboveMin: true)
            .Number("ataque_x", "Multiplica o ataque.", 1)
            .Number("defesa", "Soma à defesa.")
            .Number("porte", "Multiplica o tamanho do desenho.", 1, aboveMin: true, max: 4)
            .Ref("golpes", "Golpes a mais.", Strike, list: true);

        static readonly SheetShape s_state = new SheetShape("estado", "Algo que dura em alguém: veneno, fogo, atordoado.")
            .Text("nome", "O que o jogador lê.", required: true)
            .Number("segundos", "Quanto dura, se o golpe não disser outra coisa.", required: true, aboveMin: true)
            .Choice("soma", "Posto de novo em quem já o tem. renova: fica o prazo mais distante.", () => s_sums, "renova")
            .Number("fracao_por_segundo", "Tira esta parte da vida máxima por segundo.", max: 1)
            .Number("para_em", "Não tira abaixo desta vida (de 0 a 1), e não derruba.", 0.05, max: 1)
            .Choice("elemento", "Para as resistências.", () => s_elements, "fisico")
            .Bool("parado", "Não anda nem bate.");

        static readonly SheetShape s_zone = new SheetShape("area", "Uma área que fica no chão e põe um estado em quem pisa.")
            .Text("nome", "O que o jogador lê.", required: true)
            .Ref("estado", "O que pega em quem pisa.", State, required: true)
            .Number("segundos_do_estado", "Por quanto tempo depois de sair. Zero: o tempo da ficha do estado.")
            .Choice("particula", "Cubinhos que sobem dela.", () => Particles);

        static readonly SheetShape s_size = new SheetShape("tamanho", "O espaço que ocupa quem ainda não tem ficha de lutador (o aldeão, o orc): ninguém fica dentro de ninguém.")
            .Text("nome", "O que o jogador lê.", required: true)
            .Number("raio", "Do meio do corpo ao peito, em blocos.", required: true, aboveMin: true, max: 8)
            .Number("lado", "Do meio do corpo à ponta da mão, em quem anda em pé. Zero: o raio.", max: 8)
            .Number("frente", "Do meio do corpo ao focinho, em quem anda em quatro patas. Zero: o raio.", max: 8);

        static readonly SheetShape s_side = new SheetShape("lado", "Um lado da luta e o que ele faz com os outros.")
            .Text("nome", "O que o jogador lê.", required: true)
            .Choice("padrao", "O que faz com quem não está em trata.", () => s_answers, "ignora")
            .Choices("trata", "O que faz com cada lado. caca: persegue para comer, só com fome.", Side, () => s_answers);

        /// <summary>Quem já existia antes das fichas (BASE-5, 2.2 e 2.3): só estes podem ter o bloco herdado.</summary>
        static readonly HashSet<string> s_fromBefore = new HashSet<string>
        {
            "guarda", "arqueiro", "cavaleiro", "miliciano", "cacador", "druida", "mago", "aldeao", "balista", "catapulta",
            "orc", "escalador", "escavador", "sequestrador", "chefe", "soldado", "lobo", "lobo-das-neves", "urso", "urso-gigante", "javali-de-musgo", "boi", "lobo-de-guarda", "mascote",
            "guardiao", "lagarto", "sapo", "aranha", "afogado", "rastejante", "sentinela", "troll", "elemental-de-gelo", "salamandra", "escaravelho", "elemental-de-fogo", "rubro", "errante",
        };

        public static SheetDomain Domain() => new SheetDomain
        {
            Name = "combate",
            About = "Um lutador junta golpes; um golpe junta uma forma, efeitos e regras de uso. A especificação é specs/BASE-5-combate-por-fichas.md. O que está em `combate/bancada/` só existe para a bancada de depuração.",
            Kinds = new[]
            {
                new SheetKind { Name = Fighter, Paths = new[] { "combate/lutadores/", "combate/bancada/" }, Shape = s_fighter, Inherits = true, NotInherited = new[] { "definicoes", "herdado" }, Check = CheckFighter },
                new SheetKind { Name = Strike, Shape = s_strike, Check = CheckStrike },
                new SheetKind { Name = Layer, Paths = new[] { "combate/camadas/", "combate/bancada/camadas.json" }, Shape = s_layer },
                new SheetKind { Name = State, Paths = new[] { "combate/estados.json" }, Shape = s_state },
                new SheetKind { Name = Zone, Paths = new[] { "combate/areas.json" }, Shape = s_zone },
                new SheetKind { Name = Side, Paths = new[] { "combate/lados.json" }, Shape = s_side },
                new SheetKind { Name = Size, Paths = new[] { "combate/tamanhos.json" }, Shape = s_size },
            },
            Build = Build,
        };

        // ------------------------------------------------------------------ as regras do combate

        /// <summary>Diz se um nome de modelo existe (posto pelo cliente, que é quem desenha; nulo nos testes sem tela).</summary>
        public static Func<string, bool> HasModel;
        /// <summary>Diz se um nome de som existe na pasta de sons.</summary>
        public static Func<string, bool> HasSound = name => UnityEngine.Resources.Load("Sounds/" + name + "_0") != null;

        /// <summary>Um aldeão médio, para dizer o que é golpe forte: Resistência 35 e defesa 1,5.</summary>
        const float MiddlingPoints = 35f * 1.2f, MiddlingDefense = 1.5f;

        /// <summary>A parte da vida de um aldeão médio que o golpe tira, com este ataque.</summary>
        static float ShareTaken(SheetView strike, float attack)
        {
            float most = 0f;
            foreach (SheetView e in strike.List("efeitos"))
                if (e.Node.Get("tipo").Text == "dano")
                    most += e.Num("fracao") > 0f ? e.Num("fracao") : attack * 2f / (1f + (e.Flag("ignora_defesa") ? 0f : MiddlingDefense)) * e.Num("peso") / MiddlingPoints;
            return most;
        }

        static float ReachOf(SheetView strike)
        {
            float to = strike.Sub("quando").Num("alvo_ate");
            if (to > 0f) return to;
            SheetView form = strike.Sub("forma");
            return form.Node.Get("tipo").Text switch
            {
                "corpo-a-corpo" => form.Num("alcance"),
                "cone" or "linha" => form.Num("comprimento"),
                "circulo" => form.Str("centro") == "eu" ? form.Num("raio") : 12f,
                "projetil" => 12f,
                _ => 0f,
            };
        }

        static void CheckStrike(SheetSet set, Sheet s, SheetReport r)
        {
            SheetView v = s.View;
            string form = v.Node.Get("forma").Get("tipo").Text;
            bool warned = v.Has("aviso"), through = v.Flag("continuo");
            if (v.Node.Get("efeitos").Items.Count == 0) r.Error(v.Node.Get("efeitos"), s.Id, "a lista de efeitos está vazia; um golpe precisa fazer alguma coisa");
            if (!through && v.Num("recarga") <= 0f) r.Error(v.Node.Get("recarga") ?? v.Node, s.Id, "sem recarga, o golpe sairia a cada quadro; escreva \"recarga\", ou \"continuo\": true");
            if (through && warned) r.Error(v.Node.Get("aviso"), s.Id, "golpe contínuo não tem aviso");
            if (through && form != "corpo-a-corpo") r.Error(v.Node.Get("forma"), s.Id, "golpe contínuo só existe corpo a corpo");
            if (v.Has("movimento") && form != "linha") r.Error(v.Node.Get("movimento"), s.Id, "só dá para avançar na forma \"linha\"");
            if (v.Has("movimento") && v.Sub("forma").Str("centro") != "eu") r.Error(v.Node.Get("forma"), s.Id, "para avançar, a linha começa em quem golpeia (\"centro\": \"eu\")");
            foreach (SheetView e in v.List("efeitos"))
            {
                string type = e.Node.Get("tipo").Text;
                if (type == "dano" && e.Has("fracao") && e.Has("peso")) r.Error(e.Node, s.Id, "o dano usa \"peso\" ou \"fracao\", não os dois");
                if (type == "dano" && e.Num("fracao") > 0.6f) r.Warn(e.Node.Get("fracao"), s.Id, $"tira {e.Num("fracao") * 100f:0}% da vida num golpe só");
                if (type == "area" && (form == "eu" || form == "corpo-a-corpo")) r.Error(e.Node, s.Id, $"a forma \"{form}\" não tem chão para deixar uma área");
            }
            SheetView when = v.Sub("quando");
            if (when.Num("alvo_ate") > 0f && when.Num("alvo_de") >= when.Num("alvo_ate")) r.Error(v.Node.Get("quando"), s.Id, $"\"alvo_de\" ({when.Num("alvo_de"):0.##}) tem de ser menor que \"alvo_ate\" ({when.Num("alvo_ate"):0.##})");
            if (ReachOf(v) > 40f) r.Warn(v.Node.Get("quando") ?? v.Node, s.Id, $"alcance de {ReachOf(v):0.#} blocos, acima de 40");
            string sound = v.Sub("desenho").Str("som");
            if (sound.Length > 0 && !HasSound(sound)) r.Warn(v.Node.Get("desenho").Get("som"), s.Id, $"não há som \"{sound}\" em Resources/Sounds");
            if (!Used(set, s.Id)) r.Warn(v.Node, s.Id, "nenhum lutador, camada ou fase usa este golpe");
        }

        static bool Used(SheetSet set, string strike)
        {
            foreach (string kind in new[] { Fighter, Layer })
                foreach (Sheet f in set.All(kind))
                {
                    foreach (string g in f.View.Strs("golpes")) if (g == strike) return true;
                    if (kind == Fighter) foreach (SheetView p in f.View.List("fases")) if (p.Str("usa") == strike) return true;
                }
            return false;
        }

        static void CheckFighter(SheetSet set, Sheet s, SheetReport r)
        {
            SheetView v = s.View;
            SheetNode At(string field) => v.Node.Get(field) ?? v.Node;
            if (v.Num("vida") < 1f || v.Num("vida") > 2000f) r.Warn(At("vida"), s.Id, $"vida {v.Num("vida"):0.##}, fora de 1 a 2000");
            if (v.Num("ataque") > 20f) r.Warn(At("ataque"), s.Id, $"ataque {v.Num("ataque"):0.##}, acima de 20");
            if (v.Num("defesa") > 10f) r.Warn(At("defesa"), s.Id, $"defesa {v.Num("defesa"):0.##}, acima de 10");
            if (v.Node.Has("fases") && v.Node.Get("fases").Items.Count > 8) r.Error(At("fases"), s.Id, "mais de 8 fases");
            var phases = new HashSet<string>();
            foreach (SheetView p in v.List("fases")) if (!phases.Add(p.Str("id"))) r.Error(p.Node, s.Id, $"duas fases com o id \"{p.Str("id")}\"");
            string model = v.Str("modelo");
            if (HasModel != null && model.Length > 0 && !HasModel(model)) r.Warn(At("modelo"), s.Id, $"não há modelo \"{model}\"; aparece como um bloco");
            float radius = v.Sub("corpo").Num("raio");
            foreach (string g in v.Strs("golpes"))
            {
                Sheet strike = set.Find(Strike, g);
                float share = ShareTaken(strike.View, v.Num("ataque"));
                if (!strike.View.Has("aviso") && !strike.View.Flag("continuo") && share > 0.3f)
                    r.Warn(At("golpes"), s.Id, $"\"{g}\" tira {share * 100f:0}% da vida de um aldeão médio sem aviso");
                float reach = ReachOf(strike.View);
                if (reach > 0f && reach < radius) r.Warn(At("golpes"), s.Id, $"\"{g}\" alcança {reach:0.##}, menos que o raio do corpo ({radius:0.##})");
            }
            if (v.Str("cerebro") == "territorio" && !v.Has("territorio")) r.Warn(At("cerebro"), s.Id, "cérebro de território sem o campo \"territorio\"; vale o padrão");
            if (s.Own.Has("herdado") && !s_fromBefore.Contains(s.Id)) r.Error(s.Own.Get("herdado"), s.Id, "ficha nova não pode ter o bloco \"herdado\"; ele só repete contas de antes das fichas");
            // Invocar em círculo: ele chama quem o chama.
            var seen = new HashSet<string>();
            var open = new Stack<string>();
            open.Push(s.Id);
            while (open.Count > 0)
                foreach (string next in Summons(set, set.Find(Fighter, open.Pop())))
                {
                    if (next == s.Id) { r.Error(At("golpes"), s.Id, "a invocação volta a ele mesmo; os chamados não teriam fim"); return; }
                    if (seen.Add(next)) open.Push(next);
                }
        }

        static IEnumerable<string> Summons(SheetSet set, Sheet f)
        {
            var strikes = new List<string>(f.View.Strs("golpes"));
            foreach (SheetView p in f.View.List("fases")) if (p.Has("usa")) strikes.Add(p.Str("usa"));
            foreach (string g in strikes)
                foreach (SheetView e in set.Find(Strike, g).View.List("efeitos"))
                    if (e.Node.Get("tipo").Text == "invocar") yield return e.Str("ficha");
        }

        // ------------------------------------------------------------------ em uso

        /// <summary>O blob em uso. Não o guarde de um quadro para o outro: a recarga o troca.</summary>
        public static BlobAssetReference<CombatBlob> Blob { get; private set; }
        /// <summary>As fichas de onde ele veio (para os nomes e os índices).</summary>
        public static SheetSet Set { get; private set; }
        public static int Version => Set?.Version ?? 0;

        /// <summary>Há fichas em uso (carrega na primeira vez).</summary>
        public static bool Ready => SheetLibrary.EnsureLoaded() && Blob.IsCreated;

        /// <summary>O nome que o jogador lê.</summary>
        public static string Name(string kind, ushort index)
        {
            IReadOnlyList<Sheet> l = Set?.All(kind);
            return l != null && index < l.Count ? l[index].View.Str("nome") : "";
        }

        public static string IdOf(string kind, ushort index) => Set?.IdOf(kind, index) ?? "";
        public static ushort IndexOf(string kind, string id) => Set?.IndexOf(kind, id) ?? SheetIds.None;
        public static Sheet Of(string kind, ushort index) => Set != null && index < Set.All(kind).Count ? Set.All(kind)[index] : null;

        static bool s_hooked;

        static Action Build(SheetSet set, SheetReport report)
        {
            BlobAssetReference<CombatBlob> blob = Bake(set);
            int inherited = 0;
            foreach (Sheet f in set.All(Fighter)) inherited += f.Own.Get("herdado")?.Fields.Count ?? 0;
            report.Notes.Add($"{set.All(Fighter).Count} lutadores, {set.All(Strike).Count} golpes, {set.All(State).Count} estados, {set.All(Side).Count} lados; {inherited} campos herdados ainda por apagar");
            return () =>
            {
                BlobAssetReference<CombatBlob> old = Blob;
                Blob = blob;
                Set = set;
                if (old.IsCreated) old.Dispose();
                if (s_hooked) return;
                s_hooked = true;
                AppDomain.CurrentDomain.DomainUnload += (_, _) => { if (Blob.IsCreated) Blob.Dispose(); };
            };
        }

        /// <summary>As fichas em números. Público para os testes.</summary>
        public static BlobAssetReference<CombatBlob> Bake(SheetSet set)
        {
            IReadOnlyList<Sheet> fighters = set.All(Fighter), layers = set.All(Layer), strikes = set.All(Strike), states = set.All(State), zones = set.All(Zone), sides = set.All(Side), sizes = set.All(Size);
            var lists = new List<ushort>();
            var phases = new List<PhaseBlob>();
            var drops = new List<DropBlob>();
            var effects = new List<EffectBlob>();
            ushort Ref(string kind, string id) => string.IsNullOrEmpty(id) ? SheetIds.None : set.IndexOf(kind, id);
            BlobSpan StrikeList(SheetView v)
            {
                var span = new BlobSpan { Start = (ushort)lists.Count };
                foreach (string g in v.Strs("golpes")) lists.Add(Ref(Strike, g));
                span.Count = (ushort)(lists.Count - span.Start);
                return span;
            }

            using var builder = new BlobBuilder(Allocator.Temp);
            ref CombatBlob root = ref builder.ConstructRoot<CombatBlob>();

            BlobBuilderArray<FighterBlob> f = builder.Allocate(ref root.Fighters, fighters.Count);
            for (int i = 0; i < fighters.Count; i++)
            {
                SheetView v = fighters[i].View;
                SheetView body = v.Sub("corpo"), ground = v.Sub("territorio");
                var b = new FighterBlob
                {
                    Side = (byte)Ref(Side, v.Str("lado")), Nature = (Nature)Array.IndexOf(s_natures, v.Str("natureza")), Brain = CombatBrains.Of(v.Str("cerebro")),
                    Health = v.Num("vida"), Attack = v.Num("ataque"), Defense = v.Num("defesa"), Radius = body.Num("raio"), Pace = body.Num("passo"), Calm = body.Num("calmo"), Front = body.Num("frente"), Shape = BodyShape.Of(body.Num("raio"), body.Num("frente"), body.Num("lado")), Run = body.Num("correr"), Breath = body.Num("folego"), FoesNear = ground.Num("feras"), Resist = 1f,
                    TerritoryRadius = ground.Num("raio"), ChaseTo = ground.Num("persegue_ate"), Scale = v.Num("porte"), Strikes = StrikeList(v),
                    Inherited = InheritedOf(v),
                };
                if (v.Has("presa"))
                {
                    SheetView p = v.Sub("presa");
                    b.Prey = new PreyBlob { Sees = p.Num("percebe"), SeesStalker = p.Num("percebe_espreita"), Herd = p.Num("bando"), HurtTimes = p.Num("ferida_x") };
                }
                if (v.Has("caca"))
                {
                    SheetView h = v.Sub("caca");
                    b.Hunt = new HuntBlob { Reach = h.Num("alcance"), Stalk = h.Num("espreita"), Pounce = h.Num("bote"), GivesUp = h.Num("desiste_em"), Rest = h.Num("descanso"), Tries = (byte)h.Int("tentativas"), KeepsFrom = h.Num("longe_de_gente"), Eats = h.Num("come_em") };
                }
                foreach (KeyValuePair<string, SheetNode> r in v.Pairs("resistencias")) b.Resist[Array.IndexOf(s_elements, r.Key)] = (float)r.Value.Number;
                b.Phases.Start = (ushort)phases.Count;
                foreach (SheetView p in v.List("fases"))
                    phases.Add(new PhaseBlob { HealthAt = p.Sub("gatilho").Num("vida_ate"), Once = p.Flag("uma_vez"), Uses = Ref(Strike, p.Str("usa")), CooldownTimes = p.Num("recarga_x") });
                b.Phases.Count = (ushort)(phases.Count - b.Phases.Start);
                b.Drops.Start = (ushort)drops.Count;
                foreach (SheetView d in v.Sub("ao_morrer").List("queda")) drops.Add(new DropBlob { Item = (ushort)(Item)Enum.Parse(typeof(Item), d.Str("item")), Count = (ushort)d.Int("n") });
                b.Drops.Count = (ushort)(drops.Count - b.Drops.Start);
                f[i] = b;
            }

            BlobBuilderArray<LayerBlob> la = builder.Allocate(ref root.Layers, layers.Count);
            for (int i = 0; i < layers.Count; i++)
            {
                SheetView v = layers[i].View;
                la[i] = new LayerBlob { HealthTimes = v.Num("vida_x"), AttackTimes = v.Num("ataque_x"), DefensePlus = v.Num("defesa"), Scale = v.Num("porte"), Strikes = StrikeList(v) };
            }

            BlobBuilderArray<StrikeBlob> st = builder.Allocate(ref root.Strikes, strikes.Count);
            for (int i = 0; i < strikes.Count; i++) st[i] = StrikeOf(strikes[i].View, effects, Ref);

            BlobBuilderArray<StateBlob> es = builder.Allocate(ref root.States, states.Count);
            for (int i = 0; i < states.Count; i++)
            {
                SheetView v = states[i].View;
                es[i] = new StateBlob { Seconds = v.Num("segundos"), SharePerSecond = v.Num("fracao_por_segundo"), StopsAt = v.Num("para_em"), Element = ElementOf(v), Stops = v.Flag("parado") };
            }

            BlobBuilderArray<ZoneBlob> zo = builder.Allocate(ref root.Zones, zones.Count);
            for (int i = 0; i < zones.Count; i++)
            {
                SheetView v = zones[i].View;
                zo[i] = new ZoneBlob { State = Ref(State, v.Str("estado")), StateSeconds = v.Num("segundos_do_estado") };
            }

            root.SideCount = sides.Count;
            BlobBuilderArray<SideAnswer> si = builder.Allocate(ref root.Sides, sides.Count * sides.Count);
            for (int i = 0; i < sides.Count; i++)
            {
                SheetView v = sides[i].View;
                var otherwise = (SideAnswer)Array.IndexOf(s_answers, v.Str("padrao"));
                for (int j = 0; j < sides.Count; j++) si[i * sides.Count + j] = i == j ? SideAnswer.Ignores : otherwise;
                foreach (KeyValuePair<string, SheetNode> p in v.Pairs("trata")) si[i * sides.Count + Ref(Side, p.Key)] = (SideAnswer)Array.IndexOf(s_answers, p.Value.Text);
            }

            BlobBuilderArray<BodyShape> sz = builder.Allocate(ref root.Sizes, sizes.Count);
            for (int i = 0; i < sizes.Count; i++) { SheetView v = sizes[i].View; sz[i] = BodyShape.Of(v.Num("raio"), v.Num("frente"), v.Num("lado")); }

            Copy(builder.Allocate(ref root.StrikeLists, lists.Count), lists);
            Copy(builder.Allocate(ref root.Phases, phases.Count), phases);
            Copy(builder.Allocate(ref root.Drops, drops.Count), drops);
            Copy(builder.Allocate(ref root.Effects, effects.Count), effects);
            return builder.CreateBlobAssetReference<CombatBlob>(Allocator.Persistent);
        }

        static void Copy<T>(BlobBuilderArray<T> to, List<T> from) where T : unmanaged { for (int i = 0; i < from.Count; i++) to[i] = from[i]; }

        static Element ElementOf(SheetView v) => (Element)Array.IndexOf(s_elements, v.Str("elemento"));

        /// <summary>O bloco herdado de uma ficha (nenhum, em ficha nova).</summary>
        public static Inherited InheritedOf(SheetView fighter)
        {
            if (!fighter.Has("herdado")) return Inherited.None;
            SheetView h = fighter.Sub("herdado");
            float Or(string field) => h.Has(field) ? h.Num(field) : -1f;
            return new Inherited
            {
                TargetDefense = Or("defesa_do_alvo"), CivilianDefense = Or("defesa_do_civil"), AttackOnCivilians = Or("ataque_contra_civil"), IgnoresGuarding = h.Flag("ignora_defender_se"), NoScar = h.Flag("sem_cicatriz"),
                NoStoneskin = h.Flag("sem_pele_de_pedra"), NoForm = h.Flag("sem_forma"),
                Militia = (InheritedCount)Array.IndexOf(s_counts, h.Str("milicia")), Druid = (InheritedCount)Array.IndexOf(s_counts, h.Str("druida")),
                NoRetired = h.Flag("sem_aposentado"), HunterWithoutOil = h.Flag("cacador_sem_oleo"), CountsAsOrc = h.Flag("conta_como_orc"),
                DefenseUsed = Or("defesa_usada"), AttackOnAnimals = Or("ataque_contra_animais"), DefenseFromAnimals = Or("defesa_contra_animais"),
            };
        }

        static StrikeBlob StrikeOf(SheetView v, List<EffectBlob> effects, Func<string, string, ushort> Ref)
        {
            SheetView form = v.Sub("forma"), hits = v.Sub("acerta");
            string type = form.Node.Get("tipo").Text;
            var b = new StrikeBlob
            {
                From = v.Sub("quando").Num("alvo_de"), To = ReachOf(v), Warn = v.Has("aviso") ? v.Sub("aviso").Num("segundos") : 0f, Cooldown = v.Num("recarga"), Back = v.Num("recuo"),
                Priority = (byte)v.Int("prioridade"), Continuous = v.Flag("continuo"), Shape = (ShapeKind)Array.FindIndex(s_forms, s => s.Name == type), Count = 1, Height = 3f,
                HitsEveryone = hits.Str("quem") == "todos", WallProtects = hits.Flag("parede_protege"), ShelterProtects = hits.Flag("abrigo_protege"), BumpState = SheetIds.None,
            };
            switch (b.Shape)
            {
                case ShapeKind.Melee:
                    b.Length = form.Num("alcance");
                    break;
                case ShapeKind.Projectile:
                    b.Speed = form.Num("velocidade"); b.Radius = form.Num("raio"); b.Height = form.Num("altura"); b.OverWalls = form.Flag("por_cima"); b.Centre = ShapeCentre.Target;
                    break;
                case ShapeKind.Cone:
                    b.Length = form.Num("comprimento"); b.Height = form.Num("altura"); b.ConeCos = math.cos(math.radians(form.Num("abertura") / 2f));
                    break;
                case ShapeKind.Circle:
                    b.Radius = form.Num("raio"); b.Height = form.Num("altura"); b.Count = (byte)form.Int("quantos"); b.Spread = form.Num("espalhar");
                    b.Centre = (ShapeCentre)Array.IndexOf(s_centres, form.Str("centro"));
                    break;
                case ShapeKind.Line:
                    b.Length = form.Num("comprimento"); b.Width = form.Num("largura"); b.Height = form.Num("altura"); b.Slack = form.Num("folga");
                    b.Centre = (ShapeCentre)Array.IndexOf(s_centres, form.Str("centro"));
                    break;
            }
            if (v.Has("movimento"))
            {
                SheetView move = v.Sub("movimento");
                b.Advance = move.Num("passo");
                if (move.Has("ao_bater")) { b.BumpState = Ref(State, move.Sub("ao_bater").Str("estado")); b.BumpSeconds = move.Sub("ao_bater").Num("segundos"); }
            }
            b.Effects.Start = (ushort)effects.Count;
            foreach (SheetView e in v.List("efeitos"))
            {
                string kind = e.Node.Get("tipo").Text;
                var fx = new EffectBlob { Kind = (EffectKind)Array.FindIndex(s_effects, s => s.Name == kind), Ref = SheetIds.None };
                switch (fx.Kind)
                {
                    case EffectKind.Damage:
                        fx.Weight = e.Num("peso"); fx.Share = e.Num("fracao"); fx.FallsAt = e.Num("cai_em"); fx.Element = ElementOf(e); fx.IgnoresDefense = e.Flag("ignora_defesa");
                        break;
                    case EffectKind.State: fx.Ref = Ref(State, e.Str("estado")); fx.Seconds = e.Num("segundos"); break;
                    case EffectKind.Push: fx.Blocks = e.Num("blocos"); break;
                    case EffectKind.Summon: fx.Ref = Ref(Fighter, e.Str("ficha")); fx.Count = (ushort)e.Int("n"); fx.Blocks = e.Num("raio"); fx.Most = (ushort)e.Int("teto"); break;
                    case EffectKind.Zone: fx.Ref = Ref(Zone, e.Str("area")); fx.Seconds = e.Num("segundos"); fx.Blocks = e.Num("largura"); fx.Most = (ushort)e.Int("teto_de_celulas"); break;
                }
                effects.Add(fx);
            }
            b.Effects.Count = (ushort)(effects.Count - b.Effects.Start);
            return b;
        }
    }
}
