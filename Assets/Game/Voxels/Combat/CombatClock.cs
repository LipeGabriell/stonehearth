using Hearth.Village;
using Hearth.Voxels.Construction;
using Unity.Entities;

namespace Hearth.Fighting
{
    /// <summary>
    /// O relógio das fichas: um segundo escrito numa ficha é um segundo na tela em 1x, para aviso, recarga,
    /// estado, passo e golpe. Sai do relógio do jogo (<see cref="WorldTime"/>), dividido pelo ritmo do
    /// calendário, então pausa e velocidade valem sozinhas e não há segunda fonte. Quem escreve ou lê ficha não
    /// precisa saber disso; quem ainda guarda prazos no relógio do jogo converte por <see cref="Rate"/>.
    /// </summary>
    public static class CombatClock
    {
        /// <summary>Quantos segundos do relógio do jogo passam por segundo na tela em 1x (dois, na partida).</summary>
        public static float Rate(in ColonyClock clock) => clock.EffectiveCalendarRate;

        public static float Rate(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            return em.HasComponent<ColonyClock>(colony) ? Rate(em.GetComponentData<ColonyClock>(colony)) : 1f;
        }

        /// <summary>Agora, no relógio das fichas.</summary>
        public static double Now(in WorldTime time, in ColonyClock clock) => time.Seconds / Rate(clock);

        public static double Now(EntityManager em) => em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds / Rate(em);
    }
}
