using Unity.Collections;
using Unity.Mathematics;

namespace Hearth.Voxels
{
    /// <summary>
    /// O pântano do mundo (H4-4): o lugar, o coração e as três raízes, as duas beiras onde a bruxa
    /// pode morar, e o estado da mancha que o gerador lê (raio, marcos que a seguram, terra curada
    /// pelo Druida, coração morto). Os números da mancha mudam com o jogo (SwampSystem os copia para
    /// o mapa); o resto vem da semente. Exists falso num mundo sem pântano.
    /// </summary>
    public struct SwampSite
    {
        public bool Exists;
        /// <summary>O contorno: quem pergunta se um ponto está dentro pergunta a ele.</summary>
        public PlaceShape Shape;
        public float2 Centre { get => Shape.Centre; set => Shape.Centre = value; }
        public float Radius { get => Shape.Radius; set => Shape.Radius = value; }
        /// <summary>O canto do tronco do coração (3 × 3) e o chão debaixo dele.</summary>
        public int2 Heart;
        public int HeartBase;
        /// <summary>As três raízes afloradas (canto 2 × 2) e o chão de cada uma.</summary>
        public FixedList64Bytes<int2> Roots;
        public FixedList32Bytes<int> RootBase;
        /// <summary>As duas beiras da palafita (o meio dela) e o chão de cada uma; WitchAt diz qual está de pé.</summary>
        public int2 HutA, HutB;
        public int HutABase, HutBBase;

        // ---------------------------------------------------- o que muda com o jogo
        /// <summary>O raio da mancha agora (em volta do meio do coração).</summary>
        public float Blight;
        public bool HeartDead;
        /// <summary>0: a palafita na beira A; 1: na beira B.</summary>
        public byte WitchAt;
        /// <summary>Marcos de contenção de pé: (x, z, raio da mancha quando foi fincado).</summary>
        public FixedList512Bytes<float3> Holds;
        /// <summary>Terra curada pelo Druida, ainda sã: (x, z, raio).</summary>
        public FixedList128Bytes<float3> Heals;
        /// <summary>H4-7: até onde o surto chegou: as árvores ali perderam as folhas para sempre (madeira morta).</summary>
        public float Withered;
        /// <summary>H4-7: a semente da corrupção (num lugar do anel do meio): o raio da mancha dela, o
        /// chão e se o coraçãozinho já está de pé (nos sinais, só a grama escurece).</summary>
        public float2 SeedAt;
        public float SeedBlight;
        public int SeedBase;
        public bool SeedCore;
        /// <summary>H4-7: o coração nasceu da semente, fora do pântano (Heart, raízes e chãos vêm do jogo, não da semente).</summary>
        public bool HeartMoved;

        public float2 HeartCentre => (float2)Heart + SwampRules.HeartTrunk * 0.5f;
        public int2 Hut => WitchAt == 0 ? HutA : HutB;
        public int HutBase => WitchAt == 0 ? HutABase : HutBBase;
        public bool Contains(float2 p) => Exists && Shape.Contains(p);
    }

