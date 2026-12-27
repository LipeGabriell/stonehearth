using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Hearth.Client
{
    /// <summary>
    /// EXTRA-13: a ave do Voo da Fênix. A malha vem dos voxels aprovados (Resources/Magias/fenix.bytes,
    /// Tools/build/fenix_magia.py) e se dobra na placa (Hearth/Phoenix); o caminho, a batida e a inclinação são as
    /// curvas do gerador (preview_fenix_magia.py), com a faixa esticada até os 24 blocos da regra e o pouso onde o
    /// jogador escolheu. Tudo em voxels, com quem lança na origem.
    /// </summary>
    public sealed class PhoenixBird
    {
        public const float Born = 2.12f, Opens = 3.22f, Passes = 5.04f, Turns = 5.42f, Fades = 7.95f;
        public static readonly Vector3 Seal = new Vector3(0f, 0f, -26f);
        /// <summary>O pouso da prévia, e quanto acima do chão ela paira.</summary>
        static readonly Vector3 Hover = new Vector3(0f, 70f, 61f);
        /// <summary>O quanto a faixa da prévia (até 172 voxels) estica para chegar aos 24 blocos.</summary>
        const float Stretch = 1.4f;
        const float First = 2f, Last = 12.5f, Dt = 1f / 120f;
        const int Samples = (int)((Last - First) / Dt) + 1;

        // ------------------------------------------------------------------ as curvas

        /// <summary>Hermite pelos pontos (tempo, valores), sem passar do ponto nos repousos.</summary>
        sealed class Curve
        {
            readonly float[][] _k;
            readonly float[,] _m;
            readonly int _n;

            public Curve(float[][] keys)
            {
                _k = keys;
                _n = keys[0].Length - 1;
                _m = new float[keys.Length, _n];
                for (int i = 1; i < keys.Length - 1; i++)
                    for (int c = 0; c < _n; c++)
                    {
                        float h0 = keys[i][0] - keys[i - 1][0], h1 = keys[i + 1][0] - keys[i][0];
                        float a = (keys[i][c + 1] - keys[i - 1][c + 1]) / h0, b = (keys[i + 1][c + 1] - keys[i][c + 1]) / h1, lim = 3f * Mathf.Min(Mathf.Abs(a), Mathf.Abs(b));
                        _m[i, c] = a * b > 0f ? Mathf.Clamp((a * h1 + b * h0) / (h0 + h1), -lim, lim) : 0f;
                    }
            }

            public float At(float t, int c)
            {
                int j = 0;
                while (j < _k.Length - 2 && _k[j + 1][0] < t) j++;
                float h = _k[j + 1][0] - _k[j][0], u = Mathf.Clamp01((t - _k[j][0]) / h), u2 = u * u, u3 = u2 * u;
                return _k[j][c + 1] * (2f * u3 - 3f * u2 + 1f) + h * _m[j, c] * (u3 - 2f * u2 + u) + _k[j + 1][c + 1] * (3f * u2 - 2f * u3) + h * _m[j + 1, c] * (u3 - u2);
            }
        }

        static float S(float t, float a, float b) { float q = Mathf.Clamp01((t - a) / (b - a)); return q * q * (3f - 2f * q); }

        static float[] K(params float[] v) => v;

        static Curve Route()
        {
            var k = new List<float[]>
            {
                K(2f, 0, 38, -26), K(2.95f, 0, 55, -26), K(3.22f, 0, 58, -26), K(3.6f, 0, 62, -27), K(4f, 0, 73, -33), K(4.28f, 0, 79, -36), K(4.6f, 0, 60, 6), K(4.84f, 0, 49, 50), K(5.04f, 0, 46, 88), K(5.42f, 0, 46, 146),
            };
            for (int j = 1; j < 5; j++)
            {
                float a = Mathf.PI * j / 4f;
                k.Add(K(5.42f + 0.66f * j / 4f, 26f - 26f * Mathf.Cos(a), 46f + 46f * S(j / 4f, 0f, 1f), 146f + 26f * Mathf.Sin(a)));
            }
            k.Add(K(6.62f, 52, 90, 58));
            for (int j = 1; j < 7; j++)
            {
                float u = j / 6f, e = 1f - Mathf.Pow(1f - u, 1.7f), b = Mathf.PI * e;
                k.Add(K(6.62f + 0.9f * u, 26f + 26f * Mathf.Cos(b), 90f - 19f * S(e, 0f, 1f), 58f - 26f * Mathf.Sin(b)));
            }
            k.Add(K(7.9f, Hover.x, Hover.y, Hover.z));
            k.Add(K(12.5f, 0, 71, 61));
            return new Curve(k.ToArray());
        }

        static readonly Curve s_route = Route();
        static readonly Curve s_lean = new Curve(new[]
        {
            K(2f, -16), K(3.22f, -16), K(3.5f, -12), K(4.28f, -22), K(4.5f, 12), K(4.85f, 6), K(5.05f, -3), K(5.42f, -4), K(6.1f, 0), K(7.3f, 0), K(7.75f, -15), K(12.5f, -15),
        });
        /// <summary>Tempo: amplitude, diedro, recolhe para trás, casulo, pescoço, cauda (sobe), batidas (voltas).</summary>
        static readonly Curve s_wing = new Curve(new[]
        {
            K(2f, .04f, 0, 0, 1, -26, 0, 0), K(2.95f, .04f, 0, 0, 1, -28, 0, 0), K(3.22f, .08f, .52f, 0, 0, 26, 0, .05f), K(3.5f, .16f, .20f, 0, 0, 14, 0, .20f), K(3.9f, .22f, .12f, 0, 0, 4, 0, .62f), K(4.28f, .12f, .66f, 0, 0, -8, 8, .98f),
            K(4.46f, .05f, .02f, .66f, 0, 10, 40, 1.06f), K(4.85f, .05f, .02f, .50f, 0, 8, 48, 1.18f), K(5.02f, .07f, .26f, .12f, 0, 4, 48, 1.26f), K(5.42f, .08f, .27f, .10f, 0, 2, 48, 1.38f), K(5.7f, .42f, .10f, .04f, 0, 0, 44, 1.68f), K(6.3f, .46f, .08f, 0, 0, 0, 34, 2.46f),
            K(7f, .44f, .08f, 0, 0, 0, 20, 3.36f), K(7.5f, .40f, .16f, 0, 0, 6, 2, 3.91f), K(7.95f, .30f, .28f, 0, 0, 12, 0, 4.31f), K(9f, .26f, .3f, 0, 0, 14, 0, 5.1f), K(12.5f, .26f, .3f, 0, 0, 14, 0, 7.7f),
        });

        // ------------------------------------------------------------------ este voo

        readonly Vector3 _rest;
        readonly float _lift;
        readonly Vector3[] _at = new Vector3[Samples];
        readonly float[] _heading = new float[Samples], _pitch = new float[Samples], _bank = new float[Samples];

        /// <param name="rest">O chão onde ela se desfaz, na cena.</param>
        /// <param name="lift">Quanto o ponto mais alto da faixa passa do chão de quem lança.</param>
        public PhoenixBird(Vector3 rest, float lift)
        {
            _rest = rest;
            _lift = lift;
            for (int i = 0; i < Samples; i++) _at[i] = Where(First + i * Dt);
            var turn = new float[Samples];
            var pitch = new float[Samples];
            float last = 0f;
            for (int i = 0; i < Samples; i++)
            {
                Vector3 v = (_at[Mathf.Min(Samples - 1, i + 1)] - _at[Mathf.Max(0, i - 1)]) / (2f * Dt);
                float flat = new Vector2(v.x, v.z).magnitude;
                if (flat > 9f) last += Mathf.Repeat(Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg - last + 180f, 360f) - 180f;
                turn[i] = last;
                pitch[i] = Mathf.Atan2(-v.y, Mathf.Max(flat, 25f)) * Mathf.Rad2Deg * S(flat, 10f, 40f);
            }
            Smooth(turn, _heading, 0.07f);
            Smooth(pitch, _pitch, 0.06f);
            for (int i = 0; i < Samples; i++) turn[i] = (_heading[Mathf.Min(Samples - 1, i + 1)] - _heading[Mathf.Max(0, i - 1)]) / (2f * Dt);
            Smooth(turn, _bank, 0.12f);
            for (int i = 0; i < Samples; i++) _bank[i] = Mathf.Clamp(-0.17f * _bank[i], -48f, 48f);
        }

        static void Smooth(float[] from, float[] to, float seconds)
        {
            float sigma = seconds / Dt;
            int r = Mathf.CeilToInt(sigma * 2.5f);
            for (int i = 0; i < from.Length; i++)
            {
                float sum = 0f, all = 0f;
                for (int k = -r; k <= r; k++)
                {
                    float g = Mathf.Exp(-0.5f * k * k / (sigma * sigma));
                    sum += g * from[Mathf.Clamp(i + k, 0, from.Length - 1)];
                    all += g;
                }
                to[i] = sum / all;
            }
        }

        Vector3 Where(float t)
        {
            var p = new Vector3(s_route.At(t, 0), s_route.At(t, 1), s_route.At(t, 2));
            p.z *= 1f + (Stretch - 1f) * S(t, 4.28f, 5.04f) * (1f - S(t, 5.6f, 6.6f));
            p.y += _lift * S(t, 4.28f, 4.84f) * (1f - S(t, 5.42f, 6.2f));
            return p + (_rest - new Vector3(Hover.x, 0f, Hover.z)) * S(t, 5.9f, 7.5f);
        }

        static float Pick(float[] a, float t)
        {
            float x = Mathf.Clamp((t - First) / Dt, 0f, Samples - 1.001f);
            return Mathf.Lerp(a[(int)x], a[(int)x + 1], x - (int)x);
        }

        public Vector3 Centre(float t)
        {
            float x = Mathf.Clamp((t - First) / Dt, 0f, Samples - 1.001f);
            return Vector3.Lerp(_at[(int)x], _at[(int)x + 1], x - (int)x);
        }

        /// <summary>A hora em que ela cruza este ponto da faixa.</summary>
        public float Reaches(float z)
        {
            float a = 4.4f, b = Turns;
            for (int i = 0; i < 20; i++) { float m = (a + b) * 0.5f; if (Centre(m).z < z) a = m; else b = m; }
            return (a + b) * 0.5f;
        }

        /// <summary>O ouro que toma as penas na volta.</summary>
        public static float Gold(float t) => S(t, 6.25f, 7.6f);

        Matrix4x4 Body(float t)
        {
            float beat = 2f * Mathf.PI * s_wing.At(t, 6), bob = -2.6f * Mathf.Cos(beat - 0.8f) * s_wing.At(t, 0) / 0.49f;
            Quaternion turn = Quaternion.Euler(0f, Pick(_heading, t), 0f) * Quaternion.Euler(0f, 0f, Pick(_bank, t)) * Quaternion.Euler(Pick(_pitch, t) + s_lean.At(t, 0), 0f, 0f);
            return Matrix4x4.TRS(Centre(t) + Vector3.up * bob, turn, Vector3.one);
        }

        /// <summary>Onde está uma ponta da asa (<paramref name="along"/> de 0, na ponta, a 1), na cena: a batida em volta do ombro.</summary>
        public Vector3 Tip(float t, int side, float along)
        {
            var p = new Vector3(side * (51f - 37f * along), 40f - 22f * along, -8f - 10f * along);
            float amp = s_wing.At(t, 0), w = Mathf.Clamp01((Mathf.Abs(p.x) - 6f) / 45f), fold = s_wing.At(t, 2), cocoon = Mathf.Clamp01(s_wing.At(t, 3));
            float phase = 2f * Mathf.PI * s_wing.At(t, 6) - 0.97f * w - 0.022f * Mathf.Max(0f, -p.z);
            float angle = (1f - cocoon) * (amp * Mathf.Sin(phase) + s_wing.At(t, 1) * (0.35f + 0.65f * w) - 0.045f - 0.27f * amp * Mathf.Cos(phase));
            var shoulder = new Vector3(side * 6f, 33f, 0f);
            p = shoulder + Quaternion.AngleAxis(angle * Mathf.Rad2Deg, new Vector3(0f, 0f, side)) * (p - shoulder);
            p = shoulder + Quaternion.AngleAxis(fold * (0.3f + 0.7f * w) * 1.1f * Mathf.Rad2Deg, new Vector3(0f, side, 0f)) * (p - shoulder);
            return Body(t).MultiplyPoint3x4(p - new Vector3(0f, 30f, 0f));
        }

        // ------------------------------------------------------------------ a malha

        static Mesh s_mesh;
        static Material s_material;
        static MaterialPropertyBlock s_props;
        static readonly int FrameId = Shader.PropertyToID("_Frame"), BodyId = Shader.PropertyToID("_Body"), WingId = Shader.PropertyToID("_Wing"), NeckId = Shader.PropertyToID("_Neck"),
            ClockId = Shader.PropertyToID("_Clock"), SealId = Shader.PropertyToID("_Seal");

        static readonly Vector3[] Faces = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };

        static bool Ready()
        {
            if (s_mesh != null && s_material != null) return true;
            var asset = Resources.Load<TextAsset>("Magias/fenix");
            var shader = Resources.Load<Shader>("Magias/Phoenix");
            if (asset == null || shader == null) return false;
            byte[] data = asset.bytes;
            int count = System.BitConverter.ToInt32(data, 0), at = 4 + 7 * 3;
            var corner = new List<Vector3>(count * 12);
            var normal = new List<Vector3>(count * 12);
            var colour = new List<Color32>(count * 12);
            var voxel = new List<Vector3>(count * 12);
            var odd = new List<Vector2>(count * 12);
            var index = new List<int>(count * 18);
            var random = new System.Random(9);
            for (int i = 0; i < count; i++, at += 5)
            {
                var c = new Vector3((sbyte)data[at], (sbyte)data[at + 1], (sbyte)data[at + 2]);
                int h = data[at + 3], shown = data[at + 4];
                var tint = new Color32(data[4 + h * 3], data[5 + h * 3], data[6 + h * 3], (byte)Mathf.RoundToInt(h * 255f / 6f));
                var luck = new Vector2((float)random.NextDouble(), (float)random.NextDouble());
                for (int f = 0; f < 6; f++)
                {
                    if ((shown & 1 << f) == 0) continue;
                    Vector3 n = Faces[f], u = Mathf.Abs(n.y) > 0.5f ? Vector3.right : Vector3.up, v = Vector3.Cross(n, u);
                    int first = corner.Count;
                    corner.Add((n - u - v) * 0.5f);
                    corner.Add((n + u - v) * 0.5f);
                    corner.Add((n + u + v) * 0.5f);
                    corner.Add((n - u + v) * 0.5f);
                    for (int k = 0; k < 4; k++) { normal.Add(n); colour.Add(tint); voxel.Add(c); odd.Add(luck); }
                    index.Add(first); index.Add(first + 1); index.Add(first + 2);
                    index.Add(first); index.Add(first + 2); index.Add(first + 3);
                }
            }
            s_mesh = new Mesh { name = "Fênix", indexFormat = IndexFormat.UInt32, hideFlags = HideFlags.DontSave };
            s_mesh.SetVertices(corner);
            s_mesh.SetNormals(normal);
            s_mesh.SetColors(colour);
            s_mesh.SetUVs(0, voxel);
            s_mesh.SetUVs(1, odd);
            s_mesh.SetTriangles(index, 0, false);
            s_mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1000f);
            s_mesh.UploadMeshData(true);
            s_material = new Material(shader) { name = "Fênix (runtime)", hideFlags = HideFlags.DontSave };
            return true;
        }

        /// <summary>A malha e o material prontos antes da primeira vez.</summary>
        public static bool Warm() => Ready();

        public void Draw(in Matrix4x4 frame, float t)
        {
            if (t < Born || t > Fades + 2.2f || !Ready()) return;
            float pose = Mathf.Floor(t * 60f) / 60f; // a pose e o caminho no mesmo passo
            s_props ??= new MaterialPropertyBlock();
            s_props.SetMatrix(FrameId, frame);
            s_props.SetMatrix(BodyId, Body(pose));
            s_props.SetVector(WingId, new Vector4(s_wing.At(pose, 0), s_wing.At(pose, 1), s_wing.At(pose, 2), Mathf.Clamp01(s_wing.At(pose, 3))));
            s_props.SetVector(NeckId, new Vector4(s_wing.At(pose, 4), s_wing.At(pose, 5), s_wing.At(pose, 6), Pick(_pitch, pose) + s_lean.At(pose, 0)));
            s_props.SetVector(ClockId, new Vector4(t, Born, Fades, Gold(t)));
            s_props.SetVector(SealId, Seal);
            var rp = new RenderParams(s_material) { matProps = s_props, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false, worldBounds = new Bounds(frame.MultiplyPoint3x4(Centre(t)), Vector3.one * 14f) };
            Graphics.RenderMesh(rp, s_mesh, 0, Matrix4x4.identity);
        }
    }
}
