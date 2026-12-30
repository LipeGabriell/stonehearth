using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// O HUD B do guia da interface (prancha hud, specs/GUIA-INTERFACE-ASTRA.md): a barra de dez
    /// estandartes no centro de baixo, pendurados numa haste; o resumo da vila no canto de cima à
    /// esquerda; o relógio, o clima e a velocidade à direita, com a previsão, o corte da vista e a
    /// pilha de alertas reabríveis embaixo; e o menu de cada comando num tecido único com a ponta
    /// no estandarte que o abriu, sempre para cima e cabendo entre o HUD e a barra.
    /// Tudo é montado uma vez; o que muda depois é texto e o estandarte ativo.
    /// </summary>
    public partial class GameUI
    {
        /// <summary>Onde termina o HUD de cima e onde começa a barra (px do painel): janelas, menus
        /// e fichas ficam entre as duas.</summary>
        public const float TopoLivre = 92f, BaseLivre = 170f;

        readonly Dictionary<string, Cozy.Estandarte> _estandartes = new Dictionary<string, Cozy.Estandarte>();
        Cozy.PainelTecido _pano;
        string _estandarteAtivo;

        /// <summary>Testes e capturas: o estandarte de um comando e o menu de tecido.</summary>
        public Cozy.Estandarte EstandarteDe(string id) => _estandartes.TryGetValue(id, out Cozy.Estandarte e) ? e : null;
        public Cozy.PainelTecido PainelDoMenu => _pano;
        public string EstandarteAtivo => _estandarteAtivo;

        // ------------------------------------------------------------------ a barra

        /// <summary>Os dez estandartes na ordem da prancha, na haste; cada um abre o que o botão
        /// da barra antiga abria (OnCommand), com o mesmo atalho no tooltip.</summary>
        VisualElement BuildBarraB()
        {
            var barra = Cozy.Row(0);
            barra.style.marginBottom = 0;
            barra.style.alignItems = Align.FlexStart;
            barra.style.flexShrink = 0;
            barra.pickingMode = PickingMode.Ignore;
            Cozy.Haste(barra);
            for (int i = 0; i < Commands.Length; i++)
            {
                Command command = Commands[i];
                var familia = (Cozy.Familia)i;
                Cozy.Estandarte e = null;
                e = new Cozy.Estandarte(command.Label, Cozy.IconeFamilia(familia), Cozy.Tecido(familia), Cozy.Orla(familia), () =>
                {
                    if (!e.EstaDisponivel)
                    {
                        if (ToolController.Instance != null && e.Motivo != null) ToolController.Instance.Message = e.Motivo;
                        return;
                    }
                    OnCommand(command.Id);
                });
                if (i > 0) e.style.marginLeft = 3;
                GameAction shortcut = command.Key;
                string label = command.Label;
                e.tooltip = $"{label} ({KeyBindings.Label(shortcut)})";
                // A tecla pode ter mudado (Pausa › Atalhos): o tooltip a lê de novo ao passar o mouse.
                e.RegisterCallback<MouseEnterEvent>(_ => e.tooltip = e.EstaDisponivel ? $"{label} ({KeyBindings.Label(shortcut)})" : e.Motivo ?? label);
                e.name = "bar-" + command.Id;
                _barButtons[command.Id] = e;
                _estandartes[command.Id] = e;
                barra.Add(e);
            }
            return barra;
        }

        /// <summary>Um destaque só: o submenu aberto; senão a janela aberta; senão a ferramenta na mão.</summary>
        void AtualizarEstandartes(ToolController tools)
        {
            string ativo = null;
            if (_submenu != null && _submenu.style.display == DisplayStyle.Flex && !string.IsNullOrEmpty(_submenuKind)) ativo = _submenuKind;
            else if (WindowOpen)
                ativo = _windowKind switch
                {
                    "cidade" => _windowTab == "Vizinhos" ? "vizinhos" : _windowTab == "Diário" ? "diario" : "cidade",
                    "moradores" or "ficha" => "moradores",
                    "oficina" => "oficios",
                    "acampamento" => "defesa",
                    _ => null,
                };
            else if (tools != null)
                ativo = tools.Current switch
                {
                    Tool.House or Tool.Ladder => "construir",
                    Tool.Place => "colocar",
                    Tool.Chop or Tool.Forage or Tool.Mine => "colher",
                    Tool.Stockpile or Tool.Field or Tool.Pasture or Tool.Coop => "zonas",
                    Tool.Rally or Tool.Lookout => "defesa",
                    _ => null,
                };
            if (ativo == _estandarteAtivo) return;
            _estandarteAtivo = ativo;
            foreach (var pair in _estandartes) pair.Value.Ativo = pair.Key == ativo;
        }

        // ------------------------------------------------------------------ o menu de tecido

        /// <summary>O tecido onde os submenus se desenham (é o <c>_submenu</c>).</summary>
        VisualElement BuildPano()
        {
            _pano = new Cozy.PainelTecido { name = "menu-tecido" };
            _pano.style.display = DisplayStyle.None;
            _pano.style.marginBottom = 14;
            _pano.style.maxWidth = Length.Percent(98);
            // A altura que cabe entre o HUD de cima e a barra (o resto rola por dentro).
            _hud.RegisterCallback<GeometryChangedEvent>(_ =>
            {
                float h = _hud.layout.height;
                if (!float.IsNaN(h) && h > 0f) _pano.style.maxHeight = Mathf.Max(220f, h - TopoLivre - BaseLivre - 10f);
            });
            return _pano;
        }

        /// <summary>Abre ou fecha um submenu e acerta o tecido: vazio (o menu Colocar vai à esquerda)
        /// ele some e deixa o clique passar; aberto, a ponta vai ao estandarte do comando.</summary>
        void ToggleSubmenu(string kind)
        {
            ToggleSubmenuConteudo(kind);
            AjustarPano();
        }

        void AjustarPano()
        {
            if (_pano == null) return;
            bool aberto = _pano.style.display == DisplayStyle.Flex && _pano.childCount > 0;
            _pano.style.visibility = aberto ? Visibility.Visible : Visibility.Hidden;
            _pano.pickingMode = aberto ? PickingMode.Position : PickingMode.Ignore;
            if (aberto) _pano.Rolagem.scrollOffset = Vector2.zero;
            if (aberto && _submenuKind != null && _estandartes.TryGetValue(_submenuKind, out Cozy.Estandarte alvo)) _pano.ApontarPara(alvo);
            _refresh = 0f;
        }

        /// <summary>Ofícios (prancha oficios-menu): as profissões que têm receitas, quantos aldeões
        /// há em cada uma; sem profissional, apagada (ainda abre as receitas). Um clique abre a
        /// janela de ofícios daquela profissão (o que a faixa antiga fazia).</summary>
        void OficiosMenu()
        {
            EntityManager em = Em;
            var contagem = new Dictionary<Profession, int>();
            using (var q = em.CreateEntityQuery(typeof(Villager)))
            using (var all = q.ToComponentDataArray<Villager>(Allocator.Temp))
                foreach (Villager v in all)
                    if (!v.IsTrader && !v.Retired) contagem[v.Profession] = (contagem.TryGetValue(v.Profession, out int n) ? n : 0) + 1;
            var profissoes = new List<Profession>();
            foreach (var recipe in Recipes.All)
                if (!profissoes.Contains(recipe.Profession)) profissoes.Add(recipe.Profession);
            int disponiveis = 0;
            foreach (Profession p in profissoes) if (contagem.ContainsKey(p)) disponiveis++;

            var corpo = Cozy.Column();
            corpo.style.width = 900;
            var head = Cozy.Row(0);
            head.style.marginBottom = 12;
            head.style.paddingLeft = head.style.paddingRight = 12;
            Label titulo = Cozy.Heading("Ofícios", 26f, Cozy.Hex(0xFFE095));
            titulo.style.flexGrow = 1;
            head.Add(titulo);
            head.Add(Cozy.Txt($"{disponiveis} de {profissoes.Count} disponíveis", 15f, Cozy.CremeSuave));
            corpo.Add(head);
            var grade = Cozy.Row(0);
            grade.style.flexWrap = Wrap.Wrap;
            grade.style.marginBottom = 0;
            bool janela = WindowOpen && _windowKind == "oficina";
            for (int i = 0; i < profissoes.Count; i++)
            {
                Profession job = profissoes[i];
                int n = contagem.TryGetValue(job, out int c) ? c : 0;
                string estado = n == 0 ? "Sem profissional" : n == 1 ? "1 aldeão" : $"{n} aldeões";
                VisualElement entrada = Cozy.EntradaTecido(Cozy.ProfessionIcon(job, 44f), Professions.Name(job), estado,
                    janela && _craftFilter == job, n == 0, () =>
                    {
                        _stationFilter = null;
                        _craftFilter = job;
                        _ordersBlocked = false;
                        _recipeSearch = "";
                        OpenWindow("oficina", "Receitas");
                    }, Professions.Name(job));
                entrada.name = "trade-pick-" + job;
                entrada.style.width = 217;
                entrada.style.marginRight = i % 4 == 3 ? 0 : 9;
                entrada.style.marginBottom = 4;
                grade.Add(entrada);
            }
            corpo.Add(grade);
            _submenu.Add(corpo);
        }

        // ------------------------------------------------------------------ o canto de cima

        /// <summary>
        /// Em cima à esquerda, o resumo da vila (o nome abre a vila; moradores, ânimo, comida,
        /// moedas). À direita, o relógio (o dia e a hora, a estação; um clique abre a pausa) com a
        /// velocidade; sob ele a previsão, o corte da vista, a pilha de alertas e os itens fixados;
        /// à esquerda dele o botão do que está travando.
        /// </summary>
        void BuildClock()
        {
            var bar = Cozy.PainelHud(Cozy.Row(0), 14f, 8f);
            bar.name = "resumo-vila";
            bar.style.position = Position.Absolute;
            bar.style.top = 16;
            bar.style.left = 24;
            bar.style.maxWidth = Length.Percent(42);
            bar.style.marginBottom = 0;
            bar.Add(Cozy.Icone("flag", 32f));
            _villageName = Cozy.Heading("", 22f);
            _villageName.style.marginLeft = 10;
            _villageName.style.marginRight = 14;
            _villageName.style.flexShrink = 1;
            _villageName.style.overflow = Overflow.Hidden;
            _villageName.style.textOverflow = TextOverflow.Ellipsis;
            _villageName.pickingMode = PickingMode.Position;
            _villageName.tooltip = "Ver estandarte e fogueira";
            _villageName.RegisterCallback<ClickEvent>(_ => OpenVillage());
            bar.Add(_villageName);
            _people = Contador(bar, Cozy.Icone("people", 32f), "Moradores");
            _mood = Contador(bar, Cozy.Icon(MoodIcon(MoodLevel.Content), MoodColor(MoodLevel.Content), 26f), "Ânimo médio");
            _food = Contador(bar, Cozy.Icone("bread", 32f), "Comida no estoque");
            _coins = Contador(bar, Cozy.Icone("coins", 32f), "Moedas");
            _hud.Add(bar);

            var topRight = Cozy.Row(0);
            topRight.style.position = Position.Absolute;
            topRight.style.top = 16;
            topRight.style.right = 24;
            topRight.style.alignItems = Align.FlexStart;
            topRight.pickingMode = PickingMode.Ignore;
            VisualElement stuck = BuildStuckButton();
            stuck.style.marginRight = 12;
            topRight.Add(stuck);
            var column = Cozy.Column();
            column.style.alignItems = Align.FlexEnd;
            column.pickingMode = PickingMode.Ignore;
            topRight.Add(column);

            var clock = Cozy.PainelHud(Cozy.Row(0), 14f, 8f);
            clock.name = "relogio";
            clock.style.marginBottom = 0;
            var tempo = Cozy.Row(0);
            tempo.style.marginBottom = 0;
            tempo.pickingMode = PickingMode.Position;
            tempo.tooltip = "Clique para o menu (Esc)";
            tempo.RegisterCallback<ClickEvent>(_ => TogglePause());
            _clockGlyph = new VisualElement { pickingMode = PickingMode.Ignore };
            tempo.Add(_clockGlyph);
            var linhas = Cozy.Column();
            linhas.style.marginLeft = 10;
            linhas.pickingMode = PickingMode.Ignore;
            _clock = Cozy.Txt("", 17f, Cozy.Creme);
            _clock.pickingMode = PickingMode.Position;
            linhas.Add(_clock);
            _clockDay = Cozy.Txt("", 14f, Cozy.CremeSuave);
            _clockDay.pickingMode = PickingMode.Ignore;
            linhas.Add(_clockDay);
            tempo.Add(linhas);
            clock.Add(tempo);
            // A velocidade junto do relógio: pausa, ½, 1×, 2×, 3× (as teclas de sempre).
            var speed = Cozy.Row(0);
            speed.style.marginLeft = 14;
            speed.style.marginBottom = 0;
            string[] labels = { "", "½", "1×", "2×", "3×" };
            string[] names = { "Pausa", "0,5×", "1×", "2×", "3×" };
            float[] scales = { 0f, 0.5f, 1f, 2f, 3f };
            for (int i = 0; i < labels.Length; i++)
            {
                float s = scales[i];
                Button b = Cozy.Button(labels[i], () => SetSpeed(s), null, 15f);
                b.style.minWidth = 40;
                b.style.height = 36;
                b.style.marginLeft = b.style.marginRight = 3;
                b.style.paddingLeft = b.style.paddingRight = 6;
                b.tooltip = $"Velocidade: {names[i]} ({i + 1})";
                b.name = "velocidade-" + i;
                if (i == 0) b.Add(PauseBars());
                _speedButtons.Add(b);
                speed.Add(b);
            }
            clock.Add(speed);
            column.Add(clock);

            // Sob ele (H2-5, Tempo C): os próximos dias em ícones e a Secura.
            _forecast = Cozy.PainelHud(Cozy.Row(0), 10f, 4f);
            _forecast.style.marginTop = 6;
            _forecast.style.marginBottom = 0;
            _forecastIcons = Cozy.Row(0);
            _forecastIcons.style.marginBottom = 0;
            _forecastIcons.pickingMode = PickingMode.Ignore;
            _forecast.Add(_forecastIcons);
            var split = new VisualElement { pickingMode = PickingMode.Ignore };
            split.style.width = 2;
            split.style.height = 20;
            split.style.marginLeft = split.style.marginRight = 8;
            split.style.backgroundColor = Cozy.Linha;
            _forecast.Add(split);
            _forecast.Add(Cozy.Icon("icons/gota", Cozy.Ceu, 20f));
            _dryness = Cozy.Txt("", 14f, Cozy.Mel);
            _dryness.style.marginLeft = 6;
            _dryness.pickingMode = PickingMode.Ignore;
            _forecast.Add(_dryness);
            column.Add(_forecast);
            _colunaDoRelogio = column;

            // O corte da vista (o subterrâneo), que ficava no canto de baixo.
            var layers = Cozy.PainelHud(Cozy.Row(0), 8f, 3f);
            layers.style.marginTop = 6;
            layers.style.marginBottom = 0;
            layers.Add(Cozy.Icon("icons/layers", Cozy.Mel, 18f));
            Button down = Cozy.Button("", () => Rig?.StepLayer(-1), null, 12f);
            SetaDesenhada(down, false);
            _layerLabel = Cozy.Txt("Superfície", 13f, Cozy.Creme);
            _layerLabel.style.width = 112;
            _layerLabel.style.unityTextAlign = TextAnchor.MiddleCenter;
            Button up = Cozy.Button("", () => Rig?.StepLayer(+1), null, 12f);
            SetaDesenhada(up, true);
            Button surface = Cozy.Button("Voltar", () => Rig?.ToSurface(), Cozy.CreamDark, 11f);
            down.tooltip = "Descer uma camada e ver o subterrâneo ([, Page Down ou Ctrl + roda)";
            up.tooltip = "Subir uma camada (], Page Up ou Ctrl + roda)";
            surface.tooltip = "Voltar à superfície (Home)";
            layers.tooltip = "Corte da vista: o que ninguém explorou aparece como rocha escura.";
            layers.Add(down);
            layers.Add(_layerLabel);
            layers.Add(up);
            layers.Add(surface);
            column.Add(layers);

            _alertas = Cozy.Column();
            _alertas.name = "alertas";
            _alertas.style.alignItems = Align.FlexEnd;
            _alertas.pickingMode = PickingMode.Ignore;
            column.Add(_alertas);

            _tracker = Cozy.PainelHud(Cozy.Column(), 8f, 4f);
            _tracker.style.marginTop = 6;
            _tracker.style.minWidth = 150;
            column.Add(_tracker);
            _pins = ItemPins.Parse(PlayerPrefs.GetString(PinsKey, ""));
            RebuildTracker();
            _hud.Add(topRight);
        }

        /// <summary>A seta do botão, desenhada: a de texto não existe na fonte do jogo e, sem a fonte de reserva do sistema, saía um quadrado vazio.</summary>
        static void SetaDesenhada(Button b, bool cima)
        {
            b.style.alignItems = Align.Center;
            b.style.justifyContent = Justify.Center;
            b.style.minWidth = 34;
            b.style.minHeight = 28;
            b.Add(Cozy.Simbolo(cima ? Cozy.Sinal.Cima : Cozy.Sinal.Baixo, Cozy.Creme, 14f));
        }

        /// <summary>As duas barras da pausa, desenhadas: o símbolo de texto não existe nas fontes do jogo, e quando a
        /// fonte de reserva do sistema falhava o botão saía vazio.</summary>
        static VisualElement PauseBars()
        {
            var bars = new VisualElement { name = "barras-da-pausa", pickingMode = PickingMode.Ignore };
            bars.style.flexDirection = FlexDirection.Row;
            bars.style.justifyContent = Justify.Center;
            bars.style.alignSelf = Align.Center;
            for (int i = 0; i < 2; i++)
            {
                var bar = new VisualElement { pickingMode = PickingMode.Ignore };
                bar.style.width = 5;
                bar.style.height = 14;
                bar.style.marginLeft = bar.style.marginRight = 2;
                bar.style.backgroundColor = Cozy.Creme;
                bars.Add(bar);
            }
            return bars;
        }

        /// <summary>Um número do resumo: o ícone e o valor (o tooltip diz o que é).</summary>
        static Label Contador(VisualElement bar, VisualElement icone, string dica)
        {
            var slot = Cozy.Row(0);
            slot.style.marginBottom = 0;
            slot.style.marginRight = 13;
            slot.style.flexShrink = 0;
            slot.tooltip = dica;
            slot.pickingMode = PickingMode.Position;
            slot.Add(icone);
            Label value = Cozy.Txt("", 17f, Cozy.Creme);
            value.style.marginLeft = 6;
            value.pickingMode = PickingMode.Ignore;
            slot.Add(value);
            bar.Add(slot);
            return value;
        }

        /// <summary>O canto de baixo à direita ficou só para o que a barra não cobre: o corte da
        /// vista e a velocidade foram para junto do relógio (BuildClock).</summary>
        void BuildViewControls() { }

        // ------------------------------------------------------------------ alertas

        struct Alerta
        {
            public string Chave, Icone, Titulo;
            public bool Perigo;
            public double Ate;
            public System.Action Abrir;
            /// <summary>O botão do alerta (null: o clique na linha faz tudo) e o texto inteiro, sem corte.</summary>
            public string Botao;
        }

        VisualElement _alertas;
        readonly List<Alerta> _listaAlertas = new List<Alerta>();
        const int MaxAlertas = 5;

        /// <summary>As chaves dos alertas na pilha (testes).</summary>
        public IEnumerable<string> ChavesAlertas { get { foreach (Alerta a in _listaAlertas) yield return a.Chave; } }

        /// <summary>
        /// Guarda um alerta na pilha sob o relógio: um clique o reabre. A mesma chave não entra
        /// duas vezes (só renova). O alerta sai quando o tempo do jogo passa de <paramref name="ate"/>
        /// ou com <see cref="TirarAlerta"/>. Não pausa nem decide nada: quem pausa é quem o mostra.
        /// </summary>
        /// <param name="botao">O que o clique faz, escrito num botão ao pé do alerta (a linha ganha altura e o
        /// texto não é cortado).</param>
        public void Alertar(string chave, string icone, string titulo, bool perigo, double ate, System.Action abrir, string botao = null)
        {
            var novo = new Alerta { Chave = chave, Icone = icone, Titulo = titulo, Perigo = perigo, Ate = ate, Abrir = abrir, Botao = botao };
            int i = _listaAlertas.FindIndex(a => a.Chave == chave);
            if (i >= 0) _listaAlertas[i] = novo;
            else
            {
                _listaAlertas.Insert(0, novo);
                if (_listaAlertas.Count > MaxAlertas) _listaAlertas.RemoveAt(_listaAlertas.Count - 1);
            }
            RedesenharAlertas();
        }

        public void TirarAlerta(string chave)
        {
            if (_listaAlertas.RemoveAll(a => a.Chave == chave) > 0) RedesenharAlertas();
        }

        /// <summary>A cada atualização do HUD (não por quadro): tira os que venceram.</summary>
        void VencerAlertas()
        {
            if (_listaAlertas.Count == 0) return;
            double agora = Em.GetComponentData<WorldTime>(Colony.Ensure(Em)).Seconds;
            if (_listaAlertas.RemoveAll(a => a.Ate > 0 && agora > a.Ate) > 0) RedesenharAlertas();
        }

        void RedesenharAlertas()
        {
            if (_alertas == null) return;
            _alertas.Clear();
            foreach (Alerta a in _listaAlertas)
            {
                Alerta alerta = a;
                var linha = Cozy.PainelHud(Cozy.Row(0), 8f, 3f);
                linha.name = "alerta-" + a.Chave;
                linha.style.marginTop = 6;
                linha.style.marginBottom = 0;
                linha.style.width = 300;
                if (a.Perigo)
                {
                    linha.style.backgroundColor = Cozy.Hex(0x7B2723);
                    Cozy.BrilhoInterno(linha, Cozy.Hex(0xE97365), 3f);
                }
                linha.Add(Cozy.Icone(a.Icone ?? (a.Perigo ? "aviso" : "notepad"), 28f));
                Label t = Cozy.Txt(a.Titulo, 14f, Cozy.Creme);
                t.style.marginLeft = 8;
                t.style.flexGrow = 1;
                t.style.flexShrink = 1;
                t.style.overflow = Overflow.Hidden;
                t.style.textOverflow = TextOverflow.Ellipsis;
                t.pickingMode = PickingMode.Ignore;
                if (a.Botao != null)
                {
                    t.style.whiteSpace = WhiteSpace.Normal;
                    t.style.textOverflow = TextOverflow.Clip;
                    var corpo = Cozy.Column();
                    corpo.style.flexGrow = 1;
                    corpo.style.flexShrink = 1;
                    corpo.Add(t);
                    Button botao = Cozy.Btn(a.Botao, () => alerta.Abrir?.Invoke(), Cozy.BtnKind.Primary, small: true);
                    botao.name = "alerta-botao-" + a.Chave;
                    botao.style.alignSelf = Align.FlexStart;
                    botao.style.marginLeft = 8;
                    botao.style.marginTop = 6;
                    botao.RegisterCallback<ClickEvent>(e => e.StopPropagation());
                    corpo.Add(botao);
                    linha.Add(corpo);
                    _alertas.Add(linha);
                    linha.RegisterCallback<ClickEvent>(_ => { Sounds.Ui("open", 0.3f); alerta.Abrir?.Invoke(); });
                    continue;
                }
                linha.Add(t);
                linha.Add(Cozy.Txt("›", 18f, Cozy.Mel));
                linha.tooltip = a.Titulo + "\nClique para reabrir.";
                linha.RegisterCallback<ClickEvent>(_ => { Sounds.Ui("open", 0.3f); alerta.Abrir?.Invoke(); });
                _alertas.Add(linha);
            }
        }
    }
}
