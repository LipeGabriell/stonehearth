using System;
using System.Collections.Generic;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;

namespace Hearth.Village
{
    /// <summary>
    /// O que a H3-5 salva: o movimento do estoque dos últimos dias de cada assentamento (na ordem de
    /// Settlements.Ordered) e, da aba Travando, desde quando cada coisa está parada e as linhas
    /// silenciadas. As cargas que esperam no chão vão com o próprio item (GroundDto.waiting).
    /// </summary>
    [Serializable]
    public class StockFlowSave
    {
        [Serializable] public class RowDto { public int day, item, cause, into, outOf; }
        [Serializable] public class PlaceDto { public int settlement; public double since; public List<RowDto> rows = new List<RowDto>(); public List<int> lastOut = new List<int>(); }
        [Serializable] public class TimeDto { public string key; public double at; public bool silenced; }

        public List<PlaceDto> places = new List<PlaceDto>();
        public List<TimeDto> times = new List<TimeDto>();

        public static StockFlowSave Capture(EntityManager em)
        {
            var save = new StockFlowSave();
            List<Entity> order = Settlements.Ordered(em);
            for (int i = 0; i < order.Count; i++)
            {
                if (!em.HasComponent<StockLedger>(order[i]) || !em.HasBuffer<StockFlow>(order[i])) continue;
                var place = new PlaceDto { settlement = i, since = em.GetComponentData<StockLedger>(order[i]).Since };
                foreach (StockFlow r in em.GetBuffer<StockFlow>(order[i], true))
                    place.rows.Add(new RowDto { day = r.Day, item = (int)r.Item, cause = (int)r.Cause, into = r.In, outOf = r.Out });
                if (em.HasBuffer<StockLastOut>(order[i])) // item e dia, em pares
                    foreach (StockLastOut l in em.GetBuffer<StockLastOut>(order[i], true)) { place.lastOut.Add((int)l.Item); place.lastOut.Add(l.Day); }
                save.places.Add(place);
            }
            Entity colony = Colony.Ensure(em);
            if (em.HasBuffer<StuckTime>(colony))
                foreach (StuckTime t in em.GetBuffer<StuckTime>(colony, true))
                    save.times.Add(new TimeDto { key = t.Key.ToString(), at = t.At, silenced = t.Silenced });
            return save;
        }

        public static void Restore(EntityManager em, StockFlowSave save)
        {
            Entity colony = Colony.Ensure(em);
            if (em.HasBuffer<StuckTime>(colony)) em.GetBuffer<StuckTime>(colony).Clear();
            if (save == null) return;
            List<Entity> order = Settlements.Ordered(em);
            foreach (PlaceDto p in save.places)
            {
                if (p.settlement < 0 || p.settlement >= order.Count) continue;
                Entity place = order[p.settlement];
                // Counted espera a primeira contagem das pilhas carregadas (Started falso).
                var ledger = new StockLedger { Since = p.since };
                if (em.HasComponent<StockLedger>(place)) em.SetComponentData(place, ledger); else em.AddComponentData(place, ledger);
                DynamicBuffer<StockFlow> rows = em.HasBuffer<StockFlow>(place) ? em.GetBuffer<StockFlow>(place) : em.AddBuffer<StockFlow>(place);
                rows.Clear();
                foreach (RowDto r in p.rows)
                    rows.Add(new StockFlow { Day = r.day, Item = (Item)r.item, Cause = (FlowCause)r.cause, In = r.into, Out = r.outOf });
                DynamicBuffer<StockLastOut> last = em.HasBuffer<StockLastOut>(place) ? em.GetBuffer<StockLastOut>(place) : em.AddBuffer<StockLastOut>(place);
                last.Clear();
                for (int i = 0; i + 1 < p.lastOut.Count; i += 2) last.Add(new StockLastOut { Item = (Item)p.lastOut[i], Day = p.lastOut[i + 1] });
            }
            if (save.times.Count == 0) return;
            DynamicBuffer<StuckTime> times = em.HasBuffer<StuckTime>(colony) ? em.GetBuffer<StuckTime>(colony) : em.AddBuffer<StuckTime>(colony);
            foreach (TimeDto t in save.times) times.Add(new StuckTime { Key = Bottlenecks.KeyOf(t.key ?? ""), At = t.at, Silenced = t.silenced });
        }
    }
}
