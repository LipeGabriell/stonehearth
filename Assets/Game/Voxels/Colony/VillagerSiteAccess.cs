using System.Collections.Generic;
using Hearth.Voxels.Construction;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// A obra sem acesso. Quem não acha caminho nem lugar para andaime marca a obra para todos os que
    /// estão na mesma ilha de chão: ninguém procura de novo nem tira material do estoque para ela até o
    /// terreno mudar ali (ou a espera acabar, que ela dobra a cada falha). O motivo fica na ficha da obra.
    /// </summary>
    public partial class VillagerSystem
    {
        struct NoAccess
        {
            public double Until;
            public int Strikes;
            /// <summary>As edições do chão em volta do bloco quando falhou.</summary>
            public int Edits;
            public int3 Voxel;
        }

        readonly Dictionary<(Entity Site, int Island), NoAccess> _noAccess = new Dictionary<(Entity, int), NoAccess>();
        readonly List<int3> _accessSpots = new List<int3>();
        int _accessFinished;
        /// <summary>A maior espera de uma obra sem acesso quando nada muda perto dela (segundos).</summary>
        public const double MostNoAccessWait = 160.0;

        /// <summary>A ilha de chão em que a pessoa está (-1: ainda não se sabe, e então nada é guardado).</summary>
        int IslandOf(Entity v) => NavIslands.IslandAt(EntityManager.GetComponentData<VillagerBody>(v).Feet);

        int EditsAround(int3 voxel)
        {
            _accessSpots.Clear();
            return EditsNear(_accessSpots, voxel);
        }

        double _nextAccessLook;

        /// <summary>O motivo na ficha da obra vale por 3 segundos: enquanto a marca durar, é renovado uma vez por
        /// segundo, haja ou não alguém procurando serviço (e fica até alguém olhar de novo). A marca de um chão
        /// que mudou sai.</summary>
        void KeepNoAccessReasons()
        {
            if (_noAccess.Count == 0 || (_now < _nextAccessLook && _now >= _nextAccessLook - 2.0) || _construction == null) return;
            _nextAccessLook = _now + 1.0;
            List<(Entity, int)> gone = null;
            foreach (var pair in _noAccess)
            {
                Entity site = pair.Key.Site;
                if (!EntityManager.Exists(site) || !EntityManager.HasComponent<ConstructionSite>(site)) { (gone ??= new List<(Entity, int)>()).Add(pair.Key); continue; }

                if (EditsAround(pair.Value.Voxel) != pair.Value.Edits) { (gone ??= new List<(Entity, int)>()).Add(pair.Key); continue; }
                ConstructionSite s = EntityManager.GetComponentData<ConstructionSite>(site);
                if (s.Status != SiteStatus.Complete && !s.Paused && !s.Draft) _construction.ReportBlocked(site, BlockReason.Unreachable, pair.Value.Voxel);
            }
            if (gone != null) foreach (var key in gone) _noAccess.Remove(key);
        }

        /// <summary>Alguém desta ilha já viu que não se chega a esta obra, e nada mudou desde então.</summary>
        bool KnownOutOfReach(Entity v, Entity site)
        {
            if (_accessFinished != ConstructionSystem.Finished)
            {
                // Algo ficou pronto (uma escada, uma ponte): todo caminho vale outra olhada.
                _accessFinished = ConstructionSystem.Finished;
                _noAccess.Clear();
            }
            if (_noAccess.Count == 0) return false;
            int island = IslandOf(v);
            if (island < 0 || !_noAccess.TryGetValue((site, island), out NoAccess no)) return false;
            if (_now >= no.Until) return false;
            if (EditsAround(no.Voxel) != no.Edits) { _noAccess.Remove((site, island)); return false; }
            return true;
        }

        void MarkOutOfReach(Entity v, Entity site, int3 voxel)
        {
            int island = IslandOf(v);
            if (island < 0) return;
            int strikes = _noAccess.TryGetValue((site, island), out NoAccess was) ? was.Strikes + 1 : 1;
            _noAccess[(site, island)] = new NoAccess
            {
                Until = _now + math.min(UnreachableSeconds * (1 << math.min(strikes - 1, 4)), MostNoAccessWait),
                Strikes = strikes, Edits = EditsAround(voxel), Voxel = voxel,
            };
            if (_noAccess.Count <= 512) return;
            var old = new List<(Entity, int)>();
            foreach (var pair in _noAccess) if (_now > pair.Value.Until || !EntityManager.Exists(pair.Key.Site)) old.Add(pair.Key);
            foreach (var key in old) _noAccess.Remove(key);
        }

        /// <summary>
        /// Há caminho até um destes lugares de trabalho? A mesma memória de <see cref="StartWalk(Entity, List{int3})"/>:
        /// o que alguém dali acabou de não alcançar não é procurado de novo até o chão mudar. Antes, cada pessoa livre
        /// procurava outra vez o mesmo bloco, e era isso que mais travava o quadro.
        /// </summary>
        /// <remarks><paramref name="wait"/>: o chão acabou de mudar e a resposta sai em uns quadros; vale esperar.</remarks>
        /// <remarks><paramref name="apart"/>: é de outra ilha, e continuará sendo enquanto o chão for este.</remarks>
        bool WayToWork(Entity v, List<int3> spots, out bool searched, out bool wait, out bool apart)
        {
            searched = wait = apart = false;
            int3 feet = EntityManager.GetComponentData<VillagerBody>(v).Feet;
            ForgetWaysWhenSomethingIsFinished();
            Reach reach = NavIslands.Ask(EntityManager, feet, spots);
            if (reach == Reach.No) { apart = true; return false; }
            if (reach == Reach.Unknown && NavIslands.Settling(EntityManager, feet, spots)) { wait = true; return false; }
            ulong key = GoalsKey(spots, feet);
            if (_noWay.TryGetValue(key, out NoWay no) && _now < no.Until
                && (_now < no.Failed + RetryAfterAChange || EditsNear(spots, feet) == no.Edits))
                return false;
            searched = true;
            if (Nav.FindPath(ref _w, feet, spots, _path)) { _noWay.Remove(key); return true; }
            RememberNoWay(spots, feet, key, MostNoAccessWait);
            return false;
        }

        /// <summary>Os blocos de uma obra que são de outra ilha que não a de quem olha: ninguém dali precisa perguntar por
        /// eles de novo enquanto a lista da obra e as ilhas forem as mesmas.</summary>
        sealed class ApartBlocks
        {
            public int List, Islands;
            public readonly HashSet<int> Tasks = new HashSet<int>();
        }
        readonly Dictionary<(Entity Site, int Island), ApartBlocks> _apart = new Dictionary<(Entity, int), ApartBlocks>();
        readonly ApartBlocks _nowhere = new ApartBlocks();

        ApartBlocks ApartFrom(Entity v, Entity site)
        {
            int island = IslandOf(v);
            if (island < 0) { _nowhere.Tasks.Clear(); return _nowhere; } // não se sabe onde está: nada fica guardado
            if (!_apart.TryGetValue((site, island), out ApartBlocks apart))
            {
                if (_apart.Count > 512) _apart.Clear();
                _apart.Add((site, island), apart = new ApartBlocks());
            }
            int list = _construction.TurnOf(site);
            if (apart.List == list && apart.Islands == NavIslands.Turn) return apart;
            apart.List = list;
            apart.Islands = NavIslands.Turn;
            apart.Tasks.Clear();
            return apart;
        }

        readonly Dictionary<(Entity Site, int3 Voxel, int3 From), NoWay> _noScaffold = new Dictionary<(Entity, int3, int3), NoWay>();

        /// <summary>Procurar lugar para andaime é caro: o que falhou há pouco, dali, espera o chão mudar.</summary>
        bool ScaffoldWorthATry(Entity v, Entity site, int3 stuck)
        {
            if (_noScaffold.Count == 0) return true;
            int3 from = EntityManager.GetComponentData<VillagerBody>(v).Feet >> 4;
            return !_noScaffold.TryGetValue((site, stuck, from), out NoWay no) || _now >= no.Until
                || (_now >= no.Failed + RetryAfterAChange && EditsAround(stuck) != no.Edits);
        }

        void RememberNoScaffold(Entity v, Entity site, int3 stuck)
        {
            if (!ScaffoldWorthATry(v, site, stuck)) return; // não se procurou agora: vale a falha de antes
            if (_noScaffold.Count > 512) _noScaffold.Clear();
            _noScaffold[(site, stuck, EntityManager.GetComponentData<VillagerBody>(v).Feet >> 4)] =
                new NoWay { Until = _now + UnreachableSeconds, Failed = _now, Edits = EditsAround(stuck) };
        }

        /// <summary>Dá para chegar ao pé de um andaime? Só diz não quando a conta das ilhas tem certeza.</summary>
        bool CanGetTo(Entity v, int3 cell)
        {
            Nav.WorkSpots(ref _w, cell, _accessSpots);
            return _accessSpots.Count == 0 || NavIslands.Ask(EntityManager, EntityManager.GetComponentData<VillagerBody>(v).Feet, _accessSpots) != Reach.No;
        }

        /// <summary>
        /// O andaime que dá acesso a um bloco preso, com o pé onde esta pessoa chega: um que ela não
        /// alcança é recusado e o seguinte é procurado, antes de qualquer tora sair do estoque.
        /// </summary>
        bool PlanReachableScaffold(Entity v, Entity site, int3 stuck, out ConstructionSystem.SiteWork scaffold)
        {
            for (int tries = 0; tries < 6; tries++)
            {
                if (!PlanWayUp(site, stuck, out scaffold)) return false;
                if (CanGetTo(v, scaffold.TowerBase)) return true;
                _construction.RejectScaffoldBase(scaffold.TowerBase);
            }
            scaffold = default;
            return false;
        }

        bool PlanWayUp(Entity site, int3 stuck, out ConstructionSystem.SiteWork scaffold)
        {
            if (_construction.PlanScaffoldFor(site, stuck, out scaffold)) return true;
            // Out of reach of any column: put one up as a way onto the work instead. The
            // way up can be anywhere the stand spots connect to on foot (a roof's eave
            // for its ridge).
            var spots = new List<int3>();
            _construction.StandSpots(site, stuck, spots);
            if (_construction.PlanAccessScaffold(site, spots, out scaffold)) return true;
            if (spots.Count == 0) return false;
            var region = new List<int3>();
            Nav.Flood(ref _w, spots, 160, region);
            region.Sort((a, b) => a.y.CompareTo(b.y));
            if (region.Count > 60) region.RemoveRange(60, region.Count - 60);
            return _construction.PlanAccessScaffold(site, region, out scaffold);
        }
    }
}
