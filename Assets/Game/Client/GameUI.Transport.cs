using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// Carroças e caminhos (telas escolhidas em 20/12):
    /// Carroça B, a aba Transporte da Cidade (uma linha por carroça e a linha dos caminhos);
    /// Carroça A, a ficha da carroça; Caminho A, a marca de "falta ponte/rampa" com o custo e
    /// Construir; Frente de obra A, a ficha da obra de caminho.
    /// </summary>
    public partial class GameUI
    {
        Entity _cartSheet, _barrierSheet, _workSheet;

        public void OpenCart(Entity cart) { _cartSheet = cart; OpenWindow("carroca"); }
        public void OpenBarrier(Entity barrier) { _barrierSheet = barrier; OpenWindow("caminho"); }
        public void OpenRoadWork(Entity work) { _workSheet = work; OpenWindow("frente"); }

        /// <summary>Um trecho da rota de uma carroça, no passo dele.</summary>
        struct Stretch
        {
            public string Name;
            public Color Color;
            public float Speed;
            public int Steps;
        }

        static readonly Color RoadColor = Cozy.Hex(0xE2B45A), TrailColor = Cozy.Hex(0xC9B99C), FieldColor = Cozy.Hex(0x7BA05B),
            SlopeColor = Cozy.Hex(0x5A7A44), FordColor = Cozy.Hex(0x5E8FA8);

        /// <summary>Os trechos de velocidade da rota de um grupo com carroça (vazio sem rota).</summary>
        static List<Stretch> Stretches(EntityManager em, Entity group)
        {
            var list = new List<Stretch>();
            if (group == Entity.Null || !em.Exists(group) || !em.HasBuffer<CartPace>(group)) return list;
            foreach (CartPace p in em.GetBuffer<CartPace>(group, true))
            {
                Stretch s = p.Kind switch
                {
                    3 => new Stretch { Name = "vau", Color = FordColor, Speed = CartRules.FordSpeed },
                    2 or 4 => new Stretch { Name = "ladeira", Color = SlopeColor, Speed = CartRules.SlopeSpeed },
                    _ => (p.Seconds > 0f ? 1f / p.Seconds : CartRules.RoadSpeed) >= CartRules.RoadSpeed - 0.1f
                        ? new Stretch { Name = "estrada", Color = RoadColor, Speed = CartRules.RoadSpeed }
                        : (1f / p.Seconds) >= CartRules.TrailSpeed - 0.1f
                            ? new Stretch { Name = "trilha", Color = TrailColor, Speed = CartRules.TrailSpeed }
                            : new Stretch { Name = "campo", Color = FieldColor, Speed = CartRules.NaturalSpeed },
                };
                if (list.Count > 0 && list[list.Count - 1].Name == s.Name)
                {
                    Stretch last = list[list.Count - 1];
                    last.Steps++;
                    list[list.Count - 1] = last;
                }
                else
                {
                    s.Steps = 1;
                    list.Add(s);
                }
            }
            return list;
        }

        /// <summary>A rota como faixa: um pedaço por trecho, do tamanho dele, na cor do passo.</summary>
        static VisualElement RouteBar(List<Stretch> stretches, float height = 14f)
        {
            var bar = Cozy.Row(0);
            bar.style.height = height;
            bar.style.flexGrow = 1;
            bar.style.backgroundColor = Cozy.Fundo;
            Cozy.Border(bar, Cozy.Moldura, 2f);
            foreach (Stretch s in stretches)
            {
                var piece = new VisualElement();
                piece.style.flexGrow = s.Steps;
                piece.style.alignSelf = Align.Stretch;
                piece.style.backgroundColor = s.Color;
                piece.tooltip = $"{s.Name} · {s.Speed.ToString("0.0", PtBr)}";
                bar.Add(piece);
            }
            return bar;
        }

        /// <summary>Horas de jogo que faltam à carroça, pelo passo de cada trecho que resta.</summary>
        static float CartHoursLeft(EntityManager em, Entity cart, Entity group)
        {
            if (group == Entity.Null || !em.Exists(group) || !em.HasBuffer<CartPace>(group)) return -1f;
            TravelGroup t = em.GetComponentData<TravelGroup>(group);
            DynamicBuffer<CartPace> pace = em.GetBuffer<CartPace>(group, true);
            float seconds = 0f;
            for (int i = Mathf.Max(0, (int)t.Progress); i < pace.Length; i++) seconds += pace[i].Seconds;
            float factor = Carts.PaceFactor(em, cart);
            if (factor > 0f) seconds /= factor;
            return seconds / (WorldTime.DayLength / 24f);
        }

        static string Hours(float h) => h < 1f ? $"{Mathf.Max(1, Mathf.RoundToInt(h * 60f))} min" : $"{Mathf.RoundToInt(h)} h";

        string PlaceAt(EntityManager em, int3 cell) => Settlements.Name(em, Settlements.Of(em, VillagerBody.Centre(cell)));

        static string NameOf(EntityManager em, Entity v) =>
            v != Entity.Null && em.Exists(v) && em.HasComponent<Villager>(v) ? em.GetComponentData<Villager>(v).Name.ToString() : null;

        /// <summary>Quem conduz: o do grupo na estrada, senão o fixado.</summary>
        static Entity DriverOf(EntityManager em, Entity cart, in Cart c)
        {
            if (c.Group != Entity.Null && em.Exists(c.Group) && em.HasComponent<TravelCart>(c.Group))
            {
                Entity d = em.GetComponentData<TravelCart>(c.Group).Driver;
                if (d != Entity.Null && em.Exists(d)) return d;
            }
            return c.Driver != Entity.Null && em.Exists(c.Driver) ? c.Driver : Entity.Null;
        }

        static bool OnRoad(EntityManager em, in Cart c) => c.Group != Entity.Null && em.Exists(c.Group) && em.HasComponent<TravelGroup>(c.Group);

        static bool RouteKnown(EntityManager em, in Cart c) =>
            OnRoad(em, c) && em.HasBuffer<TravelStep>(c.Group) && Ambushes.RouteKnown(em, em.GetBuffer<TravelStep>(c.Group, true));

        /// <summary>O estado de uma carroça em poucas palavras, e se é para alarmar.</summary>
        (string text, bool alarm) CartState(EntityManager em, Entity cart, in Cart c)
        {
            if (RouteKnown(em, c)) return ("trecho conhecido", true);
            if (OnRoad(em, c))
            {
                TravelGroup t = em.GetComponentData<TravelGroup>(c.Group);
                if (t.Blocked) return ("parada: caminho cortado", true);
                float h = CartHoursLeft(em, cart, c.Group);
                return (h >= 0f ? $"na estrada · {Hours(h)}" : "na estrada", false);
            }
            if (c.Why.Length > 0) return (c.Why.ToString(), true);
            return ("parada", c.Owner == Entity.Null && DriverOf(em, cart, c) == Entity.Null);
        }

        // ------------------------------------------------------------------ Carroça B: aba Transporte

        void TransportTab()
        {
            EntityManager em = Em;
            List<Entity> carts = Carts.All(em);
            VisualElement section = Cozy.Section("Carroças", "items/wheelbarrow", extra: carts.Count.ToString());
            VisualElement list = Cozy.Inset(0f);
            if (carts.Count == 0) list.Add(Cozy.Txt("Nenhuma carroça.", 12f, Cozy.CremeSuave));
            for (int i = 0; i < carts.Count; i++)
            {
                Entity cart = carts[i];
                Cart c = em.GetComponentData<Cart>(cart);
                VisualElement line = Cozy.ListRow(i == 0, 48f);
                line.name = "cart-row";
                line.style.paddingLeft = line.style.paddingRight = 10;
                line.RegisterCallback<ClickEvent>(_ => OpenCart(cart));

                Entity driver = DriverOf(em, cart, c);
                var who = Cozy.Row(6);
                who.style.width = 150;
                who.style.flexShrink = 0;
                if (driver != Entity.Null) who.Add(Cozy.ProfessionIcon(em.GetComponentData<Villager>(driver).Profession, 20f));
                who.Add(Cozy.Txt(NameOf(em, driver) ?? "sem condutor", 13f, driver != Entity.Null ? Cozy.Creme : Cozy.CremeSuave));
                line.Add(who);

                var route = Cozy.Row(8);
                route.style.flexGrow = 1;
                route.style.flexBasis = 0;
                route.style.marginRight = 12;
                bool moving = OnRoad(em, c);
                TravelGroup t = moving ? em.GetComponentData<TravelGroup>(c.Group) : default;
                route.Add(Cozy.Txt(moving ? PlaceAt(em, t.From) : PlaceAt(em, c.Cell), 11f, Cozy.CremeSuave));
                route.Add(RouteBar(moving ? Stretches(em, c.Group) : new List<Stretch>()));
                route.Add(Cozy.Txt(moving ? t.Destination.ToString() : "—", 11f, Cozy.CremeSuave));
                line.Add(route);

                int piles = Ambushes.Piles(em, cart), room = Carts.Capacity(em, cart);
                var load = Cozy.Row(6);
                load.style.width = 120;
                load.style.flexShrink = 0;
                load.Add(Cozy.Meter(room > 0 ? piles / (float)room : 0f, RoadColor, 14f, 60f));
                load.Add(Cozy.Txt($"{piles}/{room}", 12f, Cozy.Creme));
                line.Add(load);

                VisualElement escort = Cozy.Chip($"{Ambushes.Escort(em, cart).Count} de {CartRules.EscortMost}", Cozy.ChipKind.Plain, "items/shield", Cozy.CremeSuave);
                escort.style.marginRight = 8;
                line.Add(escort);
                (string state, bool alarm) = CartState(em, cart, c);
                VisualElement chip = Cozy.Chip(state, alarm ? Cozy.ChipKind.Alarm : Cozy.ChipKind.Plain);
                chip.style.minWidth = 130;
                chip.style.marginRight = 8;
                line.Add(chip);
                Button go = Cozy.Btn("", () => GoToCart(cart), Cozy.BtnKind.Primary, "icons/olho", small: true);
                go.tooltip = "Ir até lá";
                line.Add(go);
                list.Add(line);
            }
            section.Add(list);
            Add(section);

            // A linha dos caminhos: o que falta (ponte, rampa) e as obras marcadas.
            VisualElement roads = Cozy.Section("Caminhos", "icons/estrada");
            roads.style.marginTop = 18;
            var chips = Cozy.Row(6);
            chips.style.flexWrap = Wrap.Wrap;
            int3 banner = em.GetComponentData<ColonyBanner>(Colony.Ensure(em)).Cell;
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<CartBarrier>()))
            using (var barriers = q.ToEntityArray(Allocator.Temp))
                foreach (Entity b in barriers)
                {
                    CartBarrier cb = em.GetComponentData<CartBarrier>(b);
                    Entity barrier = b;
                    Button missing = Cozy.Btn($"{(cb.Bridge ? "falta ponte" : "falta rampa")} · {CompassWord(cb.Cell.xz - banner.xz)}", () => OpenBarrier(barrier),
                        Cozy.BtnKind.Alarm, small: true);
                    missing.name = "road-missing";
                    chips.Add(missing);
                }
            foreach (Entity w in RoadWorks.All(em))
            {
                RoadWork rw = em.GetComponentData<RoadWork>(w);
                if (rw.Done) continue;
                Entity work = w;
                bool crew = rw.Crew != Entity.Null && em.Exists(rw.Crew);
                string label = crew ? $"frente de obra · {RoadWorks.Name(rw.Kind)} · {WorkDone(em, w) * 100f:0}%" : $"{RoadWorks.Name(rw.Kind)} marcada · {CompassWord(rw.A.xz - banner.xz)}";
                chips.Add(Cozy.Btn(label, () => OpenRoadWork(work), crew ? Cozy.BtnKind.Primary : Cozy.BtnKind.Secondary, small: true));
            }
            if (chips.childCount == 0) chips.Add(Cozy.Txt("Nada faltando.", 12f, Cozy.CremeSuave));
            roads.Add(chips);
            Add(roads);
        }

        void GoToCart(Entity cart)
        {
            if (!Em.Exists(cart)) return;
            Rig?.JumpTo(CartPosition(Em, cart));
        }

        /// <summary>Onde a carroça está agora (na estrada, pelo avanço do grupo).</summary>
        public static Vector3 CartPosition(EntityManager em, Entity cart)
        {
            Cart c = em.GetComponentData<Cart>(cart);
            int3 cell = c.Cell;
            if (OnRoad(em, c) && em.HasBuffer<TravelStep>(c.Group))
            {
                DynamicBuffer<TravelStep> steps = em.GetBuffer<TravelStep>(c.Group, true);
                TravelGroup t = em.GetComponentData<TravelGroup>(c.Group);
                if (steps.Length > 0) cell = steps[math.clamp((int)t.Progress, 0, steps.Length - 1)].Cell;
            }
            return VillagerBody.Centre(cell);
        }

        /// <summary>Um clique no mundo: a carroça, a marca de "falta" ou a obra de caminho ali.</summary>
        public bool OpenTransportAt(int3 cell)
        {
            EntityManager em = Em;
            foreach (Entity cart in Carts.All(em))
                if (math.distance(CartPosition(em, cart), VillagerBody.Centre(cell)) <= 2.5f) { OpenCart(cart); return true; }
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<CartBarrier>()))
            using (var barriers = q.ToEntityArray(Allocator.Temp))
                foreach (Entity b in barriers)
                    if (math.cmax(math.abs(em.GetComponentData<CartBarrier>(b).Cell - cell)) <= 2) { OpenBarrier(b); return true; }
            foreach (Entity w in RoadWorks.All(em))
            {
                RoadWork rw = em.GetComponentData<RoadWork>(w);
                if (rw.Done) continue;
                int3 lo = math.min(rw.A, rw.B) - new int3(1, 3, 1), hi = math.max(rw.A, rw.B) + new int3(1, 3, 1);
                if (math.all(cell >= lo) && math.all(cell <= hi)) { OpenRoadWork(w); return true; }
            }
            return false;
        }

        // ------------------------------------------------------------------ Carroça A: a ficha

        void CartWindow()
        {
            EntityManager em = Em;
            if (_cartSheet == Entity.Null || !em.Exists(_cartSheet) || !em.HasComponent<Cart>(_cartSheet)) { CloseWindow(); return; }
            Entity cart = _cartSheet;
            Cart c = em.GetComponentData<Cart>(cart);
            _windowTitle.text = $"Carroça {c.Id}";

            var head = Cozy.Row(8);
            Entity driver = DriverOf(em, cart, c);
            VisualElement face = new VisualElement();
            face.style.width = face.style.height = 40;
            face.style.backgroundColor = Cozy.Ceu;
            Cozy.Border(face, Cozy.Moldura, 2f);
            face.style.alignItems = Align.Center;
            face.style.justifyContent = Justify.Center;
            if (driver != Entity.Null) face.Add(Cozy.ProfessionIcon(em.GetComponentData<Villager>(driver).Profession, 28f));
            head.Add(face);
            var who = Cozy.Column();
            who.style.flexGrow = 1;
            who.Add(Cozy.Txt(NameOf(em, driver) ?? "sem condutor", 14f, Cozy.Creme));
            who.Add(Cozy.Txt("condutor", 11f, Cozy.CremeSuave));
            head.Add(who);
            if (Carts.HasOx(em, c))
            {
                VisualElement ox = Cozy.Chip("boi", Cozy.ChipKind.Honey);
                ox.tooltip = $"Com boi: {Carts.Capacity(em, cart)} pilhas a {Carts.PaceFactor(em, cart) * 100f:0}% do passo";
                head.Add(ox);
            }
            if (c.Harness) head.Add(Cozy.Chip("arreio"));
            Button swap = Cozy.Btn("Trocar", () => { NextDriver(cart); RenderWindow(); }, Cozy.BtnKind.Primary, small: true);
            swap.name = "cart-driver";
            head.Add(swap);
            Add(head);

            // A carga, pilha a pilha.
            int piles = Ambushes.Piles(em, cart), room = Carts.Capacity(em, cart);
            VisualElement cargo = Cozy.Section("Carga", "icons/pouch", extra: $"{piles} de {room}");
            cargo.style.marginTop = 14;
            var stacks = Cozy.Row(4);
            stacks.style.flexWrap = Wrap.Wrap;
            int drawn = 0;
            void Pile(Item item, int count)
            {
                for (int left = count; left > 0 && drawn < room; left -= OutpostRules.StackSize, drawn++)
                {
                    VisualElement slot = PileSlot();
                    slot.Add(Cozy.ItemIcon(item, 22f));
                    slot.tooltip = ItemCatalog.CountName(item, Mathf.Min(left, OutpostRules.StackSize));
                    stacks.Add(slot);
                }
            }
            if (c.Owner != Entity.Null && em.Exists(c.Owner) && em.HasBuffer<OutpostCargo>(c.Owner))
                foreach (OutpostCargo oc in em.GetBuffer<OutpostCargo>(c.Owner, true)) Pile(oc.Item, oc.Count);
            foreach (CartLoad l in em.GetBuffer<CartLoad>(cart, true)) Pile(l.Item, l.Count);
            for (int i = drawn; i < Mathf.Min(room, drawn + 12); i++) stacks.Add(PileSlot(empty: true));
            cargo.Add(stacks);
            Add(cargo);

            // O caminho, por trechos.
            VisualElement way = Cozy.Section("Caminho", "icons/estrada");
            way.style.marginTop = 14;
            bool moving = OnRoad(em, c);
            var ends = Cozy.Row(8);
            TravelGroup t = moving ? em.GetComponentData<TravelGroup>(c.Group) : default;
            ends.Add(Cozy.Txt(moving ? PlaceAt(em, t.From) : PlaceAt(em, c.Cell), 13f, Cozy.Creme));
            ends.Add(RouteBar(moving ? Stretches(em, c.Group) : new List<Stretch>()));
            ends.Add(Cozy.Txt(moving ? t.Destination.ToString() : "—", 13f, Cozy.Creme));
            way.Add(ends);
            if (moving)
            {
                var facts = Cozy.Row(6);
                facts.style.marginTop = 8;
                int blocks = em.GetBuffer<TravelStep>(c.Group, true).Length;
                facts.Add(Cozy.Chip($"{blocks} blocos"));
                float h = CartHoursLeft(em, cart, c.Group);
                if (h >= 0f) facts.Add(Cozy.Chip(Hours(h), Cozy.ChipKind.Plain, "icons/hourglass", Cozy.CremeSuave));
                if (RouteKnown(em, c))
                {
                    VisualElement known = Cozy.Chip("trecho conhecido", Cozy.ChipKind.Alarm);
                    known.tooltip = "A patrulha viu uma carroça aqui";
                    facts.Add(known);
                }
                way.Add(facts);
            }
            Add(way);

            // A escolta.
            List<Entity> escort = Ambushes.Escort(em, cart);
            VisualElement guard = Cozy.Section("Escolta", "items/shield", extra: $"{escort.Count} de {CartRules.EscortMost}");
            guard.style.marginTop = 14;
            var people = Cozy.Row(6);
            people.style.flexWrap = Wrap.Wrap;
            foreach (Entity e in escort)
            {
                Entity one = e;
                Button chip = Cozy.Btn(NameOf(em, e), () => { Ambushes.SetEscort(Em, cart, one, false); RenderWindow(); }, Cozy.BtnKind.Secondary, small: true);
                chip.tooltip = "Tirar da escolta";
                people.Add(chip);
            }
            if (escort.Count < CartRules.EscortMost)
            {
                Button more = Cozy.Btn("+ escolta", () => { AddEscort(cart); RenderWindow(); }, Cozy.BtnKind.Primary, small: true);
                more.name = "cart-escort";
                people.Add(more);
            }
            guard.Add(people);
            Add(guard);

            var foot = Cozy.Row(8);
            foot.style.marginTop = 14;
            foot.style.justifyContent = Justify.FlexEnd;
            foot.Add(Cozy.Btn("Seguir", () => GoToCart(cart), Cozy.BtnKind.Secondary, "icons/olho", small: true));
            Button back = Cozy.Btn("Chamar de volta", () => { Travel.Recall(Em, Em.GetComponentData<Cart>(cart).Group); RenderWindow(); }, small: true);
            back.SetEnabled(moving && !t.Homeward);
            foot.Add(back);
            Add(foot);
        }

        static VisualElement PileSlot(bool empty = false)
        {
            var slot = new VisualElement();
            slot.style.width = slot.style.height = 30;
            slot.style.alignItems = Align.Center;
            slot.style.justifyContent = Justify.Center;
            slot.style.backgroundColor = empty ? Cozy.Fundo : Cozy.Madeira;
            slot.style.opacity = empty ? 0.5f : 1f;
            Cozy.Border(slot, Cozy.Moldura, 2f);
            return slot;
        }

        /// <summary>Trocar: o próximo morador que pode conduzir passa a ser o condutor fixado.</summary>
        void NextDriver(Entity cart)
        {
            EntityManager em = Em;
            Cart c = em.GetComponentData<Cart>(cart);
            var able = new List<Entity>();
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<Villager>()))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity v in all) if (Carts.CanDrive(em, v)) able.Add(v);
            able.Sort((a, b) => em.GetComponentData<Villager>(a).Id.CompareTo(em.GetComponentData<Villager>(b).Id));
            int at = able.IndexOf(c.Driver);
            c.Driver = at + 1 < able.Count ? able[at + 1] : Entity.Null; // depois do último: o livre mais perto
            em.SetComponentData(cart, c);
        }

        /// <summary>+ escolta: o primeiro lutador que pode e ainda não escolta esta carroça.</summary>
        void AddEscort(Entity cart)
        {
            EntityManager em = Em;
            List<Entity> now = Ambushes.Escort(em, cart);
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Villager>());
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in all)
                if (!now.Contains(v) && Ambushes.CanEscort(em, v) && Ambushes.EscortOf(em, v) == Entity.Null && Ambushes.SetEscort(em, cart, v, true)) return;
        }

        // ------------------------------------------------------------------ Caminho A: falta ponte / rampa

        readonly List<PlannedVoxel> _barrierPlan = new List<PlannedVoxel>();

        /// <summary>A obra que resolve a marca: a ponte até a outra margem, ou a rampa até o topo,
        /// a mais curta das quatro direções. Falso quando nenhuma serve.</summary>
        bool PlanBarrier(in CartBarrier b, out int3 to, out int span)
        {
            to = default;
            span = 0;
            _barrierPlan.Clear();
            TravelSystem travel = World.DefaultGameObjectInjectionWorld?.GetExistingSystemManaged<TravelSystem>();
            if (travel == null) return false;
            var cells = new List<PlannedVoxel>();
            int best = int.MaxValue;
            int3 a = b.Cell;
            for (int d = 0; d < 4; d++)
            {
                int3 dir = d == 0 ? new int3(1, 0, 0) : d == 1 ? new int3(-1, 0, 0) : d == 2 ? new int3(0, 0, 1) : new int3(0, 0, -1);
                if (b.Bridge)
                {
                    for (int k = 2; k <= CartRules.BridgeSpan + 1 && k < best; k++)
                        for (int dy = -CartRules.BridgeLevels; dy <= CartRules.BridgeLevels; dy++)
                        {
                            int3 c = a + dir * k + new int3(0, dy, 0);
                            int ahead = travel.CartStepAt(c, c + dir);
                            if (ahead == 0 || ahead == 3) continue; // a outra margem: chão seco que segue
                            if (!travel.PlanBridge(a, c, cells, out _)) continue;
                            best = k;
                            to = c;
                            span = k - 1;
                            _barrierPlan.Clear();
                            _barrierPlan.AddRange(cells);
                            break;
                        }
                }
                else
                {
                    for (int dy = 2; dy <= TravelRules.MostLadder; dy++)
                        foreach (int sign in new[] { 1, -1 })
                        {
                            int3 c = a + dir + new int3(0, dy * sign, 0);
                            int ahead = travel.CartStepAt(c, c + dir);
                            if (ahead == 0) continue;
                            if (!travel.PlanRamp(a, c, cells, out _) || dy >= best) continue;
                            best = dy;
                            to = c;
                            span = dy;
                            _barrierPlan.Clear();
                            _barrierPlan.AddRange(cells);
                        }
                }
            }
            return _barrierPlan.Count > 0;
        }

        void BarrierWindow()
        {
            EntityManager em = Em;
            if (_barrierSheet == Entity.Null || !em.Exists(_barrierSheet) || !em.HasComponent<CartBarrier>(_barrierSheet)) { CloseWindow(); return; }
            CartBarrier b = em.GetComponentData<CartBarrier>(_barrierSheet);
            _windowTitle.text = b.Bridge ? "Falta ponte" : "Falta rampa";
            bool ok = PlanBarrier(b, out int3 to, out int span);
            var head = Cozy.Row(6);
            head.Add(Cozy.Icon("icons/estrada", Cozy.AlarmeVivo, 20f));
            head.Add(Cozy.Txt(b.Bridge ? "Falta ponte" : "Falta rampa", 14f, Cozy.Creme));
            if (ok) head.Add(Cozy.Chip(b.Bridge ? $"vão de {span}" : $"desnível de {span}"));
            Add(head);
            var cost = Cozy.Row(8);
            cost.style.marginTop = 8;
            if (ok)
            {
                PlanCost bill = RoadWorks.Cost(_barrierPlan);
                ColonyStock stock = Colony.Stock(em);
                foreach (var l in bill.Lines) cost.Add(Cozy.Ingredient(l.Item, l.Need, stock.Get(l.Item)));
            }
            cost.Add(Cozy.Grow());
            Entity barrier = _barrierSheet;
            Button build = Cozy.Btn("Construir", () => BuildBarrier(barrier), Cozy.BtnKind.Primary, "icons/hammer", small: true);
            build.name = "barrier-build";
            build.SetEnabled(ok);
            cost.Add(build);
            Add(cost);
        }

        /// <summary>Construir: marca a obra que resolve a marca e abre a ficha dela.</summary>
        public bool BuildBarrier(Entity barrier)
        {
            if (!Em.Exists(barrier) || !Em.HasComponent<CartBarrier>(barrier)) return false;
            CartBarrier now = Em.GetComponentData<CartBarrier>(barrier);
            TravelSystem travel = World.DefaultGameObjectInjectionWorld?.GetExistingSystemManaged<TravelSystem>();
            if (travel == null || !PlanBarrier(now, out int3 end, out _)) return false;
            ToolController.Instance?.History.Begin(Em);
            bool marked = RoadWorks.Mark(Em, now.Bridge ? RoadWorkKind.Bridge : RoadWorkKind.Ramp, now.Cell, end, _barrierPlan, travel.StandNear(now.Cell), out Entity work, out _);
            ToolController.Instance?.History.End(Em);
            Sounds.Ui(marked ? "confirm" : "error", 0.45f);
            if (marked) OpenRoadWork(work);
            return marked;
        }

        // ------------------------------------------------------------------ Frente de obra A

        static float WorkDone(EntityManager em, Entity work)
        {
            DynamicBuffer<RoadWorkCell> cells = em.GetBuffer<RoadWorkCell>(work, true);
            int done = 0;
            foreach (RoadWorkCell c in cells) if (c.Done) done++;
            return cells.Length > 0 ? done / (float)cells.Length : 1f;
        }

        void RoadWorkWindow()
        {
            EntityManager em = Em;
            if (_workSheet == Entity.Null || !em.Exists(_workSheet) || !em.HasComponent<RoadWork>(_workSheet)) { CloseWindow(); return; }
            Entity work = _workSheet;
            RoadWork w = em.GetComponentData<RoadWork>(work);
            bool crew = w.Crew != Entity.Null && em.Exists(w.Crew);
            _windowTitle.text = (crew ? "Frente de obra · " : "Obra marcada · ") + RoadWorks.Name(w.Kind);

            float done = WorkDone(em, work);
            int left = 0;
            foreach (RoadWorkCell c in em.GetBuffer<RoadWorkCell>(work, true)) if (!c.Done) left++;
            var members = new List<Entity>();
            Entity cart = Entity.Null;
            if (crew)
            {
                foreach (TravelMember m in em.GetBuffer<TravelMember>(w.Crew, true)) if (em.Exists(m.Member)) members.Add(m.Member);
                if (em.HasComponent<TravelCart>(w.Crew)) cart = em.GetComponentData<TravelCart>(w.Crew).Cart;
            }
            var progress = Cozy.Row(10);
            progress.Add(Cozy.Icon("icons/hammer", Cozy.Mel, 20f));
            VisualElement bar = Cozy.Meter(done, Cozy.Mel, 14f);
            bar.style.flexGrow = 1;
            progress.Add(bar);
            progress.Add(Cozy.Txt($"{done * 100f:0}%", 13f, Cozy.Creme));
            if (members.Count > 0)
            {
                float hours = left * CartRules.CrewSecondsPerBlock / members.Count / (WorldTime.DayLength / 24f);
                progress.Add(Cozy.Chip(Hours(hours), Cozy.ChipKind.Plain, "icons/hourglass", Cozy.CremeSuave));
            }
            Add(progress);

            var people = Cozy.Row(6);
            people.style.marginTop = 12;
            people.style.flexWrap = Wrap.Wrap;
            foreach (Entity m in members)
                if (em.HasComponent<Villager>(m)) people.Add(Cozy.Chip(NameOf(em, m), Cozy.ChipKind.Plain));
            if (members.Count == 0) people.Add(Cozy.Chip("esperando a frente", Cozy.ChipKind.Plain));
            Add(people);

            // O material: o que vai na carroça da frente contra o que ainda falta; a comida dela.
            var stuff = Cozy.Row(8);
            stuff.style.marginTop = 12;
            stuff.style.flexWrap = Wrap.Wrap;
            ColonyStock stock = Colony.Stock(em);
            foreach (var need in RoadWorks.Needs(em, work))
            {
                int have = cart != Entity.Null ? Carts.Count(em, cart, need.Key) : stock.Get(need.Key);
                stuff.Add(Cozy.Ingredient(need.Key, need.Value, have));
            }
            if (cart != Entity.Null)
            {
                int food = 0;
                foreach (CartLoad l in em.GetBuffer<CartLoad>(cart, true)) if (ItemCatalog.IsFood(l.Item)) food += l.Count;
                VisualElement meal = Cozy.Ingredient(Item.Bread, food, food);
                meal.tooltip = "Comida na carroça";
                stuff.Add(meal);
            }
            Add(stuff);

            var foot = Cozy.Row(8);
            foot.style.marginTop = 14;
            foot.style.justifyContent = Justify.FlexEnd;
            foot.Add(Cozy.Btn("Seguir", () => Rig?.JumpTo(VillagerBody.Centre(Em.GetComponentData<RoadWork>(work).Stand)), Cozy.BtnKind.Secondary, "icons/olho", small: true));
            Button stop = Cozy.Btn("Parar a obra", () =>
            {
                RoadWork now = Em.GetComponentData<RoadWork>(work);
                if (now.Crew != Entity.Null && Em.Exists(now.Crew)) Travel.Recall(Em, now.Crew);
                else RoadWorks.Cancel(Em, work);
                Sounds.Ui("click", 0.4f);
                RenderWindow();
            }, Cozy.BtnKind.Alarm, small: true);
            stop.name = "work-stop";
            foot.Add(stop);
            Add(foot);
        }
    }
}
