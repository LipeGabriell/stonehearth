using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Client
{
    /// <summary>
    /// A fauna selvagem aprovada (lote G): que corpo, pelagem e porte cada bicho tem, e em que pose ele está. O passo é
    /// contado pela distância andada (a pata apoiada não desliza em velocidade nenhuma), o galope entra com a velocidade,
    /// e o corpo se inclina com o terreno. Os filhotes que acompanham a mãe na primavera só se veem. Tudo pelo relógio
    /// que para na pausa e acompanha a velocidade.
    /// </summary>
    public static class WildArt
    {
        /// <summary>O corpo de um bicho.</summary>
        public struct Look
        {
            public string Rig;
            public bool Other;
            /// <summary>BeastPose.Wolf, Bear ou Deer; <see cref="Rabbit"/> para o coelho.</summary>
            public int Kind;
            public BeastFrame Frame;
            public HopFrame Hop;
            public float Scale;
            /// <summary>Quanto o modelo vai para trás do ponto do bicho (blocos): a regra mede a distância até o focinho
            /// (a "frente" da ficha) ou, na presa, até a garupa.</summary>
            public float Back;
        }

        public const int Rabbit = 4;

        /// <summary>Os portes aprovados no lote 14: o cervo no outono, o urso macho, o filhote de guarda.</summary>
        public const float AutumnStag = 1.10f, BoarBear = 1.24f, GuardPup = 1.10f;
        /// <summary>O equipamento do lobo de guarda pela amizade: medalhão, coleira reforçada, e o peitoral quando ele ganha nome.</summary>
        public const float CollarFrom = 0.4f, HarnessFrom = HerdRules.NameFriendship;

        // O focinho e a garupa de cada adulto, em voxels do ponto do modelo.
        const float WolfNose = 24.5f, SnowNose = 22.5f, BearNose = 31.5f, PolarNose = 34.5f, StagRump = 13.5f, DoeRump = 11.5f;

        static Look Quad(string rig, bool other, int kind, in BeastFrame f, float scale = 1f) => new Look { Rig = rig, Other = other, Kind = kind, Frame = f, Scale = scale };

        /// <summary>Põe o focinho a `front` blocos do ponto do bicho.</summary>
        static Look Nose(Look l, float nose, float front) { l.Back = math.max(0f, nose * VoxMesher.VoxelSize * l.Scale - front); return l; }
        /// <summary>Põe a garupa a `front` blocos atrás dele: quem o persegue para ali.</summary>
        static Look Rump(Look l, float rump, float front) { l.Back = -math.max(0f, rump * VoxMesher.VoxelSize * l.Scale - front); return l; }

        public static Look Of(in WildAnimal a, Season season)
        {
            bool snow = a.Variant == FaunaVariant.Snow;
            switch (a.Kind)
            {
                case WildAnimalKind.Rabbit:
                    // A lebre-das-neves é a pelagem B, Nuvem.
                    return snow || a.Coat == 1 ? new Look { Rig = "rabbit_ab", Other = true, Kind = Rabbit, Hop = HopFrame.Adult, Scale = 1f }
                        : new Look { Rig = a.Coat == 2 ? "rabbit_c" : "rabbit_ab", Kind = Rabbit, Hop = HopFrame.Adult, Scale = 1f };
                case WildAnimalKind.Wolf:
                    snow |= a.Coat == WildCoats.SnowWolf;
                    bool brown = !snow && a.Coat == 1;
                    if (a.Grow > 0)
                        return Quad((snow ? "wolf_snow_pup" : "wolf_pup") + (a.Tamed ? "_guard" : ""), brown, BeastPose.Wolf, snow ? BeastFrame.SnowPup : BeastFrame.WolfPup, a.Tamed ? GuardPup : 1f);
                    string gear = !a.Tamed || a.Pet != 0 ? "" : a.Friendship >= HarnessFrom ? "_guard_3" : a.Friendship >= CollarFrom ? "_guard_2" : "_guard_1";
                    return Nose(Quad((snow ? "wolf_snow" : "wolf") + gear, brown, BeastPose.Wolf, snow ? BeastFrame.SnowWolf : BeastFrame.Wolf), snow ? SnowNose : WolfNose, 1.45f);
                case WildAnimalKind.Bear:
                    if (a.Variant == FaunaVariant.Giant) return Nose(Quad("bear_c", false, BeastPose.Bear, BeastFrame.Polar, BoarBear), PolarNose, 2.8f);
                    return Nose(Quad(a.Coat == 1 ? "bear_b" : "bear_a", false, BeastPose.Bear, BeastFrame.Bear, a.Female ? 1f : BoarBear), BearNose, 1.75f);
                default:
                    // A cabra-montês ainda não tem arte aprovada: a corça clara.
                    if (a.Variant == FaunaVariant.Goat) return Rump(Quad("doe_ab", true, BeastPose.Deer, BeastFrame.Doe), DoeRump, 1.1f);
                    return Deer(a.Coat, a.Female, season);
            }
        }

        /// <summary>O corpo de um bicho no lugar em que ele está agora (as provas, sem memória).</summary>
        public static Look Standing(in WildAnimal a, Season season) { Look l = Of(a, season); l.Back += Aside(a); return l; }

        static Look Deer(byte coat, bool female, Season season) => female
            ? Rump(Quad(coat == 2 ? "doe_c" : "doe_ab", coat == 1, BeastPose.Deer, BeastFrame.Doe), DoeRump, 1.1f)
            : Rump(Quad(coat == 2 ? "stag_c" : coat == 1 ? "stag_b" : "stag_a", false, BeastPose.Deer, BeastFrame.Stag, season == Season.Autumn ? AutumnStag : 1f), StagRump, 1.1f);

        /// <summary>O filhote que acompanha a fêmea na primavera, ou nada: a corça (metade delas), a ursa com cria e a
        /// coelha (um ou dois). `n`: qual deles.</summary>
        public static bool Young(in WildAnimal a, Season season, uint who, int n, out Look young)
        {
            young = default;
            if (a.Tamed || a.Taming || !a.Female || a.Variant == FaunaVariant.Goat) return false;
            if (a.Kind == WildAnimalKind.Bear)
            {
                if (n > 0 || !a.Cub) return false;
                young = a.Variant == FaunaVariant.Giant ? Quad("bear_cub_c", false, BeastPose.Bear, BeastFrame.Cub) : Quad("bear_cub_ab", a.Coat == 1, BeastPose.Bear, BeastFrame.Cub);
                return true;
            }
            if (season != Season.Spring) return false;
            uint roll = math.hash(new uint2(who, 0xF11C)) >> 5;
            if (a.Kind == WildAnimalKind.Deer)
            {
                if (n > 0 || roll % 2 != 0) return false;
                young = Quad(a.Coat == 2 ? "fawn_c" : "fawn_ab", a.Coat == 1, BeastPose.Deer, BeastFrame.Fawn);
                return true;
            }
            if (a.Kind != WildAnimalKind.Rabbit || n > (int)(roll % 2)) return false;
            bool white = a.Variant == FaunaVariant.Snow || a.Coat == 1;
            young = new Look { Rig = white ? "rabbit_kit_b" : a.Coat == 2 ? "rabbit_kit_c" : "rabbit_kit_a", Kind = Rabbit, Hop = white ? HopFrame.KitB : a.Coat == 2 ? HopFrame.KitC : HopFrame.KitA, Scale = 1f };
            return true;
        }

        /// <summary>Todos os corpos, cada um com o nome dele (as provas e as folhas).</summary>
        public static List<(string name, Look look)> Every()
        {
            var all = new List<(string, Look)>();
            string[] coats = { "a", "b", "c" };
            for (byte c = 0; c < 3; c++)
            {
                all.Add(("cervo-" + coats[c], Of(new WildAnimal { Kind = WildAnimalKind.Deer, Coat = c }, Season.Summer)));
                var doe = new WildAnimal { Kind = WildAnimalKind.Deer, Coat = c, Female = true };
                all.Add(("corca-" + coats[c], Of(doe, Season.Summer)));
                var hare = new WildAnimal { Kind = WildAnimalKind.Rabbit, Coat = c, Female = true };
                all.Add(("coelho-" + coats[c], Of(hare, Season.Summer)));
                for (uint who = 0; who < 64; who++)
                    if (Young(doe, Season.Spring, who, 0, out Look fawn)) { all.Add(("cervinho-" + coats[c], fawn)); break; }
                if (Young(hare, Season.Spring, 0, 0, out Look kit)) all.Add(("coelhinho-" + coats[c], kit));
            }
            string[] wolves = { "cinza", "castanho", "neve" };
            for (byte c = 0; c < 3; c++)
            {
                var wolf = new WildAnimal { Kind = WildAnimalKind.Wolf, Coat = c };
                all.Add(("lobo-" + wolves[c], Of(wolf, Season.Summer)));
                wolf.Grow = 3;
                all.Add(("lobinho-" + wolves[c], Of(wolf, Season.Summer)));
                wolf.Tamed = true;
                all.Add(("lobinho-de-guarda-" + wolves[c], Of(wolf, Season.Summer)));
                wolf.Grow = 0;
                for (int k = 0; k < 3; k++)
                {
                    wolf.Friendship = k == 0 ? 0f : k == 1 ? CollarFrom : HarnessFrom;
                    all.Add(($"lobo-de-guarda-{k + 1}-{wolves[c]}", Of(wolf, Season.Summer)));
                }
            }
            for (byte c = 0; c < 3; c++)
            {
                var bear = new WildAnimal { Kind = WildAnimalKind.Bear, Coat = c, Female = true, Cub = true, Variant = c == 2 ? FaunaVariant.Giant : FaunaVariant.Normal };
                all.Add((c == 0 ? "urso-pardo" : c == 1 ? "urso-preto" : "urso-gigante", Of(bear, Season.Summer)));
                Young(bear, Season.Spring, 0, 0, out Look cub);
                all.Add((c == 0 ? "ursinho-pardo" : c == 1 ? "ursinho-preto" : "ursinho-polar", cub));
            }
            return all;
        }

        // ------------------------------------------------------------------ o passo

        /// <summary>O que o desenho lembra de cada um: onde estava, em que ponto da passada, o golpe, a inclinação.</summary>
        sealed class Gait
        {
            public Vector3 Last;
            public float Heading;
            public double Seen = -1e9;
            public float Cycle, Move, Run, Feed, Tilt, Sit, Cower, Shy, Shuffle;
            public double NextBite, Struck = -1e9;
            public bool Met;
            public Gait[] Young;
        }

        static readonly Dictionary<Entity, Gait> s_gaits = new Dictionary<Entity, Gait>();
        static readonly List<Entity> s_lost = new List<Entity>();
        static double s_cleaned;
        static readonly Bone[] s_bones = new Bone[BeastPose.Bones];

        /// <summary>Esquece quem estava em que passo (outro mundo, os testes).</summary>
        public static void Clear() { s_gaits.Clear(); SkinnedBody.Clear(); }

        /// <summary>Anda com a distância: quanto se moveu desde a última vez, em segundos de tela.</summary>
        static void Walk(Gait g, in Look look, Vector3 at, double t, out float dt)
        {
            float gone = (float)(t - g.Seen);
            if (gone > 1f || gone < 0f) { g.Last = at; g.Move = g.Run = 0f; g.Struck = -1e9; gone = 0f; }
            g.Seen = t;
            dt = gone;
            float step = new Vector2(at.x - g.Last.x, at.z - g.Last.z).magnitude;
            g.Last = at;
            if (dt <= 0f) return;
            float speed = step / dt;
            bool walking = speed > 0.15f && speed < 14f;
            g.Move = math.saturate(g.Move + (walking ? dt : -dt) / 0.2f);
            float gallop = look.Kind == Rabbit || look.Kind == BeastPose.Bear && look.Frame.Size < 1f ? 0f : math.smoothstep(2.4f, 4.4f, speed / look.Scale);
            if (walking) g.Run += (gallop - g.Run) * math.saturate(dt * 6f);
            float stride = (look.Kind == Rabbit ? HopPose.StrideOf(look.Hop) : BeastPose.StrideOf(look.Frame, g.Run)) * VoxMesher.VoxelSize * look.Scale;
            if (walking) g.Cycle = math.frac(g.Cycle + step / stride);
        }

        /// <summary>A inclinação do corpo comprido sobre degraus: o chão debaixo das patas da frente e das de trás.</summary>
        static float TiltOf(ref VoxelReader world, Vector3 at, float heading, in Look look)
        {
            var ahead = new Vector3(Mathf.Sin(heading), 0f, Mathf.Cos(heading));
            float V = VoxMesher.VoxelSize * look.Scale, front = look.Frame.Front * V - look.Back, back = look.Frame.Back * V - look.Back;
            if (!GroundAt(ref world, at + ahead * front, out float high) || !GroundAt(ref world, at + ahead * back, out float low)) return 0f;
            return math.clamp(math.degrees(math.atan2(low - high, front - back)), -32f, 32f);
        }

        static bool GroundAt(ref VoxelReader world, Vector3 at, out float y)
        {
            var c = new int3(Mathf.FloorToInt(at.x), Mathf.FloorToInt(at.y + 0.05f) + 2, Mathf.FloorToInt(at.z));
            y = 0f;
            for (int k = 0; k < 6; k++, c.y--)
            {
                if (!world.IsLoaded(c)) return false;
                if (!world.IsSolid(c)) continue;
                y = c.y + 1;
                return true;
            }
            return false;
        }

        static Matrix4x4 Root(Vector3 at, float heading, float tilt, in Look look) =>
            Matrix4x4.TRS(at, Quaternion.Euler(tilt, heading * Mathf.Rad2Deg, 0f), Vector3.one * look.Scale)
            // Meio voxel para cima: a sola do voxel y 0 fica no chão.
            * Matrix4x4.Translate(new Vector3(0f, 0.5f * VoxMesher.VoxelSize, -look.Back / look.Scale));

        // ------------------------------------------------------------------ o desenho

        /// <summary>Um bicho do mundo e a cria dele. `t`: segundos de tela em 1×.</summary>
        public static void Draw(Entity e, in WildAnimal a, Season season, double t, ref VoxelReader world, bool near)
        {
            if (!s_gaits.TryGetValue(e, out Gait g)) s_gaits[e] = g = new Gait();
            Look look = Of(a, season);
            look.Back += Aside(a);
            Walk(g, look, a.Position, t, out float dt);
            Pose(g, a, look, e, t, dt);
            if (near && look.Kind != Rabbit)
            {
                float tilt = TiltOf(ref world, a.Position, a.Heading, look);
                g.Tilt = dt <= 0f ? tilt : g.Tilt + (tilt - g.Tilt) * math.saturate(dt * 7f);
            }
            DrawOne(look, Root(a.Position, a.Heading, g.Tilt, look), g, t, (e.Index * 37 % 97) * 0.31, e.Index * 4);
            if (!near || g.Young == null && !Young(a, season, (uint)e.Index, 0, out _)) return;
            g.Young ??= new[] { new Gait(), new Gait() };
            for (int n = 0; n < 2; n++)
                if (Young(a, season, (uint)e.Index, n, out Look young)) Follow(g.Young[n], young, a, n, e.Index, t, ref world);
        }

        /// <summary>Pastar, comer, espreitar e morder, pelo estado do jogo.</summary>
        static void Pose(Gait g, in WildAnimal a, in Look look, Entity e, double t, float dt)
        {
            float feed = 0f;
            if (a.State == WildAnimalState.Eat && !a.Moving) feed = 1f;
            else if (a.State == WildAnimalState.Hunt && a.Kind == WildAnimalKind.Wolf && !a.Running) feed = 0.25f; // espreita, de cabeça baixa
            else if (a.State == WildAnimalState.Roam && !a.Moving && a.Prey)
            {
                // Pasta uns 6 s em cada 10, cada um no seu tempo.
                float u = (float)math.frac((t + e.Index * 3.7) / 10.0);
                feed = u < 0.6f ? 1f : 0f;
            }
            // EXTRA-13: acalmado pelo Druida, ele espera sentado ou se encolhe, dá meia-volta e vai embora.
            bool sits = WildFaunaRenderSystem.Sits(a);
            g.Sit = g.Met ? g.Sit + ((sits ? 1f : 0f) - g.Sit) * math.saturate(dt * 5f) : sits ? 1f : 0f;
            g.Met = true;
            float since = WildFaunaRenderSystem.CalmedFor(a);
            g.Cower = g.Shy = g.Shuffle = 0f;
            if (since >= 0f)
            {
                float turn = WildFaunaRenderSystem.Calming(since, out g.Cower);
                g.Shy = g.Cower * (1f - turn);
                g.Shuffle = turn * (1f - turn) * 4f;
            }
            if (sits || since >= 0f) feed = 0f;
            g.Feed += (feed - g.Feed) * math.saturate(dt * 5f);
            // A mordida da regra: a recarga nova diz que ela acabou de acertar. Entra-se nela já no bote.
            if (a.State == WildAnimalState.Hunt && a.NextBite > g.NextBite && g.NextBite > 0) g.Struck = t - 0.78;
            // A patada do urso fere enquanto ele está em cima: morde em seguida.
            if (a.Kind == WildAnimalKind.Bear && a.State == WildAnimalState.Hunt && !a.Moving && t - g.Struck >= BeastPose.Seconds(BeastBlow.Bite)) g.Struck = t;
            g.NextBite = math.max(a.NextBite, 1e-6);
        }

        static void DrawOne(in Look look, Matrix4x4 root, Gait g, double t, double offset, int who)
        {
            if (look.Kind == Rabbit) new HopPose { Frame = look.Hop, Time = t + offset, Move = g.Move, Cycle = g.Cycle, Feed = g.Feed }.Solve(s_bones);
            else
            {
                float into = (float)(t - g.Struck);
                bool biting = into >= 0f && into < BeastPose.Seconds(BeastBlow.Bite) && look.Kind != BeastPose.Deer && look.Frame.Size >= 1f;
                new BeastPose
                {
                    Kind = look.Kind, Frame = look.Frame, Time = t + offset, Move = g.Move, Cycle = g.Cycle, Run = g.Run, Feed = biting ? 0f : g.Feed,
                    Blow = biting ? BeastBlow.Bite : BeastBlow.None, Into = into,
                    Sit = g.Sit, Cower = g.Cower, Shy = g.Shy * (1f - g.Move), Shuffle = g.Shuffle,
                }.Solve(s_bones);
            }
            SkinnedBody.Draw(look.Rig, s_bones, root, who, look.Other);
        }

        /// <summary>O meio do olho do lobo cinza, em voxels do modelo.</summary>
        static readonly float3 s_wolfEye = new float3(3f, 15f, 18.5f);

        /// <summary>EXTRA-13: o lobo do Chamado da alcateia, o cinza com outra tinta, a galope ou mordendo. `n`: qual deles
        /// no quadro; `room`: a distância até a borda de quem ele ataca, onde o focinho para. Devolve onde estão os olhos.</summary>
        public static (Vector3 left, Vector3 right) DrawSpirit(in SpiritWolf w, float grow, Texture2D palette, int n, float room)
        {
            const float Size = 1.12f, StridePerBlock = 2.6f; // WildSpells soma 2,6 por bloco andado
            Look look = Quad("wolf", false, BeastPose.Wolf, BeastFrame.Wolf, Size);
            look = Nose(look, WolfNose, math.clamp(room, 0.2f, 1.45f));
            look.Back *= grow;
            look.Scale = Size * grow;
            bool bites = w.Prey != Entity.Null && !w.Moving;
            double t = UnityEngine.Time.time + n * 0.4;
            new BeastPose
            {
                Kind = look.Kind, Frame = look.Frame, Time = t, Move = w.Moving ? 1f : 0f, Run = w.Moving ? 1f : 0f,
                Cycle = math.frac(w.Stride / StridePerBlock / (BeastPose.StrideOf(look.Frame, 1f) * VoxMesher.VoxelSize * Size)),
                Blow = bites ? BeastBlow.Bite : BeastBlow.None, Into = bites ? (float)(t % BeastPose.Seconds(BeastBlow.Bite)) : 0f,
            }.Solve(s_bones);
            Matrix4x4 root = Root(w.Position, w.Heading, 0f, look);
            Rig.Draw(look.Rig, s_bones, root, -100 - n, palette: palette);
            Vector3 Eye(float side) => root.MultiplyPoint3x4((Vector3)s_bones[2].At(s_wolfEye * new float3(side, 1f, 1f)) * VoxMesher.VoxelSize);
            return (Eye(-1f), Eye(1f));
        }

        /// <summary>A cria vai atrás da mãe, um pouco para o lado; fica se ela para perto. Não é do jogo: só se vê.</summary>
        static void Follow(Gait g, in Look look, in WildAnimal mother, int n, int who, double t, ref VoxelReader world)
        {
            float side = n == 0 ? 1f : -1f, away = mother.Kind == WildAnimalKind.Rabbit ? 0.9f : mother.Kind == WildAnimalKind.Bear ? 2.4f : 1.5f, behind = mother.Kind == WildAnimalKind.Bear ? 2.2f : 0.9f + 0.4f * n;
            var ahead = new Vector3(Mathf.Sin(mother.Heading), 0f, Mathf.Cos(mother.Heading));
            Vector3 place = (Vector3)mother.Position + new Vector3(ahead.z, 0f, -ahead.x) * (side * away) - ahead * behind;
            float gone = (float)(t - g.Seen);
            Vector3 at = g.Last;
            if (gone > 1f || gone < 0f || (at - place).sqrMagnitude > 100f) { at = place; g.Heading = mother.Heading; }
            else if (gone > 0f)
            {
                Vector3 to = place - at;
                to.y = 0f;
                float far = to.magnitude;
                // Parada a mãe, a cria não fica acertando o lugar.
                if (far > (g.Move > 0f ? 0.15f : 1.1f))
                {
                    float pace = math.min(far, (far > 2.5f ? 6f : far > 1.2f ? 3.4f : 1.7f) * gone);
                    at += to / far * pace;
                    g.Heading = Mathf.LerpAngle(g.Heading * Mathf.Rad2Deg, Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg, math.saturate(gone * 8f)) * Mathf.Deg2Rad;
                }
            }
            at.y = mother.Position.y;
            if (GroundAt(ref world, at, out float y)) at.y = y;
            Walk(g, look, at, t, out float dt);
            g.Feed += ((g.Move > 0.05f ? 0f : math.frac((t + who * 2.3 + n * 4) / 9.0) < 0.5 ? 1f : 0f) - g.Feed) * math.saturate(dt * 5f);
            if (ViewSlice.HidesThingAt(at.y)) return;
            DrawOne(look, Root(at, g.Heading, 0f, look), g, t, who * 0.7 + n * 1.9, who * 4 + 1 + n);
        }

        /// <summary>Um bicho numa pose dada, sem memória (bancada, provas, folhas).</summary>
        public static void Draw(in Look look, in BeastPose pose, Matrix4x4 at, int who)
        {
            BeastPose p = pose;
            p.Kind = look.Kind;
            p.Frame = look.Frame;
            p.Solve(s_bones);
            SkinnedBody.Draw(look.Rig, s_bones, at * Root(Vector3.zero, 0f, 0f, look), who, look.Other);
        }

        public static void Draw(in Look look, in HopPose pose, Matrix4x4 at, int who)
        {
            HopPose p = pose;
            p.Frame = look.Hop;
            p.Solve(s_bones);
            SkinnedBody.Draw(look.Rig, s_bones, at * Root(Vector3.zero, 0f, 0f, look), who, look.Other);
        }

        // As presas caídas desenhadas por último: onde, para que lado, e se têm galhada.
        static readonly List<(float3 at, float heading, bool stag, float scale)> s_fallen = new List<(float3, float, bool, float)>();
        static int s_fallenFrame = -1;

        /// <summary>Quem come do lado da galhada (ou das patas esticadas) do cervo fica um pouco mais longe: a regra os
        /// põe num círculo, e a presa deitada não é redonda. Blocos.</summary>
        static float Aside(in WildAnimal a)
        {
            if (a.Kind != WildAnimalKind.Wolf || a.State != WildAnimalState.Eat || a.Moving) return 0f;
            foreach ((float3 at, float heading, bool stag, float scale) in s_fallen)
            {
                float2 to = a.Position.xz - at.xz;
                if (math.lengthsq(to) > 25f) continue;
                float side = Mathf.Repeat(math.degrees(math.atan2(to.x, to.y) - heading), 360f);
                if (!stag) return side > 325f ? 0.3f : 0f;
                return (side > 310f || side < 10f ? 1.25f : side is > 135f and < 235f ? 1f : 0f) + 4f * (scale - 1f);
            }
            return 0f;
        }

        /// <summary>A presa caída: deitada de lado, sem sangue, o pescoço dobrado para junto das patas.</summary>
        public static void DrawFallen(in Carcass c, Season season, int who)
        {
            Matrix4x4 at = Matrix4x4.TRS(c.Position, Quaternion.Euler(0f, c.Heading * Mathf.Rad2Deg, 0f), Vector3.one);
            Look look = Of(new WildAnimal { Kind = c.Kind, Variant = c.Variant, Coat = c.Coat, Female = c.Female }, season);
            const float V = VoxMesher.VoxelSize;
            if (s_fallenFrame != Time.frameCount) { s_fallenFrame = Time.frameCount; s_fallen.Clear(); }
            if (look.Kind != Rabbit) s_fallen.Add((c.Position, c.Heading, !c.Female && c.Variant != FaunaVariant.Goat, look.Scale));
            if (look.Kind == Rabbit)
            {
                new HopPose { Frame = look.Hop }.Solve(s_bones);
                SkinnedBody.Draw(look.Rig, s_bones, at * Matrix4x4.TRS(new Vector3(0.75f, 5.5f * V, -0.1f), Quaternion.Euler(0f, 0f, 90f), Vector3.one), who, look.Other);
                return;
            }
            new BeastPose { Kind = look.Kind, Frame = look.Frame, Feed = 0.9f }.Solve(s_bones);
            // De lado, o que o apoia é o flanco; a cabeça e as orelhas passam um pouco dele para baixo do lombo.
            float flank = look.Frame.Size < 1f ? 9.5f : 11.5f;
            SkinnedBody.Draw(look.Rig, s_bones, at * Matrix4x4.TRS(new Vector3(0.95f, flank * V, look.Frame.Size < 1f ? -0.55f : -1f) * look.Scale, Quaternion.Euler(0f, 0f, 90f), Vector3.one * look.Scale), who, look.Other);
        }

        /// <summary>De vez em quando, esquece quem sumiu.</summary>
        public static void Forget(double t)
        {
            if (t - s_cleaned < 10.0 && t >= s_cleaned) return;
            s_cleaned = t;
            s_lost.Clear();
            foreach (KeyValuePair<Entity, Gait> pair in s_gaits) if (t - pair.Value.Seen > 20.0 || t < pair.Value.Seen) s_lost.Add(pair.Key);
            foreach (Entity e in s_lost) s_gaits.Remove(e);
        }
    }
}
