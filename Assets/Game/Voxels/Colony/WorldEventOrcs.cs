using Hearth.Voxels;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>De onde vem um orc de evento: o bando da cratera (do acampamento mais perto dela) e o clã em viagem.</summary>
    public enum EventOrcKind : byte { Meteor, Clan }

    /// <summary>
    /// Um orc de um evento mundial (H4-7) no mundo. Não é ataque à vila: vai em quem da vila está
    /// perto (na cratera, a até 40 do caminho do clã) e, sem ninguém, faz o
    /// que o evento pede (leva o minério, saqueia o posto de passagem, volta à estrada). Index: a cratera; Clan: o clã.
    /// </summary>
    public struct EventOrc : IComponentData
    {
        public EventOrcKind Kind;
        public int Index;
        /// <summary>A identidade do clã (nunca "os orcs" como facção única).</summary>
        public int Clan;
        public double QuietSince;
    }

    public partial class RaidSystem
    {
        /// <summary>H4-7: o orc de um evento no mundo (ver EventOrc).</summary>
        void EventOrcWalk(Entity e, ref Raider r, float dt, double now, ref VoxelReader world)
        {
            EntityManager em = EntityManager;
            EventOrc o = em.GetComponentData<EventOrc>(e);
            float3 centre = r.Position;
            float reach = WorldEventRules.PassReach;
            if (o.Kind == EventOrcKind.Meteor)
            {
                DynamicBuffer<MeteorCrater> craters = Meteors.Craters(em);
                if (o.Index < 0 || o.Index >= craters.Length) { r.State = RaiderState.Gone; return; }
                MeteorCrater c = craters[o.Index];
                centre = new float3(c.Column.x + 0.5f, c.Carved ? c.Bottom + 1 : r.Position.y, c.Column.y + 0.5f);
                reach = WorldEventRules.ContestReach;
            }
            // Quem da vila está de pé ao alcance: vai nele (o golpe é o de todo invasor).
            Entity best = Entity.Null;
            float bestD = reach;
            float3 foe = default;
            foreach (var p in _standing)
            {
                if (!em.Exists(p.v) || !em.HasComponent<Villager>(p.v) || em.GetComponentData<Villager>(p.v).IsTrader) continue;
                float d = math.distance(p.at, centre);
                if (d >= bestD) continue;
                bestD = d;
                best = p.v;
                foe = p.at;
            }
            if (best != Entity.Null)
            {
                o.QuietSince = 0;
                r.State = RaiderState.Approach;
                em.SetComponentData(e, o);
                GoTo(e, ref r, (int3)math.floor(foe + new float3(0f, 0.01f, 0f)), dt, now, ref world);
                return;
            }
            if (o.QuietSince <= 0) o.QuietSince = now;
            em.SetComponentData(e, o);
            switch (o.Kind)
            {
                case EventOrcKind.Meteor:
                    // Ninguém da vila em pé: pegam o que há e vão embora.
                    if (now - o.QuietSince >= WorldEventRules.ClanQuietSeconds) { Meteors.OrcsLeave(em, o.Index); r.State = RaiderState.Gone; }
                    else GoTo(e, ref r, (int3)math.floor(centre), dt, now, ref world);
                    break;
                default:
                    // De passagem por um posto (EXTRA-11): cada um pega uma pilha antes de voltar à estrada.
                    if (r.LootCount == 0 && SackPost(e, ref r, dt, now, ref world)) break;
                    // De volta à estrada quando o clã segue (Travel.Steer: a célula onde o grupo a toma).
                    if (Travel.Steer(em, e, r.Position, out int3 goal)) GoTo(e, ref r, goal, dt, now, ref world);
                    break;
            }
        }

        /// <summary>O orc do clã de passagem vai à pilha mais perto do posto e a pega. Falso: não há posto ou pilha.</summary>
        bool SackPost(Entity e, ref Raider r, float dt, double now, ref VoxelReader world)
        {
            EntityManager em = EntityManager;
            int3 site = Migration.Of(em).Post;
            Entity post = site.Equals(int3.zero) ? Entity.Null : PostRaids.PostAt(em, site);
            if (post == Entity.Null) return false;
            Entity pile = NearestPileIn(em.GetComponentData<Outpost>(post).Place, r.Position, out int3 cell);
            if (pile == Entity.Null) return false;
            if (math.distance(r.Position, VillagerBody.Centre(cell)) < 1.8f)
            {
                Steal(ref r, pile);
                r.State = RaiderState.Approach; // segue com o clã
                return true;
            }
            GoTo(e, ref r, cell, dt, now, ref world);
            return true;
        }
    }
}
