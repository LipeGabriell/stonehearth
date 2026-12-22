using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Client
{
    /// <summary>
    /// H4-4, provisório até a arte própria (PENDENCIAS-TELA-E-ARTE): as criaturas do pântano em cubos
    /// (lagarto, sapo-boi, aranha, afogado que sobe da água), a bruxa na palafita, o núcleo do coração
    /// que pulsa, o fogo-fátuo sobre as flores à noite, os esporos em cubinhos na mancha perto da câmera
    /// e a fumaça do incenso aceso.
    /// </summary>
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial class SwampRenderSystem : SystemBase
    {
        static readonly Color Lizard = new Color(0.36f, 0.45f, 0.27f), LizardBelly = new Color(0.62f, 0.60f, 0.40f);
        static readonly Color Frog = new Color(0.40f, 0.52f, 0.25f), FrogDark = new Color(0.30f, 0.38f, 0.20f), FrogEye = new Color(1.6f, 1.4f, 0.4f);
        static readonly Color Spider = new Color(0.18f, 0.15f, 0.16f), SpiderEye = new Color(1.8f, 0.4f, 0.4f);
        static readonly Color Drowned = new Color(0.36f, 0.42f, 0.45f), DrownedRag = new Color(0.27f, 0.30f, 0.27f), DrownedEye = new Color(0.6f, 1.6f, 1.2f);
        static readonly Color Corrupt = new Color(1.1f, 0.4f, 1.4f), Wisp = new Color(1.4f, 2.0f, 1.6f), Spore = new Color(0.9f, 0.7f, 1.1f);
        static readonly Color Witch = new Color(0.30f, 0.26f, 0.36f), WitchSkin = new Color(0.78f, 0.70f, 0.56f), Smoke = new Color(0.78f, 0.76f, 0.70f);

        readonly List<int3> _flowers = new List<int3>();
        int2 _flowerCell;
        bool _flowersRead;

        protected override void OnCreate()
        {
            RequireForUpdate<WorldTime>();
            RequireForUpdate<VoxelWorldConfig>();
            RequireForUpdate<WorldMapData>();
        }

        protected override void OnUpdate()
        {
            WorldMap map = SystemAPI.GetSingleton<WorldMapData>().Map;
            if (!map.Swamp.Exists) return;
            WorldTime clock = SystemAPI.GetSingleton<WorldTime>();
            float time = (float)clock.Seconds;
            using (var q = EntityManager.CreateEntityQuery(typeof(SwampCreature)))
            using (var bodies = q.ToComponentDataArray<SwampCreature>(Allocator.Temp))
                foreach (SwampCreature c in bodies)
                {
                    if (!c.Seen || ViewSlice.HidesThingAt(c.Position.y)) continue;
                    Draw(c, time);
                }
            if (Camera.main == null) return;
            Vector3 eye = Camera.main.transform.position;
            float2 eyeXZ = new float2(eye.x, eye.z);
            if (math.distance(eyeXZ, map.Swamp.Centre) > map.Swamp.Radius + SwampRules.BlightBeyond + 120f) return;
            SwampSite s = map.Swamp;
            VoxelReader reader = VoxelReader.Create(EntityManager);
            // O núcleo do coração pulsa (enquanto vive).
            if (!s.HeartDead)
            {
                int3 core = Swamp.Core(s);
                if (reader.IsLoaded(core) && reader.Block(core) == BlockIds.HeartCore && !ViewSlice.HidesThingAt(core.y))
                {
                    float pulse = 0.5f + 0.5f * Mathf.Sin(time * 2.2f);
                    CubeFx.Add(new Vector3(core.x + 0.5f, core.y + 1f, core.z - 0.05f), 0.25f + 0.25f * pulse, Corrupt * (0.6f + 0.6f * pulse), true);
                }
            }
            // A bruxa na porta da palafita.
            int3 door = Swamp.HutDoor(s);
            if (reader.IsLoaded(door) && (new Vector3(door.x, door.y, door.z) - eye).sqrMagnitude < 140f * 140f && !ViewSlice.HidesThingAt(door.y + SwampRules.HutFloor))
            {
                var at = new Vector3(s.Hut.x + 0.5f, s.HutBase + SwampRules.HutFloor + 1f, s.Hut.y + 0.5f);
                CubeFx.Add(Matrix4x4.TRS(at + new Vector3(0f, 0.8f, 0f), Quaternion.identity, new Vector3(0.9f, 1.6f, 0.7f)), Witch, false);
                CubeFx.Add(Matrix4x4.TRS(at + new Vector3(0f, 1.95f, 0f), Quaternion.identity, new Vector3(0.6f, 0.6f, 0.6f)), WitchSkin, false);
                CubeFx.Add(Matrix4x4.TRS(at + new Vector3(0f, 2.4f, 0f), Quaternion.identity, new Vector3(0.9f, 0.25f, 0.9f)), Witch, false);
                CubeFx.Add(Matrix4x4.TRS(at + new Vector3(0f, 2.7f, 0f), Quaternion.identity, new Vector3(0.3f, 0.5f, 0.3f)), Witch, false);
            }
            // Esporos em cubinhos sobre a mancha, perto da câmera.
            if (Swamp.Blighted(s, eyeXZ) || math.distance(eyeXZ, s.HeartCentre) < s.Blight + 40f)
                for (int i = 0; i < 40; i++)
                {
                    uint h = math.hash(new int2(i, 0x5904));
                    float2 off = new float2((h & 0xFF) / 255f - 0.5f, ((h >> 8) & 0xFF) / 255f - 0.5f) * 60f;
                    float2 p = (float2)math.floor(eyeXZ / 4f) * 4f + off;
                    if (!Swamp.Blighted(s, p)) continue;
                    float phase = (time * 0.15f + ((h >> 16) & 0xFF) / 255f) % 1f;
                    int ground = GroundAt(ref reader, p);
                    if (ground == int.MinValue || ViewSlice.HidesThingAt(ground)) continue;
                    CubeFx.Add(new Vector3(p.x + Mathf.Sin(time + i) * 0.6f, ground + 1.2f + phase * 3.5f, p.y), 0.08f * (1f - phase), Spore, true);
                }
            // Fumaça do incenso aceso.
            using (var burning = Incense.Burning(EntityManager, clock.Seconds, Allocator.Temp))
                foreach (float3 b in burning)
                {
                    if (math.distancesq(b.xz, eyeXZ) > 120f * 120f || ViewSlice.HidesThingAt(b.y)) continue;
                    for (int k = 0; k < 5; k++)
                    {
                        float phase = (time * 0.3f + k / 5f) % 1f;
                        CubeFx.Add(new Vector3(b.x + Mathf.Sin(time * 0.7f + k) * 0.3f, b.y + 2f + phase * 2.5f, b.z), 0.14f * (1f - phase * 0.6f), Smoke, false);
                    }
                }
            if (clock.IsNight) Wisps(ref reader, map, eye, time);
        }

        static int GroundAt(ref VoxelReader reader, float2 p)
        {
            int2 c = (int2)math.floor(p);
            for (int y = 40; y > -40; y--)
            {
                var v = new int3(c.x, y, c.y);
                if (!reader.IsLoaded(v)) continue;
                if (reader.IsSolid(v)) return y;
            }
            return int.MinValue;
        }

        /// <summary>O fogo-fátuo: luz que flutua sobre as flores-do-brejo à noite (mostra onde há recurso).</summary>
        void Wisps(ref VoxelReader reader, in WorldMap map, Vector3 eye, float time)
        {
            int2 c = (int2)math.floor(new float2(eye.x, eye.z));
            int2 cell = (int2)math.floor((float2)c / 16f);
            if (!_flowersRead || !cell.Equals(_flowerCell))
            {
                _flowersRead = true;
                _flowerCell = cell;
                _flowers.Clear();
                TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(EntityManager);
                for (int dz = -40; dz <= 40; dz += 1)
                for (int dx = -40; dx <= 40; dx += 1)
                {
                    int2 col = c + new int2(dx, dz);
                    if (!Swamp.InSwamp(map.Swamp, col, ctx.SeedOffset)) continue;
                    TerrainColumn column = TerrainGenerator.Column(col.x, col.y, ctx);
                    if (Swamp.PlantAt(map.Swamp, column, col, ctx.SeedOffset) != BlockIds.SwampFlower) continue;
                    _flowers.Add(new int3(col.x, column.Surface + 1, col.y));
                }
            }
            foreach (int3 f in _flowers)
            {
                if (!reader.IsLoaded(f) || reader.Block(f) != BlockIds.SwampFlower || ViewSlice.HidesThingAt(f.y)) continue;
                uint h = (uint)(f.x * 73856093 ^ f.z * 19349663);
                if ((h & 3) != 0) continue; // nem toda flor tem o seu
                float a = time * 0.6f + (h & 255) / 40f;
                CubeFx.Add(new Vector3(f.x + 0.5f + Mathf.Cos(a) * 0.8f, f.y + 1.4f + 0.4f * Mathf.Sin(a * 1.3f), f.z + 0.5f + Mathf.Sin(a) * 0.8f), 0.16f, Wisp, true);
            }
        }

        static void Draw(in SwampCreature c, float time)
        {
            float rise = c.Rise > 0f ? -c.Rise * 2f : 0f;
            var root = Matrix4x4.TRS(c.Position + new float3(0f, rise, 0f), Quaternion.Euler(0f, c.Heading * Mathf.Rad2Deg, 0f), Vector3.one);
            float step = c.Moving ? Mathf.Sin(c.Stride) * 0.12f : 0f;
            switch (c.Kind)
            {
                case SwampCreatureKind.Lizard:
                    CubeFx.Add(root * Matrix4x4.TRS(new Vector3(0f, 0.35f, 0f), Quaternion.identity, new Vector3(0.7f, 0.4f, 1.6f)), Lizard, false);
                    CubeFx.Add(root * Matrix4x4.TRS(new Vector3(0f, 0.4f, 1.0f), Quaternion.identity, new Vector3(0.5f, 0.35f, 0.6f)), Lizard, false);
                    CubeFx.Add(root * Matrix4x4.TRS(new Vector3(0f, 0.25f, -1.2f), Quaternion.Euler(0f, step * 60f, 0f), new Vector3(0.25f, 0.2f, 1.0f)), Lizard, false);
                    CubeFx.Add(root * Matrix4x4.TRS(new Vector3(0f, 0.2f, 0f), Quaternion.identity, new Vector3(0.5f, 0.1f, 1.2f)), LizardBelly, false);
                    for (int i = 0; i < 4; i++)
                        CubeFx.Add(root * Matrix4x4.TRS(new Vector3(i % 2 == 0 ? 0.45f : -0.45f, 0.12f + (i < 2 ? step : -step), i < 2 ? 0.5f : -0.4f), Quaternion.identity, new Vector3(0.2f, 0.25f, 0.2f)), Lizard, false);
                    break;
                case SwampCreatureKind.Frog:
                    CubeFx.Add(root * Matrix4x4.TRS(new Vector3(0f, 0.4f, 0f), Quaternion.identity, new Vector3(1.2f, 0.7f, 1.1f)), Frog, false);
                    CubeFx.Add(root * Matrix4x4.TRS(new Vector3(0f, 0.25f, 0.2f), Quaternion.identity, new Vector3(1.1f, 0.3f, 0.9f)), FrogDark, false);
                    CubeFx.Add(root * Matrix4x4.TRS(new Vector3(0.35f, 0.85f, 0.4f), Quaternion.identity, Vector3.one * 0.22f), FrogEye, true);
                    CubeFx.Add(root * Matrix4x4.TRS(new Vector3(-0.35f, 0.85f, 0.4f), Quaternion.identity, Vector3.one * 0.22f), FrogEye, true);
                    break;
                case SwampCreatureKind.Spider:
                    CubeFx.Add(root * Matrix4x4.TRS(new Vector3(0f, 0.55f, -0.3f), Quaternion.identity, new Vector3(0.9f, 0.6f, 0.9f)), Spider, false);
                    CubeFx.Add(root * Matrix4x4.TRS(new Vector3(0f, 0.5f, 0.45f), Quaternion.identity, new Vector3(0.5f, 0.4f, 0.5f)), Spider, false);
                    CubeFx.Add(root * Matrix4x4.TRS(new Vector3(0.12f, 0.6f, 0.72f), Quaternion.identity, Vector3.one * 0.09f), SpiderEye, true);
                    CubeFx.Add(root * Matrix4x4.TRS(new Vector3(-0.12f, 0.6f, 0.72f), Quaternion.identity, Vector3.one * 0.09f), SpiderEye, true);
                    for (int i = 0; i < 8; i++)
                    {
                        float side = i % 2 == 0 ? 1f : -1f;
                        float z = 0.3f - (i / 2) * 0.25f;
                        CubeFx.Add(root * Matrix4x4.TRS(new Vector3(side * 0.7f, 0.35f + ((i / 2) % 2 == 0 ? step : -step), z), Quaternion.Euler(0f, 0f, side * 35f), new Vector3(0.7f, 0.08f, 0.08f)), Spider, false);
                    }
                    break;
                default:
                    CubeFx.Add(root * Matrix4x4.TRS(new Vector3(0.22f, 0.6f + step, 0f), Quaternion.identity, new Vector3(0.3f, 1.2f, 0.35f)), DrownedRag, false);
                    CubeFx.Add(root * Matrix4x4.TRS(new Vector3(-0.22f, 0.6f - step, 0f), Quaternion.identity, new Vector3(0.3f, 1.2f, 0.35f)), DrownedRag, false);
                    CubeFx.Add(root * Matrix4x4.TRS(new Vector3(0f, 1.7f, 0f), Quaternion.Euler(8f, 0f, 0f), new Vector3(0.8f, 1.0f, 0.45f)), Drowned, false);
                    CubeFx.Add(root * Matrix4x4.TRS(new Vector3(0.55f, 1.6f, 0.35f), Quaternion.Euler(-70f, 0f, 0f), new Vector3(0.22f, 0.9f, 0.22f)), Drowned, false);
                    CubeFx.Add(root * Matrix4x4.TRS(new Vector3(-0.55f, 1.6f, 0.35f), Quaternion.Euler(-70f, 0f, 0f), new Vector3(0.22f, 0.9f, 0.22f)), Drowned, false);
                    CubeFx.Add(root * Matrix4x4.TRS(new Vector3(0f, 2.45f, 0.05f), Quaternion.identity, new Vector3(0.5f, 0.5f, 0.5f)), Drowned, false);
                    CubeFx.Add(root * Matrix4x4.TRS(new Vector3(0.12f, 2.5f, 0.31f), Quaternion.identity, Vector3.one * 0.08f), DrownedEye, true);
                    CubeFx.Add(root * Matrix4x4.TRS(new Vector3(-0.12f, 2.5f, 0.31f), Quaternion.identity, Vector3.one * 0.08f), DrownedEye, true);
                    break;
            }
            if (c.Corrupt && c.Kind != SwampCreatureKind.Drowned)
                CubeFx.Add((Vector3)c.Position + new Vector3(0f, 1.4f + 0.15f * Mathf.Sin(time * 3f), 0f), 0.09f, Corrupt, true);
        }
    }
}
