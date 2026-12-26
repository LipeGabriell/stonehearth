using Unity.Collections;
using Unity.Mathematics;

namespace Hearth.Voxels.Geo
{
    /// <summary>Uma cadeia de montanhas do plano: uma linha curva (três pontos), a largura e quanto a terra sobe nela.</summary>
    public struct GeoRange
    {
        public float2 A, B, C;
        /// <summary>Meia largura no meio da linha, em blocos (afina nas pontas).</summary>
        public float Width;
        /// <summary>Soerguimento na crista, na medida de GeoRules.Rise.</summary>
        public float Lift;
        /// <summary>Onde a linha é mais alta (0 a 1) e quanto sobra nas pontas.</summary>
        public float Peak, Ends;

        public float2 At(float t) => math.lerp(math.lerp(A, B, t), math.lerp(B, C, t), t);
    }

    /// <summary>
    /// O plano de um mundo (geração nova): as causas, postas antes da erosão. A costa, o eixo de temperatura (uma
    /// ponta fria, a outra quente, o berço no meio), o vento (vem do mar), as cadeias que a terra ergue e os pontos
    /// em volta dos quais cada lugar vai procurar o melhor chão. Nada aqui é carimbo: o relevo, os rios, a chuva e os
    /// biomas saem disto pela simulação. Sem nada gerenciado (lido em Burst).
    /// </summary>
    public struct GeoPlan
    {
        public uint Seed;
        /// <summary>O lado do mundo, em blocos.</summary>
        public float Side;
        /// <summary>Para dentro da terra (o contrário do mar), para o lado quente e para onde o vento sopra.</summary>
        public float2 Inland, Hot, Wind;
        /// <summary>A linha da costa: distância do meio do mundo até ela, para o lado do mar.</summary>
        public float Shore;
        /// <summary>Alguns mundos têm mar num segundo lado: para onde ele fica (zero: não há) e a que distância do meio.</summary>
        public float2 SecondSea;
        public float SecondShore;
        public float2 Cradle, Massif, Volcano, Desert, Swamp, Forest;
        public FixedList512Bytes<GeoRange> Ranges;
        public float2 NoiseOffset;

        public float Half => Side * 0.5f;

        /// <summary>Um ponto pelas coordenadas do plano: u do frio (-1) ao quente (1), v do mar (-1) para dentro (1).</summary>
        public float2 Point(float u, float v) => Half + (Hot * u + Inland * v) * Half;

