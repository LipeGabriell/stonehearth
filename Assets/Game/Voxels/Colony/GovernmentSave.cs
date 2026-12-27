using System;
using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;

namespace Hearth.Village
{
    /// <summary>
    /// O save do governo e da postura (H3-3): quando o governo foi escolhido e a reforma em curso
    /// (tempos incertos), o decreto pedido e em vigor e quando acabou o último, a assembleia, a
    /// promessa (prazo e resultado), a reeleição, o herdeiro; o tributo, a feira marcada e os
    /// convidados, a ordem de treino; os contratos e as vilas com contrato rompido; quem foi
    /// convocado no Recrutamento e o cansaço depois. A postura, o governo e os caminhos (escolhidos
    /// e pendentes) vão em ColonyPaths (GameSave). As vilas vão pelo nome; os moradores, pelo número.
    /// </summary>
    [Serializable]
    public class GovernmentSave
    {
        [Serializable] public class ContractDto { public string town; public int item, count, price, done; public double signed, due; public bool onRoad; }
        [Serializable] public class BanDto { public string town; public double until; }
        [Serializable] public class TiredDto { public int id; public double until; }

        public bool has;
        public double chosenAt, unrestUntil, decreeUntil, decreeEndedAt, nextAssemblyAt, assemblyStartedAt, promiseFrom, promiseUntil, festivalAt, nextElectionAt;
        public double tributeAt, fairAt, fairMarkedAt; public int tributeCamp;
        public int rulerId, pending, active, offerA, offerB, promise, promiseBase, lastPromise;
        public bool needsRuler, assemblyOn, promiseLost, lastKept, fairOpened, training;
        public float assemblyHeld;
        public List<string> fairGuests = new List<string>();
        public List<ContractDto> contracts = new List<ContractDto>();
        public List<BanDto> bans = new List<BanDto>();
        public List<int> called = new List<int>();
        public List<TiredDto> tired = new List<TiredDto>();

        static string NameOf(EntityManager em, Entity town) =>
            town != Entity.Null && em.Exists(town) && em.HasComponent<Town>(town) ? em.GetComponentData<Town>(town).Name.ToString() : null;

