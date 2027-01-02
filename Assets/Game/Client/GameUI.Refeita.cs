using System.Collections.Generic;
using System.Diagnostics;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// A janela que se refaz sozinha a cada 1,2 s, sem tranco e sem trocar o que não mudou. A versão nova é montada
    /// fora da tela num quadro; nos seguintes, aos poucos, é comparada com a que está nela. Se mostra exatamente o
    /// mesmo, a da tela fica (nada é medido nem pintado de novo, e o realce sob o mouse não pisca); se não, entra no
    /// lugar. Os botões guardam o que valia quando foram montados, então a da tela não envelhece na mão do jogador:
    /// é trocada quando o mouse entra nela, depois de um clique nela e, com o mouse parado em cima, a cada poucas
    /// conferências. O que o jogador faz (RenderWindow) continua aparecendo na hora.
    /// </summary>
    public partial class GameUI
    {
        /// <summary>Com o mouse em cima, quantas conferências iguais seguidas a janela fica sem ser trocada.</summary>
        const int StaleUnderPointer = 4;
        /// <summary>Quanto da comparação cabe num quadro.</summary>
        const double DraftMsPerFrame = 0.5;

        static readonly ProfilerMarker s_windowMarker = new ProfilerMarker("GameUI.Window");

        /// <summary>O que a janela na tela tem escrito, e como (0: ainda não lido; é lido quando o escrito se repete).</summary>
        ulong _windowWords, _windowLook;
        /// <summary>Conferências iguais desde a última troca.</summary>
        int _windowStale;
        bool _windowTouched, _pointerInWindow;

        ScrollView _draftBody;
        VisualElement _draftTabs, _draftFoot, _draftExtra, _draftOverlay, _draftIcon;
        enum DraftStep { None, Built, Comparing }
        DraftStep _draftStep;
        /// <summary>A janela e a aba da montagem em espera; trocar sem comparar (o jogador está mexendo nela); ela traz o próprio cabeçalho.</summary>
        string _draftOf;
        bool _draftForced, _draftHeadOwn;
        readonly List<VisualElement> _draftAll = new List<VisualElement>();
        int _draftRead;
        ulong _draftWords;
        WindowLook _draftLook;
        readonly Stopwatch _draftClock = new Stopwatch();

        /// <summary>Quantas vezes a janela foi trocada, e quantas ficou como estava por não ter mudado (testes).</summary>
        public int WindowSwaps { get; private set; }
        public int WindowKeeps { get; private set; }

        string WindowKey => _windowKind + "|" + _windowTab;
        bool WindowBusy() => Cozy.Typing || _treeHeld || WindowHeld();

        /// <summary>Uma janela que não guarda elementos dela para atualizar depois (o mapa, as árvores, o caminho
        /// guardam: montá-las fora da tela trocaria o que o jogo está atualizando).</summary>
        bool WindowDraftable() => _windowKind switch
        {
            "moradores" or "vila" or "postos" or "fogueira" or "armazem" or "cama" or "casa" or "animal" or "campo"
                or "arvore" or "moita" or "rocha" or "chao" or "selvagem" => true,
            "cidade" => _windowTab != "Mapa",
            "oficina" => _windowTab != GuideView,
            "ficha" => !_jobGrid,
            _ => false,
        };

        void WatchWindowPointer()
        {
            _window.RegisterCallback<PointerDownEvent>(_ => _windowTouched = true, TrickleDown.TrickleDown);
            _window.RegisterCallback<WheelEvent>(_ => _windowTouched = true, TrickleDown.TrickleDown);
            _window.RegisterCallback<KeyDownEvent>(_ => _windowTouched = true, TrickleDown.TrickleDown);
            _window.RegisterCallback<ClickEvent>(_ => _windowTouched = true, TrickleDown.TrickleDown);
            _window.RegisterCallback<NavigationSubmitEvent>(_ => _windowTouched = true, TrickleDown.TrickleDown);
            _window.RegisterCallback<PointerLeaveEvent>(_ => _pointerInWindow = false);
            _window.RegisterCallback<PointerEnterEvent>(_ =>
            {
                _pointerInWindow = true;
                if (_windowStale == 0) return;
                // Os botões voltam a valer o agora antes de o mouse chegar a um deles.
                _windowTouched = true;
                _window.schedule.Execute(() => { if (_windowStale > 0 && !WindowBusy()) RefreshWindow(); });
            });
        }

        /// <summary>A vez da janela: montada fora da tela agora, comparada nos próximos quadros (StepDraft).</summary>
        void RefreshWindow()
        {
            if (!WindowOpen) return;
            FinishDraft(); // com o jogo muito lento, a conferência passada pode não ter acabado
            if (!WindowDraftable() || WindowKey != _scrollOf)
            {
                RenderWindow();
                return;
            }
            if (_draftBody == null)
            {
                _draftBody = new ScrollView(ScrollViewMode.Vertical);
                _draftTabs = new VisualElement();
                _draftFoot = new VisualElement();
                _draftExtra = new VisualElement();
                _draftOverlay = new VisualElement();
                _draftIcon = new VisualElement();
            }
            using var _ = s_windowMarker.Auto();
            SwapDraft();
            try
            {
                ClearWindow();
                FillWindow();
            }
            finally { SwapDraft(); }
            _draftHeadOwn = _headOwn;
            _headOwn = false;
            _draftForced = _windowTouched;
            _windowTouched = false;
            _draftOf = WindowKey;
            _draftStep = DraftStep.Built;
        }

        /// <summary>Um quadro da conferência em andamento.</summary>
        void StepDraft(double budget = DraftMsPerFrame)
        {
            if (_draftStep == DraftStep.None) return;
            // Fechada, em outra aba, ou o jogador mexeu depois da montagem: ela já não vale.
            if (!WindowOpen || WindowKey != _draftOf || _draftOf != _scrollOf || _windowTouched || WindowBusy())
            {
                bool moved = WindowOpen && WindowKey != _scrollOf; // a montagem mudou de aba
                _windowTouched |= _draftForced;
                DropDraft();
                if (moved) RenderWindow();
                return;
            }
            using var _ = s_windowMarker.Auto();
            _draftClock.Restart();
            if (_draftStep == DraftStep.Built)
            {
                _draftAll.Clear();
                _draftWords = WordsOf(_draftHeadOwn, _draftOverlay, _draftIcon, _draftBody, _draftTabs, _draftFoot, _draftExtra, _draftAll);
                if (_draftForced || _draftWords != _windowWords) { TakeDraft(0UL); return; }
                _draftLook = WindowLook.New();
                _draftRead = 0;
                _draftStep = DraftStep.Comparing;
            }
            while (_draftRead < _draftAll.Count)
            {
                _draftLook.Styles(_draftAll[_draftRead++]);
                if (_draftClock.Elapsed.TotalMilliseconds >= budget) break;
            }
            if (_draftRead < _draftAll.Count) return;
            if (_draftLook.Value != _windowLook || (_pointerInWindow && _windowStale >= StaleUnderPointer)) { TakeDraft(_draftLook.Value); return; }
            DropDraft();
            _windowStale++;
            WindowKeeps++;
        }

        void FinishDraft()
        {
            while (_draftStep != DraftStep.None) StepDraft(double.MaxValue);
        }

        /// <summary>A montagem em espera entra no lugar da que está na tela.</summary>
        void TakeDraft(ulong look)
        {
            _draftStep = DraftStep.None;
            BeginWindow(out Vector2 scroll, out int turn);
            ClearWindow();
            Move(_draftBody, _windowBody);
            Move(_draftTabs, _windowTabs);
            Move(_draftFoot, _windowFoot);
            Move(_draftExtra, _windowExtra);
            Move(_draftOverlay, _windowOverlay);
            Move(_draftIcon, _windowIcon);
            _windowOverlay.pickingMode = _draftOverlay.pickingMode;
            _windowIcon.style.display = _draftIcon.style.display;
            _draftAll.Clear();
            _headOwn = _draftHeadOwn;
            EndWindow(_draftWords, look, scroll, turn);
        }

        /// <summary>Os montadores escrevem nos campos da janela: durante a montagem fora da tela, eles são outros.</summary>
        void SwapDraft()
        {
            (_windowBody, _draftBody) = (_draftBody, _windowBody);
            (_windowTabs, _draftTabs) = (_draftTabs, _windowTabs);
            (_windowFoot, _draftFoot) = (_draftFoot, _windowFoot);
            (_windowExtra, _draftExtra) = (_draftExtra, _windowExtra);
            (_windowOverlay, _draftOverlay) = (_draftOverlay, _windowOverlay);
            (_windowIcon, _draftIcon) = (_draftIcon, _windowIcon);
        }

        void DropDraft()
        {
            if (_draftStep == DraftStep.None) return;
            _draftStep = DraftStep.None;
            _draftAll.Clear();
            _draftBody.Clear();
            _draftTabs.Clear();
            _draftFoot.Clear();
            _draftExtra.Clear();
            _draftOverlay.Clear();
            _draftIcon.Clear();
        }

        static void Move(VisualElement from, VisualElement to)
        {
            while (from.childCount > 0) to.Add(from[0]);
        }

        /// <summary>O que uma janela recém-montada tem escrito (título, cabeçalho e as partes dela).</summary>
        ulong WordsOf(bool headOwn, VisualElement overlay, VisualElement icon, VisualElement body, VisualElement tabs, VisualElement foot, VisualElement extra, List<VisualElement> all)
        {
            WindowLook look = WindowLook.New();
            look.Add(WindowKey);
            look.Add(_windowTitle.text);
            look.Add(headOwn ? 2UL : 1UL);
            look.Add((ulong)overlay.pickingMode);
            look.Add(icon.style.display.value == DisplayStyle.None ? 2UL : 1UL);
            foreach (VisualElement part in new[] { body, tabs, foot, extra, overlay, icon })
            {
                look.Add((ulong)part.childCount);
                for (int i = 0; i < part.childCount; i++) look.Words(part[i], all);
            }
            return look.Value;
        }
    }
}
