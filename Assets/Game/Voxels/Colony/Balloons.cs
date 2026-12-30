using Hearth.Voxels.Construction;
using Unity.Entities;

namespace Hearth.Village
{
    /// <summary>Moments a villager's balloon shows (the client draws them; the game only says what
    /// happened). Add new kinds at the end.</summary>
    public enum BalloonCueKind : byte
    {
        None = 0,
        /// <summary>A traveller bought at the stall: Value coins, for Item.</summary>
        Sale = 1,
        /// <summary>Better at their trade: Value is the new level.</summary>
        LevelUp = 2,
        /// <summary>Handed a fruit to someone (Item).</summary>
        GaveFruit = 3,
        /// <summary>Was given a fruit (Item).</summary>
        GotFruit = 4,
        /// <summary>A visitor came into the village (a trader, a traveller).</summary>
        Arrived = 5,
        /// <summary>BASE-5, 3.16: um chamado na luta (Value: FightCall). O que ele muda já foi decidido; o balão só mostra.</summary>
        Call = 6,
    }

    /// <summary>One moment for a balloon, waiting for the client to show it.</summary>
    public struct BalloonCue : IBufferElementData
    {
        public Entity Who;
        public BalloonCueKind Kind;
        public int Value;
        public Item Item;
    }

    /// <summary>The game's side of the villagers' balloons: it notes what happened to whom, and
    /// the client (VillagerBalloons) shows it and takes it off the list.</summary>
    public static class Balloons
    {
        /// <summary>Most cues kept while nobody shows them (tests, the game minimised).</summary>
        public const int Kept = 48;

        public static void Cue(EntityManager em, Entity who, BalloonCueKind kind, int value = 0, Item item = default)
        {
            Entity colony = Colony.Ensure(em);
            if (!em.HasBuffer<BalloonCue>(colony)) return;
            DynamicBuffer<BalloonCue> cues = em.GetBuffer<BalloonCue>(colony);
            if (cues.Length >= Kept) cues.RemoveAt(0);
            cues.Add(new BalloonCue { Who = who, Kind = kind, Value = value, Item = item });
        }
    }
}
