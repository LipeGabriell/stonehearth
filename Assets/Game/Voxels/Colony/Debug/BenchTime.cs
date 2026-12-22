using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Bancada, família Tempo: pausa, velocidade, pular horas/dias, hora, estação, dia, clima.
    /// Mexe só no relógio (WorldTime) e no clima (WeatherSystem.Set), como o painel F9.</summary>
    static class BenchTime
    {
        const string F = "tempo";

        static readonly Dictionary<string, Season> Seasons = new Dictionary<string, Season>
        {
            { "primavera", Season.Spring }, { "verao", Season.Summer }, { "outono", Season.Autumn }, { "inverno", Season.Winter },
        };

        static readonly Dictionary<string, WeatherKind> Weathers = new Dictionary<string, WeatherKind>
        {
            { "limpo", WeatherKind.Clear }, { "sol", WeatherKind.Clear }, { "chuva", WeatherKind.Rain }, { "tempestade", WeatherKind.Storm },
            { "neve", WeatherKind.Snow }, { "neblina", WeatherKind.Fog }, { "vento", WeatherKind.Wind }, { "seca", WeatherKind.Drought },
            { "nevasca", WeatherKind.Blizzard },
        };

        public static void Register()
        {
            DebugBench.Register(F, "pausar", "", "Pausa o jogo (velocidade 0).", c => Speed(c.Em, 0f));
            DebugBench.Register(F, "velocidade", "x=1", "Velocidade do jogo (0 pausa; 0.5, 1, 2, 3; até 16).", c => Speed(c.Em, c.Float("x", float.Parse(c.Positional(0, "1"), System.Globalization.CultureInfo.InvariantCulture))));
            DebugBench.Register(F, "pular", "[horas=N] [dias=N]", "Adianta o relógio. Regras diárias contam uma vez por pulo (pule dia a dia para cada uma contar).", Skip);
            DebugBench.Register(F, "hora", "h=12", "Põe o relógio nesta hora do dia de hoje (noite = 22, dia = 9).", c => SetHour(c, c.Float("h", ParseHour(c.Positional(0, "12")))));
            DebugBench.Register(F, "noite", "", "Pula para as 22h de hoje.", c => SetHour(c, 22f));
            DebugBench.Register(F, "manha", "", "Pula para as 8h do dia seguinte.", c => { Skip(c.Em, (24.0 - c.Time.Hour + 8.0) * Hour); return "8h do dia seguinte."; });
            DebugBench.Register(F, "estacao", "nome=inverno", "Primavera, verao, outono ou inverno: o primeiro dia dela neste ano, mesma hora.", SetSeason);
            DebugBench.Register(F, "dia", "n=1", "Vai para o dia N (mesma hora).", SetDay);
            DebugBench.Register(F, "clima", "tipo=chuva [horas=24]", "Clima agora: limpo, chuva, tempestade, neve, neblina, vento, seca, nevasca.", SetWeather);
        }

        static double Hour => WorldTime.DayLength / 24.0;

        static float ParseHour(string s) => float.Parse(s.TrimEnd('h'), System.Globalization.CultureInfo.InvariantCulture);

        /// <summary>As duas velocidades em passo, como o GameUI.SetSpeed (relógio da colônia, do Unity e da água).</summary>
        public static string Speed(EntityManager em, float scale)
        {
            scale = math.clamp(scale, 0f, 16f);
            Entity colony = Colony.Ensure(em);
            ColonyClock clock = em.GetComponentData<ColonyClock>(colony);
            clock.TimeScale = scale;
            em.SetComponentData(colony, clock);
            UnityEngine.Time.timeScale = scale;
            using var water = em.CreateEntityQuery(typeof(WaterSettings));
            if (!water.IsEmpty)
            {
                WaterSettings w = water.GetSingleton<WaterSettings>();
                w.StepsPerSecond = 8f * scale;
                water.SetSingleton(w);
            }
            return scale == 0f ? "Pausado." : $"Velocidade {scale}×.";
        }

        static string Skip(BenchCall c)
        {
            double hours = c.Float("horas", 0f) + 24.0 * c.Float("dias", 0f);
            if (hours <= 0) hours = c.Float("h", 1f);
            Skip(c.Em, hours * Hour);
            WorldTime t = c.Time;
            return $"Agora: dia {t.Day}, {t.Hour:0.0}h.";
        }

        static void Skip(EntityManager em, double seconds)
        {
            Entity colony = Colony.Ensure(em);
            WorldTime t = em.GetComponentData<WorldTime>(colony);
            t.Seconds += math.max(0.0, seconds);
            em.SetComponentData(colony, t);
            DebugBench.AfterSkyHook?.Invoke();
        }

        static void Set(EntityManager em, double seconds)
        {
            Entity colony = Colony.Ensure(em);
            em.SetComponentData(colony, new WorldTime { Seconds = math.max(0.0, seconds) });
            DebugBench.AfterSkyHook?.Invoke();
        }

        static string SetHour(BenchCall c, float hour)
        {
            WorldTime t = c.Time;
            Set(c.Em, (t.Day - 1) * (double)WorldTime.DayLength + WorldTime.DayLength * math.clamp(hour, 0f, 23.99f) / 24.0);
            return $"Dia {t.Day}, {hour:0.#}h.";
        }

        static string SetSeason(BenchCall c)
        {
            Season s = c.Pick("nome", c.Word("nome", "inverno"), Seasons);
            WorldTime t = c.Time;
            int year = (t.Day - 1) / (WorldTime.DaysPerSeason * 4);
            int day = year * WorldTime.DaysPerSeason * 4 + (int)s * WorldTime.DaysPerSeason; // dias antes deste (0 = dia 1)
            double hour = t.Seconds - (t.Day - 1) * (double)WorldTime.DayLength;
            Set(c.Em, day * (double)WorldTime.DayLength + hour);
            return $"{s}: dia {day + 1}.";
        }

        static string SetDay(BenchCall c)
        {
            int n = math.max(1, c.Int("n", int.Parse(c.Positional(0, "1"))));
            WorldTime t = c.Time;
            double hour = t.Seconds - (t.Day - 1) * (double)WorldTime.DayLength;
            Set(c.Em, (n - 1) * (double)WorldTime.DayLength + hour);
            return $"Dia {n}.";
        }

        static string SetWeather(BenchCall c)
        {
            WeatherKind kind = c.Pick("tipo", c.Word("tipo", "chuva"), Weathers);
            WeatherSystem.Set(c.Em, kind, c.Float("horas", 24f));
            DebugBench.AfterSkyHook?.Invoke();
            return $"Clima: {WeatherSystem.Name(kind)} (agora {WeatherSystem.Name(WeatherSystem.Of(c.Em).Kind)}).";
        }
    }
}
