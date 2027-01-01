using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Which encounters have happened (one bit each) and the one waiting for an answer (index + 1; 0 none).</summary>
    public struct EncounterState : IComponentData
    {
        public int Seen;
        public int Pending;
    }

    /// <summary>A craftsman lent by a friendly clan: works like a villager until they go home.</summary>
    public struct Lent : IComponentData
    {
        public double Until;
    }

    /// <summary>
    /// Encounters with characters (the Stonehearth's campaigns, kept small and cosy): each comes
    /// once when its moment arrives, says who it is and what they want, and offers two choices
    /// whose consequence is said on the button.
    /// </summary>
    public static class Encounters
    {
        public struct Choice
        {
            public string Label;
        }

        public struct Def
        {
            public string Title, Text;
            public Choice[] Choices;
        }

        public static readonly Def[] All =
        {
            new Def
            {
                Title = "Vizinho em apuros",
                Text = "A chuva estragou a colheita de Ribeirão do Sol, e um mensageiro veio pedir pão.",
                Choices = new[] { new Choice { Label = "Mandar 10 pães (amizade +0,3, eles mandam 20 moedas)" }, new Choice { Label = "Agora não dá (amizade −0,05)" } },
            },
            new Def
            {
                Title = "O clã das Lebres",
                Text = "Um clã das colinas oferece uma carpinteira para trabalhar na vila por três dias.",
                Choices = new[] { new Choice { Label = "Aceitar (20 moedas pela viagem)" }, new Choice { Label = "Recusar" } },
            },
            new Def
            {
                Title = "Mascate de frutas",
                Text = "Um mascate com uma carroça de maçãs para na estrada e oferece um cesto.",
                Choices = new[] { new Choice { Label = "Comprar 10 maçãs (15 moedas)" }, new Choice { Label = "Dispensar" } },
            },
            new Def
            {
                Title = "Pedido especial",
                Text = "Uma cidade amiga quer um baú para um casamento e paga bem.",
                Choices = new[] { new Choice { Label = "Aceitar o pedido (1 baú, 80 moedas, 5 dias)" }, new Choice { Label = "Recusar" } },
            },
            new Def
            {
                Title = "A última carga de Cora",
                Text = "“Vou passar pela vila amanhã. Hoje ainda cabe uma entrega. O que deixo junto à bandeira?”",
                Choices = new[] { new Choice { Label = "3 toras para a obra" }, new Choice { Label = "3 pães para a vila" } },
            },
            new Def
            {
                Title = "Uma roda partida",
                Text = "Cora voltou a pé. “A roda da carroça rachou na curva. Com 3 toras eu consigo chegar à feira.”",
                Choices = new[] { new Choice { Label = "Trocar 3 toras por 12 moedas" }, new Choice { Label = "Guardar a madeira" } },
            },
        };

        static double Now(EntityManager em) => em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;
        static int Day(EntityManager em) => em.GetComponentData<WorldTime>(Colony.Ensure(em)).Day;

        static Entity FriendlyTown(EntityManager em, float from)
        {
            using var q = em.CreateEntityQuery(typeof(Town));
            using var towns = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in towns)
            {
                var t = em.GetComponentData<Town>(e);
                if (t.Known && t.Relation >= from && t.RequestCount == 0 && t.DeliveryAt <= 0) return e;
            }
            return Entity.Null;
        }

        static Entity AnyTown(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(Town));
            using var towns = q.ToEntityArray(Allocator.Temp);
            for (int i = towns.Length - 1; i >= 0; i--) if (em.GetComponentData<Town>(towns[i]).Known) return towns[i];
            return Entity.Null;
        }

        /// <summary>Has an encounter's moment come?</summary>
        public static bool Ready(EntityManager em, int i) => i switch
        {
            0 => Day(em) >= 3 && AnyTown(em) != Entity.Null,
            1 => TownRanks.Of(em).Rank >= 1,
            2 => Day(em) >= 6,
            3 => FriendlyTown(em, 0.5f) != Entity.Null,
            4 => Day(em) == 1 && em.HasComponent<ColonyBanner>(Colony.Ensure(em))
                && em.GetComponentData<WorldTime>(Colony.Ensure(em)).Hour >= 9,
            5 => Day(em) == 2 && (Of(em).Seen & (1 << 4)) != 0
                && em.GetComponentData<WorldTime>(Colony.Ensure(em)).Hour >= 9,
            _ => false,
        };

        public static EncounterState Of(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            return em.HasComponent<EncounterState>(colony) ? em.GetComponentData<EncounterState>(colony) : default;
        }

        public static void Set(EntityManager em, EncounterState s)
        {
            Entity colony = Colony.Ensure(em);
            if (em.HasComponent<EncounterState>(colony)) em.SetComponentData(colony, s);
            else em.AddComponentData(colony, s);
        }

        /// <summary>Bring the next encounter whose moment has come (one at a time, each once);
        /// send lent craftsmen home when their time is up.</summary>
        public static void Update(EntityManager em)
        {
            EncounterState s = Of(em);
            if (s.Pending == 0)
                for (int i = 0; i < All.Length; i++)
                {
                    if ((s.Seen & (1 << i)) != 0 || !Ready(em, i)) continue;
                    s.Seen |= 1 << i;
                    s.Pending = i + 1;
                    Set(em, s);
                    ColonyLog.PostQuiet(em, $"{All[i].Title}: alguém espera uma resposta.", MessageKind.Decision); // o cartão da escolha já está na tela
                    break;
                }
            using var q = em.CreateEntityQuery(typeof(Lent));
            using var lent = q.ToEntityArray(Allocator.Temp);
            double now = Now(em);
            foreach (Entity v in lent)
            {
                if (em.GetComponentData<Lent>(v).Until > now) continue;
                ColonyLog.Post(em, $"{em.GetComponentData<Villager>(v).Name} voltou para o clã das Lebres.", MessageKind.Villager);
                em.DestroyEntity(v);
            }
        }

        /// <summary>Answer the waiting encounter; false when the choice cannot be paid for.</summary>
        public static bool Choose(EntityManager em, int choice, out string why)
        {
            why = null;
            EncounterState s = Of(em);
            if (s.Pending == 0) return false;
            int which = s.Pending - 1;
            Entity colony = Colony.Ensure(em);
            if ((uint)choice >= All[which].Choices.Length) return false;
            if (which == 4)
            {
                int3 cell = em.GetComponentData<ColonyBanner>(colony).Cell;
                bool timber = choice == 0;
                StockpileOps.Drop(em, timber ? Item.Log : Item.Bread, 3, cell, FlowCause.Found);
                ColonyLog.Post(em, timber ? "Cora deixou 3 toras junto à bandeira." : "Cora deixou 3 pães junto à bandeira.", MessageKind.Trade, cell);
            }
            else if (which == 5)
            {
                if (choice == 0)
                {
                    if (!Trade.TakeFromStock(em, Item.Log, 3)) { why = "junte 3 toras no estoque"; return false; }
                    Treasury money = em.GetComponentData<Treasury>(colony);
                    money.Coins += 12;
                    em.SetComponentData(colony, money);
                    ColonyLog.Post(em, "Cora consertou a roda e pagou 12 moedas.", MessageKind.Trade);
                }
            }
            else if (choice == 0)
            {
                switch (which)
                {
                    case 0:
                    {
                        if (!Trade.TakeFromStock(em, Item.Bread, 10)) { why = "não há 10 pães no estoque"; return false; }
                        Pieces.Trim(em, Settlements.Village(em), Item.Bread); // Ofícios
                        Entity town = AnyTown(em);
                        if (town != Entity.Null)
                        {
                            Diplomacy.Change(em, town, 0.3f); // H3-2: pelo temperamento do chefe
                        }
                        Treasury money = em.GetComponentData<Treasury>(colony);
                        money.Coins += 20;
                        em.SetComponentData(colony, money);
                        ColonyLog.Post(em, "Os pães chegaram a Ribeirão do Sol, e a amizade com a vila cresceu.", MessageKind.Trade);
                        break;
                    }
                    case 1:
                    {
                        int3 banner = em.GetComponentData<ColonyBanner>(colony).Cell;
                        var roll = new Unity.Mathematics.Random(1u + (uint)Now(em));
                        if (!Trade.ArrivalRoute(em, banner, roll.NextFloat2Direction(), Entity.Null, out var start, out var path))
                        { why = "libere uma entrada até o estandarte"; return false; }
                        if (!Spending.TrySpend(em, 20)) { why = "precisa de 20 moedas"; return false; }
                        Entity v = ColonySetup.SpawnVillager(em, "Lebrina", start, Profession.Carpenter, 0x1EB2Eu);
                        Trade.WalkIn(em, v, path);
                        Villager carpenter = em.GetComponentData<Villager>(v);
                        carpenter.Experience = 70;
                        em.SetComponentData(v, carpenter);
                        em.AddComponentData(v, new Lent { Until = Now(em) + WorldTime.DayLength * 3 });
                        ColonyLog.Post(em, "Lebrina, carpinteira do clã das Lebres, veio ajudar por três dias.", MessageKind.Villager, start, v);
                        break;
                    }
                    case 2:
                    {
                        if (!Spending.TrySpend(em, 15)) { why = "precisa de 15 moedas"; return false; }
                        int3 banner = em.HasComponent<ColonyBanner>(colony) ? em.GetComponentData<ColonyBanner>(colony).Cell : int3.zero;
                        StockpileOps.Drop(em, Item.Apple, 10, banner, FlowCause.Bought);
                        break;
                    }
                    default:
                    {
                        Entity town = FriendlyTown(em, 0.5f);
                        if (town == Entity.Null) { why = "nenhuma cidade amiga disponível para o pedido"; return false; }
                        Town t = em.GetComponentData<Town>(town);
                        t.RequestItem = Item.Chest;
                        t.RequestCount = 1;
                        t.RequestReward = 80;
                        t.RequestUntil = Now(em) + WorldTime.DayLength * 5;
                        em.SetComponentData(town, t);
                        ColonyLog.Post(em, $"{t.Name} espera um baú em até 5 dias (80 moedas).", MessageKind.Trade);
                        break;
                    }
                }
            }
            else if (which == 0)
            {
                Entity town = AnyTown(em);
                if (town != Entity.Null)
                {
                    Diplomacy.Change(em, town, -0.05f); // H3-2: pelo temperamento do chefe
                }
            }
            s.Pending = 0;
            Set(em, s);
            return true;
        }
    }

    /// <summary>Looks for encounters every few seconds.</summary>
    [UpdateInGroup(typeof(VoxelWorldSystemGroup))]
    [UpdateAfter(typeof(MilestoneSystem))]
    public partial class EncounterSystem : SystemBase
    {
        int _frames;

        protected override void OnCreate() => RequireForUpdate<ColonyBanner>();

        protected override void OnUpdate()
        {
            // A primeira vez já no começo; depois, cada sistema no seu quadro, para não caírem todos juntos.
            if (_frames++ != 0 && (_frames + 60) % 90 != 0) return;
            Encounters.Update(EntityManager);
        }
    }
}
