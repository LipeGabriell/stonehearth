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
    /// H4-3: o Calor de cada um, uma vez por hora de jogo, pelo nível de frio do lugar menos a
    /// roupa e o elixir; e o que o frio faz fazer: vestir o casaco ou o colete do estoque, ir ao
    /// fogo ou ao teto mais perto (a 0, largando tudo), pôr uma tora no fogo da tenda.
    /// </summary>
    public partial class VillagerSystem
    {
        const double FrostHour = WorldTime.DayLength / 24.0;
        FrostWorld _frost;
        bool _frostReady, _blizzard;
        readonly List<int3> _warmStart = new List<int3>(1), _warmRegion = new List<int3>(512);

        void FrostFrame()
        {
            _frostReady = false;
            _blizzard = WeatherSystem.KindNow(EntityManager) == WeatherKind.Blizzard;
        }

        /// <summary>O mundo do frio deste quadro (fogos, tendas, tempo), juntado na primeira vez que se pede.</summary>
        FrostWorld FrostNow()
        {
            if (_frostReady) return _frost;
            _frost = FrostWorld.Gather(EntityManager, _now, _time, _frost);
            _frostReady = true;
            return _frost;
        }

        /// <summary>Na nevasca, onde o frio de base é 1 ou mais, o passo cai a 60%.</summary>
        float BlizzardPace(Entity v) =>
            _blizzard && EntityManager.HasComponent<Warmth>(v) && EntityManager.GetComponentData<Warmth>(v).ColdGround ? FrostRules.BlizzardWalk : 1f;

        /// <summary>Tests: the warmth update now, whatever the clock says.</summary>
        public void WarmthNow(Entity v)
        {
            if (!EntityManager.HasComponent<Warmth>(v)) return;
            Warmth w = EntityManager.GetComponentData<Warmth>(v);
            w.Since = math.min(w.Since, _now - FrostHour);
            EntityManager.SetComponentData(v, w);
        }

        void UpdateWarmth(Entity v)
        {
            EntityManager em = EntityManager;
            if (!em.Exists(v) || IsVisitor(v)) return;
            bool fresh = !em.HasComponent<Warmth>(v);
            Warmth w = fresh ? new Warmth { Value = FrostRules.Full, Since = _now } : em.GetComponentData<Warmth>(v);
            double hours = (_now - w.Since) / FrostHour;
            if (!fresh && hours < 1.0) return;
            FrostWorld f = FrostNow();
            float3 at = Travel.PositionOf(em, v);
            FrostPlace place;
            if (em.HasComponent<Travelling>(v)) place = Frost.PlaceOnRoad(em, f, v, at, _now);
            else
            {
                int3 feet = em.GetComponentData<VillagerBody>(v).Feet;
                place = Frost.PlaceOf(f, ref _w, feet, at);
            }
            int level = Frost.Level(place);
            int felt = Frost.Felt(level, Frost.Protection(em, v));
            float before = w.Value;
            double atZero = 0;
            if (!fresh) w.Value = Frost.Advance(w.Value, felt, place.NearFire, hours, out atZero);
            w.Since = _now;
            w.Felt = (sbyte)felt;
            w.Level = (sbyte)level;
            w.ColdGround = place.ColdGround;
            w.NearFire = place.NearFire;
            if (fresh) em.AddComponentData(v, w);
            else em.SetComponentData(v, w);
            if (fresh) return;

            string name = em.GetComponentData<Villager>(v).Name.ToString();
            WarmthBand was = Frost.Band(before), now = Frost.Band(w.Value);
            if (now == WarmthBand.Freezing && was < WarmthBand.Freezing)
                ColonyLog.Post(em, $"{name} está gelando (frio {level}).", MessageKind.Danger, null, v);
            if (atZero > 0 && !em.HasComponent<KnockedOut>(v))
            {
                // Hipotermia: a vida cai 5% por hora; no fim, cai como ferido.
                VillagerNeeds needs = em.GetComponentData<VillagerNeeds>(v);
                needs.Health = math.max(0f, needs.Health - (float)(FrostRules.HypothermiaPerHour * atZero));
                em.SetComponentData(v, needs);
                if (was != WarmthBand.Hypothermia)
                    Alerts.Warn(em, $"{name} está em hipotermia: perde vida até chegar ao fogo ou a um teto.", null, v);
                if (needs.Health <= FrostRules.HypothermiaFallsAt && !em.HasComponent<Travelling>(v))
                {
                    Defense.KnockDown(em, v, _now);
                    return;
                }
                // Larga tudo e vai ao fogo ou ao teto mais perto (o grupo em viagem segue com o grupo).
                if (!em.HasComponent<Travelling>(v) && !em.HasComponent<OnJourney>(v) && em.GetComponentData<VillagerTask>(v).Kind != TaskKind.WarmUp)
                {
                    DropTask(v);
                    em.SetComponentData(v, new PathState());
                    _think[v] = 0f;
                }
            }
        }

        /// <summary>
        /// Ir se aquecer: a 0 de Calor, antes de tudo (urgent); abaixo de 50 e sentindo frio, antes
        /// do trabalho. Com o elixir de calor na regra "bebe ao ficar com frio", bebe-o primeiro.
        /// </summary>
        bool TryWarmUp(Entity v, bool urgent)
        {
            EntityManager em = EntityManager;
            if (!em.HasComponent<Warmth>(v) || em.HasComponent<OnJourney>(v)) return false;
            Warmth w = em.GetComponentData<Warmth>(v);
            if (urgent ? w.Value > 0f : (w.Value >= FrostRules.ChillyBelow || w.Felt <= 0)) return false;
            if (!urgent && CoolingDown(v, TaskKind.WarmUp)) return false;
            if (Alchemy.Rule(em, Potion.Warmth) == PotionRule.WhenFreezing && !em.HasComponent<PotionEffect>(v) && Spare(v, Potion.Warmth))
            {
                BeginDrink(v, Potion.Warmth, 0, "indo tomar o elixir de calor");
                return true;
            }
            int3 feet = em.GetComponentData<VillagerBody>(v).Feet;
            if (FindWarmSpot(v, feet, w.Felt, out int3 spot, out bool fire, out Entity tent))
            {
                // Uma tenda com o fogo apagado e lenha no estoque: leva uma tora antes.
                if (tent != Entity.Null && !fire && Available(v, Item.Log, 1))
                {
                    Begin(v, new VillagerTask { Kind = TaskKind.WarmUp, Target = spot, Entity = tent, Index = 3, Item = Item.Log, Count = 1 }, "levando lenha à tenda");
                    return true;
                }
                if (!spot.Equals(feet) && !StartWalk(v, spot)) { _needCooldown[(v, TaskKind.WarmUp)] = _now + 30.0; return false; }
                Begin(v, new VillagerTask { Kind = TaskKind.WarmUp, Target = spot, Index = fire ? 1 : 0, Step = 1, Timer = (float)FrostHour },
                    fire ? "aquecendo-se no fogo" : "abrigando-se do frio");
                return true;
            }
            // Sem fogo nem teto ao alcance: na hipotermia, anda na direção do assentamento.
            if (urgent && HomeSpot(v, out int3 home) && !home.Equals(feet) && StartWalk(v, home))
            {
                Begin(v, new VillagerTask { Kind = TaskKind.WarmUp, Target = home, Index = 2, Step = 1, Timer = (float)FrostHour }, "gelando, voltando para casa");
                return true;
            }
            _needCooldown[(v, TaskKind.WarmUp)] = _now + 60.0;
            return false;
        }

        /// <summary>O fogo ou o teto mais perto em que o frio sentido é menor que aqui (o fogo zera).</summary>
        bool FindWarmSpot(Entity v, int3 feet, int feltHere, out int3 spot, out bool fire, out Entity tent)
        {
            spot = feet;
            fire = false;
            tent = Entity.Null;
            EntityManager em = EntityManager;
            FrostWorld f = FrostNow();
            FrostPlace here = Frost.PlaceOf(f, ref _w, feet, VillagerBody.Centre(feet));
            int protection = Frost.Protection(em, v);
            _warmStart.Clear();
            _warmStart.Add(feet);
            Nav.Flood(ref _w, _warmStart, 400, _warmRegion);
            foreach (int3 cell in _warmRegion)
            {
                float3 centre = VillagerBody.Centre(cell);
                FrostPlace p = here;
                p.High = cell.y >= FrostRules.SnowLine;
                p.NearFire = f.NearFire(centre);
                p.Sheltered = Nav.IsSheltered(ref _w, cell) || f.InTent(cell);
                int felt = Frost.Felt(Frost.Level(p), protection);
                bool unlitTent = false;
                Entity tentHere = Entity.Null;
                if (!p.NearFire)
                    foreach (var t in f.Tents)
                    {
                        int3 d = cell - t.Anchor;
                        if (math.abs(d.x) > FrostRules.TentReach || math.abs(d.z) > FrostRules.TentReach || d.y < -1 || d.y > 1) continue;
                        tentHere = t.Part;
                        unlitTent = t.FireUntil <= _now;
                        break;
                    }
                if (!p.NearFire && felt >= feltHere && !unlitTent) continue;
                spot = cell;
                fire = p.NearFire;
                tent = unlitTent ? tentHere : Entity.Null;
                return true;
            }
            return false;
        }

        void DoWarmUp(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (task.Index == 3)
            {
                // A lenha da tenda: pega a tora, anda até a tenda, acende.
                if (!em.Exists(task.Entity)) { Finish(v); return; }
                if (task.Step <= 1)
                {
                    if (!Fetch(v, ref task, Item.Log, 1)) return;
                    Next(v, ref task, 2);
                    return;
                }
                if (task.Step == 2)
                {
                    if (!StartWalk(v, task.Target)) { Fail(v, task.Target, "sem caminho até a tenda"); return; }
                    Next(v, ref task, 3, FrostRules.StokeSeconds);
                    SetStatus(v, "acendendo o fogo da tenda");
                    return;
                }
                if (!Work(v, ref task, task.Target)) return;
                Carrying c = Carried(v);
                if (c.Item != Item.Log || c.Count <= 0) { Finish(v); return; }
                SetCarried(v, Item.Log, c.Count - 1);
                Frost.Stoke(em, task.Entity, _now);
                _frostReady = false;
                Begin(v, new VillagerTask { Kind = TaskKind.WarmUp, Target = task.Target, Index = 1, Step = 1, Timer = (float)FrostHour }, "aquecendo-se no fogo");
                return;
            }
            Warmth w = em.HasComponent<Warmth>(v) ? em.GetComponentData<Warmth>(v) : new Warmth { Value = FrostRules.Full };
            if (task.Index == 2)
            {
                // A caminho de casa: chegou (ou parou), pensa de novo.
                Finish(v);
                return;
            }
            SetStatus(v, task.Index == 1 ? "aquecendo-se no fogo" : "abrigando-se do frio");
            task.Timer -= _dt;
            em.SetComponentData(v, task);
            if (w.Value >= FrostRules.WarmUpUntil || task.Timer <= 0f) Finish(v);
        }

        /// <summary>Uma caixa de gelo construída com lugar e gelo no estoque: alguém leva.</summary>
        bool TryFillIceBox(Entity v)
        {
            EntityManager em = EntityManager;
            if (!Available(v, Item.Ice, 1)) return false;
            using NativeArray<Entity> parts = _objects.ToEntityArray(Allocator.Temp);
            foreach (Entity e in parts)
            {
                MechanicalPart p = em.GetComponentData<MechanicalPart>(e);
                if (p.Kind != Hearth.Voxels.Mechanics.PartKind.IceBox || !Hearth.Voxels.Mechanics.MechanicsSystem.IsBuilt(em, e) || !Ours(v, p.Anchor)) continue;
                int room = ColdStoreRules.IceBoxCapacity - ColdStore.IceIn(em, e, _now);
                if (room <= 0 || IsReserved(p.Anchor, v) || !Reserve(p.Anchor, v)) continue;
                int want = math.min(room, ItemCatalog.CarryLimit(Item.Ice));
                Begin(v, new VillagerTask { Kind = TaskKind.FillIceBox, Entity = e, Target = p.Anchor, Item = Item.Ice, Count = want }, "levando gelo à caixa de gelo");
                return true;
            }
            return false;
        }

        void DoFillIceBox(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (!em.Exists(task.Entity)) { Finish(v); return; }
            if (task.Step <= 1)
            {
                if (!Fetch(v, ref task, Item.Ice, 1)) return;
                Next(v, ref task, 2);
                return;
            }
            if (task.Step == 2)
            {
                if (!WalkToStation(v, task.Entity, task.Target)) { Fail(v, task.Target, "sem caminho até a caixa de gelo"); return; }
                Next(v, ref task, 3, ColdStoreRules.FillSeconds);
                return;
            }
            if (!Work(v, ref task, task.Target)) return;
            Carrying c = Carried(v);
            if (c.Item == Item.Ice && c.Count > 0)
            {
                int put = ColdStore.AddIce(em, task.Entity, c.Count, _now);
                SetCarried(v, Item.Ice, c.Count - put);
            }
            Finish(v);
        }

        /// <summary>A ordem "Deixar oferenda": pega 10 da comida que mais há e leva à mesa do troll.</summary>
        bool TryOffering(Entity v)
        {
            EntityManager em = EntityManager;
            if (!em.HasComponent<OfferingOrder>(v)) return false;
            em.RemoveComponent<OfferingOrder>(v);
            MassifState s = Massif.State(em);
            if (!s.HasTable || s.TrollDead || !Massif.OfferingFood(em, out Item food))
            {
                ColonyLog.Post(em, "Oferenda recusada: falta comida ou não há troll.", MessageKind.Work, null, v);
                return false;
            }
            Begin(v, new VillagerTask { Kind = TaskKind.Offering, Target = s.Table, Item = food, Count = MassifCreatureRules.OfferingFood }, "levando a oferenda ao troll");
            return true;
        }

        void DoOffering(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (task.Step <= 1)
            {
                if (!Fetch(v, ref task, task.Item, task.Count)) return;
                Next(v, ref task, 2);
                return;
            }
            if (task.Step == 2)
            {
                if (!Nav.TryStandNear(ref _w, task.Target.xz + new int2(0, -2), task.Target.y, 4, out int3 spot) || !StartWalk(v, spot))
                { Fail(v, task.Target, "sem caminho até a mesa do troll"); return; }
                Next(v, ref task, 3, MassifCreatureRules.OfferingSeconds);
                SetStatus(v, "deixando a oferenda na mesa");
                return;
            }
            if (!Work(v, ref task, task.Target)) return;
            Carrying c = Carried(v);
            if (c.Item != task.Item || c.Count < task.Count) { Fail(v, task.Target, "sem a comida da oferenda"); return; }
            SetCarried(v, c.Item, c.Count - task.Count);
            Pieces.Spent(em, v, c.Item); // Ofícios
            Massif.Offer(em, _now);
            Finish(v);
        }

        /// <summary>Quem sente frio veste o que há no estoque: o casaco de pele (o colete volta ao
        /// estoque), ou o colete se não tem nada.</summary>
        bool TryDress(Entity v)
        {
            EntityManager em = EntityManager;
            if (!em.HasComponent<Warmth>(v) || em.HasComponent<Child>(v) || em.GetComponentData<Warmth>(v).Felt <= 0) return false;
            Equipment gear = em.HasComponent<Equipment>(v) ? em.GetComponentData<Equipment>(v) : default;
            if (gear.Coat || CoolingDown(v, TaskKind.Equip)) return false;
            Item want = Available(v, Item.FurCoat, 1) ? Item.FurCoat : !gear.Vest && Available(v, Item.Vest, 1) ? Item.Vest : default;
            if (want != Item.FurCoat && want != Item.Vest) return false;
            Begin(v, new VillagerTask { Kind = TaskKind.Equip, Item = want, Count = 1 }, "vestindo " + ItemCatalog.Name(want).ToLowerInvariant());
            return true;
        }
    }
}
