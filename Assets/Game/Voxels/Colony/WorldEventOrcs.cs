using Hearth.Voxels;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>De onde vem um orc de evento: o bando da cratera (H1-1), o clã em viagem, a guarda do acampamento do clã.</summary>
    public enum EventOrcKind : byte { Meteor, Clan, ClanGuard }

    /// <summary>
    /// Um orc de um evento mundial (H4-7) no mundo. Não é ataque à vila: vai em quem da vila está
    /// perto (na cratera, a até 40 do caminho do clã, no acampamento do clã) e, sem ninguém, faz o
    /// que o evento pede (leva o minério, volta à estrada, guarda o totem). Index: a cratera; Clan: o clã.
    /// </summary>
    public struct EventOrc : IComponentData
    {
        public EventOrcKind Kind;
        public int Index;
        /// <summary>A identidade do clã (nunca "os orcs" como facção única).</summary>
        public int Clan;
        public double QuietSince;
    }

    /// <summary>Um orc do bando que o acampamento do clã mandou contra a vila: ataca como invasor; caído, o clã perde 1.</summary>
    public struct ClanRaider : IComponentData
    {
        public int Clan;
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
            else if (o.Kind == EventOrcKind.ClanGuard)
            {
                if (!Migration.ClanCamp(em, out ClanCamp camp) || camp.Clan != o.Clan) { r.State = RaiderState.Gone; return; }
                centre = VillagerBody.Centre(camp.Center);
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
                case EventOrcKind.Clan:
                    // De volta à estrada quando o clã segue (Travel.Steer: a célula onde o grupo a toma).
                    if (Travel.Steer(em, e, r.Position, out int3 goal)) GoTo(e, ref r, goal, dt, now, ref world);
                    break;
                default:
                    if (math.distance(r.Position.xz, centre.xz) > 3f) GoTo(e, ref r, (int3)math.floor(centre), dt, now, ref world);
                    break;
            }
        }
    }
}
