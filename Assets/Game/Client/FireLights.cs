using System.Collections.Generic;
using Hearth.Voxels;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Profiling;
using UnityEngine;

namespace Hearth.Client
{
    /// <summary>
    /// Toda luz de fogo do jogo passa por aqui (specs/ILUMINACAO.md): fogueira, lampião, forno, incêndio, lava,
    /// sopro, magia. Quem desenha o fogo diz, a cada quadro, onde ele está (como em CubeFx); no fim do quadro
    /// ficam as mais fortes e mais perto da câmera, até o teto, e as quatro primeiras fazem sombra. Quem entra
    /// ou sai da conta acende e apaga aos poucos, sem piscar.
    ///
    /// Não há componente Light nenhum: são números entregues aos shaders do mundo (HearthNight.hlsl), que fazem
    /// a conta da prévia (queda, cor escura levantada, sombra de bloco e de modelo). Nada é alocado por quadro.
    ///
    /// Para uma magia nova: FireLights.Magic(id, onde, cor, força, raio), todo quadro enquanto ela durar, e
    /// FireLights.Dim(0,66f) se a noite deve escurecer para o fogo mandar na cena.
    /// </summary>
    public static class FireLights
    {
        /// <summary>O teto de luzes acesas; no preset Baixo, a metade.</summary>
        public const int Cap = 24, LowCap = 12;
        /// <summary>No máximo tantas são de magia (EXTRA-13), e tantas fazem sombra.</summary>
        public const int MagicCap = 4, Shadowed = 4;
        /// <summary>Lugares: o teto e as que ainda estão apagando. Igual a HEARTH_LAMPS.</summary>
        public const int Slots = 32;
        /// <summary>As caixas de modelos que fazem sombra: no todo (HEARTH_BOXES) e por luz.</summary>
        public const int BoxCap = 56, BoxesPerLight = BoxCap / Shadowed;
        /// <summary>Segundos para acender ou apagar quando entra ou sai da conta, e para a sombra aparecer.</summary>
        const float FadeSeconds = 0.35f;
        /// <summary>A luz faz sombra a até tanto do ponto que a câmera olha (o mapa de blocos vai um pouco além).</summary>
        const float ShadowReach = 44f;

        // As cores da receita, da prévia (Hearth, a lenha da fogueira, fica entre a brasa e o chão em chamas).
        public static readonly Color Ember = Cozy.Hex(0xFF9A40), Blaze = Cozy.Hex(0xFF7426), Seal = Cozy.Hex(0xFF6A1E), Hearth = Cozy.Hex(0xFF8833),
            Phoenix = Cozy.Hex(0xFFB050), Gold = Cozy.Hex(0xFFCF74), Heal = Cozy.Hex(0xFFD067);

        struct Ask
        {
            public int Id;
            public Vector3 At;
            public Vector3 Color; // sRGB vezes a força, como na prévia
            public float Radius, Score;
            /// <summary>Quantos focos já entraram nesta luz (Patch).</summary>
            public int Spots;
            public bool Magic, Eased;
        }

        struct Held
        {
            public int Id;
            public bool Used, Wanted, Magic, Eased;
            public Vector3 At, Color;
            public float Radius, Weight, Score, Shadow;
            /// <summary>O lugar de sombra (0 a 3), ou -1.</summary>
            public int Place;
        }

        static Ask[] s_asks = new Ask[256];
        static int s_count;
        static readonly Dictionary<int, int> s_byId = new Dictionary<int, int>(256);
        static readonly Held[] s_held = new Held[Slots];
        static readonly int[] s_best = new int[Cap];
        static readonly int[] s_places = new int[Shadowed]; // que luz está em cada lugar de sombra
        static readonly Vector4[] s_at = new Vector4[Slots], s_color = new Vector4[Slots], s_lampBoxes = new Vector4[Shadowed];
        static readonly Vector4[] s_boxes = new Vector4[BoxCap * 3];
        static readonly float[] s_boxFar = new float[BoxCap];
        static readonly int[] s_boxCount = new int[Shadowed];
        static readonly Plane[] s_planes = new Plane[6];
        static float s_night, s_dim = 1f, s_dimAsked = 1f;

