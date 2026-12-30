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
        static readonly Color Red = new Color32(185, 83, 61, 255);

        EntityQuery _posts, _caravans;

        EntityQuery _carts, _barriers, _envoys, _collectors;

        /// <summary>M-028: a carroça de quem busca a parte da divisão fica a tantos blocos atrás dele fora da estrada.</summary>
        const float CollectorCartBehind = 2.2f;

        protected override void OnCreate()
        {
            _posts = GetEntityQuery(ComponentType.ReadOnly<Outpost>());
            _caravans = GetEntityQuery(ComponentType.ReadOnly<NeighbourCaravan>(), ComponentType.ReadOnly<TravelGroup>(), ComponentType.ReadOnly<TravelStep>());
            _carts = GetEntityQuery(ComponentType.ReadOnly<Cart>());
            _barriers = GetEntityQuery(ComponentType.ReadOnly<CartBarrier>());
            _envoys = GetEntityQuery(ComponentType.ReadOnly<EnvoyTrip>(), ComponentType.ReadOnly<TravelGroup>(), ComponentType.ReadOnly<TravelStep>());
            _collectors = GetEntityQuery(ComponentType.ReadOnly<ShareCollector>(), ComponentType.ReadOnly<Envoy>(), ComponentType.ReadOnly<VillagerBody>());
            RequireAnyForUpdate(_posts, _caravans, _carts, _barriers, _envoys, _collectors);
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
            // H2-3: a caravana vizinha é um grupo de viagem; a carroça dela vai à frente.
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
            // M-028: a carroça de quem vem buscar a parte da divisão: na estrada, atrás dele, ou parada junto do estandarte.
            using var envoys = _envoys.ToEntityArray(Allocator.Temp);
            foreach (Entity g in envoys)
            {
                if (em.GetComponentData<EnvoyTrip>(g).Kind != EnvoyKind.Collect) continue;
                TravelGroup t = em.GetComponentData<TravelGroup>(g);
                var steps = em.GetBuffer<TravelStep>(g, true).Reinterpret<int3>();
                if (steps.Length == 0) continue;
                int3 lead = steps[math.clamp((int)t.Progress, 0, steps.Length - 1)];
                if (Visible(lead, view, chunkSize, chunks)) DrawCart(At(steps, t.Progress, lead, out Quaternion facing), facing, true, false);
            }
            using var collectors = _collectors.ToEntityArray(Allocator.Temp);
            foreach (Entity e in collectors)
            {
                ShareCollector c = em.GetComponentData<ShareCollector>(e);
                VillagerBody body = em.GetComponentData<VillagerBody>(e);
                bool parked = c.StandSet && !em.GetComponentData<Envoy>(e).Leaving;
                Quaternion facing = parked ? Quaternion.identity : Quaternion.Euler(0f, math.degrees(body.Heading), 0f);
                int3 cell = parked ? c.Stand : body.Feet;
                if (!Visible(cell, view, chunkSize, chunks)) continue;
                // Sempre atrás de onde ele para: a célula dele fica livre para carregar.
                Vector3 position = (parked ? Centre(c.Stand) : (Vector3)body.Position) - facing * Vector3.forward * CollectorCartBehind;
                DrawCart(position, facing, true, c.Loaded > 0);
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
                DrawCart(position, facing, false, loaded, c.Harness && !HasPuller(em, c.Group, c), c.Broken);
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

        static bool HasPuller(EntityManager em, Entity group, in Cart cart)
        {
            if (group == Entity.Null || !em.HasComponent<TravelCart>(group) || Carts.HasOx(em, cart)) return false;
            Entity driver = em.GetComponentData<TravelCart>(group).Driver;
            return driver != Entity.Null && em.HasComponent<Travelling>(driver)
                && em.GetComponentData<Travelling>(driver).Group == group;
        }

        // A mesma interpolação da carroça mantém as mãos nos cabos inclusive na última célula.
        public static bool PlaceTraveller(EntityManager em, Entity person, ref VillagerBody body)
        {
            if (!em.HasComponent<Travelling>(person)) return false;
            Travelling travel = em.GetComponentData<Travelling>(person);
            Entity group = travel.Group;
            bool pulls;
            if (!em.HasComponent<TravelGroup>(group) || !em.HasBuffer<TravelStep>(group)) return false;
            if (em.HasComponent<NeighbourCaravan>(group) || (em.HasComponent<EnvoyTrip>(group) && em.GetComponentData<EnvoyTrip>(group).Kind == EnvoyKind.Collect))
            {
                pulls = em.HasComponent<NeighbourFolk>(person) && !em.GetComponentData<NeighbourFolk>(person).Guard;
            }
            else
            {
                if (!em.HasComponent<TravelCart>(group)) return false;
                TravelCart tc = em.GetComponentData<TravelCart>(group);
                if (!em.HasComponent<Cart>(tc.Cart)) return false;
                pulls = tc.Driver == person && !Carts.HasOx(em, em.GetComponentData<Cart>(tc.Cart));
            }
            var steps = em.GetBuffer<TravelStep>(group, true).Reinterpret<int3>();
            if (steps.Length == 0) return false;
            float progress = em.GetComponentData<TravelGroup>(group).Progress;
            Vector3 pos = At(steps, progress, steps[0], out Quaternion facing);
            if (pulls && !body.Sleeping)
            {
                body.Position = pos + facing * Vector3.forward * 3.5f;
                body.Heading = facing.eulerAngles.y * Mathf.Deg2Rad;
                return true;
            }
            // Afasta a escolta da caixa apenas na cópia visual do corpo.
            Vector3 local = Quaternion.Inverse(facing) * ((Vector3)body.Position - pos);
            if (Mathf.Abs(local.x) < 3f && local.z > -2.8f && local.z < 4.8f)
            {
                local.x = (travel.Slot % 2 == 0 ? -1f : 1f) * 3.1f;
                body.Position = pos + facing * local;
            }
            return false;
        }

        public static void DrawCart(Vector3 position, Quaternion direction, bool visitor, bool loaded, bool harness = false, bool broken = false)
        {
            if (!VoxArt.Ready) return;
            ClipProbe.Owner = "cart";
            var cart = Matrix4x4.TRS(position + Vector3.up * (VoxMesher.VoxelSize * 0.5f), direction, Vector3.one);
            if (broken)
            {
                // EXTRA-8, PROVISÓRIO até a arte: a mesma carroça tombada de lado, com a roda esquerda caída no chão.
                Matrix4x4 fallen = Matrix4x4.TRS(cart.GetPosition(), direction, Vector3.one);
                Mesh wheel = VoxArt.Mesh("frontier/roda_esquerda");
                if (wheel != null)
                {
                    // Deitada no chão, ao lado de onde ela rodava: gira em volta do próprio centro.
                    Bounds b = wheel.bounds;
                    float side = Mathf.Sign(b.center.x);
                    var lying = new Vector3(b.center.x + side * 1.1f, b.extents.x + 0.05f, b.center.z - 0.4f);
                    VoxArt.Draw(wheel, fallen * Matrix4x4.TRS(lying, Quaternion.Euler(0f, 25f, 84f), Vector3.one) * Matrix4x4.Translate(-b.center));
                    cart = fallen * Matrix4x4.TRS(new Vector3(0f, -0.12f, 0f), Quaternion.Euler(0f, 0f, -14f * side), Vector3.one);
                }
            }
            VoxArt.Draw(visitor ? "frontier/carroca_viagem" : "frontier/carroca_campo", cart);
            if (!broken) VoxArt.Draw("frontier/roda_esquerda", cart);
            VoxArt.Draw("frontier/roda_direita", cart);
            if (loaded) VoxArt.Draw("frontier/carga", cart);
            if (harness) VoxArt.Draw("frontier/arreio", cart);
            ClipProbe.Owner = "other";
        }

        static void Box(Matrix4x4 parent, float x, float y, float z, float w, float h, float d, Color color) =>
            Cubes.Box(parent, new Vector3(x, y, z), new Vector3(w, h, d), color);
    }
}
