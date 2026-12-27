using Unity.Mathematics;

namespace Hearth.Client
{
    /// <summary>O que o corpo do dragão faz (o tempo de cada um em DragonPose).</summary>
    public enum DragonAct : byte
    {
        /// <summary>Em terra, as asas recolhidas.</summary>
        Idle,
        /// <summary>No ninho: o mesmo repouso, devagar.</summary>
        Sleep,
        /// <summary>No ar, batendo as asas.</summary>
        Fly,
        Roar,
        /// <summary>O sopro, no chão ou no ar.</summary>
        Breath,
        /// <summary>A queda: sobe, sopra o cone, despenca, fica desorientado.</summary>
        Dive,
        /// <summary>O golpe de asas com as duas pisadas; se ele decola, a decolagem depois da batida.</summary>
        WingBeat,
    }

    /// <summary>Os quatro atrasos de uma asa e os dos dedos: o ombro começa, a ponta chega depois.</summary>
    public struct WingPose : System.IEquatable<WingPose>
    {
        /// <summary>A força da batida (de -1 embaixo a 1 em cima) no ombro, no cotovelo, no pulso e na membrana.</summary>
        public float4 Drive;
        /// <summary>A mesma, nas três juntas (linhas) de cada um dos cinco dedos (colunas, 4 e mais 1).</summary>
        public float3x4 Fingers;
        public float3 LastFinger;
        /// <summary>1: aberta; 0: recolhida.</summary>
        public float Open;
        /// <summary>Graus a mais nos dedos no choque da batida.</summary>
        public float Snap;

        public float Finger(int k, int j) => k < 4 ? Fingers[k][j] : LastFinger[j];

        public bool Equals(WingPose o) => Drive.Equals(o.Drive) && Fingers.Equals(o.Fingers) && LastFinger.Equals(o.LastFinger) && Open == o.Open && Snap == o.Snap;

        public static WingPose Lerp(in WingPose a, in WingPose b, float t) => new WingPose
        {
            Drive = math.lerp(a.Drive, b.Drive, t),
            Fingers = new float3x4(math.lerp(a.Fingers.c0, b.Fingers.c0, t), math.lerp(a.Fingers.c1, b.Fingers.c1, t), math.lerp(a.Fingers.c2, b.Fingers.c2, t), math.lerp(a.Fingers.c3, b.Fingers.c3, t)),
            LastFinger = math.lerp(a.LastFinger, b.LastFinger, t),
            Open = math.lerp(a.Open, b.Open, t),
            Snap = math.lerp(a.Snap, b.Snap, t),
        };
    }

    /// <summary>
    /// As poses do Rubro (e do errante) aprovadas em 26/12, portadas das prévias do Astra: repouso, rugido e
    /// sopro de preview_rubro_furia2.py, o voo de preview_rubro_asa4.py, a queda de preview_queda.py, o golpe
    /// de asas de preview_asas_pisadas.py. As curvas e os números são os de lá, em voxels e graus; `t` é o
    /// relógio das voltas que se repetem e `s` o segundo da prévia dentro do ato (0: o efeito acontece).
    /// </summary>
    public struct DragonPose
    {
        public const int Body = 0, Neck = 1, Head = 2, Jaw = 3, Tail = 4, Tip = 5, Left = 6, Right = 7, Hind = 8, Bones = 9;

        /// <summary>O preparo de cada ato na prévia (segundos): o jogo estica ou encurta para o aviso dele.</summary>
        public const float RoarLead = 2.5f, BreathLead = 1.5f, WingLead = 2.16f;
        /// <summary>A primeira pisada do golpe de asas (a segunda é a batida).</summary>
        public const float FirstStomp = 1.06f;
        /// <summary>A queda, contada do começo: quando sopra, quando despenca, quando bate no chão, quando se recupera.</summary>
        public const float DiveBreath = 2.24f, DiveFall = 4.36f, DiveHit = 5.8f, DiveUp = 7.8f, DiveEnd = 8.8f;
        /// <summary>Quanto a prévia do rugido e do sopro segue depois do efeito.</summary>
        public const float After = 1.7f;

