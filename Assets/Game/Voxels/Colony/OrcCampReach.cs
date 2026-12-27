using Hearth.Voxels;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// A distância do acampamento de frente à vila e tudo o que conta com ela. Pedido do Felipe em 26/12:
    /// o acampamento do começo ficava perto demais. No mundo de verdade ele nasce a uns 170 blocos do
    /// estandarte, nunca a menos de 150. O perigo dos primeiros dias não vai embora com ele: o acampamento
    /// tem um PONTO DE RONDA no caminho a pé até a vila, a 74 blocos do estandarte (onde ele ficava antes),
    /// e é dali que se medem a patrulha, a obra notada, o posto, a estrada e o vizinho ao alcance. O mundo
    /// de teste fica com o acampamento a 74, que é o seu próprio ponto de ronda.
    /// </summary>
    public static partial class CampRules
    {
        /// <summary>O acampamento nasce a tantos blocos do estandarte (menos num mundo pequeno demais).</summary>
        public const int SiteDistance = 170, TestSiteDistance = 74;
        /// <summary>Sem lugar no anel de sempre, os outros: tantas vezes a distância, nesta ordem. Nunca
        /// mais perto que 0,9 (153 blocos); o último, só quando nenhum outro serve.</summary>
        public static readonly float[] SiteRings = { 1f, 1.1f, 0.9f, 1.25f, 1.45f };
        public static readonly float[] TestSiteRings = { 1f, 1.15f, 0.85f, 1.3f, 1.5f, 0.7f };
        /// <summary>O ponto de ronda fica no caminho até a vila, a tantos blocos do estandarte.</summary>
        public const float BeatDistance = 74f;
        /// <summary>Com o ponto de ronda a mais de tantos blocos do acampamento, a patrulha vai e volta em viagem.</summary>
        public const float BeatTravel = PatrolRules.Territory + PatrolRules.ChaseReach;
        /// <summary>O prazo do cativo e o do estandarte levado ganham o tempo da caminhada: tantas horas a cada
        /// 100 blocos entre a vila e o acampamento, e um dia a cada tantos blocos.</summary>
        public const float CaptiveHoursPer100 = 2f, BannerBlocksPerDay = 300f;

        /// <summary>O mundo de verdade (um dos três tamanhos), e não um de teste.</summary>
        public static bool Far(in VoxelWorldConfig config) => WorldSizes.Of(config) != WorldSize.Test;

        public static bool Far(EntityManager em)
        {
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<VoxelWorldConfig>());
            return !q.IsEmpty && Far(q.GetSingleton<VoxelWorldConfig>());
        }

        /// <summary>O ponto de ronda numa rota do acampamento à vila: a primeira célula a BeatDistance do estandarte.</summary>
        public static int3 BeatOn(System.Collections.Generic.List<int3> route, int3 banner)
        {
            foreach (int3 c in route) if (math.distance((float2)c.xz, (float2)banner.xz) <= BeatDistance) return c;
            return route.Count > 0 ? route[route.Count - 1] : default;
        }

        /// <summary>De onde a patrulha anda: o ponto de ronda, ou o próprio acampamento sem um.</summary>
        public static int2 BeatOf(in OrcCamp camp) => camp.Beat.Equals(int3.zero) ? camp.Location : camp.Beat.xz;

        public static bool FarBeat(in OrcCamp camp) => math.distance((float2)BeatOf(camp), (float2)camp.Location) > BeatTravel;

        /// <summary>A que distância do acampamento um lugar conta como estando: dele ou do ponto de ronda, o menor.</summary>
        public static float Near(in OrcCamp camp, int2 at) =>
            math.min(math.distance((float2)at, (float2)camp.Location), math.distance((float2)at, (float2)BeatOf(camp)));

        /// <summary>Blocos em linha reta entre a vila e um acampamento.</summary>
        static float Walk(EntityManager em, in OrcCamp camp) => math.distance((float2)Banners.HomeCell(em).xz, (float2)camp.Location);

        /// <summary>Horas que os orcs guardam um cativo antes de matá-lo.</summary>
        public static float CaptiveHours(EntityManager em, in OrcCamp camp) =>
            Combat.CaptiveDays * 24f + (Far(em) ? CaptiveHoursPer100 * Walk(em, camp) / 100f : 0f);

        /// <summary>Dias, da chegada do estandarte ao acampamento, até a vila cair.</summary>
        public static float BannerDays(EntityManager em, in OrcCamp camp) =>
            Combat.BannerDays + (Far(em) ? Walk(em, camp) / BannerBlocksPerDay : 0f);
    }
}
