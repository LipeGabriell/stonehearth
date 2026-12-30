using System.Collections.Generic;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Quem ataca, quantos e quantos ao mesmo tempo, por fase (EXTRA-11, 6.2, 6.3 e 7). Um índice por fase, da 1 à 6.</summary>
    public static class ThreatRules
    {
        static readonly float[] Rest = { 2f, 2f, 2f, 2.5f, 3f, 4f }, RestHard = { 1.5f, 1.5f, 1.5f, 1.75f, 2f, 3f };
        static readonly float[] Warn = { 6f, 6f, 6f, 8f, 10f, 14f };
        static readonly int[] Budget = { 0, 0, 9, 14, 22, 34 }, Heads = { 0, 0, 8, 12, 16, 24 };
        static readonly int[] Toll = { Defense.TollCoins, Defense.TollCoins, Defense.TollCoins, 120, 200, 0 };
        /// <summary>Da fase 3 em diante o bando tem orçamento; antes, vale Combat.Strength.</summary>
        public const int BudgetFrom = 3;
        /// <summary>O que o chefe custa do orçamento (cada guerreiro, 1).</summary>
        public const int ChiefCost = 4;
        public const float HardBudget = 1.4f;
        public const int HardHeads = 30;
        /// <summary>Ataques pequenos (a posto e à estrada) ao mesmo tempo, da fase 3 em diante.</summary>
        public const int MostSmall = 2;
        /// <summary>Um acampamento longe ataca a vila da fase 3 em diante, a até tantos blocos; da 5, de qualquer distância.</summary>
        public const int FarFrom = 3, FarAnywhereFrom = 5;
        public const float FarReach = 600f;
        /// <summary>O estandarte: no máximo num bando a cada dois e no mínimo num a cada quatro.</summary>
        public const int BannerAtLeastEvery = 4;
        /// <summary>Entre esses dois, um bando em cada tantos.</summary>
        public const int BannerChance = 3;
        /// <summary>O clã que migra passando a até tantos blocos de um lugar do jogador, e a lava a até tantos da vila, seguram os ataques grandes.</summary>
        public const float ClanPassing = 150f, LavaNear = 100f;

        static int I(int phase) => math.clamp(phase, 1, NotorietyRules.Phases) - 1;
        public static float RestDays(int phase, Difficulty d) => (d == Difficulty.Challenging ? RestHard : Rest)[I(phase)];
        public static float WarnHours(int phase) => Warn[I(phase)];
        /// <summary>O pedágio em moedas (0: não aceitam).</summary>
        public static int TollCoins(int phase) => Toll[I(phase)];

        /// <summary>Quantos guerreiros vão, além do chefe, com esta gente no acampamento (já sem a guarda).</summary>
        public static int BandSize(int phase, int raids, Difficulty d, int free, bool chief)
        {
            if (phase < BudgetFrom) return math.min(Combat.Strength(raids, d), free);
            float more = d == Difficulty.Challenging ? HardBudget : 1f;
            int points = (int)math.floor(Budget[I(phase)] * more) - (chief ? ChiefCost : 0);
            int heads = math.min((int)math.floor(Heads[I(phase)] * more), HardHeads) - (chief ? 1 : 0);
            return math.max(0, math.min(math.min(points, heads), free));
        }

        /// <summary>O papel do guerreiro de número i: na fase 1 só saqueiam; na 2 entra o sequestrador; da 3 em
        /// diante, os quatro na ordem de sempre (e um escavador em cada quatro abre muralha).</summary>
        public static RaiderKind Role(int phase, int i)
        {
            if (phase <= 1) return RaiderKind.Raider;
            if (phase == 2) return i % 2 == 1 ? RaiderKind.Captor : RaiderKind.Raider;
            return RaidSystem.BandKind(i);
        }

        /// <summary>O chefe vem neste bando, pelo estandarte? Since: quantos bandos saíram desde o último dele.</summary>
        public static bool BannerBand(int since, uint roll) =>
            since >= BannerAtLeastEvery - 1 || (since >= 1 && roll % BannerChance == 0);
    }

    /// <summary>A agenda de ameaças (na colônia): a vaga do ataque grande e o descanso depois dele.</summary>
    public struct ThreatAgenda : IComponentData
    {
        /// <summary>Há um ataque grande em curso (do ajuntamento até o último voltar, morrer ou ir embora).</summary>
        public bool BigOut;
        /// <summary>Nenhum outro ataque grande antes disto.</summary>
        public double FreeAt;
    }

    /// <summary>
    /// Quem pode mandar ataque agora (EXTRA-11, 7). Grande: à vila, um por vez no mundo, de qualquer origem.
    /// Pequeno: a posto ou estrada, até dois da fase 3 em diante, um por clã. Quem não tem licença espera
    /// pronto, sem perder nada.
    /// </summary>
    public static class Threats
    {
        public static ThreatAgenda Of(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            return em.HasComponent<ThreatAgenda>(colony) ? em.GetComponentData<ThreatAgenda>(colony) : default;
        }

        public static void Set(EntityManager em, in ThreatAgenda a)
        {
            Entity colony = Colony.Ensure(em);
            if (em.HasComponent<ThreatAgenda>(colony)) em.SetComponentData(colony, a);
            else em.AddComponentData(colony, a);
        }

        /// <summary>O bando deste acampamento é um ataque pequeno (vai a um posto)?</summary>
        public static bool Small(EntityManager em, in OrcCamp camp) => PostRaids.Band(em, out PostBand band) && OrcCamps.Same(em, band.CampId, camp.CampId);

        /// <summary>Há um ataque grande em curso, de um acampamento ou de uma vila em guerra?</summary>
        public static bool BigNow(EntityManager em)
        {
            foreach (Entity e in OrcCamps.All(em))
            {
                OrcCamp c = em.GetComponentData<OrcCamp>(e);
                if (c.Band != BandPhase.None && !Small(em, c)) return true;
            }
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<NeighbourSoldier>(), ComponentType.ReadOnly<Raider>());
            using var all = q.ToComponentDataArray<NeighbourSoldier>(Allocator.Temp);
            foreach (NeighbourSoldier s in all) if (!s.AtHome) return true;
            return false;
        }

        /// <summary>Uma vez por segundo: o descanso começa quando o ataque grande acaba de todo.</summary>
        public static void Watch(EntityManager em, double now)
        {
            ThreatAgenda a = Of(em);
            bool big = BigNow(em);
            if (big == a.BigOut) return;
            if (!big) a.FreeAt = now + ThreatRules.RestDays(Fame.Phase(em), Defense.Rules(em).Difficulty) * WorldTime.DayLength;
            a.BigOut = big;
            Set(em, a);
        }

        /// <summary>Um ataque grande pode começar agora? (Sempre, onde as fases não mandam.)</summary>
        public static bool BigFree(EntityManager em, double now)
        {
            if (!Fame.On(em)) return true;
            return now >= Of(em).FreeAt && !BigNow(em) && !HeldBack(em) && !ClanPassing(em, now);
        }

        /// <summary>Um dragão atacando, ou a lava chegando à vila: nenhum bando grande parte hoje.</summary>
        public static bool HeldBack(EntityManager em)
        {
            if (Dragon.State(em).State == DragonState.Raiding || WanderingDragon.Of(em).Raiding) return true;
            float lava = Eruption.LavaDistance(em, (float2)Banners.HomeCell(em).xz);
            return lava >= 0f && lava <= ThreatRules.LavaNear;
        }

        static bool ClanPassing(EntityManager em, double now)
        {
            MigrationState m = Migration.Of(em);
            if (!m.Departed || m.Arrived || m.Dispersed) return false;
            float2 at = (float2)Migration.Where(em, now).xz;
            if (math.distance(at, (float2)Banners.HomeCell(em).xz) <= ThreatRules.ClanPassing) return true;
            foreach (Entity e in Outposts.All(em))
            {
                Outpost p = em.GetComponentData<Outpost>(e);
                if (p.Phase == OutpostPhase.Founded && math.distance(at, (float2)p.Site.xz) <= ThreatRules.ClanPassing) return true;
            }
            return false;
        }

        /// <summary>Um ataque pequeno deste acampamento pode começar? Antes da fase 3 vale a regra de sempre
        /// (OrcCamps.MayGather); dela em diante, até dois ao mesmo tempo, um por clã.</summary>
        public static bool SmallFree(EntityManager em, in OrcCamp camp)
        {
            // M-015: before phase 3 the road and the outpost share a single band.
            if (!Fame.On(em) || Fame.Phase(em) < ThreatRules.BudgetFrom)
            {
                if (PostRaids.Band(em, out _)) return false;
                using var road = em.CreateEntityQuery(ComponentType.ReadOnly<RoadBand>());
                return road.IsEmpty;
            }
            int out_ = 0;
            if (PostRaids.Band(em, out PostBand post))
            {
                out_++;
                if (OrcCamps.Of(em, post.CampId, out _, out OrcCamp from) && from.Clan == camp.Clan) return false;
            }
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Raider>(), ComponentType.ReadOnly<RoadBand>());
            using var all = q.ToComponentDataArray<Raider>(Allocator.Temp);
            var camps = new HashSet<int>();
            foreach (Raider r in all)
            {
                if (!camps.Add(OrcCamps.IdOf(em, r.CampId))) continue;
                out_++;
                if (OrcCamps.Of(em, r.CampId, out _, out OrcCamp from) && from.Clan == camp.Clan) return false;
            }
            return out_ < ThreatRules.MostSmall;
        }

        /// <summary>Um acampamento longe pode atacar a vila nesta fase, desta distância?</summary>
        public static bool FarMay(EntityManager em, in OrcCamp camp)
        {
            if (!camp.Far || !Fame.On(em)) return true;
            int phase = Fame.Phase(em);
            return phase >= ThreatRules.FarAnywhereFrom
                || (phase >= ThreatRules.FarFrom && math.distance((float2)camp.Location, (float2)Banners.HomeCell(em).xz) <= ThreatRules.FarReach);
        }
    }
}
