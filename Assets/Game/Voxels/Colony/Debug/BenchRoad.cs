using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// Bancada: uma estrada pronta, com rampa em cada desnível, da vila até um lugar (o que uma frente
    /// de obra faria). A carroça não sobe paredão, por regra do jogo: sem isto, a cena de quem viaja de
    /// carroça num relevo com degraus mostra só a carroça parada.
    /// </summary>
    static class BenchRoad
    {
        public static string Build(BenchCall c)
        {
            EntityManager em = c.Em;
            TravelSystem travel = em.World.GetExistingSystemManaged<TravelSystem>();
            if (travel == null) throw new BenchError("Sem o sistema de viagens neste mundo.");
            int3 from = Carts.ParkingSpot(em);
            foreach (Entity e in BenchCall.All<Cart>(em)) { from = em.GetComponentData<Cart>(e).Cell; break; }
            var stops = new List<int3> { from };
            if (c.Has("passando")) stops.Add(c.Pos("passando"));
            string where;
            if (c.Has("para")) { stops.Add(c.Pos("para")); where = c.Str("para"); }
            else
            {
                Town town = em.GetComponentData<Town>(c.Town("vila"));
                stops.Add(Trade.TownGate(em, town));
                where = town.Name.ToString();
            }
            var road = new List<int3>();
            for (int i = 0; i + 1 < stops.Count; i++)
            {
                var part = new List<int3>();
                if (!travel.FootRouteNow(stops[i], stops[i + 1], part)) throw new BenchError($"Não há caminho a pé de {stops[i]} a {stops[i + 1]}, nem com escada.");
                for (int k = road.Count == 0 ? 0 : 1; k < part.Count; k++) road.Add(part[k]);
            }
            int edits = Lay(em, travel, road, out int steps);
            RoadIndex.Mark(em);
            DebugBench.LastSpot = road[road.Count / 2];
            return $"Estrada até {where}: {road.Count} blocos, {steps} de subida ou descida em rampa, {edits} blocos mudados (vale no próximo quadro).";
        }

        /// <summary>
        /// O perfil da estrada: a altura do chão, amaciada para subir no máximo 1 a cada
        /// bloco (a média entre o maior perfil que passa por baixo do chão e o menor que passa por cima:
        /// metade corte, metade aterro), presa ao chão nas duas pontas.
        /// </summary>
        static int[] Grade(List<int> ground)
        {
            int n = ground.Count;
            var low = new float[n];
            var high = new float[n];
            const float slope = 1f; // um degrau de 1 por passo: a carroça sobe, e a vala fica curta
            for (int i = 0; i < n; i++) low[i] = high[i] = ground[i];
            for (int i = 1; i < n; i++) { low[i] = math.min(low[i], low[i - 1] + slope); high[i] = math.max(high[i], high[i - 1] - slope); }
            for (int i = n - 2; i >= 0; i--) { low[i] = math.min(low[i], low[i + 1] + slope); high[i] = math.max(high[i], high[i + 1] - slope); }
            var grade = new int[n];
            for (int i = 0; i < n; i++)
            {
                float g = (low[i] + high[i]) * 0.5f;
                g = math.clamp(g, ground[0] - i * slope, ground[0] + i * slope);
                g = math.clamp(g, ground[n - 1] - (n - 1 - i) * slope, ground[n - 1] + (n - 1 - i) * slope);
                grade[i] = (int)math.floor(g + 1e-3f);
            }
            return grade;
        }

        public static int Lay(EntityManager em, TravelSystem travel, List<int3> road, out int steps)
        {
            var ground = new List<int>(road.Count);
            foreach (int3 r in road) ground.Add(travel.WetAt(r) ? r.y + 1 : r.y);
            int[] grade = Grade(ground);
            steps = 0;
            for (int i = 1; i < grade.Length; i++) steps += math.abs(grade[i] - grade[i - 1]);
            // Uma altura por coluna: o meio da estrada manda; as beiras (3 de largura) seguem o passo delas.
            var height = new Dictionary<int2, int>();
            for (int i = 0; i < road.Count; i++) height.TryAdd(road[i].xz, grade[i]);
            for (int i = 0; i < road.Count; i++)
                for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                    height.TryAdd(road[i].xz + new int2(dx, dz), grade[i]);
            int edits = 0;
            void Put(int3 at, ushort block) { VoxelWorldBootstrap.RequestEdit(em, at, block); edits++; }
            foreach (var column in height)
            {
                int2 xz = column.Key;
                int feet = column.Value;
                for (int y = feet + CharacterScale.BodyCells + 2; y >= feet; y--)
                    if (travel.BlockAt(new int3(xz.x, y, xz.y)) != BlockIds.Air) Put(new int3(xz.x, y, xz.y), BlockIds.Air);
                Put(new int3(xz.x, feet - 1, xz.y), BlockIds.Road);
                for (int y = feet - 2; y >= feet - 2 - TravelRules.MostLadder; y--)
                {
                    var at = new int3(xz.x, y, xz.y);
                    if (travel.SolidAt(at)) break;
                    Put(at, BlockIds.Stone);
                }
            }
            return edits;
        }
    }

    public partial class TravelSystem
    {
        /// <summary>Uma rota a pé aqui e agora, com escada nova onde precisar (a bancada: por onde passaria a estrada).</summary>
        public bool FootRouteNow(int3 from, int3 to, List<int3> route)
        {
            if (!Ground(from, out from) || !Ground(to, out to)) return false;
            return PlanOnFoot(from, to, route, ladders: true);
        }

        /// <summary>Uma estrada pronta com rampas de um ponto a outro, como o comando `estrada` (testes). Quantos blocos de rota, 0 sem caminho.</summary>
        public int LayRoadNow(int3 from, int3 to)
        {
            var road = new List<int3>();
            if (!FootRouteNow(from, to, road)) return 0;
            BenchRoad.Lay(EntityManager, this, road, out _);
            RoadIndex.Mark(EntityManager);
            return road.Count;
        }

        /// <summary>O voxel é sólido (carregado, editado ou gerado)?</summary>
        public bool SolidAt(int3 at)
        {
            if (!CanPlan) return false;
            EntityManager.CompleteAllTrackedJobs();
            return Surface().IsSolid(at);
        }

        /// <summary>Há água nestes pés?</summary>
        public bool WetAt(int3 feet)
        {
            if (!CanPlan) return false;
            EntityManager.CompleteAllTrackedJobs();
            return Surface().Wet(feet);
        }
    }
}
