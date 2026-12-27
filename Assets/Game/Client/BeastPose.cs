using Unity.Mathematics;

namespace Hearth.Client
{
    /// <summary>Os golpes das formas do Druida.</summary>
    public enum BeastBlow : byte
    {
        None,
        /// <summary>Lobo e urso.</summary>
        Bite,
        /// <summary>O urso fica de pé e bate com as patas.</summary>
        Rear,
        /// <summary>O cervo, em quem está à frente.</summary>
        Horns,
        /// <summary>O cervo, em quem está atrás.</summary>
        Kick,
        /// <summary>A coruja mergulha com as garras.</summary>
        Talons,
    }

    /// <summary>
    /// As poses das quatro formas do Druida aprovadas em 26/12 (`critter` de preview_druida_bosque_v2.py), em
    /// voxels e graus. Os passos são contados pela distância andada: enquanto a pata está apoiada, ela recua
    /// no corpo exatamente o que o corpo avança, e o chão não desliza sob ela em velocidade nenhuma.
    /// </summary>
    public struct BeastPose
    {
        public const int Wolf = 0, Bear = 1, Deer = 2, Owl = 3;
        public const int Bones = 17, OwlBones = 9;
        const int Body = 0, Neck = 1, Head = 2, Jaw = 3, Tail = 4, Thigh = 5, Shin = 9, Paw = 13;

        /// <summary>A forma (lobo, urso, cervo, coruja).</summary>
        public int Kind;
        /// <summary>O relógio do repouso (segundos de tela em 1×).</summary>
        public double Time;
        /// <summary>Quanto está andando (0 a 1) e quantas passadas já deu.</summary>
        public float Move, Cycle;
        public BeastBlow Blow;
        /// <summary>Segundos dentro do golpe.</summary>
        public float Into;

        /// <summary>Quanto a coruja avança no mergulho (voxels).</summary>
        public const float TalonsAhead = 15f;

        /// <summary>O comprimento da passada (voxels): a distância em que as quatro patas dão um passo.</summary>
        public static float StrideOf(int kind) => kind == Wolf ? 16f : kind == Bear ? 18f : 19f;

        /// <summary>Quanto dura cada golpe, de guarda a guarda.</summary>
        public static float Seconds(BeastBlow b) => b switch
        {
            BeastBlow.Bite => 1.75f, BeastBlow.Rear => 2.15f, BeastBlow.Horns => 1.75f, BeastBlow.Kick => 1.5f, BeastBlow.Talons => 2.65f, _ => 0f,
        };

        /// <summary>Quando o golpe acerta.</summary>
        public static float Contact(BeastBlow b) => b switch
        {
            BeastBlow.Bite => 1f, BeastBlow.Rear => 1.76f, BeastBlow.Horns => 1.23f, BeastBlow.Kick => 0.88f, BeastBlow.Talons => 1.3f, _ => 0f,
        };

        static float Wave(float t, float a, float b, float c, float d) => Curve.Wave(t, a, b, c, d);
        static float Bell(float t, float m, float w) => Curve.Bell(t, m, w);

        /// <summary>Um pedaço preso num ponto do pai, girado em volta de `from` (o ponto dele no próprio referencial).</summary>
        static Bone Joint(in Bone parent, float3 at, float3x3 turn, float3 from) => parent.Then(new Bone(turn, at - math.mul(turn, from)));
        static Bone Joint(in Bone parent, float3 at, float3x3 turn) => Joint(parent, at, turn, at);

        /// <summary>Um osso da perna, de `from` a `to`: aponta para lá e se ajusta ao comprimento.</summary>
        static Bone Limb(float3 from, float3 to, float3 rest, float length)
        {
            float3 v = to - from;
            float3x3 turn = Bone.X(math.degrees(math.atan2(-v.z, -v.y)));
            turn.c1 = -v / length;
            return Bone.Around(rest, turn, from);
        }

