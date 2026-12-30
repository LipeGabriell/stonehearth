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
    /// <summary>Os números da compra de animais (EXTRA-7). Os de cada espécie (preço, estoque da vila, vagas na estrada,
    /// passo, Suprimento) estão na ficha dela.</summary>
    public static class AnimalTradeRules
    {
        /// <summary>O preço na vila que não é a do ofício, quando no mundo não há uma.</summary>
        public const float WrongTradeMarkup = 1.5f;
        /// <summary>Dias até um animal vendido voltar ao estoque da vila.</summary>
        public const double RestockDays = 5;
        /// <summary>Animais na corda que o mascate traz por visita, a pé e em caravana; e gaiolas.</summary>
        public const int PeddlerBrings = 1, CaravanBrings = 2, PeddlerCages = 1;
        /// <summary>Vagas ao lado da carroça (o gado ocupa 2).</summary>
        public const int CartRooms = 4;
        /// <summary>Pôr a corda, e tirar.</summary>
        public const float LeadSeconds = 10f;
        /// <summary>A chance de cada animal comprado ser fêmea.</summary>
        public const float FemaleShare = 0.5f;
        /// <summary>O passo de um grupo cujos animais não comeram no dia.</summary>
        public const float UnfedPace = 0.5f;
    }

    /// <summary>Um animal pago ao mascate que ainda não chegou (na vila que o vendeu).</summary>
    [InternalBufferCapacity(0)]
    public struct AnimalOrder : IBufferElementData
    {
        public AnimalKind Kind;
        [MarshalAs(UnmanagedType.U1)] public bool Female;
        public byte Coat;
        public int Paid;
        /// <summary>Está com o mascate, na estrada.</summary>
        [MarshalAs(UnmanagedType.U1)] public bool Aboard;
    }

    /// <summary>Um animal que a vila vendeu, e quando ela tem outro no lugar.</summary>
    [InternalBufferCapacity(0)]
    public struct AnimalSold : IBufferElementData
    {
        public AnimalKind Kind;
        public double BackAt;
    }

    /// <summary>Quantos animais já foram comprados (no colono): o sorteio do sexo sai deste número.</summary>
    public struct AnimalTradeLog : IComponentData { public int Bought; }

    /// <summary>A carroça que foi buscar animais.</summary>
    public struct CartFetch : IComponentData
    {
        public Entity Town;
        /// <summary>O assentamento de onde saiu: é nele que os animais precisam de vaga.</summary>
        public Entity Home;
        /// <summary>Leva o pedido da vila na ida.</summary>
        [MarshalAs(UnmanagedType.U1)] public bool Delivers;
        /// <summary>O último dia em que os animais comeram na estrada, e se ficaram sem.</summary>
        public int FedDay;
        [MarshalAs(UnmanagedType.U1)] public bool Hungry;
        /// <summary>O passo do grupo por causa deles.</summary>
        public float Pace;
    }

    /// <summary>O que a carroça foi buscar e ainda não comprou.</summary>
    [InternalBufferCapacity(2)]
    public struct CartWish : IBufferElementData
    {
        public AnimalKind Kind;
        public int Count;
    }

    /// <summary>Por que não dá para encomendar ou buscar agora.</summary>
    public enum AnimalBlock : byte { None, Unknown, Closed, NotSold, NoPen, NoRoom, NoStock, NoCoins, NoPeddler, CartOut, NoCart, TooMany }

    /// <summary>Quem vende uma espécie, visto da vila.</summary>
    public enum SellerState : byte { Known, NotMet, Closed, Nobody }

    /// <summary>O que um cercado tem e o que ainda vem, por sexo.</summary>
    public struct HerdOutlook
    {
        public int Males, Females, ComingMales, ComingFemales, ComingUnknown;
        public int Coming => ComingMales + ComingFemales + ComingUnknown;

        /// <summary>A chance de haver macho e fêmea depois de comprar mais n.</summary>
        public float CoupleChance(int n)
        {
            bool male = Males + ComingMales > 0, female = Females + ComingFemales > 0;
            if (male && female) return 1f;
            n += ComingUnknown;
            if (n <= 0) return 0f;
            float f = AnimalTradeRules.FemaleShare, m = 1f - f;
            if (male) return 1f - math.pow(m, n);
            if (female) return 1f - math.pow(f, n);
            return 1f - math.pow(f, n) - math.pow(m, n);
        }
    }

    /// <summary>
    /// A compra de animais (EXTRA-7): quem vende, por quanto, quantos tem, o sorteio do sexo, a encomenda ao mascate e a
    /// carroça que vai buscar. O animal na estrada, amarrado ou na corda é de <see cref="AnimalRoad"/>.
    /// </summary>
    public static class AnimalTrade
    {
        static double Now(EntityManager em) => em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;

        // ------------------------------------------------------------------ quem vende

        static bool Is(in Town t, TownKind kind)
        {
            // A vila não guarda o tipo: o que ela faz diz qual é.
            TownKinds.Goods g = TownKinds.GoodsOf(kind);
            return t.Produces1 == g.P1 && t.Produces2 == g.P2;
        }

        static bool Standing(EntityManager em, Entity town) => !Diplomacy.Of(em, town).Destroyed;

        static List<Entity> Towns(EntityManager em)
        {
            var list = new List<Entity>();
            using var q = em.CreateEntityQuery(typeof(Town));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all) if (Standing(em, e)) list.Add(e);
            return list;
        }

        /// <summary>A vila é de um ofício que vende algum animal.</summary>
        static bool KeepsAnimals(in Town t)
        {
            foreach (AnimalSpecies s in AnimalSheets.All) if (s.On && Is(t, s.Seller)) return true;
            return false;
        }

        /// <summary>
        /// Esta vila vende a espécie? As do ofício dela; sem nenhuma no mundo, as de outro ofício que venda animais,
        /// mais caro; sem nenhuma dessas, a vila mais perto do estandarte.
        /// </summary>
        public static bool Sells(EntityManager em, Entity town, AnimalKind kind, out float markup)
        {
            markup = 1f;
            AnimalSpecies species = AnimalSheets.Of(kind);
            if (!species.On || !em.Exists(town) || !em.HasComponent<Town>(town) || !Standing(em, town)) return false;
            Town t = em.GetComponentData<Town>(town);
            if (Is(t, species.Seller)) return true;
            markup = AnimalTradeRules.WrongTradeMarkup;
            List<Entity> towns = Towns(em);
            bool keepers = false;
            foreach (Entity e in towns)
            {
                Town other = em.GetComponentData<Town>(e);
                if (Is(other, species.Seller)) return false;
                keepers |= KeepsAnimals(other);
            }
            if (keepers) return KeepsAnimals(t);
            Entity colony = Colony.Ensure(em), nearest = Entity.Null;
            int2 banner = em.HasComponent<ColonyBanner>(colony) ? em.GetComponentData<ColonyBanner>(colony).Cell.xz : default;
            float best = float.MaxValue;
            foreach (Entity e in towns)
            {
                float d = math.distancesq((float2)em.GetComponentData<Town>(e).Location, (float2)banner);
                if (d >= best) continue;
                best = d;
                nearest = e;
            }
            return nearest == town;
        }

        /// <summary>As espécies que a vila vende, na ordem das fichas.</summary>
        public static List<AnimalSpecies> SoldBy(EntityManager em, Entity town)
        {
            var list = new List<AnimalSpecies>();
            foreach (AnimalSpecies s in AnimalSheets.All) if (Sells(em, town, s.Kind, out _)) list.Add(s);
            return list;
        }

        /// <summary>A vila que vende a espécie: a conhecida e aberta mais perto; senão, por que não há.</summary>
        public static SellerState Seller(EntityManager em, AnimalKind kind, out Entity town)
        {
            town = Entity.Null;
            double now = Now(em);
            Entity colony = Colony.Ensure(em);
            int2 banner = em.HasComponent<ColonyBanner>(colony) ? em.GetComponentData<ColonyBanner>(colony).Cell.xz : default;
            float best = float.MaxValue;
            bool closed = false, any = false;
            foreach (Entity e in Towns(em))
            {
                if (!Sells(em, e, kind, out _)) continue;
                any = true;
                Town t = em.GetComponentData<Town>(e);
                if (!t.Known) continue;
                if (Diplomacy.Closed(em, e, now)) { closed = true; continue; }
                float d = math.distancesq((float2)t.Location, (float2)banner);
                if (d >= best) continue;
                best = d;
                town = e;
            }
            return town != Entity.Null ? SellerState.Known : closed ? SellerState.Closed : any ? SellerState.NotMet : SellerState.Nobody;
        }

        /// <summary>Por que não há de quem comprar, para a ficha do cercado e o cartão da zona (null: há).</summary>
        public static string NoSeller(EntityManager em, AnimalKind kind)
        {
            AnimalSpecies s = AnimalSheets.Of(kind);
            SellerState state = Seller(em, kind, out _);
            if (state == SellerState.Known) return null;
            if (state == SellerState.Closed) return $"A vila que vende {s.Noun.Many} não negocia conosco";
            bool trade = false;
            foreach (Entity e in Towns(em)) trade |= Is(em.GetComponentData<Town>(e), s.Seller);
            return state == SellerState.NotMet && trade ? $"Os {TownKinds.Folk(s.Seller)}, que vendem {s.Noun.Many}, ainda não são conhecidos"
                : $"Nenhum vizinho conhecido vende {s.Noun.Many}";
        }

        // ------------------------------------------------------------------ preço e estoque

        /// <summary>O preço de hoje: a ficha, a cotação do que o animal dá, e os descontos de sempre (tratado, artesão
        /// amigo, postura da vila).</summary>
        public static int Price(EntityManager em, Entity town, AnimalKind kind)
        {
            Sells(em, town, kind, out float markup);
            AnimalSpecies s = AnimalSheets.Of(kind);
            float quote = MarketExchange.Price(em, s.Product) / math.max(1, ItemCatalog.Value(s.Product));
            Town t = em.GetComponentData<Town>(town);
            return math.max(1, (int)math.round(s.BuyPrice * markup * quote * Trade.TreatyBuy(t) * TownStances.BuyFactor(em) * Residents.PriceFactor(em, town, s.Product)));
        }

        /// <summary>Quantos a vila tem à venda; sem nenhum, em quantos dias volta o próximo.</summary>
        public static int Stock(EntityManager em, Entity town, AnimalKind kind, out float days)
        {
            days = 0f;
            if (!Sells(em, town, kind, out _)) return 0;
            int left = AnimalSheets.Of(kind).TownStock;
            if (!em.HasBuffer<AnimalSold>(town)) return left;
            double now = Now(em), next = double.MaxValue;
            foreach (AnimalSold s in em.GetBuffer<AnimalSold>(town, true))
            {
                if (s.Kind != kind || s.BackAt <= now) continue;
                left--;
                next = math.min(next, s.BackAt);
            }
            if (left <= 0 && next < double.MaxValue) days = (float)((next - now) / WorldTime.DayLength);
            return math.max(0, left);
        }

        static DynamicBuffer<T> Buffer<T>(EntityManager em, Entity e) where T : unmanaged, IBufferElementData =>
            em.HasBuffer<T>(e) ? em.GetBuffer<T>(e) : em.AddBuffer<T>(e);

        static void TakeFromTown(EntityManager em, Entity town, AnimalKind kind, int count)
        {
            double now = Now(em);
            DynamicBuffer<AnimalSold> sold = Buffer<AnimalSold>(em, town);
            for (int i = sold.Length - 1; i >= 0; i--) if (sold[i].BackAt <= now) sold.RemoveAt(i);
            for (int i = 0; i < count; i++) sold.Add(new AnimalSold { Kind = kind, BackAt = now + AnimalTradeRules.RestockDays * WorldTime.DayLength });
        }

        // ------------------------------------------------------------------ o sorteio

        /// <summary>O sexo do animal comprado: do mundo, da vila e do número da compra. Carregar o save não muda.</summary>
        public static bool Female(ulong seed, int2 town, int number) =>
            Roll(seed, town, number, 0x5E70u) < AnimalTradeRules.FemaleShare;

        static float Roll(ulong seed, int2 town, int number, uint what) =>
            Unity.Mathematics.Random.CreateFromIndex(math.hash(new uint4(math.hash(new uint2((uint)seed, (uint)(seed >> 32))), math.hash(town), (uint)number, what))).NextFloat();

        static ulong Seed(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(VoxelWorldConfig));
            return q.IsEmpty ? 0UL : q.GetSingleton<VoxelWorldConfig>().Seed;
        }

        /// <summary>Sorteia o próximo animal comprado (e conta a compra).</summary>
        static void Draw(EntityManager em, Entity town, AnimalKind kind, out bool female, out byte coat)
        {
            Entity colony = Colony.Ensure(em);
            AnimalTradeLog log = em.HasComponent<AnimalTradeLog>(colony) ? em.GetComponentData<AnimalTradeLog>(colony) : default;
            int2 place = em.GetComponentData<Town>(town).Location;
            ulong seed = Seed(em);
            female = Female(seed, place, log.Bought);
            coat = (byte)math.min(math.max(1, HerdRules.Coats(kind)) - 1, (int)(Roll(seed, place, log.Bought, 0xC0A7u) * math.max(1, HerdRules.Coats(kind))));
            log.Bought++;
            if (em.HasComponent<AnimalTradeLog>(colony)) em.SetComponentData(colony, log);
            else em.AddComponentData(colony, log);
        }

        // ------------------------------------------------------------------ vaga

        /// <summary>O que há da espécie nos cercados de um assentamento, e o que vem para ele.</summary>
        public static HerdOutlook Outlook(EntityManager em, Entity settlement, AnimalKind kind)
        {
            var o = new HerdOutlook();
            foreach ((Entity pen, Pen p) in PensOf(em, settlement))
            {
                if (p.Kind != kind) continue;
                HerdCount c = HerdCount.Of(em, pen);
                o.Males += c.Males;
                o.Females += c.Females;
            }
            Coming(em, settlement, kind, ref o);
            return o;
        }

        static List<(Entity, Pen)> PensOf(EntityManager em, Entity settlement)
        {
            var list = new List<(Entity, Pen)>();
            using var q = em.CreateEntityQuery(typeof(Pen));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                Pen p = em.GetComponentData<Pen>(e);
                if (Settlements.Of(em, p.Centre) == settlement) list.Add((e, p));
            }
            return list;
        }

        /// <summary>Conta os que vêm: encomendados, com o mascate, na carroça, a buscar, amarrados e na corda.</summary>
        static void Coming(EntityManager em, Entity settlement, AnimalKind? kind, ref HerdOutlook o)
        {
            if (settlement == Settlements.Village(em))
            {
                using var q = em.CreateEntityQuery(typeof(Town), typeof(AnimalOrder));
                using var towns = q.ToEntityArray(Allocator.Temp);
                foreach (Entity t in towns)
                    foreach (AnimalOrder order in em.GetBuffer<AnimalOrder>(t, true))
                        if (kind == null || order.Kind == kind) { if (order.Female) o.ComingFemales++; else o.ComingMales++; }
            }
            using (var q = em.CreateEntityQuery(typeof(CartFetch), typeof(CartWish)))
            using (var carts = q.ToEntityArray(Allocator.Temp))
                foreach (Entity c in carts)
                    if (em.GetComponentData<CartFetch>(c).Home == settlement)
                        foreach (CartWish w in em.GetBuffer<CartWish>(c, true)) if (kind == null || w.Kind == kind) o.ComingUnknown += w.Count;
            using (var q = em.CreateEntityQuery(typeof(Animal), typeof(AnimalDelivery)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                {
                    Animal a = em.GetComponentData<Animal>(e);
                    if ((kind != null && a.Kind != kind) || AnimalRoad.HomeOf(em, e) != settlement) continue;
                    if (a.Female) o.ComingFemales++; else o.ComingMales++;
                }
        }

        /// <summary>Quantos cabem ainda nos cercados da espécie num assentamento, contando os que vêm. −1: não há cercado dela.</summary>
        public static int Room(EntityManager em, Entity settlement, AnimalKind kind)
        {
            int room = 0, heads = 0;
            bool any = false;
            foreach ((Entity pen, Pen p) in PensOf(em, settlement))
            {
                HerdCount c = HerdCount.Of(em, pen);
                heads += c.Heads;
                if (p.Kind != kind) continue;
                any = true;
                room += math.max(0, (int)math.floor(p.Cap - c.Load));
            }
            if (!any) return -1;
            var same = new HerdOutlook();
            Coming(em, settlement, kind, ref same);
            var all = new HerdOutlook();
            Coming(em, settlement, null, ref all);
            return math.max(0, math.min(room - same.Coming, HerdRules.MostPerSettlement - heads - all.Coming));
        }

        // ------------------------------------------------------------------ pode?

        /// <summary>O que impede de comprar, comum aos dois jeitos. lacking: moedas que faltam, ou os dias até ter estoque.</summary>
        static AnimalBlock Blocked(EntityManager em, Entity town, AnimalKind kind, int count, Entity home, out float lacking)
        {
            lacking = 0f;
            if (!em.Exists(town) || !em.GetComponentData<Town>(town).Known) return AnimalBlock.Unknown;
            if (Diplomacy.Closed(em, town, Now(em))) return AnimalBlock.Closed;
            if (!Sells(em, town, kind, out _)) return AnimalBlock.NotSold;
            int room = Room(em, home, kind);
            if (room < 0) return AnimalBlock.NoPen;
            if (room < count) return AnimalBlock.NoRoom;
            if (Stock(em, town, kind, out lacking) < count) return AnimalBlock.NoStock;
            lacking = Price(em, town, kind) * count - em.GetComponentData<Treasury>(Colony.Ensure(em)).Coins;
            return lacking > 0f ? AnimalBlock.NoCoins : AnimalBlock.None;
        }

        public static AnimalBlock CanOrder(EntityManager em, Entity town, AnimalKind kind, int count, out float lacking)
        {
            AnimalBlock block = Blocked(em, town, kind, count, Settlements.Village(em), out lacking);
            return block == AnimalBlock.None && !Trade.TraderPresent(em, town) ? AnimalBlock.NoPeddler : block;
        }

        public static AnimalBlock CanFetch(EntityManager em, Entity town, AnimalKind kind, int count, out float lacking)
        {
            Entity cart = FreeCart(em);
            Entity home = cart != Entity.Null ? Settlements.Of(em, VillagerBody.Centre(em.GetComponentData<Cart>(cart).Cell)) : Settlements.Village(em);
            AnimalBlock block = Blocked(em, town, kind, count, home, out lacking);
            if (block != AnimalBlock.None) return block;
            if (AnimalSheets.Of(kind).RoadRoom * count > AnimalTradeRules.CartRooms) return AnimalBlock.TooMany;
            if (em.GetComponentData<Town>(town).OnRoad) return AnimalBlock.CartOut;
            return cart == Entity.Null ? AnimalBlock.NoCart : AnimalBlock.None;
        }

        static Entity FreeCart(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            return em.HasComponent<ColonyBanner>(colony) ? Carts.Free(em, em.GetComponentData<ColonyBanner>(colony).Cell) : Entity.Null;
        }

        /// <summary>O motivo, para o botão apagado (null: pode).</summary>
        public static string Why(AnimalBlock block, AnimalKind kind, float lacking)
        {
            AnimalSpecies s = AnimalSheets.Of(kind);
            int days = math.max(1, (int)math.ceil(lacking));
            return block switch
            {
                AnimalBlock.None => null,
                AnimalBlock.Unknown => "vila ainda desconhecida",
                AnimalBlock.Closed => "esta vila não negocia conosco",
                AnimalBlock.NotSold => $"não vende {s.Noun.Many}",
                AnimalBlock.NoPen => $"sem {s.PenName.ToLowerInvariant()}",
                AnimalBlock.NoRoom => $"sem vaga no {s.PenName.ToLowerInvariant()}",
                AnimalBlock.NoStock => lacking > 0f ? $"volta em {days} {(days == 1 ? "dia" : "dias")}" : "a vila não tem tantos",
                AnimalBlock.NoCoins => $"{(lacking < 1.5f ? "falta" : "faltam")} {math.ceil(lacking):0} {(lacking < 1.5f ? "moeda" : "moedas")}",
                AnimalBlock.NoPeddler => "o mascate não está na vila",
                AnimalBlock.CartOut => "já há uma carroça na estrada para lá",
                AnimalBlock.NoCart => "sem carroça livre",
                _ => $"a carroça traz até {AnimalTradeRules.CartRooms / math.max(1, s.RoadRoom)}",
            };
        }

        // ------------------------------------------------------------------ encomendar

        /// <summary>"2 ovelhas: 1 fêmea e 1 macho".</summary>
        static string Bought(AnimalKind kind, int females, int males)
        {
            string sexes = males == 0 ? (females == 1 ? "fêmea" : females + " fêmeas") : females == 0 ? (males == 1 ? "macho" : males + " machos")
                : $"{females} {(females == 1 ? "fêmea" : "fêmeas")} e {males} {(males == 1 ? "macho" : "machos")}";
            return $"{AnimalSheets.Of(kind).Noun.Count(females + males)} ({sexes})";
        }

        static void Pay(EntityManager em, int coins)
        {
            Entity colony = Colony.Ensure(em);
            Treasury t = em.GetComponentData<Treasury>(colony);
            t.Coins -= coins;
            em.SetComponentData(colony, t);
        }

        /// <summary>Encomenda ao mascate que está na vila: paga na hora, o sexo sai na hora, e o animal vem nas próximas visitas.</summary>
        public static bool Order(EntityManager em, Entity town, AnimalKind kind, int count, out AnimalBlock block)
        {
            block = count <= 0 ? AnimalBlock.NotSold : CanOrder(em, town, kind, count, out _);
            if (block != AnimalBlock.None) return false;
            int price = Price(em, town, kind), females = 0;
            Pay(em, price * count);
            for (int i = 0; i < count; i++)
            {
                Draw(em, town, kind, out bool female, out byte coat);
                if (female) females++;
                Buffer<AnimalOrder>(em, town).Add(new AnimalOrder { Kind = kind, Female = female, Coat = coat, Paid = price });
            }
            TakeFromTown(em, town, kind, count);
            Trade.Dealt(em, town);
            ColonyLog.Post(em, $"Encomenda paga em {em.GetComponentData<Town>(town).Name}: {Bought(kind, females, count - females)}, {price * count} moedas. Vem com o mascate.", MessageKind.Trade);
            return true;
        }

        /// <summary>Devolve as moedas de encomendas que não vão chegar (aboard: só as que estavam com o mascate).</summary>
        public static int Refund(EntityManager em, Entity town, bool aboard)
        {
            if (!em.HasBuffer<AnimalOrder>(town)) return 0;
            DynamicBuffer<AnimalOrder> orders = em.GetBuffer<AnimalOrder>(town);
            int coins = 0;
            for (int i = orders.Length - 1; i >= 0; i--)
            {
                if (aboard && !orders[i].Aboard) continue;
                coins += orders[i].Paid;
                orders.RemoveAt(i);
            }
            if (coins > 0) Pay(em, -coins);
            return coins;
        }

        /// <summary>O mascate vai partir: os primeiros da fila vão com ele (caravan: em caravana, leva mais um na corda).</summary>
        public static void Board(EntityManager em, Entity town, bool caravan)
        {
            if (!em.HasBuffer<AnimalOrder>(town)) return;
            DynamicBuffer<AnimalOrder> orders = em.GetBuffer<AnimalOrder>(town);
            int led = caravan ? AnimalTradeRules.CaravanBrings : AnimalTradeRules.PeddlerBrings, caged = 0;
            for (int i = 0; i < orders.Length; i++)
            {
                AnimalOrder o = orders[i];
                AnimalSpecies s = AnimalSheets.Of(o.Kind);
                if (s.Caged ? caged >= s.PerCage * AnimalTradeRules.PeddlerCages : led <= 0) { o.Aboard = false; orders[i] = o; continue; }
                if (s.Caged) caged++; else led--;
                o.Aboard = true;
                orders[i] = o;
            }
        }

        /// <summary>O passo de quem leva o que está a bordo.</summary>
        public static float AboardPace(EntityManager em, Entity town)
        {
            float pace = 1f;
            if (em.HasBuffer<AnimalOrder>(town))
                foreach (AnimalOrder o in em.GetBuffer<AnimalOrder>(town, true)) if (o.Aboard) pace = math.min(pace, AnimalSheets.Of(o.Kind).LedPace);
            return pace;
        }

        /// <summary>A caravana desta vila anda no passo dos animais que traz (ao sair, e ao voltar do save).</summary>
        public static void SetCaravanPace(EntityManager em, Entity group, Entity town)
        {
            if (group == Entity.Null || !em.Exists(group)) return;
            TravelGroup t = em.GetComponentData<TravelGroup>(group);
            t.Speed = VillagerRules.WalkSpeed * AboardPace(em, town);
            em.SetComponentData(group, t);
        }

        /// <summary>O mascate entrou no vale: os animais a bordo andam com ele até a vila.</summary>
        public static void ComeIn(EntityManager em, Entity town, Entity trader)
        {
            if (!em.HasBuffer<AnimalOrder>(town)) return;
            var mine = new List<AnimalOrder>();
            DynamicBuffer<AnimalOrder> orders = em.GetBuffer<AnimalOrder>(town);
            for (int i = 0; i < orders.Length; i++) if (orders[i].Aboard) { mine.Add(orders[i]); orders.RemoveAt(i--); }
            if (mine.Count == 0) return;
            float3 at = em.GetComponentData<VillagerBody>(trader).Position;
            float pace = 1f;
            for (int i = 0; i < mine.Count; i++)
            {
                pace = math.min(pace, AnimalSheets.Of(mine[i].Kind).LedPace);
                AnimalRoad.Make(em, mine[i].Kind, mine[i].Female, mine[i].Coat, at, new AnimalDelivery { Stage = DeliveryStage.Peddler, With = trader, Slot = (byte)i });
            }
            em.AddComponentData(trader, new LeadingAnimals { Pace = pace });
        }

        // ------------------------------------------------------------------ buscar

        /// <summary>Manda uma carroça livre buscar (delivers: leva junto o pedido aberto da vila, se há com quê).</summary>
        public static bool Fetch(EntityManager em, Entity town, AnimalKind kind, int count, bool delivers, out string why)
        {
            count = math.max(1, count);
            AnimalBlock block = CanFetch(em, town, kind, count, out float lacking);
            why = Why(block, kind, lacking);
            if (block != AnimalBlock.None) return false;
            Entity cart = FreeCart(em);
            delivers &= CanDeliverToo(em, town);
            Town t = em.GetComponentData<Town>(town);
            var fetch = new CartFetch { Town = town, Home = Settlements.Of(em, VillagerBody.Centre(em.GetComponentData<Cart>(cart).Cell)), Delivers = delivers, FedDay = -1, Pace = 1f };
            if (em.HasComponent<CartFetch>(cart)) em.SetComponentData(cart, fetch); else em.AddComponentData(cart, fetch);
            DynamicBuffer<CartWish> wishes = Buffer<CartWish>(em, cart);
            wishes.Clear();
            wishes.Add(new CartWish { Kind = kind, Count = count });
            int grain = LoadGrain(em, cart, t, kind, count);
            bool sent = delivers ? Trade.FulfilRequest(em, town, out why) : Trade.SendCart(em, town, t.RequestItem, 0, false, out why);
            if (sent)
            {
                ColonyLog.Post(em, $"A carroça foi buscar {AnimalSheets.Of(kind).Noun.Count(count)} em {t.Name}.", MessageKind.Trade);
                return true;
            }
            if (em.Exists(cart))
            {
                Forget(em, cart);
                if (grain > 0 && Carts.Count(em, cart, Item.Grain) > 0) Carts.Unload(em, cart, em.GetComponentData<Cart>(cart).Cell);
            }
            why ??= "sem caminho";
            return false;
        }

        /// <summary>Há um pedido aberto da vila, e o estoque o cobre: a mesma viagem o leva.</summary>
        public static bool CanDeliverToo(EntityManager em, Entity town)
        {
            Town t = em.GetComponentData<Town>(town);
            return t.RequestCount > 0 && Now(em) <= t.RequestUntil && !t.OnRoad && Trade.Count(em, t.RequestItem) >= t.RequestCount;
        }

        /// <summary>A ração da volta, do que houver no estoque: sem pasto na parada, é o que eles comem.</summary>
        static int LoadGrain(EntityManager em, Entity cart, in Town t, AnimalKind kind, int count)
        {
            float blocks = math.distance(((float3)em.GetComponentData<Cart>(cart).Cell).xz, (float2)t.Location);
            int days = (int)math.floor(blocks * 1.5f / CartRules.NaturalSpeed / WorldTime.DayLength);
            int want = math.min(days * HerdRules.GrainPerDay(kind) * count, Trade.Count(em, Item.Grain));
            if (t.RequestCount > 0 && t.RequestItem == Item.Grain) want = math.min(want, math.max(0, Trade.Count(em, Item.Grain) - t.RequestCount));
            if (want <= 0 || !Trade.TakeFromStock(em, Item.Grain, want)) return 0;
            Carts.Put(em, cart, Item.Grain, want);
            return want;
        }

        /// <summary>A viagem é só para buscar: o pedido aberto da vila continua aberto.</summary>
        public static bool OnlyFetching(EntityManager em, Entity cart) => em.HasComponent<CartFetch>(cart) && !em.GetComponentData<CartFetch>(cart).Delivers;

        /// <summary>A carroça chegou à vila: compra o que foi buscar, até onde o estoque de lá e o cofre deixam.</summary>
        public static void Arrived(EntityManager em, Entity town, Entity cart)
        {
            if (!em.HasComponent<CartFetch>(cart) || !em.HasBuffer<CartWish>(cart)) return;
            var wishes = new List<CartWish>();
            foreach (CartWish w in em.GetBuffer<CartWish>(cart, true)) wishes.Add(w);
            em.GetBuffer<CartWish>(cart).Clear();
            int slot = AnimalRoad.WithCart(em, cart).Count;
            string name = em.GetComponentData<Town>(town).Name.ToString();
            float3 at = VillagerBody.Centre(em.GetComponentData<Cart>(cart).Cell);
            foreach (CartWish w in wishes)
            {
                int price = Price(em, town, w.Kind);
                int count = math.min(w.Count, math.min(Stock(em, town, w.Kind, out _), em.GetComponentData<Treasury>(Colony.Ensure(em)).Coins / price));
                if (Diplomacy.Closed(em, town, Now(em))) count = 0;
                if (count <= 0) { ColonyLog.Post(em, $"A carroça não comprou {AnimalSheets.Of(w.Kind).Noun.Many} em {name}: faltou moeda ou estoque.", MessageKind.Trade); continue; }
                Pay(em, price * count);
                int females = 0;
                for (int i = 0; i < count; i++)
                {
                    Draw(em, town, w.Kind, out bool female, out byte coat);
                    if (female) females++;
                    AnimalRoad.Make(em, w.Kind, female, coat, at, new AnimalDelivery { Stage = DeliveryStage.Cart, With = cart, Slot = (byte)slot++ });
                }
                TakeFromTown(em, town, w.Kind, count);
                Trade.Dealt(em, town);
                ColonyLog.Post(em, $"Comprados em {name}: {Bought(w.Kind, females, count - females)}, {price * count} moedas. A carroça os traz.", MessageKind.Trade);
            }
            CartFetch f = em.GetComponentData<CartFetch>(cart);
            f.FedDay = (int)math.floor(Now(em) / WorldTime.DayLength);
            f.Hungry = false;
            em.SetComponentData(cart, f);
            AnimalRoad.SetPace(em, cart);
        }

        /// <summary>A carroça deixou de buscar (voltou, ou nem saiu).</summary>
        public static void Forget(EntityManager em, Entity cart)
        {
            if (em.HasComponent<CartFetch>(cart)) em.RemoveComponent<CartFetch>(cart);
            if (em.HasBuffer<CartWish>(cart)) em.RemoveComponent<CartWish>(cart);
        }
    }
}
