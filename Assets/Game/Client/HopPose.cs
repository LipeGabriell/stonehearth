using Unity.Mathematics;

namespace Hearth.Client
{
    /// <summary>As medidas de um coelho: o adulto e os três filhotes (voxels do modelo).</summary>
    public struct HopFrame
    {
        /// <summary>Quanto do salto do adulto ele dá.</summary>
        public float Scale;
        /// <summary>A ponta da pata de trás (z), a base das orelhas e a da cabeça (y, z).</summary>
        public float Toe;
        public float2 Ears, Head;
        /// <summary>O adulto se ergue sentado; o filhote já está sentado no modelo dele.</summary>
        public bool SitsUp;

        public static readonly HopFrame Adult = new HopFrame { Scale = 1f, Toe = 5.5f, Ears = new float2(10.5f, 6f), Head = new float2(5f, 4f), SitsUp = true };
        static HopFrame Kit(float chin, float face) => new HopFrame { Scale = 0.5f, Toe = 2.5f, Ears = new float2(chin + 5.5f, face - 2.5f), Head = new float2(chin + 1f, face - 4f) };
        public static readonly HopFrame KitA = Kit(4f, 4f), KitB = Kit(2f, 5f), KitC = Kit(3f, 5f);
    }

    /// <summary>
    /// O coelho com a passada revisada e aprovada (`step` de preview_rabbit_stride.py): as patas de trás ficam no lugar
    /// enquanto empurram, ele voa, cai nas da frente e as de trás passam por fora. Tudo pela distância andada.
    /// Parado, belisca o chão e de vez em quando se senta e olha em volta.
    /// </summary>
    public struct HopPose
    {
        public const int Hip = 0, Head = 1, Ears = 2, Foot = 3, Paw = 4, Thigh = 5, Arm = 6, Bones = 7;
        /// <summary>O salto do adulto (voxels).</summary>
        const float Leap = 25f;

        public HopFrame Frame;
        public double Time;
        /// <summary>Quanto está andando (0 a 1) e quantos saltos já deu.</summary>
        public float Move, Cycle;
        /// <summary>De cabeça baixa, beliscando (0 a 1).</summary>
        public float Feed;

        public static float StrideOf(in HopFrame f) => Leap * f.Scale;

        // Instante; quadril z, y; base da cabeça z, y; ponta da pata de trás z, y e o ângulo do calcanhar; ponta da
        // pata da frente z, y; inclinação das orelhas.
        static readonly float[][] Keys =
        {
            new[] { 0f, 0f, 3.6f, 6f, 4f, 5f, 0f, 0f, 1.5f, 0f, 5f },
            new[] { .09f, 1f, 3.9f, 7f, 4.7f, 5f, 0f, 0f, 4f, 1f, 7f },
            new[] { .20f, 4f, 5.8f, 11f, 6.9f, 5f, 0f, 46f, 10f, 3.1f, 15f },
            new[] { .26f, 6f, 6.7f, 14f, 7.6f, 5f, 0f, 86f, 14f, 3.5f, 22f },
            new[] { .39f, 10f, 8f, 19f, 8f, 5.5f, 2.6f, 126f, 20f, 4.1f, 29f },
            new[] { .51f, 14f, 7.9f, 23f, 6.9f, 11.5f, 2.6f, 88f, 24f, 2.1f, 30f },
            new[] { .63f, 18f, 6.5f, 26f, 4.9f, 20f, 2f, 24f, 26.5f, 0f, 21f },
            new[] { .72f, 20f, 5.4f, 27f, 3.8f, 25f, 1.1f, 0f, 26.5f, 0f, 12f },
            new[] { .84f, 22f, 4.6f, 28f, 3.5f, 30f, 0f, 0f, 26.5f, 0f, 2f },
            new[] { .93f, 24f, 3.8f, 30f, 3.7f, 30f, 0f, 0f, 26.5f, 0f, 1f },
            new[] { 1f, 25f, 3.6f, 31f, 4f, 30f, 0f, 0f, 26.5f, 0f, 5f },
        };

