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
        /// <summary>The lit material and the unit cube, for drawing many cubes at once (CubeFx).</summary>
        public static Material Material => s_material;
        public static Mesh Mesh => s_cube;

        public static void Init(Material terrain)
        {
            if (s_material != null || terrain == null) return;
            s_material = new Material(terrain) { name = "Props (runtime)", hideFlags = HideFlags.DontSave };
            s_material.SetTexture("_BaseMap", Texture2D.whiteTexture);
            s_material.SetTexture(NightPalette.MapId, null); // a noite do terreno é só dele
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

        /// <summary>A cube in a flat colour that neither casts nor takes shadows (outlines and marks,
        /// meant to read the same anywhere).</summary>
        public static void DrawFlat(Matrix4x4 matrix, Color color)
        {
            if (s_material == null) return;
            if (ViewSlice.HidesThingAt(matrix.m13)) return;
            s_props.SetColor(BaseColor, color);
            var rp = new RenderParams(s_material)
            {
                matProps = s_props,
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false,
            };
            Graphics.RenderMesh(rp, s_cube, 0, matrix);
            DrawCounts.Cubes++;
        }

        /// <summary>Many flat cubes of one colour in instanced batches (the dashed marks).</summary>
        public static void DrawFlatMany(System.Collections.Generic.List<Matrix4x4> matrices, Color color)
        {
            if (s_material == null || matrices.Count == 0) return;
            s_props.SetColor(BaseColor, color);
            var rp = new RenderParams(s_material)
            {
                matProps = s_props,
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false,
            };
            const int Batch = 1023;
            for (int start = 0; start < matrices.Count; start += Batch)
            {
                int count = Mathf.Min(Batch, matrices.Count - start);
                Graphics.RenderMeshInstanced(rp, s_cube, 0, matrices, count, start);
                DrawCounts.Cubes += count;
            }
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
            DrawCounts.Cubes++;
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
            _crops = new SwaySet(plants: false);
            _furrows = new SwaySet(plants: true);
        }

        protected override void OnDestroy()
        {
            _crops.Dispose();
            _furrows.Dispose();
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
            FoundationArrival entrance = GameBootstrap.Instance != null ? GameBootstrap.Instance.Arrival : null;

            using (NativeArray<Entity> villagers = _villagers.ToEntityArray(Allocator.Temp))
                foreach (Entity v in villagers)
                    // Away on a journey, or carried off by the orcs (in the captor's sack): not here.
                    // On the road (BASE-2): drawn on it only where the camera draws the ground.
                    if (!em.HasComponent<Captive>(v)
                        && Travel.Drawn(em, v, em.GetComponentData<VillagerBody>(v).Position))
                    {
                        Highlight.Capturing = v == ToolController.HoverVillager;
                        // H4-5: o Druida em forma de bicho desenha o bicho (e a transformação).
                        if (entrance != null && entrance.TryPose(v, out var pose))
                            VillagerModel.Draw(em, v, time + entrance.Age, false, pose);
                        else if (!BeastArt.Draw(em, v, time)) VillagerModel.Draw(em, v, time, v == Selected);
                        Highlight.Capturing = false;
                    }
            ClipProbe.Owner = "other";
            DrawGoods(em, time, entrance);
            DrawFields(em);
            DrawPens(em, time);
            DrawLookouts(em, time);
            DrawRaiders(em);
            OrcSigns.Draw(em, time);
            DenArt.Draw(em);
            DrawEngineMarks(em);

            using (var colonyQuery = Lookup.Of<ColonyBanner, HarvestOrder>(em))
            {
                if (!colonyQuery.IsEmpty)
                {
                    Entity colony = colonyQuery.GetSingletonEntity();
                    DrawVillageBanner(em, colony, time);
                    // (What is marked to be felled or picked carries a balloon: GameUI.TaskMarks.)
                }
            }
            ZoneMarks.Draw(em);
            DrawMarks(em);
            CubeFx.Flush();
        }

        static readonly System.Collections.Generic.HashSet<int3> s_marked = new System.Collections.Generic.HashSet<int3>();
        static readonly System.Collections.Generic.List<Matrix4x4> s_dashes = new System.Collections.Generic.List<Matrix4x4>();
        static readonly Color MarkColor = new Color(1f, 1f, 1f, 1f);
        /// <summary>Most marked blocks outlined at once (a huge dig shows its first ones).</summary>
        const int MostMarked = 4000;

        /// <summary>
        /// What is marked to be dug out, and the bushes marked to be picked, outlined in white
        /// dashes as in Stonehearth: only the outer edges of the marked blocks taken together (an
        /// edge where the blocks round it are not all marked, nor all unmarked across a flat face).
        /// </summary>
        static (int, uint, uint, int) s_dashesOf;

        static void DrawMarks(EntityManager em)
        {
            s_marked.Clear();
            using (var q = Lookup.Of<ConstructionSite, BuildTask>(em))
            using (NativeArray<Entity> sites = q.ToEntityArray(Allocator.Temp))
                foreach (Entity site in sites)
                {
                    if (!em.GetComponentData<ConstructionSite>(site).Mining) continue;
                    foreach (BuildTask t in em.GetBuffer<BuildTask>(site, true))
                        if (!t.Done && s_marked.Count < MostMarked) s_marked.Add(t.Voxel);
                }
            Entity colony = Colony.Ensure(em);
            if (em.HasBuffer<HarvestOrder>(colony))
                foreach (HarvestOrder o in em.GetBuffer<HarvestOrder>(colony))
                    if (o.Kind == HarvestKind.Bush && s_marked.Count < MostMarked) s_marked.Add(o.Voxel);
            if (s_marked.Count == 0) return;

            // O contorno só muda quando um bloco sai ou entra, ou com o corte de camada.
            uint mix = 0, sum = 0;
            foreach (int3 v in s_marked) { uint h = math.hash(v); mix ^= h; sum += h * 2654435761u; }
            var now = (s_marked.Count, mix, sum, ViewSlice.Level);
            if (now.Equals(s_dashesOf)) { Cubes.DrawFlatMany(s_dashes, MarkColor); return; }
            s_dashesOf = now;

            s_dashes.Clear();
            const float thick = 0.07f, dash = 0.3f;
            foreach (int3 v in s_marked)
            {
                if (ViewSlice.HidesThingAt(v.y)) continue;
                for (int axis = 0; axis < 3; axis++)
                {
                    int3 along = axis == 0 ? new int3(1, 0, 0) : axis == 1 ? new int3(0, 1, 0) : new int3(0, 0, 1);
                    int3 e1 = axis == 0 ? new int3(0, 1, 0) : new int3(1, 0, 0);
                    int3 e2 = axis == 2 ? new int3(0, 1, 0) : new int3(0, 0, 1);
                    for (int o1 = 0; o1 <= 1; o1++)
                    for (int o2 = 0; o2 <= 1; o2++)
                    {
                        // The four blocks round this edge; drawn once, by the first marked one of them.
                        int3 c00 = v + (o1 - 1) * e1 + (o2 - 1) * e2;
                        int3 c10 = c00 + e1, c01 = c00 + e2, c11 = c00 + e1 + e2;
                        bool b00 = s_marked.Contains(c00), b10 = s_marked.Contains(c10), b01 = s_marked.Contains(c01), b11 = s_marked.Contains(c11);
                        int count = (b00 ? 1 : 0) + (b10 ? 1 : 0) + (b01 ? 1 : 0) + (b11 ? 1 : 0);
                        bool crease = count == 1 || count == 3 || (count == 2 && b00 == b11);
                        if (!crease) continue;
                        int3 owner = b00 ? c00 : b10 ? c10 : b01 ? c01 : c11;
                        if (!owner.Equals(v)) continue;
                        float3 corner = (float3)(v + o1 * e1 + o2 * e2);
                        Vector3 size = (Vector3)(float3)(along) * dash + (Vector3)(float3)(e1 + e2) * thick;
                        for (int d = 0; d < 2; d++)
                        {
                            float3 centre = corner + (float3)along * (0.25f + 0.5f * d);
                            s_dashes.Add(Matrix4x4.TRS((Vector3)centre, Quaternion.identity, size));
                        }
                    }
                }
            }
            Cubes.DrawFlatMany(s_dashes, MarkColor);
        }

        /// <summary>Lookout posts: a little pennant on a pole at the corner of the post's cell.</summary>
        static void DrawLookouts(EntityManager em, float time)
        {
            Entity colony = Colony.Ensure(em);
            if (!em.HasBuffer<LookoutPost>(colony)) return;
            foreach (LookoutPost p in em.GetBuffer<LookoutPost>(colony))
            {
                var corner = new Vector3(p.Cell.x + 0.85f, p.Cell.y, p.Cell.z + 0.85f);
                Cubes.Draw(Matrix4x4.TRS(corner + new Vector3(0f, 0.6f, 0f), Quaternion.identity, new Vector3(0.08f, 1.2f, 0.08f)), Cozy.WoodDark, false);
                float wave = Mathf.Sin(time * 3f + p.Cell.x) * 0.04f;
                Cubes.Draw(Matrix4x4.TRS(corner + new Vector3(-0.2f, 1.05f + wave, 0f), Quaternion.identity, new Vector3(0.36f, 0.22f, 0.04f)), Cozy.Terracotta, false);
            }
        }

        /// <summary>A heap of something with no model of its own: crates in its colour.</summary>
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

        /// <summary>What lies on the ground and in the stockpiles: each heap is made again only when it changes.</summary>
        readonly Stills _goods = new Stills();
        ulong _goodsStamp;
        /// <summary>Heaps of things with no model of their own (cubes), rare things lying about, and how full each pile is.</summary>
        readonly System.Collections.Generic.List<(Vector3 Feet, Item Item, int Count)> _crates = new System.Collections.Generic.List<(Vector3, Item, int)>();
        readonly System.Collections.Generic.List<(Vector3 Feet, int Seed)> _rare = new System.Collections.Generic.List<(Vector3, int)>();
        readonly System.Collections.Generic.List<(Matrix4x4 Matrix, Color Color)> _strips = new System.Collections.Generic.List<(Matrix4x4, Color)>();

        void DrawGoods(EntityManager em, float time, FoundationArrival entrance)
        {
            using NativeArray<Entity> items = _items.ToEntityArray(Allocator.Temp);
            using NativeArray<GroundItem> heaps = _items.ToComponentDataArray<GroundItem>(Allocator.Temp);
            using NativeArray<Entity> piles = _piles.ToEntityArray(Allocator.Temp);
            ulong stamp = DrawStamps.Mix(11UL, ViewSlice.Level);
            // The village arriving: what the cart still carries is not in the pile yet.
            if (entrance != null) stamp = DrawStamps.Mix(stamp, UnityEngine.Time.frameCount);
            DrawStamps.Goods(items, heaps, ref stamp);
            foreach (Entity p in piles)
            {
                Stockpile pile = em.GetComponentData<Stockpile>(p);
                stamp = DrawStamps.Mix(DrawStamps.Mix(DrawStamps.Mix(stamp, p), pile.Min), pile.Container);
                stamp = DrawStamps.Mix(DrawStamps.Mix(stamp, pile.Size.x), pile.Size.y);
                NativeArray<StockpileSlot> slots = em.GetBuffer<StockpileSlot>(p, true).AsNativeArray();
                DrawStamps.Slots(slots, ref stamp);
            }
            if (stamp != _goodsStamp)
            {
                _goodsStamp = stamp;
                _goods.Begin();
                _crates.Clear();
                _rare.Clear();
                _strips.Clear();
                for (int i = 0; i < items.Length; i++)
                {
                    GroundItem g = heaps[i];
                    var feet = new Vector3(g.Cell.x + 0.5f, g.Cell.y, g.Cell.z + 0.5f);
                    AddHeap(DrawStamps.Key(items[i]), feet, g.Item, g.Count);
                    if (CubeFx.IsRare(g.Item)) _rare.Add((feet, g.Cell.x * 73 + g.Cell.z * 19 + g.Cell.y));
                }
                foreach (Entity p in piles) AddStockpile(em, p, entrance);
                _goods.End();
            }
            _goods.Show();
            if (ToolController.HoverItem != Entity.Null) _goods.Highlight(DrawStamps.Key(ToolController.HoverItem));
            foreach ((Vector3 feet, Item item, int count) in _crates) DrawCrates(feet, item, count);
            // Something rare lying about shines: gold and orange squares rising round it.
            foreach ((Vector3 feet, int seed) in _rare) CubeFx.Aura(feet, time, seed);
            foreach ((Matrix4x4 matrix, Color color) in _strips) Cubes.Draw(matrix, color, false);
        }

        void AddHeap(long key, Vector3 feet, Item item, int count)
        {
            if (!ItemArt.Has(item)) { _crates.Add((feet, item, count)); return; }
            ulong stamp = DrawStamps.Mix(DrawStamps.Mix(DrawStamps.Mix(3UL, (int)item), count), ViewSlice.Level);
            if (_goods.Same(key, DrawStamps.Mix(stamp, new int3((int)feet.x, (int)feet.y, (int)feet.z)))) return;
            ItemArt.DrawHeap(feet + new Vector3(0, 0.005f, 0), item, count, (int)(feet.x * 7 + feet.z * 13));
            _goods.Done();
        }

        void AddStockpile(EntityManager em, Entity p, FoundationArrival entrance)
        {
            Stockpile pile = em.GetComponentData<Stockpile>(p);
            if (pile.Container != Entity.Null) return; // a chest or crate: its own model shows it
            DynamicBuffer<StockpileSlot> slots = em.GetBuffer<StockpileSlot>(p, true);
            // (The zone itself is marked on the ground in blue: ZoneMarks.)
            Vector3 min = new Vector3(pile.Min.x, pile.Min.y, pile.Min.z);
            Vector3 size = new Vector3(pile.Size.x, 0f, pile.Size.y);
            int used = 0;
            bool whole = true;
            for (int i = 0; i < slots.Length; i++)
            {
                whole &= !slots[i].Outside;
                if (slots[i].Count <= 0 || entrance?.SuppressStack(p, i) == true) continue;
                used += slots[i].Count;
                int3 c = pile.SlotCell(i);
                AddHeap(SlotKey(p, i), new Vector3(c.x + 0.5f, c.y, c.z + 0.5f), slots[i].Item, slots[i].Count);
            }
            // How full it is: a thin strip along the front edge, green to honey to terracotta.
            float fill = slots.Length > 0 ? used / (float)(slots.Length * pile.PerSlot) : 0f;
            if (fill > 0f && whole)
            {
                Color strip = fill < 0.7f ? Cozy.Sage : fill < 0.95f ? Cozy.Honey : Cozy.Terracotta;
                float length = size.x * fill;
                _strips.Add((Matrix4x4.TRS(min + new Vector3(length * 0.5f, 0.02f, -0.12f), Quaternion.identity, new Vector3(length, 0.04f, 0.12f)), strip));
            }
        }

        /// <summary>A slot of a pile among the heaps: below zero, where no lying thing's key is.</summary>
        static long SlotKey(Entity pile, int slot) => -1L - ((long)pile.Index << 24 | (uint)slot);

        /// <summary>Where each catapult is set to drop its stones: a ring of flat tiles on the ground.</summary>
        static void DrawEngineMarks(EntityManager em)
        {
            using var q = Lookup.Of<EngineCrew, Hearth.Voxels.Mechanics.MechanicalPart>(em);
            if (q.IsEmpty) return;
            using var crews = q.ToComponentDataArray<EngineCrew>(Allocator.Temp);
            using var engines = q.ToComponentDataArray<Hearth.Voxels.Mechanics.MechanicalPart>(Allocator.Temp);
            double now = 0;
            using (var tq = Lookup.Of<WorldTime>(em)) if (!tq.IsEmpty) now = tq.GetSingleton<WorldTime>().Seconds;
            int r = Mathf.CeilToInt(SiegeEngines.AimRadius);
            for (int k = 0; k < crews.Length; k++)
            {
                EngineCrew crew = crews[k];
                if (crew.HasShot) DrawShot(crew, engines[k].Kind == Hearth.Voxels.Mechanics.PartKind.Catapult, now);
                if (!crew.HasAim || ViewSlice.HidesThingAt(crew.Aim.y)) continue;
                for (int dz = -r; dz <= r; dz++)
                for (int dx = -r; dx <= r; dx++)
                {
                    float d = Mathf.Sqrt(dx * dx + dz * dz);
                    if (d > SiegeEngines.AimRadius || d < SiegeEngines.AimRadius - 1f) continue;
                    Cubes.Draw(Matrix4x4.TRS((Vector3)(Unity.Mathematics.float3)(crew.Aim + new Unity.Mathematics.int3(dx, 0, dz)) + new Vector3(0.5f, 0.04f, 0.5f),
                        Quaternion.identity, new Vector3(0.6f, 0.06f, 0.6f)), Cozy.Telha, false);
                }
            }
        }

        /// <summary>An engine's last shot in the air: the ballista's bolt straight to its mark, the
        /// catapult's stone thrown over in an arc, tumbling.</summary>
        static void DrawShot(in EngineCrew crew, bool stone, double now)
        {
            Vector3 from = crew.ShotFrom, to = crew.ShotTo;
            float length = Vector3.Distance(from, to);
            float flight = (float)(crew.LandsAt - crew.ShotAt);
            float t = flight <= 0f ? 2f : (float)(now - crew.ShotAt) / flight;
            if (t < 0f || t > 1f || !VoxArt.Ready) return;
            Vector3 at = Vector3.Lerp(from, to, t);
            if (ViewSlice.HidesThingAt(Mathf.FloorToInt(at.y))) return;
            if (stone)
            {
                at.y += 4f * t * (1f - t) * (2f + length * 0.25f);
                VoxArt.Draw("furniture/catapult_stone", Matrix4x4.TRS(at, Quaternion.AngleAxis(t * 540f, Vector3.Cross(Vector3.up, to - from).normalized), Vector3.one));
            }
            else if (length > 0.01f)
                VoxArt.Draw("furniture/ballista_bolt", Matrix4x4.TRS(at, Quaternion.LookRotation(to - from), Vector3.one));
        }

        /// <summary>The orc raiders: walking with a bob, the chief bigger, down in a trap lying on their side.</summary>
        static void DrawRaiders(EntityManager em)
        {
            if (!VoxArt.Ready) return;
            using var q = Lookup.Of<Raider>(em);
            if (q.IsEmpty) return;
            ClanArt.Refresh(em);
            double now = 0;
            using (var tq = Lookup.Of<WorldTime>(em)) if (!tq.IsEmpty) now = tq.GetSingleton<WorldTime>().Seconds;
            using var raiders = q.ToComponentDataArray<Raider>(Allocator.Temp);
            using var orcs = q.ToEntityArray(Allocator.Temp);
            for (int i = 0; i < raiders.Length; i++)
            {
                Raider r = raiders[i];
                if (ViewSlice.HidesThingAt(r.Position.y) || !Sight.Sees(em, r.Position) || !Travel.Drawn(em, orcs[i], r.Position)) continue;
                DrawOrc(r, now, em.HasComponent<NeighbourSoldier>(orcs[i]) ? ClanId.None : ClanArt.Of(em, orcs[i], r.CampId), orcs[i]);
            }
        }

        public static void DrawOrc(in Raider r, double now, ClanId clan = ClanId.None, Entity who = default)
        {
            bool down = now < r.StunnedUntil;
            bool laden = r.Carrying != Entity.Null || r.LootCount > 0;
            bool taking = r.CaptureSeconds > 0f;
            bool reaching = !r.Moving && (r.Prey != Entity.Null || r.WorkTimer > 0f);
            float t = (float)now;
            float stride = r.Moving && !down ? Mathf.Sin(r.Stride) : 0f;
            float breath = down ? 0f : Mathf.Sin(t * 2.6f + r.Home.x) * 0.018f;
            float swing = !down && now < r.StrikeUntil ? Mathf.Pow(0.5f + 0.5f * Mathf.Sin(t * 11f), 2) : 0f;
            float lean = down ? 84f : reaching ? 22f : laden ? 12f : taking ? -6f : 0f; // no soco, reto: encostado, a cabeça não entra na de quem ele bate
            float scale = r.Kind == RaiderKind.Chief ? 1.25f : 1f;
            var root = Matrix4x4.TRS((Vector3)r.Position, Quaternion.Euler(0, r.Heading * Mathf.Rad2Deg, 0), Vector3.one * scale);
            if (who != Entity.Null) root = MagicRenderSystem.React(who, root); // EXTRA-13: o tombo da bola de fogo
            float lift = down ? 0.76f : 0.05f + breath + 0.065f * Mathf.Abs(stride);
            var torso = root * Matrix4x4.TRS(new Vector3(0, lift, 0), Quaternion.Euler(lean, 0, stride * 3f), Vector3.one);
            string model = r.Kind != RaiderKind.Captor ? "animals/orc" : r.Carrying != Entity.Null ? "animals/orc_captor_full" : "animals/orc_captor";
            VoxArt.Draw(model, torso, ClanArt.Tunic(clan));
            // What it took (a pile, a patrol's catch) over its head: a placeholder until there is art.
            if (r.LootCount > 0 && r.Carrying == Entity.Null) Cubes.Box(torso, new Vector3(0f, 2.95f, 0f), new Vector3(0.6f, 0.45f, 0.6f), ItemCatalog.Color(r.Loot));
            for (int side = -1; side <= 1; side += 2)
            {
                float foot = stride * side;
                float rise = r.Moving && !down ? Mathf.Max(0, side * Mathf.Cos(r.Stride)) : 0f;
                var boot = new Vector3(side * 0.3f, 0.15f + rise * 0.16f, foot * 0.32f);
                VoxArt.Draw(side > 0 ? "villager/boot" : "villager/boot_left", down
                    ? torso * Matrix4x4.Translate(boot)
                    : root * Matrix4x4.TRS(boot, Quaternion.Euler(-foot * 9f, 0, 0), Vector3.one));
                float punch = side > 0 ? swing : 0f;
                float raise = down ? 0 : taking ? 0.66f + 0.12f * Mathf.Sin(t * 5f) : laden ? 0.38f : 0.31f * punch;
                float reach = down ? 0 : taking || reaching ? 0.58f : laden ? 0.28f : 0.35f * punch - foot * 0.32f;
                var hand = new Vector3(side * 0.9f, 0.8f + raise + 0.08f * Mathf.Abs(foot), 0.1f + reach);
                VoxArt.Draw(side < 0 ? "animals/orc_hand_left" : "animals/orc_hand", torso * Matrix4x4.TRS(hand, Quaternion.Euler(-raise * 48, 0, 0), Vector3.one));
            }
        }

        /// <summary>EXTRA-7: os animais encomendados que vêm com a caravana, ao lado do mercador (até a vila são só a
        /// encomenda, sem corpo próprio).</summary>
        static void DrawCaravanHerds(EntityManager em, float time)
        {
            using var q = Lookup.Of<NeighbourCaravan, TravelMember>(em);
            if (q.IsEmpty) return;
            using var groups = q.ToEntityArray(Allocator.Temp);
            foreach (Entity g in groups)
            {
                Entity town = em.GetComponentData<NeighbourCaravan>(g).Town;
                DynamicBuffer<TravelMember> members = em.GetBuffer<TravelMember>(g, true);
                if (!em.Exists(town) || !em.HasBuffer<AnimalOrder>(town) || members.Length == 0 || !em.Exists(members[0].Member) || !em.HasComponent<VillagerBody>(members[0].Member)) continue;
                VillagerBody lead = em.GetComponentData<VillagerBody>(members[0].Member);
                if (ViewSlice.HidesThingAt(lead.Position.y)) continue;
                int i = 0;
                foreach (AnimalOrder o in em.GetBuffer<AnimalOrder>(town, true))
                {
                    if (!o.Aboard) continue;
                    AnimalSpecies s = AnimalSheets.Of(o.Kind);
                    float bob = s.Caged || lead.Sleeping ? 0f : Mathf.Abs(Mathf.Sin(time * 8f + i)) * 0.05f;
                    Vector3 at = (Vector3)lead.Position + (s.Caged ? new Vector3(0.25f * (i % 4) - 0.4f, 2.2f, 0f) : new Vector3(i % 2 == 0 ? -1.2f : 1.2f, bob, 0f));
                    VoxArt.Draw(s.Model, Matrix4x4.TRS(at, Quaternion.Euler(0f, lead.Heading * Mathf.Rad2Deg, 0f), Vector3.one * s.Scale));
                    i++;
                }
            }
        }

        /// <summary>Pens: their animals pecking and grazing inside the fence.</summary>
        static void DrawPens(EntityManager em, float time)
        {
            if (!VoxArt.Ready) return;
            DrawCaravanHerds(em, time);
            // (The fence round a pen is the player's own: fence pieces, a gate.)
            using var aq = Lookup.Of<Animal>(em);
            if (aq.IsEmpty) return;
            using var animalEntities = aq.ToEntityArray(Allocator.Temp);
            foreach (Entity ae in animalEntities)
            {
                Animal a = em.GetComponentData<Animal>(ae);
                if (ViewSlice.HidesThingAt(a.Position.y)) continue;
                bool moving = math.distancesq(a.Position.xz, a.Target.xz) > 0.0025f;
                float bob = moving ? Mathf.Abs(Mathf.Sin(time * 8f + a.Position.x)) * 0.05f : 0f;
                // Pecking (hens) or grazing (sheep) now and then while standing.
                float peck = !moving && Mathf.Sin(time * 2f + a.Position.z * 3f) > 0.6f ? 25f : 0f;
                var at = new Vector3(a.Position.x, a.Position.y + bob, a.Position.z);
                Quaternion turn = Quaternion.Euler(peck, a.Heading * Mathf.Rad2Deg, 0f);
                // Stand-ins until the herd's own models (EXTRA-1, see PENDENCIAS): cattle are a big
                // sheep, the young a small one of their kind.
                AnimalSpecies species = AnimalSheets.Of(a.Kind);
                float scale = species.Scale * (a.Adult ? 1f : 0.6f);
                Highlight.Capturing = ae == ToolController.HoverAnimal;
                VoxArt.Draw(species.Model, Matrix4x4.TRS(at, turn, Vector3.one * scale));
                Highlight.Capturing = false;
            }
        }

        /// <summary>Each crop's four model names (sprout, young, grown, ripe), made once.</summary>
        static readonly string[][] CropLooks = MakeCropLooks();

        static string[][] MakeCropLooks()
        {
            var looks = new string[Crops.Count][];
            for (int c = 0; c < Crops.Count; c++)
            {
                string name = "props/" + Crops.Model((Crop)c);
                looks[c] = new[] { name + "_sprout", name + "_young", name + "_grown", name + "_ripe" };
            }
            return looks;
        }

        /// <summary>The middle of a cell's model, half a voxel off its origin.</summary>
        static readonly Vector3 CellMiddle = new Vector3(-0.05f, 0f, -0.05f);
        /// <summary>O monte de uma célula lavrada, seco, normal e regado (lote 7, terra A).</summary>
        static readonly string[] FurrowModels = { "props/furrow_dry", "props/furrow", "props/furrow_wet" };
        /// <summary>The crops, waving with the wind, and the mound each tilled cell is heaped into.</summary>
        SwaySet _crops, _furrows;

        void DrawFields(EntityManager em)
        {
            _crops.Begin();
            _furrows.Begin();
            using (NativeArray<Entity> fields = _fields.ToEntityArray(Allocator.Temp))
                foreach (Entity f in fields) DrawField(em, f);
            _crops.Show();
            _furrows.Show();
        }

        void DrawField(EntityManager em, Entity f)
        {
            Field field = em.GetComponentData<Field>(f);
            NativeArray<FieldCell> cells = em.GetBuffer<FieldCell>(f, true).AsNativeArray();
            var looks = new NativeArray<byte>(cells.Length, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            ulong stamp = DrawStamps.Mix(DrawStamps.Mix(DrawStamps.Mix(DrawStamps.Mix(5UL, field.Min), field.Size.x), (int)field.Crop), ViewSlice.Level);
            // EXTRA-13: na magia de fazer crescer, a planta sobe da terra quando o fio de folhas chega.
            bool growing = MagicRenderSystem.AnyCrop;
            if (growing) stamp = DrawStamps.Mix(stamp, UnityEngine.Time.frameCount);
            DrawStamps.Crops(cells, ref looks, ref stamp);
            bool changed = _crops.Changed(DrawStamps.Key(f), stamp, out SwaySet.Patch crops);
            if (!(_furrows.Changed(DrawStamps.Key(f), stamp, out SwaySet.Patch furrows) | changed)) return;
            string[] models = CropLooks[(int)field.Crop];
            for (int i = 0; i < cells.Length; i++)
            {
                if (looks[i] == 255) continue;
                int3 g = field.Ground(i);
                var foot = new float3(g.x + 0.5f, g.y + 1.05f, g.z + 0.5f);
                int plant = looks[i] & 7, earth = looks[i] >> 3;
                // Tilled: the earth heaped into a mound along the row (the furrow between this row and the
                // next), the crop standing on it; not sown yet, the mound alone. Seca quando pede água,
                // escura por um dia depois de regada (como a aba da lavoura conta): terra A do lote 7.
                if (earth > 0) furrows.Add(VoxArt.Mesh(FurrowModels[earth - 1]) ?? VoxArt.Mesh("props/furrow"), new Swaying { Base = float4x4.identity, Foot = foot, Place = foot });
                if (plant == 1 || ViewSlice.HidesThingAt(foot.y)) continue;
                // The plant stands on the mound (its height is in the model: lote 7), turned half a
                // turn of its own about the cell's middle (the models' middle is half a voxel off
                // their origin) or not: the mound runs along x, so the plants stay on its crest.
                Matrix4x4 turned = Matrix4x4.Translate(CellMiddle) * Matrix4x4.Rotate(Quaternion.Euler(0f, (g.x * 37 + g.z * 11) % 2 * 180f, 0f)) * Matrix4x4.Translate(-CellMiddle);
                if (growing) turned = Matrix4x4.Scale(new Vector3(1f, 0.18f + 0.82f * MagicRenderSystem.Crop(g + new int3(0, 1, 0)), 1f)) * turned;
                // Waving with the gusts like the grass round it: a ripe crop, heavy, a little
                // more than a green one; even the tallest leans no further than its fence.
                crops.Add(VoxArt.Mesh(plant == 0 ? "props/seed_stake" : models[plant - 2]),
                    new Swaying { Base = turned, Foot = foot, Place = foot, Bend = plant == 0 ? 0f : plant == 5 ? 0.8f : 0.6f });
            }
        }

        /// <summary>
        /// The village's banner where it is (H1-4, PROVISIONAL art: the banner of today, tilted): in its
        /// place; out of it, the bare pole there, and the banner lying on the ground, staked by the
        /// orc camp's totem, or carried slanting over the shoulder of the chief or of a villager.
        /// </summary>
        static void DrawVillageBanner(EntityManager em, Entity colony, float time)
        {
            int3 home = em.GetComponentData<ColonyBanner>(colony).Cell;
            BannerState s = em.HasComponent<BannerState>(colony) ? em.GetComponentData<BannerState>(colony) : default;
            if (s.Place == BannerPlace.Home) { DrawBanner(home, time); return; }
            DrawBanner(home, time, bare: true);
            switch (s.Place)
            {
                case BannerPlace.Ground: DrawBanner(s.Cell, time, fallen: true); break;
                case BannerPlace.Camp: DrawBanner(s.Cell, time); break;
                case BannerPlace.Chief:
                {
                    Entity chief = Banners.Chief(em);
                    if (chief == Entity.Null || em.HasComponent<Travelling>(chief)) break;
                    Raider r = em.GetComponentData<Raider>(chief);
                    if (ViewSlice.HidesThingAt(r.Position.y) || !Sight.Sees(em, r.Position)) break;
                    DrawCarried(r.Position, r.Heading, 1.25f);
                    break;
                }
                case BannerPlace.Villager:
                    if (s.Carrier == Entity.Null || !em.Exists(s.Carrier) || !em.HasComponent<VillagerBody>(s.Carrier) || em.HasComponent<Travelling>(s.Carrier)) break;
                    VillagerBody b = em.GetComponentData<VillagerBody>(s.Carrier);
                    if (ViewSlice.HidesThingAt(b.Position.y)) break;
                    DrawCarried(b.Position, b.Heading, 1f);
                    break;
            }
        }

        /// <summary>The banner over a carrier's shoulder: the pole slanting back, shorter, the flag on it.</summary>
        static void DrawCarried(float3 at, float heading, float size)
        {
            Vector3 foot = new Vector3(at.x, at.y, at.z);
            Matrix4x4 root = Matrix4x4.Translate(foot + new Vector3(0f, 0.9f * size, 0f)) * Matrix4x4.Rotate(Quaternion.Euler(-35f, heading * Mathf.Rad2Deg, 0f))
                * Matrix4x4.Scale(Vector3.one * 0.7f) * Matrix4x4.Translate(-foot);
            DrawBannerModel(foot, root, ghost: false, flag: true);
        }

        /// <summary>The colony's banner; as a see-through ghost while the player is still choosing its spot.
        /// Scaled down and lying on the ground: an outpost's marker standing or fallen (H2-1, PROVISIONAL art).
        /// Bare: the pole without its flag (the banner taken away, H1-4).</summary>
        public static void DrawBanner(int3 cell, float time, bool ghost = false, float scale = 1f, bool fallen = false, bool bare = false)
        {
            Vector3 foot = new Vector3(cell.x + 0.5f, cell.y, cell.z + 0.5f);
            // Everything is drawn about the foot: scaled, and tipped over onto its side when fallen.
            Matrix4x4 root = Matrix4x4.Translate(foot) * Matrix4x4.Rotate(Quaternion.Euler(0f, 0f, fallen ? 90f : 0f))
                * Matrix4x4.Translate(new Vector3(0f, fallen ? 0.15f : 0f, 0f)) * Matrix4x4.Scale(Vector3.one * scale) * Matrix4x4.Translate(-foot);
            DrawBannerModel(foot, root, ghost, flag: !fallen && !bare);
        }

        internal const float PlantImpactAt = 1.16f;

        internal static void DrawPlantingBanner(int3 cell, float age)
        {
            Vector3 foot = VillagerBody.Centre(cell);
            float rise = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.22f, .82f, age));
            float drop = Mathf.InverseLerp(.82f, PlantImpactAt, age);
            float lift = 1.85f * (rise - drop * drop);
            float after = age - PlantImpactAt;
            float bend = after < 0f ? -7f * (rise - drop)
                : 5f * Mathf.Sin(after * 23f) * Mathf.Exp(-after * 7f);
            Matrix4x4 root = Matrix4x4.Translate(foot + Vector3.up * lift)
                * Matrix4x4.Rotate(Quaternion.Euler(0, 0, bend)) * Matrix4x4.Translate(-foot);
            float rolled = Mathf.Clamp01(rise - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(PlantImpactAt, 1.65f, age)));
            DrawBannerModel(foot, root, ghost: false, flag: true, rolled: rolled);

            if (after < 0f || after > .52f || GameSettings.Particles <= 0) return;
            for (int i = 0; i < 16; i++)
            {
                float angle = i * 2.399963f;
                float speed = 1.4f + i % 5 * .46f;
                Vector3 grain = new Vector3(Mathf.Cos(angle) * speed * after,
                    (2f + i % 4 * .65f) * after - 5f * after * after,
                    Mathf.Sin(angle) * speed * after);
                if (grain.y < 0f) continue;
                Cubes.Draw(Matrix4x4.TRS(foot + grain, Quaternion.Euler(i * 13f, age * 250f, 0),
                    Vector3.one * (.095f * (1f - after / .54f))), Cozy.WoodDark, false);
            }
        }

        static void DrawBannerModel(Vector3 foot, Matrix4x4 root, bool ghost, bool flag, float rolled = 0f)
        {
            if (!VoxArt.Ready)
            {
                Cubes.Draw(root * Matrix4x4.TRS(foot + new Vector3(0, 2.2f, 0), Quaternion.identity, new Vector3(0.18f, 4.4f, 0.18f)), Cozy.WoodDark, !ghost);
                return;
            }
            void Draw(string path, Matrix4x4 m)
            {
                if (ghost) VoxArt.DrawGhost(VoxArt.Mesh(path), root * m);
                else VoxArt.Draw(path, root * m);
            }
            Draw("props/banner_pole", Matrix4x4.Translate(foot + new Vector3(0, 0.05f, 0)));
            if (!flag) return; // fallen, the flag lies under the pole; bare, it is gone
            // Three strips hinged one after the other, the flag flying downwind: a slow lazy wave
            // in a breeze, a fast hard flapping in a storm (the wind's clock runs faster then too).
            float strength = Wind.Strength, t = Wind.Time;
            float heading = -Mathf.Atan2(Wind.Direction.y, Wind.Direction.x) * Mathf.Rad2Deg;
            float lazy = Mathf.Clamp01(1f - strength);
            Matrix4x4 strip = Matrix4x4.Translate(foot + new Vector3(0f, 3.65f, 0f)) * Matrix4x4.Rotate(Quaternion.Euler(0f, heading, 0f))
                * Matrix4x4.Translate(new Vector3(0.05f, 0f, 0f));
            for (int i = 0; i < 3; i++)
            {
                float speed = 2.2f + 3.2f * strength;
                float wave = Mathf.Sin(t * speed - i * 0.9f) * (4f + i * 3f) * (0.6f + 0.8f * strength)
                    + Mathf.Sin(t * 0.7f + i * 0.5f) * 10f * lazy; // the breeze lets it drift about
                strip = strip * Matrix4x4.Rotate(Quaternion.Euler(0, wave, 0));
                float width = Mathf.Lerp(1f, .35f, rolled);
                var fold = Matrix4x4.Rotate(Quaternion.Euler(0f, 0f, -38f * rolled));
                Draw("props/banner_flag_" + i, strip * fold * Matrix4x4.Scale(new Vector3(width, 1f, 1f)));
                strip = strip * fold * Matrix4x4.Translate(new Vector3(0.5f * width, 0, 0));
            }
        }

    }
}
