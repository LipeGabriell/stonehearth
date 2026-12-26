using Hearth.Voxels.Construction;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>A cold slows; a fever puts to bed. Saved as its number. H4-4: a podridão (Miasma 100)
    /// segue as regras da febre (de cama, tratamentos), mas perde 8% por dia e não passa a ninguém.</summary>
    public enum IllnessKind : byte { Cold, Fever, Rot }

    /// <summary>
    /// A villager's illness. A cold (caught in the rain, or from someone near under the same roof)
    /// only slows work and step and passes in about two days, or at once with tea; one that runs its
    /// course with neither tea nor a night in a bed may turn into a fever. A fever stops all work
    /// and keeps them in bed until the healer has treated them enough times; each day without a
    /// treatment costs a tenth of their health.
    /// </summary>
    public struct Illness : IComponentData
    {
        public float Severity;
        /// <summary>World seconds when a cold passes on its own (a fever does not pass on its own).</summary>
        public double Until;
        public IllnessKind Kind;
        /// <summary>Treatments received, in halves (a healer's counts two, anyone else's one).</summary>
        public byte HalfTreatments;
        /// <summary>The day (WorldTime.Day) of the last treatment; 0: never treated.</summary>
        public int TreatedDay;
        /// <summary>The day whose untreated loss was last reckoned (fever).</summary>
        public int CountedDay;
        /// <summary>O dia em que caiu de cama (febre ou podridão); 0: não se sabe.</summary>
        public int StartedDay;
        /// <summary>This cold: slept a night in a bed (any bed), or had tea. Either keeps the fever away.</summary>
        public bool SleptInBed, HadTea;
    }

    /// <summary>Just over an illness: nothing is caught again until then.</summary>
    public struct Immunity : IComponentData
    {
        /// <summary>World seconds.</summary>
        public double Until;
    }

    /// <summary>A bed set aside for the sick and the weak (a green cross on it). The healthy never
    /// use it: without a common bed they sleep on the floor.</summary>
    public struct BedUse : IComponentData
    {
        public bool Infirmary;
    }

    /// <summary>The numbers of illness, of villagers and of pens.</summary>
    public static class IllnessRules
    {
        /// <summary>Chance an hour of passing a cold, and a fever, to each person within reach under the same roof (tests set them to 1).</summary>
        public static float ColdSpreadPerHour = 0.05f, FeverSpreadPerHour = 0.02f;
        public const float SpreadReach = 3f;
        /// <summary>Days nothing is caught after a cold, and after a fever.</summary>
        public const float ColdImmunityDays = 6f, FeverImmunityDays = 10f;
        /// <summary>Chance a cold with neither tea nor a bed turns into a fever (tests set it to 1).</summary>
        public static float FeverChance = 0.25f;
        /// <summary>Treatments that cure a fever; in an infirmary bed, fewer.</summary>
        public const int TreatmentsToCure = 3, TreatmentsToCureInInfirmary = 2;
        /// <summary>Seconds a treatment takes: the healer's, and anyone else's (which counts half).</summary>
        public const float HealerTreatSeconds = 10f, LaymanTreatSeconds = 30f;
        /// <summary>Health lost for each day a fever goes untreated.</summary>
        public const float UntreatedLossPerDay = 0.1f;
        /// <summary>How far a bedridden villager walks for food.</summary>
        public const float FoodReach = 10f;
        /// <summary>Seconds to hand food to someone in bed with a fever.</summary>
        public const float FoodHandSeconds = 3f;
        /// <summary>Herbal tea kept in stock while anyone (or any pen) is ill.</summary>
        public const int TeaReserve = 2;

        /// <summary>A sick pen passes it to another this near (blocks between fences), by this chance a day.</summary>
        public const int PenSpreadReach = 6;
        public const float PenSpreadChance = 0.2f;
        /// <summary>Seconds a keeper takes to treat a pen.</summary>
        public const float PenTreatSeconds = 20f;
        /// <summary>An untreated pen starts losing an animal a day once it has been sick this many days.</summary>
        public const int PenDaysBeforeLosses = 3;
        /// <summary>Mornings in a row fed and within the cap that see a pen well again without treatment.</summary>
        public const int PenWellMornings = 2;
        /// <summary>A pen sick this many days raises the alarm.</summary>
        public const int PenWarnAfterDays = 2;
    }

    public static class Colds
    {
        /// <summary>Chance an hour of catching a cold, out in the rain uncovered (tests set it to 1).</summary>
        public static float ChancePerHour = 0.03f;
        public const float WorkFactor = 0.85f, WalkFactor = 0.9f;
        public const float Days = 2f;
        /// <summary>In an infirmary bed: the cold passes twice as fast, health mends half as fast again.</summary>
        public const float InfirmaryCure = 2f, InfirmaryMend = 1.5f;

        public static bool IsSick(EntityManager em, Entity v) => em.HasComponent<Illness>(v);

        /// <summary>De cama pela febre (ou pela podridão, H4-4, que segue as mesmas regras).</summary>
        public static bool HasFever(EntityManager em, Entity v) => em.HasComponent<Illness>(v) && em.GetComponentData<Illness>(v).Kind is IllnessKind.Fever or IllnessKind.Rot;

        public static string Name(IllnessKind kind) => kind switch
        {
            IllnessKind.Fever => "Febre",
            IllnessKind.Rot => "Podridão",
            _ => "Resfriado",
        };

        /// <summary>O que o doente pensa da doença que tem.</summary>
        public static ThoughtKind ThoughtOf(IllnessKind kind) => kind switch
        {
            IllnessKind.Fever => ThoughtKind.HasAFever,
            IllnessKind.Rot => ThoughtKind.HasRot,
            _ => ThoughtKind.HasACold,
        };

        /// <summary>De cama e sem prazo: só o tratamento cura. O resfriado passa sozinho, em <see cref="Illness.Until"/>.</summary>
        public static bool NeedsTreatment(IllnessKind kind) => kind is IllnessKind.Fever or IllnessKind.Rot;

        /// <summary>A vida perdida por dia sem tratamento.</summary>
        public static float LossPerDay(IllnessKind kind) =>
            kind == IllnessKind.Rot ? Hearth.Voxels.SwampRules.RotLossPerDay : kind == IllnessKind.Fever ? IllnessRules.UntreatedLossPerDay : 0f;

        /// <summary>H4-4: a podridão (não a febre).</summary>
        public static bool HasRot(EntityManager em, Entity v) => em.HasComponent<Illness>(v) && em.GetComponentData<Illness>(v).Kind == IllnessKind.Rot;

        public static bool IsImmune(EntityManager em, Entity v, double now) => em.HasComponent<Immunity>(v) && now < em.GetComponentData<Immunity>(v).Until;

        public static bool IsInfirmary(EntityManager em, Entity bed) => em.HasComponent<BedUse>(bed) && em.GetComponentData<BedUse>(bed).Infirmary;

        public static void SetInfirmary(EntityManager em, Entity bed, bool on)
        {
            if (em.HasComponent<BedUse>(bed)) em.SetComponentData(bed, new BedUse { Infirmary = on });
            else em.AddComponentData(bed, new BedUse { Infirmary = on });
        }

        /// <summary>A new cold.</summary>
        public static Illness Cold(double now) => new Illness { Severity = 0.5f, Until = now + Days * WorldTime.DayLength, Kind = IllnessKind.Cold };

        /// <summary>A new cold for this villager: half as long for the cured (H3-4).</summary>
        public static Illness ColdFor(in Villager villager, double now)
        {
            float days = Days * (Marks.Has(villager, VillagerMark.Cured) ? MarkRules.CuredColdFactor : 1f);
            return new Illness { Severity = 0.5f, Until = now + days * WorldTime.DayLength, Kind = IllnessKind.Cold };
        }

        /// <summary>A new fever, counted from today.</summary>
        public static Illness Fever(int day) => new Illness { Severity = 1f, Until = double.MaxValue, Kind = IllnessKind.Fever, CountedDay = day, StartedDay = day };

        /// <summary>Well again: the illness goes, and nothing is caught for a while.</summary>
        public static void Recover(EntityManager em, Entity v, double now)
        {
            if (!em.HasComponent<Illness>(v)) return;
            IllnessKind kind = em.GetComponentData<Illness>(v).Kind;
            bool fever = kind == IllnessKind.Fever;
            em.RemoveComponent<Illness>(v);
            // H4-4: curada a podridão, o Miasma volta a zero (sem imunidade nem a marca de quem venceu a febre).
            if (kind == IllnessKind.Rot)
            {
                if (em.HasComponent<Miasma>(v)) { Miasma m = em.GetComponentData<Miasma>(v); m.Value = 0f; em.SetComponentData(v, m); }
                return;
            }
            var immune = new Immunity { Until = now + (fever ? IllnessRules.FeverImmunityDays : IllnessRules.ColdImmunityDays) * WorldTime.DayLength };
            if (em.HasComponent<Immunity>(v)) em.SetComponentData(v, immune);
            else em.AddComponentData(v, immune);
            if (fever) Marks.Give(em, v, VillagerMark.Cured); // H3-4: had a fever and got over it
        }

        /// <summary>Treatments still to give a fever (whole treatments, rounded up), in an infirmary bed or not.</summary>
        public static int TreatmentsLeft(in Illness ill, bool infirmary)
        {
            int need = 2 * (infirmary ? IllnessRules.TreatmentsToCureInInfirmary : IllnessRules.TreatmentsToCure);
            return math.max(0, (need - ill.HalfTreatments + 1) / 2);
        }

        /// <summary>A treatment given beside the patient (a healer's counts whole, anyone else's half).
        /// True when that was enough and the fever is gone.</summary>
        public static bool Treat(EntityManager em, Entity patient, bool byHealer, bool infirmary, int day, double now)
        {
            if (!HasFever(em, patient)) return false;
            Illness ill = em.GetComponentData<Illness>(patient);
            ill.HalfTreatments = (byte)math.min(255, ill.HalfTreatments + (byHealer ? 2 : 1));
            ill.TreatedDay = day;
            em.SetComponentData(patient, ill);
            if (TreatmentsLeft(ill, infirmary) > 0) return false;
            Recover(em, patient, now);
            return true;
        }
    }

    /// <summary>Warnings that pause the game when they come (the speed comes back after).</summary>
    public static class Alerts
    {
        public static void Warn(EntityManager em, string text, int3? at = null, Entity who = default)
        {
            ColonyLog.Post(em, text, MessageKind.Danger, at, who);
            using var q = em.CreateEntityQuery(typeof(ColonyMessage));
            if (q.IsEmpty) return;
            DynamicBuffer<ColonyMessage> log = em.GetBuffer<ColonyMessage>(q.GetSingletonEntity());
            if (log.Length == 0) return;
            ColonyMessage msg = log[log.Length - 1];
            msg.PauseOnArrival = true;
            log[log.Length - 1] = msg;
        }
    }
}
