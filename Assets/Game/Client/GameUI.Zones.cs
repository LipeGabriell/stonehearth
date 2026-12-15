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
            int size = 0, growing = 0, ripe = 0;
            foreach (FieldCell c in em.GetBuffer<FieldCell>(field, true))
            {
                if (c.Stage != CropStage.Outside) size++;
                if (c.Stage == CropStage.Growing) growing++;
                if (c.Stage == CropStage.Ripe) ripe++;
            }
            _windowTitle.text = "Campo · " + Crops.Name(f.Crop);
            Add(Cozy.Text($"{size} quadrados · {growing} crescendo · {ripe} no ponto", 14f, Cozy.Creme, bold: true));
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

        bool _wildDeer;

        public void OpenWildAnimal(bool deer)
        {
            _wildDeer = deer;
            OpenWindow("selvagem");
        }

        void WildAnimalWindow()
        {
            _windowTitle.text = _wildDeer ? "Cervo" : "Coelho";
            Add(Cozy.Text("Animal selvagem", 14f, Cozy.Creme, bold: true));
        }
    }
}
