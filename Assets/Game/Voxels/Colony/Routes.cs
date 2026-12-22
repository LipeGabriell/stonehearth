using System;
using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Os números da rota por pontos (EXTRA-2). Todos de teste: a spec ainda não foi jogada.</summary>
    public static class RouteRules
    {
        /// <summary>Pontos de passagem num caminho (saída e destino não contam).</summary>
        public const int MaxPoints = 8;
        /// <summary>Blocos em que um ponto clicado fora do chão (água funda, penhasco, rocha) procura chão de pé.</summary>
        public const int SnapReach = 8;
        /// <summary>Em cada coluna, o chão do ponto é procurado até tanto acima ou abaixo da altura clicada
        /// (no mapa, a altura do terreno gerado; as edições podem tê-la mudado).</summary>
        public const int SnapHeight = 16;
        /// <summary>Distância mínima (blocos, em linha reta no chão) entre dois pontos seguidos.</summary>
        public const int MinGap = 6;
        /// <summary>Caminho com mais que isto vezes o tempo da rota livre: a diferença em terracota.</summary>
        public const float DetourWarn = 2f;
        /// <summary>Caminhos guardados por linha de carroça.</summary>
        public const int SavedPerLine = 1;
        /// <summary>Trecho a esta distância de um trecho conhecido pelos orcs: aviso na ficha.</summary>
        public const float KnownWarn = CartRules.KnownReach;
        /// <summary>Os pontos da volta de um grupo que chegou (ataque, socorro, ajuda) valem para quem
        /// volta até tantos dias depois da chegada. PROVISÓRIO: a spec não dá o prazo.</summary>
        public const double ReturnKeepDays = 2.0;
        /// <summary>A viagem é "de volta" quando acaba a até tantos blocos de onde o grupo tinha saído.</summary>
        public const float ReturnReach = 64f;
    }

    /// <summary>Um ponto de passagem de um grupo em viagem (EXTRA-2), na ordem: a célula (já com o chão
    /// achado) e o índice da rota em que ele cai (-1: ainda não planejado).</summary>
    [InternalBufferCapacity(0)]
    public struct TravelVia : IBufferElementData
    {
        public int3 Cell;
        public int Index;
    }

    /// <summary>O caminho guardado de uma linha fixa de carroça (posto, vila vizinha): os pontos, em ordem.</summary>
    [InternalBufferCapacity(0)]
    public struct RouteSaved : IBufferElementData
    {
        public int3 Cell;
    }

    /// <summary>A volta escolhida pelo jogador (Felipe, 22/12): com esta marca no grupo (ou na linha da
    /// carroça), volta pela rota mais rápida que houver; sem ela, pelos mesmos pontos ao contrário.</summary>
    public struct RouteFastReturn : IComponentData { }

    /// <summary>Os pontos da volta de quem chegou por um caminho (ataque, socorro, ajuda, reforço), já na ordem
    /// inversa, até quando valem. Quem volta para a vila usa-os.</summary>
    [InternalBufferCapacity(0)]
    public struct TravelReturn : IBufferElementData
    {
        public int3 Cell;
        /// <summary>De onde o grupo saiu: só uma viagem de volta para perto daqui usa os pontos.</summary>
        public int3 Home;
        public double Until;
    }

    /// <summary>Um trecho de um caminho por pontos, como o planejador o achou (EXTRA-2).</summary>
    public struct RouteStretch
    {
        /// <summary>O índice da rota onde o trecho acaba (-1: sem passagem).</summary>
        public int End;
        public byte Found;
        /// <summary>Sem passagem: o motivo da busca (WalkPlanJob.NoGround: ponto sem chão) e o ponto mais perto alcançado.</summary>
        public int Reason;
        public int3 Nearest;
        /// <summary>Sem passagem de carroça por água funda: o vão de água (0: falta rampa).</summary>
        public int Gap;
        public int3 From, To;
        /// <summary>Blocos andados e segundos (a pé: blocos ÷ o passo do aldeão; de carroça: o passo de cada chão).</summary>
        public float Blocks, Seconds;
        /// <summary>Passos sobre estrada, trilha e campo; vaus; degraus de 2 a abrir.</summary>
        public int Road, Trail, Field, Fords, Opens;
        /// <summary>Blocos de escada novos e as toras deles.</summary>
        public int Ladder, Logs;

        /// <summary>Sem passagem porque o ponto não tem chão de pé perto.</summary>
        public bool NoGround => Found == 0 && Reason == WalkPlanJob.NoGround;

        /// <summary>O chão que domina no trecho: 0 campo, 1 trilha, 2 estrada.</summary>
        public int Ground => Road >= Trail && Road >= Field ? 2 : Trail >= Field ? 1 : 0;
    }

    /// <summary>
    /// A rota por pontos (EXTRA-2): o jogador marca até 8 pontos e o grupo da vila que ele manda passa
    /// por eles em ordem. O planejamento é o de sempre (WalkPlanJob), trecho por trecho, em segundo
    /// plano; aqui ficam as ordens (com que pontos mandar, mudar na estrada, guardar na linha), as
    /// regras do cursor e o save.
    /// </summary>
    public static class Routes
    {
        /// <summary>
        /// Manda um grupo por estes pontos: todo grupo da vila criado dentro de <paramref name="send"/>
        /// (a ordem que o jogador deu: atacar, expedição, carroça, reforço...) passa por eles. Orcs e
        /// vizinhos nunca. Sem pontos, é a rota livre de sempre.
        /// </summary>
        public static T With<T>(EntityManager em, IReadOnlyList<int3> points, Func<T> send, bool fastReturn = false)
        {
            TravelSystem travel = em.World.GetExistingSystemManaged<TravelSystem>();
            if (travel == null || points == null || points.Count == 0) return send();
            travel.Arm(points, fastReturn);
            try { return send(); }
            finally { travel.Arm(null); }
        }

        /// <summary>Por que estes pontos não servem (null: servem): no máximo MaxPoints, e dois seguidos a pelo menos MinGap.</summary>
        public static string Check(IReadOnlyList<int3> points)
        {
            if (points == null) return null;
            if (points.Count > RouteRules.MaxPoints) return $"no máximo {RouteRules.MaxPoints} pontos";
            for (int i = 1; i < points.Count; i++)
                if (TooClose(points[i - 1], points[i])) return $"pontos {i} e {i + 1} a menos de {RouteRules.MinGap} blocos";
            return null;
        }

        public static bool TooClose(int3 a, int3 b) => math.distance((float2)a.xz, (float2)b.xz) < RouteRules.MinGap;

        /// <summary>
        /// O cursor (regras 2 e 3): um ponto clicado vira chão de pé, o mais perto a até SnapReach
        /// (fora de água funda). Onde o chão não está carregado (o mapa), o ponto fica como está e o
        /// planejador acha o chão dele. Falso, e o motivo, quando não há chão perto ou o ponto fica
        /// perto demais do anterior.
        /// </summary>
        public static bool Snap(EntityManager em, int3 at, int3? previous, out int3 feet, out string why)
        {
            why = null;
            feet = at;
            VoxelReader reader = VoxelReader.Create(em);
            if (reader.IsLoaded(at))
            {
                bool found = false;
                for (int r = 0; r <= RouteRules.SnapReach && !found; r++)
                for (int dz = -r; dz <= r && !found; dz++)
                for (int dx = -r; dx <= r && !found; dx++)
                {
                    if (math.max(math.abs(dx), math.abs(dz)) != r) continue;
                    for (int d = 0; d <= 2 * CharacterScale.MaxClimb && !found; d++)
                    for (int s = 0; s < 2 && !found; s++)
                    {
                        if (d == 0 && s == 1) continue;
                        int3 c = new int3(at.x + dx, at.y + (s == 0 ? -d : d), at.z + dz);
                        if (!Nav.IsWalkable(ref reader, c) || reader.Water(c + new int3(0, 1, 0)) != 0) continue;
                        feet = c;
                        found = true;
                    }
                }
                if (!found) { why = $"sem chão de pé a até {RouteRules.SnapReach} blocos"; return false; }
            }
            if (previous.HasValue && TooClose(previous.Value, feet)) { why = $"a menos de {RouteRules.MinGap} blocos do ponto anterior"; return false; }
            return true;
        }

        /// <summary>Regra 4: só onde o mapa desenha (região já vista, ou o chão carregado agora).</summary>
        public static bool Drawn(EntityManager em, int3 at)
        {
            VoxelReader reader = VoxelReader.Create(em);
            if (reader.IsLoaded(at)) return true;
            Entity colony = Colony.Ensure(em);
            int2 region = Regions.Of(at.xz);
            if (em.HasComponent<ColonyBanner>(colony) && Regions.Of(em.GetComponentData<ColonyBanner>(colony).Cell.xz).Equals(region)) return true;
            return Journeys.Known(em, colony, region);
        }

        /// <summary>Os pontos de um grupo em viagem (vazio: rota livre).</summary>
        public static void Points(EntityManager em, Entity group, List<int3> into)
        {
            into.Clear();
            if (!em.Exists(group) || !em.HasBuffer<TravelVia>(group)) return;
            foreach (TravelVia v in em.GetBuffer<TravelVia>(group, true)) into.Add(v.Cell);
        }

        /// <summary>Quantos pontos o grupo já passou (o primeiro da fila passou deles).</summary>
        public static int Passed(EntityManager em, Entity group)
        {
            if (!em.Exists(group) || !em.HasBuffer<TravelVia>(group) || !em.HasComponent<TravelGroup>(group)) return 0;
            float progress = em.GetComponentData<TravelGroup>(group).Progress;
            int n = 0;
            foreach (TravelVia v in em.GetBuffer<TravelVia>(group, true)) if (v.Index >= 0 && v.Index <= progress) n++;
            return n;
        }

        /// <summary>
        /// Regra 13: novos pontos para um grupo da vila já na estrada. Os que ele já passou ficam; os
        /// outros dão lugar aos novos, e a rota é planejada de novo a partir do último da fila (o grupo
        /// espera parado, como no caminho cortado). Falso, e o motivo, quando não dá.
        /// </summary>
        public static bool Change(EntityManager em, Entity group, IReadOnlyList<int3> points, out string why)
        {
            why = null;
            if (!em.Exists(group) || !em.HasComponent<TravelGroup>(group)) { why = "o grupo não está na estrada"; return false; }
            TravelGroup t = em.GetComponentData<TravelGroup>(group);
            if (t.Faction != TravelFaction.Village) { why = "só grupos da vila"; return false; }
            why = Check(points);
            if (why != null) return false;
            if (!em.HasBuffer<TravelVia>(group)) em.AddBuffer<TravelVia>(group);
            DynamicBuffer<TravelVia> via = em.GetBuffer<TravelVia>(group);
            int tail = TravelSystem.TailOf(em, group);
            for (int i = via.Length - 1; i >= 0; i--)
                if (via[i].Index < 0 || via[i].Index > tail || t.State == TravelState.Planning) via.RemoveAt(i);
            if (points != null) foreach (int3 p in points) via.Add(new TravelVia { Cell = p, Index = -1 });
            if (t.State != TravelState.Planning)
            {
                t.Replanning = true;
                em.SetComponentData(group, t);
            }
            // Planejando ainda: o planejamento recomeça com os pontos novos.
            em.World.GetExistingSystemManaged<TravelSystem>()?.Replan(group);
            return true;
        }

        // ------------------------------------------------------------------ linha fixa da carroça

        /// <summary>Regra 11: guarda o caminho na linha (um por linha); vale para toda viagem dela até apagar.</summary>
        public static void Keep(EntityManager em, Entity line, IReadOnlyList<int3> points, bool fastReturn = false)
        {
            if (!em.Exists(line)) return;
            FastReturn(em, line, fastReturn);
            DynamicBuffer<RouteSaved> saved = em.HasBuffer<RouteSaved>(line) ? em.GetBuffer<RouteSaved>(line) : em.AddBuffer<RouteSaved>(line);
            saved.Clear();
            if (points == null) return;
            for (int i = 0; i < points.Count && i < RouteRules.MaxPoints; i++) saved.Add(new RouteSaved { Cell = points[i] });
        }

        /// <summary>Marca a volta de um grupo ou de uma linha: a mais rápida (true) ou pelos mesmos pontos.</summary>
        public static void FastReturn(EntityManager em, Entity e, bool fast)
        {
            if (fast && !em.HasComponent<RouteFastReturn>(e)) em.AddComponent<RouteFastReturn>(e);
            else if (!fast && em.HasComponent<RouteFastReturn>(e)) em.RemoveComponent<RouteFastReturn>(e);
        }

        public static void Forget(EntityManager em, Entity line)
        {
            if (em.Exists(line) && em.HasBuffer<RouteSaved>(line)) em.GetBuffer<RouteSaved>(line).Clear();
        }

        /// <summary>O caminho guardado de uma linha (vazio: rota livre).</summary>
        public static void Kept(EntityManager em, Entity line, List<int3> into)
        {
            into.Clear();
            if (line == Entity.Null || !em.Exists(line) || !em.HasBuffer<RouteSaved>(line)) return;
            foreach (RouteSaved s in em.GetBuffer<RouteSaved>(line, true)) into.Add(s.Cell);
        }

        // ------------------------------------------------------------------ textos

        /// <summary>O nome de um trecho: "saída–1", "2–3", "4–destino".</summary>
        public static string StretchName(int k, int points) =>
            $"{(k == 0 ? "saída" : k.ToString())}–{(k >= points ? "destino" : (k + 1).ToString())}";

        /// <summary>Por que um trecho não passa, em poucas palavras.</summary>
        public static string Why(in RouteStretch s, bool cart)
        {
            if (s.Found != 0) return null;
            if (s.NoGround) return "ponto sem chão";
            if (!cart) return "sem caminho";
            return s.Gap > 0 ? $"falta ponte · vão de {s.Gap}" : "falta rampa";
        }

        /// <summary>Horas e minutos de jogo de tantos segundos ("5 h", "40 min", "2 h 10").</summary>
        public static string Hours(float seconds)
        {
            float hours = seconds / (WorldTime.DayLength / 24f);
            int minutes = (int)math.round(hours * 60f);
            if (minutes < 60) return $"{math.max(1, minutes)} min";
            int h = minutes / 60, m = minutes % 60;
            return m == 0 ? $"{h} h" : $"{h} h {m:00}";
        }

        // ------------------------------------------------------------------ save

        [Serializable]
        public sealed class LineSave
        {
            /// <summary>1 vila vizinha, 2 posto (pelo nome), como as carroças.</summary>
            public int kind;
            public string name;
            public bool fast;
            public List<GameSave.V3> points = new List<GameSave.V3>();
        }

        [Serializable]
        public sealed class ReturnSave
        {
            public int villager;
            public double until;
            public GameSave.V3 home;
            public List<GameSave.V3> points = new List<GameSave.V3>();
        }

        [Serializable]
        public sealed class RouteSave
        {
            public List<LineSave> lines = new List<LineSave>();
            public List<ReturnSave> returns = new List<ReturnSave>();
        }

        public static RouteSave Capture(EntityManager em)
        {
            var dto = new RouteSave();
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<RouteSaved>()))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                {
                    DynamicBuffer<RouteSaved> saved = em.GetBuffer<RouteSaved>(e, true);
                    if (saved.Length == 0) continue;
                    TravelSystem.OwnerOf(em, e, out int kind, out string name);
                    if (kind == 0) continue;
                    var line = new LineSave { kind = kind, name = name, fast = em.HasComponent<RouteFastReturn>(e) };
                    foreach (RouteSaved s in saved) line.points.Add(new GameSave.V3(s.Cell));
                    dto.lines.Add(line);
                }
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<TravelReturn>(), ComponentType.ReadOnly<Villager>()))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity v in all)
                {
                    DynamicBuffer<TravelReturn> back = em.GetBuffer<TravelReturn>(v, true);
                    if (back.Length == 0) continue;
                    var r = new ReturnSave { villager = em.GetComponentData<Villager>(v).Id, until = back[0].Until, home = new GameSave.V3(back[0].Home) };
                    foreach (TravelReturn p in back) r.points.Add(new GameSave.V3(p.Cell));
                    dto.returns.Add(r);
                }
            return dto;
        }

        /// <summary>De volta, depois das linhas (postos, vilas) e dos moradores.</summary>
        public static void Restore(EntityManager em, RouteSave dto)
        {
            if (dto == null) return;
            if (dto.lines != null)
                foreach (LineSave line in dto.lines)
                {
                    Entity owner = TravelSystem.FindOwner(em, line.kind, line.name);
                    if (owner == Entity.Null) continue;
                    var points = new List<int3>();
                    foreach (GameSave.V3 p in line.points) points.Add(p.I);
                    Keep(em, owner, points, line.fast);
                }
            if (dto.returns != null)
                foreach (ReturnSave r in dto.returns)
                {
                    Entity v = ColonyLog.Find(em, r.villager);
                    if (v == Entity.Null || !em.Exists(v)) continue;
                    DynamicBuffer<TravelReturn> back = em.HasBuffer<TravelReturn>(v) ? em.GetBuffer<TravelReturn>(v) : em.AddBuffer<TravelReturn>(v);
                    back.Clear();
                    foreach (GameSave.V3 p in r.points) back.Add(new TravelReturn { Cell = p.I, Home = r.home.I, Until = r.until });
                }
        }
    }
}
