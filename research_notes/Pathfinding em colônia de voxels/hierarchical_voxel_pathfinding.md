# Hierarchical and accelerated pathfinding for runtime-edited 3D voxel worlds

Context: Unity DOTS/Burst voxel colony game. Map about 512x512 columns, 16^3 subchunks, walkers with 8 horizontal neighbours, climbs and drops up to 2, ladders and scaffold columns, world edited every second, dozens of agents.

Source note: several primary PDFs were read in full by extracting their text locally:
- Castle Story GDC 2018 slides
- the DHPA* AIIDE 2010 paper
- the Supreme Commander 2 flow-field chapter
- a University of Saskatchewan evaluation of HPA*

The original HPA* PDF (Botea 2004) and the Brewer/Sturtevant 3D voxel benchmark paper returned 404 at their University of Alberta and movingai.com mirrors. Their figures here are secondary or listed as gaps.

---

## Q1. Which approach gives O(1) or cheap unreachability detection plus fast long paths in a constantly edited 3D grid, and what does an update cost when one block changes?

### Takeaway
Shipped games converge on the same answer. They group cells inside fixed chunks or sectors into connected "regions" or "components" using flood fill, then search over the region graph. The region graph gives a reachability answer before any cell-level search, and it serves as the heuristic or corridor for the low-level search.

Castle Story (voxel, GDC 2018) has the best voxel-specific numbers:
- Reachability is a "common parent" test.
- An update costs about 0.1 ms per modified voxel with 6 to 8 hierarchy levels.
- Search visits 100 to 1000 times fewer nodes than A*.

Factorio uses components per 32x32 chunk as a Reverse Resumable A* heuristic. Only tile changes, not entities, touch the abstraction.

Exact HPA*-style entrance graphs with cached intra-cluster distances cost more to update, because a rebuild needs one search per entrance in the cluster.

### Cited Findings

