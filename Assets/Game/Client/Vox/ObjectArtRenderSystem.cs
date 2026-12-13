using Hearth.Voxels;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Client
{
    /// <summary>
    /// Draws placed objects with their voxel-art models: workshops and furniture (workbench,
    /// oven, bed, table, chair) standing on their anchor voxel, and machines (shafts, gearbox,
    /// crank, water wheel, millstone, frame saw) whose moving parts follow their network's angle:
    /// mechanisms are open, so the power can be followed from the source to the tool.
    /// A piece still waiting to be built shows as a see-through ghost; the oven's fire flickers.
    /// </summary>
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial class ObjectArtRenderSystem : SystemBase
    {
        EntityQuery _parts;
        readonly System.Collections.Generic.HashSet<Entity> _worked = new System.Collections.Generic.HashSet<Entity>();
        readonly System.Collections.Generic.HashSet<Entity> _sleepers = new System.Collections.Generic.HashSet<Entity>(); // beds slept in
        readonly System.Collections.Generic.Dictionary<Entity, float> _lids = new System.Collections.Generic.Dictionary<Entity, float>(); // how open each chest's lid is, 0 to 1

        /// <summary>A chest's lid turns about the back edge of its band (in the model's frame).</summary>
        static readonly Vector3 LidHinge = new Vector3(0f, 0.55f, -0.55f);

        /// <summary>The middle of the stall's three by three, about which a side's shelf is turned.</summary>
        static readonly Vector3 StallMiddle = new Vector3(0.95f, 0f, 0.95f);

        static readonly string[] RugModels = MakeRugModels();

        static string[] MakeRugModels()
        {
            var names = new string[16];
            names[0] = "furniture/rug";
            for (int i = 1; i < 16; i++) names[i] = "furniture/rug_" + i;
            return names;
        }

        /// <summary>The rug drawn for its neighbours: its border only on the sides with no built rug
        /// next to it (bits +x 1, +z 2, -x 4, -z 8), so rugs side by side make one rug of any shape.</summary>
        static string RugModel(EntityManager em, int3 cell)
        {
            NativeHashMap<int3, Entity> occupied = MechanicsApi.State(em).Occupancy;
            int mask = (IsRug(em, occupied, cell + new int3(1, 0, 0)) ? 1 : 0) | (IsRug(em, occupied, cell + new int3(0, 0, 1)) ? 2 : 0)
                     | (IsRug(em, occupied, cell + new int3(-1, 0, 0)) ? 4 : 0) | (IsRug(em, occupied, cell + new int3(0, 0, -1)) ? 8 : 0);
            return RugModels[mask];
        }

        static readonly System.Collections.Generic.Dictionary<string, string[]> s_fenceModels = new System.Collections.Generic.Dictionary<string, string[]>();

        /// <summary>A fence drawn for its neighbours: its infill reaches to each side with a built fence
        /// or gate next to it (bits +x 1, +z 2, -x 4, -z 8: {model}_j{mask}, unturned); alone it is the
        /// model as placed (joined false), a straight run along its own x. The stone wall (fence_4)
        /// also takes one of three layouts of its stones by its block (_v0.._v2).</summary>
        static string FenceModel(EntityManager em, int3 cell, string model, out bool joined)
        {
            NativeHashMap<int3, Entity> occupied = MechanicsApi.State(em).Occupancy;
            int mask = (IsFenceLike(em, occupied, cell + new int3(1, 0, 0)) ? 1 : 0) | (IsFenceLike(em, occupied, cell + new int3(0, 0, 1)) ? 2 : 0)
                     | (IsFenceLike(em, occupied, cell + new int3(-1, 0, 0)) ? 4 : 0) | (IsFenceLike(em, occupied, cell + new int3(0, 0, -1)) ? 8 : 0);
            joined = mask != 0;
            bool stone = model.EndsWith("fence_4");
            int layout = stone ? (int)((uint)(cell.x * 73856093 ^ cell.z * 19349663) % 3u) : 0;
            if (!s_fenceModels.TryGetValue(model, out string[] names))
            {
                names = new string[16 * 3];
                for (int m = 0; m < 16; m++)
                    for (int v = 0; v < 3; v++)
                        names[m * 3 + v] = model + (m == 0 ? "" : "_j" + m) + (stone ? "_v" + v : "");
                s_fenceModels[model] = names;
            }
            return names[mask * 3 + layout];
        }

        static bool IsFenceLike(EntityManager em, NativeHashMap<int3, Entity> occupied, int3 cell)
        {
            if (!occupied.TryGetValue(cell, out Entity n) || !em.Exists(n) || !em.HasComponent<MechanicalPart>(n)) return false;
            PartKind k = em.GetComponentData<MechanicalPart>(n).Kind;
            return (k == PartKind.Fence || k == PartKind.Gate) && MechanicsSystem.IsBuilt(em, n);
        }

        static bool IsRug(EntityManager em, NativeHashMap<int3, Entity> occupied, int3 cell) =>
            occupied.TryGetValue(cell, out Entity n) && em.Exists(n) && em.HasComponent<MechanicalPart>(n)
            && em.GetComponentData<MechanicalPart>(n).Kind == PartKind.Rug && MechanicsSystem.IsBuilt(em, n);

        static string LidOf(PartKind kind) => kind == PartKind.Chest ? "furniture/chest_lid" : kind == PartKind.Strongbox ? "furniture/strongbox_lid" : null;

        /// <summary>Captures and tests: show every station as if someone were working at it.</summary>
        public static bool ShowWork;
        /// <summary>Tests and captures: hold every door open (true) or shut (false) instead of
        /// opening them for whoever comes.</summary>
        public static bool? DoorsOpen;
        /// <summary>Tests: hold every sawmill's log this far through (blocks, 0..2.4) instead of feeding it.</summary>
        public static float? ForceFeed;

        protected override void OnCreate()
        {
            _parts = GetEntityQuery(typeof(MechanicalPart));
            RequireForUpdate(_parts);
            MechanicsRenderSystem.UseBoxes = false; // machines are voxel art here
        }

        protected override void OnDestroy() => MechanicsRenderSystem.UseBoxes = true;

        struct Turn
        {
            public string Model;
            public Vector3 Axis, Pivot; // the axle, and where it is in the machine (blocks)
            public float Speed;         // relative to the network (gears mesh the other way)
            public Turn(string model, Vector3 axis, Vector3 pivot = default, float speed = 1f)
            {
                Model = model; Axis = axis; Pivot = pivot; Speed = speed;
            }
        }

        struct Machine
        {
            public string Fixed;
            public Turn[] Turning;
        }

        /// <summary>Voxel art of a machine: its fixed body and its turning parts. The millstone's
        /// runner is driven by the crown wheel on the drive axle, a big wheel by a small one, so it
        /// turns at 3/8 of the axle's speed (its art repeats every eighth of a turn, so the angle
        /// wrapping round each lap does not show).</summary>
        static bool MachineOf(PartKind kind, out Machine machine)
        {
            machine = kind switch
            {
                PartKind.Shaft => new Machine { Turning = new[] { new Turn("machines/shaft", Vector3.right) } },
                PartKind.VerticalShaft => new Machine { Turning = new[] { new Turn("machines/vshaft", Vector3.up) } },
                PartKind.Gearbox => new Machine { Fixed = "machines/gearbox", Turning = new Turn[0] },
                PartKind.ChainSprocket => new Machine { Turning = new[] { new Turn("machines/shaft", Vector3.right), new Turn("machines/chain_sprocket", Vector3.right) } },
                PartKind.HandCrank => new Machine { Fixed = "machines/crank_base", Turning = new[] { new Turn("machines/crank_arm", Vector3.right) } },
                PartKind.WaterWheel => new Machine { Turning = new[] { new Turn("machines/waterwheel", Vector3.right) } },
                PartKind.Windmill or PartKind.Windmill2 or PartKind.Windmill3 or PartKind.Windmill4 => new Machine
                {
                    Turning = VoxArt.Has(WindmillModel(kind)) ? new[] { new Turn(WindmillModel(kind), Vector3.right) } : new Turn[0],
                },
                PartKind.Millstone => new Machine
                {
                    Fixed = "machines/millstone",
                    Turning = new[] { new Turn("machines/mill_crown", Vector3.right), new Turn("machines/millstone_runner", Vector3.up, default, 0.375f) },
                },
                PartKind.Sawmill => new Machine { Fixed = "machines/sawmill", Turning = new[] { new Turn("machines/saw_crank", Vector3.right) } },
                _ => default,
            };
            return machine.Turning != null;
        }

        static void Part(string model, Matrix4x4 m, bool built)
        {
            if (built) VoxArt.Draw(model, m);
            else VoxArt.DrawGhost(VoxArt.Mesh(model), m);
        }

        void DrawMachine(EntityManager em, Entity e, MechanicalPart part, Machine machine, bool built, bool worked, float time, float dt)
        {
            float angle = 0f, speed = 0f;
            if (SystemAPI.HasSingleton<MechanicsState>())
            {
                var networks = SystemAPI.GetSingleton<MechanicsState>().Networks;
                if (part.Network >= 0 && part.Network < networks.Length)
                {
                    angle = networks[part.Network].Angle;
                    speed = networks[part.Network].Speed;
                }
            }
            if (ShowWork) // captures: every machine turns, even with the game's clock stopped
            {
                speed = MechanicsSystem.FullSpeed;
                angle = Mathf.Repeat(time * speed, 2f * Mathf.PI);
            }
            // Diagonal shafts stretch to reach the centre of the next diagonal voxel.
            Vector3 scale = part.Kind == PartKind.Shaft && (part.Orientation & 1) != 0 ? new Vector3(math.SQRT2, 1f, 1f) : Vector3.one;
            Matrix4x4 placed = Matrix4x4.TRS((float3)part.Anchor + 0.5f, (Quaternion)Directions.Rotation(part.Orientation), scale);
            if (machine.Fixed != null) Part(machine.Fixed, placed, built);
            foreach (Turn turn in machine.Turning)
                Part(turn.Model, placed * Matrix4x4.Translate(turn.Pivot) * Matrix4x4.Rotate(Quaternion.AngleAxis(angle * turn.Speed * Mathf.Rad2Deg, turn.Axis)), built);
            if (part.Kind == PartKind.Sawmill) DrawFrameSaw(e, placed, angle, speed, worked && built, built, time, dt);
            if (part.Kind == PartKind.Millstone && worked && built) DrawMilling(placed, time);
            if (part.Kind == PartKind.Gearbox) DrawGearboxSides(e, part, angle, built);
            if (part.Kind == PartKind.WaterWheel) DrawWheelEnds(e, part, placed, angle, built);
            if (PartCatalog.IsWindmill(part.Kind) && !VoxArt.Has(WindmillModel(part.Kind))) DrawSails(placed, angle, built, PartCatalog.SailRadiusOf(part.Kind));
            if (PartCatalog.IsWindmill(part.Kind) && built) WindFx.Mill(placed, PartCatalog.SailRadiusOf(part.Kind) + 0.35f, angle, speed); // trails off the sails' tips
            if (part.Kind == PartKind.ChainSprocket) DrawChain(em, part, angle, built);
        }

        static readonly Color SailWood = new Color(0.5f, 0.35f, 0.22f), SailCloth = new Color(0.93f, 0.89f, 0.8f);

        /// <summary>The cloth banner in two pieces, so the cloth can move while the pole stays.</summary>
        const string BannerPole = "furniture/clothbanner_pole", BannerCloth = "furniture/clothbanner_cloth";
        /// <summary>Where the cloth hangs from, in the model (blocks): the crossbar's front lower edge.</summary>
        static readonly Vector3 CrossBar = new Vector3(0f, 1.65f, 0.15f);

        /// <summary>
        /// How far a banner's cloth swings out (degrees): as far as the wind pushes it out from its
        /// front, with a flutter that quickens as it blows harder; only outward, never into the pole.
        /// </summary>
        static float ClothSwing(Matrix4x4 at, int3 anchor)
        {
            Vector3 front = at.MultiplyVector(Vector3.forward);
            float push = Mathf.Max(0f, front.x * Wind.Direction.x + front.z * Wind.Direction.y);
            float s = Wind.Strength;
            float flutter = 0.5f + 0.5f * Mathf.Sin(Wind.Time * (3f + 3f * s) + anchor.x * 0.7f + anchor.z * 1.3f);
            return Mathf.Clamp(push * s * 14f + flutter * (1f + 3f * s), 0f, 22f);
        }

        /// <summary>Open to the sky (nothing solid a few blocks above), looked at again every few seconds.</summary>
        bool Outdoors(EntityManager em, Entity e, int3 top, float time)
        {
            if (_outdoors.TryGetValue(e, out Vector2 seen) && time < seen.x) return seen.y > 0f;
            bool open = true;
            for (int dy = 1; dy <= 6 && open; dy++)
                if (VoxelWorldBootstrap.TryGetBlock(em, top + new int3(0, dy, 0), out ushort block) && block != BlockIds.Air) open = false;
            _outdoors[e] = new Vector2(time + 5f, open ? 1f : 0f);
            return open;
        }

        readonly System.Collections.Generic.Dictionary<Entity, Vector2> _outdoors = new System.Collections.Generic.Dictionary<Entity, Vector2>();

        /// <summary>The model of each windmill: machines/windmill, windmill_2, _3, _4.</summary>
        static string WindmillModel(PartKind kind) => kind switch
        {
            PartKind.Windmill2 => "machines/windmill_2",
            PartKind.Windmill3 => "machines/windmill_3",
            PartKind.Windmill4 => "machines/windmill_4",
            _ => "machines/windmill",
        };

        /// <summary>A windmill's sails until its model is in: a hub and four arms with cloth on them,
        /// in cubes, as long as its sails reach, turning with its network about the axle (local x).</summary>
        void DrawSails(Matrix4x4 placed, float angle, bool built, int radius)
        {
            if (!built) return;
            float reach = radius + 0.4f, cloth = reach * 0.78f, width = 0.3f * radius;
            CubeFx.Add(placed * Matrix4x4.Scale(new Vector3(0.9f, 0.25f * radius, 0.25f * radius)), SailWood, false);
            for (int k = 0; k < 4; k++)
            {
                Matrix4x4 arm = placed * Matrix4x4.Rotate(Quaternion.AngleAxis(angle * Mathf.Rad2Deg + k * 90f, Vector3.right));
                CubeFx.Add(arm * Matrix4x4.TRS(new Vector3(0.3f, reach * 0.54f, 0f), Quaternion.identity, new Vector3(0.12f, reach, 0.14f)), SailWood, false);
                CubeFx.Add(arm * Matrix4x4.TRS(new Vector3(0.32f, reach - cloth * 0.5f, width * 0.5f + 0.05f), Quaternion.identity, new Vector3(0.06f, cloth, width)), SailCloth, false);
            }
            CubeFx.Flush();
        }

        /// <summary>How far each chain has run, by the anchor of the sprocket that draws it: the
        /// network's angle wraps round each turn, so the travel is followed step by step.</summary>
        readonly System.Collections.Generic.Dictionary<int3, float2> _chains = new System.Collections.Generic.Dictionary<int3, float2>();
        const float ChainPitch = 0.24f; // blocks between links, about

        /// <summary>
        /// The chain of a pair of sprockets, drawn once, by the sprocket at the lesser anchor: a loop
        /// round both at <see cref="Chains.Radius"/> from their centres (two straight runs and two
        /// half turns), in the plane across the axle, its links flat and on edge in turn and moving
        /// with the sprockets' rims.
        /// </summary>
        void DrawChain(EntityManager em, MechanicalPart part, float angle, bool built)
        {
            if (!Chains.Partner(em, part.Anchor, out int3 other)) return;
            int3 a3 = part.Anchor;
            if (other.x < a3.x || other.x == a3.x && (other.y < a3.y || other.y == a3.y && other.z < a3.z)) return;
            Vector3 u = (Quaternion)Directions.Rotation(part.Orientation) * Vector3.right;
            Vector3 a = (float3)a3 + 0.5f, b = (float3)other + 0.5f;
            Vector3 ab = b - a;
            float span = ab.magnitude;
            if (span < 0.01f) return;
            Vector3 d = ab / span, n = Vector3.Cross(d, u);
            float r = Chains.Radius, arc = Mathf.PI * r, loop = 2f * span + 2f * arc;
            int count = Mathf.Max(2, 2 * Mathf.RoundToInt(loop / ChainPitch / 2f));
            float pitch = loop / count;
            float shift = 0f;
            if (_chains.TryGetValue(a3, out float2 seen))
                shift = Mathf.Repeat(seen.y + Mathf.DeltaAngle(seen.x * Mathf.Rad2Deg, angle * Mathf.Rad2Deg) * Mathf.Deg2Rad * r, 2f * pitch);
            _chains[a3] = new float2(angle, shift);
            for (int i = 0; i < count; i++)
            {
                float s = Mathf.Repeat(i * pitch + shift, loop);
                Vector3 p, t;
                if (s < span) { p = a + r * n + d * s; t = d; }
                else if (s < span + arc)
                {
                    float th = (s - span) / r;
                    p = b + r * (Mathf.Cos(th) * n + Mathf.Sin(th) * d); t = -Mathf.Sin(th) * n + Mathf.Cos(th) * d;
                }
                else if (s < 2f * span + arc) { p = b - r * n - d * (s - span - arc); t = -d; }
                else
                {
                    float f = (s - 2f * span - arc) / r;
                    p = a - r * (Mathf.Cos(f) * n + Mathf.Sin(f) * d); t = Mathf.Sin(f) * n - Mathf.Cos(f) * d;
                }
                Quaternion q = Quaternion.LookRotation(t, Vector3.Cross(t, u));
                Part((i & 1) == 0 ? "machines/chain_link_flat" : "machines/chain_link_edge", Matrix4x4.TRS(p, q, Vector3.one), built);
            }
        }

        static readonly int3[] Sides = { new int3(1, 0, 0), new int3(-1, 0, 0), new int3(0, 0, 1), new int3(0, 0, -1), new int3(0, 1, 0), new int3(0, -1, 0) };
        static readonly Quaternion[] SideTurns =
        {
            Quaternion.identity, Quaternion.Euler(0, 180f, 0), Quaternion.Euler(0, -90f, 0),
            Quaternion.Euler(0, 90f, 0), Quaternion.Euler(0, 0, 90f), Quaternion.Euler(0, 0, -90f),
        };

        /// <summary>A gearbox is an open cage. A closed side (the player shut it) is planked over.
        /// On an open side joined to something in its network, it shows a bearing bar and, just
        /// inside, a crown wheel turning with that axle, so the power can be seen going in on one
        /// side and out on the others.</summary>
        void DrawGearboxSides(Entity gearbox, MechanicalPart part, float angle, bool built)
        {
            EntityManager em = EntityManager;
            Vector3 centre = (float3)part.Anchor + 0.5f;
            for (int i = 0; i < Sides.Length; i++)
            {
                Matrix4x4 side = Matrix4x4.TRS(centre, SideTurns[i], Vector3.one);
                if ((part.Closed & (1 << PartCatalog.Sides[i])) != 0)
                {
                    Part("machines/gear_panel", side, built);
                    continue;
                }
                if (!_occupied.TryGetValue(part.Anchor + Sides[i], out Entity other) || other == gearbox) continue;
                if (em.GetComponentData<MechanicalPart>(other).Network != part.Network) continue;
                float spin = (i & 1) == 0 ? angle : -angle;
                Part("machines/gear_bearing", side, built);
                Part("machines/gear_crown", side * Matrix4x4.Rotate(Quaternion.AngleAxis(spin * Mathf.Rad2Deg, Vector3.right)), built);
            }
        }

        /// <summary>
        /// A water wheel's ends: a rim on spokes where it ends, or the paddles carried on where
        /// another wheel turns beside it on the same axle, so wheels in a row make one wide wheel.
        /// </summary>
        void DrawWheelEnds(Entity wheel, MechanicalPart part, Matrix4x4 placed, float angle, bool built)
        {
            Matrix4x4 turned = placed * Matrix4x4.Rotate(Quaternion.AngleAxis(angle * Mathf.Rad2Deg, Vector3.right));
            for (int side = -1; side <= 1; side += 2)
            {
                int3 next = part.Anchor + Directions.RotateOffset(new int3(side, 0, 0), part.Orientation);
                bool joined = false;
                if (_occupied.TryGetValue(next, out Entity other) && other != wheel)
                {
                    MechanicalPart o = EntityManager.GetComponentData<MechanicalPart>(other);
                    joined = o.Kind == PartKind.WaterWheel && o.Anchor.Equals(next) && (o.Orientation & 3) == (part.Orientation & 3) && o.Network == part.Network;
                }
                Part($"machines/waterwheel_{(joined ? "join" : "end")}_{(side > 0 ? "pos" : "neg")}", turned, built);
            }
        }

        /// <summary>How far each door stands open (0 shut .. 1 open).</summary>
        readonly System.Collections.Generic.Dictionary<Entity, float> _doors = new System.Collections.Generic.Dictionary<Entity, float>();
        /// <summary>Where the villagers are this frame (doors open as they come).</summary>
        readonly System.Collections.Generic.List<Vector3> _walkers = new System.Collections.Generic.List<Vector3>();

        /// <summary>A door beside this one on the same wall (three cells along its +x or -x), if any.</summary>
        bool DoorBeside(EntityManager em, MechanicalPart part, int side)
        {
            int3 next = part.Anchor + Directions.RotateOffset(new int3(2 * side, 0, 0), part.Orientation);
            if (!_occupied.TryGetValue(next, out Entity other)) return false;
            MechanicalPart o = em.GetComponentData<MechanicalPart>(other);
            return o.Kind == PartKind.Door && o.Anchor.Equals(next) && o.Orientation == part.Orientation;
        }

        /// <summary>
        /// A door, three blocks: the jambs each side standing proud of the wall, the beam between
        /// their capitals and one heavy leaf swinging into the room as someone comes up to it. A door
        /// two blocks along from another shares the block of its jamb: the two make one great door
        /// five blocks wide, the jambs between them gone, the beam running on, the leaves hinged on
        /// the outer sides.
        /// </summary>
        void DrawDoor(EntityManager em, Entity e, MechanicalPart part, bool built, float dt)
        {
            Matrix4x4 placed = Matrix4x4.TRS((float3)part.Anchor + 0.5f, (Quaternion)Directions.Rotation(part.Orientation), Vector3.one);
            bool joinedLeft = DoorBeside(em, part, -1), joinedRight = DoorBeside(em, part, 1);
            Part(joinedLeft ? (joinedRight ? "furniture/door_beam_l_r" : "furniture/door_beam_l") : (joinedRight ? "furniture/door_beam_r" : "furniture/door_beam"), placed, built);
            if (!joinedLeft) Part("furniture/door_jamb_left", placed, built);
            if (!joinedRight) Part("furniture/door_jamb_right", placed, built);

            // Open while anyone is within reach of the doorway (either side), shut otherwise.
            Vector3 centre = placed.MultiplyPoint3x4(new Vector3(0f, 0.5f, -0.5f));
            bool someone = false;
            foreach (Vector3 w in _walkers)
            {
                Vector3 d = w - centre;
                if (Mathf.Abs(d.y) < 3f && d.x * d.x + d.z * d.z < 2.4f * 2.4f) { someone = true; break; }
            }
            if (!_doors.TryGetValue(e, out float amount)) amount = 0f;
            amount = Mathf.MoveTowards(amount, DoorsOpen ?? someone ? 1f : 0f, dt * 1.6f);
            _doors[e] = amount;
            float swing = Mathf.SmoothStep(0f, 1f, amount) * 90f;
            // The leaves turn about their back corners at the jambs, folding back flat by them: two
            // to a door, or one wide one to each door of a great door, hinged on its outer side.
            if (!joinedLeft && !joinedRight)
            {
                DoorLeaf("furniture/door_leaf", placed, -13, swing, built);
                DoorLeaf("furniture/door_leaf_r", placed, 12, -swing, built);
            }
            else if (!joinedLeft || joinedRight)
                DoorLeaf("furniture/door_leaf_wide", placed, joinedLeft ? -10 : -13, swing, built);
            else
                DoorLeaf("furniture/door_leaf_wide_r", placed, 12, -swing, built);
        }

        /// <summary>A door's leaf hinged at the voxel column x (its free edge +x when the angle is
        /// positive, -x when negative), turning about its back corner by the jamb.</summary>
        static void DoorLeaf(string model, Matrix4x4 placed, int x, float angle, bool built)
        {
            float edge = angle >= 0f ? -0.05f : 0.05f;
            Part(model, placed * Matrix4x4.Translate(new Vector3(x * 0.1f + edge, 0f, -0.15f)) * Matrix4x4.Rotate(Quaternion.AngleAxis(angle, Vector3.up))
                * Matrix4x4.Translate(new Vector3(-edge, 0f, 0.15f)), built);
        }

        /// <summary>How far each window's shutters stand open (0 shut .. 1 open), easing toward
        /// what the window is set to.</summary>
        readonly System.Collections.Generic.Dictionary<Entity, float> _shutters = new System.Collections.Generic.Dictionary<Entity, float>();

        /// <summary>A window, two cells wide: its frame and lattice, and two shutters swinging on
        /// their hinges, out to square with the wall when open (in the row outside, which the
        /// window holds).</summary>
        void DrawWindow(EntityManager em, Entity e, MechanicalPart part, float dt)
        {
            bool open = em.HasComponent<Hinged>(e) && em.GetComponentData<Hinged>(e).Open;
            if (!_shutters.TryGetValue(e, out float amount)) amount = open ? 1f : 0f;
            amount = Mathf.MoveTowards(amount, open ? 1f : 0f, dt * 1.4f);
            _shutters[e] = amount;
            float swing = Mathf.SmoothStep(0f, 1f, amount) * 90f;
            Matrix4x4 placed = Matrix4x4.TRS((float3)part.Anchor + 0.5f, (Quaternion)Directions.Rotation(part.Orientation), Vector3.one);
            VoxArt.Draw("furniture/window_frame", placed);
            VoxArt.Draw("furniture/window_shutter_left", placed * Matrix4x4.Translate(new Vector3(-0.5f, 0f, 0.5f)) * Matrix4x4.Rotate(Quaternion.AngleAxis(-swing, Vector3.up)));
            VoxArt.Draw("furniture/window_shutter_right", placed * Matrix4x4.Translate(new Vector3(1.4f, 0f, 0.5f)) * Matrix4x4.Rotate(Quaternion.AngleAxis(swing, Vector3.up)));
        }

        /// <summary>Which placed object fills each voxel (rebuilt every frame; there are few).</summary>
        readonly System.Collections.Generic.Dictionary<int3, Entity> _occupied = new System.Collections.Generic.Dictionary<int3, Entity>();

        void IndexFootprints(EntityManager em, NativeArray<Entity> parts)
        {
            _occupied.Clear();
            var cells = new NativeList<int3>(16, Allocator.Temp);
            foreach (Entity e in parts)
            {
                MechanicalPart p = em.GetComponentData<MechanicalPart>(e);
                cells.Clear();
                PartCatalog.Footprint(p.Kind, p.Anchor, p.Orientation, cells);
                foreach (int3 c in cells) _occupied[c] = e;
            }
            cells.Dispose();
        }

        // The frame saw's linkage, in blocks (as the art in Tools/voxart/world.py).
        const float SawCrank = 0.3f, SawPitman = 0.9f, SawPinX = -1.2f;
        /// <summary>How far each sawmill's carriage has fed its log through, in blocks.</summary>
        readonly System.Collections.Generic.Dictionary<Entity, float> _feed = new System.Collections.Generic.Dictionary<Entity, float>();
        const float FeedLength = 2.4f;
        /// <summary>Nearest the sawyer comes to the blade: their reaching hands stop short of the
        /// guide frame (which reaches 0.35 out from the blade).</summary>
        const float SawyerClosest = 1.95f;

        /// <summary>Where the sawyer pushing a sawmill's log stands (feet, facing the blade), and
        /// how far the log has gone (for the steps); only while someone works it.</summary>
        public struct Sawyer { public Matrix4x4 Spot; public float Fed; public bool Contact; }
        public static readonly System.Collections.Generic.Dictionary<Entity, Sawyer> Sawyers = new System.Collections.Generic.Dictionary<Entity, Sawyer>();

        /// <summary>
        /// The frame saw: the crank on the drive axle swings the pitman, which lifts and drops
        /// the sash with its blade between the guide posts. While someone works it, the log rides
        /// the carriage through the blade a little on each up stroke (the blade cuts going down),
        /// sawdust spilling from the cut; a sawn log gives way to the next one.
        /// </summary>
        void DrawFrameSaw(Entity e, Matrix4x4 placed, float angle, float speed, bool worked, bool built, float time, float dt)
        {
            float sin = Mathf.Sin(angle), cos = Mathf.Cos(angle);
            float lift = SawCrank * cos + Mathf.Sqrt(SawPitman * SawPitman - SawCrank * SawCrank * sin * sin) - SawPitman;
            float swing = Mathf.Asin(-SawCrank * sin / SawPitman) * Mathf.Rad2Deg;
            Part("machines/saw_sash", placed * Matrix4x4.Translate(new Vector3(0f, lift, 0f)), built);
            Part("machines/saw_pitman", placed * Matrix4x4.Translate(new Vector3(SawPinX, SawPitman + lift, 0f)) * Matrix4x4.Rotate(Quaternion.AngleAxis(swing, Vector3.right)), built);

            _feed.TryGetValue(e, out float fed);
            if (ForceFeed.HasValue) fed = ForceFeed.Value;
            else if (worked)
            {
                // Powered, it feeds on the up stroke; unpowered, the sawyer can only inch it along.
                // A log goes through in about six strokes.
                fed += speed > 0f ? dt * speed * 0.2f * Mathf.Max(0f, -sin) : dt * 0.05f;
                if (fed > FeedLength) fed -= FeedLength;
                _feed[e] = fed;
            }
            float carriageZ = FeedLength * 0.5f - fed;
            Matrix4x4 carriage = placed * Matrix4x4.Translate(new Vector3(0f, 0f, carriageZ));
            Part("machines/saw_carriage", carriage, built);
            if (!worked)
            {
                Sawyers.Remove(e);
                return;
            }
            VoxArt.Draw("machines/saw_log", carriage);
            // The kerf: a dark slit along the part of the log the blade has been through.
            const float half = 1.15f; // the log's half length
            float cutFrom = carriageZ - half, cutTo = Mathf.Min(0f, carriageZ + half);
            if (cutTo > cutFrom)
                Cubes.Draw(placed * Matrix4x4.TRS(new Vector3(0f, 1.1f, (cutFrom + cutTo) * 0.5f), Quaternion.identity,
                    new Vector3(0.035f, 0.76f, cutTo - cutFrom + 0.01f)), Cozy.Hex(0x5E4430), false);
            // The sawyer walks behind the log between the rails, hands on its end (they reach
            // 1.4 blocks ahead, past the beard), until a step more would take them into the saw's
            // frame; there they let it go on alone.
            float stand = Mathf.Max(carriageZ + half + 1.4f, SawyerClosest);
            Sawyers[e] = new Sawyer
            {
                Spot = placed * Matrix4x4.TRS(new Vector3(0f, -0.5f, stand), Quaternion.Euler(0f, 180f, 0f), Vector3.one),
                Fed = Mathf.Min(fed, FeedLength * 0.5f + half + 1.4f - SawyerClosest),
                Contact = carriageZ + half + 1.4f >= SawyerClosest,
            };
            if (speed <= 0f || sin <= 0f) return;
            for (int i = 0; i < 6; i++)
            {
                float life = Mathf.Repeat(time * 1.8f + i / 6f, 1f);
                Vector3 p = new Vector3(Mathf.Sin(i * 2.1f + time) * 0.15f, 0.7f - life * 1.1f, 0.12f + Mathf.Cos(i * 1.7f) * 0.1f);
                // Square specks, shrinking in a step as they fall.
                CubeFx.Add(placed.MultiplyPoint3x4(p), life < 0.5f ? 0.05f : 0.035f, Sawdust, false);
            }
        }

        static readonly Color Sawdust = Cozy.Hex(0xF0DA9C), Grain = Cozy.Hex(0xE8C770), Flour = Cozy.Hex(0xF6EFE2);

        /// <summary>The millstone at work: grain trickles from the shoe into the runner's eye and
        /// flour runs from the spout into the sack.</summary>
        static void DrawMilling(Matrix4x4 placed, float time)
        {
            for (int i = 0; i < 4; i++)
            {
                float life = Mathf.Repeat(time * 1.5f + i / 4f, 1f);
                Vector3 grain = new Vector3(Mathf.Sin(i * 1.9f) * 0.03f, 0.75f - life * 0.5f, 0.17f - life * 0.1f);
                CubeFx.Add(placed.MultiplyPoint3x4(grain), 0.04f, Grain, false);
                Vector3 flour = new Vector3(1.1f + Mathf.Sin(i * 2.3f) * 0.02f, -0.15f - life * 0.12f, Mathf.Cos(i * 1.3f) * 0.03f);
                CubeFx.Add(placed.MultiplyPoint3x4(flour), life < 0.5f ? 0.045f : 0.03f, Flour, false);
            }
        }

        /// <summary>The model of a placed object kind, or null when it has none (machines for now).</summary>
        public static string ModelOf(PartKind kind) => kind switch
        {
            PartKind.Workbench => "furniture/workbench",
            PartKind.Oven => "furniture/oven",
            PartKind.Forge => "furniture/forge",
            PartKind.Anvil => "furniture/anvil",
            PartKind.MasonBench => "furniture/masonbench",
            PartKind.TrainingDummy => "furniture/dummy",
            PartKind.ApprenticeBench => "furniture/apprenticebench",
            PartKind.VillageHearth => "furniture/villagehearth",
            PartKind.Shrine => "furniture/shrine",
            PartKind.LampPost => "furniture/lamppost",
            PartKind.Beehive => "furniture/beehive",
            PartKind.Fence => "props/fence",
            PartKind.Gate => "furniture/gate",
            PartKind.Watchtower => "furniture/watchtower",
            PartKind.Trap => "furniture/trap",
            PartKind.TrophyStand => "furniture/trophystand",
            PartKind.Statue => "furniture/statue",
            PartKind.Fountain => "furniture/fountain",
            PartKind.Loom => "furniture/loom",
            PartKind.Kiln => "furniture/kiln",
            // Until its own model is made, the smelter borrows the kiln's (a domed stone furnace).
            PartKind.Smelter => VoxArt.Has("furniture/smelter") ? "furniture/smelter" : "furniture/kiln",
            PartKind.Vase => "furniture/vase_big",
            PartKind.ClothBanner => "furniture/clothbanner",
            PartKind.Bed => "furniture/bed",
            PartKind.Table => "furniture/table",
            PartKind.Chair => "furniture/chair",
            PartKind.Chest => "furniture/chest",
            PartKind.Crate => "furniture/crate",
            PartKind.Strongbox => "furniture/strongbox",
            PartKind.Rug => "furniture/rug",
            PartKind.FlowerPot => "furniture/flowerpot",
            PartKind.Lamp => "furniture/lamp",
            PartKind.MarketStall => "furniture/stall",
            _ => null,
        };

        protected override void OnUpdate()
        {
            if (!VoxArt.Ready) return;
            EntityManager em = EntityManager;
            float time = (float)SystemAPI.Time.ElapsedTime, dt = SystemAPI.Time.DeltaTime;
            // Stations someone is working at right now (crafting there, hands busy).
            _worked.Clear();
            _sleepers.Clear();
            _walkers.Clear();
            using (var vq = em.CreateEntityQuery(typeof(Hearth.Village.VillagerTask), typeof(Hearth.Village.VillagerBody)))
            using (var villagers = vq.ToEntityArray(Allocator.Temp))
                foreach (Entity v in villagers)
                {
                    _walkers.Add(em.GetComponentData<Hearth.Village.VillagerBody>(v).Position);
                    var task = em.GetComponentData<Hearth.Village.VillagerTask>(v);
                    if (task.Kind == Hearth.Village.TaskKind.Craft && task.Entity != Entity.Null && em.GetComponentData<Hearth.Village.VillagerBody>(v).Working)
                        _worked.Add(task.Entity);
                    if ((task.Kind == Hearth.Village.TaskKind.Sleep || task.Kind == Hearth.Village.TaskKind.Visit) && task.Entity != Entity.Null && em.GetComponentData<Hearth.Village.VillagerBody>(v).Sleeping)
                        _sleepers.Add(task.Entity);
                }
            using NativeArray<Entity> parts = _parts.ToEntityArray(Allocator.Temp);
            IndexFootprints(em, parts);
            foreach (Entity e in parts)
            {
                MechanicalPart part = em.GetComponentData<MechanicalPart>(e);
                if (part.Anchor.y > ViewSlice.Level) continue;
                // Doors and windows go with the walls the building view takes down.
                if (BuildingView.Active && (part.Kind == PartKind.Door || part.Kind == PartKind.Window)
                    && (BuildingView.Hides(part.Anchor) || BuildingView.Hides(part.Anchor + new int3(0, 1, 0)) || BuildingView.Hides(part.Anchor + new int3(0, 2, 0)))) continue;
                ClipProbe.Owner = $"{part.Kind}#{e.Index}";
                if (MachineOf(part.Kind, out Machine machine))
                {
                    DrawMachine(em, e, part, machine, MechanicsSystem.IsBuilt(em, e), _worked.Contains(e) || ShowWork, time, dt);
                    continue;
                }
                if (part.Kind == PartKind.Window)
                {
                    DrawWindow(em, e, part, dt);
                    continue;
                }
                if (part.Kind == PartKind.Door)
                {
                    DrawDoor(em, e, part, MechanicsSystem.IsBuilt(em, e), dt);
                    continue;
                }
                string model = ModelOf(part.Kind);
                if (model == null) continue;
                bool rug = part.Kind == PartKind.Rug;
                if (rug) model = RugModel(em, part.Anchor);
                bool joined = false;
                if (part.Kind == PartKind.Fence) model = FenceModel(em, part.Anchor, model, out joined);
                Matrix4x4 at = Matrix4x4.TRS(
                    new Vector3(part.Anchor.x + 0.5f, part.Anchor.y + VoxMesher.VoxelSize * 0.5f, part.Anchor.z + 0.5f),
                    rug || joined ? Quaternion.identity : (Quaternion)Directions.Rotation(part.Orientation), Vector3.one);
                Mesh mesh = VoxArt.Mesh(model);
                string lidModel = LidOf(part.Kind);
                if (!MechanicsSystem.IsBuilt(em, e))
                {
                    VoxArt.DrawGhost(mesh, at);
                    if (lidModel != null) VoxArt.DrawGhost(VoxArt.Mesh(lidModel), at);
                    continue;
                }
                if (part.Kind == PartKind.ClothBanner && VoxArt.Has(BannerPole) && VoxArt.Has(BannerCloth))
                {
                    // The pole stays; out in the open the cloth swings out from it with the wind,
                    // about the crossbar it hangs from (never back into the pole). Under a roof it hangs still.
                    VoxArt.Draw(BannerPole, at);
                    float swing = Outdoors(em, e, part.Anchor + new int3(0, 2, 0), time) ? ClothSwing(at, part.Anchor) : 0f;
                    VoxArt.Draw(BannerCloth, swing <= 0f ? at
                        : at * Matrix4x4.Translate(CrossBar) * Matrix4x4.Rotate(Quaternion.Euler(-swing, 0f, 0f)) * Matrix4x4.Translate(-CrossBar));
                    continue;
                }
                VoxArt.Draw(mesh, at);
                if (lidModel != null)
                {
                    // The lid swings open about its back edge while someone puts things in or
                    // takes them out (ContainerUse), and shuts again after, never snapping.
                    float open = _lids.TryGetValue(e, out float was) ? was : 0f;
                    open = Mathf.MoveTowards(open, Hearth.Village.ContainerUse.InUse(e) ? 1f : 0f, dt * 3f);
                    _lids[e] = open;
                    float angle = Mathf.SmoothStep(0f, 1f, open) * 80f;
                    VoxArt.Draw(lidModel, open <= 0f ? at
                        : at * Matrix4x4.Translate(LidHinge) * Matrix4x4.Rotate(Quaternion.Euler(-angle, 0f, 0f)) * Matrix4x4.Translate(-LidHinge));
                }
                if (part.Kind == PartKind.MarketStall)
                    // A shelf on each side the player closed, turned about the stall's middle to that side.
                    foreach (byte side in Hearth.Village.Stalls.Sides)
                        if (Hearth.Village.Stalls.HasShelf(part, side))
                            VoxArt.Draw("furniture/stall_shelf", at * Matrix4x4.Translate(StallMiddle)
                                * Matrix4x4.Rotate((Quaternion)Directions.Rotation(side)) * Matrix4x4.Translate(-StallMiddle));
                if (part.Kind == PartKind.Bed)
                {
                    VoxArt.Draw(_sleepers.Contains(e) ? "furniture/bed_blanket" : "furniture/bed_pillow", at); // tucked in, or made
                    if (Hearth.Village.Colds.IsInfirmary(em, e)) VoxArt.Draw("furniture/bed_cross", at); // the infirmary's green cross
                }
                if (part.Kind == PartKind.Strongbox)
                {
                    // Coin piles on its flat lid as the treasury grows (none, then one, two, three).
                    int coins = 0;
                    using (var tq = em.CreateEntityQuery(typeof(Hearth.Village.Treasury)))
                        if (!tq.IsEmpty) coins = tq.GetSingleton<Hearth.Village.Treasury>().Coins;
                    int piles = Hearth.Village.StackLayout.CoinPiles(coins);
                    for (int i = 0; i < piles; i++)
                        VoxArt.Draw("furniture/coins", at * Matrix4x4.Translate(new Vector3(-0.1f + (i - (piles - 1) * 0.5f) * 0.22f, 0.9f, -0.1f)));
                }
                int seed = part.Anchor.x * 31 + part.Anchor.z * 17 + part.Anchor.y;
                float top = mesh != null ? mesh.bounds.max.y : 1f;
                if (part.Kind == PartKind.Oven)
                {
                    // A fire of glowing cubes in its mouth (low on its +x side), smoke from the flue in its top.
                    CubeFx.Fire(at.MultiplyPoint3x4(new Vector3(1.0f, 0.88f, 0.75f)), 0.3f, time, seed, 10, 5);
                    CubeFx.Smoke(at.MultiplyPoint3x4(new Vector3(0.45f, top, 0.45f)), time, seed, 0.5f, 5);
                }
                else if (part.Kind == PartKind.VillageHearth)
                    // The fire of glowing cubes over the logs in its pit (the middle of its two by two).
                    CubeFx.Fire(at.MultiplyPoint3x4(new Vector3(0.5f, 0.12f, 0.5f)), 1.2f, time, seed);
                else if (part.Kind == PartKind.Fountain)
                    FountainSpray(at, time, seed);
                else if (part.Kind == PartKind.Forge)
                {
                    // Lit only while the smith works at it (heating or quenching the metal for the
                    // anvil, Smithing): a fire of glowing cubes in the pit (the middle of its three
                    // by three), sparks off it and smoke from both chimneys.
                    if (_worked.Contains(e) || ShowWork || Hearth.Village.Smithing.IsLit(e))
                    {
                        CubeFx.Fire(at.MultiplyPoint3x4(new Vector3(1f, 0.86f, 1f)), 0.9f, time, seed, 20, 12);
                        CubeFx.Sparks(at.MultiplyPoint3x4(new Vector3(1f, 1.1f, 1f)), time, seed, 6);
                        CubeFx.Smoke(at.MultiplyPoint3x4(new Vector3(0.6f, 4f, 0.9f)), time, seed, 0.5f, 5);
                        CubeFx.Smoke(at.MultiplyPoint3x4(new Vector3(1.4f, 4f, 0.9f)), time, seed + 1, 0.5f, 5);
                    }
                }
                else if (part.Kind == PartKind.Kiln)
                {
                    // Always kept lit: smoke from its chimney (the middle of its two by two); a fire
                    // in its mouth, low on the front, while the potter fires it.
                    CubeFx.Smoke(at.MultiplyPoint3x4(new Vector3(0.45f, top, 0.45f)), time, seed, 0.7f, 6);
                    if (_worked.Contains(e) || ShowWork)
                        CubeFx.Fire(at.MultiplyPoint3x4(new Vector3(0.45f, 0.25f, 1.05f)), 0.35f, time, seed, 10, 5);
                }
                else if (part.Kind == PartKind.Smelter)
                {
                    // Smelting: a fire in its mouth (low on the front) and thick smoke from the top.
                    if (_worked.Contains(e) || ShowWork)
                    {
                        CubeFx.Fire(at.MultiplyPoint3x4(new Vector3(0.45f, 0.3f, 1.05f)), 0.45f, time, seed, 14, 8);
                        CubeFx.Smoke(at.MultiplyPoint3x4(new Vector3(0.45f, top, 0.45f)), time, seed, 0.9f, 7);
                    }
                    else CubeFx.Smoke(at.MultiplyPoint3x4(new Vector3(0.45f, top, 0.45f)), time, seed, 0.25f, 4);
                }
            }
            ClipProbe.Owner = "other";
            CubeFx.Flush();
        }

        static readonly Color WaterBlue = new Color32(0x5D, 0xA9, 0xD6, 255), WaterLight = new Color32(0x9B, 0xD3, 0xEE, 255);

        static float Hash(int seed, int i) => Mathf.Repeat(Mathf.Sin(seed * 12.9898f + i * 78.233f) * 43758.5453f, 1f);

        /// <summary>
        /// The fountain's jet: cubes of water thrown up from the spout on top of its column
        /// (near eight blocks up, in the middle of its seven by seven), spreading a little and falling
        /// back into the top bowl, the lighter ones catching the light. Squares only, in steps.
        /// </summary>
        static void FountainSpray(Matrix4x4 at, float time, int seed)
        {
            Vector3 spout = at.MultiplyPoint3x4(new Vector3(3f, 7.7f, 3f));
            const int drops = 28;
            for (int i = 0; i < drops; i++)
            {
                float period = 1.1f + 0.4f * Hash(seed, i);
                float life = Mathf.Repeat(time / period + Hash(seed + 7, i), 1f);
                float angle = Hash(seed + 3, i) * Mathf.PI * 2f;
                float reach = 0.15f + 0.45f * Hash(seed + 5, i);
                float rise = 0.9f + 0.6f * Hash(seed + 11, i);
                // Up and out, then down: a parabola that lands back in the top bowl.
                Vector3 p = spout + new Vector3(Mathf.Cos(angle) * reach * life, rise * (4f * life * (1f - life)) - 0.25f * life, Mathf.Sin(angle) * reach * life);
                float size = Mathf.Round(Mathf.Lerp(0.12f, 0.07f, life) / 0.02f) * 0.02f;
                CubeFx.Add(p, size, i % 3 == 0 ? WaterLight : WaterBlue, false);
            }
        }
    }
}