        public float Side, Rise, Ahead, Yaw, Bank, Tilt;
        public float NeckX, NeckY, HeadX, HeadY, HeadZ, JawX, TailY, TipX, TipY;
        /// <summary>As pernas recolhidas no voo (0 a 1), e quanto os pés ficam presos no chão (0 a 1).</summary>
        public float Tuck, Planted;
        /// <summary>As pisadas: quanto cada pata da frente está no alto.</summary>
        public float LiftLeft, LiftRight;
        public WingPose Wing;

        static float Wave(float t, float a, float b, float c, float d) => Curve.Wave(t, a, b, c, d);
        static float Phase(float t, float a, float b) => Curve.Smooth(t, a, b);
        static float Bell(float t, float m, float w) => Curve.Bell(t, m, w);

        public static DragonPose Lerp(in DragonPose a, in DragonPose b, float t) => new DragonPose
        {
            Side = math.lerp(a.Side, b.Side, t), Rise = math.lerp(a.Rise, b.Rise, t), Ahead = math.lerp(a.Ahead, b.Ahead, t),
            Yaw = math.lerp(a.Yaw, b.Yaw, t), Bank = math.lerp(a.Bank, b.Bank, t), Tilt = math.lerp(a.Tilt, b.Tilt, t),
            NeckX = math.lerp(a.NeckX, b.NeckX, t), NeckY = math.lerp(a.NeckY, b.NeckY, t),
            HeadX = math.lerp(a.HeadX, b.HeadX, t), HeadY = math.lerp(a.HeadY, b.HeadY, t), HeadZ = math.lerp(a.HeadZ, b.HeadZ, t),
            JawX = math.lerp(a.JawX, b.JawX, t), TailY = math.lerp(a.TailY, b.TailY, t), TipX = math.lerp(a.TipX, b.TipX, t), TipY = math.lerp(a.TipY, b.TipY, t),
            Tuck = math.lerp(a.Tuck, b.Tuck, t), Planted = math.lerp(a.Planted, b.Planted, t),
            LiftLeft = math.lerp(a.LiftLeft, b.LiftLeft, t), LiftRight = math.lerp(a.LiftRight, b.LiftRight, t),
            Wing = WingPose.Lerp(a.Wing, b.Wing, t),
        };

        // ------------------------------------------------------------------ as asas

        /// <summary>A batida do ombro num instante (os `drive` das prévias).</summary>
        static float Drive(DragonAct act, double t, float s)
        {
            switch (act)
            {
                case DragonAct.Fly:
                    return Curve.Sin(t, 2f * math.PI / 1.8f);
                case DragonAct.Dive:
                {
                    if (s >= 5.68f) return 0.84f - 1.07f * Phase(s, 5.68f, 6.14f) + 0.2f * Phase(s, 6.14f, 6.57f) + 0.04f * math.sin(5f * s);
                    float beat = math.sin(2f * math.PI * s / 1.46f + 0.95f), tuck = Wave(s, 4f, 4.56f, 6.65f, 7.38f);
                    return beat * (1f - tuck) + tuck * (0.28f + 0.56f * Wave(s, 5.32f, 5.67f, 5.73f, 6.13f));
                }
                case DragonAct.WingBeat:
                    return -0.16f + 1.16f * Phase(s, 0f, 1.62f) - 1.77f * Phase(s, 1.62f, 2.18f) + 1.18f * Phase(s, 2.19f, 3.15f) - 0.57f * Phase(s, 3.15f, 4.42f);
                default:
                    return -0.16f + 0.03f * Curve.Sin(t, act == DragonAct.Sleep ? 1.4f : 3.6f, -0.6f);
            }
        }

        static WingPose Wings(DragonAct act, double t, float s)
        {
            float At(float lag) => Drive(act, t - lag, s - lag);
            float3 Finger(int k) => new float3(At(0.13f + k * 0.018f), At(0.215f + k * 0.018f), At(0.3f + k * 0.018f));
            var w = new WingPose
            {
                Drive = new float4(At(0f), At(0.105f), At(0.225f), At(0.32f)),
                Fingers = new float3x4(Finger(0), Finger(1), Finger(2), Finger(3)),
                LastFinger = Finger(4),
            };
            switch (act)
            {
                case DragonAct.Fly: w.Open = 1f; break;
                case DragonAct.Dive: w.Open = 1f - 0.88f * Wave(s, 4.08f, 4.69f, 5.32f, 5.74f) - 0.94f * Phase(s, 6.06f, 7.16f); break;
                case DragonAct.WingBeat: w.Open = Wave(s, 0.03f, 1.68f, 2.88f, 4.46f); w.Snap = 9f * Bell(s, 2.34f, 0.38f); break;
            }
            return w;
        }

