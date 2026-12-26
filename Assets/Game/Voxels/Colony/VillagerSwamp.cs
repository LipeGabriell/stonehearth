using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// H4-4 do lado dos aldeões, sempre de corpo: o Miasma uma vez por hora (com a máscara e o colete),
    /// o veneno de aranha e o puxão do sapo-boi, quem veste a máscara e o colete de escamas, quem leva
    /// o antídoto, quem vai à bruxa (com a essência), quem corta as raízes, o coração e o ninho, quem
    /// sangra o salgueiro, colhe as plantas do pântano e acende o incenso.
    /// </summary>
    public partial class VillagerSystem
    {
        const double SwampHour = WorldTime.DayLength / 24.0;

        WorldMap SwampMap() => SystemAPI.TryGetSingleton(out WorldMapData data) ? data.Map : default;

        /// <summary>Tests: o Miasma conta agora, seja qual for o relógio.</summary>
        public void MiasmaNow(Entity v)
        {
            if (!EntityManager.HasComponent<Miasma>(v)) return;
            Miasma m = EntityManager.GetComponentData<Miasma>(v);
            m.Since = math.min(m.Since, _now - SwampHour);
            EntityManager.SetComponentData(v, m);
        }

        /// <summary>Uma vez por hora de jogo: dentro da mancha +6 (+3 de máscara; o colete tira 25%); fora −4.
        /// A máscara se gasta em 3 dias de uso dentro. A 100, a podridão. Por quadro: o veneno de aranha.</summary>
        void UpdateMiasma(Entity v)
        {
            EntityManager em = EntityManager;
            if (!em.Exists(v) || IsVisitor(v)) return;
            // O veneno: 1% da vida por segundo até passar (o antídoto o tira).
            if (em.HasComponent<SpiderPoison>(v))
            {
                if (_now >= em.GetComponentData<SpiderPoison>(v).Until) em.RemoveComponent<SpiderPoison>(v);
                else
                {
                    VillagerNeeds n = em.GetComponentData<VillagerNeeds>(v);
                    n.Health = math.max(0.05f, n.Health - SwampCreatureRules.PoisonPerSecond * _dt);
                    em.SetComponentData(v, n);
                }
            }
            WorldMap map = SwampMap();
            if (!map.Swamp.Exists) return;
            float3 at = Travel.PositionOf(em, v);
            bool inside = !em.HasComponent<Travelling>(v) && Swamp.Blighted(map.Swamp, at.xz);
            bool fresh = !em.HasComponent<Miasma>(v);
            if (fresh && !inside) return; // só aparece depois de alguém entrar
            Miasma m = fresh ? new Miasma { Since = _now } : em.GetComponentData<Miasma>(v);
            double hours = (_now - m.Since) / SwampHour;
            if (!fresh && hours < 1.0) return;
            Equipment gear = em.HasComponent<Equipment>(v) ? em.GetComponentData<Equipment>(v) : default;
            if (!fresh && m.Inside)
            {
                m.Value = math.clamp(m.Value + Swamps.PerHour(true, gear.Mask, gear.ScaleVest) * (float)hours, 0f, SwampRules.MiasmaMax);
                if (gear.Mask)
                {
                    bool worn = false;
                    gear.MaskLeft -= (float)(hours / 24.0);
                    if (gear.MaskLeft <= 0f)
                    {
                        gear.Mask = false;
                        gear.MaskLeft = 0f;
                        worn = true;
                        ColonyLog.Post(em, $"A máscara de ervas de {em.GetComponentData<Villager>(v).Name} se gastou.", MessageKind.Villager, null, v);
                    }
                    em.SetComponentData(v, gear);
                    if (worn) Pieces.Trim(em, v, Item.HerbMask); // Ofícios: a máscara gasta sai com o registro
                }
            }
            else if (!fresh) m.Value = math.max(0f, m.Value + SwampRules.MiasmaOutside * (float)hours);
            m.Since = _now;
            m.Inside = inside;
            if (fresh) em.AddComponentData(v, m); else em.SetComponentData(v, m);
            if (m.Value >= SwampRules.MiasmaMax) Swamps.Rot(em, v, _now);
        }

        /// <summary>O que vale antes de decidir: puxado pelo sapo-boi, sem agir 3 s.</summary>
        bool SwampBody(Entity v)
        {
            EntityManager em = EntityManager;
            if (!em.HasComponent<Tongued>(v)) return false;
            if (_now >= em.GetComponentData<Tongued>(v).Until) { em.RemoveComponent<Tongued>(v); return false; }
            DropTask(v);
            em.SetComponentData(v, new PathState());
            SetStatus(v, "puxado pelo sapo-boi");
            return true;
        }

        // ------------------------------------------------------------------ decidir

        /// <summary>Antes do trabalho: a ordem de visitar a bruxa; o antídoto levado (bebido com Miasma 80);
        /// o curandeiro com antídoto a quem tem podridão ou veneno.</summary>
        bool SwampDecide(Entity v, in Villager villager)
        {
            EntityManager em = EntityManager;
            if (em.HasComponent<WitchOrder>(v))
            {
                WitchOrder order = em.GetComponentData<WitchOrder>(v);
                int carry = Swamps.Carry(em, order);
                Begin(v, new VillagerTask { Kind = TaskKind.VisitWitch, Index = (int)order.Service, Item = carry > 0 ? Item.Essence : default, Count = carry,
                    Extra = new int3(order.Arg, (int)order.Pay, 0) }, carry > 0 ? "levando essência à bruxa" : "indo à palafita da bruxa");
                return true;
            }
            // O antídoto que leva: bebe com o Miasma a 80 (ou com o veneno).
            if (em.HasComponent<CarriedPotion>(v))
            {
                CarriedPotion c = em.GetComponentData<CarriedPotion>(v);
                if (c.Kind == Potion.Antidote && c.Count > 0 && (Swamps.MiasmaOf(em, v) >= AlchemyRules.AntidoteAtMiasma || em.HasComponent<SpiderPoison>(v)))
                {
                    BeginDrink(v, Potion.Antidote, 1, "bebendo o antídoto");
                    return true;
                }
            }
            if (villager.Profession == Profession.Healer && HealerUsesPotion(v, Potion.Antidote) && TryGiveAntidote(v)) return true;
            return false;
        }

        bool TryGiveAntidote(Entity v)
        {
            EntityManager em = EntityManager;
            using NativeArray<Entity> all = _villagers.ToEntityArray(Allocator.Temp);
            foreach (Entity o in all)
            {
                if (o == v || !Swamps.NeedsAntidote(em, o) || IsVisitor(o) || !Ours(v, em.GetComponentData<VillagerBody>(o).Position)) continue;
                bool taken = false;
                foreach (Entity h in all)
                {
                    VillagerTask t = em.GetComponentData<VillagerTask>(h);
                    if (t.Kind == TaskKind.GivePotion && t.Entity == o) taken = true;
                }
                if (taken) continue;
                Begin(v, new VillagerTask { Kind = TaskKind.GivePotion, Entity = o, Item = Item.Antidote, Count = 1 }, "levando o antídoto a quem precisa");
                return true;
            }
            return false;
        }

        /// <summary>Quem esteve na mancha (Miasma acima de 0, ou dentro) veste a máscara de ervas e o colete
        /// de escamas do estoque; pela regra do antídoto, leva 1 dose.</summary>
        bool TryDressForBlight(Entity v)
        {
            EntityManager em = EntityManager;
            if (em.HasComponent<Child>(v) || !em.HasComponent<Miasma>(v) || CoolingDown(v, TaskKind.Equip)) return false;
            Miasma m = em.GetComponentData<Miasma>(v);
            if (!m.Inside && m.Value <= 0f) return false;
            Equipment gear = em.HasComponent<Equipment>(v) ? em.GetComponentData<Equipment>(v) : default;
            Item want = !gear.Mask && Available(v, Item.HerbMask, 1) ? Item.HerbMask
                : !gear.ScaleVest && !gear.Coat && !gear.Suit && !gear.Scales && Available(v, Item.ScaleVest, 1) ? Item.ScaleVest : default;
            if (want == Item.HerbMask || want == Item.ScaleVest)
            {
                Begin(v, new VillagerTask { Kind = TaskKind.Equip, Item = want, Count = 1 }, "vestindo " + ItemCatalog.Name(want).ToLowerInvariant());
                return true;
            }
            if (m.Inside && Alchemy.Rule(em, Potion.Antidote) == PotionRule.EnterBlight && !em.HasComponent<CarriedPotion>(v) && Spare(v, Potion.Antidote))
            {
                BeginDrink(v, Potion.Antidote, 2, "pegando um antídoto para a mancha");
                return true;
            }
            return false;
        }

        /// <summary>A máscara e o colete de escamas postos (chamado pelo vestir de sempre).</summary>
        static bool PutOnSwampGear(EntityManager em, Entity v, Item item, ref Equipment gear)
        {
            if (item == Item.HerbMask) { gear.Mask = true; gear.MaskLeft = SwampRules.MaskDays; return true; }
            if (item != Item.ScaleVest) return false;
            // No lugar do colete acolchoado (que volta ao estoque).
            if (gear.Vest) StockpileOps.Drop(em, Item.Vest, 1, em.GetComponentData<VillagerBody>(v).Feet);
            gear.Vest = false;
            gear.ScaleVest = true;
            return true;
        }

        // ------------------------------------------------------------------ trabalho

        /// <summary>No trabalho: o corte pedido (raiz, coração, ninho), a resina pedida, o incenso nas luzes,
        /// e as plantas do pântano que as receitas ensinadas pedem.</summary>
        bool TrySwampWork(Entity v, in Villager villager, bool mayChop, bool mayHaul)
        {
            EntityManager em = EntityManager;
            if (!Swamps.Has(em) || em.HasComponent<Child>(v) || Druids.InAnimalForm(em, v)) return false;
            if (mayChop && TryCutCorruption(v)) return true;
            if (!Professions.Fights(villager.Profession) && em.HasBuffer<ResinOrder>(_colony) && em.GetBuffer<ResinOrder>(_colony).Length > 0 && TryTapWillow(v)) return true;
            if (mayHaul && Alchemy.Rule(em, Potion.Incense) == PotionRule.AtLights && TryBurnIncense(v)) return true;
            if (villager.Profession is Profession.Alchemist or Profession.Healer or Profession.Worker && TryPickSwamp(v)) return true;
            return false;
        }

        bool TryCutCorruption(Entity v)
        {
            EntityManager em = EntityManager;
            if (CoolingDown(v, TaskKind.CutCorruption)) return false;
            SwampState s = Swamps.Of(em);
            int index = int.MinValue;
            foreach (SwampRoot r in Swamps.Roots(em)) if (r.Ordered && !r.Cut) { index = r.Index; break; }
            if (index == int.MinValue && s.HeartOrdered && Swamps.HeartOpen(em)) index = -1;
            if (index == int.MinValue && Surge.SeedOrdered(em)) index = Surge.SeedTask; // H4-7: a semente da corrupção
            if (index == int.MinValue)
                foreach (SpiderNest n in SwampCreatures.Nests(em)) if (n.Ordered && !n.Destroyed) { index = 100 + n.Id; break; }
            if (index == int.MinValue) return false;
            int3 target = index >= 100 ? NestAt(index - 100) : index == Surge.SeedTask ? Swamp.SeedCell(Swamps.Site(em)) : index < 0 ? Swamp.Core(Swamps.Site(em)) : Swamp.RootFoot(Swamps.Site(em), index);
            if (!_w.IsLoaded(target) || Unreachable(target)) { _needCooldown[(v, TaskKind.CutCorruption)] = _now + 30.0; return false; }
            Begin(v, new VillagerTask { Kind = TaskKind.CutCorruption, Index = index, Target = target },
                index >= 100 ? "indo destruir o ninho de aranhas" : index == Surge.SeedTask ? "indo cortar a semente da corrupção" : index < 0 ? "indo abrir o coração da corrupção" : "indo cortar uma raiz da corrupção");
            return true;
        }

        int3 NestAt(int id)
        {
            foreach (SpiderNest n in SwampCreatures.Nests(EntityManager)) if (n.Id == id) return n.At;
            return default;
        }

        bool TryTapWillow(Entity v)
        {
            EntityManager em = EntityManager;
            DynamicBuffer<ResinOrder> orders = em.GetBuffer<ResinOrder>(_colony);
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            for (int i = orders.Length - 1; i >= 0; i--)
            {
                int2 t = orders[i].Trunk;
                var foot = new int3(t.x, TerrainGenerator.Column(t.x, t.y, ctx).Surface + 1, t.y);
                if (Swamps.CannotTap(em, t, _now) != null || (_w.IsLoaded(foot) && _w.Block(foot) != BlockIds.WillowWood)) { orders.RemoveAt(i); continue; }
                if (IsReserved(foot, v) || Unreachable(foot) || !Reserve(foot, v)) continue;
                orders.RemoveAt(i);
                Begin(v, new VillagerTask { Kind = TaskKind.TapWillow, Target = foot }, "indo sangrar um salgueiro-do-brejo");
                return true;
            }
            return false;
        }

        /// <summary>Pela regra "acender nas luzes do pântano": uma dose em cada lamparina, poste ou
        /// fogueira dentro do pântano (ou a até 60 dele) sem incenso aceso.</summary>
        bool TryBurnIncense(Entity v)
        {
            EntityManager em = EntityManager;
            if (CoolingDown(v, TaskKind.BurnIncense) || !Spare(v, Potion.Incense)) return false;
            WorldMap map = SwampMap();
            using NativeArray<Entity> parts = _objects.ToEntityArray(Allocator.Temp);
            foreach (Entity e in parts)
            {
                MechanicalPart p = em.GetComponentData<MechanicalPart>(e);
                if (!Incense.Holder(p.Kind) || !MechanicsSystem.IsBuilt(em, e) || !Ours(v, p.Anchor)) continue;
                if (math.distance(((float3)p.Anchor).xz, map.Swamp.Centre) > map.Swamp.Radius + 60f) continue;
                if (em.HasComponent<IncenseBurning>(e) && em.GetComponentData<IncenseBurning>(e).Until > _now) continue;
                if (IsReserved(p.Anchor, v) || !Reserve(p.Anchor, v)) continue;
                Begin(v, new VillagerTask { Kind = TaskKind.BurnIncense, Entity = e, Target = p.Anchor, Item = Item.RepellentIncense, Count = 1 }, "acendendo incenso repelente");
                return true;
            }
            _needCooldown[(v, TaskKind.BurnIncense)] = _now + 60.0;
            return false;
        }

        /// <summary>A planta do pântano que falta no estoque (a que uma receita ensinada pede), a até 32 blocos.</summary>
        bool TryPickSwamp(Entity v)
        {
            EntityManager em = EntityManager;
            if (CoolingDown(v, TaskKind.PickSwamp)) return false;
            ColonyStock stock = Colony.Stock(em);
            bool flower = Swamps.Taught(em, Swamps.AntidoteBit) && stock.Get(Item.SwampFlower) < SwampRules.PickKeep;
            bool fungus = Swamps.Taught(em, Swamps.PoisonBit) && stock.Get(Item.ToxicFungus) < SwampRules.PickKeep;
            bool weed = Swamps.Taught(em, Swamps.TonicBit) && stock.Get(Item.WitchWeed) < SwampRules.PickKeep;
            if (!flower && !fungus && !weed) { _needCooldown[(v, TaskKind.PickSwamp)] = _now + 60.0; return false; }
            int3 feet = em.GetComponentData<VillagerBody>(v).Feet;
            WorldMap map = SwampMap();
            if (math.distance(((float3)feet).xz, map.Swamp.Centre) > map.Swamp.Radius + 40f) { _needCooldown[(v, TaskKind.PickSwamp)] = _now + 60.0; return false; }
            float best = float.MaxValue;
            int3 found = default;
            for (int dz = -32; dz <= 32; dz++)
            for (int dx = -32; dx <= 32; dx++)
            {
                for (int dy = -3; dy <= 3; dy++)
                {
                    int3 cell = feet + new int3(dx, dy, dz);
                    if (!_w.IsLoaded(cell)) continue;
                    ushort b = _w.Block(cell);
                    bool want = (b == BlockIds.SwampFlower && flower) || (b == BlockIds.ToxicFungus && fungus) || (b == BlockIds.WitchWeed && weed);
                    if (!want || IsReserved(cell, v) || Unreachable(cell)) continue;
                    float d = dx * dx + dz * dz + dy * dy;
                    if (d < best) { best = d; found = cell; }
                }
            }
            if (best == float.MaxValue || !Reserve(found, v)) { _needCooldown[(v, TaskKind.PickSwamp)] = _now + 60.0; return false; }
            Begin(v, new VillagerTask { Kind = TaskKind.PickSwamp, Target = found }, "colhendo no pântano");
            return true;
        }

        // ------------------------------------------------------------------ execução

        void DoVisitWitch(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            WorldMap map = SwampMap();
            if (!map.Swamp.Exists) { if (em.HasComponent<WitchOrder>(v)) em.RemoveComponent<WitchOrder>(v); Finish(v); return; }
            if (task.Count > 0 && task.Step <= 1)
            {
                if (!Fetch(v, ref task, Item.Essence, task.Count)) return;
                Next(v, ref task, 2);
                return;
            }
            int3 door = Swamp.HutDoor(map.Swamp);
            if (task.Step <= 2)
            {
                bool walking = Nav.TryStandNear(ref _w, door.xz, door.y, 6, out int3 stand) && StartWalk(v, stand);
                if (!walking && math.distance(em.GetComponentData<VillagerBody>(v).Position, (float3)door) > 5f) { Fail(v, door, "sem caminho até a palafita da bruxa"); return; }
                Next(v, ref task, 3, SwampRules.TradeSeconds);
                SetStatus(v, "indo à palafita da bruxa");
                return;
            }
            if (!Work(v, ref task, door)) return;
            var order = new WitchOrder { Service = (WitchService)task.Index, Arg = task.Extra.x, Pay = (WitchPay)task.Extra.y };
            Carrying c = Carried(v);
            int essence = c.Item == Item.Essence ? c.Count : 0;
            string answer = Swamps.Deal(em, order, essence, _now, out Item gift, out int count, out int paid);
            if (paid > 0) SetCarried(v, Item.Essence, math.max(0, essence - paid));
            if (count > 0)
            {
                Carrying now = Carried(v);
                if (now.Count > 0) StockpileOps.Drop(em, now.Item, now.Count, em.GetComponentData<VillagerBody>(v).Feet);
                SetCarried(v, gift, count);
            }
            if (em.HasComponent<WitchOrder>(v)) em.RemoveComponent<WitchOrder>(v);
            ColonyLog.Post(em, answer, MessageKind.Goal, door, v);
            Finish(v);
        }

        void DoCutCorruption(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            int index = task.Index;
            bool nest = index >= 100;
            if (index == Surge.SeedTask)
            {
                // H4-7: a semente da corrupção: 60 s de machado no núcleo (os afogados se levantam se há água perto).
                if (!Surge.SeedAlive(em)) { Finish(v); return; }
                if (task.Step == 0)
                {
                    if (!WalkToWork(v, task.Target)) { Fail(v, task.Target, "sem caminho até a semente"); return; }
                    Next(v, ref task, 1, 1f);
                    return;
                }
                Face(v, task.Target);
                SetStatus(v, "cortando a semente da corrupção");
                SwampSystem.Cutting(em, task.Target, _now);
                if (!Surge.WorkSeed(em, _dt * WorkSpeed(v), _now)) return;
                GainExperience(v);
                Finish(v);
                return;
            }
            if (!nest && (index < 0 ? !Swamps.HeartOpen(em) : Swamps.RootCut(em, index))) { Finish(v); return; }
            if (task.Step == 0)
            {
                if (!WalkToWork(v, task.Target)) { Fail(v, task.Target, nest ? "sem caminho até o ninho" : "sem caminho até a corrupção"); return; }
                Next(v, ref task, 1, 1f);
                return;
            }
            Face(v, task.Target);
            float seconds = _dt * WorkSpeed(v);
            SetStatus(v, nest ? "destruindo o ninho de aranhas" : index < 0 ? "abrindo o núcleo do coração" : "cortando uma raiz da corrupção");
            if (nest)
            {
                DynamicBuffer<SpiderNest> nests = SwampCreatures.Nests(em);
                for (int i = 0; i < nests.Length; i++)
                {
                    if (nests[i].Id != index - 100) continue;
                    SpiderNest n = nests[i];
                    n.Work += seconds;
                    if (n.Work >= SwampCreatureRules.NestSeconds)
                    {
                        n.Destroyed = true;
                        n.Ordered = false;
                        ColonyLog.Post(em, "O ninho de aranhas foi destruído: não repõe mais.", MessageKind.Goal, task.Target, v);
                    }
                    nests[i] = n;
                    if (n.Destroyed) { GainExperience(v); Finish(v); }
                }
                return;
            }
            SwampSystem.Cutting(em, task.Target, _now);
            bool done = index < 0 ? Swamps.WorkHeart(em, seconds, _now) : Swamps.WorkRoot(em, index, seconds, _now);
            if (!done) return;
            if (index >= 0) ColonyLog.Post(em, $"A raiz {index + 1} da corrupção foi cortada ({Swamps.RootsCut(em)} de 3).", MessageKind.Goal, task.Target, v);
            GainExperience(v);
            Finish(v);
        }

        void DoTapWillow(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (task.Step == 0)
            {
                if (!WalkToWork(v, task.Target)) { Fail(v, task.Target, "sem caminho até o salgueiro"); return; }
                Next(v, ref task, 1, SwampRules.TapSeconds);
                return;
            }
            if (!Work(v, ref task, task.Target)) return;
            if (_w.Block(task.Target) == BlockIds.WillowWood && Swamps.CannotTap(em, task.Target.xz, _now) == null)
            {
                StockpileOps.Drop(em, Item.Resin, 1, em.GetComponentData<VillagerBody>(v).Feet);
                Swamps.Tapped(em, task.Target.xz, _now);
                GainExperience(v);
            }
            Finish(v);
        }

        void DoPickSwamp(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (task.Step == 0)
            {
                if (!WalkToWork(v, task.Target, includeTarget: true)) { Fail(v, task.Target, "sem caminho até a planta"); return; }
                Next(v, ref task, 1, SwampRules.PickSeconds);
                return;
            }
            if (!Work(v, ref task, task.Target)) return;
            ushort b = _w.Block(task.Target);
            if (BlockIds.IsSwampPlant(b))
            {
                Swamps.Picked(em, task.Target, b, _now);
                StockpileOps.Drop(em, Swamps.PlantItem(b), b == BlockIds.Reed ? SwampRules.ReedThatch : 1, em.GetComponentData<VillagerBody>(v).Feet);
                Deeds.Add(em, v, DeedKind.Foraged);
            }
            Finish(v);
        }

        void DoBurnIncense(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (!em.Exists(task.Entity)) { Finish(v); return; }
            if (task.Step <= 1)
            {
                if (!Fetch(v, ref task, Item.RepellentIncense, 1)) return;
                Next(v, ref task, 2);
                return;
            }
            if (task.Step == 2)
            {
                if (!WalkToStation(v, task.Entity, task.Target)) { Fail(v, task.Target, "sem caminho até a luz"); return; }
                Next(v, ref task, 3, AlchemyRules.DrinkSeconds);
                return;
            }
            if (!Work(v, ref task, task.Target)) return;
            if (UseCarriedDose(v, Item.RepellentIncense))
            {
                Pieces.Spent(em, v, Item.RepellentIncense); // Ofícios
                Incense.Light(em, task.Entity, _now);
                StockpileOps.Drop(em, Item.Flask, 1, em.GetComponentData<VillagerBody>(v).Feet);
            }
            Finish(v);
        }
    }
}
