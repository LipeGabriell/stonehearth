# Procedural hydrology for game terrain: rivers and lakes that connect and make geographic sense (with adaptation to Stonehearth-style terraces)

Research date: 2026-12-13. Target context: finite world of 512–1024 blocks per side, hydrology grid of ~8 blocks per cell (64×64 to 128×128 = 4,096–16,384 cells), flat plateaus ~12 blocks apart separated by vertical cliffs, Unity + Burst, generation in seconds. Background facts that I could not re-verify this session are listed under Gaps, not Cited Findings.

## 1. Which algorithms build drainage networks and fill depressions into lakes? How are lake level and outlet decided? How are endorheic basins handled?

### Takeaway
The standard, cheap backbone is **Priority-Flood** (Barnes et al. 2014): flood the map inward from the ocean/border with a min-priority queue. In one pass it fills depressions (giving each cell its spill elevation, which is the lake surface), assigns a downstream receiver to every cell (a drainage tree rooted at the sea), and yields a topological order in which flow can be accumulated in O(n). The lake outlet is the rim cell through which the flood first entered the depression. Real lakes that do **not** overflow (endorheic) need a water budget. Fill–Spill–Merge (Barnes et al. 2021) is the rigorous version: a depression hierarchy where a lake fills only if inflow exceeds its volume to the spill point, otherwise it stays below the sill. Azgaar compares evaporation with inflow to make "salt" lakes that have no outlet.