        static readonly int LampAt = Shader.PropertyToID("_HearthLampAt"), LampColor = Shader.PropertyToID("_HearthLampColor"),
            LampBoxes = Shader.PropertyToID("_HearthLampBoxes"), BoxRows = Shader.PropertyToID("_HearthBoxes"), NightId = Shader.PropertyToID("_HearthNight");
        static readonly ProfilerMarker s_marker = new ProfilerMarker(ProfilerCategory.Scripts, "Aconchego.Luzes");

        /// <summary>Quanto é noite (0 a 1): o fogo ao ar livre ilumina na mesma medida. DayNight o põe.</summary>
        public static float Night { get => s_night; set => s_night = value; }

        /// <summary>Quanto o ambiente e a lua ficam, enquanto uma magia grande escurece a cena (1: tudo).</summary>
        public static float Dimmed => s_dim;

        /// <summary>Há quem feche o quadro (FireLightManager); sem ele, nos testes sem tela, ninguém acende nada.</summary>
        public static bool Active;

        /// <summary>Testes: quantas luzes foram para o shader e quantas com sombra.</summary>
        public static int Lit { get; private set; }
        public static int WithShadow { get; private set; }
        public static int LitMagic { get; private set; }

        /// <summary>Testes: há uma luz acesa a até tanto deste ponto?</summary>
        public static bool LitNear(Vector3 at, float reach)
        {
            foreach (Held l in s_held) if (l.Used && l.Weight > 0.2f && Vector3.Distance(l.At, at) < reach) return true;
            return false;
        }

        /// <summary>
        /// Uma chama acesa neste quadro. id: sempre o mesmo para a mesma chama (é por ele que ela não pisca);
        /// power: 1 é um lampião, 2 uma fogueira grande; radius em blocos (a prévia mede em voxels: 10 por bloco).
        /// always: ilumina também de dia (dentro de caverna), com pouco mais de metade da força.
        /// </summary>
        public static void Add(int id, Vector3 at, Color color, float power, float radius, bool always = false) =>
            Ask_(id, at, color, always ? power * Mathf.Lerp(0.55f, 1f, s_night) : power * s_night, radius, false, false);

        /// <summary>Uma luz de magia (no máximo quatro por quadro: ficam as mais fortes, todas com sombra).</summary>
        public static void Magic(int id, Vector3 at, Color color, float power, float radius) =>
            Ask_(id, at, color, power * s_night, radius, true, false);

        /// <summary>
        /// Fogo espalhado (chão em chamas, lava, madeira que arde): os focos do mesmo quadrado de quatro blocos
        /// viram uma luz só, no meio deles e mais forte quanto mais houver.
        /// </summary>
        public static void Patch(int kind, Vector3 at, Color color, float power, float radius, bool magic = false, bool always = false)
        {
            int3 cell = (int3)math.floor((float3)at / 4f);
            int id = (int)math.hash(new int4(cell, kind * 7919 + 13));
            if (!always) power *= s_night;
            if (power <= 0.02f) return;
            if (!s_byId.TryGetValue(id, out int i)) { Ask_(id, at, color, power, radius, magic, true); return; }
            ref Ask a = ref s_asks[i];
            // O meio anda até a média; a força cresce cada vez menos, até uma vez e meia a de uma chama.
            float was = a.Color.magnitude, one = new Vector3(color.r, color.g, color.b).magnitude * power;
            a.At = Vector3.Lerp(a.At, at, 1f / ++a.Spots);
            a.Color *= Mathf.Min(1.1f, Mathf.Max(1f, 1.5f * one / Mathf.Max(was, 1e-4f)));
        }

        /// <summary>Uma magia grande escurece o ambiente e a lua (0,66 canalizando, 0,82 no rasante), aos poucos.</summary>
        public static void Dim(float share) => s_dimAsked = Mathf.Min(s_dimAsked, Mathf.Clamp(share, 0.5f, 1f));

