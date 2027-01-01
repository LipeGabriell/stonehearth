using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// Task marks, as Stonehearth floats an icon over what the player ordered: a little balloon
    /// over each tree marked to be felled (an axe), each bush or fruit tree to be picked (its
    /// berries, mushroom or fruit), each dig (a pickaxe over the top of what is left of it) and
    /// each block of ore in a dig (a pickaxe over the ore). They bob gently and go when the work
    /// is done. Kept under the villagers' balloons.
    /// </summary>
    public partial class GameUI
    {
        sealed class TaskMark
        {
            public VisualElement Root;
            public Vector3 At;
            public float Born;
            public bool Wanted;
            /// <summary>A count under the icon (a dig's "12/40"), when it has one.</summary>
            public Label Count;
            /// <summary>As it is on the screen now: shown at all, where, and how big (it pops up growing).</summary>
            public bool Seen;
            public Vector2 Spot = new Vector2(float.NaN, 0f);
            public float Size;
        }

        readonly Dictionary<long, TaskMark> _marks = new Dictionary<long, TaskMark>();
        readonly List<long> _marksGone = new List<long>();
        /// <summary>Where each harvest order's mark floats (a tree's top is worked out once).</summary>
        readonly Dictionary<int3, Vector3> _markSpots = new Dictionary<int3, Vector3>();
        float _nextDigLook;
        /// <summary>The digs' marks, looked up a few times a second (a big dig has many blocks).</summary>
        readonly List<(long key, Vector3 at, Item icon, string count)> _digMarks = new List<(long, Vector3, Item, string)>();

        /// <summary>Farthest from the camera a mark shows, and most marks shown at once.</summary>
        const float MarkReach = 110f;
        const int MostMarks = 160;
        const float MarkIcon = 26f;

        /// <summary>Marks up now (tests).</summary>
        public int TaskMarksShown { get; private set; }

        static long MarkKey(int3 v, int kind) => ((long)(v.x & 0xFFFFF) << 40) ^ ((long)(v.y & 0xFFFF) << 22) ^ ((long)(v.z & 0xFFFFF) << 2) ^ kind;

        void UpdateTaskMarks()
        {
            EntityManager em = Em;
            float now = Time.unscaledTime;
            foreach (TaskMark m in _marks.Values) m.Wanted = false;
            Vector3 eye = _camera.transform.position;
            int shown = 0;

            using (var q = Lookup.Of<ColonyBanner, HarvestOrder>(em))
            {
                if (!q.IsEmpty)
                {
                    DynamicBuffer<HarvestOrder> orders = em.GetBuffer<HarvestOrder>(q.GetSingletonEntity(), true);
                    TerrainContext ctx = default;
                    bool haveCtx = false;
                    VoxelReader reader = VoxelReader.Create(em);
                    if (_markSpots.Count > orders.Length + 4 * MostMarks) ForgetSpots(orders);
                    for (int i = 0; i < orders.Length && shown < MostMarks; i++)
                    {
                        HarvestOrder o = orders[i];
                        if (!_markSpots.TryGetValue(o.Voxel, out Vector3 at))
                        {
                            if (!haveCtx) { ctx = VoxelWorldBootstrap.TerrainContextOf(em); haveCtx = true; }
                            at = new Vector3(o.Voxel.x + 0.5f, o.Voxel.y + 1.6f, o.Voxel.z + 0.5f);
                            if (o.Kind != HarvestKind.Bush && Flora.TryTreeContaining(o.Voxel, ctx, out TreeSite tree))
                                at = new Vector3(tree.Base.x + tree.Trunk * 0.5f, tree.Top + 1.4f, tree.Base.z + tree.Trunk * 0.5f);
                            _markSpots[o.Voxel] = at;
                        }
                        if ((at - eye).sqrMagnitude > MarkReach * MarkReach || ViewSlice.HidesThingAt(at.y - 1.5f)) continue;
                        Item icon = o.Kind == HarvestKind.Tree ? Item.Axe
                            : o.Kind == HarvestKind.Fruit ? Item.Apple
                            : reader.Block(o.Voxel) == BlockIds.Mushroom ? Item.Mushroom : Item.Berries;
                        Mark(MarkKey(o.Voxel, (int)o.Kind), at, icon, now);
                        shown++;
                    }
                }
            }

            if (now >= _nextDigLook)
            {
                _nextDigLook = now + 0.4f;
                LookAtDigs(em);
            }
            foreach ((long key, Vector3 at, Item icon, string count) in _digMarks)
            {
                if (shown >= MostMarks) break;
                if ((at - eye).sqrMagnitude > MarkReach * MarkReach || ViewSlice.HidesThingAt(at.y - 1.5f)) continue;
                Mark(key, at, icon, now, count);
                shown++;
            }

            _marksGone.Clear();
            float pixel = _root.panel?.scaledPixelsPerPoint ?? 1f;
            foreach (KeyValuePair<long, TaskMark> pair in _marks)
            {
                TaskMark m = pair.Value;
                if (!m.Wanted) { _marksGone.Add(pair.Key); continue; }
                bool seen = PanelPoint(m.At, out Vector2 panel);
                if (seen != m.Seen)
                {
                    m.Seen = seen;
                    m.Root.style.display = seen ? DisplayStyle.Flex : DisplayStyle.None;
                }
                if (!seen) continue;
                // Moved by its transform alone, and only when it goes to another pixel: nothing is laid out again.
                var spot = new Vector2(Mathf.Round(panel.x * pixel) / pixel, Mathf.Round((panel.y + Mathf.Round(Mathf.Sin(now * 2.2f + m.At.x * 0.7f + m.At.z * 0.3f) * 2f)) * pixel) / pixel);
                if (spot != m.Spot)
                {
                    m.Spot = spot;
                    m.Root.style.translate = new Translate(spot.x, spot.y);
                }
                float size = Mathf.Min(1f, 0.4f + (now - m.Born) * 4f);
                if (size != m.Size)
                {
                    m.Size = size;
                    m.Root[0].style.scale = new Scale(Vector2.one * size);
                }
            }
            foreach (long key in _marksGone)
            {
                _marks[key].Root.RemoveFromHierarchy();
                _marks.Remove(key);
            }
            TaskMarksShown = _marks.Count;
        }

        /// <summary>Orders done long ago: where their marks were is forgotten (the others keep theirs).</summary>
        void ForgetSpots(DynamicBuffer<HarvestOrder> orders)
        {
            var standing = new HashSet<int3>();
            for (int i = 0; i < orders.Length; i++) standing.Add(orders[i].Voxel);
            var gone = new List<int3>();
            foreach (int3 spot in _markSpots.Keys) if (!standing.Contains(spot)) gone.Add(spot);
            foreach (int3 spot in gone) _markSpots.Remove(spot);
        }

        void Mark(long key, Vector3 at, Item icon, float now, string count = null)
        {
            if (!_marks.TryGetValue(key, out TaskMark m))
            {
                VisualElement inside = Cozy.ItemIcon(icon, MarkIcon);
                inside.pickingMode = PickingMode.Ignore;
                Label counter = null;
                if (count != null)
                {
                    // An icon with its count under it: "12/40".
                    var box = new VisualElement { pickingMode = PickingMode.Ignore };
                    box.style.alignItems = Align.Center;
                    box.Add(inside);
                    counter = Cozy.Txt(count, 11f, BalloonInk);
                    counter.pickingMode = PickingMode.Ignore;
                    box.Add(counter);
                    inside = box;
                }
                // A plain box that moves over the screen, the balloon hanging over its corner.
                var point = new VisualElement { pickingMode = PickingMode.Ignore, usageHints = UsageHints.DynamicTransform };
                point.style.position = Position.Absolute;
                point.style.left = point.style.top = 0;
                point.style.width = point.style.height = 200;
                point.Add(Frame(BalloonShape.Speech, BalloonInk, inside));
                m = new TaskMark { Root = point, Born = now, Count = counter, Seen = true };
                _tags.Insert(0, m.Root); // under the villagers' balloons
                _marks[key] = m;
            }
            m.At = at;
            m.Wanted = true;
            if (m.Count != null && count != null && m.Count.text != count) m.Count.text = count;
        }

        /// <summary>The digs: a pickaxe over the middle of the top of what is left of each, and one
        /// over each block of ore in it that can be seen (open above it, its region explored).</summary>
        void LookAtDigs(EntityManager em)
        {
            _digMarks.Clear();
            using var q = Lookup.Of<ConstructionSite, BuildTask>(em);
            using var sites = q.ToEntityArray(Allocator.Temp);
            VoxelReader reader = VoxelReader.Create(em);
            NativeParallelHashSet<int3> explored = default;
            using (var sq = Lookup.Of<VoxelWorldState>(em))
                if (!sq.IsEmpty) explored = sq.GetSingleton<VoxelWorldState>().Explored;
            foreach (Entity e in sites)
            {
                if (!em.GetComponentData<ConstructionSite>(e).Mining) continue;
                DynamicBuffer<BuildTask> tasks = em.GetBuffer<BuildTask>(e, true);
                int top = int.MinValue;
                float3 sum = 0f;
                int count = 0, ores = 0;
                for (int i = 0; i < tasks.Length; i++)
                {
                    if (tasks[i].Done) continue;
                    int3 v = tasks[i].Voxel;
                    if (v.y > top) { top = v.y; sum = 0f; count = 0; }
                    if (v.y == top) { sum += (float3)v; count++; }
                    if (ores < 12 && BlockIds.IsOre(reader.Block(v)) && !reader.IsSolid(v + new int3(0, 1, 0))
                        && (!explored.IsCreated || explored.Contains(Exploration.RegionOf(v))))
                    {
                        _digMarks.Add((MarkKey(v, 7), new Vector3(v.x + 0.5f, v.y + 1.7f, v.z + 0.5f), Item.Pickaxe, null));
                        ores++;
                    }
                }
                if (count == 0) continue;
                float3 middle = sum / count;
                // The whole dig's count: blocks dug of all marked.
                ConstructionSite s = em.GetComponentData<ConstructionSite>(e);
                _digMarks.Add((((long)e.Index << 8) ^ 0x5EL, new Vector3(middle.x + 0.5f, top + 2.2f, middle.z + 0.5f), Item.Pickaxe, $"{s.Total - s.Remaining}/{s.Total}"));
            }
        }
    }
}
