using Unity.Collections;
using Unity.Mathematics;

namespace Hearth.Voxels
{
    /// <summary>
    /// H4-3 · o que o maciço gelado da planta (BASE-4) tem de seu, achado uma vez quando o mapa é
    /// feito: os veios de cristal glacial na rocha exposta acima de 90, as flores-da-neve na encosta
    /// gelada, a toca de gelo do urso-gigante (uma caverna rasa na neve eterna) e a mesa do troll
    /// (uma laje de pedra junto ao maior veio). Tudo vira blocos fixos (os mesmos da camada
    /// profunda: <see cref="WorldMap.DeepProps"/>), que o gerador põe no lugar.
    /// </summary>
    public struct MassifSite
    {
        public bool Has;
        /// <summary>O contorno: quem pergunta se um ponto está dentro pergunta a ele.</summary>
        public PlaceShape Shape;
        public float2 Centre { get => Shape.Centre; set => Shape.Centre = value; }
        public float Radius { get => Shape.Radius; set => Shape.Radius = value; }
        /// <summary>O chão da toca (os pés de quem está dentro, no fundo) e a boca dela.</summary>
        public int3 Den, DenMouth;
        /// <summary>Os pés de quem fica junto à mesa do troll (o canto dela) e o seu meio.</summary>
        public int3 Table;
        /// <summary>O primeiro bloco de cada veio de cristal glacial (o maior primeiro).</summary>
        public FixedList128Bytes<int3> Veins;
        public FixedList64Bytes<byte> VeinSizes;
        public int Flowers;
    }

    public static class MassifRules
    {
        /// <summary>Gelo nos lagos e rios do bioma Frio com a água acima desta altura, com tantos de espessura.</summary>
        public const int IceAbove = 60, IceThickness = 2;
        /// <summary>Os paredões de gelo: encostas voltadas ao norte (+z) daqui para cima.</summary>
        public const int IceWallFrom = 81;
        /// <summary>Veios de cristal glacial: na rocha exposta daqui para cima, de 2 a 4 blocos, de 2 a 5 por maciço.</summary>
        public const int CrystalFrom = 90, CrystalVeinMin = 2, CrystalVeinMax = 4, VeinsMin = 2, VeinsMax = 5;
        public const int FlowersMin = 10, FlowersMax = 20;
        /// <summary>Dentro do maciço, a prata aparece a partir desta profundidade (no resto do mundo, de 36).</summary>
        public const float ShallowSilver = 8f;
        /// <summary>A toca: de tantos blocos de fundo, três de largura, três de altura; na neve eterna.</summary>
        public const int DenDepth = 6, DenFrom = 84;
        /// <summary>A mesa do troll: uma laje 3 × 3 de um bloco, a até tantos blocos do maior veio.</summary>
        public const int TableSide = 3, TableReach = 14;
        public const int Samples = 900;
        /// <summary>Garantias (22/12): o que o sorteio não achou é procurado coluna a coluna, uma a cada tantas.</summary>
        public const int SearchStep = 3;
        /// <summary>Tentativas a mais da mesa do troll, cada vez um pouco mais longe do veio.</summary>
        public const int TableSearch = 100;
    }

    public static class FrozenMassif
    {
        public const ushort TableBlock = BlockIds.StoneBrickDark;

        /// <summary>Está dentro do maciço da planta? (Prata rasa, populações.)</summary>
        public static bool Inside(float2 p, in WorldMap map)
        {
            if (!map.Plan.IsCreated) return false;
            for (int i = 0; i < map.Plan.Length; i++)
                if (map.Plan[i].Kind == PlaceKind.FrozenMassif && map.Plan[i].Shape.Contains(p)) return true;
            return false;
        }

