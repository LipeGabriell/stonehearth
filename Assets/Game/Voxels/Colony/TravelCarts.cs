using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Onde a carroça não passou (H2-2): o ponto alcançável mais perto e o que faltou ali.</summary>
    public struct CartBarrier : IComponentData
    {
        public int3 Cell;
        /// <summary>Falta ponte (água funda); senão falta rampa (desnível).</summary>
        public bool Bridge;
        public Entity Cart;
        public double Since;
        /// <summary>Para onde ela ia (o nome e a célula): o aviso diz, e a rota é tentada de novo quando o chão ali muda.</summary>
        public FixedString64Bytes Destination;
        public int3 To;
        /// <summary>O chão perto mudou: tentar a rota de novo a partir desta hora (0: nada mudou).</summary>
        public double RecheckAt;
    }

    public static partial class CartRules
    {
        /// <summary>Barrada a até tantos blocos do mesmo lugar, na mesma viagem: é o mesmo impedimento.</summary>
        public const float SameBarrier = 6f;
        /// <summary>Uma mudança no chão a até tantos blocos da marca faz a rota ser tentada de novo, tantos segundos depois da última.</summary>
        public const int BarrierWatch = 32;
        public const double BarrierRecheckSeconds = 5.0;
        /// <summary>Uma mudança longe da marca (a estrada pode sair por outro lado) também faz tentar de novo, no máximo a cada tantos segundos.</summary>
        public const double BarrierFarSeconds = 60.0;
    }

    /// <summary>
    /// A carroça na estrada (H2-2): o grupo dela anda no passo de cada trecho (estrada, trilha,
    /// chão, rampa, vau), para e abre os degraus de 2 em terra, chega e estaciona.
    /// </summary>
    public partial class TravelSystem
    {
        /// <summary>
        /// Manda uma carroça com quem a conduz (e quem mais vai junto) até um ponto, como um grupo
        /// (BASE-2). A rota sai de onde a carroça está e é planejada em segundo plano pelo perfil da
        /// carroça; sem rota, não parte e diz o que falta (CartBarrier).
        /// </summary>
        internal bool SendCart(IReadOnlyList<Entity> members, Entity cart, Entity owner, int3 to, string destination,
            TravelErrand errand, out Entity group, out string why)
        {
            group = Entity.Null;
            why = null;

            if (members == null || members.Count == 0) { why = "sem condutor"; return false; }
            foreach (Entity m in members)
                if (!EntityManager.Exists(m) || EntityManager.HasComponent<OnJourney>(m)) { why = "já está em viagem"; return false; }
            var clock = System.Diagnostics.Stopwatch.StartNew();
            bool sent = SendNow(members, to, TravelFaction.Village, destination, errand, cart, owner, out group, out why);
            if (!PlanAtOnce) WorstFrameMs = math.max(WorstFrameMs, clock.Elapsed.TotalMilliseconds);
            return sent;
        }

        /// <summary>Há caminho de carroça de um ponto até perto de outro? Em segundo plano, como RouteLater, e sem mandar ninguém.</summary>
        internal RouteAnswer CartWay(Entity asker, int3 from, int3 to, List<int3> route)
        {
            if (!_queries.ContainsKey(asker) && !Ground(to, out to)) { route.Clear(); return RouteAnswer.None; }
            return RouteLater(asker, from, to, route, cart: true);
        }

        /// <summary>As colunas mexidas desde a última olhada das carroças (CartSystem as lê e limpa): é o que faz uma
        /// obra sem acesso ser olhada de novo.</summary>
        internal readonly HashSet<int2> Edited = new HashSet<int2>();
        /// <summary>Mais que isto, ninguém está olhando: some tudo (o que guardou uma falha olha de novo por dia).</summary>
        const int MostEdited = 65536;

        /// <summary>O bloco num ponto (carregado, editado ou gerado).</summary>
        public ushort BlockAt(int3 at)
        {
            if (!CanPlan) return BlockIds.Air;
            EntityManager.CompleteAllTrackedJobs();
            return Surface().BlockOf(at);
        }

        /// <summary>O passo de carroça entre duas células (CartSurface.CartNone ... CartOpen), para testes e a ferramenta.</summary>
        public int CartStepAt(int3 from, int3 to)
        {
            if (!CanPlan) return CartSurface.CartNone;
            EntityManager.CompleteAllTrackedJobs();
            return Surface().CartStep(from, to);
        }

        /// <summary>Quantas células a última CartRouteNow abriu (o custo da busca).</summary>
        public int CartSearchCells { get; private set; }

        /// <summary>Uma rota de carroça (perfil H2-2, dois níveis), aqui e agora (testes e medidas).</summary>
        public bool CartRouteNow(int3 from, int3 to, List<int3> route)
        {
            route.Clear();
            if (!CanPlan) return false;
            EntityManager.CompleteAllTrackedJobs();
            using var cells = new NativeList<int3>(1024, Allocator.TempJob);
            using var result = new NativeArray<int>(WalkPlanJob.Size, Allocator.TempJob);
            using var none = new NativeArray<int3>(0, Allocator.TempJob);
            using var stretches = new NativeArray<RouteStretch>(0, Allocator.TempJob);
            new WalkPlanJob { Surface = Surface(), From = from, To = to, Cart = true, CartStepMs = CartStepMs(), Route = cells, Result = result,
                Via = none, Stretches = stretches }.Schedule().Complete();
            CartSearchCells = result[WalkPlanJob.Expanded];
            if (result[WalkPlanJob.Found] == 0) return false;
            for (int i = 0; i < cells.Length; i++) route.Add(cells[i]);
            return true;
        }

        /// <summary>Segundos que a carroça leva numa rota (sem paradas de abrir degrau), pelo terreno de agora.</summary>
        public float CartSeconds(List<int3> route, out int opens)
        {
            opens = 0;
            if (!CanPlan || route.Count < 2) return 0f;
            EntityManager.CompleteAllTrackedJobs();
            CartSurface surface = Surface();
            float seconds = 0f;
            int last = route.Count - 1;
            for (int i = 0; i < last; i++)
            {
                int kind = surface.CartStep(route[i], route[i + 1]);
                if (kind == CartSurface.CartOpen) opens++;
                if (kind == CartSurface.CartNone) kind = CartSurface.CartLevel;
                seconds += Travel.StepLength(route[math.max(i - 1, 0)], route[i], route[i + 1], route[math.min(i + 2, last)]) * surface.CartSeconds(route[i], route[i + 1], kind);
            }
            return seconds;
        }

        void BoardCart(Entity g, Entity cart, Entity owner, Entity driver)
        {
            EntityManager em = EntityManager;
            em.AddComponentData(g, new TravelCart { Cart = cart, Owner = owner, PaceDirty = true, Driver = driver, Strain = 1f });
            em.AddBuffer<CartPace>(g);
            Cart c = em.GetComponentData<Cart>(cart);
            c.Group = g;
            em.SetComponentData(cart, c);
            if (em.HasComponent<CartArrived>(cart)) em.RemoveComponent<CartArrived>(cart);
        }

        /// <summary>Milissegundos do passo mais rápido que há no mundo (a estimativa da busca de carroça).</summary>
        int CartStepMs() =>
            RoadIndex.Has(EntityManager) ? (int)(1000f / CartRules.RoadSpeed)
            : Trails.Any(EntityManager) ? (int)(1000f / CartRules.TrailSpeed)
            : (int)(1000f / CartRules.NaturalSpeed);

        /// <summary>Sem rota de carroça: o que faltou no ponto alcançável mais perto (a marca fica numa CartBarrier).</summary>
        string NoCartWay(Entity g, in TravelGroup t, int3 nearest)
        {
            EntityManager em = EntityManager;
            TravelCart tc = em.GetComponentData<TravelCart>(g);
            bool bridge = false;
            if (CanPlan)
            {
                EntityManager.CompleteAllTrackedJobs();
                CartSurface surface = Surface();
                // Água funda num vizinho do ponto, na direção do destino ou ao lado: falta ponte.
                for (int d = 0; d < 4 && !bridge; d++)
                {
                    int2 xz = nearest.xz + (d == 0 ? new int2(1, 0) : d == 1 ? new int2(-1, 0) : d == 2 ? new int2(0, 1) : new int2(0, -1));
                    int3 at = new int3(xz.x, nearest.y, xz.y);
                    bridge = DeepWater(ref surface, at);
                }
            }
            if (nearest.Equals(default)) nearest = t.From;
            // O mesmo impedimento de antes (a carroça do posto tenta de hora em hora) é a mesma marca: o aviso é um só.
            _barrierFresh = true;
            using (var q = em.CreateEntityQuery(typeof(CartBarrier)))
            using (var old = q.ToEntityArray(Allocator.Temp))
                foreach (Entity b in old)
                {
                    CartBarrier was = em.GetComponentData<CartBarrier>(b);
                    if (was.Cart != tc.Cart) continue;
                    if (was.Bridge == bridge && was.To.Equals(t.To) && math.distance((float3)was.Cell, (float3)nearest) <= CartRules.SameBarrier) { _barrierFresh = false; continue; }
                    em.DestroyEntity(b);
                }
            _barrierBridge = bridge;
            string missing = bridge ? "falta ponte" : "falta rampa";
            if (!_barrierFresh) return missing;
            Entity e = em.CreateEntity(typeof(CartBarrier));
            em.SetName(e, "CartBarrier");
            em.SetComponentData(e, new CartBarrier
            {
                Cell = nearest, Bridge = bridge, Cart = tc.Cart, Since = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds,
                Destination = t.Destination, To = t.To,
            });
            return missing;
        }

        bool _barrierFresh, _barrierBridge;

        /// <summary>Por que um grupo não achou a rota. A frase é só para ler; a regra olha isto.</summary>
        enum NoRoute : byte { None, NoWay, NoGround, Bridge, Ramp }

        /// <summary>
        /// A carroça sem passagem: uma linha no diário por impedimento, com o lugar e o que fazer (o aviso
        /// na tela, com o botão, é o do HUD: ele lê a CartBarrier). False quando o motivo é outro.
        /// </summary>
        bool CartStopTold(Entity g, in TravelGroup t, string why, NoRoute missing, double now)
        {
            bool bridge = missing == NoRoute.Bridge;
            if (!bridge && missing != NoRoute.Ramp) return false;
            if (!_barrierFresh) return true;
            ColonyLog.PostQuiet(EntityManager, $"A carroça para {t.Destination} não partiu: {why}. " + (bridge
                ? "Há água funda no caminho: faça uma ponte ali." : "Há um desnível que ela não sobe: faça uma rampa ali."),
                MessageKind.Danger, CartBarrierCell(g, t.From));
            return true;
        }

        /// <summary>A carroça partiu (ou acabou): a marca dela sai.</summary>
        void ClearBarrier(Entity cart)
        {
            EntityManager em = EntityManager;
            using var q = em.CreateEntityQuery(typeof(CartBarrier));
            if (q.IsEmpty) return;
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity b in all) if (em.GetComponentData<CartBarrier>(b).Cart == cart) em.DestroyEntity(b);
        }

        /// <summary>
        /// Uma vez por segundo: a marca de uma carroça que não existe mais sai; quando o chão muda perto de
        /// uma, a rota é procurada de novo em segundo plano e, achada, a marca sai e o diário diz que abriu.
        /// </summary>
        void WatchBarriers(double now, NativeHashSet<int2> changed)
        {
            EntityManager em = EntityManager;
            using var q = em.CreateEntityQuery(typeof(CartBarrier));
            if (q.IsEmpty) return;
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                CartBarrier b = em.GetComponentData<CartBarrier>(e);
                if (!em.Exists(b.Cart) || !em.HasComponent<Cart>(b.Cart)) { em.DestroyEntity(e); continue; }
                bool near = false;
                foreach (int2 c in changed)
                    if (math.cmax(math.abs(c - b.Cell.xz)) <= CartRules.BarrierWatch) { near = true; break; }
                if (near)
                {
                    b.RecheckAt = now + CartRules.BarrierRecheckSeconds;
                    em.SetComponentData(e, b);
                }
                else if (b.RecheckAt <= 0 && !changed.IsEmpty)
                {
                    b.RecheckAt = now + CartRules.BarrierFarSeconds;
                    em.SetComponentData(e, b);
                }
                if (b.RecheckAt <= 0 || now < b.RecheckAt) continue;
                RouteAnswer answer = RouteLater(e, em.GetComponentData<Cart>(b.Cart).Cell, b.To, _plan, cart: true);
                if (answer == RouteAnswer.Waiting) continue;
                b.RecheckAt = 0;
                em.SetComponentData(e, b);
                if (answer != RouteAnswer.Found) continue;
                ColonyLog.Post(em, $"O caminho da carroça para {b.Destination} está aberto.", MessageKind.Goal, b.Cell);
                em.DestroyEntity(e);
            }
        }

        static bool DeepWater(ref CartSurface surface, int3 at)
        {
            for (int dy = -2; dy <= 1; dy++)
            {
                int3 feet = at + new int3(0, dy, 0);
                if (surface.Wet(feet) && surface.Wet(feet + new int3(0, 1, 0))) return true;
            }
            return false;
        }

        /// <summary>Onde pôr a marca de "falta" no aviso (a última barreira desta carroça), ou o ponto dado.</summary>
        int3 CartBarrierCell(Entity g, int3 fallback)
        {
            EntityManager em = EntityManager;
            Entity cart = em.GetComponentData<TravelCart>(g).Cart;
            using var q = em.CreateEntityQuery(typeof(CartBarrier));
            using var all = q.ToComponentDataArray<CartBarrier>(Allocator.Temp);
            foreach (CartBarrier b in all) if (b.Cart == cart) return b.Cell;
            return fallback;
        }

        void PaceChanged(Entity g)
        {
            TravelCart tc = EntityManager.GetComponentData<TravelCart>(g);
            tc.PaceDirty = true;
            EntityManager.SetComponentData(g, tc);
        }

        /// <summary>O tempo de cada passo da rota, lido do terreno de agora.</summary>
        void RefreshPace(Entity g)
        {
            EntityManager em = EntityManager;
            if (!CanPlan) return;
            EntityManager.CompleteAllTrackedJobs();
            CartSurface surface = Surface();
            DynamicBuffer<TravelStep> route = em.GetBuffer<TravelStep>(g);
            int last = route.Length - 1;
            var pace = new NativeArray<CartPace>(math.max(0, last), Allocator.Temp);
            float worn = 0f; // EXTRA-8: o desgaste (vazia) somado ao longo da rota
            for (int i = 0; i < last; i++)
            {
                int3 a = route[i].Cell, b = route[i + 1].Cell;
                int kind = surface.CartStep(a, b);
                if (kind == CartSurface.CartNone) kind = CartSurface.CartLevel; // um corte: Edits replaneja
                float length = Travel.StepLength(route[math.max(i - 1, 0)].Cell, a, b, route[math.min(i + 2, last)].Cell);
                float wear = CartWear.Step(kind, surface.BlockOf(b - new int3(0, 1, 0)), length);
                pace[i] = new CartPace { Seconds = length * surface.CartSeconds(a, b, kind), Wear = wear, Before = worn, Kind = (byte)kind };
                worn += wear;
            }
            DynamicBuffer<CartPace> buffer = em.GetBuffer<CartPace>(g);
            buffer.Clear();
            buffer.AddRange(pace);
            pace.Dispose();
            TravelCart tc = em.GetComponentData<TravelCart>(g);
            tc.PaceDirty = false;
            if (em.Exists(tc.Cart) && em.HasComponent<Cart>(tc.Cart)) tc.Strain = CartCare.Strain(em, tc.Cart);
            em.SetComponentData(g, tc);
        }

        /// <summary>
        /// Ao longo da rota pelo tempo: cada passo no seu (CartPace), no passo da carroça (o boi a
        /// 90%). Um degrau de 2 por abrir à frente: para no pé dele (Opening) até o condutor abrir.
        /// </summary>
        float AdvanceCart(Entity g, float progress, float dt)
        {
            EntityManager em = EntityManager;
            TravelCart tc = em.GetComponentData<TravelCart>(g);
            if (tc.PaceDirty || em.GetBuffer<CartPace>(g).Length != em.GetBuffer<TravelStep>(g).Length - 1) RefreshPace(g);
            tc = em.GetComponentData<TravelCart>(g);
            float to = CartReach(g, progress, dt * Carts.PaceFactor(em, tc.Cart));
            if (to <= progress) return to;
            long began = System.Diagnostics.Stopwatch.GetTimestamp();
            to = WearOn(g, tc, progress, to); // EXTRA-8: gasta o que andou
            WearMs += Elapsed(began);
            return to;
        }

        /// <summary>Até onde ela vai neste tempo, sem passar de um degrau por abrir.</summary>
        float CartReach(Entity g, float progress, float time)
        {
            EntityManager em = EntityManager;
            DynamicBuffer<CartPace> pace = em.GetBuffer<CartPace>(g);
            int last = pace.Length;
            while (time > 0f && progress < last)
            {
                int i = (int)progress;
                CartPace step = pace[i];
                if (step.Kind == CartSurface.CartOpen && progress - i < 1e-4f)
                {
                    TravelCart tc = em.GetComponentData<TravelCart>(g);
                    tc.Opening = true;
                    tc.Work = 0f;
                    em.SetComponentData(g, tc);
                    return i;
                }
                float seconds = math.max(1e-3f, step.Seconds);
                float left = (i + 1 - progress) * seconds;
                if (time < left) return progress + time / seconds;
                time -= left;
                progress = i + 1;
            }
            return math.min(progress, last);
        }

        bool CartHeld(Entity g, double now)
        {
            TravelCart tc = EntityManager.GetComponentData<TravelCart>(g);
            return tc.Opening || now < tc.HoldUntil;
        }

        /// <summary>
        /// O condutor rebaixa o degrau de 2 à frente (CartRules.OpenSeconds): o bloco sob a célula alta
        /// sai, e o degrau vira dois passos de 1. A mudança fica no terreno (edição comum; em área não
        /// carregada vai para Deltas). Se ali não dá mais para abrir, a rota é refeita.
        /// </summary>
        void Open(Entity g, ref TravelGroup t, float dt, double now)
        {
            EntityManager em = EntityManager;
            TravelCart tc = em.GetComponentData<TravelCart>(g);
            if (!tc.Opening) return;
            bool someone = false;
            foreach (TravelMember m in em.GetBuffer<TravelMember>(g))
                if (m.Stage == TravelStage.OnRoad && !em.HasComponent<KnockedOut>(m.Member)) someone = true;
            if (!someone) return;
            tc.Work += dt;
            em.SetComponentData(g, tc);
            if (tc.Work < CartRules.OpenSeconds / TownPaths.DriverWorkFactor(em)) return; // H3-3: Expansão abre 50% mais rápido
            DynamicBuffer<TravelStep> route = em.GetBuffer<TravelStep>(g);
            int i = math.clamp((int)t.Progress, 0, route.Length - 2);
            int3 a = route[i].Cell, b = route[i + 1].Cell;
            tc.Opening = false;
            tc.Work = 0f;
            tc.PaceDirty = true;
            em.SetComponentData(g, tc);
            if (!CanPlan) return;
            EntityManager.CompleteAllTrackedJobs();
            CartSurface surface = Surface();
            int kind = surface.CartStep(a, b);
            if (kind == CartSurface.CartOpen)
            {
                bool up = b.y > a.y;
                int3 high = up ? b : a;
                VoxelWorldBootstrap.RequestEdit(em, high - new int3(0, 1, 0), BlockIds.Air);
                route = em.GetBuffer<TravelStep>(g);
                int k = up ? i + 1 : i;
                route[k] = new TravelStep { Cell = high - new int3(0, 1, 0) };
                CartCare.Hit(em, tc.Cart, CartWear.WearOpen * tc.Strain); // EXTRA-8
                return;
            }
            if (kind != CartSurface.CartNone) return; // aberto por outro, ou já passável
            // Não dá mais para abrir (alguém construiu ali): outra rota, do último da fila.
            if (_pending.ContainsKey(g)) return;
            t.Replanning = true;
            int tail = Tail(g, t);
            _cutAt = i + 1; // EXTRA-2: o degrau que não abre é o corte (lido já no Schedule)
            Schedule(g, route[tail].Cell, t.To, t.Faction, tail);
            if (PlanAtOnce) Finish(g, ref t, now);
        }

        /// <summary>A carroça fica onde o primeiro da fila está.</summary>
        void PlaceCart(Entity g, in TravelGroup t)
        {
            EntityManager em = EntityManager;
            TravelCart tc = em.GetComponentData<TravelCart>(g);
            if (!em.Exists(tc.Cart)) return;
            DynamicBuffer<TravelStep> route = em.GetBuffer<TravelStep>(g);
            Cart c = em.GetComponentData<Cart>(tc.Cart);
            c.Cell = route[math.clamp((int)t.Progress, 0, route.Length - 1)].Cell;
            em.SetComponentData(tc.Cart, c);
        }

        /// <summary>Os passos do grupo da vila na trilha (H2-2): cada um soma ao bloco pisado; a carroça, mais.</summary>
        void Tread(Entity g, int before, int lead)
        {
            EntityManager em = EntityManager;
            TrailSystem trails = World.GetExistingSystemManaged<TrailSystem>();
            if (trails == null) return;
            int people = 0;
            foreach (TravelMember m in em.GetBuffer<TravelMember>(g)) if (m.Stage == TravelStage.OnRoad && em.HasComponent<Villager>(m.Member)) people++;
            int points = people * CartRules.TrailStep + (em.HasComponent<TravelCart>(g) ? CartRules.TrailCartStep : 0);
            if (em.HasComponent<TravelCart>(g)) points = (int)math.round(points * TownPaths.DriverWorkFactor(em)); // H3-3: Expansão
            if (points <= 0) return;
            DynamicBuffer<TravelStep> route = em.GetBuffer<TravelStep>(g);
            for (int i = math.max(before + 1, 0); i <= lead && i < route.Length; i++) trails.Step(route[i].Cell, points);
        }

        /// <summary>
        /// Na ponta da rota: a entrega é paga e o grupo volta; a frente de obra trabalha ali.
        /// Falso quando é a chegada comum (estaciona).
        /// </summary>
        bool CartThere(Entity g, ref TravelGroup t, float dt, double now, in VoxelWorldConfig config)
        {
            if (t.Homeward) return false;
            EntityManager em = EntityManager;
            TravelCart tc = em.GetComponentData<TravelCart>(g);
            if (t.Errand == TravelErrand.Deliver)
            {
                Trade.Delivered(em, tc.Owner, tc.Cart, em.GetBuffer<TravelStep>(g));
                TurnHome(g, ref t, "a vila", config);
                return true;
            }
            if (t.Errand == TravelErrand.Works)
            {
                Crew(g, ref t, dt, now, config);
                return true;
            }
            if (t.Errand == TravelErrand.Salvage) return SalvageThere(g, ref t, dt, now, config); // EXTRA-8
            if (t.Errand == TravelErrand.Tribute)
            {
                // H3-3: o tributo chega à beira do acampamento: a comida fica, o grupo volta.
                StanceActions.TributeArrived(em, tc.Cart);
                TurnHome(g, ref t, "a vila", config);
                return true;
            }
            return false;
        }

        /// <summary>A carroça chegou ao fim da rota: estaciona ali; a carga da entrega que voltou vai para o chão.</summary>
        void CartHome(Entity g, in TravelGroup t, int3 cell)
        {
            EntityManager em = EntityManager;
            TravelCart tc = em.GetComponentData<TravelCart>(g);
            Entity cart = tc.Cart;
            if (!em.Exists(cart) || !em.HasComponent<Cart>(cart)) return;
            Cart c = em.GetComponentData<Cart>(cart);
            c.Group = Entity.Null;
            c.Cell = cell;
            em.SetComponentData(cart, c);
            UnyokeOx(cart);
            if (t.Errand is TravelErrand.Deliver or TravelErrand.Works or TravelErrand.Tribute or TravelErrand.Salvage)
            {
                Carts.Unload(em, cart, cell);
                if (t.Errand == TravelErrand.Deliver) Trade.CartBack(em, tc.Owner);
                Carts.Release(em, cart);
                return;
            }
            var arrived = new CartArrived { Cell = cell, There = !t.Homeward };
            if (em.HasComponent<CartArrived>(cart)) em.SetComponentData(cart, arrived);
            else em.AddComponentData(cart, arrived);
        }

        /// <summary>O grupo acabou sem chegar (rota não achada, condutor caído): a carroça para onde está, com a carga.</summary>
        /// <param name="setOff">Falso: chamada de volta antes de partir (EXTRA-4); a carroça ainda está onde carregou.</param>
        void CartStops(Entity g, bool setOff)
        {
            EntityManager em = EntityManager;
            TravelCart tc = em.GetComponentData<TravelCart>(g);
            Entity cart = tc.Cart;
            if (!em.Exists(cart) || !em.HasComponent<Cart>(cart)) return;
            Cart c = em.GetComponentData<Cart>(cart);
            if (c.Group != g) return;
            c.Group = Entity.Null;
            em.SetComponentData(cart, c);
            UnyokeOx(cart);
            TravelGroup t = em.GetComponentData<TravelGroup>(g);
            bool home = t.State == TravelState.Planning || !setOff; // nem saiu
            if (t.Errand == TravelErrand.Deliver && home)
            {
                Carts.Unload(em, cart, c.Cell);
                Trade.CartBack(em, tc.Owner);
                Carts.Release(em, cart);
                return;
            }
            if ((t.Errand is TravelErrand.Works or TravelErrand.Tribute or TravelErrand.Salvage) && home)
            {
                Carts.Unload(em, cart, c.Cell);
                Carts.Release(em, cart);
                if (t.Errand == TravelErrand.Tribute) StanceActions.TributeDidNotLeave(em); // H3-3: o tributo que nem saiu não conta
                return;
            }
            var arrived = new CartArrived { Cell = c.Cell, There = false };
            if (em.HasComponent<CartArrived>(cart)) em.SetComponentData(cart, arrived);
            else em.AddComponentData(cart, arrived);
        }

        void UnyokeOx(Entity cart)
        {
            EntityManager em = EntityManager;
            Cart c = em.GetComponentData<Cart>(cart);
            if (c.Ox == Entity.Null || !em.Exists(c.Ox) || !em.HasComponent<Animal>(c.Ox)) return;
            Animal ox = em.GetComponentData<Animal>(c.Ox);
            ox.Yoke = Entity.Null; // volta ao cercado entre as viagens; continua ligado à carroça
            em.SetComponentData(c.Ox, ox);
        }

        // ------------------------------------------------------------------ save

        /// <summary>Quem a viagem da carroça serve, para o save: 1 vila vizinha, 2 posto (pelo nome).</summary>
        internal static void OwnerOf(EntityManager em, Entity owner, out int kind, out string name)
        {
            kind = 0;
            name = null;
            if (owner == Entity.Null || !em.Exists(owner)) return;
            if (em.HasComponent<Town>(owner)) { kind = 1; name = em.GetComponentData<Town>(owner).Name.ToString(); }
            else if (em.HasComponent<Outpost>(owner)) { kind = 2; name = em.GetComponentData<Outpost>(owner).Name.ToString(); }
        }

        internal static Entity FindOwner(EntityManager em, int kind, string name)
        {
            if (kind == 1)
            {
                using var q = em.CreateEntityQuery(typeof(Town));
                using var all = q.ToEntityArray(Allocator.Temp);
                foreach (Entity e in all) if (em.GetComponentData<Town>(e).Name.ToString() == name) return e;
            }
            if (kind == 2)
            {
                using var q = em.CreateEntityQuery(typeof(Outpost));
                using var all = q.ToEntityArray(Allocator.Temp);
                foreach (Entity e in all) if (em.GetComponentData<Outpost>(e).Name.ToString() == name) return e;
            }
            return Entity.Null;
        }
    }
}