        // ------------------------------------------------------------------ os atos

        static DragonPose Rest(double t, bool asleep)
        {
            float slow = asleep ? 0.4f : 1f, idle = Curve.Sin(t, 3.6f * slow), breath = Curve.Sin(t, 3.6f * slow, -0.6f);
            return new DragonPose
            {
                Planted = 1f, HeadX = 1.8f * breath, NeckX = 1.8f * idle, Tilt = 1.2f * idle * slow, Rise = 0.55f * breath,
                TailY = 7f * slow * Curve.Sin(t, 2.9f * slow, -0.6f), TipX = 4f * slow * Curve.Sin(t, 3f * slow, math.PI / 2f), TipY = 10f * slow * Curve.Sin(t, 2.9f * slow, -1.32f),
                Wing = Wings(asleep ? DragonAct.Sleep : DragonAct.Idle, t, 0f),
            };
        }

        static DragonPose Flying(double t)
        {
            const float w = 2f * math.PI / 1.8f;
            return new DragonPose
            {
                Rise = -3.1f * Curve.Sin(t, w, -0.49f), Tilt = 2.65f * Curve.Sin(t, w, -0.73f), Tuck = 1f,
                HeadX = 2f * Curve.Sin(t, w, -1.5f), NeckX = 2f * Curve.Sin(t, w, -0.9f),
                TailY = 7f * Curve.Sin(t, w, -0.6f), TipX = 4f * Curve.Sin(t, w, math.PI / 2f), TipY = 10f * Curve.Sin(t, w, -1.32f),
                Wing = Wings(DragonAct.Fly, t, 0f),
            };
        }

        /// <summary>O rugido e o sopro: recolhe o pescoço no preparo e o solta no efeito, sobre o repouso ou o voo.</summary>
        static void Throw(ref DragonPose p, bool breath, double t, float s)
        {
            float lead = breath ? BreathLead : RoarLead, amp = breath ? -1f : 1f, strength = breath ? 0.94f : 1f;
            float Pull(float x) => Wave(x, -lead, -0.17f, -0.18f, 0.2f);
            float Go(float x) => 0.84f * Bell(x, 0.26f, 0.39f) + 0.38f * Bell(x, 0.63f, 0.52f) - 0.14f * Bell(x, 1.16f, 0.25f);
            // O sino não chega a zero: some nas pontas, para emendar no repouso.
            float ends = Phase(s, -lead, -lead + 0.2f) * (1f - Phase(s, After - 0.3f, After));
            float load = Wave(s, -lead, -0.13f, -0.12f, 0.52f);
            p.Tilt += ends * amp * (4f * Pull(s + 0.13f) - 6f * Go(s + 0.14f));
            p.Rise += ends * (-1.7f * Pull(s + 0.08f) + 1.7f * Go(s + 0.15f));
            p.NeckX += ends * amp * (9f * Pull(s + 0.05f) - 16f * Go(s + 0.045f));
            p.HeadX += ends * amp * (11f * Pull(s - 0.035f) - 23f * Go(s - 0.07f)) * strength;
            p.HeadY += ends * 3f * Curve.Sin(t, 2.8f) * load;
            if (breath)
            {
                p.HeadX += 10f * Wave(s, 0.14f, 0.48f, 0.89f, 1.31f);
                p.JawX = 6f * load + 27f * Wave(s, -0.13f, 0.2f, 0.85f, 1.35f);
            }
            else p.JawX = 4f * load + Wave(s, -0.08f, 0.22f, 0.55f, 1.15f) * (32f + 3f * math.sin(16f * s));
        }

