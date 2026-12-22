using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// H3-3, de corpo inteiro: o governante anda até o estandarte e fica 10 s para proclamar o
    /// decreto; na assembleia os adultos se juntam no estandarte; no treino da Fortaleza, a milícia
    /// e os lutadores de ofício ficam 1 hora junto ao suporte de armas. O Mutirão põe os adultos que
    /// não lutam nas obras (VillagerJobs.Decide), o Racionamento rende a refeição (DoEat) e o
    /// cansaço do Recrutamento pesa no trabalho (WorkSpeed).
    /// </summary>
    public partial class VillagerSystem
    {
        /// <summary>O estado do governo neste quadro (lido uma vez).</summary>
        ColonyGovernment _gov;
        bool _anyGovern, _workParty, _rationing, _drill;
        /// <summary>O dia em que cada um já treinou (o treino é uma vez por dia; não vai para o save).</summary>
        readonly Dictionary<Entity, int> _drilledDay = new Dictionary<Entity, int>();

        /// <summary>Uma vez por quadro, barato: o componente do governo, se houver.</summary>
        void GovernFrame()
        {
            EntityManager em = EntityManager;
            _anyGovern = em.HasComponent<ColonyGovernment>(_colony);
            _gov = _anyGovern ? em.GetComponentData<ColonyGovernment>(_colony) : default;
            Decree active = Governance.ActiveDecree(_gov, _now);
            _workParty = active == Decree.WorkParty;
            _rationing = active == Decree.Rationing;
            _drill = _anyGovern && _gov.Training && TownStances.Of(em) == TownStance.Stronghold;
        }

        /// <summary>A proclamação (o governante) e a assembleia (os adultos).</summary>
        bool TryGovern(Entity v)
        {
            if (!_anyGovern || _raid || CoolingDown(v, TaskKind.Govern)) return false;
            EntityManager em = EntityManager;
            int3 banner = em.GetComponentData<ColonyBanner>(_colony).Cell;
            Villager who = em.GetComponentData<Villager>(v);
            if (_gov.Pending != Decree.None && who.Id == _mayorId && Governance.RulerProblem(em) == null)
            {
                if (!Nav.TryStandNear(ref _w, banner.xz + new int2(0, 2), banner.y, 3, out int3 spot) || !StartWalk(v, spot))
                {
                    _needCooldown[(v, TaskKind.Govern)] = _now + 30.0;
                    return false;
                }
                Begin(v, new VillagerTask { Kind = TaskKind.Govern, Index = 0, Target = banner, Step = 1, Timer = GovernmentRules.ProclaimSeconds }, "indo proclamar o decreto");
                return true;
            }
            if (_gov.AssemblyOn && Governance.Gathers(em, v))
            {
                // Cada um num lugar em volta do estandarte, pelo número de morador.
                int2 around = new int2(who.Id % 5 - 2, who.Id / 5 % 5 - 2);
                if (!Nav.TryStandNear(ref _w, banner.xz + around, banner.y, 3, out int3 spot) || !StartWalk(v, spot))
                {
                    _needCooldown[(v, TaskKind.Govern)] = _now + 30.0;
                    return false;
                }
                Begin(v, new VillagerTask { Kind = TaskKind.Govern, Index = 1, Target = banner, Step = 1 }, "indo à assembleia");
                return true;
            }
            return false;
        }

        /// <summary>O treino da Fortaleza: uma hora por dia junto ao suporte de armas, de dia.</summary>
        bool TryDrill(Entity v)
        {
            if (!_drill || _raid || CoolingDown(v, TaskKind.Train)) return false;
            EntityManager em = EntityManager;
            Villager who = em.GetComponentData<Villager>(v);
            if (!StanceActions.Drills(em, v, who) || Militia.Mustered(em, v)) return false;
            if (_time.Hour < GovernmentRules.TrainFromHour || _time.Hour >= GovernmentRules.TrainUntilHour) return false;
            if (_drilledDay.TryGetValue(v, out int day) && day == _time.Day) return false;
            if (!Governance.OfVillage(em, v)) return false;
            float3 at = em.GetComponentData<VillagerBody>(v).Position;
            Entity rack = Entity.Null;
            float best = float.MaxValue;
            foreach (Entity r in Militia.Racks(em, Settlements.Village(em)))
            {
                float d = math.distancesq(at, (float3)em.GetComponentData<MechanicalPart>(r).Anchor);
                if (d < best) { best = d; rack = r; }
            }
            if (rack == Entity.Null)
            {
                _needCooldown[(v, TaskKind.Train)] = _now + 60.0; // sem suporte: não procura de novo a cada decisão
                return false;
            }
            int3 anchor = em.GetComponentData<MechanicalPart>(rack).Anchor;
            if (!WalkToStation(v, rack, anchor))
            {
                _needCooldown[(v, TaskKind.Train)] = _now + 60.0;
                return false;
            }
            Begin(v, new VillagerTask { Kind = TaskKind.Govern, Index = 2, Entity = rack, Target = anchor, Step = 1, Timer = GovernmentRules.TrainHours / 24f * WorldTime.DayLength }, "indo treinar no suporte de armas");
            return true;
        }

        void DoGovern(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (_raid) { Finish(v); return; }
            switch (task.Index)
            {
                case 0: // a proclamação
                {
                    if (_gov.Pending == Decree.None || em.GetComponentData<Villager>(v).Id != _mayorId) { Finish(v); return; }
                    if (math.distance(em.GetComponentData<VillagerBody>(v).Position, VillagerBody.Centre(task.Target)) > GovernmentRules.ProclaimReach + 1f)
                    {
                        _needCooldown[(v, TaskKind.Govern)] = _now + 30.0;
                        Fail(v, task.Target, "não chega ao estandarte");
                        return;
                    }
                    Face(v, task.Target);
                    SetStatus(v, "proclamando: " + Governance.DecreeName(_gov.Pending));
                    task.Timer -= _dt;
                    em.SetComponentData(v, task);
                    if (task.Timer > 0f) return;
                    Governance.Proclaimed(em, _now);
                    _gov = Governance.Of(em);
                    Finish(v);
                    return;
                }
                case 1: // a assembleia
                {
                    if (!_gov.AssemblyOn) { Finish(v); return; }
                    Face(v, task.Target);
                    SetStatus(v, "na assembleia");
                    return;
                }
                default: // o treino
                {
                    if (!em.Exists(task.Entity) || !_drill) { Finish(v); return; }
                    Face(v, StationFacing(v, task.Entity, task.Target));
                    SetStatus(v, "treinando junto ao suporte de armas");
                    task.Timer -= _dt;
                    em.SetComponentData(v, task);
                    if (task.Timer > 0f) return;
                    StanceActions.Drilled(em, v);
                    _drilledDay[v] = _time.Day;
                    Finish(v);
                    return;
                }
            }
        }
    }
}
