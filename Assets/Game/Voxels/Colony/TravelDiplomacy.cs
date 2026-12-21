using System.Collections.Generic;
using Hearth.Voxels;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// A viagem da diplomacia (H3-2): o enviado vizinho e os guardas aliados saem de longe (a vila
    /// vizinha, fora de vista) já na estrada, por uma rota planejada; chegam como qualquer grupo.
    /// O emissário do jogador é um grupo da vila com o recado <see cref="TravelErrand.Embassy"/>.
    /// </summary>
    public partial class TravelSystem
    {
        /// <summary>
        /// Um grupo que sai de um lugar sem ninguém à vista (a vila vizinha): os membros já estão na
        /// estrada, no começo da rota. Null quando não dá.
        /// </summary>
        internal Entity SendFromAfar(IReadOnlyList<Entity> members, List<int3> route, TravelFaction faction, TravelErrand errand, string destination)
        {
            EntityManager em = EntityManager;
            if (route == null || route.Count < 2 || members.Count == 0 || _config.IsEmpty) return Entity.Null;
            LoadAnchors();
            Entity g = em.CreateEntity(typeof(TravelGroup), typeof(TravelStep), typeof(TravelMember));
            em.SetName(g, "TravelGroup");
            DynamicBuffer<TravelStep> steps = em.GetBuffer<TravelStep>(g);
            foreach (int3 c in route) steps.Add(new TravelStep { Cell = c });
            float speed = float.MaxValue;
            foreach (Entity m in members) speed = math.min(speed, TravelRules.SpeedOf(em, m));
            var t = new TravelGroup
            {
                From = route[0], To = route[route.Count - 1], State = TravelState.Going, Faction = faction,
                Errand = errand, Entry = -1, Destination = Travel.Label(destination), Speed = speed,
            };
            t.Arrive = ArriveIndex(em.GetBuffer<TravelStep>(g), t, _config.GetSingleton<VoxelWorldConfig>(), g);
            em.SetComponentData(g, t);
            for (int i = 0; i < members.Count; i++)
            {
                em.GetBuffer<TravelMember>(g).Add(new TravelMember { Member = members[i], Slot = i, Stage = TravelStage.OnRoad });
                em.AddComponentData(members[i], new OnJourney { Group = g });
                em.AddComponentData(members[i], new Travelling { Group = g, Slot = i });
            }
            Place(g, t);
            return g;
        }

        /// <summary>Um grupo vindo do save que estava na estrada (enviado, guardas aliados, bando de guerra): no mesmo ponto.</summary>
        internal Entity RestoreFromAfar(IReadOnlyList<Entity> members, List<int3> route, float progress, TravelFaction faction, TravelErrand errand, string destination, bool homeward)
        {
            EntityManager em = EntityManager;
            if (route == null || route.Count < 2 || members.Count == 0) return Entity.Null;
            Entity g = em.CreateEntity(typeof(TravelGroup), typeof(TravelStep), typeof(TravelMember));
            em.SetName(g, "TravelGroup");
            foreach (int3 c in route) em.GetBuffer<TravelStep>(g).Add(new TravelStep { Cell = c });
            float speed = float.MaxValue;
            foreach (Entity m in members) speed = math.min(speed, TravelRules.SpeedOf(em, m));
            var t = new TravelGroup
            {
                From = route[0], To = route[route.Count - 1], State = TravelState.Going, Faction = faction,
                Errand = errand, Entry = -1, Destination = Travel.Label(destination), Speed = speed,
                Progress = progress, Board = (int)progress, Homeward = homeward,
            };
            if (!_config.IsEmpty)
            {
                LoadAnchors();
                t.Arrive = ArriveIndex(em.GetBuffer<TravelStep>(g), t, _config.GetSingleton<VoxelWorldConfig>(), g);
            }
            else t.Arrive = route.Count - 1;
            em.SetComponentData(g, t);
            for (int i = 0; i < members.Count; i++)
            {
                em.GetBuffer<TravelMember>(g).Add(new TravelMember { Member = members[i], Slot = i, Stage = TravelStage.OnRoad });
                em.AddComponentData(members[i], new OnJourney { Group = g });
                em.AddComponentData(members[i], new Travelling { Group = g, Slot = i });
            }
            return g;
        }

        /// <summary>Um grupo da diplomacia chegou: o enviado sai da estrada e anda até o estandarte;
        /// os guardas aliados que voltam somem em casa. Verdadeiro quando tratou dele.</summary>
        bool DiplomacyArrives(Entity g, int3 cell)
        {
            EntityManager em = EntityManager;
            if (em.HasComponent<EnvoyTrip>(g))
            {
                Envoys.Arrived(em, g, cell);
                return true;
            }
            if (em.HasComponent<NeighbourHome>(g))
            {
                NeighbourCaravans.Dissolve(em, g);
                return true;
            }
            if (em.GetComponentData<TravelGroup>(g).Errand == TravelErrand.WarBand) War.Arrived(em, g, cell); // e segue como chegada comum
            return false;
        }

        /// <summary>O emissário chegou à vila vizinha: a proposta vale ali, e ele volta (verdadeiro).</summary>
        bool EmissaryThere(Entity g, ref TravelGroup t, double now, in VoxelWorldConfig config)
        {
            if (t.Errand != TravelErrand.Embassy || t.Homeward) return false;
            Envoys.EmissaryArrived(EntityManager, g, now);
            TurnBack(g, ref t, "a vila", config);
            return true;
        }

        /// <summary>Manda de volta para a vila vizinha um grupo da facção Vizinho que está no mundo (guardas aliados).</summary>
        internal Entity SendNeighboursHome(IReadOnlyList<Entity> members, int3 gate, Entity town)
        {
            if (!Send(members, gate, TravelFaction.Neighbour, "a vila deles", TravelErrand.Home, out Entity g, out _) || g == Entity.Null) return Entity.Null;
            EntityManager.AddComponentData(g, new NeighbourHome { Town = town });
            return g;
        }
    }

    /// <summary>Um grupo da facção Vizinho voltando para casa: some ao chegar (os de fora não ficam no mundo).</summary>
    public struct NeighbourHome : IComponentData
    {
        public Entity Town;
    }
}
