using System.Collections.Generic;
using Unity.Collections;
using Unity.Mathematics;

namespace Hearth.Voxels
{
    /// <summary>Uma árvore ancestral (H4-5): tronco Trunk × Trunk a partir de Corner, do chão (Base,
    /// o bloco de chão mais baixo debaixo dele) até Base + Height; raízes em arco nos lados marcados
    /// em Roots; copa em camadas largas de raio Crown. Toda em blocos grandes: madeira e folha
    /// ancestrais, desenhadas pelo próprio terreno (sem modelo por cima).</summary>
    public struct AncientTree
    {
        public int2 Corner;
        /// <summary>O chão: o tronco começa em Base + 1.</summary>
        public int Base;
        public byte Trunk;
        public short Height;
        public byte Crown;
        /// <summary>Bits 0..3: raiz para +x, -x, +z, -z.</summary>
        public byte Roots;
        public bool Mother;
        /// <summary>O pé do tronco no canto Corner: o primeiro bloco acima do chão dessa coluna (onde fica a ordem de derrubar).</summary>
        public int FootY;
        public bool HasFoot;

        public float2 Centre => (float2)Corner + Trunk * 0.5f;
        /// <summary>O topo da madeira (a copa passa um pouco dele).</summary>
        public int Top => Base + Height;
        /// <summary>Até onde ela chega para o lado, do meio do tronco.</summary>
        public int Reach => math.max(Crown + 1, Trunk / 2 + AncientGroveRules.RootOut + 3);
        public int Highest => Top + AncientGroveRules.LayerThick;
    }

    /// <summary>A floresta ancestral do mundo: centro, raio, o círculo de pedras (as sete pedras)
    /// e onde o espírito aparece. Exists falso num mundo sem ela.</summary>
    public struct ForestSite
    {
        public bool Exists;
        /// <summary>O contorno: quem pergunta se um ponto está dentro pergunta a ele.</summary>
        public PlaceShape Shape;
        public float2 Centre { get => Shape.Centre; set => Shape.Centre = value; }
        public float Radius { get => Shape.Radius; set => Shape.Radius = value; }
        /// <summary>As sete pedras de pé (o canto de cada uma, 2 × 2) e a altura do chão debaixo delas.</summary>
        public FixedList64Bytes<int2> Stones;
        public FixedList32Bytes<int> StoneBase;
        /// <summary>O lugar do espírito, na clareira em frente à árvore-mãe (os pés).</summary>
        public int3 Spirit;
        /// <summary>O índice da árvore-mãe em WorldMap.AncientTrees.</summary>
        public int Mother;

        public bool Contains(float2 p) => Exists && Shape.Contains(p);
    }

    /// <summary>Os números da geração da floresta ancestral (H4-5, Parte A).</summary>
    public static class AncientGroveRules
    {
        public const int TreesMin = 25, TreesMax = 50;
        /// <summary>Entre duas árvores ancestrais, de tronco a tronco.</summary>
        public const float Spacing = 14f;
        public const int TrunkMin = 3, TrunkMax = 5, HeightMin = 28, HeightMax = 45;
        public const int MotherTrunk = 7, MotherHeight = 60, MotherCrown = 16;
        /// <summary>A raiz em arco: sai do tronco a tantos blocos de altura e pousa tantos blocos fora dele.</summary>
        public const int RootRise = 5, RootOut = 4;
        /// <summary>As camadas da copa: grossura e o vão entre uma e outra.</summary>
        public const int LayerThick = 3, LayerGap = 4;
        /// <summary>A clareira do círculo de pedras e o raio onde ficam as pedras.</summary>
        public const float CircleClearing = 24f, StoneRing = 19f;
        public const int StoneHeight = 4, Stones = 7;
        /// <summary>Flor-da-lua: parte das colunas das clareiras da floresta.</summary>
        public const float MoonflowerChance = 0.035f;
        /// <summary>O chão de musgo vai até um pouco antes da borda.</summary>
        public const float MossShare = 0.96f;
        /// <summary>Nenhuma árvore ancestral a menos disto da borda.</summary>
        public const float EdgeShare = 0.9f;
        /// <summary>O chão sob o tronco pode variar até tanto.</summary>
        public const int MaxUneven = 4;
    }

