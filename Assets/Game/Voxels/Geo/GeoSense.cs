using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace Hearth.Voxels.Geo
{
    /// <summary>
    /// O mundo novo faz sentido? As mesmas vizinhanças proibidas de WorldSense e a coerência da água, medidas na grade
    /// fina. Só mede (testes e, na escolha entre rascunhos, a nota).
    /// </summary>
    public static class GeoSense
    {
        static bool Is(GeoWorld w, int i, LandKind kind)
        {
            if (w.Biome[i] == (byte)GeoBiome.Sea) return false;
            var place = (GeoPlace)w.Place[i];
            bool dry = w.Water[i] <= w.Height[i], cone = place == GeoPlace.Volcano || place == GeoPlace.Crater || place == GeoPlace.Ash;
            return kind switch
            {
                LandKind.Cold => dry && !cone && w.Biome[i] == (byte)GeoBiome.Cold,
                LandKind.Snow => dry && !cone && w.Biome[i] == (byte)GeoBiome.Cold && w.Height[i] > SnowFrom,
                LandKind.Desert => dry && !cone && w.Biome[i] == (byte)GeoBiome.Desert && place == GeoPlace.None,
                LandKind.Volcano => cone,
                LandKind.Swamp => place == GeoPlace.Swamp,
                LandKind.AncientForest => place == GeoPlace.Forest,
                _ => place == GeoPlace.Massif,
            };
        }

        /// <summary>O menor chão plano contínuo do berço (blocos quadrados): umas três aldeias.</summary>
        public const int LeastFlat = 16000;

        /// <summary>A neve eterna começa a tantos blocos do mar (e só onde é Frio).</summary>
        public const float SnowFrom = 73f;

        /// <summary>Tudo o que está fora do lugar, uma linha por item.</summary>
        public static List<string> Problems(GeoWorld w)
        {
            var list = new List<string>();
            WorldSize size = WorldSizes.OfVoxels((int)w.Plan.Side);
            int n = w.Height.Length;
            var far = new NativeArray<float>(n, Allocator.TempJob);
            for (int b = 0; b <= (int)LandKind.Massif; b++)
            {
                bool any = false;
                for (int i = 0; i < n; i++)
                {
                    bool here = Is(w, i, (LandKind)b);
                    any |= here;
                    far[i] = here ? 0f : 1e6f;
                }
                if (!any && b != (int)LandKind.Snow) list.Add($"falta: {(LandKind)b}");
                SpreadJob.Run(far, w.Size, w.Cell);
                foreach (WorldSense.Rule rule in WorldSense.Rules)
                {
                    if ((int)rule.B != b) continue;
                    float best = 1e6f;
                    for (int i = 0; i < n; i++) if (far[i] < best && Is(w, i, rule.A)) best = far[i];
                    if (best < rule.Least(size)) list.Add($"{rule.Name}: a {best:F0} blocos (mínimo {rule.Least(size)})");
                }
            }
            int climbs = 0, lost = 0, low = 0, rivers = 0, wet = 0, dry = 0, over = 0;
            var into = new HashSet<int>();
            for (int i = 0; i < n; i++)
            {
                bool desert = Is(w, i, LandKind.Desert);
                if (desert) dry++;
                if (w.Line[i] == 0) continue;
                int d = w.Down[i];
                bool sea = d >= 0 && w.Biome[d] == (byte)GeoBiome.Sea;
                if (d < 0 || (!sea && w.Line[d] == 0)) lost++;
                else if (!sea && w.Water[d] > w.Water[i] + 0.01f) climbs++;
                if (w.Line[i] == 2) { rivers++; if (w.Water[i] < 10f && w.River[i] > 0f) low++; }
                var place = (GeoPlace)w.Place[i];
                if (place == GeoPlace.Crater || (place == GeoPlace.Volcano && d >= 0 && w.Place[d] == (byte)GeoPlace.Crater)) over++;
            }
            for (int i = 0; i < n; i++) far[i] = w.Biome[i] != (byte)GeoBiome.Sea && w.Water[i] > w.Height[i] ? 0f : 1e6f;
            SpreadJob.Run(far, w.Size, w.Cell);
            for (int i = 0; i < n; i++) if (far[i] < SenseRules.DesertWater && Is(w, i, LandKind.Desert)) wet++;
            int lakes = 0;
            for (int i = 0; i < n; i++) if (w.Biome[i] != (byte)GeoBiome.Sea && w.Water[i] > w.Height[i] && w.River[i] <= 0f) lakes++;
            if (lakes * 100 > n * 2) list.Add($"lagos demais (% do mundo): {lakes * 100 / n}");
            int loose = 0;
            for (int i = 0; i < n; i++)
            {
                if (w.River[i] <= 0f || w.Biome[i] == (byte)GeoBiome.Sea) continue;
                // Água de rio sem a linha de um rio a menos da largura dele: um pedaço solto.
                int x = i % w.Size, z = i / w.Size, r = (int)math.ceil(w.River[i] / w.Cell) + 1;
                bool near = false;
                for (int dz = -r; dz <= r && !near; dz++)
                    for (int dx = -r; dx <= r && !near; dx++)
                        near = x + dx >= 0 && z + dz >= 0 && x + dx < w.Size && z + dz < w.Size && w.Line[i + dx + dz * w.Size] != 0;
                if (!near) loose++;
            }
            if (loose > 0) list.Add($"rio solto: {loose}");
            if (climbs > 0) list.Add($"trechos de rio que sobem: {climbs}");
            if (lost > 0) list.Add($"rios sem foz: {lost}");
            if (low > 0) list.Add($"nascentes em terra baixa: {low}");
            if (over > 0) list.Add($"rio na cratera: {over}");
            if (rivers < 3) list.Add($"rios de menos: {rivers}");
            if (dry > 0 && wet * 100 / dry > 5) list.Add($"deserto na beira da água (%): {wet * 100 / dry}");
            if (dry * w.Cell * w.Cell < 30000f) list.Add($"deserto pequeno: {dry * w.Cell * w.Cell:F0}");
            int middle = (int)(w.Plan.Cradle.x / w.Cell) + (int)(w.Plan.Cradle.y / w.Cell) * w.Size;
            if (w.Biome[middle] == (byte)GeoBiome.Sea) list.Add("meio do berço no mar");
            Home home = Cradle(w);
            if (home.Flat < LeastFlat) list.Add($"berço com pouco chão plano: {home.Flat}");
            if (home.Landmark < 10f) list.Add($"berço sem marco: {home.Landmark:F0}");
            if (home.Gates < 1 || home.Gates > 5) list.Add($"berço com {home.Gates} entradas");
            if (home.Water > math.max(150f, w.Plan.CradleRadius * 0.5f)) list.Add($"água longe do berço: {home.Water:F0}");
            far.Dispose();
            return list;
        }

        // ------------------------------------------------------------------ o berço

        /// <summary>O berço, para jogar: o maior chão plano contínuo, as entradas entre as colinas, quanto dele é mata e
        /// a água mais perto do meio.</summary>
        public struct Home
        {
            /// <summary>Blocos quadrados do maior chão plano contínuo.</summary>
            public int Flat;
            /// <summary>Quantas passagens largas há entre as colinas em volta, e a parte da volta que é aberta (%).</summary>
            public int Gates, Open;
            public int Woods, Rock, Relief;
            public float Water;
            /// <summary>Quanto o marco se ergue acima do meio do berço.</summary>
            public float Landmark;

            public override string ToString() =>
                $"plano {Flat} blocos², {Gates} entradas ({Open}% da volta), mata {Woods}%, pedra {Rock}%, relevo {Relief} blocos, água a {Water:F0}, marco {Landmark:F0}";
        }

        /// <summary>A subida que já não é passagem, e a largura de uma (em graus da volta).</summary>
        const float GateRise = 9f;
        const int GateLeast = 12, GateWall = 9;

        public static Home Cradle(GeoWorld w)
        {
            var home = new Home { Water = 9999f };
            float2 c = w.Plan.Cradle;
            float radius = w.Plan.CradleRadius;
            int reach = (int)(radius / w.Cell);
            int2 m = (int2)(c / w.Cell);
            int Id(int x, int z) => math.clamp(x, 0, w.Size - 1) + math.clamp(z, 0, w.Size - 1) * w.Size;
            float ground = 0f;
            int all = 0, woods = 0, rock = 0;
            float low = float.MaxValue, high = 0f;
            for (int z = -reach; z <= reach; z++)
            for (int x = -reach; x <= reach; x++)
            {
                if (x * x + z * z > reach * reach) continue;
                int i = Id(m.x + x, m.y + z);
                if (w.Biome[i] == (byte)GeoBiome.Sea) continue;
                all++;
                ground += w.Height[i];
                low = math.min(low, w.Height[i]);
                if (math.distance(w.Centre(i), w.Plan.Landmark) > 60f) high = math.max(high, w.Height[i]);
                if (w.Woods[i] > 90) woods++;
                if (w.Rock[i] > 128) rock++;
                if (w.Water[i] > w.Height[i]) home.Water = math.min(home.Water, math.length(new float2(x, z)) * w.Cell);
            }
            if (all == 0) return home;
            ground /= all;
            home.Woods = woods * 100 / all;
            home.Rock = rock * 100 / all;
            home.Relief = (int)(high - low);

            // O maior chão plano contínuo: dá para ir de um ponto a outro com quase nada de subida, sem água.
            var seen = new HashSet<int>();
            var queue = new Queue<int>();
            for (int z = -reach; z <= reach; z++)
            for (int x = -reach; x <= reach; x++)
            {
                int s = Id(m.x + x, m.y + z);
                if (x * x + z * z > reach * reach || !Flat(w, s) || !seen.Add(s)) continue;
                queue.Enqueue(s);
                int area = 0;
                while (queue.Count > 0)
                {
                    int i = queue.Dequeue(), ix = i % w.Size, iz = i / w.Size;
                    area++;
                    for (int k = 0; k < 4; k++)
                    {
                        int ox = ix + (k == 0 ? 1 : k == 1 ? -1 : 0), oz = iz + (k == 2 ? 1 : k == 3 ? -1 : 0);
                        if (math.lengthsq(new float2(ox - m.x, oz - m.y)) > reach * reach || ox < 1 || oz < 1 || ox >= w.Size - 1 || oz >= w.Size - 1) continue;
                        int j = ox + oz * w.Size;
                        if (Flat(w, j) && seen.Add(j)) queue.Enqueue(j);
                    }
                }
                home.Flat = math.max(home.Flat, (int)(area * w.Cell * w.Cell));
            }

            // As entradas: em cada grau da volta, a maior altura no caminho de fora para dentro.
            var open = new bool[360];
            for (int a = 0; a < 360; a++)
            {
                float2 way = new float2(math.cos(math.radians(a)), math.sin(math.radians(a)));
                float top = 0f;
                for (float t = 0.6f; t <= 1.45f; t += 0.02f)
                {
                    float2 p = (c + way * radius * t) / w.Cell;
                    int i = Id((int)p.x, (int)p.y);
                    top = math.max(top, w.Biome[i] == (byte)GeoBiome.Sea ? ground + GateRise * 2f : w.Height[i]); // o mar também fecha
                }
                open[a] = top < ground + GateRise;
            }
            // Um morrinho no meio de uma passagem não faz dela duas.
            for (int a = 0; a < 360; a++)
            {
                if (open[a] || !open[(a + 359) % 360]) continue;
                int wall = 0;
                while (wall < GateWall && !open[(a + wall) % 360]) wall++;
                if (wall < GateWall) for (int k = 0; k < wall; k++) open[(a + k) % 360] = true;
            }
            int start = System.Array.IndexOf(open, false);
            if (start < 0) { home.Gates = 1; home.Open = 100; }
            else
                for (int k = 1, run = 0; k <= 360; k++)
                {
                    if (open[(start + k) % 360]) { run++; home.Open++; continue; }
                    if (run >= GateLeast) home.Gates++;
                    run = 0;
                }
            home.Open = home.Open * 100 / 360;
            home.Landmark = w.Height[Id((int)(w.Plan.Landmark.x / w.Cell), (int)(w.Plan.Landmark.y / w.Cell))] - ground;
            return home;
        }

        static bool Flat(GeoWorld w, int i)
        {
            int x = i % w.Size, z = i / w.Size;
            if (x < 1 || z < 1 || x >= w.Size - 1 || z >= w.Size - 1 || w.Biome[i] == (byte)GeoBiome.Sea || w.Water[i] > w.Height[i]) return false;
            float2 g = new float2(w.Height[i + 1] - w.Height[i - 1], w.Height[i + w.Size] - w.Height[i - w.Size]) / (2f * w.Cell);
            return math.length(g) < 0.075f;
        }

        // ------------------------------------------------------------------ em blocos

        /// <summary>O que está errado no mundo já em blocos: água que vazaria (um vizinho mais baixo que ela, seco), rio que
        /// sobe e colunas em pé sozinhas; e as contas dele.</summary>
        public static List<string> Problems(in GeoBlocks b, out string counts)
        {
            using var found = new NativeArray<int>(8, Allocator.TempJob);
            new BlockCheckJob { Side = b.Side, Ground = b.Ground, Water = b.Water, Cover = b.Cover, Found = found }.Schedule().Complete();
            int leaks = found[0], spikes = found[1], falls = found[2], rapids = found[3], fords = found[4], walk = found[5], pairs = found[6], flat = found[7];
            counts = $"plano {100f * flat / math.max(1, pairs):F1}%, degrau a pé {100f * walk / math.max(1, pairs):F1}%, corredeira {rapids}, cachoeira {falls}, vau {fords}";
            var list = new List<string>();
            if (leaks > 0) list.Add($"água vazando: {leaks}");
            if (spikes > 40) list.Add($"colunas soltas: {spikes}");
            return list;
        }

        /// <summary>O que o relevo garante, nos blocos: a grande queda perto do berço (e quantas há), e um platô com subida.</summary>
        public struct Relief
        {
            /// <summary>Quedas de 10 blocos ou mais, com 5 de largura; a mais perto do berço (em raios dele), a altura e a
            /// largura dela; e se se chega a pé ao pé dela.</summary>
            public int Falls, Drop, Width;
            public float Near;
            public bool Walk;
            /// <summary>Platôs, os que têm subida a pé, os do berço com subida, e o topo do maior (blocos quadrados).</summary>
            public int Tables, Climbed, HomeTables, Top;
            /// <summary>Platôs de dois andares perto do berço, com subida a pé até o segundo.</summary>
            public int HomeTall;
            /// <summary>A parte da terra a que se chega a pé (%).</summary>
            public int Walked;

            public override string ToString() =>
                $"{Falls} quedas (a {Near:F1} raios, {Drop} de altura, {Width} de largura{(Walk ? "" : ", sem caminho")}), {Climbed} de {Tables} platôs com subida ({HomeTables} no berço, {HomeTall} de dois andares, topo de até {Top}), a pé {Walked}% da terra";
        }

        public const int FallDrop = 10, FallWidth = 5;
        /// <summary>A grande queda fica no máximo a tantos raios do meio do berço; e a parte da terra (%) a que se chega a pé.</summary>
        public const float FallNear = 1.8f;
        public const int WalkedLeast = 90;

        /// <summary>Quem quer ver platô por platô (bancada).</summary>
        public static System.Action<string> Note;

        public static Relief Measure(GeoWorld w, in GeoBlocks b)
        {
            var r = new Relief { Near = 99f };
            var seen = new NativeArray<byte>(b.Side * b.Side, Allocator.TempJob);
            new ReachJob { Blocks = b, From = (int2)w.Plan.Cradle, Seen = seen }.Schedule().Complete();
            using var found = new NativeArray<int>(2 + w.Tables.Length * TableCheckJob.Fields, Allocator.TempJob);
            new TableCheckJob { Plan = w.Plan, Side = b.Side, Ground = b.Ground, Water = b.Water, Seen = seen, Tables = w.Tables, Found = found }.Schedule().Complete();
            r.Walked = (int)(found[1] * 100L / math.max(1, found[0]));
            for (int t = 0; t < w.Tables.Length; t++)
            {
                GeoTable table = w.Tables[t];
                int at = 2 + t * TableCheckJob.Fields, up = found[at], high = found[at + 1], width = found[at + 2], drop = found[at + 3];
                float far = math.distance(table.At, w.Plan.Cradle) / w.Plan.CradleRadius;
                if (table.Kind == GeoTable.Falls)
                {
                    if (width < FallWidth) continue;
                    r.Falls++;
                    far = math.distance(table.Fall, w.Plan.Cradle) / w.Plan.CradleRadius;
                    if (far < r.Near) { r.Near = far; r.Drop = drop; r.Width = width; r.Walk = found[at + 4] != 0; }
                }
                r.Tables++;
                Note?.Invoke($"{table.Kind} a {far:F1} raios {table.Radii} +{table.Extra}: {up} em cima, {high} no segundo");
                if (up < 400 || (table.Extra > 0 && high < 200)) continue;
                r.Climbed++;
                r.Top = math.max(r.Top, up);
                if (far < 1.4f && table.Kind == GeoTable.Green) r.HomeTables++;
                if (far < 1.65f && table.Extra > 0) r.HomeTall++;
            }
            seen.Dispose();
            return r;
        }

        // ------------------------------------------------------------------ um mundo e outro

        /// <summary>O quanto dois mundos do mesmo tamanho se parecem (0 a 1) no melhor dos oito giros e espelhos: a parte do
        /// mapa com o mesmo bioma (metade) e a semelhança do relevo (metade).</summary>
        public static float Likeness(GeoWorld a, GeoWorld b)
        {
            const int N = 32;
            float[] ha = Small(a, out int[] ba), hb = Small(b, out int[] bb);
            float best = 0f;
            for (int turn = 0; turn < 8; turn++)
            {
                int same = 0;
                float ab = 0f, aa = 0f, bbs = 0f, ma = 0f, mb = 0f;
                for (int i = 0; i < N * N; i++) { ma += ha[i]; mb += hb[i]; }
                ma /= N * N; mb /= N * N;
                for (int z = 0; z < N; z++)
                for (int x = 0; x < N; x++)
                {
                    int u = (turn & 1) == 0 ? x : N - 1 - x, v = (turn & 2) == 0 ? z : N - 1 - z;
                    if ((turn & 4) != 0) (u, v) = (v, u);
                    int i = x + z * N, j = u + v * N;
                    if (ba[i] == bb[j]) same++;
                    float da = ha[i] - ma, db = hb[j] - mb;
                    ab += da * db; aa += da * da; bbs += db * db;
                }
                best = math.max(best, 0.5f * same / (N * N) + 0.5f * math.max(0f, ab / math.sqrt(math.max(aa * bbs, 1e-6f))));
            }
            return best;

            float[] Small(GeoWorld w, out int[] kind)
            {
                var h = new float[N * N];
                kind = new int[N * N];
                int per = w.Size / N;
                for (int z = 0; z < N; z++)
                for (int x = 0; x < N; x++)
                {
                    float sum = 0f;
                    int k = 0;
                    var votes = new int[4];
                    for (int dz = per / 4; dz < per; dz += per / 2) for (int dx = per / 4; dx < per; dx += per / 2)
                    {
                        int i = x * per + dx + (z * per + dz) * w.Size;
                        sum += math.max(-6f, w.Height[i]);
                        votes[w.Biome[i]]++;
                        k++;
                    }
                    h[x + z * N] = sum / k;
                    int top = 0;
                    for (int t = 1; t < 4; t++) if (votes[t] > votes[top]) top = t;
                    kind[x + z * N] = top;
                }
                return h;
            }
        }
    }

    /// <summary>A distância até o zero mais perto, para quem está fora de um trabalho.</summary>
    [BurstCompile]
    struct SpreadJob : IJob
    {
        public NativeArray<float> Far;
        public int Size;
        public float Cell;

        public void Execute() => ClimateJob.Spread(Far, Size, Cell);

        public static void Run(NativeArray<float> far, int size, float cell) => new SpreadJob { Far = far, Size = size, Cell = cell }.Schedule().Complete();
    }

    /// <summary>A conta dos blocos (GeoSense.Problems): vazamentos, colunas soltas, quedas, corredeiras, vaus e o quanto é plano.</summary>
    [BurstCompile]
    struct BlockCheckJob : IJob
    {
        public int Side;
        [ReadOnly] public NativeArray<short> Ground, Water;
        [ReadOnly] public NativeArray<ushort> Cover;
        public NativeArray<int> Found;

        public void Execute()
        {
            int leaks = 0, spikes = 0, falls = 0, rapids = 0, fords = 0, walk = 0, pairs = 0, flat = 0;
            for (int z = 1; z < Side - 1; z++)
            for (int x = 1; x < Side - 1; x++)
            {
                int i = x + z * Side, g = Ground[i], w = Water[i];
                bool wet = w > g;
                if ((Cover[i] & GeoBlocks.Ford) != 0) fords++;
                int lower = 0;
                for (int k = 0; k < 4; k++)
                {
                    int j = k == 0 ? i + 1 : k == 1 ? i - 1 : k == 2 ? i + Side : i - Side;
                    int og = Ground[j], ow = Water[j], top = math.max(og, ow);
                    if (wet)
                    {
                        if (ow > og) { if (k % 2 == 0 && ow != w) { if (math.abs(ow - w) == 1) rapids++; else falls++; } }
                        else if (og < w) leaks++;
                    }
                    else if (ow <= og)
                    {
                        if (g - og > 2) lower++;
                        if (k % 2 == 0) { pairs++; if (g == og) flat++; else if (math.abs(g - og) <= 2) walk++; }
                    }
                }
                if (!wet && lower == 4 && (Cover[i] & GeoBlocks.Stone) == 0) spikes++;
            }
            Found[0] = leaks; Found[1] = spikes; Found[2] = falls; Found[3] = rapids; Found[4] = fords; Found[5] = walk; Found[6] = pairs; Found[7] = flat;
        }
    }

    /// <summary>A conta dos platôs e das quedas (GeoSense.Measure): a terra e a parte alcançada e, por platô, as colunas
    /// alcançadas em cima e no segundo andar, a largura e a altura da queda, e se se chega ao pé dela.</summary>
    [BurstCompile]
    struct TableCheckJob : IJob
    {
        public const int Fields = 5;

        public GeoPlan Plan;
        public int Side;
        [ReadOnly] public NativeArray<short> Ground, Water;
        [ReadOnly] public NativeArray<byte> Seen;
        [ReadOnly] public NativeArray<GeoTable> Tables;
        public NativeArray<int> Found;

        public void Execute()
        {
            int land = 0, got = 0;
            for (int i = 0; i < Seen.Length; i++) if (Ground[i] >= WorldMap.SeaLevel) { land++; got += Seen[i]; }
            Found[0] = land;
            Found[1] = got;
            for (int t = 0; t < Tables.Length; t++)
            {
                GeoTable table = Tables[t];
                int into = 2 + t * Fields, up = 0, high = 0;
                var at = (int2)table.At;
                int reach = (int)(math.cmax(table.Radii) * 1.3f);
                for (int z = -reach; z <= reach; z++)
                for (int x = -reach; x <= reach; x++)
                {
                    int2 p = at + new int2(x, z);
                    if (math.any(p < 0) || math.any(p >= Side)) continue;
                    int i = p.x + p.y * Side, level = Ground[i] - WorldMap.SeaLevel;
                    if (Seen[i] == 0) continue;
                    if (table.Extra > 0 && level == table.Top + table.Extra) high++;
                    if (level == table.Top && table.Depth(Plan, (float2)p + 0.5f) > 0f) up++;
                }
                Found[into] = up;
                Found[into + 1] = high;
                if (table.Kind != GeoTable.Falls) continue;
                int width = 0, drop = 0, walk = 0;
                var c = (int2)table.Fall;
                for (int z = -26; z <= 26; z++)
                for (int x = -26; x <= 26; x++)
                {
                    int2 p = c + new int2(x, z);
                    if (math.any(p < 1) || math.any(p >= Side - 1)) continue;
                    int i = p.x + p.y * Side, most = 0;
                    if (Seen[i] != 0 && Ground[i] - WorldMap.SeaLevel <= table.Foot + 2) walk = 1;
                    if (Water[i] <= Ground[i]) continue;
                    for (int k = 0; k < 4; k++)
                    {
                        int j = k == 0 ? i + 1 : k == 1 ? i - 1 : k == 2 ? i + Side : i - Side;
                        if (Water[j] > Ground[j]) most = math.max(most, Water[i] - Water[j]);
                    }
                    if (most >= GeoSense.FallDrop) { width++; drop = math.max(drop, most); }
                }
                Found[into + 2] = width;
                Found[into + 3] = drop;
                Found[into + 4] = walk;
            }
        }
    }
}
