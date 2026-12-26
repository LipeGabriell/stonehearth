using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Voxels.Construction
{
    /// <summary>
    /// A velocidade do jogo (pausa, 0,5×, 1×, 2×, 3×). A fonte única é <see cref="ColonyClock.TimeScale"/>;
    /// <c>Time.timeScale</c> é só a cópia dela para o Unity, e daí o tempo do quadro (Time.deltaTime,
    /// SystemAPI.Time.DeltaTime, _Time dos shaders) já chega na velocidade certa a todo mundo.
    /// Ninguém mais escreve <c>Time.timeScale</c> nem multiplica um tempo de quadro pela velocidade.
    /// Quem é da pessoa e não do mundo (câmera, interface, entrada, salvamento) usa o tempo sem escala.
    /// </summary>
    public static class GameSpeed
    {
        /// <summary>Troca a velocidade (0: pausa), já valendo para o próximo quadro.</summary>
        public static void Set(EntityManager em, float scale)
        {
            Entity colony = Colony.Ensure(em);
            ColonyClock clock = em.GetComponentData<ColonyClock>(colony);
            clock.TimeScale = math.max(0f, scale);
            em.SetComponentData(colony, clock);
            Apply(clock);
        }

        internal static void Apply(in ColonyClock clock)
        {
            float scale = math.max(0f, clock.TimeScale);
            if (Time.timeScale != scale) Time.timeScale = scale;
        }

        /// <summary>Sem vila (menu, mundo jogado fora): o tempo normal.</summary>
        internal static void Clear() => Time.timeScale = 1f;
    }

    /// <summary>Leva a velocidade da colônia ao relógio do Unity a cada quadro: vale também para quem mexe no
    /// ColonyClock direto (um save aberto em 2×, a vila que cai e para o tempo).</summary>
    [UpdateInGroup(typeof(InitializationSystemGroup), OrderFirst = true)]
    public partial class GameSpeedSystem : SystemBase
    {
        protected override void OnCreate() => RequireForUpdate<ColonyClock>();

        protected override void OnUpdate() => GameSpeed.Apply(SystemAPI.GetSingleton<ColonyClock>());

        protected override void OnDestroy() => GameSpeed.Clear();
    }
}
