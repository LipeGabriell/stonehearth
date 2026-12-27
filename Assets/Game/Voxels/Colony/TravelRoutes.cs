using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// A rota por pontos na estrada (EXTRA-2): o grupo da vila com pontos planeja trecho por trecho no
    /// mesmo job de sempre (WalkPlanJob.Via), sabe onde cada ponto cai na rota (TravelVia.Index), num
    /// caminho cortado planeja de novo só até o ponto depois do corte, na meia-volta leva os pontos
    /// passados em ordem inversa, e quem chegou por pontos volta por eles. A ficha do caminho pede a
    /// rota com os números de cada trecho e a rota livre, para comparar (<see cref="Preview"/>).
    /// </summary>
    public partial class TravelSystem
    {
        /// <summary>Os pontos da ordem que o jogador está dando (Routes.With), ou null.</summary>
        List<int3> _armed;
        bool _armedFast;
        readonly List<int3> _via = new List<int3>();
        readonly List<int3> _rest = new List<int3>();
        /// <summary>O índice da rota onde o caminho foi achado cortado (int.MaxValue: não se sabe; tudo de novo).</summary>
        int _cutAt = int.MaxValue;

        // O que o último plano terminado trouxe dos pontos (Finish lê depois de soltar o plano).
        readonly List<int3> _viaCells = new List<int3>();
        readonly List<int> _viaEnds = new List<int>();
        int _viaFirst, _viaSplice = -1, _viaTarget = -1, _viaFailed, _viaFailedReason, _viaPoints;

        /// <summary>Routes.With: os grupos da vila criados até desarmar passam por estes pontos.</summary>
        internal void Arm(IReadOnlyList<int3> points, bool fastReturn = false)
        {
            _armed = points == null ? null : new List<int3>(points);
            _armedFast = fastReturn;
        }

        /// <summary>Os pontos mudaram (Routes.Change): o plano em curso não vale mais; Plans começa outro.</summary>
        internal void Replan(Entity g) => Drop(g);

        static string MissingLogs(int n) => n == 1 ? "falta 1 tora para a escada" : $"faltam {n} toras para a escada";

        /// <summary>Os pontos de um grupo novo da vila: os da ordem do jogador; senão os guardados na linha
        /// da carroça; senão, para quem volta para a vila, os da volta de quem chegou por pontos.</summary>
        void AttachVia(Entity group, IReadOnlyList<Entity> members, Entity owner, TravelErrand errand)
        {
            EntityManager em = EntityManager;
            _via.Clear();
            bool fast = false;
            if (_armed != null && _armed.Count > 0) { _via.AddRange(_armed); fast = _armedFast; }
            else if (owner != Entity.Null)
            {
                // A linha vai e volta pelo mesmo caminho: na volta, os pontos ao contrário (o primeiro é o mais perto da saída).
                Routes.Kept(em, owner, _via);
                TravelGroup t = em.GetComponentData<TravelGroup>(group);
                if (_via.Count > 1 && math.distancesq((float3)t.From, (float3)_via[_via.Count - 1]) < math.distancesq((float3)t.From, (float3)_via[0]))
                {
                    if (em.HasComponent<RouteFastReturn>(owner)) return; // a volta mais rápida: a rota livre
                    _via.Reverse();
                }
                fast = em.HasComponent<RouteFastReturn>(owner);
                if (fast && _via.Count == 1)
                {
                    // Um ponto só não diz o sentido: é volta quando a viagem se aproxima do estandarte.
                    Entity colony = Colony.Ensure(em);
                    if (em.HasComponent<ColonyBanner>(colony))
                    {
                        float3 banner = em.GetComponentData<ColonyBanner>(colony).Cell;
                        if (math.distancesq(banner, (float3)t.To) < math.distancesq(banner, (float3)t.From)) return;
                    }
                }
            }
            if (_via.Count == 0 && owner == Entity.Null && errand is TravelErrand.Home or TravelErrand.None)
            {
                double now = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;
                int3 to = em.GetComponentData<TravelGroup>(group).To;
                foreach (Entity m in members)
                {
                    if (!em.Exists(m) || !em.HasBuffer<TravelReturn>(m)) continue;
                    DynamicBuffer<TravelReturn> back = em.GetBuffer<TravelReturn>(m);
                    if (_via.Count == 0 && back.Length > 0 && back[0].Until >= now
                        && (errand == TravelErrand.Home || math.distance((float2)back[0].Home.xz, (float2)to.xz) <= RouteRules.ReturnReach))
                        foreach (TravelReturn r in back) _via.Add(r.Cell);
                }
                foreach (Entity m in members) if (em.Exists(m) && em.HasBuffer<TravelReturn>(m)) em.GetBuffer<TravelReturn>(m).Clear();
            }
            if (_via.Count == 0) return;
            Routes.FastReturn(em, group, fast);
            DynamicBuffer<TravelVia> via = em.AddBuffer<TravelVia>(group);
            for (int i = 0; i < _via.Count && i < RouteRules.MaxPoints; i++) via.Add(new TravelVia { Cell = _via[i], Index = -1 });
        }

        /// <summary>
        /// Os pontos que a busca de um grupo passa: na primeira rota, todos. Num corte, os que faltam
        /// até o primeiro ponto depois do corte (target), que já está na rota: a busca vai só até ele
        /// (splice: o índice dele na rota velha) e o resto da rota fica. Sem saber onde é o corte, com
        /// pontos mudados ou ainda não planejados, todos os que faltam até o destino.
        /// </summary>
        void PlanVia(Entity g, int tail, int cutAt, ref int3 to, List<int3> via, out int first, out int splice, out int target)
        {
            via.Clear();
            first = 0;
            splice = -1;
            target = -1;
            EntityManager em = EntityManager;
            if (!em.HasBuffer<TravelVia>(g)) return;
            DynamicBuffer<TravelVia> points = em.GetBuffer<TravelVia>(g);
            if (tail < 0)
            {
                foreach (TravelVia p in points) via.Add(p.Cell);
                return;
            }
            int unpassed = -1;
            bool unplanned = false;
            for (int j = 0; j < points.Length; j++)
            {
                if (points[j].Index >= 0 && points[j].Index <= tail) continue;
                if (unpassed < 0) unpassed = j;
                if (points[j].Index < 0) unplanned = true;
            }
            if (unpassed < 0) return; // todos passados: até o destino, livre
            first = unpassed;
            if (!unplanned && cutAt != int.MaxValue)
                for (int j = unpassed; j < points.Length; j++)
                    if (points[j].Index >= cutAt) { target = j; break; }
            int end = target >= 0 ? target : points.Length;
            for (int j = unpassed; j < end; j++) via.Add(points[j].Cell);
            if (target < 0) return;
            to = points[target].Cell;
            splice = points[target].Index;
        }

        /// <summary>O que o plano trouxe dos pontos, antes de ele ser solto.</summary>
        void TakeVia(Pending p)
        {
            _viaCells.Clear();
            _viaEnds.Clear();
            _viaPoints = p.Via.IsCreated ? p.Via.Length : 0;
            for (int i = 0; i < _viaPoints; i++)
            {
                _viaCells.Add(p.Via[i]);
                _viaEnds.Add(p.Stretches.IsCreated && i < p.Stretches.Length ? p.Stretches[i].End : -1);
            }
            _viaFirst = p.FirstVia;
            _viaSplice = p.Splice;
            _viaTarget = p.Target;
            _viaFailed = p.Result[WalkPlanJob.FailedStretch];
            _viaFailedReason = _viaFailed > 0 && p.Stretches.IsCreated && _viaFailed - 1 < p.Stretches.Length ? p.Stretches[_viaFailed - 1].Reason : p.Result[WalkPlanJob.Reason];
        }

        /// <summary>Sem rota com pontos: o trecho que falhou na frente do motivo ("trecho 2–3: sem caminho").</summary>
        string StretchWhy(string why)
        {
            if (_viaPoints == 0 || _viaFailed <= 0) return why;
            int k = _viaFailed - 1;
            if (_viaFailedReason == WalkPlanJob.NoGround) return $"ponto {k + 1} sem chão de pé a até {RouteRules.SnapReach} blocos";
            return $"trecho {Routes.StretchName(k, _viaPoints)}: {why}";
        }

        /// <summary>Onde cada ponto planejado caiu na rota: start é o índice da rota em que a rota nova
        /// começa (0 na primeira). Num corte só até o ponto alvo, os seguintes andam junto com o resto.</summary>
        void ViaPlanned(Entity g, int start, int splice, int added)
        {
            EntityManager em = EntityManager;
            if (!em.HasBuffer<TravelVia>(g)) return;
            DynamicBuffer<TravelVia> via = em.GetBuffer<TravelVia>(g);
            for (int i = 0; i < _viaCells.Count && _viaFirst + i < via.Length; i++)
            {
                TravelVia v = via[_viaFirst + i];
                v.Cell = _viaCells[i];
                v.Index = _viaEnds[i] >= 0 ? start + _viaEnds[i] : -1;
                via[_viaFirst + i] = v;
            }
            if (splice < 0 || _viaTarget < 0 || _viaTarget >= via.Length) return;
            int at = start + added, delta = at - splice;
            for (int j = _viaTarget; j < via.Length; j++)
            {
                TravelVia v = via[j];
                if (j == _viaTarget) v.Index = at;
                else if (v.Index >= 0) v.Index += delta;
                via[j] = v;
            }
        }

        /// <summary>
        /// A rota nova de um caminho cortado posta no lugar: da célula do último da fila em diante. Com
        /// pontos, os da frente da fila voltam pela própria fila até ele (ninguém salta de lugar) e,
        /// num corte só até o próximo ponto, o resto da rota velha segue dele. Falso quando o ponto
        /// alvo mudou de lugar (o chão dele saiu): então a rota toda é planejada de novo.
        /// </summary>
        bool Spliced(Entity g, ref TravelGroup t, int tail)
        {
            EntityManager em = EntityManager;
            DynamicBuffer<TravelStep> road = em.GetBuffer<TravelStep>(g);
            tail = math.clamp(tail, 0, road.Length - 1);
            bool via = (em.HasBuffer<TravelVia>(g) && em.GetBuffer<TravelVia>(g).Length > 0) || em.HasComponent<RouteFastReturn>(g);
            int splice = _viaSplice;
            if (splice >= 0 && (splice >= road.Length || !_plan[_plan.Count - 1].Equals(road[splice].Cell)))
            {
                DynamicBuffer<TravelVia> points = em.GetBuffer<TravelVia>(g);
                for (int i = 0; i < points.Length; i++)
                    if (points[i].Index > tail) { TravelVia v = points[i]; v.Index = -1; points[i] = v; }
                t.Replanning = true;
                return false;
            }
            _rest.Clear();
            if (splice >= 0) for (int i = splice + 1; i < road.Length; i++) _rest.Add(road[i].Cell);
            int lead = via ? math.clamp((int)t.Progress, tail, road.Length - 1) : tail;
            // A fila para na célula inteira do primeiro (ninguém anda mais que uma célula) e volta por ela.
            if (via) t.Progress = lead;
            road.ResizeUninitialized(lead + 1);
            for (int i = lead - 1; i >= tail; i--) road.Add(road[i]);
            int start = road.Length - 1;
            for (int i = 1; i < _plan.Count; i++) road.Add(new TravelStep { Cell = _plan[i] });
            foreach (int3 c in _rest) road.Add(new TravelStep { Cell = c });
            if (via) ViaPlanned(g, start, splice, _plan.Count - 1);
            return true;
        }

        /// <summary>Meia-volta: os pontos já passados, em ordem inversa, nos índices da rota de volta; os da frente saem.</summary>
        void ViaTurned(Entity g, int lead)
        {
            EntityManager em = EntityManager;
            Routes.FastReturn(em, g, false);
            if (!em.HasBuffer<TravelVia>(g)) return;
            DynamicBuffer<TravelVia> via = em.GetBuffer<TravelVia>(g);
            var back = new List<TravelVia>();
            for (int i = via.Length - 1; i >= 0; i--)
                if (via[i].Index >= 0 && via[i].Index <= lead) back.Add(new TravelVia { Cell = via[i].Cell, Index = lead - via[i].Index });
            via.Clear();
            foreach (TravelVia v in back) via.Add(v);
        }

        /// <summary>
        /// O recado cumprido no destino: meia-volta, e na volta escolhida como a mais rápida a rota livre
        /// até em casa é planejada dali (o grupo espera por ela; sem rota livre, volta por onde veio).
        /// </summary>
        void TurnHome(Entity g, ref TravelGroup t, string destination, in VoxelWorldConfig config)
        {
            bool fast = EntityManager.HasComponent<RouteFastReturn>(g) && EntityManager.HasBuffer<TravelVia>(g);
            TurnBack(g, ref t, destination, config); // tira a marca: chamado de volta, vem por onde foi
            if (!fast) return;
            Routes.FastReturn(EntityManager, g, true);
            EntityManager.GetBuffer<TravelVia>(g).Clear();
            t.Replanning = true;
        }

        /// <summary>Regra 12: quem chegou por pontos a um ataque, socorro, ajuda ou reforço volta pelos mesmos, ao contrário.</summary>
        void KeepReturn(Entity g, in TravelGroup t, List<Entity> walkers)
        {
            EntityManager em = EntityManager;
            if (t.Homeward || t.Faction != TravelFaction.Village || !(t.Errand is TravelErrand.Assault or TravelErrand.Rescue or TravelErrand.Help or TravelErrand.None)) return;
            if (em.HasComponent<TravelCart>(g) || em.HasComponent<RouteFastReturn>(g)) return; // a carroça tem a linha; a volta mais rápida é a livre
            if (!em.HasBuffer<TravelVia>(g) || em.GetBuffer<TravelVia>(g).Length == 0) return;
            // Quem chega em casa não volta mais: nada a guardar.
            Entity colony = Colony.Ensure(em);
            if (em.HasComponent<ColonyBanner>(colony)
                && math.distance((float2)em.GetComponentData<ColonyBanner>(colony).Cell.xz, (float2)t.To.xz) <= RouteRules.ReturnReach
                && math.distance((float2)t.From.xz, (float2)t.To.xz) > RouteRules.ReturnReach) return;
            _via.Clear();
            foreach (TravelVia v in em.GetBuffer<TravelVia>(g)) _via.Add(v.Cell);
            _via.Reverse();
            double until = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds + RouteRules.ReturnKeepDays * WorldTime.DayLength;
            foreach (Entity m in walkers)
            {
                if (!em.Exists(m) || !em.HasComponent<Villager>(m)) continue;
                DynamicBuffer<TravelReturn> back = em.HasBuffer<TravelReturn>(m) ? em.GetBuffer<TravelReturn>(m) : em.AddBuffer<TravelReturn>(m);
                back.Clear();
                foreach (int3 c in _via) back.Add(new TravelReturn { Cell = c, Home = t.From, Until = until });
            }
        }

        // ------------------------------------------------------------------ a ficha do caminho

        /// <summary>O caminho por pontos e a rota livre, com os números de cada trecho (a ficha do caminho).</summary>
        public sealed class RoutePreview
        {
            public bool Cart;
            /// <summary>Os pontos com o chão achado.</summary>
            public readonly List<int3> Points = new List<int3>();
            public readonly List<RouteStretch> Stretches = new List<RouteStretch>();
            /// <summary>O trecho passa a até KnownWarn de um trecho conhecido pelos orcs.</summary>
            public readonly List<bool> Known = new List<bool>();
            public readonly List<int3> Route = new List<int3>(), Free = new List<int3>();
            public bool Found, FreeFound, FreeKnown;
            /// <summary>Trechos sem passagem.</summary>
            public int Failed;
            public float Seconds, Blocks, FreeSeconds, FreeBlocks;
            public int Logs, Ladder;
        }

        Pending _preview, _previewFree;
        int _previewTicket;
        bool _previewCart;
        readonly List<int3> _previewVia = new List<int3>();

        /// <summary>Começa a planejar a ficha do caminho (em segundo plano); o anterior é deixado. O número
        /// que volta é o que se pergunta em <see cref="PreviewResult"/>.</summary>
        public int Preview(int3 from, int3 to, IReadOnlyList<int3> points, bool cart)
        {
            DropPreview();
            if (!CanPlan) return 0;
            _previewVia.Clear();
            if (points != null) _previewVia.AddRange(points);
            _preview = Start(from, to, !cart, cart, -1, via: _previewVia, stats: true);
            _previewFree = Start(from, to, !cart, cart, -1, stats: true);
            _previewCart = cart;
            return ++_previewTicket;
        }

        /// <summary>Waiting enquanto planeja; Found com a ficha preenchida; None para um número velho.</summary>
        public RouteAnswer PreviewResult(int ticket, RoutePreview into)
        {
            if (ticket != _previewTicket || _preview == null || _previewFree == null) return RouteAnswer.None;
            if (!_preview.Handle.IsCompleted || !_previewFree.Handle.IsCompleted) return RouteAnswer.Waiting;
            _preview.Handle.Complete();
            _previewFree.Handle.Complete();
            into.Cart = _previewCart;
            into.Points.Clear();
            into.Stretches.Clear();
            into.Known.Clear();
            into.Route.Clear();
            into.Free.Clear();
            for (int i = 0; i < _preview.Via.Length; i++) into.Points.Add(_preview.Via[i]);
            into.Found = _preview.Result[WalkPlanJob.Found] != 0;
            for (int i = 0; i < _preview.Route.Length; i++) into.Route.Add(_preview.Route[i]);
            into.FreeFound = _previewFree.Result[WalkPlanJob.Found] != 0;
            for (int i = 0; i < _previewFree.Route.Length; i++) into.Free.Add(_previewFree.Route[i]);
            into.Failed = 0;
            into.Seconds = into.Blocks = 0f;
            into.Logs = into.Ladder = 0;
            DynamicBuffer<OrcRoadKnown> known = Ambushes.Known(EntityManager);
            int start = 0;
            for (int k = 0; k < _preview.Stretches.Length; k++)
            {
                RouteStretch s = _preview.Stretches[k];
                into.Stretches.Add(s);
                if (s.Found == 0) into.Failed++;
                into.Seconds += s.Seconds;
                into.Blocks += s.Blocks;
                into.Logs += s.Logs;
                into.Ladder += s.Ladder;
                bool near = false;
                if (s.Found != 0 && into.Found) near = Near(known, into.Route, start, s.End);
                into.Known.Add(near);
                if (s.End >= 0) start = s.End;
            }
            RouteStretch free = _previewFree.Stretches.Length > 0 ? _previewFree.Stretches[0] : default;
            into.FreeSeconds = free.Seconds;
            into.FreeBlocks = free.Blocks;
            into.FreeKnown = into.FreeFound && Near(known, into.Free, 0, into.Free.Count - 1);
            DropPreview();
            return RouteAnswer.Found;
        }

        static bool Near(DynamicBuffer<OrcRoadKnown> known, List<int3> route, int from, int to)
        {
            if (known.Length == 0) return false;
            for (int i = math.max(0, from); i <= to && i < route.Count; i++)
                foreach (OrcRoadKnown k in known)
                    if (math.distance((float2)route[i].xz, (float2)k.Cell.xz) <= RouteRules.KnownWarn) return true;
            return false;
        }

        /// <summary>A ficha fechou: o plano dela, se ainda corre, é solto quando acabar.</summary>
        public void DropPreview()
        {
            foreach (Pending p in new[] { _preview, _previewFree })
            {
                if (p == null) continue;
                if (p.Handle.IsCompleted) p.Dispose();
                else _orphans.Add(p);
            }
            _preview = _previewFree = null;
        }

        void DisposePreview()
        {
            _preview?.Dispose();
            _previewFree?.Dispose();
            _preview = _previewFree = null;
            _wayHome?.Dispose(); // EXTRA-4
            _wayHome = null;
        }
    }
}
