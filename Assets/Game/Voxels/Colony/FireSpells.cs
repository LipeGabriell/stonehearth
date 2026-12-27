using System.Collections.Generic;
using Hearth.Voxels;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>EXTRA-13, lote 2: a Lança de fogo e o Passo de brasa.</summary>
    public static class FireSpells
    {
        public const float LanceCost = 15f, LancePrep = 2f, LanceReach = 14f, LanceRecharge = 8f, LanceWeight = 1.5f;
        /// <summary>A meia largura da lança, além do corpo do alvo.</summary>
        public const float LanceWide = 0.6f;
        public const float StepCost = 12f, StepPrep = 0.3f, StepReach = 8f, StepRecharge = 20f;
        public const int StepClimb = 2;
        /// <summary>Até tantos passos a pé conta como o mesmo lado da parede.</summary>
        const int StepWay = 24;
        /// <summary>No automático: a lança com tantos na linha; o passo com tantos a até StepDanger.</summary>
        public const int LanceEnemies = 2, StepEnemies = 2;
        public const float StepDanger = 2f;

        static readonly List<SpellTarget> s_near = new List<SpellTarget>();
        static readonly List<int3> s_path = new List<int3>(), s_goal = new List<int3>();

        // ------------------------------------------------------------------ a Lança

        /// <summary>Até onde a lança vai naquele rumo: o alcance, ou a primeira coisa sólida no caminho.
        /// <paramref name="wood"/>: o que a parou é madeira que queima.</summary>
        public static float LanceLength(ref VoxelReader w, float3 from, int3 target, out float2 way, out int3 end, out bool wood)
        {
            way = math.normalizesafe(((float3)target).xz + 0.5f - from.xz, new float2(0f, 1f));
            end = default;
            wood = false;
            float3 start = from + new float3(0f, 1.5f, 0f);
            for (float at = 0.75f; at <= LanceReach; at += 0.25f)
            {
                end = (int3)math.floor(start + new float3(way.x, 0f, way.y) * at);
                if (!w.IsSolid(end)) continue;
                wood = Lava.Burns(w.Block(end));
                return at;
            }
            return LanceReach;
        }

        /// <summary>Os inimigos que a lança atravessa.</summary>
        public static void InTheWay(EntityManager em, float3 from, int3 target, List<SpellTarget> into)
        {
            VoxelReader w = VoxelReader.Create(em);
            float length = LanceLength(ref w, from, target, out float2 way, out _, out _);
            SpellTargets.Near(em, from, LanceReach + 1f, into);
            into.RemoveAll(t =>
            {
                float2 to = t.At.xz - from.xz;
                float along = math.dot(to, way), off = math.abs(to.x * way.y - to.y * way.x);
                return along < 0f || along > length + t.Radius || off > LanceWide + t.Radius;
            });
        }

        static bool DragonInTheWay(EntityManager em, float3 from, int3 target)
        {
            DragonData d = Dragon.State(em);
            if (!d.Alive || math.abs(d.Position.y - from.y) > 5f) return false;
            VoxelReader w = VoxelReader.Create(em);
            float length = LanceLength(ref w, from, target, out float2 way, out _, out _);
            float2 to = d.Position.xz - from.xz;
            return math.dot(to, way) > 0f && math.dot(to, way) <= length + 3f && math.abs(to.x * way.y - to.y * way.x) <= 3f;
        }

        public static string LanceNoTarget(EntityManager em, float3 from, int3 target)
        {
            InTheWay(em, from, target, s_near);
            if (s_near.Count > 0 || DragonInTheWay(em, from, target)) return null;
            VoxelReader w = VoxelReader.Create(em);
            LanceLength(ref w, from, target, out _, out _, out bool wood);
            return wood ? null : "ninguém nessa linha";
        }

        public static void Lance(EntityManager em, Entity mage, float3 from, int3 target)
        {
            InTheWay(em, from, target, s_near);
            foreach (SpellTarget t in s_near) SpellTargets.Hurt(em, t.E, LanceWeight, mage);
            if (DragonInTheWay(em, from, target))
            {
                Dragon.Hurt(em, SpellTargets.Power * LanceWeight);
                Dragon.Fought(em, em.GetComponentData<Villager>(mage).Id);
            }
            VoxelReader w = VoxelReader.Create(em);
            LanceLength(ref w, from, target, out _, out int3 end, out bool wood);
            if (wood) Lava.Request(em, new LavaRequest { Voxel = end, Kind = LavaRequestKind.Ignite });
        }

        /// <summary>As células por onde o fogo da lança passa.</summary>
        public static void LanceCells(EntityManager em, float3 from, int3 target, List<int3> into)
        {
            VoxelReader w = VoxelReader.Create(em);
            float length = LanceLength(ref w, from, target, out float2 way, out _, out _);
            for (float at = 1f; at <= length; at += 1f)
            {
                var c = (int3)math.floor(from + new float3(way.x * at, 1.5f, way.y * at));
                if (into.Count == 0 || !into[into.Count - 1].Equals(c)) into.Add(c);
            }
        }

        /// <summary>No automático: o alvo que põe mais inimigos na linha (dois ou mais, ou um chefe), sem madeira da vila nela.</summary>
        public static bool BestLance(EntityManager em, float3 from, out int3 target)
        {
            target = default;
            var all = new List<SpellTarget>();
            SpellTargets.Near(em, from, LanceReach, all);
            int best = LanceEnemies - 1;
            foreach (SpellTarget t in all)
            {
                var cell = (int3)math.floor(t.At);
                InTheWay(em, from, cell, s_near);
                int score = s_near.Count;
                foreach (SpellTarget s in s_near) if (s.Big) score++;
                if (score <= best || Spells.NearVillageWood(em, Spell.FireLance, from, cell)) continue;
                best = score;
                target = cell;
            }
            return best >= LanceEnemies;
        }

        // ------------------------------------------------------------------ o Passo de brasa

        /// <summary>Por que não dá para reaparecer ali (null: dá): chão livre, sem lava nem água funda, a até 2 de
        /// altura, e do mesmo lado de qualquer parede fechada (à vista dele, ou a poucos passos a pé).</summary>
        public static string CannotStep(EntityManager em, float3 from, int3 to)
        {
            VoxelReader w = VoxelReader.Create(em);
            if (math.distance(from, VillagerBody.Centre(to)) > StepReach + 0.5f) return "longe demais";
            if (math.abs(to.y - (int)math.floor(from.y + 0.01f)) > StepClimb) return "alto ou baixo demais";
            if (!w.IsLoaded(to) || !Nav.IsWalkable(ref w, to)) return "não há chão livre ali";
            if (w.Water(to) > 0 && w.Water(to + new int3(0, 1, 0)) > 0) return "a água é funda ali";
            if (Lava.Near(em, to, 1)) return "há lava ali";
            using (var q = em.CreateEntityQuery(typeof(FireWallState)))
                if (!q.IsEmpty && q.GetSingleton<FireWallState>().Cells.Contains(to)) return "o muro de chamas está ali";
            if (Combat.Sees(ref w, from, VillagerBody.Centre(to))) return null;
            s_goal.Clear();
            s_goal.Add(to);
            s_path.Clear();
            bool way = Nav.FindPath(ref w, (int3)math.floor(from + new float3(0f, 0.01f, 0f)), s_goal, s_path, 400);
            return way && s_path.Count <= StepWay ? null : "há uma parede no caminho";
        }

        public static void Step(EntityManager em, Entity mage, int3 to)
        {
            VillagerBody b = em.GetComponentData<VillagerBody>(mage);
            b.Position = VillagerBody.Centre(to);
            em.SetComponentData(mage, b);
            if (em.HasComponent<PathState>(mage)) em.SetComponentData(mage, new PathState());
        }

        /// <summary>No automático: dois inimigos em cima, ou o chão marcado; vai para o lugar mais longe deles.</summary>
        public static bool BestStep(EntityManager em, float3 from, out int3 to)
        {
            to = default;
            var all = new List<SpellTarget>();
            SpellTargets.Near(em, from, StepReach + 6f, all);
            int close = 0;
            foreach (SpellTarget t in all) if (math.distance(t.At, from) <= StepDanger + t.Radius) close++;
            if (close < StepEnemies) return false;
            VoxelReader w = VoxelReader.Create(em);
            float best = StepDanger + 1f;
            for (int ring = 0; ring < 3; ring++)
                for (int k = 0; k < 16; k++)
                {
                    float a = k * math.PI / 8f, r = StepReach - 0.5f - ring * 2f;
                    var col = (int2)math.floor(from.xz + new float2(math.cos(a), math.sin(a)) * r);
                    if (!Nav.TryStandNear(ref w, col, (int)math.floor(from.y + 0.01f), StepClimb, out int3 cell)) continue;
                    float near = float.MaxValue;
                    foreach (SpellTarget t in all) near = math.min(near, math.distance(t.At, VillagerBody.Centre(cell)));
                    if (near <= best || CannotStep(em, from, cell) != null) continue;
                    best = near;
                    to = cell;
                }
            return best > StepDanger + 1f;
        }
    }
}
