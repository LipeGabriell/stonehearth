using Hearth.Voxels;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Salvo pelo número. Blizzard (H4-3): a nevasca; fora do frio de base é neve comum.</summary>
    public enum WeatherKind : byte { Clear, Rain, Storm, Snow, Fog, Wind, Drought, Blizzard }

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
        /// <summary>The world's dryness (Secura), 0..100: dry days raise it, wet days bring it down.</summary>
        public float Dryness;
        /// <summary>A drought: from WeatherRules.DroughtFrom until the dryness falls below DroughtUntil.</summary>
        public bool Drought;
        /// <summary>The wettest weather seen today (0 dry, 1 snow, 2 rain, 3 storm), for the day's dryness.</summary>
        public byte WetToday;
        /// <summary>The day (WorldTime.Day) WetToday is about; 0 before the first look.</summary>
        public int DayCounted;
        /// <summary>H4-3: the spell (its end, Until) whose following blizzard was announced.</summary>
        public double BlizzardTold;
    }

    /// <summary>Dryness and drought: a number of the world, moved by each day's weather, never a
    /// date on the calendar. In a drought the springs run weaker and crops without water grow slower.</summary>
    public static class WeatherRules
    {
        public const float StartDryness = 20f, MaxDryness = 100f;
        /// <summary>A day without rain or snow (in summer more); a day with rain, a storm, snow.</summary>
        public const float DryDay = 8f, DrySummerDay = 12f, RainDay = 35f, StormDay = 45f, SnowDay = 10f;
        /// <summary>A drought starts at this dryness and ends when it falls below DroughtUntil.</summary>
        public const float DroughtFrom = 60f, DroughtUntil = 40f;
        /// <summary>Springs lose this share of their flow between DroughtUntil and MaxDryness, down to SpringLowest.</summary>
        public const float SpringLoss = 0.7f, SpringLowest = 0.3f;
        /// <summary>Seconds to draw a bucket from a well; in a drought, the longer time.</summary>
        public const float WellSeconds = 6f, WellDroughtSeconds = 12f;

        public const byte Dry = 0, Snowy = 1, Rainy = 2, Stormy = 3;

        /// <summary>How much of its flow a spring gives at this dryness: all of it up to 40, 30% at 100.</summary>
        public static float SpringFactor(float dryness) =>
            math.clamp(1f - SpringLoss * (dryness - DroughtUntil) / (MaxDryness - DroughtUntil), SpringLowest, 1f);

        public static byte WetnessOf(WeatherKind kind) =>
            kind == WeatherKind.Storm ? Stormy : kind == WeatherKind.Rain ? Rainy : kind == WeatherKind.Snow || kind == WeatherKind.Blizzard ? Snowy : Dry;

        /// <summary>A day ends: its wettest weather moves the dryness, and a drought starts or ends.</summary>
        public static void CloseDay(ref Weather w, Season season)
        {
            float change = w.WetToday switch
            {
                Stormy => -StormDay,
                Rainy => -RainDay,
                Snowy => -SnowDay,
                _ => season == Season.Summer ? DrySummerDay : DryDay,
            };
            w.Dryness = math.clamp(w.Dryness + change, 0f, MaxDryness);
            if (!w.Drought && w.Dryness >= DroughtFrom) w.Drought = true;
            else if (w.Drought && w.Dryness < DroughtUntil) w.Drought = false;
            w.WetToday = Dry;
        }

        /// <summary>Every spring of the world (rivers' heads and dams') runs at the dryness' share.</summary>
        public static void ApplyToSprings(EntityManager em, float dryness)
        {
            using var q = em.CreateEntityQuery(typeof(WaterSettings));
            if (q.IsEmpty) return;
            WaterSettings s = q.GetSingleton<WaterSettings>();
            float slowdown = 1f - SpringFactor(dryness);
            if (math.abs(s.SpringSlowdown - slowdown) < 1e-5f) return;
            s.SpringSlowdown = slowdown;
            q.SetSingleton(s);
        }

        /// <summary>Tests and the developer controls: this dryness now (and the drought it means).</summary>
        public static void SetDryness(EntityManager em, float dryness)
        {
            using var q = em.CreateEntityQuery(typeof(WorldTime));
            Entity colony = q.GetSingletonEntity();
            var w = em.HasComponent<Weather>(colony) ? em.GetComponentData<Weather>(colony) : new Weather { Seed = 7u };
            w.Dryness = math.clamp(dryness, 0f, MaxDryness);
            w.Drought = w.Dryness >= DroughtFrom || (w.Drought && w.Dryness >= DroughtUntil);
            if (em.HasComponent<Weather>(colony)) em.SetComponentData(colony, w);
            else em.AddComponentData(colony, w);
            ApplyToSprings(em, w.Dryness);
        }

        public static bool InDrought(EntityManager em) => WeatherSystem.Of(em).Drought;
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
                EntityManager.AddComponentData(colony, new Weather { Raining = false, Until = now + 10 * Hour, Seed = 0x9E3779B9u, Dryness = WeatherRules.StartDryness });
                return;
            }
            Weather w = EntityManager.GetComponentData<Weather>(colony);
            bool drought = w.Drought;
            Count(ref w, SystemAPI.GetSingleton<WorldTime>().Day);
            if (now >= w.Until) Advance(ref w, now);
            EntityManager.SetComponentData(colony, w);
            WeatherRules.ApplyToSprings(EntityManager, w.Dryness);
            AnnounceBlizzard(ref w, now);
            EntityManager.SetComponentData(colony, w);
            if (w.Drought && !drought)
                Alerts.Warn(EntityManager, $"Começou a seca: os rios correm a {UnityEngine.Mathf.RoundToInt(WeatherRules.SpringFactor(w.Dryness) * 100f)}% e a lavoura sem água cresce a {UnityEngine.Mathf.RoundToInt(DroughtGrowth * 100f)}%.");
            else if (!w.Drought && drought)
                ColonyLog.Post(EntityManager, "A seca acabou.", MessageKind.Goal);
        }

        /// <summary>H4-3: a nevasca é anunciada com um dia: quando a próxima frente é nevasca e começa
        /// em até 24 horas, uma vez.</summary>
        void AnnounceBlizzard(ref Weather w, double now)
        {
            if (w.Kind == WeatherKind.Blizzard || w.Until - now > WorldTime.DayLength || w.BlizzardTold == w.Until) return;
            w.BlizzardTold = w.Until; // olhada uma vez por frente
            Weather next = w;
            Advance(ref next, w.Until);
            if (next.Kind != WeatherKind.Blizzard) return;
            int hours = (int)math.ceil((w.Until - now) / Hour);
            Alerts.Warn(EntityManager, $"Nevasca em {hours} h. Nas montanhas e no frio todos andam mais devagar, e os viajantes e as carroças param.");
        }

        /// <summary>The day's weather is noted as it comes; when a new day starts, the last one moves
        /// the dryness (once, however long the clock jumped).</summary>
        public static void Count(ref Weather w, int day)
        {
            if (w.DayCounted == 0) w.DayCounted = day;
            if (day != w.DayCounted)
            {
                Season season = new WorldTime { Seconds = (w.DayCounted - 1) * (double)WorldTime.DayLength }.Season;
                WeatherRules.CloseDay(ref w, season);
                w.DayCounted = day;
            }
            byte wet = WeatherRules.WetnessOf(w.Kind);
            if (wet > w.WetToday) w.WetToday = wet;
        }

        /// <summary>The next spell, from the weather's own seed (so it can be told in advance): a
        /// wet spell after a dry one. A drought is no spell: it comes of the dry days (WeatherRules).</summary>
        public static void Advance(ref Weather w, double now)
        {
            var random = new Random(w.Seed == 0 ? 1u : w.Seed);
            bool wasWet = w.Raining || w.Kind == WeatherKind.Snow || w.Kind == WeatherKind.Blizzard;
            if (w.Raining) w.LastRainEnd = now;
            Season season = new WorldTime { Seconds = now }.Season;
            double seasonLength = WorldTime.DaysPerSeason * (double)WorldTime.DayLength;
            double startOfSeason = math.floor(now / seasonLength) * seasonLength;
            float roll = random.NextFloat();
            // H4-3: a nevasca, por um sorteio próprio da semente (a sequência do resto não muda): no
            // inverno, e nos últimos dias do outono e nos primeiros da primavera (lá, no bioma Frio;
            // no resto do mundo é neve comum).
            uint blizzardRoll = math.hash(new uint2(w.Seed == 0 ? 1u : w.Seed, 0xB1122A7Du));
            bool blizzard = !wasWet && (blizzardRoll & 0xFFFF) < FrostRules.BlizzardChance * 65536f && BlizzardSeason(now);
            if (!wasWet)
                w.Kind = blizzard ? WeatherKind.Blizzard : season == Season.Winter ? WeatherKind.Snow : roll < 0.3f ? WeatherKind.Storm : WeatherKind.Rain;
            else
                w.Kind = roll < 0.15f ? WeatherKind.Fog : roll < 0.3f ? WeatherKind.Wind : WeatherKind.Clear;
            w.Raining = w.Kind == WeatherKind.Rain || w.Kind == WeatherKind.Storm;
            w.Heavy = w.Kind == WeatherKind.Storm;
            float2 dry = Seasons.DryHours(season);
            bool wet = w.Raining || w.Kind == WeatherKind.Snow || w.Kind == WeatherKind.Blizzard;
            w.Until = now + (wet ? random.NextFloat(1f, 4f) : random.NextFloat(dry.x, dry.y)) * Hour;
            // Snow stops when winter does.
            if (w.Kind == WeatherKind.Snow) w.Until = math.min(w.Until, startOfSeason + seasonLength);
            // A nevasca dura de meio dia a um dia e meio.
            if (w.Kind == WeatherKind.Blizzard)
                w.Until = now + math.lerp(FrostRules.BlizzardMinHours, FrostRules.BlizzardMaxHours, (blizzardRoll >> 16) / 65535f) * Hour;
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
                    bool wet = IsWet(w.Kind);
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

        /// <summary>The dryness expected at the end of each of the next days (today first), by the
        /// same spells the days will bring, and the first of them a drought starts on (-1: none, or
        /// already in one).</summary>
        public static int ForecastDryness(in Weather now, double at, float[] dryness)
        {
            Weather w = now;
            int today = new WorldTime { Seconds = at }.Day;
            double dayStart = (today - 1) * (double)WorldTime.DayLength;
            var wet = new byte[dryness.Length];
            wet[0] = w.DayCounted == today ? w.WetToday : (byte)0;
            double start = at;
            for (int guard = 0; guard < 64; guard++)
            {
                double end = w.Until;
                byte kind = WeatherRules.WetnessOf(w.Kind);
                for (int d = 0; d < dryness.Length; d++)
                {
                    double d0 = dayStart + d * WorldTime.DayLength, d1 = d0 + WorldTime.DayLength;
                    if (start < d1 && end > d0 && kind > wet[d]) wet[d] = kind;
                }
                if (end > dayStart + dryness.Length * WorldTime.DayLength) break;
                start = end;
                Advance(ref w, end);
            }
            Weather projected = now;
            int startsOn = -1;
            for (int d = 0; d < dryness.Length; d++)
            {
                projected.WetToday = wet[d];
                bool before = projected.Drought;
                WeatherRules.CloseDay(ref projected, new WorldTime { Seconds = dayStart + d * WorldTime.DayLength }.Season);
                dryness[d] = projected.Dryness;
                if (projected.Drought && !before && startsOn < 0) startsOn = d;
            }
            return startsOn;
        }

        /// <summary>H4-3: quando a nevasca pode vir: o inverno inteiro, os últimos dias do outono e os primeiros da primavera.</summary>
        public static bool BlizzardSeason(double at)
        {
            var t = new WorldTime { Seconds = at };
            return t.Season == Season.Winter
                || (t.Season == Season.Autumn && t.DayOfSeason > WorldTime.DaysPerSeason - FrostRules.ShoulderDays)
                || (t.Season == Season.Spring && t.DayOfSeason <= FrostRules.ShoulderDays);
        }

        static bool IsWet(WeatherKind k) => k == WeatherKind.Rain || k == WeatherKind.Storm || k == WeatherKind.Snow || k == WeatherKind.Blizzard;
        static int Rank(WeatherKind k) => k == WeatherKind.Blizzard ? 4 : k == WeatherKind.Storm ? 3 : k == WeatherKind.Snow ? 2 : k == WeatherKind.Rain ? 1 : 0;

        public static string Glyph(WeatherKind k) => k switch
        {
            WeatherKind.Rain => "☂",
            WeatherKind.Storm => "⚡",
            WeatherKind.Snow => "❄",
            WeatherKind.Blizzard => "❄❄",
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
            WeatherKind.Blizzard => "nevasca",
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
            if (w.Drought) return DroughtGrowth;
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
            if (kind == WeatherKind.Drought)
            {
                // A drought is a dryness, not a spell: the driest there is, under a clear sky.
                w.Dryness = WeatherRules.MaxDryness;
                w.Drought = true;
                kind = WeatherKind.Clear;
                WeatherRules.ApplyToSprings(em, w.Dryness);
            }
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
