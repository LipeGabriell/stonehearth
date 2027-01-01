using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// EXTRA-13 do lado dos aldeões: o preparo de cada magia (parado, e perdido se algo o interrompe), a ordem
    /// do jogador que passa na frente do trabalho, e o que o Druida e o Mago fazem sozinhos no automático: o
    /// urgente a cada meio segundo, o resto na hora de escolher o que fazer.
    /// </summary>
    public partial class VillagerSystem
    {
        /// <summary>Quanto o alvo pode se afastar antes de o preparo começar, e enquanto ele dura (blocos).</summary>
        const float CastSlack = 1f, CastSlip = 4f;
        /// <summary>Até onde o Druida olha por uma fera em cima de alguém.</summary>
        const float CalmLook = 20f;

        EntityQuery _castingQuery, _casterQuery;
        bool _magicQueries;
        double _nextMagic;
        readonly List<int3> _wallLine = new List<int3>();

        // ------------------------------------------------------------------ o preparo

        void StartCast(Entity v, Spell spell, in VillagerTask task)
        {
            var c = new SpellCasting { Spell = spell, Cell = task.Target, Target = task.Entity, Prep = Spells.Def(spell).Prep };
            if (EntityManager.HasComponent<SpellCasting>(v)) EntityManager.SetComponentData(v, c);
            else EntityManager.AddComponentData(v, c);
            if (!IsForm(spell)) SpellTraces.Begin(EntityManager, v, spell, task.Target, task.Entity, c.Prep);
        }

        /// <summary>As formas têm a transformação delas, não a cena das magias.</summary>
        static bool IsForm(Spell s) => s is Spell.WolfForm or Spell.BearForm or Spell.DeerForm or Spell.OwlForm;

        /// <summary>Mais um quadro de preparo; true quando a magia sai.</summary>
        bool KeepCasting(Entity v)
        {
            EntityManager em = EntityManager;
            if (!em.HasComponent<SpellCasting>(v)) return true;
            SpellCasting c = em.GetComponentData<SpellCasting>(v);
            c.Elapsed += _dt;
            if (c.Elapsed < c.Prep) { em.SetComponentData(v, c); return false; }
            em.RemoveComponent<SpellCasting>(v);
            SpellTraces.Strike(em, v);
            return true;
        }

        static bool IsCasting(TaskKind kind) => kind == TaskKind.DruidPower || kind == TaskKind.MagePower;

        // ------------------------------------------------------------------ todo quadro

        void MagicFrame()
        {
            EntityManager em = EntityManager;
            if (!_magicQueries)
            {
                _magicQueries = true;
                _castingQuery = em.CreateEntityQuery(typeof(SpellCasting), typeof(Villager), typeof(VillagerTask));
                _casterQuery = em.CreateEntityQuery(new EntityQueryDesc
                {
                    All = new[] { ComponentType.ReadOnly<Villager>(), ComponentType.ReadOnly<VillagerTask>(), ComponentType.ReadOnly<VillagerBody>() },
                    Any = new[] { ComponentType.ReadOnly<Druid>(), ComponentType.ReadOnly<FireMage>() },
                });
            }
            SpellTraces.Tick(em, _dt);
            // Quem caiu, foi levado ou empurrado no meio do preparo perde a magia.
            if (!_castingQuery.IsEmpty)
            {
                using NativeArray<Entity> casting = _castingQuery.ToEntityArray(Allocator.Temp);
                foreach (Entity v in casting)
                    if (!CanDirect(em, v) || em.HasComponent<Disarmed>(v) || !IsCasting(em.GetComponentData<VillagerTask>(v).Kind))
                        Spells.Lost(em, v);
            }
            if (_casterQuery.IsEmpty) return;
            bool look = _now >= _nextMagic;
            if (look) _nextMagic = _now + 0.5;
            using NativeArray<Entity> casters = _casterQuery.ToEntityArray(Allocator.Temp);
            foreach (Entity v in casters)
            {
                if (look && em.HasComponent<Druid>(v)) EndAutoForm(v);
                if (!CanDirect(em, v) || em.HasComponent<SpellCasting>(v)) continue;
                bool ordered = em.HasComponent<DruidOrder>(v) || em.HasComponent<MageOrder>(v);
                if (!ordered && look) ordered = em.HasComponent<Druid>(v) ? DruidUrgent(v) : MageUrgent(v);
                if (ordered) MakeWay(v);
            }
        }

        /// <summary>Uma ordem de magia: larga o que fazia (menos o que não se larga no meio) e decide já.</summary>
        void MakeWay(Entity v)
        {
            EntityManager em = EntityManager;
            VillagerTask task = em.GetComponentData<VillagerTask>(v);
            if (task.Kind == TaskKind.None) { _think.Remove(v); return; }
            if (IsCasting(task.Kind) || task.Kind is TaskKind.TendStall or TaskKind.Craft or TaskKind.Sleep or TaskKind.Eat or TaskKind.HelpUp or TaskKind.Rite) return;
            if (task.Kind == TaskKind.Haul) Release(task.Entity, v);
            if (task.Kind == TaskKind.BuildObject) UnreserveObject(task.Entity, v);
            Finish(v);
            em.SetComponentData(v, new PathState());
            _think.Remove(v);
            _urgent.Add(v);
        }

        // ------------------------------------------------------------------ sozinho, na hora do aperto

        bool UnderAttack(Entity v) => _raid || EntityManager.HasComponent<RaidWarning>(_colony) || LocalEnemyFor(v);

        /// <summary>A fera em cima de alguém; no ataque, a forma liberada mais forte; no aviso, à noite, a coruja.</summary>
        bool DruidUrgent(Entity v)
        {
            EntityManager em = EntityManager;
            Druid d = em.GetComponentData<Druid>(v);
            if (d.Silenced || d.Form != DruidForm.Human) return false;
            float3 at = em.GetComponentData<VillagerBody>(v).Position;
            if (_localEnemies.Count > 0 && Spells.AutoReady(em, v, Spell.Calm, _now))
            {
                Entity beast = Entity.Null;
                float best = CalmLook * CalmLook;
                foreach (Entity e in _localEnemies)
                {
                    if (!em.Exists(e) || Druids.CalmTarget(em, e) != null) continue;
                    WildAnimal a = em.GetComponentData<WildAnimal>(e);
                    float far = math.distancesq(a.Position, at);
                    if (!Druids.Calmed(a, _now) && far < best) { best = far; beast = e; }
                }
                if (beast != Entity.Null) return GiveDruid(v, DruidPower.Calm, beast, default);
            }
            if (UnderAttack(v))
            {
                // Dois inimigos ou mais juntos, magia; um só, a forma (mais abaixo).
                if (Spells.Mode(em, v, Spell.OakSkin) == SpellMode.Auto && DruidSpells.BestOak(em, at, out Entity friend, out bool dying) && Spells.AutoReady(em, v, Spell.OakSkin, _now, dying))
                    return GiveDruid(v, DruidPower.OakSkin, friend, default);
                if (Spells.AutoReady(em, v, Spell.Tempest, _now) && WildSpells.BestStorm(em, at, out int3 storm)) return GiveDruid(v, DruidPower.Storm, Entity.Null, storm);
                if (Spells.AutoReady(em, v, Spell.SpiritPack, _now) && WildSpells.BestPack(em, at, out int3 pack)) return GiveDruid(v, DruidPower.Pack, Entity.Null, pack);
                if (Spells.AutoReady(em, v, Spell.Roots, _now) && DruidSpells.BestRoots(em, at, out int3 tangle)) return GiveDruid(v, DruidPower.Roots, Entity.Null, tangle);
                if (Spells.AutoReady(em, v, Spell.Flock, _now) && DruidSpells.BestFlock(em, at, out Entity foe)) return GiveDruid(v, DruidPower.Flock, foe, default);
                if (Spells.AutoReady(em, v, Spell.Thorns, _now) && DruidSpells.Thorns(em).Length == 0 && WallSpot(at, DruidSpells.ThornReach, out int3 hedge))
                    return GiveDruid(v, DruidPower.Thorns, Entity.Null, hedge);
            }
            else return false;
            if (Spells.AutoReady(em, v, Spell.BearForm, _now)) return GiveDruid(v, DruidPower.Bear, Entity.Null, default);
            if (Spells.AutoReady(em, v, Spell.WolfForm, _now)) return GiveDruid(v, DruidPower.Wolf, Entity.Null, default);
            if (!_raid && _time.IsNight && Spells.AutoReady(em, v, Spell.OwlForm, _now))
                return GiveDruid(v, DruidPower.Owl, Entity.Null, Defense.RallyPoint(em, HomeOf(v)));
            return false;
        }

        bool GiveDruid(Entity v, DruidPower power, Entity target, int3 cell)
        {
            var order = new DruidOrder { Power = power, Target = target, Cell = cell, Auto = true };
            if (EntityManager.HasComponent<DruidOrder>(v)) EntityManager.SetComponentData(v, order);
            else EntityManager.AddComponentData(v, order);
            return true;
        }

        /// <summary>Virou bicho sozinho: quando o motivo passa, volta a ser gente.</summary>
        void EndAutoForm(Entity v)
        {
            EntityManager em = EntityManager;
            Druid d = em.GetComponentData<Druid>(v);
            if (!d.AutoForm || d.Form == DruidForm.Human || em.HasComponent<Captive>(v)) return;
            bool still = d.Form == DruidForm.Deer ? em.HasComponent<OnJourney>(v)
                : d.Form == DruidForm.Owl ? !_raid && em.HasComponent<RaidWarning>(_colony)
                : UnderAttack(v);
            if (!still) Druids.Become(em, v, DruidForm.Human);
        }

        /// <summary>O muro de chamas entre ele e três inimigos ou mais, se não corta ninguém da vila.</summary>
        bool MageUrgent(Entity v)
        {
            EntityManager em = EntityManager;
            float3 here = em.GetComponentData<VillagerBody>(v).Position;
            if (Spells.AutoReady(em, v, Spell.EmberStep, _now) && FireSpells.BestStep(em, here, out int3 away)) return GiveMage(v, MagePower.Step, away);
            if (Spells.Mode(em, v, Spell.AshAegis) == SpellMode.Auto && DruidSpells.BestAegis(em, here, out Entity friend, out bool dying) && Spells.AutoReady(em, v, Spell.AshAegis, _now, dying))
                return GiveMage(v, MagePower.Aegis, em.GetComponentData<VillagerBody>(friend).Feet, friend);
            if (Spells.Mode(em, v, Spell.Phoenix) == SpellMode.Auto && FireSpells.BestPhoenix(em, here, out int3 flight, out int3 rest, out bool falling) && Spells.AutoReady(em, v, Spell.Phoenix, _now, falling))
            {
                FireSpells.SetRest(em, v, rest);
                return GiveMage(v, MagePower.Phoenix, flight);
            }
            if (Spells.AutoReady(em, v, Spell.FireLance, _now) && FireSpells.BestLance(em, here, out int3 lance)) return GiveMage(v, MagePower.Lance, lance);
            if (!Spells.AutoReady(em, v, Spell.FireWall, _now)) return false;
            if (em.HasBuffer<FireWallCell>(_colony) && em.GetBuffer<FireWallCell>(_colony).Length > 0) return false;
            if (!WallSpot(here, MageRules.WallReach, out int3 cell) || Spells.NearVillageWood(em, Spell.FireWall, here, cell)) return false;
            return GiveMage(v, MagePower.Wall, cell);
        }

        /// <summary>Onde erguer uma barreira entre ele e três inimigos ou mais, sem cortar ninguém da vila.</summary>
        bool WallSpot(float3 at, float reach, out int3 cell)
        {
            EntityManager em = EntityManager;
            cell = default;
            using var q = em.CreateEntityQuery(typeof(Raider));
            if (q.IsEmpty) return false;
            using var raiders = q.ToComponentDataArray<Raider>(Allocator.Temp);
            int coming = 0;
            float near = float.MaxValue;
            float3 first = default;
            foreach (Raider r in raiders)
            {
                float far = math.distance(r.Position, at);
                if (r.Health <= 0f || r.State != RaiderState.Approach || far > reach) continue;
                coming++;
                if (far < near) { near = far; first = r.Position; }
            }
            if (coming < Spells.WallEnemies || near < 4f) return false;
            float3 half = math.lerp(at, first, 0.5f);
            if (!Nav.TryStandNear(ref _w, (int2)math.floor(half.xz), (int)math.floor(half.y), 3, out cell)) return false;
            // Ninguém da vila na linha nem do lado de lá dela.
            float2 way = math.normalizesafe(first.xz - at.xz);
            using var folk = em.CreateEntityQuery(typeof(Villager), typeof(VillagerBody));
            using var bodies = folk.ToComponentDataArray<VillagerBody>(Allocator.Temp);
            foreach (VillagerBody b in bodies)
                if (math.distance(b.Position, first) < reach && math.dot(b.Position.xz - ((float3)cell).xz, way) > -1.5f) return false;
            return true;
        }

        bool GiveMage(Entity v, MagePower power, int3 cell, Entity target = default)
        {
            var order = new MageOrder { Power = power, Target = cell, TargetEntity = target };
            if (EntityManager.HasComponent<MageOrder>(v)) EntityManager.SetComponentData(v, order);
            else EntityManager.AddComponentData(v, order);
            return true;
        }

        // ------------------------------------------------------------------ sozinho, em paz

        /// <summary>O canteiro mais atrasado; a mancha onde ele está.</summary>
        bool DruidIdle(Entity v)
        {
            EntityManager em = EntityManager;
            if (_raid) return false;
            if (Spells.AutoReady(em, v, Spell.Grow, _now) && MostBehindField(v, out Entity field))
            {
                Begin(v, new VillagerTask { Kind = TaskKind.DruidPower, Index = (int)DruidPower.Grow, Entity = field }, "fazendo crescer a lavoura");
                return true;
            }
            if (Swamps.Exists(em) && Spells.AutoReady(em, v, Spell.HealLand, _now))
            {
                int3 feet = em.GetComponentData<VillagerBody>(v).Feet;
                if (Swamps.InBlight(em, VillagerBody.Centre(feet)))
                {
                    Begin(v, new VillagerTask { Kind = TaskKind.DruidPower, Index = (int)DruidPower.HealLand, Target = feet }, "curando a terra");
                    return true;
                }
            }
            return false;
        }

        /// <summary>A lava que chega perto da madeira da vila; a boca adormecida ao lado; o dragão, no ninho.</summary>
        bool MageIdle(Entity v)
        {
            EntityManager em = EntityManager;
            if (!em.HasComponent<FireMage>(v) || CoolingDown(v, TaskKind.MagePower)) return false;
            bool cool = Spells.AutoReady(em, v, Spell.CoolLava, _now), call = Spells.AutoReady(em, v, Spell.CallLava, _now),
                calm = Spells.AutoReady(em, v, Spell.CalmDragon, _now);
            if (!cool && !call && !calm) return false;
            _needCooldown[(v, TaskKind.MagePower)] = _now + 5.0;
            float3 at = em.GetComponentData<VillagerBody>(v).Position;
            if (calm)
            {
                DragonData d = Dragon.State(em);
                if (d.Alive && !d.InAir && d.Ire > 0f && d.Ire < DragonRules.AngryAt && FireMages.InNest(em, v))
                { BeginMage(v, MagePower.Calm, (int3)math.floor(at)); return true; }
            }
            if ((cool || call) && Lava.TryState(em, out LavaState lava))
            {
                if (cool)
                    foreach (int3 c in lava.Active)
                        if (math.distance((float3)c, at) <= MageRules.CoolReach && WoodBeside(c)) { BeginMage(v, MagePower.Cool, c); return true; }
                if (call)
                    for (int i = 0; i < lava.Vents.Length; i++)
                    {
                        LavaVent vent = lava.Vents[i];
                        if (vent.Open(_now) || math.distance((float3)vent.Voxel, at) > MageRules.CallReach) continue;
                        if (Spells.NearVillageWood(em, Spell.CallLava, at, vent.Voxel)) continue;
                        BeginMage(v, MagePower.Call, vent.Voxel);
                        return true;
                    }
            }
            return false;
        }

        void BeginMage(Entity v, MagePower power, int3 cell) =>
            Begin(v, new VillagerTask { Kind = TaskKind.MagePower, Index = (int)power, Target = cell },
                "o Mago vai lançar " + Spells.Def(Spells.Of(power)).Name.ToLowerInvariant());

        bool WoodBeside(int3 lava)
        {
            for (int y = -Spells.FireMargin; y <= Spells.FireMargin; y++)
            for (int z = -Spells.FireMargin; z <= Spells.FireMargin; z++)
            for (int x = -Spells.FireMargin; x <= Spells.FireMargin; x++)
                if (Spells.VillageWood(_w.Block(lava + new int3(x, y, z)))) return true;
            return false;
        }
    }
}
