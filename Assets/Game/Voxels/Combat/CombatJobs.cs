using Hearth.Sheets;
using Hearth.Voxels;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;

namespace Hearth.Fighting
{
    /// <summary>Um acerto por resolver: quem, em quem, com que golpe. A ordem de aplicar é etapa, alvo,
    /// origem, golpe e parte, sempre por id, então não depende de quantas threads rodaram.</summary>
    struct CombatHit
    {
        /// <summary>0: os golpes contínuos da vila; 1: os dos lutadores de ficha e o que cai do ar.</summary>
        public byte Stage;
        public int TargetId, SourceId;
        /// <summary>None: o golpe da mão de um aldeão.</summary>
        public ushort Strike;
        /// <summary>A área marcada (um golpe com várias pode pegar a mesma pessoa em mais de uma).</summary>
        public byte Part;
        public int Target;
        /// <summary>A origem no índice, ou −1 − n para o projétil n.</summary>
        public int Source;
        /// <summary>Segundos de golpe (o passo, no contínuo; 1, no marcado).</summary>
        public float Weight;
        /// <summary>De onde vem o empurrão.</summary>
        public float2 From, Dir;
    }

    struct HitOrder : System.Collections.Generic.IComparer<CombatHit>
    {
        public int Compare(CombatHit a, CombatHit b)
        {
            int c = a.Stage.CompareTo(b.Stage);
            if (c == 0) c = a.TargetId.CompareTo(b.TargetId);
            if (c == 0) c = a.SourceId.CompareTo(b.SourceId);
            if (c == 0) c = a.Strike.CompareTo(b.Strike);
            return c != 0 ? c : a.Part.CompareTo(b.Part);
        }
    }

    enum CombatNoteKind : byte { Aimed, Phase, Shoot, Summon, Zone, Impact }

    /// <summary>O que a thread principal tem de fazer depois dos jobs: só o raro (criar, avisar, desenhar o acerto).</summary>
    struct CombatNote
    {
        public CombatNoteKind Kind;
        public int Source;
        public ushort Strike, Ref;
        public byte Side, Part;
        public float3 At, To;
        public float2 Dir;
        public EffectBlob Effect;
        public CombatNumbers Numbers;
        /// <summary>Quem ele mirou, no índice deste quadro.</summary>
        public int Target;
    }

    struct NoteOrder : System.Collections.Generic.IComparer<CombatNote>
    {
        public int Compare(CombatNote a, CombatNote b)
        {
            int c = ((byte)a.Kind).CompareTo((byte)b.Kind); // o CompareTo do enum aloca a cada comparação
            if (c == 0) c = a.Source.CompareTo(b.Source);
            if (c == 0) c = a.Strike.CompareTo(b.Strike);
            return c != 0 ? c : a.Part.CompareTo(b.Part);
        }
    }

    /// <summary>Os lutadores de ficha no índice, com os estados já somados.</summary>
    [BurstCompile]
    partial struct GatherFightersJob : IJobEntity
    {
        [ReadOnly] public BlobAssetReference<CombatBlob> Db;
        public NativeList<CombatContact>.ParallelWriter Contacts;

        void Execute(Entity e, in Fighter f, in Vitals v, in CombatBody b, in FighterNumbers n, in DynamicBuffer<ActiveState> states)
        {
            if (v.Health <= 0f) return;
            ref CombatBlob db = ref Db.Value;
            bool stopped = b.Posture == CombatPosture.Fallen;
            for (int i = 0; i < states.Length; i++) stopped |= db.States[states[i].State].Stops;
            Contacts.AddNoResize(new CombatContact
            {
                Id = f.Id, Entity = e, Position = b.Position, Radius = b.Radius, Shape = db.Fighters[f.Sheet].Shape, Heading = b.Heading, Health = v.Health, Side = f.Side, Stopped = stopped, Numbers = n.Value, StruckByIndex = -1,
            });
        }
    }

    /// <summary>
    /// Os estados correm e as áreas do chão pegam quem pisa. O estado para no piso dele e não derruba. A
    /// vida perdida aqui vai ao índice; quem escreve de volta é o ApplyJob (lutador) e a thread principal
    /// (aldeão).
    /// </summary>
    [BurstCompile]
    struct StatesJob : IJob
    {
        [ReadOnly] public BlobAssetReference<CombatBlob> Db;
        public NativeList<CombatContact> Contacts;
        public BufferLookup<ActiveState> States;
        public BufferLookup<PersonState> Persons;
        public Entity World;
        [ReadOnly] public NativeParallelMultiHashMap<int3, int> ZoneCells;
        [ReadOnly] public NativeList<GroundZone> Zones;
        [ReadOnly] public NativeParallelHashMap<int, int> Index;
        public float Dt;
        public double Now;

        public void Execute()
        {
            ref CombatBlob db = ref Db.Value;
            DynamicBuffer<PersonState> persons = Persons[World];
            for (int i = persons.Length - 1; i >= 0; i--)
            {
                PersonState s = persons[i];
                if (s.Until <= Now) { persons.RemoveAt(i); continue; }
                if (!Index.TryGetValue(s.Id, out int at)) continue;
                CombatContact c = Contacts[at];
                Tick(ref c, ref db, s.State);
                c.Stopped |= db.States[s.State].Stops;
                Contacts[at] = c;
            }
            for (int i = 0; i < Contacts.Length; i++)
            {
                CombatContact c = Contacts[i];
                if (!c.Person)
                {
                    DynamicBuffer<ActiveState> own = States[c.Entity];
                    for (int k = own.Length - 1; k >= 0; k--)
                    {
                        if (own[k].Until <= Now) { own.RemoveAt(k); continue; }
                        Tick(ref c, ref db, own[k].State);
                    }
                }
                if (ZoneCells.Count() > 0 && c.Up && ZoneCells.TryGetFirstValue(CombatGround.Feet(c.Position), out int z, out var it))
                    do
                    {
                        GroundZone zone = Zones[z];
                        if (!db.Hostile(zone.Side, c.Side)) continue;
                        ZoneBlob b = db.Zones[zone.Zone];
                        float seconds = b.StateSeconds > 0f ? b.StateSeconds : db.States[b.State].Seconds;
                        AddState(c, b.State, Now + seconds, zone.Owner, States, persons);
                    } while (ZoneCells.TryGetNextValue(out z, ref it));
                Contacts[i] = c;
            }
        }

