# Reachability, regions and connectivity in colony sims (RimWorld, Dwarf Fortress, Stonehearth, others): data structures and update algorithms

Provenance tags used below: **[official]** = developer post, patch notes or official docs; **[decompiled]** = read from decompiled game code; **[community]** = wiki, forum or mod author claims (measured or inferred, not confirmed by the developer); **[search-snippet]** = seen only in a search result summary, page not opened, so treat with more caution.

Note on RimWorld code versions: the decompiled files cited below come from the `josh-m/RW-Decompile` repository. That code uses the older names **Room** and **RoomGroup**. A community internals guide written against RimWorld 1.6 uses **District** (connected regions) and **Room** (districts joined together) instead. So the decompile is from before the rename. Where this note says "Room (= District in 1.3+)", that mapping is inferred from the two naming schemes, not from a changelog.

---

## Q1. What exact structure lets these games reject an unreachable target in O(1) or near it, and how is it kept up to date when terrain changes often?

### Takeaway
None of the shipped games keep a fully dynamic per-cell connectivity structure. They all use some form of **coarse labels over a cell grid**:
- RimWorld: region → room/district ids, plus a cache of reachability results between rooms.
- Dwarf Fortress: a 16-bit "walkable group" id stored on every tile.
- Factorio, Going Medieval and Ureña's prototype: per-chunk components or sectors.

To handle edits, they **invalidate locally and re-flood a bounded area**. RimWorld marks the regions around a change as dirty, rebuilds only the dirty cells (a region can never be bigger than 12×12), and then re-floods rooms over the region graph. Splits are handled by relabelling, never by a true decremental algorithm. The O(1) answer comes from comparing ids. In RimWorld a cache of room-pair results also gives O(1) answers, but that whole cache is cleared whenever a thing that affects reachability spawns or despawns.

### Cited Findings

