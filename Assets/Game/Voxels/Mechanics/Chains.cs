using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels.Mechanics
{
    /// <summary>An iron chain laid round two sprockets (by their anchors): their axles turn
    /// together, one network. On the mechanics state's entity; saved.</summary>
    [InternalBufferCapacity(4)]
    public struct ChainLink : IBufferElementData
    {
        public int3 A;
        public int3 B;
    }

    public enum ChainError : byte { None, NotSprockets, Same, NotParallel, NotInLine, TooFar, Blocked, AlreadyChained, NoChain }

    /// <summary>
    /// Chain drives, as before electricity: a sprocket sits on an axle (it is a piece of the axle,
    /// like a shaft), and an iron chain laid round two of them makes their axles turn together, so
    /// power goes across a gap with nothing in between. The two axles must be parallel and the
    /// sprockets in one plane across them (the loop runs in that plane), at most Reach blocks
    /// apart, with nothing solid in the way. A chain is an item the smith forges; laying it takes
    /// one from the stock, and when a sprocket is taken away its chain drops beside it.
    /// </summary>
    public static class Chains
    {
        /// <summary>Blocks between two sprockets at most.</summary>
        public const int Reach = 8;
        /// <summary>Where the chain runs round a sprocket, in blocks from its axle (the art's 4.6 voxels).</summary>
        public const float Radius = 0.46f;

        static Entity StateEntity(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(MechanicsState));
            return q.IsEmpty ? Entity.Null : q.GetSingletonEntity();
        }

        /// <summary>The chains laid (empty when there is no mechanics state).</summary>
        public static DynamicBuffer<ChainLink> Of(EntityManager em)
        {
            Entity state = StateEntity(em);
            if (!em.HasBuffer<ChainLink>(state)) em.AddBuffer<ChainLink>(state);
            return em.GetBuffer<ChainLink>(state);
        }

        static bool Any(EntityManager em, out DynamicBuffer<ChainLink> links)
        {
            links = default;
            Entity state = StateEntity(em);
            if (state == Entity.Null || !em.HasBuffer<ChainLink>(state)) return false;
            links = em.GetBuffer<ChainLink>(state);
            return links.Length > 0;
        }

        /// <summary>The world axis a sprocket's axle runs along (+x or +z).</summary>
        public static int3 Axis(byte orientation) => (orientation & 2) == 0 ? new int3(1, 0, 0) : new int3(0, 0, 1);

        /// <summary>The sprocket chained to the one at this anchor, if any.</summary>
        public static bool Partner(EntityManager em, int3 anchor, out int3 other)
        {
            other = default;
            if (!Any(em, out DynamicBuffer<ChainLink> links)) return false;
            foreach (ChainLink l in links)
            {
                if (l.A.Equals(anchor)) { other = l.B; return true; }
                if (l.B.Equals(anchor)) { other = l.A; return true; }
            }
            return false;
        }

        /// <summary>Can a chain go round these two sprockets?</summary>
        public static ChainError Check(EntityManager em, Entity a, Entity b)
        {
            if (a == b) return ChainError.Same;
            if (!em.Exists(a) || !em.Exists(b) || !em.HasComponent<MechanicalPart>(a) || !em.HasComponent<MechanicalPart>(b))
                return ChainError.NotSprockets;
            MechanicalPart pa = em.GetComponentData<MechanicalPart>(a), pb = em.GetComponentData<MechanicalPart>(b);
            if (pa.Kind != PartKind.ChainSprocket || pb.Kind != PartKind.ChainSprocket) return ChainError.NotSprockets;
            if (Partner(em, pa.Anchor, out _) || Partner(em, pb.Anchor, out _)) return ChainError.AlreadyChained;
            int3 axis = Axis(pa.Orientation);
            if (!axis.Equals(Axis(pb.Orientation))) return ChainError.NotParallel;
            // In one plane across the axles: the same x for axles along x, the same z for axles along z.
            if (math.csum((pa.Anchor - pb.Anchor) * axis) != 0) return ChainError.NotInLine;
            float apart = math.distance((float3)pa.Anchor, pb.Anchor);
            if (apart > Reach) return ChainError.TooFar;
            if (Blocked(em, pa.Anchor, pb.Anchor)) return ChainError.Blocked;
            return ChainError.None;
        }

        /// <summary>Anything solid, or another placed piece, on the straight run between two sprockets?</summary>
        static bool Blocked(EntityManager em, int3 a, int3 b)
        {
            VoxelReader w = VoxelReader.Create(em);
            NativeHashMap<int3, Entity> occupied = MechanicsApi.State(em).Occupancy;
            float3 from = (float3)a + 0.5f, to = (float3)b + 0.5f;
            int steps = (int)math.ceil(math.distance(from, to) * 4f);
            for (int i = 1; i < steps; i++)
            {
                int3 cell = (int3)math.floor(math.lerp(from, to, i / (float)steps));
                if (cell.Equals(a) || cell.Equals(b)) continue;
                if (w.IsSolid(cell) || occupied.ContainsKey(cell)) return true;
            }
            return false;
        }

        /// <summary>Lay a chain round two sprockets, taking one from the stock (takeChain), and join
        /// their networks.</summary>
        public static ChainError Link(EntityManager em, Entity a, Entity b, bool takeChain = true)
        {
            ChainError error = Check(em, a, b);
            if (error != ChainError.None) return error;
            if (takeChain && !Hearth.Village.Trade.TakeFromStock(em, Item.Chain, 1)) return ChainError.NoChain;
            Of(em).Add(new ChainLink { A = em.GetComponentData<MechanicalPart>(a).Anchor, B = em.GetComponentData<MechanicalPart>(b).Anchor });
            MarkDirty(em);
            return ChainError.None;
        }

        /// <summary>A sprocket goes: its chain comes off and drops on the ground below it (dropChain).</summary>
        public static void Unlink(EntityManager em, int3 anchor, bool dropChain)
        {
            if (!Any(em, out DynamicBuffer<ChainLink> links)) return;
            for (int i = links.Length - 1; i >= 0; i--)
            {
                if (!links[i].A.Equals(anchor) && !links[i].B.Equals(anchor)) continue;
                links.RemoveAt(i);
                if (dropChain) Hearth.Village.StockpileOps.Drop(em, Item.Chain, 1, Ground(em, anchor));
            }
            MarkDirty(em);
        }

        /// <summary>The standing cell under a place in the air (where a dropped chain lands).</summary>
        static int3 Ground(EntityManager em, int3 at)
        {
            VoxelReader w = VoxelReader.Create(em);
            int3 c = at;
            for (int i = 0; i < 48 && !w.IsSolid(c - new int3(0, 1, 0)); i++) c.y--;
            return c;
        }

        static void MarkDirty(EntityManager em)
        {
            Entity state = StateEntity(em);
            MechanicsState s = em.GetComponentData<MechanicsState>(state);
            s.Dirty = true;
            em.SetComponentData(state, s);
        }

        public static string Describe(ChainError e) => e switch
        {
            ChainError.NotSprockets => "a corrente vai de uma roda dentada a outra",
            ChainError.Same => "escolha outra roda dentada",
            ChainError.NotParallel => "os dois eixos precisam ser paralelos",
            ChainError.NotInLine => "as duas rodas precisam ficar alinhadas, na mesma linha de frente para o eixo",
            ChainError.TooFar => $"as rodas ficam a no máximo {Reach} blocos uma da outra",
            ChainError.Blocked => "há algo no caminho da corrente",
            ChainError.AlreadyChained => "essa roda já tem corrente",
            ChainError.NoChain => "falta uma corrente de ferro no estoque (o ferreiro faz na bigorna)",
            _ => "",
        };
    }
}
