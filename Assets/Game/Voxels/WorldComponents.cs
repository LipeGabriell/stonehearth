using System;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels
{
    /// <summary>
    /// Singleton describing the finite world. Created once per game by <see cref="VoxelWorldBootstrap"/>.
    /// The world spans x in [0, WorldSizeInColumns.x * SubchunkSize.x), z likewise, and y in [MinY, MaxY).
    /// </summary>
    public struct VoxelWorldConfig : IComponentData
    {
        public ulong Seed;
        public int GeneratorVersion;

        /// <summary>Voxels per subchunk on each axis. Kept as data, not a constant, so layouts
        /// such as 16x16x16 and 16x32x16 can be compared in the profiler.</summary>
        public int3 SubchunkSize;

        /// <summary>Number of subchunk columns along x and z.</summary>
        public int2 WorldSizeInColumns;

        /// <summary>Lowest voxel y (inclusive) and highest (exclusive).</summary>
        public int MinY;
        public int MaxY;

        /// <summary>How the land is shaped (<see cref="TerrainStyles"/>): terraces and cliffs, or
        /// the natural relief under test.</summary>
        public byte TerrainStyle;

        public int SubchunkVolume => SubchunkSize.x * SubchunkSize.y * SubchunkSize.z;
    }

    /// <summary>
    /// The world map (eroded height, rivers, sea), built once by VoxelWorldBootstrap.CreateWorld
    /// on the config entity and disposed by SubchunkStreamingSystem when the ECS world goes away.
    /// </summary>
    public struct WorldMapData : IComponentData
    {
        public WorldMap Map;
    }

    /// <summary>Which subchunk this entity holds, in subchunk coordinates.</summary>
    public struct SubchunkCoord : IComponentData
    {
        public int3 Value;
    }

    /// <summary>Incremented on every voxel edit, so async work (meshing, navigation) can tell
    /// whether its result is stale.</summary>
    public struct SubchunkVersion : IComponentData
    {
        public uint EditVersion;
    }

    /// <summary>Enabled when the subchunk's visible faces may have changed: on load, on an edit
    /// inside it, or on an edit/load/unload touching its border.</summary>
    public struct MeshDirty : IComponentData, IEnableableComponent
    {
    }

    /// <summary>
    /// Enabled on a subchunk whose column is loaded only for the simulation (kept by an anchor
    /// that does not draw, far from the camera): it has its cells but no mesh, and edits there do
    /// not ask for one. Disabled (or absent) on subchunks that are drawn.
    /// </summary>
    public struct DataOnly : IComponentData, IEnableableComponent
    {
    }

    /// <summary>
    /// The columns currently loaded only as data (see <see cref="DataOnly"/>), owned by the
    /// stream anchor system; the streaming system reads it so a subchunk loaded into such a column
    /// is born without a mesh.
    /// </summary>
    public struct DataOnlyColumns : IComponentData
    {
        public NativeHashSet<int2> Columns;
    }

    /// <summary>Ask the streaming system to load a subchunk. Appended to the buffer on the
    /// <see cref="VoxelWorldState"/> entity.</summary>
    public struct SubchunkLoadRequest : IBufferElementData
    {
        public int3 Coord;
    }

    /// <summary>Ask the streaming system to unload a subchunk. Edits survive in the delta store.</summary>
    public struct SubchunkUnloadRequest : IBufferElementData
    {
        public int3 Coord;
    }

    /// <summary>Set one voxel, in world voxel coordinates. Works whether or not the subchunk is loaded.</summary>
    public struct VoxelEditRequest : IBufferElementData
    {
        public int3 Voxel;
        public ushort Block;
    }

    /// <summary>Key of one edited voxel in the delta store.</summary>
    public struct VoxelDeltaKey : IEquatable<VoxelDeltaKey>
    {
        public int3 Subchunk;
        public int LocalIndex;

        public VoxelDeltaKey(int3 subchunk, int localIndex)
        {
            Subchunk = subchunk;
            LocalIndex = localIndex;
        }

        public bool Equals(VoxelDeltaKey other) => Subchunk.Equals(other.Subchunk) && LocalIndex == other.LocalIndex;

        public override bool Equals(object obj) => obj is VoxelDeltaKey other && Equals(other);

        public override int GetHashCode() => (int)math.hash(new int4(Subchunk, LocalIndex));
    }

    /// <summary>
    /// Runtime state of the voxel world, owned by <see cref="SubchunkStreamingSystem"/>, which
    /// allocates the containers in OnCreate and disposes them in OnDestroy.
    /// </summary>
    public struct VoxelWorldState : IComponentData
    {
        /// <summary>Subchunk coordinate to the entity holding its cells, for loaded subchunks only.</summary>
        public NativeHashMap<int3, Entity> LoadedSubchunks;

        /// <summary>Every voxel the player or the simulation changed, relative to what the
        /// generator produces. This is what a save stores; generation plus deltas rebuilds a subchunk.</summary>
        public NativeHashMap<VoxelDeltaKey, ushort> Deltas;

        /// <summary>Subchunk to the local indices it has in <see cref="Deltas"/>, so loading a
        /// subchunk does not scan every edit in the world.</summary>
        public NativeParallelMultiHashMap<int3, int> DeltaIndex;

        /// <summary>Regions (see <see cref="Exploration"/>) the villagers have seen underground.</summary>
        public NativeParallelHashSet<int3> Explored;

        /// <summary>Water that differs from what generating a subchunk (with its edits) makes, kept
        /// for subchunks not loaded (recorded as they unload, or read from a save) and put back as
        /// they load (see <see cref="WaterKeep"/>); with its index by subchunk.</summary>
        public NativeHashMap<VoxelDeltaKey, byte> WaterKept;
        public NativeParallelMultiHashMap<int3, int> WaterKeptIndex;

        /// <summary>Loaded subchunks whose water changed since they were made: what is recorded
        /// when they unload and when the game is saved.</summary>
        public NativeParallelHashSet<int3> WaterChanged;

        /// <summary>As colunas de pedaços em que um bloco mudou desde a última vez que as ilhas de chão
        /// (NavIslands) olharam: quem edita avisa, e ninguém precisa procurar.</summary>
        public NativeParallelHashSet<int2> GroundChanged;

        /// <summary>Springs read from a save (dams), for the water simulation to take on.</summary>
        public NativeList<WaterSpring> PendingSprings;
    }
}
