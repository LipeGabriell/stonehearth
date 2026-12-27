using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// As peças das famílias Construir, Colocar, Colher e Zonas (interface lotes 6 a 8; pranchas construir-*,
    /// colocar-*, colher e zonas-*): o painel sobre a barra com a faixa da família, o trilho de categorias, o
    /// pergaminho das opções, a célula de uma peça e o botão de um menu de tecido.
    /// </summary>
    public static partial class Cozy
    {
        public static readonly Color TrilhoFundo = Hex(0x30231C), TrilhoItem = Hex(0x493126);
        public static readonly Color PapelFundo = Hex(0xE8C994), PapelFio = Hex(0xC89C65), PapelTitulo = Hex(0x542E1E), PapelTexto = Hex(0x442818), PapelNota = Hex(0x704525), PapelFalta = Hex(0xA33A22);
        public static readonly Color PecaFundo = Hex(0x463125), PecaEscolhida = Hex(0x63442D);

        /// <summary>O painel de madeira de uma família sobre a barra: a faixa com o ícone, o título, algo à direita
        /// e o fechar; o corpo é o que se acrescenta a ele.</summary>
        public static VisualElement PainelObra(string titulo, string icone, Familia familia, float largura, System.Action fechar, out VisualElement extra)
        {
            var painel = Moldura4(Column());
            painel.style.width = largura;
            painel.style.paddingLeft = painel.style.paddingRight = 12;
            painel.style.paddingTop = 12;
            painel.style.paddingBottom = 10;
            painel.pickingMode = PickingMode.Position;
            (Color fundo, Color claro, Color escuro) = Faixa(familia);
            var faixa = Row(0);
            faixa.name = "faixa";
            faixa.style.marginBottom = 9;
            faixa.style.height = 50;
            faixa.style.flexShrink = 0;
            faixa.style.paddingLeft = 13;
            faixa.style.paddingRight = 8;
            faixa.style.backgroundColor = fundo;
            faixa.style.borderTopWidth = 3;
            faixa.style.borderTopColor = claro;
            faixa.style.borderBottomWidth = 3;
            faixa.style.borderBottomColor = escuro;
            VisualElement i = Icone(icone, 36f);
            i.style.marginRight = 12;
            faixa.Add(i);
            Label t = Heading(titulo, 24f, FaixaTitulo);
            t.style.flexGrow = 1;
            faixa.Add(t);
            extra = Row(0);
            extra.style.marginBottom = 0;
            extra.style.marginRight = 9;
            faixa.Add(extra);
            Button x = BotaoGuia("", fechar, altura: 34f);
            x.Add(Simbolo(Sinal.Fechar, Creme, 13f));
            x.name = "obra-fechar";
            x.tooltip = "Fechar (Esc)";
            faixa.Add(x);
            painel.Add(faixa);
            return painel;
        }

        /// <summary>A coluna escura de um trilho de categorias (.rail).</summary>
        public static VisualElement Trilho(float largura)
        {
            var e = Column();
            e.style.width = largura;
            e.style.flexShrink = 0;
            e.style.marginRight = 9;
            e.style.paddingLeft = e.style.paddingRight = e.style.paddingTop = e.style.paddingBottom = 7;
            e.style.backgroundColor = TrilhoFundo;
            return e;
        }

        public static VisualElement ItemTrilho(VisualElement icone, string nome, bool aberto, System.Action abrir, float altura = 46f)
        {
            var e = Row(0);
            e.style.height = altura;
            e.style.flexShrink = 1;
            e.style.minHeight = 30;
            e.style.marginBottom = 4;
            e.style.paddingLeft = 9;
            e.style.paddingRight = 6;
            Color fundo = aberto ? Selecao : TrilhoItem;
            e.style.backgroundColor = fundo;
            if (aberto) BrilhoInterno(e, SelecaoBrilho, 3f);
            icone.pickingMode = PickingMode.Ignore;
            icone.style.marginRight = 9;
            e.Add(icone);
            Label l = Curto(Txt(nome, 15f, aberto ? SelecaoTinta : Creme));
            l.pickingMode = PickingMode.Ignore;
            e.Add(l);
            e.pickingMode = PickingMode.Position;
            Color sobre = Color.Lerp(fundo, Color.white, 0.1f);
            e.RegisterCallback<PointerEnterEvent>(_ => e.style.backgroundColor = sobre);
            e.RegisterCallback<PointerLeaveEvent>(_ => e.style.backgroundColor = fundo);
            e.RegisterCallback<ClickEvent>(_ => { Sounds.Ui("click", 0.3f); abrir(); });
            return e;
        }

        /// <summary>O pergaminho das opções (.paper).</summary>
        public static VisualElement FolhaOpcoes()
        {
            var e = Column();
            e.style.backgroundColor = PapelFundo;
            Border(e, Hex(0x2D1C16), 3f);
            BrilhoInterno(e, PapelFio, 4f);
            e.style.paddingLeft = e.style.paddingRight = 18;
            e.style.paddingTop = 12;
            e.style.paddingBottom = 12;
            e.style.flexGrow = 1;
            e.style.flexShrink = 1;
            e.style.flexBasis = 0;
            e.style.minWidth = 0;
            return e;
        }

        /// <summary>A célula de uma peça ou de um material (.piece): a miniatura, o nome e o que vai embaixo.</summary>
        public static VisualElement Peca(VisualElement arte, string nome, bool escolhida, bool apagada, System.Action escolher, float tamanhoNome = 14f)
        {
            var e = Column();
            e.style.alignItems = Align.Center;
            e.style.justifyContent = Justify.Center;
            e.style.paddingLeft = e.style.paddingRight = 3;
            e.style.paddingTop = e.style.paddingBottom = 5;
            Color fundo = escolhida ? PecaEscolhida : PecaFundo;
            e.style.backgroundColor = fundo;
            Border(e, escolhida ? Hex(0xFFC84F) : Hex(0x291C15), 3f);
            if (escolhida) BrilhoInterno(e, Hex(0x8F5928));
            arte.pickingMode = PickingMode.Ignore;
            if (apagada) arte.style.opacity = 0.6f;
            e.Add(arte);
            Label l = Txt(nome, tamanhoNome, apagada ? CremeSuave : Hex(0xFFEDCC), wrap: true);
            l.style.unityTextAlign = TextAnchor.MiddleCenter;
            l.style.alignSelf = Align.Stretch; // a largura da célula inteira: noutra escala o arredondamento não quebra a linha
            l.style.marginTop = 3;
            l.pickingMode = PickingMode.Ignore;
            e.Add(l);
            e.pickingMode = PickingMode.Position;
            Color sobre = Color.Lerp(fundo, Color.white, 0.09f);
            e.RegisterCallback<PointerEnterEvent>(_ => e.style.backgroundColor = sobre);
            e.RegisterCallback<PointerLeaveEvent>(_ => e.style.backgroundColor = fundo);
            e.RegisterCallback<ClickEvent>(_ => { Sounds.Ui("select", 0.3f); escolher(); });
            return e;
        }

        /// <summary>Um botão de um menu de tecido de uma linha (.tiles button): o ícone e o nome; o escolhido em mel claro.</summary>
        public static VisualElement BotaoTecido(string icone, string nome, bool escolhido, System.Action escolher, string dica = null, bool ultimo = false, float lado = 48f, float letra = 16f)
        {
            var b = Row(0);
            b.style.marginBottom = 0;
            b.style.marginRight = ultimo ? 0 : 7;
            b.style.height = 66;
            b.style.flexGrow = 1;
            b.style.flexShrink = 1;
            b.style.flexBasis = 0;
            b.style.justifyContent = Justify.Center;
            Color fundo = escolhido ? Hex(0xFFD576) : new Color(0.125f, 0.078f, 0.031f, 0.44f);
            b.style.backgroundColor = fundo;
            if (escolhido) BrilhoInterno(b, Hex(0xFFE8A6), 3f);
            else { b.style.borderBottomWidth = 3; b.style.borderBottomColor = new Color(0.14f, 0.09f, 0.035f, 0.33f); }
            VisualElement i = Icone(icone, lado);
            i.style.marginRight = 6;
            b.Add(i);
            Label l = Txt(nome, letra, escolhido ? Hex(0x482A19) : Hex(0xFFF0C9));
            l.pickingMode = PickingMode.Ignore;
            b.Add(l);
            b.tooltip = dica;
            b.pickingMode = PickingMode.Position;
            Color sobre = escolhido ? Color.Lerp(fundo, Color.white, 0.12f) : new Color(0.3f, 0.24f, 0.13f, 0.6f);
            b.RegisterCallback<PointerEnterEvent>(_ => b.style.backgroundColor = sobre);
            b.RegisterCallback<PointerLeaveEvent>(_ => b.style.backgroundColor = fundo);
            b.RegisterCallback<ClickEvent>(_ => { Sounds.Ui("select", 0.3f); escolher(); });
            return b;
        }

        /// <summary>O cartão que se abre sobre um menu de tecido (.above).</summary>
        public static VisualElement CartaoAcima(float largura)
        {
            var e = Column();
            e.style.width = largura;
            e.style.backgroundColor = Hex(0x402F23);
            Border(e, Hex(0x281C12), 4f);
            BrilhoInterno(e, Hex(0x997249));
            e.style.paddingLeft = e.style.paddingRight = 14;
            e.style.paddingTop = e.style.paddingBottom = 11;
            e.style.marginBottom = 10;
            e.pickingMode = PickingMode.Position;
            return e;
        }

        /// <summary>Uma imagem feita na hora (a miniatura de um modelo).</summary>
        public static VisualElement Imagem(Texture2D t, float lado)
        {
            var e = new VisualElement { pickingMode = PickingMode.Ignore };
            e.style.width = e.style.height = lado;
            e.style.flexShrink = 0;
            if (t != null) e.style.backgroundImage = new StyleBackground(t);
            return e;
        }
    }
}
