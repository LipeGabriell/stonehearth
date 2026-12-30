using Hearth.Village;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// H1-1, H1-2 and H1-3: the orc camp's sheet (Acampamento A, chosen on 19/12), beside the camp
    /// when it is clicked. Who saw it and how far it is; warriors, supply and alert in bars with
    /// their word; its structures; the toll while a band gathers, and the attack (which opens the
    /// defence strip, where the objective and who goes are chosen).
    /// </summary>
    public partial class GameUI
    {
        /// <summary>O acampamento da ficha aberta (0: o de frente).</summary>
        int _campShown;

        public void OpenCamp(int campId = 0)
        {
            _campShown = campId;
            OpenWindow("acampamento");
        }

        /// <summary>A click on the ground this near the totem is a click on the camp.</summary>
        public static bool IsCampAt(EntityManager em, int3 cell, out int campId)
        {
            campId = 0;
            foreach (Entity e in OrcCamps.All(em))
            {
                OrcCamp camp = em.GetComponentData<OrcCamp>(e);
                if (!camp.Built || math.cmax(math.abs(cell.xz - camp.Center.xz)) > camp.Radius || math.abs(cell.y - camp.Center.y) > 6) continue;
                campId = camp.CampId;
                return true;
            }
            return false;
        }

        /// <summary>A direction as the compass says it, from the village (+z is north, +x east).</summary>
        static string CompassWord(float2 d)
        {
            if (math.lengthsq(d) < 1e-4f) return "aqui";
            float angle = math.degrees(math.atan2(d.x, d.y)); // 0 north, 90 east
            int sector = (int)math.floor((angle + 360f + 22.5f) / 45f) % 8;
            return sector switch
            {
                0 => "a norte",
                1 => "a nordeste",
                2 => "a leste",
                3 => "a sudeste",
                4 => "a sul",
                5 => "a sudoeste",
                6 => "a oeste",
                _ => "a noroeste",
            };
        }

        void CampWindow()
        {
            EntityManager em = Em;
            _windowTitle.text = "Acampamento orc";
            WindowIcon("icons/sword");
            if (!OrcCamps.Of(em, _campShown, out _, out OrcCamp camp) || !camp.Built)
            {
                Add(Cozy.Chip("desfeito", Cozy.ChipKind.Plain));
                return;
            }
            Entity colony = Colony.Ensure(em);
            double now = em.GetComponentData<WorldTime>(colony).Seconds;
            var body = Cozy.Column();
            Add(body);

            // Who saw it, and where it is.
            var top = Cozy.Row(0);
            top.style.flexWrap = Wrap.Wrap;
            top.style.marginBottom = 12;
            top.Add(ClanArt.Tag(camp.Clan));
            VisualElement size = Cozy.Chip(CampTiers.Name(camp.Tier) + (camp.WorkEnds > 0 ? " · em obras" : ""));
            size.style.marginRight = 6;
            CampTier most = CampTiers.Allowed(em, camp);
            size.tooltip = camp.WorkEnds > 0 ? $"Fica maior em {math.max(0.0, (camp.WorkEnds - now) / WorldTime.DayLength):0.#} dias"
                : camp.Tier < most ? $"Cresce com {CampTiers.MostWarriors(camp.Tier) - 1} guerreiros e {CampTiers.MostSupply(camp.Tier) * CampTiers.FullSupply:0} de suprimento por {CampTiers.FullDays} dias" : "Não cresce mais por agora";
            top.Add(size);
            int away = OrcCamps.BandOut(em, camp.CampId).Count + OrcPatrols.Members(em, camp.CampId).Count;
            if (away > 0)
            {
                VisualElement outs = Cozy.Chip($"{away} fora");
                outs.style.marginRight = 6;
                top.Add(outs);
            }
            string seen;
            if (camp.SeenAt <= 0) seen = "nunca visto";
            else
            {
                int hours = (int)math.floor((now - camp.SeenAt) / (WorldTime.DayLength / 24.0));
                Entity who = camp.SeenBy != 0 ? ColonyLog.Find(em, camp.SeenBy) : Entity.Null;
                string by = who != Entity.Null && em.Exists(who) && em.HasComponent<Villager>(who) ? $" por {em.GetComponentData<Villager>(who).Name}" : "";
                seen = (hours < 1 ? "visto agora" : $"visto há {hours} h") + by;
            }
            VisualElement seenChip = Cozy.Chip(seen, Cozy.ChipKind.Info);
            seenChip.tooltip = "Números exatos só enquanto alguém viu o acampamento no último dia";
            seenChip.style.marginRight = 6;
            top.Add(seenChip);
            if (em.HasComponent<ColonyBanner>(colony))
            {
                int3 banner = em.GetComponentData<ColonyBanner>(colony).Cell;
                float2 d = camp.Center.xz - banner.xz;
                VisualElement where = Cozy.Chip($"{math.length(d):0} blocos {CompassWord(d)}");
                where.style.marginRight = 6;
                top.Add(where);
            }
            if (OrcPatrols.Out(em, camp.CampId)) top.Add(Cozy.Chip("patrulha fora", Cozy.ChipKind.Bad));
            body.Add(top);

            // Warriors, supply, alert.
            bool fresh = camp.SeenAt > 0 && now - camp.SeenAt <= WorldTime.DayLength;
            string warriors = fresh ? $"{camp.SeenWarriors} de {math.max(CampTiers.MostWarriors(camp.Tier), camp.SeenWarriors)}"
                : camp.SeenAt > 0 ? $"cerca de {camp.SeenWarriors}" : "?";
            float known = camp.SeenAt > 0 ? camp.SeenWarriors / (float)CampTiers.MostWarriors(camp.Tier) : 0f;
            body.Add(CampRow("icons/espadas", "Guerreiros", known, Cozy.Telha, -1f, warriors,
                $"Um novo a cada {CampTiers.GrowEvery(camp.Tier):0.##} dias, se houver suprimento"));
            string supply = camp.Supply < CampRules.Scant ? "escasso" : camp.Supply >= CampRules.Plenty ? "farto" : "justo";
            body.Add(CampRow("icons/pouch", "Suprimento", camp.Supply / CampTiers.MostSupply(camp.Tier), Cozy.Mel, -1f, supply,
                $"Cada pilha roubada rende {CampRules.SupplyPerPile:0}; cada bando gasta {CampRules.SupplyPerBand:0}"));
            string alert = camp.Alert < CampRules.Calm ? "calmo" : camp.Alert >= CampRules.GatherAlert ? "reunindo" : "atento";
            body.Add(CampRow("icons/sino", "Alerta", camp.Alert / CampRules.MostAlert, Cozy.AlarmeVivo, CampRules.GatherAlert / CampRules.MostAlert, alert,
                $"Com {CampRules.GatherAlert:0} o bando se reúne"));

            // What stands there.
            var parts = Cozy.Row(0);
            parts.style.flexWrap = Wrap.Wrap;
            parts.style.marginTop = 4;
            int tents = 0;
            bool totem = false, depot = false, burnt = false, cage = false;
            using (var q = em.CreateEntityQuery(typeof(CampStructure)))
            using (var all = q.ToComponentDataArray<CampStructure>(Unity.Collections.Allocator.Temp))
                foreach (CampStructure s in all)
                    if (s.CampId == camp.CampId) switch (s.Kind)
                    {
                        case CampStructureKind.Totem: totem = true; break;
                        case CampStructureKind.Tent: tents++; break;
                        case CampStructureKind.Depot: depot = true; burnt |= s.Burnt; break;
                        case CampStructureKind.Cage: cage = true; break;
                    }
            void Part(string text, string icon, string tip)
            {
                VisualElement chip = Cozy.Chip(text, Cozy.ChipKind.Plain, icon, Cozy.Mel);
                chip.style.marginRight = 6;
                chip.style.marginBottom = 6;
                if (tip != null) chip.tooltip = tip;
                parts.Add(chip);
            }
            if (totem) Part("totem", "icons/flag", "Derrubado: o acampamento se desfaz");
            if (depot)
            {
                int piles = OrcCamps.Piles(camp.Supply);
                Part(burnt ? "depósito · queimado" : $"depósito · {piles} {(piles == 1 ? "pilha" : "pilhas")}", "icons/pouch", "O que foi roubado da vila");
            }
            if (cage)
            {
                var held = Defense.Captives(em, camp.CampId);
                string inside = held.Count == 0 ? "vazia" : held.Count == 1 ? em.GetComponentData<Villager>(held[0]).Name.ToString() : $"{held.Count} presos";
                Part($"jaula · {inside}", "icons/cadeado", null);
            }
            if (tents > 0) Part($"{tents} {(tents == 1 ? "tenda" : "tendas")}", "icons/church", $"Uma para cada {CampRules.WarriorsPerTent} guerreiros");
            body.Add(parts);

            // The toll while a band gathers; the attack.
            var actions = Cozy.Row(0);
            actions.style.justifyContent = Justify.FlexEnd;
            actions.style.marginTop = 6;
            bool gathering = em.HasComponent<RaidWarning>(colony) && OrcCamps.Same(em, em.GetComponentData<RaidWarning>(colony).CampId, camp.CampId) && camp.Band != BandPhase.Out && Defense.Toll(em) > 0;
            Button toll = Cozy.Btn(Defense.Toll(em) > 0 ? $"Pedágio · {Defense.Toll(em)}" : "Pedágio", () =>
            {
                if (!Defense.PayToll(Em, out string why) && ToolController.Instance != null) ToolController.Instance.Message = "Não deu: " + why + ".";
                RenderWindow();
            }, Cozy.BtnKind.Secondary, "icons/coins");
            toll.SetEnabled(gathering);
            if (!gathering) toll.style.opacity = 0.5f;
            toll.tooltip = gathering ? $"O bando se desfaz e o alerta cai {CampRules.AlertPerToll:0}" : Defense.Toll(em) <= 0 ? "Os orcs não aceitam mais pedágio" : "Só enquanto o bando se reúne";
            toll.style.marginRight = 8;
            actions.Add(toll);
            Button attack = Cozy.Btn("Atacar", () =>
            {
                _attackCamp = _campShown;
                CloseWindow();
                OpenSubmenu("defesa");
            }, Cozy.BtnKind.Alarm, "icons/espadas", iconTint: Cozy.Creme);
            attack.tooltip = "Escolher quem vai e o objetivo";
            actions.Add(attack);
            body.Add(actions);
        }

        /// <summary>A line of the sheet: icon, name, a bar (with a mark where something happens) and its word.</summary>
        static VisualElement CampRow(string icon, string label, float fill, Color color, float mark, string word, string tip)
        {
            var row = Cozy.Row(8);
            row.style.alignItems = Align.Center;
            row.tooltip = tip;
            VisualElement i = Cozy.Icon(icon, Cozy.Mel, 24f);
            i.style.marginRight = 10;
            row.Add(i);
            Label name = Cozy.Txt(label, 14f, Cozy.Creme);
            name.style.width = 96;
            row.Add(name);
            var bar = new VisualElement();
            bar.style.flexGrow = 1;
            bar.style.height = 14;
            bar.style.marginRight = 10;
            bar.Add(Cozy.Meter(fill, color, 14f));
            if (mark >= 0f)
            {
                // The line the alert crosses for the band to gather (drawn over the bar's frame).
                var line = new VisualElement { pickingMode = PickingMode.Ignore };
                line.style.position = Position.Absolute;
                line.style.left = Length.Percent(math.clamp(mark, 0f, 1f) * 100f);
                line.style.top = -4;
                line.style.bottom = -4;
                line.style.width = 2;
                line.style.backgroundColor = Cozy.Creme;
                bar.Add(line);
            }
            row.Add(bar);
            VisualElement chip = Cozy.Chip(word);
            chip.style.minWidth = 86;
            chip.style.justifyContent = Justify.Center;
            row.Add(chip);
            return row;
        }

        /// <summary>O acampamento que recebe o tributo (0: o de frente).</summary>
        int _tributeCamp;

        /// <summary>Com mais de um acampamento conhecido, para qual deles vai o tributo.</summary>
        void TributeTargets(VisualElement into, EntityManager em)
        {
            if (!OrcCamps.Stands(em, _tributeCamp)) _tributeCamp = 0;
            var known = new System.Collections.Generic.List<OrcCamp>();
            foreach (Entity e in OrcCamps.All(em))
            {
                OrcCamp c = em.GetComponentData<OrcCamp>(e);
                if (c.Built && c.SeenAt > 0) known.Add(c);
            }
            if (known.Count == 0) return;
            if (!OrcCamps.Stands(em, _tributeCamp)) _tributeCamp = known[0].CampId;
            if (known.Count == 1) return;
            var row = Cozy.Row(4);
            row.style.flexWrap = Wrap.Wrap;
            foreach (OrcCamp c in known)
            {
                int id = c.CampId;
                Button b = Cozy.Button(ClanRules.Name(c.Clan), () => { _tributeCamp = id; RenderWindow(); }, ClanArt.Cloth(c.Clan), 12f);
                b.SetEnabled(!OrcCamps.Same(em, id, _tributeCamp));
                row.Add(b);
            }
            into.Add(row);
        }

        /// <summary>Per frame while the camp's sheet is open: it stands beside the camp on the screen.</summary>
        void UpdateCampSheet()
        {
            if (!WindowOpen || _windowKind != "acampamento" || _camera == null) return;
            if (!OrcCamps.Of(Em, _campShown, out _, out OrcCamp camp) || !camp.Built) return;
            float left = 0f, top = 0f;
            if (WorldToPanel(new Vector3(camp.Center.x + 0.5f, camp.Center.y + 1f, camp.Center.z + 0.5f), out Vector2 panel))
            {
                left = panel.x + 110f;
                top = panel.y - 120f;
            }
            float width = _root.layout.width > 0f ? _root.layout.width : 1600f, height = _root.layout.height > 0f ? _root.layout.height : 900f;
            float w = _window.layout.width > 0f ? _window.layout.width : 420f, h = _window.layout.height > 0f ? _window.layout.height : 330f;
            // Kept on the screen, clear of the clock and of the command bar.
            _window.style.left = math.clamp(left, 12f, math.max(12f, width - w - 12f));
            _window.style.top = math.clamp(top, 80f, math.max(80f, height - h - 120f));
        }
    }
}
