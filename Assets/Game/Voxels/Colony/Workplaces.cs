using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// Where a villager stands to work at (or build) a placed object: a free, walkable cell of the
    /// building grid beside the object's footprint, never inside it or inside another object, so
    /// the villager's body and the object's art stay apart. They face the footprint cell next to them.
    /// </summary>
    public static class Workplaces
    {
        static readonly int3[] Sides = { new int3(1, 0, 0), new int3(-1, 0, 0), new int3(0, 0, 1), new int3(0, 0, -1) };

        /// <summary>The cells to work at a placed object from, nearest the anchor first.</summary>
        public static void Spots(EntityManager em, ref VoxelReader w, Entity part, List<int3> spots)
        {
            spots.Clear();
            MechanicalPart p = em.GetComponentData<MechanicalPart>(part);
            // A market stall is used from its ways in (its open sides and their corners); one shut
            // on every side but the counter is used from all round, as before.
            if (p.Kind == PartKind.MarketStall)
            {
                Stalls.Entrances(em, ref w, part, spots);
                if (spots.Count > 0) return;
            }
            var footprint = new NativeList<int3>(32, Allocator.Temp);
            PartCatalog.Footprint(p.Kind, p.Anchor, p.Orientation, footprint);
            NativeHashMap<int3, Entity> occupied = MechanicsApi.State(em).Occupancy;
            var seen = new HashSet<int3>();
            // F-003: o telhado e a manivela do poço passam dos lados na altura da cabeça: tira-se água
            // pela frente ou por trás (os lados, só sem nenhum dos dois livre).
            int3 front = Directions.RotateOffset(new int3(0, 0, 1), p.Orientation);
            for (int pass = p.Kind == PartKind.Well ? 0 : 1; pass < 2 && spots.Count == 0; pass++)
            foreach (int3 cell in footprint)
            {
                if (cell.y != p.Anchor.y) continue; // the object's ground layer
                foreach (int3 side in Sides)
                for (int dy = 0; dy >= -1; dy--) // level with it, or a step down
                {
                    if (pass == 0 && math.abs(math.dot((float3)side, (float3)front)) < 0.5f) continue;
                    int3 feet = cell + side + new int3(0, dy, 0);
                    if (!seen.Add(feet)) continue;
                    if (!Free(occupied, feet) || !Nav.IsWalkable(ref w, feet)) continue;
                    spots.Add(feet);
                }
            }
            footprint.Dispose();
            int3 anchor = p.Anchor;
            spots.Sort((a, b) => math.lengthsq(a - anchor).CompareTo(math.lengthsq(b - anchor)));
        }

        /// <summary>No object fills any cell of a villager standing there (they are three cells tall).</summary>
        static bool Free(NativeHashMap<int3, Entity> occupied, int3 feet)
        {
            for (int h = 0; h < 3; h++)
                if (occupied.ContainsKey(feet + new int3(0, h, 0))) return false;
            return true;
        }

        /// <summary>F-003: quem tira água fica este tanto para trás do meio da sua célula (blocos): a
        /// cabeça e o chapéu não entram no beiral do poço.</summary>
        public const float WellStandBack = 0.35f;

        /// <summary>O mesmo no suporte de armas: a barba comprida e o chapéu de quem pega a lança não entram nela.</summary>
        public const float RackStandBack = 0.4f;

        /// <summary>Onde exatamente fica quem tira água do poço, na célula de uso (feet), virado para facing.</summary>
        public static float3 WellStandPoint(int3 feet, int3 facing) => StandBack(feet, facing, WellStandBack);

        /// <summary>E quem pega ou devolve a arma no suporte.</summary>
        public static float3 RackStandPoint(int3 feet, int3 facing) => StandBack(feet, facing, RackStandBack);

        static float3 StandBack(int3 feet, int3 facing, float back) =>
            VillagerBody.Centre(feet) + math.normalizesafe(new float3(feet.x - facing.x, 0f, feet.z - facing.z)) * back;

        /// <summary>The object's footprint cell nearest a villager's feet: the one to face while working.</summary>
        public static int3 Facing(EntityManager em, Entity part, int3 feet)
        {
            MechanicalPart p = em.GetComponentData<MechanicalPart>(part);
            var footprint = new NativeList<int3>(32, Allocator.Temp);
            PartCatalog.Footprint(p.Kind, p.Anchor, p.Orientation, footprint);
            int3 best = p.Anchor;
            float bestD = float.MaxValue;
            foreach (int3 cell in footprint)
            {
                float d = math.lengthsq((float3)(cell - feet) * new float3(1f, 4f, 1f));
                if (d < bestD) { bestD = d; best = cell; }
            }
            footprint.Dispose();
            return best;
        }
    }
}
