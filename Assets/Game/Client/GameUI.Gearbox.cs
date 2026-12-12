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
        Entity _gearbox, _bed;

        /// <summary>A bed's window: whose it is, and a way to give it to someone else.</summary>
        public void OpenBed(Entity bed)
        {
            _bed = bed;
            OpenWindow("cama");
        }

        void BedWindow()
        {
            EntityManager em = Em;
            _windowTitle.text = "Cama";
            if (_bed == Entity.Null || !em.Exists(_bed) || !em.HasComponent<MechanicalPart>(_bed))
            {
                Add(Cozy.Text("Esta cama não existe mais.", 13f, Cozy.InkSoft));
                return;
            }
            int owner = em.HasComponent<Hearth.Village.BedOwner>(_bed) ? em.GetComponentData<Hearth.Village.BedOwner>(_bed).OwnerId : 0;
            Entity ownerEntity = Hearth.Village.ColonyLog.Find(em, owner);
            string name = owner == Hearth.Village.Travellers.BedForTravellers ? "viajantes"
                : ownerEntity != Entity.Null ? em.GetComponentData<Hearth.Village.Villager>(ownerEntity).Name.ToString() : "ninguém";
            Add(Cozy.Text($"Cama de: {name}", 16f, Cozy.WoodDark, bold: true));
            Add(Cozy.Text("Dar a cama para:", 12f, Cozy.InkSoft));
            var list = Cozy.Row(4);
            list.style.flexWrap = Wrap.Wrap;
            using var q = em.CreateEntityQuery(typeof(Hearth.Village.Villager));
            using var all = q.ToEntityArray(Unity.Collections.Allocator.Temp);
            Entity bed = _bed;
            foreach (Entity v in all)
            {
                Hearth.Village.Villager villager = em.GetComponentData<Hearth.Village.Villager>(v);
                if (villager.IsTrader) continue;
                int id = villager.Id;
                list.Add(Cozy.Button(villager.Name.ToString(), () => GiveBed(bed, id), id == owner ? Cozy.Honey : Cozy.CreamDark, 12f));
            }
            list.Add(Cozy.Button("Ninguém", () => GiveBed(bed, 0), owner == 0 ? Cozy.Honey : Cozy.CreamDark, 12f));
            Button travellers = Cozy.Button("Para viajantes", () => GiveBed(bed, Hearth.Village.Travellers.BedForTravellers), owner == Hearth.Village.Travellers.BedForTravellers ? Cozy.Honey : Cozy.CreamDark, 12f);
            travellers.tooltip = "Fica reservada para quem passa pela vila: com ela, o viajante dorme aqui e às vezes deixa um presente.";
            list.Add(travellers);
            bool infirmary = Hearth.Village.Colds.IsInfirmary(em, bed);
            Button care = Cozy.Button(infirmary ? "✚ Enfermaria (ligada)" : "✚ Enfermaria", () =>
            {
                Hearth.Village.Colds.SetInfirmary(Em, bed, !Hearth.Village.Colds.IsInfirmary(Em, bed));
                if (Hearth.Village.Colds.IsInfirmary(Em, bed)) GiveBed(bed, 0); else RenderWindow();
            }, infirmary ? Cozy.Sage : Cozy.CreamDark, 12f);
            care.tooltip = "Cama de enfermaria: doentes e fracos dormem aqui primeiro e saram mais rápido; os saudáveis não a usam.";
            list.Add(care);
            Add(list);
            Add(Cozy.Text("Cada um volta à sua cama toda noite. Se a dele estiver ocupada, dorme em outra livre, sem ficar chateado.", 11f, Cozy.InkSoft));
        }

        void GiveBed(Entity bed, int ownerId)
        {
            EntityManager em = Em;
            if (!em.Exists(bed)) return;
            // One bed each: whoever gets this one gives up any other.
            using (var q = em.CreateEntityQuery(typeof(Hearth.Village.BedOwner)))
            using (var beds = q.ToEntityArray(Unity.Collections.Allocator.Temp))
                foreach (Entity other in beds)
                    if (ownerId > 0 && other != bed && em.GetComponentData<Hearth.Village.BedOwner>(other).OwnerId == ownerId)
                        em.SetComponentData(other, new Hearth.Village.BedOwner());
            if (em.HasComponent<Hearth.Village.BedOwner>(bed)) em.SetComponentData(bed, new Hearth.Village.BedOwner { OwnerId = ownerId });
            else em.AddComponentData(bed, new Hearth.Village.BedOwner { OwnerId = ownerId });
            RenderWindow();
        }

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
