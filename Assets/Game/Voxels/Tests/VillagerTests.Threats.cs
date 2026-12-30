using System.Collections;
using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels.Construction;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.TestTools;

namespace Hearth.Voxels.Tests
{
    /// <summary>EXTRA-11, aceite 7: o começo é jogável. Doze moradores, 2 guardas e 4 milicianos entre eles, passam
    /// pelos bandos das fases 1 e 2 sem perder o estandarte em pelo menos 18 de 20 sementes.</summary>
    public partial class VillagerTests
    {
        const int PlayableSeeds = 20, PlayableAtLeast = 18, PlayableBands = 6;
        /// <summary>A memória temporária só é devolvida quando o quadro passa: sem isto o teste acumula gigabytes.</summary>
        const int TicksPerFrame = 200;

        bool _kept;
        int _died, _captives, _down, _left, _seconds;

        [UnityTest, Timeout(1800000)]
        public IEnumerator Threats_TheFirstTwoPhases_ArePlayable()
        {
            int held = 0, deaths = 0, taken = 0;
            _down = _left = _seconds = 0;
            var said = new System.Text.StringBuilder();
            for (int seed = 1; seed <= PlayableSeeds; seed++)
            {
                if (seed > 1) { TearDown(); SetUp(); }
                IEnumerator bands = SurvivesTheFirstBands(seed);
                while (bands.MoveNext()) yield return null;
                if (_kept) held++;
                deaths += _died;
                taken += _captives;
                said.Append($"{seed}:{(_kept ? "" : "PERDEU ")}{_died} mortos, {_captives} levados; ");
            }
            Debug.Log($"[MedidaFases] fases 1 e 2, {PlayableBands} bandos: a vila segura {held} de {PlayableSeeds}, {deaths} mortos e {taken} levados ao todo, {_down} caídos, {_left} orcs ainda de pé no fim dos bandos, {_seconds / (PlayableSeeds * PlayableBands)} s por bando. {said}");
            Assert.Less(_left, PlayableSeeds, "os bandos lutam até o fim, não ficam parados longe da vila");
            Assert.GreaterOrEqual(held, PlayableAtLeast, said.ToString());
        }

        /// <summary>Seis bandos seguidos (três da fase 1 e três da 2, o chefe no terceiro e no sexto), com os feridos
        /// tratados entre um e outro. _kept fica falso se o estandarte sai do lugar.</summary>
        IEnumerator SurvivesTheFirstBands(int seed)
        {
            _kept = false;
            _died = _captives = 0;
            var banner = new int3(24, Floor, 24);
            RaidSystem raids = RaidWorld(banner);
            // Um acampamento destruído que não volta: os bandos são postos à mão.
            OrcCamp gone = OrcCamps.Founded(new int2(60, 60), 0);
            gone.Cleared = true;
            gone.ReturnAt = double.MaxValue;
            OrcCamps.Put(_em, gone);
            Stock(Item.Log, 24);
            Stock(Item.Bread, 24);
            var random = Unity.Mathematics.Random.CreateFromIndex((uint)seed);
            var people = new List<Entity>();
            for (int i = 0; i < 12; i++)
            {
                var at = new int3(random.NextInt(20, 30), Floor, random.NextInt(20, 30));
                Entity v = ColonySetup.SpawnVillager(_em, "Morador " + i, at, i < 2 ? Profession.Guard : Profession.Worker, (uint)(seed * 100 + i));
                if (i >= 2 && i < 6) _em.AddComponentData(v, new Militiaman { Marked = true, Weapon = i % 2 == 0 ? MilitiaWeapon.Spear : MilitiaWeapon.Sling, Duty = MilitiaDuty.Ready });
                people.Add(v);
            }
            Tick(2);
            for (int band = 0; band < PlayableBands; band++)
            {
                int phase = band < PlayableBands / 2 ? 1 : 2;
                bool chief = (band + 1) % CampRules.ChiefEvery == 0;
                int size = ThreatRules.BandSize(phase, band, Difficulty.Normal, CampRules.MostWarriors - CampRules.GuardsLeft, chief);
                for (int i = 0; i < size + (chief ? 1 : 0); i++)
                    raids.Spawn(new int3(46, Floor, random.NextInt(20, 29)), i == size ? RaiderKind.Chief : ThreatRules.Role(phase, i));
                Defense.SetRules(_em, new DefenseRules { Difficulty = Difficulty.Normal, Alert = true });
                for (int i = 0; i < 2400 && Count(typeof(Raider)) > 0; i++)
                {
                    foreach (Entity v in people) if (_em.Exists(v)) FeedAndRest(v);
                    Tick();
                    raids.Update();
                    if (i % 4 == 0) _seconds++; // Dt = 0,25 s
                    if (Banners.Of(_em).Place != BannerPlace.Home || _em.HasComponent<ColonyDefeat>(Colony.Ensure(_em))) yield break;
                    if (i % TicksPerFrame == TicksPerFrame - 1) yield return null;
                }
                _left += Count(typeof(Raider));
                // Quem sobrou do bando vai embora; os caídos são tratados e todos descansam até o próximo.
                using (var q = _em.CreateEntityQuery(typeof(Raider))) _em.DestroyEntity(q);
                foreach (Entity v in people)
                {
                    if (!_em.Exists(v)) continue;
                    if (_em.HasComponent<Captive>(v)) { _captives++; Defense.Release(_em, v); }
                    if (_em.HasComponent<KnockedOut>(v)) { _down++; _em.RemoveComponent<KnockedOut>(v); }
                    VillagerNeeds n = _em.GetComponentData<VillagerNeeds>(v);
                    n.Health = 1f;
                    _em.SetComponentData(v, n);
                }
                Tick(4);
                yield return null;
            }
            foreach (Entity v in people) if (!_em.Exists(v)) _died++;
            _kept = true;
        }
    }
}
