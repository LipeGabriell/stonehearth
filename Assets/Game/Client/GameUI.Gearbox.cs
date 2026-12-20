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

        /// <summary>
        /// Máquina A e B (escolhidas em 20/12): a ficha da máquina de cerco ao lado dela. Em montagem:
        /// o progresso, o tempo que falta e o motivo de estar parada. Pronta: o engenheiro e o nível
        /// (com o alcance que a mão dele dá), o operador, o alcance, a lente e Desmontar.
        /// </summary>
        void EngineWindow()
        {
            EntityManager em = Em;
            WindowIcon("icons/engrenagem");
            if (_engine == Entity.Null || !em.Exists(_engine) || !em.HasComponent<MechanicalPart>(_engine))
            {
                _windowTitle.text = "Máquina de cerco";
                Add(Cozy.Chip("desmontada"));
                return;
            }
            Entity engine = _engine;
            MechanicalPart part = em.GetComponentData<MechanicalPart>(engine);
            bool catapult = part.Kind == PartKind.Catapult;
            _windowTitle.text = Capital(PartCatalog.Name(part.Kind));
            var crew = Hearth.Village.SiegeEngines.CrewOf(em, engine);
            bool built = MechanicsSystem.IsBuilt(em, engine);
            Hearth.Village.EngineBuild eb = Hearth.Village.Engineers.Of(em, engine);
            var pt = System.Globalization.CultureInfo.GetCultureInfo("pt-BR");

            // A mão de quem monta: os engenheiros da vila (o de mais experiência primeiro).
            Entity engineer = Entity.Null;
            int best = -1;
            bool anyAwake = false;
            using (var q = em.CreateEntityQuery(typeof(Hearth.Village.Villager)))
            using (var all = q.ToEntityArray(Unity.Collections.Allocator.Temp))
                foreach (Entity v in all)
                {
                    Hearth.Village.Villager who = em.GetComponentData<Hearth.Village.Villager>(v);
                    if (who.Profession != Hearth.Village.Profession.Engineer || who.IsTrader || who.Retired || em.HasComponent<Hearth.Village.Captive>(v)) continue;
                    bool asleep = em.HasComponent<Hearth.Village.VillagerTask>(v) && em.GetComponentData<Hearth.Village.VillagerTask>(v).Kind == Hearth.Village.TaskKind.Sleep;
                    anyAwake |= !asleep;
                    int xp = who.Experience;
                    if (xp > best) { best = xp; engineer = v; }
                }

            if (!built || eb.Dismantling)
            {
                // Máquina A: montando (ou desmontando), quanto falta e por que está parada.
                float done = built ? eb.DismantleProgress : eb.Progress;
                float total = Hearth.Village.EngineerRules.BaseSeconds(part.Kind) * (built ? Hearth.Village.EngineerRules.DismantleShare : 1f);
                var row = Cozy.Row(0);
                row.style.alignItems = Align.Center;
                row.style.marginBottom = 12;
                VisualElement icon = Cozy.Icon("icons/hammer", Cozy.Mel, 24f);
                icon.style.marginRight = 10;
                row.Add(icon);
                Label word = Cozy.Text(built ? "Desmontando" : "Montando", 13f, Cozy.Creme, bold: true);
                word.style.width = 96;
                row.Add(word);
                VisualElement bar = Cozy.Meter(done, Cozy.Mel, 12f);
                bar.style.marginRight = 10;
                row.Add(bar);
                row.Add(Cozy.Chip($"{Mathf.CeilToInt(total * (1f - done))} s", Cozy.ChipKind.Plain, "icons/hourglass", Cozy.Mel));
                Add(row);
                string why = Hearth.Village.Engineers.Waiting(em, engine);
                Hearth.Village.ObjectBuild bill = em.HasComponent<Hearth.Village.ObjectBuild>(engine) ? em.GetComponentData<Hearth.Village.ObjectBuild>(engine) : default;
                if (why == null && !built && (bill.Have1 < bill.Need1 || bill.Have2 < bill.Need2)) why = "esperando material";
                else if (why == null && engineer != Entity.Null && !anyAwake) why = "engenheiro dormindo";
                if (why != null)
                {
                    VisualElement chip = Cozy.Chip(why, Cozy.ChipKind.Alarm);
                    chip.tooltip = "Só o engenheiro monta e conserta";
                    Add(ChipLine(chip));
                }
            }
            else
            {
                // Máquina B: o engenheiro e a mão dele no alcance.
                var who = Cozy.Row(0);
                who.style.alignItems = Align.Center;
                who.style.marginBottom = 10;
                var face = new VisualElement();
                face.style.width = face.style.height = 30;
                face.style.marginRight = 10;
                face.style.alignItems = Align.Center;
                face.style.justifyContent = Justify.Center;
                face.style.backgroundColor = Cozy.Madeira;
                Cozy.Border(face, Cozy.Moldura, 2f);
                face.Add(Cozy.ProfessionIcon(Hearth.Village.Profession.Engineer, 24f));
                who.Add(face);
                var text = Cozy.Column();
                text.style.flexGrow = 1;
                text.Add(Cozy.Text(engineer != Entity.Null ? em.GetComponentData<Hearth.Village.Villager>(engineer).Name.ToString() : "sem engenheiro", 13f, Cozy.Creme, bold: true));
                text.Add(Cozy.Txt($"engenheiro · nível {eb.MasterLevel}", 11f, Cozy.CremeSuave));
                who.Add(text);
                int bonus = Mathf.RoundToInt((Hearth.Village.EngineerRules.ReachFactor(eb.MasterLevel) - 1f) * 100f);
                VisualElement hand = Cozy.Chip($"alcance +{bonus}%", bonus > 0 ? Cozy.ChipKind.Good : Cozy.ChipKind.Plain);
                hand.tooltip = $"Mão do mestre: +{Mathf.RoundToInt(Hearth.Village.EngineerRules.ReachPerLevel * 100f)}% por nível";
                who.Add(hand);
                Add(who);
                string Name(int id)
                {
                    Entity v = id != 0 ? Hearth.Village.ColonyLog.Find(em, id) : Entity.Null;
                    return v != Entity.Null && em.Exists(v) ? em.GetComponentData<Hearth.Village.Villager>(v).Name.ToString() : "ninguém";
                }
                Add(ChipLine(Cozy.Chip($"operador · {Name(crew.Shooter)}", Cozy.ChipKind.Plain, "icons/person", Cozy.Mel),
                    catapult ? Cozy.Chip($"carrega · {Name(crew.Loader)}", Cozy.ChipKind.Plain, "icons/person", Cozy.Mel) : null,
                    Cozy.Chip($"alcance {Hearth.Village.Engineers.Reach(em, engine).ToString("0.#", pt)}"),
                    catapult ? Cozy.Chip(crew.HasAim ? "com alvo" : "sem alvo", crew.HasAim ? Cozy.ChipKind.Plain : Cozy.ChipKind.Alarm) : null));
                if (!catapult && Hearth.Village.DeepKnowledge.Has(em, Hearth.Village.Knowledge.Lens))
                {
                    var lensRow = Cozy.Row(0);
                    lensRow.style.alignItems = Align.Center;
                    lensRow.style.justifyContent = Justify.SpaceBetween;
                    lensRow.style.marginBottom = 8;
                    if (eb.Lens) lensRow.Add(Cozy.Chip("lente de cristal", Cozy.ChipKind.Good));
                    else
                    {
                        bool have = Colony.Stock(em).Get(Item.CrystalLens) > 0;
                        VisualElement stock = Cozy.Chip(have ? "lente no estoque" : "sem lente", have ? Cozy.ChipKind.Honey : Cozy.ChipKind.Plain);
                        stock.tooltip = $"Lente de cristal: alcance +{Mathf.RoundToInt((Hearth.Village.DeepKnowledge.LensReach - 1f) * 100f)}%";
                        lensRow.Add(stock);
                        Button lens = Cozy.Btn(eb.LensOrdered ? "Lente pedida" : $"Montar a lente · {Hearth.Village.EngineerRules.LensSeconds:0} s", () =>
                        {
                            if (!Hearth.Village.Engineers.OrderLens(Em, engine, out string why) && ToolController.Instance != null) ToolController.Instance.Message = "Não deu: " + why + ".";
                            RenderWindow();
                        }, Cozy.BtnKind.Primary);
                        lens.SetEnabled(have && !eb.LensOrdered);
                        lensRow.Add(lens);
                    }
                    Add(lensRow);
                }
            }

            var actions = Cozy.Row(0);
            actions.style.justifyContent = Justify.FlexEnd;
            actions.style.flexWrap = Wrap.Wrap;
            if (built && catapult)
            {
                Button aim = Cozy.Btn(crew.HasAim ? "Mudar alvo" : "Escolher alvo", () =>
                {
                    var tools = ToolController.Instance;
                    if (tools == null) return;
                    CloseWindow();
                    tools.AimedEngine = engine;
                    tools.SetTool(Tool.AimEngine);
                }, Cozy.BtnKind.Secondary, "icons/olho");
                aim.style.marginRight = 8;
                actions.Add(aim);
            }
            Button dismantle = Cozy.Btn(eb.Dismantling ? "Não desmontar" : "Desmontar", () =>
            {
                Hearth.Village.Engineers.OrderDismantle(Em, engine, !Hearth.Village.Engineers.Of(Em, engine).Dismantling, out _);
                if (!Em.Exists(engine)) CloseWindow(); else RenderWindow();
            }, Cozy.BtnKind.Secondary);
            dismantle.tooltip = "Devolve todo o material";
            actions.Add(dismantle);
            Add(actions);

            if (!built) return;
            // Quem opera: um clique põe ou tira da equipe.
            VisualElement team = Cozy.Section(catapult ? "Equipe" : "Operador", "icons/people", extra: catapult ? "2" : "1");
            team.style.marginTop = 12;
            var list = Cozy.Row(0);
            list.style.flexWrap = Wrap.Wrap;
            using (var q = em.CreateEntityQuery(typeof(Hearth.Village.Villager)))
            using (var all = q.ToEntityArray(Unity.Collections.Allocator.Temp))
                foreach (Entity v in all)
                {
                    Hearth.Village.Villager villager = em.GetComponentData<Hearth.Village.Villager>(v);
                    if (villager.IsTrader || em.HasComponent<Hearth.Village.Child>(v)) continue;
                    int id = villager.Id;
                    bool on = id == crew.Shooter || id == crew.Loader;
                    Button pick = Cozy.Btn(villager.Name.ToString(), () => { Hearth.Village.SiegeEngines.Toggle(Em, engine, id); RenderWindow(); }, on ? Cozy.BtnKind.Primary : Cozy.BtnKind.Secondary, small: true);
                    pick.style.marginRight = 4;
                    pick.style.marginBottom = 4;
                    int handling = Hearth.Village.Professions.Level(Hearth.Village.SiegeEngines.Handling(em, v));
                    pick.tooltip = $"Músculo {villager.Stats.Muscle} · manejo {Hearth.Village.Professions.LevelName(Hearth.Village.SiegeEngines.Handling(em, v))}"
                        + (handling > 0 ? $" (recarga {15 * handling}% mais rápida)" : "");
                    list.Add(pick);
                }
            team.Add(list);
            Add(team);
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
