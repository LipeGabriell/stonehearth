using System.Collections.Generic;
using Unity.Entities;
using UnityEngine;

namespace Hearth.Client
{
    /// <summary>As cenas de magia que o pacote de arte trouxe, na ordem das poses (Tools/build/poses_magias.py).</summary>
    public enum MagicScene : byte { Grow, Calm, HealLand, Ball, Lance, Wall, CoolLava, CallLava, CalmDragon, Step }

    /// <summary>O corpo de quem lança num instante, em voxels e virado para +Z (a tabela aprovada, 30 por segundo).</summary>
    public struct SpellPose
    {
        public Vector3 Torso, Head, Staff, Hand, Tip;
        public Quaternion TorsoTurn, HeadTurn, StaffTurn, HandTurn;
        /// <summary>O avanço de cada bota.</summary>
        public float Boot, BootLeft;
        /// <summary>A força do gesto (0 a 1): o brilho da ponta e da mão.</summary>
        public float Force;
        /// <summary>Para onde a magia sai, em radianos: o corpo vira junto.</summary>
        public float Heading;
        /// <summary>A largura do corpo (1; no Passo de brasa ele se estreita até sumir).</summary>
        public float Wide;
        /// <summary>De qual cena é (a mais nova vale).</summary>
        public int Id;
    }

    public static class SpellPoses
    {
        const int Rows = 150, Numbers = 34;
        const float PerSecond = 30f;
        /// <summary>Quanto dura a tabela de cada magia.</summary>
        public const float Length = Rows / PerSecond;

        static short[] s_data;

        static readonly Dictionary<Entity, SpellPose> s_now = new Dictionary<Entity, SpellPose>();

        static bool Load()
        {
            if (s_data != null) return s_data.Length > 0;
            var asset = Resources.Load<TextAsset>("Magias/poses");
            if (asset == null) { s_data = new short[0]; return false; }
            byte[] bytes = asset.bytes;
            s_data = new short[bytes.Length / 2];
            System.Buffer.BlockCopy(bytes, 0, s_data, 0, s_data.Length * 2);
            return s_data.Length > 0;
        }

        static float At(int row, int number) => s_data[row * Numbers + number];
        static Vector3 Position(int row, int number) => new Vector3(At(row, number), At(row, number + 1), At(row, number + 2)) / 64f;
        static Quaternion Turn(int row, int number) =>
            new Quaternion(At(row, number), At(row, number + 1), At(row, number + 2), At(row, number + 3)).normalized;

        public static SpellPose Of(MagicScene scene, float t)
        {
            if (!Load()) return default;
            // O Passo de brasa é o gesto da Lança (o 6 do gerador).
            if (scene == MagicScene.Step) scene = MagicScene.Lance;
            float x = Mathf.Clamp(t * PerSecond, 0f, Rows - 1f);
            int a = (int)x, b = Mathf.Min(Rows - 1, a + 1);
            float f = x - a;
            a += (int)scene * Rows;
            b += (int)scene * Rows;
            Vector3 P(int n) => Vector3.Lerp(Position(a, n), Position(b, n), f);
            Quaternion Q(int n) => Quaternion.Slerp(Turn(a, n), Turn(b, n), f);
            return new SpellPose
            {
                Torso = P(0), TorsoTurn = Q(3), Head = P(7), HeadTurn = Q(10), Staff = P(14), StaffTurn = Q(17), Hand = P(21), HandTurn = Q(24),
                Boot = Mathf.Lerp(At(a, 28), At(b, 28), f) / 64f, BootLeft = Mathf.Lerp(At(a, 29), At(b, 29), f) / 64f,
                Wide = 1f, Tip = P(30), Force = Mathf.Lerp(At(a, 33), At(b, 33), f) / 4096f,
            };
        }

        public static void Clear() => s_now.Clear();

        public static void Set(Entity caster, in SpellPose pose)
        {
            if (!s_now.TryGetValue(caster, out SpellPose other) || other.Id <= pose.Id) s_now[caster] = pose;
        }

        /// <summary>A pose de magia deste aldeão agora, se ele está em cena.</summary>
        public static bool TryGet(Entity v, out SpellPose pose) => s_now.TryGetValue(v, out pose);
    }
}