        /// <summary>O tremor de uma chama, 0,9 a 1,1, um para cada id.</summary>
        public static float Flicker(int id, float t)
        {
            float s = (id & 1023) * 1.7f;
            return 1f + 0.1f * Mathf.Sin(t * 9f + s) * Mathf.Sin(t * 5.3f + s * 0.5f);
        }

        static void Ask_(int id, Vector3 at, Color color, float power, float radius, bool magic, bool eased)
        {
            if (!Active || power <= 0.02f || radius <= 0.1f || ViewSlice.HidesThingAt(at.y)) return;
            if (s_count == s_asks.Length)
            {
                if (s_count >= 2048) return;
                System.Array.Resize(ref s_asks, s_count * 2); // só na primeira vez que o mundo pede tanto
            }
            s_byId[id] = s_count;
            s_asks[s_count++] = new Ask { Id = id, At = at, Color = new Vector3(color.r, color.g, color.b) * power, Radius = radius, Magic = magic, Eased = eased, Spots = 1 };
        }

        /// <summary>Escolhe as luzes do quadro e as entrega aos shaders (FireLightManager chama, depois de todo desenho).</summary>
        public static void Flush(Camera cam, Vector3 focus, float dt)
        {
            using var _ = s_marker.Auto();
            s_dim = Mathf.MoveTowards(s_dim, s_dimAsked, dt * 0.6f);
            s_dimAsked = 1f;

            // A nota: força e alcance, menos com a distância do ponto que a câmera olha. A que não alcança
            // nada na tela não conta (com folga, para já estar acesa quando a câmera chegar).
            if (cam != null) GeometryUtility.CalculateFrustumPlanes(cam, s_planes);
            for (int i = 0; i < s_count; i++)
            {
                ref Ask a = ref s_asks[i];
                a.Score = 0f;
                if (cam != null)
                {
                    bool outside = false;
                    for (int p = 0; p < 6 && !outside; p++) outside = s_planes[p].GetDistanceToPoint(a.At) < -(a.Radius + 6f);
                    if (outside) continue;
                }
                float far = Vector3.Distance(a.At, focus);
                a.Score = Mathf.Max(a.Color.x, Mathf.Max(a.Color.y, a.Color.z)) * a.Radius / (1f + Mathf.Max(0f, far - 12f) / 18f);
            }
            // Quem já está aceso tem um pouco de vantagem: duas parecidas não se revezam.
            for (int h = 0; h < Slots; h++)
            {
                s_held[h].Wanted = false;
                if (s_held[h].Used && s_held[h].Weight > 0.3f && s_byId.TryGetValue(s_held[h].Id, out int i)) s_asks[i].Score *= 1.25f;
            }
            int cap = GameSettings.Picture == GameSettings.Quality.Low ? LowCap : Cap, chosen = 0;
            while (chosen < cap)
            {
                int best = -1, magic = 0;
                for (int k = 0; k < chosen; k++) if (s_asks[s_best[k]].Magic) magic++;
                for (int i = 0; i < s_count; i++)
                    if (s_asks[i].Score > 0f && (magic < MagicCap || !s_asks[i].Magic) && (best < 0 || s_asks[i].Score > s_asks[best].Score)) best = i;
                if (best < 0) break;
                s_best[chosen++] = best;
                Hold(ref s_asks[best], dt);
                s_asks[best].Score = -s_asks[best].Score; // escolhida
            }
            for (int h = 0; h < Slots; h++)
            {
                ref Held l = ref s_held[h];
                if (!l.Used) continue;
                l.Weight = Mathf.MoveTowards(l.Weight, l.Wanted ? 1f : 0f, dt / FadeSeconds);
                if (!l.Wanted && l.Weight <= 0f) { if (l.Place >= 0) s_places[l.Place] = -1; l = default; l.Place = -1; }
            }
            Shadows(focus, dt);
            Send();
            s_count = 0;
            s_byId.Clear();
        }

