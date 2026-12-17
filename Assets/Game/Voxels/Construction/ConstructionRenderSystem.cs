using System.Collections.Generic;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Hearth.Voxels.Construction
{
    /// <summary>
    /// Draws what is still to be built on each site as a translucent blueprint in the colours of
    /// its materials. The mesh is rebuilt when the site's Version changes.
    /// </summary>
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    [UpdateAfter(typeof(SubchunkRenderSystem))]
    public partial class ConstructionRenderSystem : SystemBase
    {
        readonly Dictionary<Entity, (uint Version, Mesh Mesh)> _meshes = new Dictionary<Entity, (uint, Mesh)>();
        readonly List<Entity> _gone = new List<Entity>();
        Material _ghost;
        Material _draft;
        EntityQuery _sites;

        // Pointer drags only translate the ghost. The ECS plan stays unchanged until release.
        public Entity MovingSite;
        public int3 Offset;

        public bool TryGetPreview(Entity site, out Mesh mesh)
        {
            bool found = _meshes.TryGetValue(site, out var entry);
            mesh = entry.Mesh;
            return found;
        }

        protected override void OnCreate()
        {
            _sites = GetEntityQuery(typeof(ConstructionSite), typeof(BuildTask));
            RequireForUpdate(_sites);
        }

        protected override void OnDestroy()
        {
            foreach (var entry in _meshes.Values)
                SubchunkRenderSystem.Destroy(entry.Mesh);
            _meshes.Clear();
            SubchunkRenderSystem.Destroy(_ghost);
            SubchunkRenderSystem.Destroy(_draft);
        }

        protected override void OnUpdate()
        {
            if (_ghost == null)
            {
                Material terrain = World.GetExistingSystemManaged<SubchunkRenderSystem>()?.TerrainMaterial;
                if (terrain == null) return;
                var shader = Resources.Load<Shader>("Zones/BuildingPlan");
                _ghost = new Material(shader) { hideFlags = HideFlags.DontSave };
                _ghost.SetTexture("_BaseMap", terrain.GetTexture("_BaseMap"));
                _ghost.SetColor("_BaseColor", new Color(0.87f, 0.79f, 0.58f));
                _draft = new Material(_ghost) { hideFlags = HideFlags.DontSave };
                _draft.SetColor("_BaseColor", new Color(0.40f, 0.75f, 0.92f));
            }

            var renderParams = new RenderParams(_ghost) { shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false };
            var draftParams = new RenderParams(_draft) { shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false };
            using NativeArray<Entity> sites = _sites.ToEntityArray(Allocator.Temp);
            foreach (Entity entity in sites)
            {
                ConstructionSite site = EntityManager.GetComponentData<ConstructionSite>(entity);
                // The cut level is part of the key: ghosts above it are left out.
                uint key = math.hash(new uint3(site.Version, (uint)ViewSlice.Level, (uint)BuildingView.Mode));
                if (!_meshes.TryGetValue(entity, out var entry) || entry.Version != key)
                {
                    entry = (key, Build(EntityManager.GetBuffer<BuildTask>(entity, true), entry.Mesh));
                    _meshes[entity] = entry;
                }
                if (entry.Mesh.vertexCount > 0)
                    Graphics.RenderMesh(site.Draft ? draftParams : renderParams, entry.Mesh, 0,
                        site.Draft && entity == MovingSite ? Matrix4x4.Translate((float3)Offset) : Matrix4x4.identity);
            }

            _gone.Clear();
            foreach (Entity entity in _meshes.Keys)
                if (!EntityManager.Exists(entity) || !EntityManager.HasComponent<ConstructionSite>(entity))
                    _gone.Add(entity);
            foreach (Entity entity in _gone)
            {
                SubchunkRenderSystem.Destroy(_meshes[entity].Mesh);
                _meshes.Remove(entity);
            }
        }

        /// <summary>Unit cubes for every voxel still to be placed, without the faces two of them share.</summary>
        static Mesh Build(DynamicBuffer<BuildTask> tasks, Mesh mesh)
        {
            int first = int.MaxValue;
            if (BuildingView.Mode == BuildingViewMode.LowWalls)
                foreach (var t in tasks)
                    if (t.Stage == BuildStage.Walls && t.Block != BlockIds.Air) first = math.min(first, t.Voxel.y);
            var pending = new NativeHashSet<int3>(tasks.Length, Allocator.Temp);
            for (int i = 0; i < tasks.Length; i++)
                if (!tasks[i].Done && tasks[i].Block != BlockIds.Air && tasks[i].Voxel.y <= ViewSlice.Level
                    && !BuildingView.Leaves(BuildingView.Mode, tasks[i], first))
                    pending.Add(tasks[i].Voxel);

            var verts = new NativeList<VoxelVertex>(pending.Count * 8, Allocator.Temp);
            var indices = new NativeList<uint>(pending.Count * 12, Allocator.Temp);
            for (int i = 0; i < tasks.Length; i++)
            {
                BuildTask task = tasks[i];
                if (task.Done || task.Block == BlockIds.Air || !pending.Contains(task.Voxel)) continue;
                float3 center = (float3)task.Voxel + 0.5f;
                for (int f = 0; f < 6; f++)
                    if (!pending.Contains(task.Voxel + VoxelMath.FaceDirections[f]))
                        PaletteMesh.BoxFace(verts, indices, center, new float3(1f), quaternion.identity, f, task.Block);
            }
            mesh = PaletteMesh.Upload(mesh, verts, indices, "ConstructionPreview");
            pending.Dispose();
            verts.Dispose();
            indices.Dispose();
            return mesh;
        }
    }
}
