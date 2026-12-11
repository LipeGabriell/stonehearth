using Hearth.Village;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Hearth.Client
{
    /// <summary>Draws tinted unit cubes: every prop of the colony is built from these.</summary>
    public static class Cubes
    {
        static Mesh s_cube;
        static Material s_material;
        static MaterialPropertyBlock s_props;
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        public static bool Ready => s_material != null;

        public static void Init(Material terrain)
        {
            if (s_material != null || terrain == null) return;
            s_material = new Material(terrain) { name = "Props (runtime)", hideFlags = HideFlags.DontSave };
            s_material.SetTexture("_BaseMap", Texture2D.whiteTexture);
            s_material.enableInstancing = true;
            s_props = new MaterialPropertyBlock();
            s_cube = BuildCube();
        }

        static Mesh BuildCube()
        {
            var mesh = new Mesh { name = "PropCube", hideFlags = HideFlags.DontSave };
            var verts = new System.Collections.Generic.List<Vector3>();
            var normals = new System.Collections.Generic.List<Vector3>();
            var tris = new System.Collections.Generic.List<int>();
            Vector3[] dirs = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
            foreach (Vector3 n in dirs)
            {
                Vector3 t1 = Mathf.Abs(n.y) > 0.5f ? Vector3.right : Vector3.up;
                Vector3 t2 = Vector3.Cross(n, t1);
                int start = verts.Count;
                Vector3 c = n * 0.5f;
                verts.Add(c - t1 * 0.5f - t2 * 0.5f);
                verts.Add(c + t1 * 0.5f - t2 * 0.5f);
                verts.Add(c + t1 * 0.5f + t2 * 0.5f);
                verts.Add(c - t1 * 0.5f + t2 * 0.5f);
                for (int i = 0; i < 4; i++) normals.Add(n);
                tris.AddRange(new[] { start, start + 1, start + 2, start, start + 2, start + 3 });
            }
            mesh.SetVertices(verts);
            mesh.SetNormals(normals);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        public static void Draw(Matrix4x4 matrix, Color color, bool shadows = true)
        {
            if (s_material == null) return;
            if (ViewSlice.HidesThingAt(matrix.m13)) return; // above the cut level
            s_props.SetColor(BaseColor, color);
            var rp = new RenderParams(s_material)
            {
                matProps = s_props,
                shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off,
                receiveShadows = true,
            };
            Graphics.RenderMesh(rp, s_cube, 0, matrix);
        }

        /// <summary>A box by centre, size and rotation, relative to a parent matrix.</summary>
        public static void Box(Matrix4x4 parent, Vector3 centre, Vector3 size, Color color, Quaternion? rotation = null, bool shadows = true) =>
            Draw(parent * Matrix4x4.TRS(centre, rotation ?? Quaternion.identity, size), color, shadows);
    }

    /// <summary>
    /// Draws the colony's living things and loose things: villagers (blocky, animated by walk
    /// phase and work), items on the ground, stockpiles, crops, tree markings and the banner.
    /// </summary>
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    [UpdateAfter(typeof(SubchunkRenderSystem))]
    public partial class ColonyRenderSystem : SystemBase
    {
        public static Entity Selected;

        EntityQuery _villagers, _items, _piles, _fields;
        public static Color SkinOf(uint look) => VillagerLooks.Skin(look);

        protected override void OnCreate()
        {
            _villagers = GetEntityQuery(typeof(Hearth.Village.Villager), typeof(VillagerBody));
            _items = GetEntityQuery(typeof(GroundItem));
            _piles = GetEntityQuery(typeof(Stockpile), typeof(StockpileSlot));
            _fields = GetEntityQuery(typeof(Field), typeof(FieldCell));
            RequireForUpdate<VoxelWorldConfig>();
            RequireForUpdate<VoxelWorldState>();
        }

        protected override void OnUpdate()
        {
            if (!Cubes.Ready)
            {
                Material terrain = World.GetExistingSystemManaged<SubchunkRenderSystem>()?.TerrainMaterial;
                if (terrain == null) return;
                Cubes.Init(terrain);
                VoxArt.Init(terrain);
            }
            EntityManager em = EntityManager;
            float time = (float)SystemAPI.Time.ElapsedTime;

            using (NativeArray<Entity> villagers = _villagers.ToEntityArray(Allocator.Temp))
                foreach (Entity v in villagers) VillagerModel.Draw(em, v, time, v == Selected);
            ClipProbe.Owner = "other";
            using (NativeArray<GroundItem> items = _items.ToComponentDataArray<GroundItem>(Allocator.Temp))
                foreach (GroundItem g in items) DrawCrates(new Vector3(g.Cell.x + 0.5f, g.Cell.y, g.Cell.z + 0.5f), g.Item, g.Count);
            using (NativeArray<Entity> piles = _piles.ToEntityArray(Allocator.Temp))
                foreach (Entity p in piles) DrawStockpile(em, p);
            using (NativeArray<Entity> fields = _fields.ToEntityArray(Allocator.Temp))
                foreach (Entity f in fields) DrawField(em, f, time);

            DrawBerries(em);
            using (var colonyQuery = em.CreateEntityQuery(typeof(ColonyBanner), typeof(HarvestOrder)))
            {
                if (!colonyQuery.IsEmpty)
                {
                    Entity colony = colonyQuery.GetSingletonEntity();
                    DrawBanner(em.GetComponentData<ColonyBanner>(colony).Cell, time);
                    DynamicBuffer<HarvestOrder> orders = em.GetBuffer<HarvestOrder>(colony, true);
                    for (int i = 0; i < orders.Length; i++)
                    {
                        int3 p = orders[i].Voxel;
                        Color mark = orders[i].Kind == HarvestKind.Tree ? Cozy.Terracotta : Cozy.Berry;
                        float bob = Mathf.Sin(time * 3f + p.x) * 0.08f;
                        Cubes.Draw(Matrix4x4.TRS(new Vector3(p.x + 0.5f, p.y + 1.3f + bob, p.z + 0.5f), Quaternion.identity, new Vector3(1.08f, 0.16f, 1.08f)), mark, false);
                    }
                }
            }
        }

        static readonly System.Collections.Generic.List<Vector3> s_bushes = new System.Collections.Generic.List<Vector3>();
        static float s_nextBushScan;
        static int3 s_bushCentre = new int3(int.MinValue);

        /// <summary>Little berries on the bushes near the camera (bushes are voxels; the berries are
        /// props). The bushes around the view are looked up every few seconds, not every frame.</summary>
        static void DrawBerries(EntityManager em)
        {
            Camera cam = Camera.main;
            if (cam == null) return;
            Vector3 c = cam.transform.position + cam.transform.forward * 30f;
            var centre = new int3((int)c.x, (int)c.y, (int)c.z);
            bool moved = math.cmax(math.abs(centre - s_bushCentre)) > 8;
            if (moved || UnityEngine.Time.unscaledTime >= s_nextBushScan)
            {
                s_nextBushScan = UnityEngine.Time.unscaledTime + 3f;
                s_bushCentre = centre;
                s_bushes.Clear();
                VoxelReader reader = VoxelReader.Create(em);
                TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
                // Bushes stand on the generated surface: check one voxel per column.
                for (int z = centre.z - 28; z <= centre.z + 28; z++)
                for (int x = centre.x - 28; x <= centre.x + 28; x++)
                {
                    if (!Flora.TryBush(new int2((int)math.floor(x / (float)Flora.Grid), (int)math.floor(z / (float)Flora.Grid)), ctx, out int3 bush)) continue;
                    if (bush.x != x || bush.z != z) continue;
                    if (reader.Block(bush) == BlockIds.BerryBush) s_bushes.Add(new Vector3(x + 0.5f, bush.y + 0.5f, z + 0.5f));
                }
            }
            if (VoxArt.Ready)
            {
                // Bunches of berries on the sides and top of each bush, nodding a little.
                float t = UnityEngine.Time.time;
                foreach (Vector3 p in s_bushes)
                {
                    for (int k = 0; k < 5; k++)
                    {
                        float a = k * 72f + p.x * 13f;
                        Vector3 side = k == 4 ? new Vector3(0, 0.52f, 0) : Quaternion.Euler(0, a, 0) * new Vector3(0, 0.05f + (k % 2) * 0.2f, 0.52f);
                        Quaternion face = k == 4 ? Quaternion.identity : Quaternion.Euler(0, a, 0);
                        float nod = Mathf.Sin(t * 1.3f + p.x + k) * 6f;
                        VoxArt.Draw("props/berry_cluster", Matrix4x4.TRS(p + side, face * Quaternion.Euler(nod, 0, 0), Vector3.one), null, false);
                    }
                }
                return;
            }
            Color berry = Cozy.Hex(0xB2456A);
            foreach (Vector3 p in s_bushes)
            {
                Cubes.Draw(Matrix4x4.TRS(p + new Vector3(0.52f, 0.15f, 0.1f), Quaternion.identity, Vector3.one * 0.14f), berry, false);
                Cubes.Draw(Matrix4x4.TRS(p + new Vector3(-0.2f, -0.1f, 0.52f), Quaternion.identity, Vector3.one * 0.14f), berry, false);
                Cubes.Draw(Matrix4x4.TRS(p + new Vector3(-0.52f, 0.2f, -0.25f), Quaternion.identity, Vector3.one * 0.14f), berry, false);
                Cubes.Draw(Matrix4x4.TRS(p + new Vector3(0.15f, 0.25f, -0.52f), Quaternion.identity, Vector3.one * 0.14f), berry, false);
                Cubes.Draw(Matrix4x4.TRS(p + new Vector3(0.1f, 0.52f, 0.1f), Quaternion.identity, Vector3.one * 0.14f), berry, false);
            }
        }

        static void DrawCrates(Vector3 feet, Item item, int count)
        {
            int seed = (int)(feet.x * 7 + feet.z * 13);
            if (ItemArt.Has(item))
            {
                ItemArt.DrawHeap(feet + new Vector3(0, 0.005f, 0), item, count, seed);
                return;
            }
            Color color = ItemCatalog.Color(item);
            Color lid = Color.Lerp(color, Color.black, 0.18f);
            int crates = Mathf.Clamp((count + 4) / 5, 1, 4);
            for (int i = 0; i < crates; i++)
            {
                Vector3 offset = new Vector3((i & 1) * 0.42f - 0.21f, 0f, (i >> 1) * 0.42f - 0.21f);
                if (crates == 1) offset = Vector3.zero;
                Vector3 c = feet + offset + new Vector3(0f, 0.19f, 0f);
                Cubes.Draw(Matrix4x4.TRS(c, Quaternion.Euler(0, i * 17f, 0), new Vector3(0.38f, 0.38f, 0.38f)), color);
                Cubes.Draw(Matrix4x4.TRS(c + new Vector3(0, 0.2f, 0), Quaternion.Euler(0, i * 17f, 0), new Vector3(0.4f, 0.05f, 0.4f)), lid);
            }
        }

        static void DrawStockpile(EntityManager em, Entity p)
        {
            Stockpile pile = em.GetComponentData<Stockpile>(p);
            DynamicBuffer<StockpileSlot> slots = em.GetBuffer<StockpileSlot>(p, true);
            // A low wooden border around the zone.
            Vector3 min = new Vector3(pile.Min.x, pile.Min.y, pile.Min.z);
            Vector3 size = new Vector3(pile.Size.x, 0f, pile.Size.y);
            if (VoxArt.Ready)
            {
                // A low fence around the zone, a block of fence per cell of each side.
                Mesh fence = VoxArt.Mesh("props/fence");
                for (int x = 0; x < pile.Size.x; x++)
                {
                    VoxArt.Draw(fence, Matrix4x4.TRS(min + new Vector3(x + 0.5f, 0.05f, 0.05f), Quaternion.identity, Vector3.one));
                    VoxArt.Draw(fence, Matrix4x4.TRS(min + new Vector3(x + 0.5f, 0.05f, size.z - 0.05f), Quaternion.Euler(0, 180f, 0), Vector3.one));
                }
                for (int z = 0; z < pile.Size.y; z++)
                {
                    VoxArt.Draw(fence, Matrix4x4.TRS(min + new Vector3(0.05f, 0.05f, z + 0.5f), Quaternion.Euler(0, 90f, 0), Vector3.one));
                    VoxArt.Draw(fence, Matrix4x4.TRS(min + new Vector3(size.x - 0.05f, 0.05f, z + 0.5f), Quaternion.Euler(0, -90f, 0), Vector3.one));
                }
            }
            else
            {
            Color frame = Cozy.Wood;
            Cubes.Draw(Matrix4x4.TRS(min + new Vector3(size.x * 0.5f, 0.04f, 0.05f), Quaternion.identity, new Vector3(size.x, 0.08f, 0.1f)), frame, false);
            Cubes.Draw(Matrix4x4.TRS(min + new Vector3(size.x * 0.5f, 0.04f, size.z - 0.05f), Quaternion.identity, new Vector3(size.x, 0.08f, 0.1f)), frame, false);
            Cubes.Draw(Matrix4x4.TRS(min + new Vector3(0.05f, 0.04f, size.z * 0.5f), Quaternion.identity, new Vector3(0.1f, 0.08f, size.z)), frame, false);
            Cubes.Draw(Matrix4x4.TRS(min + new Vector3(size.x - 0.05f, 0.04f, size.z * 0.5f), Quaternion.identity, new Vector3(0.1f, 0.08f, size.z)), frame, false);
            }
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i].Count <= 0) continue;
                int3 c = pile.SlotCell(i);
                DrawCrates(new Vector3(c.x + 0.5f, c.y, c.z + 0.5f), slots[i].Item, slots[i].Count);
            }
        }

        static void DrawField(EntityManager em, Entity f, float time)
        {
            Field field = em.GetComponentData<Field>(f);
            DynamicBuffer<FieldCell> cells = em.GetBuffer<FieldCell>(f, true);
            for (int i = 0; i < cells.Length; i++)
            {
                int3 g = field.Ground(i);
                Vector3 top = new Vector3(g.x + 0.5f, g.y + 1f, g.z + 0.5f);
                FieldCell c = cells[i];
                float sway = Mathf.Sin(time * 1.7f + g.x * 0.7f + g.z * 0.3f) * 3f;
                if (VoxArt.Ready)
                {
                    // Wheat in four looks as it grows, swaying in the breeze.
                    string model = c.Stage switch
                    {
                        CropStage.Untilled => "props/seed_stake",
                        CropStage.Ripe => "props/wheat_ripe",
                        _ => c.Growth < 0.3f ? "props/wheat_sprout" : c.Growth < 0.65f ? "props/wheat_young" : "props/wheat_grown",
                    };
                    float bend = c.Stage == CropStage.Untilled ? 0f : sway * (c.Stage == CropStage.Ripe ? 1.6f : 1f);
                    VoxArt.Draw(model, Matrix4x4.TRS(top + new Vector3(0, 0.05f, 0), Quaternion.Euler(bend, (g.x * 37 + g.z * 11) % 4 * 90f, bend * 0.5f), Vector3.one));
                    continue;
                }
                switch (c.Stage)
                {
                    case CropStage.Untilled:
                        Cubes.Draw(Matrix4x4.TRS(top + new Vector3(0, 0.02f, 0), Quaternion.identity, new Vector3(0.3f, 0.04f, 0.3f)), Cozy.Wood, false);
                        break;
                    case CropStage.Growing:
                    {
                        float h = 0.15f + c.Growth * 0.85f;
                        Color green = Color.Lerp(Cozy.Hex(0x9CC77E), Cozy.Hex(0x7FAE63), c.Growth);
                        for (int s = 0; s < 3; s++)
                        {
                            Vector3 o = new Vector3((s - 1) * 0.25f, h * 0.5f, ((s * 7) % 3 - 1) * 0.18f);
                            Cubes.Draw(Matrix4x4.TRS(top + o, Quaternion.Euler(sway, s * 30f, 0), new Vector3(0.1f, h, 0.1f)), green, false);
                        }
                        break;
                    }
                    case CropStage.Ripe:
                        for (int s = 0; s < 4; s++)
                        {
                            Vector3 o = new Vector3((s & 1) * 0.4f - 0.2f, 0.55f, (s >> 1) * 0.4f - 0.2f);
                            Quaternion r = Quaternion.Euler(sway, 0, 0);
                            Cubes.Draw(Matrix4x4.TRS(top + o, r, new Vector3(0.09f, 1.1f, 0.09f)), Cozy.Hex(0xC9B060), false);
                            Cubes.Draw(Matrix4x4.TRS(top + o + r * new Vector3(0, 0.6f, 0), r, new Vector3(0.16f, 0.3f, 0.16f)), Cozy.Honey, false);
                        }
                        break;
                }
            }
        }

        static void DrawBanner(int3 cell, float time)
        {
            Vector3 foot = new Vector3(cell.x + 0.5f, cell.y, cell.z + 0.5f);
            if (!VoxArt.Ready)
            {
                Cubes.Draw(Matrix4x4.TRS(foot + new Vector3(0, 2.2f, 0), Quaternion.identity, new Vector3(0.18f, 4.4f, 0.18f)), Cozy.WoodDark);
                return;
            }
            VoxArt.Draw("props/banner_pole", Matrix4x4.Translate(foot + new Vector3(0, 0.05f, 0)));
            // Three strips hinged one after the other: the wave runs down the flag.
            Matrix4x4 strip = Matrix4x4.Translate(foot + new Vector3(0.05f, 3.65f, 0f));
            for (int i = 0; i < 3; i++)
            {
                float wave = Mathf.Sin(time * 2.4f - i * 0.9f) * (8f + i * 5f) + 6f;
                strip = strip * Matrix4x4.Rotate(Quaternion.Euler(0, wave, 0));
                VoxArt.Draw("props/banner_flag_" + i, strip);
                strip = strip * Matrix4x4.Translate(new Vector3(0.5f, 0, 0));
            }
        }

    }
}
