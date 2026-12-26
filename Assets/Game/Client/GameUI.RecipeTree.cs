using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    public partial class GameUI
    {
        readonly Stack<int> _recipePath = new Stack<int>();
        Entity _recipeOwner;
        Profession _recipeTrade;

        static bool MatchesRecipe(RecipeDef recipe, string text)
        {
            bool Has(string name) => PtBr.CompareInfo.IndexOf(name, text,
                System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace) >= 0;
            return Has(recipe.Name) || Has(ItemCatalog.Name(recipe.Out)) ||
                Has(Professions.Name(recipe.Profession)) || Has(PartCatalog.Name(recipe.Station));
        }

        void SelectOrderRecipe(int index)
        {
            if (_orderRecipe != index) _orderAmount = 1;
            _orderRecipe = index;
        }

        void ShowEquipmentGuide(Item item)
        {
            int recipe = Recipes.Making(item);
            if (recipe >= 0) ShowRecipeTree(recipe);
        }

        void ShowRecipeTree(int index, Entity owner = default, Profession trade = default)
        {
            _recipePath.Clear();
            _recipeOwner = owner;
            _recipeTrade = trade;
            if (!InWorkshop(Recipes.All[index])) { _stationFilter = null; _craftFilter = null; }
            _recipeSearch = "";
            SelectOrderRecipe(index);
            OpenWindow("oficina", GuideView);
        }

        void RecipeTreeTab()
        {
            EntityManager em = Em;
            ColonyStock stock = Colony.Stock(em);
            int index = _orderRecipe;
            RecipeDef root = Recipes.All[index];
            void Navigate(int next)
            {
                SelectOrderRecipe(next);
                if (!InWorkshop(Recipes.All[next])) { _stationFilter = null; _craftFilter = null; }
                _recipeSearch = "";
                _scrollOf = null; // outra receita: do topo
                RenderWindow();
            }
            Button Link(string label, int next)
            {
                Button link = Cozy.BotaoGuia(label, () => { _recipePath.Push(index); Navigate(next); }, altura: 30f, tamanho: 14f);
                link.name = "source-" + Recipes.All[next].Out;
                return link;
            }

            var columns = Cozy.Row(0);
            columns.name = "oficina-colunas";
            columns.style.marginBottom = 0;
            columns.style.alignItems = Align.Stretch;
            columns.style.height = WorkshopHeight();

            // À esquerda: a peça e o material de um lote, até o que se colhe ou minera.
            var left = Cozy.Cartao(14f);
            left.name = "guia-materiais";
            left.style.flexGrow = 1;
            left.style.flexShrink = 1;
            left.style.flexBasis = 0;
            left.style.minWidth = 0;
            left.style.marginRight = 14;
            columns.Add(left);
            var head = Cozy.Row(0);
            head.style.marginBottom = 8;
            head.style.flexShrink = 0;
            VisualElement picture = Cozy.Vitrine(root.Out, 82f);
            picture.style.marginRight = 13;
            head.Add(picture);
            var about = Cozy.Column();
            about.style.flexGrow = 1;
            about.style.flexShrink = 1;
            about.style.flexBasis = 0;
            about.style.minWidth = 0;
            about.Add(Cozy.Curto(Cozy.Heading(root.Name, 23f)));
            about.Add(Cozy.Txt($"{ItemCatalog.CountName(root.Out, root.OutCount)} por lote · {root.Seconds.ToString("0.#", PtBr)} s", 16f));
            about.Add(Cozy.Txt($"{stock.Get(root.Out)} no estoque", 14f, Cozy.CremeSuave));
            head.Add(about);
            if (_recipePath.Count > 0)
                head.Add(Cozy.BotaoGuia("Voltar", () => Navigate(_recipePath.Pop()), antes: Cozy.Sinal.Esquerda));
            else if (_recipeOwner != Entity.Null && em.HasComponent<Villager>(_recipeOwner))
                head.Add(Cozy.BotaoGuia(Professions.Name(_recipeTrade), () =>
                {
                    _sheetOf = ColonyRenderSystem.Selected = _recipeOwner;
                    _jobPick = _recipeTrade;
                    _jobGrid = true;
                    OpenWindow("ficha");
                }, antes: Cozy.Sinal.Esquerda));
            left.Add(head);
            var others = Cozy.Row(0);
            others.style.flexWrap = Wrap.Wrap;
            others.style.marginBottom = 0;
            others.style.flexShrink = 0;
            for (int i = 0; i < Recipes.All.Length; i++)
            {
                if (i == index || Recipes.All[i].Out != root.Out || !Recipes.ForVillage(em, i)) continue;
                int alternative = i;
                Button swap = Cozy.BotaoGuia("Também: " + Recipes.All[i].Name, () => Navigate(alternative), altura: 30f, tamanho: 14f);
                swap.style.marginRight = swap.style.marginBottom = 7;
                others.Add(swap);
            }
            if (others.childCount > 0) left.Add(others);
            left.Add(Cozy.SectionHead("Material para um lote"));
            ScrollView inputs = InnerScroll("rolagem-guia");
            left.Add(inputs);

            var skills = new Dictionary<Profession, int>();
            using (var q = em.CreateEntityQuery(typeof(Villager)))
            using (var people = q.ToComponentDataArray<Villager>(Allocator.Temp))
                foreach (var person in people)
                {
                    if (person.IsTrader || person.Retired) continue;
                    skills.TryGetValue(person.Profession, out int previous);
                    skills[person.Profession] = Mathf.Max(previous, Professions.Level(person.Experience));
                }
            var built = new HashSet<PartKind>();
            using (var q = em.CreateEntityQuery(typeof(MechanicalPart)))
            using (var parts = q.ToEntityArray(Allocator.Temp))
                foreach (var part in parts)
                    if (MechanicsSystem.IsBuilt(em, part)) built.Add(em.GetComponentData<MechanicalPart>(part).Kind);

            var remaining = new Dictionary<Item, int>();
            var branch = new HashSet<Item> { root.Out };
            void Need(Item item, int quantity, int depth)
            {
                if (quantity <= 0) return;
                if (!remaining.TryGetValue(item, out int available)) available = stock.Get(item);
                int used = Mathf.Min(available, quantity);
                int missing = quantity - used;
                remaining[item] = available - used;
                int recipe = Recipes.Making(item);
                // Cada degrau: o que o de cima pede. O que falta em terracota, com a parte que já há.
                string note = null;
                if (recipe >= 0) note = Professions.Name(Recipes.All[recipe].Profession) + " · " + PartCatalog.Name(Recipes.All[recipe].Station);
                VisualElement right = Cozy.Row(0);
                right.style.marginBottom = 0;
                Label parcial = Cozy.Parcial(quantity, used);
                parcial.style.minWidth = 64;
                parcial.style.unityTextAlign = TextAnchor.MiddleRight;
                if (recipe >= 0)
                {
                    Button steps = Link("Ver etapas", recipe);
                    steps.style.marginRight = 10;
                    right.Add(steps);
                }
                right.Add(parcial);
                VisualElement row = Cozy.LinhaGuia(Cozy.ItemIcon(item, 38f), Capital(ItemCatalog.Name(item)), note, Cozy.CremeSuave, right, 5f);
                row.style.marginLeft = 26 * depth;
                inputs.Add(row);
                if (recipe < 0)
                {
                    if (missing > 0 && ItemSources.Hint(item) is string hint)
                    {
                        Label from = Cozy.Txt(hint, 14f, Cozy.CremeSuave, wrap: true);
                        from.style.marginLeft = 26 * depth + 49;
                        from.style.marginTop = 3;
                        inputs.Add(from);
                    }
                    return;
                }
                RecipeDef maker = Recipes.All[recipe];
                if (missing == 0 || !branch.Add(item)) return;
                int batches = (missing + maker.OutCount - 1) / maker.OutCount;
                Need(maker.In1, batches * maker.N1, depth + 1);
                Need(maker.In2, batches * maker.N2, depth + 1);
                remaining[item] += batches * maker.OutCount - missing;
                branch.Remove(item);
            }
            Need(root.In1, root.N1, 0);
            Need(root.In2, root.N2, 0);

            var side = Cozy.Cartao(14f);
            side.name = "guia-quem";
            side.style.width = 440;
            side.style.flexShrink = 0;
            columns.Add(side);
            ScrollView work = InnerScroll("rolagem-guia-quem");
            side.Add(work);
            void Check(string title, bool ok)
            {
                var row = Cozy.Row(0);
                row.style.marginTop = 6;
                row.style.marginBottom = 4;
                Label what = Cozy.Txt(title, 17f, Cozy.Creme, wrap: true);
                what.style.flexShrink = 1;
                what.style.flexGrow = 1;
                row.Add(what);
                VisualElement state = ok ? Cozy.Simbolo(Cozy.Sinal.Certo, Cozy.Ganho, 16f) : Cozy.Txt("Falta", 16f, Cozy.Falta);
                state.style.marginLeft = 10;
                row.Add(state);
                work.Add(row);
            }
            work.Add(Cozy.SectionHead("Quem faz"));
            Profession job = root.Profession;
            bool qualified = skills.TryGetValue(job, out int level) && level >= root.MinLevel;
            string rank = root.MinLevel == 0 ? "" : " " + TradeLevels.Name(root.MinLevel);
            Check(Professions.Name(job) + rank, qualified);
            if (!qualified && skills.ContainsKey(job))
                work.Add(Cozy.Txt("Ganhe experiência com receitas mais simples.", 14f, Cozy.CremeSuave, wrap: true));
            else if (!qualified)
            {
                int required = Professions.ParentLevel(job);
                if (required > 0)
                {
                    string parent = Professions.Name(Professions.Parent(job));
                    if (Professions.AltParent(job, out Profession other)) parent += " ou " + Professions.Name(other);
                    work.Add(Cozy.Txt("Antes, " + parent.ToLowerInvariant() + " " + TradeLevels.Name(required), 14f, Cozy.CremeSuave, wrap: true));
                }
                if (Professions.Tool(job, out Item tool))
                {
                    Check(Capital(ItemCatalog.Name(tool)), stock.Get(tool) > 0);
                    int source = Recipes.Making(tool);
                    if (source >= 0 && source != index)
                    {
                        Button how = Link("Como fazer", source);
                        how.style.alignSelf = Align.FlexStart;
                        work.Add(how);
                    }
                    else if (source == index && ItemSources.FirstTool(tool, stock.Get(tool)) is string gone) work.Add(Cozy.Txt(gone, 14f, Cozy.Falta, wrap: true));
                }
            }
            if (!qualified)
            {
                // Open the trade tree for a possible candidate without changing their job.
                Entity candidate = Entity.Null;
                int best = -1;
                using var villagers = em.CreateEntityQuery(typeof(Villager), typeof(VillagerNeeds), typeof(ProfessionRequest));
                using var ids = villagers.ToEntityArray(Allocator.Temp);
                foreach (Entity id in ids)
                {
                    var v = em.GetComponentData<Villager>(id);
                    if (v.IsTrader || v.Retired || em.HasComponent<Child>(id) || em.HasComponent<Away>(id) || em.HasComponent<Captive>(id) || em.HasComponent<OnJourney>(id)) continue;
                    var kept = em.HasComponent<TradeExperience>(id) ? em.GetComponentData<TradeExperience>(id) : default;
                    int score = v.Profession == job ? 5 : Professions.Requirement(job, v, kept) == null ? 2 : 0;
                    if (v.Profession == Profession.Worker) score++;
                    if (score <= best) continue;
                    candidate = id;
                    best = score;
                }
                if (candidate != Entity.Null)
                {
                    string name = em.GetComponentData<Villager>(candidate).Name.ToString();
                    Button inspect = Cozy.BotaoGuia("Ver " + name, () =>
                    {
                        if (!Em.Exists(candidate)) { RenderWindow(); return; }
                        _sheetOf = ColonyRenderSystem.Selected = candidate;
                        _jobPick = job;
                        _jobGrid = true;
                        _treeFramed = false;
                        OpenWindow("ficha");
                    }, altura: 34f, tamanho: 15f);
                    inspect.style.alignSelf = Align.FlexStart;
                    inspect.name = "recipe-trade";
                    inspect.style.marginTop = 6;
                    work.Add(inspect);
                }
            }
            work.Add(Gap(12));
            work.Add(Cozy.SectionHead("Onde fazer"));
            void Station(PartKind kind, bool ready)
            {
                Check(Capital(PartCatalog.Name(kind)), ready);
                if (ready) return;
                var cost = ObjectCosts.For(kind);
                string price = ItemCatalog.CountName(cost.Cost1, cost.Need1);
                if (cost.Need2 > 0) price += " + " + ItemCatalog.CountName(cost.Cost2, cost.Need2);
                work.Add(Cozy.Txt("Custa " + price, 14f, Cozy.CremeSuave, wrap: true));
                Button place = Cozy.BotaoGuia("Colocar", () =>
                {
                    var tools = ToolController.Instance;
                    if (tools == null) return;
                    CloseWindow();
                    tools.PlaceKind = kind;
                    tools.Orientation = 0;
                    tools.SetTool(Tool.Place);
                }, altura: 34f, tamanho: 15f);
                place.tooltip = "Colocar " + PartCatalog.Name(kind);
                place.style.alignSelf = Align.FlexStart;
                place.style.marginTop = 6;
                work.Add(place);
            }
            Station(root.Station, built.Contains(root.Station));
            if (root.Forged)
            {
                Station(PartKind.Forge, Recipes.AnvilWithForge(em));
                work.Add(Cozy.Txt($"A forja fica a até {Smithing.ForgeReach:0} blocos da bigorna.", 14f, Cozy.CremeSuave, wrap: true));
            }
            if (Recipes.All[index].Knowledge != Knowledge.None && !DeepKnowledge.Has(em, Recipes.All[index].Knowledge))
                work.Add(Cozy.Txt($"Pede a {DeepKnowledge.Name(Recipes.All[index].Knowledge).ToLowerInvariant()}, de uma ruína.", 14f, Cozy.Falta, wrap: true));
            else if (!Recipes.ForVillage(em, index)) work.Add(Cozy.Txt(Capital(Recipes.Missing(em, index)) + ".", 14f, Cozy.Falta, wrap: true));
            Button open = Cozy.BotaoGuia("Ver receita", () => { _windowTab = RecipesView; Navigate(index); }, Cozy.BotaoTipo.Escolhido);
            open.name = "recipe-open";
            open.style.marginTop = 8;
            side.Add(open);
            Add(columns);
            Add(WorkshopFoot(null, "Voltar às receitas", "voltar-receitas", () => { _windowTab = RecipesView; Navigate(index); }));
        }
    }
}
