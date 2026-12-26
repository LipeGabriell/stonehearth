using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Hearth.Client
{
    /// <summary>
    /// Square particles: every effect in the world is made of little cubes, never round sprites
    /// (Stonehearth's fires are heaps of glowing cubes and its embers are squares rising). Colours go
    /// in steps, not smooth fades: a particle jumps from yellow to orange to red as it ages, and gets
    /// smaller in steps too. Glowing ones are drawn unlit and brighter than white, so the bloom
    /// lights them up.
    ///
    /// The effects keep no state: each particle's spawn, path and colour come from a hash of its
    /// number and its turn, so any number of fires costs nothing between frames. Cubes of one
    /// colour are drawn together (instanced) when the frame's drawing is done (Flush).
    /// </summary>
    public static class CubeFx
    {
        // ---------------------------------------------------------------- colour steps

        static Color Hdr(int rgb, float intensity) =>
            new Color(((rgb >> 16) & 255) / 255f * intensity, ((rgb >> 8) & 255) / 255f * intensity, (rgb & 255) / 255f * intensity, 1f);

        /// <summary>A flame, from its heart to its tips.</summary>
        public static readonly Color[] FlameSteps =
        {
            Hdr(0xFFE79A, 3.0f), Hdr(0xFFC93A, 2.7f), Hdr(0xFF9A22, 2.3f), Hdr(0xF2641C, 1.9f), Hdr(0xC8321A, 1.5f),
        };
        /// <summary>Embers rising off a fire.</summary>
        public static readonly Color[] EmberSteps =
        {
            Hdr(0xFFB13B, 3.2f), Hdr(0xFF7A22, 2.6f), Hdr(0xE8441C, 2.0f), Hdr(0xA8261A, 1.4f),
        };
        /// <summary>A rare thing's aura: orange, like a legendary item.</summary>
        public static readonly Color[] LegendSteps =
        {
            Hdr(0xFFB02E, 3.0f), Hdr(0xFF8A1A, 2.7f), Hdr(0xF06A16, 2.3f), Hdr(0xD8501A, 1.9f),
        };
        /// <summary>Chimney smoke, dark at the chimney and paler as it climbs (lit, not glowing).</summary>
        public static readonly Color[] SmokeSteps =
        {
            Hex(0x6E6862), Hex(0x8C8680), Hex(0xAAA49E), Hex(0xC8C3BD), Hex(0xE2DED8),
        };

        static Color Hex(int rgb) => Hdr(rgb, 1f);

        // ---------------------------------------------------------------- drawing

        struct Batch
        {
            public Color Color;
            public bool Glow;
            public List<Matrix4x4> Cubes;
        }

        static readonly List<Batch> s_batches = new List<Batch>();
        static readonly Dictionary<(Color, bool), int> s_find = new Dictionary<(Color, bool), int>();
        static readonly Matrix4x4[] s_chunk = new Matrix4x4[1023];
        static Material s_glow, s_lit;
        static MaterialPropertyBlock s_props;
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        /// <summary>Benchmarks and tests: cubes drawn in the last flush.</summary>
        public static int LastCount;

        /// <summary>The two materials live in Resources/Fx, so a build carries them (and the
        /// instanced versions of their shaders): an unlit one for what glows, a lit one for the rest.</summary>
        static bool Ready()
        {
            if (Hearth.Client.Cubes.Mesh == null) return false;
            if (s_props == null) s_props = new MaterialPropertyBlock();
            if (s_lit == null)
            {
                Material lit = Resources.Load<Material>("Fx/CubeLit");
                s_lit = lit != null ? new Material(lit) { name = "Cube particles, lit (runtime)", hideFlags = HideFlags.DontSave, enableInstancing = true } : Hearth.Client.Cubes.Material;
            }
            if (s_glow == null)
            {
                Material glow = Resources.Load<Material>("Fx/CubeGlow");
                // Without it (never in a build), glowing cubes are drawn lit: duller, but there.
                s_glow = glow != null ? new Material(glow) { name = "Cube particles, glow (runtime)", hideFlags = HideFlags.DontSave, enableInstancing = true } : s_lit;
            }
            return s_lit != null && s_glow != null;
        }

        /// <summary>One cube, centred at a place, axis-aligned.</summary>
        public static void Add(Vector3 centre, float size, Color color, bool glow)
        {
            // The same as TRS with no turn, without working through a rotation for each cube.
            var m = new Matrix4x4();
            m.m00 = size; m.m11 = size; m.m22 = size; m.m33 = 1f;
            m.m03 = centre.x; m.m13 = centre.y; m.m23 = centre.z;
            Add(m, color, glow);
        }

        /// <summary>One box by its matrix (a unit cube scaled, turned and placed).</summary>
        public static void Add(Matrix4x4 matrix, Color color, bool glow)
        {
            if (Hearth.Voxels.ViewSlice.HidesThingAt(matrix.m13)) return; // above the cut level
            // Effects add runs of cubes of one colour: skip the lookup when it is the last one's.
            int i;
            if (s_last >= 0 && s_last < s_batches.Count && s_batches[s_last].Glow == glow && SameColor(s_batches[s_last].Color, color))
                i = s_last;
            else if (!s_find.TryGetValue((color, glow), out i))
            {
                i = s_batches.Count;
                s_batches.Add(new Batch { Color = color, Glow = glow, Cubes = new List<Matrix4x4>(64) });
                s_find[(color, glow)] = i;
            }
            s_batches[i].Cubes.Add(matrix);
            s_last = i;
        }

        static int s_last = -1;

        static bool SameColor(Color a, Color b) => a.r == b.r && a.g == b.g && a.b == b.b && a.a == b.a;

        /// <summary>Draw a run of lit cubes of one colour now, from matrices made elsewhere (in a Burst
        /// job: no copying them one by one). Above the view's cut level they should be left out already.</summary>
        public static void DrawNow(Unity.Collections.NativeArray<Matrix4x4> matrices, int count, Color color)
        {
            if (count <= 0 || !Ready()) return;
            s_props.SetColor(BaseColor, color);
            var rp = new RenderParams(s_lit)
            {
                matProps = s_props,
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = true,
            };
            for (int start = 0; start < count; start += s_chunk.Length)
                Graphics.RenderMeshInstanced(rp, Hearth.Client.Cubes.Mesh, 0, matrices, Mathf.Min(s_chunk.Length, count - start), start);
            LastDirect += count;
        }

        /// <summary>Tests: cubes drawn with DrawNow since this was last set to zero.</summary>
        public static int LastDirect;

        /// <summary>Draw what was added this frame (call when the frame's drawing is done).</summary>
        public static void Flush()
        {
            int count = 0;
            if (Ready())
            {
                foreach (Batch b in s_batches)
                {
                    if (b.Cubes.Count == 0) continue;
                    s_props.SetColor(BaseColor, b.Color);
                    var rp = new RenderParams(b.Glow ? s_glow : s_lit)
                    {
                        matProps = s_props,
                        shadowCastingMode = ShadowCastingMode.Off,
                        receiveShadows = !b.Glow,
                    };
                    for (int start = 0; start < b.Cubes.Count; start += s_chunk.Length)
                    {
                        int n = Mathf.Min(s_chunk.Length, b.Cubes.Count - start);
                        b.Cubes.CopyTo(start, s_chunk, 0, n);
                        Graphics.RenderMeshInstanced(rp, Hearth.Client.Cubes.Mesh, 0, s_chunk, n);
                    }
                    count += b.Cubes.Count;
                }
            }
            foreach (Batch b in s_batches) b.Cubes.Clear();
            if (count > 0 || s_batches.Count > 0) LastCount = count;
        }

        // ---------------------------------------------------------------- the effects

        /// <summary>0..1 from two numbers, the same every time.</summary>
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

        /// <summary>Where particle i is in its life (0..1) and which turn of it this is.</summary>
        static float Life(float t, int seed, int i, float period, out int turn)
        {
            float x = t / period + Hash(seed, i * 7 + 1);
            turn = Mathf.FloorToInt(x);
            return x - turn;
        }

        /// <summary>A size snapped to steps, so cubes shrink in jumps like pixels.</summary>
        static float Stepped(float size, float step) => Mathf.Max(step, Mathf.Round(size / step) * step);

        static Color StepOf(Color[] steps, float life, float jitter) =>
            steps[Mathf.Clamp((int)(life * steps.Length + jitter), 0, steps.Length - 1)];

        /// <summary>
        /// A fire: glowing cubes flickering up from the base, big and white-yellow at the heart,
        /// smaller and red at the tips; embers (red and orange squares) rising off it and drifting
        /// with the wind. scale 1 is a campfire; a fire in an oven's mouth is about 0.35.
        /// </summary>
        public static void Fire(Vector3 foot, float scale, float t, int seed, int flames = 26, int embers = 18)
        {
            embers = (int)(embers * GameSettings.ParticleShare); // embers are particles (the player's setting); the flames stay
            for (int i = 0; i < flames; i++)
            {
                float period = 0.55f + 0.35f * Hash(seed, i);
                float life = Life(t, seed, i, period, out int turn);
                float a = Hash(seed + i, turn), b = Hash(seed - i, turn + 11), c = Hash(seed * 3 + i, turn + 23);
                // Born in a square at the base, narrowing as it climbs (no rings: squares only).
                float spread = 0.62f * (1f - life * 0.6f);
                Vector3 p = foot + new Vector3((a - 0.5f) * spread, 0.1f + life * 0.95f * (0.75f + 0.5f * c), (b - 0.5f) * spread) * scale;
                float centre = 1f - Mathf.Clamp01(Mathf.Max(Mathf.Abs(a - 0.5f), Mathf.Abs(b - 0.5f)) * 2f);
                float size = Stepped(Mathf.Lerp(0.3f, 0.08f, life) * (0.75f + 0.35f * centre) * scale, 0.04f * scale);
                // The heart (low and in the middle) is the palest; the edges start orange.
                Add(p, size, StepOf(FlameSteps, life, (1f - centre) * 1.4f), true);
            }
            for (int i = 0; i < embers; i++)
            {
                float period = 1.5f + 1.3f * Hash(seed + 101, i);
                float life = Life(t, seed + 101, i, period, out int turn);
                // Some turns rest (fewer embers at a time, coming in fits).
                if (Hash(seed + 7, turn * 31 + i) < 0.3f) continue;
                float a = Hash(seed + i, turn + 3), b = Hash(seed - i, turn + 5), c = Hash(seed + 2 * i, turn + 9);
                // Near its end an ember winks out and back once or twice before it goes.
                if (life > 0.78f && Mathf.FloorToInt(t * 9f + i) % 2 == 0) continue;
                Vector2 wind = Wind.Direction * (life * life * (0.5f + Wind.Strength) * 1.4f);
                float sway = Mathf.Sin(t * 2.3f + i * 1.7f) * 0.18f * life;
                Vector3 p = foot + new Vector3((a - 0.5f) * 0.5f + wind.x + sway, 0.5f + life * (1.8f + 1.4f * c), (b - 0.5f) * 0.5f + wind.y - sway * 0.5f) * scale;
                float size = (c > 0.6f ? 0.1f : 0.07f) * scale;
                Add(p, size, StepOf(EmberSteps, life, a * 0.6f), true);
            }
        }

        /// <summary>Smoke from a chimney: grey squares climbing, growing, drifting with the wind
        /// and paling as they go. strength 0..1 thins it out.</summary>
        public static void Smoke(Vector3 top, float t, int seed, float strength = 1f, int puffs = 8)
        {
            for (int i = 0; i < puffs; i++)
            {
                float period = 3.6f + 1.4f * Hash(seed, i);
                float life = Life(t, seed, i, period, out int turn);
                if (Hash(seed + 13, turn * 17 + i) > strength) continue;
                float a = Hash(seed + i, turn), b = Hash(seed - i, turn + 4);
                Vector2 wind = Wind.Direction * (life * (0.6f + 1.6f * Wind.Strength) * 1.6f);
                float sway = Mathf.Sin(t * 0.9f + i * 2.1f) * 0.2f * life;
                Vector3 p = top + new Vector3((a - 0.5f) * 0.25f + wind.x + sway, 0.15f + life * 3.6f, (b - 0.5f) * 0.25f + wind.y);
                // Grows as it climbs, then thins away at the end.
                float grow = Mathf.Lerp(0.2f, 0.62f, Mathf.Clamp01(life * 1.6f)) * (life > 0.8f ? (1f - life) / 0.2f : 1f);
                float size = Stepped(grow, 0.08f);
                Add(p, size, StepOf(SmokeSteps, life, a * 0.5f), false);
            }
        }

        /// <summary>Fumaça de vulcão: escura embaixo, cinza no alto.</summary>
        public static readonly Color[] AshSteps = { Hex(0x2C2828), Hex(0x3A3535), Hex(0x4C4643), Hex(0x645E5A), Hex(0x7E7873) };

        /// <summary>
        /// Uma coluna de fumaça grande, em cubos de vários blocos, para ser vista de longe: sobe de um
        /// chão de width blocos até height, abre e deriva com o vento. place muda cada cubo de lugar e de
        /// tamanho (null: como está), para desenhar perto o que fica além da névoa da borda.
        /// </summary>
        public static void Plume(Vector3 foot, float t, int seed, float width, float height, int puffs, float size, System.Func<Vector3, float, (Vector3, float)> place = null)
        {
            for (int i = 0; i < puffs; i++)
            {
                float period = 15f + 7f * Hash(seed, i);
                float life = Life(t, seed, i, period, out int turn);
                float a = Hash(seed + i, turn) - 0.5f, b = Hash(seed - i, turn + 4) - 0.5f, c = Hash(seed + 3 * i, turn + 9);
                float climb = 1f - (1f - life) * (1f - life); // sai depressa e vai parando
                float spread = width * (0.7f + 1.5f * climb);
                Vector2 wind = Wind.Direction * (climb * climb * height * (0.12f + 0.3f * Wind.Strength));
                Vector3 p = foot + new Vector3(a * spread + wind.x, climb * height, b * spread + wind.y);
                float grow = Mathf.Lerp(0.55f, 1.25f, climb) * (0.7f + 0.6f * c) * (life > 0.85f ? (1f - life) / 0.15f : 1f);
                float edge = Stepped(size * grow, size * 0.12f);
                if (place != null) (p, edge) = place(p, edge);
                Add(p, edge, StepOf(AshSteps, climb, c * 0.9f), false);
            }
        }

        /// <summary>Um jato de lava em cubos acesos: sobem até height, abrem em leque e caem em volta.</summary>
        public static void Fountain(Vector3 mouth, float t, int seed, float height, float reach, int cubes, float size, System.Func<Vector3, float, (Vector3, float)> place = null)
        {
            // Subida e queda: h = v²/2g, com g de 14 blocos/s².
            const float g = 14f;
            for (int i = 0; i < cubes; i++)
            {
                float top = height * (0.45f + 0.55f * Hash(seed, i * 5 + 2)), speed = Mathf.Sqrt(2f * g * top), flight = 2f * speed / g;
                float life = Life(t, seed, i, flight, out int turn), at = life * flight;
                float a = Hash(seed + i, turn) - 0.5f, b = Hash(seed - i, turn + 6) - 0.5f;
                Vector3 p = mouth + new Vector3(a * 2f * reach * life, speed * at - 0.5f * g * at * at, b * 2f * reach * life);
                float edge = Stepped(size * Mathf.Lerp(1f, 0.5f, life), size * 0.25f);
                if (place != null) (p, edge) = place(p, edge);
                Add(p, edge, StepOf(FlameSteps, life, 0.4f * Hash(seed + 7, turn + i)), true);
            }
        }

        /// <summary>A rare thing lying about: gold and orange squares rising round it, like a
        /// legendary item's aura.</summary>
        public static void Aura(Vector3 feet, float t, int seed, int sparks = 14)
        {
            for (int i = 0; i < sparks; i++)
            {
                float period = 1.4f + 0.8f * Hash(seed, i);
                float life = Life(t, seed, i, period, out int turn);
                float a = Hash(seed + i, turn), b = Hash(seed - i, turn + 2);
                // Round the edge of the block's square, rising straight up.
                float along = (a - 0.5f) * 0.8f;
                float side = b < 0.5f ? -0.36f : 0.36f;
                bool xSide = Hash(seed + 5, turn + i) < 0.5f;
                Vector3 p = feet + new Vector3(xSide ? side : along, 0.08f + life * 1.6f, xSide ? along : side);
                float size = life < 0.5f ? 0.11f : 0.07f;
                Add(p, size, StepOf(LegendSteps, life, b * 0.5f), true);
            }
        }

        /// <summary>Sparks off a hammer on an anvil or a forge: a quick burst of bright squares.</summary>
        public static void Sparks(Vector3 at, float t, int seed, int count = 8)
        {
            for (int i = 0; i < count; i++)
            {
                float period = 0.45f + 0.3f * Hash(seed, i);
                float life = Life(t, seed, i, period, out int turn);
                if (Hash(seed + 3, turn * 13 + i) < 0.4f) continue;
                float a = Hash(seed + i, turn) - 0.5f, b = Hash(seed - i, turn + 6) - 0.5f;
                Vector3 p = at + new Vector3(a * life * 1.2f, life * 0.7f - life * life * 0.9f, b * life * 1.2f);
                Add(p, 0.045f, StepOf(EmberSteps, life, 0f), true);
            }
        }

        /// <summary>Is this a rare thing (it shows an aura where it lies)?</summary>
        public static bool IsRare(Hearth.Voxels.Construction.Item item) =>
            Hearth.Voxels.Construction.ItemCatalog.Value(item) >= RareValue;

        /// <summary>Coins at a neutral town from which a thing counts as rare.</summary>
        public const int RareValue = 40;
    }
}
