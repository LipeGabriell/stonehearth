using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>O fogo de um pote incendiário no chão (H4-6): fere quem está ali por alguns segundos e apaga.</summary>
    public struct PotFire : IComponentData
    {
        public int3 Cell;
        /// <summary>Segundos que ainda queima (o tempo da luta e do trabalho, não o do calendário).</summary>
        public float Left;
    }

    /// <summary>
    /// O pote incendiário fere quem está onde ele caiu: 20% da vida por segundo, por 3 s, aldeão ou orc.
    /// O dragão não sente (ele não é um lutador de chão). Dura menos que uma tarefa: não vai no save.
    /// </summary>
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    public partial class PotFireSystem : SystemBase
    {
        EntityQuery _fires, _raiders, _people, _fighters;

        /// <summary>O pote caiu: queima a madeira em volta (como a lava) e deixa o fogo no chão.</summary>
        public static void Land(EntityManager em, int3 cell, double now)
        {
            Fire.Ignite(em, cell, VolcanoRecipes.PotBurnRadius, now);
            Entity e = em.CreateEntity(typeof(PotFire));
            em.SetName(e, "Fogo do pote");
            em.SetComponentData(e, new PotFire { Cell = cell, Left = VolcanoRecipes.PotHurtSeconds });
        }

        protected override void OnCreate()
        {
            _fires = GetEntityQuery(typeof(PotFire));
            _raiders = GetEntityQuery(typeof(Raider), ComponentType.Exclude<Travelling>());
            _people = GetEntityQuery(typeof(VillagerNeeds), ComponentType.ReadOnly<VillagerBody>(), ComponentType.ReadOnly<Villager>(),
                ComponentType.Exclude<Travelling>(), ComponentType.Exclude<KnockedOut>(), ComponentType.Exclude<Captive>());
            _fighters = GetEntityQuery(typeof(Hearth.Fighting.Vitals), ComponentType.ReadOnly<Hearth.Fighting.CombatBody>());
            RequireForUpdate(_fires);
        }

        protected override void OnUpdate()
        {
            EntityManager em = EntityManager;
            Entity colony = Colony.Ensure(em);
            double now = em.GetComponentData<WorldTime>(colony).Seconds;
            float dt = em.GetComponentData<ColonyClock>(colony).DeltaTime(SystemAPI.Time.DeltaTime);
            if (dt <= 0f) return;
            using NativeArray<Entity> fires = _fires.ToEntityArray(Allocator.Temp);
            var shares = new NativeList<float4>(fires.Length, Allocator.Temp);
            foreach (Entity e in fires)
            {
                PotFire f = em.GetComponentData<PotFire>(e);
                shares.Add(new float4(VillagerBody.Centre(f.Cell), math.min(dt, f.Left) * VolcanoRecipes.PotHurtPerSecond));
                f.Left -= dt;
                if (f.Left <= 0f) em.DestroyEntity(e);
                else em.SetComponentData(e, f);
            }
            if (shares.Length == 0) return;
            using (NativeArray<Entity> all = _raiders.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                {
                    Raider r = em.GetComponentData<Raider>(e);
                    float share = Share(shares, r.Position);
                    if (share <= 0f || r.Health <= 0f) continue;
                    r.Health -= r.MaxHealth * share; // quem cai é contado pela luta (RaidSystem)
                    em.SetComponentData(e, r);
                }
            using (NativeArray<Entity> all = _fighters.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                {
                    float share = Share(shares, em.GetComponentData<Hearth.Fighting.CombatBody>(e).Position);
                    if (share <= 0f) continue;
                    var life = em.GetComponentData<Hearth.Fighting.Vitals>(e);
                    life.Health -= life.MaxHealth * share;
                    em.SetComponentData(e, life);
                }
            using (NativeArray<Entity> all = _people.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                {
                    float share = Share(shares, em.GetComponentData<VillagerBody>(e).Position);
                    if (share <= 0f) continue;
                    VillagerNeeds n = em.GetComponentData<VillagerNeeds>(e);
                    n.Health -= share;
                    bool falls = n.Health <= 0.1f;
                    if (falls) n.Health = 0.1f;
                    em.SetComponentData(e, n);
                    if (falls) Defense.KnockDown(em, e, now);
                }
        }

        static float Share(NativeList<float4> fires, float3 at)
        {
            float share = 0f;
            foreach (float4 f in fires)
                if (math.distance(f.xz, at.xz) <= VolcanoRecipes.PotBurnRadius + 0.5f && math.abs(f.y - at.y) <= VolcanoRecipes.PotBurnRadius)
                    share = math.max(share, f.w); // dois potes no mesmo lugar não somam
            return share;
        }
    }
}
