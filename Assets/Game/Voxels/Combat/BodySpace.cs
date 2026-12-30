using System.Runtime.InteropServices;
using Hearth.Village;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;

namespace Hearth.Fighting
{
    public enum BodyKind : byte { Villager, Raider, Beast, Fighter }

    /// <summary>Um corpo no chão neste quadro.</summary>
    public struct SpaceBody
    {
        public Entity Entity;
        /// <summary>Para a ordem e o desempate, sempre a mesma entre dois quadros.</summary>
        public int Id;
        public BodyKind Kind;
        /// <summary>Um dos que lutam (na vila, só estes não passam por dentro uns dos outros).</summary>
        [MarshalAs(UnmanagedType.U1)] public bool Fights;
        /// <summary>Não sai do lugar.</summary>
        [MarshalAs(UnmanagedType.U1)] public bool Fixed;
        /// <summary>Caído: quem passa o afasta com o pé, e ele não toma o lugar de ninguém.</summary>
        [MarshalAs(UnmanagedType.U1)] public bool Down;
        /// <summary>À vontade no acampamento: basta não estar na mesma célula.</summary>
        [MarshalAs(UnmanagedType.U1)] public bool Loose;
        /// <summary>Batendo agora: firme no lugar.</summary>
        [MarshalAs(UnmanagedType.U1)] public bool Planted;
        [MarshalAs(UnmanagedType.U1)] public bool Moved, Prey;
        /// <summary>Na fila de uma passagem, à espera da vez.</summary>
        [MarshalAs(UnmanagedType.U1)] public bool Queues;
        public float3 At;
        public float Heading;
        public BodyShape Shape;
        /// <summary>Há quantos segundos quer andar e não consegue, porque há alguém na frente.</summary>
        public float Held;

        public bool Village => Kind == BodyKind.Villager;
    }

    /// <summary>Os números da separação, juntos, para o teste de medida varrer combinações.</summary>
    public struct BodyTuning
    {
        /// <summary>Quem já está dentro de outro sai a até tantos blocos por segundo.</summary>
        public float Unstick;
        /// <summary>Quanto cede quem bate e quem está parado (quem anda cede 1).</summary>
        public float Planted, Still;
        /// <summary>Dois andando para o mesmo lugar: quanto cede o que tem a vez.</summary>
        public float Turn;
        /// <summary>Radianos por segundo que se vira na luta: o bicho comprido, e quem anda em pé.</summary>
        public float LongTurn, UprightTurn;
        public int Turns;

        public static BodyTuning Default => new BodyTuning { Unstick = 8f, Planted = 0.04f, Still = 0.3f, Turn = 0.3f, LongTurn = 3f, UprightTurn = 7f, Turns = 16 };
    }

    /// <summary>Os números do espaço entre os corpos.</summary>
    public static class BodySpace
    {
        /// <summary>Diferença de altura em que um corpo ainda encosta no outro (três blocos de altura).</summary>
        public const float Tall = 2.6f;
        /// <summary>Preso atrás de alguém do próprio lado por tantos segundos, longe do inimigo, passa por ele; e por quanto tempo.</summary>
        public const float Patience = 2.5f, PassFor = 1.2f, EnemyNear = 7f;
        /// <summary>De quem está à vontade no acampamento.</summary>
        public const float LooseRadius = 0.45f;

    }

    /// <summary>Junta os corpos deste quadro. Guarda as consultas; quem usa é dono do seu.</summary>
    public sealed class BodyCollector : System.IDisposable
    {
        readonly EntityManager _em;
        readonly EntityQuery _people, _raiders, _animals, _fighters;

