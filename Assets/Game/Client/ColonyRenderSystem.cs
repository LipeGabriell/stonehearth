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
        public static Color SkinOf(uint look) => Skins[look % (uint)Skins.Length];
        public static Color HairOf(uint look) => Hairs[(look >> 4) % (uint)Hairs.Length];
        /// <summary>0 short, 1 long, 2 with a bun.</summary>
        public static int HairStyleOf(uint look) => (int)((look >> 8) % 3u);

        static readonly Color[] Skins = { Cozy.Hex(0xF2CDA8), Cozy.Hex(0xE3B48C), Cozy.Hex(0xC48D64), Cozy.Hex(0x9C6B48), Cozy.Hex(0x75502F) };
        static readonly Color[] Hairs = { Cozy.Hex(0x3B2A1E), Cozy.Hex(0x6B4426), Cozy.Hex(0xA8683A), Cozy.Hex(0xD9B26A), Cozy.Hex(0x8A8A8A), Cozy.Hex(0x2C2C34) };
        static readonly Color Trousers = Cozy.Hex(0x5E5446);
        static readonly Color Boots = Cozy.Hex(0x4A3826);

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
            }
            EntityManager em = EntityManager;
            float time = (float)SystemAPI.Time.ElapsedTime;

            using (NativeArray<Entity> villagers = _villagers.ToEntityArray(Allocator.Temp))
                foreach (Entity v in villagers) DrawVillager(em, v, time);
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
            Color frame = Cozy.Wood;
            Cubes.Draw(Matrix4x4.TRS(min + new Vector3(size.x * 0.5f, 0.04f, 0.05f), Quaternion.identity, new Vector3(size.x, 0.08f, 0.1f)), frame, false);
            Cubes.Draw(Matrix4x4.TRS(min + new Vector3(size.x * 0.5f, 0.04f, size.z - 0.05f), Quaternion.identity, new Vector3(size.x, 0.08f, 0.1f)), frame, false);
            Cubes.Draw(Matrix4x4.TRS(min + new Vector3(0.05f, 0.04f, size.z * 0.5f), Quaternion.identity, new Vector3(0.1f, 0.08f, size.z)), frame, false);
            Cubes.Draw(Matrix4x4.TRS(min + new Vector3(size.x - 0.05f, 0.04f, size.z * 0.5f), Quaternion.identity, new Vector3(0.1f, 0.08f, size.z)), frame, false);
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
            Cubes.Draw(Matrix4x4.TRS(foot + new Vector3(0, 2.2f, 0), Quaternion.identity, new Vector3(0.18f, 4.4f, 0.18f)), Cozy.WoodDark);
            float wave = Mathf.Sin(time * 2.2f) * 6f;
            Matrix4x4 flag = Matrix4x4.TRS(foot + new Vector3(0.1f, 3.6f, 0), Quaternion.Euler(0, wave, 0), Vector3.one);
            Cubes.Box(flag, new Vector3(0.75f, 0f, 0f), new Vector3(1.4f, 1.1f, 0.08f), Cozy.Terracotta);
            Cubes.Box(flag, new Vector3(0.75f, -0.25f, 0f), new Vector3(1.42f, 0.18f, 0.1f), Cozy.Honey);
            Cubes.Draw(Matrix4x4.TRS(foot + new Vector3(0, 4.5f, 0), Quaternion.identity, new Vector3(0.3f, 0.3f, 0.3f)), Cozy.Honey);
        }

        public static Color HatFor(Profession p, out Vector3 size, out Vector3 offset)
        {
            size = new Vector3(0.78f, 0.18f, 0.78f);
            offset = new Vector3(0, 0.42f, 0);
            switch (p)
            {
                case Profession.Farmer: size = new Vector3(1.25f, 0.1f, 1.25f); offset = new Vector3(0, 0.38f, 0); return Cozy.Hex(0xE3C77E);
                case Profession.Miner: return Cozy.Hex(0x8C8F94);
                case Profession.Woodcutter: return Cozy.Hex(0xB2483C);
                case Profession.Carpenter: return Cozy.Hex(0x8A6239);
                case Profession.Cook: size = new Vector3(0.6f, 0.45f, 0.6f); offset = new Vector3(0, 0.55f, 0); return Cozy.Hex(0xFAF6EE);
                default: return Color.clear;
            }
        }

        static void DrawVillager(EntityManager em, Entity v, float time)
        {
            Hearth.Village.Villager villager = em.GetComponentData<Hearth.Village.Villager>(v);
            VillagerBody body = em.GetComponentData<VillagerBody>(v);
            Carrying carrying = em.HasComponent<Carrying>(v) ? em.GetComponentData<Carrying>(v) : default;
            bool walking = em.HasComponent<PathState>(v) && em.GetComponentData<PathState>(v).Active;

            uint look = villager.Look;
            Color skin = Skins[look % (uint)Skins.Length];
            Color hair = Hairs[(look >> 4) % (uint)Hairs.Length];
            Color shirt = villager.IsTrader ? Cozy.Hex(0x7E5E9C) : (Color)(Color32)Professions.Shirt(villager.Profession);

            Quaternion facing = Quaternion.Euler(0, body.Heading * Mathf.Rad2Deg, 0);
            Matrix4x4 root = Matrix4x4.TRS(body.Position, facing, Vector3.one);
            if (body.Sleeping)
                root = Matrix4x4.TRS((Vector3)body.Position + new Vector3(0, 0.25f, 0), facing * Quaternion.Euler(-90f, 0, 0), Vector3.one) * Matrix4x4.Translate(new Vector3(0, -1.2f, 0));

            float swing = walking ? Mathf.Sin(body.Walk) * 28f : 0f;
            float work = body.Working ? Mathf.Sin(time * 9f) * 40f - 30f : 0f;
            float bob = walking ? Mathf.Abs(Mathf.Sin(body.Walk)) * 0.06f : 0f;
            Matrix4x4 torsoBase = root * Matrix4x4.Translate(new Vector3(0, bob, 0));

            // Legs: pivot at the hip.
            for (int side = -1; side <= 1; side += 2)
            {
                Matrix4x4 hip = torsoBase * Matrix4x4.TRS(new Vector3(side * 0.18f, 0.9f, 0), Quaternion.Euler(side * swing, 0, 0), Vector3.one);
                Cubes.Box(hip, new Vector3(0, -0.4f, 0), new Vector3(0.3f, 0.8f, 0.34f), Trousers);
                Cubes.Box(hip, new Vector3(0, -0.84f, 0.04f), new Vector3(0.32f, 0.14f, 0.42f), Boots);
            }
            // Torso and belt.
            Cubes.Box(torsoBase, new Vector3(0, 1.32f, 0), new Vector3(0.78f, 0.86f, 0.48f), shirt);
            Cubes.Box(torsoBase, new Vector3(0, 0.95f, 0), new Vector3(0.8f, 0.1f, 0.5f), Cozy.WoodDark);
            // Arms: pivot at the shoulder; carrying holds them forward.
            bool carryingSomething = carrying.Count > 0;
            for (int side = -1; side <= 1; side += 2)
            {
                float angle = carryingSomething ? -70f : body.Working && side > 0 ? work : -side * swing;
                Matrix4x4 shoulder = torsoBase * Matrix4x4.TRS(new Vector3(side * 0.51f, 1.68f, 0), Quaternion.Euler(angle, 0, 0), Vector3.one);
                Cubes.Box(shoulder, new Vector3(0, -0.36f, 0), new Vector3(0.24f, 0.74f, 0.28f), shirt);
                Cubes.Box(shoulder, new Vector3(0, -0.78f, 0), new Vector3(0.22f, 0.16f, 0.24f), skin);
            }
            // Head, hair, eyes and hat.
            Matrix4x4 head = torsoBase * Matrix4x4.Translate(new Vector3(0, 2.1f, 0));
            Color hat = HatFor(villager.Profession, out Vector3 hatSize, out Vector3 hatOffset);
            Cubes.Box(head, Vector3.zero, new Vector3(0.66f, 0.66f, 0.62f), skin);
            Cubes.Box(head, new Vector3(0, 0.3f, -0.06f), new Vector3(0.7f, 0.14f, 0.66f), hair);
            Cubes.Box(head, new Vector3(0, 0.05f, -0.3f), new Vector3(0.7f, 0.45f, 0.1f), hair);
            int style = HairStyleOf(look);
            if (style == 1)
            {
                // Long: down the back and the sides to the shoulders.
                Cubes.Box(head, new Vector3(0, -0.25f, -0.31f), new Vector3(0.72f, 0.5f, 0.12f), hair);
                Cubes.Box(head, new Vector3(-0.35f, -0.05f, -0.05f), new Vector3(0.06f, 0.55f, 0.5f), hair);
                Cubes.Box(head, new Vector3(0.35f, -0.05f, -0.05f), new Vector3(0.06f, 0.55f, 0.5f), hair);
            }
            else if (style == 2 && hat.a == 0f && !villager.IsTrader)
            {
                Cubes.Box(head, new Vector3(0, 0.45f, -0.18f), new Vector3(0.28f, 0.22f, 0.28f), hair);
            }
            Cubes.Box(head, new Vector3(-0.15f, 0.02f, 0.315f), new Vector3(0.09f, 0.12f, 0.02f), Cozy.Ink, null, false);
            Cubes.Box(head, new Vector3(0.15f, 0.02f, 0.315f), new Vector3(0.09f, 0.12f, 0.02f), Cozy.Ink, null, false);
            Cubes.Box(head, new Vector3(0, -0.16f, 0.315f), new Vector3(0.16f, 0.04f, 0.02f), Cozy.Hex(0xB86E5E), null, false);
            if (villager.IsTrader)
            {
                Cubes.Box(head, new Vector3(0, 0.42f, 0), new Vector3(0.8f, 0.16f, 0.8f), Cozy.Hex(0x5C4474));
                Cubes.Box(torsoBase, new Vector3(0, 1.35f, -0.42f), new Vector3(0.7f, 0.8f, 0.4f), Cozy.Hex(0x9B7449));
            }
            else if (hat.a > 0f)
            {
                Cubes.Box(head, hatOffset, hatSize, hat);
            }
            if (carryingSomething)
            {
                Color c = ItemCatalog.Color(carrying.Item);
                Cubes.Box(torsoBase, new Vector3(0, 1.25f, 0.55f), new Vector3(0.5f, 0.42f, 0.42f), c);
            }
            if (v == Selected)
            {
                Vector3 p = (Vector3)body.Position + new Vector3(0, 0.03f, 0);
                float pulse = 1.1f + Mathf.Sin(time * 4f) * 0.06f;
                Cubes.Draw(Matrix4x4.TRS(p, Quaternion.Euler(0, time * 40f, 0), new Vector3(pulse, 0.03f, pulse)), Cozy.Honey, false);
            }
        }
    }
}
