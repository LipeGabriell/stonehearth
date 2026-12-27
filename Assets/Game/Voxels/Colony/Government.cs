using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Os números da postura, dos caminhos e do governo (H3-3).</summary>
    public static class GovernmentRules
    {
        // ------------------------------------------------------------------ postura
        /// <summary>Pacífica · tributo: comida levada de carroça ao acampamento; o Alerta cai, o Suprimento sobe; a cada tantos dias.</summary>
        public const int TributeFood = 30;
        public const float TributeAlert = 20f, TributeSupply = 30f, TributeEveryDays = 6f;
        /// <summary>Mercante · feira: daqui a tantos dias, uma a cada tantos; relação com cada vila que veio.</summary>
        public const float FairInDays = 2f, FairEveryDays = 10f, FairRelation = 0.03f;
        /// <summary>Fortaleza · treino: 1 hora por dia junto ao suporte de armas, valendo 30 s de luta.</summary>
        public const float TrainHours = 1f, TrainFightSeconds = 30f;
        /// <summary>O treino é de dia, entre estas horas.</summary>
        public const float TrainFromHour = 8f, TrainUntilHour = 18f;

        // ------------------------------------------------------------------ caminhos
        /// <summary>Caminhos que uma vila escolhe (de TownPaths.Count).</summary>
        public const int MostPaths = 3;
        /// <summary>Bastião: aviso 3 horas mais cedo; "Vigília longa" depois de 8 horas; portas 25% mais demoradas.</summary>
        public const float BastionWarnHours = 3f, BastionVigilHours = 8f, BastionForceFactor = 1.25f;
        /// <summary>Expansão: 4 assentamentos; carta em 10 dias de posto; o condutor abre degraus e trilha 50% mais rápido.</summary>
        public const int ExpansionPosts = 4;
        public const float ExpansionCharterDays = 10f, ExpansionWorkFactor = 1.5f;

        // ------------------------------------------------------------------ governo
        /// <summary>Reforma: 3 dias de "Tempos incertos" (humor −8, sem ação de governo), 30 dias depois da última escolha.</summary>
        public static float ReformUnrestDays => Thoughts.DurationDays(ThoughtKind.UncertainTimes);
        public const float ReformAfterDays = 30f;
        public static sbyte UnrestMood => Thoughts.Value(ThoughtKind.UncertainTimes);
        /// <summary>A proclamação: o governante fica tantos segundos no estandarte.</summary>
        public const float ProclaimSeconds = 10f;
        /// <summary>O governante fica a até tantos blocos do estandarte ao proclamar; a assembleia, a até tantos.</summary>
        public const float ProclaimReach = 3f, AssemblyReach = 6f;

        /// <summary>Decreto: dura 2 dias; 5 dias entre o fim de um e o começo do outro.</summary>
        public const float DecreeDays = 2f, DecreeGapDays = 5f;
        /// <summary>O humor de cada decreto. O do Mutirão é próprio; os outros são os da ficha do pensamento.</summary>
        public const sbyte WorkPartyMood = -5;
        public static sbyte RationingMood => Thoughts.Value(ThoughtKind.HardDecree);
        public static sbyte FeastMood => Thoughts.Value(ThoughtKind.RoyalFeast);
        /// <summary>Racionamento: cada refeição gasta 25% menos comida.</summary>
        public const float RationingSaving = 0.25f;
        /// <summary>Recrutamento: ataque a mais; depois, 1 dia de trabalho 20% mais lento para quem foi convocado.</summary>
        public const float RecruitAttack = 0.5f, RecruitTiredDays = 1f, RecruitTiredWork = 0.8f;
        public const int FeastCoins = 40, FeastFood = 20;
        /// <summary>Reinado sem herdeiro: o jogador nomeia, com "Tempos incertos" por tanto tempo.</summary>
        public const float HeirUnrestDays = 1f;

        /// <summary>Assembleia: a cada 10 dias, ao meio-dia, 30 s com os adultos no estandarte (no máximo 2 horas de espera).</summary>
        public const float AssemblyEveryDays = 10f, AssemblyHour = 12f, AssemblySeconds = 30f, AssemblyMostWaitHours = 2f;
        /// <summary>A promessa: prazo; o humor dela (+8 ou −8) e quanto dura.</summary>
        public const float PromiseDays = 10f;
        public static float PromiseMoodDays => Thoughts.DurationDays(ThoughtKind.PromiseKept);
        public static sbyte PromiseMood => Thoughts.Value(ThoughtKind.PromiseKept);
        public static sbyte BrokenPromiseMood => Thoughts.Value(ThoughtKind.PromiseBroken);
        /// <summary>Mesa farta: comida para tantos dias, de tantos tipos.</summary>
        public const float PromiseFoodDays = 5f;
        public const int PromiseFoodKinds = 3;
        /// <summary>República: reeleição a cada tantos dias.</summary>
        public const float ReelectEveryDays = 30f;

        /// <summary>Contratos: até 2; a cada 5 dias, 5 entregas de 8 a 16 unidades; preço do dia +30%, travado.</summary>
        public const int MostContracts = 2, ContractDeliveries = 5, ContractLeast = 8, ContractMost = 16, ContractBonus = 50;
        public const float ContractEveryDays = 5f, ContractPremium = 1.3f, ContractBroken = 0.10f, ContractPauseDays = 10f, ContractKept = 0.10f;

        /// <summary>Conselho de Fronteira: uma decisão a mais por despacho; imposto por adulto por dia.</summary>
        public const int CouncilDecisions = 1, CouncilTaxPerAdultDay = 3;
    }

    /// <summary>H3-3: os decretos do Reinado.</summary>
    public enum Decree : byte { None, WorkParty, Rationing, Recruitment, Feast }

    /// <summary>H3-3: as promessas da assembleia da República.</summary>
    public enum Pledge : byte { None, Beds, Table, Safety, Party, Pride, Gear }

    /// <summary>
    /// H3-3: o estado do governo e das ações de postura (na colônia): quando o governo foi escolhido,
    /// os "Tempos incertos", o decreto (pedido, em vigor, quando acabou o último), a assembleia e a
    /// promessa, a reeleição, o herdeiro do Reinado; o tributo, a feira e o treino.
    /// </summary>
    public struct ColonyGovernment : IComponentData
    {
        /// <summary>Quando o governo de agora foi escolhido (ou reformado); 0: nunca.</summary>
        public double ChosenAt;
        /// <summary>"Tempos incertos" até então: sem ação de governo.</summary>
        public double UnrestUntil;
        /// <summary>O governante que estava de pé (Villager.Id), para o herdeiro do Reinado.</summary>
        public int RulerId;
        /// <summary>Reinado sem herdeiro: o jogador precisa nomear.</summary>
        public bool NeedsRuler;

        /// <summary>Decreto escolhido, esperando a proclamação no estandarte.</summary>
        public Decree Pending;
        public Decree Active;
        public double DecreeUntil;
        /// <summary>Quando o último decreto acabou (o intervalo conta daqui).</summary>
        public double DecreeEndedAt;

        public double NextAssemblyAt;
        public bool AssemblyOn;
        /// <summary>Segundos com a maioria no estandarte (30 fecham a assembleia).</summary>
        public float AssemblyHeld;
        public double AssemblyStartedAt;
        /// <summary>As duas promessas oferecidas, esperando a escolha do jogador.</summary>
        public Pledge OfferA, OfferB;
        public Pledge Promise;
        public double PromiseFrom, PromiseUntil;
        /// <summary>Vila segura: alguém morreu ou foi levado no prazo.</summary>
        public bool PromiseLost;
        /// <summary>Obra de orgulho: monumentos prontos no começo.</summary>
        public int PromiseBase;
        /// <summary>A última promessa e se foi cumprida (para o painel).</summary>
        public Pledge LastPromise;
        public bool LastKept;
        /// <summary>A última festa feita (Uma festa).</summary>
        public double FestivalAt;
        public double NextElectionAt;

        /// <summary>Quando saiu o último tributo aos orcs (0: nunca).</summary>
        public double TributeAt;
        /// <summary>O acampamento para onde o tributo vai (0: o de frente).</summary>
        public int TributeCamp;
        /// <summary>A feira marcada (o dia começa aí; 0: nenhuma) e quando foi marcada.</summary>
        public double FairAt, FairMarkedAt;
        public bool FairOpened;
        /// <summary>Fortaleza: a ordem de treino ligada.</summary>
        public bool Training;
    }

    /// <summary>H3-3: uma vila convidada para a feira; a relação sobe quando o mascate dela chega.</summary>
    [InternalBufferCapacity(0)]
    public struct FairGuest : IBufferElementData
    {
        public Entity Town;
    }

    /// <summary>H3-3: convocado enquanto o Recrutamento valia (o cansaço vem quando ele acaba).</summary>
    public struct DecreeCalled : IComponentData { }

    /// <summary>H3-3: depois do Recrutamento, trabalho mais lento até então.</summary>
    public struct DecreeFatigue : IComponentData
    {
        public double Until;
    }

    /// <summary>
    /// H3-3: o governo que muda o jogo. O governante é o prefeito da vila (Mayors); toda ação de
    /// governo é proclamada (ele anda até o estandarte e fica 10 s). Reinado: decreto. República:
    /// assembleia e promessa, reeleição. Federação: contratos (<see cref="Contracts"/>). Conselho:
    /// prefeitos fortes (Cities, CityMayor). A reforma troca o governo com 3 dias de "Tempos incertos".
    /// </summary>
    public static class Governance
    {
        // ------------------------------------------------------------------ estado

        public static ColonyGovernment Of(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            return em.HasComponent<ColonyGovernment>(colony) ? em.GetComponentData<ColonyGovernment>(colony) : default;
        }

        public static void Set(EntityManager em, in ColonyGovernment g)
        {
            Entity colony = Colony.Ensure(em);
            if (em.HasComponent<ColonyGovernment>(colony)) em.SetComponentData(colony, g);
            else em.AddComponentData(colony, g);
        }

        public static TownGovernment Kind(EntityManager em) => TownPaths.Of(em).Government;

        static double Now(EntityManager em) => em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;

        static double Days(float days) => days * (double)WorldTime.DayLength;

        /// <summary>Em dias, arredondado para cima (para "em N dias").</summary>
        public static int DaysLeft(double seconds) => (int)math.ceil(math.max(0.0, seconds) / WorldTime.DayLength);

        /// <summary>O meio-dia do dia em que cai um instante.</summary>
        static double NoonOf(double seconds) =>
            math.floor(seconds / WorldTime.DayLength) * WorldTime.DayLength + GovernmentRules.AssemblyHour / 24.0 * WorldTime.DayLength;

        // ------------------------------------------------------------------ o governante

        /// <summary>O governante: o prefeito da vila (Null sem prefeito).</summary>
        public static Entity Ruler(EntityManager em)
        {
            int id = Mayors.MayorId(em);
            return id == 0 ? Entity.Null : Lives.Find(em, id);
        }

        /// <summary>Por que o governante não pode agir agora (null: pode): sem governante, caído, levado, em viagem.</summary>
        public static string RulerProblem(EntityManager em)
        {
            Entity v = Ruler(em);
            if (v == Entity.Null || !em.Exists(v)) return Of(em).NeedsRuler ? "sem governante: nomeie um" : "sem governante";
            if (em.HasComponent<Captive>(v)) return "o governante foi levado";
            if (em.HasComponent<KnockedOut>(v)) return "o governante está caído";
            if (em.HasComponent<OnJourney>(v) || em.HasComponent<Travelling>(v) || em.HasComponent<Away>(v)) return "o governante está em viagem";
            if (Colds.HasFever(em, v)) return "o governante está de cama";
            return null;
        }

        /// <summary>Por que a ação de governo não pode ser usada agora (null: pode).</summary>
        public static string ActionProblem(EntityManager em)
        {
            if (Kind(em) == TownGovernment.None) return "sem governo";
            ColonyGovernment g = Of(em);
            double now = Now(em);
            if (now < g.UnrestUntil) return $"tempos incertos: {DaysLeft(g.UnrestUntil - now)} d";
            return RulerProblem(em);
        }

        /// <summary>Reinado: o governante é para a vida toda (outro não é nomeado enquanto ele vive).</summary>
        public static bool LifeRuler(EntityManager em, out int rulerId)
        {
            rulerId = Mayors.MayorId(em);
            if (Kind(em) != TownGovernment.Kingdom || rulerId == 0) return false;
            Entity v = Lives.Find(em, rulerId);
            return v != Entity.Null && em.Exists(v);
        }

        /// <summary>Morador da vila (não de um posto nem de uma cidade), de fora não conta.</summary>
        public static bool OfVillage(EntityManager em, Entity v)
        {
            if (!em.HasComponent<Villager>(v) || em.GetComponentData<Villager>(v).IsTrader) return false;
            if (!em.HasComponent<Home>(v)) return true;
            Entity home = em.GetComponentData<Home>(v).Settlement;
            return home == Entity.Null || !em.Exists(home) || !em.HasComponent<Settlement>(home) || home == Settlements.Village(em);
        }

        /// <summary>Os moradores da vila (adultos e crianças), para o humor do governo.</summary>
        public static List<Entity> Folk(EntityManager em, bool adultsOnly)
        {
            var list = new List<Entity>();
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Villager>());
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in all)
            {
                if (!OfVillage(em, v)) continue;
                if (adultsOnly && em.HasComponent<Child>(v)) continue;
                list.Add(v);
            }
            return list;
        }

        static void MoodAll(EntityManager em, ThoughtKind kind, int value, double until)
        {
            foreach (Entity v in Folk(em, adultsOnly: false)) Thoughts.AddFor(em, v, kind, value, until);
        }

        static void ForgetAll(EntityManager em, ThoughtKind kind)
        {
            foreach (Entity v in Folk(em, adultsOnly: false)) Thoughts.Remove(em, v, kind);
        }

        // ------------------------------------------------------------------ escolha e reforma

        /// <summary>O governo foi escolhido (ou reformado) agora: a assembleia e a reeleição contam daqui.</summary>
        internal static void OnChosen(EntityManager em, TownGovernment government, double now)
        {
            ColonyGovernment g = Of(em);
            g.ChosenAt = now;
            g.NextAssemblyAt = government == TownGovernment.Republic ? NoonOf(now + Days(GovernmentRules.AssemblyEveryDays)) : 0;
            g.NextElectionAt = government == TownGovernment.Republic ? now + Days(GovernmentRules.ReelectEveryDays) : 0;
            g.AssemblyOn = false;
            g.AssemblyHeld = 0f;
            g.OfferA = g.OfferB = Pledge.None;
            g.RulerId = Mayors.MayorId(em);
            g.NeedsRuler = false;
            Set(em, g);
        }

        /// <summary>Por que não dá para reformar agora para esse governo (null: dá).</summary>
        public static string CannotReform(EntityManager em, TownGovernment to)
        {
            TownGovernment now = Kind(em);
            if (now == TownGovernment.None) return "sem governo";
            if ((int)to < 1 || (int)to > TownGovernments.Count || to == now) return "é o governo de agora";
            ColonyGovernment g = Of(em);
            double t = Now(em);
            if (t < g.UnrestUntil) return "a reforma ainda está em curso";
            double ready = g.ChosenAt + Days(GovernmentRules.ReformAfterDays);
            if (t < ready) return $"reforma em {DaysLeft(ready - t)} dias";
            return null;
        }

        /// <summary>
        /// A reforma: o governo muda já, com 3 dias de "Tempos incertos" (humor −8 e sem ação de
        /// governo). O decreto em vigor acaba na hora; a promessa em curso conta como não cumprida;
        /// os contratos seguem até o fim.
        /// </summary>
        public static bool Reform(EntityManager em, TownGovernment to, out string why)
        {
            why = CannotReform(em, to);
            if (why != null) return false;
            double now = Now(em);
            ColonyGovernment g = Of(em);
            if (g.Active != Decree.None) EndDecree(em, now, early: true);
            g = Of(em);
            g.Pending = Decree.None;
            Set(em, g);
            if (g.Promise != Pledge.None) Resolve(em, kept: false, now);
            g = Of(em);
            g.OfferA = g.OfferB = Pledge.None;
            g.UnrestUntil = now + Days(GovernmentRules.ReformUnrestDays);
            Set(em, g);
            ColonyPaths paths = TownPaths.Of(em);
            TownGovernment from = paths.Government;
            paths.Government = to;
            TownPaths.Set(em, paths);
            OnChosen(em, to, now);
            g = Of(em);
            g.UnrestUntil = now + Days(GovernmentRules.ReformUnrestDays);
            Set(em, g);
            MoodAll(em, ThoughtKind.UncertainTimes, GovernmentRules.UnrestMood, g.UnrestUntil);
            ColonyLog.Post(em, $"Reforma: de {TownGovernments.Name(from)} a {TownGovernments.Name(to)}. Tempos incertos por {GovernmentRules.ReformUnrestDays:0} dias.", MessageKind.Goal);
            return true;
        }

        // ------------------------------------------------------------------ Reinado · decreto

        public static string DecreeName(Decree d) => d switch
        {
            Decree.WorkParty => "Mutirão",
            Decree.Rationing => "Racionamento",
            Decree.Recruitment => "Recrutamento",
            Decree.Feast => "Festa do reino",
            _ => "—",
        };

        public static string DecreeGives(Decree d) => d switch
        {
            Decree.WorkParty => "todo adulto que não luta ajuda nas obras",
            Decree.Rationing => $"refeição gasta {GovernmentRules.RationingSaving * 100f:0}% menos comida",
            Decree.Recruitment => $"milícia sem Vigília longa · ataque +{GovernmentRules.RecruitAttack:0.0}",
            Decree.Feast => $"ânimo +{GovernmentRules.FeastMood}",
            _ => "",
        };

        public static string DecreeCosts(Decree d) => d switch
        {
            Decree.WorkParty => $"ânimo {GovernmentRules.WorkPartyMood} · oficinas param",
            Decree.Rationing => $"ânimo {GovernmentRules.RationingMood}",
            Decree.Recruitment => $"depois, {GovernmentRules.RecruitTiredDays:0} dia de trabalho {(1f - GovernmentRules.RecruitTiredWork) * 100f:0}% mais lento para os convocados",
            Decree.Feast => $"{GovernmentRules.FeastCoins} moedas e {GovernmentRules.FeastFood} de comida",
            _ => "",
        };

        /// <summary>O decreto que vale agora (None fora do prazo).</summary>
        public static Decree ActiveDecree(in ColonyGovernment g, double now) => g.Active != Decree.None && now < g.DecreeUntil ? g.Active : Decree.None;

        public static bool DecreeOn(EntityManager em, Decree d)
        {
            Entity colony = Colony.Ensure(em);
            if (!em.HasComponent<ColonyGovernment>(colony)) return false;
            return ActiveDecree(em.GetComponentData<ColonyGovernment>(colony), Now(em)) == d;
        }

        /// <summary>Por que esse decreto não pode ser pedido agora (null: pode).</summary>
        public static string CannotDecree(EntityManager em, Decree d)
        {
            if (Kind(em) != TownGovernment.Kingdom) return "só no Reinado";
            if (d == Decree.None) return "—";
            ColonyGovernment g = Of(em);
            double now = Now(em);
            if (ActiveDecree(g, now) != Decree.None) return $"{DecreeName(g.Active)} em vigor";
            if (g.Pending != Decree.None) return $"{DecreeName(g.Pending)} esperando a proclamação";
            double ready = g.DecreeEndedAt > 0 ? g.DecreeEndedAt + Days(GovernmentRules.DecreeGapDays) : 0;
            if (now < ready) return $"novo decreto em {DaysLeft(ready - now)} dias";
            string action = ActionProblem(em);
            if (action != null) return action;
            if (d == Decree.Feast)
            {
                if (em.GetComponentData<Treasury>(Colony.Ensure(em)).Coins < GovernmentRules.FeastCoins) return $"faltam moedas ({GovernmentRules.FeastCoins})";
                if (Colony.Stock(em).Food < GovernmentRules.FeastFood) return $"falta comida ({GovernmentRules.FeastFood})";
            }
            return null;
        }

        /// <summary>O jogador escolhe o decreto: o governante vai proclamá-lo no estandarte.</summary>
        public static bool Order(EntityManager em, Decree d, out string why)
        {
            why = CannotDecree(em, d);
            if (why != null) return false;
            ColonyGovernment g = Of(em);
            g.Pending = d;
            Set(em, g);
            ColonyLog.Post(em, $"{Name(em, Ruler(em))} vai ao estandarte proclamar o decreto: {DecreeName(d)}.", MessageKind.Goal, null, Ruler(em));
            return true;
        }

        /// <summary>Desiste do decreto que espera a proclamação.</summary>
        public static void CancelOrder(EntityManager em)
        {
            ColonyGovernment g = Of(em);
            g.Pending = Decree.None;
            Set(em, g);
        }

        static string Name(EntityManager em, Entity v) =>
            v != Entity.Null && em.Exists(v) && em.HasComponent<Villager>(v) ? em.GetComponentData<Villager>(v).Name.ToString() : "O governante";

        /// <summary>
        /// O governante ficou 10 s no estandarte: o decreto pedido vale a partir de agora, por 2 dias.
        /// (A festa cobra aqui; sem moedas ou comida a essa altura, não vale.)
        /// </summary>
        public static bool Proclaimed(EntityManager em, double now)
        {
            ColonyGovernment g = Of(em);
            Decree d = g.Pending;
            g.Pending = Decree.None;
            Set(em, g);
            if (d == Decree.None) return false;
            if (d == Decree.Feast)
            {
                if (Colony.Stock(em).Food < GovernmentRules.FeastFood || !Spending.TrySpend(em, GovernmentRules.FeastCoins))
                {
                    ColonyLog.Post(em, "A Festa do reino não saiu: faltam moedas ou comida.", MessageKind.Danger);
                    return false;
                }
                Spending.TakeFood(em, GovernmentRules.FeastFood);
            }
            g = Of(em);
            g.Active = d;
            g.DecreeUntil = now + Days(GovernmentRules.DecreeDays);
            Set(em, g);
            switch (d)
            {
                case Decree.WorkParty: MoodAll(em, ThoughtKind.HardDecree, GovernmentRules.WorkPartyMood, g.DecreeUntil); break;
                case Decree.Rationing: MoodAll(em, ThoughtKind.HardDecree, GovernmentRules.RationingMood, g.DecreeUntil); break;
                case Decree.Feast: MoodAll(em, ThoughtKind.RoyalFeast, FeastMood(em), g.DecreeUntil); break;
            }
            ColonyLog.Post(em, $"Decreto proclamado: {DecreeName(d)} por {GovernmentRules.DecreeDays:0} dias ({DecreeGives(d)}).", MessageKind.Goal);
            return true;
        }

        /// <summary>O decreto acaba (no prazo, ou antes, pela reforma): o intervalo conta daqui; o Recrutamento deixa o cansaço.</summary>
        static void EndDecree(EntityManager em, double now, bool early)
        {
            ColonyGovernment g = Of(em);
            Decree d = g.Active;
            g.Active = Decree.None;
            g.DecreeEndedAt = early ? now : math.min(now, g.DecreeUntil);
            g.DecreeUntil = 0;
            Set(em, g);
            if (early)
            {
                ForgetAll(em, ThoughtKind.HardDecree);
                ForgetAll(em, ThoughtKind.RoyalFeast);
            }
            if (d == Decree.Recruitment)
            {
                using var q = em.CreateEntityQuery(ComponentType.ReadOnly<DecreeCalled>());
                using var called = q.ToEntityArray(Allocator.Temp);
                foreach (Entity v in called)
                {
                    em.RemoveComponent<DecreeCalled>(v);
                    var tired = new DecreeFatigue { Until = now + Days(GovernmentRules.RecruitTiredDays) };
                    if (em.HasComponent<DecreeFatigue>(v)) em.SetComponentData(v, tired);
                    else em.AddComponentData(v, tired);
                }
            }
            if (d != Decree.None) ColonyLog.Post(em, $"O decreto {DecreeName(d)} acabou.", MessageKind.Goal);
        }

        /// <summary>O trabalho de quem foi convocado no Recrutamento, no dia seguinte (1: normal).</summary>
        public static float WorkFactor(EntityManager em, Entity v, double now) =>
            em.HasComponent<DecreeFatigue>(v) && em.GetComponentData<DecreeFatigue>(v).Until > now ? GovernmentRules.RecruitTiredWork : 1f;

        /// <summary>O ganho de uma refeição com o Racionamento (a mesma comida rende mais).</summary>
        public static float MealFactor(bool rationing) => rationing ? 1f / (1f - GovernmentRules.RationingSaving) : 1f;

        // ------------------------------------------------------------------ República · assembleia e promessa

        public static string PledgeName(Pledge p) => p switch
        {
            Pledge.Beds => "Camas para todos",
            Pledge.Table => "Mesa farta",
            Pledge.Safety => "Vila segura",
            Pledge.Party => "Uma festa",
            Pledge.Pride => "Obra de orgulho",
            Pledge.Gear => "Roupa e ferramenta",
            _ => "—",
        };

        public static string PledgeGoal(Pledge p) => p switch
        {
            Pledge.Beds => "nenhum adulto sem cama",
            Pledge.Table => $"comida para {GovernmentRules.PromiseFoodDays:0} dias, {GovernmentRules.PromiseFoodKinds} tipos",
            Pledge.Safety => "ninguém morto nem levado",
            Pledge.Party => "uma festa feita",
            Pledge.Pride => "um monumento pronto",
            Pledge.Gear => "nenhum ofício sem ferramenta e ninguém no frio sem casaco",
            _ => "",
        };

        /// <summary>Adultos da vila sem cama própria.</summary>
        static int WithoutBed(EntityManager em)
        {
            var bedded = new HashSet<int>();
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<BedOwner>(), ComponentType.ReadOnly<MechanicalPart>()))
            using (var beds = q.ToComponentDataArray<BedOwner>(Allocator.Temp))
                foreach (BedOwner b in beds) if (b.OwnerId != 0) bedded.Add(b.OwnerId);
            int n = 0;
            foreach (Entity v in Folk(em, adultsOnly: true))
                if (!em.HasComponent<Captive>(v) && !bedded.Contains(em.GetComponentData<Villager>(v).Id)) n++;
            return n;
        }

        /// <summary>Dias de comida no estoque da vila, e quantos tipos diferentes.</summary>
        public static float FoodDays(EntityManager em, out int kinds)
        {
            ColonyStock stock = Settlements.Stock(em, Settlements.Village(em));
            float meals = 0f;
            kinds = 0;
            foreach (Item food in ItemCatalog.Foods)
            {
                int n = stock.Get(food);
                if (n <= 0) continue;
                kinds++;
                meals += n * ItemCatalog.FoodValue(food);
            }
            int eaters = math.max(1, Folk(em, adultsOnly: false).Count);
            return meals / eaters / VillagerRules.FoodPerDay;
        }

        /// <summary>O ânimo da Festa do reino, com o da Lareira da praça (EXTRA-10).</summary>
        public static int FeastMood(EntityManager em) => GovernmentRules.FeastMood + VillageFires.FestivalMood(em);

        /// <summary>Monumentos prontos.</summary>
        public static int Monuments(EntityManager em)
        {
            int n = 0;
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<MechanicalPart>());
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                PartKind kind = em.GetComponentData<MechanicalPart>(e).Kind;
                if (PartCatalog.IsMonument(kind) && MechanicsSystem.IsBuilt(em, e)) n++;
            }
            return n;
        }

        /// <summary>H3+H4: a roupa da promessa é o casaco de pele (H4-3): adultos no frio de base (bioma
        /// Frio ou acima da neve eterna) sem casaco.</summary>
        public static int WithoutCoat(EntityManager em)
        {
            bool terrain;
            using (var q = em.CreateEntityQuery(typeof(VoxelWorldConfig), typeof(WorldMapData))) terrain = !q.IsEmpty;
            TerrainContext ctx = terrain ? VoxelWorldBootstrap.TerrainContextOf(em) : default;
            int n = 0;
            foreach (Entity v in Folk(em, adultsOnly: true))
            {
                if (em.HasComponent<Captive>(v) || !em.HasComponent<VillagerBody>(v)) continue;
                if (em.HasComponent<Equipment>(v) && em.GetComponentData<Equipment>(v).Coat) continue;
                int3 feet = em.GetComponentData<VillagerBody>(v).Feet;
                bool cold = feet.y >= FrostRules.SnowLine || (terrain && TerrainGenerator.Column(feet.x, feet.z, ctx).Biome == Biome.Cold);
                if (cold) n++;
            }
            return n;
        }

        /// <summary>Ofícios pedidos sem a ferramenta no estoque (o morador espera por ela).</summary>
        static int WithoutTool(EntityManager em)
        {
            ColonyStock stock = Settlements.Stock(em, Settlements.Village(em));
            int n = 0;
            foreach (Entity v in Folk(em, adultsOnly: true))
            {
                if (!em.HasComponent<ProfessionRequest>(v)) continue;
                ProfessionRequest r = em.GetComponentData<ProfessionRequest>(v);
                if (r.Pending && Professions.Tool(r.Wanted, out Item tool) && stock.Get(tool) <= 0) n++;
            }
            return n;
        }

        /// <summary>A promessa já está cumprida agora? (Vila segura só se cumpre no prazo; a festa e a obra, depois do começo.)</summary>
        public static bool Kept(EntityManager em, Pledge p, in ColonyGovernment g)
        {
            switch (p)
            {
                case Pledge.Beds: return WithoutBed(em) == 0;
                case Pledge.Table:
                {
                    float days = FoodDays(em, out int kinds);
                    return days >= GovernmentRules.PromiseFoodDays && kinds >= GovernmentRules.PromiseFoodKinds;
                }
                case Pledge.Safety: return false;
                case Pledge.Party: return g.Promise == Pledge.Party ? g.FestivalAt > g.PromiseFrom : Spending.FestivalOn(em);
                case Pledge.Pride: return g.Promise == Pledge.Pride && Monuments(em) > g.PromiseBase;
                case Pledge.Gear: return WithoutTool(em) == 0 && WithoutCoat(em) == 0;
            }
            return false;
        }

        /// <summary>
        /// Quanto cada promessa pesa no humor dos moradores agora: o que falta (cama, comida, ofício)
        /// pelo valor do pensamento bom que não vem, e o medo e o luto pelos pensamentos ruins. A festa
        /// e a obra pesam 1 por adulto sem o pensamento delas (ficam para quando nada mais pesa).
        /// </summary>
        public static int Weight(EntityManager em, Pledge p)
        {
            List<Entity> adults = Folk(em, adultsOnly: true);
            int sum = 0;
            switch (p)
            {
                case Pledge.Beds: return WithoutBed(em) * Thoughts.Value(ThoughtKind.SleptInBed);
                case Pledge.Gear: return WithoutTool(em) * Thoughts.Value(ThoughtKind.HasATrade) - WithoutCoat(em) * Thoughts.Value(ThoughtKind.ColdOutside); // H3+H4: o frio pesa como o "Com frio"
                case Pledge.Table:
                    foreach (Entity v in adults)
                    {
                        if (!em.HasBuffer<Thought>(v)) continue;
                        foreach (Thought t in em.GetBuffer<Thought>(v, true))
                            if (t.Kind is ThoughtKind.Hungry or ThoughtKind.Starving) sum -= t.Value;
                    }
                    return sum;
                case Pledge.Safety:
                    foreach (Entity v in adults)
                    {
                        if (!em.HasBuffer<Thought>(v)) continue;
                        foreach (Thought t in em.GetBuffer<Thought>(v, true))
                            if (Thoughts.IsFear(t.Kind) && t.Value < 0) sum -= t.Value;
                    }
                    return sum;
                case Pledge.Party:
                case Pledge.Pride:
                    ThoughtKind good = p == Pledge.Party ? ThoughtKind.Festival : ThoughtKind.LovelySquare;
                    foreach (Entity v in adults)
                        if (!em.HasBuffer<Thought>(v) || !Thoughts.Has(em.GetBuffer<Thought>(v, true), good)) sum++;
                    return sum;
            }
            return 0;
        }

        /// <summary>As duas promessas da assembleia: as que mais pesam agora, sem as já cumpridas (empate: a ordem da tabela).</summary>
        public static List<Pledge> Offer(EntityManager em)
        {
            ColonyGovernment g = Of(em);
            g.Promise = Pledge.None;
            var options = new List<(Pledge p, int w)>();
            for (Pledge p = Pledge.Beds; p <= Pledge.Gear; p++)
                if (!Kept(em, p, g)) options.Add((p, Weight(em, p)));
            options.Sort((a, b) => a.w != b.w ? b.w.CompareTo(a.w) : a.p.CompareTo(b.p));
            var list = new List<Pledge>();
            for (int i = 0; i < options.Count && list.Count < 2; i++) list.Add(options[i].p);
            return list;
        }

        /// <summary>O jogador escolhe uma das duas promessas oferecidas: vale por 10 dias.</summary>
        public static bool Promise(EntityManager em, Pledge p, out string why)
        {
            ColonyGovernment g = Of(em);
            why = null;
            if (Kind(em) != TownGovernment.Republic) why = "só na República";
            else if (p == Pledge.None || (p != g.OfferA && p != g.OfferB)) why = "não foi oferecida";
            else if (g.Promise != Pledge.None) why = "já há promessa em curso";
            else why = ActionProblem(em);
            if (why != null) return false;
            double now = Now(em);
            g.Promise = p;
            g.PromiseFrom = now;
            g.PromiseUntil = now + Days(GovernmentRules.PromiseDays);
            g.PromiseLost = false;
            g.PromiseBase = Monuments(em);
            g.OfferA = g.OfferB = Pledge.None;
            Set(em, g);
            ColonyLog.Post(em, $"A vila prometeu: {PledgeName(p)} ({PledgeGoal(p)}) em {GovernmentRules.PromiseDays:0} dias.", MessageKind.Goal);
            return true;
        }

        /// <summary>A promessa acabou: cumprida, humor +8 por 5 dias; não cumprida, −8.</summary>
        static void Resolve(EntityManager em, bool kept, double now)
        {
            ColonyGovernment g = Of(em);
            Pledge p = g.Promise;
            g.Promise = Pledge.None;
            g.LastPromise = p;
            g.LastKept = kept;
            Set(em, g);
            double until = now + Days(GovernmentRules.PromiseMoodDays);
            if (kept) MoodAll(em, ThoughtKind.PromiseKept, GovernmentRules.PromiseMood, until);
            else MoodAll(em, ThoughtKind.PromiseBroken, GovernmentRules.BrokenPromiseMood, until);
            ColonyLog.Post(em, kept ? $"Promessa cumprida: {PledgeName(p)}. A vila confia no governo." : $"Promessa quebrada: {PledgeName(p)}.", kept ? MessageKind.Goal : MessageKind.Danger);
        }

        /// <summary>Quem vai à assembleia: adulto da vila, em casa, de pé, sem febre, fora da milícia convocada.</summary>
        public static bool Gathers(EntityManager em, Entity v)
        {
            if (!OfVillage(em, v) || em.HasComponent<Child>(v)) return false;
            if (em.HasComponent<Captive>(v) || em.HasComponent<KnockedOut>(v) || em.HasComponent<OnJourney>(v) || em.HasComponent<Travelling>(v) || em.HasComponent<Away>(v)) return false;
            if (Colds.HasFever(em, v) || Militia.Mustered(em, v)) return false;
            return true;
        }

        // ------------------------------------------------------------------ o que vem de fora

        /// <summary>Um morador morreu (Defense.Die): a Vila segura não se cumpre.</summary>
        public static void OnLoss(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            if (!em.HasComponent<ColonyGovernment>(colony)) return;
            ColonyGovernment g = em.GetComponentData<ColonyGovernment>(colony);
            if (g.Promise != Pledge.Safety || g.PromiseLost) return;
            g.PromiseLost = true;
            em.SetComponentData(colony, g);
        }

        /// <summary>Uma festa foi feita (Spending.HoldFestival).</summary>
        public static void OnFestival(EntityManager em, double now)
        {
            ColonyGovernment g = Of(em);
            g.FestivalAt = now;
            Set(em, g);
        }

        // ------------------------------------------------------------------ o tempo do governo

        /// <summary>
        /// O dia do governo (chamado pelo GovernmentSystem, cerca de uma vez por segundo de jogo):
        /// o fim do decreto e os convocados do Recrutamento, a assembleia (ao meio-dia, adiada com
        /// ataque ou tempos incertos), a promessa, a reeleição, o herdeiro; a feira; os contratos.
        /// </summary>
        public static void Tick(EntityManager em, double now, float dt)
        {
            Entity colony = Colony.Ensure(em);
            TownGovernment kind = Kind(em);
            bool has = em.HasComponent<ColonyGovernment>(colony);
            if (kind == TownGovernment.None && !has) return;
            ColonyGovernment g = Of(em);

            // O decreto.
            if (g.Active != Decree.None && now >= g.DecreeUntil) { EndDecree(em, now, early: false); g = Of(em); }
            if (g.Active == Decree.Recruitment)
            {
                using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Militiaman>(), ComponentType.ReadOnly<Villager>(), ComponentType.Exclude<DecreeCalled>());
                using var all = q.ToEntityArray(Allocator.Temp);
                foreach (Entity v in all) if (Militia.Mustered(em, v)) em.AddComponent<DecreeCalled>(v);
            }

            // O governante de pé; o herdeiro do Reinado.
            int mayor = Mayors.MayorId(em);
            if (mayor != 0 && mayor != g.RulerId) { g.RulerId = mayor; g.NeedsRuler = false; Set(em, g); }
            if (mayor == 0 && g.RulerId != 0 && kind == TownGovernment.Kingdom && Lives.Find(em, g.RulerId) == Entity.Null)
            {
                Heir(em, g.RulerId, now);
                g = Of(em);
            }

            // República: a assembleia, a promessa e a reeleição.
            if (kind == TownGovernment.Republic)
            {
                Assembly(em, now, dt);
                g = Of(em);
                if (g.NextElectionAt > 0 && now >= g.NextElectionAt)
                {
                    g.NextElectionAt += Days(GovernmentRules.ReelectEveryDays);
                    Set(em, g);
                    Elect(em);
                    g = Of(em);
                }
            }
            if (g.Promise != Pledge.None)
            {
                if (g.Promise == Pledge.Safety && !g.PromiseLost && Taken(em)) { g.PromiseLost = true; Set(em, g); }
                if (g.Promise == Pledge.Safety && g.PromiseLost) Resolve(em, kept: false, now);
                else if (g.Promise != Pledge.Safety && Kept(em, g.Promise, g)) Resolve(em, kept: true, now);
                else if (now >= g.PromiseUntil) Resolve(em, kept: g.Promise == Pledge.Safety, now);
            }

            StanceActions.Tick(em, now);
            Contracts.Tick(em, now);
            if (kind == TownGovernment.FrontierCouncil || AnyPostDesk(em)) Cities.KeepPostDesks(em); // H3-3: o posto com mesa despacha no Conselho
        }

        static bool AnyPostDesk(EntityManager em)
        {
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<PostDispatch>());
            return !q.IsEmpty;
        }

        /// <summary>Alguém da vila na mão dos orcs (levado).</summary>
        static bool Taken(EntityManager em)
        {
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Captive>(), ComponentType.ReadOnly<Villager>());
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in all) if (OfVillage(em, v)) return true;
            return false;
        }

        /// <summary>
        /// A assembleia: ao meio-dia marcado (sem ataque e sem tempos incertos; senão, o meio-dia
        /// seguinte), os adultos vão ao estandarte; com a maioria ali por 30 s (ou passadas 2 horas),
        /// ela acaba e as duas promessas ficam esperando a escolha.
        /// </summary>
        static void Assembly(EntityManager em, double now, float dt)
        {
            ColonyGovernment g = Of(em);
            if (!g.AssemblyOn)
            {
                if (g.NextAssemblyAt <= 0 || now < g.NextAssemblyAt) return;
                if (Defense.RaidersAround(em) || now < g.UnrestUntil)
                {
                    g.NextAssemblyAt = NoonOf(now + WorldTime.DayLength);
                    Set(em, g);
                    ColonyLog.Post(em, "A assembleia foi adiada para amanhã ao meio-dia.", MessageKind.Goal);
                    return;
                }
                g.AssemblyOn = true;
                g.AssemblyHeld = 0f;
                g.AssemblyStartedAt = now;
                g.NextAssemblyAt = NoonOf(now + Days(GovernmentRules.AssemblyEveryDays));
                Set(em, g);
                ColonyLog.Post(em, "Assembleia: os adultos se juntam no estandarte.", MessageKind.Goal);
                return;
            }
            // Quantos estão ali.
            if (!em.HasComponent<ColonyBanner>(Colony.Ensure(em))) return;
            int3 banner = em.GetComponentData<ColonyBanner>(Colony.Ensure(em)).Cell;
            int coming = 0, there = 0;
            foreach (Entity v in Folk(em, adultsOnly: true))
            {
                if (!Gathers(em, v)) continue;
                coming++;
                if (math.distance(em.GetComponentData<VillagerBody>(v).Position, VillagerBody.Centre(banner)) <= GovernmentRules.AssemblyReach) there++;
            }
            if (coming > 0 && there * 2 >= coming) g.AssemblyHeld += dt;
            bool done = g.AssemblyHeld >= GovernmentRules.AssemblySeconds
                || now - g.AssemblyStartedAt >= GovernmentRules.AssemblyMostWaitHours / 24.0 * WorldTime.DayLength;
            if (!done) { Set(em, g); return; }
            g.AssemblyOn = false;
            List<Pledge> offer = Offer(em);
            g.OfferA = offer.Count > 0 ? offer[0] : Pledge.None;
            g.OfferB = offer.Count > 1 ? offer[1] : Pledge.None;
            Set(em, g);
            if (g.Promise != Pledge.None || g.OfferA == Pledge.None) return;
            string text = g.OfferB != Pledge.None
                ? $"A assembleia pede: {PledgeName(g.OfferA)} ou {PledgeName(g.OfferB)}. Escolha a promessa (Cidade › Geral)."
                : $"A assembleia pede: {PledgeName(g.OfferA)}. Escolha a promessa (Cidade › Geral).";
            Outposts.Pause(em, text, banner);
        }

        /// <summary>Por que a assembleia está assim (para o painel).</summary>
        public static bool AssemblyGoing(EntityManager em) => Of(em).AssemblyOn;

        /// <summary>
        /// República: vira governante o adulto com mais amigos na vila; empate, a maior soma de laços;
        /// depois, quem mora há mais tempo (o número de morador mais baixo).
        /// </summary>
        public static Entity Elect(EntityManager em)
        {
            Entity best = Entity.Null;
            int bestFriends = -1, bestTies = -1, bestId = int.MaxValue;
            foreach (Entity v in Folk(em, adultsOnly: true))
            {
                if (em.HasComponent<Captive>(v)) continue;
                int friends = Bonds.Friends(em, v).Count;
                int ties = 0;
                if (em.HasBuffer<Bond>(v)) foreach (Bond b in em.GetBuffer<Bond>(v, true)) ties += b.Value;
                int id = em.GetComponentData<Villager>(v).Id;
                bool better = friends > bestFriends || (friends == bestFriends && (ties > bestTies || (ties == bestTies && id < bestId)));
                if (!better) continue;
                best = v;
                bestFriends = friends;
                bestTies = ties;
                bestId = id;
            }
            if (best == Entity.Null) return Entity.Null;
            int was = Mayors.MayorId(em);
            Mayors.Appoint(em, bestId);
            ColonyGovernment g = Of(em);
            g.RulerId = bestId;
            g.NeedsRuler = false;
            Set(em, g);
            string name = em.GetComponentData<Villager>(best).Name.ToString();
            ColonyLog.Post(em, was == bestId ? $"Reeleição: {name} segue no governo ({bestFriends} amigos)." : $"Eleição: {name} é o novo governante ({bestFriends} amigos).", MessageKind.Goal, null, best);
            return best;
        }

        /// <summary>Reinado: o governante morreu. Assume o filho adulto dele; sem filho, o jogador nomeia, com 1 dia de tempos incertos.</summary>
        static void Heir(EntityManager em, int deadId, double now)
        {
            Entity heir = Entity.Null;
            int heirId = int.MaxValue;
            foreach (Entity v in Folk(em, adultsOnly: true))
            {
                if (!em.HasComponent<VillagerLife>(v) || em.HasComponent<Captive>(v)) continue;
                VillagerLife life = em.GetComponentData<VillagerLife>(v);
                if (life.ParentA != deadId && life.ParentB != deadId) continue;
                int id = em.GetComponentData<Villager>(v).Id;
                if (id < heirId) { heir = v; heirId = id; } // o mais velho
            }
            ColonyGovernment g = Of(em);
            if (heir != Entity.Null)
            {
                Mayors.Appoint(em, heirId);
                g.RulerId = heirId;
                g.NeedsRuler = false;
                Set(em, g);
                ColonyLog.Post(em, $"{em.GetComponentData<Villager>(heir).Name} herdou o reino.", MessageKind.Goal, null, heir);
                return;
            }
            g.RulerId = 0;
            g.NeedsRuler = true;
            g.UnrestUntil = math.max(g.UnrestUntil, now + Days(GovernmentRules.HeirUnrestDays));
            Set(em, g);
            MoodAll(em, ThoughtKind.UncertainTimes, GovernmentRules.UnrestMood, now + Days(GovernmentRules.HeirUnrestDays));
            ColonyLog.Post(em, "O rei morreu sem herdeiro: nomeie o novo governante (ficha do morador). Tempos incertos.", MessageKind.Danger);
        }
    }

    /// <summary>H3-3: o dia do governo e das ações de postura, uma vez por segundo de jogo.</summary>
    [UpdateInGroup(typeof(VoxelWorldSystemGroup))]
    [UpdateAfter(typeof(TownRankSystem))]
    public partial class GovernmentSystem : SystemBase
    {
        double _last = -1;

        protected override void OnCreate() => RequireForUpdate<ColonyBanner>();

        protected override void OnUpdate()
        {
            EntityManager em = EntityManager;
            Entity colony = Colony.Ensure(em);
            if (!em.HasComponent<WorldTime>(colony)) return;
            double now = em.GetComponentData<WorldTime>(colony).Seconds;
            if (_last < 0 || now < _last) _last = now;
            if (now - _last < 1.0) return;
            float dt = (float)(now - _last);
            _last = now;
            Governance.Tick(em, now, dt);
        }
    }
}
