# Work-target selection and unreachable goals in colony sims and RTS games (many workers, many candidate goals)

Scope note: research done 2026-12-12. The RimWorld facts come from a community decompile of RimWorld at about version 1.0 (josh-m/RW-Decompile, 2018 era). Later versions (1.1 to 1.6) may differ, and I did not verify them. "Ticks": RimWorld and Factorio run 60 ticks/s at normal speed. Target context: a Unity DOTS voxel colony game with terraced islands. Its current mitigations are a per-target 20 s unreachable mark, a goal-set exponential backoff up to 600 s that resets when a construction finishes, a 256-node reverse "pocket" probe, and a 9000-node A* cap.

## Key Question 1: How do you stop repeated expensive failed searches toward unreachable targets in a changing world, and still notice promptly when a target becomes reachable?

### Takeaway
None of the shipped games I found relies mainly on timers. They make "is it reachable?" a cheap structural query that runs before any A*. RimWorld uses a region/room graph BFS with a room-pair cache. Dwarf Fortress numbers each connected walkable area. Supreme Commander 2 stores island IDs per sector, and ONI keeps a per-agent reachability flood. The cache is invalidated by the event that changes walkability, not by elapsed time. Time-based negative caches and short waits are only a secondary guard, for failures the structure cannot predict: search caps, dynamic blockers, and cell-level detail.

### Cited Findings

