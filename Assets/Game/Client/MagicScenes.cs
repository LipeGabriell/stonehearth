using System.Collections.Generic;
using Hearth.Voxels;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Client
{
    /// <summary>
    /// Uma magia em cena (EXTRA-13): o visual aprovado do pacote de arte, com os tempos, as formas, os
    /// emissores e as luzes de lá (preview_rituais.py e Ritual.cs). Tudo está em voxels, com quem lança na
    /// origem e o alvo à frente (+Z); a matriz da cena põe no mundo. O que na prévia era um disco fixo segue
    /// aqui o tamanho da regra e o chão que houver.
    /// </summary>
    public sealed class MagicRun
    {
        const float V = MagicFx.V;

        public MagicScene Scene;
        public int Id;
        /// <summary>O alvo, em voxels, no espaço de quem lança.</summary>
        public Vector3 T;
        /// <summary>1: tudo; menos: as camadas extras (halos, fumaça, brasas) rareiam.</summary>
        public float Detail = 1f;
        /// <summary>1 em cena; cai a 0 quando a magia se perde ou o muro se apaga.</summary>
        public float Fade = 1f;
        /// <summary>Até quando as labaredas do muro duram, no tempo da cena.</summary>
        public float WallEnds = float.MaxValue;
        public SpellPose Pose;
        public float Heading;
        /// <summary>O focinho do dragão, em voxels da cena.</summary>
        public Vector3 Nose;

        /// <summary>As células da área (canteiros, mancha, lava, muro), em voxels da cena; a altura já é a do chão delas.</summary>
        public readonly List<Vector3> Cells = new List<Vector3>();
        /// <summary>A fileira de cada célula, de −4 (perto) a 4 (longe).</summary>
        public readonly List<float> Rows = new List<float>();

        Matrix4x4 _frame;
        Quaternion _turn;
        System.Random _random;
        readonly float[] _rest = new float[32];

        public void Place(Vector3 feet, float heading, Vector3 target)
        {
            Heading = heading;
            _turn = Quaternion.Euler(0f, heading * Mathf.Rad2Deg, 0f);
            _frame = Matrix4x4.TRS(feet, _turn, Vector3.one * V);
            T = ToLocal(target);
            _random ??= new System.Random(Id * 7919 + 13);
        }

        public Vector3 ToLocal(Vector3 world) => _frame.inverse.MultiplyPoint3x4(world);
        public Vector3 ToWorld(Vector3 local) => _frame.MultiplyPoint3x4(local);

        // ------------------------------------------------------------------ as curvas da prévia

        static float Sat(float x) => Mathf.Clamp01(x);
        /// <summary>S(a, b): de 0 a 1, suave, entre a e b.</summary>
        static float S(float t, float a, float b) { float x = Sat((t - a) / (b - a)); return x * x * (3f - 2f * x); }
        /// <summary>P(a, b, c, d): sobe entre a e b, fica, desce entre c e d.</summary>
        static float P(float t, float a, float b, float c, float d) => S(t, a, b) * (1f - S(t, c, d));
        static float Bell(float t, float at, float wide) { float x = (t - at) / wide; return Mathf.Exp(-x * x); }

        float R(float a, float b) => a + (b - a) * (float)_random.NextDouble();
        Vector3 J(float r) => new Vector3(R(-r, r), R(-r, r), R(-r, r));

        // ------------------------------------------------------------------ peças

        void Box(Vector3 p, Vector3 size, int rgb, float glow) => Box(p, size, rgb, glow, Quaternion.identity);

        void Box(Vector3 p, Vector3 size, int rgb, float glow, Quaternion turn)
        {
            if (size.x < 0.025f || size.y < 0.025f || size.z < 0.025f) return;
            MagicFx.Box(_frame * Matrix4x4.TRS(p, turn, size), rgb, glow);
        }

        void Box(Vector3 p, float size, int rgb, float glow, Quaternion turn) => Box(p, Vector3.one * size, rgb, glow, turn);

        /// <summary>Uma barra de p a q.</summary>
        void Rod(Vector3 p, Vector3 q, float wide, int rgb, float glow)
        {
            Vector3 d = q - p;
            float l = d.magnitude;
            if (l < 0.04f || wide < 0.025f) return;
            Vector3 up = Mathf.Abs(d.y) > l * 0.99f ? Vector3.forward : Vector3.up;
            Box((p + q) * 0.5f, new Vector3(wide, wide, l + wide * 0.36f), rgb, glow, Quaternion.LookRotation(d, up));
        }

        void Lamp(Vector3 p, int rgb, float power, float radius) => MagicFx.Light(ToWorld(p), rgb, power * Fade, radius * V);

        void Curve(Vector3 centre, float radius, int rgb, float wide, float glow, Quaternion tilt, int count = 44, float portion = 1f, float rot = 0f)
        {
            if (radius < 0.3f || wide < 0.03f) return;
            Vector3 prev = default;
            for (int j = 0; j <= (int)(count * portion); j++)
            {
                float a = 2f * Mathf.PI * j / count + rot;
                Vector3 p = centre + tilt * new Vector3(radius * Mathf.Cos(a), 0f, radius * Mathf.Sin(a));
                if (j > 0) Rod(prev, p, wide, rgb, glow);
                prev = p;
            }
        }

        /// <summary>O selo: dois anéis, doze runas e um triângulo, girando.</summary>
        void Seal(Vector3 p, float radius, float k, int rgb, float theta, Quaternion m)
        {
            k *= Fade;
            if (k < 0.02f) return;
            Curve(p, radius, rgb, 0.37f, 2.28f * k, m, 48, Mathf.Min(1f, k * 2f), theta);
            Curve(p, radius * 0.81f, rgb, 0.37f, 2.28f * k, m, 48, Mathf.Min(1f, k * 2f), theta);
            for (int j = 0; j < 12; j++)
            {
                float a = theta + j * Mathf.PI / 6f;
                Vector3 v = m * new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)), b = m * new Vector3(-Mathf.Sin(a), 0f, Mathf.Cos(a));
                Vector3 at = p + v * radius * 0.66f;
                Rod(at - v * 1.5f, at + v * 1.5f, 0.54f, rgb, 2.15f * k);
                Rod(at - v * (j % 2), at + b * 1.12f + v * 1.22f, 0.46f, rgb, 2.15f * k);
                if (j % 3 == 0) Rod(at, at - b * 1.3f + v * 0.7f, 0.4f, rgb, 2.1f * k);
            }
            for (int j = 0; j < 3; j++)
            {
                float a = -theta + j * 2f * Mathf.PI / 3f, c = a + 2f * Mathf.PI / 3f;
                Rod(p + m * new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * radius * 0.5f, p + m * new Vector3(Mathf.Cos(c), 0f, Mathf.Sin(c)) * radius * 0.5f, 0.35f, rgb, 1.8f * k);
            }
        }

        /// <summary>A onda no chão, com os cubos que saltam junto.</summary>
        void Burst(Vector3 p, float q, float radius, int rgb = 0xffb637, int num = 17)
        {
            if (q <= 0f || q >= 1f) return;
            float v = 1f - Mathf.Pow(1f - q, 3f);
            Curve(p + Vector3.up * 0.8f, v * radius, rgb, 0.89f * (1f - q), 2.5f, Quaternion.identity);
            for (int j = 0; j < num; j++)
            {
                float a = j * 2.4f, sj = Mathf.Sin(j);
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                float h = (radius * 0.56f + radius * 0.32f * Mathf.Cos(j)) * 4f * q * (1f - q);
                bool stone = j % 4 == 0;
                Box(p + dir * (radius * (0.45f + 0.44f * sj * sj) * v) + Vector3.up * h, 1.8f * (1f - q), stone ? 0x554242 : rgb, stone ? 0f : 2f, Quaternion.Euler(330f * q, j * 117f, 188f * q));
            }
        }

        // ------------------------------------------------------------------ emissores

        void E(int kind, Vector3 p, Vector3 v, float life, float size, bool extra = false)
        {
            if (extra && Detail < 1f && _random.NextDouble() > Detail) return;
            MagicFx.Emit(kind, ToWorld(p), _turn * v * V, life, size * V, R(-45f, 45f));
        }

        void Halo(int kind, Vector3 p, int count, float radius, float size)
        {
            for (int j = 0; j < count; j++)
            {
                float a = R(0f, 6.28f);
                E(kind, p + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * radius, J(2f) + new Vector3(0f, R(4f, 8f), 0f), R(0.35f, 0.78f), size * R(0.65f, 1.2f), extra: true);
            }
        }

        void Trail(int kind, Vector3 a, Vector3 b, float q, float height, int count, float size)
        {
            if (q < 0f || q > 1f) return;
            Vector3 p = Vector3.Lerp(a, b, q) + new Vector3(0f, height * Mathf.Sin(q * Mathf.PI), 0f);
            for (int j = 0; j < count; j++) E(kind, p + J(0.55f * size), J(3f), R(0.12f, 0.33f), R(0.57f, 1.16f) * size);
        }

        /// <summary>A emissão padrão da folha, da chama e da brasa.</summary>
        void Plain(int kind, Vector3 p, float weight, float wide = 1f)
        {
            bool flame = kind == MagicFx.Flame, ember = kind == MagicFx.Ember;
            float w = (flame ? 4f : ember ? 3f : 5.3f) * wide;
            var off = new Vector3(R(-w, w), flame ? 1.6f : ember ? 7f : 0f, R(-w, w));
            Vector3 v = new Vector3(R(-2f, 2f), flame ? R(19f, 32f) : ember ? R(19f, 31f) : R(9f, 15f), R(-1f, 1f));
            if (flame) v -= 0.95f * new Vector3(off.x, 0f, off.z);
            E(kind, p + off, v, flame ? R(0.55f, 0.9f) : ember ? R(0.94f, 1.62f) : R(1.2f, 1.78f),
                (flame ? R(3.4f, 5.6f) : ember ? R(0.7f, 1.5f) : R(1.05f, 1.78f)) * weight, extra: ember);
        }

        /// <summary>O jorro de magma, chama e fumaça do Chamar a lava, no tamanho pedido.</summary>
        void Jet(Vector3 at, float t, float k)
        {
            if (t <= 1.91f || t >= 4.9f) return;
            float burst = Sat((3.8f - t) / 1.76f);
            for (int j = 0; j < 4; j++) E(MagicFx.Magma, at + J(2f) * k, new Vector3(R(-18f, 18f), R(23f, 34f) + burst * 46f, R(-19f, 19f)) * k, 0.59f + burst * 1.12f, R(1.26f, 3.2f) * k);
            for (int j = 0; j < 3; j++) Plain(MagicFx.Flame, at, 1.12f * k, k);
            E(MagicFx.Smoke, at + (J(6f) + new Vector3(0f, 14f, 0f)) * k, new Vector3(12f, 20f, 4f) * k, R(0.66f, 1.45f), R(3f, 6f) * k, extra: true);
        }

        /// <summary>Tantas por segundo, com a sobra guardada para o próximo passo.</summary>
        int Rate(int slot, float perSecond)
        {
            _rest[slot] += perSecond / 60f;
            int n = (int)_rest[slot];
            _rest[slot] -= n;
            return n;
        }

        /// <summary>Um passo de 1/60 s dos emissores, no tempo da cena.</summary>
        public void Step(float t)
        {
            if (Fade < 0.99f && Scene != MagicScene.Wall) return;
            var hand = new Vector3(0f, 14f, 13f);
            bool druid = Scene <= MagicScene.HealLand || Scene >= MagicScene.Roots && Scene <= MagicScene.OakSkin || Scene == MagicScene.Pack;
            if (Scene == MagicScene.Storm && t > 1.1f && t < 1.84f) Halo(MagicFx.Blue, hand, 1, 4f, 1.2f);
            if (druid && Scene != MagicScene.Calm && t > 1.1f && t < 1.84f) Halo(MagicFx.Gold, hand, 1, 4f, 1.2f);
            switch (Scene)
            {
                case MagicScene.Grow:
                    for (int j = 0; j < Cells.Count; j++)
                    {
                        float age = t - Arrive(j);
                        Vector3 p = Cells[j] + new Vector3(0f, 6f, 0f);
                        Trail(MagicFx.Leaf, new Vector3(2f, 19f, 16f), p, 1f + age / 0.81f, 10f, 1, 1.23f);
                        if (age < 0f || age > 1.21f) continue;
                        for (int n = Rate(j, 12f); n > 0; n--) Plain(MagicFx.Leaf, p, 1f);
                    }
                    break;
                case MagicScene.Calm:
                    if (t > 1.7f && t < 3.45f) Halo(MagicFx.Gold, new Vector3(0f, 14f, 23f), 1, 3f, 1f);
                    break;
                case MagicScene.HealLand:
                {
                    // Os veios pelo chão até a mancha, o estouro e o halo que avança com a cura.
                    float wide = Spread();
                    float reach = Mathf.Max(8f, T.z - 5f * wide);
                    for (int j = 0; j < 5; j++)
                    {
                        float q = (t - 1.35f - j * 0.04f) / 0.84f;
                        if (q > 0f && q < 1f)
                            E(MagicFx.Leaf, new Vector3((j - 2) * q * 6f * wide + 2f * Mathf.Sin(q * 13f + j), 1f + T.y * q, 8f + q * (reach - 5f)), J(3f) + new Vector3(0f, 6f, 0f), R(0.32f, 0.72f), R(1f, 2f));
                    }
                    for (int j = 0; j < 9; j++)
                    {
                        float start = 2.03f + 0.026f * j;
                        if (t <= start || t >= start + 0.16f) continue;
                        for (int l = 0; l < 2; l++)
                            E(MagicFx.Leaf, T + new Vector3((j - 4) * 2.4f * wide, 1f, R(-8f, 8f) * wide), J(6f) + new Vector3(0f, R(4f, 14f), 0f), R(0.31f, 0.76f), R(1f, 2.5f));
                    }
                    if (t > 2.3f && t < 3.94f) Halo(MagicFx.Leaf, T + new Vector3(0f, 4f, (-18f + (t - 2.3f) * 21f) * wide), Mathf.RoundToInt(2f * wide), R(3f, 14f) * wide, 1.4f);
                    break;
                }
                case MagicScene.Ball:
                case MagicScene.Lance:
                {
                    bool ball = Scene == MagicScene.Ball;
                    float impact = ball ? 2.51f : 2.13f, q = (t - 1.76f) / (impact - 1.76f);
                    if (q >= 0f && q < 1f)
                        for (int j = 0; j < 7; j++)
                            E(MagicFx.Ember, Shot(t) + J(ball ? 3f : 1.2f), new Vector3(R(-4f, 4f), R(-4f, 8f), R(-16f, -6f)), R(0.21f, 0.48f), R(0.7f, 3.2f));
                    float age = t - impact;
                    if (age >= 0f && age < 0.16f)
                        for (int j = 0; j < 24; j++)
                        {
                            float a = R(0f, 6.28f);
                            var v = new Vector3(Mathf.Cos(a) * R(15f, 44f), R(12f, 68f), Mathf.Sin(a) * 34f);
                            if (!ball) v.z = R(13f, 62f);
                            E(MagicFx.Magma, T + new Vector3(0f, 12f, -Near), v, R(0.3f, 0.75f), R(0.8f, 3.6f));
                        }
                    if (age > 0f && age < 1.45f)
                        for (int j = 0; j < 3; j++) E(MagicFx.Smoke, T + new Vector3(0f, 5f, -Near) + J(6f), new Vector3(5f, 16f, 1f) + J(5f), R(0.54f, 1.23f), R(2f, 5f), extra: true);
                    break;
                }
                case MagicScene.Wall:
                    for (int j = 0; j < Cells.Count; j++)
                    {
                        if (t < Lit(j) || t > WallEnds - 0.35f) continue;
                        for (int n = Rate(j, 47f); n > 0; n--) Plain(MagicFx.Flame, Cells[j], 1.08f, 1.2f);
                        for (int n = Rate(16 + j, 12f); n > 0; n--) Plain(MagicFx.Ember, Cells[j], 1f, 1.2f);
                    }
                    break;
                case MagicScene.CoolLava:
                    if (t > 1.6f && t < 3.55f)
                    {
                        float wide = Spread();
                        for (int j = 0; j < Mathf.RoundToInt(4f * wide); j++)
                            E(MagicFx.Steam, T + new Vector3(R(-18f, 18f) * wide, 2f, (-20f + 21f * (t - 1.6f)) * wide), J(3f) + new Vector3(0f, R(8f, 18f), 0f), R(0.7f, 1.43f), R(1.3f, 4f) * Mathf.Sqrt(wide));
                    }
                    break;
                case MagicScene.CallLava:
                    Jet(T + Vector3.up, t, 1f);
                    break;
                case MagicScene.Step:
                    // O jorro do Chamar a lava a 0,67, na saída (adiantado) e na chegada (atrasado).
                    Jet(t < 1.83f ? Vector3.zero : T, t < 1.83f ? t + 0.83f : t - 0.12f, 0.67f);
                    break;
                case MagicScene.Roots:
                {
                    Veins(t);
                    for (int j = 0; j < 9; j++)
                        if (t > 2.03f + 0.026f * j && t < 2.19f + 0.026f * j)
                            for (int l = 0; l < 2; l++) E(MagicFx.Earth, T + new Vector3((j - 4) * 2.4f, 1f, R(-8f, 8f)), J(6f) + new Vector3(0f, R(4f, 14f), 0f), R(0.31f, 0.76f), R(1f, 2.5f));
                    // As raízes voltam para a terra: torrões em volta da gaiola.
                    if (t > Ends + 0.2f && t < Ends + 1.1f)
                        for (int l = 0; l < 3; l++)
                        {
                            float a = R(0f, 6.28f), r = 17f * R(0.3f, 1f);
                            E(MagicFx.Earth, T + new Vector3(r * Mathf.Cos(a), 1f, r * Mathf.Sin(a)), J(5f) + new Vector3(0f, R(8f, 22f), 0f), R(0.55f, 0.95f), R(1.2f, 2.4f));
                        }
                    break;
                }
                case MagicScene.Flock:
                    if (t > 1.12f && t < Ends + 0.4f)
                    {
                        float q = Sat((t - 1.12f) / 1.07f);
                        E(MagicFx.Gold, Vector3.Lerp(new Vector3(0f, 0f, 12f), T, q) + new Vector3(R(-12f, 12f), R(10f, 31f), R(-9f, 9f)), new Vector3(4f, -9f, 3f), 0.95f, R(0.63f, 1.44f), extra: true);
                    }
                    break;
                case MagicScene.Thorns:
                    Veins(t);
                    for (int j = 0; j < Cells.Count; j++)
                    {
                        float at = 1.69f + 0.096f * j;
                        if (t > at && t < at + 0.16f)
                            for (int l = 0; l < 2; l++) E(MagicFx.Earth, Cells[j] + new Vector3(R(-4f, 4f), 1f, R(-8f, 8f)), J(6f) + new Vector3(0f, R(4f, 14f), 0f), R(0.31f, 0.76f), R(1f, 2.5f));
                    }
                    break;
                case MagicScene.OakSkin:
                    if (t > 1.54f && t < 3.04f)
                        for (int j = 0; j < 3; j++)
                        {
                            float q = t - 1.54f, a = 6f * q + 2.09f * j;
                            E(MagicFx.Gold, T + new Vector3(11f * Mathf.Sin(a), 15f * q, 11f * Mathf.Cos(a)), new Vector3(6f * Mathf.Cos(a), 9f, -6f * Mathf.Sin(a)), 0.72f, R(0.85f, 2.6f));
                        }
                    break;
                case MagicScene.Phoenix: Blaze(t); break;
                case MagicScene.Heart:
                    Jet(T + Vector3.up * 16f, t + 0.2f, 0.52f);
                    break;
                case MagicScene.Pack:
                    if (t > 1.54f && t < 3.04f)
                        for (int j = -1; j <= 1; j++)
                        {
                            float q = t - 1.54f, a = 6f * q + 2.09f * j;
                            E(MagicFx.Blue, T + new Vector3(19f * j + R(-1.2f, 1.2f), 1f, 18f * q + R(-1.2f, 1.2f)), new Vector3(6f * Mathf.Cos(a), 9f, -6f * Mathf.Sin(a)), 0.72f, R(0.85f, 2.6f));
                        }
                    break;
                case MagicScene.Storm:
                    if (t < StormFull) Drizzle(T, Sat(t / StormFull));
                    break;
                case MagicScene.CalmDragon:
                    if (t < 3.8f)
                    {
                        float q = Sat((t - 1f) / 2.8f);
                        if (t < 2.65f) Halo(MagicFx.Ember, Nose, 2, 4f, 2f * (1f - q));
                        for (int j = 0; j < 2; j++)
                        {
                            float a = 7f * t + j * 3.14f;
                            E(MagicFx.Gold, new Vector3(10f * Mathf.Sin(a), 2f + q * 9f, 18f + 10f * Mathf.Cos(a)), new Vector3(0f, 9f, 0f), 0.65f, 1.35f, extra: true);
                        }
                    }
                    break;
            }
        }

        // ------------------------------------------------------------------ onde e quando

        /// <summary>A hora em que o fio de folhas chega ao canteiro (de três em três, como na prévia).</summary>
        static float Arrive(int cell) => 1.62f + cell / 3 * 0.49f;

        /// <summary>Quanto a planta deste canteiro já subiu (0 a 1).</summary>
        public static float Grown(int cell, float t) { float a = Arrive(cell) + 0.05f; return S(t, a, a + 1.03f); }

        /// <summary>A área da regra em relação ao disco da prévia (23,5 voxels de raio).</summary>
        float Spread()
        {
            float far = 23.5f;
            foreach (Vector3 c in Cells) far = Mathf.Max(far, new Vector2(c.x - T.x, c.z - T.z).magnitude + 5f);
            return Mathf.Min(far / 23.5f, 2.6f);
        }

        static float Lit(int cell) => 1.68f + 0.139f * cell;

        /// <summary>O estouro fica tanto do lado de quem lança: na prévia o alvo é empurrado para trás dele e lá fica;
        /// aqui ele volta ao lugar, que é o da regra.</summary>
        const float Near = 7f;

        /// <summary>A bola ou a lança: nasce na mão, junta-se à frente dele e voa até o alvo.</summary>
        Vector3 Shot(float t)
        {
            bool ball = Scene == MagicScene.Ball;
            var ready = new Vector3(0f, 17f, 24f);
            if (t < 1.76f) return Vector3.Lerp(Pose.Hand, ready, S(t, 0.31f, 1.67f));
            float fly = Sat((t - 1.76f) / ((ball ? 2.51f : 2.13f) - 1.76f));
            Vector3 end = T + new Vector3(0f, 15f, -Near);
            return Vector3.Lerp(ready, end, fly) + new Vector3(0f, ball ? 7f * Mathf.Sin(fly * Mathf.PI) : 0f, 0f);
        }

        // ------------------------------------------------------------------ desenhar

        static readonly int[] Accent = { 0xbedc5a, 0xffd687, 0x99e282, 0xff993d, 0xff993d, 0xff993d, 0xff993d, 0xff993d, 0xff993d, 0xff993d, 0xe9b951, 0xf9dc93, 0xc78548, 0xebb556, 0xff993d, 0xff993d, 0x74d4ff, 0x8acbff, 0xffc04a };

        public void Draw(float t)
        {
            // O brilho da ponta do cajado e a luz das mãos, enquanto ele está no gesto.
            float force = Pose.Force * Fade, gesture = t < SpellPoses.Length ? S(t, 0f, 0.3f) * (1f - S(t, 4.6f, 5f)) * Fade : 0f;
            if (gesture > 0.01f)
            {
                int accent = Accent[(int)Scene];
                // No Passo de brasa o brilho some com o corpo e volta com ele do outro lado.
                float wide = Wide(t);
                gesture *= wide;
                force *= wide;
                Vector3 there = Scene == MagicScene.Step && t > 1.77f ? T : Vector3.zero, tip = Pose.Tip + there, palm = Pose.Hand + there;
                // Coladas ao corpo, estas duas pesam muito mais no jogo que na prévia (a luz daqui cai com o quadrado).
                Lamp(tip, accent, (0.7f + force * 1.1f) * gesture * 0.4f, 23f);
                Lamp(palm + Vector3.forward * 5f, accent, 0.95f * force * 0.25f, 24f);
                for (int j = 0; j < 8; j++)
                {
                    float a = j * 2.4f + 3f * t;
                    Box(tip + new Vector3(3f * Mathf.Cos(a), 2f * Mathf.Sin(6f * t + j), 3f * Mathf.Sin(a)), Vector3.one * (0.37f + 0.63f * force) * gesture, accent, 2f);
                }
            }
            switch (Scene)
            {
                case MagicScene.Calm: Lamp(new Vector3(0f, 14f, 23f), 0xffca68, 0.8f * P(t, 1.93f, 2.51f, 3.12f, 3.93f), 21f); break;
                case MagicScene.HealLand: Heal(t); break;
                case MagicScene.Ball: Ball(t); break;
                case MagicScene.Lance: Lance(t); break;
                case MagicScene.Wall: Wall(t); break;
                case MagicScene.CoolLava: Cool(t); break;
                case MagicScene.CallLava: Call(t); break;
                case MagicScene.CalmDragon: Dragon(t); break;
                case MagicScene.Step: Ember(t); break;
                case MagicScene.Roots: Roots(t); break;
                case MagicScene.Flock: Flock(t); break;
                case MagicScene.Thorns: Creep(t, S(t, 1.28f, 1.84f), 0xc78548); break;
                case MagicScene.Aegis:
                    // O escudo é da Égide em quem ela protege (Shield); aqui fica só o que se junta na mão durante o preparo.
                    Seal(new Vector3(0f, 17f, 23f), 11f, P(t, 0.35f, 0.9f, 1.2f, 1.5f), 0xffbc45, t * 2f, Quaternion.Euler(90f, 0f, 0f));
                    break;
                case MagicScene.Heart: Heart(t); break;
                case MagicScene.Phoenix: Phoenix(t); break;
                case MagicScene.Pack:
                    for (int j = -1; j <= 1; j++) Seal(T + new Vector3(19f * j, 0.27f, 0f), 11f, P(t, 1f, 1.41f, 2.25f, 3.18f), 0x305a90, t + j, Quaternion.identity);
                    Lamp(T + Vector3.up * 5f, 0x5487ff, 1.4f * P(t, 1f, 1.7f, 2.6f, 3.4f), 26f);
                    break;
                case MagicScene.Storm:
                    if (t < StormFull) Cloud(T, S(t, 0.42f, StormFull) * Fade, t, 0f);
                    break;
                case MagicScene.OakSkin:
                    Seal(T + Vector3.up * 0.32f, 17f, P(t, 1.1f, 1.71f, 2.72f, 3.64f), 0xe0ae58, t * 0.53f, Quaternion.identity);
                    Lamp(T + new Vector3(0f, 10f, -11f), 0xffc252, 2f * P(t, 1.84f, 2.72f, 3.08f, 4.16f), 27f);
                    break;
            }
        }

        /// <summary>A largura do corpo na cena: no Passo de brasa ele se estreita, some e reaparece.</summary>
        public float Wide(float t) => Scene == MagicScene.Step ? 1f - P(t, 0.99f, 1.44f, 2.1f, 2.52f) : 1f;

        /// <summary>A ave do Voo da Fênix, e o chão onde ela se desfaz (na cena).</summary>
        public PhoenixBird Bird;
        public Vector3 Rest;

        /// <summary>Quando o efeito acaba, no tempo da cena (a regra diz: raízes, pássaros).</summary>
        public float Ends = float.MaxValue;

        // ------------------------------------------------------------------ o Druida

        /// <summary>A terra que salta no caminho dos veios.</summary>
        void Veins(float t)
        {
            float reach = Mathf.Max(8f, T.z - 5f);
            for (int j = 0; j < 5; j++)
            {
                float q = (t - 1.35f - j * 0.04f) / 0.84f;
                if (q > 0f && q < 1f) E(MagicFx.Earth, new Vector3((j - 2) * q * 6f + 2f * Mathf.Sin(q * 13f + j), 1f + T.y * q, 8f + q * (reach - 5f)), J(3f) + new Vector3(0f, 6f, 0f), R(0.32f, 0.72f), R(1f, 2f));
            }
        }

        /// <summary>Um pedaço de raiz: madeira com um veio mais claro, ou musgo.</summary>
        void Wood(Vector3 a, Vector3 b, float wide, bool moss)
        {
            Rod(a, b, wide, moss ? 0x56402c : 0x754029, 0f);
            var up = new Vector3(-wide * 0.36f, wide * 0.29f, 0f);
            Rod(a + up, b + up, wide * 0.39f, moss ? 0x859344 : 0xb37d42, 0f);
        }

        /// <summary>As três raízes que correm pelo chão, de quem lança até o alvo, com o fio aceso por cima.</summary>
        void Creep(float t, float q, int rgb)
        {
            float leave = 1f - S(t, 4.1f, 5f);
            if (q <= 0f || leave <= 0.02f || Fade <= 0.02f) return;
            leave *= Fade;
            float step = Mathf.Max(0.5f, (T.z - 3f) / 19f), drop = T.y / 19f;
            for (int j = 0; j < 3; j++)
            {
                var prev = new Vector3(0f, 0.48f, 3f);
                for (int l = 0; l < 19; l++)
                {
                    float a = Sat(q * 19f - l);
                    if (a <= 0f) break;
                    var p = new Vector3((j - 1) * l * 0.36f + 1.33f * Mathf.Sin(l * 1.5f + j), 0.56f + drop * (l + a), 3f + (l + a) * step);
                    Rod(prev, p, 1.4f * leave, 0x67472b, 0f);
                    Rod(prev + Vector3.up * 0.7f, p + Vector3.up * 0.7f, 0.42f * leave, rgb, 1.85f);
                    prev = p;
                }
            }
        }

        /// <summary>Raízes aprisionadoras: a gaiola sobe torcida em volta do círculo e, no fim, solta de cima para
        /// baixo e volta para a terra.</summary>
        void Roots(float t)
        {
            Creep(t, S(t, 1.32f, 2.07f), 0xe9b951);
            for (int j = 0; j < 7; j++)
            {
                float a0 = j * 2.4f;
                Vector3 prev = T + new Vector3(17f * Mathf.Cos(a0), 0f, 17f * Mathf.Sin(a0));
                for (int l = 0; l < 14; l++)
                {
                    float q = Sat((t - 1.94f - j * 0.042f) * 1.1f - l / 14f);
                    if (q <= 0f) break;
                    float f = l / 14f + Mathf.Min(q, 1f / 14f), a = a0 + 2.17f * f, radius = 17f - 9f * Mathf.Sin(f * 2.1f), high = f * (16f + j % 3 * 3f);
                    float from = Ends + 0.9f * (1f - high / 22f) + 0.15f * Mathf.Sin(j * 5f + l), gone = S(t, from, from + 0.4f);
                    Vector3 p = T + new Vector3(radius * Mathf.Cos(a), high - 7f * gone * gone, radius * Mathf.Sin(a));
                    if (gone < 0.98f)
                    {
                        Wood(prev, p, (3.7f - 2.65f * f) * (1f - gone) * Fade, j % 2 == 1);
                        if (l is 4 or 8 or 12) Box(p + new Vector3(1f, 1f, 0f), new Vector3(2f, 1f, 4f) * (1f - gone), 0x92be46, 0f, Quaternion.Euler(22f, j * 53f, 23f));
                    }
                    prev = p;
                }
            }
            Burst(T, (t - 2f) / 0.66f, 16f, 0xd39955);
            Lamp(T + Vector3.up * 10f, 0xe1a445, 1.3f * S(t, 2.06f, 2.93f) * (1f - S(t, Ends - 0.1f, Ends + 0.9f)), 22f);
        }

        /// <summary>Revoada: doze pássaros saem dele, cercam o alvo enquanto dura e vão embora por cima.</summary>
        void Flock(float t)
        {
            for (int j = 0; j < 12; j++)
            {
                float u = t - 0.68f - j * 0.077f, off = Ends - 0.3f + j * 0.05f;
                if (u <= 0f || t >= off + 0.95f) continue;
                float a = u / 3.05f * 9.7f + j * 2.4f, rad = 14f + 6f * Mathf.Sin(2f * a), k = S(u, 0f, 0.98f), exit = S(t, off, off + 0.95f);
                Vector3 around = T + new Vector3(rad * Mathf.Cos(a), 20f + 9f * Mathf.Sin(2f * a + j) + 4f * Mathf.Sin(a), rad * Mathf.Sin(a));
                Vector3 p = Vector3.Lerp(new Vector3(1f, 21f, 6f), around, k) + new Vector3(-28f, 38f, 53f) * exit;
                Quaternion b = Quaternion.Euler(7f, -a * Mathf.Rad2Deg * k, 19f * Mathf.Sin(a));
                float scale = Mathf.Min(1f, Mathf.Min(u * 3.6f, (off + 0.95f - t) * 3f)) * Fade;
                void Bird(Vector3 at, Vector3 size, int rgb, Quaternion turn) => Box(p + b * (at * scale), size * scale, rgb, 0f, b * turn);
                Quaternion none = Quaternion.identity;
                Bird(Vector3.zero, new Vector3(2.3f, 2.1f, 4.6f), 0x303344, none);
                Bird(new Vector3(0f, 1f, 2f), new Vector3(2f, 2f, 2f), 0x263143, none);
                Bird(new Vector3(0f, 0.7f, 3.4f), new Vector3(1f, 1f, 1.3f), 0xe9a838, none);
                Bird(new Vector3(0f, 0f, -2.7f), new Vector3(2.42f, 0.74f, 2f), 0x192337, none);
                for (int side = -1; side <= 1; side += 2)
                {
                    float beat = t * 22f + j * 1.3f;
                    Quaternion r = Quaternion.Euler(0f, 0f, side * (12f + 46f * Mathf.Sin(beat))), tip = Quaternion.Euler(0f, 0f, side * (44f * Mathf.Sin(beat - 0.88f) - 8f));
                    var root = new Vector3(side, 0f, 0f);
                    Bird(root + r * new Vector3(side * 1.62f, 0f, 0f), new Vector3(3.7f, 0.86f, 2.5f), 0x475674, r);
                    Bird(root + r * new Vector3(side * 3.2f, 0f, 0f) + tip * new Vector3(side * 1.5f, 0f, -0.8f), new Vector3(3.61f, 0.7f, 2.8f), 0x22293a, tip);
                }
            }
        }

        /// <summary>Uma moita dos Espinheiros (cena própria, com a célula na origem e a linha em X): cresce em
        /// <paramref name="age"/> e, <paramref name="ended"/> segundos depois do fim, seca e desmancha de cima para baixo.</summary>
        public void Bush(int j, float age, float ended)
        {
            float grow = S(age, 0f, 0.58f), dry = S(ended, 0f, 0.8f);
            int Dry(int rgb)
            {
                Color c = Color.Lerp(MagicFx.Rgb(rgb), MagicFx.Rgb(0x8a7a62), 0.75f * dry);
                return (int)(c.r * 255f) << 16 | (int)(c.g * 255f) << 8 | (int)(c.b * 255f);
            }
            var foot = new Vector3(0f, 0f, 2f * Mathf.Sin(j));
            for (int h = 0; h < 2; h++)
            {
                Vector3 prev = foot + new Vector3(0f, 0f, h * 5f - 2f);
                for (int l = 0; l < 6; l++)
                {
                    float v = Sat(6f * grow - l);
                    if (v <= 0f) break;
                    Vector3 end = prev + new Vector3((2 * h - 1) * 3.1f, 3.6f + Mathf.Sin(4f * j + l) * 1.2f, 1.6f * Mathf.Cos(l)) * v;
                    float odd = Mathf.Repeat(Mathf.Sin(j * 7.1f + l * 3.7f + h) * 43.7f, 1f), a = Mathf.Max(0f, ended - 0.7f - 0.9f * (1f - end.y / 26f) - 0.25f * odd), gone = Sat(a / 0.7f), left = 1f - gone * gone;
                    if (left > 0.03f)
                    {
                        var fall = new Vector3((odd - 0.5f) * 10f * a, -45f * a * a, (Mathf.Repeat(odd * 7f, 1f) - 0.5f) * 10f * a);
                        fall.y = Mathf.Max(fall.y, 0.4f - prev.y);
                        bool moss = l % 2 == 1;
                        float wide = (3.2f - l * 0.34f) * left;
                        var up = new Vector3(-wide * 0.36f, wide * 0.29f, 0f);
                        Rod(prev + fall, end + fall, wide, Dry(moss ? 0x56402c : 0x754029), 0f);
                        Rod(prev + fall + up, end + fall + up, wide * 0.39f, Dry(moss ? 0x859344 : 0xb37d42), 0f);
                        Rod(end + fall, end + fall + new Vector3(0f, 3f, -5.5f) * v * left, 1.07f * left, Dry(0xf6d697), 0f);
                        if (moss) Box(end + fall + Vector3.right, new Vector3(4f, 2.8f, 4.4f) * left, Dry(0x6f9031), 0f, Quaternion.Euler(0f, j * 38f, 26f));
                    }
                    prev = end;
                }
            }
            Lamp(foot + Vector3.up * 4f, 0xffba43, 2f * Bell(age, 0.28f, 0.27f), 13f);
        }

        /// <summary>A Pele de carvalho em volta de alguém (cena própria, com ele na origem): as tábuas sobem, vêm as
        /// ombreiras e o emblema; no fim ela racha e as tábuas caem para fora.</summary>
        public void Bark(float age, float ended)
        {
            for (int j = 0; j < 14; j++)
            {
                float q = S(age, 0.051f * j, 0.051f * j + 1.07f), a = j * 2f * Mathf.PI / 14f;
                if (q <= 0f) continue;
                var v = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                float h = (11f + 2f * Mathf.Cos(a * 2f)) * q;
                Plank(v * 8f + Vector3.up * (5f + h * 0.5f), new Vector3(2.7f, h, 4.31f), j % 2 != 0 ? 0x76442a : 0xa06938, Quaternion.Euler(6f * Mathf.Sin(j), -a * Mathf.Rad2Deg, 0f), v, 0.07f * j, ended);
                Plank(v * 9.4f + Vector3.up * (5f + h * 0.54f), new Vector3(1f, h * 0.78f, 0.72f), 0x4e3221, Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 0f), v, 0.07f * j, ended);
            }
            float pads = S(age, 0.38f, 1.09f), mark = S(age, 0.63f, 1.14f);
            for (int side = -1; side <= 1; side += 2)
                for (int j = 0; j < 3; j++)
                    Plank(new Vector3(side * (9f + j), 16f - j * 1.27f, 0f), new Vector3(6f, 2.1f, 10f) * pads, j == 0 ? 0x92a841 : j == 1 ? 0x87622d : 0x5e3c23, Quaternion.Euler(0f, 0f, side * -15f), new Vector3(side, 0f, 0f), 0.5f + 0.07f * j, ended);
            if (ended < 0.7f) Box(new Vector3(0f, 13f, 10f), new Vector3(4f, 4f, 1.8f) * mark * (1f - S(ended, 0.4f, 0.7f)), 0xffc84e, 1.1f, Quaternion.Euler(0f, 0f, 45f));
            if (ended > 0f) Lamp(new Vector3(0f, 10f, 10f), 0xffc252, 1.3f * Bell(ended, 0.4f, 0.5f), 30f);
        }

        void Plank(Vector3 p, Vector3 size, int rgb, Quaternion turn, Vector3 way, float late, float ended)
        {
            float a = Mathf.Max(0f, ended - late), left = 1f - Sat((a - 0.55f) / 0.5f);
            p += way * 16f * a;
            p.y = Mathf.Max(0.6f, p.y + 6f * a - 70f * a * a);
            Box(p, size * left, rgb, 0f, turn);
        }

        /// <summary>O pó da casca que racha, ou o da moita que seca (um passo de 1/60 s).</summary>
        public void Crumble(float ended, bool bark)
        {
            if (ended <= 0f || ended > 1.2f) return;
            if (bark)
            {
                float a = R(0f, 6.28f);
                for (int k = 0; k < 2; k++) E(MagicFx.Gold, new Vector3(9f * Mathf.Cos(a), R(4f, 18f), 9f * Mathf.Sin(a)), J(3f) + new Vector3(0f, R(6f, 16f), 0f), R(0.7f, 1.2f), R(0.8f, 1.5f));
            }
            else if (ended > 0.4f && _random.NextDouble() < 0.5) E(MagicFx.Earth, new Vector3(R(-6f, 6f), R(1f, 16f), R(-4f, 4f)), J(4f) + new Vector3(0f, R(-2f, 6f), 0f), R(0.7f, 1.2f), R(1f, 2f));
        }

        /// <summary>Quando a nuvem da cena fica pronta: dali em diante quem a desenha é a da regra.</summary>
        const float StormFull = 1.85f;
        /// <summary>A altura da nuvem, em voxels.</summary>
        const float StormHigh = 80f;

        /// <summary>A nuvem em cima da área: 28 blocos que se fecham e, no fim, se afastam e somem.</summary>
        public void Cloud(Vector3 centre, float q, float t, float ended)
        {
            float wide = Hearth.Village.WildSpells.StormRadius * 10f / 24f;
            for (int j = 0; j < 28; j++)
            {
                float a = j * 2.39f + t * 0.12f, sj = Mathf.Sin(j), r = (10f + 14f * sj * sj) * wide * (j % 4 == 0 ? 0.45f : 0.95f);
                float late = 0.6f * Mathf.Repeat(Mathf.Sin(j * 12.9f) * 43.7f, 1f), gone = S(ended, late, late + 0.9f);
                if (gone > 0.98f) continue;
                var off = new Vector3(Mathf.Cos(a) * r, StormHigh + sj * 4f, Mathf.Sin(a) * r);
                off += new Vector3(off.x * 0.9f, 5f, off.z * 0.9f) * gone;
                int rgb = j % 3 != 0 ? 0x454655 : 0x353a4c;
                Box(centre + off, new Vector3(22f, 6f + 3.5f * Mathf.Cos(4f * j), 15f) * q * (1f - gone), rgb, 0f);
            }
        }

        /// <summary>A chuva dela, num passo de 1/60 s.</summary>
        public void Drizzle(Vector3 centre, float share)
        {
            float wide = Hearth.Village.WildSpells.StormRadius * 9f;
            for (int j = Rate(31, 420f * share); j > 0; j--)
            {
                float a = R(0f, 6.28f), r = wide * Mathf.Sqrt(R(0f, 1f));
                E(MagicFx.Steam, centre + new Vector3(r * Mathf.Cos(a) - 9f, StormHigh - 4f, r * Mathf.Sin(a)), new Vector3(9f, -76f, 0f), StormHigh / 76f, 0.95f, extra: true);
            }
        }

        /// <summary>O raio: o lugar marcado no chão antes, e ele caindo da nuvem (<paramref name="v"/> segundos depois).</summary>
        public void Bolt(Vector3 at, float mark, float v)
        {
            if (mark > 0f)
            {
                float r = Hearth.Village.WildSpells.StormWide * 10f;
                Curve(at + Vector3.up * 0.6f, r, 0x75caff, 0.8f, 1.6f + 1.4f * mark, Quaternion.identity);
                Curve(at + Vector3.up * 0.6f, r * mark, 0xa5e4ff, 0.6f, 2f, Quaternion.identity);
            }
            if (v < 0f) return;
            if (v < 0.41f)
            {
                Vector3 prev = at + new Vector3(-10f, StormHigh - 2f, 0f);
                for (int l = 0; l < 11; l++)
                {
                    float shake = 5f * Mathf.Sin(73f * l + at.x + (int)(v * 18f));
                    Vector3 p = at + new Vector3(l < 10 ? -10f * (1f - l / 10f) + shake : 0f, (StormHigh - 4f) * (1f - l / 10f) + 0.8f, l < 10 ? 4f * Mathf.Cos(9f * l + at.z) : 0f);
                    float wide = 1f - v * 2.41f;
                    Rod(prev, p, 2.32f * wide, 0x84bdff, 3.6f);
                    Rod(prev - Vector3.right * 0.86f, p - Vector3.right * 0.86f, 0.87f * wide, 0xe8feff, 4f);
                    if (l is 3 or 5 or 7)
                    {
                        Vector3 sub = p + new Vector3(-7f, 0f, -8f);
                        Rod(p, sub, 0.9f * wide, 0x96cdff, 3f);
                        Rod(sub, sub + new Vector3(-2f, -8f, -7f), 0.7f * wide, 0x8eceff, 3f);
                    }
                    prev = p;
                }
            }
            Burst(at, v / 0.76f, 29f, 0x75caff);
            Lamp(at + Vector3.up * 24f, 0x89ccff, 2.9f * Bell(v, 0.02f, 0.14f), 71f);
        }

        /// <summary>As centelhas do raio que acabou de cair (um passo).</summary>
        public void Sparks(Vector3 at)
        {
            for (int j = 0; j < 14; j++) E(MagicFx.Blue, at + Vector3.up, J(28f) + new Vector3(0f, 26f, 0f), R(0.23f, 0.76f), R(0.65f, 1.83f));
        }

        // ------------------------------------------------------------------ o Mago

        /// <summary>A Égide (cena própria, com quem ela protege na origem e o perigo à frente): os dezoito blocos, o selo e
        /// o anel. Cada tiro arranca seis blocos e um terço do brilho; no último ela estilhaça.</summary>
        /// <param name="hits">Há quanto tempo cada terço caiu (negativo: segue de pé).</param>
        public void Shield(float age, float ended, float[] hits, float t)
        {
            var c = new Vector3(0f, 17f, 23f);
            int lost = 0;
            foreach (float h in hits) if (h >= 0f) lost++;
            float v = S(age, 0f, 0.35f) * (1f - S(ended, 0f, 0.84f)), force = 1f - lost / 3f, blink = lost == 2 ? 0.6f + 0.4f * Mathf.Sin(t * 23f) : 1f;
            Quaternion up = Quaternion.Euler(90f, 0f, 0f);
            if (lost < 3)
            {
                Lamp(c, 0xffbc45, 1.75f * v * force, 38f);
                if (lost == 0) Seal(c, 16f * v, v, 0xffbc45, t, up);
                else
                    for (int j = 0; j < 48; j += lost == 1 ? 1 : 2)
                    {
                        if (lost == 1 && j / 4 % 2 != 0) continue;
                        float a = 2f * Mathf.PI * j / 48f + t * 0.5f, b = a + 2f * Mathf.PI / 48f;
                        Rod(c + new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * 16f * v, c + new Vector3(Mathf.Cos(b), Mathf.Sin(b), 0f) * 16f * v, 0.42f, 0xffbc45, 2.2f * force * blink);
                    }
                Curve(c, 14f * v, 0xff4b16, 0.76f * v * force, 2f, up);
            }
            for (int j = 0; j < 18; j++)
            {
                float a = j * Mathf.PI / 9f + 0.34f * t, g = hits[j % 3], r = 17f * v + 7f * (1f - v), z = v;
                Quaternion m = Quaternion.Euler(0f, 0f, a * Mathf.Rad2Deg);
                Vector3 p = c + new Vector3(r * Mathf.Cos(a), r * Mathf.Sin(a), 0f);
                if (g >= 0f)
                {
                    if (g > 0.9f) continue;
                    p += new Vector3(Mathf.Cos(a) * 26f, Mathf.Sin(a) * 26f + 14f, -22f - 6f * (j % 2)) * g + new Vector3(0f, -70f * g * g, 0f);
                    p.y = Mathf.Max(0.8f, p.y);
                    m *= Quaternion.Euler(300f * g, 200f * g, 0f);
                    z *= 1f - Mathf.Max(0f, (g - 0.5f) / 0.4f);
                }
                Box(p, new Vector3(5f, 5.1f, 4f) * z, 0x463743, 0f, m);
                Box(p + m * new Vector3(0f, 0f, 2f), new Vector3(4f, 4f, 0.6f) * z, 0xbe7244, 0.42f * force + 0.1f, m);
                Box(p + m * new Vector3(0f, 0f, 2.6f), new Vector3(2.6f, 1f, 0.7f) * z, 0xffbc45, 2f * force + 0.05f, m);
            }
            for (int i = 0; i < 3; i++)
            {
                float g = hits[i];
                if (g < 0f || g >= 0.6f) continue;
                Vector3 at = c + new Vector3((i - 1) * 7f, 4f - 5f * i, 1f);
                Curve(at, (18f + (i == 2 ? 10f : 0f)) * g / 0.6f, 0xffbc45, 1.2f * (1f - g / 0.6f), 2f, up, 40);
                Lamp(at, 0xfff3a2, 3f * Bell(g, 0.03f, 0.1f), 40f);
            }
        }

        /// <summary>As faíscas do tiro que ela parou.</summary>
        public void ShieldSparks(int hit)
        {
            Vector3 at = new Vector3(0f, 17f, 23f) + new Vector3((hit - 1) * 7f, 4f - 5f * hit, 1f);
            for (int j = 0; j < (hit == 2 ? 120 : 50); j++) E(MagicFx.Magma, at + J(2f), new Vector3(R(-16f, 16f), R(2f, 30f), R(-34f, -4f)), R(0.4f, 0.8f), R(0.9f, 1.8f));
        }

        /// <summary>Coração da forja: três fitas de fogo da ponta do cajado até ela, o selo e o jorro que a acende.</summary>
        void Heart(float t)
        {
            float v = P(t, 0.6f, 1.94f, 3.85f, 4.9f) * Fade;
            Lamp(T + Vector3.up * 21f, 0xff4b16, (S(t, 0.4f, 0.9f) + 4f * v) * 0.52f * (1f - S(t, 4.4f, 5f)), 38f);
            for (int j = 0; j < 50; j++)
            {
                float a = j * 2.4f, y = Mathf.Repeat(t * 22f + j * 7f, 20f), w = (1f - y / 20f) * (0.45f * S(t, 1f, 1.6f) + v) * (1f - S(t, 4.4f, 5f));
                Box(T + new Vector3(7f * Mathf.Cos(a), 17f + y, 7f * Mathf.Sin(a)), new Vector3(2f * w, 6f * w, 2f * w), j % 2 != 0 ? 0xffbc45 : 0xff4b16, 2f);
            }
            Vector3 end = T + Vector3.up * 20f;
            for (int j = 0; j < 3; j++)
                for (int i = 0; i < 42; i++)
                {
                    float q = i / 41f, a = q * 9f + j * 2.094f - t * 6f;
                    Vector3 b = Vector3.Lerp(Pose.Tip, end, q) + new Vector3(5f * Mathf.Cos(a), 7f * Mathf.Sin(Mathf.PI * q) + 4f * Mathf.Sin(a), 0f);
                    Box(b, Vector3.one * 1.52f * P(t, 0.4f + q, 0.85f + q, 3f + q, 3.55f + q) * Fade, j == 0 ? 0xffbc45 : j == 1 ? 0xff4b16 : 0xfff3a2, 1.75f);
                }
            Seal(T + Vector3.up * 0.4f, 20f, v, 0xffbc45, 0.9f * t, Quaternion.identity);
        }

        // ------------------------------------------------------------------ o Voo da Fênix

        /// <summary>A meia largura da faixa e o comprimento dela, em voxels.</summary>
        const float BandHalf = 20f, BandFrom = 24f, BandTo = 236f;

        Vector3 Ring(Vector3 c, float radius, bool edge = false)
        {
            float a = R(0f, 6.28f), r = radius * (edge ? R(0.94f, 1.04f) : Mathf.Sqrt(R(0f, 1f)));
            return c + new Vector3(r * Mathf.Cos(a), 0f, r * Mathf.Sin(a));
        }

        /// <summary>Os emissores dela: o selo que junta, a coluna de onde ela sobe, as asas, a faixa que arde e o ouro da volta.</summary>
        void Blaze(float t)
        {
            Vector3 seal = PhoenixBird.Seal, ring = seal + new Vector3(0f, 0.6f, 12f);
            float v = P(t, 0.6f, 1.3f, 1.75f, 1.9f);
            for (int n = Rate(0, 150f * v); n > 0; n--)
            {
                Vector3 from = Ring(ring, 32f);
                E(MagicFx.Ember, from, (Pose.Tip - from) * 1.7f + J(3f), 0.55f, R(0.8f, 1.4f)); // as brasas do selo correm para o cajado
            }
            if (t is > 1.92f and < 1.94f) for (int j = 0; j < 60; j++) E(MagicFx.Magma, new Vector3(-11.5f, 1f, 9f) + J(3f), J(34f) + new Vector3(0f, R(20f, 60f), 0f), R(0.35f, 0.7f), R(0.7f, 1.4f));
            float q = P(t, 2f, 2.2f, 2.95f, 3.25f);
            for (int n = Rate(1, 260f * q); n > 0; n--)
            {
                Vector3 p = Ring(seal, 10f), off = p - seal;
                E(MagicFx.Flame, p, new Vector3(-off.z * 2.6f, R(40f, 86f), off.x * 2.6f), R(0.45f, 0.75f), R(2.6f, 5f));
            }
            for (int n = Rate(2, 110f * q); n > 0; n--) E(MagicFx.Ember, Ring(seal, 10f), J(9f) + new Vector3(0f, R(30f, 70f), 0f), R(0.8f, 1.5f), R(0.7f, 1.3f), extra: true);
            if (t > PhoenixBird.Opens && t < PhoenixBird.Opens + 0.02f)
                for (int j = 0; j < 160; j++) { Vector3 d = J(1f).normalized; E(MagicFx.Magma, Bird.Centre(t) + d * 8f, d * R(24f, 98f) + Vector3.up * 14f, R(0.5f, 0.9f), R(1f, 2f)); }
            if (Bird == null) return;
            float gold = PhoenixBird.Gold(t), alive = S(t, 2.9f, 3.2f) * (1f - S(t, PhoenixBird.Fades - 0.1f, PhoenixBird.Fades + 0.8f));
            for (int n = Rate(3, 380f * alive * (1f - 0.5f * gold)); n > 0; n--)
            {
                int side = _random.Next(2) * 2 - 1;
                float along = R(0f, 0.8f), back = R(0f, 1f / 60f);
                Vector3 p = Bird.Tip(t - back, side, along), way = (p - Bird.Tip(t - back - 0.02f, side, along)) / 0.02f;
                E(MagicFx.Flame, p + J(1f), way * 0.16f + J(5f), R(0.28f, 0.5f), R(1.5f, 3.1f));
            }
            for (int n = Rate(4, 190f * alive * gold + 60f * alive * (1f - gold)); n > 0; n--)
                E(gold > 0.3f ? MagicFx.Gold : MagicFx.Ember, Bird.Tip(t, _random.Next(2) * 2 - 1, R(0f, 0.9f)) + J(1f), J(5f) + new Vector3(0f, -4f, 0f), R(0.9f, 1.6f), R(0.6f, 1.2f), extra: true);
            // O rasante: a cortina que cai das asas e a poeira que abre para os lados.
            if (t > 4.75f && t < 5.5f)
                for (int j = 0; j < 7; j++) E(MagicFx.Flame, Bird.Tip(t - R(0f, 1f / 60f), _random.Next(2) * 2 - 1, R(0.35f, 1f)), new Vector3(R(-6f, 6f), -R(40f, 95f), R(30f, 70f)), R(0.3f, 0.5f), R(2f, 3.6f));
            // A faixa que ela deixou ardendo.
            float burn = Reach(t) * (1f - S(t, 6.7f, 8.9f)) * (t < 5.7f ? 1.6f : 1f);
            for (int n = Rate(5, 330f * burn); n > 0; n--)
                E(MagicFx.Flame, OnBand(R(BandFrom, Mathf.Lerp(BandFrom, BandTo, Reach(t)))), new Vector3(R(-3f, 3f), R(12f, 32f), R(-1f, 7f)), R(0.4f, 0.75f), R(2.4f, 4.4f));
            for (int n = Rate(6, 60f * burn); n > 0; n--) E(MagicFx.Smoke, OnBand(R(BandFrom, BandTo)) + Vector3.up * 12f, new Vector3(5f, R(10f, 20f), 0f), R(0.8f, 1.4f), R(2f, 3.4f), extra: true);
        }

        /// <summary>Quanto da faixa ela já cruzou.</summary>
        float Reach(float t) => Bird == null ? 0f : Mathf.Clamp01((Bird.Centre(Mathf.Min(t, PhoenixBird.Turns)).z - BandFrom) / (BandTo - BandFrom)) * (t > 4.4f ? 1f : 0f);

        /// <summary>Um lugar da faixa, no chão que há nela (as células vêm em ordem, de quem lança para longe).</summary>
        Vector3 OnBand(float z)
        {
            float y = 0f;
            if (Cells.Count > 0) y = Cells[Mathf.Clamp((int)(z / 10f), 0, Cells.Count - 1)].y;
            return new Vector3(R(-BandHalf, BandHalf) * 0.8f, y + R(0.3f, 2f), z);
        }

        /// <summary>Uma chama em degraus: larga e clara embaixo, fina e vermelha na ponta.</summary>
        void Tongue(Vector3 p, float h, float wide, float phase)
        {
            if (h < 0.4f) return;
            float y = 0f;
            for (int j = 0; j < 4; j++)
            {
                float part = h * (j == 0 ? 0.36f : j == 1 ? 0.28f : j == 2 ? 0.22f : 0.14f), w = wide * (j == 0 ? 1f : j == 1 ? 0.76f : j == 2 ? 0.5f : 0.28f);
                Box(p + new Vector3(Mathf.Sin(phase + j * 0.9f) * wide * 0.17f * j, y + part * 0.5f, Mathf.Cos(phase * 1.3f + j * 0.7f) * wide * 0.17f * j), new Vector3(w, part, w), j == 0 ? 0xffe07a : j == 1 ? 0xffb52e : j == 2 ? 0xff7a1e : 0xe2421a, 1.6f - 0.1f * j);
                y += part;
            }
        }

        void Phoenix(float t)
        {
            Vector3 seal = PhoenixBird.Seal;
            Emblem(t);
            float channel = P(t, 0.5f, 1.7f, 1.95f, 2.5f) * Fade;
            if (channel > 0.05f)
                for (int j = 0; j < 26; j++)
                {
                    float y = j / 12.5f - 1f, r = Mathf.Sqrt(Mathf.Max(0f, 1f - y * y)), a = j * 2.4f + t * 7f;
                    Box(Pose.Tip + Vector3.up + new Vector3(r * Mathf.Cos(a), y, r * Mathf.Sin(a)) * 3.4f * channel, 2.1f * channel, j % 3 != 0 ? 0xff8a1e : 0xffe07a, 1.75f, Quaternion.Euler(0f, j * 31f, t * 90f));
                }
            Lamp(seal + new Vector3(0f, 7f, 12f), 0xff6a1e, 0.9f * S(t, 0.7f, 1.7f) * (1f - S(t, 3.6f, 4.5f)) + 2f * P(t, 2f, 2.3f, 3f, 3.5f), 70f);
            Wave(new Vector3(-12.5f, 0.8f, 9f), (t - 1.92f) / 0.55f, 30f, 0xffd66a, 1.2f);
            Wave(seal + Vector3.up * 0.9f, (t - PhoenixBird.Opens) / 0.8f, 62f, 0xffcf5e, 2f);
            Wave(seal + Vector3.up * 0.9f, (t - PhoenixBird.Opens - 0.1f) / 0.8f, 46f, 0xff7a22, 1.6f);
            float q = P(t, 2.02f, 2.3f, 2.9f, 3.2f) * Fade;
            if (q > 0.02f)
                for (int j = 0; j < 30; j++)
                {
                    float a = j * 2.4f + t * 5.5f, r = 4f + 8f * Mathf.Repeat(j * 0.618f, 1f);
                    Tongue(seal + new Vector3(r * Mathf.Cos(a), 0.5f, r * Mathf.Sin(a)), q * (18f + 30f * Mathf.Repeat(j * 0.37f, 1f) + 6f * Mathf.Sin(t * 13f + j * 1.7f)) * (1.25f - r / 15f), 3.6f, t * 9f + j);
                }
            if (Bird == null || Fade < 0.99f) return;
            Bird.Draw(_frame, t);
            Vector3 at = Bird.Centre(t);
            float shine = S(t, 2.2f, 3f) * (1f - S(t, PhoenixBird.Fades + 0.3f, PhoenixBird.Fades + 1.3f));
            Lamp(at - Vector3.up * 4f, PhoenixBird.Gold(t) < 0.5f ? 0xffb050 : 0xffcf74, shine * (1.5f + 2.6f * Bell(t, PhoenixBird.Opens + 0.05f, 0.14f) + 0.5f * P(t, 4.6f, 4.9f, 5.4f, 5.8f) + 0.9f * Bell(t, PhoenixBird.Fades, 0.3f)), 118f);
            // A faixa: o chão marcado, as labaredas e o clarão.
            float reach = Reach(t);
            if (reach > 0f && t < 9.4f)
                for (int j = 0; j < 53; j++)
                {
                    float z = BandFrom + 4f * j, h = t - Bird.Reaches(z) - 0.04f;
                    if (h <= 0f) break;
                    float ground = Cells.Count > 0 ? Cells[Mathf.Clamp((int)(z / 10f), 0, Cells.Count - 1)].y : 0f, come = S(h, 0f, 0.18f);
                    for (int i = -4; i <= 4; i++)
                    {
                        float b = Mathf.Repeat(Mathf.Sin(j * 12.9f + i * 78.2f) * 43.7f, 1f), c = Mathf.Repeat(b * 91.3f, 1f);
                        if (Mathf.Abs(i) > 2.6f + 1.6f * b) continue;
                        float ember = (1f - S(h, 1.6f + 1.2f * c, 3.2f + 1.4f * c)) * (0.6f + 0.4f * Mathf.Sin(t * (3f + 4f * b) + j * 2f + i));
                        if (ember > 0.05f) Box(new Vector3(i * 4.6f + (b - 0.5f) * 1.4f, ground + 0.45f, z), new Vector3(1.2f + 2.2f * c, 0.7f, 3.6f * come), b < 0.5f ? 0xff5a18 : 0xff8a22, 1.75f * ember);
                    }
                    if (j % 3 != 0) continue;
                    float e = S(h, 0f, 0.1f) * (1f - S(h, 1.5f, 3.3f)) * (1f + 1.3f * Bell(h, 0.14f, 0.14f));
                    for (int i = 0; i < 4; i++)
                        Tongue(new Vector3((i - 1.5f) * 8f + Mathf.Sin(j * 3f + i) * 2.5f, ground + 0.4f, z + Mathf.Sin(i * 4f + j) * 3f), e * (6.5f + 3.2f * Mathf.Sin(t * 10f + j * 1.3f + i * 2f) + 1.8f * Mathf.Cos(t * 14.3f + i * 5f + j)), 3.2f, t * 8f + i + j);
                }
            for (int i = 0; i < 3; i++)
            {
                float z = BandFrom + 40f + 70f * i, h = t - Bird.Reaches(z);
                Lamp(new Vector3(0f, 9f, z), 0xff7426, S(h, 0f, 0.08f) * (1f - S(h, 1.6f, 3.8f)) * (1.1f + 0.14f * Mathf.Sin(t * 13f + z)) + 1.2f * Bell(h, 0.12f, 0.12f), 60f);
            }
            // O coração, que apaga num sopro.
            float heart = P(t, PhoenixBird.Fades + 0.5f, PhoenixBird.Fades + 1.05f, PhoenixBird.Fades + 1.2f, PhoenixBird.Fades + 1.3f);
            if (heart > 0.02f)
                for (int j = 0; j < 14; j++)
                {
                    float a = j * 2.4f + t * 9f, y = j / 6.5f - 1f, r = Mathf.Sqrt(Mathf.Max(0f, 1f - y * y));
                    Box(at + new Vector3(r * Mathf.Cos(a), y, r * Mathf.Sin(a)) * 4.2f * heart, 2.4f * heart, j % 2 != 0 ? 0xfff6c8 : 0xffd66a, 2f, Quaternion.Euler(j * 40f, t * 200f, 0f));
                }
        }

        void Wave(Vector3 c, float q, float radius, int rgb, float wide)
        {
            if (q > 0f && q < 1f && Fade > 0.5f) Curve(c, radius * (1f - Mathf.Pow(1f - q, 3f)), rgb, wide * (1f - q), 2.1f, Quaternion.identity, 56);
        }

        /// <summary>O selo dela: três anéis, dezesseis runas e a ave de asas abertas, desenhados no chão pelo fogo.</summary>
        void Emblem(float t)
        {
            float k = S(t, 0.5f, 1.7f), leave = (1f - S(t, 3.9f, 4.7f)) * Fade;
            if (k <= 0f || leave <= 0.02f) return;
            Vector3 c = PhoenixBird.Seal + new Vector3(0f, 0.55f, 12f);
            float g = (1.5f + S(t, 1.85f, 2.05f) + 0.35f * Mathf.Sin(t * 9f)) * leave + 0.3f, w = 0.95f * leave;
            int rgb = t < 1.92f ? 0xff9a2e : 0xffc04a;
            Curve(c, 34f, rgb, w, g, Quaternion.identity, 72, k, -Mathf.PI * 0.5f);
            Curve(c, 30.6f, rgb, w * 0.6f, g, Quaternion.identity, 72, Sat(k * 1.15f - 0.1f), Mathf.PI * 0.5f);
            Curve(c, 17f, rgb, w * 0.6f, g, Quaternion.identity, 72, Sat(k * 1.5f - 0.5f));
            for (int j = 0; j < 16; j++)
            {
                float q = Sat(k * 2.2f - 0.9f - j * 0.05f), a = j * Mathf.PI / 8f + 0.12f * t;
                if (q <= 0f) continue;
                Vector3 v = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)), b = new Vector3(-Mathf.Sin(a), 0f, Mathf.Cos(a)), p = c + v * 25.6f;
                Rod(p - v * 3f * q, p + v * 3f * q, w * 0.8f, rgb, g);
                if (j % 2 != 0)
                {
                    Rod(p, p + b * 2.4f * q + v * 2f * q, w * 0.7f, rgb, g);
                    Rod(p - v * 1.5f, p - b * 2.2f * q - v * 2.8f * q, w * 0.7f, rgb, g);
                }
                else
                {
                    Rod(p + v * 3f * q - b * 1.8f * q, p + v * 3f * q + b * 1.8f * q, w * 0.7f, rgb, g);
                    Rod(p - b * 1.6f * q, p + b * 1.6f * q, w * 0.6f, rgb, g);
                }
            }
            float draw = Sat(k * 2f - 1f);
            if (draw <= 0f) return;
            for (int line = 0; line < Bird2D.Length; line++)
                for (int i = 0; i + 1 < Bird2D[line].Length; i++)
                {
                    Vector2 a = Bird2D[line][i], b = Vector2.Lerp(a, Bird2D[line][i + 1], draw);
                    Rod(c + new Vector3(a.x, 0f, -12f - a.y), c + new Vector3(b.x, 0f, -12f - b.y), w * 0.95f, 0xffd66a, g + 0.3f);
                }
        }

        static readonly Vector2[][] Bird2D =
        {
            new[] { new Vector2(0, -9), new Vector2(3, -3), new Vector2(9, -7), new Vector2(14, -3), new Vector2(9, 1), new Vector2(3, 2) },
            new[] { new Vector2(0, -9), new Vector2(-3, -3), new Vector2(-9, -7), new Vector2(-14, -3), new Vector2(-9, 1), new Vector2(-3, 2) },
            new[] { new Vector2(3, 2), new Vector2(4, 9), new Vector2(0, 13), new Vector2(-4, 9), new Vector2(-3, 2) },
        };

        /// <summary>A cura dela no chão (cena própria, com o círculo na origem): a cinza dourada que desce, os anéis e as hastes.</summary>
        public void Mend(float age, float left, float radius)
        {
            Wave(Vector3.up * 0.7f, age / 0.7f, radius, 0xffe07a, 1.5f);
            Wave(Vector3.up * 0.9f, (age - 0.18f) / 0.7f, radius * 0.7f, 0xfff3b8, 1.1f);
            float v = S(age, 0f, 0.4f) * S(left, 0f, 0.8f);
            Curve(Vector3.up * 0.5f, radius, 0xffc247, 0.6f * v, 1.7f, Quaternion.identity, 60);
            for (int i = 0; i < 18; i++)
            {
                float a = i * Mathf.PI / 9f + age * 0.7f, h = v * (11f + 5f * Mathf.Sin(age * 5f + i * 2.1f));
                Box(new Vector3(radius * Mathf.Cos(a), h * 0.5f, radius * Mathf.Sin(a)), new Vector3(0.9f, h, 0.9f), i % 2 != 0 ? 0xffe58c : 0xffc247, 1.5f);
            }
            Lamp(Vector3.up * 14f, 0xffd067, 1.5f * v, 52f);
        }

        public void MendDust(float age, float left, float radius)
        {
            if (left < 0.5f) return;
            for (int n = Rate(7, 55f); n > 0; n--) E(MagicFx.Gold, Ring(Vector3.up, radius * 0.95f), J(2f) + new Vector3(0f, R(12f, 30f), 0f), R(0.8f, 1.4f), R(0.7f, 1.3f));
            if (age < 1.4f) for (int n = Rate(8, 120f); n > 0; n--) E(MagicFx.Gold, Ring(Vector3.up * 46f, radius * 0.7f), J(3f) + new Vector3(0f, -R(26f, 40f), 0f), 1.3f, R(0.8f, 1.3f));
        }

        /// <summary>A forja que segue acesa (cena própria, com ela na origem): o selo baixo e as labaredas.</summary>
        public void Lit(float t, float left)
        {
            float v = Mathf.Min(1f, left);
            Seal(Vector3.up * 0.4f, 20f, 0.55f * v, 0xffbc45, 0.4f * t, Quaternion.identity);
            Lamp(Vector3.up * 21f, 0xff4b16, 1.1f * v, 34f);
            for (int j = 0; j < 18; j++)
            {
                float a = j * 2.4f, y = Mathf.Repeat(t * 22f + j * 7f, 20f), w = (1f - y / 20f) * 0.7f * v;
                Box(new Vector3(7f * Mathf.Cos(a), 17f + y, 7f * Mathf.Sin(a)), new Vector3(2f * w, 6f * w, 2f * w), j % 2 != 0 ? 0xffbc45 : 0xff4b16, 2f);
            }
        }

        /// <summary>O lobo espiritual que surge (cena própria): os cubos claros em volta dele e a luz.</summary>
        public void Arrive(float age)
        {
            Lamp(Vector3.up * 5f, 0x5487ff, 1.4f * Mathf.Min(1f, age), 19f);
            float v = P(age, 0f, 0.25f, 0.5f, 0.95f);
            if (v > 0.02f)
                for (int l = 0; l < 15; l++) Box(new Vector3(8f * Mathf.Cos(l * 2.4f), 18f * Sat(age * 1.48f) + Mathf.Sin(l) * 2f, 10f * Mathf.Sin(l * 2.4f)), Vector3.one * 3.2f * v, 0x8fdcff, 1.05f);
        }

        public void Eyes(Vector3 left, Vector3 right)
        {
            Box(left, Vector3.one * 1.24f, 0x89deff, 3f);
            Box(right, Vector3.one * 1.24f, 0x89deff, 3f);
        }


        /// <summary>O Passo de brasa: o selo e a coluna de brasas na saída, a fita que atravessa, o selo na chegada.</summary>
        void Ember(float t)
        {
            for (int i = 0; i < 2; i++)
            {
                Vector3 p = T * i;
                float v = P(t, 0.25f + i * 1.12f, 1f + i * 0.95f, 1.5f + i, 2.06f + i) * Fade;
                Seal(p + Vector3.up * 0.5f, 14f, v, 0xffbc45, t * 1.7f, Quaternion.identity);
                Burst(p, (t - 1.24f - i * 0.87f) / 0.85f, 22f);
                Lamp(p + Vector3.up * 12f, 0xff4b16, 3f * v, 38f);
                for (int j = 0; j < 34; j++)
                {
                    float a = j * 2.4f + 5f * t, y = Mathf.Repeat(t * 42f + j * 9f, 38f);
                    Box(p + new Vector3(10f * Mathf.Cos(a), y, 10f * Mathf.Sin(a)), new Vector3(v, 6f * v * (1f - y / 40f), v), j % 3 != 0 ? 0xffbc45 : 0xff4b16, 2f);
                }
            }
            for (int j = 0; j < 10; j++)
                for (int l = 0; l < 15; l++)
                {
                    float q = (t - 1.31f - j * 0.019f - l * 0.014f) / 0.73f;
                    if (q <= 0f || q >= 1f) continue;
                    float a = q * 6f + j * 2.4f;
                    Box(T * q + new Vector3(6f * Mathf.Cos(a), 11f + 7f * Mathf.Sin(a) + 10f * Mathf.Sin(Mathf.PI * q), 0f), new Vector3(0.96f, 0.96f, 2.6f), l < 5 ? 0xfff3a2 : l < 10 ? 0xffbc45 : 0xff4b16, 2f - l * 0.07f);
                }
        }

        /// <summary>O jeito de cada célula, sempre o mesmo (a prévia usa sin(7,3x + 2,7z)).</summary>
        float Odd(int i) => Mathf.Sin(Cells[i].x * 1.46f + Cells[i].z * 0.54f);

        void Heal(float t)
        {
            float leave = 1f - S(t, 4.3f, 5f);
            for (int i = 0; i < Cells.Count; i++)
            {
                float r = Odd(i), start = 1.73f + 0.211f * (Rows[i] + 4f) + r * 0.21f, q = S(t, start, start + 0.51f);
                Vector3 p = Cells[i];
                float come = S(t, 0.9f, 1.4f) * Fade;
                if (q < 0.38f) Box(p + Vector3.up * 0.25f, new Vector3(9.98f, 0.5f * come, 9.98f), 0x542d49, 0.6f);
                if (q < 1f && come > 0.02f)
                    for (int k = 0; k < 2; k++)
                    {
                        Vector3 at = p + new Vector3(2.5f - 5f * k, 0f, r * 2.5f);
                        Box(at + new Vector3(0f, 1.3f * (1f - q) * come, 0f), new Vector3(1.8f, (1f - q) * 2.67f * come, 1.6f), 0x482439, 0.7f);
                        Box(at + new Vector3(0.5f, 3.4f * (1f - q) * come, r), new Vector3(1.7f, (1f - q) * 2.4f * come, 1.6f), 0x7f3668, 0.8f);
                        Box(at + new Vector3(1f, 5.1f * (1f - q) * come, 2f * r), new Vector3(1.6f, (1f - q) * 1.8f * come, 1.6f), 0xb85291, 0.85f);
                    }
                if (q > 0.15f && leave > 0.02f)
                    for (int k = 0; k < 4; k++)
                    {
                        float a = i * 2.4f + k * 1.57f;
                        Vector3 at = p + new Vector3(3.2f * Mathf.Cos(a), 0f, 3.2f * Mathf.Sin(a));
                        float h = (2.2f + 0.8f * Mathf.Sin(a * 3f)) * q * leave;
                        Box(at + Vector3.up * h * 0.5f, new Vector3(1.7f, h, 1.7f), k % 2 == 0 ? 0xbad85b : 0x6da64b, 0.75f);
                        if (r > 0.1f && k == 0) Box(at + Vector3.up * (h + 0.6f), Vector3.one * 1.9f * q * leave, i % 2 == 0 ? 0xf3efe2 : 0xf2c14e, 0.8f);
                    }
            }
            Lamp(T + Vector3.up * 8f, 0x94fa67, 0.95f * P(t, 1.82f, 2.76f, 3.39f, 4.31f) * 1.6f, 32f * Spread());
        }

        void Ball(float t)
        {
            const float impact = 2.51f;
            float v = t - impact, charge = S(t, 0.31f, 1.67f) * Fade;
            if (v < 0f)
            {
                Vector3 p = Shot(t);
                Lamp(p, 0xff741a, 3.22f * charge, 43f);
                float r = 7.2f * charge;
                for (int j = 0; j < 28; j++)
                {
                    float a = j * 2.4f + 6f * t, y = j / 14f - 1f, rad = Mathf.Sqrt(Mathf.Max(0f, 1f - y * y));
                    Box(p + r * 0.74f * new Vector3(rad * Mathf.Cos(a), y, rad * Mathf.Sin(a)), 4.2f * charge, j % 3 != 0 ? 0xff7616 : 0xffdb57, 1.65f, Quaternion.Euler(0f, j * 31f, t * 80f));
                }
                for (int j = 0; j < 3; j++)
                    Curve(p, 1.25f * r, 0xff9d28, 0.7f * charge, 2.2f, Quaternion.Euler(52f * j + 30f * t, j * 56f + 110f * t, 0f), 22, 0.73f, t * 5f);
                return;
            }
            Burst(T, v / 0.72f, 29f);
            if (v >= 0.7f) return;
            float q = v / 0.7f;
            Lamp(T + new Vector3(0f, 13f, 0f), 0xff8818, 4f * (1f - q), 65f);
            for (int j = 0; j < 22; j++)
            {
                float a = j * 2.39f;
                Box(T + new Vector3(Mathf.Cos(a) * 17f * q, 10f + 14f * q + Mathf.Sin(4f * j) * 10f * q, Mathf.Sin(a) * 16f * q - Near), (1f - q) * 14f, j % 2 != 0 ? 0xff8d28 : 0xffdc69, 2f - q, Quaternion.Euler(j * 47f, 112f * q, 0f));
            }
        }

        /// <summary>A Lança de fogo: os três selos, a haste e o risco que atravessa a linha.</summary>
        void Lance(float t)
        {
            const float impact = 2.13f;
            float v = t - impact, charge = S(t, 0.31f, 1.67f) * Fade;
            for (int j = 0; j < 3; j++)
                Seal(new Vector3(0f, 17f, 21f + 7f * j), 13f - j * 1.6f, P(t, 0.22f + 0.13f * j, 1.12f + 0.13f * j, 1.81f, 2.08f), 0xff9e36, t * 2f * (j % 2 == 0 ? 1f : -1f), Quaternion.Euler(90f, 0f, 0f));
            if (v < 0f)
            {
                Vector3 p = Shot(t), f = Vector3.forward;
                Lamp(p, 0xff741a, 3.22f * charge, 43f);
                if (charge <= 0.02f) return;
                Rod(p - f * charge * 14f, p + f * 6f, 1.66f * charge, 0xfff9af, 3.36f);
                for (int j = 0; j < 4; j++)
                {
                    float a = t * 7f + j * Mathf.PI * 0.5f;
                    var w = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                    Rod(p - f * 5f + w * 3f, p + f * 9f, 1.6f * charge, 0xff8011, 2.3f);
                    Rod(p - f * 5f + w * 3f, p - f * 12f, 1.06f * charge, 0xffbd25, 2.14f);
                }
                return;
            }
            Burst(T, v / 0.72f, 19f);
            if (v >= 0.7f) return;
            float q = v / 0.7f;
            Lamp(T + new Vector3(0f, 13f, 0f), 0xff8818, 4f * (1f - q), 65f);
            Vector3 mid = T + Vector3.up * 15f;
            Rod(mid - Vector3.forward * 33f, mid + Vector3.forward * 24f, 2.4f * (1f - q), 0xffde66, 3f);
            Curve(mid, 19f * q, 0xffbe4b, 1f - q, 2f, Quaternion.Euler(90f, 0f, 0f));
        }

        void Wall(float t)
        {
            float leave = S(t, WallEnds - 0.6f, WallEnds);
            for (int j = 0; j < Cells.Count; j++)
            {
                Vector3 p = Cells[j];
                float q = S(t, Lit(j), Lit(j) + 0.3f) * (1f - leave);
                if (q <= 0.01f) continue;
                Box(p + Vector3.up * 0.45f, new Vector3(10f, 0.7f, 8.8f), 0xff5319, q * 1.8f);
                for (int i = 0; i < 3; i++)
                {
                    float h = q * (9f + 3f * Mathf.Sin(t * 9f + j + i * 6f) + 2f * Mathf.Cos(t * 11f + i * 5f));
                    Box(p + new Vector3((i - 1) * 3.1f, h * 0.5f, 0f), new Vector3(4f, h, 6f), 0xffb623, 1.9f);
                }
                if (j % 2 == 0) Lamp(p + Vector3.up * 8f, 0xff6d17, q * (1.8f + 0.24f * Mathf.Cos(14f * t + j)), 24f);
            }
            if (Cells.Count < 2 || t > 5f) return;
            // As fissuras correm das pontas para o meio antes de o fogo subir.
            Vector3 middle = Cells[Cells.Count / 2];
            for (int side = 0; side < 2; side++)
            {
                Vector3 end = side == 0 ? Cells[0] : Cells[Cells.Count - 1], along = middle - end, prev = end;
                for (int a = 0; a < 10; a++)
                {
                    Vector3 p = end + along * (a / 9f) + new Vector3(0f, 0.42f, 10f * Mathf.Sin(a * 0.38f) * (1f - a / 14f));
                    if (t > 1.36f + 0.066f * a) Rod(prev, p, 0.75f * (1f - S(t, 4.4f, 5f)) * Fade, 0xff9e22, 2f);
                    prev = p;
                }
            }
        }

        void Cool(float t)
        {
            // Cada célula de lava esfria quando a frente passa: some o calor e fica o basalto de verdade.
            float wide = Spread();
            for (int i = 0; i < Cells.Count; i++)
            {
                float r = Odd(i), a = 1.64f + 0.246f * (Rows[i] + 4f) + r * 0.17f, hot = (1f - S(t, a, a + 0.39f)) * Fade;
                if (hot <= 0.01f) continue;
                Vector3 p = Cells[i];
                float come = S(t, 1.2f, 1.6f);
                if (come < 0.05f) continue;
                Box(p + Vector3.up * (0.6f * hot), new Vector3(10.1f, 1.2f * hot, 10.1f), r < 0f ? 0xf6440e : 0xfe7621, 1.24f * Mathf.Max(0.3f, hot));
                Box(p + Vector3.up * (1.2f * hot + 0.2f), new Vector3(9.6f, 0.42f, hot * (3.4f + 1.4f * Mathf.Sin(t * 5f + p.z))), 0xffc738, 1.75f * hot);
                if (hot < 0.99f) Box(p + Vector3.up * 1.81f, new Vector3(9.8f, 0.6f, 6f), 0xeefbff, 2f);
            }
            Lamp(T + new Vector3(0f, 5f, 14f), 0xff7133, 2f * (1f - S(t, 2f, 4f)), 43f);
            Lamp(T + new Vector3(0f, 5f, (44f * Sat((t - 1.58f) / 2f) - 20f) * wide), 0x8edbff, 2.1f * P(t, 1.46f, 1.91f, 3.42f, 4.21f), 36f * wide);
        }

        void Call(float t)
        {
            float leave = 1f - S(t, 4.3f, 5f);
            for (int i = 0; i < Cells.Count; i++)
            {
                Vector3 p = Cells[i];
                float dist = new Vector2(p.x - T.x, p.z - T.z).magnitude / 5f, r = Odd(i);
                float hot = S(t, 1.81f + 0.35f * dist + r * 0.23f, 2.45f + 0.35f * dist + r * 0.23f) * Sat((4.6f - dist) * 1.1f) * Fade;
                float crack = S(t, 0.68f + 0.23f * dist, 1.12f + 0.22f * dist) * Fade;
                if (crack < 0.05f || leave < 0.02f) continue;
                float h = 0.58f + Mathf.Sin(t * 6f + p.z + p.x) * 0.23f * hot, wide = 5f - 0.72f * crack - 4.3f * hot;
                Box(p + Vector3.up * 0.45f, new Vector3(5.01f, leave, 5.01f), 0xff4013, 1.52f * crack);
                Box(p + Vector3.up * (0.45f + h), new Vector3(wide, 1.42f * leave, wide), r > 0f ? 0x554958 : 0x3e3546, 0f);
                if (hot <= 0.01f) continue;
                Box(p + Vector3.up * (0.45f + h + 0.44f), new Vector3(5f, 1.6f * hot * leave, 5f), r < 0f ? 0xf6440e : 0xfe7621, 1.24f * hot);
                Box(p + Vector3.up * (0.45f + h + 1.25f), new Vector3(4.8f, 0.42f * leave, hot * (2f + Mathf.Sin(t * 5f + p.z))), 0xffc738, 1.75f * hot);
            }
            Lamp(T + Vector3.up * 9f, 0xff6616, 3.16f * S(t, 0.96f, 2.25f) * leave, 59f);
            Burst(T, t - 1.96f, 27f);
            for (int j = 0; j < 15; j++)
            {
                float q = Sat((t - 1.38f - j * 0.026f) / 1.35f), a = j * 2.4f;
                Box(T + new Vector3(19f * Mathf.Cos(a), 19f * 4f * q * (1f - q), 19f * Mathf.Sin(a)), 3.44f * Mathf.Sin(q * Mathf.PI) * Fade, 0x5d4347, 0f, Quaternion.Euler(j * 34f, t * 167f, 0f));
            }
        }

        void Dragon(float t)
        {
            Seal(new Vector3(0f, 0.48f, 10f), 23f, P(t, 0.22f, 1.4f, 3.48f, 4.87f), 0xffa43e, t * 0.7f, Quaternion.identity);
            Vector3 under = Vector3.Lerp(new Vector3(0f, 0.46f, 10f), new Vector3(T.x, T.y + 0.46f, T.z), Mathf.Max(0.35f, 1f - 34f / Mathf.Max(50f, T.magnitude)));
            Seal(under, 29f, P(t, 0.87f, 1.94f, 3.59f, 4.84f), 0xff8b3f, -t * 0.55f, Quaternion.identity);
            Vector3 hand = Pose.Hand;
            for (int j = 0; j < 3; j++)
            {
                Vector3 prev = Nose;
                for (int a = 0; a < 35; a++)
                {
                    float u = (a + 1) / 35f;
                    Vector3 p = Vector3.Lerp(Nose, hand, u) + new Vector3(Mathf.Sin(8f * u + t * 4f + j * 2.09f) * 8f, Mathf.Cos(8f * u + t * 4f + j * 2.09f) * 6f - 12f, 0f) * Mathf.Sin(Mathf.PI * u);
                    float strength = Mathf.Sin(Mathf.PI * Sat((t - 1.37f - j * 0.143f - u * 0.94f) / 1.58f)) * Fade;
                    if (strength > 0.08f) Rod(prev, p, strength * (j != 0 ? 0.78f : 1.28f), j != 0 ? 0xffbe63 : 0xff641c, 2.35f);
                    prev = p;
                }
            }
            float relax = S(t, 1.38f, 4.18f);
            Lamp(Nose, 0xff4b19, 2.4f * (1f - relax) * S(t, 0f, 0.4f), 40f);
            Lamp(hand, 0xffc962, 2.7f * Bell(t, 3.27f, 0.8f), 45f);
        }
    }
}
