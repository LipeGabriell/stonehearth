using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Client
{
    /// <summary>
    /// O corpo do Rubro e o do errante no mundo: escolhe o ato pelo estado do jogo (DragonPose), põe os
    /// ossos no lugar e desenha o corpo e as asas V4 (Rig). O jogo só guarda o especial em preparação; o que
    /// vem depois do efeito (a boca que fecha, a segunda metade da batida) é lembrado aqui, pelo relógio do
    /// jogo: para na pausa e acompanha a velocidade.
    /// </summary>
    public static class DragonArt
    {
        const float V = VoxMesher.VoxelSize;
        /// <summary>O porte do Rubro aprovado: a matriz 1,55 de modelos.json, aplicada só aqui (os modelos
        /// estão na escala do estudo). Em terra 17,5 blocos do focinho à cauda e 8,4 de altura.</summary>
        public const float Scale = 1.55f;
        /// <summary>A boca (voxels do estudo, no osso da cabeça): de onde sai o fogo.</summary>
        public static readonly float3 Mouth = new float3(0f, 33f, 50f);

        /// <summary>Quem é quem: o dragão do vulcão e o errante (a chave dos desenhos e da memória dos atos).</summary>
        public const int Rubro = 77, Wanderer = 79;

        sealed class Body
        {
            public readonly Bone[] Bones = new Bone[DragonPose.Bones];
            public Matrix4x4 Root;
            public double DrawnAt = -1e9;
            // O último especial que se viu, e quando fez efeito.
            public DragonSpecial Last;
            public double Released;
            public float3 At;
            public float Heading;
            public int Passes;
            public double Breath;
            // Derrubado no ar: de onde caiu (o jogo já o tem no chão), e quando.
            public float3 High, Drop;
            public double HighAt = -1e9, FellAt = -1e9;
        }

        static readonly Dictionary<int, Body> s_bodies = new Dictionary<int, Body>();

        static Body Of(int who)
        {
            if (!s_bodies.TryGetValue(who, out Body b)) s_bodies[who] = b = new Body();
            return b;
        }

        /// <summary>Um ponto do modelo (voxels do estudo) no mundo, na pose em que ele foi desenhado por último;
        /// se não foi desenhado agora, no lugar dele em repouso.</summary>
        public static Vector3 Point(int who, int bone, float3 voxels, Vector3 position, float heading, double now)
        {
            Body b = Of(who);
            if (now - b.DrawnAt > 1.0 || now < b.DrawnAt)
                return position + Quaternion.Euler(0f, heading * Mathf.Rad2Deg, 0f) * ((Vector3)voxels * V * Scale);
            return b.Root.MultiplyPoint3x4(b.Bones[bone].At(voxels) * V);
        }

        /// <summary>O último especial solto (o que ainda se vê do efeito) e há quantos segundos de tela; False se não há.</summary>
        public static bool Released(int who, double now, float rate, out DragonSpecial special, out float3 at, out float heading, out float since)
        {
            Body b = Of(who);
            special = b.Last;
            at = b.At;
            heading = b.Heading;
            since = (float)((now - b.Released) / rate);
            return special != DragonSpecial.None && since >= 0f && since < 4f;
        }

        // ------------------------------------------------------------------ a queda de quem uma balista derruba

        /// <summary>Quanto dura a descida (segundos de tela) e o tempo de se pôr de pé depois do baque.</summary>
        static float FallTime(Body b) => 0.25f * math.sqrt(math.max(0f, b.Drop.y));
        const float GetsUp = 1.6f;

        /// <summary>Percebe a queda (estava no ar, agora está caído bem abaixo) e diz em que ponto dela ele está.
        /// O jogo o põe no chão no mesmo passo; aqui ele despenca de onde se via.</summary>
        static bool Falling(Body b, bool inAir, bool down, float3 at, double now, float rate, out float s)
        {
            s = 0f;
            if (inAir) { b.High = at; b.HighAt = now; b.FellAt = -1e9; return false; }
            if (down && now - b.HighAt < 2.0 && now >= b.HighAt && b.High.y - at.y > 2f)
            {
                b.Drop = b.High - at;
                b.FellAt = now;
            }
            b.HighAt = -1e9;
            s = (float)((now - b.FellAt) / rate);
            return down && s >= 0f && s < FallTime(b) + GetsUp;
        }

        /// <summary>A pose e o deslocamento da queda: as da queda dele próprio, do alto ao baque, e se levanta.</summary>
        static DragonPose Fall(Body b, double t, float s, out Vector3 offset, out bool landed)
        {
            float time = FallTime(b), q = math.saturate(s / time);
            landed = s >= time;
            offset = b.Drop * (1f - q * q);
            float act = landed ? math.lerp(DragonPose.DiveHit, DragonPose.DiveEnd, (s - time) / GetsUp) : math.lerp(DragonPose.DiveFall, DragonPose.DiveHit, q);
            return DragonPose.Of(DragonAct.Dive, t, act, !landed);
        }

        /// <summary>Há quantos segundos de tela ele bateu no chão, derrubado (para a poeira); negativo ou grande se não caiu.</summary>
        public static float Thud(int who, double now, float rate)
        {
            Body b = Of(who);
            return (float)((now - b.FellAt) / rate) - FallTime(b);
        }

        /// <summary>Acabou de bater as asas e sai do chão (3,5 s de tela).</summary>
        static bool Leaving(Body b, in DragonData d, float since) =>
            b.Last == DragonSpecial.WingBeat && since >= 0f && since < 3.5f && d.State == DragonState.Flying;

        /// <summary>Onde se vê o Rubro. Na decolagem o jogo já o põe no voo sobre o vulcão, mas ele ainda sai do
        /// chão em que lutava: é por aqui, e não por d.Position, que se decide se ele está à vista.</summary>
        public static float3 Seen(in DragonData d, double now, float rate)
        {
            Body b = Of(Rubro);
            return Leaving(b, d, (float)((now - b.Released) / rate)) ? b.At : d.Position;
        }

        // ------------------------------------------------------------------ o ato

        /// <summary>O Rubro, com o que ele prepara (`f`). `now`: o relógio do jogo; `rate`: quantos segundos dele
        /// passam num segundo de tela em 1×.</summary>
        public static void Draw(in DragonData d, in DragonFuryState f, double now, float rate)
        {
            Body b = Of(Rubro);
            Watch(b, d, f, now);
            double t = now / rate;
            if (Falling(b, d.InAir, d.State == DragonState.Grounded && now >= d.StunnedUntil, d.Position, now, rate, out float falling) && f.Special == DragonSpecial.None)
            {
                DragonPose fall = Fall(b, t, falling, out Vector3 from, out bool down);
                Draw(false, d.Position, d.Heading, false, fall, Rubro, now, down, from);
                return;
            }
            bool air = d.InAir;
            float3 at = d.Position;
            float heading = d.Heading;
            DragonAct act = d.State == DragonState.Sleeping ? DragonAct.Sleep : air ? DragonAct.Fly : DragonAct.Idle;
            float s = 0f, since = (float)((now - b.Released) / rate), lift = 0f;
            bool leaves = false;
            double landed = d.StunnedUntil - DragonFuryRules.DiveStun;
            if (f.Special != DragonSpecial.None && f.Special != DragonSpecial.Magma)
            {
                float p = f.Progress(now);
                switch (f.Special)
                {
                    case DragonSpecial.Roar: act = DragonAct.Roar; s = -DragonPose.RoarLead * (1f - p); break;
                    case DragonSpecial.Breath: act = DragonAct.Breath; s = -DragonPose.BreathLead * (1f - p); break;
                    case DragonSpecial.WingBeat: act = DragonAct.WingBeat; s = DragonPose.WingLead * p; break;
                    case DragonSpecial.Dive:
                        act = DragonAct.Dive;
                        s = f.FallsAt <= 0 ? DragonPose.DiveBreath * p
                            : now < f.FallsAt ? math.lerp(DragonPose.DiveBreath, DragonPose.DiveFall, 1f - (float)((f.FallsAt - now) / DragonFuryRules.DiveBlow))
                            : math.lerp(DragonPose.DiveFall, DragonPose.DiveHit, math.saturate((float)((now - f.FallsAt) / DragonFuryRules.DiveFall)));
                        break;
                }
            }
            else if (d.State == DragonState.Grounded && d.StunnedUntil > 0 && now >= landed && (now - d.StunnedUntil) / rate < DragonPose.DiveEnd - DragonPose.DiveUp)
            {
                act = DragonAct.Dive;
                s = now < d.StunnedUntil ? math.lerp(DragonPose.DiveHit, DragonPose.DiveUp, (float)((now - landed) / DragonFuryRules.DiveStun))
                    : DragonPose.DiveUp + (float)((now - d.StunnedUntil) / rate);
            }
            else if (b.Last is DragonSpecial.Roar or DragonSpecial.Breath && since >= 0f && since < DragonPose.After)
            {
                act = b.Last == DragonSpecial.Roar ? DragonAct.Roar : DragonAct.Breath;
                s = since;
            }
            else if (Leaving(b, d, since))
            {
                // Decola de onde bateu as asas e some para o alto; dali em diante, onde o jogo o tem.
                act = DragonAct.WingBeat;
                s = DragonPose.WingLead + since;
                leaves = true;
                at = b.At;
                heading = b.Heading;
                air = false;
                lift = math.max(0f, since - 1.4f);
            }
            DragonPose pose = DragonPose.Of(act, t, s, air, leaves);
            var offset = new Vector3(math.sin(heading), 1.6f, math.cos(heading)) * (9f * lift * lift);
            Draw(false, at, heading, air, pose, Rubro, now, pose.Planted >= 1f, offset);
        }

        /// <summary>O errante: o mesmo corpo em azul-cinza. Ele não tem a Fúria; sopra nas passagens e no chão.</summary>
        public static void Draw(in WandererData d, double now, float rate)
        {
            Body b = Of(Wanderer);
            Puffed(b, d.Raiding, d.Passes, d.NextBreath, d.Position, d.Heading, now);
            if (Falling(b, d.InAir, d.Grounded, d.Position, now, rate, out float falling))
            {
                DragonPose fall = Fall(b, now / rate, falling, out Vector3 from, out bool down);
                Draw(true, d.Position, d.Heading, false, fall, Wanderer, now, down, from);
                return;
            }
            float since = (float)((now - b.Released) / rate);
            bool blowing = b.Last == DragonSpecial.Breath && since >= 0f && since < DragonPose.After;
            DragonPose pose = DragonPose.Of(blowing ? DragonAct.Breath : d.InAir ? DragonAct.Fly : DragonAct.Idle, now / rate, since, d.InAir);
            Draw(true, d.Position, d.Heading, d.InAir, pose, Wanderer, now, !d.InAir);
        }

        /// <summary>Lembra o especial que acabou de fazer efeito.</summary>
        static void Watch(Body b, in DragonData d, in DragonFuryState f, double now)
        {
            if (f.Special != DragonSpecial.None)
            {
                b.Last = f.Special;
                b.Released = f.Ends;
                b.At = f.Special == DragonSpecial.WingBeat ? d.Position : f.At;
                b.Heading = d.Heading;
                b.Passes = d.Passes;
                b.Breath = d.NextBreath;
                return;
            }
            // Cancelado antes da hora (caiu, morreu): não houve efeito.
            if (b.Released > now) b.Last = DragonSpecial.None;
            if (!d.Fury) Puffed(b, d.State == DragonState.Raiding, d.Passes, d.NextBreath, d.Position, d.Heading, now);
            b.Passes = d.Passes;
            b.Breath = d.NextBreath;
        }

        /// <summary>Fora da fúria o sopro sai sem aviso: percebe-se pela passagem contada ou pela recarga nova.</summary>
        static void Puffed(Body b, bool raiding, int passes, double nextBreath, float3 at, float heading, double now)
        {
            if ((raiding && passes > b.Passes) || (nextBreath > b.Breath && nextBreath > now && b.Breath <= now && now - b.DrawnAt < 2.0))
            {
                b.Last = DragonSpecial.Breath;
                b.Released = now;
                b.At = at;
                b.Heading = heading;
            }
            b.Passes = passes;
            b.Breath = nextBreath;
        }

        // ------------------------------------------------------------------ o desenho

        /// <summary>O corpo e as asas numa pose. Em terra, assentado no chão que há.</summary>
        public static void Draw(bool wanderer, Vector3 position, float heading, bool inAir, in DragonPose pose, int who, double now = 0, bool planted = true, Vector3 offset = default)
        {
            Body b = Of(who);
            b.Root = inAir ? Matrix4x4.TRS(position, Quaternion.Euler(0f, heading * Mathf.Rad2Deg, 0f), Vector3.one * Scale) : OnTheGround(position, heading, who);
            if (offset != Vector3.zero) b.Root = Matrix4x4.Translate(offset) * b.Root;
            b.DrawnAt = now;
            pose.Solve(b.Bones);
            float floor = inAir || !planted ? Rig.NoFloor : Rig.Floor;
            Rig.Draw("dragon", b.Bones, b.Root, who, wanderer, floor);
            Rig.DrawWings(pose.Wing, b.Bones[DragonPose.Body], b.Root, who, wanderer, floor);
        }

        struct Lie { public int3 Cell; public float Heading, At; public Matrix4x4 Root; }
        static readonly Dictionary<int, Lie> s_lies = new Dictionary<int, Lie>();

        /// <summary>Meia largura e os extremos (atrás, à frente) do corpo em terra, em blocos: os pés ficam por aí;
        /// a cauda e o pescoço passam por cima.</summary>
        const float BodySide = 3f, BodyBack = -5f, BodyFront = 4f;

        /// <summary>
        /// O dragão em terra assentado no chão que há: inclinado com a encosta (até 25 graus) e erguido
        /// até nenhum bloco do chão entrar no corpo. Um corpo de 17 blocos posto reto numa encosta
        /// ficava com metade dentro da rocha. Contado de novo quando ele muda de lugar, e a cada meio segundo.
        /// </summary>
        static Matrix4x4 OnTheGround(Vector3 position, float heading, int who)
        {
            var world = World.DefaultGameObjectInjectionWorld;
            Quaternion turn = Quaternion.Euler(0f, heading * Mathf.Rad2Deg, 0f);
            Matrix4x4 flat = Matrix4x4.TRS(position, turn, Vector3.one * Scale);
            if (world == null) return flat;
            int3 cell = (int3)math.floor((float3)position + new float3(0f, 0.01f, 0f));
            if (s_lies.TryGetValue(who, out Lie known) && known.Cell.Equals(cell) && Mathf.Abs(known.Heading - heading) < 0.02f
                && UnityEngine.Time.unscaledTime - known.At < 0.5f && UnityEngine.Time.unscaledTime >= known.At) return known.Root;
            using (var c = world.EntityManager.CreateEntityQuery(typeof(VoxelWorldConfig)))
                if (c.IsEmpty) return flat;
            VoxelReader reader = VoxelReader.Create(world.EntityManager);
            if (!reader.IsLoaded(cell)) return flat;
            float Top(float x, float z)
            {
                Vector3 p = position + turn * new Vector3(x, 0f, z);
                int px = Mathf.FloorToInt(p.x), pz = Mathf.FloorToInt(p.z);
                for (int y = cell.y + 8; y >= cell.y - 10; y--)
                {
                    var v = new int3(px, y, pz);
                    if (reader.IsLoaded(v) && reader.IsSolid(v)) return y + 1;
                }
                return cell.y - 9;
            }
            const int across = 3, along = 5;
            var heights = new float[across, along];
            float front = 0f, back = 0f, right = 0f, left = 0f;
            for (int i = 0; i < across; i++)
            for (int k = 0; k < along; k++)
            {
                heights[i, k] = Top((i - 1) * BodySide, Mathf.Lerp(BodyBack, BodyFront, k / (along - 1f)));
                if (k <= 1) back += heights[i, k] / (across * 2f);
                if (k >= along - 2) front += heights[i, k] / (across * 2f);
                if (i == 0) left += heights[i, k] / along;
                if (i == across - 1) right += heights[i, k] / along;
            }
            float pitch = Mathf.Clamp(Mathf.Atan2(back - front, (BodyFront - BodyBack) * 0.75f) * Mathf.Rad2Deg, -25f, 25f);
            float roll = Mathf.Clamp(Mathf.Atan2(right - left, 2f * BodySide) * Mathf.Rad2Deg, -20f, 20f);
            Quaternion lean = turn * Quaternion.Euler(pitch, 0f, roll);
            // Erguido até o plano dos pés passar por cima de todo o chão medido.
            float lift = float.MinValue;
            for (int i = 0; i < across; i++)
            for (int k = 0; k < along; k++)
            {
                Vector3 foot = lean * new Vector3((i - 1) * BodySide, 0f, Mathf.Lerp(BodyBack, BodyFront, k / (along - 1f)));
                lift = Mathf.Max(lift, heights[i, k] - (position.y + foot.y));
            }
            var root = Matrix4x4.TRS(position + Vector3.up * Mathf.Clamp(lift, -4f, 8f), lean, Vector3.one * Scale);
            s_lies[who] = new Lie { Cell = cell, Heading = heading, At = UnityEngine.Time.unscaledTime, Root = root };
            return root;
        }

        // ------------------------------------------------------------------ quem ele joga longe

        static readonly Dictionary<int, DragonToss> s_tossed = new Dictionary<int, DragonToss>();
        static int s_tossFrame = -1;
        static double s_tossNow;

        /// <summary>O aldeão arremessado pelas asas ou pelo baque, no arco até onde o empurrão o pôs (o corpo já está lá).</summary>
        public static void Toss(EntityManager em, int id, ref VillagerBody body)
        {
            if (s_tossFrame != UnityEngine.Time.frameCount)
            {
                s_tossFrame = UnityEngine.Time.frameCount;
                s_tossed.Clear();
                Entity colony = Colony.Ensure(em);
                if (!em.HasBuffer<DragonToss>(colony) || !em.HasComponent<WorldTime>(colony)) return;
                s_tossNow = em.GetComponentData<WorldTime>(colony).Seconds;
                foreach (DragonToss t in em.GetBuffer<DragonToss>(colony, true)) s_tossed[t.Id] = t;
            }
            if (s_tossed.Count == 0 || !s_tossed.TryGetValue(id, out DragonToss toss)) return;
            float q = (float)((s_tossNow - toss.At) / DragonToss.Seconds);
            if (q < 0f || q >= 1f) return;
            float back = (1f - q) * (1f - q);
            body.Position = math.lerp(body.Position, toss.From, back) + new float3(0f, 2f * math.sin(q * math.PI), 0f);
        }
    }
}