    /// <summary>Testes: uma floresta num mundo de teste (sem planta), com centro (x, z) e raio. Só lido
    /// por AncientGrove.Build, fora de Burst (fica numa classe à parte para o Burst nunca a ver). Null: nenhuma.</summary>
    public static class AncientGroveTest
    {
        public static float3? Forest;
    }

    /// <summary>
    /// A floresta ancestral gerada (H4-5): as árvores ancestrais, a árvore-mãe no meio do círculo de
    /// pedras, o musgo no chão e a flor-da-lua nas clareiras. Lida dentro de jobs Burst (Fill, Column,
    /// Flora): nada gerenciado nas perguntas; só <see cref="Build"/> é gerenciado.
    /// </summary>
    public static class AncientGrove
    {
        // ------------------------------------------------------------------ construção

        /// <summary>A floresta do mundo e as suas árvores, depois do relevo, dos rios, dos lagos e das
        /// cavernas: o chão de cada árvore vem do próprio gerador (Column).</summary>
        public static void Build(ref WorldMap map, float2 seedOffset, Allocator allocator)
        {
            var site = new ForestSite();
            bool found = false;
            if (WorldPlan.TryFind(map.Plan, PlaceKind.AncientForest, out PlanPlace place))
            {
                site.Shape = place.Shape;
                found = true;
            }
            else if (!map.HasPlan && AncientGroveTest.Forest.HasValue)
            {
                site.Shape = new PlaceShape(AncientGroveTest.Forest.Value.xy, AncientGroveTest.Forest.Value.z);
                found = true;
            }
            var trees = new List<AncientTree>();
            if (found && TerrainStyles.UsesNaturalLevels(map.Style))
            {
                site.Exists = true;
                map.Forest = site; // o musgo e a clareira já valem para as perguntas abaixo
                var ctx = new TerrainContext { SeedOffset = seedOffset, Map = map };
                Place(ref site, ctx, seedOffset, trees);
            }
            map.Forest = site;
            map.AncientTrees = new NativeArray<AncientTree>(trees.ToArray(), allocator);
        }

        static uint Hash(float2 seedOffset, int i, uint salt) =>
            math.hash(new int4((int)(seedOffset.x * 977f), (int)(seedOffset.y * 613f), i, (int)salt));

        static float Unit(uint h) => (h & 0xFFFFFF) / (float)0x1000000;

        /// <summary>Quantas árvores ancestrais a floresta pede (25 a 50, da semente).</summary>
        public static int Wanted(float2 seedOffset) =>
            AncientGroveRules.TreesMin + (int)(Hash(seedOffset, -1, 0x7EE5) % (uint)(AncientGroveRules.TreesMax - AncientGroveRules.TreesMin + 1));

        /// <summary>O n-ésimo lugar sorteado para uma árvore (centro e as medidas dela).</summary>
        public static AncientTree Candidate(in ForestSite site, float2 seedOffset, int n)
        {
            uint h = Hash(seedOffset, n, 0xA11C);
            float ang = Unit(h) * 6.2831853f;
            float share = math.sqrt(Unit(math.hash(new uint2(h, 1u)))) * AncientGroveRules.EdgeShare;
            uint s = math.hash(new uint2(h, 2u));
            int trunk = AncientGroveRules.TrunkMin + (int)(s % (uint)(AncientGroveRules.TrunkMax - AncientGroveRules.TrunkMin + 1));
            int height = AncientGroveRules.HeightMin + (int)((s >> 8) % (uint)(AncientGroveRules.HeightMax - AncientGroveRules.HeightMin + 1));
            // Quanto mais alta, mais larga a copa.
            int crown = trunk + 5 + (height - AncientGroveRules.HeightMin) / 8;
            float2 c = site.Shape.Toward(new float2(math.cos(ang), math.sin(ang)), share);
            byte roots = (byte)(((s >> 16) & 0xF) | (1u << (int)((s >> 20) & 3u)));
            if (math.countbits((uint)roots) < 3) roots |= (byte)(1u << (int)((s >> 22) & 3u));
            return new AncientTree
            {
                Corner = (int2)math.floor(c - trunk * 0.5f),
                Trunk = (byte)trunk, Height = (short)height, Crown = (byte)crown, Roots = roots,
            };
        }

