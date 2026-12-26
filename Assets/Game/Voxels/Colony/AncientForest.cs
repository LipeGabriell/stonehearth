using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Os números da floresta ancestral e do Druida (H4-5).</summary>
    public static class ForestRules
    {
        // ------------------------------------------------------------ Favor
        public const int FavorMin = -100, FavorMax = 100;
        public const int FellAncient = -15, TapWithoutFavor = -5, KillWhiteDeer = -10, KillGuardian = -20;
        public const int FellCommon = -2, HuntCommon = -1, LavaPerDay = -20;
        public const int PlantSapling = 1, PlantPerDay = 3, Offering = 5, KillOrc = 3, HealLand = 5, KillHeart = 30;
        /// <summary>Derrubar a muda ancestral crescida (na vila).</summary>
        public const int FellAncientSapling = -30;
        public const int BreakGuardPact = -50, MissBranchOffering = -10;
        /// <summary>O Favor volta tanto por dia na direção de 0.</summary>
        public const int DecayPerDay = 1;

        // Faixas: Hostil até −40, Arisca até −10, Indiferente até 39, Amiga até 79, Guardiã de 80.
        public const int HostileTo = -40, WaryTo = -10, FriendlyFrom = 40, GuardianFrom = 80;
        /// <summary>Seiva sem custo, receitas, cervo que não foge, fadas e pacto: Amiga em diante.</summary>
        public const int TapFreeFrom = FriendlyFrom, RecipeFrom = FriendlyFrom, BalmFrom = 60, SaplingFrom = 60, PactFrom = FriendlyFrom, DruidFrom = GuardianFrom;

        // ------------------------------------------------------------ perder-se
        /// <summary>Chance por hora de jogo de quem está dentro se perder.</summary>
        public const float LostPerHourHostile = 0.2f, LostPerHourWary = 0.1f;

        // ------------------------------------------------------------ recursos
        public const int AncientLogsMin = 40, AncientLogsMax = 80;
        /// <summary>Derrubar uma árvore ancestral leva tantas vezes o tempo de uma comum.</summary>
        public const float FellTimes = 10f;
        public const int BranchesMin = 2, BranchesMax = 4, PactBranches = 5;
        /// <summary>Galhos caídos que ninguém buscou: acima disto não caem mais.</summary>
        public const int BranchesLyingMax = 16;
        public const float SapEveryDays = 3f, TapSeconds = 8f;
        public const float MoonflowerBackDays = 4f, PickSeconds = 2f;
        public const float SaplingEveryDays = 20f;
        /// <summary>Toco de árvore comum dentro da floresta vira muda sozinho.</summary>
        public const float StumpDays = 2f;
        /// <summary>Offering: 10 de comida, ou 5 de mel, ou 1 poção.</summary>
        public const int OfferFood = 10, OfferHoney = 5, OfferPotion = 1;
        public const float TalkSeconds = 3f;

        // ------------------------------------------------------------ muda ancestral na vila
        public const float SaplingGrowDays = 20f;
        public const float ShadeReach = 10f, ShadeGrowth = 1.2f, ShadeSeen = 6f;
        public const int SaplingLogs = 6;
        /// <summary>Fadas (Amiga em diante): a lavoura dentro da floresta cresce tanto mais, e a muda ancestral também.</summary>
        public const float FairyGrowth = 1.2f;

        // ------------------------------------------------------------ criaturas
        public const int GuardiansMin = 3, GuardiansMax = 5;
        public const float GuardianHealth = 100f, GuardianAttack = 4f, GuardianDefense = 2f, GuardianSpeed = 1.6f;
        public const float GuardianReach = 30f, GuardianHitEvery = 2.4f, GuardianHitWeight = 1.8f;
        public const float GuardianRegrowDays = 30f;
        public const int GuardianLogs = 20;
        /// <summary>Arisca: quem perde a ferramenta fica tanto sem agir.</summary>
        public const float DisarmSeconds = 5f;
        /// <summary>Pacto da guarda: assentamento a até tanto da borda da floresta.</summary>
        public const float GuardPactReach = 200f;
        /// <summary>Orc a até tanto do assentamento defendido: o guardião do pacto ainda tem luta ali.</summary>
        public const float GuardianFightReach = 60f;
        public const int WhiteDeerMin = 2, WhiteDeerMax = 4, BoarsMin = 4, BoarsMax = 7;
        public const float WhiteDeerHealth = 20f, WhiteDeerDefense = 0.5f;
        public const float BoarHealth = 28f, BoarAttack = 3f, BoarDefense = 1f, BoarReach = 4f;
        public const float BoarRegrowDays = 5f;
        public const int WhiteDeerMeat = 3, BoarMeat = 3;
        public const float SawDeerAgainDays = 10f, SawDeerReach = 14f;
        /// <summary>Corpos só a até tanto de alguém (BASE-1: criatura só em área carregada e vista).</summary>
        public const float FaunaNear = 45f;

        // ------------------------------------------------------------ poções
        public const float MoonTeaRest = 2f;
        public const float BalmHours = 1f;

        // ------------------------------------------------------------ o Druida
        public const float RiteDays = 3f, RiteRetryDays = 5f, DruidAgainDays = 20f;
        public const int RiteFood = 6, StaffLogs = 2;
        /// <summary>O cajado de um Druida morto fica no chão tantos dias; depois volta para a árvore-mãe.</summary>
        public const double StaffDays = 3.0;
        public const float VigorMax = 100f, VigorPerHour = 10f, VigorStart = 50f;
        public const float WolfCost = 20f, WolfPerHour = 5f, BearCost = 25f, BearPerHour = 8f;
        public const float DeerCost = 15f, DeerPerHour = 3f, OwlCost = 15f, OwlPerHour = 6f;
        public const float GrowCost = 15f, CalmCost = 20f, HealLandCost = 30f;
        public const float WolfAttack = 4f, WolfHealth = 1.5f, WolfWalk = 1.5f;
        public const float BearAttack = 5f, BearDefense = 2f, BearHealth = 2.5f, BearWalk = 0.8f;
        public const float DeerWalk = 1.8f;
        public const float OwlSpeed = 6f, OwlHeight = 12f, OwlSight = 20f;
        public const int GrowCells = 9;
        public const float CalmSeconds = 60f, PowerReach = 6f, CastSeconds = 2f;
        public const float HealLandRadius = 6f, HealLandDays = 5f;
        /// <summary>Fora das formas, cura como um curandeiro de nível 2 (experiência).</summary>
        public const int HealerLevelXp = TradeLevels.ExperiencedAt;
        public const float AutoGrowAbove = 80f;
        /// <summary>O bosque do druida: a pedra de pé com tantas árvores vivas a tantos blocos, uma delas a muda ancestral crescida.</summary>
        public const int GroveTrees = 6;
        public const float GroveReach = 10f;
    }

    public enum ForestMood : byte { Hostile, Wary, Indifferent, Friendly, Guardian }

    /// <summary>O que um aldeão vai fazer no círculo de pedras. Salvo pelo número.</summary>
    public enum SpiritAsk : byte { Listen, Offering, Recipe, Sapling, PactGuard, PactBranches, Druid }

    /// <summary>A floresta ancestral do mundo como números (vale com ou sem o terreno carregado).</summary>
    public struct ForestState : IComponentData
    {
        public bool Placed;
        public int Favor;
        /// <summary>Alguém já falou com o espírito: o jogador conhece o Favor.</summary>
        public bool Known;
        /// <summary>Alguém já entrou na floresta.</summary>
        public bool Found;
        public ForestMood Mood;
        public int LastDay;
        public int PlantDay, PlantedToday;
        /// <summary>O dia da última oferenda (0: nenhuma).</summary>
        public int OfferDay;
        public bool PactGuard, PactBranches;
        public double BranchesDue;
        public int BranchMisses;
        /// <summary>Receitas ensinadas: bit 1 chá da lua, bit 2 bálsamo de seiva.</summary>
        public byte Taught;
        public bool SaplingGiven;
        public double NextSapling;
        public int WhiteDeer, Boars, BoarsOrigin, GuardiansOrigin;
        /// <summary>O bicho do espírito desta floresta (SpiritKindOf), posto com os números de partida.</summary>
        public ForestSpiritKind Spirit;
        public double NextGuardian, NextBoar;
        /// <summary>Villager.Id do Druida (0: nenhum) e a partir de quando outro pode surgir.</summary>
        public int DruidId;
        public double DruidAgainFrom;
        /// <summary>O rito: quem (0: nenhum), desde quando, a comida que resta, e quando se pode tentar de novo.</summary>
        public int RiteId;
        public double RiteStart, RiteRetryFrom;
        public int RiteFood;
        /// <summary>De onde sai o cajado do rito em curso (0: das toras, 1: da árvore-mãe, 2: do estoque).</summary>
        public byte RiteStaff;
        /// <summary>Quantos cajados de Druidas mortos a árvore-mãe guarda para o próximo.</summary>
        public byte StaffsKept;
        /// <summary>Quando um cajado caiu no chão (0: nenhum caído).</summary>
        public double StaffFellAt;
        public int LavaDay;
        public bool HeartKilled;
        /// <summary>O último dia em que um aldeão viu o espírito (o desenho dele).</summary>
        public double SpiritUntil;
    }

    /// <summary>Por árvore ancestral: derrubada, e a última vez que sangrou.</summary>
    [InternalBufferCapacity(0)]
    public struct AncientTreeState : IBufferElementData
    {
        public int Tree;
        public bool Felled;
        public double LastSap;
    }

    /// <summary>Um guardião, com ou sem corpo: de pé (vivo), onde descansa, vida, e o pacto da guarda.</summary>
    [InternalBufferCapacity(0)]
    public struct ForestGuardian : IBufferElementData
    {
        public int Id;
        public bool Alive;
        public float3 Home;
        public float Health;
        /// <summary>Fora por pacto: indo (Arrives no futuro), lá (lutando), ou voltando.</summary>
        public bool Away, Returning;
        public float3 AwayAt;
        public double Arrives;
    }

    /// <summary>Um pedido de seiva numa árvore ancestral (o índice dela).</summary>
    [InternalBufferCapacity(0)]
    public struct SapOrder : IBufferElementData
    {
        public int Tree;
    }

    /// <summary>Uma flor-da-lua colhida: volta no lugar quando dá o dia.</summary>
    [InternalBufferCapacity(0)]
    public struct MoonflowerPicked : IBufferElementData
    {
        public int3 Cell;
        public double Back;
    }

    /// <summary>Toco de árvore comum dentro da floresta: vira muda sozinho.</summary>
    [InternalBufferCapacity(0)]
    public struct ForestStump : IBufferElementData
    {
        public int3 Foot;
        public double At;
    }

    /// <summary>Uma muda ancestral plantada na vila: quatro estágios em 20 dias, depois árvore de porte
    /// médio (2 × 2, 14 de altura).</summary>
    [InternalBufferCapacity(0)]
    public struct AncientSapling : IBufferElementData
    {
        public int3 Spot;
        public float Days;
        /// <summary>-1: ainda sem blocos; 0..3 os estágios (3: crescida).</summary>
        public int Stage;
        public bool Standing;
    }

    /// <summary>Perdido na floresta (ou levado para fora por um guardião): anda até a borda.</summary>
    public struct LostInForest : IComponentData
    {
        public float3 Exit;
        public bool Escorted;
    }

    /// <summary>Um guardião derrubou a ferramenta: sem agir até Until.</summary>
    public struct Disarmed : IComponentData
    {
        public double Until;
    }

    /// <summary>Ordem "Falar com o espírito" (com o que levar).</summary>
    public struct SpiritOrder : IComponentData
    {
        public SpiritAsk Ask;
        /// <summary>A oferenda (Item e quantos); Count 0: nada.</summary>
        public Item Offer;
        public int Count;
    }

    /// <summary>No rito do Druida, no círculo.</summary>
    public struct InRite : IComponentData
    {
        public double Start;
        public float HealthAtStart;
    }

    /// <summary>"Viu o cervo-branco": a última vez (de novo só depois de 10 dias).</summary>
    public struct SawWhiteDeer : IComponentData
    {
        public double Last;
    }

    /// <summary>O espírito, os guardiões com corpo: só onde o terreno está carregado.</summary>
    public enum ForestCreatureKind : byte { Guardian, Spirit }

    /// <summary>O bicho que o espírito da floresta é (arte H4 aprovada): próprio de cada floresta e o
    /// mesmo para sempre. Só a aparência; nenhuma regra muda com ele.</summary>
    public enum ForestSpiritKind : byte { Deer, Bear, Wolf }

    public struct ForestCreature : IComponentData
    {
        public ForestCreatureKind Kind;
        public int Id;
        public float3 Position, Goal;
        public float Heading, Stride;
        public bool Moving;
        public float Health;
        /// <summary>De pé e andando (não mais parado como árvore).</summary>
        public bool Awake;
        /// <summary>Quem persegue, e se é para derrubar a ferramenta (Arisca) ou bater.</summary>
        public Entity Target;
        public bool Disarming, Escorting;
        public double NextHit, LastHurt;
        public Entity HurtBy;
        /// <summary>Algum aldeão o vê.</summary>
        public bool Seen;
        /// <summary>Fora por pacto (na vila).</summary>
        public bool Pact;
    }

    /// <summary>
    /// A floresta ancestral (H4-5) como regra: o Favor e as faixas, o que cada ato soma, o espírito,
    /// os pactos, a seiva, as receitas e a muda. Uma só floresta por mundo (BASE-4).
    /// </summary>
    public static class AncientForests
    {
        public static WorldMap Map(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(VoxelWorldConfig), typeof(WorldMapData));
            return q.IsEmpty ? default : q.GetSingleton<WorldMapData>().Map;
        }

        public static bool Exists(EntityManager em) => AncientGrove.Any(Map(em));

        /// <summary>O bicho do espírito de uma floresta: um hash da semente do mundo e do lugar da
        /// floresta (centro e raio). Não sorteia nada (a sequência dos outros sorteios não muda) e o
        /// mesmo mundo dá sempre o mesmo espírito.</summary>
        public static ForestSpiritKind SpiritKindOf(ulong seed, float2 centre, float radius)
        {
            uint h = math.hash(new uint4((uint)seed, (uint)(seed >> 32), math.asuint(centre.x), math.asuint(centre.y)) ^ new uint4(math.asuint(radius), 0x5350u, 0x49u, 0x52u));
            return (ForestSpiritKind)(h % 3u);
        }

        /// <summary>O bicho do espírito desta floresta: o guardado, ou (antes dos números de partida) o da semente.</summary>
        public static ForestSpiritKind SpiritKind(EntityManager em)
        {
            ForestState s = Of(em);
            if (s.Placed) return s.Spirit;
            using var q = em.CreateEntityQuery(typeof(VoxelWorldConfig));
            WorldMap map = Map(em);
            return q.IsEmpty || !AncientGrove.Any(map) ? ForestSpiritKind.Deer : SpiritKindOf(q.GetSingleton<VoxelWorldConfig>().Seed, map.Forest.Centre, map.Forest.Radius);
        }

        public static bool Inside(EntityManager em, float3 at) => Map(em).Forest.Contains(at.xz);

        public static ForestMood MoodOf(int favor) =>
            favor <= ForestRules.HostileTo ? ForestMood.Hostile
            : favor <= ForestRules.WaryTo ? ForestMood.Wary
            : favor < ForestRules.FriendlyFrom ? ForestMood.Indifferent
            : favor < ForestRules.GuardianFrom ? ForestMood.Friendly : ForestMood.Guardian;

        public static string MoodName(ForestMood m) => m switch
        {
            ForestMood.Hostile => "Hostil",
            ForestMood.Wary => "Arisca",
            ForestMood.Indifferent => "Indiferente",
            ForestMood.Friendly => "Amiga",
            _ => "Guardiã",
        };

        /// <summary>O que a faixa vale, numa linha (o que muda para o jogador).</summary>
        public static string MoodGives(ForestMood m) => m switch
        {
            ForestMood.Hostile => $"guardiões atacam; {ForestRules.LostPerHourHostile * 100f:0}% por hora de se perder; sem galhos",
            ForestMood.Wary => $"guardiões expulsam quem corta ou caça; {ForestRules.LostPerHourWary * 100f:0}% por hora de se perder",
            ForestMood.Indifferent => $"galhos caídos ({ForestRules.BranchesMin} a {ForestRules.BranchesMax} por dia)",
            ForestMood.Friendly => "seiva sem custo, receitas, pacto, fadas, cervo-branco não foge",
            _ => "tudo de Amiga, e aceita um Druida",
        };

        // ------------------------------------------------------------------ estado

        public static bool Has(EntityManager em) => em.HasComponent<ForestState>(Colony.Ensure(em));

        /// <summary>O estado da floresta, criado na primeira vez (guardiões, cervos, javalis sorteados da semente).</summary>
        public static ForestState Of(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            if (em.HasComponent<ForestState>(colony)) return em.GetComponentData<ForestState>(colony);
            var s = new ForestState { Mood = ForestMood.Indifferent };
            em.AddComponentData(colony, s);
            return s;
        }

        public static void Set(EntityManager em, in ForestState s)
        {
            Entity colony = Colony.Ensure(em);
            if (em.HasComponent<ForestState>(colony)) em.SetComponentData(colony, s);
            else em.AddComponentData(colony, s);
        }

        /// <summary>Põe os números de partida (uma vez por mundo): árvores, guardiões, cervos e javalis.</summary>
        public static void Place(EntityManager em, double now)
        {
            ForestState s = Of(em);
            if (s.Placed) return;
            WorldMap map = Map(em);
            if (!AncientGrove.Any(map)) return;
            Entity colony = Colony.Ensure(em);
            uint h = math.hash(new float3(map.Forest.Centre, map.Forest.Radius));
            s.Placed = true;
            using (var config = em.CreateEntityQuery(typeof(VoxelWorldConfig)))
                s.Spirit = SpiritKindOf(config.GetSingleton<VoxelWorldConfig>().Seed, map.Forest.Centre, map.Forest.Radius);
            s.GuardiansOrigin = ForestRules.GuardiansMin + (int)(h % (uint)(ForestRules.GuardiansMax - ForestRules.GuardiansMin + 1));
            s.WhiteDeer = ForestRules.WhiteDeerMin + (int)((h >> 8) % (uint)(ForestRules.WhiteDeerMax - ForestRules.WhiteDeerMin + 1));
            s.Boars = s.BoarsOrigin = ForestRules.BoarsMin + (int)((h >> 16) % (uint)(ForestRules.BoarsMax - ForestRules.BoarsMin + 1));
            s.LastDay = (int)(now / WorldTime.DayLength) + 1;
            s.NextGuardian = now + ForestRules.GuardianRegrowDays * WorldTime.DayLength;
            s.NextBoar = now + ForestRules.BoarRegrowDays * WorldTime.DayLength;
            Set(em, s);
            DynamicBuffer<AncientTreeState> trees = em.HasBuffer<AncientTreeState>(colony) ? em.GetBuffer<AncientTreeState>(colony) : em.AddBuffer<AncientTreeState>(colony);
            trees.Clear();
            for (int i = 0; i < map.AncientTrees.Length; i++) trees.Add(new AncientTreeState { Tree = i, LastSap = double.MinValue });
            DynamicBuffer<ForestGuardian> guards = em.HasBuffer<ForestGuardian>(colony) ? em.GetBuffer<ForestGuardian>(colony) : em.AddBuffer<ForestGuardian>(colony);
            guards.Clear();
            for (int i = 0; i < s.GuardiansOrigin; i++) guards.Add(new ForestGuardian { Id = i + 1, Alive = true, Home = GuardianHome(map, i), Health = ForestRules.GuardianHealth });
        }

        /// <summary>Onde o guardião i fica parado: ao lado de uma árvore ancestral (como uma pequena).</summary>
        public static float3 GuardianHome(in WorldMap map, int i)
        {
            int n = map.AncientTrees.Length;
            AncientTree t = map.AncientTrees[n > 1 ? 1 + (i * 7) % (n - 1) : 0];
            float2 side = t.Centre + new float2(t.Trunk * 0.5f + AncientGroveRules.RootOut + 4f, 1.5f) * (i % 2 == 0 ? 1f : -1f);
            int2 col = (int2)math.floor(side);
            return new float3(col.x + 0.5f, 0f, col.y + 0.5f); // a altura vem do chão quando o corpo aparece
        }

        public static ForestMood Mood(EntityManager em) => MoodOf(Of(em).Favor);

        /// <summary>Muda o Favor (de −100 a 100); avisa quando muda de faixa, cala ou devolve o dom do
        /// Druida, e o guardião fora por pacto volta se cai de Amiga.</summary>
        public static void Change(EntityManager em, int delta, string why)
        {
            if (delta == 0 || !Exists(em)) return;
            ForestState s = Of(em);
            int before = s.Favor;
            s.Favor = math.clamp(s.Favor + delta, ForestRules.FavorMin, ForestRules.FavorMax);
            ForestMood mood = MoodOf(s.Favor);
            bool changed = mood != s.Mood;
            s.Mood = mood;
            Set(em, s);
            if (changed && s.Known)
                ColonyLog.Post(em, $"A floresta ancestral está {MoodName(mood).ToLowerInvariant()} ({s.Favor:+0;-0;0}): {MoodGives(mood)}.",
                    mood <= ForestMood.Wary ? MessageKind.Danger : MessageKind.Goal);
            else if (s.Known && why != null && delta != 0)
                ColonyLog.Post(em, $"Floresta {delta:+0;-0}: {why}.", delta < 0 ? MessageKind.Danger : MessageKind.Work);
            Druids.FavorChanged(em, before, s.Favor);
        }

        // ------------------------------------------------------------------ atos

        /// <summary>Uma árvore ancestral derrubada por ordem: −15; com o pacto da guarda, o pacto quebra (−50).</summary>
        public static void FelledAncient(EntityManager em, int tree)
        {
            Entity colony = Colony.Ensure(em);
            if (em.HasBuffer<AncientTreeState>(colony))
            {
                DynamicBuffer<AncientTreeState> all = em.GetBuffer<AncientTreeState>(colony);
                for (int i = 0; i < all.Length; i++)
                    if (all[i].Tree == tree) { AncientTreeState t = all[i]; t.Felled = true; all[i] = t; }
            }
            Change(em, ForestRules.FellAncient, "árvore ancestral derrubada");
            ForestState s = Of(em);
            if (s.PactGuard)
            {
                s.PactGuard = false;
                Set(em, s);
                Change(em, ForestRules.BreakGuardPact, "o pacto da guarda foi quebrado");
                ColonyLog.Post(em, "O pacto da guarda acabou: a floresta não defende mais a vila.", MessageKind.Danger);
            }
        }

        /// <summary>A árvore ancestral queimou por lava ou fogo (H4-6), sem ordem do jogador: −20 no dia.</summary>
        public static void Burned(EntityManager em, int day)
        {
            ForestState s = Of(em);
            if (s.LavaDay == day) return;
            s.LavaDay = day;
            Set(em, s);
            Change(em, ForestRules.LavaPerDay, "a floresta queimou");
        }

        /// <summary>H4: o gancho do fogo de H4-6 (<see cref="Fire.Burned"/>): árvore que a lava ou o fogo
        /// queimou dentro da floresta conta como <see cref="Burned"/> (−20, uma vez no dia).</summary>
        public static void TreeBurned(EntityManager em, int3 at)
        {
            if (!Exists(em) || !Inside(em, (float3)at + 0.5f)) return;
            Entity colony = Colony.Ensure(em);
            if (!em.HasComponent<WorldTime>(colony)) return;
            Burned(em, em.GetComponentData<WorldTime>(colony).Day);
        }

        public static void FelledCommon(EntityManager em, float3 at)
        {
            if (Inside(em, at)) Change(em, ForestRules.FellCommon, "árvore derrubada dentro da floresta");
        }

        /// <summary>Uma muda plantada dentro da floresta: +1, até +3 por dia.</summary>
        public static void Planted(EntityManager em, float3 at, int day)
        {
            if (!Inside(em, at)) return;
            ForestState s = Of(em);
            if (s.PlantDay != day) { s.PlantDay = day; s.PlantedToday = 0; }
            if (s.PlantedToday >= ForestRules.PlantPerDay) return;
            s.PlantedToday++;
            Set(em, s);
            Change(em, ForestRules.PlantSapling, null);
        }

        /// <summary>Um bicho morto dentro da floresta: o cervo-branco −10, os comuns −1.</summary>
        public static void AnimalKilled(EntityManager em, WildAnimalKind kind, float3 at)
        {
            if (!Inside(em, at)) return;
            ForestState s = Of(em);
            if (kind == WildAnimalKind.WhiteDeer)
            {
                s.WhiteDeer = math.max(0, s.WhiteDeer - 1);
                Set(em, s);
                Change(em, ForestRules.KillWhiteDeer, "um cervo-branco foi morto");
                return;
            }
            if (kind == WildAnimalKind.MossBoar) { s.Boars = math.max(0, s.Boars - 1); Set(em, s); }
            if (kind is WildAnimalKind.Deer or WildAnimalKind.Rabbit or WildAnimalKind.MossBoar)
                Change(em, ForestRules.HuntCommon, null);
        }

        /// <summary>Um orc (ou criatura corrompida, H4-4) morto dentro da floresta: +3.</summary>
        public static void FoeKilled(EntityManager em, float3 at)
        {
            if (Exists(em) && Inside(em, at)) Change(em, ForestRules.KillOrc, "um orc caiu dentro da floresta");
        }

        /// <summary>Hook (H4-4): o coração da corrupção morto, +30 uma vez.</summary>
        public static void HeartKilled(EntityManager em)
        {
            ForestState s = Of(em);
            if (s.HeartKilled) return;
            s.HeartKilled = true;
            Set(em, s);
            Change(em, ForestRules.KillHeart, "o coração da corrupção morreu");
        }

        // ------------------------------------------------------------------ seiva

        /// <summary>O que sangrar custa agora (0 com Favor 40 ou mais, −5 abaixo).</summary>
        public static int TapCost(int favor) => favor >= ForestRules.TapFreeFrom ? 0 : ForestRules.TapWithoutFavor;

        /// <summary>Por que esta árvore não dá seiva agora (null: dá).</summary>
        public static string CannotTap(EntityManager em, int tree, double now)
        {
            Entity colony = Colony.Ensure(em);
            if (!em.HasBuffer<AncientTreeState>(colony)) return "a floresta não foi achada";
            foreach (AncientTreeState t in em.GetBuffer<AncientTreeState>(colony))
            {
                if (t.Tree != tree) continue;
                if (t.Felled) return "a árvore foi derrubada";
                if (now - t.LastSap < ForestRules.SapEveryDays * WorldTime.DayLength) return "sangrou há menos de 3 dias";
                return null;
            }
            return "não é uma árvore ancestral";
        }

        /// <summary>A seiva tirada: a árvore espera 3 dias, e sem Favor 40 custa 5.</summary>
        public static void Tapped(EntityManager em, int tree, double now)
        {
            Entity colony = Colony.Ensure(em);
            DynamicBuffer<AncientTreeState> all = em.GetBuffer<AncientTreeState>(colony);
            for (int i = 0; i < all.Length; i++)
                if (all[i].Tree == tree) { AncientTreeState t = all[i]; t.LastSap = now; all[i] = t; }
            Change(em, TapCost(Of(em).Favor), "seiva sangrada sem o Favor da floresta");
        }

        /// <summary>Pede seiva da árvore ancestral mais perto de um ponto (que ainda dê).</summary>
        public static bool OrderSap(EntityManager em, float3 near, out string why)
        {
            why = null;
            WorldMap map = Map(em);
            if (!AncientGrove.Any(map)) { why = "não há floresta ancestral"; return false; }
            Place(em, 0);
            double now = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;
            int best = -1;
            float bestD = float.MaxValue;
            for (int i = 0; i < map.AncientTrees.Length; i++)
            {
                if (CannotTap(em, i, now) != null) continue;
                float d = math.distancesq(map.AncientTrees[i].Centre, near.xz);
                if (d < bestD) { bestD = d; best = i; }
            }
            if (best < 0) { why = "nenhuma árvore ancestral dá seiva agora"; return false; }
            Entity colony = Colony.Ensure(em);
            DynamicBuffer<SapOrder> orders = em.HasBuffer<SapOrder>(colony) ? em.GetBuffer<SapOrder>(colony) : em.AddBuffer<SapOrder>(colony);
            foreach (SapOrder o in orders) if (o.Tree == best) { why = "já pedida"; return false; }
            orders.Add(new SapOrder { Tree = best });
            return true;
        }

        // ------------------------------------------------------------------ o espírito

        public static string AskName(SpiritAsk a) => a switch
        {
            SpiritAsk.Offering => "Deixar oferenda",
            SpiritAsk.Recipe => "Aprender receita",
            SpiritAsk.Sapling => "Pedir a muda",
            SpiritAsk.PactGuard => "Pacto da guarda",
            SpiritAsk.PactBranches => "Pacto dos galhos",
            SpiritAsk.Druid => "Pedir o Druida",
            _ => "Saber o Favor",
        };

        /// <summary>A oferenda que vale: 10 de comida, 5 de mel ou 1 poção.</summary>
        public static bool OfferingCounts(Item item, int count) =>
            item == Item.Honey ? count >= ForestRules.OfferHoney
            : Alchemy.Of(item, out _) || item == Item.MoonTea || item == Item.SapBalm ? count >= ForestRules.OfferPotion
            : ItemCatalog.IsFood(item) && count >= ForestRules.OfferFood;

        /// <summary>O que levar de oferenda, do estoque (mel primeiro, depois a comida mais farta, depois uma poção).</summary>
        public static bool PickOffering(EntityManager em, out Item item, out int count)
        {
            ColonyStock stock = Colony.Stock(em);
            if (stock.Get(Item.Honey) >= ForestRules.OfferHoney) { item = Item.Honey; count = ForestRules.OfferHoney; return true; }
            item = default; count = 0;
            int most = 0;
            foreach (Item f in ItemCatalog.Foods)
                if (f != Item.Honey && stock.Get(f) >= ForestRules.OfferFood && stock.Get(f) > most) { most = stock.Get(f); item = f; }
            if (most > 0) { count = ForestRules.OfferFood; return true; }
            foreach (Potion p in Alchemy.All)
                if (stock.Get(Alchemy.ItemOf(p)) > 0) { item = Alchemy.ItemOf(p); count = 1; return true; }
            return false;
        }

        /// <summary>Por que isto não pode ser pedido agora (null: pode). Só o que se sabe antes de ir.</summary>
        public static string CannotAsk(EntityManager em, SpiritAsk ask, Entity v)
        {
            if (!Exists(em)) return "não há floresta ancestral";
            ForestState s = Of(em);
            double now = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;
            int day = (int)(now / WorldTime.DayLength) + 1;
            switch (ask)
            {
                case SpiritAsk.Offering:
                    if (s.OfferDay == day) return "já houve oferenda hoje";
                    if (!PickOffering(em, out _, out _)) return $"sem oferenda no estoque ({ForestRules.OfferFood} de comida, {ForestRules.OfferHoney} de mel ou 1 poção)";
                    return null;
                case SpiritAsk.Druid:
                    if (v != Entity.Null && em.HasComponent<Child>(v)) return "precisa ser um adulto";
                    if (s.DruidId != 0) return "a floresta já tem um Druida";
                    if (s.RiteId != 0) return "um rito já está em curso";
                    if (now < s.RiteRetryFrom) return "o rito falhou há pouco";
                    if (now < s.DruidAgainFrom) return "a floresta ainda chora o último Druida";
                    if (!Druids.StaffWaits(em) && Colony.Stock(em).Get(Item.AncientLog) < ForestRules.StaffLogs) return $"faltam {ForestRules.StaffLogs} toras ancestrais para o cajado";
                    return null;
                default:
                    return null;
            }
        }

        /// <summary>"Falar com o espírito": o aldeão vai ao círculo (com a oferenda, se for oferenda).</summary>
        public static bool Order(EntityManager em, Entity v, SpiritAsk ask, out string why)
        {
            why = CannotAsk(em, ask, v);
            if (why == null && !VillagerSystem.CanDirect(em, v)) why = "não pode agora";
            if (why != null) return false;
            var order = new SpiritOrder { Ask = ask };
            if (ask == SpiritAsk.Offering && PickOffering(em, out Item item, out int count)) { order.Offer = item; order.Count = count; }
            if (ask == SpiritAsk.Druid)
            {
                // A comida do rito: a mais farta do estoque.
                ColonyStock stock = Colony.Stock(em);
                int most = 0;
                foreach (Item f in ItemCatalog.Foods) if (stock.Get(f) >= ForestRules.RiteFood && stock.Get(f) > most) { most = stock.Get(f); order.Offer = f; }
                if (most == 0) { why = $"sem {ForestRules.RiteFood} de uma comida no estoque para o rito"; return false; }
                order.Count = ForestRules.RiteFood;
            }
            if (em.HasComponent<SpiritOrder>(v)) em.SetComponentData(v, order);
            else em.AddComponentData(v, order);
            em.World.GetExistingSystemManaged<VillagerSystem>()?.RequestRecheck();
            return true;
        }

        /// <summary>
        /// O aldeão chegou ao círculo: o espírito aparece e responde. O Favor fica conhecido; a oferenda
        /// soma 5 (uma por dia); a receita vem com 40 e com 60; a muda com 60; o pacto com 40; o Druida
        /// com 80. Devolve a resposta (para o diário) e o que o aldeão recebe na mão.
        /// </summary>
        public static string Answer(EntityManager em, Entity v, in SpiritOrder order, double now, out Item gift) =>
            Answer(em, v, order, now, out gift, out _);

        /// <param name="accepted">A oferenda foi aceita: quem a trouxe a entrega. A frase é só para ler.</param>
        public static string Answer(EntityManager em, Entity v, in SpiritOrder order, double now, out Item gift, out bool accepted)
        {
            gift = default;
            accepted = false;
            ForestState s = Of(em);
            int day = (int)(now / WorldTime.DayLength) + 1;
            bool first = !s.Known;
            s.Known = true;
            s.Mood = MoodOf(s.Favor);
            s.SpiritUntil = now + 30.0;
            Set(em, s);
            string favor = $"Favor {s.Favor:+0;-0;0} ({MoodName(MoodOf(s.Favor)).ToLowerInvariant()})";
            string intro = first ? $"O espírito da floresta fala pela primeira vez. {favor}." : $"O espírito ouve. {favor}.";
            switch (order.Ask)
            {
                case SpiritAsk.Offering:
                    if (s.OfferDay == day) return intro + " A oferenda de hoje já foi feita.";
                    if (!OfferingCounts(order.Offer, order.Count)) return intro + " Sem oferenda.";
                    s.OfferDay = day;
                    if (s.PactBranches) { s.BranchesDue = now + ForestRules.SapEveryDays * WorldTime.DayLength; s.BranchMisses = 0; }
                    Set(em, s);
                    Change(em, ForestRules.Offering, null);
                    accepted = true;
                    return intro + $" Aceita a oferenda ({ItemCatalog.CountName(order.Offer, order.Count)}): +{ForestRules.Offering}.";
                case SpiritAsk.Recipe:
                    if (s.Favor < ForestRules.RecipeFrom) return intro + $" Ainda não ensina (pede Favor {ForestRules.RecipeFrom}).";
                    if ((s.Taught & 1) == 0) { s.Taught |= 1; Set(em, s); return intro + " Ensina o chá da lua (bancada de alquimia)."; }
                    if (s.Favor < ForestRules.BalmFrom) return intro + $" A próxima receita pede Favor {ForestRules.BalmFrom}.";
                    if ((s.Taught & 2) == 0) { s.Taught |= 2; Set(em, s); return intro + " Ensina o bálsamo de seiva (bancada de alquimia)."; }
                    return intro + " Não tem mais o que ensinar.";
                case SpiritAsk.Sapling:
                    if (s.Favor < ForestRules.SaplingFrom) return intro + $" A muda pede Favor {ForestRules.SaplingFrom}.";
                    if (!s.SaplingGiven)
                    {
                        s.SaplingGiven = true;
                        s.NextSapling = now + ForestRules.SaplingEveryDays * WorldTime.DayLength;
                        Set(em, s);
                        gift = Item.AncientSapling;
                        return intro + " Dá uma muda ancestral.";
                    }
                    if (MoodOf(s.Favor) == ForestMood.Guardian && now >= s.NextSapling)
                    {
                        s.NextSapling = now + ForestRules.SaplingEveryDays * WorldTime.DayLength;
                        Set(em, s);
                        gift = Item.AncientSapling;
                        return intro + " Dá outra muda ancestral.";
                    }
                    return intro + $" A próxima muda só em Guardiã, a cada {ForestRules.SaplingEveryDays:0} dias.";
                case SpiritAsk.PactGuard:
                    if (s.Favor < ForestRules.PactFrom) return intro + $" O pacto pede Favor {ForestRules.PactFrom}.";
                    if (s.PactGuard) return intro + " O pacto da guarda já vale.";
                    s.PactGuard = true;
                    Set(em, s);
                    return intro + " Pacto da guarda firmado: não derrubar árvore ancestral; um guardião defende a vila a até 200 blocos.";
                case SpiritAsk.PactBranches:
                    if (s.Favor < ForestRules.PactFrom) return intro + $" O pacto pede Favor {ForestRules.PactFrom}.";
                    if (s.PactBranches) return intro + " O pacto dos galhos já vale.";
                    s.PactBranches = true;
                    s.BranchesDue = now + ForestRules.SapEveryDays * WorldTime.DayLength;
                    s.BranchMisses = 0;
                    Set(em, s);
                    return intro + $" Pacto dos galhos firmado: uma oferenda a cada 3 dias; {ForestRules.PactBranches} galhos por dia no círculo.";
                case SpiritAsk.Druid:
                    if (s.DruidId != 0) return intro + " Recusa: a floresta já tem um Druida."; // antes do Favor: é o que vale
                    if (s.Favor < ForestRules.DruidFrom) return intro + $" Recusa: um Druida pede Favor {ForestRules.DruidFrom}.";
                    string why = CannotAsk(em, SpiritAsk.Druid, v);
                    if (why != null) return intro + $" Recusa: {why}.";
                    return null; // o rito começa (quem chama decide)
                default:
                    return intro;
            }
        }

        // ------------------------------------------------------------------ receitas

        /// <summary>Esta receita (bit) foi ensinada pelo espírito.</summary>
        public static bool Taught(EntityManager em, byte bit) => bit == 0 || (Has(em) && (Of(em).Taught & bit) != 0);

        // ------------------------------------------------------------------ hooks

        /// <summary>Hook (H4-6): madeira ancestral, plantada ou construída, não queima na lava.</summary>
        public static bool Fireproof(ushort block) => block == BlockIds.AncientWood || block == BlockIds.AncientPlanks;
    }

    /// <summary>O que a H4-5 salva: a floresta (Favor, pactos, guardiões, árvores, populações, rito),
    /// as mudas ancestrais e o que está para voltar (flor-da-lua, tocos). O Druida vai com o aldeão.</summary>
    [System.Serializable]
    public class ForestSave
    {
        [System.Serializable] public class TreeSave { public int tree; public bool felled; public double lastSap; }
        [System.Serializable] public class GuardSave { public int id; public bool alive, away, returning; public float hx, hy, hz, health, ax, ay, az; public double arrives; }
        [System.Serializable] public class CellSave { public int x, y, z; public double at; public float days; public int stage; public bool standing; }

        public bool placed;
        public int favor, lastDay, plantDay, plantedToday, offerDay, branchMisses, whiteDeer, boars, boarsOrigin, guardiansOrigin, druidId, riteId, riteFood, riteStaff, staffsKept, lavaDay, mood, taught, spirit;
        public bool known, found, pactGuard, pactBranches, saplingGiven, heartKilled;
        public double branchesDue, nextSapling, nextGuardian, nextBoar, druidAgainFrom, riteStart, riteRetryFrom, staffFellAt;
        public List<TreeSave> trees = new List<TreeSave>();
        public List<GuardSave> guardians = new List<GuardSave>();
        public List<int> sapOrders = new List<int>();
        public List<CellSave> flowers = new List<CellSave>(), stumps = new List<CellSave>(), saplings = new List<CellSave>();

        public static ForestSave Capture(EntityManager em)
        {
            var save = new ForestSave();
            Entity colony = Colony.Ensure(em);
            if (em.HasComponent<ForestState>(colony))
            {
                ForestState s = em.GetComponentData<ForestState>(colony);
                save.placed = s.Placed; save.favor = s.Favor; save.known = s.Known; save.found = s.Found; save.mood = (int)s.Mood;
                save.lastDay = s.LastDay; save.plantDay = s.PlantDay; save.plantedToday = s.PlantedToday; save.offerDay = s.OfferDay;
                save.pactGuard = s.PactGuard; save.pactBranches = s.PactBranches; save.branchesDue = s.BranchesDue; save.branchMisses = s.BranchMisses;
                save.taught = s.Taught; save.saplingGiven = s.SaplingGiven; save.nextSapling = s.NextSapling;
                save.whiteDeer = s.WhiteDeer; save.boars = s.Boars; save.boarsOrigin = s.BoarsOrigin; save.guardiansOrigin = s.GuardiansOrigin;
                save.nextGuardian = s.NextGuardian; save.nextBoar = s.NextBoar; save.druidId = s.DruidId; save.druidAgainFrom = s.DruidAgainFrom;
                save.riteId = s.RiteId; save.riteStart = s.RiteStart; save.riteRetryFrom = s.RiteRetryFrom; save.riteFood = s.RiteFood;
                save.riteStaff = s.RiteStaff; save.staffsKept = s.StaffsKept; save.staffFellAt = s.StaffFellAt;
                save.lavaDay = s.LavaDay; save.heartKilled = s.HeartKilled; save.spirit = (int)s.Spirit;
            }
            if (em.HasBuffer<AncientTreeState>(colony))
                foreach (AncientTreeState t in em.GetBuffer<AncientTreeState>(colony)) save.trees.Add(new TreeSave { tree = t.Tree, felled = t.Felled, lastSap = t.LastSap });
            if (em.HasBuffer<ForestGuardian>(colony))
            {
                // A vida de um guardião com corpo está nele.
                var health = new Dictionary<int, float>();
                using (var q = em.CreateEntityQuery(typeof(ForestCreature)))
                using (var bodies = q.ToComponentDataArray<ForestCreature>(Allocator.Temp))
                    foreach (ForestCreature c in bodies) if (c.Kind == ForestCreatureKind.Guardian) health[c.Id] = c.Health;
                foreach (ForestGuardian g in em.GetBuffer<ForestGuardian>(colony))
                    save.guardians.Add(new GuardSave
                    {
                        id = g.Id, alive = g.Alive, away = g.Away, returning = g.Returning, arrives = g.Arrives,
                        hx = g.Home.x, hy = g.Home.y, hz = g.Home.z, ax = g.AwayAt.x, ay = g.AwayAt.y, az = g.AwayAt.z,
                        health = health.TryGetValue(g.Id, out float hp) ? hp : g.Health,
                    });
            }
            if (em.HasBuffer<SapOrder>(colony)) foreach (SapOrder o in em.GetBuffer<SapOrder>(colony)) save.sapOrders.Add(o.Tree);
            if (em.HasBuffer<MoonflowerPicked>(colony))
                foreach (MoonflowerPicked f in em.GetBuffer<MoonflowerPicked>(colony)) save.flowers.Add(new CellSave { x = f.Cell.x, y = f.Cell.y, z = f.Cell.z, at = f.Back });
            if (em.HasBuffer<ForestStump>(colony))
                foreach (ForestStump f in em.GetBuffer<ForestStump>(colony)) save.stumps.Add(new CellSave { x = f.Foot.x, y = f.Foot.y, z = f.Foot.z, at = f.At });
            if (em.HasBuffer<AncientSapling>(colony))
                foreach (AncientSapling a in em.GetBuffer<AncientSapling>(colony))
                    save.saplings.Add(new CellSave { x = a.Spot.x, y = a.Spot.y, z = a.Spot.z, days = a.Days, stage = a.Stage, standing = a.Standing });
            return save;
        }

        public static void Restore(EntityManager em, ForestSave save)
        {
            Entity colony = Colony.Ensure(em);
            using (var q = em.CreateEntityQuery(typeof(ForestCreature))) em.DestroyEntity(q);
            if (em.HasComponent<ForestState>(colony)) em.RemoveComponent<ForestState>(colony);
            foreach (System.Type t in new[] { typeof(AncientTreeState), typeof(ForestGuardian), typeof(SapOrder), typeof(MoonflowerPicked), typeof(ForestStump), typeof(AncientSapling) })
                if (em.HasComponent(colony, ComponentType.ReadWrite(t))) em.RemoveComponent(colony, ComponentType.ReadWrite(t));
            if (save == null) return;
            if (save.placed)
                em.AddComponentData(colony, new ForestState
                {
                    Placed = true, Favor = save.favor, Known = save.known, Found = save.found, Mood = (ForestMood)save.mood,
                    LastDay = save.lastDay, PlantDay = save.plantDay, PlantedToday = save.plantedToday, OfferDay = save.offerDay,
                    PactGuard = save.pactGuard, PactBranches = save.pactBranches, BranchesDue = save.branchesDue, BranchMisses = save.branchMisses,
                    Taught = (byte)save.taught, SaplingGiven = save.saplingGiven, NextSapling = save.nextSapling,
                    WhiteDeer = save.whiteDeer, Boars = save.boars, BoarsOrigin = save.boarsOrigin, GuardiansOrigin = save.guardiansOrigin,
                    NextGuardian = save.nextGuardian, NextBoar = save.nextBoar, DruidId = save.druidId, DruidAgainFrom = save.druidAgainFrom,
                    RiteId = save.riteId, RiteStart = save.riteStart, RiteRetryFrom = save.riteRetryFrom, RiteFood = save.riteFood,
                    RiteStaff = (byte)save.riteStaff, StaffsKept = (byte)save.staffsKept, StaffFellAt = save.staffFellAt,
                    LavaDay = save.lavaDay, HeartKilled = save.heartKilled, Spirit = (ForestSpiritKind)save.spirit,
                });
            DynamicBuffer<AncientTreeState> trees = em.AddBuffer<AncientTreeState>(colony);
            foreach (TreeSave t in save.trees) trees.Add(new AncientTreeState { Tree = t.tree, Felled = t.felled, LastSap = t.lastSap });
            DynamicBuffer<ForestGuardian> guards = em.AddBuffer<ForestGuardian>(colony);
            foreach (GuardSave g in save.guardians)
                guards.Add(new ForestGuardian
                {
                    Id = g.id, Alive = g.alive, Away = g.away, Returning = g.returning, Arrives = g.arrives, Health = g.health,
                    Home = new float3(g.hx, g.hy, g.hz), AwayAt = new float3(g.ax, g.ay, g.az),
                });
            DynamicBuffer<SapOrder> sap = em.AddBuffer<SapOrder>(colony);
            foreach (int t in save.sapOrders) sap.Add(new SapOrder { Tree = t });
            DynamicBuffer<MoonflowerPicked> flowers = em.AddBuffer<MoonflowerPicked>(colony);
            foreach (CellSave c in save.flowers) flowers.Add(new MoonflowerPicked { Cell = new int3(c.x, c.y, c.z), Back = c.at });
            DynamicBuffer<ForestStump> stumps = em.AddBuffer<ForestStump>(colony);
            foreach (CellSave c in save.stumps) stumps.Add(new ForestStump { Foot = new int3(c.x, c.y, c.z), At = c.at });
            DynamicBuffer<AncientSapling> saplings = em.AddBuffer<AncientSapling>(colony);
            foreach (CellSave c in save.saplings) saplings.Add(new AncientSapling { Spot = new int3(c.x, c.y, c.z), Days = c.days, Stage = c.stage, Standing = c.standing });
        }
    }
}
