using System.Collections.Generic;
using Hearth.Fighting;
using Hearth.Voxels;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Um lobo do Chamado da alcateia: luta pela vila até Until e some; não é bicho de rebanho.</summary>
    public struct SpiritWolf : IComponentData
    {
        public float3 Position;
        public float Heading, Health, Stride;
        public double Born, Until, NextLook;
        public Entity By, Prey;
        public bool Moving;
        /// <summary>O lado do inimigo que é dele (0 a 3): os três não ficam um dentro do outro.</summary>
        public byte Side;
    }

    [InternalBufferCapacity(0)]
    public struct SpiritStep : IBufferElementData
    {
        public int3 Cell;
    }

    /// <summary>A nuvem da Tempestade: de tempo em tempo marca um lugar no chão, e o raio cai nele.</summary>
    public struct StormCloud : IComponentData
    {
        public float3 Centre, Mark;
        public Entity By;
        /// <summary>No relógio do jogo; Falls é 0 sem raio marcado.</summary>
        public double Until, Next, Falls;
        public uint Seed;
        public int Bolt;
        /// <summary>O último que caiu, para o desenho.</summary>
        public float3 Struck;
        public double StruckAt;
    }

    /// <summary>EXTRA-13, lote 5: Chamado da alcateia e Tempestade.</summary>
    public static class WildSpells
    {
        public const float PackCost = 40f, PackPrep = 3f, PackReach = 8f, PackSeconds = 45f, PackHealth = 24f, PackPace = 5f, PackBite = 0.4f, PackLook = 20f, PackTouch = 1.8f;
        public const int PackWolves = 3, PackEnemies = 3;
        public const float StormCost = 50f, StormPrep = 4f, StormReach = 18f, StormRadius = 8f, StormSeconds = 12f, StormEvery = 1.5f, StormWarning = 0.75f, StormWeight = 1.5f, StormWide = 1.5f;
        public const int StormEnemies = 4;

        static readonly List<SpellTarget> s_near = new List<SpellTarget>();
        static readonly List<int3> s_path = new List<int3>(), s_goal = new List<int3>();

        public static string PackNoTarget(EntityManager em, int3 cell)
        {
            VoxelReader w = VoxelReader.Create(em);
            return Nav.IsStandable(ref w, cell) ? null : "não há chão livre ali";
        }

        public static void Pack(EntityManager em, Entity druid, int3 cell, double now)
        {
            VoxelReader w = VoxelReader.Create(em);
            float3 way = math.normalizesafe(VillagerBody.Centre(cell) - em.GetComponentData<VillagerBody>(druid).Position, new float3(0f, 0f, 1f));
            var side = new float3(way.z, 0f, -way.x);
            for (int i = 0; i < PackWolves; i++)
            {
                float3 at = VillagerBody.Centre(cell) + side * (i - 1) * 1.9f;
                if (!Nav.TryStandNear(ref w, (int2)math.floor(at.xz), cell.y, 2, out int3 feet)) feet = cell;
                Entity e = em.CreateEntity(typeof(SpiritWolf), typeof(SpiritStep));
                em.SetName(e, "Lobo espiritual");
                em.SetComponentData(e, new SpiritWolf { Position = VillagerBody.Centre(feet), Heading = math.atan2(way.x, way.z), Health = PackHealth, Born = now, Until = now + PackSeconds * CombatClock.Rate(em), By = druid, Side = (byte)i });
            }
        }

        /// <summary>O orc com um lobo espiritual em cima para e luta com ele.</summary>
        public static bool Holds(EntityManager em, Entity raider, out float3 wolf, out float touch)
        {
            wolf = default;
            touch = PackTouch + 0.5f;
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<SpiritWolf>());
            if (q.IsEmpty) return false;
            float3 at = em.GetComponentData<Raider>(raider).Position;
            using var all = q.ToComponentDataArray<SpiritWolf>(Allocator.Temp);
            foreach (SpiritWolf w in all) if (w.Prey == raider && math.distance(w.Position, at) <= touch) { wolf = w.Position; return true; }
            return false;
        }

        static int3 SideOf(int k) => k == 0 ? new int3(1, 0, 0) : k == 1 ? new int3(0, 0, -1) : k == 2 ? new int3(-1, 0, 0) : new int3(0, 0, 1);

        public static void Prowl(EntityManager em, EntityQuery wolves, float dt, double now)
        {
            using var all = wolves.ToEntityArray(Allocator.Temp);
            VoxelReader world = VoxelReader.Create(em);
            foreach (Entity e in all)
            {
                SpiritWolf w = em.GetComponentData<SpiritWolf>(e);
                if (w.Until <= now || w.Health <= 0f) { em.DestroyEntity(e); continue; }
                bool prey = SpellTargets.Is(em, w.Prey, out SpellTarget foe);
                if (now >= w.NextLook || !prey)
                {
                    w.NextLook = now + CombatClock.Rate(em);
                    prey = false;
                    SpellTargets.Near(em, w.Position, PackLook, s_near);
                    s_near.Sort((a, b) => math.distancesq(a.At, w.Position).CompareTo(math.distancesq(b.At, w.Position)));
                    DynamicBuffer<SpiritStep> way = em.GetBuffer<SpiritStep>(e);
                    way.Clear();
                    w.Prey = Entity.Null;
                    for (int i = 0; i < s_near.Count && i < 3 && !prey; i++)
                    {
                        var around = (int3)math.floor(s_near[i].At + new float3(0f, 0.05f, 0f));
                        int off = s_near[i].Radius > 0.6f ? 2 : 1;
                        // O lado dele; se não há como chegar lá, qualquer um.
                        bool found = false, there = math.distancesq(w.Position, VillagerBody.Centre(around + SideOf(w.Side) * off)) < 0.1f;
                        for (int go = 0; go < 2 && !found && !there; go++)
                        {
                            s_goal.Clear();
                            if (go == 0) s_goal.Add(around + SideOf(w.Side) * off);
                            else for (int k = 0; k < 4; k++) s_goal.Add(around + SideOf(k) * off);
                            found = Nav.FindPath(ref world, (int3)math.floor(w.Position + new float3(0f, 0.05f, 0f)), s_goal, s_path, 1500);
                        }
                        if (!there)
                        {
                            if (!found && math.distance(s_near[i].At, w.Position) > PackTouch + s_near[i].Radius) continue;
                            if (!found) s_path.Clear();
                            way = em.GetBuffer<SpiritStep>(e);
                            foreach (int3 c in s_path) way.Add(new SpiritStep { Cell = c });
                        }
                        foe = s_near[i];
                        w.Prey = foe.E;
                        prey = true;
                    }
                }
                w.Moving = false;
                bool biting = prey && math.distance(w.Position, foe.At) <= PackTouch + foe.Radius;
                if (biting)
                {
                    SpellTargets.Hurt(em, foe.E, PackBite * dt, w.By);
                    w.Health -= SpellTargets.Strength(em, foe.E) * dt;
                }
                if (prey)
                {
                    DynamicBuffer<SpiritStep> way = em.GetBuffer<SpiritStep>(e);
                    float left = PackPace * dt;
                    while (way.Length > 0 && left > 0f)
                    {
                        float3 next = VillagerBody.Centre(way[0].Cell), to = next - w.Position;
                        float far = math.length(to);
                        if (far <= left) { w.Position = next; way.RemoveAt(0); left -= far; }
                        else { w.Position += to / far * left; left = 0f; }
                        if (far > 1e-3f && math.lengthsq(to.xz) > 1e-4f) w.Heading = math.atan2(to.x, to.z);
                        w.Moving = true;
                    }
                    if (w.Moving) w.Stride += PackPace * dt * 2.6f;
                    else if (biting) w.Heading = math.atan2(foe.At.x - w.Position.x, foe.At.z - w.Position.z);
                }
                em.SetComponentData(e, w);
            }
        }

        // ------------------------------------------------------------------ a Tempestade

        public static void Storm(EntityManager em, Entity druid, float3 centre, double now)
        {
            // Uma nuvem só: a nova toma o lugar da antiga.
            using (var q = em.CreateEntityQuery(typeof(StormCloud))) em.DestroyEntity(q);
            Entity e = em.CreateEntity(typeof(StormCloud));
            em.SetName(e, "Tempestade");
            em.SetComponentData(e, new StormCloud
            {
                Centre = centre, By = druid, Until = now + StormSeconds * CombatClock.Rate(em), Next = now,
                Seed = math.hash(new int4((int3)math.floor(centre), em.GetComponentData<Villager>(druid).Id)) | 1u, StruckAt = -1e9,
            });
        }

        public static void Rain(EntityManager em, EntityQuery clouds, double now)
        {
            using var all = clouds.ToEntityArray(Allocator.Temp);
            double rate = CombatClock.Rate(em);
            foreach (Entity e in all)
            {
                StormCloud s = em.GetComponentData<StormCloud>(e);
                if (s.Falls > 0 && now >= s.Falls)
                {
                    SpellTargets.Near(em, s.Mark, StormWide, s_near);
                    foreach (SpellTarget t in s_near) SpellTargets.Hurt(em, t.E, StormWeight, s.By);
                    s.Struck = s.Mark;
                    s.StruckAt = now;
                    s.Falls = 0;
                }
                if (s.Until <= now) { em.DestroyEntity(e); continue; }
                if (s.Falls <= 0 && now >= s.Next)
                {
                    // Marca debaixo de um inimigo da área; sem nenhum, um lugar qualquer dela.
                    uint roll = math.hash(new uint2(s.Seed, (uint)s.Bolt));
                    SpellTargets.Near(em, s.Centre, StormRadius, s_near);
                    if (s_near.Count > 0) s.Mark = s_near[(int)(roll % (uint)s_near.Count)].At;
                    else
                    {
                        float a = (roll & 0xffff) / 65535f * 2f * math.PI, r = math.sqrt((roll >> 16) / 65535f) * StormRadius;
                        VoxelReader w = VoxelReader.Create(em);
                        float3 at = s.Centre + new float3(math.cos(a) * r, 0f, math.sin(a) * r);
                        s.Mark = Nav.TryStandNear(ref w, (int2)math.floor(at.xz), (int)math.floor(at.y + 0.05f), 3, out int3 feet) ? VillagerBody.Centre(feet) : at;
                    }
                    s.Falls = now + StormWarning * rate;
                    s.Next += StormEvery * rate;
                    s.Bolt++;
                }
                PutOut(em, s.Centre, StormRadius);
                em.SetComponentData(e, s);
            }
        }

        /// <summary>O que arde na área apaga: blocos e peças.</summary>
        static void PutOut(EntityManager em, float3 centre, float radius)
        {
            if (Lava.TryState(em, out LavaState lava) && lava.Burning.Count > 0)
            {
                using var burning = lava.Burning.GetKeyArray(Allocator.Temp);
                foreach (int3 c in burning) if (math.distance(((float3)c).xz + 0.5f, centre.xz) <= radius) lava.Burning.Remove(c);
            }
            using var q = em.CreateEntityQuery(typeof(BurningPart), typeof(Hearth.Voxels.Mechanics.MechanicalPart));
            if (q.IsEmpty) return;
            using var parts = q.ToEntityArray(Allocator.Temp);
            foreach (Entity p in parts)
                if (math.distance(((float3)em.GetComponentData<Hearth.Voxels.Mechanics.MechanicalPart>(p).Anchor).xz + 0.5f, centre.xz) <= radius) em.RemoveComponent<BurningPart>(p);
        }

        // ------------------------------------------------------------------ sozinho

        public static bool BestPack(EntityManager em, float3 from, out int3 cell)
        {
            cell = default;
            SpellTargets.Near(em, from, PackLook, s_near);
            if (s_near.Count < PackEnemies) return false;
            VoxelReader w = VoxelReader.Create(em);
            float3 way = math.normalizesafe(s_near[0].At - from);
            return Nav.TryStandNear(ref w, (int2)math.floor(from.xz + way.xz * 3f), (int)math.floor(from.y + 0.05f), 3, out cell);
        }

        public static bool BestStorm(EntityManager em, float3 from, out int3 cell)
        {
            cell = default;
            var all = new List<SpellTarget>();
            SpellTargets.Near(em, from, StormReach, all);
            int best = StormEnemies - 1;
            foreach (SpellTarget t in all)
            {
                int n = 0;
                foreach (SpellTarget o in all) if (math.distance(o.At, t.At) <= StormRadius) n++;
                if (n > best) { best = n; cell = (int3)math.floor(t.At + new float3(0f, 0.05f, 0f)); }
            }
            return best >= StormEnemies;
        }
    }
}
