using Unity.Mathematics;

namespace Hearth.Client
{
    /// <summary>
    /// Uma pose inteira do aldeão, dada de fora (o gesto do Druida, as poses de combate do lote 3), no lugar
    /// das de VillagerModel: pés, torso, cabeça e mãos em voxels, contados dos pés do aldeão, como nas
    /// prévias do Astra. Com On falso, o modelo faz as poses de sempre.
    /// </summary>
    public struct BodyPose
    {
        public bool On;
        /// <summary>O corpo todo fora do lugar (a esquiva, o passo do golpe).</summary>
        public float3 Shift;
        /// <summary>Quanto o torso desce.</summary>
        public float Drop;
        /// <summary>Quanto a cabeça sobe do pescoço (para não entrar no ombro quando um tomba e a outra não).</summary>
        public float NeckUp;
        /// <summary>O torso (gira na base dele) e a cabeça, contados do aldeão de pé.</summary>
        public float3x3 Torso, Head;
        public float3 RightFoot, LeftFoot;
        public float3 RightHand, LeftHand;
        public float3x3 RightTurn, LeftTurn;
        /// <summary>O que cada mão segura (null: nada).</summary>
        public string RightTool, LeftTool;
        /// <summary>O que fica nas costas aparece.</summary>
        public bool Back;
        /// <summary>As peças soltas da pose (a corda, a flecha, o tambor): as primeiras `Loose` de `Pieces`.</summary>
        public int Loose;
        public Piece[] Pieces;

        /// <summary>Um acessório: o modelo, onde e virado como, e quanto estica ao longo de z (a corda).</summary>
        public struct Piece
        {
            public string Path;
            public float3 At;
            public float3x3 Turn;
            public float Stretch;
        }

        /// <summary>Junta uma peça (as que passam do que cabe em Pieces ficam de fora).</summary>
        public void Add(string path, float3 at, in float3x3 turn, float stretch = 1f)
        {
            if (Pieces == null || Loose >= Pieces.Length) return;
            Pieces[Loose++] = new Piece { Path = path, At = at, Turn = turn, Stretch = stretch };
        }

        /// <summary>De pé, as mãos soltas.</summary>
        public static BodyPose Standing => new BodyPose
        {
            On = true, Torso = float3x3.identity, Head = float3x3.identity, RightTurn = float3x3.identity, LeftTurn = float3x3.identity,
            RightFoot = new float3(3f, 1.5f, 0f), LeftFoot = new float3(-3f, 1.5f, 0f), RightHand = new float3(9f, 8.5f, 1f), LeftHand = new float3(-9f, 8.5f, 1f), Back = true,
        };

        /// <summary>O gesto do Druida antes de virar bicho (`critter` de preview_druida_bosque_v2.py): se abaixa um
        /// pouco e ergue o cajado. `k` de 0 a 1.</summary>
        public static BodyPose Casting(float k)
        {
            BodyPose s = Standing;
            // Na prévia o corpo desce 1,5 e inclina 8 graus; aqui menos, que a barra do manto não entra nas botas, e as
            // mãos passam por fora das ombreiras.
            s.Drop = -0.3f * k;
            s.NeckUp = 0.8f * k;
            s.Torso = Bone.Turn(4f * k, -9f * k);
            s.Head = math.mul(s.Torso, Bone.X(4f * k));
            float3 hip = new float3(0f, 5.5f - s.Drop, 0f);
            float aside = 2.8f + 1.7f * math.saturate(k * 4f);
            s.RightHand = hip + math.mul(s.Torso, new float3(11f + aside * 0.7f, 5f + 4f * k, 5f + 4f * k));
            s.LeftHand = hip + math.mul(s.Torso, new float3(-11f - aside, 5f + 8f * k, 5f + 4f * k));
            s.RightTurn = math.mul(s.Torso, Bone.Turn(-72f - 21f * k, 0f, 12f));
            s.LeftTurn = math.mul(s.Torso, Bone.Turn(-72f - 21f * k, 0f, -12f));
            s.LeftTool = "villager/tool_druidstaff";
            return s;
        }
    }
}
