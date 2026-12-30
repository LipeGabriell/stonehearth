using System.Collections.Generic;
using Hearth.Voxels.Construction;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    public enum CampWayState : byte { Asking, Open, NoWay }

    /// <summary>O caminho da vila até um acampamento orc: se há, quantos blocos e quantas toras de escada pede.</summary>
    public struct CampWay
    {
        public CampWayState State;
        public float Blocks;
        public int Logs;
    }

    /// <summary>
    /// M-066: o caminho até o acampamento é procurado quando a tela de ataque o mostra, em segundo plano,
    /// com a mesma busca da viagem (degraus de 2, com as escadas que um grupo da vila põe). Assim o
    /// jogador sabe antes de dar a ordem. A resposta vale por alguns segundos e é pedida de novo.
    /// </summary>
    public partial class TravelSystem
    {
        /// <summary>Segundos de tela que uma resposta vale (o jogador pode ter mexido no chão).</summary>
        const double CampWayFresh = 20.0;

        sealed class CampAsk
        {
            public Entity Asker;
            public CampWay Way;
            public bool Running;
            public double At = double.MinValue;
        }

        readonly Dictionary<int, CampAsk> _campWays = new Dictionary<int, CampAsk>();
        readonly List<int3> _campRoute = new List<int3>();

        /// <summary>As respostas guardadas deixam de valer (o chão mudou).</summary>
        public void ForgetCampWays()
        {
            foreach (CampAsk a in _campWays.Values) a.At = double.MinValue;
        }

        /// <summary>O caminho até este acampamento (0: o de frente). Asking enquanto a primeira busca corre;
        /// depois a última resposta, renovada em segundo plano.</summary>
        public CampWay WayToCamp(int campId)
        {
            EntityManager em = EntityManager;
            if (!OrcCamps.Of(em, campId, out _, out OrcCamp camp) || !camp.Built) return new CampWay { State = CampWayState.NoWay };
            if (!_campWays.TryGetValue(camp.CampId, out CampAsk ask)) _campWays[camp.CampId] = ask = new CampAsk();
            double now = UnityEngine.Time.realtimeSinceStartupAsDouble;
            if (!ask.Running && now - ask.At < CampWayFresh) return ask.Way;
            if (ask.Asker == Entity.Null || !em.Exists(ask.Asker))
            {
                ask.Asker = em.CreateEntity();
                em.SetName(ask.Asker, "CampWay");
            }
            RouteAnswer answer = RouteAnswer.None;
            int logs = 0;
            if (GroundAt(Defense.RallyPoint(em), out int3 from) && GroundAt(CampAssaults.Approach(em, camp), out int3 to))
                answer = RouteLater(ask.Asker, from, to, _campRoute, out logs, ladders: true);
            ask.Running = answer == RouteAnswer.Waiting;
            if (ask.Running) return ask.Way;
            ask.At = now;
            ask.Way = answer == RouteAnswer.Found
                ? new CampWay { State = CampWayState.Open, Blocks = Travel.Length(_campRoute), Logs = logs }
                : new CampWay { State = CampWayState.NoWay };
            return ask.Way;
        }
    }

    public static partial class CampAssaults
    {
        /// <summary>O caminho até o acampamento, para a tela de ataque (Asking sem o sistema de viagem).</summary>
        public static CampWay Way(EntityManager em, int campId = 0)
        {
            TravelSystem travel = em.World.GetExistingSystemManaged<TravelSystem>();
            return travel == null ? default : travel.WayToCamp(campId);
        }

        /// <summary>Por que o caminho impede o ataque agora (null: não impede, ou ainda não se sabe): falta
        /// caminho, faltam toras no estoque, ou quem vai não leva todas.</summary>
        public static string WayBlock(EntityManager em, in CampWay way, List<Entity> who)
        {
            if (way.State == CampWayState.NoWay)
                return $"sem caminho a pé até o acampamento. Há água funda ou um paredão de mais de {TravelRules.MostLadder} blocos no meio: faça uma ponte ou uma rampa";
            if (way.State != CampWayState.Open || way.Logs == 0) return null;
            int stock = TravelPacks.Free(em, Item.Log);
            if (stock < way.Logs) return $"{(way.Logs - stock == 1 ? "falta 1 tora" : $"faltam {way.Logs - stock} toras")} para a escada do caminho";
            int hands = 0;
            foreach (Entity v in who)
                if (em.HasComponent<Carrying>(v) && em.GetComponentData<Carrying>(v).Count == 0) hands += ItemCatalog.CarryLimit(Item.Log);
            return who.Count > 0 && hands < way.Logs ? $"o grupo não leva as {way.Logs} toras da escada (mãos livres para {hands})" : null;
        }
    }
}
