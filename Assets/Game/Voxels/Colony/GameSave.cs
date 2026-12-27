using System;
using System.Collections.Generic;
using System.IO;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Village
{
    /// <summary>
    /// Saving and loading a whole game: the voxel world (seed and edits, VoxelWorldSave's binary
    /// format) plus the colony as JSON — villagers, stockpiles, items, fields, sites, placed
    /// objects, orders, towns and the clock. What is rebuilt rather than saved: paths and current
    /// tasks (villagers decide again), visiting traders, water that moved (known limit).
    /// </summary>
    public static class GameSave
    {
        // 3: lote 1 de Ofícios (cinco níveis, qualidade, autoria, pedido reservado) e eventos mundiais (H4-7). Save anterior não carrega.
        public const int Version = 3;

        [Serializable] public struct V3 { public int x, y, z; public V3(int3 v) { x = v.x; y = v.y; z = v.z; } public int3 I => new int3(x, y, z); }

        [Serializable] public class SlotDto { public int item, count; public float spoil, unitCost; }
        [Serializable] public class MarketDto { public int kind, item, day, margin; public float price; }
        [Serializable] public class StockpileDto
        {
            public V3 min; public int sx, sz; public long allowed, allowed2, allowed3, allowed4; public int priority;
            /// <summary>The storage of a chest or crate at min (linked again to the part on load).</summary>
            public bool container; public int perSlot; public bool protect;
            public List<SlotDto> slots = new List<SlotDto>();
        }
        [Serializable] public class GroundDto { public bool urgent; public int item, count; public V3 cell; public float spoil; }
        [Serializable] public class HarvestDto { public int kind; public V3 voxel; }
        [Serializable] public class CellDto { public int stage; public float growth, waterDays; public bool fertilized, ashen; }
        [Serializable] public class FieldDto { public V3 min; public int sx, sz; public int crop; public bool fertilizeMarked; public List<CellDto> cells = new List<CellDto>(); }
        [Serializable] public class ThoughtDto { public int kind, value; public double until; } // until < 0: a state
        [Serializable] public class VillagerDto
        {
            public List<V3> arrival;
            public int patrolGroup, patrolNext; public bool nightDuty, alwaysDuty;
            public bool urgent;
            public string name; public int id, profession, experience, trait, lineage, merit, workOff; public uint look; public bool haul, build;
            /// <summary>bed and table: the comforts saves made before thoughts held (read for them only).</summary>
            public float food, energy, mood, bed, table, health, x, y, z, heading, carryUnitCost; public int carryItem, carryCount;
            public List<ThoughtDto> thoughts = new List<ThoughtDto>();
            /// <summary>Hauls with a wheelbarrow.</summary>
            public bool cart;
            /// <summary>Their own meal and nap thresholds (0: the village's).</summary>
            public float eatBelow, sleepBelow;
            /// <summary>Food taken along to eat at work.</summary>
            public int lunchItem, lunchCount;
            /// <summary>The last meals, oldest first.</summary>
            public List<int> meals = new List<int>();
            /// <summary>A cooked dish's lift, until a time.</summary>
            public int buff; public double buffUntil;
            /// <summary>Their own bed, by where it stands (entities are not saved).</summary>
            public bool hasOwnBed; public V3 ownBed;
            /// <summary>Their settlement: an index into the colony's settlements (0, the village).</summary>
            public int home;
            /// <summary>Their looks as chosen (Appearance); 0 in older saves, which keep the derived ones.</summary>
            public uint face;
            /// <summary>Tastes (favourite food and thing, disliked food) and which they found out; hasTastes false in older saves.</summary>
            public bool hasTastes; public int lovesFood, lovesThing, dislikesFood, knownTastes;
            /// <summary>Experience kept in each trade (empty in older saves: the current trade's stays in experience).</summary>
            public List<int> xpBy = new List<int>();
            public bool retired, lantern, ironSword;
            /// <summary>H4-1: a vela (o que resta, -1: nenhuma; acesa) e a vontade de buscar uma (1, ou 2 se acabou no escuro).</summary>
            public float candle = -1f; public bool candleLit; public int candleWanted;
            /// <summary>H4-2: o efeito que dura (-1: nenhum) e quando acaba; a ressaca; a dose levada (-1: nenhuma); a ordem direta (-1).</summary>
            public int potion = -1; public double potionUntil; public double hangoverFrom, hangoverUntil;
            public int carriedPotion = -1, carriedPotionCount; public int potionOrder = -1;
            /// <summary>H4-5: o Druida (Vigor -1: não é), a forma, calado, as regras, a coruja; o rito; perdido na
            /// floresta; sem a ferramenta; quando viu o cervo-branco; o arco longo.</summary>
            public float druidVigor = -1f; public int druidForm; public bool druidSilenced, druidAutoForm, druidOwlGoing, druidGroveLost;
            /// <summary>EXTRA-13: os modos por número de magia (vazio: não tem magias), a reserva, as recargas e o que viveu.</summary>
            public List<int> spellModes = new List<int>(), spellWaits = new List<int>(); public List<double> spellReady = new List<double>();
            public float spellReserve, spellPractice; public bool spellSawNest;
            public float owlX, owlY, owlZ;
            public double riteStart = -1; public float riteHealth;
            public bool lost, lostEscorted; public float lostX, lostY, lostZ; public double disarmedUntil;
            public double sawWhiteDeer = double.MinValue; public bool longbow;
            /// <summary>H4-7: a lâmina estelar do Guarda.</summary>
            public bool starBlade;
            /// <summary>H4-6: a espada e as ferramentas de aço negro; a flecha de obsidiana.</summary>
            public bool blackSword, obsidianArrow, blackPickaxe, blackAxe, pickaxe, axe;
            /// <summary>H4-4: o Miasma (-1: nunca entrou), a última conta, se estava dentro; a máscara e o que resta; o colete de
            /// escamas; o veneno de aranha (até quando); o puxão do sapo; o trato com a bruxa pendente (-1: nenhum).</summary>
            public float miasma = -1f; public double miasmaSince; public bool miasmaInside, mask, scaleVest; public float maskLeft;
            public double poisonUntil, tonguedUntil; public int witchService = -1, witchPay, witchArg;
            public bool ironPickaxe, ironAxe;
            public float illness; public double illUntil;
            /// <summary>The illness: kind, treatments (in halves), last treated and last reckoned day, bed and tea this cold; immune until.</summary>
            public int illKind, illHalfTreatments, illTreatedDay, illCountedDay, illStartedDay; public bool illSleptInBed, illHadTea; public double immuneUntil;
            public int partner, happyDays, children; public float childAge = -1f;
            /// <summary>EXTRA-10: as alianças que usa (a do casamento e as herdadas).</summary>
            public int ringWedding, ringsKept;
            public bool helmet, vest; public double knockedUntil; public float knockedFinishing;
            /// <summary>H4-3: o casaco de pele; o Calor (-1: ainda sem conta), a última conta, o nível sentido e o do lugar.</summary>
            public bool coat; public bool suit, scales; public float warmth = -1f; public double warmthSince; public int warmthFelt, warmthLevel; public bool warmthColdGround, warmthNearFire;
            public double awayUntil; public int awayX, awayZ; public V3 awayGate; public int towardX, towardZ;
            /// <summary>Deadline at the camp (also used by older saves). Captives in transit are
            /// linked to their carrier after the villagers and raiders have been restored.</summary>
            public double captiveKillAt;
            public bool captiveInTransit, captiveWarned;
            /// <summary>In the attack on the orc camp (H1-3): a fighter or a captive freed, and their health at the last look.</summary>
            public bool assaulting, assaultFreed; public float assaultHealth;
            /// <summary>Deeds as kind, count pairs (empty in older saves), and the titles already told.</summary>
            public List<int> deeds = new List<int>();
            public int titlesTold;
            /// <summary>A craftsman lent by a clan: when they go home (0 for a villager of the village).</summary>
            public double lentUntil;
            /// <summary>O que traz de quem morreu na viagem, com o registro de cada peça.</summary>
            public List<PiecesSave.LoadDto> comradeGear = new List<PiecesSave.LoadDto>();
            /// <summary>Mood samples for the trend arrow (0 in older saves: the arrow starts steady).</summary>
            public float moodHourAgo, moodLastSample; public double moodSampledAt;
            /// <summary>H3-4: titles and marks (bits), a strong tradition, the main stats (a child's come from the parents).</summary>
            public int titles, marks; public bool strongLineage; public int mind, body, spirit;
            /// <summary>H3-4: surname, parents, the counts toward marks, flags, marks offered, the day they may pair again,
            /// who took them in, the post left for hunger (settlement index + 1).</summary>
            public int surname, parentA, parentB, raidsWon, expeditions, envoyTrips, childrenRaised, lifeFlags, marksOffered, noPairUntil, guardian, leftPost;
            /// <summary>H3-4: ties, one entry per tie in each list.</summary>
            public List<int> bondIds = new List<int>(), bondValues = new List<int>(), bondFed = new List<int>();
            public List<double> bondSince = new List<double>();
        }
        [Serializable] public class TaskDto { public V3 v; public int block, stage; public bool done, resurface; }
        [Serializable] public class TowerDto { public V3 b; public int h; }
        [Serializable] public class OpeningDto { public V3 cell; public byte orientation; public bool door; public byte style; }
        [Serializable] public class WallDto { public V3 a, b; public int height, block; }
        [Serializable] public class SiteDto
        {
            public bool urgent;
            public int builders; public float seconds; public bool mining; public int total;
            /// <summary>The room it was planned as (houses), for blueprints and edits.</summary>
            public bool hasRoom; public Blueprint.RoomDto room;
            public bool draft, paused;
            /// <summary>A finished house (no work left), kept for its name and window.</summary>
            public bool complete; public string name; public int storeys;
            /// <summary>Furniture in the plan: kind, anchor, orientation.</summary>
            public List<PartDto> fixtures = new List<PartDto>();
            public bool manual; public List<WallDto> walls; public List<OpeningDto> openings;
            public bool refund; public bool hasWall; public V3 wallA, wallB; public int wallHeight, wallBlock;
            public List<TaskDto> tasks = new List<TaskDto>(); public List<TowerDto> towers = new List<TowerDto>();
        }
        [Serializable] public class PartDto
        {
            public bool urgent;
            /// <summary>A siege engine's crew and the catapult's mark; broken by raiders and waiting to be mended.</summary>
            public int shooter, loader; public V3 aim; public bool hasAim, broken;
            public byte openingStyle; public int ownerId; public int kind, orientation; public V3 anchor; public bool hasBuild, built; public int have1, have2, produced;
            public int cost1, cost2, need1, need2;
            public int closed; // gearbox sides that refuse to connect (MechanicalPart.Closed)
            public bool open;  // a window's shutters (Hinged)
            public int quality; // furniture better than common (PartQuality)
            public float hive; // combs waiting in a beehive
            public bool infirmary; // a bed set aside for the sick
            public int relic = -1; // H4-1: a relíquia exposta num pedestal (a aparência), -1: nenhuma
        }
        [Serializable] public class RareDto { public string town; public int item; public double arrives; }
        /// <summary>A den: its pack or bear as numbers, hunger, the next wolf, a new pack on its way.</summary>
        [Serializable] public class LairDto
        {
            public int id, kind, count, daysUnfed, howlNight, idleHungryDays; public V3 at;
            public bool hungry, marked, found, quarrySeen, ateStock; public double nextGrowth, returnAt;
            /// <summary>H4-3: lobos-das-neves, urso-gigante.</summary>
            public int variant;
        }
        [Serializable] public class RaiderDto
        {
            public int kind, state, loot, lootCount, carryingId, preyId, struckById;
            public float3 position;
            public V3 home;
            public float heading, health, maxHealth, workTimer, stride, captureSeconds;
            public double stunnedUntil, strikeUntil, preyRetryAt;
            public bool moving, patrol;
            public int patrolX, patrolZ;
            /// <summary>A patrol orc's own errand (H1-2: a hunt is not kept, it is with the patrol again), the pile it goes for, whether it carries a catch.</summary>
            public int patrolDuty; public V3 patrolPile; public bool patrolCatch; public double patrolSince;
            /// <summary>The camp's scout: its spot, its look, on its way home.</summary>
            public bool scout, scoutLooked, scoutHomeward; public V3 scoutSpot; public double scoutLookUntil, scoutSince;
            /// <summary>At the orc camp (and where it is going there), and of the band the camp sent out.</summary>
            public bool atCamp, warband; public V3 campSpot; public double campNextAt;
        }
        [Serializable] public class CampStructureDto { public int kind, slot, level, facing; public V3 cell; public float health, work; public bool burnt; }
        [Serializable] public class ImmigrantDto { public bool active; public string name; public double until; public uint look; public int trait; public string fromTown; public int person; }
        /// <summary>A town's trader who comes back (older saves have none: two are made up on load).</summary>
        [Serializable] public class TraderDto
        {
            public string name; public uint look; public int trait, visits; public float friendship; public bool asked;
            /// <summary>H3-2: o morador conhecido (papel, ofício, item, casa, nível, compras, morto até).</summary>
            public int role, profession, makes, house, level, bought, boughtVisit; public double levelAt, goneUntil;
        }
        [Serializable] public class LogDto { public string text; public double time; public int kind; public bool hasAt; public V3 at; public int who; }
        [Serializable] public class OrderDto { public int recipe, mode, amount, made, sequence, settlement; public bool automatic, finished, paused, urgent; public int artisanId; public string artisanName; public bool artisanWarned; }
        [Serializable] public class TownDto
        {
            public VisitingCart visitor;
            public List<OutpostRoad> road = new List<OutpostRoad>();
            public float progress;
            public bool ready;
            public bool onRoad; public V3 cart;
            public string name, description; public int lx, lz, population; public float relation, prosperity;
            public int p1, p2, w1, w2, requestItem, requestCount, requestReward; public double nextTrader, requestUntil, nextDay, deliveryAt, blockedSince;
            public List<TraderDto> traders = new List<TraderDto>();
            public bool treaty; public double treatyDue;
            public bool known;
            public int villageLots;
            /// <summary>BASE-4: a town of the far ring (bigger, with more houses).</summary>
            public bool far;
        }
        [Serializable] public class ColonyDto
        {
            public int version = Version;
            public double time; public float timeScale, calendarRate; public int coins; public int[] materialCredit; public bool hasHuntingArea; public V3 huntMin, huntMax; public V3 banner; public int milestones;
            /// <summary>The village's name ("" in older saves).</summary>
            public string villageName = "";
            /// <summary>A bancada de depuração mexeu neste mundo (false nos saves antigos).</summary>
            public bool benchWorld;
            public bool hasHerbArea; public V3 herbMin, herbMax;
            public bool hasCampfire; public float fireX, fireY, fireZ;
            /// <summary>EXTRA-10: o nível da fogueira e a obra do próximo (o entregue e o trabalho feito).</summary>
            public int fireLevel, fireHave1, fireHave2, fireHave3; public bool fireBuilding; public float fireDone;
            /// <summary>Hidden trades found and the village's foraging toward them (0 in older saves).</summary>
            public int unlockFlags, foraged;
            public bool raining; public double weatherUntil; public uint weatherSeed;
            public bool stormy; public double lastRainEnd; public int weatherKind;
            /// <summary>H4-3: a frente cuja nevasca seguinte já foi anunciada.</summary>
            public double blizzardTold;
            /// <summary>The world's dryness and drought, and the wettest weather of the day being counted.</summary>
            public float dryness; public bool drought; public int wetToday, dayCounted;
            /// <summary>Caves already announced, as x,z pairs of their feature cells.</summary>
            public List<int> cavesFound = new List<int>();
            /// <summary>Defence: difficulty, stance, rally, alert; the orc camp and a raid on its way.</summary>
            public List<PatrolPoint> patrols = new List<PatrolPoint>();
            public int difficulty, stance; public bool hasRally, alert; public V3 rally;
            /// <summary>Lookout posts marked high up (none in older saves).</summary>
            public List<V3> lookouts = new List<V3>();
            public bool hasCamp, campBuilt, campCleared; public int campX, campZ, raids;
            /// <summary>The camp (H1-1): its totem, numbers, chief, band, and what a villager last saw of it.</summary>
            public V3 campCenter; public int warriors; public float supply, campAlert; public bool started, chiefAlive, bandArrived;
            public double chiefBackAt, growAt, departAt, retryAt, seenAt; public int band, seenWarriors, seenBy;
            public List<CampStructureDto> campStructures = new List<CampStructureDto>();
            /// <summary>H1-3: a destroyed camp's ruins and when the next band settles; the attack under way.</summary>
            public List<CampStructureDto> campRuins = new List<CampStructureDto>();
            public double campReturnAt;
            public bool hasAssault, assaultRetreatOrdered, assaultRetreating, assaultDeparted; public int assaultObjective, assaultPhase, assaultWorker;
            public double assaultRetryAt, assaultToldChiefAt;
            /// <summary>H1-4: the banner: the meter, where it is (and who carries it), the days at the camp, and the defeat.</summary>
            public Banners.BannerSave bannerState = new Banners.BannerSave();
            /// <summary>The camp's patrol as a whole (H1-2).</summary>
            public OrcPatrols.PartySave orcPatrol = new OrcPatrols.PartySave();
            public List<int> campLoot = new List<int>();
            public List<V3> campNotices = new List<V3>();
            public bool raidComing; public double raidAt; public int raidStrength; public bool raidChief;
            public List<RaiderDto> raiders = new List<RaiderDto>();
            public List<V3> raidEdits = new List<V3>();
            /// <summary>What the trapper does with a catch (0 let go, 1 meat). EXTRA-3: os mascotes vão
            /// com a fauna (WildAnimal domado com Pet), sem lista própria.</summary>
            public int catchPolicy;
            /// <summary>Pens and their animals.</summary>
            public List<PenDto> pens = new List<PenDto>();
            /// <summary>Regions seen on journeys: x, z pairs.</summary>
            public List<int> knownRegions = new List<int>();
            /// <summary>Wild animals by region: x, z, rabbits, deer, and the females of each (EXTRA-1), six numbers each.</summary>
            public List<int> fauna = new List<int>();
            /// <summary>Births on their way by region: rabbits, deer.</summary>
            public List<float> faunaBirths = new List<float>();
            /// <summary>The hunting zone spares the females (EXTRA-1 E).</summary>
            public bool huntSpare;
            public List<WildAnimal> wildlife = new List<WildAnimal>();
            /// <summary>Wolf and bear dens, once placed.</summary>
            public bool lairsPlaced; public List<LairDto> lairs = new List<LairDto>();
            /// <summary>Trees the village planted (base, stage, days) and spots marked for saplings.</summary>
            public List<PlantedDto> planted = new List<PlantedDto>();
            public List<V3> plantOrders = new List<V3>();
            /// <summary>Underground regions the villagers have seen (see Exploration).</summary>
            public List<V3> explored = new List<V3>();
            public List<HarvestDto> harvest = new List<HarvestDto>();
            public List<StockpileDto> stockpiles = new List<StockpileDto>();
            public List<GroundDto> ground = new List<GroundDto>();
            public List<FieldDto> fields = new List<FieldDto>();
            public List<VillagerDto> villagers = new List<VillagerDto>();
            public List<SiteDto> sites = new List<SiteDto>();
            public List<PartDto> parts = new List<PartDto>();
            /// <summary>Chains laid round two sprockets, by their anchors (none in older saves).</summary>
            public List<V3> chainA = new List<V3>(), chainB = new List<V3>();
            public List<OrderDto> orders = new List<OrderDto>();
            public List<TownDto> towns = new List<TownDto>();
            public List<MarketDto> market = new List<MarketDto>();
            /// <summary>The log as plain lines: what saves made before messages had kinds hold
            /// (read for them only).</summary>
            public List<string> log = new List<string>();
            public List<LogDto> messages = new List<LogDto>();
            /// <summary>Someone waiting for an answer to live in the village.</summary>
            public ImmigrantDto immigrant;
            /// <summary>When villagers stop work to eat and sleep (0: the defaults, as in older saves).</summary>
            public float eatBelow, sleepBelow;
            /// <summary>The mayor's villager id (0: nobody).</summary>
            public int mayorId;
            /// <summary>Kinds of work suspended for everyone (bits of WorkKind; 0 in older saves).</summary>
            public int suspended;
            /// <summary>The village's title reached (0, a camp, in older saves).</summary>
            public int rank;
            /// <summary>Where the settlers came from (0, the valley, in older saves).</summary>
            public int origin;
            /// <summary>Beds set aside for travellers, by anchor.</summary>
            public List<V3> travellerBeds = new List<V3>();
            /// <summary>Furniture in the stock better than common: item, quality, count.</summary>
            public List<V3> fineGoods = new List<V3>();
            /// <summary>Gold spent: a festival, a visiting master, rare orders on their way.</summary>
            public double festivalUntil, masterUntil; public int masterTrade;
            /// <summary>Encounters that happened (bits) and the one waiting (index + 1).</summary>
            public int encountersSeen, encounterPending;
            /// <summary>The paths chosen (bits) and the herald's choices waiting.</summary>
            public int pathsChosen, pathsPending, interestDay, pathsStance, government;
            public List<OutpostSave> outposts = new List<OutpostSave>();
            /// <summary>H2-4: postos descobertos e tomados, o bando ao posto, a guarnição e os grupos de reforço.</summary>
            public PostRaids.PostRaidSave postRaids = new PostRaids.PostRaidSave();
            /// <summary>Settlements (BASE-3), the village first, each with its stock.</summary>
            public List<Settlements.SettlementSave> settlements = new List<Settlements.SettlementSave>();
            /// <summary>Groups travelling on the road (BASE-2): route, progress, members, meetings.</summary>
            public List<Travel.GroupSave> travel = new List<Travel.GroupSave>();
            /// <summary>EXTRA-2: os caminhos guardados nas linhas de carroça e os pontos da volta de quem chegou por eles.</summary>
            public Routes.RouteSave routes = new Routes.RouteSave();
            /// <summary>EXTRA-4: a pintura do mapa (só as colunas vistas), e o bando a pé visto pela última vez.</summary>
            public MapPaintSave mapPaint;
            public MapSeen.Save looseSeen = new MapSeen.Save();
            /// <summary>H2-2: as carroças, as obras de caminho marcadas fora da vila e a trilha pisada.</summary>
            public List<Carts.CartSave> carts = new List<Carts.CartSave>();
            public List<RoadWorks.WorkSave> roadWorks = new List<RoadWorks.WorkSave>();
            public Trails.TrailSave trails;
            /// <summary>The village's book of the dead (H3-4).</summary>
            public List<VillageRecord.EntrySave> record = new List<VillageRecord.EntrySave>();
            public RegionalDiscovery.SiteDto[] regionalSites;
            /// <summary>The tutorial's steps done and the guides shown (bits), and whether the tutorial was put away.</summary>
            public int guidesShown, stepsDone; public bool tutorialDismissed;
            public List<RareDto> rareOrders = new List<RareDto>();
            /// <summary>H4-1: os salões profundos (só números), as tábuas e o primeiro rastejante visto.</summary>
            public DeepCaveSave deep = new DeepCaveSave();
            /// <summary>H4-2: as regras de uso e as reservas de cada poção.</summary>
            public AlchemySave alchemy = new AlchemySave();
            /// <summary>H2-6: milícia (marca, arma, convocação), suportes, montagem das máquinas e expedições.</summary>
            public H26Save h26 = new H26Save();
            /// <summary>H2-3: trechos conhecidos pelos orcs, o bando de estrada, a escolta, a ajuda, as caravanas vizinhas.</summary>
            public Ambushes.AmbushSave ambush = new Ambushes.AmbushSave();
            /// <summary>H3-1: a história de cada posto (idade, entregas, fundadores), as cidades e os lotes.</summary>
            public Cities.CitiesSave cities = new Cities.CitiesSave();
            /// <summary>H3-2: chefe, guerra, aliança, queixa, rixa, enviados e emissários, bandos, ruínas.</summary>
            public DiplomacySave diplomacy = new DiplomacySave();
            /// <summary>H4-3: o fogo das tendas armadas.</summary>
            public FrostSave frost = new FrostSave();
            /// <summary>H4-3: o gelo das caixas de gelo; o maciço (urso, troll, elementais, populações).</summary>
            public ColdStoreSave coldStore = new ColdStoreSave();
            public MassifSave massif = new MassifSave();
            /// <summary>H4-6: a lava, o que arde, o dragão, as criaturas do vulcão, o altar e o Mago.</summary>
            public VolcanoSave volcano = new VolcanoSave();
            public SpellFieldSave spells = new SpellFieldSave();
            /// <summary>BASE-5: a luta das fichas (quem luta, o golpe em preparação, as áreas no chão).</summary>
            public Hearth.Fighting.CombatSave combat = new Hearth.Fighting.CombatSave();
            /// <summary>H4-5: a floresta ancestral (Favor, pactos, guardiões, árvores, rito) e as mudas ancestrais.</summary>
            public ForestSave forest = new ForestSave();
            /// <summary>H4-4: o pântano (mancha, raízes, coração, bruxa, populações, ninhos, sangrias, marcos, incenso).</summary>
            public SwampSave swamp = new SwampSave();
            /// <summary>H3-3: governo, decreto, assembleia e promessa, contratos, tributo, feira e treino.</summary>
            public GovernmentSave government3 = new GovernmentSave();
            /// <summary>Ofícios (lote 1): as peças notáveis (qualidade e autoria) com quem as guarda.</summary>
            public PiecesSave pieces = new PiecesSave();
            /// <summary>H4-7: o relógio de eventos e o evento em curso (todas as fases), as crateras, o segundo acampamento.</summary>
            public WorldEventSave worldEvents = new WorldEventSave();
        }

        public static string Folder => Path.Combine(Application.persistentDataPath, "aconchego");
        static List<V3> LookoutsOf(EntityManager em)
        {
            var list = new List<V3>();
            foreach (LookoutPost p in Lookouts.Of(em)) list.Add(new V3(p.Cell));
            return list;
        }

        static string WorldFile(string folder) => Path.Combine(folder, "world.vox");
        static string ColonyFile(string folder) => Path.Combine(folder, "colony.json");

        public static bool Exists(string folder = null) =>
            File.Exists(WorldFile(folder ?? Folder)) && File.Exists(ColonyFile(folder ?? Folder));

        // ------------------------------------------------------------------ save

        public static void Save(EntityManager em, string folder = null)
        {
            folder ??= Folder;
            Directory.CreateDirectory(folder);
            VoxelWorldSave.WriteFile(WorldFile(folder), VoxelWorldSave.Capture(em));
            File.WriteAllText(ColonyFile(folder), JsonUtility.ToJson(Capture(em), prettyPrint: false));
        }

        public static ColonyDto Capture(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            bool hasCamp = em.HasComponent<OrcCamp>(colony);
            OrcCamp camp = hasCamp ? em.GetComponentData<OrcCamp>(colony) : default;
            HuntingArea? huntingArea = Hunting.Area(em, colony);
            List<Entity> settlementOrder;
            var dto = new ColonyDto
            {
                time = em.GetComponentData<WorldTime>(colony).Seconds,
                raining = em.HasComponent<Weather>(colony) && em.GetComponentData<Weather>(colony).Raining,
                weatherUntil = em.HasComponent<Weather>(colony) ? em.GetComponentData<Weather>(colony).Until : 0,
                weatherSeed = em.HasComponent<Weather>(colony) ? em.GetComponentData<Weather>(colony).Seed : 0,
                stormy = em.HasComponent<Weather>(colony) && em.GetComponentData<Weather>(colony).Heavy,
                lastRainEnd = em.HasComponent<Weather>(colony) ? em.GetComponentData<Weather>(colony).LastRainEnd : 0,
                weatherKind = em.HasComponent<Weather>(colony) ? (int)em.GetComponentData<Weather>(colony).Kind : 0,
                blizzardTold = em.HasComponent<Weather>(colony) ? em.GetComponentData<Weather>(colony).BlizzardTold : 0,
                dryness = em.HasComponent<Weather>(colony) ? em.GetComponentData<Weather>(colony).Dryness : 0f,
                drought = em.HasComponent<Weather>(colony) && em.GetComponentData<Weather>(colony).Drought,
                wetToday = em.HasComponent<Weather>(colony) ? em.GetComponentData<Weather>(colony).WetToday : 0,
                dayCounted = em.HasComponent<Weather>(colony) ? em.GetComponentData<Weather>(colony).DayCounted : 0,
                cavesFound = CavesOf(em, colony),
                planted = PlantedOf(em, colony),
                fauna = FaunaOf(em, colony),
                faunaBirths = FaunaBirthsOf(em, colony),
                wildlife = WildlifeOf(em),
                lairsPlaced = em.HasBuffer<PredatorLair>(colony), lairs = LairsOf(em, colony),
                deep = DeepCaveSave.Capture(em),
                alchemy = AlchemySave.Capture(em),
                frost = FrostSave.Capture(em),
                coldStore = ColdStoreSave.Capture(em),
                massif = MassifSave.Capture(em),
                volcano = VolcanoSave.Capture(em),
                spells = SpellFieldSave.Capture(em),
                combat = Hearth.Fighting.CombatSave.Capture(em),
                forest = ForestSave.Capture(em),
                swamp = SwampSave.Capture(em),
                worldEvents = WorldEventSave.Capture(em, All(em, typeof(Raider))), // H4-7
                settlements = Settlements.Capture(em, out settlementOrder),
                travel = Travel.Capture(em, All(em, typeof(Raider))),
                ambush = Ambushes.Capture(em, All(em, typeof(Raider))),
                carts = Carts.Capture(em),
                roadWorks = RoadWorks.Capture(em),
                trails = em.World.GetExistingSystemManaged<TrailSystem>()?.Capture(),
                record = VillageRecord.Capture(em),
                regionalSites = RegionalDiscovery.Capture(em, colony),
                knownRegions = KnownOf(em, colony),
                pens = PensOf(em),
                catchPolicy = (int)TrapperRules.Of(em),
                difficulty = (int)Defense.Rules(em).Difficulty, stance = (int)Defense.Rules(em).Stance,
                hasRally = Defense.Rules(em).HasRally, rally = new V3(Defense.Rules(em).Rally), alert = Defense.Rules(em).Alert,
                lookouts = LookoutsOf(em),
                hasCamp = hasCamp, campBuilt = camp.Built, campCleared = camp.Cleared,
                campX = camp.Location.x, campZ = camp.Location.y,
                raids = camp.Raids, campCenter = new V3(camp.Center), warriors = camp.Warriors, supply = camp.Supply, campAlert = camp.Alert,
                started = camp.Started, chiefAlive = camp.ChiefAlive, bandArrived = camp.BandArrived, chiefBackAt = camp.ChiefBackAt,
                growAt = camp.GrowAt, departAt = camp.DepartAt, retryAt = camp.RetryAt, seenAt = camp.SeenAt, band = (int)camp.Band,
                seenWarriors = camp.SeenWarriors, seenBy = camp.SeenBy, campStructures = CampStructuresOf(em), campLoot = CampLootOf(em, colony),
                campRuins = CampRuinsOf(em), campReturnAt = camp.ReturnAt,
                campNotices = CampNoticesOf(em, colony),
                orcPatrol = OrcPatrols.Capture(em),
                raidComing = em.HasComponent<RaidWarning>(colony),
                raidAt = em.HasComponent<RaidWarning>(colony) ? em.GetComponentData<RaidWarning>(colony).ArriveAt : 0,
                raidStrength = em.HasComponent<RaidWarning>(colony) ? em.GetComponentData<RaidWarning>(colony).Strength : 0,
                raidChief = em.HasComponent<RaidWarning>(colony) && em.GetComponentData<RaidWarning>(colony).Chief,
                raiders = RaidersOf(em),
                plantOrders = PlantOrdersOf(em, colony),
                timeScale = math.max(1f, em.GetComponentData<ColonyClock>(colony).TimeScale),
                calendarRate = em.GetComponentData<ColonyClock>(colony).EffectiveCalendarRate,
                coins = em.GetComponentData<Treasury>(colony).Coins,
                materialCredit = BuildCredit.Of(em).Capture(),
                hasHuntingArea = huntingArea.HasValue, huntSpare = huntingArea.HasValue && huntingArea.Value.SpareFemales,
                huntMin = new V3(huntingArea.GetValueOrDefault().Min),
                huntMax = new V3(huntingArea.GetValueOrDefault().Max),
                banner = em.HasComponent<ColonyBanner>(colony) ? new V3(em.GetComponentData<ColonyBanner>(colony).Cell) : default,
                villageName = VillageName.Of(em),
                benchWorld = em.HasComponent<BenchWorld>(colony),
                hasHerbArea = em.HasComponent<HerbArea>(colony),
                hasCampfire = em.HasComponent<ColonyCampfire>(colony),
                fireX = em.HasComponent<ColonyCampfire>(colony) ? em.GetComponentData<ColonyCampfire>(colony).At.x : 0f,
                fireY = em.HasComponent<ColonyCampfire>(colony) ? em.GetComponentData<ColonyCampfire>(colony).At.y : 0f,
                fireZ = em.HasComponent<ColonyCampfire>(colony) ? em.GetComponentData<ColonyCampfire>(colony).At.z : 0f,
                herbMin = em.HasComponent<HerbArea>(colony) ? new V3(em.GetComponentData<HerbArea>(colony).Min) : default,
                herbMax = em.HasComponent<HerbArea>(colony) ? new V3(em.GetComponentData<HerbArea>(colony).Max) : default,
                milestones = em.HasComponent<ColonyMilestones>(colony) ? em.GetComponentData<ColonyMilestones>(colony).Reached : 0,
                unlockFlags = em.HasComponent<ColonyUnlocks>(colony) ? em.GetComponentData<ColonyUnlocks>(colony).Flags : 0,
                foraged = em.HasComponent<ColonyUnlocks>(colony) ? em.GetComponentData<ColonyUnlocks>(colony).Foraged : 0,
            };
            VillageFire fire = VillageFires.Of(em);
            dto.fireLevel = fire.Level; dto.fireBuilding = fire.Building; dto.fireDone = fire.Done;
            dto.fireHave1 = fire.Have1; dto.fireHave2 = fire.Have2; dto.fireHave3 = fire.Have3;
            dto.outposts = Outposts.Capture(em, settlementOrder);
            dto.cities = Cities.Capture(em); // H3-1
            dto.postRaids = PostRaids.Capture(em, All(em, typeof(Raider)));
            dto.h26 = H26Save.Capture(em);
            dto.routes = Routes.Capture(em); // EXTRA-2
            dto.mapPaint = em.World.GetExistingSystemManaged<MapPaintSystem>()?.Capture(); // EXTRA-4
            dto.looseSeen = MapSeen.Capture(em, colony);
            dto.diplomacy = DiplomacySave.Capture(em, All(em, typeof(Raider))); // H3-2
            dto.government3 = GovernmentSave.Capture(em); // H3-3
            dto.pieces = PiecesSave.Capture(em); // Ofícios
            using (var stateQuery = em.CreateEntityQuery(typeof(VoxelWorldState)))
            {
                if (!stateQuery.IsEmpty)
                {
                    VoxelWorldState state = stateQuery.GetSingleton<VoxelWorldState>();
                    if (state.Explored.IsCreated)
                        foreach (int3 region in state.Explored) dto.explored.Add(new V3(region));
                }
            }
            foreach (HarvestOrder h in em.GetBuffer<HarvestOrder>(colony))
                dto.harvest.Add(new HarvestDto { kind = (int)h.Kind, voxel = new V3(h.Voxel) });
            if (em.HasBuffer<RaidEdit>(colony))
                foreach (RaidEdit edit in em.GetBuffer<RaidEdit>(colony))
                    dto.raidEdits.Add(new V3(edit.Voxel));
            dto.mayorId = Mayors.MayorId(em);
            dto.suspended = WorkRules.Rules(em).Suspended;
            dto.rank = TownRanks.Of(em).Rank;
            dto.origin = (int)ColonyOrigin.Of(em);
            {
                Entity c = Colony.Ensure(em);
                if (em.HasComponent<Festival>(c)) dto.festivalUntil = em.GetComponentData<Festival>(c).Until;
                EncounterState met = Encounters.Of(em);
                dto.encountersSeen = met.Seen;
                dto.encounterPending = met.Pending;
                ColonyPaths paths = TownPaths.Of(em);
                dto.pathsChosen = paths.Chosen;
                dto.pathsPending = paths.Pending;
                dto.interestDay = paths.LastInterestDay;
                dto.pathsStance = (int)paths.Stance;
                dto.government = (int)paths.Government;
                GuideState guides = Guides.Of(em);
                dto.guidesShown = guides.Shown;
                dto.stepsDone = guides.StepsDone;
                dto.tutorialDismissed = guides.TutorialDismissed;
                if (em.HasComponent<VisitingMaster>(c))
                {
                    dto.masterUntil = em.GetComponentData<VisitingMaster>(c).Until;
                    dto.masterTrade = (int)em.GetComponentData<VisitingMaster>(c).Trade;
                }
                if (em.HasBuffer<RareOrder>(c))
                    foreach (RareOrder o in em.GetBuffer<RareOrder>(c))
                        dto.rareOrders.Add(new RareDto { town = o.Town.ToString(), item = (int)o.Item, arrives = o.Arrives });
            }
            if (em.HasBuffer<FineGoods>(Colony.Ensure(em)))
                foreach (FineGoods g in em.GetBuffer<FineGoods>(Colony.Ensure(em)))
                    dto.fineGoods.Add(new V3(new int3((int)g.Item, (int)g.Quality, g.Count)));
            foreach (Entity bed in All(em, typeof(BedOwner)))
                if (em.GetComponentData<BedOwner>(bed).OwnerId == Travellers.BedForTravellers && em.HasComponent<MechanicalPart>(bed))
                    dto.travellerBeds.Add(new V3(em.GetComponentData<MechanicalPart>(bed).Anchor));
            NeedsPolicy policy = NeedsPolicy.Of(em);
            dto.eatBelow = policy.EatBelow;
            dto.sleepBelow = policy.SleepBelow;
            if (em.HasComponent<PendingImmigrant>(colony) && em.GetComponentData<PendingImmigrant>(colony).Active)
            {
                PendingImmigrant p = em.GetComponentData<PendingImmigrant>(colony);
                dto.immigrant = new ImmigrantDto { active = true, name = p.Name.ToString(), until = p.Until, look = p.Look, trait = (int)p.Trait, fromTown = p.FromTown.ToString(), person = p.Person };
            }
            foreach (ColonyMessage m in em.GetBuffer<ColonyMessage>(colony))
                dto.messages.Add(new LogDto { text = m.Text.ToString(), time = m.Time, kind = (int)m.Kind, hasAt = m.HasAt, at = new V3(m.At), who = m.Who });

            foreach (Entity e in All(em, typeof(Stockpile)))
            {
                Stockpile p = em.GetComponentData<Stockpile>(e);
                var s = new StockpileDto
                {
                    min = new V3(p.Min), sx = p.Size.x, sz = p.Size.y, allowed = (long)p.Allowed, allowed2 = (long)p.Allowed2, allowed3 = (long)p.Allowed3, allowed4 = (long)p.Allowed4, priority = p.Priority,
                    container = p.Container != Entity.Null, perSlot = p.SlotLimit, protect = p.Protected,
                };
                foreach (StockpileSlot slot in em.GetBuffer<StockpileSlot>(e))
                    s.slots.Add(new SlotDto { item = (int)slot.Item, count = slot.Count, spoil = slot.Spoil, unitCost = slot.UnitCost });
                dto.stockpiles.Add(s);
            }
            foreach (Entity e in All(em, typeof(GroundItem)))
            {
                GroundItem g = em.GetComponentData<GroundItem>(e);
                dto.ground.Add(new GroundDto { urgent = em.HasComponent<HaulFirst>(e), item = (int)g.Item, count = g.Count, cell = new V3(g.Cell), spoil = g.Spoil });
            }
            foreach (Entity e in All(em, typeof(Field)))
            {
                Field f = em.GetComponentData<Field>(e);
                var fd = new FieldDto { min = new V3(f.Min), sx = f.Size.x, sz = f.Size.y, crop = (int)f.Crop, fertilizeMarked = f.FertilizeMarked };
                foreach (FieldCell c in em.GetBuffer<FieldCell>(e))
                    fd.cells.Add(new CellDto { stage = (int)c.Stage, growth = c.Growth, waterDays = c.WaterDays, fertilized = c.Fertilized, ashen = c.Ashen });
                dto.fields.Add(fd);
            }
            foreach (Entity e in All(em, typeof(Villager)))
            {
                Villager v = em.GetComponentData<Villager>(e);
                if (v.IsTrader) continue;
                VillagerNeeds n = em.GetComponentData<VillagerNeeds>(e);
                VillagerBody b = em.GetComponentData<VillagerBody>(e);
                Carrying c = em.GetComponentData<Carrying>(e);
                if (em.HasBuffer<ExtraLoad>(e))
                    foreach (var extra in em.GetBuffer<ExtraLoad>(e, true))
                        dto.ground.Add(new GroundDto { item = (int)extra.Item, count = extra.Count, cell = new V3(b.Feet) });
                CraftBag bag = em.GetComponentData<CraftBag>(e);
                float3 p = VillagerBody.Centre(b.Feet);
                // Whatever was brought to a station but not yet used (both materials) comes back:
                // in the hands when they are free or hold the same, else on the ground at the
                // villager's feet (hauled back to the stock). Nothing is lost.
                for (int k = 0; k < 3; k++)
                {
                    Item item = k == 0 ? bag.A : k == 1 ? bag.B : Item.Flask;
                    int count = k == 0 ? bag.NA : k == 1 ? bag.NB : bag.NC;
                    if (count <= 0) continue;
                    if (c.Count == 0) c = new Carrying { Item = item, Count = count };
                    else if (c.Item == item) c.Count += count;
                    else dto.ground.Add(new GroundDto { item = (int)item, count = count, cell = new V3(b.Feet) });
                }
                var vd = new VillagerDto
                {
                    patrolGroup = v.PatrolGroup, patrolNext = v.PatrolNext, nightDuty = v.NightDuty, alwaysDuty = v.AlwaysDuty,
                    name = v.Name.ToString(), id = v.Id, profession = (int)v.Profession, experience = v.Experience, look = v.Look, face = v.Face, trait = (int)v.Trait,
                    lineage = (int)v.Lineage, merit = (int)v.Merit,
                    haul = v.CanHaul, build = v.CanBuild, workOff = v.WorkOff, food = n.Food, energy = n.Energy, mood = n.Mood, health = n.Health,
                    x = p.x, y = p.y, z = p.z, heading = b.Heading,
                    carryItem = (int)c.Item, carryCount = c.Count, carryUnitCost = c.UnitCost,
                    cart = em.HasComponent<HaulGear>(e) && em.GetComponentData<HaulGear>(e).Cart,
                    eatBelow = em.HasComponent<VillagerPolicy>(e) ? em.GetComponentData<VillagerPolicy>(e).EatBelow : 0f,
                    sleepBelow = em.HasComponent<VillagerPolicy>(e) ? em.GetComponentData<VillagerPolicy>(e).SleepBelow : 0f,
                    lunchItem = em.HasComponent<Lunch>(e) ? (int)em.GetComponentData<Lunch>(e).Food : 0,
                    lunchCount = em.HasComponent<Lunch>(e) ? em.GetComponentData<Lunch>(e).Count : 0,
                };
                if (em.HasBuffer<MealMemory>(e))
                    foreach (MealMemory m in em.GetBuffer<MealMemory>(e)) vd.meals.Add((int)m.Food);
                vd.retired = v.Retired;
                vd.lantern = v.Lantern;
                if (em.HasComponent<Candle>(e)) { vd.candle = em.GetComponentData<Candle>(e).Left; vd.candleLit = em.GetComponentData<Candle>(e).Lit; }
                if (em.HasComponent<CandleWanted>(e)) vd.candleWanted = em.GetComponentData<CandleWanted>(e).Out ? 2 : 1;
                if (em.HasComponent<PotionEffect>(e)) { vd.potion = (int)em.GetComponentData<PotionEffect>(e).Kind; vd.potionUntil = em.GetComponentData<PotionEffect>(e).Until; }
                if (em.HasComponent<Hangover>(e)) { vd.hangoverFrom = em.GetComponentData<Hangover>(e).From; vd.hangoverUntil = em.GetComponentData<Hangover>(e).Until; }
                if (em.HasComponent<CarriedPotion>(e)) { vd.carriedPotion = (int)em.GetComponentData<CarriedPotion>(e).Kind; vd.carriedPotionCount = em.GetComponentData<CarriedPotion>(e).Count; }
                if (em.HasComponent<PotionOrder>(e)) vd.potionOrder = (int)em.GetComponentData<PotionOrder>(e).Kind;
                if (em.HasComponent<Druid>(e))
                {
                    Druid d = em.GetComponentData<Druid>(e);
                    vd.druidVigor = d.Vigor; vd.druidForm = (int)d.Form; vd.druidSilenced = d.Silenced; vd.druidAutoForm = d.AutoForm;
                    vd.druidOwlGoing = d.OwlGoing; vd.owlX = d.OwlGoal.x; vd.owlY = d.OwlGoal.y; vd.owlZ = d.OwlGoal.z; vd.druidGroveLost = d.GroveLost;
                }
                if (Spells.Casts(em, e))
                {
                    Spellbook book = Spells.Book(em, e);
                    for (int s = 0; s <= (int)Spells.Last; s++) vd.spellModes.Add((int)book.Mode((Spell)s));
                    vd.spellReserve = book.Reserve; vd.spellPractice = book.Practice; vd.spellSawNest = book.SawNest;
                    if (em.HasBuffer<SpellRecharge>(e))
                        foreach (SpellRecharge r in em.GetBuffer<SpellRecharge>(e, true)) { vd.spellWaits.Add((int)r.Spell); vd.spellReady.Add(r.Until); }
                }
                if (em.HasComponent<InRite>(e)) { vd.riteStart = em.GetComponentData<InRite>(e).Start; vd.riteHealth = em.GetComponentData<InRite>(e).HealthAtStart; }
                if (em.HasComponent<LostInForest>(e))
                {
                    LostInForest lost = em.GetComponentData<LostInForest>(e);
                    vd.lost = true; vd.lostEscorted = lost.Escorted; vd.lostX = lost.Exit.x; vd.lostY = lost.Exit.y; vd.lostZ = lost.Exit.z;
                }
                if (em.HasComponent<Disarmed>(e)) vd.disarmedUntil = em.GetComponentData<Disarmed>(e).Until;
                if (em.HasComponent<SawWhiteDeer>(e)) vd.sawWhiteDeer = em.GetComponentData<SawWhiteDeer>(e).Last;
                vd.ironSword = v.IronSword;
                if (em.HasComponent<Illness>(e))
                {
                    Illness ill = em.GetComponentData<Illness>(e);
                    vd.illness = ill.Severity; vd.illUntil = ill.Until; vd.illKind = (int)ill.Kind;
                    vd.illHalfTreatments = ill.HalfTreatments; vd.illTreatedDay = ill.TreatedDay; vd.illCountedDay = ill.CountedDay; vd.illStartedDay = ill.StartedDay;
                    vd.illSleptInBed = ill.SleptInBed; vd.illHadTea = ill.HadTea;
                }
                if (em.HasComponent<Immunity>(e)) vd.immuneUntil = em.GetComponentData<Immunity>(e).Until;
                if (em.HasComponent<Family>(e)) { Family f = em.GetComponentData<Family>(e); vd.partner = f.PartnerId; vd.happyDays = f.HappyDays; vd.children = f.Children; }
                FamilyRings rings = Rings.Of(em, e);
                vd.ringWedding = rings.Wedding; vd.ringsKept = rings.Kept;
                vd.childAge = em.HasComponent<Child>(e) ? em.GetComponentData<Child>(e).AgeDays : -1f;
                if (em.HasComponent<Equipment>(e)) { vd.helmet = em.GetComponentData<Equipment>(e).Helmet; vd.vest = em.GetComponentData<Equipment>(e).Vest; vd.coat = em.GetComponentData<Equipment>(e).Coat; vd.suit = em.GetComponentData<Equipment>(e).Suit; vd.scales = em.GetComponentData<Equipment>(e).Scales; vd.longbow = em.GetComponentData<Equipment>(e).Longbow;
                    vd.mask = em.GetComponentData<Equipment>(e).Mask; vd.maskLeft = em.GetComponentData<Equipment>(e).MaskLeft; vd.scaleVest = em.GetComponentData<Equipment>(e).ScaleVest; vd.starBlade = em.GetComponentData<Equipment>(e).StarBlade;
                    vd.blackSword = em.GetComponentData<Equipment>(e).BlackSword; vd.obsidianArrow = em.GetComponentData<Equipment>(e).ObsidianArrow; }
                // H4-4: o Miasma, o veneno, o puxão e o trato com a bruxa.
                if (em.HasComponent<Miasma>(e)) { Miasma mi = em.GetComponentData<Miasma>(e); vd.miasma = mi.Value; vd.miasmaSince = mi.Since; vd.miasmaInside = mi.Inside; }
                if (em.HasComponent<SpiderPoison>(e)) vd.poisonUntil = em.GetComponentData<SpiderPoison>(e).Until;
                if (em.HasComponent<Tongued>(e)) vd.tonguedUntil = em.GetComponentData<Tongued>(e).Until;
                if (em.HasComponent<WitchOrder>(e)) { WitchOrder wo = em.GetComponentData<WitchOrder>(e); vd.witchService = (int)wo.Service; vd.witchPay = (int)wo.Pay; vd.witchArg = wo.Arg; }
                if (em.HasComponent<Warmth>(e))
                {
                    Warmth wm = em.GetComponentData<Warmth>(e);
                    vd.warmth = wm.Value; vd.warmthSince = wm.Since; vd.warmthFelt = wm.Felt; vd.warmthLevel = wm.Level;
                    vd.warmthColdGround = wm.ColdGround; vd.warmthNearFire = wm.NearFire;
                }
                if (em.HasComponent<KnockedOut>(e))
                {
                    vd.urgent = em.HasComponent<WorkFirst>(e);
                    KnockedOut knocked = em.GetComponentData<KnockedOut>(e);
                    vd.knockedUntil = knocked.DiesAt;
                    vd.knockedFinishing = knocked.Finishing;
                }
                if (em.HasComponent<Away>(e)) { Away a = em.GetComponentData<Away>(e); vd.awayUntil = a.ReturnAt; vd.awayX = a.Region.x; vd.awayZ = a.Region.y; vd.awayGate = new V3(a.Gate); vd.towardX = a.Toward.x; vd.towardZ = a.Toward.y; }
                if (em.HasBuffer<VillagerDeed>(e))
                    foreach (VillagerDeed d in em.GetBuffer<VillagerDeed>(e)) { vd.deeds.Add((int)d.Kind); vd.deeds.Add(d.Count); }
                vd.titlesTold = em.HasComponent<VillagerTitles>(e) ? em.GetComponentData<VillagerTitles>(e).Announced : 0;
                vd.titles = v.Titles; vd.marks = (int)v.Marks; vd.strongLineage = v.StrongLineage;
                vd.mind = v.Stats.Mind; vd.body = v.Stats.Body; vd.spirit = v.Stats.Spirit;
                if (em.HasComponent<VillagerLife>(e))
                {
                    VillagerLife life = em.GetComponentData<VillagerLife>(e);
                    vd.surname = life.Surname; vd.parentA = life.ParentA; vd.parentB = life.ParentB;
                    vd.raidsWon = life.RaidsWon; vd.expeditions = life.Expeditions; vd.envoyTrips = life.EnvoyTrips; vd.childrenRaised = life.ChildrenRaised;
                    vd.lifeFlags = (int)life.Flags; vd.marksOffered = (int)life.Offered; vd.noPairUntil = life.NoPairUntilDay; vd.guardian = life.GuardianId;
                    vd.leftPost = life.LeftPost == Entity.Null ? 0 : settlementOrder.IndexOf(life.LeftPost) + 1;
                }
                if (em.HasBuffer<Bond>(e))
                    foreach (Bond bond in em.GetBuffer<Bond>(e))
                    {
                        vd.bondIds.Add(bond.Id); vd.bondValues.Add(bond.Value); vd.bondFed.Add(bond.Fed); vd.bondSince.Add(bond.Since);
                    }
                if (em.HasComponent<Captive>(e))
                {
                    Captive held = em.GetComponentData<Captive>(e);
                    vd.captiveInTransit = !held.AtCamp;
                    vd.captiveKillAt = held.KillAt;
                    vd.captiveWarned = held.Warned;
                }
                if (em.HasComponent<Assaulting>(e))
                {
                    Assaulting a = em.GetComponentData<Assaulting>(e);
                    vd.assaulting = true;
                    vd.assaultFreed = a.Freed;
                    vd.assaultHealth = a.LastHealth;
                }
                if (em.HasComponent<Lent>(e)) vd.lentUntil = em.GetComponentData<Lent>(e).Until;
                if (em.HasBuffer<ComradeGear>(e))
                    foreach (ComradeGear g in em.GetBuffer<ComradeGear>(e, true)) vd.comradeGear.Add(new PiecesSave.LoadDto(g));
                if (em.HasComponent<ToolGrade>(e))
                {
                    ToolGrade tools = em.GetComponentData<ToolGrade>(e);
                    vd.ironPickaxe = tools.IronPickaxe;
                    vd.ironAxe = tools.IronAxe;
                    vd.blackPickaxe = tools.BlackPickaxe;
                    vd.blackAxe = tools.BlackAxe;
                    vd.pickaxe = tools.Pickaxe;
                    vd.axe = tools.Axe;
                }
                if (em.HasComponent<TradeExperience>(e))
                    foreach (ushort xp in em.GetComponentData<TradeExperience>(e).ByProfession) vd.xpBy.Add(xp);
                if (em.HasComponent<MoodHistory>(e))
                {
                    MoodHistory h = em.GetComponentData<MoodHistory>(e);
                    vd.moodHourAgo = h.HourAgo; vd.moodLastSample = h.LastSample; vd.moodSampledAt = h.SampledAt;
                }
                if (em.HasComponent<Tastes>(e))
                {
                    Tastes t = em.GetComponentData<Tastes>(e);
                    vd.hasTastes = true;
                    vd.lovesFood = (int)t.LovesFood; vd.lovesThing = (int)t.LovesThing; vd.dislikesFood = (int)t.DislikesFood; vd.knownTastes = t.Known;
                }
                if (em.HasComponent<MealBuff>(e))
                {
                    vd.buff = (int)em.GetComponentData<MealBuff>(e).Kind;
                    vd.buffUntil = em.GetComponentData<MealBuff>(e).Until;
                }
                foreach (Entity bed in All(em, typeof(BedOwner)))
                {
                    if (em.GetComponentData<BedOwner>(bed).OwnerId != v.Id || !em.HasComponent<MechanicalPart>(bed)) continue;
                    vd.hasOwnBed = true;
                    vd.ownBed = new V3(em.GetComponentData<MechanicalPart>(bed).Anchor);
                }
                if (em.HasBuffer<Thought>(e))
                    foreach (Thought t in em.GetBuffer<Thought>(e))
                        vd.thoughts.Add(new ThoughtDto { kind = (int)t.Kind, value = t.Value, until = double.IsPositiveInfinity(t.Until) ? -1 : t.Until });
                if (em.HasComponent<VillagerTask>(e) && em.GetComponentData<VillagerTask>(e).IsArrival &&
                    em.HasComponent<PathState>(e) && em.GetComponentData<PathState>(e).Active)
                {
                    var route = em.GetBuffer<PathStep>(e, true);
                    vd.arrival = new List<V3>();
                    for (int i = em.GetComponentData<PathState>(e).Next; i < route.Length; i++)
                        vd.arrival.Add(new V3(route[i].Cell));
                }
                if (em.HasComponent<Home>(e)) vd.home = math.max(0, settlementOrder.IndexOf(em.GetComponentData<Home>(e).Settlement));
                dto.villagers.Add(vd);
            }
            foreach (Entity e in All(em, typeof(ConstructionSite)))
            {
                ConstructionSite s = em.GetComponentData<ConstructionSite>(e);
                // A finished house stays an entity (its name, its beds, its window): kept without its work.
                if (s.Status == SiteStatus.Complete && !em.HasComponent<BuildingSpec>(e)) continue;
                var sd = new SiteDto { urgent = em.HasComponent<WorkFirst>(e), builders = s.Builders, seconds = s.SecondsPerVoxel, mining = s.Mining, total = s.Total, refund = s.Refund, draft = s.Draft, paused = s.Paused };
                if (em.HasBuffer<SiteOpening>(e))
                {
                    sd.openings = new List<OpeningDto>();
                    foreach (SiteOpening o in em.GetBuffer<SiteOpening>(e))
                        sd.openings.Add(new OpeningDto { cell = new V3(o.Cell), orientation = o.Orientation, style = o.Style, door = o.Door });
                }
                if (em.HasBuffer<ManualWall>(e))
                {
                    sd.manual = true;
                    sd.walls = new List<WallDto>();
                    foreach (ManualWall entry in em.GetBuffer<ManualWall>(e))
                    {
                        var w = entry.Segment;
                        sd.walls.Add(new WallDto { a = new V3(w.A), b = new V3(w.B), height = w.Height, block = w.Block });
                    }
                }
                if (em.HasComponent<WallSegment>(e))
                {
                    WallSegment w = em.GetComponentData<WallSegment>(e);
                    sd.hasWall = true; sd.wallA = new V3(w.A); sd.wallB = new V3(w.B); sd.wallHeight = w.Height; sd.wallBlock = w.Block;
                }
                if (em.HasComponent<BuildingSpec>(e))
                {
                    RoomSpec r = em.GetComponentData<BuildingSpec>(e).Room;
                    sd.hasRoom = true;
                    sd.room = Blueprints.FromRooms("", new[] { r }).rooms[0];
                    sd.room.dx = r.Corner.x; sd.room.dy = r.Corner.y; sd.room.dz = r.Corner.z;
                    sd.storeys = em.GetComponentData<BuildingSpec>(e).Storeys;
                    if (em.HasComponent<HouseName>(e)) sd.name = em.GetComponentData<HouseName>(e).Value.ToString();
                }
                if (s.Status == SiteStatus.Complete)
                {
                    sd.complete = true;
                    dto.sites.Add(sd);
                    continue;
                }
                if (em.HasBuffer<SiteFixture>(e))
                    foreach (SiteFixture f in em.GetBuffer<SiteFixture>(e))
                        sd.fixtures.Add(new PartDto { kind = (int)f.Kind, anchor = new V3(f.Anchor), orientation = f.Orientation, openingStyle = f.Style });
                foreach (BuildTask t in em.GetBuffer<BuildTask>(e))
                    sd.tasks.Add(new TaskDto { v = new V3(t.Voxel), block = t.Block, stage = (int)t.Stage, done = t.Done, resurface = t.Resurface });
                foreach (ScaffoldTower t in em.GetBuffer<ScaffoldTower>(e))
                    sd.towers.Add(new TowerDto { b = new V3(t.Base), h = t.Height });
                dto.sites.Add(sd);
            }
            foreach (Entity e in All(em, typeof(MechanicalPart)))
            {
                MechanicalPart part = em.GetComponentData<MechanicalPart>(e);
                var pd = new PartDto { openingStyle = part.OpeningStyle, ownerId = part.OwnerId, urgent = em.HasComponent<WorkFirst>(e), kind = (int)part.Kind, orientation = part.Orientation, anchor = new V3(part.Anchor), closed = part.Closed,
                    open = em.HasComponent<Hearth.Voxels.Mechanics.Hinged>(e) && em.GetComponentData<Hearth.Voxels.Mechanics.Hinged>(e).Open,
                    quality = em.HasComponent<PartQuality>(e) ? (int)em.GetComponentData<PartQuality>(e).Quality : 0,
                    hive = em.HasComponent<Hive>(e) ? em.GetComponentData<Hive>(e).Stored : 0f,
                    infirmary = Colds.IsInfirmary(em, e),
                    relic = em.HasComponent<RelicShown>(e) ? em.GetComponentData<RelicShown>(e).Look : -1 };
                if (em.HasComponent<EngineCrew>(e))
                {
                    EngineCrew crew = em.GetComponentData<EngineCrew>(e);
                    pd.shooter = crew.Shooter; pd.loader = crew.Loader; pd.aim = new V3(crew.Aim); pd.hasAim = crew.HasAim;
                }
                pd.broken = em.HasComponent<Broken>(e);
                if (em.HasComponent<ObjectBuild>(e))
                {
                    ObjectBuild ob = em.GetComponentData<ObjectBuild>(e);
                    pd.hasBuild = true;
                    pd.built = ob.Built;
                    pd.cost1 = (int)ob.Cost1; pd.cost2 = (int)ob.Cost2;
                    pd.need1 = ob.Need1; pd.need2 = ob.Need2;
                    pd.have1 = ob.Have1;
                    pd.have2 = ob.Have2;
                }
                if (em.HasComponent<Machine>(e)) pd.produced = em.GetComponentData<Machine>(e).Produced;
                dto.parts.Add(pd);
            }
            using (var cq = em.CreateEntityQuery(typeof(MechanicsState)))
                if (!cq.IsEmpty)
                    foreach (ChainLink l in Chains.Of(em))
                    {
                        dto.chainA.Add(new V3(l.A));
                        dto.chainB.Add(new V3(l.B));
                    }
            foreach (Entity e in All(em, typeof(ProductionOrder)))
            {
                ProductionOrder o = em.GetComponentData<ProductionOrder>(e);
                if (o.Finished && o.Automatic) continue;
                dto.orders.Add(new OrderDto { recipe = o.Recipe, mode = (int)o.Mode, amount = o.Amount, made = o.Made, automatic = o.Automatic, finished = o.Finished, paused = o.Paused, urgent = o.Urgent, sequence = o.Sequence,
                    settlement = o.Settlement == Entity.Null ? 0 : math.max(0, settlementOrder.IndexOf(o.Settlement)),
                    artisanId = o.ArtisanId, artisanName = o.ArtisanName.ToString(), artisanWarned = o.ArtisanWarned }); // Ofícios
            }
            foreach (Entity e in All(em, typeof(Town)))
            {
                Town t = em.GetComponentData<Town>(e);
                dto.towns.Add(new TownDto
                {
                    visitor = t.Visitor, progress = t.RoadProgress, ready = t.RouteReady,
                    name = t.Name.ToString(), description = t.Description.ToString(), lx = t.Location.x, lz = t.Location.y,
                    population = t.Population, relation = t.Relation, prosperity = t.Prosperity,
                    p1 = (int)t.Produces1, p2 = (int)t.Produces2, w1 = (int)t.Wants1, w2 = (int)t.Wants2,
                    requestItem = (int)t.RequestItem, requestCount = t.RequestCount, requestReward = t.RequestReward, deliveryAt = t.DeliveryAt, blockedSince = t.BlockedSince, onRoad = t.OnRoad, cart = new V3(t.CartCell),
                    nextTrader = t.NextTrader, requestUntil = t.RequestUntil, nextDay = t.NextDay,
                    treaty = t.Treaty, treatyDue = t.TreatyDue, known = t.Known, villageLots = t.VillageLots, far = t.Far,
                });
                if (em.HasBuffer<OutpostRoad>(e))
                    foreach (var step in em.GetBuffer<OutpostRoad>(e)) dto.towns[dto.towns.Count-1].road.Add(step);
                if (em.HasBuffer<TownResident>(e))
                    foreach (TownResident tr in em.GetBuffer<TownResident>(e))
                        dto.towns[dto.towns.Count - 1].traders.Add(new TraderDto
                        {
                            name = tr.Name.ToString(), look = tr.Look, trait = (int)tr.Trait, visits = tr.Visits, friendship = tr.Friendship, asked = tr.Asked,
                            role = (int)tr.Role, profession = (int)tr.Profession, makes = (int)tr.Makes, house = tr.House, level = tr.Level, levelAt = tr.LevelAt,
                            bought = tr.Bought, boughtVisit = tr.BoughtVisit, goneUntil = tr.GoneUntil,
                        });
            }
            MarketExchange.Ensure(em);
            Entity marketColony = Colony.Ensure(em);
            foreach (MarketQuote q in em.GetBuffer<MarketQuote>(marketColony))
                dto.market.Add(new MarketDto { kind = 0, item = (int)q.Item, day = q.Day, price = q.Price });
            foreach (MarketMargin m in em.GetBuffer<MarketMargin>(marketColony))
                dto.market.Add(new MarketDto { kind = 1, item = (int)m.Item, margin = m.Percent });
            foreach (MarketHistory h in em.GetBuffer<MarketHistory>(marketColony))
                dto.market.Add(new MarketDto { kind = 2, item = (int)h.Item, day = h.Day, price = h.Price });
            if (em.HasBuffer<PatrolPoint>(colony))
                foreach (var point in em.GetBuffer<PatrolPoint>(colony,true)) dto.patrols.Add(point);
            CaptureAssault(em, dto);
            dto.bannerState = Banners.Capture(em);
            return dto;
        }

        static List<Entity> All(EntityManager em, Type type)
        {
            using var query = em.CreateEntityQuery(type);
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            return new List<Entity>(entities.ToArray());
        }

        // ------------------------------------------------------------------ load

        /// <summary>First half of loading: create the world from the save (edits are queued).
        /// Load the area around the returned banner, let it stream in, then call RestoreColony.</summary>
        public static ColonyDto BeginLoad(EntityManager em, string folder = null)
        {
            folder ??= Folder;
            VoxelWorldSave.Restore(em, VoxelWorldSave.ReadFile(WorldFile(folder)));
            ColonyDto dto = JsonUtility.FromJson<ColonyDto>(File.ReadAllText(ColonyFile(folder)));
            if (dto == null || dto.version != Version)
                throw new InvalidDataException("Save from another version of the game.");
            return dto;
        }

        public static void RestoreColony(EntityManager em, ColonyDto dto)
        {
            Entity colony = Colony.Ensure(em);
            if (!em.HasComponent<ColonyRules>(colony)) em.AddComponent<ColonyRules>(colony);
            em.SetComponentData(colony, new ColonyRules { VillagersDoTheWork = true });
            if (!em.HasComponent<ColonyBanner>(colony)) em.AddComponent<ColonyBanner>(colony);
            em.SetComponentData(colony, new ColonyBanner { Cell = dto.banner.I });
            if (!string.IsNullOrEmpty(dto.villageName)) VillageName.Set(em, dto.villageName);
            if (dto.benchWorld && !em.HasComponent<BenchWorld>(colony)) em.AddComponent<BenchWorld>(colony);
            if (dto.hasHerbArea) em.AddComponentData(colony, new HerbArea { Min = dto.herbMin.I, Max = dto.herbMax.I });
            if (dto.hasCampfire) em.AddComponentData(colony, new ColonyCampfire { At = new float3(dto.fireX, dto.fireY, dto.fireZ) });
            if (dto.fireLevel > 0)
                VillageFires.Set(em, new VillageFire { Level = (byte)dto.fireLevel, Building = dto.fireBuilding, Done = dto.fireDone,
                    Have1 = dto.fireHave1, Have2 = dto.fireHave2, Have3 = dto.fireHave3 });
            em.SetComponentData(colony, new Treasury { Coins = dto.coins });
            if (dto.hasHuntingArea) em.AddComponentData(colony, new HuntingArea { Min = dto.huntMin.I, Max = dto.huntMax.I, SpareFemales = dto.huntSpare });
            if (dto.materialCredit != null) BuildCredit.Save(em, BuildCredit.Restore(dto.materialCredit));
            em.SetComponentData(colony, new WorldTime { Seconds = dto.time });
            MarketExchange.Ensure(em);
            if (dto.market != null && dto.market.Count > 0)
            {
                DynamicBuffer<MarketQuote> quotes = em.GetBuffer<MarketQuote>(colony); quotes.Clear();
                DynamicBuffer<MarketMargin> margins = em.GetBuffer<MarketMargin>(colony); margins.Clear();
                DynamicBuffer<MarketHistory> history = em.GetBuffer<MarketHistory>(colony); history.Clear();
                foreach (MarketDto m in dto.market)
                {
                    if (m.item < 0 || m.item >= ItemCatalog.Count) continue;
                    Item item = (Item)m.item;
                    if (m.kind == 0) quotes.Add(new MarketQuote { Item = item, Day = m.day, Price = m.price });
                    else if (m.kind == 1) margins.Add(new MarketMargin { Item = item, Percent = (short)math.clamp(m.margin, 0, 200) });
                    else if (m.kind == 2) history.Add(new MarketHistory { Item = item, Day = m.day, Price = m.price });
                }
            }
            if (dto.planted != null && dto.planted.Count > 0)
            {
                TerrainContext treeCtx = VoxelWorldBootstrap.TerrainContextOf(em);
                DynamicBuffer<PlantedTree> trees = em.HasBuffer<PlantedTree>(colony) ? em.GetBuffer<PlantedTree>(colony) : em.AddBuffer<PlantedTree>(colony);
                foreach (PlantedDto p in dto.planted)
                    trees.Add(new PlantedTree
                    {
                        Tree = p.stage >= 0 ? Saplings.TreeAt(p.at.I, treeCtx, (TreeSize)p.stage) : new TreeSite { Kind = TreeKind.Oak, Base = p.at.I },
                        Stage = p.stage,
                        Days = p.days,
                    });
            }
            if (dto.catchPolicy != 0) TrapperRules.Set(em, (CatchPolicy)dto.catchPolicy);
            Defense.SetRules(em, new DefenseRules { Difficulty = (Difficulty)dto.difficulty, Stance = (Stance)dto.stance, HasRally = dto.hasRally, Rally = dto.rally.I, Alert = dto.alert });
            if (dto.patrols != null)
            {
                var points = Patrols.Points(em);
                points.Clear();
                foreach (var point in dto.patrols) points.Add(point);
            }
            if (dto.lookouts != null)
                foreach (V3 post in dto.lookouts) Lookouts.Toggle(em, post.I, out _);
            if (dto.hasCamp)
            {
                em.AddComponentData(colony, new OrcCamp
                {
                    Location = new int2(dto.campX, dto.campZ), Raids = dto.raids, Built = dto.campBuilt, Cleared = dto.campCleared,
                    Center = dto.campCenter.I, Warriors = dto.warriors, Supply = dto.supply, Alert = dto.campAlert, Started = dto.started,
                    ChiefAlive = dto.chiefAlive, ChiefBackAt = dto.chiefBackAt, GrowAt = dto.growAt, Band = (BandPhase)dto.band,
                    DepartAt = dto.departAt, BandArrived = dto.bandArrived, RetryAt = dto.retryAt, SeenAt = dto.seenAt, SeenWarriors = dto.seenWarriors, SeenBy = dto.seenBy,
                    ReturnAt = dto.campReturnAt,
                });
                RestoreCamp(em, colony, dto);
            }
            if (dto.raidComing) em.AddComponentData(colony, new RaidWarning { ArriveAt = dto.raidAt, Strength = dto.raidStrength, Chief = dto.raidChief });
            if (dto.raidEdits != null && dto.raidEdits.Count > 0)
            {
                DynamicBuffer<RaidEdit> edits = em.AddBuffer<RaidEdit>(colony);
                foreach (V3 voxel in dto.raidEdits) edits.Add(new RaidEdit { Voxel = voxel.I });
            }
            if (dto.pens != null)
                foreach (PenDto pd in dto.pens)
                {
                    Entity pen = Pens.Create(em, pd.min.I, new int2(pd.sx, pd.sz), (AnimalKind)pd.kind);
                    Pen p = em.GetComponentData<Pen>(pen);
                    p.Feed = pd.feed;
                    p.Policy = (SurplusPolicy)pd.policy;
                    p.Sick = pd.sick; p.Cause = (byte)pd.cause; p.SickSince = pd.sickSince; p.TreatedDay = pd.treatedDay; p.WellMornings = (byte)pd.wellMornings;
                    p.Brood = pd.brood; p.KeepMales = (byte)pd.keepMales; p.Grass = (short)pd.grass; p.GrainNeed = (short)pd.grainNeed;
                    p.MoveOrder = pd.moveOrder; p.MoveBlocked = (byte)pd.moveBlocked;
                    em.SetComponentData(pen, p);
                    DynamicBuffer<ShornCell> shorn = em.GetBuffer<ShornCell>(pen);
                    if (pd.shorn != null) foreach (ShornDto c in pd.shorn) shorn.Add(new ShornCell { Cell = c.cell.I, Back = c.back, Was = (ushort)c.was });
                    if (pd.herd != null)
                        for (int i = 0; i < pd.herd.Count; i++)
                        {
                            AnimalDto d = pd.herd[i];
                            Entity a = Pens.Add(em, pen, p.Kind, (uint)(i * 31 + 7), d.female, (byte)d.grow, d.born);
                            Animal an = em.GetComponentData<Animal>(a);
                            an.Position = an.Target = new float3(d.x, d.y, d.z);
                            an.Wool = d.wool; an.Friendship = d.friendship; an.Health = d.health; an.KeeperId = d.keeper;
                            an.Use = (OxUse)d.use; an.Name = (byte)d.name; an.Breed = (byte)d.breed; an.Milk = d.milk; an.Fed = d.fed;
                            // An ox at the plough at saving: home with the plough beside it (Yoke is not kept).
                            an.Plough = d.plough;
                            em.SetComponentData(a, an);
                            if (d.plough) Ploughing.Release(em, a);
                        }
                }
            if (dto.knownRegions != null && dto.knownRegions.Count >= 2)
            {
                DynamicBuffer<KnownRegion> known = em.HasBuffer<KnownRegion>(colony) ? em.GetBuffer<KnownRegion>(colony) : em.AddBuffer<KnownRegion>(colony);
                for (int i = 0; i + 1 < dto.knownRegions.Count; i += 2) known.Add(new KnownRegion { Region = new int2(dto.knownRegions[i], dto.knownRegions[i + 1]) });
            }
            if (dto.wildlife != null)
                foreach (var a in dto.wildlife)
                {
                    Entity animal = em.CreateEntity(typeof(WildAnimal));
                    em.SetComponentData(animal, a);
                }
            DeepCaveSave.Restore(em, dto.deep);
            AlchemySave.Restore(em, dto.alchemy);
            ForestSave.Restore(em, dto.forest);
            if (dto.lairsPlaced)
            {
                DynamicBuffer<PredatorLair> dens = Lairs.Of(em, colony);
                foreach (LairDto l in dto.lairs)
                    dens.Add(new PredatorLair
                    {
                        Id = l.id, Kind = (WildAnimalKind)l.kind, At = l.at.I, Count = l.count, Hungry = l.hungry, DaysUnfed = l.daysUnfed,
                        NextGrowth = l.nextGrowth, ReturnAt = l.returnAt, Marked = l.marked, Found = l.found, HowlNight = l.howlNight,
                        IdleHungryDays = l.idleHungryDays, QuarrySeen = l.quarrySeen, AteStock = l.ateStock, Variant = (byte)l.variant,
                    });
            }
            if (dto.fauna != null && dto.fauna.Count >= 6)
            {
                DynamicBuffer<FaunaPopulation> wild = em.HasBuffer<FaunaPopulation>(colony) ? em.GetBuffer<FaunaPopulation>(colony) : em.AddBuffer<FaunaPopulation>(colony);
                for (int i = 0, r = 0; i + 5 < dto.fauna.Count; i += 6, r++)
                    wild.Add(new FaunaPopulation
                    {
                        Region = new int2(dto.fauna[i], dto.fauna[i + 1]), Rabbits = (byte)dto.fauna[i + 2], Deer = (byte)dto.fauna[i + 3],
                        RabbitFemales = (byte)dto.fauna[i + 4], DeerFemales = (byte)dto.fauna[i + 5],
                        RabbitBirths = dto.faunaBirths != null && 2 * r + 1 < dto.faunaBirths.Count ? dto.faunaBirths[2 * r] : 0f,
                        DeerBirths = dto.faunaBirths != null && 2 * r + 1 < dto.faunaBirths.Count ? dto.faunaBirths[2 * r + 1] : 0f,
                    });
            }
            if (dto.plantOrders != null && dto.plantOrders.Count > 0)
            {
                DynamicBuffer<TreePlantOrder> orders = em.HasBuffer<TreePlantOrder>(colony) ? em.GetBuffer<TreePlantOrder>(colony) : em.AddBuffer<TreePlantOrder>(colony);
                foreach (V3 o in dto.plantOrders) orders.Add(new TreePlantOrder { Spot = o.I });
            }
            if (dto.cavesFound != null && dto.cavesFound.Count > 1)
            {
                DynamicBuffer<CaveFound> caves = em.HasBuffer<CaveFound>(colony) ? em.GetBuffer<CaveFound>(colony) : em.AddBuffer<CaveFound>(colony);
                for (int i = 0; i + 1 < dto.cavesFound.Count; i += 2)
                    caves.Add(new CaveFound { Cell = new int2(dto.cavesFound[i], dto.cavesFound[i + 1]) });
            }
            if (dto.weatherUntil > 0 || dto.dryness > 0f || dto.drought)
            {
                em.AddComponentData(colony, new Weather
                {
                    Raining = dto.raining, Heavy = dto.stormy, LastRainEnd = dto.lastRainEnd, Until = dto.weatherUntil, Seed = dto.weatherSeed,
                    Kind = dto.weatherKind != 0 ? (WeatherKind)dto.weatherKind : dto.stormy ? WeatherKind.Storm : dto.raining ? WeatherKind.Rain : WeatherKind.Clear,
                    Dryness = dto.dryness, Drought = dto.drought, WetToday = (byte)dto.wetToday, DayCounted = dto.dayCounted,
                    BlizzardTold = dto.blizzardTold,
                });
                WeatherRules.ApplyToSprings(em, dto.dryness);
            }
            em.SetComponentData(colony, new ColonyClock
            {
                TimeScale = dto.timeScale,
                CalendarRate = dto.calendarRate > 0f ? dto.calendarRate : WorldTime.DefaultCalendarRate,
            });
            if (!em.HasComponent<ColonyMilestones>(colony)) em.AddComponent<ColonyMilestones>(colony);
            em.SetComponentData(colony, new ColonyMilestones { Reached = dto.milestones });
            if (dto.unlockFlags != 0 || dto.foraged != 0)
            {
                var unlocks = new ColonyUnlocks { Flags = dto.unlockFlags, Foraged = dto.foraged };
                if (em.HasComponent<ColonyUnlocks>(colony)) em.SetComponentData(colony, unlocks);
                else em.AddComponentData(colony, unlocks);
            }
            using (var stateQuery = em.CreateEntityQuery(typeof(VoxelWorldState)))
            {
                VoxelWorldState state = stateQuery.GetSingleton<VoxelWorldState>();
                if (state.Explored.IsCreated && dto.explored != null && dto.explored.Count > 0)
                {
                    foreach (V3 region in dto.explored) state.Explored.Add(region.I);
                    foreach (var pair in state.LoadedSubchunks)
                        SubchunkDirty.MarkMesh(em, pair.Value); // only data: no mesh to redo
                }
            }
            DynamicBuffer<HarvestOrder> harvest = em.GetBuffer<HarvestOrder>(colony);
            foreach (HarvestDto h in dto.harvest) harvest.Add(new HarvestOrder { Kind = (HarvestKind)h.kind, Voxel = h.voxel.I });
            if (dto.mayorId != 0) Mayors.Appoint(em, dto.mayorId);
            if (dto.festivalUntil > 0) em.AddComponentData(colony, new Festival { Until = dto.festivalUntil });
            Guides.Set(em, new GuideState { Shown = dto.guidesShown, StepsDone = dto.stepsDone, TutorialDismissed = dto.tutorialDismissed });
            if (dto.encountersSeen != 0) Encounters.Set(em, new EncounterState { Seen = dto.encountersSeen, Pending = dto.encounterPending });
            if (dto.pathsChosen != 0 || dto.pathsPending != 0 || dto.pathsStance != 0 || dto.government != 0)
                TownPaths.Set(em, new ColonyPaths { Chosen = dto.pathsChosen, Pending = dto.pathsPending, LastInterestDay = dto.interestDay, Stance = (TownStance)dto.pathsStance, Government = (TownGovernment)dto.government });
            if (dto.masterUntil > 0) em.AddComponentData(colony, new VisitingMaster { Trade = (Profession)dto.masterTrade, Until = dto.masterUntil });
            if (dto.rareOrders != null && dto.rareOrders.Count > 0)
            {
                DynamicBuffer<RareOrder> rare = em.AddBuffer<RareOrder>(colony);
                foreach (RareDto o in dto.rareOrders)
                {
                    var order = new RareOrder { Item = (Item)o.item, Arrives = o.arrives };
                    order.Town.CopyFromTruncated(o.town ?? "");
                    rare.Add(order);
                }
            }
            if (dto.fineGoods != null)
                foreach (V3 g in dto.fineGoods)
                    FineStock.Add(FineStock.Of(em), (Item)g.I.x, (Quality)g.I.y, g.I.z);
            if (dto.rank > 0)
            {
                if (em.HasComponent<ColonyRank>(colony)) em.SetComponentData(colony, new ColonyRank { Rank = dto.rank });
                else em.AddComponentData(colony, new ColonyRank { Rank = dto.rank });
            }
            for (int k = 0; k < WorkRules.Count; k++)
                if ((dto.suspended & (1 << k)) != 0) WorkRules.SetSuspended(em, (WorkKind)k, true);
            if (dto.eatBelow > 0f || dto.sleepBelow > 0f)
                NeedsPolicy.Set(em, new NeedsPolicy
                {
                    EatBelow = dto.eatBelow > 0f ? dto.eatBelow : VillagerRules.HungryBelow,
                    SleepBelow = dto.sleepBelow > 0f ? dto.sleepBelow : VillagerRules.TiredBelow,
                });
            if (dto.immigrant != null && dto.immigrant.active)
            {
                var p = new PendingImmigrant { Active = true, Until = dto.immigrant.until, Look = dto.immigrant.look, Trait = (Trait)dto.immigrant.trait, Person = dto.immigrant.person };
                p.FromTown.CopyFromTruncated(dto.immigrant.fromTown ?? "");
                p.Name.CopyFromTruncated(dto.immigrant.name ?? "");
                if (em.HasComponent<PendingImmigrant>(colony)) em.SetComponentData(colony, p);
                else em.AddComponentData(colony, p);
            }
            if (dto.messages != null && dto.messages.Count > 0)
            {
                foreach (LogDto m in dto.messages)
                {
                    var text = new FixedString512Bytes();
                    text.CopyFromTruncated(m.text ?? "");
                    em.GetBuffer<ColonyMessage>(colony).Add(new ColonyMessage
                    {
                        Text = text, Time = m.time, Kind = (MessageKind)m.kind, HasAt = m.hasAt, At = m.at.I, Who = m.who,
                    });
                }
            }
            else if (dto.log != null)
            {
                foreach (string line in dto.log) // an older save: plain lines
                {
                    var text = new FixedString512Bytes();
                    text.CopyFromTruncated(line);
                    em.GetBuffer<ColonyMessage>(colony).Add(new ColonyMessage { Text = text, Time = dto.time });
                }
            }

            List<Entity> settlements = Settlements.Restore(em, dto.settlements);
            var containers = new List<(Entity Pile, int3 Anchor)>();
            foreach (StockpileDto s in dto.stockpiles)
            {
                Entity pile = StockpileOps.Create(em, s.min.I, new int2(s.sx, s.sz));
                Stockpile settings = em.GetComponentData<Stockpile>(pile);
                settings.Allowed = (ulong)s.allowed;
                settings.Allowed2 = (ulong)s.allowed2;
                settings.Allowed3 = (ulong)s.allowed3;
                settings.Allowed4 = (ulong)s.allowed4; // H4-7
                settings.Priority = (byte)math.clamp(s.priority, 0, 5);
                settings.SlotLimit = s.perSlot;
                settings.Protected = s.protect;
                em.SetComponentData(pile, settings);
                if (s.container) containers.Add((pile, s.min.I));
                DynamicBuffer<StockpileSlot> slots = em.GetBuffer<StockpileSlot>(pile);
                for (int i = 0; i < slots.Length && i < s.slots.Count; i++)
                    slots[i] = new StockpileSlot { Item = (Item)s.slots[i].item, Count = s.slots[i].count, Spoil = s.slots[i].spoil, UnitCost = s.slots[i].unitCost > 0f ? s.slots[i].unitCost : ItemCatalog.Value((Item)s.slots[i].item) };
            }
            foreach (GroundDto g in dto.ground)
            {
                Entity e = em.CreateEntity(typeof(GroundItem));
                em.SetComponentData(e, new GroundItem { Item = (Item)g.item, Count = g.count, Cell = g.cell.I, Spoil = g.spoil });
                if (g.urgent) em.AddComponent<HaulFirst>(e);
            }
            foreach (FieldDto f in dto.fields)
            {
                Entity e = em.CreateEntity(typeof(Field), typeof(FieldCell));
                em.SetName(e, "Field");
                em.SetComponentData(e, new Field { Min = f.min.I, Size = new int2(f.sx, f.sz), Crop = (Crop)math.clamp(f.crop, 0, Crops.Count - 1), FertilizeMarked = f.fertilizeMarked });
                DynamicBuffer<FieldCell> cells = em.GetBuffer<FieldCell>(e);
                foreach (CellDto c in f.cells) cells.Add(new FieldCell { Stage = (CropStage)c.stage, Growth = c.growth, WaterDays = c.waterDays, Fertilized = c.fertilized, Ashen = c.ashen });
            }
            foreach (VillagerDto v in dto.villagers)
            {
                var feet = (int3)math.floor(new float3(v.x, v.y + 0.01f, v.z));
                Profession savedProfession = (Profession)v.profession;
                Entity e = ColonySetup.SpawnVillager(em, v.name, feet, savedProfession, v.look);
                if (v.arrival != null && v.arrival.Count > 0)
                    Trade.WalkIn(em, e, v.arrival.ConvertAll(step => step.I));
                Villager villager = em.GetComponentData<Villager>(e);
                villager.PatrolGroup = v.patrolGroup;
                villager.PatrolNext = v.patrolNext;
                villager.NightDuty = v.nightDuty;
                villager.AlwaysDuty = v.alwaysDuty;
                villager.Experience = v.experience;
                villager.Trait = (Trait)v.trait;
                villager.Lineage = (FamilyTrait)v.lineage;
                villager.Merit = (VillagerMerit)v.merit;
                villager.Face = v.face; // 0 in older saves: the looks derived as before
                villager.CanHaul = v.haul;
                villager.CanBuild = v.build;
                villager.WorkOff = (byte)v.workOff;
                villager.Retired = v.retired;
                villager.Lantern = v.lantern;
                if (v.candle > 0f) em.AddComponentData(e, new Candle { Left = v.candle, Lit = v.candleLit });
                if (v.candleWanted > 0) em.AddComponentData(e, new CandleWanted { Out = v.candleWanted == 2 });
                if (v.potion >= 0) em.AddComponentData(e, new PotionEffect { Kind = (Potion)v.potion, Until = v.potionUntil });
                if (v.hangoverUntil > 0) em.AddComponentData(e, new Hangover { From = v.hangoverFrom, Until = v.hangoverUntil });
                if (v.carriedPotion >= 0 && v.carriedPotionCount > 0) em.AddComponentData(e, new CarriedPotion { Kind = (Potion)v.carriedPotion, Count = v.carriedPotionCount });
                if (v.potionOrder >= 0) em.AddComponentData(e, new PotionOrder { Kind = (Potion)v.potionOrder });
                if (v.druidVigor >= 0f)
                    em.AddComponentData(e, new Druid
                    {
                        Vigor = v.druidVigor, Form = (DruidForm)v.druidForm, Silenced = v.druidSilenced, AutoForm = v.druidAutoForm,
                        OwlGoing = v.druidOwlGoing, OwlGoal = new float3(v.owlX, v.owlY, v.owlZ), GroveLost = v.druidGroveLost,
                    });
                if (v.spellModes != null && v.spellModes.Count > 0)
                {
                    var book = new Spellbook { Reserve = v.spellReserve, Practice = v.spellPractice, SawNest = v.spellSawNest };
                    for (int s = 0; s < v.spellModes.Count; s++) book.Set((Spell)s, (SpellMode)v.spellModes[s]);
                    em.AddComponentData(e, book);
                    for (int s = 0; s < v.spellWaits.Count && s < v.spellReady.Count; s++) Spells.SetRecharge(em, e, (Spell)v.spellWaits[s], v.spellReady[s]);
                }
                if (v.riteStart >= 0) em.AddComponentData(e, new InRite { Start = v.riteStart, HealthAtStart = v.riteHealth });
                if (v.lost) em.AddComponentData(e, new LostInForest { Exit = new float3(v.lostX, v.lostY, v.lostZ), Escorted = v.lostEscorted });
                if (v.disarmedUntil > 0) em.AddComponentData(e, new Disarmed { Until = v.disarmedUntil });
                if (v.sawWhiteDeer > double.MinValue) em.AddComponentData(e, new SawWhiteDeer { Last = v.sawWhiteDeer });
                villager.IronSword = v.ironSword && Professions.BetterWeapon(savedProfession, v.experience, out _);
                villager.Titles = (ushort)v.titles;
                villager.Marks = (VillagerMark)v.marks;
                villager.StrongLineage = v.strongLineage;
                if (v.mind > 0) { villager.Stats.SetMain(0, v.mind); villager.Stats.SetMain(1, v.body); villager.Stats.SetMain(2, v.spirit); }
                em.SetComponentData(e, villager);
                if (v.illness > 0f)
                    em.AddComponentData(e, new Illness
                    {
                        Severity = v.illness, Until = v.illUntil, Kind = (IllnessKind)v.illKind, HalfTreatments = (byte)v.illHalfTreatments,
                        TreatedDay = v.illTreatedDay, CountedDay = v.illCountedDay, StartedDay = v.illStartedDay, SleptInBed = v.illSleptInBed, HadTea = v.illHadTea,
                    });
                if (v.immuneUntil > 0) em.AddComponentData(e, new Immunity { Until = v.immuneUntil });
                if (v.partner != 0) em.AddComponentData(e, new Family { PartnerId = v.partner, HappyDays = v.happyDays, Children = v.children });
                Rings.Set(em, e, new FamilyRings { Wedding = (byte)v.ringWedding, Kept = (byte)v.ringsKept });
                if (v.childAge >= 0f) em.AddComponentData(e, new Child { AgeDays = v.childAge });
                if (v.helmet || v.vest || v.coat || v.suit || v.scales || v.longbow || v.mask || v.scaleVest || v.starBlade || v.blackSword || v.obsidianArrow)
                    em.AddComponentData(e, new Equipment { Helmet = v.helmet, Vest = v.vest, Coat = v.coat, Suit = v.suit, Scales = v.scales, Longbow = v.longbow, Mask = v.mask, MaskLeft = v.maskLeft, ScaleVest = v.scaleVest, StarBlade = v.starBlade, BlackSword = v.blackSword, ObsidianArrow = v.obsidianArrow });
                if (v.miasma >= 0f) em.AddComponentData(e, new Miasma { Value = v.miasma, Since = v.miasmaSince, Inside = v.miasmaInside });
                if (v.poisonUntil > 0) em.AddComponentData(e, new SpiderPoison { Until = v.poisonUntil });
                if (v.tonguedUntil > 0) em.AddComponentData(e, new Tongued { Until = v.tonguedUntil });
                if (v.witchService >= 0) em.AddComponentData(e, new WitchOrder { Service = (WitchService)v.witchService, Pay = (WitchPay)v.witchPay, Arg = v.witchArg });
                if (v.warmth >= 0f)
                    em.AddComponentData(e, new Warmth { Value = v.warmth, Since = v.warmthSince, Felt = (sbyte)v.warmthFelt, Level = (sbyte)v.warmthLevel,
                        ColdGround = v.warmthColdGround, NearFire = v.warmthNearFire });
                if (v.knockedUntil > 0)
                    em.AddComponentData(e, new KnockedOut { DiesAt = v.knockedUntil, Finishing = v.knockedFinishing });
                if (v.urgent && v.knockedUntil > 0) em.AddComponent<WorkFirst>(e);
                if (v.awayUntil > 0) em.AddComponentData(e, new Away { ReturnAt = v.awayUntil, Region = new int2(v.awayX, v.awayZ), Gate = v.awayGate.I, Toward = new int2(v.towardX, v.towardZ) });
                if (v.captiveInTransit || v.captiveKillAt > 0)
                    em.AddComponentData(e, new Captive { AtCamp = !v.captiveInTransit, KillAt = v.captiveKillAt, Warned = v.captiveWarned });
                if (v.assaulting) em.AddComponentData(e, new Assaulting { Freed = v.assaultFreed, LastHealth = v.assaultHealth });
                if (v.deeds != null && v.deeds.Count >= 2)
                {
                    DynamicBuffer<VillagerDeed> deeds = em.HasBuffer<VillagerDeed>(e) ? em.GetBuffer<VillagerDeed>(e) : em.AddBuffer<VillagerDeed>(e);
                    deeds.Clear();
                    for (int i = 0; i + 1 < v.deeds.Count; i += 2) deeds.Add(new VillagerDeed { Kind = (DeedKind)v.deeds[i], Count = v.deeds[i + 1] });
                }
                if (v.titlesTold != 0)
                {
                    if (em.HasComponent<VillagerTitles>(e)) em.SetComponentData(e, new VillagerTitles { Announced = v.titlesTold });
                    else em.AddComponentData(e, new VillagerTitles { Announced = v.titlesTold });
                }
                if (v.id > 0)
                {
                    villager.Id = v.id; // messages and later records point at villagers by id
                    ColonySetup.KeepId(v.id);
                    em.SetComponentData(e, villager);
                }
                Deeds.RestoreMerits(em, e);
                Lives.SetLife(em, e, new VillagerLife
                {
                    Surname = (ushort)v.surname, ParentA = v.parentA, ParentB = v.parentB,
                    RaidsWon = (byte)v.raidsWon, Expeditions = (byte)v.expeditions, EnvoyTrips = (byte)v.envoyTrips, ChildrenRaised = (byte)v.childrenRaised,
                    Flags = (LifeFlags)v.lifeFlags, Offered = (VillagerMark)v.marksOffered, NoPairUntilDay = v.noPairUntil, GuardianId = v.guardian,
                    LeftPost = v.leftPost > 0 && v.leftPost - 1 < settlements.Count ? settlements[v.leftPost - 1] : Entity.Null,
                });
                if (v.bondIds != null)
                {
                    DynamicBuffer<Bond> bonds = em.HasBuffer<Bond>(e) ? em.GetBuffer<Bond>(e) : em.AddBuffer<Bond>(e);
                    bonds.Clear();
                    for (int i = 0; i < v.bondIds.Count; i++)
                        bonds.Add(new Bond
                        {
                            Id = v.bondIds[i], Value = (byte)(i < v.bondValues.Count ? v.bondValues[i] : 0),
                            Fed = (byte)(i < v.bondFed.Count ? v.bondFed[i] : 0), Since = i < v.bondSince.Count ? v.bondSince[i] : 0.0,
                        });
                }
                if (v.home > 0 && v.home < settlements.Count && settlements[v.home] != Entity.Null) Settlements.SetHome(em, e, settlements[v.home]);
                em.SetComponentData(e, new VillagerNeeds { Food = v.food, Energy = v.energy, Mood = v.mood,
                    Health = v.health > 0f ? v.health : 1f /* saves from before health */ });
                DynamicBuffer<Thought> thoughts = em.GetBuffer<Thought>(e);
                if (v.thoughts != null && v.thoughts.Count > 0)
                {
                    foreach (ThoughtDto t in v.thoughts)
                        thoughts.Add(new Thought { Kind = (ThoughtKind)t.kind, Value = (sbyte)t.value, Until = t.until < 0 ? double.PositiveInfinity : t.until });
                }
                else
                {
                    // A save from before thoughts: its comforts become the memories they were.
                    if (v.bed > 0f) thoughts.Add(new Thought { Kind = ThoughtKind.SleptInBed, Value = Thoughts.Value(ThoughtKind.SleptInBed), Until = dto.time + v.bed * WorldTime.DayLength });
                    if (v.table > 0f) thoughts.Add(new Thought { Kind = ThoughtKind.AteAtTable, Value = Thoughts.Value(ThoughtKind.AteAtTable), Until = dto.time + v.table * WorldTime.DayLength });
                }
                em.SetComponentData(e, new VillagerBody { Position = new float3(v.x, v.y, v.z), Heading = v.heading });
                em.SetComponentData(e, new Carrying { Item = (Item)v.carryItem, Count = v.carryCount, UnitCost = v.carryUnitCost > 0f ? v.carryUnitCost : ItemCatalog.Value((Item)v.carryItem) });
                em.SetComponentData(e, new HaulGear { Cart = v.cart });
                em.SetComponentData(e, new VillagerPolicy { EatBelow = v.eatBelow, SleepBelow = v.sleepBelow });
                em.SetComponentData(e, new Lunch { Food = (Item)v.lunchItem, Count = (byte)v.lunchCount });
                if (v.meals != null)
                    foreach (int m in v.meals) em.GetBuffer<MealMemory>(e).Add(new MealMemory { Food = (Item)m });
                em.SetComponentData(e, new MealBuff { Kind = (BuffKind)v.buff, Until = v.buffUntil });
                var tools = new ToolGrade { IronPickaxe = v.ironPickaxe, IronAxe = v.ironAxe, BlackPickaxe = v.blackPickaxe, BlackAxe = v.blackAxe, Pickaxe = v.pickaxe, Axe = v.axe };
                em.SetComponentData(e, tools);
                if (v.lentUntil > 0) em.AddComponentData(e, new Lent { Until = v.lentUntil });
                if (v.comradeGear != null && v.comradeGear.Count > 0)
                {
                    DynamicBuffer<ComradeGear> load = em.AddBuffer<ComradeGear>(e);
                    foreach (PiecesSave.LoadDto g in v.comradeGear) load.Add(g.Gear());
                }
                if (v.xpBy != null && v.xpBy.Count > 0)
                {
                    var kept = new TradeExperience();
                    for (int p = 0; p < v.xpBy.Count; p++) kept.Set((Profession)p, v.xpBy[p]);
                    em.SetComponentData(e, kept);
                }
                if (v.moodSampledAt > 0.0)
                    em.SetComponentData(e, new MoodHistory { HourAgo = v.moodHourAgo, LastSample = v.moodLastSample, SampledAt = v.moodSampledAt });
                if (v.hasTastes)
                    em.SetComponentData(e, new Tastes { LovesFood = (Item)v.lovesFood, LovesThing = (PartKind)v.lovesThing, DislikesFood = (Item)v.dislikesFood, Known = (byte)v.knownTastes });
            }
            List<Entity> raiders = RestoreRaiders(em, dto.raiders);
            foreach (SiteDto s in dto.sites)
            {
                Entity site = em.CreateEntity(typeof(ConstructionSite), typeof(BuildTask), typeof(ScaffoldTower));
                if (s.urgent) em.AddComponent<WorkFirst>(site);
                em.SetName(site, s.mining ? "DigSite" : "ConstructionSite");
                int remaining = 0;
                DynamicBuffer<BuildTask> tasks = em.GetBuffer<BuildTask>(site);
                foreach (TaskDto t in s.tasks)
                {
                    tasks.Add(new BuildTask { Voxel = t.v.I, Block = (ushort)t.block, Stage = (BuildStage)t.stage, Done = t.done, Resurface = t.resurface });
                    if (!t.done) remaining++;
                }
                DynamicBuffer<ScaffoldTower> towers = em.GetBuffer<ScaffoldTower>(site);
                foreach (TowerDto t in s.towers) towers.Add(new ScaffoldTower { Base = t.b.I, Height = t.h });
                em.SetComponentData(site, new ConstructionSite
                {
                    Builders = 0, SecondsPerVoxel = s.seconds, Mining = s.mining, Refund = s.refund, Draft = s.draft, Paused = s.paused,
                    Total = s.total, Remaining = remaining, Version = 1,
                    Status = s.complete ? SiteStatus.Complete : default,
                });
                if (s.fixtures != null && s.fixtures.Count > 0)
                {
                    DynamicBuffer<SiteFixture> fixtures = em.AddBuffer<SiteFixture>(site);
                    foreach (PartDto f in s.fixtures) fixtures.Add(new SiteFixture { Kind = (PartKind)f.kind, Anchor = f.anchor.I, Orientation = (byte)f.orientation, Style = f.openingStyle });
                }
                if (s.openings != null && s.openings.Count > 0)
                {
                    var openings = em.AddBuffer<SiteOpening>(site);
                    foreach (var o in s.openings)
                        openings.Add(new SiteOpening { Cell = o.cell.I, Orientation = o.orientation, Style = o.style, Door = o.door });
                }
                if (s.manual)
                {
                    var segments = em.AddBuffer<ManualWall>(site);
                    if (s.walls != null)
                        foreach (WallDto w in s.walls)
                            segments.Add(new ManualWall { Segment = new WallSegment { A = w.a.I, B = w.b.I, Height = w.height, Block = (ushort)w.block } });
                }
                if (s.hasWall) em.AddComponentData(site, new WallSegment { A = s.wallA.I, B = s.wallB.I, Height = s.wallHeight, Block = (ushort)s.wallBlock });
                if (s.hasRoom && s.room != null)
                {
                    var bp = new Blueprint();
                    bp.rooms.Add(s.room);
                    em.AddComponentData(site, new BuildingSpec { Room = Blueprints.Place(bp, int3.zero, 0)[0], Storeys = s.storeys });
                    if (!string.IsNullOrEmpty(s.name))
                    {
                        var name = new Unity.Collections.FixedString64Bytes();
                        name.CopyFromTruncated(s.name);
                        em.AddComponentData(site, new HouseName { Value = name });
                    }
                }
            }
            foreach (PartDto p in dto.parts)
            {
                if (MechanicsApi.TryPlace(em, (PartKind)p.kind, p.anchor.I, (byte)p.orientation, out Entity part, built: !p.hasBuild, check: false, style: p.openingStyle) != PlaceError.None)
                    continue;
                if (p.urgent && !p.built) em.AddComponent<WorkFirst>(part);
                if (p.hasBuild)
                {
                    ObjectBuild ob = em.GetComponentData<ObjectBuild>(part);
                    ob.Built = p.built;
                    // Preserve the bill of an installation that already received materials.
                    if (p.need1 > 0)
                    {
                        ob.Cost1 = (Item)p.cost1; ob.Cost2 = (Item)p.cost2;
                        ob.Need1 = p.need1; ob.Need2 = p.need2;
                    }
                    else if (p.have1 > 0 || p.have2 > 0 || p.built)
                    {
                        if (ob.Cost1 == Item.Workbench) ob.Cost1 = Item.Log;
                        else if (ob.Cost1 is >= Item.Strongbox and <= Item.Smelter)
                        {
                            var legacy = Recipes.All[Recipes.Making(ob.Cost1)];
                            ob.Cost1 = legacy.In1; ob.Cost2 = legacy.In2;
                            ob.Need1 = legacy.N1; ob.Need2 = legacy.N2;
                        }
                    }
                    ob.Have1 = p.have1;
                    ob.Have2 = p.have2;
                    em.SetComponentData(part, ob);
                }
                if (p.closed != 0) MechanicsApi.SetClosed(em, part, (ushort)p.closed);
                if (p.shooter != 0 || p.loader != 0 || p.hasAim)
                    SiegeEngines.SetCrew(em, part, new EngineCrew { Shooter = p.shooter, Loader = p.loader, Aim = p.aim.I, HasAim = p.hasAim });
                if (p.broken) em.AddComponent<Broken>(part);
                if (p.open && em.HasComponent<Hinged>(part)) em.SetComponentData(part, new Hinged { Open = true });
                if (p.ownerId > 0 || p.openingStyle != 0)
                {
                    var assigned = em.GetComponentData<MechanicalPart>(part);
                    assigned.OwnerId = p.ownerId;
                    assigned.OpeningStyle = p.openingStyle;
                    em.SetComponentData(part, assigned);
                }
                if (p.quality > 0) em.AddComponentData(part, new PartQuality { Quality = (Quality)p.quality });
                if (p.hive > 0f) em.AddComponentData(part, new Hive { Stored = p.hive });
                if (p.infirmary) Colds.SetInfirmary(em, part, true);
                if (p.relic >= 0) em.AddComponentData(part, new RelicShown { Look = (byte)p.relic });
                if (em.HasComponent<Machine>(part))
                {
                    Machine m = em.GetComponentData<Machine>(part);
                    m.Produced = p.produced;
                    em.SetComponentData(part, m);
                }
            }
            // The chains go back round their sprockets (laid again, not taken from the stock).
            if (dto.chainA != null && dto.chainB != null)
            {
                NativeHashMap<int3, Entity> occupied = MechanicsApi.State(em).Occupancy;
                for (int i = 0; i < math.min(dto.chainA.Count, dto.chainB.Count); i++)
                    if (occupied.TryGetValue(dto.chainA[i].I, out Entity a) && occupied.TryGetValue(dto.chainB[i].I, out Entity b))
                        Chains.Link(em, a, b, takeChain: false);
            }
            FrostSave.Restore(em, dto.frost); // H4-3: o fogo das tendas (as peças já voltaram)
            ColdStoreSave.Restore(em, dto.coldStore); // H4-3: o gelo das caixas
            MassifSave.Restore(em, dto.massif); // H4-3: o maciço e as criaturas
            SpellFieldSave.Restore(em, dto.spells); // EXTRA-13: os Espinheiros de pé e a Pele de carvalho
            VolcanoSave.Restore(em, dto.volcano); // H4-6: a lava, o que arde, o dragão, o Mago
            Hearth.Fighting.CombatSave.Restore(em, dto.combat); // BASE-5: depois dos aldeões, pelo id deles
            SwampSave.Restore(em, dto.swamp); // H4-4: depois das peças (os marcos e o incenso pela posição)
            // Beds go back to their owners.
            // Beds set aside for travellers (the parts are back by now).
            if (em.HasComponent<ColonyOrigin>(colony)) em.SetComponentData(colony, new ColonyOrigin { Origin = (ColonySetup.Origin)dto.origin });
            else em.AddComponentData(colony, new ColonyOrigin { Origin = (ColonySetup.Origin)dto.origin });
            if (dto.travellerBeds != null && dto.travellerBeds.Count > 0)
                foreach (Entity e in All(em, typeof(MechanicalPart)))
                {
                    MechanicalPart part = em.GetComponentData<MechanicalPart>(e);
                    if (part.Kind != PartKind.Bed) continue;
                    foreach (V3 at in dto.travellerBeds)
                        if (part.Anchor.Equals(at.I))
                        {
                            if (em.HasComponent<BedOwner>(e)) em.SetComponentData(e, new BedOwner { OwnerId = Travellers.BedForTravellers });
                            else em.AddComponentData(e, new BedOwner { OwnerId = Travellers.BedForTravellers });
                        }
                }
            foreach (VillagerDto v in dto.villagers)
            {
                if (!v.hasOwnBed || v.id <= 0) continue;
                foreach (Entity e in All(em, typeof(MechanicalPart)))
                {
                    MechanicalPart part = em.GetComponentData<MechanicalPart>(e);
                    if (part.Kind != PartKind.Bed || !part.Anchor.Equals(v.ownBed.I)) continue;
                    if (em.HasComponent<BedOwner>(e)) em.SetComponentData(e, new BedOwner { OwnerId = v.id });
                    else em.AddComponentData(e, new BedOwner { OwnerId = v.id });
                }
            }
            // Chests and crates get their storage back, contents and all.
            foreach ((Entity pile, int3 anchor) in containers)
            {
                Entity found = Entity.Null;
                foreach (Entity e in All(em, typeof(MechanicalPart)))
                    if (em.GetComponentData<MechanicalPart>(e).Anchor.Equals(anchor) && StockSystem.IsContainer(em.GetComponentData<MechanicalPart>(e).Kind)) { found = e; break; }
                Stockpile sp = em.GetComponentData<Stockpile>(pile);
                if (found != Entity.Null)
                {
                    sp.Container = found;
                    em.SetComponentData(pile, sp);
                    continue;
                }
                foreach (StockpileSlot slot in em.GetBuffer<StockpileSlot>(pile)) // its chest is gone
                    if (slot.Count > 0) StockpileOps.Drop(em, slot.Item, slot.Count, sp.Min);
                em.DestroyEntity(pile);
            }
            foreach (OrderDto o in dto.orders)
            {
                Entity e = ProductionApi.AddOrder(em, o.recipe, (OrderMode)o.mode, o.amount, o.automatic);
                ProductionOrder order = em.GetComponentData<ProductionOrder>(e);
                order.Made = o.made;
                order.Finished = o.finished;
                order.Paused = o.paused;
                order.Urgent = o.urgent;
                if (o.sequence != 0) order.Sequence = o.sequence;
                if (o.settlement > 0 && o.settlement < settlements.Count) order.Settlement = settlements[o.settlement];
                order.ArtisanId = o.artisanId; // Ofícios: o pedido reservado continua reservado
                order.ArtisanName.CopyFromTruncated(o.artisanName ?? "");
                order.ArtisanWarned = o.artisanWarned;
                em.SetComponentData(e, order);
            }
            foreach (TownDto t in dto.towns)
            {
                Entity e = em.CreateEntity(typeof(Town), typeof(Piece));
                em.SetName(e, t.name);
                var town = new Town
                {
                    Location = new int2(t.lx, t.lz), Population = t.population, Relation = t.relation, Prosperity = t.prosperity,
                    Produces1 = (Item)t.p1, Produces2 = (Item)t.p2, Wants1 = (Item)t.w1, Wants2 = (Item)t.w2,
                    RequestItem = (Item)t.requestItem, RequestCount = t.requestCount, RequestReward = t.requestReward, DeliveryAt = t.deliveryAt, BlockedSince = t.blockedSince, OnRoad = t.onRoad, CartCell = t.cart.I,
                    NextTrader = t.nextTrader, RequestUntil = t.requestUntil, NextDay = t.nextDay,
                    Treaty = t.treaty, TreatyDue = t.treatyDue, Known = t.known, VillageLots = t.villageLots, Far = t.far,
                };
                town.Name.CopyFromTruncated(t.name);
                town.Description.CopyFromTruncated(t.description);
                em.SetComponentData(e, town);
                var road = em.AddBuffer<OutpostRoad>(e);
                if (t.road != null) foreach (var step in t.road) road.Add(step);
                // H2-3: a caravana vizinha na estrada volta com o save dela (Ambushes.Restore).
                town.Visitor = t.visitor;
                town.RouteReady = t.ready && road.Length > 0;
                town.LastTravel = dto.time;
                town.RoadProgress = math.clamp(t.progress,0,math.max(0,road.Length-1));
                em.SetComponentData(e,town);
                DynamicBuffer<TownResident> traders = em.AddBuffer<TownResident>(e);
                if (t.traders != null)
                    foreach (TraderDto tr in t.traders)
                    {
                        var person = new TownResident { Look = tr.look, Trait = (Trait)tr.trait, Visits = tr.visits, Friendship = tr.friendship, Asked = tr.asked,
                            Role = (ResidentRole)tr.role, Profession = (Profession)tr.profession, Makes = (Item)tr.makes, House = tr.house, Level = tr.level, LevelAt = tr.levelAt,
                            Bought = tr.bought, BoughtVisit = tr.boughtVisit, GoneUntil = tr.goneUntil };
                        person.Name.CopyFromTruncated(tr.name ?? "");
                        traders.Add(person);
                    }
                TownResident.Ensure(em, e);
            }
            Carts.Restore(em, dto.carts);
            RoadWorks.Restore(em, dto.roadWorks);
            em.World.GetExistingSystemManaged<TrailSystem>()?.Restore(dto.trails);
            Outposts.Restore(em, dto.outposts, settlements);
            Cities.Restore(em, dto.cities); // H3-1: depois dos postos e das obras
            RegionalDiscovery.Restore(em, colony, dto.regionalSites);
            Travel.Restore(em, dto.travel, raiders);
            Routes.Restore(em, dto.routes); // EXTRA-2: depois das vilas, dos postos e dos moradores
            em.World.GetExistingSystemManaged<MapPaintSystem>()?.Restore(dto.mapPaint); // EXTRA-4
            MapSeen.Restore(em, colony, dto.looseSeen);
            Ambushes.Restore(em, dto.ambush, raiders);
            VillageRecord.Restore(em, dto.record);
            OrcPatrols.Restore(em, dto.orcPatrol);
            RestoreAssault(em, colony, dto);
            Banners.Restore(em, dto.bannerState);
            PostRaids.Restore(em, dto.postRaids, raiders);
            H26Save.Restore(em, dto.h26); // H2-6: depois dos moradores, das peças e dos grupos de viagem
            DiplomacySave.Restore(em, dto.diplomacy, raiders); // H3-2: depois das vilas, dos moradores e dos grupos
            GovernmentSave.Restore(em, dto.government3); // H3-3: depois das vilas e dos moradores
            PiecesSave.Restore(em, dto.pieces); // Ofícios: depois dos assentamentos, carroças, postos, moradores e pedidos
            WorldEventSave.Restore(em, dto.worldEvents, raiders); // H4-7: depois dos grupos em viagem (o clã) e das vilas
        }
        static List<RaiderDto> RaidersOf(EntityManager em)
        {
            var raiders = new List<RaiderDto>();
            foreach (Entity e in All(em, typeof(Raider)))
            {
                Raider raider = em.GetComponentData<Raider>(e);
                bool isPatrol = em.HasComponent<OrcPatrol>(e);
                OrcPatrol patrol = isPatrol ? em.GetComponentData<OrcPatrol>(e) : default;
                bool isScout = em.HasComponent<OrcScout>(e);
                OrcScout scout = isScout ? em.GetComponentData<OrcScout>(e) : default;
                raiders.Add(new RaiderDto
                {
                    kind = (int)raider.Kind, state = (int)raider.State, position = raider.Position,
                    home = new V3(raider.Home), heading = raider.Heading, health = raider.Health, maxHealth = raider.MaxHealth,
                    loot = (int)raider.Loot, lootCount = raider.LootCount, captureSeconds = raider.CaptureSeconds,
                    stunnedUntil = raider.StunnedUntil, strikeUntil = raider.StrikeUntil, preyRetryAt = raider.PreyRetryAt,
                    workTimer = raider.WorkTimer, stride = raider.Stride, moving = raider.Moving,
                    carryingId = VillagerId(em, raider.Carrying), preyId = VillagerId(em, raider.Prey),
                    struckById = VillagerId(em, raider.StruckBy),
                    patrol = isPatrol, patrolX = patrol.Home.x, patrolZ = patrol.Home.y, patrolDuty = (int)patrol.Duty,
                    patrolPile = new V3(patrol.Pile), patrolCatch = patrol.Catch, patrolSince = patrol.Since,
                    scout = isScout, scoutSpot = new V3(scout.Spot), scoutLookUntil = scout.LookUntil, scoutSince = scout.Since,
                    scoutLooked = scout.Looked, scoutHomeward = scout.Homeward,
                    atCamp = em.HasComponent<AtCamp>(e), warband = em.HasComponent<Warband>(e),
                    campSpot = em.HasComponent<AtCamp>(e) ? new V3(em.GetComponentData<AtCamp>(e).Spot) : default,
                    campNextAt = em.HasComponent<AtCamp>(e) ? em.GetComponentData<AtCamp>(e).NextAt : 0,
                });
            }
            return raiders;
        }

        static int VillagerId(EntityManager em, Entity entity) =>
            entity != Entity.Null && em.Exists(entity) && em.HasComponent<Villager>(entity) ? em.GetComponentData<Villager>(entity).Id : 0;

        /// <summary>The orcs back, in the saved order (travelling groups refer to them by it).</summary>
        static List<Entity> RestoreRaiders(EntityManager em, List<RaiderDto> raiders)
        {
            var restored = new List<Entity>();
            if (raiders == null) return restored;
            foreach (RaiderDto saved in raiders)
            {
                Entity orc = em.CreateEntity(typeof(Raider), typeof(RaiderStep));
                em.SetName(orc, "Raider");
                restored.Add(orc);
                Entity carrying = ColonyLog.Find(em, saved.carryingId);
                // Both components refer to their new entities. A listed villager can have only one carrier.
                if (carrying != Entity.Null && em.HasComponent<Captive>(carrying))
                {
                    Captive held = em.GetComponentData<Captive>(carrying);
                    if (!held.AtCamp && held.Carrier == Entity.Null)
                    {
                        held.Carrier = orc;
                        em.SetComponentData(carrying, held);
                    }
                    else carrying = Entity.Null;
                }
                else carrying = Entity.Null;

                em.SetComponentData(orc, new Raider
                {
                    Kind = (RaiderKind)saved.kind, State = (RaiderState)saved.state, Position = saved.position,
                    Home = saved.home.I, Heading = saved.heading, Health = saved.health, MaxHealth = saved.maxHealth,
                    Loot = (Item)saved.loot, LootCount = saved.lootCount, CaptureSeconds = saved.captureSeconds,
                    StunnedUntil = saved.stunnedUntil, StrikeUntil = saved.strikeUntil, PreyRetryAt = saved.preyRetryAt,
                    WorkTimer = saved.workTimer, Stride = saved.stride, Moving = saved.moving,
                    Carrying = carrying, Prey = ColonyLog.Find(em, saved.preyId), StruckBy = ColonyLog.Find(em, saved.struckById),
                });
                if (saved.patrol)
                {
                    var duty = (PatrolDuty)saved.patrolDuty;
                    em.AddComponentData(orc, new OrcPatrol
                    {
                        Home = new int2(saved.patrolX, saved.patrolZ), Duty = duty == PatrolDuty.Hunting ? PatrolDuty.With : duty,
                        Pile = saved.patrolPile.I, Catch = saved.patrolCatch, Since = saved.patrolSince,
                    });
                }
                if (saved.scout)
                    em.AddComponentData(orc, new OrcScout
                    {
                        Spot = saved.scoutSpot.I, LookUntil = saved.scoutLookUntil, Since = saved.scoutSince,
                        Looked = saved.scoutLooked, Homeward = saved.scoutHomeward,
                    });
                if (saved.atCamp) em.AddComponentData(orc, new AtCamp { Spot = saved.campSpot.I, NextAt = saved.campNextAt });
                if (saved.warband) em.AddComponent<Warband>(orc);
            }
            return restored;
        }

        static List<CampStructureDto> CampStructuresOf(EntityManager em)
        {
            var list = new List<CampStructureDto>();
            using var q = em.CreateEntityQuery(typeof(CampStructure));
            using var all = q.ToComponentDataArray<CampStructure>(Allocator.Temp);
            foreach (CampStructure s in all)
                list.Add(new CampStructureDto { kind = (int)s.Kind, slot = s.Slot, level = s.Level, cell = new V3(s.Cell), health = s.Health, work = s.Work, burnt = s.Burnt });
            return list;
        }

        /// <summary>The depot's loot as item, count pairs.</summary>
        static List<CampStructureDto> CampRuinsOf(EntityManager em)
        {
            var list = new List<CampStructureDto>();
            using var q = em.CreateEntityQuery(typeof(CampRuin));
            using var all = q.ToComponentDataArray<CampRuin>(Allocator.Temp);
            foreach (CampRuin r in all)
                list.Add(new CampStructureDto { kind = (int)r.Kind, slot = r.Slot, level = r.Level, cell = new V3(r.Cell), burnt = r.Burnt, facing = r.Facing });
            return list;
        }

        /// <summary>The attack on the camp under way (H1-3), on the colony; its members are the villagers'.</summary>
        static void CaptureAssault(EntityManager em, ColonyDto dto)
        {
            if (!CampAssaults.Has(em, out _, out CampAssault a)) return;
            dto.hasAssault = true;
            dto.assaultObjective = (int)a.Objective;
            dto.assaultPhase = (int)a.Phase;
            dto.assaultRetreatOrdered = a.RetreatOrdered;
            dto.assaultRetreating = a.Retreating;
            dto.assaultDeparted = a.Departed;
            dto.assaultWorker = a.Worker != Entity.Null && em.Exists(a.Worker) && em.HasComponent<Villager>(a.Worker) ? em.GetComponentData<Villager>(a.Worker).Id : 0;
            dto.assaultRetryAt = a.RetryAt;
            dto.assaultToldChiefAt = a.ToldChiefAt;
        }

        static void RestoreAssault(EntityManager em, Entity colony, ColonyDto dto)
        {
            if (dto.campRuins != null)
                foreach (CampStructureDto r in dto.campRuins)
                {
                    Entity e = em.CreateEntity(typeof(CampRuin));
                    em.SetName(e, "CampRuin");
                    em.SetComponentData(e, new CampRuin { Kind = (CampStructureKind)r.kind, Cell = r.cell.I, Slot = r.slot, Level = r.level, Burnt = r.burnt, Facing = r.facing });
                }
            if (!dto.hasAssault) return;
            em.AddComponentData(colony, new CampAssault
            {
                Objective = (CampObjective)dto.assaultObjective, Phase = (AssaultPhase)dto.assaultPhase, RetreatOrdered = dto.assaultRetreatOrdered,
                Retreating = dto.assaultRetreating, Departed = dto.assaultDeparted, Worker = ColonyLog.Find(em, dto.assaultWorker), RetryAt = dto.assaultRetryAt, ToldChiefAt = dto.assaultToldChiefAt,
            });
        }

        static List<int> CampLootOf(EntityManager em, Entity colony)
        {
            var list = new List<int>();
            if (!em.HasBuffer<CampLoot>(colony)) return list;
            foreach (CampLoot l in em.GetBuffer<CampLoot>(colony)) { list.Add((int)l.Item); list.Add(l.Count); }
            return list;
        }

        static List<V3> CampNoticesOf(EntityManager em, Entity colony)
        {
            var list = new List<V3>();
            if (!em.HasBuffer<CampNotice>(colony)) return list;
            foreach (CampNotice n in em.GetBuffer<CampNotice>(colony)) list.Add(new V3(n.Cell));
            return list;
        }

        /// <summary>The camp's structures, its depot and the works it has noticed, back.</summary>
        static void RestoreCamp(EntityManager em, Entity colony, ColonyDto dto)
        {
            if (dto.campStructures != null)
                foreach (CampStructureDto s in dto.campStructures)
                {
                    Entity e = em.CreateEntity(typeof(CampStructure));
                    em.SetName(e, "CampStructure");
                    em.SetComponentData(e, new CampStructure { Kind = (CampStructureKind)s.kind, Cell = s.cell.I, Health = s.health, Slot = s.slot, Level = s.level, Work = s.work, Burnt = s.burnt });
                }
            if (dto.campLoot != null && dto.campLoot.Count > 0)
            {
                DynamicBuffer<CampLoot> loot = em.AddBuffer<CampLoot>(colony);
                for (int i = 0; i + 1 < dto.campLoot.Count; i += 2) loot.Add(new CampLoot { Item = (Item)dto.campLoot[i], Count = dto.campLoot[i + 1] });
            }
            if (dto.campNotices != null && dto.campNotices.Count > 0)
            {
                DynamicBuffer<CampNotice> noticed = em.AddBuffer<CampNotice>(colony);
                foreach (V3 c in dto.campNotices) noticed.Add(new CampNotice { Cell = c.I });
            }
        }

        [Serializable] public class PlantedDto { public V3 at; public int stage; public float days; }

        static List<PlantedDto> PlantedOf(EntityManager em, Entity colony)
        {
            var list = new List<PlantedDto>();
            if (!em.HasBuffer<PlantedTree>(colony)) return list;
            foreach (PlantedTree t in em.GetBuffer<PlantedTree>(colony))
                list.Add(new PlantedDto { at = new V3(t.Tree.Base), stage = t.Stage, days = t.Days });
            return list;
        }

        [Serializable] public class PenDto
        {
            public V3 min; public int sx, sz, kind, feed, policy;
            /// <summary>An outbreak: why, since when, treated on which day, mornings well in a row.</summary>
            public bool sick; public int cause, sickSince, treatedDay, wellMornings;
            /// <summary>EXTRA-1: brood, males kept, grass left, grain asked, the move order and why it waits.</summary>
            public bool brood, moveOrder; public int keepMales, grass, grainNeed, moveBlocked;
            /// <summary>Grazed cells: where, the day they are grass again, the block they were.</summary>
            public List<ShornDto> shorn = new List<ShornDto>();
            public List<AnimalDto> herd = new List<AnimalDto>();
        }

        [Serializable] public class ShornDto { public V3 cell; public int back, was; }

        /// <summary>A pen animal (EXTRA-1: sex, age, name, an ox's use and wounds, milk waiting).</summary>
        [Serializable] public class AnimalDto
        {
            public float x, y, z, wool, friendship, health; public int keeper, born, use, name, grow, breed;
            public bool female, milk, fed, plough;
        }

        static List<PenDto> PensOf(EntityManager em)
        {
            var list = new List<PenDto>();
            using var pq = em.CreateEntityQuery(typeof(Pen));
            using var pens = pq.ToEntityArray(Allocator.Temp);
            using var aq = em.CreateEntityQuery(typeof(Animal));
            using var animals = aq.ToComponentDataArray<Animal>(Allocator.Temp);
            foreach (Entity e in pens)
            {
                Pen p = em.GetComponentData<Pen>(e);
                var pd = new PenDto { min = new V3(p.Min), sx = p.Size.x, sz = p.Size.y, kind = (int)p.Kind, feed = p.Feed,
                    policy = (int)p.Policy, sick = p.Sick, cause = p.Cause, sickSince = p.SickSince, treatedDay = p.TreatedDay, wellMornings = p.WellMornings,
                    brood = p.Brood, keepMales = p.KeepMales, grass = p.Grass, grainNeed = p.GrainNeed, moveOrder = p.MoveOrder, moveBlocked = p.MoveBlocked };
                if (em.HasBuffer<ShornCell>(e))
                    foreach (ShornCell c in em.GetBuffer<ShornCell>(e)) pd.shorn.Add(new ShornDto { cell = new V3(c.Cell), back = c.Back, was = c.Was });
                foreach (Animal a in animals)
                    if (a.Pen == e)
                        pd.herd.Add(new AnimalDto
                        {
                            x = a.Position.x, y = a.Position.y, z = a.Position.z, wool = a.Wool, friendship = a.Friendship, health = a.Health,
                            keeper = a.KeeperId, born = a.Born, use = (int)a.Use, name = a.Name, grow = a.Grow, breed = a.Breed,
                            female = a.Female, milk = a.Milk, fed = a.Fed, plough = a.Plough,
                        });
                list.Add(pd);
            }
            return list;
        }

        static List<int> KnownOf(EntityManager em, Entity colony)
        {
            var list = new List<int>();
            if (!em.HasBuffer<KnownRegion>(colony)) return list;
            foreach (KnownRegion k in em.GetBuffer<KnownRegion>(colony)) { list.Add(k.Region.x); list.Add(k.Region.y); }
            return list;
        }

        static List<WildAnimal> WildlifeOf(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(WildAnimal));
            using var all = q.ToComponentDataArray<WildAnimal>(Allocator.Temp);
            return new List<WildAnimal>(all.ToArray());
        }

        static List<LairDto> LairsOf(EntityManager em, Entity colony)
        {
            var list = new List<LairDto>();
            if (!em.HasBuffer<PredatorLair>(colony)) return list;
            foreach (PredatorLair l in em.GetBuffer<PredatorLair>(colony))
                list.Add(new LairDto
                {
                    id = l.Id, kind = (int)l.Kind, at = new V3(l.At), count = l.Count, hungry = l.Hungry, daysUnfed = l.DaysUnfed,
                    nextGrowth = l.NextGrowth, returnAt = l.ReturnAt, marked = l.Marked, found = l.Found, howlNight = l.HowlNight,
                    idleHungryDays = l.IdleHungryDays, quarrySeen = l.QuarrySeen, ateStock = l.AteStock, variant = l.Variant,
                });
            return list;
        }

        static List<int> FaunaOf(EntityManager em, Entity colony)
        {
            var list = new List<int>();
            if (!em.HasBuffer<FaunaPopulation>(colony)) return list;
            foreach (FaunaPopulation p in em.GetBuffer<FaunaPopulation>(colony))
            { list.Add(p.Region.x); list.Add(p.Region.y); list.Add(p.Rabbits); list.Add(p.Deer); list.Add(p.RabbitFemales); list.Add(p.DeerFemales); }
            return list;
        }

        static List<float> FaunaBirthsOf(EntityManager em, Entity colony)
        {
            var list = new List<float>();
            if (!em.HasBuffer<FaunaPopulation>(colony)) return list;
            foreach (FaunaPopulation p in em.GetBuffer<FaunaPopulation>(colony)) { list.Add(p.RabbitBirths); list.Add(p.DeerBirths); }
            return list;
        }

        static List<V3> PlantOrdersOf(EntityManager em, Entity colony)
        {
            var list = new List<V3>();
            if (!em.HasBuffer<TreePlantOrder>(colony)) return list;
            foreach (TreePlantOrder o in em.GetBuffer<TreePlantOrder>(colony)) list.Add(new V3(o.Spot));
            return list;
        }

        static List<int> CavesOf(EntityManager em, Entity colony)
        {
            var list = new List<int>();
            if (!em.HasBuffer<CaveFound>(colony)) return list;
            foreach (CaveFound c in em.GetBuffer<CaveFound>(colony)) { list.Add(c.Cell.x); list.Add(c.Cell.y); }
            return list;
        }
    }
}
