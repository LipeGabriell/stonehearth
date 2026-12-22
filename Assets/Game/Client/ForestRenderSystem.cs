using Hearth.Village;
using Hearth.Voxels;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Client
{
    /// <summary>
    /// H4-5, provisório até a arte própria (PENDENCIAS-TELA-E-ARTE): o guardião (uma árvore pequena
    /// em blocos que se levanta), o espírito (folhas e luz em cubos), as fadas (cubinhos de luz junto
    /// às flores-da-lua à noite), corujas no alto das árvores ancestrais, a flor-da-lua acesa, e o
    /// Druida nas formas (lobo, urso e cervo com os modelos de hoje, a coruja em cubos).
    /// </summary>
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial class ForestRenderSystem : SystemBase
    {
        static readonly Color Bark = new Color(0.38f, 0.28f, 0.21f), BarkDark = new Color(0.30f, 0.22f, 0.17f);
        static readonly Color Leaf = new Color(0.36f, 0.59f, 0.38f), LeafDark = new Color(0.27f, 0.49f, 0.32f), LeafLight = new Color(0.47f, 0.70f, 0.46f);
        static readonly Color GuardianEye = new Color(1.6f, 2.2f, 0.9f);
        static readonly Color SpiritLight = new Color(1.4f, 2.2f, 1.6f), SpiritLeaf = new Color(0.55f, 0.85f, 0.55f);
        static readonly Color FairyLight = new Color(2.2f, 2.1f, 1.2f), MoonLight = new Color(1.6f, 1.9f, 2.4f);
        static readonly Color Owl = new Color(0.55f, 0.46f, 0.36f), OwlLight = new Color(0.78f, 0.70f, 0.58f), OwlEye = new Color(2.0f, 1.8f, 0.6f);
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
                    if (c.Kind == ForestCreatureKind.Spirit) Spirit(c, time);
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

        /// <summary>O espírito: um bicho grande de folhas, com cubinhos de luz subindo dele.</summary>
        static void Spirit(in ForestCreature c, float time)
        {
            var root = Matrix4x4.TRS(c.Position + new float3(0f, 0.1f * Mathf.Sin(time * 1.3f), 0f), Quaternion.Euler(0f, time * 6f % 360f, 0f), Vector3.one);
            CubeFx.Add(root * Matrix4x4.TRS(new Vector3(0f, 1.4f, 0f), Quaternion.identity, new Vector3(1.4f, 1.1f, 2.4f)), SpiritLeaf, true);
            CubeFx.Add(root * Matrix4x4.TRS(new Vector3(0f, 2.3f, 1.3f), Quaternion.identity, new Vector3(0.9f, 0.9f, 0.9f)), SpiritLeaf, true);
            for (int i = 0; i < 4; i++)
                CubeFx.Add(root * Matrix4x4.TRS(new Vector3(i % 2 == 0 ? 0.5f : -0.5f, 0.45f, i < 2 ? 0.8f : -0.8f), Quaternion.identity, new Vector3(0.3f, 0.9f, 0.3f)), SpiritLeaf, true);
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
                for (int k = 0; k < 2; k++)
                {
                    float a = time * (0.8f + k * 0.3f) + (h & 255) / 40f + k * 3f;
                    CubeFx.Add(at + new Vector3(Mathf.Cos(a) * 0.9f, 0.6f + 0.3f * Mathf.Sin(a * 1.7f), Mathf.Sin(a) * 0.9f), 0.07f, FairyLight, true);
                }
            }
            foreach (AncientTree t in map.AncientTrees)
            {
                Vector3 top = new Vector3(t.Centre.x + t.Crown * 0.6f, t.Top + AncientGroveRules.LayerThick, t.Centre.y);
                if ((top - eye).sqrMagnitude > 120f * 120f || ((int)t.Centre.x & 3) != 0) continue;
                DrawOwl(Matrix4x4.Translate(top), time, false);
            }
        }

        readonly System.Collections.Generic.List<int3> _flowers = new System.Collections.Generic.List<int3>();
        int2 _flowerCell;
        bool _flowersRead;

        static void DrawOwl(Matrix4x4 root, float time, bool flying)
        {
            float flap = flying ? Mathf.Sin(time * 9f) * 35f : 0f;
            CubeFx.Add(root * Matrix4x4.TRS(new Vector3(0f, 0.35f, 0f), Quaternion.identity, new Vector3(0.45f, 0.6f, 0.4f)), Owl, false);
            CubeFx.Add(root * Matrix4x4.TRS(new Vector3(0f, 0.8f, 0f), Quaternion.identity, new Vector3(0.4f, 0.32f, 0.36f)), OwlLight, false);
            CubeFx.Add(root * Matrix4x4.TRS(new Vector3(0.09f, 0.83f, 0.19f), Quaternion.identity, Vector3.one * 0.07f), OwlEye, true);
            CubeFx.Add(root * Matrix4x4.TRS(new Vector3(-0.09f, 0.83f, 0.19f), Quaternion.identity, Vector3.one * 0.07f), OwlEye, true);
            if (!flying) return;
            CubeFx.Add(root * Matrix4x4.TRS(new Vector3(0.45f, 0.45f, 0f), Quaternion.Euler(0f, 0f, flap), new Vector3(0.6f, 0.08f, 0.35f)), Owl, false);
            CubeFx.Add(root * Matrix4x4.TRS(new Vector3(-0.45f, 0.45f, 0f), Quaternion.Euler(0f, 0f, -flap), new Vector3(0.6f, 0.08f, 0.35f)), Owl, false);
        }

        /// <summary>O Druida em forma de bicho: desenha o bicho no lugar do aldeão (true), com a marca verde acesa.</summary>
        public static bool DrawDruidForm(EntityManager em, Entity v, float time)
        {
            if (!em.HasComponent<Druid>(v)) return false;
            DruidForm form = em.GetComponentData<Druid>(v).Form;
            if (form == DruidForm.Human) return false;
            VillagerBody body = em.GetComponentData<VillagerBody>(v);
            if (form == DruidForm.Owl)
            {
                var owlRoot = Matrix4x4.TRS(body.Position, Quaternion.Euler(0f, body.Heading * Mathf.Rad2Deg, 0f), Vector3.one * 1.6f);
                DrawOwl(owlRoot, time, true);
                CubeFx.Add(owlRoot * Matrix4x4.TRS(new Vector3(0f, 1.05f, 0f), Quaternion.identity, Vector3.one * 0.08f), DruidMark, true);
                return true;
            }
            var a = new WildAnimal
            {
                Kind = form == DruidForm.Wolf ? WildAnimalKind.Wolf : form == DruidForm.Bear ? WildAnimalKind.Bear : WildAnimalKind.Deer,
                Position = body.Position, Heading = body.Heading, Moving = em.HasComponent<PathState>(v) && em.GetComponentData<PathState>(v).Active, Stride = body.Walk,
                Health = 1f, MaxHealth = 1f, State = WildAnimalState.Roam,
            };
            WildFaunaRenderSystem.Draw(a, time);
            CubeFx.Add((Vector3)body.Position + new Vector3(0f, form == DruidForm.Bear ? 2.4f : 1.9f, 0f), 0.12f, DruidMark, true);
            return true;
        }
    }
}