        /// <summary>A queda, no segundo `s` da prévia. O lugar no mundo é o do jogo; aqui só o que o corpo faz em volta dele.</summary>
        static DragonPose Diving(double t, float s)
        {
            float rise = Phase(s, 0f, 1.98f), blow = Wave(s, 1.8f, 2.32f, 3.94f, 4.34f), stun = Wave(s, DiveHit, 6.02f, 7.46f, DiveUp), hit = Bell(s, 5.93f, 0.115f);
            float drop = math.min(1f, math.max(0f, s - DiveFall) / 1.44f), sway = math.sin((s - DiveHit) * 7f) * stun;
            float slid = 1f - math.lengthsq(1f - Curve.Line(s, DiveHit, 6.01f));
            return new DragonPose
            {
                // Cai um pouco antes do ponto e escorrega até ele.
                Ahead = 19f * (slid - drop * drop),
                Rise = 2f * math.sin(s * 4.3f) * (1f - Phase(s, 4f, 4.6f)) - 4f * hit - 1.6f * stun,
                Tilt = -11f * (1f - rise) + 9f * blow + 46f * Wave(s, 4.17f, 5.24f, 5.41f, DiveHit) + 6f * hit + 3f * stun,
                // No choque, 18 graus e não os 21 da prévia: com 21 a pele do pescoço dobrava sobre si.
                NeckX = 14f * blow - 12f * Bell(s, 1.8f, 0.3f) - 9f * Bell(s, 5.48f, 0.25f) + 18f * hit + stun * (24f + 4f * math.sin(s * 9f)),
                NeckY = 18f * sway,
                HeadX = 17f * blow - 5f * math.sin(s * 3f) * (1f - Phase(s, DiveUp, DiveEnd)) + 11f * stun,
                HeadY = 12f * sway + 10f * Wave(s, 7.49f, 7.61f, 7.85f, 8.1f) * math.sin(s * 24f),
                HeadZ = -13f * sway,
                JawX = 29f * Wave(s, 2f, 2.25f, 3.88f, 4.18f) + 9f * stun,
                TailY = 7f * math.sin(2.9f * s - 0.6f), TipX = 4f * math.cos(3f * s), TipY = 10f * math.sin(2.9f * s - 1.32f),
                Tuck = 1f - Phase(s, 5.31f, 5.79f), Planted = s >= DiveHit ? 1f : 0f,
                Wing = Wings(DragonAct.Dive, t, s),
            };
        }

        /// <summary>O golpe de asas: a primeira pisada em 1,06, a segunda com a batida em 2,16.</summary>
        static DragonPose Beating(double t, float s)
        {
            float load = Wave(s, 0f, 1.64f, 1.68f, 2.2f), strike = Bell(s, 2.24f, 0.31f);
            static float Lift(float u) => Phase(u, -0.76f, -0.23f) * (1f - math.lengthsq(Curve.Line(u, -0.23f, 0f)));
            float l = Lift(s - FirstStomp), r = Lift(s - WingLead), h = Bell(s - FirstStomp, 0.085f, 0.115f), j = Bell(s - WingLead, 0.085f, 0.115f);
            return new DragonPose
            {
                Planted = 1f, LiftLeft = l, LiftRight = r,
                Side = 2.1f * (l - r), Bank = 7f * (r - l) + 3f * (h - j),
                Rise = 0.46f * math.sin(s * 3.14f) - 2.6f * load + 1.4f * strike + 2.7f * (l + r) - 2.3f * h - 3f * j,
                Tilt = 4f * load - 6f * strike - 8f * (l + r) + 6f * h + 9f * j,
                NeckX = -12f * load + 18f * strike + 4f * (l + r) + 6f * (h + j),
                HeadX = 2f * math.sin(4f * s) - 8f * load + 9f * strike,
                JawX = 23f * Wave(s, 1.5f, 1.99f, 2.35f, 2.8f),
                TailY = 7f * math.sin(2.9f * s - 0.6f), TipX = 4f * math.cos(3f * s), TipY = 10f * math.sin(2.9f * s - 1.32f),
                Wing = Wings(DragonAct.WingBeat, t, s),
            };
        }