        public static GeoPlan Draw(ulong seed, float side)
        {
            var random = Random.CreateFromIndex(math.hash(new uint3((uint)seed, (uint)(seed >> 32), 0x47454Fu)));
            var p = new GeoPlan { Seed = math.hash(new uint2((uint)seed, (uint)(seed >> 32) + 77u)), Side = side };
            p.NoiseOffset = random.NextFloat2(new float2(-400f), new float2(400f));

            // O mar: um dos quatro lados, a costa um pouco enviesada.
            float sea = random.NextInt(0, 4) * 0.5f * math.PI + random.NextFloat(-0.32f, 0.32f);
            p.Inland = -Way(sea);
            // O quente corta a costa de lado: assim há serra fria, lado seco, baixada junto do mar e terra alta para dentro.
            float turn = (random.NextBool() ? 1f : -1f) * (0.5f * math.PI + random.NextFloat(-0.35f, 0.35f));
            p.Hot = -Way(sea + turn);
            p.Wind = Way(sea + math.PI + random.NextFloat(-0.5f, 0.5f));
            p.Shore = p.Half * random.NextFloat(0.6f, 0.72f);

            float J(ref Random r, float middle, float spread) => middle + r.NextFloat(-spread, spread);
            p.Cradle = p.Point(J(ref random, 0f, 0.07f), J(ref random, 0.02f, 0.08f));

            // A cadeia fria: do lado do mar até a borda de dentro, com o maciço no ponto mais alto.
            float coldU = J(ref random, -0.64f, 0.06f), bow = random.NextFloat(-0.16f, 0.16f);
            var cold = new GeoRange
            {
                A = p.Point(coldU + random.NextFloat(-0.3f, 0.12f), J(ref random, -0.42f, 0.16f)),
                B = p.Point(coldU + bow, J(ref random, 0.2f, 0.14f)),
                C = p.Point(coldU + random.NextFloat(-0.25f, 0.28f), J(ref random, 0.98f, 0.12f)),
                Width = p.Half * random.NextFloat(0.2f, 0.26f), Lift = 1f, Peak = random.NextFloat(0.42f, 0.64f), Ends = 0.32f,
            };
            p.Massif = cold.At(cold.Peak);
            p.Ranges.Add(cold);
            // A serra de dentro: fecha o fundo do mundo e dá água aos rios do meio.
            float backU = random.NextFloat(-0.5f, -0.2f), endU = random.NextFloat(0.2f, 0.95f), backV = J(ref random, 0.86f, 0.08f), tilt = random.NextFloat(-0.16f, 0.16f);
            p.Ranges.Add(new GeoRange
            {
                A = p.Point(backU, backV + tilt), B = p.Point((backU + endU) * 0.5f, backV - random.NextFloat(-0.05f, 0.25f)), C = p.Point(endU, backV - tilt),
                Width = p.Half * random.NextFloat(0.14f, 0.2f), Lift = random.NextFloat(0.34f, 0.66f), Peak = random.NextFloat(0.2f, 0.8f), Ends = 0.4f,
            });
            // A serra quente, atravessada no vento: o deserto fica atrás dela, na sombra de chuva.
            float dryU = J(ref random, 0.66f, 0.05f), dryV = J(ref random, 0.36f, 0.1f);
            p.Desert = p.Point(dryU, dryV);
            float2 across = new float2(-p.Wind.y, p.Wind.x), front = p.Desert - p.Wind * p.Half * random.NextFloat(0.4f, 0.48f);
            float reach = p.Half * random.NextFloat(0.34f, 0.42f);
            if (math.dot(across, p.Hot) < 0f) across = -across;
            p.Ranges.Add(new GeoRange
            {
                A = front - across * reach * 0.75f, B = front + p.Wind * p.Half * random.NextFloat(-0.1f, 0.06f), C = front + across * reach,
                Width = p.Half * random.NextFloat(0.11f, 0.15f), Lift = random.NextFloat(0.5f, 0.68f), Peak = random.NextFloat(0.45f, 0.8f), Ends = 0.4f,
            });
            // Em metade dos mundos, mais uma serra curta solta, que parte a planície em dois vales.
            if (random.NextBool())
            {
                float2 middle = p.Point(random.NextFloat(-0.3f, 0.3f), random.NextFloat(0.42f, 0.66f));
                float2 half = Way(random.NextFloat(0f, math.PI)) * p.Half * random.NextFloat(0.12f, 0.24f);
                p.Ranges.Add(new GeoRange
                {
                    A = middle - half, B = middle + new float2(-half.y, half.x) * random.NextFloat(-0.5f, 0.5f), C = middle + half,
                    Width = p.Half * random.NextFloat(0.08f, 0.13f), Lift = random.NextFloat(0.24f, 0.42f), Peak = random.NextFloat(0.3f, 0.7f), Ends = 0.5f,
                });
            }
            // Em um terço, mar também no fundo do lado frio ou do quente: o mundo é a ponta de uma península.
            if (random.NextFloat() < 0.34f)
            {
                p.SecondSea = random.NextBool() ? p.Hot : -p.Hot;
                p.SecondShore = p.Half * random.NextFloat(0.86f, 0.94f);
            }
            // O vulcão: no lado quente, longe da cadeia fria; na ponta da serra quente perto do mar, ou sozinho no fundo.
            p.Volcano = random.NextFloat() < 0.6f ? p.Point(J(ref random, 0.5f, 0.05f), J(ref random, -0.42f, 0.04f)) : p.Point(J(ref random, 0.4f, 0.05f), J(ref random, 0.72f, 0.05f));
            // O pântano na baixada da foz; a floresta ancestral no vale úmido do lado frio, a barlavento da serra de dentro.
            p.Swamp = p.Point(J(ref random, -0.05f, 0.16f), J(ref random, -0.46f, 0.05f));
            p.Forest = p.Point(J(ref random, -0.16f, 0.1f), J(ref random, 0.58f, 0.06f));
            // Longe do Frio: a base e a cinza, mais a faixa temperada, ficam onde o nível do mar já é ameno.
            for (int i = 0; i < 40; i++)
            {
                float2 toCold = p.Volcano - p.Hot * (GeoRules.ConeRadius * 1.6f + p.Half * 0.14f);
                if (math.min(p.Temperature(toCold), math.min(p.Temperature(toCold + p.Inland * 120f), p.Temperature(toCold - p.Inland * 120f))) > 0.42f) break;
                p.Volcano += p.Hot * 10f;
            }
            // O cone inteiro em terra.
            for (int i = 0; i < 40 && p.Land(p.Volcano) < GeoRules.ConeRadius * 1.5f; i++) p.Volcano += math.normalizesafe(p.Cradle - p.Volcano + p.Inland * p.Half * 0.5f) * 12f;
            return p;
        }

