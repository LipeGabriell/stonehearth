using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// O destino que deixa de existir com o grupo na estrada (BASE-2, lacuna M-002) e a expedição que volta
    /// quando a vila perdeu o estandarte (H2-6, lacuna M-016).
    /// </summary>
    public partial class TravelSystem
    {
        /// <summary>Quem vai a um posto vai ao marco dele: a até tantos blocos, o destino é ele (postos ficam a 150 uns dos outros).</summary>
        const float PostReach = 8f;

        /// <summary>
        /// O posto (ou a cidade) para onde este grupo ia foi abandonado ou esvaziado? Vale para quem ia morar
        /// lá, o reforço e a carroça da linha. A carroça mandada buscar o que sobrou na ruína segue.
        /// </summary>
        bool PostGone(Entity g, in TravelGroup t, out string name)
        {
            name = null;
            if (t.Faction != TravelFaction.Village || t.Homeward || t.Errand != TravelErrand.None) return false;
            EntityManager em = EntityManager;
            foreach (Entity e in Outposts.All(em))
            {
                Outpost p = em.GetComponentData<Outpost>(e);
                if (math.distance((float2)p.Site.xz, (float2)t.To.xz) > PostReach) continue;
                if (p.Phase != OutpostPhase.Ruin) { if (p.Phase == OutpostPhase.Lost) continue; name = null; return false; } // de pé, tomado ou refundado ali
                if (p.Leftovers == RuinChoice.Fetch && em.HasComponent<TravelCart>(g) && em.GetComponentData<TravelCart>(g).Cart == p.Cart) return false;
                name = Outposts.Name(em, e);
            }
            return name != null;
        }

        /// <summary>O nome do lugar de onde o grupo saiu, para a volta.</summary>
        string BackTo(int3 from)
        {
            Entity place = Settlements.Of(EntityManager, (float3)from);
            return place == Settlements.Village(EntityManager) ? "a vila" : Settlements.Name(EntityManager, place);
        }

        /// <summary>Expedições sem rota até outro lugar: seguem para a vila, sem perguntar de novo (não vai no save).</summary>
        readonly HashSet<Entity> _noRefuge = new HashSet<Entity>();

        /// <summary>
        /// A expedição de volta com a vila sem estandarte: vai ao posto ou cidade de pé mais perto dela, pela
        /// rota livre. Sem nenhum, ou sem rota, volta para a vila como sempre.
        /// </summary>
        void SeekRefuge(Entity g, ref TravelGroup t)
        {
            EntityManager em = EntityManager;
            if (t.Errand != TravelErrand.Expedition || !t.Homeward || t.Replanning || _noRefuge.Contains(g)) return;
            Entity village = Settlements.Village(em);
            if (!Banners.Lost(em) && !em.HasComponent<ColonyDefeat>(village)) return;
            if (Settlements.Of(em, (float3)t.To) != village) return; // já vai a um lugar de pé
            DynamicBuffer<TravelStep> route = em.GetBuffer<TravelStep>(g);
            int3 here = route[math.clamp((int)t.Progress, 0, route.Length - 1)].Cell;
            Entity best = Entity.Null;
            float bestD = float.MaxValue;
            foreach (Entity e in Outposts.All(em))
            {
                Outpost p = em.GetComponentData<Outpost>(e);
                float d = math.distance((float2)p.Site.xz, (float2)here.xz);
                if (p.Phase != OutpostPhase.Founded || d >= bestD) continue;
                best = e;
                bestD = d;
            }
            if (best == Entity.Null) return;
            int3 site = em.GetComponentData<Outpost>(best).Site;
            t.To = GroundAt(site, out int3 ground) ? ground : site;
            t.Destination = Travel.Label(Outposts.Name(em, best));
            FastHome(g, ref t);
            ColonyLog.Post(em, $"A vila está sem o estandarte: a expedição segue para {Outposts.Name(em, best)}.", MessageKind.Danger, site);
        }

        /// <summary>A volta sem rota livre segue pela rota que tem: o destino é o fim dela (quem tinha mudado de destino volta ao de antes).</summary>
        void KeepOldRoad(Entity g, ref TravelGroup t, in VoxelWorldConfig config)
        {
            DynamicBuffer<TravelStep> road = EntityManager.GetBuffer<TravelStep>(g);
            if (road.Length == 0) return;
            int3 end = road[road.Length - 1].Cell;
            if (math.distance((float2)end.xz, (float2)t.To.xz) <= PostReach) return;
            _noRefuge.Add(g);
            t.To = end;
            t.Destination = Travel.Label(BackTo(end));
            t.Arrive = ArriveIndex(road, t, config, g);
        }
    }
}
