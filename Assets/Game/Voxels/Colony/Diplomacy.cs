using System.Runtime.InteropServices;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Os números da diplomacia com as vilas vizinhas (H3-2).</summary>
    public static class DiplomacyRules
    {
        // ------------------------------------------------------------------ moradores
        /// <summary>Moradores conhecidos por casa da vila, e no máximo (guardas incluídos).</summary>
        public const int ResidentsPerHouse = 2, MostResidents = 12;
        /// <summary>O nível de um morador sobe 1 a cada tantos dias, até MostLevel.</summary>
        public const float LevelEveryDays = 20f;
        public const int MostLevel = 3;
        /// <summary>Amizade com o artesão por visita em que houve compra dele.</summary>
        public const float ArtisanFriendshipPerVisit = 0.03f;
        /// <summary>Com amizade a partir daqui, o item dele sai 10% mais barato e o mascate traz o dobro.</summary>
        public const float ArtisanFriendFrom = 0.6f;
        public const float ArtisanFriendPrice = 0.9f;
        public const int ArtisanFriendStacks = 2;
        /// <summary>Cada perda de população num ataque tem esta chance de ser um morador conhecido.</summary>
        public const float ResidentLossChance = 0.5f;
        /// <summary>O item de um artesão morto some do comércio por tantos dias, até o aprendiz assumir.</summary>
        public const float ApprenticeDays = 5f;
        /// <summary>Os moradores à vista olham a vila carregada tantas vezes por segundo (custo por quadro).</summary>
        public const float FolkCheckSeconds = 2f;
        /// <summary>Os figurantes andam até tantos blocos do meio da vila.</summary>
        public const int FolkWander = 14;

        // ------------------------------------------------------------------ o chefe
        public const float GenerousGain = 1.25f;
        public const float ProudLoss = 1.5f, ProudGift = 2f;
        public const float GreedyGift = 0.5f, GreedyAsk = 1.25f;
        public const float CautiousTreatyDays = 15f;

        // ------------------------------------------------------------------ a relação
        /// <summary>A relação volta para 0 tanto por dia.</summary>
        public const float DriftPerDay = 0.01f;
        public const float TradeVisit = 0.02f;
        public const float GiftPer10Coins = 0.01f, GiftMost = 0.15f;
        public const float HelpInTime = 0.20f;
        public const float HelpIgnoredAlly = 0.15f, HelpIgnored = 0.03f;
        public const float CaravanSaved = 0.10f;
        public const float ComplaintIgnoredPerDay = 0.02f;
        public const float FeudTrade = 0.05f;
        public const float TreatyBroken = 0.30f;

        // ------------------------------------------------------------------ faixas
        public const float RivalsBelow = -0.5f, WaryBelow = -0.2f, FriendsFrom = 0.35f, TreatyFrom = 0.6f, AllianceFrom = 0.8f;
        public const float AllianceTreatyDays = 7f;

        // ------------------------------------------------------------------ enviado e emissário
        /// <summary>O enviado espera a resposta tantas horas de jogo no estandarte.</summary>
        public const float EnvoyWaitHours = 6f;
        /// <summary>Enviado morto em terra do jogador (a até tantos blocos de um assentamento): relação.</summary>
        public const float EnvoyKilled = 0.10f, EnvoyKilledReach = 100f;
        /// <summary>Emissário com Compaixão a partir daqui soma isto ao chegar, uma vez por vila a cada tantos dias.</summary>
        public const int EmissaryCompassion = 60;
        public const float EmissaryBonus = 0.05f, EmissaryBonusDays = 5f;

        // ------------------------------------------------------------------ aliança, hospedagem, socorro
        public const float AllianceHelpReach = 400f;
        public const float GuardFallenRelation = 0.05f;
        public const float LodgingReach = 30f;
        public const int LodgingCoins = 1;

        // ------------------------------------------------------------------ ataque de orcs a um vizinho
        public const int OrcRaidWarriors = 6;
        public const float OrcRaidReach = 250f;
        public const int OrcRaidLeast = 3, OrcRaidMost = 5;
        public const float OrcRaidEveryLeast = 8f, OrcRaidEveryMost = 12f;
        public const float ResistBase = 0.30f, ResistPerGuard = 0.15f;
        public const int OrcRaidPopulationLoss = 2;
        public const float OrcRaidProsperityLoss = 0.2f, OrcRaidNoTraderDays = 2f, OrcRaidSupply = 20f;
        public const int RazedBelow = 6, RazedBackPopulation = 8;
        public const float RazedDays = 15f;
        public const int HelpCallGuards = 2;
        /// <summary>Socorro que chega depois da luta: vale como ignorado pela metade.</summary>
        public const float LateHelpAlly = 0.07f, LateHelp = 0.01f;

        // ------------------------------------------------------------------ terra em disputa
        public const float ComplaintEnvoyDays = 2f;
        public const int Rent = 5, RentGreedy = 6;
        public const float ShareEveryDays = 3f;
        public const int ShareOneIn = 4;
        public const float ShareGain = 0.02f;
        /// <summary>Lacuna M-028: segundos para pegar uma carga na pilha e para pô-la na carroça deles. PROVISÓRIO: a spec não dá o tempo.</summary>
        public const float ShareLoadSeconds = 1.5f;

        // ------------------------------------------------------------------ rixa
        public const float FeudEveryLeast = 20f, FeudEveryMost = 30f, FeudDays = 10f;
        public const int MediationGift = 30;
        public const float MediationGain = 0.10f;

        // ------------------------------------------------------------------ guerra
        public const float AttackedFirst = 0.10f;
        public const float WarBandEveryLeast = 6f, WarBandEveryMost = 10f;
        public const int WarBandLeast = 2, WarBandPerPopulation = 20, WarBandMost = 6;
        public const float SoldierAttack = 3f, SoldierDefense = 1.5f, SoldierHelmFrom = 0.6f;
        /// <summary>O elmo soma o mesmo que o do guarda da vila (Combat.Defense).</summary>
        public const float SoldierHelm = 1.5f;
        /// <summary>O bando só vai ao estandarte com tantos soldados ou mais (H1-4, decidido em 18/12).</summary>
        public const int BannerSoldiers = 4;
        /// <summary>Soldados a até tantos blocos do estandarte contam para a regra de cima.</summary>
        public const float BannerSoldiersReach = 4f;
        public const float SoldierBackDays = 5f;
        public const float RazedForeverOthers = 0.10f;
        public const int RuinGoods = 20;
        public const int UltimatumAfterDays = 10;
        public const float UltimatumDays = 3f;
        /// <summary>Pensamento de quem se mudou de uma vila que virou inimiga.</summary>
        public const int HomelandMood = -10;
        public const float HomelandDays = 5f;
    }

    public enum Temperament : byte { Generous, Proud, Greedy, Cautious }

    /// <summary>A faixa da relação (H3-2): o que ela abre e fecha.</summary>
    public enum TownBand : byte { War, Rivals, Wary, Cordial, Friends, Treaty, Alliance }

    /// <summary>O que um morador conhecido é para o jogador.</summary>
    public enum ResidentRole : byte { Folk, Merchant, Artisan, Guard }

    /// <summary>
    /// Um morador conhecido de uma vila vizinha (H3-2): pessoa fixa, com nome, rosto, ofício, casa,
    /// nível e amizade com o jogador. O mercador (o comerciante que vem) é um caso dela.
    /// </summary>
    [InternalBufferCapacity(4)]
    public struct TownResident : IBufferElementData
    {
        public FixedString32Bytes Name;
        public uint Look;
        public Trait Trait;
        /// <summary>Mercador: visitas feitas. Artesão: visitas em que houve compra dele.</summary>
        public int Visits;
        /// <summary>0..1, com o jogador.</summary>
        public float Friendship;
        /// <summary>Já pediu para morar na vila.</summary>
        [MarshalAs(UnmanagedType.U1)] public bool Asked;
        public ResidentRole Role;
        public Profession Profession;
        /// <summary>O item da vila que é dele (artesão).</summary>
        public Item Makes;
        /// <summary>Qual casa da vila (0 a casas − 1).</summary>
        public int House;
        public int Level;
        /// <summary>Quando o nível sobe de novo.</summary>
        public double LevelAt;
        /// <summary>Unidades compradas dele.</summary>
        public int Bought;
        /// <summary>Número da última visita de mercador em que se comprou dele (uma amizade por visita).</summary>
        public int BoughtVisit;
        /// <summary>Morto ou mudado: o aprendiz assume em GoneUntil (o item fica fora do comércio até lá).</summary>
        public double GoneUntil;

        public const float AskFrom = 0.6f;
        public const int AskAfterVisits = 3;
        public const int SecondJoinsAfter = 3;

        public bool Gone => GoneUntil > 0;

        public static TownResident Roll(ref Random random)
        {
            var t = new TownResident { Look = random.NextUInt(), Trait = (Trait)random.NextInt(1, Traits.Count) };
            t.Name.CopyFromTruncated(ColonySetup.RandomName(ref random));
            return t;
        }

        /// <summary>A lista de uma vila que não tem nenhuma (vila nova, ou criada num teste).</summary>
        public static void Ensure(EntityManager em, Entity town) => Residents.Ensure(em, town);

        /// <summary>A vila tem algum mercador vivo (o morto espera o aprendiz).</summary>
        public static bool AnyMerchant(EntityManager em, Entity town)
        {
            Residents.Ensure(em, town);
            foreach (TownResident r in em.GetBuffer<TownResident>(town, true))
                if (r.Role == ResidentRole.Merchant && !r.Gone) return true;
            return false;
        }

        /// <summary>Quem vem a seguir na carroça: o mercador que veio menos.</summary>
        public static int Next(DynamicBuffer<TownResident> list)
        {
            int best = -1;
            for (int i = 0; i < list.Length; i++)
                if (list[i].Role == ResidentRole.Merchant && !list[i].Gone && (best < 0 || list[i].Visits < list[best].Visits)) best = i;
            return math.max(0, best);
        }
    }

    /// <summary>
    /// O estado diplomático de uma vila vizinha (H3-2), ao lado de <see cref="Town"/>: o chefe e o
    /// temperamento, a aliança, a guerra, a queixa de terra, a rixa, os soldados e a ruína.
    /// </summary>
    public struct TownDiplomacy : IComponentData
    {
        public FixedString32Bytes Chief;
        public Temperament Temper;
        /// <summary>Quando o tratado começou (0: sem tratado ou desconhecido).</summary>
        public double TreatySince;
        [MarshalAs(UnmanagedType.U1)] public bool Alliance;
        /// <summary>Inimiga: guerra sem volta.</summary>
        [MarshalAs(UnmanagedType.U1)] public bool Enemy;
        /// <summary>Arrasada para sempre pelo jogador.</summary>
        [MarshalAs(UnmanagedType.U1)] public bool Destroyed;
        /// <summary>Arrasada pelos orcs até então (volta com população 8 e relação 0).</summary>
        public double RuinUntil;
        /// <summary>Sem mascate até então (ataque de orcs).</summary>
        public double NoTraderUntil;
        /// <summary>O número da visita de mercador que já contou para a relação.</summary>
        public int TradeVisitCounted;
        /// <summary>Uma vez por vila a cada 5 dias: o bônus do emissário compassivo.</summary>
        public double CompassionAt;
        /// <summary>Dia (inteiro) da última conta diária.</summary>
        public int Day;
        /// <summary>O enviado que a vila vai mandar (sai quando a rota fica pronta).</summary>
        public EnvoyKind EnvoyPending;
        /// <summary>O presente na carroça a caminho (sem pagamento).</summary>
        public Item GiftItem;
        public int GiftCount;
        /// <summary>Presente de 30 moedas de valor ou mais entregue durante a rixa (para mediar).</summary>
        [MarshalAs(UnmanagedType.U1)] public bool FeudGift;

        // terra em disputa
        public ComplaintState Complaint;
        public int3 ComplaintSite;
        /// <summary>Desde quando a queixa está ignorada (para o ultimato).</summary>
        public double IgnoredSince;
        public double UltimatumUntil;
        public double ShareNext;
        /// <summary>Lacuna M-028: alguém da vila vai sair com a carroça para buscar a parte (sai quando a rota fica pronta).</summary>
        [MarshalAs(UnmanagedType.U1)] public bool CollectorPending;

        // rixa
        public Entity FeudWith;
        public double FeudUntil;
        [MarshalAs(UnmanagedType.U1)] public bool Mediated;
        public int FeudVisit;

        // guerra
        public double NextWarBand;
        public int SoldiersDown;
        public double SoldiersBackAt;
        /// <summary>Cada ataque de orcs a esta vila: quando vem o próximo.</summary>
        public double NextOrcRaid;
        [MarshalAs(UnmanagedType.U1)] public bool WarBandPending;
        /// <summary>Segundos de gente do jogador à porta da casa do chefe (com os soldados todos caídos).</summary>
        public float DoorWork;
        public double DoorAt;

        public static Temperament RollTemper(int2 location) =>
            (Temperament)(math.hash(new int3(location, 0x5EED)) % 4u);

        public static FixedString32Bytes RollChief(int2 location)
        {
            var random = new Random(math.max(1u, math.hash(new int3(location, 0xC41F))));
            FixedString32Bytes name = default;
            name.CopyFromTruncated(ColonySetup.RandomName(ref random));
            return name;
        }
    }

    /// <summary>A queixa de terra de uma vila (uma por vez): o enviado a caminho, aberta, e a resposta dada.</summary>
    public enum ComplaintState : byte { None, Coming, Open, Rent, Share, Ignored, Ultimatum }

    /// <summary>Os moradores conhecidos de uma vila: a lista, o ofício e a casa de cada um, a amizade e o aprendiz.</summary>
    public static class Residents
    {
        /// <summary>Tantos moradores conhecidos a vila tem: 2 por casa (as casas que ela quer erguer), até 12.</summary>
        public static int Wanted(in Town t) => math.min(DiplomacyRules.MostResidents, DiplomacyRules.ResidentsPerHouse * TownLots.Houses(t));

        /// <summary>Quem faz um item: o ofício da receita que o faz, ou o de quem o colhe.</summary>
        public static Profession MakerOf(Item item)
        {
            foreach (RecipeDef r in Recipes.All) if (r.Out == item) return r.Profession;
            return item switch
            {
                Item.Grain or Item.Flax => Profession.Farmer,
                Item.Fish => Profession.Fisher,
                Item.Wool => Profession.Shepherd,
                Item.Stone => Profession.Mason,
                _ => Profession.Worker,
            };
        }

        static readonly Profession[] FolkTrades =
        {
            Profession.Farmer, Profession.Carpenter, Profession.Cook, Profession.Smith, Profession.Mason, Profession.Fisher,
            Profession.Shepherd, Profession.Trapper, Profession.Weaver, Profession.Healer, Profession.Tanner, Profession.Worker,
        };

        /// <summary>
        /// A lista fixa: o mercador, um artesão para cada item que a vila produz, os guardas (H2-3: 1,
        /// mais 1 a cada 40 de população, até 3) e o resto com ofício sorteado. Tudo sorteado de um
        /// hash do lugar da vila (não mexe na sequência aleatória de ninguém). Cresce com as casas.
        /// </summary>
        public static void Ensure(EntityManager em, Entity town)
        {
            if (!em.HasBuffer<TownResident>(town)) em.AddBuffer<TownResident>(town);
            Town t = em.GetComponentData<Town>(town);
            DynamicBuffer<TownResident> list = em.GetBuffer<TownResident>(town);
            int wanted = Wanted(t);
            int houses = math.max(1, TownLots.Houses(t));
            uint seed = math.max(1u, math.hash(t.Location));
            double now = Now(em);
            if (list.Length == 0) list.Add(Make(list, seed, 0, ResidentRole.Merchant, Profession.Worker, default, houses, now));
            if (!Has(list, ResidentRole.Artisan, t.Produces1)) list.Add(Make(list, seed, list.Length, ResidentRole.Artisan, MakerOf(t.Produces1), t.Produces1, houses, now));
            if (t.Produces2 != t.Produces1 && !Has(list, ResidentRole.Artisan, t.Produces2))
                list.Add(Make(list, seed, list.Length, ResidentRole.Artisan, MakerOf(t.Produces2), t.Produces2, houses, now));
            int guards = NeighbourCaravans.Guards(t.Population);
            while (Count(list, ResidentRole.Guard) < guards && list.Length < DiplomacyRules.MostResidents)
                list.Add(Make(list, seed, list.Length, ResidentRole.Guard, Profession.Guard, default, houses, now));
            while (list.Length < wanted)
            {
                var random = new Random(math.max(1u, seed ^ (uint)(list.Length * 7919)));
                list.Add(Make(list, seed, list.Length, ResidentRole.Folk, FolkTrades[random.NextInt(FolkTrades.Length)], default, houses, now));
            }
        }

        static double Now(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(WorldTime));
            return q.IsEmpty ? 0 : q.GetSingleton<WorldTime>().Seconds;
        }

        static bool Has(DynamicBuffer<TownResident> list, ResidentRole role, Item makes)
        {
            foreach (TownResident r in list) if (r.Role == role && r.Makes == makes) return true;
            return false;
        }

        public static int Count(DynamicBuffer<TownResident> list, ResidentRole role)
        {
            int n = 0;
            foreach (TownResident r in list) if (r.Role == role) n++;
            return n;
        }

        static TownResident Make(DynamicBuffer<TownResident> list, uint seed, int index, ResidentRole role, Profession profession, Item makes, int houses, double now)
        {
            var random = new Random(math.max(1u, math.hash(new uint2(seed, (uint)index * 2654435761u + 17u))));
            TownResident r = TownResident.Roll(ref random);
            Unlike(ref r, list);
            r.Role = role;
            r.Profession = role == ResidentRole.Merchant ? Profession.Worker : profession;
            r.Makes = makes;
            r.House = index / DiplomacyRules.ResidentsPerHouse % math.max(1, houses);
            r.Level = random.NextInt(0, DiplomacyRules.MostLevel + 1);
            r.LevelAt = now + DiplomacyRules.LevelEveryDays * WorldTime.DayLength;
            return r;
        }

        /// <summary>Dois moradores conhecidos da mesma vila não têm o mesmo nome: o segundo leva o próximo livre
        /// (o rosto e o resto do sorteio ficam). self: o lugar dele na lista, que não conta.</summary>
        internal static void Unlike(ref TownResident r, DynamicBuffer<TownResident> list, int self = -1)
        {
            var used = new System.Collections.Generic.HashSet<string>();
            for (int i = 0; i < list.Length; i++) if (i != self) used.Add(list[i].Name.ToString());
            string name = r.Name.ToString();
            if (used.Contains(name)) r.Name.CopyFromTruncated(ColonySetup.NextFreeName(name, used.Contains));
        }

        /// <summary>O aprendiz que assume o lugar de quem morreu ou se mudou: outro nome e rosto, nível 0, amizade 0.</summary>
        public static TownResident Apprentice(in TownResident gone, uint seed, double now)
        {
            var random = new Random(math.max(1u, seed));
            TownResident r = TownResident.Roll(ref random);
            r.Role = gone.Role;
            r.Profession = gone.Profession;
            r.Makes = gone.Makes;
            r.House = gone.House;
            r.Level = 0;
            r.LevelAt = now + DiplomacyRules.LevelEveryDays * WorldTime.DayLength;
            return r;
        }

        /// <summary>O artesão de um item (vivo ou não), ou −1.</summary>
        public static int ArtisanOf(EntityManager em, Entity town, Item item)
        {
            if (!em.HasBuffer<TownResident>(town)) return -1;
            DynamicBuffer<TownResident> list = em.GetBuffer<TownResident>(town, true);
            for (int i = 0; i < list.Length; i++) if (list[i].Role == ResidentRole.Artisan && list[i].Makes == item) return i;
            return -1;
        }

        /// <summary>O item está fora do comércio: o artesão dele morreu (ou se mudou) e o aprendiz ainda não assumiu.</summary>
        public static bool OffTrade(EntityManager em, Entity town, Item item)
        {
            int i = ArtisanOf(em, town, item);
            return i >= 0 && em.GetBuffer<TownResident>(town, true)[i].Gone;
        }

        /// <summary>O preço do item pela amizade com quem o faz: 10% menos com amizade 0,6 ou mais.</summary>
        public static float PriceFactor(EntityManager em, Entity town, Item item)
        {
            int i = ArtisanOf(em, town, item);
            if (i < 0) return 1f;
            TownResident r = em.GetBuffer<TownResident>(town, true)[i];
            return !r.Gone && r.Friendship >= DiplomacyRules.ArtisanFriendFrom ? DiplomacyRules.ArtisanFriendPrice : 1f;
        }

        /// <summary>Pilhas da caravana: o dobro do item de um artesão amigo.</summary>
        public static int CaravanStacks(EntityManager em, Entity town, Item item) =>
            CartRules.CaravanStacks * (PriceFactor(em, town, item) < 1f ? DiplomacyRules.ArtisanFriendStacks : 1);

        /// <summary>A faixa de qualidade do que o artesão faz, pelo nível dele (0 aprendiz… 2 ou mais: a melhor faixa dos móveis).</summary>
        public static int QualityLevel(in TownResident r) => math.min(r.Level, 2);

        /// <summary>Comprou-se do artesão nesta visita do mercador: +0,03 de amizade, uma vez por visita.</summary>
        public static void Bought(EntityManager em, Entity town, Item item, int count, int visit)
        {
            int i = ArtisanOf(em, town, item);
            if (i < 0) return;
            DynamicBuffer<TownResident> list = em.GetBuffer<TownResident>(town);
            TownResident r = list[i];
            r.Bought += count;
            if (r.BoughtVisit != visit)
            {
                r.BoughtVisit = visit;
                r.Visits++;
                r.Friendship = math.min(1f, r.Friendship + DiplomacyRules.ArtisanFriendshipPerVisit);
            }
            list[i] = r;
        }

        /// <summary>
        /// A vila perdeu gente num ataque: cada perda tem 50% de chance de ser um morador conhecido
        /// (sorteado; guardas só quando a perda é de guarda). O diário diz o nome; o item de um
        /// artesão some do comércio por 5 dias. Roll: a rolagem de cada perda (null: do hash).
        /// </summary>
        public static int Lose(EntityManager em, Entity town, int losses, double now, float[] rolls = null)
        {
            if (!em.HasBuffer<TownResident>(town) || losses <= 0) return 0;
            Town t = em.GetComponentData<Town>(town);
            int dead = 0;
            for (int k = 0; k < losses; k++)
            {
                var random = new Random(math.max(1u, math.hash(new int4(t.Location, (int)(now * 3.0), k + 1))));
                float roll = rolls != null && k < rolls.Length ? rolls[k] : random.NextFloat();
                if (roll >= DiplomacyRules.ResidentLossChance) continue;
                DynamicBuffer<TownResident> list = em.GetBuffer<TownResident>(town);
                int alive = 0;
                for (int i = 0; i < list.Length; i++) if (!list[i].Gone && list[i].Role != ResidentRole.Guard) alive++;
                if (alive == 0) break;
                int pick = rolls != null ? 0 : random.NextInt(alive);
                // Forçada a rolagem (testes), o primeiro artesão vivo.
                for (int i = 0; i < list.Length; i++)
                {
                    if (list[i].Gone || list[i].Role == ResidentRole.Guard) continue;
                    if (rolls != null && list[i].Role != ResidentRole.Artisan) continue;
                    if (pick-- > 0) continue;
                    Died(em, town, i, now, "morreu no ataque");
                    dead++;
                    break;
                }
            }
            return dead;
        }

        /// <summary>Um morador conhecido morreu (ou se mudou): o aprendiz assume em 5 dias.</summary>
        public static void Died(EntityManager em, Entity town, int index, double now, string how)
        {
            DynamicBuffer<TownResident> list = em.GetBuffer<TownResident>(town);
            if (index < 0 || index >= list.Length || list[index].Gone) return;
            TownResident r = list[index];
            r.GoneUntil = now + DiplomacyRules.ApprenticeDays * WorldTime.DayLength;
            list[index] = r;
            if (how == null) return;
            Town t = em.GetComponentData<Town>(town);
            string trade = r.Role == ResidentRole.Merchant ? "o mercador" : r.Role == ResidentRole.Guard ? "o guarda" : "o " + Professions.Name(r.Profession).ToLowerInvariant();
            ColonyLog.Post(em, $"{r.Name}, {trade} de {t.Name}, {how}.", MessageKind.Danger);
        }

        /// <summary>A conta do dia: nível que sobe, aprendiz que assume, a lista que cresce com a vila.</summary>
        public static void Daily(EntityManager em, Entity town, double now)
        {
            Ensure(em, town);
            DynamicBuffer<TownResident> list = em.GetBuffer<TownResident>(town);
            Town t = em.GetComponentData<Town>(town);
            for (int i = 0; i < list.Length; i++)
            {
                TownResident r = list[i];
                if (r.Gone && now >= r.GoneUntil)
                {
                    r = Apprentice(r, math.hash(new int4(t.Location, i, (int)(now / 60.0))), now);
                    Unlike(ref r, list, i);
                    if (r.Makes != default)
                        ColonyLog.Post(em, $"{r.Name}, aprendiz de {Professions.Name(r.Profession).ToLowerInvariant()} em {t.Name}, assumiu: {ItemCatalog.Name(r.Makes).ToLowerInvariant()} volta ao comércio.", MessageKind.Trade);
                }
                else if (!r.Gone && r.Level < DiplomacyRules.MostLevel && now >= r.LevelAt)
                {
                    r.Level++;
                    r.LevelAt = now + DiplomacyRules.LevelEveryDays * WorldTime.DayLength;
                }
                list[i] = r;
            }
        }

        public static string RoleName(in TownResident r) => r.Role switch
        {
            ResidentRole.Merchant => "mercador",
            ResidentRole.Guard => "guarda",
            _ => Professions.Name(r.Profession).ToLowerInvariant(),
        };
    }

    /// <summary>A relação com as vilas vizinhas (H3-2): mudanças pelo temperamento do chefe, faixas, o que cada uma abre.</summary>
    public static class Diplomacy
    {
        /// <summary>O estado diplomático da vila (posto se ela não tem: chefe e temperamento do hash do lugar).</summary>
        public static TownDiplomacy Of(EntityManager em, Entity town)
        {
            if (em.HasComponent<TownDiplomacy>(town)) return em.GetComponentData<TownDiplomacy>(town);
            Town t = em.GetComponentData<Town>(town);
            var d = new TownDiplomacy { Chief = TownDiplomacy.RollChief(t.Location), Temper = TownDiplomacy.RollTemper(t.Location), FeudWith = Entity.Null };
            em.AddComponentData(town, d);
            return d;
        }

        public static void Set(EntityManager em, Entity town, in TownDiplomacy d)
        {
            if (em.HasComponent<TownDiplomacy>(town)) em.SetComponentData(town, d);
            else em.AddComponentData(town, d);
        }

        public static string TemperName(Temperament t) => t switch
        {
            Temperament.Generous => "generoso",
            Temperament.Proud => "orgulhoso",
            Temperament.Greedy => "ganancioso",
            _ => "cauteloso",
        };

        /// <summary>O efeito do temperamento, curto.</summary>
        public static string TemperEffect(Temperament t) => t switch
        {
            Temperament.Generous => "ganhos ×1,25",
            Temperament.Proud => "perdas ×1,5 · presente ×2",
            Temperament.Greedy => "presente ×0,5 · foro e pedidos +25%",
            _ => $"aliança só com {DiplomacyRules.CautiousTreatyDays:0} dias de tratado",
        };

        /// <summary>A faixa da relação.</summary>
        public static TownBand Band(in Town t, in TownDiplomacy d, double now)
        {
            if (d.Enemy) return TownBand.War;
            if (t.Relation < DiplomacyRules.RivalsBelow) return TownBand.Rivals;
            if (t.Relation < DiplomacyRules.WaryBelow) return TownBand.Wary;
            if (t.Relation < DiplomacyRules.FriendsFrom) return TownBand.Cordial;
            if (t.Relation < DiplomacyRules.TreatyFrom) return TownBand.Friends;
            if (t.Relation >= DiplomacyRules.AllianceFrom && t.Treaty && TreatyDays(d, now) >= AllianceDays(d)) return TownBand.Alliance;
            return TownBand.Treaty;
        }

        public static TownBand Band(EntityManager em, Entity town) =>
            Band(em.GetComponentData<Town>(town), Of(em, town), Now(em));

        public static string BandName(TownBand b) => b switch
        {
            TownBand.War => "Inimigos",
            TownBand.Rivals => "Rivais",
            TownBand.Wary => "Desconfiados",
            TownBand.Cordial => "Cordiais",
            TownBand.Friends => "Amigos",
            TownBand.Treaty => "Amigos · tratado possível",
            _ => "Aliança possível",
        };

        /// <summary>A faixa numa palavra, para listas.</summary>
        public static string BandShort(TownBand b) => b is TownBand.Treaty or TownBand.Alliance ? BandName(TownBand.Friends) : BandName(b);

        /// <summary>O que a faixa abre, curto.</summary>
        public static string BandOpens(TownBand b) => b switch
        {
            TownBand.War => "guerra sem volta",
            TownBand.Rivals => "sem mascate · patrulha manda de volta",
            TownBand.Wary => "preços piores",
            TownBand.Cordial => "comércio",
            TownBand.Friends => "hospedagem · avisam de orcs",
            TownBand.Treaty => "tratado",
            _ => "aliança",
        };

        public static float TreatyDays(in TownDiplomacy d, double now) => d.TreatySince > 0 ? (float)((now - d.TreatySince) / WorldTime.DayLength) : 0f;
        public static float AllianceDays(in TownDiplomacy d) => d.Temper == Temperament.Cautious ? DiplomacyRules.CautiousTreatyDays : DiplomacyRules.AllianceTreatyDays;

        /// <summary>H3-2: um ponto na área de interesse de uma vila rival ou inimiga (a patrulha dela manda de volta).</summary>
        public static bool RivalLand(EntityManager em, int2 xz, out string name)
        {
            name = null;
            using var q = em.CreateEntityQuery(typeof(Town), typeof(TownDiplomacy));
            if (q.IsEmpty) return false;
            using var towns = q.ToComponentDataArray<Town>(Allocator.Temp);
            using var dips = q.ToComponentDataArray<TownDiplomacy>(Allocator.Temp);
            for (int i = 0; i < towns.Length; i++)
            {
                if (!towns[i].Known || dips[i].Destroyed || (!dips[i].Enemy && towns[i].Relation >= DiplomacyRules.RivalsBelow)) continue;
                if (!Land.InInterest(towns[i], xz)) continue;
                name = towns[i].Name.ToString();
                return true;
            }
            return false;
        }

        /// <summary>H3-2: uma vila amiga (0,35 ou mais, aberta) a até 30 blocos, que hospeda os viajantes do jogador.</summary>
        public static bool Lodges(EntityManager em, int2 xz, out Entity town)
        {
            town = Entity.Null;
            using var q = em.CreateEntityQuery(typeof(Town), typeof(TownDiplomacy));
            if (q.IsEmpty) return false;
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                Town t = em.GetComponentData<Town>(e);
                TownDiplomacy d = em.GetComponentData<TownDiplomacy>(e);
                if (!t.Known || d.Enemy || d.Destroyed || t.Relation < DiplomacyRules.FriendsFrom) continue;
                if (math.distance((float2)xz, (float2)t.Location) > DiplomacyRules.LodgingReach) continue;
                town = e;
                return true;
            }
            return false;
        }

        /// <summary>Quantas vilas são aliadas agora.</summary>
        public static int Allies(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(TownDiplomacy));
            using var all = q.ToComponentDataArray<TownDiplomacy>(Allocator.Temp);
            int n = 0;
            foreach (TownDiplomacy d in all) if (d.Alliance && !d.Enemy) n++;
            return n;
        }

        public static bool Rivals(EntityManager em, Entity town) => Band(em, town) <= TownBand.Rivals;
        public static bool Enemy(EntityManager em, Entity town) => em.HasComponent<TownDiplomacy>(town) && em.GetComponentData<TownDiplomacy>(town).Enemy;

        /// <summary>Uma vila que não negocia agora: inimiga, arrasada ou rival.</summary>
        public static bool Closed(EntityManager em, Entity town, double now)
        {
            TownDiplomacy d = Of(em, town);
            Town t = em.GetComponentData<Town>(town);
            return d.Enemy || d.Destroyed || now < d.RuinUntil || t.Relation < DiplomacyRules.RivalsBelow;
        }

        static double Now(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(WorldTime));
            return q.IsEmpty ? 0 : q.GetSingleton<WorldTime>().Seconds;
        }

        /// <summary>
        /// Muda a relação por um acontecimento: ganhos ×1,25 com chefe generoso, perdas ×1,5 com
        /// orgulhoso (e a postura da vila do jogador nos ganhos, como antes). Inimiga, fica em −1:
        /// nenhum ato muda. Devolve a mudança feita.
        /// </summary>
        public static float Change(EntityManager em, Entity town, float delta)
        {
            if (!em.Exists(town) || !em.HasComponent<Town>(town)) return 0f;
            TownDiplomacy d = Of(em, town);
            Town t = em.GetComponentData<Town>(town);
            if (d.Enemy || d.Destroyed) return 0f;
            float applied = delta > 0f ? delta * (d.Temper == Temperament.Generous ? DiplomacyRules.GenerousGain : 1f) * TownStances.RelationGain(em)
                : delta * (d.Temper == Temperament.Proud ? DiplomacyRules.ProudLoss : 1f);
            float before = t.Relation;
            t.Relation = math.clamp(t.Relation + applied, -1f, 1f);
            em.SetComponentData(town, t);
            return t.Relation - before;
        }

        /// <summary>A volta diária para 0 (a relação não sobe mais sozinha).</summary>
        public static float Drift(float relation) =>
            relation > 0f ? math.max(0f, relation - DiplomacyRules.DriftPerDay) : math.min(0f, relation + DiplomacyRules.DriftPerDay);

        /// <summary>Um presente chegou (H3-2): a relação pelo valor; na rixa, 30 moedas ou mais contam para mediar.</summary>
        public static float Gift(EntityManager em, Entity town, int value)
        {
            TownDiplomacy d = Of(em, town);
            if (d.FeudWith != Entity.Null && value >= DiplomacyRules.MediationGift)
            {
                d.FeudGift = true;
                Set(em, town, d);
            }
            return Change(em, town, GiftGain(value, d.Temper));
        }

        /// <summary>
        /// Um personagem da vila caiu (H3-2): guarda aliado em ajuda, −0,05; enviado morto em terra
        /// do jogador (a até 100 blocos de um assentamento), −0,10.
        /// </summary>
        public static void NeighbourFell(EntityManager em, Entity v, in NeighbourFolk f, double now)
        {
            if (!em.Exists(f.Town) || !em.HasComponent<Town>(f.Town)) return;
            if (em.HasComponent<AllyGuard>(v)) Change(em, f.Town, -DiplomacyRules.GuardFallenRelation);
            // Quem busca a parte da divisão (M-028) é da caravana, não um enviado.
            bool envoy = em.HasComponent<Envoy>(v) && em.GetComponentData<Envoy>(v).Kind != EnvoyKind.Collect;
            if (!envoy && em.HasComponent<OnJourney>(v))
            {
                Entity g = em.GetComponentData<OnJourney>(v).Group;
                envoy = em.Exists(g) && em.HasComponent<EnvoyTrip>(g) && em.GetComponentData<EnvoyTrip>(g).Kind != EnvoyKind.Collect;
            }
            if (!envoy) return;
            float3 at = Travel.PositionOf(em, v);
            using var q = em.CreateEntityQuery(typeof(Settlement));
            using var all = q.ToEntityArray(Allocator.Temp);
            bool ours = math.distance(at.xz, (float2)Banners.HomeCell(em).xz) <= DiplomacyRules.EnvoyKilledReach;
            foreach (Entity s in all)
                if (math.distance(at.xz, (float2)em.GetComponentData<Settlement>(s).Centre.xz) <= DiplomacyRules.EnvoyKilledReach) ours = true;
            if (ours) Change(em, f.Town, -DiplomacyRules.EnvoyKilled);
        }

        /// <summary>O valor de um presente: o do item; a relíquia vale 200 de presente (H4-1), a joia o dela.</summary>
        public static int GiftValue(Item item, int count) =>
            item == Item.Relic ? CaveRules.RelicGift * count : (int)math.round(ItemCatalog.Value(item) * count);

        /// <summary>Quanto um presente de tantas moedas de valor soma: 0,01 a cada 10, até 0,15; orgulhoso ×2, ganancioso ×0,5.</summary>
        public static float GiftGain(int value, Temperament temper)
        {
            float gain = math.min(DiplomacyRules.GiftMost, value / 10 * DiplomacyRules.GiftPer10Coins);
            return gain * (temper == Temperament.Proud ? DiplomacyRules.ProudGift : temper == Temperament.Greedy ? DiplomacyRules.GreedyGift : 1f);
        }
    }
}
