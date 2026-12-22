using Hearth.Voxels;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>A closed room around a cell, and how nice it is.</summary>
    public struct RoomInfo
    {
        /// <summary>Walls, floor and roof all round (doors and windows count as walls): a room.</summary>
        public bool Enclosed;
        /// <summary>Open cells inside.</summary>
        public int Cells;
        /// <summary>Cells of floor (open cells standing on something solid).</summary>
        public int FloorCells;
        /// <summary>The objects' beauty plus a built floor's, before dividing by the area.</summary>
        public float BeautyPoints;
        /// <summary>Beauty for its size: 0 plain; 1, 2, 3 are the levels the stars show.</summary>
        public float Beauty;
        /// <summary>Beds in the room and whether they all belong to the same villager (Villager.Id), else 0.</summary>
        public int Beds;
        public int SoleBedOwner;
        /// <summary>Which kinds of objects are in it, one bit per PartKind.</summary>
        public ulong Kinds;
        /// <summary>H3-1: a célula mais baixa (y, depois z, depois x) do cômodo fechado: o mesmo cômodo dá a mesma chave.</summary>
        public int3 Key;

        /// <summary>0 to 3 stars.</summary>
        public int Stars => Beauty >= 3f ? 3 : Beauty >= 2f ? 2 : Beauty >= 1f ? 1 : 0;
    }

    /// <summary>
    /// Finding rooms: from a cell, a flood through the open cells, stopped by solid blocks and by
    /// doors and windows. If it stays small (MaxCells) it is a closed room; open air (no roof, or a
    /// way out) runs past the limit. Beauty is what is in it (PartCatalog.Beauty) and a built floor,
    /// for its floor area.
    /// </summary>
    public static class Rooms
    {
        public const int MaxCells = 600;
        /// <summary>A floor of planks or stone bricks under most of the room adds this much.</summary>
        public const float BuiltFloorPoints = 1f;

        public static bool Find(EntityManager em, ref VoxelReader reader, int3 start, out RoomInfo info)
        {
            info = default;
            if (!reader.IsLoaded(start) || reader.IsSolid(start)) return false;
            NativeHashMap<int3, Entity> occupancy = default;
            using (var q = em.CreateEntityQuery(typeof(MechanicsState)))
                if (!q.IsEmpty) occupancy = q.GetSingleton<MechanicsState>().Occupancy;

            var seen = new NativeHashSet<int3>(256, Allocator.Temp);
            var queue = new NativeQueue<int3>(Allocator.Temp);
            var parts = new NativeHashSet<Entity>(16, Allocator.Temp);
            seen.Add(start);
            queue.Enqueue(start);
            bool open = false;
            int builtFloor = 0;
            int3 key = start;
            while (queue.TryDequeue(out int3 cell))
            {
                if (seen.Count > MaxCells) { open = true; break; }
                info.Cells++;
                if (cell.y < key.y || (cell.y == key.y && (cell.z < key.z || (cell.z == key.z && cell.x < key.x)))) key = cell;
                int3 below = cell + new int3(0, -1, 0);
                if (reader.IsLoaded(below) && reader.IsSolid(below))
                {
                    info.FloorCells++;
                    ushort floor = reader.Block(below);
                    if (floor == BlockIds.Planks || floor == BlockIds.StoneBrick) builtFloor++;
                }
                if (occupancy.IsCreated && occupancy.TryGetValue(cell, out Entity part) && em.Exists(part)) parts.Add(part);
                for (int k = 0; k < 6; k++)
                {
                    int3 n = cell + Neighbour(k);
                    if (seen.Contains(n)) continue;
                    if (!reader.IsLoaded(n)) { open = true; break; }
                    if (reader.IsSolid(n)) continue;
                    if (occupancy.IsCreated && occupancy.TryGetValue(n, out Entity p) && em.Exists(p))
                    {
                        PartKind kind = em.GetComponentData<MechanicalPart>(p).Kind;
                        if (kind == PartKind.Door || kind == PartKind.Window) { parts.Add(p); continue; } // part of the wall
                    }
                    seen.Add(n);
                    queue.Enqueue(n);
                }
                if (open) break;
            }
            info.Enclosed = !open;
            if (info.Enclosed)
            {
                info.Key = key;
                int owner = -1;
                foreach (Entity p in parts)
                {
                    MechanicalPart placed = em.GetComponentData<MechanicalPart>(p);
                    PartKind kind = placed.Kind;
                    if ((int)kind < 64) info.Kinds |= 1ul << (int)kind;
                    info.BeautyPoints += PartCatalog.Beauty(kind, placed.OpeningStyle)
                        + (em.HasComponent<PartQuality>(p) ? Qualities.BeautyBonus(em.GetComponentData<PartQuality>(p).Quality) : 0f);
                    if (kind != PartKind.Bed) continue;
                    info.Beds++;
                    int id = em.HasComponent<BedOwner>(p) ? em.GetComponentData<BedOwner>(p).OwnerId : 0;
                    owner = owner == -1 ? id : owner == id ? id : 0;
                }
                info.SoleBedOwner = owner > 0 ? owner : 0;
                if (info.FloorCells > 0 && builtFloor * 2 >= info.FloorCells) info.BeautyPoints += BuiltFloorPoints;
                info.Beauty = Score(info.BeautyPoints, info.FloorCells);
            }
            seen.Dispose();
            queue.Dispose();
            parts.Dispose();
            return info.Enclosed;
        }

        /// <summary>Beauty for a room's points and floor area: ten times the points per cell of floor.</summary>
        public static float Score(float points, int floorCells) => floorCells <= 0 ? 0f : points * 10f / floorCells;

        static int3 Neighbour(int k) => k switch
        {
            0 => new int3(1, 0, 0),
            1 => new int3(-1, 0, 0),
            2 => new int3(0, 1, 0),
            3 => new int3(0, -1, 0),
            4 => new int3(0, 0, 1),
            _ => new int3(0, 0, -1),
        };
    }
}
