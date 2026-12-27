using System.Collections.Generic;
using Hearth.Sheets;
using Hearth.Village;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Profiling;

namespace Hearth.Fighting
{
    /// <summary>Um acerto que acabou de acontecer, para o desenho e o som (não vai no save).</summary>
    public struct CombatImpact
    {
        public ushort Strike;
        public float3 At;
        public float2 Dir;
        public double Time;
    }

    /// <summary>
    /// A luta das fichas, na ordem da BASE-5 (3.12): índice, estados e áreas, os golpes da vila, os das
    /// criaturas, o dano somado em ordem de id, as fases e a escolha do próximo golpe. O índice é feito
    /// no começo do próprio quadro, então ninguém decide com a posição do quadro passado. Tudo em Burst;
    /// na thread principal fica o raro: criar, cair, morrer, avisar. Sem lutador de ficha no mundo, não faz nada.
    /// </summary>
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(VillagerSystem))]
    [UpdateBefore(typeof(VoxelEditSystem))]
    public partial class CombatSystem : SystemBase
    {
        /// <summary>Um aldeão entra na luta a até tanto de um lutador de ficha.</summary>
        const float PersonsNear = 24f;
        const double CardSeconds = 0.5;

        EntityQuery _fighters, _bodies, _zones, _shots, _persons;
        NativeList<CombatContact> _contacts;
        NativeParallelMultiHashMap<int2, int> _grid;
        NativeParallelHashMap<int, int> _index;
        NativeParallelMultiHashMap<int3, int> _zoneCells;
        NativeList<GroundZone> _zoneList;
        NativeList<Projectile> _shotList;
        NativeList<Entity> _shotEntities;
        NativeQueue<CombatHit> _hits;
        NativeList<CombatHit> _hitList;
        NativeQueue<CombatNote> _notes;
        NativeList<CombatNote> _noteList;
        NativeHashSet<int3> _taken;
        NativeHashMap<Entity, CombatVillagers.Card> _cards;
        DangerField _danger;
        SheetSet _set;
        Entity _colony, _world;
        // Para um mundo sem terreno ou sem peças: os jobs exigem as coleções criadas, mesmo vazias.
        NativeHashMap<int3, Entity> _noMap;
        NativeHashSet<int3> _noSet;

        readonly List<Entity> _dead = new List<Entity>();
        readonly List<CombatImpact> _impacts = new List<CombatImpact>();
        static readonly ProfilerMarker s_main = new ProfilerMarker("Combate: volta à thread principal");

        /// <summary>Os acertos dos últimos 2 s, para quem desenha.</summary>
        public IReadOnlyList<CombatImpact> Impacts => _impacts;
        /// <summary>O tempo do último quadro na thread principal, com a espera pelos jobs, e só o trabalho dela (ms).</summary>
        public double LastMs { get; private set; }
        public double LastMainMs { get; private set; }

        protected override void OnCreate()
        {
            _fighters = GetEntityQuery(ComponentType.ReadWrite<Fighter>(), ComponentType.ReadWrite<Vitals>());
            _bodies = GetEntityQuery(ComponentType.ReadOnly<CombatBody>());
            _zones = GetEntityQuery(ComponentType.ReadOnly<GroundZone>(), ComponentType.ReadOnly<ZoneCell>());
            _shots = GetEntityQuery(ComponentType.ReadOnly<Projectile>());
            _persons = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Villager>(), ComponentType.ReadOnly<VillagerBody>(), ComponentType.ReadOnly<VillagerNeeds>() },
                None = new[] { ComponentType.ReadOnly<Away>(), ComponentType.ReadOnly<Captive>(), ComponentType.ReadOnly<Travelling>(), ComponentType.ReadOnly<KnockedOut>() },
            });
            const Allocator P = Allocator.Persistent;
            _contacts = new NativeList<CombatContact>(64, P);
            _grid = new NativeParallelMultiHashMap<int2, int>(128, P);
            _index = new NativeParallelHashMap<int, int>(128, P);
            _zoneCells = new NativeParallelMultiHashMap<int3, int>(64, P);
            _zoneList = new NativeList<GroundZone>(8, P);
            _shotList = new NativeList<Projectile>(8, P);
            _shotEntities = new NativeList<Entity>(8, P);
            _hits = new NativeQueue<CombatHit>(P);
            _hitList = new NativeList<CombatHit>(64, P);
            _notes = new NativeQueue<CombatNote>(P);
            _noteList = new NativeList<CombatNote>(16, P);
            _taken = new NativeHashSet<int3>(128, P);
            _cards = new NativeHashMap<Entity, CombatVillagers.Card>(64, P);
            _danger = DangerField.Create(P);
            _noMap = new NativeHashMap<int3, Entity>(1, P);
            _noSet = new NativeHashSet<int3>(1, P);
            RequireForUpdate<WorldTime>();
        }

        protected override void OnDestroy()
        {
            CompleteDependency();
            _contacts.Dispose(); _grid.Dispose(); _index.Dispose(); _zoneCells.Dispose(); _zoneList.Dispose(); _shotList.Dispose(); _shotEntities.Dispose(); _hits.Dispose(); _hitList.Dispose();
            _notes.Dispose(); _noteList.Dispose(); _taken.Dispose(); _cards.Dispose(); _danger.Dispose(); _noMap.Dispose(); _noSet.Dispose();
        }

        protected override void OnUpdate()
        {
            if (_fighters.IsEmptyIgnoreFilter && _zones.IsEmptyIgnoreFilter && _shots.IsEmptyIgnoreFilter)
            {
                if (_impacts.Count > 0) _impacts.Clear();
                if (_danger.Areas.Length > 0 || _danger.Burning.Count > 0) _danger.Clear();
                return;
            }
            if (!CombatSheets.Ready) return;
            long started = System.Diagnostics.Stopwatch.GetTimestamp();
            EntityManager em = EntityManager;
            // Guardadas: procurar as duas a cada quadro alocaria.
            if (_colony == Entity.Null || !em.Exists(_colony)) _colony = Colony.Ensure(em);
            if (_world == Entity.Null || !em.Exists(_world)) _world = CombatFighters.World(em);
            Entity colony = _colony, world = _world;
            if (_set != CombatSheets.Set)
            {
                if (_set != null) CombatFighters.Remap(em, _set);
                _set = CombatSheets.Set;
            }
            ColonyClock clock = em.HasComponent<ColonyClock>(colony) ? em.GetComponentData<ColonyClock>(colony) : new ColonyClock { TimeScale = 1f };
            float dt = clock.DeltaTime(SystemAPI.Time.DeltaTime);
            if (dt <= 0f) return;
            // Tudo o que é ficha conta em segundos de tela; o que é do aldeão (Defender-se, o aviso, a queda), no relógio do jogo.
            double clockNow = em.GetComponentData<WorldTime>(colony).Seconds, now = clockNow / CombatClock.Rate(clock);

            ReadZonesAndShots(em, now);
            GatherPersons(em, now, clockNow);
            int persons = _contacts.Length;
            int most = persons + _fighters.CalculateEntityCountWithoutFiltering();
            if (_contacts.Capacity < most) _contacts.Capacity = most * 2;
            BlobAssetReference<CombatBlob> db = CombatSheets.Blob;
            bool flat = !Ground(out VoxelReader.JobView terrain);
            NativeArray<CombatContact> contacts = _contacts.AsDeferredJobArray();
            NativeQueue<CombatHit>.ParallelWriter hits = _hits.AsParallelWriter();
            NativeQueue<CombatNote>.ParallelWriter notes = _notes.AsParallelWriter();
            _danger.Clear();

            // Índice; estados e áreas; o que está marcado no chão; os lugares em volta dos alvos.
            JobHandle h = new GatherFightersJob { Db = db, Contacts = _contacts.AsParallelWriter() }.ScheduleParallel(Dependency);
            h = new CombatIndex.BuildJob { Contacts = _contacts, Grid = _grid, Index = _index }.Schedule(h);
            h = new StatesJob { Db = db, Contacts = _contacts, States = GetBufferLookup<ActiveState>(), Persons = GetBufferLookup<PersonState>(), World = world, ZoneCells = _zoneCells, Zones = _zoneList, Index = _index, Dt = dt, Now = now }.Schedule(h);
            h = new DangerJob { Db = db, Danger = _danger, Now = now }.Schedule(h);
            h = new DangerRestJob { Db = db, Danger = _danger, Shots = _shotList, ZoneCells = _zoneCells, Now = now }.Schedule(h);
            h = new PlacesJob { Db = db, Contacts = _contacts, Index = _index, Terrain = terrain, Flat = flat, Intents = GetComponentLookup<CombatIntent>(), Fighters = GetComponentLookup<Fighter>(true), Stats = GetComponentLookup<FighterStats>(true), Taken = _taken }.Schedule(h);
            // Os golpes: a vila, o que cai do ar, as criaturas.
            JobHandle village = persons > 0 ? new PersonStrikesJob { Db = db, Contacts = contacts, Grid = _grid, Terrain = terrain, Flat = flat, Hits = hits, Dt = dt }.Schedule(_contacts, 8, h) : h;
            JobHandle landing = _shotList.Length > 0 ? new LandingsJob { Db = db, Contacts = contacts, Grid = _grid, Shots = _shotList, Terrain = terrain, Flat = flat, Hits = hits, Notes = notes, Now = now }.Schedule(village) : village;
            h = new ActJob { Db = db, Contacts = contacts, Index = _index, Grid = _grid, Terrain = terrain, Flat = flat, Hits = hits, Notes = notes, Dt = dt, Now = now }.ScheduleParallel(landing);
            // O dano, em sequência e em ordem; depois a fase e o próximo golpe.
            h = new ApplyJob { Db = db, Contacts = _contacts, Queue = _hits, Hits = _hitList, Shots = _shotList, States = GetBufferLookup<ActiveState>(), Persons = GetBufferLookup<PersonState>(), World = world,
                Vitals = GetComponentLookup<Vitals>(), Bodies = GetComponentLookup<CombatBody>(), Intents = GetComponentLookup<CombatIntent>(), Terrain = terrain, Flat = flat, Now = now }.Schedule(h);
            h = new ChooseJob { Db = db, Contacts = contacts, Index = _index, Grid = _grid, Danger = _danger, Terrain = terrain, Flat = flat, Free = em.GetComponentData<CombatWorld>(world).FreeStrikes, Notes = notes, Now = now }.ScheduleParallel(h);
            long scheduled = System.Diagnostics.Stopwatch.GetTimestamp();
            h.Complete();
            Dependency = default;

            long back = System.Diagnostics.Stopwatch.GetTimestamp();
            using (s_main.Auto())
            {
                WritePersons(em, clockNow);
                Notes(em, now, clockNow);
                Landed(em, now);
                Deaths(em, now);
            }
            for (int i = _impacts.Count - 1; i >= 0; i--) if (now - _impacts[i].Time > 2.0 || _impacts[i].Time > now) _impacts.RemoveAt(i);
            long end = System.Diagnostics.Stopwatch.GetTimestamp();
            LastMs = (end - started) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            LastMainMs = (end - back + scheduled - started) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        }

        // ------------------------------------------------------------------ antes dos jobs

        /// <summary>O terreno para os jobs. Falso num mundo sem terreno (chão plano).</summary>
        bool Ground(out VoxelReader.JobView view)
        {
            view = default;
            bool has = SystemAPI.HasSingleton<VoxelWorldState>() && SystemAPI.HasSingleton<VoxelWorldConfig>() && SystemAPI.HasSingleton<BlockRegistry>();
            BufferLookup<VoxelCell> cells = GetBufferLookup<VoxelCell>(true);
            if (has)
            {
                // O mesmo que VoxelReader.Create(em).ForJobs, montado dos singletons: aquele faz consultas e aloca a cada chamada.
                view.Config = SystemAPI.GetSingleton<VoxelWorldConfig>();
                view.Loaded = SystemAPI.GetSingleton<VoxelWorldState>().LoadedSubchunks;
                view.Blocks = SystemAPI.GetSingleton<BlockRegistry>().Value;
                if (SystemAPI.TryGetSingleton(out MechanicsState parts)) { view.Objects = parts.Occupancy; view.Passable = parts.Passable; view.Barriers = parts.Barriers; }
                if (SystemAPI.TryGetSingleton(out LavaState lava)) view.Lava = lava.Cells;
                if (SystemAPI.TryGetSingleton(out FireWallState wall)) view.FireWall = wall.Cells;
                view.Barred = true; // porta fechada barra quem vem de fora, como com os orcs
            }
            view.Cells = cells;
            if (!view.Loaded.IsCreated) view.Loaded = _noMap;
            if (!view.Objects.IsCreated) view.Objects = _noMap;
            if (!view.Passable.IsCreated) view.Passable = _noSet;
            if (!view.Barriers.IsCreated) view.Barriers = _noSet;
            return has;
        }

        void ReadZonesAndShots(EntityManager em, double now)
        {
            _zoneCells.Clear();
            _zoneList.Clear();
            _shotList.Clear();
            _shotEntities.Clear();
            if (!_zones.IsEmptyIgnoreFilter)
            {
                using NativeArray<Entity> all = _zones.ToEntityArray(Allocator.Temp);
                foreach (Entity e in all)
                {
                    GroundZone z = em.GetComponentData<GroundZone>(e);
                    if (z.Until <= now) { em.DestroyEntity(e); continue; }
                    DynamicBuffer<ZoneCell> cells = em.GetBuffer<ZoneCell>(e, true);
                    for (int i = 0; i < cells.Length; i++) _zoneCells.Add(cells[i].Cell, _zoneList.Length);
                    _zoneList.Add(z);
                }
            }
            if (_shots.IsEmptyIgnoreFilter) return;
            using NativeArray<Entity> shots = _shots.ToEntityArray(Allocator.Temp);
            foreach (Entity e in shots)
            {
                Projectile p = em.GetComponentData<Projectile>(e);
                // EXTRA-13: o tiro que ia cair em quem está com a Égide de cinzas acaba nela.
                if (p.Lands <= now && Hearth.Village.FireSpells.AegisStops(em, p.To, CombatSheets.Blob.Value.Strikes[p.Strike].Radius > 0f)) { em.DestroyEntity(e); continue; }
                _shotList.Add(p);
                _shotEntities.Add(e);
            }
        }

        /// <summary>Os aldeões perto da luta entram no índice; o que levam é relido de meio em meio segundo.</summary>
        void GatherPersons(EntityManager em, double now, double clock)
        {
            _contacts.Clear();
            ushort village = CombatSheets.IndexOf(CombatSheets.Side, "vila");
            if (_persons.IsEmptyIgnoreFilter || village == SheetIds.None) return;
            var lo = new float2(float.MaxValue);
            var hi = new float2(float.MinValue);
            using (NativeArray<CombatBody> bodies = _bodies.ToComponentDataArray<CombatBody>(Allocator.Temp))
                foreach (CombatBody b in bodies) { lo = math.min(lo, b.Position.xz); hi = math.max(hi, b.Position.xz); }
            for (int i = 0; i < _shotList.Length; i++) { lo = math.min(lo, _shotList[i].To.xz); hi = math.max(hi, _shotList[i].To.xz); }
            if (_zoneCells.Count() > 0)
                using (NativeArray<int3> cells = _zoneCells.GetKeyArray(Allocator.Temp))
                    foreach (int3 c in cells) { lo = math.min(lo, c.xz); hi = math.max(hi, c.xz); }
            lo -= PersonsNear;
            hi += PersonsNear;
            using NativeArray<Entity> all = _persons.ToEntityArray(Allocator.Temp);
            using NativeArray<VillagerBody> at = _persons.ToComponentDataArray<VillagerBody>(Allocator.Temp);
            for (int i = 0; i < all.Length; i++)
            {
                float2 p = at[i].Position.xz;
                if (math.any(p < lo) || math.any(p > hi)) continue;
                Villager who = em.GetComponentData<Villager>(all[i]);
                if (who.IsTrader && !em.HasComponent<NeighbourFolk>(all[i])) continue;
                if (!_cards.TryGetValue(all[i], out CombatVillagers.Card card) || now >= card.Until || card.Until > now + CardSeconds * 2)
                {
                    card = CombatVillagers.CardOf(em, all[i]);
                    card.Until = now + CardSeconds * (0.75 + 0.5 * (who.Id & 7) / 8.0); // cada um no seu quadro
                    _cards[all[i]] = card;
                }
                CombatNumbers n = card.Numbers;
                n.Exposure = at[i].GuardUntil > clock ? 0.5f : 1f;
                _contacts.Add(new CombatContact
                {
                    Id = who.Id, Entity = all[i], Position = at[i].Position, Heading = at[i].Heading, Radius = 0f, Health = em.GetComponentData<VillagerNeeds>(all[i]).Health, Reach = card.Reach, Ranged = card.Ranged,
                    Side = (byte)village, Person = true, Numbers = n, StruckByIndex = -1,
                });
            }
            if (_cards.Count > 512) _cards.Clear(); // gente que foi embora não fica para sempre
        }

        // ------------------------------------------------------------------ depois dos jobs

        void WritePersons(EntityManager em, double now)
        {
            for (int i = 0; i < _contacts.Length; i++)
            {
                CombatContact c = _contacts[i];
                if (!c.Person || !em.Exists(c.Entity)) continue;
                VillagerNeeds n = em.GetComponentData<VillagerNeeds>(c.Entity);
                if (n.Health != c.Health) { n.Health = c.Health; em.SetComponentData(c.Entity, n); }
                if (c.Struck)
                {
                    float3 from = c.StruckByIndex >= 0 ? _contacts[c.StruckByIndex].Position : c.Position;
                    bool warned = now < em.GetComponentData<VillagerBody>(c.Entity).ThreatUntil;
                    Defense.WarnVictim(em, c.Entity, from, warned ? null : AttackerName(em, c.StruckBy, c.StruckByIndex), now);
                    if (!em.Exists(c.Entity)) continue;
                }
                if (c.Moved)
                {
                    VillagerBody b = em.GetComponentData<VillagerBody>(c.Entity);
                    b.Position = c.Position;
                    em.SetComponentData(c.Entity, b);
                    em.SetComponentData(c.Entity, new PathState());
                    if (!em.HasComponent<DragonShoved>(c.Entity)) em.AddComponent<DragonShoved>(c.Entity); // larga o que fazia
                }
                if (c.Fell) Defense.KnockDown(em, c.Entity, now);
            }
        }

        string AttackerName(EntityManager em, int id, int index)
        {
            Entity e = index >= 0 ? _contacts[index].Entity : CombatFighters.Find(em, id);
            return e != Entity.Null && em.Exists(e) && em.HasComponent<Fighter>(e) ? CombatFighters.Name(em, e) : "algo que caiu do céu";
        }

        void Notes(EntityManager em, double now, double clock)
        {
            if (_notes.IsEmpty()) return;
            _noteList.Clear();
            while (_notes.TryDequeue(out CombatNote n)) _noteList.Add(n);
            _noteList.Sort(new NoteOrder());
            for (int i = 0; i < _noteList.Length; i++)
            {
                CombatNote n = _noteList[i];
                switch (n.Kind)
                {
                    case CombatNoteKind.Impact:
                        _impacts.Add(new CombatImpact { Strike = n.Strike, At = n.At, Dir = n.Dir, Time = now });
                        break;
                    case CombatNoteKind.Aimed:
                    {
                        Entity victim = _contacts[n.Target].Entity;
                        if (!em.Exists(victim) || em.HasComponent<KnockedOut>(victim)) break;
                        // Quem luta reage sem alarde; o aviso é de quem não luta (e do guarda, só quando apanha).
                        if (Defense.FacesThreat(em, victim)) { World.GetExistingSystemManaged<VillagerSystem>()?.Alarm(victim); break; }
                        bool warned = clock < em.GetComponentData<VillagerBody>(victim).ThreatUntil;
                        Defense.WarnVictim(em, victim, n.At, warned ? null : AttackerName(em, n.Source, -1), clock); // já avisado, o nome não é lido
                        // Já avisado e ainda perseguido: corre de novo quando para.
                        if (warned && em.HasComponent<VillagerTask>(victim) && em.GetComponentData<VillagerTask>(victim).Kind != TaskKind.MoveOrder) Defense.Flee(em, victim, n.At);
                        break;
                    }
                    case CombatNoteKind.Phase:
                    {
                        // Strike é a ficha do lutador; Ref, a fase.
                        SheetView v = CombatSheets.Of(CombatSheets.Fighter, n.Strike).View;
                        int k = 0;
                        foreach (SheetView p in v.List("fases"))
                            if (k++ == n.Ref && p.Has("aviso")) Alerts.Warn(em, p.Str("aviso").Replace("{nome}", v.Str("nome")), (int3)math.floor(n.At));
                        break;
                    }
                    case CombatNoteKind.Shoot:
                    {
                        float speed = CombatSheets.Blob.Value.Strikes[n.Strike].Speed;
                        Entity e = em.CreateEntity(typeof(Projectile));
                        em.SetName(e, "Projétil");
                        em.SetComponentData(e, new Projectile { Strike = n.Strike, Owner = n.Source, Side = n.Side, From = n.At, To = n.To, Starts = now, Lands = now + (speed > 0f ? math.distance(n.At, n.To) / speed : 0.0), Numbers = n.Numbers });
                        break;
                    }
                    case CombatNoteKind.Zone: Leave(em, n, now); break;
                    case CombatNoteKind.Summon: Summon(em, n); break;
                }
            }
        }

        /// <summary>A área que fica: as células de pé debaixo da forma (na faixa, a linha do meio com a largura dada).</summary>
        void Leave(EntityManager em, in CombatNote n, double now)
        {
            StrikeBlob s = CombatSheets.Blob.Value.Strikes[n.Strike];
            StrikeArea area = StrikeArea.Of(s, n.At, n.Dir);
            area.At = n.At;
            if (area.Kind == ShapeKind.Line) { area.Width = n.Effect.Blocks; area.Slack = 0f; }
            bool flat = !SystemAPI.HasSingleton<VoxelWorldState>();
            var ground = new CombatGround { Flat = flat, World = flat ? default : VoxelReader.Create(em) };
            var found = new NativeList<int3>(64, Allocator.Temp);
            int r = (int)math.ceil(area.Reach);
            var middle = (int3)math.floor(area.At);
            for (int z = -r; z <= r; z++)
            for (int x = -r; x <= r; x++)
            {
                if (found.Length >= n.Effect.Most) break;
                int2 column = middle.xz + new int2(x, z);
                if (!area.Contains(new float3(column.x + 0.5f, area.At.y, column.y + 0.5f)) || !ground.Stand(column, middle.y, 3, out int3 feet)) continue;
                found.Add(feet);
            }
            if (found.Length == 0) return;
            Entity e = em.CreateEntity(typeof(GroundZone), typeof(ZoneCell));
            em.SetName(e, CombatSheets.IdOf(CombatSheets.Zone, n.Ref));
            em.SetComponentData(e, new GroundZone { Zone = n.Ref, Until = now + n.Effect.Seconds, Owner = n.Source, Side = n.Side });
            DynamicBuffer<ZoneCell> cells = em.GetBuffer<ZoneCell>(e);
            foreach (int3 c in found) cells.Add(new ZoneCell { Cell = c });
        }

        /// <summary>Os chamados, em volta, até o teto de vivos do dono. O lugar sai do hash de quem chama.</summary>
        void Summon(EntityManager em, in CombatNote n)
        {
            int alive = 0;
            using (NativeArray<Fighter> all = _fighters.ToComponentDataArray<Fighter>(Allocator.Temp))
            using (NativeArray<Vitals> vitals = _fighters.ToComponentDataArray<Vitals>(Allocator.Temp))
                for (int i = 0; i < all.Length; i++) if (all[i].Owner == n.Source && all[i].Sheet == n.Ref && vitals[i].Health > 0f) alive++;
            bool flat = !SystemAPI.HasSingleton<VoxelWorldState>();
            uint rolls = (uint)alive;
            for (int k = 0; k < n.Effect.Count && alive < n.Effect.Most; k++)
            {
                float3 at = n.At;
                for (int tries = 0; tries < 12; tries++)
                {
                    float2 off = CombatRolls.Direction(CombatRolls.Roll(ref rolls, n.Source, 0x50Bu)) * n.Effect.Blocks * (0.5f + 0.5f * CombatRolls.Unit(CombatRolls.Roll(ref rolls, n.Source, 0x50Cu)));
                    var ground = new CombatGround { Flat = flat, World = flat ? default : VoxelReader.Create(em) };
                    if (!ground.Stand((int2)math.floor(n.At.xz + off), (int)math.floor(n.At.y + 0.01f), 2, out int3 feet) || _taken.Contains(feet)) continue;
                    if (!ground.Sees(n.At, CombatGround.Centre(feet))) continue; // não do outro lado da parede
                    at = CombatGround.Centre(feet);
                    _taken.Add(feet);
                    break;
                }
                float2 out_ = math.normalizesafe(at.xz - n.At.xz, new float2(0f, 1f));
                Entity e = CombatFighters.Spawn(em, new Fighter { Sheet = n.Ref, Layer0 = SheetIds.None, Layer1 = SheetIds.None, Layer2 = SheetIds.None, Owner = n.Source }, at, math.atan2(out_.x, out_.y));
                // O lugar deles é o de quem chamou: não voltam para onde nasceram no meio da luta.
                CombatBody b = em.GetComponentData<CombatBody>(e);
                b.Home = n.At;
                em.SetComponentData(e, b);
                alive++;
            }
        }

        void Landed(EntityManager em, double now)
        {
            for (int i = 0; i < _shotEntities.Length; i++) if (now >= _shotList[i].Lands) em.DestroyEntity(_shotEntities[i]);
        }

        void Deaths(EntityManager em, double now)
        {
            _dead.Clear();
            using (NativeArray<Entity> all = _fighters.ToEntityArray(Allocator.Temp))
            using (NativeArray<Vitals> vitals = _fighters.ToComponentDataArray<Vitals>(Allocator.Temp))
                for (int i = 0; i < all.Length; i++) if (vitals[i].Health <= 0f) _dead.Add(all[i]);
            foreach (Entity e in _dead)
            {
                Fighter f = em.GetComponentData<Fighter>(e);
                FighterBlob sheet = CombatSheets.Blob.Value.Fighters[f.Sheet];
                var at = (int3)math.floor(em.GetComponentData<CombatBody>(e).Position + new float3(0f, 0.01f, 0f));
                for (int k = 0; k < sheet.Drops.Count; k++)
                {
                    DropBlob d = CombatSheets.Blob.Value.Drops[sheet.Drops.Start + k];
                    StockpileOps.Drop(em, (Item)d.Item, d.Count, at);
                }
                ColonyLog.Post(em, $"{CombatFighters.Name(em, e)} caiu.", MessageKind.Goal, at);
                em.DestroyEntity(e);
            }
        }

        // ------------------------------------------------------------------ perguntas

        /// <summary>As áreas marcadas agora (a última conta), para a bancada e o desenho.</summary>
        public NativeArray<DangerArea>.ReadOnly Dangers => _danger.Areas.AsArray().AsReadOnly();

        /// <summary>
        /// Para cada um: está numa área que o fere, quando ela cai, de que lado é, e a saída mais perto, já
        /// reservada. As perguntas vão em ordem de id. É a base da esquiva; nenhum aldeão a usa ainda.
        /// </summary>
        public void Ask(IReadOnlyList<Entity> who, List<DangerAnswer> answers)
        {
            answers.Clear();
            EntityManager em = EntityManager;
            if (!CombatSheets.Ready || _set != CombatSheets.Set) { foreach (Entity _ in who) answers.Add(new DangerAnswer { Area = -1 }); return; }
            bool flat = !Ground(out VoxelReader.JobView terrain);
            using var list = new NativeArray<CombatContact>(who.Count, Allocator.TempJob);
            using var said = new NativeArray<DangerAnswer>(who.Count, Allocator.TempJob);
            var order = new int[who.Count];
            for (int i = 0; i < order.Length; i++) order[i] = i;
            int IdOf(Entity e) => em.HasComponent<Fighter>(e) ? em.GetComponentData<Fighter>(e).Id : em.GetComponentData<Villager>(e).Id;
            System.Array.Sort(order, (a, b) => IdOf(who[a]).CompareTo(IdOf(who[b])));
            NativeArray<CombatContact> asked = list;
            for (int i = 0; i < order.Length; i++)
            {
                Entity e = who[order[i]];
                bool fighter = em.HasComponent<Fighter>(e);
                asked[i] = new CombatContact
                {
                    Id = IdOf(e), Position = fighter ? em.GetComponentData<CombatBody>(e).Position : em.GetComponentData<VillagerBody>(e).Position,
                    Side = fighter ? em.GetComponentData<Fighter>(e).Side : (byte)CombatSheets.IndexOf(CombatSheets.Side, "vila"),
                };
            }
            double now = CombatClock.Now(em);
            new AskJob { Db = CombatSheets.Blob, Danger = _danger, Terrain = terrain, Flat = flat, Who = asked, Answers = said, Taken = _taken, Now = now }.Schedule(Dependency).Complete();
            var back = new DangerAnswer[order.Length];
            for (int i = 0; i < order.Length; i++) back[order[i]] = said[i];
            answers.AddRange(back);
        }
    }
}