        void Tick(ref CombatContact c, ref CombatBlob db, ushort state)
        {
            StateBlob s = db.States[state];
            if (s.SharePerSecond <= 0f || !c.Up) return;
            float loss = s.SharePerSecond * Dt * c.Numbers.Resist[(int)s.Element];
            float full = c.Person ? 1f : c.Numbers.Points;
            c.Health = math.min(c.Health, CombatMath.AfterAilment(c.Health / full, loss, s.StopsAt) * full);
        }

        /// <summary>Põe um estado; em quem já o tem, fica o prazo mais distante.</summary>
        public static void AddState(in CombatContact c, ushort state, double until, int by, BufferLookup<ActiveState> states, DynamicBuffer<PersonState> persons)
        {
            if (c.Person)
            {
                for (int i = 0; i < persons.Length; i++)
                    if (persons[i].Id == c.Id && persons[i].State == state)
                    {
                        PersonState p = persons[i];
                        if (until > p.Until) { p.Until = until; p.By = by; persons[i] = p; }
                        return;
                    }
                persons.Add(new PersonState { Id = c.Id, State = state, Until = until, By = by });
                return;
            }
            AddState(states[c.Entity], state, until, by);
        }

        public static void AddState(DynamicBuffer<ActiveState> own, ushort state, double until, int by)
        {
            for (int i = 0; i < own.Length; i++)
                if (own[i].State == state)
                {
                    ActiveState s = own[i];
                    if (until > s.Until) { s.Until = until; s.By = by; own[i] = s; }
                    return;
                }
            own.Add(new ActiveState { State = state, Until = until, By = by });
        }
    }

    /// <summary>As áreas marcadas agora: golpes em aviso e o que vem no ar.</summary>
    [BurstCompile]
    partial struct DangerJob : IJobEntity
    {
        [ReadOnly] public BlobAssetReference<CombatBlob> Db;
        public DangerField Danger;
        public double Now;

        void Execute(in Fighter f, in Vitals v, in Casting c, in DynamicBuffer<GroundMark> marks)
        {
            if (!c.Active || v.Health <= 0f) return;
            ref StrikeBlob s = ref Db.Value.Strikes[c.Strike];
            if (!s.HasArea) return;
            for (int k = 0; k < math.max(1, marks.Length); k++)
                Danger.Add(new DangerArea { Area = StrikeArea.Of(s, marks.Length > 0 ? marks[k].Centre : c.At, c.Dir), Lands = c.Ends + (s.Advance > 0f ? s.Length / s.Advance : 0f), Owner = f.Id, Side = f.Side, Strike = c.Strike, Everyone = s.HitsEveryone });
        }
    }

    [BurstCompile]
    struct DangerRestJob : IJob
    {
        [ReadOnly] public BlobAssetReference<CombatBlob> Db;
        public DangerField Danger;
        [ReadOnly] public NativeList<Projectile> Shots;
        [ReadOnly] public NativeParallelMultiHashMap<int3, int> ZoneCells;
        public double Now;

        public void Execute()
        {
            for (int i = 0; i < Shots.Length; i++)
            {
                Projectile p = Shots[i];
                ref StrikeBlob s = ref Db.Value.Strikes[p.Strike];
                Danger.Add(new DangerArea { Area = StrikeArea.Of(s, p.To, float2.zero), Lands = p.Lands, Owner = p.Owner, Side = p.Side, Strike = p.Strike, Everyone = s.HitsEveryone });
            }
            if (ZoneCells.Count() > 0)
            {
                NativeArray<int3> cells = ZoneCells.GetKeyArray(Allocator.Temp);
                for (int i = 0; i < cells.Length; i++) Danger.Burning.Add(cells[i]);
            }
            Danger.Expire(Now);
        }
    }

    /// <summary>
    /// Os lugares em volta do alvo, um lutador de cada vez, em ordem de id: quem já tem um que serve fica
    /// com ele; os outros pegam o livre mais perto, sem um corpo dentro do outro (CombatSeats).
    /// </summary>
    [BurstCompile]
    struct PlacesJob : IJob
    {
        [ReadOnly] public BlobAssetReference<CombatBlob> Db;
        [ReadOnly] public NativeList<CombatContact> Contacts;
        [ReadOnly] public NativeParallelHashMap<int, int> Index;
        [ReadOnly] public VoxelReader.JobView Terrain;
        public bool Flat;
        public double Now;
        public ComponentLookup<CombatIntent> Intents;
        [ReadOnly] public ComponentLookup<Fighter> Fighters;
        public NativeHashSet<int3> Taken;

        public void Execute()
        {
            Taken.Clear();
            var ground = new CombatGround { World = Flat ? default : Terrain.Open(), Flat = Flat };
            var bodies = new NativeArray<SeatBody>(Contacts.Length, Allocator.Temp);
            for (int i = 0; i < Contacts.Length; i++)
            {
                CombatContact c = Contacts[i];
                bodies[i] = new SeatBody { Id = c.Id, At = c.Position, Heading = c.Heading, Shape = c.Shape, Out = !c.Up };
                if (c.Up) Taken.Add(CombatGround.Feet(c.Position));
            }
            for (int pass = 0; pass < 3; pass++)
                for (int i = 0; i < Contacts.Length; i++)
                {
                    CombatContact c = Contacts[i];
                    if (c.Person || !c.Up || Db.Value.Fighters[Fighters[c.Entity].Sheet].Pace <= 0f) continue;
                    CombatIntent me = Intents[c.Entity];
                    bool seeks = me.Target != 0 && Index.TryGetValue(me.Target, out int t) && Contacts[t].Up && math.distance(c.Position, Contacts[t].Position) <= CombatIndex.Cell; // longe, vai reto a ele
                    if (!seeks)
                    {
                        if (pass == 0 && me.Seat.Has) { me.Seat.Has = false; Intents[c.Entity] = me; }
                        continue;
                    }
                    Index.TryGetValue(me.Target, out t);
                    SeatBody b = bodies[i];
                    if (pass == 0)
                    {
                        // Ocupa o lugar dele, e não o chão em que ainda anda.
                        if (me.Seat.Has && me.Seat.Target == me.Target) { b.At = me.Seat.At.Equals(float3.zero) ? b.At : me.Seat.At; b.Heading = me.Seat.Angle + math.PI; }
                        else b.Out = true;
                        bodies[i] = b;
                        continue;
                    }
                    if (pass == 1 ? b.Out : !b.Out) continue;
                    CombatSeats.Find(ref ground, c.Id, c.Position, c.Shape, bodies[t], bodies, Now, ref me.Seat);
                    Intents[c.Entity] = me;
                    b.Out = !me.Seat.Has;
                    if (me.Seat.Has) { b.At = me.Seat.At; b.Heading = me.Seat.Angle + math.PI; }
                    bodies[i] = b;
                }
        }
    }

