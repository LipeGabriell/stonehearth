using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// Peças presas numa parede (EXTRA-10: o troféu da galhada branca): a parede fica atrás dela
    /// (o −z da peça) e alguém tem de alcançar o lugar do chão. Sem a parede, a peça cai.
    /// </summary>
    public static class WallPieces
    {
        /// <summary>Quantos blocos acima do chão a parte de baixo ainda se alcança para pendurar.</summary>
        public const int MostUp = 2;

        /// <summary>A parede atrás de cada célula de trás da peça está de pé.</summary>
        public static bool HasWall(ref VoxelReader w, PartKind kind, int3 anchor, byte orientation)
        {
            var cells = new NativeList<int3>(8, Allocator.Temp);
            PartCatalog.Footprint(kind, anchor, orientation, cells);
            int3 back = Directions.RotateOffset(new int3(0, 0, -1), orientation);
            bool all = true;
            foreach (int3 c in cells) all &= !w.IsLoaded(c + back) || w.IsSolid(c + back);
            cells.Dispose();
            return all;
        }

        public static PlaceError CanPlace(ref VoxelReader w, PartKind kind, int3 anchor, byte orientation)
        {
            if (!HasWall(ref w, kind, anchor, orientation)) return PlaceError.NeedsWall;
            for (int up = 0; up <= MostUp; up++)
                if (w.IsSolid(anchor - new int3(0, up + 1, 0))) return PlaceError.None;
            return PlaceError.TooHigh;
        }

        /// <summary>O giro que põe as costas da peça na face clicada (a normal aponta para fora da parede).</summary>
        public static byte Facing(int3 normal) =>
            normal.z > 0 ? (byte)0 : normal.x < 0 ? (byte)2 : normal.z < 0 ? (byte)4 : (byte)6;

        /// <summary>A parede sumiu: o que a peça levou cai no chão.</summary>
        public static void Fall(EntityManager em, Entity part)
        {
            MechanicalPart p = em.GetComponentData<MechanicalPart>(part);
            ObjectBuild bill = em.HasComponent<ObjectBuild>(part) ? em.GetComponentData<ObjectBuild>(part) : ObjectCosts.For(p.Kind);
            bool built = MechanicsSystem.IsBuilt(em, part);
            int first = built ? bill.Need1 : bill.Have1, second = built ? bill.Need2 : bill.Have2;
            MechanicsApi.Remove(em, part);
            if (first > 0) StockpileOps.Drop(em, bill.Cost1, first, p.Anchor);
            if (second > 0) StockpileOps.Drop(em, bill.Cost2, second, p.Anchor);
            ColonyLog.Post(em, $"A parede saiu e caiu no chão: {PartCatalog.Name(p.Kind)}.", MessageKind.Work, p.Anchor);
        }
    }

    /// <summary>De tempos em tempos, confere as peças de parede.</summary>
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    public partial class WallPieceSystem : SystemBase
    {
        const double Every = 2.0;
        double _next;
        EntityQuery _parts;

        protected override void OnCreate()
        {
            _parts = GetEntityQuery(typeof(MechanicalPart));
            RequireForUpdate<MechanicsState>();
            RequireForUpdate<VoxelWorldConfig>();
            RequireForUpdate<WorldTime>();
        }

        protected override void OnUpdate()
        {
            double now = SystemAPI.GetSingleton<WorldTime>().Seconds;
            if (now < _next && now > _next - 2 * Every) return;
            _next = now + Every;
            using NativeArray<Entity> parts = _parts.ToEntityArray(Allocator.Temp);
            VoxelReader w = default;
            bool ready = false;
            foreach (Entity e in parts)
            {
                MechanicalPart p = EntityManager.GetComponentData<MechanicalPart>(e);
                if (!PartCatalog.OnWall(p.Kind)) continue;
                if (!ready) { w = VoxelReader.Create(EntityManager); ready = true; }
                if (WallPieces.HasWall(ref w, p.Kind, p.Anchor, p.Orientation)) continue;
                WallPieces.Fall(EntityManager, e);
                ready = false; // a leitura do mundo é refeita depois de tirar uma peça
            }
        }
    }
}
