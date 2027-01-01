using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// H4-4 no jogo: o dia do pântano (a mancha cresce 1 a cada 2 dias ou encolhe 2 por dia, a bruxa
    /// foge, a lavoura na mancha morre, as raízes rebrotam), as áreas carregadas postas em dia com a
    /// mancha (o gerador a desenha; aqui só se troca o que mudou e ninguém construiu), as plantas que
    /// voltam, os marcos, a terra curada, a febre do brejo, e as criaturas com corpo onde há gente.
    /// </summary>
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    public partial class SwampSystem : SystemBase
    {
        readonly List<(Entity E, float3 At, bool InSwamp, bool InBlight, Profession Job, bool Down, bool Iron, bool Fighter)> _people
            = new List<(Entity, float3, bool, bool, Profession, bool, bool, bool)>();
        readonly Queue<int3> _sync = new Queue<int3>();
        readonly HashSet<int3> _queued = new HashSet<int3>();
        /// <summary>Pedaços que pedem a geração inteira de qualquer jeito (a palafita mudou de beira).</summary>
        readonly HashSet<int3> _forceFull = new HashSet<int3>();
        SwampSite _applied;
        bool _appliedSet, _started, _creaturesPlaced;
        ulong _seed;
        double _nextSecond = double.MinValue, _lastHour = double.NaN, _nextFauna, _cutters;
        int _night = int.MinValue;
        Random _random = new Random(0x5A3Fu);
        /// <summary>Quanto o último quadro custou (ms), e o último pedaço posto em dia (ms): os testes leem.</summary>
        public static double LastMs, LastSyncMs;
        public static int SyncedSubchunks;
        static bool s_forget;

        /// <summary>Depois de carregar um save: tudo o que está carregado é posto em dia de novo.</summary>
        public static void Forget() => s_forget = true;

        protected override void OnCreate()
        {
            RequireForUpdate<VoxelWorldState>();
            RequireForUpdate<VoxelWorldConfig>();
            RequireForUpdate<WorldMapData>();
            RequireForUpdate<ColonyClock>();
        }

        protected override void OnUpdate()
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            EntityManager em = EntityManager;
            ulong seed = SystemAPI.GetSingleton<VoxelWorldConfig>().Seed;
            if (!_started || seed != _seed || s_forget)
            {
                _started = true;
                _seed = seed;
                s_forget = false;
                _appliedSet = false;
                _creaturesPlaced = false;
                _sync.Clear();
                _queued.Clear();
                _forceFull.Clear();
                _nextSecond = double.MinValue;
                _lastHour = double.NaN;
                _night = int.MinValue;
            }
            WorldMap map = SystemAPI.GetSingleton<WorldMapData>().Map;
            if (!map.Swamp.Exists) { LastMs = 0; return; }
            Entity colony = Colony.Ensure(em);
            float dt = em.GetComponentData<ColonyClock>(colony).DeltaTime(SystemAPI.Time.DeltaTime);
            WorldTime time = em.GetComponentData<WorldTime>(colony);
            double now = time.Seconds;
            Swamps.Place(em, now);
            if (!_creaturesPlaced) { _creaturesPlaced = true; SwampCreatures.Place(em, map, TerrainGenerator.SeedOffset(seed)); }
            VoxelReader w = VoxelReader.Create(em);
            if (dt > 0f && now >= _nextSecond)
            {
                double since = double.IsNaN(_lastHour) ? 0 : now - _lastHour;
                _lastHour = now;
                _nextSecond = now + 1.0;
                Snapshot(em, Swamps.Map(em), ref w);
                Markers(em);
                Daily(em, now);
                Seconds(em, ref w, now, (float)since, time.IsNight);
            }
            // O mapa em dia com o estado; o que mudou, posto em dia nas áreas carregadas (aos poucos).
            Swamps.Apply(em);
            map = SystemAPI.GetSingleton<WorldMapData>().Map;
            Resync(em, map.Swamp);
            if (dt > 0f)
            {
                Snapshot(em, map, ref w);
                Creatures(em, map, ref w, dt, now, time.IsNight);
            }
            LastMs = clock.Elapsed.TotalMilliseconds;
        }

        void Snapshot(EntityManager em, in WorldMap map, ref VoxelReader w)
        {
            _people.Clear();
            float2 seedOffset = TerrainGenerator.SeedOffset(_seed);
            using var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerBody));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in all)
            {
                Villager who = em.GetComponentData<Villager>(v);
                if (who.IsTrader || em.HasComponent<Travelling>(v) || em.HasComponent<Captive>(v)) continue;
                float3 at = em.GetComponentData<VillagerBody>(v).Position;
                _people.Add((v, at, Swamp.InSwamp(map.Swamp, at.xz, seedOffset), Swamp.Blighted(map.Swamp, at.xz), who.Profession,
                    em.HasComponent<KnockedOut>(v), who.IronSword, Professions.Fights(who.Profession) || Militia.Fights(em, v)));
            }
        }

        // ------------------------------------------------------------------ marcos

        /// <summary>Marco de contenção pronto: guarda o raio da mancha de agora (segura dali para a frente).</summary>
        static void Markers(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(MechanicalPart));
            using var all = q.ToEntityArray(Allocator.Temp);
            float radius = Swamps.Of(em).Radius;
            foreach (Entity e in all)
            {
                if (em.GetComponentData<MechanicalPart>(e).Kind != PartKind.ContainmentMarker || em.HasComponent<ContainmentHold>(e)) continue;
                if (!MechanicsSystem.IsBuilt(em, e)) continue;
                em.AddComponentData(e, new ContainmentHold { Radius = radius });
            }
        }

        // ------------------------------------------------------------------ o dia

        void Daily(EntityManager em, double now)
        {
            SwampState s = Swamps.Of(em);
            int day = (int)(now / WorldTime.DayLength) + 1;
            if (s.LastDay == 0) { s.LastDay = day; Swamps.Set(em, s); return; }
            while (s.LastDay < day)
            {
                s.LastDay++;
                Swamps.Set(em, s);
                Swamps.Day(em, now);
                s = Swamps.Of(em);
                Witch(em, ref s);
                Regrowth(em, ref s, now);
                Swamps.Set(em, s);
                Swamps.Apply(em);
                CropsDie(em);
            }
        }

        /// <summary>A mancha a 20 blocos da palafita: a bruxa se muda para a beira oposta (se lá está a salvo).</summary>
        static void Witch(EntityManager em, ref SwampState s)
        {
            SwampSite site = Swamps.Site(em);
            if (s.HeartDead && !s.StockSet) { s.StockSet = true; s.FungusStock = SwampRules.WitchStock; s.WeedStock = SwampRules.WitchStock; }
            float here = math.distance((float2)(s.WitchAt == 0 ? site.HutA : site.HutB), site.HeartCentre) - s.Radius;
            float there = math.distance((float2)(s.WitchAt == 0 ? site.HutB : site.HutA), site.HeartCentre) - s.Radius;
            if (here >= SwampRules.WitchFlee || there < SwampRules.WitchFlee) return;
            s.WitchAt = (byte)(1 - s.WitchAt);
            s.WitchMoved = true;
            ColonyLog.Post(em, $"{Swamps.WitchName(s.WitchLook)} deixou a palafita: a mancha chegou perto. Mudou-se para a beira oposta do pântano, e os preços dobraram.",
                MessageKind.Danger, new int3(s.WitchAt == 0 ? site.HutA.x : site.HutB.x, s.WitchAt == 0 ? site.HutABase : site.HutBBase, s.WitchAt == 0 ? site.HutA.y : site.HutB.y));
        }

        /// <summary>As raízes cortadas com o coração vivo rebrotam em 10 dias; lagarto, sapo e aranha voltam devagar.</summary>
        static void Regrowth(EntityManager em, ref SwampState s, double now)
        {
            if (!s.HeartDead)
            {
                DynamicBuffer<SwampRoot> roots = Swamps.Roots(em);
                for (int i = 0; i < roots.Length; i++)
                {
                    if (!roots[i].Cut || now < roots[i].RegrowAt) continue;
                    SwampRoot r = roots[i];
                    r.Cut = false;
                    r.Work = 0f;
                    roots[i] = r;
                    Swamps.CutBlocks(em, r.Index, false);
                    roots = Swamps.Roots(em);
                    ColonyLog.Post(em, $"A raiz {r.Index + 1} da corrupção rebrotou.", MessageKind.Danger, Swamp.RootFoot(Swamps.Site(em), r.Index));
                }
            }
            uint h = math.hash(new int2(s.LastDay, 0x5EED));
            int origin = SwampCreatureRules.LizardsMin + (int)(math.hash(new float3(Swamps.Site(em).Centre, Swamps.Site(em).Radius)) % (uint)(SwampCreatureRules.LizardsMax - SwampCreatureRules.LizardsMin + 1));
            if (s.LastDay % (int)SwampCreatureRules.RegrowDays == 0)
            {
                if (s.Lizards < origin) s.Lizards++;
                if (s.Frogs < origin) s.Frogs++;
            }
            DynamicBuffer<SpiderNest> nests = SwampCreatures.Nests(em);
            for (int i = 0; i < nests.Length; i++)
            {
                SpiderNest n = nests[i];
                if (n.Destroyed || n.Spiders >= n.Origin || now < n.NextSpider) continue;
                n.Spiders++;
                n.NextSpider = now + SwampCreatureRules.SpiderRegrowDays * WorldTime.DayLength;
                nests[i] = n;
            }
            _ = h;
        }

        /// <summary>A lavoura dentro da mancha morre (o canteiro fica arado, sem planta).</summary>
        static void CropsDie(EntityManager em)
        {
            SwampSite site = Swamps.Site(em);
            using var q = em.CreateEntityQuery(typeof(Field), typeof(FieldCell));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity f in all)
            {
                Field field = em.GetComponentData<Field>(f);
                DynamicBuffer<FieldCell> cells = em.GetBuffer<FieldCell>(f);
                int dead = 0;
                for (int i = 0; i < cells.Length; i++)
                {
                    FieldCell c = cells[i];
                    if (c.Stage != CropStage.Growing && c.Stage != CropStage.Ripe) continue;
                    int3 g = field.Ground(i);
                    if (!Swamp.Blighted(site, new float2(g.x + 0.5f, g.z + 0.5f))) continue;
                    c.Stage = CropStage.Tilled;
                    c.Growth = 0f;
                    cells[i] = c;
                    dead++;
                }
                if (dead > 0) ColonyLog.Post(em, $"A mancha matou a lavoura ({dead} blocos).", MessageKind.Danger, field.Min);
            }
        }

        // ------------------------------------------------------------------ a cada segundo

        void Seconds(EntityManager em, ref VoxelReader w, double now, float since, bool night)
        {
            SwampState s = Swamps.Of(em);
            SwampSite site = Swamps.Site(em);
            if (!s.Found)
                foreach (var p in _people)
                    if (p.InSwamp)
                    {
                        s.Found = true;
                        Swamps.Set(em, s);
                        ColonyLog.Post(em, "Acharam um pântano. Uma mancha escura sai do meio dele, e há uma palafita na beira.", MessageKind.Goal, Swamp.HutDoor(site));
                        break;
                    }
            // As raízes que alguém viu ficam conhecidas.
            DynamicBuffer<SwampRoot> roots = Swamps.Roots(em);
            for (int i = 0; i < roots.Length; i++)
            {
                if (roots[i].Seen || roots[i].Index >= site.Roots.Length) continue;
                float2 at = (float2)site.Roots[roots[i].Index] + 1f;
                foreach (var p in _people)
                    if (math.distance(p.At.xz, at) <= SwampRules.RootSeen)
                    {
                        SwampRoot r = roots[i];
                        r.Seen = true;
                        roots[i] = r;
                        ColonyLog.Post(em, $"Acharam uma raiz da corrupção ({r.Index + 1}).", MessageKind.Goal, Swamp.RootFoot(site, r.Index));
                        break;
                    }
            }
            // A terra curada pelo Druida volta à mancha no prazo.
            DynamicBuffer<SwampHeal> heals = Swamps.Heals(em);
            for (int i = heals.Length - 1; i >= 0; i--) if (now >= heals[i].Until) heals.RemoveAt(i);
            Regrow(em, ref w, now);
            Fever(em, ref w, now, since, night);
        }

        /// <summary>A planta colhida volta (o fungo e a erva-de-bruxa só com o coração vivo e dentro da mancha).</summary>
        void Regrow(EntityManager em, ref VoxelReader w, double now)
        {
            DynamicBuffer<SwampRegrow> back = Swamps.Regrows(em);
            SwampState s = Swamps.Of(em);
            SwampSite site = Swamps.Site(em);
            DynamicBuffer<VoxelEditRequest> edits = em.GetBuffer<VoxelEditRequest>(SystemAPI.GetSingletonEntity<VoxelWorldState>());
            for (int i = back.Length - 1; i >= 0; i--)
            {
                SwampRegrow r = back[i];
                if (now < r.Back || !w.IsLoaded(r.Cell)) continue;
                bool corrupt = r.Block == BlockIds.ToxicFungus || r.Block == BlockIds.WitchWeed;
                bool grows = !corrupt || (!s.HeartDead && Swamp.Blighted(site, ((float3)r.Cell).xz + 0.5f));
                if (grows && w.Block(r.Cell) == BlockIds.Air && w.IsSolid(r.Cell - new int3(0, 1, 0)))
                    edits.Add(new VoxelEditRequest { Voxel = r.Cell, Block = r.Block });
                back.RemoveAt(i);
            }
        }

        /// <summary>Febre do brejo: no pântano, da noite ao amanhecer, ao relento e longe do incenso: 2% por hora.</summary>
        void Fever(EntityManager em, ref VoxelReader w, double now, float since, bool night)
        {
            if (!night || since <= 0f) return;
            float hours = since / (WorldTime.DayLength / 24f);
            float chance = 1f - math.pow(1f - SwampRules.BogFeverPerHour, hours);
            int day = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Day;
            foreach (var p in _people)
            {
                if (!p.InSwamp || p.Down || em.HasComponent<Illness>(p.E) || Colds.IsImmune(em, p.E, now)) continue;
                int3 feet = (int3)math.floor(p.At + new float3(0f, 0.01f, 0f));
                if (w.IsLoaded(feet) && Nav.IsSheltered(ref w, feet)) continue;
                if (Incense.Near(em, p.At, now)) continue;
                if (_random.NextFloat() >= chance) continue;
                em.AddComponentData(p.E, Colds.Fever(day));
                Alerts.Warn(em, $"{em.GetComponentData<Villager>(p.E).Name} pegou a febre do brejo (de noite, ao relento, no pântano).", null, p.E);
            }
        }

        // ------------------------------------------------------------------ as áreas carregadas em dia

        /// <summary>
        /// O que o gerador desenha mudou (raio, marcos, terra curada, coração, palafita): os pedaços
        /// carregados onde alguma coluna mudou de lado entram na fila e são postos em dia aos poucos.
        /// </summary>
        void Resync(EntityManager em, in SwampSite site)
        {
            VoxelWorldState world = SystemAPI.GetSingleton<VoxelWorldState>();
            VoxelWorldConfig config = SystemAPI.GetSingleton<VoxelWorldConfig>();
            int3 size = config.SubchunkSize;
            if (!_appliedSet || !SameDrawing(_applied, site))
            {
                SwampSite before = _appliedSet ? _applied : default;
                bool all = !_appliedSet;
                _applied = site;
                _appliedSet = true;
                float reach = math.max(before.Blight, site.Blight) + SwampRules.HoldReach + 4f;
                float2 lo = site.HeartCentre - reach, hi = site.HeartCentre + reach;
                // A palafita também (a bruxa mudou de beira).
                lo = math.min(lo, math.min((float2)site.HutA, (float2)site.HutB) - 8f);
                hi = math.max(hi, math.max((float2)site.HutA, (float2)site.HutB) + 8f);
                // H4-7: a semente (e a de antes), o coração que se mudou (o lugar velho e o novo), a madeira morta.
                bool moved = !all && Surge.StructuresChanged(before, site);
                if (all) Surge.Bounds(site, site, ref lo, ref hi); else Surge.Bounds(before, site, ref lo, ref hi);
                using var keys = world.LoadedSubchunks.GetKeyArray(Allocator.Temp);
                foreach (int3 c in keys)
                {
                    float2 o = (float2)(c.xz * size.xz);
                    if (o.x > hi.x || o.y > hi.y || o.x + size.x < lo.x || o.y + size.z < lo.y || _queued.Contains(c)) continue;
                    bool structure = moved && Surge.NearStructures(before, site, c, size);
                    if (!all && !structure && !Differs(before, site, c, size)) continue;
                    if (structure) _forceFull.Add(c);
                    if ((all ? site.WitchAt != 0 : before.WitchAt != site.WitchAt) && NearHut(site, c, size)) _forceFull.Add(c);
                    _queued.Add(c);
                    _sync.Enqueue(c);
                }
            }
            if (_sync.Count == 0) return;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            int done = 0;
            int full = 0;
            while (_sync.Count > 0 && done < SwampRules.SyncPerFrame)
            {
                int3 c = _sync.Peek();
                if (!world.LoadedSubchunks.TryGetValue(c, out Entity e) || !em.Exists(e)) { _sync.Dequeue(); _queued.Remove(c); continue; }
                // A mancha que avança: troca só o que ela muda (barato); a que recua pede o pedaço gerado de novo.
                bool whole = _forceFull.Contains(c);
                if (Wither(em, world, config, c, e, site) || whole)
                {
                    if (full >= SwampRules.FullSyncPerFrame) break;
                    Patch(em, world, config, c, e);
                    full++;
                }
                _sync.Dequeue();
                _queued.Remove(c);
                _forceFull.Remove(c);
                done++;
            }
            SyncedSubchunks += done;
            LastSyncMs = clock.Elapsed.TotalMilliseconds;
        }

        static bool SameDrawing(in SwampSite a, in SwampSite b)
        {
            if (a.Blight != b.Blight || a.HeartDead != b.HeartDead || a.WitchAt != b.WitchAt) return false;
            if (!Surge.SameDrawing(a, b)) return false; // H4-7
            if (a.Holds.Length != b.Holds.Length || a.Heals.Length != b.Heals.Length) return false;
            for (int i = 0; i < a.Holds.Length; i++) if (!a.Holds[i].Equals(b.Holds[i])) return false;
            for (int i = 0; i < a.Heals.Length; i++) if (!a.Heals[i].Equals(b.Heals[i])) return false;
            return true;
        }

        static bool NearHut(in SwampSite s, int3 sub, int3 size)
        {
            int2 o = sub.xz * size.xz;
            int r = SwampRules.HutHalf + 2;
            foreach (int2 hut in new[] { s.HutA, s.HutB })
                if (hut.x + r >= o.x && hut.x - r < o.x + size.x && hut.y + r >= o.y && hut.y - r < o.y + size.z) return true;
            return false;
        }

        /// <summary>Alguma coluna do pedaço mudou de lado da mancha (ou a palafita está nele e mudou)?</summary>
        static bool Differs(in SwampSite a, in SwampSite b, int3 sub, int3 size)
        {
            int2 o = sub.xz * size.xz;
            if (a.WitchAt != b.WitchAt)
            {
                int r = SwampRules.HutHalf + 2;
                foreach (int2 hut in new[] { b.HutA, b.HutB })
                    if (hut.x + r >= o.x && hut.x - r < o.x + size.x && hut.y + r >= o.y && hut.y - r < o.y + size.z) return true;
            }
            for (int z = 0; z < size.z; z++)
            for (int x = 0; x < size.x; x++)
            {
                float2 p = new float2(o.x + x + 0.5f, o.y + z + 0.5f);
                if (Swamp.Blighted(a, p) != Swamp.Blighted(b, p)) return true;
            }
            return false;
        }

        /// <summary>
        /// O caminho barato, sem gerar o pedaço: em cada coluna dentro da mancha, o chão vira lama
        /// corrompida ou relva morta, as folhas e as plantas sãs somem, e nasce o fungo ou a erva-de-bruxa
        /// que o gerador poria. Células editadas não são tocadas. True quando o pedaço tem terra que
        /// sarou (fora da mancha, ainda corrompida): essa pede o pedaço gerado de novo (Patch).
        /// </summary>
        static bool Wither(EntityManager em, in VoxelWorldState world, in VoxelWorldConfig config, int3 sub, Entity e, in SwampSite site)
        {
            int3 size = config.SubchunkSize;
            int3 origin = VoxelMath.SubchunkOrigin(sub, size);
            DynamicBuffer<VoxelCell> cells = em.GetBuffer<VoxelCell>(e);
            bool changed = false, heal = false;
            TerrainContext ctx = default;
            bool haveCtx = false;
            for (int z = 0; z < size.z; z++)
            for (int x = 0; x < size.x; x++)
            {
                float2 p = new float2(origin.x + x + 0.5f, origin.z + z + 0.5f);
                bool blighted = Swamp.Blighted(site, p);
                for (int y = size.y - 1; y >= 0; y--)
                {
                    int i = VoxelMath.LocalIndex(new int3(x, y, z), size);
                    ushort b = cells[i].Block;
                    if (b == BlockIds.Air) continue;
                    bool edited = world.Deltas.ContainsKey(new VoxelDeltaKey(sub, i));
                    if (!blighted)
                    {
                        if (!edited && (b == BlockIds.CorruptMud || b == BlockIds.DeadGrass || b == BlockIds.ToxicFungus || b == BlockIds.WitchWeed)) heal = true;
                        if (Exploration.IsNaturalGround(b)) break;
                        continue;
                    }
                    if (edited) { if (Exploration.IsNaturalGround(b)) break; continue; }
                    ushort to = b switch
                    {
                        BlockIds.OakLeaves or BlockIds.PineLeaves or BlockIds.WillowLeaves or BlockIds.Reed or BlockIds.SwampFlower => BlockIds.Air,
                        BlockIds.Mud => BlockIds.CorruptMud,
                        _ => Swamp.Wither(b),
                    };
                    if (to != b) { cells[i] = new VoxelCell(to); changed = true; }
                    if (!Exploration.IsNaturalGround(b)) continue;
                    // O chão: em cima dele, a planta da mancha que o gerador poria.
                    if (y + 1 < size.y && (b == BlockIds.Mud || b == BlockIds.CorruptMud))
                    {
                        int up = VoxelMath.LocalIndex(new int3(x, y + 1, z), size);
                        if (cells[up].Block == BlockIds.Air && !world.Deltas.ContainsKey(new VoxelDeltaKey(sub, up)))
                        {
                            if (!haveCtx) { ctx = VoxelWorldBootstrap.TerrainContextOf(em); haveCtx = true; }
                            int2 col = new int2(origin.x + x, origin.z + z);
                            TerrainColumn column = TerrainGenerator.Column(col.x, col.y, ctx);
                            ushort plant = column.Surface == origin.y + y ? Swamp.PlantAt(site, column, col, ctx.SeedOffset) : BlockIds.Air;
                            if (plant != BlockIds.Air) { cells[up] = new VoxelCell(plant); changed = true; }
                        }
                    }
                    break;
                }
            }
            if (changed)
            {
                SubchunkVersion version = em.GetComponentData<SubchunkVersion>(e);
                version.EditVersion++;
                em.SetComponentData(e, version);
                world.GroundChanged.Add(sub.xz);
                SubchunkDirty.MarkMesh(em, e);
                SubchunkDirty.MarkFaceNeighbours(em, world.LoadedSubchunks, sub);
            }
            return heal;
        }

        /// <summary>Gera o pedaço de novo e troca as células que mudaram e que ninguém editou.</summary>
        static void Patch(EntityManager em, in VoxelWorldState world, in VoxelWorldConfig config, int3 sub, Entity e)
        {
            int3 size = config.SubchunkSize;
            int3 origin = VoxelMath.SubchunkOrigin(sub, size);
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em).WithSites(origin.xz - Flora.LookAround, origin.xz + size.xz - 1 + Flora.LookAround, Allocator.TempJob);
            var cells = new NativeArray<VoxelCell>(size.x * size.y * size.z, Allocator.Temp);
            var water = new NativeArray<WaterCell>(cells.Length, Allocator.Temp);
            TerrainGenerator.Fill(cells, water, sub, config, ctx);
            ctx.Sites.Dispose();
            DynamicBuffer<VoxelCell> now = em.GetBuffer<VoxelCell>(e);
            bool changed = false;
            for (int i = 0; i < cells.Length && i < now.Length; i++)
            {
                ushort was = now[i].Block, made = cells[i].Block;
                if (was == made || world.Deltas.ContainsKey(new VoxelDeltaKey(sub, i))) continue;
                if (!Swamp.Changes(was) || !Swamp.Changes(made)) continue;
                now[i] = new VoxelCell(made);
                changed = true;
            }
            cells.Dispose();
            water.Dispose();
            if (!changed) return;
            SubchunkVersion version = em.GetComponentData<SubchunkVersion>(e);
            version.EditVersion++;
            em.SetComponentData(e, version);
            world.GroundChanged.Add(sub.xz);
            SubchunkDirty.MarkMesh(em, e);
            SubchunkDirty.MarkFaceNeighbours(em, world.LoadedSubchunks, sub);
        }

        /// <summary>Testes: pôr em dia agora todo o pedaço carregado na fila.</summary>
        public void SyncAll()
        {
            EntityManager em = EntityManager;
            Swamps.Apply(em);
            Resync(em, SystemAPI.GetSingleton<WorldMapData>().Map.Swamp);
            VoxelWorldState world = SystemAPI.GetSingleton<VoxelWorldState>();
            VoxelWorldConfig config = SystemAPI.GetSingleton<VoxelWorldConfig>();
            while (_sync.Count > 0)
            {
                int3 c = _sync.Dequeue();
                _queued.Remove(c);
                if (!world.LoadedSubchunks.TryGetValue(c, out Entity e) || !em.Exists(e)) continue;
                if (Wither(em, world, config, c, e, SystemAPI.GetSingleton<WorldMapData>().Map.Swamp) | _forceFull.Remove(c)) Patch(em, world, config, c, e);
                SyncedSubchunks++;
            }
        }

        // ------------------------------------------------------------------ criaturas

        readonly Dictionary<Entity, double> _cutting = new Dictionary<Entity, double>();

        /// <summary>Alguém cortando uma raiz ou o coração (o afogado se levanta em volta).</summary>
        public static void Cutting(EntityManager em, int3 at, double now)
        {
            var sys = em.World.GetExistingSystemManaged<SwampSystem>();
            if (sys == null) return;
            sys._cutAt = at;
            sys._cutUntil = now + 2.0;
        }

        int3 _cutAt;
        double _cutUntil, _nextCutDrowned;

        /// <summary>H4-7: até quanto além da borda o afogado anda e caça (0 fora do surto; 60 nele).</summary>
        static float s_beyond;

        void Creatures(EntityManager em, in WorldMap map, ref VoxelReader w, float dt, double now, bool night)
        {
            s_beyond = Surge.Surging(em) ? WorldEventRules.DrownedBeyond : 0f;
            int nightId = SwampCreatures.Night(now);
            if (night && nightId != _night) { _night = nightId; SwampCreatures.NewNight(em, nightId); }
            using var incense = Incense.Burning(em, now, Allocator.Temp);
            // Corpos que existem: os que ficaram longe de todos somem (a população fica nos números).
            var bodies = new List<Entity>();
            using (var q = em.CreateEntityQuery(typeof(SwampCreature)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all) bodies.Add(e);
            int lizards = 0, frogs = 0;
            var spiders = new Dictionary<int, int>();
            var drowned = new HashSet<int>();
            foreach (Entity e in bodies)
            {
                SwampCreature c = em.GetComponentData<SwampCreature>(e);
                bool near = false;
                foreach (var p in _people) if (math.distancesq(p.At, c.Position) < SwampCreatureRules.Near * SwampCreatureRules.Near) { near = true; break; }
                // O afogado afunda ao amanhecer (o do corte, quando ninguém corta mais).
                bool sinks = c.Kind == SwampCreatureKind.Drowned && !night && (c.Slot != 0 || now > _cutUntil + 30.0);
                if (!near || sinks || !w.IsLoaded((int3)math.floor(c.Position))) { em.DestroyEntity(e); continue; }
                switch (c.Kind)
                {
                    case SwampCreatureKind.Lizard: lizards++; break;
                    case SwampCreatureKind.Frog: frogs++; break;
                    case SwampCreatureKind.Spider: spiders[c.Slot] = (spiders.TryGetValue(c.Slot, out int n) ? n : 0) + 1; break;
                    default: if (c.Slot != 0) drowned.Add(c.Slot); break;
                }
            }
            if (now >= _nextFauna)
            {
                _nextFauna = now + 4.0;
                Spawn(em, map, ref w, now, night, lizards, frogs, spiders, drowned, incense);
            }
            // O afogado do corte: um a cada 15 s enquanto alguém corta.
            if (now < _cutUntil && now >= _nextCutDrowned && (!Swamps.Of(em).HeartDead || Surge.SeedAlive(em))) // H4-7: na semente também
            {
                _nextCutDrowned = now + SwampRules.DrownedEverySeconds;
                if (RiseSpot(map, ref w, (float3)_cutAt, 12, incense, out float3 spot))
                    SwampCreatures.Spawn(em, SwampCreatureKind.Drowned, spot, 0, true, now);
            }
            using (var q = em.CreateEntityQuery(typeof(SwampCreature)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                {
                    SwampCreature c = em.GetComponentData<SwampCreature>(e);
                    TakeHits(em, ref w, ref c, dt);
                    if (c.PoisonLeft > 0f)
                    {
                        c.Health -= SwampRules.BladePoisonPerSecond * math.min(dt, c.PoisonLeft); // o veneno de lâmina segue agindo
                        c.PoisonLeft -= dt;
                    }
                    if (c.Health <= 0f) { SwampCreatures.Died(em, e, c, now); continue; }
                    Act(em, map, ref w, ref c, dt, now, incense);
                    em.SetComponentData(e, c);
                }
        }

        /// <summary>Os corpos que faltam perto de quem está no pântano: lagartos em dupla, sapos na beira
        /// d'água, aranhas no ninho, e à noite os afogados da mancha (só da água contaminada).</summary>
        void Spawn(EntityManager em, in WorldMap map, ref VoxelReader w, double now, bool night, int lizards, int frogs,
            Dictionary<int, int> spiders, HashSet<int> drowned, NativeArray<float3> incense)
        {
            SwampState s = Swamps.Of(em);
            var inside = new List<float3>();
            foreach (var p in _people) if (p.InSwamp && !p.Down) inside.Add(p.At);
            // H4-7: no surto a mancha passa do pântano: os afogados saem dela mesmo sem ninguém no pântano.
            if (inside.Count == 0 && !Surge.Surging(em)) return;
            if (inside.Count > 0)
            {
            float3 around = inside[_random.NextInt(inside.Count)];
            // Lagartos, em dupla.
            if (lizards + 1 < s.Lizards && Ground(map, ref w, around, 14f, 30f, false, incense, out float3 at))
            {
                bool corrupt = Swamp.Blighted(map.Swamp, at.xz);
                SwampCreatures.Spawn(em, SwampCreatureKind.Lizard, at, 0, corrupt, now);
                SwampCreatures.Spawn(em, SwampCreatureKind.Lizard, at + new float3(1f, 0f, 0f), 0, corrupt, now);
            }
            // Sapos, na água rasa.
            if (frogs < s.Frogs && Ground(map, ref w, around, 10f, 26f, true, incense, out float3 wet))
                SwampCreatures.Spawn(em, SwampCreatureKind.Frog, wet, 0, Swamp.Blighted(map.Swamp, wet.xz), now);
            // Aranhas, no ninho (que tece as teias na primeira vez que alguém chega perto).
            DynamicBuffer<SpiderNest> nests = SwampCreatures.Nests(em);
            for (int i = 0; i < nests.Length; i++)
            {
                SpiderNest n = nests[i];
                if (n.Destroyed || !w.IsLoaded(n.At)) continue;
                bool close = false;
                foreach (float3 p in inside) if (math.distance(p, (float3)n.At) < SwampCreatureRules.Near) close = true;
                if (!close) continue;
                if (!n.Webbed) { Weave(em, ref w, n.At); n.Webbed = true; nests[i] = n; }
                int have = spiders.TryGetValue(n.Id, out int k) ? k : 0;
                for (int j = have; j < n.Spiders; j++)
                {
                    if (!Nav.TryStandNear(ref w, n.At.xz + new int2(j % 3 - 1, j / 3 - 1), n.At.y, 4, out int3 feet)) break;
                    SwampCreatures.Spawn(em, SwampCreatureKind.Spider, VillagerBody.Centre(feet), n.Id, Swamp.Blighted(map.Swamp, ((float3)feet).xz), now);
                }
                nests = SwampCreatures.Nests(em);
            }
            }
            // Afogados: só à noite, só na mancha, da água contaminada perto de quem está nela.
            if (!night || s.HeartDead) return;
            float3 blighted = default;
            bool any = false;
            foreach (var p in _people) if (p.InBlight && !p.Down) { blighted = p.At; any = true; break; }
            if (!any) return;
            DynamicBuffer<DrownedSlot> slots = SwampCreatures.Slots(em);
            bool searched = false, found = false;
            float3 water = default;
            for (int i = 0; i < slots.Length; i++)
            {
                DrownedSlot d = slots[i];
                if (d.Down || d.Gone || drowned.Contains(d.Id)) continue;
                if (!d.HasHome)
                {
                    // Uma busca só por vez (a água contaminada mais perto); cada vaga fica em volta dela.
                    if (!searched) { searched = true; found = RiseSpot(map, ref w, blighted, 16, incense, out water); }
                    if (!found) continue;
                    float a = d.Id * 1.047f;
                    int2 ring = (int2)math.floor(water.xz + new float2(math.cos(a), math.sin(a)) * 3f);
                    if (!Nav.TryStandNear(ref w, ring, (int)water.y, 4, out int3 near) || !Swamp.Blighted(map.Swamp, ((float3)near).xz + 0.5f)) near = (int3)math.floor(water);
                    float3 home = VillagerBody.Centre(near);
                    d.Home = home;
                    d.HasHome = true;
                    slots[i] = d;
                }
                if (!w.IsLoaded((int3)math.floor(d.Home)) || math.distance(d.Home, blighted) > SwampCreatureRules.Near) continue;
                SwampCreatures.Spawn(em, SwampCreatureKind.Drowned, d.Home, d.Id, true, now);
                slots = SwampCreatures.Slots(em);
            }
        }

        /// <summary>Teia entre os troncos em volta do ninho (blocos de teia no chão, onde há ar).</summary>
        static void Weave(EntityManager em, ref VoxelReader w, int3 nest)
        {
            for (int k = 0; k < 8; k++)
            {
                float a = k * 0.785f;
                int2 c = nest.xz + (int2)math.round(new float2(math.cos(a), math.sin(a)) * SwampCreatureRules.NestWebRing);
                if (!Nav.TryStandNear(ref w, c, nest.y, 3, out int3 feet) || w.Block(feet) != BlockIds.Air) continue;
                VoxelWorldBootstrap.RequestEdit(em, feet, BlockIds.Web);
            }
        }

        /// <summary>Um chão de pé no pântano a tal distância de um ponto (na água rasa, se wet), longe do incenso.</summary>
        bool Ground(in WorldMap map, ref VoxelReader w, float3 around, float near, float far, bool wet, NativeArray<float3> incense, out float3 at)
        {
            at = default;
            float2 seedOffset = TerrainGenerator.SeedOffset(_seed);
            for (int tries = 0; tries < 6; tries++)
            {
                float2 off = _random.NextFloat2Direction() * _random.NextFloat(near, far);
                int2 col = (int2)math.floor(around.xz + off);
                if (!Swamp.InSwamp(map.Swamp, col, seedOffset) || Repelled(incense, new float3(col.x, 0f, col.y))) continue;
                if (!Nav.TryStandNear(ref w, col, (int)around.y, 8, out int3 feet)) continue;
                bool water = w.Water(feet) > 0;
                if (wet != water) continue;
                at = VillagerBody.Centre(feet);
                return true;
            }
            return false;
        }

        /// <summary>A água contaminada (ou a lama da mancha) mais perto de um ponto, para o afogado se levantar.</summary>
        static bool RiseSpot(in WorldMap map, ref VoxelReader w, float3 around, int reach, NativeArray<float3> incense, out float3 spot)
        {
            spot = default;
            int2 c = (int2)math.floor(around.xz);
            float best = float.MaxValue;
            for (int dz = -reach; dz <= reach; dz += 2)
            for (int dx = -reach; dx <= reach; dx += 2)
            {
                int2 col = c + new int2(dx, dz);
                if (!Swamp.Blighted(map.Swamp, (float2)col + 0.5f) || Repelled(incense, new float3(col.x, 0f, col.y))) continue;
                if (!Nav.TryStandNear(ref w, col, (int)around.y, 6, out int3 feet)) continue;
                float d = dx * dx + dz * dz + (w.Water(feet) > 0 ? 0f : 400f);
                if (d < 9f || d >= best) continue;
                best = d;
                spot = VillagerBody.Centre(feet);
            }
            return best < float.MaxValue;
        }

        static bool Repelled(NativeArray<float3> incense, float3 at)
        {
            foreach (float3 b in incense)
                if (math.distancesq(b.xz, at.xz) < SwampRules.IncenseReach * SwampRules.IncenseReach) return true;
            return false;
        }

        /// <summary>Lutadores a alcance acertam a criatura; quem a vê, o jogador vê.</summary>
        void TakeHits(EntityManager em, ref VoxelReader w, ref SwampCreature c, float dt)
        {
            c.Seen = false;
            foreach (var p in _people)
            {
                float d = math.distance(p.At, c.Position);
                if (d < SwampCreatureRules.SeenReach) c.Seen = true; // quem caiu também vê
                if (p.Down) continue;
                bool druid = Druids.Fights(em, p.E);
                // O caçador atira no lagarto e no sapo que chegam perto (como nos bichos selvagens).
                bool hunter = p.Job == Profession.Trapper && c.Kind is SwampCreatureKind.Lizard or SwampCreatureKind.Frog;
                if (!p.Fighter && !druid && !hunter) continue;
                float reach = druid ? Combat.MeleeReach : hunter ? Combat.BowReach : Combat.Reach(p.Job);
                if (d > reach || !Combat.Sees(ref w, p.At, c.Position)) continue;
                float attack = hunter ? SwampCreatureRules.HunterAttack : Druids.Attack(em, p.E, p.Job, p.Iron);
                attack *= Pieces.GearFactor(em, p.E, weapon: true); // Ofícios: a qualidade da arma
                c.Health -= Combat.Hit(attack + (hunter ? 0f : Combat.ArrowBonus(em, p.E)) + Alchemy.AttackBonus(em, p.E, living: c.Kind != SwampCreatureKind.Drowned), SwampCreatures.Defense(c.Kind)) * dt;
                // H4-4: o veneno de lâmina fica no alvo vivo por 10 s depois do golpe.
                if (c.Kind != SwampCreatureKind.Drowned && Alchemy.Active(em, p.E, Potion.BladePoison)) c.PoisonLeft = SwampRules.BladePoisonSeconds;
            }
        }

        /// <summary>O que cada criatura faz: lagarto caça quem anda só; sapo puxa da beira d'água; aranha
        /// guarda o ninho e envenena; afogado vai atrás de quem está na mancha. Nenhuma chega ao incenso.</summary>
        void Act(EntityManager em, in WorldMap map, ref VoxelReader w, ref SwampCreature c, float dt, double now, NativeArray<float3> incense)
        {
            if (c.Rise > 0f) { c.Rise = math.max(0f, c.Rise - dt * 0.5f); return; }
            int target = -1;
            float best = float.MaxValue;
            float reach = c.Kind switch
            {
                SwampCreatureKind.Lizard => SwampCreatureRules.LizardReach,
                SwampCreatureKind.Frog => SwampCreatureRules.FrogTongue,
                SwampCreatureKind.Spider => SwampCreatureRules.NestGuard,
                _ => SwampCreatureRules.DrownedReach,
            };
            for (int i = 0; i < _people.Count; i++)
            {
                var p = _people[i];
                if (p.Down || Repelled(incense, p.At)) continue;
                float d = math.distance(p.At, c.Kind == SwampCreatureKind.Spider ? c.Home : c.Position);
                if (d > reach || d >= best) continue;
                if (c.Kind == SwampCreatureKind.Drowned && !p.InBlight && !Surge.MayRoam(map.Swamp, p.At.xz, s_beyond)) continue;
                if (c.Kind == SwampCreatureKind.Lizard && Company(p.At) >= SwampCreatureRules.LizardGroup) continue;
                if (c.Kind == SwampCreatureKind.Lizard && Company(p.At) > 1) continue; // só quem passa sozinho
                best = d;
                target = i;
            }
            float speed = c.Kind switch
            {
                SwampCreatureKind.Lizard => SwampCreatureRules.LizardSpeed,
                SwampCreatureKind.Spider => SwampCreatureRules.SpiderSpeed,
                SwampCreatureKind.Drowned => SwampCreatureRules.DrownedSpeed,
                _ => 0f,
            };
            if (target < 0)
            {
                // Ninguém: volta para casa (o sapo fica na água).
                c.Goal = c.Home;
                Step(map, ref w, ref c, speed * 0.6f, dt, 0.4f, incense);
                return;
            }
            var t = _people[target];
            if (c.Kind == SwampCreatureKind.Frog)
            {
                // A língua: puxa para a água ao lado dele (3 s sem agir) e morde.
                if (now < c.NextHit) return;
                c.NextHit = now + SwampCreatureRules.FrogTongueEvery;
                Pull(em, t.E, c.Position, now);
                Hurt(em, t.E, c, now);
                return;
            }
            c.Goal = t.At;
            Step(map, ref w, ref c, speed, dt, 1.1f, incense);
            if (math.distance(t.At, c.Position) > Combat.MeleeReach + 0.3f || now < c.NextHit) return;
            c.NextHit = now + SwampCreatureRules.HitEvery;
            Hurt(em, t.E, c, now);
            if (c.Kind == SwampCreatureKind.Spider) Poison(em, t.E, now);
            if (c.Kind == SwampCreatureKind.Drowned) Swamps.AddMiasma(em, t.E, SwampRules.DrownedHit, now);
        }

        int Company(float3 at)
        {
            int n = 0;
            foreach (var p in _people) if (!p.Down && math.distance(p.At, at) <= SwampCreatureRules.LizardAlone) n++;
            return n;
        }

        /// <summary>O sapo puxa o alvo para junto de si (na água), 3 s sem agir.</summary>
        public static void Pull(EntityManager em, Entity v, float3 frog, double now)
        {
            VillagerBody body = em.GetComponentData<VillagerBody>(v);
            float2 dir = math.normalizesafe(body.Position.xz - frog.xz, new float2(1, 0));
            body.Position = new float3(frog.x + dir.x * 0.9f, frog.y, frog.z + dir.y * 0.9f);
            em.SetComponentData(v, body);
            em.SetComponentData(v, new PathState());
            var stun = new Tongued { Until = now + SwampCreatureRules.FrogStun };
            if (em.HasComponent<Tongued>(v)) em.SetComponentData(v, stun); else em.AddComponentData(v, stun);
        }

        public static void Poison(EntityManager em, Entity v, double now)
        {
            var p = new SpiderPoison { Until = now + SwampCreatureRules.PoisonSeconds };
            if (em.HasComponent<SpiderPoison>(v)) em.SetComponentData(v, p); else em.AddComponentData(v, p);
        }

        static void Hurt(EntityManager em, Entity v, in SwampCreature c, double now)
        {
            if (em.HasComponent<KnockedOut>(v)) return;
            Villager villager = em.GetComponentData<Villager>(v);
            VillagerNeeds n = em.GetComponentData<VillagerNeeds>(v);
            Defense.WarnVictim(em, v, c.Position, SwampCreatures.Name(c.Kind).ToLowerInvariant(), now);
            Equipment gear = em.HasComponent<Equipment>(v) ? em.GetComponentData<Equipment>(v) : default;
            float defense = Druids.DefenseOf(em, v, villager.Profession, gear) * Pieces.GearFactor(em, v, weapon: false) + Alchemy.DefenseBonus(em, v);
            n.Health = math.max(0.1f, n.Health - Combat.WoundRate(SwampCreatures.Attack(c.Kind), defense, villager.Stats.MaxHealth) / Druids.HealthFactor(em, v)
                * SwampCreatureRules.HitEvery * Defense.Exposure(em, v, now));
            em.SetComponentData(v, n);
            if (n.Health <= 0.1f) Defense.KnockDown(em, v, now);
        }

        /// <summary>Um passo em linha reta, sem subir degrau de 2; o afogado não sai da mancha; o sapo
        /// não se afasta 3 da água; ninguém entra no círculo do incenso.</summary>
        static void Step(in WorldMap map, ref VoxelReader w, ref SwampCreature c, float speed, float dt, float stopAt, NativeArray<float3> incense)
        {
            c.Moving = false;
            if (speed <= 0f) return;
            float3 delta = c.Goal - c.Position;
            delta.y = 0f;
            float distance = math.length(delta);
            if (distance < stopAt) return;
            float3 dir = delta / distance;
            float step = math.min(distance, speed * dt);
            float3 next = c.Position + dir * step;
            int y = (int)math.floor(c.Position.y + 0.01f);
            if (!Nav.TryStandNear(ref w, (int2)math.floor(next.xz), y, 1, out int3 ground) || math.abs(ground.y - y) > 1) return;
            if (c.Kind == SwampCreatureKind.Drowned && !Surge.MayRoam(map.Swamp, next.xz, s_beyond)) return; // H4-7: no surto, até 60 além da borda
            if (c.Kind == SwampCreatureKind.Frog && math.distance(next.xz, c.Home.xz) > SwampCreatureRules.FrogLeash) return;
            if (Repelled(incense, next)) return;
            next.y = ground.y;
            c.Position = next;
            c.Moving = true;
            c.Stride += step * 2.6f;
            c.Heading = math.atan2(dir.x, dir.z);
        }
    }
}
