using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels.Construction;
using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// 26/12, pedido do Felipe: o acampamento do começo nasce mais longe da vila. No mundo de verdade, a uns
    /// 170 blocos do estandarte e nunca a menos de 150, sempre de onde um bando chega a pé, com o ponto de
    /// ronda onde ele ficava antes (74). O mundo de teste fica com a distância de antes.
    /// </summary>
    public class OrcCampReachTests
    {
        internal struct Found
        {
            public OrcCamp Camp;
            public float Straight, Walk;
            public bool Reaches;
        }

        /// <summary>O acampamento de um mundo: a distância em linha reta e a caminhada até a vila.</summary>
        internal static Found Camp(TravelWorld w, bool before)
        {
            Entity colony = Colony.Ensure(w.Em);
            if ((OrcCamps.FrontEntity(w.Em) != Entity.Null)) OrcCamps.Clear(w.Em);
            w.Raids.SiteAsBefore = before;
            for (int i = 0; i < 400 && !(OrcCamps.FrontEntity(w.Em) != Entity.Null); i++) w.Raids.Update();
            Assert.IsTrue((OrcCamps.FrontEntity(w.Em) != Entity.Null), "um acampamento");
            OrcCamp camp = OrcCamps.FrontCamp(w.Em);
            int3 home = w.Em.GetComponentData<ColonyBanner>(colony).Cell;
            Assert.IsTrue(w.Travel.GroundAt(w.Feet(camp.Location), out int3 from));
            if (!w.Travel.GroundAt(home, out int3 goal)) goal = home;
            var route = new List<int3>();
            bool reaches = w.Travel.RouteLater(w.Em.CreateEntity(), from, goal, route, nearWithin: CampRules.AnyDistance) == RouteAnswer.Found
                && route[route.Count - 1].Equals(goal);
            return new Found { Camp = camp, Straight = math.distance((float2)camp.Location, (float2)home.xz), Walk = Travel.Length(route), Reaches = reaches };
        }

        internal static TravelWorld World(WorldSize size, uint seed, byte style = TerrainStyles.Highlands)
        {
            VoxelWorldConfig config = VoxelWorldBootstrap.ConfigFor(seed, size);
            config.TerrainStyle = style;
            var w = new TravelWorld("OrcCampReach", road: false, config: config);
            Assert.IsTrue(WorldPlan.TryFind(w.Context.Map.Plan, PlaceKind.Cradle, out PlanPlace cradle), "a cradle");
            int2 middle = (int2)math.round(cradle.Centre);
            w.Em.AddComponentData(Colony.Ensure(w.Em), new ColonyBanner { Cell = TravelMeasures.Stand(w, middle, middle + new int2(64, 0)) });
            Defense.SetRules(w.Em, new DefenseRules { Difficulty = Difficulty.Normal });
            w.Raids = w.World.CreateSystemManaged<RaidSystem>();
            return w;
        }

        [Test, Timeout(600000)]
        public void InARealWorld_TheCampIsFarther_AndWhatCountsWithItFollows()
        {
            using TravelWorld w = World(WorldSize.Small, 12345u);
            Found f = Camp(w, before: false);
            int3 home = w.Em.GetComponentData<ColonyBanner>(Colony.Ensure(w.Em)).Cell;
            Assert.GreaterOrEqual(f.Straight, 150f, "nunca perto");
            Assert.LessOrEqual(f.Straight, CampRules.SiteDistance * 1.45f + 1f);
            Assert.IsTrue(f.Reaches, "e um bando chega a pé");
            // O ponto de ronda: no caminho, onde o acampamento ficava antes; e o que se mede dali.
            Assert.AreEqual(CampRules.BeatDistance, math.distance((float2)f.Camp.Beat.xz, (float2)home.xz), 3f);
            Assert.IsTrue(CampRules.FarBeat(f.Camp), "a patrulha vai até ele em viagem");
            Assert.IsTrue(PostRaids.InReach(f.Camp, home), "o que está perto da vila continua ao alcance");
            Assert.IsTrue(PostRaids.InReach(f.Camp, new int3(f.Camp.Location.x, home.y, f.Camp.Location.y)));
            Assert.AreEqual(Combat.CaptiveDays * 24f + CampRules.CaptiveHoursPer100 * f.Straight / 100f, CampRules.CaptiveHours(w.Em, f.Camp), 0.01f, "o cativo ganha o tempo da caminhada");
            Assert.Greater(CampRules.BannerDays(w.Em, f.Camp), Combat.BannerDays, "e quem vai buscar o estandarte");
            // Atacar o acampamento continua uma saída de um dia: ida e volta a pé em menos de um terço dele.
            Assert.Less(2f * f.Walk / VillagerRules.WalkSpeed, WorldTime.DayLength / 3f);
            foreach (float ring in CampRules.SiteRings) Assert.GreaterOrEqual(ring * CampRules.SiteDistance, 150f);
        }

        [Test]
        public void InATestWorld_TheCampIsItsOwnBeat()
        {
            Assert.IsFalse(CampRules.Far(VoxelWorldBootstrap.DefaultConfig(5)));
            var camp = new OrcCamp { Location = new int2(40, 60) };
            Assert.AreEqual(camp.Location, CampRules.BeatOf(camp));
            Assert.IsFalse(CampRules.FarBeat(camp));
            Assert.AreEqual(10f, CampRules.Near(camp, new int2(50, 60)), 1e-4f);
        }
    }

    /// <summary>A distância do acampamento e o tempo do bando até a vila, antes (74) e depois (170), em 12
    /// mundos de cada tamanho, e se cabe nos dois relevos (grupo medidas).</summary>
    public class OrcCampReachMeasures
    {
        [Test, Timeout(5400000)]
        public void Measure_CampDistance([Values(WorldSize.Small, WorldSize.Medium, WorldSize.Large)] WorldSize size,
            [Values(TerrainStyles.Highlands, TerrainStyles.Natural)] byte style)
        {
            float2 straight = 0f, walk = 0f, near = float.MaxValue, far = 0f, slowest = 0f;
            int2 reached = 0;
            double worst = 0;
            const int Worlds = 12;
            for (uint seed = 1; seed <= Worlds; seed++)
            {
                using TravelWorld w = OrcCampReachTests.World(size, seed * 7919u, style);
                for (int k = 0; k < 2; k++)
                {
                    OrcCampReachTests.Found f = OrcCampReachTests.Camp(w, before: k == 0);
                    straight[k] += f.Straight / Worlds;
                    walk[k] += f.Walk / Worlds;
                    near[k] = math.min(near[k], f.Straight);
                    far[k] = math.max(far[k], f.Straight);
                    slowest[k] = math.max(slowest[k], f.Walk);
                    if (f.Reaches) reached[k]++;
                    if (k == 0) continue;
                    worst = math.max(worst, w.Raids.SiteMs);
                    Assert.GreaterOrEqual(f.Straight, 150f, $"semente {seed * 7919u}");
                }
            }
            for (int k = 0; k < 2; k++)
                Debug.Log($"[MedidaDistância] {size} {TerrainStyles.Name(style)} {(k == 0 ? "antes" : "depois")}: {straight[k]:0} blocos em média ({near[k]:0} a {far[k]:0}), "
                    + $"caminhada de {walk[k]:0} (a maior {slowest[k]:0}), {Hours(walk[k])} do jogo até a vila (a maior {Hours(slowest[k])}), chega a pé em {reached[k]} de {Worlds}"
                    + (k == 1 ? $", escolha no pior {worst:0} ms" : ""));
        }

        /// <summary>Nos mundos Médios de onde o bando não chega andando, um grupo da vila com toras chega ao
        /// acampamento com as escadas que leva (BASE-2)?</summary>
        [Test, Timeout(5400000)]
        public void Measure_LaddersWhereNobodyWalks([Values(TerrainStyles.Highlands, TerrainStyles.Natural)] byte style)
        {
            for (uint seed = 1; seed <= 12; seed++)
            {
                using TravelWorld w = OrcCampReachTests.World(WorldSize.Medium, seed * 7919u, style);
                OrcCampReachTests.Found f = OrcCampReachTests.Camp(w, before: false);
                if (f.Reaches) continue;
                int3 home = w.Em.GetComponentData<ColonyBanner>(Colony.Ensure(w.Em)).Cell;
                string said = "sem chão de pé no acampamento";
                if (w.Travel.GroundAt(home, out int3 from) && w.Travel.GroundAt(w.Feet(f.Camp.Location), out int3 to))
                {
                    var route = new List<int3>();
                    bool climbs = w.Travel.RouteLater(w.Em.CreateEntity(), from, to, route, ladders: true) == RouteAnswer.Found;
                    int logs = 0;
                    int blocks = climbs ? w.Travel.LadderBlocks(route, 0, out logs) : 0;
                    said = climbs ? $"chega com {blocks} blocos de escada ({logs} toras), {Travel.Length(route):0} blocos de caminho" : "não chega nem com escada";
                }
                Debug.Log($"[MedidaEscada] Medium {TerrainStyles.Name(style)} semente {seed * 7919u}: o grupo da vila {said}");
            }
        }

        static string Hours(float blocks) => $"{blocks / Combat.RaiderSpeed / (WorldTime.DayLength / 24f):0.0} h";
    }
}
