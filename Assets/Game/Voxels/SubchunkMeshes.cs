using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Hearth.Voxels
{
    /// <summary>
    /// The meshes of the loaded subchunks (terrain, or water), each on a hidden renderer standing in the scene. They
    /// are touched only when a mesh is built, its subchunk leaves, or the view is cut at another level.
    /// </summary>
    sealed class SubchunkMeshes
    {
        sealed class Piece
        {
            public Mesh Mesh;
            public MeshRenderer Renderer;
            public int Index;
            public bool Visible;
        }

        /// <summary>Which of the meshes' subchunks left, or stay loaded only as data (the camera left).</summary>
        [BurstCompile]
        struct GoneJob : IJob
        {
            [ReadOnly] public NativeArray<int3> Coords;
            [ReadOnly] public NativeHashMap<int3, Entity> Loaded;
            [ReadOnly] public ComponentLookup<DataOnly> DataOnly;
            public NativeList<int3> Gone;

            public void Execute()
            {
                for (int i = 0; i < Coords.Length; i++)
                    if (!Loaded.TryGetValue(Coords[i], out Entity e) || DataOnly.HasComponent(e) && DataOnly.IsComponentEnabled(e)) Gone.Add(Coords[i]);
            }
        }

        readonly Dictionary<int3, Piece> _pieces = new Dictionary<int3, Piece>();
        readonly string _name;
        readonly ShadowCastingMode _shadows;
        NativeList<int3> _coords;
        GameObject _root;
        int _level = ViewSlice.Off;

        public SubchunkMeshes(string name, ShadowCastingMode shadows)
        {
            _name = name;
            _shadows = shadows;
        }

        public int Count => _pieces.Count;
        /// <summary>How many are standing in view distance, with something in them.</summary>
        public int Shown { get; private set; }

        public IEnumerable<Mesh> All
        {
            get { foreach (Piece piece in _pieces.Values) yield return piece.Mesh; }
        }

        public bool TryGet(int3 coord, out Mesh mesh)
        {
            bool found = _pieces.TryGetValue(coord, out Piece piece);
            mesh = found ? piece.Mesh : null;
            return found;
        }

        /// <summary>A subchunk's mesh, to be filled (then say Changed).</summary>
        public Mesh For(int3 coord)
        {
            if (_pieces.TryGetValue(coord, out Piece piece)) return piece.Mesh;
            if (!_coords.IsCreated) _coords = new NativeList<int3>(256, Allocator.Persistent);
            piece = new Piece { Mesh = new Mesh { name = $"{_name} {coord}", hideFlags = HideFlags.DontSave }, Index = _coords.Length };
            piece.Mesh.MarkDynamic();
            _coords.Add(coord);
            _pieces.Add(coord, piece);
            return piece.Mesh;
        }

        public void Changed(int3 coord, in VoxelWorldConfig config) => Refresh(coord, _pieces[coord], config);

        /// <summary>Standing in the scene if it has something in it and is not wholly above the cut level.</summary>
        void Refresh(int3 coord, Piece piece, in VoxelWorldConfig config)
        {
            bool visible = piece.Mesh.vertexCount > 0 && !(ViewSlice.Active && (long)coord.y * config.SubchunkSize.y > ViewSlice.Level);
            if (visible && piece.Renderer == null)
            {
                var stand = new GameObject(piece.Mesh.name) { hideFlags = HideFlags.HideAndDontSave };
                stand.transform.SetParent(Root.transform, false);
                stand.transform.localPosition = (float3)VoxelMath.SubchunkOrigin(coord, config.SubchunkSize);
                stand.AddComponent<MeshFilter>().sharedMesh = piece.Mesh;
                piece.Renderer = stand.AddComponent<MeshRenderer>();
                piece.Renderer.shadowCastingMode = _shadows;
                piece.Renderer.receiveShadows = true;
                piece.Renderer.sharedMaterial = _material;
                piece.Visible = true;
                Shown++;
            }
            if (piece.Visible == visible) return;
            piece.Visible = visible;
            piece.Renderer.enabled = visible;
            Shown += visible ? 1 : -1;
        }

        Material _material;

        GameObject Root
        {
            get
            {
                if (_root != null) return _root;
                _root = new GameObject($"{_name} (runtime)") { hideFlags = HideFlags.HideAndDontSave };
                if (Application.isPlaying) Object.DontDestroyOnLoad(_root);
                return _root;
            }
        }

        /// <summary>This frame: what left goes, and everything follows the material and the cut level.</summary>
        public void Show(Material material, in VoxelWorldConfig config, in VoxelWorldState world, ComponentLookup<DataOnly> dataOnly, JobHandle after)
        {
            if (_pieces.Count == 0) return;
            after.Complete();
            var gone = new NativeList<int3>(Allocator.TempJob);
            new GoneJob { Coords = _coords.AsArray(), Loaded = world.LoadedSubchunks, DataOnly = dataOnly, Gone = gone }.Run();
            for (int i = 0; i < gone.Length; i++) Remove(gone[i]);
            gone.Dispose();

            bool lost = _root == null; // someone emptied the scene: the renderers went with it
            if (lost || material != _material || _level != ViewSlice.Level)
            {
                _level = ViewSlice.Level;
                _material = material;
                if (lost) Shown = 0;
                foreach (KeyValuePair<int3, Piece> pair in _pieces)
                {
                    if (lost) { pair.Value.Renderer = null; pair.Value.Visible = false; }
                    Refresh(pair.Key, pair.Value, config);
                    if (pair.Value.Renderer != null) pair.Value.Renderer.sharedMaterial = material;
                }
            }
            if (_root != null && !_root.activeSelf) _root.SetActive(true);
        }

        /// <summary>Nothing of it is drawn until the next Show (the world stopped being drawn).</summary>
        public void Hide()
        {
            if (_root != null) _root.SetActive(false);
        }

        void Remove(int3 coord)
        {
            Piece piece = _pieces[coord];
            if (piece.Visible) Shown--;
            if (piece.Renderer != null) SubchunkRenderSystem.DestroyObject(piece.Renderer.gameObject);
            SubchunkRenderSystem.DestroyObject(piece.Mesh);
            int last = _coords.Length - 1;
            if (piece.Index != last) _pieces[_coords[last]].Index = piece.Index;
            _coords.RemoveAtSwapBack(piece.Index);
            _pieces.Remove(coord);
        }

        public void Dispose()
        {
            foreach (Piece piece in _pieces.Values) SubchunkRenderSystem.DestroyObject(piece.Mesh);
            _pieces.Clear();
            SubchunkRenderSystem.DestroyObject(_root);
            _root = null;
            Shown = 0;
            if (_coords.IsCreated) _coords.Dispose();
        }
    }
}
