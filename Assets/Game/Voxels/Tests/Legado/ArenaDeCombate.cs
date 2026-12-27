using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Person = Hearth.Voxels.Tests.LegacyCombat.Person;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// Um chão aberto de pedra (y 85, x 16..47, z 16..31) com relógio fixo e só os sistemas de luta que
    /// a cena pede. O VillagerSystem não roda: cada pessoa fica onde a cena a pôs, e o que se mede é a
    /// luta. Os ids dos aldeões são dados pela cena (o contador do jogo é do processo inteiro e mudaria
    /// de uma rodada para a outra).
    /// </summary>
    public sealed class ArenaDeCombate : System.IDisposable
    {
        public const int Floor = 85;
        public readonly Unity.Entities.World World;
        public EntityManager Em => World.EntityManager;
        public readonly float Dt;
        readonly SystemHandle _streaming, _edit, _water, _lava;
        readonly MechanicsSystem _mechanics;
        readonly LavaFireSystem _fire;
        readonly List<SystemBase> _fights = new List<SystemBase>();
        int _nextId = 101;

        public ArenaDeCombate(string name, float dt)
        {
            Dt = dt;
            World = new Unity.Entities.World(name);
            World.CreateSystem<BlockRegistrySystem>();
            _streaming = World.CreateSystem<SubchunkStreamingSystem>();
            _edit = World.CreateSystem<VoxelEditSystem>();
            _water = World.CreateSystem<WaterSimulationSystem>();
            _lava = World.CreateSystem<LavaSimulationSystem>();
            _mechanics = World.CreateSystemManaged<MechanicsSystem>();
            _fire = World.CreateSystemManaged<LavaFireSystem>();
            VoxelWorldConfig config = VoxelWorldBootstrap.DefaultConfig(5);
            config.WorldSizeInColumns = new int2(4, 4);
            VoxelWorldBootstrap.CreateWorld(Em, config);
            Entity colony = Colony.Ensure(Em);
            Colony.SetClock(Em, new ColonyClock { FixedDeltaTime = dt, TimeScale = 1f, CalendarRate = WorldTime.DefaultCalendarRate });
            Em.AddComponentData(colony, new ColonyRules { VillagersDoTheWork = true });
            Em.AddComponentData(colony, new ColonyBanner { Cell = new int3(24, Floor, 24) });
            using (var q = Em.CreateEntityQuery(typeof(LavaSettings)))
            {
                LavaSettings s = q.GetSingleton<LavaSettings>();
                s.FixedStepsPerUpdate = 1;
                q.SetSingleton(s);
            }
            for (int sx = 1; sx <= 2; sx++) VoxelWorldBootstrap.RequestLoad(Em, new int3(sx, 5, 1));
            Terreno();
            for (int x = 16; x <= 47; x++)
            for (int z = 16; z <= 31; z++)
            {
                Bloco(new int3(x, Floor - 1, z), BlockIds.Stone);
                for (int y = Floor; y <= 95; y++) Bloco(new int3(x, y, z), BlockIds.Air);
            }
            Terreno();
            for (int x = 16; x <= 47; x++)
            for (int z = 16; z <= 31; z++)
            for (int y = Floor - 1; y <= 95; y++)
                VoxelWorldBootstrap.RequestWater(Em, new int3(x, y, z), 0);
            Terreno();
            Hora(2, 10f);
        }

        public double Now => Em.GetComponentData<WorldTime>(Colony.Ensure(Em)).Seconds;
        public void Hora(int day, float hour) =>
            Em.SetComponentData(Colony.Ensure(Em), new WorldTime { Seconds = (day - 1) * (double)WorldTime.DayLength + hour * (WorldTime.DayLength / 24.0) });

        /// <summary>Um sistema de luta que passa a rodar a cada passo, na ordem em que foi pedido.</summary>
        public T Luta<T>() where T : SystemBase, new()
        {
            T system = World.CreateSystemManaged<T>();
            _fights.Add(system);
            return system;
        }

        public void Bloco(int3 cell, ushort block) => VoxelWorldBootstrap.RequestEdit(Em, cell, block);

        public void Terreno()
        {
            _streaming.Update(World.Unmanaged);
            _edit.Update(World.Unmanaged);
            _water.Update(World.Unmanaged);
            _lava.Update(World.Unmanaged);
            _mechanics.Update();
            _fire.Update();
        }

        /// <summary>Um passo: o terreno, os sistemas de luta e o relógio.</summary>
        public void Passo()
        {
            Terreno();
            foreach (SystemBase s in _fights) if (s.Enabled) s.Update();
            Entity colony = Colony.Ensure(Em);
            WorldTime t = Em.GetComponentData<WorldTime>(colony);
            t.Seconds += Dt * WorldTime.DefaultCalendarRate; // como no jogo em 1x: dois segundos do relógio por segundo na tela
            Em.SetComponentData(colony, t);
        }

        public Entity Gente(string name, int3 feet, in Person p)
        {
            Entity v = Gente(Em, name, feet, p, _nextId++);
            return v;
        }

        /// <summary>Um aldeão com id, corpo e equipamento dados, sem nada sorteado.</summary>
        public static Entity Gente(EntityManager em, string name, int3 feet, in Person p, int id)
        {
            Entity v = ColonySetup.SpawnVillager(em, name, feet, Profession.Worker, 7);
            Villager who = em.GetComponentData<Villager>(v);
            who.Id = id;
            em.SetComponentData(v, who);
            Vestir(em, v, p);
            return v;
        }

        static CraftQuality Quality(float factor) =>
            factor >= 1.5f ? CraftQuality.Legendary : factor >= 1.35f ? CraftQuality.Epic : factor >= 1.2f ? CraftQuality.Rare : factor >= 1.1f ? CraftQuality.Uncommon : CraftQuality.Common;

        /// <summary>Põe num aldeão do jogo tudo o que a pessoa da conta antiga diz (uma poção por vez,
        /// como no jogo: óleo, pele de pedra ou veneno; o decreto fica de fora, é do governo).</summary>
        public static void Vestir(EntityManager em, Entity v, in Person p)
        {
            Villager who = em.GetComponentData<Villager>(v);
            who.Profession = p.Form != LegacyCombat.Form.Human ? Profession.Druid : p.Trade switch
            {
                LegacyCombat.Trade.Guard => Profession.Guard,
                LegacyCombat.Trade.Archer => Profession.Archer,
                LegacyCombat.Trade.Knight => Profession.Knight,
                LegacyCombat.Trade.Trapper => Profession.Trapper,
                _ => Profession.Worker,
            };
            who.IronSword = p.Better;
            who.Retired = p.Retired;
            who.Stats = new VillagerStats { Mind = 3, Body = 3, Spirit = 3, StaminaBonus = (byte)math.max(0, p.Stamina - 30) };
            who.Marks = (p.Scar ? VillagerMark.Scar : 0) | (p.FreedMark ? VillagerMark.Freed : 0);
            who.Titles = (ushort)(p.OrcTitle ? 1 << (int)DeedKind.Beaten : 0);
            em.SetComponentData(v, who);
            var gear = new Equipment { Helmet = p.Helmet, Vest = p.Vest, ScaleVest = p.ScaleVest, Scales = p.Scales, StarBlade = p.StarBlade, BlackSword = p.BlackSword, ObsidianArrow = p.ObsidianArrow, Longbow = p.Longbow };
            if (em.HasComponent<Equipment>(v)) em.SetComponentData(v, gear); else em.AddComponentData(v, gear);
            DynamicBuffer<Piece> pieces = em.GetBuffer<Piece>(v);
            pieces.Clear();
            if (p.StoredSword > 1f) pieces.Add(new Piece { Item = Item.Sword, Quality = Quality(p.StoredSword), Count = 1 });
            if (p.WeaponQuality > 1f) pieces.Add(new Piece { Item = Combat.BladeOf(who.Profession, gear) is Item blade && blade != default ? blade : Item.Sword, Quality = Quality(p.WeaponQuality), Count = 1 });
            if (p.ArmorQuality > 1f) pieces.Add(new Piece { Item = Item.Helmet, Quality = Quality(p.ArmorQuality), Count = 1 });
            Militiaman m = p.MilitiaFights
                ? new Militiaman { Marked = true, Duty = MilitiaDuty.Ready, Weapon = p.Militia == LegacyCombat.Militia.Sling ? MilitiaWeapon.Sling : MilitiaWeapon.Spear }
                : default;
            em.SetComponentData(v, m);
            if (em.HasComponent<Druid>(v)) em.RemoveComponent<Druid>(v);
            if (p.Form != LegacyCombat.Form.Human)
                em.AddComponentData(v, new Druid { Vigor = 100f, Form = p.Form == LegacyCombat.Form.Wolf ? DruidForm.Wolf : DruidForm.Bear });
            if (em.HasComponent<PotionEffect>(v)) em.RemoveComponent<PotionEffect>(v);
            if (p.Oil || p.Stoneskin || p.BladePoison)
                em.AddComponentData(v, new PotionEffect { Kind = p.Oil ? Potion.Oil : p.Stoneskin ? Potion.Stoneskin : Potion.BladePoison, Until = double.MaxValue });
            VillagerBody body = em.GetComponentData<VillagerBody>(v);
            body.GuardUntil = p.Guarding ? double.MaxValue : 0;
            em.SetComponentData(v, body);
            VillagerNeeds n = em.GetComponentData<VillagerNeeds>(v);
            n.Food = n.Energy = n.Health = 1f;
            em.SetComponentData(v, n);
        }

        /// <summary>Uma balista pronta com a tripulação no posto.</summary>
        public Entity Balista(int3 anchor, Entity shooter)
        {
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(Em, PartKind.Ballista, anchor, 0, out Entity ballista, built: true, check: false));
            SiegeEngines.SetCrew(Em, ballista, new EngineCrew { Shooter = Em.GetComponentData<Villager>(shooter).Id });
            return ballista;
        }

        public void Dispose() { if (World.IsCreated) World.Dispose(); }
    }
}
