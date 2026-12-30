using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels.Construction;
using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels.Tests
{
    /// <summary>M-066: antes de mandar o ataque, o jogador sabe se há caminho até o acampamento, quantas toras de
    /// escada ele pede e o que falta.</summary>
    public class OrcCampWayTests
    {
        [Test, Timeout(600000)]
        public void BeforeTheOrder_TheWayIsKnown_WithTheLogsItsLaddersTake()
        {
            using var w = new TravelWorld("OrcCampWayTests");
            EntityManager em = w.Em;
            Assert.AreEqual(CampWayState.NoWay, CampAssaults.Way(em).State, "sem acampamento não há caminho");
            w.Village();
            int3 at = w.Along(180f);
            OrcCamp camp = OrcCamps.Founded(at.xz, w.Now);
            camp.Center = at;
            camp.Built = true;
            OrcCamps.Put(em, camp);
            CampWay way = CampAssaults.Way(em);
            Assert.AreEqual(CampWayState.Open, way.State);
            Assert.AreEqual(0, way.Logs, "pela estrada, sem escada");
            Assert.That(way.Blocks, Is.InRange(150f, 200f));
            Assert.IsNull(CampAssaults.WayBlock(em, way, new List<Entity>()));

            // Um muro de rocha em volta do acampamento: só com escada.
            for (int z = -14; z <= 14; z++)
            for (int x = -14; x <= 14; x++)
            {
                if (math.max(math.abs(x), math.abs(z)) != 14) continue;
                int2 c = at.xz + new int2(x, z);
                for (int y = math.min(at.y, w.Top(c)); y < math.max(at.y, w.Top(c)) + 10; y++) VoxelWorldBootstrap.RequestEdit(em, new int3(c.x, y, c.y), BlockIds.Bedrock);
            }
            w.Tick(4);
            Assert.AreEqual(0, CampAssaults.Way(em).Logs, "a resposta de agora há pouco ainda vale");
            w.Travel.ForgetCampWays();
            way = CampAssaults.Way(em);
            Assert.AreEqual(CampWayState.Open, way.State, "com escada se chega");
            Assert.Greater(way.Logs, 0);
            StringAssert.Contains("para a escada do caminho", CampAssaults.WayBlock(em, way, new List<Entity>()), "sem toras no estoque");
            StockpileOps.Deposit(em.GetBuffer<StockpileSlot>(StockpileOps.Create(em, w.Banner + new int3(-3, 0, 2), new int2(3, 3))), Item.Log, way.Logs);
            w.Tick(4);
            Assert.IsNull(CampAssaults.WayBlock(em, way, new List<Entity>()), "com elas, nada impede");
            var one = new List<Entity> { w.Villager(w.Banner + new int3(2, 0, 0), Profession.Guard, 9) };
            int carries = ItemCatalog.CarryLimit(Item.Log);
            Assert.AreEqual(way.Logs > carries, CampAssaults.WayBlock(em, way, one) != null, "e quem vai tem de poder levar todas");
            StringAssert.StartsWith("sem caminho", CampAssaults.WayBlock(em, new CampWay { State = CampWayState.NoWay }, one));
            Assert.IsNull(CampAssaults.WayBlock(em, default, one), "procurando, nada se afirma");
        }
    }
}
