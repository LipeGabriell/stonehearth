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
            bool druid = Scene <= MagicScene.HealLand;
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

        static readonly int[] Accent = { 0xbedc5a, 0xffd687, 0x99e282, 0xff993d, 0xff993d, 0xff993d, 0xff993d, 0xff993d, 0xff993d, 0xff993d };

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
            }
        }

        /// <summary>A largura do corpo na cena: no Passo de brasa ele se estreita, some e reaparece.</summary>
        public float Wide(float t) => Scene == MagicScene.Step ? 1f - P(t, 0.99f, 1.44f, 2.1f, 2.52f) : 1f;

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
