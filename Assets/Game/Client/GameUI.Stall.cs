using Hearth.Village;
using Hearth.Voxels.Mechanics;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// The market stall's window: which sides are ways in and which have a shelf. Laid out as the
    /// stall is seen on screen (the sides turn with the camera); the counter's side is fixed.
    /// </summary>
    public partial class GameUI
    {
        Entity _stall;

        public void OpenStall(Entity stall)
        {
            _stall = stall;
            ColonyRenderSystem.Selected = Entity.Null;
            OpenWindow("barraca");
        }

        void StallWindow()
        {
            EntityManager em = Em;
            _windowTitle.text = "Barraca de venda";
            if (_stall == Entity.Null || !em.Exists(_stall) || !em.HasComponent<MechanicalPart>(_stall))
            {
                Add(Cozy.Text("Clique numa barraca de venda.", 13f, Cozy.InkSoft));
                return;
            }
            MechanicalPart part = em.GetComponentData<MechanicalPart>(_stall);
            var hint = Cozy.Text("Lado aberto é entrada. Lado fechado ganha prateleira.", 13f, Cozy.Ink);
            hint.style.whiteSpace = WhiteSpace.Normal;
            hint.style.marginBottom = 8;
            Add(hint);

            // A 3 x 3 compass: the four sides where they face on screen, the stall in the middle.
            var grid = new VisualElement();
            grid.style.width = 3 * 124;
            grid.style.height = 3 * 68;
            grid.style.alignSelf = Align.Center;
            grid.style.position = Position.Relative;
            float yaw = Camera.main != null ? Camera.main.transform.eulerAngles.y : 0f;
            foreach (byte local in new[] { Stalls.Front, (byte)0, (byte)4, (byte)6 })
            {
                int3 o = Stalls.Outward(part, local);
                Vector3 seen = Quaternion.Euler(0f, -Mathf.Round(yaw / 90f) * 90f, 0f) * new Vector3(o.x, 0f, o.z);
                int col = 1 + Mathf.RoundToInt(seen.x), row = 1 - Mathf.RoundToInt(seen.z);
                VisualElement cell = local == Stalls.Front ? CounterTile() : StallSideButton(part, local);
                cell.style.position = Position.Absolute;
                cell.style.left = col * 124;
                cell.style.top = row * 68;
                grid.Add(cell);
            }
            var middle = Cozy.Text("barraca", 13f, Cozy.InkSoft, bold: true);
            middle.style.position = Position.Absolute;
            middle.style.left = 124 + 34;
            middle.style.top = 68 + 22;
            grid.Add(middle);
            Add(grid);

            var presets = Cozy.Row(8);
            presets.style.justifyContent = Justify.Center;
            presets.style.marginTop = 10;
            presets.Add(Cozy.Button("Tudo aberto", () => SetStallClosed(0), Cozy.CreamDark, 13f));
            Button back = Cozy.Button("Só o fundo aberto", () => SetStallClosed((ushort)((1 << 0) | (1 << 4))), Cozy.CreamDark, 13f);
            back.tooltip = "Prateleiras dos dois lados: para barracas lado a lado, numa feirinha.";
            presets.Add(back);
            Add(presets);
        }

        static VisualElement CounterTile()
        {
            var tile = Cozy.Text("balcão", 13f, Cozy.WoodDark, bold: true);
            tile.style.width = 120;
            tile.style.height = 60;
            tile.style.unityTextAlign = TextAnchor.MiddleCenter;
            tile.style.backgroundColor = Cozy.Paper;
            tile.tooltip = "A frente da barraca: o balcão fica sempre aqui.";
            return tile;
        }

        Button StallSideButton(MechanicalPart part, byte local)
        {
            bool shelf = Stalls.HasShelf(part, local);
            Button b = Cozy.Button(shelf ? "prateleira" : "entrada", () => SetStallClosed((ushort)(part.Closed ^ (1 << local))),
                shelf ? Cozy.CreamDark : Cozy.Sage, 13f);
            b.style.width = 120;
            b.style.height = 60;
            b.tooltip = shelf ? "Clique para abrir: vira entrada" : "Clique para fechar com uma prateleira";
            return b;
        }

        void SetStallClosed(ushort closed)
        {
            MechanicsApi.SetClosed(Em, _stall, closed);
            Sounds.Ui("select", 0.35f);
            _refresh = 0f;
            RenderWindow();
        }
    }
}
