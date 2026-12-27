using System.Collections.Generic;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Os números das alianças (EXTRA-10, VALORES DE TESTE).</summary>
    public static class RingRules
    {
        /// <summary>Uma joia de ouro por pessoa: cada um do par leva uma ao outro.</summary>
        public const int JewelsEach = 1;
        /// <summary>Ânimo de quem usa a aliança do casamento, enquanto dura, em centésimos.</summary>
        public static int Mood => Thoughts.Value(ThoughtKind.WearsAWeddingRing);
        /// <summary>Segundos da entrega.</summary>
        public const float GiveSeconds = 2f;
        /// <summary>A até quantos blocos do par a entrega acontece, e quantas vezes vai atrás dele.</summary>
        public const float Reach = 3f;
        public const int MostTries = 8;
    }

    /// <summary>
    /// As joias de ouro que alguém usa (EXTRA-10): a do próprio casamento e as herdadas da família.
    /// Cada uma é uma joia de verdade, que saiu do estoque e um dia passa adiante.
    /// </summary>
    public struct FamilyRings : IComponentData
    {
        /// <summary>1 com a aliança do casamento de hoje.</summary>
        public byte Wedding;
        /// <summary>Alianças de quem se foi, guardadas.</summary>
        public byte Kept;

        public int Count => Wedding + Kept;
    }

    public static class Rings
    {
        public static FamilyRings Of(EntityManager em, Entity v) => em.HasComponent<FamilyRings>(v) ? em.GetComponentData<FamilyRings>(v) : default;

        public static void Set(EntityManager em, Entity v, FamilyRings r)
        {
            if (em.HasComponent<FamilyRings>(v)) em.SetComponentData(v, r);
            else if (r.Count > 0) em.AddComponentData(v, r);
        }

        /// <summary>Usa a aliança de um casamento que dura.</summary>
        public static bool Wears(EntityManager em, Entity v) => em.HasComponent<Family>(v) && Of(em, v).Wedding > 0;

        /// <summary>O par recebe a aliança (a joia já saiu da mão de quem a trouxe).</summary>
        public static void Give(EntityManager em, Entity from, Entity to)
        {
            FamilyRings r = Of(em, to);
            r.Wedding = 1;
            Set(em, to, r);
            if (em.HasBuffer<Thought>(to)) Thoughts.Set(em.GetBuffer<Thought>(to), ThoughtKind.WearsAWeddingRing, true);
            ColonyLog.Post(em, $"{em.GetComponentData<Villager>(from).Name} deu uma aliança de ouro a {em.GetComponentData<Villager>(to).Name}.", MessageKind.Villager, null, to);
        }

        /// <summary>
        /// Alguém morreu: o que usava passa ao filho mais velho; sem filho, fica com o par; sem
        /// ninguém, cai no chão como joia. A aliança de quem ficou viúvo vira lembrança.
        /// </summary>
        public static void OnDeath(EntityManager em, Entity v, int3 at)
        {
            Villager me = em.GetComponentData<Villager>(v);
            Dictionary<int, Entity> byId = Lives.ById(em);
            Entity partner = Entity.Null;
            if (em.HasComponent<Family>(v) && byId.TryGetValue(em.GetComponentData<Family>(v).PartnerId, out Entity p) && p != v)
            {
                partner = p;
                FamilyRings theirs = Of(em, partner);
                if (theirs.Wedding > 0)
                {
                    theirs.Kept += theirs.Wedding;
                    theirs.Wedding = 0;
                    Set(em, partner, theirs);
                }
            }
            FamilyRings mine = Of(em, v);
            int count = mine.Count;
            if (count == 0) return;
            Entity heir = Entity.Null;
            int eldest = int.MaxValue;
            foreach (var pair in byId)
            {
                if (pair.Value == v || pair.Key >= eldest || !em.HasComponent<VillagerLife>(pair.Value)) continue;
                VillagerLife l = em.GetComponentData<VillagerLife>(pair.Value);
                if (l.ParentA != me.Id && l.ParentB != me.Id) continue;
                eldest = pair.Key;
                heir = pair.Value;
            }
            if (heir == Entity.Null) heir = partner;
            Set(em, v, default);
            string what = count == 1 ? "a aliança" : $"as {count} alianças";
            if (heir == Entity.Null)
            {
                StockpileOps.Drop(em, Item.Jewel, count, at);
                ColonyLog.Post(em, $"{Capital(what)} de {me.Name} {(count == 1 ? "ficou" : "ficaram")} no chão, sem ninguém da família para guardar.", MessageKind.Villager, at);
                return;
            }
            FamilyRings r = Of(em, heir);
            r.Kept = (byte)math.min(255, r.Kept + count);
            Set(em, heir, r);
            ColonyLog.Post(em, $"{em.GetComponentData<Villager>(heir).Name} guardou {what} de {me.Name}.", MessageKind.Villager, null, heir);
        }

        static string Capital(string s) => char.ToUpperInvariant(s[0]) + s.Substring(1);
    }

    public partial class VillagerSystem
    {
        /// <summary>O par ainda sem aliança, à mão para recebê-la; Null se não há a quem dar.</summary>
        Entity PartnerWithoutRing(Entity v)
        {
            EntityManager em = EntityManager;
            if (!em.HasComponent<Family>(v)) return Entity.Null;
            Entity partner = ColonyLog.Find(em, em.GetComponentData<Family>(v).PartnerId);
            if (partner == Entity.Null || !em.Exists(partner) || Rings.Of(em, partner).Wedding > 0) return Entity.Null;
            if (!Neighbours(v, partner) || em.HasComponent<OnJourney>(partner) || em.HasComponent<Away>(partner)
                || em.HasComponent<Captive>(partner) || em.HasComponent<KnockedOut>(partner)) return Entity.Null;
            return partner;
        }

        /// <summary>Há joia no estoque e o par ainda não tem aliança: busca uma e a leva a ele.</summary>
        bool TryGiveRing(Entity v)
        {
            EntityManager em = EntityManager;
            if (!em.HasComponent<Family>(v) || _raid || !Available(v, Item.Jewel, RingRules.JewelsEach) || CoolingDown(v, TaskKind.GiveRing)) return false;
            Entity partner = PartnerWithoutRing(v);
            if (partner == Entity.Null || em.GetComponentData<VillagerBody>(partner).Sleeping)
            {
                _needCooldown[(v, TaskKind.GiveRing)] = _now + 60.0;
                return false;
            }
            Begin(v, new VillagerTask { Kind = TaskKind.GiveRing, Entity = partner, Item = Item.Jewel, Count = RingRules.JewelsEach,
                Target = em.GetComponentData<VillagerBody>(partner).Feet }, "buscando uma aliança");
            return true;
        }

        void DoGiveRing(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            Entity partner = PartnerWithoutRing(v);
            if (partner == Entity.Null || partner != task.Entity) { Finish(v); return; } // a joia volta ao estoque
            if (task.Step <= 1)
            {
                if (!Fetch(v, ref task, Item.Jewel, RingRules.JewelsEach)) return;
                Next(v, ref task, 2);
                return;
            }
            int3 there = em.GetComponentData<VillagerBody>(partner).Feet;
            bool near = math.distance(em.GetComponentData<VillagerBody>(v).Position, em.GetComponentData<VillagerBody>(partner).Position) <= RingRules.Reach;
            if (!near)
            {
                // O par anda: vai atrás de novo, algumas vezes.
                if (task.Index >= RingRules.MostTries || !WalkToWork(v, there))
                {
                    _needCooldown[(v, TaskKind.GiveRing)] = _now + 60.0;
                    Finish(v);
                    return;
                }
                task.Index++;
                SetStatus(v, "levando uma aliança a " + em.GetComponentData<Villager>(partner).Name);
                Next(v, ref task, 3, RingRules.GiveSeconds);
                return;
            }
            if (task.Step == 2) Next(v, ref task, 3, RingRules.GiveSeconds);
            Face(v, there);
            task.Timer -= _dt;
            em.SetComponentData(v, task);
            if (task.Timer > 0f) return;
            Carrying c = Carried(v);
            if (c.Item != Item.Jewel || c.Count < RingRules.JewelsEach) { Finish(v); return; }
            SetCarried(v, c.Item, c.Count - RingRules.JewelsEach);
            Rings.Give(em, v, partner);
            Finish(v);
        }
    }
}
