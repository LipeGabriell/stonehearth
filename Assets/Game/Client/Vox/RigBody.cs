using System;
using Unity.Mathematics;

namespace Hearth.Client
{
    /// <summary>Um osso: leva um ponto do modelo em repouso (voxels, o referencial das prévias de
    /// Tools/voxart) ao lugar dele na pose. As contas são as das prévias (around, chain, joint).</summary>
    public struct Bone
    {
        public float3x3 R;
        public float3 O;

        public Bone(float3x3 r, float3 o) { R = r; O = o; }

        public static readonly Bone Identity = new Bone(float3x3.identity, float3.zero);

        public float3 At(float3 p) => math.mul(R, p) + O;

        public static float3x3 X(float degrees)
        {
            math.sincos(math.radians(degrees), out float s, out float c);
            return new float3x3(1f, 0f, 0f, 0f, c, -s, 0f, s, c);
        }

        public static float3x3 Y(float degrees)
        {
            math.sincos(math.radians(degrees), out float s, out float c);
            return new float3x3(c, 0f, s, 0f, 1f, 0f, -s, 0f, c);
        }

        public static float3x3 Z(float degrees)
        {
            math.sincos(math.radians(degrees), out float s, out float c);
            return new float3x3(c, -s, 0f, s, c, 0f, 0f, 0f, 1f);
        }

        /// <summary>Vira, inclina e tomba, nesta ordem: Y · X · Z.</summary>
        public static float3x3 Turn(float x, float y = 0f, float z = 0f) => math.mul(Y(y), math.mul(X(x), Z(z)));

        /// <summary>Gira em volta de um ponto (e leva o ponto a `to`, se dado).</summary>
        public static Bone Around(float3 pivot, float3x3 r) => new Bone(r, pivot - math.mul(r, pivot));
        public static Bone Around(float3 pivot, float3x3 r, float3 to) => new Bone(r, to - math.mul(r, pivot));

        /// <summary>O osso `child` preso neste.</summary>
        public Bone Then(Bone child) => new Bone(math.mul(R, child.R), O + math.mul(R, child.O));
    }

    /// <summary>As curvas das prévias aprovadas (phase, pulse, bell, line).</summary>
    public static class Curve
    {
        public static float Smooth(float t, float a, float b)
        {
            float x = math.saturate((t - a) / (b - a));
            return x * x * (3f - 2f * x);
        }

        public static float Line(float t, float a, float b) => math.saturate((t - a) / (b - a));

        /// <summary>Sobe de a até b, desce de c até d.</summary>
        public static float Wave(float t, float a, float b, float c, float d) => Smooth(t, a, b) * (1f - Smooth(t, c, d));

        public static float Bell(float t, float mid, float width)
        {
            float x = (t - mid) / width;
            return math.exp(-x * x);
        }

        /// <summary>O seno de um relógio longo: a volta é tirada em double (um float de horas de jogo já treme).</summary>
        public static float Sin(double t, float rate, float phase = 0f)
        {
            double turn = t * rate / (2.0 * math.PI_DBL);
            return math.sin((float)((turn - math.floor(turn)) * 2.0 * math.PI_DBL) + phase);
        }
    }

    /// <summary>
    /// Um corpo inteiro com juntas macias (Resources/Vox/rigs, feito por Tools/voxart/rigs.py): cada canto de
    /// face tem até quatro ossos. O pedaço rígido das prévias que giraria para dentro do vizinho vira uma
    /// passagem de alguns voxels, que aperta ou estica e não atravessa.
    /// </summary>
    public sealed class RigBody
    {
        public int Bones;
        /// <summary>Quatro por face, em voxels.</summary>
        public float3[] Corners;
        public byte[] Direction, Color, Other, Shade;
        public Weights4[] Weights;
        /// <summary>As células cheias (só nas formas do Druida): x, y, z e a cor.</summary>
        public int4[] Cells;

        public struct Weights4 : IEquatable<Weights4>
        {
            public byte B0, B1, B2, B3, W0, W1, W2, W3;
            public bool Equals(Weights4 o) => B0 == o.B0 && B1 == o.B1 && B2 == o.B2 && B3 == o.B3 && W0 == o.W0 && W1 == o.W1 && W2 == o.W2 && W3 == o.W3;
            public override int GetHashCode() => (B0 | B1 << 8 | B2 << 16 | B3 << 24) * 397 ^ (W0 | W1 << 8 | W2 << 16 | W3 << 24);
        }

        public int Faces => Direction.Length;

        public static RigBody Read(byte[] data)
        {
            if (data.Length < 13 || data[0] != 'R' || data[1] != 'I' || data[2] != 'G' || data[3] != '1') throw new FormatException("Não é um corpo de Tools/voxart/rigs.py.");
            int faces = BitConverter.ToInt32(data, 5), cells = BitConverter.ToInt32(data, 9), at = 13;
            var rig = new RigBody
            {
                Bones = data[4], Corners = new float3[faces * 4], Weights = new Weights4[faces * 4],
                Direction = new byte[faces], Color = new byte[faces], Other = new byte[faces], Shade = new byte[faces], Cells = new int4[cells],
            };
            for (int f = 0; f < faces; f++)
            {
                for (int k = 0; k < 4; k++, at += 3)
                    rig.Corners[f * 4 + k] = new float3((sbyte)data[at], (sbyte)data[at + 1], (sbyte)data[at + 2]) * 0.5f;
                rig.Direction[f] = data[at++];
                rig.Color[f] = data[at++];
                rig.Other[f] = data[at++];
                rig.Shade[f] = data[at++];
                for (int k = 0; k < 4; k++, at += 8)
                    rig.Weights[f * 4 + k] = new Weights4
                    {
                        B0 = data[at], B1 = data[at + 1], B2 = data[at + 2], B3 = data[at + 3],
                        W0 = data[at + 4], W1 = data[at + 5], W2 = data[at + 6], W3 = data[at + 7],
                    };
            }
            for (int c = 0; c < cells; c++, at += 4)
                rig.Cells[c] = new int4((sbyte)data[at], (sbyte)data[at + 1], (sbyte)data[at + 2], data[at + 3]);
            return rig;
        }

        public static float3 Normal(byte direction)
        {
            float3 n = float3.zero;
            n[direction >> 1] = (direction & 1) == 0 ? 1f : -1f;
            return n;
        }

        /// <summary>Um canto na pose (para as provas; o desenho faz a mesma conta em Burst).</summary>
        public float3 Pose(int corner, Bone[] bones)
        {
            Weights4 w = Weights[corner];
            float3 p = Corners[corner];
            return (bones[w.B0].At(p) * w.W0 + bones[w.B1].At(p) * w.W1 + bones[w.B2].At(p) * w.W2 + bones[w.B3].At(p) * w.W3) / 255f;
        }
    }
}
