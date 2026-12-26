using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace Hearth.Voxels.Geo
{
    /// <summary>
    /// O mundo novo no mapa que o jogo já lê (WorldMap): os blocos prontos, e as camadas grossas de 8 blocos (altura, vazão,
    /// para onde a água vai, níveis dos rios, lagos) tiradas deles, para tudo o que pergunta ao mapa e não à coluna.
    /// </summary>
    public static class GeoBridge
    {
        public static void Fill(ref WorldMap map, ulong seed, Allocator allocator)
        {
            using GeoWorld w = GeoWorld.Make(seed, map.Size.x * WorldMap.CellSize, Allocator.TempJob);
            map.Blocks = GeoBlocks.Bake(w, allocator);
            var lakes = new NativeList<Lake>(32, Allocator.TempJob);
            map.LakeAt = new NativeArray<short>(map.Height.Length, allocator);
            new CoarseJob
            {
                Size = w.Size, Coarse = map.Size.x, MinRiverFlow = map.MinRiverFlow,
                HeightOf = w.Height, WaterOf = w.Water, River = w.River, FlowOf = w.Flow, DownOf = w.Down, Line = w.Line, Blocks = map.Blocks,
                Height = map.Height, Flow = map.Flow, Downstream = map.Downstream, RiverIn = map.RiverIn, RiverOut = map.RiverOut, RiverDrop = map.RiverDrop,
                RiverNear = map.RiverNear, LakeAt = map.LakeAt, Lakes = lakes,
            }.Schedule().Complete();
            map.Lakes = new NativeArray<Lake>(lakes.AsArray(), allocator);
            lakes.Dispose();
            if (map.Plan.IsCreated) map.Plan.Dispose();
            map.Plan = new NativeArray<PlanPlace>(new[] { new PlanPlace { Centre = w.Plan.Cradle, Radius = w.Plan.CradleRadius, Kind = PlaceKind.Cradle, Sector = -1 } }, allocator);
            map.PlanAttempts = 1;
            map.PlanFailures = 0;
        }
    }

    /// <summary>As camadas de 8 blocos, das de 4.</summary>
    [BurstCompile]
    struct CoarseJob : IJob
    {
        public int Size, Coarse;
        public float MinRiverFlow;
        [ReadOnly] public NativeArray<float> HeightOf, WaterOf, River, FlowOf;
        [ReadOnly] public NativeArray<int> DownOf;
        [ReadOnly] public NativeArray<byte> Line;
        [ReadOnly] public GeoBlocks Blocks;
        public NativeArray<float> Height, Flow, RiverDrop;
        public NativeArray<int> Downstream, RiverIn, RiverOut;
        public NativeArray<byte> RiverNear;
        public NativeArray<short> LakeAt;
        public NativeList<Lake> Lakes;

        int CoarseOf(int fine) => fine % Size / 2 + fine / Size / 2 * Coarse;

        public void Execute()
        {
            for (int c = 0; c < Height.Length; c++)
            {
                int2 at = new int2(c % Coarse, c / Coarse) * 2;
                float sum = 0f;
                int main = -1, wettest = -1;
                for (int k = 0; k < 4; k++)
                {
                    int i = at.x + (k & 1) + (at.y + (k >> 1)) * Size;
                    sum += HeightOf[i];
                    if (Line[i] != 0 && River[i] > 0f && (main < 0 || FlowOf[i] > FlowOf[main])) main = i;
                    if (wettest < 0 || FlowOf[i] > FlowOf[wettest]) wettest = i;
                }
                Height[c] = WorldMap.SeaLevel + sum * 0.25f;
                RiverDrop[c] = 2f;
                RiverIn[c] = RiverOut[c] = int.MaxValue;
                // Para onde a água desta célula sai: sempre pela célula fina de mais água, e assim o caminho nunca fecha em roda.
                int go = wettest;
                for (int steps = 0; go >= 0 && CoarseOf(go) == c && steps < 16; steps++) go = DownOf[go];
                Downstream[c] = go >= 0 ? CoarseOf(go) : -1;
                if (main < 0) { Flow[c] = math.min(FlowOf[wettest] / 64f, MinRiverFlow * 0.9f); continue; }
                Flow[c] = math.max(MinRiverFlow, FlowOf[main] / 64f);
                RiverIn[c] = Level(main);
                RiverOut[c] = go >= 0 && HeightOf[go] >= 0f && Line[go] != 0 ? math.min(RiverIn[c], Level(go)) : RiverIn[c];
                if (RiverOut[c] < RiverIn[c]) RiverDrop[c] = 0.5f;
                Height[c] = math.max(WorldMap.SeaLevel, math.min(Height[c], RiverIn[c]));
            }
            // A distância até a beira do rio, dos blocos (7 é na beira, 0 a 16 dela).
            for (int c = 0; c < Height.Length; c++)
            {
                int2 middle = new int2(c % Coarse, c / Coarse) * WorldMap.CellSize + WorldMap.CellSize / 2;
                int bank = (Blocks.Cover[Blocks.Index(middle)] >> GeoBlocks.BankAt) & 7;
                RiverNear[c] = bank == 0 ? (byte)255 : (byte)math.round((7 - bank) * 16f / 7f);
                LakeAt[c] = -1;
            }
            FindLakes();
        }

        int Level(int i) => WorldMap.SeaLevel + GeoTerraces.River(WaterOf[i]);

        void FindLakes()
        {
            var seen = new NativeArray<bool>(HeightOf.Length, Allocator.Temp);
            var queue = new NativeList<int>(256, Allocator.Temp);
            for (int s = 0; s < HeightOf.Length; s++)
            {
                if (seen[s] || !Wet(s)) continue;
                queue.Clear();
                queue.Add(s);
                seen[s] = true;
                float2 sum = 0f;
                for (int head = 0; head < queue.Length; head++)
                {
                    int i = queue[head], x = i % Size, z = i / Size;
                    sum += (new float2(x, z) + 0.5f) * GeoRules.Cell;
                    for (int k = 0; k < 4; k++)
                    {
                        int ox = x + (k == 0 ? 1 : k == 1 ? -1 : 0), oz = z + (k == 2 ? 1 : k == 3 ? -1 : 0);
                        if (ox < 0 || oz < 0 || ox >= Size || oz >= Size) continue;
                        int j = ox + oz * Size;
                        if (seen[j] || !Wet(j)) continue;
                        seen[j] = true;
                        queue.Add(j);
                    }
                }
                if (Lakes.Length >= short.MaxValue) break;
                for (int k = 0; k < queue.Length; k++) LakeAt[CoarseOf(queue[k])] = (short)Lakes.Length;
                Lakes.Add(new Lake { Centre = sum / queue.Length, Radius = math.sqrt(queue.Length * GeoRules.Cell * GeoRules.Cell / math.PI), Level = Level(s) });
            }
            seen.Dispose();
            queue.Dispose();
        }

        bool Wet(int i) => HeightOf[i] >= 0f && River[i] <= 0f && WaterOf[i] > HeightOf[i];
    }
}
