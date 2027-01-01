using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>O Mago de Fogo (H4-6, Parte D): a Brasa (0 a 100). Os modos, a reserva e as recargas das
    /// magias dele estão em <see cref="Spellbook"/> e <see cref="SpellRecharge"/>.</summary>
    public struct FireMage : IComponentData
    {
        public float Brasa;

        public static bool Is(EntityManager em, Entity v) => em.Exists(v) && em.HasComponent<FireMage>(v);
    }

    /// <summary>O altar ígneo já fez o seu Mago (um Mago por altar; morto ele, outro rito pede outro catalisador).</summary>
    public struct AltarUsed : IComponentData { }

    /// <summary>Um muro de chamas: a linha arde até Until; orcs não atravessam, quem atravessa perde 30%.</summary>
    [InternalBufferCapacity(8)]
    public struct FireWallCell : IBufferElementData
    {
        public int3 Cell;
        public double Until;
    }

    /// <summary>As células do muro de chamas aceso, para o caminho dos orcs (eles não atravessam).</summary>
    public struct FireWallState : IComponentData
    {
        public NativeHashSet<int3> Cells;
    }

    /// <summary>Os números do Mago de Fogo (H4-6, Parte D).</summary>
    public static class MageRules
    {
        public const float MaxBrasa = 100f;
        /// <summary>A Brasa refaz tanto por hora a até tanto de lava ou do altar; sem casa só dele, pela metade.</summary>
        public const float RefillPerHour = 10f, RefillReach = 6f, NoHouseShare = 0.5f;
        /// <summary>Calor que acompanha: num raio de tanto, o frio é 0.</summary>
        public const float WarmReach = 8f;
        /// <summary>A bola de fogo é a lança de antes, com os números dela (BallSeconds entre uma e outra, no
        /// relógio do jogo). O preparo vale quando sai por ordem.</summary>
        public const float BallCost = 8f, BallReach = 10f, BallDamage = 6f, BallSeconds = 1.5f, BallPrep = 1.2f;
        public const float WallCost = 30f, WallSeconds = 30f, WallHurt = 0.3f;
        public const int WallLength = 7;
        public const float WallReach = 10f;
        public const float CoolCost = 25f;
        public const int CoolRadius = 4;
        public const float CoolReach = 10f;
        public const float CallCost = 25f, CallReach = 10f, CallDays = 1f;
        public const float CalmCost = 50f, CalmEveryDays = 5f;
        /// <summary>De dentro do ninho, ele vê o dragão a até tanto.</summary>
        public const float SeeDragonReach = 40f;
        // O rito.
        /// <summary>Um altar já usado pede tantos catalisadores para outro rito.</summary>
        public const int AltarCatalyst = 1;
        /// <summary>O altar só a até tanto de lava.</summary>
        public const int AltarLavaReach = 2;
        public const float RiteDays = 3f;
        public const int RiteFood = 6;
        /// <summary>Sem traje, o rito falha no primeiro dia e ele sai com tanto da vida.</summary>
        public const float RiteFailHealth = 0.2f;
        public const float RiteFailDays = 1f;
        /// <summary>A casa "só dele": nenhuma outra cama com dono a até tanto da cama dele.</summary>
        public const float OwnHouseReach = 8f;
    }

    /// <summary>O altar ígneo e o rito (H4-6, Parte D).</summary>
    public static class Altar
    {
        public static PlaceError CanPlace(EntityManager em, int3 anchor, byte orientation)
        {
            if (Placed(em)) return PlaceError.OnePerPlace;
            return NearLava(em, anchor, orientation) ? PlaceError.None : PlaceError.NeedsLava;
        }

        /// <summary>Já há um altar no mundo (pronto ou por montar).</summary>
        public static bool Placed(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(MechanicalPart));
            using var parts = q.ToComponentDataArray<MechanicalPart>(Allocator.Temp);
            foreach (MechanicalPart p in parts) if (p.Kind == PartKind.IgneousAltar) return true;
            return false;
        }

        public static bool NearLava(EntityManager em, int3 anchor, byte orientation)
        {
            if (!Lava.TryState(em, out LavaState lava)) return false;
            var cells = new NativeList<int3>(16, Allocator.Temp);
            PartCatalog.Footprint(PartKind.IgneousAltar, anchor, orientation, cells);
            int3 lo = cells[0], hi = cells[0];
            foreach (int3 c in cells) { lo = math.min(lo, c); hi = math.max(hi, c); }
            cells.Dispose();
            return Lava.Near(lava.Cells, lo, hi, MageRules.AltarLavaReach);
        }

        public static Entity Find(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(MechanicalPart));
            using var parts = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in parts)
                if (em.GetComponentData<MechanicalPart>(e).Kind == PartKind.IgneousAltar && MechanicsSystem.IsBuilt(em, e)) return e;
            return Entity.Null;
        }

        public static bool AnyMage(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(FireMage));
            return !q.IsEmpty;
        }

        /// <summary>O rito pode começar: altar construído, nenhum Mago vivo, e (se o altar já fez um) outro catalisador.</summary>
        public static bool CanStartRite(EntityManager em, Entity altar, out string why)
        {
            why = null;
            if (!em.Exists(altar) || !MechanicsSystem.IsBuilt(em, altar)) why = "sem altar ígneo";
            else if (AnyMage(em)) why = "já há um Mago de Fogo";
            else if (em.HasComponent<AltarUsed>(altar) && Colony.Stock(em).Get(Item.Catalyst) < MageRules.AltarCatalyst) why = "o altar pede outro catalisador";
            return why == null;
        }

        /// <summary>A ordem do jogador: um adulto escolhido vai ao altar (deixa o ofício).</summary>
        public static bool Order(EntityManager em, Entity v, out string why)
        {
            why = null;
            Entity altar = Find(em);
            if (!CanStartRite(em, altar, out why)) return false;
            if (Families.IsChild(em, v)) { why = "só um adulto"; return false; }
            if (!VillagerSystem.CanDirect(em, v)) { why = "não pode agora"; return false; }
            em.AddComponentData(v, new RiteOrder { Altar = altar });
            return true;
        }

        public static void BeginRite(EntityManager em, Entity v, int3 altar, double now)
        {
            Villager who = em.GetComponentData<Villager>(v);
            if (who.Profession != Profession.Worker)
            {
                // A ferramenta do ofício que ele deixa fica para outro.
                Belongings.LeaveTrade(em, v, ref who);
                TradeExperience kept = em.HasComponent<TradeExperience>(v) ? em.GetComponentData<TradeExperience>(v) : default;
                TradeExperience.Switch(ref who, ref kept, Profession.Worker);
                em.SetComponentData(v, who);
                if (em.HasComponent<TradeExperience>(v)) em.SetComponentData(v, kept); else em.AddComponentData(v, kept);
                Pieces.Shed(em, v);
            }
            Entity altarPart = MechanicsApi.PartAt(em, altar);
            if (altarPart != Entity.Null && em.HasComponent<AltarUsed>(altarPart)) Trade.TakeFromStock(em, Item.Catalyst, MageRules.AltarCatalyst);
            bool suited = em.HasComponent<Equipment>(v) && em.GetComponentData<Equipment>(v).Suit;
            em.AddComponentData(v, new RiteState { Since = now, Altar = altar, Suited = suited });
            ColonyLog.Post(em, $"{who.Name} começou o rito junto ao altar ígneo.", MessageKind.Goal, altar, v);
        }

        /// <summary>Um passo do rito: true quando acabou (falhou ou fez o Mago).</summary>
        public static bool Advance(EntityManager em, Entity v, double now)
        {
            RiteState r = em.GetComponentData<RiteState>(v);
            double days = (now - r.Since) / WorldTime.DayLength;
            if (!r.Suited)
            {
                if (days < MageRules.RiteFailDays) return false;
                em.RemoveComponent<RiteState>(v);
                VillagerNeeds n = em.GetComponentData<VillagerNeeds>(v);
                n.Health = math.min(n.Health, MageRules.RiteFailHealth);
                em.SetComponentData(v, n);
                Carrying c = em.GetComponentData<Carrying>(v);
                if (ItemCatalog.IsFood(c.Item)) { em.SetComponentData(v, new Carrying()); Pieces.Spent(em, v, c.Item); }
                Alerts.Warn(em, $"O rito de {em.GetComponentData<Villager>(v).Name} falhou: sem traje de salamandra, o calor do altar venceu.", r.Altar, v);
                return true;
            }
            if (days < MageRules.RiteDays) return false;
            em.RemoveComponent<RiteState>(v);
            Villager who = em.GetComponentData<Villager>(v);
            who.Profession = Profession.FireMage;
            who.Experience = 0;
            em.SetComponentData(v, who);
            em.AddComponentData(v, new FireMage { Brasa = MageRules.MaxBrasa });
            Spells.SetBook(em, v, Spellbook.New);
            Carrying carry = em.GetComponentData<Carrying>(v);
            if (ItemCatalog.IsFood(carry.Item)) { em.SetComponentData(v, new Carrying()); Pieces.Spent(em, v, carry.Item); }
            Entity altar = MechanicsApi.PartAt(em, r.Altar);
            if (altar != Entity.Null && !em.HasComponent<AltarUsed>(altar)) em.AddComponent<AltarUsed>(altar);
            Alerts.Warn(em, $"{who.Name} é o Mago de Fogo.", r.Altar, v);
            return true;
        }
    }

    public static class FireMages
    {
        /// <summary>Onde estão os Magos de Fogo agora (o calor que os acompanha).</summary>
        public static void Warmers(EntityManager em, List<float3> into)
        {
            into.Clear();
            using var q = em.CreateEntityQuery(typeof(FireMage), typeof(VillagerBody));
            if (q.IsEmpty) return;
            using var bodies = q.ToComponentDataArray<VillagerBody>(Allocator.Temp);
            foreach (VillagerBody b in bodies) into.Add(b.Position);
        }

        /// <summary>A ordem do jogador: o Mago anda até o alcance e lança.</summary>
        public static bool Order(EntityManager em, Entity mage, MagePower power, int3 target, Entity targetEntity, out string why)
        {
            double now = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;
            why = !FireMage.Is(em, mage) ? "não é o Mago de Fogo"
                : Spells.Cannot(em, mage, Spells.Of(power), now) ?? NoTarget(em, mage, power, target, targetEntity);
            if (why != null) return false;
            var order = new MageOrder { Power = power, Target = target, TargetEntity = targetEntity };
            if (em.HasComponent<MageOrder>(mage)) em.SetComponentData(mage, order);
            else em.AddComponentData(mage, order);
            return true;
        }

        /// <summary>Por que o poder não teria efeito ali (null: teria). No ninho, só conta para quem já está nele.</summary>
        public static string NoTarget(EntityManager em, Entity mage, MagePower power, int3 target, Entity targetEntity)
        {
            switch (power)
            {
                case MagePower.Ball:
                    return BallHits(em, target, targetEntity) ? null : "nada no alvo";
                case MagePower.Cool:
                    return Lava.Near(em, target, MageRules.CoolRadius) ? null : "não há lava ali";
                case MagePower.Call:
                {
                    if (!Lava.TryState(em, out LavaState lava)) return "sem boca";
                    for (int i = 0; i < lava.Vents.Length; i++) if (Wakes(lava.Vents[i], target)) return null;
                    return $"nenhuma boca adormecida a até {MageRules.CallReach:0} blocos";
                }
                case MagePower.Lance:
                    return FireSpells.LanceNoTarget(em, em.GetComponentData<VillagerBody>(mage).Position, target);
                case MagePower.Aegis:
                    return FireSpells.AegisNoTarget(em, targetEntity);
                case MagePower.Phoenix:
                    return FireSpells.PhoenixNoTarget(em, mage, em.GetComponentData<VillagerBody>(mage).Position, target);
                case MagePower.Heart:
                    return FireSpells.HeartNoTarget(em, target);
                case MagePower.Step:
                    return FireSpells.CannotStep(em, em.GetComponentData<VillagerBody>(mage).Position, target);
                case MagePower.Calm:
                    if (!Dragon.State(em).Alive) return "não há dragão";
                    return InNest(em, mage) ? null : "só no ninho";
                default:
                    return null;
            }
        }

        /// <summary>A boca que o chamado daquele ponto alcança.</summary>
        public static bool Wakes(in LavaVent vent, int3 target) =>
            !vent.Always && math.distance((float3)vent.Voxel, (float3)target) <= MageRules.CallReach;

        public static bool InNest(EntityManager em, Entity mage)
        {
            VolcanoSite site = Heat.VolcanoOf(em);
            int3 feet = em.GetComponentData<VillagerBody>(mage).Feet;
            return site.Has ? VolcanoShape.InNest(site, feet) : math.distance((float3)feet, (float3)Dragon.State(em).Nest) <= VolcanoRules.NestRadius;
        }

        /// <summary>
        /// O poder, agora (a Brasa sai, a recarga começa e ele aprende). Só sobre fogo, lava, gente e criatura:
        /// nunca sobre máquina, oficina ou receita (a bola e o muro queimam só blocos de madeira, não peças).
        /// Se o alvo se foi no preparo, gasta igual e devolve false.
        /// </summary>
        public static bool Cast(EntityManager em, Entity mage, MagePower power, int3 target, Entity targetEntity, double now, out string why)
        {
            Spell spell = Spells.Of(power);
            why = Spells.Cannot(em, mage, spell, now);
            if (why != null) return false;
            float3 from = em.GetComponentData<VillagerBody>(mage).Position;
            if (power != MagePower.Calm && math.distance(from, VillagerBody.Centre(target)) > Spells.Def(spell).Reach + 0.5f) { why = "longe demais"; return false; }
            why = NoTarget(em, mage, power, target, targetEntity);
            if (why != null) { Spells.Missed(em, mage, spell, now); return false; }
            switch (power)
            {
                case MagePower.Ball:
                    Ball(em, mage, target, targetEntity);
                    break;
                case MagePower.Wall:
                    Wall(em, from, target, now);
                    break;
                case MagePower.Lance:
                    FireSpells.Lance(em, mage, from, target);
                    break;
                case MagePower.Step:
                    FireSpells.Step(em, mage, target);
                    break;
                case MagePower.Aegis:
                    FireSpells.Aegis(em, targetEntity, now);
                    break;
                case MagePower.Phoenix:
                    FireSpells.Phoenix(em, mage, from, target, now);
                    break;
                case MagePower.Heart:
                    FireSpells.Heart(em, target, now);
                    break;
                case MagePower.Cool:
                    Lava.Request(em, new LavaRequest { Kind = LavaRequestKind.Solidify, Voxel = target, Radius = MageRules.CoolRadius });
                    break;
                case MagePower.Call:
                    Lava.Request(em, new LavaRequest { Kind = LavaRequestKind.OpenVent, Voxel = target, Radius = (int)MageRules.CallReach, Until = now + MageRules.CallDays * WorldTime.DayLength });
                    break;
                case MagePower.Calm:
                {
                    DragonData d = Dragon.State(em);
                    if (d.Ire >= DragonRules.AngryAt)
                    {
                        // Irado, não funciona: ele ataca o Mago.
                        VillagerNeeds n = em.GetComponentData<VillagerNeeds>(mage);
                        n.Health = math.max(0.1f, n.Health - DragonRules.BreathHurt);
                        em.SetComponentData(mage, n);
                        // Não acalmou: pode tentar de novo quando a Ira baixar.
                        Spells.Missed(em, mage, spell, now);
                        Spells.SetRecharge(em, mage, spell, now);
                        why = "o dragão está irado e atacou o Mago";
                        return false;
                    }
                    d.Ire = math.max(0f, d.Ire - DragonRules.IreCalm);
                    d.LastReason = "o Mago o acalmou";
                    Dragon.Save(em, d);
                    break;
                }
            }
            Spells.Done(em, mage, spell, now);
            return true;
        }

        static bool Alive(EntityManager em, Entity target) => target != Entity.Null && em.Exists(target)
            && ((em.HasComponent<Raider>(target) && em.GetComponentData<Raider>(target).Health > 0f)
                || (em.HasComponent<VolcanoCreature>(target) && em.GetComponentData<VolcanoCreature>(target).Health > 0f));

        static bool DragonAt(EntityManager em, int3 target)
        {
            Entity colony = Colony.Ensure(em);
            if (!em.HasComponent<DragonData>(colony)) return false;
            DragonData d = em.GetComponentData<DragonData>(colony);
            return d.Alive && math.distance(d.Position, VillagerBody.Centre(target)) <= 3f;
        }

        static bool BallHits(EntityManager em, int3 target, Entity targetEntity)
        {
            if (Alive(em, targetEntity) || DragonAt(em, target)) return true;
            VoxelReader w = VoxelReader.Create(em);
            return WoodAt(ref w, target, out _);
        }

        /// <summary>A madeira que a bola acende: o bloco do alvo, ou o primeiro encostado nele.</summary>
        public static bool WoodAt(ref VoxelReader w, int3 target, out int3 hit)
        {
            for (int k = 0; k < 7; k++)
            {
                hit = target + (k == 0 ? int3.zero : k == 1 ? new int3(0, -1, 0) : k == 2 ? new int3(1, 0, 0) : k == 3 ? new int3(-1, 0, 0)
                    : k == 4 ? new int3(0, 0, 1) : k == 5 ? new int3(0, 0, -1) : new int3(0, 1, 0));
                if (Lava.Burns(w.Block(hit))) return true;
            }
            hit = default;
            return false;
        }

        /// <summary>A bola: 6 de dano num alvo (criatura, orc, o dragão) e a madeira onde acerta, se for bloco.</summary>
        static void Ball(EntityManager em, Entity mage, int3 target, Entity targetEntity)
        {
            if (Alive(em, targetEntity))
            {
                if (em.HasComponent<Raider>(targetEntity))
                {
                    Raider r = em.GetComponentData<Raider>(targetEntity);
                    r.Health -= MageRules.BallDamage;
                    em.SetComponentData(targetEntity, r);
                }
                else
                {
                    VolcanoCreature c = em.GetComponentData<VolcanoCreature>(targetEntity);
                    c.Health -= MageRules.BallDamage;
                    em.SetComponentData(targetEntity, c);
                }
            }
            if (DragonAt(em, target))
            {
                Dragon.Hurt(em, MageRules.BallDamage);
                Dragon.Fought(em, em.GetComponentData<Villager>(mage).Id);
            }
            VoxelReader w = VoxelReader.Create(em);
            if (WoodAt(ref w, target, out int3 wood)) Lava.Request(em, new LavaRequest { Voxel = wood, Kind = LavaRequestKind.Ignite });
        }

        /// <summary>A linha do muro: 7 blocos de través a quem o lança.</summary>
        public static void WallCells(float3 from, int3 target, List<int3> into)
        {
            into.Clear();
            float2 to = math.normalizesafe(((float3)target).xz - from.xz, new float2(1f, 0f));
            float2 across = new float2(-to.y, to.x);
            for (int k = -MageRules.WallLength / 2; k <= MageRules.WallLength / 2; k++)
            {
                int2 col = (int2)math.floor(((float3)target).xz + 0.5f + across * k);
                into.Add(new int3(col.x, target.y, col.y));
            }
        }

        static readonly List<int3> s_wall = new List<int3>();

        /// <summary>O muro: uma linha de 7 blocos de través ao Mago, que arde 30 s.</summary>
        static void Wall(EntityManager em, float3 from, int3 target, double now)
        {
            Entity colony = Colony.Ensure(em);
            DynamicBuffer<FireWallCell> wall = em.HasBuffer<FireWallCell>(colony) ? em.GetBuffer<FireWallCell>(colony) : em.AddBuffer<FireWallCell>(colony);
            WallCells(from, target, s_wall);
            using (var q = em.CreateEntityQuery(typeof(FireWallState)))
                foreach (int3 cell in s_wall)
                {
                    wall.Add(new FireWallCell { Cell = cell, Until = now + MageRules.WallSeconds });
                    if (!q.IsEmpty) for (int y = -1; y <= 1; y++) q.GetSingleton<FireWallState>().Cells.Add(cell + new int3(0, y, 0));
                }
            VoxelReader w = VoxelReader.Create(em);
            foreach (int3 c in s_wall)
                for (int y = -1; y <= 2; y++)
                    if (Lava.Burns(w.Block(c + new int3(0, y, 0)))) Lava.Request(em, new LavaRequest { Voxel = c + new int3(0, y, 0), Kind = LavaRequestKind.Ignite });
        }

        /// <summary>O muro de chamas aceso numa célula (orcs não atravessam).</summary>
        public static bool WallAt(EntityManager em, int3 cell, double now)
        {
            Entity colony = Colony.Ensure(em);
            if (!em.HasBuffer<FireWallCell>(colony)) return false;
            foreach (FireWallCell c in em.GetBuffer<FireWallCell>(colony))
                if (c.Until > now && c.Cell.xz.Equals(cell.xz) && math.abs(c.Cell.y - cell.y) <= 1) return true;
            return false;
        }

        /// <summary>A casa "só dele": a cama própria, sem outra cama com dono perto.</summary>
        public static bool OwnHouse(EntityManager em, Entity mage)
        {
            int id = em.GetComponentData<Villager>(mage).Id;
            using var q = em.CreateEntityQuery(typeof(BedOwner), typeof(MechanicalPart));
            using var beds = q.ToEntityArray(Allocator.Temp);
            int3 mine = default;
            bool has = false;
            foreach (Entity b in beds)
                if (em.GetComponentData<BedOwner>(b).OwnerId == id) { mine = em.GetComponentData<MechanicalPart>(b).Anchor; has = true; }
            if (!has) return false;
            foreach (Entity b in beds)
            {
                int owner = em.GetComponentData<BedOwner>(b).OwnerId;
                if (owner == id || owner <= 0) continue;
                if (math.distance((float3)em.GetComponentData<MechanicalPart>(b).Anchor, (float3)mine) <= MageRules.OwnHouseReach) return false;
            }
            return true;
        }

        /// <summary>A Brasa refaz 10 por hora a até 6 blocos de lava ou do altar; sem casa só dele, metade.</summary>
        public static float RefillPerHour(EntityManager em, Entity mage)
        {
            int3 feet = em.GetComponentData<VillagerBody>(mage).Feet;
            bool near = Lava.Near(em, feet, (int)MageRules.RefillReach);
            Entity altar = Altar.Find(em);
            if (!near && altar != Entity.Null) near = math.distance((float3)em.GetComponentData<MechanicalPart>(altar).Anchor + 1f, (float3)feet) <= MageRules.RefillReach + 1.5f;
            if (!near) return 0f;
            return MageRules.RefillPerHour * (OwnHouse(em, mage) ? 1f : MageRules.NoHouseShare);
        }
    }

    /// <summary>
    /// O Mago de Fogo no tempo: a Brasa refaz junto à lava ou ao altar, a bola de fogo no
    /// automático contra orcs ao alcance, e o muro de chamas que arde e fere quem passa.
    /// </summary>
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    public partial class FireMageSystem : SystemBase
    {
        EntityQuery _mages;

        NativeHashSet<int3> _wallCells;
        readonly Dictionary<Entity, double> _wallHit = new Dictionary<Entity, double>();

        protected override void OnCreate()
        {
            _mages = GetEntityQuery(typeof(FireMage), typeof(VillagerBody));
            _wallCells = new NativeHashSet<int3>(16, Allocator.Persistent);
            Entity e = EntityManager.CreateEntity(typeof(FireWallState));
            EntityManager.SetName(e, "FireWall");
            EntityManager.SetComponentData(e, new FireWallState { Cells = _wallCells });
            RequireForUpdate<WorldTime>();
        }

        protected override void OnDestroy()
        {
            if (_wallCells.IsCreated) _wallCells.Dispose();
        }

        protected override void OnUpdate()
        {
            EntityManager em = EntityManager;
            Entity colony = Colony.Ensure(em);
            float dt = em.GetComponentData<ColonyClock>(colony).DeltaTime(SystemAPI.Time.DeltaTime);
            if (dt <= 0f) return;
            double now = em.GetComponentData<WorldTime>(colony).Seconds;
            double hours = dt / (WorldTime.DayLength / 24.0);
            if (!_mages.IsEmpty)
            {
                using var mages = _mages.ToEntityArray(Allocator.Temp);
                foreach (Entity v in mages)
                {
                    FireMage m = em.GetComponentData<FireMage>(v);
                    m.Brasa = math.min(MageRules.MaxBrasa, m.Brasa + (float)(FireMages.RefillPerHour(em, v) * hours));
                    em.SetComponentData(v, m);
                    LookForTheDragon(em, v);
                    AutoBall(em, v, now);
                }
            }
            // O muro de chamas: ele se apaga no fim; os orcs não atravessam (o caminho deles); quem
            // passa por ele perde 30% (uma vez por muro).
            _wallCells.Clear();
            if (em.HasBuffer<FireWallCell>(colony))
            {
                DynamicBuffer<FireWallCell> wall = em.GetBuffer<FireWallCell>(colony);
                for (int i = wall.Length - 1; i >= 0; i--) if (wall[i].Until <= now) wall.RemoveAt(i);
                double until = 0;
                for (int i = 0; i < wall.Length; i++)
                {
                    for (int y = -1; y <= 1; y++) _wallCells.Add(wall[i].Cell + new int3(0, y, 0));
                    until = math.max(until, wall[i].Until);
                }
                if (wall.Length > 0) HurtCrossers(em, now, until);
            }
            // Os Espinheiros barram o caminho dos orcs do mesmo jeito (EXTRA-13); ferir é com o SpellFieldSystem.
            if (em.HasBuffer<ThornCell>(colony))
                foreach (ThornCell c in em.GetBuffer<ThornCell>(colony, true))
                    for (int y = -1; y <= 1; y++) _wallCells.Add(c.Cell + new int3(0, y, 0));
        }

        void HurtCrossers(EntityManager em, double now, double wallUntil)
        {
            using (var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerBody)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity v in all)
                {
                    if (!_wallCells.Contains(em.GetComponentData<VillagerBody>(v).Feet) || FireMage.Is(em, v)) continue;
                    if (_wallHit.TryGetValue(v, out double was) && was >= now - MageRules.WallSeconds) continue;
                    _wallHit[v] = now;
                    VillagerNeeds n = em.GetComponentData<VillagerNeeds>(v);
                    n.Health = math.max(0.05f, n.Health - MageRules.WallHurt);
                    em.SetComponentData(v, n);
                }
            using (var q = em.CreateEntityQuery(typeof(Raider)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity r in all)
                {
                    Raider raider = em.GetComponentData<Raider>(r);
                    if (!_wallCells.Contains((int3)math.floor(raider.Position + new float3(0f, 0.01f, 0f)))) continue;
                    if (_wallHit.TryGetValue(r, out double was) && was >= now - MageRules.WallSeconds) continue;
                    _wallHit[r] = now;
                    raider.Health -= raider.MaxHealth * MageRules.WallHurt;
                    em.SetComponentData(r, raider);
                }
        }

        /// <summary>A bola no automático: no primeiro orc ao alcance, longe da madeira da vila, sem parar o que ele faz.</summary>
        static void AutoBall(EntityManager em, Entity mage, double now)
        {
            if (!Spells.AutoReady(em, mage, Spell.Fireball, now) || em.HasComponent<SpellCasting>(mage) || em.HasComponent<MageOrder>(mage) || !VillagerSystem.CanDirect(em, mage)) return;
            if (em.HasComponent<VillagerTask>(mage) && em.GetComponentData<VillagerTask>(mage).Kind == TaskKind.MagePower) return; // cumpre uma ordem
            float3 at = em.GetComponentData<VillagerBody>(mage).Position;
            using var q = em.CreateEntityQuery(typeof(Raider));
            using var raiders = q.ToEntityArray(Allocator.Temp);
            foreach (Entity r in raiders)
            {
                Raider raider = em.GetComponentData<Raider>(r);
                if (raider.Health <= 0f || math.distance(raider.Position, at) > MageRules.BallReach) continue;
                int3 target = (int3)math.floor(raider.Position);
                if (Spells.NearVillageWood(em, Spell.Fireball, at, target)) continue;
                if (FireMages.Cast(em, mage, MagePower.Ball, target, r, now, out _))
                    SpellTraces.Begin(em, mage, Spell.Fireball, target, r, 0f, quick: true);
                return;
            }
        }

        /// <summary>O Mago que chega a ver o dragão no ninho fica sabendo acalmá-lo (com o nível).</summary>
        static void LookForTheDragon(EntityManager em, Entity mage)
        {
            Spellbook b = Spells.Book(em, mage);
            if (b.SawNest) return;
            Entity colony = Colony.Ensure(em);
            if (!em.HasComponent<DragonData>(colony)) return;
            DragonData d = em.GetComponentData<DragonData>(colony);
            if (!d.Alive || d.State != DragonState.Sleeping && d.State != DragonState.Awake) return;
            float3 at = em.GetComponentData<VillagerBody>(mage).Position;
            if (math.distance(at, d.Position) > MageRules.SeeDragonReach || !FireMages.InNest(em, mage)) return;
            b.SawNest = true;
            Spells.SetBook(em, mage, b);
            ColonyLog.Post(em, $"{em.GetComponentData<Villager>(mage).Name} viu {d.Name} no ninho.", MessageKind.Goal, (int3)math.floor(d.Position), mage);
        }
    }
}