    /// <summary>Os números do pântano gerado (H4-4, Parte A) e da mancha que o gerador desenha.</summary>
    public static partial class SwampRules
    {
        /// <summary>Umidade e altura do bioma: acima de 0,72, até 4 blocos acima do mar.</summary>
        public const float Humidity = 0.72f;
        public const int MaxAboveSea = 4;
        /// <summary>A borda do pântano oscila tanto para dentro e para fora.</summary>
        public const float EdgeWobble = 8f;
        /// <summary>Poças de água parada (1 de fundo) cobrem cerca de um terço da lama; ilhotas de terra firme.</summary>
        public const float PoolAbove = 0.18f, IsletAbove = 0.55f, PoolScale = 0.09f, IsletScale = 0.045f;
        public const int PeatMin = 1, PeatMax = 3;
        // A mancha.
        public const float BlightStart = 40f;
        /// <summary>A mancha não passa de tanto além da borda do pântano sozinha.</summary>
        public const float BlightBeyond = 30f;
        /// <summary>Um marco de contenção segura a mancha a tanto dele.</summary>
        public const float HoldReach = 12f;
        // O coração e as raízes.
        public const int HeartTrunk = 3, HeartHeight = 12;
        public const float RootDistance = 25f, RootJitter = 3f, RootAngleJitter = 0.26f;
        public const int RootSide = 2, RootHeight = 3;
        // A palafita da bruxa.
        public const float HutShare = 0.85f;
        public const int HutHalf = 2, HutFloor = 3;
        // Os salgueiros-do-brejo (baixos e largos) e as plantas.
        public const int WillowGrid = 9;
        public const float WillowChance = 0.4f;
        public const int WillowTrunkMin = 3, WillowTrunkMax = 4, WillowCrownMin = 3, WillowCrownMax = 4;
        /// <summary>Junco e flor-do-brejo na beira d'água; fungo e erva-de-bruxa só na mancha.</summary>
        public const float ReedChance = 0.3f, FlowerChance = 0.06f, FungusChance = 0.035f, WitchWeedChance = 0.12f;
        // Andar.
        /// <summary>Passo na lama e na água de 1 bloco (sobre lama), e na teia.</summary>
        public const float MudWalk = 0.6f, WaterWalk = 0.5f, WebWalk = 0.3f;
    }

    /// <summary>O que uma coluna é no pântano (TerrainColumn.Swamp).</summary>
    public static class SwampGround
    {
        public const byte None = 0, Mud = 1, Pool = 2, Islet = 3;
    }

    /// <summary>Testes: um pântano num mundo de teste (sem planta), com centro (x, z) e raio. Só lido
    /// por SwampGen.Build, fora de Burst. Null: nenhum.</summary>
    public static class SwampTest
    {
        public static float3? Swamp;
    }

    /// <summary>
    /// O pântano gerado (H4-4): a lama com poças e ilhotas, a turfa embaixo, o salgueiro-do-brejo, o
    /// junco e a flor-do-brejo na beira d'água, o coração (árvore morta de 12 com o núcleo escuro), as
    /// três raízes, a palafita da bruxa e, dentro da mancha, a lama corrompida, a relva morta, o fungo
    /// tóxico e a erva-de-bruxa. Lido dentro de jobs Burst: nada gerenciado nas perguntas.
    /// </summary>
    public static class Swamp
    {
        static uint Hash(int2 c, float2 seedOffset, uint salt) =>
            math.hash(new int4(c, (int)(seedOffset.x * 977f) ^ (int)salt, (int)(seedOffset.y * 613f)));

        static float Unit(uint h) => (h & 0xFFFFFF) / (float)0x1000000;

        public static bool Any(in WorldMap map) => map.Swamp.Exists;

        /// <summary>Dentro do pântano (a borda oscila).</summary>
        public static bool InSwamp(in SwampSite s, float2 p, float2 seedOffset)
        {
            if (!s.Exists) return false;
            float d = s.Shape.Far(p);
            if (d > s.Radius + SwampRules.EdgeWobble) return false;
            float wobble = noise.snoise(p * 0.025f + seedOffset * 1.3f + 57.1f) * SwampRules.EdgeWobble;
            return d <= s.Radius + wobble;
        }

        static float PoolNoise(float2 p, float2 seedOffset) => noise.snoise(p * SwampRules.PoolScale + seedOffset * 2.7f + 13.9f)
            + 0.5f * noise.snoise(p * SwampRules.PoolScale * 2.3f + seedOffset * 1.1f - 7.3f);

        /// <summary>Uma poça nesta coluna (cerca de um terço das colunas de lama).</summary>
        public static bool PoolAt(float2 p, float2 seedOffset) => PoolNoise(p, seedOffset) > SwampRules.PoolAbove;

        static bool IsletAt(float2 p, float2 seedOffset) => noise.snoise(p * SwampRules.IsletScale + seedOffset * 3.9f + 101.3f) > SwampRules.IsletAbove;

