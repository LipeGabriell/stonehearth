using System.Collections.Generic;
using System.Runtime.InteropServices;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Num grupo que o jogo mandou sozinho (quem busca a carroça parada, quem foge, quem volta do
    /// socorro): tem pino, e não tem "Chamar de volta".</summary>
    public struct SentByGame : IComponentData
    {
        /// <summary>Está indo para casa.</summary>
        [MarshalAs(UnmanagedType.U1)] public bool Home;
    }

    /// <summary>Num grupo chamado de volta: a volta é pela rota mais rápida, planejada quando ele vira.</summary>
    public struct RecallFast : IComponentData { }

    /// <summary>Num grupo que largou a luta: os grupos de quem fugiu, que não abrem outro encontro com ele até então.</summary>
    [InternalBufferCapacity(1)]
    public struct FledFrom : IBufferElementData
    {
        public Entity Group;
        public double Until;
    }

    /// <summary>Num grupo que largou a luta, enquanto todos andam até a estrada.</summary>
    public struct Escaping : IComponentData { }

    /// <summary>Num caído levado para fora da luta: quem o leva. Anda atrás dele até a estrada.</summary>
    public struct CarriedOut : IComponentData
    {
        public Entity Carrier;
    }

    /// <summary>Por que um grupo não pode ser chamado de volta.</summary>
    public enum RecallBlock : byte { None, NotOurs, Returning, ByGame, NobodyStanding }

    /// <summary>O que se perde ao chamar um grupo de volta, pela tarefa dele.</summary>
    public enum RecallLoss : byte { Nothing, Cargo, Line, CityLine, Material, Unfinished, Finds, PostAsIs, CartAsIs, Ignored, Proposal, Tribute, Stays, Founding }

    /// <summary>
    /// Chamar de volta (EXTRA-4): quem pode, o que custa, e a ordem. A meia-volta é a de sempre
    /// (Travel.Recall); aqui ficam as contas de cada tarefa, o envio desfeito de quem ainda não partiu e
    /// a saída da luta (TravelSystem.LeaveFight). Nada disto se desfaz: para seguir viagem, manda-se de novo.
    /// </summary>
    public static class Recalls
    {
        public static RecallBlock Blocked(EntityManager em, Entity group)
        {
            if (group == Entity.Null || !em.Exists(group) || !em.HasComponent<TravelGroup>(group)) return RecallBlock.NotOurs;
            TravelGroup t = em.GetComponentData<TravelGroup>(group);
            if (t.Faction != TravelFaction.Village) return RecallBlock.NotOurs;
            if (t.Homeward || t.Errand == TravelErrand.Home) return RecallBlock.Returning;
            if (em.HasComponent<SentByGame>(group)) return RecallBlock.ByGame;
            if (t.Recalled && t.State != TravelState.Meeting) return RecallBlock.Returning;
            // A carroça que traz o que sobrou da ruína: a volta já é a volta.
            if (LineOf(em, group, out Entity post) && em.GetComponentData<Outpost>(post).Phase is OutpostPhase.Ruin or OutpostPhase.Lost
                && em.GetComponentData<Outpost>(post).CartAt == CartEnd.Village) return RecallBlock.Returning;
            if (t.State == TravelState.Meeting && !AnyStanding(em, group)) return RecallBlock.NobodyStanding;
            return RecallBlock.None;
        }

        /// <summary>O motivo, para o botão apagado (null: pode).</summary>
        public static string Why(RecallBlock block) => block switch
        {
            RecallBlock.Returning => "já voltando",
            RecallBlock.NobodyStanding => "ninguém de pé",
            RecallBlock.None => null,
            _ => "",
        };

        /// <summary>Chamado de volta durante a luta: vira quando ela acabar.</summary>
        public static bool AfterFight(EntityManager em, Entity group)
        {
            if (!em.Exists(group) || !em.HasComponent<TravelGroup>(group)) return false;
            TravelGroup t = em.GetComponentData<TravelGroup>(group);
            return t.Recalled && t.State == TravelState.Meeting;
        }

        /// <summary>O grupo já saiu (alguém na estrada, ou já esteve nela); antes disso, chamar de volta desfaz o envio.</summary>
        public static bool SetOff(EntityManager em, Entity group)
        {
            TravelGroup t = em.GetComponentData<TravelGroup>(group);
            if (t.State == TravelState.Planning) return false;
            if (t.State == TravelState.Meeting || t.Rejoin || t.Homeward || t.Entry >= 0) return true;
            foreach (TravelMember m in em.GetBuffer<TravelMember>(group, true)) if (m.Stage != TravelStage.ToStart) return true;
            return false;
        }

        static bool AnyStanding(EntityManager em, Entity group)
        {
            foreach (TravelMember m in em.GetBuffer<TravelMember>(group, true))
                if (em.Exists(m.Member) && !em.HasComponent<KnockedOut>(m.Member) && !em.HasComponent<Captive>(m.Member)) return true;
            return false;
        }

        /// <summary>O posto ou a cidade cuja linha este grupo de carroça serve.</summary>
        static bool LineOf(EntityManager em, Entity group, out Entity post)
        {
            post = Entity.Null;
            if (!em.HasComponent<TravelCart>(group)) return false;
            post = em.GetComponentData<TravelCart>(group).Owner;
            return post != Entity.Null && em.Exists(post) && em.HasComponent<Outpost>(post);
        }

        // ------------------------------------------------------------------ o que se perde

        /// <summary>O que se perde chamando este grupo agora (relation: a relação que cai, no socorro).</summary>
        public static RecallLoss Loss(EntityManager em, Entity group, out float relation)
        {
            relation = 0f;
            TravelGroup t = em.GetComponentData<TravelGroup>(group);
            if (LineOf(em, group, out Entity post))
            {
                if (em.GetComponentData<Outpost>(post).Phase is OutpostPhase.Loading or OutpostPhase.Travelling) return RecallLoss.Founding;
                return Cities.IsCity(em, post) ? RecallLoss.CityLine : RecallLoss.Line;
            }
            switch (t.Errand)
            {
                case TravelErrand.Deliver: return RecallLoss.Cargo;
                case TravelErrand.Works: return AtTheEnd(em, group, t) ? RecallLoss.Unfinished : RecallLoss.Material;
                case TravelErrand.Expedition: return RecallLoss.Finds;
                case TravelErrand.Help: return RecallLoss.CartAsIs;
                case TravelErrand.Rescue:
                    relation = TownRaids.IgnoredCost(em, group);
                    return relation > 0f ? RecallLoss.Ignored : RecallLoss.Nothing;
                case TravelErrand.Embassy: return RecallLoss.Proposal;
                case TravelErrand.Tribute: return RecallLoss.Tribute;
            }
            foreach (TravelMember m in em.GetBuffer<TravelMember>(group, true))
            {
                if (!em.Exists(m.Member)) continue;
                if (em.HasComponent<PostRelief>(m.Member)) return RecallLoss.PostAsIs;
                if (Outposts.Moving(em, m.Member)) return RecallLoss.Stays;
            }
            return RecallLoss.Nothing;
        }

        /// <summary>A linha de custo ao lado do botão (null: nada se perde).</summary>
        public static string LossText(RecallLoss loss, float relation = 0f) => loss switch
        {
            RecallLoss.Cargo => "a carga volta inteira",
            RecallLoss.Line => "a carga volta · a viagem não conta para a carta",
            RecallLoss.CityLine => "a carga e o imposto voltam · a viagem não liga a cidade",
            RecallLoss.Material => "o material volta",
            RecallLoss.Unfinished => "a obra fica incompleta",
            RecallLoss.Finds => "volta sem achados · o caminho até aqui fica no mapa",
            RecallLoss.PostAsIs => "o posto fica como está",
            RecallLoss.CartAsIs => "a emboscada fica como está",
            RecallLoss.Ignored => $"socorro ignorado · relação −{relation:0.00}",
            RecallLoss.Proposal => "a proposta não é entregue",
            RecallLoss.Tribute => "a comida volta · os 6 dias não contam",
            RecallLoss.Stays => "continua morando onde morava",
            RecallLoss.Founding => "a fundação é cancelada · a carga volta",
            _ => null,
        };

        static bool AtTheEnd(EntityManager em, Entity group, in TravelGroup t) => t.State != TravelState.Planning && em.GetBuffer<TravelStep>(group, true).Length > 0 && t.Progress >= t.Arrive;

        /// <summary>Os dois lados de um encontro, e o que fica para trás se o grupo sair dele agora.</summary>
        public struct Fight
        {
            public int Standing, Hurt, Down, Foes, FoesHurt;
            /// <summary>Caídos que ninguém leva.</summary>
            public int Left;
            /// <summary>A carroça fica (o condutor não está de pé), e as pilhas que ficam com ela e no chão.</summary>
            public bool CartStays;
            public int Piles;
        }

        public static Fight FightOf(EntityManager em, Entity group)
        {
            var f = new Fight();
            TravelGroup t = em.GetComponentData<TravelGroup>(group);
            foreach (TravelMember m in em.GetBuffer<TravelMember>(group, true))
            {
                if (!em.Exists(m.Member) || em.HasComponent<Captive>(m.Member)) continue;
                if (em.HasComponent<KnockedOut>(m.Member)) { f.Down++; continue; }
                f.Standing++;
                if (em.HasComponent<VillagerNeeds>(m.Member) && em.GetComponentData<VillagerNeeds>(m.Member).Health < 0.5f) f.Hurt++;
            }
            f.Left = math.max(0, f.Down - f.Standing);
            if (t.Meeting != Entity.Null && em.Exists(t.Meeting) && em.HasComponent<TravelMeeting>(t.Meeting))
            {
                var sides = new List<Entity>();
                Ambushes.Sides(em, t.Meeting, sides);
                foreach (Entity g in sides)
                {
                    if (em.GetComponentData<TravelGroup>(g).Faction != TravelFaction.Orcs) continue;
                    foreach (TravelMember m in em.GetBuffer<TravelMember>(g, true))
                    {
                        if (!em.Exists(m.Member) || !em.HasComponent<Raider>(m.Member)) continue;
                        Raider r = em.GetComponentData<Raider>(m.Member);
                        if (r.Health <= 0f) continue;
                        f.Foes++;
                        if (r.Health < r.MaxHealth * 0.5f) f.FoesHurt++;
                    }
                }
                float3 at = VillagerBody.Centre(em.GetComponentData<TravelMeeting>(t.Meeting).Cell);
                using var q = em.CreateEntityQuery(ComponentType.ReadOnly<GroundItem>());
                using var items = q.ToComponentDataArray<GroundItem>(Allocator.Temp);
                foreach (GroundItem item in items)
                    if (item.Count > 0 && math.distance(VillagerBody.Centre(item.Cell), at) <= TravelRules.QuietReach) f.Piles += Outposts.Stacks(item.Count);
            }
            if (em.HasComponent<TravelCart>(group))
            {
                TravelCart cart = em.GetComponentData<TravelCart>(group);
                f.CartStays = !DriverStands(em, group);
                if (f.CartStays) f.Piles += Ambushes.Piles(em, cart.Cart);
            }
            return f;
        }

        /// <summary>O condutor da carroça do grupo está de pé e ainda com ela.</summary>
        public static bool DriverStands(EntityManager em, Entity group)
        {
            if (!em.HasComponent<TravelCart>(group)) return false;
            Entity driver = em.GetComponentData<TravelCart>(group).Driver;
            if (driver == Entity.Null || !em.Exists(driver) || em.HasComponent<KnockedOut>(driver) || em.HasComponent<Captive>(driver)) return false;
            foreach (TravelMember m in em.GetBuffer<TravelMember>(group, true)) if (m.Member == driver) return true;
            return false;
        }

        // ------------------------------------------------------------------ a ordem

        /// <summary>
        /// Chama o grupo de volta. Quem ainda não partiu desfaz o envio na hora. Na estrada, vira pela mesma
        /// rota ou (fast) pela mais rápida que houver. Em luta, vira quando ela acabar ou (leaveFight) larga a
        /// luta agora; quem já foi chamado para depois da luta ainda pode sair já.
        /// </summary>
        public static bool Order(EntityManager em, Entity group, bool fast = false, bool leaveFight = false)
        {
            // EXTRA-8: chamar de volta uma carroça quebrada é largá-la.
            if (em.Exists(group) && em.HasComponent<TravelCart>(group) && em.GetComponentData<Cart>(em.GetComponentData<TravelCart>(group).Cart).Broken)
                return CartCare.Abandon(em, em.GetComponentData<TravelCart>(group).Cart);
            if (Blocked(em, group) != RecallBlock.None) return false;
            TravelSystem travel = em.World.GetExistingSystemManaged<TravelSystem>();
            if (travel == null) return false;
            TravelGroup t = em.GetComponentData<TravelGroup>(group);
            double now = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;
            bool setOff = SetOff(em, group);
            if (!t.Recalled)
            {
                int3 at = Where(em, group, t);
                bool cart = em.HasComponent<TravelCart>(group);
                Entity who = em.GetBuffer<TravelMember>(group, true).Length > 0 ? em.GetBuffer<TravelMember>(group, true)[0].Member : Entity.Null;
                string text = $"{(cart ? "A carroça" : "O grupo")} para {t.Destination} {(cart ? "foi chamada" : "foi chamado")} de volta.";
                Settle(em, group, t, setOff, now);
                ColonyLog.Post(em, text, MessageKind.Villager, at, who);
            }
            if (!em.Exists(group)) return true;
            if (!setOff) { travel.CallOff(group); return true; }
            t = em.GetComponentData<TravelGroup>(group);
            t.Recalled = true;
            em.SetComponentData(group, t);
            if (fast && !em.HasComponent<RecallFast>(group)) em.AddComponent<RecallFast>(group);
            else if (!fast && em.HasComponent<RecallFast>(group)) em.RemoveComponent<RecallFast>(group);
            if (leaveFight && t.State == TravelState.Meeting) travel.LeaveFight(group, now);
            return true;
        }

        static int3 Where(EntityManager em, Entity group, in TravelGroup t)
        {
            DynamicBuffer<TravelStep> route = em.GetBuffer<TravelStep>(group, true);
            return route.Length == 0 ? t.From : route[math.clamp((int)t.Progress, 0, route.Length - 1)].Cell;
        }

        /// <summary>As contas da tarefa que não vai ser cumprida, uma vez, quando a ordem é dada.</summary>
        static void Settle(EntityManager em, Entity group, in TravelGroup t, bool setOff, double now)
        {
            if (LineOf(em, group, out Entity post)) Outposts.CartCalledBack(em, post, now);
            if (t.Errand == TravelErrand.Works) RoadWorks.CalledBack(em, group, AtTheEnd(em, group, t), now);
            if (t.Errand == TravelErrand.Expedition && setOff) Journeys.CalledBack(em, group);
            if (t.Errand == TravelErrand.Tribute) StanceActions.TributeDidNotLeave(em);
            if (t.Errand == TravelErrand.Embassy && em.HasComponent<EmissaryTrip>(group)) em.RemoveComponent<EmissaryTrip>(group);
            if (t.Errand == TravelErrand.Rescue) TownRaids.CalledBack(em, group);
            var members = new List<Entity>();
            foreach (TravelMember m in em.GetBuffer<TravelMember>(group, true)) if (em.Exists(m.Member)) members.Add(m.Member);
            foreach (Entity v in members)
            {
                if (em.HasComponent<AmbushHelp>(v)) em.RemoveComponent<AmbushHelp>(v);
                if (em.HasComponent<PostRelief>(v)) em.RemoveComponent<PostRelief>(v);
            }
        }
    }
}