        /// <summary>A árvore-mãe se procura em anéis tão afastados, até esta parte do raio da floresta; uma pedra
        /// ou o espírito que cairia n'água vai para o chão seco mais perto, até tantos blocos.</summary>
        const float MotherStep = 5f, MotherReach = 0.6f;
        const int DryReach = 7;

        /// <summary>O lugar seco (side × side colunas) mais perto de um ponto; o próprio ponto se não há.</summary>
        static int2 Dry(int2 at, int side, in TerrainContext ctx)
        {
            for (int r = 0; r <= DryReach; r++)
            for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
            {
                if (math.max(math.abs(dx), math.abs(dz)) != r) continue;
                bool dry = true;
                for (int z = 0; z < side && dry; z++)
                for (int x = 0; x < side && dry; x++)
                    dry = !TerrainGenerator.Column(at.x + dx + x, at.y + dz + z, ctx).HasWater;
                if (dry) return at + new int2(dx, dz);
            }
            return at;
        }

        /// <summary>A árvore-mãe no meio, as pedras em volta, e as outras pelo sorteio, cada uma em
        /// chão firme e quase plano, longe da água, da clareira e das outras.</summary>
        static void Place(ref ForestSite site, in TerrainContext ctx, float2 seedOffset, List<AncientTree> trees)
        {
            // A árvore-mãe: o centro, ou o chão firme mais perto dele.
            AncientTree mother = default;
            bool motherOk = false;
            for (int k = 0; k < 40 && !motherOk; k++)
            {
                float2 c = site.Centre;
                if (k > 0)
                {
                    uint h = Hash(seedOffset, k, 0x3017);
                    c += new float2(math.cos(Unit(h) * 6.2831853f), math.sin(Unit(h) * 6.2831853f)) * (6f * k);
                }
                mother = new AncientTree
                {
                    Corner = (int2)math.floor(c - AncientGroveRules.MotherTrunk * 0.5f),
                    Trunk = AncientGroveRules.MotherTrunk, Height = AncientGroveRules.MotherHeight, Crown = AncientGroveRules.MotherCrown,
                    Roots = 0xF, Mother = true,
                };
                motherOk = Ground(ref mother, ctx);
            }
            // Garantias (22/12): sem sorte, o chão firme mais perto do centro, procurado em anéis.
            for (float r = MotherStep; !motherOk && r <= site.Radius * MotherReach; r += MotherStep)
            for (int k = 0; !motherOk && k < 24; k++)
            {
                float a = k * 6.2831853f / 24f;
                mother.Corner = (int2)math.floor(site.Centre + new float2(math.cos(a), math.sin(a)) * r - AncientGroveRules.MotherTrunk * 0.5f);
                motherOk = Ground(ref mother, ctx);
            }
            if (!motherOk) { mother.Base = TerrainGenerator.Column(mother.Corner.x, mother.Corner.y, ctx).Surface; mother.FootY = mother.Base + 1; mother.HasFoot = true; }
            site.Mother = 0;
            trees.Add(mother);
            float2 circle = mother.Centre;

            // As sete pedras, em roda, cada uma no chão dela.
            site.Stones.Clear();
            site.StoneBase.Clear();
            float turn = Unit(Hash(seedOffset, 0, 0x570E)) * 6.2831853f;
            for (int i = 0; i < AncientGroveRules.Stones; i++)
            {
                float a = turn + i * 6.2831853f / AncientGroveRules.Stones;
                int2 corner = Dry((int2)math.floor(circle + new float2(math.cos(a), math.sin(a)) * AncientGroveRules.StoneRing - 1f), 2, ctx);
                int low = int.MaxValue;
                for (int dz = 0; dz <= 1; dz++)
                for (int dx = 0; dx <= 1; dx++)
                    low = math.min(low, TerrainGenerator.Column(corner.x + dx, corner.y + dz, ctx).Surface);
                site.Stones.Add(corner);
                site.StoneBase.Add(low);
            }
            // O espírito, entre a árvore-mãe e a primeira pedra.
            {
                float a = turn + 0.5f * 6.2831853f / AncientGroveRules.Stones;
                float2 at = circle + new float2(math.cos(a), math.sin(a)) * (AncientGroveRules.MotherTrunk * 0.5f + AncientGroveRules.RootOut + 5f);
                int2 col = Dry((int2)math.floor(at), 1, ctx);
                site.Spirit = new int3(col.x, TerrainGenerator.Column(col.x, col.y, ctx).Surface + 1, col.y);
            }

            int wanted = Wanted(seedOffset);
            for (int n = 0; n < 6000 && trees.Count < wanted + 1; n++)
            {
                AncientTree t = Candidate(site, seedOffset, n);
                float2 c = t.Centre;
                if (math.distance(c, circle) < AncientGroveRules.CircleClearing + t.Reach) continue;
                bool apart = true;
                foreach (AncientTree o in trees)
                    if (math.distance(o.Centre, c) < AncientGroveRules.Spacing + (o.Trunk + t.Trunk) * 0.5f) { apart = false; break; }
                if (!apart || !MacroLand(ctx.Map, c)) continue;
                if (!Ground(ref t, ctx)) continue;
                trees.Add(t);
            }
        }

