using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// O desgaste na estrada (EXTRA-8): somado ao avançar, do buffer que já guarda o tempo de cada passo
    /// (CartPace); a conta antes de partir; a quebra no ponto exato, o remendo do condutor, a espera; o
    /// Engenheiro que conserta no lugar e a outra carroça que busca a carga.
    /// </summary>
    public partial class TravelSystem
    {
        /// <summary>Medidas: os milissegundos que o desgaste das carroças já custou.</summary>
        public double WearMs;
        static double Elapsed(long since) => (System.Diagnostics.Stopwatch.GetTimestamp() - since) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;

        // ------------------------------------------------------------------ a conta

        /// <summary>O desgaste de uma viagem: o desta ida até o fim, o da volta, e em que índice da rota ela quebra (−1: aguenta esta ponta).</summary>
        public struct WearTrip
        {
            public float Spend, Back;
            public int BreakAt;
            /// <summary>Blocos de rota até quebrar.</summary>
            public float BreakBlocks;
        }

        /// <summary>O desgaste acumulado (vazia) do começo da rota até um ponto dela.</summary>
        static float WornAt(DynamicBuffer<CartPace> pace, float progress)
        {
            if (pace.Length == 0) return 0f;
            int i = math.clamp((int)progress, 0, pace.Length - 1);
            return pace[i].Before + pace[i].Wear * math.saturate(progress - i);
        }

        /// <summary>O que ainda vai gastar um grupo com carroça, de onde está.</summary>
        public WearTrip WearLeft(Entity g)
        {
            EntityManager em = EntityManager;
            var trip = new WearTrip { BreakAt = -1 };
            if (!em.HasComponent<TravelCart>(g) || em.GetBuffer<TravelStep>(g).Length < 2) return trip;
            TravelCart tc = em.GetComponentData<TravelCart>(g);
            if (tc.PaceDirty || em.GetBuffer<CartPace>(g).Length != em.GetBuffer<TravelStep>(g).Length - 1) { RefreshPace(g); tc = em.GetComponentData<TravelCart>(g); }
            TravelGroup t = em.GetComponentData<TravelGroup>(g);
            DynamicBuffer<CartPace> pace = em.GetBuffer<CartPace>(g, true);
            float here = WornAt(pace, t.Progress), all = WornAt(pace, pace.Length);
            trip.Spend = (all - here) * tc.Strain;
            trip.Back = t.Homeward ? 0f : all * StrainBack(g, tc, t.Errand);
            float left = 100f - em.GetComponentData<Cart>(tc.Cart).Worn;
            if (trip.Spend < left || tc.Strain <= 0f) return trip;
            float stop = here + left / tc.Strain;
            for (int i = (int)t.Progress; i < pace.Length; i++)
                if (pace[i].Before + pace[i].Wear >= stop)
                {
                    trip.BreakAt = i;
                    break;
                }
            DynamicBuffer<TravelStep> route = em.GetBuffer<TravelStep>(g, true);
            for (int i = (int)t.Progress; i < trip.BreakAt; i++) trip.BreakBlocks += math.distance((float2)route[i].Cell.xz, (float2)route[i + 1].Cell.xz);
            return trip;
        }

        /// <summary>Quanto a volta força: vazia, ou com o que o posto manda e o que se foi buscar. Quem não volta por ela, nada.</summary>
        float StrainBack(Entity g, in TravelCart tc, TravelErrand errand)
        {
            EntityManager em = EntityManager;
            if (em.HasComponent<LoadFetch>(g))
            {
                Entity broken = em.GetComponentData<LoadFetch>(g).Broken;
                return CartCare.Strain(em, tc.Cart, em.Exists(broken) ? Ambushes.Piles(em, broken) : 0);
            }
            if (tc.Owner != Entity.Null && em.Exists(tc.Owner) && em.HasComponent<Outpost>(tc.Owner))
            {
                Outpost p = em.GetComponentData<Outpost>(tc.Owner);
                if (p.CartAt == CartEnd.Village) return 0f; // já é a volta
                return CartCare.Strain(em, tc.Cart, p.Phase == OutpostPhase.Founded ? Outposts.Stacks(OutpostSystem.BringBack(em, tc.Owner)) : 0);
            }
            return errand is TravelErrand.Deliver or TravelErrand.Works or TravelErrand.Tribute or TravelErrand.Salvage ? CartCare.Strain(em, tc.Cart, 0) : 0f;
        }

        /// <summary>O desgaste de uma rota, vazia, pelo terreno de agora.</summary>
        public float EmptyWear(List<int3> route)
        {
            if (!CanPlan || route.Count < 2) return 0f;
            EntityManager.CompleteAllTrackedJobs();
            CartSurface surface = Surface();
            float wear = 0f;
            int last = route.Count - 1;
            for (int i = 0; i < last; i++) wear += StepWear(ref surface, route[math.max(i - 1, 0)], route[i], route[i + 1], route[math.min(i + 2, last)]);
            return wear;
        }

        static float StepWear(ref CartSurface surface, int3 before, int3 a, int3 b, int3 after)
        {
            int kind = surface.CartStep(a, b);
            if (kind == CartSurface.CartNone) kind = CartSurface.CartLevel;
            return CartWear.Step(kind, surface.BlockOf(b - new int3(0, 1, 0)), Travel.StepLength(before, a, b, after));
        }

        /// <summary>
        /// A rota achada, antes de a carroça partir: a ida com a carga de agora e a volta. Passa do que resta, e
        /// ninguém mandou ir assim mesmo: não parte. A conta fica na carroça (Cart.Need) para a tela e para a linha.
        /// </summary>
        bool TooWorn(Entity g, in TravelGroup t, out string why)
        {
            EntityManager em = EntityManager;
            why = null;
            TravelCart tc = em.GetComponentData<TravelCart>(g);
            Cart c = em.GetComponentData<Cart>(tc.Cart);
            float empty = EmptyWear(_plan);
            c.Need = empty * (CartCare.Strain(em, tc.Cart) + StrainBack(g, tc, t.Errand));
            float state = CartCare.State(c);
            bool stays = state < c.Need && !c.Anyway;
            if (stays)
            {
                why = c.Need >= 100f && c.Worn < 1f ? "a viagem gasta mais do que ela aguenta" : CartCare.EngineerAt(em, Settlements.Village(em)) ? "precisa de conserto" : "precisa de conserto, e a vila está sem Engenheiro";
                c.Hold = CartHold.NeedsMending;
                c.Why = Travel.Label64(why);
            }
            else
            {
                c.Anyway = false;
                if (c.Hold == CartHold.NeedsMending) c.Hold = CartHold.None;
            }
            em.SetComponentData(tc.Cart, c);
            return stays;
        }

        // ------------------------------------------------------------------ andando

        /// <summary>A carga muda na estrada (comem dela, os orcs levam): uma vez por segundo, quanto ela força.</summary>
        void Restrain(Entity g)
        {
            TravelCart tc = EntityManager.GetComponentData<TravelCart>(g);
            if (!EntityManager.Exists(tc.Cart) || !EntityManager.HasComponent<Cart>(tc.Cart)) return;
            tc.Strain = CartCare.Strain(EntityManager, tc.Cart);
            EntityManager.SetComponentData(g, tc);
        }

        /// <summary>O desgaste do pedaço andado agora. Chegando a 0, o avanço acaba no ponto em que quebra.</summary>
        float WearOn(Entity g, in TravelCart tc, float from, float to)
        {
            EntityManager em = EntityManager;
            DynamicBuffer<CartPace> pace = em.GetBuffer<CartPace>(g, true);
            float a = WornAt(pace, from), b = WornAt(pace, to);
            Cart c = em.GetComponentData<Cart>(tc.Cart);
            float worn = (b - a) * tc.Strain;
            if (c.Worn + worn < 100f)
            {
                c.Worn += worn;
                em.SetComponentData(tc.Cart, c);
                return to;
            }
            float stop = a + (100f - c.Worn) / math.max(1e-6f, tc.Strain);
            int i = (int)from;
            while (i < pace.Length - 1 && pace[i].Before + pace[i].Wear < stop) i++;
            float at = math.clamp(pace[i].Wear > 1e-9f ? i + (stop - pace[i].Before) / pace[i].Wear : i, from, to);
            c.Worn = 100f;
            em.SetComponentData(tc.Cart, c);
            return at;
        }

        /// <summary>
        /// Uma vez por quadro, para o grupo de uma carroça: avisa a frágil, quebra a que chegou a 0, e cuida da
        /// quebrada (o remendo, a espera, largar). Verdadeiro: ela está parada aqui.
        /// </summary>
        bool BrokenDown(Entity g, ref TravelGroup t, float dt, double now, in VoxelWorldConfig config)
        {
            EntityManager em = EntityManager;
            TravelCart tc = em.GetComponentData<TravelCart>(g);
            if (!em.Exists(tc.Cart) || !em.HasComponent<Cart>(tc.Cart)) return false;
            Cart c = em.GetComponentData<Cart>(tc.Cart);
            if (!c.Broken)
            {
                if (c.Worn >= 100f) { Break(g, ref t, tc, ref c, now); return true; }
                if (!c.FragileTold && CartCare.Fragile(c) && !c.Patched)
                {
                    c.FragileTold = true;
                    em.SetComponentData(tc.Cart, c);
                    ColonyLog.PostQuiet(em, $"{Capital(CartCare.NameOf(em, tc.Cart))} está frágil e anda devagar.", MessageKind.Danger, c.Cell);
                }
                return false;
            }
            t.State = TravelState.Stopped;
            if (t.Recalled)
            {
                t.Recalled = false;
                Strand(g, ref t, config, now);
                return true;
            }
            int standing = 0;
            foreach (TravelMember m in em.GetBuffer<TravelMember>(g))
                if (m.Stage == TravelStage.OnRoad && !em.HasComponent<KnockedOut>(m.Member)) standing++;
            if (standing == 0) return true;
            if (!c.Patched)
            {
                if (t.Asleep || now < t.MealUntil) return true;
                tc.Patch += dt;
                em.SetComponentData(g, tc);
                if (tc.Patch < CartWear.PatchSeconds) return true;
                Patch(g, ref t, tc, c, config);
                return true;
            }
            // Quebrou já dentro de um assentamento: ninguém espera na estrada, o Engenheiro do lugar cuida dela.
            if ((int)now != (int)(now - dt) && CartCare.PlaceOf(em, tc.Cart) != Entity.Null) { Strand(g, ref t, config, now); return true; }
            // Quem vai consertar ou buscar a carga já está a caminho: esperam por ele.
            if (now - c.BrokenSince < CartWear.StrandedDays * WorldTime.DayLength || CartCare.HelpOnTheWay(em, tc.Cart) != Entity.Null) return true;
            Strand(g, ref t, config, now);
            return true;
        }

        static string Capital(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);

        void Break(Entity g, ref TravelGroup t, TravelCart tc, ref Cart c, double now)
        {
            EntityManager em = EntityManager;
            // No vau, ela volta à última célula seca.
            DynamicBuffer<TravelStep> route = em.GetBuffer<TravelStep>(g);
            DynamicBuffer<CartPace> pace = em.GetBuffer<CartPace>(g);
            int i = math.clamp((int)t.Progress, 0, route.Length - 1), dry = i;
            while (dry > 0 && dry <= pace.Length && pace[dry - 1].Kind == CartSurface.CartFord) dry--;
            if (dry != i) { t.Progress = dry; i = dry; }
            c.Broken = true;
            c.BrokenSince = now;
            c.Cell = route[i].Cell;
            c.SeenPiles = Ambushes.Piles(em, tc.Cart);
            c.Hold = CartHold.Broken;
            c.Why = Travel.Label64("quebrada");
            em.SetComponentData(tc.Cart, c);
            tc.Patch = 0f;
            tc.Opening = false;
            em.SetComponentData(g, tc);
            t.State = TravelState.Stopped;
            string who = tc.Driver != Entity.Null && em.Exists(tc.Driver) && em.HasComponent<Villager>(tc.Driver) ? em.GetComponentData<Villager>(tc.Driver).Name.ToString() : null;
            ColonyLog.Post(em, who != null ? $"A carroça de {who} quebrou." : $"{Capital(CartCare.NameOf(em, tc.Cart))} quebrou.", MessageKind.Danger, c.Cell, tc.Driver);
        }

        /// <summary>O remendo: as 2 toras de reserva, e ela volta a 15. Segue para a ponta mais perto e lá espera o Engenheiro.</summary>
        void Patch(Entity g, ref TravelGroup t, TravelCart tc, Cart c, in VoxelWorldConfig config)
        {
            EntityManager em = EntityManager;
            c.Broken = false;
            c.Patched = true;
            c.Worn = 100f - CartWear.PatchTo;
            c.Hold = CartHold.None;
            c.Why = default;
            em.SetComponentData(tc.Cart, c);
            tc.Patch = 0f;
            em.SetComponentData(g, tc);
            ColonyLog.PostQuiet(em, $"{Capital(CartCare.NameOf(em, tc.Cart))} foi remendada e segue devagar até a ponta mais perto.", MessageKind.Work, c.Cell);
            int last = em.GetBuffer<TravelStep>(g).Length - 1;
            if (!t.Homeward && t.Progress < last - t.Progress) TurnBack(g, ref t, "a vila", config);
        }

        /// <summary>Largam a quebrada: o condutor e a escolta voltam a pé, o boi com eles; ela fica com a carga.</summary>
        void Strand(Entity g, ref TravelGroup t, in VoxelWorldConfig config, double now)
        {
            EntityManager em = EntityManager;
            TravelCart tc = em.GetComponentData<TravelCart>(g);
            Cart c = em.GetComponentData<Cart>(tc.Cart);
            c.SeenPiles = Ambushes.Piles(em, tc.Cart);
            em.SetComponentData(tc.Cart, c);
            if (t.Errand == TravelErrand.Works)
            {
                // A obra é de outra frente; a carroça fica livre, com o material.
                RoadWorks.CalledBack(em, g, false, now);
                if (em.HasBuffer<CrewJob>(g)) em.RemoveComponent<CrewJob>(g);
                Carts.Release(em, tc.Cart);
            }
            if (em.HasComponent<LoadFetch>(g)) em.RemoveComponent<LoadFetch>(g);
            em.SetComponentData(g, t);
            LeaveCart(g); // muda o passo do grupo para o de quem anda
            t = em.GetComponentData<TravelGroup>(g);
            t.Errand = TravelErrand.None;
            if (!t.Homeward) TurnBack(g, ref t, "a vila", config);
            else t.Arrive = ArriveIndex(em.GetBuffer<TravelStep>(g), t, config, g);
            Travel.ByGame(em, g, home: true);
            ColonyLog.Post(em, $"{Capital(CartCare.NameOf(em, tc.Cart))} ficou na estrada com {c.SeenPiles} {(c.SeenPiles == 1 ? "pilha" : "pilhas")}. Quem estava com ela volta a pé.", MessageKind.Villager, c.Cell);
        }

        // ------------------------------------------------------------------ o Engenheiro na estrada

        /// <summary>No lugar da quebrada: conserta até FieldTo e volta. Quem esperava segue viagem; sem ninguém, ele a conduz.</summary>
        bool MendThere(Entity g, ref TravelGroup t, float dt, double now, in VoxelWorldConfig config)
        {
            if (t.Errand != TravelErrand.Mend || t.Homeward) return false;
            EntityManager em = EntityManager;
            FieldMend f = em.HasComponent<FieldMend>(g) ? em.GetComponentData<FieldMend>(g) : default;
            if (f.Cart == Entity.Null || !em.Exists(f.Cart) || !em.HasComponent<Cart>(f.Cart) || !em.GetComponentData<Cart>(f.Cart).Broken)
            {
                TurnHome(g, ref t, "a vila", config); // alguém já resolveu
                return true;
            }
            Entity engineer = Entity.Null;
            foreach (TravelMember m in em.GetBuffer<TravelMember>(g))
                if (em.HasComponent<Villager>(m.Member) && !em.HasComponent<KnockedOut>(m.Member) && em.GetComponentData<Villager>(m.Member).Profession == Profession.Engineer) engineer = m.Member;
            if (engineer == Entity.Null) { TurnHome(g, ref t, "a vila", config); return true; }
            if (t.Asleep || now < t.MealUntil) return true;
            t.State = TravelState.Stopped;
            f.Work += dt / (CartWear.FieldSeconds * CartCare.Hand(EngineerRules.Rank(em.GetComponentData<Villager>(engineer).Experience)));
            if (f.Work < 1f) { em.SetComponentData(g, f); return true; }
            Entity cart = f.Cart;
            em.RemoveComponent<FieldMend>(g); // as toras e a barra ficaram nela
            CartCare.Mended(em, cart, CartWear.FieldTo);
            World.GetExistingSystemManaged<VillagerSystem>()?.Learned(engineer, EngineerRules.MendExperience);
            Cart c = em.GetComponentData<Cart>(cart);
            ColonyLog.Post(em, $"{em.GetComponentData<Villager>(engineer).Name} consertou a carroça na estrada.", MessageKind.Work, c.Cell, engineer);
            if (c.Group != Entity.Null && em.Exists(c.Group)) { TurnHome(g, ref t, "a vila", config); return true; }
            // Ninguém com ela: o Engenheiro a leva. A de uma entrega ou de uma linha segue para onde ia.
            Entity owner = c.Owner;
            em.SetComponentData(g, t);
            Dissolve(g);
            var crew = new List<Entity> { engineer };
            if (owner != Entity.Null && em.Exists(owner) && em.HasComponent<Town>(owner))
            {
                Town town = em.GetComponentData<Town>(owner);
                Carts.Go(em, cart, Trade.TownGate(em, town), crew, owner, TravelErrand.Deliver, town.Name.ToString(), out _, out _);
            }
            else if (owner != Entity.Null && em.Exists(owner) && em.HasComponent<Outpost>(owner))
            {
                Outpost p = em.GetComponentData<Outpost>(owner);
                Carts.Go(em, cart, p.CartAt == CartEnd.Post ? p.Site : p.Gate, crew, owner, TravelErrand.None, Outposts.Name(em, owner), out _, out _);
            }
            else Carts.Go(em, cart, Carts.ParkingSpot(em), crew, Entity.Null, TravelErrand.Salvage, "a vila", out _, out _);
            return true;
        }

        /// <summary>As peças do conserto que não foi feito ficam no chão, onde o grupo acabou.</summary>
        void DropRepair(Entity g, bool setOff)
        {
            EntityManager em = EntityManager;
            if (!em.HasComponent<FieldMend>(g)) return;
            FieldMend f = em.GetComponentData<FieldMend>(g);
            if (f.Logs + f.Iron == 0) return;
            int3 at = default;
            foreach (TravelMember m in em.GetBuffer<TravelMember>(g))
                if (em.Exists(m.Member) && em.HasComponent<VillagerBody>(m.Member)) { at = em.GetComponentData<VillagerBody>(m.Member).Feet; break; }
            DynamicBuffer<TravelStep> route = em.GetBuffer<TravelStep>(g);
            if (setOff && route.Length > 0) at = route[math.clamp((int)em.GetComponentData<TravelGroup>(g).Progress, 0, route.Length - 1)].Cell;
            if (at.Equals(default)) return;
            if (f.Logs > 0) StockpileOps.Drop(em, Item.Log, f.Logs, at);
            if (f.Iron > 0) StockpileOps.Drop(em, Item.IronBar, f.Iron, at);
        }

        // ------------------------------------------------------------------ a outra carroça

        /// <summary>
        /// Junto da quebrada: as pilhas passam uma a uma e a carroça que veio segue com elas: a entrega para a
        /// vila vizinha, a linha para o posto; o resto, para casa. Quem esperava com a quebrada volta a pé.
        /// </summary>
        bool SalvageThere(Entity g, ref TravelGroup t, float dt, double now, in VoxelWorldConfig config)
        {
            EntityManager em = EntityManager;
            if (!em.HasComponent<LoadFetch>(g)) return false; // só traz a carroça para casa: a chegada comum
            LoadFetch f = em.GetComponentData<LoadFetch>(g);
            TravelCart tc = em.GetComponentData<TravelCart>(g);
            if (!em.Exists(f.Broken) || !em.HasComponent<Cart>(f.Broken) || !em.GetComponentData<Cart>(f.Broken).Broken)
            {
                em.RemoveComponent<LoadFetch>(g);
                TurnHome(g, ref t, "a vila", config);
                return true;
            }
            if (t.Asleep || now < t.MealUntil) return true;
            t.State = TravelState.Stopped;
            Cart broken = em.GetComponentData<Cart>(f.Broken);
            Entity owner = broken.Owner != Entity.Null && em.Exists(broken.Owner) ? broken.Owner : Entity.Null;
            bool line = owner != Entity.Null && em.HasBuffer<OutpostCargo>(owner);
            int room = Carts.Capacity(em, tc.Cart), piles = Ambushes.Piles(em, f.Broken);
            bool more = line ? f.Moved < math.min(room, piles) : piles > 0 && Ambushes.Piles(em, tc.Cart) < room;
            if (more)
            {
                f.Work += dt;
                if (f.Work >= CartWear.MovePileSeconds)
                {
                    f.Work = 0f;
                    f.Moved++;
                    if (!line) MovePile(f.Broken, tc.Cart);
                }
                em.SetComponentData(g, f);
                return true;
            }
            em.RemoveComponent<LoadFetch>(g);
            Cart mine = em.GetComponentData<Cart>(tc.Cart);
            if (line)
            {
                // A carga da linha é do posto: a que não coube fica na quebrada, e a linha passa a ser desta carroça.
                DynamicBuffer<OutpostCargo> goods = em.GetBuffer<OutpostCargo>(owner);
                int over = piles - room;
                for (int i = goods.Length - 1; i >= 0 && over > 0; i--)
                {
                    goods = em.GetBuffer<OutpostCargo>(owner);
                    OutpostCargo o = goods[i];
                    int stacks = math.min(over, Outposts.Stacks(o.Count)), n = math.min(o.Count, stacks * OutpostRules.StackSize);
                    o.Count -= n;
                    if (o.Count <= 0) goods.RemoveAt(i); else goods[i] = o;
                    em.GetBuffer<CartLoad>(f.Broken).Add(new CartLoad { Item = o.Item, Count = n });
                    over -= stacks;
                }
                Outpost p = em.GetComponentData<Outpost>(owner);
                p.Cart = tc.Cart;
                em.SetComponentData(owner, p);
                t.Errand = TravelErrand.None;
                t.To = p.CartAt == CartEnd.Post ? p.Site : p.Gate;
                t.Destination = Travel.Label(Outposts.Name(em, owner));
            }
            else if (owner != Entity.Null && em.HasComponent<Town>(owner))
            {
                Town town = em.GetComponentData<Town>(owner);
                t.Errand = TravelErrand.Deliver;
                t.To = Trade.TownGate(em, town);
                t.Destination = Travel.Label(town.Name.ToString());
            }
            else owner = Entity.Null;
            mine.Owner = tc.Owner = owner;
            em.SetComponentData(tc.Cart, mine);
            broken = em.GetComponentData<Cart>(f.Broken);
            broken.Owner = Entity.Null;
            broken.SeenPiles = Ambushes.Piles(em, f.Broken);
            em.SetComponentData(f.Broken, broken);
            tc.PaceDirty = true;
            em.SetComponentData(g, tc);
            CartCare.Abandon(em, f.Broken);
            ColonyLog.Post(em, "A outra carroça pegou a carga da quebrada e segue viagem.", MessageKind.Work, broken.Cell);
            if (owner == Entity.Null) { TurnHome(g, ref t, "a vila", config); return true; }
            Ground(t.To, out int3 to);
            t.To = to;
            t.Replanning = true;
            int tail = Tail(g, t);
            Schedule(g, em.GetBuffer<TravelStep>(g)[tail].Cell, t.To, t.Faction, tail);
            if (PlanAtOnce) Finish(g, ref t, now);
            return true;
        }

        void MovePile(Entity from, Entity to)
        {
            EntityManager em = EntityManager;
            DynamicBuffer<CartLoad> load = em.GetBuffer<CartLoad>(from);
            int most = -1;
            for (int i = 0; i < load.Length; i++) if (load[i].Count > 0 && (most < 0 || load[i].Count > load[most].Count)) most = i;
            if (most < 0) return;
            Item item = load[most].Item;
            int n = Carts.Take(em, from, item, math.min(load[most].Count, OutpostRules.StackSize), to);
            Carts.Put(em, to, item, n);
        }
    }
}
