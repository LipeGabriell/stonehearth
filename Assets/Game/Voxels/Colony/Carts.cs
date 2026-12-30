using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Os números da carroça, da estrada, da ponte e da trilha (H2-2).</summary>
    public static partial class CartRules
    {
        // ------------------------------------------------------------ por onde ela passa (blocos por segundo)
        /// <summary>Estrada (e os blocos que aceleram aldeão) e tabuleiro de ponte.</summary>
        public const float RoadSpeed = 2.6f;
        /// <summary>Chão natural plano.</summary>
        public const float NaturalSpeed = 1.6f;
        /// <summary>Trilha pisada: entre o chão e a estrada.</summary>
        public const float TrailSpeed = 2.1f;
        /// <summary>Subida ou descida de 1 bloco, nesse passo.</summary>
        public const float SlopeSpeed = 1.0f;
        /// <summary>Água rasa (1 de fundo): vau.</summary>
        public const float FordSpeed = 0.8f;

        /// <summary>O condutor para e rebaixa um degrau de 2 em terra em rampa de dois passos de 1.</summary>
        public const float OpenSeconds = 20f;

        // ------------------------------------------------------------ a carroça
        /// <summary>A carroça: o Engenheiro (hoje o engenheiro de cerco) na bancada, 4 toras e 1 barra de ferro, 30 s.</summary>
        public const int CartLogs = 4, CartIron = 1;
        public const float CartCraftSeconds = 30f;
        /// <summary>O arreio: o Curtidor, 2 couros.</summary>
        public const int HarnessLeather = 2;
        public const float HarnessCraftSeconds = 12f; // PROVISÓRIO: a spec não dá o tempo
        /// <summary>Lacuna M-012: o tempo de pôr o arreio na carroça, junto dela. PROVISÓRIO: a spec não dá o tempo.</summary>
        public const float HarnessSeconds = 5f;
        /// <summary>Pilhas: sem arreio, com arreio (o boi: HerdRules).</summary>
        public const int Load = HerdRules.CartLoadDriver, LoadHarness = HerdRules.CartLoadDriverHarness;
        /// <summary>O condutor é pego entre quem está a até tantos blocos da carroça, no mesmo lugar.</summary>
        public const float DriverReach = 96f;
        /// <summary>Uma carroça parada sem rota (rio cheio, caminho cortado) espera isto e volta.</summary>
        public const double BlockedPatience = WorldTime.DayLength;

        // ------------------------------------------------------------ obras
        /// <summary>Rampa: faixa de 3 de largura, 2 blocos de comprimento por passo de 1.</summary>
        public const int RampWidth = 3, RampRun = 2;
        /// <summary>Ponte: tabuleiro de 3, estaca a cada 4 blocos, vão máximo de 24, margens até 1 de diferença.</summary>
        public const int BridgeWidth = 3, PileEvery = 4, BridgeSpan = 24, BridgeLevels = 1;
        /// <summary>Frente de obra: de 2 a 4 moradores.</summary>
        public const int CrewFewest = 2, CrewMost = 4;
        /// <summary>Segundos de trabalho por bloco na frente de obra, divididos entre quem está de pé.
        /// PROVISÓRIO: a spec não dá; o mesmo da escada de BASE-2.</summary>
        public const float CrewSecondsPerBlock = TravelRules.LadderSecondsPerBlock;
        /// <summary>Uma obra marcada sem frente tenta de novo a cada tanto (segundos).</summary>
        public const double CrewRetry = 30.0;

        // ------------------------------------------------------------ trilha pisada
        /// <summary>Pontos que um passo de aldeão soma ao bloco; o de carroça.</summary>
        public const int TrailStep = 1, TrailCartStep = 3;
        /// <summary>Com tantos pontos o bloco vira trilha; abaixo de TrailKeep a trilha volta a grama.</summary>
        public const int TrailAt = 40, TrailKeep = 20;
        /// <summary>Pontos que cada bloco perde por dia.</summary>
        public const int TrailDecayPerDay = 4;
        /// <summary>No máximo tantos blocos convertidos por segundo no mundo.</summary>
        public const float TrailPerSecond = 4f;
        /// <summary>Aldeão na trilha: metade do ganho que a estrada dá (NavCore.FastestFloor).</summary>
        public const float TrailFloor = (1f + NavCore.FastestFloor) * 0.5f;

        /// <summary>A velocidade da carroça sobre um bloco de chão (plano).</summary>
        public static float FloorSpeed(ushort floor) =>
            IsRoad(floor) ? RoadSpeed : floor == BlockIds.Trail ? TrailSpeed : NaturalSpeed;

        /// <summary>Estrada para a carroça: os blocos que aceleram aldeão e o tabuleiro de ponte.</summary>
        public static bool IsRoad(ushort floor) => floor == BlockIds.BridgeDeck || NavCore.FloorFactor(floor) <= NavCore.FastestFloor;

        /// <summary>H4-4: o passadiço mais longo marcado de uma vez.</summary>
        public const int BoardwalkSpan = 64;

        /// <summary>H4-4: chão em que a carroça atola (a lama do pântano, corrompida ou não).</summary>
        public static bool Bogs(ushort floor) => floor == BlockIds.Mud || floor == BlockIds.CorruptMud;
    }

    /// <summary>
    /// Uma carroça feita (H2-2): estacionada num lugar quando não está em uso, ou na estrada com um
    /// grupo (BASE-2). Quem a usa (uma linha de posto, uma entrega, uma frente de obra) a ocupa enquanto dura.
    /// </summary>
    public struct Cart : IComponentData
    {
        public int Id;
        /// <summary>Onde está: estacionada, ou a célula da rota em que anda.</summary>
        public int3 Cell;
        /// <summary>O grupo com que viaja (Null: parada).</summary>
        public Entity Group;
        /// <summary>Quem a ocupa: um posto, uma vila vizinha (entrega), uma frente de obra. Null: livre.</summary>
        public Entity Owner;
        /// <summary>O condutor fixado pelo jogador (Null: o trabalhador livre mais perto na hora de partir).</summary>
        public Entity Driver;
        /// <summary>O boi atrelado (EXTRA-1), ou Null.</summary>
        public Entity Ox;
        /// <summary>Dias de viagem do boi sem comida (pasto ou grão).</summary>
        public float OxHungry;
        /// <summary>Dia (inteiro) em que o boi comeu pela última vez na estrada.</summary>
        public int OxDay;
        [MarshalAs(UnmanagedType.U1)] public bool Harness;
        /// <summary>Por que não partiu (mostrado na ficha/lista; vazio quando partiu).</summary>
        public FixedString64Bytes Why;
        /// <summary>O mesmo motivo, para as regras: Why é só a frase.</summary>
        public CartHold Hold;
        /// <summary>EXTRA-8: o que já gastou, de 0 (nova) a 100 (quebra). O estado que a tela mostra é 100 menos isto.</summary>
        public float Worn;
        /// <summary>O que a última viagem pedida gasta, ida e volta (para a tela, e para a linha esperar o conserto).</summary>
        public float Need;
        /// <summary>A manutenção automática começa abaixo deste estado.</summary>
        public byte Keep;
        [MarshalAs(UnmanagedType.U1)] public bool Broken;
        public double BrokenSince;
        /// <summary>O condutor já a remendou: outra quebra só o Engenheiro resolve, até ele a consertar.</summary>
        [MarshalAs(UnmanagedType.U1)] public bool Patched;
        /// <summary>O eixo de bronze (gasta menos), e o pedido de pôr um.</summary>
        [MarshalAs(UnmanagedType.U1)] public bool Bronze, WantsBronze;
        /// <summary>Consertar agora, mesmo acima do limite; e mandar a próxima viagem assim mesmo.</summary>
        [MarshalAs(UnmanagedType.U1)] public bool MendNow, Anyway;
        [MarshalAs(UnmanagedType.U1)] public bool FragileTold;
        /// <summary>As pilhas que alguém da vila viu nela por último (o que os orcs levam sem ninguém ver não se sabe).</summary>
        public int SeenPiles;
    }

    /// <summary>Por que uma carroça não partiu. Valores salvos.</summary>
    public enum CartHold : byte
    {
        None = 0,
        /// <summary>Ninguém que possa conduzir perto dela: alguém vai buscá-la.</summary>
        NoDriverNear = 1,
        /// <summary>Há quem conduza, mas ocupado no que não se larga.</summary>
        NoDriverFree = 2,
        /// <summary>A viagem procurou a rota e não achou, e já disse isso no diário.</summary>
        NoWay = 3,
        Other = 4,
        /// <summary>EXTRA-8: a viagem gasta mais do que resta à carroça, ou o conserto já começou.</summary>
        NeedsMending = 5,
        Broken = 6,
    }

    /// <summary>A carga de uma carroça, item por item (as entregas e a frente de obra; o posto usa a sua).</summary>
    [InternalBufferCapacity(8)]
    public struct CartLoad : IBufferElementData
    {
        public Item Item;
        public int Count;
    }

    /// <summary>Num grupo que viaja com carroça (H2-2).</summary>
    public struct TravelCart : IComponentData
    {
        public Entity Cart;
        /// <summary>A quem a viagem serve: a vila vizinha (entrega), o posto, a frente de obra.</summary>
        public Entity Owner;
        /// <summary>Segundos de trabalho no degrau à frente (abrindo).</summary>
        public float Work;
        [MarshalAs(UnmanagedType.U1)] public bool Opening;
        /// <summary>O passo de cada trecho precisa ser recalculado (rota nova, degrau aberto).</summary>
        [MarshalAs(UnmanagedType.U1)] public bool PaceDirty;
        /// <summary>Parada (o boi sendo atrelado) até então.</summary>
        public double HoldUntil;
        /// <summary>EXTRA-8: quanto a carga, o eixo e a dificuldade multiplicam o desgaste (refeito com o passo e uma
        /// vez por segundo), e os segundos de remendo já feitos.</summary>
        public float Strain, Patch;
        /// <summary>Quem conduz (H2-3: o condutor que não luta foge da emboscada sem escolta de pé).</summary>
        public Entity Driver;
    }

    /// <summary>O tempo de cada passo da rota de um grupo com carroça (segundos; Kind de CartSurface).</summary>
    [InternalBufferCapacity(0)]
    public struct CartPace : IBufferElementData
    {
        public float Seconds;
        /// <summary>EXTRA-8: o desgaste do passo, vazia, e o somado antes dele.</summary>
        public float Wear, Before;
        public byte Kind;
    }

    /// <summary>Uma carroça que chegou e ainda não foi vista por quem a usa (o posto descarrega ao ver).</summary>
    public struct CartArrived : IComponentData
    {
        public int3 Cell;
        /// <summary>Chegou aonde ia (falso: voltou, desistiu, foi chamada).</summary>
        [MarshalAs(UnmanagedType.U1)] public bool There;
    }

    /// <summary>A carroça, o condutor e o que ela leva (H2-2).</summary>
    public static class Carts
    {
        public static List<Entity> All(EntityManager em)
        {
            var list = new List<Entity>();
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Cart>());
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all) list.Add(e);
            list.Sort((a, b) => em.GetComponentData<Cart>(a).Id.CompareTo(em.GetComponentData<Cart>(b).Id));
            return list;
        }

        public static Entity ById(EntityManager em, int id)
        {
            if (id <= 0) return Entity.Null;
            foreach (Entity e in All(em)) if (em.GetComponentData<Cart>(e).Id == id) return e;
            return Entity.Null;
        }

        public static int IdOf(EntityManager em, Entity cart) =>
            cart != Entity.Null && em.Exists(cart) && em.HasComponent<Cart>(cart) ? em.GetComponentData<Cart>(cart).Id : 0;

        /// <summary>Uma carroça nova estacionada num lugar.</summary>
        public static Entity Make(EntityManager em, int3 cell, bool harness = false)
        {
            int id = 1;
            foreach (Entity c in All(em)) id = math.max(id, em.GetComponentData<Cart>(c).Id + 1);
            Entity e = em.CreateEntity(typeof(Cart), typeof(CartLoad), typeof(Piece));
            em.SetName(e, "Carroça");
            em.SetComponentData(e, new Cart { Id = id, Cell = cell, Harness = harness, Keep = CartWear.KeepAbove });
            return e;
        }

        /// <summary>A carroça livre (ninguém a ocupa, parada, inteira) mais perto de um ponto, ou Null. A frágil, só sem outra.</summary>
        public static Entity Free(EntityManager em, int3 near)
        {
            Entity best = Entity.Null;
            float d = float.MaxValue;
            foreach (Entity e in All(em))
            {
                Cart c = em.GetComponentData<Cart>(e);
                if (c.Owner != Entity.Null || c.Group != Entity.Null) continue;
                if (c.Broken) continue;
                float here = math.distancesq((float3)c.Cell, (float3)near) + (CartCare.Fragile(c) ? 1e12f : 0f);
                if (here >= d) continue;
                d = here;
                best = e;
            }
            return best;
        }

        public static bool InUse(EntityManager em, Entity cart) =>
            em.Exists(cart) && em.HasComponent<Cart>(cart) && (em.GetComponentData<Cart>(cart).Owner != Entity.Null || em.GetComponentData<Cart>(cart).Group != Entity.Null);

        public static void Claim(EntityManager em, Entity cart, Entity owner)
        {
            Cart c = em.GetComponentData<Cart>(cart);
            c.Owner = owner;
            em.SetComponentData(cart, c);
        }

        /// <summary>A carroça deixa de ser de quem a usava (fica onde está, com o que levar).</summary>
        public static void Release(EntityManager em, Entity cart)
        {
            if (!em.Exists(cart) || !em.HasComponent<Cart>(cart)) return;
            Cart c = em.GetComponentData<Cart>(cart);
            c.Owner = Entity.Null;
            em.SetComponentData(cart, c);
            AnimalRoad.CartHome(em, cart, c.Cell); // EXTRA-7: os animais que vieram com ela ficam amarrados ali
        }

        /// <summary>Pilhas que ela leva: 24, 32 com arreio; com boi 40 e 48 (EXTRA-1).</summary>
        public static int Capacity(EntityManager em, Entity cart)
        {
            if (!em.Exists(cart) || !em.HasComponent<Cart>(cart)) return CartRules.Load;
            Cart c = em.GetComponentData<Cart>(cart);
            bool ox = HasOx(em, c);
            return ox ? (c.Harness ? HerdRules.CartLoadOxHarness : HerdRules.CartLoadOx) : c.Harness ? CartRules.LoadHarness : CartRules.Load;
        }

        public static bool HasOx(EntityManager em, in Cart c) => HerdRules.CartEnabled && c.Ox != Entity.Null && em.Exists(c.Ox) && em.HasComponent<Animal>(c.Ox);

        /// <summary>O passo da carroça (fração do de H2-2): 90% com boi; metade com o boi há 2 dias sem comer.</summary>
        public static float PaceFactor(EntityManager em, Entity cart)
        {
            if (!em.Exists(cart) || !em.HasComponent<Cart>(cart)) return 1f;
            Cart c = em.GetComponentData<Cart>(cart);
            float state = CartCare.Pace(c); // EXTRA-8: gasta ou frágil, anda mais devagar
            float herd = AnimalRoad.CartPace(em, cart); // EXTRA-7: os animais que andam ao lado
            if (!HasOx(em, c)) return state * herd;
            return state * math.min(herd, HerdRules.CartPaceOx * (c.OxHungry >= HerdRules.OxUnfedRoadDays ? HerdRules.OxUnfedPace : 1f));
        }

        /// <summary>Pilhas que tanta coisa ocupa (cada uma até um espaço de pilha de um item).</summary>
        public static int Stacks(DynamicBuffer<CartLoad> load)
        {
            int n = 0;
            foreach (CartLoad l in load) n += Outposts.Stacks(l.Count);
            return n;
        }

        public static int Count(EntityManager em, Entity cart, Item item)
        {
            int n = 0;
            if (!em.HasBuffer<CartLoad>(cart)) return 0;
            foreach (CartLoad l in em.GetBuffer<CartLoad>(cart, true)) if (l.Item == item) n += l.Count;
            return n;
        }

        public static void Put(EntityManager em, Entity cart, Item item, int count)
        {
            if (count <= 0) return;
            DynamicBuffer<CartLoad> load = em.GetBuffer<CartLoad>(cart);
            for (int i = 0; i < load.Length; i++)
            {
                if (load[i].Item != item) continue;
                CartLoad l = load[i];
                l.Count += count;
                load[i] = l;
                Settle(em, cart, item);
                return;
            }
            load.Add(new CartLoad { Item = item, Count = count });
            Settle(em, cart, item);
        }

        /// <summary>Ofícios: a carga sai do estoque da vila (entrega, presente, tributo, frente de
        /// obra): as peças notáveis que a vila tem a mais do que lhe sobrou vão junto.</summary>
        static void Settle(EntityManager em, Entity cart, Item item) => Pieces.Settle(em, Settlements.Village(em), cart, item);

        /// <summary>Tira até count de um item da carga; quanto tirou.</summary>
        public static int Take(EntityManager em, Entity cart, Item item, int count) => Take(em, cart, item, count, Entity.Null);

        /// <summary>Tira até count de um item da carga para quem a recebe (to: a vila vizinha que a
        /// recebeu; Null: gasta ou comida). Ofícios: as peças que sobram na carroça vão para quem recebe.</summary>
        public static int Take(EntityManager em, Entity cart, Item item, int count, Entity to)
        {
            if (!em.HasBuffer<CartLoad>(cart)) return 0;
            DynamicBuffer<CartLoad> load = em.GetBuffer<CartLoad>(cart);
            int taken = 0;
            for (int i = load.Length - 1; i >= 0 && taken < count; i--)
            {
                if (load[i].Item != item) continue;
                CartLoad l = load[i];
                int n = math.min(l.Count, count - taken);
                l.Count -= n;
                taken += n;
                if (l.Count <= 0) load.RemoveAt(i);
                else load[i] = l;
            }
            // Ofícios: o que saiu leva as piores peças; entregue, elas ficam com quem recebeu.
            if (taken > 0 && to != Entity.Null) Pieces.Pass(em, cart, to, item, taken);
            else if (taken > 0) Pieces.Trim(em, cart, item);
            return taken;
        }

        /// <summary>A carga posta no chão ali (vai para o estoque pelos carregadores).</summary>
        public static void Unload(EntityManager em, Entity cart, int3 at)
        {
            if (!em.HasBuffer<CartLoad>(cart)) return;
            var items = new List<CartLoad>();
            foreach (CartLoad l in em.GetBuffer<CartLoad>(cart)) items.Add(l);
            em.GetBuffer<CartLoad>(cart).Clear();
            foreach (CartLoad l in items) if (l.Count > 0) StockpileOps.Drop(em, l.Item, l.Count, at, FlowCause.CartIn);
            // Ofícios: as peças descem com a carga, para o assentamento onde ela fica.
            Entity place = Settlements.Of(em, (float3)at);
            foreach (CartLoad l in items) Pieces.Move(em, cart, place, l.Item, int.MaxValue, best: true);
        }

        /// <summary>Pode conduzir: morador adulto, livre, não de fora, sem estar em viagem.</summary>
        public static bool CanDrive(EntityManager em, Entity v)
        {
            if (!em.Exists(v) || !em.HasComponent<Villager>(v) || !em.HasComponent<VillagerBody>(v)) return false;
            if (em.HasComponent<Captive>(v) || em.HasComponent<KnockedOut>(v) || em.HasComponent<Child>(v)
                || em.HasComponent<OnJourney>(v) || em.HasComponent<Travelling>(v)) return false;
            Villager who = em.GetComponentData<Villager>(v);
            return !who.IsTrader && !who.Retired && who.Id > 0 && !em.HasComponent<Traveller>(v);
        }

        /// <summary>
        /// Quem conduz: o fixado, se pode; senão o trabalhador livre mais perto da carroça entre os
        /// que estão no mesmo lugar que ela (o mesmo assentamento). Null, e o motivo, sem ninguém.
        /// </summary>
        public static Entity PickDriver(EntityManager em, Entity cart, IReadOnlyList<Entity> taken, out string why) =>
            PickDriver(em, cart, taken, out why, out _);

        public static Entity PickDriver(EntityManager em, Entity cart, IReadOnlyList<Entity> taken, out string why, out CartHold hold)
        {
            why = null;
            hold = CartHold.None;
            Cart c = em.GetComponentData<Cart>(cart);
            if (c.Driver != Entity.Null && CanDrive(em, c.Driver) && (taken == null || !Contains(taken, c.Driver))) return c.Driver;
            var map = new SettlementMap();
            map.Refresh(em);
            Entity place = map.Of(VillagerBody.Centre(c.Cell));
            Entity best = Entity.Null;
            float d = float.MaxValue;
            bool busyOnly = false;
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<Villager>(), ComponentType.ReadOnly<VillagerBody>()))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity v in all)
                {
                    if (!CanDrive(em, v) || (taken != null && Contains(taken, v))) continue;
                    float3 at = em.GetComponentData<VillagerBody>(v).Position;
                    if (map.Of(at) != place || math.distance(at, VillagerBody.Centre(c.Cell)) > CartRules.DriverReach) continue;
                    if (Busy(em, v)) { busyOnly = true; continue; }
                    float here = math.distancesq(at, VillagerBody.Centre(c.Cell));
                    if (here >= d) continue;
                    d = here;
                    best = v;
                }
            if (best == Entity.Null)
            {
                hold = busyOnly ? CartHold.NoDriverFree : CartHold.NoDriverNear;
                why = busyOnly ? "sem condutor livre" : "sem condutor perto da carroça";
            }
            return best;
        }

        static bool Contains(IReadOnlyList<Entity> list, Entity e)
        {
            for (int i = 0; i < list.Count; i++) if (list[i] == e) return true;
            return false;
        }

        /// <summary>Ocupado no que não se larga (dormindo, comendo, na banca, num ofício em curso).</summary>
        static bool Busy(EntityManager em, Entity v)
        {
            if (!em.HasComponent<VillagerTask>(v)) return false;
            TaskKind k = em.GetComponentData<VillagerTask>(v).Kind;
            return k is TaskKind.Sleep or TaskKind.Eat or TaskKind.TendStall or TaskKind.HelpUp;
        }

        /// <summary>
        /// Parte com a carroça: o condutor (e quem mais vai junto) viajam com ela como um grupo
        /// (BASE-2), no passo dela, da célula em que está até to. Sem condutor, não parte e diz por quê.
        /// </summary>
        public static bool Go(EntityManager em, Entity cart, int3 to, IReadOnlyList<Entity> others, Entity owner, TravelErrand errand,
            string destination, out Entity group, out string why)
        {
            group = Entity.Null;
            why = null;
            if (!em.Exists(cart) || !em.HasComponent<Cart>(cart)) { why = "sem carroça"; return false; }
            Cart c = em.GetComponentData<Cart>(cart);
            if (c.Group != Entity.Null && em.Exists(c.Group)) { why = "a carroça já está na estrada"; return false; }
            // EXTRA-8: a quebrada não anda, e a que o Engenheiro já começou a consertar espera por ele.
            bool mending = em.HasComponent<CartMend>(cart) && em.GetComponentData<CartMend>(cart).Started && Engineers.Any(em);
            if (c.Broken || mending)
            {
                why = c.Broken ? "a carroça está quebrada" : "a carroça está em conserto";
                c.Why = Travel.Label64(c.Broken ? "quebrada" : "em conserto");
                c.Hold = c.Broken ? CartHold.Broken : CartHold.NeedsMending;
                em.SetComponentData(cart, c);
                return false;
            }
            var members = new List<Entity>();
            Entity driver = Entity.Null;
            if (others != null)
                foreach (Entity o in others)
                    if (CanDrive(em, o) && !members.Contains(o)) members.Add(o);
            if (members.Count == 0 || (c.Driver != Entity.Null && !members.Contains(c.Driver)))
            {
                driver = PickDriver(em, cart, members, out why, out CartHold hold);
                if (driver == Entity.Null && members.Count == 0)
                {
                    c.Why = Travel.Label64(why);
                    c.Hold = hold;
                    em.SetComponentData(cart, c);
                    return false;
                }
                why = null;
                if (driver != Entity.Null) members.Insert(0, driver);
            }
            // H2-3: a escolta vai junto (os que lutam, livres e perto da carroça) e volta com ela.
            foreach (Entity x in Ambushes.Escort(em, cart))
                if (!members.Contains(x) && CanDrive(em, x)
                    && math.distance(em.GetComponentData<VillagerBody>(x).Position, VillagerBody.Centre(c.Cell)) <= CartRules.DriverReach)
                    members.Add(x);
            TravelSystem travel = em.World.GetExistingSystemManaged<TravelSystem>();
            if (travel == null) { why = "sem caminho"; return false; }
            c = em.GetComponentData<Cart>(cart);
            c.Hold = CartHold.None;
            em.SetComponentData(cart, c);
            if (!travel.SendCart(members, cart, owner, to, destination, errand, out group, out why))
            {
                c = em.GetComponentData<Cart>(cart);
                c.Why = Travel.Label64(why);
                if (c.Hold == CartHold.None) c.Hold = CartHold.Other; // sem rota, a viagem já marcou (NoWay)
                em.SetComponentData(cart, c);
                return false;
            }
            c = em.GetComponentData<Cart>(cart);
            c.Why = default;
            c.Hold = CartHold.None;
            em.SetComponentData(cart, c);
            Yoke(em, cart, members[0]);
            return true;
        }

        /// <summary>A viagem procurou a rota desta carroça e não achou (e já disse no diário).</summary>
        internal static void NoWay(EntityManager em, Entity cart, string why)
        {
            if (!em.Exists(cart) || !em.HasComponent<Cart>(cart)) return;
            Cart c = em.GetComponentData<Cart>(cart);
            c.Why = Travel.Label64(why);
            c.Hold = CartHold.NoWay;
            em.SetComponentData(cart, c);
        }

        /// <summary>O boi de uso "carroça" (EXTRA-1) é atrelado pelo condutor: o da carroça, ou um livre no cercado.</summary>
        static void Yoke(EntityManager em, Entity cart, Entity driver)
        {
            if (!HerdRules.CartEnabled) return;
            Cart c = em.GetComponentData<Cart>(cart);
            if (c.Ox == Entity.Null || !em.Exists(c.Ox))
            {
                c.Ox = Entity.Null;
                using var q = em.CreateEntityQuery(typeof(Animal));
                using var all = q.ToEntityArray(Allocator.Temp);
                foreach (Entity a in all)
                {
                    Animal animal = em.GetComponentData<Animal>(a);
                    if (!animal.IsOx || animal.Use != OxUse.Cart || animal.Yoke != Entity.Null || OxCart(em, a) != Entity.Null) continue;
                    if (math.distance(animal.Position, VillagerBody.Centre(c.Cell)) > CartRules.DriverReach) continue;
                    c.Ox = a;
                    c.OxHungry = 0f;
                    break;
                }
            }
            if (c.Ox == Entity.Null) { em.SetComponentData(cart, c); return; }
            Animal ox = em.GetComponentData<Animal>(c.Ox);
            ox.Yoke = driver; // anda ao lado do condutor
            em.SetComponentData(c.Ox, ox);
            em.SetComponentData(cart, c);
            if (c.Group != Entity.Null && em.HasComponent<TravelCart>(c.Group))
            {
                // Atrelar leva o tempo do arado (10 s): o grupo espera.
                TravelCart tc = em.GetComponentData<TravelCart>(c.Group);
                double now = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;
                tc.HoldUntil = math.max(tc.HoldUntil, now + HerdRules.YokeSeconds);
                em.SetComponentData(c.Group, tc);
            }
        }

        /// <summary>A carroça a que um boi está ligado, ou Null.</summary>
        public static Entity OxCart(EntityManager em, Entity ox)
        {
            foreach (Entity e in All(em)) if (em.GetComponentData<Cart>(e).Ox == ox) return e;
            return Entity.Null;
        }

        /// <summary>Solta o boi da carroça (volta ao cercado).</summary>
        public static void FreeOx(EntityManager em, Entity ox)
        {
            Entity cart = OxCart(em, ox);
            if (cart != Entity.Null)
            {
                Cart c = em.GetComponentData<Cart>(cart);
                c.Ox = Entity.Null;
                c.OxHungry = 0f;
                em.SetComponentData(cart, c);
            }
            if (em.Exists(ox) && em.HasComponent<Animal>(ox))
            {
                Animal a = em.GetComponentData<Animal>(ox);
                if (a.Use == OxUse.Cart) a.Yoke = Entity.Null;
                em.SetComponentData(ox, a);
            }
        }

        /// <summary>Onde estacionar na vila: chão de pé perto do estandarte (do lado de fora do círculo dele).</summary>
        public static int3 ParkingSpot(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            if (!em.HasComponent<ColonyBanner>(colony)) return default;
            int3 banner = em.GetComponentData<ColonyBanner>(colony).Cell;
            VoxelReader world = VoxelReader.Create(em);
            var taken = new HashSet<int3>();
            foreach (Entity e in All(em)) taken.Add(em.GetComponentData<Cart>(e).Cell);
            for (int r = 3; r <= 8; r++)
            for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
            {
                if (math.max(math.abs(dx), math.abs(dz)) != r) continue;
                if (!Nav.TryStandNear(ref world, banner.xz + new int2(dx, dz), banner.y, 2, out int3 cell)) continue;
                if (world.Water(cell) != 0 || taken.Contains(cell)) continue;
                return cell;
            }
            return banner;
        }

        // ------------------------------------------------------------------ save

        static Entity NearestOx(EntityManager em, float3 at)
        {
            Entity best = Entity.Null;
            float d = float.MaxValue;
            using var q = em.CreateEntityQuery(typeof(Animal));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity a in all)
            {
                Animal animal = em.GetComponentData<Animal>(a);
                if (!animal.IsOx || animal.Use != OxUse.Cart) continue;
                float here = math.distancesq(animal.Position, at);
                if (here >= d) continue;
                d = here;
                best = a;
            }
            return best;
        }

        [Serializable]
        public sealed class CartSave
        {
            public int id, driver;
            /// <summary>O boi atrelado: achado de novo pelo lugar (o boi de uso carroça mais perto).</summary>
            public bool hasOx;
            public UnityEngine.Vector3 oxAt;
            public GameSave.V3 cell;
            public bool harness;
            public float oxHungry;
            public int oxDay;
            public string why;
            public int hold;
            /// <summary>Quem a ocupa: 1 vila vizinha (entrega), 2 posto, pelo nome (o posto a toma de novo ao carregar).</summary>
            public int ownerKind;
            public string ownerName;
            public List<GameSave.V3> load = new List<GameSave.V3>();
            /// <summary>EXTRA-8: o estado, a quebra, o remendo, o eixo, os pedidos e o conserto pela metade.</summary>
            public float worn, need, mendWork;
            public int keep, seenPiles;
            public bool broken, patched, bronze, wantsBronze, mendNow, anyway, fragileTold, mending;
            public double brokenSince;
            public List<int> mend = new List<int>();
        }

        public static List<CartSave> Capture(EntityManager em)
        {
            var list = new List<CartSave>();
            foreach (Entity e in All(em))
            {
                Cart c = em.GetComponentData<Cart>(e);
                var dto = new CartSave
                {
                    id = c.Id, cell = new GameSave.V3(c.Cell), harness = c.Harness, oxHungry = c.OxHungry, oxDay = c.OxDay, why = c.Why.ToString(), hold = (int)c.Hold,
                    driver = c.Driver != Entity.Null && em.Exists(c.Driver) && em.HasComponent<Villager>(c.Driver) ? em.GetComponentData<Villager>(c.Driver).Id : 0,
                };
                TravelSystem.OwnerOf(em, c.Owner, out dto.ownerKind, out dto.ownerName);
                dto.worn = c.Worn; dto.need = c.Need; dto.keep = c.Keep; dto.seenPiles = c.SeenPiles;
                dto.broken = c.Broken; dto.brokenSince = c.BrokenSince; dto.patched = c.Patched; dto.bronze = c.Bronze; dto.wantsBronze = c.WantsBronze;
                dto.mendNow = c.MendNow; dto.anyway = c.Anyway; dto.fragileTold = c.FragileTold;
                if (em.HasComponent<CartMend>(e))
                {
                    CartMend m = em.GetComponentData<CartMend>(e);
                    dto.mending = true;
                    dto.mendWork = m.Work;
                    dto.mend.AddRange(new[] { m.Logs, m.LogsHave, m.Iron, m.IronHave, m.Bronze, m.BronzeHave });
                }
                if (c.Ox != Entity.Null && em.Exists(c.Ox) && em.HasComponent<Animal>(c.Ox))
                {
                    dto.hasOx = true;
                    dto.oxAt = em.GetComponentData<Animal>(c.Ox).Position;
                }
                foreach (CartLoad l in em.GetBuffer<CartLoad>(e, true)) dto.load.Add(new GameSave.V3(new int3((int)l.Item, l.Count, 0)));
                list.Add(dto);
            }
            return list;
        }

        /// <summary>As carroças de volta (antes dos grupos, dos postos e das obras, que as acham pelo número).</summary>
        public static void Restore(EntityManager em, List<CartSave> saved)
        {
            using (var q = em.CreateEntityQuery(typeof(Cart))) em.DestroyEntity(q);
            if (saved == null) return;
            foreach (CartSave dto in saved)
            {
                Entity e = em.CreateEntity(typeof(Cart), typeof(CartLoad), typeof(Piece));
                em.SetName(e, "Carroça");
                var c = new Cart
                {
                    Id = dto.id, Cell = dto.cell.I, Harness = dto.harness, OxHungry = dto.oxHungry, OxDay = dto.oxDay,
                    Driver = ColonyLog.Find(em, dto.driver),
                    Ox = dto.hasOx ? NearestOx(em, dto.oxAt) : Entity.Null,
                    Why = Travel.Label64(dto.why), Hold = (CartHold)dto.hold,
                    Owner = TravelSystem.FindOwner(em, dto.ownerKind, dto.ownerName),
                    Worn = dto.worn, Need = dto.need, Keep = (byte)dto.keep, SeenPiles = dto.seenPiles, Broken = dto.broken, BrokenSince = dto.brokenSince,
                    Patched = dto.patched, Bronze = dto.bronze, WantsBronze = dto.wantsBronze, MendNow = dto.mendNow, Anyway = dto.anyway, FragileTold = dto.fragileTold,
                };
                if (dto.mending && dto.mend != null && dto.mend.Count == 6)
                    em.AddComponentData(e, new CartMend { Logs = dto.mend[0], LogsHave = dto.mend[1], Iron = dto.mend[2], IronHave = dto.mend[3], Bronze = dto.mend[4], BronzeHave = dto.mend[5], Work = dto.mendWork });
                em.SetComponentData(e, c);
                DynamicBuffer<CartLoad> load = em.GetBuffer<CartLoad>(e);
                foreach (GameSave.V3 l in dto.load)
                    if (ItemCatalog.IsDefined((Item)l.I.x) && l.I.y > 0) load.Add(new CartLoad { Item = (Item)l.I.x, Count = l.I.y });
            }
        }
    }
}