    /// <summary>
    /// Os golpes contínuos da vila sobre os lutadores de ficha: cada um no inimigo mais perto que alcança e
    /// vê. É a regra de hoje contra os orcs, com altura para quem atira.
    /// </summary>
    [BurstCompile]
    struct PersonStrikesJob : IJobParallelForDefer
    {
        [ReadOnly] public BlobAssetReference<CombatBlob> Db;
        [ReadOnly] public NativeArray<CombatContact> Contacts;
        [ReadOnly] public NativeParallelMultiHashMap<int2, int> Grid;
        [ReadOnly] public VoxelReader.JobView Terrain;
        public bool Flat;
        public NativeQueue<CombatHit>.ParallelWriter Hits;
        public float Dt;

        public void Execute(int i)
        {
            CombatContact me = Contacts[i];
            if (!me.Person || me.Reach <= 0f || me.Stopped || !me.Up) return;
            ref CombatBlob db = ref Db.Value;
            var ground = new CombatGround { Flat = Flat };
            bool opened = Flat;
            int best = -1;
            float nearest = float.MaxValue;
            int2 cell = CombatIndex.CellOf(me.Position);
            for (int z = -1; z <= 1; z++)
            for (int x = -1; x <= 1; x++)
            {
                if (!Grid.TryGetFirstValue(cell + new int2(x, z), out int j, out var it)) continue;
                do
                {
                    CombatContact c = Contacts[j];
                    if (c.Person || !c.Up || !db.Hostile(me.Side, c.Side)) continue;
                    float high = me.Ranged ? math.clamp((me.Position.y - c.Position.y) * Hearth.Village.Combat.ReachPerBlockOfHeight, 0f, Hearth.Village.Combat.MostReachFromHeight) : 0f;
                    float d = CombatBodies.Reach(me.Position, c.Position, c.Heading, c.Shape) - high - c.Radius;
                    if (d > me.Reach) continue;
                    if (c.Id == me.Aim) d = float.MinValue; // o alvo escolhido, se alcança
                    if (d > nearest || (d == nearest && best >= 0 && c.Id > Contacts[best].Id)) continue;
                    if (!opened) { ground.World = Terrain.Open(); opened = true; }
                    if (!ground.Sees(me.Position, c.Position)) continue;
                    nearest = d;
                    best = j;
                } while (Grid.TryGetNextValue(out j, ref it));
            }
            if (best < 0) return;
            Hits.Enqueue(new CombatHit { Stage = 0, Target = best, TargetId = Contacts[best].Id, Source = i, SourceId = me.Id, Strike = SheetIds.None, Weight = Dt, From = me.Position.xz });
        }
    }

    /// <summary>O que cai agora: os projéteis no fim do voo.</summary>
    [BurstCompile]
    struct LandingsJob : IJob
    {
        [ReadOnly] public BlobAssetReference<CombatBlob> Db;
        [ReadOnly] public NativeArray<CombatContact> Contacts;
        [ReadOnly] public NativeParallelMultiHashMap<int2, int> Grid;
        [ReadOnly] public NativeList<Projectile> Shots;
        [ReadOnly] public VoxelReader.JobView Terrain;
        public bool Flat;
        public NativeQueue<CombatHit>.ParallelWriter Hits;
        public NativeQueue<CombatNote>.ParallelWriter Notes;
        public double Now;

        public void Execute()
        {
            for (int i = 0; i < Shots.Length; i++)
            {
                Projectile p = Shots[i];
                if (Now < p.Lands) continue;
                var ground = new CombatGround { World = Flat ? default : Terrain.Open(), Flat = Flat };
                ref StrikeBlob s = ref Db.Value.Strikes[p.Strike];
                float2 dir = math.normalizesafe(p.To.xz - p.From.xz);
                StrikeResolve.Hit(ref Db.Value, ref s, p.Strike, Contacts, Grid, ref ground, StrikeArea.Of(s, p.To, dir), p.To, p.Owner, -1 - i, p.Side, 0, Hits);
                StrikeResolve.Leave(ref Db.Value, ref s, p.Strike, p.To, dir, p.Owner, p.Side, 0, Notes);
            }
        }
    }

    /// <summary>O que um golpe faz no instante do acerto, comum ao que sai de quem golpeia e ao que cai do ar.</summary>
    static class StrikeResolve
    {
        /// <summary>Todos os que a área pega, se o golpe os fere e nada os protege.</summary>
        public static void Hit(ref CombatBlob db, ref StrikeBlob s, ushort strike, NativeArray<CombatContact> contacts, NativeParallelMultiHashMap<int2, int> grid, ref CombatGround ground,
            in StrikeArea area, float3 eyes, int sourceId, int source, byte side, byte part, NativeQueue<CombatHit>.ParallelWriter hits)
        {
            float reach = area.Reach;
            int2 lo = CombatIndex.CellOf(area.At - reach), hi = CombatIndex.CellOf(area.At + reach);
            for (int z = lo.y; z <= hi.y; z++)
            for (int x = lo.x; x <= hi.x; x++)
            {
                if (!grid.TryGetFirstValue(new int2(x, z), out int j, out var it)) continue;
                do
                {
                    CombatContact c = contacts[j];
                    if (c.Id == sourceId || !c.Up || !area.Contains(c.Position)) continue;
                    if (!Touches(ref db, ref s, side, c, ref ground, eyes)) continue;
                    hits.Enqueue(new CombatHit { Stage = 1, Target = j, TargetId = c.Id, Source = source, SourceId = sourceId, Strike = strike, Part = part, Weight = 1f, From = area.At.xz, Dir = area.Dir });
                } while (grid.TryGetNextValue(out j, ref it));
            }
        }