        /// <summary>A luz escolhida segue no lugar dela, ou ganha um livre.</summary>
        static void Hold(ref Ask a, float dt)
        {
            int free = -1, mine = -1;
            for (int h = 0; h < Slots && mine < 0; h++)
            {
                if (s_held[h].Used && s_held[h].Id == a.Id) mine = h;
                else if (!s_held[h].Used && free < 0) free = h;
            }
            if (mine < 0)
            {
                if (free < 0) return; // todos apagando: no quadro que vem
                mine = free;
                s_held[mine] = new Held { Used = true, Id = a.Id, At = a.At, Color = a.Color, Place = -1 };
            }
            ref Held l = ref s_held[mine];
            float ease = a.Eased ? 1f - Mathf.Exp(-6f * dt) : 1f;
            l.At = Vector3.Lerp(l.At, a.At, ease);
            l.Color = Vector3.Lerp(l.Color, a.Color, ease);
            l.Radius = a.Radius;
            l.Magic = a.Magic;
            l.Score = a.Score;
            l.Wanted = true;
        }

        /// <summary>As mais fortes ficam com os lugares de sombra (a magia antes); a sombra entra e sai aos poucos.</summary>
        static void Shadows(Vector3 focus, float dt)
        {
            int allowed = GameSettings.Shadows switch { 0 => 0, 1 => 1, 2 => 2, _ => Shadowed };
            for (int h = 0; h < Slots; h++)
            {
                ref Held l = ref s_held[h];
                if (!l.Used) continue;
                bool keep = l.Wanted && Near(l.At, focus) && Rank(h, focus) < allowed;
                if (keep && l.Place < 0)
                    for (int p = 0; p < allowed && l.Place < 0; p++)
                        if (s_places[p] < 0) { s_places[p] = h; l.Place = p; }
                if (l.Place < 0) continue;
                l.Shadow = Mathf.MoveTowards(l.Shadow, keep ? 1f : 0f, dt / FadeSeconds);
                if (!keep && l.Shadow <= 0f) { s_places[l.Place] = -1; l.Place = -1; }
            }
        }

        static bool Near(Vector3 at, Vector3 focus) =>
            Mathf.Abs(at.x - focus.x) < ShadowReach && Mathf.Abs(at.z - focus.z) < ShadowReach && Mathf.Abs(at.y - focus.y) < 16f;

        static int Rank(int h, Vector3 focus)
        {
            int above = 0;
            float mine = Claim(h);
            for (int k = 0; k < Slots; k++)
                if (k != h && s_held[k].Used && s_held[k].Wanted && Near(s_held[k].At, focus))
                {
                    float other = Claim(k);
                    if (other > mine || (other == mine && k < h)) above++;
                }
            return above;
        }

        static float Claim(int h) => s_held[h].Score * (s_held[h].Magic ? 8f : 1f) * (s_held[h].Place >= 0 ? 1.25f : 1f);

        static void Send()
        {
            int n = 0, shadows = 0, magic = 0;
            for (int h = 0; h < Slots; h++)
            {
                ref Held l = ref s_held[h];
                if (!l.Used || l.Weight <= 0f) continue;
                Vector3 c = l.Color * (Mathf.SmoothStep(0f, 1f, l.Weight) * GameSettings.Brightness);
                s_at[n] = new Vector4(l.At.x, l.At.y, l.At.z, 1f / (l.Radius * l.Radius));
                s_color[n] = new Vector4(c.x, c.y, c.z, l.Place >= 0 && FireShadowMap.Ready ? l.Place + 1 + Mathf.Min(0.99f, l.Shadow * 0.99f) : 0f);
                if (l.Place >= 0) shadows++;
                if (l.Magic) magic++;
                n++;
            }
            Lit = n;
            WithShadow = shadows;
            LitMagic = magic;
            Shader.SetGlobalVector(NightId, new Vector4(s_night, n, 0f, 0f));
            if (n == 0) return;
            Shader.SetGlobalVectorArray(LampAt, s_at);
            Shader.SetGlobalVectorArray(LampColor, s_color);
        }

