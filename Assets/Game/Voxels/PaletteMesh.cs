using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Hearth.Voxels
{
    /// <summary>
    /// Small procedural meshes coloured with the block palette, so props (construction previews,
    /// machines) draw with the same material as the terrain. Main thread, for a few hundred quads.
    /// </summary>
    public static class PaletteMesh
    {
        public static float2 Uv(ushort block, BlockFace face)
        {
            int texel = BlockCatalog.PaletteIndex(block, face);
            return new float2(
                (texel % BlockCatalog.PaletteWidth + 0.5f) / BlockCatalog.PaletteWidth,
                (texel / BlockCatalog.PaletteWidth + 0.5f) / BlockCatalog.PaletteHeight);
        }

        public static void Quad(NativeList<VoxelVertex> verts, NativeList<uint> indices,
            float3 a, float3 b, float3 c, float3 d, float3 normal, float2 uv)
        {
            uint start = (uint)verts.Length;
            verts.Add(new VoxelVertex { Position = a, Normal = normal, Uv = uv });
            verts.Add(new VoxelVertex { Position = b, Normal = normal, Uv = uv });
            verts.Add(new VoxelVertex { Position = c, Normal = normal, Uv = uv });
            verts.Add(new VoxelVertex { Position = d, Normal = normal, Uv = uv });
            indices.Add(start); indices.Add(start + 1); indices.Add(start + 2);
            indices.Add(start); indices.Add(start + 2); indices.Add(start + 3);
        }

        static readonly float3[] Normals =
        {
            new float3(1, 0, 0), new float3(-1, 0, 0), new float3(0, 1, 0),
            new float3(0, -1, 0), new float3(0, 0, 1), new float3(0, 0, -1),
        };

        /// <summary>One face (0..5 in VoxelMath.FaceDirections order) of an oriented box.</summary>
        public static void BoxFace(NativeList<VoxelVertex> verts, NativeList<uint> indices,
            float3 center, float3 size, quaternion rotation, int face, ushort block)
        {
            float3 n = Normals[face];
            // Two tangents such that (t1 x t2) points along n, for clockwise front faces in Unity.
            float3 t1 = math.abs(n.y) > 0.5f ? new float3(1, 0, 0) : new float3(0, 1, 0);
            float3 t2 = math.cross(n, t1);
            float3 h = size * 0.5f;
            float3 c = n * h;
            float3 e1 = t1 * h;
            float3 e2 = t2 * h;
            float3 P(float3 local) => center + math.mul(rotation, local);
            BlockFace bf = n.y > 0.5f ? BlockFace.Top : n.y < -0.5f ? BlockFace.Bottom : BlockFace.Side;
            Quad(verts, indices,
                P(c - e1 - e2), P(c + e1 - e2), P(c + e1 + e2), P(c - e1 + e2),
                math.mul(rotation, n), Uv(block, bf));
        }

        public static void Box(NativeList<VoxelVertex> verts, NativeList<uint> indices,
            float3 center, float3 size, quaternion rotation, ushort block)
        {
            for (int f = 0; f < 6; f++)
                BoxFace(verts, indices, center, size, rotation, f, block);
        }

        /// <summary>Upload to a mesh (created if null) with the shared vertex layout.</summary>
        public static Mesh Upload(Mesh mesh, NativeList<VoxelVertex> verts, NativeList<uint> indices, string name)
        {
            if (mesh == null)
                mesh = new Mesh { name = name, hideFlags = HideFlags.DontSave };
            mesh.Clear();
            using var layout = VoxelVertex.CreateLayout(Allocator.Temp);
            mesh.SetVertexBufferParams(verts.Length, layout);
            mesh.SetVertexBufferData(verts.AsArray(), 0, 0, verts.Length);
            mesh.SetIndexBufferParams(indices.Length, IndexFormat.UInt32);
            mesh.SetIndexBufferData(indices.AsArray(), 0, 0, indices.Length);
            mesh.SetSubMesh(0, new SubMeshDescriptor(0, indices.Length), MeshUpdateFlags.DontRecalculateBounds);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
