using System;
using Hearth.Sheets;
using Hearth.Village;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Fighting
{
    /// <summary>
    /// O espaço de um corpo no chão: um traço com espessura. O bicho é comprido (o traço vai do rabo ao
    /// focinho); quem anda em pé é mais largo que fundo, por causa da cabeça e das mãos (o traço vai de um
    /// ombro ao outro). Vem da ficha (corpo: raio, frente, lado) ou de tamanhos.json.
    /// </summary>
    public struct BodyShape
    {
        /// <summary>A espessura, e quanto o traço vai para a frente e para trás, ou para cada lado (só um dos dois).</summary>
        public float Radius, Along, Side;

        /// <summary>Do meio do corpo à parte mais à frente dele.</summary>
        public float Front => Radius + Along;
        /// <summary>Do meio à ponta mais longe.</summary>
        public float Most => Radius + math.max(Along, Side);

        public static BodyShape Of(float radius, float front, float side) =>
            new BodyShape { Radius = radius, Along = math.max(0f, front - radius), Side = front > radius ? 0f : math.max(0f, side - radius) };
    }

    /// <summary>Os tamanhos de quem ainda não tem ficha de lutador.</summary>
    public struct BodyTable
    {
        public BodyShape Villager, Orc, Chief, Captor, DruidWolf, DruidBear;
    }

    /// <summary>
    /// A conta do espaço: a que distância dois corpos se encostam, e de quão longe um golpe alcança o corpo do
    /// outro. Tudo em números, para os jobs.
    /// </summary>
    public static class CombatBodies
    {
        static BodyTable s_table;
        static int s_version = -1;

        public static BodyTable Table
        {
            get
            {
                if (!CombatSheets.Ready) throw new InvalidOperationException("As fichas de combate não carregaram:\n" + SheetLibrary.LastReport?.Text(5));
                if (s_version == CombatSheets.Version) return s_table;
                s_table = new BodyTable { Villager = Read("aldeao"), Orc = Read("orc"), Chief = Read("orc-chefe"), Captor = Read("orc-sequestrador"), DruidWolf = Read("druida-lobo"), DruidBear = Read("druida-urso") };
                s_version = CombatSheets.Version;
                return s_table;
            }
        }

        static BodyShape Read(string id)
        {
            ushort i = CombatSheets.IndexOf(CombatSheets.Size, id);
            if (i == SheetIds.None) throw new InvalidOperationException($"Falta o tamanho \"{id}\" em Fichas/combate/tamanhos.json.");
            return CombatSheets.Blob.Value.Sizes[i];
        }

        public static BodyShape Of(in BodyTable t, RaiderKind kind) => kind == RaiderKind.Chief ? t.Chief : kind == RaiderKind.Captor ? t.Captor : t.Orc;

        /// <summary>O tamanho de um aldeão agora (o Druida em forma de bicho ocupa o do bicho).</summary>
        public static BodyShape OfVillager(EntityManager em, Entity v, in BodyTable t)
        {
            if (!em.HasComponent<Druid>(v)) return t.Villager;
            return em.GetComponentData<Druid>(v).Form switch { DruidForm.Wolf => t.DruidWolf, DruidForm.Bear => t.DruidBear, _ => t.Villager };
        }

        // ------------------------------------------------------------------ a conta

        /// <summary>Meio traço do corpo, como vetor no chão.</summary>
        static float2 Half(in BodyShape s, float heading)
        {
            math.sincos(heading, out float sin, out float cos);
            return s.Along > 0f ? new float2(sin, cos) * s.Along : new float2(cos, -sin) * s.Side;
        }

        static float2 Nearest(float2 p, float2 a, float2 b)
        {
            float2 ab = b - a;
            float l = math.lengthsq(ab);
            return l < 1e-8f ? a : a + ab * math.saturate(math.dot(p - a, ab) / l);
        }

        static bool Cross(float2 a, float2 b, float2 c, float2 d)
        {
            float2 r = b - a, s = d - c, q = c - a;
            float x = r.x * s.y - r.y * s.x;
            if (math.abs(x) < 1e-8f) return false;
            float t = (q.x * s.y - q.y * s.x) / x, u = (q.x * r.y - q.y * r.x) / x;
            return t >= 0f && t <= 1f && u >= 0f && u <= 1f;
        }

        /// <summary>
        /// Quanto falta para os dois se encostarem no chão (negativo: um dentro do outro), e para que lado
        /// sai o primeiro.
        /// </summary>
        public static float Gap(float2 at, float heading, in BodyShape a, float2 to, float otherHeading, in BodyShape b, out float2 away)
        {
            float2 ha = Half(a, heading), hb = Half(b, otherHeading), a0 = at - ha, a1 = at + ha, b0 = to - hb, b1 = to + hb;
            float2 middle = at - to, best, d;
            if (Cross(a0, a1, b0, b1))
            {
                // Em cruz: sai pela ponta que está mais perto de passar.
                best = Nearest(a0, b0, b1) - a0;
                d = Nearest(a1, b0, b1) - a1;
                if (math.lengthsq(d) < math.lengthsq(best)) best = d;
                d = b0 - Nearest(b0, a0, a1);
                if (math.lengthsq(d) < math.lengthsq(best)) best = d;
                d = b1 - Nearest(b1, a0, a1);
                if (math.lengthsq(d) < math.lengthsq(best)) best = d;
                float deep = math.length(best);
                away = deep > 1e-4f ? best / deep : math.normalizesafe(middle, new float2(1f, 0f));
                return -deep - a.Radius - b.Radius;
            }
            best = a0 - Nearest(a0, b0, b1);
            d = a1 - Nearest(a1, b0, b1);
            if (math.lengthsq(d) < math.lengthsq(best)) best = d;
            d = Nearest(b0, a0, a1) - b0;
            if (math.lengthsq(d) < math.lengthsq(best)) best = d;
            d = Nearest(b1, a0, a1) - b1;
            if (math.lengthsq(d) < math.lengthsq(best)) best = d;
            float far = math.length(best);
            away = far > 1e-4f ? best / far : math.normalizesafe(middle, new float2(1f, 0f));
            return far - a.Radius - b.Radius;
        }

        public static float Gap(float2 at, float heading, in BodyShape a, float2 to, float otherHeading, in BodyShape b) => Gap(at, heading, a, to, otherHeading, b, out _);

        /// <summary>
        /// A distância que conta para um golpe: até o ponto mais perto do traço do corpo. De frente para quem anda
        /// em pé é a de sempre, de meio a meio; de lado, alcança-se o ombro; no bicho, o focinho.
        /// </summary>
        public static float Reach(float3 from, float3 to, float heading, in BodyShape body)
        {
            if (body.Along <= 0f && body.Side <= 0f) return math.distance(from, to);
            float2 h = Half(body, heading);
            float2 d = from.xz - Nearest(from.xz, to.xz - h, to.xz + h);
            return math.length(new float3(d.x, from.y - to.y, d.y));
        }

        /// <summary>O que o corpo grosso (o chefe, o sequestrador) tem a mais que uma pessoa: o alcance conta da pele dele, nos dois sentidos, senão ninguém encostaria nele.</summary>
        public static float Thick(in BodyShape body) => math.max(0f, body.Radius - 0.8f);

        /// <summary>De uma pessoa (ou de um orc) a um bicho do mundo, nos dois sentidos: o alcance conta do couro de quem é mais grosso que um lobo.</summary>
        public static float Bite(float3 person, float3 beast, float heading, in BodyShape body) => Reach(person, beast, heading, body) - math.max(0f, body.Radius - 0.5f);

        /// <summary>De frente para ele (a até uns 60 graus): o bicho morde com a boca, e não com o rabo.</summary>
        public static bool Faces(float2 at, float heading, float2 to)
        {
            math.sincos(heading, out float s, out float c);
            return math.dot(new float2(s, c), math.normalizesafe(to - at, new float2(s, c))) >= 0.5f;
        }

        /// <summary>O mesmo, de um corpo a outro: o bicho comprido também morde do focinho.</summary>
        public static float Reach(float3 from, float mine, in BodyShape me, float3 to, float heading, in BodyShape body)
        {
            if (me.Along <= 0f) return Reach(from, to, heading, body);
            if (body.Along <= 0f) return Reach(to, from, mine, me);
            float flat = math.max(0f, Gap(from.xz, mine, me, to.xz, heading, body) + me.Radius + body.Radius);
            return math.length(new float2(flat, from.y - to.y));
        }

        /// <summary>A quanto do meio do outro fica o meio de quem chega de frente pela direção dada (do outro para ele), encostando.</summary>
        public static float Contact(in BodyShape me, in BodyShape other, float heading, float2 from)
        {
            float need = me.Front + other.Radius;
            float2 h = Half(other, heading);
            float half = math.length(h);
            if (half < 1e-4f) return need;
            float c = math.abs(math.dot(from, h / half)), s = math.sqrt(math.max(0f, 1f - c * c));
            if (s > 1e-3f && need / s * c <= half) return need / s;
            return half * c + math.sqrt(math.max(0f, need * need - half * half * s * s));
        }
    }
}
