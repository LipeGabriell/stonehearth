using Hearth.Voxels.Mechanics;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// The gearbox window: which sides take an axle. A closed side connects to nothing, not even
    /// another gearbox right beside it, so two can sit together in a tight spot and each turn its
    /// own axles. The four sides are laid out as the box is seen on screen (they turn with the
    /// camera), with up and down below.
    /// </summary>
    public partial class GameUI
    {
        Entity _gearbox;

        public void OpenGearbox(Entity gearbox)
        {
            _gearbox = gearbox;
            ColonyRenderSystem.Selected = Entity.Null;
            OpenWindow("caixa");
        }

        static string SideName(byte direction) => direction switch
        {
            0 => "Leste",
            4 => "Oeste",
            2 => "Norte",
            6 => "Sul",
            Directions.Up => "Cima",
            _ => "Baixo",
        };

        void GearboxWindow()
        {
            EntityManager em = Em;
            _windowTitle.text = "Caixa de engrenagem";
            if (_gearbox == Entity.Null || !em.Exists(_gearbox) || !em.HasComponent<MechanicalPart>(_gearbox))
            {
                Add(Cozy.Text("Clique numa caixa de engrenagem.", 13f, Cozy.InkSoft));
                return;
            }
            MechanicalPart part = em.GetComponentData<MechanicalPart>(_gearbox);
            var intro = Cozy.Text("Escolha por quais lados ela aceita eixos. Um lado fechado não encaixa em nada, nem numa caixa vizinha: assim duas caixas lado a lado não se afetam.", 13f, Cozy.Ink);
            intro.style.whiteSpace = WhiteSpace.Normal;
            intro.style.marginBottom = 8;
            Add(intro);

            // A 3 x 3 compass, the four sides placed where they face on screen.
            var grid = new VisualElement();
            grid.style.width = 3 * 120 + 8;
            grid.style.height = 3 * 64 + 8;
            grid.style.alignSelf = Align.Center;
            grid.style.position = Position.Relative;
            float yaw = Camera.main != null ? Camera.main.transform.eulerAngles.y : 0f;
            for (int s = 0; s < 4; s++)
            {
                byte dir = PartCatalog.Sides[s];
                int3 o = Directions.Offset(dir);
                // Turned by the camera's heading, snapped to quarter turns so the four stay apart.
                Vector3 local = Quaternion.Euler(0f, -Mathf.Round(yaw / 90f) * 90f, 0f) * new Vector3(o.x, 0f, o.z);
                int col = 1 + Mathf.RoundToInt(local.x), row = 1 - Mathf.RoundToInt(local.z);
                Button b = SideButton(em, part, dir);
                b.style.position = Position.Absolute;
                b.style.left = col * 124;
                b.style.top = row * 68;
                grid.Add(b);
            }
            var middle = Cozy.Text("caixa", 13f, Cozy.InkSoft, bold: true);
            middle.style.position = Position.Absolute;
            middle.style.left = 124 + 38;
            middle.style.top = 68 + 22;
            grid.Add(middle);
            Add(grid);

            var vertical = Cozy.Row(8);
            vertical.style.justifyContent = Justify.Center;
            vertical.style.marginTop = 6;
            vertical.Add(SideButton(em, part, Directions.Up));
            vertical.Add(SideButton(em, part, Directions.Down));
            Add(vertical);

            var presets = Cozy.Row(8);
            presets.style.justifyContent = Justify.Center;
            presets.style.marginTop = 10;
            presets.Add(Cozy.Button("Abrir todos", () => SetClosed(0), Cozy.CreamDark, 13f));
            presets.Add(Cozy.Button("Fechar todos", () =>
            {
                ushort all = 0;
                foreach (byte d in PartCatalog.Sides) all |= (ushort)(1 << d);
                SetClosed(all);
            }, Cozy.CreamDark, 13f));
            Add(presets);
        }

        Button SideButton(EntityManager em, MechanicalPart part, byte dir)
        {
            bool closed = (part.Closed & (1 << dir)) != 0;
            string state = closed ? "fechado" : Joined(em, part, dir) ? "aberto · ligado" : "aberto";
            Button b = Cozy.Button($"{SideName(dir)}\n{state}", () => SetClosed((ushort)(part.Closed ^ (1 << dir))),
                closed ? Cozy.CreamDark : Cozy.Sage, 13f);
            b.style.width = 120;
            b.style.height = 60;
            b.tooltip = closed ? "Clique para abrir este lado" : "Clique para fechar este lado";
            return b;
        }

        /// <summary>Whether the part beyond a side turns with the gearbox.</summary>
        bool Joined(EntityManager em, MechanicalPart part, byte dir)
        {
            MechanicsState state = MechanicsApi.State(em);
            if (!state.Occupancy.TryGetValue(part.Anchor + Directions.Offset(dir), out Entity other) || other == _gearbox)
                return false;
            return em.GetComponentData<MechanicalPart>(other).Network == part.Network;
        }

        void SetClosed(ushort closed)
        {
            MechanicsApi.SetClosed(Em, _gearbox, closed);
            Sounds.Ui("select", 0.35f);
            _refresh = 0f;
            _windowAge = 3; // redraw on the next refresh, after the networks are rebuilt
            RenderWindow();
        }
    }
}
