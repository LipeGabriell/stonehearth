using System.Collections.Generic;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Hearth.Voxels.Mechanics
{
    /// <summary>
    /// Draws mechanical parts from simple palette-coloured boxes: a fixed body and a turning part
    /// that rotates with its network's angle, so power is visible as motion. Meshes are built once
    /// per kind in the part's local frame (origin at the centre of the anchor voxel, axle along x).
    /// </summary>
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    [UpdateAfter(typeof(SubchunkRenderSystem))]
    public partial class MechanicsRenderSystem : SystemBase
    {
        struct KindMeshes
        {
            public Mesh Fixed;
            public Mesh Turning;
            /// <summary>Local axis the turning mesh spins around, and the point it spins about.</summary>
            public float3 Axis;
            public float3 Pivot;
        }

        readonly Dictionary<PartKind, KindMeshes> _meshes = new Dictionary<PartKind, KindMeshes>();

        /// <summary>Draw the placeholder boxes. The game client turns this off: it draws the
        /// machines with voxel art (the sandbox scene keeps the boxes).</summary>
        public static bool UseBoxes = true;
        Material _material;
        EntityQuery _parts;

        protected override void OnCreate()
        {
            _parts = GetEntityQuery(typeof(MechanicalPart));
            RequireForUpdate(_parts);
            RequireForUpdate<MechanicsState>();
        }

        protected override void OnDestroy()
        {
            foreach (KindMeshes m in _meshes.Values)
            {
                SubchunkRenderSystem.Destroy(m.Fixed);
                SubchunkRenderSystem.Destroy(m.Turning);
            }
            _meshes.Clear();
        }

        protected override void OnUpdate()
        {
            if (!UseBoxes) return;
            if (_material == null)
            {
                _material = World.GetExistingSystemManaged<SubchunkRenderSystem>()?.TerrainMaterial;
                if (_material == null) return;
            }
            var renderParams = new RenderParams(_material) { shadowCastingMode = ShadowCastingMode.On, receiveShadows = true };
            NativeList<NetworkInfo> networks = SystemAPI.GetSingleton<MechanicsState>().Networks;

            using NativeArray<MechanicalPart> parts = _parts.ToComponentDataArray<MechanicalPart>(Allocator.Temp);
            foreach (MechanicalPart part in parts)
            {
                if (part.Anchor.y > ViewSlice.Level) continue; // above the cut
                KindMeshes meshes = MeshesFor(part.Kind);
                float angle = part.Network >= 0 && part.Network < networks.Length ? networks[part.Network].Angle : 0f;
                // Diagonal shafts stretch to reach the centre of the next diagonal voxel.
                float3 scale = part.Kind == PartKind.Shaft && (part.Orientation & 1) != 0 ? new float3(math.SQRT2, 1f, 1f) : new float3(1f);
                float4x4 placed = float4x4.TRS((float3)part.Anchor + 0.5f, Directions.Rotation(part.Orientation), scale);
                if (meshes.Fixed != null && meshes.Fixed.vertexCount > 0)
                    Graphics.RenderMesh(renderParams, meshes.Fixed, 0, placed);
                if (meshes.Turning != null && meshes.Turning.vertexCount > 0)
                    Graphics.RenderMesh(renderParams, meshes.Turning, 0,
                        math.mul(placed, math.mul(float4x4.Translate(meshes.Pivot), float4x4.AxisAngle(meshes.Axis, angle))));
            }
        }

        KindMeshes MeshesFor(PartKind kind)
        {
            if (_meshes.TryGetValue(kind, out KindMeshes meshes))
                return meshes;
            var fixedVerts = new NativeList<VoxelVertex>(256, Allocator.Temp);
            var fixedIndices = new NativeList<uint>(384, Allocator.Temp);
            var turnVerts = new NativeList<VoxelVertex>(1024, Allocator.Temp);
            var turnIndices = new NativeList<uint>(1536, Allocator.Temp);
            float3 axis = new float3(1, 0, 0);
            float3 pivot = float3.zero;
            quaternion none = quaternion.identity;
            const ushort wood = BlockIds.Planks, dark = BlockIds.DarkWood, stone = BlockIds.StoneBrick, metal = BlockIds.Stone;

            switch (kind)
            {
                case PartKind.Shaft:
                    PaletteMesh.Box(turnVerts, turnIndices, float3.zero, new float3(1f, 0.28f, 0.28f), none, dark);
                    break;
                case PartKind.ChainSprocket: // a piece of axle with a toothed wheel on it
                    PaletteMesh.Box(turnVerts, turnIndices, float3.zero, new float3(1f, 0.28f, 0.28f), none, dark);
                    PaletteMesh.Box(turnVerts, turnIndices, float3.zero, new float3(0.2f, 0.84f, 0.84f), none, metal);
                    break;
                case PartKind.VerticalShaft:
                    axis = new float3(0, 1, 0);
                    PaletteMesh.Box(turnVerts, turnIndices, float3.zero, new float3(0.28f, 1f, 0.28f), none, dark);
                    break;
                case PartKind.Gearbox:
                    axis = new float3(0, 1, 0);
                    PaletteMesh.Box(fixedVerts, fixedIndices, float3.zero, new float3(0.7f), none, wood);
                    // Crown gear on top, so the motion shows.
                    for (int t = 0; t < 8; t++)
                    {
                        quaternion r = quaternion.RotateY(t * math.PI / 4f);
                        PaletteMesh.Box(turnVerts, turnIndices, math.mul(r, new float3(0.38f, 0.4f, 0f)), new float3(0.16f, 0.12f, 0.12f), r, dark);
                    }
                    PaletteMesh.Box(turnVerts, turnIndices, new float3(0f, 0.4f, 0f), new float3(0.6f, 0.08f, 0.6f), none, dark);
                    break;
                case PartKind.HandCrank:
                    PaletteMesh.Box(fixedVerts, fixedIndices, new float3(-0.1f, -0.2f, 0f), new float3(0.3f, 0.6f, 0.5f), none, wood);
                    PaletteMesh.Box(turnVerts, turnIndices, new float3(0.2f, 0f, 0f), new float3(0.6f, 0.18f, 0.18f), none, dark);
                    PaletteMesh.Box(turnVerts, turnIndices, new float3(0.35f, 0.25f, 0f), new float3(0.12f, 0.5f, 0.12f), none, dark);
                    PaletteMesh.Box(turnVerts, turnIndices, new float3(0.45f, 0.45f, 0f), new float3(0.3f, 0.1f, 0.1f), none, wood);
                    break;
                case PartKind.WaterWheel:
                {
                    float radius = PartCatalog.WheelRadius + 0.35f;
                    PaletteMesh.Box(turnVerts, turnIndices, float3.zero, new float3(1.4f, 0.4f, 0.4f), none, dark);
                    for (int s = 0; s < 16; s++)
                    {
                        float a = s * math.PI / 8f;
                        quaternion r = quaternion.RotateX(a);
                        // Rim segment, two side rings, and a paddle on every other segment.
                        float3 rim = math.mul(r, new float3(0f, radius, 0f));
                        PaletteMesh.Box(turnVerts, turnIndices, rim + new float3(0.3f, 0f, 0f), new float3(0.12f, 0.2f, 1.0f), r, dark);
                        PaletteMesh.Box(turnVerts, turnIndices, rim - new float3(0.3f, 0f, 0f), new float3(0.12f, 0.2f, 1.0f), r, dark);
                        PaletteMesh.Box(turnVerts, turnIndices, math.mul(r, new float3(0f, radius + 0.2f, 0f)), new float3(0.72f, 0.5f, 0.1f), r, wood);
                        if ((s & 1) == 0)
                            PaletteMesh.Box(turnVerts, turnIndices, math.mul(r, new float3(0f, radius * 0.5f, 0f)), new float3(0.16f, radius, 0.16f), r, wood);
                    }
                    break;
                }
                case PartKind.Millstone:
                    axis = new float3(0, 1, 0);
                    PaletteMesh.Box(fixedVerts, fixedIndices, new float3(0f, 0f, 0f), new float3(2.8f, 1f, 2.8f), none, stone);
                    PaletteMesh.Box(fixedVerts, fixedIndices, new float3(-1.3f, 0f, 0f), new float3(0.6f, 0.3f, 0.3f), none, dark);
                    for (int s = 0; s < 4; s++)
                    {
                        quaternion r = quaternion.RotateY(s * math.PI / 4f);
                        PaletteMesh.Box(turnVerts, turnIndices, new float3(0f, 0.85f, 0f), new float3(2.2f, 0.7f, 0.92f), r, metal);
                    }
                    PaletteMesh.Box(turnVerts, turnIndices, new float3(0f, 1.3f, 0f), new float3(0.3f, 0.3f, 0.3f), none, dark);
                    break;
                case PartKind.Sawmill:
                    pivot = new float3(0f, 0.75f, -0.3f); // the blade, above the table
                    PaletteMesh.Box(fixedVerts, fixedIndices, new float3(0f, -0.1f, 0f), new float3(2.8f, 0.8f, 4.8f), none, wood);
                    PaletteMesh.Box(fixedVerts, fixedIndices, new float3(0.7f, 0.5f, 0.6f), new float3(0.6f, 0.6f, 3.2f), none, dark);
                    PaletteMesh.Box(fixedVerts, fixedIndices, new float3(-1.2f, 0f, 0f), new float3(0.6f, 0.3f, 0.3f), none, dark);
                    for (int s = 0; s < 4; s++)
                    {
                        quaternion r = quaternion.RotateX(s * math.PI / 4f);
                        PaletteMesh.Box(turnVerts, turnIndices, float3.zero, new float3(0.06f, 1.5f, 0.5f), r, metal);
                    }
                    PaletteMesh.Box(turnVerts, turnIndices, float3.zero, new float3(1.6f, 0.2f, 0.2f), none, dark);
                    break;
            }

            meshes = new KindMeshes
            {
                Fixed = fixedVerts.Length > 0 ? PaletteMesh.Upload(null, fixedVerts, fixedIndices, kind + " (fixed)") : null,
                Turning = turnVerts.Length > 0 ? PaletteMesh.Upload(null, turnVerts, turnIndices, kind + " (turning)") : null,
                Axis = axis,
                Pivot = pivot,
            };
            _meshes[kind] = meshes;
            fixedVerts.Dispose();
            fixedIndices.Dispose();
            turnVerts.Dispose();
            turnIndices.Dispose();
            return meshes;
        }
    }
}