        static float2 Way(float angle) => new float2(math.cos(angle), math.sin(angle));

        // ------------------------------------------------------------------ campos (Burst)

        /// <summary>Ruído de várias oitavas (cada uma na metade do tamanho), de -1 a 1.</summary>
        public float Noise(float2 p, float scale, int octaves, float salt)
        {
            float sum = 0f, weight = 1f, all = 0f;
            float2 q = p / scale + NoiseOffset * 0.37f + salt * new float2(13.7f, 7.9f);
            for (int i = 0; i < octaves; i++)
            {
                sum += noise.snoise(q) * weight;
                all += weight;
                weight *= 0.5f;
                q = q * 2.03f + 17.3f;
            }
            return sum / all;
        }

        public float2 Warp(float2 p, float scale, float amount, int octaves, float salt) =>
            new float2(Noise(p, scale, octaves, salt), Noise(p, scale, octaves, salt + 5.3f)) * amount;

        /// <summary>Blocos da costa para dentro da terra (negativo: no mar), com baías, pontas e enseadas.</summary>
        public float Land(float2 p)
        {
            float d = math.dot(p - Half, Inland) + Shore;
            if (SecondShore > 0f) d = math.min(d, SecondShore - math.dot(p - Half, SecondSea));
            d += Noise(p, Side * 0.42f, 1, 1f) * Side * 0.09f + Noise(p, Side * 0.15f, 3, 2f) * Side * 0.05f;
            return d;
        }

        /// <summary>A temperatura ao nível do mar, de 0 (gelo) a 1 (calor seco): do lado frio ao quente, com a frente ondulada.</summary>
        public float Temperature(float2 p)
        {
            float u = math.dot(p - Cradle, Hot) / Half;
            return math.saturate(0.48f + u * 0.52f + Noise(p, Side * 0.36f, 3, 3f) * 0.13f);
        }

        /// <summary>Terra quente e com pouca chuva (0 a 1): a água some antes de virar rio.</summary>
        public float Parched(float2 p, float rain) => math.saturate((Temperature(p) - 0.56f) / 0.08f) * math.saturate((1f - rain) / 0.35f);

