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
    /// H2-6: a milícia de corpo inteiro. O convocado larga o que faz, anda até o suporte (ou a arma
    /// no chão), pega a arma e vai ao ponto de reunião; dispensado, anda até um suporte com vaga e
    /// devolve. Os carregadores levam lanças e fundas do estoque aos suportes com vaga.
    /// </summary>
    public partial class VillagerSystem
    {
        /// <summary>Tarefa da milícia (TaskKind.Militia): Index 0 pegar a arma, 1 devolver, 2 levar ao suporte.</summary>
        const int ArmIndex = 0, ReturnIndex = 1, RestockIndex = 2;

        double _bellWarning = -1;

        /// <summary>A convocação (ou a dispensa) chegou: larga o que faz e, se dormia, acorda.</summary>
        public void Muster(Entity v)
        {
            EntityManager em = EntityManager;
            if (!em.Exists(v) || !CanDirect(em, v)) return;
            VillagerTask task = em.GetComponentData<VillagerTask>(v);
            if (task.Kind == TaskKind.Haul) Release(task.Entity, v);
            if (task.Kind == TaskKind.BuildObject) UnreserveObject(task.Entity, v);
            if (task.Kind == TaskKind.Sleep)
            {
                _sleepingIn.Remove(v);
                VillagerBody body = em.GetComponentData<VillagerBody>(v);
                body.Sleeping = false;
                body.Position = VillagerBody.Centre(body.Feet);
                em.SetComponentData(v, body);
            }
            if (Carried(v).Count > 0 && task.Kind != TaskKind.Militia)
            {
                // O que levava fica onde está, para um carregador.
                Carrying c = Carried(v);
                StockpileOps.Drop(em, c.Item, c.Count, em.GetComponentData<VillagerBody>(v).Feet, c.From);
                SetCarried(v, c.Item, 0);
            }
            DropTask(v);
            em.SetComponentData(v, new PathState());
            _think[v] = 0;
        }

        /// <summary>Uma vez por quadro: a "Vigília longa" e o sino de prata no aviso de ataque.</summary>
        void MilitiaTick()
        {
            EntityManager em = EntityManager;
            Militia.Vigil(em, _now);
            Journeys.Tick(em, _now); // H2-6: perigos, volta e fim das expedições
            // H4-1: o sino tocado no aviso convoca a milícia da vila na hora.
            if (!em.HasComponent<RaidWarning>(_colony)) { _bellWarning = -1; return; }
            double at = em.GetComponentData<RaidWarning>(_colony).ArriveAt;
            if (at == _bellWarning || !DeepKnowledge.BellRings(em)) return;
            _bellWarning = at;
            if (Militia.CannotCall(em, _colony) != null) return;
            ColonyLog.Post(em, "O sino de prata tocou: a milícia corre às armas.", MessageKind.Danger);
            Militia.Call(em, _colony, out _);
        }

        /// <summary>Convocado sem arma ainda, ou dispensado com a arma: vai ao suporte.</summary>
        bool TryMilitiaDuty(Entity v)
        {
            EntityManager em = EntityManager;
            if (!em.HasComponent<Militiaman>(v)) return false;
            Militiaman m = em.GetComponentData<Militiaman>(v);
            if (m.Duty == MilitiaDuty.Arming)
            {
                // Já com a arma (devolvida no meio): está pronto.
                if (m.Weapon != MilitiaWeapon.None) { m.Duty = MilitiaDuty.Ready; em.SetComponentData(v, m); return false; }
                MilitiaWeapon prefer = Militia.Prefers(em.GetComponentData<Villager>(v));
                if (NearestWeapon(v, prefer, out Entity source, out int3 at))
                {
                    Begin(v, new VillagerTask { Kind = TaskKind.Militia, Index = ArmIndex, Entity = source, Target = at }, "indo pegar a arma da milícia");
                    return true;
                }
                // Acabaram as armas: continua como civil.
                m.Duty = MilitiaDuty.None;
                em.SetComponentData(v, m);
                SetStatus(v, "milícia: sem arma");
                return false;
            }
            if (m.Duty == MilitiaDuty.Returning)
            {
                if (m.Weapon == MilitiaWeapon.None) { m.Duty = MilitiaDuty.None; em.SetComponentData(v, m); return false; }
                Entity rack = NearestRack(v, room: true, MilitiaWeapon.None);
                if (rack == Entity.Null)
                {
                    // Sem vaga em suporte: larga a arma ali, e um carregador a recolhe.
                    Item dropped = Militia.ItemOf(m.Weapon);
                    StockpileOps.Drop(em, dropped, 1, em.GetComponentData<VillagerBody>(v).Feet);
                    m.Weapon = MilitiaWeapon.None;
                    m.Duty = MilitiaDuty.None;
                    em.SetComponentData(v, m);
                    Pieces.Unequip(em, v, dropped); // Ofícios: a peça volta com a arma
                    return false;
                }
                Begin(v, new VillagerTask { Kind = TaskKind.Militia, Index = ReturnIndex, Entity = rack, Target = em.GetComponentData<MechanicalPart>(rack).Anchor },
                    "devolvendo a arma da milícia");
                return true;
            }
            return false;
        }

        /// <summary>Armado e sem inimigo: espera no ponto de reunião do seu assentamento até a dispensa.</summary>
        bool TryMilitiaHold(Entity v)
        {
            EntityManager em = EntityManager;
            if (!Militia.Fights(em, v)) return false;
            // EXTRA-2: posto na ronda, no turno dela, anda os pontos em vez de esperar no ponto de reunião.
            Villager who = em.GetComponentData<Villager>(v);
            if (Patrols.MilitiaOnPatrol(em, v) && Patrols.OnShift(who, _time.IsNight) && Patrols.Next(em, v, who, out _)) return false;
            float3 at = em.GetComponentData<VillagerBody>(v).Position;
            int3 rally = Defense.RallyPoint(em, HomeOf(v));
            if (!TakePost(v, at, rally, HoldRadius)) return false; // cada um no seu lugar, em fileiras
            Begin(v, new VillagerTask { Kind = TaskKind.Defend, Timer = 2f }, "milícia no ponto de reunião");
            return true;
        }

        /// <summary>Um carregador leva lança ou funda do estoque a um suporte com vaga.</summary>
        bool TryStockRack(Entity v)
        {
            EntityManager em = EntityManager;
            if (Carried(v).Count > 0) return false;
            bool spear = Available(v, Item.MilitiaSpear, 1), sling = Available(v, Item.Sling, 1);
            if (!spear && !sling) return false;
            Entity rack = NearestRack(v, room: true, MilitiaWeapon.None, countClaims: true);
            if (rack == Entity.Null) return false;
            WeaponRack r = Militia.RackOf(em, rack);
            // O tipo que o suporte tem menos, se houver no estoque.
            Item item = spear && (!sling || r.Spears <= r.Slings) ? Item.MilitiaSpear : Item.Sling;
            Begin(v, new VillagerTask { Kind = TaskKind.Militia, Index = RestockIndex, Entity = rack, Target = em.GetComponentData<MechanicalPart>(rack).Anchor, Item = item, Count = 1 },
                "levando " + ItemCatalog.Name(item).ToLowerInvariant() + " ao suporte");
            return true;
        }

        /// <summary>Chegou ao suporte: um pouco para trás na sua célula (Workplaces.RackStandPoint), virado
        /// para o bloco em frente, que é o que devolve.</summary>
        int3 AtRack(Entity v, Entity rack)
        {
            VillagerBody body = EntityManager.GetComponentData<VillagerBody>(v);
            int3 facing = Workplaces.Facing(EntityManager, rack, body.Feet);
            if (math.csum(math.abs(body.Feet.xz - facing.xz)) == 1)
            {
                body.Position = Workplaces.RackStandPoint(body.Feet, facing);
                EntityManager.SetComponentData(v, body);
            }
            return facing;
        }

        void DoMilitia(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            bool rack = em.Exists(task.Entity) && em.HasComponent<MechanicalPart>(task.Entity);
            if (task.Index == RestockIndex)
            {
                if (!rack) { Finish(v); return; }
                if (task.Step <= 1)
                {
                    if (!Fetch(v, ref task, task.Item, 1)) return;
                    Next(v, ref task, 2);
                    return;
                }
                if (task.Step == 2)
                {
                    if (!WalkToStation(v, task.Entity, task.Target)) { Fail(v, task.Target, "sem caminho até o suporte"); return; }
                    task.Target = AtRack(v, task.Entity);
                    Next(v, ref task, 3, 1f);
                    return;
                }
                if (!Work(v, ref task, task.Target)) return;
                Carrying c = Carried(v);
                if (c.Item == task.Item && c.Count > 0 && Militia.Put(em, task.Entity, Militia.WeaponOf(c.Item))) SetCarried(v, c.Item, c.Count - 1);
                Finish(v);
                return;
            }
            Militiaman m = em.GetComponentData<Militiaman>(v);
            if (task.Index == ArmIndex && m.Duty != MilitiaDuty.Arming) { Finish(v); return; }
            if (task.Index == ReturnIndex && m.Duty != MilitiaDuty.Returning) { Finish(v); return; }
            if (task.Step == 0)
            {
                bool walking = rack ? WalkToStation(v, task.Entity, task.Target) : WalkToWork(v, task.Target, includeTarget: true);
                if (!walking) { Fail(v, task.Target, "sem caminho até as armas"); return; }
                if (rack) task.Target = AtRack(v, task.Entity);
                float seconds = task.Index == ArmIndex ? MilitiaRules.PickUpSeconds : MilitiaRules.ReturnSeconds;
                if (task.Index == ArmIndex && DeepKnowledge.BellRings(em)) seconds *= DeepKnowledge.BellMusterFactor; // H4-1: o sino apressa
                Next(v, ref task, 1, seconds);
                return;
            }
            if (!Work(v, ref task, task.Target)) return;
            if (task.Index == ArmIndex)
            {
                MilitiaWeapon prefer = Militia.Prefers(em.GetComponentData<Villager>(v));
                MilitiaWeapon got = rack ? Militia.Take(em, task.Entity, prefer) : TakeFromGround(task.Entity);
                m = em.GetComponentData<Militiaman>(v);
                if (got != MilitiaWeapon.None)
                {
                    m.Weapon = got;
                    m.Duty = MilitiaDuty.Ready;
                    em.SetComponentData(v, m);
                    Pieces.Equip(em, v, Militia.ItemOf(got)); // Ofícios: a melhor peça da arma vai na mão dele
                }
                Finish(v);
                _think[v] = 0;
                return;
            }
            // Devolver.
            if (rack && Militia.Put(em, task.Entity, m.Weapon))
            {
                Item back = Militia.ItemOf(m.Weapon);
                m.Weapon = MilitiaWeapon.None;
                m.Duty = MilitiaDuty.None;
                em.SetComponentData(v, m);
                Pieces.Unequip(em, v, back); // Ofícios: a peça volta ao suporte, a mesma
            }
            Finish(v);
            _think[v] = 0;
        }

        MilitiaWeapon TakeFromGround(Entity item)
        {
            EntityManager em = EntityManager;
            if (!em.Exists(item) || !em.HasComponent<GroundItem>(item)) return MilitiaWeapon.None;
            GroundItem g = em.GetComponentData<GroundItem>(item);
            if (g.Count <= 0 || !Militia.IsWeapon(g.Item)) return MilitiaWeapon.None;
            g.Count--;
            if (g.Count <= 0) em.DestroyEntity(item);
            else em.SetComponentData(item, g);
            return Militia.WeaponOf(g.Item);
        }

        /// <summary>O suporte mais perto no assentamento do morador: com arma (do tipo preferido, se
        /// houver), ou com vaga (contando os carregadores a caminho).</summary>
        Entity NearestRack(Entity v, bool room, MilitiaWeapon prefer, bool countClaims = false)
        {
            EntityManager em = EntityManager;
            float3 at = em.GetComponentData<VillagerBody>(v).Position;
            Entity best = Entity.Null;
            float bestScore = float.MaxValue;
            Entity home = HomeOf(v);
            foreach (Entity e in Militia.Racks(em, home))
            {
                WeaponRack r = Militia.RackOf(em, e);
                int3 anchor = em.GetComponentData<MechanicalPart>(e).Anchor;
                if (Unreachable(anchor)) continue;
                if (room)
                {
                    int claims = countClaims ? Claims(e, v) : 0;
                    if (r.Count + claims >= MilitiaRules.RackSlots) continue;
                }
                else if (r.Count == 0) continue;
                float d = math.distance(at, (float3)anchor);
                // O tipo preferido conta como mais perto.
                if (!room && prefer != MilitiaWeapon.None && (prefer == MilitiaWeapon.Sling ? r.Slings : r.Spears) == 0) d += 1000f;
                if (d < bestScore) { bestScore = d; best = e; }
            }
            return best;
        }

        int Claims(Entity rack, Entity except)
        {
            int n = 0;
            using NativeArray<Entity> all = _villagers.ToEntityArray(Allocator.Temp);
            foreach (Entity o in all)
            {
                if (o == except) continue;
                VillagerTask t = EntityManager.GetComponentData<VillagerTask>(o);
                if (t.Kind == TaskKind.Militia && t.Index != ArmIndex && t.Entity == rack) n++;
            }
            return n;
        }

        /// <summary>Onde pegar arma: o suporte mais perto com arma, senão uma arma no chão do assentamento.</summary>
        bool NearestWeapon(Entity v, MilitiaWeapon prefer, out Entity source, out int3 at)
        {
            EntityManager em = EntityManager;
            source = NearestRack(v, room: false, prefer);
            if (source != Entity.Null)
            {
                at = em.GetComponentData<MechanicalPart>(source).Anchor;
                return true;
            }
            at = default;
            float3 here = em.GetComponentData<VillagerBody>(v).Position;
            Entity home = HomeOf(v);
            float best = float.MaxValue;
            using NativeArray<Entity> items = _groundItems.ToEntityArray(Allocator.Temp);
            foreach (Entity e in items)
            {
                GroundItem g = em.GetComponentData<GroundItem>(e);
                if (g.Count <= 0 || !Militia.IsWeapon(g.Item) || Unreachable(g.Cell) || !Ours(v, g.Cell)) continue;
                float d = math.distance(here, (float3)g.Cell);
                if (d < best) { best = d; source = e; at = g.Cell; }
            }
            return source != Entity.Null;
        }
    }
}