        /// <summary>Quantas árvores caberiam pelo mapa geral só (o relevo, sem rios finos nem lagos):
        /// a conta rápida da planta, para muitas sementes. A árvore-mãe conta.</summary>
        public static int LayMacro(in WorldMap map, float2 seedOffset)
        {
            if (!WorldPlan.TryFind(map.Plan, PlaceKind.AncientForest, out PlanPlace place)) return 0;
            var site = new ForestSite { Exists = true, Shape = place.Shape };
            var placed = new List<float2> { place.Centre };
            int wanted = Wanted(seedOffset);
            for (int n = 0; n < 6000 && placed.Count < wanted + 1; n++)
            {
                AncientTree t = Candidate(site, seedOffset, n);
                float2 c = t.Centre;
                if (math.distance(c, place.Centre) < AncientGroveRules.CircleClearing + t.Reach) continue;
                bool apart = true;
                foreach (float2 o in placed)
                    if (math.distance(o, c) < AncientGroveRules.Spacing + AncientGroveRules.TrunkMax) { apart = false; break; }
                if (apart && MacroLand(map, c)) placed.Add(c);
            }
            return placed.Count;
        }

        /// <summary>Terra firme no mapa geral: acima do mar e fora de rio.</summary>
        public static bool MacroLand(in WorldMap map, float2 c)
        {
            if (map.HeightAt(c) < WorldMap.SeaLevel + 3f) return false;
            int2 cell = WorldMap.CellOf(c);
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int2 n = math.clamp(cell + new int2(dx, dz), 0, map.Size - 1);
                if (map.IsRiver(map.Index(n))) return false;
            }
            return true;
        }

