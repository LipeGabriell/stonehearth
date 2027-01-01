using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Client
{
    /// <summary>
    /// H4-6, provisório até a arte própria (PENDENCIAS-TELA-E-ARTE): a lava como blocos acesos de
    /// laranja a amarelo (a altura de cada um pela quantidade), sem transparência; cubinhos de brasa
    /// subindo dela; a madeira em chamas com o fogo de cubos por 10 s; a peça que arde, idem. Os
    /// blocos de cada subchunk são refeitos só quando a lava dele muda.
    /// </summary>
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial class LavaRenderSystem : SystemBase
    {
        /// <summary>Lava é desenhada a até tanto da câmera.</summary>
        const float DrawReach = 260f;
        readonly Dictionary<int3, List<(Matrix4x4 Box, Color Color, Vector3 Top)>> _bySub = new Dictionary<int3, List<(Matrix4x4, Color, Vector3)>>();
        /// <summary>De quatro em quatro blocos, onde a lava de cada subchunk ilumina (e se é numa caverna, sempre escura).</summary>
        readonly Dictionary<int3, List<(Vector3 At, float Share, bool Cave)>> _glow = new Dictionary<int3, List<(Vector3, float, bool)>>();
        EntityQuery _burningParts, _burningCarts, _potFires;

        /// <summary>Quatro tons (poucos lotes de desenho): do vermelho da lava rasa ao amarelo da mais quente.</summary>
        static readonly Color[] Tones =
        {
            new Color(1.6f, 0.35f, 0.1f), new Color(2.2f, 0.55f, 0.12f), new Color(2.6f, 0.9f, 0.2f), new Color(3.0f, 1.5f, 0.35f),
        };

        protected override void OnCreate()
        {
            _burningParts = GetEntityQuery(ComponentType.ReadOnly<BurningPart>(), ComponentType.ReadOnly<MechanicalPart>());
            _burningCarts = GetEntityQuery(ComponentType.ReadOnly<BurningCart>(), ComponentType.ReadOnly<Cart>());
            _potFires = GetEntityQuery(ComponentType.ReadOnly<PotFire>());
            RequireForUpdate<LavaState>();
        }

        protected override void OnUpdate()
        {
            if (!Lava.TryState(EntityManager, out LavaState lava)) return;
            float t = UnityEngine.Time.time; // tempo de jogo: a pausa para as faíscas
            // O que mudou: refeito por subchunk.
            if (!lava.Changed.IsEmpty)
            {
                using NativeArray<int3> subs = lava.Changed.ToNativeArray(Allocator.Temp);
                foreach (int3 s in subs) _bySub.Remove(s);
                foreach (KVPair<int3, LavaCell> pair in lava.Cells)
                {
                    int3 sub = VoxelMath.WorldToSubchunk(pair.Key, new int3(16));
                    if (!lava.Changed.Contains(sub)) continue;
                    if (!_bySub.TryGetValue(sub, out var list)) _bySub[sub] = list = new List<(Matrix4x4, Color, Vector3)>();
                    int3 p = pair.Key;
                    if (lava.Cells.TryGetValue(p + new int3(0, 1, 0), out LavaCell up) && up.Amount > 0) continue; // coberta por mais lava
                    float h = math.max(0.12f, pair.Value.Amount / (float)LavaRules.Max);
                    var box = Matrix4x4.TRS(new Vector3(p.x + 0.5f, p.y + h * 0.5f, p.z + 0.5f), Quaternion.identity, new Vector3(1f, h, 1f));
                    int tone = pair.Value.Amount <= LavaRules.ThinAmount ? 0 : 1 + (int)(Hash(p.x, p.z) * 2.99f);
                    list.Add((box, Tones[tone], new Vector3(p.x + 0.5f, p.y + h, p.z + 0.5f)));
                }
                foreach (int3 s in subs)
                    if (_bySub.TryGetValue(s, out var made))
                    {
                        made.Sort((a, b) => a.Color.r.CompareTo(b.Color.r)); // um tom seguido do outro
                        Light(s, made);
                    }
                    else _glow.Remove(s);
                lava.Changed.Clear();
            }
            Camera cam = Camera.main;
            Vector3 eye = cam != null ? cam.transform.position : Vector3.zero;
            foreach (var pair in _bySub)
            {
                int3 sub = pair.Key;
                var centre = new Vector3(sub.x * 16 + 8, sub.y * 16 + 8, sub.z * 16 + 8);
                if (cam != null && (centre - eye).sqrMagnitude > DrawReach * DrawReach) continue;
                int i = 0;
                foreach (var (box, color, top) in pair.Value)
                {
                    // De vez em quando uma brasa que sobe.
                    CubeFx.Add(box, color, true);
                    if ((i++ % 23) == 0)
                    {
                        float life = (t * 0.6f + Hash((int)top.x, (int)top.z)) % 1f;
                        CubeFx.Add(top + new Vector3(0f, life * 2.2f, 0f), life < 0.5f ? 0.1f : 0.06f, CubeFx.EmberSteps[Mathf.Min(3, (int)(life * 4f))], true);
                    }
                }
            }
            foreach (var pair in _glow)
            {
                int3 sub = pair.Key;
                if (cam != null && (new Vector3(sub.x * 16 + 8, sub.y * 16 + 8, sub.z * 16 + 8) - eye).sqrMagnitude > LightReach * LightReach) continue;
                foreach (var (at, share, cave) in pair.Value)
                {
                    int id = (int)math.hash(new float3(at.x, at.y, at.z));
                    FireLights.Add(id, at, FireLights.Seal, 1.5f * share * FireLights.Flicker(id, t * 0.25f), 6.5f, always: cave);
                }
            }
            // A madeira que arde: o fogo de cubos sobre o bloco, e sobre a peça.
            foreach (KVPair<int3, LavaBurning> pair in lava.Burning)
            {
                int3 p = pair.Key;
                CubeFx.Fire(new Vector3(p.x + 0.5f, p.y + 0.2f, p.z + 0.5f), 0.7f, t, p.x * 31 + p.z * 17 + p.y);
                FireLights.Patch(1, new Vector3(p.x + 0.5f, p.y + 1.3f, p.z + 0.5f), FireLights.Blaze, 1f, 6f);
            }
            if (!_burningParts.IsEmpty)
            {
                using var parts = _burningParts.ToComponentDataArray<MechanicalPart>(Allocator.Temp);
                foreach (MechanicalPart part in parts)
                {
                    CubeFx.Fire(new Vector3(part.Anchor.x + 0.5f, part.Anchor.y, part.Anchor.z + 0.5f), 1f, t, part.Anchor.x * 13 + part.Anchor.z);
                    FireLights.Patch(1, new Vector3(part.Anchor.x + 0.5f, part.Anchor.y + 1.2f, part.Anchor.z + 0.5f), FireLights.Blaze, 1f, 5.5f);
                }
            }
            if (!_burningCarts.IsEmpty)
            {
                using var carts = _burningCarts.ToComponentDataArray<Cart>(Allocator.Temp);
                foreach (Cart c in carts)
                {
                    CubeFx.Fire(new Vector3(c.Cell.x + 0.5f, c.Cell.y + 0.5f, c.Cell.z + 0.5f), 1.2f, t, c.Cell.x * 13 + c.Cell.z);
                    FireLights.Patch(1, new Vector3(c.Cell.x + 0.5f, c.Cell.y + 1.6f, c.Cell.z + 0.5f), FireLights.Blaze, 1.2f, 6.5f);
                }
            }
            if (_potFires.IsEmpty) return;
            // O fogo do pote no chão: um no meio e quatro em volta, até apagar.
            using var pots = _potFires.ToComponentDataArray<PotFire>(Allocator.Temp);
            foreach (PotFire f in pots)
            {
                FireLights.Patch(1, new Vector3(f.Cell.x + 0.5f, f.Cell.y + 1.2f, f.Cell.z + 0.5f), FireLights.Blaze, 1.1f, 6f);
                for (int k = 0; k < 5; k++)
                {
                    float x = k == 1 ? 1.5f : k == 2 ? -1.5f : 0f, z = k == 3 ? 1.5f : k == 4 ? -1.5f : 0f;
                    CubeFx.Fire(new Vector3(f.Cell.x + 0.5f + x, f.Cell.y, f.Cell.z + 0.5f + z), 0.8f, t, f.Cell.x * 13 + f.Cell.z + k * 7);
                }
            }
        }

        /// <summary>A luz da lava chega a até tanto da câmera.</summary>
        const float LightReach = 140f;
        readonly Dictionary<int2, (Vector3 Sum, int Count)> _spots = new Dictionary<int2, (Vector3, int)>();

        /// <summary>Uma luz para cada quadrado de 4 × 4 com pelo menos duas células de lava à vista: refeita só com ela.</summary>
        void Light(int3 sub, List<(Matrix4x4 Box, Color Color, Vector3 Top)> cells)
        {
            _spots.Clear();
            foreach (var (_, _, top) in cells)
            {
                var key = (int2)math.floor(new float2(top.x, top.z) / 4f);
                _spots.TryGetValue(key, out var s);
                _spots[key] = (s.Sum + top, s.Count + 1);
            }
            if (!_glow.TryGetValue(sub, out var lights)) _glow[sub] = lights = new List<(Vector3, float, bool)>();
            lights.Clear();
            DeepLight caves = DeepLight.For(EntityManager);
            VoxelReader reader = VoxelReader.Create(EntityManager);
            foreach (var spot in _spots.Values)
            {
                if (spot.Count < 2 && cells.Count > 1) continue;
                Vector3 at = spot.Sum / spot.Count + Vector3.up * 0.9f;
                lights.Add((at, Mathf.Clamp01(0.45f + spot.Count * 0.07f), caves.InCave(EntityManager, ref reader, (int3)math.floor((float3)at))));
            }
        }

        static float Hash(int a, int b)
        {
            unchecked
            {
                uint h = (uint)a * 374761393u + (uint)b * 668265263u + 2246822519u;
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFFFF) / 16777216f;
            }
        }
    }

    /// <summary>H4-6, provisório: o aviso "vai queimar" no cursor de obra (peça de madeira a até 1 bloco da lava).</summary>
    public static class LavaCursor
    {
        public const string WillBurn = "vai queimar";

        public static bool Burns(EntityManager em, PartKind kind, int3 anchor, byte orientation, byte style = 0)
        {
            var part = new MechanicalPart { Kind = kind, Anchor = anchor, Orientation = orientation, OpeningStyle = style };
            if (!Fire.Wooden(part) || !Lava.TryState(em, out LavaState lava) || lava.Cells.Count == 0) return false;
            using var cells = new NativeList<int3>(16, Allocator.Temp);
            return Fire.NearLava(lava.Cells, part, cells);
        }

        /// <summary>Uma casa (ou parede) de madeira com alguma parte a até 1 bloco da lava.</summary>
        public static bool Burns(EntityManager em, ushort wall, int3 min, int3 max) =>
            Lava.Burns(wall) && Lava.TryState(em, out LavaState lava) && Lava.Near(lava.Cells, min, max, LavaRules.BurnReach);

        /// <summary>Chamas de aviso sobre o lugar (provisório: cubinhos de fogo pequenos).</summary>
        public static void Mark(int3 at)
        {
            CubeFx.Fire(new Vector3(at.x + 0.5f, at.y + 0.1f, at.z + 0.5f), 0.45f, Time.time, at.x * 7 + at.z, 10, 0);
        }
    }
}
