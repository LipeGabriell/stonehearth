using System.Collections.Generic;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// H3-5 B: por que uma coisa entrou no estoque de um assentamento ou saiu dele. Vai no save (e no
    /// que está no chão e nas mãos): valor novo só no fim.
    /// </summary>
    public enum FlowCause : byte
    {
        /// <summary>Ninguém disse: quem guarda decide pelo item (StockFlows.Origin).</summary>
        None,
        /// <summary>Colhido, cortado, cavado ou caçado.</summary>
        Gathered,
        /// <summary>Feito em oficina.</summary>
        Crafted,
        /// <summary>Chegou de carroça.</summary>
        CartIn,
        Bought,
        /// <summary>Achado (expedição, ruína, acampamento).</summary>
        Found,
        /// <summary>Saiu e voltou sem ser gasto: outro estoque, sobra da mão, ferramenta de alguém.</summary>
        Moved,
        Eaten,
        /// <summary>Usado em receita.</summary>
        Recipe,
        /// <summary>Usado em obra, em peça ou noutra tarefa.</summary>
        Works,
        /// <summary>Saiu de carroça, ou na bagagem de uma viagem.</summary>
        CartOut,
        /// <summary>Vendido ou dado.</summary>
        Sold,
        /// <summary>Roubado, estragado ou destruído.</summary>
        Lost,
        /// <summary>A pilha mudou sem ninguém dizer por quê (a contagem fecha por aqui).</summary>
        Other,
    }

    /// <summary>H3-5 B: quanto de um item entrou e saiu de um assentamento num dia, por uma causa.</summary>
    [InternalBufferCapacity(0)]
    public struct StockFlow : IBufferElementData
    {
        public int Day;
        public Item Item;
        public FlowCause Cause;
        public int In, Out;
    }

    /// <summary>
    /// H3-5 B: o que o registro de um assentamento já explicou. O StockSystem compara com o que há nas
    /// pilhas; a diferença entra como Other, então quantidade final = inicial + entradas − saídas, sempre.
    /// </summary>
    public struct StockLedger : IComponentData
    {
        public ColonyStock Counted;
        /// <summary>Desde quando se registra (segundos do mundo).</summary>
        public double Since;
        /// <summary>Counted já vale (depois de carregar, a primeira contagem o refaz).</summary>
        public bool Started;
    }

    /// <summary>
    /// H3-5 B: o último dia em que um item do lugar foi gasto ou saiu (sem nenhuma saída, o dia em que ele
    /// apareceu no registro), para a marca "Encalhado", que olha mais dias que o movimento guarda.
    /// </summary>
    [InternalBufferCapacity(0)]
    public struct StockLastOut : IBufferElementData
    {
        public Item Item;
        public int Day;
    }

    /// <summary>H3-5 B: as marcas de um item no estoque de um lugar.</summary>
    [System.Flags]
    public enum StockMark : byte { None = 0, RunningOut = 1, NoRoom = 2, Stuck = 4, StoppedComing = 8 }

    /// <summary>O movimento de um item nos últimos dias.</summary>
    public struct FlowSummary
    {
        public int In, Out;
        /// <summary>Quanto entrou (sem o que saiu e voltou) hoje, ontem e anteontem.</summary>
        public int CameToday, CameYesterday, CameBefore;
        /// <summary>Dias desde a última saída (ou desde que o item apareceu).</summary>
        public int StillDays;
        /// <summary>Entrada menos saída, por dia.</summary>
        public float PerDay;
        /// <summary>O que se gasta por dia (sem o que saiu e voltou).</summary>
        public float UsedPerDay;
        /// <summary>Dias diferentes em que foi comido, usado em receita ou em obra.</summary>
        public int DaysUsed;

        /// <summary>Para quantos dias dura o que há (infinito sem gasto).</summary>
        public float Lasts(int have) => UsedPerDay > 0f ? have / UsedPerDay : float.PositiveInfinity;

        /// <summary>A marca "Acabando".</summary>
        public bool RunningOut(int have) => Lasts(have) < StockFlowRules.RunningOutDays;
    }

    public static class StockFlowRules
    {
        /// <summary>Dias guardados, com o de hoje.</summary>
        public const int Days = 3;
        /// <summary>Com menos horas de registro que isto, não há conta por dia.</summary>
        public const float LeastHours = 6f;
        /// <summary>"Acabando": dura menos que isto (dias).</summary>
        public const float RunningOutDays = 2f;
        /// <summary>Item de consumo: gasto em pelo menos tantos dias diferentes dos guardados.</summary>
        public const int ConsumedDays = 2;
        /// <summary>"Encalhado": mais que tantas unidades e nenhuma saída em tantos dias.</summary>
        public const int StuckOver = 40, StuckDays = 5;
        /// <summary>"Parou de entrar" só se diz com o dia quase no fim (hora).</summary>
        public const float StoppedHour = 18f;
    }

    /// <summary>
    /// H3-5 B, o movimento do estoque. Quem tira ou põe numa pilha diz a causa aqui (Take, Put), na hora
    /// em que acontece; o que ninguém disser, o StockSystem acerta (Reconcile). Nada disto simula.
    /// </summary>
    public static class StockFlows
    {
        static bool[] s_made;

        /// <summary>De onde vem um item que ninguém marcou: de oficina, se alguma receita o faz; senão, colhido.</summary>
        public static FlowCause Origin(Item item)
        {
            if (s_made == null)
            {
                var made = new bool[ColonyStock.ItemCount];
                foreach (RecipeDef r in Recipes.All) if ((int)r.Out < made.Length) made[(int)r.Out] = true;
                s_made = made;
            }
            return (int)item < s_made.Length && s_made[(int)item] ? FlowCause.Crafted : FlowCause.Gathered;
        }

        /// <summary>Entrou numa pilha do lugar.</summary>
        public static void Put(EntityManager em, Entity place, Item item, FlowCause cause, int count) =>
            Note(em, place, item, cause == FlowCause.None ? Origin(item) : cause, count, 0);

        /// <summary>Saiu de uma pilha do lugar.</summary>
        public static void Take(EntityManager em, Entity place, Item item, FlowCause cause, int count) => Note(em, place, item, cause, 0, count);

        /// <summary>Saiu desta pilha (o lugar é o da área em que ela está).</summary>
        public static void TakeFrom(EntityManager em, Entity pile, Item item, FlowCause cause, int count)
        {
            if (count > 0) Take(em, Settlements.Of(em, (float3)em.GetComponentData<Stockpile>(pile).Min), item, cause, count);
        }

        /// <summary>Sem o registro montado (o StockSystem o monta na primeira contagem), não anota: nenhuma
        /// mudança de estrutura aqui, quem chama pode ter as células da pilha na mão.</summary>
        static void Note(EntityManager em, Entity place, Item item, FlowCause cause, int into, int outOf)
        {
            if (into <= 0 && outOf <= 0) return;
            if (!em.HasBuffer<StockFlow>(place) || !em.HasComponent<StockLedger>(place)) return;
            StockLedger ledger = em.GetComponentData<StockLedger>(place);
            if (ledger.Started)
            {
                ledger.Counted.Add(item, into - outOf);
                em.SetComponentData(place, ledger);
            }
            int day = Today(em);
            Row(em.GetBuffer<StockFlow>(place), day, item, cause, into, outOf);
            if (em.HasBuffer<StockLastOut>(place)) Still(em.GetBuffer<StockLastOut>(place), day, item, cause != FlowCause.Moved && outOf > 0);
        }

        /// <summary>O item se mexeu: saiu (o dia de hoje), ou apareceu agora.</summary>
        static void Still(DynamicBuffer<StockLastOut> last, int day, Item item, bool went)
        {
            for (int i = 0; i < last.Length; i++)
            {
                if (last[i].Item != item) continue;
                if (went) last[i] = new StockLastOut { Item = item, Day = day };
                return;
            }
            last.Add(new StockLastOut { Item = item, Day = day });
        }

        static int Today(EntityManager em)
        {
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<WorldTime>());
            return q.CalculateEntityCount() == 1 ? q.GetSingleton<WorldTime>().Day : 1;
        }

        static void Row(DynamicBuffer<StockFlow> rows, int day, Item item, FlowCause cause, int into, int outOf)
        {
            for (int i = rows.Length - 1; i >= 0; i--)
            {
                StockFlow r = rows[i];
                if (r.Day != day || r.Item != item || r.Cause != cause) continue;
                r.In += into;
                r.Out += outOf;
                rows[i] = r;
                return;
            }
            if (rows.Length > 0 && rows[rows.Length - 1].Day != day) // o primeiro do dia: os dias velhos saem
                for (int i = rows.Length - 1; i >= 0; i--) if (rows[i].Day <= day - StockFlowRules.Days) rows.RemoveAt(i);
            rows.Add(new StockFlow { Day = day, Item = item, Cause = cause, In = into, Out = outOf });
        }

        /// <summary>
        /// O que há nas pilhas do lugar, contado agora (StockSystem): na primeira vez é o começo do
        /// registro; depois, o que mudou sem causa dita entra como Other.
        /// </summary>
        public static void Reconcile(EntityManager em, Entity place, in ColonyStock now, in WorldTime time)
        {
            if (!em.HasComponent<StockLedger>(place))
            {
                em.AddComponentData(place, new StockLedger { Counted = now, Since = time.Seconds, Started = true });
                if (!em.HasBuffer<StockFlow>(place)) em.AddBuffer<StockFlow>(place);
                if (!em.HasBuffer<StockLastOut>(place)) em.AddBuffer<StockLastOut>(place);
                for (int k = 0; k < ColonyStock.ItemCount; k++)
                    if (now.Get((Item)k) > 0) Still(em.GetBuffer<StockLastOut>(place), time.Day, (Item)k, false);
                return;
            }
            StockLedger ledger = em.GetComponentData<StockLedger>(place);
            ColonyStock count = now;
            if (ledger.Started && count.Same(ledger.Counted)) return;
            if (ledger.Started)
            {
                DynamicBuffer<StockFlow> rows = em.GetBuffer<StockFlow>(place);
                for (int k = 0; k < ColonyStock.ItemCount; k++)
                {
                    int more = count.Get((Item)k) - ledger.Counted.Get((Item)k);
                    if (more == 0) continue;
                    Row(rows, time.Day, (Item)k, FlowCause.Other, math.max(more, 0), math.max(-more, 0));
                    if (em.HasBuffer<StockLastOut>(place)) Still(em.GetBuffer<StockLastOut>(place), time.Day, (Item)k, more < 0);
                }
            }
            ledger.Counted = count;
            ledger.Started = true;
            em.SetComponentData(place, ledger);
        }

        /// <summary>
        /// O movimento de cada item do lugar nos dias guardados (hoje e os dois antes). Vazio com menos de
        /// 6 horas de registro.
        /// </summary>
        public static Dictionary<Item, FlowSummary> Summaries(EntityManager em, Entity place)
        {
            var all = new Dictionary<Item, FlowSummary>();
            if (!em.Exists(place) || !em.HasBuffer<StockFlow>(place) || !em.HasComponent<StockLedger>(place)) return all;
            WorldTime time = em.GetComponentData<WorldTime>(Colony.Ensure(em));
            int first = time.Day - StockFlowRules.Days + 1;
            double from = math.max(em.GetComponentData<StockLedger>(place).Since, (first - 1) * (double)WorldTime.DayLength);
            float days = (float)((time.Seconds - from) / WorldTime.DayLength);
            if (days < StockFlowRules.LeastHours / 24f) return all;
            var back = new Dictionary<Item, int>();
            var used = new Dictionary<Item, int>();
            var on = new HashSet<(Item, int)>();
            foreach (StockFlow r in em.GetBuffer<StockFlow>(place, true))
            {
                if (r.Day < first) continue;
                all.TryGetValue(r.Item, out FlowSummary s);
                s.In += r.In;
                s.Out += r.Out;
                if (r.Cause == FlowCause.Moved)
                {
                    back.TryGetValue(r.Item, out int b);
                    back[r.Item] = b + r.In - r.Out;
                }
                else
                {
                    used.TryGetValue(r.Item, out int u);
                    used[r.Item] = u + r.Out;
                    if (r.Day == time.Day) s.CameToday += r.In;
                    else if (r.Day == time.Day - 1) s.CameYesterday += r.In;
                    else s.CameBefore += r.In;
                    if (r.Out > 0 && r.Cause is FlowCause.Eaten or FlowCause.Recipe or FlowCause.Works && on.Add((r.Item, r.Day))) s.DaysUsed++;
                }
                all[r.Item] = s;
            }
            foreach (Item item in new List<Item>(all.Keys))
            {
                FlowSummary s = all[item];
                used.TryGetValue(item, out int gone);
                back.TryGetValue(item, out int returned);
                s.PerDay = (s.In - s.Out) / days;
                s.UsedPerDay = math.max(0, gone - math.max(0, returned)) / days;
                all[item] = s;
            }
            if (em.HasBuffer<StockLastOut>(place))
                foreach (StockLastOut l in em.GetBuffer<StockLastOut>(place, true))
                {
                    all.TryGetValue(l.Item, out FlowSummary s); // parado há dias: sem linha no movimento
                    s.StillDays = time.Day - l.Day;
                    all[l.Item] = s;
                }
            return all;
        }

        /// <summary>
        /// As marcas de um item com tanto no estoque. noRoom: há dele no chão do lugar e nenhuma pilha o
        /// aceita. "Encalhado": mais de 40 e nenhuma saída em 5 dias. "Parou de entrar": entrou ontem e
        /// anteontem e, com o dia quase no fim, não entrou hoje.
        /// </summary>
        public static StockMark Marks(in FlowSummary s, int have, bool noRoom, float hour)
        {
            StockMark m = StockMark.None;
            if (s.RunningOut(have)) m |= StockMark.RunningOut;
            if (noRoom) m |= StockMark.NoRoom;
            if (have > StockFlowRules.StuckOver && s.StillDays >= StockFlowRules.StuckDays) m |= StockMark.Stuck;
            if (hour >= StockFlowRules.StoppedHour && s.CameToday == 0 && s.CameYesterday > 0 && s.CameBefore > 0) m |= StockMark.StoppedComing;
            return m;
        }

        /// <summary>A marca mais grave, por extenso ("" sem marca).</summary>
        public static string MarkName(StockMark m) =>
            (m & StockMark.NoRoom) != 0 ? "Sem lugar" : (m & StockMark.RunningOut) != 0 ? "Acabando"
            : (m & StockMark.StoppedComing) != 0 ? "Parou de entrar" : (m & StockMark.Stuck) != 0 ? "Encalhado" : "";

        /// <summary>Item de consumo: gasto em dias diferentes, e nem comida (tem a linha dela), nem móvel, nem ferramenta, arma ou roupa.</summary>
        public static bool Consumed(Item item, in FlowSummary s) =>
            s.DaysUsed >= StockFlowRules.ConsumedDays && ItemKinds.Of(item) is not (ItemKind.Food or ItemKind.Furniture or ItemKind.Tool or ItemKind.Clothing);

        /// <summary>A causa da saída quando alguém busca algo na pilha para uma tarefa.</summary>
        public static FlowCause ForTask(TaskKind kind) => kind switch
        {
            TaskKind.Craft => FlowCause.Recipe,
            TaskKind.Eat or TaskKind.TakeLunch or TaskKind.BringFood or TaskKind.DrinkTea or TaskKind.TreatPatient or TaskKind.TreatPen
                or TaskKind.FeedAnimals or TaskKind.TendWolf or TaskKind.Tame or TaskKind.DrinkPotion or TaskKind.GivePotion => FlowCause.Eaten,
            TaskKind.LoadCart or TaskKind.PackForJourney or TaskKind.HarnessCart => FlowCause.CartOut,
            TaskKind.TakeProfession or TaskKind.TakeCart or TaskKind.Equip or TaskKind.Militia => FlowCause.Moved,
            _ => FlowCause.Works,
        };
    }
}
