using Unity.Burst;
using Unity.Mathematics;

namespace Hearth.Fighting
{
    /// <summary>
    /// Uma área no mundo: a que o golpe fere, a que se desenha no chão e a de que se foge. As três são
    /// esta, e a pergunta "está dentro?" é uma só (<see cref="Contains"/>).
    /// </summary>
    public struct StrikeArea
    {
        public ShapeKind Kind;
        /// <summary>O centro do círculo e da faixa; a ponta do cone.</summary>
        public float3 At;
        public float2 Dir;
        public float Length, Width, Radius, Height, Slack, ConeCos;

        public bool Contains(float3 p)
        {
            if (math.abs(p.y - At.y) > Height) return false;
            float2 rel = p.xz - At.xz;
            switch (Kind)
            {
                case ShapeKind.Line:
                    return math.abs(math.dot(rel, Dir)) <= Length / 2f + Slack && math.abs(math.dot(rel, new float2(-Dir.y, Dir.x))) <= Width / 2f + Slack;
                case ShapeKind.Cone:
                {
                    float d = math.length(rel);
                    return d <= Length && (d < 0.01f || math.dot(rel / d, Dir) >= ConeCos);
                }
                default:
                    return math.lengthsq(rel) <= Radius * Radius;
            }
        }

        /// <summary>A que distância do centro (ou da ponta) a área ainda pode chegar.</summary>
        public float Reach => Kind == ShapeKind.Line ? math.length(new float2(Length / 2f + Slack, Width / 2f + Slack)) : Kind == ShapeKind.Cone ? Length : Radius;

        /// <summary>Para que lado se foge reto: para longe do meio da área.</summary>
        public float2 AwayFrom(float3 p)
        {
            float2 rel = p.xz - At.xz;
            if (Kind != ShapeKind.Line) return math.normalizesafe(rel, Dir.Equals(float2.zero) ? new float2(1f, 0f) : Dir);
            float2 side = new float2(-Dir.y, Dir.x);
            return math.dot(rel, side) < 0f ? -side : side;
        }

        /// <summary>
        /// A área de um golpe apoiado em <paramref name="at"/> e virado para <paramref name="dir"/>. A linha
        /// que começa em quem golpeia tem o centro no meio dela.
        /// </summary>
        public static StrikeArea Of(in StrikeBlob s, float3 at, float2 dir) => new StrikeArea
        {
            Kind = s.Shape == ShapeKind.Projectile ? ShapeKind.Circle : s.Shape,
            At = s.Shape == ShapeKind.Line && s.Centre == ShapeCentre.Self ? at + new float3(dir.x, 0f, dir.y) * (s.Length / 2f) : at,
            Dir = dir, Length = s.Length, Width = s.Width, Radius = s.Radius, Height = s.Height, Slack = s.Slack, ConeCos = s.ConeCos,
        };
    }

    /// <summary>Os sorteios da luta: sempre pelo hash de um contador e de quem golpeia, para o mesmo save dar a mesma luta.</summary>
    public static class CombatRolls
    {
        public static uint Roll(ref uint rolls, int id, uint salt) => math.hash(new uint3(rolls++, (uint)id, salt));
        public static float Unit(uint roll) => (roll & 0xFFFFFFu) / 16777216f;
        public static float2 Direction(uint roll) { float a = Unit(roll) * 2f * math.PI; return new float2(math.sin(a), math.cos(a)); }
    }
}

namespace Hearth.Fighting
{
    /// <summary>
    /// A borda de uma área, em pontos no chão, para marcar com cubinhos. Sai da mesma forma que a conta
    /// usa, com a folga dela: o que se vê é o que fere (um teste anda por estes pontos e confere).
    /// </summary>
    public static class CombatOutline
    {
        /// <summary>Junta os pontos à lista, a cada <paramref name="spacing"/> blocos mais ou menos.</summary>
        public static void Walk(in StrikeArea a, float spacing, System.Collections.Generic.List<float3> into)
        {
            switch (a.Kind)
            {
                case ShapeKind.Line:
                {
                    var side = new float2(-a.Dir.y, a.Dir.x);
                    float half = a.Length / 2f + a.Slack, wide = a.Width / 2f + a.Slack;
                    float2 A = a.At.xz - a.Dir * half - side * wide, B = a.At.xz + a.Dir * half - side * wide, C = a.At.xz + a.Dir * half + side * wide, D = a.At.xz - a.Dir * half + side * wide;
                    Segment(A, B, a.At.y, spacing, into);
                    Segment(B, C, a.At.y, spacing, into);
                    Segment(C, D, a.At.y, spacing, into);
                    Segment(D, A, a.At.y, spacing, into);
                    return;
                }
                case ShapeKind.Cone:
                {
                    float open = math.acos(math.clamp(a.ConeCos, -1f, 1f)), mid = math.atan2(a.Dir.x, a.Dir.y);
                    float2 At(float angle) => new float2(math.sin(angle), math.cos(angle));
                    Segment(a.At.xz, a.At.xz + At(mid - open) * a.Length, a.At.y, spacing, into);
                    int n = math.max(2, (int)math.ceil(2f * open * a.Length / spacing));
                    for (int i = 0; i < n; i++) { float2 p = a.At.xz + At(mid - open + 2f * open * i / n) * a.Length; into.Add(new float3(p.x, a.At.y, p.y)); }
                    Segment(a.At.xz + At(mid + open) * a.Length, a.At.xz, a.At.y, spacing, into);
                    return;
                }
                default:
                {
                    int n = math.max(8, (int)math.ceil(2f * math.PI * a.Radius / spacing));
                    for (int i = 0; i < n; i++) { float t = i * 2f * math.PI / n; into.Add(new float3(a.At.x + math.cos(t) * a.Radius, a.At.y, a.At.z + math.sin(t) * a.Radius)); }
                    return;
                }
            }
        }

        static void Segment(float2 a, float2 b, float y, float spacing, System.Collections.Generic.List<float3> into)
        {
            int n = math.max(1, (int)math.ceil(math.distance(a, b) / spacing));
            for (int i = 0; i < n; i++) { float2 p = math.lerp(a, b, i / (float)n); into.Add(new float3(p.x, y, p.y)); }
        }
    }
}
