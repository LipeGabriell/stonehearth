using System.Collections.Generic;
using System.Text;
using Hearth.Village;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// A janela da oficina (interface lote 2; pranchas oficios-auto, oficios-escolha e oficios-mestre):
    /// uma oficina por vez, com quem trabalha nela no cabeçalho, a grade de receitas à esquerda, o
    /// pedido no centro (ingredientes para a quantidade escolhida, Automático ou um artesão com a
    /// chance de cada qualidade, Fazer/Manter/Repetir) e a fila à direita. "Gerenciar fila" abre a fila
    /// inteira (GameUI.WorkshopQueue.cs) e "Como fazer", a árvore da receita (GameUI.RecipeTree.cs).
    /// O que o jogador escolheu fica em campos: a janela se refaz sozinha.
    /// </summary>
    public partial class GameUI
    {
        /// <summary>A receita escolhida, o modo, a quantidade (lotes; em Manter, unidades) e o artesão (0: Automático).</summary>
        int _orderRecipe;
        OrderMode _orderMode = OrderMode.Once;
        int _orderAmount = 1;
        int _orderArtisan;

        /// <summary>O ofício e a estação da janela (null: qualquer). Os dois vazios só na fila de todas as oficinas.</summary>
        Profession? _craftFilter;
        PartKind? _stationFilter;
        Entity _workshopPart;
        string _recipeSearch = "";
        /// <summary>Só as receitas com o material de um lote no estoque.</summary>
        bool _recipesStocked;

        const string RecipesView = "Receitas", GuideView = "Como fazer", QueueView = "Pedidos";
        const string ArtisanList = "lista-artesaos", FilterList = "lista-filtro", StationList = "lista-estacao";

        /// <summary>Is the workshop window open on this trade's recipes?</summary>
        public bool CraftListed(Profession job) => WindowOpen && _windowKind == "oficina" && _craftFilter == job;
        bool InWorkshop(RecipeDef r) => Recipes.InWorkshop(r, _craftFilter, _stationFilter);

        /// <summary>Open the recipes made at one station.</summary>
        public void OpenWorkshop(Entity part)
        {
            if (!Em.Exists(part) || !Em.HasComponent<MechanicalPart>(part)) return;
            _craftFilter = null;
            _ordersBlocked = false;
            _recipeSearch = "";
            _workshopPart = part;
            _stationFilter = Em.GetComponentData<MechanicalPart>(part).Kind;
            if (Recipes.All[_orderRecipe].Station != _stationFilter.Value)
                for (int i = 0; i < Recipes.All.Length; i++)
                    if (Recipes.All[i].Station == _stationFilter.Value) { SelectOrderRecipe(i); break; }
            OpenWindow("oficina", RecipesView);
        }

        static string WorkshopName(Profession p) => p switch
        {
            Profession.Carpenter => "Carpintaria",
            Profession.Mason => "Cantaria",
            Profession.Smith => "Ferraria",
            Profession.Cook => "Cozinha",
            Profession.Weaver => "Tecelagem",
            Profession.Tanner => "Curtume",
            Profession.Engineer => "Engenharia",
            Profession.Alchemist => "Alquimia",
            _ => Professions.Name(p),
        };

        void WorkshopWindow()
        {
            // Uma oficina por vez: sem ofício nem estação (a árvore de uma receita, por exemplo), a da receita escolhida.
            if (!_craftFilter.HasValue && !_stationFilter.HasValue && _windowTab == RecipesView)
                _craftFilter = Recipes.All[_orderRecipe].Profession;
            WorkshopHeader();
            switch (_windowTab)
            {
                case GuideView: RecipeTreeTab(); break;
                case QueueView: QueueTab(); break;
                default: RecipesTab(); break;
            }
        }

        // ------------------------------------------------------------------ cabeçalho

        /// <summary>O nome da oficina, a ferramenta dela e quem trabalha nela (os rostos abrem a ficha).</summary>
        void WorkshopHeader()
        {
            EntityManager em = Em;
            var trades = new List<Profession>();
            if (_windowTab == GuideView) trades.Add(Recipes.All[_orderRecipe].Profession);
            else
                foreach (RecipeDef r in Recipes.All)
                    if (InWorkshop(r) && !trades.Contains(r.Profession)) trades.Add(r.Profession);
            bool all = _windowTab == QueueView && !_craftFilter.HasValue && !_stationFilter.HasValue;
            bool one = trades.Count == 1;
            _windowTitle.text = all ? "Todas as oficinas"
                : _stationFilter.HasValue && _windowTab != GuideView ? Capital(PartCatalog.Name(_stationFilter.Value))
                : one ? WorkshopName(trades[0]) : "Ofícios";
            if (one)
            {
                _windowIcon.Clear();
                VisualElement tool = Cozy.ProfessionIcon(trades[0], 46f);
                tool.style.marginRight = 0;
                _windowIcon.Add(tool);
            }
            if (all) return;

            var people = new List<(Entity Who, Villager Person)>();
            Entity village = Settlements.Village(em);
            foreach (Profession p in trades)
                foreach (OrderArtisans.Candidate c in OrderArtisans.Artisans(em, new RecipeDef { Profession = p }, village))
                    people.Add((c.Villager, em.GetComponentData<Villager>(c.Villager)));
            for (int i = 0; i < people.Count && i < 3; i++)
            {
                (Entity who, Villager person) = people[i];
                VisualElement face = Portraits.Element(person.VisualLook, person.Profession, 46f);
                face.style.marginRight = 8;
                face.tooltip = $"{Lives.FullName(em, who)}, {Professions.Name(person.Profession).ToLowerInvariant()} {Professions.LevelName(person.Experience)}";
                face.pickingMode = PickingMode.Position;
                face.RegisterCallback<ClickEvent>(_ => { if (Em.Exists(who)) OpenSheet(who); });
                _windowExtra.Add(face);
            }
            var text = Cozy.Column();
            text.style.marginLeft = 4;
            text.style.marginRight = 6;
            if (people.Count == 0)
            {
                string who = one ? Professions.Name(trades[0]).ToLowerInvariant() : "artesão";
                Label none = Cozy.Txt("Sem " + who, 17f, Cozy.Falta);
                none.name = "sem-artesao";
                text.Add(none);
            }
            else
            {
                string trade = one ? (people.Count == 1 ? Professions.Name(trades[0]).ToLowerInvariant() : Professions.Plural(trades[0])) : people.Count == 1 ? "artesão" : "artesãos";
                text.Add(Cozy.Txt($"{people.Count} {trade}", 17f));
                var names = new List<string>();
                foreach ((Entity _, Villager person) in people) names.Add(person.Name.ToString());
                text.Add(Cozy.Txt(names.Count <= 2 ? string.Join(" e ", names) : $"{names[0]}, {names[1]} e mais {names.Count - 2}", 14f, Cozy.CremeSuave));
            }
            _windowExtra.Add(text);
        }

        /// <summary>A altura das colunas: o que sobra entre o HUD e a barra, tirando o cabeçalho e o rodapé.</summary>
        float WorkshopHeight(float taken = 0f)
        {
            float h = _hud.layout.height;
            if (float.IsNaN(h) || h <= 0f) h = 900f;
            return Mathf.Max(360f, h - TopoLivre - BaseLivre - 14f - Cozy.AlturaCabecalho - 40f - 34f - taken);
        }

        /// <summary>O pé das telas da oficina: um texto à esquerda e um caminho à direita (pranchas: .foot).</summary>
        VisualElement WorkshopFoot(VisualElement left, string right, string name, System.Action go)
        {
            var foot = Cozy.Row(0);
            foot.name = "oficina-pe";
            foot.style.marginBottom = 0;
            foot.style.marginTop = 9;
            foot.style.height = 23;
            if (left != null) foot.Add(left);
            foot.Add(Cozy.Grow());
            var link = Cozy.Row(0);
            link.name = name;
            link.style.marginBottom = 0;
            link.pickingMode = PickingMode.Position;
            Label l = Cozy.Txt(right, 15f, Cozy.Rotulo);
            l.pickingMode = PickingMode.Ignore;
            link.Add(l);
            VisualElement arrow = Cozy.Simbolo(Cozy.Sinal.Direita, Cozy.Rotulo, 16f);
            arrow.style.marginLeft = 10;
            link.Add(arrow);
            link.RegisterCallback<PointerEnterEvent>(_ => l.style.color = Cozy.Creme);
            link.RegisterCallback<PointerLeaveEvent>(_ => l.style.color = Cozy.Rotulo);
            link.RegisterCallback<ClickEvent>(_ => { Sounds.Ui("click", 0.3f); go(); });
            foot.Add(link);
            return foot;
        }

        /// <summary>Um clique fora da lista de escolha a fecha (e segue para onde foi).</summary>
        void CloseOutside(VisualElement root, VisualElement list, VisualElement opener, string key)
        {
            root.RegisterCallback<PointerDownEvent>(e =>
            {
                var at = e.target as VisualElement;
                if (at == null || at == list || list.Contains(at) || at == opener || opener.Contains(at)) return;
                Keep(key, false);
                list.style.display = DisplayStyle.None;
            }, TrickleDown.TrickleDown);
        }

        static ScrollView InnerScroll(string name)
        {
            var scroll = new ScrollView(ScrollViewMode.Vertical) { name = name };
            scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            Cozy.StyleScroll(scroll);
            scroll.style.flexGrow = 1;
            scroll.style.flexShrink = 1;
            scroll.style.minHeight = 0;
            return scroll;
        }

        // ------------------------------------------------------------------ receitas e pedido

        void RecipesTab()
        {
            EntityManager em = Em;
            var columns = Cozy.Row(0);
            columns.name = "oficina-colunas";
            columns.style.marginBottom = 0;
            columns.style.alignItems = Align.Stretch;
            columns.style.height = WorkshopHeight();
            StationControls(em, columns);

            VisualElement left = RecipeGrid(em, columns);
            left.style.width = 360;
            left.style.flexShrink = 0;
            left.style.marginRight = 12;
            columns.Add(left);

            var foot = Cozy.Row(0);
            foot.name = "oficina-falta";
            foot.style.marginBottom = 0;
            foot.style.flexShrink = 1;
            VisualElement center = OrderCard(em, columns, foot);
            center.style.flexGrow = 1;
            center.style.flexShrink = 1;
            center.style.flexBasis = 0;
            center.style.minWidth = 0;
            center.style.marginRight = 12;
            columns.Add(center);

            VisualElement right = QueueCard(em);
            right.style.width = 375;
            right.style.flexShrink = 0;
            columns.Add(right);
            Add(columns);
            Add(WorkshopFoot(foot, "Ver estoque", "ver-estoque", () => SelectTab("Estoque")));
        }

        /// <summary>Aberta de uma oficina do mundo: mover, guardar, excluir e de quem ela é, no cabeçalho.</summary>
        void StationControls(EntityManager em, VisualElement root)
        {
            if (!_stationFilter.HasValue || !em.HasComponent<MechanicalPart>(_workshopPart)) return;
            int before = _windowBody.contentContainer.childCount;
            PartActions(_workshopPart);
            if (_windowBody.contentContainer.childCount == before) return;
            VisualElement band = _windowBody.contentContainer[before];
            band.name = "oficina-estacao";
            band.style.marginBottom = 0;
            band.style.marginRight = 18;
            band.style.flexWrap = Wrap.NoWrap;
            _windowExtra.Insert(0, band);
            Entity station = _workshopPart;
            MechanicalPart part = em.GetComponentData<MechanicalPart>(station);
            if (!MechanicsSystem.IsBuilt(em, station)) return;
            var who = new List<(int Id, string Name)> { (0, "Livre") };
            using (var q = em.CreateEntityQuery(typeof(Villager)))
            using (var residents = q.ToComponentDataArray<Villager>(Allocator.Temp))
                foreach (Villager person in residents)
                    if (!person.IsTrader && !person.Retired && System.Array.Exists(Recipes.All, r => r.Station == part.Kind && r.Profession == person.Profession))
                        who.Add((person.Id, person.Name.ToString()));
            int now = Mathf.Max(0, who.FindIndex(w => w.Id == part.OwnerId));
            bool open = Kept(StationList, false);
            Label use = Cozy.Txt("Quem usa", 14f, Cozy.CremeSuave);
            use.style.marginLeft = 14;
            use.style.marginRight = 7;
            band.Add(use);
            Button pick = Cozy.BotaoGuia(who[now].Name, () => { Keep(StationList, !Kept(StationList, false)); RenderWindow(); }, depois: open ? Cozy.Sinal.Cima : Cozy.Sinal.Baixo, altura: 34f, tamanho: 14f);
            pick.name = "estacao-uso";
            band.Add(pick);
            if (!open) return;
            // Por cima da janela inteira: o corpo cobriria uma lista que descesse do cabeçalho.
            ScrollView list = Cozy.ListaEscolha(false, 320f);
            list.name = "estacao-lista";
            list.style.right = StyleKeyword.Auto;
            list.style.width = 230;
            list.style.visibility = Visibility.Hidden;
            foreach ((int id, string name) in who)
            {
                VisualElement option = Cozy.Opcao(new VisualElement(), name, null, id == part.OwnerId ? Cozy.Simbolo(Cozy.Sinal.Certo, Cozy.Ganho, 16f) : null, id == part.OwnerId, () =>
                {
                    Recipes.AssignStation(Em, station, id);
                    Keep(StationList, false);
                    RenderWindow();
                });
                option.name = "estacao-de-" + id;
                list.Add(option);
            }
            _windowOverlay.Add(list);
            pick.RegisterCallback<GeometryChangedEvent>(_ =>
            {
                Rect at = _windowOverlay.WorldToLocal(pick.worldBound);
                list.style.left = at.xMin;
                list.style.top = at.yMax + 3f;
                list.style.visibility = Visibility.Visible;
            });
            CloseOutside(root, list, pick, StationList);
        }

        /// <summary>Os grupos da grade: os do estoque, com as armas e proteções juntas, como na prancha.</summary>
        static string RecipeGroup(Item item)
        {
            if (ItemSheets.Of(item).Gear is ItemGear.Weapon or ItemGear.Clothing or ItemGear.Ammo) return "Armas e proteção";
            ItemKind kind = ItemKinds.Of(item);
            return kind == ItemKind.Tool ? "Ferramentas" : ItemKinds.Name(kind);
        }

        /// <summary>Armas, ferramentas e o resto na ordem dos tipos do estoque.</summary>
        static int GroupPlace(string group)
        {
            if (group == RecipeGroup(Item.Sword)) return -2;
            if (group == RecipeGroup(Item.Saw)) return -1;
            foreach (ItemKind kind in ItemKinds.All) if (group == ItemKinds.Name(kind)) return (int)kind;
            return ItemKinds.All.Length;
        }

        static bool Stocked(in RecipeDef r, in ColonyStock stock) =>
            stock.Get(r.In1) >= r.N1 && (r.N2 <= 0 || stock.Get(r.In2) >= r.N2) && (!r.Alchemy || stock.Get(Item.Flask) >= r.OutCount);

        VisualElement RecipeGrid(EntityManager em, VisualElement root)
        {
            ColonyStock stock = Colony.Stock(em);
            var card = Cozy.Cartao(14f);
            card.name = "oficina-receitas";
            TypeBox search = SearchBox(_recipeSearch, "Buscar receita", 326f, typed =>
            {
                _recipeSearch = typed;
                _typingSearch = true;
                RenderWindow();
            }, 44f);
            search.name = "recipe-search";
            search.style.backgroundColor = Cozy.PocoFundo;
            search.style.marginBottom = 12;
            // The list is drawn anew as one types: the new box keeps the keyboard.
            if (_typingSearch) { _typingSearch = false; search.schedule.Execute(() => search.Type()); }
            card.Add(search);

            var groups = new List<string>();
            var inGroup = new Dictionary<string, List<int>>();
            bool Matches(int i) => InWorkshop(Recipes.All[i])
                && (!_recipesStocked || Stocked(Recipes.All[i], stock))
                && (string.IsNullOrWhiteSpace(_recipeSearch) || MatchesRecipe(Recipes.All[i], _recipeSearch.Trim()));
            int first = -1;
            for (int i = 0; i < Recipes.All.Length; i++)
            {
                if (!Matches(i)) continue;
                if (first < 0) first = i;
                string g = RecipeGroup(Recipes.All[i].Out);
                if (!inGroup.TryGetValue(g, out List<int> list)) { groups.Add(g); inGroup[g] = list = new List<int>(); }
                list.Add(i);
            }
            groups.Sort((a, b) => GroupPlace(a).CompareTo(GroupPlace(b)));
            // Sem nada achado, o pedido do centro continua o que estava (se for desta oficina).
            if (first >= 0 && !Matches(_orderRecipe)) SelectOrderRecipe(first);
            else if (first < 0 && !InWorkshop(Recipes.All[_orderRecipe]))
                for (int i = 0; i < Recipes.All.Length; i++) if (InWorkshop(Recipes.All[i])) { SelectOrderRecipe(i); break; }

            ScrollView scroll = InnerScroll("rolagem-receitas");
            card.Add(scroll);
            if (first < 0)
            {
                Label none = Cozy.Txt(_recipesStocked && string.IsNullOrWhiteSpace(_recipeSearch) ? "Falta material para todas." : "Nenhuma receita encontrada.", 16f, Cozy.CremeSuave, wrap: true);
                none.name = "receitas-vazio";
                scroll.Add(none);
            }
            foreach (string g in groups)
            {
                scroll.Add(Cozy.Heading(g, 18f, Cozy.Hex(0xFFDA8F)));
                var cells = Cozy.Row(0);
                cells.style.flexWrap = Wrap.Wrap;
                cells.style.marginTop = 4;
                cells.style.marginBottom = 9;
                foreach (int i in inGroup[g])
                {
                    int index = i;
                    RecipeDef r = Recipes.All[i];
                    bool chosen = _orderRecipe == i;
                    VisualElement cell = Cozy.Tile(73f, 70f, () => { SelectOrderRecipe(index); _recipePath.Clear(); _recipeOwner = Entity.Null; RenderWindow(); },
                        chosen, off: !Recipes.ForVillage(em, i), fill: chosen ? (Color?)null : Cozy.CelulaFundo);
                    cell.style.marginRight = cell.style.marginBottom = 5;
                    VisualElement icon = Cozy.ItemIcon(r.Out, 50f);
                    icon.style.marginRight = 0;
                    cell.Add(icon);
                    cell.name = "recipe-" + r.Out;
                    cell.tooltip = RecipeDetails(em, i, r);
                    cells.Add(cell);
                }
                scroll.Add(cells);
            }

            // O filtro no pé da coluna.
            var filter = Cozy.Row(0);
            filter.name = "recipe-filter";
            filter.style.marginBottom = 0;
            filter.style.marginTop = 6;
            filter.style.height = 30;
            filter.style.flexShrink = 0;
            filter.pickingMode = PickingMode.Position;
            bool open = Kept(FilterList, false);
            filter.Add(Cozy.Txt(_recipesStocked ? "Com material no estoque" : "Todas as receitas", 17f));
            filter.Add(Cozy.Grow());
            filter.Add(Cozy.Simbolo(open ? Cozy.Sinal.Cima : Cozy.Sinal.Baixo, Cozy.Creme, 10f));
            filter.RegisterCallback<ClickEvent>(_ => { Sounds.Ui("click", 0.3f); Keep(FilterList, !Kept(FilterList, false)); RenderWindow(); });
            card.Add(filter);
            if (open)
            {
                ScrollView options = Cozy.ListaEscolha(true, 150f);
                options.name = "lista-receitas";
                void Option(string name, bool stocked)
                {
                    VisualElement o = Cozy.Opcao(new VisualElement(), name, null, _recipesStocked == stocked ? Cozy.Simbolo(Cozy.Sinal.Certo, Cozy.Ganho, 16f) : null, _recipesStocked == stocked, () =>
                    {
                        _recipesStocked = stocked;
                        Keep(FilterList, false);
                        RenderWindow();
                    });
                    o.name = stocked ? "receitas-com-material" : "receitas-todas";
                    options.Add(o);
                }
                Option("Todas as receitas", false);
                Option("Com material no estoque", true);
                filter.Add(options);
                options.RegisterCallback<ClickEvent>(e => e.StopPropagation());
                CloseOutside(root, options, filter, FilterList);
            }
            return card;
        }

        static string RecipeDetails(EntityManager em, int index, RecipeDef recipe)
        {
            string input = ItemCatalog.CountName(recipe.In1, recipe.N1);
            if (recipe.N2 > 0) input += $" + {ItemCatalog.CountName(recipe.In2, recipe.N2)}";
            string text = $"{recipe.Name}\n{input} → {ItemCatalog.CountName(recipe.Out, recipe.OutCount)}";
            if (recipe.MinLevel > 0) text += $"\nPede {Professions.Name(recipe.Profession).ToLowerInvariant()} {TradeLevels.Name(recipe.MinLevel)}";
            if (!Recipes.ForVillage(em, index)) text += "\n" + Capital(Recipes.Missing(em, index)) + ".";
            return text;
        }

        /// <summary>O nome curto de uma quantidade: "3 espadas", sem "de ferro".</summary>
        static string ShortCount(Item item, int count)
        {
            string name = ItemCatalog.CountName(item, count);
            foreach (string cut in new[] { " de ", " do ", " da " })
            {
                int at = name.IndexOf(cut, System.StringComparison.Ordinal);
                if (at > 0) name = name.Substring(0, at);
            }
            return name;
        }

        static string ShortName(Item item)
        {
            string one = ShortCount(item, 1);
            int space = one.IndexOf(' ');
            return space > 0 ? one.Substring(space + 1) : one;
        }

        /// <summary>Quantos lotes o pedido em preparo pede agora (em Manter, os que faltam para a conta; no mínimo um).</summary>
        static int BatchesFor(in RecipeDef r, OrderMode mode, int amount, in ColonyStock stock) => mode switch
        {
            OrderMode.Once => Mathf.Max(1, amount),
            OrderMode.KeepStock => Mathf.Max(1, (amount - stock.Get(r.Out) + r.OutCount - 1) / r.OutCount),
            _ => 1,
        };

        static List<(Item Item, int Each)> InputsOf(in RecipeDef r)
        {
            var list = new List<(Item, int)> { (r.In1, r.N1) };
            if (r.N2 > 0) list.Add((r.In2, r.N2));
            if (r.Alchemy) list.Add((Item.Flask, r.OutCount)); // H4-2: um frasco por dose
            return list;
        }

        /// <summary>O pedido em preparo. <paramref name="foot"/> recebe o que falta para ele.</summary>
        VisualElement OrderCard(EntityManager em, VisualElement root, VisualElement foot)
        {
            int index = _orderRecipe;
            RecipeDef def = Recipes.All[index];
            ColonyStock stock = Colony.Stock(em);
            Entity village = Settlements.Village(em);
            bool potionRecipe = Alchemy.Of(def.Out, out Potion potion) && def.Alchemy;
            var card = Cozy.Cartao(14f);
            card.name = "oficina-pedido";

            ScrollView top = InnerScroll("rolagem-pedido");
            card.Add(top);
            var head = Cozy.Row(0);
            head.style.marginBottom = 4;
            VisualElement picture = Cozy.Vitrine(def.Out, potionRecipe ? 82f : 94f);
            picture.style.marginRight = 13;
            picture.tooltip = PiecesNote(em, village, def.Out).TrimStart('\n');
            head.Add(picture);
            var about = Cozy.Column();
            about.style.flexGrow = 1;
            about.style.flexShrink = 1;
            about.style.flexBasis = 0;
            about.style.minWidth = 0;
            Label name = Cozy.Curto(Cozy.Heading(def.Name, 23f));
            name.name = "recipe-name";
            name.tooltip = def.Name;
            about.Add(name);
            string where = def.Forged ? "Forja e bigorna" : Capital(PartCatalog.Name(def.Station));
            Label timing = Cozy.Curto(Cozy.Txt($"{where} · {def.Seconds.ToString("0.#", PtBr)} s" + (def.Station == PartKind.Millstone ? " · até 3× com energia" : ""), 16f));
            timing.tooltip = "Tempo de trabalho por lote, sem contar buscar o material.";
            timing.pickingMode = PickingMode.Position;
            about.Add(timing);
            var facts = Cozy.Row(0);
            facts.style.marginBottom = 0;
            facts.style.marginTop = 2;
            string have = $"{stock.Get(def.Out)} no estoque" + (def.OutCount > 1 ? $" · {def.OutCount} por lote" : "") + (def.MinLevel > 0 ? $" · pede {TradeLevels.Name(def.MinLevel)}" : "");
            Label kept = Cozy.Curto(Cozy.Txt(have, 14f, Cozy.CremeSuave));
            kept.style.flexGrow = 1;
            kept.tooltip = picture.tooltip;
            kept.pickingMode = PickingMode.Position;
            facts.Add(kept);
            Button guide = Cozy.BotaoGuia("Como fazer", () => ShowRecipeTree(_orderRecipe), altura: 30f, tamanho: 14f);
            guide.name = "recipe-guide";
            guide.style.marginLeft = 8;
            facts.Add(guide);
            about.Add(facts);
            head.Add(about);
            top.Add(head);
            if (potionRecipe)
            {
                // Na largura toda, embaixo do retrato: cabe numa linha, e sobra altura para "Por grupo".
                Label effect = Cozy.Txt(Capital(Alchemy.Effect(potion)), 14f, Cozy.Ganho, wrap: true);
                effect.name = "potion-effect";
                effect.style.marginBottom = 4;
                top.Add(effect);
            }

            var ingredients = Cozy.Column();
            ingredients.name = "recipe-ingredients";
            ingredients.style.marginBottom = 8;
            top.Add(ingredients);
            if (potionRecipe) top.Add(PotionUse(em, potion));

            // Quem faz.
            List<OrderArtisans.Candidate> able = OrderArtisans.Candidates(em, def, village);
            if (_orderArtisan != 0 && !able.Exists(c => c.Id == _orderArtisan)) _orderArtisan = 0; // não pode mais: volta a Automático antes de pedir
            VisualElement maker = ArtisanBox(em, def, village, _orderArtisan, root, (id, _) => _orderArtisan = id);
            maker.style.marginBottom = 10;
            card.Add(maker);

            // Como: fazer, manter, repetir.
            var modes = Cozy.Row(0);
            modes.style.marginBottom = 10;
            modes.style.flexShrink = 0;
            (OrderMode Mode, string Label, string Tip)[] ways =
            {
                (OrderMode.Once, "Fazer", "Faz a quantidade pedida e termina."),
                (OrderMode.KeepStock, "Manter", "Faz mais sempre que o estoque fica abaixo da quantidade."),
                (OrderMode.Repeat, "Repetir", "Faz um lote atrás do outro até você parar."),
            };
            for (int i = 0; i < ways.Length; i++)
            {
                (OrderMode m, string label, string tip) = ways[i];
                VisualElement way = Cozy.Aba(label, null, _orderMode == m, () => { _orderMode = m; RenderWindow(); });
                way.name = "order-mode-" + m;
                way.tooltip = tip;
                way.style.height = 42;
                way.style.flexBasis = 0;
                if (i == ways.Length - 1) way.style.marginRight = 0;
                modes.Add(way);
            }
            card.Add(modes);

            var last = Cozy.Row(0);
            last.style.marginBottom = 0;
            last.style.flexShrink = 0;
            Button order = Cozy.BotaoGuia("Pedir", () =>
            {
                Entity made = ProductionApi.AddOrder(Em, index, _orderMode, _orderAmount);
                if (_orderArtisan != 0) OrderArtisans.Reserve(Em, made, _orderArtisan);
                _queueSelected = made;
                RenderWindow();
            }, Cozy.BotaoTipo.Confirmar, ligado: Recipes.ForVillage(em, index));
            order.name = "add-production-order";
            Label orderText = order.Q<Label>();

            void Count()
            {
                ColonyStock now = Colony.Stock(Em);
                int batches = BatchesFor(def, _orderMode, _orderAmount, now);
                List<(Item Item, int Each)> inputs = InputsOf(def);
                ingredients.Clear();
                bool side = inputs.Count > 2; // três cabem lado a lado, sem rolar
                ingredients.style.flexDirection = side ? FlexDirection.Row : FlexDirection.Column;
                ingredients.style.marginTop = side ? 8 : 0;
                foreach ((Item item, int each) in inputs)
                {
                    string per = $"{each} por {(def.OutCount > 1 ? "lote" : ShortName(def.Out))}";
                    ingredients.Add(side ? Cozy.CelulaIngrediente(item, per, each * batches, now.Get(item)) : Cozy.LinhaIngrediente(item, per, each * batches, now.Get(item)));
                }
                orderText.text = _orderMode switch
                {
                    OrderMode.Once => $"Pedir {ShortCount(def.Out, _orderAmount * def.OutCount)}",
                    OrderMode.KeepStock => $"Manter {ShortCount(def.Out, _orderAmount)}",
                    _ => "Repetir sem parar",
                };
                OrderShortage(Em, foot, index, def, batches, now);
            }

            if (_orderMode == OrderMode.Repeat)
                last.Add(Cozy.Txt("Um lote por vez", 16f, Cozy.CremeSuave));
            else
            {
                Button less = Cozy.BotaoGuia("−", () => { _orderAmount = Mathf.Max(1, _orderAmount - 1); RenderWindow(); }, ligado: _orderAmount > 1, tamanho: 20f);
                less.name = "recipe-less";
                last.Add(less);
                var n = new TypeBox(_orderAmount.ToString(), 2) { name = "recipe-amount" };
                n.style.width = 52;
                n.style.height = 38;
                n.style.marginLeft = n.style.marginRight = 7;
                n.style.alignItems = Align.Center;
                n.Changed += text =>
                {
                    if (int.TryParse(text, out int value)) _orderAmount = Mathf.Clamp(value, 1, 99);
                    Count();
                };
                n.RegisterCallback<FocusOutEvent>(_ => n.value = _orderAmount.ToString());
                last.Add(n);
                Button more = Cozy.BotaoGuia("+", () => { _orderAmount = Mathf.Min(99, _orderAmount + 1); RenderWindow(); }, ligado: _orderAmount < 99, tamanho: 20f);
                more.name = "recipe-more";
                last.Add(more);
                if (def.OutCount > 1 || _orderMode == OrderMode.KeepStock)
                {
                    Label unit = Cozy.Txt(_orderMode == OrderMode.KeepStock ? "no estoque" : _orderAmount == 1 ? "lote" : "lotes", 15f, Cozy.CremeSuave);
                    unit.style.marginLeft = 9;
                    last.Add(unit);
                }
            }
            last.Add(Cozy.Grow());
            last.Add(order);
            card.Add(last);
            Count();
            return card;
        }

        /// <summary>No pé: o que impede a receita ou quanto material falta para o pedido inteiro.</summary>
        static void OrderShortage(EntityManager em, VisualElement foot, int index, in RecipeDef def, int batches, in ColonyStock stock)
        {
            foot.Clear();
            var missing = new List<string>();
            int units = 0;
            foreach ((Item item, int each) in InputsOf(def))
            {
                int lacks = each * batches - stock.Get(item);
                if (lacks <= 0) continue;
                missing.Add(ItemCatalog.CountName(item, lacks));
                units += lacks;
            }
            string why = Recipes.Missing(em, index);
            if (why != null)
            {
                Label reason = Cozy.Txt(Capital(why) + ".", 15f, Cozy.Falta);
                reason.name = "recipe-blocked";
                foot.Add(reason);
                return;
            }
            if (missing.Count == 0) return;
            foot.Add(Cozy.Txt($"Para {ShortCount(def.Out, batches * def.OutCount)}, {(units == 1 ? "falta" : "faltam")}", 15f, Cozy.Rotulo));
            string list = missing.Count == 1 ? missing[0] : string.Join(", ", missing.GetRange(0, missing.Count - 1)) + " e " + missing[missing.Count - 1];
            Label what = Cozy.Txt(list, 15f, Cozy.Falta);
            what.name = "recipe-short";
            what.style.marginLeft = 5;
            foot.Add(what);
        }

        /// <summary>H4-2: o efeito, a regra de uso e a reserva mínima da poção.</summary>
        VisualElement PotionUse(EntityManager em, Potion potion)
        {
            var box = Cozy.Row(0);
            box.name = "potion-use";
            box.style.marginBottom = 2;
            box.style.flexWrap = Wrap.Wrap; // uma regra comprida desce a reserva para a linha de baixo
            Label use = Cozy.Txt("Uso", 15f, Cozy.CremeSuave);
            use.style.marginRight = 7;
            box.Add(use);
            Button rule = Cozy.BotaoGuia(Alchemy.RuleName(Alchemy.Rule(em, potion)), () => { Alchemy.NextRule(Em, potion); RenderWindow(); }, altura: 28f, tamanho: 14f);
            rule.name = "potion-rule";
            box.Add(rule);
            box.Add(Cozy.Grow());
            int reserve = Alchemy.Reserve(em, potion);
            Label save = Cozy.Txt("Guardar", 15f, Cozy.CremeSuave);
            save.style.marginRight = 7;
            box.Add(save);
            box.Add(Cozy.BotaoGuia("−", () => { Alchemy.SetReserve(Em, potion, reserve - 1); RenderWindow(); }, altura: 28f, ligado: reserve > 0));
            Label n = Cozy.Txt(reserve.ToString(), 16f);
            n.style.minWidth = 30;
            n.style.unityTextAlign = TextAnchor.MiddleCenter;
            box.Add(n);
            box.Add(Cozy.BotaoGuia("+", () => { Alchemy.SetReserve(Em, potion, reserve + 1); RenderWindow(); }, altura: 28f));
            if (!GroupPotions.Useful(potion)) return box;
            // Quantas doses cada grupo que sai leva (ataque, ajuda, socorro, reforço, escolta e expedição).
            int perGroup = Alchemy.PerGroup(em, potion);
            var road = Cozy.Row(0);
            road.name = "potion-group";
            road.tooltip = "Doses que cada grupo leva: ataque, ajuda, socorro, reforço, escolta e expedição";
            Label take = Cozy.Txt("Por grupo", 15f, Cozy.CremeSuave);
            take.style.marginLeft = 14;
            take.style.marginRight = 7;
            road.Add(take);
            road.Add(Cozy.BotaoGuia("−", () => { Alchemy.SetPerGroup(Em, potion, perGroup - 1); RenderWindow(); }, altura: 28f, ligado: perGroup > 0));
            Label each = Cozy.Txt(perGroup.ToString(), 16f);
            each.style.minWidth = 30;
            each.style.unityTextAlign = TextAnchor.MiddleCenter;
            road.Add(each);
            road.Add(Cozy.BotaoGuia("+", () => { Alchemy.SetPerGroup(Em, potion, perGroup + 1); RenderWindow(); }, altura: 28f));
            box.Add(road);
            return box;
        }

        // ------------------------------------------------------------------ quem faz

        /// <summary>A chance de cada qualidade com qualquer um dos aptos: do pior ao melhor.</summary>
        static VisualElement ChanceRange(List<OrderArtisans.Candidate> able)
        {
            var row = Cozy.Row(0);
            row.name = "chances-faixa";
            row.style.marginBottom = 0;
            row.style.justifyContent = Justify.SpaceBetween;
            for (int q = 0; q < able[0].Chances.Length; q++)
            {
                int low = 100, high = 0;
                foreach (OrderArtisans.Candidate c in able)
                {
                    int pct = Mathf.RoundToInt(c.Chances[q] * 100f);
                    low = Mathf.Min(low, pct);
                    high = Mathf.Max(high, pct);
                }
                var quality = (CraftQuality)q;
                var one = Cozy.Column();
                one.Add(Cozy.Txt(Cozy.NomeQualidade(quality), 14f, Cozy.CorQualidade(quality)));
                one.Add(Cozy.Txt($"{(low == high ? low.ToString() : $"{low} a {high}")}%", 14f, Cozy.CorQualidade(quality)));
                row.Add(one);
            }
            return row;
        }

        static VisualElement GearFace(float size)
        {
            var box = new VisualElement { pickingMode = PickingMode.Ignore };
            box.style.width = box.style.height = size;
            box.style.alignItems = Align.Center;
            box.style.justifyContent = Justify.Center;
            box.style.flexShrink = 0;
            box.Add(Cozy.Icon("icons/engrenagem", Color.white, size * 0.82f));
            return box;
        }

        static string LevelLine(int level) => $"{Capital(TradeLevels.Name(level))} · Nível {level + 1}";

        /// <summary>
        /// Quem faz (oficios-auto, oficios-mestre): Automático com a faixa de chances, ou o artesão
        /// escolhido com o nível e a chance de cada qualidade nas mãos dele. "Escolher" abre a lista
        /// (oficios-escolha): os aptos com a chance de épica, e apagados os que ainda não têm nível.
        /// </summary>
        VisualElement ArtisanBox(EntityManager em, RecipeDef r, Entity place, int chosen, VisualElement root, System.Action<int, string> choose, string chosenName = null)
        {
            string trade = Professions.Name(r.Profession).ToLowerInvariant();
            List<OrderArtisans.Candidate> all = OrderArtisans.Artisans(em, r, place);
            List<OrderArtisans.Candidate> able = OrderArtisans.Candidates(em, r, place);
            int at = able.FindIndex(c => c.Id == chosen);
            bool open = Kept(ArtisanList, false) && all.Count > 0;
            var box = Cozy.Poco(11f);
            box.name = "oficina-artesao";
            var line = Cozy.Row(0);
            line.style.marginBottom = 0;
            VisualElement face;
            string title, note;
            Color noteColor = Cozy.CremeSuave;
            if (at >= 0)
            {
                Villager v = em.GetComponentData<Villager>(able[at].Villager);
                face = Portraits.Element(v.VisualLook, v.Profession, 48f);
                title = Lives.FullName(em, able[at].Villager);
                note = LevelLine(able[at].Level);
            }
            else if (chosen != 0)
            {
                // Reservado a quem não pode mais: ninguém o substitui em silêncio.
                face = GearFace(48f);
                title = string.IsNullOrEmpty(chosenName) ? "Artesão reservado" : chosenName;
                note = "Não pode mais fazer este pedido";
                noteColor = Cozy.Falta;
            }
            else
            {
                face = GearFace(48f);
                title = "Automático";
                note = able.Count > 0 ? $"Primeiro {trade} disponível"
                    : all.Count > 0 ? $"Nenhum {trade} {TradeLevels.Name(r.MinLevel)}" : $"Nenhum {trade}";
                if (able.Count == 0) noteColor = Cozy.Falta;
            }
            face.style.marginRight = 12;
            line.Add(face);
            var text = Cozy.Column();
            text.style.flexGrow = 1;
            text.style.flexShrink = 1;
            text.style.flexBasis = 0;
            text.style.minWidth = 0;
            Label who = Cozy.Curto(Cozy.Txt(title, 17f));
            who.name = "artesao-nome";
            text.Add(who);
            text.Add(Cozy.Curto(Cozy.Txt(note, 14f, noteColor)));
            line.Add(text);
            Button pick;
            if (all.Count > 0)
            {
                pick = Cozy.BotaoGuia("Escolher", () => { Keep(ArtisanList, !Kept(ArtisanList, false)); RenderWindow(); }, depois: open ? Cozy.Sinal.Cima : Cozy.Sinal.Baixo);
                pick.name = "artesao-escolher";
            }
            else
            {
                int index = System.Array.IndexOf(Recipes.All, r);
                pick = Cozy.BotaoGuia("Quem pode ser", () => ShowRecipeTree(index));
                pick.name = "artesao-quem";
            }
            pick.style.marginLeft = 8;
            line.Add(pick);
            box.Add(line);
            if (CraftQualities.Applies(r) && able.Count > 0 && (at >= 0 || chosen == 0))
            {
                VisualElement odds = at >= 0 ? Cozy.Chances(able[at].Chances) : able.Count == 1 ? Cozy.Chances(able[0].Chances) : ChanceRange(able);
                odds.style.marginTop = 6;
                box.Add(odds);
            }
            if (!open) return box;

            ScrollView list = Cozy.ListaEscolha(true, 262f);
            list.name = "artesao-lista";
            list.style.marginBottom = 4;
            void Pick(int id, string name)
            {
                choose(id, name);
                Keep(ArtisanList, false);
                RenderWindow();
            }
            VisualElement auto = Cozy.Opcao(GearFace(44f), "Automático", $"Primeiro {trade} disponível",
                chosen == 0 ? Cozy.Simbolo(Cozy.Sinal.Certo, Cozy.Ganho, 18f) : null, chosen == 0, () => Pick(0, null));
            auto.name = "artesao-auto";
            list.Add(auto);
            foreach (OrderArtisans.Candidate c in all)
            {
                OrderArtisans.Candidate one = c;
                bool can = c.Level >= r.MinLevel;
                Villager v = em.GetComponentData<Villager>(c.Villager);
                VisualElement right = null;
                if (!can) right = Cozy.Txt("Pede " + TradeLevels.Name(r.MinLevel), 15f, Cozy.Falta);
                else if (c.Chances.Length > 0) right = Cozy.Txt($"{Mathf.RoundToInt(c.Chances[(int)CraftQuality.Epic] * 100f)}% épica", 16f, Cozy.CorQualidade(CraftQuality.Epic));
                else if (c.Id == chosen) right = Cozy.Simbolo(Cozy.Sinal.Certo, Cozy.Ganho, 18f);
                VisualElement option = Cozy.Opcao(Portraits.Element(v.VisualLook, v.Profession, 42f), Lives.FullName(em, c.Villager), Capital(TradeLevels.Name(c.Level)),
                    right, c.Id == chosen, can ? () => Pick(one.Id, one.Name) : (System.Action)null);
                option.name = "artesao-" + c.Id;
                if (can && c.Chances.Length > 0) option.tooltip = ChancesText(c.Chances);
                list.Add(option);
            }
            box.Add(list);
            CloseOutside(root, list, pick, ArtisanList);
            return box;
        }

        static string ChancesText(float[] chances)
        {
            var sb = new StringBuilder();
            for (int q = 0; q < chances.Length; q++)
                sb.Append(q == 0 ? "" : " · ").Append($"{Cozy.NomeQualidade((CraftQuality)q)} {Mathf.RoundToInt(chances[q] * 100f)}%");
            return sb.ToString();
        }
    }
}
