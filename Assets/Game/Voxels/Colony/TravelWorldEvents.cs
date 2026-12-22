using Hearth.Voxels;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Um grupo tirado da estrada por um evento (o clã que ataca de passagem): parado onde está.</summary>
    public struct GroupHeld : IComponentData
    {
        public double Since;
    }

    /// <summary>
    /// H4-7, do lado da viagem: o clã orc que migra é um grupo em viagem (BASE-2) mandado de longe
    /// por uma rota já traçada; ataca de passagem quem da vila está a até 40 blocos (sai da estrada,
    /// luta, e volta a ela quando não há mais ninguém), e a velocidade é a da carroça de suprimento.
    /// </summary>
    public partial class TravelSystem
    {
        /// <summary>O clã sai de uma borda por uma rota pronta (cada célula com o chão): o grupo, ou Null.</summary>
        public Entity SendClan(System.Collections.Generic.List<Entity> orcs, System.Collections.Generic.List<int3> route, float speed)
        {
            Entity g = SendFromAfar(orcs, route, TravelFaction.Orcs, TravelErrand.Migration, "o lugar do clã");
            if (g == Entity.Null) return g;
            TravelGroup t = EntityManager.GetComponentData<TravelGroup>(g);
            t.Speed = speed;
            EntityManager.SetComponentData(g, t);
            return g;
        }

        /// <summary>O clã para e sai da estrada onde está (a área tem de estar carregada). True quando saiu.</summary>
        public bool Halt(Entity g, double now)
        {
            EntityManager em = EntityManager;
            if (!em.Exists(g) || !em.HasComponent<TravelGroup>(g) || em.HasComponent<GroupHeld>(g)) return false;
            TravelGroup t = em.GetComponentData<TravelGroup>(g);
            if (t.State == TravelState.Meeting || t.State == TravelState.Planning) return false;
            int3 lead = Lead(g, t);
            if (!VoxelReader.Create(em).IsLoaded(lead)) return false;
            ComeOff(g);
            t = em.GetComponentData<TravelGroup>(g);
            t.State = TravelState.Stopped;
            em.SetComponentData(g, t);
            em.AddComponentData(g, new GroupHeld { Since = now });
            return true;
        }

        /// <summary>A luta de passagem acabou: os que sobraram voltam à estrada de onde saíram e seguem.</summary>
        public void Release(Entity g)
        {
            EntityManager em = EntityManager;
            if (!em.Exists(g) || !em.HasComponent<GroupHeld>(g)) return;
            em.RemoveComponent<GroupHeld>(g);
            TravelGroup t = em.GetComponentData<TravelGroup>(g);
            DynamicBuffer<TravelStep> route = em.GetBuffer<TravelStep>(g);
            int lead = math.clamp((int)t.Progress, 0, route.Length - 1);
            t.Board = lead;
            t.Rejoin = true;
            t.State = TravelState.Going;
            em.SetComponentData(g, t);
            DynamicBuffer<TravelMember> members = em.GetBuffer<TravelMember>(g);
            for (int i = 0; i < members.Length; i++)
            {
                TravelMember m = members[i];
                if (m.Stage == TravelStage.Afoot) m.Stage = TravelStage.ToStart;
                members[i] = m;
            }
        }

        /// <summary>Onde o grupo está agora na rota (a célula da frente).</summary>
        public int3 LeadOf(Entity g)
        {
            EntityManager em = EntityManager;
            if (!em.Exists(g) || !em.HasComponent<TravelGroup>(g)) return default;
            return Lead(g, em.GetComponentData<TravelGroup>(g));
        }
    }
}
