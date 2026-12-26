using System.Collections.Generic;
using System.Runtime.InteropServices;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Os segundos de um pedaço de rota, no passo do grupo (a pé) ou no de cada trecho (de carroça).</summary>
    [BurstCompile]
    struct RouteTimeJob : IJob
    {
        [ReadOnly] public NativeArray<TravelStep> Steps;
        /// <summary>De carroça: o tempo de cada passo. Vazio a pé.</summary>
        [ReadOnly] public NativeArray<CartPace> Pace;
        /// <summary>A pé, blocos por segundo; de carroça, a fração do passo dela.</summary>
        public float Speed;
        public float From, To;
        /// <summary>Andando de To para From (a meia-volta): a escada que se desce agora é a que se sobe na volta.</summary>
        [MarshalAs(UnmanagedType.U1)] public bool Back;
        public NativeArray<float> Seconds;

        public void Execute()
        {
            int last = Steps.Length - 1;
            float sum = 0f;
            for (int i = math.max(0, (int)From); i < last && i < To; i++)
            {
                float part = math.min(i + 1f, To) - math.max((float)i, From);
                if (part <= 0f) continue;
                if (Pace.Length > 0) { sum += part * (i < Pace.Length ? Pace[i].Seconds : 0f); continue; }
                int3 a = Steps[i].Cell, b = Steps[i + 1].Cell, before = Steps[math.max(i - 1, 0)].Cell, after = Steps[math.min(i + 2, last)].Cell;
                sum += part * (Back ? Travel.StepLength(after, b, a, before) : Travel.StepLength(before, a, b, after));
            }
            Seconds[0] = sum / math.max(0.01f, Speed);
        }
    }

    /// <summary>
    /// A volta de um grupo chamado (EXTRA-4): quanto falta e quanto leva voltar por onde veio; a rota mais
    /// rápida, procurada em segundo plano para mostrar as horas antes da escolha; o envio desfeito; e a saída
    /// da luta, com cada um de pé levando um caído até a estrada, longe do lugar do encontro.
    /// </summary>
    public partial class TravelSystem
    {
        // ------------------------------------------------------------------ as horas

        float RouteSeconds(Entity g, float from, float to, bool back)
        {
            EntityManager em = EntityManager;
            if (em.GetBuffer<TravelStep>(g).Length < 2 || to <= from) return 0f;
            bool cart = em.HasComponent<TravelCart>(g);
            if (cart && (em.GetComponentData<TravelCart>(g).PaceDirty || em.GetBuffer<CartPace>(g).Length != em.GetBuffer<TravelStep>(g).Length - 1)) RefreshPace(g);
            using var none = new NativeArray<CartPace>(0, Allocator.TempJob);
            using var seconds = new NativeArray<float>(1, Allocator.TempJob);
            new RouteTimeJob
            {
                Steps = em.GetBuffer<TravelStep>(g, true).AsNativeArray(),
                Pace = cart ? em.GetBuffer<CartPace>(g, true).AsNativeArray() : none,
                Speed = cart ? Carts.PaceFactor(em, em.GetComponentData<TravelCart>(g).Cart) : em.GetComponentData<TravelGroup>(g).Speed,
                From = from, To = to, Back = back, Seconds = seconds,
            }.Run();
            return seconds[0];
        }

        /// <summary>Os segundos de estrada que faltam ao grupo (sem as paradas para dormir e comer).</summary>
        public float SecondsLeft(Entity g)
        {
            TravelGroup t = EntityManager.GetComponentData<TravelGroup>(g);
            return t.State == TravelState.Planning ? 0f : RouteSeconds(g, t.Progress, math.max(t.Arrive, t.Progress), false);
        }

        /// <summary>Os segundos de volta por onde o grupo veio, de onde ele está.</summary>
        public float SecondsBack(Entity g)
        {
            TravelGroup t = EntityManager.GetComponentData<TravelGroup>(g);
            return t.State == TravelState.Planning ? 0f : RouteSeconds(g, 0f, t.Progress, true);
        }

        // ------------------------------------------------------------------ a rota mais rápida

        /// <summary>As duas voltas de um grupo, com as horas de cada uma.</summary>
        public sealed class WayHome
        {
            public float Same, Fast;
            /// <summary>Há rota mais rápida que a mesma por SameRoute ou mais (e com as toras que o grupo leva).</summary>
            public bool HasFast;
            public int Logs;
            /// <summary>A mais rápida passa por um trecho que os orcs conhecem.</summary>
            public bool Known;
        }

        Pending _wayHome;
        Entity _wayHomeOf;
        bool _wayHomeCart;

        /// <summary>Procura, em segundo plano, a rota mais rápida de onde o grupo está até de onde ele saiu.</summary>
        public void AskWayHome(Entity g)
        {
            DropWayHome();
            EntityManager em = EntityManager;
            if (!CanPlan || !em.Exists(g) || !em.HasComponent<TravelGroup>(g) || em.GetBuffer<TravelStep>(g).Length == 0) return;
            TravelGroup t = em.GetComponentData<TravelGroup>(g);
            _wayHomeCart = em.HasComponent<TravelCart>(g) && (t.State != TravelState.Meeting || Recalls.DriverStands(em, g));
            int3 from = Lead(g, t);
            _wayHome = Start(from, t.From, !_wayHomeCart, _wayHomeCart, -1, stats: true);
            _wayHomeOf = g;
        }

        /// <summary>Waiting enquanto procura (Same já vale); Found com as duas; None quando ninguém perguntou por este grupo.</summary>
        public RouteAnswer WayHomeResult(Entity g, WayHome into)
        {
            EntityManager em = EntityManager;
            if (!em.Exists(g) || !em.HasComponent<TravelGroup>(g)) return RouteAnswer.None;
            into.Same = SecondsBack(g);
            into.Fast = 0f;
            into.HasFast = into.Known = false;
            into.Logs = 0;
            if (_wayHome == null || _wayHomeOf != g) return RouteAnswer.None;
            if (!_wayHome.Handle.IsCompleted) return RouteAnswer.Waiting;
            _wayHome.Handle.Complete();
            if (_wayHome.Result[WalkPlanJob.Found] == 0 || _wayHome.Stretches.Length == 0) return RouteAnswer.Found;
            RouteStretch s = _wayHome.Stretches[0];
            TravelGroup t = em.GetComponentData<TravelGroup>(g);
            into.Logs = _wayHomeCart ? 0 : _wayHome.Result[WalkPlanJob.Logs];
            if (_wayHomeCart) into.Fast = s.Seconds / math.max(0.01f, Carts.PaceFactor(em, em.GetComponentData<TravelCart>(g).Cart)) + s.Opens * CartRules.OpenSeconds / TownPaths.DriverWorkFactor(em);
            else
            {
                int hands = math.max(1, em.GetBuffer<TravelMember>(g).Length);
                into.Fast = s.Seconds * VillagerRules.WalkSpeed / math.max(0.01f, t.Speed) + s.Ladder * TravelRules.LadderSecondsPerBlock / hands;
            }
            into.HasFast = into.Same - into.Fast >= MapRules.SameRoute && into.Logs <= WoodCarried(g);
            if (into.HasFast)
            {
                _homeRoute.Clear();
                for (int i = 0; i < _wayHome.Route.Length; i++) _homeRoute.Add(_wayHome.Route[i]);
                into.Known = Near(Ambushes.Known(em), _homeRoute, 0, _homeRoute.Count - 1);
            }
            return RouteAnswer.Found;
        }

        readonly List<int3> _homeRoute = new List<int3>();

        /// <summary>A ficha fechou: a procura, se ainda corre, é solta quando acabar.</summary>
        public void DropWayHome()
        {
            if (_wayHome != null)
            {
                if (_wayHome.Handle.IsCompleted) _wayHome.Dispose();
                else _orphans.Add(_wayHome);
            }
            _wayHome = null;
            _wayHomeOf = Entity.Null;
        }

        /// <summary>O grupo já virou: na volta escolhida como a mais rápida, a rota livre até em casa é planejada
        /// do último da fila (sem ela, segue por onde veio: Finish).</summary>
        void FastHome(Entity g, ref TravelGroup t)
        {
            EntityManager em = EntityManager;
            em.RemoveComponent<RecallFast>(g);
            Routes.FastReturn(em, g, true);
            if (em.HasBuffer<TravelVia>(g)) em.GetBuffer<TravelVia>(g).Clear();
            t.Replanning = true;
        }

        // ------------------------------------------------------------------ desfazer o envio

        /// <summary>Chamado de volta antes de partir: o envio é desfeito, e todos voltam ao que faziam.</summary>
        internal void CallOff(Entity g)
        {
            if (EntityManager.Exists(g) && EntityManager.HasComponent<TravelGroup>(g)) Dissolve(g, setOff: false);
        }

        // ------------------------------------------------------------------ largar a luta

        /// <summary>Este grupo fugiu daquele há pouco: não abrem outro encontro (MapRules.FleeGrace).</summary>
        static bool Fled(EntityManager em, Entity a, Entity b, double now)
        {
            foreach ((Entity g, Entity foe) in new[] { (a, b), (b, a) })
            {
                if (!em.HasBuffer<FledFrom>(g)) continue;
                foreach (FledFrom f in em.GetBuffer<FledFrom>(g, true)) if (f.Group == foe && now < f.Until) return true;
            }
            return false;
        }

        /// <summary>
        /// Voltar agora, em luta: quem está de pé larga a luta e anda até a estrada, onde ela já está fora do
        /// alcance dos orcs (FleeChase); cada um leva o caído mais perto, e quem sobrar fica. A carroça só vai
        /// com o condutor de pé.
        /// </summary>
        internal void LeaveFight(Entity g, double now)
        {
            EntityManager em = EntityManager;
            TravelGroup t = em.GetComponentData<TravelGroup>(g);
            if (t.State != TravelState.Meeting || !em.Exists(t.Meeting) || !em.HasComponent<TravelMeeting>(t.Meeting)) return;
            int3 spot = em.GetComponentData<TravelMeeting>(t.Meeting).Cell;
            var foes = new List<Entity>();
            Ambushes.Sides(em, t.Meeting, foes);
            foes.RemoveAll(f => !TravelRules.Enemies(t.Faction, em.GetComponentData<TravelGroup>(f).Faction));

            var standing = new List<Entity>();
            var fallen = new List<Entity>();
            bool afoot = false;
            foreach (TravelMember m in em.GetBuffer<TravelMember>(g))
            {
                if (!em.Exists(m.Member)) continue;
                afoot |= m.Stage != TravelStage.OnRoad;
                if (em.HasComponent<Captive>(m.Member)) continue;
                if (em.HasComponent<KnockedOut>(m.Member)) fallen.Add(m.Member);
                else standing.Add(m.Member);
            }
            if (standing.Count == 0) return;
            bool drives = Recalls.DriverStands(em, g);
            foreach (Entity v in standing)
            {
                int best = -1;
                float d = float.MaxValue;
                for (int i = 0; i < fallen.Count; i++)
                {
                    float here = math.distancesq(Travel.PositionOf(em, v), Travel.PositionOf(em, fallen[i]));
                    if (here >= d) continue;
                    d = here;
                    best = i;
                }
                if (best < 0) break;
                if (afoot)
                {
                    if (em.HasComponent<CarriedOut>(fallen[best])) em.SetComponentData(fallen[best], new CarriedOut { Carrier = v });
                    else em.AddComponentData(fallen[best], new CarriedOut { Carrier = v });
                }
                fallen.RemoveAt(best);
            }
            foreach (Entity v in fallen) Leave(g, v); // ficam: vale a regra de cativo
            var captive = new List<Entity>();
            foreach (TravelMember m in em.GetBuffer<TravelMember>(g)) if (em.Exists(m.Member) && em.HasComponent<Captive>(m.Member)) captive.Add(m.Member);
            foreach (Entity v in captive) Leave(g, v);
            if (em.HasComponent<TravelCart>(g) && !drives) LeaveCart(g);

            t = em.GetComponentData<TravelGroup>(g);
            t.Meeting = Entity.Null;
            t.State = TravelState.Going;
            t.Recalled = false;
            VoxelWorldConfig config = _config.GetSingleton<VoxelWorldConfig>();
            LoadAnchors();
            TurnBack(g, ref t, "a vila", config);
            if (afoot)
            {
                // A estrada de volta, já longe do lugar da luta.
                DynamicBuffer<TravelStep> route = em.GetBuffer<TravelStep>(g);
                int board = math.clamp((int)t.Progress, 0, route.Length - 1), last = math.clamp(t.Arrive, board, route.Length - 1);
                while (board < last && math.distance((float2)route[board].Cell.xz, (float2)spot.xz) < MapRules.FleeChase) board++;
                t.Board = board;
                t.Rejoin = true;
                DynamicBuffer<TravelMember> members = em.GetBuffer<TravelMember>(g);
                for (int i = 0; i < members.Length; i++)
                {
                    TravelMember m = members[i];
                    if (m.Stage == TravelStage.Afoot) m.Stage = TravelStage.ToStart;
                    members[i] = m;
                }
                em.AddComponent<Escaping>(g);
            }
            em.SetComponentData(g, t);
            DynamicBuffer<FledFrom> fled = em.HasBuffer<FledFrom>(g) ? em.GetBuffer<FledFrom>(g) : em.AddBuffer<FledFrom>(g);
            fled.Clear();
            foreach (Entity f in foes) fled.Add(new FledFrom { Group = f, Until = now + MapRules.FleeGrace });
            if (!afoot) return;
            int3 to = em.GetBuffer<TravelStep>(g)[t.Board].Cell;
            VillagerSystem villagers = World.GetExistingSystemManaged<VillagerSystem>();
            foreach (Entity v in standing)
            {
                _ordered.Remove(v);
                _targets.Remove(v);
                if (em.HasComponent<Villager>(v)) villagers?.OrderMove(v, to, quiet: true);
            }
        }

        /// <summary>A carroça fica onde está, com a carga: o grupo segue sem ela, a pé.</summary>
        void LeaveCart(Entity g)
        {
            EntityManager em = EntityManager;
            TravelCart tc = em.GetComponentData<TravelCart>(g);
            if (em.Exists(tc.Cart) && em.HasComponent<Cart>(tc.Cart))
            {
                Cart c = em.GetComponentData<Cart>(tc.Cart);
                c.Group = Entity.Null;
                em.SetComponentData(tc.Cart, c);
                UnyokeOx(tc.Cart);
                var stopped = new CartArrived { Cell = c.Cell, There = false };
                if (em.HasComponent<CartArrived>(tc.Cart)) em.SetComponentData(tc.Cart, stopped);
                else em.AddComponentData(tc.Cart, stopped);
            }
            em.RemoveComponent<TravelCart>(g);
            em.RemoveComponent<CartPace>(g);
            var members = new List<Entity>();
            float speed = float.MaxValue;
            foreach (TravelMember m in em.GetBuffer<TravelMember>(g)) members.Add(m.Member);
            foreach (Entity m in members) if (em.Exists(m)) speed = math.min(speed, TravelRules.SpeedOf(em, m));
            TravelGroup t = em.GetComponentData<TravelGroup>(g);
            t.Speed = speed == float.MaxValue ? VillagerRules.WalkSpeed : speed * Marks.TravelFactor(em, members);
            em.SetComponentData(g, t);
        }

        /// <summary>
        /// Um membro que anda até a estrada depois de o grupo largar a luta. O caído vai atrás de quem o leva e
        /// entra na estrada com ele; quem cai na saída, ou cujo carregador cai, fica. Devolve true quando este
        /// membro já foi tratado aqui.
        /// </summary>
        bool FleeStep(Entity g, int index, out bool gone)
        {
            EntityManager em = EntityManager;
            gone = false;
            Entity v = em.GetBuffer<TravelMember>(g)[index].Member;
            if (!em.HasComponent<KnockedOut>(v))
            {
                if (em.HasComponent<CarriedOut>(v)) em.RemoveComponent<CarriedOut>(v); // tratado no caminho: anda sozinho
                return false;
            }
            Entity carrier = em.HasComponent<CarriedOut>(v) ? em.GetComponentData<CarriedOut>(v).Carrier : Entity.Null;
            bool there = carrier != Entity.Null && em.Exists(carrier) && !em.HasComponent<KnockedOut>(carrier) && !em.HasComponent<Captive>(carrier)
                && em.HasComponent<OnJourney>(carrier) && em.GetComponentData<OnJourney>(carrier).Group == g;
            if (!there)
            {
                if (em.HasComponent<CarriedOut>(v)) em.RemoveComponent<CarriedOut>(v);
                Leave(g, v);
                gone = true;
                return true;
            }
            if (em.HasComponent<Travelling>(carrier))
            {
                em.RemoveComponent<CarriedOut>(v);
                GetOn(g, index);
                return true;
            }
            // Arrastado: um passo atrás de quem o leva, sem entrar nele.
            VillagerBody lead = em.GetComponentData<VillagerBody>(carrier), body = em.GetComponentData<VillagerBody>(v);
            float3 back = new float3(math.sin(lead.Heading), 0f, math.cos(lead.Heading)) * CarryGap;
            body.Position = lead.Position - back;
            body.Heading = lead.Heading;
            em.SetComponentData(v, body);
            return true;
        }

        /// <summary>A distância entre quem leva e o caído (a largura de um aldeão e uma folga).</summary>
        const float CarryGap = 1.5f;

        /// <summary>A carroça de quem largou a luta anda com o condutor até a estrada.</summary>
        void CartFollows(Entity g)
        {
            EntityManager em = EntityManager;
            TravelCart tc = em.GetComponentData<TravelCart>(g);
            if (!em.Exists(tc.Cart) || !em.Exists(tc.Driver) || !em.HasComponent<VillagerBody>(tc.Driver) || em.HasComponent<Travelling>(tc.Driver)) return;
            Cart c = em.GetComponentData<Cart>(tc.Cart);
            c.Cell = em.GetComponentData<VillagerBody>(tc.Driver).Feet;
            em.SetComponentData(tc.Cart, c);
        }
    }
}
