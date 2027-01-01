using Hearth.Village;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Client
{
    /// <summary>
    /// H4-6, Fúria Vulcânica: o que é partícula, em cubinhos, lendo o estado do jogo. Fogo saindo pelas
    /// frestas das escamas enquanto a fase dura; a preparação de cada especial marcada no chão e no corpo; e,
    /// como nas prévias aprovadas em 26/12, as ondas do rugido, o fogo do sopro e do cone, a poeira das
    /// pisadas, da batida e do baque, e o chão em fogo sob o cone. O magma segue como estava (a animação
    /// dele não foi decidida).
    /// </summary>
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial class DragonFuryRenderSystem : SystemBase
    {
        /// <summary>A marcação só é desenhada a até tanto da câmera.</summary>
        const float DrawReach = 220f;
        /// <summary>No máximo tantas células de chão em fogo com chama (as outras ficam só em brasa).</summary>
        const int TrailFlames = 48;

        static readonly Color Warn = new Color(2.4f, 0.55f, 0.12f), WarnDim = new Color(1.3f, 0.25f, 0.08f);

        protected override void OnCreate()
        {
            RequireForUpdate<WorldTime>();
        }

        protected override void OnUpdate()
        {
            Draw();
            CubeFx.Flush();
        }

        void Draw()
        {
            EntityManager em = EntityManager;
            Entity colony = Hearth.Voxels.Construction.Colony.Ensure(em);
            if (!em.HasComponent<DragonData>(colony) || !em.HasComponent<WorldTime>(colony)) return;
            Camera cam = Camera.main;
            float3 eye = cam != null ? (float3)cam.transform.position : float3.zero;
            double now = em.GetComponentData<WorldTime>(colony).Seconds;
            float t = (float)now;
            DragonData d = em.GetComponentData<DragonData>(colony);

            if (em.HasBuffer<DragonFireTrail>(colony))
            {
                DynamicBuffer<DragonFireTrail> trail = em.GetBuffer<DragonFireTrail>(colony);
                int flames = 0;
                for (int i = 0; i < trail.Length; i++)
                {
                    int3 c = trail[i].Cell;
                    if (math.distance((float3)c, eye) > DrawReach) continue;
                    var foot = new Vector3(c.x + 0.5f, c.y, c.z + 0.5f);
                    FireLights.Patch(2, foot + Vector3.up * 0.9f, FireLights.Blaze, 1f, 6f);
                    if (flames < TrailFlames && (c.x + c.z) % 2 == 0) { CubeFx.Fire(foot, 0.6f, t, c.x * 31 + c.z * 7, 10, 4); flames++; }
                    else CubeFx.Add(foot + Vector3.up * 0.06f, 0.5f, CubeFx.EmberSteps[(c.x + c.z) & 3], true);
                }
            }
            if (!d.Alive) return;
            float rate = em.HasComponent<ColonyClock>(colony) ? em.GetComponentData<ColonyClock>(colony).EffectiveCalendarRate : 1f;
            bool near = math.distance(DragonArt.Seen(d, now, rate), eye) <= DrawReach || cam == null;
            if (d.Fury && near)
            {
                ScaleFire(d, t, now);
                FireLights.Add(FuryId, DragonArt.Seen(d, now, rate) + new float3(0f, 6.8f, 0f), FireLights.Blaze, 1.7f * FireLights.Flicker(FuryId, t), 11f);
            }

            DragonFuryState f = em.HasComponent<DragonFuryState>(colony) ? em.GetComponentData<DragonFuryState>(colony) : default;
            if (near) After(d, now, rate);
            if (near && d.State == DragonState.Grounded && d.StunnedUntil > 0) Crash(d.Position, (float)((now - (d.StunnedUntil - DragonFuryRules.DiveStun)) / rate));
            if (near && d.State == DragonState.Grounded) Crash(d.Position, DragonArt.Thud(DragonArt.Rubro, now, rate));
            if (f.Special == DragonSpecial.None || math.distance(f.At, eye) > DrawReach) return;
            float p = f.Progress(now);
            // Pisca mais rápido perto do fim do aviso (quadrado: liga e desliga, sem esmaecer).
            bool on = Mathf.FloorToInt(t * (2f + 8f * p)) % 2 == 0;
            Color mark = on ? Warn : WarnDim;
            Vector3 head = Head(d, now);
            switch (f.Special)
            {
                case DragonSpecial.Roar:
                    Ring(f.At, f.Radius, mark, 40, Ground(f.At, d));
                    CubeFx.Smoke(head, t * 2f, 91, 1f, 10);
                    break;
                case DragonSpecial.Dive:
                    // O chão que o cone pega e o círculo onde ele cai, desde o começo do aviso até o baque.
                    DiveMark(f.At, f.Dir, f.FallsAt > 0 ? (Mathf.FloorToInt(t * 6f) % 2 == 0 ? Warn : WarnDim) : mark, f.FallsAt <= 0);
                    if (f.FallsAt <= 0) CubeFx.Sparks(head, t, 41, 4 + (int)(10 * p));
                    else
                    {
                        float blown = (float)((now - f.Starts) / rate), lasts = DragonFuryRules.DiveBlow / rate;
                        float2 side = new float2(-f.Dir.y, f.Dir.x);
                        Blow(head, f.At, side * DragonFuryRules.DiveConeFar, f.Dir * (DragonFuryRules.DiveConeLength / 2f), blown, lasts * 0.75f, 0.46f, 700);
                    }
                    break;
                case DragonSpecial.Magma:
                    if (em.HasBuffer<DragonMagmaMark>(colony))
                        foreach (DragonMagmaMark m in em.GetBuffer<DragonMagmaMark>(colony))
                        {
                            Ring(m.Centre, m.Radius, mark, 16, m.Centre.y);
                            CubeFx.Add((Vector3)(m.Centre + new float3(0f, 0.08f, 0f)), 0.5f + 0.6f * p, mark, true);
                            FireLights.Patch(3, (Vector3)m.Centre + Vector3.up * 0.9f, FireLights.Seal, 0.5f + 1.1f * p, 6f);
                        }
                    CubeFx.Sparks(head, t, 57, 10);
                    break;
                case DragonSpecial.Breath:
                    if (f.Air) Strip(f.At, f.Dir, f.Length, f.Radius * 2f, mark);
                    else Cone(f.At, f.Dir, f.Length, mark);
                    CubeFx.Sparks(head, t, 23, 12); // "inspirando"
                    FireLights.Add(BreathId, head, FireLights.Phoenix, 1.2f + 1.6f * p, 11.8f);
                    break;
                case DragonSpecial.WingBeat:
                    Ring(f.At, f.Radius, mark, 46, Ground(f.At, d));
                    // A poeira da primeira pisada; a da segunda vem com a batida.
                    Stomp(f.At, d.Heading, -1f, DragonPose.WingLead * p - DragonPose.FirstStomp);
                    break;
            }
        }

        /// <summary>Os ids das luzes do Rubro (FireLights): as frestas em chamas e o sopro que vem.</summary>
        const int FuryId = 0x52554201, BreathId = 0x52554202, BlowId = 0x52554203;

        /// <summary>O que se vê depois do efeito: as ondas do rugido, o fogo do sopro, a poeira da batida.</summary>
        void After(in DragonData d, double now, float rate)
        {
            if (!DragonArt.Released(DragonArt.Rubro, now, rate, out DragonSpecial what, out float3 at, out float heading, out float s)) return;
            var ahead = new float2(math.sin(heading), math.cos(heading));
            switch (what)
            {
                case DragonSpecial.Roar when s < 0.67f:
                {
                    float q = s / 0.67f, size = (3.5f * (1f - q) + 1f) * Unit;
                    Ring(at, DragonFuryRules.RoarReach * q, Sound, 38, Ground(at, d) + (1f + 3f * q) * Unit, size);
                    for (int k = 0; k < 23; k++)
                    {
                        float a = k * (2f * Mathf.PI / 23f);
                        CubeFx.Add(DragonArt.Point(DragonArt.Rubro, DragonPose.Head, new float3(Mathf.Cos(a) * q * 16f, 33f + Mathf.Sin(a) * q * 16f, 50f + 28f * q), d.Position, d.Heading, now), 1.8f * Unit, Sound, true);
                    }
                    break;
                }
                case DragonSpecial.Breath when s < 1.25f:
                    // No chão, o cone à frente; na passagem, a faixa embaixo dele.
                    if (d.InAir)
                        Blow(Head(d, now), d.Target, ahead * (DragonRules.BreathLength / 2f), new float2(-ahead.y, ahead.x) * (DragonRules.BreathWidth / 2f), s, 0.9f, 0.34f, 510);
                    else
                    {
                        float reach = DragonRules.GroundBreathReach;
                        float3 end = d.Position + new float3(ahead.x, 0f, ahead.y) * reach * 0.85f;
                        Blow(Head(d, now), end, new float2(-ahead.y, ahead.x) * (reach * 0.6f), ahead * (reach * 0.2f), s, 0.9f, 0.34f, 510);
                    }
                    break;
                case DragonSpecial.WingBeat when s < 1.3f:
                    Stomp(at, heading, 1f, s);
                    if (s < 0.57f) Ring(at, (15f + 58f * s / 0.57f) * Unit, Sound, 54, at.y, (2.2f * (1f - s / 0.57f) + 0.5f) * Unit);
                    for (int k = 0; k < 202; k++)
                    {
                        float age = s - 0.26f * Hash(k, 3);
                        if (age <= 0f || age >= 1f) continue;
                        float a = k * 2.4f, r = 18f + 62f * (1f - (1f - age) * (1f - age)) + 10f * Mathf.Sin(k);
                        CubeFx.Add(new Vector3(at.x, at.y, at.z) + new Vector3(r * Mathf.Cos(a), 1f + Mathf.Sin(age * Mathf.PI) * (7f + 6f * Mathf.Sin(k)), r * Mathf.Sin(a)) * Unit,
                            (1f - age) * 3.3f * Unit, k % 2 == 0 ? DustLight : DustDark, false);
                    }
                    break;
            }
        }

        /// <summary>Um voxel do dragão em blocos.</summary>
        const float Unit = VoxMesher.VoxelSize * DragonArt.Scale;
        static readonly Color Sound = new Color(1.5f, 1.3f, 0.85f);
        static readonly Color DustLight = new Color(0.75f, 0.64f, 0.51f), DustDark = new Color(0.56f, 0.47f, 0.36f), DustPale = new Color(0.92f, 0.74f, 0.47f), DustDeep = new Color(0.45f, 0.36f, 0.29f);

        /// <summary>Um sorteio de 0 a 1 para o cubo k. O math.hash sozinho é uma conta linear em k: os cubos saíam
        /// em fileiras.</summary>
        static float Hash(int k, uint salt)
        {
            uint h = math.hash(new uint2((uint)k, salt));
            h = (h ^ (h >> 16)) * 0x85EBCA6Bu;
            h = (h ^ (h >> 13)) * 0xC2B2AE35u;
            return ((h ^ (h >> 16)) & 0xFFFFFF) / 16777216f;
        }

        /// <summary>A poeira de uma pata da frente que bate no chão.</summary>
        static void Stomp(float3 at, float heading, float side, float s)
        {
            if (s <= 0f || s > 0.6f) return;
            Quaternion turn = Quaternion.Euler(0f, heading * Mathf.Rad2Deg, 0f);
            for (int k = 0; k < 50; k++)
            {
                float age = s - 0.08f * Hash(k, 5);
                if (age <= 0f || age >= 0.52f) continue;
                float a = k * 2.4f, left = 1f - age / 0.52f, r = 6f + (17f + 4f * Mathf.Sin(k)) * (1f - left * left);
                var p = new Vector3(side * 12f + r * Mathf.Cos(a), 1f + (5f + 3f * Mathf.Sin(k)) * Mathf.Sin(age * Mathf.PI / 0.52f), 18f + r * Mathf.Sin(a));
                CubeFx.Add((Vector3)at + turn * (p * Unit), 2.8f * left * Unit, k % 2 == 0 ? DustPale : DustDark, false);
            }
        }

        /// <summary>O baque da queda: a terra que salta em volta.</summary>
        public static void Crash(float3 at, float s)
        {
            if (s <= 0f || s > 0.95f) return;
            for (int k = 0; k < 300; k++)
            {
                float age = s - 0.23f * Hash(k, 7);
                if (age <= 0f || age >= 0.72f) continue;
                float a = Hash(k, 11) * 2f * Mathf.PI, v = 7f + 18f * Hash(k, 13), left = 1f - age / 0.72f;
                var p = new Vector3(Mathf.Cos(a) * (17f + age * 78f), 1f + v * Mathf.Sin(age * Mathf.PI / 0.72f), Mathf.Sin(a) * (25f + age * 76f));
                CubeFx.Add((Vector3)at + p * Unit, 6f * left * Unit, k % 3 == 0 ? DustLight : k % 3 == 1 ? DustPale : DustDeep, false);
            }
        }

        /// <summary>As quatro cores do sopro na prévia, do meio para a borda, cada uma em três tons: são tantos cubos
        /// juntos que, num tom só (ou no brilho das chamas pequenas), eles viram uma mancha lisa.</summary>
        static readonly Color[] BlowSteps = Shades(new Color(1f, 0.96f, 0.67f), new Color(1f, 0.81f, 0.22f), new Color(1f, 0.53f, 0.11f), new Color(0.93f, 0.27f, 0.09f));

        static Color[] Shades(params Color[] steps)
        {
            var all = new Color[steps.Length * 3];
            for (int i = 0; i < all.Length; i++) { Color c = steps[i / 3] * (1.15f - 0.2f * (i % 3)); c.a = 1f; all[i] = c; }
            return all;
        }

        /// <summary>
        /// O fogo que sai da boca e cai num pedaço do chão: cubos que crescem no caminho, amarelos no meio e
        /// vermelhos nas bordas. `across` e `along` são as meias larguras do chão pego; `s` os segundos desde que
        /// começou, `lasts` quanto dura, `flight` quanto cada cubo leva da boca ao chão.
        /// </summary>
        static void Blow(Vector3 mouth, float3 ground, float2 across, float2 along, float s, float lasts, float flight, int cubes)
        {
            if (s < 0f || s > lasts + flight) return;
            // A luz do sopro: uma perto da boca enquanto ele sopra, outra no chão que ele pega.
            float lit = Mathf.Clamp01(s / 0.12f) * Mathf.Clamp01((lasts + flight - s) / 0.3f);
            FireLights.Add(BlowId, Vector3.Lerp(mouth, ground, 0.25f), FireLights.Phoenix, 2.2f * lit, 11.8f);
            FireLights.Add(BlowId + 1, (Vector3)ground + Vector3.up * 1.6f, FireLights.Blaze, 2.2f * lit, 11.8f);
            for (int k = 0; k < cubes; k++)
            {
                float turn = s / flight + k * 0.618033f, age = turn - Mathf.Floor(turn), born = s - age * flight;
                if (born < 0f || born > lasts) continue;
                float x = Hash(k, 17) * 2f - 1f, z = Hash(k, 19) * 2f - 1f, q = Hash(k, 23) * 2f - 1f;
                float2 to = ground.xz + across * x + along * z;
                Vector3 p = Vector3.Lerp(mouth, new Vector3(to.x, ground.y + 0.4f, to.y), age);
                p.y += Mathf.Sin(Mathf.PI * age) * (q * 10f - 1f) * Unit;
                p.y = Mathf.Max(p.y, ground.y + 0.2f);
                int step = Mathf.Clamp((int)((Mathf.Abs(x) + Mathf.Abs(q) + age) * 1.44f), 0, 3);
                CubeFx.Add(p, (3f + 5f * age) * Unit, BlowSteps[step * 3 + k % 3], true);
            }
        }

        /// <summary>O aviso da queda: o contorno do cone no chão (no preparo) e o círculo do baque.</summary>
        static void DiveMark(float3 at, float2 along, Color color, bool cone)
        {
            Ring(at, DragonFuryRules.DiveCrashReach, color, 28, at.y);
            if (!cone) return;
            float2 side = new float2(-along.y, along.x);
            const float half = DragonFuryRules.DiveConeLength / 2f;
            void Dot(float2 p) => CubeFx.Add(new Vector3(p.x, at.y + 0.08f, p.y), 0.3f, color, true);
            for (float u = -half; u <= half; u += 1f)
            {
                float w = math.lerp(DragonFuryRules.DiveConeNear, DragonFuryRules.DiveConeFar, u / (2f * half) + 0.5f);
                Dot(at.xz + along * u + side * w);
                Dot(at.xz + along * u - side * w);
            }
            for (float v = -DragonFuryRules.DiveConeFar + 1f; v < DragonFuryRules.DiveConeFar; v += 1f) Dot(at.xz + along * half + side * v);
            for (float v = -DragonFuryRules.DiveConeNear + 0.75f; v < DragonFuryRules.DiveConeNear; v += 0.75f) Dot(at.xz - along * half + side * v);
        }

        /// <summary>O chão sob o dragão (no ar, 8 abaixo dele).</summary>
        static float Ground(float3 at, in DragonData d) => d.InAir ? d.Target.y : at.y;

        static Vector3 Head(in DragonData d, double now) => DragonArt.Point(DragonArt.Rubro, DragonPose.Head, DragonArt.Mouth, d.Position, d.Heading, now);

        /// <summary>Onde o fogo sai do Rubro (voxels do estudo, medidos no modelo): sete pontos na linha
        /// do dorso e um de cada lado, alternados, na pele do flanco, cada um no osso que o leva.</summary>
        static readonly float3[] Back =
        {
            new float3(0f, 26f, -26f), new float3(0f, 28f, -17f), new float3(0f, 28f, -8f), new float3(0f, 28f, 1f),
            new float3(0f, 32f, 10f), new float3(0f, 36f, 19f), new float3(0f, 47f, 28f),
        };
        static readonly float3[] Flank =
        {
            new float3(9f, 16f, -26f), new float3(-11f, 16f, -17f), new float3(17f, 16f, -8f), new float3(-13f, 16f, 1f),
            new float3(17f, 16f, 10f), new float3(-7f, 16f, 19f), new float3(8f, 24f, 28f),
        };
        static int BoneAt(float z) => z < -20f ? DragonPose.Tail : z > 24f ? DragonPose.Head : z > 14f ? DragonPose.Neck : DragonPose.Body;
        /// <summary>O tamanho das chamas (blocos): o Rubro tem uns 15 de comprido, e a fase tem de se ler de longe.</summary>
        const float BackFire = 1.5f, FlankFire = 0.9f;

        /// <summary>O fogo pelas frestas: brasas no dorso e nos flancos, ao longo do corpo.</summary>
        public static void ScaleFire(in DragonData d, float t, double now)
        {
            for (int k = 0; k < Back.Length; k++)
            {
                int bone = BoneAt(Back[k].z);
                CubeFx.Fire(DragonArt.Point(DragonArt.Rubro, bone, Back[k], d.Position, d.Heading, now), BackFire, t, 700 + k, 12, 5);
                CubeFx.Fire(DragonArt.Point(DragonArt.Rubro, bone, Flank[k], d.Position, d.Heading, now), FlankFire, t, 720 + k, 8, 2);
            }
        }

        static void Ring(float3 centre, float radius, Color color, int cubes, float y, float size = 0.3f)
        {
            for (int k = 0; k < cubes; k++)
            {
                float a = k * (2f * Mathf.PI / cubes);
                CubeFx.Add(new Vector3(centre.x + Mathf.Cos(a) * radius, y + 0.08f, centre.z + Mathf.Sin(a) * radius), size, color, true);
            }
        }

        static void Strip(float3 centre, float2 along, float length, float width, Color color)
        {
            float2 side = new float2(-along.y, along.x);
            for (float u = -length / 2f; u <= length / 2f; u += 1f)
            for (int s = -1; s <= 1; s += 2)
            {
                float2 p = centre.xz + along * u + side * (s * width / 2f);
                CubeFx.Add(new Vector3(p.x, centre.y + 0.08f, p.y), 0.3f, color, true);
            }
        }

        static void Cone(float3 from, float2 facing, float length, Color color)
        {
            for (float u = 1f; u <= length; u += 1f)
            for (int s = -1; s <= 1; s += 2)
            {
                // A borda do cone do sopro no chão (cos 0,7: uns 45° para cada lado).
                float2 dir = new float2(facing.x * 0.7f - facing.y * 0.714f * s, facing.y * 0.7f + facing.x * 0.714f * s);
                float2 p = from.xz + dir * u;
                CubeFx.Add(new Vector3(p.x, from.y + 0.08f, p.y), 0.3f, color, true);
            }
        }
    }
}
