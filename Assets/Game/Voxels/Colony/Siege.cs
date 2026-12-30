using System.Collections.Generic;
using System.Runtime.InteropServices;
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
    /// Os números do cerco (22/12, princípio do Felipe: nenhuma construção do jogador deixa a vila, o
    /// posto ou a cidade fora de alcance). Os segundos são de um orc comum; vários no mesmo trecho somam.
    /// </summary>
    public static class SiegeRules
    {
        /// <summary>Abrir uma camada na altura do corpo (o escavador leva Combat.UnskilledDigging vezes menos).</summary>
        public const float WoodSeconds = 28f, EarthSeconds = 20f, StoneSeconds = 84f;
        /// <summary>O chefe abre só um pouco mais rápido que um orc comum.</summary>
        public const float ChiefFactor = 1.5f;
        /// <summary>Tirar do caminho uma peça que não é porta nem portão (móvel, máquina, poço).</summary>
        public const float ObjectSeconds = 15f;
        /// <summary>Um degrau de escada; o escalador põe tantas vezes mais rápido. Um só põe a escada de cada vez.</summary>
        public const float RungSeconds = 8f, ClimberFactor = 4f;
        /// <summary>Uma tora da passagem sobre água, lava ou vão (ou uma pedra, junto da lava).</summary>
        public const float PassageSeconds = 6f;
        /// <summary>Quantos trabalham no mesmo trecho ao mesmo tempo (é a largura de uma abertura).</summary>
        public const int MostAtWork = 3;
        /// <summary>A escada alcança muro até tantos blocos; mais alto, eles abrem a base. Só quando não
        /// há outro jeito (um pilar) a escada vai até TallLadder.</summary>
        public const int LadderReach = 8, TallLadder = 96;
        /// <summary>De quão perto se trabalha no trecho (blocos).</summary>
        public const float WorkReach = 2.5f, WorkHeight = 3f;
        /// <summary>Porta e portão primeiro: no plano, o tempo deles conta só esta parte.</summary>
        public const float GateShare = 0.5f;
        /// <summary>Quem quer chegar a um ponto a até tantos blocos de um cerco em andamento ajuda nele.</summary>
        public const float SharedReach = 48f;
        /// <summary>O plano olha até tantos blocos em volta da reta, e tantas células.</summary>
        public const int Margin = 64, Budget = 200000;
        /// <summary>Sem ninguém trabalhando nem chegando por tantos segundos, o plano é refeito.</summary>
        public const float StuckSeconds = 15f;
        /// <summary>Sem plano nenhum, tenta de novo depois de tantos segundos.</summary>
        public const float RetrySeconds = 30f;
        /// <summary>Um cerco que ninguém procura há tantos segundos é esquecido.</summary>
        public const float ForgetSeconds = 60f;
        /// <summary>Células do plano andadas de cada vez (depois, procura o caminho direto de novo).</summary>
        public const int March = 64;
    }

    /// <summary>O que um passo do plano pede: só andar, abrir (parede, chão, porta, peça), pôr uma tora
    /// sob os pés, ou uma escada.</summary>
    public enum SiegeWork : byte { Walk, Open, Passage, Ladder }

    public struct SiegeStep
    {
        public int3 From, Cell;
        public SiegeWork Work;
        /// <summary>Segundos de um orc comum: o que depende da ferramenta (parede ou degraus) e o resto.</summary>
        public float Seconds, Other;
    }

    /// <summary>
    /// O caminho de um bando até o alvo quando não há caminho: o mais rápido somando a caminhada e o
    /// trabalho (abrir parede, cavar degrau, escada, passagem de toras). Corre fora do quadro, sobre uma
    /// cópia das edições, da água e das peças (como WalkPlanJob).
    /// </summary>
    [BurstCompile(CompileSynchronously = true)]
    struct SiegeJob : IJob
    {
        public CartSurface Surface;
        /// <summary>Peças no caminho: porta e portão (segundos de arrombar, positivo) e o resto (negativo).</summary>
        [ReadOnly] public NativeHashMap<int3, float> Things;
        [ReadOnly] public NativeHashSet<int3> Lava;
        /// <summary>A água das áreas carregadas: onde começa cada subchunk em WaterCells.</summary>
        [ReadOnly] public NativeHashMap<int3, int> WaterAt;
        [ReadOnly] public NativeArray<WaterCell> WaterCells;
        public int3 From, Goal;
        /// <summary>A força do bando em cada trabalho (orcs comuns somados).</summary>
        public float Dig, Climb, Hands;
        public NativeList<SiegeStep> Steps;
        public NativeArray<int> Result;

        public const int Found = 0, Expanded = 1, Millis = 2, Size = 3;
        const int WalkMs = 312, ClimbMs = 100;

        struct Node
        {
            public int3 Previous;
            public int Cost;
        }

        struct Open
        {
            public int3 At;
            public int Cost, Score;
        }

        public void Execute()
        {
            Result[Expanded] = 0;
            // Primeiro com as escadas que o bando carrega; só sem jeito nenhum, a escada alta.
            if (Search(false) || Search(true)) return;
            Result[Found] = 0;
        }

        bool Search(bool tall)
        {
            Steps.Clear();
            int2 extent = Surface.Config.WorldSizeInColumns * Surface.Config.SubchunkSize.xz;
            int2 low = math.max(math.min(From.xz, Goal.xz) - SiegeRules.Margin, 1), high = math.min(math.max(From.xz, Goal.xz) + SiegeRules.Margin, extent - 2);
            using var nodesMade = new NativeHashMap<int3, Node>(1 << 16, Allocator.Temp);
            using var open = new NativeList<Open>(4096, Allocator.Temp);
            using var columnsMade = new NativeHashMap<int2, TerrainColumn>(4096, Allocator.Temp);
            var nodes = nodesMade;
            var columns = columnsMade;
            nodes.Add(From, new Node { Previous = From });
            Push(open, new Open { At = From, Score = Estimate(From) });
            int expanded = 0;
            while (open.Length > 0 && expanded < SiegeRules.Budget)
            {
                Open current = Pop(open);
                if (nodes[current.At].Cost != current.Cost) continue;
                expanded++;
                if (There(current.At))
                {
                    Result[Expanded] += expanded;
                    Result[Millis] = current.Cost;
                    Result[Found] = 1;
                    Build(current.At, nodes, columns);
                    return true;
                }
                for (int d = 0; d < 4; d++)
                {
                    int2 dir = d == 0 ? new int2(1, 0) : d == 1 ? new int2(-1, 0) : d == 2 ? new int2(0, 1) : new int2(0, -1);
                    int2 xz = current.At.xz + dir;
                    if (math.any(xz < low) || math.any(xz > high)) continue;
                    for (int dy = -CharacterScale.MaxClimb; dy <= CharacterScale.MaxClimb; dy++)
                    {
                        int3 to = new int3(xz.x, current.At.y + dy, xz.y);
                        if (!Step(current.At, to, columns, out SiegeStep step)) continue;
                        Reach(current, to, Cost(step), nodes, open);
                    }
                    Ladders(current, xz, tall, columns, nodes, open);
                }
            }
            Result[Expanded] += expanded;
            return false;
        }

        bool There(int3 at)
        {
            int3 d = math.abs(at - Goal);
            return d.y <= 1 && d.x + d.z <= 1;
        }

        int Cost(in SiegeStep s)
        {
            float seconds = s.Work == SiegeWork.Ladder ? s.Seconds / Climb : s.Seconds / Dig;
            return WalkMs + ClimbMs * math.abs(s.Cell.y - s.From.y) + (int)(1000f * (seconds + s.Other / Hands));
        }

        void Reach(in Open from, int3 to, int cost, NativeHashMap<int3, Node> nodes, NativeList<Open> open)
        {
            cost += from.Cost;
            if (nodes.TryGetValue(to, out Node known) && known.Cost <= cost) return;
            nodes[to] = new Node { Previous = from.At, Cost = cost };
            Push(open, new Open { At = to, Cost = cost, Score = cost + Estimate(to) });
        }

        /// <summary>As escadas de uma célula para a coluna vizinha: para cima (na própria coluna, rente à
        /// parede) e para baixo (na coluna de lá). De 3 a LadderReach degraus, ou TallLadder.</summary>
        void Ladders(in Open from, int2 xz, bool tall, NativeHashMap<int2, TerrainColumn> columns, NativeHashMap<int3, Node> nodes, NativeList<Open> open)
        {
            int most = tall ? SiegeRules.TallLadder : SiegeRules.LadderReach;
            int3 at = from.At;
            TerrainColumn here = Column(at.xz, columns), there = Column(xz, columns);
            // Para cima: sem parede do lado não há o que subir (na escada alta, vale a beira de uma laje).
            if (tall || Solid(new int3(xz.x, at.y + 1, xz.y), there) || Solid(new int3(xz.x, at.y + 2, xz.y), there))
                for (int h = CharacterScale.BodyCells; h <= most + CharacterScale.BodyCells - 1; h++)
                {
                    if (!Free(new int3(at.x, at.y + h, at.z), here)) break; // o teto da coluna
                    int rise = h - CharacterScale.BodyCells + 1;
                    if (rise <= CharacterScale.MaxClimb) continue;
                    int3 to = new int3(xz.x, at.y + rise, xz.y);
                    if (!Solid(to - new int3(0, 1, 0), there) || !Stands(to, there)) continue;
                    Reach(from, to, Cost(LadderStep(at, to, columns)), nodes, open);
                }
            // Para baixo.
            for (int h = 0; h < CharacterScale.BodyCells; h++) if (!Free(new int3(xz.x, at.y + h, xz.y), there)) return;
            for (int drop = 1; drop <= most; drop++)
            {
                int3 to = new int3(xz.x, at.y - drop, xz.y);
                if (!Free(to, there)) return; // chão perto demais para escada, água ou lava
                if (!Solid(to - new int3(0, 1, 0), there)) continue;
                if (drop > CharacterScale.MaxClimb) Reach(from, to, Cost(LadderStep(at, to, columns)), nodes, open);
                return;
            }
        }

        SiegeStep LadderStep(int3 from, int3 to, NativeHashMap<int2, TerrainColumn> columns)
        {
            int3 low = from.y < to.y ? from : to;
            int high = math.max(from.y, to.y), rungs = 0;
            TerrainColumn column = Column(low.xz, columns);
            for (int y = low.y; y <= high; y++) if (Surface.BlockOf(new int3(low.x, y, low.z), column) != BlockIds.Ladder) rungs++;
            return new SiegeStep { From = from, Cell = to, Work = SiegeWork.Ladder, Seconds = rungs * SiegeRules.RungSeconds };
        }

        /// <summary>O passo a uma coluna vizinha, até 2 acima ou abaixo, e o trabalho que ele pede. Falso
        /// quando não se passa por ali (água funda, lava, o fundo do mundo, um vão em desnível).</summary>
        bool Step(int3 from, int3 to, NativeHashMap<int2, TerrainColumn> columns, out SiegeStep step)
        {
            step = new SiegeStep { From = from, Cell = to };
            if (to.y - 2 <= Surface.Config.MinY || to.y + 8 >= Surface.Config.MaxY) return false;
            TerrainColumn there = Column(to.xz, columns);
            // O chão primeiro: em desnível, sem chão não há passo (e quase tudo no ar sai aqui).
            int3 floor = to - new int3(0, 1, 0);
            bool stands = Solid(floor, there) || IsLadder(floor, there) || IsLadder(to, there);
            if (!stands && (from.y != to.y || (!Things.IsEmpty && Things.ContainsKey(floor)))) return false;
            float dig = 0f, other = 0f, gate = 0f;
            for (int h = 0; h < CharacterScale.BodyCells; h++)
                if (!Clears(to + new int3(0, h, 0), there, h == 0, ref dig, ref other, ref gate)) return false;
            // O vão por cima da mais baixa, para subir ou descer.
            int3 low = from.y < to.y ? from : to;
            TerrainColumn lowColumn = from.y < to.y ? Column(from.xz, columns) : there;
            for (int k = 0; k < math.abs(from.y - to.y); k++)
                if (!Clears(low + new int3(0, CharacterScale.BodyCells + k, 0), lowColumn, false, ref dig, ref other, ref gate)) return false;
            if (!stands)
            {
                step.Work = SiegeWork.Passage;
                other += SiegeRules.PassageSeconds;
            }
            else if (dig > 0f || other > 0f || gate > 0f) step.Work = SiegeWork.Open;
            step.Seconds = dig;
            step.Other = other + gate * SiegeRules.GateShare;
            return true;
        }

        bool Clears(int3 v, in TerrainColumn column, bool feet, ref float dig, ref float other, ref float gate)
        {
            if (Surface.Solid(v, column) || Surface.BlockOf(v, column) == BlockIds.Scaffold)
            {
                ushort block = Surface.BlockOf(v, column);
                if (block == BlockIds.Bedrock) return false;
                dig = math.max(dig, Combat.BreachSeconds(block));
            }
            else if (IsLava(v) || (!feet && Water(v, column) > 0)) return false;
            if (!Things.IsEmpty && Things.TryGetValue(v, out float seconds))
            {
                if (seconds > 0f) gate = math.max(gate, seconds);
                else other = math.max(other, -seconds);
            }
            return true;
        }

        bool Solid(int3 v, in TerrainColumn column) => Surface.Solid(v, column) || Surface.BlockOf(v, column) == BlockIds.Scaffold;
        bool IsLadder(int3 v, in TerrainColumn column) => Surface.BlockOf(v, column) == BlockIds.Ladder;
        bool IsLava(int3 v) => !Lava.IsEmpty && Lava.Contains(v);
        bool Free(int3 v, in TerrainColumn column) => !Solid(v, column) && !IsLava(v) && Water(v, column) == 0 && !Things.ContainsKey(v);

        /// <summary>De pé sem trabalho nenhum (o chão já conferido).</summary>
        bool Stands(int3 feet, in TerrainColumn column)
        {
            for (int h = 0; h < CharacterScale.BodyCells; h++) if (!Free(feet + new int3(0, h, 0), column)) return false;
            return true;
        }

        byte Water(int3 v, in TerrainColumn column)
        {
            int3 size = Surface.Config.SubchunkSize, sub = VoxelMath.WorldToSubchunk(v, size);
            if (!WaterAt.IsEmpty && WaterAt.TryGetValue(sub, out int start)) return WaterCells[start + VoxelMath.LocalIndex(v - sub * size, size)].Amount;
            return Surface.WaterAmount(v, column);
        }

        TerrainColumn Column(int2 xz, NativeHashMap<int2, TerrainColumn> columns)
        {
            if (columns.TryGetValue(xz, out TerrainColumn column)) return column;
            column = TerrainGenerator.Column(xz.x, xz.y, TerrainContext.For(Surface.Config.Seed, Surface.Map));
            columns.TryAdd(xz, column);
            return column;
        }

        void Build(int3 end, NativeHashMap<int3, Node> nodes, NativeHashMap<int2, TerrainColumn> columns)
        {
            for (int3 at = end; !at.Equals(From);)
            {
                int3 before = nodes[at].Previous;
                SiegeStep step;
                if (math.abs(at.y - before.y) > CharacterScale.MaxClimb)
                {
                    step = LadderStep(before, at, columns);
                    if (step.Seconds <= 0f) step.Work = SiegeWork.Walk; // já está de pé
                }
                else
                {
                    Step(before, at, columns, out step);
                    // No trabalho, a porta leva o tempo dela inteiro (a parte só vale para escolher).
                    float dig = 0f, other = 0f, gate = 0f;
                    for (int h = 0; h < CharacterScale.BodyCells; h++) Clears(at + new int3(0, h, 0), Column(at.xz, columns), h == 0, ref dig, ref other, ref gate);
                    step.Other += gate * (1f - SiegeRules.GateShare);
                }
                Steps.Add(step);
                at = before;
            }
            for (int i = 0, j = Steps.Length - 1; i < j; i++, j--) (Steps[i], Steps[j]) = (Steps[j], Steps[i]);
        }

        int Estimate(int3 at) => WalkMs * math.max(0, math.csum(math.abs(at.xz - Goal.xz)) - 1);

        static void Push(NativeList<Open> heap, Open item)
        {
            int i = heap.Length;
            heap.Add(item);
            while (i > 0)
            {
                int parent = (i - 1) / 2;
                if (heap[parent].Score <= item.Score) break;
                heap[i] = heap[parent];
                i = parent;
            }
            heap[i] = item;
        }

        static Open Pop(NativeList<Open> heap)
        {
            Open best = heap[0], item = heap[heap.Length - 1];
            heap.RemoveAt(heap.Length - 1);
            int i = 0;
            while (i * 2 + 1 < heap.Length)
            {
                int child = i * 2 + 1;
                if (child + 1 < heap.Length && heap[child + 1].Score < heap[child].Score) child++;
                if (heap[child].Score >= item.Score) break;
                heap[i] = heap[child];
                i = child;
            }
            if (heap.Length > 0) heap[i] = item;
            return best;
        }
    }

    public partial class RaidSystem
    {
        /// <summary>Um plano pedido em segundo plano, com as cópias que ele lê.</summary>
        sealed class SiegePlan
        {
            public JobHandle Handle;
            public NativeList<SiegeStep> Steps;
            public NativeArray<int> Result;
            public NativeHashMap<int3, float> Things;
            public NativeHashSet<int3> Lava;
            public NativeHashMap<int3, int> WaterAt;
            public NativeList<WaterCell> Water;
            public NativeHashMap<VoxelDeltaKey, ushort> Edits;
            public NativeHashMap<VoxelDeltaKey, byte> Kept;
            public NativeHashMap<int3, Entity> Loaded;

            public void Dispose()
            {
                Handle.Complete();
                Steps.Dispose();
                Result.Dispose();
                Things.Dispose();
                Lava.Dispose();
                WaterAt.Dispose();
                Water.Dispose();
                if (Edits.IsCreated) Edits.Dispose();
                if (Kept.IsCreated) Kept.Dispose();
                if (Loaded.IsCreated) Loaded.Dispose();
            }
        }

        /// <summary>Um cerco: o alvo, o plano e o trecho em que o bando trabalha agora. Não vai ao save:
        /// ao carregar, o plano é refeito (o que já foi aberto está aberto).</summary>
        sealed class Siege
        {
            public int Id;
            public int3 Goal;
            public SiegePlan Pending;
            public readonly List<SiegeStep> Steps = new List<SiegeStep>();
            /// <summary>O próximo trecho com trabalho (Steps.Count: tudo aberto).</summary>
            public int Front;
            /// <summary>Segundos já somados no trecho, e quantos trabalham nele neste instante.</summary>
            public float Work;
            public int Hands;
            public double ClimberAt = -10, HandsAt = -1, MovedAt, SeenAt, RetryAt;
            public bool Failed;
            /// <summary>Quem está neste cerco, e o lugar de cada um no trecho de agora.</summary>
            public readonly Dictionary<Entity, RaiderKind> Crew = new Dictionary<Entity, RaiderKind>();
            public readonly Dictionary<Entity, int3> Places = new Dictionary<Entity, int3>();
            public bool Done => Pending == null && !Failed && Front >= Steps.Count;
        }

        readonly List<Siege> _sieges = new List<Siege>();
        int _siegeIds;
        bool _toldOfLadders, _toldOfPassage;
        BufferLookup<VoxelCell> _siegeCells;
        BufferLookup<WaterCell> _siegeWater;

        /// <summary>Medidas: planos feitos, células olhadas no último e quanto tempo a cópia segurou o quadro (ms).</summary>
        public int SiegePlans, SiegeExpanded;
        public double SiegeCopyMs;
        /// <summary>Testes: a rota de quem cerca fica pronta no mesmo quadro (como TravelSystem.PlanAtOnce).</summary>
        public bool SiegeAtOnce;

        /// <summary>O mundo vai embora (ou os ataques param): espera os planos em segundo plano, que leem o mapa dele.</summary>
        protected override void OnStopRunning()
        {
            foreach (Siege s in _sieges) s.Pending?.Handle.Complete();
        }

        protected override void OnDestroy()
        {
            foreach (Siege s in _sieges) s.Pending?.Dispose();
            _sieges.Clear();
        }

        /// <summary>
        /// Sem caminho até um ponto: o cerco. O bando vai até o trecho do plano que falta abrir, trabalha
        /// nele (vários somam), e segue; aberto tudo, anda pelo plano. Escreve os passos do orc quando ele
        /// tem de andar. Muda entidades: quem chama pega de novo os buffers. Falso sem plano nenhum.
        /// </summary>
        bool Besiege(Entity e, ref Raider r, int3 goal, float dt, double now, ref VoxelReader world)
        {
            Siege s = SiegeOf(r, goal, now);
            s.SeenAt = now;
            r.Siege = s.Id;
            if (s.Pending != null)
            {
                if (!s.Pending.Handle.IsCompleted) return true;
                Planned(s, now);
            }
            if (s.Failed)
            {
                r.Siege = 0;
                if (now < s.RetryAt) return false;
                PlanSiege(s, r, now);
                return true;
            }
            if (s.Done)
            {
                // Tudo aberto: anda pelo plano; no fim dele, o cerco acabou.
                r.Siege = 0;
                r.RepathAt = now;
                if (Follow(e, ref r, s, s.Steps.Count - 1)) return true;
                r.RepathAt = now + 1.0;
                _sieges.Remove(s);
                return s.Goal.Equals(goal);
            }
            SiegeStep work = s.Steps[s.Front];
            s.Crew[e] = r.Kind;
            if (InReach(r, work)) Labour(ref r, s, work, dt, now, ref world);
            if (s.Done || s.Front >= s.Steps.Count || !s.Steps[s.Front].From.Equals(work.From)) return true; // trecho pronto: outro no próximo quadro
            // Cada um vai até o seu lugar, trabalhando assim que alcança o trecho.
            world = Fresh();
            if (!s.Places.TryGetValue(e, out int3 place)) { s.Places[e] = place = PlaceFor(e, s, work, ref world); r.RepathAt = now; }
            DynamicBuffer<RaiderStep> steps = EntityManager.GetBuffer<RaiderStep>(e);
            if (r.Feet.Equals(place))
            {
                steps.Clear();
                r.Next = 0;
                r.HasPath = true;
            }
            else if (now >= r.RepathAt)
            {
                r.RepathAt = now + 2.0;
                _goals.Clear();
                _goals.Add(place);
                if (FindPath(r.Feet, ref world, steps, ref r) || Follow(e, ref r, s, s.Front - 1)) s.MovedAt = now;
                else if (!InReach(r, work)) ComeCloser(ref r, work.From, steps, ref world);
            }
            if (r.Next < steps.Length) Step(ref r, steps, dt);
            if (now - s.MovedAt > SiegeRules.StuckSeconds) PlanSiege(s, r, now);
            return true;
        }

        static bool InReach(in Raider r, in SiegeStep work)
        {
            float3 at = VillagerBody.Centre(work.From);
            return math.distance(r.Position.xz, at.xz) <= SiegeRules.WorkReach && math.abs(r.Position.y - at.y) <= SiegeRules.WorkHeight;
        }

        /// <summary>É a vez do cerco? Com um trecho em obra, sempre (ele leva o orc até o lugar dele); senão,
        /// quando os passos acabam.</summary>
        bool AtSiege(in Raider r, DynamicBuffer<RaiderStep> steps)
        {
            if (r.Siege == 0) return false;
            if (r.Next >= steps.Length) return true;
            foreach (Siege s in _sieges)
                if (s.Id == r.Siege) return s.Pending == null && !s.Failed && s.Front < s.Steps.Count;
            return false;
        }

        /// <summary>
        /// O lugar de um orc no trecho, um para cada. A frente é de quem faz melhor aquele trabalho (o
        /// escalador na escada, o escavador na parede), se há um no cerco; os outros ficam aos lados, fora
        /// do caminho do plano para não tapar a boca da escada nem o buraco. Sem lado livre (uma passagem
        /// de um bloco), atrás, em fila.
        /// </summary>
        int3 PlaceFor(Entity e, Siege s, in SiegeStep work, ref VoxelReader world)
        {
            RaiderKind best = work.Work == SiegeWork.Ladder ? RaiderKind.Climber : RaiderKind.Digger;
            bool skilled = false;
            foreach (var member in s.Crew) skilled |= member.Value == best && EntityManager.Exists(member.Key);
            bool front = !s.Places.ContainsValue(work.From);
            if (front && (!skilled || s.Crew[e] == best)) return work.From;
            int reach = (int)SiegeRules.WorkReach;
            int3 found = work.From;
            float least = float.MaxValue;
            for (int dz = -reach; dz <= reach; dz++)
            for (int dx = -reach; dx <= reach; dx++)
            {
                float d = math.sqrt(dx * dx + dz * dz);
                if (d < 0.5f || d > SiegeRules.WorkReach || !Nav.TryStandNear(ref world, work.From.xz + new int2(dx, dz), work.From.y, CharacterScale.MaxClimb, out int3 feet)
                    || Crowded(s, feet)) continue;
                for (int i = math.max(0, s.Front - 8); i <= s.Front; i++)
                    if (s.Steps[i].From.Equals(feet) || s.Steps[i].Cell.Equals(feet)) { d += 100f; break; }
                if (d >= least) continue;
                least = d;
                found = feet;
            }
            return found;
        }

        /// <summary>De um lugar ao outro no trecho cabem dois corpos lado a lado.</summary>
        const float PlaceApart = 1.9f;

        static bool Crowded(Siege s, int3 at)
        {
            foreach (int3 other in s.Places.Values) if (math.abs(other.y - at.y) <= 2 && math.distance((float2)other.xz, (float2)at.xz) < PlaceApart) return true;
            return math.distance((float2)s.Steps[s.Front].From.xz, (float2)at.xz) < PlaceApart; // a frente fica para quem chega
        }

        /// <summary>Os cercos em andamento, para uma falha de teste e para o console de desenvolvimento.</summary>
        public string SiegeReport()
        {
            var text = new System.Text.StringBuilder();
            foreach (Siege s in _sieges)
            {
                text.Append($"cerco {s.Id} a {s.Goal}: trecho {s.Front} de {s.Steps.Count}{(s.Pending != null ? ", planejando" : "")}{(s.Failed ? ", sem plano" : "")}");
                if (s.Front >= 0 && s.Front < s.Steps.Count)
                {
                    SiegeStep w = s.Steps[s.Front];
                    text.Append($", {w.Work} de {w.From} a {w.Cell}, {s.Work:0.0} de {w.Seconds + w.Other:0.0} s, {s.Hands} trabalhando");
                }
                text.Append("; ");
            }
            return text.ToString();
        }

        /// <summary>O cerco deste orc: o dele, um em andamento com o alvo por perto (ajuda nele), ou um novo.</summary>
        Siege SiegeOf(in Raider r, int3 goal, double now)
        {
            for (int i = _sieges.Count - 1; i >= 0; i--)
                if (now - _sieges[i].SeenAt > SiegeRules.ForgetSeconds || now < _sieges[i].SeenAt - 1.0)
                {
                    _sieges[i].Pending?.Dispose();
                    _sieges.RemoveAt(i);
                }
            foreach (Siege s in _sieges) if (s.Id == r.Siege) return s;
            foreach (Siege s in _sieges) if (s.Goal.Equals(goal)) return s;
            foreach (Siege s in _sieges) if (!s.Done && !s.Failed && math.distance((float3)s.Goal, (float3)goal) <= SiegeRules.SharedReach) return s;
            var made = new Siege { Id = ++_siegeIds, Goal = goal, SeenAt = now };
            _sieges.Add(made);
            PlanSiege(made, r, now);
            return made;
        }

        /// <summary>Um orc no trecho: soma o tempo dele; pronto, a parede cai, a tora fica no lugar. A
        /// escada sobe degrau por degrau.</summary>
        void Labour(ref Raider r, Siege s, in SiegeStep work, float dt, double now, ref VoxelReader world)
        {
            FaceAndStrike(ref r, VillagerBody.Centre(work.Cell), now);
            r.WorkTimer = dt; // o gesto de quem trabalha (ColonyRenderSystem)
            s.MovedAt = now;
            if (s.HandsAt != now) { s.HandsAt = now; s.Hands = 0; }
            if (work.Work == SiegeWork.Ladder)
            {
                // A escada é de um só: do escalador, se ele está ali.
                if (r.Kind == RaiderKind.Climber) s.ClimberAt = now;
                else if (now - s.ClimberAt < 1.0) return;
                if (s.Hands++ > 0) return;
            }
            else if (++s.Hands > SiegeRules.MostAtWork) return;
            Tell(work);
            // Uma parte do tempo depende da ferramenta do orc; a outra é igual para todos.
            float total = work.Seconds + work.Other;
            float skill = work.Work == SiegeWork.Ladder ? (r.Kind == RaiderKind.Climber ? SiegeRules.ClimberFactor : 1f) : r.Kind == RaiderKind.Digger ? Combat.UnskilledDigging : r.Kind == RaiderKind.Chief ? SiegeRules.ChiefFactor : 1f;
            bool tool = s.Work < work.Seconds;
            s.Work += dt * (tool ? skill : 1f);
            if (work.Work == SiegeWork.Ladder) Rungs(work, math.saturate(s.Work / math.max(0.01f, total)), ref world);
            if (s.Work < total) return;
            Open(work, ref world);
            s.Work = 0f;
            Advance(s);
            if (s.Front >= s.Steps.Count) Keep(s);
            s.Places.Clear(); // outro trecho, outros lugares
            r.RepathAt = now;
        }

        /// <summary>O caminho está inteiro: a escada e o piso que ele usa ficam depois do ataque (M-067).</summary>
        void Keep(Siege s)
        {
            var columns = new HashSet<int2>();
            foreach (SiegeStep step in s.Steps) { columns.Add(step.From.xz); columns.Add(step.Cell.xz); }
            SiegeEdits(out DynamicBuffer<RaidEdit> placed);
            for (int i = 0; i < placed.Length; i++)
            {
                RaidEdit e = placed[i];
                if (e.Kept || !columns.Contains(e.Voxel.xz)) continue;
                e.Kept = true;
                placed[i] = e;
            }
        }

        static void Advance(Siege s)
        {
            s.Front++;
            while (s.Front < s.Steps.Count && s.Steps[s.Front].Work == SiegeWork.Walk) s.Front++;
        }

        void Tell(in SiegeStep work)
        {
            EntityManager em = EntityManager;
            if (work.Work == SiegeWork.Ladder && !_toldOfLadders)
            {
                _toldOfLadders = true;
                ColonyLog.Attack(em, "Os orcs estão erguendo uma escada!", work.From);
            }
            else if (work.Work == SiegeWork.Passage && !_toldOfPassage)
            {
                _toldOfPassage = true;
                ColonyLog.Attack(em, "Os orcs estão fazendo uma passagem para chegar até nós!", work.Cell);
            }
            else if (work.Work == SiegeWork.Open && !_toldOfBreach)
            {
                _toldOfBreach = true;
                ColonyLog.Attack(em, "Os orcs estão abrindo caminho à força!", work.Cell);
            }
        }

        DynamicBuffer<VoxelEditRequest> SiegeEdits(out DynamicBuffer<RaidEdit> kept)
        {
            Entity colony = Colony.Ensure(EntityManager);
            if (!EntityManager.HasBuffer<RaidEdit>(colony)) EntityManager.AddBuffer<RaidEdit>(colony);
            kept = EntityManager.GetBuffer<RaidEdit>(colony);
            return EntityManager.GetBuffer<VoxelEditRequest>(SystemAPI.GetSingletonEntity<VoxelWorldState>());
        }

        void Rungs(in SiegeStep work, float share, ref VoxelReader world)
        {
            int3 low = work.From.y < work.Cell.y ? work.From : work.Cell;
            int count = math.abs(work.From.y - work.Cell.y) + 1;
            DynamicBuffer<VoxelEditRequest> edits = SiegeEdits(out DynamicBuffer<RaidEdit> kept);
            world = Fresh();
            for (int i = 0; i < (int)(share * count + 0.001f); i++)
            {
                // De quem está em cima, a escada desce do alto; de quem está embaixo, sobe do pé.
                int3 v = low + new int3(0, work.From.y < work.Cell.y ? i : count - 1 - i, 0);
                if (world.Block(v) == BlockIds.Ladder || world.IsSolid(v)) continue;
                edits.Add(new VoxelEditRequest { Voxel = v, Block = BlockIds.Ladder });
                kept.Add(new RaidEdit { Voxel = v });
            }
        }

        VoxelReader Fresh()
        {
            VoxelReader world = VoxelReader.Create(EntityManager);
            world.Barred = true;
            return world;
        }

        /// <summary>O trecho pronto: o corpo cabe (parede fora, porta quebrada, peça tirada) e, na
        /// passagem, há chão sob os pés.</summary>
        void Open(in SiegeStep work, ref VoxelReader world)
        {
            if (work.Work == SiegeWork.Ladder) return;
            EntityManager em = EntityManager;
            var cells = new NativeList<int3>(8, Allocator.Temp);
            for (int h = 0; h < CharacterScale.BodyCells; h++) cells.Add(work.Cell + new int3(0, h, 0));
            int3 low = work.From.y < work.Cell.y ? work.From : work.Cell;
            for (int k = 0; k < math.abs(work.From.y - work.Cell.y); k++) cells.Add(low + new int3(0, CharacterScale.BodyCells + k, 0));
            // As peças primeiro (mudam entidades); os blocos depois, num leitor novo.
            foreach (int3 v in cells)
            {
                Entity part = MechanicsApi.PartAt(em, v);
                if (part == Entity.Null || !em.Exists(part) || !world.HasObject(v)) continue;
                if (PartCatalog.Bars(em.GetComponentData<MechanicalPart>(part).Kind)) Wreckage.Break(em, part);
                else ClearAway(em, part);
                Wreckage.SyncBarriers(em);
                world = Fresh();
            }
            DynamicBuffer<VoxelEditRequest> edits = SiegeEdits(out DynamicBuffer<RaidEdit> kept);
            world = Fresh();
            foreach (int3 v in cells) if (world.IsSolid(v)) edits.Add(new VoxelEditRequest { Voxel = v, Block = BlockIds.Air });
            cells.Dispose();
            if (work.Work != SiegeWork.Passage) return;
            int3 floor = work.Cell - new int3(0, 1, 0);
            if (world.IsSolid(floor)) return;
            edits.Add(new VoxelEditRequest { Voxel = floor, Block = NearLava(ref world, floor) ? BlockIds.StoneDark : CampRules.Timber });
            kept.Add(new RaidEdit { Voxel = floor });
        }

        /// <summary>A tora queima junto da lava: ali a passagem é de pedra.</summary>
        static bool NearLava(ref VoxelReader world, int3 at)
        {
            for (int y = -LavaRules.BurnReach; y <= LavaRules.BurnReach; y++)
            for (int z = -LavaRules.BurnReach; z <= LavaRules.BurnReach; z++)
            for (int x = -LavaRules.BurnReach; x <= LavaRules.BurnReach; x++)
                if (world.IsLava(at + new int3(x, y, z))) return true;
            return false;
        }

        /// <summary>Uma peça posta no caminho é arrancada; o que um baú guardava cai no chão.</summary>
        static void ClearAway(EntityManager em, Entity part)
        {
            MechanicalPart p = em.GetComponentData<MechanicalPart>(part);
            if (p.Kind == PartKind.WeaponRack) Militia.Spill(em, part);
            using (var q = em.CreateEntityQuery(typeof(Stockpile), typeof(StockpileSlot)))
            using (var piles = q.ToEntityArray(Allocator.Temp))
                foreach (Entity pile in piles)
                {
                    if (em.GetComponentData<Stockpile>(pile).Container != part) continue;
                    using (NativeArray<StockpileSlot> slots = em.GetBuffer<StockpileSlot>(pile).ToNativeArray(Allocator.Temp))
                        foreach (StockpileSlot slot in slots) if (slot.Count > 0) StockpileOps.Drop(em, slot.Item, slot.Count, p.Anchor, FlowCause.Moved);
                    em.DestroyEntity(pile);
                }
            MechanicsApi.Remove(em, part);
        }

        /// <summary>Anda pelas células do plano, da mais perto até uma (no máximo SiegeRules.March por vez).
        /// Falso quando já está nela ou está longe do plano.</summary>
        bool Follow(Entity e, ref Raider r, Siege s, int last)
        {
            DynamicBuffer<RaiderStep> steps = EntityManager.GetBuffer<RaiderStep>(e);
            last = math.min(last, s.Steps.Count - 1);
            if (last < 0) return false;
            int near = -1;
            float best = SiegeRules.WorkReach;
            for (int i = 0; i <= last; i++)
            {
                float d = math.distance((float3)s.Steps[i].Cell, (float3)r.Feet);
                if (d <= best) { best = d; near = i; }
            }
            if (near < 0 && math.distance((float3)s.Steps[0].From, (float3)r.Feet) > SiegeRules.WorkReach) return false;
            if (near == last) return false;
            steps.Clear();
            for (int i = near + 1; i <= last && steps.Length < SiegeRules.March; i++)
            {
                SiegeStep step = s.Steps[i];
                // A escada: pela coluna dela, sem cortar a parede.
                if (step.Cell.y - step.From.y > CharacterScale.MaxClimb)
                    for (int y = step.From.y + 1; y <= step.Cell.y; y++) steps.Add(new RaiderStep { Cell = new int3(step.From.x, y, step.From.z) });
                else if (step.From.y - step.Cell.y > CharacterScale.MaxClimb)
                    for (int y = step.From.y; y > step.Cell.y; y--) steps.Add(new RaiderStep { Cell = new int3(step.Cell.x, y, step.Cell.z) });
                steps.Add(new RaiderStep { Cell = step.Cell });
            }
            r.Next = 0;
            r.HasPath = true;
            return true;
        }

        // ------------------------------------------------------------------ o plano

        void Planned(Siege s, double now)
        {
            SiegePlan p = s.Pending;
            s.Pending = null;
            p.Handle.Complete();
            SiegePlans++;
            SiegeExpanded = p.Result[SiegeJob.Expanded];
            s.Steps.Clear();
            s.Work = 0f;
            s.Places.Clear();
            s.Front = -1;
            s.MovedAt = now;
            s.Failed = p.Result[SiegeJob.Found] == 0;
            if (s.Failed)
            {
                s.RetryAt = now + SiegeRules.RetrySeconds;
                UnityEngine.Debug.LogWarning($"[Orcs] no way to besiege {s.Goal} ({SiegeExpanded} cells looked at)");
            }
            else for (int i = 0; i < p.Steps.Length; i++) s.Steps.Add(p.Steps[i]);
            p.Dispose();
            Advance(s);
        }

        /// <summary>Pede o plano a partir de um orc, com a força de quem está com ele.</summary>
        void PlanSiege(Siege s, in Raider r, double now)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            EntityManager em = EntityManager;
            s.Pending?.Dispose();
            s.Failed = false;
            s.MovedAt = now;
            int hands = 0, climbers = 0, diggers = 0;
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<Raider>(), ComponentType.Exclude<Travelling>()))
            using (var all = q.ToComponentDataArray<Raider>(Allocator.Temp))
                foreach (Raider o in all)
                {
                    if (o.State != RaiderState.Approach || math.distance(o.Position, r.Position) > SiegeRules.SharedReach) continue;
                    hands++;
                    if (o.Kind == RaiderKind.Climber) climbers++;
                    if (o.Kind == RaiderKind.Digger) diggers++;
                }
            hands = math.clamp(hands, 1, SiegeRules.MostAtWork);
            em.CompleteAllTrackedJobs();
            _siegeCells = GetBufferLookup<VoxelCell>(true);
            _siegeWater = GetBufferLookup<WaterCell>(true);
            VoxelWorldState state = SystemAPI.GetSingleton<VoxelWorldState>();
            VoxelWorldConfig config = SystemAPI.GetSingleton<VoxelWorldConfig>();
            TravelSystem travel = World.GetExistingSystemManaged<TravelSystem>();
            bool atOnce = SiegeAtOnce || travel == null || travel.PlanAtOnce;
            var p = new SiegePlan
            {
                Steps = new NativeList<SiegeStep>(256, Allocator.Persistent),
                Result = new NativeArray<int>(SiegeJob.Size, Allocator.Persistent),
                Things = new NativeHashMap<int3, float>(256, Allocator.Persistent),
                Lava = new NativeHashSet<int3>(16, Allocator.Persistent),
                WaterAt = new NativeHashMap<int3, int>(64, Allocator.Persistent),
                Water = new NativeList<WaterCell>(0, Allocator.Persistent),
            };
            int2 low = math.min(r.Feet.xz, s.Goal.xz) - SiegeRules.Margin, high = math.max(r.Feet.xz, s.Goal.xz) + SiegeRules.Margin;
            SiegePieces(p, low, high);
            CopyLiquids(p, state, config, low, high);
            var surface = new CartSurface
            {
                Config = config, Map = SystemAPI.GetSingleton<WorldMapData>().Map, Blocks = SystemAPI.GetSingleton<BlockRegistry>().Value,
                Edits = state.Deltas, Loaded = state.LoadedSubchunks, WaterKept = state.WaterKept, Cells = _siegeCells, Water = _siegeWater,
            };
            if (!atOnce)
            {
                p.Edits = new NativeHashMap<VoxelDeltaKey, ushort>(math.max(16, state.Deltas.Count), Allocator.Persistent);
                foreach (var pair in state.Deltas) p.Edits.TryAdd(pair.Key, pair.Value);
                p.Kept = new NativeHashMap<VoxelDeltaKey, byte>(math.max(16, state.WaterKept.Count), Allocator.Persistent);
                foreach (var pair in state.WaterKept) p.Kept.TryAdd(pair.Key, pair.Value);
                p.Loaded = new NativeHashMap<int3, Entity>(1, Allocator.Persistent);
                surface.Edits = p.Edits;
                surface.WaterKept = p.Kept;
                surface.Loaded = p.Loaded;
            }
            p.Handle = new SiegeJob
            {
                Surface = surface, Things = p.Things, Lava = p.Lava, WaterAt = p.WaterAt, WaterCells = p.Water.AsArray(),
                From = r.Feet, Goal = s.Goal, Steps = p.Steps, Result = p.Result, Hands = hands,
                Dig = Strength(hands, diggers, Combat.UnskilledDigging), Climb = climbers > 0 ? SiegeRules.ClimberFactor : 1f,
            }.Schedule();
            s.Pending = p;
            if (atOnce) p.Handle.Complete();
            SiegeCopyMs = clock.Elapsed.TotalMilliseconds;
        }

        /// <summary>A força somada de até MostAtWork orcs, com os bons naquilo primeiro.</summary>
        static float Strength(int hands, int skilled, float factor)
        {
            skilled = math.min(skilled, hands);
            return skilled * factor + (hands - skilled);
        }

        /// <summary>As peças que ocupam células na área: as que barram (com o tempo de arrombar) e as outras.</summary>
        void SiegePieces(SiegePlan p, int2 low, int2 high)
        {
            EntityManager em = EntityManager;
            using var q = em.CreateEntityQuery(typeof(MechanicsState));
            if (q.IsEmpty) return;
            Wreckage.SyncBarriers(em);
            MechanicsState state = q.GetSingleton<MechanicsState>();
            float force = TownPaths.ForceFactor(em);
            foreach (var pair in state.Occupancy)
            {
                int3 cell = pair.Key;
                if (math.any(cell.xz < low) || math.any(cell.xz > high)) continue;
                bool barrier = state.Barriers.Contains(cell);
                if (!barrier && state.Passable.Contains(cell)) continue;
                float seconds = -SiegeRules.ObjectSeconds;
                if (barrier && em.Exists(pair.Value))
                {
                    MechanicalPart part = em.GetComponentData<MechanicalPart>(pair.Value);
                    seconds = PartCatalog.ForceSeconds(part.Kind, part.OpeningStyle) * force;
                }
                p.Things.TryAdd(cell, seconds);
            }
        }

        void CopyLiquids(SiegePlan p, in VoxelWorldState state, in VoxelWorldConfig config, int2 low, int2 high)
        {
            using (var q = EntityManager.CreateEntityQuery(typeof(LavaState)))
                if (!q.IsEmpty)
                    foreach (var pair in q.GetSingleton<LavaState>().Cells)
                        if (math.all(pair.Key.xz >= low) && math.all(pair.Key.xz <= high)) p.Lava.Add(pair.Key);
            foreach (var pair in state.LoadedSubchunks)
            {
                int2 corner = pair.Key.xz * config.SubchunkSize.xz;
                if (math.any(corner + config.SubchunkSize.xz < low) || math.any(corner > high) || !_siegeWater.HasBuffer(pair.Value)) continue;
                DynamicBuffer<WaterCell> cells = _siegeWater[pair.Value];
                if (cells.Length != config.SubchunkSize.x * config.SubchunkSize.y * config.SubchunkSize.z) continue;
                p.WaterAt.Add(pair.Key, p.Water.Length);
                p.Water.AddRange(cells.AsNativeArray());
            }
        }
    }
}
