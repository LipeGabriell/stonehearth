using System.Collections.Generic;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Hearth.Voxels
{
    /// <summary>
    /// Presentation side of the voxel world. Rebuilds the mesh of every subchunk whose
    /// <see cref="MeshDirty"/> is enabled (up to <see cref="MaxMeshesPerUpdate"/> per frame) with
    /// Burst greedy meshing, then draws all subchunk meshes. Meshes are derived data: never saved,
    /// rebuilt after loading.
    ///
    /// Drawing uses Graphics.RenderMesh with the URP Simple Lit material: no GameObject per
    /// subchunk. Switching to Entities Graphics later only changes this system.
    /// </summary>
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial class SubchunkRenderSystem : SystemBase
    {
        public const string MaterialResource = "VoxelTerrain";

        /// <summary>Prototype budget: how many subchunks may be re-meshed in one frame. Measure before tuning.</summary>
        public int MaxMeshesPerUpdate = 32;

        /// <summary>For tests and profiling: subchunks meshed in the last update.</summary>
        public int MeshesBuiltLastUpdate { get; private set; }

        readonly Dictionary<int3, Mesh> _meshes = new Dictionary<int3, Mesh>();
        readonly Dictionary<int3, Mesh> _waterMeshes = new Dictionary<int3, Mesh>();
        readonly List<Mesh> _batchMeshes = new List<Mesh>();
        readonly List<int3> _unloaded = new List<int3>();

        EntityQuery _dirtyQuery;
        EntityQuery _waterDirtyQuery;
        BufferLookup<VoxelCell> _cells;
        BufferLookup<WaterCell> _water;
        NativeArray<VertexAttributeDescriptor> _layout;
        Material _material;
        Material _waterMaterial;
        Texture2D _palette;

        /// <summary>For tests and profiling: subchunk water meshes built in the last update.</summary>
        public int WaterMeshesBuiltLastUpdate { get; private set; }

        public bool TryGetWaterMesh(int3 subchunk, out Mesh mesh) => _waterMeshes.TryGetValue(subchunk, out mesh);

        public bool TryGetMesh(int3 subchunk, out Mesh mesh) => _meshes.TryGetValue(subchunk, out mesh);

        public int MeshCount => _meshes.Count;

        protected override void OnCreate()
        {
            RequireForUpdate<VoxelWorldConfig>();
            RequireForUpdate<VoxelWorldState>();
            RequireForUpdate<BlockRegistry>();

            // Enableable components: the query only matches subchunks with MeshDirty enabled.
            _dirtyQuery = GetEntityQuery(ComponentType.ReadOnly<SubchunkCoord>(), ComponentType.ReadWrite<MeshDirty>());
            _waterDirtyQuery = GetEntityQuery(ComponentType.ReadOnly<SubchunkCoord>(), ComponentType.ReadWrite<WaterMeshDirty>());
            _cells = GetBufferLookup<VoxelCell>(true);
            _water = GetBufferLookup<WaterCell>(true);
            _layout = VoxelVertex.CreateLayout(Allocator.Persistent);
        }

        protected override void OnDestroy()
        {
            foreach (Mesh mesh in _meshes.Values)
                DestroyObject(mesh);
            _meshes.Clear();
            foreach (Mesh mesh in _waterMeshes.Values)
                DestroyObject(mesh);
            _waterMeshes.Clear();
            DestroyObject(_material);
            DestroyObject(_waterMaterial);
            DestroyObject(_palette);
            if (_layout.IsCreated)
                _layout.Dispose();
        }

        protected override void OnUpdate()
        {
            var config = SystemAPI.GetSingleton<VoxelWorldConfig>();
            var world = SystemAPI.GetSingleton<VoxelWorldState>();
            var registry = SystemAPI.GetSingleton<BlockRegistry>();

            EnsureMaterial(registry);
            MeshesBuiltLastUpdate = RebuildDirty(config, world, registry);
            WaterMeshesBuiltLastUpdate = RebuildWater(config, world, registry);
            Draw(config, world);
        }

        void EnsureMaterial(BlockRegistry registry)
        {
            if (_material != null)
                return;

            var template = Resources.Load<Material>(MaterialResource);
            if (template == null)
                throw new System.InvalidOperationException($"Material Resources/{MaterialResource} is missing.");
            _palette = BlockCatalog.CreatePaletteTexture(ref registry.Value.Value);
            _material = new Material(template) { name = "VoxelTerrain (runtime)", hideFlags = HideFlags.DontSave };
            _material.SetTexture("_BaseMap", _palette);

            // Same palette, as a transparent surface: URP Simple Lit with alpha blending.
            _waterMaterial = new Material(template) { name = "VoxelWater (runtime)", hideFlags = HideFlags.DontSave };
            _waterMaterial.SetTexture("_BaseMap", _palette);
            _waterMaterial.SetColor("_BaseColor", new Color(1f, 1f, 1f, 0.72f));
            _waterMaterial.SetFloat("_Surface", 1f);
            _waterMaterial.SetFloat("_Blend", 0f);
            _waterMaterial.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            _waterMaterial.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            _waterMaterial.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            _waterMaterial.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            _waterMaterial.SetFloat("_ZWrite", 0f);
            _waterMaterial.SetFloat("_Smoothness", 0.6f);
            _waterMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            _waterMaterial.SetOverrideTag("RenderType", "Transparent");
            _waterMaterial.SetShaderPassEnabled("DepthOnly", false);
            _waterMaterial.SetShaderPassEnabled("ShadowCaster", false);
            _waterMaterial.renderQueue = (int)RenderQueue.Transparent;
        }

        int RebuildWater(VoxelWorldConfig config, VoxelWorldState world, BlockRegistry registry)
        {
            if (_waterDirtyQuery.IsEmpty)
                return 0;

            using var allEntities = _waterDirtyQuery.ToEntityArray(Allocator.Temp);
            int count = math.min(allEntities.Length, MaxMeshesPerUpdate);
            var entities = new NativeArray<Entity>(count, Allocator.TempJob);
            var coords = new NativeArray<int3>(count, Allocator.TempJob);
            for (int i = 0; i < count; i++)
            {
                entities[i] = allEntities[i];
                coords[i] = EntityManager.GetComponentData<SubchunkCoord>(allEntities[i]).Value;
            }

            int texel = BlockCatalog.PaletteIndex(BlockIds.Water, BlockFace.Top);
            var uv = new float2(
                (texel % BlockCatalog.PaletteWidth + 0.5f) / BlockCatalog.PaletteWidth,
                (texel / BlockCatalog.PaletteWidth + 0.5f) / BlockCatalog.PaletteHeight);

            Mesh.MeshDataArray meshData = Mesh.AllocateWritableMeshData(count);
            _cells.Update(ref CheckedStateRef);
            _water.Update(ref CheckedStateRef);
            Dependency = new SubchunkWaterMeshJob
            {
                Entities = entities,
                Coords = coords,
                Cells = _cells,
                Water = _water,
                Loaded = world.LoadedSubchunks,
                Blocks = registry.Value,
                Layout = _layout,
                Output = meshData,
                Config = config,
                Uv = uv,
            }.Schedule(count, 1, Dependency);
            Dependency.Complete();

            _batchMeshes.Clear();
            for (int i = 0; i < count; i++)
            {
                if (!_waterMeshes.TryGetValue(coords[i], out Mesh mesh))
                {
                    mesh = new Mesh { name = $"Water {coords[i]}", hideFlags = HideFlags.DontSave };
                    mesh.MarkDynamic();
                    _waterMeshes.Add(coords[i], mesh);
                }
                _batchMeshes.Add(mesh);
            }
            Mesh.ApplyAndDisposeWritableMeshData(meshData, _batchMeshes,
                MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices);

            Vector3 extent = (float3)config.SubchunkSize;
            for (int i = 0; i < count; i++)
            {
                _batchMeshes[i].bounds = new Bounds(extent * 0.5f, extent);
                EntityManager.SetComponentEnabled<WaterMeshDirty>(entities[i], false);
            }

            entities.Dispose();
            coords.Dispose();
            return count;
        }

        int RebuildDirty(VoxelWorldConfig config, VoxelWorldState world, BlockRegistry registry)
        {
            if (_dirtyQuery.IsEmpty)
                return 0;

            using var allEntities = _dirtyQuery.ToEntityArray(Allocator.Temp);
            int count = math.min(allEntities.Length, MaxMeshesPerUpdate);
            var entities = new NativeArray<Entity>(count, Allocator.TempJob);
            var coords = new NativeArray<int3>(count, Allocator.TempJob);
            for (int i = 0; i < count; i++)
            {
                entities[i] = allEntities[i];
                coords[i] = EntityManager.GetComponentData<SubchunkCoord>(allEntities[i]).Value;
            }

            Mesh.MeshDataArray meshData = Mesh.AllocateWritableMeshData(count);
            _cells.Update(ref CheckedStateRef);
            var job = new SubchunkMeshJob
            {
                Entities = entities,
                Coords = coords,
                Cells = _cells,
                Loaded = world.LoadedSubchunks,
                Blocks = registry.Value,
                Layout = _layout,
                Output = meshData,
                Config = config,
            };
            // Completed in the same frame for now; a subchunk edited while its mesh is being built
            // would need its result discarded once this goes async (compare SubchunkVersion).
            Dependency = job.Schedule(count, 1, Dependency);
            Dependency.Complete();

            _batchMeshes.Clear();
            for (int i = 0; i < count; i++)
            {
                if (!_meshes.TryGetValue(coords[i], out Mesh mesh))
                {
                    mesh = new Mesh { name = $"Subchunk {coords[i]}", hideFlags = HideFlags.DontSave };
                    mesh.MarkDynamic();
                    _meshes.Add(coords[i], mesh);
                }
                _batchMeshes.Add(mesh);
            }
            Mesh.ApplyAndDisposeWritableMeshData(meshData, _batchMeshes,
                MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices);

            Vector3 extent = (float3)config.SubchunkSize;
            for (int i = 0; i < count; i++)
            {
                _batchMeshes[i].bounds = new Bounds(extent * 0.5f, extent);
                EntityManager.SetComponentEnabled<MeshDirty>(entities[i], false);
            }

            entities.Dispose();
            coords.Dispose();
            return count;
        }

        void Draw(VoxelWorldConfig config, VoxelWorldState world)
        {
            var renderParams = new RenderParams(_material)
            {
                shadowCastingMode = ShadowCastingMode.On,
                receiveShadows = true,
            };

            _unloaded.Clear();
            foreach (KeyValuePair<int3, Mesh> pair in _meshes)
            {
                if (!world.LoadedSubchunks.ContainsKey(pair.Key))
                {
                    _unloaded.Add(pair.Key);
                    continue;
                }
                if (pair.Value.vertexCount == 0)
                    continue;

                Vector3 origin = (float3)VoxelMath.SubchunkOrigin(pair.Key, config.SubchunkSize);
                Graphics.RenderMesh(renderParams, pair.Value, 0, Matrix4x4.Translate(origin));
            }

            foreach (int3 coord in _unloaded)
            {
                DestroyObject(_meshes[coord]);
                _meshes.Remove(coord);
            }

            var waterParams = new RenderParams(_waterMaterial)
            {
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = true,
            };
            _unloaded.Clear();
            foreach (KeyValuePair<int3, Mesh> pair in _waterMeshes)
            {
                if (!world.LoadedSubchunks.ContainsKey(pair.Key))
                {
                    _unloaded.Add(pair.Key);
                    continue;
                }
                if (pair.Value.vertexCount == 0)
                    continue;
                Vector3 origin = (float3)VoxelMath.SubchunkOrigin(pair.Key, config.SubchunkSize);
                Graphics.RenderMesh(waterParams, pair.Value, 0, Matrix4x4.Translate(origin));
            }
            foreach (int3 coord in _unloaded)
            {
                DestroyObject(_waterMeshes[coord]);
                _waterMeshes.Remove(coord);
            }
        }

        static void DestroyObject(Object obj)
        {
            if (obj == null)
                return;
            if (Application.isPlaying)
                Object.Destroy(obj);
            else
                Object.DestroyImmediate(obj);
        }
    }
}
