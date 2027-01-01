using System.Collections.Generic;
using Hearth.Fighting;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Um inimigo preso, lento ou cercado por uma magia. Curto: não vai para o save.</summary>
    [InternalBufferCapacity(4)]
    public struct SpellBind : IBufferElementData
    {
        public Entity Who, By;
        public Spell Spell;
        /// <summary>No relógio do jogo.</summary>
        public double Until;
        /// <summary>Quanto do passo dele sobra (0: preso no lugar).</summary>
        public float Pace;
        /// <summary>Não acerta ninguém.</summary>
        public bool Blind;
        /// <summary>Peso de dano por segundo.</summary>
        public float Hurt;
        public float3 Last;
    }

    /// <summary>Uma célula dos Espinheiros: barra os orcs como o muro de chamas, fere quem encosta, e cede.</summary>
    [InternalBufferCapacity(8)]
    public struct ThornCell : IBufferElementData
    {
        public int3 Cell;
        public double Until;
        /// <summary>Segundos de um orc batendo (uma parede de madeira tem <see cref="SiegeRules.WoodSeconds"/>).</summary>
        public float Health;
    }

    /// <summary>Pele de carvalho: defesa e pé firme até Until (relógio do jogo).</summary>
    public struct OakSkin : IComponentData
    {
        public double Until;
    }

    /// <summary>EXTRA-13, lote 3: Raízes aprisionadoras, Revoada, Pele de carvalho e Espinheiros.</summary>
    public static class DruidSpells
    {
        public const float RootsCost = 20f, RootsPrep = 1.5f, RootsReach = 12f, RootsRecharge = 15f, RootsRadius = 2f, RootsSeconds = 4f, RootsWeight = 0.5f, RootsSlow = 0.4f;
        public const int RootsEnemies = 2;
        public const float FlockCost = 25f, FlockPrep = 2f, FlockReach = 14f, FlockRecharge = 25f, FlockSeconds = 6f, FlockPace = 0.6f, FlockWeight = 0.2f;
        public const float OakCost = 25f, OakPrep = 1.5f, OakReach = 8f, OakRecharge = 30f, OakSeconds = 30f, OakDefense = 2f, OakBelow = 0.5f, OakUrgent = 0.3f, OakDanger = 3f;
        public const float ThornCost = 30f, ThornPrep = 2f, ThornReach = 10f, ThornRecharge = 40f, ThornSeconds = 25f, ThornWeight = 0.3f, ThornTouch = 1.6f;
        /// <summary>A madeira comum arde em 10 s; a dos Espinheiros, no dobro da pressa.</summary>
        public const float ThornBurnSeconds = 5f;

        static readonly List<SpellTarget> s_near = new List<SpellTarget>();
        static readonly List<int3> s_line = new List<int3>();

        static double Until(EntityManager em, double now, float seconds) => now + seconds * CombatClock.Rate(em);

        // ------------------------------------------------------------------ o que cada uma pede

        public static string NoTarget(EntityManager em, Spell s, Entity target, int3 cell, float3 at)
        {
            switch (s)
            {
                case Spell.Roots:
                    SpellTargets.Near(em, at, RootsRadius, s_near);
                    return s_near.Count > 0 ? null : "ninguém nesse círculo";
                case Spell.Flock:
                    return SpellTargets.Is(em, target, out _) ? null : "escolha um inimigo";
                case Spell.OakSkin:
                    return Friend(em, target) ? Alchemy.Active(em, target, Potion.Stoneskin) ? "já está com a pele de pedra" : null : "escolha alguém da vila";
                case Spell.Thorns:
                {
                    VoxelReader w = VoxelReader.Create(em);
                    return Nav.IsStandable(ref w, cell) ? null : "não há chão livre ali";
                }
                case Spell.SpiritPack:
                    return WildSpells.PackNoTarget(em, cell);
                default:
                    return null;
            }
        }

        public static bool Friend(EntityManager em, Entity v) => v != Entity.Null && em.Exists(v) && em.HasComponent<Villager>(v) && !em.HasComponent<Captive>(v)
            && !em.HasComponent<Away>(v) && !em.GetComponentData<Villager>(v).IsTrader;

        // ------------------------------------------------------------------ lançar

        public static void Cast(EntityManager em, Entity druid, Spell s, Entity target, int3 cell, float3 at, double now)
        {
            switch (s)
            {
                case Spell.Roots:
                    SpellTargets.Near(em, at, RootsRadius, s_near);
                    foreach (SpellTarget t in s_near)
                    {
                        SpellTargets.Hurt(em, t.E, RootsWeight, druid);
                        Bind(em, new SpellBind { Who = t.E, By = druid, Spell = s, Until = Until(em, now, RootsSeconds), Pace = t.Big ? RootsSlow : 0f, Last = t.At });
                    }
                    break;
                case Spell.Flock:
                    if (SpellTargets.Is(em, target, out SpellTarget one))
                        Bind(em, new SpellBind { Who = target, By = druid, Spell = s, Until = Until(em, now, FlockSeconds), Pace = FlockPace, Blind = true, Hurt = FlockWeight, Last = one.At });
                    break;
                case Spell.OakSkin:
                    var skin = new OakSkin { Until = Until(em, now, OakSeconds) };
                    if (em.HasComponent<OakSkin>(target)) em.SetComponentData(target, skin); else em.AddComponentData(target, skin);
                    break;
                case Spell.SpiritPack:
                    WildSpells.Pack(em, druid, cell, now);
                    break;
                case Spell.Tempest:
                    WildSpells.Storm(em, druid, at, now);
                    break;
                case Spell.Thorns:
                {
                    // Barreiras do mesmo tipo não se somam: a nova toma o lugar da antiga.
                    DynamicBuffer<ThornCell> thorns = Thorns(em);
                    thorns.Clear();
                    FireMages.WallCells(em.GetComponentData<VillagerBody>(druid).Position, cell, s_line);
                    foreach (int3 c in s_line) thorns.Add(new ThornCell { Cell = c, Until = Until(em, now, ThornSeconds), Health = SiegeRules.WoodSeconds });
                    break;
                }
            }
        }

        public static DynamicBuffer<ThornCell> Thorns(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            return em.HasBuffer<ThornCell>(colony) ? em.GetBuffer<ThornCell>(colony) : em.AddBuffer<ThornCell>(colony);
        }

        public static void Bind(EntityManager em, in SpellBind bind)
        {
            Entity colony = Colony.Ensure(em);
            DynamicBuffer<SpellBind> all = em.HasBuffer<SpellBind>(colony) ? em.GetBuffer<SpellBind>(colony) : em.AddBuffer<SpellBind>(colony);
            for (int i = 0; i < all.Length; i++)
                if (all[i].Who == bind.Who && all[i].Spell == bind.Spell) { all[i] = bind; return; }
            all.Add(bind);
        }

        /// <summary>Tira tudo o que as magias deixaram preso ou de pé (as capturas começam limpas).</summary>
        public static void Clear(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            if (em.HasBuffer<SpellBind>(colony)) em.GetBuffer<SpellBind>(colony).Clear();
            Thorns(em).Clear();
            using (var q = em.CreateEntityQuery(typeof(SpiritWolf))) em.DestroyEntity(q);
            using (var q = em.CreateEntityQuery(typeof(StormCloud))) em.DestroyEntity(q);
            using (var q = em.CreateEntityQuery(typeof(PhoenixHeal))) em.DestroyEntity(q);
        }

        /// <summary>Cercado pela Revoada: não acerta ninguém.</summary>
        public static bool Blind(EntityManager em, Entity e)
        {
            Entity colony = Colony.Ensure(em);
            if (!em.HasBuffer<SpellBind>(colony)) return false;
            foreach (SpellBind b in em.GetBuffer<SpellBind>(colony, true)) if (b.Blind && b.Who == e) return true;
            return false;
        }

        /// <summary>A defesa da Pele de carvalho (não soma com a poção Pele de pedra).</summary>
        public static float OakDefenseOf(EntityManager em, Entity v) => HasOak(em, v) ? OakDefense : 0f;

        public static bool HasOak(EntityManager em, Entity v) => em.HasComponent<OakSkin>(v);

        // ------------------------------------------------------------------ sozinho

        /// <summary>O círculo que pega mais inimigos ao alcance (dois ou mais).</summary>
        public static bool BestRoots(EntityManager em, float3 from, out int3 cell)
        {
            cell = default;
            var all = new List<SpellTarget>();
            SpellTargets.Near(em, from, RootsReach, all);
            int best = RootsEnemies - 1;
            foreach (SpellTarget t in all)
            {
                int n = 0;
                foreach (SpellTarget o in all) if (math.distance(o.At, t.At) <= RootsRadius + o.Radius) n++;
                if (n <= best) continue;
                best = n;
                cell = (int3)math.floor(t.At);
            }
            return best >= RootsEnemies;
        }

        /// <summary>Quem atira de longe; sem nenhum, um chefe.</summary>
        public static bool BestFlock(EntityManager em, float3 from, out Entity target)
        {
            target = Entity.Null;
            SpellTargets.Near(em, from, FlockReach, s_near);
            foreach (SpellTarget t in s_near)
            {
                if (Blind(em, t.E)) continue;
                if (em.HasComponent<FighterStats>(t.E) && em.GetComponentData<FighterStats>(t.E).Reach > 4f) { target = t.E; return true; }
                if (t.Big && target == Entity.Null && em.HasComponent<Raider>(t.E)) target = t.E;
            }
            return target != Entity.Null;
        }

        /// <summary>O mais ferido da vila (abaixo da metade) com um inimigo em cima. <paramref name="urgent"/>: abaixo
        /// de 30%, quando a reserva deixa de valer.</summary>
        public static bool BestOak(EntityManager em, float3 from, out Entity target, out bool urgent) => Worst(em, from, OakReach, false, out target, out urgent);

        /// <summary>O mesmo para a Égide do Mago.</summary>
        public static bool BestAegis(EntityManager em, float3 from, out Entity target, out bool urgent) => Worst(em, from, FireSpells.AegisReach, true, out target, out urgent);

        static bool Worst(EntityManager em, float3 from, float reach, bool aegis, out Entity target, out bool urgent)
        {
            target = Entity.Null;
            float worst = OakBelow;
            using var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerBody), typeof(VillagerNeeds));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in all)
            {
                float health = em.GetComponentData<VillagerNeeds>(v).Health;
                float3 at = em.GetComponentData<VillagerBody>(v).Position;
                if (health >= worst || math.distance(at, from) > reach || em.HasComponent<KnockedOut>(v)) continue;
                if (aegis ? em.HasComponent<AshAegis>(v) || !Friend(em, v) : HasOak(em, v) || NoTarget(em, Spell.OakSkin, v, default, at) != null) continue;
                SpellTargets.Near(em, at, OakDanger, s_near);
                if (s_near.Count == 0) continue;
                worst = health;
                target = v;
            }
            urgent = worst < OakUrgent;
            return target != Entity.Null;
        }
    }

    /// <summary>
    /// O que as magias deixam no mundo, depois de todos se mexerem: quem está preso volta ao lugar, quem está
    /// lento perde parte do passo, a Revoada bica, os Espinheiros ferem e cedem, a Pele de carvalho acaba.
    /// </summary>
    [UpdateInGroup(typeof(SimulationSystemGroup), OrderLast = true)]
    public partial class SpellFieldSystem : SystemBase
    {
        readonly List<SpellTarget> _near = new List<SpellTarget>();

        EntityQuery _skins, _shields, _hearts, _wolves, _clouds, _heals;

        protected override void OnCreate()
        {
            _skins = GetEntityQuery(ComponentType.ReadOnly<OakSkin>());
            _shields = GetEntityQuery(ComponentType.ReadOnly<AshAegis>());
            _hearts = GetEntityQuery(ComponentType.ReadOnly<ForgeHeart>());
            _wolves = GetEntityQuery(ComponentType.ReadOnly<SpiritWolf>());
            _clouds = GetEntityQuery(ComponentType.ReadOnly<StormCloud>());
            _heals = GetEntityQuery(ComponentType.ReadOnly<PhoenixHeal>());
            RequireForUpdate<WorldTime>();
        }

        protected override void OnUpdate()
        {
            EntityManager em = EntityManager;
            Entity colony = Colony.Ensure(em);
            float dt = em.GetComponentData<ColonyClock>(colony).DeltaTime(SystemAPI.Time.DeltaTime);
            if (dt <= 0f) return;
            double now = em.GetComponentData<WorldTime>(colony).Seconds;
            Binds(em, colony, dt, now);
            Thorns(em, colony, dt, now);
            if (!_wolves.IsEmpty) WildSpells.Prowl(em, _wolves, dt, now);
            if (!_clouds.IsEmpty) WildSpells.Rain(em, _clouds, now);
            if (!_heals.IsEmpty) FireSpells.Heal(em, _heals, dt, now);
            if (!_skins.IsEmpty)
            {
                using var skins = _skins.ToEntityArray(Allocator.Temp);
                foreach (Entity v in skins) if (em.GetComponentData<OakSkin>(v).Until <= now) em.RemoveComponent<OakSkin>(v);
            }
            if (!_shields.IsEmpty)
            {
                using var shields = _shields.ToEntityArray(Allocator.Temp);
                foreach (Entity v in shields) if (em.GetComponentData<AshAegis>(v).Until <= now || em.GetComponentData<AshAegis>(v).Charges == 0) em.RemoveComponent<AshAegis>(v);
            }
            if (!_hearts.IsEmpty)
            {
                using var hearts = _hearts.ToEntityArray(Allocator.Temp);
                foreach (Entity f in hearts) if (em.GetComponentData<ForgeHeart>(f).Until <= now) em.RemoveComponent<ForgeHeart>(f);
            }
        }

        static void Binds(EntityManager em, Entity colony, float dt, double now)
        {
            if (!em.HasBuffer<SpellBind>(colony)) return;
            int count = em.GetBuffer<SpellBind>(colony).Length;
            for (int i = count - 1; i >= 0; i--)
            {
                SpellBind b = em.GetBuffer<SpellBind>(colony)[i];
                if (b.Until <= now || !SpellTargets.Is(em, b.Who, out SpellTarget t)) { em.GetBuffer<SpellBind>(colony).RemoveAt(i); continue; }
                float3 step = t.At - b.Last;
                if (math.lengthsq(step) < 9f) // mais que isso não foi passo: ele foi posto noutro lugar
                {
                    float3 at = b.Pace <= 0f ? b.Last : new float3(math.lerp(b.Last.xz, t.At.xz, b.Pace), t.At.y).xzy;
                    if (math.lengthsq(at - t.At) > 1e-8f) SpellTargets.Move(em, b.Who, at);
                    b.Last = at;
                }
                else b.Last = t.At;
                if (b.Hurt > 0f) SpellTargets.Hurt(em, b.Who, b.Hurt * dt, b.By);
                DynamicBuffer<SpellBind> all = em.GetBuffer<SpellBind>(colony);
                all[i] = b;
            }
        }

        void Thorns(EntityManager em, Entity colony, float dt, double now)
        {
            if (!em.HasBuffer<ThornCell>(colony) || em.GetBuffer<ThornCell>(colony).Length == 0) return;
            using NativeArray<ThornCell> all = em.GetBuffer<ThornCell>(colony).ToNativeArray(Allocator.Temp);
            float3 middle = VillagerBody.Centre(all[all.Length / 2].Cell);
            SpellTargets.Near(em, middle, all.Length + DruidSpells.ThornTouch, _near);
            bool lavaKnown = Lava.TryState(em, out LavaState lava);
            var left = new NativeList<ThornCell>(all.Length, Allocator.Temp);
            var stung = new HashSet<Entity>();
            foreach (ThornCell cell in all)
            {
                ThornCell c = cell;
                float3 at = VillagerBody.Centre(c.Cell);
                foreach (SpellTarget t in _near)
                {
                    if (math.distance(t.At, at) > DruidSpells.ThornTouch + t.Radius - 0.5f) continue;
                    c.Health -= dt * (t.Big ? SiegeRules.ChiefFactor : 1f);
                    if (stung.Add(t.E)) SpellTargets.Hurt(em, t.E, DruidSpells.ThornWeight * dt, Entity.Null);
                }
                if (FireMages.WallAt(em, c.Cell, now) || lavaKnown && Burning(lava, c.Cell)) c.Health -= dt * SiegeRules.WoodSeconds / DruidSpells.ThornBurnSeconds;
                if (c.Health > 0f && c.Until > now) left.Add(c);
            }
            DynamicBuffer<ThornCell> kept = em.GetBuffer<ThornCell>(colony);
            kept.Clear();
            kept.AddRange(left.AsArray());
            left.Dispose();
        }

        static bool Burning(in LavaState lava, int3 cell)
        {
            for (int k = 0; k < 7; k++)
            {
                int3 c = cell + (k == 0 ? int3.zero : k == 1 ? new int3(0, -1, 0) : k == 2 ? new int3(1, 0, 0) : k == 3 ? new int3(-1, 0, 0) : k == 4 ? new int3(0, 0, 1) : k == 5 ? new int3(0, 0, -1) : new int3(0, 1, 0));
                if (lava.Burning.ContainsKey(c) || lava.Cells.ContainsKey(c)) return true;
            }
            return false;
        }
    }

    /// <summary>O que as magias deixaram no mundo, com o prazo de cada coisa.</summary>
    [System.Serializable]
    public class SpellFieldSave
    {
        [System.Serializable] public class ThornDto { public int x, y, z; public double until; public float health; }
        [System.Serializable] public class SkinDto { public int id; public double until; }
        public List<ThornDto> thorns = new List<ThornDto>();
        public List<SkinDto> skins = new List<SkinDto>();
        [System.Serializable] public class ShieldDto { public int id, charges; public double until; public float heading; }
        [System.Serializable] public class HeartDto { public int x, y, z; public double until; public bool paid; }
        public List<ShieldDto> shields = new List<ShieldDto>();
        public List<HeartDto> hearts = new List<HeartDto>();
        [System.Serializable] public class WolfDto { public UnityEngine.Vector3 at; public float heading, health; public double born, until; public int by, side; }
        [System.Serializable] public class CloudDto { public UnityEngine.Vector3 centre, mark; public double until, next, falls; public uint seed; public int bolt, by; }
        public List<WolfDto> wolves = new List<WolfDto>();
        public List<CloudDto> clouds = new List<CloudDto>();
        [System.Serializable] public class HealDto { public UnityEngine.Vector3 at; public double starts, until; }
        public List<HealDto> heals = new List<HealDto>();

        public static SpellFieldSave Capture(EntityManager em)
        {
            var save = new SpellFieldSave();
            foreach (ThornCell c in DruidSpells.Thorns(em)) save.thorns.Add(new ThornDto { x = c.Cell.x, y = c.Cell.y, z = c.Cell.z, until = c.Until, health = c.Health });
            using var q = em.CreateEntityQuery(typeof(OakSkin), typeof(Villager));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in all) save.skins.Add(new SkinDto { id = em.GetComponentData<Villager>(v).Id, until = em.GetComponentData<OakSkin>(v).Until });
            using var q2 = em.CreateEntityQuery(typeof(AshAegis), typeof(Villager));
            using var shields = q2.ToEntityArray(Allocator.Temp);
            foreach (Entity v in shields)
            {
                AshAegis a = em.GetComponentData<AshAegis>(v);
                save.shields.Add(new ShieldDto { id = em.GetComponentData<Villager>(v).Id, charges = a.Charges, until = a.Until, heading = a.Heading });
            }
            using var q3 = em.CreateEntityQuery(typeof(ForgeHeart), typeof(MechanicalPart));
            using var hearts = q3.ToEntityArray(Allocator.Temp);
            foreach (Entity f in hearts)
            {
                ForgeHeart h = em.GetComponentData<ForgeHeart>(f);
                int3 at = em.GetComponentData<MechanicalPart>(f).Anchor;
                save.hearts.Add(new HeartDto { x = at.x, y = at.y, z = at.z, until = h.Until, paid = h.Paid });
            }
            int Id(Entity v) => em.Exists(v) && em.HasComponent<Villager>(v) ? em.GetComponentData<Villager>(v).Id : 0;
            using var q4 = em.CreateEntityQuery(typeof(SpiritWolf));
            using var wolves = q4.ToComponentDataArray<SpiritWolf>(Allocator.Temp);
            foreach (SpiritWolf w in wolves) save.wolves.Add(new WolfDto { at = w.Position, heading = w.Heading, health = w.Health, born = w.Born, until = w.Until, by = Id(w.By), side = w.Side });
            using var q5 = em.CreateEntityQuery(typeof(StormCloud));
            using var clouds = q5.ToComponentDataArray<StormCloud>(Allocator.Temp);
            foreach (StormCloud c in clouds) save.clouds.Add(new CloudDto { centre = c.Centre, mark = c.Mark, until = c.Until, next = c.Next, falls = c.Falls, seed = c.Seed, bolt = c.Bolt, by = Id(c.By) });
            using var q6 = em.CreateEntityQuery(typeof(PhoenixHeal));
            using var heals = q6.ToComponentDataArray<PhoenixHeal>(Allocator.Temp);
            foreach (PhoenixHeal h in heals) save.heals.Add(new HealDto { at = h.At, starts = h.Starts, until = h.Until });
            return save;
        }

        /// <summary>Depois dos aldeões e das peças.</summary>
        public static void Restore(EntityManager em, SpellFieldSave save)
        {
            if (save == null) return;
            DynamicBuffer<ThornCell> thorns = DruidSpells.Thorns(em);
            thorns.Clear();
            foreach (ThornDto t in save.thorns) thorns.Add(new ThornCell { Cell = new int3(t.x, t.y, t.z), Until = t.until, Health = t.health });
            foreach (SkinDto s in save.skins)
            {
                Entity v = ColonyLog.Find(em, s.id);
                if (v != Entity.Null && em.Exists(v)) em.AddComponentData(v, new OakSkin { Until = s.until });
            }
            foreach (ShieldDto s in save.shields)
            {
                Entity v = ColonyLog.Find(em, s.id);
                if (v != Entity.Null && em.Exists(v)) em.AddComponentData(v, new AshAegis { Until = s.until, Charges = (byte)s.charges, Heading = s.heading });
            }
            foreach (WolfDto w in save.wolves)
            {
                Entity e = em.CreateEntity(typeof(SpiritWolf), typeof(SpiritStep));
                em.SetComponentData(e, new SpiritWolf { Position = w.at, Heading = w.heading, Health = w.health, Born = w.born, Until = w.until, By = ColonyLog.Find(em, w.by), Side = (byte)w.side });
            }
            foreach (CloudDto c in save.clouds)
                em.SetComponentData(em.CreateEntity(typeof(StormCloud)), new StormCloud { Centre = c.centre, Mark = c.mark, Until = c.until, Next = c.next, Falls = c.falls, Seed = c.seed, Bolt = c.bolt, By = ColonyLog.Find(em, c.by), StruckAt = -1e9 });
            foreach (HealDto h in save.heals) em.SetComponentData(em.CreateEntity(typeof(PhoenixHeal)), new PhoenixHeal { At = h.at, Starts = h.starts, Until = h.until });
            foreach (HeartDto h in save.hearts)
            {
                Entity f = MechanicsApi.PartAt(em, new int3(h.x, h.y, h.z));
                if (f != Entity.Null) em.AddComponentData(f, new ForgeHeart { Until = h.until, Paid = h.paid });
            }
        }
    }
}
