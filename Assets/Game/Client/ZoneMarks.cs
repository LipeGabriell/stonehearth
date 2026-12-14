using Hearth.Village;
using Hearth.Voxels;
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
        static readonly int ColorId = Shader.PropertyToID("_Color"), FillId = Shader.PropertyToID("_Fill"), SizeId = Shader.PropertyToID("_Size");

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
            using (var q = em.CreateEntityQuery(typeof(Hearth.Village.Stockpile)))
            using (var piles = q.ToComponentDataArray<Hearth.Village.Stockpile>(Allocator.Temp))
                foreach (Hearth.Village.Stockpile p in piles)
                    if (p.Container == Entity.Null) Mark(new Vector3(p.Min.x, p.Min.y, p.Min.z), p.Size, Stockpile, zoning);
            using (var q = em.CreateEntityQuery(typeof(Hearth.Village.Field)))
            using (var fields = q.ToComponentDataArray<Hearth.Village.Field>(Allocator.Temp))
                foreach (Hearth.Village.Field f in fields)
                    Mark(new Vector3(f.Min.x, f.Min.y + 1, f.Min.z), f.Size, Field, zoning);
            using (var q = em.CreateEntityQuery(typeof(Pen)))
            using (var pens = q.ToComponentDataArray<Pen>(Allocator.Temp))
                foreach (Pen p in pens)
                    Mark(new Vector3(p.Min.x, p.Min.y, p.Min.z), p.Size, Pasture, zoning);
        }

        static void Mark(Vector3 corner, Unity.Mathematics.int2 size, Color colour, bool strong)
        {
            if (ViewSlice.HidesThingAt(corner.y)) return;
            Face(Matrix4x4.TRS(corner + new Vector3(0, 0.03f, 0), Quaternion.identity, new Vector3(size.x, 1f, size.y)), new Vector2(size.x, size.y), colour, strong);
        }

        /// <summary>One face of a mark: the unit quad placed by the matrix, size blocks across.</summary>
        static void Face(Matrix4x4 matrix, Vector2 size, Color colour, bool strong)
        {
            s_props.SetColor(ColorId, new Color(colour.r, colour.g, colour.b, strong ? 0.95f : 0.75f));
            s_props.SetVector(FillId, strong ? new Vector4(0.22f, 0.32f, 0, 0) : new Vector4(0.10f, 0.17f, 0, 0));
            s_props.SetVector(SizeId, new Vector4(size.x, size.y, 0, 0));
            var rp = new RenderParams(s_material) { matProps = s_props, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false };
            Graphics.RenderMesh(rp, s_quad, 0, matrix);
        }

        /// <summary>What a tool is marking, as Stonehearth's selection marquee: the ground cells
        /// from min to max (their tops) in the tool's colour.</summary>
        public static void Rect(Unity.Mathematics.int3 min, Unity.Mathematics.int3 max, Color colour)
        {
            if (!Ready()) return;
            Mark(new Vector3(min.x, min.y + 1, min.z), new Unity.Mathematics.int2(max.x - min.x + 1, max.z - min.z + 1), colour, true);
        }

        /// <summary>A box of blocks being marked (a dig into a slope or down into the ground): its top
        /// and its four sides, each tinted (the faces inside rock hide behind it).</summary>
        public static void Box(Unity.Mathematics.int3 min, Unity.Mathematics.int3 max, Color colour)
        {
            if (!Ready() || ViewSlice.HidesThingAt(min.y)) return;
            Vector3 lo = new Vector3(min.x, min.y, min.z) - Vector3.one * 0.02f, hi = new Vector3(max.x + 1, max.y + 1, max.z + 1) + Vector3.one * 0.02f;
            Vector3 size = hi - lo;
            Face(Matrix4x4.TRS(new Vector3(lo.x, hi.y, lo.z), Quaternion.identity, new Vector3(size.x, 1f, size.z)), new Vector2(size.x, size.z), colour, true);
            Quaternion up = Quaternion.Euler(-90f, 0f, 0f);                         // the quad's z goes up
            Face(Matrix4x4.TRS(new Vector3(lo.x, lo.y, lo.z), up, new Vector3(size.x, 1f, size.y)), new Vector2(size.x, size.y), colour, true);
            Face(Matrix4x4.TRS(new Vector3(lo.x, lo.y, hi.z), up, new Vector3(size.x, 1f, size.y)), new Vector2(size.x, size.y), colour, true);
            Quaternion side = Quaternion.Euler(-90f, -90f, 0f);                     // x along z, z up
            Face(Matrix4x4.TRS(new Vector3(lo.x, lo.y, lo.z), side, new Vector3(size.z, 1f, size.y)), new Vector2(size.z, size.y), colour, true);
            Face(Matrix4x4.TRS(new Vector3(hi.x, lo.y, lo.z), side, new Vector3(size.z, 1f, size.y)), new Vector2(size.z, size.y), colour, true);
        }
    }
}
