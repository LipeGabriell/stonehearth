using System.Collections.Generic;
using Unity.Mathematics;

namespace Hearth.Client
{
    /// <summary>As sete ações de combate do aldeão, cada uma com três versões (A, B e C).</summary>
    public enum CombatMove : byte { Sword, Guard, Dodge, Heavy, Bow, Aid, Drum }

    /// <summary>
    /// As 21 poses de combate do lote 3 aprovadas em 26/12 (`setup` de preview_combate3.py), com os números de
    /// lá. `t` vai de 0 a 1 na volta inteira da prévia. Cada pose tem nome (Named), e as que têm alvo têm os
    /// dois momentos das fichas de combate: `preparar`, até o contato, e `golpe`, do contato em diante
    /// (specs/BASE-5-combate-por-fichas.md, seção 5): quem liga um golpe de ficha estica cada momento no
    /// tempo dela (At).
    /// Esquiva, golpe forte e tambor ainda não têm mecânica: só a bancada os mostra (comando pose).
    /// </summary>
    public static class CombatPose
    {
        /// <summary>Quanto dura a volta de cada ação (segundos de tela em 1×), como nas folhas aprovadas.</summary>
        public static float Seconds(CombatMove m) => m switch
        {
            CombatMove.Sword => 1.44f, CombatMove.Guard => 1.56f, CombatMove.Dodge => 1.56f, CombatMove.Heavy => 1.92f, CombatMove.Bow => 1.68f, CombatMove.Aid => 2.24f, _ => 1.68f,
        };

        /// <summary>Em que ponto da volta o golpe acerta (a flecha sai, o remédio é dado); nas outras, o auge.</summary>
        public static float Contact(CombatMove m) => m switch
        {
            CombatMove.Sword => 0.51f, CombatMove.Guard => 0.56f, CombatMove.Dodge => 0.55f, CombatMove.Heavy => 0.74f, CombatMove.Bow => 0.59f, CombatMove.Aid => 0.46f, _ => 0.24f,
        };

        static readonly Dictionary<string, (CombatMove, int)> s_names = new Dictionary<string, (CombatMove, int)>
        {
            ["espada-diagonal"] = (CombatMove.Sword, 0), ["espada-lateral"] = (CombatMove.Sword, 1), ["espada-estocada"] = (CombatMove.Sword, 2),
            ["escudo-frente"] = (CombatMove.Guard, 0), ["escudo-alto"] = (CombatMove.Guard, 1), ["escudo-empurrao"] = (CombatMove.Guard, 2),
            ["esquiva-passo"] = (CombatMove.Dodge, 0), ["esquiva-salto"] = (CombatMove.Dodge, 1), ["esquiva-baixa"] = (CombatMove.Dodge, 2),
            ["forte-cima"] = (CombatMove.Heavy, 0), ["forte-varredura"] = (CombatMove.Heavy, 1), ["forte-ascendente"] = (CombatMove.Heavy, 2),
            ["arco-direto"] = (CombatMove.Bow, 0), ["arco-alto"] = (CombatMove.Bow, 1), ["arco-inclinado"] = (CombatMove.Bow, 2),
            ["socorro-atadura"] = (CombatMove.Aid, 0), ["socorro-pocao"] = (CombatMove.Aid, 1), ["socorro-ervas"] = (CombatMove.Aid, 2),
            ["tambor-alternado"] = (CombatMove.Drum, 0), ["tambor-duplo"] = (CombatMove.Drum, 1), ["tambor-rapido"] = (CombatMove.Drum, 2),
        };

        public static IEnumerable<string> Names => s_names.Keys;

        /// <summary>A pose por nome (o campo `animacao` de uma ficha); false se não existe.</summary>
        public static bool Named(string name, out CombatMove move, out int version)
        {
            bool found = name != null && s_names.TryGetValue(name, out _);
            (move, version) = found ? s_names[name] : default;
            return found;
        }