**The problem: plain A* fails slowly on unreachable goals in voxel worlds**
- Castle Story (Sauropod Studio, Benoit Alain, GDC 22 March 2018):
  - When there is no path, A* explores the entire map. Maps with "1 million walkable voxels can take minutes to explore".
  - The CPU table lists regular A* at 1 million explored nodes worst case and "2-3 minutes" average worst-case time, assuming 100 ticks per frame at 60 fps. The slide says "Just testing if a path Exists costs too much!" [Alain GDC 2018 slides](https://media.gdcvault.com/gdc2018/presentations/Alain_Benoit_HierarchicalDynamicPathfinding.pdf)
- Dwarf Fortress wiki: "A*, in edge cases, will search every single tile on the map". The same page says the A* heuristic is admissible. [DF wiki DF2014:Path](https://dwarffortresswiki.org/index.php/DF2014:Path)

**Castle Story's hierarchical dynamic pathfinding (voxel, shipped, GDC 2018)**

Build:
1. Create one node per walkable voxel, meaning a block or terrain voxel with an exposed upper face.
2. Build neighbour connections. "Some connections can require special Permissions: climb up, jump down, etc." Connections "aren't necessarily symmetrical".
3. Divide the world into a larger voxel grid by XYZ position.
4. Form groups of locally interconnected voxels by flood fill and create one parent node per group. The slide's tips: "Neighbor permissions shouldn't be mixed", "No need to be optimal; in doubt, be conservative".
5. Build parent connections by combining the children's connections that leave the group.
6. Repeat until there are L levels.

[Alain GDC 2018 slides](https://media.gdcvault.com/gdc2018/presentations/Alain_Benoit_HierarchicalDynamicPathfinding.pdf)

Path existence:
- Groups are formed by "Increasing Local Connectivity": regions merge if they can connect without leaving their parent cell.
- "In this hierarchy, connected voxels always share a parent." Path existence therefore reduces to finding a common ancestor, which walks up L levels. [Alain GDC 2018 slides](https://media.gdcvault.com/gdc2018/presentations/Alain_Benoit_HierarchicalDynamicPathfinding.pdf)

Update when blocks change:
1. Identify altered voxels, meaning walkability changed or new neighbour connections. Create and destroy nodes.
2. Rebuild connections to and from the altered voxels.
3. Map the altered nodes onto the larger grid.
4. Form new groups and parent nodes.
5. Rebuild parent-level connections. The slide's tip is to keep "a table of grid position to parent nodes".
6. Propagate the changes up through L levels.

On scope, the slides say: "The number of regions to update is roughly constant at each level." "Local changes remain local throughout the hierarchy, but their reach is exponential." Dynamic obstacles such as loose blocks and collapsed structures are excluded from the hierarchy update. [Alain GDC 2018 slides](https://media.gdcvault.com/gdc2018/presentations/Alain_Benoit_HierarchicalDynamicPathfinding.pdf)

Measured costs:

| Measure | Value |
|---|---|
| Update time, one modified voxel | about 0.1 ms, typically (the slide's comparison symbol was lost in text extraction) |
| How update time grows | linearly with hierarchy levels; "6 to 8 levels is a good number" |
| Batching large modifications | "Typically saves 80% to 90% of the update time" |
| Impact on global performance | "Negligible" |
| Initial build | from scratch at game start, O(N) in walkable voxels, each node explored exactly once; about 5 s, about 20% of map loading time |

[Alain GDC 2018 slides](https://media.gdcvault.com/gdc2018/presentations/Alain_Benoit_HierarchicalDynamicPathfinding.pdf)

Search cost:
- Hierarchical: 1000 to 3000 explored nodes worst case and O(log N) best case. Average worst-case time is 0.5 s, against 2 to 3 minutes for A*.
- The 1000 to 3000 figure depends on the number of dynamic obstacles, "usually less than a few hundreds".
- The talk claims it "Beats regular A* by a factor of 100-1000". [Alain GDC 2018 slides](https://media.gdcvault.com/gdc2018/presentations/Alain_Benoit_HierarchicalDynamicPathfinding.pdf)
- The GDC Vault abstract repeats "average of 100 to 1000 times less nodes" and "no offline precomputation". [GDC Vault 1025151](https://gdcvault.com/play/1025151/)

Memory:

| | Nodes, largest maps | Bytes per node | Total |
|---|---|---|---|
| Regular A* | 1 M | 80 B | 80 MB |
| Hierarchy | 1.5 M | 100 B | 150 MB |

The hierarchy figures assume 6 to 8 levels, an average of 3.5 children per parent, and castles of about 10,000 bricks. [Alain GDC 2018 slides](https://media.gdcvault.com/gdc2018/presentations/Alain_Benoit_HierarchicalDynamicPathfinding.pdf)

Search algorithm:
- A* runs over a mixed hierarchy.
- Penalty = kA·Length + kB·Distance(to goal) + GameplayPenalty.
- Each parent has a "Representative Child", which leads recursively to a "Representative Voxel" that should sit near the node's centre.
- Parent connection weight is the sum of the connection weights between representative children.
- Three rules:
  - Rule 1, "Stop Early": explore lower levels as you near the goal, keeping nodes smaller than the goal distance.
  - Rule 2, "Be Pessimistic": descend levels where dynamic-obstacle blockers exist, using an obstacle count for an early out.
  - Rule 3, "Converge Quickly": don't explore child nodes if any of their parents was already explored.

[Alain GDC 2018 slides](https://media.gdcvault.com/gdc2018/presentations/Alain_Benoit_HierarchicalDynamicPathfinding.pdf)

**Factorio (FFF #317, October 2019; abstraction over 32x32 chunks)**

Structure and updates:
- Each 32x32 chunk is split into components of mutually reachable tiles, and each component becomes one abstract node.
- Only terrain counts: water is impassable, land passable, and entities are ignored.
- Only the components of perimeter tiles need storing, because connectivity to neighbouring chunks depends only on edge tiles.
- Entity placement and removal do not change the abstraction. Only tile changes such as landfill trigger updates, and they are far rarer than entity placement. [FFF-317](https://www.factorio.com/blog/post/fff-317)

Search:
- The abstract search does not produce the route. It supplies the heuristic to the base A*.
- It runs backwards from the goal as "Reverse Resumable A*". Its nodes are kept so later heuristic queries resume it.
- Because the heuristic is only a suggestion, the base search can deviate to avoid entities such as cliffs.
- After the change, searches take "only a few ticks". [FFF-317](https://www.factorio.com/blog/post/fff-317)

**Factorio pathfinder runtime knobs (current Lua API, `PathFinderMapSettings` defaults)**

Time slicing and request admission:
- `max_steps_worked_per_tick` = 1000 nodes, `max_work_done_per_tick` = 8000.
- `max_clients_to_accept_any_new_request` = 10 per tick. `max_clients_to_accept_short_new_request` = 100.
- `direct_distance_to_consider_short_request` = 100 tiles. `short_request_max_steps` = 1000, after which a short request is rescheduled as long. `short_request_ratio` = 0.5 of steps per tick.
- `overload_levels` {0, 100, 500} map to work multipliers {2, 3, 4}.

Bidirectional search and termination:
- `fwd2bwd_ratio` = 5: one backward step per 5 forward steps; the minimum of 2 makes it symmetric. This means the base search is bidirectional.
- `goal_pressure_ratio` = 2, a weighted heuristic.
- `min_steps_to_check_path_find_termination` = 2000.
- `start_to_goal_cost_multiplier_to_terminate_path_find` = 2000: the search gives up when the steps taken exceed the initial estimate by this factor.

Caching, including a negative cache:
- `use_path_cache` = true. `short_cache_size` = 5, `long_cache_size` = 25.
- A path is cacheable when it is at least 10 tiles long (short cache) or 30 tiles (long cache), and when at least 50 steps were spent finding it.
- A cached path is accepted if its start lies within 0.2 and its end within 0.15 of the path distance from the requested start and end.
- The negative cache answers failed queries. Its accept ratios are 0.3, and entry scores decay every 20 ticks (`negative_path_cache_delay_interval`).

[Factorio Lua API: PathFinderMapSettings](https://lua-api.factorio.com/latest/concepts/PathFinderMapSettings.html)

**HPA* family and incremental cluster updates**

HPA* (Botea, Müller, Schaeffer, Journal of Game Development 1(1), 2004):
- The headline claim: "up to 10 times faster" than highly optimised A*, with paths "within 1% of optimal". This is quoted via a secondary summary; the original PDF returned 404 at its University of Alberta mirror. [Paper summary](https://bengravell.github.io/knowledge-base/papers/2004_botea_near_optimal_hierarchical_path_finding/); [papersdb entry](https://papersdb.cs.ualberta.ca/~papersdb/view_publication.php?pub_id=585)

DHPA* / SHPA* (Kring, Champandard, Samarin, AIIDE 2010):
- Runtime updates in HPA*: "the build algorithm runs locally on the damaged clusters, and reconstructs the abstract nodes and portions of the cache corresponding to the damaged clusters."
- In DHPA*, a change inside a cluster recomputes that cluster's cache. Inter-cluster edges are rebuilt only when border cells change. This part of the text was only partly extracted.
- HPA* "SG effort": connecting the start or goal into a cluster costs one A* per abstract node in that cluster, for example 4 A* searches for 4 entrances.
- DHPA* removes the SG effort. Each cell caches its distance and next hop to every abstract node of its own cluster. Search starts from all abstract nodes of the start cluster and stops at any node of the goal cluster.
- Memory: the HPA* cache is O(n²c²) and the DHPA* cache O(n³c²), a factor of n more. The worst case is 2n abstract nodes per cluster.
- On the largest map with cluster size 10: DHPA* used 809 clusters and 547,441 cache entries, about 4.2 MB at 8 bytes per entry; HPA* used 36,488 entries, 142 KB. Entries can be compressed to 3 bytes each.

[Kring et al., AIIDE 2010](https://cdn.aaai.org/ojs/12397/12397-52-15925-1-2-20201228.pdf)

DHPA* results (120 Baldur's Gate maps, 50x50 to 320x320):
- Search: up to about 11 times faster than HPA* (best case, paths across 2 clusters), 1.9 times faster on average, and less than 1% more suboptimal than HPA*. SHPA* (static worlds only): up to about 5 times faster, 1.3 times on average, at most 6.7% and on average 1.8% suboptimal.
- Searches per rebuild: HPA* wins with 20 or fewer searches per rebuild, DHPA* with more than 20. The test used 2x2 dynamic obstacles covering 2% of the map.
- Total build time across all clusters was about 20 to 37 s for cluster sizes 5, 10 and 20, which gave 32,044, 10,121 and 3,338 clusters. HPA*'s build was "marginally faster".
- The paper cites Botea: multiple abstraction levels "are more difficult to implement and show diminishing performance gains".

[Kring et al., AIIDE 2010](https://cdn.aaai.org/ojs/12397/12397-52-15925-1-2-20201228.pdf)

**Other region and connectivity approaches in shipped or published colony and RTS games**

- Supreme Commander 2, flow-field tiles (Emerson, *Game AI Pro* chapter 23, 2013):
  - Structure: 1x1 m grid squares in 10x10 sectors. Portal windows cross sector boundaries, and each portal centre is a node in a graph whose edges link pathable portals in the same sector.
  - Updates: changing walls or hills marks the sector's cost field and portals dirty. "The portal graph is rebuilt for nodes that are on the borders of the dirty sectors as well as their neighbors", and then the affected paths are rebuilt.
  - Search: path requests run "merging" A* over the portal graph, where later requests merge into earlier portal paths. [Emerson, Game AI Pro ch. 23](http://www.gameaipro.com/GameAIPro/GameAIPro_Chapter23_Crowd_Pathfinding_and_Steering_Using_Flow_Field_Tiles.pdf)
- RimWorld (unofficial internals write-up):
  - A region is a 12x12 block of cells. Districts are connected regions of the same type, and rooms are districts joined through portal regions such as doors.
  - When a wall or door changes, new regions are flood-filled, attached to districts, and districts are combined into rooms by DFS. The pipeline must run identically on all multiplayer clients. [RimWorld Internals: region system](https://devizomb.github.io/Rimworld-Internals/themen-en/ri-11-region-system.html)
  - A Reddit thread quotes a 2013 developer email saying RimWorld paths "at the region level first". This is secondhand and disputed in the same thread. [Reddit mirror](https://red.127.pp.ua/r/RimWorld/comments/1jvtdzg/what_is_this_pathfinding/mme19cn/?context=3)
- Dwarf Fortress (community and bug-tracker sources, not developer statements):
  - Each map block keeps a "walkable" connectivity-group field, a signed 16-bit value.
  - DFHack can show a dwarf's pathability group. Reports describe digging or building isolating tiles, and newly dug tiles getting a unique group ID each until merged. [DF bug tracker (example report)](https://dwarffortressbugtracker.com/view.php?id=12894); [DF2014 Talk:Path](https://www.dwarffortresswiki.org/index.php/DF2014_Talk:Path)
- Jon Ureña's blog, November 2018, 3D 64x64x8 map:
  - Sectors are 16 tiles per dimension, 16x16x8 here. Each sector is split into accessible regions, and high-level routes run through region centres of mass.
  - Checking reachability means looking up "about 10 to 20 region centers instead of thousands of tiles". Low-level legs are about 20 tiles each.
  - Before this, some requests had to stop after 300 tile checks to avoid blocking the main thread. [Ureña: Sectorizing a 3D map](https://www.goodreads.com/author_blog_posts/17574318-sectorizing-a-three-dimensional-map); [Ureña: Hierarchical pathfinding](https://www.goodreads.com/author_blog_posts/17641959-hierarchical-pathfinding)
- Dragon Age: Origins (Sturtevant 2007) is cited, together with Castle Story, as a shipped use of sector/region abstraction over a grid. Castle Story is called the voxel case. This comes from a search-result summary of the paper. [Sturtevant 2019 DWA paper](https://webdocs.cs.ualberta.ca/~nathanst/papers/sturtevant2019dwa.pdf)

**Minecraft-family limits: budgets, not unreachability proofs**

- Baritone:
  - Stopping rules: a search ends at the goal, on timeout, or at the edge of loaded or cached chunks. If the best node sits at the chunk edge more than 50 times, the search exits early.
  - Timeouts: `primaryTimeoutMS` = 500 applies once a path exists. `failureTimeoutMS` = 2000 is the hard cap when no path is found. The plan-ahead versions are 4000 and 5000 ms.
  - Fallback: "incremental cost backoff" picks the best partial node at least 5 blocks from the start.
  - Heuristic and limits: `costHeuristic` = 3.563, which keeps paths optimal at or below the walk cost. `pathingMaxChunkBorderFetch` = 50. `maxCostIncrease` = 10 triggers a recalculation during execution.
  - Chunk cache: a simplified 2-bit-per-block format (AIR, SOLID, WATER, AVOID), kept in RAM and optionally on disk. `pruneRegionsFromRAM` drops regions more than 1024 blocks away.
  - The docs describe no explicit handler for unreachable goals.

  [Baritone FEATURES.md](https://github.com/cabaletta/baritone/blob/master/FEATURES.md); [Baritone Settings.java](https://github.com/cabaletta/baritone/blob/master/src/api/java/baritone/api/Settings.java)
- Vanilla Minecraft mobs (per a reimplementation PR, not decompiled source):
  - The PathFinder's visited-node cap is max(follow range, required path length) × 16. A villager with follow range 16 and required length 48 gets 768 nodes. An unreachable target simply exhausts the budget. [Horizon PR #1537](https://github.com/horizon-rust/horizon/pull/1537); [Obsidian PR #779](https://github.com/ObsidianMC/Obsidian/pull/779)

**Incremental search (D* Lite / LPA*)**

- LPA*, D* and D* Lite propagate cost changes only to states on the search tree whose g-values are no longer optimal. D* Lite builds on LPA* and is at least as efficient as D* in the original experiments (Koenig & Likhachev, AAAI 2002). [D* Lite paper](https://cse-robotics.engr.tamu.edu/dshell/cs625/aaai02b.pdf); [GD* arXiv 2022 (background section)](https://www.arxiv.org/pdf/2210.12851)
- Truncated LPA* and Truncated D* Lite trade bounded suboptimality for faster replanning. [Aine & Likhachev, AIJ 2016](https://www.cs.cmu.edu/~maxim/files/truncatedincsearch_aij16.pdf)
- I found no shipped colony or voxel game that uses D* Lite for many agents.

### Inferences
- For the target game, the cheapest reachability check is a region graph (Factorio, Castle Story, RimWorld, Dwarf Fortress, Ureña) with a global component label per region.
  - The query is then two lookups: cell to region ID, then region to component ID. That is O(1).
  - Castle Story's "common parent" hierarchy is the multi-level variant, at O(L).
  - Exact HPA* entrance graphs with intra-cluster distance caches do not give O(1) reachability by themselves. They also update more slowly, with one Dijkstra or A* per entrance in each damaged cluster (DHPA* paper).
- Estimated update cost per block change. This is an extrapolation, not measured.
  - Re-flood-fill the 16^3 subchunk or subchunks whose standability or edges changed. A block edit at height z can change standability and headroom of cells a few blocks above or below, and climb/drop edges reach ±2. So a change near a face or corner can touch up to about 2 to 8 neighbouring clusters, in rare cases.
  - Flood-filling 4096 cells with about 10 to 26 neighbour checks each is roughly 50k to 100k simple operations. In Burst that is plausibly tens of microseconds, consistent with Castle Story's ~0.1 ms per voxel for a deeper 6 to 8 level hierarchy.
  - Recomputing global component labels can be a BFS over the whole region graph, a few thousand to tens of thousands of nodes. Alternatively, union on merges and do a local re-label only when a region splits.
- Batch edits per tick or per second, and process each dirty cluster once. Castle Story reports batching saves 80 to 90% of update time. With edits every second this removes most of the "update storm" risk.
- Following Factorio, keep only the "hard" world (solid or air, standable) in the abstraction. Handle soft or dynamic blockers in the low-level search or with pessimistic descent (Castle Story Rule 2). Examples of soft blockers: doors, other agents, items, blueprint ghosts, temporary scaffolds.
- Factorio's bidirectional base search (`fwd2bwd_ratio` = 5) and its negative cache are cheap ways to fail fast when the goal sits in a small enclosed pocket: the backward search exhausts quickly. A component-label check makes this mostly redundant for walk-only reachability. It still helps for costs or blockers not modelled in the abstraction.
- D* Lite keeps per-agent search state (g and rhs per expanded state). With dozens of agents, distinct goals, and edits anywhere in the world, that state and its repair work scale poorly. This is an inference, not from a source. Region-level replanning plus local path mending, as Castle Story does, fits colony games better.

### Gaps
- I could not get the original HPA* text, so entrance width and transition placement are not verified here. Background knowledge says: transitions placed in the middle of an entrance, or two at its ends when it is 6 or more cells wide; 10x10 clusters on 512x512 maps.
- Factorio "unit groups" and earlier path-cache FFF posts were not fetched. FFF-317 does not cover time slicing, caching or unit groups; the Lua API defaults above do.
- No primary source gives Dwarf Fortress's update algorithm for connectivity groups, and no Tarn Adams statement was found. RimWorld's "Reachability at last" blog post (Tynan Sylvester, 2013) was not opened.
- No measured Burst or DOTS numbers for flood-fill re-clustering of a 16^3 chunk were found. The estimate above is mine.
- Vintage Story, Teardown, Space Engineers and 7 Days to Die internals:
  - No primary sources for any of them.
  - 7 Days to Die: only staff comments on a devtracker (zombies draw on a shared map of the surroundings) and an unofficial wiki cost table (walk 1, concrete about 50, steel about 100). [devtrackers 7DTD](https://devtrackers.gg/7-days-to-die/p/d15f3097-so-what-would-you-have-the-ai-do); [7d2d wiki (unofficial)](https://wiki.7d2d.net/basics/base-defense-and-ai-pathing.html)
  - Veloren: a 2019 devblog describes a three-tier plan (A*, a chunk-level layer, a macro layer still in progress). Only a search summary was seen. [This Week In Veloren 45](https://veloren.net/devblog-45/)

---

## Q2. Typical cluster sizes for voxel worlds, and how vertical connections (climbing up to 2, ladders, scaffolds) are represented in the abstract graph

### Takeaway
Reported cluster sizes run from 10x10 to 32x32 in 2D:
- HPA* experiments: 10x10, sometimes 5 or 20.
- Supreme Commander 2: 10x10 sectors.
- RimWorld: 12x12 regions.
- Factorio: 32x32 chunks.
- A 3D colony prototype: 16x16x8 sectors.

Castle Story uses a multi-level grid of about 3.5 children per parent, with 6 to 8 levels.

Every source that handles vertical movement treats climbs, drops, ramps and ladders as ordinary low-level neighbour edges, possibly directed and carrying permission flags. Regions are then flood-filled along those edges, so vertical movement needs no special node type at the abstract level. Two warnings from the sources:
- Do not split regions at elevation changes (Ureña's bug).
- Do not mix permission types inside one region (Castle Story).

### Cited Findings

**Sizes**
- HPA*: clusters of b×b cells; b = 10 gives 10x10 at level 1 and 20x20 at level 2. Evaluations used b = 5 and b = 10. With b = 10, "constructing 2 levels above the original terrain was a good trade-off", and with b = 5, 3 levels. "Short hierarchies are preferred for HPA". [U. Saskatchewan HPA* evaluation](https://www.cs.usask.ca/ftp/pub/horsch/hpa.pdf)
- DHPA* tested cluster sizes 5, 10 and 20 and used 10 for its main experiments. In a 10x10 cluster, a cache entry fits in 3 bytes: path length up to 100 with 2 decimal digits, plus a 3-bit next-direction index for 8 directions. [Kring et al., AIIDE 2010](https://cdn.aaai.org/ojs/12397/12397-52-15925-1-2-20201228.pdf)
- Factorio: 32x32 tile chunks, one abstract node per connected component of each chunk. [FFF-317](https://www.factorio.com/blog/post/fff-317)
- Supreme Commander 2: 10x10 m sectors of 1 m squares. Cost fields are 8-bit (255 = wall), integration fields 24-bit, flow fields 8-bit. Clear sectors share one static "all ones" cost field. [Emerson, Game AI Pro ch. 23](http://www.gameaipro.com/GameAIPro/GameAIPro_Chapter23_Crowd_Pathfinding_and_Steering_Using_Flow_Field_Tiles.pdf)
- RimWorld: 12x12 regions. [RimWorld Internals](https://devizomb.github.io/Rimworld-Internals/themen-en/ri-11-region-system.html)
- Ureña's 3D prototype: 16 tiles per dimension, so 16x16x8 on a 64x64x8 map. [Ureña 2018](https://www.goodreads.com/author_blog_posts/17574318-sectorizing-a-three-dimensional-map)
- Castle Story: a multi-level XYZ grid with an average of 3.5 children per parent and 6 to 8 levels. That suggests roughly 2x2x2 subdivision per level, but the slide shows no exact cell size. [Alain GDC 2018](https://media.gdcvault.com/gdc2018/presentations/Alain_Benoit_HierarchicalDynamicPathfinding.pdf)
- Baritone caches whole Minecraft chunks at 2 bits per block, grouped into regions. Cached regions more than 1024 blocks away can be pruned from RAM. [Baritone Settings.java](https://github.com/cabaletta/baritone/blob/master/src/api/java/baritone/api/Settings.java)
- Veloren's 2019 plan describes a chunk-level layer with 100-block chunks in its example of a 500-block ocean crossing. Only a search summary was seen. [This Week In Veloren 45](https://veloren.net/devblog-45/)

**Vertical connections**
- Castle Story:
  - Nodes exist only on walkable voxels, meaning those with an exposed upper face, so node count scales with surface, not volume.
  - Neighbour connections carry permissions ("Climb up, jump down, etc.") and can be asymmetric. Parent connections are the union of the children's outgoing connections.
  - Branch permissions are a bitmask that filters `AvailableNeighbors` per request. "Neighbor permissions shouldn't be mixed" when forming groups.
  - The listed limitations: "Larger units: possible, but at a cost". "Digging units: don't fill the entire terrain with nodes!" "Flying units: requires new rules".

  [Alain GDC 2018](https://media.gdcvault.com/gdc2018/presentations/Alain_Benoit_HierarchicalDynamicPathfinding.pdf)
- Ureña: the first attempt created a new region at every elevation change, which was wrong because "walking agents can use the ramps to move up and down". The fix: a tile's reachable neighbour counts as internal if it lies in the same sector, whatever its height. Sector edges are tracked as open or closed per direction, including diagonals and up/down. Each tile stores, per movement capability (walk, swim shallow, swim deep, fly), whether an agent can move straight, up, down, straight up or straight down. [Ureña: Sectorizing](https://www.goodreads.com/author_blog_posts/17574318-sectorizing-a-three-dimensional-map); [Ureña: Hierarchical pathfinding](https://www.goodreads.com/author_blog_posts/17641959-hierarchical-pathfinding)
- Baritone shows the edge types a voxel walker needs, all as low-level moves with costs in ticks:
  - falls of up to 3 blocks onto solid ground (`maxFallHeightNoWater` = 3)
  - parkour jumps over 1 to 3 block gaps (off by default)
  - pillaring and placing blocks (`blockPlacementPenalty` = 20)
  - ladders and vines, up and down
  - doors and fence gates

  [Baritone FEATURES.md](https://github.com/cabaletta/baritone/blob/master/FEATURES.md); [Baritone Settings.java](https://github.com/cabaletta/baritone/blob/master/src/api/java/baritone/api/Settings.java)
- HAA* (Harabor & Botea, IEEE CIG 2008, pp. 258–265): one abstract graph serves agents of different sizes and terrain-traversal capabilities. Each tile is annotated with clearance, a distance-to-obstacle measure, and abstract edges carry the clearance and capability they support. The authors report near-optimal paths, "an exponential reduction in effort over low-level search", and storage that is "a fraction" of the original grid map. [ANU research portal: HAA*](https://researchportalplus.anu.edu.au/en/publications/hierarchical-path-planning-for-multi-size-agents-in-heterogeneous/); [Harabor pathfinding page](https://users.cecs.anu.edu.au/~dharabor/pathfinding.html); [CSDN repost of CIG'08 talk (secondary)](https://blog.csdn.net/c30gcrk/article/details/4208000)
- Nav3D (an Unreal Engine 5 sparse-voxel-octree plugin, for flying agents) rebuilds per chunk and links chunks automatically with portal mapping. It is relevant to dynamic chunk updates, not to climbing walkers. [Nav3D GitHub](https://github.com/darbycostello/Nav3D)

### Inferences
- Two cluster shapes are natural for this map. Neither is validated by a source for this exact setup.
  - **Option (a): 16x16 full-height columns.** 32x32 = 1024 clusters. Ladders, scaffold columns and 2-block climbs stay inside one cluster, and only 4 side faces plus diagonals cross cluster edges. The catch is the rebuild: re-flood-filling a 16x16xH column touches more cells, though only standable cells become nodes, which is Castle Story's trick.
  - **Option (b): 16^3 subchunks.** 32x32xH/16 clusters, 8192 if the world is 128 tall. These match the existing chunk and mesh dirtiness, so rebuild work is smaller. Vertical edges (climb, drop and ladder segments crossing a y boundary) then become ordinary inter-cluster links on the top and bottom faces.

  Both work as long as climb, drop and ladder moves are ordinary edges in the flood fill and in the inter-cluster link scan.
- In the region (component) graph:
  - A region is a set of standable cells connected by the agent's move set: 8 horizontal neighbours with dz ∈ [-2, +2], plus ladder and scaffold vertical moves.
  - An abstract edge joins two regions in neighbouring clusters if any low-level move crosses between them.
  - A ladder is just a chain of standable or "climbable" cells with up/down edges. Ladders crossing a 16-block boundary produce a top/bottom-face link.
- If climb and drop limits are both 2 and no one-way moves exist, every edge is symmetric. Plain undirected component labels are then exact. If one-way moves appear (drops larger than climbs, one-way doors, jump-down-only ledges), reachability needs strongly connected components or a directed reachability check. Castle Story notes its connections "aren't necessarily symmetrical" and advises being conservative.
- Agent clearance (headroom needed above a standable cell, and whether a climb needs extra headroom) belongs in the standability or edge test, or as an HAA*-style clearance annotation if agents differ in size. A single colonist size keeps things simple: one boolean "standable for this agent class" per cell.

### Gaps
- None of the sources gives measured trade-offs between column clusters and cubic clusters for walkers in voxel worlds. The Brewer & Sturtevant 2018 voxel benchmark paper (SoCS 2018, Warframe-derived 3D maps) returned 404 at movingai.com, so its numbers could not be checked.
- Castle Story's exact base cell size per level is shown only in images; the extracted text gives only "3.5 children per parent" and 6 to 8 levels.
- No source found describes how Minecraft's vanilla navigation or Vintage Story models ladders in any abstraction. Vanilla mob pathfinding appears to be flat A* with a node budget.

---

## Q3. Reported speedups and pitfalls (suboptimal paths, refinement cost, update storms), plus where JPS, flow fields, bidirectional search and incremental search fit

### Takeaway
Reported speedups:
- HPA*: up to 10 times faster than A*, within 1% of optimal after smoothing on uniform grids.
- DHPA*: up to 11 times faster than HPA*, with large memory overhead.
- Castle Story: 100 to 1000 times fewer nodes than A*.
- JPS+ (JPS with precomputed jump distances) and goal bounding: an order of magnitude or more on uniform-cost grids.

Main pitfalls:
- Abstract paths are suboptimal, worse with non-uniform costs such as climb costs: HPA*'s smoothing ignores weights.
- Start/goal insertion and refinement costs.
- Path invalidation after edits.
- Memory blow-up from caches.

JPS assumes uniform-cost grids and does not fit climb-cost and ladder movement without the newer weighted variant. Flow fields pay off when many agents share a goal.

### Cited Findings

**Path-quality pitfalls**
- Castle Story:
  - "Not all paths are optimal". Parent weights are approximations; only base weights are fine-tuned.
  - Path error = hierarchical length estimate − refined length. For important short paths, re-request with a lower hierarchy constraint.
  - Listed limitations: "Path optimality failures: weights are too extreme, too subtle", "Hackish diagonals", "Still a performance bottleneck".
  - Refinement does not try to reach representative children; it finds the shortest subpath from node A to any child of node B.

  [Alain GDC 2018](https://media.gdcvault.com/gdc2018/presentations/Alain_Benoit_HierarchicalDynamicPathfinding.pdf)
- HPA* on weighted terrain (University of Saskatchewan evaluation):
  - The path smoothing proposed by Botea et al. "does not consider edge costs" and "may force the path through a region of high cost edges".
  - With b = 5, a path quality of 90% or better occurred in fewer than 50% of trials on 5 of 6 Brodatz terrains. b = 10 did better, with 3 of 6 terrains at 90% or better more than half the time.
  - Larger clusters give the abstraction "more flexibility".

  [U. Saskatchewan HPA* evaluation](https://www.cs.usask.ca/ftp/pub/horsch/hpa.pdf)
- DHPA* trades optimality for speed: searching for "any abstract node of the goal cluster" adds suboptimality, since the first goal-cluster node reached may not lie on the optimal path. SHPA* reaches up to 6.7% suboptimal. [Kring et al., AIIDE 2010](https://cdn.aaai.org/ojs/12397/12397-52-15925-1-2-20201228.pdf)
- Factorio avoids abstract-path suboptimality by using the abstraction only as a heuristic for the real base A*. The base search can deviate around entities. [FFF-317](https://www.factorio.com/blog/post/fff-317)

**Refinement cost and lazy refinement**
- HPA*'s SG effort costs one A* per abstract node in the start and goal clusters. DHPA* removes it with per-cell caches, at O(n) times the memory (4.2 MB against 142 KB in their example). [Kring et al., AIIDE 2010](https://cdn.aaai.org/ojs/12397/12397-52-15925-1-2-20201228.pdf)
- Castle Story's "Path Unrolling":
  - "Characters don't need to know their entire path"; refinement is deferred "to the last minute".
  - Animations need 2 to 3 nodes of look-ahead. Best case is "Log(N) steps to get the Path", which spreads refinement cost over execution time.
  - "Finding a path takes a few milliseconds. Navigating a path takes seconds/minutes." [Alain GDC 2018](https://media.gdcvault.com/gdc2018/presentations/Alain_Benoit_HierarchicalDynamicPathfinding.pdf)

**Invalidation after edits (the colony-game update storm)**
- Castle Story:
  - Characters validate their path while walking. On invalidation they try "Path Mending": a patch subpath that reconnects within a distance limit, with A* penalty = weight added − weight saved and penalties on voxels other agents are about to enter. Otherwise they stop and repath.
  - Destroyed nodes are pooled, and a node's "birth timestamp" is compared with the path's timestamp to detect outdated nodes.
  - Cheaper search modes: breadth-first, no dynamic-obstacle test, reachability only, iteration caps, fixed volume, path-length limits.
  - "Large terrain modifications can be Batched together."

  [Alain GDC 2018](https://media.gdcvault.com/gdc2018/presentations/Alain_Benoit_HierarchicalDynamicPathfinding.pdf)
- Supreme Commander 2: a dirty sector rebuilds the portal-graph nodes on its border and its neighbours', then "the paths that were affected by those changes are rebuilt". Moving goals rebuild only the goal's flow field, and most other fields come from the cache. [Emerson, Game AI Pro ch. 23](http://www.gameaipro.com/GameAIPro/GameAIPro_Chapter23_Crowd_Pathfinding_and_Steering_Using_Flow_Field_Tiles.pdf)
- Baritone: if a movement's cost rises by more than `maxCostIncrease` = 10 between planning and execution, the movement is cancelled and the path recalculated. `costVerificationLookahead` = 5 stops short of newly impassable spots. [Baritone Settings.java](https://github.com/cabaletta/baritone/blob/master/src/api/java/baritone/api/Settings.java)
- RimWorld's region rebuild after wall or door changes must run deterministically on all multiplayer clients. [RimWorld Internals](https://devizomb.github.io/Rimworld-Internals/themen-en/ri-11-region-system.html)

**Jump Point Search**
- JPS was designed for uniform-cost grids. In the JPSW paper's words, JPS is "limited to uniform cost maps with only traversable or non-traversable tiles". A straightforward extension to weighted grids "incurs substantial overhead costs". JPSW (Carlson, Harabor, Stuckey et al., AAAI 2023) uses a tie-breaking policy to prune symmetric regions on weighted grids. [JPSW, AAAI 2023](https://ojs.aaai.org/index.php/AAAI/article/view/26458); [JPSW PDF](https://people.eng.unimelb.edu.au/pstuckey/papers/wjps.pdf)
- JPS+ and goal bounding:
  - A search summary attributes to Carlson, Harabor and Stuckey the claim that JPS+ cuts search time by about an order of magnitude but needs O(N²) preprocessing. The O(N²) figure most likely belongs to goal bounding, not to JPS+'s jump-distance table; unverified.
  - Goal bounding is unveiled in Steve Rabin's GDC AI Summit talk "JPS+: Over 100x Faster than A*". The "100x" is the talk's title, not a benchmark.
  - Storing goal-bounding data only at jump points saves "up to orders of magnitude in preprocessing time and space" (Hu, Harabor, Qin, Yin, JAIR 2021).
  - Precomputed tables must be rebuilt when the map changes.

  [JAIR: Goal Bounding and JPS](https://jair.org/index.php/jair/article/view/12255); [JPS+ with Goal Bounding repo](https://github.com/kongnanlive/JPSPlusWithGoalBounding)

**Flow fields / Dijkstra maps for many agents with shared goals**
- Supreme Commander 2:
  - Per sector, there are a cost field (8-bit), an integration field (24-bit: 16-bit cost plus 8 flag bits, optionally a 32-bit float) and a flow field (8-bit: 4-bit direction index plus 4 flags).
  - A request first runs merging A* over portals, then submits a flow-field request per portal on the path. The integrator runs a wavefront out to walls or sector borders.
  - The flow-field cache keys fields by portal window, and fields can be prebuilt to disk. A line-of-sight pass lets agents head straight to the goal when visible.
  - The approach was motivated by about a thousand units colliding and constant path rebuilding in Supreme Commander 1.

  [Emerson, Game AI Pro ch. 23](http://www.gameaipro.com/GameAIPro/GameAIPro_Chapter23_Crowd_Pathfinding_and_Steering_Using_Flow_Field_Tiles.pdf)
- Photon Quantum's flow-field add-on describes the technique as suitable for many units with a shared destination on grids. It uses portals between controllers, and notes that more portals give better precision at higher CPU cost. [Photon Quantum flow fields](https://doc.photonengine.com/quantum/v3/addons/flow-fields/overview)
- A Unity voxel project (VRoxel) uses flow fields over voxel terrain and suggests HPA* for larger voxel spaces. [Flow field navigation over voxel terrain](https://medium.com/@willdavis84/flow-field-navigation-over-voxel-terrain-d4067b4c0e4b)
- 7 Days to Die, per staff comments on a devtracker: zombies draw routes from a shared map generated from their surroundings rather than each building its own. [devtrackers 7DTD](https://devtrackers.gg/7-days-to-die/p/d15f3097-so-what-would-you-have-the-ai-do)

**Bidirectional search and early termination**
- Factorio's base pathfinder:
  - It interleaves backward steps with forward steps (`fwd2bwd_ratio` = 5) and inflates the heuristic (`goal_pressure_ratio` = 2).
  - It terminates when the steps taken exceed 2000 times the initial estimate, after at least 2000 steps.
  - It caps work per tick (1000 nodes per tick, 8000 work units).
  - It keeps a negative cache for failed queries.

  [Factorio Lua API](https://lua-api.factorio.com/latest/concepts/PathFinderMapSettings.html)
- Baritone uses wall-clock budgets (500 ms after a path exists, 2000 ms hard cap) and, on timeout, a best-partial-path backoff. [Baritone FEATURES.md](https://github.com/cabaletta/baritone/blob/master/FEATURES.md); [Baritone Settings.java](https://github.com/cabaletta/baritone/blob/master/src/api/java/baritone/api/Settings.java)

### Inferences
- For walkers with climb costs and ladders, JPS and JPS+ are a poor fit:
  - Moves are non-uniform (climb and drop costs, ladder moves) and not planar (dz ∈ [-2, +2]), which breaks JPS's symmetry assumptions.
  - JPS+ tables would be invalidated by edits every second.
  - JPSW handles weights but with added complexity and no voxel or climb support shown.

  A region-graph heuristic (Factorio) or a corridor plus local A* gives the long-range speedup without these assumptions.
- Flow fields or Dijkstra maps suit shared goals or nearest-of-many queries: stockpiles, the nearest food or bed, rally and flee points. One multi-source Dijkstra over the region graph, or over the cells of the relevant clusters, serves all agents. Cache it per (goal set, cluster), and invalidate by cluster version as Supreme Commander 2 does with dirty sectors. For dozens of agents with distinct job targets, per-agent A* refined inside a region corridor is cheaper.
- Recommended pipeline for this game, assembled from the sources above:
  1. Look up the component label: O(1) reachability.
  2. Run A* over the region graph with representative-cell distances. This gives the corridor and a cost estimate.
  3. Refine with low-level A* restricted to the corridor clusters plus a one-cluster margin, lazily and a few clusters ahead (Castle Story's unrolling).
  4. Validate per step, using cluster version stamps against the path's stamp (Castle Story's birth timestamps).
  5. On invalidation, mend locally within a distance limit before repathing globally.
  6. Rebuild dirty clusters in a batched Burst job once per tick or edit cycle, then relabel components.
  7. Use time-sliced per-tick search budgets with short and long request queues, as Factorio does.
- An "update storm" with edits every second is bounded by the number of distinct dirty clusters per batch, not by the number of edited blocks. Agents only repath if their corridor crosses a cluster whose version changed. Sources: Castle Story batching, Supreme Commander 2 dirty sectors.
- Path quality: on weighted voxel terrain, expect abstract-path errors of up to several percent or more (University of Saskatchewan data on weighted terrain). Mitigations:
  - Use the abstraction only as heuristic or corridor and refine with true costs (Factorio).
  - Re-request at a lower level for short or important paths (Castle Story).
  - Make clusters larger rather than smaller (University of Saskatchewan: b = 10 beat b = 5).

### Gaps
- PRA* (Sturtevant & Buro, AAAI 2005; partial refinement through clique abstraction with a corridor) was not fetched, so I have no sourced numbers on its speed or quality. Its relevance to dynamic voxel maps is unverified. Sturtevant's later Dragon Age: Origins sector abstraction (AIIDE 2007, "Memory-efficient abstractions for pathfinding") is cited in the DHPA* references, but its numbers were not retrieved.
- The original Harabor & Grastien 2011 JPS paper and any 3D JPS variant for 26-connected voxels were not retrieved. No source found tests JPS with climb or ladder moves.
- HAA*'s experimental tables (exact speedups and memory) could not be read; only the abstract-level claims are cited.
- Red Blob Games / Amit Patel material and the GDC Dwarf Fortress-style pathfinding talks were not fetched in this pass.
- No published Unity DOTS or Burst benchmark for hierarchical voxel pathfinding was found.
