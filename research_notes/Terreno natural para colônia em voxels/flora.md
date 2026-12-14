# Ecologically plausible vegetation placement for a procedural voxel colony world (flora)

Scope: how to place forests, groves, single trees, shrubs, grass, flowers, reeds and wild crop-like plants so a generated landscape reads as a believable ecosystem and looks good. Target: Stonehearth-like voxel colony builder, finite 512-1024 block world, flat terraces separated by cliffs, temperate/cold/desert biomes, rivers and lakes; everything must be deterministic per-cell rules runnable in Burst jobs.

Note on sourcing: every bullet under "Cited Findings" has a URL I fetched or a search result I read. Everything under "Inferences" is my own synthesis or design proposal for this game, built from the cited material. Numbers in Inferences (radii, widths, thresholds) are starting values to tune, not sourced facts.

---

## 1. Biome selection: Whittaker (temperature x precipitation), altitude, moisture from water distance and rain shadow; how games compute these fields

### Takeaway
Games reduce biome choice to a lookup over two to six smooth scalar fields (elevation/temperature and moisture in Red Blob; temperature, humidity, continentalness, erosion, weirdness, depth in Minecraft 1.18), with moisture either from noise, from distance to rivers (mapgen2), or from a cheap one-pass wind sweep where mountains cap humidity and the excess rains out (mapgen4). For a finite 512-1024 block world, a deterministic wind sweep plus a distance-to-water term plus a terrace-height lapse term is affordable and gives rain shadows and green river corridors for free.

