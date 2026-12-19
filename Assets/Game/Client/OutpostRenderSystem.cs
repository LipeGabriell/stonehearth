using Hearth.Village;
using Hearth.Voxels;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Client
{
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    [UpdateAfter(typeof(ColonyRenderSystem))]
    public partial class OutpostRenderSystem : SystemBase
    {
        static readonly Color Timber = new Color32(100, 57, 37, 255);
        static readonly Color Plank = new Color32(182, 129, 77, 255);
        static readonly Color Stone = new Color32(107, 109, 100, 255);
        static readonly Color Iron = new Color32(48, 53, 54, 255);
        static readonly Color Moss = new Color32(87, 117, 86, 255);
        static readonly Color Gold = new Color32(241, 187, 86, 255);
        static readonly Color Red = new Color32(185, 83, 61, 255);

        EntityQuery _posts, _caravans;

        EntityQuery _carts, _barriers;

        protected override void OnCreate()
        {
            _posts = GetEntityQuery(ComponentType.ReadOnly<Outpost>());
            _caravans = GetEntityQuery(ComponentType.ReadOnly<NeighbourCaravan>(), ComponentType.ReadOnly<TravelGroup>(), ComponentType.ReadOnly<TravelStep>());
            _carts = GetEntityQuery(ComponentType.ReadOnly<Cart>());
            _barriers = GetEntityQuery(ComponentType.ReadOnly<CartBarrier>());
            RequireAnyForUpdate(_posts, _caravans, _carts, _barriers);
            RequireForUpdate<VoxelWorldState>();
            RequireForUpdate<VoxelWorldConfig>();
            RequireForUpdate<WorldTime>();
        }

        protected override void OnUpdate()
        {
            if (!Cubes.Ready) return;
            Camera camera = Camera.main;
            if (camera == null) return;
            Vector3 view = camera.transform.position;
            EntityManager em = EntityManager;
            var chunks = SystemAPI.GetSingleton<VoxelWorldState>().LoadedSubchunks;
            int3 chunkSize = SystemAPI.GetSingleton<VoxelWorldConfig>().SubchunkSize;
            // H2-3: a caravana vizinha é um grupo de viagem; a carroça dela vai à frente (PROVISÓRIO: a de sempre).
            using var caravans = _caravans.ToEntityArray(Allocator.Temp);
            foreach (Entity g in caravans)
            {
                TravelGroup t = em.GetComponentData<TravelGroup>(g);
                var steps = em.GetBuffer<TravelStep>(g, true).Reinterpret<int3>();
                if (steps.Length == 0) continue;
                int3 lead = steps[math.clamp((int)t.Progress, 0, steps.Length - 1)];
                if (!Visible(lead, view, chunkSize, chunks)) continue;
                DrawCart(At(steps, t.Progress, lead, out Quaternion facing), facing, true, em.GetComponentData<NeighbourCaravan>(g).Stacks > 0);
            }
            // As carroças da vila (H2-2): paradas onde estão, ou na estrada com o grupo delas.
            using var carts = _carts.ToEntityArray(Allocator.Temp);
            foreach (Entity e in carts)
            {
                Cart c = em.GetComponentData<Cart>(e);
                if (!Visible(c.Cell, view, chunkSize, chunks)) continue;
                Vector3 position = Centre(c.Cell);
                Quaternion facing = Quaternion.identity;
                if (c.Group != Entity.Null && em.Exists(c.Group) && em.HasComponent<TravelGroup>(c.Group))
                {
                    TravelGroup g = em.GetComponentData<TravelGroup>(c.Group);
                    var steps = em.GetBuffer<TravelStep>(c.Group, true).Reinterpret<int3>();
                    position = At(steps, g.Progress, c.Cell, out facing);
                }
                bool loaded = em.GetBuffer<CartLoad>(e, true).Length > 0 || (c.Owner != Entity.Null && em.Exists(c.Owner) && em.HasComponent<Outpost>(c.Owner) && OutpostSystem.CargoCount(em, c.Owner) > 0);
                DrawCart(position, facing, false, loaded, c.Harness);
            }
            // Marca provisória de "falta rampa" (estaca de pedra) e "falta ponte" (estaca de madeira com tábua).
            using var barriers = _barriers.ToComponentDataArray<CartBarrier>(Allocator.Temp);
            foreach (CartBarrier b in barriers)
            {
                if (!Visible(b.Cell, view, chunkSize, chunks)) continue;
                var at = Matrix4x4.TRS(Centre(b.Cell), Quaternion.identity, Vector3.one);
                Box(at, 0, 0.9f, 0, 0.22f, 1.8f, 0.22f, b.Bridge ? Timber : Stone);
                Box(at, 0, 1.75f, 0, 0.8f, 0.4f, 0.12f, Red);
                if (b.Bridge) Box(at, 0, 1.75f, 0.08f, 0.6f, 0.2f, 0.06f, Plank);
            }
            using var entities = _posts.ToEntityArray(Allocator.Temp);
            float time = (float)SystemAPI.Time.ElapsedTime;
            foreach (Entity e in entities)
            {
                Outpost p = em.GetComponentData<Outpost>(e);
                // The marker: its model (approved 19/12), standing, or fallen on a ruin; see-through on the way.
                if (p.Phase is OutpostPhase.Founded or OutpostPhase.Ruin && Visible(p.Site, view, chunkSize, chunks))
                    DrawMarker(p.Site, fallen: p.Phase == OutpostPhase.Ruin);
                else if (p.Phase == OutpostPhase.Taken && Visible(p.Site, view, chunkSize, chunks))
                {
                    // H2-4: o marco caído e o poste dos orcs no lugar.
                    DrawMarker(p.Site, fallen: true);
                    DrawOrcPole(p.Site);
                }
                else if (p.Phase == OutpostPhase.Travelling && Visible(p.Site, view, chunkSize, chunks))
                    DrawMarker(p.Site, ghost: true);
            }
        }

        /// <summary>The outpost's marker (frontier/outpost_marker, or _fallen) standing on its cell; a
        /// see-through ghost where one is about to be put or is on its way.</summary>
        public static void DrawMarker(int3 site, bool fallen = false, bool ghost = false)
        {
            if (!VoxArt.Ready) return;
            string model = fallen ? "frontier/outpost_marker_fallen" : "frontier/outpost_marker";
            var at = Matrix4x4.TRS(new Vector3(site.x + 0.5f, site.y + VoxMesher.VoxelSize * 0.5f, site.z + 0.5f), Quaternion.identity, Vector3.one);
            if (ghost) VoxArt.DrawGhost(VoxArt.Mesh(model), at);
            else VoxArt.Draw(model, at);
        }

        static readonly Color Soot = new Color32(38, 34, 33, 255);

        /// <summary>O poste dos orcs num posto tomado (H2-4). PROVISÓRIO até a arte: uma estaca de tora
        /// com um bloco escuro em cima, ao lado do marco caído.</summary>
        static void DrawOrcPole(int3 site)
        {
            var at = Matrix4x4.TRS(new Vector3(site.x + 1.5f, site.y, site.z + 0.5f), Quaternion.identity, Vector3.one);
            Box(at, 0, 1.2f, 0, 0.3f, 2.4f, 0.3f, Timber);
            Box(at, 0, 2.65f, 0, 0.6f, 0.5f, 0.6f, Soot);
        }

        static bool Visible(int3 cell, Vector3 eye, int3 size, NativeHashMap<int3, Entity> chunks)
            => !ViewSlice.HidesThingAt(cell.y) && (Centre(cell) - eye).sqrMagnitude < 200 * 200
                && (chunks.ContainsKey(VoxelMath.WorldToSubchunk(cell, size))
                    || chunks.ContainsKey(VoxelMath.WorldToSubchunk(cell - new int3(0, 1, 0), size)));

        static Vector3 Centre(int3 cell) => new Vector3(cell.x + 0.5f, cell.y, cell.z + 0.5f);

        static Vector3 At(DynamicBuffer<int3> road, float progress, int3 fallback, out Quaternion facing)
        {
            var cells = road.AsNativeArray();
            return At(cells, progress, fallback, out facing);
        }

        static Vector3 At(NativeArray<int3> road, float progress, int3 fallback, out Quaternion facing)
        {
            facing = Quaternion.identity;
            if (road.Length < 2) return Centre(fallback);
            float t = math.clamp(progress, 0, road.Length - 1);
            int i = math.min((int)t, road.Length - 2);
            Vector3 a = Centre(road[i]), b = Centre(road[i + 1]);
            if ((b - a).sqrMagnitude > 1e-6f) facing = Quaternion.LookRotation(new Vector3(b.x - a.x, 0, b.z - a.z));
            return Vector3.Lerp(a, b, t - i);
        }

        /// <summary>A carroça (PROVISÓRIA: a de sempre em cubos; com arreio, uma faixa de couro na frente).</summary>
        static void DrawCart(Vector3 position, Quaternion direction, bool visitor, bool loaded = false, bool harness = false)
        {
            Matrix4x4 cart = Matrix4x4.TRS(position, direction, Vector3.one);
            Box(cart, 0, 0.35f, 0, 0.94f, 0.24f, 1.5f, Timber);
            Box(cart, -0.52f, 0.35f, 0, 0.2f, 0.61f, 0.61f, Iron);
            Box(cart, 0.52f, 0.35f, 0, 0.2f, 0.61f, 0.61f, Iron);
            Box(cart, 0, 0.49f, 0.8f, 0.15f, 0.13f, 0.85f, Plank);
            Box(cart, 0, 0.59f, -0.1f, 0.75f, 0.34f, 0.92f, visitor || loaded ? Moss : Plank);
            if (harness) Box(cart, 0, 0.56f, 1.2f, 0.6f, 0.1f, 0.12f, Red);
        }

        static void Box(Matrix4x4 parent, float x, float y, float z, float w, float h, float d, Color color) =>
            Cubes.Box(parent, new Vector3(x, y, z), new Vector3(w, h, d), color);
    }
}
