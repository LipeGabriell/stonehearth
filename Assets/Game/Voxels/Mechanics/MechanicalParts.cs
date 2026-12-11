using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels.Mechanics
{
    public enum PartKind : byte
    {
        /// <summary>Horizontal axle, one voxel; any of the eight orientations (diagonals reach the next diagonal voxel).</summary>
        Shaft,
        /// <summary>Vertical axle, one voxel: up and down.</summary>
        VerticalShaft,
        /// <summary>Joins axles in any direction: turns, branches and changes of level.</summary>
        Gearbox,
        /// <summary>A villager turning a crank: a small, steady source.</summary>
        HandCrank,
        /// <summary>Power from water falling through it. Axle along its local x, 5 voxels across.</summary>
        WaterWheel,
        /// <summary>Grain into flour.</summary>
        Millstone,
        /// <summary>Logs into planks.</summary>
        Sawmill,

        // Workshops and furniture: placed objects without mechanical ports.
        Workbench,
        Oven,
        Bed,
        Table,
        Chair,
    }

    /// <summary>A connection point: a voxel of the part and the direction it faces. Two parts are
    /// connected only when each has a port facing the other's port voxel; touching corners is not enough.</summary>
    public struct Port
    {
        public int3 Cell;
        public byte Direction;
    }

    /// <summary>The eight horizontal directions (45° apart, 0 = +x, 2 = +z) plus up and down.</summary>
    public static class Directions
    {
        public const byte Up = 8;
        public const byte Down = 9;

        public static int3 Offset(byte direction) => direction switch
        {
            0 => new int3(1, 0, 0),
            1 => new int3(1, 0, 1),
            2 => new int3(0, 0, 1),
            3 => new int3(-1, 0, 1),
            4 => new int3(-1, 0, 0),
            5 => new int3(-1, 0, -1),
            6 => new int3(0, 0, -1),
            7 => new int3(1, 0, -1),
            Up => new int3(0, 1, 0),
            _ => new int3(0, -1, 0),
        };

        public static byte Opposite(byte direction) =>
            direction < 8 ? (byte)((direction + 4) & 7) : direction == Up ? Down : Up;

        public static byte Rotate(byte direction, byte orientation) =>
            direction < 8 ? (byte)((direction + orientation) & 7) : direction;

        /// <summary>Rotate a local offset by a multiple of 90° (orientation 0, 2, 4, 6).</summary>
        public static int3 RotateOffset(int3 local, byte orientation)
        {
            for (int q = 0; q < (orientation >> 1 & 3); q++)
                local = new int3(-local.z, local.y, local.x);
            return local;
        }

        /// <summary>The world rotation of an orientation: local +x turns toward direction 'orientation'.</summary>
        public static quaternion Rotation(byte orientation) => quaternion.RotateY(-orientation * math.PI / 4f);
    }

    /// <summary>What a machine makes per cycle, how fast by hand and with full power, and the
    /// power it asks for while it has work. Prototype numbers (the notebook's 10 vs 30 example).</summary>
    public struct Recipe
    {
        public Item Input;
        public int InputCount;
        public Item Output;
        public int OutputCount;
        public float ManualPerMinute;
        public float PoweredPerMinute;
        public float Demand;
    }

    public static class PartCatalog
    {
        public const int WheelRadius = 2;
        /// <summary>Power a water wheel keeps from the water falling through it.</summary>
        public const float WheelEfficiency = 0.7f;
        public const float WheelCapacity = 12f;
        public const float CrankPower = 2f;

        public static string Name(PartKind kind) => kind switch
        {
            PartKind.Shaft => "eixo",
            PartKind.VerticalShaft => "eixo vertical",
            PartKind.Gearbox => "caixa de engrenagem",
            PartKind.HandCrank => "manivela",
            PartKind.WaterWheel => "roda d'água",
            PartKind.Millstone => "moinho",
            PartKind.Sawmill => "serraria",
            PartKind.Workbench => "bancada",
            PartKind.Oven => "forno",
            PartKind.Bed => "cama",
            PartKind.Table => "mesa",
            _ => "cadeira",
        };

        /// <summary>Placed objects that take part in mechanical networks.</summary>
        public static bool IsMechanical(PartKind kind) => kind <= PartKind.Sawmill;

        /// <summary>Parts of one voxel can turn in 45° steps; bigger ones only in 90° steps.</summary>
        public static bool AllowsDiagonal(PartKind kind) =>
            kind == PartKind.Shaft || kind == PartKind.Gearbox || kind == PartKind.HandCrank;

        public static bool IsSource(PartKind kind) => kind == PartKind.HandCrank || kind == PartKind.WaterWheel;

        public static bool IsMachine(PartKind kind) => kind == PartKind.Millstone || kind == PartKind.Sawmill;

        public static Recipe RecipeOf(PartKind kind) => kind == PartKind.Millstone
            ? new Recipe { Input = Item.Grain, InputCount = 1, Output = Item.Flour, OutputCount = 1, ManualPerMinute = 10, PoweredPerMinute = 30, Demand = 4 }
            : new Recipe { Input = Item.Log, InputCount = 1, Output = Item.Plank, OutputCount = 4, ManualPerMinute = 10, PoweredPerMinute = 30, Demand = 6 };

        static void LocalFootprint(PartKind kind, NativeList<int3> cells)
        {
            switch (kind)
            {
                case PartKind.WaterWheel:
                    for (int y = -WheelRadius; y <= WheelRadius; y++)
                    for (int z = -WheelRadius; z <= WheelRadius; z++)
                        if (y * y + z * z <= WheelRadius * WheelRadius + 1)
                            cells.Add(new int3(0, y, z));
                    break;
                case PartKind.Millstone:
                    for (int y = 0; y <= 1; y++)
                    for (int z = -1; z <= 1; z++)
                    for (int x = -1; x <= 1; x++)
                        cells.Add(new int3(x, y, z));
                    break;
                case PartKind.Sawmill:
                    for (int y = 0; y <= 1; y++)
                    for (int z = -2; z <= 2; z++)
                    for (int x = -1; x <= 1; x++)
                        cells.Add(new int3(x, y, z));
                    break;
                case PartKind.Bed:
                    cells.Add(int3.zero);
                    cells.Add(new int3(1, 0, 0));
                    break;
                default:
                    cells.Add(int3.zero);
                    break;
            }
        }

        static void LocalPorts(PartKind kind, NativeList<Port> ports)
        {
            switch (kind)
            {
                case PartKind.Shaft:
                case PartKind.WaterWheel:
                    ports.Add(new Port { Cell = int3.zero, Direction = 0 });
                    ports.Add(new Port { Cell = int3.zero, Direction = 4 });
                    break;
                case PartKind.VerticalShaft:
                    ports.Add(new Port { Cell = int3.zero, Direction = Directions.Up });
                    ports.Add(new Port { Cell = int3.zero, Direction = Directions.Down });
                    break;
                case PartKind.Gearbox:
                    for (byte d = 0; d < 10; d++)
                        ports.Add(new Port { Cell = int3.zero, Direction = d });
                    break;
                case PartKind.HandCrank:
                    ports.Add(new Port { Cell = int3.zero, Direction = 0 });
                    break;
                case PartKind.Millstone:
                case PartKind.Sawmill: // the drive axle comes in at the middle of the -x side
                    ports.Add(new Port { Cell = new int3(-1, 0, 0), Direction = 4 });
                    break;
                default: // furniture and workshops have no ports
                    break;
            }
        }

        public static void Footprint(PartKind kind, int3 anchor, byte orientation, NativeList<int3> cells)
        {
            int start = cells.Length;
            LocalFootprint(kind, cells);
            for (int i = start; i < cells.Length; i++)
                cells[i] = anchor + Directions.RotateOffset(cells[i], orientation);
        }

        public static void Ports(PartKind kind, int3 anchor, byte orientation, NativeList<Port> ports)
        {
            int start = ports.Length;
            LocalPorts(kind, ports);
            for (int i = start; i < ports.Length; i++)
            {
                Port p = ports[i];
                ports[i] = new Port
                {
                    Cell = anchor + Directions.RotateOffset(p.Cell, orientation),
                    Direction = Directions.Rotate(p.Direction, orientation),
                };
            }
        }
    }

    /// <summary>A placed mechanical part. Parts are not voxels: they sit in air voxels the
    /// occupancy map reserves, and water passes through them.</summary>
    public struct MechanicalPart : IComponentData
    {
        public PartKind Kind;
        public int3 Anchor;
        /// <summary>0..7, in 45° steps; 0 has the part's local +x along world +x.</summary>
        public byte Orientation;
        /// <summary>Index into MechanicsState.Networks, rebuilt when parts change.</summary>
        public int Network;
    }

    /// <summary>A part that puts power into its network.</summary>
    public struct PowerSource : IComponentData
    {
        public float Capacity;
        public float Output;
    }

    /// <summary>Water wheel bookkeeping: how much falling water it has seen.</summary>
    public struct WaterWheel : IComponentData
    {
        public long LastWaterStep;
        /// <summary>Power from the falling water before the wheel's cap, smoothed over a second or two.</summary>
        public float Smoothed;
    }

    public enum MachineStatus : byte
    {
        NoInput,
        /// <summary>Working at the manual rate: no power reaches it.</summary>
        Manual,
        PartlyPowered,
        Powered,
    }

    /// <summary>A machine on a recipe. Power raises its rate from manual toward powered; a
    /// villager is assumed to be operating it (there are no villagers yet).</summary>
    public struct Machine : IComponentData
    {
        public Recipe Recipe;
        public int Input;
        public float Progress;
        public int Produced;
        public bool HasWork;
        public float Satisfaction;
        public float RatePerMinute;
        public MachineStatus Status;
    }

    public struct NetworkInfo
    {
        public int Parts;
        public float Supply;
        public float Demand;
        /// <summary>Share of the demand the supply covers, 0..1.</summary>
        public float Satisfaction;
        /// <summary>Visual rotation speed, radians per second, and the current angle.</summary>
        public float Speed;
        public float Angle;
    }

    /// <summary>Mechanical parts in the world, owned by MechanicsSystem.</summary>
    public struct MechanicsState : IComponentData
    {
        /// <summary>Voxel to the part that occupies it.</summary>
        public NativeHashMap<int3, Entity> Occupancy;
        public NativeList<NetworkInfo> Networks;
        /// <summary>Set when parts are placed or removed: connectivity is rebuilt only then.</summary>
        public bool Dirty;
    }
}