        /// <summary>Quanto a terra sobe num ponto (0 a 1): as cadeias em manchas de valor quase constante, com a borda
        /// deformada (rampa lisa daria vales retos), colinas e a borda do mundo um pouco erguida.</summary>
        public float Uplift(float2 p)
        {
            float2 q = p + Warp(p, Side * 0.14f, Side * 0.05f, 3, 4f);
            float lift = 0f;
            for (int k = 0; k < Ranges.Length; k++)
            {
                GeoRange r = Ranges[k];
                float best = float.MaxValue, along = 0f;
                const int Steps = 14;
                float2 a = r.A;
                for (int s = 1; s <= Steps; s++)
                {
                    float2 b = r.At(s / (float)Steps), ab = b - a;
                    float t = math.saturate(math.dot(q - a, ab) / math.max(math.lengthsq(ab), 1f));
                    float d = math.distancesq(q, a + ab * t);
                    if (d < best) { best = d; along = (s - 1 + t) / Steps; }
                    a = b;
                }
                float dist = math.sqrt(best);
                float shape = math.lerp(r.Ends, 1f, math.smoothstep(0f, 1f, 1f - math.abs(along - r.Peak) / math.max(r.Peak, 1f - r.Peak)));
                float width = r.Width * math.lerp(0.6f, 1f, shape);
                // O alto da cadeia, a serra ao lado e as colinas antes dela.
                float high = 1f - math.smoothstep(0.3f, 0.52f, dist / width);
                float side = 1f - math.smoothstep(0.62f, 0.95f, dist / width);
                float hills = 1f - math.smoothstep(0.95f, 1.9f, dist / width);
                float value = r.Lift * shape * (0.5f * high + 0.34f * side + 0.16f * hills);
                lift = math.max(lift, value) + 0.25f * math.min(lift, value);
            }
            float patch = Noise(p, Side * 0.09f, 2, 6f);
            lift *= 1f + 0.28f * math.clamp(patch * 3f, -1f, 1f);
            // Colinas soltas na planície, e o berço mais manso.
            float knolls = math.smoothstep(0.25f, 0.75f, Noise(p, Side * 0.13f, 2, 7f));
            float calm = math.smoothstep(Side * 0.1f, Side * 0.26f, math.distance(p, Cradle));
            lift += 0.10f * knolls * calm;
            // A borda de terra do mundo é divisor de águas.
            float rim = math.cmin(math.min(p, Side - p)) + Noise(p, Side * 0.11f, 2, 10f) * Side * 0.05f;
            lift += 0.07f * (1f - math.smoothstep(-Side * 0.02f, Side * 0.1f, rim));
            return math.saturate(lift + GeoRules.PlainLift);
        }

        /// <summary>A dureza da rocha (1: comum; mais: resiste): bancos largos, e o cone do vulcão.</summary>
        public float Hardness(float2 p) => math.exp2(math.clamp(Noise(p + Warp(p, Side * 0.1f, Side * 0.03f, 1, 8f), Side * 0.12f, 2, 9f) * 1.6f, -1f, 1f) * 0.8f);
    }

    /// <summary>Os números da geração nova.</summary>
    public static class GeoRules
    {
        /// <summary>Blocos por célula da grade fina (a em que o mundo fica); a erosão começa com células 4 vezes maiores.</summary>
        public const int Cell = 4;
        /// <summary>O soerguimento de toda terra, na mesma medida das cadeias.</summary>
        public const float PlainLift = 0.022f;
        /// <summary>Soerguimento por unidade de tempo na crista mais alta, dividido pela força da erosão: manda na altura.</summary>
        public const float Rise = 10f;
        /// <summary>A erosão por passo (K·dt): a água corta na raiz da vazão.</summary>
        public const float Cut = 0.35f;
        /// <summary>A encosta não passa disto (blocos por bloco) e o quanto o solo escorre por passo.</summary>
        public const float Talus = 1.1f, Creep = 0.12f;
        /// <summary>Passos em cada grade: grossa, média, fina.</summary>
        public const int Coarse = 70, Middle = 40, Fine = 22;
        /// <summary>A queda mínima por bloco de caminho ao encher uma bacia.</summary>
        public const float Epsilon = 0.0006f;
        /// <summary>Um canal vira rio a partir desta área drenada (blocos quadrados, na chuva média), num mundo de 2 304;
        /// nos outros, na mesma proporção do lado: cada mundo tem a sua rede inteira.</summary>
        const float RiverArea = 15000f;
        public static float RiverFrom(float side) => RiverArea * side / 2304f;
        /// <summary>O vulcão: raio da base e altura do cone, e passos de erosão que ele ainda leva.</summary>
        public const float ConeRadius = 118f, ConeHeight = 88f;
        public const int ConeSteps = 7;
    }
}