        static Entity TownNamed(EntityManager em, string name)
        {
            if (string.IsNullOrEmpty(name)) return Entity.Null;
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Town>());
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all) if (em.GetComponentData<Town>(e).Name.ToString() == name) return e;
            return Entity.Null;
        }

        public static GovernmentSave Capture(EntityManager em)
        {
            var s = new GovernmentSave();
            Entity colony = Colony.Ensure(em);
            if (em.HasComponent<ColonyGovernment>(colony))
            {
                ColonyGovernment g = em.GetComponentData<ColonyGovernment>(colony);
                s.has = true;
                s.chosenAt = g.ChosenAt; s.unrestUntil = g.UnrestUntil; s.rulerId = g.RulerId; s.needsRuler = g.NeedsRuler;
                s.pending = (int)g.Pending; s.active = (int)g.Active; s.decreeUntil = g.DecreeUntil; s.decreeEndedAt = g.DecreeEndedAt;
                s.nextAssemblyAt = g.NextAssemblyAt; s.assemblyOn = g.AssemblyOn; s.assemblyHeld = g.AssemblyHeld; s.assemblyStartedAt = g.AssemblyStartedAt;
                s.offerA = (int)g.OfferA; s.offerB = (int)g.OfferB; s.promise = (int)g.Promise; s.promiseFrom = g.PromiseFrom; s.promiseUntil = g.PromiseUntil;
                s.promiseLost = g.PromiseLost; s.promiseBase = g.PromiseBase; s.lastPromise = (int)g.LastPromise; s.lastKept = g.LastKept;
                s.festivalAt = g.FestivalAt; s.nextElectionAt = g.NextElectionAt;
                s.tributeAt = g.TributeAt; s.tributeCamp = g.TributeCamp; s.fairAt = g.FairAt; s.fairMarkedAt = g.FairMarkedAt; s.fairOpened = g.FairOpened; s.training = g.Training;
            }
            if (em.HasBuffer<FairGuest>(colony))
                foreach (FairGuest f in em.GetBuffer<FairGuest>(colony, true)) if (NameOf(em, f.Town) is string n) s.fairGuests.Add(n);
            if (em.HasBuffer<TradeContract>(colony))
                foreach (TradeContract c in em.GetBuffer<TradeContract>(colony, true))
                    s.contracts.Add(new ContractDto { town = NameOf(em, c.Town), item = (int)c.Item, count = c.Count, price = c.Price, done = c.Done, signed = c.Signed, due = c.Due, onRoad = c.OnRoad });
            if (em.HasBuffer<ContractBan>(colony))
                foreach (ContractBan b in em.GetBuffer<ContractBan>(colony, true)) s.bans.Add(new BanDto { town = NameOf(em, b.Town), until = b.Until });
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<DecreeCalled>(), ComponentType.ReadOnly<Villager>()))
            using (var all = q.ToComponentDataArray<Villager>(Allocator.Temp))
                foreach (Villager v in all) s.called.Add(v.Id);
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<DecreeFatigue>(), ComponentType.ReadOnly<Villager>()))
            using (var people = q.ToEntityArray(Allocator.Temp))
                foreach (Entity v in people) s.tired.Add(new TiredDto { id = em.GetComponentData<Villager>(v).Id, until = em.GetComponentData<DecreeFatigue>(v).Until });
            return s;
        }

        /// <summary>Depois das vilas e dos moradores.</summary>
        public static void Restore(EntityManager em, GovernmentSave s)
        {
            Entity colony = Colony.Ensure(em);
            if (em.HasComponent<ColonyGovernment>(colony)) em.RemoveComponent<ColonyGovernment>(colony);
            if (em.HasBuffer<FairGuest>(colony)) em.RemoveComponent<FairGuest>(colony);
            if (em.HasBuffer<TradeContract>(colony)) em.RemoveComponent<TradeContract>(colony);
            if (em.HasBuffer<ContractBan>(colony)) em.RemoveComponent<ContractBan>(colony);
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<DecreeCalled>())) em.RemoveComponent<DecreeCalled>(q);
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<DecreeFatigue>())) em.RemoveComponent<DecreeFatigue>(q);
            if (s == null) return;
            if (s.has)
                em.AddComponentData(colony, new ColonyGovernment
                {
                    ChosenAt = s.chosenAt, UnrestUntil = s.unrestUntil, RulerId = s.rulerId, NeedsRuler = s.needsRuler,
                    Pending = (Decree)s.pending, Active = (Decree)s.active, DecreeUntil = s.decreeUntil, DecreeEndedAt = s.decreeEndedAt,
                    NextAssemblyAt = s.nextAssemblyAt, AssemblyOn = s.assemblyOn, AssemblyHeld = s.assemblyHeld, AssemblyStartedAt = s.assemblyStartedAt,
                    OfferA = (Pledge)s.offerA, OfferB = (Pledge)s.offerB, Promise = (Pledge)s.promise, PromiseFrom = s.promiseFrom, PromiseUntil = s.promiseUntil,
                    PromiseLost = s.promiseLost, PromiseBase = s.promiseBase, LastPromise = (Pledge)s.lastPromise, LastKept = s.lastKept,
                    FestivalAt = s.festivalAt, NextElectionAt = s.nextElectionAt,
                    TributeAt = s.tributeAt, TributeCamp = s.tributeCamp, FairAt = s.fairAt, FairMarkedAt = s.fairMarkedAt, FairOpened = s.fairOpened, Training = s.training,
                });
            if (s.fairGuests.Count > 0)
            {
                em.AddBuffer<FairGuest>(colony);
                foreach (string n in s.fairGuests) { Entity t = TownNamed(em, n); if (t != Entity.Null) em.GetBuffer<FairGuest>(colony).Add(new FairGuest { Town = t }); }
            }
            if (s.contracts.Count > 0)
            {
                em.AddBuffer<TradeContract>(colony);
                foreach (ContractDto c in s.contracts)
                {
                    Entity t = TownNamed(em, c.town);
                    if (t == Entity.Null) continue;
                    em.GetBuffer<TradeContract>(colony).Add(new TradeContract { Town = t, Item = (Item)c.item, Count = c.count, Price = c.price, Done = c.done, Signed = c.signed, Due = c.due, OnRoad = c.onRoad });
                }
            }
            if (s.bans.Count > 0)
            {
                em.AddBuffer<ContractBan>(colony);
                foreach (BanDto b in s.bans)
                {
                    Entity t = TownNamed(em, b.town);
                    if (t != Entity.Null) em.GetBuffer<ContractBan>(colony).Add(new ContractBan { Town = t, Until = b.until });
                }
            }
            var byId = new Dictionary<int, Entity>();
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<Villager>()))
            using (var people = q.ToEntityArray(Allocator.Temp))
                foreach (Entity v in people) byId[em.GetComponentData<Villager>(v).Id] = v;
            foreach (int id in s.called) if (byId.TryGetValue(id, out Entity v)) em.AddComponent<DecreeCalled>(v);
            foreach (TiredDto t in s.tired) if (byId.TryGetValue(t.id, out Entity v)) em.AddComponentData(v, new DecreeFatigue { Until = t.until });
        }
    }
}
