using Hearth.Village;
using Hearth.Voxels.Construction;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// As peças comuns que a família Ofícios acrescentou à linguagem do guia (pranchas oficios-auto,
    /// oficios-escolha, oficios-mestre e oficios-fila): os sinais desenhados em quadradinhos (as
    /// fontes do jogo não têm setas, pausa nem certo), o poço escuro, o botão do guia, a vitrine de
    /// uma peça, a linha de ingrediente, a linha de pedido, a barra de chances de qualidade e a opção
    /// de uma lista de escolha. Valem para as outras telas.
    /// </summary>
    public static partial class Cozy
    {
        /// <summary>O poço escuro dentro de um cartão (.sub das pranchas) e o fundo de uma barra.</summary>
        public static readonly Color PocoFundo = Hex(0x251E1A);
        public static readonly Color BarraFundo = Hex(0x191411);
        /// <summary>A célula de uma grade sem escolha (.cell).</summary>
        public static readonly Color CelulaFundo = Hex(0x4D382C);
        /// <summary>A linha escolhida numa lista de escolha e a moldura da lista.</summary>
        public static readonly Color OpcaoFundo = Hex(0x62482E);
        public static readonly Color ListaFundo = Hex(0x291E17);
        public static readonly Color ListaBorda = Hex(0xBC8E52);
        /// <summary>O botão que confirma um pedido.</summary>
        public static readonly Color Verde = Hex(0x53753C);
        public static readonly Color VerdeBrilho = Hex(0x90AF63);

        /// <summary>A cor de cada qualidade de fabricação, em todo lugar onde ela aparece.</summary>
        public static Color CorQualidade(CraftQuality q) => q switch
        {
            CraftQuality.Uncommon => Hex(0xA9D982),
            CraftQuality.Rare => Hex(0x85CAFF),
            CraftQuality.Epic => Hex(0xD8A7FF),
            CraftQuality.Legendary => Ambar,
            _ => Hex(0xEFDFC7),
        };

        // ------------------------------------------------------------------ sinais

        public enum Sinal { Baixo, Cima, Direita, Esquerda, Pausa, Seguir, Fechar, Certo, Pegador, Topo }

        static readonly string[][] s_sinais =
        {
            new[] { "#######", ".#####.", "..###..", "...#..." },
            new[] { "...#...", "..###..", ".#####.", "#######" },
            new[] { "....#...", ".....#..", "......#.", "########", "......#.", ".....#..", "....#..." },
            new[] { "...#....", "..#.....", ".#......", "########", ".#......", "..#.....", "...#...." },
            new[] { "##.##", "##.##", "##.##", "##.##", "##.##" },
            new[] { "#....", "##...", "####.", "#####", "####.", "##...", "#...." },
            new[] { "##...##", "###.###", ".#####.", "..###..", ".#####.", "###.###", "##...##" },
            new[] { "......##", ".....##.", "##..##..", ".####...", "..##...." },
            new[] { "##.##", "##.##", ".....", "##.##", "##.##", ".....", "##.##", "##.##" },
            new[] { "#######", ".......", "...#...", "..###..", ".#####." },
        };

        /// <summary>Um sinal em quadradinhos (seta, pausa, seguir, fechar, certo, pegador).</summary>
        public static VisualElement Simbolo(Sinal sinal, Color cor, float largura = 14f)
        {
            string[] grade = s_sinais[(int)sinal];
            int colunas = grade[0].Length, linhas = grade.Length;
            float passo = Mathf.Max(1f, Mathf.Round(largura / Mathf.Max(colunas, linhas)));
            var e = new VisualElement { pickingMode = PickingMode.Ignore };
            e.style.width = passo * colunas;
            e.style.height = passo * linhas;
            e.style.flexShrink = 0;
            e.generateVisualContent += ctx =>
            {
                Painter2D p = ctx.painter2D;
                for (int y = 0; y < linhas; y++)
                    for (int x = 0; x < colunas;)
                    {
                        if (grade[y][x] != '#') { x++; continue; }
                        int inicio = x;
                        while (x < colunas && grade[y][x] == '#') x++;
                        Ret(p, inicio * passo, y * passo, (x - inicio) * passo, passo, cor);
                    }
            };
            return e;
        }

        // ------------------------------------------------------------------ poço, botão, vitrine

        /// <summary>O poço escuro dentro de um cartão (.sub das pranchas).</summary>
        public static VisualElement Poco(float padding = 12f)
        {
            var e = Column();
            e.style.backgroundColor = PocoFundo;
            e.style.paddingLeft = e.style.paddingRight = e.style.paddingTop = e.style.paddingBottom = padding;
            e.style.flexShrink = 0;
            return e;
        }

        public enum BotaoTipo { Normal, Escolhido, Confirmar }

        /// <summary>O botão das pranchas: contorno de 3 px, a linha clara, texto de 16 px; um sinal
        /// antes ou depois do texto; o que confirma um pedido é verde. Apagado, fica translúcido.</summary>
        public static Button BotaoGuia(string texto, System.Action clique, BotaoTipo tipo = BotaoTipo.Normal, Sinal? antes = null, Sinal? depois = null, float altura = 44f, bool ligado = true, float tamanho = TextoBotao)
        {
            var b = new Button(() => clique?.Invoke()) { text = "" };
            Color fundo = tipo == BotaoTipo.Escolhido ? Selecao : tipo == BotaoTipo.Confirmar ? Verde : MadeiraClara;
            Color tinta = tipo == BotaoTipo.Escolhido ? SelecaoTinta : Creme;
            b.style.flexDirection = FlexDirection.Row;
            b.style.alignItems = Align.Center;
            b.style.justifyContent = Justify.Center;
            b.style.height = altura;
            b.style.minWidth = altura;
            b.style.flexShrink = 0;
            b.style.marginLeft = b.style.marginRight = b.style.marginTop = b.style.marginBottom = 0;
            b.style.paddingTop = b.style.paddingBottom = 0;
            b.style.paddingLeft = b.style.paddingRight = texto.Length <= 1 ? 0 : 13;
            b.style.backgroundColor = fundo;
            Border(b, BotaoContorno, 3f);
            BrilhoInterno(b, tipo == BotaoTipo.Escolhido ? SelecaoBrilho : tipo == BotaoTipo.Confirmar ? VerdeBrilho : BotaoBrilho);
            if (antes.HasValue)
            {
                VisualElement s = Simbolo(antes.Value, tinta, 13f);
                s.style.marginRight = texto.Length > 0 ? 9 : 0;
                b.Add(s);
            }
            if (texto.Length > 0)
            {
                Label l = Txt(texto, tamanho, tinta);
                l.pickingMode = PickingMode.Ignore;
                b.Add(l);
            }
            if (depois.HasValue)
            {
                VisualElement s = Simbolo(depois.Value, tinta, 10f);
                s.style.marginLeft = 9;
                b.Add(s);
            }
            b.SetEnabled(ligado);
            if (!ligado) b.style.opacity = 0.5f;
            Color sobre = Color.Lerp(fundo, Color.white, 0.13f);
            b.RegisterCallback<PointerEnterEvent>(_ => { if (b.enabledInHierarchy) b.style.backgroundColor = sobre; });
            b.RegisterCallback<PointerLeaveEvent>(_ => b.style.backgroundColor = fundo);
            b.RegisterCallback<ClickEvent>(_ => Sounds.Ui(tipo == BotaoTipo.Confirmar ? "confirm" : "click", 0.35f));
            return b;
        }

        /// <summary>A vitrine de uma peça (.big): a miniatura sobre uma luz em blocos.</summary>
        public static VisualElement Vitrine(Item item, float lado = 96f)
        {
            var e = new VisualElement { pickingMode = PickingMode.Position };
            e.style.width = e.style.height = lado;
            e.style.flexShrink = 0;
            e.style.alignItems = Align.Center;
            e.style.justifyContent = Justify.Center;
            e.style.backgroundColor = Hex(0x553C29);
            Border(e, Hex(0x271A14), 2f);
            e.generateVisualContent += ctx =>
            {
                float w = e.layout.width, h = e.layout.height;
                if (float.IsNaN(w) || w <= 0f) return;
                Painter2D p = ctx.painter2D;
                Ret(p, w * 0.12f, h * 0.12f, w * 0.76f, h * 0.76f, Hex(0x664A33));
                Ret(p, w * 0.24f, h * 0.24f, w * 0.52f, h * 0.52f, Hex(0x79583B));
            };
            VisualElement icone = ItemIcon(item, lado * 0.84f);
            icone.style.marginRight = 0;
            e.Add(icone);
            return e;
        }

        // ------------------------------------------------------------------ linhas

        /// <summary>Uma linha das pranchas (.line): miniatura, nome, uma nota embaixo e o que vai à
        /// direita, com a linha clara no pé.</summary>
        public static VisualElement LinhaGuia(VisualElement icone, string nome, string nota, Color corNota, VisualElement direita, float espaco = 7f)
        {
            var linha = Row(0);
            linha.style.marginBottom = 0;
            linha.style.flexShrink = 0;
            linha.style.paddingTop = linha.style.paddingBottom = espaco;
            linha.style.borderBottomWidth = 1;
            linha.style.borderBottomColor = Linha;
            icone.style.marginRight = 11;
            icone.style.flexShrink = 0;
            if (icone.childCount > 0 || icone.style.width.keyword == StyleKeyword.Undefined && icone.style.width.value.value > 0f) linha.Add(icone);
            var meio = Column();
            meio.style.flexGrow = 1;
            meio.style.flexShrink = 1;
            meio.style.flexBasis = 0;
            meio.style.minWidth = 0;
            meio.style.marginRight = 8;
            meio.pickingMode = PickingMode.Ignore;
            meio.Add(Curto(Txt(nome, 17f)));
            if (!string.IsNullOrEmpty(nota)) meio.Add(Curto(Txt(nota, 14f, corNota)));
            linha.Add(meio);
            if (direita != null)
            {
                direita.style.flexShrink = 0;
                linha.Add(direita);
            }
            return linha;
        }

        /// <summary>Um rótulo de uma linha só, que termina em reticências se não couber (o texto inteiro vai no tooltip).</summary>
        public static Label Curto(Label l)
        {
            l.style.overflow = Overflow.Hidden;
            l.style.textOverflow = TextOverflow.Ellipsis;
            l.style.whiteSpace = WhiteSpace.NoWrap;
            l.style.flexShrink = 1;
            l.style.minWidth = 0;
            return l;
        }

        /// <summary>Quanto há do que se precisa ("2 / 3"): o que falta em terracota, o completo em verde.</summary>
        public static Label Parcial(int precisa, int tem, float tamanho = 17f) =>
            Txt($"{Mathf.Clamp(tem, 0, precisa)} / {precisa}", tamanho, tem >= precisa ? Ganho : Falta);

        /// <summary>Um ingrediente (oficios-auto): miniatura, nome, quanto vai em cada peça e "tem / precisa".</summary>
        public static VisualElement LinhaIngrediente(Item item, string porPeca, int precisa, int tem, bool compacta = false)
        {
            string nome = ItemCatalog.Plural(item);
            VisualElement linha = LinhaGuia(ItemIcon(item, compacta ? 34f : 44f), char.ToUpperInvariant(nome[0]) + nome.Substring(1), porPeca, CremeSuave,
                Parcial(precisa, tem), compacta ? 2f : 6f);
            linha.name = "ingrediente-" + item;
            linha.tooltip = tem >= precisa ? $"{tem} no estoque" : $"{tem} no estoque, {(precisa - tem == 1 ? "falta" : "faltam")} {precisa - tem}";
            linha.pickingMode = PickingMode.Position;
            return linha;
        }

        /// <summary>Vários ingredientes lado a lado (três ou mais): miniatura, nome e "tem / precisa".</summary>
        public static VisualElement CelulaIngrediente(Item item, string porPeca, int precisa, int tem)
        {
            string nome = ItemCatalog.Plural(item);
            var celula = Row(0);
            celula.name = "ingrediente-" + item;
            celula.style.marginBottom = 0;
            celula.style.flexGrow = 1;
            celula.style.flexBasis = 0;
            celula.style.minWidth = 0;
            celula.tooltip = $"{porPeca}; {tem} no estoque";
            celula.pickingMode = PickingMode.Position;
            VisualElement icone = ItemIcon(item, 36f);
            icone.style.marginRight = 7;
            celula.Add(icone);
            var texto = Column();
            texto.style.flexShrink = 1;
            texto.style.minWidth = 0;
            texto.Add(Txt(char.ToUpperInvariant(nome[0]) + nome.Substring(1), 14f, wrap: true));
            texto.Add(Parcial(precisa, tem, 16f));
            celula.Add(texto);
            return celula;
        }

        // ------------------------------------------------------------------ qualidade

        /// <summary>A chance de cada qualidade (comum a épica): a barra em quatro cores e os números.</summary>
        public static VisualElement Chances(float[] chances)
        {
            var e = Column();
            e.name = "chances";
            var barra = Row(0);
            barra.style.marginBottom = 5;
            barra.style.height = 11;
            barra.style.backgroundColor = BarraFundo;
            var texto = Row(0);
            texto.style.marginBottom = 0;
            texto.style.justifyContent = Justify.SpaceBetween;
            for (int q = 0; q < chances.Length; q++)
            {
                var qualidade = (CraftQuality)q;
                var parte = new VisualElement { pickingMode = PickingMode.Ignore };
                parte.style.width = Length.Percent(chances[q] * 100f);
                parte.style.height = Length.Percent(100);
                parte.style.backgroundColor = CorQualidade(qualidade);
                barra.Add(parte);
                texto.Add(Txt($"{NomeQualidade(qualidade)} {Mathf.RoundToInt(chances[q] * 100f)}%", 14f, CorQualidade(qualidade)));
            }
            e.Add(barra);
            e.Add(texto);
            return e;
        }

        public static string NomeQualidade(CraftQuality q)
        {
            string nome = CraftQualities.Name(q);
            return char.ToUpperInvariant(nome[0]) + nome.Substring(1);
        }

        /// <summary>Uma opção de uma lista de escolha (oficios-escolha): retrato ou ícone, nome, nota
        /// e o que ela dá, à direita. A escolhida com o fundo claro; sem ação, apagada.</summary>
        public static VisualElement Opcao(VisualElement retrato, string nome, string nota, VisualElement direita, bool escolhida, System.Action escolher)
        {
            VisualElement linha = LinhaGuia(retrato, nome, nota, CremeSuave, direita, 6f);
            linha.style.paddingLeft = linha.style.paddingRight = 10;
            Color fundo = escolhida ? OpcaoFundo : ListaFundo;
            linha.style.backgroundColor = fundo;
            linha.pickingMode = PickingMode.Position;
            if (escolher == null) { linha.style.opacity = 0.6f; return linha; }
            Color sobre = Color.Lerp(fundo, Color.white, 0.09f);
            linha.RegisterCallback<PointerEnterEvent>(_ => linha.style.backgroundColor = sobre);
            linha.RegisterCallback<PointerLeaveEvent>(_ => linha.style.backgroundColor = fundo);
            linha.RegisterCallback<ClickEvent>(_ => { Sounds.Ui("select", 0.3f); escolher(); });
            return linha;
        }

        /// <summary>A moldura de uma lista de escolha, presa acima (ou abaixo) do pai que a abre.</summary>
        public static ScrollView ListaEscolha(bool acima, float alturaMaxima)
        {
            var lista = new ScrollView(ScrollViewMode.Vertical);
            lista.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            StyleScroll(lista);
            lista.style.position = Position.Absolute;
            lista.style.left = lista.style.right = 0;
            if (acima) lista.style.bottom = Length.Percent(100);
            else lista.style.top = Length.Percent(100);
            lista.style.maxHeight = alturaMaxima;
            lista.style.backgroundColor = ListaFundo;
            Border(lista, ListaBorda, 3f);
            lista.contentContainer.style.paddingLeft = lista.contentContainer.style.paddingRight = 6;
            lista.contentContainer.style.paddingTop = lista.contentContainer.style.paddingBottom = 6;
            return lista;
        }

        // ------------------------------------------------------------------ peças da família Cidade (lote 3)

        /// <summary>A faixa de cabeçalho de uma família: o fundo, o fio claro de cima e o escuro de baixo.</summary>
        public static (Color Fundo, Color Claro, Color Escuro) Faixa(Familia f) => f switch
        {
            Familia.Cidade or Familia.Moradores => (Hex(0x23605B), Hex(0x499487), Hex(0x153D39)),
            Familia.Vizinhos or Familia.Diario => (Hex(0x425083), Hex(0x95A3E0), Hex(0x2B3763)),
            _ => (Color.Lerp(Tecido(f), Color.black, 0.15f), Orla(f), Color.Lerp(Tecido(f), Color.black, 0.5f)),
        };

        /// <summary>O título claro sobre a faixa de uma família.</summary>
        public static readonly Color FaixaTitulo = Hex(0xFFF1C9);
        public static readonly Color FaixaNota = Hex(0xF7DEAE);
        /// <summary>A placa de madeira dentro de um cartão (.slab).</summary>
        public static readonly Color PlacaFundo = Hex(0x432F24);
        /// <summary>A linha ímpar de uma lista e o cabeçalho dela.</summary>
        public static readonly Color ZebraFundo = Hex(0x402F25);
        public static readonly Color ListaCabecalho = Hex(0x281F19);

        /// <summary>Um quadro das pranchas (.card com .ribbon): o cartão escuro com o título numa faixa da
        /// cor da família e uma nota à direita. O que se acrescenta a ele vem embaixo da faixa.</summary>
        public static VisualElement Quadro(string titulo, Familia familia, string nota = null)
        {
            VisualElement card = Cartao(0f);
            card.style.paddingLeft = card.style.paddingRight = 15;
            card.style.paddingTop = 2;
            card.style.paddingBottom = 11;
            (Color fundo, Color claro, Color escuro) = Faixa(familia);
            var faixa = Row(0);
            faixa.name = "faixa";
            faixa.style.marginLeft = faixa.style.marginRight = -13;
            faixa.style.marginBottom = 7;
            faixa.style.minHeight = 39;
            faixa.style.flexShrink = 0;
            faixa.style.paddingLeft = faixa.style.paddingRight = 13;
            faixa.style.backgroundColor = fundo;
            faixa.style.borderTopWidth = 3;
            faixa.style.borderTopColor = claro;
            faixa.style.borderBottomWidth = 4;
            faixa.style.borderBottomColor = escuro;
            Label t = Curto(Heading(titulo, 20f, FaixaTitulo));
            t.style.flexGrow = 1;
            faixa.Add(t);
            if (!string.IsNullOrEmpty(nota))
            {
                Label n = Txt(nota, 15f, FaixaNota);
                n.name = "faixa-nota";
                n.style.marginLeft = 10;
                n.style.flexShrink = 0;
                faixa.Add(n);
            }
            card.Add(faixa);
            return card;
        }

        /// <summary>Uma placa de madeira dentro de um cartão (.slab).</summary>
        public static VisualElement Placa(float padding = 11f)
        {
            var e = Column();
            e.style.backgroundColor = PlacaFundo;
            e.style.paddingLeft = e.style.paddingRight = padding + 2f;
            e.style.paddingTop = e.style.paddingBottom = padding;
            e.style.borderBottomWidth = 2;
            e.style.borderBottomColor = Hex(0x291B15);
            e.style.flexShrink = 0;
            return e;
        }

        /// <summary>Um filtro ou uma aba pequena (.controls button): o nome, a contagem, e o escolhido na
        /// cor da família (em mel, sem família).</summary>
        public static VisualElement Filtro(string nome, bool escolhido, System.Action clique, int contagem = -1, Familia? familia = null, float altura = 36f, float tamanho = 15f)
        {
            var e = Row(0);
            e.style.marginBottom = 0;
            e.style.marginRight = 6;
            e.style.height = altura;
            e.style.flexShrink = 0;
            e.style.paddingLeft = e.style.paddingRight = 10;
            bool mel = escolhido && !familia.HasValue;
            Color fundo = mel ? Selecao : escolhido ? Faixa(familia.Value).Fundo : MadeiraClara;
            Color tinta = mel ? SelecaoTinta : Creme;
            e.style.backgroundColor = fundo;
            Border(e, BotaoContorno, 3f);
            BrilhoInterno(e, mel ? SelecaoBrilho : escolhido ? Faixa(familia.Value).Claro : BotaoBrilho);
            Label l = Txt(nome, tamanho, tinta);
            l.pickingMode = PickingMode.Ignore;
            e.Add(l);
            if (contagem >= 0)
            {
                Label c = Txt("· " + contagem, tamanho, tinta);
                c.style.marginLeft = 5;
                c.pickingMode = PickingMode.Ignore;
                e.Add(c);
            }
            Color sobre = Color.Lerp(fundo, Color.white, 0.12f);
            e.RegisterCallback<PointerEnterEvent>(_ => e.style.backgroundColor = sobre);
            e.RegisterCallback<PointerLeaveEvent>(_ => e.style.backgroundColor = fundo);
            if (clique != null) e.RegisterCallback<ClickEvent>(_ => { Sounds.Ui("click", 0.3f); clique(); });
            e.pickingMode = PickingMode.Position;
            return e;
        }

        /// <summary>Uma barra lisa das pranchas (.meter): o trilho escuro e quanto está cheio.</summary>
        public static VisualElement Medida(float valor, Color cor, float altura = 10f)
        {
            var trilho = new VisualElement { pickingMode = PickingMode.Ignore };
            trilho.style.height = altura;
            trilho.style.flexShrink = 0;
            trilho.style.backgroundColor = Hex(0x241917);
            var cheio = new VisualElement { name = "fill", pickingMode = PickingMode.Ignore };
            cheio.style.height = Length.Percent(100);
            cheio.style.width = Length.Percent(Mathf.Clamp01(valor) * 100f);
            cheio.style.backgroundColor = cor;
            trilho.Add(cheio);
            return trilho;
        }

        /// <summary>O amarelo das barras de progresso das pranchas.</summary>
        public static readonly Color MedidaMel = Hex(0xEAB857);

        /// <summary>Um número grande com o ícone e o que ele é (.statRow).</summary>
        public static VisualElement Numero(VisualElement icone, string valor, string rotulo, Color? cor = null)
        {
            var e = Row(0);
            e.style.marginBottom = 0;
            e.style.flexGrow = 1;
            e.style.flexBasis = 0;
            e.style.justifyContent = Justify.Center;
            icone.style.marginRight = 11;
            e.Add(icone);
            var texto = Column();
            texto.Add(Txt(valor, 20f, cor ?? Creme));
            texto.Add(Txt(rotulo, 15f, CremeSuave));
            e.Add(texto);
            return e;
        }

        /// <summary>Uma linha curta de um quadro (.entry): ícone de 32 px, nome, nota e o que vai à direita.</summary>
        public static VisualElement Entrada(VisualElement icone, string nome, string nota, VisualElement direita, Color? corNota = null, float espaco = 5f)
        {
            VisualElement linha = LinhaGuia(icone ?? new VisualElement(), nome, nota, corNota ?? CremeSuave, direita, espaco);
            linha.style.minHeight = 38;
            // Num quadro, o nome e a nota quebram em vez de sair cortados.
            foreach (VisualElement parte in linha.Children())
                if (parte != icone && parte != direita)
                    foreach (VisualElement l in parte.Children())
                    {
                        l.style.whiteSpace = WhiteSpace.Normal;
                        l.style.overflow = Overflow.Visible;
                        l.style.flexShrink = 0;
                    }
            return linha;
        }

        /// <summary>Uma caixa de escolha (.boxcheck): marcada em verde, vazia, ou em parte (null). Sem
        /// clique, quem a contém é que escolhe.</summary>
        public static VisualElement Caixa(bool? marcada, System.Action clique, float lado = 28f)
        {
            var e = new VisualElement { name = "caixa", pickingMode = clique != null ? PickingMode.Position : PickingMode.Ignore };
            e.style.width = e.style.height = lado;
            e.style.flexShrink = 0;
            e.style.alignItems = Align.Center;
            e.style.justifyContent = Justify.Center;
            Color fundo = marcada == true ? Hex(0x8EB956) : marcada == null ? Hex(0xA2763F) : Hex(0x261F1A);
            e.style.backgroundColor = fundo;
            Border(e, Hex(0x1B1512), 2f);
            if (marcada == true) e.Add(Simbolo(Sinal.Certo, Hex(0x273218), 16f));
            else if (marcada == null)
            {
                var traco = new VisualElement { pickingMode = PickingMode.Ignore };
                traco.style.width = 10;
                traco.style.height = 3;
                traco.style.backgroundColor = Hex(0xFFECAC);
                e.Add(traco);
            }
            if (clique == null) return e;
            Color sobre = Color.Lerp(fundo, Color.white, 0.15f);
            e.RegisterCallback<PointerEnterEvent>(_ => e.style.backgroundColor = sobre);
            e.RegisterCallback<PointerLeaveEvent>(_ => e.style.backgroundColor = fundo);
            e.RegisterCallback<ClickEvent>(_ => { Sounds.Ui("select", 0.3f); clique(); });
            return e;
        }
    }
}