### Cited Findings
**Red Blob Games, "Making maps with noise" (biome lookup, elevation, moisture)**
- Two-noise biome lookup, elevation e and moisture m in [0,1]: e < 0.1 OCEAN; e < 0.12 BEACH; e > 0.8: m < 0.1 SCORCHED, < 0.2 BARE, < 0.5 TUNDRA, else SNOW; e > 0.6: m < 0.33 TEMPERATE_DESERT, < 0.66 SHRUBLAND, else TAIGA; e > 0.3: m < 0.16 TEMPERATE_DESERT, < 0.50 GRASSLAND, < 0.83 TEMPERATE_DECIDUOUS_FOREST, else TEMPERATE_RAIN_FOREST; otherwise m < 0.16 SUBTROPICAL_DESERT, < 0.33 GRASSLAND, < 0.66 TROPICAL_SEASONAL_FOREST, else TROPICAL_RAIN_FOREST. The author says the numbers must be tuned per project and noise library. — [Red Blob Games: Terrain from noise](https://www.redblobgames.com/maps/terrain-from-noise/)
- The scheme is based on Whittaker's diagram (average temperature x average rainfall); the triangular diagram is stretched into a square by using moisture "relative to the maximum" rather than absolute rainfall, which suits lookup tables / GPU textures. In that section temperature is derived from elevation alone. — [Red Blob Games: Terrain from noise](https://www.redblobgames.com/maps/terrain-from-noise/)
- Moisture is a second noise field built like elevation but with a different seed (same seed makes both identical; without seeding, offset e.g. `noise2D(nx + 1000, ny)`). — [Red Blob Games: Terrain from noise](https://www.redblobgames.com/maps/terrain-from-noise/)
- Latitude/temperature hack: `equivalent_elevation = 10*e*e + poles + (equator-poles) * sin(PI * (y / height))`, used instead of e when picking biomes; the author says "I don't think this is the best approach." — [Red Blob Games: Terrain from noise](https://www.redblobgames.com/maps/terrain-from-noise/)
- Octaves: `e = 1*noise(1*nx,1*ny) + 0.5*noise(2*nx,2*ny) + 0.25*noise(4*nx,4*ny)`, normalized by the sum of amplitudes; redistribution `Math.pow(e, exponent)` (optionally `pow(e*fudge, exponent)`, fudge ~1.2). — [Red Blob Games: Terrain from noise](https://www.redblobgames.com/maps/terrain-from-noise/)

**Red Blob Games, mapgen4 rainfall (rain shadow)**
- Regions are sorted along the wind direction and visited in order (for angle θ, sort by `cos(θ)*x + sin(θ)*y`); each region pulls moisture from its upwind neighbors. Per-region rules: wind copies moisture from neighbors; evaporation increases moisture "by some amount"; mountains limit moisture to `1-elevation`; "any moisture reduced by mountains falls as rain" (orographic precipitation); regular precipitation: "some fraction of moisture falls as rain; I assume it all evaporates again so I don't reduce moisture." No constants are published. — [simblob: mapgen4 rainfall](https://simblob.blogspot.com/2018/09/mapgen4-rainfall.html)
- The earlier mapgen2 based biomes on "distance to the rivers", which meant a river could never run through a desert; mapgen4 instead makes river flow depend on rainfall, so rain can fall in a wet place and feed a river through a dry one. Known artifact: moisture leaking through a mountain pass creates "a path of green in the middle of desert." — [simblob: mapgen4 rainfall](https://simblob.blogspot.com/2018/09/mapgen4-rainfall.html)
- Mapgen4 output is drier east of a mountain range when wind blows west to east (rain shadow). — search summary of [Jay's Game Problog mirror](https://jaygameproblog.blogspot.com/2018/09/mapgen4-rainfall.html) and [mapgen4](https://redblobgames.com/maps/mapgen4)
- Red Blob's planet generator skipped atmospheric simulation for lack of time and "assigned random moisture to each continental plate, and used that to look up biomes." — [Red Blob: planet generation](https://www.redblobgames.com/x/1843-planet-generation/)

**Minecraft Java 1.18+ multi-noise biomes**
- Overworld biome depends on six parameters: temperature, humidity (vegetation), continentalness, erosion, weirdness (ridges), depth. Only depth depends on Y; the other five "are based only on horizontal coordinates." — [Minecraft Wiki: World generation](https://minecraft.wiki/w/World_generation)
- Temperature and humidity are each split into five levels (temperature level 0 = -1.0 to -0.45, level 4 = 0.55 to 1.0); temperature affects biome choice but not terrain shape. Erosion has seven levels (low erosion tends to give meadows and peaks). PV (peaks-and-valleys) = `1−|(3|weirdness|)−2|`. Depth ≈ 0 at the surface and increases by 1/128 per block down. — [Minecraft Wiki: World generation](https://minecraft.wiki/w/World_generation)
- Biome choice is nearest match in the 6D parameter space: "If the 6 parameters at a location fall outside all the defined biome intervals, the game uses the closest biome interval in the 6D space." — [Minecraft Wiki: World generation](https://minecraft.wiki/w/World_generation)

**Altitude: treeline as a temperature isotherm**
- The natural high-elevation tree limit corresponds to a growing season of at least ~90 days with mean air temperature 6.4 ± 0.7 °C, across five biomes (Körner & Paulsen). — [PMC: Körner treeline review](https://pmc.ncbi.nlm.nih.gov/articles/PMC3535059)
- TREELIM model (Paulsen & Körner 2014) best fit: daily threshold 0.9 °C, minimum season 94 days, minimum mean 6.4 °C; earlier 2004 estimate 6.7 ± 0.8 °C; a 2024 paper cites "c. 6 °C" growing-season isotherm as best global correlate. — [Springer: Paulsen & Körner 2014](https://link.springer.com/doi/10.1007/s00035-014-0124-0); [GMBA treeline definition](https://www.gmba.unibe.ch/services/tools/treeline_definition); [Springer 2024](https://link.springer.com/doi/10.1007/s10113-024-02259-8) (figures differ slightly between datasets)

**Stonehearth's own biome/terrain data (the visual reference for this game)**
- Stonehearth terrain has layered terrain types `"plains"`, `"foothills"`, `"mountains"` with heights in blocks, a `"plains_percentage"`, `"height_base": 36` (must be 1 + a multiple of 5), and simplex `"noise_map_settings"`. Terrain keys like `"plains_2"` = terrain type + step number. — [Stonehearth modding guide: Biomes](https://stonehearth.github.io/modding_guide/modding_guide/intermediate/biomes/index.html)
- Biomes are separate data files: `temperate_generation_data.json` (most commented), `desert_generation_data.json`, `arctic_generation_data.json`. — [Stonehearth modding guide: Plants and trees](https://stonehearth.github.io/modding_guide/modding_guide/basic/plants/index.html)

### Inferences
- **Recommended fields per column (x,z)**, all computed once per world in Burst, all deterministic from seed:
  1. `h` = terrace height (already exists). `step` = terrace index (Stonehearth keys vegetation weights by terrain type + step; do the same).
  2. `T` (temperature, 0..1) = `biomeBaseT − lapse * (h − waterLevel)/H + aspectT + 0.05*lowFreqNoise`. For a single-biome world the lapse term only needs to push the highest terraces past a "treeline" threshold; express it as a threshold on `T` (Körner: treeline is an isotherm, so it is a horizontal-ish line, not a slope-dependent one). Real atmospheric lapse is about 6.5 °C/km (standard value, not verified in this session), far too small for a 30-60 block relief, so the lapse here is an art parameter: e.g., treeline at the top 1-2 terraces in cold/mountain worlds only.
  3. `W` (wind moisture, 0..1) = mapgen4-style sweep: pick a prevailing wind axis per world (e.g., one of 4 or 8 directions); for axis-aligned wind every row is an independent IJob (`IJobParallelFor` over rows), walking cells in wind order: `m += evap(cell)` (large over water, small over land), `cap = 1 − e_norm(cell)`; `if m > cap { rain += m − cap; m = cap }`; `rain += k*m`. Use `rain` (smoothed with a small blur) as precipitation. This produces rain shadows behind tall terraces/mountain ridges and wet windward slopes with one O(N) pass.
  4. `Dw` = distance to nearest water (river/lake cell), via two-pass chamfer distance transform (row pass then column pass, both parallelizable) or jump flooding; also `Hw` = height above that water's surface (needed: riparian zonation is by distance AND elevation above water).
  5. `M` (soil moisture, 0..1) = `clamp(a*rain + b*exp(−Dw/λ)*[Hw ≤ 1 terrace] + aspectM + soilNoise)`. Keep the river term gated by Hw so a river at the bottom of a 10-block cliff does not water the terrace above (that is what makes terraces read as "dry bench vs. wet valley").
  6. Biome/vegetation-zone = 2D lookup `(T, M)` -> zone id via a small table (Whittaker-in-a-square, as Red Blob does), or nearest-point in (T, M, slope, Dw) space like Minecraft's 6D nearest match. Nearest-point lets you add zones without rewriting thresholds.
- Do not use mapgen2's pure distance-to-river moisture as the only moisture source: rivers through deserts (oasis/gallery-forest look) are desirable, and mapgen4's critique applies.
- Desert biome: base `rain` near 0, so vegetation exists only in the `exp(−Dw/λ)` corridor (gallery forest/oasis) — the most ecologically legible desert pattern.
- Cold biome: lower `biomeBaseT` so treeline threshold falls on middle terraces; above it, only krummholz/dwarf shrubs and tundra grass.

### Gaps
- Mapgen4 publishes no constants for evaporation, rain fraction, or the moisture-to-biome mapping (author: "How should I render a forest vs grassland vs desert? I don't know").
- Azgaar's Fantasy Map Generator biome/precipitation code was not reviewed (budget).
- Minecraft 1.18 per-biome parameter tables (exact intervals for forest/plains/meadow) were not extracted; the Features part of the wiki page was not read.

---

## 2. Real ecological patterns worth imitating

### Takeaway
The patterns that make vegetation read as "real" are gradients, not random scatter: (a) lateral zonation away from water (herbs/reeds at the waterline, willow/alder shrubs and trees on the active floodplain, drier-adapted trees on higher terraces); (b) layered forest edges (forest mantle of edge trees with one-sided long crowns, then a shrub belt, then a herbaceous fringe, then meadow); (c) treeline as a temperature line; (d) aspect contrasts (equator-facing slopes drier, grassier; pole-facing slopes cooler, moister, closed forest); (e) self-thinning and species segregation by moisture preference, which yields mono-dominant patches rather than salt-and-pepper mixing.

### Cited Findings
**Riparian zonation**
- Riparian zone sections "are largely differentiable based on [their] distance to and elevation from the water" (citing Auble 2005). — [UC Davis GEL136 report (Evans & Jordan)](https://cwseducation.ucdavis.edu/sites/g/files/dgvnsk9956/files/classes/files/GEL136_FinalPaper%20-%20Kim%20Evans%20Anina%20Jordan.pdf) (student paper; secondary)
- Sequence described in an Ohio study: herbaceous plants on the active-channel shelf, woody shrubs and mesic trees on the floodplain and transition slope, drier-adapted trees on the upland terrace. — search summary of [Ohio Journal of Science / core.ac.uk PDF](https://core.ac.uk/download/76312069.pdf)
- In the northeastern US, willow (Salix) and alder (Alnus) are typical riparian shrubs, with floodplain trees on higher ground. On the Queets River floodplain, willow and red alder colonize gravel bars, with stem density highest on the active floodplain and declining on younger and mature terraces. — search summaries of [USDA Forest Service treesearch 36183](https://research.fs.usda.gov/download/treesearch/36183.pdf) and [treesearch 27932](https://research.fs.usda.gov/download/treesearch/27932.pdf) (I read only search-result summaries, not the PDFs)
- Riparian tree density per meter of channel decreased with increasing channel gradient and curvature (Mendocino study); white alder bases occur at the active channel crest on straight reaches and bend inflections. — search summary of [USDA treesearch 27156](https://research.fs.usda.gov/download/treesearch/27156.pdf)
- Willow zonation in a southern California study was set at seedling recruitment by timing of seed release vs. water-level decline. — search summary (same result set) — [National Academies: Riparian Areas (2002)](https://www.nationalacademies.org/read/10327/chapter/4) was in the result set as the general reference

**Forest edges / ecotones**
- Swiss National Forest Inventory defines the shrub belt (Strauchgürtel) as the strip of woody plants between the forest mantle and the herbaceous fringe (woody plants ≤ 12 cm dbh, excluding dwarf shrubs); its width is a field measurement with a code for "no shrub belt". — [LFI (Swiss NFI) variable 1088](https://lfi.ch/api/data-catalog/var/1088)
- Forest mantle (Waldmantel) = the part of the edge consisting of single trees or graded rows of typical edge trees with one-sided, rather long crowns; recorded in four width classes. — [LFI variable 1287](https://www.lfi.ch/api/data-catalog/var/1287)
- European edge study names fringe, mantle and shrub layer as the vertical components of the edge; vertical complexity buffers atmospheric deposition; edges examined within 100 m. — [Meussen et al. 2020, Forest Ecology & Management](https://flore.unifi.it/bitstream/2158/1184882/1/Meussen%20et%20al.%20FORECO%202020.pdf)
- Distance of edge influence ("edge width") is hard to quantify (boreal study). — [Harper & Macdonald 2001, Ecology 82:649](https://era.library.ualberta.ca/files/765372626/Eco_82_2001_649.pdf)

**Aspect**
- Northern Hemisphere south-facing slopes, more open to sun and warm winds, are generally warmer and drier because of higher evapotranspiration; the contrast is strongest at ~30-55° latitude. — [Wikipedia: Aspect (geography)](https://en.wikipedia.org/wiki/Aspect_(geography))
- Cooler, moister north-facing slopes can carry closed mixed-hardwood or conifer forest with shade-tolerant wildflowers while adjacent south-facing slopes tend toward grasses (popular-science source). — [Sciencing: north vs south slopes](https://sciencing.com/differences-between-north-southfacing-slopes-8568075.html)
- USDA study: evergreen understory herbs occurred and reproduced less on south-facing than north-facing slopes. — [USDA treesearch 33840](https://research.fs.usda.gov/treesearch/33840) (search summary)
- Aspect significantly affected species diversity, composition and life forms of rangelands (Tajikistan 2021). — [CGIAR report](https://mel.cgiar.org/reporting/download/hash/9d863e3c8bd94818269d30f28cfb7aef) (search summary)

**Treeline** — see Section 1 (Körner 6.4 °C growing-season isotherm).

**Self-thinning, competition, segregation (from Deussen et al. 1998)**
- Self-thinning (Ricklefs): log average plant weight vs log density falls on a line of slope ≈ −3/2; below that curve plants grow without appreciable mortality, then crowding kills smaller individuals. Deussen's circle model starts with random circles with random radii; when two circles intersect, the smaller plant dies; plants reaching a limit size are "old" and die too. Their simulation began with 62,500 plants. — [Deussen et al. 1998, SIGGRAPH (PDF)](https://pharr.org/matt/assets/ecosys.pdf), Sec. 4.2, Fig. 4-5
- Multi-species model: each species has (i) new plants added per step, (ii) max size, (iii) average growth rate, (iv) probability of surviving domination by a stronger plant, (v) preference for wet or dry areas. Each plant has a vigor in [0,1], a randomized function of water concentration at its location and its wet/dry preference; competitive ability = vigor x relative size (actual/max). In an 8-species run, "a segregation of plants between the wet and dry areas has emerged." — [Deussen et al. 1998](https://pharr.org/matt/assets/ecosys.pdf), Sec. 4.2, Fig. 6
- The water field driving that segregation came from a simple rain simulation: water dropped on terrain, partly absorbed, rest flows downhill and is absorbed along the way. — [Deussen et al. 1998](https://pharr.org/matt/assets/ecosys.pdf), Sec. 3, Fig. 3
- EcoBrush separates root (soil-moisture) competition from canopy (sunlight) competition and models graded canopy density; distributions are indexed by temperature, rainfall, sunlight and slope. — [Gain et al. 2017, EcoBrush (CGF)](https://diglib.eg.org/items/70e40ede-02cf-4508-b502-46605624ae76/full)

### Inferences
- **Concrete zonation rules for this game (by `Dw` in blocks and `Hw` in terraces), temperate biome:**
  - Water cells, depth 1 at banks: reeds/cattails/rushes along the lake/river margin where depth ≤ 1 block and the bank cell is the same terrace (`Hw == 0`); lily pads on still water depth 1-2 blocks, only on lakes and slow river reaches (low flow), never on fast/steep river segments. (Deussen-style "preference for wet" species.)
  - `Dw` 1-3, `Hw == 0`: herb band (tall grass, sedges, meadowsweet-like flowers), sparse willow shrubs; bare gravel/sand bars on the inside of river bends get willow/alder saplings (Queets: pioneers on gravel bars).
  - `Dw` 2-8, `Hw == 0`: riparian woodland: willow and alder dominant, high stem density (density highest on active floodplain); trees lean/one-sided toward water if you have variants.
  - `Dw` 8-20 or `Hw == 1`: mesic broadleaf (oak/ash/maple-like) forest or meadow depending on forest mask.
  - Higher terraces, `M` low, rocky/thin soil (near cliff tops, high `step`): pines/juniper, sparser; on the top terraces of cold worlds, dwarf conifers then bare rock/tundra above the treeline threshold.
  - Birch-like pioneers: at forest edges, in clearings and on recently "disturbed" patches (low succession age). Species-to-niche mapping for birch/pine/oak is standard silvics knowledge that I did not verify with a source in this session; treat as design convention.
- **Riparian density should drop with river gradient**: use river segment slope (terrace drop count along the river) to scale riparian density down on steep reaches (Mendocino finding) — falls/rapids next to cliffs get rock and few trees, flat meanders get lush galleries.
- **Forest edge as a 3-band ecotone** computed from the forest mask `F` (Section 3): `F > 0.65` forest interior (tall trees, little understory except shade plants), `0.5 < F < 0.65` mantle (smaller/edge tree models, denser, more varied species, one-sided crowns if available), `0.38 < F < 0.5` shrub belt (bushes, berry shrubs, saplings), `0.3 < F < 0.38` herbaceous fringe (tall grass + flowers), `F < 0.3` meadow. In blocks, with a forest-mask noise wavelength of 64-128 blocks, these bands come out ~2-6 blocks wide each; vary band width with a secondary noise so some edges are abrupt (cliff/river-bounded) and others are soft.
- **Hard edges where ecology says so**: a cliff or river is a natural boundary; let forest stop abruptly at terrace edges or river banks (different moisture regime) instead of fading — that contrast is what makes terraces read clearly.
- **Aspect in a terrace world**: "slope" is mostly vertical cliff, so use the cliff face's facing direction to bias the strip of terrace *below* the cliff (shaded, cooler, moister on the pole-facing side: ferns/mosses/shade flowers, conifers; on the equator-facing foot: warmer, drier, flowers and grass, earlier snowmelt in cold biome). Compute as: for each cell, look `k` cells toward the sun direction; if a higher terrace is within `k`, the cell is "shaded" (cheap shadow test on the heightmap) -> `aspectT −= s`, `aspectM += s`.
- **Patch segregation over salt-and-pepper**: Deussen shows competition plus moisture preference produces segregated patches. Cheap emulation: dominant species chosen per low-frequency Voronoi cell (Section 3), weighted by species suitability at the cell's centroid, with 10-20 % admixture of the second-best species — produces groves of birch, stands of pine, oak woods.

### Gaps
- No source gave willow/alder distance bands in metres or forest-mantle/shrub-belt widths in metres (LFI class boundaries not retrieved); the band widths above are design values.
- I did not verify species-specific niche claims (birch as pioneer, pine on dry rocky soil, oak on loam) with primary sources this session.
- Succession timing (years per seral stage) not researched.

---

## 3. Placement algorithms: Poisson disc, clustered/inhomogeneous point processes, density x suitability, ecosystem simulation, competition/shade, cheap real-time approximations

### Takeaway
Production practice (Horizon Zero Dawn) and the research line (Deussen 1998 -> Hammes 2001 -> EcoBrush 2017) converge on the same two-step structure: (1) compute a per-species density field from world data (moisture, height, slope, distance to water, painted/noise masks), then (2) discretize it into points with a blue-noise process (halftoning/dithering, Poisson disc, jittered grid), processing big plants first and letting smaller layers avoid their footprints. The process must be deterministic and locally stable, which per-cell hashing over a jittered grid satisfies and suits Burst.

### Cited Findings
**Horizon Zero Dawn (Guerrilla, GDC 2017, Jaap van Muijden)**
- Pipeline: step 1 builds a density map from world data (single layer, scalable granularity, from mipmapped world data); step 2 "GENERATE" discretizes the density map with dithering and is responsible for collision. Each layer runs independently; a two-sided threshold test is applied to density values. Collisions between footprints are handled by read-back and dependencies between layers. Generate step per group: range test, threshold test, position generation, normal construction (one pattern per group, one sample per thread). Forest assets: "Scale to w = footprint". — search-result summary of [GDC2017 slides PDF](https://www.guerrilla-games.com/media/News/Files/GDC2017_VanMuijden_GPUBasedProceduralPlacementInHorizonZeroDawn.pdf) and [Guerrilla page](https://www.guerrilla-games.com/read/gpu-based-procedural-placement-in-horizon-zero-dawn) (the PDF itself timed out when fetched; details are from the search summary of slide text, which it described as fragmentary)
- Scale/goals: 500+ asset types, 100,000+ objects in scene, ~250 µs average GPU load; world data ~4 MB per km² (~32 bits per m²); system designed to be "data driven, deterministic and locally stable." — same sources as above
- Artists authored placement with production logic graphs (GDC 2020 follow-up talk). — [80.lv summary](https://80.lv/articles/real-time-procedural-placement-in-horizon-zero-dawn/)

**Deussen et al. 1998 (EcoSys)**
- Density-to-position: a gray-level density image per species is converted to plant positions with Floyd–Steinberg halftoning, "each black pixel describes the position of a plant"; an optional relaxation moves each plant toward the centre of mass of its Voronoi polygon (Lloyd), reducing variance of neighbour distances, which "sometimes produces visually pleasing effects." — [Deussen et al. 1998](https://pharr.org/matt/assets/ecosys.pdf), Sec. 4.1
- Plant parameters (age, vigor) are read from other raster images at the plant's position; interactions are emulated in raster space, e.g., the image of tree-crown projections is combined with user rasters "to decrease the density or vigor of plants growing underneath." — [Deussen et al. 1998](https://pharr.org/matt/assets/ecosys.pdf), Sec. 4.1
- Distribution can be hand-painted (garden/orchard/park), simulated (forests, meadows), or both; e.g., an orchard's trees placed explicitly with weeds simulated. — [Deussen et al. 1998](https://pharr.org/matt/assets/ecosys.pdf), Sec. 2
- Classification: space-occupancy (density) vs individual-based techniques; procedural density via cellular automata or reaction-diffusion; individual-based via point-pattern models or individual-based population models (Firbank & Watkinson circles). — [Deussen et al. 1998](https://pharr.org/matt/assets/ecosys.pdf), Sec. 4

**Hammes 2001**
- Applies ecosystem-modelling techniques to place plants automatically at runtime; algorithms chosen to be fast enough for real time, varied enough to look natural, and deterministic. Ecotope simulation runs for each new area that appears on screen, then generates ground cover and plants. — [Springer abstract (DOI 10.1007/3-540-44818-7_14)](https://unpaywall.org/10.1007%2F3-540-44818-7_14); [flipcode summary](https://flipcode.com/archives/02-07-2002.shtml)

**EcoBrush 2017 / Makowski 2019**
- EcoBrush builds biome-specific databases from ecosystem simulations, indexed by terrain conditions (temperature, rainfall, sunlight, slope); semantic brushes adjust ecosystem age, plant density and variability while staying consistent with terrain; ecosystems up to 5 x 5 km interactively. — [Gain et al. 2017](https://diglib.eg.org/items/70e40ede-02cf-4508-b502-46605624ae76/full); [author PDF](https://people.cs.uct.ac.za/~Jgain/wp-content/papercite-data/pdf/gain2017.pdf)
- Synthetic Silviculture (Makowski et al., ACM TOG 38(4), 2019): multi-scale design of ecosystems with individually modelled plants exploiting inter/intra-plant self-similarity, up to ~90K plants. — [Google Research page](https://research.google/pubs/synthetic-silviculture-multi-scale-modeling-of-plant-ecosystems/); [PDF](https://wp.faculty.wmi.amu.edu.pl/papers/Makowski.etal-2019-Synthetic-Silviculture.pdf)

**Blue-noise point generation**
- Red Blob "blue noise" trees: high-frequency noise `bluenoise = noise(50*nx, 50*ny)`; a tree goes where a cell's value is the maximum within radius R (demos R = 1..6); circular test `dx*dx + dy*dy <= R*(R+1)` allows non-integer radii; vary R per biome for density. The author recommends Poisson disc or jittered grid instead as more efficient with better distributions. — [Red Blob Games: Terrain from noise](https://www.redblobgames.com/maps/terrain-from-noise/)
- Bridson 2007: "a simple modification to dart throwing which permits generation of Poisson disk samples in O(N) time," any dimension; implementations commonly use k = 30 candidate attempts per active point. — [Bridson 2007 PDF](https://www.cs.ubc.ca/~rbridson/docs/bridson-siggraph07-poissondisk.pdf); [fast_poisson crate](https://docs.rs/fast_poisson)

**Minecraft placement modifiers (data-driven per-feature density)**
- `noise_threshold_count`: samples noise at (x/200, z/200); if below `noise_level` count = `below_noise`, else `above_noise`. `noise_based_count`: where noise is positive, count = `ceil((noise(x/noise_factor, z/noise_factor) + noise_offset) * noise_to_count_ratio)`. `rarity_filter`: keep with probability 1/`chance`. `in_square`: random 0-15 offset in X and Z. `surface_water_depth_filter`: keep if water depth above the surface block < `max_water_depth`. `surface_relative_threshold_filter`, `block_predicate_filter`, `environment_scan` (up/down ≤ 32 steps), `biome` filter. — [Minecraft Wiki: Placed feature](https://minecraft.wiki/w/Placed_feature)

**Stonehearth placement (closest art reference)**
- Landscape `placement_table` entries have `"placement_type"` = `"single"`, `"dense"` or `"pattern"` plus parameters that work on 16x16x16 "tiles": entities per tile, clear space around each entity, a radius that keeps trees off cliff edges, and grid-like pattern chances for grouped spawns. Example plant (Nightdew): `"dense"`, `"grid_multiple": 2`, `"item_density": 0.2`, `"exclusion_radius": 1`. — [Stonehearth modding guide: Biomes](https://stonehearth.github.io/modding_guide/modding_guide/intermediate/biomes/index.html); [Plants and trees](https://stonehearth.github.io/modding_guide/modding_guide/basic/plants/index.html)
- Trees: `"sizes"` thresholds per size class (oak: small 0, medium 8, large 18, ancient `{"percentage": 0}`) are "thresholds ... used in noise functions that place trees based on terrain features like water and hills"; `"ancient"` uses a percentage applied to large trees. `"weights"` per terrain type and step: oak plains "1" = 1, foothills "1" = 4, "2" = 2. Scattered plants: Nightdew plains "1" = 1, foothills "1" = 2, "2" = 1, mountains "1" = 0.1. Trees have their own `"noise_map_parameters"` controlling forest generation; plants have noise parameters for scattered vs clustered. — same two sources
- Guide warnings: overcrowded values stop entities spawning or make them overlap; "always leave space, since trees occupy a lot of room"; too many trees can leave no room for plants. — [Stonehearth modding guide: Biomes](https://stonehearth.github.io/modding_guide/modding_guide/intermediate/biomes/index.html)

**Clumping (Ghost of Tsushima grass)**
- Grass blades are grouped into clumps by a procedural noise algorithm that drives per-clump height, colour and direction; a reimplementation describes Voronoi cells, each with a clump ID. Art direction called for "giant fields of lush grass". — [GDC Vault: Procedural Grass in Ghost of Tsushima](https://gdcvault.com/play/1027214/contactUs); reimplementation notes at [Unity Grass](https://cainrademan.github.io/Unity-Grass/) (secondary; the talk itself was not viewed)

### Inferences
**A Burst-friendly, deterministic, locally stable placement pipeline (per column, no global state after the field pass):**

Pass A — fields (once per world, `IJobParallelFor` over columns or rows): `h, step, T, M, Dw, Hw, cliffDist, shade, waterDepth, riverSlope` (Section 1/2).

Pass B — masks (per column, pure functions of position + fields + seed):
- `F` (forest mask) = `fbm(x/96, z/96; seed_F) + 0.6*(M − 0.5) − clearingBlobs − spawnClearing` remapped to 0..1. The moisture term makes forests follow wet ground and rivers; low-frequency noise gives patches and meadows; `clearingBlobs` = sparse worley/disc blobs (radius 4-10 blocks) inside forest for glades.
- `cell = voronoi(x/48, z/48; seed_S)` -> per-cell `dominantSpecies = argmax_s(suit_s(fieldsAtCellSite) * (0.7 + 0.3*hash(cell, s)))`, `secondSpecies` likewise. Gives species stands (Deussen segregation; Tsushima clump ID idea).
- `suit_s` = product of trapezoids over T, M, Dw, Hw, cliffDist, shade per species, plus hard zeros (no trees within 1 block of a cliff edge — Stonehearth has an explicit radius that keeps trees off cliff edges).

Pass C — points by layer, each layer a jittered grid with cell size = that layer's Poisson radius `r_L`:
- For grid cell `g` of layer L: candidate position `p = g*r_L + hash2(g, L, seed)*r_L`, priority `π = hash(g, L, seed')`, density `d = density_L(p)` (from masks), accept if `hashU(g, L, seed'') < d`.
- Spacing (Poisson-like): additionally reject `p` if any accepted candidate of the same layer in the 3x3 (or 5x5) neighbour grid cells lies within `r_L` and has higher `π`. Each worker can recompute neighbour candidates from the hash, so this is embarrassingly parallel and deterministic — same idea as Red Blob's local-maximum blue noise, cheaper than Bridson dart-throwing, and identical regardless of chunk/job order (Horizon's "deterministic and locally stable" requirement).
- Inter-layer collision (Horizon's "dependencies"): process layers big -> small: L0 specimen/ancient trees, L1 canopy trees, L2 small trees/saplings, L3 shrubs/bushes, L4 boulders/logs, L5 flowers/herbs/reeds, L6 grass tufts. A smaller layer's candidate checks the bigger layers' candidates in its neighbourhood (recomputed from hashes or read from a small per-chunk list) and rejects if inside their trunk footprint; for understory shade, reduce density under crowns instead of rejecting (Deussen: crown-projection image decreases density/vigor underneath) -> ferns/shade flowers accepted under canopy, sun flowers rejected.
- Size variation by local density (cheap self-thinning): in forest interior (`F` high) use larger radius and larger/older models; at edges and clearings use smaller radius with smaller/younger models. This reproduces the −3/2 self-thinning look (few big trees in mature stands, many small ones in young/edge stands) without simulating. Stonehearth's size thresholds on a noise value are the same trick.
- Optional Lloyd-like smoothing is unnecessary at voxel scale; integer-snap positions to blocks after acceptance, and use footprint (in blocks) as the collision key.

**Layer radii starting values (blocks; villager is 3 blocks tall, ~1.3 wide):** canopy trees in dense forest r = 4-6, open woodland/savanna r = 9-14, single specimen trees r = 20-30 with rarity (Minecraft-style `rarity_filter` 1/N inside meadows); shrubs r = 2-3; flowers r = 1-2 in patches; grass tufts r = 1 with density 0.2-0.6. These are tuning guesses.

**Patchiness for small plants**: flowers and herbs should use `noise_threshold_count`-style two-level density: `density = noise(x/24, z/24) > t ? high : low` so meadows show distinct flower patches (and colour per patch from the clump cell id) instead of uniform sprinkle.

**When to simulate instead**: a real Deussen-style circle competition (a few hundred iterations on a coarse grid per chunk) is possible but breaks local stability (results depend on neighbours' history) and costs time; the field + dither approach is what both Horizon and Hammes use for runtime. Keep simulation out of world gen; use it only for in-game regrowth (saplings spreading from parents into cleared areas) if wanted.

### Gaps
- The Horizon GDC 2017 PDF timed out; exact density-graph nodes, footprint formula and dithering pattern are not confirmed beyond search-summary text.
- Hammes 2001 full text (paywalled) not read: the specific inputs (reportedly elevation, relative elevation, slope, noise) could not be confirmed.
- Makowski 2019's shading/light model details not retrieved.
- No measured performance numbers for jittered-grid-with-priority vs Bridson in Burst; my claim that it is cheaper is an engineering judgement.

---

## 4. What makes vegetation composition look beautiful in games (art direction)

### Takeaway
Little primary art-direction material was found in budget; the sourced evidence is that studios treat placement as an art-directed density problem (Horizon artists author logic graphs; EcoBrush gives "age/density/variability" brushes; Tsushima's art direction demanded readable large grass fields with clumped variation). Beauty comes from contrast and hierarchy: big open meadows against dense woods, clumped variation rather than uniform scatter, a few large specimen trees, and edges with structure.

### Cited Findings
- Ghost of Tsushima's art direction "calls for giant fields of lush grass blowing in the wind"; clumping via noise/Voronoi cells drives per-clump height, colour and direction; GPU-instanced artist-authored accents (flowers, pampas grass) are layered on top. — [GDC Vault overview](https://gdcvault.com/play/1027214/contactUs); [PlayStation Blog: Crafting the world of Tsushima](https://blog.playstation.com/2020/07/09/crafting-the-world-of-tsushima/) (details on clumping from secondary reimplementations)
- Horizon's placement was explicitly built so artists drive it through production logic graphs over world data, with determinism and local stability as requirements. — [80.lv](https://80.lv/articles/real-time-procedural-placement-in-horizon-zero-dawn/); [Guerrilla](https://www.guerrilla-games.com/read/gpu-based-procedural-placement-in-horizon-zero-dawn)
- EcoBrush exposes "ecosystem age, plant density and variability" as semantic brushes keyed to terrain properties so artistic control stays consistent with ecology. — [Gain et al. 2017](https://diglib.eg.org/items/70e40ede-02cf-4508-b502-46605624ae76/full)
- Deussen notes that hand-designed environments (orchards, gardens, parks) suit painted density, natural ones suit simulation, and the designer may "change its aspects after an ecological simulation for aesthetic reasons." — [Deussen et al. 1998](https://pharr.org/matt/assets/ecosys.pdf)
- Stonehearth keeps an explicit "ancient" tree class as a percentage of large trees, and weights trees higher on foothills (oak foothills step 1 = 4 vs plains step 1 = 1), i.e., the reference game puts its woods on the raised terraces and leaves the lowest plains more open. — [Stonehearth modding guide: Plants and trees](https://stonehearth.github.io/modding_guide/modding_guide/basic/plants/index.html)

### Inferences
- **Ratio and scale of contrast**: aim for a readable mosaic at the camera's typical zoom — forest patches and meadows each tens of blocks across, not 5-block speckle. Forest-mask noise wavelength ~64-128 blocks on a 512-1024 world yields roughly 8-30 distinct woods.
- **Hierarchy**: (1) a few specimen/ancient trees standing alone in meadows or at hilltops/terrace corners (landmarks, visible from far); (2) groves of 5-15 trees of one species; (3) continuous woods. Use a separate rare L0 layer for specimens placed preferentially where `F` is low but suitability high (meadow on moist loam, near water, on a terrace lip with a view).
- **Silhouette readability in a blocky style**: mono-species stands read as clear silhouettes (conical pines vs round oaks); mix species only at ecotones. Keep 1-2 blocks of clear ground around trunk bases in sparse areas so trees read as individuals; in dense interior let canopies touch.
- **Edges are where the visual richness goes**: put most shrub, flower and sapling variety in the mantle/shrub belt/fringe (Section 2); keep the forest interior calmer (ferns, mushrooms, few flowers) and the open meadow mostly grass with flower patches.
- **Water as a framing device**: riparian galleries draw lines across the map and lead the eye; lakes get a ring of reeds, a gap of open bank in places (access points), and an occasional leaning willow.
- **Terrace emphasis**: vary vegetation by step (Stonehearth weights per step) so each terrace has a slightly different character (lush valley floor, mixed mid terraces, sparse pines on the high benches); this reinforces the stepped landform instead of hiding it.
- **Colour variation by clump** (Tsushima): per-clump tint/height jitter for grass and per-stand tint for tree leaves (within the 3-tone flat palette) avoids the "carpet" look without adding noise texture.

### Gaps
- No primary dev material found for Valheim, Timberborn, Manor Lords, Banished, Minecraft art direction, or Zelda BotW vegetation composition (not reached within the tool budget). No Radiant (Stonehearth) dev blog on forest placement rationale was found.
- Ghost of Tsushima talk content was only available via secondary summaries.

---

## 5. Keeping space for the player to build (colony/city builders)

### Takeaway
Strategy/colony games guarantee a clear, resource-ringed start: placement rules make terrain features avoid the start origin by a fixed radius while resources are placed per player at controlled distances. For a Stonehearth-like world, combine a guaranteed meadow around the embark point with forest within a short walk, and keep the global forest share low enough that most terraces have open, flat ground.

### Cited Findings
- Age of Empires II random-map scripts: "Elevation avoids the origins of player lands by about 9 tiles"; "Cliffs avoid the origins of all lands by 22 tiles, and will not be placed on water terrains"; `create-terrain` is "often used to place clumps of forest"; normally only one object per tile, and an object that cannot find a valid position is not generated at all. — [AoE2 RMS docs (Racket)](https://docs.racket-lang.org/aoe2-rms/sections.html)
- AoE generated maps place each player's start on a terrain tile with a standard ring of starting resources and use accessibility weighting to keep resources balanced around each player's zone. — search summary of [Age of Empires support: Generated Map Basics](https://support.ageofempires.com/hc/en-us/articles/4865310033684-Generated-Map-Basics)
- Factorio's map generator has a starting-area size setting and increases resource richness with distance from the start. — search summary of [Factorio wiki: Map generation](https://wiki.factorio.com/Map_generation)
- Cities: Skylines starter maps are judged largely on usable flat land and nearby resources; CS2 starts with 9 unlocked tiles and lets players inspect each tile's buildable area and resources. — search summary of [Shacknews CS2 beginner maps](https://shacknews.com/article/137518/cities-skylines-2-best-maps-beginners?amphtml=1); [Paradox CS2 maps & themes](https://paradoxinteractive.com/games/cities-skylines-ii/features/maps-themes)
- Stonehearth guide: trees "occupy a lot of room", overcrowded placement values make entities fail to spawn or overlap, and too many trees leave no room for plants. — [Stonehearth modding guide: Biomes](https://stonehearth.github.io/modding_guide/modding_guide/intermediate/biomes/index.html)

### Inferences
- **Spawn clearing**: subtract a radial term from `F` around the chosen start: `spawnClearing = smoothstep(R_open + 8, R_open, dist)` with `R_open` ~ 20-32 blocks (an AoE-style fixed avoidance radius, scaled to colony-builder needs), but guarantee a forest patch with `F > 0.6` intersecting the ring `R_open..R_open+25` (wood within a short walk) and at least one berry-bush cluster and a water access within ~40 blocks. Choose the start by scoring candidate cells on flat contiguous area of one terrace, distance to water, and forest within reach.
- **Global forest share**: keep closed forest ~30-45 % of land in temperate (more on high terraces, less on valley floors), meadows/open woodland the rest; cold biome more conifer cover on mid terraces but open tundra on top; desert almost entirely open except gallery strips. These are design numbers, not sourced.
- **Flat land guarantee per terrace**: since buildings need flat ground, bias `F` down on large, wide terraces and up on narrow terraces/ledges and cliff feet (which are hard to build on anyway). Narrow benches covered in trees look natural and cost the player nothing.
- **Clearings as building sites**: forest clearings (glades) 8-16 blocks across inside big woods double as "secret" expansion sites; keep their floors grass+flowers with a ring of shrubs (fringe/shrub belt rules apply around clearings too).
- **Rivers**: leave at least some bank segments open (no reeds, no trees in `Dw ≤ 2`) every N blocks so the player can reach water to build docks/wells; ecology-wise those are gravel bars/beaches.

### Gaps
- No sourced data on forest-vs-open ratios or spawn rules in Banished, Timberborn, Manor Lords, Stonehearth, RimWorld or Valheim (searches returned only general city-builder material). The Darfall and Trollskog map-generation dev blogs (moddb) returned HTTP 403.
- How Stonehearth chooses or clears the embark location is not documented in its modding guide.