        /// <summary>Acha os lugares do maciço e põe os blocos fixos dele no mapa (depois das cavernas).</summary>
        public static void Build(ref WorldMap map, float2 seedOffset)
        {
            map.Massif = default;
            if (!map.HasPlan || !map.DeepProps.IsCreated) return;
            PlanPlace place = default;
            bool found = false;
            for (int i = 0; i < map.Plan.Length && !found; i++)
                if (map.Plan[i].Kind == PlaceKind.FrozenMassif) { place = map.Plan[i]; found = true; }
            if (!found) return;
            var ctx = new TerrainContext { SeedOffset = seedOffset, Map = map };
            var random = Random.CreateFromIndex(math.hash(new float3(place.Centre, place.Radius)) ^ math.hash(seedOffset));
            var site = new MassifSite { Has = true, Shape = place.Shape };
            int2 extent = map.Size * WorldMap.CellSize;
            // No mundo novo, a toca e a mesa nascem onde já se chega a pé; só sem lugar assim, em qualquer um.
            using NativeArray<byte> seen = map.Blocks.Made ? Geo.GeoBridge.Walk(map.Blocks, map.GeoPlan.Cradle) : default;

            // Os pontos altos do maciço (pela altura grossa do mapa) e as encostas geladas.
            var high = new NativeList<int2>(256, Allocator.Temp);
            var slopes = new NativeList<int2>(256, Allocator.Temp);
            for (int s = 0; s < MassifRules.Samples; s++)
            {
                float2 way = random.NextFloat2Direction();
                int2 p = (int2)math.floor(place.Shape.Toward(way, math.sqrt(random.NextFloat())));
                if (math.any(p < 8) || math.any(p >= extent - 8)) continue;
                float h = map.HeightAt(new float2(p));
                if (h >= MassifRules.CrystalFrom - 2) high.Add(p);
                else if (h >= TerrainGenerator.MountainBase && h < MassifRules.CrystalFrom) slopes.Add(p);
            }

            // Os veios: uma face de rocha (vizinho 3 ou mais abaixo) acima de 90.
            int veins = random.NextInt(MassifRules.VeinsMin, MassifRules.VeinsMax + 1);
            for (int i = 0; i < high.Length * 2 && site.Veins.Length < veins; i++)
            {
                int2 p = high[random.NextInt(high.Length)];
                if (VeinFits(p, site, true, ctx, out int surface)) AddVein(ref map, ref site, new int3(p.x, surface - 1, p.y), random.NextInt(MassifRules.CrystalVeinMin, MassifRules.CrystalVeinMax + 1));
            }
            // Garantias (22/12): faltando, coluna a coluna; por fim, sem face nenhuma, à mostra no chão do alto.
            if (site.Veins.Length < MassifRules.VeinsMin)
            {
                using NativeList<int2> all = Search(map, place, MassifRules.CrystalFrom, float.MaxValue);
                for (int pass = 0; pass < 2; pass++)
                for (int i = 0; i < all.Length && site.Veins.Length < MassifRules.VeinsMin; i++)
                    if (VeinFits(all[i], site, pass == 0, ctx, out int surface))
                        AddVein(ref map, ref site, new int3(all[i].x, pass == 0 ? surface - 1 : surface, all[i].y), MassifRules.CrystalVeinMax);
            }

            // A toca de gelo: um vão raso cavado numa face na neve eterna, com o chão de gelo.
            if (seen.IsCreated)
            {
                using NativeList<int2> near = Search(map, place, MassifRules.DenFrom - TerrainGenerator.MountainStep, float.MaxValue);
                for (int i = 0; i < near.Length && site.Den.Equals(default(int3)); i++) TryDen(ref map, ref site, near[i], ctx, seen);
            }
            for (int i = 0; i < high.Length * 2 && site.Den.Equals(default(int3)); i++)
                TryDen(ref map, ref site, high[random.NextInt(high.Length)], ctx);
            if (site.Den.Equals(default(int3)))
            {
                using NativeList<int2> all = Search(map, place, MassifRules.DenFrom - TerrainGenerator.MountainStep, float.MaxValue);
                for (int i = 0; i < all.Length && site.Den.Equals(default(int3)); i++) TryDen(ref map, ref site, all[i], ctx);
            }

            // A mesa do troll: uma laje plana perto do maior veio (ou, sem veio, no ponto mais alto achado).
            int2 anchor = site.Veins.Length > 0 ? site.Veins[0].xz : high.Length > 0 ? high[0] : (int2)place.Centre;
            for (int tries = 0; tries < 80 + 2 * MassifRules.TableSearch && site.Table.Equals(default(int3)); tries++)
            {
                // Garantias (22/12): sem laje plana ali, mais longe um pouco a cada tentativa.
                int reach = MassifRules.TableReach + math.max(0, tries - 80) / 8;
                int2 p = anchor + random.NextInt2(-reach, reach + 1);
                if (math.distancesq((float2)p, (float2)anchor) < 16f) continue;
                if (!Flat(p, ctx, out int surface)) continue;
                if (seen.IsCreated && tries < 80 + MassifRules.TableSearch && seen[map.Blocks.Index(p)] == 0) continue;
                for (int z = 0; z < MassifRules.TableSide; z++)
                for (int x = 0; x < MassifRules.TableSide; x++)
                    Put(ref map, new int3(p.x + x, surface + 1, p.y + z), TableBlock);
                site.Table = new int3(p.x + 1, surface + 2, p.y + 1);
            }

            // As flores-da-neve, na encosta gelada (bioma Frio, sobre neve ou grama fria, sem água).
            int flowers = random.NextInt(MassifRules.FlowersMin, MassifRules.FlowersMax + 1);
            for (int i = 0; i < slopes.Length * 2 && site.Flowers < flowers; i++) TryFlower(ref map, ref site, slopes[random.NextInt(slopes.Length)], ctx);
            if (site.Flowers < MassifRules.FlowersMin)
            {
                using NativeList<int2> all = Search(map, place, TerrainGenerator.MountainBase, float.MaxValue);
                for (int i = 0; i < all.Length && site.Flowers < MassifRules.FlowersMin; i++) TryFlower(ref map, ref site, all[i], ctx);
            }
            high.Dispose();
            slopes.Dispose();
            map.Massif = site;
        }