### Cited Findings
**Priority-Flood (Barnes, Lehman & Mulla, Computers & Geosciences 62:117–127, 2014; arXiv 1511.04463)**
- It floods the DEM inward from its edges, using a priority queue to choose the next cell to flood. The output has no depressions, and "every cell is guaranteed to drain." — [Barnes et al., arXiv](https://arxiv.org/abs/1511.04463)
- Complexity is O(n) for **integer** data and O(n log n) for floating point. The "improved" variant uses a plain FIFO queue to fill depressions once they are found, giving O(m log m) with m ≤ n, and is up to 37% faster. The pseudocode is about 20 lines and the C++ reference is under 100 lines. It works on 4-, 6-, 8- and n-connected grids and on irregular meshes. — [Barnes et al., arXiv](https://arxiv.org/abs/1511.04463)
- It can be adapted to label watersheds and to assign flow directions, either through incremental elevation changes (the ε approach) or by carving through depressions. — [Barnes et al., arXiv](https://arxiv.org/abs/1511.04463)

**Fill–Spill–Merge and the depression hierarchy (Barnes, Callaghan & Wickert, Earth Surf. Dynam. 9:105–121, 2021)**
- The depression hierarchy (DH) is a forest of binary trees. Leaves are simple pits, and a parent is the meta-depression formed when its two children merge at their sill. "Geolinks" point from a spilling depression to the leaf that receives its overflow, and "oceanlinks" lead to the sea. — [Barnes et al. 2021](https://esurf.copernicus.org/articles/9/105/2021/)
- The algorithm has three steps:
  1. Route runoff downslope with a queue-based flow accumulation and deposit it in each pit's leaf depression.
  2. Redistribute water through the DH without touching the DEM. Overfull nodes pass excess to their geolink neighbour; if both are full they merge into the parent (one lake).
  3. For each water-bearing node, add cells from the pit outward by elevation (a priority queue), tracking the volume held below each sill, and solve for the water level that matches the available volume.
  — [Barnes et al. 2021](https://esurf.copernicus.org/articles/9/105/2021/)
- Performance: 4,176,000 cells in 8.7 s (about 480k cells/s, derived), against about 33 h for the iterative FlowFill. The algorithm is O(N log N) with a standard priority queue, and the authors say specialised queues could reach O(N). Priority-Flood is used inside it to resolve flats. — [Barnes et al. 2021](https://esurf.copernicus.org/articles/9/105/2021/)

**Basin graph and MST over passes (Cordonnier, Bovy & Braun, Earth Surf. Dynam. 7:549–562, 2019)**
- Every node gets one receiver. Basins are the sets of nodes draining to the same local minimum, adjacent basins are linked through "passes" (their lowest crossings), and a **minimum spanning tree** of the basin graph chooses the outflow links that route everything to the boundary while minimising the summed pass elevations. Kruskal gives O(n log n); a Borůvka-derived planar-graph method gives O(n). — [Cordonnier et al. 2019](https://esurf.copernicus.org/articles/7/549/2019/)
- There are three ways to re-route receivers inside a depression:
  - *Simple correction*: changes few nodes, and erosion barely propagates into the depression.
  - *Carving*: one narrow trench from the pit to the spill.
  - *Filling*: receivers set by Euclidean distance to the spill over the whole depression, which gives a star-shaped erosion pattern.
  — [Cordonnier et al. 2019](https://esurf.copernicus.org/articles/7/549/2019/)
- Barnes' Priority-Flood+ε was faster when there were many local minima. The basin-graph method uses more memory but is designed for repeated routing inside landscape-evolution loops. The idea was first used in the 2016 graphics paper "with a sub-optimal complexity." — [Cordonnier et al. 2019](https://esurf.copernicus.org/articles/7/549/2019/)

**Flow accumulation and flow-direction schemes**
- D8 sends all flow to the single steepest neighbour, so flow paths snap to multiples of 45° and give grid-aligned artefacts. Freeman/Quinn MFD split flow among all lower neighbours in proportion to slope (Freeman raises slope to an exponent), and Tarboton criticised this as "excessive dispersion." D∞ (Tarboton 1997) takes the steepest direction on triangular facets and splits flow between at most two neighbours. — [Tarboton 1997 (PDF)](https://hydrology.usu.edu/dtarb/96wr03137.pdf)
- A 2025 ESurf paper argues that D∞ is still biased along cardinal and diagonal directions and that Freeman MFD matches analytic contributing-area solutions better. — [ESurf 13:239, 2025](https://esurf.copernicus.org/articles/13/239/2025/)
- Single-flow-direction algorithms have been widely found insufficient for realistic flow paths, and the differences between methods are largest at low contributing area, such as ridges. — [Orlandini et al. 2012 (Duke repository)](https://dukespace.lib.duke.edu/server/api/core/bitstreams/9ba3aea3-92eb-45ad-ad5e-11d38b7e913f/content)

**Depression filling in game generators**
- Martin O'Leary's fantasy-map generator fills depressions with the **Planchon–Darboux** algorithm. — [mewo2, "Generating fantasy maps"](https://mewo2.com/notes/terrain) (the page returned 404 when fetched on 2026-12-13; the code is at [github.com/mewo2/terrain](https://github.com/mewo2/terrain))
- Azgaar's FMG originally raised depressed cells step by step "until most have a downhill path to the ocean." From v1.62.0, cells that are too deeply depressed are no longer raised and become lakes instead, which leaves the terrain less smoothed. — [FMG v1.62.0 notes](https://raw.githubusercontent.com/Azgaar/Fantasy-Map-Generator/master/docs/updates/v1.62.0/v1.62.0%20-%20River%20System%20Changes.md)
- In FMG, a lake is marked closed if no cell below `feature.height + ELEVATION_LIMIT` reaches the ocean or a lower lake, and closed lakes never get an outlet river. This comes from an auto-generated code summary, not the source itself. — [DeepWiki summary of FMG rivers](https://deepwiki.com/Azgaar/Fantasy-Map-Generator/2.3-rivers-and-water-features)
- FMG lake types (v1.6.0):
  - *Freshwater*: usually one or a few inlets and one outlet.
  - *Salt*: evaporation exceeds inflow, and there is no outlet.
  - *Dry*: no inlets, and flux is zero or very low.
  - *Frozen*: average surface temperature below 3 °C.
  - *Lava* and *sinkhole*: rare variants.

  Evaporation uses a "simplified Penman formula" that depends on surface area, temperature and elevation, and outlet width starts from the lake's flux. — [FMG v1.6.0 notes](https://raw.githubusercontent.com/Azgaar/Fantasy-Map-Generator/master/docs/updates/v1.6.0/v1.6.0%20-%20Rivers%20and%20Lakes%20Update.md); [FMG changelog](https://github-wiki-see.page/m/Azgaar/Fantasy-Map-Generator/wiki/Changelog)
- mapgen4 (Red Blob) has **no lakes by construction**:
  - Its downslope pass seeds a min-priority queue with ocean triangles (`elevation_t[t] < -0.1`) and pops the lowest triangle.
  - Every newly reached land triangle drains to the triangle that discovered it (`s_downslope_t[t_neighbor] = mesh.s_opposite_s(s)`), and discovery order is recorded in `t_order`.
  - Every land cell therefore has a route to the sea, so depressions are effectively filled.

  — [mapgen4 map.ts](https://raw.githubusercontent.com/redblobgames/mapgen4/main/map.ts)

### Inferences
- **Lake surface level = spill elevation.** Priority-Flood gives it directly: `filled[c] = max(dem[c], priority of the cell that reached c)`. Lake cells are those with `filled − dem > 0` (with a minimum-depth or area threshold, as Azgaar's "too deeply depressed" rule implies). The **outlet** is the first rim cell popped at the spill level, that is, the parent of the first depression cell in the flood tree. This follows from the Priority-Flood mechanics in the Barnes et al. paper.
- **Choosing which depressions become lakes:** fill-everything (mapgen4) gives no lakes. Raising shallow pits and keeping deep ones (Azgaar v1.62) gives a few believable lakes. Fill–Spill–Merge or a simple water-balance check (inflow versus evaporation times area, as in Azgaar) decides whether a lake reaches its spill (open lake with an outflow river) or stays below it (endorheic or salt lake). At our scale (at most 16k cells) a simplified FSM costs about 30 ms even at the reported C++ rate (16,384 / 480k cells/s), so cost is negligible.
- **For a game, D8 or "single receiver" on the coarse grid is fine.** Rivers need a tree, and MFD gives diffuse sheets rather than channels. MFD is only worth it for soil moisture or vegetation maps. The 45° artefacts of D8 disappear once the coarse river polyline is smoothed and meandered at block resolution (see Question 3).
- **Integer terrace levels are the best case for Priority-Flood.** Barnes reports O(n) for integer data, so a bucket queue (one FIFO per level, about 10 levels) replaces the heap entirely.

### Gaps
- Not fetched or verified this session: the Planchon & Darboux (2002) paper; Wang & Liu (2006); Lindsay's least-cost breaching (2016); and Barnes et al. 2014 "efficient assignment of drainage direction over flat surfaces," which is directly relevant to rivers on flat terraces.
- Azgaar's exact constants (MIN_FLUX_TO_FORM_RIVER, ELEVATION_LIMIT, the evaporation coefficients) could not be read. The source file moved and the DeepWiki page returned HTTP 429. Treat the "closed lake" rule as second-hand.

## 2. Erosion approaches: how they look, how fast they run, and which give believable valleys at 512–1024 blocks (cells of ~8 blocks)

### Takeaway
There are three families:
- **Stream-power / uplift–erosion on a drainage graph** (Cordonnier 2016, Schott 2023): best large-scale valleys and dendritic networks; global, graph-based, and cheap at 64²–128² cells.
- **Hydrology-first procedural construction** (Génevaux 2013): build the river graph first, then the terrain; very controllable and runs in seconds.
- **Particle/droplet hydraulic erosion** (Beyer 2015, Lague): local gullies and fine detail; it tends to smooth sharp features and costs scale with droplet count.

Thermal erosion relaxes slopes above a talus angle, so it directly destroys vertical cliffs. For terraced terrain, only the first two are compatible: run them on a coarse continuous field **before** quantising to terraces, or use their graph and network logic without the erosion itself.

### Cited Findings
**Stream power law and FastScape**
- Fluvial incision in landscape-evolution models follows the stream power law, dh/dt = U − K·A^m·S^n. The commonly used defaults are m = 0.5 and n = 1.0 (Goren et al. 2014, Table 1, as cited in a review note). — [ESurf 2017-15 supplement](https://esurf.copernicus.org/preprints/esurf-2017-15/esurf-2017-15-AC1-supplement.pdf)
- Whipple & Tucker (1999) predict m/n near 0.5. — [Whipple & Tucker 1999 (PDF)](https://planetarygeoscience.uchicago.edu/doc/Whipple_and_Tucker_1999.pdf)
- Kwang & Parker (2017) report that stream-power models with m/n = 0.5 show elevation solutions "invariant to shape," which they call unrealistic. — [Kwang & Parker, ESurf 5:807, 2017 (PDF)](https://esurf.copernicus.org/articles/5/807/2017/esurf-5-807-2017.pdf)
- Braun & Willett (2013) FastScape solve the stream power equation **implicitly in O(n)**. Cordonnier et al. 2016 extend it "to efficiently model water flowing from lakes." — search summary of [Cordonnier et al. 2016 (PDF)](https://www.cs.purdue.edu/homes/bbenes/papers/Cordonier16CGF.pdf) and [Cordonnier et al. 2019](https://esurf.copernicus.org/articles/7/549/2019/)
- Cordonnier, Braun, Cani, Benes, Galin, Peytavie & Guérin, "Large Scale Terrain Generation from Tectonic Uplift and Fluvial Erosion" (Eurographics / CGF 2016): from a user-painted uplift map they build a stream graph over the whole domain, carrying elevation and stream flow, on a random planar graph of points. — [Cordonnier et al. 2016 (PDF)](https://www.cs.purdue.edu/homes/bbenes/papers/Cordonier16CGF.pdf)
- Schott, Paris, Fournier, Guérin & Galin, "Large-scale terrain authoring through interactive erosion simulation" (ACM TOG 42(5):162, SIGGRAPH 2023): uplift is painted and relief comes from stream power erosion, made interactive by "a fast yet accurate approximation of drainage area and flow routing." — [project page](https://h-schott.github.io/p/uplift); [code](https://github.com/H-Schott/StreamPowerErosion)

**Measured cost of graph-based fluvial erosion (Lim, Tan & Bhojan, arXiv 2210.14496, 2022)**
- Each tile drains to its lowest neighbour, and erosion follows a stream-power-style equation building on Cordonnier 2016. Timings for 100 iterations, single-thread C++ on an i5-4690:

  | Grid | Cordonnier-style | Proposed |
  |---|---|---|
  | 256² | 7.3 s | 7.5 s |
  | 512² | 29.4 s | 31.3 s |
  | 1024² | 124.8 s | 115.6 s |

  — [Lim et al.](https://ar5iv.labs.arxiv.org/html/2210.14496)
- Their changes: "gorge carving" connects drainage basins and removes the "cellular basins" artefact of the baseline, and a moisture map scales erosion per region. Realistic output takes about 50 iterations against about 150 for the baseline. Limitation: axis-aligned artefacts from the tile grid. — [Lim et al.](https://ar5iv.labs.arxiv.org/html/2210.14496)

**Hydrology-first construction (Génevaux, Galin, Guérin, Peytavie & Benes, ACM TOG 32(4):143, SIGGRAPH 2013)**
- **Inputs.** The user draws the land contour, river mouths and optional river sketches. Two maps drive the result: a *river slope map*, which controls the dendritic shape and the Rosgen river type, and a *terrain slope map*, which places mountains and flatlands. — [Génevaux et al. 2013 (PDF)](https://www.cs.purdue.edu/homes/bbenes/papers/Genevaux13ToG.pdf)
- **Network growth.**
  - Seeds sit at river mouths on the coast. Automatic placement follows geomorphology: large river mouths are kept apart and are found in concave parts of the coastline.
  - Nodes are expanded by priority (Horton–Strahler index) and elevation.
  - Each new node must be **higher than its ancestor**, by the local river slope.
  - A distance condition keeps rivers apart: 1500 m in their implementation, scaled by Strahler number.
  - A **Lipschitz condition** |p_z − p_iz| < slope·d "prevents the creation of huge cliffs."
  — [Génevaux et al. 2013](https://www.cs.purdue.edu/homes/bbenes/papers/Genevaux13ToG.pdf)
- **Terrain construction.**
  - The Voronoi cells of river nodes define the watersheds. Crest points are placed equidistant from three river nodes and always higher than all three, so "water flows down consistently."
  - The terrain is built from blended primitives (Poisson-sampled, 50 per cell). Noise amplitude grows with distance from the river and with height difference, giving rougher mountains and smoother valleys.
  - The result is a vector representation of "several hundreds of square kilometers" built in a few seconds.
  — [Génevaux et al. 2013](https://www.cs.purdue.edu/homes/bbenes/papers/Genevaux13ToG.pdf)
- **Limitations.**
  - The network "can subdivide only upstream," so it **cannot represent deltas or oxbow lakes**.
  - The greedy growth makes meandering crests and unnatural hills.
  - "Flat rivers can cut through high mountains" when the slope maps vary strongly.
  — [Génevaux et al. 2013](https://www.cs.purdue.edu/homes/bbenes/papers/Genevaux13ToG.pdf)

**Droplet / particle hydraulic erosion**
- Beyer's thesis "Implementation of a method for hydraulic erosion" (2015) is the reference algorithm. The Erodr implementation exposes droplet lifetime (default 30), inertia (0.1), capacity coefficient (10), gravity, erosion radius, evaporation rate and erosion rate. — [Erodr](https://github.com/henrikglass/erodr)
- Sebastian Lague's droplet erosion is MIT-licensed with an interactive demo. — [itch.io](https://sebastian.itch.io/hydraulic-erosion)
- A secondary write-up says Lague follows Beyer, lists a typical brush radius of 2–4 texels, and notes that point erosion makes one-texel "needle canyons" while a weighted disc gives believable gullies. — [getbutterfly compendium (secondary)](https://getbutterfly.com/procedural-eroded-terrain-in-three-js-theory-techniques-field-notes/)
- Porting droplets to the GPU with whole lifetimes in parallel causes **race conditions and non-deterministic output**. It needs lockstep multi-dispatch. — [GameDev.net blog](https://www.gamedev.net/blogs/entry/2277785-real-time-hydraulic-erosion-using-compute-shaders-opengl)
- A Unity compute-shader port reports 1,000,000 drops simulated in parallel. — [UnityTerrainErosionGPU](https://gitee.com/eloncode/UnityTerrainErosionGPU)

**Thermal erosion**
- A cell steeper than a threshold slope angle against a neighbour passes material downhill. A deterministic GPU version (read 3×3, write self, double buffer) was "4 to 5 times slower" than the racy push version. — [Axel Paris, "Terrain Erosion on the GPU #2", 2020-02-14](https://perso.liris.cnrs.fr/aparis/public_html/posts/terrain_erosion_2.html)

**Simple erosion in game generators**
- O'Leary's erosion rate is slope × √(water flux). Erosion "needs a cap" because a small amount has a large effect, and the sea level is lowered afterwards. — [mewo2](https://mewo2.com/notes/terrain)

### Inferences
- **Scale fit.** At ~8 blocks per cell, a 512–1024 world is only a 64²–128² graph. Extrapolating Lim et al.'s near-linear timings (7.3 s per 65,536 cells × 100 iterations ≈ 1.1 µs per cell-iteration on a 2014 CPU), 100 stream-power iterations on 128² cost about 1.8 s single-threaded, and about 0.45 s on 64². A Burst port with the O(n) Braun–Willett implicit step should be well under that.
- **Running stream power at block resolution is too slow** (1024² × 100 iterations ≈ 2 minutes in their benchmark), so do it coarse and upsample.
- **Look.** Stream power on a single-receiver graph gives sharp dendritic valleys and ridges. The cost is grid or cellular artefacts: Lim et al. add gorge carving to fix the cellular basins, and Cordonnier uses irregular points to avoid axis alignment. Génevaux-style construction gives the cleanest "every river flows to the sea" guarantee, but its Lipschitz rule explicitly prevents cliffs, which is the opposite of what a terraced world needs.
- **Droplet erosion is the wrong tool for terraces.** Its brush and deposition smear any vertical step, and thermal erosion's job is literally to remove slopes above the talus angle. If used at all, run them on the continuous pre-terrace heightmap to roughen valley shapes, then quantise.
- **Recommended for this project:** a cheap "uplift + a few stream-power iterations" or Génevaux-like river-first pass on the 64²–128² graph to shape *where* valleys and rivers go, then terrace quantisation. Hydraulic and thermal erosion should not run on the final terraced voxels.

### Gaps
- The full text of Cordonnier 2016 (point counts, timings, lake-graph details) could not be read: the PDF exceeded the 10 MB fetch limit, and the information above is from search summaries.
- Schott 2023 timings and GPU/CPU details are not on its project page.
- I found no reliable timing for Beyer/Lague droplets on 512²–1024² in Unity/Burst.
- The talus-angle defaults for thermal erosion were not verified.

## 3. River features: meanders, width by flow, waterfalls and rapids, floodplains and terraces, oxbows, deltas and estuaries, junction angles. Rules of thumb that make a river "look right"

### Takeaway
The quantitative rules that matter most visually:
- Meander wavelength ≈ 7–14 channel widths (about 11 on average), with bend radius ≈ 2–3 widths.
- Junction angles of about 45° (arid) to 72° (humid). Unequal rivers meet nearly perpendicular, equal ones at a small angle.
- Width grows with accumulated flow (Strahler alone gives too little variety).
- Rivers are monotonically non-increasing in elevation downstream.
- Big river mouths sit in concave coast and are spaced apart. Near the coast, channels braid or split into deltas.

Génevaux's network cannot produce deltas or oxbows. Those need dedicated downstream-splitting or meander-cutoff primitives.

### Cited Findings
**Meander geometry**
- Leopold & Wolman (USGS PP 282-B, 1957): meander wavelength (twice the riffle spacing) is **7–12 channel widths**. — [USGS PP 282-B](https://pubs.usgs.gov/pp/0282b/report.pdf)
- The later commonly cited summary is 10–14 widths, averaging 11 times the bankfull width. — [Wikipedia, Meander](https://en.wikipedia.com/wiki/Meander)
- Most river bends have a ratio of curvature radius to channel width of **2–3** (Leopold & Wolman 1960, "River meanders"). — [USGS publication 70185557](https://pubs.usgs.gov/publication/70185557)
- Channel width is "primarily a function of near-bankfull discharge," together with bed and bank resistance to scour. — [USGS, River meanders and channel size](https://www.usgs.gov/publications/river-meanders-and-channel-size)

**Junction angles**
- Seybold, Rothman & Kirchner (GRL 2017) measured about 1 million US junctions. Mean branching angle is about **72° in humid regions** (diffusive, groundwater-seepage-driven, the theoretical value) and about **45° in the driest regions** (runoff-dominated). Aridity correlated with angle more strongly than slope or concavity did. — [Eos summary](https://eos.org/research-spotlights/stream-network-geometry-correlates-with-climate); [paper (OSTI)](https://www.osti.gov/pages/servlets/purl/1473898)
- The climate attribution is contested: a 2025 ESurf paper cites Getraer & Maloof (2021), who found that slope ratios correlate more strongly with angle. — [ESurf 13:219, 2025](https://esurf.copernicus.org/articles/13/219/2025/)
- Génevaux 2013 sets the junction angle from the inflows: rivers with "significantly different water flows (and thus two different Horton–Strahler numbers)" join nearly perpendicular, and rivers of the same size join at a small angle. — [Génevaux et al. 2013](https://www.cs.purdue.edu/homes/bbenes/papers/Genevaux13ToG.pdf)

**River types, coasts, deltas and mouths**
- Génevaux labels river nodes with Rosgen (1994) types from river slope and distance to the coast. Nodes near the coast become **braided** (Rosgen D/DA), and mouths with flow above a fixed value become **deltas**. Junction geometry comes from a lookup table, and river cross-section profiles per type can be layered (bedrock, water, sand). — [Génevaux et al. 2013](https://www.cs.purdue.edu/homes/bbenes/papers/Genevaux13ToG.pdf)
- Peytavie et al. (2019, "Procedural Riverscapes") use Rosgen templates and Horton–Strahler numbering and, unlike Génevaux, explicitly use river profiles. — search summary of [Peytavie et al. 2019 (PDF)](https://www.cs.purdue.edu/homes/bbenes/papers/Peytavie19CGF.pdf)
- Large river mouths and deltas are frequent in **concave** parts of the coast, and the mouths of two large rivers are typically far apart (Dunne & Leopold 1978, as used by Génevaux). — [Génevaux et al. 2013](https://www.cs.purdue.edu/homes/bbenes/papers/Genevaux13ToG.pdf)
- Génevaux cannot produce deltas or oxbow lakes because its network only subdivides upstream; specific primitives could add them only at small scale. — [Génevaux et al. 2013](https://www.cs.purdue.edu/homes/bbenes/papers/Genevaux13ToG.pdf)

**Width and order**
- Red Blob's Strahler rules: a source = 1, a bend keeps its entry's number, and a fork gets a+1 if both entries are equal, otherwise max(a, b). Rendered as line thickness, rivers "look reasonable," but Strahler numbers "don't offer enough variety." The author suggests Murray's law and Hack's law as next steps. — [Red Blob, procedural river growing (2017)](https://www.redblobgames.com/x/1723-procedural-river-growing/)
- The Shreve number (sum of upstream sources) varies a lot along main rivers, while Strahler stays fairly constant. — [Red Blob, elevation from rivers (2017)](https://www.redblobgames.com/x/1724-elevation-from-rivers)
- mapgen4 sources flow as `riversParam.flow * moisture²` and accumulates it per triangle and per edge (`flow_t`, `flow_s`). Lowering `lg_min_flow` produces more small streams, and lowering raininess dries rivers up. — [mapgen4 map.ts](https://raw.githubusercontent.com/redblobgames/mapgen4/main/map.ts); [mapgen4 page](https://www.redblobgames.com/maps/mapgen4/)

**Monotone downstream profile**
- mapgen4 lowers the trunk elevation to match a lower land tributary during accumulation, so river surfaces never climb. — [mapgen4 map.ts](https://raw.githubusercontent.com/redblobgames/mapgen4/main/map.ts)
- Davis (2026) "monotonically adjusts" river heights along each traced path so that "every stored segment descends," and bounds domain warping so the guarantee survives. — [Davis, arXiv 2610.00301](https://arxiv.org/abs/2610.00301)

**Waterfalls in voxel games**
- In Minecraft, fluid blocks next to a boundary between aquifers with different levels are scheduled to tick after generation, and if they touch air they flow. This is how generated water and lava falls appear. — [Minecraft Wiki, Aquifer](https://minecraft.wiki/w/Aquifer)

### Inferences
**Block-scale numbers for this project**
- A 3-block-wide stream gives a meander wavelength of about 21–42 blocks (7–14 widths) and a bend radius of about 6–9 blocks.
- A 6-block river gives a wavelength of about 42–84 blocks and a bend radius of 12–18.
- At 8 blocks per cell, a wavelength is only about 3–10 cells. Meanders must therefore be synthesised at block resolution along a smoothed polyline of the coarse river, not on the coarse graph itself. Use a sine-plus-noise lateral offset with wavelength ≈ 11·w and amplitude limited so the bend radius stays at or above 2w.

**Width and junctions**
- Use width = clamp(a·Q^b) from accumulated flow, with Strahler only as a fallback. Discrete widths of 1, 2, 3, 5 and 7 blocks fit voxel art.
- Pick a junction angle of about 60–70° (temperate, humid look) for equal-order streams. Let a small tributary meet a big river near 90°, and let two equal streams meet more acutely, following Génevaux's rule.

**Delta and estuary**
- On the lowest level, if the mouth's flow is above a threshold, split the last N cells into 2–4 distributaries (a fan) over sand or marsh, preferring concave coastline.
- Otherwise widen the last cells into a funnel-shaped estuary.

**Oxbows**
- Post-process meanders: where two loops of the same river come within about w blocks of each other, cut the neck and leave the old loop as a crescent pond.
- I found no generator write-up that does this; it is a design suggestion.

**Floodplain**
- Mark cells within a distance proportional to w (say 5–10 w) of a high-order river on the lowest terrace as floodplain: flat, wet soil, reeds, no cliffs.
- The 5–10 w figure is my choice; I did not find a sourced meander-belt ratio.

### Gaps
- The hydraulic-geometry exponent (width ∝ Q^b with b ≈ 0.5, Leopold & Maddock 1953) was not verified this session.
- Also not verified: Hack's law (L ∝ A^~0.6), the ratio of meander-belt width to channel width, and quantitative waterfall or knickpoint placement rules.
- I found no procedural-generation source that generates oxbow lakes or river terraces (the geomorphic kind) explicitly.

## 4. How to adapt hydrology to terraced/cliff terrain (Stonehearth style: flat plateaus every ~12 blocks, vertical cliffs)

### Takeaway
I found **no published write-up** of hydrology on quantised terrace terrain; this section is mostly design inference built on the cited algorithms. Integer terrace levels make the problem easier:
- Priority-Flood on integer levels is O(n) with a bucket queue.
- Lakes become "a whole plateau component that is a pit," with its spill level and outlet given by the flood.
- Rivers on a plateau are flat (constant water surface), and every downstream level drop is a waterfall of 12·Δlevel blocks.

The key extra pieces are:
- **Flat-area routing:** noise-tie-broken BFS inside a plateau, so rivers meander across flat terraces instead of running in straight lines.
- **A pit policy:** a lake that spills, an endorheic lake, or a gorge breached through the rim, chosen by water budget, as in Fill–Spill–Merge or Azgaar.
- **Monotone river profiles:** levels never increase downstream.

### Cited Findings
- Integer-elevation Priority-Flood runs in O(n), and the "improved" variant handles equal-height (flat or pit) regions with a plain FIFO queue. — [Barnes et al. 2014](https://arxiv.org/abs/1511.04463)
- Noise-ordered growth: plain BFS from the boundary gives uniform, pyramid-like basins. Mixing BFS and Dijkstra with a noise function as the visiting order "looks pretty cool," with basin borders that "could work as country borders." It runs at 1–3 million triangles/s in JavaScript (2013 laptop), and Strahler post-order runs at 4–7 million nodes/s. — [Red Blob, procedural river growing, 2017-06-12](https://www.redblobgames.com/x/1723-procedural-river-growing/)
- Deriving elevation *from* a river tree with ad hoc rules (long bend chains mean mountains, forks mean valleys) mismatched across ridges and "didn't work out." The author's fallback was "mountains first, rivers second." — [Red Blob, elevation from rivers, 2017-06-19](https://www.redblobgames.com/x/1724-elevation-from-rivers)
- Carving versus filling inside depressions: carving makes a single narrow trench from pit to spill, while filling reroutes the whole depression toward the spill. — [Cordonnier et al. 2019](https://esurf.copernicus.org/articles/7/549/2019/)
- "Gorge carving" that connects drainage basins removes the cellular-basin look in tile terrain. — [Lim et al. 2022](https://ar5iv.labs.arxiv.org/html/2210.14496)
- **Minecraft aquifers are a working voxel precedent for stepped local water levels:**
  - The world is split into 16×12×16-block cells, each with a jittered centre and its own fluid level or "dry" status. A block takes the status of the nearest centre, giving a 3D Voronoi pattern where levels "change in steps at cell boundaries."
  - Partially flooded levels are quantised: `40·floor(Y/40) + 20 + spread`, with spread −10 to +10 in steps of 3, capped at the lowest sampled surface.
  - Where neighbouring cells have different levels, a "barrier" pressure turns blocks into stone: a lid up to about 5 blocks above the higher level and floors or walls up to about 23 blocks below.
  - Cells with identical status get no internal walls.
  - Rivers and oceans are *not* aquifers; they are filled by a global sea-level rule.
  — [Minecraft Wiki, Aquifer](https://minecraft.wiki/w/Aquifer); [Minecraft 1.18 release notes](https://www.minecraft.net/article/caves---cliffs--part-ii-out-today-java)
- Génevaux's network growth forces each new upstream node to be higher than its parent, using a slope map. — [Génevaux et al. 2013](https://www.cs.purdue.edu/homes/bbenes/papers/Genevaux13ToG.pdf)
- mapgen4 and Davis 2026 force monotone river profiles after tracing. — [mapgen4 map.ts](https://raw.githubusercontent.com/redblobgames/mapgen4/main/map.ts); [Davis 2026](https://arxiv.org/abs/2610.00301)

### Inferences
**Proposed terrace-aware pipeline**

All steps run on the 8-block coarse grid (64²–128²) except the final rasterisation.

1. **Coarse continuous field first.** Generate a continuous height H with noise or uplift, optionally with a few stream-power iterations (Question 2) so valleys are dendritic. Quantise to levels L = floor((H − H0)/12), with the sea at L < 0.
   - Hydrology runs on L (integers), not on H. Otherwise the river and lake logic and the voxel terrain can disagree.
2. **Priority-Flood on integer levels with a noisy tie-break.**
   - Seed the queue with all ocean cells (or the map border if there is no ocean). Key = (L_filled, tie). L_filled is the level after filling. `tie` is the BFS distance plus a small low-frequency noise term (Red Blob's noise-ordered BFS/Dijkstra hybrid).
   - Inside a flat terrace, this gives drainage that converges on the cliff point through which the terrace was first reached, in a dendritic rather than straight pattern.
   - Record `receiver[c]` (the cell that discovered c), `order[]`, and `filled[c]`. Bucket queue cost: O(n), under 1 ms for 16k cells (inferred).
3. **Flow accumulation.** Set `flow[c] = rain(c)` (mapgen4 uses moisture²), then iterate `order` in reverse and add `flow[c]` to `flow[receiver[c]]`. River cells: `flow > threshold`. Width from flow.
4. **Waterfalls and rapids.**
   - Every river edge c → receiver with L(c) > L(receiver) is a **waterfall** of 12·ΔL blocks. Place it on the cliff column between the two cells.
   - Dig a 2–3-block plunge pool at the foot. Force the last 1–2 cells before the fall to run roughly perpendicular to the cliff edge so the fall reads clearly.
   - Several consecutive drops become a "staircase falls."
   - Drops of 1–3 blocks (if the terrain has ramps or sub-steps) become rapids.
5. **Pits become lakes ("lake on a terrace, cliffs as shore").** A pit is a connected plateau component at level k whose lowest neighbouring level is s > k (filled[c] > L[c]). Priority-Flood already gives the spill level s and the outlet (the rim cell through which the flood entered). Three policies, chosen by water budget:
   - **(a) Overflowing lake.** If the inflow `flow` into the pit is at least the evaporation demand (∝ area, as in Azgaar's Penman-style rule), "fill" means raising the pit floor to the spill level s and carving a shallow lake bed (2–5 blocks) into it. The water surface sits 1 block below terrace-s ground.
     - Result: a lake sitting on terrace s, with **higher cliffs as its shore** on the enclosed sides and a low flat bank at the outlet.
     - The outflow river leaves from the outlet cell, the only lowest rim, and continues to the next drop as a waterfall.
     - This keeps lakes shallow. A naive fill to the next terrace would flood the whole plateau 12 blocks deep.
   - **(b) Endorheic lake (salt lake or marsh).** If inflow is below the demand, keep the floor at level k. The lake surface is below the spill, 1 block under terrace-k ground, with no outlet. Size it by inflow and evaporation in the Fill–Spill–Merge spirit, discretised to whole blocks.
   - **(c) Breach (gorge).** When a lake is not wanted, carve a 1–2-cell-wide notch (a canyon slot down to level k) through the cheapest rim toward the nearest lower terrace or the sea. Use Lim et al.'s gorge carving or Cordonnier's "carving." Pick the breach with the Cordonnier 2019 MST over passes, where pass cost is the number of levels to cut × length.
6. **Lake chains down a staircase.** Fill–Spill–Merge's depression hierarchy with its geolinks is exactly "lake on k spills via waterfall into lake on k−1."
   - Process lakes in flood order. Carry each lake's surplus (inflow − evaporation) to its outlet and add it to the flow of the downstream lake, so upper lakes feed lower ones.
   - A chain of 2–4 terraced lakes linked by falls becomes a signature vista.
7. **Plateau rule for rivers.** A river never changes level except at a waterfall cell. Within one terrace its water surface is constant (ground − 1). This matches static voxel water (Minecraft's rule of no internal walls within one status is the analog). Different water bodies at different levels are separated by at least one solid block, as Minecraft's barriers are.
8. **Rasterise to blocks.**
   - Turn each coarse river path into a polyline through jittered cell centres and smooth it (Chaikin or Catmull–Rom).
   - Add meanders (wavelength ≈ 11w, radius ≥ 2w), **clipped to stay inside the current terrace component** except at the waterfall crossing point.
   - Carve a channel 1–2 blocks deep, with sand or gravel banks.
   - Lake shorelines: the cliff on the high sides, beach blocks on flush sides.
9. **Floodplain, delta and level 0.** The lowest terrace along a high-order river is the floodplain: widen meanders and add marsh, reeds and the oxbow post-process. At the coast, add a delta fan if flow exceeds the threshold and the coast is concave (Génevaux heuristic), otherwise an estuary funnel.

**Making terraces themselves "make sense" hydrologically**
- Optionally bias terrace placement after hydrology: lower the levels along high-flow paths (incision), so big rivers sit in valleys one level below their surroundings. Geomorphic river terraces are exactly such steps along valleys.
- This is "mountains first, rivers second" (Red Blob's conclusion) plus a final incision pass, rather than deriving all elevation from rivers, which Red Blob found failed.

**Why not run Priority-Flood on H and then quantise?**
- After quantising, a river that was monotone in H can become non-monotone in L at block boundaries, and small pits appear or disappear.
- Running hydrology on L, after quantisation, guarantees consistency. Apply the same monotone clamp along each river path (mapgen4 or Davis style) as a safety net.

**Cost for a 128² grid (inferred)**

| Step | Estimated cost |
|---|---|
| Bucket Priority-Flood | ~0.1–1 ms |
| Accumulation | ~0.05 ms |
| Lake budget (FSM-lite) | <30 ms |
| Optional stream-power pre-pass (100 iterations) | ~0.5–2 s single-thread |
| Block rasterisation of channels | proportional to river length × width |

The whole hydrology stage fits easily within a "seconds" budget in Burst.

### Gaps
- I found no published source (paper, blog, GDC talk) on hydrology for quantised terrace or cliff terrain, and no documentation of how Stonehearth itself generates water. Everything in the Inferences above is design, not reported practice.
- No source gives rules for where natural waterfalls form relative to rock strata (knickpoints) that would translate into terrace placement.
- Barnes' flat-resolution paper (2014), which is directly relevant to rivers crossing flat terraces, was not read.

## 5. Practical implementations and write-ups: Red Blob (mapgen2/mapgen4), Azgaar FMG, Martin O'Leary, Dwarf Fortress, Minecraft 1.18, others

### Takeaway
Shipped or open generators converge on the same recipe: fill or route depressions with a priority queue from the sea, accumulate flow in reverse topological order, and threshold flow into rivers with width from flow. They differ on lakes:
- mapgen4 has none.
- O'Leary fills everything (Planchon–Darboux).
- Azgaar keeps deep depressions as lakes with outlets and evaporation-based closed or salt lakes.
- Dwarf Fortress traces rivers from mountains to the ocean and grows lakes along them.

Minecraft's rivers are not hydrological (sea-level fill), but its aquifers are a production example of stepped local water levels in voxels.

### Cited Findings
**Red Blob Games mapgen4 (2018, updates through 2025)**
- Pipeline: paint mountains, valleys and ocean; then simulate evaporation, wind and rainfall to get biomes and rivers. — [mapgen4 page](https://www.redblobgames.com/maps/mapgen4/)
- Multithreading was added in September 2018 "to make it run acceptably fast," and the river renderer was rewritten on 2025-09-30. — [mapgen4 page](https://www.redblobgames.com/maps/mapgen4/)
- Code steps: `assignDownslope` (priority queue seeded from deep-ocean triangles; each land triangle drains to its discoverer) → `assignMoisture` (each triangle averages the rainfall of its three corner regions) → `assignFlow` (reverse `t_order`; trunk elevation lowered to match a lower tributary). No lake representation. — [mapgen4 map.ts](https://raw.githubusercontent.com/redblobgames/mapgen4/main/map.ts)
- Rivers are stored as binary trees with **parent** links in integer arrays. — [simblob, "mapgen4 river representation" (Oct 2018)](https://simblob.blogspot.com/2018/10/mapgen4-river-representation.html)
- Elevation painting used distance fields, about 400 ms to initialise and about 120 ms per regeneration, and was abandoned after user testing. A September 2018 bug hunt found rivers not reaching the ocean, and the CPU→GPU renderer switch made rivers "jagged" until fixed. — [simblob Sept 2018 archive](https://simblob.blogspot.com/2018/09)

**Red Blob river-first experiments (June 2017)**
- Drainage basins grown from the border with noise-ordered BFS, with source/bend/fork triangle types and Strahler widths. — [Red Blob 1723](https://www.redblobgames.com/x/1723-procedural-river-growing/)
- Deriving elevation from the river tree failed. — [Red Blob 1724](https://www.redblobgames.com/x/1724-elevation-from-rivers)

**Martin O'Leary (@unchartedatlas, based on a NaNoGenMo 2015 generator)**
- Irregular points rather than a square grid; Planchon–Darboux depression fill; erosion ∝ slope·√flux with a cap; sea level lowered after erosion. — [mewo2 notes](https://mewo2.com/notes/terrain); [code](https://github.com/mewo2/terrain)

**Azgaar Fantasy Map Generator**
- Depressions are raised iteratively, but deep ones are kept as lakes (v1.62.0). — [v1.62.0](https://raw.githubusercontent.com/Azgaar/Fantasy-Map-Generator/master/docs/updates/v1.62.0/v1.62.0%20-%20River%20System%20Changes.md)
- Lakes track flux, inlets and outlets. Penman-style evaporation from area, temperature and elevation; salt lakes when evaporation exceeds inflow (no outlet); outlet width from flux; lake type changes with precipitation and temperature (v1.6.0). — [v1.6.0](https://raw.githubusercontent.com/Azgaar/Fantasy-Map-Generator/master/docs/updates/v1.6.0/v1.6.0%20-%20Rivers%20and%20Lakes%20Update.md); [changelog](https://github-wiki-see.page/m/Azgaar/Fantasy-Map-Generator/wiki/Changelog)
- Rule of closed lakes (no cell under `height + ELEVATION_LIMIT` reaching ocean or a lower lake). — [DeepWiki (auto-generated summary)](https://deepwiki.com/Azgaar/Fantasy-Map-Generator/2.3-rivers-and-water-features)
- The repository has design docs on meandering and navigable river routes (`docs/prd/meandering-river-routes.md`), which I found but did not read. — [repo tree via GitHub API](https://api.github.com/repos/Azgaar/Fantasy-Map-Generator/git/trees/master?recursive=1)

**Dwarf Fortress**
- Rivers are created by tracing paths from the mountains (which get eroded) to their ends, usually oceans; some form lakes. — [Wikipedia, Dwarf Fortress](https://en.wikipedia.org/wiki/Dwarf_Fortress)
- The world-generation steps include running rivers, forming lakes, fixing river loops, deciding tributaries by flow, and naming rivers. The DF wiki says its step list largely comes from a Gamasutra interview with Tarn Adams. — [DF Wiki 40d:World](https://dwarffortresswiki.org/index.php/40d:World) (page returned HTTP 429; content from search summary)
- Lakes are "grown out at several points along the rivers." — [Gamasutra Q&A with Tarn Adams](https://gamasutra.com/design/q-a-dissecting-the-development-of-i-dwarf-fortress-i-with-creator-tarn-adams) (via search summary)
- In the 2D-to-3D move, Adams said the old "1D" rivers became sparse and hard to find. — [PC Gamer / Gamasutra interviews via search summary](https://pcgamer.com/dwarf-fortress-creator-on-how-hes-42-towards-simulating-existence)

**Minecraft Java 1.18 (Caves & Cliffs II, 2021)**
- Aquifers are "an area with local water level, independent of sea level" and fill noise caves, creating underground lakes and water or lava falls. — [Minecraft.net 1.18 notes](https://www.minecraft.net/article/caves---cliffs--part-ii-out-today-java); [Minecraft Wiki](https://minecraft.wiki/w/Aquifer)
- Detailed mechanics (cell grid, quantised levels, barriers, flowing at boundaries) are in Question 4.
- Rivers and oceans are filled by the global sea-level rule, not by aquifers, so they work whether aquifers are on or off. — [Minecraft Wiki, Aquifer](https://minecraft.wiki/w/Aquifer)

**Others**
- Davis 2026, plate-local rivers:
  - Approach: rivers are traced downhill per tectonic plate on a low-resolution grid, from highlands to coasts, local minima or confluences. Plates are cached lazily and independently, and heights are clamped monotone, then blended with the terrain on demand, for infinite worlds.
  - Not covered: lake handling is not described in the abstract.
  — [arXiv 2610.00301](https://arxiv.org/abs/2610.00301)
- Lim, Tan & Bhojan 2022: tile-grid fluvial erosion with gorge carving and timings. — [arXiv 2210.14496](https://ar5iv.labs.arxiv.org/html/2210.14496)
- A master's thesis on procedural water bodies (Bremen) and a CGI 2022 paper from the same group turned up in searches but were not read. — [thesis PDF](https://cgvr.informatik.uni-bremen.de/theses/finishedtheses/proceduralWaterBodies/JudithBoekersMasterarbeit.pdf); [CGI22 TR](https://cgvr.cs.uni-bremen.de/papers/cgi22/TR.pdf)

### Inferences
- For this project, the mapgen4 pattern is the closest proven template: priority-queue downslope from the sea, `order[]`, reverse accumulation, and a monotone clamp. Add three things to it:
  1. Azgaar-style lakes kept from deep pits, with water-budget-based open versus closed lakes.
  2. Minecraft-style "one water level per body, solid barrier between bodies, flowing blocks only at level changes" as the voxel realisation, mapped onto terraces.
  3. Génevaux-style placement heuristics: mouths in concave coast and spaced apart, junction angles by flow ratio, braided or delta reaches near the coast.
- Dwarf Fortress's "trace rivers from mountains to the sea, then fix loops" is the naive descent approach. Priority-Flood from the sea avoids the loop-fixing step by construction, which is why it is preferred.

### Gaps
- I could not read mapgen4's rendering code (width-from-flow mapping, draw threshold) or the full simblob posts on rainfall and river appearance.
- I could not read Azgaar's current river source (path changed; DeepWiki rate-limited).
- The Dwarf Fortress wiki world-generation page returned HTTP 429.
- Minecraft 1.18 surface-river generation (believed to be biome or noise based, sitting at sea level) was not verified beyond the wiki's statement that rivers are filled by the sea-level rule.
- No GDC talk on game river generation was found in this session.