        /// <summary>A mancha cobre este ponto: dentro do raio, fora da terra que o Druida curou, e não
        /// além do raio que cada marco de contenção a deixou ter a menos de 12 dele.</summary>
        public static bool Blighted(in SwampSite s, float2 p)
        {
            if (!s.Exists) return false;
            // H4-7: a mancha da semente da corrupção, à parte da do pântano.
            if (s.SeedBlight > 0f && math.distancesq(p, s.SeedAt) <= s.SeedBlight * s.SeedBlight) return true;
            if (s.Blight <= 0f) return false;
            float d = math.distance(p, s.HeartCentre);
            if (d > s.Blight) return false;
            for (int i = 0; i < s.Heals.Length; i++)
                if (math.distancesq(p, s.Heals[i].xy) <= s.Heals[i].z * s.Heals[i].z) return false;
            for (int i = 0; i < s.Holds.Length; i++)
            {
                float3 h = s.Holds[i];
                if (d > h.z && math.distancesq(p, h.xy) < SwampRules.HoldReach * SwampRules.HoldReach) return false;
            }
            return true;
        }

        /// <summary>H4-7: onde o surto passou, a árvore ficou sem folhas para sempre (madeira morta).</summary>
        public static bool Bare(in SwampSite s, float2 p) =>
            s.Exists && s.Withered > 0f && math.distancesq(p, s.HeartCentre) <= s.Withered * s.Withered;

        /// <summary>H4-7: a semente da corrupção de pé (o coraçãozinho sem raízes).</summary>
        public static bool SeedStands(in SwampSite s) => s.Exists && s.SeedCore && s.SeedBlight > 0f;

        /// <summary>H4-7: a coluna da semente (onde se corta).</summary>
        public static int3 SeedCell(in SwampSite s) => new int3((int)math.floor(s.SeedAt.x), s.SeedBase + 1, (int)math.floor(s.SeedAt.y));

        /// <summary>
        /// O pântano numa coluna (o gerador chama depois da forma e do clima): lama, poça (a coluna desce
        /// 1 e a água sobe até onde era o chão) ou ilhota; a espessura da turfa. Só em terra baixa e úmida
        /// dentro do pântano (no de teste, em todo o disco).
        /// </summary>
        public static byte Ground(in SwampSite s, float2 p, float2 seedOffset, float humidity, bool test, ref int surface, ref int waterTop, out byte peat)
        {
            peat = 0;
            if (!s.Exists || waterTop > surface || !InSwamp(s, p, seedOffset)) return SwampGround.None;
            if (!test && (surface > WorldMap.SeaLevel + SwampRules.MaxAboveSea || humidity <= SwampRules.Humidity)) return SwampGround.None;
            return Marsh(s, p, seedOffset, ref surface, ref waterTop, out peat);
        }

        /// <summary>A lama, a poça ou a ilhota de uma coluna que é do pântano.</summary>
        public static byte Marsh(in SwampSite s, float2 p, float2 seedOffset, ref int surface, ref int waterTop, out byte peat)
        {
            peat = (byte)(SwampRules.PeatMin + (int)(Hash((int2)math.floor(p), seedOffset, 0x9EA7) % (uint)(SwampRules.PeatMax - SwampRules.PeatMin + 1)));
            if (IsletAt(p, seedOffset)) return SwampGround.Islet;
            if (PoolAt(p, seedOffset) && !Structure(s, (int2)math.floor(p)))
            {
                waterTop = surface;
                surface -= 1;
                return SwampGround.Pool;
            }
            return SwampGround.Mud;
        }

        /// <summary>O bloco do chão do pântano (ou da mancha) no topo da coluna; 0 se o de sempre vale.</summary>
        public static ushort Top(in TerrainColumn c)
        {
            if (c.Swamp == SwampGround.Pool || c.Swamp == SwampGround.Mud) return c.Blight ? BlockIds.CorruptMud : BlockIds.Mud;
            if (c.Swamp == SwampGround.Islet) return c.Blight ? BlockIds.DeadGrass : c.Patch ? BlockIds.GrassDark : BlockIds.Grass;
            return 0;
        }

