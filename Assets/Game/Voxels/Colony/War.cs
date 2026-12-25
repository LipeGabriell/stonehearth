using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// Inimigos: guerra sem volta (H3-2). Começa só por ataque do jogador a um rival (com
    /// confirmação) ou pelo ultimato de terra vencido; acaba só arrasando a vila.
    /// </summary>
    public static partial class War
    {
        /// <summary>Pode-se dar ordem de ataque contra a gente desta vila? Só sendo rivais (ou já inimigos), fora da Pacífica.</summary>
        public static bool MayAttack(EntityManager em, Entity town)
        {
            if (!em.Exists(town) || !em.HasComponent<Town>(town)) return false;
            if (Defense.Rules(em).Difficulty == Difficulty.Peaceful) return false;
            TownDiplomacy d = Diplomacy.Of(em, town);
            if (d.Destroyed) return false;
            return d.Enemy || em.GetComponentData<Town>(town).Relation < DiplomacyRules.RivalsBelow;
        }

        /// <summary>A frase da confirmação.</summary>
        public static string Confirm(EntityManager em, Entity town) => $"Isso declara guerra a {em.GetComponentData<Town>(town).Name}, e não tem volta.";

        /// <summary>
        /// A vila vira Inimiga: a relação trava em −1; sem mascate, enviado, pedido, queixa, tratado,
        /// aliança, hospedagem nem presente; a amizade dos moradores dela zera; as outras vilas
        /// conhecidas dão −0,10 se foi o jogador quem atacou. Quem veio de lá ganha o pensamento.
        /// </summary>
        public static void Declare(EntityManager em, Entity town, bool byUltimatum, double now)
        {
            TownDiplomacy d = Diplomacy.Of(em, town);
            if (d.Enemy || d.Destroyed) return;
            Town t = em.GetComponentData<Town>(town);
            d.Enemy = true;
            d.Alliance = false;
            d.TreatySince = 0;
            d.Complaint = ComplaintState.None;
            d.UltimatumUntil = 0;
            d.EnvoyPending = EnvoyKind.None;
            d.GiftCount = 0;
            Entity feud = d.FeudWith;
            d.FeudWith = Entity.Null;
            d.FeudUntil = 0;
            d.NextWarBand = now + NextBand(t, now);
            Diplomacy.Set(em, town, d);
            if (feud != Entity.Null && em.Exists(feud))
            {
                TownDiplomacy o = Diplomacy.Of(em, feud);
                o.FeudWith = Entity.Null;
                o.FeudUntil = 0;
                Diplomacy.Set(em, feud, o);
            }
            t.Relation = -1f;
            t.Treaty = false;
            t.RequestCount = 0;
            em.SetComponentData(town, t);
            if (em.HasBuffer<TownResident>(town))
            {
                DynamicBuffer<TownResident> list = em.GetBuffer<TownResident>(town);
                for (int i = 0; i < list.Length; i++)
                {
                    TownResident r = list[i];
                    r.Friendship = 0f;
                    list[i] = r;
                }
            }
            if (!byUltimatum)
            {
                using var q = em.CreateEntityQuery(typeof(Town));
                using var all = q.ToEntityArray(Allocator.Temp);
                foreach (Entity other in all)
                    if (other != town && em.GetComponentData<Town>(other).Known) Diplomacy.Change(em, other, -DiplomacyRules.AttackedFirst);
            }
            // Quem se mudou de lá fica, com o pensamento "A terra natal virou inimiga".
            using (var vq = em.CreateEntityQuery(typeof(MovedFrom)))
            using (var movers = vq.ToEntityArray(Allocator.Temp))
                foreach (Entity v in movers)
                    if (em.GetComponentData<MovedFrom>(v).Town == town && em.HasBuffer<Thought>(v)) Thoughts.Add(em, v, ThoughtKind.HomelandAtWar, now);
            ColonyLog.Attack(em, byUltimatum ? $"O prazo do ultimato venceu: {t.Name} é inimiga. A guerra não tem volta."
                : $"{t.Name} é inimiga. A guerra não tem volta.", Trade.TownGate(em, t));
        }

        /// <summary>O dia da guerra de uma vila (o bando de guerra: WarBands.cs).</summary>
        public static void Daily(EntityManager em, Entity town, double now, Difficulty difficulty) => DailyBand(em, town, now, difficulty);

        /// <summary>Cada quadro: o bando de guerra que sai, a vila inimiga atacada pelo jogador.</summary>
        public static void Update(EntityManager em, TravelSystem travel, RaidSystem raids, double now, List<int3> scratch) => UpdateBands(em, travel, raids, now, scratch);

        /// <summary>De 6 a 10 dias até o próximo bando de guerra.</summary>
        public static double NextBand(in Town t, double now)
        {
            var random = new Random(math.max(1u, math.hash(new int3(t.Location, (int)(now / 53.0) + 5))));
            return random.NextFloat(DiplomacyRules.WarBandEveryLeast, DiplomacyRules.WarBandEveryMost) * WorldTime.DayLength;
        }

        /// <summary>Soldados num bando: 2, mais 1 a cada 20 de população, até 6.</summary>
        public static int BandSize(int population) => math.min(DiplomacyRules.WarBandMost, DiplomacyRules.WarBandLeast + population / DiplomacyRules.WarBandPerPopulation);

        /// <summary>
        /// A ordem de ataque contra alguém de uma vila vizinha (guarda, patrulha, enviado): só sendo
        /// rivais; a primeira pede confirmação (confirmed). Confirmada, a vila vira inimiga na hora.
        /// Devolve falso (e o motivo) quando não dá.
        /// </summary>
        public static bool OrderAttack(EntityManager em, Entity target, bool confirmed, out string why)
        {
            why = null;
            int who = TownFolk.Resident(em, target, out Entity town);
            if (town == Entity.Null || !em.Exists(town)) { why = "não é de uma vila vizinha"; return false; }
            if (!MayAttack(em, town)) { why = "não são rivais"; return false; }
            double now = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;
            if (!Diplomacy.Enemy(em, town))
            {
                if (!confirmed) { why = Confirm(em, town); return false; }
                Declare(em, town, byUltimatum: false, now);
            }
            em.AddComponentData(target, new WarTarget { Town = town });
            return true;
        }
    }

    /// <summary>Alguém de uma vila inimiga que a gente do jogador vai atacar (o guarda, a patrulha, o enviado).</summary>
    public struct WarTarget : IComponentData
    {
        public Entity Town;
    }
}
