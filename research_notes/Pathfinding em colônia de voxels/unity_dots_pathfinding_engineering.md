# Engineering fast, spike-free grid pathfinding in Unity DOTS / Burst (and comparable C#/C++ game code)

Scope: data layout, node storage, precomputed move masks, jobs/threading, time-slicing, caching, existing Unity packages, and ECS concurrency gotchas. Target context: Unity 6 + Entities 1.x + Burst; current implementation is a Burst direct-call A* reading voxels through an EntityManager-based reader, ~1.3 µs/node, 9000-node cap, many agents, voxel world edited every second, 512x512 columns, 16^3 subchunks.

Research date: 2026-12-12. Fewer than 30 tool calls; several primary pages (InnoGames "DungeonBurst" part 2, the A* Pathfinding Project multithreading page, a Unity forum "Burst jobified 2D pathfinder" thread, a StackOverflow "jobs+Burst slower" question) could not be fetched (connection reset, 404, 401). They are listed in Gaps.

### Context: what the current implementation does (from the repo, not the web)
- `Nav.MaxExpansions = 9000`. Search scratch is `NativeHashMap<int3, NavCore.Node>` (capacity 16384) for nodes, `NativeList<NavCore.Open>` as a heap, `NativeHashSet<int3>` for seen, and a `NativeHashMap<int3, byte>` "memo" (capacity 65536). Containers are `Allocator.Persistent`, created once and reused. `IsWalkable`/`Neighbours` evaluate feet + body voxels + ladders + placed objects through `ref VoxelReader` for each candidate step (8 columns, up/down at most `MaxClimb`). The file also has a global `Expansions` counter that "callers spread path searches over frames with". — [Nav.cs](file:///D:/Projetos/stonehearth/Assets/Game/Voxels/Colony/Nav.cs)
- Arithmetic from the stated numbers: 9000 nodes × 1.3 µs ≈ 11.7 ms for one capped or failed search on the main thread. That is ~70% of a 16.7 ms (60 fps) frame. One unreachable-goal request is enough to cause a visible spike.

---

## Q1. What is a realistic per-node cost for Burst A* on a 3D grid with precomputed move masks, and what changes produce 5-20x speedups over a lookup-heavy implementation?

### Takeaway
No published source gives a clean "ns per expanded node" for Burst A* on a 3D voxel grid; that number has to come from your own benchmark. The surrounding evidence is consistent, though. Implementation quality alone causes 10x (vs average) to 100x (vs worst) spreads on the same grid map. Allocation during search costs "at least an order of magnitude". Hash-map node storage, on-the-fly neighbour evaluation and large priority queues are the usual hot spots. Replacing them with flat index arrays plus generation stamps, a per-cell move mask (no voxel reads in the inner loop), a compact integer-cost queue, and fewer nodes (weighted or hierarchical heuristics) is how you get the 5-20x. Managed C# already reaches roughly 0.3 µs per closed node with a good implementation, so 1.3 µs/node in Burst points to lookup and hashing overhead, not raw compute.

### Cited Findings

**Spread between fast and slow A\* implementations (same algorithm, same grid)**
- DigiPen's intro AI course has students write grid A* and holds a speed contest. Over hundreds of students, the fastest implementations are ~100x faster than the slowest and ~10x faster than the average. On one map: fastest ~200 µs per path, average ~2500 µs, slowest >20,000 µs (Rabin & Sturtevant, *Game AI Pro* ch. 17, 2013). — [Game AI Pro ch.17 "Pathfinding Architecture Optimizations"](http://www.gameaipro.com/GameAIPro/GameAIPro_Chapter17_Pathfinding_Architecture_Optimizations.pdf)
- Memory allocation during a search "can increase search times by at least an order of magnitude". Preallocate a node pool at start and reuse it. — [Game AI Pro ch.17, §17.5](http://www.gameaipro.com/GameAIPro/GameAIPro_Chapter17_Pathfinding_Architecture_Optimizations.pdf)
- Put the A* bookkeeping in the map representation: each node has a flag saying whether it is closed, so there is no separate closed list. "If an id is used instead of a Boolean flag, the search can avoid having to reset the nodes in the closed list between most searches" (the generation counter / search-id trick). — [Game AI Pro ch.17, §17.5](http://www.gameaipro.com/GameAIPro/GameAIPro_Chapter17_Pathfinding_Architecture_Optimizations.pdf)
- Caching successors: "Storing the neighbors of each node explicitly, rather than traversing more expensive data structures, can result in significant improvements in speed, at the cost of additional memory." This is the same idea as a precomputed per-cell move mask. — [Game AI Pro ch.17, §17.10](http://www.gameaipro.com/GameAIPro/GameAIPro_Chapter17_Pathfinding_Architecture_Optimizations.pdf)
- Don't consider the parent as a neighbour. This saves about 1/branching-factor (1/8 on a grid). The Jump Point Search line of work removes further redundant grid expansions. — [Game AI Pro ch.17, §17.9](http://www.gameaipro.com/GameAIPro/GameAIPro_Chapter17_Pathfinding_Architecture_Optimizations.pdf)
- Open list: break f-ties toward larger g. When there are few distinct f-values, keep a list per f-value (a bucket queue, LIFO within a bucket gives similar tie-breaking). Cache the last-inserted node, because it is often popped immediately. When the open list is tiny (<10-30 nodes), an unsorted array can win. Weak-heaps are one faster heap variant. — [Game AI Pro ch.17, §17.8](http://www.gameaipro.com/GameAIPro/GameAIPro_Chapter17_Pathfinding_Architecture_Optimizations.pdf)
- Weighted heuristic `f = g + w·h` with w ≈ 1.1-1.5 gives "a tremendous speed-up at the possible expense of a slightly nonoptimal path". Larger weights suit maps with scattered obstacles such as trees and columns. With 8-way movement, use the octile heuristic `max(dx,dy) + 0.41·min(dx,dy)`. Manhattan overestimates and Euclidean underestimates. — [Game AI Pro ch.17, §17.6-17.7](http://www.gameaipro.com/GameAIPro/GameAIPro_Chapter17_Pathfinding_Architecture_Optimizations.pdf)
- "The number one optimization" is the search-space representation: time is proportional to nodes considered. For large worlds, use hierarchical pathfinding (shipped examples: *Dragon Age: Origins*, two abstraction levels over the grid; *Company of Heroes*, hex grid over a square grid). — [Game AI Pro ch.17, §17.4](http://www.gameaipro.com/GameAIPro/GameAIPro_Chapter17_Pathfinding_Architecture_Optimizations.pdf)

**Node storage and queues (Red Blob Games, page updated through Aug 2026)**
- With integer location IDs, arrays are faster than hash tables for `came_from`/`cost_so_far`. A bit vector can track "reached", with values initialized on first visit. For repeated searches, reuse static arrays and reset only the indices that were touched. — [Red Blob Games, Implementation of A*](https://www.redblobgames.com/pathfinding/a-star/implementation.html)
- Use a binary heap by default, and measure frontier size before switching. Bucketing is the author's "suspected win" when priorities fall in a narrow integer range (about 6 buckets for edge costs 1 and 5). Inserting duplicates instead of decrease-key is fine and rarely causes re-expansions with an admissible heuristic. Computing neighbours on the fly suits simple grids, and reusing a neighbour buffer avoids copies. The biggest win is exploring fewer nodes. — [Red Blob Games, Implementation of A*](https://www.redblobgames.com/pathfinding/a-star/implementation.html)
- Bucket queue vs binary heap: the literature recommends bucket queues for small bounded integer costs (Dial 1969; Burns et al. 2012). It also warns that many distinct h-values within one f-level cause bucket sparsity, which can cancel the constant-time benefit. — [SOCS bucket-aggregation paper (AAAI)](https://ojs.aaai.org/index.php/SOCS/article/download/43093/50653/47198); [Fereday & Hansen, bucket heap for bounded-suboptimal/anytime A* (SOCS)](https://ojs.aaai.org/index.php/SOCS/article/view/35976)
- One anecdotal measurement: a bucket-queue Dijkstra was ~20% faster than a binary heap on one Advent-of-Code grid. Expect tens of percent from the queue swap, not orders of magnitude. — [timvisee AoC 2021 issue #8](https://www.github.com/timvisee/advent-of-code-2021/issues/8)

**Measured C#/Burst data points (indirect)**
- Managed C# grid A* (JamieG/AStar), 8-direction, octile heuristic, maze benchmark: 47,771 cells in the closed list, path length 1,210, average solve 14 ms on a Ryzen 7 1700 @ 2.99 GHz. The author found the priority-queue enqueue to be the bottleneck (DotTrace). That works out to ≈ 0.29 µs per closed node in managed code. — [JamieG/AStar README](https://github.com/JamieG/AStar)
- Burst grid A* across a 1000×1000 grid took "50+ ms" end to end even with Burst (Sarkahn, Unity forum, Nov 2020). Replies:
  - tertle: cap nodes (e.g., 1000), return a partial path, and continue from its end; use a navmesh or precomputed partial routes.
  - DreamingImLatios: interface calls and random container access in the inner loop block vectorization, branchless code and bitmasking, so write specialized versions; use a wider-than-binary heap with SIMD compares.
  - Antypodish: chunk the map (10×10 or 20×20) with gates.
  - eizenhorn: hierarchical A*, run off the main thread spread over frames, region IDs for early "unreachable".
  — [Unity Discussions: Getting better performance out of AStar using Burst](https://discussions.unity.com/threads/getting-better-performance-out-of-astar-using-burst.1004091/)
- Fully jobified Burst A* stress test (4-neighbour grid, every agent repaths every frame, no smoothing): ~500 agents at ~16 ms/frame (~60 fps) in a build on an i7-7700HQ laptop. The author says to keep leak detection, safety checks and the Jobs Debugger off when measuring. — [CristianQiu/Unity-Pathfinding-Jobs-StressTest README](https://github.com/CristianQiu/Unity-Pathfinding-Jobs-StressTest/blob/master/README.md)
- sschoener/hpc-astar is a small MIT "Burst compatible A* on a grid" with an "unsafe heap implementation" in `Pathfinder.cs`. It has no benchmarks, but works as a reference for pointer-based Burst heap code. — [sschoener/hpc-astar](https://github.com/sschoener/hpc-astar)
- A* Pathfinding Project docs: recast graphs need far fewer nodes than grid graphs for the same area, so pathfinding is "typically faster on recast graphs". On static maps, "heuristic optimization" (landmark/ALT-style) helps. — [A* Pathfinding Project 5.4.7, Optimization](https://arongranberg.com/astar/docs/optimization.html)
- Better heuristics: Euclidean-embedding / differential heuristics (distances from a few pivot nodes, `h = |d(p,x) − d(p,y)|`, take the max over pivots). They need O(k·n) memory and "can be far more accurate than the default heuristics". Good pivots sit near edges or at common destinations. — [Game AI Pro ch.17, §17.3.3](http://www.gameaipro.com/GameAIPro/GameAIPro_Chapter17_Pathfinding_Architecture_Optimizations.pdf)
- AnyPath (Burst A* asset): ALT heuristics for any graph type, batch evaluation of many paths in one job, and "evaluate only" requests that skip path reconstruction when only reachability matters (forum post, Mar 2022; v1.5 Aug 2024). — [Unity Discussions: AnyPath](https://discussions.unity.com/t/anypath-fast-generic-a-pathfinding/874785)

### Inferences
- **Where the 1.3 µs/node goes (estimate from the code shape).** Each expansion evaluates up to 8 columns × several candidate heights. Each candidate reads feet, body cells (3 blocks tall), below-block, ladder and object occupancy through `VoxelReader`, so dozens of voxel reads per expansion, each resolving a subchunk through ECS. On top of that come one or two `NativeHashMap<int3,…>` probes per neighbour (hashing an int3) plus the memo map. Removing the voxel reads (precomputed masks) and the hashing (flat arrays) attacks the two biggest constant factors. Combined with fewer expansions from a 1.2-1.5 heuristic weight and early-unreachable rejection, a 5-20x reduction in total search time is plausible. That matches the DigiPen 10x average-to-best gap. I found no Burst-specific measurement to confirm the exact factor.
- **Realistic target.** Managed C# reaches ~0.29 µs per closed node (JamieG). A Burst search whose inner loop is "read 1-2 bytes of mask, compute index, compare stamp, push to queue" should land around 50-150 ns per expanded node on a desktop core. This is an engineering estimate with no published Burst 3D-grid source behind it, so verify with a benchmark. At ~100 ns/node, the 9000-node cap costs ~0.9 ms worst case per search, instead of ~11.7 ms.
- **Precomputed move mask: concrete layout for this game** (design inference, not from a source):
  - Represent walkability as 2.5D surfaces rather than a dense 3D byte array. For each column (x,z), store the list of standable "feet" heights (where `IsWalkable` is true). A column in a colony map rarely has more than 1-4.
  - Give each standable surface a dense node ID: per-column offset (prefix sum) + index.
  - Per node, store the feet `y` (byte/short) and a neighbour descriptor. For each of 8 directions, a small field says which surface index in the neighbour column is reachable (or none). Add up/down bits for ladders and scaffold. With ≤4 surfaces per column, 8 dirs × 3 bits ≈ 24 bits, plus ladder bits, fits in a `uint`.
  - Placed-object occupancy and the "only enter an object if it is the goal" rule become a separate per-node flag bit. Goal nodes override it at search time.
  - The search then touches only `NativeArray<uint> moveMask`, `NativeArray<short> feetY`, `NativeArray<int> gCost`, `NativeArray<int> parent`, `NativeArray<ushort/uint> stamp`. It never touches voxels.
  - On a block edit, recompute surfaces and masks only for affected columns and their 8 neighbours, within ±(body height + MaxClimb) of the edited y.
- **Generation stamps instead of clearing.** Keep `NativeArray<uint> visitStamp` the size of the node set (or of a search window) and increment the search ID per search. A node is "unvisited" if `stamp[i] != searchId`. This removes the reset cost and is the Rabin/Sturtevant "id instead of Boolean" trick. A closed bit can live in the high bit of the stamp, or in a parallel `NativeBitArray` cleared lazily by stamp.
- **Dense arrays over 512×512 columns, per worker.** With ~1-2 surfaces per column, there are about 262k-524k nodes. Per-node search state of `g` (int) + `parent` (int) + `stamp` (uint) = 12 B → ~3-6 MB per worker thread. Acceptable on desktop. Alternative: restrict each search to a window (e.g., 128×128 columns around start/goal). The 9000-node cap already implies small searches. Or use a per-subchunk-region local index plus a small hash only for overflow.
- **Queue.** Use integer costs (e.g., straight 10, diagonal 14, climb penalties as small integers) and a 4-ary heap of `(f:int, node:int)` packed into a `ulong`. Or use a bucket/radix queue when f-ranges are narrow. Expect the queue change to be worth tens of percent, not the big multiplier.
- **Node count reduction** is the remaining big lever, after the inner-loop constant factor:
  - weighted A* (w ≈ 1.2);
  - region/connectivity IDs so "unreachable" is O(1) instead of a 9000-node failure;
  - a hierarchical layer over 16×16 column regions (Factorio-style abstract heuristic, see Q2) so long paths don't expand thousands of nodes.

### Gaps
- No primary source gives a measured ns/node for Burst A* on a 3D voxel grid with neighbour masks. The InnoGames "DungeonBurst part 2: AI and pathfinding" post (Unity ECS + Burst A* on an editable grid) likely has relevant numbers, but the page reset the connection twice and the archive was blocked. URL: https://blog.innogames.com/dungeonburst-building-dungeonkeeper-with-unity-ecs-and-burst-part-2-ai-and-pathfinding/
- No controlled measurement of Burst vs Mono for A* specifically. Forum anecdotes mention ~3x for general code; unverified.
- Grid-A* benchmarks for bucket queue vs binary heap are thin (only Dijkstra anecdotes and bounded-suboptimal papers).

---

## Q2. How do shipped games keep pathfinding from causing frame spikes (budgets, queues, async)?

### Takeaway
Shipped games don't run unbounded searches synchronously in gameplay code. Three tools recur:
1. Asynchronous request/response: the reply may arrive ticks later (Factorio). RimWorld 1.6 moved to batched multithreaded jobs.
2. Budgets: per-frame milliseconds when single-threaded (A* Pathfinding Project `maxFrameTime`), node caps with partial paths, separate fast/slow queues.
3. Doing less search: hierarchical heuristics, path caches with segment reuse, negative (unreachable) caches, cheap short-range steering, region IDs.

The big wins come from avoiding or shortening searches, plus moving them off the main thread. Time-slicing many concurrent searches is explicitly called a bad idea by Rabin/Sturtevant (cache thrash, memory).

### Cited Findings

**Factorio (Wube)**
- The pathfinder is asynchronous: a unit's request gets a path "possibly after many ticks". After the 2019 hierarchical rewrite, "at normal speed, the entire search takes only a few ticks". — [FFF #317 New pathfinding algorithm (2019)](https://cf-www.factorio.com/blog/post/fff-317)
- Hierarchical heuristic: each 32×32 chunk is contracted into abstract nodes (components). Only terrain counts, entities are ignored, and component data is stored only for chunk-perimeter tiles. An abstract search runs backward from the goal using Reverse Resumable A*. Its nodes are kept and resumed on demand, and supply the heuristic for the normal base A*. The base A* can still route around entities. The abstraction is recomputed only when tiles change (e.g., landfill), not when entities are placed. — [FFF #317](https://cf-www.factorio.com/blog/post/fff-317)
- FFF #117 (2015) framed the strategy as avoiding pathfinding as much as possible. — [FFF #117 Path Finder Optimisation I](https://cf-www.factorio.com/blog/post/fff-117)
- Path cache (FFF #121):
  - A fixed number of computed paths is stored with their computation cost. When the cache is full, the cheapest-to-compute entry is evicted.
  - New requests scan whole cached paths for a usable segment, so the search becomes two short searches: A→join point and leave point→B.
  - A negative path cache stores "unreachable" results so similar requests are answered without searching.
  - A simple steering heuristic handles short distances.
  No sizes or timings are given. — [FFF #121 Path Finder Optimisation II](https://cf-www.factorio.com/blog/post/fff-121)
- Community report (anecdotal): when a scenario raised the cache count by 100x and made biters re-request a path every time they took damage, it caused severe lag. Repath triggers matter as much as search speed. — [Factorio forums thread](https://forums.factorio.com/viewtopic.php?p=610282)

**RimWorld (Ludeon), update 1.6 (2025)**
- Official changelog: "pathfinding system is now fully multithreaded and batched". Lighting is also multithreaded, and many systems were rewritten to spread their workload. — [RimWorld 1.6 public changelog](https://docs.google.com/document/d/e/2PACX-1vRCjqVtPQDFGu4POiKTUd_8o3U2Asdhx99SOvcgU66ABdYtk3Cgndd53yJ6BC4tZX530pp_m6lf4Z9P/pub)
- Unofficial decompilation analysis (community site, dated 2026-03-20, self-rated 90% confidence; **not from Ludeon**):
  - `Verse/PathFinderJob` is an `IJob` with `[BurstCompile]` running A* on NativeArrays, and multiple requests are batched and scheduled in parallel.
  - `PathFinderMapData` maintains ~13 per-cell data grids (cost, area, connectivity, water, fence, building, faction, fog, danger, darkness, perceptual…) updated with `Parallel.ForEach`, with incremental `cellDeltas` collected on the main thread.
  - Frame flow: main thread `GatherData()` → schedule jobs → workers run A* → main thread completes jobs and reads results. Jobs work on copied data.
  - Mod authors report needing rewrites for "async pathing".
  — [RimWorld Internals #003 (devizomb)](https://devizomb.github.io/Rimworld-Internals/003-parallel-safe-code-en.html); [Steam workshop comments on async pathing](https://steamcommunity.com/sharedfiles/filedetails/comments/3260446812)

**A\* Pathfinding Project (Aron Granberg), widely used Unity asset**
- `AstarPath.maxFrameTime`: "Max number of milliseconds to spend each frame for pathfinding", a per-frame time budget used when pathfinding runs on the main thread. `threadCount` sets the number of pathfinding threads (default `ThreadCount.One` in 4.2.19). — [AstarPath 4.2.4 reference](https://arongranberg.com/astar/documentation/4_2_4_75066e20/astarpath.html); [AstarPath 4.2.19 reference](https://arongranberg.com/astar/documentation/4_2_19_f7f92bb19/astarpath.html)
- Graph updates and work items run "between the path searches". Calling `AddWorkItem` very often with several threads causes idling and lowers throughput. There is an API to throttle and batch graph updates. — [AstarPath 4.2.19 reference](https://arongranberg.com/astar/documentation/4_2_19_f7f92bb19/astarpath.html); [AstarPath 4.2.4 reference](https://arongranberg.com/astar/documentation/4_2_4_75066e20/astarpath.html)
- Optimization guide (v5.4.7):
  - Enabling multithreading is "the easiest big improvement".
  - Pathfinding is usually not the bottleneck, except with large grid graphs and many agents.
  - In the guide's example, 210 agents got new destinations in the same frame and all paths completed before the next frame.
  - Path logging can cut throughput by up to 50%.
  - Use "Dynamic" repath rates (repath less when far from the target), or repath only when game logic requires it.
  - Reduce SimpleSmoothModifier segment counts.
  — [A* Pathfinding Project, Optimization (5.4.7)](https://arongranberg.com/astar/docs/optimization.html)
- 5.0 (Feb 27, 2024): grid graph scanning ~3x faster and recast scans/updates up to 3.5x faster thanks to Burst + jobs; local avoidance up to 10x faster; new ECS `FollowerEntity` movement. The post does not claim that path searches themselves moved to Burst. — [A* Pathfinding Project 5.0 announcement](https://arongranberg.com/2024/02/a-pathfinding-project-5-0/)

**Architecture advice from AI programmers**
- Rabin & Sturtevant, "Bad idea #1: simultaneous searches": time-slicing many searches at once needs a separate open list per request, and "the subsequent thrashing in the cache can be devastating". If one search can be slow, use two "check-out lanes": one queue for requests expected to be fast (judged by start-goal distance) and one for slow ones, i.e., at most two concurrent searches. A slow single search is a sign of the wrong search-space representation or missing hierarchy. — [Game AI Pro ch.17, §17.11.1](http://www.gameaipro.com/GameAIPro/GameAIPro_Chapter17_Pathfinding_Architecture_Optimizations.pdf)
- Same chapter: bidirectional A* often does about 2x the work. The continent/island "no path" case is better handled hierarchically, where the top level detects disconnected zones almost instantly. — [Game AI Pro ch.17, §17.11.2](http://www.gameaipro.com/GameAIPro/GameAIPro_Chapter17_Pathfinding_Architecture_Optimizations.pdf)
- Unity forum (Nov 2020): node cap (e.g., 1000) with partial path then continue (tertle); chunked hierarchical search with gates (Antypodish); off-main-thread search spread over frames, region IDs to reject unreachable goals, line-of-sight skipping across gates (eizenhorn). — [Unity Discussions thread](https://discussions.unity.com/threads/getting-better-performance-out-of-astar-using-burst.1004091/)

**Shared-destination techniques (many agents, few goals)**
- GPU flow fields (NativeFlowField) target thousands of agents in dynamic environments. A DOTS city-sim developer noted that flow-field caching gets hard when there are thousands of distinct goals. — [NativeFlowField thread](https://discussions.unity.com/t/nativeflowfield-gpu-powered-flow-field-generation/1676407); [NativeFlowField repo](https://github.com/nathanrun1/NativeFlowField); [Reddit r/unity DOTS caching discussion](https://red.127.pp.ua/r/unity/comments/1h10nvy/advanced_pathfinding_caching_dots_ecs/lzdrpa2/?context=3)
- AnyPath offers native Dijkstra with an optional cost budget, which gives one search to many targets. — [AnyPath thread](https://discussions.unity.com/t/anypath-fast-generic-a-pathfinding/874785)
- Path caching is contested. Rabin/Sturtevant call caching successful or failed paths a bad idea: too many unique paths, and the same request rarely recurs. Factorio ships both a positive cache with segment reuse and a negative cache. Factorio's case (many biters heading to the same target) favours caching; random point-to-point traffic does not. — [Game AI Pro ch.17, §17.11.2 "Bad Idea #3"](http://www.gameaipro.com/GameAIPro/GameAIPro_Chapter17_Pathfinding_Architecture_Optimizations.pdf); contradicted in practice by [FFF #121](https://cf-www.factorio.com/blog/post/fff-121)

**Other Unity packages (for comparison/adoption)**
- Agents Navigation (ProjectDawn/lukaschod): DOTS navigation built on Burst, Jobs, ECS and Unity.Mathematics. Requires Unity 2022.2+, Entities 1.0.11, AI Navigation 1.1.4. Systems run in the fixed-step group by default. It provides NavMesh-based pathing plus spatial partitioning and avoidance; it is not a voxel-grid A*. — [Agents Navigation manual](https://lukaschod.github.io/agents-navigation-docs/manual/index.html); [Settings](https://lukaschod.github.io/agents-navigation-docs/manual/settings.html)
- A user on the A*PP forum measured the Agents Navigation "Mass" sample with 5000 moving agents at ~2.2 ms without local avoidance and ~4.2 ms with it. Mostly movement cost, not search. — [A*PP forum: Hybrid ECS project evaluation](https://forum.arongranberg.com/t/hybrid-ecs-project-evaluation/17053)
- Other DOTS projects: DotsNav (dynamic planar navmesh, parallel path finding for many agents), Reese's com.reese.nav (multithreaded DOTS nav with flocking), sarkahn/pathfinding (Burst grid A*; slow on 1000×1000 open maps). — [DotsNav](https://github.com/longde123/dotsnav); [com.reese.nav README](https://github.com/reeseschultz/ReeseUnityDemos/blob/master/Packages/com.reese.nav/README.md); [sarkahn/pathfinding](https://github.com/sarkahn/pathfinding)
- AirPath docs set targets of <5 ms (mobile) / <10 ms (desktop) for its path work. These are vendor targets, not measurements. — [AirPath performance tuning](https://maybebool.github.io/airpath-docs/docs/advanced/performance-tuning)

**Path smoothing cost**
- A*PP advises lowering SimpleSmoothModifier segment counts, and notes that AIPath already follows paths smoothly. No timing figures. The Burst stress test skipped smoothing entirely. — [A*PP Optimization](https://arongranberg.com/astar/docs/optimization.html); [CristianQiu README](https://github.com/CristianQiu/Unity-Pathfinding-Jobs-StressTest/blob/master/README.md)

### Inferences
- **Request queue, not direct calls.** Villager AI should post a `PathRequest {start, goals, priority, maxNodes, requester, worldVersion}` into a queue and read a `PathResult` one or more frames later. This matches Factorio's "reply possibly after many ticks" and RimWorld 1.6's batched jobs. Colony villagers tolerate 1-3 frames of latency: they can play a "thinking" beat or start walking toward the goal column.
- **Scheduling pattern in Entities 1.x:**
  - Early in the frame (e.g., in a system after the voxel-edit apply point), take up to K requests and schedule one `IJobParallelFor` over them, or a set of `IJob`s. Each worker reuses a per-thread scratch set (stamp/g/parent/heap arrays, Allocator.Persistent, indexed by `[NativeSetThreadIndex]` or one scratch per batch slot).
  - Complete the handle late in the frame or next frame. RimWorld's gather→schedule→complete matches this.
  - Don't call `.Complete()` immediately after scheduling. That turns async work back into a main-thread stall and only adds scheduling overhead.
- **Budgets.** Give the batch a total node budget per frame (e.g., N_workers × ~2-5 ms worth of nodes at the measured ns/node). Sort by priority: player-commanded or urgent (fleeing, fire) first, then job-hauling, then idle wandering.
- **Partial or resumable searches.** Long requests that exceed `maxNodes` either:
  - return a partial path toward the lowest-h node, then continue from there (tertle's approach); or
  - go to a separate "slow lane" queue processed at 1 per frame (Rabin's two lanes).
  Resumable per-request state across frames is possible: keep that request's heap and stamps. But with many concurrent resumable searches you hit the memory and cache problem Rabin describes. Prefer finishing searches within a frame and making them short via hierarchy.
- **Unreachable is the worst case.** It always burns the whole cap (the 11.7 ms case). Maintain connected-component/region IDs over the walkable surface graph, updated incrementally on edits (flood-fill only touched regions). Reject impossible requests in O(1), and keep a short-lived negative cache keyed by (start region, goal region, world version).
- **Shared goals.** Stockpiles, the town banner, and storage are popular destinations. Precomputing a Dijkstra/flow map per popular goal, refreshed incrementally or periodically, turns many A* calls into array walks. Factorio-style segment-reuse caches help when many villagers commute along the same corridors. Invalidate cached data by region version on edits.

### Gaps
- No public numbers on how many paths per tick or frame Factorio or RimWorld budget. FFF #317/#121 give no per-tick step limits, and the RimWorld changelog gives no counts.
- The A* Pathfinding Project's dedicated multithreading page returned 404 (the stable and docs URLs I tried). Path-search-in-Burst status for A*PP 5.x pathfinding threads is unconfirmed.
- Unity's own NavMesh-in-jobs API (`NavMeshQuery`, experimental) was not researched; its current status in Unity 6 is unverified here.
- No measured path-smoothing (funnel/string-pulling) costs found for grid paths.

---

## Q3. What are the gotchas for Burst jobs reading ECS data while other systems edit voxels?

### Takeaway
The safest fast pattern is to not read voxel ECS data from the path jobs at all. Maintain a pathfinding-owned, flat `NativeArray` navigation grid (move masks, region IDs) outside entity chunks. Update it from voxel edits at one well-defined point in the frame, via a Burst job chained into the dependency graph. Path jobs then read it `[ReadOnly]`. Reading voxels via `BufferLookup`/`ComponentLookup` in jobs works, but ties path jobs to every system that writes voxel buffers. Structural changes force sync points that complete all jobs. Any main-thread `EntityManager` access to those buffers either stalls on, or conflicts with, in-flight path jobs.

### Cited Findings
- Lookup rules (Entities 1.3 manual):
  - Get lookups with `GetComponentLookup<T>(true)` / `GetBufferLookup<T>(true)` and mark them `[ReadOnly]`; "Always declare ComponentLookup objects as read-only unless you want to write to the components you access."
  - Chain the job onto the system `Dependency` and assign the returned handle back.
  - Random access "might lead to race conditions" if it overlaps data the job writes. Use `NativeDisableParallelForRestriction` only when you are sure the data doesn't overlap.
  - Chunk iteration is the cache-efficient path. Lookups are for arbitrary access.
  — [Entities 1.3 manual: Look up arbitrary data](https://docs.unity3d.com/Packages/com.unity.entities@1.3/manual/systems-looking-up-data.html)
- Structural changes (create/destroy entities, add/remove components, set shared component values) "can only be performed on the main thread". A sync point "waits on the main thread for the completion of all jobs that have been scheduled so far". Structural changes are "the primary cause of sync points", and moving entities between chunks can invalidate jobs that are already scheduled. — [Entities 1.3 manual: Structural changes](https://docs.unity3d.com/Packages/com.unity.entities@1.3/manual/concepts-structural-changes.html)
- Allocators:
  - `TempJob` allocations must be disposed within 4 frames. Current docs say a warning is logged, but the allocation stays valid and must still be disposed; Collections 2.3 docs describe an exception.
  - Use `Persistent` for anything that can live longer.
  - The `TempJob` pool is fixed. If it is exhausted, allocations fall back to `Persistent`, which is "significantly slower".
  - Safety checks apply to `Native*` containers, not `Unsafe*`.
  — [Unity Collections allocator overview (Unity 6.7 manual)](https://docs.unity.com/en-us/engine/6000.7/manual/analysis/performance-memory/collections/allocation/allocator-overview); [Collections 2.3 allocator overview](https://docs.unity3d.com/Packages/com.unity.collections@2.3/manual/allocator-overview.html)
- The job safety system tracks reads and writes of NativeContainers between jobs and the main thread, and throws when they conflict. — [Unity manual: The safety system in the C# Job System (2022.1)](https://docs.unity3d.com/2022.1/Documentation/Manual/JobSystemNativeContainer.html)
- A* Pathfinding Project applies graph updates and work items only between searches, using "safe update" callbacks. In 4.3+, a graph update, work item or scan first "will first block on the given dependency to ensure no race conditions occur" when a job dependency is registered. This is an explicit pattern for keeping graph mutation and job-based readers apart. — [AstarPath 4.2.19 reference](https://arongranberg.com/astar/documentation/4_2_19_f7f92bb19/astarpath.html); [AstarPath 4.3 dev reference](https://arongranberg.com/astar/documentation/dev_4_3_65_07de53e70/astarpath.html)
- RimWorld 1.6 (unofficial decompile): path jobs run on data copied and gathered on the main thread. Per-cell grids are updated from incremental `cellDeltas` collected on the main thread, each data source writing only its own array, so there is no shared mutable state during the search. — [RimWorld Internals #003](https://devizomb.github.io/Rimworld-Internals/003-parallel-safe-code-en.html)
- Factorio re-simplifies its abstract map only on tile changes, not entity placement. Expensive derived data is invalidated by a narrow class of edits. — [FFF #317](https://cf-www.factorio.com/blog/post/fff-317)
- AnyPath claims race-free live graph rebuilds and target reservation only in its managed (non-ECS) layer. Its ECS users manage memory and concurrency themselves. Queries can carry temporary graph modifications (doors/portals). — [AnyPath thread](https://discussions.unity.com/t/anypath-fast-generic-a-pathfinding/874785)
- Measurement pitfall: leak detection, safety checks and the Jobs Debugger add overhead, so disable them (or test a build) when benchmarking Burst jobs. — [CristianQiu README](https://github.com/CristianQiu/Unity-Pathfinding-Jobs-StressTest/blob/master/README.md)
- Editor-vs-build trap: one A*PP forum user reported ~900 ms per pathing update in a Unity 6 development build on Mono with 5000 agents, slower than in the editor. Benchmark in release IL2CPP/Mono builds with Burst enabled. — [A*PP forum: Hybrid ECS project evaluation](https://forum.arongranberg.com/t/hybrid-ecs-project-evaluation/17053)

### Inferences (engineering recommendations; not directly sourced)
- **Why the current EntityManager-based reader can't simply be moved into a job.** `EntityManager` access is a main-thread API. Reading buffers through it from the main thread (Burst direct call) also completes any scheduled jobs that write those components, which is a hidden stall. Once A* runs in a job, the voxel source must be job-safe. Options, in order of preference:
  1. **Pathfinding-owned nav grid** (recommended). A singleton holding `NativeArray<uint> moveMask`, `NativeArray<short> feetY`, `NativeArray<int> regionId`, per-region `version` counters, and `NativeList<int> dirtyColumns`. Voxel edit systems append dirty subchunks or columns. A Burst `RebuildNavMasksJob` (`IJobParallelFor` over dirty regions) reads voxel data and writes masks. Path jobs depend on it and read the masks `[ReadOnly]`. Only the rebuild job touches voxel ECS data.
  2. **`BufferLookup<VoxelCell>` `[ReadOnly]` in the path job.** This works, but each neighbour test pays a lookup (entity → chunk → buffer) plus the full voxel interpretation, i.e. the current 1.3 µs/node cost moved to a worker thread. It also creates a dependency from every voxel-writing system onto path jobs. Lookups must be refreshed every frame (`GetBufferLookup` in `OnUpdate` / `.Update(ref state)` in `ISystem`) and never cached across frames or structural changes.
  3. **Snapshot copy** of relevant subchunks into a flat `NativeArray` per request batch. Simple and isolates edits, but copying 16³ blocks per subchunk for long paths is wasteful. Option 1 amortizes this work across all searches.
- **Edit ordering for a world edited every second:**
  - Apply voxel edits at a fixed point (e.g., start of simulation group).
  - Then run the mask rebuild for dirty regions, then schedule path jobs.
  - Path jobs started before an edit see the old masks. Stamp each result with the nav-grid version or region versions it read. When the villager consumes a path, check whether any region it crosses changed since. If so, revalidate just the next few steps, or re-request.
  - This avoids blocking edits on path jobs. Alternatively, double-buffer the mask arrays: jobs read buffer A while edits write B, then swap after completion.
- **Don't let structural changes land mid-batch.** Spawning or destroying entities (items, placed objects) via `EntityManager` while path jobs are in flight creates a sync point that completes all jobs, which is a spike. Route these through `EntityCommandBuffer` playback at a fixed point. Keep the nav grid in plain NativeArrays (not entity components), so chunk moves can't invalidate it.
- **Container lifetimes.** Per-thread search scratch should be `Persistent` and reused (the existing code already does this on the main thread). Don't allocate per request. Avoid `TempJob` for anything that may span more than 4 frames (resumable searches). Result paths can go into a `NativeList`/`NativeStream` per batch, or into a `DynamicBuffer<PathWaypoint>` written via an ECB or in a main-thread copy-back step.
- **Parallel writes.** If an `IJobParallelFor` over requests writes per-request results into a shared NativeArray at index `i`, that is safe by construction. Writing to per-thread scratch indexed by thread index needs `[NativeDisableParallelForRestriction]` and `[NativeSetThreadIndex]`. Use these only for disjoint per-thread slices.

### Gaps
- No primary Unity documentation was retrieved stating exactly which `EntityManager` read calls complete outstanding write jobs. The claim above is standard Entities behaviour but uncited here.
- The Entities 1.3 lookup page doesn't spell out lookup invalidation on structural changes or the `ISystem` `.Update(ref state)` requirement. Those details come from general Entities knowledge, not a fetched source.
- No shipped Unity DOTS game post was found that documents double-buffering or versioning a voxel nav grid against concurrent edits (the InnoGames post may; it was unreachable).
