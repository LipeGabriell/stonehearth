using System;
using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>As três obras de caminho (H2-2).</summary>
    public enum RoadWorkKind : byte { Road, Ramp, Bridge, Boardwalk }

    /// <summary>
    /// Uma obra de caminho marcada fora de qualquer assentamento (H2-2): fica esperando uma frente
    /// de obra (uma carroça e de 2 a 4 moradores com o material), que a faz bloco a bloco.
    /// </summary>
    public struct RoadWork : IComponentData
    {
        public int Id;
        public RoadWorkKind Kind;
        /// <summary>Os dois cliques (pé e topo da rampa, as margens da ponte, os cantos da estrada).</summary>
        public int3 A, B;
        /// <summary>Onde a frente para e trabalha.</summary>
        public int3 Stand;
        /// <summary>O grupo da frente de obra que a está fazendo (Null: esperando uma).</summary>
        public Entity Crew;
        /// <summary>Terra ou pedra tirada no corte e ainda não usada no aterro (blocos).</summary>
        public int Spoil;
        /// <summary>Blocos já pagos do último material tirado da carga (como BuildCredit).</summary>
        public int Credit;
        public Item CreditItem;
        public bool Done, Incomplete;
        /// <summary>A carroça não tem por onde chegar: a obra espera (o material fica no estoque) até o terreno mudar.</summary>
        public bool NoWay;
        /// <summary>O que faltou, quando ficou incompleta.</summary>
        public FixedString64Bytes Missing;
        /// <summary>EXTRA-4: a frente foi chamada de volta: outra só sai a partir desta hora.</summary>
        public double WaitUntil;
    }

    /// <summary>Os blocos de uma obra, na ordem em que são feitos (corte de cima para baixo, depois aterro e tabuleiro).</summary>
    [InternalBufferCapacity(0)]
    public struct RoadWorkCell : IBufferElementData
    {
        public int3 Voxel;
        public ushort Block;
        public bool Done;
    }

    /// <summary>As obras que uma frente de obra leva, da mais perto para a mais longe.</summary>
    [InternalBufferCapacity(2)]
    public struct CrewJob : IBufferElementData
    {
        public Entity Work;
    }

    /// <summary>Marcar rampa, ponte e estrada; o custo; quem faz (H2-2).</summary>
    public static class RoadWorks
    {
        public static string Name(RoadWorkKind kind) => kind switch
        {
            RoadWorkKind.Ramp => "rampa",
            RoadWorkKind.Bridge => "ponte",
            RoadWorkKind.Boardwalk => "passadiço",
            _ => "estrada",
        };

        public static List<Entity> All(EntityManager em)
        {
            var list = new List<Entity>();
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<RoadWork>());
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all) list.Add(e);
            list.Sort((a, b) => em.GetComponentData<RoadWork>(a).Id.CompareTo(em.GetComponentData<RoadWork>(b).Id));
            return list;
        }

        public static Entity ById(EntityManager em, int id)
        {
            foreach (Entity e in All(em)) if (em.GetComponentData<RoadWork>(e).Id == id) return e;
            return Entity.Null;
        }

        /// <summary>Material de uma lista de blocos: o aterro usa primeiro a terra do corte; o resto, pelo crédito de obra.</summary>
        public static PlanCost Cost(IReadOnlyList<PlannedVoxel> cells)
        {
            var cost = new PlanCost();
            var blocks = new Dictionary<ushort, int>();
            foreach (PlannedVoxel v in cells)
            {
                if (v.Block == BlockIds.Air || !Colony.CostOf(v.Block, out _)) continue;
                blocks.TryGetValue(v.Block, out int n);
                blocks[v.Block] = n + 1;
            }
            foreach (var pair in blocks)
            {
                Colony.CostOf(pair.Key, out Item item);
                int per = Colony.BlocksPerUnit(pair.Key);
                cost.Add(item, (pair.Value + per - 1) / per);
                // H4-4: o passadiço gasta também 1 resina a cada 3 blocos.
                if (pair.Key == BlockIds.Boardwalk) cost.Add(Item.Resin, (pair.Value + per - 1) / per);
            }
            return cost;
        }

        /// <summary>Todas as células dentro da área de algum assentamento (a obra é dos moradores dele)?</summary>
        public static bool Owned(EntityManager em, IReadOnlyList<PlannedVoxel> cells)
        {
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Settlement>());
            using var all = q.ToComponentDataArray<Settlement>(Allocator.Temp);
            if (all.Length == 0) return true; // sem assentamento (testes sem vila): tudo é obra comum
            int2 size = Settlements.ColumnSize(em);
            foreach (PlannedVoxel v in cells)
            {
                int2 column = Settlements.ColumnOf(VillagerBody.Centre(v.Voxel), size);
                bool inside = false;
                foreach (Settlement s in all)
                    if (math.cmax(math.abs(column - Settlements.ColumnOf(VillagerBody.Centre(s.Centre), size))) <= s.Radius) { inside = true; break; }
                if (!inside) return false;
            }
            return true;
        }

        /// <summary>
        /// Marca uma obra: dentro de um assentamento, vira obra comum (os moradores fazem); fora,
        /// fica esperando uma frente de obra (CartSystem a manda quando há carroça, gente e material).
        /// </summary>
        public static bool Mark(EntityManager em, RoadWorkKind kind, int3 a, int3 b, IReadOnlyList<PlannedVoxel> cells, int3 stand, out Entity work, out string why)
        {
            work = Entity.Null;
            why = null;
            if (cells.Count == 0) { why = "nada a fazer aqui"; return false; }
            if (Owned(em, cells))
            {
                var plan = new NativeList<PlannedVoxel>(cells.Count, Allocator.Temp);
                foreach (PlannedVoxel v in cells) plan.Add(v);
                PlanCheck check = ConstructionApi.Submit(em, plan, out work);
                plan.Dispose();
                if (!check.Ok) why = check.ToString();
                return check.Ok;
            }
            int id = 1;
            foreach (Entity e in All(em)) id = math.max(id, em.GetComponentData<RoadWork>(e).Id + 1);
            work = em.CreateEntity(typeof(RoadWork), typeof(RoadWorkCell));
            em.SetName(work, "RoadWork");
            em.SetComponentData(work, new RoadWork { Id = id, Kind = kind, A = a, B = b, Stand = stand });
            DynamicBuffer<RoadWorkCell> list = em.GetBuffer<RoadWorkCell>(work);
            foreach (PlannedVoxel v in cells) list.Add(new RoadWorkCell { Voxel = v.Voxel, Block = v.Block });
            PlanCost cost = Cost(cells);
            ColonyLog.Post(em, $"Obra de {Name(kind)} marcada fora da vila{(cost.Lines.Count > 0 ? $" ({Describe(cost)})" : "")}: uma frente de obra vai com carroça.",
                MessageKind.Work, stand);
            return true;
        }

        static string Describe(PlanCost cost)
        {
            var parts = new List<string>();
            foreach (var l in cost.Lines) parts.Add(ItemCatalog.CountName(l.Item, l.Need));
            return string.Join(", ", parts);
        }

        /// <summary>Material que ainda falta a uma obra marcada (o que não foi feito), item a item.</summary>
        public static Dictionary<Item, int> Needs(EntityManager em, Entity work)
        {
            var cells = new List<PlannedVoxel>();
            RoadWork w = em.GetComponentData<RoadWork>(work);
            int cuts = 0;
            foreach (RoadWorkCell c in em.GetBuffer<RoadWorkCell>(work, true))
            {
                if (c.Done) continue;
                if (c.Block == BlockIds.Air) cuts++;
                cells.Add(new PlannedVoxel { Voxel = c.Voxel, Block = c.Block });
            }
            var need = new Dictionary<Item, int>();
            foreach (var l in Cost(cells).Lines) need[l.Item] = l.Need;
            if (w.Credit > 0 && need.TryGetValue(w.CreditItem, out int n)) need[w.CreditItem] = math.max(0, n - 1);
            return need;
        }

        /// <summary>Tirar uma obra marcada (só a que nenhuma frente está fazendo).</summary>
        public static bool Cancel(EntityManager em, Entity work)
        {
            if (!em.Exists(work) || !em.HasComponent<RoadWork>(work)) return false;
            RoadWork w = em.GetComponentData<RoadWork>(work);
            if (w.Crew != Entity.Null && em.Exists(w.Crew)) return false;
            em.DestroyEntity(work);
            return true;
        }

        /// <summary>
        /// EXTRA-4: a frente de obra foi chamada de volta. As obras dela ficam marcadas (a que já estava sendo
        /// feita, incompleta, com o que falta), e outra frente só sai depois de MapRules.SendAgainAfter.
        /// </summary>
        internal static void CalledBack(EntityManager em, Entity group, bool working, double now)
        {
            if (!em.HasBuffer<CrewJob>(group)) return;
            var jobs = new List<Entity>();
            foreach (CrewJob j in em.GetBuffer<CrewJob>(group, true)) if (em.Exists(j.Work) && em.HasComponent<RoadWork>(j.Work)) jobs.Add(j.Work);
            foreach (Entity work in jobs)
            {
                RoadWork w = em.GetComponentData<RoadWork>(work);
                if (w.Done) continue;
                w.Crew = Entity.Null;
                w.WaitUntil = now + MapRules.SendAgainAfter;
                int left = 0, all = 0;
                foreach (RoadWorkCell c in em.GetBuffer<RoadWorkCell>(work, true)) { all++; if (!c.Done) left++; }
                if (working && left < all)
                {
                    w.Incomplete = true;
                    w.Missing = Travel.Label64(left == 1 ? "falta 1 bloco" : $"faltam {left} blocos");
                }
                em.SetComponentData(work, w);
                StreamAnchors.Remove(em, work, AnchorKind.Works);
            }
            em.GetBuffer<CrewJob>(group).Clear();
        }

        // ------------------------------------------------------------------ save

        [Serializable]
        public sealed class WorkSave
        {
            public int id, kind, spoil, credit, creditItem;
            public GameSave.V3 a, b, stand;
            public bool done, incomplete, noWay;
            public string missing;
            public double waitUntil;
            public List<GameSave.V3> cells = new List<GameSave.V3>();
            public List<int> blocks = new List<int>();
            public List<bool> made = new List<bool>();
        }

        public static List<WorkSave> Capture(EntityManager em)
        {
            var list = new List<WorkSave>();
            foreach (Entity e in All(em))
            {
                RoadWork w = em.GetComponentData<RoadWork>(e);
                var dto = new WorkSave
                {
                    id = w.Id, kind = (int)w.Kind, spoil = w.Spoil, credit = w.Credit, creditItem = (int)w.CreditItem,
                    a = new GameSave.V3(w.A), b = new GameSave.V3(w.B), stand = new GameSave.V3(w.Stand),
                    done = w.Done, incomplete = w.Incomplete, noWay = w.NoWay, missing = w.Missing.ToString(), waitUntil = w.WaitUntil,
                };
                foreach (RoadWorkCell c in em.GetBuffer<RoadWorkCell>(e, true))
                {
                    dto.cells.Add(new GameSave.V3(c.Voxel));
                    dto.blocks.Add(c.Block);
                    dto.made.Add(c.Done);
                }
                list.Add(dto);
            }
            return list;
        }

        /// <summary>As obras de volta (antes dos grupos, que as acham pelo número).</summary>
        public static void Restore(EntityManager em, List<WorkSave> saved)
        {
            using (var q = em.CreateEntityQuery(typeof(RoadWork))) em.DestroyEntity(q);
            if (saved == null) return;
            foreach (WorkSave dto in saved)
            {
                Entity e = em.CreateEntity(typeof(RoadWork), typeof(RoadWorkCell));
                em.SetName(e, "RoadWork");
                var w = new RoadWork
                {
                    Id = dto.id, Kind = (RoadWorkKind)dto.kind, A = dto.a.I, B = dto.b.I, Stand = dto.stand.I, Spoil = dto.spoil,
                    Credit = dto.credit, CreditItem = (Item)dto.creditItem, Done = dto.done, Incomplete = dto.incomplete, NoWay = dto.noWay, WaitUntil = dto.waitUntil,
                };
                w.Missing.CopyFromTruncated(dto.missing ?? "");
                em.SetComponentData(e, w);
                DynamicBuffer<RoadWorkCell> cells = em.GetBuffer<RoadWorkCell>(e);
                for (int i = 0; i < dto.cells.Count; i++)
                    cells.Add(new RoadWorkCell { Voxel = dto.cells[i].I, Block = (ushort)dto.blocks[i], Done = i < dto.made.Count && dto.made[i] });
            }
        }
    }

    /// <summary>A obra pensada sobre o terreno (carregado ou não) e a frente de obra trabalhando (H2-2).</summary>
    public partial class TravelSystem
    {
        /// <summary>
        /// Rampa entre o pé (bottom) e o topo (top) de um desnível: uma faixa de CartRules.RampWidth na
        /// direção do topo, subindo 1 a cada CartRules.RampRun blocos; corta o que sobra, aterra o que
        /// falta (terra do corte primeiro, pedra depois). Nada se o desnível não passa de 1.
        /// </summary>
        public bool PlanRamp(int3 bottom, int3 top, List<PlannedVoxel> cells, out string why)
        {
            cells.Clear();
            why = null;
            if (top.y < bottom.y) { int3 s = top; top = bottom; bottom = s; }
            int rise = top.y - bottom.y;
            if (rise <= 1) { why = "aqui não há desnível para rampa"; return false; }
            if (rise > TravelRules.MostLadder) { why = "desnível alto demais"; return false; }
            if (!CanPlan) { why = "mapa indisponível"; return false; }
            int2 delta = top.xz - bottom.xz;
            if (delta.Equals(int2.zero)) { why = "clique no pé e no topo do desnível"; return false; }
            int2 dir = math.abs(delta.x) >= math.abs(delta.y) ? new int2((int)math.sign(delta.x), 0) : new int2(0, (int)math.sign(delta.y));
            int2 side = new int2(-dir.y, dir.x);
            EntityManager.CompleteAllTrackedJobs();
            CartSurface surface = Surface();
            int run = rise * CartRules.RampRun;
            var cuts = new List<PlannedVoxel>();
            var fills = new List<int3>();
            for (int k = 1; k <= run; k++)
            for (int w = -(CartRules.RampWidth / 2); w <= CartRules.RampWidth / 2; w++)
            {
                int2 xz = bottom.xz + dir * k + side * w;
                int feet = bottom.y + (k + CartRules.RampRun - 1) / CartRules.RampRun;
                // Corta de cima para baixo o que ocupa o corpo de quem passa.
                for (int y = feet + CharacterScale.BodyCells + 2; y >= feet; y--)
                    if (surface.IsSolid(new int3(xz.x, y, xz.y))) cuts.Add(new PlannedVoxel { Voxel = new int3(xz.x, y, xz.y), Block = BlockIds.Air, Stage = BuildStage.Foundation });
                // Aterra o que falta por baixo, até o chão.
                for (int y = feet - 1; y >= feet - 1 - TravelRules.MostLadder; y--)
                {
                    int3 at = new int3(xz.x, y, xz.y);
                    if (surface.IsSolid(at)) break;
                    fills.Add(at);
                }
            }
            fills.Sort((p, q) => p.y.CompareTo(q.y)); // de baixo para cima
            cells.AddRange(cuts);
            int spoil = cuts.Count;
            foreach (int3 f in fills)
            {
                cells.Add(new PlannedVoxel { Voxel = f, Block = spoil > 0 ? BlockIds.Dirt : BlockIds.Stone, Stage = BuildStage.Foundation });
                spoil--;
            }
            if (cells.Count == 0) why = "a rampa já está feita";
            return cells.Count > 0;
        }

        /// <summary>
        /// Ponte entre duas margens: tabuleiro de CartRules.BridgeWidth no nível da margem mais baixa,
        /// com estacas até o fundo a cada CartRules.PileEvery blocos. Recusada com vão maior que
        /// CartRules.BridgeSpan ou margens com mais de CartRules.BridgeLevels de diferença.
        /// </summary>
        /// <summary>
        /// H4-4 · passadiço de um ponto a outro do pântano, 3 de largura: sobre a lama o bloco do topo
        /// vira tábua; sobre a poça a tábua fica no nível da lama. Só onde há lama ou poça; até
        /// CartRules.BoardwalkSpan blocos.
        /// </summary>
        public bool PlanBoardwalk(int3 a, int3 b, List<PlannedVoxel> cells, out string why)
        {
            cells.Clear();
            why = null;
            int2 delta = b.xz - a.xz;
            if (delta.Equals(int2.zero)) { why = "clique no começo e no fim"; return false; }
            int2 dir = math.abs(delta.x) >= math.abs(delta.y) ? new int2((int)math.sign(delta.x), 0) : new int2(0, (int)math.sign(delta.y));
            int length = math.abs(math.csum(delta * dir));
            if (length > CartRules.BoardwalkSpan) { why = $"mais de {CartRules.BoardwalkSpan} blocos"; return false; }
            if (!CanPlan) { why = "mapa indisponível"; return false; }
            int2 side = new int2(-dir.y, dir.x);
            EntityManager.CompleteAllTrackedJobs();
            CartSurface surface = Surface();
            TerrainContext ctx = TerrainContext.For(surface.Config.Seed, surface.Map);
            for (int k = 0; k <= length; k++)
            {
                int2 middle = a.xz + dir * k;
                for (int w = -(CartRules.BridgeWidth / 2); w <= CartRules.BridgeWidth / 2; w++)
                {
                    int2 xz = middle + side * w;
                    TerrainColumn column = TerrainGenerator.Column(xz.x, xz.y, ctx);
                    if (column.Swamp == SwampGround.None || column.Swamp == SwampGround.Islet) continue;
                    int deck = column.Swamp == SwampGround.Pool ? column.Surface + 1 : column.Surface;
                    int3 at = new int3(xz.x, deck, xz.y);
                    ushort here = surface.BlockOf(at, column);
                    if (here == BlockIds.Boardwalk) continue;
                    if (column.Swamp == SwampGround.Mud && !CartRules.Bogs(here)) continue; // já mexido por alguém
                    cells.Add(new PlannedVoxel { Voxel = at, Block = BlockIds.Boardwalk, Stage = BuildStage.Foundation });
                    for (int y = deck + 1; y <= deck + CharacterScale.BodyCells; y++)
                    {
                        ushort above = surface.BlockOf(new int3(xz.x, y, xz.y), column);
                        if (above != BlockIds.Air && above != BlockIds.Water)
                            cells.Add(new PlannedVoxel { Voxel = new int3(xz.x, y, xz.y), Block = BlockIds.Air, Stage = BuildStage.Foundation });
                    }
                }
            }
            if (cells.Count == 0) why = "sem lama nem poça aqui (ou o passadiço já está feito)";
            return cells.Count > 0;
        }

        /// <summary>Testes (H4-4): a carroça passa de uma célula a outra vizinha (pelo planejador)?</summary>
        public bool CartCanStep(int3 from, int3 to)
        {
            EntityManager.CompleteAllTrackedJobs();
            CartSurface surface = Surface();
            TerrainContext ctx = TerrainContext.For(surface.Config.Seed, surface.Map);
            return surface.CartStep(from, to, TerrainGenerator.Column(from.x, from.z, ctx), TerrainGenerator.Column(to.x, to.z, ctx)) != CartSurface.CartNone;
        }

        public bool PlanBridge(int3 a, int3 b, List<PlannedVoxel> cells, out string why)
        {
            cells.Clear();
            why = null;
            int2 delta = b.xz - a.xz;
            if (delta.Equals(int2.zero)) { why = "clique numa margem e na outra"; return false; }
            if (math.abs(a.y - b.y) > CartRules.BridgeLevels) { why = $"margens em níveis diferentes (mais de {CartRules.BridgeLevels})"; return false; }
            int2 dir = math.abs(delta.x) >= math.abs(delta.y) ? new int2((int)math.sign(delta.x), 0) : new int2(0, (int)math.sign(delta.y));
            int length = math.abs(math.csum(delta * dir));
            if (length - 1 > CartRules.BridgeSpan) { why = $"vão maior que {CartRules.BridgeSpan}"; return false; }
            if (length < 2) { why = "as margens já se tocam"; return false; }
            if (!CanPlan) { why = "mapa indisponível"; return false; }
            int2 side = new int2(-dir.y, dir.x);
            EntityManager.CompleteAllTrackedJobs();
            CartSurface surface = Surface();
            int deck = math.min(a.y, b.y) - 1;
            var piles = new List<PlannedVoxel>();
            for (int k = 1; k < length; k++)
            {
                int2 middle = a.xz + dir * k;
                for (int w = -(CartRules.BridgeWidth / 2); w <= CartRules.BridgeWidth / 2; w++)
                {
                    int2 xz = middle + side * w;
                    int3 at = new int3(xz.x, deck, xz.y);
                    if (surface.BlockOf(at) != BlockIds.BridgeDeck) cells.Add(new PlannedVoxel { Voxel = at, Block = BlockIds.BridgeDeck, Stage = BuildStage.Foundation });
                    for (int y = deck + 1; y <= deck + CharacterScale.BodyCells; y++)
                        if (surface.IsSolid(new int3(xz.x, y, xz.y))) cells.Add(new PlannedVoxel { Voxel = new int3(xz.x, y, xz.y), Block = BlockIds.Air, Stage = BuildStage.Foundation });
                }
                if (k % CartRules.PileEvery != 0) continue;
                // A estaca do meio, do tabuleiro até o fundo.
                for (int y = deck - 1; y >= deck - 1 - TravelRules.MostLadder; y--)
                {
                    int3 at = new int3(middle.x, y, middle.y);
                    if (surface.IsSolid(at)) break;
                    piles.Add(new PlannedVoxel { Voxel = at, Block = BlockIds.BridgePile, Stage = BuildStage.Foundation });
                }
            }
            piles.Sort((p, q) => p.Voxel.y.CompareTo(q.Voxel.y));
            cells.InsertRange(0, piles);
            if (cells.Count == 0) why = "a ponte já está feita";
            return cells.Count > 0;
        }

        /// <summary>Estrada num retângulo (fora da vila, onde o terreno pode não estar carregado): o topo do chão vira estrada.</summary>
        public bool PlanRoad(int3 min, int3 max, List<PlannedVoxel> cells, out string why)
        {
            cells.Clear();
            why = null;
            if (!CanPlan) { why = "mapa indisponível"; return false; }
            EntityManager.CompleteAllTrackedJobs();
            CartSurface surface = Surface();
            for (int z = min.z; z <= max.z; z++)
            for (int x = min.x; x <= max.x; x++)
            {
                int feet = surface.FootHeight(new int2(x, z), max.y);
                if (feet == CartSurface.Blocked) feet = surface.FootHeight(new int2(x, z), CartSurface.Blocked);
                if (feet == CartSurface.Blocked) continue;
                int3 top = new int3(x, feet - 1, z);
                ushort block = surface.BlockOf(top);
                if (block == BlockIds.Road || block == BlockIds.Bedrock || block == BlockIds.Farmland) continue;
                cells.Add(new PlannedVoxel { Voxel = top, Block = BlockIds.Road, Stage = BuildStage.Foundation });
            }
            if (cells.Count == 0) why = "nada a fazer aqui";
            return cells.Count > 0;
        }

        /// <summary>Onde ficar de pé perto de um ponto (para a frente de obra parar).</summary>
        public int3 StandNear(int3 at)
        {
            Ground(at, out int3 feet);
            return feet;
        }

        // ------------------------------------------------------------------ a frente de obra no lugar

        /// <summary>
        /// A frente de obra chegou à obra da vez: bloco a bloco (CartRules.CrewSecondsPerBlock,
        /// divididos entre quem está de pé), com o material da carroça (o aterro usa primeiro a terra
        /// do corte). Feita, vai para a próxima (rota nova a partir dali); sem mais obra, ou sem
        /// material, volta para a vila (a obra fica incompleta, com o que falta).
        /// </summary>
        void Crew(Entity g, ref TravelGroup t, float dt, double now, in VoxelWorldConfig config)
        {
            EntityManager em = EntityManager;
            TravelCart tc = em.GetComponentData<TravelCart>(g);
            Entity work = Entity.Null;
            if (em.HasBuffer<CrewJob>(g))
                foreach (CrewJob j in em.GetBuffer<CrewJob>(g))
                    if (em.Exists(j.Work) && em.HasComponent<RoadWork>(j.Work) && !em.GetComponentData<RoadWork>(j.Work).Done) { work = j.Work; break; }
            if (work == Entity.Null)
            {
                FinishCrew(g, ref t, config, null);
                return;
            }
            RoadWork w = em.GetComponentData<RoadWork>(work);
            if (!StreamAnchorsHas(work)) StreamAnchors.Put(em, work, AnchorKind.Works, StreamAnchors.ColumnOf(w.Stand, config));
            int standing = 0;
            foreach (TravelMember m in em.GetBuffer<TravelMember>(g))
                if (m.Stage == TravelStage.OnRoad && !em.HasComponent<KnockedOut>(m.Member)) standing++;
            if (standing == 0) return;
            tc.Work += dt * standing;
            em.SetComponentData(g, tc);
            DynamicBuffer<RoadWorkCell> cells = em.GetBuffer<RoadWorkCell>(work);
            int next = -1;
            for (int i = 0; i < cells.Length; i++) if (!cells[i].Done) { next = i; break; }
            if (next < 0)
            {
                Done(work, ref w);
                FinishCrew(g, ref t, config, null);
                return;
            }
            if (tc.Work < CartRules.CrewSecondsPerBlock) return;
            RoadWorkCell cell = cells[next];
            if (cell.Block == BlockIds.Air) w.Spoil++;
            else if (cell.Block == BlockIds.Dirt && w.Spoil > 0) w.Spoil--;
            else if (Colony.CostOf(cell.Block, out Item item))
            {
                if (w.Credit <= 0 || w.CreditItem != item)
                {
                    if (Carts.Take(em, tc.Cart, item, 1) == 0)
                    {
                        w.Incomplete = true;
                        w.Missing = Travel.Label64($"falta {ItemCatalog.Name(item).ToLowerInvariant()}");
                        em.SetComponentData(work, w);
                        FinishCrew(g, ref t, config, $"faltou {ItemCatalog.Name(item).ToLowerInvariant()}");
                        return;
                    }
                    w.CreditItem = item;
                    w.Credit = Colony.BlocksPerUnit(cell.Block);
                    // H4-4: com a tora de cada 3 blocos de passadiço vai 1 resina.
                    if (cell.Block == BlockIds.Boardwalk && Carts.Take(em, tc.Cart, Item.Resin, 1) == 0)
                    {
                        w.Incomplete = true;
                        w.Missing = Travel.Label64("falta resina");
                        em.SetComponentData(work, w);
                        FinishCrew(g, ref t, config, "faltou resina");
                        return;
                    }
                }
                w.Credit--;
            }
            tc.Work -= CartRules.CrewSecondsPerBlock;
            em.SetComponentData(g, tc);
            VoxelWorldBootstrap.RequestEdit(em, cell.Voxel, cell.Block);
            if (cell.Block == BlockIds.Road || cell.Block == BlockIds.BridgeDeck || cell.Block == BlockIds.Boardwalk) RoadIndex.Mark(em);
            cells = em.GetBuffer<RoadWorkCell>(work);
            cell.Done = true;
            cells[next] = cell;
            em.SetComponentData(work, w);
        }

        bool StreamAnchorsHas(Entity owner)
        {
            foreach (StreamAnchor a in EntityManager.GetBuffer<StreamAnchor>(StreamAnchors.Ensure(EntityManager), true))
                if (a.Owner == owner && a.Kind == AnchorKind.Works) return true;
            return false;
        }

        void Done(Entity work, ref RoadWork w)
        {
            EntityManager em = EntityManager;
            w.Done = true;
            w.Incomplete = false;
            w.Missing = default;
            em.SetComponentData(work, w);
            StreamAnchors.Remove(em, work, AnchorKind.Works);
            ColonyLog.Post(em, $"A frente de obra terminou a {RoadWorks.Name(w.Kind)}.", MessageKind.Goal, w.Stand);
        }

        /// <summary>A frente segue para a próxima obra da lista, ou volta (com o motivo, se parou no meio).</summary>
        void FinishCrew(Entity g, ref TravelGroup t, in VoxelWorldConfig config, string why)
        {
            EntityManager em = EntityManager;
            TravelCart tc = em.GetComponentData<TravelCart>(g);
            tc.Work = 0f;
            em.SetComponentData(g, tc);
            Entity next = Entity.Null;
            if (why == null && em.HasBuffer<CrewJob>(g))
                foreach (CrewJob j in em.GetBuffer<CrewJob>(g))
                    if (em.Exists(j.Work) && !em.GetComponentData<RoadWork>(j.Work).Done) { next = j.Work; break; }
            if (next != Entity.Null && !_pending.ContainsKey(g))
            {
                // A próxima obra, mais adiante: rota nova daqui (como num caminho cortado).
                DynamicBuffer<TravelStep> route = em.GetBuffer<TravelStep>(g);
                int here = math.clamp((int)t.Progress, 0, route.Length - 1);
                t.To = em.GetComponentData<RoadWork>(next).Stand;
                t.Replanning = true;
                Schedule(g, route[here].Cell, t.To, t.Faction, here);
                if (PlanAtOnce) Finish(g, ref t, em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds);
                return;
            }
            if (em.HasBuffer<CrewJob>(g))
                foreach (CrewJob j in em.GetBuffer<CrewJob>(g))
                {
                    if (!em.Exists(j.Work) || !em.HasComponent<RoadWork>(j.Work)) continue;
                    RoadWork w = em.GetComponentData<RoadWork>(j.Work);
                    w.Crew = Entity.Null;
                    em.SetComponentData(j.Work, w);
                    StreamAnchors.Remove(em, j.Work, AnchorKind.Works);
                }
            if (why != null)
                ColonyLog.Post(em, $"A frente de obra parou: {why}. Ela volta, e a obra fica marcada como incompleta.", MessageKind.Danger,
                    em.GetBuffer<TravelStep>(g)[math.clamp((int)t.Progress, 0, em.GetBuffer<TravelStep>(g).Length - 1)].Cell);
            TurnBack(g, ref t, "a vila", config);
        }

        /// <summary>Comida que a frente de obra leva na carroça (só ela come da carga).</summary>
        bool TakeCartFood(List<Entity> people, out Item item)
        {
            item = default;
            EntityManager em = EntityManager;
            if (people.Count == 0 || !Travel.InGroup(em, people[0], out Entity g, out TravelGroup t) || t.Errand != TravelErrand.Works
                || !em.HasComponent<TravelCart>(g)) return false;
            Entity cart = em.GetComponentData<TravelCart>(g).Cart;
            if (!em.HasBuffer<CartLoad>(cart)) return false;
            foreach (CartLoad l in em.GetBuffer<CartLoad>(cart))
            {
                if (!ItemCatalog.IsFood(l.Item) || l.Count <= 0) continue;
                item = l.Item;
                Carts.Take(em, cart, item, 1);
                return true;
            }
            return false;
        }
    }
}
