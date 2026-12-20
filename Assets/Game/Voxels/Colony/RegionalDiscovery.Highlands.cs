using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    public static partial class RegionalDiscovery
    {
        public const double AlpineGrowTime = 1.25 * WorldTime.DayLength;

        static bool Alpine(in TerrainColumn column) => column.Biome == Biome.Cold && !column.HasWater
            && !column.Clay && column.Surface >= TerrainGenerator.MountainBase;

        public static bool TryHighlandLead(in TerrainContext terrain, int2 home, out int3 target)
        {
            const int step = 8;
            int2 size = terrain.Map.Size * WorldMap.CellSize;
            int2 count = size / step;
            int2 origin = new int2(step / 2);
            target = default;
            float closest = float.PositiveInfinity;
            using NativeArray<TerrainColumn> columns =
                TerrainPreview.ComputeColumns(terrain, origin, count, step, Allocator.TempJob);
            for (int i = 0; i < columns.Length; i++)
            {
                TerrainColumn column = columns[i];
                if (!Alpine(column)) continue;
                int2 point = origin + new int2(i % count.x, i / count.x) * step;
                float distance = math.distancesq((float2)point, (float2)home);
                if (distance >= closest) continue;
                closest = distance;
                target = new int3(point.x, column.Surface + 1, point.y);
            }
            return closest < float.PositiveInfinity;
        }

        public static bool ScoutHighland(EntityManager em, Entity colony, Entity cartographer, int3 target, out string why)
        {
            if (!ReadyToScout(em, cartographer, out why)) return false;
            VoxelReader world = VoxelReader.Create(em);
            TerrainContext terrain = VoxelWorldBootstrap.TerrainContextOf(em);
            var goals = new List<int3>();
            for (int z = -3; z <= 3; z++)
            for (int x = -3; x <= 3; x++)
            {
                int2 point = target.xz + new int2(x, z);
                TerrainColumn column = TerrainGenerator.Column(point.x, point.y, terrain);
                if (!Alpine(column)) continue;
                var feet = new int3(point.x, column.Surface + 1, point.y);
                if (world.IsLoaded(feet) && Nav.IsWalkable(ref world, feet)) goals.Add(feet);
            }
            if (goals.Count == 0)
            { why = "Olhe a encosta para carregar o terreno e procure uma área sem água ou pedras."; return false; }
            if (!WalkScout(em, cartographer, ref world, goals, out bool there))
            { why = "O cartógrafo não achou um caminho. Abra uma trilha até a encosta."; return false; }
            if (there) VisitHighland(em, colony, cartographer, em.GetComponentData<VillagerBody>(cartographer).Feet);
            else ScoutLog(em, cartographer, "partiu para a encosta gelada", target);
            return true;
        }

        public static bool EquipVest(EntityManager em, Entity cartographer, out string why)
        {
            if (!ReadyToScout(em, cartographer, out why)) return false;
            bool equipped = em.HasComponent<Equipment>(cartographer);
            Equipment clothes = equipped ? em.GetComponentData<Equipment>(cartographer) : default;
            if (clothes.Vest) return true;
            if (!Trade.TakeFromStock(em, Item.Vest, 1))
            { why = "Falta um colete acolchoado no estoque."; return false; }
            clothes.Vest = true;
            if (equipped) em.SetComponentData(cartographer, clothes);
            else em.AddComponentData(cartographer, clothes);
            return true;
        }

        /// <summary>Record the first mountain herb habitat a cartographer reaches in person.</summary>
        public static bool VisitHighland(EntityManager em, Entity colony, Entity visitor, int3 feet)
        {
            if (!em.HasBuffer<RegionalSite>(colony) || feet.y <= TerrainGenerator.MountainBase) return false;
            Villager person = em.GetComponentData<Villager>(visitor);
            if (person.IsTrader || person.Profession != Profession.Cartographer) return false;
            DynamicBuffer<RegionalSite> sites = em.GetBuffer<RegionalSite>(colony);
            if (sites.Length == 0) return false;
            foreach (RegionalSite site in sites) if (site.Highland) return false;

            TerrainContext terrain = VoxelWorldBootstrap.TerrainContextOf(em);
            TerrainColumn column = TerrainGenerator.Column(feet.x, feet.z, terrain);
            if (!Alpine(column) || math.abs(feet.y - column.Surface - 1) > 1) return false;
            sites.Add(new RegionalSite { Chamber = Regions.Of(feet.xz), Entrance = feet, Highland = true });
            ColonyLog.Post(em, "Encosta gelada mapeada. O frio mantém as ervas de altitude mesmo no inverno.",
                MessageKind.Work, feet, visitor);

            if (em.HasComponent<Equipment>(visitor) && em.GetComponentData<Equipment>(visitor).Vest) return true;
            if (em.HasComponent<Illness>(visitor)) return true;
            double now = em.GetComponentData<WorldTime>(colony).Seconds;
            em.AddComponentData(visitor, new Illness { Severity = 1f, Until = now + Colds.Days * WorldTime.DayLength });
            ColonyLog.Post(em, $"{person.Name} pegou um resfriado na encosta. Uma infusão apressa a recuperação.",
                MessageKind.Villager, feet, visitor);
            return true;
        }
    }
}
