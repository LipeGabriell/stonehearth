using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Os especiais da Fúria Vulcânica (H4-6, aprovada em 22/12). Não vai em número para
    /// fora deste arquivo além do save (o valor é o índice).</summary>
    public enum DragonSpecial : byte
    {
        None = 0,
        /// <summary>O rugido: intimida os lutadores ao alcance.</summary>
        Roar = 1,
        /// <summary>O mergulho (do ar): fere quem está na linha e deixa um rastro de fogo.</summary>
        Dive = 2,
        /// <summary>As explosões de magma (do ar): áreas marcadas no chão antes do impacto.</summary>
        Magma = 3,
        /// <summary>O sopro (passagem no ar, ou o cone no chão), mais frequente na fúria.</summary>
        Breath = 4,
        /// <summary>As asas na decolagem: empurram quem está perto.</summary>
        WingBeat = 5,
    }

    /// <summary>
    /// Os números da Fúria Vulcânica. Os valores são DE TESTE (o Felipe balanceia em jogo): tempos
    /// de aviso, recargas, danos (fração da vida do aldeão, como o sopro), alcances (blocos) e a
    /// duração da intimidação.
    /// </summary>
    public static class DragonFuryRules
    {
        /// <summary>A fase começa com a vida a tanto da máxima (300 de 600). A Ira não entra.</summary>
        public const float FuryAt = 0.5f;
        /// <summary>Até tanto acima ou abaixo do ponto atingido (quem está num andar muito diferente escapa).</summary>
        public const float HitHeight = 3f;

        // O rugido.
        public const float RoarWarn = 2.5f, RoarCooldown = 30f, RoarReach = 14f, RoarHeight = 12f;
        /// <summary>A intimidação dura tanto; com Coragem de luta a partir de tanto, só uma parte.</summary>
        public const float DreadSeconds = 10f, BraveShare = 0.5f;
        public const int BraveCourage = 60;
        /// <summary>O intimidado se afasta até tanto do dragão (e não bate nele).</summary>
        public const float CowerDistance = 18f;

        // O mergulho.
        public const float DiveWarn = 3f, DiveCooldown = 25f, DiveLength = 16f, DiveWidth = 3f, DiveHurt = 0.25f;
        /// <summary>Na preparação ele sobe tanto (a "tomada de impulso"); escolhe quem está a até tanto do alvo do ataque.</summary>
        public const float DiveRise = 6f, DiveReach = 24f;
        /// <summary>O rastro arde tanto tempo e tira tanto por segundo de quem pisa nele.</summary>
        public const float TrailSeconds = 20f, TrailHurtPerSecond = 0.1f;
        /// <summary>O rastro queima a madeira de tanto abaixo a tanto acima do chão da linha.</summary>
        public const int TrailBurnBelow = 2, TrailBurnAbove = 3;
        /// <summary>No máximo tantas células de rastro ao mesmo tempo (as mais velhas apagam antes).</summary>
        public const int TrailMax = 256;

        // O magma.
        public const float MagmaWarn = 4f, MagmaCooldown = 20f, MagmaRadius = 2.5f, MagmaHurt = 0.35f, MagmaReach = 20f;
        public const int MagmaCount = 3, MagmaBurnRadius = 2;

        // O sopro (fora da fúria: a passagem a cada 15 s, o cone a cada 12 s, sem aviso).
        public const float BreathWarn = 1.5f, FuryPassSeconds = 9f, FuryGroundBreathSeconds = 7f;
        /// <summary>Passagens de sopro num ataque na fúria (fora dela, 3).</summary>
        public const int FuryPasses = 5;

        // As asas na decolagem.
        public const float WingWarn = 2f, WingReach = 8f, WingHeight = 10f;
        public const int WingPushCells = 4;
    }

    /// <summary>
    /// O especial em preparação (qual, onde, quando acaba) e as recargas. Com Special = None, nada
    /// se prepara. Quem olha sabe o que vem: o cliente desenha a área (At, Dir, Radius, Length).
    /// </summary>
    public struct DragonFuryState : IComponentData
    {
        public DragonSpecial Special;
        /// <summary>Do ar (mergulho, magma, a passagem de sopro): cancelado se ele cai.</summary>
        public bool Air;
        public float3 At;
        public float2 Dir;
        public float Radius, Length;
        public double Starts, Ends;
        public double NextRoar, NextDive, NextMagma;
        /// <summary>Os sorteios da fase já feitos (o hash do próximo; não toca o gerador de ninguém).</summary>
        public uint Rolls;

        public float Progress(double now) => Ends > Starts ? math.saturate((float)((now - Starts) / (Ends - Starts))) : 1f;
    }

    /// <summary>Uma área de magma marcada no chão: cai em LandsAt.</summary>
    [InternalBufferCapacity(4)]
    public struct DragonMagmaMark : IBufferElementData
    {
        public float3 Centre;
        public float Radius;
        public double LandsAt;
    }

    /// <summary>Uma célula do rastro de fogo do mergulho, acesa até Until.</summary>
    [InternalBufferCapacity(16)]
    public struct DragonFireTrail : IBufferElementData
    {
        public int3 Cell;
        public double Until;
    }

    /// <summary>Um intimidado pelo rugido (pelo id do aldeão) até Until: não bate no dragão e se
    /// afasta dele. Fica num buffer do colono, não no aldeão: pôr e tirar não muda a estrutura de
    /// ninguém (sem pico no quadro do rugido nem no fim do prazo).</summary>
    [InternalBufferCapacity(8)]
    public struct DragonDread : IBufferElementData
    {
        public int Id;
        public double Until;
    }

    /// <summary>Empurrado pelas asas neste quadro: o aldeão larga o que fazia (o VillagerSystem tira a marca).</summary>
    public struct DragonShoved : IComponentData { }

    /// <summary>
    /// A Fúria Vulcânica do dragão (H4-6, segunda fase): liga uma vez, quando a vida passa de 50%
    /// para baixo, e fica até ele fugir ou morrer. A Ira não a liga nem a desliga. Cada especial tem
    /// uma preparação com tempo de aviso (o estado legível) e só então faz efeito; nada do ar
    /// enquanto ele está caído. O fogo do rastro e das explosões passa pelo fogo do jogo
    /// (Lava.Request Ignite, BurningPart → Fire.Burned).
    /// </summary>
    public static class DragonFury
    {
        /// <summary>Tests: só este especial é escolhido (quando está pronto); null, o sorteio.</summary>
        public static DragonSpecial? ForcedPick;

        public static DragonFuryState Get(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            return em.HasComponent<DragonFuryState>(colony) ? em.GetComponentData<DragonFuryState>(colony) : default;
        }

        public static void Set(EntityManager em, in DragonFuryState f)
        {
            Entity colony = Colony.Ensure(em);
            if (em.HasComponent<DragonFuryState>(colony)) em.SetComponentData(colony, f);
            else em.AddComponentData(colony, f);
        }

        static bool s_warm;

        /// <summary>
        /// Compila de antemão (ao criar o sistema do dragão) o código da fúria e do sopro: sem isso,
        /// a primeira vez que cada especial faz efeito o quadro leva de 10 a 20 ms a mais (o Mono
        /// compilando). Uma vez por sessão.
        /// </summary>
        public static void Warm()
        {
            if (s_warm) return;
            s_warm = true;
            foreach (System.Type t in new[] { typeof(DragonFury), typeof(DragonSystem), typeof(Fire), typeof(Thoughts), typeof(Lives) })
                foreach (System.Reflection.MethodInfo m in t.GetMethods(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly))
                {
                    if (m.IsAbstract || m.ContainsGenericParameters) continue;
                    try { System.Runtime.CompilerServices.RuntimeHelpers.PrepareMethod(m.MethodHandle); }
                    catch (System.Exception) { }
                }
        }

        /// <summary>Sem especial, sem recargas, sem áreas marcadas (o rastro aceso apaga no prazo dele).</summary>
        public static void Reset(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            if (em.HasComponent<DragonFuryState>(colony)) em.SetComponentData(colony, default(DragonFuryState));
            ClearMarks(em);
        }

        public static bool Preparing(EntityManager em) => Get(em).Special != DragonSpecial.None;

        public static bool Dreaded(EntityManager em, Entity v, double now) => DreadUntil(em, v) > now;

        /// <summary>Até quando está intimidado (0: não está).</summary>
        public static double DreadUntil(EntityManager em, Entity v)
        {
            Entity colony = Colony.Ensure(em);
            if (!em.HasBuffer<DragonDread>(colony) || !em.Exists(v) || !em.HasComponent<Villager>(v)) return 0;
            DynamicBuffer<DragonDread> all = em.GetBuffer<DragonDread>(colony);
            if (all.Length == 0) return 0;
            int id = em.GetComponentData<Villager>(v).Id;
            for (int i = 0; i < all.Length; i++) if (all[i].Id == id) return all[i].Until;
            return 0;
        }

        /// <summary>Intimida até tal hora (o mais tarde dos dois, se já estava).</summary>
        public static void Frighten(EntityManager em, Entity v, double until)
        {
            Entity colony = Colony.Ensure(em);
            DynamicBuffer<DragonDread> all = em.HasBuffer<DragonDread>(colony) ? em.GetBuffer<DragonDread>(colony) : em.AddBuffer<DragonDread>(colony);
            int id = em.GetComponentData<Villager>(v).Id;
            for (int i = 0; i < all.Length; i++)
                if (all[i].Id == id) { DragonDread d = all[i]; d.Until = math.max(d.Until, until); all[i] = d; return; }
            all.Add(new DragonDread { Id = id, Until = until });
        }

        /// <summary>O nome do especial para a ficha.</summary>
        public static string Name(DragonSpecial s) => s switch
        {
            DragonSpecial.Roar => "rugido",
            DragonSpecial.Dive => "mergulho",
            DragonSpecial.Magma => "explosões de magma",
            DragonSpecial.Breath => "sopro",
            DragonSpecial.WingBeat => "asas na decolagem",
            _ => "",
        };

        /// <summary>O limiar (de Dragon.Hurt): com a vida a 50% ou menos, a fase liga, uma vez só.</summary>
        public static void Check(EntityManager em, ref DragonData d, double now)
        {
            if (d.Fury || !d.Alive || d.Health > DragonRules.Health * DragonFuryRules.FuryAt) return;
            d.Fury = true;
            d.FurySince = now;
            Alerts.Warn(em, $"{d.Name} entrou em Fúria Vulcânica!", (int3)math.floor(d.Position));
        }

        static uint Seed(in DragonData d) => math.hash(new int3(d.Nest.x, d.Nest.y, d.Nest.z));

        static uint Roll(ref DragonFuryState f, in DragonData d, uint salt) => math.hash(new uint3(f.Rolls++, Seed(d), salt));

        static bool Fighting(in DragonData d) => d.State == DragonState.Raiding || d.State == DragonState.Grounded || d.State == DragonState.Awake;

        // ------------------------------------------------------------------ o quadro

        /// <summary>
        /// O que corre sempre (até depois de ele fugir): o rastro apaga no prazo e queima quem pisa
        /// nele; a intimidação acaba no prazo.
        /// </summary>
        public static void Upkeep(EntityManager em, float dt, double now)
        {
            Entity colony = Colony.Ensure(em);
            if (em.HasBuffer<DragonDread>(colony))
            {
                DynamicBuffer<DragonDread> dread = em.GetBuffer<DragonDread>(colony);
                for (int i = dread.Length - 1; i >= 0; i--) if (dread[i].Until <= now) dread.RemoveAt(i);
            }
            if (!em.HasBuffer<DragonFireTrail>(colony)) return;
            DynamicBuffer<DragonFireTrail> trail = em.GetBuffer<DragonFireTrail>(colony);
            for (int i = trail.Length - 1; i >= 0; i--) if (trail[i].Until <= now) trail.RemoveAt(i);
            if (trail.Length == 0) return;
            var cells = new NativeHashSet<int3>(trail.Length, Allocator.Temp);
            for (int i = 0; i < trail.Length; i++) cells.Add(trail[i].Cell);
            using (var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerBody), typeof(VillagerNeeds)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity v in all)
                {
                    if (em.HasComponent<Travelling>(v) || em.HasComponent<Away>(v) || em.HasComponent<KnockedOut>(v)) continue;
                    if (!cells.Contains(em.GetComponentData<VillagerBody>(v).Feet)) continue;
                    Burn(em, v, DragonFuryRules.TrailHurtPerSecond * dt, now, thought: false);
                }
            cells.Dispose();
        }

        /// <summary>
        /// Depois do estado do dragão, a cada quadro: o especial em preparação avança (e é cancelado
        /// se não cabe mais: do ar com ele caído), faz efeito no fim do aviso; sem nenhum, na fúria e
        /// lutando, sorteia o próximo entre os prontos.
        /// </summary>
        public static void Specials(EntityManager em, ref DragonData d, double now)
        {
            DragonFuryState f = Get(em);
            if (f.Special != DragonSpecial.None)
            {
                bool wings = f.Special == DragonSpecial.WingBeat;
                bool valid = d.Alive && (!f.Air || d.InAir) && (wings ? d.State == DragonState.Sleeping || d.State == DragonState.Grounded : Fighting(d));
                if (!valid) { Cancel(em, ref f, ref d); Set(em, f); return; }
                if (wings) return; // a decolagem resolve (TakeOff)
                if (f.Special == DragonSpecial.Dive) d.Position = d.Target + new float3(0f, 8f + DragonFuryRules.DiveRise * f.Progress(now), 0f);
                if (now < f.Ends) return;
                Resolve(em, ref d, ref f, now);
                f.Special = DragonSpecial.None;
                Set(em, f);
                return;
            }
            if (!d.Fury || !d.Alive || !Fighting(d)) return;
            Choose(em, ref d, ref f, now);
            Set(em, f);
        }

        /// <summary>Some o que se preparava (e as áreas marcadas do magma).</summary>
        static void Cancel(EntityManager em, ref DragonFuryState f, ref DragonData d)
        {
            if (f.Special == DragonSpecial.Magma) ClearMarks(em);
            if (f.Special == DragonSpecial.Dive && d.InAir) d.Position = d.Target + new float3(0f, 8f, 0f);
            f.Special = DragonSpecial.None;
            f.Air = false;
        }

        static void ClearMarks(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            if (em.HasBuffer<DragonMagmaMark>(colony)) em.GetBuffer<DragonMagmaMark>(colony).Clear();
        }

        /// <summary>
        /// A decolagem na fúria (do ninho ou depois de cair): as asas abrem (o aviso) e, no fim, empurram
        /// quem está perto. True quando ele pode subir. Fora da fúria, sobe na hora.
        /// </summary>
        public static bool TakeOff(EntityManager em, ref DragonData d, double now)
        {
            if (!d.Fury) return true;
            DragonFuryState f = Get(em);
            if (f.Special == DragonSpecial.WingBeat)
            {
                if (now < f.Ends) return false;
                WingBlast(em, f.At, now);
                f.Special = DragonSpecial.None;
                Set(em, f);
                return true;
            }
            if (f.Special != DragonSpecial.None) return false; // termina o que preparava
            Begin(ref f, ref d, DragonSpecial.WingBeat, d.Position, float2.zero, DragonFuryRules.WingReach, 0f, false, DragonFuryRules.WingWarn, now);
            Set(em, f);
            return false;
        }

        static void Begin(ref DragonFuryState f, ref DragonData d, DragonSpecial s, float3 at, float2 dir, float radius, float length, bool air, float warn, double now)
        {
            f.Special = s;
            f.At = at;
            f.Dir = dir;
            f.Radius = radius;
            f.Length = length;
            f.Air = air;
            f.Starts = now;
            f.Ends = now + warn;
            d.Doing = "prepara " + Name(s);
        }

        struct Person
        {
            public Entity Entity;
            public float3 Position;
            public bool Fighter;
        }

        static void People(EntityManager em, List<Person> into)
        {
            into.Clear();
            using var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerBody));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in all)
            {
                if (em.HasComponent<Travelling>(v) || em.HasComponent<Away>(v) || em.HasComponent<KnockedOut>(v)) continue;
                if (em.GetComponentData<Villager>(v).IsTrader) continue;
                into.Add(new Person { Entity = v, Position = em.GetComponentData<VillagerBody>(v).Position, Fighter = Combat.Fighter(em, v) });
            }
        }

        static readonly List<Person> s_people = new List<Person>(), s_near = new List<Person>();

        static bool Within(float3 a, float3 b, float reach, float height) =>
            math.distancesq(a.xz, b.xz) <= reach * reach && math.abs(a.y - b.y) <= height;

        static void Choose(EntityManager em, ref DragonData d, ref DragonFuryState f, double now)
        {
            People(em, s_people);
            bool air = d.State == DragonState.Raiding;
            var ready = new FixedList32Bytes<byte>();
            if (now >= f.NextRoar)
                foreach (Person p in s_people)
                    if (p.Fighter && Within(p.Position, d.Position, DragonFuryRules.RoarReach, DragonFuryRules.RoarHeight)) { ready.Add((byte)DragonSpecial.Roar); break; }
            int nearTarget = -1;
            float best = float.MaxValue;
            for (int i = 0; i < s_people.Count; i++)
            {
                float dist = math.distance(s_people[i].Position.xz, d.Target.xz);
                if (dist < best) { best = dist; nearTarget = i; }
            }
            if (air && !d.Trapped)
            {
                if (now >= f.NextDive && nearTarget >= 0 && best <= DragonFuryRules.DiveReach) ready.Add((byte)DragonSpecial.Dive);
                if (now >= f.NextMagma && nearTarget >= 0 && best <= DragonFuryRules.MagmaReach) ready.Add((byte)DragonSpecial.Magma);
                if (now >= math.max(d.NextBreath, d.Since + DragonFuryRules.FuryPassSeconds)) ready.Add((byte)DragonSpecial.Breath);
            }
            int nearMe = -1;
            float bestMe = float.MaxValue;
            for (int i = 0; i < s_people.Count; i++)
            {
                float dist = math.distance(s_people[i].Position.xz, d.Position.xz);
                if (dist < bestMe) { bestMe = dist; nearMe = i; }
            }
            if (!air && now >= d.NextBreath && nearMe >= 0 && bestMe <= DragonRules.GroundBreathReach) ready.Add((byte)DragonSpecial.Breath);
            if (ready.Length == 0) return;
            var pick = (DragonSpecial)ready[(int)(Roll(ref f, d, 0xF0A1u) % (uint)ready.Length)];
            if (ForcedPick.HasValue)
            {
                bool there = false;
                for (int i = 0; i < ready.Length; i++) there |= ready[i] == (byte)ForcedPick.Value;
                if (!there) return;
                pick = ForcedPick.Value;
            }
            switch (pick)
            {
                case DragonSpecial.Roar:
                    Begin(ref f, ref d, pick, d.Position, float2.zero, DragonFuryRules.RoarReach, 0f, false, DragonFuryRules.RoarWarn, now);
                    break;
                case DragonSpecial.Dive:
                {
                    float3 p = s_people[nearTarget].Position;
                    float a = (Roll(ref f, d, 0xD17Eu) % 628u) / 100f;
                    float2 dir = math.normalizesafe(p.xz - d.Target.xz, new float2(math.sin(a), math.cos(a)));
                    Begin(ref f, ref d, pick, new float3(p.x, math.floor(p.y + 0.01f), p.z), dir, DragonFuryRules.DiveWidth / 2f, DragonFuryRules.DiveLength, true, DragonFuryRules.DiveWarn, now);
                    d.Heading = math.atan2(dir.x, dir.y);
                    break;
                }
                case DragonSpecial.Magma:
                    Begin(ref f, ref d, pick, d.Target, float2.zero, DragonFuryRules.MagmaRadius, 0f, true, DragonFuryRules.MagmaWarn, now);
                    Mark(em, ref f, d, now);
                    break;
                case DragonSpecial.Breath when air:
                {
                    float a = d.Passes * (math.PI / DragonFuryRules.FuryPasses) + (Roll(ref f, d, 0xB2E7u) % 628u) / 100f;
                    float2 dir = new float2(math.sin(a), math.cos(a));
                    Begin(ref f, ref d, pick, d.Target, dir, DragonRules.BreathWidth / 2f, DragonRules.BreathLength, true, DragonFuryRules.BreathWarn, now);
                    d.Heading = a;
                    break;
                }
                default:
                {
                    float3 to = s_people[nearMe].Position;
                    float2 dir = math.normalizesafe(to.xz - d.Position.xz, new float2(math.sin(d.Heading), math.cos(d.Heading)));
                    d.Heading = math.atan2(dir.x, dir.y);
                    Begin(ref f, ref d, DragonSpecial.Breath, d.Position, dir, 0f, DragonRules.GroundBreathReach, false, DragonFuryRules.BreathWarn, now);
                    break;
                }
            }
        }

        /// <summary>As áreas do magma: onde estão as pessoas mais perto do alvo agora (até 3), e o
        /// que faltar em volta do alvo, pelo hash da fase.</summary>
        static void Mark(EntityManager em, ref DragonFuryState f, in DragonData d, double now)
        {
            Entity colony = Colony.Ensure(em);
            DynamicBuffer<DragonMagmaMark> marks = em.HasBuffer<DragonMagmaMark>(colony) ? em.GetBuffer<DragonMagmaMark>(colony) : em.AddBuffer<DragonMagmaMark>(colony);
            marks.Clear();
            List<Person> near = s_near;
            near.Clear();
            foreach (Person p in s_people)
                if (math.distance(p.Position.xz, d.Target.xz) <= DragonFuryRules.MagmaReach) near.Add(p);
            float3 target = d.Target;
            near.Sort((a, b) => math.distancesq(a.Position.xz, target.xz).CompareTo(math.distancesq(b.Position.xz, target.xz)));
            VoxelReader w = VoxelReader.Create(em);
            for (int k = 0; k < DragonFuryRules.MagmaCount; k++)
            {
                float3 at;
                if (k < near.Count) at = new float3(near[k].Position.x, math.floor(near[k].Position.y + 0.01f), near[k].Position.z);
                else
                {
                    float a = (Roll(ref f, d, 0x3A6Au + (uint)k) % 628u) / 100f;
                    float r = 3f + Roll(ref f, d, 0x3A6Bu + (uint)k) % (uint)math.max(1f, DragonFuryRules.MagmaReach - 3f);
                    int2 col = (int2)math.floor(target.xz + new float2(math.sin(a), math.cos(a)) * r);
                    at = Nav.TryStandNear(ref w, col, (int)math.floor(target.y), 6, out int3 feet) ? VillagerBody.Centre(feet) : new float3(col.x + 0.5f, math.floor(target.y), col.y + 0.5f);
                }
                marks.Add(new DragonMagmaMark { Centre = at, Radius = DragonFuryRules.MagmaRadius, LandsAt = f.Ends });
            }
        }

        static void Resolve(EntityManager em, ref DragonData d, ref DragonFuryState f, double now)
        {
            switch (f.Special)
            {
                case DragonSpecial.Roar:
                    Intimidate(em, f.At, now);
                    f.NextRoar = now + DragonFuryRules.RoarCooldown;
                    break;
                case DragonSpecial.Dive:
                    DiveStrike(em, f.At, f.Dir, now);
                    d.Position = d.Target + new float3(0f, 8f, 0f);
                    f.NextDive = now + DragonFuryRules.DiveCooldown;
                    break;
                case DragonSpecial.Magma:
                {
                    Entity colony = Colony.Ensure(em);
                    if (em.HasBuffer<DragonMagmaMark>(colony))
                    {
                        var landing = em.GetBuffer<DragonMagmaMark>(colony).ToNativeArray(Allocator.Temp);
                        em.GetBuffer<DragonMagmaMark>(colony).Clear();
                        foreach (DragonMagmaMark m in landing) Explode(em, m.Centre, m.Radius, now);
                        landing.Dispose();
                    }
                    f.NextMagma = now + DragonFuryRules.MagmaCooldown;
                    break;
                }
                case DragonSpecial.Breath:
                    if (f.Air)
                    {
                        DragonSystem.Breath(em, f.At, f.Dir, now);
                        d.Passes++;
                        d.NextBreath = now + DragonFuryRules.FuryPassSeconds;
                    }
                    else
                    {
                        DragonSystem.Cone(em, f.At, f.Dir, now);
                        d.NextBreath = now + DragonFuryRules.FuryGroundBreathSeconds;
                    }
                    break;
            }
            f.Air = false;
            d.Doing = "em Fúria Vulcânica";
        }

        // ------------------------------------------------------------------ os efeitos

        /// <summary>O rugido: os lutadores ao alcance ficam intimidados (menos tempo com Coragem alta) e pensam nele.</summary>
        public static int Intimidate(EntityManager em, float3 at, double now)
        {
            People(em, s_people);
            int n = 0;
            foreach (Person p in s_people)
            {
                if (!p.Fighter || !Within(p.Position, at, DragonFuryRules.RoarReach, DragonFuryRules.RoarHeight)) continue;
                Villager who = em.GetComponentData<Villager>(p.Entity);
                float secs = DragonFuryRules.DreadSeconds * (Lives.FightCourage(em, p.Entity, who) >= DragonFuryRules.BraveCourage ? DragonFuryRules.BraveShare : 1f);
                double until = now + secs;
                Frighten(em, p.Entity, until);
                BackAway(em, p.Entity, at);
                Thoughts.Add(em, p.Entity, ThoughtKind.DragonRoar, now);
                n++;
            }
            return n;
        }

        /// <summary>O intimidado recua na hora: a ordem de andar do jogo (como quem foge de um ataque) para
        /// um ponto longe do dragão; o VillagerSystem o mantém longe até o prazo (TryCower).</summary>
        static void BackAway(EntityManager em, Entity v, float3 dragon)
        {
            VillagerSystem sim = em.World.GetExistingSystemManaged<VillagerSystem>();
            if (sim == null) return;
            VillagerBody body = em.GetComponentData<VillagerBody>(v);
            float2 away = math.normalizesafe(body.Position.xz - dragon.xz, new float2(1f, 0f));
            float dist = math.distance(body.Position.xz, dragon.xz);
            VoxelReader w = VoxelReader.Create(em);
            for (float step = math.max(3f, DragonFuryRules.CowerDistance - dist + 1f); step >= 3f; step -= 2f)
                if (Nav.TryStandNear(ref w, body.Feet.xz + (int2)math.round(away * step), body.Feet.y, 2, out int3 goal))
                {
                    sim.OrderMove(v, goal);
                    return;
                }
        }

        /// <summary>Tira da vida (a armadura de escamas, metade); a 2% cai.</summary>
        static void Burn(EntityManager em, Entity v, float hurt, double now, bool thought)
        {
            bool scales = em.HasComponent<Equipment>(v) && em.GetComponentData<Equipment>(v).Scales;
            VillagerNeeds n = em.GetComponentData<VillagerNeeds>(v);
            n.Health = math.max(0f, n.Health - hurt * (scales ? 0.5f : 1f));
            em.SetComponentData(v, n);
            if (thought) Thoughts.Add(em, v, ThoughtKind.DragonFire, now);
            if (n.Health <= 0.02f) Defense.KnockDown(em, v, now);
        }

        /// <summary>
        /// O mergulho: quem está na linha (16 × 3 a partir do ponto marcado) ao relento perde 25%; a
        /// linha vira rastro de fogo por 20 s e a madeira dela (blocos e peças) pega fogo; pedra fica.
        /// </summary>
        public static void DiveStrike(EntityManager em, float3 at, float2 along, double now)
        {
            Entity colony = Colony.Ensure(em);
            VoxelReader w = VoxelReader.Create(em);
            float half = DragonFuryRules.DiveLength / 2f;
            float2 side = new float2(-along.y, along.x);
            int y0 = (int)math.floor(at.y);
            var columns = new NativeHashSet<int2>(64, Allocator.Temp);
            for (float u = -half; u <= half; u += 0.5f)
                columns.Add((int2)math.floor(at.xz + along * u));
            DynamicBuffer<DragonFireTrail> trail = em.HasBuffer<DragonFireTrail>(colony) ? em.GetBuffer<DragonFireTrail>(colony) : em.AddBuffer<DragonFireTrail>(colony);
            foreach (int2 col in columns)
            {
                for (int y = y0 - DragonFuryRules.TrailBurnBelow; y <= y0 + DragonFuryRules.TrailBurnAbove; y++)
                {
                    var c = new int3(col.x, y, col.y);
                    if (Lava.Burns(w.Block(c))) Lava.Request(em, new LavaRequest { Voxel = c, Kind = LavaRequestKind.Ignite });
                }
                int3 cell = Nav.TryStandNear(ref w, col, y0, DragonFuryRules.TrailBurnAbove, out int3 feet) ? feet : new int3(col.x, y0, col.y);
                trail = em.GetBuffer<DragonFireTrail>(colony);
                if (trail.Length >= DragonFuryRules.TrailMax) trail.RemoveAt(0);
                trail.Add(new DragonFireTrail { Cell = cell, Until = now + DragonFuryRules.TrailSeconds });
            }
            // As peças de madeira na linha.
            using (var q = em.CreateEntityQuery(typeof(MechanicalPart)))
            using (var parts = q.ToEntityArray(Allocator.Temp))
            {
                var cells = new NativeList<int3>(16, Allocator.Temp);
                foreach (Entity e in parts)
                {
                    MechanicalPart p = em.GetComponentData<MechanicalPart>(e);
                    if (!Fire.Wooden(p.Kind) || em.HasComponent<BurningPart>(e)) continue;
                    if (math.distance(((float3)p.Anchor).xz, at.xz) > half + 6f) continue;
                    cells.Clear();
                    PartCatalog.Footprint(p.Kind, p.Anchor, p.Orientation, cells);
                    bool hit = false;
                    foreach (int3 c in cells)
                        hit |= columns.Contains(c.xz) && c.y >= y0 - DragonFuryRules.TrailBurnBelow && c.y <= y0 + DragonFuryRules.TrailBurnAbove;
                    if (hit) em.AddComponentData(e, new BurningPart { Until = now + LavaRules.BurnSeconds });
                }
                cells.Dispose();
            }
            columns.Dispose();
            // Quem está na linha ao relento.
            People(em, s_people);
            foreach (Person p in s_people)
            {
                float2 rel = p.Position.xz - at.xz;
                if (math.abs(math.dot(rel, along)) > half + 0.5f || math.abs(math.dot(rel, side)) > DragonFuryRules.DiveWidth / 2f + 0.5f) continue;
                if (math.abs(p.Position.y - at.y) > DragonFuryRules.HitHeight) continue;
                if (Nav.IsSheltered(ref w, em.GetComponentData<VillagerBody>(p.Entity).Feet)) continue;
                Burn(em, p.Entity, DragonFuryRules.DiveHurt, now, thought: true);
            }
        }

        /// <summary>Uma explosão de magma: quem está na área ao relento perde 35%; a madeira em volta pega fogo.</summary>
        public static void Explode(EntityManager em, float3 centre, float radius, double now)
        {
            VoxelReader w = VoxelReader.Create(em);
            People(em, s_people);
            foreach (Person p in s_people)
            {
                if (!Within(p.Position, centre, radius, DragonFuryRules.HitHeight)) continue;
                if (Nav.IsSheltered(ref w, em.GetComponentData<VillagerBody>(p.Entity).Feet)) continue;
                Burn(em, p.Entity, DragonFuryRules.MagmaHurt, now, thought: true);
            }
            Fire.Ignite(em, (int3)math.floor(centre), DragonFuryRules.MagmaBurnRadius, now);
        }

        /// <summary>
        /// As asas: quem está a até 8 é empurrado até 4 passos para longe dele, passo a passo pelas
        /// regras de andar do jogo (sem subir, sem cortar quina, sem atravessar parede): contra um
        /// obstáculo, para ali.
        /// </summary>
        public static int WingBlast(EntityManager em, float3 at, double now)
        {
            People(em, s_people);
            VoxelReader w = VoxelReader.Create(em);
            var steps = new NativeList<NavStep>(16, Allocator.Temp);
            var goals = new NativeArray<int3>(0, Allocator.Temp);
            int moved = 0;
            foreach (Person p in s_people)
            {
                if (!Within(p.Position, at, DragonFuryRules.WingReach, DragonFuryRules.WingHeight)) continue;
                VillagerBody body = em.GetComponentData<VillagerBody>(p.Entity);
                uint h = math.hash(new int3(body.Feet.x, body.Feet.z, (int)now));
                float a = (h % 628u) / 100f;
                float2 dir = math.normalizesafe(p.Position.xz - at.xz, new float2(math.sin(a), math.cos(a)));
                int3 to = Shove(ref w, body.Feet, dir, DragonFuryRules.WingPushCells, ref steps, goals);
                if (to.Equals(body.Feet)) continue;
                body.Position = VillagerBody.Centre(to);
                em.SetComponentData(p.Entity, body);
                em.SetComponentData(p.Entity, new PathState());
                if (!em.HasComponent<DragonShoved>(p.Entity)) em.AddComponent<DragonShoved>(p.Entity);
                moved++;
            }
            // As outras unidades no chão ao alcance (orcs, bichos selvagens, criaturas do vulcão): a
            // mesma regra de passos; o caminho delas é refeito.
            using (var q = em.CreateEntityQuery(typeof(Raider)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                {
                    Raider r = em.GetComponentData<Raider>(e);
                    if (!Pushed(ref w, r.Position, at, now, ref steps, goals, out float3 to)) continue;
                    r.Position = to;
                    r.HasPath = false;
                    r.Moving = false;
                    r.RepathAt = 0;
                    em.SetComponentData(e, r);
                    moved++;
                }
            using (var q = em.CreateEntityQuery(typeof(WildAnimal)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                {
                    WildAnimal a = em.GetComponentData<WildAnimal>(e);
                    if (!Pushed(ref w, a.Position, at, now, ref steps, goals, out float3 to)) continue;
                    a.Position = to;
                    a.Moving = false;
                    em.SetComponentData(e, a);
                    moved++;
                }
            using (var q = em.CreateEntityQuery(typeof(VolcanoCreature)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                {
                    VolcanoCreature c = em.GetComponentData<VolcanoCreature>(e);
                    if (!Pushed(ref w, c.Position, at, now, ref steps, goals, out float3 to)) continue;
                    c.Position = to;
                    c.Moving = false;
                    em.SetComponentData(e, c);
                    moved++;
                }
            steps.Dispose();
            goals.Dispose();
            return moved;
        }

        /// <summary>Quem não é aldeão: ao alcance das asas, para onde o empurrão o leva (false se não sai do lugar).</summary>
        static bool Pushed(ref VoxelReader w, float3 position, float3 at, double now, ref NativeList<NavStep> steps, NativeArray<int3> goals, out float3 to)
        {
            to = position;
            if (!Within(position, at, DragonFuryRules.WingReach, DragonFuryRules.WingHeight)) return false;
            int3 feet = (int3)math.floor(position + new float3(0f, 0.01f, 0f));
            float a = (math.hash(new int3(feet.x, feet.z, (int)now)) % 628u) / 100f;
            float2 dir = math.normalizesafe(position.xz - at.xz, new float2(math.sin(a), math.cos(a)));
            int3 end = Shove(ref w, feet, dir, DragonFuryRules.WingPushCells, ref steps, goals);
            if (end.Equals(feet)) return false;
            to = VillagerBody.Centre(end);
            return true;
        }

        /// <summary>Até tantos passos no sentido do empurrão (só os que andam para a frente, no nível ou descendo).</summary>
        public static int3 Shove(ref VoxelReader w, int3 feet, float2 dir, int cells, ref NativeList<NavStep> steps, NativeArray<int3> goals)
        {
            int3 cur = feet;
            for (int k = 0; k < cells; k++)
            {
                NavCore.Neighbours(ref w, cur, ref steps, goals);
                int3 next = cur;
                float best = 0.5f;
                for (int i = 0; i < steps.Length; i++)
                {
                    int3 delta = steps[i].Cell - cur;
                    if (delta.y > 0 || (delta.x == 0 && delta.z == 0)) continue;
                    float along = math.dot(math.normalize(new float2(delta.x, delta.z)), dir);
                    if (along > best) { best = along; next = steps[i].Cell; }
                }
                if (next.Equals(cur)) break;
                cur = next;
            }
            return cur;
        }
    }

    /// <summary>A fúria no save: o especial em preparação (qual, onde, quanto falta), as recargas,
    /// as áreas marcadas, o rastro aceso e quem está intimidado (pelo id do aldeão).</summary>
    [System.Serializable]
    public class DragonFurySave
    {
        public int special;
        public bool air;
        public float ax, ay, az, dx, dz, radius, length;
        public double starts, ends, nextRoar, nextDive, nextMagma;
        public uint rolls;
        [System.Serializable] public class MarkDto { public float x, y, z, radius; public double lands; }
        [System.Serializable] public class TrailDto { public int x, y, z; public double until; }
        [System.Serializable] public class DreadDto { public int id; public double until; }
        public List<MarkDto> marks = new List<MarkDto>();
        public List<TrailDto> trail = new List<TrailDto>();
        public List<DreadDto> dread = new List<DreadDto>();

        public static DragonFurySave Capture(EntityManager em)
        {
            var save = new DragonFurySave();
            Entity colony = Colony.Ensure(em);
            DragonFuryState f = DragonFury.Get(em);
            save.special = (int)f.Special; save.air = f.Air;
            save.ax = f.At.x; save.ay = f.At.y; save.az = f.At.z; save.dx = f.Dir.x; save.dz = f.Dir.y;
            save.radius = f.Radius; save.length = f.Length; save.starts = f.Starts; save.ends = f.Ends;
            save.nextRoar = f.NextRoar; save.nextDive = f.NextDive; save.nextMagma = f.NextMagma; save.rolls = f.Rolls;
            if (em.HasBuffer<DragonMagmaMark>(colony))
                foreach (DragonMagmaMark m in em.GetBuffer<DragonMagmaMark>(colony))
                    save.marks.Add(new MarkDto { x = m.Centre.x, y = m.Centre.y, z = m.Centre.z, radius = m.Radius, lands = m.LandsAt });
            if (em.HasBuffer<DragonFireTrail>(colony))
                foreach (DragonFireTrail t in em.GetBuffer<DragonFireTrail>(colony))
                    save.trail.Add(new TrailDto { x = t.Cell.x, y = t.Cell.y, z = t.Cell.z, until = t.Until });
            if (em.HasBuffer<DragonDread>(colony))
                foreach (DragonDread r in em.GetBuffer<DragonDread>(colony)) save.dread.Add(new DreadDto { id = r.Id, until = r.Until });
            return save;
        }

        /// <summary>Depois dos aldeões.</summary>
        public static void Restore(EntityManager em, DragonFurySave save)
        {
            if (save == null) return;
            Entity colony = Colony.Ensure(em);
            DragonFury.Set(em, new DragonFuryState
            {
                Special = (DragonSpecial)save.special, Air = save.air, At = new float3(save.ax, save.ay, save.az), Dir = new float2(save.dx, save.dz),
                Radius = save.radius, Length = save.length, Starts = save.starts, Ends = save.ends,
                NextRoar = save.nextRoar, NextDive = save.nextDive, NextMagma = save.nextMagma, Rolls = save.rolls,
            });
            DynamicBuffer<DragonMagmaMark> marks = em.HasBuffer<DragonMagmaMark>(colony) ? em.GetBuffer<DragonMagmaMark>(colony) : em.AddBuffer<DragonMagmaMark>(colony);
            marks.Clear();
            foreach (MarkDto m in save.marks) marks.Add(new DragonMagmaMark { Centre = new float3(m.x, m.y, m.z), Radius = m.radius, LandsAt = m.lands });
            DynamicBuffer<DragonFireTrail> trail = em.HasBuffer<DragonFireTrail>(colony) ? em.GetBuffer<DragonFireTrail>(colony) : em.AddBuffer<DragonFireTrail>(colony);
            trail.Clear();
            foreach (TrailDto t in save.trail) trail.Add(new DragonFireTrail { Cell = new int3(t.x, t.y, t.z), Until = t.until });
            DynamicBuffer<DragonDread> dread = em.HasBuffer<DragonDread>(colony) ? em.GetBuffer<DragonDread>(colony) : em.AddBuffer<DragonDread>(colony);
            dread.Clear();
            foreach (DreadDto r in save.dread) dread.Add(new DragonDread { Id = r.id, Until = r.until });
        }
    }
}
