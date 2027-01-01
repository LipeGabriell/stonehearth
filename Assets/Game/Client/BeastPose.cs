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
    /// Onde ficam as juntas de um quadrúpede e o tamanho da passada dele (voxels do modelo). As mesmas medidas
    /// repartem o corpo no gerador (Tools/voxart/rigs.py e fauna.py).
    /// </summary>
    public struct BeastFrame
    {
        /// <summary>O alto da canela da frente e de trás: x de cada lado (o esquerdo, o direito), y, z.</summary>
        public float Left, Right, Shin, Front, Back;
        /// <summary>O quadril de trás fica mais para dentro (urso).</summary>
        public float Inner;
        public float Thigh, Chest;
        /// <summary>(y, z) da base do pescoço (só o cervo tem), da cabeça, do queixo e da cauda.</summary>
        public float2 Neck, Head, Jaw, Tail;
        public float Stride, Stance, Lift;
        /// <summary>O porte perto do adulto (1): encolhe os balanços do corpo.</summary>
        public float Size;
        /// <summary>Quanto da cabeça baixa cabe nele (o filhote, de pescoço curto, chega ao chão antes); 0 vale 1.</summary>
        public float Graze;

        static BeastFrame Canine(float2 head, float2 jaw) => new BeastFrame
        {
            Left = -3f, Right = 3f, Shin = 5f, Front = 7f, Back = -7f, Thigh = 4f, Chest = 10f, Head = head, Jaw = jaw, Tail = new float2(12f, -11f),
            Stride = 16f, Stance = 0.56f, Lift = 2.5f, Size = 1f,
        };

        static BeastFrame Ursine(float ahead) => new BeastFrame
        {
            Left = -8f, Right = 8f, Inner = 1f, Shin = 5f, Front = 12f + ahead * 0.67f, Back = -10f, Thigh = 7f, Chest = 14f, Head = new float2(19f, 16f + ahead), Jaw = new float2(15f, 20f + ahead),
            Stride = 18f, Stance = 0.69f, Lift = 2.2f, Size = 1f,
        };

        public static readonly BeastFrame Wolf = Canine(new float2(14f, 11f), new float2(13f, 17f)), SnowWolf = Canine(new float2(15f, 11f), new float2(15f, 17f));
        static BeastFrame Pup(float2 head, float graze) => new BeastFrame
        {
            Left = -2f, Right = 2f, Shin = 2.5f, Front = 3f, Back = -3f, Thigh = 3f, Chest = 6f, Head = head, Jaw = new float2(8f, 11f), Tail = new float2(7f, -7f),
            Stride = 7f, Stance = 0.56f, Lift = 1.4f, Size = 0.55f, Graze = graze,
        };
        public static readonly BeastFrame WolfPup = Pup(new float2(8f, 6f), 0.6f), SnowPup = Pup(new float2(9f, 6f), 0.38f);
        public static readonly BeastFrame Bear = Ursine(0f), Polar = Ursine(3f);
        public static readonly BeastFrame Cub = new BeastFrame
        {
            Left = -4.5f, Right = 4.5f, Shin = 3f, Front = 4.5f, Back = -4.5f, Thigh = 4f, Chest = 8f, Head = new float2(10f, 8f), Jaw = new float2(9f, 13f),
            Stride = 8f, Stance = 0.69f, Lift = 1.3f, Size = 0.5f,
        };
        public static readonly BeastFrame Stag = new BeastFrame
        {
            Left = -3f, Right = 4f, Shin = 7f, Front = 9f, Back = -8f, Thigh = 5f, Chest = 15f, Neck = new float2(16f, 9f), Head = new float2(22f, 12f), Jaw = new float2(22f, 20f),
            Stride = 19f, Stance = 0.61f, Lift = 3.6f, Size = 1f,
        };
        public static readonly BeastFrame Doe = new BeastFrame
        {
            Left = -2.5f, Right = 2.5f, Shin = 7f, Front = 7f, Back = -6f, Thigh = 5f, Chest = 13.5f, Neck = new float2(14f, 7f), Head = new float2(19f, 10f), Jaw = new float2(19f, 18f),
            Stride = 17f, Stance = 0.61f, Lift = 3.4f, Size = 0.9f, Graze = 0.93f,
        };
        public static readonly BeastFrame Fawn = new BeastFrame
        {
            Left = -2.5f, Right = 2.5f, Shin = 4f, Front = 3.5f, Back = -3.5f, Thigh = 3.5f, Chest = 9f, Neck = new float2(9.5f, 4f), Head = new float2(13f, 7f), Jaw = new float2(13f, 14f),
            Stride = 8f, Stance = 0.61f, Lift = 2f, Size = 0.6f, Graze = 0.46f,
        };

        public static BeastFrame Of(int kind) => kind == BeastPose.Wolf ? Wolf : kind == BeastPose.Bear ? Bear : Stag;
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
        /// <summary>Quanto o corpo se ergue sentado (graus).</summary>
        const float SitPitch = 24f;
        const int Body = 0, Neck = 1, Head = 2, Jaw = 3, Tail = 4, Thigh = 5, Shin = 9, Paw = 13;

        /// <summary>A forma (lobo, urso, cervo, coruja).</summary>
        public int Kind;
        /// <summary>As medidas do corpo; sem elas, as do adulto da forma (as do Druida).</summary>
        public BeastFrame Frame;
        /// <summary>De cabeça baixa: pastando, farejando ou comendo (0 a 1).</summary>
        public float Feed;
        /// <summary>De passo a galope (0 a 1).</summary>
        public float Run;
        /// <summary>EXTRA-13, o bicho acalmado (0 a 1): sentado; encolhido, de cabeça baixa e rabo entre as pernas;
        /// sacudindo a cabeça; e na meia-volta em passinhos.</summary>
        public float Sit, Cower, Shy, Shuffle;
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
        public static float StrideOf(int kind) => BeastFrame.Of(kind).Stride;

        /// <summary>No galope a pata fica menos tempo no chão, e a passada cresce quase na mesma conta: o alcance da perna
        /// não aumenta, e a pata apoiada continua no lugar.</summary>
        static float Stance(in BeastFrame f, float run) => math.lerp(f.Stance, 0.34f, run);
        public static float StrideOf(in BeastFrame f, float run) => f.Stride * f.Stance / Stance(f, run) * (1f - 0.25f * run);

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
        static float3 Step(int kind, in BeastFrame f, int leg, float cycle, float run)
        {
            float stance = Stance(f, run), length = StrideOf(f, run);
            float offset = leg == 0 ? 0f : leg == 1 ? 0.5f : kind == Wolf ? (leg == 2 ? 0.5f : 0f) : kind == Bear ? (leg == 2 ? 0.74f : 0.24f) : leg == 2 ? 0.55f : 0.05f;
            // No galope as da frente vão quase juntas, e as de trás também, meia passada depois.
            offset = math.lerp(offset, leg == 0 ? 0f : leg == 1 ? 0.12f : leg == 2 ? 0.44f : 0.56f, run);
            float phase = math.frac(cycle + offset), ahead = (stance * 0.5f - phase) * length;
            if (phase < stance) return new float3(ahead, 0f, 0f);
            float q = (phase - stance) / (1f - stance), up = math.sin(math.PI * q);
            return new float3(ahead + length * q * q * (3f - 2f * q), f.Lift * (1f - 0.35f * run) * up * up, 17f * (1f - 0.6f * run) * math.sin(2f * math.PI * q) * up);
        }

        /// <summary>O osso da pata de cada perna (frente esquerda e direita, trás esquerda e direita) e o meio da sola, em repouso.</summary>
        public static (int bone, float3 at) Sole(int kind, int leg) => Sole(BeastFrame.Of(kind), leg);
        public static (int bone, float3 at) Sole(in BeastFrame f, int leg) => (Paw + leg, new float3(Hip(f, leg).x, 0f, Hip(f, leg).z));

        static float3 Hip(in BeastFrame f, int leg)
        {
            float side = (leg & 1) == 0 ? f.Left : f.Right;
            return leg < 2 ? new float3(side, f.Shin, f.Front) : new float3(side - f.Inner * math.sign(side), f.Shin, f.Back);
        }

        /// <summary>Os ossos do bicho (Bones; a coruja, OwlBones).</summary>
        public void Solve(Bone[] bones)
        {
            if (Kind == Owl) { SolveOwl(bones, out _); return; }
            int n = Kind;
            BeastFrame f = Frame.Thigh > 0f ? Frame : BeastFrame.Of(n);
            float size = f.Size, feed = Feed * (f.Graze > 0f ? f.Graze : 1f), gallop = Run * Move;
            float t3 = Curve.Sin(Time, 3f);
            // O repouso é uma volta de 5,4 s: olha em volta e cheira o chão, depois fica quieto.
            float u = 2.1f + (float)(Time - 5.4 * math.floor(Time / 5.4)), idle = Wave(u, 2.1f, 2.5f, 4.6f, 5.1f) * (1f - Move) * (1f - feed) * (1f - math.max(Sit, Cower)) * (Blow == BeastBlow.None ? 1f : 0f);
            float bitten = Blow == BeastBlow.Bite ? Into : -9f, second = Blow is BeastBlow.Rear or BeastBlow.Kick ? Into : -9f, horned = Blow == BeastBlow.Horns ? Into : -9f;
            float run = 2f * math.PI * Cycle;
            float rear = Wave(second, 0f, 0.86f, 1.18f, 1.7f) * (n == Bear ? 1f : 0f), slam = n == Bear ? Bell(second, 1.76f, 0.15f) : 0f;
            float kick = n == Deer ? Wave(second, 0.57f, 0.83f, 0.94f, 1.41f) : 0f, tuck = n == Deer ? Wave(second, 0.05f, 0.51f, 0.56f, 0.83f) : 0f;
            float bite = n < Deer ? Bell(bitten, 0.94f, 0.24f) : 0f, wind = n < Deer ? Wave(bitten, 0.06f, 0.58f, 0.62f, 0.93f) : 0f;
            float horn = n == Deer ? Wave(horned, 0.12f, 0.72f, 0.85f, 1.2f) : 0f, gore = n == Deer ? Bell(horned, 1.23f, 0.18f) : 0f;
            float lean = Move * (1f - 0.7f * gallop) * (n == Wolf ? 1.5f : n == Bear ? 3.6f : 1.3f) * math.sin(run);
            float h = size * (Move * (n == Wolf ? 0.48f : n == Bear ? 0.45f : 0.67f) * -math.cos(2f * run) * (1f - gallop) + 0.23f * t3 - 1.25f * wind - 2f * slam - 1.6f * tuck)
                + size * (0.9f * gallop * math.sin(run + 0.6f) - feed * (n == Deer ? 1.2f : 1.4f) - 1.1f * Cower * (1f - 0.5f * Move));
            float pitch = Move * (n == Wolf ? 1.5f : n == Bear ? 1f : 1.7f) * math.sin(2f * run) * (1f - gallop) + 6f * wind + 5f * bite + 7f * horn - 6f * gore + 6f * slam
                + 5f * gallop * math.sin(run + 2.2f) + feed * (n == Bear ? 5f : 7f) + 5f * Cower;
            float chest = f.Chest;
            Bone root = Bone.Around(new float3(0f, chest, 0f), Bone.Turn(pitch, Move * 2f * math.sin(run), lean), new float3(-0.3f * lean, h + chest, size * (3f * bite - 1.6f * wind + 1.6f * gore)));
            if (Sit > 0f)
            {
                // A garupa desce até o peito ficar na altura em que estava, com as patas da frente retas.
                var rump = new float3(0f, f.Thigh + f.Shin, f.Back);
                root = Joint(root, rump - new float3(0f, (f.Front - f.Back) * math.sin(math.radians(SitPitch * Sit)), 0f), Bone.X(-SitPitch * Sit), rump);
            }
            if (rear > 0f) root = Joint(root, new float3(0f, 10f, -10f), Bone.X(-55f * rear));
            if (kick > 0f) root = Joint(root, new float3(0f, 12f, 9f), Bone.X(24f * kick));
            bones[Body] = root;
            Bone neck = root;
            float chew = feed * 2.5f * Curve.Sin(Time, 7f);
            if (n == Deer) neck = Joint(root, new float3(0f, f.Neck.x, f.Neck.y), Bone.Turn(42f * horn - 9f * gore + 22f * idle * Bell(u, 3.55f, 0.6f) - 13f * kick + 44f * feed + 8f * gallop, 12f * gore));
            bones[Neck] = neck;
            float look = idle * 17f * math.sin((u - 2.4f) * 2.5f) + 10f * Shy * Curve.Sin(Time, 5f);
            float nod = (n == Wolf ? 8f : n == Bear ? 10f : 13f) * idle * Bell(u, 3.45f, 0.47f) + 3f * t3 - pitch * 0.54f + 9f * bite + 28f * horn - 9f * gore + 33f * rear + feed * (n == Deer ? 26f : n == Bear ? 30f : 34f) + chew - 4f * gallop + SitPitch * Sit + Cower * (30f - 8f * Move);
            Bone head = Joint(neck, new float3(0f, f.Head.x, f.Head.y),
                Bone.Turn(nod, look + 8f * Bell(bitten, 1.32f, 0.12f) + 8f * Bell(horned, 1.32f, 0.12f), 4f * Curve.Sin(Time, 4f) * idle));
            bones[Head] = head;
            float gape = 31f * Wave(bitten, 0.27f, 0.72f, 0.84f, 1.015f) + 8f * Bell(bitten, 1.43f, 0.18f) + 12f * rear;
            bones[Jaw] = n < Deer ? Joint(head, new float3(0f, f.Jaw.x, f.Jaw.y), Bone.X(gape + 2f * math.max(0f, chew))) : head;
            bones[Tail] = n == Wolf ? Joint(root, new float3(0f, f.Tail.x, f.Tail.y), Bone.Turn((8f * Curve.Sin(Time, 4f) + 13f * Move * (1f - 1.6f * gallop)) * (1f - math.max(Sit, Cower)) - 34f * Cower + 10f * Sit,
                    math.lerp(21f * Curve.Sin(Time, 5f), 22f * Curve.Sin(Time, 8f), Sit) * (1f - Cower) + 7f * Move * math.sin(run))) : root;
            for (int j = 0; j < 4; j++)
            {
                float3 top = Hip(f, j);
                float thigh = f.Thigh;
                float3 rest = top + new float3(0f, thigh, 0f), hip = root.At(rest), step = Step(n, f, j, Cycle, gallop);
                bool front = j < 2;
                float3 foot = new float3(top.x, step.y * Move, top.z + step.x * Move);
                foot.y += 1.1f * size * Shuffle * (1f - Move) * math.max(0f, Curve.Sin(Time, 9f, j is 1 or 2 ? math.PI : 0f));
                foot.z += Sit * (front ? -1f : 4f) * size;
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
                float bend = math.min((n == Bear ? 1.5f : 3.7f) * size, math.sqrt(math.max(0f, ((reach + 0.15f) * (reach + 0.15f) - d * d) * 0.24f)));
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
