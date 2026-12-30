using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels.Construction;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// The developer's panel (F9): the weather, the hour, the speed, the wind, a lightning strike
    /// and items dropped where the camera looks, all at once (DevControls), to see a change
    /// without waiting for the weather or the day to come round.
    /// </summary>
    public partial class GameUI
    {
        VisualElement _dev;
        Item _devItem = Item.Log;

        void ToggleDev()
        {
            if (_dev != null) { _dev.RemoveFromHierarchy(); _dev = null; return; }
            _dev = Cozy.Panel(new VisualElement(), 12f);
            _dev.style.position = Position.Absolute;
            _dev.style.right = 12;
            _dev.style.top = 260;
            _dev.style.width = 360;
            _dev.pickingMode = PickingMode.Position;
            _dev.Add(Cozy.Text("Controles de teste (F9)", 15f, Cozy.Honey, bold: true));

            VisualElement Row(string title)
            {
                var r = Cozy.Row(4);
                r.style.marginTop = 6;
                r.style.flexWrap = Wrap.Wrap;
                r.style.alignItems = Align.Center;
                var label = Cozy.Text(title, 12f, Cozy.Creme, bold: true);
                label.style.width = 62;
                r.Add(label);
                _dev.Add(r);
                return r;
            }
            Button Small(VisualElement row, string text, System.Action action)
            {
                // Usado o painel, o mundo fica marcado como de testes no save, como na bancada (DebugBench).
                Button b = Cozy.Button(text, () => { DebugBench.Mark(Em); action(); }, Cozy.CreamDark, 12f);
                b.style.marginBottom = 3;
                row.Add(b);
                return b;
            }

            VisualElement weather = Row("Clima");
            foreach (WeatherKind k in System.Enum.GetValues(typeof(WeatherKind)))
            {
                WeatherKind kind = k;
                Small(weather, WeatherSystem.Name(k), () => DevControls.SetWeather(kind));
            }

            VisualElement hours = Row("Hora");
            foreach (int h in new[] { 6, 9, 12, 15, 18, 20, 23 })
            {
                int hour = h;
                Small(hours, $"{h}h", () => DevControls.SetHour(hour));
            }

            VisualElement speed = Row("Tempo");
            foreach (float s in new[] { 0f, 1f, 4f, 8f, 16f })
            {
                float scale = s;
                Small(speed, s == 0f ? "pausa" : $"{s}×", () => SetSpeed(scale));
            }

            VisualElement wind = Row("Vento");
            float Angle() => Mathf.Atan2(Wind.Direction.y, Wind.Direction.x);
            Small(wind, "do clima", () => DevControls.SetWind(null));
            Small(wind, "calmo", () => DevControls.SetWind(0.1f, Angle()));
            Small(wind, "brisa", () => DevControls.SetWind(0.5f, Angle()));
            Small(wind, "forte", () => DevControls.SetWind(1.1f, Angle()));
            Small(wind, "vendaval", () => DevControls.SetWind(1.6f, Angle()));
            Small(wind, "virar", () => DevControls.SetWind(Mathf.Max(0.4f, Wind.Strength), Angle() + Mathf.PI / 2f));

            VisualElement sky = Row("Céu");
            Small(sky, "raio", DevControls.Strike);

            DevWorldEvents(Row("Evento"), Small); // H4-7: forçar um evento mundial

            VisualElement carts = Row("Carroça"); // EXTRA-8: o estado de todas, para ver a quebra
            foreach (int state in new[] { 100, 30, 5 })
            {
                int to = state;
                Small(carts, to.ToString(), () =>
                {
                    foreach (var e in Carts.All(Em)) { Cart c = Em.GetComponentData<Cart>(e); c.Worn = 100f - to; Em.SetComponentData(e, c); }
                });
            }

            VisualElement items = Row("Item");
            var names = new List<string>();
            var values = new List<Item>();
            foreach (Item it in System.Enum.GetValues(typeof(Item)))
            {
                string name = ItemCatalog.Name(it);
                if (string.IsNullOrEmpty(name)) continue;
                names.Add(name);
                values.Add(it);
            }
            var pick = new DropdownField(names, Mathf.Max(0, values.IndexOf(_devItem)));
            pick.style.width = 150;
            pick.RegisterValueChangedCallback(e => { int i = names.IndexOf(e.newValue); if (i >= 0) _devItem = values[i]; });
            items.Add(pick);
            foreach (int n in new[] { 1, 5, 20 })
            {
                int count = n;
                Small(items, $"+{n}", () => DevControls.Drop(_devItem, count));
            }
            var hint = Cozy.Text("Itens caem no chão onde a câmera olha.", 11f, Cozy.Creme);
            hint.style.marginTop = 4;
            _dev.Add(hint);
            _root.Add(_dev);
        }
    }
}