        public static bool Touches(ref CombatBlob db, ref StrikeBlob s, byte side, in CombatContact c, ref CombatGround ground, float3 eyes)
        {
            if (!s.HitsEveryone && !db.Hostile(side, c.Side)) return false;
            if (s.ShelterProtects && ground.Sheltered(c.Position)) return false;
            return !s.WallProtects || ground.Sees(eyes, c.Position);
        }

        /// <summary>O que o golpe deixa no lugar, uma vez por área: a área no chão, os cubinhos do acerto.</summary>
        public static void Leave(ref CombatBlob db, ref StrikeBlob s, ushort strike, float3 at, float2 dir, int source, byte side, byte part, NativeQueue<CombatNote>.ParallelWriter notes)
        {
            notes.Enqueue(new CombatNote { Kind = CombatNoteKind.Impact, Source = source, Strike = strike, Side = side, Part = part, At = at, Dir = dir });
            for (int k = 0; k < s.Effects.Count; k++)
            {
                EffectBlob e = db.Effects[s.Effects.Start + k];
                if (e.Kind == EffectKind.Zone) notes.Enqueue(new CombatNote { Kind = CombatNoteKind.Zone, Source = source, Strike = strike, Side = side, Part = part, Ref = e.Ref, At = at, Dir = dir, Effect = e });
                if (e.Kind == EffectKind.Summon) notes.Enqueue(new CombatNote { Kind = CombatNoteKind.Summon, Source = source, Strike = strike, Side = side, Part = part, Ref = e.Ref, At = at, Dir = dir, Effect = e });
            }
        }
    }

    /// <summary>
    /// Cada lutador de ficha age: termina o aviso e acerta, avança pela faixa, bate de perto sem parar
    /// (golpe contínuo) ou anda até o lugar dele. A escolha do próximo golpe vem depois do dano (ChooseJob).
    /// </summary>
    [BurstCompile]
    partial struct ActJob : IJobEntity
    {
        [ReadOnly] public BlobAssetReference<CombatBlob> Db;
        [ReadOnly] public NativeArray<CombatContact> Contacts;
        [ReadOnly] public NativeParallelHashMap<int, int> Index;
        [ReadOnly] public NativeParallelMultiHashMap<int2, int> Grid;
        [ReadOnly] public VoxelReader.JobView Terrain;
        public bool Flat;
        public NativeQueue<CombatHit>.ParallelWriter Hits;
        public NativeQueue<CombatNote>.ParallelWriter Notes;
        public float Dt;
        public double Now;

        void Execute(in Fighter f, in Vitals v, ref CombatBody body, ref CombatIntent intent, ref Casting cast, ref DynamicBuffer<ActiveState> states,
            ref DynamicBuffer<Cooldown> cooldowns, ref DynamicBuffer<GroundMark> marks)
        {
            body.Moving = false;
            if (v.Health <= 0f) return;
            ref CombatBlob db = ref Db.Value;
            ref FighterBlob sheet = ref db.Fighters[f.Sheet];
            if (!Index.TryGetValue(f.Id, out int me)) return;
            if (Contacts[me].Stopped)
            {
                // Parado (atordoado, caído): o que ele preparava se perde.
                if (cast.Active) { cast.Strike = SheetIds.None; cast.Advancing = false; marks.Clear(); }
                return;
            }
            var ground = new CombatGround { Flat = Flat, World = Flat ? default : Terrain.Open() };
            int t = intent.Target != 0 && Index.TryGetValue(intent.Target, out int found) && Contacts[found].Up ? found : -1;

            if (cast.Active)
            {
                ref StrikeBlob s = ref db.Strikes[cast.Strike];
                if (!cast.Dir.Equals(float2.zero)) body.Heading = math.atan2(cast.Dir.x, cast.Dir.y);
                if (cast.Advancing) { Advance(ref db, ref s, f, me, ref body, ref cast, ref states, ref ground); return; }
                if (Now < cast.Ends) return;
                SetCooldown(ref cooldowns, cast.Strike, Now + s.Cooldown * f.CooldownTimes);
                if (s.Advance > 0f)
                {
                    cast.Advancing = true;
                    cast.Gone = 0f;
                    cast.Struck.Clear();
                    StrikeResolve.Leave(ref db, ref s, cast.Strike, body.Position, cast.Dir, f.Id, f.Side, 0, Notes);
                    Advance(ref db, ref s, f, me, ref body, ref cast, ref states, ref ground);
                    return;
                }
                Resolve(ref db, ref s, f, me, body, cast, marks, ref ground);
                cast.Strike = SheetIds.None;
                marks.Clear();
                return;
            }

            // De perto, sem marcar o golpe.
            bool fighting = false;
            if (t >= 0)
                for (int k = 0; k < sheet.Strikes.Count; k++)
                {
                    ushort strike = db.StrikeLists[sheet.Strikes.Start + k];
                    ref StrikeBlob s = ref db.Strikes[strike];
                    if (!s.Continuous || Far(body, sheet.Shape, Contacts[t]) > s.Length + Contacts[t].Radius) continue;
                    if (!StrikeResolve.Touches(ref db, ref s, f.Side, Contacts[t], ref ground, body.Position)) continue;
                    fighting = true;
                    Hits.Enqueue(new CombatHit { Stage = 1, Target = t, TargetId = Contacts[t].Id, Source = me, SourceId = f.Id, Strike = strike, Weight = Dt, From = body.Position.xz });
                }
            Move(ref sheet, ref body, intent, t, fighting, ref ground);
        }

        static float Far(in CombatBody body, in BodyShape shape, in CombatContact c) => CombatBodies.Reach(body.Position, body.Heading, shape, c.Position, c.Heading, c.Shape);

