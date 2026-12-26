using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace Hearth.Voxels.Geo
{
    /// <summary>
    /// Um platô: um pedaço de terra coberto por rocha dura, que a água não gastou. Topo plano, parede em volta e uma ou
    /// duas subidas a pé. O das cachoeiras tem um rio em cima, que cai na frente dele.
    /// </summary>
    public struct GeoTable
    {
        public const byte Green = 0, Desert = 1, Falls = 2;
        public byte Kind;
        public float2 At, Radii;
        /// <summary>O eixo comprido; nas cachoeiras, para onde o rio corre.</summary>
        public float2 Way;
        /// <summary>A altura do topo, e a do rio no pé da queda (blocos acima do mar).</summary>
        public int Top, Foot;
        /// <summary>As direções das subidas, a partir do meio (zero: não há).</summary>
        public float2 RampA, RampB;
        /// <summary>O segundo andar: quanto ele sobe acima do topo (0: não há), e a direção da subida até ele.</summary>
        public int Extra;
        public float2 RampUp;
        /// <summary>A última célula do rio em cima dele.</summary>
        public int Mouth;
        /// <summary>Onde a água cai, e para onde ela segue.</summary>
        public float2 Fall, FallWay;
        public float Salt;

        /// <summary>Quantos blocos o ponto está para dentro da borda (negativo: fora). A borda anda em pontas e reentrâncias.</summary>
        public float Depth(in GeoPlan plan, float2 p)
        {
            float least = math.cmin(Radii), sway = Kind == Falls ? 0.13f : 0.34f;
            float2 d = p - At + plan.Warp(p, 34f + least * 0.7f, least * sway, 2, 101f + Salt) + plan.Warp(p, 21f, 3.2f, 1, 104f + Salt);
            float2 q = new float2(math.dot(d, Way), math.dot(d, new float2(-Way.y, Way.x)));
            if (Kind == Falls) return Lobe(q, Radii, 5f);
            // Dois lobos fora de esquadro: um comprido e um menor saindo dele, nunca um disco.
            float turn = 0.5f + 0.9f * math.frac(Salt * 0.37f);
            float2 o = q - new float2(Radii.x * (math.frac(Salt * 0.61f) < 0.5f ? 0.5f : -0.5f), Radii.y * 0.62f);
            float2 r = new float2(o.x * math.cos(turn) + o.y * math.sin(turn), o.y * math.cos(turn) - o.x * math.sin(turn));
            return math.max(Lobe(q, new float2(Radii.x, Radii.y * 0.74f), 2.6f), Lobe(r, new float2(Radii.y * 0.95f, Radii.y * 0.5f), 2.6f));
        }

        static float Lobe(float2 d, float2 radii, float power)
        {
            float2 q = math.abs(d) / radii;
            float s = math.pow(math.pow(q.x, power) + math.pow(q.y, power), 1f / power);
            return s < 1e-3f ? math.cmin(radii) : (1f - s) * math.length(d) / s;
        }

        /// <summary>Quantos blocos o ponto está para dentro da borda do segundo andar. Do lado da subida sobra uma varanda larga;
        /// do outro, os dois paredões ficam quase juntos e se veem de longe.</summary>
        public float Upper(float2 p, float depth)
        {
            if (Extra == 0) return -100f;
            float2 d = p - At;
            float lean = math.dot(math.normalizesafe(d), RampUp);
            return depth - math.max(5f, math.cmin(Radii) * (0.32f + 0.3f * lean));
        }

        /// <summary>O chão em cima do platô: o topo, a subida ou o segundo andar.</summary>
        public int Floor(float2 p, float depth)
        {
            if (Extra == 0) return Top;
            float up = Upper(p, depth);
            if (up > 0f) return Top + Extra;
            float2 d = p - At;
            bool on = math.dot(d, RampUp) > 0f && math.abs(d.x * RampUp.y - d.y * RampUp.x) < RampHalf;
            return on ? math.max(Top, Top + Extra - 2 * ((int)math.floor(-up / RampTread) + 1)) : Top;
        }

        /// <summary>Metade da largura de uma subida, e o fundo de cada degrau de dois blocos.</summary>
        const float RampHalf = 7f, RampTread = 3f;

        /// <summary>A altura da subida num ponto fora do platô (menor que 0: não passa ali).</summary>
        public int Ramp(float2 p, float depth)
        {
            if (depth > 0f || depth < -60f) return -1;
            float2 d = p - At;
            bool on = false;
            if (math.any(RampA != 0f)) on |= math.dot(d, RampA) > 0f && math.abs(d.x * RampA.y - d.y * RampA.x) < RampHalf;
            if (math.any(RampB != 0f)) on |= math.dot(d, RampB) > 0f && math.abs(d.x * RampB.y - d.y * RampB.x) < RampHalf;
            return on ? Top - 2 * ((int)math.floor(-depth / RampTread) + 1) : -1;
        }

        public bool Near(float2 p, float reach) => math.all(math.abs(p - At) < math.length(Radii) * 1.3f + reach);
    }

    /// <summary>
    /// Escolhe os platôs no relevo já erodido e ergue a terra deles, antes do traçado final da água: primeiro os das
    /// cachoeiras (um trecho de rio que desce depressa passa a descer de uma vez só, na frente do platô), depois os do
    /// berço, os da planície e as mesas do deserto, onde não corre rio.
    /// </summary>
    [BurstCompile]
    struct TableJob : IJob
    {
        public GeoPlan Plan;
        public int Size;
        public float Cell, Channel;
        public NativeArray<float> Height;
        public NativeArray<byte> Basin, Table;
        /// <summary>O chão de antes dos platôs.</summary>
        public NativeArray<float> Bare;
        [ReadOnly] public NativeArray<float> Filled, Flow, Rain;
        [ReadOnly] public NativeArray<int> Down;
        public NativeList<GeoTable> Tables;

        /// <summary>A altura de uma grande queda.</summary>
        public const int FallLeast = 10, FallMost = 22;
        /// <summary>Quanto o platô passa para trás do ponto em que o rio já corre na altura do topo.</summary>
        const float Behind = 24f;
        /// <summary>Em Basin: aqui corre rio, tenha a água que tiver (o leito em cima do platô das quedas).</summary>
        public const byte Spring = 2;

        public void Execute()
        {
            Bare.CopyFrom(Height);
            var random = Random.CreateFromIndex(Plan.Seed ^ 0x7AB1Eu);
            var up = new NativeArray<int>(Height.Length, Allocator.Temp);
            for (int i = 0; i < up.Length; i++) up[i] = -1;
            for (int i = 0; i < up.Length; i++)
            {
                int d = Down[i];
                if (d >= 0 && Height[i] >= 0f && (up[d] < 0 || Flow[i] > Flow[up[d]])) up[d] = i;
            }
            // Com um rio que já vem de longe; se não há, com um riacho que nasce no alto.
            HomeStream(up);
            // Cada pedido que falha aceita uma queda mais baixa, um riacho menor ou um lugar um pouco mais longe.
            if (!Fall(up, true, 420f, 16, 1f, 1.45f) && !Fall(up, true, 420f, 16, 0.35f, 1.45f) && !Fall(up, true, 460f, 12, 0.35f, 1.6f)
                && !Fall(up, true, 460f, FallLeast, 0.3f, 1.75f) && !Fall(up, true, 640f, FallLeast, 0.12f, 1.75f)) Fall(up, true, 640f, FallLeast, 0.2f, 2.6f);
            Fall(up, false, 460f, 14, 1f, 99f);

            float scale = Plan.Side <= 1536f ? 0f : Plan.Side <= 2304f ? 1f : 2f;
            // Perto do miolo, um ou dois de dois andares, com os paredões voltados para a vila; depois os de um.
            Place(ref random, GeoTable.Green, 1 + (int)math.min(1f, scale), true, true);
            Place(ref random, GeoTable.Green, 1, true, false);
            Place(ref random, GeoTable.Green, 2 + (int)(scale * 2f), false, true);
            Place(ref random, GeoTable.Green, 3 + (int)(scale * 3f), false, false);
            Place(ref random, GeoTable.Desert, 1 + (int)scale, false, true);
            Place(ref random, GeoTable.Desert, 2 + (int)(scale * 1.5f), false, false);
        }

        float2 At(int i) => (new float2(i % Size, i / Size) + 0.5f) * Cell;

        /// <summary>Quanto do meio do berço um rio passa, no máximo; e a altura de onde ele tem de vir.</summary>
        const float StreamNear = 165f, StreamFrom = 15f;

        /// <summary>O riacho da vila: se nenhum rio passa perto do meio do berço, o curso de água mais cheio dali vira rio desde
        /// a encosta em que nasce.</summary>
        void HomeStream(NativeArray<int> up)
        {
            int most = -1;
            for (int i = 0; i < Height.Length; i++)
            {
                if (Height[i] < 1f || Down[i] < 0 || math.distance(At(i), Plan.Cradle) > StreamNear * 0.9f) continue;
                if (most < 0 || Flow[i] > Flow[most]) most = i;
            }
            if (most < 0 || Flow[most] >= Channel * 0.35f) return;
            int source = most;
            while (up[source] >= 0 && Height[source] < StreamFrom) source = up[source];
            if (Height[source] < StreamFrom) return;
            for (int i = source; i >= 0 && Height[i] >= 0f && Flow[i] < Channel * 2f; i = Down[i]) Basin[i] = Basin[i] == 0 ? Spring : Basin[i];
        }

        // ------------------------------------------------------------------ as cachoeiras

        bool Fall(NativeArray<int> up, bool home, float longest, int least, float water, float farthest)
        {
            var best = new GeoTable();
            float score = float.MaxValue;
            int source = -1;
            for (int f = 0; f < Height.Length; f++)
            {
                if (Height[f] < 1f || Down[f] < 0 || Height[Down[f]] < 0f) continue;
                float2 at = At(f);
                float far = math.distance(at, Plan.Cradle) / Plan.CradleRadius;
                if (home ? far < 0.72f || far > farthest || Flow[f] < Channel * water : far < 1.8f || Flow[f] < Channel * water) continue;
                if (Plan.Parched(at, Rain[f]) > 0.1f || math.distance(at, Plan.Volcano) < GeoRules.ConeRadius * 2f) continue;
                int low = GeoTerraces.River(Filled[f]), u = f;
                float path = 0f;
                for (int k = 0; k < 160 && path < longest * 1.5f; k++)
                {
                    int next = up[u];
                    if (next < 0 || Basin[next] == 1 || Table[next] != 0) break;
                    path += math.distance(At(u), At(next));
                    u = next;
                    int top = GeoTerraces.River(Filled[u]), drop = top - low;
                    if (drop > FallMost) break;
                    float2 back = At(u);
                    float chord = math.distance(back, at);
                    if (drop < least || chord < 40f || chord > longest || Flow[u] < Channel * water * 0.9f) continue;
                    float value = chord / longest + (home ? math.abs(far - 1.05f) * 1.2f : math.abs(far - 3f) * 0.05f) - drop * 0.05f - math.min(1.2f, Flow[f] / Channel * 0.12f);
                    if (value >= score) continue;
                    float2 way = (at - back) / chord;
                    var t = new GeoTable
                    {
                        Kind = GeoTable.Falls, At = (at + back) * 0.5f - way * Behind * 0.5f, Way = way, Radii = new float2((chord + Behind) * 0.5f + 3f, math.clamp(chord * 0.4f, 46f, 84f)), Top = top, Foot = low, Mouth = f, Salt = (f % 31) * 0.7f,
                    };
                    if (!Fits(t, up, f, u)) continue;
                    score = value;
                    best = t;
                    source = u;
                }
            }
            if (score == float.MaxValue) return false;
            Raise(ref best, up, source);
            return true;
        }

        /// <summary>O rio fica em cima do platô do começo ao fim, e o platô não invade o que já tem dono.</summary>
        bool Fits(in GeoTable t, NativeArray<int> up, int f, int u)
        {
            float2 across = new float2(-t.Way.y, t.Way.x);
            // Rente à borda a água cairia antes da frente: só os últimos passos podem estar perto dela.
            for (int k = 0; t.Depth(Plan, At(Down[f])) > 0f; k++)
            {
                f = Down[f];
                if (k > 12 || Down[f] < 0) return false;
            }
            for (int i = f, k = 0; ; i = up[i], k++)
            {
                if (up[i] < 0 && i != u) return false;
                if (k > 3 && t.Depth(Plan, At(i)) < 9f) return false;
                if (i == u) break;
            }
            for (int e = -2; e <= 2; e++)
            for (int s = -4; s <= 4; s++)
            {
                float2 p = t.At + t.Way * t.Radii.x * s * 0.25f + across * t.Radii.y * e * 0.5f;
                if (!Free(p, t.Radii.y * 0.2f)) return false;
                if (math.distance(p, Plan.Cradle) < Plan.CradleRadius * 0.58f) return false;
                // Na frente, a terra dos dois lados é mais baixa que o topo: a queda aparece.
                if (s >= 3 && Read(p) > t.Top - 3f) return false;
                // Nem outro rio grande por baixo.
                if (math.abs(e) == 2 && FlowAt(p) > Channel) return false;
            }
            return true;
        }

        // ------------------------------------------------------------------ os outros

        void Place(ref Random random, byte kind, int wanted, bool home, bool tall)
        {
            for (int tries = 0; tries < 9000 && wanted > 0; tries++)
            {
                float2 at = home
                    ? Plan.Cradle + math.normalizesafe(random.NextFloat2(-1f, 1f), new float2(1f, 0f)) * Plan.CradleRadius * (tall ? random.NextFloat(0.56f, 1.5f) : random.NextFloat(0.62f, 1.08f))
                    : random.NextFloat2(Plan.Side * 0.05f, Plan.Side * 0.95f);
                bool hot = Plan.Temperature(at) > 0.66f && Plan.Parched(at, RainAt(at)) > 0.4f;
                if (hot != (kind == GeoTable.Desert) || Plan.Temperature(at) < 0.36f) continue;
                if (!home && math.distance(at, Plan.Cradle) < Plan.CradleRadius * 1.3f) continue;
                // Cada tentativa que falha pede um platô um pouco menor.
                float ease = 1f - (tall ? 0.36f : 0.5f) * math.saturate(tries / 6000f);
                float big = (home ? random.NextFloat(44f, 62f) : kind == GeoTable.Desert ? random.NextFloat(32f, 74f) : random.NextFloat(48f, 100f)) * ease * (tall ? home ? 1.2f : 1.15f : 1f);
                float turn = random.NextFloat(0f, math.PI);
                var t = new GeoTable
                {
                    Kind = kind, At = at, Way = new float2(math.cos(turn), math.sin(turn)), Radii = new float2(big * random.NextFloat(1.2f, 1.75f), big), Mouth = -1, Salt = random.NextFloat(0f, 40f),
                };
                if (!Ground(t, home && tall ? 0.7f : 0.22f, out float low, out float high) || high - low > (kind == GeoTable.Desert || (home && tall) ? 15f : 10f)) continue;
                int rise = kind == GeoTable.Desert ? random.NextInt(12, 23) : home ? random.NextInt(8, 13) : random.NextInt(9, 19);
                t.Top = (int)math.round(math.lerp(low, high, 0.6f)) + rise;
                t.Foot = (int)low;
                if (tall)
                {
                    t.Extra = kind == GeoTable.Desert ? random.NextInt(9, 14) : random.NextInt(8, 12);
                    // A subida para o segundo andar fica do lado de lá: quem está na vila vê os paredões.
                    float2 away = math.normalizesafe(at - Plan.Cradle, t.Way);
                    float sway = random.NextFloat(-0.5f, 0.5f);
                    t.RampUp = new float2(away.x * math.cos(sway) - away.y * math.sin(sway), away.x * math.sin(sway) + away.y * math.cos(sway));
                }
                Raise(ref t, default, -1);
                wanted--;
            }
        }

        /// <summary>O chão de um platô: em terra, sem rio (um riacho até tanto da vazão de um rio contorna o platô depois), longe do vulcão, do marco e dos outros.</summary>
        bool Ground(in GeoTable t, float stream, out float low, out float high)
        {
            low = float.MaxValue;
            high = 0f;
            float2 across = new float2(-t.Way.y, t.Way.x);
            for (int e = -5; e <= 5; e++)
            for (int s = -5; s <= 5; s++)
            {
                float2 k = new float2(s, e) / 5f;
                if (math.lengthsq(k) > 1.25f) continue;
                float2 p = t.At + (t.Way * k.x * t.Radii.x + across * k.y * t.Radii.y) * 1.16f;
                if (!Free(p, 24f) || FlowAt(p) > Channel * stream) return false;
                if (math.distance(p, Plan.Cradle) < Plan.CradleRadius * 0.46f) return false;
                float h = Read(p);
                low = math.min(low, h);
                high = math.max(high, h);
            }
            return low > 1.5f && high < 60f;
        }

        bool Free(float2 p, float reach)
        {
            if (math.any(p < 60f) || math.any(p > Plan.Side - 60f)) return false;
            if (math.distance(p, Plan.Volcano) < GeoRules.ConeRadius * 1.7f || math.distance(p, Plan.Landmark) < 78f) return false;
            int i = Id(p);
            if (Height[i] < 1f || Basin[i] == 1) return false;
            for (int k = 0; k < Tables.Length; k++)
                if (Tables[k].Near(p, reach) && Tables[k].Depth(Plan, p) > -46f) return false;
            return true;
        }

        int Id(float2 p) { int2 c = math.clamp((int2)(p / Cell), 0, Size - 1); return c.x + c.y * Size; }
        float Read(float2 p) => Height[Id(p)];
        float RainAt(float2 p) => Rain[Id(p)];

        /// <summary>A maior vazão em volta de um ponto.</summary>
        float FlowAt(float2 p)
        {
            int2 c = (int2)(p / Cell);
            float most = 0f;
            for (int dz = -2; dz <= 2; dz++)
            for (int dx = -2; dx <= 2; dx++)
            {
                int2 o = math.clamp(c + new int2(dx, dz), 0, Size - 1);
                most = math.max(most, Flow[o.x + o.y * Size]);
            }
            return most;
        }

        // ------------------------------------------------------------------ erguer

        void Raise(ref GeoTable t, NativeArray<int> up, int head)
        {
            Ramps(ref t);
            byte id = (byte)(Tables.Length + 1);
            int2 lo = math.clamp((int2)((t.At - math.length(t.Radii) * 1.3f - 70f) / Cell), 0, Size - 1), hi = math.clamp((int2)((t.At + math.length(t.Radii) * 1.3f + 70f) / Cell), 0, Size - 1);
            for (int z = lo.y; z <= hi.y; z++)
            for (int x = lo.x; x <= hi.x; x++)
            {
                int i = x + z * Size;
                float2 p = At(i);
                float depth = t.Depth(Plan, p);
                if (depth < -64f || Height[i] < 0f) continue;
                if (Table[i] == 0) Table[i] = id;
                if (depth <= 0f || Table[i] != id) continue;
                Basin[i] = 0;
                // O topo pende um nada para um lado: a chuva escorre dele, sem poça.
                Height[i] = math.max(Height[i], t.Top + (t.Upper(p, depth) > 0f ? t.Extra : 0) + 0.35f + 0.1f * math.dot(p - t.At, t.Way) / t.Radii.x * -1f);
            }
            if (t.Kind == GeoTable.Falls)
            {
                // O leito em cima do platô, até a borda.
                // Ela é o primeiro ponto, vindo de cima, em que ele sai do platô.
                int f = head;
                for (int k = 0; k < 400 && Down[f] >= 0 && t.Depth(Plan, At(Down[f])) > 0f; k++) f = Down[f];
                t.Mouth = f;
                float bed = t.Top + 0.02f;
                for (int i = f; i >= 0 && t.Depth(Plan, At(i)) > 0f; i = up[i])
                {
                    Height[i] = bed;
                    Basin[i] = Spring;
                    bed += 0.0009f;
                }
                int away = f;
                for (int k = 0; k < 3 && Down[away] >= 0; k++) away = Down[away];
                t.FallWay = math.normalizesafe(At(away) - At(f), t.Way);
                t.Fall = At(f) + t.FallWay * Cell * 0.5f;
            }
            Tables.Add(t);
        }

        /// <summary>As subidas: do lado em que o pé está mais perto do topo, em terra seca e sem rio; nas cachoeiras, uma de
        /// cada lado do rio.</summary>
        void Ramps(ref GeoTable t)
        {
            float bestA = float.MaxValue, bestB = float.MaxValue;
            var costs = new FixedList512Bytes<float>();
            for (int k = 0; k < 24; k++) costs.Add(1e6f);
            for (int k = 0; k < 24; k++)
            {
                float a = k * math.PI / 12f;
                float2 way = new float2(math.cos(a), math.sin(a));
                float ahead = math.dot(way, t.Way), side = t.Way.x * way.y - t.Way.y * way.x;
                if (t.Kind == GeoTable.Falls && (ahead > 0.75f || ahead < -0.9f)) continue;
                float edge = 0f;
                while (edge < 400f && t.Depth(Plan, t.At + way * edge) > 0f) edge += 2f;
                float worst = 0f, foot = 0f;
                for (float r = 2f; r <= 46f; r += 4f)
                {
                    float2 p = t.At + way * (edge + r);
                    int i = Id(p);
                    if (math.any(p < 8f) || math.any(p > Plan.Side - 8f) || Height[i] < 0.5f || FlowAt(p) > Channel * 0.3f || Basin[i] != 0) worst += 40f;
                    foot = Height[i];
                }
                worst += math.max(0f, t.Top - foot) + math.max(0f, foot - t.Top) * 0.3f;
                if (t.Kind != GeoTable.Falls || side > 0f) { if (worst < bestA) { bestA = worst; t.RampA = way; } }
                else if (worst < bestB) { bestB = worst; t.RampB = way; }
                costs[k] = worst;
            }
            // Os outros também têm duas, a segunda do lado de lá.
            if (t.Kind != GeoTable.Falls)
                for (int k = 0; k < 24; k++)
                {
                    float2 way = new float2(math.cos(k * math.PI / 12f), math.sin(k * math.PI / 12f));
                    if (math.dot(way, t.RampA) < -0.2f && costs[k] < bestB) { bestB = costs[k]; t.RampB = way; }
                }
            if (bestB > 100f) t.RampB = 0f;
        }
    }
}
