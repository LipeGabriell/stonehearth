using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// A saída e a chegada de um grupo a pé (BASE-2). Quem viaja anda no mundo até onde entra na
    /// estrada e, na chegada, dali até o destino; a escada nova da rota só é posta por quem já está na
    /// estrada (Build). Por isso ninguém é mandado a um lugar que fica depois de uma escada que ainda
    /// não existe: entram na estrada antes da primeira e só saem dela depois da última. E quem não acha
    /// caminho até a estrada vai por ela aos poucos (a busca dos aldeões tem limite de células); sem
    /// saída nenhuma, o grupo que ainda não partiu desiste uma vez, com o motivo.
    /// </summary>
    public partial class TravelSystem
    {
        /// <summary>Um degrau alto da rota: de onde sai e entre que células.</summary>
        readonly List<(int Index, int3 From, int3 To)> _tall = new List<(int, int3, int3)>();

        /// <summary>Quantas vezes cada um não achou caminho até a estrada (a ordem encurta a cada uma).</summary>
        readonly Dictionary<Entity, int> _hop = new Dictionary<Entity, int>();
        /// <summary>Quem já teve o aviso de que não chega à estrada, e quando pode tentar de novo do começo.</summary>
        readonly Dictionary<Entity, double> _stuckTold = new Dictionary<Entity, double>();
        /// <summary>O que o diário já disse sobre grupos que não partiram, e quando (nada de repetir).</summary>
        readonly Dictionary<string, double> _toldNoGo = new Dictionary<string, double>();

        /// <summary>O primeiro (ou o último) degrau alto juntado por Tall que pede uma escada que ainda não está
        /// de pé; int.MaxValue (ou -1) quando não há.</summary>
        int Wall(bool last)
        {
            int none = last ? -1 : int.MaxValue;
            if (_tall.Count == 0 || !CanPlan) return none;
            EntityManager.CompleteAllTrackedJobs();
            CartSurface surface = Surface();
            for (int k = 0; k < _tall.Count; k++)
            {
                var step = _tall[last ? _tall.Count - 1 - k : k];
                if (surface.LadderBlocks(step.From, step.To) > 0) return step.Index;
            }
            return none;
        }

        void Tall(IReadOnlyList<int3> route)
        {
            _tall.Clear();
            for (int i = 0; i + 1 < route.Count; i++)
                if (math.abs(route[i + 1].y - route[i].y) > CharacterScale.MaxClimb) _tall.Add((i, route[i], route[i + 1]));
        }

        void Tall(DynamicBuffer<TravelStep> route, int from)
        {
            _tall.Clear();
            for (int i = math.max(0, from); i + 1 < route.Length; i++)
                if (math.abs(route[i + 1].Cell.y - route[i].Cell.y) > CharacterScale.MaxClimb) _tall.Add((i, route[i].Cell, route[i + 1].Cell));
        }

        /// <summary>O primeiro passo da rota, a partir de um ponto, que pede escada nova (int.MaxValue: nenhum).
        /// Lê as células antes de mais nada: a rota (o buffer) tem de ser pega de novo depois.</summary>
        int NextWall(Entity g, int from)
        {
            Tall(EntityManager.GetBuffer<TravelStep>(g), from);
            return Wall(last: false);
        }

        /// <summary>Quantas toras a menos a escada seguinte pede por causa dos blocos já pagos.</summary>
        int PaidAhead(Entity g, int from, int paid)
        {
            int wall = NextWall(g, from);
            if (wall == int.MaxValue) return 0;
            DynamicBuffer<TravelStep> route = EntityManager.GetBuffer<TravelStep>(g);
            int n = Surface().LadderBlocks(route[wall].Cell, route[wall + 1].Cell);
            return n <= 0 ? 0 : TravelRules.LogsFor(n) - TravelRules.LogsFor(math.max(0, n - paid));
        }

        /// <summary>A chegada fica depois da última escada nova: antes dela não há como andar até o destino.</summary>
        int PastWalls(DynamicBuffer<TravelStep> route, int first)
        {
            Tall(route, first);
            int wall = Wall(last: true);
            return wall < 0 ? first : math.max(first, wall + 1);
        }

        /// <summary>
        /// Para onde mandar quem anda até a estrada: até ela direto; depois de não achar caminho, a uma
        /// célula da própria rota mais adiante de onde está, cada vez mais perto. False quando nem a mais
        /// perto deu certo.
        /// </summary>
        bool ToBoard(Entity g, Entity member, int board, out int3 target)
        {
            DynamicBuffer<TravelStep> route = EntityManager.GetBuffer<TravelStep>(g);
            board = math.clamp(board, 0, route.Length - 1);
            target = route[board].Cell;
            _hop.TryGetValue(member, out int tries);
            if (tries == 0) return true;
            int hop = TravelRules.BoardHop >> (tries - 1);
            if (hop < TravelRules.ShortestHop) return false;
            float3 at = Travel.PositionOf(EntityManager, member);
            int near = 0;
            float best = float.MaxValue;
            for (int i = 0; i <= board; i++)
            {
                float d = math.distancesq(VillagerBody.Centre(route[i].Cell), at);
                if (d < best) { best = d; near = i; }
            }
            target = route[math.min(board, near + hop)].Cell;
            return true;
        }

        /// <summary>
        /// Manda um aldeão até a estrada. Sem saída nenhuma: um grupo que ainda não partiu desiste (o
        /// motivo e o que fazer vão ao diário uma vez) e a volta é true; os outros esperam e tentam de novo.
        /// </summary>
        bool Board(Entity g, in TravelGroup t, Entity member, double now)
        {
            EntityManager em = EntityManager;
            VillagerSystem villagers = World.GetExistingSystemManaged<VillagerSystem>();
            if (villagers != null && villagers.TookNoWay(member))
            {
                _hop.TryGetValue(member, out int tries);
                _hop[member] = tries + 1;
                _ordered.Remove(member);
                _targets.Remove(member);
            }
            if (ToBoard(g, member, t.Board, out int3 target)) { SendTo(member, target, now); return false; }
            string name = em.HasComponent<Villager>(member) ? em.GetComponentData<Villager>(member).Name.ToString() : "Alguém do grupo";
            int3 at = (int3)math.floor(Travel.PositionOf(em, member) + new float3(0f, 0.01f, 0f));
            bool leaving = t.Faction == TravelFaction.Village && !t.Rejoin && !t.Homeward && t.Errand != TravelErrand.Home && !em.HasComponent<TravelCart>(g);
            if (leaving)
            {
                NotLeaving($"O grupo para {t.Destination} não partiu: {name} não acha saída a pé de onde está. Ponha uma escada ou abra passagem ali, e mande o grupo de novo.", at, now, member);
                foreach (TravelMember m in em.GetBuffer<TravelMember>(g)) _hop.Remove(m.Member);
                if (t.Errand == TravelErrand.Assault) CampAssaults.CallOff(em);
                Dissolve(g);
                return true;
            }
            // Já na estrada (ou voltando para casa): espera e tenta tudo de novo mais tarde; o aviso, uma vez.
            if (!_stuckTold.TryGetValue(member, out double again))
            {
                if (t.Faction == TravelFaction.Village)
                    ColonyLog.Post(em, $"{name} não consegue voltar à estrada para {t.Destination}. O grupo espera: ponha uma escada ou abra passagem ali.", MessageKind.Danger, at, member);
                _stuckTold[member] = now + TravelRules.BoardAgainSeconds;
            }
            else if (now >= again)
            {
                _hop.Remove(member);
                _stuckTold[member] = now + TravelRules.BoardAgainSeconds;
            }
            return false;
        }

        /// <summary>Na estrada: as contas de quem andava até ela acabam.</summary>
        void Boarded(Entity member)
        {
            _hop.Remove(member);
            _stuckTold.Remove(member);
        }

        /// <summary>"Não partiu", no diário: o mesmo motivo não se repete antes de TravelRules.TellAgain.</summary>
        void NotLeaving(string text, int3 at, double now, Entity who = default)
        {
            if (_toldNoGo.TryGetValue(text, out double told) && now >= told && now - told < TravelRules.TellAgain) return;
            if (_toldNoGo.Count > 64) _toldNoGo.Clear();
            _toldNoGo[text] = now;
            ColonyLog.Post(EntityManager, text, MessageKind.Danger, at, who);
        }

        /// <summary>As células em que o grupo já desceu da estrada, nesta descida.</summary>
        readonly HashSet<int3> _landed = new HashSet<int3>();
        readonly List<int3> _landing = new List<int3>(), _landingFrom = new List<int3>();

        /// <summary>Cada um desce da estrada na sua célula: a pedida, ou a livre mais perto a que se chega dela.</summary>
        int3 OwnCell(ref VoxelReader reader, int3 cell)
        {
            if (_landed.Add(cell) || !reader.IsLoaded(cell)) return cell;
            _landingFrom.Clear();
            _landingFrom.Add(cell);
            Nav.Flood(ref reader, _landingFrom, 48, _landing);
            foreach (int3 c in _landing)
                if (!_landed.Contains(c) && Nav.IsWalkable(ref reader, c)) { _landed.Add(c); return c; }
            return cell;
        }

        /// <summary>O que dá para fazer quando não há caminho a pé (as escadas já entraram na conta).</summary>
        static string WhatToDo(string why) => why != null && why.EndsWith("sem caminho")
            ? $"{why} a pé. Há água funda ou um paredão de mais de {TravelRules.MostLadder} blocos no meio: faça uma ponte ou uma rampa"
            : why;
    }
}
