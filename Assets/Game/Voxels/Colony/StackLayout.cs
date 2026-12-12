using System.Collections.Generic;
using Hearth.Voxels.Construction;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>How a stockpile cell's items pile up.</summary>
    public enum StackStyle : byte
    {
        /// <summary>Side by side, then a second layer, each a little turned (goods, tools).</summary>
        Heap = 0,
        /// <summary>Logs lying side by side, rows of 3, 2 and 1.</summary>
        Pyramid = 1,
        /// <summary>Bundles of planks, each layer across the one below.</summary>
        Crisscross = 2,
        /// <summary>Sacks and crates of produce: four on the ground, more on top in the middle.</summary>
        Mound = 3,
    }

    /// <summary>Where one model of a pile goes: across the cell (blocks, from its centre), which
    /// layer it lies in (the drawing knows how tall a model is), and how much it is turned.</summary>
    public struct StackPlace
    {
        public float2 Offset;
        public int Layer;
        public float TurnDegrees;
    }

    /// <summary>
    /// The shape of a stockpile cell's pile, worked out apart from the drawing so it can be
    /// tested: more items never show fewer models, and a full cell (20) stands taller than a few.
    /// </summary>
    public static class StackLayout
    {
        public static StackStyle StyleOf(Item item) => item switch
        {
            Item.Log => StackStyle.Pyramid,
            Item.Plank => StackStyle.Crisscross,
            Item.Grain or Item.Flour or Item.Berries or Item.Apple or Item.Orange or Item.Mushroom
                or Item.Carrot or Item.Turnip or Item.Corn or Item.Pumpkin or Item.Flax or Item.Dye => StackStyle.Mound,
            _ => StackStyle.Heap,
        };

        /// <summary>Logs in a pyramid lie this far apart (blocks): three to a cell, so they are drawn
        /// a little smaller than a log carried in the hands (<see cref="ModelScale"/>).</summary>
        public const float PyramidSpacing = 0.34f;

        /// <summary>How big a model is drawn in a pile of this style.</summary>
        public static float ModelScale(StackStyle style) => style == StackStyle.Pyramid ? 0.68f : 1f;

        /// <summary>Most models a style shows (a full cell).</summary>
        public static int MostModels(StackStyle style) => style switch
        {
            StackStyle.Pyramid => 6,
            StackStyle.Crisscross => 6,
            StackStyle.Mound => 6,
            _ => 8,
        };

        /// <summary>How many models stand for a count of items: one at least, the most at a full
        /// cell (20), never fewer for more items.</summary>
        public static int Models(StackStyle style, int count)
        {
            if (count <= 0) return 0;
            int most = MostModels(style);
            return math.clamp((int)math.ceil(count * most / (float)Stockpile.SlotCapacity), 1, most);
        }

        /// <summary>The places of the models for a count of items.</summary>
        public static void Layout(StackStyle style, int count, List<StackPlace> places, int seed = 0)
        {
            places.Clear();
            int n = Models(style, count);
            for (int k = 0; k < n; k++)
            {
                var p = new StackPlace();
                switch (style)
                {
                    case StackStyle.Pyramid:
                    {
                        // Rows of 3, 2 and 1 along x, the logs lying along z.
                        int layer = k < 3 ? 0 : k < 5 ? 1 : 2;
                        int inRow = k < 3 ? k : k < 5 ? k - 3 : 0;
                        int rowLength = layer == 0 ? 3 : layer == 1 ? 2 : 1;
                        p.Offset = new float2((inRow - (rowLength - 1) * 0.5f) * PyramidSpacing, 0f);
                        p.Layer = layer;
                        break;
                    }
                    case StackStyle.Crisscross:
                    {
                        // Two bundles a layer, each layer turned a quarter from the one below.
                        int layer = k / 2;
                        float side = (k % 2) * 0.4f - 0.2f;
                        p.Offset = layer % 2 == 0 ? new float2(side, 0f) : new float2(0f, side);
                        p.Layer = layer;
                        p.TurnDegrees = layer % 2 == 0 ? 0f : 90f;
                        break;
                    }
                    case StackStyle.Mound:
                    {
                        // Four on the ground, then two on top in the middle.
                        if (k < 4)
                        {
                            p.Offset = new float2((k & 1) * 0.44f - 0.22f, (k >> 1) * 0.44f - 0.22f);
                            p.Layer = 0;
                        }
                        else
                        {
                            p.Offset = new float2((k - 4) * 0.3f - 0.15f, 0f);
                            p.Layer = 1;
                        }
                        p.TurnDegrees = ((k * 37 + seed * 13) % 7 - 3) * 4f;
                        break;
                    }
                    default:
                    {
                        int spot = k % 4;
                        p.Layer = k / 4;
                        p.Offset = n == 1 ? float2.zero : new float2((spot & 1) * 0.44f - 0.22f, (spot >> 1) * 0.44f - 0.22f);
                        p.TurnDegrees = ((k * 37 + seed * 13) % 7 - 3) * 9f + (p.Layer % 2) * 90f;
                        break;
                    }
                }
                places.Add(p);
            }
        }

        /// <summary>How many coin piles the strongbox shows for the colony's coins: none, then one,
        /// two and three as the treasury passes 50, 200 and 500.</summary>
        public static int CoinPiles(int coins) => coins >= 500 ? 3 : coins >= 200 ? 2 : coins >= 50 ? 1 : 0;
    }
}
