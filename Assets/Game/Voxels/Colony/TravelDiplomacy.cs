using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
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
            TurnHome(g, ref t, "a vila", config);
            return true;
        }

        /// <summary>
        /// H3-2: um grupo da vila (ou a carroça) que entra na área de interesse de uma vila rival ou
        /// inimiga é mandado de volta pela patrulha dela, ali na borda. O emissário e o socorro passam.
        /// </summary>
        bool RivalTurnsBack(Entity g, ref TravelGroup t, int lead, in VoxelWorldConfig config)
        {
            if (t.Faction != TravelFaction.Village || t.Homeward || t.Errand is TravelErrand.Embassy or TravelErrand.Rescue) return false;
            EntityManager em = EntityManager;
            DynamicBuffer<TravelStep> route = em.GetBuffer<TravelStep>(g);
            if (lead < 0 || lead >= route.Length || !Diplomacy.RivalLand(em, route[lead].Cell.xz, out string town)) return false;
            bool cart = em.HasComponent<TravelCart>(g);
            ColonyLog.Post(em, $"A patrulha de {town} mandou de volta {(cart ? "a carroça" : "o grupo")}: terra de rivais.", MessageKind.Danger, route[lead].Cell);
            TurnBack(g, ref t, "a vila", config);
            return true;
        }

        /// <summary>
        /// H3-2, hospedagem: um grupo da vila a até 30 blocos de uma vila amiga (0,35 ou mais) come e
        /// dorme lá, pagando 1 moeda por pessoa por parada; sem moedas, vale a regra da estrada.
        /// </summary>
        bool Lodging(Entity g, in TravelGroup t, List<Entity> people)
        {
            if (t.Faction != TravelFaction.Village) return false;
            EntityManager em = EntityManager;
            DynamicBuffer<TravelStep> route = em.GetBuffer<TravelStep>(g);
            if (route.Length == 0) return false;
            int3 at = route[math.clamp((int)t.Progress, 0, route.Length - 1)].Cell;
            if (!Diplomacy.Lodges(em, at.xz, out Entity town)) return false;
            Entity colony = Colony.Ensure(em);
            Treasury money = em.GetComponentData<Treasury>(colony);
            int cost = DiplomacyRules.LodgingCoins * people.Count;
            if (money.Coins < cost) return false;
            money.Coins -= cost;
            em.SetComponentData(colony, money);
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
