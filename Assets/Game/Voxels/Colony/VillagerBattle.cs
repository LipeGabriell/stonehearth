using System.Collections.Generic;
using Hearth.Fighting;
using Hearth.Voxels;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>A conta de uma luta, para a bancada e para o relatório. Não vai ao save.</summary>
    public struct BattleTally
    {
        public float Seconds, LifeLost, Shots, ShotsBlocked;
        /// <summary>Há quantos segundos não há inimigo de pé por perto.</summary>
        public float Quiet;
        public int Fallen, Swaps, Calls, Dodged, AreaHits, Together;

        public override string ToString() => $"{Seconds:0} s de luta, {LifeLost * 100f:0}% de vida perdida somando todos, {Fallen} caídos, {Swaps} trocas, {Calls} chamados, {Dodged} golpes em área desviados e {AreaHits} levados, "
            + $"{(Shots > 0f ? ShotsBlocked / Shots * 100f : 0f):0}% dos tiros com aliado na linha.";
    }

    /// <summary>
    /// A luta em grupo (BASE-5, 3.16): junta quem luta e quem ataca, pergunta ao <see cref="TacticsJob"/> o que cada
    /// um faz agora, e cumpre. Todo quadro, para todos os que lutam: ninguém espera a vez para decidir.
    /// </summary>
    public partial class VillagerSystem
    {
        NativeList<Soldier> _soldiers;
        NativeList<FoeSeen> _foesSeen;
        NativeHashMap<int, SoldierMind> _soldierMinds;
        NativeHashMap<int, SquadMind> _squadMinds;
        NativeList<CallMade> _callsMade;
        readonly Dictionary<Entity, SoldierMind> _fightOrders = new Dictionary<Entity, SoldierMind>();
        readonly Dictionary<int, Entity> _soldierOf = new Dictionary<int, Entity>(), _foeOf = new Dictionary<int, Entity>();
        readonly Dictionary<int, (int Squad, float Bond)> _squadOf = new Dictionary<int, (int, float)>();
        readonly Dictionary<int, FightRole> _picked = new Dictionary<int, FightRole>();
        /// <summary>Quem lutou em cada esquadrão nesta luta, quantos inimigos havia no auge, e quando se viu o último.</summary>
        readonly Dictionary<int, HashSet<int>> _fought = new Dictionary<int, HashSet<int>>();
        double _lastFoe;
        int _squadDay;

        /// <summary>A coordenação ligada (os testes medem sem ela).</summary>
        public bool TacticsOn = TacticsRules.On;
        /// <summary>O tempo da última conta da tática, com juntar e devolver (ms).</summary>
        public double TacticsMs { get; private set; }
        /// <summary>Só o job, dentro dela (ms).</summary>
        public double TacticsJobMs { get; private set; }

        void CreateBattle()
        {
            _soldiers = new NativeList<Soldier>(32, Allocator.Persistent);
            _foesSeen = new NativeList<FoeSeen>(32, Allocator.Persistent);
            _soldierMinds = new NativeHashMap<int, SoldierMind>(64, Allocator.Persistent);
            _squadMinds = new NativeHashMap<int, SquadMind>(8, Allocator.Persistent);
            _callsMade = new NativeList<CallMade>(8, Allocator.Persistent);
        }

        void DestroyBattle()
        {
            if (!_soldiers.IsCreated) return;
            _soldiers.Dispose();
            _foesSeen.Dispose();
            _soldierMinds.Dispose();
            _squadMinds.Dispose();
            _callsMade.Dispose();
        }

        /// <summary>O que a tática mandou esta pessoa fazer agora (a ficha dela, os testes).</summary>
        public bool OrderOf(Entity v, out SoldierMind order) => _fightOrders.TryGetValue(v, out order);

        /// <summary>O papel de alguém e por quê, para a ficha.</summary>
        public static FightRole RoleOf(EntityManager em, Entity v, out string why)
        {
            why = "";
            Villager who = em.GetComponentData<Villager>(v);
            FighterStats s = CombatVillagers.StatsOf(em, v);
            FightRole picked = Squads.Picked(em, who.Id);
            FightRole role = who.Profession == Profession.Healer ? FightRole.Support : s.Reach >= 5f ? FightRole.Ranged : s.Defense >= 3f || s.Health * (1f + s.Defense) >= 130f ? FightRole.Front : FightRole.Attack;
            why = role switch
            {
                FightRole.Support => "Trata os feridos, sempre longe do inimigo.",
                FightRole.Ranged => $"Alcança {s.Reach:0} blocos.",
                _ => $"{s.Health:0} de vida e defesa {s.Defense.ToString("0.#", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"))}.",
            };
            return picked != FightRole.None ? picked : role;
        }

        public BattleTally Tally;
        /// <summary>Os números da coordenação (a medida os varre).</summary>
        public TacticsTuning Tactics = TacticsTuning.Default;
        readonly Dictionary<int, float> _healthWas = new Dictionary<int, float>();
        readonly HashSet<int> _downWas = new HashSet<int>();

        void Score()
        {
            EntityManager em = EntityManager;
            BattleTally t = Tally;
            if (_foesSeen.Length == 0) { t.Quiet += _dt; _healthWas.Clear(); Tally = t; return; }
            bool fight = false;
            var at = new NativeArray<float3>(_soldiers.Length, Allocator.Temp);
            for (int i = 0; i < _soldiers.Length; i++) at[i] = _soldiers[i].Down ? new float3(1e6f) : _soldiers[i].At;
            for (int i = 0; i < _soldiers.Length; i++)
            {
                Soldier s = _soldiers[i];
                if (_healthWas.TryGetValue(s.Id, out float was) && s.Health < was) t.LifeLost += was - s.Health;
                _healthWas[s.Id] = s.Health;
                if (s.Down) { if (_downWas.Add(s.Id)) t.Fallen++; continue; }
                _downWas.Remove(s.Id);
                if (!_soldierMinds.ContainsKey(s.Id)) continue;
                for (int f = 0; f < _foesSeen.Length; f++) fight |= math.distancesq(_foesSeen[f].At, s.At) < 16f;
                if (!s.Ranged || s.Aim == 0 || !_soldierOf.TryGetValue(s.Id, out Entity v) || !em.GetComponentData<VillagerBody>(v).Working) continue;
                for (int f = 0; f < _foesSeen.Length; f++)
                    if (_foesSeen[f].Id == s.Aim && math.distance(_foesSeen[f].At, s.At) <= s.Reach + 0.5f)
                    {
                        t.Shots += _dt;
                        if (TacticsJob.Blocked(at, i, s.At, _foesSeen[f].At, 0.9f + _foesSeen[f].Shape.Most)) t.ShotsBlocked += _dt;
                    }
            }
            if (fight) { t.Seconds += _dt; t.Quiet = 0f; } else if (t.Seconds > 0f) t.Quiet += _dt;
            for (int i = 0; i < _callsMade.Length; i++) { t.Calls++; if (_callsMade[i].Call == FightCall.Swap) t.Swaps++; }
            int hits = _combat != null ? _combat.AreaHits : 0;
            t.AreaHits += math.max(0, hits - _areaHitsSeen);
            _areaHitsSeen = hits;
            Tally = t;
        }

        int _areaHitsSeen;

        void BattleFrame(NativeArray<Entity> villagers)
        {
            EntityManager em = EntityManager;
            _fightOrders.Clear();
            if (!TacticsOn) { _soldierMinds.Clear(); return; }
            long started = System.Diagnostics.Stopwatch.GetTimestamp();
            _foesSeen.Clear();
            _foeOf.Clear();
            for (int i = 0; i < _spaceBodies.Length; i++)
            {
                SpaceBody b = _spaceBodies[i];
                if (b.Village || b.Prey || b.Loose) continue;
                float health = 24f, reach = Combat.MeleeReach;
                bool big = b.Shape.Most > 1.7f;
                switch (b.Kind)
                {
                    case BodyKind.Raider:
                    {
                        Raider r = em.GetComponentData<Raider>(b.Entity);
                        if (r.State == RaiderState.Flee) continue;
                        health = r.Health;
                        big = false;
                        break;
                    }
                    case BodyKind.Beast:
                    {
                        WildAnimal a = em.GetComponentData<WildAnimal>(b.Entity);
                        if (a.State != WildAnimalState.Hunt) continue; // o bicho quieto não é luta
                        health = a.Health;
                        reach = b.Shape.Front + 1f;
                        big = a.Variant == FaunaVariant.Giant;
                        break;
                    }
                    case BodyKind.Fighter:
                        if (!CombatFighters.AgainstTheVillage(em, b.Entity)) continue;
                        health = em.GetComponentData<Vitals>(b.Entity).Health;
                        reach = b.Shape.Front + 1.5f;
                        break;
                }
                _foesSeen.Add(new FoeSeen { Id = b.Id, At = b.At, Heading = b.Heading, Shape = b.Shape, Health = health, Reach = reach, Big = big });
                _foeOf[b.Id] = b.Entity;
            }
            if (_foesSeen.Length == 0) { Score(); EndBattle(); return; }
            _soldiers.Clear();
            _soldierOf.Clear();
            ReadSquads(em);
            bool any = false;
            for (int i = 0; i < _spaceBodies.Length; i++)
            {
                SpaceBody b = _spaceBodies[i];
                if (b.Kind != BodyKind.Villager || !em.HasComponent<Villager>(b.Entity)) continue;
                Villager who = em.GetComponentData<Villager>(b.Entity);
                Fit fit = FitOf(b.Entity, who);
                bool healer = who.Profession == Profession.Healer, fights = fit.Fights;
                _squadOf.TryGetValue(who.Id, out (int Squad, float Bond) squad);
                bool member = squad.Squad != 0;
                if (!fights && !(healer && member) && !(b.Down && member)) continue; // o caído do esquadrão conta: os outros o cobrem
                if (who.Retired || who.IsTrader && !em.HasComponent<NeighbourFolk>(b.Entity)) continue;
                VillagerTask task = em.GetComponentData<VillagerTask>(b.Entity);
                VillagerBody body = em.GetComponentData<VillagerBody>(b.Entity);
                CombatVillagers.Card card = fit.Card;
                int level = fit.Level;
                _picked.TryGetValue(who.Id, out FightRole pick);
                int aim = 0;
                if (task.Kind == TaskKind.Defend && task.Entity != Entity.Null && _bodyOf.TryGetValue(task.Entity, out SpaceBody aimed)) aim = aimed.Id;
                _soldiers.Add(new Soldier
                {
                    Id = who.Id, Squad = squad.Squad, At = b.At, Shape = b.Shape, Health = em.GetComponentData<VillagerNeeds>(b.Entity).Health,
                    Tough = card.Numbers.Points * (1f + card.Numbers.PlainDefense), Reach = card.Reach, Hits = CombatMath.PerSecond(card.Numbers.PlainAttack, 1f), Skill = TacticsRules.Skill(level, squad.Bond), Level = (byte)level, Fixed = pick, Ranged = card.Ranged, Heals = healer,
                    Down = b.Down, Aim = aim, HurtBy = _now < body.ThreatUntil ? Attacker(b.At) : 0,
                    Busy = task.Kind is not (TaskKind.None or TaskKind.Defend or TaskKind.Patrol or TaskKind.Wander or TaskKind.Leisure or TaskKind.HelpUp) && !(task.Kind == TaskKind.Militia) || task.Kind == TaskKind.HelpUp,
                    Nerve = fit.Nerve,
                });
                _soldierOf[who.Id] = b.Entity;
                any = true;
            }
            if (!any) { EndBattle(); return; }
            bool flat = !_fightTerrain.Open(out VoxelReader.JobView view);
            view.Barred = false;
            em.CompleteDependencyBeforeRO<VoxelCell>();
            long job = System.Diagnostics.Stopwatch.GetTimestamp();
            new TacticsJob { Us = _soldiers, Foes = _foesSeen, Minds = _soldierMinds, Squads = _squadMinds, Calls = _callsMade, Terrain = view, Flat = flat, Now = _now / _clockRate, Tuning = Tactics }.Run();
            TacticsJobMs = (System.Diagnostics.Stopwatch.GetTimestamp() - job) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            foreach (KVPair<int, SoldierMind> m in _soldierMinds)
            {
                if (!_soldierOf.TryGetValue(m.Key, out Entity v)) continue;
                SoldierMind mind = m.Value;
                _fightOrders[v] = mind;
                // Quem segura o inimigo se cobre (o mesmo "Defender-se"): o experiente sempre, os outros só feridos, enquanto a troca não chega.
                if (mind.Move != FightMove.Engage) continue;
                bool skilled = SkillOf(m.Key) >= Tactics.Covers;
                if (mind.Role != FightRole.Front ? !(skilled && Tactics.CoverAll > 0f && _now < em.GetComponentData<VillagerBody>(v).ThreatUntil) : !skilled && em.GetComponentData<VillagerNeeds>(v).Health >= Tactics.SwapAt) continue;
                VillagerBody held = em.GetComponentData<VillagerBody>(v);
                held.GuardUntil = math.max(held.GuardUntil, _now + 1.0);
                em.SetComponentData(v, held);
            }
            for (int i = 0; i < _callsMade.Length; i++) if (_soldierOf.TryGetValue(_callsMade[i].Who, out Entity who)) Balloons.Cue(em, who, BalloonCueKind.Call, (int)_callsMade[i].Call);
            // Quem está na luta agora, para o entrosamento.
            for (int i = 0; i < _soldiers.Length; i++)
            {
                Soldier s = _soldiers[i];
                if (s.Squad == 0 || s.Down || !_soldierMinds.ContainsKey(s.Id)) continue;
                if (!_fought.TryGetValue(s.Squad, out HashSet<int> there)) _fought[s.Squad] = there = new HashSet<int>();
                there.Add(s.Id);
                _lastFoe = _now;
            }
            Score();
            Retarget();
            Care();
            TacticsMs = (System.Diagnostics.Stopwatch.GetTimestamp() - started) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        }

        float SkillOf(int id)
        {
            for (int i = 0; i < _soldiers.Length; i++) if (_soldiers[i].Id == id) return _soldiers[i].Skill;
            return 0f;
        }

        /// <summary>O inimigo encostado em quem apanhou há pouco.</summary>
        int Attacker(float3 at)
        {
            int best = 0;
            float d = 3f;
            for (int f = 0; f < _foesSeen.Length; f++)
            {
                float far = math.distance(_foesSeen[f].At, at) - _foesSeen[f].Shape.Along;
                if (far < d) { d = far; best = _foesSeen[f].Id; }
            }
            return best;
        }

        struct Fit
        {
            public CombatVillagers.Card Card;
            public int Level;
            public float Nerve;
            public bool Fights, Ranged;
            public double Until;
        }

        readonly Dictionary<Entity, Fit> _fightCards = new Dictionary<Entity, Fit>();

        /// <summary>O que ele leva, o nível e a coragem, relidos de meio em meio segundo (cada um no seu quadro).</summary>
        Fit FitOf(Entity v, in Villager who)
        {
            if (_fightCards.TryGetValue(v, out Fit known) && _now < known.Until && known.Until < _now + 4.0) return known;
            if (_fightCards.Count > 256) _fightCards.Clear();
            var fit = new Fit
            {
                Card = CombatVillagers.CardOf(EntityManager, v), Level = ReflexLevel(EntityManager, v), Nerve = (Lives.FightCourage(EntityManager, v, who) - 50) * 0.002f, Fights = Combat.Fighter(EntityManager, v),
                Until = _now + 0.5 * _clockRate * (0.8 + 0.4 * (v.Index & 7) / 8.0),
            };
            _fightCards[v] = fit;
            return fit;
        }

        /// <summary>Os arqueiros que seguram a flecha neste quadro, porque há um dos seus na linha (o RaidSystem diz).</summary>
        public readonly HashSet<Entity> HoldingFire = new HashSet<Entity>();

        double _squadsRead;

        void ReadSquads(EntityManager em)
        {
            if (_now < _squadsRead && _squadsRead < _now + 4.0) return;
            _squadsRead = _now + 0.5 * _clockRate;
            _squadOf.Clear();
            _picked.Clear();
            foreach (SquadMember m in Squads.Members(em)) _squadOf[m.Villager] = (m.Squad, 0f);
            foreach (Squad s in Squads.All(em))
            {
                float bond = Squads.Bond(em, s.Id);
                foreach (SquadMember m in Squads.Members(em)) if (m.Squad == s.Id) _squadOf[m.Villager] = (s.Id, bond);
            }
            foreach (RolePick p in Squads.Picks(em)) _picked[p.Villager] = p.Role;
        }

        /// <summary>Sem inimigo por perto há uns segundos: a luta acabou, e quem a ganhou junto se entende melhor.</summary>
        void EndBattle()
        {
            if (_squadMinds.Count > 0) _squadMinds.Clear();
            if (_soldierMinds.Count > 0) _soldierMinds.Clear();
            if (_fought.Count == 0 || _now - _lastFoe < 5.0 * _clockRate) return;
            foreach (KeyValuePair<int, HashSet<int>> s in _fought) Squads.Won(EntityManager, s.Key, s.Value, _time.Day);
            _fought.Clear();
        }

        void SquadDay(NativeArray<Entity> villagers)
        {
            if (_time.Day == _squadDay) return;
            bool first = _squadDay == 0;
            _squadDay = _time.Day;
            if (first || Squads.Members(EntityManager).Length == 0) return;
            var alive = new HashSet<int>();
            foreach (Entity v in villagers) alive.Add(EntityManager.GetComponentData<Villager>(v).Id);
            Squads.Day(EntityManager, _time.Day, alive);
        }

        /// <summary>Troca o alvo de quem já está na luta, sem largar a tarefa nem parar.</summary>
        void Retarget()
        {
            EntityManager em = EntityManager;
            foreach (KeyValuePair<Entity, SoldierMind> o in _fightOrders)
            {
                if (o.Value.Foe == 0 || !_foeOf.TryGetValue(o.Value.Foe, out Entity foe)) continue;
                VillagerTask task = em.GetComponentData<VillagerTask>(o.Key);
                if (task.Kind != TaskKind.Defend || task.Entity == foe || task.Entity == Entity.Null || !Reasonable(task.Entity, foe)) continue;
                task.Entity = foe;
                task.Target = (int3)math.floor(_bodyOf[foe].At);
                em.SetComponentData(o.Key, task);
            }
        }

        /// <summary>A tática só troca de alvo dentro da mesma luta: até onde a postura e a ronda deixam ir quem decide é o TryDefend.</summary>
        bool Reasonable(Entity now, Entity wanted) => _bodyOf.TryGetValue(wanted, out SpaceBody w) && (!_bodyOf.TryGetValue(now, out SpaceBody n) || math.distance(n.At, w.At) <= 14f);

        /// <summary>O apoio cuida de quem saiu ferido e está ao lado dele, fora do alcance de todos.</summary>
        void Care()
        {
            EntityManager em = EntityManager;
            foreach (KeyValuePair<Entity, SoldierMind> o in _fightOrders)
            {
                if (o.Value.Role != FightRole.Support || o.Value.Move != FightMove.Behind) continue;
                float3 at = em.GetComponentData<VillagerBody>(o.Key).Position;
                Entity patient = Entity.Null;
                float least = TacticsRules.CareUpTo;
                foreach (KeyValuePair<Entity, SoldierMind> p in _fightOrders)
                {
                    if (p.Key == o.Key || p.Value.Move != FightMove.Behind) continue;
                    float h = em.GetComponentData<VillagerNeeds>(p.Key).Health;
                    if (h < least && math.distance(em.GetComponentData<VillagerBody>(p.Key).Position, at) <= TacticsRules.CareReach) { least = h; patient = p.Key; }
                }
                if (patient == Entity.Null) continue;
                VillagerNeeds n = em.GetComponentData<VillagerNeeds>(patient);
                n.Health = math.min(TacticsRules.CareUpTo, n.Health + TacticsRules.CarePerSecond * _dt);
                em.SetComponentData(patient, n);
            }
        }

        /// <summary>A ordem é ir a um ponto (atirar, esperar, juntar-se, ficar atrás): vai direto se dá, ou pelo caminho. Verdadeiro se o quadro dele acabou.</summary>
        bool Obeys(Entity v)
        {
            if (!_fightOrders.TryGetValue(v, out SoldierMind o)) return false;
            if (o.Move == FightMove.Leave) return FallBackNow(v);
            if (o.Looking && o.Move != FightMove.Flinch && EntityManager.GetComponentData<VillagerTask>(v).Kind == TaskKind.Defend)
            {
                // Parado, olhando em volta.
                PathState still = EntityManager.GetComponentData<PathState>(v);
                if (still.Active) { still.Active = false; EntityManager.SetComponentData(v, still); }
                return true;
            }
            if (!o.HasStand || o.Move is FightMove.Free or FightMove.Engage) return false;
            EntityManager em = EntityManager;
            VillagerTask task = em.GetComponentData<VillagerTask>(v);
            if (task.Kind != TaskKind.Defend) return false;
            VillagerBody body = em.GetComponentData<VillagerBody>(v);
            bool foe = task.Entity != Entity.Null && _bodyOf.TryGetValue(task.Entity, out _);
            float3 look = foe ? _bodyOf[task.Entity].At : o.Stand;
            float far = math.distance(body.Position.xz, o.Stand.xz);
            bool shoots = o.Move == FightMove.Shoot && foe;
            PathState path = em.GetComponentData<PathState>(v);
            if (far <= 0.35f && math.abs(body.Position.y - o.Stand.y) < 1.6f || (body.Held > 0.6f && far < 2f))
            {
                if (path.Active) { path.Active = false; em.SetComponentData(v, path); }
                if (shoots) { DoDefend(v, task); return true; }
                Turn(ref body, look);
                body.Working = false;
                em.SetComponentData(v, body);
                SetStatus(v, Doing(o));
                Count(v, task);
                return true;
            }
            bool detour = _detour.TryGetValue(v, out double until) && _now < until && until < _now + 2 * DetourFor;
            if (detour || far > 14f || math.abs(body.Position.y - o.Stand.y) > SteerHeight)
            {
                // Longe ou em outro andar: pelo caminho, refeito se o lugar mudou.
                var cell = (int3)math.floor(o.Stand + new float3(0f, 0.01f, 0f));
                if (!path.Active || math.distance((float3)task.Target, (float3)cell) > 3f)
                {
                    if (!StartWalk(v, cell)) return false;
                    task.Target = cell;
                    em.SetComponentData(v, task);
                }
                Move(v);
                return true;
            }
            if (path.Active) { path.Active = false; em.SetComponentData(v, path); }
            Walk walk = PrepareWalk(v, path);
            body = walk.Body;
            float2 to = (o.Stand.xz - body.Position.xz) / math.max(far, 1e-4f);
            float3 was = body.Position;
            float step = math.min(far, walk.Budget / Ground(body.Position));
            if (KeepsOut(v, was, was + new float3(to.x, 0f, to.y) * math.max(step, 0.6f))) { Turn(ref body, look); em.SetComponentData(v, body); return true; }
            if (!CombatGround.Step(ref _w, ref body.Position, to, step, 1)) { _detour[v] = _now + DetourFor; return true; }
            body.Rise -= body.Position.y - was.y;
            if (shoots || o.Move == FightMove.Wait) Turn(ref body, look); else body.Heading = math.atan2(to.x, to.y);
            body.Gait = VillagerGait.Stepping;
            body.Walk += _dt * 9f;
            em.SetComponentData(v, body);
            SetStatus(v, Doing(o));
            return true;
        }

        static string Doing(in SoldierMind o) => o.Move switch
        {
            FightMove.Shoot => "atirando",
            FightMove.Wait => "esperando a linha de frente",
            FightMove.Behind => o.Role == FightRole.Support ? "cuidando dos feridos" : "ferido, atrás da linha",
            FightMove.Gather => "juntando-se ao grupo",
            FightMove.Flinch => "assustado com o golpe",
            _ => "defendendo a vila",
        };

        /// <summary>O grupo volta junto ao ponto de reunião.</summary>
        bool FallBackNow(Entity v)
        {
            EntityManager em = EntityManager;
            PathState path = em.GetComponentData<PathState>(v);
            VillagerTask task = em.GetComponentData<VillagerTask>(v);
            int3 rally = Defense.RallyPoint(em, HomeOf(v));
            if (path.Active && task.Entity == Entity.Null) return false; // já a caminho
            float3 at = em.GetComponentData<VillagerBody>(v).Position;
            if (math.distance(at, (float3)rally) < 6f) return false;
            if (!TakePost(v, at, rally, 2f)) return false;
            Begin(v, new VillagerTask { Kind = TaskKind.Defend, Timer = 2f }, "recuando com o grupo");
            return true;
        }

        /// <summary>O curandeiro do esquadrão vai com ele: larga o que faz e fica atrás.</summary>
        bool TrySupport(Entity v)
        {
            if (!_fightOrders.TryGetValue(v, out SoldierMind o) || o.Role != FightRole.Support || !o.HasStand) return false;
            if (TryHelpUp(v)) return true; // alguém caído vem primeiro
            Begin(v, new VillagerTask { Kind = TaskKind.Defend, Timer = 1.5f }, Doing(o));
            return true;
        }

        /// <summary>Quanto mais perto o inimigo sente alguém da linha de frente que sabe chamar a atenção (blocos).</summary>
        public float ThreatOf(Entity v) => _fightOrders.TryGetValue(v, out SoldierMind o) && o.Role == FightRole.Front && o.Move == FightMove.Engage ? TacticsRules.Threat : 0f;
    }
}
