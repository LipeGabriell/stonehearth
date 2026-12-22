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
    /// H3-1: o prefeito da cidade, de corpo inteiro. Duas vezes por dia (manhã e tarde) ele anda
    /// até a mesa do prefeito e fica 20 s; as decisões saem ali (Cities.Advance). Sem chegar à mesa,
    /// nada é decidido naquele turno. E o humor de quem mora numa cidade com prefeito.
    /// </summary>
    public partial class VillagerSystem
    {
        EntityQuery _cityQuery, _postDeskQuery;
        bool _anyCity, _anyPostDesk;
        /// <summary>As cidades (o assentamento) e as que têm prefeito agora, para o "Temos prefeito".</summary>
        readonly HashSet<Entity> _cityPlaces = new HashSet<Entity>(), _cityMayors = new HashSet<Entity>();

        /// <summary>Uma vez por quadro, barato: só lê as cidades quando existe alguma.</summary>
        void CityFrame()
        {
            if (_cityQuery == default) _cityQuery = GetEntityQuery(ComponentType.ReadOnly<City>(), ComponentType.ReadOnly<Outpost>());
            if (_postDeskQuery == default) _postDeskQuery = GetEntityQuery(ComponentType.ReadOnly<PostDispatch>(), ComponentType.ReadOnly<Outpost>());
            _anyCity = !_cityQuery.IsEmpty;
            _anyPostDesk = !_postDeskQuery.IsEmpty; // H3-3: posto que despacha no Conselho
            _cityPlaces.Clear();
            _cityMayors.Clear();
            if (!_anyCity) return;
            using NativeArray<City> cities = _cityQuery.ToComponentDataArray<City>(Allocator.Temp);
            using NativeArray<Outpost> posts = _cityQuery.ToComponentDataArray<Outpost>(Allocator.Temp);
            for (int i = 0; i < cities.Length; i++)
            {
                if (posts[i].Place == Entity.Null) continue;
                _cityPlaces.Add(posts[i].Place);
                if (cities[i].MayorId != 0 && cities[i].MayorLostAt <= 0) _cityMayors.Add(posts[i].Place);
            }
        }

        /// <summary>"Temos prefeito": na cidade, o prefeito dela; fora, o da vila (Mayors).</summary>
        bool HasMayor(Entity v)
        {
            if (!_anyCity || !EntityManager.HasComponent<Home>(v)) return _mayorId != 0;
            Entity home = EntityManager.GetComponentData<Home>(v).Settlement;
            return _cityPlaces.Contains(home) ? _cityMayors.Contains(home) : _mayorId != 0;
        }

        /// <summary>H3-4: o Fundador morando numa cidade.</summary>
        bool FounderAtHome(Entity v, in Villager villager)
        {
            if (!_anyCity || !Marks.Has(villager, VillagerMark.Founder) || !EntityManager.HasComponent<Home>(v)) return false;
            return _cityPlaces.Contains(EntityManager.GetComponentData<Home>(v).Settlement);
        }

        /// <summary>Hora do despacho: o prefeito vai à mesa.</summary>
        bool TryDispatch(Entity v)
        {
            EntityManager em = EntityManager;
            if ((!_anyCity && !_anyPostDesk) || !em.HasComponent<MayorOf>(v)) return false;
            Entity post = em.GetComponentData<MayorOf>(v).Post;
            if (Militia.Mustered(em, v) || CoolingDown(v, TaskKind.Dispatch)) return false;
            if (!Cities.DispatchDue(em, post, _time, out Entity desk)) return false;
            Begin(v, new VillagerTask { Kind = TaskKind.Dispatch, Entity = desk, Target = em.GetComponentData<MechanicalPart>(desk).Anchor }, "indo à mesa do prefeito");
            return true;
        }

        void DoDispatch(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (!em.HasComponent<MayorOf>(v) || !Cities.DeskUsable(em, task.Entity)) { Finish(v); return; }
            Entity post = em.GetComponentData<MayorOf>(v).Post;
            if (task.Step == 0)
            {
                if (!WalkToStation(v, task.Entity, task.Target))
                {
                    _needCooldown[(v, TaskKind.Dispatch)] = _now + 60.0;
                    Fail(v, task.Target, "sem caminho até a mesa do prefeito");
                    return;
                }
                Next(v, ref task, 1);
                return;
            }
            if (task.Step == 1)
            {
                SetStatus(v, "despachando");
                Next(v, ref task, 2);
            }
            Face(v, StationFacing(v, task.Entity, task.Target));
            if (!Cities.Advance(em, post, v, _dt, _time)) return;
            Finish(v);
            _think[v] = 0;
        }
    }
}