        void Move(ref FighterBlob sheet, ref CombatBody body, in CombatIntent intent, int t, bool fighting, ref CombatGround ground)
        {
            if (sheet.Pace <= 0f || body.Posture != CombatPosture.Ground) return;
            float3 goal = body.Home;
            float near = 0.6f, pace = sheet.Pace;
            if (t >= 0)
            {
                float3 at = Contacts[t].Position;
                // Sem lugar nenhum em volta dele, espera onde está em vez de se amontoar nos outros.
                if (!intent.Seat.Has && math.distance(at, body.Position) < 7f) return;
                goal = intent.Seat.Has ? intent.Seat.At : at;
                // Para no focinho: o corpo dele não entra no do alvo.
                near = intent.Seat.Has ? 0.1f : CombatBodies.Contact(sheet.Shape, Contacts[t].Shape, Contacts[t].Heading, math.normalizesafe(body.Position.xz - at.xz, new float2(0f, 1f))) + CombatSeats.Touch;
                float2 to = at.xz - body.Position.xz;
                if (math.lengthsq(to) > 0.01f) body.Heading = math.atan2(to.x, to.y);
            }
            else pace *= 0.6f;
            float2 delta = goal.xz - body.Position.xz;
            float d = math.length(delta);
            if (d <= near) return;
            float step = math.min(d, pace * Dt);
            if (!ground.Walk(ref body.Position, delta / d, step, CharacterScale.MaxClimb)) return;
            body.Moving = true;
            body.Stride += step * 3.6f;
            if (t < 0) body.Heading = math.atan2(delta.x, delta.y);
        }

        /// <summary>Anda pela faixa em pedaços curtos e fere quem alcança; se um bloco o para, ganha o estado da ficha.</summary>
        void Advance(ref CombatBlob db, ref StrikeBlob s, in Fighter f, int me, ref CombatBody body, ref Casting cast, ref DynamicBuffer<ActiveState> states, ref CombatGround ground)
        {
            float left = math.min(s.Advance * Dt, s.Length - cast.Gone);
            bool bumped = false;
            while (left > 1e-4f && !bumped)
            {
                float step = math.min(0.4f, left);
                left -= step;
                bumped = !ground.Walk(ref body.Position, cast.Dir, step, 1);
                if (!bumped) { cast.Gone += step; body.Stride += step * 3.6f; body.Moving = true; }
            }
            // A mesma faixa que se desenhou: dela, só o trecho por onde ele já passou.
            StrikeArea area = StrikeArea.Of(s, cast.At, cast.Dir);
            float reach = area.Reach;
            int2 lo = CombatIndex.CellOf(area.At - reach), hi = CombatIndex.CellOf(area.At + reach);
            for (int z = lo.y; z <= hi.y; z++)
            for (int x = lo.x; x <= hi.x; x++)
            {
                if (!Grid.TryGetFirstValue(new int2(x, z), out int j, out var it)) continue;
                do
                {
                    CombatContact c = Contacts[j];
                    if (c.Id == f.Id || !c.Up || !area.Contains(c.Position)) continue;
                    if (math.dot(c.Position.xz - cast.At.xz, cast.Dir) > cast.Gone + body.Radius + c.Radius) continue;
                    if (Has(cast.Struck, c.Id) || cast.Struck.Length >= cast.Struck.Capacity) continue;
                    if (!StrikeResolve.Touches(ref db, ref s, f.Side, c, ref ground, body.Position)) continue;
                    cast.Struck.Add(c.Id);
                    Hits.Enqueue(new CombatHit { Stage = 1, Target = j, TargetId = c.Id, Source = me, SourceId = f.Id, Strike = cast.Strike, Weight = 1f, From = cast.At.xz, Dir = cast.Dir });
                } while (Grid.TryGetNextValue(out j, ref it));
            }
            if (!bumped && cast.Gone < s.Length - 1e-3f) return;
            if (bumped && s.BumpState != SheetIds.None)
                StatesJob.AddState(states, s.BumpState, Now + (s.BumpSeconds > 0f ? s.BumpSeconds : db.States[s.BumpState].Seconds), f.Id);
            cast.Strike = SheetIds.None;
            cast.Advancing = false;
        }

        static bool Has(in FixedList64Bytes<int> list, int id)
        {
            for (int i = 0; i < list.Length; i++) if (list[i] == id) return true;
            return false;
        }

        void Resolve(ref CombatBlob db, ref StrikeBlob s, in Fighter f, int me, in CombatBody body, in Casting cast, in DynamicBuffer<GroundMark> marks, ref CombatGround ground)
        {
            switch (s.Shape)
            {
                case ShapeKind.Self:
                    Hits.Enqueue(new CombatHit { Stage = 1, Target = me, TargetId = f.Id, Source = me, SourceId = f.Id, Strike = cast.Strike, Weight = 1f, From = body.Position.xz });
                    StrikeResolve.Leave(ref db, ref s, cast.Strike, body.Position, cast.Dir, f.Id, f.Side, 0, Notes);
                    return;
                case ShapeKind.Melee:
                {
                    if (!Index.TryGetValue(cast.Target, out int t) || !Contacts[t].Up) return;
                    CombatContact c = Contacts[t];
                    if (Far(body, db.Fighters[f.Sheet].Shape, c) > s.Length + c.Radius || !StrikeResolve.Touches(ref db, ref s, f.Side, c, ref ground, body.Position)) return;
                    Hits.Enqueue(new CombatHit { Stage = 1, Target = t, TargetId = c.Id, Source = me, SourceId = f.Id, Strike = cast.Strike, Weight = 1f, From = body.Position.xz, Dir = cast.Dir });
                    StrikeResolve.Leave(ref db, ref s, cast.Strike, c.Position, cast.Dir, f.Id, f.Side, 0, Notes);
                    return;
                }
                case ShapeKind.Projectile:
                    Notes.Enqueue(new CombatNote { Kind = CombatNoteKind.Shoot, Source = f.Id, Strike = cast.Strike, Side = f.Side, At = body.Position, To = cast.At, Numbers = Contacts[me].Numbers });
                    return;
            }
            for (int k = 0; k < math.max(1, marks.Length); k++)
            {
                float3 at = marks.Length > 0 ? marks[k].Centre : cast.At;
                StrikeArea area = StrikeArea.Of(s, at, cast.Dir);
                float3 eyes = s.Shape == ShapeKind.Circle ? area.At : body.Position;
                StrikeResolve.Hit(ref db, ref s, cast.Strike, Contacts, Grid, ref ground, area, eyes, f.Id, me, f.Side, (byte)k, Hits);
                StrikeResolve.Leave(ref db, ref s, cast.Strike, area.At, cast.Dir, f.Id, f.Side, (byte)k, Notes);
            }
        }

