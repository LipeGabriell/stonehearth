using System;
using Unity.Mathematics;

namespace Hearth.Client
{
    /// <summary>
    /// As asas V4 do Rubro (`wingmesh` de preview_rubro_asa4.py, aprovadas em 26/12): ombro, cotovelo, pulso,
    /// cinco dedos de três ossos e a membrana que dobra entre eles. Uma malha só para as duas asas: a direita
    /// é feita na pose e a esquerda é o espelho dela. Os cantos são refeitos a cada quadro (os lugares das
    /// faces, as cores e os índices não mudam). Voxels, no referencial do peito do modelo.
    /// </summary>
    public static class DragonWings
    {
        const int Ribs = 5, Nodes = 13, Across = 8;
        /// <summary>Faces de uma asa: 20 ossos de 6 faces, 5 panos de 8 × 12, e as 5 junto ao braço.</summary>
        const int Rods = 20, RodFaces = Rods * 6, WebFaces = Ribs * Across * (Nodes - 1), ArmFaces = 5;
        /// <summary>Os panos têm os dois lados.</summary>
        public const int OneWing = RodFaces + (WebFaces + ArmFaces) * 2;
        public const int Faces = OneWing * 2;

        /// <summary>A raiz da asa e onde a membrana se prende no flanco: na pele do corpo, não dentro dele.</summary>
        static readonly float3 Shoulder = new float3(13f, 29f, 5f), Flank = new float3(8.5f, 26.8f, -26f);

        /// <summary>Este ponto é da junta (o ombro entra na pele, a ponta da membrana encosta no dorso): ali o toque é de propósito.</summary>
        public static bool AtJoint(float3 p)
        {
            p.x = 10f + (math.abs(p.x) - 10f) / 0.85f;
            return math.distance(p, Shoulder) < 5.2f || math.distance(p, Flank) < 2.8f;
        }

        /// <summary>Esta face é o verso de um pano (a face anterior é a frente dela).</summary>
        public static bool IsBack(int face)
        {
            face %= OneWing;
            // Quatro ossos do braço, três do primeiro dedo; depois um pano a cada três ossos.
            const int web = Across * (Nodes - 1) * 2;
            int at = (4 + 3) * 6;
            for (int k = 1; k <= Ribs; k++)
            {
                int first = at + (k < Ribs ? 3 * 6 : 0), faces = k < Ribs ? web : web + ArmFaces * 2;
                if (face < first) return false;
                if (face < first + faces) return ((face - first) & 1) == 1;
                at = first + faces;
            }
            return false;
        }

        // As cores da prévia na paleta do jogo, e as do errante (azul-cinza, como o corpo dele).
        const byte Bone = 110, BoneTop = 218, Claw = 2, ClawTop = 233, Edge = 198, Hem = 214, Trim = 228, FingerSide = 192, FingerTop = 214, StrutSide = 186, StrutTop = 205;

        /// <summary>A cor do errante para uma cor das asas.</summary>
        static byte Wanderer(byte c) => c switch
        {
            Bone => 133, BoneTop => 132, Edge => 133, Hem => 132, Trim => 130, FingerSide => 147, StrutSide => 147, StrutTop => 146, 203 => 146, _ => c,
        };

        static byte Panel(int k) => k switch { 1 => 110, 2 => 203, 3 => 110, _ => 198 };

        /// <summary>A cor de cada face, na ordem de Build.</summary>
        public static byte[] Paint(bool wanderer)
        {
            var all = new byte[Faces];
            int n = 0;
            void Rod(byte side, byte top)
            {
                for (int k = 0; k < 6; k++) all[n++] = k == 3 || k == 5 ? top : side;
            }
            void Web(byte shade)
            {
                for (int k = 1; k <= Across; k++)
                for (int l = 1; l < Nodes; l++)
                {
                    byte c = l == Nodes - 1 ? Trim : l >= Nodes - 3 ? Hem : k == 1 || k == Across ? Edge : shade;
                    all[n++] = c;
                    all[n++] = c;
                }
            }
            Rod(Bone, BoneTop); Rod(Bone, BoneTop);
            Rod(Claw, ClawTop); Rod(ClawTop, ClawTop);
            for (int k = 0; k < Ribs; k++)
            {
                for (int j = 0; j < 3; j++) Rod(FingerSide, k == 0 ? BoneTop : FingerTop);
                if (k > 0) Web(Panel(k));
            }
            Web(Edge);
            for (int j = 0; j < ArmFaces * 2; j++) all[n++] = Edge;
            Rod(StrutSide, StrutTop);
            Array.Copy(all, 0, all, OneWing, OneWing);
            if (wanderer) for (int i = 0; i < Faces; i++) all[i] = Wanderer(all[i]);
            return all;
        }

        static float3 Towards(float elevation, float sweep)
        {
            math.sincos(math.radians(elevation), out float se, out float ce);
            math.sincos(math.radians(sweep), out float ss, out float cs);
            return new float3(ce * cs, se, -ce * ss);
        }

        static void Face(Span<float3> into, ref int n, float3 a, float3 b, float3 c, float3 d)
        {
            into[n++] = a; into[n++] = b; into[n++] = c; into[n++] = d;
        }

