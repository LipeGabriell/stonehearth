using System.Collections.Generic;
using Hearth.Village;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// O que é de toda janela: a faixa do cabeçalho na cor da família da barra (pranchas cidade-geral,
    /// moradores-lista, diario-dias) e o que a janela cobre do HUD. Um cartão que ficaria cortado atrás
    /// dela se recolhe inteiro e o tempo dele para; ao lado do botão do que está travando aparece quantos
    /// avisos esperam, e um clique fecha a janela e os traz de volta.
    /// </summary>
    public partial class GameUI
    {
        Cozy.Familia? _headFamily;
        bool _headPainted;
        /// <summary>A janela refeita agora traz o próprio cabeçalho (a ficha de uma pessoa): o comum fica escondido.</summary>
        bool _headOwn;

        /// <summary>A família da janela aberta (null: as que não são da barra, com o cabeçalho escuro).</summary>
        Cozy.Familia? WindowFamily() => _windowKind switch
        {
            "cidade" => _windowTab == "Vizinhos" ? Cozy.Familia.Vizinhos : _windowTab == "Diário" ? Cozy.Familia.Diario : Cozy.Familia.Cidade,
            "postos" or "vila" or "fogueira" => Cozy.Familia.Cidade,
            "moradores" => Cozy.Familia.Moradores,
            _ => null,
        };

        /// <summary>Pinta o cabeçalho da janela na cor da família, com a luz do meio em blocos.</summary>
        void PaintHead()
        {
            VisualElement head = _windowTitle.parent;
            _headFamily = WindowFamily();
            head.style.display = _headOwn ? DisplayStyle.None : DisplayStyle.Flex;
            _headOwn = false;
            if (!_headPainted)
            {
                _headPainted = true;
                head.generateVisualContent += ctx =>
                {
                    if (!_headFamily.HasValue) return;
                    float w = head.layout.width, h = head.layout.height;
                    if (float.IsNaN(w) || w <= 0f) return;
                    (Color body, Color light, Color dark) = Cozy.Faixa(_headFamily.Value);
                    Painter2D p = ctx.painter2D;
                    const int blocks = 12;
                    for (int i = 0; i < blocks; i++)
                    {
                        float away = Mathf.Abs((i + 0.5f) / blocks - 0.55f) / 0.55f;
                        Block(p, w * i / blocks, 0f, w / blocks + 0.5f, h, Color.Lerp(Color.Lerp(body, light, 0.12f), dark, Mathf.Clamp01(away * 0.75f)));
                    }
                    Block(p, 0f, 0f, w, 3f, light);
                    Block(p, 0f, h - 4f, w, 4f, dark);
                };
            }
            head.style.backgroundColor = _headFamily.HasValue ? Cozy.Faixa(_headFamily.Value).Fundo : Cozy.CabecalhoFundo;
            head.style.borderBottomColor = _headFamily.HasValue ? Cozy.Faixa(_headFamily.Value).Escuro : Cozy.CabecalhoLinha;
            _windowTitle.style.color = _headFamily.HasValue ? Cozy.FaixaTitulo : Cozy.Mel;
            head.MarkDirtyRepaint();
        }

        static void Block(Painter2D p, float x, float y, float w, float h, Color c)
        {
            p.fillColor = c;
            p.BeginPath();
            p.MoveTo(new Vector2(x, y));
            p.LineTo(new Vector2(x + w, y));
            p.LineTo(new Vector2(x + w, y + h));
            p.LineTo(new Vector2(x, y + h));
            p.ClosePath();
            p.Fill();
        }

        // ------------------------------------------------------------------ o que a janela cobre

        VisualElement _waiting;
        Label _waitingCount;
        readonly HashSet<VisualElement> _tucked = new HashSet<VisualElement>();
        float _tuckedAt;
        bool _tuckWatched;

        /// <summary>Um cartão que nasce, cresce ou muda de lugar (e a janela também) se recolhe no mesmo quadro,
        /// sem esperar a próxima atualização do HUD.</summary>
        void WatchTucked()
        {
            if (_tuckWatched || _window == null || _bulletins == null || _unitFrame == null) return;
            _tuckWatched = true;
            foreach (VisualElement e in new[] { _window, _submenu, _bulletins, _unitFrame, _alertas, _mini })
                e?.RegisterCallback<GeometryChangedEvent>(_ => TuckBehindWindow());
        }

        /// <summary>Recolhido atrás da janela agora? (testes)</summary>
        public bool Tucked(VisualElement e) => _tucked.Contains(e);

        /// <summary>A cada quadro do HUD: recolhe o que a janela cortaria, devolve o que ela não cobre mais.</summary>
        void TuckBehindWindow()
        {
            WatchTucked();
            float now = Time.unscaledTime;
            float dt = Mathf.Min(1f, now - _tuckedAt);
            _tuckedAt = now;
            // Uma janela, ou um menu aberto sobre a barra (o tecido, o painel de madeira e o cartão de cima).
            _covers.Clear();
            void Cover(VisualElement e)
            {
                if (e != null && e.resolvedStyle.display == DisplayStyle.Flex && e.worldBound.width > 1f && e.worldBound.height > 1f) _covers.Add(e.worldBound);
            }
            if (WindowOpen) Cover(_window);
            else if (!string.IsNullOrEmpty(_submenuKind)) { Cover(_submenu); Cover(_acima); }
            int hidden = 0;
            Tuck(_bulletins);
            Tuck(_unitFrame);
            Tuck(_mini); // EXTRA-4: recolhido ao cabeçalho, ainda fica acima da barra nas telas estreitas
            VisualElement column = _alertas?.parent; // a previsão, o corte da vista, os alertas, os itens fixados
            if (column != null)
                for (int i = 1; i < column.childCount; i++) Tuck(column[i]); // o relógio (0) fica acima de toda janela
            if (_tucked.Contains(_bulletins))
            {
                // Quem espera atrás não vence: os cartões que somem sozinhos param no tempo.
                for (int i = 0; i < _bulletinCards.Count; i++)
                {
                    Bulletin b = _bulletinCards[i];
                    b.Until += dt;
                    _bulletinCards[i] = b;
                }
                hidden += _bulletinCards.Count;
                if (_immigrant.style.display == DisplayStyle.Flex) hidden++;
                if (_encounter.style.display == DisplayStyle.Flex) hidden++;
            }
            if (_alertas != null && _tucked.Contains(_alertas)) hidden += _listaAlertas.Count;
            ShowWaiting(hidden);
        }

        readonly List<Rect> _covers = new List<Rect>();

        void Tuck(VisualElement e)
        {
            if (e == null) return;
            bool covered = false;
            if (_covers.Count > 0)
            {
                // O lugar dele no HUD, sem o desvio de quem já está recolhido.
                Rect at = e.parent != null ? e.parent.LocalToWorld(e.layout) : e.worldBound;
                if (at.width > 1f && at.height > 1f)
                    foreach (Rect over in _covers)
                        covered |= at.xMax > over.xMin + 1f && at.xMin < over.xMax - 1f && at.yMax > over.yMin + 1f && at.yMin < over.yMax - 1f;
            }
            if (covered == _tucked.Contains(e)) return;
            // Fora da tela, com o lugar guardado: as medidas e as contas dos cartões seguem iguais, e nada invisível leva clique.
            e.style.translate = covered ? new Translate(-9000, 0) : new Translate(0, 0);
            if (covered) _tucked.Add(e); else _tucked.Remove(e);
        }

        /// <summary>Quantos avisos esperam atrás da janela, ao lado do botão do que está travando.</summary>
        void ShowWaiting(int n)
        {
            if (_waiting == null)
            {
                if (_stuckButton?.parent == null) return;
                _waiting = HudPanel(Cozy.Row(0), 12f, 6f);
                _waiting.name = "avisos-esperando";
                _waiting.style.alignItems = Align.Center;
                _waiting.style.minHeight = 36;
                _waiting.style.marginRight = 8;
                _waiting.tooltip = "Avisos atrás do que está aberto: clique para fechar e ver";
                _waiting.RegisterCallback<ClickEvent>(_ => { Sounds.Ui("click", 0.3f); if (WindowOpen) CloseWindow(); else CloseSubmenu(); });
                _waiting.Add(Cozy.Icon("icons/sino", Cozy.Mel, 24f));
                _waitingCount = Cozy.Txt("", 14f, Cozy.Creme);
                _waitingCount.style.marginLeft = 7;
                _waitingCount.pickingMode = PickingMode.Ignore;
                _waiting.Add(_waitingCount);
                _stuckButton.parent.Insert(0, _waiting);
            }
            _waiting.style.display = n > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            if (n > 0) _waitingCount.text = n.ToString();
        }
    }
}
