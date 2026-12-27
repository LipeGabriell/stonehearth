using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// A ordem direta do jogador a um aldeão (BASE-3, H2-4; lacuna M-007): sobre algo de outro
    /// assentamento, ou de um posto tomado, é recusada com o motivo. Vale para mandar andar até um ponto,
    /// dar uma cama e pôr na equipe de uma máquina. Quem está em viagem não pertence a lugar nenhum.
    /// </summary>
    public static class DirectOrders
    {
        public const string Elsewhere = "é de outro lugar";

        /// <summary>Por que este aldeão não recebe uma ordem sobre esta célula (null: recebe).</summary>
        /// <param name="ground">Só andar até ali: o campo aberto, fora da área de todos, não é de ninguém.</param>
        public static string Refusal(EntityManager em, Entity v, int3 cell, bool ground = false)
        {
            var map = new SettlementMap();
            map.Refresh(em);
            if (map.Single) return null;
            Entity place = map.Of(cell);
            if (em.HasComponent<Settlement>(place))
            {
                Settlement s = em.GetComponentData<Settlement>(place);
                if (s.Kind == SettlementKind.Taken) return $"os orcs tomaram {Settlements.Name(em, place)}: mande retomar o posto";
                if (s.Kind == SettlementKind.Ruin) return ground ? null : "é de uma ruína";
                if (ground && place == map.Village && !Inside(em, s, cell)) return null;
            }
            return place == Settlements.HomeOf(em, v) ? null : Elsewhere;
        }

        static bool Inside(EntityManager em, in Settlement s, int3 cell)
        {
            int2 size = Settlements.ColumnSize(em);
            return math.cmax(math.abs(Settlements.ColumnOf(cell, size) - Settlements.ColumnOf(s.Centre, size))) <= s.Radius;
        }

        /// <summary>
        /// A cama para alguém (0: livre; Travellers.BedForTravellers: dos viajantes). Uma cama por pessoa:
        /// quem ganha esta larga a outra. Falso, e o motivo, para a cama de outro lugar.
        /// </summary>
        public static bool GiveBed(EntityManager em, Entity bed, int ownerId, out string why)
        {
            why = null;
            if (!em.Exists(bed) || !em.HasComponent<MechanicalPart>(bed)) { why = "a cama não existe mais"; return false; }
            if (ownerId > 0)
            {
                Entity v = ColonyLog.Find(em, ownerId);
                if (v != Entity.Null) why = Refusal(em, v, em.GetComponentData<MechanicalPart>(bed).Anchor);
                if (why != null) return false;
                using var q = em.CreateEntityQuery(typeof(BedOwner));
                using var beds = q.ToEntityArray(Allocator.Temp);
                foreach (Entity other in beds)
                    if (other != bed && em.GetComponentData<BedOwner>(other).OwnerId == ownerId) em.SetComponentData(other, new BedOwner());
            }
            if (em.HasComponent<BedOwner>(bed)) em.SetComponentData(bed, new BedOwner { OwnerId = ownerId });
            else em.AddComponentData(bed, new BedOwner { OwnerId = ownerId });
            return true;
        }
    }
}