        public BodyCollector(EntityManager em)
        {
            _em = em;
            _people = em.CreateEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Villager>(), ComponentType.ReadOnly<VillagerBody>(), ComponentType.ReadOnly<VillagerTask>() },
                None = new[] { ComponentType.ReadOnly<Captive>(), ComponentType.ReadOnly<Travelling>() },
            });
            _raiders = em.CreateEntityQuery(ComponentType.ReadOnly<Raider>(), ComponentType.Exclude<Travelling>());
            _animals = em.CreateEntityQuery(ComponentType.ReadOnly<WildAnimal>());
            _fighters = em.CreateEntityQuery(ComponentType.ReadOnly<Fighter>(), ComponentType.ReadOnly<CombatBody>(), ComponentType.ReadOnly<Vitals>());
        }

        public void Dispose()
        {
            _people.Dispose();
            _raiders.Dispose();
            _animals.Dispose();
            _fighters.Dispose();
        }

        /// <summary>Há alguém com quem se possa trombar (sem isso, ninguém gasta nada).</summary>
        public bool AnyEnemy()
        {
            if (!_raiders.IsEmpty || !_fighters.IsEmptyIgnoreFilter) return true;
            if (_animals.IsEmptyIgnoreFilter) return false;
            using NativeArray<WildAnimal> all = _animals.ToComponentDataArray<WildAnimal>(Allocator.Temp);
            for (int i = 0; i < all.Length; i++) if (!all[i].Prey && !all[i].Tamed && all[i].Health > 0f) return true;
            return false;
        }

        /// <summary>Todos, em ordem de id.</summary>
        public void Collect(NativeList<SpaceBody> into, double clock)
        {
            into.Clear();
            BodyTable sizes = CombatBodies.Table;
            using (NativeArray<Entity> all = _people.ToEntityArray(Allocator.Temp))
            using (NativeArray<Villager> who = _people.ToComponentDataArray<Villager>(Allocator.Temp))
            using (NativeArray<VillagerBody> at = _people.ToComponentDataArray<VillagerBody>(Allocator.Temp))
            using (NativeArray<VillagerTask> task = _people.ToComponentDataArray<VillagerTask>(Allocator.Temp))
                for (int i = 0; i < all.Length; i++)
                {
                    if (at[i].Sleeping) continue;
                    bool down = _em.HasComponent<KnockedOut>(all[i]);
                    if (down && _em.HasComponent<CarriedOut>(all[i])) continue;
                    bool fights = !down && task[i].Kind is TaskKind.Defend or TaskKind.Dodge;
                    into.Add(new SpaceBody
                    {
                        Entity = all[i], Id = who[i].Id, Kind = BodyKind.Villager, Fights = fights, Down = down, At = at[i].Position, Heading = at[i].Heading, Held = at[i].Held,
                        Planted = task[i].Kind == TaskKind.Defend && at[i].Working && task[i].Entity != Entity.Null,
                        Shape = who[i].Profession == Profession.Druid ? CombatBodies.OfVillager(_em, all[i], sizes) : sizes.Villager,
                    });
                }
            using (NativeArray<Entity> all = _raiders.ToEntityArray(Allocator.Temp))
            using (NativeArray<Raider> orcs = _raiders.ToComponentDataArray<Raider>(Allocator.Temp))
                for (int i = 0; i < all.Length; i++)
                {
                    Raider r = orcs[i];
                    if (r.Health <= 0f || r.State == RaiderState.Gone) continue;
                    bool strikes = clock < r.StrikeUntil;
                    into.Add(new SpaceBody
                    {
                        Entity = all[i], Id = (1 << 28) + all[i].Index, Kind = BodyKind.Raider, Fights = true, At = r.Position, Heading = r.Heading, Held = r.Held, Shape = CombatBodies.Of(sizes, r.Kind),
                        Planted = strikes && !r.Moving, Loose = !strikes && _em.HasComponent<AtCamp>(all[i]),
                    });
                }
            if (!_animals.IsEmptyIgnoreFilter)
            {
                NativeArray<BeastCard> cards = Beasts.Table;
                using NativeArray<Entity> all = _animals.ToEntityArray(Allocator.Temp);
                using NativeArray<WildAnimal> beasts = _animals.ToComponentDataArray<WildAnimal>(Allocator.Temp);
                for (int i = 0; i < all.Length; i++)
                {
                    WildAnimal a = beasts[i];
                    if (a.Health <= 0f || a.Aboard || (a.Tamed && !a.Guarding)) continue; // o mascote anda junto do dono
                    into.Add(new SpaceBody
                    {
                        Entity = all[i], Id = (2 << 28) + all[i].Index, Kind = a.Tamed ? BodyKind.Villager : BodyKind.Beast, Fights = true, Prey = a.Prey, At = a.Position, Heading = a.Heading, Held = 0f,
                        Shape = cards[Beasts.IndexOf(a.Kind, a.Variant)].Shape, Moved = a.Moving,
                    });
                }
            }
            if (!_fighters.IsEmptyIgnoreFilter)
            {
                using NativeArray<Entity> all = _fighters.ToEntityArray(Allocator.Temp);
                using NativeArray<Fighter> who = _fighters.ToComponentDataArray<Fighter>(Allocator.Temp);
                using NativeArray<CombatBody> at = _fighters.ToComponentDataArray<CombatBody>(Allocator.Temp);
                using NativeArray<Vitals> life = _fighters.ToComponentDataArray<Vitals>(Allocator.Temp);
                for (int i = 0; i < all.Length; i++)
                {
                    if (life[i].Health <= 0f || at[i].Posture == CombatPosture.Air || who[i].Sheet >= CombatSheets.Blob.Value.Fighters.Length) continue;
                    FighterBlob f = CombatSheets.Blob.Value.Fighters[who[i].Sheet];
                    into.Add(new SpaceBody { Entity = all[i], Id = who[i].Id, Kind = BodyKind.Fighter, Fights = true, Fixed = f.Pace <= 0f, At = at[i].Position, Heading = at[i].Heading, Shape = f.Shape, Planted = !at[i].Moving });
                }
            }
            into.Sort(new ById());
        }

        struct ById : System.Collections.Generic.IComparer<SpaceBody>
        {
            public int Compare(SpaceBody a, SpaceBody b) => a.Id.CompareTo(b.Id);
        }
    }

    /// <summary>O que o espaço lembra de um corpo entre dois quadros.</summary>
    public struct BodyMemory
    {
        public float3 At;
        public float Heading, Held;
        /// <summary>Até quando passa por dentro dos seus (relógio das fichas).</summary>
        public double Passes;
    }

    /// <summary>
    /// Ninguém dentro de ninguém (BASE-5, 3.13): depois que todos andaram, quem entrou no espaço de outro
    /// volta para fora dele. Quem anda cede a quem está parado, e quem está batendo quase não sai do lugar:
    /// daí saem a fila na porta e a roda em volta do inimigo. Um passo curto nunca é desfeito por inteiro
    /// aos saltos; e ninguém é posto dentro de parede nem fora da beira.
    /// </summary>
    [BurstCompile]
    public struct BodySpaceJob : IJob
    {
        public NativeList<SpaceBody> Bodies;
        public NativeHashMap<Entity, BodyMemory> Memory;
        public BodyTuning Tuning;
        [ReadOnly] public VoxelReader.JobView Terrain;
        [MarshalAs(UnmanagedType.U1)] public bool Flat;
        public float Dt;
        public double Now;

        struct Pair { public int A, B; }

        struct ByPair : System.Collections.Generic.IComparer<Pair>
        {
            public int Compare(Pair x, Pair y) { int c = x.A.CompareTo(y.A); return c != 0 ? c : x.B.CompareTo(y.B); }
        }

        public void Execute()
        {
            int n = Bodies.Length;
            NativeArray<SpaceBody> bodies = Bodies.AsArray();
            var world = Flat ? default : Terrain.Open();
            var start = new NativeArray<float3>(n, Allocator.Temp);
            var was = new NativeArray<BodyMemory>(n, Allocator.Temp);
            var yields = new NativeArray<float>(n, Allocator.Temp);
            var blocker = new NativeArray<int>(n, Allocator.Temp);
            var walking = new NativeArray<bool>(n, Allocator.Temp);
            for (int i = 0; i < n; i++)
            {
                SpaceBody b = bodies[i];
                start[i] = b.At;
                blocker[i] = -1;
                if (!Memory.TryGetValue(b.Entity, out BodyMemory m)) m = new BodyMemory { At = b.At, Heading = b.Heading };
                {
                    float rate = b.Shape.Along > 0f ? Tuning.LongTurn : Tuning.UprightTurn;
                    float turn = b.Heading - m.Heading;
                    turn -= math.round(turn / (2f * math.PI)) * 2f * math.PI;
                    b.Heading = m.Heading + math.clamp(turn, -rate * Dt, rate * Dt);
                }
                was[i] = m;
                b.Moved = walking[i] = math.distancesq(m.At.xz, b.At.xz) > 1e-6f;
                // Quem anda cede; quem bate quase não sai do lugar; o grande pesa mais.
                float size = 0.75f / math.max(0.4f, (b.Shape.Radius + b.Shape.Most) * 0.5f);
                yields[i] = b.Fixed ? 0f : (b.Moved || b.Down ? 1f : b.Planted ? Tuning.Planted : Tuning.Still) * math.min(1.5f, size * size);
                if (!Flat && NavCore.IsLadder(ref world, CombatGround.Feet(b.At))) { yields[i] = -1f; } // na escada, um atrás do outro
                bodies[i] = b;
            }
            var pairs = new NativeList<Pair>(n * 2, Allocator.Temp);
            var order = new NativeArray<int>(n, Allocator.Temp);
            for (int i = 0; i < n; i++) order[i] = i;
            NativeSortExtension.Sort(order, new ByX { Bodies = bodies });
            float widest = 0f;
            for (int i = 0; i < n; i++) widest = math.max(widest, bodies[i].Shape.Most);
            for (int i = 0; i < n; i++)
                for (int j = i + 1; j < n; j++)
                {
                    int a = math.min(order[i], order[j]), b = math.max(order[i], order[j]);
                    SpaceBody p = bodies[a], q = bodies[b];
                    if (bodies[order[j]].At.x - bodies[order[i]].At.x > bodies[order[i]].Shape.Most + widest + 0.5f) break;
                    if (!Collide(p, q, was[a], was[b]) || yields[a] < 0f || yields[b] < 0f || (yields[a] == 0f && yields[b] == 0f)) continue;
                    float reach = p.Shape.Most + q.Shape.Most + 0.5f;
                    if (math.abs(p.At.y - q.At.y) > BodySpace.Tall || math.distancesq(p.At.xz, q.At.xz) > reach * reach) continue;
                    pairs.Add(new Pair { A = a, B = b });
                }
            // Só os pares que podem se encostar neste quadro entram na conta.
            for (int k = pairs.Length - 1; k >= 0; k--)
            {
                SpaceBody p = bodies[pairs[k].A], q = bodies[pairs[k].B];
                if (!(p.Loose && q.Loose) && CombatBodies.Gap(p.At.xz, p.Heading, p.Shape, q.At.xz, q.Heading, q.Shape) > 0.3f) pairs.RemoveAtSwapBack(k);
            }
            pairs.Sort(new ByPair());
            for (int turn = 0; turn < Tuning.Turns; turn++)
            {
                bool any = false;
                for (int step = 0; step < pairs.Length; step++)
                {
                    // Uma volta na ordem, outra ao contrário: ninguém é sempre o último a ser empurrado.
                    int k = (turn & 1) == 0 ? step : pairs.Length - 1 - step;
                    int a = pairs[k].A, b = pairs[k].B;
                    SpaceBody p = bodies[a], q = bodies[b];
                    float gap = p.Loose && q.Loose ? Loose(p, q, out float2 away) : CombatBodies.Gap(p.At.xz, p.Heading, p.Shape, q.At.xz, q.Heading, q.Shape, out away);
                    if (gap >= -0.001f) continue;
                    any = true;
                    if (math.lengthsq(p.At.xz - q.At.xz) < 1e-4f) { math.sincos((p.Id * 7 + q.Id) % 63 * 0.1f, out away.x, out away.y); }
                    float ya = math.max(0f, yields[a]), yb = math.max(0f, yields[b]);
                    // Dois do mesmo lado querendo o mesmo passo (a boca da porta): um tem a vez, sempre o mesmo, senão ninguém passa.
                    if (p.Kind == q.Kind && p.Kind != BodyKind.Fighter)
                    {
                        // Quem espera a vez abre caminho para quem a tem.
                        if (p.Queues != q.Queues) { float give = math.max(0.15f, Tuning.Turn); if (p.Queues) yb *= give; else ya *= give; }
                        else if (p.Moved && q.Moved) ya *= math.max(0.15f, Tuning.Turn);
                    }
                    float all = ya + yb;
                    if (all <= 0f) continue;
                    float2 pushA = away * (-gap * ya / all), pushB = -away * (-gap * yb / all);
                    float3 oldA = p.At, oldB = q.At;
                    Shift(ref world, ref p, pushA);
                    Shift(ref world, ref q, pushB);
                    // Quem não pôde sair (parede) passa a sua parte ao outro.
                    float2 lostA = pushA - (p.At.xz - oldA.xz), lostB = pushB - (q.At.xz - oldB.xz);
                    if (yb > 0f && math.lengthsq(lostA) > 1e-8f) Shift(ref world, ref q, -lostA);
                    if (ya > 0f && math.lengthsq(lostB) > 1e-8f) Shift(ref world, ref p, -lostB);
                    if (p.Village == q.Village) { if (yb < ya) blocker[a] = b; else blocker[b] = a; }
                    bodies[a] = p;
                    bodies[b] = q;
                }
                if (!any) break;
            }
            // No aperto a conta não fecha: quem saiu do lugar (andando ou empurrado) e ainda está dentro de alguém volta a onde estava, se ali cabia melhor.
            for (int pass = 0; pass < 8; pass++)
            {
                bool back = false;
                for (int i = 0; i < n; i++)
                {
                    SpaceBody b = bodies[i];
                    bool moved = yields[i] > 0f && !b.At.Equals(was[i].At), turned = b.Heading != was[i].Heading;
                    if (!moved && !turned) continue;
                    float now = Inside(pairs, bodies, i, b.At);
                    if (now < 0.03f) continue;
                    if (turned)
                    {
                        // Ao se virar entrou em alguém: espera ter lugar para isso.
                        SpaceBody still = b;
                        still.Heading = was[i].Heading;
                        bodies[i] = still;
                        float kept = Inside(pairs, bodies, i, b.At);
                        if (kept < now - 0.02f) { b = still; now = kept; back = true; if (now < 0.03f) continue; }
                        else bodies[i] = b;
                    }
                    if (!moved) continue;
                    float before = Inside(pairs, bodies, i, was[i].At);
                    if (before >= now - 0.01f && before > 0.05f && !Enters(pairs, bodies, i, was[i].At)) continue; // ali também não cabia: segue saindo aos poucos
                    b.At = was[i].At;
                    bodies[i] = b;
                    back = true;
                }
                if (!back) break;
            }
            Memory.Clear();
            for (int i = 0; i < n; i++)
            {
                SpaceBody b = bodies[i];
                float3 from = start[i];
                float2 want = from.xz - was[i].At.xz, put = b.At.xz - from.xz;
                float most = math.length(want) + Tuning.Unstick * Dt, far = math.length(put);
                if (far > most && math.distancesq(b.At.xz, was[i].At.xz) > 1e-8f) { b.At = from; Shift(ref world, ref b, put * (most / far)); }
                BodyMemory m = was[i];
                float2 got = b.At.xz - was[i].At.xz;
                float step = math.lengthsq(want);
                bool held = b.Moved && step > 1e-6f && math.dot(got, want) < 0.3f * step;
                m.Held = held ? math.min(30f, m.Held + Dt) : math.max(0f, m.Held - 2f * Dt);
                bool squeezed = blocker[i] >= 0 && Opposite(bodies, start, was, i, blocker[i]) && Narrow(ref world, b.At, want);
                if (Now >= m.Passes && blocker[i] >= 0 && m.Held > BodySpace.Patience * (squeezed ? 0.4f : 1f) && (squeezed || (!bodies[blocker[i]].Queues && !b.Queues && Parked(walking, was, blocker[i]) && !EnemyNear(bodies, i))))
                {
                    m.Passes = Now + BodySpace.PassFor;
                    m.Held = 0f;
                }
                if (m.Passes > Now + 10.0) m.Passes = 0.0;
                m.At = b.At;
                m.Heading = b.Heading;
                b.Held = m.Held;
                b.Moved = math.distancesq(b.At, from) > 1e-8f;
                bodies[i] = b;
                Memory.TryAdd(b.Entity, m);
            }
        }

        struct ByX : System.Collections.Generic.IComparer<int>
        {
            [ReadOnly] public NativeArray<SpaceBody> Bodies;
            public int Compare(int a, int b) { int c = Bodies[a].At.x.CompareTo(Bodies[b].At.x); return c != 0 ? c : a.CompareTo(b); }
        }

        bool Collide(in SpaceBody p, in SpaceBody q, in BodyMemory a, in BodyMemory b)
        {
            bool allies = p.Village == q.Village && !p.Fixed && !q.Fixed;
            if (p.Kind == BodyKind.Fighter || q.Kind == BodyKind.Fighter) return true;
            if (allies && p.Village && !(p.Fights && q.Fights) && !(p.Down && q.Fights) && !(q.Down && p.Fights)) return false; // a vida da vila segue como sempre
            if ((p.Prey && q.Village && !q.Fights) || (q.Prey && p.Village && !p.Fights)) return false;
            return !allies || (Now >= a.Passes && Now >= b.Passes);
        }

        static float Loose(in SpaceBody p, in SpaceBody q, out float2 away)
        {
            float2 d = p.At.xz - q.At.xz;
            float far = math.length(d);
            away = far > 1e-4f ? d / far : new float2(1f, 0f);
            return far - 2f * BodySpace.LooseRadius;
        }

        /// <summary>Os dois andam um contra o outro.</summary>
        static bool Opposite(NativeArray<SpaceBody> bodies, NativeArray<float3> start, NativeArray<BodyMemory> was, int a, int b)
        {
            float2 x = start[a].xz - was[a].At.xz, y = start[b].xz - was[b].At.xz;
            return math.lengthsq(x) > 1e-6f && math.lengthsq(y) > 1e-6f && math.dot(math.normalize(x), math.normalize(y)) < -0.5f;
        }

        /// <summary>Parado ali porque quer, e não esperando a vez também: numa fila ninguém passa por cima de ninguém.</summary>
        static bool Parked(NativeArray<bool> walking, NativeArray<BodyMemory> was, int i) => !walking[i] && was[i].Held < 0.2f;

        /// <summary>Num corredor: não dá para se afastar para nenhum dos lados.</summary>
        bool Narrow(ref VoxelReader world, float3 at, float2 along)
        {
            if (Flat) return false;
            float2 side = math.normalizesafe(new float2(-along.y, along.x)) * 1.1f;
            int y = (int)math.floor(at.y + 0.01f);
            return !Stands(ref world, (int2)math.floor(at.xz + side), y) && !Stands(ref world, (int2)math.floor(at.xz - side), y);
        }

        /// <summary>Quanto deste corpo ficaria dentro dos outros ali, somando todos: quem já está preso num não pode entrar em mais um.</summary>
        static float Inside(NativeList<Pair> pairs, NativeArray<SpaceBody> bodies, int i, float3 at)
        {
            float sum = 0f;
            SpaceBody me = bodies[i];
            for (int k = 0; k < pairs.Length; k++)
            {
                int other = pairs[k].A == i ? pairs[k].B : pairs[k].B == i ? pairs[k].A : -1;
                if (other < 0) continue;
                SpaceBody o = bodies[other];
                sum += math.max(0f, -(me.Loose && o.Loose ? math.distance(at.xz, o.At.xz) - 2f * BodySpace.LooseRadius : CombatBodies.Gap(at.xz, me.Heading, me.Shape, o.At.xz, o.Heading, o.Shape)));
            }
            return sum;
        }

        /// <summary>Entrou em alguém em quem não estava: mesmo quem já está preso num não pode sair por dentro de outro.</summary>
        static bool Enters(NativeList<Pair> pairs, NativeArray<SpaceBody> bodies, int i, float3 was)
        {
            SpaceBody me = bodies[i];
            for (int k = 0; k < pairs.Length; k++)
            {
                int other = pairs[k].A == i ? pairs[k].B : pairs[k].B == i ? pairs[k].A : -1;
                if (other < 0) continue;
                SpaceBody o = bodies[other];
                if (me.Loose && o.Loose) continue;
                if (CombatBodies.Gap(me.At.xz, me.Heading, me.Shape, o.At.xz, o.Heading, o.Shape) < -0.05f && CombatBodies.Gap(was.xz, me.Heading, me.Shape, o.At.xz, o.Heading, o.Shape) > -0.02f) return true;
            }
            return false;
        }

        static bool EnemyNear(NativeArray<SpaceBody> bodies, int i)
        {
            for (int j = 0; j < bodies.Length; j++)
                if (bodies[j].Village != bodies[i].Village && !bodies[j].Prey && math.distancesq(bodies[j].At, bodies[i].At) < BodySpace.EnemyNear * BodySpace.EnemyNear) return true;
            return false;
        }

        /// <summary>Anda de lado tanto, se o chão deixa: sem entrar em parede, sem chegar à beira mais que o meio da célula.</summary>
        void Shift(ref VoxelReader world, ref SpaceBody b, float2 by)
        {
            if (math.lengthsq(by) < 1e-10f) return;
            if (Flat) { b.At.xz += by; return; }
            float3 to = b.At;
            to.xz += by;
            int y = (int)math.floor(b.At.y + 0.01f);
            for (int axis = 0; axis < 2; axis++)
            {
                float move = by[axis];
                if (math.abs(move) < 1e-6f) continue;
                int2 cell = (int2)math.floor(b.At.xz);
                float now = b.At[axis * 2], next = now + move, middle = cell[axis] + 0.5f;
                bool beyond = move > 0f ? next > middle : next < middle;
                if (beyond)
                {
                    int2 beside = cell;
                    beside[axis] += move > 0f ? 1 : -1;
                    if (!Stands(ref world, beside, y)) next = move > 0f ? math.max(now, middle) : math.min(now, middle);
                }
                float3 at = b.At;
                at[axis * 2] = next;
                int2 column = (int2)math.floor(at.xz);
                if (!math.all(column == cell) && !Stands(ref world, column, y)) continue;
                b.At = at;
            }
        }

        static bool Stands(ref VoxelReader world, int2 column, int y) => NavCore.IsWalkable(ref world, new int3(column.x, y, column.y));
    }

    /// <summary>Roda depois de quem anda (aldeões, orcs, feras, lutadores de ficha), só com inimigo no mundo.</summary>
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(VoxelWorldSystemGroup))]
    [UpdateAfter(typeof(CombatSystem))]
    [UpdateAfter(typeof(RaidSystem))]
    [UpdateAfter(typeof(WildFaunaSystem))]
    public partial class BodySpaceSystem : SystemBase
    {
        BodyCollector _collector;
        NativeList<SpaceBody> _bodies;
        NativeHashMap<Entity, BodyMemory> _memory;
        CombatTerrain _terrain;
        public BodyTuning Tuning = BodyTuning.Default;
        /// <summary>De quem é a vez nas passagens de uma célula.</summary>
        public readonly Narrows Narrows = new Narrows();

        public double LastMs { get; private set; }
        /// <summary>Os corpos do último passo, já separados (testes e bancada).</summary>
        public NativeArray<SpaceBody>.ReadOnly Bodies => _bodies.AsArray().AsReadOnly();

        protected override void OnCreate()
        {
            _collector = new BodyCollector(EntityManager);
            _bodies = new NativeList<SpaceBody>(64, Allocator.Persistent);
            _memory = new NativeHashMap<Entity, BodyMemory>(64, Allocator.Persistent);
            _terrain = new CombatTerrain(this);
            RequireForUpdate<WorldTime>();
        }

        protected override void OnDestroy()
        {
            _collector.Dispose();
            _bodies.Dispose();
            _memory.Dispose();
            _terrain.Dispose();
        }

        protected override void OnUpdate()
        {
            long started = System.Diagnostics.Stopwatch.GetTimestamp();
            EntityManager em = EntityManager;
            _bodies.Clear();
            if (!CombatSheets.Ready || !_collector.AnyEnemy()) { if (_memory.Count > 0) { _memory.Clear(); Narrows.Clear(); } LastMs = 0; return; }
            Entity colony = SystemAPI.GetSingletonEntity<WorldTime>();
            ColonyClock time = em.HasComponent<ColonyClock>(colony) ? em.GetComponentData<ColonyClock>(colony) : new ColonyClock { TimeScale = 1f };
            float dt = time.DeltaTime(SystemAPI.Time.DeltaTime);
            if (dt <= 0f) return;
            double clock = em.GetComponentData<WorldTime>(colony).Seconds;
            _collector.Collect(_bodies, clock);
            _collected = clock;
            if (_bodies.Length < 1) { _memory.Clear(); return; }
            foreach ((Entity a, Entity b) in Narrows.Crossing)
                foreach (Entity e in new[] { a, b })
                    if (_memory.TryGetValue(e, out BodyMemory m)) { m.Passes = clock / CombatClock.Rate(time) + BodySpace.PassFor; _memory[e] = m; }
            Narrows.Crossing.Clear();
            if (Narrows.Queue > 0)
                for (int i = 0; i < _bodies.Length; i++)
                    if (Narrows.Waits(_bodies[i].Entity)) { SpaceBody b = _bodies[i]; b.Queues = true; _bodies[i] = b; }
            if (_memory.Capacity < _bodies.Length) _memory.Capacity = _bodies.Length * 2;
            bool flat = !_terrain.Open(out VoxelReader.JobView view);
            new BodySpaceJob { Bodies = _bodies, Memory = _memory, Tuning = Tuning, Terrain = view, Flat = flat, Dt = dt, Now = clock / CombatClock.Rate(time) }.Schedule(Dependency).Complete();
            Dependency = default;
            for (int i = 0; i < _bodies.Length; i++) Write(em, _bodies[i]);
            LastMs = (System.Diagnostics.Stopwatch.GetTimestamp() - started) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        }

        double _collected;

        /// <summary>Os corpos como ficaram no fim do quadro passado, se foi mesmo o passado. Falso: quem pediu junta os seus.</summary>
        public bool Lend(NativeList<SpaceBody> into, double clock, double step)
        {
            if (_bodies.Length == 0 || clock <= _collected || clock - _collected > step * 1.5 + 1e-6) return false;
            into.CopyFrom(_bodies);
            return true;
        }

        /// <summary>O que lembra deste corpo, para o save.</summary>
        public bool Recall(Entity e, out BodyMemory m) => _memory.TryGetValue(e, out m);
        public void Remember(Entity e, in BodyMemory m) => _memory[e] = m;

        static void Write(EntityManager em, in SpaceBody b)
        {
            bool waits = b.Held > 0.12f;
            if (em.HasComponent<VillagerBody>(b.Entity))
            {
                VillagerBody v = em.GetComponentData<VillagerBody>(b.Entity);
                if (!b.Moved && v.Held == b.Held && !waits && v.Heading == b.Heading) return;
                v.Position = b.At;
                v.Heading = b.Heading;
                v.Held = b.Held;
                if (waits) v.Gait = VillagerGait.Waiting;
                em.SetComponentData(b.Entity, v);
                return;
            }
            if (em.HasComponent<Raider>(b.Entity))
            {
                Raider r = em.GetComponentData<Raider>(b.Entity);
                if (!b.Moved && r.Held == b.Held && !waits && r.Heading == b.Heading) return;
                r.Position = b.At;
                r.Heading = b.Heading;
                r.Held = b.Held;
                if (waits) r.Moving = false;
                em.SetComponentData(b.Entity, r);
                return;
            }
            if (em.HasComponent<WildAnimal>(b.Entity))
            {
                WildAnimal a = em.GetComponentData<WildAnimal>(b.Entity);
                if (!b.Moved && !waits && a.Heading == b.Heading && a.Held == b.Held) return;
                a.Position = b.At;
                a.Heading = b.Heading;
                a.Held = b.Held;
                if (waits) a.Moving = false;
                em.SetComponentData(b.Entity, a);
                return;
            }
            CombatBody f = em.GetComponentData<CombatBody>(b.Entity);
            if (!b.Moved && !waits && f.Heading == b.Heading) return;
            f.Position = b.At;
            f.Heading = b.Heading;
            if (waits) f.Moving = false;
            em.SetComponentData(b.Entity, f);
        }
    }

    /// <summary>O terreno para os jobs da luta, montado dos singletons, sem alocar. Guarda as consultas e as coleções vazias que um mundo sem terreno exige.</summary>
    public sealed class CombatTerrain : System.IDisposable
    {
        readonly SystemBase _system;
        readonly EntityQuery _state, _config, _blocks, _parts, _lava, _wall;
        NativeHashMap<int3, Entity> _noMap;
        NativeHashSet<int3> _noSet;

        public CombatTerrain(SystemBase system)
        {
            _system = system;
            EntityManager em = system.EntityManager;
            _state = em.CreateEntityQuery(ComponentType.ReadOnly<VoxelWorldState>());
            _config = em.CreateEntityQuery(ComponentType.ReadOnly<VoxelWorldConfig>());
            _blocks = em.CreateEntityQuery(ComponentType.ReadOnly<BlockRegistry>());
            _parts = em.CreateEntityQuery(ComponentType.ReadOnly<MechanicsState>());
            _lava = em.CreateEntityQuery(ComponentType.ReadOnly<LavaState>());
            _wall = em.CreateEntityQuery(ComponentType.ReadOnly<FireWallState>());
            _noMap = new NativeHashMap<int3, Entity>(1, Allocator.Persistent);
            _noSet = new NativeHashSet<int3>(1, Allocator.Persistent);
        }

        public void Dispose()
        {
            _state.Dispose(); _config.Dispose(); _blocks.Dispose(); _parts.Dispose(); _lava.Dispose(); _wall.Dispose();
            _noMap.Dispose();
            _noSet.Dispose();
        }

        /// <summary>Falso num mundo sem terreno (chão plano).</summary>
        public bool Open(out VoxelReader.JobView view)
        {
            view = default;
            bool has = !_state.IsEmptyIgnoreFilter && !_config.IsEmptyIgnoreFilter && !_blocks.IsEmptyIgnoreFilter;
            if (has)
            {
                view.Config = _config.GetSingleton<VoxelWorldConfig>();
                view.Loaded = _state.GetSingleton<VoxelWorldState>().LoadedSubchunks;
                view.Blocks = _blocks.GetSingleton<BlockRegistry>().Value;
                if (!_parts.IsEmptyIgnoreFilter)
                {
                    MechanicsState parts = _parts.GetSingleton<MechanicsState>();
                    view.Objects = parts.Occupancy; view.Passable = parts.Passable; view.Barriers = parts.Barriers;
                }
                if (!_lava.IsEmptyIgnoreFilter) view.Lava = _lava.GetSingleton<LavaState>().Cells;
                if (!_wall.IsEmptyIgnoreFilter) view.FireWall = _wall.GetSingleton<FireWallState>().Cells;
                view.Barred = true; // porta fechada barra quem vem de fora
            }
            view.Cells = _system.GetBufferLookup<VoxelCell>(true);
            if (!view.Loaded.IsCreated) view.Loaded = _noMap;
            if (!view.Objects.IsCreated) view.Objects = _noMap;
            if (!view.Passable.IsCreated) view.Passable = _noSet;
            if (!view.Barriers.IsCreated) view.Barriers = _noSet;
            return has;
        }
    }
}
