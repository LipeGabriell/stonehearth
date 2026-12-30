using Hearth.Fighting;
using Hearth.Village;
using UnityEngine;

namespace Hearth.Client
{
    /// <summary>
    /// O ponto de ligação das poses da esquiva (BASE-5, 3.15). O jogo já diz qual é o gesto e quando começou
    /// (<see cref="VillagerBody.Dodge"/>, <see cref="VillagerBody.DodgeAt"/>): passo lateral, salto lateral ou
    /// saída baixa. Enquanto os três desenhos aprovados não entram, fica a corrida de sempre.
    /// </summary>
    public static class DodgePoses
    {
        /// <param name="root">Os pés e o rumo do aldeão, antes do tronco, das mãos e das botas.</param>
        /// <returns>Se a pose desenhou as pernas (e a corrida de sempre não deve desenhá-las).</returns>
        public static bool Apply(in VillagerBody body, double now, ref Matrix4x4 root) => false;
    }
}
