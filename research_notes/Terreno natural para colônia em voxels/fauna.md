# Wildlife (fauna) distribution in procedural worlds: habitat-based placement, behaviour, and balance

Scope: how games decide which animals appear where, and how. Covers herd sizes, densities, territories, daily movement between habitats, respawn and population balance, ambient life, and colony-game balancing. Target: a Stonehearth-like voxel colony builder. The world is finite (512–1024 blocks), with temperate, cold and desert biomes, rivers, lakes, forests, meadows and caves. Existing animals: deer, rabbits, hens, sheep, fish.

Source-access note: rimworldwiki.com, the Arma 3 BI wiki and okstate.edu returned HTTP 403 to direct fetches. Figures from those sites come from search-result excerpts of their pages and are flagged as such. Several game mechanics (Banished, Manor Lords, Dwarf Fortress caverns) are documented only by community wikis and forums, not official sources.

---

## 1. How games decide animal spawns (RimWorld, Minecraft, Dwarf Fortress, Valheim, Stonehearth, Banished / Manor Lords / Timberborn, Vintage Story, Going Medieval)

### Takeaway
All of these games combine three things:
- **A filter.** A species may spawn only where biome, climate and surface block allow it (plus light or time of day).
- **A weight or density.** A per-biome weight decides which species, and a density or cap decides how many.
- **A small group spawn around a point.** Usually 1–8 animals, within a few blocks of the centre.

Games split into two families:
- **Worldgen-placed, persistent populations:** Minecraft passive animals, Stonehearth critter "nests", Dwarf Fortress population pools.
- **Runtime spawners near the player under a cap:** Valheim, Vintage Story runtime, Minecraft's 20-second passive cycle.

Colony games add a third layer: abstract "game stock" that replenishes slowly (Manor Lords deposits, RimWorld map-edge spawning toward a biome density).

### Cited Findings

