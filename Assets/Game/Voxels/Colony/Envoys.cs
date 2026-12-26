using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>O que o enviado vizinho traz (H3-2).</summary>
    public enum EnvoyKind : byte { None, Complaint, Ultimatum, HelpCall, Collect }

    /// <summary>O que o jogador propõe por emissário (H3-2).</summary>
    public enum Proposal : byte { None, Treaty, Alliance, PayRent, Share, BreakTreaty, Mediate, Contract }

    /// <summary>A resposta ao enviado.</summary>
    public enum EnvoyAnswer : byte { Ignore, PayRent, Share, Leave, Help }

    /// <summary>No grupo de viagem do enviado vizinho: de onde vem e o que traz.</summary>
    public struct EnvoyTrip : IComponentData
    {
        public Entity Town;
        public EnvoyKind Kind;
    }

    /// <summary>O enviado vizinho fora da estrada: anda ao estandarte, espera a resposta (6 horas) e vai embora.</summary>
    public struct Envoy : IComponentData
    {
        public Entity Town;
        public EnvoyKind Kind;
        /// <summary>Por onde ele sai (onde entrou na área da vila).</summary>
        public int3 Exit;
        /// <summary>Espera a resposta até então (0: ainda não chegou ao estandarte).</summary>
        public double Until;
        public bool Arrived, Leaving;
    }

    /// <summary>No grupo de viagem do emissário do jogador: a vila e a proposta que leva.</summary>
    public struct EmissaryTrip : IComponentData
    {
        public Entity Town;
        public Proposal Proposal;
    }

    /// <summary>
    /// Toda conversa é levada por alguém (H3-2): o enviado vizinho viaja da vila dele ao estandarte
    /// (BASE-2) e espera a resposta; o emissário do jogador viaja até a vila vizinha, e a proposta
    /// vale quando ele chega lá.
    /// </summary>
    public static class Envoys
    {
        public static bool Is(EntityManager em, Entity v) => em.HasComponent<Envoy>(v);

        public static string KindName(EnvoyKind k) => k switch
        {
            EnvoyKind.Complaint => "queixa de terra",
            EnvoyKind.Ultimatum => "ultimato",
            EnvoyKind.HelpCall => "pedido de socorro",
            EnvoyKind.Collect => "buscar a parte da divisão",
            _ => "recado",
        };

        public static string ProposalName(Proposal p) => p switch
        {
            Proposal.Treaty => "Tratado",
            Proposal.Alliance => "Aliança",
            Proposal.PayRent => "Pagar foro",
            Proposal.Share => "Dividir",
            Proposal.BreakTreaty => "Romper tratado",
            Proposal.Mediate => "Mediar a rixa",
            Proposal.Contract => "Contrato",
            _ => "—",
        };

        /// <summary>O enviado da vila: o morador de maior nível entre os que não são artesãos nem guardas.</summary>
        public static int EnvoyIndex(DynamicBuffer<TownResident> list)
        {
            int best = -1;
            for (int i = 0; i < list.Length; i++)
            {
                TownResident r = list[i];
                if (r.Gone || r.Role == ResidentRole.Artisan || r.Role == ResidentRole.Guard) continue;
                if (best < 0 || r.Level > list[best].Level) best = i;
            }
            return best;
        }

        /// <summary>A vila vai mandar um enviado (ele sai quando a rota estiver planejada). Falso se já há um.</summary>
        public static bool Request(EntityManager em, Entity town, EnvoyKind kind)
        {
            TownDiplomacy d = Diplomacy.Of(em, town);
            if (d.EnvoyPending != EnvoyKind.None || OnTheWay(em, town) != Entity.Null) return false;
            d.EnvoyPending = kind;
            Diplomacy.Set(em, town, d);
            return true;
        }

        /// <summary>O enviado da vila em viagem (o grupo) ou na vila (o aldeão), ou Null.</summary>
        public static Entity OnTheWay(EntityManager em, Entity town)
        {
            using (var q = em.CreateEntityQuery(typeof(EnvoyTrip)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity g in all) if (em.GetComponentData<EnvoyTrip>(g).Town == town && em.GetComponentData<EnvoyTrip>(g).Kind != EnvoyKind.Collect) return g;
            using (var q = em.CreateEntityQuery(typeof(Envoy)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity v in all) if (em.GetComponentData<Envoy>(v).Town == town && em.GetComponentData<Envoy>(v).Kind != EnvoyKind.Collect) return v;
            return Entity.Null;
        }

        /// <summary>
        /// Cada quadro: o enviado pedido sai quando a rota da vila dele ao estandarte fica pronta
        /// (planejada em segundo plano); sem rota a pé, entra a pé pela borda, como o mascate.
        /// </summary>
        public static void Dispatch(EntityManager em, Entity town, TravelSystem travel, List<int3> scratch)
        {
            TownDiplomacy d = Diplomacy.Of(em, town);
            if ((d.EnvoyPending == EnvoyKind.None && !d.CollectorPending) || travel == null) return;
            Town t = em.GetComponentData<Town>(town);
            Entity colony = Colony.Ensure(em);
            if (!em.HasComponent<ColonyBanner>(colony)) return;
            bool collect = d.EnvoyPending == EnvoyKind.None; // M-028: quem busca a parte é o mercador da vila
            // Sem mercador vivo, a coleta espera o aprendiz assumir (Residents.Daily).
            if (collect && !TownResident.AnyMerchant(em, town)) return;
            int3 banner = em.GetComponentData<ColonyBanner>(colony).Cell;
            int3 gate = Trade.TownGate(em, t);
            RouteAnswer answer = travel.RouteLater(town, gate, banner, scratch);
            if (answer == RouteAnswer.Waiting) return;
            Residents.Ensure(em, town);
            int who = EnvoyIndex(em.GetBuffer<TownResident>(town));
            if (who < 0) who = 0;
            if (collect) who = math.max(0, TownResident.Next(em.GetBuffer<TownResident>(town)));
            TownResident r = em.GetBuffer<TownResident>(town)[who];
            EnvoyKind kind = collect ? EnvoyKind.Collect : d.EnvoyPending;
            if (collect) d.CollectorPending = false;
            else d.EnvoyPending = EnvoyKind.None;
            string news = collect ? $"{r.Name}, de {t.Name}, vem com a carroça buscar a parte da divisão." : $"Um enviado de {t.Name} está a caminho: {KindName(kind)}.";
            Diplomacy.Set(em, town, d);
            if (answer == RouteAnswer.Found)
            {
                Entity v = NeighbourCaravans.Spawn(em, town, r.Name.ToString(), scratch[0], Profession.Worker, r.Look, false, who + 1);
                Entity g = travel.SendFromAfar(new List<Entity> { v }, scratch, TravelFaction.Neighbour, TravelErrand.Envoy, "o estandarte");
                if (g == Entity.Null) { em.DestroyEntity(v); return; }
                em.AddComponentData(g, new EnvoyTrip { Town = town, Kind = kind });
                ColonyLog.Post(em, news, MessageKind.Trade);
                return;
            }
            // Sem rota a pé da vila dele: entra a pé pela borda da área, como o mascate.
            if (!Trade.ArrivalRoute(em, banner, (float2)(t.Location - banner.xz), Entity.Null, out int3 start, out var walk)) return;
            Entity envoy = NeighbourCaravans.Spawn(em, town, r.Name.ToString(), start, Profession.Worker, r.Look, false, who + 1);
            em.AddComponentData(envoy, new Envoy { Town = town, Kind = kind, Exit = start });
            em.SetComponentData(envoy, new VillagerTask { Kind = TaskKind.Visit });
            ColonyLog.Post(em, news, MessageKind.Trade, start, envoy);
        }

        /// <summary>O grupo do enviado chegou à área da vila: ele sai da estrada ali e anda até o estandarte.</summary>
        public static void Arrived(EntityManager em, Entity g, int3 cell)
        {
            EnvoyTrip trip = em.GetComponentData<EnvoyTrip>(g);
            var members = new List<Entity>();
            foreach (TravelMember m in em.GetBuffer<TravelMember>(g)) members.Add(m.Member);
            em.DestroyEntity(g);
            foreach (Entity v in members)
            {
                if (!em.Exists(v)) continue;
                if (em.HasComponent<OnJourney>(v)) em.RemoveComponent<OnJourney>(v);
                if (em.HasComponent<Travelling>(v)) em.RemoveComponent<Travelling>(v);
                em.AddComponentData(v, new Envoy { Town = trip.Town, Kind = trip.Kind, Exit = cell });
                em.SetComponentData(v, new VillagerTask { Kind = TaskKind.Visit });
            }
        }

        /// <summary>O enviado esperando resposta no estandarte agora (o primeiro), ou Null.</summary>
        public static Entity Waiting(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(Envoy));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in all)
            {
                Envoy e = em.GetComponentData<Envoy>(v);
                if (e.Arrived && !e.Leaving) return v;
            }
            return Entity.Null;
        }

        /// <summary>Chegou ao estandarte: abre a janela da proposta (aviso com pausa); o prazo de 6 horas conta dali.</summary>
        internal static void AtTheBanner(EntityManager em, Entity v, double now)
        {
            Envoy e = em.GetComponentData<Envoy>(v);
            e.Arrived = true;
            e.Until = now + DiplomacyRules.EnvoyWaitHours * WorldTime.DayLength / 24.0;
            em.SetComponentData(v, e);
            if (em.Exists(e.Town) && em.HasComponent<Town>(e.Town))
            {
                TownDiplomacy d = Diplomacy.Of(em, e.Town);
                if (e.Kind == EnvoyKind.Complaint && d.Complaint == ComplaintState.Coming) d.Complaint = ComplaintState.Open;
                // O ultimato: sair em 3 dias, contados de quando o enviado o entrega.
                if (e.Kind == EnvoyKind.Ultimatum) d.UltimatumUntil = now + DiplomacyRules.UltimatumDays * WorldTime.DayLength;
                Diplomacy.Set(em, e.Town, d);
            }
            string town = em.Exists(e.Town) ? em.GetComponentData<Town>(e.Town).Name.ToString() : "longe";
            string text = e.Kind switch
            {
                EnvoyKind.Complaint => $"{town} reclama da terra ocupada: responda ao enviado.",
                EnvoyKind.Ultimatum => $"Ultimato de {town}: sair em {DiplomacyRules.UltimatumDays:0} dias, ou guerra.",
                EnvoyKind.HelpCall => HelpText(em, e.Town, now),
                _ => $"Um enviado de {town} chegou.",
            };
            ColonyLog.Attack(em, text, em.GetComponentData<VillagerBody>(v).Feet, v);
        }

        static string HelpText(EntityManager em, Entity town, double now)
        {
            Town t = em.GetComponentData<Town>(town);
            double hours = TownRaids.Of(em, town, out TownRaid raid) ? math.max(0, (raid.ArriveAt - now) / (WorldTime.DayLength / 24.0)) : 0;
            return $"{t.Name} pede socorro: orcs chegam em {math.ceil(hours):0} {(math.ceil(hours) == 1 ? "hora" : "horas")}.";
        }

        /// <summary>As respostas que cabem a um enviado, com o que cada uma custa e dá (para a janela).</summary>
        public static List<(EnvoyAnswer Answer, string Label, string Effect)> Answers(EntityManager em, Entity v)
        {
            var list = new List<(EnvoyAnswer, string, string)>();
            Envoy e = em.GetComponentData<Envoy>(v);
            TownDiplomacy d = em.Exists(e.Town) ? Diplomacy.Of(em, e.Town) : default;
            bool ally = d.Alliance;
            switch (e.Kind)
            {
                case EnvoyKind.Complaint:
                    list.Add((EnvoyAnswer.PayRent, "Pagar foro", $"−{Land.RentOf(d)} moedas por dia · relação 0"));
                    list.Add((EnvoyAnswer.Share, "Dividir", $"1 de cada {DiplomacyRules.ShareOneIn} pilhas a cada {DiplomacyRules.ShareEveryDays:0} dias · +{DiplomacyRules.ShareGain:0.00} por coleta"));
                    list.Add((EnvoyAnswer.Leave, "Sair", Land.SiteName(em, e.Town) + " · relação 0"));
                    list.Add((EnvoyAnswer.Ignore, "Ignorar", $"−{DiplomacyRules.ComplaintIgnoredPerDay:0.00} por dia"));
                    break;
                case EnvoyKind.Ultimatum:
                    list.Add((EnvoyAnswer.Leave, "Sair", Land.SiteName(em, e.Town) + " · sem guerra"));
                    list.Add((EnvoyAnswer.Ignore, "Ficar", $"guerra em {DiplomacyRules.UltimatumDays:0} dias"));
                    break;
                case EnvoyKind.HelpCall:
                    list.Add((EnvoyAnswer.Help, "Mandar socorro", $"lutadores livres da vila · +{DiplomacyRules.HelpInTime:0.00} se chegam a tempo"));
                    list.Add((EnvoyAnswer.Ignore, "Ignorar", $"−{(ally ? DiplomacyRules.HelpIgnoredAlly : DiplomacyRules.HelpIgnored):0.00}"));
                    break;
            }
            return list;
        }

        /// <summary>A resposta do jogador (ou o silêncio, passadas as 6 horas): vale na hora, e o enviado vai embora.</summary>
        public static void Answer(EntityManager em, Entity v, EnvoyAnswer answer)
        {
            if (!em.Exists(v) || !em.HasComponent<Envoy>(v)) return;
            Envoy e = em.GetComponentData<Envoy>(v);
            if (e.Leaving) return;
            e.Leaving = true;
            em.SetComponentData(v, e);
            em.SetComponentData(v, new VillagerTask { Kind = TaskKind.Visit });
            if (!em.Exists(e.Town) || !em.HasComponent<Town>(e.Town)) return;
            double now = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;
            switch (e.Kind)
            {
                case EnvoyKind.Complaint:
                    Land.Answer(em, e.Town, answer, now);
                    break;
                case EnvoyKind.Ultimatum:
                    if (answer == EnvoyAnswer.Leave) Land.Answer(em, e.Town, EnvoyAnswer.Leave, now);
                    break;
                case EnvoyKind.HelpCall:
                    TownRaids.Answer(em, e.Town, answer == EnvoyAnswer.Help, now);
                    break;
            }
        }

        // ------------------------------------------------------------------ emissário

        /// <summary>Quem pode levar uma proposta: adulto da vila, em casa, de pé.</summary>
        public static bool CanCarry(EntityManager em, Entity v, out string why)
        {
            why = null;
            if (!em.Exists(v) || !em.HasComponent<Villager>(v)) { why = "ninguém"; return false; }
            Villager villager = em.GetComponentData<Villager>(v);
            if (villager.IsTrader || em.HasComponent<Child>(v)) why = "não pode levar";
            else if (em.HasComponent<OnJourney>(v) || em.HasComponent<Away>(v)) why = "já está fora";
            else if (em.HasComponent<KnockedOut>(v) || em.HasComponent<Captive>(v)) why = "caído";
            return why == null;
        }

        /// <summary>Por que a vila não aceitaria a proposta agora (null: aceitaria) — o mesmo que vale na chegada.</summary>
        public static string Refusal(EntityManager em, Entity town, Proposal p, double now)
        {
            Town t = em.GetComponentData<Town>(town);
            TownDiplomacy d = Diplomacy.Of(em, town);
            if (d.Enemy) return "inimiga";
            if (d.Destroyed || now < d.RuinUntil) return "arrasada";
            switch (p)
            {
                case Proposal.Treaty:
                    if (t.Treaty) return "já há tratado";
                    return t.Relation >= DiplomacyRules.TreatyFrom ? null : $"relação abaixo de {DiplomacyRules.TreatyFrom:0.0}";
                case Proposal.Alliance:
                    if (d.Alliance) return "já são aliados";
                    if (!t.Treaty) return "sem tratado";
                    // H4-7: com o acampamento do clã de pé, a vila que propôs o pacto de defesa aceita com 0,5.
                    float allianceFrom = Migration.PactOffered(em, town) ? WorldEventRules.PactRelation : DiplomacyRules.AllianceFrom;
                    if (t.Relation < allianceFrom) return $"relação abaixo de {allianceFrom:0.0}";
                    if (Diplomacy.TreatyDays(d, now) < Diplomacy.AllianceDays(d)) return $"tratado há menos de {Diplomacy.AllianceDays(d):0} dias";
                    if (Defense.Rules(em).Difficulty == Difficulty.Challenging && Diplomacy.Allies(em) > 0) return "uma aliança por vez";
                    return null;
                case Proposal.PayRent:
                case Proposal.Share:
                    return d.Complaint is ComplaintState.Open or ComplaintState.Ignored or ComplaintState.Ultimatum or ComplaintState.Rent or ComplaintState.Share
                        && d.Complaint != (p == Proposal.PayRent ? ComplaintState.Rent : ComplaintState.Share) ? null : "sem queixa aberta";
                case Proposal.BreakTreaty:
                    return t.Treaty ? null : "sem tratado";
                case Proposal.Mediate:
                    if (d.FeudWith == Entity.Null) return "sem rixa";
                    if (d.Mediated) return "já mediada";
                    return d.FeudGift ? null : $"falta um presente de {DiplomacyRules.MediationGift} moedas";
                case Proposal.Contract:
                    return Contracts.Refusal(em, town, now); // H3-3: Federação, cordial, até 2
            }
            return "—";
        }

        /// <summary>Manda alguém levar uma proposta: ele viaja até a vila vizinha e volta.</summary>
        public static bool Send(EntityManager em, Entity town, Entity who, Proposal p, out string why)
        {
            if (!CanCarry(em, who, out why)) return false;
            Town t = em.GetComponentData<Town>(town);
            if (Diplomacy.Of(em, town).Enemy) { why = "inimiga"; return false; }
            if (!Travel.Send(em, new List<Entity> { who }, Trade.TownGate(em, t), TravelFaction.Village, t.Name.ToString(), TravelErrand.Embassy, out Entity g, out why))
                return false;
            if (g == Entity.Null) { why = "sem caminho"; return false; }
            em.AddComponentData(g, new EmissaryTrip { Town = town, Proposal = p });
            ColonyLog.Post(em, $"{em.GetComponentData<Villager>(who).Name} partiu para {t.Name}: {ProposalName(p).ToLowerInvariant()}.", MessageKind.Trade, null, who);
            return true;
        }

        /// <summary>O emissário chegou: a proposta vale agora; quem tem Compaixão 60 soma +0,05 (uma vez por vila a cada 5 dias).</summary>
        public static void EmissaryArrived(EntityManager em, Entity g, double now)
        {
            if (!em.HasComponent<EmissaryTrip>(g)) return;
            EmissaryTrip trip = em.GetComponentData<EmissaryTrip>(g);
            em.RemoveComponent<EmissaryTrip>(g);
            Entity who = Entity.Null;
            foreach (TravelMember m in em.GetBuffer<TravelMember>(g))
                if (em.Exists(m.Member) && em.HasComponent<Villager>(m.Member) && !em.HasComponent<KnockedOut>(m.Member) && !em.HasComponent<Captive>(m.Member)) who = m.Member;
            if (!em.Exists(trip.Town) || !em.HasComponent<Town>(trip.Town)) return;
            Town t = em.GetComponentData<Town>(trip.Town);
            if (who == Entity.Null)
            {
                ColonyLog.Post(em, $"O emissário não chegou a {t.Name}: a proposta não valeu.", MessageKind.Danger);
                return;
            }
            Marks.OnEnvoyTrip(em, who);
            TownDiplomacy d = Diplomacy.Of(em, trip.Town);
            if (em.GetComponentData<Villager>(who).Stats.Compassion >= DiplomacyRules.EmissaryCompassion
                && (d.CompassionAt <= 0 || now - d.CompassionAt >= DiplomacyRules.EmissaryBonusDays * WorldTime.DayLength))
            {
                d.CompassionAt = now;
                Diplomacy.Set(em, trip.Town, d);
                Diplomacy.Change(em, trip.Town, DiplomacyRules.EmissaryBonus);
            }
            Resolve(em, trip.Town, trip.Proposal, now, em.GetComponentData<Villager>(who).Name.ToString());
        }

        /// <summary>A proposta chegou à vila vizinha: aceita (o efeito vale já) ou recusada, com o motivo.</summary>
        public static bool Resolve(EntityManager em, Entity town, Proposal p, double now, string who = null)
        {
            string no = Refusal(em, town, p, now);
            Town t = em.GetComponentData<Town>(town);
            if (no != null)
            {
                ColonyLog.Post(em, $"{t.Name} recusou: {ProposalName(p).ToLowerInvariant()} ({no}).", MessageKind.Trade);
                return false;
            }
            TownDiplomacy d = Diplomacy.Of(em, town);
            switch (p)
            {
                case Proposal.Treaty:
                    Trade.SignTreaty(em, town);
                    d = Diplomacy.Of(em, town);
                    d.TreatySince = now;
                    Diplomacy.Set(em, town, d);
                    break;
                case Proposal.Alliance:
                    d.Alliance = true;
                    Diplomacy.Set(em, town, d);
                    ColonyLog.Post(em, $"Aliança com {t.Name}: os guardas deles vêm quando a vila for atacada.", MessageKind.Goal);
                    break;
                case Proposal.PayRent:
                    Land.Answer(em, town, EnvoyAnswer.PayRent, now);
                    break;
                case Proposal.Share:
                    Land.Answer(em, town, EnvoyAnswer.Share, now);
                    break;
                case Proposal.BreakTreaty:
                    t.Treaty = false;
                    em.SetComponentData(town, t);
                    d.Alliance = false;
                    d.TreatySince = 0;
                    Diplomacy.Set(em, town, d);
                    Diplomacy.Change(em, town, -DiplomacyRules.TreatyBroken);
                    ColonyLog.Post(em, $"Tratado com {t.Name} rompido.", MessageKind.Trade);
                    break;
                case Proposal.Mediate:
                    Feuds.Mediated(em, town);
                    break;
                case Proposal.Contract:
                    Contracts.Sign(em, town, now);
                    break;
            }
            return true;
        }
    }

    public partial class VillagerSystem
    {
        /// <summary>
        /// O enviado vizinho (H3-2): anda até o estandarte (espera fora do alcance enquanto há ataque
        /// à vila), abre a proposta e espera; sem resposta em 6 horas, vale "ignorado". Depois sai por
        /// onde entrou e some.
        /// </summary>
        void DoEnvoy(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            Envoy e = em.GetComponentData<Envoy>(v);
            if (e.Leaving)
            {
                if (task.Step < 10)
                {
                    if (!StartWalk(v, e.Exit)) { em.DestroyEntity(v); return; }
                    Next(v, ref task, 10);
                    SetStatus(v, "voltando para casa");
                    return;
                }
                em.DestroyEntity(v);
                return;
            }
            if (e.Kind == EnvoyKind.Collect) { DoCollectShare(v, e, task); return; } // M-028
            if (!e.Arrived)
            {
                // Durante um ataque à vila, espera fora do alcance até acabar.
                if (Defense.RaidersAround(em))
                {
                    SetStatus(v, "esperando o ataque acabar");
                    Next(v, ref task, 0, 2f);
                    return;
                }
                int3 banner = em.GetComponentData<ColonyBanner>(_colony).Cell;
                if (task.Step == 0)
                {
                    if (!Nav.TryStandNear(ref _w, banner.xz + new int2(2, -2), banner.y, 4, out int3 spot) || !StartWalk(v, spot))
                    {
                        Envoys.AtTheBanner(em, v, _now); // sem caminho ao estandarte: fala dali mesmo
                        return;
                    }
                    Next(v, ref task, 1);
                    SetStatus(v, "a caminho do estandarte");
                    return;
                }
                Envoys.AtTheBanner(em, v, _now);
                return;
            }
            if (_now >= e.Until)
            {
                Envoys.Answer(em, v, EnvoyAnswer.Ignore);
                return;
            }
            SetStatus(v, "esperando a resposta");
            Face(v, em.GetComponentData<ColonyBanner>(_colony).Cell);
        }
    }
}
