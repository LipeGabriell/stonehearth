using System.Collections.Generic;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;

namespace Hearth.Village
{
    /// <summary>Food that keeps and food that does not: fruit and berries go in about a week in
    /// the open, bread a little slower, grain and flour keep. Chests slow it to a quarter; the mice
    /// in the fullest open pile speed it a little. Never more than a nuisance.</summary>
    public static class Spoilage
    {
        /// <summary>Share of freshness lost a day in an open pile.</summary>
        public static float PerDay(Item item) => item switch
        {
            // Raw food goes fast (as in Stonehearth); prepared food keeps much longer.
            Item.Fish or Item.Meat or Item.BlindFish => 0.34f,
            Item.Berries or Item.Mushroom => 0.25f,
            Item.Apple or Item.Orange or Item.Egg => 0.2f,
            Item.Carrot or Item.Turnip or Item.Corn => 0.1f,
            Item.Pumpkin => 0.07f,
            Item.RoastFish => 0.06f,
            Item.Stew or Item.ApplePie => 0.05f,
            Item.Bread => 0.04f,
            // Milk goes off in two days wherever it is (only the ice box, H4-3, keeps it).
            Item.Milk => HerdRules.MilkSpoilPerDay,
            // H4-3: o gelo derrete em 3 dias em estoque comum (no bioma Frio, ou perto da caixa ou da câmara, não).
            Item.Ice => 1f / ColdStoreRules.IceMeltDays,
            _ => 0f,
        };

        /// <summary>Chests, pots and mice change how fast it goes; milk goes in two days whatever, and ice melts.</summary>
        static bool KeepsAnywhere(Item item) => item != Item.Milk && item != Item.Ice;

        /// <summary>How fast food spoils with this many pots in the stockpiles (1 none, 0.5 with ten or more).</summary>
        public static float PotFactor(int pots) => Unity.Mathematics.math.max(0.5f, 1f - 0.05f * pots);

        /// <summary>Chests and crates: a quarter of the open rate.</summary>
        public const float ProtectedFactor = 0.25f;
        /// <summary>The mice in the open pile with the most food.</summary>
        public const float MiceFactor = 1.2f;

        /// <summary>One day passes for all the food: what reaches the end goes, grouped in one note.</summary>
        public static void Day(EntityManager em, float days = 1f)
        {
            var lost = new Dictionary<Item, int>();
            // H4-3: a caixa de gelo (com gelo) e a câmara fria guardam o que está perto.
            double now = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;
            var keepers = new List<(Unity.Mathematics.float3 At, float Reach)>();
            ColdStore.Keepers(em, now, keepers);
            using (var q = em.CreateEntityQuery(typeof(Stockpile), typeof(StockpileSlot)))
            using (var piles = q.ToEntityArray(Allocator.Temp))
            {
                // The mice: the open pile with the most food.
                Entity mice = Entity.Null;
                int most = 0;
                foreach (Entity p in piles)
                {
                    if (em.GetComponentData<Stockpile>(p).Protected) continue;
                    int food = 0;
                    foreach (StockpileSlot s in em.GetBuffer<StockpileSlot>(p)) if (s.Count > 0 && PerDay(s.Item) > 0f && s.Item != Item.Ice) food += s.Count;
                    if (food > most) { most = food; mice = p; }
                }
                // The potter's pots: food keeps longer, a little more for each pot (at most twice as long).
                int pots = 0;
                foreach (Entity p in piles) pots += StockpileOps.Count(em.GetBuffer<StockpileSlot>(p), Item.Pot);
                float kept = PotFactor(pots);
                foreach (Entity p in piles)
                {
                    float factor = (em.GetComponentData<Stockpile>(p).Protected ? ProtectedFactor : p == mice ? MiceFactor : 1f) * kept;
                    Stockpile pile = em.GetComponentData<Stockpile>(p);
                    int coldPlace = -1; // o bioma Frio, olhado só se houver gelo na pilha
                    // H4-3: a pilha com algum bloco ao alcance da caixa com gelo ou da câmara fica toda guardada.
                    bool keptPile = false;
                    DynamicBuffer<StockpileSlot> look = em.GetBuffer<StockpileSlot>(p);
                    for (int i = 0; i < look.Length && keepers.Count > 0 && !keptPile; i++) keptPile = ColdStore.Kept(keepers, pile.SlotCell(i));
                    DynamicBuffer<StockpileSlot> slots = em.GetBuffer<StockpileSlot>(p);
                    for (int i = 0; i < slots.Length; i++)
                    {
                        StockpileSlot s = slots[i];
                        float rate = PerDay(s.Item);
                        if (s.Count <= 0 || rate <= 0f) continue;
                        if (keptPile) continue;
                        if (s.Item == Item.Ice)
                        {
                            if (coldPlace < 0) coldPlace = ColdStore.ColdPlace(em, pile.Min) ? 1 : 0;
                            if (coldPlace == 1) continue;
                        }
                        s.Spoil += rate * (KeepsAnywhere(s.Item) ? factor : 1f) * days;
                        if (s.Spoil >= 1f)
                        {
                            lost.TryGetValue(s.Item, out int n);
                            lost[s.Item] = n + s.Count;
                            StockFlows.TakeFrom(em, p, s.Item, FlowCause.Lost, s.Count);
                            s.Count = 0;
                            s.Spoil = 0f;
                        }
                        slots[i] = s;
                    }
                }
            }
            using (var q = em.CreateEntityQuery(typeof(GroundItem)))
            using (var ground = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in ground)
                {
                    GroundItem g = em.GetComponentData<GroundItem>(e);
                    float rate = PerDay(g.Item);
                    if (rate <= 0f || g.ReservedBy != Entity.Null) continue;
                    if (keepers.Count > 0 && ColdStore.Kept(keepers, g.Cell)) continue;
                    g.Spoil += rate * days;
                    if (g.Spoil >= 1f)
                    {
                        lost.TryGetValue(g.Item, out int n);
                        lost[g.Item] = n + g.Count;
                        em.DestroyEntity(e);
                        continue;
                    }
                    em.SetComponentData(e, g);
                }
            if (lost.Count == 0) return;
            // Ofícios: estraga a pior peça primeiro (os registros que ficaram sem unidade saem, os piores antes).
            foreach (Entity place in Settlements.Ordered(em))
                foreach (var pair in lost) Pieces.Trim(em, place, pair.Key);
            var text = new System.Text.StringBuilder("Estragou: ");
            bool first = true;
            foreach (var pair in lost)
            {
                if (!first) text.Append(", ");
                text.Append(pair.Value).Append(' ').Append(ItemCatalog.Name(pair.Key).ToLowerInvariant());
                first = false;
            }
            text.Append(lost.Count == 1 && lost.ContainsKey(Item.Ice) ? ". O gelo derrete fora do frio; a caixa de gelo e a câmara fria o guardam." : ". Baús guardam a comida por mais tempo.");
            ColonyLog.Post(em, text.ToString(), MessageKind.Work);
        }
    }

    /// <summary>Once a day, in the morning, the food ages.</summary>
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    public partial class FoodSpoilSystem : SystemBase
    {
        int _lastDay = -1;

        protected override void OnCreate() => RequireForUpdate<WorldTime>();

        protected override void OnUpdate()
        {
            WorldTime time = SystemAPI.GetSingleton<WorldTime>();
            int day = time.Day;
            if (_lastDay < 0) { _lastDay = day; return; }
            if (day == _lastDay) return;
            float days = day - _lastDay;
            _lastDay = day;
            Spoilage.Day(EntityManager, days);
        }
    }
}