        // ---------------------------------------------------------------- a sombra dos modelos

        /// <summary>Há luz com sombra neste quadro: VoxArt entrega os modelos perto dela.</summary>
        internal static bool WantsBoxes => WithShadow > 0;

        /// <summary>As cópias de um modelo: a caixa das que estão ao alcance de uma luz com sombra. Peça miúda não conta.</summary>
        internal static void Boxes(Bounds box, List<Matrix4x4> all)
        {
            if (!CastsInFire(box, out float big, out float slack)) return;
            using var _ = s_marker.Auto();
            for (int i = 0; i < all.Count; i++) AddBox(box, big, slack, all[i]);
        }

        internal static void Boxes(Bounds box, Unity.Collections.NativeArray<Unity.Mathematics.float4x4> all)
        {
            if (!CastsInFire(box, out float big, out float slack)) return;
            using var _ = s_marker.Auto();
            for (int i = 0; i < all.Length; i++) AddBox(box, big, slack, all[i]);
        }

        /// <summary>Peça miúda não faz sombra no fogo.</summary>
        static bool CastsInFire(Bounds box, out float big, out float slack)
        {
            Vector3 size = box.size;
            big = Mathf.Max(size.x, Mathf.Max(size.y, size.z));
            slack = (big + box.center.magnitude) * 1.6f; // o Rubro é desenhado a 1,55
            return big >= 0.55f;
        }

        static void AddBox(Bounds box, float big, float slack, in Matrix4x4 m)
        {
            // Uma conta barata antes: longe de todas as luzes com sombra (o caso de quase todas), nem começa.
            bool near = false;
            for (int p = 0; p < Shadowed && !near; p++)
            {
                if (s_places[p] < 0) continue;
                ref Held l = ref s_held[s_places[p]];
                float x = m.m03 - l.At.x, y = m.m13 - l.At.y, z = m.m23 - l.At.z, reach = l.Radius + slack;
                near = x * x + y * y + z * z < reach * reach;
            }
            if (!near) return;
            Vector3 centre = m.MultiplyPoint3x4(box.center), size = box.size;
            for (int p = 0; p < Shadowed; p++)
            {
                if (s_places[p] < 0) continue;
                ref Held l = ref s_held[s_places[p]];
                float far = (centre - l.At).sqrMagnitude;
                if (far > (l.Radius + big) * (l.Radius + big)) continue;
                int first = p * BoxesPerLight, count = s_boxCount[p];
                if (count == BoxesPerLight && s_boxFar[first + count - 1] <= far) continue;
                // Do mundo para a caixa unitária.
                Matrix4x4 inv = (m * Matrix4x4.TRS(box.center, Quaternion.identity, Vector3.Max(size, new Vector3(0.02f, 0.02f, 0.02f)))).inverse;
                // A chama dentro do modelo, ou logo em cima dele (o lampião, a forja, as pedras da fogueira): é o
                // dono dela e não lhe faz sombra; o ponto da luz fica um bloco acima da lenha.
                Vector3 inside = inv.MultiplyPoint3x4(l.At);
                float over = l.At.y - centre.y - size.y * 0.5f;
                if (Mathf.Abs(inside.x) < 0.62f && Mathf.Abs(inside.z) < 0.62f && inside.y > -0.62f && over < 1.6f) continue;
                int at = first + Mathf.Min(count, BoxesPerLight - 1);
                while (at > first && s_boxFar[at - 1] > far)
                {
                    s_boxFar[at] = s_boxFar[at - 1];
                    for (int r = 0; r < 3; r++) s_boxes[at * 3 + r] = s_boxes[(at - 1) * 3 + r];
                    at--;
                }
                s_boxFar[at] = far;
                for (int r = 0; r < 3; r++) s_boxes[at * 3 + r] = inv.GetRow(r);
                s_boxCount[p] = Mathf.Min(count + 1, BoxesPerLight);
            }
        }

