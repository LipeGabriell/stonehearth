using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// A linguagem visual do guia do Astra (specs/GUIA-INTERFACE-ASTRA.md, specs/interface/padroes.json):
    /// os tokens que faltavam ao tema e os componentes comuns da família Base (referências hud e
    /// oficios-menu): ícones da interface por chave, a linha clara por dentro das molduras, o
    /// estandarte da barra, a haste, o painel de tecido com ponta, o cabeçalho de janela, a aba,
    /// a linha de custo, o cartão, o seletor, a tabela e a ficha lateral. Os próximos lotes montam
    /// as telas com estas peças; nada aqui guarda estado do jogo nem redesenha por quadro.
    /// </summary>
    public static partial class Cozy
    {
        // ------------------------------------------------------------------ tokens do guia

        /// <summary>O contorno escuro de tudo (padroes.cores.contorno).</summary>
        public static readonly Color Contorno = Hex(0x241912);
        /// <summary>O fundo das seções e janelas (o corpo de madeira das pranchas).</summary>
        public static readonly Color Secao = Hex(0x543D31);
        /// <summary>A linha clara por dentro da moldura de uma seção.</summary>
        public static readonly Color Brilho = Hex(0xA47549);
        /// <summary>Os painéis do HUD (resumo da vila, relógio, alertas): fundo, contorno e linha clara.</summary>
        public static readonly Color HudFundo = Hex(0x412E24);
        public static readonly Color HudContorno = Hex(0x231914);
        public static readonly Color HudBrilho = Hex(0xA97B4C);
        /// <summary>O cabeçalho de uma janela e a linha sob ele.</summary>
        public static readonly Color CabecalhoFundo = Hex(0x30251F);
        public static readonly Color CabecalhoLinha = Hex(0x211712);
        /// <summary>Botões: contorno e linha clara (o corpo é <see cref="MadeiraClara"/>).</summary>
        public static readonly Color BotaoContorno = Hex(0x291C17);
        public static readonly Color BotaoBrilho = Hex(0x966944);
        /// <summary>O escolhido: mel claro, a linha mais clara, a tinta escura sobre ele.</summary>
        public static readonly Color Selecao = Hex(0xFFCB61);
        public static readonly Color SelecaoBrilho = Hex(0xFFE2A1);
        public static readonly Color SelecaoTinta = Hex(0x3E291E);
        /// <summary>A célula escolhida numa grade (moldura mel sobre madeira).</summary>
        public static readonly Color CelulaEscolhida = Hex(0x64482E);
        public static readonly Color CelulaBrilho = Hex(0xA97538);
        /// <summary>A linha clara dos cartões (o fundo deles é <see cref="Fundo"/>).</summary>
        public static readonly Color CartaoBrilho = Hex(0x79563C);
        /// <summary>Rótulos em maiúsculas (cabeçalhos de coluna, grupos).</summary>
        public static readonly Color Rotulo = Hex(0xE8BF86);
        /// <summary>A linha entre as linhas de uma lista ou tabela.</summary>
        public static readonly Color Linha = Hex(0x674D3C);
        /// <summary>Ganho e falta (padroes: ganho, falta); o estado vai também em texto ou símbolo.</summary>
        public static Color Ganho => Broto;
        public static Color Falta => Telha;

        /// <summary>Tamanhos do guia (padroes.componentes), em pixels do painel.</summary>
        public const float BordaJanela = 4f, EspacoJanela = 12f, PaddingJanela = 16f;
        public const float AlturaCabecalho = 63f, TituloCabecalho = 27f;
        public const float LarguraFichaLateral = 510f;
        public const float TextoCorpo = 18f, TextoBotao = 16f, TextoAuxiliar = 15f;

        static Font s_heavy;
        /// <summary>Nunito ExtraBold: os nomes dos estandartes.</summary>
        public static Font HeavyFont => s_heavy != null ? s_heavy : (s_heavy = Resources.Load<Font>("Fonts/Nunito-ExtraBold"));

        // ------------------------------------------------------------------ famílias da barra

        /// <summary>Os dez comandos da barra, na ordem da prancha hud (padroes.barra.ordem).</summary>
        public enum Familia { Cidade, Moradores, Construir, Colocar, Colher, Zonas, Oficios, Defesa, Vizinhos, Diario }

        static readonly int[] s_tecidos = { 0x297878, 0x297878, 0xA74C2B, 0xA74C2B, 0x527139, 0x527139, 0xA36D26, 0x9E3940, 0x48578C, 0x48578C };
        static readonly int[] s_orlas = { 0x63B5A3, 0x63B5A3, 0xEE9552, 0xEE9552, 0x94B558, 0x94B558, 0xFFCA61, 0xE97365, 0x889BD9, 0x889BD9 };
        static readonly string[] s_iconesFamilia = { "flag", "people", "house", "chair", "harvest", "farm", "hammer", "sword", "church", "book" };

        /// <summary>A cor do tecido de uma família (identifica a família em toda a interface).</summary>
        public static Color Tecido(Familia f) => Hex(s_tecidos[(int)f]);
        /// <summary>A orla clara do tecido.</summary>
        public static Color Orla(Familia f) => Hex(s_orlas[(int)f]);
        /// <summary>A chave do ícone da família em Sprites/icones (hammer é o serrote de Ofícios,
        /// sword o escudo de Defesa, church as placas de Vizinhos: chaves de contexto).</summary>
        public static string IconeFamilia(Familia f) => s_iconesFamilia[(int)f];

        // ------------------------------------------------------------------ ícones da interface

        /// <summary>Um ícone pixel art da interface (Sprites/icones/{chave}.png, 36 × 36, filtro
        /// Point): 36 ou 72 px onde couber. Sem tinta: o desenho é o que ele é. A chave é de
        /// contexto, não um sprite global (uma espada no inventário continua espada).</summary>
        public static VisualElement Icone(string chave, float tamanho = 36f)
        {
            var e = new VisualElement { pickingMode = PickingMode.Ignore };
            e.style.width = e.style.height = tamanho;
            e.style.flexShrink = 0;
            Texture2D t = Sprite("icones/" + chave);
            if (t != null) e.style.backgroundImage = new StyleBackground(t);
            else Border(e, Contorno, 2f);
            return e;
        }

        /// <summary>Um ícone por caminho: "icones/x" é do guia; o resto segue <see cref="Icon"/>.</summary>
        public static VisualElement IconeOu(string caminho, Color tinta, float tamanho)
        {
            if (caminho != null && caminho.StartsWith("icones/")) return Icone(caminho.Substring(7), tamanho);
            return Icon(caminho, tinta, tamanho);
        }

        // ------------------------------------------------------------------ desenho

        static void Ret(Painter2D p, float x, float y, float w, float h, Color c)
        {
            if (w <= 0f || h <= 0f) return;
            p.fillColor = c;
            p.BeginPath();
            p.MoveTo(new Vector2(x, y));
            p.LineTo(new Vector2(x + w, y));
            p.LineTo(new Vector2(x + w, y + h));
            p.LineTo(new Vector2(x, y + h));
            p.ClosePath();
            p.Fill();
        }

        static void Poligono(Painter2D p, Color c, params Vector2[] pontos)
        {
            p.fillColor = c;
            p.BeginPath();
            p.MoveTo(pontos[0]);
            for (int i = 1; i < pontos.Length; i++) p.LineTo(pontos[i]);
            p.ClosePath();
            p.Fill();
        }

        /// <summary>Um quadro de espessura t dentro do retângulo.</summary>
        static void Quadro(Painter2D p, float x, float y, float w, float h, float t, Color c)
        {
            Ret(p, x, y, w, t, c);
            Ret(p, x, y + h - t, w, t, c);
            Ret(p, x, y + t, t, h - 2f * t, c);
            Ret(p, x + w - t, y + t, t, h - 2f * t, c);
        }

        sealed class BrilhoInfo
        {
            public Color? Cor;
            public float Espessura;
        }

        static readonly ConditionalWeakTable<VisualElement, BrilhoInfo> s_brilhos = new ConditionalWeakTable<VisualElement, BrilhoInfo>();

        /// <summary>A linha clara por dentro da moldura (o "inset" das pranchas), desenhada a cada
        /// repintura do elemento, sob os filhos. Sem cor, ela sai do fundo do elemento (o botão que
        /// muda de fundo ao passar o mouse leva a linha junto).</summary>
        public static void BrilhoInterno(VisualElement e, Color? cor = null, float espessura = 2f)
        {
            if (s_brilhos.TryGetValue(e, out BrilhoInfo info))
            {
                info.Cor = cor;
                info.Espessura = espessura;
                e.MarkDirtyRepaint();
                return;
            }
            info = new BrilhoInfo { Cor = cor, Espessura = espessura };
            s_brilhos.Add(e, info);
            e.generateVisualContent += ctx =>
            {
                float w = e.layout.width, h = e.layout.height;
                if (float.IsNaN(w) || w <= 0f || info.Espessura <= 0f) return;
                IResolvedStyle s = e.resolvedStyle;
                Color c = info.Cor ?? BrilhoDe(s.backgroundColor);
                if (c.a <= 0f) return;
                float l = s.borderLeftWidth, r = s.borderRightWidth, t = s.borderTopWidth, b = s.borderBottomWidth;
                Quadro(ctx.painter2D, l, t, w - l - r, h - t - b, info.Espessura, c);
            };
            e.MarkDirtyRepaint();
        }

        /// <summary>A linha clara de um fundo: mais clara num fundo claro, mais quente num escuro.</summary>
        public static Color BrilhoDe(Color fundo)
        {
            if (fundo.a <= 0.01f) return new Color(0, 0, 0, 0);
            float lum = 0.2126f * fundo.r + 0.7152f * fundo.g + 0.0722f * fundo.b;
            Color c = lum > 0.5f ? Color.Lerp(fundo, Color.white, 0.4f) : new Color(Mathf.Min(1f, fundo.r * 1.3f), Mathf.Min(1f, fundo.g * 1.3f), Mathf.Min(1f, fundo.b * 1.3f), 1f);
            c.a = fundo.a;
            return c;
        }

        /// <summary>A moldura de uma seção do guia: contorno de 4 px, a linha clara de 3 px por
        /// dentro, fundo de madeira (padroes.componentes.janela).</summary>
        public static T Moldura4<T>(T e, Color? fundo = null, Color? contorno = null, Color? brilho = null, float borda = BordaJanela, float linha = 3f) where T : VisualElement
        {
            e.style.backgroundColor = fundo ?? Secao;
            Border(e, contorno ?? Contorno, borda);
            BrilhoInterno(e, brilho ?? Brilho, linha);
            return e;
        }

        /// <summary>Um painel do HUD (resumo da vila, relógio, alertas): o fundo escuro, contorno de
        /// 4 px, a linha clara de 3 px por dentro.</summary>
        public static T PainelHud<T>(T e, float padX = 17f, float padY = 10f) where T : VisualElement
        {
            Moldura4(e, HudFundo, HudContorno, HudBrilho);
            e.style.paddingLeft = e.style.paddingRight = padX + 3f;
            e.style.paddingTop = e.style.paddingBottom = padY + 3f;
            e.pickingMode = PickingMode.Position;
            return e;
        }

        // ------------------------------------------------------------------ cabeçalho, aba, cartão

        /// <summary>O cabeçalho de uma janela: ícone, título em mel e o fechar à direita, sobre o
        /// fundo escuro com a linha de baixo (padroes.componentes.cabecalho). <paramref name="extra"/>
        /// fica entre o título e o fechar (contagens, filtros).</summary>
        public static VisualElement Cabecalho(string titulo, out Label rotulo, out VisualElement icone, out VisualElement extra, System.Action fechar, string chaveIcone = null)
        {
            var head = Row(0);
            head.style.marginBottom = 0;
            head.style.minHeight = AlturaCabecalho;
            head.style.flexShrink = 0;
            head.style.backgroundColor = CabecalhoFundo;
            head.style.borderBottomWidth = 3;
            head.style.borderBottomColor = CabecalhoLinha;
            head.style.paddingLeft = 15;
            head.style.paddingRight = 10;
            head.style.paddingTop = head.style.paddingBottom = 7;
            icone = new VisualElement { pickingMode = PickingMode.Ignore };
            icone.style.marginRight = 12;
            icone.style.flexShrink = 0;
            if (chaveIcone != null) icone.Add(Icone(chaveIcone, 36f));
            head.Add(icone);
            rotulo = Title(titulo, TituloCabecalho);
            rotulo.style.paddingTop = rotulo.style.paddingBottom = 0;
            rotulo.style.flexGrow = 1;
            rotulo.style.flexShrink = 1;
            rotulo.style.overflow = Overflow.Hidden;
            rotulo.style.textOverflow = TextOverflow.Ellipsis;
            rotulo.style.whiteSpace = WhiteSpace.NoWrap;
            head.Add(rotulo);
            extra = Row(0);
            extra.style.marginBottom = 0;
            extra.style.alignItems = Align.Center;
            extra.style.marginRight = 10;
            head.Add(extra);
            if (fechar != null)
            {
                Button close = Btn("", fechar);
                close.Add(Simbolo(Sinal.Fechar, Creme, 13f));
                close.name = "fechar";
                close.style.width = close.style.height = 38;
                close.tooltip = "Fechar (Esc)";
                head.Add(close);
            }
            return head;
        }

        /// <summary>Uma aba (as abas das pranchas): ícone, nome e uma contagem opcional; a aberta em
        /// mel claro com a tinta escura. Quadrada, contorno de 3 px e a linha clara.</summary>
        public static VisualElement Aba(string nome, string icone, bool aberta, System.Action abrir, int contagem = -1)
        {
            var tab = Row(0);
            tab.style.marginBottom = 0;
            tab.style.marginRight = 7;
            tab.style.height = 44;
            tab.style.flexGrow = 1;
            tab.style.flexShrink = 1;
            tab.style.justifyContent = Justify.Center;
            tab.style.paddingLeft = tab.style.paddingRight = 8;
            Color fundo = aberta ? Selecao : MadeiraClara;
            tab.style.backgroundColor = fundo;
            Border(tab, BotaoContorno, 3f);
            BrilhoInterno(tab, aberta ? SelecaoBrilho : BotaoBrilho);
            if (icone != null)
            {
                VisualElement i = IconeOu(icone, aberta ? SelecaoTinta : Mel, 26f);
                i.style.marginRight = 7;
                tab.Add(i);
            }
            Label l = Txt(nome, 15f, aberta ? SelecaoTinta : Creme);
            l.pickingMode = PickingMode.Ignore;
            tab.Add(l);
            if (contagem >= 0)
            {
                Label c = Count(contagem, honey: !aberta);
                c.style.marginLeft = 6;
                tab.Add(c);
            }
            if (!aberta && abrir != null)
            {
                Color sobre = Color.Lerp(MadeiraClara, Color.white, 0.12f);
                tab.RegisterCallback<PointerEnterEvent>(_ => tab.style.backgroundColor = sobre);
                tab.RegisterCallback<PointerLeaveEvent>(_ => tab.style.backgroundColor = fundo);
                tab.RegisterCallback<ClickEvent>(_ => { Sounds.Ui("click", 0.3f); abrir(); });
            }
            tab.pickingMode = PickingMode.Position;
            return tab;
        }

        /// <summary>Um cartão (as pranchas: .card): fundo escuro, contorno de 3 px, a linha clara;
        /// o escolhido com a moldura mel.</summary>
        public static VisualElement Cartao(float padding = 17f, bool escolhido = false)
        {
            var e = Column();
            e.style.backgroundColor = escolhido ? CelulaEscolhida : Fundo;
            Border(e, escolhido ? Selecao : BotaoContorno, 3f);
            BrilhoInterno(e, escolhido ? CelulaBrilho : CartaoBrilho);
            e.style.paddingLeft = e.style.paddingRight = e.style.paddingTop = e.style.paddingBottom = padding;
            return e;
        }

        /// <summary>Um rótulo de grupo ou de coluna: maiúsculas, pequeno, cor de rótulo.</summary>
        public static Label RotuloGrupo(string texto, float tamanho = 13f)
        {
            Label l = Txt(texto.ToUpperInvariant(), tamanho, Rotulo);
            l.style.letterSpacing = 1.4f;
            return l;
        }

        // ------------------------------------------------------------------ custo

        /// <summary>Quanto se pede: com tudo, só a quantidade; com parte ou nada, "tem/precisa" (1/2).</summary>
        public static string TextoCusto(int precisa, int tem) => tem >= precisa ? precisa.ToString() : $"{Mathf.Max(0, tem)}/{precisa}";

        /// <summary>Uma linha de custo: ícone e quantidade; o que falta em terracota, parcial como
        /// "1/2"; os números todos no tooltip.</summary>
        public static VisualElement LinhaCusto(VisualElement icone, string nome, int precisa, int tem, float tamanho = 15f)
        {
            var line = Row(0);
            line.style.marginBottom = 0;
            line.style.flexShrink = 0;
            line.style.marginRight = 10;
            icone.style.marginRight = 4;
            line.Add(icone);
            bool falta = tem < precisa;
            line.Add(Txt(TextoCusto(precisa, tem), tamanho, falta ? Falta : Creme));
            line.tooltip = $"{nome}: precisa {precisa}, há {Mathf.Max(0, tem)}" + (falta ? $" (faltam {precisa - Mathf.Max(0, tem)})" : "");
            line.pickingMode = PickingMode.Position;
            return line;
        }

        /// <summary>A linha de custo de um item do jogo, com a miniatura dele.</summary>
        public static VisualElement LinhaCusto(Hearth.Voxels.Construction.Item item, int precisa, int tem, float icone = 22f, float tamanho = 15f) =>
            LinhaCusto(ItemIcon(item, icone), Hearth.Voxels.Construction.ItemCatalog.Name(item), precisa, tem, tamanho);

        // ------------------------------------------------------------------ seletor e tabela

        /// <summary>Um seletor (escolha exclusiva) em botões do guia: o escolhido em mel claro.</summary>
        public static VisualElement Seletor(string[] opcoes, int escolhido, System.Action<int> escolher, string[] dicas = null, string[] icones = null)
        {
            var row = Row(0);
            row.style.marginBottom = 0;
            row.style.flexShrink = 0;
            for (int i = 0; i < opcoes.Length; i++)
            {
                int index = i;
                VisualElement b = Aba(opcoes[i], icones != null && i < icones.Length ? icones[i] : null, i == escolhido, () => escolher(index));
                b.style.flexGrow = 0;
                b.style.height = 38;
                b.style.paddingLeft = b.style.paddingRight = 12;
                b.style.marginRight = i == opcoes.Length - 1 ? 0 : 4;
                if (dicas != null && i < dicas.Length) b.tooltip = dicas[i];
                row.Add(b);
            }
            return row;
        }

        /// <summary>Uma tabela: o cabeçalho de rótulos e as linhas com as mesmas larguras
        /// (largura &lt;= 0: a coluna cresce). <see cref="Tabela.Linha"/> devolve a linha.</summary>
        public sealed class Tabela : VisualElement
        {
            readonly float[] _larguras;

            public Tabela(string[] colunas, float[] larguras)
            {
                _larguras = larguras;
                style.flexDirection = FlexDirection.Column;
                var head = Celulas();
                head.style.borderBottomWidth = 2;
                head.style.borderBottomColor = Cozy.Linha;
                head.style.paddingBottom = 6;
                for (int i = 0; i < colunas.Length; i++) Celula(head, i).Add(RotuloGrupo(colunas[i]));
                Add(head);
            }

            static VisualElement Celulas()
            {
                var row = new VisualElement();
                row.style.flexDirection = FlexDirection.Row;
                row.style.alignItems = Align.Center;
                row.style.paddingLeft = row.style.paddingRight = 9;
                return row;
            }

            VisualElement Celula(VisualElement row, int i)
            {
                var cell = new VisualElement();
                cell.style.flexDirection = FlexDirection.Row;
                cell.style.alignItems = Align.Center;
                if (_larguras[i] > 0f) { cell.style.width = _larguras[i]; cell.style.flexShrink = 0; }
                else { cell.style.flexGrow = 1; cell.style.flexShrink = 1; cell.style.minWidth = 0; }
                cell.style.marginRight = i < _larguras.Length - 1 ? 8 : 0;
                row.Add(cell);
                return cell;
            }

            /// <summary>Uma linha nova: um elemento por coluna (null deixa a célula vazia).</summary>
            public VisualElement Linha(params VisualElement[] celulas)
            {
                var row = Celulas();
                row.style.paddingTop = row.style.paddingBottom = 10;
                row.style.borderBottomWidth = 1;
                row.style.borderBottomColor = Cozy.Linha;
                for (int i = 0; i < _larguras.Length; i++)
                {
                    VisualElement cell = Celula(row, i);
                    if (i < celulas.Length && celulas[i] != null) cell.Add(celulas[i]);
                }
                Add(row);
                return row;
            }
        }

        // ------------------------------------------------------------------ ficha lateral

        /// <summary>Uma ficha lateral (padroes.componentes.fichaLateral): ancorada à direita, 510 px,
        /// entre o HUD de cima e a barra; o mapa e a seleção ficam livres à esquerda. Devolve a
        /// ficha; o corpo (rolável) vem em <paramref name="corpo"/>.</summary>
        public static VisualElement FichaLateral(string titulo, string chaveIcone, System.Action fechar, out ScrollView corpo, out Label rotulo)
        {
            var ficha = Moldura4(Column());
            ficha.style.position = Position.Absolute;
            ficha.style.right = 12;
            ficha.style.top = 96;
            ficha.style.bottom = 172;
            ficha.style.width = LarguraFichaLateral;
            ficha.style.maxWidth = Length.Percent(45);
            ficha.style.paddingLeft = ficha.style.paddingRight = ficha.style.paddingTop = ficha.style.paddingBottom = 3;
            ficha.style.overflow = Overflow.Hidden; // a barra de rolagem não passa da moldura
            ficha.pickingMode = PickingMode.Position;
            ficha.Add(Cabecalho(titulo, out rotulo, out _, out _, fechar, chaveIcone));
            corpo = new ScrollView(ScrollViewMode.Vertical);
            corpo.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            StyleScroll(corpo);
            corpo.style.flexGrow = 1;
            corpo.style.flexShrink = 1;
            corpo.contentContainer.style.paddingLeft = corpo.contentContainer.style.paddingRight = PaddingJanela;
            corpo.contentContainer.style.paddingTop = corpo.contentContainer.style.paddingBottom = EspacoJanela;
            ficha.Add(corpo);
            return ficha;
        }

        // ------------------------------------------------------------------ estandarte

        /// <summary>
        /// Um estandarte da barra B (prancha hud): tecido na cor da família com a orla em cima e uma
        /// faixa clara na ponta, sombra nas laterais, contorno escuro; o ícone de 72 px e o nome numa
        /// faixa escura. O ativo sobe 10 px, o contorno fica claro e a faixa do nome mel. Sem ação,
        /// o tecido apaga e o motivo vai no tooltip. É um Button (atalhos, testes e navegação
        /// continuam valendo) e só repinta quando o estado muda.
        /// </summary>
        public sealed class Estandarte : Button
        {
            public const float Largura = 113f, Altura = 141f;
            readonly Color _tecido, _orla;
            readonly Label _nome;
            readonly VisualElement _icone;
            bool _ativo, _sobre, _disponivel = true;

            public Estandarte(string nome, string chaveIcone, Color tecido, Color orla, System.Action clique) : base(clique)
            {
                text = "";
                _tecido = tecido;
                _orla = orla;
                style.width = Largura;
                style.height = Altura;
                style.flexShrink = 0;
                style.marginLeft = style.marginRight = style.marginTop = style.marginBottom = 0;
                style.paddingLeft = style.paddingRight = style.paddingTop = 0;
                style.paddingBottom = 20;
                style.borderLeftWidth = style.borderRightWidth = style.borderTopWidth = style.borderBottomWidth = 0;
                style.backgroundColor = new Color(0, 0, 0, 0);
                style.flexDirection = FlexDirection.Column;
                style.justifyContent = Justify.FlexEnd;
                style.alignItems = Align.Center;
                _icone = Icone(chaveIcone, 72f);
                _icone.style.marginBottom = 5;
                Add(_icone);
                _nome = new Label(nome) { pickingMode = PickingMode.Ignore };
                _nome.style.height = 30;
                _nome.style.alignSelf = Align.Stretch;
                _nome.style.marginLeft = _nome.style.marginRight = 4;
                _nome.style.marginTop = _nome.style.marginBottom = 0;
                _nome.style.paddingLeft = _nome.style.paddingRight = _nome.style.paddingTop = _nome.style.paddingBottom = 0;
                _nome.style.unityTextAlign = TextAnchor.MiddleCenter;
                _nome.style.fontSize = 16;
                _nome.style.whiteSpace = WhiteSpace.NoWrap;
                _nome.style.overflow = Overflow.Hidden;
                if (HeavyFont != null) _nome.style.unityFontDefinition = FontDefinition.FromFont(HeavyFont);
                Add(_nome);
                PintarNome();
                generateVisualContent += Desenhar;
                RegisterCallback<PointerEnterEvent>(_ => { _sobre = true; MarkDirtyRepaint(); });
                RegisterCallback<PointerLeaveEvent>(_ => { _sobre = false; MarkDirtyRepaint(); });
                RegisterCallback<ClickEvent>(_ => Sounds.Ui("click", 0.3f));
            }

            /// <summary>O comando aberto agora (um destaque por nível): sobe 10 px e fica dourado.</summary>
            public bool Ativo
            {
                get => _ativo;
                set
                {
                    if (_ativo == value) return;
                    _ativo = value;
                    style.translate = new Translate(0, value ? -10 : 0);
                    PintarNome();
                    MarkDirtyRepaint();
                }
            }

            /// <summary>Sem ação disponível: o tecido apaga; <paramref name="motivo"/> vai no tooltip.</summary>
            public void Disponivel(bool sim, string motivo = null)
            {
                if (_disponivel == sim) return;
                _disponivel = sim;
                _icone.style.opacity = sim ? 1f : 0.55f;
                Motivo = sim ? null : motivo;
                PintarNome();
                MarkDirtyRepaint();
            }

            public bool EstaDisponivel => _disponivel;
            /// <summary>Por que não há ação (null quando há).</summary>
            public string Motivo { get; private set; }

            void PintarNome()
            {
                _nome.style.backgroundColor = _ativo ? Hex(0xFFD570) : new Color(0.16f, 0.09f, 0.09f, 0.5f);
                _nome.style.color = _ativo ? Hex(0x352014) : _disponivel ? Hex(0xFFF1C9) : Hex(0xBAA995);
                _nome.style.textShadow = _ativo ? new TextShadow() : new TextShadow { offset = new Vector2(0, 2), blurRadius = 0, color = Hex(0x23170F) };
            }

            void Desenhar(MeshGenerationContext ctx)
            {
                float w = layout.width, h = layout.height;
                if (float.IsNaN(w) || w <= 0f) return;
                Painter2D p = ctx.painter2D;
                Color tecido = _disponivel ? _tecido : Hex(0x51483F);
                Color orla = _disponivel ? _orla : Hex(0x786957);
                if (_sobre && !_ativo) { tecido = Color.Lerp(tecido, Color.white, 0.1f); orla = Color.Lerp(orla, Color.white, 0.1f); }
                // O contorno com a ponta (o polígono das pranchas: 90% de altura nos lados).
                Ponta(p, 0f, 0f, w, h, _ativo ? Hex(0xFFF0AD) : Hex(0x2E1E1C));
                // O tecido, 4 px para dentro, na mesma forma.
                float x0 = 4f, y0 = 4f, iw = w - 8f, ih = h - 8f;
                Ponta(p, x0, y0, iw, ih, tecido);
                float yLado = y0 + ih * 0.9f;
                // A orla de cima (7%) e a faixa clara dentro da ponta (90 a 93%).
                Ret(p, x0, y0, iw, ih * 0.07f, orla);
                Faixa(p, x0, y0, iw, ih, 0.9f, 0.93f, orla);
                // A sombra das laterais (6% de cada lado), até onde a ponta começa a fechar.
                var sombra = new Color(0f, 0f, 0f, 0.2f);
                float s = iw * 0.06f;
                float yS = yLado + s * (ih * 0.1f) / (iw * 0.5f);
                Poligono(p, sombra, new Vector2(x0, y0), new Vector2(x0 + s, y0), new Vector2(x0 + s, yS), new Vector2(x0, yLado));
                Poligono(p, sombra, new Vector2(x0 + iw - s, y0), new Vector2(x0 + iw, y0), new Vector2(x0 + iw, yLado), new Vector2(x0 + iw - s, yS));
            }

            static void Ponta(Painter2D p, float x, float y, float w, float h, Color c) =>
                Poligono(p, c, new Vector2(x, y), new Vector2(x + w, y), new Vector2(x + w, y + h * 0.9f), new Vector2(x + w * 0.5f, y + h), new Vector2(x, y + h * 0.9f));

            /// <summary>Uma faixa horizontal entre as frações a e b da altura, recortada pela ponta.</summary>
            static void Faixa(Painter2D p, float x, float y, float w, float h, float a, float b, Color c)
            {
                float cx = x + w * 0.5f, inicio = y + h * 0.9f;
                float Meia(float yy) => yy <= inicio ? w * 0.5f : w * 0.5f * Mathf.Clamp01(1f - (yy - inicio) / (h * 0.1f));
                float ya = y + h * a, yb = y + h * b;
                Poligono(p, c, new Vector2(cx - Meia(ya), ya), new Vector2(cx + Meia(ya), ya), new Vector2(cx + Meia(yb), yb), new Vector2(cx - Meia(yb), yb));
            }
        }

        /// <summary>A haste de madeira atrás dos estandartes (passa 20 px além de cada ponta).</summary>
        public static void Haste(VisualElement barra)
        {
            barra.generateVisualContent += ctx =>
            {
                float w = barra.layout.width;
                if (float.IsNaN(w) || w <= 0f) return;
                Painter2D p = ctx.painter2D;
                float x = -20f, y = 5f, largura = w + 40f, altura = 20f;
                Ret(p, x, y + altura, largura, 4f, Hex(0x3E271E));
                Ret(p, x, y, largura, altura, Hex(0x2D1C18));
                Ret(p, x + 4f, y + 4f, largura - 8f, altura - 8f, Hex(0x855133));
                Ret(p, x + 4f, y + 4f, largura - 8f, 4f, Hex(0xD3944C));
            };
        }

        // ------------------------------------------------------------------ painel de tecido

        /// <summary>
        /// O menu contextual em tecido único (prancha oficios-menu, "pano único"): pendurado numa
        /// vara, com a orla nas laterais, a bainha clara e a ponta que aponta para o centro do
        /// comando que o abriu (<see cref="ApontarPara"/>); se o painel tiver de se deslocar, a
        /// ponta acompanha. O conteúdo rola por dentro quando não cabe entre o HUD e a barra
        /// (a altura máxima vai em <see cref="Rolagem"/>). Vazio, não desenha nada.
        /// </summary>
        public sealed class PainelTecido : VisualElement
        {
            public const float AlturaPonta = 16f, MeiaPonta = 52f, Vara = 21f;
            readonly ScrollView _rolagem;
            VisualElement _alvo;
            float _pontaX = -1f;
            Familia? _cor;
            bool _semPano;

            /// <summary>A família que tinge o tecido (null: o ocre de Ofícios).</summary>
            public Familia? Cor { get => _cor; set { _cor = value; MarkDirtyRepaint(); } }

            /// <summary>Sem o tecido: o conteúdo traz a própria moldura de madeira (Construir e Colocar).</summary>
            public bool SemPano
            {
                get => _semPano;
                set
                {
                    _semPano = value;
                    style.paddingLeft = style.paddingRight = value ? 0 : 30;
                    style.paddingTop = value ? 0 : Vara + 12;
                    style.paddingBottom = value ? 0 : AlturaPonta + 24;
                    MarkDirtyRepaint();
                }
            }

            public override VisualElement contentContainer => _rolagem.contentContainer;

            public PainelTecido()
            {
                pickingMode = PickingMode.Position;
                style.flexDirection = FlexDirection.Column;
                style.paddingLeft = style.paddingRight = 30;
                style.paddingTop = Vara + 12;
                style.paddingBottom = AlturaPonta + 24;
                _rolagem = new ScrollView(ScrollViewMode.Vertical);
                _rolagem.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
                StyleScroll(_rolagem);
                _rolagem.style.flexShrink = 1;
                _rolagem.contentContainer.style.alignItems = Align.Center;
                hierarchy.Add(_rolagem);
                generateVisualContent += Desenhar;
                RegisterCallback<GeometryChangedEvent>(_ => Reapontar());
            }

            /// <summary>A ponta no centro deste elemento (o estandarte do comando).</summary>
            public void ApontarPara(VisualElement alvo)
            {
                _alvo = alvo;
                Reapontar();
            }

            /// <summary>A rolagem do conteúdo.</summary>
            public ScrollView Rolagem => _rolagem;

            /// <summary>Onde a ponta ficou (x local), para os testes.</summary>
            public float PontaX => _pontaX;

            void Reapontar()
            {
                float w = layout.width;
                if (float.IsNaN(w) || w <= 0f) return;
                float x = w * 0.5f;
                if (_alvo != null && _alvo.panel != null)
                {
                    Rect alvo = _alvo.worldBound, eu = worldBound;
                    if (!float.IsNaN(alvo.center.x) && !float.IsNaN(eu.x) && alvo.width > 0f) x = alvo.center.x - eu.x;
                }
                x = Mathf.Clamp(x, MeiaPonta + 12f, w - MeiaPonta - 12f);
                if (Mathf.Abs(x - _pontaX) < 0.5f) return;
                _pontaX = x;
                MarkDirtyRepaint();
            }

            void Desenhar(MeshGenerationContext ctx)
            {
                float w = layout.width, h = layout.height;
                if (float.IsNaN(w) || w <= 0f || childCount == 0 || _semPano) return;
                Painter2D p = ctx.painter2D;
                Color pano = _cor.HasValue ? Tecido(_cor.Value) : Hex(0xA56028), orla = _cor.HasValue ? Orla(_cor.Value) : Hex(0xEFB85B);
                Color Escuro(float k) => Color.Lerp(pano, Color.black, k);
                float px = _pontaX < 0f ? w * 0.5f : _pontaX;
                float baixo = h - AlturaPonta;
                // O pano escuro com a ponta.
                Poligono(p, Hex(0x311D14), new Vector2(0, 0), new Vector2(w, 0), new Vector2(w, baixo),
                    new Vector2(px + MeiaPonta, baixo), new Vector2(px, h), new Vector2(px - MeiaPonta, baixo), new Vector2(0, baixo));
                // O tecido, 5 px para dentro, em faixas que escurecem para baixo (luz em blocos).
                float x0 = 5f, x1 = w - 5f, y0 = 5f, y1 = baixo - 5f;
                const int faixas = 6;
                Color topo = pano, fundo = _cor.HasValue ? Escuro(0.16f) : Hex(0x814420);
                float bainha = y1 - 14f;
                for (int i = 0; i < faixas; i++)
                {
                    float a = y0 + (bainha - y0) * i / faixas, b = y0 + (bainha - y0) * (i + 1) / faixas;
                    Ret(p, x0, a, x1 - x0, b - a + 0.5f, Color.Lerp(topo, fundo, i / (float)(faixas - 1)));
                }
                // A bainha: um fio claro e o tecido mais escuro, com a ponta.
                Ret(p, x0, bainha, x1 - x0, 3f, orla);
                float pi = MeiaPonta - 6f;
                Poligono(p, _cor.HasValue ? Escuro(0.08f) : Hex(0x9B5425), new Vector2(x0, bainha + 3f), new Vector2(x1, bainha + 3f), new Vector2(x1, y1),
                    new Vector2(px + pi, y1), new Vector2(px, h - 7f), new Vector2(px - pi, y1), new Vector2(x0, y1));
                // A orla das laterais: escura por fora, um fio dourado por dentro.
                Color beira = _cor.HasValue ? Escuro(0.42f) : Hex(0x6D361C), fio = _cor.HasValue ? orla : Hex(0xDCA04D);
                Ret(p, x0, y0, 7f, bainha - y0, beira);
                Ret(p, x0 + 7f, y0, 3f, bainha - y0, fio);
                Ret(p, x1 - 7f, y0, 7f, bainha - y0, beira);
                Ret(p, x1 - 10f, y0, 3f, bainha - y0, fio);
                // A vara de onde ele pende, 17 px além de cada lado, com as pontas douradas.
                float vx = -17f, vw = w + 34f;
                Ret(p, vx, 0f, vw, Vara, Hex(0x2D1A13));
                float ix = vx + 4f, iy = 4f, iw = vw - 8f, ih = Vara - 8f;
                Ret(p, ix, iy, iw, ih * 0.25f, Hex(0xDDA95F));
                Ret(p, ix, iy + ih * 0.25f, iw, ih * 0.45f, Hex(0x91522B));
                Ret(p, ix, iy + ih * 0.7f, iw, ih * 0.3f, Hex(0x603217));
                Ret(p, ix, iy, 9f, ih, Hex(0xECAD43));
                Ret(p, ix + iw - 9f, iy, 9f, ih, Hex(0xECAD43));
            }
        }

        /// <summary>Uma entrada da grade de um menu de tecido (oficios-menu): ícone, nome e uma
        /// linha de estado; a escolhida em mel claro, a indisponível apagada (ainda clicável).</summary>
        public static VisualElement EntradaTecido(VisualElement icone, string nome, string estado, bool escolhida, bool apagada, System.Action escolher, string dica = null)
        {
            var b = Row(0);
            b.style.marginBottom = 0;
            b.style.paddingLeft = b.style.paddingRight = b.style.paddingTop = b.style.paddingBottom = 8;
            b.style.alignItems = Align.Center;
            Color fundo = escolhida ? Hex(0xFFD476) : apagada ? Hex(0x48382F) : new Color(0.3f, 0.13f, 0.1f, 0.45f);
            b.style.backgroundColor = fundo;
            if (escolhida) BrilhoInterno(b, Hex(0xFFE9A2), 3f);
            else { b.style.borderBottomWidth = 3; b.style.borderBottomColor = new Color(0.28f, 0.13f, 0.09f, 0.6f); }
            icone.style.marginRight = 8;
            icone.pickingMode = PickingMode.Ignore;
            if (apagada) icone.style.opacity = 0.55f;
            b.Add(icone);
            var col = Column();
            col.style.flexShrink = 1;
            col.style.minWidth = 0;
            col.pickingMode = PickingMode.Ignore;
            Label n = Txt(nome, 15f, escolhida ? Hex(0x422819) : apagada ? Hex(0xBAA995) : Creme);
            n.style.overflow = Overflow.Hidden;
            n.style.textOverflow = TextOverflow.Ellipsis;
            n.pickingMode = PickingMode.Ignore;
            col.Add(n);
            Label s = Txt(estado, 14f, escolhida ? Hex(0x613A1B) : apagada ? Hex(0xAA9B8A) : Hex(0xFFDDA2));
            s.pickingMode = PickingMode.Ignore;
            col.Add(s);
            b.Add(col);
            if (dica != null) b.tooltip = dica;
            if (escolher != null)
            {
                Color sobre = escolhida ? fundo : Color.Lerp(fundo, Color.white, 0.12f);
                b.RegisterCallback<PointerEnterEvent>(_ => b.style.backgroundColor = sobre);
                b.RegisterCallback<PointerLeaveEvent>(_ => b.style.backgroundColor = fundo);
                b.RegisterCallback<ClickEvent>(_ => { Sounds.Ui("select", 0.3f); escolher(); });
            }
            b.pickingMode = PickingMode.Position;
            return b;
        }
    }
}
