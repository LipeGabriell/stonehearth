using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Hearth.Client
{
    /// <summary>
    /// Reads MagicaVoxel .vox files and turns them into meshes for the voxel art: one quad per
    /// exposed voxel face, a model voxel being a tenth of a block. Colour comes from the shared
    /// palette (u picks the palette entry) and soft corner shading from ambient occlusion (v picks
    /// one of four brightness rows, blended smoothly across each face).
    ///
    /// Axes: MagicaVoxel's z is up and a model faces its -y; in the game y is up and models face
    /// +z. The voxel painted with palette index 255 is the pivot: the mesh's origin is its centre,
    /// and it is filled with its neighbours' colour (or dropped if it sits in the open).
    /// </summary>
    public static class VoxMesher
    {
        public const float VoxelSize = 0.1f;
        public const int PivotIndex = 255;
        public const int AoLevels = 4;

        public struct Voxels
        {
            public Dictionary<Vector3Int, byte> Cells; // game axes
            public Vector3 Pivot;                       // game axes, voxel units
        }

        /// <summary>Parse a .vox file (first model only) into voxels in game axes.</summary>
        public static Voxels Read(byte[] data)
        {
            if (data.Length < 8 || data[0] != 'V' || data[1] != 'O' || data[2] != 'X' || data[3] != ' ')
                throw new FormatException("Not a MagicaVoxel .vox file.");
            var raw = new List<(int x, int y, int z, byte i)>();
            Vector3Int size = default;
            bool haveModel = false;
            int pos = 8;
            // MAIN chunk header, then its children in sequence.
            pos += 12;
            while (pos + 12 <= data.Length)
            {
                string id = System.Text.Encoding.ASCII.GetString(data, pos, 4);
                int content = BitConverter.ToInt32(data, pos + 4);
                int children = BitConverter.ToInt32(data, pos + 8);
                int body = pos + 12;
                if (id == "SIZE" && !haveModel)
                    size = new Vector3Int(BitConverter.ToInt32(data, body), BitConverter.ToInt32(data, body + 4), BitConverter.ToInt32(data, body + 8));
                else if (id == "XYZI" && !haveModel)
                {
                    int n = BitConverter.ToInt32(data, body);
                    for (int k = 0; k < n; k++)
                    {
                        int o = body + 4 + k * 4;
                        raw.Add((data[o], data[o + 1], data[o + 2], data[o + 3]));
                    }
                    haveModel = true;
                }
                pos = body + content + children;
            }
            if (!haveModel) throw new FormatException("The .vox file has no model.");

            var cells = new Dictionary<Vector3Int, byte>(raw.Count);
            Vector3Int? pivot = null;
            foreach (var (x, y, z, i) in raw)
            {
                var p = new Vector3Int(x, z, -y); // vox (x, y, z) -> game (x, z, -y)
                if (i == PivotIndex) pivot = p;
                else cells[p] = i;
            }
            Vector3 origin;
            if (pivot.HasValue)
            {
                Vector3Int pv = pivot.Value;
                origin = pv;
                // Fill the pivot's place with the colour most of its neighbours have.
                var counts = new Dictionary<byte, int>();
                int solid = 0;
                foreach (Vector3Int d in Directions)
                    if (cells.TryGetValue(pv + d, out byte col))
                    {
                        solid++;
                        counts.TryGetValue(col, out int c);
                        counts[col] = c + 1;
                    }
                if (solid >= 3)
                {
                    byte best = 0;
                    int bestCount = -1;
                    foreach (var kv in counts)
                        if (kv.Value > bestCount) { best = kv.Key; bestCount = kv.Value; }
                    cells[pv] = best;
                }
            }
            else
            {
                // No pivot: the bottom centre of the model.
                Vector3Int min = new Vector3Int(int.MaxValue, int.MaxValue, int.MaxValue), max = -min;
                foreach (Vector3Int p in cells.Keys) { min = Vector3Int.Min(min, p); max = Vector3Int.Max(max, p); }
                origin = new Vector3((min.x + max.x) * 0.5f, min.y - 0.5f, (min.z + max.z) * 0.5f);
            }
            return new Voxels { Cells = cells, Pivot = origin };
        }

        static readonly Vector3Int[] Directions =
        {
            new Vector3Int(1, 0, 0), new Vector3Int(-1, 0, 0),
            new Vector3Int(0, 1, 0), new Vector3Int(0, -1, 0),
            new Vector3Int(0, 0, 1), new Vector3Int(0, 0, -1),
        };

        /// <summary>Build the mesh of a voxel model (positions in blocks, origin at the pivot).</summary>
        public static Mesh Build(Voxels model, string name)
        {
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var indices = new List<int>();
            var cells = model.Cells;
            bool Solid(Vector3Int p) => cells.ContainsKey(p);

            foreach (var pair in cells)
            {
                Vector3Int p = pair.Key;
                float u = (pair.Value + 0.5f) / 256f;
                for (int d = 0; d < 3; d++)
                {
                    int a = (d + 1) % 3, b = (d + 2) % 3;
                    for (int sign = 1; sign >= -1; sign -= 2)
                    {
                        var step = Vector3Int.zero;
                        step[d] = sign;
                        Vector3Int n = p + step;
                        if (Solid(n)) continue;

                        var ea = Vector3Int.zero; ea[a] = 1;
                        var eb = Vector3Int.zero; eb[b] = 1;
                        // Corner order around the face: (0,0), (1,0), (1,1), (0,1) in (a, b).
                        int first = vertices.Count;
                        var ao = new int[4];
                        for (int k = 0; k < 4; k++)
                        {
                            int ca = k == 1 || k == 2 ? 1 : 0;
                            int cb = k >= 2 ? 1 : 0;
                            Vector3Int sa = ea * (ca == 1 ? 1 : -1), sb = eb * (cb == 1 ? 1 : -1);
                            bool s1 = Solid(n + sa), s2 = Solid(n + sb), corner = Solid(n + sa + sb);
                            ao[k] = s1 && s2 ? 0 : AoLevels - 1 - ((s1 ? 1 : 0) + (s2 ? 1 : 0) + (corner ? 1 : 0));

                            Vector3 corner3 = p;
                            corner3[d] += sign * 0.5f;
                            corner3[a] += ca == 1 ? 0.5f : -0.5f;
                            corner3[b] += cb == 1 ? 0.5f : -0.5f;
                            vertices.Add((corner3 - model.Pivot) * VoxelSize);
                            normals.Add((Vector3)step);
                            uvs.Add(new Vector2(u, (ao[k] + 0.5f) / AoLevels));
                        }
                        // Split the quad along the diagonal that keeps the shading even.
                        bool flip = ao[0] + ao[2] < ao[1] + ao[3];
                        if (sign > 0)
                        {
                            if (!flip) { indices.Add(first); indices.Add(first + 1); indices.Add(first + 2); indices.Add(first); indices.Add(first + 2); indices.Add(first + 3); }
                            else { indices.Add(first + 1); indices.Add(first + 2); indices.Add(first + 3); indices.Add(first + 1); indices.Add(first + 3); indices.Add(first); }
                        }
                        else
                        {
                            if (!flip) { indices.Add(first); indices.Add(first + 2); indices.Add(first + 1); indices.Add(first); indices.Add(first + 3); indices.Add(first + 2); }
                            else { indices.Add(first + 1); indices.Add(first + 3); indices.Add(first + 2); indices.Add(first + 1); indices.Add(first); indices.Add(first + 3); }
                        }
                    }
                }
            }

            var mesh = new Mesh { name = name };
            mesh.indexFormat = vertices.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(indices, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
