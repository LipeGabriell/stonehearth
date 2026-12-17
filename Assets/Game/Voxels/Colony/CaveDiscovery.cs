using Hearth.Voxels;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>A cave the village has found (by its feature cell): announced once.</summary>
    [InternalBufferCapacity(0)]
    public struct CaveFound : IBufferElementData
    {
        public int2 Cell;
    }

    /// <summary>Finding the caverns: the first time a villager's sight reaches a cave's chamber, the
    /// village hears of it, once.</summary>
    public static class CaveDiscovery
    {
        /// <summary>The cave chamber (its feature cell) whose room this point sees into, if any.</summary>
        public static bool TryChamberAt(int3 at, in TerrainContext ctx, out int2 cell, out float2 centre)
        {
            if (TerrainStyles.UsesNaturalLevels(ctx.Map.Style))
                return TryKarstChamber(at, ctx, out cell, out centre);

            var home = (int2)math.floor((float2)at.xz / TerrainGenerator.FeatureCellSize);
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int2 c = home + new int2(dx, dz);
                if (!TerrainGenerator.TryGetFeatureSite(c, ctx, out FeatureSite site)) continue;
                if (site.Kind != FeatureKind.Cavern && site.Kind != FeatureKind.CaveMouth) continue;
                if (at.y <= site.LowerLevel || at.y > site.LowerLevel + site.ChamberHeight + 1f) continue;
                if (math.distance(site.ChamberCentre, (float2)at.xz) > site.ChamberRadius + Exploration.SightSteps) continue;
                cell = c;
                centre = site.ChamberCentre;
                return true;
            }
            cell = default;
            centre = default;
            return false;
        }

        static bool TryKarstChamber(int3 at, in TerrainContext ctx, out int2 cell, out float2 centre)
        {
            cell = default;
            centre = default;
            ref readonly WorldMap map = ref ctx.Map;
            if (!map.KarstAt.IsCreated || !map.Caverns.IsCreated) return false;
            int2 columnCell = WorldMap.CellOf((float2)at.xz + 0.5f);
            if (!map.InBounds(columnCell)) return false;
            if (!map.KarstAt.TryGetFirstValue(map.Index(columnCell), out int id, out var iterator)) return false;

            TerrainColumn column = TerrainGenerator.Column(at.x, at.z, ctx);
            if (column.CaveKind != 1 || at.y <= column.CaveFloor || at.y > column.CaveFloor + column.CaveHeight)
                return false;

            float nearest = float.PositiveInfinity;
            int picked = -1;
            do
            {
                if (id >= map.Caverns.Length) continue;
                Cavern cave = map.Caverns[id];
                float2 delta = (float2)at.xz + 0.5f - cave.Centre;
                float cs = math.cos(cave.Angle), sn = math.sin(cave.Angle);
                var radial = new float2(delta.x * cs + delta.y * sn, delta.y * cs - delta.x * sn) / cave.Radii;
                float distance = math.lengthsq(radial);
                if (distance > 1.35f || at.y <= cave.Floor || at.y > cave.Floor + cave.Height + 2) continue;
                if (distance < nearest || (distance == nearest && id < picked))
                {
                    nearest = distance;
                    picked = id;
                }
            } while (map.KarstAt.TryGetNextValue(out id, ref iterator));
            if (picked < 0) return false;
            centre = map.Caverns[picked].Centre;
            cell = (int2)math.floor(centre);
            return true;
        }

        /// <summary>Someone underground saw new ground from here: a new cave is told once.</summary>
        public static bool Discover(EntityManager em, Entity colony, int3 eyes)
        {
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            if (!TryChamberAt(eyes, ctx, out int2 cell, out _)) return false;
            if (!em.HasBuffer<CaveFound>(colony)) em.AddBuffer<CaveFound>(colony);
            DynamicBuffer<CaveFound> found = em.GetBuffer<CaveFound>(colony);
            for (int i = 0; i < found.Length; i++)
            {
                if (!found[i].Cell.Equals(cell)) continue;
                RegionalDiscovery.RecordCave(em, colony, cell, eyes - new int3(0, 1, 0));
                return false;
            }
            found.Add(new CaveFound { Cell = cell });
            RegionalDiscovery.RecordCave(em, colony, cell, eyes - new int3(0, 1, 0));
            ColonyLog.Post(em, "Câmara subterrânea descoberta. Veja o diário de exploração no mapa.", MessageKind.Work, eyes);
            return true;
        }

        public static int Count(EntityManager em, Entity colony) =>
            em.HasBuffer<CaveFound>(colony) ? em.GetBuffer<CaveFound>(colony).Length : 0;
    }
}
