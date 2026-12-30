using System.Collections.Generic;
using Hearth.Fighting;
using Hearth.Voxels;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// Os últimos passos de quem vai bater em alguém (BASE-5, 3.13 e seção 6). Perto do inimigo ninguém usa a
    /// busca de caminho: cada um tem o seu lugar em volta dele (<see cref="CombatSeats"/>), encosta de frente
    /// sem entrar no corpo de ninguém, e acompanha se ele anda. Com o lugar tomado, espera na volta de fora.
    /// </summary>
    public partial class VillagerSystem
    {
        /// <summary>A que distância troca o caminho pelo passo direto, até que desnível, e por quanto tempo volta ao caminho se algo o barra (segundos do relógio do jogo).</summary>
        const float SteerFrom = 8f, SteerHeight = 1.6f;
        const double DetourFor = 4.0;

        BodyCollector _bodyCollector;
        CombatTerrain _fightTerrain;
        NativeList<SpaceBody> _spaceBodies;
        NativeList<SeatBody> _seatBodies;
        NativeList<Seeker> _seekers;
        readonly Dictionary<Entity, Seat> _seats = new Dictionary<Entity, Seat>();
        readonly Dictionary<Entity, SpaceBody> _bodyOf = new Dictionary<Entity, SpaceBody>();
        readonly Dictionary<Entity, double> _detour = new Dictionary<Entity, double>();
        /// <summary>Onde cada inimigo estava no quadro passado, e a quanto por segundo anda agora.</summary>
        readonly Dictionary<Entity, (float3 At, float2 Pace)> _foePace = new Dictionary<Entity, (float3, float2)>();
        /// <summary>A partir deste nível, corta o caminho de quem anda em vez de correr atrás; e quantos segundos à frente olha, no máximo.</summary>
        const int HeadsOffFrom = TradeLevels.Experienced;
        const float HeadsOffMost = 1.2f;
        readonly List<Entity> _seekerOf = new List<Entity>();
        readonly Dictionary<int, int> _bodyIndex = new Dictionary<int, int>();

        /// <summary>Testes: anda até lá agora, sem escolher o que fazer.</summary>
        public bool WalkForTests(Entity v, int3 goal) => StartWalk(v, goal);

        void CreateFight()
        {
            _bodyCollector = new BodyCollector(EntityManager);
            _fightTerrain = new CombatTerrain(this);
            _spaceBodies = new NativeList<SpaceBody>(64, Allocator.Persistent);
            _seatBodies = new NativeList<SeatBody>(64, Allocator.Persistent);
            _seekers = new NativeList<Seeker>(32, Allocator.Persistent);
        }

        void DestroyFight()
        {
            _bodyCollector?.Dispose();
            _fightTerrain?.Dispose();
            if (_spaceBodies.IsCreated) { _spaceBodies.Dispose(); _seatBodies.Dispose(); _seekers.Dispose(); }
        }

        /// <summary>Quem luta de perto agora, e o lugar de cada um, antes de alguém andar neste quadro.</summary>
        void FightFrame(NativeArray<Entity> villagers)
        {
            EntityManager em = EntityManager;
            if (!CombatSheets.Ready || !_bodyCollector.AnyEnemy())
            {
                if (_seats.Count > 0) _seats.Clear();
                if (_fightOrders.Count > 0) _fightOrders.Clear();
                Tally.Quiet += _dt;
                EndBattle();
                if (_bodyOf.Count > 0) _bodyOf.Clear();
                if (_detour.Count > 0) _detour.Clear();
                if (_foePace.Count > 0) _foePace.Clear();
                return;
            }
            // Os corpos que o BodySpace juntou no fim do quadro passado são os de agora: não se junta tudo outra vez.
            _space ??= World.GetExistingSystemManaged<BodySpaceSystem>();
            if (_space == null || !_space.Lend(_spaceBodies, _now, _dt * _clockRate)) _bodyCollector.Collect(_spaceBodies, _now);
            _seatBodies.Clear();
            _seekers.Clear();
            _bodyOf.Clear();
            _bodyIndex.Clear();
            _seekerOf.Clear();
            for (int i = 0; i < _spaceBodies.Length; i++)
            {
                SpaceBody b = _spaceBodies[i];
                if (!em.Exists(b.Entity)) { b.Kind = BodyKind.Fighter; b.Prey = true; b.Entity = Entity.Null; _spaceBodies[i] = b; _seatBodies.Add(new SeatBody { Out = true }); continue; }
                _bodyOf[b.Entity] = b;
                _bodyIndex[b.Entity.Index] = i;
                if (TacticsOn && !b.Village)
                {
                    float2 pace = default;
                    if (_foePace.TryGetValue(b.Entity, out var was) && _dt > 1e-5f && math.distancesq(was.At.xz, b.At.xz) < 1f) pace = math.lerp(was.Pace, (b.At.xz - was.At.xz) / _dt, 0.4f);
                    _foePace[b.Entity] = (b.At, pace);
                }
                // Quem só passa por ali não toma o lugar de ninguém: sai da frente quando encostam nele.
                _seatBodies.Add(new SeatBody { Id = b.Id, At = b.At, Heading = b.Heading, Shape = b.Shape, Out = b.Down || (b.Village && !b.Fights) });
            }
            BattleFrame(villagers);
            for (int i = 0; i < _spaceBodies.Length; i++)
            {
                SpaceBody b = _spaceBodies[i];
                if (b.Kind != BodyKind.Villager || !b.Fights || !em.HasComponent<VillagerTask>(b.Entity)) continue;
                VillagerTask task = em.GetComponentData<VillagerTask>(b.Entity);
                if (task.Entity == Entity.Null || !_bodyIndex.TryGetValue(task.Entity.Index, out int target) || _spaceBodies[target].Entity != task.Entity) continue;
                if (Combat.RangedOf(em, b.Entity, em.GetComponentData<Villager>(b.Entity).Profession)) continue;
                if (math.distance(b.At.xz, _spaceBodies[target].At.xz) > SteerFrom + 4f) continue;
                bool told = _fightOrders.TryGetValue(b.Entity, out SoldierMind order);
                if (told && order.Move is not (FightMove.Free or FightMove.Engage))
                {
                    // Vai a um ponto, e não a um lado do inimigo: o chão dele é o ponto.
                    if (order.HasStand) { SeatBody mine = _seatBodies[i]; mine.At = order.Stand; _seatBodies[i] = mine; }
                    continue;
                }
                _seats.TryGetValue(b.Entity, out Seat seat);
                _seekers.Add(new Seeker { Id = b.Id, Body = i, Target = target, At = b.At, Seat = seat, Side = told && order.HasSide && !(seat.Has && seat.Target == _spaceBodies[target].Id) ? order.Side : float.NaN }); // o lado vale ao chegar; depois, ninguém troca de lugar à toa
                _seekerOf.Add(b.Entity);
            }
            _seats.Clear();
            if (_seekers.Length == 0) return;
            bool flat = !_fightTerrain.Open(out VoxelReader.JobView view);
            view.Barred = false; // quem é da vila passa pela porta
            em.CompleteDependencyBeforeRO<VoxelCell>();
            new SeatsJob { Seekers = _seekers, Bodies = _seatBodies, Terrain = view, Flat = flat, Now = _now / _clockRate }.Run();
            for (int i = 0; i < _seekers.Length; i++) _seats[_seekerOf[i]] = _seekers[i].Seat;
        }

        /// <summary>
        /// Um passo de quem já está perto de quem enfrenta. Falso: ainda vai pelo caminho (longe, em outro
        /// andar, barrado, ou luta de longe).
        /// </summary>
        bool FightStep(Entity v)
        {
            EntityManager em = EntityManager;
            VillagerTask task = em.GetComponentData<VillagerTask>(v);
            if (task.Entity == Entity.Null || !_seats.TryGetValue(v, out Seat seat) || !_bodyOf.TryGetValue(task.Entity, out SpaceBody enemy)) return false;
            if (_detour.TryGetValue(v, out double until)) { if (_now < until && until < _now + 2 * DetourFor) return false; _detour.Remove(v); }
            VillagerBody body = em.GetComponentData<VillagerBody>(v);
            if (math.abs(body.Position.y - enemy.At.y) > SteerHeight || math.distance(body.Position.xz, enemy.At.xz) > SteerFrom) return false;
            PathState path = em.GetComponentData<PathState>(v);
            if (!seat.Has)
            {
                // Nem encostado nem na espera: vai pelo caminho até onde der.
                if (!path.Active && math.distance(body.Position, enemy.At) > Combat.StandReach) GoAround(v, enemy.At);
                return false;
            }
            if (path.Active) { path.Active = false; em.SetComponentData(v, path); }
            Villager who = em.GetComponentData<Villager>(v);
            float reach = Combat.ReachOf(em, v, who.Profession, who.IronSword);
            bool inReach = FarFrom(body.Position, enemy) <= reach;
            float2 to = seat.At.xz - body.Position.xz;
            float far = math.length(to);
            // No lugar; ou apertado entre os seus, mas já ao alcance: luta dali.
            if (far <= 0.05f || (inReach && body.Held > 0.3f))
            {
                if (seat.Ring == 0 || inReach) { DoDefend(v, task); return true; }
                Turn(ref body, enemy.At);
                body.Working = false;
                em.SetComponentData(v, body);
                Count(v, task);
                return true;
            }
            Walk walk = PrepareWalk(v, path);
            body = walk.Body;
            // Contorna o inimigo em vez de tentar passar por dentro dele.
            float2 from = body.Position.xz - enemy.At.xz, goal = seat.At.xz;
            float now = math.atan2(from.x, from.y), turn = seat.Angle - now;
            turn -= math.round(turn / (2f * math.PI)) * 2f * math.PI;
            if (math.abs(turn) > 0.5f && math.length(from) < math.distance(seat.At.xz, enemy.At.xz) + 1.2f)
            {
                math.sincos(now + math.clamp(turn, -0.5f, 0.5f), out float s, out float c);
                goal = enemy.At.xz + new float2(s, c) * (math.distance(seat.At.xz, enemy.At.xz) + 0.3f);
            }
            // Quem anda não espera: o experiente vai aonde ele vai estar; o novato corre atrás de onde ele estava.
            if (TacticsOn && !inReach && _foePace.TryGetValue(task.Entity, out var foe) && math.lengthsq(foe.Pace) > 1f && FitOf(v, who).Level >= HeadsOffFrom)
            {
                // Quem vem na direção dele chega sozinho: só conta o que o inimigo anda para longe ou para o lado.
                float2 mine = math.normalizesafe(body.Position.xz - enemy.At.xz), pace = foe.Pace - mine * math.max(0f, math.dot(foe.Pace, mine));
                goal += pace * math.min(HeadsOffMost, math.distance(body.Position.xz, enemy.At.xz) / TacticsRules.Pace);
            }
            to = goal - body.Position.xz;
            float dist = math.length(to), step = math.min(dist, walk.Budget / Ground(body.Position));
            if (dist > 1e-3f)
            {
                float3 was = body.Position;
                if (KeepsOut(v, was, was + new float3(to.x, 0f, to.y) / dist * math.max(step, 0.6f)))
                {
                    // O lugar dele está marcado: espera na borda, batendo se alcança.
                    if (inReach) { DoDefend(v, task); return true; }
                    Turn(ref body, enemy.At);
                    em.SetComponentData(v, body);
                    return true;
                }
                if (!CombatGround.Step(ref _w, ref body.Position, to / dist, step, 1))
                {
                    GoAround(v, enemy.At);
                    return true;
                }
                body.Rise -= body.Position.y - was.y; // o degrau sobe aos poucos na tela
            }
            if (math.distance(body.Position.xz, enemy.At.xz) < 3.5f) Turn(ref body, enemy.At); else body.Heading = math.atan2(to.x, to.y);
            body.Gait = VillagerGait.Stepping;
            body.Walk += _dt * 9f;
            em.SetComponentData(v, body);
            Count(v, task);
            return true;
        }

        BodySpaceSystem _space;

        /// <summary>Numa passagem de uma célula, um de cada vez: espera parado enquanto a vez é de outro.</summary>
        bool ItsTurn(Entity v, PathState path)
        {
            _space ??= World.GetExistingSystemManaged<BodySpaceSystem>();
            if (_space == null) return true;
            DynamicBuffer<PathStep> steps = EntityManager.GetBuffer<PathStep>(v, true);
            if (path.Next >= steps.Length) return true;
            VillagerBody body = EntityManager.GetComponentData<VillagerBody>(v);
            int was = path.Next;
            while (path.Next + 1 < steps.Length && Narrows.Past(body.Position, steps[path.Next].Cell, steps[path.Next + 1].Cell)) path.Next++;
            if (path.Next != was) EntityManager.SetComponentData(v, path);
            if (_space.Narrows.MayStep(v, body.Position, steps[path.Next].Cell, steps[math.min(path.Next + 1, steps.Length - 1)].Cell, ref _w, _now / _clockRate)) return true;
            body.Gait = VillagerGait.Waiting;
            if (_space.Narrows.BackOff(body.Position, out float2 away) && CombatGround.Step(ref _w, ref body.Position, away, VillagerRules.WalkSpeed * _dt * 0.6f, 1)) { body.Gait = VillagerGait.Stepping; body.Walk += _dt * 6f; }
            EntityManager.SetComponentData(v, body);
            return false;
        }

        /// <summary>A distância que conta para o golpe de quem está de pé.</summary>
        static float FarFrom(float3 at, in SpaceBody enemy) => enemy.Kind == BodyKind.Beast ? CombatBodies.Bite(at, enemy.At, enemy.Heading, enemy.Shape)
            : CombatBodies.Reach(at, enemy.At, enemy.Heading, enemy.Shape) - (enemy.Kind == BodyKind.Fighter ? enemy.Shape.Radius : CombatBodies.Thick(enemy.Shape));

        /// <summary>Quanto o chão debaixo dele custa (a lama e a areia atrasam o passo direto como atrasam o caminho).</summary>
        float Ground(float3 at)
        {
            int3 feet = (int3)math.floor(at + new float3(0f, 0.01f, 0f));
            ushort floor = _w.Block(feet - new int3(0, 1, 0));
            return math.max(0.1f, NavCore.FloorFactor(floor) * NavCore.CellFactor(ref _w, feet, floor));
        }

        /// <summary>Algo no meio: por uns segundos vai pelo caminho em vez do passo direto.</summary>
        void GoAround(Entity v, float3 to)
        {
            _detour[v] = _now + DetourFor;
            Nav.WorkSpots(ref _w, (int3)math.floor(to + new float3(0f, 0.01f, 0f)), _goals);
            if (_goals.Count > 0 && StartWalk(v, _goals)) return;
            Finish(v);
            _think[v] = 0.25f;
        }

        /// <summary>De tempos em tempos olha de novo quem enfrentar, sem parar de andar.</summary>
        void Count(Entity v, VillagerTask task)
        {
            task.Timer -= _dt;
            if (task.Timer > 0f) { EntityManager.SetComponentData(v, task); return; }
            Finish(v);
            _think[v] = 0;
            _urgent.Add(v);
        }

        static void Turn(ref VillagerBody body, float3 to)
        {
            float3 d = to - body.Position;
            if (math.lengthsq(d.xz) > 1e-4f) body.Heading = math.atan2(d.x, d.z);
        }
    }
}
