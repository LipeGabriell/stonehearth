using Hearth.Village;
using Hearth.Voxels.Construction;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>A field's window, the joining and taking away of zones, and a wild animal's window.</summary>
    public partial class GameUI
    {
        Entity _field;

        public void OpenField(Entity field)
        {
            _field = field;
            OpenWindow("campo");
        }

        void FieldWindow()
        {
            EntityManager em = Em;
            if (_field == Entity.Null || !em.Exists(_field))
            {
                _windowTitle.text = "Campo";
                Add(Cozy.Text("Este campo não existe mais.", 13f, Cozy.InkSoft));
                return;
            }
            Entity field = _field;
            Field f = em.GetComponentData<Field>(field);
            int size = 0, growing = 0, ripe = 0, dry = 0, watered = 0;
            foreach (FieldCell c in em.GetBuffer<FieldCell>(field, true))
            {
                if (c.Stage != CropStage.Outside) size++;
                if (c.Stage == CropStage.Growing)
                {
                    growing++;
                    if (c.NeedsWater) dry++;
                    else if (c.WaterDays > 0) watered++;
                }
                if (c.Stage == CropStage.Ripe) ripe++;
            }
            var cropPortrait = f.Crop == Crop.Fallow ? SheetIcon("icons/wood") : SheetItem(Crops.Yield(f.Crop, out _));
            ObjectIdentity("Campo de " + Crops.Name(f.Crop).ToLowerInvariant(), cropPortrait, $"{size} quadrados");
            Add(Cozy.Text($"{growing} crescendo  ·  {ripe} para colher", 14f, Cozy.Creme));
            if (dry > 0)
                Add(Cozy.Text($"Sem água · {dry} de {growing}. O fazendeiro busca água na margem ou no poço. Um canal ao lado dispensa a rega.",12f,Cozy.Mel));
            else if (watered > 0 || (growing > 0 && WeatherSystem.Of(em).Drought))
                Add(Cozy.Text("Irrigação em dia",12f,Cozy.Broto));
            var crops = Cozy.Row(0);
            crops.style.flexWrap = Wrap.Wrap;
            crops.style.marginTop = 8;
            for (int i = 0; i < Crops.Count; i++)
            {
                var crop = (Crop)i;
                VisualElement tile = Cozy.Tile(76f, 56f, () =>
                {
                    Zones.SetCrop(Em, field, crop);
                    RenderWindow();
                }, chosen: crop == f.Crop);
                tile.style.marginRight = 5;
                tile.style.marginBottom = 4;
                tile.style.paddingTop = 5;
                VisualElement icon = crop == Crop.Fallow ? Cozy.Icon("icons/wood", Color.white, 24f) : Cozy.ItemIcon(Crops.Yield(crop, out _), 24f);
                icon.pickingMode = PickingMode.Ignore;
                tile.Add(icon);
                Label name = Cozy.Txt(Capital(Crops.Name(crop)), 10f, crop == f.Crop ? Cozy.Mel : Cozy.Creme);
                name.pickingMode = PickingMode.Ignore;
                tile.Add(name);
                crops.Add(tile);
            }
            Add(crops);
            // H4-2, provisório até o mockup: marcar o campo para o adubo alquímico ou a cinza (H4-6).
            if (DeepKnowledge.AlchemyUnlocked(em) || f.FertilizeMarked || Colony.Stock(em).Get(Item.Ash) > 0)
            {
                int fertile = 0;
                foreach (FieldCell c in em.GetBuffer<FieldCell>(field, true)) if (c.Fertilized || c.Ashen) fertile++;
                var fert = Cozy.Row(6);
                fert.style.marginTop = 8;
                fert.style.alignItems = Align.Center;
                Button mark = Cozy.Btn(f.FertilizeMarked ? "Adubar: sim" : "Adubar: não", () => { Alchemy.MarkField(Em, field, !f.FertilizeMarked); RenderWindow(); },
                    f.FertilizeMarked ? Cozy.BtnKind.Primary : Cozy.BtnKind.Secondary, small: true);
                mark.name = "field-fertilize";
                mark.tooltip = (DeepKnowledge.AlchemyUnlocked(em) ? $"Adubo alquímico · 1 dose por {AlchemyRules.FertilizerCells} quadrados: a próxima colheita +{(AlchemyRules.FertilizerGrowth - 1f) * 100f:0}%\n" : "")
                    + $"Cinza · {VolcanoRecipes.AshPerPlot} por {VolcanoRecipes.AshPlotBlocks} quadrados: +{(VolcanoRecipes.AshGrowth - 1f) * 100f:0}% · no estoque: {Colony.Stock(em).Get(Item.Ash)}";
                fert.Add(mark);
                fert.Add(Cozy.Txt($"{fertile} de {size} adubados", 12f, Cozy.CremeSuave));
                Add(fert);
            }

            Entity beside = Zones.FieldBeside(em, field);
            ZoneButtons("Juntar com o campo ao lado", beside, () => OpenField(Zones.JoinFields(Em, field, beside)),
                "Excluir campo", "O que está plantado se perde.", () => Zones.RemoveField(Em, field));
        }

        void ZoneButtons(string joinLabel, Entity beside, System.Action join, string removeLabel, string removeTip, System.Action remove)
        {
            var row = Cozy.Row(6);
            row.style.marginTop = 12;
            if (beside != Entity.Null)
                row.Add(Cozy.Button(joinLabel, () =>
                {
                    join();
                    Sounds.Ui("confirm", 0.4f);
                }, Cozy.Sage, 12f));
            Button gone = Cozy.Button(removeLabel, () =>
            {
                remove();
                CloseWindow();
            }, Cozy.Terracotta, 12f);
            gone.tooltip = removeTip;
            row.Add(gone);
            Add(row);
        }

        Entity _wildAnimal;

        public void OpenWildAnimal(Entity animal)
        {
            _wildAnimal = animal;
            OpenWindow("selvagem");
        }

        /// <summary>O retrato do bicho que se vê no mundo: a pelagem, o sexo, a coleira, o filhote.</summary>
        VisualElement AnimalPortrait(in WildAnimal a)
        {
            if (a.Kind == WildAnimalKind.WhiteDeer) return AnimalPortrait(VoxPortrait.Model("fauna/whitedeer"));
            if (a.Kind == WildAnimalKind.MossBoar) return AnimalPortrait(VoxPortrait.Animal("bear")); // provisório
            WildArt.Look look = WildArt.Of(a, Em.GetComponentData<WorldTime>(Colony.Ensure(Em)).Season);
            return AnimalPortrait(VoxPortrait.Body(look.Rig, look.Other));
        }

        static VisualElement AnimalPortrait(string model) => AnimalPortrait(VoxPortrait.Animal(model));

        static VisualElement AnimalPortrait(Texture2D image)
        {
            var frame = new VisualElement();
            frame.style.width = frame.style.height = 80;
            frame.style.flexShrink = 0;
            frame.style.backgroundColor = Cozy.Ceu;
            Cozy.Border(frame, Cozy.Moldura, 2f);
            frame.style.backgroundImage = image;
            return frame;
        }

        void WildAnimalWindow()
        {
            Entity target = _wildAnimal;
            if (!Em.HasComponent<WildAnimal>(target) || Em.GetComponentData<WildAnimal>(target).Health <= 0f)
            {
                CloseWindow();
                return;
            }
            WildAnimal a = Em.GetComponentData<WildAnimal>(target);
            if (a.Pet != 0 && a.Tamed) { PetWindow(target, a); return; } // EXTRA-3
            string name = a.Kind switch
            {
                WildAnimalKind.Deer => "Cervo", WildAnimalKind.Rabbit => "Coelho",
                WildAnimalKind.Bear => "Urso", WildAnimalKind.WhiteDeer => "Cervo-branco", WildAnimalKind.MossBoar => "Javali-de-musgo", _ => "Lobo"
            };
            string state = a.Tamed ? "Domesticado" : a.Taming && a.AdoptBy != 0 ? "Aguardando adoção" : a.Taming ? "Aguardando domesticação" : a.Marked ? "Abate solicitado" : a.State == WildAnimalState.Hunt ? "Caçando" :
                a.State == WildAnimalState.Flee ? "Fugindo" : a.Moving ? "Andando" : a.Prey ? "Pastando" : "Descansando";
            ObjectIdentity(name, AnimalPortrait(a), state, !a.Prey && !a.Tamed);
            if (a.Prey) Add(Cozy.Txt(a.Female ? "Fêmea" : "Macho", 13f, Cozy.CremeSuave));
            else if (a.Cub) Add(Cozy.Txt("Ursa com filhote: ataca de mais longe.", 13f, Cozy.Telha));
            WildAdoptRow(target, a); // EXTRA-3: o Adotar do bicho que pode ser mascote
            if (!a.Prey)
            {
                Add(Cozy.Text($"Vida  {Mathf.CeilToInt(a.Health)}/{a.MaxHealth:0}", 14f, Cozy.Creme));
                Add(Cozy.Meter(a.Health / a.MaxHealth, a.Tamed ? Cozy.Mel : Cozy.Telha, 8f, 410f));
                if (a.Kind == WildAnimalKind.Wolf && Lairs.Find(Em, Colony.Ensure(Em), a.Lair, out PredatorLair pack))
                    Add(Cozy.Txt(pack.Hungry ? $"Matilha de {pack.Count} · faminta" : $"Matilha de {pack.Count}", 13f, pack.Hungry ? Cozy.Telha : Cozy.Creme));
                if (a.Tamed)
                {
                    // EXTRA-1 D: the guard wolf's name, keeper and hunger (lines until its sheet is redrawn).
                    Entity keeper = a.KeeperId != 0 ? ColonyLog.Find(Em, a.KeeperId) : Entity.Null;
                    string named = HerdNames.Of(a.Name);
                    if (named.Length > 0) Add(Cozy.Text(named + (a.Female ? " · loba" : " · lobo"), 14f, Cozy.Mel, bold: true));
                    Add(Cozy.Txt(keeper != Entity.Null && Em.Exists(keeper) ? $"Tratador: {Em.GetComponentData<Villager>(keeper).Name}" : "Sem tratador", 13f, Cozy.Creme));
                    if (a.Grow > 0) Add(Cozy.Txt($"Filhote · cresce em {a.Grow} {(a.Grow == 1 ? "dia" : "dias")}", 13f, Cozy.Creme));
                    if (a.DaysUnfed > 0) Add(Cozy.Txt($"Com fome · {a.DaysUnfed} de {FaunaRules.GuardStarveDays} dias sem carne", 13f, Cozy.Telha));
                    Add(Cozy.Txt($"Guarda o posto a até {FaunaRules.GuardReach:0} blocos.", 13f, Cozy.Creme));
                    Add(Cozy.Button("Mudar área de guarda", () =>
                    {
                        CloseWindow();
                        var tools = ToolController.Instance;
                        tools.PatrolWolf = target;
                        tools.SetTool(Tool.WolfPatrol);
                        tools.Message = "Clique perto do rebanho. Esc cancela.";
                    }, Cozy.Honey, 14f));
                }
                else if (a.Kind == WildAnimalKind.Wolf)
                {
                    bool ready = WolfTraining.Available(Em);
                    var tame = Cozy.Button(a.Taming ? (a.AdoptBy != 0 ? "Cancelar adoção" : "Cancelar domesticação") : "Domesticar", () =>
                    {
                        if (a.AdoptBy != 0) Pets.CancelAdopt(Em, target);
                        else WolfTraining.Request(Em, target, !a.Taming);
                        RenderWindow();
                    }, Cozy.Honey, 14f);
                    tame.SetEnabled(a.Taming || ready);
                    Add(tame);
                    Add(Cozy.Txt(ready ? "Requer 1 carne." : "Requer caçador ou pastor experiente.", 13f, Cozy.CremeSuave, wrap: true));
                }
                if (a.Kind != WildAnimalKind.Wolf || a.Tamed || a.Taming) return;
            }
            var row = Cozy.Row(6);
            row.style.alignItems = Align.Center;
            row.style.marginTop = 10;
            row.Add(Cozy.ItemIcon(Item.Meat, 24));
            row.Add(Cozy.Txt($"{a.Meat} de carne", 14f, Cozy.Creme));
            if (a.Hides > 0)
            {
                row.Add(Cozy.ItemIcon(Item.Hide, 24));
                row.Add(Cozy.Txt($"{a.Hides} pele", 14f, Cozy.Creme));
            }
            Add(row);
            string why = Hunting.Blocked(Em);
            var action = Cozy.Button(a.Marked ? "Cancelar abate" : "Abater", () =>
            {
                Hunting.Mark(Em, target, !a.Marked);
                RenderWindow();
            }, a.Marked ? Cozy.CreamDark : Cozy.Terracotta, 14f);
            action.SetEnabled(a.Marked || why == null);
            action.style.marginTop = 10;
            Add(action);
            if (why != null) Add(Cozy.Txt(why, 13f, Cozy.CremeSuave, wrap: true));
        }
    }
}