        internal static void SendBoxes()
        {
            for (int p = 0; p < Shadowed; p++)
            {
                s_lampBoxes[p] = new Vector4(p * BoxesPerLight, s_boxCount[p], 0f, 0f);
                s_boxCount[p] = 0;
            }
            Shader.SetGlobalVectorArray(LampBoxes, s_lampBoxes);
            Shader.SetGlobalVectorArray(BoxRows, s_boxes);
        }

        /// <summary>Tudo apagado (outro mundo, fim do jogo): nada fica nos shaders.</summary>
        public static void Reset()
        {
            for (int h = 0; h < Slots; h++) { s_held[h] = default; s_held[h].Place = -1; }
            for (int p = 0; p < Shadowed; p++) { s_places[p] = -1; s_boxCount[p] = 0; }
            s_count = 0;
            s_byId.Clear();
            s_night = 0f;
            s_dim = s_dimAsked = 1f;
            Lit = WithShadow = LitMagic = 0;
            Shader.SetGlobalVector(NightId, Vector4.zero);
            Shader.SetGlobalVectorArray(LampAt, s_at);
            Shader.SetGlobalVectorArray(LampColor, s_color);
            Shader.SetGlobalVectorArray(LampBoxes, s_lampBoxes);
            Shader.SetGlobalVectorArray(BoxRows, s_boxes);
        }
    }

    /// <summary>
    /// Os blocos em volta da câmera, um bit cada, para a sombra do fogo (HearthSolidAt): 8 × 4 × 8 pedaços de
    /// 16³, cada um numa linha da textura. Só o que mudou (ou entrou na volta) é lido de novo.
    /// </summary>
    static class FireShadowMap
    {
        const int Across = 8, Up = 4, Places = Across * Across * Up, Words = 128;
        /// <summary>Pedaços conferidos e, no máximo, relidos por quadro.</summary>
        const int LookPerFrame = 64, ReadPerFrame = 24;

        static Texture2D s_map;
        static NativeArray<uint> s_bits;
        static readonly int3[] s_where = new int3[Places];
        static readonly uint[] s_version = new uint[Places];
        static readonly bool[] s_known = new bool[Places];
        static int s_next;
        static readonly int MapId = Shader.PropertyToID("_HearthSolid");

        public static bool Ready { get; private set; }

        [BurstCompile]
        struct ReadJob : IJob
        {
            [ReadOnly] public NativeArray<VoxelCell> Cells;
            public BlobAssetReference<BlockDefinitionsBlob> Blocks;
            [NativeDisableContainerSafetyRestriction] public NativeSlice<uint> Bits;

            public void Execute()
            {
                ref BlockDefinitionsBlob blocks = ref Blocks.Value;
                for (int w = 0; w < Words; w++)
                {
                    uint word = 0;
                    for (int b = 0; b < 32; b++)
                    {
                        ushort block = Cells[w * 32 + b].Block;
                        if (block != BlockIds.Air && (block >= blocks.Blocks.Length || blocks.Blocks[block].IsSolid || blocks.Blocks[block].IsOpaque)) word |= 1u << b;
                    }
                    Bits[w] = word;
                }
            }
        }

        public static void Create()
        {
            if (s_map != null) return;
            s_map = new Texture2D(Words, Places, UnityEngine.Experimental.Rendering.GraphicsFormat.R8G8B8A8_UNorm, UnityEngine.Experimental.Rendering.TextureCreationFlags.None)
            {
                name = "Fire shadow blocks", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave,
            };
            s_bits = new NativeArray<uint>(Words * Places, Allocator.Persistent);
            s_map.SetPixelData(s_bits, 0);
            s_map.Apply(false, false);
            Shader.SetGlobalTexture(MapId, s_map);
            System.Array.Clear(s_known, 0, Places);
            Ready = false;
        }

        public static void Dispose()
        {
            Ready = false;
            if (s_bits.IsCreated) s_bits.Dispose();
            if (s_map != null) Object.Destroy(s_map);
            s_map = null;
        }

