using Hearth.Fighting;
using Hearth.Village;
using Hearth.Voxels.Construction;
using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels.Tests
{
    /// <summary>BASE-5, fase 2, lote 2: a vila reage a quem luta pelas fichas. Quem luta vai até ele e bate; quem não
    /// luta corre; e ninguém espera a vez para decidir.</summary>
    public partial class VillagerTests
    {
        CombatSystem _fichas;

        Entity Fera(string ficha, int3 at)
        {
            _fichas = _world.GetExistingSystemManaged<CombatSystem>() ?? _world.CreateSystemManaged<CombatSystem>();
            Entity e = CombatFighters.Spawn(_em, ficha, VillagerBody.Centre(at), 0f, out string why);
            Assert.AreNotEqual(Entity.Null, e, why);
            return e;
        }

        void Luta(int times = 1)
        {
            for (int i = 0; i < times; i++) { Tick(); _fichas.Update(); Espaco.Update(); }
        }

        TaskKind Faz(Entity v) => _em.GetComponentData<VillagerTask>(v).Kind;
        float3 Lugar(Entity v) => _em.GetComponentData<VillagerBody>(v).Position;

        [Test]
        public void Fichas_OGuardaVaiAteAFera_EQuemNaoLutaCorre()
        {
            _fichas = null;
            RaidWorld(new int3(18, Floor, 18));
            Entity guarda = Villager(new int3(22, Floor, 24), Profession.Guard), gente = Villager(new int3(33, Floor, 24));
            FeedAndRest(guarda); FeedAndRest(gente);
            Entity javali = Fera("javali-de-treino", new int3(41, Floor, 24));
            float cheio = _em.GetComponentData<Vitals>(javali).Health;
            float3 antes = Lugar(gente);
            bool correu = false, foi = false;
            for (int i = 0; i < 400 && _em.Exists(javali) && _em.GetComponentData<Vitals>(javali).Health > cheio - 3f; i++)
            {
                Luta();
                correu |= Faz(gente) == TaskKind.MoveOrder;
                foi |= Faz(guarda) == TaskKind.Defend && _em.GetComponentData<VillagerTask>(guarda).Entity == javali;
            }
            Assert.IsTrue(correu, "quem não luta corre assim que é mirado");
            Assert.IsTrue(foi, "o guarda vai até a fera");
            Assert.IsTrue(!_em.Exists(javali) || _em.GetComponentData<Vitals>(javali).Health <= cheio - 3f, "e bate nela");
            Assert.Less(Lugar(gente).x, antes.x, "para o lado oposto ao dela");
        }

        [Test]
        public void Fichas_OGuardaDecideNoMesmoInstante_MesmoComAVilaPensando()
        {
            _fichas = null;
            RaidWorld(new int3(18, Floor, 18));
            Entity gente = Villager(new int3(33, Floor, 24));
            Entity guarda = Villager(new int3(27, Floor, 20), Profession.Guard);
            for (int i = 0; i < 24; i++) FeedAndRest(Villager(new int3(18 + i % 8, Floor, 26 + i / 8)));
            FeedAndRest(guarda); FeedAndRest(gente);
            Tick(5);
            Fera("javali-de-treino", new int3(41, Floor, 24));
            int mirou = -1, decidiu = -1;
            for (int i = 0; i < 60 && decidiu < 0; i++)
            {
                Luta();
                if (mirou < 0 && _em.GetComponentData<VillagerBody>(gente).ThreatUntil > 0) mirou = i;
                if (Faz(guarda) == TaskKind.Defend && _em.GetComponentData<VillagerTask>(guarda).Entity != Entity.Null) decidiu = i;
            }
            Assert.GreaterOrEqual(mirou, 0, "a fera mirou alguém");
            Assert.GreaterOrEqual(decidiu, 0, "o guarda reagiu");
            Assert.LessOrEqual(decidiu - mirou, 2, "em até dois quadros");
        }

        [Test]
        public void Fichas_NinguemAtacaQuemEDaVila()
        {
            _fichas = null;
            RaidWorld(new int3(18, Floor, 18));
            Entity guarda = Villager(new int3(27, Floor, 24), Profession.Guard);
            FeedAndRest(guarda);
            Entity boneco = Fera("boneco", new int3(30, Floor, 24));
            float cheio = _em.GetComponentData<Vitals>(boneco).Health;
            Luta(60);
            Assert.AreEqual(cheio, _em.GetComponentData<Vitals>(boneco).Health, "o boneco de treino é do lado da vila");
            Assert.AreNotEqual(boneco, _em.GetComponentData<VillagerTask>(guarda).Entity);
        }
    }
}