        /// <summary>O chão sob o tronco e sob os pés das raízes: seco, sem rocha nua e quase plano. Põe Base.</summary>
        static bool Ground(ref AncientTree t, in TerrainContext ctx)
        {
            int low = int.MaxValue, high = int.MinValue;
            int last = t.Trunk - 1;
            for (int k = 0; k < 9; k++)
            {
                int2 q = t.Corner + new int2(k % 3 == 0 ? 0 : k % 3 == 1 ? last / 2 : last, k / 3 == 0 ? 0 : k / 3 == 1 ? last / 2 : last);
                TerrainColumn c = TerrainGenerator.Column(q.x, q.y, ctx);
                if (c.HasWater || c.Rocky || c.Beach) return false;
                if (k == 0) { t.FootY = c.Surface + 1; t.HasFoot = true; }
                low = math.min(low, c.Surface);
                high = math.max(high, c.Surface);
            }
            for (int d = 0; d < 4; d++)
            {
                if ((t.Roots & (1 << d)) == 0) continue;
                RootFoot(t, d, out int2 lo, out _);
                TerrainColumn c = TerrainGenerator.Column(lo.x, lo.y, ctx);
                if (c.HasWater) return false;
                high = math.max(high, c.Surface);
                low = math.min(low, c.Surface);
            }
            if (high - low > AncientGroveRules.MaxUneven) return false;
            t.Base = low;
            return true;
        }

        /// <summary>A árvore está em chão firme, seco e quase plano (a conta das garantias).</summary>
        public static bool Stands(AncientTree t, in TerrainContext ctx) => Ground(ref t, ctx);

        // ------------------------------------------------------------------ perguntas (Burst)

        public static bool Any(in WorldMap map) => map.Forest.Exists && map.AncientTrees.IsCreated && map.AncientTrees.Length > 0;

        /// <summary>Dentro da floresta ancestral.</summary>
        public static bool InForest(in WorldMap map, float2 p) => map.Forest.Contains(p);

        /// <summary>O chão é de musgo aqui (até perto da borda, com borda irregular).</summary>
        public static bool Mossy(in WorldMap map, float2 p, float2 seedOffset)
        {
            if (!map.Forest.Exists) return false;
            float wobble = noise.snoise(p * 0.03f + seedOffset * 2.1f + 41.3f) * 6f;
            float r = map.Forest.Radius * AncientGroveRules.MossShare + wobble;
            return map.Forest.Shape.Far(p) <= r;
        }

        /// <summary>Uma clareira da floresta (onde cresce a flor-da-lua e não cresce árvore comum),
        /// ou a clareira do círculo de pedras.</summary>
        public static bool Clearing(in WorldMap map, float2 p, float2 seedOffset)
        {
            if (!InForest(map, p)) return false;
            if (map.AncientTrees.IsCreated && map.AncientTrees.Length > 0
                && math.distance(p, map.AncientTrees[map.Forest.Mother].Centre) < AncientGroveRules.CircleClearing) return true;
            return noise.snoise(p * 0.05f + seedOffset * 1.7f - 33.1f) > 0.5f;
        }

        /// <summary>Uma árvore comum (ou um arbusto) neste ponto encostaria numa ancestral.</summary>
        public static bool Crowds(in WorldMap map, float2 p, float margin)
        {
            if (!Any(map)) return false;
            if (map.Forest.Shape.Edge(p) > 40f) return false;
            for (int i = 0; i < map.AncientTrees.Length; i++)
            {
                AncientTree t = map.AncientTrees[i];
                float r = t.Reach + margin;
                if (math.distancesq(p, t.Centre) < r * r) return true;
            }
            return false;
        }

        /// <summary>A flor-da-lua desta coluna (nas clareiras, chão de musgo seco).</summary>
        public static bool MoonflowerAt(in WorldMap map, int2 column, float2 seedOffset)
        {
            if (!map.Forest.Exists) return false;
            float2 p = column;
            if (!Clearing(map, p, seedOffset)) return false;
            uint h = math.hash(new int3(column, (int)(seedOffset.x * 389f) ^ 0x300F));
            if (Unit(h) >= AncientGroveRules.MoonflowerChance) return false;
            return !Crowds(map, p, 1f);
        }

