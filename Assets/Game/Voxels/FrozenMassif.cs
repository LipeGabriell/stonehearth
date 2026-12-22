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
        public float2 Centre;
        public float Radius;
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
    }

    public static class FrozenMassif
    {
        public const ushort TableBlock = BlockIds.StoneBrickDark;

        /// <summary>Está dentro do maciço da planta? (Prata rasa, populações.)</summary>
        public static bool Inside(float2 p, in WorldMap map)
        {
            if (!map.Plan.IsCreated) return false;
            for (int i = 0; i < map.Plan.Length; i++)
                if (map.Plan[i].Kind == PlaceKind.FrozenMassif && math.distance(p, map.Plan[i].Centre) <= map.Plan[i].Radius) return true;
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
            var site = new MassifSite { Has = true, Centre = place.Centre, Radius = place.Radius };
            int2 extent = map.Size * WorldMap.CellSize;

            // Os pontos altos do maciço (pela altura grossa do mapa) e as encostas geladas.
            var high = new NativeList<int2>(256, Allocator.Temp);
            var slopes = new NativeList<int2>(256, Allocator.Temp);
            for (int s = 0; s < MassifRules.Samples; s++)
            {
                float2 d = random.NextFloat2Direction() * math.sqrt(random.NextFloat()) * place.Radius;
                int2 p = (int2)math.floor(place.Centre + d);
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
                TerrainColumn c = TerrainGenerator.Column(p.x, p.y, ctx);
                if (c.Surface < MassifRules.CrystalFrom || c.HasWater) continue;
                if (!FaceDirection(p, c.Surface, 1, ctx, out _, out _)) continue;
                bool near = false;
                for (int k = 0; k < site.Veins.Length; k++) near |= math.distance((float2)site.Veins[k].xz, (float2)p) < 12f;
                if (near) continue;
                int size = random.NextInt(MassifRules.CrystalVeinMin, MassifRules.CrystalVeinMax + 1);
                int3 top = new int3(p.x, c.Surface - 1, p.y);
                for (int k = 0; k < size; k++) Put(ref map, top - new int3(0, k, 0), BlockIds.GlacialCrystal);
                // O maior primeiro (a mesa do troll fica junto dele).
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

            // A toca de gelo: um vão raso cavado numa face na neve eterna, com o chão de gelo.
            for (int i = 0; i < high.Length * 2 && site.Den.Equals(default(int3)); i++)
            {
                int2 p = high[random.NextInt(high.Length)];
                TerrainColumn c = TerrainGenerator.Column(p.x, p.y, ctx);
                if (c.Surface < MassifRules.DenFrom || c.HasWater) continue;
                if (!FaceDirection(p, c.Surface, 2, ctx, out int2 outward, out int floor)) continue;
                if (c.Surface - floor < 6) continue;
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
                break;
            }

            // A mesa do troll: uma laje plana perto do maior veio (ou, sem veio, no ponto mais alto achado).
            int2 anchor = site.Veins.Length > 0 ? site.Veins[0].xz : high.Length > 0 ? high[0] : (int2)place.Centre;
            for (int tries = 0; tries < 80 && site.Table.Equals(default(int3)); tries++)
            {
                int2 p = anchor + random.NextInt2(-MassifRules.TableReach, MassifRules.TableReach + 1);
                if (math.distancesq((float2)p, (float2)anchor) < 16f) continue;
                if (!Flat(p, ctx, out int surface)) continue;
                for (int z = 0; z < MassifRules.TableSide; z++)
                for (int x = 0; x < MassifRules.TableSide; x++)
                    Put(ref map, new int3(p.x + x, surface + 1, p.y + z), TableBlock);
                site.Table = new int3(p.x + 1, surface + 2, p.y + 1);
            }

            // As flores-da-neve, na encosta gelada (bioma Frio, sobre neve ou grama fria, sem água).
            int flowers = random.NextInt(MassifRules.FlowersMin, MassifRules.FlowersMax + 1);
            for (int i = 0; i < slopes.Length * 2 && site.Flowers < flowers; i++)
            {
                int2 p = slopes[random.NextInt(slopes.Length)];
                TerrainColumn c = TerrainGenerator.Column(p.x, p.y, ctx);
                if (c.Biome != Biome.Cold || c.HasWater || c.Boulder) continue;
                var at = new int3(p.x, c.Surface + 1, p.y);
                if (map.DeepProps.ContainsKey(at)) continue;
                Put(ref map, at, BlockIds.Snowflower);
                site.Flowers++;
            }
            high.Dispose();
            slopes.Dispose();
            map.Massif = site;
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