        /// <summary>A grama que a mancha mata (fora do pântano): relva morta.</summary>
        public static ushort Wither(ushort top) =>
            top == BlockIds.Grass || top == BlockIds.GrassDark || top == BlockIds.ColdGrass || top == BlockIds.Moss ? BlockIds.DeadGrass : top;

        // ------------------------------------------------------------------ estruturas

        static bool In(int2 p, int2 lo, int side) => math.all(p >= lo) && math.all(p < lo + side);

        /// <summary>Colunas do coração, das raízes e das palafitas (sem poça, sem planta, sem salgueiro).</summary>
        public static bool Structure(in SwampSite s, int2 col)
        {
            if (!s.Exists) return false;
            if (math.all(col >= s.Heart - 2) && math.all(col < s.Heart + SwampRules.HeartTrunk + 2)) return true;
            for (int i = 0; i < s.Roots.Length; i++)
                if (math.all(col >= s.Roots[i] - 1) && math.all(col < s.Roots[i] + SwampRules.RootSide + 1)) return true;
            int r = SwampRules.HutHalf + 2;
            return math.all(math.abs(col - s.HutA) <= r) || math.all(math.abs(col - s.HutB) <= r);
        }

        /// <summary>O núcleo do coração: dois blocos na face -z do tronco (onde se corta).</summary>
        public static int3 Core(in SwampSite s) => new int3(s.Heart.x + 1, s.HeartBase + 3, s.Heart.y);

        /// <summary>O pé da raiz i (onde se corta).</summary>
        public static int3 RootFoot(in SwampSite s, int i) => new int3(s.Roots[i].x, s.RootBase[i] + 1, s.Roots[i].y);

        /// <summary>O pé da escada da palafita de pé (onde se fala com a bruxa).</summary>
        public static int3 HutDoor(in SwampSite s)
        {
            int2 hut = s.Hut;
            return new int3(hut.x, s.HutBase + 1, hut.y - SwampRules.HutHalf - 1);
        }

        /// <summary>O bloco do coração, de uma raiz ou da palafita num voxel acima do chão (Air: nenhum).</summary>
        public static ushort StructureBlock(in SwampSite s, int3 v)
        {
            int2 p = v.xz;
            // H4-7: a semente da corrupção, um coraçãozinho de 4 com o núcleo embaixo (sem raízes).
            if (SeedStands(s))
            {
                int3 seed = SeedCell(s);
                if (p.Equals(seed.xz) && v.y >= seed.y && v.y < seed.y + Hearth.Village.WorldEventRules.SeedHeight)
                    return v.y == seed.y ? BlockIds.HeartCore : BlockIds.HeartWood;
            }
            // O coração: tronco morto 3 × 3 de 12, dois galhos secos e o núcleo escuro na face.
            if (In(p, s.Heart, SwampRules.HeartTrunk) && v.y > s.HeartBase && v.y <= s.HeartBase + SwampRules.HeartHeight)
            {
                int3 core = Core(s);
                if (p.Equals(core.xz) && (v.y == core.y || v.y == core.y + 1)) return BlockIds.HeartCore;
                return BlockIds.HeartWood;
            }
            int top = s.HeartBase + SwampRules.HeartHeight;
            if (v.y == top - 3 && p.y == s.Heart.y + 1 && p.x > s.Heart.x + 2 && p.x <= s.Heart.x + 5) return BlockIds.HeartWood;
            if (v.y == top - 1 && p.x == s.Heart.x + 1 && p.y < s.Heart.y && p.y >= s.Heart.y - 3) return BlockIds.HeartWood;
            // As raízes: tocos grossos 2 × 2 de 3.
            for (int i = 0; i < s.Roots.Length; i++)
                if (In(p, s.Roots[i], SwampRules.RootSide) && v.y > s.RootBase[i] && v.y <= s.RootBase[i] + SwampRules.RootHeight)
                    return BlockIds.RootWood;
            // A palafita de pé: quatro esteios, assoalho a 3, paredes, porta ao sul, telhado de palha e a escada.
            int2 hut = s.Hut;
            int b = s.HutBase, h = SwampRules.HutHalf;
            int2 d = p - hut;
            if (math.all(math.abs(d) <= h))
            {
                int y = v.y - b;
                bool edge = math.abs(d.x) == h || math.abs(d.y) == h;
                bool corner = math.abs(d.x) == h && math.abs(d.y) == h;
                if (y >= 1 && y < SwampRules.HutFloor) return corner ? BlockIds.DarkWood : BlockIds.Air;
                if (y == SwampRules.HutFloor) return BlockIds.Planks;
                if (y == SwampRules.HutFloor + 1 || y == SwampRules.HutFloor + 2)
                    return edge && !(d.y == -h && d.x == 0) ? BlockIds.Planks : BlockIds.Air;
                if (y == SwampRules.HutFloor + 3) return BlockIds.Thatch;
                if (y == SwampRules.HutFloor + 4 && math.all(math.abs(d) <= h - 1)) return BlockIds.Thatch;
                return BlockIds.Air;
            }
            if (d.x == 0 && d.y == -h - 1 && v.y > b && v.y <= b + SwampRules.HutFloor) return BlockIds.Ladder;
            return BlockIds.Air;
        }