        /// <summary>Os pés da raiz d (0 +x, 1 -x, 2 +z, 3 -z): a coluna de canto lo e hi (2 × 2).</summary>
        public static void RootFoot(in AncientTree t, int d, out int2 lo, out int2 hi)
        {
            int mid = t.Trunk / 2 - 1;
            int far = AncientGroveRules.RootOut;
            int2 c = t.Corner;
            switch (d)
            {
                case 0: lo = new int2(c.x + t.Trunk + far - 1, c.y + mid); break;
                case 1: lo = new int2(c.x - far - 1, c.y + mid); break;
                case 2: lo = new int2(c.x + mid, c.y + t.Trunk + far - 1); break;
                default: lo = new int2(c.x + mid, c.y - far - 1); break;
            }
            hi = lo + 1;
        }

        /// <summary>O vão do arco da raiz d: do tronco até o pé, 2 de largura.</summary>
        static void RootBeam(in AncientTree t, int d, out int2 lo, out int2 hi)
        {
            RootFoot(t, d, out int2 flo, out int2 fhi);
            int2 c = t.Corner;
            switch (d)
            {
                case 0: lo = new int2(c.x + t.Trunk, flo.y); hi = new int2(fhi.x, fhi.y); break;
                case 1: lo = new int2(flo.x, flo.y); hi = new int2(c.x - 1, fhi.y); break;
                case 2: lo = new int2(flo.x, c.y + t.Trunk); hi = new int2(fhi.x, fhi.y); break;
                default: lo = new int2(flo.x, flo.y); hi = new int2(fhi.x, c.y - 1); break;
            }
        }

        static bool In(int2 p, int2 lo, int2 hi) => math.all(p >= lo) && math.all(p <= hi);

        /// <summary>
        /// O bloco da árvore num voxel acima do chão da coluna (ground: a superfície dela), ou Air.
        /// Tronco do chão ao topo; raiz: viga a 5 e 6 acima do chão da árvore, do tronco ao pé, e o pé
        /// do chão até a viga (o vão de 4 debaixo da viga é por onde se passa); copa em camadas
        /// largas, cada uma mais estreita que a de baixo, octogonais, com o tronco subindo por elas.
        /// </summary>
        public static ushort BlockAt(in AncientTree t, int3 v, int ground)
        {
            if (v.y <= ground) return BlockIds.Air;
            int b = t.Base;
            int2 p = v.xz;
            // Tronco.
            if (In(p, t.Corner, t.Corner + t.Trunk - 1))
                return v.y <= t.Top ? BlockIds.AncientWood : LeafAt(t, v);
            // Raízes em arco.
            int beamLo = b + AncientGroveRules.RootRise, beamHi = beamLo + 1;
            if (v.y <= beamHi)
                for (int d = 0; d < 4; d++)
                {
                    if ((t.Roots & (1 << d)) == 0) continue;
                    RootFoot(t, d, out int2 flo, out int2 fhi);
                    if (In(p, flo, fhi)) return BlockIds.AncientWood;
                    if (v.y >= beamLo)
                    {
                        RootBeam(t, d, out int2 blo, out int2 bhi);
                        if (In(p, blo, bhi)) return BlockIds.AncientWood;
                    }
                }
            return LeafAt(t, v);
        }

        /// <summary>Quantas camadas a copa tem.</summary>
        public static int Layers(in AncientTree t) => t.Mother ? 4 : 3;

        static ushort LeafAt(in AncientTree t, int3 v)
        {
            int layers = Layers(t);
            int gap = t.Mother ? AncientGroveRules.LayerGap + 1 : AncientGroveRules.LayerGap;
            int top = t.Top + AncientGroveRules.LayerThick - 1;
            int bottom = top - (layers - 1) * (AncientGroveRules.LayerThick + gap) - (AncientGroveRules.LayerThick - 1);
            if (v.y < bottom || v.y > top) return BlockIds.Air;
            int fromTop = top - v.y;
            int k = layers - 1 - fromTop / (AncientGroveRules.LayerThick + gap);
            if (fromTop % (AncientGroveRules.LayerThick + gap) >= AncientGroveRules.LayerThick) return BlockIds.Air;
            // Raio da camada k (0 em baixo): a de baixo é a copa inteira, a de cima um terço.
            float r = t.Crown * (1f - 0.62f * k / math.max(1, layers - 1));
            // Distâncias do meio do tronco, em meios blocos (o meio pode cair entre blocos).
            float2 d = math.abs((float2)v.xz + 0.5f - t.Centre);
            if (math.cmax(d) > r || d.x + d.y > r * 1.42f) return BlockIds.Air;
            return BlockIds.AncientLeaves;
        }