        static bool Travels(int k) => k is 1 or 3 or 5 or 8;

        /// <summary>A inclinação numa chave: monótona, e zero onde a pata está apoiada (Hermite da prévia).</summary>
        static float Slope(int j, int k)
        {
            int last = Keys.Length - 1;
            if (j == 0 || j == last) return k is 1 or 3 ? (Keys[1][k] + Leap - Keys[last - 1][k]) / (1f + Keys[1][0] - Keys[last - 1][0]) : 0f;
            float v = (Keys[j][k] - Keys[j - 1][k]) / (Keys[j][0] - Keys[j - 1][0]), w = (Keys[j + 1][k] - Keys[j][k]) / (Keys[j + 1][0] - Keys[j][0]);
            return v * w > 0f ? 2f * v * w / (v + w) : 0f;
        }

        /// <summary>Um valor da passada no instante t (0 a 1), já descontado o que o corpo todo andou.</summary>
        static float At(float t, int k)
        {
            int i = 0;
            while (i < Keys.Length - 2 && t > Keys[i + 1][0]) i++;
            float a = Keys[i][k], b = Keys[i + 1][k], dt = Keys[i + 1][0] - Keys[i][0], u = (t - Keys[i][0]) / dt;
            float x = a + (b - a) * u * u * (3f - 2f * u) + dt * u * (1f - u) * ((1f - u) * Slope(i, k) - u * Slope(i + 1, k));
            return Travels(k) ? x - Leap * t : x;
        }

        public void Solve(Bone[] bones)
        {
            HopFrame f = Frame.Scale > 0f ? Frame : HopFrame.Adult;
            float t = math.frac(Cycle), still = 1f - Move, m = Move * f.Scale;
            float D(int k) => m * (At(t, k) - Keys[0][k]);
            // Uma volta de 7 s: belisca, ergue-se e olha em volta, volta a beliscar.
            float u = (float)(Time - 7.0 * math.floor(Time / 7.0));
            float up = f.SitsUp ? still * (1f - Feed) * Curve.Wave(u, 3.2f, 3.9f, 5.6f, 6.4f) : 0f;
            float look = still * (Curve.Wave(u, 3.9f, 4.3f, 4.6f, 4.9f) - Curve.Wave(u, 4.8f, 5.1f, 5.4f, 5.7f));
            float nibble = still * (1f - up) * math.max(Feed, 0.35f);
            bones[Hip] = bones[Thigh] = new Bone(float3x3.identity, new float3(0f, D(2) + 0.6f * up, D(1)));
            var head = new float3(0f, f.Head.x, f.Head.y);
            float3 lift = new float3(0f, D(4) + 2.6f * up - 1.6f * f.Scale * nibble, D(3) - 1.6f * up);
            Bone face = Bone.Around(head, Bone.Turn(13f * nibble + 1.6f * nibble * Curve.Sin(Time, 14f), 2f * look, 0f), head + lift);
            bones[Head] = face;
            float lean = Move * At(t, 10) + still * (3f * Curve.Sin(Time, 2.3f) + 4f * nibble);
            var ears = new float3(0f, f.Ears.x, f.Ears.y);
            bones[Ears] = face.Then(Bone.Around(ears, Bone.X(-lean)));
            var toe = new float3(0f, -0.5f, f.Toe);
            // Na prévia o calcanhar vira até 126 graus, uma peça solta; aqui a pele vai junto, e menos já o esconde.
            bones[Foot] = Bone.Around(toe, Bone.X(0.6f * Move * At(t, 7)), toe + new float3(0f, D(6), D(5)));
            var hand = new float3(0f, 0.62f * D(9) + 2.6f * up, D(8) + 1.5f * up);
            bones[Paw] = new Bone(float3x3.identity, hand);
            // O braço sai do peito, a três quartos do quadril à cabeça, e já vai um pouco com a mão.
            bones[Arm] = new Bone(float3x3.identity, math.lerp(math.lerp(bones[Hip].O, lift, 0.7f), hand, 0.4f));
        }
    }
}
