using System.Collections.Generic;
using Hearth.Voxels;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// Todas as colunas do mundo de onde se chega a pé a um ponto (degraus de até 2, sem água funda), no
    /// terreno gerado, sem as obras de ninguém. O passo a pé vale nos dois sentidos, então a mancha que
    /// sai do ponto é a de quem chega a ele. Corre fora do quadro.
    /// </summary>
    [BurstCompile(CompileSynchronously = true)]
    struct WalkFloodJob : IJob
    {
        public CartSurface Surface;
        public int3 From;
        /// <summary>Um bit por coluna (x + z × largura).</summary>
        public NativeBitArray Reached;

        public void Execute()
        {
            int2 size = Surface.Config.WorldSizeInColumns * Surface.Config.SubchunkSize.xz;
            using var queue = new NativeQueue<int3>(Allocator.Temp);
            var open = queue;
            if (math.any(From.xz < 0) || math.any(From.xz >= size)) return;
            // O ponto pode estar numa obra (estrada cortada, pilar): vale o chão gerado da coluna.
            if (!Surface.StandableOnFoot(From))
            {
                int ground = Surface.FootHeight(From.xz, CartSurface.Blocked);
                if (ground != CartSurface.Blocked) From.y = ground;
            }
            Reached.Set(From.x + From.z * size.x, true);
            open.Enqueue(From);
            while (open.TryDequeue(out int3 at))
                for (int d = 0; d < 4; d++)
                {
                    int2 xz = at.xz + (d == 0 ? new int2(1, 0) : d == 1 ? new int2(-1, 0) : d == 2 ? new int2(0, 1) : new int2(0, -1));
                    if (math.any(xz < 0) || math.any(xz >= size) || Reached.IsSet(xz.x + xz.y * size.x)) continue;
                    int y = Surface.FootHeight(xz, at.y);
                    if (y == CartSurface.Blocked) continue;
                    int3 next = new int3(xz.x, y, xz.y);
                    if (!Surface.FootStep(at, next)) continue;
                    Reached.Set(xz.x + xz.y * size.x, true);
                    open.Enqueue(next);
                }
        }
    }

    public partial class TravelSystem
    {
        sealed class Flood
        {
            public JobHandle Handle;
            public NativeBitArray Reached;
            public NativeHashMap<VoxelDeltaKey, ushort> Edits;
            public NativeHashMap<VoxelDeltaKey, byte> Water;
            public NativeHashMap<int3, Entity> Loaded;

            public void Dispose()
            {
                Handle.Complete();
                Reached.Dispose();
                Edits.Dispose();
                Water.Dispose();
                Loaded.Dispose();
            }
        }

        /// <summary>O mundo vai embora (ou a viagem para): espera as rotas, que leem o mapa dele.</summary>
        protected override void OnStopRunning() => FinishPlans();

        /// <summary>Espera tudo o que esta viagem tem em segundo plano.</summary>
        void FinishPlans()
        {
            foreach (Pending p in _pending.Values) p.Handle.Complete();
            foreach (Pending p in _orphans) p.Handle.Complete();
            foreach (Pending p in _queries.Values) p.Handle.Complete();
            foreach (Flood f in _floods.Values) f.Handle.Complete();
            _preview?.Handle.Complete();
            _previewFree?.Handle.Complete();
            _wayHome?.Handle.Complete(); // EXTRA-4: a volta mais rápida
        }

        readonly Dictionary<Entity, Flood> _floods = new Dictionary<Entity, Flood>();

        /// <summary>De onde se chega a pé a um ponto, para o mundo todo (WalkFloodJob): falso enquanto a conta
        /// corre; pronta, Reaches responde por coluna até ForgetFlood. Uma por quem pede.</summary>
        public bool FloodLater(Entity asker, int3 from)
        {
            if (!CanPlan) return true;
            if (!_floods.TryGetValue(asker, out Flood f))
            {
                CartSurface surface = Surface();
                int2 size = surface.Config.WorldSizeInColumns * surface.Config.SubchunkSize.xz;
                f = new Flood
                {
                    Reached = new NativeBitArray(size.x * size.y, Allocator.Persistent),
                    Edits = new NativeHashMap<VoxelDeltaKey, ushort>(1, Allocator.Persistent),
                    Water = new NativeHashMap<VoxelDeltaKey, byte>(1, Allocator.Persistent),
                    Loaded = new NativeHashMap<int3, Entity>(1, Allocator.Persistent),
                };
                surface.Edits = f.Edits;
                surface.WaterKept = f.Water;
                surface.Loaded = f.Loaded;
                f.Handle = new WalkFloodJob { Surface = surface, From = from, Reached = f.Reached }.Schedule();
                _floods[asker] = f;
                if (PlanAtOnce) f.Handle.Complete();
            }
            if (!f.Handle.IsCompleted) return false;
            f.Handle.Complete();
            return true;
        }

        /// <summary>Desta coluna chega-se ao ponto (ou não há conta pronta, e nada se exclui)?</summary>
        public bool Reaches(Entity asker, int2 column)
        {
            if (!_floods.TryGetValue(asker, out Flood f) || !f.Handle.IsCompleted) return true;
            int2 size = _config.GetSingleton<VoxelWorldConfig>().WorldSizeInColumns * _config.GetSingleton<VoxelWorldConfig>().SubchunkSize.xz;
            return math.all(column >= 0) && math.all(column < size) && f.Reached.IsSet(column.x + column.y * size.x);
        }

        public void ForgetFlood(Entity asker)
        {
            if (!_floods.TryGetValue(asker, out Flood f)) return;
            f.Dispose();
            _floods.Remove(asker);
        }
    }
}