        /// <summary>Onde está a pata na passada: para a frente do lugar dela, erguida, e inclinada.</summary>
        static float3 Step(int kind, int leg, float cycle)
        {
            float stance = kind == Wolf ? 0.56f : kind == Bear ? 0.69f : 0.61f, length = StrideOf(kind);
            float offset = leg == 0 ? 0f : leg == 1 ? 0.5f : kind == Wolf ? (leg == 2 ? 0.5f : 0f) : kind == Bear ? (leg == 2 ? 0.74f : 0.24f) : leg == 2 ? 0.55f : 0.05f;
            float phase = math.frac(cycle + offset), ahead = (stance * 0.5f - phase) * length;
            if (phase < stance) return new float3(ahead, 0f, 0f);
            float q = (phase - stance) / (1f - stance), up = math.sin(math.PI * q);
            return new float3(ahead + length * q * q * (3f - 2f * q), (kind == Wolf ? 2.5f : kind == Bear ? 2.2f : 3.6f) * up * up, 17f * math.sin(2f * math.PI * q) * up);
        }

        /// <summary>O osso da pata de cada perna (frente esquerda e direita, trás esquerda e direita) e o meio da sola, em repouso.</summary>
        public static (int bone, float3 at) Sole(int kind, int leg) => (Paw + leg, new float3(Hip(kind, leg).x, 0f, Hip(kind, leg).z));

        static float3 Hip(int kind, int leg)
        {
            float side = (leg & 1) == 0 ? -1f : 1f;
            bool front = leg < 2;
            return kind == Wolf ? new float3(3f * side, 5f, front ? 7f : -7f) : kind == Bear ? new float3((front ? 8f : 7f) * side, 5f, front ? 12f : -10f)
                : new float3(side < 0f ? -3f : 4f, 7f, front ? 9f : -8f);
        }

