using UnityEditor;
using UnityEngine;

namespace Hearth.Voxels.EditorTools
{
    /// <summary>As rodadas de teste (Unity sem janela) não tocam som: quem usa o computador não precisa ouvi-las. O jogo
    /// segue tocando por dentro, e o editor aberto na tela não muda.</summary>
    static class SilentTests
    {
        [InitializeOnLoadMethod]
        static void Mute()
        {
            if (!Application.isBatchMode) return;
            EditorUtility.audioMasterMute = true;
            // A aba do jogo devolve o som ao começar a partida: fica mudo mesmo assim.
            EditorApplication.playModeStateChanged += _ => EditorUtility.audioMasterMute = true;
            EditorApplication.update += () => { if (!EditorUtility.audioMasterMute) EditorUtility.audioMasterMute = true; };
            Debug.Log("[Testes] som mudo");
        }
    }
}
