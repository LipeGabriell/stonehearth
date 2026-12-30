using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// O princípio de 22/12: nenhuma construção do jogador deixa a vila fora de alcance. Um salão fundo
    /// e largo, o estandarte no meio e o bando na ponta; cada caso cerca o estandarte de um jeito e o
    /// bando chega assim mesmo, com obra que se vê e que leva tempo.
    /// </summary>
    public class SiegeTests
    {
        World _world;
        EntityManager _em;
        SystemHandle _streaming, _edit, _water, _lava;
        ConstructionSystem _construction;
        MechanicsSystem _mechanics;
        RaidSystem _raids;

        /// <summary>Segundos de jogo por quadro.</summary>
        float Dt = 0.1f;
        const int Floor = -118, X0 = 6, X1 = 88, Z0 = 26, Z1 = 68, Tall = 18;
        static readonly int3 Banner = new int3(66, Floor, 47);
        const int StartX = 12;

        [SetUp]
        public void SetUp()
        {
            Dt = 0.1f;
            _world = new World("SiegeTests");
            _em = _world.EntityManager;
            _world.CreateSystem<BlockRegistrySystem>();
            _streaming = _world.CreateSystem<SubchunkStreamingSystem>();
            _construction = _world.CreateSystemManaged<ConstructionSystem>();
            _edit = _world.CreateSystem<VoxelEditSystem>();
            _water = _world.CreateSystem<WaterSimulationSystem>();
            _lava = _world.CreateSystem<LavaSimulationSystem>();
            _mechanics = _world.CreateSystemManaged<MechanicsSystem>();
            VoxelWorldConfig config = VoxelWorldBootstrap.DefaultConfig(5);
            config.WorldSizeInColumns = new int2(6, 6);
            VoxelWorldBootstrap.CreateWorld(_em, config);
            Entity colony = Colony.Ensure(_em);
            Colony.SetClock(_em, new ColonyClock { FixedDeltaTime = Dt, TimeScale = 1f });
            for (int y = -8; y <= -6; y++)
            for (int z = 0; z < 6; z++)
            for (int x = 0; x < 6; x++)
                VoxelWorldBootstrap.RequestLoad(_em, new int3(x, y, z));
            Tick(false);
            // O salão, com chão de pedra maciço (sem gruta por baixo).
            Fill(new int3(X0, Floor - 7, Z0), new int3(X1, Floor - 1, Z1), BlockIds.Stone);
            Fill(new int3(X0, Floor, Z0), new int3(X1, Floor + Tall, Z1), BlockIds.Air);
            Tick(false);
            _em.AddComponentData(colony, new ColonyBanner { Cell = Banner });
            Defense.SetRules(_em, new DefenseRules { Difficulty = Difficulty.Peaceful });
            _raids = _world.CreateSystemManaged<RaidSystem>();
        }

        [TearDown]
        public void TearDown()
        {
            if (_world != null && _world.IsCreated) _world.Dispose();
        }

        void Tick(bool raids = true)
        {
            _streaming.Update(_world.Unmanaged);
            _construction.Update();
            _edit.Update(_world.Unmanaged);
            _water.Update(_world.Unmanaged);
            _lava.Update(_world.Unmanaged);
            _mechanics.Update();
            if (!raids) return;
            Entity colony = Colony.Ensure(_em); // o relógio do mundo (no jogo, o VillagerSystem o anda)
            WorldTime time = _em.GetComponentData<WorldTime>(colony);
            time.Seconds += Dt;
            _em.SetComponentData(colony, time);
            _raids.Update();
        }

        void Fill(int3 min, int3 max, ushort block)
        {
            for (int x = min.x; x <= max.x; x++)
            for (int y = min.y; y <= max.y; y++)
            for (int z = min.z; z <= max.z; z++)
                VoxelWorldBootstrap.RequestEdit(_em, new int3(x, y, z), block);
        }

        /// <summary>As colunas de um anel quadrado em volta do estandarte, de inner a outer.</summary>
        static IEnumerable<int2> Ring(int inner, int outer)
        {
            for (int z = -outer; z <= outer; z++)
            for (int x = -outer; x <= outer; x++)
                if (math.max(math.abs(x), math.abs(z)) >= inner) yield return Banner.xz + new int2(x, z);
        }

        void Wall(int inner, int thick, int height, ushort block, int below = 0)
        {
            foreach (int2 c in Ring(inner, inner + thick - 1))
                for (int y = -below; y < height; y++) VoxelWorldBootstrap.RequestEdit(_em, new int3(c.x, Floor + y, c.y), block);
            Tick(false);
        }

        void Ditch(int inner, int wide, int deep)
        {
            foreach (int2 c in Ring(inner, inner + wide - 1))
                for (int y = 1; y <= deep; y++) VoxelWorldBootstrap.RequestEdit(_em, new int3(c.x, Floor - y, c.y), BlockIds.Air);
            Tick(false);
        }

        static RaiderKind Kind(int i) => (i % 4) switch { 1 => RaiderKind.Climber, 2 => RaiderKind.Captor, 3 => RaiderKind.Digger, _ => RaiderKind.Raider };

        List<Entity> Band(int size)
        {
            var band = new List<Entity>();
            for (int i = 0; i < size; i++) band.Add(_raids.Spawn(new int3(StartX, Floor, Banner.z - size / 2 + i), Kind(i)));
            return band;
        }

        List<Entity> Common(int size)
        {
            var band = new List<Entity>();
            for (int i = 0; i < size; i++) band.Add(_raids.Spawn(new int3(StartX, Floor, Banner.z - size / 2 + i), RaiderKind.Raider));
            return band;
        }

        float3 At(Entity e) => _em.GetComponentData<Raider>(e).Position;

        /// <summary>Anda o jogo até o primeiro do bando chegar ao estandarte. Devolve os segundos da
        /// chegada à barreira (dist do meio) até lá; -1 se ninguém chega.</summary>
        float UntilIn(List<Entity> band, float barrier, float inside, float seconds = 1800f, float height = 1.5f)
        {
            float arrived = -1f;
            for (float t = 0f; t < seconds; t += Dt)
            {
                Tick();
                foreach (Entity e in band)
                {
                    if (!_em.Exists(e)) continue;
                    float3 d = At(e) - VillagerBody.Centre(Banner);
                    float far = math.cmax(math.abs(d.xz));
                    if (arrived < 0f && far <= barrier + 3.5f) arrived = t;
                    if (far <= inside && math.abs(d.y) <= height) return t - math.max(0f, arrived);
                }
            }
            return -1f;
        }

        string Where(List<Entity> band)
        {
            var s = new System.Text.StringBuilder();
            foreach (Entity e in band)
                if (_em.Exists(e)) { Raider r = _em.GetComponentData<Raider>(e); s.Append($"{r.Kind} {r.State} em {r.Feet} cerco {r.Siege}; "); }
                else s.Append("sumiu; ");
            s.Append($"planos {_raids.SiegePlans}, células {_raids.SiegeExpanded}");
            return s.ToString();
        }

        ushort Block(int3 v) { VoxelReader w = VoxelReader.Create(_em); return w.Block(v); }

        /// <summary>A pé, sem obra, um orc não chega ao estandarte.</summary>
        void AssertClosed()
        {
            VoxelReader w = VoxelReader.Create(_em);
            w.Barred = true;
            Assert.IsFalse(Nav.FindPath(ref w, new int3(StartX, Floor, Banner.z), new List<int3> { Banner }, new List<int3>(), 200000), "fechado para quem só anda");
        }

        void AssertGetsIn(List<Entity> band, float barrier, float inside, string how, float most = 1800f)
        {
            float took = UntilIn(band, barrier, inside, most);
            Debug.Log($"[Cerco] {how}: {took:0} s da barreira até dentro ({Where(band)})");
            Assert.GreaterOrEqual(took, 0f, $"{how}: ninguém chegou ({Where(band)})");
        }

        /// <summary>A medida do Felipe: da chegada ao muro até o primeiro orc dentro. Por camada, a madeira
        /// cai em até 30 s e a pedra em até 90 s, mesmo com um orc comum sozinho; e a muralha segura.</summary>
        [Test]
        public void Walls_HoldForAWhile_AndNeverForever([Values(BlockIds.Planks, BlockIds.Dirt, BlockIds.StoneBrick)] int block, [Values(1, 2, 3)] int thick, [Values(1, 3)] int orcs)
        {
            Wall(8, thick, 5, (ushort)block);
            List<Entity> band = Common(orcs);
            float took = UntilIn(band, 8 + thick - 1, 7f);
            Debug.Log($"[Cerco] muro de {(ushort)block} com {thick} de espessura, {orcs} orcs comuns: {took:0} s");
            Assert.GreaterOrEqual(took, 0f, Where(band));
            // Pela parede, ou pela escada (um só a põe: 6 degraus de cada lado), o que for mais rápido.
            float layer = block == BlockIds.StoneBrick ? SiegeRules.StoneSeconds : block == BlockIds.Planks ? SiegeRules.WoodSeconds : SiegeRules.EarthSeconds;
            Assert.LessOrEqual(layer, block == BlockIds.StoneBrick ? 90f : 30f, "a meta: por camada, um orc comum");
            float expected = math.min(layer * thick / orcs, 12 * SiegeRules.RungSeconds);
            Assert.That(took, Is.InRange(expected * 0.9f, expected + 15f), "a muralha ganha esse tempo, e não mais");
        }

        /// <summary>Derrubar leva tempo de jogo, não quadros: o mesmo em 30, 60 e 144 quadros por segundo, e em
        /// 1×, 2× e 3×. E o chefe sozinho é só um pouco mais rápido que um orc comum.</summary>
        [Test]
        public void Breaking_TakesGameTime_AtAnyFrameRateAndSpeed([Values(RaiderKind.Raider, RaiderKind.Chief)] RaiderKind kind,
            [Values(30, 60, 144)] int fps, [Values(1, 3)] int speed)
        {
            Wall(8, 1, 5, BlockIds.Planks);
            Dt = speed / (float)fps;
            Colony.SetClock(_em, new ColonyClock { FixedDeltaTime = Dt, TimeScale = 1f });
            var band = new List<Entity> { _raids.Spawn(new int3(Banner.x - 14, Floor, Banner.z), kind) };
            float took = UntilIn(band, 8f, 7f);
            float expected = SiegeRules.WoodSeconds / (kind == RaiderKind.Chief ? SiegeRules.ChiefFactor : 1f);
            Debug.Log($"[Cerco] {kind} a {fps} quadros por segundo em {speed}×: {took:0.0} s");
            Assert.That(took, Is.InRange(expected, expected + 6f), Where(band));
        }

        /// <summary>Sem saída nenhuma (rocha matriz em volta), ninguém procura caminho a cada quadro.</summary>
        [Test, Timeout(600000)]
        public void WithNoWayAtAll_TheyLookAgainOnlyNowAndThen([Values(RaiderKind.Raider, RaiderKind.Chief)] RaiderKind kind)
        {
            Fill(Banner - new int3(3, 1, 3), Banner + new int3(3, 12, 3), BlockIds.Bedrock);
            Fill(Banner, Banner + new int3(0, 2, 0), BlockIds.Air);
            Tick(false);
            _raids.Spawn(new int3(Banner.x - 14, Floor, Banner.z), kind);
            for (int i = 0; i < 50; i++) Tick();
            int before = Nav.Searches, plans = _raids.SiegePlans;
            for (int i = 0; i < 600; i++) Tick(); // 60 s de jogo, 600 quadros
            Debug.Log($"[Cerco] {kind} sem saída: {Nav.Searches - before} buscas e {_raids.SiegePlans - plans} planos em 60 s");
            Assert.Less(Nav.Searches - before, 260, "buscas com prazo (até 10 por tentativa, uma tentativa a cada 3 s)");
            Assert.Less(_raids.SiegePlans - plans, 10);
        }

        /// <summary>O bando de verdade (com escalador e escavador) entra ainda antes.</summary>
        [Test]
        public void AFullBand_IsFaster([Values(BlockIds.Planks, BlockIds.StoneBrick)] int block)
        {
            Wall(8, 2, 5, (ushort)block);
            List<Entity> band = Band(4);
            AssertGetsIn(band, 9f, 7f, $"bando de 4, muro de {(ushort)block} com 2 de espessura", 45f); // com o escalador e o escavador no trabalho deles
        }

        /// <summary>Mais alto que a escada: a base é aberta.</summary>
        [Test]
        public void AWallTwelveHigh_IsBreachedAtItsBase()
        {
            Wall(8, 1, 12, BlockIds.StoneBrick);
            List<Entity> band = Band(2);
            AssertGetsIn(band, 8f, 7f, "muro de 12 de altura");
            bool hole = false, tall = false;
            foreach (int2 c in Ring(8, 8)) hole |= Block(new int3(c.x, Floor, c.y)) == BlockIds.Air;
            foreach (int2 c in Ring(7, 9)) tall |= Block(new int3(c.x, Floor + 10, c.y)) == BlockIds.Ladder;
            Assert.IsTrue(hole, "um buraco na base");
            Assert.IsFalse(tall, "nenhuma escada até o alto");
        }

        /// <summary>Várias muralhas: uma de cada vez.</summary>
        [Test]
        public void WallInsideWall_EachIsBreached()
        {
            Wall(14, 1, 5, BlockIds.StoneBrick);
            Wall(9, 1, 5, BlockIds.Planks);
            Wall(4, 1, 5, BlockIds.StoneBrick);
            AssertGetsIn(Band(3), 14f, 2f, "três muralhas");
        }

        /// <summary>Fosso de água funda (e a ilha, com o fosso largo): uma passagem de toras.</summary>
        [Test]
        public void DeepWater_IsCrossedOnLogs([Values(3, 10)] int wide)
        {
            Ditch(7, wide, 4);
            foreach (int2 c in Ring(7, 6 + wide))
                for (int y = 1; y <= 4; y++) VoxelWorldBootstrap.RequestWater(_em, new int3(c.x, Floor - y, c.y), Water.Max);
            Tick(false);
            AssertClosed();
            List<Entity> band = Band(3);
            AssertGetsIn(band, 6f + wide, 6f, $"fosso de água de {wide}");
            int logs = 0;
            foreach (int2 c in Ring(7, 6 + wide)) for (int y = 1; y <= 4; y++) if (Block(new int3(c.x, Floor - y, c.y)) == CampRules.Timber) logs++;
            Assert.GreaterOrEqual(logs, wide, "a passagem está lá");
        }

        /// <summary>Fosso de lava: a passagem é de pedra (a tora queimaria).</summary>
        [Test]
        public void Lava_IsCrossedOnStones()
        {
            Ditch(7, 3, 3);
            foreach (int2 c in Ring(7, 9))
                for (int y = 1; y <= 3; y++) Lava.Request(_em, new int3(c.x, Floor - y, c.y), LavaRules.Max);
            for (int i = 0; i < 5; i++) Tick(false);
            // Onde a lava virou rocha (água por perto), o fosso é tapado com rocha matriz: só a lava sobra.
            int hot = 0;
            VoxelReader look = VoxelReader.Create(_em);
            var cold = new HashSet<int2>();
            foreach (int2 c in Ring(7, 9))
                for (int y = 1; y <= 3; y++)
                    if (look.IsLava(new int3(c.x, Floor - y, c.y))) hot++; else cold.Add(c);
            foreach (int2 c in cold) Fill(new int3(c.x, Floor - 3, c.y), new int3(c.x, Floor + Tall, c.y), BlockIds.Bedrock);
            Tick(false);
            Debug.Log($"[Cerco] fosso com {hot} células de lava, {cold.Count} colunas tapadas");
            Assert.Greater(hot, 300);
            AssertClosed();
            AssertGetsIn(Band(3), 9f, 6f, "fosso de lava");
        }

        /// <summary>O estandarte em cima: uma plataforma maciça sem rampa, um pilar de um bloco, e uma laje
        /// num pilar.</summary>
        [Test]
        public void ABannerUpHigh_IsReached([Values("plataforma", "pilar", "laje")] string shape, [Values(6, 13)] int height)
        {
            int3 up = Banner + new int3(0, height, 0);
            if (shape == "plataforma") Fill(new int3(Banner.x - 4, Floor, Banner.z - 4), new int3(Banner.x + 4, Floor + height - 1, Banner.z + 4), BlockIds.StoneBrick);
            else Fill(Banner, up - new int3(0, 1, 0), BlockIds.StoneBrick);
            if (shape == "laje") Fill(up - new int3(3, 1, 3), up + new int3(3, -1, 3), BlockIds.StoneBrick);
            _em.SetComponentData(Colony.Ensure(_em), new ColonyBanner { Cell = up });
            Tick(false);
            List<Entity> band = Band(3);
            bool there = false;
            for (float t = 0f; t < 1800f && !there; t += Dt)
            {
                Tick();
                foreach (Entity e in band) there |= _em.Exists(e) && math.distance(At(e), VillagerBody.Centre(up)) <= Combat.ChiefAtBanner;
                if (there) Debug.Log($"[Cerco] {shape} de {height}: {t:0} s desde a largada");
            }
            Assert.IsTrue(there, $"{shape} de {height}: {Where(band)}");
        }

        /// <summary>O estandarte fechado em pedra, no chão ou enterrado.</summary>
        [Test]
        public void ABannerSealedInRock_IsReached([Values(0, 5)] int deep)
        {
            int3 at = Banner - new int3(0, deep, 0);
            if (deep == 0) Fill(at - new int3(3, 0, 3), at + new int3(3, 5, 3), BlockIds.StoneBrick);
            Fill(at, at + new int3(0, 2, 0), BlockIds.Air); // só o vão dele
            _em.SetComponentData(Colony.Ensure(_em), new ColonyBanner { Cell = at });
            Tick(false);
            List<Entity> band = Band(3);
            bool there = false;
            for (float t = 0f; t < 1800f && !there; t += Dt)
            {
                Tick();
                foreach (Entity e in band) there |= _em.Exists(e) && math.distance(At(e), VillagerBody.Centre(at)) <= Combat.ChiefAtBanner;
                if (there) Debug.Log($"[Cerco] fechado em pedra, {deep} abaixo: {t:0} s desde a largada");
            }
            Assert.IsTrue(there, Where(band));
        }

        /// <summary>Um portão trancado com muro grosso atrás.</summary>
        [Test]
        public void AGateWithAThickWallBehind_IsNoTrap()
        {
            Wall(8, 1, 6, BlockIds.StoneBrick);
            Wall(4, 3, 6, BlockIds.StoneBrick);
            int x = Banner.x - 8;
            Fill(new int3(x, Floor, Banner.z - 2), new int3(x, Floor + 4, Banner.z + 2), BlockIds.Air);
            Tick(false);
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(_em, PartKind.Gate, new int3(x, Floor, Banner.z), 1, out _, built: true, check: false));
            Tick(false);
            AssertGetsIn(Band(3), 8f, 3f, "portão com muro grosso atrás");
        }

        /// <summary>Terreno cavado em volta, seco: um degrau maior que 2 para descer e para subir.</summary>
        [Test]
        public void ADryDitch_IsCrossed([Values(4, 6)] int deep)
        {
            Ditch(7, 4, deep);
            AssertGetsIn(Band(3), 10f, 6f, $"vala seca de {deep}");
        }

        /// <summary>Um anel de peças que ninguém atravessa (baús): elas são tiradas do caminho, e o que
        /// guardavam cai no chão.</summary>
        [Test]
        public void ARingOfFurniture_IsNoWall()
        {
            foreach (int2 c in Ring(5, 5))
                MechanicsApi.TryPlace(_em, PartKind.Chest, new int3(c.x, Floor, c.y), 0, out _, built: true, check: false);
            Tick(false);
            VoxelReader w = VoxelReader.Create(_em);
            Assert.IsFalse(Nav.FindPath(ref w, new int3(StartX, Floor, Banner.z), new List<int3> { Banner }, new List<int3>()), "fechado pelas peças");
            AssertGetsIn(Band(3), 5f, 4f, "anel de baús");
        }

        /// <summary>O jogador fecha o buraco enquanto eles trabalham em outro: o plano se refaz.</summary>
        [Test]
        public void MendedBehindThem_TheyOpenItAgain()
        {
            Wall(8, 1, 5, BlockIds.Planks);
            Wall(5, 1, 5, BlockIds.StoneBrick);
            List<Entity> band = Common(2);
            Assert.GreaterOrEqual(UntilIn(band, 8f, 7f, height: 20f), 0f, "passaram a primeira");
            Wall(6, 1, 5, BlockIds.StoneBrick); // outra, de repente
            AssertGetsIn(band, 7f, 4f, "muro erguido na frente deles");
        }

        bool WalksIn()
        {
            VoxelReader w = VoxelReader.Create(_em);
            return Nav.FindPath(ref w, new int3(StartX, Floor, Banner.z), new List<int3> { Banner }, new List<int3>());
        }

        /// <summary>M-067: acabado o ataque, a passagem que ficou pronta continua servindo de caminho, com a escada
        /// e o piso que ela usa; desmontada pelo jogador, fecha de novo.</summary>
        [Test]
        public void WhenTheRaidIsOver_AFinishedPassageStaysAWay_UntilThePlayerTakesItDown()
        {
            Ditch(7, 4, 5);
            Assert.IsFalse(WalksIn(), "a vala fecha a vila");
            List<Entity> band = Band(2);
            AssertGetsIn(band, 10f, 6f, "vala");
            foreach (Entity e in band) if (_em.Exists(e)) _em.DestroyEntity(e);
            for (int i = 0; i < 10; i++) Tick();
            Assert.AreEqual(0, _em.GetBuffer<RaidEdit>(Colony.Ensure(_em)).Length, "o que ficou é um bloco como os outros");
            Assert.IsTrue(WalksIn(), "a passagem deles é um caminho agora");
            int put = 0;
            foreach (int2 c in Ring(6, 11))
                for (int y = -6; y < 3; y++)
                {
                    var v = new int3(c.x, Floor + y, c.y);
                    if (Block(v) != BlockIds.Ladder && Block(v) != CampRules.Timber) continue;
                    put++;
                    VoxelWorldBootstrap.RequestEdit(_em, v, BlockIds.Air);
                }
            Assert.Greater(put, 0, "com escada ou piso deles");
            Tick(false);
            Assert.IsFalse(WalksIn(), "desmontada, fecha de novo");
        }

        /// <summary>O que ficou pela metade sai quando o ataque acaba.</summary>
        [Test]
        public void WhenTheRaidIsOver_AnUnfinishedPassageComesDown()
        {
            Ditch(7, 4, 5);
            List<Entity> band = Band(2);
            bool started = false;
            for (int i = 0; i < 20000 && !started; i++)
            {
                Tick();
                started = _em.HasBuffer<RaidEdit>(Colony.Ensure(_em)) && _em.GetBuffer<RaidEdit>(Colony.Ensure(_em)).Length > 0;
            }
            Assert.IsTrue(started, "começaram");
            foreach (RaidEdit e in _em.GetBuffer<RaidEdit>(Colony.Ensure(_em))) Assert.IsFalse(e.Kept, "o caminho ainda não está inteiro");
            foreach (Entity e in band) if (_em.Exists(e)) _em.DestroyEntity(e);
            for (int i = 0; i < 10; i++) Tick();
            foreach (int2 c in Ring(6, 11))
                for (int y = -6; y < 3; y++) Assert.AreNotEqual(BlockIds.Ladder, Block(new int3(c.x, Floor + y, c.y)), "nenhuma escada ficou");
            Assert.AreEqual(0, _em.GetBuffer<RaidEdit>(Colony.Ensure(_em)).Length);
        }
    }
}