        /// <summary>Os ossos do bicho (Bones; a coruja, OwlBones).</summary>
        public void Solve(Bone[] bones)
        {
            if (Kind == Owl) { SolveOwl(bones, out _); return; }
            int n = Kind;
            float t3 = Curve.Sin(Time, 3f);
            // O repouso é uma volta de 5,4 s: olha em volta e cheira o chão, depois fica quieto.
            float u = 2.1f + (float)(Time - 5.4 * math.floor(Time / 5.4)), idle = Wave(u, 2.1f, 2.5f, 4.6f, 5.1f) * (1f - Move) * (Blow == BeastBlow.None ? 1f : 0f);
            float bitten = Blow == BeastBlow.Bite ? Into : -9f, second = Blow is BeastBlow.Rear or BeastBlow.Kick ? Into : -9f, horned = Blow == BeastBlow.Horns ? Into : -9f;
            float run = 2f * math.PI * Cycle;
            float rear = Wave(second, 0f, 0.86f, 1.18f, 1.7f) * (n == Bear ? 1f : 0f), slam = n == Bear ? Bell(second, 1.76f, 0.15f) : 0f;
            float kick = n == Deer ? Wave(second, 0.57f, 0.83f, 0.94f, 1.41f) : 0f, tuck = n == Deer ? Wave(second, 0.05f, 0.51f, 0.56f, 0.83f) : 0f;
            float bite = n < Deer ? Bell(bitten, 0.94f, 0.24f) : 0f, wind = n < Deer ? Wave(bitten, 0.06f, 0.58f, 0.62f, 0.93f) : 0f;
            float horn = n == Deer ? Wave(horned, 0.12f, 0.72f, 0.85f, 1.2f) : 0f, gore = n == Deer ? Bell(horned, 1.23f, 0.18f) : 0f;
            float lean = Move * (n == Wolf ? 1.5f : n == Bear ? 3.6f : 1.3f) * math.sin(run);
            float h = Move * (n == Wolf ? 0.48f : n == Bear ? 0.45f : 0.67f) * -math.cos(2f * run) + 0.23f * t3 - 1.25f * wind - 2f * slam - 1.6f * tuck;
            float pitch = Move * (n == Wolf ? 1.5f : n == Bear ? 1f : 1.7f) * math.sin(2f * run) + 6f * wind + 5f * bite + 7f * horn - 6f * gore + 6f * slam;
            float chest = n == Wolf ? 10f : n == Bear ? 14f : 15f;
            Bone root = Bone.Around(new float3(0f, chest, 0f), Bone.Turn(pitch, Move * 2f * math.sin(run), lean), new float3(-0.3f * lean, h + chest, 3f * bite - 1.6f * wind + 1.6f * gore));
            if (rear > 0f) root = Joint(root, new float3(0f, 10f, -10f), Bone.X(-55f * rear));
            if (kick > 0f) root = Joint(root, new float3(0f, 12f, 9f), Bone.X(24f * kick));
            bones[Body] = root;
            Bone neck = root;
            if (n == Deer) neck = Joint(root, new float3(0f, 16f, 9f), Bone.Turn(42f * horn - 9f * gore + 22f * idle * Bell(u, 3.55f, 0.6f) - 13f * kick, 12f * gore));
            bones[Neck] = neck;
            float look = idle * 17f * math.sin((u - 2.4f) * 2.5f);
            float nod = (n == Wolf ? 8f : n == Bear ? 10f : 13f) * idle * Bell(u, 3.45f, 0.47f) + 3f * t3 - pitch * 0.54f + 9f * bite + 28f * horn - 9f * gore + 33f * rear;
            Bone head = Joint(neck, n == Wolf ? new float3(0f, 14f, 11f) : n == Bear ? new float3(0f, 19f, 16f) : new float3(0f, 22f, 12f),
                Bone.Turn(nod, look + 8f * Bell(bitten, 1.32f, 0.12f) + 8f * Bell(horned, 1.32f, 0.12f), 4f * Curve.Sin(Time, 4f) * idle));
            bones[Head] = head;
            float gape = 31f * Wave(bitten, 0.27f, 0.72f, 0.84f, 1.015f) + 8f * Bell(bitten, 1.43f, 0.18f) + 12f * rear;
            bones[Jaw] = n < Deer ? Joint(head, n == Wolf ? new float3(0f, 13f, 17f) : new float3(0f, 15f, 20f), Bone.X(gape)) : head;
            bones[Tail] = n == Wolf ? Joint(root, new float3(0f, 12f, -11f), Bone.Turn(8f * Curve.Sin(Time, 4f) + 13f * Move, 21f * Curve.Sin(Time, 5f) + 7f * Move * math.sin(run))) : root;
            for (int j = 0; j < 4; j++)
            {
                float3 top = Hip(n, j);
                float thigh = n == Wolf ? 4f : n == Bear ? 7f : 5f;
                float3 rest = top + new float3(0f, thigh, 0f), hip = root.At(rest), step = Step(n, j, Cycle);
                bool front = j < 2;
                float3 foot = new float3(top.x, step.y * Move, top.z + step.x * Move);
                if (n == Bear && front && rear > 0f)
                {
                    float sweep = Wave(second, 0.35f, 1.06f, 1.32f, 1.72f);
                    foot = math.lerp(foot, hip + new float3(math.sign(top.x) * 1.4f, -7f + 10f * sweep, 7f + 4f * sweep), rear);
                }
                if (n == Deer && !front)
                {
                    foot = math.lerp(foot, hip + new float3(0f, 1f, -12f), kick);
                    foot.z += tuck * 4f;
                }
                float3 v = foot - hip;
                float d = math.max(0.01f, math.length(v)), reach = thigh + top.y;
                float3 unit = v / d;
                float bend = math.min(n == Bear ? 1.5f : 3.7f, math.sqrt(math.max(0f, ((reach + 0.15f) * (reach + 0.15f) - d * d) * 0.24f)));
                float3 knee = hip + v * (thigh / reach) + new float3(0f, -unit.z, unit.y) * bend * (front ? 1f : -1f);
                bones[Thigh + j] = Limb(hip, knee, rest, thigh);
                // A pata fica horizontal no apoio. No ar, no golpe, ela acompanha a canela (na prévia virava contra
                // ela, e a pele do tornozelo entrava em si).
                float shin = math.degrees(math.atan2(-(foot.z - knee.z), -(foot.y - knee.y)));
                float tilt = math.lerp(step.z * Move, shin + (front ? 30f : 0f), front ? rear : kick);
                float3 ankle = foot + math.mul(Bone.X(tilt), new float3(0f, 1.5f, 0f));
                bones[Shin + j] = Limb(knee, ankle, top, top.y - 1.5f);
                bones[Paw + j] = Bone.Around(new float3(top.x, 0f, top.z), Bone.X(tilt), foot);
            }
        }

