using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels.Construction;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// Os defeitos que a bancada de cenas mostrou (specs/CENAS-relatorio.md), no salão dos testes de
    /// aldeões: o ataque ao acampamento com um paredão dentro da área da vila, quem não tem saída, os
    /// orcs e a milícia cada um na sua célula, e o leitor do mundo depois de uma leitura da viagem.
    /// </summary>
    public partial class VillagerTests
    {
        int Said(string part)
        {
            int n = 0;
            foreach (ColonyMessage m in _em.GetBuffer<ColonyMessage>(Colony.Ensure(_em))) if (m.Text.ToString().Contains(part)) n++;
            return n;
        }

        /// <summary>A vila e o acampamento com a mesma área viva em volta (como a 60 blocos um do outro, no jogo).</summary>
        void OneLiveArea()
        {
            Entity colony = Colony.Ensure(_em);
            StreamAnchors.Put(_em, colony, AnchorKind.Banner, new int2(1, 1));
            StreamAnchors.Put(_em, colony, AnchorKind.OrcCamp, new int2(2, 1));
        }

        /// <summary>Defeito 1: um paredão de 5 entre a vila e o acampamento, dentro da área viva. O grupo
        /// entra na estrada antes dele, põe a escada, passa e chega. Ninguém "não encontrou caminho".</summary>
        [Test]
        public void Cenas_TheAttackCrossesAWallInsideTheVillagesLand_WithALadder()
        {
            AssaultWorld(warriors: 1, chief: false);
            for (int z = HallMin.z; z <= HallMax.z; z++)
            for (int x = 30; x <= 31; x++)
            for (int y = Floor; y < Floor + 5; y++)
                VoxelWorldBootstrap.RequestEdit(_em, new int3(x, y, z), BlockIds.Stone);
            Tick();
            OneLiveArea();
            Stock(Item.Log, 12);
            Tick();
            var guards = new List<Entity> { Fighter(new int3(24, Floor, 23)), Fighter(new int3(24, Floor, 25)), Fighter(new int3(25, Floor, 24)) };
            Assert.IsTrue(CampAssaults.Send(_em, guards, CampObjective.Totem, out string why), why);
            bool fought = false;
            for (int i = 0; i < 4000 && CampAssaults.Out(_em) && !fought; i++)
            {
                AssaultStep(guards);
                fought = CampAssaults.Has(_em, out _, out CampAssault a) && a.Phase == AssaultPhase.Fighting;
            }
            Assert.IsTrue(fought, "they reached the camp");
            foreach (Entity v in guards)
                Assert.Greater(_em.GetComponentData<VillagerBody>(v).Position.x, 32f, "past the wall");
            VoxelReader reader = VoxelReader.Create(_em);
            int rungs = 0;
            for (int x = 28; x <= 33; x++)
            for (int y = Floor; y <= Floor + 6; y++)
            for (int z = HallMin.z; z <= HallMax.z; z++)
                if (reader.Block(new int3(x, y, z)) == BlockIds.Ladder) rungs++;
            Assert.GreaterOrEqual(rungs, 12, "a ladder up and a ladder down");
            Assert.AreEqual(0, Said("não encontrou caminho"), "and nobody said there was no way");
        }

        /// <summary>Defeito 1: alguém do grupo preso num poço, sem saída nenhuma: o ataque é cancelado uma vez,
        /// com quem, por quê e o que fazer; os outros ficam livres.</summary>
        [Test]
        public void Cenas_SomeoneWithNoWayOut_CallsTheAttackOff_Once()
        {
            AssaultWorld(warriors: 1, chief: false);
            var pit = new int3(26, Floor, 28);
            // Um poço de paredes altas em volta dele.
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
                if (dx != 0 || dz != 0)
                    for (int y = 0; y < 6; y++) VoxelWorldBootstrap.RequestEdit(_em, pit + new int3(dx, y, dz), BlockIds.Stone);
            Tick();
            OneLiveArea();
            var guards = new List<Entity> { Fighter(new int3(22, Floor, 21)), Fighter(new int3(22, Floor, 23)), Fighter(pit) };
            Assert.IsTrue(CampAssaults.Send(_em, guards, CampObjective.Totem, out string why), why);
            for (int i = 0; i < 2400 && CampAssaults.Out(_em); i++) AssaultStep(guards);
            Assert.IsFalse(CampAssaults.Out(_em), "called off");
            foreach (Entity v in guards)
            {
                Assert.IsFalse(_em.HasComponent<Assaulting>(v), "nobody is of the attack any more");
                Assert.IsFalse(_em.HasComponent<OnJourney>(v), "nor of the journey");
            }
            Assert.AreEqual(1, Said("não partiu"), "said once");
            Assert.AreEqual(1, Said("não acha saída a pé"), "why");
            Assert.AreEqual(1, Said("Ponha uma escada"), "and what to do");
            Assert.AreEqual(0, Said("não encontrou caminho"));
            for (int i = 0; i < 200; i++) AssaultStep(guards);
            Assert.AreEqual(1, Said("não partiu"), "and never again");
        }

        /// <summary>Defeito 4: quatro orcs largados na mesma célula com o mesmo alvo vão em fila e acabam cada um na sua.</summary>
        [Test]
        public void Cenas_FourOrcsFromOneCell_EndEachInTheirOwn()
        {
            RaidSystem raids = RaidWorld(new int3(20, Floor, 22));
            var orcs = new List<Entity>();
            for (int i = 0; i < 4; i++)
            {
                Entity e = raids.Spawn(new int3(44, Floor, 24), RaiderKind.Raider);
                Raider r = _em.GetComponentData<Raider>(e);
                r.Position = VillagerBody.Centre(new int3(44, Floor, 24));
                _em.SetComponentData(e, r);
                _em.AddComponentData(e, new OrcScout { Spot = new int3(30, Floor, 24) });
                orcs.Add(e);
            }
            int apart = -1;
            for (int i = 0; i < 60; i++)
            {
                Tick();
                raids.Update();
                Espaco.Update();
                var cells = new HashSet<int3>();
                foreach (Entity e in orcs) if (_em.Exists(e)) cells.Add(_em.GetComponentData<Raider>(e).Feet);
                if (cells.Count == orcs.Count && apart < 0) apart = i;
            }
            Assert.That(apart, Is.InRange(0, 40), "each in a cell of their own on the way there");
            // Chegados e parados (o batedor olha por um tempo), ninguém volta para dentro do outro.
            for (int i = 0; i < 30; i++)
            {
                Tick();
                raids.Update();
                Espaco.Update();
                var last = new HashSet<int3>();
                foreach (Entity e in orcs) last.Add(_em.GetComponentData<Raider>(e).Feet);
                Assert.AreEqual(orcs.Count, last.Count, $"and they stay so ({i})");
            }
        }

        /// <summary>Defeito 9 do relatório: a milícia (e a guarda) no ponto de reunião fica em fileiras, cada um a
        /// pelo menos um bloco e meio do outro.</summary>
        [Test]
        public void Cenas_AtTheRallyPoint_EachHasAPlaceInTheRanks()
        {
            var banner = new int3(30, Floor, 22);
            RaidWorld(banner);
            Defense.SetRules(_em, new DefenseRules { Difficulty = Difficulty.Normal, Alert = true });
            var people = new List<Entity>();
            for (int i = 0; i < 6; i++) people.Add(Fighter(new int3(40 + i % 3, Floor, 28 + i / 3)));
            for (int i = 0; i < 240; i++)
            {
                foreach (Entity v in people) FeedAndRest(v);
                Tick();
            }
            for (int i = 0; i < people.Count; i++)
            {
                float3 a = _em.GetComponentData<VillagerBody>(people[i]).Position;
                Assert.Less(math.distance(a.xz, VillagerBody.Centre(banner).xz), 9f, "by the rally point");
                for (int k = i + 1; k < people.Count; k++)
                    Assert.Greater(math.distance(a.xz, _em.GetComponentData<VillagerBody>(people[k]).Position.xz), 1.5f, $"{i} e {k}");
            }
        }

        /// <summary>Defeito 3: o planejador de viagens completa todos os jobs para ler o terreno, e isso invalida os
        /// buffers que um leitor aberto tinha guardado; o leitor busca os seus de novo em vez de estourar.</summary>
        [Test]
        public void Cenas_AReaderOutlivesTheTravelPlannersReads()
        {
            var travel = _world.CreateSystemManaged<TravelSystem>();
            VoxelReader reader = VoxelReader.Create(_em);
            var here = new int3(20, Floor - 1, 22);
            ushort floor = reader.Block(here);
            Assert.AreNotEqual(BlockIds.Air, floor);
            travel.BlockAt(new int3(4, 0, 4));
            Assert.AreEqual(floor, reader.Block(here), "read again after the planner's look");
            Assert.AreEqual(floor, reader.Block(here));
        }

        /// <summary>Defeito 3, no sistema em que apareceu: passos num chão carregado e noutro que não está, juntos.</summary>
        [Test]
        public void Cenas_TrailsCountStepsOnLoadedAndUnloadedGround_Together()
        {
            _world.CreateSystemManaged<TravelSystem>();
            var trails = _world.CreateSystemManaged<TrailSystem>();
            var ctx = VoxelWorldBootstrap.TerrainContextOf(_em);
            for (int i = 0; i < 6; i++)
            {
                trails.Step(new int3(18 + i, Floor, 22), 1);
                int x = 4 + i, z = 52;
                trails.Step(new int3(x, TerrainGenerator.SurfaceHeight(x, z, ctx) + 1, z), 1);
            }
            Assert.DoesNotThrow(() => { for (int i = 0; i < 4; i++) { Tick(); trails.Update(); } });
        }
    }
}
