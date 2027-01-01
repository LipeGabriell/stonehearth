using System.Collections.Generic;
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
        /// <summary>Preenche o mapa com o mundo da semente, a partir da tentativa dada; devolve a que ficou e quantas faltas ela tem.</summary>
        public static int Fill(ref WorldMap map, ulong seed, int first, Allocator allocator, out int lacks)
        {
            using GeoWorld w = GeoDraft.Make(seed, map.Size.x * WorldMap.CellSize, allocator, out map.Blocks, out List<string> missing, out int tries, first);
            lacks = missing.Count;
            LastTables = w.Tables.ToArray();
            // A planta, as estradas até as vilas e as trilhas que faltam até os lugares.
            List<PlanPlace> places;
            using (NativeArray<byte> seen = Walk(map.Blocks, w.Plan.Cradle))
            {
                places = GeoLayout.Lay(w, map.Blocks, seen);
                // O pântano e a floresta ancestral acabam no contorno que o jogo conhece: nem lama nem musgo fora dele.
                PlaceShape swamp = default, forest = default;
                foreach (PlanPlace q in places)
                    if (q.Kind == PlaceKind.Swamp) swamp = q.Shape;
                    else if (q.Kind == PlaceKind.AncientForest) forest = q.Shape;
                new TrimJob { Plan = w.Plan, Side = map.Blocks.Side, Swamp = swamp, Forest = forest, Cover = map.Blocks.Cover }.Schedule(map.Blocks.Cover.Length, 4096).Complete();
                var targets = new List<GeoTarget>();
                foreach (PlanPlace q in places)
                {
                    if (q.IsTown) targets.Add(new GeoTarget { At = q.Centre, Road = 1 });
                    else if (q.Kind == PlaceKind.Volcano) targets.Add(OnGround(map.Blocks, q.Shape.Toward(math.normalizesafe(w.Plan.Cradle - q.Centre), 1.05f)));
                    else if (q.Kind != PlaceKind.Cradle) targets.Add(OnGround(map.Blocks, q.Centre));
                }
                Open(w.Plan, map.Blocks, targets, seen, default);
            }
            Slopes(w.Plan, map.Blocks, default);
            var lakes = new NativeList<Lake>(32, Allocator.TempJob);
            map.LakeAt = new NativeArray<short>(map.Height.Length, allocator);
            new CoarseJob
            {
                Size = w.Size, Coarse = map.Size.x, MinRiverFlow = map.MinRiverFlow,
                HeightOf = w.Height, WaterOf = w.Water, River = w.River, FlowOf = w.Flow, DownOf = w.Down, Line = w.Line, Blocks = map.Blocks,
                Height = map.Height, Flow = map.Flow, Downstream = map.Downstream, RiverIn = map.RiverIn, RiverOut = map.RiverOut, RiverDrop = map.RiverDrop,
                RiverNear = map.RiverNear, RiverAt = map.RiverAt, LakeAt = map.LakeAt, Lakes = lakes,
            }.Schedule().Complete();
            map.Lakes = new NativeArray<Lake>(lakes.AsArray(), allocator);
            lakes.Dispose();
            if (map.Plan.IsCreated) map.Plan.Dispose();
            map.Plan = new NativeArray<PlanPlace>(places.ToArray(), allocator);
            map.PlanAttempts = tries;
            map.PlanFailures = 0;
            map.CoastSide = -1; // o mar pode estar em qualquer lado
            map.GeoPlan = w.Plan;
            return tries;
        }

        /// <summary>Os platôs do último mundo feito (para os testes e as capturas).</summary>
        public static GeoTable[] LastTables;
        /// <summary>As encostas abertas nele.</summary>
        public static int2[] LastHeaps;

        /// <summary>1 em cada coluna a que se chega a pé do berço.</summary>
        public static NativeArray<byte> Walk(in GeoBlocks blocks, float2 from)
        {
            var seen = new NativeArray<byte>(blocks.Side * blocks.Side, Allocator.TempJob);
            new ReachJob { Blocks = blocks, From = (int2)from, Seen = seen }.Schedule().Complete();
            return seen;
        }

        static void Open(in GeoPlan plan, in GeoBlocks blocks, List<GeoTarget> targets, NativeArray<byte> seen, NativeHashSet<int2> keep)
        {
            using var list = new NativeArray<GeoTarget>(targets.ToArray(), Allocator.TempJob);
            bool none = !keep.IsCreated;
            if (none) keep = new NativeHashSet<int2>(1, Allocator.TempJob);
            new RoadJob { Plan = plan, Side = blocks.Side, Ground = blocks.Ground, Water = blocks.Water, Cover = blocks.Cover, Targets = list, Seen = seen, Keep = keep }.Schedule().Complete();
            if (none) keep.Dispose();
        }

        /// <summary>Depois que os lugares ganharam o que têm dentro: trilhas até a toca, a mesa do troll, a boca do ninho do
        /// dragão, o coração e a palafita do pântano e o espírito da floresta, se a pé ainda não se chega.</summary>
        public static void Trails(ref WorldMap map)
        {
            List<GeoTarget> targets = Goals(map);
            // Uma trilha pode cortar outra: repete enquanto algum destino ficar sem caminho.
            for (int pass = 0; pass < TrailPasses && Unreached(map) > 0; pass++)
            {
                using NativeArray<byte> seen = Walk(map.Blocks, map.GeoPlan.Cradle);
                Open(map.GeoPlan, map.Blocks, targets, seen, map.DeepPropColumns);
            }
            Slopes(map.GeoPlan, map.Blocks, map.DeepPropColumns);
        }

        /// <summary>Uma encosta em cada patamar sem subida das Terras da vila (HeapJob); devolve as colunas que ficaram sem caminho.</summary>
        static int Slopes(in GeoPlan plan, in GeoBlocks blocks, NativeHashSet<int2> keep)
        {
            bool none = !keep.IsCreated;
            if (none) keep = new NativeHashSet<int2>(1, Allocator.TempJob);
            using var lost = new NativeArray<int>(1, Allocator.TempJob);
            using var heaps = new NativeList<int2>(16, Allocator.TempJob);
            using (NativeArray<byte> seen = Walk(blocks, plan.Cradle))
                new HeapJob { Plan = plan, Side = blocks.Side, Ground = blocks.Ground, Water = blocks.Water, Cover = blocks.Cover, Keep = keep, Seen = seen, Lost = lost, Heaps = heaps }.Schedule().Complete();
            if (none || LastHeaps == null) LastHeaps = heaps.AsArray().ToArray();
            if (none) keep.Dispose();
            return lost[0];
        }

        /// <summary>O acampamento orc do começo: as distâncias do estandarte em que ele se procura (CampRules: 170 blocos, nunca
        /// menos de 153), as direções em cada uma, e quantos lugares o pior estandarte tem de ter.</summary>
        public static readonly float[] CampRings = { 170f, 187f, 153f, 212.5f, 246.5f };
        public const int CampAngles = 24, CampLeast = 24;
        const int CampStep = 16;

        /// <summary>Com o estandarte em qualquer ponto das Terras da vila (um a cada CampStep blocos): quantos lugares do
        /// acampamento servem ao pior deles, em terra e de onde se chega a pé. Um ponto de onde não se sai conta zero.</summary>
        public static int CampSpots(in WorldMap map, out int2 worst)
        {
            using NativeArray<byte> seen = Walk(map.Blocks, map.GeoPlan.Cradle);
            var c = (int2)math.round(map.GeoPlan.Cradle);
            int r = (int)map.GeoPlan.CradleRadius / CampStep, least = int.MaxValue;
            worst = c;
            for (int z = -r; z <= r; z++)
            for (int x = -r; x <= r; x++)
            {
                int2 at = c + new int2(x, z) * CampStep;
                int i = map.Blocks.Index(at);
                if (math.distance((float2)at, map.GeoPlan.Cradle) > map.GeoPlan.CradleRadius || map.Blocks.Water[i] > map.Blocks.Ground[i]) continue;
                int spots = 0;
                for (int k = 0; k < CampRings.Length * CampAngles && seen[i] != 0; k++)
                {
                    float a = k % CampAngles * 2f * math.PI / CampAngles;
                    int2 p = at + (int2)math.round(new float2(math.cos(a), math.sin(a)) * CampRings[k / CampAngles]);
                    if (math.any(p < 5) || math.any(p >= map.Blocks.Side - 5)) continue;
                    int j = map.Blocks.Index(p);
                    if (seen[j] != 0 && map.Blocks.Water[j] <= map.Blocks.Ground[j]) spots++;
                }
                if (spots >= least) continue;
                least = spots;
                worst = at;
            }
            return least;
        }

        /// <summary>As colunas secas das Terras da vila de onde não se chega a pé ao resto do mundo.</summary>
        public static int Stranded(in WorldMap map)
        {
            using NativeArray<byte> seen = Walk(map.Blocks, map.GeoPlan.Cradle);
            float2 c = map.GeoPlan.Cradle;
            float r = map.GeoPlan.CradleRadius;
            int lost = 0;
            for (int z = (int)(c.y - r); z <= c.y + r; z++)
            for (int x = (int)(c.x - r); x <= c.x + r; x++)
            {
                if (math.distance(new float2(x, z) + 0.5f, c) > r) continue;
                int i = map.Blocks.Index(new int2(x, z));
                if (seen[i] == 0 && map.Blocks.Water[i] <= map.Blocks.Ground[i]) lost++;
            }
            return lost;
        }

        const int TrailPasses = 4;

        /// <summary>Os pontos a que todo mundo tem de deixar chegar a pé.</summary>
        public static List<GeoTarget> Goals(in WorldMap map)
        {
            var goals = new List<GeoTarget>();
            foreach (PlanPlace q in map.Plan) if (q.IsTown || q.Kind == PlaceKind.Desert) goals.Add(OnGround(map.Blocks, q.Centre));
            if (map.Massif.Has)
            {
                goals.Add(new GeoTarget { At = (float2)DenFoot(map.Massif) + 0.5f, Feet = map.Massif.DenMouth.y, Wide = 1, Tall = 1 });
                goals.Add(new GeoTarget { At = (float2)map.Massif.Table.xz + 0.5f, Feet = map.Massif.Table.y - 1, Wide = 2, Tall = 1 });
            }
            if (map.Volcano.Has && map.Volcano.Tunnels.Length > 0)
            {
                VolcanoTunnel nest = map.Volcano.Tunnels[0];
                goals.Add(OnGround(map.Blocks, nest.A.xz + math.normalizesafe(nest.A.xz - nest.B.xz) * (nest.Radius + 1f)));
            }
            if (map.Swamp.Exists)
            {
                goals.Add(OnGround(map.Blocks, map.Swamp.HeartCentre + new float2(0f, -4f)));
                goals.Add(OnGround(map.Blocks, (float2)Swamp.HutDoor(map.Swamp).xz + 0.5f));
            }
            if (map.Forest.Exists) goals.Add(OnGround(map.Blocks, (float2)map.Forest.Spirit.xz + 0.5f));
            return goals;
        }

        /// <summary>Um destino no chão, ou na água rasa em volta dele: chega-se a duas colunas, sem degrau maior que o passo.</summary>
        static GeoTarget OnGround(in GeoBlocks blocks, float2 at) =>
            new GeoTarget { At = at, Feet = blocks.Ground[blocks.Index((int2)at)] + 1, Wide = 2, Tall = ReachJob.CharacterScaleClimb };

        /// <summary>A coluna de onde se entra na toca, na frente da boca.</summary>
        public static int2 DenFoot(in MassifSite s) => s.DenMouth.xz + (int2)math.sign((float2)(s.DenMouth.xz - s.Den.xz));

        /// <summary>Os destinos (Goals) a que não se chega a pé.</summary>
        public static int Unreached(in WorldMap map)
        {
            int lost = 0;
            using NativeArray<byte> seen = Walk(map.Blocks, map.GeoPlan.Cradle);
            foreach (GeoTarget goal in Goals(map)) if (!goal.Reached(map.Blocks.Side, map.Blocks.Ground, seen)) lost++;
            return lost;
        }

        /// <summary>Por onde se entra no mundo de um lado: a borda, ou a primeira praia para dentro dela (quem vem de fora
        /// desembarca). Falso se dali só há mar.</summary>
        public static bool Landing(in WorldMap map, int side, float along, out float2 at)
        {
            float2 extent = (float2)map.Size * WorldMap.CellSize;
            float2 way = side switch { 0 => new float2(1f, 0f), 1 => new float2(-1f, 0f), 2 => new float2(0f, 1f), _ => new float2(0f, -1f) };
            at = side switch
            {
                0 => new float2(6f, along * extent.y),
                1 => new float2(extent.x - 7f, along * extent.y),
                2 => new float2(along * extent.x, 6f),
                _ => new float2(along * extent.x, extent.y - 7f),
            };
            for (float r = 0f; r < extent.x * 0.45f; r += 4f)
            {
                int i = map.Blocks.Index((int2)(at + way * r));
                if (map.Blocks.Ground[i] <= WorldMap.SeaLevel || map.Blocks.Water[i] > map.Blocks.Ground[i]) continue;
                at += way * r;
                return true;
            }
            return false;
        }
    }

    /// <summary>Tira de cada coluna o pântano ou a floresta que passa do contorno do lugar (com a borda irregular).</summary>
    [BurstCompile]
    struct TrimJob : IJobParallelFor
    {
        public GeoPlan Plan;
        public int Side;
        public PlaceShape Swamp, Forest;
        public NativeArray<ushort> Cover;

        const float Beyond = 6f, Ragged = 7f;

        public void Execute(int i)
        {
            GeoPlace place = GeoBlocks.PlaceOf(Cover[i]);
            if (place != GeoPlace.Swamp && place != GeoPlace.Forest) return;
            float2 p = new float2(i % Side, i / Side) + 0.5f;
            float edge = (place == GeoPlace.Swamp ? Swamp : Forest).Edge(p);
            if (edge > Beyond + Ragged * Plan.Noise(p, 26f, 2, 131f)) Cover[i] = (ushort)(Cover[i] & ~(7 << GeoBlocks.PlaceAt));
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
        public NativeArray<float2> RiverAt;
        public NativeArray<short> LakeAt;
        public NativeList<Lake> Lakes;

        int CoarseOf(int fine) => fine % Size / 2 + fine / Size / 2 * Coarse;

        struct LeastFirst : IComparer<int>
        {
            [ReadOnly] public NativeArray<float> Flow;
            public int Compare(int a, int b) { int c = Flow[a].CompareTo(Flow[b]); return c != 0 ? c : a.CompareTo(b); }
        }

        public void Execute()
        {
            var rivers = new NativeList<int>(4096, Allocator.Temp);
            var mouths = new NativeList<int>(64, Allocator.Temp);
            for (int c = 0; c < Height.Length; c++)
            {
                int2 at = new int2(c % Coarse, c / Coarse) * 2;
                float sum = 0f;
                int main = -1, wettest = -1;
                for (int k = 0; k < 4; k++)
                {
                    int i = at.x + (k & 1) + (at.y + (k >> 1)) * Size;
                    sum += HeightOf[i];
                    if (Line[i] != 0 && HeightOf[i] >= 0f && (main < 0 || FlowOf[i] > FlowOf[main])) main = i;
                    if (wettest < 0 || FlowOf[i] > FlowOf[wettest]) wettest = i;
                }
                Height[c] = WorldMap.SeaLevel + sum * 0.25f;
                RiverDrop[c] = 2f;
                RiverAt[c] = 0f;
                RiverIn[c] = RiverOut[c] = int.MaxValue;
                // Para onde a água desta célula sai: sempre pela célula fina de mais água, e assim o caminho nunca fecha em roda.
                int go = main >= 0 ? main : wettest;
                for (int steps = 0; go >= 0 && CoarseOf(go) == c && steps < 16; steps++) go = DownOf[go];
                Downstream[c] = go >= 0 && CoarseOf(go) != c ? CoarseOf(go) : main >= 0 ? Seaward(c) : -1;
                if (main < 0) { Flow[c] = math.min(FlowOf[wettest] / 64f, MinRiverFlow * 0.9f); continue; }
                Flow[c] = math.max(MinRiverFlow, FlowOf[main] / 64f);
                RiverAt[c] = Stream(c);
                RiverIn[c] = RiverOut[c] = Level(main);
                // A foz: a célula grossa em que ele entra no mar é mar.
                if (go >= 0 && HeightOf[go] < 0f) mouths.Add(CoarseOf(go));
                else if (go < 0 && Downstream[c] >= 0) mouths.Add(Downstream[c]);
                rivers.Add(c);
            }
            for (int k = 0; k < mouths.Length; k++) if (RiverIn[mouths[k]] == int.MaxValue) Height[mouths[k]] = math.min(Height[mouths[k]], WorldMap.SeaLevel - 1f);
            // Rio abaixo o nível só desce e a água só cresce, também nesta grade (da menor vazão para a maior).
            rivers.Sort(new LeastFirst { Flow = Flow });
            for (int k = 0; k < rivers.Length; k++)
            {
                int c = rivers[k], d = Downstream[c];
                if (d >= 0 && RiverIn[d] != int.MaxValue)
                {
                    if (Flow[d] > Flow[c]) RiverIn[d] = math.min(RiverIn[d], RiverIn[c]);
                    RiverOut[c] = math.min(RiverIn[c], RiverIn[d]);
                }
                if (RiverOut[c] < RiverIn[c]) RiverDrop[c] = 0.5f;
                Height[c] = math.max(WorldMap.SeaLevel, RiverIn[c]);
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

        /// <summary>A célula vizinha mais funda: o rio que acaba dentro da própria célula entra no mar por ela.</summary>
        int Seaward(int c)
        {
            int best = -1;
            float low = float.MaxValue;
            for (int k = 0; k < 4; k++)
            {
                int2 o = new int2(c % Coarse, c / Coarse) + (k == 0 ? new int2(1, 0) : k == 1 ? new int2(-1, 0) : k == 2 ? new int2(0, 1) : new int2(0, -1));
                if (math.any(o < 0) || math.any(o >= Coarse)) continue;
                float h = HeightOf[o.x * 2 + o.y * 2 * Size];
                if (h < low) { low = h; best = o.x + o.y * Coarse; }
            }
            return best;
        }

        /// <summary>A coluna de água mais perto do meio da água desta célula.</summary>
        float2 Stream(int c)
        {
            int2 corner = new int2(c % Coarse, c / Coarse) * WorldMap.CellSize;
            float2 middle = 0f, best = (float2)corner + WorldMap.CellSize * 0.5f;
            int wet = 0;
            for (int pass = 0; pass < 2; pass++)
            {
                float least = float.MaxValue;
                for (int k = 0; k < WorldMap.CellSize * WorldMap.CellSize; k++)
                {
                    int2 p = corner + new int2(k % WorldMap.CellSize, k / WorldMap.CellSize);
                    int i = Blocks.Index(p);
                    if (Blocks.Water[i] <= Blocks.Ground[i]) continue;
                    float2 at = (float2)p + 0.5f;
                    if (pass == 0) { middle += at; wet++; continue; }
                    float d = math.distancesq(at, middle / wet);
                    if (d < least) { least = d; best = at; }
                }
                if (wet == 0) break;
            }
            return best;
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
