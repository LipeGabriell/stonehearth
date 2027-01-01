using System;
using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>A trilha pisada (H2-2), para quem pergunta se o mundo tem alguma.</summary>
    public static class Trails
    {
        public static bool Any(EntityManager em)
        {
            TrailSystem trails = em.World.GetExistingSystemManaged<TrailSystem>();
            return trails != null && trails.TrailCount > 0;
        }

        [Serializable]
        public sealed class TrailSave
        {
            public List<GameSave.V3> cells = new List<GameSave.V3>();
            /// <summary>Pontos e marcas (1: é trilha, 2: já foi nossa) de cada bloco, na ordem de cells.</summary>
            public List<int> points = new List<int>();
            public List<int> flags = new List<int>();
            public double decayedAt, budget;
        }
    }

    /// <summary>
    /// O chão por onde se passa muito vira caminho sozinho (H2-2). Cada passo de aldeão sobre grama
    /// ou terra natural soma 1 ao bloco pisado (o de carroça, 3); com CartRules.TrailAt pontos ele
    /// vira trilha; cada bloco perde CartRules.TrailDecayPerDay por dia, e a trilha abaixo de
    /// CartRules.TrailKeep volta a ser grama. No máximo CartRules.TrailPerSecond blocos mudam por
    /// segundo no mundo. Bloco posto pelo jogador, lavoura, areia e pedra nunca contam. A tabela
    /// guarda só os blocos pisados e é salva; quem viaja (BASE-2) soma do mesmo jeito.
    /// </summary>
    [UpdateInGroup(typeof(VoxelWorldSystemGroup))]
    [UpdateAfter(typeof(VillagerSystem))]
    [UpdateBefore(typeof(VoxelEditSystem))]
    public partial class TrailSystem : SystemBase
    {
        const byte IsTrail = 1, Ours = 2;

        struct Cell
        {
            public int Points;
            public byte Flags;
        }

        NativeHashMap<int3, Cell> _cells;
        /// <summary>Passos ainda não contados (o bloco de apoio e os pontos).</summary>
        readonly Dictionary<int3, int> _steps = new Dictionary<int3, int>();
        readonly Dictionary<Entity, int3> _last = new Dictionary<Entity, int3>();
        readonly List<int3> _scratch = new List<int3>();
        EntityQuery _walkers, _state;
        double _decayedAt = -1, _budget;
        float _tick;

        public int TrailCount { get; private set; }

        protected override void OnCreate()
        {
            _cells = new NativeHashMap<int3, Cell>(256, Allocator.Persistent);
            _walkers = GetEntityQuery(ComponentType.ReadOnly<Villager>(), ComponentType.ReadOnly<VillagerBody>(), ComponentType.Exclude<Travelling>());
            _state = GetEntityQuery(typeof(VoxelWorldState));
            RequireForUpdate<VoxelWorldState>();
            RequireForUpdate<VoxelWorldConfig>();
        }

        protected override void OnDestroy()
        {
            if (_cells.IsCreated) _cells.Dispose();
        }

        /// <summary>Alguém pisou numa célula (os pés): soma ao bloco de baixo.</summary>
        public void Step(int3 feet, int points)
        {
            int3 support = feet - new int3(0, 1, 0);
            _steps.TryGetValue(support, out int n);
            _steps[support] = n + points;
        }

        /// <summary>Pontos de um bloco (de apoio), para testes e a ficha.</summary>
        public int PointsAt(int3 support) => _cells.TryGetValue(support, out Cell c) ? c.Points : 0;

        protected override void OnUpdate()
        {
            EntityManager em = EntityManager;
            Entity colony = Colony.Ensure(em);
            if (!em.HasComponent<WorldTime>(colony)) return;
            double now = em.GetComponentData<WorldTime>(colony).Seconds;
            float dt = em.HasComponent<ColonyClock>(colony) ? em.GetComponentData<ColonyClock>(colony).DeltaTime(SystemAPI.Time.DeltaTime) : SystemAPI.Time.DeltaTime;
            if (dt <= 0f) return;
            // Os passos dos aldeões no mundo: uma vez por célula nova.
            using (var walkers = _walkers.ToEntityArray(Allocator.Temp))
            using (var bodies = _walkers.ToComponentDataArray<VillagerBody>(Allocator.Temp))
                for (int i = 0; i < walkers.Length; i++)
                {
                    int3 feet = bodies[i].Feet;
                    if (_last.TryGetValue(walkers[i], out int3 was) && was.Equals(feet)) continue;
                    bool first = !_last.ContainsKey(walkers[i]);
                    _last[walkers[i]] = feet;
                    if (!first && math.csum(math.abs(was.xz - feet.xz)) >= 1) Step(feet, CartRules.TrailStep);
                }
            if (_last.Count > 512) _last.Clear();
            _budget = math.min(_budget + dt * CartRules.TrailPerSecond, CartRules.TrailPerSecond);
            _tick -= dt;
            if (_tick > 0f) return;
            _tick = 0.25f;
            if (_decayedAt < 0) _decayedAt = now;
            Count(em);
            Decay(now);
            Convert(em);
        }

        bool Natural(EntityManager em, in VoxelWorldState world, int3 support, ushort block)
        {
            if (block == BlockIds.Trail) return true;
            if (block != BlockIds.Grass && block != BlockIds.GrassDark && block != BlockIds.ColdGrass && block != BlockIds.Moss && block != BlockIds.Dirt) return false;
            if (_cells.TryGetValue(support, out Cell c) && (c.Flags & Ours) != 0) return true;
            VoxelWorldConfig config = SystemAPI.GetSingleton<VoxelWorldConfig>();
            int3 sub = VoxelMath.WorldToSubchunk(support, config.SubchunkSize);
            var key = new VoxelDeltaKey(sub, VoxelMath.LocalIndex(support - sub * config.SubchunkSize, config.SubchunkSize));
            return !world.Deltas.ContainsKey(key); // posto ou mexido pelo jogador: não conta
        }

        ushort BlockOf(EntityManager em, int3 at, ref VoxelReader reader)
        {
            if (reader.IsLoaded(at)) return reader.Block(at);
            TravelSystem travel = World.GetExistingSystemManaged<TravelSystem>();
            if (travel == null) return BlockIds.Air;
            ushort block = travel.BlockAt(at);
            reader = VoxelReader.Create(em); // BlockAt termina os trabalhos e invalida o que o leitor guardava
            return block;
        }

        void Count(EntityManager em)
        {
            if (_steps.Count == 0) return;
            em.CompleteAllTrackedJobs();
            VoxelWorldState world = _state.GetSingleton<VoxelWorldState>();
            VoxelReader reader = VoxelReader.Create(em);
            foreach (var pair in _steps)
            {
                ushort block = BlockOf(em, pair.Key, ref reader);
                if (!Natural(em, world, pair.Key, block)) continue;
                _cells.TryGetValue(pair.Key, out Cell c);
                c.Points = math.min(255, c.Points + pair.Value);
                if (block == BlockIds.Trail) c.Flags |= IsTrail | Ours;
                _cells[pair.Key] = c;
            }
            _steps.Clear();
        }

        void Decay(double now)
        {
            double every = WorldTime.DayLength / CartRules.TrailDecayPerDay;
            while (now - _decayedAt >= every)
            {
                _decayedAt += every;
                _scratch.Clear();
                foreach (var pair in _cells) _scratch.Add(pair.Key);
                foreach (int3 at in _scratch)
                {
                    Cell c = _cells[at];
                    c.Points = math.max(0, c.Points - 1);
                    if (c.Points == 0 && c.Flags == 0) _cells.Remove(at);
                    else _cells[at] = c;
                }
            }
        }

        /// <summary>Muda o que passou dos limites, até o orçamento de blocos por segundo.</summary>
        void Convert(EntityManager em)
        {
            if (_budget < 1) return;
            _scratch.Clear();
            foreach (var pair in _cells)
            {
                bool trail = (pair.Value.Flags & IsTrail) != 0;
                if ((!trail && pair.Value.Points >= CartRules.TrailAt) || (trail && pair.Value.Points < CartRules.TrailKeep)) _scratch.Add(pair.Key);
            }
            _scratch.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.z != b.z ? a.z.CompareTo(b.z) : a.y.CompareTo(b.y));
            foreach (int3 at in _scratch)
            {
                if (_budget < 1) break;
                _budget -= 1;
                Cell c = _cells[at];
                if ((c.Flags & IsTrail) == 0)
                {
                    c.Flags |= IsTrail | Ours;
                    VoxelWorldBootstrap.RequestEdit(em, at, BlockIds.Trail);
                    RoadIndex.Mark(em); // a busca de caminho deixa de subestimar o passo mais rápido
                }
                else
                {
                    c.Flags = Ours;
                    VoxelWorldBootstrap.RequestEdit(em, at, BlockIds.Grass);
                }
                _cells[at] = c;
            }
            int trails = 0;
            foreach (var pair in _cells) if ((pair.Value.Flags & IsTrail) != 0) trails++;
            TrailCount = trails;
        }

        // ------------------------------------------------------------------ save

        public Trails.TrailSave Capture()
        {
            var dto = new Trails.TrailSave { decayedAt = _decayedAt, budget = _budget };
            foreach (var pair in _cells)
            {
                dto.cells.Add(new GameSave.V3(pair.Key));
                dto.points.Add(pair.Value.Points);
                dto.flags.Add(pair.Value.Flags);
            }
            return dto;
        }

        public void Restore(Trails.TrailSave dto)
        {
            _cells.Clear();
            _steps.Clear();
            _last.Clear();
            TrailCount = 0;
            _decayedAt = -1;
            if (dto == null) return;
            _decayedAt = dto.decayedAt;
            _budget = dto.budget;
            for (int i = 0; i < dto.cells.Count; i++)
            {
                var c = new Cell { Points = dto.points[i], Flags = (byte)dto.flags[i] };
                _cells[dto.cells[i].I] = c;
                if ((c.Flags & IsTrail) != 0) TrailCount++;
            }
        }
    }
}