        static void SetCooldown(ref DynamicBuffer<Cooldown> all, ushort strike, double at)
        {
            for (int i = 0; i < all.Length; i++) if (all[i].Strike == strike) { all[i] = new Cooldown { Strike = strike, ReadyAt = at }; return; }
            all.Add(new Cooldown { Strike = strike, ReadyAt = at });
        }
    }

    /// <summary>
    /// A soma dos acertos, em sequência e em ordem de id. Só aqui e na conta única a vida cai por causa de
    /// golpe. Quem já morreu neste quadro não bate nem apanha mais.
    /// </summary>
    [BurstCompile]
    struct ApplyJob : IJob
    {
        [ReadOnly] public BlobAssetReference<CombatBlob> Db;
        public NativeList<CombatContact> Contacts;
        public NativeQueue<CombatHit> Queue;
        public NativeList<CombatHit> Hits;
        [ReadOnly] public NativeList<Projectile> Shots;
        /// <summary>Quantas pessoas uma área já pegou (só cresce; a conta da luta lê).</summary>
        public NativeReference<int> AreaHits;
        public BufferLookup<ActiveState> States;
        public BufferLookup<PersonState> Persons;
        public Entity World;
        public ComponentLookup<Vitals> Vitals;
        public ComponentLookup<CombatBody> Bodies;
        public ComponentLookup<CombatIntent> Intents;
        [ReadOnly] public VoxelReader.JobView Terrain;
        public bool Flat;
        public double Now;

        public void Execute()
        {
            ref CombatBlob db = ref Db.Value;
            DynamicBuffer<PersonState> persons = Persons[World];
            Hits.Clear();
            while (Queue.TryDequeue(out CombatHit h)) Hits.Add(h);
            Hits.Sort(new HitOrder());
            var ground = new CombatGround { Flat = Flat, World = Flat ? default : Terrain.Open() };
            var steps = new NativeList<Hearth.Village.NavStep>(16, Allocator.Temp);
            var none = new NativeArray<int3>(0, Allocator.Temp);
            var hand = new Blow { Weight = 1f };
            for (int i = 0; i < Hits.Length; i++)
            {
                CombatHit h = Hits[i];
                CombatContact target = Contacts[h.Target];
                if (!target.Up || (h.Source >= 0 && !Contacts[h.Source].Up)) continue;
                CombatNumbers who = h.Source >= 0 ? Contacts[h.Source].Numbers : Shots[-1 - h.Source].Numbers;
                target.Struck = true;
                target.StruckBy = h.SourceId;
                target.StruckByIndex = h.Source;
                if (h.Strike == SheetIds.None)
                {
                    hand.Weight = h.Weight;
                    target.Health -= CombatMath.Resolve(who, target.Numbers, hand).Points;
                    Contacts[h.Target] = target;
                    continue;
                }
                if (target.Person && db.Strikes[h.Strike].HasArea) AreaHits.Value++;
                BlobSpan effects = db.Strikes[h.Strike].Effects;
                for (int k = 0; k < effects.Count && target.Up; k++)
                {
                    EffectBlob e = db.Effects[effects.Start + k];
                    switch (e.Kind)
                    {
                        case EffectKind.Damage:
                        {
                            BlowResult r = CombatMath.Resolve(who, target.Numbers, Blow.Of(e, h.Weight));
                            if (target.Person) target.Health = CombatMath.PersonAfter(target.Health, r.Share, e.FallsAt, e.Share > 0f, out target.Fell);
                            else target.Health -= r.Points;
                            break;
                        }
                        case EffectKind.State:
                            StatesJob.AddState(target, e.Ref, Now + (e.Seconds > 0f ? e.Seconds : db.States[e.Ref].Seconds), h.SourceId, States, persons);
                            break;
                        case EffectKind.Push:
                        {
                            float2 dir = math.normalizesafe(target.Position.xz - h.From, h.Dir);
                            // Numa faixa, para a frente dela.
                            if (db.Strikes[h.Strike].Shape == ShapeKind.Line) dir = h.Dir;
                            int3 from = CombatGround.Feet(target.Position), to = ground.Shove(from, dir, (int)math.round(e.Blocks), ref steps, none);
                            if (to.Equals(from)) break;
                            target.Position = CombatGround.Centre(to);
                            target.Moved = true;
                            break;
                        }
                    }
                }
                Contacts[h.Target] = target;
            }
            // De volta aos lutadores de ficha (os aldeões, na thread principal).
            for (int i = 0; i < Contacts.Length; i++)
            {
                CombatContact c = Contacts[i];
                if (c.Person) continue;
                Vitals v = Vitals[c.Entity];
                if (v.Health != c.Health) { v.Health = math.max(0f, c.Health); Vitals[c.Entity] = v; }
                if (c.Moved)
                {
                    CombatBody b = Bodies[c.Entity];
                    b.Position = c.Position;
                    Bodies[c.Entity] = b;
                }
                if (c.Struck)
                {
                    CombatIntent it = Intents[c.Entity];
                    // Apanhou: a decisão acorda neste quadro.
                    it.Wake |= it.HurtBy != c.StruckBy || Now - it.HurtAt > 0.5;
                    it.HurtBy = c.StruckBy;
                    it.HurtAt = Now;
                    Intents[c.Entity] = it;
                }
            }
        }
    }

    /// <summary>
    /// A fase e a escolha do próximo golpe, depois do dano. O alvo é revisto 5 vezes por segundo, e na hora
    /// quando algo acorda a decisão.
    /// </summary>
    [BurstCompile]
    partial struct ChooseJob : IJobEntity
    {
        const float LookEvery = 0.2f;
        /// <summary>De quanto em quanto tempo quem persegue um aldeão o faz correr de novo.</summary>
        const float AimEvery = 1f;

        [ReadOnly] public BlobAssetReference<CombatBlob> Db;
        [ReadOnly] public NativeArray<CombatContact> Contacts;
        [ReadOnly] public NativeParallelHashMap<int, int> Index;
        [ReadOnly] public NativeParallelMultiHashMap<int2, int> Grid;
        [ReadOnly] public DangerField Danger;
        [ReadOnly] public VoxelReader.JobView Terrain;
        public bool Flat, Free;
        public NativeQueue<CombatNote>.ParallelWriter Notes;
        public double Now;

