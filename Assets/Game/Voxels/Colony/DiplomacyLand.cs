using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// Terra em disputa (H3-2): cada vila tem uma área de interesse (a região dela e as 8 em volta).
    /// Posto fundado, árvores marcadas para cortar ou escavação marcada ali dentro geram uma queixa,
    /// trazida por um enviado; a resposta (foro, dividir, ignorar, sair) vale até a ocupação acabar.
    /// </summary>
    public static class Land
    {
        /// <summary>Está na área de interesse da vila (a região dela e as 8 vizinhas)?</summary>
        public static bool InInterest(in Town t, int2 xz) => math.cmax(math.abs(Regions.Of(xz) - Regions.Of(t.Location))) <= 1;

        /// <summary>O canto e o tamanho da área de interesse, em blocos (para o mapa).</summary>
        public static void Area(in Town t, out int2 min, out int2 max)
        {
            int2 r = Regions.Of(t.Location);
            min = (r - 1) * Regions.Size;
            max = (r + 2) * Regions.Size - 1;
        }

        public static int RentOf(in TownDiplomacy d) => d.Temper == Temperament.Greedy ? DiplomacyRules.RentGreedy : DiplomacyRules.Rent;

        /// <summary>O que o jogador ocupa na área da vila: um posto de pé, árvores marcadas, uma escavação. Falso se nada.</summary>
        public static bool Occupied(EntityManager em, in Town t, out int3 site, out Entity post)
        {
            site = default;
            post = Entity.Null;
            using (var q = em.CreateEntityQuery(typeof(Outpost)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                {
                    Outpost p = em.GetComponentData<Outpost>(e);
                    if (!Outposts.Standing(p) || !InInterest(t, p.Site.xz)) continue;
                    site = p.Site;
                    post = e;
                    return true;
                }
            using (var q = em.CreateEntityQuery(typeof(HarvestOrder)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                    foreach (HarvestOrder o in em.GetBuffer<HarvestOrder>(e, true))
                        if (o.Kind == HarvestKind.Tree && InInterest(t, o.Voxel.xz)) { site = o.Voxel; return true; }
            using (var q = em.CreateEntityQuery(typeof(ConstructionSite), typeof(BuildTask)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                {
                    if (!em.GetComponentData<ConstructionSite>(e).Mining) continue;
                    DynamicBuffer<BuildTask> tasks = em.GetBuffer<BuildTask>(e, true);
                    if (tasks.Length > 0 && InInterest(t, tasks[0].Voxel.xz)) { site = tasks[0].Voxel; return true; }
                }
            return false;
        }

        public static string SiteName(EntityManager em, Entity town)
        {
            Town t = em.GetComponentData<Town>(town);
            if (!Occupied(em, t, out _, out Entity post)) return "nada";
            return post != Entity.Null ? $"abandonar {em.GetComponentData<Outpost>(post).Name}" : "apagar a zona";
        }

        /// <summary>Sair: abandonar o posto, desmarcar as árvores e cancelar a escavação dentro da área.</summary>
        public static void Leave(EntityManager em, Entity town)
        {
            Town t = em.GetComponentData<Town>(town);
            for (int guard = 0; guard < 8 && Occupied(em, t, out _, out Entity post); guard++)
            {
                if (post != Entity.Null) { Outposts.Abandon(em, post); continue; }
                using (var q = em.CreateEntityQuery(typeof(HarvestOrder)))
                using (var all = q.ToEntityArray(Allocator.Temp))
                    foreach (Entity e in all)
                    {
                        DynamicBuffer<HarvestOrder> orders = em.GetBuffer<HarvestOrder>(e);
                        for (int i = orders.Length - 1; i >= 0; i--)
                            if (orders[i].Kind == HarvestKind.Tree && InInterest(t, orders[i].Voxel.xz)) orders.RemoveAt(i);
                    }
                var doomed = new List<Entity>();
                using (var q = em.CreateEntityQuery(typeof(ConstructionSite), typeof(BuildTask)))
                using (var all = q.ToEntityArray(Allocator.Temp))
                    foreach (Entity e in all)
                    {
                        if (!em.GetComponentData<ConstructionSite>(e).Mining) continue;
                        DynamicBuffer<BuildTask> tasks = em.GetBuffer<BuildTask>(e, true);
                        if (tasks.Length > 0 && InInterest(t, tasks[0].Voxel.xz)) doomed.Add(e);
                    }
                foreach (Entity e in doomed) em.DestroyEntity(e);
            }
        }

        /// <summary>
        /// O dia da terra: ocupação nova gera queixa (o enviado vem); foro pago (ou falta de moeda,
        /// que vale ignorar); coleta da divisão; queixa ignorada pesa −0,02 por dia; rivais com 10
        /// dias de queixa ignorada trazem o ultimato; o prazo do ultimato passado com a ocupação lá
        /// é guerra. Ocupação que acabou encerra a queixa.
        /// </summary>
        public static void Daily(EntityManager em, Entity town, double now, Difficulty difficulty)
        {
            Town t = em.GetComponentData<Town>(town);
            TownDiplomacy d = Diplomacy.Of(em, town);
            if (d.Enemy || d.Destroyed || now < d.RuinUntil) return;
            bool occupied = Occupied(em, t, out int3 site, out _);
            if (d.Complaint == ComplaintState.None)
            {
                if (!occupied || d.Alliance) return; // com aliança não há queixa de terra
                if (!Envoys.Request(em, town, EnvoyKind.Complaint)) return;
                d = Diplomacy.Of(em, town);
                d.Complaint = ComplaintState.Coming;
                d.ComplaintSite = site;
                Diplomacy.Set(em, town, d);
                return;
            }
            if (!occupied)
            {
                // Saiu (ou o posto caiu): a queixa acaba, e o foro para.
                d.Complaint = ComplaintState.None;
                d.IgnoredSince = 0;
                d.UltimatumUntil = 0;
                Diplomacy.Set(em, town, d);
                ColonyLog.Post(em, $"{t.Name} encerrou a queixa de terra.", MessageKind.Trade);
                return;
            }
            switch (d.Complaint)
            {
                case ComplaintState.Rent:
                {
                    Entity colony = Colony.Ensure(em);
                    Treasury money = em.GetComponentData<Treasury>(colony);
                    int rent = RentOf(d);
                    if (money.Coins >= rent)
                    {
                        money.Coins -= rent;
                        em.SetComponentData(colony, money);
                    }
                    else
                    {
                        Diplomacy.Change(em, town, -DiplomacyRules.ComplaintIgnoredPerDay); // faltou moeda: vale ignorar naquele dia
                        ColonyLog.Post(em, $"Faltou moeda para o foro de {t.Name}.", MessageKind.Danger);
                    }
                    break;
                }
                case ComplaintState.Share:
                    if (now >= d.ShareNext && !d.CollectorPending && ShareCollectors.Of(em, town) == Entity.Null)
                    {
                        d.ShareNext = now + DiplomacyRules.ShareEveryDays * WorldTime.DayLength;
                        // Lacuna M-028: a parte não sai do estoque aqui; a vila manda alguém com a carroça buscar.
                        bool any = Due(em, town, out _, out _);
                        d.CollectorPending = any;
                        Diplomacy.Set(em, town, d);
                        if (!any) Diplomacy.Change(em, town, DiplomacyRules.ShareGain); // nada a levar desta vez: a coleta foi feita
                    }
                    break;
                case ComplaintState.Ignored:
                case ComplaintState.Ultimatum:
                    Diplomacy.Change(em, town, -DiplomacyRules.ComplaintIgnoredPerDay);
                    t = em.GetComponentData<Town>(town);
                    d = Diplomacy.Of(em, town);
                    if (d.Complaint == ComplaintState.Ultimatum && d.UltimatumUntil > 0 && now >= d.UltimatumUntil)
                    {
                        War.Declare(em, town, byUltimatum: true, now);
                        return;
                    }
                    if (d.Complaint == ComplaintState.Ignored && difficulty != Difficulty.Peaceful && t.Relation < DiplomacyRules.RivalsBelow
                        && now - d.IgnoredSince >= DiplomacyRules.UltimatumAfterDays * WorldTime.DayLength && Envoys.Request(em, town, EnvoyKind.Ultimatum))
                    {
                        d = Diplomacy.Of(em, town);
                        d.Complaint = ComplaintState.Ultimatum;
                        Diplomacy.Set(em, town, d);
                    }
                    break;
            }
        }

        /// <summary>A parte da divisão agora: 1 em cada 4 pilhas do que saiu da terra deles (toras, pedra, o que o posto manda), do estoque da vila. Falso: nada a levar.</summary>
        public static bool Due(EntityManager em, Entity town, out Item item, out int count)
        {
            Town t = em.GetComponentData<Town>(town);
            item = Item.Log;
            count = 0;
            if (!Occupied(em, t, out _, out _)) return false;
            using (var q = em.CreateEntityQuery(typeof(ConstructionSite), typeof(BuildTask)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                    if (em.GetComponentData<ConstructionSite>(e).Mining && em.GetBuffer<BuildTask>(e, true).Length > 0 && InInterest(t, em.GetBuffer<BuildTask>(e, true)[0].Voxel.xz)) item = Item.Stone;
            int have = Colony.Stock(em).Get(item);
            int piles = have / OutpostRules.StackSize / DiplomacyRules.ShareOneIn;
            count = piles * OutpostRules.StackSize;
            return count > 0;
        }

        /// <summary>A resposta à queixa (pelo enviado ou por emissário).</summary>
        public static void Answer(EntityManager em, Entity town, EnvoyAnswer answer, double now)
        {
            TownDiplomacy d = Diplomacy.Of(em, town);
            Town t = em.GetComponentData<Town>(town);
            switch (answer)
            {
                case EnvoyAnswer.PayRent:
                    d.Complaint = ComplaintState.Rent;
                    d.IgnoredSince = 0;
                    ColonyLog.Post(em, $"Foro a {t.Name}: {RentOf(d)} moedas por dia.", MessageKind.Trade);
                    break;
                case EnvoyAnswer.Share:
                    d.Complaint = ComplaintState.Share;
                    d.IgnoredSince = 0;
                    d.ShareNext = now + DiplomacyRules.ShareEveryDays * WorldTime.DayLength;
                    ColonyLog.Post(em, $"Divisão com {t.Name}: a cada {DiplomacyRules.ShareEveryDays:0} dias eles levam a parte deles.", MessageKind.Trade);
                    break;
                case EnvoyAnswer.Leave:
                    Diplomacy.Set(em, town, d);
                    Leave(em, town);
                    d = Diplomacy.Of(em, town);
                    d.Complaint = ComplaintState.None;
                    d.IgnoredSince = 0;
                    d.UltimatumUntil = 0;
                    break;
                default:
                    if (d.Complaint is ComplaintState.Coming or ComplaintState.Open or ComplaintState.Rent or ComplaintState.Share)
                    {
                        d.Complaint = ComplaintState.Ignored;
                        if (d.IgnoredSince <= 0) d.IgnoredSince = now;
                    }
                    break;
            }
            Diplomacy.Set(em, town, d);
        }
    }

    /// <summary>
    /// A rixa entre duas vilas vizinhas (H3-2): a cada 20 a 30 dias, com 2 vilas conhecidas ou mais,
    /// uma dupla briga por 10 dias. Negociar com uma custa −0,05 com a outra, por visita. Mediar:
    /// presente de 30 moedas de valor ou mais e um emissário a cada uma; feito com as duas, acaba e
    /// as duas dão +0,10.
    /// </summary>
    public static class Feuds
    {
        static readonly string[] Reasons = { "pasto", "dívida", "casamento desfeito" };

        /// <summary>Tests: a rolagem do motivo e da dupla (null: do hash).</summary>
        public static int? ForcedPair;

        /// <summary>Negociou-se com esta vila (uma visita ou entrega): durante a rixa, a outra não gosta.</summary>
        public static void Dealt(EntityManager em, Entity town)
        {
            TownDiplomacy d = Diplomacy.Of(em, town);
            if (d.FeudWith == Entity.Null || !em.Exists(d.FeudWith) || !em.HasComponent<Town>(d.FeudWith)) return;
            if (StanceActions.FairDay(em)) return; // H3-3: no dia da feira a rixa não pesa
            Diplomacy.Change(em, d.FeudWith, -DiplomacyRules.FeudTrade);
        }

        /// <summary>O emissário mediou com esta vila: com as duas mediadas, a rixa acaba e as duas dão +0,10.</summary>
        public static void Mediated(EntityManager em, Entity town)
        {
            TownDiplomacy d = Diplomacy.Of(em, town);
            d.Mediated = true;
            Diplomacy.Set(em, town, d);
            Entity other = d.FeudWith;
            if (other == Entity.Null || !em.Exists(other) || !Diplomacy.Of(em, other).Mediated) return;
            End(em, town, other);
            Diplomacy.Change(em, town, DiplomacyRules.MediationGain);
            Diplomacy.Change(em, other, DiplomacyRules.MediationGain);
            ColonyLog.Post(em, $"A rixa entre {em.GetComponentData<Town>(town).Name} e {em.GetComponentData<Town>(other).Name} acabou pela mediação.", MessageKind.Goal);
        }

        static void End(EntityManager em, Entity a, Entity b)
        {
            foreach (Entity e in new[] { a, b })
            {
                if (!em.Exists(e)) continue;
                TownDiplomacy d = Diplomacy.Of(em, e);
                d.FeudWith = Entity.Null;
                d.FeudUntil = 0;
                d.Mediated = false;
                d.FeudGift = false;
                Diplomacy.Set(em, e, d);
            }
        }

        /// <summary>Começa uma rixa entre duas vilas (o diário diz o motivo).</summary>
        public static void Start(EntityManager em, Entity a, Entity b, double now, int reason)
        {
            foreach ((Entity e, Entity other) in new[] { (a, b), (b, a) })
            {
                TownDiplomacy d = Diplomacy.Of(em, e);
                d.FeudWith = other;
                d.FeudUntil = now + DiplomacyRules.FeudDays * WorldTime.DayLength;
                d.Mediated = false;
                d.FeudGift = false;
                Diplomacy.Set(em, e, d);
            }
            ColonyLog.Post(em, $"{em.GetComponentData<Town>(a).Name} e {em.GetComponentData<Town>(b).Name} estão em rixa ({Reasons[reason % Reasons.Length]}).", MessageKind.Trade);
        }

        /// <summary>
        /// O relógio das rixas (no colony: <see cref="FeudClock"/>): uma dupla nova a cada 20 a 30
        /// dias, com 2 vilas conhecidas ou mais (inimigas e arrasadas não; duas aliadas também não);
        /// a rixa acaba sozinha no prazo.
        /// </summary>
        public static void Daily(EntityManager em, double now, List<Entity> towns)
        {
            Entity colony = Colony.Ensure(em);
            FeudClock clock = em.HasComponent<FeudClock>(colony) ? em.GetComponentData<FeudClock>(colony) : default;
            var pairs = new List<(Entity, Entity)>();
            bool any = false;
            foreach (Entity e in towns)
            {
                TownDiplomacy d = Diplomacy.Of(em, e);
                if (d.FeudWith != Entity.Null && (now >= d.FeudUntil || !em.Exists(d.FeudWith)))
                {
                    string a = em.GetComponentData<Town>(e).Name.ToString();
                    string b = em.Exists(d.FeudWith) ? em.GetComponentData<Town>(d.FeudWith).Name.ToString() : "";
                    End(em, e, d.FeudWith);
                    ColonyLog.Post(em, $"A rixa entre {a} e {b} acabou.", MessageKind.Trade);
                    continue;
                }
                any |= d.FeudWith != Entity.Null;
            }
            var usable = new List<Entity>();
            foreach (Entity e in towns)
            {
                Town t = em.GetComponentData<Town>(e);
                TownDiplomacy d = Diplomacy.Of(em, e);
                if (t.Known && !d.Enemy && !d.Destroyed && now >= d.RuinUntil) usable.Add(e);
            }
            for (int i = 0; i < usable.Count; i++)
            for (int j = i + 1; j < usable.Count; j++)
                if (!(Diplomacy.Of(em, usable[i]).Alliance && Diplomacy.Of(em, usable[j]).Alliance)) pairs.Add((usable[i], usable[j]));
            if (clock.Next <= 0)
            {
                clock.Next = now + Next(now);
                Set(em, colony, clock);
                return;
            }
            if (now < clock.Next || any || pairs.Count == 0) return;
            clock.Next = now + Next(now);
            Set(em, colony, clock);
            var random = new Random(math.max(1u, math.hash(new double2(now, 7.0))));
            int pick = ForcedPair ?? random.NextInt(pairs.Count);
            (Entity x, Entity y) = pairs[math.clamp(pick, 0, pairs.Count - 1)];
            Start(em, x, y, now, random.NextInt(Reasons.Length));
        }

        static double Next(double now)
        {
            var random = new Random(math.max(1u, math.hash(new double2(now, 3.0))));
            return random.NextFloat(DiplomacyRules.FeudEveryLeast, DiplomacyRules.FeudEveryMost) * WorldTime.DayLength;
        }

        static void Set(EntityManager em, Entity colony, in FeudClock c)
        {
            if (em.HasComponent<FeudClock>(colony)) em.SetComponentData(colony, c);
            else em.AddComponentData(colony, c);
        }
    }

    /// <summary>No colony: quando vem a próxima rixa entre vizinhos.</summary>
    public struct FeudClock : IComponentData
    {
        public double Next;
    }
}