**RimWorld: reachability first, then path (1.0 decompile)**
- `PathFinder.FindPath` checks reachability before it starts A*. It calls `pawn.CanReach(...)` or `map.reachability.CanReach(start, dest, peMode, traverseParms)` and returns `PawnPath.NotFound` at once if that fails. — [PathFinder.cs](https://github.com/josh-m/RW-Decompile/blob/master/Verse.AI/PathFinder.cs)
- `Reachability.CanReach` order of checks:
  1. `CanReachImmediate`.
  2. A same-room shortcut: if start and destination share a room, it returns true.
  3. It builds the destination regions; for `Touch` mode that means the allowed regions adjacent to the target.
  4. It builds the start regions; if the start cell is not walkable, it uses adjacent walkable regions.
  5. It looks up the cache.
  6. If the cache gives no answer, it runs a BFS over region links (`CheckRegionBasedReachability`).
  — [Reachability.cs](https://github.com/josh-m/RW-Decompile/blob/master/Verse/Reachability.cs)
- The cache is keyed by **(room A ID, room B ID, TraverseParms)** and stores a bool (`Dictionary<CachedEntry,bool>`). A successful BFS caches True for every start-room × destination-room pair. A BFS that runs out of regions caches **False for all pairs**, so negative results are cached as well as positive ones. — [ReachabilityCache.cs](https://github.com/josh-m/RW-Decompile/blob/master/Verse/ReachabilityCache.cs); [Reachability.cs](https://github.com/josh-m/RW-Decompile/blob/master/Verse/Reachability.cs)
- Invalidation is event-driven and global:
  - `PathGrid.RecalculatePerceivedPathCostAt` calls `map.reachability.ClearCache()` **only when the cell's walkability actually flips**, then calls `regionDirtyer.Notify_WalkabilityChanged(c)`. — [PathGrid.cs](https://github.com/josh-m/RW-Decompile/blob/master/Verse.AI/PathGrid.cs)
  - `Thing` spawn and position changes clear the whole cache if `def.AffectsReachability`. — [Thing.cs](https://github.com/josh-m/RW-Decompile/blob/master/Verse/Thing.cs)
  - Toggling forbid on a door clears the whole cache. — [CompForbiddable.cs](https://github.com/josh-m/RW-Decompile/blob/master/RimWorld/CompForbiddable.cs)
  - Doors call `ClearCacheForHostile(this)` when they open or close, and call `ClearCache()` when free-passage changes. — [Building_Door.cs](https://github.com/josh-m/RW-Decompile/blob/master/RimWorld/Building_Door.cs)
- Regions are at most **12×12 cells** (`Region.GridSize = 12`). Walkability changes dirty the 3×3 regions around the cell, and those are rebuilt lazily (`RegionDirtyer`, `RegionAndRoomUpdater.TryRebuildDirtyRegionsAndRooms`). — [Region.cs](https://github.com/josh-m/RW-Decompile/blob/master/Verse/Region.cs); [RegionDirtyer.cs](https://github.com/josh-m/RW-Decompile/blob/master/Verse/RegionDirtyer.cs); [RegionAndRoomUpdater.cs](https://github.com/josh-m/RW-Decompile/blob/master/Verse/RegionAndRoomUpdater.cs)
- The `CanReach` region BFS has no node cap, because the region graph is small. Region traversal helpers such as `CanReachMapEdge` use a limit of 9999 regions. — [Reachability.cs](https://github.com/josh-m/RW-Decompile/blob/master/Verse/Reachability.cs)

**RimWorld: what happens when a path still fails**
- On path failure the pather calls `PatherFailed()`, which runs `StopDead()` and then `curDriver.Notify_PatherFailed()`. The pather itself does not retry. — [Pawn_PathFollower.cs](https://github.com/josh-m/RW-Decompile/blob/master/Verse.AI/Pawn_PathFollower.cs)
- `Pawn_JobTracker.EndCurrentJob` handles `JobCondition.ErroredPather` and `Errored` by starting a **Wait job of 250 ticks (about 4.2 s)**, before any new job search. The 250 is passed to the Job constructor, and I read it as the expiry interval. This is a short cooldown per pawn, not per target. I found no per-target "can't reach" memory in the 1.0 files I inspected. — [Pawn_JobTracker.cs](https://github.com/josh-m/RW-Decompile/blob/master/Verse.AI/Pawn_JobTracker.cs)
- Anti-thrash guard: more than **10 jobs started in one tick**, or 10 or more across the last 10 ticks (`MaxRecentJobs = 10`, `RecentJobQueueMaxLength = 10`), triggers an error-recovery job. — [Pawn_JobTracker.cs](https://github.com/josh-m/RW-Decompile/blob/master/Verse.AI/Pawn_JobTracker.cs)
- Short failure memories inside the pather:
  - A path that collides with pawns, or a path with danger, suppresses re-path triggers for **240 ticks**.
  - A failed "find close unoccupied stand cell" search is not retried for **100 ticks**.
  - If the next cell is blocked by a hostile pawn for **180 ticks**, the pawn attacks it.
  — [Pawn_PathFollower.cs](https://github.com/josh-m/RW-Decompile/blob/master/Verse.AI/Pawn_PathFollower.cs)

**Dwarf Fortress: connectivity groups**
- DF numbers "pathability groups": every walkable cell carries a group ID, the field DFHack calls `walkable`. It is a signed 16-bit value. Bug 12894 (versions 50.11, 50.13 and 51.01; filed 2024-06-13 and still open in Aug 2024) describes what happens after **32,767/32,768 groups**: new groups overflow, so dig, haul and build jobs become "unreachable" and dwarves get stuck. Tree branches create many tiny separate walkable areas, which speeds up the overflow. Save/reload or locking and unlocking a door rebuilds the groups for a while. — [DF bug tracker #12894](https://dwarffortressbugtracker.com/view.php?id=12894)
  - This is indirect evidence, but it shows DF decides reachability by comparing group IDs, and that a door state change triggers a group rebuild.
- The DF wiki (DF2014 page) says DF uses A* with an admissible heuristic, and that "A*, in edge cases, will search every single tile on the map." It also says one-way pathable areas are not possible (except through a 0.28 bug), which means DF connectivity is symmetric. It lists "inaccessible items may be treated as forbidden for a period after a dwarf finds them unreachable", but marks this as a suggested, unconfirmed variation. — [DF wiki: DF2014:Path](https://dwarffortresswiki.org/index.php/DF2014:Path)
- DFHack `suspendmanager` (a community tool) works around construction ordering. It suspends construction jobs that "would prevent a dwarf from reaching another construction job" (`preventblocking`, on by default), such as wall corners and high walls. It unsuspends jobs that were suspended for inaccessible materials, and it shows a red X on buildings that were "re-suspended multiple times". — [DFHack suspendmanager docs](https://docs.dfhack.org/en/stable/docs/tools/suspendmanager.html)

**Supreme Commander 2: island field**
- An optional "island field" stores one island ID per sector, or a per-cell island ID when a sector contains several islands. The game uses it to "quickly determine if a path request is valid". The cursor turns into a stop sign over unreachable locations "by retrieving Island IDs at the source and destination locations to see if they match". — [Emerson, "Crowd Pathfinding and Steering Using Flow Field Tiles", Game AI Pro ch. 23 (2013)](http://www.gameaipro.com/GameAIPro/GameAIPro_Chapter23_Crowd_Pathfinding_and_Steering_Using_Flow_Field_Tiles.pdf)
- Dynamic changes: changed walls and hills mark the sector's cost field and its portals dirty. The portal graph is rebuilt for nodes on the borders of dirty sectors and their neighbors, and the affected paths are rebuilt. The rebuild runs from a **priority queue in which each item gets a time slice of a fixed number of milliseconds**. — [same chapter](http://www.gameaipro.com/GameAIPro/GameAIPro_Chapter23_Crowd_Pathfinding_and_Steering_Using_Flow_Field_Tiles.pdf)

**Factorio: hierarchical components, a bidirectional base search, and a negative path cache**
- FFF #317 (2019-10-18, by Oxyd) contracts each 32×32 chunk into "components", which are connected areas of tiles. Entities are ignored and only water vs land counts, so the abstraction needs updates only on terrain changes such as landfill, not when buildings are placed. — [Friday Facts #317](https://www.factorio.com/blog/post/fff-317)
- The abstract search is **"Reverse Resumable A*" run from the goal toward the start**. It supplies the heuristic for the base A*, its nodes persist between queries, and it resumes when the base search reaches an unexplored chunk. The article does not say how unreachable goals are detected. — [FFF #317](https://www.factorio.com/blog/post/fff-317)
- Documented pathfinder settings (current Lua API):
  - `fwd2bwd_ratio = 5`: one backward search step per 5 forward steps, so the base search is bidirectional.
  - `negative_path_cache_delay_interval = 20`: ticks between each decrement of negative-cache path scores. Failures are remembered with a score that decays over time.
  - `negative_cache_accept_path_start_distance_ratio = 0.3` and `negative_cache_accept_path_end_distance_ratio = 0.3`: a cached failure is reused for other requests whose start and end are within 30% of the distance. One failed search therefore rejects similar requests nearby.
  - `start_to_goal_cost_multiplier_to_terminate_path_find = 2000` and `min_steps_to_check_path_find_termination = 2000`.
  — [Factorio Lua API: PathFinderMapSettings](https://lua-api.factorio.com/latest/concepts/PathFinderMapSettings.html)

**Oxygen Not Included: per-agent reachability flood (evidence from mod source)**
- Peter Han's FastTrack performance mod patches these base-game classes:
  - `PathProber.Run(Navigator, …)`.
  - `AsyncPathProber.WorkOrder.Execute`. Its `WorkResult` has the fields `reachableCells`, `newlyReachableCells` and `noLongerReachableCells`, so the base game computes reachability per navigator and diffs it incrementally.
  - `Navigator.GetNavigationCost(cell)`, which chore selection calls; the mod adds "a non-mutating version" of it.
  - `nav.UpdateProbe()` (commented "What PathProberSensor did").
  — [FastTrack NavPatches.cs](https://github.com/peterhaneve/ONIMods/blob/main/FastTrack/PathPatches/NavPatches.cs); [AsyncBrainGroupUpdater.cs](https://github.com/peterhaneve/ONIMods/blob/main/FastTrack/PathPatches/AsyncBrainGroupUpdater.cs)
- FastTrack's `PathCacher` caches path-probe results per nav grid and avoids "repathing when nothing has changed".
  - It invalidates a cache when a dirty nav-grid cell intersects the cache's reachable bounds (`InvalidateRegion`), when a chore completes, and after **`INVALIDATE_TIME = 6.0` scaled game seconds** as a fallback.
  - It also offers "Delay selecting new chores until Reachability updates" and "Only check items and chores for reachability when necessary".
  — [PathCacher.cs](https://github.com/peterhaneve/ONIMods/blob/main/FastTrack/PathPatches/PathCacher.cs); [FastTrackStrings.cs](https://github.com/peterhaneve/ONIMods/blob/main/FastTrack/FastTrackStrings.cs)
- A Klei crash trace shows a base-game `MinionGroupProber.IsReachable_AssumeLock(cell)` / `IsAllReachable`, a reachability query aggregated over all duplicants (build U39-489642-S). I saw this in a search snippet only. — [Klei bug tracker r33292](https://kleiforums.com/klei-bug-tracker/oni_so/game-crashes-w-index-out-of-bounds-after-destroying-spacefarer-module-full-of-critters-r33292/)
- A Klei forum answer (not verified as a developer; seen in a search snippet because the page returned 403) says each dupe "uses their navigation map to find reachable/unreachable points" and then runs A* to the chosen task. — [Klei forum thread 146681](https://forums.kleientertainment.com/forums/topic/146681-path-finding-algorithm-used-to-find-all-reachable-points/)
- Players report "unreachable dig/build" statuses that clear only when a ladder is built, and some false "unreachable" statuses. — [Klei bug tracker: erroneous unreachable dig](https://forums.kleientertainment.com/klei-bug-tracker/oni/erroneous-unreachable-dig-r17786/)

**Timberborn**
- Builders consider a site only if it is turned on, **reachable by builders**, and the buildings below it are finished. Priority applies only among reachable sites. Builders work within a limited range of their hut. Builders can get stranded when a just-finished building blocks their way back. — [Timberborn wiki: Building](https://timberborn.wiki.gg/wiki/Building); [timberborn.org placement guide](https://timberborn.org/articles/construction-building-placement-guide)

### Inferences
- **Reachability first, path second** is the common pattern:
  - RimWorld: region/room BFS plus a room-pair cache.
  - DF: group IDs.
  - SupCom2: island IDs.
  - Factorio: chunk components.
  - ONI: per-dupe flood.

  In every case the unreachable answer costs O(1) to O(regions), never O(cells). For the voxel game, keep a connected-component label per walkable cell, organized as chunk-local components plus a component graph like Factorio's. A job filter then asks "does any work-spot cell's component equal (or can it reach) the villager's component?" before A* runs. That would make the 20 s per-target mark and most of the backoff unnecessary for terrain islands.
- **Invalidate by topology events, not by clocks.** RimWorld clears the reachability cache exactly when a cell's walkability flips. Your goal-set backoff resets only when a construction finishes, so it misses:
  - mining or removing a block;
  - blocks placed by other systems;
  - door or forbid toggles;
  - terrain edits.

  A better design is a **topology epoch**: increment a counter on any walkability change, or keep one counter per chunk or component. Store the epoch with each failure record, and allow a retry only when the relevant epoch has changed. Keep a small minimum cooldown, such as RimWorld's 250-tick (about 4 s) wait, to stop thrash while the world changes every tick. Keep a long fallback timer for failures the epoch cannot explain.
- **Directed reachability caveat.** DF can use undirected groups only because its movement is symmetric. If villagers can drop down farther than they can climb (the scale memo says they climb 2 blocks), terraces create **one-way edges**. Plain connected components would then wrongly report reachability: a villager can drop into a pit and never get out. Use strongly connected components, or a component DAG with directed edges between components, and make the reverse "pocket" probe use reversed edges.
- **Remember failures structurally, not per target.** One failure usually means "this component is unreachable from that one". Cache it as a (from-component, to-component, epoch) result, the way RimWorld caches False for all room pairs. Factorio does something similar by reusing a negative result for requests within 30% of the same start and end. Either way, one failed search blocks every target on that island at once, not one target per 20 s.
- **Your 256-node reverse pocket probe** is a truncated version of Factorio's interleaved backward search (one backward step per 5 forward). A bidirectional search proves unreachability as soon as the smaller frontier is exhausted, which is cheap when the goal sits in a small pocket. Component labels make this mostly redundant. Keep it only for edges the labels do not model, such as transient blockers or other villagers.
- When component labels say "reachable" but A* still fails, the cause is the cap, a dynamic blocker, or a work-spot detail. Treat that as a separate failure class: apply a short per-villager cooldown (RimWorld uses 250 ticks), and expect the same target to work later.

### Gaps
- I could not verify how RimWorld 1.1 to 1.6 changed reachability, unreachable memory, or the pathfinder (1.6 reportedly reworked pathfinding). Everything above is from the 1.0-era decompile.
- No primary source (Tarn Adams interview or dev log) describes how DF updates its connectivity groups incrementally, or whether it remembers unreachable jobs. The main DF wiki "Path" page returned HTTP 429. The DF2014 page does not cover connectivity, and the remembered-unreachable claim there is marked unconfirmed.
- For ONI, I could not read base-game code directly. The probe cost limit, update frequency and the exact "Unreachable" errand status logic are unverified, and the Klei forum returned 403. The ONI picture is pieced together from mod source that patches base-game methods.
- I found no specifics for Prison Architect, Going Medieval or Planetary Annihilation on unreachable-job handling or retry timing.
- The Performance Fish and RocketMan docs found do not describe reachability or job-scan fixes. RocketMan's only documented reachability feature is a table of reachability data per planet (world) tile, not map pathing. — [RocketMan description](https://catalogue.smods.ru/?p=78225); [Performance Fish repo](https://github.com/bbradson/Performance-Fish)

## Key Question 2: How do these games pick among many candidate targets cheaply?

### Takeaway
They do not path to every candidate. They filter candidates with a cheap reachability test and rank them by straight-line or region-BFS distance. Then they run exactly one A* to the winner. RimWorld expands regions outward from the pawn and falls back to a global, distance-sorted scan with a reachability check per candidate. DF sorts materials by Manhattan distance, ignoring walls. Many-agent games share one multi-source distance field (Brogue's Dijkstra maps, SupCom2 flow fields), recomputed only when the goals or the terrain change.

### Cited Findings

**RimWorld: WorkGiver scanning (`JobGiver_Work.TryIssueJobPackage`)**
- Work givers are tried in priority order. Once a target is found in one `priorityInType` tier, lower tiers are skipped. — [JobGiver_Work.cs](https://github.com/josh-m/RW-Decompile/blob/master/RimWorld/JobGiver_Work.cs)
- Thing scans:
  - Non-prioritized givers call `GenClosest.ClosestThingReachable(..., maxDistance 9999, ..., searchRegionsMax: LocalRegionsToScanFirst)`. It forces a global search when the giver supplies its own `PotentialWorkThingsGlobal` list.
  - Prioritized givers call `ClosestThing_Global_Reachable`, which ranks by priority, then by distance.
  - `AllowUnreachable` givers skip reachability entirely.
  - Defaults: `LocalRegionsToScanFirst = -1`, `Prioritized = false`, `AllowUnreachable = false`.
  — [JobGiver_Work.cs](https://github.com/josh-m/RW-Decompile/blob/master/RimWorld/JobGiver_Work.cs); [WorkGiver_Scanner.cs](https://github.com/josh-m/RW-Decompile/blob/master/RimWorld/WorkGiver_Scanner.cs)
- `GenClosest.ClosestThingReachable` works in two stages:
  1. A **region-wise BFS from the pawn** (`RegionwiseBFSWorker`). It visits only regions the pawn may traverse and checks candidates stored in each region's lister, so reachability comes free from the traversal.
     - It stops once at least `searchRegionsMin` regions are visited and a candidate is found.
     - It is capped at `searchRegionsMax`, or **`DefaultLocalTraverseRegionsBeforeGlobal = 30`** regions when that is 0 or less.
     - The prioritized regionwise variant defaults to `minRegions = 24`, `maxRegions = 30`.
  2. **Only if** the BFS hit the region cap without finding anything does it fall back to a **global scan** of `listerThings`. The global scan picks the closest by squared straight-line distance and wraps the validator in `map.reachability.CanReach(...)`. If the BFS exhausted every reachable region first, there is no global fallback: the answer is simply "nothing reachable".
  — [GenClosest.cs](https://github.com/josh-m/RW-Decompile/blob/master/Verse/GenClosest.cs)
- Cell scans (`scanCells`, e.g. mining or plant cells) iterate over all `PotentialWorkCellsGlobal`, run `CanReach` on each candidate, and keep the closest by squared distance, or by priority then distance. — [JobGiver_Work.cs](https://github.com/josh-m/RW-Decompile/blob/master/RimWorld/JobGiver_Work.cs)
- Pawns re-run the think tree every **30 ticks**. An idle pawn tries to find a job every tick. — [Pawn_JobTracker.cs](https://github.com/josh-m/RW-Decompile/blob/master/Verse.AI/Pawn_JobTracker.cs)

**Dwarf Fortress**
- "Pathing to raw materials uses a Manhattan-distance check, not a search": materials are ordered nearest to farthest, walls are ignored, and workshops then path to the nearest valid material. — [DF wiki: DF2014:Path](https://dwarffortresswiki.org/index.php/DF2014:Path)
- Bug 12894's reporter also observed dwarves picking "the nearest job by straight-line distance rather than path length". — [DF bug tracker #12894](https://dwarffortressbugtracker.com/view.php?id=12894)

**Dijkstra maps and distance fields (Brogue / roguelikes)**
- Brian Walker (Brogue) describes the algorithm:
  - Set **all goal cells to 0** and everything else to a large number, then relax until stable. That gives a multi-source distance-to-nearest-goal field.
  - An agent "rolls downhill" to the nearest goal.
  - Many agents share one map; each monster stores only its own desire weights.
  - A map needs recomputing only when its goals change; for example, the wands map changes only when a wand is picked up or dropped.
  - A flee map is the goal map multiplied by about −1.2 and rescanned.
  — [RogueBasin: The Incredible Power of Dijkstra Maps](https://www.roguebasin.com/index.php/The_Incredible_Power_of_Dijkstra_Maps)

**Supreme Commander 2 flow-field tiles (Elijah Emerson, Game AI Pro, 2013)**
- Sectors are **10×10 cells** (1 m per cell).
  - The cost field is 8-bit: 1 to 254 is traversal cost, 255 is a wall.
  - The integration field is 24-bit: 16 bits of cost plus 8 bits of flags.
  - The flow field is 8-bit: a 4-bit direction plus 4 flag bits.
  - Clear sectors share one static field, and **50 to 70% of pathable space was clear**.
- Path requests run A* over a **portal graph** with "merging A*", which prefers to join earlier paths so flow fields are shared. Flow fields are then integrated only for sectors along the portal path.
- A flow-field cache is keyed by portal window, so "work can be shared across path requests despite having different goals".
- The author lists "multiple goal flow fields" as future work, "perfect for zombies chasing heroes".
- CPU use is bounded by capping the tiles or cells integrated per tick.

— [Game AI Pro ch. 23 PDF](http://www.gameaipro.com/GameAIPro/GameAIPro_Chapter23_Crowd_Pathfinding_and_Steering_Using_Flow_Field_Tiles.pdf)

**Heuristics with many goals (Amit Patel, Red Blob / Stanford pages)**
- For "any of several goals", the heuristic is the **minimum of the per-goal heuristics**. The equivalent construction adds zero-cost edges from each goal to a new super-goal node.
- To reach all of several goals, use Dijkstra with an early exit once all are found.
- Exact heuristics come from distance oracles, which are too big for most game maps. Partial alternatives are landmarks and ALT / differential heuristics (2004), which reuse precomputed shortest paths from landmarks.

— [Amit Patel, Heuristics](http://theory.stanford.edu/~amitp/GameProgramming/Heuristics.html)

**Factorio: goal-rooted abstract search as the heuristic**
- The reverse abstract search from the goal over 32×32 chunk components gives every base-level node an obstacle-aware distance-to-goal estimate. It is resumable and reused across queries. — [FFF #317](https://www.factorio.com/blog/post/fff-317)

**ONI: per-agent cost lookup during chore selection**
- Chore selection reads a per-navigator cost table filled by the path prober (`Navigator.GetNavigationCost(cell)`) instead of running a search per chore. FastTrack even re-implements this lookup to run in parallel across brains. — [FastTrack AsyncBrainGroupUpdater.cs](https://github.com/peterhaneve/ONIMods/blob/main/FastTrack/PathPatches/AsyncBrainGroupUpdater.cs)

### Inferences
- **Two-stage selection** is the RimWorld pattern, and it maps cleanly onto DOTS:
  1. Expand the component or chunk graph outward from the villager and collect candidates per visited chunk. This is like RimWorld's region listers: keep per-chunk lists of trees, minable blocks, sites and piles. Stop after K chunks once something is found.
  2. If nothing turns up, run a global, distance-sorted scan with the O(1) component check.

  Only the chosen target gets A*.
- **Haul-to-pile and other "nearest of class X" queries:** one multi-source Dijkstra map (or flow field) per target class, seeded from all piles or all work spots and shared by every villager. Recompute it only when that class's goal set or the topology epoch changes. Brogue recomputes a map only when its goals change. SupCom2 caches fields and rebuilds dirty sectors under a millisecond budget per item. This fits a Burst job naturally.
- **Multi-cell work spots** (a site with several goal cells): use the super-goal/min-heuristic form. A cheap admissible heuristic is the octile or Manhattan distance to the goal set's bounding box. Or seed a reverse search from all goal cells at once (multi-source), which also gives the pocket test for free.
- **ALT landmarks** are optional. On terraced terrain with long detours, Factorio's goal-rooted abstract distance over chunk components is cheaper to maintain than landmark tables, and it reuses the same component graph needed for reachability.

### Gaps
- Exact region or zone sizes for DF, ONI and Timberborn were not found. Timberborn documents a limited builder range per hut, but I found no number.
- I found no measured cost comparisons (ms per query) for RimWorld's regionwise vs global scans.

## Key Question 3: What concrete numbers (search caps, retry intervals, region sizes) did they use?

### Takeaway
The published numbers fall into four groups:
- Region or chunk sizes are about 10 to 32 cells per side.
- Hard A* caps are generous; RimWorld allows 160k closed cells per search. Instead of tight caps, the games rely on reachability pre-checks, per-tick work budgets, and heuristics that become greedy after many nodes.
- Retry delays are a few seconds, about 4 s, or a few hundred ms of decaying negative cache.
- Cache expiry, where it exists, is about 6 s, with event-driven invalidation as the main mechanism.

### Cited Findings

**RimWorld 1.0**
- Pathfinder limits and heuristic:
  - Search limit `SearchLimit = 160000` closed cells. Hitting it logs a warning and returns NotFound.
  - Region-based heuristic switch after `NodesToOpenBeforeRegionBasedPathing_Colonist = 100000` opened nodes (2000 for non-colonists). The region heuristic weight then ramps by nodes opened: (0,1), (3500,1), (4500,5), (30000,50), (100000,500), which makes the search increasingly greedy.
  - Human straight-line heuristic strength goes from 1 at 40 cells to 2.8 at 120 cells (weighted, inadmissible). Animals use 1.75.
  - `Cost_OutsideAllowedArea = 600`; `Cost_DoorToBash = 300`.
  — [PathFinder.cs](https://github.com/josh-m/RW-Decompile/blob/master/Verse.AI/PathFinder.cs)
- Regions and work scans:
  - Regions are at most 12×12 (`Region.GridSize = 12`). — [Region.cs](https://github.com/josh-m/RW-Decompile/blob/master/Verse/Region.cs)
  - The local work scan visits 30 regions before going global (`DefaultLocalTraverseRegionsBeforeGlobal = 30`). The prioritized regionwise search uses min 24 and max 30. — [GenClosest.cs](https://github.com/josh-m/RW-Decompile/blob/master/Verse/GenClosest.cs)
- Retry and failure timing:
  - After a path error: wait 250 ticks (about 4.2 s at 60 tps).
  - Think-tree interval: 30 ticks.
  - Job-start thrash limit: 10 jobs in one tick, or 10 across the last 10 ticks.
  - Damage-triggered override checks run at most every 180 ticks.
  — [Pawn_JobTracker.cs](https://github.com/josh-m/RW-Decompile/blob/master/Verse.AI/Pawn_JobTracker.cs)
- Pather memory:
  - 240 ticks for "path had pawns or danger".
  - 100 ticks for "failed to find stand cell".
  - Collision look-ahead of 20 nodes.
  - Re-path after 75 nodes consumed on a region-heuristic path.
  - The re-path threshold for a moving target is 10, 5, 3, 2 or 0.5 cells, depending on squared distance (above 900, 289, 100, 49, otherwise).
  — [Pawn_PathFollower.cs](https://github.com/josh-m/RW-Decompile/blob/master/Verse.AI/Pawn_PathFollower.cs)

**Factorio (current defaults)**
- Search shape and per-tick work budget:
  - `max_steps_worked_per_tick = 1000`; `max_work_done_per_tick = 8000`.
  - `fwd2bwd_ratio = 5`; `goal_pressure_ratio = 2` (weighted heuristic).
  - Requests per tick: `max_clients_to_accept_any_new_request = 10`, and short requests up to 100 per tick (short means ≤ 100 tiles direct distance, max 1000 steps before being rescheduled as long). `short_request_ratio = 0.5`.
  - Overload levels {0, 100, 500} waiting clients raise the work limit by the multipliers {2, 3, 4}.
- Path cache:
  - Short cache 5 entries and long cache 25 entries.
  - Minimum cacheable distances 10 and 30 tiles.
  - Accept ratios 0.2 (start) and 0.15 (end).
- Negative cache: accept ratios 0.3 and 0.3, with the score decremented every 20 ticks.
- Termination: `min_steps_to_check_path_find_termination = 2000`; `start_to_goal_cost_multiplier_to_terminate_path_find = 2000`.
- Chunks are 32×32. — [FFF #317](https://www.factorio.com/blog/post/fff-317)

— [PathFinderMapSettings](https://lua-api.factorio.com/latest/concepts/PathFinderMapSettings.html)

**Supreme Commander 2**
- Sectors are 10×10.
- Cost values are 1 to 254, with 255 meaning wall.
- Rebuilds run from a priority queue with a fixed millisecond slice per item.
- 50 to 70% of pathable space was "clear".

— [Game AI Pro ch. 23](http://www.gameaipro.com/GameAIPro/GameAIPro_Chapter23_Crowd_Pathfinding_and_Steering_Using_Flow_Field_Tiles.pdf)

**Dwarf Fortress**
- Pathability group IDs are signed 16-bit, so the ceiling is about 32,767 groups. Overflow breaks reachability (bug 12894, versions 50.x/51.01, 2024). — [DF bug tracker #12894](https://dwarffortressbugtracker.com/view.php?id=12894)

**ONI (FastTrack mod)**
- Path-probe cache fallback expiry is 6.0 scaled game seconds. Event invalidation happens on dirty nav cells within the cache's bounds and on chore completion. — [PathCacher.cs](https://github.com/peterhaneve/ONIMods/blob/main/FastTrack/PathPatches/PathCacher.cs)

### Inferences
- Compared with these games, the current voxel-game settings look like this:
  - **9000-node cap.** This is small next to RimWorld's 160k. That is fine if component checks run first, because then the cap is only hit on genuinely long detours. Consider RimWorld's escape hatch: after N nodes, switch to a greedier, abstract-distance-guided heuristic instead of failing.
  - **20 s per-target mark and up to 600 s goal backoff.** These are far longer than anything documented: RimWorld waits about 4 s, Factorio's negative-cache score decays every 20 ticks, and FastTrack expires after 6 s. Long timers are tolerable only if event-driven invalidation (a topology epoch) clears them early. Without that, villagers ignore a newly reachable island for up to 10 minutes.
  - **256-node reverse probe.** This matches the idea behind Factorio's backward search. Size it in chunk components rather than cells once a component graph exists.
- A per-tick pathfinding budget (Factorio: 1000 to 8000 steps per tick, 10 new long requests per tick) is probably a better DOTS-friendly throttle than per-target timers. It bounds the worst case even when many villagers fail at once.
- If you assign IDs to components, use 32-bit IDs and recycle freed ones. DF's 16-bit overflow shows how many tiny components arise from foliage or fragmented terrain over a long game.

### Gaps
- I found no published numbers for ONI's probe radius or cost limit, DF's job-search limits, Timberborn's builder range, or Going Medieval and Prison Architect retry intervals.
- I found no source giving default `LocalRegionsToScanFirst` overrides for specific RimWorld WorkGivers. The base default is −1, which means the 30-region default applies.
- I found no public measurements of how much time RimWorld or Factorio spend on failed searches before and after these mechanisms were added.