        static void Rod(Span<float3> into, ref int n, float3 a, float3 b, float w, float h)
        {
            float3 v = math.normalizesafe(b - a), u = math.normalizesafe(math.cross(v, new float3(0f, 1f, 0f))), up = math.normalizesafe(math.cross(u, v));
            a -= v * 0.4f;
            b += v * 0.4f;
            float3 A0 = a + (-u - up) * (w / 2f), A1 = a + (u - up) * (w / 2f), A2 = a + (u + up) * (w / 2f), A3 = a + (-u + up) * (w / 2f);
            float3 B0 = b + (-u - up) * (h / 2f), B1 = b + (u - up) * (h / 2f), B2 = b + (u + up) * (h / 2f), B3 = b + (-u + up) * (h / 2f);
            Face(into, ref n, A3, B3, B0, A0);
            Face(into, ref n, A0, B0, B1, A1);
            Face(into, ref n, A1, B1, B2, A2);
            Face(into, ref n, A2, B2, B3, A3);
            Face(into, ref n, A0, A1, A2, A3);
            Face(into, ref n, B3, B2, B1, B0);
        }

        /// <summary>Um pano entre duas nervuras: curva no meio e recortado na barra.</summary>
        static void Web(Span<float3> into, ref int n, ReadOnlySpan<float3> p, ReadOnlySpan<float3> q, float arch, float lag)
        {
            Span<float3> old = stackalloc float3[Nodes], row = stackalloc float3[Nodes];
            for (int k = 0; k <= Across; k++)
            {
                float u = k / (float)Across, h = math.sin(math.PI * u);
                for (int l = 0; l < Nodes; l++)
                {
                    float r = l / (Nodes - 1f), r2 = r * r;
                    row[l] = math.lerp(p[l], q[l], u) + new float3(0f, h * (math.sin(math.PI * r) * arch + (0.8f + lag) * r), h * 4f * r2 * r2);
                }
                if (k > 0)
                    for (int l = 1; l < Nodes; l++)
                    {
                        Face(into, ref n, old[l - 1], row[l - 1], row[l], old[l]);
                        Face(into, ref n, old[l], row[l], row[l - 1], old[l - 1]);
                    }
                for (int l = 0; l < Nodes; l++) old[l] = row[l];
            }
        }

        /// <summary>Os cantos das duas asas (quatro por face, Faces × 4), em voxels no referencial do peito.</summary>
        public static void Build(in WingPose w, Span<float3> into)
        {
            float D = w.Drive.x, E = w.Drive.y, F = w.Drive.z, G = w.Drive.w, opening = w.Open;
            float recovery = 0.5f + 0.5f * math.tanh((D - F) * 2.3f);
            float fold = (1f - opening) * 0.89f + 0.27f * recovery * opening;
            float3 shoulder = Shoulder, flank = Flank;
            float3 elbow = shoulder + Towards(28f + 29f * D + 16f * (1f - opening), 28f + 33f * fold) * 17f;
            float3 wrist = elbow + Towards(9f + 36f * E + 19f * fold, -37f + 14f * fold) * 21f;
            int n = 0;
            Rod(into, ref n, shoulder, elbow, 6f, 4.8f);
            Rod(into, ref n, elbow, wrist, 5.5f, 4.4f);
            Rod(into, ref n, wrist, wrist + new float3(1f, 4f, 2f), 3.5f, 2.5f);
            Rod(into, ref n, wrist + new float3(1f, 4f, 2f), wrist + new float3(2f, 6f, 4f), 2.5f, 1f);
            Span<float3> last = stackalloc float3[Nodes], rib = stackalloc float3[Nodes];
            for (int k = 0; k < Ribs; k++)
            {
                float length = k == 0 ? 41f : k == 3 ? 44f : k == 4 ? 40f : 46f, azimuth = k == 0 ? 13f : k == 1 ? 36f : k == 2 ? 59f : k == 3 ? 81f : 105f;
                float spread = azimuth + (91f - azimuth) * fold;
                float3 at = wrist;
                for (int j = 0; j < 3; j++)
                {
                    float elevation = w.Finger(k, j) * (30f - j * 2f) - 5f - 8f * j - 3f * k - 12f * recovery + fold * 5f + w.Snap;
                    float3 to = at + Towards(elevation, spread + (j - 1) * 6f) * (length * (j == 0 ? 0.4f : j == 1 ? 0.35f : 0.25f));
                    Rod(into, ref n, at, to, (k == 0 ? 3.9f : 2.6f) - j * 0.5f, (k == 0 ? 3.25f : 2.05f) - j * 0.5f);
                    for (int a = 0; a < 4; a++) rib[j * 4 + a] = math.lerp(at, to, a / 4f);
                    at = to;
                }
                rib[12] = at;
                if (k > 0) Web(into, ref n, last, rib, 2.6f + 1.9f * (E - D), G - F);
                for (int l = 0; l < Nodes; l++) last[l] = rib[l];
            }
            for (int u = 0; u < Nodes; u++)
                rib[u] = u < 5 ? math.lerp(wrist, elbow, u / 5f) : math.lerp(elbow, flank, (u - 5) / 7f);
            Web(into, ref n, last, rib, 3f, G - F);
            for (int j = 0; j < ArmFaces; j++)
            {
                float3 a = math.lerp(elbow, shoulder, j / 5f), z = math.lerp(elbow, shoulder, (j + 1) / 5f);
                Face(into, ref n, a, z, flank, flank);
                Face(into, ref n, flank, flank, z, a);
            }
            Rod(into, ref n, elbow, flank, 2.5f, 1.8f);
            for (int i = 0; i < OneWing * 4; i++)
            {
                float3 p = into[i];
                p.x = 10f + (p.x - 10f) * 0.85f;
                into[i] = p;
            }
            // A esquerda: o espelho, com a volta de cada face ao contrário.
            for (int f = 0; f < OneWing; f++)
            for (int k = 0; k < 4; k++)
            {
                float3 p = into[f * 4 + 3 - k];
                p.x = -p.x;
                into[(OneWing + f) * 4 + k] = p;
            }
        }
    }
}
