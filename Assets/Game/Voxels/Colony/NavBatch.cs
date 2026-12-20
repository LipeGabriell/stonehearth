using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// Request for a single path search in a parallel batch.
    /// Goals are stored in a shared flat array at [GoalOffset, GoalOffset + GoalCount).
    /// </summary>
    public struct NavBatchRequest
    {
        public int3 Start;
        public int GoalOffset;
        public int GoalCount;
        public int MaxExpansions;
    }

    /// <summary>
    /// Result of a single path search in a parallel batch.
    /// Path steps are written into a shared flat array at [PathOffset, PathOffset + PathLength).
    /// </summary>
    public struct NavBatchResult
    {
        public byte Found;
        public byte Capped;
        public int UsedExpansions;
        public int PathOffset;
        public int PathLength;
    }

    /// <summary>
    /// Parallel A* pathfinding across worker threads using <see cref="NavCore.Search"/>.
    /// Each job item allocates its own temporary native scratch containers so multiple
    /// villagers, orc patrols, and wildlife can compute paths concurrently.
    /// </summary>
    [BurstCompile]
    public struct NavBatchJob : IJobParallelFor
    {
        [ReadOnly] public Hearth.Voxels.VoxelReader.JobView World;
        [ReadOnly] public NativeArray<NavBatchRequest> Requests;
        [ReadOnly] public NativeArray<int3> AllGoals;
        public int MaxPathLengthPerRequest;
        public int PocketProbe;

        [NativeDisableParallelForRestriction] public NativeArray<int3> OutPaths;
        public NativeArray<NavBatchResult> OutResults;

        public void Execute(int index)
        {
            NavBatchRequest req = Requests[index];
            if (req.GoalOffset < 0 || req.GoalCount <= 0 || req.GoalOffset > AllGoals.Length - req.GoalCount)
            {
                OutResults[index] = default;
                return;
            }
            int pathBase = index * MaxPathLengthPerRequest;

            var goals = new NativeList<int3>(math.max(1, req.GoalCount), Allocator.Temp);
            for (int i = 0; i < req.GoalCount; i++)
                goals.Add(AllGoals[req.GoalOffset + i]);

            var path = new NativeList<int3>(256, Allocator.Temp);
            var nodes = new NativeHashMap<int3, NavCore.Node>(4096, Allocator.Temp);
            var heap = new NativeList<NavCore.Open>(1024, Allocator.Temp);
            var steps = new NativeList<NavStep>(32, Allocator.Temp);
            var seen = new NativeHashSet<int3>(512, Allocator.Temp);
            var queue = new NativeList<int3>(512, Allocator.Temp);
            var memo = new NativeHashMap<int3, byte>(4096, Allocator.Temp);

            int maxExp = req.MaxExpansions > 0 ? req.MaxExpansions : Nav.MaxExpansions;
            var reader = World.Open();
            byte found = (byte)NavCore.Search(
                ref reader,
                req.Start,
                ref goals,
                ref path,
                ref nodes,
                ref heap,
                ref steps,
                ref seen,
                ref queue,
                ref memo,
                maxExp,
                PocketProbe,
                out int used,
                out int capped);

            // Never return a partial route as a successful arrival.
            if (path.Length > MaxPathLengthPerRequest) { found = 0; capped = 1; }
            int len = found != 0 ? path.Length : 0;
            for (int i = 0; i < len; i++)
                OutPaths[pathBase + i] = path[i];

            OutResults[index] = new NavBatchResult
            {
                Found = found,
                Capped = (byte)(capped != 0 ? 1 : 0),
                UsedExpansions = used,
                PathOffset = pathBase,
                PathLength = len,
            };
        }
    }

    /// <summary>
    /// Helper to schedule and complete <see cref="NavBatchJob"/> on worker threads.
    /// </summary>
    public static class NavBatch
    {
        public const int DefaultMaxPathLength = 512;

        public static JobHandle Schedule(
            in Hearth.Voxels.VoxelReader.JobView world,
            NativeArray<NavBatchRequest> requests,
            NativeArray<int3> allGoals,
            NativeArray<int3> outPaths,
            NativeArray<NavBatchResult> outResults,
            int maxPathLengthPerRequest = DefaultMaxPathLength,
            int batchSize = 1,
            JobHandle dependency = default)
        {
            if (maxPathLengthPerRequest <= 0 || batchSize <= 0 || outResults.Length < requests.Length ||
                (long)maxPathLengthPerRequest * requests.Length > outPaths.Length)
                throw new System.ArgumentException("Invalid batch or path buffer size.");
            var job = new NavBatchJob
            {
                World = world,
                Requests = requests,
                AllGoals = allGoals,
                MaxPathLengthPerRequest = maxPathLengthPerRequest,
                PocketProbe = Nav.PocketProbe,
                OutPaths = outPaths,
                OutResults = outResults,
            };
            return job.Schedule(requests.Length, batchSize, dependency);
        }
    }
}