        /// <summary>As colunas do maciço (uma a cada SearchStep) com a altura grossa numa faixa, sempre na
        /// mesma ordem espalhada: para achar o que o sorteio não achou.</summary>
        static NativeList<int2> Search(in WorldMap map, in PlanPlace place, float from, float to)
        {
            var found = new NativeList<int2>(1024, Allocator.Temp);
            int r = (int)place.Shape.Reach, step = MassifRules.SearchStep;
            int2 extent = map.Size * WorldMap.CellSize;
            for (int z = -r; z <= r; z += step)
            for (int x = -r; x <= r; x += step)
            {
                if (place.Shape.Far(place.Centre + new float2(x, z)) > (int)place.Radius) continue;
                int2 p = (int2)math.floor(place.Centre) + new int2(x, z);
                if (math.any(p < 8) || math.any(p >= extent - 8)) continue;
                float h = map.HeightAt(new float2(p));
                if (h >= from && h <= to) found.Add(p);
            }
            // Espalhadas (senão tudo cairia num canto do maciço).
            var random = Random.CreateFromIndex(math.hash(new float3(place.Centre, from)));
            for (int i = found.Length - 1; i > 0; i--)
            {
                int j = random.NextInt(0, i + 1);
                (found[i], found[j]) = (found[j], found[i]);
            }
            return found;
        }

        static bool VeinFits(int2 p, in MassifSite site, bool face, in TerrainContext ctx, out int surface)
        {
            TerrainColumn c = TerrainGenerator.Column(p.x, p.y, ctx);
            surface = c.Surface;
            if (c.Surface < MassifRules.CrystalFrom || c.HasWater) return false;
            if (face && !FaceDirection(p, c.Surface, 1, ctx, out _, out _)) return false;
            for (int k = 0; k < site.Veins.Length; k++) if (math.distance((float2)site.Veins[k].xz, (float2)p) < 12f) return false;
            return true;
        }

        /// <summary>Um veio de tantos blocos para baixo; o maior primeiro (a mesa do troll fica junto dele).</summary>
        static void AddVein(ref WorldMap map, ref MassifSite site, int3 top, int size)
        {
            for (int k = 0; k < size; k++) Put(ref map, top - new int3(0, k, 0), BlockIds.GlacialCrystal);
            if (site.Veins.Length > 0 && size > site.VeinSizes[0])
            {
                site.Veins.Add(site.Veins[0]);
                site.VeinSizes.Add(site.VeinSizes[0]);
                site.Veins[0] = top;
                site.VeinSizes[0] = (byte)size;
            }
            else
            {
                site.Veins.Add(top);
                site.VeinSizes.Add((byte)size);
            }
        }