        // ------------------------------------------------------------------ salgueiros

        /// <summary>O salgueiro de uma célula da grade: (x, z) do tronco, altura do tronco (y) e raio da copa (w).</summary>
        public static bool WillowOfCell(in SwampSite s, int2 cell, float2 seedOffset, out int2 trunk, out int height, out int crown)
        {
            uint h = Hash(cell, seedOffset, 0x5A16);
            trunk = cell * SwampRules.WillowGrid + new int2(2 + (int)(h % 5u), 2 + (int)((h >> 8) % 5u));
            height = SwampRules.WillowTrunkMin + (int)((h >> 16) % (uint)(SwampRules.WillowTrunkMax - SwampRules.WillowTrunkMin + 1));
            crown = SwampRules.WillowCrownMin + (int)((h >> 20) % (uint)(SwampRules.WillowCrownMax - SwampRules.WillowCrownMin + 1));
            if (Unit(math.hash(new uint2(h, 7u))) >= SwampRules.WillowChance) return false;
            float2 p = trunk;
            if (!InSwamp(s, p, seedOffset) || PoolAt(p, seedOffset)) return false;
            for (int dz = -crown; dz <= crown; dz += crown)
            for (int dx = -crown; dx <= crown; dx += crown)
                if (Structure(s, trunk + new int2(dx, dz))) return false;
            return true;
        }

        /// <summary>Os salgueiros que encostam na caixa de colunas lo..hi: (x, chão, z, altura | copa &lt;&lt; 8).</summary>
        public static void CollectWillows(in SwampSite s, in TerrainContext ctx, int2 lo, int2 hi, NativeList<int4> into)
        {
            into.Clear();
            if (!s.Exists) return;
            int reach = SwampRules.WillowCrownMax + 1;
            float far = s.Shape.Reach + SwampRules.EdgeWobble + reach;
            float2 mid = (float2)(lo + hi) * 0.5f;
            if (math.distance(mid, s.Centre) > far + math.length((float2)(hi - lo)) * 0.5f) return;
            int2 c0 = (int2)math.floor((float2)(lo - reach) / SwampRules.WillowGrid), c1 = (int2)math.floor((float2)(hi + reach) / SwampRules.WillowGrid);
            for (int cz = c0.y; cz <= c1.y; cz++)
            for (int cx = c0.x; cx <= c1.x; cx++)
            {
                if (!WillowOfCell(s, new int2(cx, cz), ctx.SeedOffset, out int2 trunk, out int height, out int crown)) continue;
                if (math.any(trunk + crown < lo) || math.any(trunk - crown > hi)) continue;
                TerrainColumn col = TerrainGenerator.Column(trunk.x, trunk.y, ctx);
                if (col.Swamp == SwampGround.None || col.Swamp == SwampGround.Pool) continue;
                into.Add(new int4(trunk.x, col.Surface, trunk.y, height | (crown << 8)));
            }
        }