        /// <summary>
        /// A pose de um ato. `s`: no rugido e no sopro, os segundos até o efeito (negativos no preparo); na
        /// queda e no golpe de asas, o segundo da prévia desde o começo. `leaves`: depois da batida ele decola.
        /// </summary>
        public static DragonPose Of(DragonAct act, double t, float s, bool air, bool leaves = false)
        {
            DragonPose rest = act == DragonAct.Sleep ? Rest(t, true) : air ? Flying(t) : Rest(t, false);
            switch (act)
            {
                case DragonAct.Roar:
                case DragonAct.Breath:
                    Throw(ref rest, act == DragonAct.Breath, t, s);
                    return rest;
                case DragonAct.Dive:
                {
                    // Emenda no voo no começo e no repouso em terra no fim.
                    DragonPose dive = Diving(t, s);
                    if (s < 0.4f) return Lerp(Flying(t), dive, Phase(s, 0f, 0.4f));
                    return s > DiveUp ? Lerp(dive, Rest(t, false), Phase(s, DiveUp, DiveEnd)) : dive;
                }
                case DragonAct.WingBeat:
                {
                    DragonPose beat = Beating(t, s);
                    DragonPose ground = Rest(t, false);
                    if (s < 0.3f) return Lerp(ground, beat, Phase(s, 0f, 0.3f));
                    float after = s - WingLead;
                    if (!leaves) return after > 1.7f ? Lerp(beat, ground, Phase(after, 1.7f, 2.6f)) : beat;
                    // A decolagem da V4: o impulso, as pernas recolhidas, as asas no ritmo do voo.
                    DragonPose up = Lerp(beat, Flying(t), Phase(after, 0.55f, 1.25f));
                    up.Rise += 21f * Phase(after, 0.6f, 1.38f) + 14f * Phase(after, 1.2f, 2.8f);
                    up.Tilt -= 11f * Bell(after, 1.02f, 0.47f);
                    up.Ahead += 20f * Phase(after, 0.6f, 3.3f);
                    return up;
                }
            }
            return rest;
        }

        // ------------------------------------------------------------------ os ossos

        /// <summary>Os nove ossos do corpo (voxels do modelo; o peito gira em volta de y 18).</summary>
        public void Solve(Bone[] bones)
        {
            Bone root = Bone.Around(new float3(0f, 18f, 0f), Bone.Turn(Tilt, Yaw, Bank), new float3(Side, 18f + Rise, Ahead));
            Bone neck = root.Then(Bone.Around(new float3(0f, 26f, 17f), Bone.Turn(NeckX, NeckY)));
            Bone head = neck.Then(Bone.Around(new float3(0f, 33f, 27f), Bone.Turn(HeadX, HeadY, HeadZ)));
            // De peito erguido em terra, a cauda não acompanha para dentro do chão.
            Bone tail = root.Then(Bone.Around(new float3(0f, 18f, -18f), Bone.Turn(Planted * math.max(0f, -Tilt), TailY)));
            bones[Body] = root;
            bones[Neck] = neck;
            bones[Head] = head;
            bones[Jaw] = head.Then(Bone.Around(new float3(0f, 34f, 36f), Bone.X(JawX)));
            bones[Tail] = tail;
            bones[Tip] = tail.Then(Bone.Around(new float3(0f, 11f, -36f), Bone.Turn(TipX, TipY)));
            Bone fore = root.Then(Bone.Around(new float3(0f, 12f, 14f), Bone.X(53f * Tuck)));
            Bone back = root.Then(Bone.Around(new float3(0f, 12f, -8f), Bone.X(60f * Tuck)));
            var still = new Bone(float3x3.identity, new float3(0f, 0f, Ahead));
            bones[Left] = Foot(fore, still, -1f, LiftLeft);
            bones[Right] = Foot(fore, still, 1f, LiftRight);
            bones[Hind] = Mix(back, still, Planted);
        }

        Bone Foot(Bone tucked, Bone still, float side, float lift)
        {
            Bone stomp = Bone.Around(new float3(side * 12f, 12f, 13f), Bone.X(-19f * lift), new float3(side * (12f + 2f * lift), 12f + 11f * lift, 13f + 4f * lift));
            return Mix(tucked, still.Then(stomp), Planted);
        }

        static Bone Mix(in Bone a, in Bone b, float t) => t <= 0f ? a : t >= 1f ? b
            : new Bone(new float3x3(math.lerp(a.R.c0, b.R.c0, t), math.lerp(a.R.c1, b.R.c1, t), math.lerp(a.R.c2, b.R.c2, t)), math.lerp(a.O, b.O, t));
    }
}
