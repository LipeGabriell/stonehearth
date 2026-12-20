using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// H1-3, escolhidas em 20/12. Atacar A: uma janela com quem vai (vida e o motivo de quem não
    /// pode), o objetivo (tempo e o que dá; "Retomar o estandarte" quando ele está lá), o que se
    /// sabe do acampamento e com quantos caídos o grupo recua. Atacar Fora A: com o grupo fora, a
    /// ficha ao lado do acampamento com o progresso do objetivo, o grupo com a vida, Trocar
    /// objetivo e Recuar.
    /// </summary>
    public partial class GameUI
    {
        CampObjective _attackObjective;
        bool _attackObjectiveSet, _attackSwap;

        static readonly CampObjective[] ObjectiveOrder = { CampObjective.FreeCaptives, CampObjective.BurnDepot, CampObjective.Loot, CampObjective.Totem, CampObjective.Banner };

        /// <summary>O botão Atacar (ficha do acampamento, faixa de Defesa, aviso do estandarte):
        /// sem grupo fora, a janela de atacar; com ele, a ficha do grupo ao lado do acampamento.</summary>
        public void OpenAttack(CampObjective? objective = null)
        {
            if (objective.HasValue) { _attackObjective = objective.Value; _attackObjectiveSet = true; }
            _attackSwap = false;
            OpenWindow(CampAssaults.Out(Em) ? "atacar-fora" : "atacar");
        }

        static string ObjectiveTitle(CampObjective o) => o switch
        {
            CampObjective.FreeCaptives => "Abrir a jaula",
            CampObjective.BurnDepot => "Queimar o depósito",
            CampObjective.Loot => "Saquear",
            CampObjective.Banner => "Retomar o estandarte",
            _ => "Derrubar o totem",
        };

        static string ObjectiveIcon(CampObjective o) => o switch
        {
            CampObjective.FreeCaptives => "icons/cadeado",
            CampObjective.BurnDepot => "icons/campfire",
            CampObjective.Loot => "icons/pouch",
            CampObjective.Banner => "icons/flag",
            _ => "icons/espadas",
        };

        /// <summary>Por que o objetivo não pode ser escolhido agora, numa etiqueta (null: pode).</summary>
        static string ObjectiveBlock(EntityManager em, CampObjective o)
        {
            if (o == CampObjective.Totem && CampAssaults.ChiefAtCamp(em)) return "chefe em casa";
            return CampAssaults.Unworkable(em, o);
        }

        /// <summary>O que o objetivo dá, numa etiqueta.</summary>
        static string ObjectiveGain(EntityManager em, CampObjective o) => o switch
        {
            CampObjective.FreeCaptives => Defense.Captives(em).Count == 1 ? "1 cativo" : $"{Defense.Captives(em).Count} cativos",
            CampObjective.BurnDepot => $"Suprimento −{CampRules.SupplyBurnt:0}",
            CampObjective.Loot => $"Suprimento −{CampRules.SupplyPerPile:0}",
            CampObjective.Banner => "estandarte de volta",
            _ => "acampamento desfeito",
        };

        static string ObjectiveTime(CampObjective o) => o == CampObjective.Loot ? "por carga" : $"{CampAssaults.Seconds(o):0} s";

        /// <summary>Com quantos caídos (ou sem forças) o grupo recua sozinho: metade.</summary>
        static int FallBackAt(int fighters) => (fighters + 1) / 2;

        // ------------------------------------------------------------------ Atacar A

        void AttackWindow()
        {
            EntityManager em = Em;
            _windowTitle.text = "Atacar o acampamento";
            WindowIcon("icons/espadas");
            if (CampAssaults.Out(em)) { OpenWindow("atacar-fora"); return; }
            if (!OrcCamps.Has(em, out Entity colony, out OrcCamp camp) || !camp.Built) { Add(Cozy.Chip("não há acampamento")); return; }
            double now = em.GetComponentData<WorldTime>(colony).Seconds;

            var body = Cozy.Row(0);
            body.style.alignItems = Align.FlexStart;
            Add(body);

            // Quem vai.
            List<(Entity v, string why)> fighters = CampAssaults.Fighters(em);
            fighters.Sort((a, b) => (a.why == null ? 0 : 1).CompareTo(b.why == null ? 0 : 1));
            var ready = new List<Entity>();
            foreach (var (v, why) in fighters) if (why == null) ready.Add(v);
            PickFor("atacar", ready);
            VisualElement who = Cozy.Section("Quem vai", "icons/people", extra: $"{_picked.Count} de {fighters.Count}");
            who.style.flexGrow = 1.15f;
            who.style.flexBasis = 0;
            who.style.marginRight = 20;
            VisualElement list = Cozy.Inset();
            for (int i = 0; i < fighters.Count; i++)
            {
                (Entity v, string why) = fighters[i];
                list.Add(FighterRow(v, i == 0, why == null, true, why ?? Professions.Name(em.GetComponentData<Villager>(v).Profession), why == null ? Cozy.ChipKind.Plain : Cozy.ChipKind.Alarm));
            }
            if (fighters.Count == 0) list.Add(Cozy.Txt("ninguém luta", 13f, Cozy.CremeSuave));
            who.Add(list);
            body.Add(who);

            var right = Cozy.Column();
            right.style.flexGrow = 1;
            right.style.flexBasis = 0;
            body.Add(right);

            // O objetivo.
            if (!_attackObjectiveSet || ObjectiveBlock(em, _attackObjective) != null)
            {
                _attackObjectiveSet = true;
                foreach (CampObjective o in ObjectiveOrder)
                    if (ObjectiveBlock(em, o) == null) { _attackObjective = o; break; }
            }
            VisualElement goal = Cozy.Section("Objetivo", "icons/estrela");
            var grid = Cozy.Row(0);
            grid.style.flexWrap = Wrap.Wrap;
            grid.style.justifyContent = Justify.SpaceBetween;
            foreach (CampObjective o in ObjectiveOrder)
            {
                if (o == CampObjective.Banner && !Banners.AtTheCamp(em)) continue; // H1-4: só quando ele está lá
                grid.Add(ObjectiveTile(em, o, _attackObjective == o, () => { _attackObjective = o; RenderWindow(); }));
            }
            goal.Add(grid);
            goal.style.marginBottom = 16;
            right.Add(goal);

            // Lá.
            VisualElement there = Cozy.Section("Lá", "icons/olho");
            string seen;
            if (camp.SeenAt <= 0) seen = "nunca visto";
            else
            {
                int hours = (int)math.floor((now - camp.SeenAt) / (WorldTime.DayLength / 24.0));
                seen = hours < 1 ? "visto agora" : $"visto há {hours} h";
            }
            float3 from = VillagerBody.Centre(Defense.RallyPoint(em));
            float3 to = VillagerBody.Centre(camp.Center);
            float blocks = math.distance(from.xz, to.xz);
            there.Add(ChipLine(Cozy.Chip(seen, Cozy.ChipKind.Info),
                Cozy.Chip(camp.SeenAt > 0 ? $"{camp.SeenWarriors} guerreiros" : "? guerreiros", Cozy.ChipKind.Plain, "icons/espadas", Cozy.Telha),
                OrcPatrols.Status(em) == "patrulha fora" ? Cozy.Chip("patrulha fora", Cozy.ChipKind.Honey) : null,
                Cozy.Chip($"{blocks:0} blocos · {PtMinutes(Ambushes.WalkMinutes(from, to))}", Cozy.ChipKind.Plain, "icons/estrada", Cozy.Mel)));
            right.Add(there);

            // O rodapé: com quantos caídos recua, e Partir.
            var going = new List<Entity>();
            foreach (Entity v in ready) if (_picked.Contains(v)) going.Add(v);
            VisualElement fall = Cozy.Chip($"recua com {FallBackAt(going.Count)} {(FallBackAt(going.Count) == 1 ? "caído" : "caídos")}");
            fall.tooltip = "O grupo recua sozinho com metade caída";
            Foot(fall);
            Foot(Cozy.Grow());
            string blocked = CampAssaults.Blocked(em);
            CampObjective objective = _attackObjective;
            Button go = Cozy.Btn($"Partir · {going.Count}", () =>
            {
                if (!CampAssaults.Send(Em, going, objective, out string no)) { if (ToolController.Instance != null) ToolController.Instance.Message = "Não deu: " + no + "."; RenderWindow(); return; }
                _attackObjectiveSet = false;
                OpenWindow("atacar-fora");
            }, Cozy.BtnKind.Alarm, "icons/espadas", iconTint: Cozy.Creme);
            bool can = going.Count > 0 && blocked == null && ObjectiveBlock(em, objective) == null;
            go.SetEnabled(can);
            if (blocked != null) go.tooltip = Capital(blocked);
            Foot(go);
        }

        /// <summary>Um objetivo para escolher: ícone e nome, o tempo e o que dá (ou por que não).</summary>
        VisualElement ObjectiveTile(EntityManager em, CampObjective o, bool chosen, System.Action pick)
        {
            string block = ObjectiveBlock(em, o);
            var tile = Cozy.Column();
            tile.style.width = Length.Percent(49);
            tile.style.marginBottom = 8;
            tile.style.paddingLeft = tile.style.paddingRight = 10;
            tile.style.paddingTop = tile.style.paddingBottom = 8;
            tile.style.backgroundColor = chosen ? Cozy.Madeira : Cozy.Fundo;
            Cozy.Border(tile, chosen ? Cozy.Mel : Cozy.Moldura, 2f);
            var head = Cozy.Row(0);
            head.style.alignItems = Align.Center;
            head.style.marginBottom = 6;
            VisualElement icon = Cozy.Icon(ObjectiveIcon(o), Cozy.Mel, 24f);
            icon.style.marginRight = 8;
            head.Add(icon);
            head.Add(Cozy.Text(ObjectiveTitle(o), 13f, chosen ? Cozy.Mel : Cozy.Creme, bold: true));
            tile.Add(head);
            var chips = Cozy.Row(0);
            chips.style.flexWrap = Wrap.Wrap;
            VisualElement time = Cozy.Chip(ObjectiveTime(o), Cozy.ChipKind.Plain, "icons/hourglass", Cozy.Mel);
            time.style.marginRight = 6;
            chips.Add(time);
            chips.Add(block != null ? Cozy.Chip(block, Cozy.ChipKind.Alarm) : Cozy.Chip(ObjectiveGain(em, o), Cozy.ChipKind.Good));
            tile.Add(chips);
            if (block != null) tile.style.opacity = 0.5f;
            else
            {
                tile.pickingMode = PickingMode.Position;
                tile.RegisterCallback<ClickEvent>(_ => pick());
            }
            return tile;
        }

        // ------------------------------------------------------------------ Atacar Fora A

        void AttackOutWindow()
        {
            EntityManager em = Em;
            WindowIcon("icons/espadas");
            if (!CampAssaults.Has(em, out _, out CampAssault a))
            {
                _windowTitle.text = "Grupo no acampamento";
                Add(Cozy.Chip("voltou"));
                return;
            }
            _windowTitle.text = a.Phase == AssaultPhase.Going ? "Grupo a caminho" : a.Phase == AssaultPhase.Fighting ? "Grupo no acampamento" : "Grupo voltando";

            // O objetivo e quanto falta.
            var goal = Cozy.Row(0);
            goal.style.alignItems = Align.Center;
            goal.style.marginBottom = 12;
            VisualElement icon = Cozy.Icon(ObjectiveIcon(a.Objective), Cozy.Mel, 24f);
            icon.style.marginRight = 10;
            goal.Add(icon);
            Label name = Cozy.Text(ObjectiveTitle(a.Objective), 13f, Cozy.Creme, bold: true);
            name.style.width = 130;
            goal.Add(name);
            float need = CampAssaults.Seconds(a.Objective);
            float done = need > 0f ? CampAssaults.Progress(em, a.Objective) : 0f;
            VisualElement bar = Cozy.Meter(done, Cozy.Mel, 12f);
            bar.style.marginRight = 10;
            goal.Add(bar);
            string block = a.Objective == CampObjective.Totem && a.Phase == AssaultPhase.Fighting ? CampAssaults.TotemBlock(em) : null;
            goal.Add(block != null ? Cozy.Chip("chefe em casa", Cozy.ChipKind.Alarm)
                : need > 0f ? Cozy.Chip($"{math.ceil(need * (1f - done)):0} s") : Cozy.Chip($"{CampAssaults.LootPiles(em)} cargas"));
            Add(goal);

            // O grupo, com a vida.
            int fighters = 0, down = 0;
            var people = Cozy.Column();
            people.style.marginBottom = 10;
            foreach (Entity v in CampAssaults.Members(em))
            {
                Villager who = em.GetComponentData<Villager>(v);
                bool freed = em.GetComponentData<Assaulting>(v).Freed;
                bool ko = em.HasComponent<KnockedOut>(v);
                if (!freed)
                {
                    fighters++;
                    if (CampAssaults.Spent(em, v)) down++;
                }
                var row = Cozy.Row(0);
                row.style.alignItems = Align.Center;
                row.style.marginBottom = 6;
                var face = new VisualElement();
                face.style.width = face.style.height = 28;
                face.style.marginRight = 8;
                face.style.alignItems = Align.Center;
                face.style.justifyContent = Justify.Center;
                face.style.backgroundColor = Cozy.Madeira;
                Cozy.Border(face, Cozy.Moldura, 2f);
                face.Add(Cozy.ProfessionIcon(who.Profession, 22f));
                row.Add(face);
                Label n = Cozy.Text(who.Name.ToString(), 13f, Cozy.Creme, bold: true);
                n.style.width = 80;
                row.Add(n);
                float health = em.GetComponentData<VillagerNeeds>(v).Health;
                row.Add(Cozy.Meter(ko ? 0f : health, Cozy.Telha, 12f));
                if (ko) { VisualElement c = Cozy.Chip("caído", Cozy.ChipKind.Alarm); c.style.marginLeft = 8; row.Add(c); }
                else if (freed) { VisualElement c = Cozy.Chip("solto", Cozy.ChipKind.Good); c.style.marginLeft = 8; row.Add(c); }
                people.Add(row);
            }
            Add(people);

            int orcs = OrcsAtCamp(em);
            int more = math.max(1, FallBackAt(fighters) - down);
            VisualElement fall = Cozy.Chip($"recua com +{more} {(more == 1 ? "caído" : "caídos")}", Cozy.ChipKind.Alarm);
            fall.tooltip = "Com mais caídos o grupo recua";
            Add(ChipLine(Cozy.Chip($"{orcs} {(orcs == 1 ? "orc" : "orcs")} de pé", Cozy.ChipKind.Plain, "icons/espadas", Cozy.Telha), a.Phase == AssaultPhase.Homeward ? null : fall));

            if (a.Phase == AssaultPhase.Homeward) return;
            if (_attackSwap)
            {
                var others = Cozy.Row(0);
                others.style.flexWrap = Wrap.Wrap;
                others.style.marginBottom = 8;
                foreach (CampObjective o in ObjectiveOrder)
                {
                    if (o == a.Objective || o == CampObjective.Banner && !Banners.AtTheCamp(em)) continue;
                    CampObjective chosen = o;
                    string why = CampAssaults.Unworkable(em, o);
                    Button b = Cozy.Btn(ObjectiveTitle(o), () =>
                    {
                        if (!CampAssaults.Choose(Em, chosen, out string no) && ToolController.Instance != null) ToolController.Instance.Message = "Não deu: " + no + ".";
                        _attackSwap = false;
                        RenderWindow();
                    }, Cozy.BtnKind.Secondary, ObjectiveIcon(o), small: true);
                    b.style.marginRight = 6;
                    b.style.marginBottom = 6;
                    b.SetEnabled(why == null);
                    if (why != null) b.tooltip = Capital(why);
                    others.Add(b);
                }
                Add(others);
            }
            var actions = Cozy.Row(0);
            actions.style.justifyContent = Justify.FlexEnd;
            Button swap = Cozy.Btn("Trocar objetivo", () => { _attackSwap = !_attackSwap; RenderWindow(); }, Cozy.BtnKind.Secondary, "icons/arrow_rotate");
            swap.style.marginRight = 8;
            actions.Add(swap);
            actions.Add(Cozy.Btn("Recuar", () => { CampAssaults.Retreat(Em); RenderWindow(); }, Cozy.BtnKind.Alarm, "icons/porta_saida", iconTint: Cozy.Creme));
            Add(actions);
        }

        /// <summary>Orcs de pé no acampamento (fora da estrada).</summary>
        static int OrcsAtCamp(EntityManager em)
        {
            if (!OrcCamps.Has(em, out _, out OrcCamp camp) || !camp.Built) return 0;
            float3 totem = VillagerBody.Centre(camp.Center);
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Raider>(), ComponentType.Exclude<Travelling>());
            using var all = q.ToComponentDataArray<Raider>(Allocator.Temp);
            int n = 0;
            foreach (Raider r in all)
                if (r.Health > 0f && r.State != RaiderState.Gone && math.distance(r.Position.xz, totem.xz) <= CampRules.CampRadius + CampRules.ChaseBlocks) n++;
            return n;
        }
    }
}
