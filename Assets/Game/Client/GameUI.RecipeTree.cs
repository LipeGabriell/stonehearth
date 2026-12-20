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
            _stationFilter = null; _craftFilter = null;
            _recipeSearch = "";
            SelectOrderRecipe(index);
            OpenWindow("oficina", "Como fazer");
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
                _stationFilter = null; _craftFilter = null;
                _recipeSearch = "";
                RenderWindow();
                _windowBody.schedule.Execute(() => _windowBody.scrollOffset = Vector2.zero);
            }
            Button Link(string label, int next)
            {
                var link = Cozy.Btn(label, () => { _recipePath.Push(index); Navigate(next); }, small: true);
                link.name = "source-" + Recipes.All[next].Out;
                return link;
            }

            var head = Cozy.Row(8);
            head.style.alignItems = Align.Center;
            if (_recipePath.Count > 0)
                head.Add(Cozy.Btn("‹ Voltar", () => Navigate(_recipePath.Pop()), small: true));
            else if (_recipeOwner != Entity.Null && em.HasComponent<Villager>(_recipeOwner))
                head.Add(Cozy.Btn("‹ " + Professions.Name(_recipeTrade), () =>
                {
                    _sheetOf = ColonyRenderSystem.Selected = _recipeOwner;
                    _jobPick = _recipeTrade;
                    _jobGrid = true;
                    OpenWindow("ficha");
                }, small: true));
            head.Add(Cozy.ItemIcon(root.Out, 42f));
            head.Add(Cozy.Heading(root.Name, 20f));
            head.Add(Cozy.Grow());
            Label stored = Cozy.Txt($"{stock.Get(root.Out)} no estoque", 13f, Cozy.CremeSuave);
            stored.style.marginRight = 12;
            head.Add(stored);
            var openRecipe = Cozy.Btn("Ver receita", () => { _windowTab = "Receitas"; Navigate(index); }, Cozy.BtnKind.Primary, small: true);
            openRecipe.name = "recipe-open";
            head.Add(openRecipe);
            Add(head);
            for (int i = 0; i < Recipes.All.Length; i++)
            {
                if (i == index || Recipes.All[i].Out != root.Out || !Recipes.ForVillage(em, i)) continue;
                int alternative = i;
                var swap = Cozy.Btn("Outra receita · " + Recipes.All[i].Name, () => Navigate(alternative), small: true);
                swap.style.alignSelf = Align.FlexStart;
                Add(swap);
            }
            Add(Gap(8));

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

            var columns = Cozy.Row(12);
            columns.style.alignItems = Align.FlexStart;
            var inputs = Cozy.Inset(12f);
            inputs.style.flexGrow = 1;
            inputs.style.flexBasis = 0;
            inputs.style.minWidth = 0;
            columns.Add(inputs);
            inputs.Add(Cozy.SectionHead("Materiais para um lote"));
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
                var box = Cozy.Column();
                box.style.marginLeft = 18 * depth;
                box.style.marginTop = 8;
                box.style.paddingLeft = 9;
                box.style.borderLeftWidth = 3;
                box.style.borderLeftColor = missing > 0 ? Cozy.Mel : Cozy.Sage;
                var row = Cozy.Row(4);
                row.style.alignItems = Align.Center;
                row.Add(Cozy.ItemIcon(item, 26f));
                row.Add(Cozy.Txt(Capital(ItemCatalog.Name(item)), 14f));
                row.Add(Cozy.Grow());
                row.Add(Cozy.Txt(missing > 0 ? $"{used}/{quantity} · {(missing == 1 ? "falta 1" : "faltam " + missing)}" : $"{quantity}/{quantity} · pronto",
                    12f, missing > 0 ? Cozy.Telha : Cozy.Sage));
                box.Add(row);
                inputs.Add(box);
                if (recipe < 0)
                {
                    if (missing > 0) box.Add(Cozy.Txt(GatherHint(item), 12f, Cozy.CremeSuave, wrap: true));
                    return;
                }
                RecipeDef maker = Recipes.All[recipe];
                var how = Cozy.Row(4);
                how.style.alignItems = Align.Center;
                how.Add(Cozy.Txt(Professions.Name(maker.Profession) + " · " + PartCatalog.Name(maker.Station), 12f, Cozy.CremeSuave, wrap: true));
                how.Add(Cozy.Grow());
                how.Add(Link("Ver etapas", recipe));
                box.Add(how);
                if (missing == 0 || !branch.Add(item)) return;
                int batches = (missing + maker.OutCount - 1) / maker.OutCount;
                Need(maker.In1, batches * maker.N1, depth + 1);
                Need(maker.In2, batches * maker.N2, depth + 1);
                remaining[item] += batches * maker.OutCount - missing;
                branch.Remove(item);
            }
            Need(root.In1, root.N1, 0);
            Need(root.In2, root.N2, 0);

            var work = Cozy.Inset(12f);
            work.style.marginLeft = 12;
            work.style.width = 342;
            work.style.flexShrink = 0;
            columns.Add(work);
            void Check(string title, bool ok)
            {
                var row = Cozy.Row(4);
                row.style.marginTop = 6;
                row.Add(Cozy.Txt(title, 14f, Cozy.Creme, wrap: true));
                row.Add(Cozy.Grow());
                row.Add(Cozy.Txt(ok ? "Pronto" : "Falta", 12f, ok ? Cozy.Sage : Cozy.Mel));
                work.Add(row);
            }
            work.Add(Cozy.SectionHead("Quem faz"));
            Profession job = root.Profession;
            bool qualified = skills.TryGetValue(job, out int level) && level >= root.MinLevel;
            string rank = root.MinLevel == 0 ? "" : root.MinLevel == 1 ? " experiente" : " especialista";
            Check(Professions.Name(job) + rank, qualified);
            if (!qualified && skills.ContainsKey(job))
                work.Add(Cozy.Txt("Ganhe experiência com receitas mais simples.", 12f, Cozy.CremeSuave, wrap: true));
            else if (!qualified)
            {
                int required = Professions.ParentLevel(job);
                if (required > 0)
                {
                    string parent = Professions.Name(Professions.Parent(job));
                    if (Professions.AltParent(job, out Profession other)) parent += " ou " + Professions.Name(other);
                    work.Add(Cozy.Txt("Antes · " + parent + (required == 1 ? " (experiente)" : " (especialista)"), 12f, Cozy.CremeSuave, wrap: true));
                }
                if (Professions.Tool(job, out Item tool))
                {
                    Check(Capital(ItemCatalog.Name(tool)), stock.Get(tool) > 0);
                    int source = Recipes.Making(tool);
                    if (source >= 0 && source != index) work.Add(Link("Como fazer · " + ItemCatalog.Name(tool), source));
                    else if (source == index) work.Add(Cozy.Txt("Use o serrote inicial ou compre um no mercado.", 12f, Cozy.CremeSuave, wrap: true));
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
                    var inspect = Cozy.Btn("Ver ofício · " + name, () =>
                    {
                        if (!Em.Exists(candidate)) { RenderWindow(); return; }
                        _sheetOf = ColonyRenderSystem.Selected = candidate;
                        _jobPick = job;
                        _jobGrid = true;
                        _treeFramed = false;
                        OpenWindow("ficha");
                    }, small: true);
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
                var price = Cozy.Row(6);
                price.Add(Cozy.Txt("Montar", 12f, Cozy.CremeSuave));
                price.Add(Cozy.Ingredient(cost.Cost1, cost.Need1, stock.Get(cost.Cost1)));
                if (cost.Need2 > 0) price.Add(Cozy.Ingredient(cost.Cost2, cost.Need2, stock.Get(cost.Cost2)));
                work.Add(price);
                work.Add(Cozy.Btn("Colocar " + PartCatalog.Name(kind), () =>
                {
                    var tools = ToolController.Instance;
                    if (tools == null) return;
                    CloseWindow();
                    tools.PlaceKind = kind;
                    tools.Orientation = 0;
                    tools.SetTool(Tool.Place);
                }, small: true));
            }
            Station(root.Station, built.Contains(root.Station));
            if (root.Forged)
            {
                Station(PartKind.Forge, Recipes.AnvilWithForge(em));
                work.Add(Cozy.Txt("A forja precisa ficar perto da bigorna.", 12f, Cozy.CremeSuave));
            }
            if (Recipes.All[index].Knowledge != Knowledge.None && !DeepKnowledge.Has(em, Recipes.All[index].Knowledge))
                work.Add(Cozy.Txt($"Pede a {DeepKnowledge.Name(Recipes.All[index].Knowledge).ToLowerInvariant()}, de uma ruína.", 13f, Cozy.Mel));
            else if (!Recipes.ForVillage(em, index)) work.Add(Cozy.Txt("Receita de outra origem.", 13f, Cozy.Mel));
            Add(columns);
        }

        static string GatherHint(Item item) => item switch
        {
            Item.Log => "Marque árvores para cortar.",
            Item.Stone => $"Escave rocha ({BuildCredit.RockPerStone} blocos) ou junte {BuildCredit.LoosePerStone} fragmentos.",
            Item.IronOre or Item.TinOre or Item.CopperOre or Item.Coal => "Escave um veio desse minério.",
            Item.Clay => "Escave argila.",
            Item.Grain => "Fazendeiro · plante trigo.",
            Item.Dye => "Fazendeiro · plante flor de tinta.",
            Item.Flax or Item.Pumpkin or Item.Carrot or Item.Turnip => "Fazendeiro · plante em um campo.",
            Item.Hide => "Caçador · cace animais que fornecem pele.",
            Item.Wool => "Pastor · crie ovelhas.",
            Item.Egg => "Pastor · crie galinhas.",
            Item.Milk => "Pastor · ordenhe as vacas.",
            Item.Fish => "Pescador · pesque na água.",
            Item.Wax => "Apicultor · colha nas colmeias.",
            Item.Apple => "Colha numa macieira.",
            Item.Herbs or Item.Berries => "Colha em arbustos de frutinhas.",
            _ => "Procure no mercado.",
        };
    }
}
