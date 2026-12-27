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
    /// Drawing uses Graphics.RenderMesh with the block-lit material (URP Simple Lit, light per block): no GameObject per
    /// subchunk. Switching to Entities Graphics later only changes this system.
    /// </summary>
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial class SubchunkRenderSystem : SystemBase
    {
        public const string MaterialResource = "VoxelTerrain";
        /// <summary>The water's material (Hearth/Block Water, transparent); it keeps that shader in builds.</summary>
        public const string WaterMaterialResource = "VoxelWater";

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
        ComponentLookup<DataOnly> _dataOnly;
        NativeArray<VertexAttributeDescriptor> _layout;
        Material _material;
        Material _waterMaterial;
        Texture2D _palette;
        /// <summary>A mesma paleta com as cores da noite (NightPalette): só o shader da noite a lê.</summary>
        Texture2D _nightPalette;
        Hearth.Village.MapPaintSystem _paint;

        /// <summary>For tests and profiling: subchunk water meshes built in the last update.</summary>
        public int WaterMeshesBuiltLastUpdate { get; private set; }

        public bool TryGetWaterMesh(int3 subchunk, out Mesh mesh) => _waterMeshes.TryGetValue(subchunk, out mesh);

        public bool TryGetMesh(int3 subchunk, out Mesh mesh) => _meshes.TryGetValue(subchunk, out mesh);

        /// <summary>Triangles in all the terrain meshes (for the benchmarks).</summary>
        public long TerrainTriangles
        {
            get
            {
                long n = 0;
                foreach (Mesh m in _meshes.Values) if (m != null) n += (long)m.GetIndexCount(0) / 3;
                return n;
            }
        }

        public int MeshCount => _meshes.Count;

        protected override void OnCreate()
        {
            RequireForUpdate<VoxelWorldConfig>();
            RequireForUpdate<VoxelWorldState>();
            RequireForUpdate<BlockRegistry>();

            // Enableable components: the query only matches subchunks with MeshDirty enabled, and
            // not those loaded only as data (DataOnly enabled: far from the camera, never meshed).
            _dirtyQuery = GetEntityQuery(ComponentType.ReadOnly<SubchunkCoord>(), ComponentType.ReadWrite<MeshDirty>(), ComponentType.Exclude<DataOnly>());
            _waterDirtyQuery = GetEntityQuery(ComponentType.ReadOnly<SubchunkCoord>(), ComponentType.ReadWrite<WaterMeshDirty>(), ComponentType.Exclude<DataOnly>());
            _dataOnly = GetComponentLookup<DataOnly>(true);
            _cells = GetBufferLookup<VoxelCell>(true);
            _water = GetBufferLookup<WaterCell>(true);
            _layout = VoxelVertex.CreateLayout(Allocator.Persistent);
        }

        protected override void OnDestroy()
        {
            BuildingView.Dispose();
            foreach (Mesh mesh in _meshes.Values)
                DestroyObject(mesh);
            _meshes.Clear();
            foreach (Mesh mesh in _waterMeshes.Values)
                DestroyObject(mesh);
            _waterMeshes.Clear();
            DestroyObject(_material);
            DestroyObject(_waterMaterial);
            DestroyObject(_palette);
            DestroyObject(_nightPalette);
            if (_layout.IsCreated)
                _layout.Dispose();
        }

        protected override void OnUpdate()
        {
            var config = SystemAPI.GetSingleton<VoxelWorldConfig>();
            var world = SystemAPI.GetSingleton<VoxelWorldState>();
            var registry = SystemAPI.GetSingleton<BlockRegistry>();

            _paint ??= World.GetExistingSystemManaged<Hearth.Village.MapPaintSystem>();
            EnsureMaterial(registry);
            if (_tintedSeason != SeasonTint || Mathf.Abs(_tintedDrought - DroughtTint) > 0.03f || (_tintedDrought != DroughtTint && DroughtTint is 0f or 1f)) TintGrass(registry);
            MeshesBuiltLastUpdate = RebuildDirty(config, world, registry);
            WaterMeshesBuiltLastUpdate = RebuildWater(config, world, registry);
            Draw(config, world);
        }

        /// <summary>The season the grass is coloured for (0 spring .. 3 winter); the client sets it.</summary>
        public static int SeasonTint;
        int _tintedSeason;

        /// <summary>Quanto a grama secou (0 verde, 1 palha), pela secura do mundo; o cliente dita, aos poucos.</summary>
        public static float DroughtTint;
        float _tintedDrought;
        static readonly Color32 DryGrass = new Color32(203, 172, 96, 255);

        /// <summary>Autumn yellows the grass and winter frosts it: the palette's grass texels change,
        /// no mesh is rebuilt (still flat colours, no texture).</summary>
        void TintGrass(BlockRegistry registry)
        {
            if (_palette == null) return;
            _tintedSeason = SeasonTint;
            _tintedDrought = DroughtTint;
            float dry = 0.82f * Mathf.Clamp01(DroughtTint);
            ref BlockDefinitionsBlob blocks = ref registry.Value.Value;
            Color32 towards = SeasonTint == 2 ? new Color32(196, 164, 84, 255) : new Color32(222, 228, 232, 255);
            float amount = SeasonTint == 2 ? 0.45f : SeasonTint == 3 ? 0.55f : 0f;
            foreach (ushort grass in new[] { BlockIds.Grass, BlockIds.GrassDark, BlockIds.ColdGrass })
            {
                ref BlockDefinition def = ref blocks.Blocks[grass];
                Paint(BlockFace.Top, Color32.Lerp(Color32.Lerp(def.Top, towards, amount), DryGrass, dry));
                Paint(BlockFace.Side, Color32.Lerp(Color32.Lerp(def.Side, towards, amount * 0.8f), DryGrass, dry * 0.85f));
                void Paint(BlockFace face, Color32 day)
                {
                    int i = BlockCatalog.PaletteIndex(grass, face), x = i % BlockCatalog.PaletteWidth, y = i / BlockCatalog.PaletteWidth;
                    _palette.SetPixel(x, y, day);
                    _nightPalette.SetPixel(x, y, NightPalette.Block(grass, day));
                }
            }
            _palette.Apply(false, false);
            _nightPalette.Apply(false, false);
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
            _nightPalette = BlockCatalog.CreateNightPaletteTexture(_palette);
            _material.SetTexture(NightPalette.MapId, _nightPalette);

            // Same palette, as a transparent surface, with the water's own shader (ripples, the sky
            // in it, glints) when its material is there.
            Material waterTemplate = Resources.Load<Material>(WaterMaterialResource);
            _waterMaterial = CreateTransparent(_material, new Color(1f, 1f, 1f, 0.72f), "VoxelWater (runtime)",
                waterTemplate != null ? waterTemplate.shader : null);
            _waterMaterial.SetFloat("_Smoothness", 0.6f);
        }

        /// <summary>The opaque palette material (terrain, buildings, machines); null until the first update.</summary>
        public Material TerrainMaterial => _material;

        /// <summary>A transparent copy of a palette material: block-lit Simple Lit with alpha blending,
        /// no depth write and no shadows. The caller owns (and destroys) the result.</summary>
        public static Material CreateTransparent(Material source, Color baseColor, string name, Shader shader = null)
        {
            var material = new Material(source) { name = name, hideFlags = HideFlags.DontSave };
            if (shader != null) material.shader = shader;
            material.SetColor("_BaseColor", baseColor);
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", 0f);
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            material.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.SetOverrideTag("RenderType", "Transparent");
            material.SetShaderPassEnabled("DepthOnly", false);
            material.SetShaderPassEnabled("ShadowCaster", false);
            material.renderQueue = (int)RenderQueue.Transparent;
            return material;
        }

        public static void Destroy(Object obj) => DestroyObject(obj);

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
                _paint?.Seen(coords[i].xz); // EXTRA-4: a coluna desenhada entra na pintura do mapa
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
                SliceY = ViewSlice.Level,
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
                _paint?.Seen(coords[i].xz); // EXTRA-4: a coluna desenhada entra na pintura do mapa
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
                Explored = world.Explored,
                SliceY = ViewSlice.Level,
                Cutaway = BuildingView.Hidden,
                UseCutaway = BuildingView.Active,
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

            // A mesh goes when its subchunk unloads, or stays loaded only as data (the camera left).
            _dataOnly.Update(this);
            _unloaded.Clear();
            foreach (KeyValuePair<int3, Mesh> pair in _meshes)
            {
                if (!Drawn(world, pair.Key))
                {
                    _unloaded.Add(pair.Key);
                    continue;
                }
                if (pair.Value.vertexCount == 0 || AboveSlice(pair.Key, config))
                    continue;

                Vector3 origin = (float3)VoxelMath.SubchunkOrigin(pair.Key, config.SubchunkSize);
                Graphics.RenderMesh(renderParams, pair.Value, 0, Matrix4x4.Translate(origin));
                DrawCounts.Terrain++;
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
                if (!Drawn(world, pair.Key))
                {
                    _unloaded.Add(pair.Key);
                    continue;
                }
                if (pair.Value.vertexCount == 0 || AboveSlice(pair.Key, config))
                    continue;
                Vector3 origin = (float3)VoxelMath.SubchunkOrigin(pair.Key, config.SubchunkSize);
                Graphics.RenderMesh(waterParams, pair.Value, 0, Matrix4x4.Translate(origin));
                DrawCounts.Water++;
            }
            foreach (int3 coord in _unloaded)
            {
                DestroyObject(_waterMeshes[coord]);
                _waterMeshes.Remove(coord);
            }
        }

        /// <summary>Loaded and not only data: it may keep a mesh.</summary>
        bool Drawn(VoxelWorldState world, int3 coord) =>
            world.LoadedSubchunks.TryGetValue(coord, out Entity entity)
            && !(_dataOnly.HasComponent(entity) && _dataOnly.IsComponentEnabled(entity));

        /// <summary>Whole subchunk above the cut level: nothing of it is drawn.</summary>
        static bool AboveSlice(int3 coord, VoxelWorldConfig config) =>
            ViewSlice.Active && (long)coord.y * config.SubchunkSize.y > ViewSlice.Level;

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