#### RimWorld: regions [decompiled]
- **Region size cap.** `Region.GridSize = 12`. `Region.MakeNewUnfilled` sets `extentsLimit` to the 12×12 grid block that contains the root cell (`minX = root.x - root.x % 12`, and so on), clipped to the map. So a region never crosses a 12-cell grid line. — [Region.cs](https://github.com/josh-m/RW-Decompile/blob/master/Verse/Region.cs)
- **Region fields:**
  - `id`, taken from a static `nextId` counter
  - `List<RegionLink> links`
  - `Room` (a setter that removes the region from its old room and adds it to the new one)
  - `bool valid`
  - `uint reachedIndex` (a BFS generation stamp)
  - `uint[] closedIndex`, one slot per `RegionTraverser` worker
  - a per-region `ListerThings`
  - `Building_Door door`
  - `touchesMapEdge`
  - a lazily computed `CellCount`
  - a precalculated hash
  
  — [Region.cs](https://github.com/josh-m/RW-Decompile/blob/master/Verse/Region.cs)
- **Building a region (`RegionMaker.TryGenerateRegionFrom(root)`):**
  1. Gets the expected `RegionType` of the root cell. `None` means no region.
  2. If the type is `Portal`, which is how doors are represented, the region stores `door = root.GetDoor(map)`.
  3. Flood-fills with the predicate "inside `extentsLimit` AND has the same expected `RegionType`". One-cell types such as doors add only the root cell.
  4. Calls `CreateLinks()`, then `RegisterThingsInRegionListers()`.
  
  A `working` flag blocks re-entrant calls. — [RegionMaker.cs](https://github.com/josh-m/RW-Decompile/blob/master/Verse/RegionMaker.cs)
- **Building links (`SweepInTwoDirectionsAndTryToCreateLink`).** For every border cell and every cardinal direction, it sweeps along the border and finds the maximal straight run of cells whose neighbours across the border have the same expected region type. That run becomes an `EdgeSpan(root, dir, length)`. `map.regionLinkDatabase.LinkFrom(span)` then returns a shared `RegionLink`, which is how the regions on both sides of a border end up with the same link object. Each link is one maximal straight edge segment between two regions. — [RegionMaker.cs](https://github.com/josh-m/RW-Decompile/blob/master/Verse/RegionMaker.cs)
- **A link holds at most two regions.** Steam bug reports show errors in `Verse.RegionLink:Register` when a link ends up with more than two regions, usually because of mods. — [Steam RimWorld discussion (search-surfaced)](https://steamcommunity.com/app/294100/discussions/0/1743346190277391872) [search-snippet]
- **Region types and doors:**
  - `Region.Allows(TraverseParms, isDestination)` rejects `!type.Passable()` unless the mode is one of the PassAllDestroyable modes.
  - Door handling depends on `TraverseMode`:
    - `ByPawn`: checks `CanPhysicallyPass`, `!IsForbiddenToPass`, the avoid-grid value 255, and whether a hostile pawn can bash the door.
    - `PassDoors`: always true.
    - `NoPassClosedDoors`: only if `door.FreePassage`.
  - Because a door is its own one-cell region, a door's state (locked, forbidden, open) is evaluated **at query time** and does not force any region rebuild.
  
  — [Region.cs](https://github.com/josh-m/RW-Decompile/blob/master/Verse/Region.cs)

#### RimWorld: dirtying and rebuilding [decompiled]
- **`RegionDirtyer.Notify_WalkabilityChanged(c)`** (walls, doors and similar). For cell `c` and its 8 neighbours, it caches the temperature info, then calls `SetRegionDirty(region, true)` on each region found. If `c` is now walkable, it adds `c` to `dirtyCells`. — [RegionDirtyer.cs](https://github.com/josh-m/RW-Decompile/blob/master/Verse/RegionDirtyer.cs)
- **`Notify_ThingAffectingRegionsSpawned(b)`** dirties every region in `OccupiedRect().ExpandedBy(1)`. **`..._Despawned(b)`** dirties the regions at the thing's position and the 8 cells around it, then adds the thing's footprint cells to `dirtyCells`. — [RegionDirtyer.cs](https://github.com/josh-m/RW-Decompile/blob/master/Verse/RegionDirtyer.cs)
- **`SetRegionDirty(reg, addCells)`:**
  1. Returns at once if the region is already invalid, so repeated calls are idempotent.
  2. Sets `valid = false` and `Room = null`.
  3. Calls `link.Deregister(reg)` on every link, then `links.Clear()`.
  4. Optionally appends every cell of the region to `dirtyCells`.
  
  In short, a dirty region is torn out of the graph and its cells are queued to be re-flooded. — [RegionDirtyer.cs](https://github.com/josh-m/RW-Decompile/blob/master/Verse/RegionDirtyer.cs)
- **`RegionAndRoomUpdater.TryRebuildDirtyRegionsAndRooms()`.** It has a re-entrancy guard and an `Enabled` flag. It returns if nothing is dirty. The flag `AnythingToRebuild = AnyDirty || !initialized` lets callers check cheaply before rebuilding. The steps are:
  1. `RegenerateNewRegionsFromDirtyCells`: for each dirty cell that has no region yet, run `TryGenerateRegionFrom`.
  2. `CombineNewRegionsIntoContiguousGroups`: flood the new regions only, using `RegionTraverser.FloodAndSetNewRegionIndex`.
  3. `CreateOrAttachToExistingRooms`: for each group, look at the neighbouring old rooms. With none, create a new room. With one, reuse it. With several, reuse the one with the highest `RegionCount` and flood the others into it.
  4. Do the same one level up for RoomGroups. Two rooms are grouped only if both are `Normal` or `ImpassableFreeAirExchange`.
  5. Notify the affected rooms and update temperatures.
  
  Exceptions are caught and logged, and rebuilding continues. — [RegionAndRoomUpdater.cs](https://github.com/josh-m/RW-Decompile/blob/master/Verse/RegionAndRoomUpdater.cs)
- **Rebuild order in 1.6.** A community internals guide for 1.6.4633 lists the same pipeline under the new names: `RegenerateNewRegions → FloodAndSetNewRegionIndex → CreateOrAttachToExistingDistricts → CombineDistrictsIntoRooms (DFS) → RegenerateEqualizationData → Shuffle()`. It notes the pipeline is multiplayer-critical, meaning it must be deterministic. It describes Region = 12×12, District = connected regions of the same type, and Room = districts joined through portal (door) regions. — [RimWorld Internals: region system](https://devizomb.github.io/Rimworld-Internals/themen-en/ri-11-region-system.html) [community]
  - **Discrepancy:** in the older decompile, RoomGroups are joined through `ImpassableFreeAirExchange` regions, not doors. Either the 1.6 guide simplifies this or the behaviour changed. Unverified.

#### RimWorld: reachability query and cache [decompiled]
- **`Reachability.CanReach(start, dest, peMode, traverseParms)`, step by step:**
  1. Re-entrancy guard (`working`).
  2. `ReachabilityImmediate.CanReachImmediate` fast path.
  3. **Same room → true.** If start and dest share a passable room (`RoomAtFast`), it returns true at once. This applies to the OnCell and Touch modes.
  4. Builds the destination regions. OnCell uses the dest region if it `Allows`. Touch uses `AddAllowedAdjacentRegions`.
  5. Builds the start regions. That is the start's region, or, if the start is not walkable, the unreached regions of its 8 neighbours.
  6. Checks the cache.
  7. Runs a BFS over regions.
  
  — [Reachability.cs](https://github.com/josh-m/RW-Decompile/blob/master/Verse/Reachability.cs)
- **Visit stamps instead of clearing.** Each query does `reachedIndex += 1u`, and a region counts as visited when `region.reachedIndex == reachedIndex`. No visit flags ever need clearing. — [Reachability.cs](https://github.com/josh-m/RW-Decompile/blob/master/Verse/Reachability.cs)
- **Region BFS (`CheckRegionBasedReachability`).** It dequeues a region and, for each link, looks at `regions[0]` and `regions[1]`. It skips regions that are null, already reached, or not `Passable`. If a region `Allows` the traverse parameters and is a destination region, it caches **true** for every start-room × dest-room pair and returns true. If the queue empties, it caches **false** for all those pairs. — [Reachability.cs](https://github.com/josh-m/RW-Decompile/blob/master/Verse/Reachability.cs)
- **`ReachabilityCache`:**
  - It is a `Dictionary<CachedEntry, bool>`, where `CachedEntry = (FirstRoomID, SecondRoomID, TraverseParms)`.
  - The two ids are stored ordered (smaller first), so the key is symmetric.
  - Lookup returns `BoolUnknown`.
  - It has `Clear()`, `ClearFor(Pawn)` (drops entries whose `TraverseParms.pawn == p`) and `ClearForHostile(Thing)`.
  - Because the key is the room, **every cell in a room (= district) shares one cached answer**.
  
  — [ReachabilityCache.cs](https://github.com/josh-m/RW-Decompile/blob/master/Verse/ReachabilityCache.cs)
- **When the cache cannot be used.** It is skipped for `PassAllDestroyableThingsNotWater` and `NoPassClosedDoorsOrWater`. The PassAllDestroyable modes use a **cell-level flood fill** instead (`CheckCellBasedReachability`). — [Reachability.cs](https://github.com/josh-m/RW-Decompile/blob/master/Verse/Reachability.cs)
- **Invalidation is coarse.** Spawn and despawn code in `Thing.cs` calls `map.reachability.ClearCache()`, which wipes the **entire** dictionary, when the thing affects reachability. — [Thing.cs](https://github.com/josh-m/RW-Decompile/blob/master/Verse/Thing.cs) [search-snippet; the exact condition was not read]
- **Other helpers:**
  - `CanReachColony` / `CanReachFactionBase`: try faction pawns first, then colony buildings (Touch), then the biggest room on the map edge.
  - `CanReachMapEdge`: true at once if the room touches the map edge; otherwise a `BreadthFirstTraverse` limited to 9999 regions, without the cache.
  
  — [Reachability.cs](https://github.com/josh-m/RW-Decompile/blob/master/Verse/Reachability.cs)
- **`RegionTraverser`** is a BFS with an open queue and a per-worker `closedIndex` marker. It throws `InvalidOperationException` if a region is opened again after being closed. — [RegionTraverser.cs](https://github.com/josh-m/RW-Decompile/blob/master/Verse/RegionTraverser.cs)

#### RimWorld: nearest reachable thing (`GenClosest`) [decompiled]
- **`ClosestThingReachable` uses regions first.**
  - If the request can be found in regions, it calls `RegionwiseBFSWorker` with `maxRegions = searchRegionsMax > 0 ? searchRegionsMax : 30`. The constant is `DefaultLocalTraverseRegionsBeforeGlobal = 30`.
  - Each visited region scans only its own `ListerThings.ThingsMatching(req)`.
  - Each candidate must pass `ReachabilityWithinRegion.ThingFromRegionListerReachable` and the validator, and is ranked by priority and then by squared distance.
  - The BFS stops when `regionsSeen >= minRegions && found != null`.
  - Region entry is pruned by distance using `to.extentsClose.ClosestDistSquaredTo(root) < maxDist²`, unless `maxDistance > 5000`.
  
  — [GenClosest.cs](https://github.com/josh-m/RW-Decompile/blob/master/Verse/GenClosest.cs)
- **Global fallback.** It runs only if nothing was found, global search is allowed, and the region BFS **hit the cap** rather than exhausting the reachable area. It scans `listerThings.ThingsMatching` and calls `map.reachability.CanReach` on each candidate. `ClosestThing_Regionwise_ReachablePrioritized` defaults to `minRegions = 24` and `maxRegions = 30`. — [GenClosest.cs](https://github.com/josh-m/RW-Decompile/blob/master/Verse/GenClosest.cs)
- **Tynan Sylvester, 2014 forum post.** For targets farther than about 40 cells of path distance, pawns "drop the region algorithm and switch back to the old global search method". — [Ludeon forums](https://ludeon.com/forums/index.php?msg=34212) [official; search-snippet, the page returned 403 when fetched]
- **Tynan Sylvester, tweet (date shown only as "01 Jun").** RimWorld's regions "were never for pathfinding; only for spatial analysis" (for example, the nearest threat by path distance). — [devtrackers.gg (Tynan tweets)](https://devtrackers.gg/rimworld/p/e5609c94-tweets-by-tynansylvester-on-01-jun) [official]

#### Dwarf Fortress: connectivity groups ("walkable")
- **Per-tile group ids.** DF stores a pathing group id on every tile, in the map block's `levelmap` field, which DFHack calls `walkable`. It is a **signed 16-bit** value. If more than 32,767 mutually inaccessible pathing regions exist, the ids overflow. This was said by DFHack and DF-tracker contributor Quietust on 2024-06-14. — [DF bug 12894](https://dwarffortressbugtracker.com/view.php?id=12894) [community/contributor]
- **How ids change (reporter observations, unconfirmed):**
  - The main surface group's number keeps rising as new groups are created.
  - Building in the main area reassigns the main group to the newest number, so ids are allocated monotonically rather than reused.
  - A 10×10 forest embark can reach about 25,000 groups, mostly tiny tree-branch and cave pockets.
  - Above the threshold, new buildings and dug tiles become unreachable groups.
  - Locking and unlocking a door temporarily "restarts" pathing.
  - Reported on v50.13. The issue was still "new" and unresolved as of 2024-08-22.
  
  — [DF bug 12894](https://dwarffortressbugtracker.com/view.php?id=12894) [community]
- **Doors and pets.** Locked doors split the connectivity segments, so dwarves do not path to objects in segments they cannot reach. Doors that are merely "tightly closed" against pets do not split them, so a pet trapped in a small room can keep searching the whole map and burn CPU. — [Steam: "FPS death"](https://steamcommunity.com/app/975370/discussions/0/597405077977812863/) [community; search-snippet]
- **Cost of updating the map.** "Changes to the map's connections can cause brief lag spikes as the game's connections map needs updating." The main triggers are doors, drawbridges and objects linked to repeaters. An atom smasher on a repeater causes a spike every time it is raised or lowered. — [DF Wiki: Maximizing framerate](https://dwarffortresswiki.org/index.php/Maximizing_framerate) [community]
- **DF's cache ignores climbing and flying.** DFHack's `gui/pathable` "uses a cache used by DF, which currently does *not* account for climbing or flying". As a result, routes for flying cavern creatures through holes in cavern ceilings are not shown as connected. — [DFHack docs: gui/pathable](https://docs.dfhack.org/en/latest/docs/tools/gui/pathable.html) [community tool docs]

#### Stonehearth (Radiant)
- **Nav-grid calculation.** Alpha 9 patch notes cite large performance gains in nav-grid calculation, which reportedly stopped stutters when building roads or mining. Alpha 15 lists "optimize navgrid/sensor performance". — [Stonehearth wiki: Alpha 9](https://stonehearth.fandom.com/wiki/Alpha_9); [Alpha 15 develop-2860](https://stonehearth.fandom.com/wiki/Alpha_15_develop-2860) [official notes mirrored on a wiki; search-snippet]
- **No cheap unreachable check, per a mod author.** The authors of the effective-hearth mod say the vanilla pathfinder can scan **"14,000+ nodes" to prove a target unreachable**, which can cause out-of-memory crashes on 32-bit builds. This suggests vanilla Stonehearth has no O(1) connectivity rejection before A*, or at least not for every path request. — [effective-hearth README](https://github.com/soulnanli/effective-hearth) [community/mod claim, no methodology]
- **How AI path requests work.** `stonehearth:find_path_to_entity` starts an **asynchronous pathfinder**, and the action only becomes "ready" once a valid path is found. Actions do not re-think automatically, so they must listen to events to change their validity. — [Stonehearth modding guide: AI](https://stonehearth.github.io/modding_guide/modding_guide/advanced/ai/index.html); [AI.pdf](https://stonehearth.github.io/modding_guide/files/AI.pdf) [official]

#### Factorio (reference design for chunk components)
- **32×32 chunks split into components.** Each chunk is split into components (sets of tiles that can all reach each other), and each component becomes one abstract node. Only the **component labels of perimeter tiles** are stored, an idea credited to Allaizn, because connections between chunks depend only on edge tiles. — [FFF #317 (2019-10-18)](https://cf-www.factorio.com/blog/post/fff-317) [official]
- **Only tile changes trigger updates.** Entities are ignored by the abstraction, so placing or removing an entity needs no update. Only tile changes such as landfill do, and they are rare. — [FFF #317](https://cf-www.factorio.com/blog/post/fff-317) [official]

#### Going Medieval (3D voxel colony sim)
- **Region-scoped item search.** Regions are made of **420 nodes** each and know their neighbouring regions. The game instantly identifies the target's region and considers only the regions that must be crossed. — [Medieval Monday Talk #18 (2022-03-14)](https://foxyvoxel.io/2022/03/14/mmt18/) [official]
- **Food search example (devlog repost).** A settler first asks its own region whether it holds a food pile. If not, it flood-fills adjacent regions. It pathfinds only once it has found a region containing food. — [RPGCodex repost of devlog](https://rpgcodex.net/forums/threads/going-medieval-a-3d-voxel-colony-sim-now-in-early-access.138824/page-2) [official text via repost; search-snippet]

#### Oxygen Not Included
- **Call chain for pickup reachability.** A crash trace shows chores checking reachability with this chain: `FetchManager+FetchablesByPrefabId.GatherReachablePickups → Navigator.GetNavigationCost → PathProber.GetCost → PathGrid.GetCost`. So each navigator queries a **PathGrid of costs** that a PathProber fills. — [Klei bug tracker r45198](https://kleiforums.com/klei-bug-tracker/oni_so/bunch-of-different-systemnullreferenceexception-crashes-r45198/) [community crash log]
- **Fixed link slots per cell.** A crash message reads "Out of nav links. Need to increase maxLinksPerCell:17", which means the NavGrid stores a fixed number of transition links per cell. — [Klei bug tracker r35162](https://forums.kleientertainment.com/klei-bug-tracker/oni/crash-out-of-nav-links-need-to-increase-maxlinkspercell17-r35162/) [community crash log]
- **Patch-note history (search-snippet level):**
  - An alpha patch improved "reachability detection performance and nav grid creation performance".
  - The Nov 2024 QoL update made NavGrid updates faster with fewer allocations, fixed pathfinding lock contention, and ran the UpdateOffset tracker in parallel.
  - The Nov 2025 QoL update reworked asynchronous pathfinding and fixed a crash in `ReachabilityMonitor.cs`.
  
  — [Klei game-updates r353](https://kleiforums.com/game-updates/oni-alpha/246879-r353); [r2418](https://kleiforums.com/game-updates/oni-alpha/640445-r2418/); [r2633](https://kleiforums.com/game-updates/oni-alpha/700386-r2633/); [GamingOnLinux, Nov 2024](https://www.gamingonlinux.com/2024/11/oxygen-not-included-gets-a-free-weekend-big-update-live-and-new-dlc-coming-soon/) [official; search-snippet, exact mapping of each claim to each URL not verified]
- **Fast Track mod.** Its changelog includes "reachability checking for chores and debris that only runs when necessary", moved to background threads. — [Fast Track thread](https://kleiforums.com/forums/topic/138444-beta-fast-track-performance-mod-for-oxygen-not-included/) [community; search-snippet]

#### Ureña's 3D sectorization prototype (2018)
- **Sectors per movement type.** The map is 64×64×8 tiles. Sectors are fixed at 16 tiles in x and y and cover z from 0 to 7. Regions are computed **per movement capability** (walk, shallow or deep swim, fly). Each region has a centre of mass. A reachability check looks up about 10 to 20 region centres instead of thousands of tiles. — [Ureña, "Sectorizing a three dimensional map" (2018-11-14)](https://www.goodreads.com/author_blog_posts/17574318-sectorizing-a-three-dimensional-map) [community/dev blog]

#### Theory: incremental and decremental connectivity
- **Incremental (edges only added).** Union-find gives amortized Θ(α(n)) per operation.
- **Decremental.** The Even–Shiloach approach keeps a component name per vertex, so queries are O(1). Deletions cost amortized O(log n) on forests (rename the smaller piece) and amortized O(n) on general graphs.
- **Fully dynamic.** Holm et al. give amortized O(log² n) per update and O(log n / log log n) per query, but the worst-case update can be O(n). The structure is complex.
- **Offline.** If the deletion order is known, a maximum spanning forest keyed by deletion time gives O(log n) per query.
- The article does not discuss grid or planar special cases.

— [Wikipedia: Dynamic connectivity](https://en.wikipedia.org/wiki/Dynamic_connectivity)
- **Union-find limitations.** It handles cells flipping to passable in near-constant time, but "does not efficiently support deletions". It also tells you whether two cells are connected, not the route between them. — [makonea: incremental connectivity with union-find](https://www.makonea.com/en-US/memo/incremental-connectivity-tracking-with-union-find) [community]

### Inferences
- **The pattern every game converges on:**
  1. Give each walkable cell a coarse id: a bounded region or chunk component.
  2. Keep a small graph of those coarse units.
  3. Derive a global "island" or room id per unit.
  4. Answer "can A reach B?" with `island[region(A)] == island[region(B)]` in O(1).
  5. Optionally cache per-agent answers (doors, forbidden zones) keyed by coarse id.
  
  None of them uses Holm-style fully dynamic connectivity. A bounded local re-flood followed by relabelling the coarse graph is cheap enough.
- **RimWorld's O(1) path is "same room → true" plus a cached room-pair entry.** Reaching "false" quickly needs either a cached false or a region BFS. RimWorld clears the whole cache whenever a reachability-affecting thing spawns or despawns. In a world edited every second (our case), a RimWorld-style cache would stay mostly cold. A **global island label recomputed after edits** is more robust than a query cache for us.
- **Recommended structure for our game (512×512 columns, climb or drop ≤2, ladders and scaffolding, constant edits, Burst):**
  - **Nodes.** A node is a "standable cell" (x, y, z): solid below and enough headroom for a villager 3 blocks tall. Store standable cells per column as a short list of y spans, because terraces and buildings give several levels per column.
  - **Edges:**
    - Horizontal moves to a neighbouring column's standable cell with |Δy| ≤ 2, plus headroom checks along the way.
    - Ladder and scaffolding vertical edges.
    - These are symmetric, so the graph is **undirected** and plain connected components are correct.
    - If one-way moves are ever added (dropping more than 2, jump-downs, one-way gates), "same component" is no longer valid. You would need strongly connected components, or at least a check that "A reaches B" and "B reaches A" are tracked separately.
  - **Local regions.** Flood standable nodes inside a fixed chunk, for example 16×16 columns × full height. This bound plays the role of RimWorld's 12×12 `extentsLimit`, Ureña's 16-tile sectors and Factorio's 32×32 chunks.
    - Store a `ushort localRegion` per standable node.
    - Two terrace levels in the same chunk become different regions automatically, because the flood follows real edges and not heights. Ureña's bug of creating a new region at every elevation change came from labelling by height, not by reachable neighbours.
  - **Links.** For each pair of regions in adjacent chunks, keep a count of the border edges between them, or RimWorld-style shared EdgeSpan keys. This lets a rebuild of one chunk find and update its neighbours' links.
  - **Islands.** After any batch of edits, recompute `islandId[region]` with a BFS or union-find over the whole region graph. With about 1,024 chunks × a few regions each, that is roughly 2k to 6k nodes and O(R + L) work. In Burst this should be far below 1 ms (an estimate, not measured). This avoids decremental algorithms entirely.
  - **Edit path:**
    1. When a block changes at (x, y, z), mark its chunk dirty, and also the neighbouring chunk if the cell is within 1 of the chunk border. This mirrors RimWorld dirtying the 3×3 neighbourhood.
    2. Once per tick, or lazily before the first query like RimWorld's `AnythingToRebuild`, re-flood only the dirty chunks.
    3. Rebuild their links.
    4. Relabel the islands.
  - **Fast path for additions.** If an edit only adds connectivity (a ladder is built, a blocking block is removed), you can union the two islands directly without relabelling. Removals, which can split an island, take the relabel path.
- **Use 32-bit ids, or reassign compact ids on every relabel, to avoid DF's 16-bit overflow.** Use generation stamps, as RimWorld does with `reachedIndex` and the PathFinder's `statusOpenValue += 2`, so BFS and A* scratch arrays never need clearing. Both tricks suit Burst NativeArrays.
- **Doors and other per-agent passability.** Model these as their own one-node regions, like RimWorld's Portal regions. Compute islands assuming doors are passable. Then, for agent-specific rules (locked doors, forbidden zones), run a region-level BFS with a small cache keyed by (islandA, islandB, traverse params, world version). Checking a version number is cheaper than RimWorld's approach of clearing the whole cache.

### Gaps
- **DF's exact update algorithm** (flood and relabel on split, how merges happen, whether it works per block) is not documented anywhere I found. Only the 16-bit per-tile id and the lag-spike behaviour are documented. Tarn Adams interviews on this were not found.
- **Stonehearth's shipped connectivity structure.** I found no public source describing a region or connectivity check in the shipped C++ engine. Whether "Pathfinder II" (BSP subspaces, 2015) actually shipped, and how ladders appear in the nav grid, is unconfirmed. The C++ engine is closed source; only the Lua is moddable.
- **RimWorld 1.3+ code.** `ReachabilityCache` and the exact `ClearCache` trigger conditions were not re-verified in 1.3+ code. The 1.6 pathfinder is now "fully multithreaded and batched" (see Q4), and how it interacts with reachability was not inspected.
- **ONI internals.** Its PathProber and NavGrid internals (per-agent cost flood? update cadence?) are known here only from call stacks and patch notes. There is no design write-up.
- **No technical information found** for Prison Architect, Colony Survival, Gnomoria or Kenshi.
- **Timberborn.** Its districts and path networks are mentioned in [Dev Log #2: Diving into districts](https://steamcommunity.com/games/1062090/announcements/detail/3004447489495592942) (beavers follow paths you build), but no reachability data structure was described.

---

## Q2. How big are regions or chunks, and how are vertical moves (stairs, ladders, climbing 1 to 2 steps) handled in 3D games?

### Takeaway
Shipped coarse units are small and fixed-size:
- RimWorld regions: 12×12 cells, 2D.
- Going Medieval regions: 420 nodes.
- Ureña's sectors: 16×16 × 8 z-levels.
- Factorio chunks: 32×32, 2D.
- effective-hearth (a Stonehearth mod): a "chunk_size" of 16 in its path cache.

Vertical handling is the weakest documented area. DF's connectivity cache ignores climbing and flying. Ureña's first sectorization broke on elevation changes. No source documents how Stonehearth or Going Medieval link ladders or stairs into regions.

### Cited Findings
- **RimWorld** regions are 2D, capped at `GridSize = 12` (12×12) and snapped to a global 12-cell grid. Doors are separate one-cell Portal regions. There is no vertical dimension. — [Region.cs](https://github.com/josh-m/RW-Decompile/blob/master/Verse/Region.cs); [RegionMaker.cs](https://github.com/josh-m/RW-Decompile/blob/master/Verse/RegionMaker.cs) [decompiled]
- **Going Medieval** regions contain 420 nodes (grid spaces). The dimensions were not stated, and vertical movement was not described. — [MMT #18](https://foxyvoxel.io/2022/03/14/mmt18/) [official]
- **Ureña's 3D prototype:**
  - Sectors are 16×16 in x/y and span all 8 z-levels. Walking agents change elevation by ramps.
  - The first implementation wrongly created a new region at every elevation change.
  - The fix used each tile's existing "reachable neighbours" data, restricted to neighbours inside the same sector.
  - Sector edges are checked for openness in every direction, including diagonals and up/down.
  
  — [Ureña 2018](https://www.goodreads.com/author_blog_posts/17574318-sectorizing-a-three-dimensional-map) [community/dev blog]
- **Factorio** chunks are 32×32 and 2D. Components are stored only for perimeter tiles. — [FFF #317](https://cf-www.factorio.com/blog/post/fff-317) [official]
- **Dwarf Fortress:**
  - Movement is 3D. The pathfinder treats distance like a 3D chess king (Chebyshev).
  - Dwarves prefer ramps over stairs, or even over horizontal travel, when changing z-level.
  
  — [DF Wiki: Maximizing framerate](https://dwarffortresswiki.org/index.php/Maximizing_framerate) [community]
  - Group ids are stored per tile in each map block's `walkable`/`levelmap` field. — [DF bug 12894](https://dwarffortressbugtracker.com/view.php?id=12894) [community]
  - The connectivity cache "does not account for climbing or flying". — [DFHack gui/pathable](https://docs.dfhack.org/en/latest/docs/tools/gui/pathable.html)
- **Stonehearth:**
  - Its Alpha 11-era pathfinder ran A* on a navigation grid "voxel by voxel". Radiant planned a navigation-mesh approach that would step through larger regions, estimated at 5 to more than 200 times faster. — [Desktop Tuesday: Idle Musings](https://www.stonehearth.net/desktop-tuesday-idle-musings/) [official; search-snippet, the page could not be fetched]
  - "Pathfinder II" (posted 2015-07-21) turns the grid into subspaces using **Binary Space Partitioning** and runs A* over the subspaces. Subspace sizes are not given. — [Pathfinder II dev blog thread](https://discourse.stonehearth.net/t/dev-blog-pathfinder-ii-terms-of-enspeedment/14824) [official]
- **effective-hearth** exposes `chunk_size: 16` in its path-cache config. The README does not explain it. — [effective-hearth](https://github.com/soulnanli/effective-hearth) [community]
- **ONI** (a 2D side view) has a NavGrid with a fixed number of per-cell transition links (`maxLinksPerCell`, 17 at the time of the crash report). This suggests ladders, poles and similar transitions are stored as explicit per-cell links. — [Klei bug r35162](https://forums.kleientertainment.com/klei-bug-tracker/oni/crash-out-of-nav-links-need-to-increase-maxlinkspercell17-r35162/) [community crash log; the interpretation is inferred]

### Inferences
- **For our game, model vertical moves as explicit edges in the cell graph, not as a separate system:**
  - Step up or down by 1 or 2 blocks.
  - Ladder segments are vertical edges between standable or "hanging" nodes.
  - Scaffolding gives standable nodes on its top surface plus ladder-like vertical edges.
  
  Region flooding then follows these edges, so a ladder joining two terraces automatically merges their regions or islands. ONI's per-cell link table (a fixed number of transition slots per cell) is a reasonable shape for this in Burst. Keep a small fixed array of "special links" (ladder up/down, scaffold) per node, alongside the implicit neighbour moves.
- **Label regions by reachable-neighbour floods, never by height bands.** Ureña's pitfall shows that a terrace cliff higher than 2 must split regions, and a ledge of 2 or less must not.
- **Chunk size:**
  - 16×16 columns × full world height is consistent with Ureña's recommendation and Stonehearth modders' use of 16.
  - At 512×512 that gives 32×32 = 1,024 chunks.
  - A dirty-chunk re-flood touches about 256 columns × the standable levels in each, a few hundred to a few thousand nodes. That is small enough to run several per frame in Burst (estimate).
- **Do not repeat DF's mistake** of keeping a connectivity cache that ignores some move types. If villagers can climb 2, the connectivity graph must include climb-2 edges, or targets reachable only by climbing will be wrongly rejected.

### Gaps
- Exact region dimensions in Going Medieval, and how it links floors, stairs and ladders, were not found.
- No public source describes Stonehearth ladders in the nav grid, its "sub-voxel" paths, or its "trackers"/"sensors" internals beyond the Alpha 15 patch-note line.
- DF's handling of stairs and ramps inside the connectivity groups (for example, whether up/down stairs count as normal adjacencies in the group flood) is not documented in what I found.

---

## Q3. What failure modes and pitfalls were reported (stale caches, doors, multiple levels, rebuild spikes), and how were they solved?

### Takeaway
The recurring problems are:
1. Stale or incorrect connectivity after edits (Going Medieval, DF overflow).
2. Expensive A* runs to unreachable targets when there is no cheap pre-check, or when an agent bypasses it (Stonehearth, DF's trapped moody dwarves, DF pets).
3. Rebuild spikes on frequent toggles (DF doors and bridges, Stonehearth nav-grid rebuilds).
4. Caches that grow or get cleared wholesale (RimWorld, Stonehearth).
5. Connectivity that ignores some movement modes (DF climbing and flying).

The fixes are: bounded local rebuilds, region ids checked before A*, node caps on A*, batching and threading, and treating doors as separate one-cell regions.

### Cited Findings
- **DF: 16-bit group id overflow.** Past about 32,767 groups, new buildings and dug tiles become unreachable and dwarves stop doing those jobs. Save/reload does not fix it. Reported on v50.13 in 2024 and unresolved as of 2024-08-22. — [DF bug 12894](https://dwarffortressbugtracker.com/view.php?id=12894) [community/contributor]
- **DF: trapped dwarves bypass the connectivity check.** A trapped dwarf in a strange mood can force a path to an unreachable workshop, skipping the connectivity check. The wiki calls this "pretty much the only time pathfinding actually causes FPS issues" (bug 8698). Squad members locked inside keep pathing to a mission and the game "can grind to a near halt". — [DF Wiki: Maximizing framerate](https://dwarffortresswiki.org/index.php/Maximizing_framerate) [community]
- **DF: lag spikes from connectivity updates.** Doors, drawbridges and repeater-linked objects trigger them. The advice is to operate them by lever, wall off areas with changing water, and avoid designating large areas for smoothing at once (bug 5986). — [DF Wiki: Maximizing framerate](https://dwarffortresswiki.org/index.php/Maximizing_framerate) [community]
- **DF: how much pathing costs overall.**
  - The wiki says unit turns take over 60% of processing in large forts, "of which less than 10% is actually pathfinding related".
  - Forum profiling puts pathing at about 6% of a tick, and says lag more often comes from updating the connectivity map, stockpile item searches and line of sight.
  - Caverns and open quarry pits are "pathfinding traps".
  
  — [DF Wiki: Maximizing framerate](https://dwarffortresswiki.org/index.php/Maximizing_framerate); [Steam "FPS death"](https://steamcommunity.com/app/975370/discussions/0/597405077977812863/) [community; the forum claims are search-snippet level and sources disagree]
- **DF: pets and closed doors.** Closed but unlocked doors do not split connectivity for pets, so trapped pets search the whole map. — [Steam "FPS death"](https://steamcommunity.com/app/975370/discussions/0/597405077977812863/) [community; search-snippet]
- **DF: map layout advice changed.** The Path wiki page now advises being "as closed as possible", to reduce the number of tiles searched. Older versions said "as open as possible". — [DF Wiki: Path](https://dwarffortresswiki.org/index.php/Path) [community; search-snippet]
- **Stonehearth: unbounded A* and repeated searches.**
  - Proving a target unreachable scans 14,000+ nodes, which can cause out-of-memory crashes on 32-bit builds.
  - About 10 hearthlings may each recompute the same route.
  - The mod's fixes: cap A* at 4,000 nodes (configurable 100 to 50,000), and cache paths keyed by start and end regions (`max_entries` 1,000, `ttl_ms` 60,000, `explore_rate` 0.05 to recompute occasionally and detect shortcuts).
  - Claimed results: about 75% less A* CPU, 30–55% cache hit rate, tested on 1.1.0.949.
  
  — [effective-hearth](https://github.com/soulnanli/effective-hearth) [community/mod claim]
- **Stonehearth: nav-grid and search-cache costs:**
  - Each building plan copies every finished building in the world into its own navigation grid, twice. This causes plan pauses of 10 to 25 s and occasional multi-minute freezes; after the fix, pauses were at most 8 s and usually under 1 s.
  - Each restock errand creates a native search cache that persists for the session. Median restock search time grew to 22–578 game-seconds over a day; after the fix, 0–11 s.
  - Every running path search listens to every item lease released in the town. Its share of Lua time fell from 7.2% to 1.5% after the fix.
  - Test setup: 112 hearthlings and 44 buildings.
  
  — [steady-hearth](https://github.com/Smaraputra/steady-hearth) [community/mod measurements]
- **Stonehearth: late-game chokes on pathfinding.** Late-game towns (30+ hearthlings) are reported to choke on pathfinding, and a player reported that "buildings for some reason blow up the pathfinder". — [effective-hearth](https://github.com/soulnanli/effective-hearth); [Discourse: Performance issues, road to high pop](https://discourse.stonehearth.net/t/performance-issues-my-road-to-high-pop/15440) [community; the Discourse quote is search-snippet level]
- **Stonehearth Pathfinder II: rebuild cost and worst case.** The developer said the cost of rebuilding subspaces as the world changes "barely shows up on the profiler". The acknowledged worst case is very varied terrain where every grid space becomes its own subspace, which brings the cost back to roughly that of the old pathfinder. — [Pathfinder II thread (2015-07-21)](https://discourse.stonehearth.net/t/dev-blog-pathfinder-ii-terms-of-enspeedment/14824) [official]
- **Going Medieval: stale regions.** Known bug: "Regions and Areas of the map do not refresh properly sometimes". As a result, settlers cannot reach mineable voxels or walk through newly built doors. — [RPGCodex repost](https://rpgcodex.net/forums/threads/going-medieval-a-3d-voxel-colony-sim-now-in-early-access.138824/page-2) [official text via repost; search-snippet]
- **RimWorld: defensive engineering and caps:**
  - Every rebuild and query entry point has a re-entrancy guard (`working`). `CanReach` logs an error and returns false. `TryGenerateRegionFrom` returns null.
  - The rebuild catches exceptions and continues.
  - `RegionTraverser` throws if a region is reopened after being closed.
  - Mods frequently trigger exceptions in `RegionTraverser.BreadthFirstTraverse` and errors in `RegionLink.Register` (more than two regions on one link).
  
  — [Reachability.cs](https://github.com/josh-m/RW-Decompile/blob/master/Verse/Reachability.cs); [RegionMaker.cs](https://github.com/josh-m/RW-Decompile/blob/master/Verse/RegionMaker.cs); [RegionAndRoomUpdater.cs](https://github.com/josh-m/RW-Decompile/blob/master/Verse/RegionAndRoomUpdater.cs); [RegionTraverser.cs](https://github.com/josh-m/RW-Decompile/blob/master/Verse/RegionTraverser.cs) [decompiled]; [Steam discussion](https://steamcommunity.com/app/294100/discussions/0/1743346190277391872) [search-snippet]
- **RimWorld: cache invalidation is all or nothing.** `ReachabilityCache.Clear()` empties everything; the only finer options are per pawn and per hostile. — [ReachabilityCache.cs](https://github.com/josh-m/RW-Decompile/blob/master/Verse/ReachabilityCache.cs) [decompiled]
- **RimWorld: A* search cap.** A* stops with `NotFound` after `SearchLimit = 160000` nodes. — [PathFinder.cs](https://github.com/josh-m/RW-Decompile/blob/master/Verse.AI/PathFinder.cs) [decompiled]
- **RimWorld 1.6 performance work.** The official changelog says "the pathfinding system is now fully multithreaded and batched", that many systems were rewritten to spread their workload, and that pawns and things are ticked less often in some cases (for example, off camera). — [RimWorld 1.6 public changelog](https://docs.google.com/document/d/e/2PACX-1vRCjqVtPQDFGu4POiKTUd_8o3U2Asdhx99SOvcgU66ABdYtk3Cgndd53yJ6BC4tZX530pp_m6lf4Z9P/pub) [official; search-snippet]
- **ONI:**
  - "Out of nav links" crashes happen when a cell exceeds `maxLinksPerCell` (17).
  - A mod user claims the base game never adds payloads to update lists, so their reachability is never updated.
  - Klei fixed pathfinding lock contention (Nov 2024) and a `ReachabilityMonitor.cs` crash (Nov 2025).
  
  — [Klei bug r35162](https://forums.kleientertainment.com/klei-bug-tracker/oni/crash-out-of-nav-links-need-to-increase-maxlinkspercell17-r35162/); [Fast Track thread](https://kleiforums.com/forums/topic/138444-beta-fast-track-performance-mod-for-oxygen-not-included/); [Klei update r2633](https://kleiforums.com/game-updates/oni-alpha/700386-r2633/) [mixed; search-snippet]
- **Ureña: elevation and threading pitfalls.**
  - Region ids broke at elevation changes. The bug was spotted because visibly contiguous areas had different region numbers in a visualizer.
  - Some requests had to be stopped after 300 tile checks because they blocked the main thread.
  - Copying the 8 MB pathfinding data to other cores was rejected because the copy would freeze the main thread.
  
  — [Ureña 2018](https://www.goodreads.com/author_blog_posts/17574318-sectorizing-a-three-dimensional-map) [community]
- **Factorio: abstraction ignores entities.** The abstract layer ignores entities, so it can suggest routes through blocked areas. Because the abstract layer is only a heuristic, the base A* still routes around obstacles. — [FFF #317](https://cf-www.factorio.com/blog/post/fff-317) [official]

### Inferences
- **For our constantly edited world, the most dangerous pitfalls and their guards:**
  - **Stale labels (Going Medieval).** Make "dirty → rebuild" a single code path that runs before any reachability query in the same tick. Add a debug overlay like RimWorld's `drawRegionDirties` or DFHack's `gui/pathable`, plus a test that compares island ids with a brute-force flood after random edits.
  - **Unreachable work targets triggering full A*** (Stonehearth's 14k nodes, DF's trapped agents). Always gate A* with the island check. Also cap A* nodes, as RimWorld (160k) and effective-hearth (4k) do. When a job fails the island check, mark it "unreachable for island X" until the world version changes, so dozens of agents do not retry it every tick.
  - **Agents trapped in a tiny island** (DF moody dwarves and pets) keep searching. With island-bucketed job lists, a trapped villager sees only the jobs in its own island, so it searches nothing.
  - **Id overflow (DF).** Recompute compact island ids every relabel and use int32.
  - **Rebuild spikes from rapid toggles (DF doors and bridges).** Keep doors and gates as separate one-node regions whose state is checked at query time, as RimWorld's Portal regions are, so toggling them never re-floods. Batch all edits in a tick into one rebuild.
  - **Move types missing from connectivity (DF climbing).** The connectivity graph must use exactly the same move rules as the A* expansion: step ≤2, ladders, scaffolding. Share one Burst function for "neighbours of node" between both.
  - **Wholesale cache clearing (RimWorld).** Prefer version-stamped entries, or entries keyed by island id, which change automatically on relabel.
- **Threading.** RimWorld 1.6 batches and multithreads pathfinding, and ONI moved to async pathfinding with parallel trackers. Both support the same plan for DOTS: rebuild connectivity in a single job at a sync point, then run many A* jobs in parallel against read-only connectivity arrays.

### Gaps
- No primary source gives RimWorld's measured region rebuild times or reachability cache hit rates.
- The internals of RimWorld performance mods (Performance Fish, RocketMan) regarding regions and reachability were not retrieved in this pass.
- No developer statement on how DF fixes or plans to fix the 16-bit overflow was found.
- Stonehearth's developer-side handling of unreachable targets (beyond the async "ready when path found" AI pattern) is undocumented.

---

## Q4. How do they combine regions with A* (region-level search first, then local A*)?

### Takeaway
Three patterns appear:
- **Gate then cell A*.** RimWorld runs a region-BFS `CanReach` (with cache) before any A*. A* then works on cells and switches to a **region-graph heuristic** (a Dijkstra over regions from the destination) only after many nodes have been opened.
- **Abstract search as heuristic.** Factorio runs a reverse, resumable search over chunk components and uses its distances as the base A* heuristic.
- **Region-first targeting.** Going Medieval and RimWorld's `GenClosest` flood regions outward to *find* the target, then pathfind once to it. Stonehearth's Pathfinder II and Ureña's prototype run A* over the regions or subspaces themselves, then refine locally.

### Cited Findings
- **RimWorld `PathFinder.FindPath`:**
  - **Reachability gate.** Before A*, it calls `pawn.CanReach` (ByPawn) or `map.reachability.CanReach` and returns `PawnPath.NotFound` if the target is unreachable.
  - **Grid and open list.** The cell grid `calcGrid` has size mapX × mapZ. The open list is a `FastPriorityQueue<CostNode>`. Open/closed status values increase by 2 per search and reset only at 65435, which is another generation-stamp trick.
  
  — [PathFinder.cs](https://github.com/josh-m/RW-Decompile/blob/master/Verse.AI/PathFinder.cs) [decompiled]
- **RimWorld heuristic:**
  - **Normal mode.** The octile distance is multiplied by a strength factor. Animals use 1.75. Humans use a curve on horizontal distance: (40 → 1.0) and (120 → 2.8).
  - **Switch to region heuristics.** Once the number of opened nodes reaches **100,000 for colonists** or **2,000 for others**, A* calls `regionCostCalculator.Init(...)` and restarts the open list. From then on the heuristic is `regionCostCalculator.GetPathCostFromDestToRegion(cell) × RegionHeuristicWeightByNodesOpened(nodesOpened)`. The weight curve points are (0 → 1), (3500 → 1), (4500 → 5), (30000 → 50), (100000 → 500).
  - **Limits and costs.** `SearchLimit = 160000`. Move ticks are 13 cardinal and 18 diagonal. Door costs come from `TicksToOpenNow`, or 300 to bash.
  
  — [PathFinder.cs](https://github.com/josh-m/RW-Decompile/blob/master/Verse.AI/PathFinder.cs) [decompiled]
- **RimWorld nearest-thing search.** `GenClosest.ClosestThingReachable` does a region BFS (default 30 regions) over per-region thing listers, and falls back to a global scan with a `CanReach` check per candidate. Tynan (2014) put the switch to global search at about 40 cells of path distance. — [GenClosest.cs](https://github.com/josh-m/RW-Decompile/blob/master/Verse/GenClosest.cs) [decompiled]; [Ludeon forum](https://ludeon.com/forums/index.php?msg=34212) [official; search-snippet]
- **Tynan's own framing:** regions were "never for pathfinding; only for spatial analysis". This is consistent with the code, where regions provide reachability, nearest-thing searches and a fallback heuristic, but A* still walks cells. — [devtrackers.gg (Tynan tweet)](https://devtrackers.gg/rimworld/p/e5609c94-tweets-by-tynansylvester-on-01-jun) [official]
- **Factorio:**
  - The base pathfinder is classic A*. The abstract pathfinder runs **in reverse from the goal**, is **resumable** (its explored nodes are kept and the search continues when the base search reaches an area not yet covered), and supplies the heuristic. That heuristic is the abstract distance at the chunk component of the base node.
  - The base A* is still free to deviate from the abstract route.
  
  — [FFF #317](https://cf-www.factorio.com/blog/post/fff-317) [official]
- **Going Medieval.** It identifies the target's region and only the regions to cross. Item searches flood regions outward until one contains the item, and only then pathfind. — [MMT #18](https://foxyvoxel.io/2022/03/14/mmt18/) [official]; [RPGCodex repost](https://rpgcodex.net/forums/threads/going-medieval-a-3d-voxel-colony-sim-now-in-early-access.138824/page-2) [search-snippet]
- **Stonehearth Pathfinder II.** A* runs over BSP subspaces and considers every grid space in a subspace at once. The developer claims it beats the old voxel-by-voxel A* even in the worst case. — [Pathfinder II thread](https://discourse.stonehearth.net/t/dev-blog-pathfinder-ii-terms-of-enspeedment/14824) [official]
- **effective-hearth (Stonehearth mod)** caches whole paths keyed by (start region, end region) with a TTL and a 5% chance of recomputing anyway. — [effective-hearth](https://github.com/soulnanli/effective-hearth) [community]
- **Ureña.** Routing is hierarchical: about 10 to 20 region centres, with low-level routes between consecutive centres of about 20 tiles. At the time of writing, the A* change to use only region centres was still pending. — [Ureña 2018](https://www.goodreads.com/author_blog_posts/17574318-sectorizing-a-three-dimensional-map) [community]
- **Dwarf Fortress** uses A* (per the wiki) with traffic designations that change costs: high-traffic corridors and low-traffic dead-end rooms. Connectivity groups act as the pre-check. — [DF Wiki: Path](https://dwarffortresswiki.org/index.php/Path) [search-snippet]; [DF Wiki: Maximizing framerate](https://dwarffortresswiki.org/index.php/Maximizing_framerate) [community]

### Inferences
- **Recommended pipeline for dozens of agents looking for work targets in our game:**
  1. **Island filter, O(1).** Bucket open jobs and items by `islandId` of their work position. For a "touch" job such as mining a block, use the set of islands of the standable cells adjacent to the block, like RimWorld's Touch mode `AddAllowedAdjacentRegions`. An agent considers only buckets matching its own island. This removes unreachable jobs before any search.
  2. **Choosing the nearest target.** Either do a RimWorld-style region BFS outward from the agent's region, scanning per-region job and item lists with a cap of about 30 regions and then a global fallback within the island, or a Going Medieval-style flood. This gives path-distance ordering without A*.
  3. **Path.** Run cell A* over standable nodes in Burst. Use a heuristic that is octile/3D distance, optionally upgraded to Factorio's approach: a reverse, resumable Dijkstra over the region graph from the goal, used as the heuristic. This matters most on terraced maps, where straight-line distance badly underestimates the path around cliffs (the same problem as Factorio's "biters around a lake" case).
  4. **Safety.** Cap A* nodes, as RimWorld (160k) and effective-hearth (4k, configurable) do. Treat hitting the cap as "retry later", not as "unreachable", because the island check already proved it is reachable.
  5. **Optional path cache** keyed by (start region, end region, world version), as effective-hearth does. It suits repeated haul routes, for example stockpile to workshop.
- **Why the region graph, not a full HPA* abstraction, is enough.** The region graph from Q1 already provides the islands, the region BFS for nearest-target search and the Dijkstra heuristic. One structure serves all three uses, as it does in RimWorld. Full HPA* (Botea, Müller & Schaeffer, 2004; known from background knowledge, not re-verified this session), with precomputed intra-cluster entrance distances, would add rebuild cost on every edit for little gain at 512×512.

### Gaps
- `RegionCostCalculator` internals (how region-to-region costs are estimated, for example via link midpoints) were not read in this pass. Only the call site and weight curve were seen.
- How the RimWorld 1.6 batched, multithreaded pathfinder changed the gate, heuristic and region interplay was not documented in the sources retrieved.
- Going Medieval's exact two-level search (region A* versus flood, local A*) is not described beyond the devlog summary.
