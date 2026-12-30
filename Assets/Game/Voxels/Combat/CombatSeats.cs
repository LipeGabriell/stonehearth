using System.Runtime.InteropServices;
using Hearth.Voxels;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace Hearth.Fighting
{
    /// <summary>O lugar de alguém em volta de quem ele enfrenta: o ângulo e a volta (0: encostado, batendo; as outras: esperando a vez).</summary>
    public struct Seat
    {
        public int Target;
        public float Angle;
        public byte Ring;
        [MarshalAs(UnmanagedType.U1)] public bool Has;
        /// <summary>Quando procura de novo um lugar melhor (relógio das fichas).</summary>
        public double NextTry;
        /// <summary>Onde fica, neste quadro.</summary>
        public float3 At;
    }

    /// <summary>Um corpo que ocupa chão, para quem escolhe lugar.</summary>
    public struct SeatBody
    {
        public int Id;
        public float3 At;
        public float Heading;
        public BodyShape Shape;
        [MarshalAs(UnmanagedType.U1)] public bool Out;
    }

    /// <summary>
    /// Os lugares em volta de um inimigo (BASE-5, seção 6): cada um encosta nele por um lado, de frente, e
    /// ninguém fica dentro de ninguém. Sem lugar encostado, espera na volta de fora, já do seu lado. O lugar
    /// é um ângulo: acompanha o inimigo que anda. Quem tem um lado a tomar (a frente, o flanco) procura a partir dele.
    /// </summary>
    public static class CombatSeats
    {
        public const int Around = 24, Rings = 4;
        /// <summary>A folga entre os corpos, e de uma volta à outra.</summary>
        public const float Touch = 0.04f, RingGap = 0.18f;
        const double RetryEvery = 0.3;

        static float2 Direction(float angle) { math.sincos(angle, out float s, out float c); return new float2(s, c); }

        static bool Free(ref CombatGround ground, int me, in BodyShape shape, in SeatBody target, float angle, int ring, NativeArray<SeatBody> bodies, out float3 at)
        {
            float2 u = Direction(angle);
            float r = CombatBodies.Contact(shape, target.Shape, target.Heading, u) + Touch + ring * (2f * shape.Front + RingGap);
            float2 xz = target.At.xz + u * r;
            at = new float3(xz.x, target.At.y, xz.y);
            if (!ground.Stand((int2)math.floor(xz), (int)math.floor(target.At.y + 0.01f), ring == 0 ? 1 : 2, out int3 feet)) return false;
            at.y = feet.y;
            float heading = angle + math.PI; // de frente para ele
            for (int i = 0; i < bodies.Length; i++)
            {
                SeatBody b = bodies[i];
                if (b.Out || b.Id == me || math.abs(b.At.y - at.y) > BodySpace.Tall) continue;
                float reach = shape.Most + b.Shape.Most;
                if (math.distancesq(b.At.xz, xz) > reach * reach) continue;
                if (CombatBodies.Gap(xz, heading, shape, b.At.xz, b.Heading, b.Shape) < -0.02f) return false;
            }
            return ground.Sees(at, target.At);
        }

        /// <summary>
        /// Acha (ou confirma) o lugar de um. Os corpos da lista são os dos outros: quem já tem lugar está nela
        /// no lugar dele, e não onde ainda anda.
        /// </summary>
        public static void Find(ref CombatGround ground, int me, float3 at, in BodyShape shape, in SeatBody target, NativeArray<SeatBody> bodies, double now, ref Seat seat, float side = float.NaN)
        {
            bool same = seat.Has && seat.Target == target.Id;
            float3 spot;
            if (same && Free(ref ground, me, shape, target, seat.Angle, seat.Ring, bodies, out spot))
            {
                seat.At = spot;
                if (seat.Ring == 0 || (now < seat.NextTry && seat.NextTry < now + 10.0)) return;
            }
            else if (same && now < seat.NextTry && seat.NextTry < now + 10.0) { seat.Has = false; return; }
            seat.Has = false;
            seat.Target = target.Id;
            seat.NextTry = now + RetryEvery * (0.75 + 0.5 * (me & 7) / 8.0);
            float2 from = at.xz - target.At.xz;
            float mine = !math.isnan(side) ? side : math.lengthsq(from) > 1e-4f ? math.atan2(from.x, from.y) : (me % Around) * (2f * math.PI / Around);
            for (int ring = 0; ring < Rings; ring++)
            for (int k = 0; k < (ring == 0 ? 2 * Around : Around); k++)
            {
                // Do lado em que está para os outros: 0, +1, −1, +2, −2...
                // Encostado, de passo miúdo: cada um se ajeita rente ao vizinho, e cabe mais um.
                float angle = mine + ((k & 1) == 1 ? 1 : -1) * ((k + 1) / 2) * (2f * math.PI / (ring == 0 ? 2 * Around : Around));
                if (!Free(ref ground, me, shape, target, angle, ring, bodies, out spot)) continue;
                seat.Has = true;
                seat.Angle = angle;
                seat.Ring = (byte)ring;
                seat.At = spot;
                return;
            }
        }
    }

    /// <summary>Alguém que procura lugar.</summary>
    public struct Seeker
    {
        public int Id, Body, Target;
        public float3 At;
        public Seat Seat;
        /// <summary>O lado que a tática lhe deu (NaN: o mais perto).</summary>
        public float Side;
    }

    /// <summary>Os lugares de uma leva, um de cada vez, na ordem dada (a do id): primeiro quem já tem confirma o seu.</summary>
    [BurstCompile]
    public struct SeatsJob : IJob
    {
        public NativeList<Seeker> Seekers;
        public NativeList<SeatBody> Bodies;
        [ReadOnly] public VoxelReader.JobView Terrain;
        [MarshalAs(UnmanagedType.U1)] public bool Flat;
        public double Now;

        public void Execute()
        {
            var ground = new CombatGround { Flat = Flat, World = Flat ? default : Terrain.Open() };
            NativeArray<SeatBody> bodies = Bodies.AsArray();
            // Quem procura não ocupa o chão em que ainda anda: ocupa o lugar dele.
            for (int i = 0; i < Seekers.Length; i++)
            {
                Seeker s = Seekers[i];
                SeatBody b = bodies[s.Body];
                if (s.Seat.Has && s.Seat.Target == bodies[s.Target].Id) { b.At = s.Seat.At; b.Heading = s.Seat.Angle + math.PI; }
                else b.Out = true;
                bodies[s.Body] = b;
            }
            for (int pass = 0; pass < 2; pass++)
                for (int i = 0; i < Seekers.Length; i++)
                {
                    Seeker s = Seekers[i];
                    bool had = !bodies[s.Body].Out;
                    if (pass == 0 ? !had : had) continue;
                    SeatBody b = bodies[s.Body];
                    CombatSeats.Find(ref ground, s.Id, s.At, b.Shape, bodies[s.Target], bodies, Now, ref s.Seat, s.Side);
                    Seekers[i] = s;
                    b.Out = !s.Seat.Has;
                    if (s.Seat.Has) { b.At = s.Seat.At; b.Heading = s.Seat.Angle + math.PI; }
                    bodies[s.Body] = b;
                }
        }
    }
}