        /// <summary>O bloco de um salgueiro num voxel (Air: nenhum). Na mancha a copa cai: fica o tronco nu.</summary>
        public static ushort WillowBlock(int4 w, int3 v, bool blighted)
        {
            int height = w.w & 0xFF, crown = w.w >> 8;
            int2 d = v.xz - w.xz;
            int y = v.y - w.y;
            if (d.x == 0 && d.y == 0 && y >= 1 && y <= height) return BlockIds.WillowWood;
            if (blighted) return BlockIds.Air;
            float r = math.length((float2)d);
            // A copa larga em cima, uma camada menor por cima, e a beira que pende.
            if (y == height + 1 && r <= crown + 0.3f) return BlockIds.WillowLeaves;
            if (y == height + 2 && r <= crown - 1.2f) return BlockIds.WillowLeaves;
            if (y == height && r >= crown - 0.7f && r <= crown + 0.3f && ((d.x + d.y) & 1) == 0) return BlockIds.WillowLeaves;
            return BlockIds.Air;
        }

        /// <summary>A planta gerada no chão de uma coluna do pântano (um acima do chão): junco e flor-do-brejo
        /// na beira d'água; na mancha, com o coração vivo, fungo tóxico e erva-de-bruxa (e nada são).</summary>
        public static ushort PlantAt(in SwampSite s, in TerrainColumn c, int2 col, float2 seedOffset)
        {
            // H4-7: o coração nascido da semente, fora do pântano, tem os ingredientes na mancha dele também
            // (o fungo no seco, a erva-de-bruxa na beira do rio).
            if (c.Swamp == SwampGround.None && s.HeartMoved && !s.HeartDead && c.Blight && !c.HasWater && !Structure(s, col))
            {
                float r = Unit(Hash(col, seedOffset, 0xF10A));
                if (c.Riparian > 120 && r < SwampRules.WitchWeedChance) return BlockIds.WitchWeed;
                return r < SwampRules.FungusChance ? BlockIds.ToxicFungus : BlockIds.Air;
            }
            if (c.Swamp == SwampGround.None || c.Swamp == SwampGround.Pool || c.HasWater || Structure(s, col)) return BlockIds.Air;
            bool shore = PoolAt(col + new int2(1, 0), seedOffset) || PoolAt(col - new int2(1, 0), seedOffset)
                         || PoolAt(col + new int2(0, 1), seedOffset) || PoolAt(col - new int2(0, 1), seedOffset);
            float roll = Unit(Hash(col, seedOffset, 0xF10A));
            if (c.Blight)
            {
                if (s.HeartDead) return BlockIds.Air;
                if (shore && roll < SwampRules.WitchWeedChance) return BlockIds.WitchWeed;
                if (!shore && roll < SwampRules.FungusChance) return BlockIds.ToxicFungus;
                return BlockIds.Air;
            }
            if (!shore) return BlockIds.Air;
            if (roll < SwampRules.ReedChance) return BlockIds.Reed;
            if (roll < SwampRules.ReedChance + SwampRules.FlowerChance) return BlockIds.SwampFlower;
            return BlockIds.Air;
        }

        /// <summary>Os blocos que a mancha muda (o que a ressincronização das áreas carregadas olha).</summary>
        public static bool Changes(ushort block) =>
            block == BlockIds.Mud || block == BlockIds.CorruptMud || block == BlockIds.Grass || block == BlockIds.GrassDark
            || block == BlockIds.ColdGrass || block == BlockIds.Moss || block == BlockIds.DeadGrass
            || block == BlockIds.WillowLeaves || block == BlockIds.OakLeaves || block == BlockIds.PineLeaves
            || block == BlockIds.ToxicFungus || block == BlockIds.WitchWeed || block == BlockIds.Reed || block == BlockIds.SwampFlower
            || block == BlockIds.Planks || block == BlockIds.Thatch || block == BlockIds.DarkWood || block == BlockIds.Ladder
            || block == BlockIds.HeartWood || block == BlockIds.HeartCore || block == BlockIds.RootWood // H4-7: a semente e o coração que se muda
            || block == BlockIds.Air;
    }

