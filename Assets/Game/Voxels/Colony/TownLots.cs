using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Population and trade tick remotely. Only build a house once its whole lot is loaded.
    /// Leave edited ground, vegetation, occupied cells and existing buildings alone.</summary>
    public static class TownLots
    {
        /// <summary>Most houses a town builds: a far town (BASE-4) more.</summary>
        public const int MostHouses = 6, MostHousesFar = 8;
        static int Goal(in Town t) => math.clamp(2 + t.Population / 30, 2, t.Far ? MostHousesFar : MostHouses);
        /// <summary>H3-2: as casas que a vila quer erguer (a lista de moradores conhecidos tem 2 por casa).</summary>
        public static int Houses(in Town t) => Goal(t);
        public static bool HasVacancy(in Town t) => math.countbits((uint)t.VillageLots) < Goal(t);

        static bool AnyLoaded(in VoxelWorldState state, in VoxelWorldConfig cfg, int2 at)
        {
            for (int y = cfg.MinY; y < cfg.MaxY; y += cfg.SubchunkSize.y)
                if (state.LoadedSubchunks.ContainsKey(VoxelMath.WorldToSubchunk(new int3(at.x, y, at.y), cfg.SubchunkSize))) return true;
            return false;
        }

        public static void Settle(EntityManager em, Entity stateEntity, in VoxelWorldConfig cfg, ref Town town)
        {
            var state = em.GetComponentData<VoxelWorldState>(stateEntity);
            if (state.LoadedSubchunks.IsEmpty || !HasVacancy(town)) return;
            int2 anchor = town.Location;
            if (!AnyLoaded(state, cfg, anchor)) return; // longe de todos: nem se pergunta a altura do chão
            var ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            var reader = VoxelReader.Create(em);
            int3 focus = new int3(anchor.x, TerrainGenerator.SurfaceHeight(anchor.x, anchor.y, ctx), anchor.y);
            if (!reader.IsLoaded(focus)) return;
            using var banners = em.CreateEntityQuery(ComponentType.ReadOnly<ColonyBanner>());
            if (!banners.IsEmpty && math.distance((float2)banners.GetSingleton<ColonyBanner>().Cell.xz, anchor) < 42f) return;
            var edits = em.GetBuffer<VoxelEditRequest>(stateEntity);
            if (edits.Length > 0) return; // never race pending player or simulation edits
            for (int i = 0; i < 25; i++)
            {
                int slot = (12 + 7 * i) % 25;
                if ((town.VillageLots & (1 << slot)) != 0) continue;
                int2 p = anchor + new int2(slot % 5 - 2, slot / 5 - 2) * 7;
                if (math.any(p < 3) || math.any(p + 3 >= cfg.WorldSizeInColumns * cfg.SubchunkSize.xz)) continue;
                var c = TerrainGenerator.Column(p.x, p.y, ctx);
                if (c.HasWater) continue;
                int3 baseCell = new int3(p.x, c.Surface + 1, p.y);
                if (!TryHouse(ref reader, cfg.SubchunkSize, state, edits, baseCell, town.Produces1)) continue;
                town.VillageLots |= 1 << slot;
                return; // spread the mesh work over successive surveys
            }
        }

        public static bool TryHouse(ref VoxelReader reader, int3 size, in VoxelWorldState state,
            DynamicBuffer<VoxelEditRequest> edits, int3 origin, Item speciality)
        {
            for (int x = -2; x <= 2; x++)
            for (int z = -2; z <= 2; z++)
            for (int y = -1; y <= 5; y++)
            {
                int3 p = origin + new int3(x, y, z);
                if (!reader.IsLoaded(p) || reader.HasObject(p)) return false;
                int3 sub = VoxelMath.WorldToSubchunk(p, size);
                var key = new VoxelDeltaKey(sub, VoxelMath.LocalIndex(p - sub * size, size));
                if (state.Deltas.ContainsKey(key) || state.WaterKept.ContainsKey(key)) return false;
                ushort block = reader.Block(p);
                if (y < 0)
                {
                    if (!Exploration.IsNaturalGround(block) || block == BlockIds.Farmland) return false;
                }
                else if (block != BlockIds.Air) return false;
            }
            ushort wall = speciality == Item.Stone ? BlockIds.StoneBrick : BlockIds.Planks;
            ushort roof = speciality == Item.Grain ? BlockIds.Thatch : BlockIds.RoofTiles;
            for (int x = -2; x <= 2; x++)
            for (int z = -2; z <= 2; z++)
            {
                bool edge = math.abs(x) == 2 || math.abs(z) == 2;
                int height = 5 - math.abs(x);
                for (int y = 0; y <= height; y++)
                {
                    bool ridge = y == height;
                    if (!ridge && (!edge || (x == 0 && z == -2 && y < 2) || (z == 0 && y == 1))) continue;
                    ushort block = ridge ? roof : (math.abs(x) == 2 && math.abs(z) == 2) || y == 2 ? BlockIds.DarkWood : wall;
                    edits.Add(new VoxelEditRequest { Voxel = origin + new int3(x, y, z), Block = block });
                }
            }
            return true;
        }
    }
}
