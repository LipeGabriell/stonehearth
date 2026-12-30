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
    /// H2-1: the outposts' windows, as chosen on the mockups (specs/mockups): "Postos" (version B:
    /// a card per post, the chosen one's residents, supply rules and cart below) and "Fundar
    /// posto" (version A: who goes and the cart's load side by side, the marker in the world
    /// beside the window with what it meets).
    /// </summary>
    public partial class GameUI
    {
        Entity _outpostSelected;
        string _outpostNotice;
        bool _outpostSending, _outpostKeepEdit, _outpostNoBringEdit, _outpostAbandonAsked;
        /// <summary>H2-4: o grupo de retomada fica morando no posto.</summary>
        bool _outpostStay;

        // ------------------------------------------------------------------ the town window's entry

        // ------------------------------------------------------------------ Postos (B)

        /// <summary>Why no post can be founded now (null: one can).</summary>
        string FoundBlocked(EntityManager em)
        {
            if (!em.HasComponent<ColonyBanner>(Colony.Ensure(em))) return "Finque o estandarte antes.";
            if (Outposts.StandingCount(em) >= TownPaths.MostOutposts(em)) return $"Limite de {TownPaths.MostOutposts(em)} postos.";
            return null;
        }

        void OutpostsWindow()
        {
            EntityManager em = Em;
            _windowTitle.text = "Postos";
            WindowIcon("icons/flag");
            List<Entity> posts = Outposts.All(em);
            posts.RemoveAll(e => em.GetComponentData<Outpost>(e).CartRetired && em.GetComponentData<Outpost>(e).Phase != OutpostPhase.Ruin);

            Label count = Cozy.Count(Outposts.StandingCount(em), honey: false);
            count.text = $"{Outposts.StandingCount(em)}/{TownPaths.MostOutposts(em)}";
            count.tooltip = $"Limite de {TownPaths.MostOutposts(em)} postos";
            _windowExtra.Add(count);
            _windowExtra.Add(Cozy.Space(12));
            string blocked = FoundBlocked(em);
            Button found = Cozy.Btn("Fundar posto", StartFounding, Cozy.BtnKind.Primary, "icons/flag");
            found.SetEnabled(blocked == null);
            if (blocked != null) { found.style.opacity = 0.5f; found.tooltip = blocked; }
            _windowExtra.Add(found);

            if (_outpostNotice != null) Add(Cozy.Chip(_outpostNotice, Cozy.ChipKind.Bad));
            if (posts.Count == 0)
            {
                Add(Cozy.Txt("Nenhum posto. Mapeie uma região com o cartógrafo e funde o primeiro.", 13f, Cozy.CremeSuave, wrap: true));
                return;
            }
            if (!posts.Contains(_outpostSelected)) _outpostSelected = posts[0];

            var cards = Cozy.Row(12);
            cards.style.marginBottom = 14;
            foreach (Entity e in posts) cards.Add(OutpostCard(e));
            Add(cards);

            Entity post = _outpostSelected;
            Outpost p = em.GetComponentData<Outpost>(post);
            var columns = Cozy.Row(16);
            columns.style.alignItems = Align.FlexStart;
            VisualElement Column()
            {
                var c = Cozy.Column();
                c.style.flexGrow = 1;
                c.style.flexBasis = 0;
                // A gutter between the columns (Row's number is a bottom margin, not a gap): the
                // counter at the end of one title no longer touches the next title.
                c.style.minWidth = 0;
                if (columns.childCount > 0) c.style.marginLeft = 20;
                columns.Add(c);
                return c;
            }
            ResidentsColumn(Column(), post, p);
            SupplyColumn(Column(), post, p);
            CartColumn(Column(), post, p);
            Add(columns);
            CityStrip(post); // H3-1: a carta, ou a ficha da cidade
        }

        /// <summary>Rostos no cartão do lugar (um terço da janela); de quem passa disso, só a conta.</summary>
        const int CardFaces = 8;
        /// <summary>Linhas de moradores à vista na coluna do lugar; acima disso, a lista rola.</summary>
        const int ResidentRows = 8;

        /// <summary>A card: name, state, faces, food in days and the cart, the chosen one bracketed.</summary>
        VisualElement OutpostCard(Entity e)
        {
            EntityManager em = Em;
            Outpost p = em.GetComponentData<Outpost>(e);
            bool chosen = e == _outpostSelected;
            var card = Cozy.Column();
            // A third of the row each (room for the three posts), as on the mockup.
            card.style.width = Length.Percent(32);
            card.style.flexShrink = 0;
            card.style.minHeight = 120;
            card.style.paddingLeft = card.style.paddingRight = 14;
            card.style.paddingTop = card.style.paddingBottom = 10;
            card.style.backgroundColor = Cozy.Fundo;
            Cozy.Border(card, chosen ? Cozy.Mel : Cozy.Moldura, chosen ? 3f : 2f);
            if (chosen) Cozy.Brackets(card);
            card.RegisterCallback<ClickEvent>(_ =>
            {
                if (_outpostSelected == e) return;
                _outpostSelected = e;
                _outpostSending = _outpostKeepEdit = _outpostNoBringEdit = _outpostAbandonAsked = false;
                _outpostNotice = null;
                Sounds.Ui("select", 0.3f);
                RenderWindow();
            });

            var head = Cozy.Row(8);
            head.Add(Cozy.Icon("icons/flag", Cozy.Mel, 22f));
            head.Add(Cozy.Heading(Outposts.Name(em, e), 16f, Cozy.Creme));
            head.Add(Cozy.Grow());
            double now = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;
            (string state, Cozy.ChipKind kind) = p.Phase switch
            {
                OutpostPhase.Loading or OutpostPhase.Travelling => ("fundando", Cozy.ChipKind.Honey),
                OutpostPhase.Ruin => ("ruína", Cozy.ChipKind.Plain),
                OutpostPhase.Lost => ("desfeito", Cozy.ChipKind.Plain),
                // H2-4: tomado há N dias, sob ataque, descoberto, em paz.
                OutpostPhase.Taken => (PostRaids.State(em, e, now), Cozy.ChipKind.Alarm),
                _ when PostRaids.UnderAttack(em, e) => ("sob ataque", Cozy.ChipKind.Alarm),
                _ when p.Hungry || (p.Place != Entity.Null && Settlements.Stock(em, p.Place).Food == 0) => ("falta comida", Cozy.ChipKind.Alarm),
                _ when PostRaids.Discovered(em, e) => ("descoberto", Cozy.ChipKind.Honey),
                _ => ("em paz", Cozy.ChipKind.Plain),
            };
            if (state != null) head.Add(Cozy.Chip(state, kind));
            card.Add(head);

            var people = Cozy.Row(6);
            people.style.marginTop = 8;
            List<Entity> faces = p.Phase == OutpostPhase.Founded ? Outposts.Residents(em, e) : Founders(e);
            for (int i = 0; i < faces.Count && i < CardFaces; i++)
            {
                Entity v = faces[i];
                Villager villager = em.GetComponentData<Villager>(v);
                VisualElement face = Portraits.Element(villager.VisualLook, villager.Profession, 26f);
                face.tooltip = $"{villager.Name} · {Professions.Name(villager.Profession)}";
                people.Add(face);
            }
            if (faces.Count > CardFaces) people.Add(Cozy.Txt($"+{faces.Count - CardFaces}", 13f, Cozy.CremeSuave));
            people.Add(Cozy.Grow());
            if (p.Phase == OutpostPhase.Founded)
            {
                float days = Outposts.FoodDays(em, e);
                VisualElement food = Cozy.Chip($"{days:0.0} dias".Replace('.', ','), days < 1f ? Cozy.ChipKind.Alarm : Cozy.ChipKind.Good, "icons/apple");
                food.tooltip = "Comida no posto ÷ moradores ÷ consumo";
                people.Add(food);
            }
            card.Add(people);

            var cart = Cozy.Row(8);
            cart.style.marginTop = 8;
            cart.Add(Cozy.Icon("icons/pouch", Cozy.CremeSuave, 16f));
            string line = CartLine(e, p, out bool alert);
            VisualElement status = Cozy.Chip(line, alert ? Cozy.ChipKind.Honey : Cozy.ChipKind.Info);
            status.style.flexGrow = 1;
            cart.Add(status);
            card.Add(cart);
            return card;
        }

        List<Entity> Founders(Entity e)
        {
            var list = new List<Entity>();
            foreach (OutpostFounder f in Em.GetBuffer<OutpostFounder>(e, true))
                if (Em.Exists(f.Villager) && Em.HasComponent<Villager>(f.Villager)) list.Add(f.Villager);
            return list;
        }

        /// <summary>The cart's line on a card: its state and load, or the founding group on its way.</summary>
        string CartLine(Entity e, in Outpost p, out bool alert)
        {
            EntityManager em = Em;
            alert = Ambushes.MeetingOf(em, p.Cart) != Entity.Null || p.RouteBlocked || p.SiteBlocked;
            if (p.Phase == OutpostPhase.Loading) return "o grupo carrega a carroça na vila";
            if (p.Phase == OutpostPhase.Travelling)
            {
                alert = true;
                if (p.SiteBlocked) return "o lugar do marco está ocupado";
                foreach (Entity v in Founders(e))
                    if (Travel.InGroup(em, v, out Entity group, out TravelGroup t) && !t.Homeward)
                    {
                        int last = em.GetBuffer<TravelStep>(group).Length - 1;
                        float hours = math.max(0f, last - t.Progress) / math.max(0.1f, t.Speed) / (WorldTime.DayLength / 24f);
                        return $"grupo fundador a caminho · chega em {math.max(1, (int)math.round(hours))} h";
                    }
                return "erguendo o marco";
            }
            int stacks = 0;
            foreach (OutpostCargo c in em.GetBuffer<OutpostCargo>(e, true)) stacks += Outposts.Stacks(c.Count);
            string state = Outposts.CartStatus(em, p);
            return stacks > 0 ? $"{state} · {stacks} {(stacks == 1 ? "pilha" : "pilhas")}" : state;
        }

        void ResidentsColumn(VisualElement column, Entity post, in Outpost p)
        {
            EntityManager em = Em;
            bool founded = p.Phase == OutpostPhase.Founded;
            List<Entity> residents = founded ? Outposts.Residents(em, post) : Founders(post);
            column.Add(Cozy.SectionHead(founded || p.Phase == OutpostPhase.Taken ? "Moradores" : "Grupo fundador", "icons/people", extra: founded ? $"{Outposts.Headcount(em, post)}/{Cities.MostResidents(em, post)}" : null));
            var list = Cozy.Inset();
            for (int i = 0; i < residents.Count; i++)
            {
                Entity v = residents[i];
                Villager villager = em.GetComponentData<Villager>(v);
                var row = Cozy.ListRow(i == 0, 48);
                row.Add(Portraits.Element(villager.VisualLook, villager.Profession, 30f));
                row.Add(Cozy.Space(10));
                row.Add(Cozy.Txt(villager.Name.ToString(), 14f));
                row.Add(Cozy.Grow());
                VisualElement trade = Cozy.ProfessionIcon(villager.Profession, 16f);
                trade.style.marginRight = 4;
                row.Add(trade);
                row.Add(Cozy.Txt(Professions.Name(villager.Profession), 12f, Cozy.CremeSuave));
                if (founded)
                {
                    row.Add(Cozy.Space(10));
                    string why = Outposts.RecallBlocked(em, post, v);
                    Entity who = v;
                    Button back = Cozy.Btn("Chamar de volta", () =>
                    {
                        if (!Outposts.Recall(Em, post, who, out string fail)) _outpostNotice = fail;
                        RenderWindow();
                    }, Cozy.BtnKind.Secondary, small: true);
                    back.tooltip = why ?? "Volta andando para a vila";
                    back.SetEnabled(why == null);
                    if (why != null) back.style.opacity = 0.5f;
                    row.Add(back);
                }
                else if (em.HasComponent<OnJourney>(v)) row.Add(Cozy.Chip("em viagem", Cozy.ChipKind.Info));
                list.Add(row);
            }
            // Those on their way in or out.
            foreach (OutpostTraveller t in em.GetBuffer<OutpostTraveller>(post, true))
            {
                if (!em.Exists(t.Villager) || !em.HasComponent<Villager>(t.Villager)) continue;
                Villager villager = em.GetComponentData<Villager>(t.Villager);
                var row = Cozy.ListRow(list.childCount == 0, 40);
                row.Add(Portraits.Element(villager.VisualLook, villager.Profession, 24f));
                row.Add(Cozy.Space(10));
                row.Add(Cozy.Txt(villager.Name.ToString(), 13f, Cozy.CremeSuave));
                row.Add(Cozy.Grow());
                row.Add(Cozy.Chip(t.ToPost ? "a caminho" : "voltando", Cozy.ChipKind.Info));
                list.Add(row);
            }
            if (list.childCount > ResidentRows)
            {
                // Uma cidade cheia: a lista rola no lugar dela, sem empurrar a ficha da cidade para longe.
                var scroll = new ScrollView(ScrollViewMode.Vertical);
                Cozy.StyleScroll(scroll);
                scroll.style.maxHeight = ResidentRows * 48f;
                scroll.Add(list);
                column.Add(scroll);
            }
            else if (list.childCount > 0) column.Add(list);
            if (!founded) return;

            var send = Cozy.Btn("Mandar morador", () => { _outpostSending = !_outpostSending; RenderWindow(); },
                _outpostSending ? Cozy.BtnKind.Primary : Cozy.BtnKind.Secondary, "icons/person");
            send.style.alignSelf = Align.FlexStart;
            send.style.marginTop = 10;
            int most = Cities.MostResidents(em, post); // H3-1: a cidade tem o teto dela
            if (Outposts.Headcount(em, post) >= most) { send.SetEnabled(false); send.style.opacity = 0.5f; send.tooltip = $"No máximo {most} moradores"; }
            column.Add(send);
            if (!_outpostSending) return;
            var pick = Cozy.Inset();
            pick.style.marginTop = 6;
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Villager>(), ComponentType.ReadOnly<VillagerBody>());
            using var all = q.ToEntityArray(Allocator.Temp);
            var candidates = new List<Entity>();
            foreach (Entity v in all) if (Outposts.SendBlocked(em, post, v) == null) candidates.Add(v);
            candidates.Sort((a, b) => em.GetComponentData<Villager>(a).Id.CompareTo(em.GetComponentData<Villager>(b).Id));
            foreach (Entity v in candidates)
            {
                Villager villager = em.GetComponentData<Villager>(v);
                var row = Cozy.ListRow(pick.childCount == 0, 40);
                row.Add(Portraits.Element(villager.VisualLook, villager.Profession, 24f));
                row.Add(Cozy.Space(10));
                row.Add(Cozy.Txt(villager.Name.ToString(), 13f));
                row.Add(Cozy.Grow());
                row.Add(Cozy.Txt(Professions.Name(villager.Profession), 12f, Cozy.CremeSuave));
                row.Add(Cozy.Space(8));
                Entity who = v;
                row.Add(Cozy.Btn("Mandar", () =>
                {
                    if (!Outposts.Send(Em, post, who, out string why)) _outpostNotice = why;
                    else _outpostSending = false;
                    RenderWindow();
                }, Cozy.BtnKind.Primary, small: true));
                pick.Add(row);
            }
            if (candidates.Count == 0) pick.Add(Cozy.Txt("Ninguém da vila pode ir agora.", 12f, Cozy.CremeSuave));
            column.Add(pick);
        }

        void SupplyColumn(VisualElement column, Entity post, in Outpost p)
        {
            EntityManager em = Em;
            column.Add(Cozy.SectionHead("Suprimento", "icons/pouch"));
            if (p.Phase != OutpostPhase.Founded)
            {
                column.Add(Cozy.Txt(p.Phase == OutpostPhase.Ruin ? "Abandonado." : p.Phase == OutpostPhase.Taken ? "Tomado pelos orcs." : "Depois de fundado.", 12f, Cozy.CremeSuave));
                return;
            }
            var list = Cozy.Inset();
            VisualElement Row(string icon, Item? item, string label)
            {
                var row = Cozy.ListRow(list.childCount == 0, 44);
                row.Add(item.HasValue ? Cozy.ItemIcon(item.Value, 20f) : Cozy.Icon(icon, Cozy.Mel, 20f));
                row.Add(Cozy.Space(10));
                row.Add(Cozy.Txt(label, 14f));
                row.Add(Cozy.Grow());
                list.Add(row);
                return row;
            }
            VisualElement food = Row(null, Item.Bread, "Levar comida até");
            int per = p.FoodPerResident;
            food.Add(Cozy.Btn("−", () => { Outposts.SetFoodPerResident(Em, post, per - 1); RenderWindow(); }, Cozy.BtnKind.Secondary, small: true));
            Label n = Cozy.Txt(per.ToString(), 15f);
            n.style.minWidth = 30;
            n.style.unityTextAlign = TextAnchor.MiddleCenter;
            food.Add(n);
            food.Add(Cozy.Btn("+", () => { Outposts.SetFoodPerResident(Em, post, per + 1); RenderWindow(); }, Cozy.BtnKind.Secondary, small: true));
            food.Add(Cozy.Space(8));
            food.Add(Cozy.Txt("por morador", 13f, Cozy.CremeSuave));

            bool pick = p.BringPickaxe, axe = p.BringAxe;
            VisualElement picks = Row(null, Item.Pickaxe, "Levar picareta se faltar");
            VisualElement s1 = Cozy.Switch(pick, () => { Outposts.SetTool(Em, post, Item.Pickaxe, !pick); RenderWindow(); });
            s1.tooltip = $"Uma quando o posto tem menos de {OutpostRules.ToolsKept}";
            picks.Add(s1);
            VisualElement axes = Row(null, Item.Axe, "Levar machado se faltar");
            VisualElement s2 = Cozy.Switch(axe, () => { Outposts.SetTool(Em, post, Item.Axe, !axe); RenderWindow(); });
            s2.tooltip = $"Um quando o posto tem menos de {OutpostRules.ToolsKept}";
            axes.Add(s2);

            var rules = new List<OutpostRule>();
            foreach (OutpostRule r in em.GetBuffer<OutpostRule>(post, true)) rules.Add(r);
            VisualElement keep = Row("icons/pouch", null, "Manter no posto");
            foreach (OutpostRule r in rules)
            {
                if (r.Keep <= 0) continue;
                VisualElement icon = Cozy.ItemIcon(r.Item, 16f);
                icon.tooltip = ItemCatalog.Name(r.Item);
                keep.Add(icon);
                keep.Add(Cozy.Txt(r.Keep.ToString(), 13f));
                keep.Add(Cozy.Space(8));
            }
            keep.Add(Cozy.Btn("Mudar", () => { _outpostKeepEdit = !_outpostKeepEdit; RenderWindow(); }, _outpostKeepEdit ? Cozy.BtnKind.Primary : Cozy.BtnKind.Secondary, small: true));
            if (_outpostKeepEdit) list.Add(ItemPicker(post, keepList: true));

            VisualElement stay = Row("icons/cadeado", null, "Não trazer");
            foreach (OutpostRule r in rules)
            {
                if (!r.NoBring) continue;
                VisualElement icon = Cozy.ItemIcon(r.Item, 16f);
                icon.tooltip = ItemCatalog.Name(r.Item);
                stay.Add(icon);
                stay.Add(Cozy.Space(4));
            }
            stay.Add(Cozy.Btn("Mudar", () => { _outpostNoBringEdit = !_outpostNoBringEdit; RenderWindow(); }, _outpostNoBringEdit ? Cozy.BtnKind.Primary : Cozy.BtnKind.Secondary, small: true));
            if (_outpostNoBringEdit) list.Add(ItemPicker(post, keepList: false));
            column.Add(list);
        }

        /// <summary>The items in either stock, to keep N of at the post or to leave there.</summary>
        VisualElement ItemPicker(Entity post, bool keepList)
        {
            EntityManager em = Em;
            Outpost p = em.GetComponentData<Outpost>(post);
            ColonyStock village = Settlements.Stock(em, Settlements.Village(em));
            ColonyStock here = Settlements.Stock(em, p.Place);
            var box = Cozy.Column();
            box.style.paddingLeft = 40;
            box.style.paddingRight = 12;
            box.style.paddingBottom = 6;
            for (int i = 0; i < ColonyStock.ItemCount; i++)
            {
                Item item = (Item)i;
                OutpostRule rule = Outposts.RuleFor(em, post, item);
                if (village.Get(item) + here.Get(item) <= 0 && rule.Keep == 0 && !rule.NoBring) continue;
                if (!keepList && (ItemCatalog.IsFood(item) || OutpostRules.IsTool(item))) continue; // they stay anyway
                var row = Cozy.Row(6);
                row.style.minHeight = 30;
                row.Add(Cozy.ItemIcon(item, 18f));
                row.Add(Cozy.Txt(ItemCatalog.Name(item), 12f));
                row.Add(Cozy.Grow());
                if (keepList)
                {
                    int keep = rule.Keep;
                    bool noBring = rule.NoBring;
                    row.Add(Cozy.Btn("−", () => { Outposts.SetRule(Em, post, item, keep - 1, noBring); RenderWindow(); }, Cozy.BtnKind.Secondary, small: true));
                    Label n = Cozy.Txt(keep.ToString(), 13f);
                    n.style.minWidth = 26;
                    n.style.unityTextAlign = TextAnchor.MiddleCenter;
                    row.Add(n);
                    row.Add(Cozy.Btn("+", () => { Outposts.SetRule(Em, post, item, keep + 1, noBring); RenderWindow(); }, Cozy.BtnKind.Secondary, small: true));
                }
                else
                {
                    int keep = rule.Keep;
                    bool noBring = rule.NoBring;
                    row.Add(Cozy.Switch(noBring, () => { Outposts.SetRule(Em, post, item, keep, !noBring); RenderWindow(); }));
                }
                box.Add(row);
            }
            return box;
        }

        void CartColumn(VisualElement column, Entity post, in Outpost p)
        {
            EntityManager em = Em;
            column.Add(Cozy.SectionHead("Carroça", "icons/pouch"));
            if (!p.CartRetired)
            {
                var state = Cozy.Row(8);
                state.Add(Cozy.Chip(CartLine(post, p, out bool alert), alert ? Cozy.ChipKind.Honey : Cozy.ChipKind.Info));
                float fill;
                if (p.Leg == CartLeg.Going)
                {
                    int last = em.GetBuffer<OutpostRoad>(post).Length - 1;
                    fill = last > 0 ? p.Progress / last : 0f;
                }
                else
                {
                    int stacks = 0;
                    foreach (OutpostCargo c in em.GetBuffer<OutpostCargo>(post, true)) stacks += Outposts.Stacks(c.Count);
                    fill = stacks / (float)OutpostRules.CartStacks;
                }
                VisualElement bar = Cozy.Meter(fill, Cozy.Mel, 12f);
                bar.tooltip = p.Leg == CartLeg.Going ? "Viagem" : $"Carga, de {OutpostRules.CartStacks} pilhas";
                state.Add(bar);
                int3 at = p.CartCell;
                Button look = Cozy.Btn("", () => ShowOutpostLocation(at), Cozy.BtnKind.Secondary, "icons/olho", small: true);
                look.tooltip = "Ver a carroça";
                state.Add(look);
                Entity dela = p.Cart;
                if (dela != Entity.Null && em.Exists(dela) && em.HasComponent<Cart>(dela))
                {
                    // EXTRA-8: o estado, e a ficha com o conserto e as ordens.
                    Button ficha = Cozy.Btn($"Estado {CartCare.Shown(em.GetComponentData<Cart>(dela))}", () => { CloseWindow(); AbrirCarroca(dela); }, Cozy.BtnKind.Secondary, small: true);
                    ficha.name = "posto-carroca";
                    ficha.style.marginLeft = 6;
                    state.Add(ficha);
                }
                column.Add(state);
                // EXTRA-2: o caminho guardado da linha (vale para toda viagem dela até apagar).
                column.Add(WayButton("linha:" + Outposts.Name(em, post), Outposts.Name(em, post), Carts.ParkingSpot(em), p.Site, true, () => OpenWindow("postos"), line: post));
                var load = Cozy.Row(6);
                load.style.marginTop = 8;
                load.style.flexWrap = Wrap.Wrap;
                foreach (OutpostCargo c in em.GetBuffer<OutpostCargo>(post, true))
                {
                    VisualElement icon = Cozy.ItemIcon(c.Item, 16f);
                    icon.tooltip = ItemCatalog.Name(c.Item);
                    load.Add(icon);
                    load.Add(Cozy.Txt(c.Count.ToString(), 13f));
                    load.Add(Cozy.Space(6));
                }
                if (load.childCount > 0) column.Add(load);
                // H2-3: a escolta; em encontro na estrada, mandar ajuda.
                column.Add(EscortRow(p.Cart));
                Entity meeting = Ambushes.MeetingOf(em, p.Cart);
                if (meeting != Entity.Null)
                {
                    column.Add(Cozy.Chip("emboscada na estrada", Cozy.ChipKind.Alarm));
                    column.Add(HelpRow(em.GetComponentData<TravelMeeting>(meeting).Cell));
                }
            }

            if (p.Phase == OutpostPhase.Ruin) RuinLeftovers(column, post, p); // F-016

            var actions = Cozy.Row(8);
            actions.style.marginTop = 14;
            int3 site = p.Site;
            Button go = Cozy.Btn("Ir até lá", () => ShowOutpostLocation(site), Cozy.BtnKind.Secondary, "icons/olho");
            go.Add(Cozy.Space(6));
            go.Add(Cozy.Key(KeyBindings.Label(GameAction.OutpostCamera)));
            actions.Add(go);
            if (p.Phase == OutpostPhase.Travelling && p.SiteBlocked)
            {
                Entity moving = post;
                actions.Add(Cozy.Btn("Outro ponto", () =>
                {
                    CloseWindow();
                    ToolController.Instance?.BeginMarker(moving);
                }, Cozy.BtnKind.Primary));
            }
            if (p.Phase is OutpostPhase.Founded or OutpostPhase.Taken)
            {
                actions.Add(ReliefButton(post, p));
                // EXTRA-2: o caminho do reforço ou da retomada.
                actions.Add(WayButton("posto:" + Outposts.Name(em, post), Outposts.Name(em, post), Defense.RallyPoint(em), p.Site, false, () => OpenWindow("postos"), label: p.Phase == OutpostPhase.Taken ? "Caminho da retomada" : "Caminho do reforço"));
            }
            if (p.Phase == OutpostPhase.Taken)
            {
                bool stay = _outpostStay;
                var keep = Cozy.Row(6);
                keep.Add(Cozy.Switch(stay, () => { _outpostStay = !stay; RenderWindow(); }));
                keep.Add(Cozy.Txt("Ficam como moradores", 13f));
                actions.Add(keep);
                double now = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;
                int left = PostRaids.DaysLeft(em, post, now);
                actions.Add(Cozy.Chip($"esvaziam em {left} {(left == 1 ? "dia" : "dias")}", Cozy.ChipKind.Alarm));
            }
            if (Outposts.Standing(p) && p.Phase != OutpostPhase.Taken)
            {
                string label = p.Phase == OutpostPhase.Founded ? "Abandonar posto" : "Mandar voltar";
                Button abandon = Cozy.Btn(_outpostAbandonAsked ? "Confirmar: " + label.ToLowerInvariant() : label, () =>
                {
                    if (!_outpostAbandonAsked) { _outpostAbandonAsked = true; RenderWindow(); return; }
                    _outpostAbandonAsked = false;
                    Outposts.Abandon(Em, post);
                    RenderWindow();
                }, Cozy.BtnKind.Alarm);
                abandon.tooltip = p.Phase == OutpostPhase.Founded ? "Os moradores voltam andando; as construções ficam" : "O grupo volta para a vila";
                actions.Add(abandon);
            }
            if (p.Phase == OutpostPhase.Lost && !p.CartRetired && !(p.Leg == CartLeg.Going && p.CartAt == CartEnd.Village))
                actions.Add(Cozy.Btn("Trazer a carroça", () => { Outposts.CartHome(Em, post); RenderWindow(); }, Cozy.BtnKind.Primary));
            actions.style.flexWrap = Wrap.Wrap;
            column.Add(actions);
        }

        /// <summary>F-016: o que sobrou nas pilhas da ruína, a viagem de ida e volta, e a escolha: Buscar
        /// (a carroça vai com um morador da vila) ou Ignorar (fica lá). Muda-se de ideia aqui.</summary>
        void RuinLeftovers(VisualElement column, Entity post, in Outpost p)
        {
            EntityManager em = Em;
            List<(Item Item, int Count)> left = Outposts.RuinLeft(em, post);
            if (left.Count == 0) return;
            int stacks = Outposts.Stacks(left);
            VisualElement head = Cozy.SectionHead("O que sobrou", "icons/pouch", extra: $"{stacks} {(stacks == 1 ? "pilha" : "pilhas")}");
            head.style.marginTop = 14;
            column.Add(head);
            var load = Cozy.Row(6);
            load.style.flexWrap = Wrap.Wrap;
            foreach (var (item, count) in left)
            {
                VisualElement icon = Cozy.ItemIcon(item, 16f);
                icon.tooltip = ItemCatalog.Name(item);
                load.Add(icon);
                load.Add(Cozy.Txt(count.ToString(), 13f));
                load.Add(Cozy.Space(6));
            }
            column.Add(load);
            var choice = Cozy.Row(8);
            choice.style.marginTop = 8;
            int chosen = p.Leftovers == RuinChoice.Fetch ? 0 : p.Leftovers == RuinChoice.Ignore ? 1 : -1;
            string blocked = Outposts.FetchBlocked(em, post);
            choice.Add(Cozy.Seletor(new[] { "Buscar", "Ignorar" }, chosen, i =>
            {
                if (i == 0 && !Outposts.FetchRuin(Em, post, out string why)) _outpostNotice = why;
                else if (i == 1) Outposts.IgnoreRuin(Em, post);
                Sounds.Ui("select", 0.3f);
                RenderWindow();
            }, new[] { blocked, null }));
            float hours = Outposts.RuinTripHours(em, post);
            choice.Add(Cozy.Space(8));
            choice.Add(Cozy.Chip($"ida e volta ~{math.max(1, (int)math.round(hours))} h", Cozy.ChipKind.Info));
            column.Add(choice);
        }

        /// <summary>As chaves dos alertas de ruína na pilha.</summary>
        readonly HashSet<string> _ruinAlerts = new HashSet<string>();

        /// <summary>F-016: uma ruína com carga esperando a decisão fica na pilha de alertas; o clique
        /// abre os Postos nela. Escolhido (ou nada sobrou), sai.</summary>
        void RefreshRuinAlerts()
        {
            EntityManager em = Em;
            var keys = new HashSet<string>();
            foreach (Entity e in Outposts.All(em))
            {
                Outpost p = em.GetComponentData<Outpost>(e);
                if (p.Phase != OutpostPhase.Ruin || p.Leftovers != RuinChoice.Asked) continue;
                string key = $"ruina-{e.Index}-{e.Version}";
                keys.Add(key);
                if (_ruinAlerts.Contains(key)) continue;
                Entity post = e;
                Alertar(key, "flag", $"Sobrou carga em {Outposts.Name(em, e)}", false, 0, () =>
                {
                    _outpostSelected = post;
                    _outpostNotice = null;
                    OpenWindow("postos");
                });
            }
            foreach (string key in _ruinAlerts) if (!keys.Contains(key)) TirarAlerta(key);
            _ruinAlerts.Clear();
            _ruinAlerts.UnionWith(keys);
        }

        /// <summary>H2-4: Mandar reforço (posto de pé) ou Retomar (posto tomado): vão os lutadores de
        /// fora do posto em condição; quem não pode aparece com o motivo na dica.</summary>
        Button ReliefButton(Entity post, in Outpost p)
        {
            EntityManager em = Em;
            bool retake = p.Phase == OutpostPhase.Taken;
            var ready = new List<Entity>();
            var notes = new List<string>();
            foreach (var (v, why) in PostRaids.Fighters(em, post))
            {
                string name = em.GetComponentData<Villager>(v).Name.ToString();
                if (why == null) { ready.Add(v); notes.Add(name); }
                else notes.Add($"{name}: {why}");
            }
            string blocked = PostRaids.ReliefBlocked(em, post);
            Button go = Cozy.Btn(retake ? "Retomar" : "Mandar reforço", () =>
            {
                string fail = null;
                string key = "posto:" + Outposts.Name(Em, post);
                if (!WithWay(key, () => PostRaids.Send(Em, post, ready, retake && _outpostStay, out fail))) _outpostNotice = fail; // EXTRA-2
                else _wayDrafts.Remove(key);
                RenderWindow();
            }, retake ? Cozy.BtnKind.Primary : Cozy.BtnKind.Secondary, "icons/people");
            go.tooltip = notes.Count > 0 ? string.Join("\n", notes) : "ninguém luta";
            if (blocked != null) { go.SetEnabled(false); go.style.opacity = 0.5f; go.tooltip = blocked + (notes.Count > 0 ? "\n" + string.Join("\n", notes) : ""); }
            return go;
        }

        void ShowOutpostLocation(int3 cell)
        {
            Rig?.ToSurface();
            Rig?.MoveTo(new Vector3(cell.x + 0.5f, cell.y, cell.z + 0.5f));
            CloseWindow();
        }

        int _cameraPost = -1;

        /// <summary>The shortcut: the camera from the village to each outpost in turn, and back.</summary>
        void CycleOutpostCamera()
        {
            EntityManager em = Em;
            var stops = new List<int3>();
            if (em.HasComponent<ColonyBanner>(Colony.Ensure(em))) stops.Add(em.GetComponentData<ColonyBanner>(Colony.Ensure(em)).Cell);
            foreach (Entity e in Outposts.All(em))
            {
                Outpost p = em.GetComponentData<Outpost>(e);
                if (p.Phase == OutpostPhase.Founded) stops.Add(p.Site);
            }
            if (stops.Count < 2) return;
            _cameraPost = (_cameraPost + 1) % stops.Count;
            Rig?.ToSurface();
            Rig?.MoveTo(new Vector3(stops[_cameraPost].x + 0.5f, stops[_cameraPost].y, stops[_cameraPost].z + 0.5f));
        }

        // ------------------------------------------------------------------ Fundar posto (A)

        int3? _foundSite;
        readonly List<Entity> _foundGroup = new List<Entity>();
        readonly Dictionary<Item, int> _foundLoad = new Dictionary<Item, int>();

        /// <summary>Fundar posto: the marker in hand (the tool), then the window once it is down.</summary>
        void StartFounding()
        {
            _outpostNotice = null;
            CloseWindow();
            ToolController.Instance?.BeginMarker(Entity.Null);
        }

        /// <summary>The marker went down on a good spot: choose who goes and what they take.</summary>
        public void FoundAt(int3 site)
        {
            _foundSite = site;
            _foundGroup.Clear();
            _foundLoad.Clear();
            _foundLoad[Item.Log] = OutpostRules.FoundingLogs;
            Rig?.MoveTo(new Vector3(site.x + 0.5f, site.y, site.z + 0.5f));
            OpenWindow("fundar");
        }

        /// <summary>The items offered for the cart: logs, the foods the village has, then tools and the rest worth taking.</summary>
        List<Item> LoadChoices(in ColonyStock stock)
        {
            var items = new List<Item> { Item.Log };
            foreach (Item food in ItemCatalog.Foods) if (stock.Get(food) > 0) items.Add(food);
            foreach (Item item in new[] { Item.Bed, Item.Pickaxe, Item.Axe, Item.Hoe, Item.Stone, Item.Grain, Item.Chest, Item.Wheelbarrow })
                if (stock.Get(item) > 0 || (_foundLoad.TryGetValue(item, out int n) && n > 0)) items.Add(item);
            return items;
        }

        /// <summary>EXTRA-8: o que a ida e a volta gastam da carroça que iria, contado uma vez por lugar em segundo plano.</summary>
        int3 _foundWearAt;
        Entity _foundWearCart;
        float _foundWear = -1f;
        bool _foundWearDone;
        readonly List<int3> _foundRoute = new List<int3>();

        /// <summary>A carroça que faria a viagem e o desgaste dela com esta carga (−1: ainda contando, ou sem rota).</summary>
        Entity FoundCart(int stacks, out float wear)
        {
            wear = -1f;
            EntityManager em = Em;
            Entity cart = Carts.Free(em, Outposts.Gate(em, _foundSite.Value));
            TravelSystem travel = TravelSys();
            if (cart == Entity.Null || travel == null) return cart;
            if (!_foundWearAt.Equals(_foundSite.Value) || _foundWearCart != cart) { _foundWearAt = _foundSite.Value; _foundWearCart = cart; _foundWearDone = false; _foundWear = -1f; }
            if (!_foundWearDone)
            {
                RouteAnswer answer = travel.RouteLater(cart, em.GetComponentData<Cart>(cart).Cell, _foundSite.Value, _foundRoute, cart: true);
                if (answer == RouteAnswer.Waiting) return cart;
                _foundWearDone = true;
                _foundWear = answer == RouteAnswer.Found ? travel.EmptyWear(_foundRoute) : -1f;
            }
            if (_foundWear >= 0f) wear = _foundWear * (CartCare.Strain(em, cart, stacks) + CartCare.Strain(em, cart, 0));
            return cart;
        }

        void FoundWindow()
        {
            EntityManager em = Em;
            _windowTitle.text = "Fundar posto";
            WindowIcon("icons/flag");
            if (!_foundSite.HasValue) { CloseWindow(); return; }
            Entity village = Settlements.Village(em);
            ColonyStock stock = Settlements.Stock(em, village);
            _foundGroup.RemoveAll(v => !em.Exists(v) || !Outposts.CanSend(em, v));

            var columns = Cozy.Row(16);
            columns.style.alignItems = Align.FlexStart;

            // Who goes.
            var who = Cozy.Column();
            who.style.flexGrow = 1;
            who.style.flexBasis = 0;
            who.Add(Cozy.SectionHead("Quem vai", "icons/people", extra: $"{_foundGroup.Count} · de {OutpostRules.FewestFounders} a {OutpostRules.MostFounders}"));
            var people = Cozy.Inset();
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<Villager>(), ComponentType.ReadOnly<VillagerBody>()))
            using (var all = q.ToEntityArray(Allocator.Temp))
            {
                var list = new List<Entity>();
                foreach (Entity v in all) if (Outposts.CanSend(em, v) && Settlements.HomeOf(em, v) == village) list.Add(v);
                list.Sort((a, b) => em.GetComponentData<Villager>(a).Id.CompareTo(em.GetComponentData<Villager>(b).Id));
                foreach (Entity v in list)
                {
                    Villager villager = em.GetComponentData<Villager>(v);
                    bool on = _foundGroup.Contains(v);
                    var row = Cozy.ListRow(people.childCount == 0, 44);
                    var box = new VisualElement();
                    box.style.width = box.style.height = 22;
                    box.style.backgroundColor = on ? Cozy.Mel : Cozy.Creme;
                    Cozy.Border(box, Cozy.Moldura, 2f);
                    box.style.alignItems = Align.Center;
                    box.style.justifyContent = Justify.Center;
                    if (on) box.Add(Cozy.Icon("icons/check", Cozy.Tinta, 14f));
                    row.Add(box);
                    row.Add(Cozy.Space(10));
                    row.Add(Portraits.Element(villager.VisualLook, villager.Profession, 28f));
                    row.Add(Cozy.Space(10));
                    row.Add(Cozy.Txt(villager.Name.ToString(), 14f));
                    row.Add(Cozy.Grow());
                    VisualElement trade = Cozy.ProfessionIcon(villager.Profession, 16f);
                    trade.style.marginRight = 4;
                    row.Add(trade);
                    row.Add(Cozy.Txt(Professions.Name(villager.Profession), 12f, Cozy.CremeSuave));
                    Entity person = v;
                    row.RegisterCallback<ClickEvent>(_ =>
                    {
                        if (_foundGroup.Contains(person)) _foundGroup.Remove(person);
                        else if (_foundGroup.Count < OutpostRules.MostFounders) _foundGroup.Add(person);
                        Sounds.Ui("click", 0.3f);
                        RenderWindow();
                    });
                    people.Add(row);
                }
            }
            who.Add(people);
            columns.Add(who);

            // The cart's load.
            var cargo = Cozy.Column();
            cargo.style.flexGrow = 1;
            cargo.style.flexBasis = 0;
            cargo.style.marginLeft = 20; // apart from "Quem vai" and its counter
            var load = new List<(Item Item, int Count)>();
            foreach (var pair in _foundLoad) if (pair.Value > 0) load.Add((pair.Key, pair.Value));
            int stacks = Outposts.Stacks(load);
            cargo.Add(Cozy.SectionHead("Carga da carroça", "icons/pouch", extra: $"{stacks} de {OutpostRules.CartStacks} pilhas"));
            var items = Cozy.Inset();
            bool foodNoted = false;
            foreach (Item item in LoadChoices(stock))
            {
                _foundLoad.TryGetValue(item, out int n);
                var row = Cozy.ListRow(items.childCount == 0, 44);
                row.Add(Cozy.ItemIcon(item, 20f));
                row.Add(Cozy.Space(10));
                row.Add(Cozy.Txt(ItemCatalog.Name(item), 14f));
                row.Add(Cozy.Grow());
                if (item == Item.Log) row.Add(Cozy.Chip($"mínimo {OutpostRules.FoundingLogs}", Cozy.ChipKind.Outline));
                else if (ItemCatalog.IsFood(item) && !foodNoted)
                {
                    foodNoted = true;
                    VisualElement min = Cozy.Chip($"mínimo {OutpostRules.FoundingFoodPerPerson} por pessoa", Cozy.ChipKind.Outline);
                    min.tooltip = "Comida de qualquer tipo, somada";
                    row.Add(min);
                }
                row.Add(Cozy.Space(8));
                Label have = Cozy.Txt($"tem {stock.Get(item)}", 12f, Cozy.CremeSuave);
                have.tooltip = "No estoque da vila";
                row.Add(have);
                row.Add(Cozy.Space(8));
                Item chosen = item;
                int count = n;
                Button less = Cozy.Btn("−", () => { _foundLoad[chosen] = math.max(0, count - 1); RenderWindow(); }, Cozy.BtnKind.Secondary, small: true);
                less.tooltip = "Menos";
                row.Add(less);
                Label num = Cozy.Txt(n.ToString(), 15f);
                num.style.minWidth = 30;
                num.style.unityTextAlign = TextAnchor.MiddleCenter;
                row.Add(num);
                Button more = Cozy.Btn("+", () => { _foundLoad[chosen] = math.min(stock.Get(chosen), count + 1); RenderWindow(); }, Cozy.BtnKind.Secondary, small: true);
                more.tooltip = "Mais";
                row.Add(more);
                items.Add(row);
            }
            cargo.Add(items);
            columns.Add(cargo);
            Add(columns);

            // Why not, and the departure.
            string why = FoundWhy(load, stacks);
            Entity vai = FoundCart(stacks, out float gasto);
            if (vai != Entity.Null)
            {
                Cart dela = em.GetComponentData<Cart>(vai);
                int chega = Mathf.RoundToInt(CartCare.State(dela) - gasto);
                if (why == null && gasto >= 0f && chega <= 0 && !dela.Anyway) why = "a carroça precisa de conserto";
                Button estado = Cozy.Btn(gasto < 0f ? $"Carroça · estado {CartCare.Shown(dela)}" : $"Carroça · gasta {Mathf.CeilToInt(gasto)}" + (chega > 0 ? $" · chega com {chega}" : $" · tem {CartCare.Shown(dela)}"),
                    () => { CloseWindow(); AbrirCarroca(vai); }, Cozy.BtnKind.Ghost, small: true);
                estado.name = "fundar-carroca";
                Foot(estado);
            }
            if (why != null) Foot(Cozy.Chip(why, Cozy.ChipKind.Alarm));
            Foot(Cozy.Grow());
            Button go = Cozy.Btn("Partir", () =>
            {
                if (!Outposts.Plan(Em, _foundSite.Value, _foundGroup, load, out Entity post, out string fail))
                {
                    _outpostNotice = fail;
                    RenderWindow();
                    return;
                }
                _foundSite = null;
                _outpostSelected = post;
                _outpostNotice = null;
                OpenWindow("postos");
            }, Cozy.BtnKind.Primary, "icons/flag");
            go.SetEnabled(why == null);
            if (why != null) go.style.opacity = 0.5f;
            Foot(go);
        }

        /// <summary>What stops the founding, in the player's words (null: nothing).</summary>
        string FoundWhy(List<(Item Item, int Count)> load, int stacks)
        {
            if (_outpostNotice != null) return _outpostNotice;
            if (stacks > OutpostRules.CartStacks) return $"a carga não cabe: tire {stacks - OutpostRules.CartStacks} {(stacks - OutpostRules.CartStacks == 1 ? "pilha" : "pilhas")}";
            if (_foundGroup.Count < OutpostRules.FewestFounders) return $"escolha ao menos {OutpostRules.FewestFounders} moradores";
            return Outposts.LoadBlocked(Em, _foundGroup.Count, load);
        }

        // ------------------------------------------------------------------ the marker in the world

        VisualElement _markerTag;

        /// <summary>The marker's spot beside the window (and under the cursor while placing it): what
        /// it meets in green, or why not in red.</summary>
        void UpdateMarkerTag()
        {
            int3? at = null;
            string why = null;
            bool routeKnown = false;
            if (WindowOpen && _windowKind == "fundar" && _foundSite.HasValue)
            {
                at = _foundSite;
                routeKnown = true;
                OutpostRenderSystem.DrawMarker(_foundSite.Value, ghost: true);
            }
            else if (ToolController.Instance != null && ToolController.Instance.Current == Tool.OutpostMarker && ToolController.Instance.MarkerAt.HasValue)
            {
                at = ToolController.Instance.MarkerAt;
                why = ToolController.Instance.MarkerWhy;
                routeKnown = ToolController.Instance.MarkerRouteKnown;
            }
            if (!at.HasValue || _camera == null)
            {
                if (_markerTag != null) _markerTag.style.display = DisplayStyle.None;
                return;
            }
            if (_markerTag == null)
            {
                _markerTag = Cozy.Column();
                _markerTag.pickingMode = PickingMode.Ignore;
                _markerTag.style.position = Position.Absolute;
                _markerTag.style.backgroundColor = Cozy.Fundo;
                Cozy.Border(_markerTag, Cozy.Moldura, 3f);
                _markerTag.style.paddingLeft = _markerTag.style.paddingRight = 12;
                _markerTag.style.paddingTop = _markerTag.style.paddingBottom = 8;
                _hud.Add(_markerTag);
            }
            Vector3 screen = _camera.WorldToScreenPoint(new Vector3(at.Value.x + 0.5f, at.Value.y + 1f, at.Value.z + 0.5f));
            if (screen.z < 0) { _markerTag.style.display = DisplayStyle.None; return; }
            Vector2 panel = RuntimePanelUtils.ScreenToPanel(_root.panel, new Vector2(screen.x, Screen.height - screen.y));
            _markerTag.style.display = DisplayStyle.Flex;
            _markerTag.style.left = panel.x + 60;
            _markerTag.style.top = panel.y - 30;
            string key = $"{at.Value}|{why}|{routeKnown}";
            if (_markerTag.userData as string == key) return;
            _markerTag.userData = key;
            _markerTag.Clear();
            var chips = Cozy.Row(6);
            chips.style.marginTop = 6;
            if (why == null)
            {
                _markerTag.Add(Cozy.Heading("Marco do posto", 15f, Cozy.Mel));
                chips.Add(Cozy.Chip("região mapeada", Cozy.ChipKind.Good));
                if (Em.HasComponent<ColonyBanner>(Colony.Ensure(Em)))
                {
                    int3 banner = Em.GetComponentData<ColonyBanner>(Colony.Ensure(Em)).Cell;
                    chips.Add(Cozy.Chip($"{math.distance((float2)at.Value.xz, banner.xz):0} blocos da vila", Cozy.ChipKind.Good));
                }
                if (routeKnown) chips.Add(Cozy.Chip("carroça chega", Cozy.ChipKind.Good));
            }
            else
            {
                _markerTag.Add(Cozy.Heading("Aqui não", 15f, Cozy.Telha));
                chips.Add(Cozy.Chip(why, Cozy.ChipKind.Alarm));
            }
            _markerTag.Add(chips);
        }
    }
}
