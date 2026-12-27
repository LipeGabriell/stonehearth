using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    public static partial class CampRules
    {
        /// <summary>Direções tentadas em cada anel, e o giro entre uma e a seguinte (radianos).</summary>
        public const int SiteAngles = 24;
        public const float SiteTurn = 2.4f;
        /// <summary>No terreno sem as obras do jogador, chegar a até tantos blocos do estandarte já serve
        /// (o chão junto dele pode ter mudado).</summary>
        public const float SiteNear = 4f;
        /// <summary>Uma volta de mais de tantas vezes a distância só serve se não houver lugar melhor.</summary>
        public const float SiteDetour = 5f;
    }

    /// <summary>
    /// Onde o acampamento orc se instala (22/12): só um lugar de onde um bando chega a pé ao estandarte
    /// com degraus de até 2, pela rota de viagem de sempre, procurada fora do quadro. As muralhas do
    /// jogador não contam contra o lugar (vale também o terreno sem as obras dele). Sem lugar assim em
    /// nenhum anel, o de onde o bando chega mais perto, e o log de desenvolvimento diz.
    /// </summary>
    public partial class RaidSystem
    {
        enum SiteAnswer : byte { Waiting, Found, Nowhere }

        /// <summary>Uma procura em andamento (não vai ao save: ao carregar, recomeça).</summary>
        sealed class SiteSearch
        {
            public float Angle;
            public int Tried;
            public bool Natural;
            public Entity Asker;
            public int2 Best;
            public float BestGap = float.MaxValue;
            /// <summary>O ponto de ronda do melhor lugar, e o do escolhido.</summary>
            public int3 BestBeat;
            public System.Diagnostics.Stopwatch Clock = System.Diagnostics.Stopwatch.StartNew();
        }

        SiteSearch _site;
        /// <summary>O ponto de ronda do lugar escolhido por último (zero: num mundo de teste).</summary>
        int3 _siteBeat;
        /// <summary>Chega, mas dando muita volta (vem antes de qualquer lugar de onde não se chega).</summary>
        const float LongWay = 0.01f;
        readonly List<int3> _siteRoute = new List<int3>();

        /// <summary>Medidas da última escolha: rotas pedidas, milissegundos até a resposta, e quantos
        /// blocos faltam a pé até o estandarte (0: chega).</summary>
        public int SiteRoutes;
        public double SiteMs;
        public float SiteGap;
        /// <summary>Medidas: escolhe como antes de 26/12 (74 blocos), para comparar.</summary>
        public bool SiteAsBefore;

        /// <summary>O lugar do acampamento, com um sorteio só (a direção em que a procura começa).</summary>
        SiteAnswer FindSite(int3 banner, int2? old, out int2 at)
        {
            EntityManager em = EntityManager;
            at = default;
            if (_site == null)
            {
                _siteBeat = default;
                _site = new SiteSearch { Angle = _random.NextFloat(0f, 6.283f), Asker = em.CreateEntity() };
                SiteRoutes = 0;
            }
            var cfg = SystemAPI.GetSingleton<VoxelWorldConfig>();
            int2 size = cfg.WorldSizeInColumns * cfg.SubchunkSize.xz;
            var terrain = VoxelWorldBootstrap.TerrainContextOf(em);
            bool far = CampRules.Far(cfg) && !SiteAsBefore;
            float[] rings = far ? CampRules.SiteRings : CampRules.TestSiteRings;
            int radius = math.min(far ? CampRules.SiteDistance : CampRules.TestSiteDistance, math.cmin(size) / 3);
            TravelSystem travel = World.GetExistingSystemManaged<TravelSystem>();
            for (; _site.Tried < CampRules.SiteAngles * rings.Length; _site.Tried++, _site.Natural = false)
            {
                float angle = _site.Angle + CampRules.SiteTurn * _site.Tried;
                float ring = radius * rings[_site.Tried / CampRules.SiteAngles];
                int2 spot = banner.xz + (int2)math.round(new float2(math.cos(angle), math.sin(angle)) * ring);
                if (math.any(spot < 5) || math.any(spot >= size - 5)) continue;
                if (old.HasValue && math.distance((float2)spot, (float2)old.Value) < CampRules.NewCampFarFromOld) continue;
                TerrainColumn column = TerrainGenerator.Column(spot.x, spot.y, terrain);
                if (column.HasWater) continue;
                if (travel == null) { SiteGap = 0f; return Chosen(spot, out at); } // mundos de teste sem viagem
                // Depois do primeiro que não serve, conta-se de uma vez de onde se chega a pé: o resto nem pede rota.
                if (_site.BestGap > LongWay && _site.BestGap < float.MaxValue)
                {
                    if (!VillageGoal(banner, out int3 home)) home = banner;
                    if (!travel.FloodLater(_site.Asker, home)) return SiteAnswer.Waiting;
                    if (!travel.Reaches(_site.Asker, spot)) continue;
                }
                if (!VillageGoal(banner, out int3 goal) || !travel.GroundAt(new int3(spot.x, column.Surface + 1, spot.y), out int3 from)) continue;
                while (true)
                {
                    RouteAnswer answer = travel.RouteLater(_site.Asker, from, goal, _siteRoute, nearWithin: CampRules.AnyDistance, natural: _site.Natural);
                    if (answer == RouteAnswer.Waiting) return SiteAnswer.Waiting;
                    SiteRoutes++;
                    float gap = answer == RouteAnswer.Found ? math.distance((float3)_siteRoute[_siteRoute.Count - 1], (float3)goal) : float.MaxValue * 0.5f;
                    if (gap <= (_site.Natural ? CampRules.SiteNear : 0f) && _siteRoute.Count > CampRules.SiteDetour * ring) gap = LongWay;
                    else if (gap <= (_site.Natural ? CampRules.SiteNear : 0f)) { SiteGap = 0f; if (far) _siteBeat = CampRules.BeatOn(_siteRoute, banner); return Chosen(spot, out at); }
                    if (gap < _site.BestGap) { _site.BestGap = gap; _site.Best = spot; _site.BestBeat = far ? CampRules.BeatOn(_siteRoute, banner) : default; }
                    // Um acampamento que volta encontra a vila já murada: vale o terreno sem as obras.
                    if (_site.Natural || !old.HasValue) break;
                    _site.Natural = true;
                }
            }
            if (_site.BestGap < float.MaxValue)
            {
                SiteGap = _site.BestGap <= LongWay ? 0f : _site.BestGap;
                if (SiteGap > 0f) UnityEngine.Debug.LogWarning($"[Orcs] no camp site walks all the way to the village at {banner}: the nearest stops {SiteGap:0} blocks short, at {_site.Best}");
                _siteBeat = _site.BestBeat;
                return Chosen(_site.Best, out at);
            }
            Chosen(default, out _);
            return SiteAnswer.Nowhere;
        }

        SiteAnswer Chosen(int2 spot, out int2 at)
        {
            at = spot;
            World.GetExistingSystemManaged<TravelSystem>()?.ForgetFlood(_site.Asker);
            SiteMs = _site.Clock.Elapsed.TotalMilliseconds;
            if (SiteMs > 1000.0) UnityEngine.Debug.Log($"[Orcs] camp site chosen in {SiteMs:0} ms, {SiteRoutes} routes, {_site.Tried + 1} places looked at");
            EntityManager.DestroyEntity(_site.Asker);
            _site = null;
            return SiteAnswer.Found;
        }
    }
}
