# Terrain generation pipelines of specific games and well-known write-ups (for a Unity DOTS/Burst voxel colony game, 512–1024 block finite world, Stonehearth style)

Research date: 2026-12-13. Primary sources were preferred. For Stonehearth, RimWorld, mapgen4 and Sebastian Lague I read actual source code (mod overrides of vanilla Stonehearth Lua, a public RimWorld 1.5 decompile, and the mapgen4 and Hydraulic-Erosion repos). Some sites refused automated fetches: the Dwarf Fortress wiki (HTTP 429), itch.io and ModDB (HTTP 403). For those I used search snippets and secondary sources, and I flag them below.

---

## 1. Game by game: pipeline order, what makes it natural or distinctive, how it keeps open playable areas, how it places water, known weaknesses

### Takeaway
The commercial generators fall into three families:
- **Layered noise remapped by curves**, then 3D density. Minecraft 1.18+ and Vintage Story landforms.
- **Coarse-map simulation first, detail later.** Dwarf Fortress fields followed by erosion, mapgen4 distance fields followed by priority-flood rivers, Azgaar blob templates followed by drainage.
- **Gameplay-first deterministic shaping.** Stonehearth quantized steps, RimWorld elevation thresholds plus a single displaced river line, Valheim distance gates that keep spawn open.

None of the colony games simulate erosion at map scale. They get "natural" from a few cheap tricks: quantization or terracing, curve remapping, noise displacement of shapes, and smoothing filters. Every one of them guarantees playability with an explicit rule. Valheim suppresses peaks near spawn. RimWorld runs a river-passability loop. Stonehearth keeps water only on flat cells and ensures a plains percentile. Dwarf Fortress rejects and rerolls a world.

### Cited Findings