    /// <summary>Acha o pântano da planta (ou o do gancho de teste) e põe o coração, as raízes e as palafitas.</summary>
    public static class SwampGen
    {
        static uint Hash(float2 seedOffset, int i, uint salt) =>
            math.hash(new int4((int)(seedOffset.x * 977f), (int)(seedOffset.y * 613f), i, (int)salt));

        static float Unit(uint h) => (h & 0xFFFFFF) / (float)0x1000000;

        public static void Build(ref WorldMap map, float2 seedOffset)
        {
            map.Swamp = default;
            var s = new SwampSite();
            if (WorldPlan.TryFind(map.Plan, PlaceKind.Swamp, out PlanPlace place)) s.Shape = place.Shape;
            else if (!map.HasPlan && SwampTest.Swamp.HasValue) s.Shape = new PlaceShape(SwampTest.Swamp.Value.xy, SwampTest.Swamp.Value.z);
            else return;
            if (!TerrainStyles.UsesNaturalLevels(map.Style)) return;
            s.Exists = true;
            s.Blight = SwampRules.BlightStart;
            // Sem coração e raízes ainda: a forma do chão (poças) não as conhece; Structure pede o lugar.
            s.Heart = new int2(int.MinValue / 4);
            s.HutA = s.HutB = new int2(int.MinValue / 4);
            map.Swamp = s;
            var ctx = new TerrainContext { SeedOffset = seedOffset, Map = map };

            // O coração: no meio, ou no chão seco mais perto dele.
            s.Heart = Dry(ctx, s.Centre, 0x4EA7, out s.HeartBase) - 1;
            float2 heart = (float2)s.Heart + SwampRules.HeartTrunk * 0.5f;
            // As três raízes, a cerca de 25 blocos, em direções diferentes.
            float turn = Unit(Hash(seedOffset, 0, 0x2007)) * 6.2831853f;
            for (int i = 0; i < 3; i++)
            {
                float a = turn + i * 2.0943951f + (Unit(Hash(seedOffset, i + 1, 0x2007)) - 0.5f) * 2f * SwampRules.RootAngleJitter;
                float d = SwampRules.RootDistance + (Unit(Hash(seedOffset, i + 1, 0x2D15)) - 0.5f) * 2f * SwampRules.RootJitter;
                int2 c = Dry(ctx, heart + new float2(math.cos(a), math.sin(a)) * d, 0x2007u + (uint)i, out int b);
                s.Roots.Add(c);
                s.RootBase.Add(b);
            }
            // As duas beiras da palafita, uma oposta à outra, sempre fora da mancha de partida.
            float hutTurn = Unit(Hash(seedOffset, 9, 0x4877)) * 6.2831853f;
            float2 dir = new float2(math.cos(hutTurn), math.sin(hutTurn));
            float far = math.max(s.Radius * SwampRules.HutShare, SwampRules.BlightStart + 25f);
            if (s.Shape.IsDisc)
            {
                s.HutA = Dry(ctx, heart + dir * far, 0x4877, out s.HutABase);
                s.HutB = Dry(ctx, heart - dir * far, 0x4878, out s.HutBBase);
            }
            else
            {
                // Num pântano de contorno irregular, as duas beiras mais compridas dele, uma longe da outra.
                s.HutA = Edge(s, ctx, heart, hutTurn, 0f, new int2(int.MinValue / 4), out s.HutABase);
                s.HutB = Edge(s, ctx, heart, hutTurn + math.PI, SwampRules.BlightStart, s.HutA, out s.HutBBase);
            }
            map.Swamp = s;
        }

