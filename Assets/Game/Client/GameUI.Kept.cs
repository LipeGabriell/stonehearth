using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// O que o jogador está no meio de fazer numa janela, que se refaz sozinha a cada 1,2 s: a
    /// confirmação pedida e ainda não dada, a quantidade digitada, a lista de dentro rolada, o botão
    /// apertado. Como a rolagem da janela, isso fica fora dos elementos refeitos e some só quando
    /// outra janela, outra aba ou o fechar mudam de assunto.
    /// </summary>
    public partial class GameUI
    {
        readonly Dictionary<string, object> _kept = new Dictionary<string, object>();

        /// <summary>A escolha em andamento guardada com este nome, ou a inicial.</summary>
        T Kept<T>(string key, T start) => _kept.TryGetValue(key, out object v) && v is T held ? held : start;

        void Keep(string key, object value) => _kept[key] = value;

        /// <summary>O botão do mouse está apertado dentro da janela (arrastando, ou no meio de um clique): ela não
        /// é refeita até soltar, senão o que está na mão some.</summary>
        bool _windowHeld;

        void WatchWindowHeld()
        {
            _window.RegisterCallback<PointerDownEvent>(_ => _windowHeld = true, TrickleDown.TrickleDown);
            // Solto em qualquer lugar da tela; e o clique acontece antes de a janela poder ser refeita.
            _hud.RegisterCallback<PointerUpEvent>(_ => _windowHeld = false, TrickleDown.TrickleDown);
            _window.RegisterCallback<PointerUpEvent>(_ => _windowHeld = false, TrickleDown.TrickleDown);
            _window.RegisterCallback<PointerCancelEvent>(_ => _windowHeld = false, TrickleDown.TrickleDown);
            _window.RegisterCallback<PointerCaptureOutEvent>(_ => _windowHeld = false, TrickleDown.TrickleDown);
        }

        /// <summary>Solto fora da tela do jogo não chega evento nenhum: o próprio mouse diz se ainda está apertado.</summary>
        bool WindowHeld()
        {
            UnityEngine.InputSystem.Mouse mouse = UnityEngine.InputSystem.Mouse.current;
            if (_windowHeld && mouse != null && !mouse.leftButton.isPressed && !mouse.rightButton.isPressed && !mouse.middleButton.isPressed) _windowHeld = false;
            return _windowHeld;
        }

        /// <summary>A rolagem de cada lista de dentro da janela, na ordem delas (null: nada a repor).</summary>
        List<Vector2> _innerPending;

        void KeepInnerScrolls(bool sameWindow)
        {
            if (!sameWindow) { _innerPending = null; return; }
            if (_innerPending != null) return; // refeita de novo antes de repor: vale a que ainda ia voltar
            _innerPending = new List<Vector2>();
            _windowBody.contentContainer.Query<ScrollView>().ForEach(s => _innerPending.Add(s.scrollOffset));
        }

        void RestoreInnerScrolls(bool last)
        {
            if (_innerPending == null) return;
            var lists = _windowBody.contentContainer.Query<ScrollView>().ToList();
            // Outro número de listas: a janela mudou por dentro, e não dá para saber qual é qual.
            if (lists.Count == _innerPending.Count)
                for (int i = 0; i < lists.Count; i++) lists[i].scrollOffset = _innerPending[i];
            if (last) _innerPending = null;
        }
    }
}