**Minecraft (Java)**
- **Population caps.** Creature (passive animal) cap is 10, ambient (bat) 15, water creature 5, water ambient (fish) 20, axolotl 5, monster 70. The global cap scales as `mobCap × loadedChunks ÷ 289` (a 17×17-chunk square around each player). Bedrock uses separate caps: surface animals 4, surface water animals 36 — [Minecraft Wiki: Mob spawning](https://minecraft.wiki/w/Mob_spawning)
- **Spawn cycle.** Passive mobs get a spawn cycle only every 400 ticks (20 s). Hostiles get one every tick, so animals trickle in far more slowly — [Minecraft Wiki](https://minecraft.wiki/w/Mob_spawning)
- **Animal spawn conditions.**
  - Light level ≥ 9 (Bedrock: ≥ 7).
  - The block below must be on the mob's list; grass block for most passive mobs, sand for turtles (y ≤ 66) and camels, mycelium for mooshrooms.
  - The hitbox must not touch liquid.
  - No player or world spawn within 24 blocks.
  - Most spawns happen within 128 blocks of a player; fish within 64.
  - [Minecraft Wiki](https://minecraft.wiki/w/Mob_spawning)
- **Pack spawning.** Maximum pack size is 8 for wolves, cod and tropical fish, 6 for horses and donkeys, and 4 for most others. There are up to 3 pack attempts per category per eligible chunk. About 85% of a pack lands within ~5 blocks of the pack centre — [Minecraft Wiki](https://minecraft.wiki/w/Mob_spawning)
- **Per-biome weights.**
  - "Farm animal" biomes such as plains: sheep weight 12 (group 4), chicken 10 (group 4), cow 8 (group 4).
  - Jungle and bamboo jungle: chicken weight 20.
  - Cherry grove: sheep weight 2 (group 2–4).
  - [Minecraft Wiki](https://minecraft.wiki/w/Mob_spawning)
- **Chunk-generation spawning.** It ignores the mob cap. Creature spawn probability per chunk is 0.1 in most biomes, 0.07 in snowy plains and ice spikes, 0.04 in wooded badlands, and 0.03 in badlands. Barren biomes get fewer animals at generation — [Minecraft Wiki](https://minecraft.wiki/w/Mob_spawning)
- **Water and cave placement.**
  - Water creatures need water between y 50 and 63.
  - Glow squid need light 0 at y ≤ 30.
  - Bats need light ≤ 4, no sky exposure, and stone-family blocks.
  - Axolotls need clay within 5 blocks below.
  - Cave and water fauna are thus placed by block and light, not by biome alone.
  - [Minecraft Wiki](https://minecraft.wiki/w/Mob_spawning)
- **Despawning and persistence.**
  - In Java, monster, ambient and aquatic mobs despawn unless persistent. Fish despawn when no player is within 64 blocks; other mobs despawn beyond 128 blocks.
  - Mobs become persistent when named, bred, tamed, leashed, ridden or after picking up an item. Animals spawned as part of structures are persistent.
  - So passive animals behave as a placed, persistent stock, while fish and bats are a cheap, despawning ambient layer.
  - [Minecraft Wiki](https://minecraft.wiki/w/Mob_spawning)
- **"Spawn costs".** A potential-field check blocks a new mob if `Σ(charge_existing / distance) × charge_new` exceeds a budget. It is used only in soul sand valley and warped forest. This is a cheap anti-clumping or spacing mechanism — [Minecraft Wiki](https://minecraft.wiki/w/Mob_spawning)

**Vintage Story**
- **Config structure.** Each entity's JSON has `spawnconditions` with two parts. `worldgen` (at chunk generation, `triesPerChunk`) is among the last chunk-gen steps. `runtime` runs in loaded chunks near the player, checked every 0.5 s with a per-check `chance` and a `maxQuantity` / `maxQuantityByGroup` cap. With no spawn-conditions block, an entity never spawns — [VS Wiki: Entity spawning](https://wiki.vintagestory.at/index.php/Entity_spawning)
- **Climate filters.** Fields are min/max annual mean temperature, min/max annual rain (0–1), forest cover (0–1 regional average), shrubs, `minForestOrShrubs`, and `minY`/`maxY` as a fraction of world height.
  - Musk ox example: temp −30 to −10 °C, rain 0–0.8, maxForest 0.4, maxShrubs 0.8, minY/maxY 0.9–1.2 (high ground).
  - The temperate band averages 6–14 °C.
  - Forestation makes spawns likelier in forested regions; it does not require trees overhead.
  - [VS Wiki](https://wiki.vintagestory.at/index.php/Entity_spawning); [VS API: ClimateSpawnCondition](https://apidocs.vintagestory.at/api/Vintagestory.API.Common.Entities.ClimateSpawnCondition.html)
- **Spawn frequency by species (worldgen triesPerChunk / runtime chance):**
  - Wolf 0.07 / 0.0002
  - Bear 0.015
  - Musk ox 0.003 / 0.005
  - Chicken 0.1 / 0.001
  - Hare 0.075 / 0.001
  - Salmon 0.5 / 0.01 (needs still water)
  - Deer, goat and moose: worldgen 0, runtime 0.005, so they appear only via runtime spawning near the player
  - [VS Wiki](https://wiki.vintagestory.at/index.php/Entity_spawning)
- **Player distance and population cap.** Minimum spawn distance from the player is listed as 30 for bear and moose and 24 for gazelle, goat and hyena. The cap scales with players: `limit × (1 + (players−1) × 0.5)` — [VS Wiki](https://wiki.vintagestory.at/index.php/Entity_spawning)
- **Group composition.** Groups are built from a leading male plus optional female and juvenile companions (`HerdSize`, `Companions`). A female or juvenile never spawns alone — [VS Wiki](https://wiki.vintagestory.at/index.php/Entity_spawning)
- **Keeping wildlife out of settlements.**
  - Hares spawn only inside `tallgrass-*` or a thin snow layer (`insideBlockCodes`), are suppressed by block light (`maxLightLevel` 8, `lightLevelType: onlyBlockLight`), and need solid ground. Tilled farmland fails this check.
  - Hares therefore never spawn inside lit, fenced or farmed areas. Players keep them out by removing tall grass.
  - [VS Wiki](https://wiki.vintagestory.at/index.php/Entity_spawning)

**Valheim**
- **Spawn loop.** `SpawnSystem.UpdateSpawning` runs every 4 s. A candidate point must pass checks for biome, biome area, altitude relative to water, ocean depth, tilt, in-forest or out-of-forest, not blocked, not too close to players, and not inside a player-base effect area. `FindBaseSpawnPoint` retries up to 20 times — [Valheim-Modding Wiki: Spawning](https://github-wiki-see.page/m/Valheim-Modding/Wiki/wiki/Spawning)
- **Biome area: edge vs median.** "Biome area" can be Edge (border zones where two or more biomes meet), Median (non-border zones) or Everything. Spawning at biome borders is a built-in placement dimension — [Spawn That: World Spawner Config](https://asharppen.github.io/Valheim.SpawnThat/configs/config-types/world-spawner-config.html)
- **Per-spawner parameters.** Max spawned in local surroundings, seconds between checks, min/max group size and group radius, spawn chance per interval, day/night flags (both default true), and minimum distance to another instance.
  - Jotunn defaults: SpawnInterval 4 s.
  - Expand World Spawns defaults: group size 1, group radius 3 m.
  - [Jotunn SpawnConfig](https://valheim-modding.github.io/Jotunn/api/Jotunn.Configs.SpawnConfig.html); [Expand World Spawns](https://github.com/JereKuusela/valheim-expand_world_spawns)

**Stonehearth (closest to the target game)**
- **Critter nests.** Wild critters are placed at world generation as static "scenarios", the critter nests (`stonehearth/scenarios/static/critter_nest`), with a shared `critter_nest.json` mixin reused by `deer_nest`, `beetle_nest`, etc. — [Stonehearth Modding Guide: Critter nests and ruins](https://stonehearth.github.io/modding_guide/modding_guide/basic/static_scenarios/nests_ruins/index.html)
- **Nest fields.**
  - `habitat_types` ∈ {"plains", "foothills", "forest", "mountains", "water"}.
  - Optional `biomes` list (all biomes if omitted).
  - `weight` (default 10; higher = more frequent).
  - `size` footprint (default 16×16).
  - `unique` (default false).
  - `data.critter_type` (one or more entity aliases).
  - `data.num_critters` (default min 1 / max 3; the example jelly nest uses 3–5).
  - `data.critter_length` (spawn margin, default 1).
  - [Stonehearth Modding Guide](https://stonehearth.github.io/modding_guide/modding_guide/basic/static_scenarios/nests_ruins/index.html)
- **Ambient clusters.** Ambient "entity clusters" use the same scenario system. The Silent Woods fireflies are an `entity_cluster` with a lamp component, visible only at night — [Stonehearth Modding Guide](https://stonehearth.github.io/modding_guide/modding_guide/basic/static_scenarios/nests_ruins/index.html)
- **Critter entities.** Animals use a shared `critter.json` mixin — [Stonehearth Modding Guide: Critters and monsters](https://brunosupremo.github.io/modding_guide/modding_guide/intermediate/monsters/index.html)

**RimWorld** (density figures from search-result excerpts of the RimWorld Wiki biome pages)
- **Per-biome density.** Each biome has an Animal Density and Plant Density:

  | Biome | Animal density | Plant density |
  |---|---|---|
  | Temperate forest | 3.7 | 0.65 |
  | Boreal forest | 2.8 | 0.4 |
  | Tundra | 1.1 | 0.19 |
  | Desert | 0.4 | 0.05 |

  Sources: [RimWorld Wiki: Temperate forest](https://rimworldwiki.com/wiki/Temperate_forest), [Boreal forest](https://mail.rimworldwiki.com/wiki/Boreal_forest), [Tundra](https://rimworldwiki.com/wiki/Tundra), [Desert](https://mail.rimworldwiki.com/wiki/Desert)
- **Map-edge spawning.** Wild animals occasionally spawn at map edges based on the biome, and sometimes through random events — [RimWorld Wiki: Animal](https://mail.rimworldwiki.com/wiki/Animal)
- **Ecosystem weight.** Each animal has a `wildSpawn_EcoSystemWeight` that feeds the spawner. Heavier grazers get higher values (muffalo = 1 because they eat a lot of grass); predators get lower values — [Ludeon forums](https://ludeon.com/forums/index.php?msg=364815); [Ludeon forums](https://ludeon.com/forums/index.php?msg=364786)
- **Herd migration.** A wiki table excerpt says herd migration events occur only in sea ice, ice sheet, tundra, desert and extreme desert. In tundra they occur "once or twice per year" (excerpts; the context may be a specific event type) — [RimWorld Wiki: Wildman](https://rimworldwiki.com/wiki/Wildman); [RimWorld Wiki: Tundra](https://rimworldwiki.com/wiki/Tundra)
- **Herding.** Some wild animals tend to stay together in a herd — [RimWorld Wiki: Animal](https://www.rimworldwiki.com/wiki/Animal)

**Dwarf Fortress**
- **Surface wildlife** depends on the map's biome(s), and most creatures also require a specific climate — [DF Wiki: Biome](https://dwarffortresswiki.org/biome)
- **Finite population pools.** Each creature has a finite regional pool in its raws. Deer have `[POPULATION_NUMBER:15:30]`: after 15–30 are killed, no more visit the fortress — [DF Wiki: Agitation](https://dwarffortresswiki.org/index.php/Agitation)
- **Caverns.** Cavern fauna follow different rules: populations far exceed raws, and alignment plays no role. Species are tied to cavern layers (e.g., large rats only in the first layer, cave dragons only in the third) — [DF Wiki: Cavern](https://dwarffortresswiki.org/index.php/Cavern); [Steam discussion](https://steamcommunity.com/app/975370/discussions/0/3761102146000319639)
- **Shared cavern pool.** An old (v0.34-era) bug report says caverns act as one large pool rather than per-biome pools — [Bay12 Mantis #6220](https://www.bay12games.com/dwarves/mantisbt/view.php?id=6220)

**Manor Lords** (official Hooded Horse wiki plus guides)
- **Wild animal deposits.** Hunting is abstracted into region "Wild Animal" deposits of 20 animals (40 if rich) that "replenish at a steady pace". Hunting camps have a hunting limit (default 20) below which hunters stop — [Manor Lords Wiki: Hunting camp](https://hoodedhorse.com/wiki/Manor_Lords/Hunting_camp); [Game8 guide](https://game8.co/games/Manor-Lords/archives/452140)
- **Migration away from camps.** Animals migrate to other locations when a hunting camp is built inside the deposit's red border, so guides advise building just outside. This is a "disturbance displaces herd" rule — [Game8 guide](https://game8.co/games/Manor-Lords/archives/452140)

**Banished** (wiki plus player reports, lower confidence)
- **Hunting cabins.** Cabins go "in an open area where wild animals roam". A kill requires a deer herd inside the cabin's circle when the hunting season starts — [Banished Wiki: Hunting cabin](https://banished.fandom.com/wiki/Hunting_cabin); [Steam discussion](https://steamcommunity.com/app/242920/discussions/0/1479856439034093592)
- **Deer behaviour.** Players report deer groups hanging around water sources and avoiding bigger towns, so cabins must move as the town grows — [Steam discussion](https://steamcommunity.com/app/242920/discussions/0/522730701442769936)

**Red Dead Redemption 2** (ecosystem framing only)
- About 200 species. Scavengers seek carcasses; apex predators such as alligators wait underwater. Rockstar's GDC 2020 talk (Alex O'Dwyer) covered planning the "virtual ecosystem" and traced the animal systems back to GTA V. No spawn-system details are public in the sources found — [GDC news](https://gdconf.com/news/learn-how-rockstar-breathed-life-wildlife-red-dead-redemption-2-gdc); [VideoGamer](https://www.videogamer.com/news/blimey-red-dead-redemption-2-has-around-200-species-of-animals)

### Inferences
- **Placement family.** For a finite 512–1024 world, the Stonehearth/Minecraft-chunkgen family fits best: deterministic worldgen placement of herds and nests (persistent), plus a slow runtime refill. Pure runtime spawning near the camera (Valheim, Vintage Story runtime) suits infinite worlds and makes stock untraceable for a colony that hunts.
- **Nest pattern.** The Stonehearth nest pattern (habitat tag + biome list + weight + footprint + count range + species list) maps directly onto a deterministic placement table.
  - Extend `habitat_types` with derived tags the generator already knows: `forest_edge`, `riverbank` / `shore`, `meadow`, `cliff_top` / `terrace`, `cave`.
- **Two kinds of filter.**
  - Hard filters: biome, surface block, not water, slope, light/indoors (as in Minecraft and Vintage Story).
  - Soft weights from continuous fields: forest density 0–1, distance to water, elevation fraction (as in Vintage Story).
  - Hare-style `insideBlockCodes` (spawn only in tall grass / snow, never on farmland or in block-lit areas) is a cheap, elegant way to keep refill spawns out of the colony.
- **Edge vs median.** Valheim's Edge/Median biome-area flag is the game-design equivalent of the ecological edge effect (see §2). Computing "edge-ness" per cell at worldgen is cheap and pays off.
- **Group composition.** Group spawning should be "leader + companions" (Vintage Story) with 85% of members within ~5 blocks of the centre (Minecraft). Never spawn juveniles alone.

### Gaps
- **RimWorld formula unverified.** I could not access RimWorld's spawner code or a wiki page with the exact formula linking animal density × map area to target population or spawn rate. The wiki returned 403 and no decompiled source surfaced. My unverified recollection, which needs checking: the game computes a desired total "ecosystem weight" from biome density × map area and periodically spawns at map edges while below it.
- **Valheim numbers.** No per-creature values were found (e.g., deer max-spawned in Meadows, group sizes, the spawn-distance band).
- **Timberborn and Going Medieval.** No sources on wildlife spawning surfaced. Timberborn appears to have no wild-animal hunting system, but this was not verified.
- **Dwarf Fortress.** Data are v50 wiki pages plus anecdotal forum posts. The cavern "single pool" claim comes from an old bug report.

---

## 2. Real ecology patterns that are cheap to imitate (edge effect, riparian corridors, herds vs solitary, birds/fish/insects, habitat suitability, carrying capacity)

### Takeaway
Two cheap ecological rules produce most of the "alive" look:
- **Edge effect.** Most visible wildlife concentrates where two habitats meet (forest/meadow, land/water).
- **Riparian concentration.** Water margins are a tiny share of land but are used by most species.

Add crepuscular timing (deer and rabbits active at dawn and dusk) and suitability × capacity budgeting (per-cell habitat score, total animals capped by suitable area). That gives believable distribution with no simulation.

### Cited Findings
- **Edge effect.** Edge effects are "changes in population or community structures that occur at the boundary of two or more habitats". Ecotones show more plant and animal variety because of a broader range of conditions and niches. Animals needing two or more habitats colonise edges: white-tailed deer, mule deer, elk, cottontail rabbits, blue jays, robins. Animals use borders as travel lanes — [Wikipedia: Edge effects](https://en.wikipedia.org/wiki/Edge_effects)
- **Edge depth and downsides.** Amazon fragment studies measured microclimate edge influence up to ~100 m into the forest. Edges also bring more predation and competition, and brood parasitism (cowbirds near forest edges) — [Wikipedia: Edge effects](https://en.wikipedia.org/wiki/Edge_effects)
- **Origin of the edge concept.** It traces to Leopold (1933): game species increase in patchy landscapes. Ries et al. note that edge value grew from hypothesis to "paradigm" without much testing, and that real responses vary by species — [Ries et al. 2004, Annual Review of Ecology, Evolution, and Systematics](https://science.umd.edu/lries/EERCPublications/Ries%20et%20al%202004%20AnnReview.pdf)
- **Deer at edges (2025 camera study).** Deer vigilance was 1.38× higher near high-density edges. Deer were more likely to move parallel to connected high-density edges than along other edge types; edges act as movement corridors — [Dryad dataset: Deer vigilance and movement behavior in response to edge density and connectivity](https://datadryad.org/dataset/doi:10.5061/dryad.n8pk0p36b)
- **Deer edge use varies.** Roe deer preferred forest edge, more so with denser, more varied trees. Female white-tailed deer in central Appalachia avoided forest edge during the fall breeding season. Seasonality matters (search-result excerpts; primary papers not opened) — [Search-surfaced: Natural Areas Journal, deer and forest edge](https://complete.bioone.org/journals/natural-areas-journal/volume-43/issue-1/21-53/Effect-of-Deer-and-Forest-Edge-on-Understory-Plant-Communities/10.3375/21-53.full); [VTechWorks thesis](https://vtechworks.lib.vt.edu/server/api/core/bitstreams/dd969928-4072-47c8-a8c2-052d66f05028/content)
- **Riparian zones.**
  - They cover a very small share of land: under 2% of the western U.S. (under 1% per eBird).
  - They support 70–80% of terrestrial wildlife during some part of the life cycle — [Springer chapter](https://link.springer.com/chapter/10.1007/978-3-031-34037-6_7); [eBird: Riparian](https://ebird.org/pnw/about/riparian)
  - About 80% of desert-Southwest vertebrates depend on riparian areas — [Texas Parks & Wildlife](https://tpwd.texas.gov/publications/pwdpubs/media/pwd_br_w7000_0306.pdf)
  - More than three quarters of Washington's land-based species use riparian areas — [WDFW: Riparian areas](https://wdfw.wa.gov/species-habitats/ecosystems/riparian)
  - Wetland and riparian areas are about 4% of the Okanagan region yet critical to many species — [BC Ministry of Environment](https://www.env.gov.bc.ca/okanagan/esd/atlas/riparian_wetland.html)
- **Crepuscular activity.**
  - Crepuscular = active at twilight. Matutinal = dawn, vespertine = dusk, bimodal = both.
  - Deer (e.g., mule deer), rabbits, moose and some bats are crepuscular.
  - Crepuscular birds include nighthawks, swifts, woodcock and nightjars. Many moths, beetles and flies are crepuscular.
  - The pattern is mainly an anti-predator adaptation, plus heat avoidance in hot climates. Mule deer around migration are active only at dusk, and in spring only at dawn.
  - [Wikipedia: Crepuscular animal](https://en.wikipedia.org/wiki/Crepuscular_animal)
- **Herds in games.** Games encode grouping per species: Minecraft packs (wolves ≤8, horses ≤6, most ≤4) and Vintage Story leader + companions — [Minecraft Wiki](https://minecraft.wiki/w/Mob_spawning); [VS Wiki](https://wiki.vintagestory.at/index.php/Entity_spawning)
- **Carrying capacity in games.** It appears as density (RimWorld density per biome) and ecosystem weight (big grazers weigh more, predators less) — [RimWorld Wiki excerpts](https://rimworldwiki.com/wiki/Temperate_forest); [Ludeon forums](https://ludeon.com/forums/index.php?msg=364815)

### Inferences (concrete rules for the target game; design proposals, not sourced facts)
- **Per-cell habitat fields at worldgen.** All deterministic and computed once on the 2D column grid:
  - `forest` (0–1): tree trunks within an 8-block radius, normalised.
  - `edge` (0–1): `forest` gradient, or the fraction of non-forest cells within 6–10 blocks of a forest cell. Peaks at the forest/meadow border.
  - `waterDist`: BFS distance to the nearest shoreline cell of a river or lake.
  - `meadow`: grass surface with low `forest` and flower density.
  - `elev`: terrace level as a fraction of world height.
  - `slope` / cliff adjacency.
  - `cave`: underground air pockets with no sky.
  - `startDist`: distance from the embark point.
  - Cost is a few passes over at most 1024² cells.
- **Suitability per species.** Use a product of factor curves (each 0–1, Vintage Story-style ranges). Suggested curves:
  - **Deer:** high `edge`, mid `forest` (0.2–0.7), `waterDist` < ~60 blocks bonus, temperate or cold, not desert.
  - **Rabbits:** meadow plus edge, short grass or shrubs, any biome (desert: sparse, near oasis/shrubs; cold: snow-white hare variant).
  - **Wild sheep / goats:** high `elev`, steep terraces or cliffs, low `forest` (musk ox / goat analogue: Vintage Story minY ≈ 0.9 of height, maxForest 0.4).
  - **Hens / wild fowl:** forest edge and shrubs, near water, temperate only.
  - **Fish:** water depth ≥ 2, more in lakes than in fast river reaches. Schools sit at depth with denser spawns near inflows and outflows.
  - **Cave fauna** (bats, cave crickets, blind fish): `cave` plus darkness, as in Minecraft bats (light ≤ 4, no sky, stone).
- **Carrying capacity.** Per species: K = Σ suitability × base density, where base density is per 1,000 suitable cells (biome-scaled, like RimWorld's 3.7 / 2.8 / 1.1 / 0.4 for temperate / boreal / tundra / desert). Then convert K into herds:
  - `herdCount = round(K / meanHerdSize)`.
  - Place herd home centres by Poisson-disc sampling on the suitability map, with a species-specific minimum spacing (territory radius) and the world seed plus species hash as RNG.
  - Deterministic results, no clumping, territories implied.
- **Edge and riparian bias.** Apply a strong multiplier (e.g., ×2–×3) on edge cells within ~10 blocks of a forest border and on cells within ~8 blocks of water. Then most animals will be visible from the colony's typical camera views (meadows next to woods, riverbanks), matching the ecology above.
- **Herd vs solitary.**
  - Deer: groups of 2–6 (leader stag + does + fawns).
  - Rabbits: 2–4 around a warren.
  - Sheep: 4–8 flocks on high meadows.
  - Hens: 3–5 around a shrub thicket.
  - Fish: schools of 4–8 (Minecraft fish pack ≤ 8).
  - Predators (wolves, bears, if added): solitary or a pack of 3–5, spaced far apart.
- **Daily movement as anchors, not simulation.** At worldgen, each herd gets fixed anchor points:
  - `bed`: forest interior, `forest` > 0.6, near the home.
  - `graze`: 2–4 edge or meadow cells.
  - `drink`: nearest reachable shoreline cell.

  Runtime picks an anchor by time-of-day schedule. Deer: dawn → graze (edge) → mid-morning bed (forest) → dusk graze → water at dusk → night bed. Then it wanders within a 4–8 block radius around the anchor. This reproduces crepuscular edge use and riverbank visits deterministically. Rabbits: dawn/dusk out on the meadow within ~10 blocks of the warren, flee to the warren on threat.

### Gaps
- **No herd-size or density figures from real populations.** I found no reliable quantitative sources for real-world herd sizes or densities per km² for deer, rabbits or wild sheep. The herd sizes above are game-design proposals informed by Minecraft and Vintage Story group sizes.
- **Edge band width.** No source gave a game-scale "edge band width". The 100 m Amazon microclimate depth is not directly transferable.
- **Dawn-edge, dusk-water claim not verified.** No primary source directly measured crepuscular foraging at forest edges. The "deer graze edges at dawn, drink at dusk" pattern is consistent with the edge-species and crepuscular sources, but this specific combination was not verified in a study.

---

## 3. Ambient life that makes a scene feel alive without gameplay cost (birds, fish jumping, butterflies, fireflies, frogs, ducks) and how games keep it cheap

### Takeaway
Shipped games keep ambient fauna separate from gameplay animals:
- **Camera- or player-centred.** A spawn circle or radius around the camera.
- **Budgeted.** A total cost cap (Arma `maxCost`, Minecraft ambient cap 15, water-ambient cap 20).
- **Conditioned by habitat parameters (0–1).** For example forest, houses, hills, wind, time of day.
- **Pooled and despawned.** Objects are recycled when out of range: Minecraft despawns fish beyond 64 blocks; Crux and Unity patterns return objects to a pool.

Stonehearth itself implements fireflies as worldgen "entity clusters" that only light up at night.

### Cited Findings
- **Arma 3 ambient animals** (excerpts; page 403 on direct fetch).
  - The system lives in `CfgWorlds >> AmbientA3`. A main spawn circle (`areaSpawnRadius`) is centred on the camera position, with smaller "testing circles" on its border. A map-wide `maxCost` budget caps the combined cost of all ambient animals; when reached, that spawn pass is skipped.
  - Stratis uses `areaSpawnRadius` 440 m. BI feedback reports Altis and Malden at 70 and Tanoa and Enoch at 440.
  - Counts and probabilities are "simple expressions" over environment parameters in the 0–1 range (`houses`, `forest`, `hills`, `windy`, …).
  - [BI Wiki: Arma 3 Animals: Ambient System](https://community.bistudio.com/wiki/Arma_3:_Animals:_Ambient_System); [BI feedback T149294](https://feedback.bistudio.com/T149294); [BI Wiki: Ambient Life Configs](https://community.bistudio.com/wiki/Ambient_Life_Configs)
- **DayZ ambient spawner.** Zones activate when a player enters their radius. As long as the player stays within that radius or the item-cleanup radius, the zone never despawns its entities, which avoids visible pop-in or pop-out — [BI Wiki: DayZ CE Ambient Spawner](https://community.bistudio.com/wiki/DayZ:CE:_Ambient_Spawner)
- **Minecraft's ambient layer.**
  - Bats have cap 15 and need dark caves; water-ambient fish have cap 20 within 64 blocks.
  - Fish despawn when no player is within 64 blocks; bats despawn unless persistent.
  - So ambient fauna is cheap, transient and capped separately from gameplay animals (passive cap 10).
  - [Minecraft Wiki](https://minecraft.wiki/w/Mob_spawning)
- **Pooling.**
  - Crux (Unity spawning asset) despawns objects at a despawn radius and returns them to its pool — [Unity Discussions](https://discussions.unity.com/t/best-practice-for-populating-terrain-with-animals/179061)
  - Instantiate/Destroy are slow and should be avoided in favour of object pools — [Kodeco: Unity Apprentice ch. 11](https://www.kodeco.com/books/unity-apprentice/v1.0/chapters/11-asynchronous-functions-coroutines-object-pooling)
- **Stonehearth fireflies.** The Silent Woods fireflies reuse the `entity_cluster` scenario script with a lamp component, so they are visible only at night. Ambient life can be placed at worldgen like any other scenario, with visibility driven by time of day — [Stonehearth Modding Guide](https://stonehearth.github.io/modding_guide/modding_guide/basic/static_scenarios/nests_ruins/index.html)
- **Red Dead Redemption 2.** Ambient richness (~200 species, scavengers at carcasses) was framed as an "ecosystem". Public sources give no implementation details on budgets or pooling — [GDC news](https://gdconf.com/news/learn-how-rockstar-breathed-life-wildlife-red-dead-redemption-2-gdc)

### Inferences (proposals for the target game)
- **Ambient tier.** Make it purely visual, not saved, no pathfinding:
  - A camera-centred circle of radius ≈ visible area (e.g., 48–96 blocks at the colony's usual zoom).
  - A global budget (e.g., 40–80 ambient agents) with per-type costs.
  - A per-type "expression" evaluated on the same worldgen habitat fields from §2.
- **Suggested ambient types:**
  - **Butterflies:** meadow/flower cells, daytime, no rain, warm biomes.
  - **Fireflies:** forest edge or water edge, night, summer, temperate.
  - **Dragonflies:** over still water, day.
  - **Frogs:** shoreline cells. A croak sound plus a little hop near lakes at dusk and night; they jump into the water when a villager approaches.
  - **Ducks:** paddling on lakes (≥ 8×8 water), day.
  - **Fish jumping:** a splash particle plus a short arc on deep water cells, dawn and dusk peaks.
  - **Bird flocks:** a boids-lite V or cloud crossing the sky every N minutes; perching birds on tall trees that scatter when a villager walks under.
  - **Bats:** cave mouths at dusk.
  - **Insects or leaves:** under trees in autumn.
- **Determinism.** Seed each ambient spawn from (cell hash, day index, time slot) so revisiting a spot shows the same "life" pattern. That avoids random flicker and keeps tests reproducible.
- **Pooling and visibility.**
  - Pre-allocate per-type pools. Spawn at the circle border or off-screen, never in view; despawn beyond radius + hysteresis (DayZ-style no-pop rule).
  - Skip updates when off-screen. Use a single instanced draw per type (they are tiny voxel or cube meshes).
  - Do not give them colliders or AI beyond scripted motion.
- **Keep the tiers separate.** Gameplay fauna (huntable deer, rabbits, sheep, hens, fish stock) should stay a persistent, deterministic population (§1–§2). Ambient fauna (butterflies, fireflies, frogs, ducks, small birds) should never be huntable, so it costs nothing in balance.

### Gaps
- **No flock/school implementations found.** No public source with specific implementations of bird flocks or fish schools in shipped games turned up (e.g., boids budgets in Far Cry or RDR2).
- **Arma expressions unconfirmed.** The `forest` / `meadow` probability expressions could not be confirmed from the official page; only the parameter names and the camera-centred circle were confirmed via excerpts.
- **Far Cry and RDR2 internals.** No GDC slide content on these wildlife systems was accessible.

---

## 4. Balancing fauna for a colony game (animals as resources, not overrunning the map, fauna near the start, predators away early)

### Takeaway
Successful colony and survival games treat wild animals as a finite, slowly regenerating stock tied to places:
- **Stock and regrowth.** Manor Lords deposits of 20/40 that replenish steadily and have a hunting limit; Dwarf Fortress finite population pools.
- **Exclusion and displacement near settlements.** Valheim player-base exclusion, Vintage Story light and farmland rules, Manor Lords and Banished animals relocating away from camps or towns.
- **Hard caps.** They stop overrunning: Minecraft passive cap 10 per 289 chunks; Vintage Story `maxQuantity`.
- **Distance rules.** Predators get spawn-distance rules (Vintage Story bear/moose ≥ 30 blocks from the player).

### Cited Findings
- **Finite stock with steady replenishment (Manor Lords).**
  - Deposits hold 20 animals (40 if rich) and "replenish at a steady pace". Camps stop when prey falls to the hunting limit (default 20).
  - Animals migrate away if a camp is placed inside the deposit border; some animals migrate on their own, changing the hunting zone.
  - [Manor Lords Wiki: Hunting camp](https://hoodedhorse.com/wiki/Manor_Lords/Hunting_camp); [Game8](https://game8.co/games/Manor-Lords/archives/452140)
- **Finite pools (Dwarf Fortress).** Deer `POPULATION_NUMBER 15:30` means overhunting can exhaust a species for the fortress — [DF Wiki: Agitation](https://dwarffortresswiki.org/index.php/Agitation)
- **Exclusion around bases.**
  - Valheim rejects spawn points inside player-base effect areas and too close to players — [Valheim-Modding Wiki](https://github-wiki-see.page/m/Valheim-Modding/Wiki/wiki/Spawning)
  - Vintage Story hares need tall grass or snow and solid ground, so farmland and lit areas exclude them — [VS Wiki](https://wiki.vintagestory.at/index.php/Entity_spawning)
  - Minecraft forbids spawns within 24 blocks of a player or the world spawn — [Minecraft Wiki](https://minecraft.wiki/w/Mob_spawning)
- **Predator spacing.**
  - Vintage Story lists a minimum spawn distance of 30 for bears and moose and 24 for goats and hyenas.
  - Predators are rarer at worldgen (bear 0.015 vs chicken 0.1 tries per chunk).
  - [VS Wiki](https://wiki.vintagestory.at/index.php/Entity_spawning)
- **Ecosystem weighting (RimWorld).** Predators get lower ecosystem weight than big grazers, so a biome's "budget" yields more prey than predators — [Ludeon forums](https://ludeon.com/forums/index.php?msg=364786)
- **Map-edge immigration (RimWorld).** Wild animals arrive at map edges over time according to biome, which refills a finite map without spawning next to the colony — [RimWorld Wiki: Animal](https://mail.rimworldwiki.com/wiki/Animal)
- **Banished (player reports).**
  - Deer herds must be inside a cabin's circle at season start.
  - Deer avoid bigger towns, so hunting moves outward as the colony grows; deer cluster near water.
  - [Steam discussion](https://steamcommunity.com/app/242920/discussions/0/1479856439034093592); [Steam discussion](https://steamcommunity.com/app/242920/discussions/0/522730701442769936)
- **Slow passive spawn cadence (Minecraft).** A passive cycle every 400 ticks (20 s) plus a cap of 10 means animal populations recover slowly and never flood — [Minecraft Wiki](https://minecraft.wiki/w/Mob_spawning)

### Inferences (balance proposals for the target game)
- **Start-area guarantee** (deterministic, checked at worldgen; re-roll placement if it fails):
  - Within 30–80 blocks of embark: at least 1 rabbit warren and 1 wild-hen thicket (temperate) or a hare group (cold/desert).
  - At least 1 deer herd within 60–120 blocks, ideally at the nearest forest edge.
  - At least 1 fish school in the nearest water body.
  - Nothing within ~20 blocks of the camp: no grazing in the build zone, mirroring Minecraft's 24-block spawn exclusion.
- **Predator exclusion.**
  - No predator herd within ~150–200 blocks of embark, and not on the straight line to the nearest water or forest.
  - Predator spawn weight should be low (about 1 predator group per 4–6 prey groups, following RimWorld ecosystem weighting).
  - Optionally unlock predator proximity after N days, like a difficulty ramp.
- **Finite stock with regrowth** (per herd, deterministic tick at dawn):
  - `if count < K_herd and no villager within R (e.g., 24 blocks) and not in colony footprint: add 1 with probability p` (e.g., deer: one birth per herd every ~3–5 game days; rabbits faster).
  - If a herd is wiped out, its home stays empty for a cool-down. Then it is re-seeded by "immigration" from the nearest map edge along a riparian or edge corridor (RimWorld map-edge arrivals; animals travel along edges per the deer movement study).
  - Global per-species cap = worldgen K, so the map never overflows.
- **Displacement instead of extinction.** When colony structures (fields, walls, lit areas) cover a herd's home or graze anchors, relocate the home to the next-best suitability site at least ~40 blocks from colony structures. This is the Manor Lords / Banished pattern, and it makes hunting move outward naturally.
- **Refill exclusion, Vintage Story style.** Runtime refill spawns require natural surface (grass, tall grass, snow), no block light, and outside the colony's claimed area. Tamed or penned animals never count against wild caps (Minecraft persistence rules).
- **Domesticable species for taming hooks.** Sheep and hens (already in the game) should appear as wild flocks with fixed homes: sheep on high meadows or terraces, hens at temperate forest edges near water. They are then visible, catchable resources at a predictable distance, not random wanderers.
- **Biome scaling.** Scale wild fauna density by biome as RimWorld does. A relative scale of temperate 1.0 : cold ≈ 0.6–0.75 : desert ≈ 0.1–0.2 roughly matches the 3.7 / 2.8 / 1.1 / 0.4 spread. Concentrate desert fauna around oases or rivers (riparian rule), so desert maps still have huntable game near water.

### Gaps
- **No official Banished numbers.** No official figures on deer reproduction or hunting radius; only player reports.
- **Manor Lords regrowth rate.** No exact replenishment rate found, and early-access mechanics may have changed.
- **RimWorld code-level rules.** The predator/prey spawn ratio and the exact density-to-population formula were not accessible; the wiki returned 403 and no source code was found.
- **Regrowth rates.** No published colony-game data on "ideal" regrowth rates or hunting yields per colonist. The numbers above are design starting points that need playtesting.
