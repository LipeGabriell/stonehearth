using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    public enum VolcanoCreatureKind : byte { Beetle, Salamander, FireElemental }

    /// <summary>Uma criatura do vulcão com corpo (só em área carregada, com gente perto).</summary>
    public struct VolcanoCreature : IComponentData
    {
        public VolcanoCreatureKind Kind;
        public float3 Position, Home;
        public float Health, MaxHealth, Heading;
        public double NextBlow, CurledUntil, LastHit;
        public int Target;
        public bool Moving;
    }

    /// <summary>Quem foi queimado pela salamandra: 5% por segundo até Until.</summary>
    public struct SalamanderBurn : IComponentData
    {
        public double Until;
    }

    /// <summary>Os números guardados do vulcão: as populações (corpo só perto de gente), os
    /// elementais vivos e quando vem o próximo, o enxofre que renasce, a última fumarola.</summary>
    public struct VolcanoLifeState : IComponentData
    {
        public int Salamanders, Beetles, Elementals;
        public double NextElementalAt;
        public bool Set;
    }

    /// <summary>Um bloco de enxofre colhido: volta em 6 dias.</summary>
    [InternalBufferCapacity(4)]
    public struct SulfurRegrow : IBufferElementData
    {
        public int3 Cell;
        public double At;
    }

    public static class VolcanoLife
    {
        public static VolcanoLifeState State(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            if (em.HasComponent<VolcanoLifeState>(colony)) return em.GetComponentData<VolcanoLifeState>(colony);
            VolcanoSite site = Heat.VolcanoOf(em);
            var s = new VolcanoLifeState { Set = true };
            if (site.Has)
            {
                uint h = math.hash(new float2(site.Centre));
                s.Salamanders = VolcanoCreatureRules.SalamandersMin + (int)(h % (uint)(VolcanoCreatureRules.SalamandersMax - VolcanoCreatureRules.SalamandersMin + 1));
                s.Beetles = 6;
            }
            em.AddComponentData(colony, s);
            return s;
        }

        public static void Save(EntityManager em, in VolcanoLifeState s)
        {
            Entity colony = Colony.Ensure(em);
            if (em.HasComponent<VolcanoLifeState>(colony)) em.SetComponentData(colony, s); else em.AddComponentData(colony, s);
        }

        /// <summary>O enxofre colhido renasce em 6 dias (chamado da mineração).</summary>
        public static void SulfurTaken(EntityManager em, int3 cell, double now)
        {
            Entity colony = Colony.Ensure(em);
            DynamicBuffer<SulfurRegrow> b = em.HasBuffer<SulfurRegrow>(colony) ? em.GetBuffer<SulfurRegrow>(colony) : em.AddBuffer<SulfurRegrow>(colony);
            b.Add(new SulfurRegrow { Cell = cell, At = now + VolcanoCreatureRules.SulfurRegrowDays * WorldTime.DayLength });
        }

        public static float Defense(in VolcanoCreature c, double now) => c.Kind switch
        {
            VolcanoCreatureKind.Beetle => now < c.CurledUntil ? VolcanoCreatureRules.BeetleCurled : VolcanoCreatureRules.BeetleDefense,
            VolcanoCreatureKind.Salamander => VolcanoCreatureRules.SalamanderDefense,
            _ => VolcanoCreatureRules.ElementalDefense,
        };

        public static string Name(VolcanoCreatureKind k) => k switch
        {
            VolcanoCreatureKind.Beetle => "o escaravelho de obsidiana",
            VolcanoCreatureKind.Salamander => "uma salamandra",
            _ => "um elemental de fogo",
        };

        /// <summary>A fumarola solta o jato agora? (um jato de 3 s a cada 20 a 40 s, pela posição; avisa 1 s antes)</summary>
        public static bool Jet(int3 fumarole, double now, out bool warning, float faster = 1f)
        {
            uint h = math.hash(fumarole);
            float period = VolcanoCreatureRules.JetEveryMin + (h % 1000u) / 1000f * (VolcanoCreatureRules.JetEveryMax - VolcanoCreatureRules.JetEveryMin);
            period = math.max(VolcanoCreatureRules.JetSeconds + VolcanoCreatureRules.JetWarnSeconds + 1f, period / math.max(1f, faster)); // H4-7: os sinais da erupção
            double phase = (now + (h % 97u)) % period;
            warning = phase >= period - VolcanoCreatureRules.JetWarnSeconds;
            return phase < VolcanoCreatureRules.JetSeconds;
        }
    }

    /// <summary>
    /// As criaturas do vulcão (H4-6, Parte C), só com corpo onde há gente perto: salamandras na
    /// beira da lava (atacam a 5, o golpe queima), escaravelhos na encosta (encolhem ao serem
    /// feridos), elementais de fogo que saem da cratera (1 a cada 3 dias, até 3; queimam madeira;
    /// fogem da água e da chuva); as fumarolas que ferem quem está em cima no jato; o enxofre que
    /// renasce. O abutre é só desenho (o cliente).
    /// </summary>
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    public partial class VolcanoLifeSystem : SystemBase
    {
        float _look;
        EntityQuery _bodies;
        Random _random = new Random(0x7F1Eu);
        readonly List<Entity> _people = new List<Entity>();
        readonly Dictionary<Entity, double> _jetHit = new Dictionary<Entity, double>();

        protected override void OnCreate()
        {
            _bodies = GetEntityQuery(typeof(VolcanoCreature));
            RequireForUpdate<WorldTime>();
            RequireForUpdate<VoxelWorldState>();
        }

        protected override void OnUpdate()
        {
            EntityManager em = EntityManager;
            Entity colony = Colony.Ensure(em);
            float dt = em.GetComponentData<ColonyClock>(colony).DeltaTime(SystemAPI.Time.DeltaTime);
            if (dt <= 0f) return;
            double now = em.GetComponentData<WorldTime>(colony).Seconds;
            VolcanoSite site = Heat.VolcanoOf(em);
            Burns(em, dt, now);
            Regrow(em, now);
            if (!site.Has && _bodies.IsEmpty) return;
            _look -= dt;
            if (_look <= 0f)
            {
                _look = VolcanoCreatureRules.LookSeconds;
                Gather(em, site);
                if (site.Has) { Populate(em, site, now); Fumaroles(em, site, now); }
            }
            if (_bodies.IsEmpty) return;
            VoxelReader w = VoxelReader.Create(em);
            bool raining = WeatherSystem.IsRaining(em);
            using var all = _bodies.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                if (!em.Exists(e)) continue;
                VolcanoCreature c = em.GetComponentData<VolcanoCreature>(e);
                TakeBlows(em, ref c, dt, now);
                Act(em, ref c, ref w, dt, now, raining);
                if (c.Health <= 0f) { Died(em, e, c, now); continue; }
                em.SetComponentData(e, c);
            }
        }

        void Gather(EntityManager em, in VolcanoSite site)
        {
            _people.Clear();
            using var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerBody));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in all)
            {
                if (em.GetComponentData<Villager>(v).IsTrader || em.HasComponent<Away>(v) || em.HasComponent<Captive>(v) || em.HasComponent<Travelling>(v)) continue;
                _people.Add(v);
            }
        }

        bool AnyoneNear(EntityManager em, float3 at, float reach)
        {
            foreach (Entity v in _people)
                if (math.distance(em.GetComponentData<VillagerBody>(v).Position, at) <= reach) return true;
            return false;
        }

        /// <summary>Corpo só perto de gente (no carregado): salamandras na beira do lago, um escaravelho na encosta, o elemental.</summary>
        void Populate(EntityManager em, in VolcanoSite site, double now)
        {
            VolcanoLifeState s = VolcanoLife.State(em);
            if (s.NextElementalAt <= 0) s.NextElementalAt = now + VolcanoCreatureRules.ElementalEveryDays * WorldTime.DayLength;
            int salamanders = 0, beetles = 0, elementals = 0;
            using (var all = _bodies.ToComponentDataArray<VolcanoCreature>(Allocator.Temp))
                foreach (VolcanoCreature c in all)
                {
                    if (c.Kind == VolcanoCreatureKind.Salamander) salamanders++;
                    else if (c.Kind == VolcanoCreatureKind.Beetle) beetles++;
                    else elementals++;
                }
            VoxelReader w = VoxelReader.Create(em);
            float3 rim = new float3(site.Centre.x, site.LakeTop + 1, site.Centre.y);
            bool near = AnyoneNear(em, rim, site.CraterRadius + 40f);
            if (near)
            {
                for (int i = salamanders; i < s.Salamanders; i++)
                {
                    float a = _random.NextFloat(0f, 2f * math.PI);
                    float2 p = site.Centre + new float2(math.cos(a), math.sin(a)) * (site.CraterRadius + 1f);
                    if (!Nav.TryStandNear(ref w, (int2)math.floor(p), site.RimLow, 8, out int3 feet)) continue;
                    Spawn(em, VolcanoCreatureKind.Salamander, VillagerBody.Centre(feet));
                }
                // H4-7: na erupção, até 6 de uma vez, saindo também das bocas novas.
                if (now >= s.NextElementalAt && elementals + s.Elementals < Eruption.ElementalsMax(em))
                {
                    bool fromVent = Eruption.ElementalVent(em, elementals + s.Elementals, out int3 vent);
                    int2 from = fromVent ? vent.xz : (int2)math.floor(site.Centre + site.Notch * (site.CraterRadius + 3f));
                    if (Nav.TryStandNear(ref w, from, fromVent ? vent.y : site.RimLow, 8, out int3 feet))
                    {
                        Spawn(em, VolcanoCreatureKind.FireElemental, VillagerBody.Centre(feet));
                        ColonyLog.Post(em, "Um elemental de fogo saiu da lava da cratera.", MessageKind.Danger, feet);
                    }
                    // H4-7: na erupção eles saem um atrás do outro (de 2 em 2 horas) até o teto de 6.
                    bool erupting = Eruption.ElementalsMax(em) > VolcanoCreatureRules.ElementalsMax;
                    s.NextElementalAt = now + (erupting ? 2.0 * WorldTime.DayLength / 24.0 : VolcanoCreatureRules.ElementalEveryDays * WorldTime.DayLength);
                }
            }
            // Os escaravelhos na encosta, perto de quem está nela.
            foreach (Entity v in _people)
            {
                float3 at = em.GetComponentData<VillagerBody>(v).Position;
                if (VolcanoShape.ZoneAt(site, at.xz) != VolcanoShape.Cone || beetles >= math.min(2, s.Beetles)) continue;
                float2 off = _random.NextFloat2Direction() * _random.NextFloat(10f, 18f);
                if (!Nav.TryStandNear(ref w, (int2)math.floor(at.xz + off), (int)at.y, 8, out int3 feet)) continue;
                Spawn(em, VolcanoCreatureKind.Beetle, VillagerBody.Centre(feet));
                beetles++;
            }
            VolcanoLife.Save(em, s);
        }

        static Entity Spawn(EntityManager em, VolcanoCreatureKind kind, float3 at)
        {
            float health = kind switch
            {
                VolcanoCreatureKind.Beetle => VolcanoCreatureRules.BeetleHealth,
                VolcanoCreatureKind.Salamander => VolcanoCreatureRules.SalamanderHealth,
                _ => VolcanoCreatureRules.ElementalHealth,
            };
            Entity e = em.CreateEntity(typeof(VolcanoCreature));
            em.SetName(e, kind.ToString());
            em.SetComponentData(e, new VolcanoCreature { Kind = kind, Position = at, Home = at, Health = health, MaxHealth = health });
            return e;
        }

        /// <summary>Tests and tools: uma criatura agora.</summary>
        public static Entity SpawnNow(EntityManager em, VolcanoCreatureKind kind, float3 at) => Spawn(em, kind, at);

        void Act(EntityManager em, ref VolcanoCreature c, ref VoxelReader w, float dt, double now, bool raining)
        {
            switch (c.Kind)
            {
                case VolcanoCreatureKind.Salamander:
                {
                    Entity target = Nearest(em, c.Position, VolcanoCreatureRules.SalamanderReach);
                    if (target == Entity.Null) { c.Moving = false; return; }
                    float3 at = em.GetComponentData<VillagerBody>(target).Position;
                    if (math.distance(at, c.Position) > VolcanoCreatureRules.Melee) { Walk(ref c, ref w, at, dt, allowLava: true); return; }
                    if (now < c.NextBlow) return;
                    Wound(em, target, VolcanoCreatureRules.SalamanderAttack, now, "uma salamandra");
                    if (em.Exists(target))
                    {
                        var burn = new SalamanderBurn { Until = now + VolcanoCreatureRules.SalamanderBurnSeconds };
                        if (em.HasComponent<SalamanderBurn>(target)) em.SetComponentData(target, burn); else em.AddComponentData(target, burn);
                    }
                    c.NextBlow = now + 1.5;
                    return;
                }
                case VolcanoCreatureKind.Beetle:
                    // Presa lenta: vaga devagar; ferida, encolhe (defesa 5 por 5 s).
                    if (math.distance(c.Position.xz, c.Home.xz) < 1f)
                    {
                        float2 off = _random.NextFloat2Direction() * _random.NextFloat(2f, 6f);
                        c.Home = new float3(c.Position.x + off.x, c.Position.y, c.Position.z + off.y);
                    }
                    if (now >= c.CurledUntil) Walk(ref c, ref w, c.Home, dt * 0.4f, allowLava: false);
                    return;
                default:
                {
                    // O elemental: na chuva perde 2% por segundo e volta à lava; queima a madeira que toca.
                    if (raining)
                    {
                        c.Health -= c.MaxHealth * VolcanoCreatureRules.ElementalRainHurt * dt;
                        return;
                    }
                    Entity target = Nearest(em, c.Position, 10f);
                    float3 goal = target != Entity.Null ? em.GetComponentData<VillagerBody>(target).Position : c.Home;
                    if (target == Entity.Null && math.distance(c.Position.xz, c.Home.xz) < 1.5f)
                    {
                        float2 off = _random.NextFloat2Direction() * _random.NextFloat(3f, 9f);
                        c.Home = new float3(c.Position.x + off.x, c.Position.y, c.Position.z + off.y);
                    }
                    Walk(ref c, ref w, goal, dt, allowLava: true, avoidWater: true);
                    int3 cell = (int3)math.floor(c.Position);
                    for (int y = 0; y <= 2; y++)
                        if (Lava.Burns(w.Block(cell + new int3(0, y, 0)))) Lava.Request(em, new LavaRequest { Voxel = cell + new int3(0, y, 0), Kind = LavaRequestKind.Ignite });
                    if (target != Entity.Null && now >= c.NextBlow && math.distance(goal, c.Position) <= VolcanoCreatureRules.Melee)
                    {
                        Wound(em, target, VolcanoCreatureRules.ElementalAttack, now, "um elemental de fogo");
                        c.NextBlow = now + 1.5;
                    }
                    return;
                }
            }
        }

        Entity Nearest(EntityManager em, float3 at, float reach)
        {
            Entity best = Entity.Null;
            float bestD = reach;
            foreach (Entity v in _people)
            {
                if (!em.Exists(v) || em.HasComponent<KnockedOut>(v)) continue;
                float d = math.distance(em.GetComponentData<VillagerBody>(v).Position, at);
                if (d <= bestD) { bestD = d; best = v; }
            }
            return best;
        }

        static void Walk(ref VolcanoCreature c, ref VoxelReader w, float3 goal, float dt, bool allowLava, bool avoidWater = false)
        {
            float3 delta = goal - c.Position;
            delta.y = 0f;
            float distance = math.length(delta);
            c.Moving = false;
            if (distance < 0.3f) return;
            float3 next = c.Position + delta / distance * math.min(distance, VolcanoCreatureRules.Speed * dt);
            int2 col = (int2)math.floor(next.xz);
            if (avoidWater)
                for (int z = -2; z <= 2; z++)
                for (int x = -2; x <= 2; x++)
                    if (w.Water(new int3(col.x + x, (int)math.floor(c.Position.y), col.y + z)) > 0) return;
            if (!Nav.TryStandNear(ref w, col, (int)math.floor(c.Position.y), Nav.MaxClimb, out int3 ground))
            {
                // A salamandra e o elemental andam sobre a lava.
                if (!allowLava || !w.IsLava(new int3(col.x, (int)math.floor(c.Position.y), col.y))) return;
                ground = new int3(col.x, (int)math.floor(c.Position.y), col.y);
            }
            next.y = ground.y;
            c.Position = next;
            c.Heading = math.atan2(delta.x, delta.z);
            c.Moving = true;
        }

        /// <summary>Os lutadores ao alcance batem nela (pelas regras de combate da vila); o escaravelho encolhe.</summary>
        void TakeBlows(EntityManager em, ref VolcanoCreature c, float dt, double now)
        {
            foreach (Entity v in _people)
            {
                if (!em.Exists(v) || em.HasComponent<KnockedOut>(v)) continue;
                if (!Combat.Fighter(em, v)) continue;
                Villager who = em.GetComponentData<Villager>(v);
                if (math.distance(em.GetComponentData<VillagerBody>(v).Position, c.Position) > Combat.Reach(who.Profession, who.IronSword)) continue;
                float attack = Combat.Armed(em, v, who.Profession, who.IronSword) * Pieces.GearFactor(em, v, weapon: true) + Combat.ArrowBonus(em, v) + Alchemy.AttackBonus(em, v, living: true);
                c.Health -= Combat.Hit(attack, VolcanoLife.Defense(c, now)) * dt;
                if (c.Kind == VolcanoCreatureKind.Beetle && now >= c.CurledUntil && now - c.LastHit > VolcanoCreatureRules.BeetleCurlSeconds)
                    c.CurledUntil = now + VolcanoCreatureRules.BeetleCurlSeconds;
                c.LastHit = now;
            }
        }

        static void Wound(EntityManager em, Entity v, float attack, double now, string by)
        {
            if (!em.Exists(v) || em.HasComponent<KnockedOut>(v)) return;
            Villager who = em.GetComponentData<Villager>(v);
            Equipment gear = em.HasComponent<Equipment>(v) ? em.GetComponentData<Equipment>(v) : default;
            float defense = Combat.Defense(who.Profession, gear) * Pieces.GearFactor(em, v, weapon: false) + Alchemy.DefenseBonus(em, v);
            VillagerNeeds n = em.GetComponentData<VillagerNeeds>(v);
            n.Health = math.max(0.1f, n.Health - Combat.WoundRate(attack, defense, who.Stats.MaxHealth));
            em.SetComponentData(v, n);
            Defense.WarnVictim(em, v, em.GetComponentData<VillagerBody>(v).Position, by, now);
            if (n.Health <= 0.1f) Defense.KnockDown(em, v, now);
        }

        void Died(EntityManager em, Entity e, in VolcanoCreature c, double now)
        {
            int3 at = (int3)math.floor(c.Position);
            VolcanoLifeState s = VolcanoLife.State(em);
            switch (c.Kind)
            {
                case VolcanoCreatureKind.Beetle:
                    StockpileOps.Drop(em, Item.Meat, VolcanoCreatureRules.BeetleMeat, at);
                    StockpileOps.Drop(em, Item.Obsidian, VolcanoCreatureRules.BeetleObsidian, at);
                    s.Beetles = math.max(0, s.Beetles - 1);
                    break;
                case VolcanoCreatureKind.Salamander:
                    StockpileOps.Drop(em, Item.SalamanderHide, 1, at);
                    s.Salamanders = math.max(0, s.Salamanders - 1);
                    break;
                default:
                    // 1 em cada 3 deixa um núcleo ígneo (pela posição, sem sorteio a mais).
                    if (math.hash(at) % (uint)VolcanoCreatureRules.ElementalCoreOneIn == 0) StockpileOps.Drop(em, Item.IgneousCore, 1, at);
                    Dragon.ElementalKilled(em);
                    break;
            }
            VolcanoLife.Save(em, s);
            ColonyLog.Post(em, $"{char.ToUpper(VolcanoLife.Name(c.Kind)[0])}{VolcanoLife.Name(c.Kind).Substring(1)} caiu.", MessageKind.Goal, at);
            em.DestroyEntity(e);
        }

        /// <summary>A queimadura da salamandra: 5% por segundo, por 4 s.</summary>
        static void Burns(EntityManager em, float dt, double now)
        {
            using var q = em.CreateEntityQuery(typeof(SalamanderBurn), typeof(VillagerNeeds));
            if (q.IsEmpty) return;
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in all)
            {
                if (em.GetComponentData<SalamanderBurn>(v).Until <= now) { em.RemoveComponent<SalamanderBurn>(v); continue; }
                VillagerNeeds n = em.GetComponentData<VillagerNeeds>(v);
                n.Health = math.max(0.05f, n.Health - VolcanoCreatureRules.SalamanderBurnPerSecond * dt);
                em.SetComponentData(v, n);
            }
        }

        /// <summary>O jato da fumarola: quem está em cima perde 10% (uma vez por jato).</summary>
        void Fumaroles(EntityManager em, in VolcanoSite site, double now)
        {
            foreach (Entity v in _people)
            {
                int3 feet = em.GetComponentData<VillagerBody>(v).Feet;
                for (int i = 0; i < site.Fumaroles.Length; i++)
                {
                    int3 f = site.Fumaroles[i];
                    if (!f.xz.Equals(feet.xz) || math.abs(feet.y - (f.y + 1)) > 1) continue;
                    if (!VolcanoLife.Jet(f, now, out _, Eruption.FumaroleFaster(em))) continue;
                    if (_jetHit.TryGetValue(v, out double last) && now - last < VolcanoCreatureRules.JetSeconds + 0.5) continue;
                    _jetHit[v] = now;
                    VillagerNeeds n = em.GetComponentData<VillagerNeeds>(v);
                    n.Health = math.max(0.05f, n.Health - VolcanoCreatureRules.JetHurt);
                    em.SetComponentData(v, n);
                }
            }
        }

        static void Regrow(EntityManager em, double now)
        {
            Entity colony = Colony.Ensure(em);
            if (!em.HasBuffer<SulfurRegrow>(colony)) return;
            DynamicBuffer<SulfurRegrow> b = em.GetBuffer<SulfurRegrow>(colony);
            for (int i = b.Length - 1; i >= 0; i--)
            {
                if (b[i].At > now) continue;
                int3 cell = b[i].Cell;
                b.RemoveAt(i);
                VoxelWorldBootstrap.RequestEdit(em, cell, BlockIds.Sulfur);
                b = em.GetBuffer<SulfurRegrow>(colony);
            }
        }
    }
}
