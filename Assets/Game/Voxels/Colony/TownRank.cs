using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>The village's highest title so far. Once reached, kept.</summary>
    public struct ColonyRank : IComponentData
    {
        public int Rank;
        /// <summary>The points at the last count, for the clock's bar.</summary>
        public int Points;
        /// <summary>The rank whose missing landmark was last pointed out (so it is said once).</summary>
        public int ToldLandmarkFor;
    }

    /// <summary>The ways a village can grow (the Stonehearth's paths), one chosen at each new
    /// title from the herald's offer, each with a lasting bonus.</summary>
    public enum TownPath : byte
    {
        /// <summary>Spirits: everyone a little happier, festivals at half price.</summary>
        Cozy = 0,
        /// <summary>Craft: better pieces more often, and the strongbox earns a little each day.</summary>
        Craft = 1,
        /// <summary>Commerce: traders come more often, travellers too.</summary>
        Commerce = 2,
        /// <summary>H3-3 · Bastião: aviso de ataque mais cedo, "Vigília longa" mais tarde, portas mais duras.</summary>
        Bastion = 3,
        /// <summary>H3-3 · Expansão: um assentamento a mais, carta de cidade mais cedo, condutor mais rápido nas obras da estrada.</summary>
        Expansion = 4,
    }

    public struct ColonyPaths : IComponentData
    {
        /// <summary>Paths chosen, one bit each.</summary>
        public int Chosen;
        /// <summary>Choices the herald is waiting for (one per new title).</summary>
        public int Pending;
        public int LastInterestDay;
        /// <summary>How the village deals with the world, chosen once from the first title on.</summary>
        public TownStance Stance;
        public TownGovernment Government;
    }

    /// <summary>
    /// The village's stance towards the world (chosen once, at the first new title): it shapes how
    /// the neighbouring towns, their traders and the orcs deal with it. Each has a gain and a cost.
    /// </summary>
    public enum TownStance : byte
    {
        None = 0,
        /// <summary>Pacífica: friendships grow faster and the orcs come less often; traders pay a little less.</summary>
        Peaceful = 1,
        /// <summary>Mercante: better prices and more traders; an unanswered request hurts twice as much.</summary>
        Merchant = 2,
        /// <summary>Fortaleza: beating the orcs makes every known town a friend; the orcs come more often, traders less.</summary>
        Stronghold = 3,
    }

    public static class TownStances
    {
        public const int Count = 3;
        /// <summary>The title from which the stance can be chosen (Aldeia).</summary>
        public const int FromRank = 1;

        public static string Name(TownStance s) => s switch
        {
            TownStance.Peaceful => "Vila pacífica",
            TownStance.Merchant => "Vila mercante",
            TownStance.Stronghold => "Vila fortaleza",
            _ => "Sem postura",
        };

        public static string Gain(TownStance s) => s switch
        {
            TownStance.Peaceful => "amizade com as cidades cresce 50% mais rápido; ataques de orcs 50% mais espaçados",
            TownStance.Merchant => "compra 10% mais barato e vende 10% mais caro; mercadores vêm 20% mais vezes",
            TownStance.Stronghold => "cada vitória sobre os orcs (chefe derrotado ou resgate) deixa todas as cidades conhecidas mais amigas",
            _ => "",
        };

        public static string Cost(TownStance s) => s switch
        {
            TownStance.Peaceful => "sem escolta, os mercadores pagam 5% menos pelo que você vende",
            TownStance.Merchant => "um pedido de cidade sem resposta pesa o dobro na amizade",
            TownStance.Stronghold => "os orcs veem a vila como rival e atacam 15% mais vezes; mercadores vêm 15% menos",
            _ => "",
        };

        /// <summary>How the neighbours speak of the village (Vizinhos, the town window).</summary>
        public static string Reputation(TownStance s) => s switch
        {
            TownStance.Peaceful => "As cidades vizinhas veem a vila como um lugar tranquilo e acolhedor.",
            TownStance.Merchant => "As cidades vizinhas conhecem a vila pelo mercado e pelos bons negócios.",
            TownStance.Stronghold => "As cidades vizinhas contam com a vila para segurar os orcs da região.",
            _ => "A vila ainda não tem fama entre as cidades vizinhas.",
        };

        public static TownStance Of(EntityManager em) => TownPaths.Of(em).Stance;

        public static bool CanChoose(EntityManager em) => Of(em) == TownStance.None && TownRanks.Of(em).Rank >= FromRank;

        /// <summary>Take a stance (once: it cannot be changed).</summary>
        public static bool Choose(EntityManager em, TownStance s)
        {
            if (s == TownStance.None || !CanChoose(em)) return false;
            ColonyPaths paths = TownPaths.Of(em);
            paths.Stance = s;
            TownPaths.Set(em, paths);
            ColonyLog.Post(em, $"A vila agora é uma {Name(s).ToLowerInvariant()}: {Gain(s)}.", MessageKind.Goal);
            return true;
        }

        /// <summary>Times the usual friendship a deed with a town earns.</summary>
        public static float RelationGain(EntityManager em)
        {
            ColonyPaths paths = TownPaths.Of(em);
            return (paths.Stance == TownStance.Peaceful ? 1.5f : 1f) * TownGovernments.RelationFactor(paths.Government);
        }
        /// <summary>Times the usual friendship lost to an unanswered request.</summary>
        public static float UnansweredFactor(EntityManager em) => Of(em) == TownStance.Merchant ? 2f : 1f;
        /// <summary>Times the usual price paid to a trader.</summary>
        public static float BuyFactor(EntityManager em)
        {
            ColonyPaths paths = TownPaths.Of(em);
            return (paths.Stance == TownStance.Merchant ? 0.9f : 1f) * TownGovernments.BuyFactor(paths.Government);
        }
        /// <summary>Times the usual price a trader pays.</summary>
        public static float SellFactor(EntityManager em)
        {
            ColonyPaths paths = TownPaths.Of(em);
            float stance = paths.Stance switch
            {
                TownStance.Merchant => 1.1f,
                TownStance.Peaceful => 0.95f,
                _ => 1f,
            };
            return stance * TownGovernments.SellFactor(paths.Government);
        }
        /// <summary>Times the usual wait between traders.</summary>
        public static float VisitFactor(EntityManager em) => Of(em) switch
        {
            TownStance.Merchant => 0.8f,
            TownStance.Stronghold => 1.15f,
            _ => 1f,
        };
        /// <summary>Times the usual wait between raids.</summary>
        public static float RaidSpacing(EntityManager em) => Of(em) switch
        {
            TownStance.Peaceful => 1.5f,
            TownStance.Stronghold => 0.85f,
            _ => 1f,
        };

        /// <summary>Word spreads after defeating an orc chief or rescuing captives.</summary>
        public static void OnVictory(EntityManager em)
        {
            ColonyPaths paths = TownPaths.Of(em);
            float gain = (paths.Stance == TownStance.Stronghold ? 0.10f : 0f) + TownGovernments.VictoryBonus(paths.Government);
            if (gain <= 0f) return;
            using var q = em.CreateEntityQuery(typeof(Town));
            using var towns = q.ToEntityArray(Allocator.Temp);
            int told = 0;
            foreach (Entity e in towns)
            {
                Town t = em.GetComponentData<Town>(e);
                if (!t.Known || Diplomacy.Enemy(em, e)) continue; // H3-2: inimiga fica em −1
                t.Relation = math.min(1f, t.Relation + gain);
                em.SetComponentData(e, t);
                told++;
            }
            if (told > 0) ColonyLog.Post(em, "As cidades vizinhas souberam da vitória sobre os orcs e confiam mais na vila.", MessageKind.Trade);
        }
    }

    public static class TownPaths
    {
        /// <summary>H3-3: os caminhos que existem (cinco); a vila escolhe GovernmentRules.MostPaths (três).</summary>
        public const int Count = 5;

        public static string Name(TownPath p) => p switch
        {
            TownPath.Cozy => "Aconchego",
            TownPath.Craft => "Ofício",
            TownPath.Bastion => "Bastião",
            TownPath.Expansion => "Expansão",
            _ => "Comércio",
        };

        public static string Description(TownPath p) => p switch
        {
            TownPath.Cozy => "Mais ânimo, descanso 20% mais rápido e festas pela metade do preço",
            TownPath.Craft => "Produção 20% mais rápida, mais peças finas e juros de 2% ao dia",
            TownPath.Bastion => $"Aviso de ataque {GovernmentRules.BastionWarnHours:0} horas mais cedo, Vigília longa só depois de {GovernmentRules.BastionVigilHours:0} horas, portas e portões {(GovernmentRules.BastionForceFactor - 1f) * 100f:0}% mais difíceis de arrombar",
            TownPath.Expansion => $"{GovernmentRules.ExpansionPosts} assentamentos em vez de {OutpostRules.MostPosts}, carta de cidade com {GovernmentRules.ExpansionCharterDays:0} dias de posto, condutor abre degraus e trilha {(GovernmentRules.ExpansionWorkFactor - 1f) * 100f:0}% mais rápido",
            _ => "Visitas mais frequentes e pedidos com bônus de 25%. Um vizinho disponível antecipa a próxima visita",
        };

        /// <summary>Caminhos já escolhidos.</summary>
        public static int ChosenCount(EntityManager em) => math.countbits(Of(em).Chosen);

        /// <summary>Escolhas que ainda faltam na partida (as pendentes e as dos títulos que virão).</summary>
        public static int Left(EntityManager em) => GovernmentRules.MostPaths - ChosenCount(em);

        // ------------------------------------------------------------------ H3-3: o que Bastião e Expansão mudam

        /// <summary>Assentamentos além da vila: 3, ou 4 com Expansão.</summary>
        public static int MostOutposts(EntityManager em) => Has(em, TownPath.Expansion) ? GovernmentRules.ExpansionPosts : OutpostRules.MostPosts;

        /// <summary>Dias de posto que a carta de cidade pede: 15, ou 10 com Expansão.</summary>
        public static float CharterAgeDays(EntityManager em) => Has(em, TownPath.Expansion) ? GovernmentRules.ExpansionCharterDays : CityRules.CharterAgeDays;

        /// <summary>O condutor abre degraus e trilha mais rápido com Expansão (vezes).</summary>
        public static float DriverWorkFactor(EntityManager em) => Has(em, TownPath.Expansion) ? GovernmentRules.ExpansionWorkFactor : 1f;

        /// <summary>Horas a mais de aviso de ataque com Bastião.</summary>
        public static float ExtraWarningHours(EntityManager em) => Has(em, TownPath.Bastion) ? GovernmentRules.BastionWarnHours : 0f;

        /// <summary>Horas convocada até a "Vigília longa": 4, ou 8 com Bastião.</summary>
        public static float VigilHours(EntityManager em) => Has(em, TownPath.Bastion) ? GovernmentRules.BastionVigilHours : MilitiaRules.VigilHours;

        /// <summary>Vezes o tempo de arrombar porta e portão: 1, ou 1,25 com Bastião.</summary>
        public static float ForceFactor(EntityManager em) => Has(em, TownPath.Bastion) ? GovernmentRules.BastionForceFactor : 1f;

        public static ColonyPaths Of(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            return em.HasComponent<ColonyPaths>(colony) ? em.GetComponentData<ColonyPaths>(colony) : default;
        }

        public static void Set(EntityManager em, ColonyPaths p)
        {
            Entity colony = Colony.Ensure(em);
            if (em.HasComponent<ColonyPaths>(colony)) em.SetComponentData(colony, p);
            else em.AddComponentData(colony, p);
        }

        public static bool Has(EntityManager em, TownPath p) => (Of(em).Chosen & (1 << (int)p)) != 0;

        /// <summary>Answer the herald: take a path not chosen yet.</summary>
        public static bool Choose(EntityManager em, TownPath p)
        {
            ColonyPaths paths = Of(em);
            int bit = 1 << (int)p;
            if ((int)p < 0 || (int)p >= Count || paths.Pending <= 0 || (paths.Chosen & bit) != 0) return false;
            if (math.countbits(paths.Chosen) >= GovernmentRules.MostPaths) return false; // H3-3: três de cinco
            paths.Chosen |= bit;
            paths.Pending--;
            Set(em, paths);
            if (p == TownPath.Commerce) InvitePartner(em);
            ColonyLog.Post(em, $"A vila seguiu o caminho do {Name(p)}: {Description(p)}.", MessageKind.Goal);
            return true;
        }

        public static int Reward(Item item, int count, bool commerce)
        {
            int coins = (int)(ItemCatalog.Value(item) * count * 1.6f) + 10;
            return commerce ? coins + coins / 4 : coins;
        }

        static void InvitePartner(EntityManager em)
        {
            double now = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;
            using var q = em.CreateEntityQuery(typeof(Town));
            using var towns = q.ToEntityArray(Allocator.Temp);
            Entity best = Entity.Null;
            float relation = -0.5f;
            foreach (var e in towns)
            {
                var t = em.GetComponentData<Town>(e);
                if (!t.Known || t.Relation <= relation || em.Exists(t.Trader) || t.RequestCount > 0) continue;
                best = e;
                relation = t.Relation;
            }
            if (best == Entity.Null) return;
            var town = em.GetComponentData<Town>(best);
            town.NextTrader = math.min(town.NextTrader, now + WorldTime.DayLength * 0.15);
            town.RequestItem = town.Wants1;
            town.RequestCount = 4;
            town.RequestReward = Reward(town.RequestItem, town.RequestCount, true);
            town.RequestUntil = now + WorldTime.DayLength * 2;
            em.SetComponentData(best, town);
            ColonyLog.Post(em, $"{town.Name} pede 4 {ItemCatalog.Name(town.RequestItem).ToLowerInvariant()} por {town.RequestReward} moedas.", MessageKind.Trade);
        }

        /// <summary>The Craft path: the strongbox earns 2% a day (paid once a day).</summary>
        public static void PayInterest(EntityManager em)
        {
            if (!Has(em, TownPath.Craft)) return;
            Entity colony = Colony.Ensure(em);
            int day = em.GetComponentData<WorldTime>(colony).Day;
            ColonyPaths paths = Of(em);
            if (paths.LastInterestDay >= day) return;
            paths.LastInterestDay = day;
            Set(em, paths);
            Treasury money = em.GetComponentData<Treasury>(colony);
            money.Coins += money.Coins / 50;
            em.SetComponentData(colony, money);
        }
    }

    /// <summary>What the village's points are made of: people, finished houses, the stock's
    /// worth, the goals met and how happy everyone is.</summary>
    public struct TownScore
    {
        public int People, Houses, StockValue, Goals, Monuments;
        /// <summary>H4-1: relíquias expostas em pedestais.</summary>
        public int Relics;
        /// <summary>H4-6: o crânio do dragão exposto.</summary>
        public int Skulls;
        public float Mood;
        /// <summary>H3-1: os pontos que vêm das cidades ligadas (metade dos de cada uma).</summary>
        public int FromCities;

        public const int PerPerson = 20, PerHouse = 40, PerGoal = 15, ForMood = 60, StockDivisor = 10, PerMonument = 60;

        public int FromPeople => People * PerPerson;
        public int FromHouses => Houses * PerHouse;
        public int FromStock => StockValue / StockDivisor;
        public int FromGoals => Goals * PerGoal;
        public int FromMood => (int)math.round(Mood * ForMood);
        public int FromMonuments => Monuments * PerMonument + Skulls * DragonRules.SkullRank;
        public int FromRelics => Relics * CaveRules.PedestalRank;
        public int Total => FromPeople + FromHouses + FromStock + FromGoals + FromMood + FromMonuments + FromRelics + FromCities;

        /// <summary>
        /// Os pontos da capital: o que é dela (tudo o que não é de uma cidade: a vila e os postos), mais
        /// metade da pontuação própria de cada cidade ligada (H3-1). A gente de uma cidade não conta
        /// direto na capital; a de uma cidade desligada não conta em lugar nenhum.
        /// </summary>
        public static TownScore Compute(EntityManager em)
        {
            HashSet<Entity> cities = Cities.CityPlaces(em);
            var map = new SettlementMap();
            if (cities.Count > 0) map.Refresh(em);
            TownScore score = Part(em, map, cities, Entity.Null);
            score.Relics = DeepCaveSystem.RelicsShown(em);
            ColonyStock stock = Colony.Stock(em);
            score.StockValue = Worth(stock);
            Entity colony = Colony.Ensure(em);
            if (em.HasComponent<ColonyMilestones>(colony))
            {
                ColonyMilestones reached = em.GetComponentData<ColonyMilestones>(colony);
                for (int g = 0; g < Milestones.All.Length; g++) if (reached.Has(g)) score.Goals++;
            }
            if (cities.Count > 0)
                foreach (Entity post in Cities.All(em))
                    score.FromCities += Cities.Share(em, post);
            return score;
        }

        /// <summary>H3-1: a pontuação própria de uma cidade: casas, estoque, humor, gente e monumentos dela.</summary>
        public static TownScore OfPlace(EntityManager em, Entity place)
        {
            var map = new SettlementMap();
            map.Refresh(em);
            TownScore score = Part(em, map, Cities.CityPlaces(em), place);
            score.StockValue = Worth(Settlements.Stock(em, place));
            return score;
        }

        static int Worth(in ColonyStock stock)
        {
            int value = 0;
            for (int i = 0; i < ColonyStock.ItemCount; i++)
                if (ItemCatalog.IsDefined((Item)i)) value += stock.Get((Item)i) * ItemCatalog.Value((Item)i);
            return value;
        }

        /// <summary>Gente, casas e monumentos de um lugar: só a cidade (place), ou, com Null, tudo o que não é de cidade nenhuma.</summary>
        static TownScore Part(EntityManager em, SettlementMap map, HashSet<Entity> cities, Entity place)
        {
            var score = new TownScore();
            bool split = cities.Count > 0;
            Entity village = Colony.Ensure(em);
            bool Counts(Entity owner) => !split ? place == Entity.Null : place == Entity.Null ? !cities.Contains(owner) : owner == place;
            float mood = 0f;
            using (var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerNeeds)))
            using (var people = q.ToEntityArray(Allocator.Temp))
            using (var villagers = q.ToComponentDataArray<Villager>(Allocator.Temp))
            using (var needs = q.ToComponentDataArray<VillagerNeeds>(Allocator.Temp))
                for (int i = 0; i < villagers.Length; i++)
                {
                    if (villagers[i].IsTrader) continue;
                    Entity home = split && em.HasComponent<Home>(people[i]) ? em.GetComponentData<Home>(people[i]).Settlement : village;
                    if (!Counts(home)) continue;
                    score.People++;
                    mood += needs[i].Mood;
                }
            score.Mood = score.People > 0 ? mood / score.People : 0f;
            using (var q = em.CreateEntityQuery(typeof(ConstructionSite)))
            using (var siteEntities = q.ToEntityArray(Allocator.Temp))
            using (var sites = q.ToComponentDataArray<ConstructionSite>(Allocator.Temp))
                for (int i = 0; i < sites.Length; i++)
                {
                    ConstructionSite s = sites[i];
                    if (s.Mining || s.Status != SiteStatus.Complete || s.Total <= 40) continue;
                    if (split && !Counts(map.Of(SiteSpot(em, siteEntities[i])))) continue;
                    if (!split && place != Entity.Null) continue;
                    score.Houses++;
                }
            using (var q = em.CreateEntityQuery(typeof(Hearth.Voxels.Mechanics.MechanicalPart)))
            using (var parts = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in parts)
                {
                    var part = em.GetComponentData<Hearth.Voxels.Mechanics.MechanicalPart>(e);
                    if (!Hearth.Voxels.Mechanics.PartCatalog.IsMonument(part.Kind) || !Hearth.Voxels.Mechanics.MechanicsSystem.IsBuilt(em, e)) continue;
                    if (split ? !Counts(map.Of(part.Anchor)) : place != Entity.Null) continue;
                    if (part.Kind == Hearth.Voxels.Mechanics.PartKind.DragonSkull) score.Skulls++;
                    else score.Monuments++;
                }
            return score;
        }

        /// <summary>Onde fica uma obra: o canto do cômodo, ou o primeiro bloco.</summary>
        static int3 SiteSpot(EntityManager em, Entity site)
        {
            if (em.HasComponent<BuildingSpec>(site)) return em.GetComponentData<BuildingSpec>(site).Room.Corner;
            if (em.HasBuffer<BuildTask>(site))
            {
                DynamicBuffer<BuildTask> tasks = em.GetBuffer<BuildTask>(site, true);
                if (tasks.Length > 0) return tasks[0].Voxel;
            }
            return int3.zero;
        }
    }

    public static class TownRanks
    {
        public const int City = 3;
        public const int RegionalCenter = 4;
        public const int RegionalSatellites = 2;
        public static readonly string[] Names = { "Acampamento", "Aldeia", "Vila", "Cidade", "Centro Regional" };
        /// <summary>Points each title starts at.</summary>
        public static readonly int[] From = { 0, 220, 650, 1600, 2800 };
        /// <summary>Coins paid on reaching each title.</summary>
        public static readonly int[] Reward = { 0, 50, 150, 400, 800 };

        public static int Top => Names.Length - 1;

        /// <summary>The landmark a title needs built: the village hearth for a hamlet, a shrine after.</summary>
        public static Hearth.Voxels.Mechanics.PartKind Landmark(int rank) =>
            rank <= 1 ? Hearth.Voxels.Mechanics.PartKind.VillageHearth : Hearth.Voxels.Mechanics.PartKind.Shrine;

        /// <summary>The first title needs no landmark: the village starts with its hearth.</summary>
        public static bool NeedsLandmark(int rank) => rank >= 2;

        static bool Built(EntityManager em, Hearth.Voxels.Mechanics.PartKind kind)
        {
            using var q = em.CreateEntityQuery(typeof(Hearth.Voxels.Mechanics.MechanicalPart));
            using var parts = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in parts)
                if (em.GetComponentData<Hearth.Voxels.Mechanics.MechanicalPart>(e).Kind == kind && Hearth.Voxels.Mechanics.MechanicsSystem.IsBuilt(em, e)) return true;
            return false;
        }

        /// <summary>The highest title the village's landmarks allow.</summary>
        public static int LandmarkLimit(EntityManager em) => Built(em, Landmark(2)) ? Top : 1;

        /// <summary>H3-1: o Centro Regional pede 2 cidades ligadas à capital.</summary>
        public static string RegionalRequirement(EntityManager em)
        {
            int linked = Cities.LinkedCount(em);
            return linked < RegionalSatellites ? $"Cidades ligadas: {linked}/{RegionalSatellites}." : null;
        }

        public static int RankOf(int points)
        {
            int rank = 0;
            for (int r = 1; r < From.Length; r++) if (points >= From[r]) rank = r;
            return rank;
        }

        /// <summary>Share of the way from this title to the next (1 at the top).</summary>
        public static float Progress(int rank, int points) =>
            rank >= Top ? 1f : math.saturate((points - From[rank]) / (float)(From[rank + 1] - From[rank]));

        public static ColonyRank Of(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            return em.HasComponent<ColonyRank>(colony) ? em.GetComponentData<ColonyRank>(colony) : default;
        }

        /// <summary>Count the points; a higher title is reached (never lost), posted in the diary
        /// and paid for.</summary>
        public static void Update(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            if (!em.HasComponent<ColonyRank>(colony)) em.AddComponent<ColonyRank>(colony);
            ColonyRank rank = em.GetComponentData<ColonyRank>(colony);
            rank.Points = TownScore.Compute(em).Total;
            int byPoints = RankOf(rank.Points);
            int reached = math.min(byPoints, LandmarkLimit(em));
            int satellites = reached >= RegionalCenter && rank.Rank < RegionalCenter ? Cities.LinkedCount(em) : RegionalSatellites;
            bool lacksSatellites = satellites < RegionalSatellites;
            if (lacksSatellites) reached = City;
            if (byPoints > rank.Rank && reached <= rank.Rank && rank.ToldLandmarkFor != rank.Rank + 1)
            {
                // Points enough, but the title wants its landmark first: said once.
                rank.ToldLandmarkFor = rank.Rank + 1;
                string missing = lacksSatellites ? $"precisa de mais {(RegionalSatellites - satellites == 1 ? "uma cidade ligada" : $"{RegionalSatellites - satellites} cidades ligadas")} à capital"
                    : $"falta o marco {Hearth.Voxels.Mechanics.PartCatalog.Name(Landmark(rank.Rank + 1))} (Colocar › Marcos)";
                ColonyLog.Post(em, $"A vila já tem pontos para ser {Article(rank.Rank + 1)} {Names[rank.Rank + 1]} e {missing}.", MessageKind.Goal);
            }
            // H1-4: no title is reached while the banner is out of its place.
            while (rank.Rank < reached && !Banners.Lost(em))
            {
                rank.Rank++;
                ColonyPaths paths = TownPaths.Of(em);
                bool pathAvailable = math.countbits(paths.Chosen) + paths.Pending < GovernmentRules.MostPaths; // H3-3: três de cinco
                if (pathAvailable)
                {
                    paths.Pending++;
                    TownPaths.Set(em, paths);
                }
                if (em.HasComponent<Treasury>(colony))
                {
                    Treasury money = em.GetComponentData<Treasury>(colony);
                    money.Coins += Reward[rank.Rank];
                    em.SetComponentData(colony, money);
                }
                string next = (pathAvailable ? " Um arauto espera a escolha do caminho em Cidade › Geral." : "")
                    + (rank.Rank == City && TownGovernments.Of(em) == TownGovernment.None ? " Escolha o governo em Cidade › Geral." : ""); // H3-3: o governo vem na Cidade
                ColonyLog.Post(em, $"A vila cresceu e agora é {Article(rank.Rank)} {Names[rank.Rank]}! (+{Reward[rank.Rank]} moedas){next}", MessageKind.Goal);
                if (rank.Rank == TownStances.FromRank && TownStances.Of(em) == TownStance.None)
                    ColonyLog.Post(em, "Chegou a hora de decidir como a vila trata o mundo: pacífica, mercante ou fortaleza (Cidade › Geral).", MessageKind.Goal);
            }
            em.SetComponentData(colony, rank);
            TownPaths.PayInterest(em);
        }

        static string Article(int rank) => rank is 0 or RegionalCenter ? "um" : "uma";
    }

    /// <summary>Counts the village's points every couple of seconds.</summary>
    [UpdateInGroup(typeof(VoxelWorldSystemGroup))]
    [UpdateAfter(typeof(MilestoneSystem))]
    public partial class TownRankSystem : SystemBase
    {
        int _frames;

        protected override void OnCreate() => RequireForUpdate<ColonyBanner>();

        protected override void OnUpdate()
        {
            if (_frames++ % 60 != 0) return;
            TownRanks.Update(EntityManager);
        }
    }
}
