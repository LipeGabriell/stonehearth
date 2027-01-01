using System.Collections.Generic;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels.Construction
{
    /// <summary>
    /// O olhar de uma obra: o que falta, em que etapa está, que blocos dá para pôr agora e de onde. Vale para todos,
    /// de um quadro para o outro, até o plano mudar (ConstructionSite.Version) ou o chão em volta mudar (as edições
    /// dos pedaços de terreno que a obra toca). Antes, cada pessoa livre refazia essa conta do zero.
    /// </summary>
    public partial class ConstructionSystem
    {
        sealed class SiteLook
        {
            public uint Version;
            public int Tasks = -1;
            /// <summary>Em que olhada o chão foi conferido (uma vez por sistema e por quadro basta).</summary>
            public int Seen;
            public long Ground;
            /// <summary>O plano já foi comparado com o que está no mundo.</summary>
            public bool Checked;
            public SiteCount Count;

            /// <summary>Os blocos da etapa que dá para pôr, na ordem do plano, achados até a tarefa <see cref="Next"/>.</summary>
            public readonly List<(int Index, List<int3> Spots)> Open = new List<(int, List<int3>)>();
            public int Next;
            public int3 Tree;
        }

        /// <summary>De onde se alcança um bloco pode estar fora da obra: a folga da caixa, para os lados e para cima ou baixo.</summary>
        static readonly int3 LookMargin = new int3(CharacterScale.ReachRadius, CharacterScale.Reach + 2, CharacterScale.ReachRadius);

        readonly Dictionary<Entity, SiteLook> _looks = new Dictionary<Entity, SiteLook>();
        /// <summary>A olhada de agora: o mundo não muda dentro dela.</summary>
        int _looking;
        NativeHashMap<int3, Entity> _ground;
        int3 _groundSize;

        /// <summary>Testes: esquece o que já olhou; a próxima pergunta é respondida do zero.</summary>
        public void ForgetLooks() => _looks.Clear();

        void BeginLooking()
        {
            _looking++;
            _ground = SystemAPI.GetSingleton<VoxelWorldState>().LoadedSubchunks;
            _groundSize = SystemAPI.GetSingleton<VoxelWorldConfig>().SubchunkSize;
        }

        SiteLook LookAt(Entity site, DynamicBuffer<BuildTask> tasks, uint version)
        {
            if (!_looks.TryGetValue(site, out SiteLook look)) _looks.Add(site, look = new SiteLook());
            bool samePlan = look.Version == version && look.Tasks == tasks.Length;
            if (samePlan && look.Seen == _looking) return look;
            if (!samePlan)
            {
                NativeArray<BuildTask> all = tasks.AsNativeArray();
                BuildScan.Count(ref all, out look.Count);
                look.Version = version;
                look.Tasks = tasks.Length;
            }
            long ground = GroundStamp(look.Count.Lo - LookMargin, look.Count.Hi + LookMargin);
            look.Seen = _looking;
            if (samePlan && ground == look.Ground) return look;
            look.Ground = ground;
            look.Checked = false;
            look.Open.Clear();
            look.Next = 0;
            look.Tree = new int3(0, int.MinValue, 0);
            return look;
        }

        SiteLook LookAt(Entity site) =>
            LookAt(site, EntityManager.GetBuffer<BuildTask>(site), EntityManager.GetComponentData<ConstructionSite>(site).Version);

        /// <summary>O chão entre dois cantos, como número: outro a cada bloco posto ou tirado, e a cada pedaço de
        /// terreno que entra ou sai da memória.</summary>
        long GroundStamp(int3 lo, int3 hi)
        {
            int3 from = VoxelMath.WorldToSubchunk(lo, _groundSize), to = VoxelMath.WorldToSubchunk(hi, _groundSize);
            long stamp = 17;
            for (int y = from.y; y <= to.y; y++)
            for (int z = from.z; z <= to.z; z++)
            for (int x = from.x; x <= to.x; x++)
            {
                stamp *= 1000003L;
                if (!_ground.TryGetValue(new int3(x, y, z), out Entity e)) continue;
                stamp += 1 + e.Index + e.Version * 65537L;
                if (EntityManager.HasComponent<SubchunkVersion>(e)) stamp = stamp * 1000003L + EntityManager.GetComponentData<SubchunkVersion>(e).EditVersion;
            }
            return stamp;
        }

        /// <summary>A caixa de tudo o que a obra põe ou tira (falso: não há nada no plano).</summary>
        public bool BoxOf(Entity site, out int3 lo, out int3 hi)
        {
            SiteLook look = LookAt(site);
            lo = look.Count.Lo;
            hi = look.Count.Hi;
            return look.Tasks > 0;
        }

        /// <summary>Compara o plano com o mundo: o que já está lá conta como feito, o que sumiu volta a faltar.</summary>
        SiteLook CheckPlan(Entity entity, ref ConstructionSite site, DynamicBuffer<BuildTask> tasks)
        {
            SiteLook look = LookAt(entity, tasks, site.Version);
            if (look.Checked) return look;
            int changed = 0;
            if (_overlay.IsEmpty)
            {
                NativeArray<BuildTask> all = tasks.AsNativeArray();
                BuildScan.Check(ref _world, ref all, (byte)(_digging ? 1 : 0), out changed);
            }
            else
                for (int i = 0; i < tasks.Length; i++)
                {
                    BuildTask t = tasks[i];
                    if (!BuildScan.Recheck(ref _world, ref t, BlockAt(t.Voxel), _digging)) continue;
                    tasks[i] = t;
                    changed++;
                }
            if (changed > 0)
            {
                site.Version += (uint)changed;
                look = LookAt(entity, tasks, site.Version);
            }
            look.Checked = true;
            return look;
        }

        /// <summary>Scaffolding the site no longer needs, if any: a tower stays while any remaining work is out
        /// of reach from the ground it stands on (see TowerNeeded).</summary>
        public bool FindTakeDown(Entity site, out SiteWork work)
        {
            work = default;
            DynamicBuffer<ScaffoldTower> towers = EntityManager.GetBuffer<ScaffoldTower>(site, true);
            if (towers.Length == 0) return false;
            int top = LookAt(site).Count.Top;
            for (int i = 0; i < towers.Length; i++)
            {
                if (top > towers[i].Base.y + CharacterScale.Reach) continue;
                work = new SiteWork { Kind = WorkKind.TakeDown, TowerIndex = i, TowerBase = towers[i].Base, TowerTop = towers[i].Top };
                return true;
            }
            return false;
        }

        /// <summary>
        /// Voxels of the current stage that can be worked on now (supported, not reserved), lowest
        /// first, with the feet voxels a villager could stand in to reach each. The caller picks
        /// one it can walk to, and leaves the lists of spots as they are: they are everyone's.
        /// </summary>
        public void Candidates(Entity site, System.Func<int3, bool> reserved, List<(int Index, List<int3> Spots)> result, int max)
        {
            result.Clear();
            DynamicBuffer<BuildTask> tasks = EntityManager.GetBuffer<BuildTask>(site);
            SiteLook look = LookAt(site, tasks, EntityManager.GetComponentData<ConstructionSite>(site).Version);
            if (look.Count.Remaining == 0) return;
            Select(site);
            for (int k = 0; result.Count < max; k++)
            {
                if (k == look.Open.Count && !FindNextOpen(look, tasks)) break;
                if (!reserved(tasks[look.Open[k].Index].Voxel)) result.Add(look.Open[k]);
            }
            TreeInTheWay = look.Tree;
            if (look.Count.Ladders == 0) return;
            // A ladder may only be reachable from its top (down into a pit): its highest rungs that
            // can go in now are offered first, the lowest ones after them.
            int fromTheTop = 0;
            for (int i = tasks.Length - 1; i >= 0 && fromTheTop < 2; i--)
            {
                BuildTask task = tasks[i];
                if (task.Block != BlockIds.Ladder || task.Done || task.Stage != look.Count.Stage || reserved(task.Voxel)) continue;
                if (IsSatisfied(task) || !IsSupported(task.Voxel, task.Block)) continue;
                int already = result.FindIndex(c => c.Index == i);
                if (already >= 0) result.RemoveAt(already);
                var spots = new List<int3>();
                StandSpots(task.Voxel, spots);
                result.Insert(fromTheTop++, (i, spots));
            }
        }

        /// <summary>O próximo bloco da etapa que dá para pôr, guardado para quem perguntar depois.</summary>
        bool FindNextOpen(SiteLook look, DynamicBuffer<BuildTask> tasks)
        {
            while (look.Next < tasks.Length)
            {
                int i = look.Next++;
                BuildTask task = tasks[i];
                if (task.Done || task.Stage != look.Count.Stage || IsSatisfied(task)) continue;
                // A standing trunk is not built over: the woodcutter fells the tree first (its
                // leaves and fruit may be built over: they go when it falls, the building stays).
                if (task.Block != BlockIds.Air && BlockAt(task.Voxel) == BlockIds.Log) { look.Tree = task.Voxel; continue; }
                if (task.Block != BlockIds.Air && !IsSupported(task.Voxel, task.Block)) continue;
                var spots = new List<int3>();
                StandSpots(task.Voxel, spots);
                look.Open.Add((i, spots));
                return true;
            }
            return false;
        }
    }
}
