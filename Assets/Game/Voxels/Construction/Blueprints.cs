using System;
using System.Collections.Generic;
using System.IO;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Voxels.Construction
{
    /// <summary>What a building was planned as (its room): kept on the site so it can be saved as a
    /// blueprint, edited and rebuilt.</summary>
    /// <summary>A house's own name, given by the player (empty: named after who sleeps there).</summary>
    public struct HouseName : IComponentData
    {
        public Unity.Collections.FixedString64Bytes Value;
    }

    public struct BuildingSpec : IComponentData
    {
        public RoomSpec Room;
        /// <summary>Storeys (0 or 1: one; 2: a second storey and stairs).</summary>
        public int Storeys;
    }

    /// <summary>A saved building plan: a name and its rooms, corners relative to the first one.</summary>
    [Serializable]
    public class Blueprint
    {
        public string name;
        public List<RoomDto> rooms = new List<RoomDto>();

        [Serializable]
        public class RoomDto
        {
            public int dx, dy, dz, sx, sz, wallHeight, floor, wall, roof, foundation, roofStyle, doorSide;
            /// <summary>Other materials on walls 1, 2, 3 (0: the same as wall).</summary>
            public int wall1, wall2, wall3;
            public bool windows;
            /// <summary>Open sides, a bit per wall (0 in older files: all walls closed).</summary>
            public int openSides;
        }
    }

    /// <summary>Blueprints on disk (a JSON file each), turning, and back to room specs.</summary>
    public static class Blueprints
    {
        /// <summary>Where they live; tests point it elsewhere.</summary>
        public static string Folder = Path.Combine(Application.persistentDataPath, "plantas");

        public static Blueprint FromRooms(string name, IReadOnlyList<RoomSpec> rooms)
        {
            var bp = new Blueprint { name = name };
            int3 origin = rooms.Count > 0 ? rooms[0].Corner : int3.zero;
            foreach (RoomSpec r in rooms)
            {
                int3 d = r.Corner - origin;
                bp.rooms.Add(new Blueprint.RoomDto
                {
                    dx = d.x, dy = d.y, dz = d.z, sx = r.Size.x, sz = r.Size.y, wallHeight = r.WallHeight,
                    floor = r.Floor, wall = r.Wall, roof = r.Roof, foundation = r.Foundation, wall1 = r.Wall1, wall2 = r.Wall2, wall3 = r.Wall3,
                    roofStyle = (int)r.RoofStyle, doorSide = r.DoorSide, windows = r.Windows, openSides = r.OpenSides,
                });
            }
            return bp;
        }

        /// <summary>The blueprint's rooms placed with their first corner at <paramref name="at"/>,
        /// turned a number of quarter turns (the doors turn with their walls).</summary>
        public static List<RoomSpec> Place(Blueprint bp, int3 at, int quarters)
        {
            var list = new List<RoomSpec>();
            quarters = ((quarters % 4) + 4) % 4;
            foreach (Blueprint.RoomDto r in bp.rooms)
            {
                var spec = new RoomSpec
                {
                    Corner = at + new int3(r.dx, r.dy, r.dz),
                    Size = new int2(r.sx, r.sz),
                    WallHeight = r.wallHeight,
                    Floor = (ushort)r.floor, Wall = (ushort)r.wall, Roof = (ushort)r.roof, Foundation = (ushort)r.foundation, Wall1 = (ushort)r.wall1, Wall2 = (ushort)r.wall2, Wall3 = (ushort)r.wall3,
                    RoofStyle = (RoofStyle)r.roofStyle,
                    DoorSide = r.doorSide,
                    Windows = r.windows,
                    OpenSides = (byte)(r.openSides & 15),
                };
                list.Add(Rotated(spec, at, quarters));
            }
            return list;
        }

        /// <summary>A room turned a quarter turn at a time around a pivot corner (clockwise seen from above).</summary>
        public static RoomSpec Rotated(RoomSpec room, int3 pivot, int quarters)
        {
            for (int q = 0; q < quarters; q++)
            {
                // (x, z) → (-z, x) around the pivot: the footprint's far corner becomes the near one.
                int3 rel = room.Corner - pivot;
                int2 size = room.Size;
                var corner = new int3(-(rel.z + size.y - 1), rel.y, rel.x);
                room.Corner = pivot + corner;
                room.Size = new int2(size.y, size.x);
                if (room.Wall1 != 0 || room.Wall2 != 0 || room.Wall3 != 0)
                {
                    ushort next = room.WallOf(3);
                    room.Wall3 = room.WallOf(2);
                    room.Wall2 = room.WallOf(1);
                    room.Wall1 = room.Wall;
                    room.Wall = next;
                }
                if (room.DoorSide >= 0) room.DoorSide = (room.DoorSide + 1) % 4;
                room.OpenSides = (byte)(((room.OpenSides << 1) | (room.OpenSides >> 3)) & 15); // each open side turns with its wall
            }
            return room;
        }

        public static string Write(Blueprint bp)
        {
            Directory.CreateDirectory(Folder);
            string path = Path.Combine(Folder, Slug(bp.name) + ".json");
            File.WriteAllText(path, JsonUtility.ToJson(bp, true));
            return path;
        }

        /// <summary>Read one; a broken file gives null and the reason, never an exception.</summary>
        public static Blueprint Read(string path, out string error)
        {
            error = null;
            try
            {
                var bp = JsonUtility.FromJson<Blueprint>(File.ReadAllText(path));
                if (bp == null || bp.rooms == null || bp.rooms.Count == 0) { error = "planta vazia ou estragada"; return null; }
                foreach (Blueprint.RoomDto r in bp.rooms)
                    if (r.sx < 3 || r.sz < 3 || r.sx > 40 || r.sz > 40 || r.wallHeight < 2 || r.wallHeight > 20) { error = "medidas impossíveis na planta"; return null; }
                if (string.IsNullOrWhiteSpace(bp.name)) bp.name = Path.GetFileNameWithoutExtension(path);
                return bp;
            }
            catch (Exception e)
            {
                error = "não deu para ler a planta (" + e.GetType().Name + ")";
                return null;
            }
        }

        public static List<(string path, Blueprint bp)> List()
        {
            var list = new List<(string, Blueprint)>();
            if (!Directory.Exists(Folder)) return list;
            foreach (string path in Directory.GetFiles(Folder, "*.json"))
            {
                Blueprint bp = Read(path, out _);
                if (bp != null) list.Add((path, bp));
            }
            return list;
        }

        static string Slug(string name)
        {
            var chars = new System.Text.StringBuilder();
            foreach (char c in (name ?? "planta").ToLowerInvariant())
                chars.Append(char.IsLetterOrDigit(c) ? c : '-');
            string s = chars.ToString().Trim('-');
            return s.Length == 0 ? "planta" : s;
        }
    }
}
