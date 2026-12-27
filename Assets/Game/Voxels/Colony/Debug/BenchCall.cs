using System;
using System.Collections.Generic;
using System.Globalization;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// Uma chamada de comando: os parâmetros (posicionais e chave=valor), o "aqui", e os ajudantes
    /// comuns a todas as famílias (posição no chão, lugares do mapa, aldeões, itens, ofícios).
    /// Um parâmetro ruim lança <see cref="BenchError"/>, que vira texto para quem chamou.
    /// </summary>
    public sealed class BenchCall
    {
        public readonly EntityManager Em;
        public readonly float3? Here;
        readonly List<string> _positional = new List<string>();
        readonly Dictionary<string, string> _named = new Dictionary<string, string>();

        public BenchCall(EntityManager em, List<string> tokens, float3? here)
        {
            Em = em;
            Here = here;
            foreach (string t in tokens)
            {
                int eq = t.IndexOf('=');
                if (eq > 0) _named[DebugBench.Normalize(t.Substring(0, eq))] = t.Substring(eq + 1);
                else _positional.Add(t);
            }
        }

        public Entity ColonyEntity => Colony.Ensure(Em);
        public double Now => Em.GetComponentData<WorldTime>(ColonyEntity).Seconds;
        public WorldTime Time => Em.GetComponentData<WorldTime>(ColonyEntity);

        public bool Has(string key) => _named.ContainsKey(DebugBench.Normalize(key));

        public string Positional(int i, string fallback) => i < _positional.Count ? _positional[i] : fallback;

        public string Str(string key, string fallback = null) =>
            _named.TryGetValue(DebugBench.Normalize(key), out string v) ? v : fallback;

        /// <summary>O primeiro positional, ou o parâmetro com esse nome.</summary>
        public string Word(string key, string fallback = null) => Str(key, Positional(0, fallback));

        public int Int(string key, int fallback)
        {
            string s = Str(key);
            if (s == null) return fallback;
            if (int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v)) return v;
            throw new BenchError($"{key}= espera um número inteiro (veio \"{s}\").");
        }

        public float Float(string key, float fallback)
        {
            string s = Str(key);
            if (s == null) return fallback;
            s = s.Replace(',', '.').TrimEnd('s', 'h');
            if (float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float v)) return v;
            throw new BenchError($"{key}= espera um número (veio \"{s}\").");
        }

        public bool Bool(string key, bool fallback)
        {
            string s = Str(key);
            if (s == null) return fallback;
            switch (DebugBench.Normalize(s))
            {
                case "sim": case "s": case "1": case "true": case "ligado": case "on": return true;
                case "nao": case "n": case "0": case "false": case "desligado": case "off": return false;
            }
            throw new BenchError($"{key}= espera sim ou não (veio \"{s}\").");
        }

        /// <summary>Um valor de uma tabela de nomes (sem acento, minúsculas).</summary>
        public T Pick<T>(string key, string value, IDictionary<string, T> names)
        {
            if (value != null && names.TryGetValue(DebugBench.Normalize(value), out T v)) return v;
            throw new BenchError($"{key}: \"{value}\" não serve. Opções: {string.Join(", ", names.Keys)}");
        }

        // --------------------------------------------------------------- lugares

        /// <summary>
        /// Uma posição (pés, a célula vazia sobre o chão): "aqui", "vila", "x,z", "x,y,z" ou um lugar
        /// do mapa (vulcao, cratera, ninho, pantano, coracao, cabana, floresta, espirito, macico, mesa,
        /// toca, caverna[N], vizinha[N], acampamento, posto[N]). Com <c>de=norte dist=40</c> desloca.
        /// </summary>
        public int3 Pos(string key = "em", string fallback = "aqui")
        {
            string s = Str(key, fallback);
            int3 p = Place(s);
            string from = Str("de");
            if (from != null)
            {
                float dist = Float("dist", 40f);
                float2 dir = Direction(from);
                int2 xz = p.xz + (int2)math.round(dir * dist);
                p = Under(p) && FloorNear(xz, p.y, out int3 floor) ? floor : Ground(xz);
            }
            if (Bool("livre", false)) p = OpenSpot(p, Int("lado", 9));
            return p;
        }

        /// <summary>O ponto está debaixo da terra (um salão, o ninho)? Quem se desloca dele fica no mesmo andar, não na superfície lá em cima.</summary>
        bool Under(int3 p) => p.y + 8 < TerrainGenerator.Column(p.x, p.z, VoxelWorldBootstrap.TerrainContextOf(Em)).Surface;

        /// <summary>O chão desta coluna a até 6 blocos da altura dada, num salão carregado.</summary>
        bool FloorNear(int2 xz, int y, out int3 floor)
        {
            VoxelReader reader = VoxelReader.Create(Em);
            for (int d = 6; d >= -6; d--)
            {
                floor = new int3(xz.x, y + d, xz.y);
                int3 below = floor - new int3(0, 1, 0);
                if (reader.IsLoaded(floor) && reader.IsLoaded(below) && !reader.IsSolid(floor) && reader.IsSolid(below)) return true;
            }
            floor = default;
            return false;
        }

        /// <summary>Um chão aberto e plano perto do ponto (sem árvore nem bloco acima, desnível até 1
        /// num quadrado de lado N), procurado em espiral até 40 blocos; o próprio ponto se nada servir.
        /// Só enxerga o que está carregado.</summary>
        public int3 OpenSpot(int3 near, int side)
        {
            VoxelReader reader = VoxelReader.Create(Em);
            int half = math.max(1, side / 2);
            for (int ring = 0; ring <= 40; ring += 3)
            for (int dx = -ring; dx <= ring; dx += 3)
            for (int dz = -ring; dz <= ring; dz += 3)
            {
                if (math.max(math.abs(dx), math.abs(dz)) != ring) continue;
                int3 c = Ground(near.xz + new int2(dx, dz), near.y);
                bool ok = reader.IsLoaded(c);
                for (int x = -half; x <= half && ok; x++)
                for (int z = -half; z <= half && ok; z++)
                {
                    int3 g = Ground(c.xz + new int2(x, z), c.y);
                    if (math.abs(g.y - c.y) > 1 || !reader.IsLoaded(g)) { ok = false; break; }
                    for (int y = 0; y < 7 && ok; y++)
                        if (reader.IsSolid(g + new int3(0, y, 0))) ok = false;
                    ushort below = reader.Block(g - new int3(0, 1, 0));
                    if (below == BlockIds.Water || below == BlockIds.Log) ok = false;
                }
                if (ok) return c;
            }
            return near;
        }

        public static float2 Direction(string s)
        {
            switch (DebugBench.Normalize(s))
            {
                case "norte": case "n": return new float2(0, 1);
                case "sul": case "s": return new float2(0, -1);
                case "leste": case "l": case "e": return new float2(1, 0);
                case "oeste": case "o": case "w": return new float2(-1, 0);
                case "nordeste": return math.normalize(new float2(1, 1));
                case "noroeste": return math.normalize(new float2(-1, 1));
                case "sudeste": return math.normalize(new float2(1, -1));
                case "sudoeste": return math.normalize(new float2(-1, -1));
            }
            throw new BenchError($"de=\"{s}\": use norte, sul, leste, oeste (ou nordeste...).");
        }

        public int3 Banner
        {
            get
            {
                Entity colony = ColonyEntity;
                if (!Em.HasComponent<ColonyBanner>(colony)) throw new BenchError("Não há vila (sem estandarte).");
                return Em.GetComponentData<ColonyBanner>(colony).Cell;
            }
        }

        public int3 Place(string s)
        {
            if (string.IsNullOrEmpty(s)) s = "aqui";
            string n = DebugBench.Normalize(s);
            if (n.Contains(","))
            {
                string[] parts = n.Split(',');
                var v = new int[parts.Length];
                for (int i = 0; i < parts.Length; i++)
                    if (!int.TryParse(parts[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out v[i])) throw new BenchError($"Posição ruim: {s}");
                if (v.Length == 2) return Ground(new int2(v[0], v[1]));
                if (v.Length == 3) return new int3(v[0], v[1], v[2]);
                throw new BenchError($"Posição ruim: {s}");
            }
            if (n.StartsWith("rumo", StringComparison.Ordinal))
            {
                // rumoN-PP: PP% do caminho da vila até a vila vizinha N (em linha reta).
                string[] parts = n.Substring(4).Split('-');
                int town = parts.Length > 0 && int.TryParse(parts[0], out int t) ? t : 1;
                float frac = parts.Length > 1 && int.TryParse(parts[1], out int pc) ? pc / 100f : 0.5f;
                int2 to = Em.GetComponentData<Town>(TownAt(town)).Location;
                return Ground((int2)math.round(math.lerp((float2)Banner.xz, (float2)to, frac)));
            }
            string digits = "";
            while (n.Length > 0 && char.IsDigit(n[n.Length - 1])) { digits = n[n.Length - 1] + digits; n = n.Substring(0, n.Length - 1); }
            int index = digits.Length > 0 ? int.Parse(digits, CultureInfo.InvariantCulture) : 1;
            int3? near = Nearest(n);
            if (near.HasValue) return near.Value;
            WorldMap map = Map;
            switch (n)
            {
                case "aqui":
                case "camera":
                    if (Here.HasValue) return Ground((int2)math.floor(Here.Value.xz), (int)math.floor(Here.Value.y));
                    return Banner + new int3(4, 0, 4);
                case "vila":
                case "estandarte":
                    return Banner;
                case "ultimo":
                    if (!DebugBench.LastSpot.HasValue) throw new BenchError("Nenhum comando marcou um lugar ainda.");
                    return DebugBench.LastSpot.Value;
                case "vulcao":
                    if (!map.Volcano.Has) throw new BenchError("Este mundo não tem vulcão.");
                    return Ground((int2)math.round(map.Volcano.Centre + new float2(map.Volcano.BaseRadius + 6f, 0f)));
                case "cratera":
                    if (!map.Volcano.Has) throw new BenchError("Este mundo não tem vulcão.");
                    return Ground((int2)math.round(map.Volcano.Centre));
                case "ninho":
                    if (!map.Volcano.Has) throw new BenchError("Este mundo não tem vulcão.");
                    return Dragon.State(Em).Set ? Dragon.State(Em).Nest : Ground((int2)math.round(map.Volcano.Centre));
                case "pantano":
                    if (!map.Swamp.Exists) throw new BenchError("Este mundo não tem pântano.");
                    return Ground((int2)math.round(map.Swamp.Centre));
                case "coracao":
                    if (!map.Swamp.Exists) throw new BenchError("Este mundo não tem pântano.");
                    return Ground(map.Swamp.Heart);
                case "bruxa": // o pé da escada, onde ela fica e onde se fala com ela
                    if (!map.Swamp.Exists) throw new BenchError("Este mundo não tem pântano.");
                    return Swamp.HutDoor(map.Swamp);
                case "cabana":
                    if (!map.Swamp.Exists) throw new BenchError("Este mundo não tem pântano.");
                    return Ground(map.Swamp.Hut);
                case "floresta":
                    if (!map.Forest.Exists) throw new BenchError("Este mundo não tem floresta ancestral.");
                    return Ground((int2)math.round(map.Forest.Centre));
                case "espirito":
                    if (!map.Forest.Exists) throw new BenchError("Este mundo não tem floresta ancestral.");
                    return map.Forest.Spirit;
                case "macico":
                    if (!map.Massif.Has) throw new BenchError("Este mundo não tem maciço gelado.");
                    return Ground((int2)math.round(map.Massif.Centre));
                case "mesa":
                    if (!map.Massif.Has) throw new BenchError("Este mundo não tem maciço gelado.");
                    return map.Massif.Table;
                case "toca":
                    if (!map.Massif.Has) throw new BenchError("Este mundo não tem maciço gelado.");
                    return map.Massif.DenMouth;
                case "caverna-seca":
                    if (!map.DeepHalls.IsCreated || map.DeepHalls.Length == 0) throw new BenchError("Este mundo não tem cavernas profundas.");
                    for (int i = 0, seen = 0; i < map.DeepHalls.Length; i++)
                    {
                        DeepHall h = map.DeepHalls[i];
                        if (h.Wet || ++seen < index) continue;
                        return new int3((int)math.round(h.Centre.x), h.Floor + 1, (int)math.round(h.Centre.y));
                    }
                    throw new BenchError("Não há salão seco.");
                case "caverna":
                    if (!map.DeepHalls.IsCreated || map.DeepHalls.Length == 0) throw new BenchError("Este mundo não tem cavernas profundas.");
                    {
                        DeepHall h = map.DeepHalls[math.clamp(index - 1, 0, map.DeepHalls.Length - 1)];
                        return new int3((int)math.round(h.Centre.x), h.Floor + 1, (int)math.round(h.Centre.y));
                    }
                case "entrada":
                    if (!map.DeepHalls.IsCreated || map.DeepHalls.Length == 0) throw new BenchError("Este mundo não tem cavernas profundas.");
                    return map.DeepHalls[math.clamp(index - 1, 0, map.DeepHalls.Length - 1)].Entry;
                case "vizinha":
                case "cidade-vizinha":
                    return Ground(Em.GetComponentData<Town>(TownAt(index)).Location);
                case "acampamento":
                    if (!OrcCamps.Has(Em, out _, out OrcCamp camp)) throw new BenchError("Não há acampamento orc.");
                    return camp.Built ? camp.Center : Ground(camp.Location);
                case "posto":
                    return Ground(Em.GetComponentData<Outpost>(OutpostAt(index)).Site.xz);
                case "evento":
                    {
                        WorldEventState ev = WorldEvents.Of(Em);
                        if (ev.Phase == WorldEventPhase.Idle) throw new BenchError("Nenhum evento em curso.");
                        return Ground((int2)math.round(ev.Where));
                    }
                case "boca":
                    {
                        DynamicBuffer<EruptionVent> vents = Eruption.Vents(Em);
                        if (vents.Length == 0) throw new BenchError("Nenhuma boca de erupção (evento tipo=erupcao).");
                        return vents[math.clamp(index - 1, 0, vents.Length - 1)].Cell;
                    }
                case "meteoro":
                    {
                        DynamicBuffer<MeteorCrater> craters = Meteors.Craters(Em);
                        if (craters.Length == 0) throw new BenchError("Nenhuma cratera de meteoro.");
                        // As que já caíram primeiro (meteoroN = a N-ésima caída; sem nenhuma caída, a N-ésima marcada).
                        var fallen = new List<MeteorCrater>();
                        for (int i = 0; i < craters.Length; i++) if (craters[i].Fallen) fallen.Add(craters[i]);
                        fallen.Sort((a, b) => a.FallAt.CompareTo(b.FallAt));
                        if (fallen.Count > 0) return Ground(fallen[math.clamp(index - 1, 0, fallen.Count - 1)].Column);
                        return Ground(craters[math.clamp(index - 1, 0, craters.Length - 1)].Column);
                    }
            }
            if (TryPlanPlace(n, map, out int2 planned)) return Ground(planned);
            throw new BenchError($"Lugar desconhecido: \"{s}\". Use aqui, vila, x,z, x,y,z, vulcao, cratera, ninho, pantano, coracao, cabana, floresta, espirito, macico, mesa, toca, caverna[N], entrada[N], vizinha[N], acampamento, posto[N].");
        }

        static bool TryPlanPlace(string n, WorldMap map, out int2 at)
        {
            at = default;
            if (!map.HasPlan) return false;
            PlaceKind kind;
            switch (n)
            {
                case "berco": kind = PlaceKind.Cradle; break;
                case "plano-perto": kind = PlaceKind.NearTown; break;
                case "plano-longe": kind = PlaceKind.FarTown; break;
                default: return false;
            }
            if (!WorldPlan.TryFind(map.Plan, kind, out PlanPlace p)) return false;
            at = (int2)math.round(p.Centre);
            return true;
        }

        public WorldMap Map
        {
            get
            {
                using var q = Em.CreateEntityQuery(typeof(VoxelWorldConfig), typeof(WorldMapData));
                if (q.IsEmpty) throw new BenchError("Não há mundo gerado.");
                return q.GetSingleton<WorldMapData>().Map;
            }
        }

        /// <summary>Copa ou tronco: não é chão (um posto na copa de um pinheiro não serve).</summary>
        static bool Tree(ushort block) => block is BlockIds.Log or BlockIds.OakLeaves or BlockIds.PineLeaves or BlockIds.AncientLeaves or BlockIds.WillowLeaves;

        /// <summary>A criatura (ou carroça, druida, peça) mais perto do "aqui": para a câmera achar o que o roteiro criou.</summary>
        public int3? Nearest(string kind)
        {
            float3 from = Here ?? (float3)Banner;
            float best = float.MaxValue;
            int3? found = null;
            void See(float3 p)
            {
                float d = math.distance(p, from);
                if (d < best) { best = d; found = (int3)math.floor(p); }
            }
            void Each<T>(Func<T, bool> wanted, Func<T, float3> at) where T : unmanaged, IComponentData
            {
                foreach (Entity e in All<T>(Em)) { T v = Em.GetComponentData<T>(e); if (wanted(v)) See(at(v)); }
            }
            switch (kind)
            {
                case "orc": Each<Raider>(_ => true, r => r.Position); break;
                case "caca": if (Em.World.GetExistingSystemManaged<WildFaunaSystem>()?.HuntSpot(out float3 prey) == true) See(prey); break;
                case "troll": Each<MassifCreature>(m => m.Kind == MassifCreatureKind.Troll, m => m.Position); break;
                case "elemental-gelo": Each<MassifCreature>(m => m.Kind == MassifCreatureKind.IceElemental, m => m.Position); break;
                case "rastejante": Each<DeepCreature>(m => m.Kind == DeepCreatureKind.Crawler, m => m.Position); break;
                case "sentinela": Each<DeepCreature>(m => m.Kind == DeepCreatureKind.Sentinel, m => m.Position); break;
                case "guardiao": Each<ForestCreature>(m => m.Kind == ForestCreatureKind.Guardian, m => m.Position); break;
                case "carroca": Each<Cart>(_ => true, m => m.Cell); break;
                case "mesa-prefeito": Each<Hearth.Voxels.Mechanics.MechanicalPart>(m => m.Kind == Hearth.Voxels.Mechanics.PartKind.MayorDesk, m => m.Anchor); break;
                case "druida": foreach (Entity v in Villagers()) if (Em.GetComponentData<Villager>(v).Profession == Profession.Druid) See(Em.GetComponentData<VillagerBody>(v).Position); break;
                case "dragao": if (Dragon.State(Em).Set) See(Dragon.State(Em).Position); break;
                default: return null;
            }
            return found ?? throw new BenchError($"Nenhum {kind} no mapa agora.");
        }

        /// <summary>Os pés sobre o chão nesta coluna: lido do mundo carregado (de cima a partir de
        /// <paramref name="near"/>+24), ou a altura do gerador se a coluna não estiver carregada.</summary>
        public int3 Ground(int2 xz, int near = int.MinValue)
        {
            VoxelReader reader = VoxelReader.Create(Em);
            int top = near != int.MinValue ? near + 24 : 400;
            for (int y = top; y > top - 640; y--)
            {
                var p = new int3(xz.x, y, xz.y);
                if (!reader.IsLoaded(p)) { if (near == int.MinValue) continue; else break; }
                int3 below = p - new int3(0, 1, 0);
                if (!reader.IsLoaded(below)) continue; // pedaço não carregado conta como cheio: não é chão
                if (reader.IsSolid(below) && !reader.IsSolid(p) && !Tree(reader.Block(below))) return p;
            }
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(Em);
            return new int3(xz.x, TerrainGenerator.Column(xz.x, xz.y, ctx).Surface + 1, xz.y); // a coluna tem o cone do vulcão
        }

        // --------------------------------------------------------------- entidades

        public static List<Entity> All<T>(EntityManager em) where T : unmanaged, IComponentData
        {
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<T>());
            using var arr = q.ToEntityArray(Allocator.Temp);
            var list = new List<Entity>(arr.Length);
            foreach (Entity e in arr) list.Add(e);
            return list;
        }

        public Entity TownAt(int index)
        {
            List<Entity> towns = All<Town>(Em);
            towns.Sort((a, b) => DistanceToVillage(a).CompareTo(DistanceToVillage(b)));
            if (towns.Count == 0) throw new BenchError("Não há vilas vizinhas neste mundo.");
            if (index < 1 || index > towns.Count) throw new BenchError($"vizinha{index}: há {towns.Count} vilas vizinhas.");
            return towns[index - 1];
        }

        /// <summary>A vila vizinha cuja linha reta desde a nossa passa mais perto do acampamento orc,
        /// e o ponto dessa linha mais perto dele (para a emboscada na estrada).</summary>
        public Entity TownPastCamp(out int3 spot)
        {
            if (!OrcCamps.Has(Em, out _, out OrcCamp camp)) throw new BenchError("Não há acampamento orc.");
            float2 a = Banner.xz, c = camp.Location;
            Entity best = Entity.Null;
            float bestD = float.MaxValue;
            float2 bestP = default;
            foreach (Entity t in All<Town>(Em))
            {
                float2 b = Em.GetComponentData<Town>(t).Location;
                float2 ab = b - a;
                float k = math.saturate(math.dot(c - a, ab) / math.max(1f, math.lengthsq(ab)));
                float2 p = a + ab * k;
                float d = math.distance(p, c);
                if (d < bestD) { bestD = d; best = t; bestP = p; }
            }
            if (best == Entity.Null) throw new BenchError("Não há vilas vizinhas.");
            spot = Ground((int2)math.round(bestP));
            return best;
        }

        float DistanceToVillage(Entity town)
        {
            int2 at = Em.GetComponentData<Town>(town).Location;
            Entity colony = ColonyEntity;
            if (!Em.HasComponent<ColonyBanner>(colony)) return at.x;
            return math.distance((float2)at, (float2)Em.GetComponentData<ColonyBanner>(colony).Cell.xz);
        }

        /// <summary>A vila vizinha de vila=N (pela distância à nossa, 1 = a mais perto) ou pelo nome.</summary>
        public Entity Town(string key = "vila")
        {
            string s = Str(key, Positional(0, "1"));
            if (DebugBench.Normalize(s) == "acampamento") return TownPastCamp(out _);
            if (int.TryParse(DebugBench.Normalize(s).Replace("vizinha", ""), out int n)) return TownAt(n);
            foreach (Entity t in All<Town>(Em))
                if (DebugBench.Normalize(Em.GetComponentData<Town>(t).Name.ToString()) == DebugBench.Normalize(s)) return t;
            throw new BenchError($"Não achei a vila vizinha \"{s}\".");
        }

        public Entity OutpostAt(int index)
        {
            List<Entity> posts = All<Outpost>(Em);
            if (posts.Count == 0) throw new BenchError("Não há postos avançados.");
            if (index < 1 || index > posts.Count) throw new BenchError($"posto{index}: há {posts.Count} postos.");
            return posts[index - 1];
        }

        /// <summary>Os aldeões da vila (sem mascates), na ordem do Id.</summary>
        public List<Entity> Villagers()
        {
            List<Entity> all = All<Villager>(Em);
            all.RemoveAll(v => Em.GetComponentData<Villager>(v).IsTrader);
            all.Sort((a, b) => Em.GetComponentData<Villager>(a).Id.CompareTo(Em.GetComponentData<Villager>(b).Id));
            return all;
        }

        /// <summary>
        /// Quem: quem=todos, quem=sel (o escolhido na tela), quem=N (o N-ésimo, de 1; -1 é o último), quem=Nome, ou
        /// quem=perto (o mais perto do "aqui"). Sem quem=, <paramref name="fallback"/>.
        /// n= limita quantos.
        /// </summary>
        public List<Entity> Who(string fallback = "1")
        {
            string s = Str("quem", fallback);
            List<Entity> all = Villagers();
            if (all.Count == 0) throw new BenchError("Não há aldeões.");
            string n = DebugBench.Normalize(s);
            var list = new List<Entity>();
            if (n == "todos") list.AddRange(all);
            else if (n == "lutadores")
            {
                // Só quem luta: guardas, arqueiros e cavaleiros.
                list.AddRange(all.FindAll(v => !Em.HasComponent<Child>(v) && Em.GetComponentData<Villager>(v).Profession is Profession.Guard or Profession.Archer or Profession.Knight));
                if (list.Count == 0) throw new BenchError("Não há lutadores (aldeoes n=4 oficio=guarda nivel=2).");
            }
            else if (n == "adultos") list.AddRange(all.FindAll(v => !Em.HasComponent<Child>(v)));
            else if (n == "sel")
            {
                Entity e = DebugBench.SelectedHook?.Invoke() ?? Entity.Null;
                if (e == Entity.Null || !Em.Exists(e)) throw new BenchError("Nenhum aldeão escolhido na tela.");
                list.Add(e);
            }
            else if (n == "perto")
            {
                float3 at = Here ?? (float3)Banner;
                all.Sort((a, b) => math.distance(Em.GetComponentData<VillagerBody>(a).Position, at).CompareTo(math.distance(Em.GetComponentData<VillagerBody>(b).Position, at)));
                list.Add(all[0]);
            }
            else if (int.TryParse(n, out int i))
            {
                if (i < 0) i += all.Count + 1;
                if (i < 1 || i > all.Count) throw new BenchError($"quem={i}: há {all.Count} aldeões.");
                list.Add(all[i - 1]);
            }
            else
            {
                foreach (Entity v in all)
                    if (DebugBench.Normalize(Em.GetComponentData<Villager>(v).Name.ToString()).StartsWith(n, StringComparison.Ordinal)) list.Add(v);
                if (list.Count == 0) throw new BenchError($"Nenhum aldeão chamado \"{s}\".");
            }
            int max = Int("n", int.MaxValue);
            if (list.Count > max) list.RemoveRange(max, list.Count - max);
            return list;
        }

        public string Names(List<Entity> who)
        {
            var names = new List<string>();
            foreach (Entity v in who) names.Add(Em.GetComponentData<Villager>(v).Name.ToString());
            return string.Join(", ", names);
        }

        // --------------------------------------------------------------- nomes do jogo

        static Dictionary<string, Item> s_items;
        static Dictionary<string, Profession> s_professions;

        public static Item ItemNamed(string s)
        {
            if (s_items == null)
            {
                s_items = new Dictionary<string, Item>();
                foreach (Item it in Enum.GetValues(typeof(Item)))
                {
                    if ((int)it >= ItemCatalog.Count) continue;
                    s_items[DebugBench.Normalize(it.ToString())] = it;
                    string name = ItemCatalog.Name(it);
                    if (!string.IsNullOrEmpty(name)) s_items[DebugBench.Normalize(name).Replace(' ', '-')] = it;
                }
            }
            if (s != null && s_items.TryGetValue(DebugBench.Normalize(s).Replace(' ', '-'), out Item item)) return item;
            throw new BenchError($"Item desconhecido: \"{s}\" (nome do jogo sem acento, com hífen: pao, tora, barra-de-ferro; ou o nome do enum).");
        }

        public static Profession ProfessionNamed(string s)
        {
            if (s_professions == null)
            {
                s_professions = new Dictionary<string, Profession>();
                for (int i = 0; i < Professions.Count; i++)
                {
                    var p = (Profession)i;
                    s_professions[DebugBench.Normalize(p.ToString())] = p;
                    s_professions[DebugBench.Normalize(Professions.Name(p)).Replace(' ', '-')] = p;
                }
            }
            if (s != null && s_professions.TryGetValue(DebugBench.Normalize(s).Replace(' ', '-'), out Profession pr)) return pr;
            throw new BenchError($"Ofício desconhecido: \"{s}\".");
        }
    }
}