        void Execute(ref Fighter f, in Vitals v, in CombatBody body, ref CombatIntent intent, ref Casting cast, in DynamicBuffer<ActiveState> states, in DynamicBuffer<Cooldown> cooldowns, ref DynamicBuffer<GroundMark> marks)
        {
            if (v.Health <= 0f) return;
            ref CombatBlob db = ref Db.Value;
            ref FighterBlob sheet = ref db.Fighters[f.Sheet];

            for (int i = 0; i < sheet.Phases.Count; i++)
            {
                PhaseBlob p = db.Phases[sheet.Phases.Start + i];
                int bit = 1 << i;
                if (v.Share > p.HealthAt) { if (!p.Once) f.PhasesDone &= (byte)~bit; continue; }
                if ((f.PhasesDone & bit) != 0) continue;
                f.PhasesDone |= (byte)bit;
                f.Phase = (byte)(i + 1);
                f.CooldownTimes = p.CooldownTimes;
                if (p.Uses != SheetIds.None) { intent.Ordered = p.Uses; intent.OrderedAt = false; }
                Notes.Enqueue(new CombatNote { Kind = CombatNoteKind.Phase, Source = f.Id, Ref = (ushort)i, Strike = f.Sheet, At = body.Position });
            }

            bool danger = Danger.Areas.Length > 0 && Danger.Inside(body.Position, f.Side, ref db) >= 0;
            if (danger && !intent.InDanger) intent.Wake = true;
            intent.InDanger = danger;

            for (int i = 0; i < states.Length; i++) if (db.States[states[i].State].Stops) return;
            if (body.Posture == CombatPosture.Fallen) return;
            var ground = new CombatGround { Flat = Flat };
            bool opened = Flat;

            int t = intent.Target != 0 && Index.TryGetValue(intent.Target, out int found) && Contacts[found].Up ? found : -1;
            if (intent.Target != 0 && t < 0) { intent.Target = 0; intent.Wake = true; } // caiu ou sumiu
            if (sheet.Brain == BrainKind.Territory && (intent.Wake || Now >= intent.NextLook))
            {
                Open(ref ground, ref opened);
                t = Look(ref db, ref sheet, f, body, intent, ref ground);
                intent.Target = t >= 0 ? Contacts[t].Id : 0;
                intent.NextLook = Now + LookEvery;
            }
            intent.Wake = false;
            if (t >= 0 && Contacts[t].Person && (Contacts[t].Id != intent.AimedAt || Now >= intent.NextAim))
            {
                // Mirou alguém da vila: ele foge ou chama a guarda antes do primeiro golpe.
                intent.AimedAt = Contacts[t].Id;
                intent.NextAim = Now + AimEvery;
                Notes.Enqueue(new CombatNote { Kind = CombatNoteKind.Aimed, Source = f.Id, Strike = SheetIds.None, At = body.Position, Target = t });
            }

            if (cast.Active) return;
            if (intent.Ordered != SheetIds.None)
            {
                ushort ordered = intent.Ordered;
                intent.Ordered = SheetIds.None;
                float3 at = intent.OrderedAt ? intent.OrderPoint : t >= 0 ? Contacts[t].Position : body.Position + new float3(math.sin(body.Heading), 0f, math.cos(body.Heading)) * math.max(1f, db.Strikes[ordered].To * 0.5f);
                Begin(ref db, ordered, f, body, t, at, ref cast, ref marks, ref ground, ref opened);
                return;
            }
            if (t < 0) return;
            float d = CombatBodies.Reach(body.Position, body.Heading, sheet.Shape, Contacts[t].Position, Contacts[t].Heading, Contacts[t].Shape) - Contacts[t].Radius;
            int best = -1, ties = 0;
            byte highest = 0;
            for (int pass = 0; pass < 2; pass++)
            {
                int seen = 0, pick = pass == 0 || ties <= 1 ? 0 : (int)(CombatRolls.Roll(ref cast.Rolls, f.Id, 0xE5C0u) % (uint)ties);
                for (int l = 0; l < 4; l++)
                {
                    BlobSpan span = l == 0 ? sheet.Strikes : f.Layer(l - 1) != SheetIds.None ? db.Layers[f.Layer(l - 1)].Strikes : default;
                    for (int k = 0; k < span.Count; k++)
                    {
                        ushort strike = db.StrikeLists[span.Start + k];
                        ref StrikeBlob s = ref db.Strikes[strike];
                        if (s.Continuous || (!Free && (d < s.From || d > s.To || !Ready(cooldowns, strike)))) continue;
                        if (pass == 0)
                        {
                            if (ties > 0 && s.Priority < highest) continue;
                            if (s.WallProtects && s.Shape != ShapeKind.Self) { Open(ref ground, ref opened); if (!ground.Sees(body.Position, Contacts[t].Position)) continue; }
                            if (ties == 0 || s.Priority > highest) { highest = s.Priority; ties = 0; }
                            ties++;
                            continue;
                        }
                        if (s.Priority != highest) continue;
                        if (s.WallProtects && s.Shape != ShapeKind.Self) { Open(ref ground, ref opened); if (!ground.Sees(body.Position, Contacts[t].Position)) continue; }
                        if (seen++ == pick) best = strike;
                    }
                }
                if (ties == 0) return;
            }
            if (best >= 0) Begin(ref db, (ushort)best, f, body, t, Contacts[t].Position, ref cast, ref marks, ref ground, ref opened);
        }

        void Open(ref CombatGround ground, ref bool opened) { if (opened) return; ground.World = Terrain.Open(); opened = true; }

        bool Ready(in DynamicBuffer<Cooldown> all, ushort strike)
        {
            for (int i = 0; i < all.Length; i++) if (all[i].Strike == strike) return Now >= all[i].ReadyAt;
            return true;
        }