#### Minecraft Java 1.18+ (Caves & Cliffs Part II, Nov 2021)
- **Chunk status pipeline:**
  1. structure_starts
  2. structure_references
  3. biomes ("determines and stores biomes. No terrain is generated")
  4. terrain: base terrain and liquid bodies, surface blocks, carvers
  5. features: features, structure pieces, then heightmaps
  6. initialize_light / light
  7. spawn
  8. full

  Far chunks can be frozen as proto-chunks at an early step. — [Minecraft Wiki: World generation](https://minecraft.wiki/w/World_generation)
- **Biomes are chosen in a 6D climate space:** temperature, humidity/vegetation, continentalness, erosion, weirdness, depth. If a point falls outside every interval, the closest one is used. Only depth varies vertically: it is about 0 at the surface and rises 1/128 per block downward. — [World generation](https://minecraft.wiki/w/World_generation)
- **Continentalness bands:**

  | Continentalness | Result |
  |---|---|
  | -1.2 to -1.05 | mushroom fields |
  | -1.05 to -0.455 | deep ocean |
  | -0.455 to -0.19 | ocean |
  | -0.19 to -0.11 | coast |
  | -0.11 to 0.03 | near-inland |
  | 0.03 to 0.3 | mid-inland |
  | 0.3 to 1.0 | far-inland |

  Erosion has 7 bands: -1.0, -0.78, -0.375, -0.2225, 0.05, 0.45, 0.55, 1.0. Low erosion favors meadows, slopes and peaks. — [World generation](https://minecraft.wiki/w/World_generation)
- **Peaks and valleys:** PV = 1 − |3·|weirdness| − 2|. The bands are Valleys -1 to -0.85, Low to -0.2, Mid to 0.2, High to 0.7, Peaks 0.7 to 1. — [World generation](https://minecraft.wiki/w/World_generation)
- **Height shaping:** the three 2D noises (continentalness, erosion, PV) go through splines that produce a height **offset** and a vertical stretch **factor**.
  - Higher continentalness raises the land.
  - Higher erosion lowers and flattens it.
  - Higher PV raises it.

  A jaggedness term tied to these three parameters is added for peaks. — [World generation](https://minecraft.wiki/w/World_generation); [Tutorial: Custom world generation](https://minecraft.wiki/w/Tutorial%3ACustom_world_generation) (search-result summary)
- **Why splines:** Perlin smoothness makes dramatic terrain hard to get. Splines allow sharp elevation changes and plateaus. — [dawnosaur Substack, based on Henrik Kniberg's talks](https://dawnosaur.substack.com/p/how-minecraft-generates-worlds-you)
- **3D density:** a block is solid where density > 0, otherwise air. A height bias squeezes the terrain vertically, and a base height is the level where density is unchanged. — [World generation](https://minecraft.wiki/w/World_generation)
- **The noise router** is a set of density functions. final_density decides solid or air; where it is not positive, aquifer logic picks air or fluid. Temperature, vegetation, continents, erosion, depth and ridges are biome-placement outputs. In 2026 snapshots the aquifer and ore-vein fields moved into separate `aquifers` and `ore_veins` objects. — [Minecraft Wiki: Noise router](https://minecraft.wiki/w/Noise_router)
- **Interpolation:** `size_horizontal` and `size_vertical` were removed in 26.3 Snapshot 10. Their role is now "specified in the `interpolated` density function", i.e. coarse-cell interpolation of density. Overworld settings: min_y -64, height 384, sea level 63. — [Minecraft Wiki: Noise settings](https://minecraft.wiki/w/Noise_settings)
- **Aquifers** give local water tables. Each position is one of three states:
  - Empty.
  - Flooded.
  - Local fluid level.

  Above the preliminary surface a position is Flooded. Otherwise a noise picks the state: below 0.4 Empty, above 0.8 Flooded, in between a local level. Near ocean and river areas the cutoffs shift linearly over the 64 blocks below the surface.

  Cell sizes are 16x40x16 for the local water level and 64x40x64 for the water-or-lava choice. Above Y=-10 the fluid is always water. A fourth noise places barriers between fluid bodies. — [World generation](https://minecraft.wiki/w/World_generation)
- **Rivers are not hydrological.** They are a biome that appears where PV is in the "Valleys" band, that is |weirdness| near 0, at low continentalness or high erosion. — [World generation](https://minecraft.wiki/w/World_generation)
- **Noise caves:**
  - Cheese: big pockets.
  - Spaghetti: tunnels where the noise crosses its threshold.
  - Noodle: 1 to 5 blocks wide.

  — [World generation](https://minecraft.wiki/w/World_generation)
- Kniberg's explainer videos (YouTube IDs CSa5O6knuwI and TycBrFKEteU) are cited as the basis of a "Minecraft 1.18-like" generator project. I did not confirm their titles or dates. — [AndrzejKebab/Enhanced-Procedural-Terrain-Generation](https://www.github.com/AndrzejKebab/Enhanced-Procedural-Terrain-Generation)

#### Valheim (2021)
These details come from community reverse-engineering, not from the developers.
- **World size:** land extends to 10,000 m from the centre. The sea floor drops between 10,000 and 10,500 m. — [metabot.gg Valheim map](https://metabot.gg/en/valheim/map)
- **Biome test order** (first match wins):

  | # | Biome | Distance from centre | Noise | Height |
  |---|---|---|---|---|
  | 1 | Ashlands | over 12,000 m from a point 4,000 m south | none | any |
  | 2 | Ocean | any | none | ≤ 0.02 |
  | 3 | Deep North | over 12,000 m from a point 4,000 m north | none | any |
  | 4 | Mountain | any | none | > 0.4 |
  | 5 | Swamp | 2,000–6,000 m | > 0.6 | 0.05–0.25 |
  | 6 | Mistlands | 6,000–10,000 m | > 0.4 | any |
  | 7 | Plains | 3,000–8,000 m | > 0.4 | any |
  | 8 | Black Forest | 600–6,000 m | > 0.4 | any |
  | 9 | Meadows | within 5,000 m | none | any |

  Minimum distances vary by up to 100 m with compass bearing. Any low basin becomes ocean, which is how lakes form. — [metabot.gg](https://metabot.gg/en/valheim/map)
- **Spawn is kept open:** peaks are suppressed within 1,000 m of the centre "so that spawn cannot be walled in". I could not cross-check this claim. — [metabot.gg](https://metabot.gg/en/valheim/map)
- **Rivers and streams come first:** they are laid out before biome assignment, so a stream can cut through any biome. Each biome has two height formulas. A cheap approximation is used only for the river and stream pass, and the real one gives the ground players walk on. — [ValheimBakaLoader wiki, "How the map is drawn"](https://github-wiki-see.page/m/RyanDMcAfee/ValheimBakaLoader/wiki/How-the-map-is-drawn); [metabot.gg](https://metabot.gg/en/valheim/map)
- **Known weakness:** a Steam thread says Perlin noise has precision problems at large offsets, which is why 10,000 m is a good limit. This is unverified by the developers. — [Steam discussion](https://steamcommunity.com/app/892970/discussions/0/3948029052450969775/)

#### Vintage Story
- **Pipeline:**
  1. noise maps
  2. landforms
  3. rock strata (partly from the geologic-province map)
  4. caves
  5. block layers (soil, snow, grass)
  6. deposits (ores)
  7. structures
  8. ponds
  9. vegetation and patches
  10. finalize (light, animal spawning, snow)

  Seven maps are made: climate, flower, bush, forest, beach, geologic province and landform. — [VS Wiki: Terrain Generation](https://wiki.vintagestory.at/index.php/Terrain_Generation)
- **Landforms** are defined in assets (landforms.json). Each uses octaves ("how rough or smooth terrain is") plus Y-threshold curves:
  - `terrainYKeyPositions`: relative height, 0 at the bottom and 1 at the top.
  - `terrainYKeyThresholds`: the fraction of solid blocks, 0 always solid and 1 always air.

  Example: positions [0, 0.33, 0.37, 0.42, 0.43, 0.5, 0.6, 0.7, 0.9, 0.97, 1] with thresholds [1, 1, 0.87, 0.84, 0.7, 0.94, 1, 1, 0.1, 0.05, 0]. This is a per-landform 1D transfer curve on 3D density, which is how VS makes plateaus, cliffs and overhangs. — [VS Wiki: Modding:WorldGen Configuration](https://wiki.vintagestory.at/index.php/Modding:WorldGen_Configuration) (search-result excerpt)
- **Rock strata:** sedimentary on top (optional), then metamorphic (optional), then igneous (always), from the mantle up. Basalt can appear above any layer, halite forms domes, marble forms veins. — [VS Wiki: Terrain Generation](https://wiki.vintagestory.at/index.php/Terrain_Generation)
- **Weakness signal:** popular terrain-overhaul mods exist, such as "Landforms Need Curves", "Fields and Plateaus", "Vanilla Terrain Reformed" and "Terra Prety". This suggests players want more flat, buildable land and plateaus than vanilla gives. — [VS mod DB search results](https://mods.vintagestory.at/fieldsandplateaus), [VTR](https://mods.vintagestory.at/vtr)

#### Timberborn
- I found **no official procedural map generator**. The main generator is the community mod TimberbornTerrainGenerator by R-T-B:
  - Square maps from 32x32 to 384x384, with the seed entered in the Y field.
  - v0.2.1 had to add "sealing at the water sources" because water was draining off the back edge of the map.
  - v1.6.0 corrected river sloping and reworked where water-source blocks go.

  — [Thunderstore: TimberbornTerrainGenerator](https://thunderstore.io/c/timberborn/p/RTB/TimberbornTerrainGenerator/)

#### Dwarf Fortress
- **Process, from Tarn Adams (Game Developer Q&A, June 3, 2019):**
  - Base fields (elevation, rainfall, temperature, drainage, volcanism, wildness/savagery) are seeded on a grid, then "filled in fractally". The poles vary temperature.
  - Vegetation is the first derived field. Volcanoes respect volcanism hot spots.
  - Rainfall is then adjusted for rain shadows and orographic precipitation.
  - Erosion: the game "locates edges of mountain sides where it can run test rivers". "Many fake rivers flow downward" and carve channels if they cannot reach the sea.
  - Lakes "are grown out at several points along the rivers".
  - Biome regions are detected and named. The world "can be rejected ... if it is unfixable, and it tries again."

  — [Game Developer Q&A with Tarn Adams](https://www.gamedeveloper.com/design/q-a-dissecting-the-development-of-i-dwarf-fortress-i-with-creator-tarn-adams)
- **Biomes** come from elevation, temperature, rainfall and drainage together; for example, high rainfall with low drainage gives a swamp. Erosion is the phase drainage tries to simulate. Rivers are traced from eroded mountains to their end, usually an ocean, and some become lakes. — [DF Wiki 40d:World](https://dwarffortresswiki.org/index.php/40d:World) (search snippet; the wiki returned 429 when fetched)
- **Order:** elevation, temperature, rivers, lakes and minerals, vegetation, terrain verification. The wiki notes this list is not strictly accurate. — [DF Wiki v0.34: Advanced world generation](https://dwarffortresswiki.org/index.php/v0.34:Advanced_world_generation) (search snippet)
- **Erosion changes the map:** "Mountains get eaten and fractured by rivers and erosion"; marshes expand as rivers and lakes cut through other terrain. The design is "belt and braces": controls shape the world, then rejection parameters throw it out if it isn't right. — [DF Wiki 40d: Advanced World Generation](https://dwarffortresswiki.org/index.php/40d:Advanced_World_Generation) (search snippet)
- **Gap:** I could not retrieve exact parameter names and defaults (mesh size, erosion cycle count, "periodically erode extreme cliffs", river minimums) because of the 429.

#### RimWorld (code read from a public 1.5 decompile)
- **GenStep_ElevationFertility:**
  - Elevation = ScaleBias(0.5, 0.5, Perlin(freq 0.021, lacunarity 2.0, persistence 0.5, 6 octaves)), multiplied by a world-tile hilliness factor.
  - Hilliness factors (MapGenTuning): Flat 0.8, SmallHills 0.9, LargeHills 1.0, Mountainous 1.1, Impassable 1.2.
  - Mountainous and Impassable tiles add an **edge mountain**: Invert(Clamp(DistFromAxis(0.42·mapSize))) shifted by +1, placed on a random side that is not the coast side.
  - Fertility is an independent Perlin with the same parameters.

  — [GenStep_ElevationFertility.cs](https://github.com/kasirii/RimWorld1.5.4409Decompiled/blob/HEAD/Assembly-CSharp/RimWorld/GenStep_ElevationFertility.cs); [MapGenTuning.cs](https://github.com/kasirii/RimWorld1.5.4409Decompiled/blob/HEAD/Assembly-CSharp/RimWorld/MapGenTuning.cs)
- **Mountains are pure thresholds.**
  - Rock where elevation > 0.7 (`ThresholdElevationRock`).
  - Overhead roofs: thin rock roof above 0.7×1.04, thick rock roof above 0.7×1.14.
  - Roof groups smaller than 20 cells are removed (MinRoofedCellsPerGroup = 20).

  — [GenStep_RocksFromGrid.cs](https://github.com/kasirii/RimWorld1.5.4409Decompiled/blob/HEAD/Assembly-CSharp/RimWorld/GenStep_RocksFromGrid.cs)
- **Terrain selection order** (GenStep_Terrain.TerrainFrom):
  1. river terrain
  2. under-rock natural terrain
  3. beach / deep ocean
  4. biome terrain patch makers (Perlin by fertility)
  5. gravel where 0.55 < elevation < 0.61
  6. rock floor where elevation ≥ 0.61
  7. otherwise terrain by fertility thresholds

  — [GenStep_Terrain.cs](https://github.com/kasirii/RimWorld1.5.4409Decompiled/blob/HEAD/Assembly-CSharp/RimWorld/GenStep_Terrain.cs)
- **Rivers (RiverMaker)** do not depend on elevation:
  - The river centre is placed at random(0.3–0.7) of the map size. Its angle is the heading to the world-tile neighbour the river flows to.
  - The coordinate frame is domain-warped with Perlin (freq 0.03, 3 octaves) × 8 cells (Displace).
  - Water exists where widthOnMap/2 − |x'| > 0. It is chest-deep where that margin is > 2 and an |Perlin| "shallowizer" > 0.2.
  - **ValidatePassage** checks reachability between the two banks. If they are unreachable it raises shallowFactor by 0.1 and converts deep cells to shallow until passable.

  — [RiverMaker.cs](https://github.com/kasirii/RimWorld1.5.4409Decompiled/blob/HEAD/Assembly-CSharp/RimWorld/RiverMaker.cs)
- Fertility and terrain patch makers can be inspected in game with the dev-mode "Map noise visualizer". — [RimWorld Wiki: Modding Tutorials/Biomes](https://mail.rimworldwiki.com/wiki/Modding_Tutorials/Biomes)

#### Going Medieval, Manor Lords, Songs of Syx
- **Going Medieval** (Foxy Voxel, devlog #1 "Terrain Creation"): the map is built from "randomly placed terrain brushmaps". These set each area's type, shape, colour and gradient, and also place props (trees, rocks) with a total prop count capped in advance. Terrain types include dirt, grass, sand, mud, iron, limestone, granite, gold and silver. The full post returned 403, so this is from the search snippet. — [itch.io devlog](https://foxyvoxel.itch.io/going-medieval/devlog/82027/devlog-1-terrain-creation); [ModDB copy](https://www.moddb.com/games/going-medieval/news/going-medieval-terrain-creation)
- **Songs of Syx:** each city map is generated using "a 3x3 tile chunk from the world-map as reference" (devlog, Oct 2019). The world map was redone in June 2020 with better mountain ranges. — [Technology, Awe, and Localization](https://songsofsyx.itch.io/songs-of-syx/devlog/102137/technology-awe-and-localization); [The World and Beyond](https://songsofsyx.itch.io/songs-of-syx/devlog/157425/the-world-and-beyond)
- **Manor Lords:** I found no technical description of how its terrain is made. New maps such as "Devil's Hill", a huge hill surrounded by regions, are announced individually by the developer, which suggests hand-authored maps in UE4. — [GamesRadar](https://gamesradar.com/games/city-builder/manor-lords-is-getting-new-maps-soon-but-the-city-builders-dev-is-clear-that-only-future-expansions-could-venture-outside-the-base-games-existing-european-theme); [PC Gamer](https://www.pcgamer.com/games/strategy/pcgs-best-city-builder-of-2024-is-adding-a-map-with-a-gigantic-hill-in-the-middle-the-perfect-spot-for-your-next-castle)

#### Write-ups

**Red Blob Games, "Making maps with noise"** (July 2015, updated through 2022)
- Octaves are summed and divided by the sum of amplitudes.
- **Redistribution:** e = pow(e·fudge, exponent), with a fudge of about 1.2. Higher exponents flatten the mid elevations into valleys.
- **Terraces:** e = round(e·n)/n, or a smoother function for rounder or selective terraces.
- **Islands:** a square bump d = 1 − (1 − nx²)(1 − ny²) or d = min(1, (nx² + ny²)/√2), blended with e = lerp(e, 1 − d, mix).
- **Ridged noise:** 2·(0.5 − |0.5 − noise|), with higher octaves multiplied by the lower ones.
- **Biomes:** an elevation × moisture table.
- **Trees:** at local maxima of high-frequency noise; the author recommends Poisson disc or jittered grids instead.
- **Weakness, stated by the author:** each location is independent, so there are no global constraints (number of lakes, rivers reaching the sea) and "every region tends to feel similar". Noise terrain is a starting point.

— [Red Blob: terrain-from-noise](https://www.redblobgames.com/maps/terrain-from-noise/)

**Red Blob, mapgen4** (July 2018, reworked 2023 and 2025)
- **Mesh:** a Delaunay/Voronoi dual mesh over Poisson-disk points.
- **Elevation:** painted constraints plus noise, combined as:
  - Noisy coastlines: e + noisy_coastlines·(1 − e⁴)·(n16 + n32/2 + n64/4).
  - **Mountains** = 1 − (slope/sharpness)·distance, where distance is a BFS from chosen peak triangles. Each BFS step adds spacing·(1 + jaggedness·(rand − rand)), which gives Worley-like peaks.
  - **Hills** are low-amplitude simplex noise "to make the rivers meander".
  - The two are mixed with weight e²: e = (1 − e²)·hills + e²·mountains.
- **Rainfall:** regions are sorted along the wind vector. Humidity is carried downwind, evaporation comes over the ocean, and orographic rain = rain_shadow·(humidity − (1 − elevation)).
- **Rivers:** a priority-queue flood from ocean triangles upward by elevation assigns each land triangle a downslope edge. This guarantees every cell drains, with no pits. Flow = flow·moisture², accumulated from leaves to roots of that tree.
- **Speed:** it had to be multithreaded to stay paintable.
- **Weakness, stated by the author:** distance fields for elevation "didn't work out like I hoped".

— [mapgen4 page](https://www.redblobgames.com/maps/mapgen4/); [mapgen4 map.ts source](https://github.com/redblobgames/mapgen4/blob/HEAD/map.ts)

**Inigo Quilez, domain warping** (article undated; its videos are from 2002 and 2012)
- f(p) = fbm(p + 4·q), where q = (fbm(p), fbm(p + (5.2, 1.3))).
- Second level: fbm(p + 4·r), where r = (fbm(p + 4q + (1.7, 9.2)), fbm(p + 4q + (8.3, 2.8))).
- The offsets only decorrelate the fbm calls. fBm is "a simple sum of noise waves with increasing frequencies and decreasing amplitudes".

— [iquilezles.org/articles/warp](https://iquilezles.org/articles/warp/)

**Sebastian Lague, Hydraulic-Erosion** (repo created 2019-02-21)
- A droplet simulation on the CPU (Erosion.cs) plus compute shaders (Erosion.compute, HeightMap.compute).
- **Defaults:** erosionRadius 3, inertia 0.05, sedimentCapacityFactor 4 (3 in TerrainGenerator), minSedimentCapacity 0.01, erodeSpeed 0.3, depositSpeed 0.3, evaporateSpeed 0.01, gravity 4, maxDropletLifetime 30, initial water 1, initial speed 1.
- **Scale:** mapSize 255 with 50,000 iterations by default. The README shows a result after 70k iterations.

— [SebLague/Hydraulic-Erosion](https://github.com/SebLague/Hydraulic-Erosion)

**Azgaar's Fantasy Map Generator**
- **Heightmap templates** are ordered actions on a cell graph:
  - Hill, Pit, Range, Trough, Strait.
  - Mask (lowers edges or centre), Invert, Add, Multiply, Smooth (neighbour average).
  - Each takes count n, height h, and x/y ranges in % of the map.
- **Height scale:** 0 to 100, where 20 = sea level and "land only" means h ≥ 20. Built-in templates include Volcano, High Island, Low Island, Continents, Archipelago, Atoll, Mediterranean, Peninsula, Pangea, Isthmus, Shattered and Old World.

— [Heightmap-template-editor.md](https://github.com/Azgaar/Fantasy-Map-Generator/blob/HEAD/docs/wiki/Heightmap-template-editor.md)
- **Drainage:** every land cell has a drain direction. Depressions water cannot leave are filled on finalization; with water erosion allowed, those deeper than the depression-depth threshold become lakes. — [Heightmap customization wiki](https://github.com/Azgaar/Fantasy-Map-Generator/wiki/Heightmap-customization)
- **Lake types** come from river flux versus evaporation (a simplified Penman formula):
  - Freshwater: has an outlet.
  - Salt: evaporation > flux.
  - Dry: no inlets.
  - Frozen: below 3 °C.

  — [v1.6.0 Rivers and Lakes Update](https://github.com/Azgaar/Fantasy-Map-Generator/blob/HEAD/docs/updates/v1.6.0/v1.6.0%20-%20Rivers%20and%20Lakes%20Update.md)

**Gaea and World Machine style workflows**
- Gaea's core loop is Create → Modify → Erode → Texture → Export.
- Hydraulic erosion runs through the Erosion node (full control) or the Wizard node (simplified). Thermal erosion is its companion, and the two are typically chained Thermal → Erosion/Wizard, with selective processing.
- One Gaea technique starts from an eroded mountain that has already been terraced, so the terraces act as obstacles that shape sediment.
- The "Convector" node is described as an exaggerated thermal erosion that makes strong slopes and terraces at once. This comes from a search summary of QuadSpinner pages and I did not open it.

— [Gaea docs: Erosion](https://docs.quadspinner.com/Guide/Using-Gaea/Erosion.html); [Gaea Technique: Shattered Slope](https://medium.com/quadspinner/gaea-technique-shattered-slope-5fa71f1812e1); [Gaea Simulations](https://quadspinner.com/Gaea/Simulations)

### Inferences
- **What each game's distinctive look comes from:**
  - Minecraft: spline-remapped 2D climate noises plus 3D density, so cliffs and overhangs are possible.
  - Valheim: distance-gated biomes plus per-biome height formulas.
  - Vintage Story: per-landform density-vs-height curves.
  - DF: fields plus fake-river erosion.
  - RimWorld: threshold mountains plus edge mountain plus one warped river.
  - Stonehearth: quantized steps plus cliff "outcroppings" (see section 4).
- **Playability guarantees are always explicit post-rules, not emergent:**
  - Valheim: 1,000 m peak suppression, Meadows within 5,000 m.
  - RimWorld: the river passability loop, and edge mountains kept off the coast side.
  - DF and Azgaar: world rejection, and the "≥ 200 land cells" check.
  - Stonehearth: plains percentile and water only on flat cells.

  Our generator should do the same: generate, measure (flat-area fraction, reachability, water accessibility), then fix or reroll.
- **Minecraft rivers sit where |weirdness| ≈ 0** (PV = −1 at weirdness 0). Rivers are therefore zero-crossings of a noise field, which makes long, continuous, non-hydrological channels. It is cheap and Burst-friendly, but rivers do not run downhill to the sea. mapgen4's priority flood gives true drainage at the cost of a global pass. On a finite 1024² world the global pass is affordable at the coarse scale (section 3).
- **RimWorld's river** is the simplest transferable model: one warped line, a width band, a deep core decided by noise, then a reachability-based shallowing fix. It ignores elevation, which is acceptable in a flat-ish colony map but wrong with Stonehearth-style terraces. There the river must follow one step level or cut through steps with waterfalls.
- **Timberborn's mod** learned the hard way that water sources at map edges drain away, so sources must be sealed or sit in basins. This matters if we simulate water.

### Gaps
- Dwarf Fortress parameter names and defaults could not be retrieved (DF wiki 429). Tarn Adams' Game AI Pro chapter is paywalled.
- The Minecraft final_density composition (sloped_cheese, offset/factor/jaggedness, cave combination, the top and bottom "slide") and the historic 4x8-block noise cell size are not confirmed by the pages fetched. My recollection is size_horizontal 1 → 4 blocks and size_vertical 2 → 8 blocks with trilinear interpolation, but I did not verify it.
- No developer source for Valheim; only reverse-engineering sites, whose details may differ. Exact base-height formulas were not obtained.
- Going Medieval, Songs of Syx and Manor Lords have no detailed technical write-ups available; the itch.io and ModDB pages returned 403. Timberborn: no official generator found.
- Vintage Story: geologic-province fields (e.g. strata thickness) and any river system were not documented on the pages fetched.

---

## 2. Techniques that produce "natural but buildable" terrain

### Takeaway
The proven recipe in the references is:
1. Shape a low-frequency "macro" height with curves or splines (Minecraft offset/factor, Red Blob pow redistribution, the archipelago exponent remap).
2. Organize land into discrete levels: quantization into steps (Stonehearth), Y-threshold curves (VS), or terraces (round(e·n)/n).
3. Make the step outlines organic with low-amplitude noise or domain warp (iq warp, RimWorld Displace, mapgen4 noisy coastlines, Stonehearth detailer).
4. Put mountains on a separate, sharper distance-based or ridged field mixed by a weight (mapgen4 e², Red Blob ridged).
5. Constrain water to flat or low areas, or compute it with a drainage pass.

Erosion simulation (Lague, Gaea) is optional polish. If used, run it before quantization, so the terraces inherit eroded outlines; Gaea even uses terraces as erosion obstacles.

### Cited Findings
- **Terracing and quantization:**
  - Red Blob terraces: e = round(e·n)/n; smoother step functions give rounder or selective terraces. — [Red Blob](https://www.redblobgames.com/maps/terrain-from-noise/)
  - FastNoise2 ships a "Terrace" modifier, "Ridged" fractal and domain warp as SIMD nodes. — [FastNoise2 README](https://github.com/Auburn/FastNoise2)
- **Variable step heights:** Stonehearth uses different step sizes per terrain class.
  - Plains step 2.
  - Foothills step 5 × 2 steps.
  - Mountains step 20 × 6 steps in ACE Highlands.
  - The comment says step_size "for foothills and mountains this has to be multiple of 5".

  — [ACE highlands_generation_data.json](https://github.com/StonehearthACE-team/stonehearth_ace/blob/HEAD/data/biome/highlands_generation_data.json). A modded "mountain" biome uses foothills step 30 × 1 and mountains 20 × 4. — [additional_biomes mountain.json](https://github.com/greatcoltini/additional_biomes/blob/HEAD/data/biome/mountain.json)
- **Remapping before quantization** (Stonehearth Archipelago mod):
  - Everything ≤ plains max is flattened to the plains max.
  - Everything ≤ the foothills base is clamped to the foothills base.
  - Above that, values are remapped as foothills_base + (85 − foothills_base)·(v¹⁰ − fb¹⁰)/(85¹⁰ − fb¹⁰), then quantized.

  The result is mostly flat land with rare tall stacks. — [custom_micro_map_generator.lua](https://github.com/BrunoSupremo/archipelago_biome/blob/HEAD/services/server/world_generation/custom_micro_map_generator.lua)
- **Plateau and mesa shaping:**
  - Vintage Story's per-landform terrainYKeyPositions/Thresholds curve makes solidity a function of relative height, which yields mesas and overhangs. — [VS Modding:WorldGen Configuration](https://wiki.vintagestory.at/index.php/Modding:WorldGen_Configuration)
  - Minecraft uses offset and factor splines; erosion flattens. — [World generation](https://minecraft.wiki/w/World_generation)
- **Organic outlines:**
  - iq warp formulas. — [iq warp](https://iquilezles.org/articles/warp/)
  - RimWorld warps the river frame by Perlin(0.03, 3 octaves)·8 cells. — [RiverMaker.cs](https://github.com/kasirii/RimWorld1.5.4409Decompiled/blob/HEAD/Assembly-CSharp/RimWorld/RiverMaker.cs)
  - mapgen4 adds coast noise only near e ≈ 0 via the (1 − e⁴) factor. — [map.ts](https://github.com/redblobgames/mapgen4/blob/HEAD/map.ts)
  - The Stonehearth detailer applies noise per cliff edge. Layer count and depth are quantized to unit_length blocks, so the protrusions come in chunky, blocky groups (section 4). — [extra_map_options terrain_detailer.lua](https://github.com/BrunoSupremo/extra_map_options/blob/HEAD/services/server/world_generation/terrain_detailer.lua)
- **Ridged mountains:**
  - Red Blob ridge = 2·(0.5 − |0.5 − n|), with octaves multiplied by the lower ones. — [Red Blob](https://www.redblobgames.com/maps/terrain-from-noise/)
  - mapgen4 mountains come from a jittered BFS distance from peaks, mixed with hills by weight e². — [map.ts](https://github.com/redblobgames/mapgen4/blob/HEAD/map.ts)
- **Valley carving and rivers:**
  - Minecraft river biome in the PV "Valleys" band (|weirdness| ≈ 0). — [World generation](https://minecraft.wiki/w/World_generation)
  - DF fake rivers carve channels downhill. — [Game Developer Q&A](https://www.gamedeveloper.com/design/q-a-dissecting-the-development-of-i-dwarf-fortress-i-with-creator-tarn-adams)
  - mapgen4 priority-flood downslope tree. — [map.ts](https://github.com/redblobgames/mapgen4/blob/HEAD/map.ts)
  - Valheim lays rivers out first, on a cheap height approximation. — [ValheimBakaLoader wiki](https://github-wiki-see.page/m/RyanDMcAfee/ValheimBakaLoader/wiki/How-the-map-is-drawn)
- **Keeping water on flat, buildable land** (Stonehearth landscaper.mark_water_bodies):
  1. A modifier map is 0 where the cell is flat (same elevation within radius 1) and −range elsewhere.
  2. It is smoothed with filter_2D_0125 for 10 passes, which pushes water away from step boundaries and cliffs.
  3. Simplex noise with a per-terrain mean (e.g. plains 10, foothills/mountains −100, so no lakes on hills) is added. Cells > 0 become water.
  4. Cleanup: remove "juts", remove ponds, fix tile-aligned boundaries.
  5. Cells whose four neighbours are water become deep.

  — [archipelago custom_landscaper.lua](https://github.com/BrunoSupremo/archipelago_biome/blob/HEAD/services/server/world_generation/custom_landscaper.lua); [ACE highlands JSON water block](https://github.com/StonehearthACE-team/stonehearth_ace/blob/HEAD/data/biome/highlands_generation_data.json)
- **Rivers on stepped terrain** (Stonehearth mod extra_map_options):
  - Rivers exist only inside regions of a single elevation level, away from the map border and from level changes (a border band of `radius`).
  - Each region is flood-filled. A double BFS finds its two farthest points.
  - A* between them uses random per-cell noise costs to avoid straight lines. Width is shallow 1 cell, or deep plus shallow neighbours when radius = 2.

  — [extra_map_options landscaper.lua](https://github.com/BrunoSupremo/extra_map_options/blob/HEAD/services/server/world_generation/landscaper.lua)
- **Erosion settings that are known to work:** Lague droplets (see above) and Gaea's Thermal → Hydraulic chain. Terraces before erosion act as sediment obstacles. — [SebLague/Hydraulic-Erosion](https://github.com/SebLague/Hydraulic-Erosion); [Gaea Erosion docs](https://docs.quadspinner.com/Guide/Using-Gaea/Erosion.html)

### Inferences
- **A "natural but buildable" stack for our game**, combining the above:
  1. Coarse continental, erosion and PV-like fields with splines, giving height in "levels".
  2. Optional coarse erosion or drainage.
  3. Quantize to step heights, using small steps (1–2 blocks) on plains, 5 on foothills, larger on mountains, as Stonehearth does.
  4. Warp the step outlines (iq warp at 1–2 frequencies) and add outcropping detail on cliff faces only.
  5. Water and rivers only on flat single-level regions, or cut through levels with explicit waterfalls.
  6. A post-pass guaranteeing a minimum flat-area fraction and reachability (RimWorld or Valheim style).
- **Distance-to-river valley carving** is not in the sourced code. It is a natural extension: compute a distance field from river cells on the coarse map, lower and flatten the terrain as f(distance), then re-quantize. The banks become 1–2 level floodplains, which is buildable.
- **Smoothing then quantizing** (Stonehearth's filter_2D_0125 ×10 followed by the quantizer) is how Stonehearth gets broad, clean steps without noisy single-block ledges. Our coarse map should be low-pass filtered before quantization for the same reason.

### Gaps
- I found no source describing a "smoothstep terrace" with variable step heights inside one class, or valley flattening by distance-to-river, in a shipped colony game. These are inferences.

---

## 3. What runs fast enough for a 1024×1024 block world in seconds (Unity Burst), and how to structure a two-scale generator

### Takeaway
Per-column noise at full resolution is cheap: about 1M columns × ~6–8 octaves is tens of millions of samples, which fits in tens to a few hundred ms. The expensive global algorithms (drainage, priority flood, droplet erosion, BFS distance fields, region flood fills, A* rivers) should run on a coarse map, for example 128×128 cells of 8 blocks, where they are trivial. Every shipped game in this survey is two-scale:
- Stonehearth: 32-block macro blocks, then 16-block feature cells, then per-tile voxels.
- Minecraft: 2D climate noise, then interpolated 3D density cells.
- RimWorld: world tile, then map.
- Songs of Syx: 3×3 world tiles, then city map.
- Valheim: cheap height for rivers, then real height.

### Cited Findings
- **Noise throughput, from FastNoise Lite's README** (C++, single thread, Intel 7820X @ 4.9 GHz, million 3D points per second):

  | Library | Value | Perlin | OpenSimplex | Cellular |
  |---|---|---|---|---|
  | FastNoise Lite | 64.1 | 47.9 | 36.8 | 12.5 |
  | FastNoise2 (AVX2, SIMD) | 494 | 261 | 268 | 52.4 |

  — [FastNoiseLite README](https://github.com/Auburn/FastNoiseLite). FastNoise2 keeps fused node graphs (add, blend, terrace, domain warp, ridged) in SIMD registers to avoid memory passes. — [FastNoise2 README](https://github.com/Auburn/FastNoise2)
- **Stonehearth's two-scale layout** (world_generation_service.set_blueprint and _generate_tile_internal, as overridden by extra_map_options):
  - micro_maps (surface and underground) "are at macro_block_size resolution (32x32)" and overlap between tiles.
  - elevation, feature, habitat and sky maps "are at feature_size resolution (16x16)".
  - The full maps are generated once for the whole blueprint, then sharded per tile.
  - Each tile is generated later with a deterministic per-tile seed: high-res heightmap from the micro map → underground heightmap → region3 → water → flora → scenarios.

  — [extra_map_options world_generation_service.lua](https://github.com/BrunoSupremo/extra_map_options/blob/HEAD/services/server/world_generation/world_generation_service.lua)
- **Coarse noise map size:** size_x·macro_blocks_per_tile + 1, with the +1 a "half macro_block margin on each edge". — [extra_map_options micro_map_generator.lua](https://github.com/BrunoSupremo/extra_map_options/blob/HEAD/services/server/world_generation/micro_map_generator.lua)
- **Minecraft** interpolates density over coarse cells; the `interpolated` density function now carries that role. Biome climate parameters other than depth are 2D. — [Noise settings](https://minecraft.wiki/w/Noise_settings); [World generation](https://minecraft.wiki/w/World_generation)
- **Valheim** uses a cheap height approximation for the river and stream pass and the real formula for ground height. — [ValheimBakaLoader wiki](https://github-wiki-see.page/m/RyanDMcAfee/ValheimBakaLoader/wiki/How-the-map-is-drawn)
- **RimWorld:** the world tile's hilliness scales map elevation (0.8–1.2). The world-tile river link gives the river angle, and the coast direction decides where the edge mountain cannot go. — [GenStep_ElevationFertility.cs](https://github.com/kasirii/RimWorld1.5.4409Decompiled/blob/HEAD/Assembly-CSharp/RimWorld/GenStep_ElevationFertility.cs); [GenStep_Terrain.cs](https://github.com/kasirii/RimWorld1.5.4409Decompiled/blob/HEAD/Assembly-CSharp/RimWorld/GenStep_Terrain.cs)
- **Songs of Syx:** each city map is generated from a 3×3 chunk of world-map tiles. — [Songs of Syx devlog](https://songsofsyx.itch.io/songs-of-syx/devlog/102137/technology-awe-and-localization)
- **mapgen4 speed:** the author had to multithread it to keep it paintable. Its mountain distance uses BFS rather than Dijkstra, "simple and fast". — [mapgen4](https://www.redblobgames.com/maps/mapgen4/); [map.ts](https://github.com/redblobgames/mapgen4/blob/HEAD/map.ts)
- **Lague's erosion scale:** 50,000 droplets × up to 30 steps on a 255² map by default, with a GPU compute version included. — [SebLague/Hydraulic-Erosion](https://github.com/SebLague/Hydraulic-Erosion)

### Inferences
- **Back-of-envelope cost** for 1024² = 1,048,576 columns, using the 3D FastNoise Lite figures as a pessimistic proxy (2D noise is faster):

  | Workload | Samples | Scalar, 1 thread | SIMD (FastNoise2-class) | Burst, 8 cores |
  |---|---|---|---|---|
  | 6-octave fbm | ≈ 6.3M | ≈ 0.13–0.17 s | ≈ 25 ms | ≈ 20–40 ms (scalar) |
  | Plus one iq warp level (2 extra fbm per sample) | ≈ 3× | ≈ 0.5 s | — | ≈ 60–120 ms |

  The Burst column assumes Unity.Mathematics noise or a port is near FastNoise Lite scalar speed and scales across 8 cores; that is an inference. A 3D density pass over every voxel is much heavier: 1024² × 64–128 Y × octaves ≈ 0.4–1 billion samples. Avoid it, or evaluate density on coarse cells (e.g. 4×4×4 or 4×8×4) and trilinearly interpolate, as Minecraft does. A heightmap plus a few 3D features (overhangs on cliff faces only) is much cheaper.
- **Coarse map of 128×128 cells** (8-block cells), 16,384 cells:
  - Priority-flood drainage, flow accumulation, BFS distance fields, region flood fills and A* rivers are microseconds to a few ms each, even single-threaded.
  - Droplet erosion at Lague's scale (about 50k × 30 = 1.5M steps) is roughly tens of ms in Burst.
  - So all global hydrology and erosion belongs here.
- **Suggested two-scale structure, mirroring Stonehearth and Minecraft:**
  1. **Coarse pass**, 128² or 256² cells, single job or a few jobs:
     - Continental, erosion and PV-like fields.
     - Splines to a target level.
     - Low-pass filter, then quantize into levels (plains, foothills, mountains classes with different step sizes).
     - Classify plains, foothills and mountains, and enforce the plains fraction (Stonehearth's `_match_plains_percentile`).
     - Lakes on flat cells (Stonehearth modifier map); rivers by priority flood or by A* inside a single level.
     - Stamp valley shapes; underground rock-level map.
     - Validation and reroll: reachability, flat area, water access.
  2. **Fine pass**, per 32×32 or 64×64 chunk in IJobParallelFor:
     - Bilinear or bicubic upsample of the level map.
     - Domain-warp the cell boundaries so cliffs follow organic outlines.
     - Cliff detailing only near level transitions (Stonehearth depth/height/inset functions).
     - Strata and material layers by height.
     - Water fill from the coarse water map.
     - Flora by Poisson or jittered grid with gaussian density per level and distance to water.

  Make the coarse map overlap by half a cell, like Stonehearth's +1 margin, so chunk borders match.

### Gaps
- No measured Unity Burst timings for these exact workloads were found. The numbers above are extrapolations from FastNoise Lite's C++ benchmarks.
- The Stonehearth tile size (commonly 256 blocks) and the C++ `generate_tile` internals were not retrievable. The vanilla terrain_generator.lua was not found in any public repo.

---

## 4. The Stonehearth terrain generator in detail (art-style and gameplay reference)

### Takeaway
Stonehearth's look comes from a deliberately simple pipeline:
1. One low-octave simplex height on a coarse grid of 32-block "macro blocks".
2. A shift so that a set percentage of the map is plains.
3. Quantization into three terrain classes with class-specific step sizes. Plains steps are small, foothills 5-block steps, mountains about 20-block steps.
4. Small plains "valleys" stamped from shapes.
5. A separate underground rock map kept one mountain step under the surface.
6. Per-tile high-resolution rendering, where a "terrain detailer" adds chunky, noise-quantized outcroppings to step edges. Setting layer_count 0 makes the cliffs flat.

Lakes are simplex blobs allowed only on flat plains cells, pushed away from step boundaries by a smoothed mask. Vanilla has no rivers; mods add them with A* inside a single elevation level. Heights are built on a 5-block grid (height_base 36 = 1 + multiple of 5) so hearthlings always have a floor plus 4 blocks of headroom.

### Cited Findings
- **Where the code lives:** generation is orchestrated by `stonehearth/services/server/world_generation/world_generation_service.lua` and the other files in that directory, but "the actual work is done from the C++ side". It is triggered from game_creation_service once biome and seed are known. A hydrology service handles water behaviour at runtime. The default generation is simplex-noise based, and mods (Archipelago, Sky Lands, Rivers) override the Lua. — [Stonehearth modding guide: Biomes](https://stonehearth.github.io/modding_guide/modding_guide/intermediate/biomes/index.html)
- **Biome generation JSON keys:**
  - `terrain.noise_map_settings` (simplex parameters).
  - `plains_percentage`: "Too many foothill steps can cover the plains".
  - `height_base: 36`, which "must be 1 plus a multiple of five: 1 block for bedrock, then five-block increments so hearthlings have a floor and four blocks of headroom".
  - `plains`, `foothills`, `mountains`: layer counts and heights. Editing plains values "can easily cause errors".
  - `terrain_detailer`: outcroppings; `layer_count` 0 makes step sides flat.
  - `landscape`: placement table by tile (a 16×16×16 chunk, visible with F1); trees with sizes, weights per elevation step and noise; berries; scattered plants and boulders; water (`deep`/`shallow` depth; `water_height_delta`, default 1.5 blocks below the surface).
  - Some errors only appear with certain seeds.

  — [modding guide](https://stonehearth.github.io/modding_guide/modding_guide/intermediate/biomes/index.html)
- **Concrete values** (ACE Highlands biome; "Def" comments mark the vanilla defaults the ACE authors note):
  - noise_map_settings: octaves 1, persistence_ratio 0.6, bandlimit 4, aspect_ratio 0.6. aspect_ratio > 1 "stretches the terrain vertically to allow for long mountain ridges"; the default is 1.
  - plains_percentage 60; height_base 36.
  - plains: step_size 2, valley_count 1, step_count 2.
  - foothills: step_size 5, step_count 2 ("Def 2").
  - mountains: step_size 20, step_count 6 ("This is the number of steps (minus 1) that is a mountain height. Def 7").
  - Rule: "step_size ... for foothills and mountains this has to be multiple of 5".

  — [ACE highlands_generation_data.json](https://github.com/StonehearthACE-team/stonehearth_ace/blob/HEAD/data/biome/highlands_generation_data.json)
  - Other biome mods vary the noise: octaves 4, persistence 0.015, bandlimit 3.5, aspect 2 (Ascendancy Plus temperate); octaves 4, persistence 0.01, bandlimit 4, aspect 4.5 (a "mountain" biome). — [ascendancy_plus temperate_plus_generation_data.json](https://github.com/DaniAngione/ascendancy_plus/blob/HEAD/data/biome/temperate_plus_generation_data.json); [additional_biomes mountain.json](https://github.com/greatcoltini/additional_biomes/blob/HEAD/data/biome/mountain.json)
- **Terrain detailer values** (ACE Highlands) — [ACE highlands JSON](https://github.com/StonehearthACE-team/stonehearth_ace/blob/HEAD/data/biome/highlands_generation_data.json):

  | Class | depth_function | height_function |
  |---|---|---|
  | Mountains | octaves 4, persistence 0.05, amplitude 2, layer_thickness 4, layer_count 4, unit_length 12 (comment: "Def 12") | octaves 4, persistence 0.1, amplitude 2.5, layer_thickness 8, unit_length 2 (comment: "Def 16") |
  | Foothills | layer_thickness 3, layer_count 6, unit_length 6 | layer_thickness 1, unit_length 24 |
  | Plains | 1/1/8 | 1/8 |

  For mountains, the depth function sets "how many adjacent blocks have the same depth"; low values give single-brick-wide outcroppings.
- **Detailer algorithm** (vanilla `_initialize_detailer` as overridden by extra_map_options). Each function is simplex noise sampled at coordinates snapped to a unit_length grid, which makes blocky, coherent clumps:
  - **depth_fn:** the number of protruding layers. Mean 0.5·layer_count, range amplitude·layer_count, rounded and clamped to 1..layer_count.
  - **height_fn:** the height offset from the step top. Mean 0.5·step_size, range amplitude·step_size, snapped to layer_thickness multiples, clamped to 0..step_size.
  - **inset_fn:** hard-coded (bandlimit 4, mean 1.5, range 5, unit 4, 3 octaves, persistence 0.02), at least 1. It insets layers 2 and up relative to the previous layer, so ledges step back like a staircase.

  — [extra_map_options terrain_detailer.lua](https://github.com/BrunoSupremo/extra_map_options/blob/HEAD/services/server/world_generation/terrain_detailer.lua)
- **Coarse height (micro map):**
  - `generate_noise_map` fills an Array2D of (tiles × macro_blocks_per_tile + 1) with `SimplexNoise.proportional_simplex_noise(octaves, persistence, bandlimit, mean = mountains.height_base, range = (mountains.height_max − mean)·2, aspect_ratio, seed, x, y)`.
  - `_match_plains_percentile` shifts all heights so that the plains_percentage percentile lines up with a reference height (foothills.height_max in this mod's version).
  - `_add_plains_valleys`:
    1. Mark plains cells at plains max height (boundary −10, non-plains −100).
    2. Smooth with `FilterFns.filter_2D_0125` (10 passes).
    3. Collect positive sites.
    4. Stamp valley shapes from `_valley_shapes` at num_sites × 0.015 random sites that pass `_is_high_plains`.

  — [extra_map_options micro_map_generator.lua](https://github.com/BrunoSupremo/extra_map_options/blob/HEAD/services/server/world_generation/micro_map_generator.lua)
- **Quantization:** `_quantize` uses `biome:get_quantizer()`. The Archipelago override shows that values ≤ plains.height_max snap to the plains height, values ≤ foothills.height_base snap to the foothills base, and the rest are remapped and quantized. — [archipelago custom_micro_map_generator.lua](https://github.com/BrunoSupremo/archipelago_biome/blob/HEAD/services/server/world_generation/custom_micro_map_generator.lua)
- **Underground rock map** (`generate_underground_micro_map`):
  - Rock = surface height where the surface is mountain, else max(surface − 2·mountain_step, rock_line).
  - Smoothed with filter_2D_0125 ×10, then quantized with `get_mountains_quantizer()`.
  - Then: "make sure the sides of the rock faces stay beneath the surface ... we don't want a drop in an adjacent foothills block to expose the rock", which subtracts one more mountain step if needed. A minimum rock layer is kept.

  — [extra_map_options micro_map_generator.lua](https://github.com/BrunoSupremo/extra_map_options/blob/HEAD/services/server/world_generation/micro_map_generator.lua)
- **Whole-map passes, in order** (`set_blueprint`):
  1. micro map and elevation map
  2. underground micro and elevation maps
  3. feature map, filled by the landscaper: water bodies, then (mod) rivers, then trees, then berry bushes, then plants, then boulders
  4. habitat map derived from elevation and features
  5. sharding: micro maps at 32×32 macro-block resolution, the rest at 16×16 feature resolution
  6. origin at the blueprint centre
  7. overview (embark) map

  — [extra_map_options world_generation_service.lua](https://github.com/BrunoSupremo/extra_map_options/blob/HEAD/services/server/world_generation/world_generation_service.lua)
- **Per tile** (`_generate_tile_internal`):
  1. Deterministic tile seed from (i, j).
  2. `terrain_generator:generate_tile(i, j, micro_map)` gives the high-res heightmap. This is where upsampling and the detailer apply, in the C++ and Lua not available here.
  3. `generate_underground_tile`.
  4. Render the heightmap to a Region3.
  5. Place water bodies, add the region to terrain, place flora, place scenarios.

  Known weakness, from a code comment: "INCONSISTENCY: Ore veins extend across tiles that are already generated, but are truncated across tiles that have yet to be generated." — [extra_map_options world_generation_service.lua](https://github.com/BrunoSupremo/extra_map_options/blob/HEAD/services/server/world_generation/world_generation_service.lua)
- **Rendering columns to voxels** (`height_map_renderer`, Archipelago override of the vanilla methods):
  - Plains = soil strata alternating soil_light/soil_dark every 2 blocks (STRATA_HEIGHT 2, NUM_STRATA 2), with one top block of grass, dirt or sand.
  - Foothills = the same strata with a `grass_hills` top.
  - Mountains = stacked rock layers (rock_layer_1..8, each with a max_height). The mod adds a grass cap only between heights 55 and 75.
  - A bedrock region is added at the bottom (`_get_bedrock_region(height_map, 4)`).
  - Palettes per season colour each layer, e.g. grass #8db389 and rock_layer_1 #b6bdb6 in Highlands spring.
  - "Ring tesselation" bands recolour step edges: grass_edge_1 3 wide and grass_edge_2 6 wide, dirt_edge_1 6 wide.

  — [archipelago custom_height_map_renderer.lua](https://github.com/BrunoSupremo/archipelago_biome/blob/HEAD/services/server/world_generation/custom_height_map_renderer.lua); [extra_map_options height_map_renderer.lua](https://github.com/BrunoSupremo/extra_map_options/blob/HEAD/services/server/world_generation/height_map_renderer.lua); [ACE highlands JSON](https://github.com/StonehearthACE-team/stonehearth_ace/blob/HEAD/data/biome/highlands_generation_data.json)
- **Water:**
  - `mark_water_bodies` keeps lakes on flat cells and away from step boundaries (section 2).
  - Highlands settings: shallow depth 5 and deep 10 ("Def 10"); water_height_delta 0.7; noise octaves 3, persistence 1, bandlimit 64, range 100; mean by class plains 10, foothills −100, mountains −100 (vanilla default noted as −18).
  - "Placement of water bodies occur at positive samples."

  — [ACE highlands JSON](https://github.com/StonehearthACE-team/stonehearth_ace/blob/HEAD/data/biome/highlands_generation_data.json); [archipelago custom_landscaper.lua](https://github.com/BrunoSupremo/archipelago_biome/blob/HEAD/services/server/world_generation/custom_landscaper.lua)
- **Trees:** placed with a "gaussian function" per terrain class and level. Plains level 1 has density 0.8, mean −20, std_dev 15; foothills 0.2; mountains 0.06–0.1. A mean_offset of +100 near water and −6 at boundaries makes forests ring lakes. — [ACE highlands JSON](https://github.com/StonehearthACE-team/stonehearth_ace/blob/HEAD/data/biome/highlands_generation_data.json)
- **Rivers (mod only):** generated inside single-elevation regions away from borders. The farthest pair of points is found by double BFS, and A* with random cell noise makes the river meander. — [extra_map_options landscaper.lua](https://github.com/BrunoSupremo/extra_map_options/blob/HEAD/services/server/world_generation/landscaper.lua)

### Inferences
- **The "flat steps plus chunky cliffs" look** comes from two separations. Macro shape (32-block cells, 1–4 octaves, heavily smoothed, quantized to 5- or 20-block steps) is kept apart from cliff-face detail (noise on a 2–24-block snapped grid, applied only to step edges). That is why plateaus read as perfectly flat and buildable while the cliffs look carved. Our generator should keep the same separation; the user's memory notes confirm this direction ("patamares + paredões; meio termo rejeitado").
- **Scale translation:** Stonehearth's 5-block increments assume floor + 4 headroom for roughly 3-block-tall hearthlings. With the project's scale (villager 3 blocks tall, climbs 2), use a step module of 5 for foothills and multiples of 5 for mountains. Plains get 1–2 block micro-steps, which villagers can climb, or ramps, so plains stay walkable while foothill and mountain steps become real cliffs needing stairs or ramps.
- **Coarse-grid mapping:** the 32-block macro-block grid maps naturally onto a 1024-block world as 32×32 macro cells, or 128×128 with 8-block cells for finer outlines. The 16-block feature grid maps to 64×64 cells for lakes, forests and flora noise. Lakes as feature-cell blobs (16×16) explain Stonehearth's blocky lake outlines and the cleanup passes it needs (`_remove_juts`, `_fix_tile_aligned_water_boundaries`).
- **Underground rock map:** keeping a separate map one step below the surface is a cheap way to make mining reveal rock under foothills without exposing rock on foothill cliff faces. It is directly transferable to our strata system.

### Gaps
- I could not find the vanilla `terrain_generator.lua` or `generate_tile` (C++) internals, the exact upsampling (blur, wavelet?) from 32-block macro blocks to 1-block heights, the vanilla temperate values (only "Def" comments in ACE), the tile size, or `_valley_shapes`. Stonehearth is not installed locally, and no public repo hosts the extracted stonehearth.smod. Owning the game would allow reading `mods/stonehearth.smod` (a zip) directly.
- No Radiant dev blog or stream transcript about terrain generation was found through search.
- The mod files are overrides of vanilla functions. Their structure mirrors vanilla, but specific lines (e.g. the plains-percentile reference height, the exponent remap) may differ from vanilla.
