using System;
using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    [InternalBufferCapacity(2)]
    public struct RegionalSite : IBufferElementData
    {
        public int2 Chamber;
        public int3 Entrance;
        public int3 Bed;
        public double ReadyAt;
        public bool Highland;
        public bool Cultivated;
        public bool Flooded;
    }

    public static partial class RegionalDiscovery
    {
        const int SampleRange = 7;
        const int HeightRange = 3;
        const int MaxCultures = 4;
        public const int PlantCost = 2;
        public const double GrowTime = 0.75 * WorldTime.DayLength;

        [Serializable]
        public sealed class SiteDto
        {
            public int chamberX, chamberZ;
            public int entranceX, entranceY, entranceZ;
            public int bedX, bedY, bedZ;
            public double readyAt;
            public bool highland, cultivated, flooded;
        }

        internal static void RecordCave(EntityManager em, Entity colony, int2 chamber, int3 entrance)
        {
            if (TrySite(em, colony, chamber, out _, out _)) return;
            DynamicBuffer<RegionalSite> sites = em.HasBuffer<RegionalSite>(colony)
                ? em.GetBuffer<RegionalSite>(colony) : em.AddBuffer<RegionalSite>(colony);
            sites.Add(new RegionalSite { Chamber = chamber, Entrance = entrance });
        }

        public static SiteDto[] Capture(EntityManager em, Entity colony)
        {
            if (!em.HasBuffer<RegionalSite>(colony)) return Array.Empty<SiteDto>();
            DynamicBuffer<RegionalSite> sites = em.GetBuffer<RegionalSite>(colony, true);
            var result = new SiteDto[sites.Length];
            for (int i = 0; i < sites.Length; i++)
            {
                RegionalSite site = sites[i];
                result[i] = new SiteDto
                {
                    chamberX = site.Chamber.x, chamberZ = site.Chamber.y,
                    entranceX = site.Entrance.x, entranceY = site.Entrance.y, entranceZ = site.Entrance.z,
                    bedX = site.Bed.x, bedY = site.Bed.y, bedZ = site.Bed.z,
                    readyAt = site.ReadyAt, highland = site.Highland, cultivated = site.Cultivated, flooded = site.Flooded,
                };
            }
            return result;
        }

        public static void Restore(EntityManager em, Entity colony, SiteDto[] saved)
        {
            if (saved == null)
            {
                RestoreTerraceCaves(em, colony);
                return;
            }
            DynamicBuffer<RegionalSite> sites = em.HasBuffer<RegionalSite>(colony)
                ? em.GetBuffer<RegionalSite>(colony) : em.AddBuffer<RegionalSite>(colony);
            sites.Clear();
            foreach (SiteDto dto in saved)
            {
                if (dto == null) continue;
                sites.Add(new RegionalSite
                {
                    Chamber = new int2(dto.chamberX, dto.chamberZ),
                    Entrance = new int3(dto.entranceX, dto.entranceY, dto.entranceZ),
                    Bed = new int3(dto.bedX, dto.bedY, dto.bedZ),
                    ReadyAt = dto.readyAt, Highland = dto.highland, Cultivated = dto.cultivated, Flooded = dto.flooded,
                });
            }
        }

        static void RestoreTerraceCaves(EntityManager em, Entity colony)
        {
            if (!em.HasBuffer<CaveFound>(colony)) return;
            TerrainContext terrain = VoxelWorldBootstrap.TerrainContextOf(em);
            if (terrain.Map.Style != TerrainStyles.Terraces) return;
            using var cells = em.GetBuffer<CaveFound>(colony, true).ToNativeArray(Allocator.Temp);
            foreach (CaveFound found in cells)
            {
                if (!TerrainGenerator.TryGetFeatureSite(found.Cell, terrain, out FeatureSite feature)) continue;
                if (feature.Kind != FeatureKind.Cavern && feature.Kind != FeatureKind.CaveMouth) continue;
                int2 center = (int2)math.floor(feature.ChamberCentre);
                RecordCave(em, colony, found.Cell, new int3(center.x, feature.LowerLevel + 1, center.y));
            }
        }

        static bool TrySite(EntityManager em, Entity colony, int2 chamber, out int index, out RegionalSite site, bool highland = false)
        {
            if (em.HasBuffer<RegionalSite>(colony))
            {
                DynamicBuffer<RegionalSite> sites = em.GetBuffer<RegionalSite>(colony, true);
                for (int i = 0; i < sites.Length; i++)
                {
                    if (sites[i].Highland != highland || !sites[i].Chamber.Equals(chamber)) continue;
                    index = i;
                    site = sites[i];
                    return true;
                }
            }
            index = -1;
            site = default;
            return false;
        }

        /// <summary>Nearest hillside mouth or skylight. An opening is a lead, and only a visit reveals the chamber.</summary>
        public static bool TryLead(in TerrainContext ctx, int2 from, out int3 point, out float2 chamber, out bool skylight)
        {
            point = default;
            chamber = default;
            skylight = false;
            ref readonly WorldMap map = ref ctx.Map;
            if (!map.Caverns.IsCreated || !map.Tunnels.IsCreated || !map.KarstAt.IsCreated) return false;
            int nearest = -1;
            float distance = float.PositiveInfinity;
            for (int i = 0; i < map.Tunnels.Length; i++)
            {
                CaveTunnel tunnel = map.Tunnels[i];
                int2 mapCell = WorldMap.CellOf(tunnel.B);
                if (!map.InBounds(mapCell)) continue;
                // When a tunnel ends at the centre of a chamber, it is a link between two caves.
                bool link = false;
                if (map.KarstAt.TryGetFirstValue(map.Index(mapCell), out int id, out var iterator))
                {
                    do
                    {
                        if (id < map.Caverns.Length && math.distancesq(tunnel.B, map.Caverns[id].Centre) < 1f)
                        { link = true; break; }
                    } while (map.KarstAt.TryGetNextValue(out id, ref iterator));
                }
                float d = math.distancesq(tunnel.B, (float2)from);
                if (link || d >= distance) continue;
                nearest = i;
                distance = d;
            }
            if (nearest >= 0)
            {
                CaveTunnel entrance = map.Tunnels[nearest];
                point = SurfaceAt(entrance.B, ctx);
                chamber = entrance.A;
            }
            foreach (Cavern cave in map.Caverns)
            {
                if (cave.SkyRadius <= 0f) continue;
                float d = math.distancesq(cave.Skylight, (float2)from);
                if (d >= distance) continue;
                distance = d;
                point = SurfaceAt(cave.Skylight, ctx);
                chamber = cave.Centre;
                skylight = true;
            }
            return nearest >= 0 || skylight;
        }

        static int3 SurfaceAt(float2 at, in TerrainContext ctx)
        {
            int2 end = (int2)math.floor(at);
            TerrainColumn column = TerrainGenerator.Column(end.x, end.y, ctx);
            return new int3(end.x, column.Surface + 1, end.y);
        }

        /// <summary>Give the cartographer an ordinary, physical walking route to the cave.</summary>
        public static bool Scout(EntityManager em, Entity cartographer, int3 mouth, float2 chamber, out string why)
        {
            why = null;
            if (!ReadyToScout(em, cartographer, out why)) return false;

            VoxelReader world = VoxelReader.Create(em);
            TerrainContext terrain = VoxelWorldBootstrap.TerrainContextOf(em);
            var goals = new List<int3>(12);
            float2 direction = math.normalizesafe((float2)mouth.xz - chamber);
            var side = new float2(-direction.y, direction.x);
            for (int distance = 6; distance <= 24; distance += 6)
            for (int offset = -4; offset <= 4; offset += 4)
            {
                int2 point = (int2)math.floor(chamber + distance * direction + offset * side);
                TerrainColumn col = TerrainGenerator.Column(point.x, point.y, terrain);
                if (col.CaveKind != 1 || col.HasCaveWater) continue;
                var feet = new int3(point.x, col.CaveFloor + 1, point.y);
                if (world.IsLoaded(feet) && Nav.IsWalkable(ref world, feet)) goals.Add(feet);
            }
            if (goals.Count == 0)
            { why = "Abra a vista da entrada para carregar o terreno. Pode ser preciso abrir uma passagem até a câmara."; return false; }

            if (!WalkScout(em, cartographer, ref world, goals, out bool there))
            { why = "O cartógrafo não achou um caminho. Escave uma passagem ou ligue os desníveis com escadas."; return false; }

            if (there)
            {
                int3 feet = em.GetComponentData<VillagerBody>(cartographer).Feet;
                CaveDiscovery.Discover(em, Colony.Ensure(em), feet + new int3(0, 1, 0));
            }
            else ScoutLog(em, cartographer, "foi examinar a caverna", mouth);
            return true;
        }

        static bool ReadyToScout(EntityManager em, Entity cartographer, out string why)
        {
            why = null;
            if (cartographer == Entity.Null || !em.Exists(cartographer) || em.HasComponent<Away>(cartographer) || em.HasComponent<OnJourney>(cartographer)
                || em.HasComponent<KnockedOut>(cartographer) || em.HasComponent<Captive>(cartographer))
            { why = "Designe um cartógrafo disponível."; return false; }
            Villager person = em.GetComponentData<Villager>(cartographer);
            if (person.Retired || person.Profession != Profession.Cartographer
                || em.GetComponentData<VillagerTask>(cartographer).Kind != TaskKind.None
                || em.GetComponentData<VillagerBody>(cartographer).Sleeping)
            { why = "O cartógrafo precisa terminar a tarefa atual antes de partir."; return false; }
            return true;
        }

        static bool WalkScout(EntityManager em, Entity cartographer, ref VoxelReader world, List<int3> goals, out bool there)
        {
            int3 start = em.GetComponentData<VillagerBody>(cartographer).Feet;
            var route = new List<int3>();
            there = false;
            if (!Nav.FindPath(ref world, start, goals, route)) return false;
            DynamicBuffer<PathStep> steps = em.GetBuffer<PathStep>(cartographer);
            steps.Clear();
            foreach (int3 cell in route) steps.Add(new PathStep { Cell = cell });
            there = route.Count == 0;
            em.SetComponentData(cartographer, new PathState { Active = !there });
            return true;
        }

        static void ScoutLog(EntityManager em, Entity cartographer, string mission, int3 target) =>
            ColonyLog.Post(em, $"{em.GetComponentData<Villager>(cartographer).Name} {mission}.", MessageKind.Villager, target, cartographer);

        /// <summary>Mark real, previously seen mushrooms for the normal foraging work.</summary>
        public static int MarkSamples(EntityManager em, Entity colony, int2 chamber)
        {
            if (!TrySite(em, colony, chamber, out _, out RegionalSite site)) return 0;
            using var query = em.CreateEntityQuery(typeof(VoxelWorldState));
            VoxelWorldState state = query.GetSingleton<VoxelWorldState>();
            if (!state.Explored.IsCreated) return 0;
            VoxelReader world = VoxelReader.Create(em);
            DynamicBuffer<HarvestOrder> orders = em.GetBuffer<HarvestOrder>(colony);
            var marked = new HashSet<int3>();
            foreach (HarvestOrder order in orders) if (order.Kind == HarvestKind.Bush) marked.Add(order.Voxel);
            int added = 0;
            int3 from = site.Entrance;
            for (int ring = 0; ring <= SampleRange && added < 3; ring++)
            for (int z = -ring; z <= ring && added < 3; z++)
            for (int x = -ring; x <= ring && added < 3; x++)
            {
                if (math.max(math.abs(x), math.abs(z)) != ring) continue;
                for (int h = -HeightRange; h <= HeightRange && added < 3; h++)
                {
                    int3 at = from + new int3(x, h, z);
                    if (world.Block(at) != BlockIds.Mushroom || !state.Explored.Contains(Exploration.RegionOf(at)) || !marked.Add(at)) continue;
                    orders.Add(new HarvestOrder { Kind = HarvestKind.Bush, Voxel = at });
                    added++;
                }
            }
            return added;
        }

        public static bool Plant(EntityManager em, Entity colony, int2 chamber, out string why, bool highland = false)
        {
            why = null;
            if (!TrySite(em, colony, chamber, out int index, out RegionalSite site, highland) || site.Cultivated)
            { why = "O local já tem um cultivo ou ainda não foi descoberto."; return false; }

            DynamicBuffer<RegionalSite> sites = em.GetBuffer<RegionalSite>(colony);
            int active = 0;
            foreach (RegionalSite other in sites) if (other.Cultivated) active++;
            if (active >= MaxCultures)
            { why = "A vila pode cuidar de até quatro cultivos."; return false; }

            using var query = em.CreateEntityQuery(typeof(VoxelWorldState));
            VoxelWorldState state = query.GetSingleton<VoxelWorldState>();
            VoxelReader world = VoxelReader.Create(em);
            if (!TryBed(ref world, state.Explored, site.Entrance, highland, out int3 bed))
            { why = highland ? "Falta chão frio, seco e livre perto do ponto explorado."
                : "Falta chão seco, livre e abrigado perto do ponto explorado."; return false; }

            if (!Trade.TakeFromStock(em, highland ? Item.Herbs : Item.Mushroom, PlantCost))
            { why = highland ? $"Guarde {PlantCost} ervas no estoque para iniciar o horto."
                : $"Guarde {PlantCost} cogumelos no estoque para iniciar o cultivo."; return false; }

            site.Bed = bed;
            site.Cultivated = true;
            site.ReadyAt = em.GetComponentData<WorldTime>(colony).Seconds + (highland ? AlpineGrowTime : GrowTime);
            sites[index] = site;
            ColonyLog.Post(em, highland ? "Horto de altitude iniciado. As ervas crescem mesmo no inverno."
                : "Cultivo de cogumelos iniciado. A primeira safra amadurece em 18 horas.", MessageKind.Work, bed);
            return true;
        }

        static bool TryBed(ref VoxelReader world, NativeParallelHashSet<int3> explored, int3 from, bool highland, out int3 bed)
        {
            // The player has stood here already. Search its immediate dry floor, leaving the rest
            // of the cave unseen and the path to each harvest to the workers.
            for (int ring = 1; ring <= 4; ring++)
            for (int z = -ring; z <= ring; z++)
            for (int x = -ring; x <= ring; x++)
            {
                if (math.max(math.abs(x), math.abs(z)) != ring) continue;
                for (int y = -1; y <= 1; y++)
                {
                    int3 at = from + new int3(x, y, z);
                    if (!explored.IsCreated || !explored.Contains(Exploration.RegionOf(at)) || !world.IsLoaded(at) || world.Block(at) != BlockIds.Air
                        || world.Water(at) != 0 || !Nav.IsWalkable(ref world, at) || !CropGround(ref world, at, highland)) continue;
                    bed = at;
                    return true;
                }
            }
            bed = default;
            return false;
        }

        static bool Roofed(ref VoxelReader world, int3 at) =>
            Exploration.IsUnderground(ref world, at + new int3(0, CharacterScale.BodyCells - 1, 0));

        static bool CropGround(ref VoxelReader world, int3 at, bool highland) =>
            highland ? world.Block(at - new int3(0, 1, 0)) == BlockIds.ColdGrass
                : world.IsSolid(at - new int3(0, 1, 0)) && Roofed(ref world, at);

        public static bool Brew(EntityManager em, Entity colony, int2 chamber, out string why)
        {
            why = null;
            if (!TrySite(em, colony, chamber, out _, out RegionalSite site) || !site.Cultivated)
            { why = "Primeiro estabeleça um cultivo na caverna."; return false; }
            if (!em.HasComponent<ColonyBanner>(colony))
            { why = "A vila precisa de um estandarte para receber a infusão."; return false; }
            using var query = em.CreateEntityQuery(ComponentType.ReadOnly<Villager>(),
                ComponentType.Exclude<Away>(), ComponentType.Exclude<Captive>(), ComponentType.Exclude<KnockedOut>(), ComponentType.Exclude<Travelling>());
            using var villagers = query.ToComponentDataArray<Villager>(Allocator.Temp);
            bool healer = false;
            foreach (Villager v in villagers)
                if (v.Profession == Profession.Healer && !v.Retired && !v.IsTrader) { healer = true; break; }
            if (!healer) { why = "Designe um curandeiro disponível para preparar a infusão."; return false; }
            if (!Trade.TakeFromStock(em, Item.Mushroom, PlantCost))
            { why = $"Guarde {PlantCost} cogumelos no estoque para a infusão."; return false; }
            int3 banner = em.GetComponentData<ColonyBanner>(colony).Cell;
            StockpileOps.Drop(em, Item.HerbalTea, 1, banner);
            return true;
        }

        public static bool AbandonFlooded(EntityManager em, Entity colony, int2 chamber, bool highland)
        {
            if (!TrySite(em, colony, chamber, out int index, out RegionalSite site, highland)
                || !site.Cultivated || !site.Flooded) return false;
            site.Cultivated = false;
            site.Flooded = false;
            site.ReadyAt = 0;
            site.Bed = default;
            em.GetBuffer<RegionalSite>(colony).ElementAt(index) = site;
            return true;
        }

        internal static void Grow(EntityManager em, Entity colony, double now)
        {
            DynamicBuffer<RegionalSite> sites = em.GetBuffer<RegionalSite>(colony);
            if (sites.Length == 0) return;
            VoxelReader world = VoxelReader.Create(em);
            using var query = em.CreateEntityQuery(typeof(VoxelWorldState));
            Entity voxels = query.GetSingletonEntity();
            for (int i = 0; i < sites.Length; i++)
            {
                RegionalSite site = sites[i];
                if (!site.Cultivated || !world.IsLoaded(site.Bed)) continue;
                ushort crop = site.Highland ? BlockIds.BerryBush : BlockIds.Mushroom;
                double grow = site.Highland ? AlpineGrowTime : GrowTime;
                bool flooded = world.Water(site.Bed) != 0 || world.Block(site.Bed) == BlockIds.Water;
                if (flooded != site.Flooded)
                {
                    site.Flooded = flooded;
                    site.ReadyAt = now + grow;
                    sites[i] = site;
                    if (flooded && world.Block(site.Bed) == crop)
                        em.GetBuffer<VoxelEditRequest>(voxels).Add(new VoxelEditRequest { Voxel = site.Bed, Block = BlockIds.Air });
                    ColonyLog.Post(em, flooded
                        ? "A água inundou o cultivo. Drene o piso para a safra voltar a crescer."
                        : "O cultivo secou. A próxima safra começou a crescer.", MessageKind.Work, site.Bed);
                    continue;
                }
                if (flooded) continue;
                ushort block = world.Block(site.Bed);
                if (block == crop)
                {
                    // Keep the growth clock at zero until this crop is actually picked.
                    if (site.ReadyAt != 0) { site.ReadyAt = 0; sites[i] = site; }
                    continue;
                }
                if (site.ReadyAt == 0)
                {
                    site.ReadyAt = now + grow;
                    sites[i] = site;
                    continue;
                }
                if (now < site.ReadyAt || block != BlockIds.Air || world.HasObject(site.Bed)
                    || !CropGround(ref world, site.Bed, site.Highland)) continue;
                DynamicBuffer<VoxelEditRequest> edits = em.GetBuffer<VoxelEditRequest>(voxels);
                bool changing = false;
                foreach (VoxelEditRequest edit in edits)
                    if (edit.Voxel.Equals(site.Bed)) { changing = true; break; }
                if (changing) continue;
                edits.Add(new VoxelEditRequest { Voxel = site.Bed, Block = crop });
                ColonyLog.Post(em, site.Highland ? "As ervas do horto estão prontas para colher."
                    : "Os cogumelos da caverna estão prontos para colher.", MessageKind.Work, site.Bed);
            }
        }

        public static bool MarkCrop(EntityManager em, Entity colony, int2 chamber, bool highland = false)
        {
            if (!TrySite(em, colony, chamber, out _, out RegionalSite site, highland) || !site.Cultivated || site.Flooded) return false;
            VoxelReader world = VoxelReader.Create(em);
            if (world.Block(site.Bed) != (highland ? BlockIds.BerryBush : BlockIds.Mushroom) || world.Water(site.Bed) != 0) return false;
            DynamicBuffer<HarvestOrder> orders = em.GetBuffer<HarvestOrder>(colony);
            foreach (HarvestOrder order in orders)
                if (order.Kind == HarvestKind.Bush && order.Voxel.Equals(site.Bed)) return true;
            orders.Add(new HarvestOrder { Kind = HarvestKind.Bush, Voxel = site.Bed });
            return true;
        }
    }

    [UpdateInGroup(typeof(VoxelWorldSystemGroup))]
    [UpdateAfter(typeof(VillagerSystem))]
    [UpdateBefore(typeof(VoxelEditSystem))]
    public partial struct RegionalDiscoverySystem : ISystem
    {
        double _next;

        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<RegionalSite>();
            state.RequireForUpdate<VoxelWorldState>();
        }

        public void OnUpdate(ref SystemState state)
        {
            Entity colony = SystemAPI.GetSingletonEntity<RegionalSite>();
            if (state.EntityManager.HasComponent<ColonyDefeat>(colony)) return;
            double now = state.EntityManager.GetComponentData<WorldTime>(colony).Seconds;
            if (now < _next) return;
            _next = now + 5.0;
            RegionalDiscovery.Grow(state.EntityManager, colony, now);
        }
    }
}