        /// <summary>O ponto da volta para um momento da ficha: `preparar` de 0 até o contato, `golpe` do contato ao fim.</summary>
        public static float At(CombatMove m, bool striking, float progress)
        {
            float c = Contact(m);
            return striking ? math.lerp(c, 1f, math.saturate(progress)) : c * math.saturate(progress);
        }

        // Os modelos do lote (Tools/voxart/combate.py).
        public const string Arrow = "villager/combat_arrow", Cord = "villager/combat_cord", BowStave = "villager/combat_bow", DrumBody = "villager/combat_drum",
            Stick = "villager/combat_stick", Wrap = "villager/combat_wrap", Bottle = "villager/combat_bottle", Herbs = "villager/combat_herbs";
        /// <summary>O comprimento do modelo da corda (voxels): ela estica para ligar dois pontos.</summary>
        public const float CordLength = 10f;

        static float Phase(float t, float a, float b) => Curve.Smooth(t, a, b);
        /// <summary>Sobe de a até b, desce de c até d (o `pulse` desta prévia: a soma, não o produto).</summary>
        static float Pulse(float t, float a, float b, float c, float d) => Curve.Smooth(t, a, b) - Curve.Smooth(t, c, d);
        static float3 Mix(float3 a, float3 b, float t) => math.lerp(a, b, t);

        /// <summary>Uma corda entre dois pontos.</summary>
        static void Tie(ref BodyPose s, float3 a, float3 b)
        {
            float3 v = b - a;
            float length = math.length(v);
            if (length < 0.1f) return;
            float3 z = v / length, x = math.normalizesafe(math.cross(new float3(0f, 1f, 0f), z), new float3(1f, 0f, 0f));
            s.Add(Cord, a, new float3x3(x, math.cross(z, x), z), length / CordLength);
        }

