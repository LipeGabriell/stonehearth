using Hearth.Voxels.Construction;
using Unity.Entities;
using UnityEngine;

namespace Hearth.Voxels.Tests
{
    /// <summary>O estúdio das capturas e da prova das animações: a vila parada com as animações e os
    /// efeitos correndo. No jogo isso não existe (a pausa para tudo): só os testes separam os dois.</summary>
    public static class Estudio
    {
        /// <summary>A vila não anda (nenhum passo da simulação); animações e efeitos, a 1×.</summary>
        public static void PararVila(EntityManager em)
        {
            em.World.GetExistingSystemManaged<GameSpeedSystem>().Enabled = false;
            Colony.SetClock(em, new ColonyClock { TimeScale = 0f });
            Time.timeScale = 1f;
        }

        /// <summary>A vila quase parada (os sistemas seguem com um passo mínimo); animações e efeitos, a 1×.</summary>
        public static void VilaQuaseParada(EntityManager em) =>
            Colony.SetClock(em, new ColonyClock { FixedDeltaTime = 0.0002f, TimeScale = 1f });
    }
}
