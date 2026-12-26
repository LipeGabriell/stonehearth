using Hearth.Village;
using Hearth.Voxels;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Client
{
    /// <summary>
    /// H4-5: o guardião (provisório, uma árvore pequena em blocos que se levanta: a arte dele está em
    /// revisão), e com a arte aprovada do adendo H4 (Tools/voxart/h4.py): o espírito (cervo, urso ou
    /// lobo, o bicho próprio da floresta, com cubinhos de luz subindo dele), as fadas A, B e C junto
    /// às flores-da-lua à noite, as corujas A, B e C no alto das árvores ancestrais, a flor-da-lua
    /// acesa, e o Druida nas quatro formas do Bosque A (lobo, urso, cervo e coruja: arquivos próprios).
    /// </summary>
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial class ForestRenderSystem : SystemBase
    {
        static readonly Color Bark = new Color(0.38f, 0.28f, 0.21f), BarkDark = new Color(0.30f, 0.22f, 0.17f);
        static readonly Color Leaf = new Color(0.36f, 0.59f, 0.38f), LeafDark = new Color(0.27f, 0.49f, 0.32f), LeafLight = new Color(0.47f, 0.70f, 0.46f);
        static readonly Color GuardianEye = new Color(1.6f, 2.2f, 0.9f);
        static readonly Color SpiritLight = new Color(1.4f, 2.2f, 1.6f), SpiritLeaf = new Color(0.55f, 0.85f, 0.55f);
        static readonly Color MoonLight = new Color(1.6f, 1.9f, 2.4f);
        /// <summary>A matriz dos espíritos em modelos.json (1,32), aplicada só aqui.</summary>
        public const float SpiritScale = 1.32f;
        static readonly Color DruidMark = new Color(0.6f, 2.0f, 0.9f);

        protected override void OnCreate()
        {
            RequireForUpdate<WorldTime>();
            RequireForUpdate<VoxelWorldConfig>();
            RequireForUpdate<WorldMapData>();
        }

        protected override void OnUpdate()
        {
            WorldTime clock = SystemAPI.GetSingleton<WorldTime>();
            float time = (float)clock.Seconds;
            using (var q = EntityManager.CreateEntityQuery(typeof(ForestCreature)))
            using (var bodies = q.ToComponentDataArray<ForestCreature>(Allocator.Temp))
                foreach (ForestCreature c in bodies)
                {
                    if (ViewSlice.HidesThingAt(c.Position.y)) continue;
                    if (c.Kind == ForestCreatureKind.Spirit) Spirit(c, AncientForests.SpiritKind(EntityManager), time);
                    else if (c.Seen || c.Pact) Guardian(c, time);
                }
            if (clock.IsNight) Night(time);
        }

        static void Guardian(in ForestCreature c, float time)
        {
            var root = Matrix4x4.TRS(c.Position, Quaternion.Euler(0f, c.Heading * Mathf.Rad2Deg, 0f), Vector3.one);
            float step = c.Moving ? Mathf.Sin(c.Stride) * 0.15f : 0f;
            float rise = c.Awake ? 0f : -0.4f; // parado, as raízes no chão
            // Duas raízes de pernas, tronco largo, dois galhos de braços, a copa em três tons.
            CubeFx.Add(root * Matrix4x4.TRS(new Vector3(0.45f, 0.6f + step + rise, 0f), Quaternion.identity, new Vector3(0.55f, 1.2f, 0.6f)), BarkDark, false);
            CubeFx.Add(root * Matrix4x4.TRS(new Vector3(-0.45f, 0.6f - step + rise, 0f), Quaternion.identity, new Vector3(0.55f, 1.2f, 0.6f)), BarkDark, false);
            CubeFx.Add(root * Matrix4x4.TRS(new Vector3(0f, 2.1f + rise, 0f), Quaternion.identity, new Vector3(1.5f, 2.0f, 1.2f)), Bark, false);
            float swing = c.Awake ? Mathf.Sin(time * 1.6f) * 0.2f : 0f;
            CubeFx.Add(root * Matrix4x4.TRS(new Vector3(1.05f, 2.3f + rise, swing), Quaternion.Euler(0f, 0f, -20f), new Vector3(0.4f, 1.5f, 0.45f)), BarkDark, false);
            CubeFx.Add(root * Matrix4x4.TRS(new Vector3(-1.05f, 2.3f + rise, -swing), Quaternion.Euler(0f, 0f, 20f), new Vector3(0.4f, 1.5f, 0.45f)), BarkDark, false);
            CubeFx.Add(root * Matrix4x4.TRS(new Vector3(0f, 3.7f + rise, 0f), Quaternion.identity, new Vector3(2.8f, 1.2f, 2.6f)), LeafDark, false);
            CubeFx.Add(root * Matrix4x4.TRS(new Vector3(0f, 4.6f + rise, 0f), Quaternion.identity, new Vector3(2.0f, 0.9f, 1.9f)), Leaf, false);
            CubeFx.Add(root * Matrix4x4.TRS(new Vector3(0f, 5.3f + rise, 0f), Quaternion.identity, new Vector3(1.1f, 0.6f, 1.1f)), LeafLight, false);
            if (c.Awake)
            {
                CubeFx.Add(root * Matrix4x4.TRS(new Vector3(0.3f, 2.7f, 0.61f), Quaternion.identity, Vector3.one * 0.14f), GuardianEye, true);
                CubeFx.Add(root * Matrix4x4.TRS(new Vector3(-0.3f, 2.7f, 0.61f), Quaternion.identity, Vector3.one * 0.14f), GuardianEye, true);
            }
        }

        /// <summary>O espírito: o bicho da floresta (cervo, urso ou lobo) em folhas, com cubinhos de luz subindo dele.</summary>
        public static void Spirit(in ForestCreature c, ForestSpiritKind kind, float time)
        {
            var root = Matrix4x4.TRS(c.Position + new float3(0f, 0.1f * Mathf.Sin(time * 1.3f), 0f), Quaternion.Euler(0f, time * 6f % 360f, 0f), Vector3.one * SpiritScale);
            VoxArt.Draw(kind == ForestSpiritKind.Bear ? "fauna/spirit_bear" : kind == ForestSpiritKind.Wolf ? "fauna/spirit_wolf" : "fauna/spirit_deer", root);
            for (int i = 0; i < 8; i++)
            {
                float phase = (time * 0.4f + i / 8f) % 1f;
                float a = i * 0.785f + time * 0.3f;
                CubeFx.Add(c.Position + new float3(Mathf.Cos(a) * 1.4f, 0.6f + phase * 3f, Mathf.Sin(a) * 1.4f), 0.12f * (1f - phase), SpiritLight, true);
            }
        }

        /// <summary>À noite: cada flor-da-lua acesa, as fadas em volta delas, e corujas no alto das árvores ancestrais perto da câmera.</summary>
        void Night(float time)
        {
            if (Camera.main == null) return;
            WorldMap map = SystemAPI.GetSingleton<WorldMapData>().Map;
            if (!AncientGrove.Any(map)) return;
            Vector3 eye = Camera.main.transform.position;
            if (!map.Forest.Contains(new float2(eye.x, eye.z)) && math.distance(new float2(eye.x, eye.z), map.Forest.Centre) > map.Forest.Radius + 80f) return;
            var reader = VoxelReader.Create(EntityManager);
            int2 c = (int2)math.floor(new float2(eye.x, eye.z));
            int2 cell = (int2)math.floor((float2)c / 16f);
            if (!cell.Equals(_flowerCell) || !_flowersRead)
            {
                // As flores perto da câmera: refeitas só quando ela muda de pedaço (a conta passa por ruído).
                _flowersRead = true;
                _flowerCell = cell;
                _flowers.Clear();
                TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(EntityManager);
                for (int dz = -40; dz <= 40; dz++)
                for (int dx = -40; dx <= 40; dx++)
                {
                    int2 col = c + new int2(dx, dz);
                    if (!AncientGrove.MoonflowerAt(map, col, ctx.SeedOffset)) continue;
                    _flowers.Add(new int3(col.x, TerrainGenerator.Column(col.x, col.y, ctx).Surface + 1, col.y));
                }
            }
            foreach (int3 flower in _flowers)
            {
                if (!reader.IsLoaded(flower) || reader.Block(flower) != BlockIds.MoonFlower || ViewSlice.HidesThingAt(flower.y)) continue;
                Vector3 at = new Vector3(flower.x + 0.5f, flower.y + 1.05f, flower.z + 0.5f);
                CubeFx.Add(at, 0.18f, MoonLight, true);
                uint h = (uint)(flower.x * 73856093 ^ flower.z * 19349663);
                string fairy = "fauna/fairy_" + (char)('a' + (int)((h >> 8) % 3u));
                for (int k = 0; k < 2; k++)
                {
                    // Cada fada sozinha, na mesma volta de antes em torno da flor, de frente para onde vai.
                    float a = time * (0.8f + k * 0.3f) + (h & 255) / 40f + k * 3f;
                    Vector3 p = at + new Vector3(Mathf.Cos(a) * 0.9f, 0.6f + 0.3f * Mathf.Sin(a * 1.7f), Mathf.Sin(a) * 0.9f);
                    VoxArt.Draw(fairy, Matrix4x4.TRS(p, Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 0f), Vector3.one));
                }
            }
            foreach (AncientTree t in map.AncientTrees)
            {
                Vector3 top = new Vector3(t.Centre.x + t.Crown * 0.6f, t.Top + AncientGroveRules.LayerThick, t.Centre.y);
                if ((top - eye).sqrMagnitude > 120f * 120f || ((int)t.Centre.x & 3) != 0) continue;
                DrawOwl(Matrix4x4.Translate(top), (int)(math.hash(t.Centre) % 3u));
            }
        }

        readonly System.Collections.Generic.List<int3> _flowers = new System.Collections.Generic.List<int3>();
        int2 _flowerCell;
        bool _flowersRead;

        /// <summary>A coruja A, B ou C (as asas dobradas rente ao corpo, como na prancha aprovada).</summary>
        public static void DrawOwl(Matrix4x4 root, int variant) => VoxArt.Draw("fauna/owl_" + (char)('a' + variant), root);

        /// <summary>O Druida em forma de bicho: desenha o bicho no lugar do aldeão (true), com a marca verde acesa.
        /// As formas são as do Bosque A aprovadas (arte H4, arquivos druid_*: a fauna comum segue com os
        /// modelos dela). O passo é o que o jogo já dava a cada bicho; a coruja parada fica pousada e,
        /// andando, de asas abertas e batendo.</summary>
        public static bool DrawDruidForm(EntityManager em, Entity v, float time)
        {
            if (!em.HasComponent<Druid>(v)) return false;
            DruidForm form = em.GetComponentData<Druid>(v).Form;
            if (form == DruidForm.Human) return false;
            VillagerBody body = em.GetComponentData<VillagerBody>(v);
            bool moving = em.HasComponent<PathState>(v) && em.GetComponentData<PathState>(v).Active;
            var root = Matrix4x4.TRS(body.Position, Quaternion.Euler(0f, body.Heading * Mathf.Rad2Deg, 0f), Vector3.one);
            const float V = VoxMesher.VoxelSize;
            if (form == DruidForm.Owl)
            {
                if (moving)
                {
                    // De asas abertas, 3 voxels acima do chão: as pontas das asas não descem nele na batida.
                    root = root * Matrix4x4.Translate(new Vector3(0f, OwlHover, 0f));
                    float flap = Mathf.Sin(time * 9f) * 35f;
                    VoxArt.Draw("fauna/druid_owl_flying", root);
                    VoxArt.Draw("fauna/druid_owl_wing_r", root * Matrix4x4.TRS(new Vector3(7f, 11f, 0f) * V, Quaternion.Euler(0f, 0f, -flap), Vector3.one));
                    VoxArt.Draw("fauna/druid_owl_wing_l", root * Matrix4x4.TRS(new Vector3(-7f, 11f, 0f) * V, Quaternion.Euler(0f, 0f, flap), Vector3.one));
                }
                else VoxArt.Draw("fauna/druid_owl", root);
                CubeFx.Add(root * Matrix4x4.TRS(new Vector3(0f, 2.3f, 0f), Quaternion.identity, Vector3.one * 0.08f), DruidMark, true);
                return true;
            }
            int n = form == DruidForm.Wolf ? 0 : form == DruidForm.Bear ? 1 : 2;
            float step = moving ? Mathf.Sin(body.Walk) : 0f;
            // O corpo sobe com o passo o bastante para a canela que gira não entrar no chão.
            float lift = moving ? FormLift[n] * V * Mathf.Abs(step) : 0.012f * Mathf.Sin(time * 2f);
            Matrix4x4 trunk = root * Matrix4x4.Translate(new Vector3(0f, lift, 0f));
            string name = "fauna/druid_" + FormNames[n];
            VoxArt.Draw(name, trunk);
            for (int i = 0; i < 4; i++)
            {
                float swing = (i == 0 || i == 3 ? step : -step) * FormStep[n];
                VoxArt.Draw(name + FormLegs[i], trunk * Matrix4x4.TRS(FormLegAt[n, i] * V, Quaternion.Euler(swing, 0f, 0f), Vector3.one));
            }
            CubeFx.Add((Vector3)body.Position + new Vector3(0f, form == DruidForm.Bear ? 3.4f : form == DruidForm.Deer ? 4.4f : 2.7f, 0f), 0.12f, DruidMark, true);
            return true;
        }

        /// <summary>A matriz do grande guardião B8 em modelos.json (1,32), aplicada só aqui.</summary>
        public const float GreatGuardianScale = 1.32f;
        /// <summary>As partes do grande guardião B8 e onde se prendem (voxels do modelo, h4.py).</summary>
        static readonly (string Path, Vector3 At)[] GreatGuardianParts =
        {
            ("fauna/guardian", Vector3.zero), ("fauna/guardian_head", new Vector3(0f, 24f, 18f)),
            ("fauna/guardian_arm_r", new Vector3(31f, 19f, 10f)), ("fauna/guardian_arm_l", new Vector3(-31f, 19f, 10f)),
            ("fauna/guardian_leg_r", new Vector3(13f, 15f, -22f)), ("fauna/guardian_leg_l", new Vector3(-13f, 15f, -22f)),
        };

        /// <summary>O grande guardião B8 (arte H4 aprovada), montado, os pés de raiz no chão em `root`.
        /// Modelo pronto, à espera da mecânica do grande guardião (um por floresta): os guardiões de
        /// hoje (Guardian) seguem com o desenho provisório.</summary>
        public static void DrawGreatGuardian(Matrix4x4 root)
        {
            const float V = VoxMesher.VoxelSize;
            Matrix4x4 scaled = root * Matrix4x4.Scale(Vector3.one * GreatGuardianScale);
            foreach (var (path, at) in GreatGuardianParts) VoxArt.Draw(path, scaled * Matrix4x4.Translate(at * V));
        }

        static readonly string[] FormNames = { "wolf", "bear", "deer" };
        /// <summary>O balanço das patas de cada forma (graus), o mesmo dos bichos do jogo.</summary>
        static readonly float[] FormStep = { 30f, 18f, 28f };
        /// <summary>Quanto o corpo sobe no passo (voxels, no balanço todo): o pé da canela girada fica no chão.</summary>
        static readonly float[] FormLift = { 1.1f, 1.6f, 0.5f };
        /// <summary>A coruja de asas abertas paira tanto acima do chão (blocos).</summary>
        const float OwlHover = 0.3f;
        /// <summary>As canelas: dianteira esquerda e direita, traseira esquerda e direita (a diagonal anda junta).</summary>
        static readonly string[] FormLegs = { "_leg_fl", "_leg_fr", "_leg_bl", "_leg_br" };
        /// <summary>Onde cada canela se prende (voxels do modelo, h4.py): lobo, urso, cervo.</summary>
        static readonly Vector3[,] FormLegAt =
        {
            { new Vector3(-3f, 5f, 7f), new Vector3(3f, 5f, 7f), new Vector3(-3f, 5f, -7f), new Vector3(3f, 5f, -7f) },
            { new Vector3(-8f, 5f, 12f), new Vector3(8f, 5f, 12f), new Vector3(-7f, 5f, -10f), new Vector3(7f, 5f, -10f) },
            { new Vector3(-3f, 7f, 9f), new Vector3(4f, 7f, 9f), new Vector3(-3f, 7f, -8f), new Vector3(4f, 7f, -8f) },
        };
    }
}
