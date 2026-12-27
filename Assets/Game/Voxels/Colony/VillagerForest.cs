using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Ordem de plantar a muda ancestral num lugar (dada a quem vai plantar).</summary>
    public struct PlantAncientOrder : IComponentData
    {
        public int3 Spot;
    }

    /// <summary>
    /// H4-5 do lado dos aldeões, sempre de corpo: quem se perde anda até a borda, quem perde a
    /// ferramenta fica parado, quem fala com o espírito vai ao círculo (com a oferenda), a seiva e a
    /// flor-da-lua se colhem a pé, o rito acontece no círculo, e o Druida cumpre as ordens de poder
    /// (a coruja voa por cima de tudo).
    /// </summary>
    public partial class VillagerSystem
    {
        EntityQuery _forestQuery;
        bool _forestQueryMade, _anyForestCare;
        readonly HashSet<Entity> _owlSaw = new HashSet<Entity>();

        /// <summary>Uma vez por quadro: há alguém com algo da floresta para cuidar?</summary>
        void ForestFrame()
        {
            if (!_forestQueryMade)
            {
                _forestQueryMade = true;
                _forestQuery = EntityManager.CreateEntityQuery(new EntityQueryDesc
                {
                    Any = new[]
                    {
                        ComponentType.ReadOnly<LostInForest>(), ComponentType.ReadOnly<Disarmed>(), ComponentType.ReadOnly<InRite>(),
                        ComponentType.ReadOnly<Druid>(), ComponentType.ReadOnly<SpiritOrder>(), ComponentType.ReadOnly<DruidOrder>(),
                        ComponentType.ReadOnly<PlantAncientOrder>(),
                    },
                });
            }
            _anyForestCare = !_forestQuery.IsEmpty;
        }

        WorldMap ForestMap() => SystemAPI.GetSingleton<WorldMapData>().Map;

        // ------------------------------------------------------------------ o corpo (todo quadro)

        /// <summary>O que vale antes de qualquer decisão: sem a ferramenta, parado; no rito, no círculo;
        /// a coruja voa. True: tratado neste quadro.</summary>
        bool ForestBody(Entity v)
        {
            EntityManager em = EntityManager;
            if (em.HasComponent<Disarmed>(v))
            {
                if (_now < em.GetComponentData<Disarmed>(v).Until)
                {
                    DropTask(v);
                    em.SetComponentData(v, new PathState());
                    SetStatus(v, "um guardião derrubou a ferramenta", IdleReason.Lost);
                    return true;
                }
                em.RemoveComponent<Disarmed>(v);
            }
            if (em.HasComponent<InRite>(v))
            {
                DropTask(v);
                em.SetComponentData(v, new PathState());
                int day = 1 + (int)((_now - em.GetComponentData<InRite>(v).Start) / WorldTime.DayLength);
                SetStatus(v, $"no rito do Druida, dia {math.min(day, (int)ForestRules.RiteDays)} de {ForestRules.RiteDays:0}");
                return true;
            }
            if (em.HasComponent<Druid>(v) && em.GetComponentData<Druid>(v).Form == DruidForm.Owl)
            {
                OwlFly(v);
                return true;
            }
            if (em.HasComponent<LostInForest>(v) && em.GetComponentData<VillagerTask>(v).Kind != TaskKind.LeaveForest
                && em.GetComponentData<VillagerTask>(v).Kind != TaskKind.None)
                DropTask(v); // perdeu-se no meio do que fazia
            return false;
        }

        /// <summary>A coruja: voa em linha reta a 12 blocos do chão até o ponto dado, sem caminho; o que vê
        /// fica visto (a região pintada no mapa; um bando orc, no diário).</summary>
        void OwlFly(Entity v)
        {
            EntityManager em = EntityManager;
            DropTask(v);
            em.SetComponentData(v, new PathState());
            Druid d = em.GetComponentData<Druid>(v);
            VillagerBody body = em.GetComponentData<VillagerBody>(v);
            body.Sleeping = false;
            float3 at = body.Position;
            if (d.OwlGoing)
            {
                float2 to = d.OwlGoal.xz - at.xz;
                float len = math.length(to);
                if (len < 0.5f) { d.OwlGoing = false; em.SetComponentData(v, d); }
                else
                {
                    float step = math.min(len, ForestRules.OwlSpeed * _dt);
                    at.xz += to / len * step;
                    body.Heading = math.atan2(to.x, to.y);
                }
            }
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            int ground = TerrainGenerator.Column((int)math.floor(at.x), (int)math.floor(at.z), ctx).Surface;
            // Por cima do que foi construído também: o mais alto carregado na coluna.
            int3 col = new int3((int)math.floor(at.x), ground, (int)math.floor(at.z));
            for (int y = ground + 1; y < ground + 40 && _w.IsLoaded(col + new int3(0, y - ground, 0)); y++)
                if (_w.IsSolid(new int3(col.x, y, col.z))) ground = y;
            at.y = math.lerp(at.y, ground + 1 + ForestRules.OwlHeight, math.saturate(_dt * 2f));
            body.Position = at;
            em.SetComponentData(v, body);
            SetStatus(v, d.OwlGoing ? "voando (coruja)" : "pairando (coruja)");
            // O mapa: a região por onde voa fica conhecida.
            int2 region = Regions.Of((int2)math.floor(at.xz));
            if (em.HasBuffer<KnownRegion>(_colony) && !Journeys.Known(em, _colony, region))
                em.GetBuffer<KnownRegion>(_colony).Add(new KnownRegion { Region = region });
            OwlSees(v, at);
        }

        void OwlSees(Entity v, float3 at)
        {
            EntityManager em = EntityManager;
            using var q = em.CreateEntityQuery(typeof(Raider));
            if (q.IsEmpty) return;
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity r in all)
            {
                float3 rp = em.GetComponentData<Raider>(r).Position;
                if (math.distance(rp.xz, at.xz) > ForestRules.OwlSight || !_owlSaw.Add(r)) continue;
                int2 region = Regions.Of((int2)math.floor(rp.xz));
                if (em.HasBuffer<KnownRegion>(_colony) && !Journeys.Known(em, _colony, region))
                    em.GetBuffer<KnownRegion>(_colony).Add(new KnownRegion { Region = region });
                bool patrol = em.HasComponent<OrcPatrol>(r), camp = em.HasComponent<AtCamp>(r);
                ColonyLog.Post(em, camp ? "A coruja viu o acampamento orc." : patrol ? "A coruja viu uma patrulha orc." : "A coruja viu um bando orc.",
                    MessageKind.Danger, (int3)math.floor(rp), v);
            }
        }

        // ------------------------------------------------------------------ decidir

        /// <summary>Antes do trabalho: perdido, a caminho da borda; o Druida (ordens, formas, regras
        /// automáticas); falar com o espírito; plantar a muda ancestral.</summary>
        bool ForestDecide(Entity v, in Villager villager)
        {
            EntityManager em = EntityManager;
            if (em.HasComponent<LostInForest>(v) && TryLeaveForest(v)) return true;
            if (em.HasComponent<Druid>(v) && DruidDecide(v)) return true;
            if (em.HasComponent<SpiritOrder>(v))
            {
                SpiritOrder order = em.GetComponentData<SpiritOrder>(v);
                em.RemoveComponent<SpiritOrder>(v);
                Begin(v, new VillagerTask { Kind = TaskKind.TalkToSpirit, Index = (int)order.Ask, Item = order.Offer, Count = order.Count, Target = ForestMap().Forest.Spirit },
                    order.Count > 0 && order.Ask == SpiritAsk.Offering ? "levando a oferenda ao espírito" : "indo falar com o espírito da floresta");
                return true;
            }
            if (em.HasComponent<PlantAncientOrder>(v))
            {
                int3 spot = em.GetComponentData<PlantAncientOrder>(v).Spot;
                em.RemoveComponent<PlantAncientOrder>(v);
                Begin(v, new VillagerTask { Kind = TaskKind.PlantAncient, Target = spot, Item = Item.AncientSapling, Count = 1 }, "indo plantar a muda ancestral");
                return true;
            }
            return false;
        }

        bool TryLeaveForest(Entity v)
        {
            EntityManager em = EntityManager;
            LostInForest lost = em.GetComponentData<LostInForest>(v);
            float3 at = em.GetComponentData<VillagerBody>(v).Position;
            WorldMap map = ForestMap();
            if (!map.Forest.Contains(at.xz))
            {
                em.RemoveComponent<LostInForest>(v);
                if (!lost.Escorted) ColonyLog.Post(em, $"{em.GetComponentData<Villager>(v).Name} achou a borda da floresta.", MessageKind.Villager, (int3)math.floor(at), v);
                return false;
            }
            // Vaga até a borda, aos poucos (um trecho de até 20 blocos por vez).
            float2 way = lost.Exit.xz - at.xz;
            float len = math.length(way);
            float2 step = len > 20f ? at.xz + way / len * 20f : lost.Exit.xz;
            int y = (int)math.floor(at.y);
            bool walking = false;
            for (int k = 0; k < 6 && !walking; k++)
            {
                float2 jitter = k == 0 ? float2.zero : _random.NextFloat2Direction() * (2f + k * 2f);
                if (Nav.TryStandNear(ref _w, (int2)math.floor(step + jitter), y, 12, out int3 spot) && StartWalk(v, spot)) walking = true;
            }
            Begin(v, new VillagerTask { Kind = TaskKind.LeaveForest, Step = 1, Timer = walking ? 0.5f : 2f, Target = (int3)math.floor(lost.Exit) },
                lost.Escorted ? "levado para fora da floresta" : "perdido na floresta");
            SetStatus(v, lost.Escorted ? "levado para fora da floresta" : "perdido na floresta", IdleReason.Lost);
            return true;
        }

        /// <summary>O Druida: a ordem do jogador primeiro; em forma de bicho não trabalha (o lobo e o urso
        /// lutam); as regras automáticas, se ligadas.</summary>
        bool DruidDecide(Entity v)
        {
            EntityManager em = EntityManager;
            if (em.HasComponent<DruidOrder>(v))
            {
                DruidOrder order = em.GetComponentData<DruidOrder>(v);
                em.RemoveComponent<DruidOrder>(v);
                string why = Druids.Cannot(em, v, order.Power, _time.IsNight);
                if (why != null)
                {
                    ColonyLog.Post(em, $"{Druids.PowerName(order.Power)} recusada: {why}.", MessageKind.Work, null, v);
                    return false;
                }
                Begin(v, new VillagerTask { Kind = TaskKind.DruidPower, Index = (int)order.Power, Entity = order.Target, Target = order.Cell, Count = order.Auto ? 1 : 0 },
                    Druids.PowerName(order.Power).ToLowerInvariant());
                return true;
            }
            Druid d = em.GetComponentData<Druid>(v);
            if (d.Form != DruidForm.Human)
            {
                if ((d.Form == DruidForm.Wolf || d.Form == DruidForm.Bear) && (_raid || _defense.Alert) && TryDefend(v)) return true;
                Wander(v);
                SetStatus(v, $"em forma de {Druids.FormName(d.Form)}");
                return true;
            }
            if (d.Silenced) return false;
            return DruidIdle(v); // VillagerMagic.cs: no automático, o que ele faz em paz
        }

        /// <summary>O canteiro com a lavoura mais atrasada (que ainda cresce).</summary>
        bool MostBehindField(Entity v, out Entity best)
        {
            best = Entity.Null;
            float least = float.MaxValue;
            using NativeArray<Entity> fields = _fields.ToEntityArray(Allocator.Temp);
            foreach (Entity f in fields)
            {
                if (!Ours(v, EntityManager.GetComponentData<Field>(f).Min)) continue;
                foreach (FieldCell c in EntityManager.GetBuffer<FieldCell>(f, true))
                    if (c.Stage == CropStage.Growing && c.Growth < least) { least = c.Growth; best = f; }
            }
            return best != Entity.Null;
        }

        // ------------------------------------------------------------------ trabalho

        /// <summary>No trabalho: seiva pedida (quem cuida de ervas, o alquimista, o Druida, ou quem estiver
        /// à mão), e a flor-da-lua à noite (o alquimista, o curandeiro, o Druida) quando o chá é conhecido.</summary>
        bool TryForestWork(Entity v, in Villager villager)
        {
            EntityManager em = EntityManager;
            if (em.HasComponent<Child>(v) || Professions.Fights(villager.Profession) || Druids.InAnimalForm(em, v)) return false;
            if (em.HasBuffer<SapOrder>(_colony) && em.GetBuffer<SapOrder>(_colony).Length > 0 && TryTapSap(v)) return true;
            if (_time.IsNight && villager.Profession is Profession.Alchemist or Profession.Healer or Profession.Druid
                && AncientForests.Taught(em, 1) && AncientForests.Has(em) && Colony.Stock(em).Get(Item.Moonflower) < 6 && TryPickMoonflower(v))
                return true;
            return false;
        }

        bool TryTapSap(Entity v)
        {
            EntityManager em = EntityManager;
            DynamicBuffer<SapOrder> orders = em.GetBuffer<SapOrder>(_colony);
            WorldMap map = ForestMap();
            for (int i = orders.Length - 1; i >= 0; i--)
            {
                int tree = orders[i].Tree;
                if (tree < 0 || tree >= map.AncientTrees.Length || AncientForests.CannotTap(em, tree, _now) != null) { orders.RemoveAt(i); continue; }
                int3 foot = AncientGrove.Foot(map.AncientTrees[tree]);
                if (IsReserved(foot, v) || Unreachable(foot) || !Reserve(foot, v)) continue;
                orders.RemoveAt(i);
                Begin(v, new VillagerTask { Kind = TaskKind.TapSap, Index = tree, Target = foot }, "indo sangrar uma árvore ancestral");
                return true;
            }
            return false;
        }

        bool TryPickMoonflower(Entity v)
        {
            if (CoolingDown(v, TaskKind.PickMoonflower)) return false;
            EntityManager em = EntityManager;
            int3 feet = em.GetComponentData<VillagerBody>(v).Feet;
            WorldMap map = ForestMap();
            if (!map.Forest.Contains(((float3)feet).xz)) { _needCooldown[(v, TaskKind.PickMoonflower)] = _now + 60.0; return false; }
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            float best = float.MaxValue;
            int3 found = default;
            for (int dz = -32; dz <= 32; dz++)
            for (int dx = -32; dx <= 32; dx++)
            {
                int2 col = feet.xz + new int2(dx, dz);
                if (!AncientGrove.MoonflowerAt(map, col, ctx.SeedOffset)) continue;
                int y = TerrainGenerator.Column(col.x, col.y, ctx).Surface + 1;
                var cell = new int3(col.x, y, col.y);
                if (!_w.IsLoaded(cell) || _w.Block(cell) != BlockIds.MoonFlower || IsReserved(cell, v) || Unreachable(cell)) continue;
                float d = dx * dx + dz * dz;
                if (d < best) { best = d; found = cell; }
            }
            if (best == float.MaxValue || !Reserve(found, v)) { _needCooldown[(v, TaskKind.PickMoonflower)] = _now + 60.0; return false; }
            Begin(v, new VillagerTask { Kind = TaskKind.PickMoonflower, Target = found }, "colhendo flor-da-lua");
            return true;
        }

        // ------------------------------------------------------------------ execução

        void DoTalkToSpirit(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            WorldMap map = ForestMap();
            if (!map.Forest.Exists) { Finish(v); return; }
            if (task.Count > 0 && task.Step <= 1)
            {
                if (!Fetch(v, ref task, task.Item, task.Count)) return;
                Next(v, ref task, 2);
                return;
            }
            if (task.Step <= 2)
            {
                int3 spot = map.Forest.Spirit;
                bool walking = Nav.TryStandNear(ref _w, spot.xz, spot.y, 6, out int3 stand) && StartWalk(v, stand);
                if (!walking && math.distance(em.GetComponentData<VillagerBody>(v).Position, (float3)spot) > 4f) { Fail(v, spot, "sem caminho até o círculo de pedras"); return; }
                Next(v, ref task, 3, ForestRules.TalkSeconds);
                SetStatus(v, "indo ao círculo de pedras");
                return;
            }
            if (!Work(v, ref task, map.Forest.Spirit)) return;
            var order = new SpiritOrder { Ask = (SpiritAsk)task.Index, Offer = task.Item, Count = 0 };
            Carrying c = Carried(v);
            if (task.Count > 0 && c.Item == task.Item) order.Count = c.Count;
            string answer = AncientForests.Answer(em, v, order, _now, out Item gift, out bool accepted);
            if (order.Ask == SpiritAsk.Druid && answer == null)
            {
                // Pedido aceito: o rito começa ali, com a comida levada.
                if (AncientForestSystem.BeginRite(em, v, order.Count, _now, out string why))
                {
                    SetCarried(v, c.Item, 0);
                    Pieces.Spent(em, v, c.Item); // Ofícios
                    Finish(v);
                    return;
                }
                answer = $"O espírito não começou o rito: {why}.";
            }
            if (order.Ask == SpiritAsk.Offering && accepted)
            {
                SetCarried(v, c.Item, 0);
                Pieces.Spent(em, v, c.Item); // Ofícios
            }
            if (gift != default)
            {
                Carrying now = Carried(v);
                if (now.Count > 0) StockpileOps.Drop(em, now.Item, now.Count, em.GetComponentData<VillagerBody>(v).Feet);
                SetCarried(v, gift, 1);
            }
            ColonyLog.Post(em, answer, MessageKind.Goal, map.Forest.Spirit, v);
            Finish(v);
        }

        void DoTapSap(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (task.Step == 0)
            {
                if (!WalkToWork(v, task.Target)) { Fail(v, task.Target, "sem caminho até a árvore ancestral"); return; }
                Next(v, ref task, 1, ForestRules.TapSeconds);
                return;
            }
            if (!Work(v, ref task, task.Target)) return;
            if (AncientForests.CannotTap(em, task.Index, _now) == null)
            {
                StockpileOps.Drop(em, Item.Sap, 1, em.GetComponentData<VillagerBody>(v).Feet);
                AncientForests.Tapped(em, task.Index, _now);
                GainExperience(v);
            }
            Finish(v);
        }

        void DoPickMoonflower(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (task.Step == 0)
            {
                if (!WalkToWork(v, task.Target, includeTarget: true)) { Fail(v, task.Target, "sem caminho até a flor-da-lua"); return; }
                Next(v, ref task, 1, ForestRules.PickSeconds);
                return;
            }
            if (!Work(v, ref task, task.Target)) return;
            // Só à noite ela está aberta para colher.
            if (_time.IsNight && _w.Block(task.Target) == BlockIds.MoonFlower)
            {
                em.GetBuffer<VoxelEditRequest>(SystemAPI.GetSingletonEntity<VoxelWorldState>()).Add(new VoxelEditRequest { Voxel = task.Target, Block = BlockIds.Air });
                StockpileOps.Drop(em, Item.Moonflower, 1, em.GetComponentData<VillagerBody>(v).Feet);
                DynamicBuffer<MoonflowerPicked> back = em.HasBuffer<MoonflowerPicked>(_colony) ? em.GetBuffer<MoonflowerPicked>(_colony) : em.AddBuffer<MoonflowerPicked>(_colony);
                back.Add(new MoonflowerPicked { Cell = task.Target, Back = _now + ForestRules.MoonflowerBackDays * WorldTime.DayLength });
                Deeds.Add(em, v, DeedKind.Foraged);
            }
            Finish(v);
        }

        void DoPlantAncient(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (task.Step <= 1)
            {
                if (!Fetch(v, ref task, Item.AncientSapling, 1)) return;
                Next(v, ref task, 2);
                return;
            }
            if (task.Step == 2)
            {
                if (!WalkToWork(v, task.Target, includeTarget: true)) { Fail(v, task.Target, "sem caminho até onde plantar"); return; }
                Next(v, ref task, 3, 4f);
                return;
            }
            if (!Work(v, ref task, task.Target)) return;
            Carrying c = Carried(v);
            if (c.Item != Item.AncientSapling || c.Count <= 0) { Fail(v, task.Target, "sem a muda ancestral"); return; }
            if (_w.Block(task.Target) != BlockIds.Air || !_w.IsSolid(task.Target - new int3(0, 1, 0))) { Fail(v, task.Target, "o lugar não está livre"); return; }
            SetCarried(v, c.Item, c.Count - 1);
            AncientSaplings.Plant(em, task.Target);
            AncientForests.Planted(em, task.Target, _time.Day);
            ColonyLog.Post(em, $"{em.GetComponentData<Villager>(v).Name} plantou a muda ancestral.", MessageKind.Work, task.Target, v);
            Finish(v);
        }

        void DoLeaveForest(Entity v, VillagerTask task)
        {
            // Andou um trecho: decide de novo (outro trecho, ou fora da floresta).
            if (!Work(v, ref task, task.Target)) return;
            Finish(v);
        }

        void DoDruidPower(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            var power = (DruidPower)task.Index;
            string why = Druids.Cannot(em, v, power, _time.IsNight);
            if (why != null) { ColonyLog.Post(em, $"{Druids.PowerName(power)}: {why}.", MessageKind.Work, null, v); Finish(v); return; }
            if (power == DruidPower.Human)
            {
                Druids.Become(em, v, DruidForm.Human);
                Finish(v);
                return;
            }
            Spell spell = Spells.Of(power);
            if (Druids.IsForm(power))
            {
                if (task.Step == 0) { StartCast(v, spell, task); Next(v, ref task, 1); return; }
                if (!KeepCasting(v)) return;
                Druids.Become(em, v, Druids.FormOf(power), auto: task.Count > 0);
                if (power == DruidPower.Owl && !task.Target.Equals(int3.zero))
                {
                    Druid d = em.GetComponentData<Druid>(v);
                    d.OwlGoal = VillagerBody.Centre(task.Target);
                    d.OwlGoing = true;
                    em.SetComponentData(v, d);
                }
                Finish(v);
                return;
            }
            // Os poderes com alvo: ir até perto, preparar e lançar.
            float3 target = TargetOf(task, out bool gone);
            if (task.Step <= 1)
            {
                string none = gone ? "o alvo se foi" : Druids.NoTarget(em, power, task.Entity, task.Target, target);
                if (none != null) { ColonyLog.Post(em, $"{Druids.PowerName(power)}: {none}.", MessageKind.Work, null, v); Finish(v); return; }
                float3 at = em.GetComponentData<VillagerBody>(v).Position;
                if (task.Step == 0 || math.distance(at, target) > Spells.Def(spell).Reach + CastSlack)
                {
                    int3 t = (int3)math.floor(target);
                    if (math.distance(at, target) > Spells.Def(spell).Reach && (!Nav.TryStandNear(ref _w, t.xz, t.y, 4, out int3 stand) || !StartWalk(v, stand)))
                    { Fail(v, t, "sem caminho até o alvo"); return; }
                    Next(v, ref task, 1);
                    return;
                }
                StartCast(v, spell, task);
                Next(v, ref task, 2);
                return;
            }
            if (!gone) Face(v, (int3)math.floor(target));
            if (!KeepCasting(v)) return;
            string name = em.GetComponentData<Villager>(v).Name.ToString();
            bool missed = gone || math.distance(em.GetComponentData<VillagerBody>(v).Position, target) > Spells.Def(spell).Reach + CastSlip
                || Druids.NoTarget(em, power, task.Entity, task.Target, target) != null;
            if (missed)
            {
                Spells.Missed(em, v, spell, _now);
                ColonyLog.Post(em, $"{Druids.PowerName(power)}: o alvo se foi.", MessageKind.Work, null, v);
                Finish(v);
                return;
            }
            Spells.Done(em, v, spell, _now);
            DruidSpells.Cast(em, v, spell, task.Entity, task.Target, target, _now);
            switch (power)
            {
                case DruidPower.Grow:
                    int grown = task.Entity != Entity.Null && em.Exists(task.Entity) && em.HasBuffer<FieldCell>(task.Entity) ? Druids.GrowField(em, task.Entity) : 0;
                    if (grown == 0) Druids.GrowSapling(em, task.Target);
                    ColonyLog.Post(em, grown == 0 ? $"{name} fez a muda virar árvore." : $"{name} fez a lavoura avançar ({grown} blocos).", MessageKind.Work, (int3)math.floor(target), v);
                    break;
                case DruidPower.HealLand:
                    // H4-4: um círculo de raio 6 da mancha volta a ser são por 5 dias (não mata o coração).
                    Swamps.Heal(em, target.xz, _now);
                    if (AncientForests.Inside(em, target)) AncientForests.Change(em, ForestRules.HealLand, "o Druida curou a terra");
                    ColonyLog.Post(em, $"{name} curou a terra corrompida (raio {ForestRules.HealLandRadius:0}, {ForestRules.HealLandDays:0} dias).", MessageKind.Work, (int3)math.floor(target), v);
                    break;
                case DruidPower.Calm:
                    Druids.Calm(em, task.Entity, _now, em.GetComponentData<VillagerBody>(v).Position);
                    ColonyLog.Post(em, $"{name} acalmou a fera.", MessageKind.Work, (int3)math.floor(target), v);
                    break;
            }
            Finish(v);
        }

        float3 TargetOf(in VillagerTask task, out bool gone)
        {
            EntityManager em = EntityManager;
            gone = false;
            if (task.Entity != Entity.Null)
            {
                if (!em.Exists(task.Entity)) { gone = true; return default; }
                if (em.HasComponent<VillagerBody>(task.Entity)) return em.GetComponentData<VillagerBody>(task.Entity).Position;
                if (!em.HasComponent<WildAnimal>(task.Entity) && !em.HasComponent<Field>(task.Entity))
                {
                    gone = !SpellTargets.Is(em, task.Entity, out SpellTarget foe);
                    return foe.At;
                }
                if (em.HasComponent<WildAnimal>(task.Entity)) return em.GetComponentData<WildAnimal>(task.Entity).Position;
                if (em.HasComponent<Field>(task.Entity))
                {
                    Field f = em.GetComponentData<Field>(task.Entity);
                    return (float3)f.Min + new float3(f.Size.x * 0.5f, 1f, f.Size.y * 0.5f);
                }
            }
            return VillagerBody.Centre(task.Target);
        }
    }
}
