using System;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Os números da notoriedade e das seis fases (EXTRA-11, seção 6).</summary>
    public static class NotorietyRules
    {
        public const float PerPerson = 0.5f, MostPeople = 30f;
        public const float ValuePerPoint = 300f, MostWealth = 20f;
        public const float PerOutpost = 3f, PerCity = 6f, MostLand = 15f;
        public const float PerFighter = 1f, PerMilitia = 0.5f, PerEngine = 1.5f, MostForce = 15f;
        public const float PerBand = 1f, PerCamp = 3f, MostWins = 20f;
        public const int Phases = 6;
        /// <summary>Dias entre uma fase e a seguinte, no mínimo.</summary>
        public const float DaysBetween = 5f;
        /// <summary>A fase desce com a notoriedade tantos pontos abaixo do começo dela, por tantos dias.</summary>
        public const float DropBelow = 5f;
        public const int DropDays = 3;

        static readonly float[] From = { 0f, 10f, 25f, 42f, 60f, 78f };
        static readonly string[] Names = { "Acampamento inicial", "Povoado", "Vila estabelecida", "Vila fortificada", "Cidade próspera", "Capital regional" };

        /// <summary>A notoriedade em que uma fase (1 a 6) começa.</summary>
        public static float StartOf(int phase) => From[math.clamp(phase, 1, Phases) - 1];
        public static string Name(int phase) => Names[math.clamp(phase, 1, Phases) - 1];

        /// <summary>A fase que uma notoriedade pede.</summary>
        public static int PhaseFor(float value)
        {
            int phase = 1;
            for (int i = 1; i < Phases; i++) if (value >= From[i]) phase = i + 1;
            return phase;
        }
    }

    /// <summary>De onde vem a notoriedade: as cinco parcelas, cada uma já no seu máximo.</summary>
    public struct NotorietyParts
    {
        public float People, Wealth, Land, Force, Wins;
        public float Sum => People + Wealth + Land + Force + Wins;

        public static NotorietyParts Of(int people, float value, int posts, int cities, int fighters, int militia, int engines, float wins) => new NotorietyParts
        {
            People = math.min(NotorietyRules.MostPeople, people * NotorietyRules.PerPerson),
            Wealth = math.min(NotorietyRules.MostWealth, value / NotorietyRules.ValuePerPoint),
            Land = math.min(NotorietyRules.MostLand, posts * NotorietyRules.PerOutpost + cities * NotorietyRules.PerCity),
            Force = math.min(NotorietyRules.MostForce, fighters * NotorietyRules.PerFighter + militia * NotorietyRules.PerMilitia + engines * NotorietyRules.PerEngine),
            Wins = math.min(NotorietyRules.MostWins, wins),
        };
    }

    /// <summary>Quanto a vila chama atenção (na colônia), refeito uma vez por dia, e a fase em que ela está.</summary>
    public struct Notoriety : IComponentData
    {
        public NotorietyParts Parts;
        /// <summary>1 a 6.</summary>
        public int Phase;
        public double PhaseAt;
        /// <summary>Dias seguidos abaixo do que segura a fase, e o último dia contado.</summary>
        public int BelowDays, Day;
        /// <summary>A soma das vitórias (não vence com o tempo).</summary>
        public float WinPoints;
        /// <summary>A fase vale também num mundo de teste, que sem isto fica com as regras de antes.</summary>
        public bool Forced;
    }

    public static class Fame
    {
        public static Notoriety Of(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            return em.HasComponent<Notoriety>(colony) ? em.GetComponentData<Notoriety>(colony) : new Notoriety { Phase = 1 };
        }

        public static void Set(EntityManager em, in Notoriety n)
        {
            Entity colony = Colony.Ensure(em);
            if (em.HasComponent<Notoriety>(colony)) em.SetComponentData(colony, n);
            else em.AddComponentData(colony, n);
        }

        /// <summary>As fases mandam no que vem? No mundo de verdade, sempre; no de teste, só quando pedido.</summary>
        public static bool On(EntityManager em) => Of(em).Forced || CampRules.Far(em);

        /// <summary>A fase de agora (1 onde as fases não mandam).</summary>
        public static int Phase(EntityManager em) => On(em) ? math.max(1, Of(em).Phase) : 1;

        /// <summary>Uma vitória da vila: soma na parcela, já na conta do dia seguinte.</summary>
        public static void Win(EntityManager em, float points)
        {
            Notoriety n = Of(em);
            n.WinPoints += points;
            Set(em, n);
        }

        /// <summary>As parcelas da vila agora.</summary>
        public static NotorietyParts Count(EntityManager em)
        {
            int people = 0, fighters = 0;
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<Villager>(), ComponentType.Exclude<NeighbourFolk>()))
            using (var all = q.ToComponentDataArray<Villager>(Allocator.Temp))
                foreach (Villager v in all)
                {
                    if (v.IsTrader) continue;
                    people++;
                    if (Professions.Fights(v.Profession)) fighters++;
                }
            Entity village = Settlements.Village(em);
            float value = TownScore.Worth(Settlements.Stock(em, village));
            if (em.HasComponent<Treasury>(village)) value += em.GetComponentData<Treasury>(village).Coins;
            int militia = Armed(em, village), posts = 0, cities = 0;
            foreach (Entity post in Outposts.All(em))
            {
                Outpost p = em.GetComponentData<Outpost>(post);
                if (p.Phase != OutpostPhase.Founded || p.Place == Entity.Null || !em.Exists(p.Place)) continue;
                if (Cities.IsCity(em, post)) cities++;
                else posts++;
                value += TownScore.Worth(Settlements.Stock(em, p.Place));
                militia += Armed(em, p.Place);
            }
            int engines = 0;
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<EngineCrew>(), ComponentType.ReadOnly<MechanicalPart>()))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                    if (SiegeEngines.Is(em.GetComponentData<MechanicalPart>(e).Kind) && MechanicsSystem.IsBuilt(em, e)) engines++;
            return NotorietyParts.Of(people, value, posts, cities, fighters, militia, engines, Of(em).WinPoints);
        }

        /// <summary>Milicianos que têm arma: na mão, ou no suporte à espera deles.</summary>
        static int Armed(EntityManager em, Entity place)
        {
            Militia.Tally t = Militia.Count(em, place);
            return math.min(t.Marked, t.Armed + t.Spears + t.Slings);
        }

        /// <summary>A conta do dia: as parcelas, e a fase, que sobe uma por vez, com cinco dias entre uma e
        /// outra, e desce depois de três dias bem abaixo.</summary>
        public static void Daily(EntityManager em, int day, double now)
        {
            Notoriety n = Of(em);
            if (n.Day == day && n.Phase > 0) return;
            bool first = n.Phase == 0 || n.Day == 0;
            n.Day = day;
            if (first) { n.Phase = math.max(1, n.Phase); n.PhaseAt = now; }
            n.Parts = Count(em);
            int was = n.Phase;
            Step(ref n, n.Parts.Sum, now);
            Set(em, n);
            if (On(em) && n.Phase > was) ColonyLog.Post(em, $"A vila ficou conhecida como {NotorietyRules.Name(n.Phase)}.", MessageKind.Goal);
        }

        /// <summary>A fase depois de mais um dia com esta notoriedade.</summary>
        public static void Step(ref Notoriety n, float value, double now)
        {
            if (value >= NotorietyRules.StartOf(n.Phase) - NotorietyRules.DropBelow) n.BelowDays = 0;
            else if (++n.BelowDays >= NotorietyRules.DropDays && n.Phase > 1)
            {
                n.Phase--;
                n.PhaseAt = now;
                n.BelowDays = 0;
                return;
            }
            if (NotorietyRules.PhaseFor(value) <= n.Phase || now - n.PhaseAt < NotorietyRules.DaysBetween * WorldTime.DayLength) return;
            n.Phase++;
            n.PhaseAt = now;
        }
    }

    /// <summary>Notoriedade e agenda de ameaças no save.</summary>
    [Serializable]
    public sealed class ThreatSave
    {
        public bool has, forced, bigOut;
        public float people, wealth, land, force, wins, winPoints;
        public int phase, belowDays, day;
        public double phaseAt, freeAt;

        public static ThreatSave Capture(EntityManager em)
        {
            Notoriety n = Fame.Of(em);
            ThreatAgenda a = Threats.Of(em);
            return new ThreatSave
            {
                has = true, forced = n.Forced, people = n.Parts.People, wealth = n.Parts.Wealth, land = n.Parts.Land, force = n.Parts.Force, wins = n.Parts.Wins,
                winPoints = n.WinPoints, phase = n.Phase, belowDays = n.BelowDays, day = n.Day, phaseAt = n.PhaseAt, bigOut = a.BigOut, freeAt = a.FreeAt,
            };
        }

        public static void Restore(EntityManager em, ThreatSave s)
        {
            if (s == null || !s.has) return;
            Fame.Set(em, new Notoriety
            {
                Parts = new NotorietyParts { People = s.people, Wealth = s.wealth, Land = s.land, Force = s.force, Wins = s.wins },
                Phase = s.phase, PhaseAt = s.phaseAt, BelowDays = s.belowDays, Day = s.day, WinPoints = s.winPoints, Forced = s.forced,
            });
            Threats.Set(em, new ThreatAgenda { BigOut = s.bigOut, FreeAt = s.freeAt });
        }
    }
}
