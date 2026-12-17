using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Mathematics;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;
using UnityEngine.Rendering;

namespace Hearth.Client
{
    /// <summary>
    /// The zones marked on the ground, as in Stonehearth: each area tinted in its kind's colour,
    /// block by block in two shades, a stronger band round its edge (Resources/Zones/Zone.shader).
    /// Stonehearth's colours: stockpiles blue, farm fields green (55, 187, 56), pastures amber
    /// (227, 173, 44). Stronger while a zone tool is in hand.
    /// </summary>
    public static class ZoneMarks
    {
        static Material s_material;
        static Mesh s_quad;
        static MaterialPropertyBlock s_props;
        static bool s_tried;
        static readonly int ColorId = Shader.PropertyToID("_Color"), FillId = Shader.PropertyToID("_Fill"), SizeId = Shader.PropertyToID("_Size"),
            CellsId = Shader.PropertyToID("_Cells");

        /// <summary>The zone under the mouse: drawn stronger.</summary>
        public static Entity Hovered;

        public static readonly Color Stockpile = new Color32(46, 120, 230, 255);
        public static readonly Color Field = new Color32(55, 187, 56, 255);
        public static readonly Color Pasture = new Color32(227, 173, 44, 255);

        static bool Ready()
        {
            if (s_material != null) return true;
            if (s_tried) return false;
            s_tried = true;
            Shader shader = Resources.Load<Shader>("Zones/Zone");
            if (shader == null) { Debug.LogWarning("ZoneMarks: Resources/Zones/Zone.shader is missing."); return false; }
            s_material = new Material(shader) { name = "Zone (runtime)", hideFlags = HideFlags.DontSave };
            s_props = new MaterialPropertyBlock();
            s_quad = new Mesh { name = "Zone quad", hideFlags = HideFlags.DontSave };
            s_quad.SetVertices(new[] { new Vector3(0, 0, 0), new Vector3(1, 0, 0), new Vector3(1, 0, 1), new Vector3(0, 0, 1) });
            s_quad.SetUVs(0, new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) });
            s_quad.SetTriangles(new[] { 0, 2, 1, 0, 3, 2 }, 0);
            s_quad.RecalculateNormals();
            s_quad.RecalculateBounds();
            return true;
        }

        /// <summary>Every zone, this frame. Brighter with a zone tool in hand.</summary>
        public static void Draw(EntityManager em)
        {
            if (!Ready()) return;
            ToolController tools = ToolController.Instance;
            bool zoning = tools != null && (tools.Current == Tool.Stockpile || tools.Current == Tool.Field
                                            || tools.Current == Tool.Pasture || tools.Current == Tool.Coop);
            if (tools != null && tools.Current == Tool.HuntingArea && Hunting.Area(em, Colony.Ensure(em)) is HuntingArea area)
            {
                Rect(area.Min, area.Max, Pasture);
                using var query = em.CreateEntityQuery(typeof(WildAnimal));
                using var animals = query.ToComponentDataArray<WildAnimal>(Allocator.Temp);
                foreach (WildAnimal animal in animals)
                    if (Hunting.IsTarget(animal, area))
                    {
                        int3 cell = (int3)math.floor(animal.Position);
                        Box(cell, cell + new int3(0, animal.Kind == WildAnimalKind.Deer ? 1 : 0, 0), Cozy.Terracotta, strong: false);
                    }
            }
            DropShapesOfGoneZones(em);
            using (var q = em.CreateEntityQuery(typeof(Hearth.Village.Stockpile), typeof(StockpileSlot)))
            using (var piles = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in piles)
                {
                    Hearth.Village.Stockpile p = em.GetComponentData<Hearth.Village.Stockpile>(e);
                    if (p.Container != Entity.Null) continue;
                    s_cells.Clear();
                    foreach (StockpileSlot s in em.GetBuffer<StockpileSlot>(e, true)) s_cells.Add(!s.Outside);
                    Cells((e, 0), p.Min, p.Size, Stockpile, zoning || e == Hovered);
                }
            using (var q = em.CreateEntityQuery(typeof(Hearth.Village.Field), typeof(FieldCell)))
            using (var fields = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in fields)
                {
                    Hearth.Village.Field f = em.GetComponentData<Hearth.Village.Field>(e);
                    s_cells.Clear();
                    foreach (FieldCell c in em.GetBuffer<FieldCell>(e, true)) s_cells.Add(c.Stage != CropStage.Outside);
                    Cells((e, 0), f.Min + new Unity.Mathematics.int3(0, 1, 0), f.Size, Field, zoning || e == Hovered);
                }
            using (var q = em.CreateEntityQuery(typeof(Pen)))
            using (var pens = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in pens)
                {
                    Pen p = em.GetComponentData<Pen>(e);
                    Mark(new Vector3(p.Min.x, p.Min.y, p.Min.z), p.Size, Pasture, zoning || e == Hovered);
                }
        }

        static readonly List<bool> s_cells = new List<bool>();
        static readonly Dictionary<(Entity Zone, int Part), (int Hash, Mesh Mesh)> s_shapes = new Dictionary<(Entity, int), (int, Mesh)>();

        static void DropShapesOfGoneZones(EntityManager em)
        {
            List<(Entity, int)> gone = null;
            foreach (var key in s_shapes.Keys)
                if (key.Zone != Entity.Null && !em.Exists(key.Zone)) (gone ??= new List<(Entity, int)>()).Add(key);
            if (gone == null) return;
            foreach (var key in gone)
            {
                Object.Destroy(s_shapes[key].Mesh);
                s_shapes.Remove(key);
            }
        }

        /// <summary>The cells of a rectangle (feet level) a tool would take, in its colour, and the
        /// ones it would not in red where <paramref name="showRest"/>.</summary>
        public static void Preview(Unity.Mathematics.int3 min, Unity.Mathematics.int2 size, bool[] taken, Color colour, bool showRest)
        {
            if (!Ready()) return;
            s_cells.Clear();
            s_cells.AddRange(taken);
            Cells((Entity.Null, 0), min, size, colour, true);
            if (!showRest) return;
            for (int i = 0; i < s_cells.Count; i++) s_cells[i] = !taken[i];
            Cells((Entity.Null, 1), min, size, Cozy.Terracotta, true);
        }

        /// <summary>The cells in s_cells of a rectangle as one shape, its mesh kept until they change.</summary>
        static void Cells((Entity, int) key, Unity.Mathematics.int3 min, Unity.Mathematics.int2 size, Color colour, bool strong)
        {
            if (ViewSlice.HidesThingAt(min.y)) return;
            int hash = size.x * 397 ^ size.y;
            foreach (bool on in s_cells) hash = hash * 31 + (on ? 1 : 2);
            bool known = s_shapes.TryGetValue(key, out var shape) && shape.Mesh != null;
            if (!known || shape.Hash != hash)
            {
                Mesh mesh = known ? shape.Mesh : new Mesh { name = "Zone cells", hideFlags = HideFlags.DontSave };
                FillCells(mesh, size);
                shape = (hash, mesh);
                s_shapes[key] = shape;
            }
            Face(Matrix4x4.Translate(new Vector3(min.x, min.y + 0.03f, min.z)), new Vector2(size.x, size.y), colour, strong, shape.Mesh);
        }

        static readonly Vector2[] Corners = { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };

        static void FillCells(Mesh mesh, Unity.Mathematics.int2 size)
        {
            var at = new List<Vector3>();
            var uv = new List<Vector2>();
            var sides = new List<Vector4>();
            var inCell = new List<Vector2>();
            var triangles = new List<int>();
            bool On(int x, int z) => x >= 0 && z >= 0 && x < size.x && z < size.y && s_cells[x + z * size.x];
            for (int z = 0; z < size.y; z++)
            for (int x = 0; x < size.x; x++)
            {
                if (!On(x, z)) continue;
                int first = at.Count;
                var edges = new Vector4(On(x - 1, z) ? 0 : 1, On(x, z - 1) ? 0 : 1, On(x + 1, z) ? 0 : 1, On(x, z + 1) ? 0 : 1);
                foreach (Vector2 c in Corners)
                {
                    at.Add(new Vector3(x + c.x, 0f, z + c.y));
                    uv.Add(new Vector2((x + c.x) / size.x, (z + c.y) / size.y));
                    sides.Add(edges);
                    inCell.Add(c);
                }
                triangles.AddRange(new[] { first, first + 2, first + 1, first, first + 3, first + 2 });
            }
            mesh.Clear();
            mesh.SetVertices(at);
            mesh.SetUVs(0, uv);
            mesh.SetUVs(1, sides);
            mesh.SetUVs(2, inCell);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
        }

        static void Mark(Vector3 corner, Unity.Mathematics.int2 size, Color colour, bool strong)
        {
            if (ViewSlice.HidesThingAt(corner.y)) return;
            Face(Matrix4x4.TRS(corner + new Vector3(0, 0.03f, 0), Quaternion.identity, new Vector3(size.x, 1f, size.y)), new Vector2(size.x, size.y), colour, strong);
        }

        /// <summary>One face of a mark: the unit quad placed by the matrix, size blocks across.</summary>
        static void Face(Matrix4x4 matrix, Vector2 size, Color colour, bool strong, Mesh cells = null)
        {
            s_props.SetFloat(CellsId, cells != null ? 1f : 0f);
            s_props.SetColor(ColorId, new Color(colour.r, colour.g, colour.b, strong ? 0.95f : 0.75f));
            s_props.SetVector(FillId, strong ? new Vector4(0.22f, 0.32f, 0, 0) : new Vector4(0.10f, 0.17f, 0, 0));
            s_props.SetVector(SizeId, new Vector4(size.x, size.y, 0, 0));
            var rp = new RenderParams(s_material) { matProps = s_props, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false };
            Graphics.RenderMesh(rp, cells != null ? cells : s_quad, 0, matrix);
        }

        /// <summary>What a tool is marking, as Stonehearth's selection marquee: the ground cells
        /// from min to max (their tops) in the tool's colour.</summary>
        public static void Rect(Unity.Mathematics.int3 min, Unity.Mathematics.int3 max, Color colour)
        {
            if (!Ready()) return;
            Mark(new Vector3(min.x, min.y + 1, min.z), new Unity.Mathematics.int2(max.x - min.x + 1, max.z - min.z + 1), colour, true);
        }

        public static void PlacementGrid(Unity.Mathematics.int3 anchor)
        {
            if (!Ready()) return;
            const int span = 13;
            Mark(new Vector3(anchor.x - span / 2, anchor.y, anchor.z - span / 2),
                new Unity.Mathematics.int2(span), Cozy.CremeSuave, false);
        }

        /// <summary>A box of blocks being marked (a dig into a slope or down into the ground): its top
        /// and its four sides, each tinted (the faces inside rock hide behind it).</summary>
        public static void Box(Unity.Mathematics.int3 min, Unity.Mathematics.int3 max, Color colour, bool strong = true)
        {
            if (!Ready() || ViewSlice.HidesThingAt(min.y)) return;
            Vector3 lo = new Vector3(min.x, min.y, min.z) - Vector3.one * 0.02f, hi = new Vector3(max.x + 1, max.y + 1, max.z + 1) + Vector3.one * 0.02f;
            Vector3 size = hi - lo;
            Face(Matrix4x4.TRS(new Vector3(lo.x, hi.y, lo.z), Quaternion.identity, new Vector3(size.x, 1f, size.z)), new Vector2(size.x, size.z), colour, strong);
            Quaternion up = Quaternion.Euler(-90f, 0f, 0f);                         // the quad's z goes up
            Face(Matrix4x4.TRS(new Vector3(lo.x, lo.y, lo.z), up, new Vector3(size.x, 1f, size.y)), new Vector2(size.x, size.y), colour, strong);
            Face(Matrix4x4.TRS(new Vector3(lo.x, lo.y, hi.z), up, new Vector3(size.x, 1f, size.y)), new Vector2(size.x, size.y), colour, strong);
            Quaternion side = Quaternion.Euler(-90f, -90f, 0f);                     // x along z, z up
            Face(Matrix4x4.TRS(new Vector3(lo.x, lo.y, lo.z), side, new Vector3(size.z, 1f, size.y)), new Vector2(size.z, size.y), colour, strong);
            Face(Matrix4x4.TRS(new Vector3(hi.x, lo.y, lo.z), side, new Vector3(size.z, 1f, size.y)), new Vector2(size.z, size.y), colour, strong);
        }
    }
}
