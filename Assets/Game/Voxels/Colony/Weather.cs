using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    public enum WeatherKind : byte { Clear, Rain, Storm, Snow, Fog, Wind, Drought }

    /// <summary>The weather over the colony: dry spells and showers, in game time.</summary>
    public struct Weather : IComponentData
    {
        /// <summary>What this spell is, saved as its number.</summary>
        public WeatherKind Kind;
        public bool Raining;
        /// <summary>A storm: villagers out in the open go to shelter and wait.</summary>
        public bool Heavy;
        /// <summary>When the last rain stopped (world seconds): the fields stay damp a while.</summary>
        public double LastRainEnd;
        /// <summary>World seconds (<see cref="WorldTime.Seconds"/>) when this spell ends.</summary>
        public double Until;
        public uint Seed;
    }

    /// <summary>
    /// Turns the weather over: dry for half a day to a day and a half, then a shower of one to four
    /// hours. Lives on the colony entity, beside its clock.
    /// </summary>
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    public partial class WeatherSystem : SystemBase
    {
        const float Hour = WorldTime.DayLength / 24f;
        public const float DroughtGrowth = 0.4f;

        protected override void OnCreate() => RequireForUpdate<WorldTime>();

        protected override void OnUpdate()
        {
            Entity colony = SystemAPI.GetSingletonEntity<WorldTime>();
            double now = SystemAPI.GetSingleton<WorldTime>().Seconds;
            if (!EntityManager.HasComponent<Weather>(colony))
            {
                EntityManager.AddComponentData(colony, new Weather { Raining = false, Until = now + 10 * Hour, Seed = 0x9E3779B9u });
                return;
            }
            Weather w = EntityManager.GetComponentData<Weather>(colony);
            if (now < w.Until) return;
            Advance(ref w, now);
            EntityManager.SetComponentData(colony, w);
            if (w.Kind == WeatherKind.Drought)
                ColonyLog.Post(EntityManager, "Começou a seca de verão. Mantenha água nos canais junto às lavouras ou reserve comida até a chuva voltar.", MessageKind.Goal);
        }

        /// <summary>The next spell, from the weather's own seed (so it can be told in advance): a
        /// wet spell after a dry one, except for the first transition of summer, when a drought sets in.</summary>
        public static void Advance(ref Weather w, double now)
        {
            var random = new Random(w.Seed == 0 ? 1u : w.Seed);
            bool wasWet = w.Raining || w.Kind == WeatherKind.Snow;
            if (w.Raining) w.LastRainEnd = now;
            Season season = new WorldTime { Seconds = now }.Season;
            double seasonLength = WorldTime.DaysPerSeason * (double)WorldTime.DayLength;
            double startOfSeason = math.floor(now / seasonLength) * seasonLength;
            float roll = random.NextFloat();
            if (season == Season.Summer && w.Kind != WeatherKind.Drought && now - startOfSeason < 2 * WorldTime.DayLength)
                w.Kind = WeatherKind.Drought;
            else if (!wasWet)
                w.Kind = season == Season.Winter ? WeatherKind.Snow : roll < 0.3f ? WeatherKind.Storm : WeatherKind.Rain;
            else
                w.Kind = roll < 0.15f ? WeatherKind.Fog : roll < 0.3f ? WeatherKind.Wind : WeatherKind.Clear;
            w.Raining = w.Kind == WeatherKind.Rain || w.Kind == WeatherKind.Storm;
            w.Heavy = w.Kind == WeatherKind.Storm;
            float2 dry = Seasons.DryHours(season);
            bool wet = w.Raining || w.Kind == WeatherKind.Snow;
            w.Until = now + (wet ? random.NextFloat(1f, 4f) : random.NextFloat(dry.x, dry.y)) * Hour;
            // Snow stops when winter does.
            if (w.Kind == WeatherKind.Drought) w.Until = now + random.NextFloat(3f, 4f) * WorldTime.DayLength;
            if (w.Kind is WeatherKind.Snow or WeatherKind.Drought) w.Until = math.min(w.Until, startOfSeason + seasonLength);
            w.Seed = random.NextUInt();
        }

        /// <summary>The weather of the next days (today first): a wet spell touching a day's daylight
        /// (6 h to 20 h) names the day, else the dry spell at noon. The same as the days will bring.</summary>
        public static void Forecast(in Weather now, double at, WeatherKind[] days)
        {
            Weather w = now;
            double dayStart = math.floor(at / WorldTime.DayLength) * WorldTime.DayLength;
            double start = at;
            for (int d = 0; d < days.Length; d++) days[d] = WeatherKind.Clear;
            for (int guard = 0; guard < 64; guard++)
            {
                double end = w.Until;
                for (int d = 0; d < days.Length; d++)
                {
                    double light0 = dayStart + d * WorldTime.DayLength + 6 * Hour, light1 = dayStart + d * WorldTime.DayLength + 20 * Hour;
                    double noon = math.max(at, dayStart + d * WorldTime.DayLength + 12 * Hour);
                    bool wet = w.Raining || w.Kind == WeatherKind.Snow;
                    if (wet && start < light1 && end > light0)
                    {
                        if (Rank(w.Kind) > Rank(days[d]) || !IsWet(days[d])) days[d] = w.Kind;
                    }
                    else if (!wet && start <= noon && end > noon && !IsWet(days[d]))
                        days[d] = w.Kind;
                }
                if (end > dayStart + days.Length * WorldTime.DayLength) break;
                start = end;
                Advance(ref w, end);
            }
        }

        static bool IsWet(WeatherKind k) => k == WeatherKind.Rain || k == WeatherKind.Storm || k == WeatherKind.Snow;
        static int Rank(WeatherKind k) => k == WeatherKind.Storm ? 3 : k == WeatherKind.Snow ? 2 : k == WeatherKind.Rain ? 1 : 0;

        public static string Glyph(WeatherKind k) => k switch
        {
            WeatherKind.Rain => "☂",
            WeatherKind.Storm => "⚡",
            WeatherKind.Snow => "❄",
            WeatherKind.Fog => "≈",
            WeatherKind.Wind => "~",
            WeatherKind.Drought => "☼",
            _ => "☀",
        };

        public static string Name(WeatherKind k) => k switch
        {
            WeatherKind.Rain => "chuva",
            WeatherKind.Storm => "tempestade",
            WeatherKind.Snow => "neve",
            WeatherKind.Fog => "neblina",
            WeatherKind.Wind => "vento forte",
            WeatherKind.Drought => "seca",
            _ => "tempo bom",
        };

        public static WeatherKind KindNow(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(Weather));
            return q.IsEmpty ? WeatherKind.Clear : q.GetSingleton<Weather>().Kind;
        }

        public static bool IsHeavy(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(Weather));
            return !q.IsEmpty && q.GetSingleton<Weather>().Raining && q.GetSingleton<Weather>().Heavy;
        }

        /// <summary>How fast crops grow now: half as fast again in the rain and for six hours after,
        /// a little slower after three dry days.</summary>
        public static float GrowthFactor(in Weather w, double now)
        {
            if (w.Kind == WeatherKind.Drought) return DroughtGrowth;
            if (w.Raining || (w.LastRainEnd > 0 && now - w.LastRainEnd < 6 * Hour)) return 1.5f;
            if (w.LastRainEnd > 0 && now - w.LastRainEnd > 3 * WorldTime.DayLength) return 0.7f;
            return 1f;
        }

        public static Weather Of(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(Weather));
            return q.IsEmpty ? default : q.GetSingleton<Weather>();
        }

        /// <summary>Whether it is raining (false before the weather is set up).</summary>
        public static bool IsRaining(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(Weather));
            return !q.IsEmpty && q.GetSingleton<Weather>().Raining;
        }

        /// <summary>The developer controls, tests and captures: this weather now, for a while.</summary>
        public static void Set(EntityManager em, WeatherKind kind, float hours)
        {
            using var q = em.CreateEntityQuery(typeof(WorldTime));
            Entity colony = q.GetSingletonEntity();
            double now = em.GetComponentData<WorldTime>(colony).Seconds;
            var w = em.HasComponent<Weather>(colony) ? em.GetComponentData<Weather>(colony) : new Weather { Seed = 7u };
            bool raining = kind == WeatherKind.Rain || kind == WeatherKind.Storm;
            if (w.Raining && !raining) w.LastRainEnd = now;
            w.Kind = kind;
            w.Raining = raining;
            w.Heavy = kind == WeatherKind.Storm;
            w.Until = now + hours * Hour;
            if (em.HasComponent<Weather>(colony)) em.SetComponentData(colony, w);
            else em.AddComponentData(colony, w);
        }

        /// <summary>Tests and captures: rain now, or stop, for a while.</summary>
        public static void Set(EntityManager em, bool raining, float hours) => Set(em, raining, hours, false);

        public static void Set(EntityManager em, bool raining, float hours, bool heavy)
        {
            using var q = em.CreateEntityQuery(typeof(WorldTime));
            Entity colony = q.GetSingletonEntity();
            double now = em.GetComponentData<WorldTime>(colony).Seconds;
            var w = em.HasComponent<Weather>(colony) ? em.GetComponentData<Weather>(colony) : new Weather { Seed = 7u };
            if (w.Raining && !raining) w.LastRainEnd = now;
            w.Raining = raining;
            w.Heavy = raining && heavy;
            w.Kind = !raining ? WeatherKind.Clear : heavy ? WeatherKind.Storm : WeatherKind.Rain;
            w.Until = now + hours * Hour;
            if (em.HasComponent<Weather>(colony)) em.SetComponentData(colony, w);
            else em.AddComponentData(colony, w);
        }
    }
}