        /// <summary>A pedra de pé do círculo neste voxel (acima do chão), se há.</summary>
        public static bool StoneAt(in ForestSite site, int3 v)
        {
            for (int i = 0; i < site.Stones.Length; i++)
            {
                int2 c = site.Stones[i];
                if (v.x < c.x || v.x > c.x + 1 || v.z < c.y || v.z > c.y + 1) continue;
                int b = site.StoneBase[i];
                return v.y > b && v.y <= b + AncientGroveRules.StoneHeight;
            }
            return false;
        }

        /// <summary>O canto mínimo e máximo (em x, z) e a altura que uma árvore ocupa.</summary>
        public static void Bounds(in AncientTree t, out int3 lo, out int3 hi)
        {
            int2 c = (int2)math.floor(t.Centre);
            int r = t.Reach + 1;
            lo = new int3(c.x - r, t.Base - AncientGroveRules.MaxUneven - 1, c.y - r);
            hi = new int3(c.x + r, t.Highest + 1, c.y + r);
        }

        /// <summary>As árvores cujo espaço encosta na caixa lo..hi.</summary>
        public static void Collect(in WorldMap map, int3 lo, int3 hi, NativeList<int> into)
        {
            into.Clear();
            if (!Any(map)) return;
            for (int i = 0; i < map.AncientTrees.Length; i++)
            {
                Bounds(map.AncientTrees[i], out int3 tlo, out int3 thi);
                if (math.all(tlo <= hi) && math.all(lo <= thi)) into.Add(i);
            }
        }

        /// <summary>A árvore ancestral de pé com um bloco neste voxel (de madeira ou folha), -1 nenhuma.
        /// Não olha o mundo: diz de quem seria o bloco gerado.</summary>
        public static int TreeAt(in WorldMap map, int3 v, int ground)
        {
            if (!Any(map)) return -1;
            for (int i = 0; i < map.AncientTrees.Length; i++)
            {
                AncientTree t = map.AncientTrees[i];
                Bounds(t, out int3 lo, out int3 hi);
                if (math.any(v < lo) || math.any(v > hi)) continue;
                if (BlockAt(t, v, ground) != BlockIds.Air) return i;
            }
            return -1;
        }

        /// <summary>O voxel do pé do tronco (onde fica a ordem de derrubar).</summary>
        public static int3 Foot(in AncientTree t) => new int3(t.Corner.x, t.HasFoot ? t.FootY : t.Base + 1, t.Corner.y);

        /// <summary>A árvore cujo pé de tronco é este voxel, -1 nenhuma.</summary>
        public static int TreeWithFoot(in WorldMap map, int3 foot)
        {
            if (!Any(map)) return -1;
            for (int i = 0; i < map.AncientTrees.Length; i++)
                if (Foot(map.AncientTrees[i]).Equals(foot)) return i;
            return -1;
        }

        /// <summary>O bloco gerado da floresta num voxel acima do chão da coluna: árvore ancestral,
        /// pedra de pé ou flor-da-lua (Air: nada). trees: as árvores que encostam no pedaço.</summary>
        public static ushort Generated(in WorldMap map, in NativeList<int> trees, int3 v, int ground, bool dryMoss, float2 seedOffset)
        {
            for (int k = 0; k < trees.Length; k++)
            {
                ushort b = BlockAt(map.AncientTrees[trees[k]], v, ground);
                if (b != BlockIds.Air) return b;
            }
            if (StoneAt(map.Forest, v)) return BlockIds.RuneStone;
            if (dryMoss && v.y == ground + 1 && MoonflowerAt(map, v.xz, seedOffset)) return BlockIds.MoonFlower;
            return BlockIds.Air;
        }
    }
}
