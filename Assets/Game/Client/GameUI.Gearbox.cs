using Hearth.Voxels.Mechanics;
using Hearth.Voxels.Construction;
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
            if (_bed == Entity.Null || !em.Exists(_bed) || !em.HasComponent<MechanicalPart>(_bed))
            {
                ObjectIdentity("Cama", SheetItem(Item.Bed), "Cama removida");
                return;
            }
            int owner = em.HasComponent<Hearth.Village.BedOwner>(_bed) ? em.GetComponentData<Hearth.Village.BedOwner>(_bed).OwnerId : 0;
            Entity ownerEntity = Hearth.Village.ColonyLog.Find(em, owner);
            Entity bed = _bed;
            bool infirmary = Hearth.Village.Colds.IsInfirmary(em, bed);
            string state = infirmary ? "Enfermaria" : owner == Hearth.Village.Travellers.BedForTravellers ? "Para viajantes"
                : ownerEntity != Entity.Null ? $"De {em.GetComponentData<Hearth.Village.Villager>(ownerEntity).Name}" : "Livre";
            ObjectIdentity("Cama", SheetItem(Item.Bed), state);
            PartActions(_bed);
            Add(Cozy.Txt("Reservar para", 13f, Cozy.CremeSuave));
            var list = Cozy.Row(4);
            list.style.flexWrap = Wrap.Wrap;
            using var q = em.CreateEntityQuery(typeof(Hearth.Village.Villager));
            using var all = q.ToEntityArray(Unity.Collections.Allocator.Temp);
            foreach (Entity v in all)
            {
                Hearth.Village.Villager villager = em.GetComponentData<Hearth.Village.Villager>(v);
                if (villager.IsTrader) continue;
                int id = villager.Id;
                list.Add(Cozy.Button(villager.Name.ToString(), () => GiveBed(bed, id), id == owner ? Cozy.Honey : Cozy.CreamDark, 12f));
            }
            list.Add(Cozy.Button("Deixar livre", () => GiveBed(bed, 0), owner == 0 ? Cozy.Honey : Cozy.CreamDark, 12f));
            list.Add(Cozy.Button("Viajantes", () => GiveBed(bed, Hearth.Village.Travellers.BedForTravellers),
                owner == Hearth.Village.Travellers.BedForTravellers ? Cozy.Honey : Cozy.CreamDark, 12f));
            Button care = Cozy.Button(infirmary ? "Desativar enfermaria" : "Usar como enfermaria", () =>
            {
                Hearth.Village.Colds.SetInfirmary(Em, bed, !Hearth.Village.Colds.IsInfirmary(Em, bed));
                if (Hearth.Village.Colds.IsInfirmary(Em, bed)) GiveBed(bed, 0); else RenderWindow();
            }, infirmary ? Cozy.Sage : Cozy.CreamDark, 12f);
            care.tooltip = "Reservada para doentes e feridos, que se recuperam mais rápido.";
            list.Add(care);
            Add(list);
        }

        Entity _engine;

        /// <summary>A siege engine's window: who works it and, for the catapult, where it aims.</summary>
        public void OpenEngine(Entity engine)
        {
            _engine = engine;
            OpenWindow("maquina");
        }

        void EngineWindow()
        {
            EntityManager em = Em;
            if (_engine == Entity.Null || !em.Exists(_engine) || !em.HasComponent<MechanicalPart>(_engine))
            {
                ObjectIdentity("Máquina de cerco", SheetIcon("icons/engrenagem"), "Máquina removida");
                return;
            }
            Entity engine = _engine;
            MechanicalPart part = em.GetComponentData<MechanicalPart>(engine);
            bool catapult = part.Kind == PartKind.Catapult;
            var crew = Hearth.Village.SiegeEngines.CrewOf(em, engine);
            int seats = Hearth.Village.SiegeEngines.CrewSize(part.Kind);
            int filled = (crew.Shooter != 0 ? 1 : 0) + (crew.Loader != 0 ? 1 : 0);
            string state = filled < seats ? $"Equipe {filled}/{seats}" : catapult && !crew.HasAim ? "Sem alvo" : "Pronta";
            // H2-6: montada só pelo Engenheiro; o motivo de bloqueio, a mão do mestre, desmontar e a lente.
            bool built = MechanicsSystem.IsBuilt(em, engine);
            string waiting = Hearth.Village.Engineers.Waiting(em, engine);
            Hearth.Village.EngineBuild eb = Hearth.Village.Engineers.Of(em, engine);
            if (!built) state = waiting != null ? Capital(waiting) : eb.Progress > 0f ? $"Montando {Mathf.RoundToInt(eb.Progress * 100f)}%" : "Aguardando material";
            else if (eb.Dismantling) state = waiting != null ? Capital(waiting) : $"Desmontando {Mathf.RoundToInt(eb.DismantleProgress * 100f)}%";
            ObjectIdentity(Capital(PartCatalog.Name(part.Kind)), SheetIcon("icons/engrenagem"), state, !built || filled < seats || (catapult && !crew.HasAim));
            PartActions(engine);
            if (built)
            {
                int bonus = Mathf.RoundToInt((Hearth.Village.EngineerRules.ReachFactor(eb.MasterLevel) - 1f) * 100f);
                string by = eb.MasterLevel switch { 3 => "engenheiro mestre", 2 => "engenheiro especialista", 1 => "engenheiro experiente", _ => "engenheiro iniciante" };
                Add(Cozy.Txt($"Montada por {by}" + (bonus > 0 ? $" (+{bonus}% alcance)" : "") + (eb.Lens ? " · lente de cristal" : "")
                    + $" · alcance {Hearth.Village.Engineers.Reach(em, engine).ToString("0.#", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"))}", 13f, Cozy.CremeSuave));
            }
            var engineer = Cozy.Row(6);
            engineer.Add(Cozy.Button(eb.Dismantling ? "Não desmontar" : "Desmontar", () =>
            {
                Hearth.Village.Engineers.OrderDismantle(Em, engine, !Hearth.Village.Engineers.Of(Em, engine).Dismantling, out _);
                if (!Em.Exists(engine)) CloseWindow(); else RenderWindow();
            }, Cozy.CreamDark, 12f));
            if (!catapult && built && !eb.Lens && Hearth.Village.DeepKnowledge.Has(em, Hearth.Village.Knowledge.Lens))
            {
                Button lens = Cozy.Button(eb.LensOrdered ? "Lente pedida" : "Montar lente", () =>
                {
                    if (!Hearth.Village.Engineers.OrderLens(Em, engine, out string why) && ToolController.Instance != null) ToolController.Instance.Message = "Não deu: " + why + ".";
                    RenderWindow();
                }, eb.LensOrdered ? Cozy.Honey : Cozy.Sage, 12f);
                lens.tooltip = $"Alcance +{Mathf.RoundToInt((Hearth.Village.DeepKnowledge.LensReach - 1f) * 100f)}%.";
                engineer.Add(lens);
            }
            Add(engineer);
            if (catapult)
            {
                var aim = Cozy.Row(6);
                aim.Add(Cozy.Button(crew.HasAim ? "Mudar alvo" : "Escolher alvo", () =>
                {
                    var tools = ToolController.Instance;
                    if (tools == null) return;
                    CloseWindow();
                    tools.AimedEngine = engine;
                    tools.SetTool(Tool.AimEngine);
                }, Cozy.Sage, 12f));
                if (crew.HasAim)
                {
                    int3 mark = crew.Aim;
                    aim.Add(Cozy.Button("Ver alvo", () => ShowOutpostLocation(mark), Cozy.CreamDark, 12f));
                }
                Add(aim);
            }
            Add(Cozy.Txt(catapult ? "Equipe · 2" : "Equipe · 1", 13f, Cozy.CremeSuave));
            var list = Cozy.Row(4);
            list.style.flexWrap = Wrap.Wrap;
            using var q = em.CreateEntityQuery(typeof(Hearth.Village.Villager));
            using var all = q.ToEntityArray(Unity.Collections.Allocator.Temp);
            foreach (Entity v in all)
            {
                Hearth.Village.Villager villager = em.GetComponentData<Hearth.Village.Villager>(v);
                if (villager.IsTrader || em.HasComponent<Hearth.Village.Child>(v)) continue;
                int id = villager.Id;
                bool on = id == crew.Shooter || id == crew.Loader;
                string role = !on ? "" : catapult ? (id == crew.Loader ? " · carrega" : " · atira") : "";
                Button pick = Cozy.Button(villager.Name + role, () => { Hearth.Village.SiegeEngines.Toggle(Em, engine, id); RenderWindow(); },
                    on ? Cozy.Honey : Cozy.CreamDark, 12f);
                int handling = Hearth.Village.Professions.Level(Hearth.Village.SiegeEngines.Handling(em, v));
                pick.tooltip = $"Músculo {villager.Stats.Muscle} · manejo {Hearth.Village.Professions.LevelName(Hearth.Village.SiegeEngines.Handling(em, v))}"
                    + (handling > 0 ? $" (recarga {15 * handling}% mais rápida)" : "");
                list.Add(pick);
            }
            Add(list);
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
            if (_gearbox == Entity.Null || !em.Exists(_gearbox) || !em.HasComponent<MechanicalPart>(_gearbox))
            {
                ObjectIdentity("Caixa de engrenagem", SheetIcon("icons/engrenagem"), "Caixa removida");
                return;
            }
            MechanicalPart part = em.GetComponentData<MechanicalPart>(_gearbox);
            int open = 0;
            foreach (byte direction in PartCatalog.Sides)
                if ((part.Closed & (1 << direction)) == 0) open++;
            ObjectIdentity("Caixa de engrenagem", SheetIcon("icons/engrenagem"), $"{open}/{PartCatalog.Sides.Length} conexões abertas");
            PartActions(_gearbox);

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
            var middle = Cozy.Icon("icons/engrenagem", Cozy.Creme, 28f);
            middle.style.position = Position.Absolute;
            middle.style.left = 124 + 46;
            middle.style.top = 68 + 16;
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
            presets.Add(Cozy.Btn("Abrir todas", () => SetClosed(0), small: true));
            presets.Add(Cozy.Btn("Fechar todas", () =>
            {
                ushort all = 0;
                foreach (byte d in PartCatalog.Sides) all |= (ushort)(1 << d);
                SetClosed(all);
            }, small: true));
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
            b.tooltip = closed ? "Abrir conexão" : "Fechar conexão";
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