        /// <summary>
        /// A pose de uma ação no ponto `t` da volta. `pieces` guarda as peças soltas (reusado de um quadro a
        /// outro). `travels`: na esquiva, o corpo anda os 18 voxels da prévia; quando a esquiva tiver
        /// mecânica, o corpo anda no jogo e isto fica falso.
        /// </summary>
        public static BodyPose Of(CombatMove move, int version, float t, BodyPose.Piece[] pieces, string weapon = "villager/tool_sword", string shield = "villager/tool_shield", bool travels = true)
        {
            BodyPose s = BodyPose.Standing;
            s.Pieces = pieces;
            float lean = 0f, yaw = 0f, roll = 0f, nod = 0f, step = 0f, shift = 0f, lift = 0f;
            float3 rightHand = new float3(10f, 10f, 4f), leftHand = new float3(-10f, 10f, 4f);
            float3x3 rightTurn = Bone.X(-55f), leftTurn = Bone.Y(20f);
            switch (move)
            {
                case CombatMove.Sword:
                case CombatMove.Heavy:
                {
                    bool heavy = move == CombatMove.Heavy;
                    float a = heavy ? 0.06f : 0.08f, b = heavy ? 0.45f : 0.31f, c = heavy ? 0.59f : 0.35f, d = heavy ? 0.74f : 0.51f, e = heavy ? 0.96f : 0.87f;
                    float wind = Pulse(t, a, b, c, d), hit = Pulse(t, c, d, d + 0.04f, e);
                    lean = -8f * wind + 14f * hit + (heavy ? 4f * hit : 0f);
                    yaw = version != 1 ? 22f * wind - 23f * hit : 32f * wind - 38f * hit;
                    nod = -5f * wind + 4f * hit;
                    step = (heavy ? 4f : 2.7f) * hit;
                    s.LeftFoot = new float3(-3f, 1.5f + 0.5f * math.sin(math.PI * hit), step);
                    s.RightFoot = new float3(3f, 1.5f, -2f * wind);
                    shift = step * 0.52f;
                    // Onde a mão da espada está recolhida e onde acerta, e virada como.
                    float3 p0 = new float3(10f, 10f, 4f), q0 = new float3(-55f, 0f, 0f), p1, q1, p2, q2;
                    if (!heavy)
                    {
                        p1 = version == 0 ? new float3(12f, 16f, 0f) : version == 1 ? new float3(14f, 11f, -1f) : new float3(10f, 9f, 1f);
                        q1 = version == 0 ? new float3(-113f, 8f, 0f) : version == 1 ? new float3(-15f, 82f, 0f) : new float3(-14f, 0f, 0f);
                        p2 = version == 0 ? new float3(9f, 8f, 12f) : version == 1 ? new float3(5f, 11f, 15f) : new float3(8f, 11f, 17f);
                        q2 = version == 0 ? new float3(18f, -18f, 0f) : version == 1 ? new float3(2f, -60f, 0f) : new float3(-3f, -12f, 0f);
                    }
                    else
                    {
                        p1 = version == 0 ? new float3(14f, 24f, -1f) : version == 1 ? new float3(14f, 17f, -3f) : new float3(11f, 7f, 0f);
                        q1 = version == 0 ? new float3(-116f, 0f, 0f) : version == 1 ? new float3(-34f, 76f, 0f) : new float3(-4f, 33f, 0f);
                        p2 = version == 0 ? new float3(10f, 9f, 14f) : version == 1 ? new float3(6f, 8f, 15f) : new float3(10f, 21f, 13f);
                        q2 = version == 0 ? new float3(19f, -20f, 0f) : version == 1 ? new float3(14f, -62f, 0f) : new float3(-66f, -20f, 0f);
                    }
                    float3 turn;
                    if (t <= b) { float u = Phase(t, a, b); rightHand = Mix(p0, p1, u); turn = Mix(q0, q1, u); }
                    else if (t <= d) { float u = Phase(t, c, d); rightHand = Mix(p1, p2, u); turn = Mix(q1, q2, u); }
                    else { float u = Phase(t, d + 0.04f, e); rightHand = Mix(p2, p0, u); turn = Mix(q2, q0, u); }
                    // Sobe e desce por fora do cabelo e da barba.
                    rightHand += new float3(1.3f, 0f, 0.6f) * (math.sin(math.PI * math.saturate(wind)) + math.sin(math.PI * math.saturate(hit)) * (t > d ? 1f : 0f));
                    rightTurn = Bone.Turn(turn.x, turn.y, turn.z);
                    leftHand = new float3(-10f - 2f * hit, 10f + 2f * wind, 4f + 5f * wind - 4f * hit);
                    leftTurn = Bone.Y(20f + 38f * wind - 20f * hit);
                    if (heavy && version == 2) roll = -7f * wind + 7f * hit;
                    s.RightTool = weapon;
                    s.LeftTool = shield;
                    break;
                }
                case CombatMove.Guard:
                {
                    float k = Pulse(t, 0.07f, 0.32f, 0.65f, 0.91f), kick = Pulse(t, 0.37f, 0.43f, 0.43f, 0.57f);
                    lean = 6f * k - 10f * kick;
                    yaw = -14f * k;
                    nod = 5f * k;
                    shift = -1.6f * kick;
                    float3 target = version == 0 ? new float3(-2f, 12f, 12f) : version == 1 ? new float3(-2f, 19f, 15f) : new float3(-4f, 10f, 14f);
                    // Passa por diante da barba, não por dentro dela.
                    leftHand = Mix(leftHand, target, k) + new float3(0f, 0f, (version == 1 ? 5f : 1.8f) * math.sin(math.PI * k) - 2f * kick);
                    leftTurn = version == 1 ? math.mul(Bone.X(-24f * k), Bone.Y(20f + 70f * k)) : Bone.Turn(version == 2 ? 5f * k : 0f, 20f + 70f * k);
                    if (version == 2)
                    {
                        float jab = Pulse(t, 0.49f, 0.56f, 0.6f, 0.75f);
                        leftHand.z += 5f * jab;
                        shift += 3f * jab;
                        lean += 6f * jab;
                    }
                    rightHand = new float3(11f, 10f + 2f * k, 4f - 3f * k);
                    rightTurn = Bone.X(-55f - 25f * k);
                    s.LeftFoot = new float3(-3f, 1.5f, 3f * k);
                    s.RightFoot = new float3(3f, 1.5f, -2f * k);
                    s.RightTool = weapon;
                    s.LeftTool = shield;
                    break;
                }
                case CombatMove.Dodge:
                {
                    float there = Phase(t, 0.17f, 0.55f), back = Phase(t, 0.7f, 0.97f), k = there - back, u = Pulse(t, 0.06f, 0.19f, 0.43f, 0.65f), z = Phase(t, 0.16f, 0.54f);
                    shift = -(version == 0 ? 0f : version == 1 ? 5f : 2f) * k;
                    lift = version == 1 ? 4f * math.sin(math.PI * z) : 0f;
                    lean = (version == 0 ? 5f : version == 1 ? 0f : 12f) * u;
                    roll = -(version == 0 ? 12f : version == 1 ? 15f : 23f) * u + 7f * Pulse(t, 0.43f, 0.56f, 0.58f, 0.71f);
                    rightHand = new float3(12f + (version == 2 ? 1.6f : 0f) * u, 10f - u, 3f + 3f * u);
                    rightTurn = Bone.X(-54f + 35f * u);
                    leftHand = new float3(-10f - 0.8f * u, 10f + 2f * u, 3f + 6f * u);
                    leftTurn = Bone.Y(25f + 25f * u);
                    for (int side = 0; side < 2; side++)
                    {
                        float a1 = version == 1 || side == 0 ? 0.17f : 0.24f, b1 = version == 1 ? 0.55f : side == 0 ? 0.49f : 0.55f, a2 = side == 0 ? 0.74f : 0.68f, b2 = side == 0 ? 0.97f : 0.91f;
                        float v1 = Phase(t, a1, b1), v2 = Phase(t, a2, b2);
                        var foot = new float3((side == 0 ? 3f : -3f) + 18f * (v1 - v2 - k), 1.5f + (version == 1 ? 0.6f : 1.2f) * (math.sin(math.PI * v1) + math.sin(math.PI * v2)), 0f);
                        if (side == 0) s.RightFoot = foot; else s.LeftFoot = foot;
                    }
                    if (travels) s.Shift.x = 18f * k;
                    s.RightTool = weapon;
                    s.LeftTool = shield;
                    break;
                }
                case CombatMove.Bow:
                {
                    float k = Pulse(t, 0.04f, 0.32f, 0.66f, 0.93f), pull = Pulse(t, 0.21f, 0.55f, 0.59f, 0.64f);
                    lean = 2f * k - 4f * Pulse(t, 0.59f, 0.64f, 0.65f, 0.76f);
                    yaw = 24f * k;
                    leftHand = new float3(-2f, 10f + (version == 0 ? 5f : version == 1 ? 6f : 3f) * k, 14f + 6f * k);
                    if (version == 2) leftHand.y += 1.8f * math.sin(t * math.PI * 4f) * k;
                    leftTurn = Bone.Turn(-8f * (1f - k) - (version == 1 ? 21f : version == 2 ? 2f : 0f) * k, 0f, version == 2 ? -42f * k : 0f);
                    rightHand = leftHand + new float3(5f, 0f, -5f - 5f * pull);
                    rightTurn = float3x3.identity;
                    s.Add(BowStave, leftHand, leftTurn);
                    float3 notch = leftHand + new float3(2f, 2f, -4f - 5f * pull);
                    Tie(ref s, notch, leftHand + math.mul(leftTurn, new float3(0f, -5f, -2f)));
                    Tie(ref s, notch, leftHand + math.mul(leftTurn, new float3(0f, 9f, -2f)));
                    if (t > 0.05f && t < 0.69f)
                        s.Add(Arrow, notch + math.mul(leftTurn, new float3(0f, 0f, math.max(0f, t - 0.59f) * 165f)), leftTurn);
                    break;
                }
                case CombatMove.Aid:
                {
                    float k = Pulse(t, 0.04f, 0.29f, 0.76f, 0.97f), give = Pulse(t, 0.28f, 0.46f, 0.62f, 0.76f);
                    lean = 14f * k;
                    nod = 10f * k;
                    s.RightFoot = new float3(3f, 1.5f, -4f * k);
                    s.LeftFoot = new float3(-3f, 1.5f, 3f * k);
                    leftHand = new float3(-9f + 7f * k * k, 9f + 4f * k, 4f + 13f * k + 10f * k * (1f - k));
                    rightHand = new float3((version == 2 ? 19f : 17f) - (version == 2 ? 11f : 9f) * k + (version == 0 ? 0f : 10f * k * (1f - k)), 9f + 6f * k * k, 3f + 13f * k);
                    rightTurn = leftTurn = float3x3.identity;
                    if (version == 0)
                    {
                        rightHand += new float3(-give, -give, 4f * give);
                        leftHand.z += 2f * give;
                        s.Add(Wrap, rightHand + new float3(-3f, 0f, 2f), float3x3.identity);
                    }
                    else if (version == 1)
                    {
                        rightHand += new float3(-4f * give, 3f * give, 7f * give);
                        rightTurn = Bone.X(105f * give);
                        s.Add(Bottle, rightHand + new float3(-3f, 0f, 1f), rightTurn);
                    }
                    else
                    {
                        rightHand += new float3(-give, -give, 5f * give);
                        s.Add(Herbs, rightHand + new float3(-3f, 1f, 1f), Bone.Z(65f * give));
                    }
                    break;
                }
                default:
                {
                    static float Beat(float u) => 1f - Curve.Smooth(math.abs(math.frac(u + 0.5f) - 0.5f) / 0.18f, 0f, 1f);
                    float a = Beat(t - 0.24f), b = Beat(t - 0.73f);
                    if (version == 1) a = b = math.max(b, Beat(t - 0.64f));
                    if (version == 2) { a = math.max(a, Beat(t - 0.49f)); b = math.max(Beat(t - 0.73f), Beat(t - 0.36f)); } // o maior, não a soma: a baqueta para na pele
                    lean = 4f * (a + b);
                    nod = 3f * math.max(a, b);
                    s.Add(DrumBody, new float3(0f, 6f, 15f), float3x3.identity);
                    Tie(ref s, new float3(-5f, 12f, 4f), new float3(-6f, 8f, 12f));
                    Tie(ref s, new float3(5f, 12f, 4f), new float3(6f, 8f, 12f));
                    rightHand = new float3(10f, 14f - a, 10f);
                    leftHand = new float3(-10f, 14f - b, 10f);
                    s.Add(Stick, rightHand, Bone.Turn(-49f + 48f * a, -39f));
                    s.Add(Stick, leftHand, Bone.Turn(-49f + 48f * b, 39f));
                    rightTurn = leftTurn = float3x3.identity;
                    break;
                }
            }
            s.Shift.y += lift;
            s.Shift.z += shift;
            s.Torso = Bone.Turn(lean, yaw, roll);
            s.Head = Bone.Turn(lean * 0.65f + nod, yaw * 0.24f, roll * 0.55f);
            // Tombado, o torso sobe o que a borda dele desceria sobre a bota, e a cabeça o que a dela desceria no ombro.
            s.Drop = -4.5f * math.sin(math.radians(math.abs(roll)));
            s.NeckUp = 5.5f * math.sin(math.radians(math.abs(roll) * 0.45f)) + 4f * math.sin(math.radians(math.abs(lean * 0.35f - nod))) * 0.9f + 1.3f * math.sin(math.radians(math.abs(yaw) * 0.76f));
            s.RightHand = rightHand;
            s.LeftHand = leftHand;
            s.RightTurn = rightTurn;
            s.LeftTurn = leftTurn;
            return s;
        }
    }
}