        /// <summary>O território: quem o feriu, se ainda está na área dele; senão, o inimigo mais perto que
        /// chegou perto do lugar dele. O alvo de agora fica enquanto não passar do limite da perseguição.</summary>
        int Look(ref CombatBlob db, ref FighterBlob sheet, in Fighter f, in CombatBody body, in CombatIntent intent, ref CombatGround ground)
        {
            // Com alguém encostado nele, não larga para ir atrás de quem atira de longe.
            bool busy = intent.Target != 0 && Index.TryGetValue(intent.Target, out int close) && Contacts[close].Up
                && CombatBodies.Reach(body.Position, body.Heading, sheet.Shape, Contacts[close].Position, Contacts[close].Heading, Contacts[close].Shape) <= 2.6f;
            if (!busy && intent.HurtBy != 0 && Now - intent.HurtAt < 10.0 && Index.TryGetValue(intent.HurtBy, out int by) && Contacts[by].Up && math.distance(Contacts[by].Position, body.Home) <= sheet.ChaseTo) return by;
            int best = -1;
            float nearest = float.MaxValue;
            int2 lo = CombatIndex.CellOf(body.Position - sheet.ChaseTo), hi = CombatIndex.CellOf(body.Position + sheet.ChaseTo);
            for (int z = lo.y; z <= hi.y; z++)
            for (int x = lo.x; x <= hi.x; x++)
            {
                if (!Grid.TryGetFirstValue(new int2(x, z), out int j, out var it)) continue;
                do
                {
                    CombatContact c = Contacts[j];
                    if (!c.Up || c.Id == f.Id || !db.Hostile(f.Side, c.Side)) continue;
                    float home = math.distance(c.Position, body.Home);
                    bool now = c.Id == intent.Target;
                    if (now ? home > sheet.ChaseTo : home > sheet.TerritoryRadius) continue;
                    float d = math.distance(c.Position, body.Position) - (now ? 1.5f : 0f) - 3f * c.Threat; // quem já é o alvo leva vantagem: não troca à toa
                    if (d > nearest || (d == nearest && c.Id > Contacts[best].Id)) continue;
                    if (!now && !ground.Sees(body.Position, c.Position)) continue;
                    nearest = d;
                    best = j;
                } while (Grid.TryGetNextValue(out j, ref it));
            }
            return best;
        }

        /// <summary>Começa um golpe: o alvo, o lugar e o rumo ficam fixos aqui. Sem aviso, acerta no próximo passo.</summary>
        void Begin(ref CombatBlob db, ushort strike, in Fighter f, in CombatBody body, int t, float3 at, ref Casting cast, ref DynamicBuffer<GroundMark> marks, ref CombatGround ground, ref bool opened)
        {
            ref StrikeBlob s = ref db.Strikes[strike];
            float2 ahead = new float2(math.sin(body.Heading), math.cos(body.Heading));
            cast.Strike = strike;
            cast.Target = t >= 0 ? Contacts[t].Id : 0;
            cast.Dir = math.normalizesafe(at.xz - body.Position.xz, ahead);
            at.y = math.floor(at.y + 0.01f);
            cast.At = s.Centre == ShapeCentre.Self && s.Shape != ShapeKind.Projectile ? body.Position : at;
            cast.Starts = Now;
            cast.Ends = Now + s.Warn;
            cast.Advancing = false;
            cast.Gone = 0f;
            marks.Clear();
            if (s.Shape != ShapeKind.Circle || (s.Count <= 1 && s.Centre != ShapeCentre.Targets)) return;
            // Várias áreas: uma em cada alvo mais perto do ponto; as que sobram, em volta dele, pelo hash.
            var used = new FixedList64Bytes<int>();
            float reach = math.max(s.Spread, s.To);
            for (int k = 0; k < s.Count; k++)
            {
                int best = -1;
                float nearest = reach;
                if (s.Centre == ShapeCentre.Targets)
                {
                    int2 lo = CombatIndex.CellOf(at - reach), hi = CombatIndex.CellOf(at + reach);
                    for (int z = lo.y; z <= hi.y; z++)
                    for (int x = lo.x; x <= hi.x; x++)
                    {
                        if (!Grid.TryGetFirstValue(new int2(x, z), out int j, out var it)) continue;
                        do
                        {
                            CombatContact c = Contacts[j];
                            float d = math.distance(c.Position.xz, at.xz);
                            if (!c.Up || !db.Hostile(f.Side, c.Side) || d > nearest || (d == nearest && best >= 0 && c.Id > Contacts[best].Id) || Contains(used, c.Id)) continue;
                            nearest = d;
                            best = j;
                        } while (Grid.TryGetNextValue(out j, ref it));
                    }
                }
                float3 centre;
                if (best >= 0)
                {
                    used.Add(Contacts[best].Id);
                    centre = Contacts[best].Position;
                    centre.y = math.floor(centre.y + 0.01f);
                }
                else
                {
                    float2 off = CombatRolls.Direction(CombatRolls.Roll(ref cast.Rolls, f.Id, 0x3A6Au)) * s.Spread * math.sqrt(CombatRolls.Unit(CombatRolls.Roll(ref cast.Rolls, f.Id, 0x3A6Bu)));
                    var column = (int2)math.floor(at.xz + off);
                    Open(ref ground, ref opened);
                    centre = ground.Stand(column, (int)at.y, 6, out int3 feet) ? CombatGround.Centre(feet) : new float3(column.x + 0.5f, at.y, column.y + 0.5f);
                }
                marks.Add(new GroundMark { Centre = centre });
            }
        }

        static bool Contains(in FixedList64Bytes<int> list, int id)
        {
            for (int i = 0; i < list.Length; i++) if (list[i] == id) return true;
            return false;
        }
    }

    /// <summary>Uma leva de perguntas ao campo de perigo, em ordem de id (a saída reserva a célula).</summary>
    [BurstCompile]
    struct AskJob : IJob
    {
        [ReadOnly] public BlobAssetReference<CombatBlob> Db;
        public DangerField Danger;
        [ReadOnly] public VoxelReader.JobView Terrain;
        public bool Flat;
        public NativeArray<CombatContact> Who;
        public NativeArray<DangerAnswer> Answers;
        [ReadOnly] public NativeHashSet<int3> Taken;
        public double Now;

        public void Execute()
        {
            var ground = new CombatGround { Flat = Flat, World = Flat ? default : Terrain.Open() };
            for (int i = 0; i < Who.Length; i++) Answers[i] = Danger.Ask(ref ground, Who[i].Position, Who[i].Side, Who[i].Id, Now, ref Db.Value, Taken);
        }
    }
}