        /// <summary>Um lugar seco na beira do pântano, fora da mancha de partida e a tanto da outra palafita: a direção mais
        /// perto da sorteada que serve.</summary>
        static int2 Edge(in SwampSite s, in TerrainContext ctx, float2 heart, float turn, float apart, int2 other, out int ground)
        {
            int2 best = default;
            ground = 0;
            for (int k = 0; k < 48; k++)
            {
                float a = turn + (k % 2 == 0 ? -1f : 1f) * ((k + 1) / 2) * math.PI / 24f;
                float2 way = new float2(math.cos(a), math.sin(a));
                float2 at = s.Shape.Toward(way, SwampRules.HutShare);
                if (math.distance(at, heart) < SwampRules.BlightStart + 12f) at = heart + way * (SwampRules.BlightStart + 12f);
                int2 dry = Dry(ctx, at, 0x4877, out int b);
                TerrainColumn c = TerrainGenerator.Column(dry.x, dry.y, ctx);
                if (k == 0) { best = dry; ground = b; }
                if (c.HasWater || c.Surface <= WorldMap.SeaLevel - 1 || s.Shape.Edge(dry) > SwampRules.EdgeWobble + SwampRules.BlightBeyond - 4f || math.distance((float2)dry, (float2)other) < apart) continue;
                ground = b;
                return dry;
            }
            return best;
        }

        /// <summary>A coluna seca (lama, ilhota ou terra) mais perto de um ponto, numa espiral curta; o chão dela.</summary>
        static int2 Dry(in TerrainContext ctx, float2 at, uint salt, out int ground)
        {
            int2 start = (int2)math.floor(at);
            for (int r = 0; r <= 12; r++)
            for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
            {
                if (math.max(math.abs(dx), math.abs(dz)) != r) continue;
                int2 c = start + new int2(dx, dz);
                TerrainColumn col = TerrainGenerator.Column(c.x, c.y, ctx);
                if (col.HasWater || col.Swamp == SwampGround.Pool) continue;
                ground = col.Surface;
                return c;
            }
            ground = TerrainGenerator.Column(start.x, start.y, ctx).Surface;
            return start;
        }

        /// <summary>Pelo mapa geral só (a conta rápida para muitas sementes): o coração no meio e as três
        /// raízes a cerca de 25, todos em terra; a mancha de partida com raio 40.</summary>
        public static bool LayMacro(in WorldMap map, float2 seedOffset, out float2 heart, out float2 r0, out float2 r1, out float2 r2)
        {
            heart = r0 = r1 = r2 = default;
            if (!WorldPlan.TryFind(map.Plan, PlaceKind.Swamp, out PlanPlace place)) return false;
            if (!MacroDry(map, place.Centre, out heart)) return false;
            float turn = Unit(Hash(seedOffset, 0, 0x2007)) * 6.2831853f;
            var roots = new float2[3];
            for (int i = 0; i < 3; i++)
            {
                float a = turn + i * 2.0943951f + (Unit(Hash(seedOffset, i + 1, 0x2007)) - 0.5f) * 2f * SwampRules.RootAngleJitter;
                float d = SwampRules.RootDistance + (Unit(Hash(seedOffset, i + 1, 0x2D15)) - 0.5f) * 2f * SwampRules.RootJitter;
                if (!MacroDry(map, heart + new float2(math.cos(a), math.sin(a)) * d, out roots[i])) return false;
            }
            r0 = roots[0]; r1 = roots[1]; r2 = roots[2];
            return true;
        }

        /// <summary>O ponto em terra (acima do mar no mapa geral) mais perto, a até 12 blocos (como Dry).</summary>
        static bool MacroDry(in WorldMap map, float2 at, out float2 dry)
        {
            for (int r = 0; r <= 12; r++)
            for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
            {
                if (math.max(math.abs(dx), math.abs(dz)) != r) continue;
                dry = at + new float2(dx, dz);
                if (map.HeightAt(dry) >= WorldMap.SeaLevel) return true;
            }
            dry = at;
            return false;
        }
    }
}
