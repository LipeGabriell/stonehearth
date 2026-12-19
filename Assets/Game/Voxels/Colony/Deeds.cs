using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>What a villager has done, counted: the deeds that earn titles.</summary>
    public enum DeedKind : byte { Felled, Mined, Built, Crafted, Harvested, Foraged, Fished, Beaten, Treated, Explored, Rescued }

    /// <summary>One kind of deed and how many times this villager has done it.</summary>
    [InternalBufferCapacity(4)]
    public struct VillagerDeed : IBufferElementData
    {
        public DeedKind Kind;
        public int Count;
    }

    /// <summary>The titles already told in the diary (a bit per deed kind).</summary>
    public struct VillagerTitles : IComponentData
    {
        public int Announced;
    }

    /// <summary>What the village has unlocked by its deeds: hidden trades (a bit each), and the
    /// counts that lead there (kept by the village, so a villager leaving takes nothing with them).</summary>
    public struct ColonyUnlocks : IComponentData
    {
        public int Flags;
        public int Foraged;
    }

    /// <summary>
    /// Deeds, titles and hidden trades (the forum's "achievements and hidden jobs"): every tree
    /// felled, block dug or laid, thing made, crop brought in, bush picked, fish caught, orc beaten
    /// and wound dressed is counted for whoever did it. Enough of one kind and they are known by a
    /// title, in their sheet and in the diary. The village's foraging, enough of it, reveals a
    /// hidden trade: the beekeeper.
    /// </summary>
    public static class Deeds
    {
        public struct Title
        {
            public DeedKind Kind;
            public int Count;
            public string Name;
            /// <summary>What the title gives, for the sheet (H3-4).</summary>
            public string Effect;
        }

        /// <summary>One title per kind of deed, and what it takes.</summary>
        public static readonly Title[] Titles =
        {
            new Title { Kind = DeedKind.Felled, Count = 50, Name = "Lenhador de mão cheia", Effect = "Corta árvores 15% mais rápido." },
            new Title { Kind = DeedKind.Mined, Count = 120, Name = "Toupeira da vila", Effect = "Cava 15% mais rápido." },
            new Title { Kind = DeedKind.Built, Count = 250, Name = "Mãos de construtor", Effect = "Constrói 15% mais rápido." },
            new Title { Kind = DeedKind.Crafted, Count = 60, Name = "Artesão dedicado", Effect = "+1 faixa de qualidade no que faz." },
            new Title { Kind = DeedKind.Harvested, Count = 60, Name = "Mão verde", Effect = "10% de chance de colher 1 a mais." },
            new Title { Kind = DeedKind.Foraged, Count = 40, Name = "Catador de frutinhas", Effect = "Colhe arbusto em metade do tempo." },
            new Title { Kind = DeedKind.Fished, Count = 30, Name = "Pescador de histórias", Effect = "Pesca 20% mais rápido." },
            new Title { Kind = DeedKind.Beaten, Count = 5, Name = "Terror dos orcs", Effect = "Ataque +0,5 contra orcs." },
            new Title { Kind = DeedKind.Treated, Count = 5, Name = "Anjo da guarda", Effect = "Trata e levanta caído 25% mais rápido." },
        };

        /// <summary>The title of a kind of deed, and how many it takes (-1: none).</summary>
        public static int TitleIndex(DeedKind kind)
        {
            for (int i = 0; i < Titles.Length; i++) if (Titles[i].Kind == kind) return i;
            return -1;
        }

        /// <summary>Bushes the village must pick before the beekeeper's trade is found.</summary>
        public const int BeekeeperForaging = 50;
        public const int BeekeeperFlag = 1;
        public const int BuildingForMerit = 80;
        public const int CraftingForMerit = 25;
        public const int HarvestsForMerit = 20;

        /// <summary>Deeds that could not be counted in place (a villager or a colony from an older
        /// save, without the buffer yet): added at the next Check, never in the middle of a task
        /// (adding a buffer then would pull the rug from under what the task is holding).</summary>
        static readonly System.Collections.Generic.List<(Entity v, DeedKind kind, int n)> s_waiting = new System.Collections.Generic.List<(Entity, DeedKind, int)>();

        public static void Add(EntityManager em, Entity v, DeedKind kind, int n = 1)
        {
            if (v == Entity.Null || !em.Exists(v) || !em.HasComponent<Villager>(v)) return;
            Entity colony = kind == DeedKind.Foraged ? Colony.Ensure(em) : Entity.Null;
            if (!em.HasBuffer<VillagerDeed>(v) || (kind == DeedKind.Foraged && !em.HasComponent<ColonyUnlocks>(colony)))
            {
                s_waiting.Add((v, kind, n));
                return;
            }
            DynamicBuffer<VillagerDeed> deeds = em.GetBuffer<VillagerDeed>(v);
            bool found = false;
            int before = 0;
            for (int i = 0; i < deeds.Length; i++)
            {
                if (deeds[i].Kind != kind) continue;
                VillagerDeed d = deeds[i];
                before = d.Count;
                d.Count += n;
                deeds[i] = d;
                found = true;
                break;
            }
            if (!found) deeds.Add(new VillagerDeed { Kind = kind, Count = n });
            // Pure threshold check in the existing deed update. Only a new merit writes the villager.
            VillagerMerit earned = MeritAt(kind, before + n);
            if (earned != VillagerMerit.None && MeritAt(kind, before) == VillagerMerit.None)
                Earn(em, v, earned);
            // A title is worth something from the deed that earns it (told in the diary at the next Check).
            int t = TitleIndex(kind);
            if (t >= 0 && before + n >= Titles[t].Count) EarnTitle(em, v, kind);
            if (kind == DeedKind.Foraged)
            {
                ColonyUnlocks u = em.GetComponentData<ColonyUnlocks>(colony);
                u.Foraged += n;
                em.SetComponentData(colony, u);
            }
        }

        static VillagerMerit MeritAt(DeedKind kind, int count) => kind switch
        {
            DeedKind.Built when count >= BuildingForMerit => VillagerMerit.Builder,
            DeedKind.Crafted when count >= CraftingForMerit => VillagerMerit.Artisan,
            DeedKind.Harvested when count >= HarvestsForMerit => VillagerMerit.Grower,
            DeedKind.Explored when count > 0 => VillagerMerit.Trailblazer,
            DeedKind.Rescued when count > 0 => VillagerMerit.Rescuer,
            _ => VillagerMerit.None,
        };

        static void Earn(EntityManager em, Entity v, VillagerMerit merit)
        {
            Villager villager = em.GetComponentData<Villager>(v);
            if (villager.IsTrader || (villager.Merit & merit) == merit) return;
            villager.Merit |= merit;
            em.SetComponentData(v, villager);
        }

        static void EarnTitle(EntityManager em, Entity v, DeedKind kind)
        {
            Villager villager = em.GetComponentData<Villager>(v);
            ushort bit = (ushort)(1 << (int)kind);
            if (villager.IsTrader || (villager.Titles & bit) != 0) return;
            villager.Titles |= bit;
            em.SetComponentData(v, villager);
        }

        /// <summary>Apply accomplishments from old saves and keep any already-earned merits.</summary>
        public static void RestoreMerits(EntityManager em, Entity v)
        {
            if (!em.HasBuffer<VillagerDeed>(v)) return;
            VillagerMerit merits = VillagerMerit.None;
            foreach (VillagerDeed deed in em.GetBuffer<VillagerDeed>(v))
                merits |= MeritAt(deed.Kind, deed.Count);
            if (merits != VillagerMerit.None) Earn(em, v, merits);
            foreach (Title t in Titles)
                if (Count(em, v, t.Kind) >= t.Count) EarnTitle(em, v, t.Kind);
        }

        public static int Count(EntityManager em, Entity v, DeedKind kind)
        {
            if (!em.HasBuffer<VillagerDeed>(v)) return 0;
            foreach (VillagerDeed d in em.GetBuffer<VillagerDeed>(v)) if (d.Kind == kind) return d.Count;
            return 0;
        }

        /// <summary>The title a villager is best known by (the deed they have gone furthest past), or null.</summary>
        public static string TitleOf(EntityManager em, Entity v)
        {
            string best = null;
            float most = 1f;
            foreach (Title t in Titles)
            {
                float k = Count(em, v, t.Kind) / (float)t.Count;
                if (k >= most) { most = k; best = t.Name; }
            }
            return best;
        }

        /// <summary>Is a trade known to the village? Every trade but the hidden ones always is.</summary>
        /// <summary>Every title this villager holds, in the table's order.</summary>
        public static System.Collections.Generic.List<Title> TitlesOf(in Villager villager)
        {
            var list = new System.Collections.Generic.List<Title>();
            foreach (Title t in Titles) if (VillagerTraits.HasTitle(villager, t.Kind)) list.Add(t);
            return list;
        }

        /// <summary>H4-2: o alquimista só aparece depois da tábua do alambique.</summary>
        public static bool Known(EntityManager em, Profession p) =>
            p != Profession.FireMage && (p != Profession.Alchemist || DeepKnowledge.AlchemyUnlocked(em)); // H4-6: o Mago sai do rito
            (p != Profession.Alchemist || DeepKnowledge.AlchemyUnlocked(em))
            && (p != Profession.Druid || (AncientForests.Has(em) && AncientForests.Of(em).Known)); // H4-5: depois de falar com o espírito

        /// <summary>New titles and hidden trades: each told once in the diary.</summary>
        public static void Check(EntityManager em)
        {
            if (s_waiting.Count > 0)
            {
                var waiting = new System.Collections.Generic.List<(Entity v, DeedKind kind, int n)>(s_waiting);
                s_waiting.Clear();
                Entity colony0 = Colony.Ensure(em);
                if (!em.HasComponent<ColonyUnlocks>(colony0)) em.AddComponentData(colony0, new ColonyUnlocks());
                foreach (var w in waiting)
                {
                    if (!em.Exists(w.v) || !em.HasComponent<Villager>(w.v)) continue;
                    if (!em.HasBuffer<VillagerDeed>(w.v)) em.AddBuffer<VillagerDeed>(w.v);
                    Add(em, w.v, w.kind, w.n);
                }
            }
            using (var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerDeed)))
            using (var people = q.ToEntityArray(Allocator.Temp))
                foreach (Entity v in people)
                {
                    VillagerTitles told = em.HasComponent<VillagerTitles>(v) ? em.GetComponentData<VillagerTitles>(v) : default;
                    int before = told.Announced;
                    for (int i = 0; i < Titles.Length; i++)
                    {
                        Title t = Titles[i];
                        int bit = 1 << (int)t.Kind;
                        if ((told.Announced & bit) != 0 || Count(em, v, t.Kind) < t.Count) continue;
                        told.Announced |= bit;
                        ColonyLog.Post(em, $"{em.GetComponentData<Villager>(v).Name} agora é conhecido(a) como \"{t.Name}\" ({t.Count} feitos).", MessageKind.Goal, null, v);
                    }
                    if (told.Announced == before) continue;
                    if (em.HasComponent<VillagerTitles>(v)) em.SetComponentData(v, told);
                    else em.AddComponentData(v, told);
                }
            Entity colony = Colony.Ensure(em);
            if (!em.HasComponent<ColonyUnlocks>(colony)) return;
            ColonyUnlocks u = em.GetComponentData<ColonyUnlocks>(colony);
            if ((u.Flags & BeekeeperFlag) == 0 && u.Foraged >= BeekeeperForaging)
            {
                u.Flags |= BeekeeperFlag;
                em.SetComponentData(colony, u);
                ColonyLog.Post(em, "De tanto colher frutinhas entre as flores, a vila aprendeu a lidar com as abelhas. Com um fumigador do carpinteiro, o fazendeiro experiente colhe mais mel.", MessageKind.Goal);
            }
        }
    }

    /// <summary>What each title gives (H3-4). The thresholds are in Deeds.Titles.</summary>
    public static class TitleRules
    {
        public const float ChopFactor = 1.15f, MineFactor = 1.15f, BuildFactor = 1.15f;
        public const int CraftQualityBands = 1;
        public const float ExtraCropChance = 0.10f;
        public const int ExtraCrops = 1;
        /// <summary>A bush picked in half the time.</summary>
        public const float ForageFactor = 2f;
        public const float FishFactor = 1.2f;
        public const float OrcAttack = 0.5f;
        public const float TreatFactor = 1.25f;
    }

    /// <summary>Every couple of seconds, titles earned and trades found are told.</summary>
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    public partial class DeedSystem : SystemBase
    {
        float _timer;

        protected override void OnUpdate()
        {
            _timer -= SystemAPI.Time.DeltaTime;
            if (_timer > 0f) return;
            _timer = 2f;
            Deeds.Check(EntityManager);
        }
    }
}
