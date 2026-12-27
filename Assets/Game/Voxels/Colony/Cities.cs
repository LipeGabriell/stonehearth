using System;
using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>H3-1: o que o prefeito faz com uma decisão livre, escolhido pelo jogador na ficha da cidade.</summary>
    public enum CityDirective : byte
    {
        /// <summary>Crescer: o primeiro sem ofício vira Fazendeiro, os outros ficam Trabalhadores (que constroem); uma casa a mais que o necessário.</summary>
        Grow,
        /// <summary>Produzir: o ofício da oficina sem ninguém; mantém em fila o produto da cidade.</summary>
        Produce,
        /// <summary>Defender: Guarda até 1 a cada 4 moradores; lanças e fundas até uma arma por miliciano.</summary>
        Defend,
        /// <summary>Manter: nada.</summary>
        Keep,
    }

    /// <summary>Os números da cidade satélite e da capital (H3-1).</summary>
    public static class CityRules
    {
        // ------------------------------------------------------------------ a carta
        /// <summary>Moradores para a carta (um número próprio: o teto do posto sobe sem mexer nela).</summary>
        public const int CharterResidents = 6;
        /// <summary>Casas separadas com cama sob teto.</summary>
        public const int CharterHouses = 3;
        /// <summary>Dias de comida no estoque do posto.</summary>
        public const float CharterFoodDays = 5f;
        /// <summary>Oficinas diferentes, cada uma com alguém do ofício morando no posto.</summary>
        public const int CharterWorkshops = 2;
        /// <summary>Viagens de carroça que trouxeram carga do posto para a vila.</summary>
        public const int CharterDeliveries = 10;
        public const float CharterMood = 0.6f;
        /// <summary>Dias desde a fundação (ou desde a retomada).</summary>
        public const float CharterAgeDays = 15f;
        /// <summary>O nível da vila principal: Vila (TownRanks.Names[2]).</summary>
        public const int CharterVillageRank = 2;

        // ------------------------------------------------------------------ a mesa do prefeito

        // ------------------------------------------------------------------ a cidade
        /// <summary>Teto de moradores da cidade. VALOR DE TESTE (22/12; era 12): para jogar com cidades grandes.</summary>
        public const int MostResidents = 40;

        // ------------------------------------------------------------------ o prefeito
        /// <summary>O despacho da manhã vai das 8 às 14; o da tarde, das 14 às 20. Fora disso, nada.</summary>
        public const float MorningHour = 8f, AfternoonHour = 14f, DispatchEndHour = 20f;
        /// <summary>Segundos de jogo na mesa por despacho.</summary>
        public const float DispatchSeconds = 20f;
        /// <summary>Com Mente a partir daqui, 3 decisões por despacho; abaixo, 2.</summary>
        public const int SharpMind = 5;
        public const int SharpDecisions = 3, Decisions = 2;
        /// <summary>Sem prefeito por tanto tempo, assume o adulto de maior Mente.</summary>
        public const double MayorPatience = WorldTime.DayLength;
        /// <summary>Decisões guardadas para a ficha.</summary>
        public const int DecisionsKept = 5;

        // ------------------------------------------------------------------ as decisões
        /// <summary>Comida abaixo de tantos dias: a decisão 3.</summary>
        public const float LowFoodDays = 2f;
        /// <summary>Quanto o prefeito sobe a regra de comida da linha de suprimento (por morador).</summary>
        public const int FoodRuleStep = 5;
        /// <summary>Na diretriz Defender, um Guarda a cada tantos moradores.</summary>
        public const int ResidentsPerGuard = 4;
        /// <summary>O jogador cancelou a obra do lote: o prefeito não replaneja ali por tanto tempo.</summary>
        public const double NoReplanDays = 2;

        // ------------------------------------------------------------------ ligada à capital
        /// <summary>Uma carroça completou a viagem entre a cidade e a capital nos últimos tantos dias.</summary>
        public const double LinkDays = 3;
        /// <summary>A capital soma esta parte da pontuação de cada cidade ligada.</summary>
        public const float ScoreShare = 0.5f;
        /// <summary>Moedas por morador adulto por dia, no cofre da mesa do prefeito.</summary>
        public const int TaxPerAdultDay = 2;
        /// <summary>Desligada, o imposto se acumula até aqui.</summary>
        public const int MostCoffer = 100;

        // ------------------------------------------------------------------ infeliz ou vazia
        public const float UnhappyMood = 0.35f;
        public const int UnhappyDays = 3;
        /// <summary>Menos que tantos moradores por FewDays dias: volta a ser posto.</summary>
        public const int FewResidents = 3, FewDays = 3;

        // ------------------------------------------------------------------ imigração (a regra da vila)
        public const double ImmigrantEvery = WorldTime.DayLength * 1.5;
        public const int FoodPerNewcomer = 2;

        // ------------------------------------------------------------------ lotes
        /// <summary>O lote recusa chão que precise ser cavado ou aterrado mais que isto.</summary>
        public const int LotLevel = 1;
    }

    /// <summary>
    /// H3-1: a cidade, na entidade do posto (o posto com carta). O prefeito (Villager.Id), a
    /// diretriz, o produto, o cofre de imposto, quando a carroça ligou a cidade à capital pela
    /// última vez, os dias de humor baixo e de pouca gente, e o despacho em andamento.
    /// </summary>
    public struct City : IComponentData
    {
        public int MayorId;
        public CityDirective Directive;
        /// <summary>A receita (Recipes.All) marcada como produto da cidade; -1: nenhuma.</summary>
        public int Product;
        /// <summary>Moedas no cofre da mesa do prefeito, e as que vão na carroça agora.</summary>
        public int Coffer, TaxInCart;
        /// <summary>Quando uma carroça da linha chegou a uma das pontas pela última vez.</summary>
        public double LastLink;
        /// <summary>Desde quando a cidade está sem prefeito (0: tem).</summary>
        public double MayorLostAt;
        /// <summary>O último dia contado (imposto, humor, gente).</summary>
        public int DayCounted;
        public byte LowMoodDays, FewDays;
        /// <summary>O último despacho completo (dia × 2 + 0 manhã, 1 tarde) e o que está em andamento.</summary>
        public int LastTurn, Turn;
        public float DispatchProgress;
        /// <summary>Decisões já tomadas no despacho em andamento, e quais linhas da tabela já agiram nele.</summary>
        public byte DecisionsTaken, RowsUsed;
        public double NextImmigrant;
        /// <summary>A milícia que está convocada foi o prefeito quem chamou (ele dispensa).</summary>
        public bool MilitiaByMayor;
        public bool WarnedUnhappy;
        /// <summary>O último despacho quis planejar casa e não havia lote livre.</summary>
        public bool NoLot;
    }

    /// <summary>H3-1: o que a carta pede da história do posto, desde a fundação.</summary>
    public struct PostRecord : IComponentData
    {
        /// <summary>Fundação, ou a retomada (a idade para a carta conta daqui).</summary>
        public double FoundedAt;
        /// <summary>Viagens de carroça que trouxeram carga do posto para a vila.</summary>
        public int Deliveries;
        /// <summary>Quando a carroça chegou a uma das pontas pela última vez.</summary>
        public double LastTrip;
    }

    /// <summary>H3-1: quem estava no grupo que ergueu o posto (a marca Fundador, se ele virar cidade).</summary>
    [InternalBufferCapacity(6)]
    public struct PostFounderId : IBufferElementData
    {
        public int Id;
    }

    /// <summary>H3-1: as últimas decisões do prefeito, para a ficha.</summary>
    [InternalBufferCapacity(CityRules.DecisionsKept)]
    public struct CityDecision : IBufferElementData
    {
        public int Day;
        public float Hour;
        public FixedString128Bytes Text;
    }

    /// <summary>H3-1: no prefeito de uma cidade (a cidade é o posto).</summary>
    public struct MayorOf : IComponentData
    {
        public Entity Post;
    }

    /// <summary>
    /// H3-1: um lote, zona marcada pelo jogador na área de uma cidade: a planta (pelo nome, entre as
    /// salvas) e a direção. O prefeito só constrói casa em lote, e só a planta do lote.
    /// </summary>
    public struct CityLot : IComponentData
    {
        /// <summary>Onde fica o primeiro canto da planta (o pé, sobre o chão).</summary>
        public int3 At;
        public byte Quarters;
        /// <summary>O retângulo que a planta ocupa (x e z; y é o do pé).</summary>
        public int3 Min, Max;
        public FixedString128Bytes Blueprint;
        /// <summary>O jogador cancelou a obra: o prefeito não replaneja até aqui.</summary>
        public double NoReplanUntil;
        /// <summary>A planta foi apagada do disco (e o aviso já foi dado).</summary>
        public bool Missing, Warned;
        /// <summary>H3-3 · Conselho de Fronteira: o lote guarda a planta de uma oficina (não de casa).</summary>
        public bool Workshop;
    }

    /// <summary>
    /// H3-3 · Conselho de Fronteira: o posto (sem carta) com mesa do prefeito também despacha, as
    /// decisões 1 a 5 de H3-1, sem diretriz. O estado do despacho é o mesmo da cidade, guardado à
    /// parte para o posto não virar cidade (IsCity olha só o componente City).
    /// </summary>
    public struct PostDispatch : IComponentData
    {
        public City State;
    }

    /// <summary>H3-1: as obras que o prefeito planejou num lote (uma por cômodo da planta).</summary>
    [InternalBufferCapacity(2)]
    public struct CityLotSite : IBufferElementData
    {
        public Entity Site;
        /// <summary>O canto do cômodo: liga a obra de novo depois de carregar o save.</summary>
        public int3 Corner;
    }

    /// <summary>
    /// A cidade satélite e a capital (H3-1): a carta, o prefeito, a diretriz, os lotes, a ligação
    /// com a capital, o imposto. O despacho do prefeito anda pelas mãos dele (VillagerCity), e o
    /// dia da cidade em <see cref="CitySystem"/>.
    /// </summary>
    public static class Cities
    {
        // ------------------------------------------------------------------ consultas

        public static bool IsCity(EntityManager em, Entity post) => post != Entity.Null && em.Exists(post) && em.HasComponent<City>(post);

        public static bool IsCityPlace(EntityManager em, Entity place) =>
            place != Entity.Null && em.Exists(place) && em.HasComponent<Settlement>(place) && em.GetComponentData<Settlement>(place).Kind == SettlementKind.City;

        public static int MostResidents(EntityManager em, Entity post) => IsCity(em, post) ? CityRules.MostResidents : OutpostRules.MostResidents;

        public static City Get(EntityManager em, Entity post) =>
            IsCity(em, post) ? em.GetComponentData<City>(post) : PostDesk(em, post) ? em.GetComponentData<PostDispatch>(post).State : default;

        static void Set(EntityManager em, Entity post, in City c)
        {
            if (IsCity(em, post)) em.SetComponentData(post, c);
            else if (PostDesk(em, post)) em.SetComponentData(post, new PostDispatch { State = c }); // H3-3
        }

        /// <summary>O prefeito grava o despacho (cidade, ou posto que despacha no Conselho).</summary>
        internal static void Put(EntityManager em, Entity post, in City c) => Set(em, post, c);

        /// <summary>H3-3: o posto (sem carta) que despacha no Conselho de Fronteira.</summary>
        public static bool PostDesk(EntityManager em, Entity post) =>
            post != Entity.Null && em.Exists(post) && !em.HasComponent<City>(post) && em.HasComponent<PostDispatch>(post);

        /// <summary>Despacha: a cidade, ou (H3-3) o posto com mesa no Conselho.</summary>
        public static bool Dispatches(EntityManager em, Entity post) => IsCity(em, post) || PostDesk(em, post);

        /// <summary>
        /// H3-3: no Conselho de Fronteira, todo posto fundado (sem carta) com a mesa do prefeito pronta
        /// despacha; o prefeito dele é o adulto de maior Mente que mora lá (leitura: a especificação não
        /// diz quem). Fora do Conselho, ou sem mesa, deixa de despachar.
        /// </summary>
        public static void KeepPostDesks(EntityManager em)
        {
            bool council = Governance.Kind(em) == TownGovernment.FrontierCouncil;
            bool changed = false;
            foreach (Entity post in Outposts.All(em))
            {
                if (IsCity(em, post)) continue;
                Outpost p = em.GetComponentData<Outpost>(post);
                bool desk = council && p.Phase == OutpostPhase.Founded && DeskUsable(em, Desk(em, p.Place));
                if (!desk)
                {
                    if (em.HasComponent<PostDispatch>(post)) { em.RemoveComponent<PostDispatch>(post); changed = true; }
                    continue;
                }
                City c = em.HasComponent<PostDispatch>(post) ? em.GetComponentData<PostDispatch>(post).State : new City { Directive = CityDirective.Keep, Product = -1 };
                bool here = false;
                Entity best = Entity.Null;
                int bestMind = int.MinValue;
                foreach (Entity v in Outposts.Residents(em, post))
                {
                    if (em.HasComponent<Child>(v) || em.HasComponent<Captive>(v)) continue;
                    Villager who = em.GetComponentData<Villager>(v);
                    if (who.Retired || who.IsTrader) continue;
                    if (who.Id == c.MayorId) here = true;
                    if (who.Stats.Mind > bestMind || (who.Stats.Mind == bestMind && who.Id < em.GetComponentData<Villager>(best).Id)) { best = v; bestMind = who.Stats.Mind; }
                }
                if (!here) c.MayorId = best == Entity.Null ? 0 : em.GetComponentData<Villager>(best).Id;
                if (!em.HasComponent<PostDispatch>(post)) { em.AddComponentData(post, new PostDispatch { State = c }); changed = true; }
                else
                {
                    changed |= em.GetComponentData<PostDispatch>(post).State.MayorId != c.MayorId;
                    em.SetComponentData(post, new PostDispatch { State = c });
                }
            }
            if (changed) SyncTags(em);
        }

        public static PostRecord Record(EntityManager em, Entity post) =>
            post != Entity.Null && em.Exists(post) && em.HasComponent<PostRecord>(post) ? em.GetComponentData<PostRecord>(post) : default;

        static void SetRecord(EntityManager em, Entity post, in PostRecord r)
        {
            if (em.HasComponent<PostRecord>(post)) em.SetComponentData(post, r);
            else em.AddComponentData(post, r);
        }

        static double Now(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            return em.HasComponent<WorldTime>(colony) ? em.GetComponentData<WorldTime>(colony).Seconds : 0;
        }

        static WorldTime Time(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            return em.HasComponent<WorldTime>(colony) ? em.GetComponentData<WorldTime>(colony) : default;
        }

        /// <summary>Os postos com carta (cidades), em ordem fixa.</summary>
        public static List<Entity> All(EntityManager em)
        {
            var list = new List<Entity>();
            foreach (Entity e in Outposts.All(em)) if (em.HasComponent<City>(e)) list.Add(e);
            return list;
        }

        /// <summary>Os assentamentos que são cidade agora (tipo City).</summary>
        public static HashSet<Entity> CityPlaces(EntityManager em)
        {
            var set = new HashSet<Entity>();
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Settlement>());
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all) if (em.GetComponentData<Settlement>(e).Kind == SettlementKind.City) set.Add(e);
            return set;
        }

        static bool Adult(EntityManager em, Entity v) =>
            em.Exists(v) && em.HasComponent<Villager>(v) && !em.HasComponent<Child>(v) && !em.GetComponentData<Villager>(v).IsTrader;

        public static List<Entity> Adults(EntityManager em, Entity post)
        {
            var list = new List<Entity>();
            foreach (Entity v in Outposts.Residents(em, post)) if (Adult(em, v)) list.Add(v);
            return list;
        }

        public static float Mood(EntityManager em, List<Entity> people)
        {
            if (people.Count == 0) return 0f;
            float sum = 0f;
            foreach (Entity v in people) sum += em.GetComponentData<VillagerNeeds>(v).Mood;
            return sum / people.Count;
        }

        // ------------------------------------------------------------------ a história do posto

        /// <summary>O posto foi fundado (o marco erguido): a idade conta daqui; guarda quem o ergueu.</summary>
        public static void OnPostFounded(EntityManager em, Entity post, IReadOnlyList<Entity> founders)
        {
            if (post == Entity.Null || !em.Exists(post)) return;
            SetRecord(em, post, new PostRecord { FoundedAt = Now(em) });
            DynamicBuffer<PostFounderId> ids = em.HasBuffer<PostFounderId>(post) ? em.GetBuffer<PostFounderId>(post) : em.AddBuffer<PostFounderId>(post);
            ids.Clear();
            if (founders == null) return;
            foreach (Entity v in founders)
                if (em.Exists(v) && em.HasComponent<Villager>(v)) em.GetBuffer<PostFounderId>(post).Add(new PostFounderId { Id = em.GetComponentData<Villager>(v).Id });
        }

        /// <summary>Retomado dos orcs (H2-4): a idade para a carta volta a contar.</summary>
        public static void OnRetaken(EntityManager em, Entity post, double now)
        {
            PostRecord r = Record(em, post);
            r.FoundedAt = now;
            SetRecord(em, post, r);
        }

        /// <summary>A carroça da linha chegou a uma ponta: conta a entrega (carga do posto na vila),
        /// liga a cidade à capital e, na vila, o imposto que ela leva entra no tesouro.</summary>
        public static void OnCartArrived(EntityManager em, Entity post, bool atVillage, int cargo, double now)
        {
            if (post == Entity.Null || !em.Exists(post)) return;
            PostRecord r = Record(em, post);
            r.LastTrip = now;
            if (atVillage && cargo > 0) r.Deliveries++;
            SetRecord(em, post, r);
            if (!IsCity(em, post)) return;
            City c = Get(em, post);
            c.LastLink = now;
            if (atVillage && c.TaxInCart > 0)
            {
                Entity colony = Colony.Ensure(em);
                if (em.HasComponent<Treasury>(colony))
                {
                    Treasury money = em.GetComponentData<Treasury>(colony);
                    money.Coins += c.TaxInCart;
                    em.SetComponentData(colony, money);
                }
                ColonyLog.Post(em, $"O imposto de {Outposts.Name(em, post)} chegou à capital: +{c.TaxInCart} moedas.", MessageKind.Trade);
                c.TaxInCart = 0;
            }
            Set(em, post, c);
        }

        /// <summary>A carroça sai da cidade para a capital: o cofre vai junto com a carga.</summary>
        public static void LoadTax(EntityManager em, Entity post)
        {
            if (!IsCity(em, post)) return;
            City c = Get(em, post);
            if (c.Coffer <= 0) return;
            c.TaxInCart += c.Coffer;
            c.Coffer = 0;
            Set(em, post, c);
        }

        /// <summary>EXTRA-4: a carroça que levava o imposto foi chamada de volta: ele volta para o cofre da cidade.</summary>
        public static void TaxBack(EntityManager em, Entity post)
        {
            if (!IsCity(em, post)) return;
            City c = Get(em, post);
            c.Coffer += c.TaxInCart;
            c.TaxInCart = 0;
            Set(em, post, c);
        }

        /// <summary>Os orcs saquearam a carroça da linha (H2-3): o imposto que ela levava some.</summary>
        public static void LoseTax(EntityManager em, Entity post)
        {
            if (!IsCity(em, post)) return;
            City c = Get(em, post);
            if (c.TaxInCart <= 0) return;
            ColonyLog.Post(em, $"Os orcs levaram o imposto de {Outposts.Name(em, post)} ({c.TaxInCart} moedas).", MessageKind.Danger);
            c.TaxInCart = 0;
            Set(em, post, c);
        }

        // ------------------------------------------------------------------ a carta

        public struct Requirement
        {
            public string Label, Have;
            public bool Ok;
        }

        /// <summary>O que a carta pede, um por linha, com o que o posto tem.</summary>
        public static List<Requirement> Requirements(EntityManager em, Entity post)
        {
            var list = new List<Requirement>();
            Outpost p = em.GetComponentData<Outpost>(post);
            Entity place = p.Place;
            var map = new SettlementMap();
            map.Refresh(em);
            List<Entity> residents = Outposts.Residents(em, post);
            void Add(string label, bool ok, string have) => list.Add(new Requirement { Label = label, Ok = ok, Have = have });

            Add("Moradores", residents.Count >= CityRules.CharterResidents, $"{residents.Count}/{CityRules.CharterResidents}");

            Houses(em, place, map, out int beds, out int houses);
            Add("Casas", beds >= residents.Count && residents.Count > 0 && houses >= CityRules.CharterHouses,
                $"camas sob teto {beds}/{residents.Count} · casas {houses}/{CityRules.CharterHouses}");

            bool grows = Grows(em, place, map);
            float days = Outposts.FoodDays(em, post);
            Add("Comida própria", grows && days >= CityRules.CharterFoodDays,
                (grows ? "lavoura ou cercado" : "sem lavoura nem cercado") + $" · {days:0.#}/{CityRules.CharterFoodDays:0} dias");

            int shops = Workshops(em, place, map, residents);
            Add("Trabalho", shops >= CityRules.CharterWorkshops, $"oficinas com ofício {shops}/{CityRules.CharterWorkshops}");

            PostRecord r = Record(em, post);
            Add("Entregas", r.Deliveries >= CityRules.CharterDeliveries, $"{r.Deliveries}/{CityRules.CharterDeliveries} viagens");

            float mood = Mood(em, residents);
            Add("Ânimo médio", residents.Count > 0 && mood >= CityRules.CharterMood, $"{mood:0.00}/{CityRules.CharterMood:0.0}");

            float age = r.FoundedAt <= 0 && !em.HasComponent<PostRecord>(post) ? 0f : (float)((Now(em) - r.FoundedAt) / WorldTime.DayLength);
            float charterDays = TownPaths.CharterAgeDays(em); // H3-3: 10 dias com Expansão
            bool old = p.Phase == OutpostPhase.Founded && age >= charterDays;
            Add("Idade", old, p.Phase == OutpostPhase.Founded ? $"{math.floor(age):0}/{charterDays:0} dias" : "tomado");

            string seat = SeatProblem(em, place, map);
            Add("Sede", seat == null, seat ?? "mesa do prefeito sob teto");

            int rank = TownRanks.Of(em).Rank;
            Add("Vila principal", rank >= CityRules.CharterVillageRank,
                $"{TownRanks.Names[math.clamp(rank, 0, TownRanks.Top)]}/{TownRanks.Names[CityRules.CharterVillageRank]}");
            return list;
        }

        /// <summary>Por que a carta não pode ser concedida agora (null: pode).</summary>
        public static string CharterBlocked(EntityManager em, Entity post)
        {
            if (post == Entity.Null || !em.Exists(post) || !em.HasComponent<Outpost>(post)) return "não é um posto";
            if (IsCity(em, post)) return "já é cidade";
            Outpost p = em.GetComponentData<Outpost>(post);
            if (p.Phase != OutpostPhase.Founded || p.Place == Entity.Null) return "o posto não está de pé";
            foreach (Requirement r in Requirements(em, post))
                if (!r.Ok) return $"falta: {r.Label.ToLowerInvariant()} ({r.Have})";
            return null;
        }

        /// <summary>Camas sob teto na área e em quantos cômodos fechados diferentes elas estão.</summary>
        public static void Houses(EntityManager em, Entity place, SettlementMap map, out int beds, out int houses)
        {
            beds = 0;
            houses = 0;
            if (place == Entity.Null) return;
            VoxelReader reader = VoxelReader.Create(em);
            var rooms = new HashSet<int3>();
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<MechanicalPart>());
            using var parts = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in parts)
            {
                MechanicalPart part = em.GetComponentData<MechanicalPart>(e);
                if (part.Kind != PartKind.Bed || !MechanicsSystem.IsBuilt(em, e) || map.Of(part.Anchor) != place) continue;
                if (!Rooms.Find(em, ref reader, part.Anchor, out RoomInfo info) || !info.Enclosed) continue;
                beds++;
                rooms.Add(info.Key);
            }
            houses = rooms.Count;
        }

        /// <summary>Lavoura plantada ou cercado com bicho na área.</summary>
        static bool Grows(EntityManager em, Entity place, SettlementMap map)
        {
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<Field>()))
            using (var fields = q.ToComponentDataArray<Field>(Allocator.Temp))
                foreach (Field f in fields) if (f.Crop != Crop.Fallow && map.Of(f.Min) == place) return true;
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<Pen>()))
            using (var pens = q.ToEntityArray(Allocator.Temp))
                foreach (Entity pen in pens)
                    if (map.Of(em.GetComponentData<Pen>(pen).Min) == place && Pens.Count(em, pen) > 0) return true;
            return false;
        }

        /// <summary>Os ofícios que trabalham em cada tipo de oficina (pelas receitas).</summary>
        static Dictionary<PartKind, List<Profession>> _trades;

        public static List<Profession> TradesAt(PartKind station)
        {
            if (_trades == null)
            {
                _trades = new Dictionary<PartKind, List<Profession>>();
                foreach (RecipeDef r in Recipes.All)
                {
                    if (!_trades.TryGetValue(r.Station, out List<Profession> list)) _trades[r.Station] = list = new List<Profession>();
                    if (!list.Contains(r.Profession)) list.Add(r.Profession);
                }
            }
            return _trades.TryGetValue(station, out List<Profession> found) ? found : new List<Profession>();
        }

        /// <summary>As oficinas prontas da área, um tipo por vez (na ordem de PartKind).</summary>
        public static List<PartKind> Stations(EntityManager em, Entity place, SettlementMap map)
        {
            var kinds = new List<PartKind>();
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<MechanicalPart>());
            using var parts = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in parts)
            {
                MechanicalPart part = em.GetComponentData<MechanicalPart>(e);
                if (!Recipes.IsStation(part.Kind) || kinds.Contains(part.Kind) || !MechanicsSystem.IsBuilt(em, e) || map.Of(part.Anchor) != place) continue;
                kinds.Add(part.Kind);
            }
            kinds.Sort();
            return kinds;
        }

        /// <summary>Tipos de oficina na área com alguém do ofício morando lá.</summary>
        static int Workshops(EntityManager em, Entity place, SettlementMap map, List<Entity> residents)
        {
            int n = 0;
            foreach (PartKind kind in Stations(em, place, map))
            {
                List<Profession> trades = TradesAt(kind);
                foreach (Entity v in residents)
                    if (trades.Contains(em.GetComponentData<Villager>(v).Profession)) { n++; break; }
            }
            return n;
        }

        /// <summary>A mesa do prefeito da área (pronta ou não), ou Null.</summary>
        public static Entity Desk(EntityManager em, Entity place, SettlementMap map = null)
        {
            if (place == Entity.Null) return Entity.Null;
            if (map == null) { map = new SettlementMap(); map.Refresh(em); }
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<MechanicalPart>());
            using var parts = q.ToEntityArray(Allocator.Temp);
            Entity found = Entity.Null;
            foreach (Entity e in parts)
            {
                MechanicalPart part = em.GetComponentData<MechanicalPart>(e);
                if (part.Kind != PartKind.MayorDesk || map.Of(part.Anchor) != place) continue;
                if (MechanicsSystem.IsBuilt(em, e)) return e;
                found = e;
            }
            return found;
        }

        /// <summary>Já há uma mesa do prefeito no assentamento deste ponto (uma por assentamento)?</summary>
        public static bool DeskTaken(EntityManager em, int3 at)
        {
            var map = new SettlementMap();
            map.Refresh(em);
            return Desk(em, map.Of(at), map) != Entity.Null;
        }

        /// <summary>O que falta na sede (null: a mesa está pronta num cômodo com teto que não é casa de ninguém).</summary>
        public static string SeatProblem(EntityManager em, Entity place, SettlementMap map)
        {
            Entity desk = Desk(em, place, map);
            if (desk == Entity.Null) return "falta a mesa do prefeito";
            if (!MechanicsSystem.IsBuilt(em, desk)) return em.HasComponent<Broken>(desk) ? "mesa quebrada" : "mesa por montar";
            VoxelReader reader = VoxelReader.Create(em);
            int3 at = em.GetComponentData<MechanicalPart>(desk).Anchor;
            if (!Rooms.Find(em, ref reader, at, out RoomInfo room) || !room.Enclosed) return "mesa fora de cômodo com teto";
            if (room.Beds > 0) return "mesa em casa de alguém";
            return null;
        }

        /// <summary>Por que este morador não pode ser o prefeito (null: pode).</summary>
        public static string MayorBlocked(EntityManager em, Entity post, Entity v)
        {
            if (!Adult(em, v)) return "só um adulto";
            if (!Outposts.Residents(em, post).Contains(v)) return "não mora lá";
            if (em.HasComponent<Captive>(v)) return "levado pelos orcs";
            return null;
        }

        /// <summary>Conceder carta: o posto vira cidade, com este morador de prefeito.</summary>
        public static bool Grant(EntityManager em, Entity post, Entity mayor, out string why)
        {
            why = CharterBlocked(em, post);
            if (why != null) return false;
            why = MayorBlocked(em, post, mayor);
            if (why != null) return false;
            Charter(em, post, mayor);
            return true;
        }

        /// <summary>A carta sem conferir os requisitos: só para testes (no jogo, Grant).</summary>
        public static void CharterForTests(EntityManager em, Entity post, Entity mayor) => Charter(em, post, mayor);

        static void Charter(EntityManager em, Entity post, Entity mayor)
        {
            Outpost p = em.GetComponentData<Outpost>(post);
            double now = Now(em);
            Settlements.SetCity(em, p.Place, true);
            em.AddComponentData(post, new City
            {
                MayorId = em.GetComponentData<Villager>(mayor).Id, Directive = CityDirective.Keep, Product = -1,
                LastLink = Record(em, post).LastTrip, LastTurn = -1, Turn = -1,
                DayCounted = (int)math.floor(now / WorldTime.DayLength), NextImmigrant = now + CityRules.ImmigrantEvery,
            });
            if (!em.HasBuffer<CityDecision>(post)) em.AddBuffer<CityDecision>(post);
            // H3-4: quem ergueu o posto ganha a marca Fundador.
            var founders = new List<Entity>();
            if (em.HasBuffer<PostFounderId>(post))
            {
                var ids = new HashSet<int>();
                foreach (PostFounderId f in em.GetBuffer<PostFounderId>(post, true)) ids.Add(f.Id);
                using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Villager>());
                using var all = q.ToEntityArray(Allocator.Temp);
                foreach (Entity v in all) if (ids.Contains(em.GetComponentData<Villager>(v).Id)) founders.Add(v);
            }
            Marks.OnCityFounded(em, founders);
            SyncTags(em);
            ColonyLog.Post(em, $"{Outposts.Name(em, post)} recebeu a carta: agora é uma cidade, com {em.GetComponentData<Villager>(mayor).Name} de prefeito.",
                MessageKind.Goal, p.Site);
        }

        /// <summary>O que a ficha diz da casa que o prefeito não planejou (null: nada).</summary>
        public static string LotProblem(EntityManager em, Entity post) => Get(em, post).NoLot ? "sem lote para casa" : null;

        /// <summary>A cidade volta a ser posto (pouca gente, ou abandonada): a mesa e os lotes ficam.</summary>
        public static void Revoke(EntityManager em, Entity post, bool tell = true)
        {
            if (!IsCity(em, post)) return;
            Outpost p = em.GetComponentData<Outpost>(post);
            City c = Get(em, post);
            if (c.MilitiaByMayor && p.Place != Entity.Null && em.Exists(p.Place) && em.HasComponent<MilitiaCall>(p.Place)) Militia.Dismiss(em, p.Place);
            em.RemoveComponent<City>(post);
            if (em.HasBuffer<CityDecision>(post)) em.RemoveComponent<CityDecision>(post);
            if (p.Place != Entity.Null && em.Exists(p.Place) && em.HasComponent<Settlement>(p.Place)
                && em.GetComponentData<Settlement>(p.Place).Kind == SettlementKind.City) Settlements.SetCity(em, p.Place, false);
            SyncTags(em);
            if (tell) Outposts.Pause(em, $"{Outposts.Name(em, post)} ficou com menos de {CityRules.FewResidents} moradores e voltou a ser posto. A carta pode ser concedida de novo.", p.Site);
        }

        // ------------------------------------------------------------------ o prefeito

        /// <summary>O prefeito, se ainda mora na cidade e está nela (não levado pelos orcs).</summary>
        public static Entity Mayor(EntityManager em, Entity post)
        {
            City c = Get(em, post);
            if (c.MayorId == 0) return Entity.Null;
            foreach (Entity v in Outposts.Residents(em, post))
                if (em.GetComponentData<Villager>(v).Id == c.MayorId && !em.HasComponent<Captive>(v)) return v;
            return Entity.Null;
        }

        /// <summary>Trocar o prefeito (o jogador, quando quiser).</summary>
        public static bool SetMayor(EntityManager em, Entity post, Entity v, out string why)
        {
            why = IsCity(em, post) ? MayorBlocked(em, post, v) : "não é cidade";
            if (why != null) return false;
            City c = Get(em, post);
            c.MayorId = em.GetComponentData<Villager>(v).Id;
            c.MayorLostAt = 0;
            Set(em, post, c);
            SyncTags(em);
            ColonyLog.Post(em, $"{em.GetComponentData<Villager>(v).Name} é o prefeito de {Outposts.Name(em, post)}.", MessageKind.Villager, null, v);
            return true;
        }

        public static void SetDirective(EntityManager em, Entity post, CityDirective d)
        {
            if (!IsCity(em, post)) return;
            City c = Get(em, post);
            c.Directive = d;
            Set(em, post, c);
        }

        /// <summary>O produto da cidade (uma receita; -1 tira).</summary>
        public static void SetProduct(EntityManager em, Entity post, int recipe)
        {
            if (!IsCity(em, post)) return;
            City c = Get(em, post);
            c.Product = recipe >= 0 && recipe < Recipes.All.Length ? recipe : -1;
            Set(em, post, c);
        }

        /// <summary>Põe a marca de prefeito em quem é, e tira de quem deixou de ser.</summary>
        public static void SyncTags(EntityManager em)
        {
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<MayorOf>(), ComponentType.ReadOnly<Villager>()))
            using (var tagged = q.ToEntityArray(Allocator.Temp))
                foreach (Entity v in tagged)
                {
                    Entity post = em.GetComponentData<MayorOf>(v).Post;
                    if (!Dispatches(em, post) || Get(em, post).MayorId != em.GetComponentData<Villager>(v).Id) em.RemoveComponent<MayorOf>(v);
                }
            var dispatching = All(em);
            foreach (Entity post in Outposts.All(em)) if (PostDesk(em, post)) dispatching.Add(post); // H3-3
            foreach (Entity post in dispatching)
            {
                Entity mayor = Mayor(em, post);
                if (mayor == Entity.Null) continue;
                if (!em.HasComponent<MayorOf>(mayor)) em.AddComponentData(mayor, new MayorOf { Post = post });
                else em.SetComponentData(mayor, new MayorOf { Post = post });
            }
        }

        /// <summary>O turno de despacho de agora (dia × 2, mais 1 à tarde); -1 fora das horas.</summary>
        public static int Turn(in WorldTime t)
        {
            float h = t.Hour;
            if (h >= CityRules.MorningHour && h < CityRules.AfternoonHour) return t.Day * 2;
            if (h >= CityRules.AfternoonHour && h < CityRules.DispatchEndHour) return t.Day * 2 + 1;
            return -1;
        }

        /// <summary>Decisões por despacho: pela Mente do prefeito, mais a do Fundador (H3-4), mais a do Conselho de Fronteira (H3-3).</summary>
        public static int MostDecisions(EntityManager em, Entity post, Entity mayor)
        {
            if (mayor == Entity.Null) return 0;
            Villager who = em.GetComponentData<Villager>(mayor);
            int n = who.Stats.Mind >= CityRules.SharpMind ? CityRules.SharpDecisions : CityRules.Decisions;
            if (Governance.Kind(em) == TownGovernment.FrontierCouncil) n += GovernmentRules.CouncilDecisions;
            if (em.HasBuffer<PostFounderId>(post))
                foreach (PostFounderId f in em.GetBuffer<PostFounderId>(post, true))
                    if (f.Id == who.Id) return n + Marks.FounderMayorDecisions(who);
            return n;
        }

        /// <summary>A mesa serve para despachar (pronta, não quebrada).</summary>
        public static bool DeskUsable(EntityManager em, Entity desk) =>
            desk != Entity.Null && em.Exists(desk) && em.HasComponent<MechanicalPart>(desk) && MechanicsSystem.IsBuilt(em, desk);

        /// <summary>Por que o prefeito não despacha agora (null: despacha, ou é só esperar a hora).</summary>
        public static string DispatchProblem(EntityManager em, Entity post)
        {
            if (!Dispatches(em, post)) return "não é cidade";
            Outpost p = em.GetComponentData<Outpost>(post);
            if (p.Phase != OutpostPhase.Founded) return "cidade tomada";
            Entity mayor = Mayor(em, post);
            if (mayor == Entity.Null) return "sem prefeito";
            if (Militia.Mustered(em, mayor)) return "prefeito convocado na milícia";
            if (Colds.HasFever(em, mayor)) return "prefeito doente de cama";
            if (em.HasComponent<OnJourney>(mayor)) return "prefeito em viagem";
            Entity desk = Desk(em, p.Place);
            if (desk == Entity.Null) return "falta a mesa do prefeito";
            if (!DeskUsable(em, desk)) return em.HasComponent<Broken>(desk) ? "mesa do prefeito quebrada" : "mesa do prefeito por montar";
            return null;
        }

        /// <summary>Hora de despachar para este prefeito: o turno ainda não foi feito, e a mesa serve.</summary>
        public static bool DispatchDue(EntityManager em, Entity post, in WorldTime t, out Entity desk)
        {
            desk = Entity.Null;
            if (!Dispatches(em, post)) return false;
            Outpost p = em.GetComponentData<Outpost>(post);
            if (p.Phase != OutpostPhase.Founded) return false;
            int turn = Turn(t);
            if (turn < 0 || turn <= Get(em, post).LastTurn) return false;
            desk = Desk(em, p.Place);
            return DeskUsable(em, desk);
        }

        /// <summary>
        /// O prefeito à mesa por dt segundos: as decisões saem ao longo dos 20 s (a última no fim), e
        /// o turno fica feito. As decisões já tomadas ficam contadas (salvar no meio retoma daí).
        /// True quando o despacho acabou.
        /// </summary>
        public static bool Advance(EntityManager em, Entity post, Entity mayor, float dt, in WorldTime t)
        {
            if (!Dispatches(em, post)) return true;
            int turn = Turn(t);
            City c = Get(em, post);
            if (turn < 0 || turn <= c.LastTurn) return true;
            if (c.Turn != turn)
            {
                c.Turn = turn;
                c.DispatchProgress = 0f;
                c.DecisionsTaken = 0;
                c.RowsUsed = 0;
            }
            c.DispatchProgress += dt;
            Set(em, post, c);
            int most = math.max(1, MostDecisions(em, post, mayor));
            while (c.DecisionsTaken < most && c.DispatchProgress >= CityRules.DispatchSeconds * (c.DecisionsTaken + 1) / most)
            {
                CityMayor.Decide(em, post, t.Seconds);
                c = Get(em, post);
                c.DecisionsTaken++;
                Set(em, post, c);
            }
            if (c.DispatchProgress < CityRules.DispatchSeconds) return false;
            c.LastTurn = turn;
            c.DispatchProgress = 0f;
            c.DecisionsTaken = 0;
            c.RowsUsed = 0;
            Set(em, post, c);
            return true;
        }

        /// <summary>Uma linha nas últimas decisões do prefeito (as 5 mais novas ficam).</summary>
        public static void Note(EntityManager em, Entity post, string text)
        {
            if (!em.HasBuffer<CityDecision>(post)) em.AddBuffer<CityDecision>(post);
            WorldTime t = Time(em);
            var d = new CityDecision { Day = t.Day, Hour = t.Hour };
            d.Text.CopyFromTruncated(text);
            DynamicBuffer<CityDecision> list = em.GetBuffer<CityDecision>(post);
            list.Add(d);
            while (list.Length > CityRules.DecisionsKept) list.RemoveAt(0);
        }

        // ------------------------------------------------------------------ ligada à capital

        /// <summary>Ligada: com prefeito, não tomada, e uma carroça fez a viagem com a capital nos últimos 3 dias.</summary>
        public static bool Linked(EntityManager em, Entity post, double now, out string why)
        {
            why = null;
            if (!IsCity(em, post)) { why = "não é cidade"; return false; }
            Outpost p = em.GetComponentData<Outpost>(post);
            if (p.Phase != OutpostPhase.Founded) { why = "tomada pelos orcs"; return false; }
            City c = Get(em, post);
            if (c.MayorId == 0 || c.MayorLostAt > 0) { why = "sem prefeito"; return false; }
            if (c.LastLink <= 0) { why = "nenhuma carroça fez a viagem"; return false; }
            double days = (now - c.LastLink) / WorldTime.DayLength;
            if (days > CityRules.LinkDays) { why = $"sem carroça há {math.floor(days):0} dias"; return false; }
            return true;
        }

        public static int LinkedCount(EntityManager em)
        {
            double now = Now(em);
            int n = 0;
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<City>());
            if (q.IsEmpty) return 0;
            foreach (Entity post in All(em)) if (Linked(em, post, now, out _)) n++;
            return n;
        }

        /// <summary>O nome da vila principal na tela: "Capital" com a primeira cidade ligada.</summary>
        public static bool IsCapital(EntityManager em) => LinkedCount(em) > 0;

        /// <summary>Os pontos que cada cidade ligada soma à capital (metade dos dela).</summary>
        public static int Share(EntityManager em, Entity post)
        {
            if (!Linked(em, post, Now(em), out _)) return 0;
            return (int)math.floor(TownScore.OfPlace(em, em.GetComponentData<Outpost>(post).Place).Total * CityRules.ScoreShare);
        }

        /// <summary>O imposto do dia: 2 moedas por adulto; desligada, o cofre para em 100.</summary>
        public static void Tax(EntityManager em, Entity post, double now)
        {
            City c = Get(em, post);
            int perAdult = Governance.Kind(em) == TownGovernment.FrontierCouncil ? GovernmentRules.CouncilTaxPerAdultDay : CityRules.TaxPerAdultDay; // H3-3
            int coins = Adults(em, post).Count * perAdult;
            c.Coffer = Linked(em, post, now, out _) ? c.Coffer + coins : math.min(CityRules.MostCoffer, c.Coffer + coins);
            Set(em, post, c);
        }

        // ------------------------------------------------------------------ lotes

        public static Blueprint FindBlueprint(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            foreach ((string _, Blueprint bp) in Blueprints.List()) if (bp.name == name) return bp;
            return null;
        }

        /// <summary>O retângulo (x, z) que a planta ocupa posta ali.</summary>
        static void Footprint(List<RoomSpec> rooms, out int3 min, out int3 max)
        {
            min = new int3(int.MaxValue);
            max = new int3(int.MinValue);
            foreach (RoomSpec r in rooms)
            {
                min = math.min(min, r.Corner);
                max = math.max(max, r.Corner + new int3(r.Size.x - 1, 0, r.Size.y - 1));
            }
        }

        static bool Overlap(int3 aMin, int3 aMax, int3 bMin, int3 bMax) =>
            aMin.x <= bMax.x && bMin.x <= aMax.x && aMin.z <= bMax.z && bMin.z <= aMax.z;

        /// <summary>
        /// O lote pode ficar aqui com esta planta? Dentro da área de uma cidade, sem cobrir outro lote
        /// nem construção, em chão que não precise ser cavado nem aterrado mais de 1 bloco. Por que
        /// não, para o cursor.
        /// </summary>
        public static bool CanPlaceLot(EntityManager em, int3 at, Blueprint bp, int quarters, out string why)
        {
            why = null;
            if (bp == null || bp.rooms == null || bp.rooms.Count == 0) { why = "escolha uma planta"; return false; }
            var map = new SettlementMap();
            map.Refresh(em);
            Entity place = map.Of(at);
            if (!IsCityPlace(em, place)) { why = "fora de uma cidade"; return false; }
            List<RoomSpec> rooms = Blueprints.Place(bp, at, quarters);
            Footprint(rooms, out int3 min, out int3 max);
            if (map.Of(min) != place || map.Of(max) != place || map.Of(new int3(min.x, at.y, max.z)) != place || map.Of(new int3(max.x, at.y, min.z)) != place)
            { why = "passa da área da cidade"; return false; }
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<CityLot>()))
            using (var lots = q.ToComponentDataArray<CityLot>(Allocator.Temp))
                foreach (CityLot l in lots) if (Overlap(min, max, l.Min, l.Max)) { why = "em cima de outro lote"; return false; }
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<BuildingSpec>()))
            using (var specs = q.ToComponentDataArray<BuildingSpec>(Allocator.Temp))
                foreach (BuildingSpec s in specs)
                {
                    RoomSpec r = s.Room;
                    if (math.abs(r.Corner.y - at.y) > 6) continue;
                    if (Overlap(min, max, r.Corner, r.Corner + new int3(r.Size.x - 1, 0, r.Size.y - 1))) { why = "em cima de uma construção"; return false; }
                }
            VoxelReader reader = VoxelReader.Create(em);
            int level = at.y - 1;
            foreach (RoomSpec r in rooms)
                for (int z = r.Corner.z; z < r.Corner.z + r.Size.y; z++)
                for (int x = r.Corner.x; x < r.Corner.x + r.Size.x; x++)
                {
                    var top = new int3(x, at.y + CityRules.LotLevel + 1, z);
                    if (!reader.IsLoaded(top) || !reader.IsLoaded(new int3(x, level - CityRules.LotLevel - 1, z))) { why = "área não carregada"; return false; }
                    while (top.y >= level - CityRules.LotLevel - 1 && !reader.IsSolid(top)) top.y--;
                    if (top.y - level > CityRules.LotLevel) { why = "precisa cavar mais de 1 bloco"; return false; }
                    if (level - top.y > CityRules.LotLevel) { why = "precisa aterrar mais de 1 bloco"; return false; }
                    if (reader.Water(top + new int3(0, 1, 0)) != 0) { why = "água no lote"; return false; }
                }
            return true;
        }

        /// <summary>Marca um lote (a zona Lote).</summary>
        public static Entity AddLot(EntityManager em, int3 at, Blueprint bp, int quarters, out string why)
        {
            if (!CanPlaceLot(em, at, bp, quarters, out why)) return Entity.Null;
            Footprint(Blueprints.Place(bp, at, quarters), out int3 min, out int3 max);
            Entity e = em.CreateEntity(typeof(CityLot), typeof(CityLotSite));
            em.SetName(e, "CityLot");
            var lot = new CityLot { At = at, Quarters = (byte)(((quarters % 4) + 4) % 4), Min = min, Max = max };
            lot.Blueprint.CopyFromTruncated(bp.name ?? "");
            em.SetComponentData(e, lot);
            return e;
        }

        public static void RemoveLot(EntityManager em, Entity lot)
        {
            if (em.Exists(lot) && em.HasComponent<CityLot>(lot)) em.DestroyEntity(lot);
        }

        /// <summary>Os lotes da área de um assentamento.</summary>
        public static List<Entity> Lots(EntityManager em, Entity place)
        {
            var list = new List<Entity>();
            var map = new SettlementMap();
            map.Refresh(em);
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<CityLot>());
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all) if (map.Of(em.GetComponentData<CityLot>(e).At) == place) list.Add(e);
            list.Sort((a, b) => a.Index.CompareTo(b.Index));
            return list;
        }

        /// <summary>Livre: sem obra, com planta, e sem o "não replanejar" do jogador.</summary>
        public static bool Free(EntityManager em, Entity lot, double now) =>
            em.GetBuffer<CityLotSite>(lot, true).Length == 0 && !em.GetComponentData<CityLot>(lot).Missing && em.GetComponentData<CityLot>(lot).NoReplanUntil <= now;

        /// <summary>H3-3: o lote guarda a planta de uma oficina (o prefeito do Conselho a planeja) ou de uma casa.</summary>
        public static void SetLotWorkshop(EntityManager em, Entity lot, bool workshop)
        {
            if (!em.Exists(lot) || !em.HasComponent<CityLot>(lot)) return;
            CityLot l = em.GetComponentData<CityLot>(lot);
            l.Workshop = workshop;
            em.SetComponentData(lot, l);
        }

        public static bool IsWorkshopLot(EntityManager em, Entity lot) => em.HasComponent<CityLot>(lot) && em.GetComponentData<CityLot>(lot).Workshop;

        /// <summary>H3-3: a oficina de um ofício (a peça da primeira receita dele); false para quem não tem.</summary>
        public static bool StationOf(Profession p, out PartKind station)
        {
            station = default;
            foreach (RecipeDef r in Recipes.All)
                if (r.Profession == p) { station = r.Station; return true; }
            return false;
        }

        /// <summary>H3-3: as oficinas já planejadas nos lotes da área (em obra), para não planejar duas.</summary>
        public static List<PartKind> PlannedStations(EntityManager em, Entity place)
        {
            var kinds = new List<PartKind>();
            foreach (Entity lot in Lots(em, place))
                foreach (CityLotSite s in em.GetBuffer<CityLotSite>(lot, true))
                    if (s.Site != Entity.Null && em.Exists(s.Site) && em.HasBuffer<SiteFixture>(s.Site))
                        foreach (SiteFixture f in em.GetBuffer<SiteFixture>(s.Site, true))
                            if (Recipes.IsStation(f.Kind) && !kinds.Contains(f.Kind)) kinds.Add(f.Kind);
            return kinds;
        }

        /// <summary>
        /// O prefeito planeja a casa do lote: a planta, um cômodo por obra, com uma cama em cada
        /// cômodo onde couber. Sem a planta no disco, o lote fica sem planta e avisa.
        /// </summary>
        public static bool PlanHouse(EntityManager em, Entity lotEntity, out string why) => PlanLot(em, lotEntity, PartKind.Bed, out why);

        /// <summary>
        /// O prefeito planeja a planta do lote: um cômodo por obra; em cada cômodo, a peça (a cama da
        /// casa; H3-3: a oficina, uma só, no primeiro cômodo onde couber).
        /// </summary>
        public static bool PlanLot(EntityManager em, Entity lotEntity, PartKind fixture, out string why)
        {
            why = null;
            CityLot lot = em.GetComponentData<CityLot>(lotEntity);
            Blueprint bp = FindBlueprint(lot.Blueprint.ToString());
            if (bp == null)
            {
                lot.Missing = true;
                if (!lot.Warned) ColonyLog.Post(em, $"A planta “{lot.Blueprint}” de um lote foi apagada: o lote ficou sem planta.", MessageKind.Danger, lot.At);
                lot.Warned = true;
                em.SetComponentData(lotEntity, lot);
                why = "lote sem planta";
                return false;
            }
            List<RoomSpec> rooms = Blueprints.Place(bp, lot.At, lot.Quarters);
            var made = new List<(Entity site, int3 corner)>();
            foreach (RoomSpec room in rooms)
            {
                PlanCheck check = ConstructionApi.SubmitRoom(em, room, out Entity site, builders: 0);
                if (!check.Ok)
                {
                    foreach ((Entity s, int3 _) in made) if (em.Exists(s)) em.DestroyEntity(s);
                    why = check.ToString();
                    return false;
                }
                made.Add((site, room.Corner));
                if (fixture == PartKind.Bed) AddBed(em, site, room);
                else if (made.Count == 1 || !Placed(em, made, fixture)) AddFixture(em, site, room, fixture);
            }
            DynamicBuffer<CityLotSite> sites = em.GetBuffer<CityLotSite>(lotEntity);
            foreach ((Entity s, int3 corner) in made) sites.Add(new CityLotSite { Site = s, Corner = corner });
            return true;
        }

        static bool Placed(EntityManager em, List<(Entity site, int3 corner)> made, PartKind kind)
        {
            foreach ((Entity s, int3 _) in made)
                if (em.HasBuffer<SiteFixture>(s))
                    foreach (SiteFixture f in em.GetBuffer<SiteFixture>(s, true)) if (f.Kind == kind) return true;
            return false;
        }

        static void AddBed(EntityManager em, Entity site, in RoomSpec room) => AddFixture(em, site, room, PartKind.Bed);

        /// <summary>Uma peça planejada dentro do cômodo (o primeiro lugar onde cabe).</summary>
        static void AddFixture(EntityManager em, Entity site, in RoomSpec room, PartKind kind)
        {
            int y = room.Corner.y + 1;
            for (int z = room.Corner.z + 1; z < room.Corner.z + room.Size.y - 1; z++)
            for (int x = room.Corner.x + 1; x < room.Corner.x + room.Size.x - 1; x++)
            for (byte o = 0; o < 8; o += 2)
            {
                var anchor = new int3(x, y, z);
                if (!SiteFixture.Fits(em, site, kind, anchor, o)) continue;
                if (!em.HasBuffer<SiteFixture>(site)) em.AddBuffer<SiteFixture>(site);
                em.GetBuffer<SiteFixture>(site).Add(new SiteFixture { Kind = kind, Anchor = anchor, Orientation = o });
                return;
            }
        }

        /// <summary>
        /// Camas da área (prontas ou por montar) mais as planejadas nas casas dos lotes ainda em obra:
        /// o que o prefeito conta para "morador sem cama".
        /// </summary>
        public static int Beds(EntityManager em, Entity place, SettlementMap map)
        {
            int beds = 0;
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<MechanicalPart>()))
            using (var parts = q.ToComponentDataArray<MechanicalPart>(Allocator.Temp))
                foreach (MechanicalPart part in parts) if (part.Kind == PartKind.Bed && map.Of(part.Anchor) == place) beds++;
            foreach (Entity lot in Lots(em, place))
                foreach (CityLotSite s in em.GetBuffer<CityLotSite>(lot, true))
                {
                    if (!em.Exists(s.Site) || !em.HasComponent<ConstructionSite>(s.Site)) continue;
                    if (em.GetComponentData<ConstructionSite>(s.Site).Status == SiteStatus.Complete || !em.HasBuffer<SiteFixture>(s.Site)) continue;
                    foreach (SiteFixture f in em.GetBuffer<SiteFixture>(s.Site, true)) if (f.Kind == PartKind.Bed) beds++;
                }
            return beds;
        }

        /// <summary>
        /// Os lotes com obra: pronta, o lote deixa de ser lote; obra cancelada pelo jogador, o
        /// prefeito não replaneja ali por 2 dias.
        /// </summary>
        public static void CleanLots(EntityManager em, double now)
        {
            var gone = new List<Entity>();
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<CityLot>()))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity lot in all)
                {
                    DynamicBuffer<CityLotSite> sites = em.GetBuffer<CityLotSite>(lot, true);
                    if (sites.Length == 0) continue;
                    bool done = true, cancelled = false;
                    foreach (CityLotSite s in sites)
                    {
                        if (!em.Exists(s.Site) || !em.HasComponent<ConstructionSite>(s.Site)) { cancelled = true; continue; }
                        if (em.GetComponentData<ConstructionSite>(s.Site).Status != SiteStatus.Complete) done = false;
                    }
                    if (cancelled)
                    {
                        em.GetBuffer<CityLotSite>(lot).Clear();
                        CityLot l = em.GetComponentData<CityLot>(lot);
                        l.NoReplanUntil = now + CityRules.NoReplanDays * WorldTime.DayLength;
                        em.SetComponentData(lot, l);
                    }
                    else if (done) gone.Add(lot);
                }
            foreach (Entity lot in gone) em.DestroyEntity(lot);
        }

        // ------------------------------------------------------------------ save

        [Serializable]
        public sealed class CitySave
        {
            public GameSave.V3 site;
            public double foundedAt, lastTrip;
            public int deliveries;
            public List<int> founders = new List<int>();
            public bool city;
            /// <summary>O id da ficha da receita ("": nenhuma).</summary>
            public string product;
            public int mayorId, directive, coffer, taxInCart, dayCounted, lowMoodDays, fewDays, lastTurn, turn, decisionsTaken, rowsUsed;
            public double lastLink, mayorLostAt, nextImmigrant;
            public float progress;
            public bool militiaByMayor, warnedUnhappy, noLot;
            /// <summary>H3-3: posto que despacha no Conselho (os campos do despacho valem para ele).</summary>
            public bool postDesk;
            public List<Decision> decisions = new List<Decision>();

            [Serializable] public sealed class Decision { public int day; public float hour; public string text; }
        }

        [Serializable]
        public sealed class LotSave
        {
            public GameSave.V3 at, min, max;
            public int quarters;
            public string blueprint;
            public double noReplanUntil;
            public bool missing, warned, workshop;
            public List<GameSave.V3> sites = new List<GameSave.V3>();
        }

        [Serializable]
        public sealed class CitiesSave
        {
            public List<CitySave> posts = new List<CitySave>();
            public List<LotSave> lots = new List<LotSave>();
        }

        public static CitiesSave Capture(EntityManager em)
        {
            var dto = new CitiesSave();
            foreach (Entity post in Outposts.All(em))
            {
                if (!em.HasComponent<PostRecord>(post) && !Dispatches(em, post)) continue;
                PostRecord r = Record(em, post);
                var s = new CitySave
                {
                    site = new GameSave.V3(em.GetComponentData<Outpost>(post).Site), foundedAt = r.FoundedAt, lastTrip = r.LastTrip, deliveries = r.Deliveries,
                };
                if (em.HasBuffer<PostFounderId>(post)) foreach (PostFounderId f in em.GetBuffer<PostFounderId>(post, true)) s.founders.Add(f.Id);
                if (Dispatches(em, post))
                {
                    City c = Get(em, post);
                    s.city = IsCity(em, post);
                    s.postDesk = !s.city;
                    s.mayorId = c.MayorId; s.directive = (int)c.Directive; s.product = c.Product >= 0 ? Recipes.All[c.Product].Id : ""; s.coffer = c.Coffer; s.taxInCart = c.TaxInCart;
                    s.dayCounted = c.DayCounted; s.lowMoodDays = c.LowMoodDays; s.fewDays = c.FewDays; s.lastTurn = c.LastTurn; s.turn = c.Turn;
                    s.decisionsTaken = c.DecisionsTaken; s.rowsUsed = c.RowsUsed; s.lastLink = c.LastLink; s.mayorLostAt = c.MayorLostAt;
                    s.nextImmigrant = c.NextImmigrant; s.progress = c.DispatchProgress; s.militiaByMayor = c.MilitiaByMayor;
                    s.warnedUnhappy = c.WarnedUnhappy; s.noLot = c.NoLot;
                    if (em.HasBuffer<CityDecision>(post))
                        foreach (CityDecision d in em.GetBuffer<CityDecision>(post, true))
                            s.decisions.Add(new CitySave.Decision { day = d.Day, hour = d.Hour, text = d.Text.ToString() });
                }
                dto.posts.Add(s);
            }
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<CityLot>()))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                {
                    CityLot l = em.GetComponentData<CityLot>(e);
                    var s = new LotSave
                    {
                        at = new GameSave.V3(l.At), min = new GameSave.V3(l.Min), max = new GameSave.V3(l.Max), quarters = l.Quarters,
                        blueprint = l.Blueprint.ToString(), noReplanUntil = l.NoReplanUntil, missing = l.Missing, warned = l.Warned, workshop = l.Workshop,
                    };
                    foreach (CityLotSite site in em.GetBuffer<CityLotSite>(e, true)) s.sites.Add(new GameSave.V3(site.Corner));
                    dto.lots.Add(s);
                }
            return dto;
        }

        /// <summary>Depois dos postos e das obras: a cidade volta a cada posto pelo marco, e cada lote às suas obras pelo canto do cômodo.</summary>
        public static void Restore(EntityManager em, CitiesSave dto)
        {
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<CityLot>())) em.DestroyEntity(q);
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<MayorOf>())) em.RemoveComponent<MayorOf>(q);
            if (dto == null) return;
            List<Entity> posts = Outposts.All(em);
            foreach (CitySave s in dto.posts)
            {
                if (s == null) continue;
                Entity post = Entity.Null;
                foreach (Entity e in posts) if (em.GetComponentData<Outpost>(e).Site.Equals(s.site.I)) { post = e; break; }
                if (post == Entity.Null) continue;
                SetRecord(em, post, new PostRecord { FoundedAt = s.foundedAt, LastTrip = s.lastTrip, Deliveries = s.deliveries });
                DynamicBuffer<PostFounderId> ids = em.HasBuffer<PostFounderId>(post) ? em.GetBuffer<PostFounderId>(post) : em.AddBuffer<PostFounderId>(post);
                ids.Clear();
                foreach (int id in s.founders) em.GetBuffer<PostFounderId>(post).Add(new PostFounderId { Id = id });
                if (!s.city && !s.postDesk) continue;
                var c = new City
                {
                    MayorId = s.mayorId, Directive = (CityDirective)s.directive, Product = Recipes.IndexOf(s.product), Coffer = s.coffer, TaxInCart = s.taxInCart,
                    DayCounted = s.dayCounted, LowMoodDays = (byte)s.lowMoodDays, FewDays = (byte)s.fewDays, LastTurn = s.lastTurn, Turn = s.turn,
                    DecisionsTaken = (byte)s.decisionsTaken, RowsUsed = (byte)s.rowsUsed, LastLink = s.lastLink, MayorLostAt = s.mayorLostAt,
                    NextImmigrant = s.nextImmigrant, DispatchProgress = s.progress, MilitiaByMayor = s.militiaByMayor, WarnedUnhappy = s.warnedUnhappy, NoLot = s.noLot,
                };
                if (s.postDesk)
                {
                    // H3-3: o posto que despacha no Conselho.
                    if (em.HasComponent<PostDispatch>(post)) em.SetComponentData(post, new PostDispatch { State = c });
                    else em.AddComponentData(post, new PostDispatch { State = c });
                }
                else if (em.HasComponent<City>(post)) em.SetComponentData(post, c);
                else em.AddComponentData(post, c);
                DynamicBuffer<CityDecision> list = em.HasBuffer<CityDecision>(post) ? em.GetBuffer<CityDecision>(post) : em.AddBuffer<CityDecision>(post);
                list.Clear();
                foreach (CitySave.Decision d in s.decisions)
                {
                    var row = new CityDecision { Day = d.day, Hour = d.hour };
                    row.Text.CopyFromTruncated(d.text ?? "");
                    em.GetBuffer<CityDecision>(post).Add(row);
                }
                Entity place = em.GetComponentData<Outpost>(post).Place;
                if (!s.postDesk && place != Entity.Null && em.Exists(place) && em.HasComponent<Settlement>(place) && SettlementRules.Lived(em.GetComponentData<Settlement>(place).Kind))
                    Settlements.SetCity(em, place, true);
            }
            var byCorner = new Dictionary<int3, Entity>();
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<BuildingSpec>(), ComponentType.ReadOnly<ConstructionSite>()))
            using (var sites = q.ToEntityArray(Allocator.Temp))
                foreach (Entity site in sites) byCorner[em.GetComponentData<BuildingSpec>(site).Room.Corner] = site;
            foreach (LotSave s in dto.lots)
            {
                if (s == null) continue;
                Entity e = em.CreateEntity(typeof(CityLot), typeof(CityLotSite));
                em.SetName(e, "CityLot");
                var lot = new CityLot { At = s.at.I, Min = s.min.I, Max = s.max.I, Quarters = (byte)s.quarters, NoReplanUntil = s.noReplanUntil, Missing = s.missing, Warned = s.warned, Workshop = s.workshop };
                lot.Blueprint.CopyFromTruncated(s.blueprint ?? "");
                em.SetComponentData(e, lot);
                foreach (GameSave.V3 corner in s.sites)
                    em.GetBuffer<CityLotSite>(e).Add(new CityLotSite { Corner = corner.I, Site = byCorner.TryGetValue(corner.I, out Entity site) ? site : Entity.Null });
            }
            SyncTags(em);
        }
    }
}