        static void TryDen(ref WorldMap map, ref MassifSite site, int2 p, in TerrainContext ctx, NativeArray<byte> seen = default)
        {
            TerrainColumn c = TerrainGenerator.Column(p.x, p.y, ctx);
            if (c.Surface < MassifRules.DenFrom || c.HasWater) return;
            if (!FaceDirection(p, c.Surface, 2, ctx, out int2 outward, out int floor)) return;
            if (c.Surface - floor < 6) return;
            if (seen.IsCreated && seen[map.Blocks.Index(p + outward * 2)] == 0) return;
            // Da boca (na face) para dentro: três de largura, três de altura, DenDepth de fundo.
            int2 side = new int2(-outward.y, outward.x);
            for (int k = 0; k < MassifRules.DenDepth; k++)
            for (int w = -1; w <= 1; w++)
            {
                int2 col = p - outward * (k - 1) + side * w;
                for (int y = floor + 1; y <= floor + 3; y++) Put(ref map, new int3(col.x, y, col.y), BlockIds.Air);
                Put(ref map, new int3(col.x, floor, col.y), BlockIds.Ice);
            }
            site.DenMouth = new int3(p.x + outward.x, floor + 1, p.y + outward.y);
            site.Den = new int3(p.x - outward.x * (MassifRules.DenDepth - 2), floor + 1, p.y - outward.y * (MassifRules.DenDepth - 2));
        }

        static void TryFlower(ref WorldMap map, ref MassifSite site, int2 p, in TerrainContext ctx)
        {
            TerrainColumn c = TerrainGenerator.Column(p.x, p.y, ctx);
            if (c.Biome != Biome.Cold || c.HasWater || c.Boulder) return;
            var at = new int3(p.x, c.Surface + 1, p.y);
            if (map.DeepProps.ContainsKey(at)) return;
            Put(ref map, at, BlockIds.Snowflower);
            site.Flowers++;
        }

        static void Put(ref WorldMap map, int3 at, ushort block)
        {
            map.DeepProps[at] = block;
            map.DeepPropColumns.Add(at.xz);
        }

        /// <summary>Os quatro lados (sem tabela estática: a classe também roda no Burst, em Inside).</summary>
        static int2 Side(int i) => i switch { 0 => new int2(1, 0), 1 => new int2(-1, 0), 2 => new int2(0, 1), _ => new int2(0, -1) };

        /// <summary>O vizinho mais baixo a tantos blocos (step) está 3 ou mais abaixo: a rocha daqui
        /// aparece de lado (uma face), virada para lá (outward).</summary>
        static bool FaceDirection(int2 p, int surface, int step, in TerrainContext ctx, out int2 outward, out int lowest)
        {
            outward = default;
            lowest = surface;
            for (int i = 0; i < 4; i++)
            {
                int2 d = Side(i);
                TerrainColumn n = TerrainGenerator.Column(p.x + step * d.x, p.y + step * d.y, ctx);
                if (n.HasWater || n.Surface >= lowest) continue;
                lowest = n.Surface;
                outward = d;
            }
            return !outward.Equals(default(int2)) && surface - lowest >= 3;
        }

        /// <summary>Uma laje 3 × 3 cabe aqui: o chão igual em todas as colunas, sem água nem árvore à vista.</summary>
        static bool Flat(int2 p, in TerrainContext ctx, out int surface)
        {
            surface = TerrainGenerator.Column(p.x, p.y, ctx).Surface;
            for (int z = 0; z < MassifRules.TableSide; z++)
            for (int x = 0; x < MassifRules.TableSide; x++)
            {
                TerrainColumn c = TerrainGenerator.Column(p.x + x, p.y + z, ctx);
                if (c.Surface != surface || c.HasWater || c.Boulder) return false;
            }
            return true;
        }
    }
}
