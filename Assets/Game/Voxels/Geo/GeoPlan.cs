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

    /// <summary>Uma peça do contorno do mundo: o mar depois de uma linha, uma enseada aberta na terra ou uma terra no mar.</summary>
    public struct GeoShore
    {
        public const byte Line = 0, Water = 1, Isle = 2;
        public byte Kind;
        /// <summary>Linha: para que lado fica o mar. Enseada e ilha: o eixo maior.</summary>
        public float2 Way;
        /// <summary>Linha: a distância do meio do mundo. Enseada e ilha: o centro.</summary>
        public float2 At;
        /// <summary>Enseada e ilha: os dois raios.</summary>
        public float2 Radii;
    }

    /// <summary>O tipo de mundo, sorteado pela semente: cada um tem outra costa, outras cadeias e outros rios.</summary>
    public enum GeoType : byte { Coast, Peninsula, Island, Gulf, Valley, Plateau, Archipelago, Divide, Count }

    /// <summary>
    /// O plano de um mundo (geração nova): as causas, postas antes da erosão. A costa, o eixo de temperatura (uma
    /// ponta fria, a outra quente, o berço no meio), o vento, as cadeias que a terra ergue e os pontos em volta dos
    /// quais cada lugar vai procurar o melhor chão. Nada aqui é carimbo: o relevo, os rios, a chuva e os biomas saem
    /// disto pela simulação. Sem nada gerenciado (lido em Burst).
    /// </summary>
    public struct GeoPlan
    {
        public uint Seed;
        public GeoType Type;
        /// <summary>O lado do mundo, em blocos.</summary>
        public float Side;
        /// <summary>Para o lado quente, para o lado atravessado a ele e para onde o vento sopra.</summary>
        public float2 Hot, Cross, Wind;
        /// <summary>As peças do contorno, na ordem: linhas e enseadas tiram terra, ilhas põem.</summary>
        public FixedList512Bytes<GeoShore> Shores;
        /// <summary>Um mundo mais frio ou mais quente que o comum.</summary>
        public float Warmth;
        /// <summary>Quanto a costa é recortada (1: o comum).</summary>
        public float Ragged;
        /// <summary>O planalto: a terra deste lado de uma linha fica mais alta (Rise 0: não há), e os lagos a mais.</summary>
        public float2 TableWay;
        public float TableFrom, TableRise;
        public int MoreLakes;
        public float2 Cradle, Massif, Volcano, Desert, Swamp, Forest;
        /// <summary>O marco do berço: um morro de rocha que se vê de longe.</summary>
        public float2 Landmark;
        /// <summary>As passagens entre as colinas em volta do berço (ângulos), de duas a quatro.</summary>
        public FixedList32Bytes<float> Gates;
        public FixedList512Bytes<GeoRange> Ranges;
        public float2 NoiseOffset;

        public float Half => Side * 0.5f;
        /// <summary>O raio do berço.</summary>
        public float CradleRadius => 200f + Side * 0.05f;

        /// <summary>Um ponto pelas coordenadas do plano: u do frio (-1) ao quente (1), w de través (-1 a 1).</summary>
        public float2 Point(float u, float w) => Half + (Hot * u + Cross * w) * Half;

        void Range(float2 a, float2 b, float2 c, float width, float lift, float peak, float ends) => Ranges.Add(new GeoRange
        {
            A = Point(a.x, a.y), B = Point(b.x, b.y), C = Point(c.x, c.y), Width = width * Half, Lift = lift, Peak = peak, Ends = ends,
        });

        /// <summary>O mar para este lado, a tanto do meio (em meios lados).</summary>
        void Sea(float2 way, float from) => Shores.Add(new GeoShore { Kind = GeoShore.Line, Way = way, At = new float2(from * Half, 0f) });

        void Blob(byte kind, float2 at, float2 radii, float2 way) => Shores.Add(new GeoShore { Kind = kind, At = at, Radii = radii * Half, Way = way });

        /// <summary>Um sorteio em volta de um valor.</summary>
        static float J(ref Random r, float middle, float spread) => middle + r.NextFloat(-spread, spread);
        static float2 J(ref Random r, float x, float y, float spread) => new float2(J(ref r, x, spread), J(ref r, y, spread));

        /// <summary>O deserto, e a serra que lhe tira a chuva: atravessada no vento, antes dele.</summary>
        void Dry(ref Random r, float2 at)
        {
            Desert = Point(at.x, at.y);
            float2 across = new float2(-Wind.y, Wind.x), front = Desert - Wind * Half * r.NextFloat(0.4f, 0.48f);
            float reach = Half * r.NextFloat(0.32f, 0.42f);
            if (math.dot(across, Hot) < 0f) across = -across;
            Ranges.Add(new GeoRange
            {
                A = front - across * reach * 0.75f, B = front + Wind * Half * r.NextFloat(-0.12f, 0.08f), C = front + across * reach,
                Width = Half * r.NextFloat(0.1f, 0.15f), Lift = r.NextFloat(0.48f, 0.68f), Peak = r.NextFloat(0.4f, 0.8f), Ends = 0.4f,
            });
        }

        /// <summary>O tipo de mundo de uma semente: sementes seguidas nunca repetem o tipo.</summary>
        public static GeoType TypeOf(ulong seed)
        {
            // Cada bloco de oito sementes é uma ordem sorteada dos oito tipos.
            const int All = (int)GeoType.Count;
            var random = Random.CreateFromIndex(math.hash(new uint2((uint)(seed / All), (uint)((seed / All) >> 32) + 0x71B0u)));
            uint order = 0x76543210u;
            for (int i = All - 1; i > 0; i--)
            {
                int j = random.NextInt(0, i + 1);
                uint x = ((order >> (i * 4)) ^ (order >> (j * 4))) & 0xFu;
                order ^= (x << (i * 4)) | (x << (j * 4));
            }
            return (GeoType)((order >> ((int)(seed % All) * 4)) & 0xFu);
        }

        public static GeoPlan Draw(ulong seed, float side) => Draw(seed, side, TypeOf(seed));

        /// <summary>O plano de uma semente; `draft` é a tentativa (GeoDraft), do mesmo tipo de mundo.</summary>
        public static GeoPlan Draw(ulong seed, float side, GeoType type, int draft = 0)
        {
            seed ^= (ulong)draft * 0x9E3779B97F4A7C15ul;
            var r = Random.CreateFromIndex(math.hash(new uint3((uint)seed, (uint)(seed >> 32), 0x47454Fu)));
            var p = new GeoPlan { Seed = math.hash(new uint2((uint)seed, (uint)(seed >> 32) + 77u)), Side = side, Type = type, Ragged = 1.15f, Warmth = r.NextFloat(-0.06f, 0.06f) };
            p.NoiseOffset = r.NextFloat2(new float2(-400f), new float2(400f));

            // O eixo do calor é um dos quatro lados, com um desvio; o través, para um lado ou o outro.
            float hot = r.NextInt(0, 4) * 0.5f * math.PI + r.NextFloat(-0.3f, 0.3f);
            p.Hot = Way(hot);
            p.Cross = Way(hot + (r.NextBool() ? 0.5f : -0.5f) * math.PI);
            float2 Blow(ref Random q, float2 to) => Way(math.atan2(to.y, to.x) + q.NextFloat(-0.4f, 0.4f));

            switch (type)
            {
                case GeoType.Peninsula:
                    // A ponta quente avança no mar; a base fria é fechada por uma cadeia atravessada.
                {
                    // Mais estreita para a ponta: os dois lados são inclinados (num mundo pequeno, um pouco mais larga).
                    float wide = side <= 1536f ? 0.08f : 0f;
                    p.Sea(Tilt(p.Hot, r.NextFloat(-0.35f, 0.35f)), r.NextFloat(0.76f, 0.86f));
                    p.Sea(Tilt(p.Cross, r.NextFloat(0.1f, 0.3f) * Turn(p.Cross, p.Hot)), r.NextFloat(0.6f, 0.72f) + wide);
                    p.Sea(Tilt(-p.Cross, r.NextFloat(0.1f, 0.3f) * Turn(-p.Cross, p.Hot)), r.NextFloat(0.6f, 0.72f) + wide);
                    p.Wind = Blow(ref r, p.Cross);
                    p.Range(J(ref r, -0.66f, -0.72f, 0.116f), J(ref r, -0.6f, 0f, 0.203f), J(ref r, -0.7f, 0.72f, 0.116f), r.NextFloat(0.18f, 0.24f), 1f, r.NextFloat(0.3f, 0.7f), 0.4f);
                    p.Range(J(ref r, -0.4f, 0.4f, 0.087f), J(ref r, 0f, 0.52f, 0.116f), J(ref r, 0.34f, 0.36f, 0.116f), r.NextFloat(0.1f, 0.14f), r.NextFloat(0.34f, 0.5f), r.NextFloat(0.2f, 0.7f), 0.4f);
                    p.Cradle = p.Point(J(ref r, -0.02f, 0.05f), J(ref r, -0.12f, 0.08f));
                    p.Dry(ref r, J(ref r, 0.56f, 0.2f, 0.05f));
                    p.Volcano = p.Point(J(ref r, 0.4f, 0.05f), J(ref r, -0.5f, 0.05f));
                    p.Swamp = p.Point(J(ref r, 0.02f, 0.08f), J(ref r, -0.56f, 0.06f));
                    p.Forest = p.Point(J(ref r, -0.24f, 0.05f), J(ref r, 0.24f, 0.1f));
                    break;
                }
                case GeoType.Island:
                    // Mar em toda a volta; os rios descem do meio para todos os lados.
                    p.Blob(GeoShore.Isle, p.Point(0f, 0f), new float2(r.NextFloat(0.88f, 1f), r.NextFloat(0.7f, 0.9f)), Way(hot + r.NextFloat(-0.8f, 0.8f)));
                    p.Ragged = 1.25f;
                    p.Wind = Blow(ref r, p.Cross * (r.NextBool() ? 1f : -1f));
                    p.Range(J(ref r, -0.5f, -0.5f, 0.116f), J(ref r, -0.58f, 0.05f, 0.116f), J(ref r, -0.4f, 0.55f, 0.116f), r.NextFloat(0.18f, 0.23f), 1f, r.NextFloat(0.35f, 0.65f), 0.35f);
                    p.Range(J(ref r, -0.25f, 0.5f, 0.087f), J(ref r, 0.02f, 0.44f, 0.145f), J(ref r, 0.3f, 0.52f, 0.116f), r.NextFloat(0.1f, 0.16f), r.NextFloat(0.3f, 0.5f), r.NextFloat(0.2f, 0.8f), 0.4f);
                    p.Cradle = p.Point(J(ref r, 0.02f, 0.05f), J(ref r, -0.1f, 0.08f));
                    p.Dry(ref r, new float2(J(ref r, 0.56f, 0.04f), math.dot(p.Wind, p.Cross) > 0f ? J(ref r, 0.2f, 0.06f) : J(ref r, -0.2f, 0.06f)));
                    p.Volcano = p.Point(J(ref r, 0.36f, 0.05f), math.dot(p.Wind, p.Cross) > 0f ? J(ref r, -0.46f, 0.05f) : J(ref r, 0.4f, 0.05f));
                    p.Swamp = p.Point(J(ref r, -0.02f, 0.1f), J(ref r, -0.56f, 0.05f));
                    p.Forest = p.Point(J(ref r, -0.2f, 0.06f), J(ref r, 0.26f, 0.08f));
                    break;
                case GeoType.Gulf:
                    // O mar entra fundo na terra; o berço fica no fundo do golfo, entre os dois braços.
                    p.Sea(-p.Cross, r.NextFloat(0.84f, 0.92f));
                    p.Blob(GeoShore.Water, p.Point(J(ref r, 0f, 0.08f), -0.72f), new float2(r.NextFloat(0.62f, 0.78f), r.NextFloat(0.26f, 0.36f)), Way(math.atan2(p.Cross.y, p.Cross.x) + r.NextFloat(-0.35f, 0.35f)));
                    p.Wind = Blow(ref r, p.Cross);
                    p.Range(J(ref r, -0.72f, -0.7f, 0.087f), J(ref r, -0.62f, 0.1f, 0.174f), J(ref r, -0.66f, 0.9f, 0.145f), r.NextFloat(0.18f, 0.24f), 1f, r.NextFloat(0.35f, 0.75f), 0.4f);
                    p.Range(J(ref r, -0.3f, 0.84f, 0.087f), J(ref r, 0.1f, 0.7f, 0.145f), J(ref r, 0.5f, 0.92f, 0.116f), r.NextFloat(0.14f, 0.2f), r.NextFloat(0.4f, 0.62f), r.NextFloat(0.2f, 0.8f), 0.4f);
                    p.Cradle = p.Point(J(ref r, 0f, 0.05f), J(ref r, 0.26f, 0.05f));
                    p.Dry(ref r, J(ref r, 0.7f, 0.42f, 0.05f));
                    p.Volcano = p.Point(J(ref r, 0.62f, 0.04f), J(ref r, -0.46f, 0.06f));
                    p.Swamp = p.Point(J(ref r, -0.12f, 0.08f), J(ref r, 0f, 0.05f));
                    p.Forest = p.Point(J(ref r, -0.26f, 0.05f), J(ref r, 0.56f, 0.06f));
                    break;
                case GeoType.Valley:
                    // Duas serras compridas lado a lado, um rio grande no meio, a boca do vale no mar.
                    p.Sea(-p.Cross, r.NextFloat(0.74f, 0.84f));
                    p.Wind = Blow(ref r, p.Hot * 0.85f + p.Cross * 0.5f);
                    p.Range(J(ref r, -0.62f, -0.6f, 0.116f), J(ref r, -0.5f, 0.2f, 0.174f), J(ref r, -0.6f, 1f, 0.145f), r.NextFloat(0.18f, 0.22f), 1f, r.NextFloat(0.35f, 0.75f), 0.5f);
                    p.Range(J(ref r, 0.44f, -0.2f, 0.072f), J(ref r, 0.34f, 0.35f, 0.145f), J(ref r, 0.44f, 1f, 0.116f), r.NextFloat(0.12f, 0.16f), r.NextFloat(0.55f, 0.72f), r.NextFloat(0.3f, 0.7f), 0.55f);
                    p.Desert = p.Point(J(ref r, 0.76f, 0.03f), J(ref r, 0.4f, 0.12f));
                    p.Cradle = p.Point(J(ref r, -0.05f, 0.04f), J(ref r, 0.02f, 0.12f));
                    p.Volcano = p.Point(J(ref r, 0.52f, 0.05f), J(ref r, -0.46f, 0.05f));
                    p.Swamp = p.Point(J(ref r, -0.04f, 0.08f), J(ref r, -0.54f, 0.05f));
                    p.Forest = p.Point(J(ref r, -0.18f, 0.05f), J(ref r, 0.66f, 0.1f));
                    break;
                case GeoType.Plateau:
                    // A serra corta o mundo pelo meio; atrás dela, um planalto de lagos.
                    p.Sea(-p.Cross, r.NextFloat(0.74f, 0.86f));
                    p.Wind = Blow(ref r, p.Cross);
                    p.Range(J(ref r, -0.86f, 0.3f, 0.116f), J(ref r, -0.3f, 0.34f, 0.174f), J(ref r, 0.5f, 0.26f, 0.145f), r.NextFloat(0.16f, 0.21f), 1f, r.NextFloat(0.12f, 0.24f), 0.42f);
                    p.TableWay = Tilt(p.Cross, r.NextFloat(-0.5f, 0.5f)); p.TableFrom = 0.34f * p.Half; p.TableRise = r.NextFloat(0.07f, 0.11f); p.MoreLakes = 5;
                    p.Desert = p.Point(J(ref r, 0.68f, 0.04f), J(ref r, 0.62f, 0.06f));
                    p.Cradle = p.Point(J(ref r, 0f, 0.06f), J(ref r, -0.22f, 0.05f));
                    p.Volcano = p.Point(J(ref r, 0.56f, 0.05f), J(ref r, -0.3f, 0.06f));
                    p.Swamp = p.Point(J(ref r, -0.18f, 0.1f), J(ref r, -0.56f, 0.05f));
                    p.Forest = p.Point(J(ref r, -0.1f, 0.12f), J(ref r, 0.66f, 0.06f));
                    break;
                case GeoType.Archipelago:
                {
                    // Costa rasgada e um mar de ilhas na frente dela.
                    float shore = r.NextFloat(0.34f, 0.44f);
                    p.Sea(-p.Cross, shore);
                    p.Ragged = 1.7f;
                    p.Wind = Blow(ref r, p.Cross);
                    int isles = r.NextInt(8, 12);
                    for (int i = 0; i < isles; i++)
                        p.Blob(GeoShore.Isle, p.Point(-0.9f + 1.8f * (i + r.NextFloat(0.2f, 0.8f)) / isles, -r.NextFloat(shore + 0.12f, 0.9f)),
                            new float2(r.NextFloat(0.08f, 0.19f), r.NextFloat(0.05f, 0.1f)), Way(r.NextFloat(0f, math.PI)));
                    p.Range(J(ref r, -0.66f, -0.2f, 0.116f), J(ref r, -0.66f, 0.4f, 0.174f), J(ref r, -0.5f, 1f, 0.203f), r.NextFloat(0.18f, 0.24f), 1f, r.NextFloat(0.4f, 0.7f), 0.36f);
                    p.Range(J(ref r, -0.3f, 0.94f, 0.072f), J(ref r, 0.1f, 0.84f, 0.116f), J(ref r, 0.8f, 0.92f, 0.087f), r.NextFloat(0.13f, 0.18f), r.NextFloat(0.4f, 0.6f), r.NextFloat(0.2f, 0.8f), 0.4f);
                    p.Cradle = p.Point(J(ref r, 0f, 0.06f), J(ref r, 0.24f, 0.05f));
                    p.Dry(ref r, J(ref r, 0.68f, 0.56f, 0.05f));
                    p.Volcano = p.Point(J(ref r, 0.44f, 0.04f), J(ref r, -0.06f, 0.05f));
                    p.Swamp = p.Point(J(ref r, -0.1f, 0.14f), J(ref r, -0.14f, 0.05f));
                    p.Forest = p.Point(J(ref r, -0.24f, 0.06f), J(ref r, 0.66f, 0.06f));
                    break;
                }
                case GeoType.Divide:
                    // Mar na frente e atrás: a cadeia corre pelo meio e os rios descem para os dois lados.
                    p.Sea(Tilt(-p.Cross, r.NextFloat(-0.3f, 0.3f)), r.NextFloat(0.76f, 0.86f));
                    p.Sea(Tilt(p.Cross, r.NextFloat(-0.3f, 0.3f)), r.NextFloat(0.7f, 0.82f));
                    p.Ragged = 1.3f;
                    p.Wind = Blow(ref r, p.Cross);
                    p.Range(J(ref r, -0.9f, 0.16f, 0.145f), J(ref r, -0.2f, 0.36f, 0.174f), J(ref r, 0.42f, 0.2f, 0.174f), r.NextFloat(0.17f, 0.22f), 1f, r.NextFloat(0.18f, 0.34f), 0.4f);
                    p.Cradle = p.Point(J(ref r, 0.02f, 0.06f), J(ref r, -0.26f, 0.05f));
                    p.Dry(ref r, J(ref r, 0.7f, 0.2f, 0.06f));
                    p.Volcano = r.NextBool() ? p.Point(J(ref r, 0.5f, 0.04f), J(ref r, -0.5f, 0.04f)) : p.Point(J(ref r, 0.42f, 0.04f), J(ref r, 0.5f, 0.04f));
                    p.Swamp = p.Point(J(ref r, -0.12f, 0.12f), J(ref r, -0.62f, 0.05f));
                    p.Forest = p.Point(J(ref r, -0.12f, 0.08f), r.NextBool() ? J(ref r, 0.56f, 0.04f) : J(ref r, 0.02f, 0.05f));
                    break;
                default:
                    // Uma costa só: a cadeia fria do mar até o fundo, a serra de dentro, a planície aberta.
                    p.Sea(Way(math.atan2(-p.Cross.y, -p.Cross.x) + r.NextFloat(-0.25f, 0.25f)), r.NextFloat(0.6f, 0.74f));
                    p.Wind = Blow(ref r, p.Cross);
                    p.Range(J(ref r, -0.7f, -0.42f, 0.232f), J(ref r, -0.64f, 0.2f, 0.232f), J(ref r, -0.6f, 0.98f, 0.29f), r.NextFloat(0.2f, 0.26f), 1f, r.NextFloat(0.4f, 0.65f), 0.32f);
                    p.Range(J(ref r, -0.35f, 0.86f, 0.174f), J(ref r, 0.12f, 0.76f, 0.203f), J(ref r, 0.6f, 0.86f, 0.232f), r.NextFloat(0.14f, 0.2f), r.NextFloat(0.34f, 0.66f), r.NextFloat(0.2f, 0.8f), 0.4f);
                    p.Cradle = p.Point(J(ref r, 0f, 0.07f), J(ref r, 0.04f, 0.08f));
                    p.Dry(ref r, J(ref r, 0.66f, 0.36f, 0.07f));
                    p.Volcano = r.NextFloat() < 0.6f ? p.Point(J(ref r, 0.5f, 0.05f), J(ref r, -0.42f, 0.04f)) : p.Point(J(ref r, 0.4f, 0.05f), J(ref r, 0.72f, 0.05f));
                    p.Swamp = p.Point(J(ref r, -0.05f, 0.16f), J(ref r, -0.46f, 0.05f));
                    p.Forest = p.Point(J(ref r, -0.16f, 0.1f), J(ref r, 0.58f, 0.06f));
                    break;
            }
            p.Massif = p.Ranges[0].At(p.Ranges[0].Peak);

            // Uma serra curta solta em parte dos mundos, longe do berço.
            if (r.NextFloat() < 0.6f)
            {
                float2 middle = p.Cradle + Way(r.NextFloat(0f, 2f * math.PI)) * (p.CradleRadius * 1.5f + p.Half * 0.12f);
                float2 half = Way(r.NextFloat(0f, math.PI)) * p.Half * r.NextFloat(0.1f, 0.2f);
                p.Ranges.Add(new GeoRange
                {
                    A = middle - half, B = middle + new float2(-half.y, half.x) * r.NextFloat(-0.5f, 0.5f), C = middle + half,
                    Width = p.Half * r.NextFloat(0.07f, 0.11f), Lift = r.NextFloat(0.22f, 0.36f), Peak = r.NextFloat(0.3f, 0.7f), Ends = 0.5f,
                });
            }

            // O berço: colinas em volta com duas a quatro passagens, e um marco de rocha numa das bordas.
            int gates = r.NextInt(2, 5);
            float turn = r.NextFloat(0f, 2f * math.PI);
            for (int i = 0; i < gates; i++) p.Gates.Add(turn + (i + r.NextFloat(-0.22f, 0.22f)) * 2f * math.PI / gates);
            // O marco fica entre duas passagens, no vão mais longe do mar.
            float sway = r.NextFloat(-0.2f, 0.2f), far = p.CradleRadius * r.NextFloat(0.5f, 0.68f), driest = float.MinValue;
            for (int i = 0; i < gates; i++)
            {
                float2 at = p.Cradle + Way(p.Gates[i] + math.PI / gates + sway) * far;
                float land = p.Land(at);
                if (land <= driest) continue;
                driest = land;
                p.Landmark = at;
            }

            p.Volcano = p.Seat(p.Volcano);
            return p;
        }

        /// <summary>O lugar do vulcão: o ponto mais perto do marcado em que o cone inteiro fica em terra, fora do berço, e com a
        /// faixa temperada inteira entre a cinza e o Frio.</summary>
        float2 Seat(float2 marked)
        {
            float2 best = marked;
            float least = float.MaxValue;
            float cone = GeoRules.ConeRadius;
            for (int ring = 0; ring < 26; ring++)
            for (int k = 0; k < 20; k++)
            {
                float2 at = marked + Way(k * math.PI / 10f + ring) * ring * Half * 0.024f;
                float cost = math.distance(at, marked) / Half;
                cost += 6f * math.max(0f, 1f - math.cmin(math.min(at, Side - at)) / (cone * 1.25f));
                cost += 6f * math.max(0f, 1f - math.distance(at, Cradle) / (CradleRadius + cone * 1.75f));
                for (int e = 0; e < 8 && cost < least; e++)
                {
                    float2 way = Way(e * math.PI * 0.25f);
                    cost += 1.5f * math.max(0f, 1f - Land(at + way * cone) / (cone * 0.35f));
                    cost += 8f * math.max(0f, 0.42f - Temperature(at + way * (cone * 1.6f + Half * 0.13f)));
                }
                if (cost >= least) continue;
                least = cost;
                best = at;
            }
            return best;
        }

        static float2 Tilt(float2 way, float angle) => Way(math.atan2(way.y, way.x) + angle);

        /// <summary>Para que lado girar de uma direção até outra (1 ou -1).</summary>
        static float Turn(float2 from, float2 to) => from.x * to.y - from.y * to.x >= 0f ? 1f : -1f;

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
            float2 q = p + Warp(p, Side * 0.3f, Side * 0.045f, 2, 1f) * Ragged;
            float d = Side;
            bool isle = true;
            for (int i = 0; i < Shores.Length; i++)
            {
                GeoShore s = Shores[i];
                if (s.Kind == GeoShore.Line) { d = math.min(d, s.At.x - math.dot(q - Half, s.Way)); isle = false; continue; }
                float2 to = q - s.At;
                float2 at = new float2(math.dot(to, s.Way), math.dot(to, new float2(-s.Way.y, s.Way.x))) / s.Radii;
                float from = (math.length(at) - 1f) * math.cmin(s.Radii); // fora da elipse: positivo
                if (s.Kind == GeoShore.Water) { d = math.min(d, from); isle = false; }
                else d = isle ? -from : math.max(d, -from);
                isle = false;
            }
            return d + (Noise(p, Side * 0.42f, 1, 17f) * Side * 0.035f + Noise(p, Side * 0.15f, 3, 2f) * Side * 0.045f) * Ragged;
        }

        /// <summary>A temperatura ao nível do mar, de 0 (gelo) a 1 (calor seco): do lado frio ao quente, com a frente ondulada.</summary>
        public float Temperature(float2 p)
        {
            float u = math.dot(p - Cradle, Hot) / Half;
            // O berço é ameno inteiro; a frente fria e a seca dão a volta nele, sem degrau.
            float home = 1f - math.smoothstep(1.05f, 1.6f, math.distance(p, Cradle) / CradleRadius + Noise(p, 130f, 2, 27f) * 0.12f);
            float t = math.saturate(0.48f + Warmth + u * 0.52f + Noise(p, Side * 0.36f, 3, 3f) * 0.15f + Noise(p, Side * 0.09f, 2, 18f) * 0.045f);
            return math.lerp(t, math.clamp(t, 0.44f, 0.55f), home);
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
            // O planalto, com a borda recortada.
            if (TableRise > 0f)
                lift += TableRise * math.smoothstep(-0.03f, 0.05f, (math.dot(q - Half, TableWay) - TableFrom) / Side) * (1f - 0.5f * math.saturate(lift * 2f));
            float home = math.distance(p, Cradle) / CradleRadius;
            // Colinas soltas na planície.
            lift += 0.10f * math.smoothstep(0.25f, 0.75f, Noise(p, Side * 0.13f, 2, 7f)) * math.smoothstep(1f, 1.6f, home);
            if (home < 2f) lift = math.lerp(lift, Home(p, lift, home), 1f - math.smoothstep(1.5f, 2f, home));
            // A borda de terra do mundo é divisor de águas.
            float rim = math.cmin(math.min(p, Side - p)) + Noise(p, Side * 0.11f, 2, 10f) * Side * 0.05f;
            lift += 0.07f * (1f - math.smoothstep(-Side * 0.02f, Side * 0.1f, rim));
            return math.saturate(lift + GeoRules.PlainLift);
        }

        /// <summary>
        /// O berço e as colinas dele: por dentro, morros baixos com chão plano entre eles; em volta, uma cinta de
        /// colinas irregular com duas a quatro passagens; e o marco de rocha.
        /// </summary>
        float Home(float2 p, float lift, float home)
        {
            float2 to = p - Cradle;
            float angle = math.atan2(to.y, to.x);
            // Nada de serra dentro do berço.
            lift = math.lerp(math.min(lift, math.lerp(0.03f, 0.05f, math.smoothstep(0.35f, 0.75f, home))), lift, math.smoothstep(0.8f, 1.25f, home));
            float knolls = math.smoothstep(0.3f, 0.62f, Noise(p, 95f, 2, 7.5f));
            lift += 0.085f * knolls * math.smoothstep(0.24f, 0.5f, home); // o miolo fica livre para construir
            // A cinta: a distância dela varia, a altura também, e nas passagens some.
            float at = 1.08f + 0.3f * Noise(Cradle + Way(angle) * 260f, 230f, 2, 19f) + 0.16f * Noise(p, 130f, 2, 20f);
            float belt = math.exp(-(home - at) * (home - at) / 0.034f) * math.max(0.5f, 0.66f + 0.95f * Noise(p, 150f, 2, 23f));
            for (int i = 0; i < Gates.Length; i++)
            {
                float gap = math.abs(math.fmod(angle - Gates[i] + 5f * math.PI, 2f * math.PI) - math.PI);
                belt *= math.smoothstep(0.1f, 0.24f, gap);
            }
            lift = math.max(lift, 0.27f * math.max(0f, belt) + 0.5f * lift);
            // O marco.
            float2 rock = p + Warp(p, 46f, 15f, 3, 24f) - Landmark;
            float2 lean = Way(Gates[0] * 2.3f);
            float crag = math.length(new float2(math.dot(rock, lean) * 0.7f, math.dot(rock, new float2(-lean.y, lean.x)) * 1.25f));
            return math.max(lift, 0.5f * (1f - math.smoothstep(12f, 58f, crag)));
        }

        /// <summary>A dureza da rocha (1: comum; mais: resiste): bancos largos, e o cone do vulcão.</summary>
        public float Hardness(float2 p) => (1f + 1.4f * (1f - math.smoothstep(20f, 60f, math.distance(p, Landmark)))) * math.exp2(math.clamp(Noise(p + Warp(p, Side * 0.1f, Side * 0.03f, 1, 8f), Side * 0.12f, 2, 9f) * 1.6f, -1f, 1f) * 0.8f);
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
        /// <summary>A neve eterna, onde é Frio: desta altura do mundo para cima.</summary>
        public const int SnowFrom = 60;
        /// <summary>O vulcão: raio da base e altura do cone, e passos de erosão que ele ainda leva.</summary>
        public const float ConeRadius = 118f, ConeHeight = 88f;
        public const int ConeSteps = 7;
    }
}
