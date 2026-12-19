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

        protected override void OnCreate()
        {
            _posts = GetEntityQuery(ComponentType.ReadOnly<Outpost>());
            _caravans = GetEntityQuery(ComponentType.ReadOnly<Town>(), ComponentType.ReadOnly<OutpostRoad>());
            RequireAnyForUpdate(_posts, _caravans);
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
            double now = SystemAPI.GetSingleton<WorldTime>().Seconds;
            using var destinations = _caravans.ToEntityArray(Allocator.Temp);
            foreach (var e in destinations)
            {
                Town t = em.GetComponentData<Town>(e);
                var visit = t.Visitor;
                if (visit.Active && Visible(visit.Cell,view,chunkSize,chunks))
                    DrawCart(new Outpost { Trip=2, AmbushUntil=visit.AmbushUntil, Fight=visit.Fight, CartCell=visit.Cell,
                        Progress=visit.Progress, LastTravel=visit.Blocked ? now : visit.LastTravel },
                        em.GetBuffer<VisitingStep>(e,true).Reinterpret<OutpostRoad>(),now,true,visit.Guard);
                if (!t.OnRoad || !Visible(t.CartCell, view, chunkSize, chunks)) continue;
                DrawCart(new Outpost { Trip = 1, AmbushUntil = t.AmbushUntil, Fight = t.Fight, CartCell = t.CartCell, Progress = t.RoadProgress, LastTravel = t.LastTravel },
                    em.GetBuffer<OutpostRoad>(e, true), now, trade:true);
            }
            using var entities = _posts.ToEntityArray(Allocator.Temp);
            float time = (float)SystemAPI.Time.ElapsedTime;
            foreach (Entity e in entities)
            {
                if (!em.HasBuffer<OutpostRoad>(e)) continue;
                Outpost p = em.GetComponentData<Outpost>(e);
                // The marker: its model (approved 19/12), standing, or fallen on a ruin; see-through on the way.
                if (p.Phase is OutpostPhase.Founded or OutpostPhase.Ruin && Visible(p.Site, view, chunkSize, chunks))
                    DrawMarker(p.Site, fallen: p.Phase == OutpostPhase.Ruin);
                else if (p.Phase == OutpostPhase.Travelling && Visible(p.Site, view, chunkSize, chunks))
                    DrawMarker(p.Site, ghost: true);
                if (!p.CartRetired && Visible(p.CartCell, view, chunkSize, chunks))
                    DrawCart(p, em.GetBuffer<OutpostRoad>(e, true), now, loaded: OutpostSystem.CargoCount(em, e) > 0);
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

        static bool Visible(int3 cell, Vector3 eye, int3 size, NativeHashMap<int3, Entity> chunks)
            => !ViewSlice.HidesThingAt(cell.y) && (Centre(cell) - eye).sqrMagnitude < 200 * 200
                && (chunks.ContainsKey(VoxelMath.WorldToSubchunk(cell, size))
                    || chunks.ContainsKey(VoxelMath.WorldToSubchunk(cell - new int3(0, 1, 0), size)));

        static Vector3 Centre(int3 cell) => new Vector3(cell.x + 0.5f, cell.y, cell.z + 0.5f);

        static void DrawCart(in Outpost p, DynamicBuffer<OutpostRoad> road, double now, bool trade = false, float guard = 0, bool loaded = false)
        {
            if (p.AmbushUntil > 0 && VoxArt.Ready)
            {
                ColonyRenderSystem.DrawOrc(new Raider { Kind = RaiderKind.Raider, Home = p.CartCell,
                    Position = RoadFight.Position(p.CartCell), Health = p.Fight.Health, MaxHealth = Combat.AmbushHealth,
                    Heading = p.Fight.Heading, StrikeUntil = p.Fight.StrikeUntil, WorkTimer = 1 }, now);
            }
            bool ferry = false;
            Vector3 position = Centre(p.CartCell);
            Quaternion direction = Quaternion.identity;
            if (road.Length > 1)
            {
                float t = p.Progress + (p.AmbushUntil > 0 ? 0 : (float)math.max(0.0, now - p.LastTravel) * OutpostRules.CartSpeed);
                if (trade && p.AmbushUntil == 0) t = TradeTravel.Advance(road,p.Progress,now-p.LastTravel);
                t = math.clamp(t, 0, road.Length - 1);
                int i = math.min((int)t, road.Length - 2);
                Vector3 a = Centre(road[i].Cell);
                Vector3 b = Centre(road[i + 1].Cell);
                position = Vector3.Lerp(a, b, t - i);
                ferry = trade && (road[i].Ferry || road[i+1].Ferry);
                if (trade && !ferry && Mathf.Abs(a.y-b.y) > 1)
                {
                    Vector3 low = a.y < b.y ? a : b, high = a.y < b.y ? b : a;
                    float rise = high.y-low.y;
                    float fraction = a.y < b.y ? t-i : 1-(t-i);
                    float lift = fraction * (rise+1);
                    Vector3 top = new Vector3(low.x,high.y,low.z);
                    position = lift < rise ? low + Vector3.up * lift : Vector3.Lerp(top,high,lift-rise);
                    var rig = Matrix4x4.TRS(low,Quaternion.LookRotation(high-top),Vector3.one);
                    for (int sign=-1;sign<=1;sign+=2)
                    {
                        Box(rig, sign*.85f,(rise+2)/2,0,.14f,rise+2,.14f,Timber);
                        float cable = rise+2-(position.y-low.y);
                        Box(rig,sign*.65f,rise+2-cable/2,0,.06f,cable,.06f,Gold);
                    }
                    Box(rig,0,rise+2,0,1.95f,.2f,.22f,Plank);
                    Box(rig,0,position.y-low.y,0,1.55f,.1f,1.8f,Plank);
                }
                direction = Quaternion.LookRotation(new Vector3(b.x - a.x, 0, b.z - a.z));
            }
            Matrix4x4 cart = Matrix4x4.TRS(position, direction, Vector3.one);
            if (guard > 0)
            {
                Vector3 feet = p.AmbushUntil > 0 ? (Vector3)RoadFight.Position(p.CartCell) + Vector3.back :
                    position + direction * Vector3.right * .87f;
                var sentry = Matrix4x4.TRS(feet,p.AmbushUntil > 0 ? Quaternion.identity : direction,Vector3.one);
                Box(sentry,0,.32f,0,.35f,.64f,.32f,Timber);
                Box(sentry,0,.93f,0,.52f,.68f,.4f,Moss);
                Box(sentry,0,1.47f,0,.45f,.44f,.42f,Plank);
                Box(sentry,0,1.65f,0,.52f,.22f,.52f,Iron);
                Box(sentry,-.32f,.93f,.22f,.38f,.59f,.13f,Gold);
                Box(sentry,.34f,1.1f,.26f,.09f,.9f,.1f,Iron);
            }
            if (ferry)
            {
                for (int j=-3; j<=3; j++)
                    Box(cart,0,-0.09f,j*0.4f,2.3f,0.18f,0.37f,j%2 == 0 ? Timber : Plank);
                for (int side=-1;side<=1;side+=2)
                {
                    Box(cart,side*.9f,-.24f,0,.4f,.32f,3.1f,Timber);
                    Box(cart,side*1.06f,.16f,0,.13f,.3f,2.8f,Plank);
                }
            }
            Box(cart, 0, 0.35f, 0, 0.94f, 0.24f, 1.5f, Timber);
            Box(cart, -0.52f, 0.35f, 0, 0.2f, 0.61f, 0.61f, Iron);
            Box(cart, 0.52f, 0.35f, 0, 0.2f, 0.61f, 0.61f, Iron);
            Box(cart, 0, 0.49f, 0.8f, 0.15f, 0.13f, 0.85f, Plank);
            Box(cart, 0, 0.59f, -0.1f, 0.75f, 0.34f, 0.92f, p.Trip == 1 || loaded ? Moss : Plank);
        }

        static void Box(Matrix4x4 parent, float x, float y, float z, float w, float h, float d, Color color) =>
            Cubes.Box(parent, new Vector3(x, y, z), new Vector3(w, h, d), color);
    }
}