        /// <summary>A coruja está de asas abertas (o outro corpo): voando ou no meio do mergulho.</summary>
        public bool Aloft
        {
            get
            {
                float into = Blow == BeastBlow.Talons ? Into : -9f;
                return math.max(Move, Dive(into)) > 0.025f || (into > 0.55f && into < 2.1f);
            }
        }

        static float Dive(float into) => Wave(into, 0.04f, 0.75f, 0.83f, 1.38f) + 0.55f * Wave(into, 1.39f, 1.78f, 1.89f, 2.59f);

        void SolveOwl(Bone[] bones, out bool aloft)
        {
            float into = Blow == BeastBlow.Talons ? Into : -9f, dive = Dive(into), air = math.max(Move, dive), beat = Curve.Sin(Time, 9f, 0.3f);
            aloft = Aloft;
            float h = Move * (10f + 1.35f * Curve.Sin(Time, 9f, -0.6f)) + dive * 16f;
            // Pousa adiante de onde saiu, em cima do alvo: quem a fizer lutar anda com o corpo este tanto no fim.
            float lunge = TalonsAhead * Curve.Smooth(into, 0.76f, 1.37f);
            float tilt = Move * (19f + 3f * beat) + 46f * Bell(into, 1.09f, 0.22f) - 19f * Bell(into, 1.38f, 0.14f);
            Bone root = Bone.Around(new float3(0f, 10f, 0f), Bone.Turn(tilt, 0f, Move * 4f * Curve.Sin(Time, 4f)), new float3(0f, h + 10f + 0.3f * math.max(0f, Curve.Sin(Time, 3f)), lunge));
            bones[0] = root;
            float u = 2.45f + (float)(Time - 6.0 * math.floor(Time / 6.0)), idle = (1f - math.saturate(air * 4f)) * (Blow == BeastBlow.None ? 1f : 0f);
            float turn = idle * (48f * Wave(u, 2.45f, 2.87f, 3.18f, 3.67f) - 41f * Wave(u, 3.6f, 3.99f, 4.21f, 4.74f));
            bones[1] = Joint(root, new float3(0f, 9.5f, 0f), Bone.Turn(-tilt * 0.75f, turn, 0f));
            bones[2] = Joint(root, new float3(0f, 4f, 1f), Bone.X(-45f * Bell(into, 1.34f, 0.22f)));
            float open = math.max(Curve.Smooth(air, 0f, 0.45f), Wave(into, 0.55f, 0.9f, 1.63f, 2.07f)), brake = Bell(into, 1.34f, 0.18f);
            float Angle(float lag, double time) => (1f - brake) * Curve.Sin(time - lag, 9f, 0.3f) * 36f + brake * 43f + 8f;
            for (int side = -1; side <= 1; side += 2)
            {
                int first = side > 0 ? 3 : 6;
                var pivot = new float3(side * 7f, 11f, 0f);
                // Ao fechar, a asa desce ao lado do corpo e encolhe até as penas dobradas do corpo pousado (só girada
                // para trás, como na prévia, uma entrava na outra atrás das costas).
                float shut = 1f - open;
                Bone arm = Joint(root, pivot + new float3(side * (1.7f * shut + open * math.max(0f, Angle(0f, Time) - 20f) * 0.05f), 0f, 0f), Bone.Turn(0f, side * shut * 12f, side * (Angle(0f, Time) * open - 55f * shut)) * math.lerp(0.45f, 1f, open), float3.zero);
                bones[first] = arm.Then(new Bone(float3x3.identity, -pivot));
                for (int j = 1; j <= 2; j++)
                {
                    arm = Joint(arm, new float3(side * (7f * j - 0.5f), 0f, 0f), Bone.Turn(0f, side * 5f, side * (Angle(0.105f * j, Time) - Angle(0.105f * (j - 1), Time)) * open));
                    bones[first + j] = arm.Then(new Bone(float3x3.identity, -pivot));
                }
            }
        }
    }
}
