using System.Collections.Generic;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>O Mago de Fogo (H4-6, Parte D): a Brasa (0 a 100) e a regra automática de lutar com a lança.</summary>
    public struct FireMage : IComponentData
    {
        public float Brasa;
        /// <summary>"Lutar com lança de fogo quando há ataque" (desligada de início).</summary>
        public bool AutoLance;
        /// <summary>Quando pode acalmar o dragão de novo (uma vez a cada 5 dias).</summary>
        public double CalmAgainAt;
        public double NextLance;

        public static bool Is(EntityManager em, Entity v) => em.Exists(v) && em.HasComponent<FireMage>(v);
    }

    /// <summary>Os números do Mago de Fogo (H4-6, Parte D).</summary>
    public static class MageRules
    {
        public const float MaxBrasa = 100f;
        /// <summary>A Brasa refaz tanto por hora a até tanto de lava ou do altar; sem casa só dele, pela metade.</summary>
        public const float RefillPerHour = 10f, RefillReach = 6f, NoHouseShare = 0.5f;
        /// <summary>Calor que acompanha: num raio de tanto, o frio é 0.</summary>
        public const float WarmReach = 8f;
        public const float LanceCost = 8f, LanceReach = 10f, LanceDamage = 6f, LanceSeconds = 1.5f;
        public const int LanceBurn = 1;
        public const float WallCost = 30f, WallSeconds = 30f, WallHurt = 0.3f;
        public const int WallLength = 7;
        public const float CoolCost = 25f;
        public const int CoolRadius = 4;
        public const float CallCost = 25f, CallReach = 10f, CallDays = 1f;
        public const float CalmCost = 50f, CalmEveryDays = 5f;
        // O rito.
        public const int CatalystCores = 1, CatalystCrystals = 2;
        public const int AltarObsidian = 12, AltarCatalyst = 1;
        /// <summary>O altar só a até tanto de lava.</summary>
        public const int AltarLavaReach = 2;
        public const float RiteDays = 3f;
        public const int RiteFood = 6;
        /// <summary>Sem traje, o rito falha no primeiro dia e ele sai com tanto da vida.</summary>
        public const float RiteFailHealth = 0.2f;
        public const float RiteFailDays = 1f;
    }

    public static class FireMages
    {
        /// <summary>Onde estão os Magos de Fogo agora (o calor que os acompanha).</summary>
        public static void Warmers(EntityManager em, List<float3> into)
        {
            into.Clear();
            using var q = em.CreateEntityQuery(typeof(FireMage), typeof(VillagerBody));
            if (q.IsEmpty) return;
            using var bodies = q.ToComponentDataArray<VillagerBody>(Allocator.Temp);
            foreach (VillagerBody b in bodies) into.Add(b.Position);
        }
    }
}
