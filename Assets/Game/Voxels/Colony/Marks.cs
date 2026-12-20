using System;
using System.Collections.Generic;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>What happened to a villager (H3-4): earned at the event, at most
    /// <see cref="MarkRules.Most"/> at a time, never passed to the children. Bits are saved.</summary>
    [Flags]
    public enum VillagerMark : ushort
    {
        None = 0,
        Veteran = 1 << 0,
        Scar = 1 << 1,
        Freed = 1 << 2,
        Mourner = 1 << 3,
        Cured = 1 << 4,
        HungerHardened = 1 << 5,
        Master = 1 << 6,
        Travelled = 1 << 7,
        Parent = 1 << 8,
        Founder = 1 << 9,
    }

    /// <summary>The numbers of the marks.</summary>
    public static class MarkRules
    {
        public const int Most = 3;

        public const int VeteranRaids = 3;
        public const int VeteranCourage = 10;
        /// <summary>Fighters this near a veteran fall back later, by this much courage.</summary>
        public const float VeteranReach = 6f;
        public const int NearVeteranCourage = 5;

        public const float ScarDefense = 0.25f;
        /// <summary>The first fight after the scar only.</summary>
        public const int FreshScarCourage = -15;

        public const float FreedOrcAttack = 0.5f;
        public const int RemembersCaptivity = -5;

        /// <summary>Bad thoughts weigh this much for a mourner.</summary>
        public const float MournerBadWeight = 0.8f;
        public const int MournerNoPairDays = 10;

        /// <summary>A cold lasts this much of its time for the cured.</summary>
        public const float CuredColdFactor = 0.5f;

        public const float HungerHardenedFood = 0.92f;

        /// <summary>Someone of the master's trade working this near them learns this much faster.</summary>
        public const float MasterReach = Training.MentorReach;
        public const float MasterExperience = 0.25f;

        public const int TravelledExpeditions = 3;
        public const int TravelledEnvoyTrips = 5;
        public const float TravelledSpeed = 1.1f;
        /// <summary>Hook (H3-2): relation an envoy with the mark adds per mission.</summary>
        public const float TravelledEnvoyRelation = 0.02f;

        public const int ParentChildren = 2;
        public const int ParentChildNearby = 5;

        /// <summary>Hooks (H3-1): mood living in the city they founded, decisions as its mayor.</summary>
        public const int FounderAtHome = 5;
        public const int FounderMayorDecisions = 1;
    }

    public static class Marks
    {
        public static readonly VillagerMark[] All =
        {
            VillagerMark.Veteran, VillagerMark.Scar, VillagerMark.Freed, VillagerMark.Mourner, VillagerMark.Cured,
            VillagerMark.HungerHardened, VillagerMark.Master, VillagerMark.Travelled, VillagerMark.Parent, VillagerMark.Founder,
        };

        public static string Name(VillagerMark mark) => mark switch
        {
            VillagerMark.Veteran => "Veterano",
            VillagerMark.Scar => "Cicatriz",
            VillagerMark.Freed => "Liberto",
            VillagerMark.Mourner => "Enlutado",
            VillagerMark.Cured => "Curado",
            VillagerMark.HungerHardened => "Calejado de fome",
            VillagerMark.Master => "Mestre",
            VillagerMark.Travelled => "Viajado",
            VillagerMark.Parent => "Pai ou mãe de família",
            VillagerMark.Founder => "Fundador",
            _ => "",
        };

        public static string Effect(VillagerMark mark) => mark switch
        {
            VillagerMark.Veteran => $"Recua com {MarkRules.VeteranCourage} de Coragem a mais; lutadores a até {MarkRules.VeteranReach:0} blocos, com +{MarkRules.NearVeteranCourage}.",
            VillagerMark.Scar => $"Defesa +{MarkRules.ScarDefense:0.##}. Na luta seguinte, recua mais cedo (Coragem {MarkRules.FreshScarCourage}).",
            VillagerMark.Freed => $"Ataque +{MarkRules.FreedOrcAttack:0.#} contra orcs. Humor {MarkRules.RemembersCaptivity} quando há aviso de ataque.",
            VillagerMark.Mourner => $"Pensamentos ruins pesam {Percent(1f - MarkRules.MournerBadWeight)}% menos. Sem novo par por {MarkRules.MournerNoPairDays} dias.",
            VillagerMark.Cured => $"Imune a febre. Resfriado dura metade.",
            VillagerMark.HungerHardened => $"Sente fome {Percent(1f - MarkRules.HungerHardenedFood)}% mais devagar. Não volta ao posto que deixou.",
            VillagerMark.Master => $"Quem trabalha perto dele no mesmo ofício ganha experiência {Percent(MarkRules.MasterExperience)}% mais rápido.",
            VillagerMark.Travelled => $"Em viagem, o grupo dele anda {Percent(MarkRules.TravelledSpeed - 1f)}% mais rápido.",
            VillagerMark.Parent => $"Humor +{MarkRules.ParentChildNearby} com um filho no mesmo assentamento.",
            VillagerMark.Founder => $"Humor +{MarkRules.FounderAtHome} morando na cidade que fundou.",
            _ => "",
        };

        static int Percent(float f) => (int)math.round(f * 100f);

        public static bool Has(in Villager villager, VillagerMark mark) => (villager.Marks & mark) != 0;

        public static int Count(VillagerMark marks) => math.countbits((uint)marks);

        public static List<VillagerMark> Of(in Villager villager)
        {
            var list = new List<VillagerMark>();
            foreach (VillagerMark m in All) if (Has(villager, m)) list.Add(m);
            return list;
        }

        /// <summary>A mark from something that just happened: a line in the diary. With three
        /// already, the new one waits (VillagerLife.Pending) for the player to choose which leaves,
        /// or to keep the three (<see cref="Resolve"/>). True when it went in.</summary>
        public static bool Give(EntityManager em, Entity v, VillagerMark mark)
        {
            if (v == Entity.Null || !em.Exists(v) || !em.HasComponent<Villager>(v) || !Lives.IsResident(em, v)) return false;
            Villager villager = em.GetComponentData<Villager>(v);
            if (Has(villager, mark)) return false;
            // Each mark is earned once: one that did not go in is not offered again.
            VillagerLife life = em.HasComponent<VillagerLife>(v) ? em.GetComponentData<VillagerLife>(v) : default;
            if ((life.Offered & mark) != 0) return false;
            life.Offered |= mark;
            if (em.HasComponent<VillagerLife>(v)) em.SetComponentData(v, life);
            if (Count(villager.Marks) >= MarkRules.Most)
            {
                // Uma escolha por vez: com outra esperando, esta não entra.
                if (life.Pending != VillagerMark.None || !em.HasComponent<VillagerLife>(v))
                {
                    ColonyLog.Post(em, $"{villager.Name} já guarda {MarkRules.Most} marcas: {Name(mark)} não entrou.", MessageKind.Villager, null, v);
                    return false;
                }
                life.Pending = mark;
                em.SetComponentData(v, life);
                ColonyLog.Post(em, $"{villager.Name} ganhou uma marca: {Name(mark)}. Só cabem {MarkRules.Most}.", MessageKind.Villager, null, v);
                return false;
            }
            villager.Marks |= mark;
            em.SetComponentData(v, villager);
            if (mark == VillagerMark.Scar) Lives.SetFlag(em, v, LifeFlags.ScarFresh, true);
            ColonyLog.Post(em, $"{villager.Name} agora é {Name(mark)}.", MessageKind.Goal, null, v);
            return true;
        }

        /// <summary>A marca esperando a escolha (None: nenhuma).</summary>
        public static VillagerMark Pending(EntityManager em, Entity v) =>
            em.Exists(v) && em.HasComponent<VillagerLife>(v) ? em.GetComponentData<VillagerLife>(v).Pending : VillagerMark.None;

        /// <summary>A escolha da quarta marca: leaves sai e a que esperava entra; None fica com as
        /// três de antes (a nova não entra, e não volta). Falso sem nada esperando.</summary>
        public static bool Resolve(EntityManager em, Entity v, VillagerMark leaves)
        {
            VillagerMark pending = Pending(em, v);
            if (pending == VillagerMark.None) return false;
            if (leaves != VillagerMark.None && !Replace(em, v, leaves, pending)) return false;
            VillagerLife life = em.GetComponentData<VillagerLife>(v);
            life.Pending = VillagerMark.None;
            em.SetComponentData(v, life);
            if (leaves == VillagerMark.None)
                ColonyLog.Post(em, $"{em.GetComponentData<Villager>(v).Name} ficou com as {MarkRules.Most} marcas: {Name(pending)} não entrou.", MessageKind.Villager, null, v);
            return true;
        }

        /// <summary>The player's choice at the fourth mark: one leaves, the new one goes in.</summary>
        public static bool Replace(EntityManager em, Entity v, VillagerMark leaves, VillagerMark enters)
        {
            if (!em.Exists(v) || !em.HasComponent<Villager>(v)) return false;
            Villager villager = em.GetComponentData<Villager>(v);
            if (!Has(villager, leaves) || Has(villager, enters) || Count(enters) != 1) return false;
            villager.Marks = (villager.Marks & ~leaves) | enters;
            em.SetComponentData(v, villager);
            if (enters == VillagerMark.Scar) Lives.SetFlag(em, v, LifeFlags.ScarFresh, true);
            ColonyLog.Post(em, $"{villager.Name} agora é {Name(enters)} e deixou de ser {Name(leaves)}.", MessageKind.Goal, null, v);
            return true;
        }

        /// <summary>How much a bad thought weighs for them.</summary>
        public static float BadThoughtWeight(in Villager villager) => Has(villager, VillagerMark.Mourner) ? MarkRules.MournerBadWeight : 1f;

        // ------------------------------------------------------------------ hooks for what does not exist yet

        /// <summary>H2-1: left a post for hunger. The mark, and the post they will not go back to.
        /// Nothing calls this yet (posts and hunger leaving come with H2-1).</summary>
        public static void OnLeftPostForHunger(EntityManager em, Entity v, Entity post)
        {
            if (!em.HasComponent<VillagerLife>(v)) return;
            VillagerLife life = em.GetComponentData<VillagerLife>(v);
            life.LeftPost = post;
            em.SetComponentData(v, life);
            Give(em, v, VillagerMark.HungerHardened);
        }

        /// <summary>H2-1: may they be sent to this post? Never to the one they left hungry.</summary>
        public static bool MayBeSentTo(EntityManager em, Entity v, Entity post) =>
            !em.HasComponent<Villager>(v) || !Has(em.GetComponentData<Villager>(v), VillagerMark.HungerHardened)
            || !em.HasComponent<VillagerLife>(v) || em.GetComponentData<VillagerLife>(v).LeftPost != post;

        /// <summary>Back from an expedition: three of them make them Travelled.</summary>
        public static void OnExpeditionReturned(EntityManager em, Entity v)
        {
            if (!em.HasComponent<VillagerLife>(v)) return;
            VillagerLife life = em.GetComponentData<VillagerLife>(v);
            life.Expeditions = (byte)math.min(255, life.Expeditions + 1);
            em.SetComponentData(v, life);
            if (life.Expeditions >= MarkRules.TravelledExpeditions) Give(em, v, VillagerMark.Travelled);
        }

        /// <summary>H3-2: back from an envoy's trip. Nothing calls this yet.</summary>
        public static void OnEnvoyTrip(EntityManager em, Entity v)
        {
            if (!em.HasComponent<VillagerLife>(v)) return;
            VillagerLife life = em.GetComponentData<VillagerLife>(v);
            life.EnvoyTrips = (byte)math.min(255, life.EnvoyTrips + 1);
            em.SetComponentData(v, life);
            if (life.EnvoyTrips >= MarkRules.TravelledEnvoyTrips) Give(em, v, VillagerMark.Travelled);
        }

        /// <summary>H3-2 hook: relation an envoy adds per mission on top of the mission's own.</summary>
        public static float EnvoyRelationBonus(in Villager envoy) => Has(envoy, VillagerMark.Travelled) ? MarkRules.TravelledEnvoyRelation : 0f;

        /// <summary>H3-1: the group that put up a post that became a city. Nothing calls this yet.</summary>
        public static void OnCityFounded(EntityManager em, IReadOnlyList<Entity> founders)
        {
            foreach (Entity v in founders) Give(em, v, VillagerMark.Founder);
        }

        /// <summary>H3-1 hook: decisions a founder adds as mayor of their city.</summary>
        public static int FounderMayorDecisions(in Villager mayor) => Has(mayor, VillagerMark.Founder) ? MarkRules.FounderMayorDecisions : 0;

        /// <summary>A travelling group's pace: 10% more with someone travelled in it.</summary>
        public static float TravelFactor(EntityManager em, IReadOnlyList<Entity> members)
        {
            foreach (Entity m in members)
                if (em.HasComponent<Villager>(m) && Has(em.GetComponentData<Villager>(m), VillagerMark.Travelled)) return MarkRules.TravelledSpeed;
            return 1f;
        }

        /// <summary>Reached the top level of a trade.</summary>
        public static void CheckMaster(EntityManager em, Entity v)
        {
            Villager villager = em.GetComponentData<Villager>(v);
            if (villager.Profession == Profession.Worker || Has(villager, VillagerMark.Master)) return;
            if (Professions.Level(villager.Experience) >= Professions.Level(Professions.ExpertAt)) Give(em, v, VillagerMark.Master);
        }
    }
}
