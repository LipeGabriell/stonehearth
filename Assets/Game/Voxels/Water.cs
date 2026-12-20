using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels
{
    public static class Water
    {
        /// <summary>Water units in one full voxel. A cell holds 0..Max; transfers move whole units,
        /// so the total is conserved exactly. Water only moves sideways across a difference of two
        /// units, so settled water can keep a residual slope of one unit per cell: at 64 units that
        /// is 1/64 of a voxel, visually flat.</summary>
        public const byte Max = 64;
    }

    /// <summary>
    /// Water in one voxel, parallel to <see cref="VoxelCell"/> and in the same order. The buffer
    /// stays empty (no memory) on subchunks that never held water and is sized to the subchunk
    /// volume the first time water enters.
    /// </summary>
    [InternalBufferCapacity(0)]
    public struct WaterCell : IBufferElementData
    {
        public byte Amount;
    }

    /// <summary>Enabled when a subchunk's water surface may have changed and its water mesh needs rebuilding.</summary>
    public struct WaterMeshDirty : IComponentData, IEnableableComponent
    {
    }

    /// <summary>Set the water in one voxel (0..Water.Max), in world voxel coordinates. Debug and
    /// tools; the simulation then moves it. Ignored on solid or unloaded voxels.</summary>
    public struct WaterEditRequest : IBufferElementData
    {
        public int3 Voxel;
        public byte Amount;
    }

    /// <summary>A spring: keeps its voxel topped up, adding at most RatePerStep units per step.
    /// Inexhaustible, but never instantaneous; it only adds when its voxel is not full.</summary>
    public struct WaterSpring
    {
        public int3 Voxel;
        public byte RatePerStep;
    }

    /// <summary>Tuning of the water simulation. Created with defaults by WaterSimulationSystem.</summary>
    public struct WaterSettings : IComponentData
    {
        /// <summary>Simulation steps per second of game time.</summary>
        public float StepsPerSecond;
        /// <summary>When above zero, run exactly this many steps per update, ignoring time (tests).</summary>
        public int FixedStepsPerUpdate;
        /// <summary>Most active cells processed in one step; the rest wait for the next step, so a
        /// big flood advances more slowly instead of stalling the frame.</summary>
        public int MaxCellsPerStep;
        /// <summary>Share of every spring's flow lost to the dryness of the world (0: all of it runs;
        /// 0.7: a drought's worst). Set by the weather.</summary>
        public float SpringSlowdown;

        public static WaterSettings Default => new WaterSettings
        {
            StepsPerSecond = 8f,
            FixedStepsPerUpdate = 0,
            MaxCellsPerStep = 16384,
        };
    }

    /// <summary>Runtime state of the water simulation, owned by WaterSimulationSystem.</summary>
    public struct WaterState : IComponentData
    {
        /// <summary>Voxels whose water may move this step. Everything else is asleep.</summary>
        public NativeParallelHashSet<int3> Active;
        public NativeList<WaterSpring> Springs;
        /// <summary>Voxels whose falling water is counted (water wheels). Each step adds the units
        /// that fall out of the voxel into the one below: summed over a wheel's voxels, that is
        /// flow times drop. Whoever registers a voxel reads and resets its count.</summary>
        public NativeParallelHashMap<int3, int> FlowProbes;
        /// <summary>Steps run since the world started; also alternates the lateral order to avoid bias.</summary>
        public long Step;
        /// <summary>The first this many springs are the rivers' heads (made from the seed); the rest
        /// are dams' (saved with the game).</summary>
        public int HeadSprings;
    }
}
