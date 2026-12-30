using System;
using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Os números do estado da carroça (EXTRA-8). Todos de teste: ainda não foram jogados.</summary>
    public static class CartWear
    {
        /// <summary>Por bloco andado, vazia: estrada e ponte, trilha, chão; por bloco de vau.</summary>
        public const float WearRoad = 0.003f, WearTrail = 0.007f, WearGround = 0.015f, WearFord = 0.10f;
        /// <summary>A mais por subida ou descida de 1, e por degrau de 2 que o condutor abre.</summary>
        public const float WearSlope = 0.05f, WearOpen = 2f;
        /// <summary>Cheia gasta isto a mais que vazia (pilhas sobre a capacidade).</summary>
        public const float WearLoad = 0.5f;
        /// <summary>Abaixo disto, gasta e frágil; e o passo em cada faixa.</summary>
        public const float WornAt = 50f, FragileAt = 25f, WornPace = 0.9f, FragilePace = 0.75f;
        /// <summary>Emboscada em que os orcs levaram carga.</summary>
        public const float AmbushWear = 20f;
        /// <summary>A manutenção automática começa abaixo disto (muda na ficha, de KeepStep em KeepStep).</summary>
        public const int KeepAbove = 60, KeepStep = 10, KeepLeast = 0, KeepMost = 90;
        /// <summary>No assentamento: 1 tora e 15 s a cada 25 pontos; abaixo de FragileAt, mais 1 barra de ferro.</summary>
        public const float MendPoints = 25f, MendSeconds = 15f;
        public const int MendIron = 1;
        /// <summary>O remendo do condutor: as toras de reserva, o tempo, e a quanto a carroça volta.</summary>
        public const int PatchLogs = 2;
        public const float PatchSeconds = 60f, PatchTo = 15f;
        /// <summary>O conserto do Engenheiro na estrada: a quanto volta, o tempo e o material.</summary>
        public const float FieldTo = 60f, FieldSeconds = 40f;
        public const int FieldLogs = 3, FieldIron = 1;
        /// <summary>Sem ordem, o condutor da quebrada espera tanto e volta a pé.</summary>
        public const double StrandedDays = 1.0;
        /// <summary>Desgaste no Pacífico.</summary>
        public const float PeacefulWear = 0.5f;
        /// <summary>Passar uma pilha de uma carroça para outra.</summary>
        public const float MovePileSeconds = 5f;
        /// <summary>Decisão do Felipe de 25/12: o eixo de bronze gasta menos. PROVISÓRIOS: o número, o custo (barras) e o tempo de pôr.</summary>
        public const float BronzeWear = 0.6f, BronzeSeconds = 15f;
        public const int BronzeBars = 1;
        /// <summary>Uma entrega cuja carroça foi largada deixa de prender a vila vizinha depois de tanto. PROVISÓRIO: a spec não dá.</summary>
        public const double AbandonDays = 5.0;
        /// <summary>Um grupo orc de volta ao acampamento leva pilhas de uma carroça largada a até tantos blocos. PROVISÓRIO.</summary>
        public const float LootReach = 8f;

        /// <summary>O desgaste de um passo, vazia: o chão pelo comprimento, mais a subida, ou o degrau por abrir.</summary>
        public static float Step(int kind, ushort floor, float length)
        {
            float ground = CartRules.IsRoad(floor) ? WearRoad : floor == BlockIds.Trail ? WearTrail : WearGround;
            return kind switch
            {
                CartSurface.CartFord => WearFord * length,
                CartSurface.CartSlope => ground * length + WearSlope,
                CartSurface.CartOpen => ground * length + WearOpen,
                _ => ground * length,
            };
        }
    }

    /// <summary>O conserto de uma carroça parada num assentamento: o material já entregue junto dela e o trabalho feito.</summary>
    public struct CartMend : IComponentData
    {
        public int Logs, LogsHave, Iron, IronHave, Bronze, BronzeHave;
        /// <summary>De 0 a 1.</summary>
        public float Work;

        public bool Ready => LogsHave >= Logs && IronHave >= Iron && BronzeHave >= Bronze;
        public bool Started => LogsHave + IronHave + BronzeHave > 0;
    }

    /// <summary>Num grupo a pé: o Engenheiro que vai consertar uma quebrada na estrada, e o que leva.</summary>
    public struct FieldMend : IComponentData
    {
        public Entity Cart;
        public int Logs, Iron;
        public float Work;
    }

    /// <summary>Num grupo com carroça: vai buscar a carga de uma quebrada (Work: segundos na pilha de agora; Moved: pilhas já passadas).</summary>
    public struct LoadFetch : IComponentData
    {
        public Entity Broken;
        public float Work;
        public int Moved;
    }

    /// <summary>Por que uma ordem para a carroça quebrada não pode ser dada.</summary>
    public enum CartOrderBlock : byte { None, NotBroken, OnTheWay, NoEngineer, NoMaterial, NoCart, NoLoad, NobodyThere }

    /// <summary>
    /// O estado da carroça (EXTRA-8): quanto resta, o que a viagem gasta, o que falta para consertar e as
    /// ordens para a que quebrou na estrada. O desgaste em si é somado pela viagem (TravelCartWear.cs), do
    /// buffer da rota; nada aqui é sorteado.
    /// </summary>
    public static class CartCare
    {
        public static float State(in Cart c) => math.clamp(100f - c.Worn, 0f, 100f);

        /// <summary>O estado como a tela o escreve: só chega a 0 quando quebrou.</summary>
        public static int Shown(in Cart c) => c.Broken ? 0 : math.max(1, (int)math.round(State(c)));

        public static bool Fragile(in Cart c) => !c.Broken && State(c) < CartWear.FragileAt;

        /// <summary>O passo pela faixa: gasta ×0,9, frágil ×0,75.</summary>
        public static float Pace(in Cart c)
        {
            float s = State(c);
            return s < CartWear.FragileAt ? CartWear.FragilePace : s < CartWear.WornAt ? CartWear.WornPace : 1f;
        }

        /// <summary>O que multiplica o desgaste do caminho: a carga, o eixo e a dificuldade.</summary>
        public static float Strain(EntityManager em, Entity cart) => Strain(em, cart, Ambushes.Piles(em, cart));

        public static float Strain(EntityManager em, Entity cart, int piles)
        {
            Cart c = em.GetComponentData<Cart>(cart);
            float load = math.saturate(piles / (float)math.max(1, Carts.Capacity(em, cart)));
            return (1f + CartWear.WearLoad * load) * (c.Bronze ? CartWear.BronzeWear : 1f)
                * (Defense.Rules(em).Difficulty == Difficulty.Peaceful ? CartWear.PeacefulWear : 1f);
        }

        /// <summary>A última viagem pedida gasta mais do que resta, e ninguém mandou ir assim mesmo: não parte.</summary>
        public static bool MustMend(in Cart c) => c.Hold == CartHold.NeedsMending && !c.Anyway && State(c) < c.Need;

        /// <summary>Mandar assim mesmo: a próxima viagem parte com o estado que tiver.</summary>
        public static void GoAnyway(EntityManager em, Entity cart, bool on = true)
        {
            Cart c = em.GetComponentData<Cart>(cart);
            c.Anyway = on;
            em.SetComponentData(cart, c);
            if (on) Outposts.CartReady(em, c.Owner);
        }

        /// <summary>Tira estado de uma vez (a emboscada). Quebra na próxima olhada da viagem.</summary>
        public static void Hit(EntityManager em, Entity cart, float points)
        {
            if (cart == Entity.Null || !em.Exists(cart) || !em.HasComponent<Cart>(cart)) return;
            Cart c = em.GetComponentData<Cart>(cart);
            c.Worn = math.min(100f, c.Worn + points);
            em.SetComponentData(cart, c);
        }

        // ------------------------------------------------------------------ no assentamento

        /// <summary>O que o conserto pede: 1 tora a cada 25 pontos, a barra do eixo se estava frágil, as 2 toras de
        /// reserva se o condutor as gastou, e a barra de bronze se o eixo foi pedido.</summary>
        public static CartMend Bill(in Cart c)
        {
            float points = c.Worn;
            return new CartMend
            {
                Logs = (int)math.ceil(points / CartWear.MendPoints - 1e-3f) + (c.Patched ? CartWear.PatchLogs : 0),
                Iron = State(c) < CartWear.FragileAt ? CartWear.MendIron : 0,
                Bronze = c.WantsBronze && !c.Bronze ? CartWear.BronzeBars : 0,
            };
        }

        /// <summary>Segundos de trabalho do conserto, para um Engenheiro deste degrau (0 a 4).</summary>
        public static float MendTime(in Cart c, int rank) =>
            (math.ceil(c.Worn / CartWear.MendPoints - 1e-3f) * CartWear.MendSeconds + (c.WantsBronze && !c.Bronze ? CartWear.BronzeSeconds : 0f)) * Hand(rank);

        /// <summary>Cada nível do Engenheiro tira 10% do tempo, como nas máquinas.</summary>
        public static float Hand(int rank) => 1f - EngineerRules.SpeedPerLevel * math.clamp(rank, 0, EngineerRules.MostLevels);

        /// <summary>Entra no trabalho do Engenheiro: abaixo do limite, pedida na ficha, quebrada, ou parada por não aguentar a viagem.</summary>
        public static bool Wants(in Cart c) =>
            c.Broken || (c.WantsBronze && !c.Bronze) || (c.Worn >= 0.5f && (c.MendNow || State(c) < c.Keep || c.Hold == CartHold.NeedsMending)) || c.Patched;

        /// <summary>Consertada: 100, com a reserva de volta e o eixo novo, se foi pedido.</summary>
        public static void Mended(EntityManager em, Entity cart, float to = 100f)
        {
            Cart c = em.GetComponentData<Cart>(cart);
            c.Worn = math.min(c.Worn, 100f - to);
            if (to >= 100f && c.WantsBronze) { c.Bronze = true; c.WantsBronze = false; }
            c.Broken = c.Patched = c.MendNow = c.FragileTold = false;
            c.BrokenSince = 0;
            if (c.Hold is CartHold.NeedsMending or CartHold.Broken) { c.Hold = CartHold.None; c.Why = default; }
            em.SetComponentData(cart, c);
            if (em.HasComponent<CartMend>(cart)) em.RemoveComponent<CartMend>(cart);
            Outposts.CartReady(em, c.Owner);
        }

        /// <summary>O assentamento em que a carroça está parada (Null: fora de todos).</summary>
        public static Entity PlaceOf(EntityManager em, Entity cart)
        {
            Cart c = em.GetComponentData<Cart>(cart);
            var map = new SettlementMap();
            map.Refresh(em);
            return MapPins.Outside(em, Colony.Ensure(em), map, c.Cell) ? Entity.Null : map.Of(VillagerBody.Centre(c.Cell));
        }

        /// <summary>Há um Engenheiro que mora neste lugar e pode trabalhar.</summary>
        public static bool EngineerAt(EntityManager em, Entity place)
        {
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Villager>());
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in all)
            {
                Villager who = em.GetComponentData<Villager>(v);
                if (who.Profession == Profession.Engineer && !who.IsTrader && !who.Retired && !em.HasComponent<Captive>(v) && Settlements.HomeOf(em, v) == place) return true;
            }
            return false;
        }

        // ------------------------------------------------------------------ quebrada na estrada: as ordens

        /// <summary>As toras que o Engenheiro leva: as do conserto e, se o condutor gastou a reserva, as duas dela.</summary>
        public static int FieldLogsFor(in Cart c) => CartWear.FieldLogs + (c.Patched ? CartWear.PatchLogs : 0);

        /// <summary>O grupo que já vai a esta carroça (consertar ou buscar a carga), ou Null.</summary>
        public static Entity HelpOnTheWay(EntityManager em, Entity cart)
        {
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<FieldMend>()))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity g in all) if (em.GetComponentData<FieldMend>(g).Cart == cart && Going(em, g)) return g;
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<LoadFetch>()))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity g in all) if (em.GetComponentData<LoadFetch>(g).Broken == cart && Going(em, g)) return g;
            return Entity.Null;
        }

        static bool Going(EntityManager em, Entity g) => em.HasComponent<TravelGroup>(g) && !em.GetComponentData<TravelGroup>(g).Homeward;

        /// <summary>O Engenheiro livre mais perto da carroça, com material de sobra no lugar de onde sai.</summary>
        static Entity Mender(EntityManager em, Entity cart, out CartOrderBlock block)
        {
            block = CartOrderBlock.NoEngineer;
            Cart c = em.GetComponentData<Cart>(cart);
            int logs = FieldLogsFor(c);
            Entity best = Entity.Null;
            float d = float.MaxValue;
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Villager>(), ComponentType.ReadOnly<VillagerBody>());
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in all)
            {
                if (em.GetComponentData<Villager>(v).Profession != Profession.Engineer || !Carts.CanDrive(em, v)) continue;
                Entity place = TravelPacks.PlaceOf(em, v);
                if (TravelPacks.Free(em, Item.Log, place) < logs || TravelPacks.Free(em, Item.IronBar, place) < CartWear.FieldIron)
                {
                    if (best == Entity.Null) block = CartOrderBlock.NoMaterial;
                    continue;
                }
                float here = math.distancesq(em.GetComponentData<VillagerBody>(v).Position, VillagerBody.Centre(c.Cell));
                if (here >= d) continue;
                d = here;
                best = v;
                block = CartOrderBlock.None;
            }
            return best;
        }

        public static CartOrderBlock MenderBlocked(EntityManager em, Entity cart)
        {
            if (!em.GetComponentData<Cart>(cart).Broken) return CartOrderBlock.NotBroken;
            if (HelpOnTheWay(em, cart) != Entity.Null) return CartOrderBlock.OnTheWay;
            Mender(em, cart, out CartOrderBlock block);
            return block;
        }

        /// <summary>Mandar conserto: o Engenheiro busca as toras e a barra no estoque, vai a pé e conserta no lugar.</summary>
        public static bool SendMender(EntityManager em, Entity cart, out string why)
        {
            CartOrderBlock block = MenderBlocked(em, cart);
            why = BlockText(block);
            if (block != CartOrderBlock.None) return false;
            Entity v = Mender(em, cart, out _);
            Cart c = em.GetComponentData<Cart>(cart);
            Entity place = TravelPacks.PlaceOf(em, v);
            if (!Travel.Send(em, new List<Entity> { v }, c.Cell, TravelFaction.Village, "a carroça quebrada", TravelErrand.Mend, out Entity g, out why) || g == Entity.Null) return false;
            em.AddComponentData(g, new FieldMend { Cart = cart });
            TravelPacks.Add(em, g, v, place, Item.Log, FieldLogsFor(c), PackInto.Repair);
            TravelPacks.Add(em, g, v, place, Item.IronBar, CartWear.FieldIron, PackInto.Repair);
            ColonyLog.Post(em, $"{em.GetComponentData<Villager>(v).Name} vai consertar a carroça quebrada.", MessageKind.Work, c.Cell, v);
            return true;
        }

        public static CartOrderBlock FetchBlocked(EntityManager em, Entity cart, out Entity with)
        {
            with = Entity.Null;
            Cart c = em.GetComponentData<Cart>(cart);
            if (!c.Broken) return CartOrderBlock.NotBroken;
            if (HelpOnTheWay(em, cart) != Entity.Null) return CartOrderBlock.OnTheWay;
            if (Ambushes.Piles(em, cart) == 0) return CartOrderBlock.NoLoad;
            with = Carts.Free(em, Carts.ParkingSpot(em));
            return with == Entity.Null ? CartOrderBlock.NoCart : CartOrderBlock.None;
        }

        /// <summary>Buscar a carga: outra carroça livre vai até lá, recebe as pilhas e segue com elas.</summary>
        public static bool SendForLoad(EntityManager em, Entity cart, out string why)
        {
            CartOrderBlock block = FetchBlocked(em, cart, out Entity with);
            why = BlockText(block);
            if (block != CartOrderBlock.None) return false;
            Cart c = em.GetComponentData<Cart>(cart);
            if (!Carts.Go(em, with, c.Cell, null, Entity.Null, TravelErrand.Salvage, "a carga da carroça quebrada", out Entity g, out why) || g == Entity.Null) return false;
            em.AddComponentData(g, new LoadFetch { Broken = cart });
            return true;
        }

        /// <summary>Largar: quem está com ela volta a pé (o boi também); a carga fica.</summary>
        public static bool Abandon(EntityManager em, Entity cart)
        {
            Cart c = em.GetComponentData<Cart>(cart);
            if (!c.Broken || c.Group == Entity.Null || !em.Exists(c.Group) || !em.HasComponent<TravelGroup>(c.Group)) return false;
            TravelGroup t = em.GetComponentData<TravelGroup>(c.Group);
            t.Recalled = true;
            em.SetComponentData(c.Group, t);
            return true;
        }

        public static string BlockText(CartOrderBlock block) => block switch
        {
            CartOrderBlock.OnTheWay => "já tem gente a caminho",
            CartOrderBlock.NoEngineer => "sem Engenheiro livre",
            CartOrderBlock.NoMaterial => "falta tora ou barra de ferro",
            CartOrderBlock.NoCart => "sem outra carroça livre",
            CartOrderBlock.NoLoad => "não ficou carga nela",
            CartOrderBlock.NobodyThere => "ninguém está com ela",
            CartOrderBlock.NotBroken => "ela não está quebrada",
            _ => null,
        };

        /// <summary>Quem conduzia, ou a quem a carroça serve: "a carroça de Caetano", "a carroça de Pedra Funda".</summary>
        public static string NameOf(EntityManager em, Entity cart)
        {
            Cart c = em.GetComponentData<Cart>(cart);
            if (c.Owner != Entity.Null && em.Exists(c.Owner))
            {
                if (em.HasComponent<Outpost>(c.Owner)) return "a carroça de " + Outposts.Name(em, c.Owner);
                if (em.HasComponent<Town>(c.Owner)) return "a carroça para " + em.GetComponentData<Town>(c.Owner).Name;
            }
            return "a carroça " + c.Id;
        }
    }
}