        public static void Update(EntityManager em, EntityQuery configQuery, EntityQuery stateQuery, EntityQuery blocksQuery, Vector3 focus)
        {
            if (s_map == null || configQuery.IsEmpty || stateQuery.IsEmpty || blocksQuery.IsEmpty) return;
            VoxelWorldConfig config = configQuery.GetSingleton<VoxelWorldConfig>();
            if (!config.SubchunkSize.Equals(new int3(16))) return;
            NativeHashMap<int3, Entity> loaded = stateQuery.GetSingleton<VoxelWorldState>().LoadedSubchunks;
            BlobAssetReference<BlockDefinitionsBlob> blocks = blocksQuery.GetSingleton<BlockRegistry>().Value;
            int3 corner = (int3)math.round((float3)focus / 16f) - new int3(Across / 2, Up / 2, Across / 2);
            int read = 0;
            bool all = !Ready;
            for (int k = 0; k < (all ? Places : LookPerFrame) && (all || read < ReadPerFrame); k++)
            {
                int place = s_next;
                s_next = (s_next + 1) % Places;
                // O pedaço da volta que cai neste lugar (o resto da divisão por 8, 4 e 8).
                var rest = new int3(place & 7, place >> 6, (place >> 3) & 7);
                int3 sub = corner + ((rest - corner) & new int3(Across - 1, Up - 1, Across - 1));
                bool has = loaded.TryGetValue(sub, out Entity e) && em.HasBuffer<VoxelCell>(e);
                uint version = has && em.HasComponent<SubchunkVersion>(e) ? em.GetComponentData<SubchunkVersion>(e).EditVersion + 1u : 0u;
                if (s_known[place] && s_where[place].Equals(sub) && s_version[place] == version) continue;
                NativeSlice<uint> bits = new NativeSlice<uint>(s_bits, place * Words, Words);
                if (has) new ReadJob { Cells = em.GetBuffer<VoxelCell>(e, true).AsNativeArray(), Blocks = blocks, Bits = bits }.Run();
                else for (int w = 0; w < Words; w++) bits[w] = 0u;
                s_known[place] = true;
                s_where[place] = sub;
                s_version[place] = version;
                read++;
            }
            if (read > 0)
            {
                s_map.SetPixelData(s_bits, 0);
                s_map.Apply(false, false);
            }
            Ready = true;
        }
    }

    /// <summary>Fecha o quadro das luzes do fogo: depois de tudo que as acende (sistemas e Ambience), antes do desenho.</summary>
    [DefaultExecutionOrder(200)]
    public class FireLightManager : MonoBehaviour
    {
        public Camera Camera;
        CameraRig _rig;
        EntityQuery _config, _state, _blocks;
        World _of;

        void OnEnable()
        {
            FireLights.Reset();
            FireLights.Active = true;
            FireShadowMap.Create();
        }

        void OnDisable()
        {
            FireLights.Active = false;
            FireLights.Reset();
            FireShadowMap.Dispose();
        }

        void LateUpdate()
        {
            if (_rig == null && Camera != null) _rig = Camera.GetComponent<CameraRig>();
            Vector3 focus = _rig != null ? _rig.Focus : Camera != null ? Camera.transform.position : Vector3.zero;
            World world = World.DefaultGameObjectInjectionWorld;
            if (world != null && world.IsCreated && FireLights.WantsBoxes)
            {
                if (_of != world)
                {
                    _of = world;
                    _config = world.EntityManager.CreateEntityQuery(typeof(VoxelWorldConfig));
                    _state = world.EntityManager.CreateEntityQuery(typeof(VoxelWorldState));
                    _blocks = world.EntityManager.CreateEntityQuery(typeof(BlockRegistry));
                }
                FireShadowMap.Update(world.EntityManager, _config, _state, _blocks, focus);
            }
            FireLights.Flush(Camera, focus, Mathf.Min(Time.unscaledDeltaTime, 0.1f));
        }
    }
}
