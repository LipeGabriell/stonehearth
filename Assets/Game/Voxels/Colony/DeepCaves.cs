using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Os números das cavernas profundas (H4-1, Partes B a D): luz, vela, escuro,
    /// rastejante, sentinela, ruína, relíquia.</summary>
    public static class CaveRules
    {
        // ------------------------------------------------------------ B · luz
        public const float CandleRadius = 4f;
        public const float LampRadius = 7f, LampPostRadius = 9f, FireRadius = 9f, CrystalLampRadius = 12f;
        public const float CrystalRadius = 3f, GlowMushroomRadius = 2f;
        /// <summary>A vela dura um dia de jogo acesa (só se acende na caverna).</summary>
        public const float CandleDays = 1f;
        /// <summary>No escuro o trabalho anda 30% mais devagar.</summary>
        public const float DarkWork = 0.7f;
        /// <summary>Quem está no escuro vê um inimigo só até tantos blocos.</summary>
        public const float DarkSight = 3f;
        /// <summary>A vela apaga depois de tanto tempo de luta corpo a corpo, ou se quem a leva cai.</summary>
        public const float CandleMeleeSeconds = 10f;
        /// <summary>Sem contato por tanto tempo, a conta da luta recomeça.</summary>
        public const float MeleeForget = 3f;

        // ------------------------------------------------------------ C · rastejante
        public const float CrawlerHealth = 16f, CrawlerAttack = 2f, CrawlerDefense = 0.5f, CrawlerSpeed = 4f;
        public const int CrawlersMin = 2, CrawlersMax = 4;
        /// <summary>Ataca quem está no escuro até esta distância.</summary>
        public const float CrawlerReach = 14f;
        /// <summary>Fica rondando a tanto da borda do claro.</summary>
        public const float CrawlerEdge = 2f;
        /// <summary>O ninho repõe um por dia, até o teto.</summary>
        public const float NestRefillDays = 1f;
        /// <summary>Destruir o ninho leva 20 s de picareta (5 s cada um dos quatro blocos).</summary>
        public const float NestSeconds = 20f;
        /// <summary>Segundos entre mordidas, e o que cada uma pesa (como a do lobo).</summary>
        public const float CrawlerBiteEvery = 2.4f, CrawlerBiteWeight = 1.8f;

        // ------------------------------------------------------------ C · sentinela
        public const float SentinelHealth = 80f, SentinelAttack = 4f, SentinelDefense = 3f, SentinelSpeed = 1.6f;
        /// <summary>Com o salão vazio por um dia, volta a dormir com a vida cheia.</summary>
        public const float SentinelSleepDays = 1f;
        public const float SentinelBiteEvery = 2.4f, SentinelBiteWeight = 1.8f;
        public const int SentinelBricks = 6;

        // ------------------------------------------------------------ D · ruína e relíquia
        /// <summary>Abrir a porta: 30 s de picareta (15 s cada um dos dois blocos).</summary>
        public const float DoorSeconds = 30f;
        public const int Tablets = 6;
        public const int RelicLooks = 5;
        public const int RelicCoins = 120, RelicGift = 200, PedestalRank = 30;
        /// <summary>"Viu uma relíquia": quem passa a tanto de um pedestal com relíquia.</summary>
        public const float RelicSeen = 6f;

        /// <summary>Segundos de picareta de cada bloco das cavernas profundas (0: o normal).</summary>
        public static float MineSeconds(ushort block) => block switch
        {
            BlockIds.RuinDoor => DoorSeconds / 2f,
            BlockIds.Nest => NestSeconds / 4f,
            BlockIds.Web => SwampCreatureRules.WebSeconds, // H4-4: cortar a teia
            _ => 0f,
        };

        /// <summary>Cristal só sai com picareta de ferro.</summary>
        public static bool NeedsIronPickaxe(ushort block) => block == BlockIds.Crystal || block == BlockIds.GlacialCrystal // H4-3: o glacial também
            || block == BlockIds.Obsidian || block == BlockIds.BlackIron || block == BlockIds.IgneousCrystal // H4-6: o que o vulcão tem de raro
            || block == BlockIds.SkyIron; // H4-7: o ferro-do-céu da cratera
    }

    /// <summary>A vela na mão de um aldeão: acesa só na caverna, por um dia de jogo.</summary>
    public struct Candle : IComponentData
    {
        /// <summary>Dias de chama que restam (1 nova).</summary>
        public float Left;
        public bool Lit;
        /// <summary>Segundos de luta corpo a corpo seguidos, e o último momento de contato.</summary>
        public float Melee;
        public double LastMelee;
    }

    /// <summary>Entrou na caverna sem vela: na próxima escolha de tarefa, vai buscar uma (se houver).
    /// Out: a vela acabou no escuro; antes de qualquer tarefa, volta ao claro mais perto.</summary>
    public struct CandleWanted : IComponentData
    {
        public bool Out;
    }

    public enum SentinelState : byte { Dormant, Awake, Dead }

    /// <summary>O que cada salão profundo guarda, com ou sem o terreno carregado: só números.</summary>
    [InternalBufferCapacity(0)]
    public struct DeepHallState : IBufferElementData
    {
        /// <summary>O índice do salão em WorldMap.DeepHalls.</summary>
        public int Hall;
        public bool Found, RuinFound, FissureFound;
        public int Crawlers;
        public bool Nest;
        public double NextRefill;
        public bool RuinOpen;
        public SentinelState Sentinel;
        public float SentinelHealth;
        /// <summary>Desde quando o salão está sem ninguém (sentinela acordada); -1: tem gente.</summary>
        public double EmptySince;
        /// <summary>Rastejantes mortos (um em cada dois deixa a glândula).</summary>
        public int Killed;
    }

    /// <summary>O que a vila achou no fundo: tábuas, relíquias e o primeiro rastejante visto.</summary>
    public struct DeepFinds : IComponentData
    {
        /// <summary>Tábuas já tiradas de arcas, e as já levadas ao estoque (o conhecimento é a ordem delas).</summary>
        public int TabletsOut, TabletsIn;
        public bool CrawlerSeen;
    }

    public enum Knowledge : byte { None = 0, Lamp = 1, Alembic = 2, Lens = 3, Map = 4, Bell = 5, Crown = 6 }

    /// <summary>O conhecimento achado nas ruínas (Parte D): a tábua n libera a coisa n, em ordem fixa.</summary>
    public static class DeepKnowledge
    {
        public static DeepFinds Of(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            return em.HasComponent<DeepFinds>(colony) ? em.GetComponentData<DeepFinds>(colony) : default;
        }

        public static void Set(EntityManager em, in DeepFinds finds)
        {
            Entity colony = Colony.Ensure(em);
            if (em.HasComponent<DeepFinds>(colony)) em.SetComponentData(colony, finds);
            else em.AddComponentData(colony, finds);
        }

        public static bool Has(EntityManager em, Knowledge k) => k == Knowledge.None || Of(em).TabletsIn >= (int)k;

        public static string Name(Knowledge k) => k switch
        {
            Knowledge.Lamp => "Tábua do lampião",
            Knowledge.Alembic => "Tábua do alambique",
            Knowledge.Lens => "Tábua da lente",
            Knowledge.Map => "Tábua do mapa",
            Knowledge.Bell => "Tábua do sino",
            Knowledge.Crown => "Tábua da coroa",
            _ => "",
        };

        /// <summary>O que cada tábua libera, dito no aviso.</summary>
        public static string Gives(Knowledge k) => k switch
        {
            Knowledge.Lamp => "o lampião de cristal (luz até 12 blocos), feito pelo artesão de pedra",
            Knowledge.Alembic => "a bancada de alquimia e o ofício de alquimista",
            Knowledge.Lens => "a lente de cristal para a balista (alcance +25%), feita pelo engenheiro",
            Knowledge.Map => "os salões profundos e as ruínas da região da vila e das vizinhas no mapa",
            Knowledge.Bell => "o sino de prata, feito pelo ferreiro",
            Knowledge.Crown => "a ourivesaria: o ferreiro faz joias de ouro",
            _ => "",
        };

        /// <summary>Hook (H4-2): a bancada de alquimia e o Alquimista estão liberados.</summary>
        public static bool AlchemyUnlocked(EntityManager em) => Has(em, Knowledge.Alembic);

        /// <summary>Hook (H2-6): um sino de prata construído; a milícia chega armada mais depressa
        /// (fator <see cref="BellMusterFactor"/>).</summary>
        public static bool BellRings(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(MechanicalPart));
            using var parts = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in parts)
                if (em.GetComponentData<MechanicalPart>(e).Kind == PartKind.SilverBell && MechanicsSystem.IsBuilt(em, e)) return true;
            return false;
        }

        public const float BellMusterFactor = 1f / 1.3f;
        /// <summary>A lente na balista: alcance +25%.</summary>
        public const float LensReach = 1.25f;
        /// <summary>Hook (H3-2): joia vale em dobro como presente.</summary>
        public const int JewelGiftFactor = 2;

        /// <summary>Uma tábua chegou ao estoque: a próxima coisa da lista fica liberada para sempre.</summary>
        public static Knowledge Deliver(EntityManager em)
        {
            DeepFinds finds = Of(em);
            if (finds.TabletsIn >= CaveRules.Tablets) return Knowledge.None;
            finds.TabletsIn++;
            Set(em, finds);
            var k = (Knowledge)finds.TabletsIn;
            ColonyLog.Post(em, $"{Name(k)} no estoque: libera {Gives(k)}.", MessageKind.Goal);
            if (k == Knowledge.Map) DeepHalls.RevealAround(em);
            return k;
        }
    }

    /// <summary>O que H4-1 salva: por salão profundo, achado, rastejantes vivos, ninho de pé, ruína
    /// aberta e a sentinela (estado e vida); as tábuas; o primeiro rastejante visto. Os corpos não são
    /// salvos: voltam pelos números quando o salão carrega.</summary>
    [System.Serializable]
    public class DeepCaveSave
    {
        [System.Serializable]
        public class HallSave
        {
            public int hall, crawlers, sentinel, killed;
            public bool found, ruinFound, fissureFound, nest, ruinOpen;
            public float sentinelHealth;
            public double nextRefill, emptySince;
        }

        public bool placed;
        public List<HallSave> halls = new List<HallSave>();
        public int tabletsOut, tabletsIn;
        public bool crawlerSeen;

        public static DeepCaveSave Capture(EntityManager em)
        {
            var save = new DeepCaveSave();
            DeepFinds finds = DeepKnowledge.Of(em);
            save.tabletsOut = finds.TabletsOut;
            save.tabletsIn = finds.TabletsIn;
            save.crawlerSeen = finds.CrawlerSeen;
            Entity colony = Colony.Ensure(em);
            if (!em.HasBuffer<DeepHallState>(colony)) return save;
            // A vida de uma sentinela com corpo está nela.
            var health = new Dictionary<int, float>();
            using (var q = em.CreateEntityQuery(typeof(DeepCreature)))
            using (var bodies = q.ToComponentDataArray<DeepCreature>(Allocator.Temp))
                foreach (DeepCreature c in bodies)
                    if (c.Kind == DeepCreatureKind.Sentinel) health[c.Hall] = c.Health;
            save.placed = true;
            foreach (DeepHallState h in em.GetBuffer<DeepHallState>(colony))
                save.halls.Add(new HallSave
                {
                    hall = h.Hall, crawlers = h.Crawlers, sentinel = (int)h.Sentinel, killed = h.Killed,
                    found = h.Found, ruinFound = h.RuinFound, fissureFound = h.FissureFound, nest = h.Nest, ruinOpen = h.RuinOpen,
                    sentinelHealth = health.TryGetValue(h.Hall, out float hp) ? hp : h.SentinelHealth,
                    nextRefill = h.NextRefill, emptySince = h.EmptySince,
                });
            return save;
        }

        public static void Restore(EntityManager em, DeepCaveSave save)
        {
            if (save == null) return;
            DeepKnowledge.Set(em, new DeepFinds { TabletsOut = save.tabletsOut, TabletsIn = save.tabletsIn, CrawlerSeen = save.crawlerSeen });
            if (!save.placed) return;
            // Os corpos voltam pelos números (os de antes do carregamento saem).
            using (var q = em.CreateEntityQuery(typeof(DeepCreature))) em.DestroyEntity(q);
            Entity colony = Colony.Ensure(em);
            DynamicBuffer<DeepHallState> all = em.HasBuffer<DeepHallState>(colony) ? em.GetBuffer<DeepHallState>(colony) : em.AddBuffer<DeepHallState>(colony);
            all.Clear();
            foreach (HallSave h in save.halls)
                all.Add(new DeepHallState
                {
                    Hall = h.hall, Crawlers = h.crawlers, Sentinel = (SentinelState)h.sentinel, Killed = h.killed,
                    Found = h.found, RuinFound = h.ruinFound, FissureFound = h.fissureFound, Nest = h.nest, RuinOpen = h.ruinOpen,
                    SentinelHealth = h.sentinelHealth, NextRefill = h.nextRefill, EmptySince = h.emptySince,
                });
        }
    }

    /// <summary>Uma criatura do fundo, com corpo só enquanto o salão está carregado.</summary>
    public enum DeepCreatureKind : byte { Crawler, Sentinel }

    public struct DeepCreature : IComponentData
    {
        public DeepCreatureKind Kind;
        public int Hall;
        public float3 Position;
        public float Heading, Stride;
        public bool Moving;
        public float Health, MaxHealth;
        /// <summary>Rastejante: perseguindo, recuando do claro, rondando. Sentinela: acordada.</summary>
        public bool Chasing, Fleeing;
        public double NextBite, FleeUntil, NextWander;
        public float3 Goal;
        /// <summary>Algum aldeão a vê (o jogador só a vê então).</summary>
        public bool Seen;
    }

    /// <summary>
    /// A luz como regra (H4-1, Parte B): um ponto está no claro fora das cavernas, perto do céu aberto
    /// (até 3 blocos, como <see cref="CaveLight"/>), ou ao alcance de uma fonte com linha livre até
    /// ela. A conta das fontes fixas é guardada por célula e refeita quando uma fonte entra ou sai;
    /// as velas, que andam, são olhadas na hora (são poucas e de raio 4).
    /// </summary>
    public sealed class DeepLight
    {
        struct Source
        {
            public float3 At;
            public float Radius;
            public int3 Cell;
        }

        readonly List<Source> _fixed = new List<Source>();
        readonly Dictionary<int2, List<int>> _grid = new Dictionary<int2, List<int>>();
        readonly List<float3> _candles = new List<float3>();
        readonly Dictionary<int3, byte> _cells = new Dictionary<int3, byte>();
        /// <summary>A luz das fontes fixas por célula (some quando uma fonte entra, sai ou anda).</summary>
        readonly Dictionary<int3, bool> _lit = new Dictionary<int3, bool>();
        readonly Dictionary<int2, TerrainColumn> _columns = new Dictionary<int2, TerrainColumn>();
        readonly List<int3> _glow = new List<int3>();
        readonly List<int3> _glowing = new List<int3>();
        /// <summary>Cristal e cogumelo luminoso no lugar e carregados (o desenho põe brilho neles).</summary>
        public IReadOnlyList<int3> Glowing => _glowing;
        bool _glowRead, _hasCtx;
        TerrainContext _ctx;
        ulong _signature;
        double _nextRefresh = double.MinValue, _nextForget;

        /// <summary>Quantas vezes a conta das fontes fixas foi refeita.</summary>
        public int Version { get; private set; }
        public int Sources => _fixed.Count;
        public float LastRefreshMs { get; private set; }

        const byte KnownCave = 1, InCaveBit = 2;
        const int GridCell = 16;

        public static DeepLight For(EntityManager em)
        {
            DeepCaveSystem system = em.World.GetExistingSystemManaged<DeepCaveSystem>();
            return system != null ? system.Light : Off;
        }

        /// <summary>Sem o sistema das cavernas (mundos de teste que não o criam), nada é caverna.</summary>
        static readonly DeepLight Off = new DeepLight { _off = true };
        bool _off;

        /// <summary>As fontes fixas de novo (peças de luz, fogueira, cristal e cogumelo luminoso ainda
        /// no lugar) e as velas acesas; se as fixas mudaram, a conta guardada é jogada fora.</summary>
        EntityQuery _candleQuery, _partQuery, _bannerQuery, _fireQuery;
        bool _queries;
        readonly List<Source> _next = new List<Source>();
        readonly Dictionary<int2, List<int3>> _glowColumns = new Dictionary<int2, List<int3>>();

        void Queries(EntityManager em)
        {
            if (_queries) return;
            _queries = true;
            _candleQuery = em.CreateEntityQuery(typeof(Candle), typeof(VillagerBody));
            _partQuery = em.CreateEntityQuery(typeof(MechanicalPart));
            _bannerQuery = em.CreateEntityQuery(typeof(ColonyBanner));
            _fireQuery = em.CreateEntityQuery(typeof(ColonyCampfire));
        }

        public void Refresh(EntityManager em, double now, bool force = false)
        {
            if (_off) return;
            VoxelReader w = VoxelReader.Create(em);
            Refresh(em, ref w, now, force);
        }

        public void Refresh(EntityManager em, ref VoxelReader w, double now, bool force = false)
        {
            if (_off) return;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            Queries(em);
            _candles.Clear();
            if (!_candleQuery.IsEmpty)
                using (var candles = _candleQuery.ToComponentDataArray<Candle>(Allocator.Temp))
                using (var bodies = _candleQuery.ToComponentDataArray<VillagerBody>(Allocator.Temp))
                    for (int i = 0; i < candles.Length; i++)
                        if (candles[i].Lit) _candles.Add(bodies[i].Position);
            if (!force && now < _nextRefresh) return;
            _nextRefresh = now + 0.5;
            // O céu de uma célula muda com o que se cava: de tempos em tempos tudo é olhado de novo.
            if (now >= _nextForget)
            {
                _nextForget = now + 10.0;
                _cells.Clear();
                _lit.Clear(); // _columns fica: é o relevo de nascença, que não muda
            }

            List<Source> list = _next;
            list.Clear();
            using (var parts = _partQuery.ToComponentDataArray<MechanicalPart>(Allocator.Temp))
            using (var entities = _partQuery.ToEntityArray(Allocator.Temp))
                for (int i = 0; i < parts.Length; i++)
                {
                    float r = RadiusOf(parts[i].Kind);
                    if (r <= 0f || !MechanicsSystem.IsBuilt(em, entities[i])) continue;
                    list.Add(new Source { At = (float3)parts[i].Anchor + new float3(0.5f, 1.2f, 0.5f), Radius = r, Cell = parts[i].Anchor });
                }
            if (!_bannerQuery.IsEmpty)
            {
                float3 fire = !_fireQuery.IsEmpty ? _fireQuery.GetSingleton<ColonyCampfire>().At : VillageSpots.Campfire(_bannerQuery.GetSingleton<ColonyBanner>().Cell);
                list.Add(new Source { At = fire + new float3(0f, 0.8f, 0f), Radius = FireRules.CaveRadius(VillageFires.Level(em)), Cell = (int3)math.floor(fire) });
            }
            if (!_glowRead) ReadGlow(em);
            _glowing.Clear();
            // Cristal e cogumelo luminoso: só onde o terreno está carregado (olhado por coluna).
            foreach (var column in _glowColumns)
            {
                if (!w.IsLoaded(column.Value[0])) continue;
                foreach (int3 g in column.Value)
                {
                    ushort b = w.Block(g);
                    if (!BlockIds.Glows(b)) continue;
                    _glowing.Add(g);
                    list.Add(new Source
                    {
                        At = (float3)g + 0.5f, Cell = g,
                        Radius = b == BlockIds.Crystal ? CaveRules.CrystalRadius : CaveRules.GlowMushroomRadius,
                    });
                }
            }
            ulong signature = 1469598103934665603UL;
            foreach (Source s in list)
                signature = (signature ^ (ulong)math.hash(new float4(s.At, s.Radius))) * 1099511628211UL;
            signature ^= (ulong)list.Count;
            if (signature == _signature && !force) { LastRefreshMs = (float)clock.Elapsed.TotalMilliseconds; return; }
            _signature = signature;
            _fixed.Clear();
            _fixed.AddRange(list);
            // As listas do índice são reaproveitadas (nada novo na memória a cada vez).
            foreach (List<int> bucket in _grid.Values) bucket.Clear();
            for (int i = 0; i < _fixed.Count; i++)
            {
                int2 lo = (int2)math.floor((_fixed[i].At.xz - _fixed[i].Radius) / GridCell);
                int2 hi = (int2)math.floor((_fixed[i].At.xz + _fixed[i].Radius) / GridCell);
                for (int z = lo.y; z <= hi.y; z++)
                for (int x = lo.x; x <= hi.x; x++)
                {
                    if (!_grid.TryGetValue(new int2(x, z), out List<int> bucket)) _grid[new int2(x, z)] = bucket = new List<int>();
                    bucket.Add(i);
                }
            }
            // A luz das fontes fixas é refeita (o que é caverna fica guardado à parte).
            _lit.Clear();
            if (_columns.Count > 50000) _columns.Clear();
            if (_cells.Count > 200000) _cells.Clear();
            Version++;
            LastRefreshMs = (float)clock.Elapsed.TotalMilliseconds;
        }

        void ReadGlow(EntityManager em)
        {
            _glowRead = true;
            using var q = em.CreateEntityQuery(typeof(VoxelWorldConfig), typeof(WorldMapData));
            if (q.IsEmpty) return;
            WorldMap map = q.GetSingleton<WorldMapData>().Map;
            if (!map.DeepProps.IsCreated) return;
            using NativeArray<int3> keys = map.DeepProps.GetKeyArray(Allocator.Temp);
            foreach (int3 k in keys)
            {
                if (!BlockIds.Glows(map.DeepProps[k])) continue;
                _glow.Add(k);
                int2 column = (int2)math.floor((float2)k.xz / 16f);
                if (!_glowColumns.TryGetValue(column, out List<int3> cells)) _glowColumns[column] = cells = new List<int3>();
                cells.Add(k);
            }
        }

        public static float RadiusOf(PartKind kind) => kind switch
        {
            PartKind.Lamp => CaveRules.LampRadius,
            PartKind.LampPost => CaveRules.LampPostRadius,
            PartKind.CrystalLamp => CaveRules.CrystalLampRadius,
            _ => 0f,
        };

        /// <summary>A fonte fixa mais perto de um ponto, se alguma o alcança.</summary>
        public bool NearestFixed(float3 at, out float3 source)
        {
            source = default;
            float best = float.MaxValue;
            if (!_grid.TryGetValue((int2)math.floor(at.xz / GridCell), out List<int> bucket)) return false;
            foreach (int i in bucket)
            {
                float d = math.distancesq(_fixed[i].At, at);
                if (d > _fixed[i].Radius * _fixed[i].Radius || d >= best) continue;
                best = d;
                source = _fixed[i].At;
            }
            return best < float.MaxValue;
        }

        /// <summary>Esquece o que foi guardado (depois de uma escavação perto, por exemplo).</summary>
        public void Forget()
        {
            _hasCtx = false;
            _cells.Clear();
            _lit.Clear();
            _columns.Clear();
            Version++;
        }

        TerrainColumn ColumnAt(in TerrainContext ctx, int2 xz)
        {
            if (_columns.TryGetValue(xz, out TerrainColumn c)) return c;
            c = TerrainGenerator.Column(xz.x, xz.y, ctx);
            _columns[xz] = c;
            return c;
        }

        /// <summary>A célula fica num vão de caverna gerado (salão ou túnel, de cima ou profundo) e a
        /// mais de 3 blocos do céu aberto. Galeria cavada pelo jogador não é caverna.</summary>
        public bool InCave(EntityManager em, ref VoxelReader w, int3 feet)
        {
            if (_off) return false;
            _cells.TryGetValue(feet, out byte known);
            if ((known & KnownCave) != 0) return (known & InCaveBit) != 0;
            if (!_hasCtx)
            {
                using var q = em.CreateEntityQuery(typeof(VoxelWorldConfig), typeof(WorldMapData));
                if (q.IsEmpty) return false;
                _ctx = VoxelWorldBootstrap.TerrainContextOf(em);
                _hasCtx = true;
            }
            TerrainColumn c = ColumnAt(_ctx, feet.xz);
            bool span = (c.HasCave && c.CaveKind != 3 && feet.y > c.CaveFloor && feet.y <= c.CaveFloor + c.CaveHeight + 1)
                        || (c.HasDeep && feet.y > c.DeepFloor && feet.y <= c.DeepFloor + c.DeepHeight + 1);
            bool cave = span && !SkyLit(ref w, feet);
            _cells[feet] = (byte)(known | KnownCave | (cave ? InCaveBit : 0));
            return cave;
        }

        /// <summary>Alguma coluna até 3 blocos para o lado está aberta para o céu desta altura para cima.</summary>
        static bool SkyLit(ref VoxelReader w, int3 feet)
        {
            for (int dz = -CaveLight.Reach; dz <= CaveLight.Reach; dz++)
            for (int dx = -CaveLight.Reach; dx <= CaveLight.Reach; dx++)
            {
                bool covered = false;
                for (int dy = 0; dy <= 120 && !covered; dy++)
                {
                    int3 p = feet + new int3(dx, dy, dz);
                    if (!w.IsLoaded(p)) break;
                    if (Exploration.IsNaturalGround(w.Block(p))) covered = true;
                }
                if (!covered) return true;
            }
            return false;
        }

        /// <summary>No claro pelas fontes fixas (guardado por célula).</summary>
        bool FixedLit(ref VoxelReader w, int3 feet)
        {
            if (_lit.TryGetValue(feet, out bool known)) return known;
            bool lit = false;
            float3 body = VillagerBody.Centre(feet) + new float3(0f, 1f, 0f);
            if (_grid.TryGetValue((int2)math.floor(body.xz / GridCell), out List<int> bucket))
                foreach (int i in bucket)
                {
                    Source s = _fixed[i];
                    if (math.distancesq(s.At, body) > s.Radius * s.Radius) continue;
                    if (Clear(ref w, s.At, body, s.Cell)) { lit = true; break; }
                }
            _lit[feet] = lit;
            return lit;
        }

        /// <summary>Linha livre de uma fonte a um ponto (a mesma conta de Combat.Sees), sem contar o
        /// bloco da própria fonte.</summary>
        public static bool Clear(ref VoxelReader w, float3 from, float3 to, int3 sourceCell)
        {
            int steps = (int)math.ceil(math.distance(from, to) * 2f);
            for (int i = 1; i < steps; i++)
            {
                int3 c = (int3)math.floor(math.lerp(from, to, i / (float)steps));
                if (c.Equals(sourceCell)) continue;
                if (w.IsSolid(c)) return false;
            }
            return true;
        }

        /// <summary>A pergunta de jogo: este ponto (os pés de alguém) está no claro?</summary>
        public bool IsLit(EntityManager em, ref VoxelReader w, int3 feet)
        {
            if (!InCave(em, ref w, feet)) return true;
            if (FixedLit(ref w, feet)) return true;
            return CandleLit(ref w, feet);
        }

        /// <summary>Alguma vela acesa a até 4 blocos, com linha livre.</summary>
        public bool CandleLit(ref VoxelReader w, int3 feet)
        {
            float3 body = VillagerBody.Centre(feet) + new float3(0f, 1f, 0f);
            foreach (float3 c in _candles)
            {
                float3 flame = c + new float3(0f, 1.4f, 0f);
                if (math.distancesq(flame, body) > CaveRules.CandleRadius * CaveRules.CandleRadius) continue;
                if (Clear(ref w, flame, body, new int3(int.MinValue))) return true;
            }
            return false;
        }

        /// <summary>No escuro de caverna (sem vela própria acesa nem outra luz).</summary>
        public bool InTheDark(EntityManager em, ref VoxelReader w, Entity v)
        {
            if (!em.HasComponent<VillagerBody>(v)) return false;
            int3 feet = em.GetComponentData<VillagerBody>(v).Feet;
            if (!InCave(em, ref w, feet)) return false;
            if (em.HasComponent<Candle>(v) && em.GetComponentData<Candle>(v).Lit) return false;
            return !FixedLit(ref w, feet) && !CandleLit(ref w, feet);
        }
    }
}
