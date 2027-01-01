using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// Villagers: needs, decisions and physical work. Every job is done in person: a villager walks
    /// (Nav) to the stockpile to take materials, walks to where the work is, works for a while and
    /// carries what it made to a stockpile. Decisions follow the notebook's priorities: needs first
    /// (food, sleep), then the villager's queue of craft jobs, then its profession's work, then
    /// general work it is allowed to do (building, hauling), and otherwise it idles near the banner.
    /// Targets are reserved so two villagers never chase the same thing; a target nobody can reach
    /// is skipped for a while.
    /// </summary>
    [UpdateInGroup(typeof(VoxelWorldSystemGroup))]
    [UpdateAfter(typeof(StockSystem))]
    [UpdateBefore(typeof(VoxelEditSystem))]
    public partial class VillagerSystem : SystemBase
    {
        public const float ThinkInterval = 0.4f;
        /// <summary>Path search work per frame (A* nodes). Past it, the remaining villagers think next
        /// frame instead, so a crowd deciding at once does not make the frame hitch.</summary>
        /// <summary>Path search nodes a frame may spend before new decisions wait for the next one
        /// (a decision may start one more full search on top: one long search a frame at most).</summary>
        public const int PathBudget = 3000;
        int _rotate;
        const float UnreachableSeconds = 20f;

        EntityQuery _urgentGoods, _urgentSites, _urgentObjects, _urgentAid;
        bool _recheck;
        public void RequestRecheck() { _recheck = true; _scheduleTimer = 0; }

        /// <summary>Quem luta ou foge agora: decide neste quadro, sem esperar a vez nem o limite de buscas (BASE-5, seção 6).</summary>
        readonly HashSet<Entity> _urgent = new HashSet<Entity>();
        readonly List<Entity> _alarmed = new List<Entity>();

        /// <summary>Alguém foi atacado: a guarda olha em volta neste mesmo quadro, e ele, se luta, larga o que faz e reage.</summary>
        public void Alarm(Entity v)
        {
            _nextWatch = 0;
            _alarmed.Add(v);
        }

        EntityQuery _villagers, _stockpiles, _groundItems, _sites, _fields, _objects, _orders;
        ConstructionSystem _construction;
        VoxelReader _w;
        Entity _colony;
        ColonyStock _stock;
        WorldTime _time;
        float _dt;
        float _dayFraction;
        double _now;
        /// <summary>Ofícios: o dia da última conferência das peças notáveis.</summary>
        int _piecesDay;
        int _mayorId;
        int _festivalMood;
        bool _festival, _cozyPath, _craftPath, _storm, _snowing, _raining, _anyKnockedOut, _raid, _anyCaptive;
        DefenseRules _defense;
        ColonySetup.Origin _origin;
        /// <summary>Retired villagers per trade (Profession index), counted each frame.</summary>
        readonly int[] _retiredBy = new int[Professions.Count];

        void CountRetired()
        {
            System.Array.Clear(_retiredBy, 0, _retiredBy.Length);
            _anyMaster = false;
            using NativeArray<Villager> all = _villagers.ToComponentDataArray<Villager>(Allocator.Temp);
            foreach (Villager v in all)
            {
                if (v.Retired && (int)v.Profession < _retiredBy.Length) _retiredBy[(int)v.Profession]++;
                _anyMaster |= (v.Marks & VillagerMark.Master) != 0;
            }
        }
        ColonyRules _rules;
        readonly Dictionary<int3, Entity> _reserved = new Dictionary<int3, Entity>();
        readonly Dictionary<Entity, Entity> _objectUse = new Dictionary<Entity, Entity>();
        readonly Dictionary<int3, double> _unreachable = new Dictionary<int3, double>();
        readonly Dictionary<Entity, float> _think = new Dictionary<Entity, float>();
        /// <summary>After failing at a need (food out of reach), wait before trying it again.</summary>
        readonly Dictionary<(Entity, TaskKind), double> _needCooldown = new Dictionary<(Entity, TaskKind), double>();
        readonly List<int3> _path = new List<int3>();
        const int MinParallelWalkers = 16;
        readonly List<Walk> _walks = new List<Walk>();
        /// <summary>Voxels villagers' bodies are in this update: nothing gets built on top of someone.</summary>
        readonly HashSet<int3> _occupied = new HashSet<int3>();
        /// <summary>Every villager's feet this frame.</summary>
        readonly List<int3> _feet = new List<int3>();
        readonly Dictionary<Entity, int> _failStreak = new Dictionary<Entity, int>();
        readonly List<int3> _goals = new List<int3>();
        readonly List<(int Index, List<int3> Spots)> _candidates = new List<(int, List<int3>)>();
        float _scheduleTimer;
        Unity.Mathematics.Random _random = new Unity.Mathematics.Random(12345);

        /// <summary>Segundos do relógio do jogo por segundo de ficha (CombatClock).</summary>
        float _clockRate = 1f;
        /// <summary>O passo do último que andou, em vezes o normal (testes).</summary>
        public float LastPace { get; private set; }

        protected override void OnDestroy()
        {
            DestroyFight();
            DestroyDodge();
            DestroyBattle();
        }

        protected override void OnCreate()
        {
            CreateFight();
            CreateDodge();
            CreateBattle();
            _villagers = GetEntityQuery(typeof(Villager), typeof(VillagerTask), typeof(VillagerBody));
            _stockpiles = GetEntityQuery(typeof(Stockpile), typeof(StockpileSlot));
            _urgentGoods = GetEntityQuery(typeof(GroundItem), typeof(HaulFirst));
            _urgentSites = GetEntityQuery(typeof(ConstructionSite), typeof(BuildTask), typeof(WorkFirst));
            _urgentObjects = GetEntityQuery(typeof(MechanicalPart), typeof(ObjectBuild), typeof(WorkFirst));
            _urgentAid = GetEntityQuery(typeof(KnockedOut), typeof(WorkFirst));
            _groundItems = GetEntityQuery(typeof(GroundItem));
            _sites = GetEntityQuery(typeof(ConstructionSite), typeof(BuildTask));
            _fields = GetEntityQuery(typeof(Field), typeof(FieldCell));
            _objects = GetEntityQuery(typeof(MechanicalPart));
            _orders = GetEntityQuery(typeof(ProductionOrder));
            RequireForUpdate(_villagers);
            RequireForUpdate<VoxelWorldState>();
        }

        /// <summary>Benchmarks: the costliest step of the last update (a task kind, -1 for deciding,
        /// -2 for the frame's setup, -4 for movement in batches) and its time in milliseconds.</summary>
        public static int SlowStep;
        public static double SlowStepMs;
        long _stepMark;
        int _stepKind;

        void Step(int nextKind)
        {
            long now = System.Diagnostics.Stopwatch.GetTimestamp();
            double ms = (now - _stepMark) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            if (ms > SlowStepMs) { SlowStepMs = ms; SlowStep = _stepKind; }
            _stepMark = now;
            _stepKind = nextKind;
        }

        readonly Dictionary<Entity, (int3 Feet, bool Rescue, bool Quiet)> _moveOrders = new();
        /// <summary>Ordens de quem viaja que não acharam caminho (a viagem pergunta e resolve; nada vai ao diário).</summary>
        readonly HashSet<Entity> _orderFailed = new();

        /// <summary>A última ordem calada deste aldeão não achou caminho? (A resposta vale uma vez.)</summary>
        public bool TookNoWay(Entity v) => _orderFailed.Remove(v);

        public static bool CanDirect(EntityManager em, Entity v) =>
            em.HasComponent<Villager>(v) && !em.GetComponentData<Villager>(v).IsTrader &&
            !em.HasComponent<KnockedOut>(v) && !em.HasComponent<Captive>(v) && !em.HasComponent<Travelling>(v);

        /// <param name="quiet">Ordem do próprio jogo (quem viaja): sem caminho, não vai ao diário (TookNoWay).</param>
        public bool OrderMove(Entity v, int3 feet, bool rescue = false, bool quiet = false, bool afraid = false)
        {
            if (!CanDirect(EntityManager, v)) return false;
            _moveOrders[v] = (feet, rescue, quiet);
            if (afraid) _afraid.Add(v); else _afraid.Remove(v);
            return true;
        }

        /// <summary>Quem anda por medo, e não por ordem do jogador.</summary>
        readonly HashSet<Entity> _afraid = new HashSet<Entity>();

        void ApplyMoveOrders()
        {
            foreach (var pair in _moveOrders)
            {
                Entity v = pair.Key;
                if (!CanDirect(EntityManager, v)) continue;
                if (Druids.Form(EntityManager, v) == DruidForm.Owl)
                {
                    // H4-5: a coruja voa até lá, sem caminho.
                    Druid owl = EntityManager.GetComponentData<Druid>(v);
                    owl.OwlGoal = VillagerBody.Centre(pair.Value.Feet);
                    owl.OwlGoing = true;
                    EntityManager.SetComponentData(v, owl);
                    continue;
                }
                var task = EntityManager.GetComponentData<VillagerTask>(v);
                string name = EntityManager.GetComponentData<Villager>(v).Name.ToString();
                if (task.Kind is TaskKind.TendStall or TaskKind.Craft or TaskKind.Sleep or TaskKind.Eat or TaskKind.HelpUp)
                {
                    if (pair.Value.Quiet) continue;
                    ColonyLog.Post(EntityManager, $"{name} está ocupado e não pode sair agora.", MessageKind.Work, null, v);
                    continue;
                }
                if (!Nav.IsStandable(ref _w, pair.Value.Feet) || !StartWalk(v, pair.Value.Feet))
                {
                    if (pair.Value.Quiet) { _orderFailed.Add(v); continue; }
                    ColonyLog.Post(EntityManager, $"{name} não encontrou caminho até lá.", MessageKind.Work, pair.Value.Feet, v);
                    continue;
                }
                if (task.Kind == TaskKind.Haul) Release(task.Entity, v);
                if (task.Kind == TaskKind.BuildObject) UnreserveObject(task.Entity, v);
                Finish(v);
                Begin(v, new VillagerTask { Kind = TaskKind.MoveOrder, Target = pair.Value.Feet, Index = _afraid.Contains(v) ? FleeMark : 0, Timer = pair.Value.Rescue ? 9f : 2f }, pair.Value.Rescue ? "socorrendo a carroça" : "indo ao ponto marcado");
            }
            _moveOrders.Clear();
            _afraid.Clear();
        }

        protected override void OnUpdate()
        {
            SlowStepMs = 0;
            _stepMark = System.Diagnostics.Stopwatch.GetTimestamp();
            _stepKind = -2;
            EntityManager em = EntityManager;
            _colony = Colony.Ensure(em);
            ColonyClock clock = em.GetComponentData<ColonyClock>(_colony);
            _dt = clock.DeltaTime(SystemAPI.Time.DeltaTime);
            _dayFraction = _dt * clock.EffectiveCalendarRate / WorldTime.DayLength;
            if (_dt <= 0f) return;
            _time = em.GetComponentData<WorldTime>(_colony);
            _now = _time.Seconds;
            _clockRate = math.max(0.01f, clock.EffectiveCalendarRate);
            _mayorId = Mayors.MayorId(EntityManager);
            CityFrame(); // H3-1
            GovernFrame(); // H3-3
            if (_time.Day != _piecesDay)
            {
                // Ofícios: na virada do dia, registro de peça sem unidade que o sustente sai.
                if (_piecesDay > 0) Pieces.Reconcile(em);
                _piecesDay = _time.Day;
            }
            FireFrame(); // EXTRA-10
            _surfaceReveals = 0;
            _storm = WeatherSystem.IsHeavy(EntityManager);
            _snowing = WeatherSystem.KindNow(EntityManager) is WeatherKind.Snow or WeatherKind.Blizzard;
            _raining = WeatherSystem.IsRaining(EntityManager);
            FrostFrame(); // H4-3
            LavaFrame(); // H4-6
            using (var koQuery = EntityManager.CreateEntityQuery(typeof(KnockedOut))) _anyKnockedOut = !koQuery.IsEmpty;
            using (var captiveQuery = EntityManager.CreateEntityQuery(typeof(Captive))) _anyCaptive = !captiveQuery.IsEmpty;
            using (var journeyQuery = EntityManager.CreateEntityQuery(typeof(OnJourney))) _anyJourney = !journeyQuery.IsEmpty;
            using (var assaultQuery = EntityManager.CreateEntityQuery(typeof(Assaulting))) _anyAssault = !assaultQuery.IsEmpty;
            _raid = Defense.RaidersAround(EntityManager);
            _defense = Defense.Rules(EntityManager);
            _bannerOut = Banners.Lost(EntityManager);
            ForestFrame(); // H4-5
            NavIslands.Update(EntityManager);
            CheerBySquare();
            FindLights();
            _festival = Spending.FestivalOn(EntityManager);
            _festivalMood = Spending.FestivalMood(EntityManager);
            _cozyPath = TownPaths.Has(EntityManager, TownPath.Cozy);
            _craftPath = TownPaths.Has(EntityManager, TownPath.Craft);
            _rules = WorkRules.Rules(EntityManager);
            _origin = ColonyOrigin.Of(EntityManager);
            CountRetired();
            DailyComment();
            _stock = em.GetComponentData<ColonyStock>(_colony);
            _places.Refresh(em);
            RefreshPostsAttacked(); // H2-4
            _stocks.Clear();
            _w = VoxelReader.Create(em);
            _construction = World.GetExistingSystemManaged<ConstructionSystem>();
            _construction?.BeginWork();

            GrowCrops();
            Saplings.Grow(em, _colony, _dt, _time.Season, em.GetBuffer<VoxelEditRequest>(SystemAPI.GetSingletonEntity<VoxelWorldState>()), ref _w);
            _scheduleTimer -= _dt;
            if (_scheduleTimer <= 0f)
            {
                _scheduleTimer = 1f;
                ScheduleOrders();
            }

            MilitiaTick(); // H2-6: antes da lista de moradores (a expedição pode perder alguém na estrada)
            using NativeArray<Entity> villagers = _villagers.ToEntityArray(Allocator.Temp);
            _occupied.Clear();
            _feet.Clear();
            _siteBoxes.Clear();
            _idsOf = -1;
            foreach (Entity v in villagers)
            {
                int3 f = em.GetComponentData<VillagerBody>(v).Feet;
                _feet.Add(f);
                for (int h = 0; h < CharacterScale.BodyCells; h++) _occupied.Add(f + new int3(0, h, 0));
            }
            Nav.Expansions = 0;
            if (_moveOrders.Count > 0) ApplyMoveOrders();
            if (_packOrders.Count > 0) ApplyPackOrders(); // lacunas M-003 a M-005
            FindContagious(villagers);
            CheckWatch(villagers);
            SquadDay(villagers);
            FightFrame(villagers);
            DodgeFrame(villagers);
            MagicFrame(); // EXTRA-13
            KeepNoAccessReasons();
            if (_recheck)
            {
                _recheck = false;
                foreach (var v in villagers) Reconsider(v);
            }
            _walks.Clear();
            _haulRequests.Clear();
            _haulGoals.Clear();
            _allowHaulBatch = villagers.Length >= 4 && !_raid;
            bool batchWalks = villagers.Length >= MinParallelWalkers && !_raid;
            // Start at a different villager each frame, so the budget is shared fairly.
            _rotate = villagers.Length > 0 ? (_rotate + 1) % villagers.Length : 0;
            for (int n = 0; n < villagers.Length; n++)
            {
                Entity v = villagers[(n + _rotate) % villagers.Length];
                if (!em.Exists(v)) continue;
                int kind = (int)em.GetComponentData<VillagerTask>(v).Kind;
                Step(kind == (int)TaskKind.None ? -1 : kind);
                if (_anyCaptive && em.HasComponent<Captive>(v))
                {
                    FlushWalks();
                    DropTask(v);
                    // Carried off by the orcs: not here until ransomed or rescued.
                    SetStatus(v, "em cativeiro no acampamento dos orcs");
                    continue;
                }
                if (_anyJourney && em.HasComponent<OnJourney>(v) && Journey(v)) continue; // on the road (BASE-2)
                bool knockedOut = _anyKnockedOut && em.HasComponent<KnockedOut>(v);
                PathState path = default;
                bool canBatch = batchWalks && !Marked && kind != (int)TaskKind.Defend && !knockedOut && kind != (int)TaskKind.Hunt
                    && (path = em.GetComponentData<PathState>(v)).Active;
                // Other actions may inspect movers' positions or change what blocks their paths.
                if (batchWalks && !canBatch) FlushWalks();
                UpdateNeeds(v);
                if (!em.Exists(v)) continue; // died of a fever
                if (knockedOut)
                {
                    // Fallen in a fight: lying there wounded until someone treats them.
                    DropTask(v);
                    em.SetComponentData(v, new PathState());
                    SetStatus(v, "no chão, precisa de tratamento");
                    continue;
                }
                // H4-5: sem a ferramenta, no rito, em voo de coruja: nada mais neste quadro.
                if (_anyForestCare && ForestBody(v)) { FlushWalks(); continue; }
                if (SwampBody(v)) { FlushWalks(); continue; } // H4-4: puxado pelo sapo-boi
                Unbury(v);
                Explore(v);
                if (canBatch)
                {
                    _walks.Add(PrepareWalk(v, path));
                    continue;
                }
                path = em.GetComponentData<PathState>(v);
                if (path.Active && kind == (int)TaskKind.Hunt)
                {
                    if (HuntWalkOver(v))
                    {
                        path.Active = false;
                        em.SetComponentData(v, path);
                    }
                }
                if (kind == (int)TaskKind.Defend)
                {
                    if (!StillAfter(v) || Obeys(v) || FightStep(v)) continue;
                    path = em.GetComponentData<PathState>(v);
                }
                if (path.Active && kind == (int)TaskKind.Defend && !Chase(v)) path.Active = false; // close enough: stand and fight
                if (path.Active && kind == (int)TaskKind.Dodge && em.GetComponentData<VillagerBody>(v).Held > 0.7f)
                {
                    // A saída fechou (gente ou inimigo na frente): desiste dela e volta a lutar dali.
                    path.Active = false;
                    em.SetComponentData(v, path);
                    Finish(v);
                    _think[v] = 0;
                    _urgent.Add(v);
                    continue;
                }
                if (path.Active)
                {
                    if (kind == (int)TaskKind.Defend && _seats.Count + _bodyOf.Count > 0 && !ItsTurn(v, path)) continue;
                    if (kind != (int)TaskKind.Dodge && Marked && NextStep(v, path, out float3 next) && KeepsOut(v, em.GetComponentData<VillagerBody>(v).Position, next)) continue; // espera a área cair
                    Move(v);
                    continue;
                }
                VillagerTask task = em.GetComponentData<VillagerTask>(v);
                if (task.Kind == TaskKind.None)
                {
                    bool urgent = _urgent.Remove(v);
                    if (Nav.Expansions > PathBudget && !urgent) continue; // out of path budget: decide next frame (quem luta não espera)
                    float wait = _think.TryGetValue(v, out float t) ? t - _dt : 0f;
                    _think[v] = wait;
                    if (wait > 0f) continue;
                    _think[v] = ThinkInterval;
                    Decide(v);
                    continue;
                }
                Execute(v);
            }
            FlushWalks();
            FlushHaulRoutes();
            Step(-3);
        }

        // ------------------------------------------------------------------ needs

        int _commentDay = -1;

        /// <summary>Once a day someone says something in the diary: about their best thought when
        /// they are well, a mild complaint about their worst when something bothers them.</summary>
        void DailyComment()
        {
            int day = _time.Day;
            if (_commentDay < 0) { _commentDay = day; return; }
            if (day == _commentDay) return;
            _commentDay = day;
            EntityManager em = EntityManager;
            using NativeArray<Entity> all = _villagers.ToEntityArray(Allocator.Temp);
            var people = new List<Entity>();
            foreach (Entity v in all) if (!em.GetComponentData<Villager>(v).IsTrader && em.HasBuffer<Thought>(v)) people.Add(v);
            if (people.Count == 0) return;
            Entity who = people[day % people.Count];
            DynamicBuffer<Thought> thoughts = em.GetBuffer<Thought>(who);
            Thought best = default, worst = default;
            foreach (Thought t in thoughts)
            {
                if (t.Value > best.Value) best = t;
                if (t.Value < worst.Value) worst = t;
            }
            bool complaint = worst.Value < 0 && em.GetComponentData<VillagerNeeds>(who).Mood < 0.5f;
            ThoughtKind kind = complaint ? worst.Kind : best.Kind;
            if (kind == ThoughtKind.None || Thoughts.Comment(kind).Length == 0) return;
            ColonyLog.Post(em, $"{em.GetComponentData<Villager>(who).Name}: \"{Thoughts.Comment(kind)}\"", MessageKind.Villager, null, who);
        }

        void UpdateNeeds(Entity v)
        {
            EntityManager em = EntityManager;
            VillagerNeeds needs = em.GetComponentData<VillagerNeeds>(v);
            VillagerBody body = em.GetComponentData<VillagerBody>(v);
            Villager villager = em.GetComponentData<Villager>(v);
            if (body.Gait != VillagerGait.Path || body.Rise != 0f)
            {
                body.Gait = VillagerGait.Path;
                body.Rise = body.Rise > 0f ? math.max(0f, body.Rise - 5f * _dt) : math.min(0f, body.Rise + 5f * _dt);
                em.SetComponentData(v, body);
            }
            float day = _dayFraction;
            float hunger = villager.Trait == Trait.Hearty ? 0.75f : 1f;
            hunger *= VillagerTraits.FoodFactor(villager);
            float tiring = villager.Trait == Trait.Sleepyhead ? 1.25f : 1f;
            // Diligence: needs less sleep, so rest refills energy faster.
            float resting = (villager.Trait == Trait.Sleepyhead ? 1.3f : 1f) * villager.Stats.RestFactor * (_cozyPath ? 1.2f : 1f);
            needs.Food = math.max(0f, needs.Food - VillagerRules.FoodPerDay * hunger * day);
            // H4-2: as poções passam com o tempo; o vigor tira o sono (a energia não cai).
            Alchemy.Tick(em, v, _now, ref _w);
            if (Alchemy.Wakeful(em, v)) tiring = 0f;
            if (body.Sleeping && Alchemy.Active(em, v, Potion.MoonTea)) resting *= ForestRules.MoonTeaRest; // H4-5: o chá da lua
            if (body.Sleeping) resting *= Pets.SleepFactor(em, v); // EXTRA-3: o mascote deitado ao lado da cama
            needs.Energy = body.Sleeping
                ? math.min(1f, needs.Energy + VillagerRules.SleepPerDay * resting * day)
                : math.max(0f, needs.Energy - VillagerRules.EnergyPerDay * tiring * day);
            bool suffering = needs.Food <= 0f || needs.Energy <= 0f;
            // Willpower: health mends faster.
            float mend = VillagerRules.MendPerDay * VillagerTraits.MendFactor(villager) * villager.Stats.MendFactor * (body.Sleeping ? 2f : 1f);
            // Health never drops below a sliver: in this village nobody dies of a bad week.
            bool infirmary = body.Sleeping && _sleepingIn.TryGetValue(v, out Entity bedUsed) && Colds.IsInfirmary(em, bedUsed);
            if (infirmary) mend *= Colds.InfirmaryMend;
            // A fever only mends with treatment: untreated, it takes its toll each day.
            if (Colds.HasFever(em, v)) mend = 0f;
            // H4-6: no quente do vulcão sem traje (e com os pés na lava), a vida não se refaz.
            if (em.HasComponent<HeatFelt>(v) && em.GetComponentData<HeatFelt>(v).Hot && !Heat.Suited(em, v)) mend = 0f;
            // H4-5: o bálsamo de seiva devolve a vida inteira em uma hora.
            if (Alchemy.Active(em, v, Potion.SapBalm)) mend = math.max(mend, 24f / ForestRules.BalmHours);
            // H4-4: o tônico de sangue, 2% da vida por minuto de jogo.
            if (Alchemy.Active(em, v, Potion.BloodTonic)) mend = math.max(mend, AlchemyRules.BloodTonicPerMinute * 24f * 60f);
            needs.Health = suffering
                ? math.max(0.05f, needs.Health - VillagerRules.HurtPerDay * day)
                : math.min(1f, needs.Health + mend * day);
            em.SetComponentData(v, needs);
            if (Catch(v, body, day, infirmary)) return; // the fever took them
            UpdateWarmth(v); // H4-3: o Calor, uma vez por hora de jogo
            UpdateHeat(v); // H4-6: lava nos pés, calor do vulcão sem traje
            UpdateDragonShove(v); // H4-6 Fúria: empurrado pelas asas, larga o que fazia
            UpdateMiasma(v); // H4-4: o Miasma, uma vez por hora; o veneno de aranha
            needs = em.GetComponentData<VillagerNeeds>(v);
            if (!em.HasBuffer<Thought>(v)) return;

            // Mood is what the thoughts add up to: each one a reason the sheet can show.
            DynamicBuffer<Thought> thoughts = em.GetBuffer<Thought>(v);
            Thoughts.Expire(thoughts, _now);
            Thoughts.Set(thoughts, ThoughtKind.Starving, needs.Food <= 0f);
            Thoughts.Set(thoughts, ThoughtKind.Hungry, needs.Food > 0f && needs.Food < 0.3f);
            Thoughts.Set(thoughts, ThoughtKind.WellFed, needs.Food >= 0.6f);
            Thoughts.Set(thoughts, ThoughtKind.Exhausted, needs.Energy <= 0f);
            Thoughts.Set(thoughts, ThoughtKind.Tired, needs.Energy > 0f && needs.Energy < 0.25f);
            Thoughts.Set(thoughts, ThoughtKind.Rested, needs.Energy >= 0.6f);
            Thoughts.Set(thoughts, ThoughtKind.Weak, needs.Health < VillagerRules.WeakBelow);
            bool trade = villager.Profession != Profession.Worker;
            Thoughts.Set(thoughts, ThoughtKind.HasATrade, trade);
            Thoughts.Set(thoughts, ThoughtKind.GoodAtTheirTrade, trade && villager.Stats.BestProfession() == villager.Profession);
            Thoughts.Set(thoughts, ThoughtKind.Cheerful, villager.Trait == Trait.Cheerful);
            Thoughts.Set(thoughts, ThoughtKind.HasAMayor, HasMayor(v)); // H3-1: o prefeito da cidade conta para quem mora nela
            Thoughts.Set(thoughts, ThoughtKind.FounderAtHome, FounderAtHome(v, villager));
            Thoughts.SetValue(thoughts, ThoughtKind.Festival, _festival ? _festivalMood : 0);
            Thoughts.Set(thoughts, ThoughtKind.CozyVillage, _cozyPath);
            // H4-3: "Com frio" e "Gelando" vêm do Calor (o "frio ao relento" saiu).
            WarmthBand band = em.HasComponent<Warmth>(v) ? Frost.Band(em.GetComponentData<Warmth>(v).Value) : WarmthBand.Fine;
            Thoughts.Set(thoughts, ThoughtKind.ColdOutside, band == WarmthBand.Chilly);
            Thoughts.Set(thoughts, ThoughtKind.Freezing, band >= WarmthBand.Freezing);
            Thoughts.Set(thoughts, ThoughtKind.Nauseous, Swamps.Nauseous(Swamps.MiasmaOf(em, v))); // H4-4
            // Cada doença com o seu pensamento: a de agora fica, as outras saem.
            ThoughtKind ill = em.HasComponent<Illness>(v) ? Colds.ThoughtOf(em.GetComponentData<Illness>(v).Kind) : ThoughtKind.None;
            Thoughts.Set(thoughts, ThoughtKind.HasACold, ill == ThoughtKind.HasACold);
            Thoughts.Set(thoughts, ThoughtKind.HasAFever, ill == ThoughtKind.HasAFever);
            Thoughts.Set(thoughts, ThoughtKind.HasRot, ill == ThoughtKind.HasRot);
            Thoughts.Set(thoughts, ThoughtKind.HasAFamily, em.HasComponent<Family>(v));
            Thoughts.Set(thoughts, ThoughtKind.WearsAWeddingRing, Rings.Wears(em, v)); // EXTRA-10
            Thoughts.Set(thoughts, ThoughtKind.LostTheBanner, _bannerOut); // H1-4
            // EXTRA-3: "Brincou com o mascote" vem só da brincadeira (DoLeisure), não de estar perto.
            needs.Mood = Thoughts.Mood(thoughts, Marks.BadThoughtWeight(villager)); // a mourner feels the bad less
            em.SetComponentData(v, needs);
            if (em.HasComponent<MoodHistory>(v))
            {
                MoodHistory history = em.GetComponentData<MoodHistory>(v);
                history.Sample(needs.Mood, _now);
                em.SetComponentData(v, history);
            }
        }

        readonly Dictionary<Entity, int3> _lastSeen = new Dictionary<Entity, int3>();

        /// <summary>A villager underground reveals the cave around them as they move.</summary>
        void Explore(Entity v)
        {
            int3 feet = EntityManager.GetComponentData<VillagerBody>(v).Feet;
            if (_lastSeen.TryGetValue(v, out int3 last) && last.Equals(feet)) return;
            _lastSeen[v] = feet;
            int3 eyes = feet + new int3(0, 1, 0);
            if (Exploration.IsUnderground(ref _w, eyes + new int3(0, 1, 0)))
            {
                if (Exploration.Reveal(EntityManager, ref _w, eyes) > 0)
                    CaveDiscovery.Discover(EntityManager, _colony, eyes);
                return;
            }
            // On the surface they see the cliffs around them too (the ore in them shows once seen):
            // only on entering a new region, and only a few villagers a frame.
            int3 region = Exploration.RegionOf(feet);
            if (_lastSurfaceRegion.TryGetValue(v, out int3 seenFrom) && seenFrom.Equals(region)) return;
            if (_surfaceReveals >= SurfaceRevealsPerFrame) { _lastSeen.Remove(v); return; } // try again next frame
            _surfaceReveals++;
            _lastSurfaceRegion[v] = region;
            Exploration.Reveal(EntityManager, ref _w, eyes);
            RegionalDiscovery.VisitHighland(EntityManager, _colony, v, feet);
        }

        readonly Dictionary<Entity, int3> _lastSurfaceRegion = new Dictionary<Entity, int3>();
        int _surfaceReveals;
        const int SurfaceRevealsPerFrame = 2;

        float WorkSpeed(Entity v)
        {
            float mood = EntityManager.GetComponentData<VillagerNeeds>(v).Mood;
            Villager villager = EntityManager.GetComponentData<Villager>(v);
            float trait = villager.Trait == Trait.Diligent ? 1.15f : 1f;
            VillagerTask task = EntityManager.GetComponentData<VillagerTask>(v);
            if (villager.Trait == Trait.GreenThumb && task.Kind is TaskKind.Till or TaskKind.Plant or TaskKind.Harvest) trait = 2f;
            // The origin's knack: valley folk farm faster, mountain folk dig faster.
            if (_origin == ColonySetup.Origin.Valley && task.Kind is TaskKind.Till or TaskKind.Plant or TaskKind.Harvest) trait *= 1.2f;
            if (_origin == ColonySetup.Origin.Mountain && task.Kind == TaskKind.Mine) trait *= 1.2f;
            if (_craftPath && task.Kind == TaskKind.Craft) trait *= 1.2f;
            VillagerNeeds needs = EntityManager.GetComponentData<VillagerNeeds>(v);
            float weak = needs.Health < VillagerRules.WeakBelow ? 0.6f : 1f;
            float dish = EntityManager.HasComponent<MealBuff>(v) ? MealBuff.Factor(EntityManager.GetComponentData<MealBuff>(v), BuffKind.Work, _now) : 1f;
            float elders = (int)villager.Profession < _retiredBy.Length ? Retirement.Bonus(_retiredBy[(int)villager.Profession]) : 1f;
            float iron = 1f;
            if (task.Kind is TaskKind.Mine or TaskKind.Chop && EntityManager.HasComponent<ToolGrade>(v))
            {
                ToolGrade tools = EntityManager.GetComponentData<ToolGrade>(v);
                iron = tools.Speed(task.Kind == TaskKind.Mine); // H4-6: e a de aço negro
            }
            float dark = InTheDark(v, villager) ? Lighting.DarkFactor : 1f;
            // H4-1: na caverna a noite não conta; conta o claro (vela, lamparina, cristal) ou o escuro.
            DeepLight caves = DeepLight.For(EntityManager);
            if (caves.InCave(EntityManager, ref _w, EntityManager.GetComponentData<VillagerBody>(v).Feet))
                dark = caves.InTheDark(EntityManager, ref _w, v) && !Alchemy.SeesInDark(EntityManager, v) ? CaveRules.DarkWork : 1f;
            float potion = Alchemy.WorkFactor(EntityManager, v, _now) // H4-2: vigor e ressaca
                * Frost.WorkFactor(EntityManager, v) // H4-3: com frio, 10% mais lento; gelando, 30%
                * Heat.WorkFactor(EntityManager, v) // H4-6: no quente sem traje, 20% mais lento
                * Swamps.WorkFactor(EntityManager, v); // H4-4: enjoado (Miasma 50 a 99), 20% mais lento
            float cold = EntityManager.HasComponent<Illness>(v) && EntityManager.GetComponentData<Illness>(v).Kind == IllnessKind.Cold ? Colds.WorkFactor : 1f;
            float decree = Governance.WorkFactor(EntityManager, v, _now); // H3-3: o cansaço depois do Recrutamento
            decree *= Pieces.ToolFactor(EntityManager, v, task.Kind) // Ofícios: a ferramenta de qualidade
                * TradeLevels.WorkFactor(villager.Profession, villager.Experience); // Ofícios (22/12): Especialista e Mestre de quem não fabrica
            return (0.8f + 0.4f * mood) * trait * VillagerTraits.WorkFactor(villager, task.Kind) * villager.Stats.ForTask(task.Kind) * weak * dish * elders * iron * dark * cold * potion * decree;
        }

        // ------------------------------------------------------------------ colds

        /// <summary>Who sleeps in which bed tonight (for the infirmary's bonus).</summary>
        readonly Dictionary<Entity, Entity> _sleepingIn = new Dictionary<Entity, Entity>();

        /// <summary>Who can pass an illness on this frame: the sick under a roof, not lying in an
        /// infirmary bed (where, set apart, they pass it to nobody). Visitors neither catch nor pass.</summary>
        readonly List<(float3 At, IllnessKind Kind)> _contagious = new List<(float3, IllnessKind)>();
        /// <summary>Everyone has a fever: the one least ill (most health) gets up to treat and eat.</summary>
        Entity _feverHelper;
        bool _anyFever;
        /// <summary>The day the least ill got up last (everyone with a fever): once a day, one thing.</summary>
        readonly Dictionary<Entity, int> _helperUpDay = new Dictionary<Entity, int>();

        void FindContagious(NativeArray<Entity> villagers)
        {
            EntityManager em = EntityManager;
            _contagious.Clear();
            _feverHelper = Entity.Null;
            _anyFever = false;
            int adults = 0, fevered = 0;
            float best = -1f;
            foreach (Entity v in villagers)
            {
                if (!em.Exists(v) || IsVisitor(v)) continue;
                bool child = em.HasComponent<Child>(v);
                if (!child) adults++;
                if (!em.HasComponent<Illness>(v)) continue;
                Illness ill = em.GetComponentData<Illness>(v);
                if (ill.Kind is IllnessKind.Fever or IllnessKind.Rot) _anyFever = true;
                if ((ill.Kind is IllnessKind.Fever or IllnessKind.Rot) && !child)
                {
                    fevered++;
                    float health = em.GetComponentData<VillagerNeeds>(v).Health;
                    if (health > best) { best = health; _feverHelper = v; }
                }
                if (ill.Kind == IllnessKind.Rot) continue; // H4-4: a podridão não passa a ninguém
                VillagerBody body = em.GetComponentData<VillagerBody>(v);
                if (body.Sleeping && _sleepingIn.TryGetValue(v, out Entity bed) && em.Exists(bed) && Colds.IsInfirmary(em, bed)) continue;
                if (!Nav.IsSheltered(ref _w, body.Feet)) continue;
                _contagious.Add((body.Position, ill.Kind));
            }
            if (fevered == 0 || fevered < adults) _feverHelper = Entity.Null;
        }

        bool IsVisitor(Entity v) => EntityManager.GetComponentData<Villager>(v).IsTrader || EntityManager.HasComponent<Traveller>(v);

        /// <summary>
        /// Out in the rain with nothing overhead, a small chance an hour of a cold; under a roof near
        /// someone ill, a chance an hour of catching what they have. A cold passes with the days
        /// (faster in an infirmary bed), and may turn into a fever if it had neither tea nor a bed.
        /// A fever loses health each day it goes untreated. True when it killed them.
        /// </summary>
        bool Catch(Entity v, in VillagerBody body, float day, bool infirmary)
        {
            EntityManager em = EntityManager;
            if (IsVisitor(v)) return false;
            if (em.HasComponent<Illness>(v))
            {
                Illness ill = em.GetComponentData<Illness>(v);
                string name = em.GetComponentData<Villager>(v).Name.ToString();
                if (ill.Kind == IllnessKind.Fever || ill.Kind == IllnessKind.Rot)
                {
                    if (_time.Day == ill.CountedDay) return false;
                    // A new day: the one before cost them, unless someone treated them in it.
                    bool treated = ill.TreatedDay == ill.CountedDay;
                    ill.CountedDay = _time.Day;
                    em.SetComponentData(v, ill);
                    if (treated) return false;
                    VillagerNeeds needs = em.GetComponentData<VillagerNeeds>(v);
                    bool rot = ill.Kind == IllnessKind.Rot; // H4-4: a podridão perde 8% por dia
                    needs.Health -= rot ? Hearth.Voxels.SwampRules.RotLossPerDay : IllnessRules.UntreatedLossPerDay;
                    em.SetComponentData(v, needs);
                    if (needs.Health > 1e-4f) return false;
                    Defense.Die(em, v, rot ? "de podridão, sem tratamento" : "de febre, sem tratamento");
                    return true;
                }
                if (body.Sleeping && em.GetComponentData<VillagerTask>(v).Kind == TaskKind.Sleep && em.GetComponentData<VillagerTask>(v).Entity != Entity.Null)
                    ill.SleptInBed = true;
                if (infirmary) ill.Until -= _dt * (Colds.InfirmaryCure - 1f);
                if (_now < ill.Until) { em.SetComponentData(v, ill); return false; }
                bool cured = Marks.Has(em.GetComponentData<Villager>(v), VillagerMark.Cured); // H3-4: never a fever again
                if (!ill.SleptInBed && !ill.HadTea && !cured && _random.NextFloat() < IllnessRules.FeverChance)
                {
                    em.SetComponentData(v, Colds.Fever(_time.Day));
                    FeverStarted(v, name);
                }
                else Colds.Recover(em, v, _now);
                return false;
            }
            if (Colds.IsImmune(em, v, _now)) return false;
            bool sheltered = Nav.IsSheltered(ref _w, body.Feet);
            if (sheltered)
            {
                // Under a roof near someone ill: what they have (a fever passes as a fever).
                bool immuneToFever = Marks.Has(em.GetComponentData<Villager>(v), VillagerMark.Cured);
                foreach ((float3 at, IllnessKind kind) in _contagious)
                {
                    if (math.distance(at, body.Position) > IllnessRules.SpreadReach) continue;
                    if (kind == IllnessKind.Fever && immuneToFever) continue;
                    float perHour = kind == IllnessKind.Fever ? IllnessRules.FeverSpreadPerHour : IllnessRules.ColdSpreadPerHour;
                    if (_random.NextFloat() >= 1f - math.pow(1f - math.saturate(perHour), day * 24f)) continue;
                    string who = em.GetComponentData<Villager>(v).Name.ToString();
                    if (kind == IllnessKind.Fever)
                    {
                        em.AddComponentData(v, Colds.Fever(_time.Day));
                        FeverStarted(v, who);
                    }
                    else
                    {
                        em.AddComponentData(v, Colds.ColdFor(em.GetComponentData<Villager>(v), _now));
                        ColonyLog.Post(em, $"{who} pegou o resfriado de alguém da casa.", MessageKind.Villager, null, v);
                    }
                    return false;
                }
                return false;
            }
            // H4-3: gelando, a chance é três vezes maior (e conta mesmo sem chuva: leitura assumida).
            bool freezing = em.HasComponent<Warmth>(v) && Frost.Band(em.GetComponentData<Warmth>(v).Value) >= WarmthBand.Freezing;
            if ((!_raining && !freezing) || body.Sleeping) return false;
            float coldPerHour = Colds.ChancePerHour * (freezing ? FrostRules.FreezingColdChance : 1f);
            float chance = 1f - math.pow(1f - math.saturate(coldPerHour), day * 24f);
            if (_random.NextFloat() >= chance) return false;
            em.AddComponentData(v, Colds.ColdFor(em.GetComponentData<Villager>(v), _now));
            ColonyLog.Post(em, $"{em.GetComponentData<Villager>(v).Name} pegou um resfriado {(freezing && !_raining ? "no frio" : "na chuva")} (melhora em ~2 dias; chá de ervas cura).", MessageKind.Villager, null, v);
            return false;
        }

        /// <summary>A fever: the first while nobody else has one raises the alarm.</summary>
        void FeverStarted(Entity v, string name)
        {
            EntityManager em = EntityManager;
            bool others = false;
            using (NativeArray<Entity> all = _villagers.ToEntityArray(Allocator.Temp))
                foreach (Entity o in all)
                    if (o != v && Colds.HasFever(em, o)) others = true;
            string text = $"{name} está com febre: de cama até o curandeiro tratar ({IllnessRules.TreatmentsToCure} vezes; {IllnessRules.TreatmentsToCureInInfirmary} na enfermaria).";
            if (others) ColonyLog.Post(em, text, MessageKind.Danger, null, v);
            else Alerts.Warn(em, text, null, v);
        }

        // ------------------------------------------------------------------ light at night

        /// <summary>Tests: how fast this villager works now (as of the last update).</summary>
        public float WorkSpeedNow(Entity v) => WorkSpeed(v);

        readonly List<float3> _lights = new List<float3>();

        /// <summary>At night, where the lights are (lamps, lamp posts, the hearths), once a frame.</summary>
        void FindLights()
        {
            _lights.Clear();
            if (!_time.IsNight) return;
            using NativeArray<Entity> parts = _objects.ToEntityArray(Allocator.Temp);
            foreach (Entity e in parts)
            {
                MechanicalPart p = EntityManager.GetComponentData<MechanicalPart>(e);
                if (Lighting.Gives(p.Kind) && MechanicsSystem.IsBuilt(EntityManager, e)) _lights.Add(p.Anchor);
            }
            // The campfire by the banner burns all night.
            // (InTheDark looks at it apart: it reaches as far as its level, FireRules.)
        }

        /// <summary>Working at night with no light near and no lantern.</summary>
        bool InTheDark(Entity v, in Villager villager)
        {
            if (!_time.IsNight || villager.Lantern) return false;
            float3 at = EntityManager.GetComponentData<VillagerBody>(v).Position;
            float fireReach = FireRules.LightReach(_fire.Level);
            if (_hasFire && math.distancesq(_fireAt, at) <= fireReach * fireReach) return false;
            foreach (float3 l in _lights)
                if (math.distancesq(l, at) <= Lighting.Reach * Lighting.Reach) return false;
            return true;
        }

        // ------------------------------------------------------------------ movement

        bool StartWalk(Entity v, List<int3> goals)
        {
            if (!PrepareRoute(v, goals, out int3 feet, out ulong key)) return false;
            bool found = Nav.FindPath(ref _w, feet, goals, _path);
            return ApplyRoute(v, goals, feet, key, found);
        }

        void ForgetWaysWhenSomethingIsFinished()
        {
            if (_finishedSeen == Hearth.Voxels.Construction.ConstructionSystem.Finished) return;
            _finishedSeen = Hearth.Voxels.Construction.ConstructionSystem.Finished;
            _noWay.Clear();
            _noScaffold.Clear();
            _lookoutBlocked.Clear(); // a ladder up a tower may have just been built
        }

        bool PrepareRoute(Entity v, List<int3> goals, out int3 feet, out ulong key)
        {
            key = 0;
            EntityManager em = EntityManager;
            VillagerBody body = em.GetComponentData<VillagerBody>(v);
            feet = body.Feet;
            // On a chair or bed it was using, a villager just walks off; boxed in by an object placed
            // around it, it steps out like from a wall.
            bool boxedIn = Nav.InObject(ref _w, feet) && !Nav.HasWayOut(ref _w, feet);
            if (!Nav.IsStandable(ref _w, feet) || boxedIn)
            {
                // Pushed into a wall by an edit, or standing on something removed: step out.
                if (Nav.TryRescue(ref _w, feet, out int3 free))
                {
                    body.Position = VillagerBody.Centre(free);
                    em.SetComponentData(v, body);
                    feet = free;
                }
            }
            // Somewhere that could not be reached a moment ago is not searched for again at once:
            // each failure waits twice as long (20 s, 40 s, ... up to MaxWayBack), a success forgets it.
            // Something new got built (a ladder, stairs, a wall gone): every way is worth a new look.
            ForgetWaysWhenSomethingIsFinished();
            // Somewhere that could not be reached a moment ago is not searched for again until the
            // ground around it has changed (a scaffold, a ladder, a wall taken down: after a short
            // pause) or, if nothing changes there, until its wait runs out.
            // Remembered per goals and per starting place (its subchunk): from somewhere else the
            // way may well exist, and the ground watched for changes is round both ends.
            // The islands first: a goal on no island the villager stands on needs no search at all.
            if (NavIslands.Ask(em, feet, goals) == Reach.No) return false;
            key = GoalsKey(goals, feet);
            if (_noWay.TryGetValue(key, out NoWay no) && _now < no.Until
                && (_now < no.Failed + RetryAfterAChange || EditsNear(goals, feet) == no.Edits))
                return false;
            return true;
        }

        void RememberNoWay(List<int3> goals, int3 feet, ulong key, double longest)
        {
            int strikes = _noWay.TryGetValue(key, out NoWay no) && _now - no.Until < MaxWayBack ? no.Strikes + 1 : 1;
            _noWay[key] = new NoWay
            {
                Until = _now + math.min(UnreachableSeconds * (1 << math.min(strikes - 1, 5)), longest),
                Failed = _now,
                Strikes = strikes,
                Edits = EditsNear(goals, feet),
            };
            if (_noWay.Count > 4096) ForgetOldNoWays();
        }

        bool ApplyRoute(Entity v, List<int3> goals, int3 feet, ulong key, bool found)
        {
            EntityManager em = EntityManager;
            if (!found)
            {
                RememberNoWay(goals, feet, key, MaxWayBack);
                return false;
            }
            _noWay.Remove(key);
            DynamicBuffer<PathStep> steps = em.GetBuffer<PathStep>(v);
            steps.Clear();
            foreach (int3 cell in _path) steps.Add(new PathStep { Cell = cell });
            em.SetComponentData(v, new PathState { Next = 0, Active = steps.Length > 0 });
            return true;
        }

        // Only the two travel stages of an already reserved haul can wait until the end
        // of the update. Other tasks may need a synchronous answer to choose a fallback.
        bool _allowHaulBatch;
        readonly List<(Entity v, VillagerTask task, int3 start, ulong key, int offset, int count)> _haulRequests = new();
        readonly List<int3> _haulGoals = new();

        void RequestHaulRoute(Entity v, VillagerTask task)
        {
            if (_goals.Count == 0 || !PrepareRoute(v, _goals, out int3 start, out ulong key))
            {
                FinishHaulRoute(v, task, false);
                return;
            }
            _haulRequests.Add((v, task, start, key, _haulGoals.Count, _goals.Count));
            _haulGoals.AddRange(_goals);
            if (_haulRequests.Count >= 16) FlushHaulRoutes();
        }

        void FinishHaulRoute(Entity v, VillagerTask task, bool found)
        {
            if (found) Next(v, ref task, (byte)(task.Step + 1));
            else if (task.Step == 0)
            {
                Release(task.Entity, v);
                Fail(v, task.Target, "sem caminho até o item");
            }
            else
            {
                MarkUnreachable(task.Extra);
                SetStatus(v, "sem caminho até o estoque", IdleReason.NoPath);
                Finish(v);
            }
        }

        void FlushHaulRoutes()
        {
            int n = _haulRequests.Count;
            if (n == 0) return;
            bool batch = n >= 4;
            using var inputs = new NativeArray<NavBatchRequest>(batch ? n : 0, Allocator.TempJob);
            using var targets = new NativeArray<int3>(batch ? _haulGoals.Count : 0, Allocator.TempJob);
            using var paths = new NativeArray<int3>(batch ? n * NavBatch.DefaultMaxPathLength : 0, Allocator.TempJob);
            using var results = new NativeArray<NavBatchResult>(batch ? n : 0, Allocator.TempJob);
            if (batch)
            {
                var goals = targets;
                var requests = inputs;
                for (int i = 0; i < goals.Length; i++) goals[i] = _haulGoals[i];
                for (int i = 0; i < n; i++)
                {
                    var req = _haulRequests[i];
                    requests[i] = new NavBatchRequest { Start = req.start, GoalOffset = req.offset, GoalCount = req.count };
                }
                var view = _w.ForJobs(GetBufferLookup<VoxelCell>(true));
                long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                NavBatch.Schedule(view, inputs, targets, paths, results, dependency: Dependency).Complete();
                Nav.SearchTicks += System.Diagnostics.Stopwatch.GetTimestamp() - t0;
            }
            for (int i = 0; i < n; i++)
            {
                var req = _haulRequests[i];
                Entity v = req.v;
                if (!EntityManager.HasComponent<VillagerTask>(v)) continue;
                VillagerTask live = EntityManager.GetComponentData<VillagerTask>(v);
                if (live.Kind != TaskKind.Haul || live.Step != req.task.Step || live.Entity != req.task.Entity ||
                    !EntityManager.GetComponentData<VillagerBody>(v).Feet.Equals(req.start)) continue;
                if (live.Step == 0 && (!EntityManager.HasComponent<GroundItem>(live.Entity) ||
                    EntityManager.GetComponentData<GroundItem>(live.Entity).ReservedBy != v))
                {
                    Finish(v);
                    continue;
                }
                _goals.Clear();
                for (int j = 0; j < req.count; j++) _goals.Add(_haulGoals[req.offset + j]);
                bool found;
                if (!batch || results[i].Capped != 0)
                    found = Nav.FindPath(ref _w, req.start, _goals, _path);
                else
                {
                    NavBatchResult result = results[i];
                    Nav.Expansions += result.UsedExpansions;
                    Nav.Searches++;
                    found = result.Found != 0;
                    if (!found) { Nav.Failures++; Nav.FailedExpansions += result.UsedExpansions; }
                    _path.Clear();
                    for (int j = 0; j < result.PathLength; j++) _path.Add(paths[result.PathOffset + j]);
                }
                FinishHaulRoute(v, req.task, ApplyRoute(v, _goals, req.start, req.key, found));
            }
            _haulRequests.Clear();
            _haulGoals.Clear();
        }

        /// <summary>Places that could not be reached (by the set of goals asked for): when to try
        /// again, and how many times running it failed.</summary>
        struct NoWay
        {
            public double Until, Failed;
            public int Strikes;
            /// <summary>The edit count of the ground around the goals when it failed.</summary>
            public int Edits;
        }

        readonly Dictionary<ulong, NoWay> _noWay = new Dictionary<ulong, NoWay>();
        const double MaxWayBack = 600.0;
        /// <summary>After the ground near the goals changed, a new try waits at least this long.</summary>
        const double RetryAfterAChange = 3.0;

        /// <summary>How many edits the subchunks holding the first goals (and those just above and
        /// below) have had: it moves when something is built or dug near them.</summary>
        EntityQuery _voxelWorld, _voxelConfig;

        int EditsNear(List<int3> goals, int3 start)
        {
            EntityManager em = EntityManager;
            if (_voxelWorld == default)
            {
                _voxelWorld = em.CreateEntityQuery(typeof(VoxelWorldState));
                _voxelConfig = em.CreateEntityQuery(typeof(VoxelWorldConfig));
            }
            if (_voxelWorld.IsEmpty || _voxelConfig.IsEmpty) return 0;
            NativeHashMap<int3, Entity> loaded = _voxelWorld.GetSingleton<VoxelWorldState>().LoadedSubchunks;
            int3 size = _voxelConfig.GetSingleton<VoxelWorldConfig>().SubchunkSize;
            int sum = 0;
            int3 last = new int3(int.MinValue);
            for (int g = -1; g < goals.Count && g < 4; g++)
            {
                int3 sub = VoxelMath.WorldToSubchunk(g < 0 ? start : goals[g], size);
                if (sub.Equals(last)) continue;
                last = sub;
                for (int dy = -1; dy <= 1; dy++)
                    if (loaded.TryGetValue(sub + new int3(0, dy, 0), out Entity e) && em.HasComponent<SubchunkVersion>(e))
                        sum = sum * 31 + (int)em.GetComponentData<SubchunkVersion>(e).EditVersion;
            }
            return sum;
        }
        int _finishedSeen;

        static ulong GoalsKey(List<int3> goals, int3 start)
        {
            int3 from = start >> 4; // the starting subchunk
            ulong h = 1469598103934665603UL ^ (ulong)goals.Count;
            h = (h ^ (uint)from.x) * 1099511628211UL;
            h = (h ^ (uint)from.y) * 1099511628211UL;
            h = (h ^ (uint)from.z) * 1099511628211UL;
            foreach (int3 g in goals)
            {
                h = (h ^ (uint)g.x) * 1099511628211UL;
                h = (h ^ (uint)g.y) * 1099511628211UL;
                h = (h ^ (uint)g.z) * 1099511628211UL;
            }
            return h;
        }

        void ForgetOldNoWays()
        {
            var old = new List<ulong>();
            foreach (var pair in _noWay) if (_now > pair.Value.Until + MaxWayBack) old.Add(pair.Key);
            foreach (ulong k in old) _noWay.Remove(k);
        }

        bool StartWalk(Entity v, int3 goal)
        {
            _goals.Clear();
            _goals.Add(goal);
            return StartWalk(v, _goals);
        }

        struct Walk
        {
            public Entity Villager;
            public PathState State;
            public VillagerBody Body;
            public float Budget;
            public bool Blocked;
            public int3 Destination;
        }

        [BurstCompile]
        struct AdvanceWalksJob : IJobParallelFor
        {
            public NativeArray<Walk> Walks;
            [ReadOnly] public BufferLookup<PathStep> Paths;
            [ReadOnly] public VoxelReader.JobView World;

            public void Execute(int index)
            {
                Walk walk = Walks[index];
                VoxelReader reader = World.Open();
                AdvanceWalk(ref walk, ref reader, Paths[walk.Villager]);
                Walks[index] = walk;
            }
        }

        Walk PrepareWalk(Entity v, PathState state)
        {
            EntityManager em = EntityManager;
            VillagerBody body = em.GetComponentData<VillagerBody>(v);
            body.Sleeping = false;
            body.Working = false;
            Villager walker = em.GetComponentData<Villager>(v);
            // Speed (77 + 3 x body + bonus): about 90 walks at the normal pace.
            float pace = (walker.Trait == Trait.Nimble ? 1.2f : 1f) * VillagerTraits.WalkFactor(walker) * walker.Stats.WalkFactor
                         * (em.GetComponentData<VillagerNeeds>(v).Health < VillagerRules.WeakBelow ? 0.75f : 1f)
                         * (em.HasComponent<MealBuff>(v) ? MealBuff.Factor(em.GetComponentData<MealBuff>(v), BuffKind.Walk, _now) : 1f)
                         * (em.HasComponent<Illness>(v) ? Colds.WalkFactor : 1f)
                         * Alchemy.WalkFactor(em, v) // H4-2: a pele de pedra pesa
                         * BlizzardPace(v) // H4-3: a nevasca no frio de base
                         * Druids.WalkFactor(em, v) // H4-5: lobo e cervo correm, o urso é lento
                         * (em.HasComponent<LeadingAnimals>(v) ? em.GetComponentData<LeadingAnimals>(v).Pace : 1f); // EXTRA-7: com gado na corda
            VillagerTask doing = em.GetComponentData<VillagerTask>(v);
            if (doing.Kind == TaskKind.Dodge) pace *= Hearth.Fighting.DodgeRules.Rush(doing.Index);
            LastPace = pace;
            return new Walk
            {
                Villager = v, State = state, Body = body, Budget = VillagerRules.WalkSpeed * _dt * pace
            };
        }

        static void AdvanceWalk(ref Walk walk, ref VoxelReader reader, DynamicBuffer<PathStep> steps)
        {
            ref PathState state = ref walk.State;
            ref VillagerBody body = ref walk.Body;
            float budget = walk.Budget;
            while (budget > 0f && state.Next < steps.Length)
            {
                int3 cell = steps[state.Next].Cell;
                // Replanning can alter the buffer and search cache, so it happens on the main thread.
                // Um bloco posto no caminho depois da busca (a parede de uma obra) também: ninguém entra na pedra.
                if (NavCore.WalledUp(ref reader, cell) || state.Next < steps.Length - 1 && NavCore.InObject(ref reader, cell))
                {
                    walk.Blocked = true;
                    walk.Destination = steps[steps.Length - 1].Cell;
                    return;
                }
                float3 target = VillagerBody.Centre(cell);
                float3 delta = target - body.Position;
                float dist = math.length(delta);
                // Quicker on a road, slower in sand: the floor under the step being taken.
                ushort ground = reader.Block(cell - new int3(0, 1, 0));
                float floor = NavCore.FloorFactor(ground) * NavCore.CellFactor(ref reader, cell, ground); // H4-4: água da poça, teia
                if (dist * floor <= budget)
                {
                    body.Position = target;
                    budget -= dist * floor;
                    state.Next++;
                }
                else
                {
                    body.Position += delta / dist * (budget / floor);
                    budget = 0f;
                }
                if (math.lengthsq(delta.xz) > 1e-6f)
                    body.Heading = math.atan2(delta.x, delta.z);
            }
            if (state.Next >= steps.Length)
                state.Active = false;
        }

        void ApplyWalk(Walk walk)
        {
            EntityManager em = EntityManager;
            Entity v = walk.Villager;
            if (walk.Blocked)
            {
                em.SetComponentData(v, walk.Body);
                if (StartWalk(v, walk.Destination)) return;
                walk.Body = em.GetComponentData<VillagerBody>(v); // StartWalk may have moved the villager.
                walk.State.Active = false;
            }
            walk.Body.Walk += _dt * 9f;
            em.SetComponentData(v, walk.Body);
            em.SetComponentData(v, walk.State);
        }

        void AdvanceAndApplyWalk(Walk walk)
        {
            AdvanceWalk(ref walk, ref _w, EntityManager.GetBuffer<PathStep>(walk.Villager, true));
            ApplyWalk(walk);
        }

        bool NextStep(Entity v, in PathState path, out float3 at)
        {
            DynamicBuffer<PathStep> steps = EntityManager.GetBuffer<PathStep>(v, true);
            at = path.Next < steps.Length ? VillagerBody.Centre(steps[path.Next].Cell) : default;
            return path.Next < steps.Length;
        }

        void Move(Entity v) => AdvanceAndApplyWalk(PrepareWalk(v, EntityManager.GetComponentData<PathState>(v)));

        void FlushWalks()
        {
            int count = _walks.Count;
            if (count == 0) return;
            int resumeStep = _stepKind;
            Step(-4);
            VoxelReader.JobView view = count >= MinParallelWalkers
                ? _w.ForJobs(GetBufferLookup<VoxelCell>(true), GetBufferLookup<WaterCell>(true))
                : default;
            // A simulation without the mechanics system has no object containers to pass to a job.
            if (view.Objects.IsCreated && view.Passable.IsCreated)
            {
                using var walks = new NativeArray<Walk>(count, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
                var inputs = walks;
                for (int i = 0; i < count; i++) inputs[i] = _walks[i];
                new AdvanceWalksJob
                {
                    Walks = walks,
                    Paths = GetBufferLookup<PathStep>(true),
                    World = view,
                }.Schedule(count, 8, Dependency).Complete();
                for (int i = 0; i < count; i++) ApplyWalk(walks[i]);
            }
            else
            {
                foreach (Walk walk in _walks) AdvanceAndApplyWalk(walk);
            }
            _walks.Clear();
            Step(resumeStep);
        }

        void Face(Entity v, int3 target)
        {
            VillagerBody body = EntityManager.GetComponentData<VillagerBody>(v);
            float3 d = (float3)target + 0.5f - body.Position;
            if (math.lengthsq(d.xz) > 1e-4f) body.Heading = math.atan2(d.x, d.z);
            body.Working = true;
            EntityManager.SetComponentData(v, body);
        }

        // ------------------------------------------------------------------ bookkeeping

        bool Reserve(int3 voxel, Entity v)
        {
            if (_reserved.TryGetValue(voxel, out Entity owner) && owner != v && EntityManager.Exists(owner)) return false;
            _reserved[voxel] = v;
            return true;
        }

        float _squareTimer;
        readonly List<float3> _monuments = new List<float3>();

        /// <summary>Every couple of seconds: whoever is near the square's statue or fountain has a
        /// good thought about it.</summary>
        void CheerBySquare()
        {
            _squareTimer -= _dt;
            if (_squareTimer > 0f) return;
            _squareTimer = 2f;
            EntityManager em = EntityManager;
            _monuments.Clear();
            using (var q = em.CreateEntityQuery(typeof(MechanicalPart)))
            using (var parts = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in parts)
                {
                    MechanicalPart p = em.GetComponentData<MechanicalPart>(e);
                    if (!PartCatalog.IsMonument(p.Kind) || !MechanicsSystem.IsBuilt(em, e)) continue;
                    float half = p.Kind == PartKind.Fountain ? 3.5f : 1f;
                    _monuments.Add((float3)p.Anchor + new float3(half, 0f, half));
                }
            if (_monuments.Count == 0) return;
            using NativeArray<Entity> people = _villagers.ToEntityArray(Allocator.Temp);
            foreach (Entity v in people)
            {
                if (!em.HasBuffer<Thought>(v) || em.HasComponent<Captive>(v)) continue;
                float3 at = em.GetComponentData<VillagerBody>(v).Position;
                foreach (float3 m in _monuments)
                    if (math.distance(at.xz, m.xz) <= 7f && math.abs(at.y - m.y) < 4f)
                    {
                        Thoughts.Add(em, v, ThoughtKind.LovelySquare, _now);
                        break;
                    }
            }
        }

        /// <summary>A block went down where someone stood (or the ground gave way under them): they
        /// step out at once to the nearest place to stand, instead of waiting until they next walk.
        /// Only someone standing still: a walk goes in straight lines, so halfway up a step or down
        /// a scaffold the feet are inside a block for a moment, and that is no reason to move them.</summary>
        void Unbury(Entity v)
        {
            EntityManager em = EntityManager;
            if (em.GetComponentData<PathState>(v).Active) return;
            VillagerBody body = em.GetComponentData<VillagerBody>(v);
            int3 feet = body.Feet;
            // Behind a stall's counter without selling (the selling broken off, a save loaded):
            // out by a way in.
            if (_w.HasObject(feet) && em.GetComponentData<VillagerTask>(v).Kind != TaskKind.TendStall && Stalls.Inside(em, feet, out Entity stall))
            {
                StepOutOfStall(v, stall);
                return;
            }
            if (!_w.IsSolid(feet) && !_w.IsSolid(feet + new int3(0, 1, 0))) return;
            if (!Nav.TryRescue(ref _w, feet, out int3 free)) return;
            body.Position = VillagerBody.Centre(free);
            em.SetComponentData(v, body);
            em.SetComponentData(v, new PathState());
        }

        /// <summary>Whatever they were doing stops (away, carried off, lying wounded): what they
        /// had claimed is let go.</summary>
        void DropTask(Entity v)
        {
            if (EntityManager.GetComponentData<VillagerTask>(v).Kind == TaskKind.None) return;
            ReleaseAll(v);
            EntityManager.SetComponentData(v, new VillagerTask());
        }

        bool IsReserved(int3 voxel, Entity v) =>
            _reserved.TryGetValue(voxel, out Entity owner) && owner != v && EntityManager.Exists(owner);

        void ReleaseAll(Entity v)
        {
            if (EntityManager.GetComponentData<VillagerTask>(v).Kind == TaskKind.Haul)
                ExtraLoad.Unload(EntityManager, v, EntityManager.GetComponentData<VillagerBody>(v).Feet);
            var mine = new List<int3>();
            foreach (var pair in _reserved) if (pair.Value == v) mine.Add(pair.Key);
            foreach (int3 k in mine) _reserved.Remove(k);
            var objects = new List<Entity>();
            foreach (var pair in _objectUse) if (pair.Value == v) objects.Add(pair.Key);
            foreach (Entity o in objects) _objectUse.Remove(o);
        }

        bool Unreachable(int3 voxel) => _unreachable.TryGetValue(voxel, out double until) && until > _now;

        /// <summary>Tests and debugging: log why tasks fail.</summary>
        public static bool LogFailures;

        void MarkUnreachable(int3 voxel)
        {
            _unreachable[voxel] = _now + UnreachableSeconds;
            if (LogFailures) UnityEngine.Debug.Log($"[Villagers] unreachable {voxel}");
        }

        /// <summary>What the villager is doing now; a reason when it is a standstill (doing
        /// something else clears it). Hunger without food is kept apart (SetNoFood).</summary>
        void SetStatus(Entity v, string text, IdleReason reason = IdleReason.None)
        {
            VillagerStatus status = EntityManager.GetComponentData<VillagerStatus>(v);
            status.Text = default;
            status.Text.CopyFromTruncated(text);
            status.Idle = reason;
            EntityManager.SetComponentData(v, status);
        }

        void SetNoFood(Entity v, bool noFood)
        {
            VillagerStatus status = EntityManager.GetComponentData<VillagerStatus>(v);
            if (status.NoFood == noFood) return;
            status.NoFood = noFood;
            EntityManager.SetComponentData(v, status);
        }

        /// <summary>Done with the current task; a task done (not failed, not idling) ends a run of failures.</summary>
        void Finish(Entity v, bool failed = false)
        {
            if (!failed && EntityManager.GetComponentData<VillagerTask>(v).Kind != TaskKind.Wander) _failStreak[v] = 0;
            ReleaseAll(v);
            VillagerBody body = EntityManager.GetComponentData<VillagerBody>(v);
            body.Working = false;
            EntityManager.SetComponentData(v, body);
            EntityManager.SetComponentData(v, new VillagerTask());
        }

        void Fail(Entity v, int3 target, string why)
        {
            VillagerTask task = EntityManager.GetComponentData<VillagerTask>(v);
            if (task.Kind == TaskKind.Craft) CraftFailed(v, task);
            if (LogFailures)
                UnityEngine.Debug.Log($"[Villagers] {EntityManager.GetComponentData<Villager>(v).Name} failed {task.Kind} step {task.Step} at {target}: {why} (feet {EntityManager.GetComponentData<VillagerBody>(v).Feet})");
            // Lost: many failures in a row and no way back to the banner. Walk them home.
            _failStreak.TryGetValue(v, out int streak);
            _failStreak[v] = ++streak;
            if (streak >= 10)
            {
                _failStreak[v] = 0;
                Rescue(v);
            }
            if (task.Kind == TaskKind.Eat || task.Kind == TaskKind.Sleep || task.Kind == TaskKind.TakeProfession)
                _needCooldown[(v, task.Kind)] = _now + 25.0;
            MarkUnreachable(target);
            SetStatus(v, why);
            Finish(v, failed: true); // (the streak must survive, or Rescue never comes)
        }

        void Rescue(Entity v)
        {
            EntityManager em = EntityManager;
            if (em.HasComponent<OnJourney>(v)) return; // on a journey (BASE-2): the group leads them, not home
            if (!HomeSpot(v, out int3 banner)) return; // their own settlement's (BASE-3)
            if (StartWalk(v, banner)) { SetStatus(v, "perdido, voltando para a vila", IdleReason.Lost); return; }
            if (!Nav.TryStandNear(ref _w, banner.xz + new int2(1, 1), banner.y, 4, out int3 spot)) return;
            VillagerBody body = em.GetComponentData<VillagerBody>(v);
            body.Position = VillagerBody.Centre(spot);
            em.SetComponentData(v, body);
            em.SetComponentData(v, new PathState());
            ColonyLog.Post(em, $"{em.GetComponentData<Villager>(v).Name} se perdeu e voltou para a vila.", MessageKind.Villager, spot, v);
        }

        Carrying Carried(Entity v) => EntityManager.GetComponentData<Carrying>(v);

        void SetCarried(Entity v, Item item, int count) =>
            SetCarried(v, item, count, ItemCatalog.Value(item));

        /// <summary>De onde veio (Carrying.From) fica enquanto for o mesmo item nas mãos.</summary>
        void SetCarried(Entity v, Item item, int count, float unitCost)
        {
            Carrying was = Carried(v);
            EntityManager.SetComponentData(v, new Carrying
            {
                Item = item, Count = math.max(0, count), UnitCost = math.max(0f, unitCost),
                From = was.Count > 0 && was.Item == item ? was.From : FlowCause.None,
            });
        }

        void CarriedFrom(Entity v, FlowCause from)
        {
            Carrying c = Carried(v);
            c.From = from;
            EntityManager.SetComponentData(v, c);
        }

        void GainExperience(Entity v, int amount = 1)
        {
            Villager villager = EntityManager.GetComponentData<Villager>(v);
            int before = Professions.Level(villager.Experience);
            amount *= Spending.ExperienceFor(EntityManager, villager.Profession); // a visiting master doubles it
            // Curiosity: a chance of a little extra experience (fixed per villager and moment, no dice state).
            uint roll = math.hash(new int2(villager.Id, villager.Experience)) % 100u;
            if (roll < (uint)(villager.Stats.BonusExperienceChance * 100f)) amount++;
            // A master of the trade working near: a quarter more, as a chance of one more point (H3-4).
            if (_anyMaster && MasterNear(v, villager) && math.hash(new int2(villager.Experience, villager.Id ^ 0x3A57)) % 100u < (uint)(MarkRules.MasterExperience * 100f)) amount++;
            villager.Experience += amount;
            EntityManager.SetComponentData(v, villager);
            LevelReached(EntityManager, v, before);
        }

        /// <summary>Chegou a um nível novo? A marca de Mestre, o balão e o diário (com as magias que o nível libera).</summary>
        public static void LevelReached(EntityManager em, Entity v, int before)
        {
            Villager villager = em.GetComponentData<Villager>(v);
            int level = Professions.Level(villager.Experience);
            if (level <= before) return;
            Marks.CheckMaster(em, v);
            if (villager.Profession == Profession.Worker) return;
            Balloons.Cue(em, v, BalloonCueKind.LevelUp, level);
            string spells = Spells.Casts(em, v) ? Spells.Learned(villager.Profession, before, level, Spells.Book(em, v).SawNest) : null;
            ColonyLog.Post(em, $"{villager.Name} agora é {Professions.Name(villager.Profession).ToLowerInvariant()} {Professions.LevelName(villager.Experience)}"
                + (spells != null ? $" e aprendeu {spells}." : "."), MessageKind.Villager, null, v);
        }

        bool _anyMaster;

        /// <summary>Is someone with the Master mark, of this villager's trade, at work within reach?</summary>
        bool MasterNear(Entity v, in Villager learner)
        {
            EntityManager em = EntityManager;
            if (learner.Profession == Profession.Worker) return false;
            float3 at = em.GetComponentData<VillagerBody>(v).Position;
            using NativeArray<Entity> all = _villagers.ToEntityArray(Allocator.Temp);
            foreach (Entity o in all)
            {
                if (o == v) continue;
                Villager other = em.GetComponentData<Villager>(o);
                if (other.Profession != learner.Profession || !Marks.Has(other, VillagerMark.Master)) continue;
                TaskKind doing = em.GetComponentData<VillagerTask>(o).Kind;
                if (doing is TaskKind.None or TaskKind.Wander or TaskKind.Sleep or TaskKind.Eat or TaskKind.Leisure) continue;
                if (math.distance(at, em.GetComponentData<VillagerBody>(o).Position) <= MarkRules.MasterReach) return true;
            }
            return false;
        }

        // ------------------------------------------------------------------ stockpiles

        /// <summary>Nearest stockpile slot holding an item; its voxel is where to stand.</summary>
        bool FindSlotWith(Entity v, Item item, out Entity pile, out int slot)
        {
            pile = Entity.Null;
            slot = -1;
            float3 at = EntityManager.GetComponentData<VillagerBody>(v).Position;
            float best = float.MaxValue;
            using NativeArray<Entity> piles = _stockpiles.ToEntityArray(Allocator.Temp);
            foreach (Entity p in piles)
            {
                DynamicBuffer<StockpileSlot> slots = EntityManager.GetBuffer<StockpileSlot>(p, true);
                int s = StockpileOps.SlotWith(slots, item);
                if (s < 0) continue;
                Stockpile sp = EntityManager.GetComponentData<Stockpile>(p);
                float d = math.distancesq(at, sp.SlotCell(s));
                if (d >= best || Unreachable(sp.SlotCell(s)) || !Ours(v, sp.Min)) continue;
                best = d;
                pile = p;
                slot = s;
            }
            return pile != Entity.Null;
        }

        /// <summary>Where to put an item: a pile that takes it, the highest priority first, then
        /// the nearest. With abovePriority, only piles ranked higher than that (restocking).</summary>
        bool FindSlotFor(Entity v, Item item, out Entity pile, out int slot, int abovePriority = 0, Entity except = default)
        {
            pile = Entity.Null;
            slot = -1;
            float3 at = EntityManager.GetComponentData<VillagerBody>(v).Position;
            float best = float.MaxValue;
            int bestRank = int.MinValue;
            using NativeArray<Entity> piles = _stockpiles.ToEntityArray(Allocator.Temp);
            foreach (Entity p in piles)
            {
                if (p == except) continue;
                Stockpile sp = EntityManager.GetComponentData<Stockpile>(p);
                if (!sp.Accepts(item) || sp.Rank <= abovePriority || sp.Rank < bestRank || !Ours(v, sp.Min)) continue;
                DynamicBuffer<StockpileSlot> slots = EntityManager.GetBuffer<StockpileSlot>(p, true);
                int s = StockpileOps.SlotFor(slots, item, sp.PerSlot);
                if (s < 0) continue;
                float d = math.distancesq(at, sp.SlotCell(s));
                if (Unreachable(sp.SlotCell(s))) continue;
                if (sp.Rank == bestRank && d >= best) continue;
                best = d;
                bestRank = sp.Rank;
                pile = p;
                slot = s;
            }
            return pile != Entity.Null;
        }

        bool HasStockpiles => !_stockpiles.IsEmpty;

        // ------------------------------------------------------------------ settlements (BASE-3)

        /// <summary>The settlements this frame: whose area each thing is in.</summary>
        readonly SettlementMap _places = new SettlementMap();
        /// <summary>Outposts' stocks this frame, with the inputs promised to orders taken off (the
        /// village's is <see cref="_stock"/>).</summary>
        readonly Dictionary<Entity, ColonyStock> _stocks = new Dictionary<Entity, ColonyStock>();

        /// <summary>The settlement a villager works for (the village while there is only one).</summary>
        Entity HomeOf(Entity v) => _places.Single ? _colony : Settlements.HomeOf(EntityManager, v);

        /// <summary>Is something at this spot the villager's to use (in their settlement's area)?</summary>
        bool Ours(Entity v, float3 at) => _places.Single || _places.Of(at) == HomeOf(v);

        /// <summary>Do two villagers live in the same settlement?</summary>
        bool Neighbours(Entity a, Entity b) => _places.Single || HomeOf(a) == HomeOf(b);

        ColonyStock StockOf(Entity settlement)
        {
            if (settlement == _colony || settlement == Entity.Null) return _stock;
            if (!_stocks.TryGetValue(settlement, out ColonyStock stock))
            {
                stock = Settlements.Stock(EntityManager, settlement);
                _stocks[settlement] = stock;
            }
            return stock;
        }

        /// <summary>Promise part of a settlement's stock to an order (this frame's count only).</summary>
        void ReserveStock(Entity settlement, Item item, int count)
        {
            if (settlement == _colony || settlement == Entity.Null) { _stock.Add(item, -count); return; }
            ColonyStock stock = StockOf(settlement);
            stock.Add(item, -count);
            _stocks[settlement] = stock;
        }

        /// <summary>Where a villager's settlement gathers: the banner for the village, the
        /// outpost's centre for an outpost. False with no banner yet.</summary>
        bool HomeSpot(Entity v, out int3 spot)
        {
            EntityManager em = EntityManager;
            Entity home = HomeOf(v);
            if (home != _colony && home != Entity.Null) { spot = em.GetComponentData<Settlement>(home).Centre; return true; }
            spot = default;
            if (!em.HasComponent<ColonyBanner>(_colony)) return false;
            spot = em.GetComponentData<ColonyBanner>(_colony).Cell;
            return true;
        }

        /// <summary>
        /// Fetch phase shared by jobs that need material: steps 0 and 1. Returns true once the
        /// villager carries what it needs; false while fetching (or after failing the task).
        /// </summary>
        bool Fetch(Entity v, ref VillagerTask task, Item item, int count)
        {
            Carrying carried = Carried(v);
            if (carried.Count > 0 && carried.Item == item && carried.Count >= count)
                return true;
            EntityManager em = EntityManager;
            if (task.Step == 0)
            {
                if (carried.Count > 0 && carried.Item != item)
                {
                    StockpileOps.Drop(em, carried.Item, carried.Count, em.GetComponentData<VillagerBody>(v).Feet, carried.From);
                    SetCarried(v, item, 0);
                }
                if (!FindSlotWith(v, item, out Entity pile, out int slot))
                {
                    Fail(v, task.Target, "sem " + ItemCatalog.Name(item).ToLowerInvariant() + " no estoque");
                    return false;
                }
                int3 cell = em.GetComponentData<Stockpile>(pile).SlotCell(slot);
                if (!WalkToPile(v, pile, cell))
                {
                    MarkUnreachable(cell);
                    Fail(v, task.Target, "sem caminho até o estoque");
                    return false;
                }
                task.Step = 1;
                task.Extra = cell;
                SetStatus(v, "buscando " + ItemCatalog.Name(item).ToLowerInvariant());
                em.SetComponentData(v, task);
                return false;
            }
            // Step 1: at the stockpile.
            Entity here = PileAt(task.Extra);
            int have = carried.Item == item ? carried.Count : 0;
            // Builders take an armful, so the next voxels need no trip.
            int want = (task.Kind == TaskKind.Build ? math.max(count, CarryLimitFor(v, item)) : count) - have;
            int got = here == Entity.Null ? 0 : StockpileOps.Withdraw(em.GetBuffer<StockpileSlot>(here), item, want);
            if (got > 0)
            {
                ContainerUse.Touch(em.GetComponentData<Stockpile>(here).Container); // a chest's lid opens
                StockFlows.Take(em, _places.Of(em.GetComponentData<Stockpile>(here).Min), item, StockFlows.ForTask(task.Kind), got);
            }
            if (have + got <= 0)
            {
                task.Step = 0; // someone took it; look again
                em.SetComponentData(v, task);
                return false;
            }
            SetCarried(v, item, have + got);
            if (got > 0) CarriedFrom(v, FlowCause.Moved); // o que sobrar volta como "saiu e voltou"
            if (have + got < count)
            {
                task.Step = 0; // part of it here; find more elsewhere
                em.SetComponentData(v, task);
                return false;
            }
            return true;
        }

        /// <summary>Most of an item this villager takes in one trip: with a wheelbarrow, heavy goods
        /// 6 instead of 4 and furniture 2 instead of 1.</summary>
        int CarryLimitFor(Entity v, Item item)
        {
            int limit = ItemCatalog.CarryLimit(item);
            if (!EntityManager.HasComponent<HaulGear>(v) || !EntityManager.GetComponentData<HaulGear>(v).Cart) return limit;
            if (limit == 5) return 8;
            if (limit == 4) return 6;
            if (ItemCatalog.IsFurniture(item)) return 2;
            return limit;
        }

        /// <summary>Walk to a stockpile slot: onto the cell of an open zone, beside a chest or crate.</summary>
        bool WalkToPile(Entity v, Entity pile, int3 cell)
        {
            Entity container = EntityManager.Exists(pile) ? EntityManager.GetComponentData<Stockpile>(pile).Container : Entity.Null;
            return container != Entity.Null && EntityManager.Exists(container) ? WalkToStation(v, container, cell) : StartWalk(v, cell);
        }

        Entity PileAt(int3 cell)
        {
            using NativeArray<Entity> piles = _stockpiles.ToEntityArray(Allocator.Temp);
            return PileAt(cell, piles);
        }

        Entity PileAt(int3 cell, NativeArray<Entity> piles)
        {
            foreach (Entity p in piles)
            {
                Stockpile sp = EntityManager.GetComponentData<Stockpile>(p);
                if (sp.Contains(cell) && !EntityManager.GetBuffer<StockpileSlot>(p, true)[sp.SlotAt(cell)].Outside) return p;
            }
            return Entity.Null;
        }

        /// <summary>Is there enough of an item for a job, counting what the villager carries?</summary>
        bool Available(Entity v, Item item, int count)
        {
            Carrying c = Carried(v);
            int carried = c.Item == item ? c.Count : 0;
            return carried >= count || (!HasStockpiles ? false : StockOf(HomeOf(v)).Get(item) + carried >= count);
        }
    }
}
