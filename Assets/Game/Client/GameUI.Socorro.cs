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
    /// As janelas que um aviso abre (escolhidas em 20/12): Emboscada B e Posto atacado B (pausam e
    /// deixam escolher quem vai, cada um com de onde vem e o tempo até lá), Posto tomado A (a ficha
    /// ao lado do posto com o prazo e Retomar) e a da seca prevista.
    /// </summary>
    public partial class GameUI
    {
        void AlarmEnded(string title)
        {
            _windowTitle.text = title;
            Add(Cozy.Chip("acabou"));
        }

        /// <summary>O rodapé: um botão à esquerda, o principal à direita.</summary>
        void AlarmFoot(Button left, Button right)
        {
            if (left != null) Foot(left);
            Foot(Cozy.Grow());
            if (right != null) Foot(right);
        }

        // ------------------------------------------------------------------ emboscada

        void AmbushWindow()
        {
            EntityManager em = Em;
            AlarmHeader();
            WindowIcon("icons/espadas", Cozy.Creme);
            Entity meeting = Ambushes.MeetingNear(em, _alarmSpot);
            if (meeting == Entity.Null) { AlarmEnded("Emboscada"); return; }
            int3 spot = em.GetComponentData<TravelMeeting>(meeting).Cell;
            var sides = new List<Entity>();
            Ambushes.Sides(em, meeting, sides);
            int orcs = 0, ours = 0;
            bool neighbour = false;
            foreach (Entity g in sides)
            {
                TravelGroup t = em.GetComponentData<TravelGroup>(g);
                if (t.Faction == TravelFaction.Neighbour) neighbour = true;
                foreach (TravelMember x in em.GetBuffer<TravelMember>(g, true))
                {
                    if (!Travel.Standing(em, x.Member)) continue;
                    if (t.Faction == TravelFaction.Orcs) orcs++;
                    else ours++;
                }
            }
            Entity cart = Entity.Null;
            foreach (Entity c in Carts.All(em)) if (Ambushes.MeetingOf(em, c) == meeting) cart = c;
            _windowTitle.text = cart != Entity.Null ? "Carroça emboscada" : neighbour ? "Caravana vizinha em apuros" : "Emboscada na estrada";
            if (cart != Entity.Null)
            {
                int escort = 0;
                foreach (Entity e in Ambushes.Escort(em, cart)) if (Travel.Standing(em, e)) escort++;
                int piles = Ambushes.Piles(em, cart);
                Add(ChipLine(Cozy.Chip($"{orcs} {(orcs == 1 ? "orc" : "orcs")}", Cozy.ChipKind.Plain, "icons/espadas", Cozy.Telha),
                    Cozy.Chip($"escolta {escort}", Cozy.ChipKind.Plain, "icons/people", Cozy.Mel),
                    Cozy.Chip($"{piles} {(piles == 1 ? "pilha" : "pilhas")}", Cozy.ChipKind.Plain, "icons/pouch", Cozy.Mel)));
            }
            else
                Add(ChipLine(Cozy.Chip($"{orcs} {(orcs == 1 ? "orc" : "orcs")}", Cozy.ChipKind.Plain, "icons/espadas", Cozy.Telha),
                    Cozy.Chip($"{ours} de pé", Cozy.ChipKind.Plain, "icons/people", Cozy.Mel)));

            List<Ambushes.HelpOption> options = Ambushes.HelpOptions(em, spot);
            var ready = new List<Entity>();
            foreach (Ambushes.HelpOption o in options) ready.Add(o.Villager);
            PickFor($"emb:{spot.x},{spot.y},{spot.z}", ready);
            VisualElement section = Cozy.Section("Ajuda", "icons/people", extra: $"{_picked.Count} de {options.Count}");
            VisualElement list = Cozy.Inset();
            for (int i = 0; i < options.Count; i++)
            {
                Ambushes.HelpOption o = options[i];
                string from = o.From != Entity.Null && em.Exists(o.From) ? Settlements.Name(em, o.From) : "na estrada";
                list.Add(FighterRow(o.Villager, i == 0, true, false, $"{from} · {PtMinutes(o.Minutes)}", Cozy.ChipKind.Plain));
            }
            if (options.Count == 0) list.Add(Cozy.Txt("ninguém livre", 13f, Cozy.CremeSuave));
            section.Add(list);
            Add(section);

            int3 at = spot;
            Button see = Cozy.Btn("Ver", () => { Rig?.MoveTo(new Vector3(at.x + 0.5f, at.y + 1f, at.z + 0.5f)); }, Cozy.BtnKind.Secondary, "icons/olho");
            var going = new List<Entity>();
            foreach (Entity v in ready) if (_picked.Contains(v)) going.Add(v);
            Button send = Cozy.Btn($"Mandar · {going.Count}", () =>
            {
                if (!Ambushes.SendHelp(Em, at, going, out string why)) { if (ToolController.Instance != null) ToolController.Instance.Message = "Não deu: " + why + "."; RenderWindow(); return; }
                CloseWindow();
            }, Cozy.BtnKind.Alarm, "icons/espadas", iconTint: Cozy.Creme);
            send.SetEnabled(going.Count > 0);
            AlarmFoot(see, send);
        }

        // ------------------------------------------------------------------ posto atacado

        void PostAttackedWindow()
        {
            EntityManager em = Em;
            AlarmHeader();
            WindowIcon("icons/espadas", Cozy.Creme);
            Entity post = _alarmPost;
            if (post == Entity.Null || !em.Exists(post) || !em.HasComponent<Outpost>(post)) { AlarmEnded("Posto atacado"); return; }
            Outpost p = em.GetComponentData<Outpost>(post);
            string name = Outposts.Name(em, post);
            if (p.Phase != OutpostPhase.Founded || !PostRaids.UnderAttack(em, post)) { AlarmEnded($"{name} atacado"); return; }
            _windowTitle.text = $"{name} atacado";
            double now = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;

            var map = new SettlementMap();
            map.Refresh(em);
            int orcs = PostRaids.OrcsIn(em, p.Place, map), guards = 0, sheltered = 0;
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<Villager>(), ComponentType.ReadOnly<VillagerBody>()))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity v in all)
                {
                    Villager who = em.GetComponentData<Villager>(v);
                    if (who.IsTrader || map.Of(em.GetComponentData<VillagerBody>(v).Position) != p.Place) continue;
                    if (Professions.Fights(who.Profession) && !em.HasComponent<KnockedOut>(v)) guards++;
                    else sheltered++;
                }
            PostThreat threat = PostRaids.Threat(em, post);
            VisualElement taking = threat.EmptySince > 0
                ? Cozy.Chip($"tomado em {math.max(0, (int)math.ceil(OutpostRules.TakeSeconds - (now - threat.EmptySince)))} s", Cozy.ChipKind.Alarm)
                : null;
            Add(ChipLine(Cozy.Chip($"{orcs} {(orcs == 1 ? "orc" : "orcs")}", Cozy.ChipKind.Plain, "icons/espadas", Cozy.Telha),
                Cozy.Chip($"{guards} {(guards == 1 ? "guarda" : "guardas")} lá", Cozy.ChipKind.Plain, "icons/sword", Cozy.Mel),
                Cozy.Chip($"{sheltered} {(sheltered == 1 ? "abrigado" : "abrigados")}", Cozy.ChipKind.Plain, "icons/house", Cozy.Mel),
                taking));

            List<(Entity v, string why)> fighters = PostRaids.Fighters(em, post);
            fighters.Sort((a, b) => (a.why == null ? 0 : 1).CompareTo(b.why == null ? 0 : 1));
            var ready = new List<Entity>();
            foreach (var (v, why) in fighters) if (why == null) ready.Add(v);
            PickFor($"atk:{p.Site.x},{p.Site.z}", ready);
            float slowest = 0f;
            float3 site = VillagerBody.Centre(p.Site);
            foreach (Entity v in _picked) slowest = math.max(slowest, Ambushes.WalkMinutes(em.GetComponentData<VillagerBody>(v).Position, site));
            VisualElement section = Cozy.Section("Reforço", "icons/people", extra: $"{_picked.Count} de {fighters.Count}" + (_picked.Count > 0 ? $" · {PtMinutes(slowest)}" : ""));
            VisualElement list = Cozy.Inset();
            for (int i = 0; i < fighters.Count; i++)
            {
                (Entity v, string why) = fighters[i];
                string chip = why ?? Professions.Name(em.GetComponentData<Villager>(v).Profession);
                list.Add(FighterRow(v, i == 0, why == null, true, chip, why == null ? Cozy.ChipKind.Plain : Cozy.ChipKind.Alarm));
            }
            if (fighters.Count == 0) list.Add(Cozy.Txt("ninguém luta", 13f, Cozy.CremeSuave));
            section.Add(list);
            Add(section);

            int3 cell = p.Site;
            Button go = Cozy.Btn("Ir até lá", () => ShowOutpostLocation(cell), Cozy.BtnKind.Secondary, "icons/olho");
            var going = new List<Entity>();
            foreach (Entity v in ready) if (_picked.Contains(v)) going.Add(v);
            Button send = Cozy.Btn($"Mandar · {going.Count}", () =>
            {
                if (!PostRaids.Send(Em, post, going, false, out string why)) { if (ToolController.Instance != null) ToolController.Instance.Message = "Não deu: " + why + "."; RenderWindow(); return; }
                CloseWindow();
            }, Cozy.BtnKind.Alarm, "icons/espadas", iconTint: Cozy.Creme);
            send.SetEnabled(going.Count > 0);
            AlarmFoot(go, send);
        }

        // ------------------------------------------------------------------ posto tomado

        void PostTakenWindow()
        {
            EntityManager em = Em;
            AlarmHeader();
            WindowIcon("icons/flag", Cozy.Creme);
            Entity post = _alarmPost;
            if (post == Entity.Null || !em.Exists(post) || !em.HasComponent<Outpost>(post)) { AlarmEnded("Posto tomado"); return; }
            Outpost p = em.GetComponentData<Outpost>(post);
            string name = Outposts.Name(em, post);
            if (p.Phase != OutpostPhase.Taken) { AlarmEnded($"{name} · tomado"); return; }
            _windowTitle.text = $"{name} · tomado";
            double now = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;
            int left = PostRaids.DaysLeft(em, post, now);
            int garrison = PostRaids.Garrison(em, p.Site).Count;
            VisualElement deadline = Cozy.Chip($"levam tudo em {left} {(left == 1 ? "dia" : "dias")}", Cozy.ChipKind.Alarm);
            deadline.tooltip = $"No {(int)CampRules.GarrisonDays}º dia a guarnição leva o estoque e vai embora";
            Add(ChipLine(Cozy.Chip($"guarnição · {garrison}", Cozy.ChipKind.Plain, "icons/espadas", Cozy.Telha), deadline));
            int residents = 0;
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<Villager>()))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity v in all) if (Settlements.HomeOf(em, v) == p.Place) residents++;
            int stacks = PostRaids.Stacks(em, post);
            Add(ChipLine(Cozy.Chip($"{stacks} {(stacks == 1 ? "pilha" : "pilhas")} lá", Cozy.ChipKind.Plain, "icons/pouch", Cozy.Mel),
                Cozy.Chip($"ânimo {OutpostRules.LostPostMood}".Replace("-", "−") + (residents > 0 ? $" · {residents} {(residents == 1 ? "morador" : "moradores")}" : ""), Cozy.ChipKind.Alarm)));

            var ready = new List<Entity>();
            var names = new List<string>();
            foreach (var (v, why) in PostRaids.Fighters(em, post))
                if (why == null) { ready.Add(v); names.Add(em.GetComponentData<Villager>(v).Name.ToString()); }
            var actions = Cozy.Row(0);
            actions.style.justifyContent = Justify.FlexEnd;
            actions.style.marginTop = 4;
            Button retake = Cozy.Btn($"Retomar · {ready.Count}", () =>
            {
                if (!PostRaids.Send(Em, post, ready, false, out string why) && ToolController.Instance != null) ToolController.Instance.Message = "Não deu: " + why + ".";
                RenderWindow();
            }, Cozy.BtnKind.Alarm, "icons/espadas", iconTint: Cozy.Creme);
            retake.tooltip = names.Count > 0 ? string.Join(", ", names) : PostRaids.ReliefBlocked(em, post);
            retake.SetEnabled(ready.Count > 0);
            actions.Add(retake);
            Add(actions);
        }

        // ------------------------------------------------------------------ seca

        void DroughtWindow()
        {
            EntityManager em = Em;
            WindowIcon("icons/sol");
            Weather w = WeatherSystem.Of(em);
            if (w.Drought || _droughtOn < 1 || _droughtOn >= _forecastDryness.Length) { AlarmEnded("Seca"); return; }
            _windowTitle.text = _droughtOn == 1 ? "Seca amanhã" : $"Seca em {_droughtOn} dias";
            float dry = _forecastDryness[_droughtOn];
            Add(ChipLine(Cozy.Chip($"secura {Mathf.RoundToInt(w.Dryness)} → {Mathf.RoundToInt(dry)}", Cozy.ChipKind.Honey, "icons/gota", Cozy.Tinta),
                Cozy.Chip($"rios a {Mathf.RoundToInt(WeatherRules.SpringFactor(dry) * 100f)}%", Cozy.ChipKind.Bad, "icons/gota", Cozy.Ceu),
                Cozy.Chip($"lavoura sem água a {Mathf.RoundToInt(WeatherSystem.DroughtGrowth * 100f)}%", Cozy.ChipKind.Bad, "icons/wheat", Cozy.Mel)));
        }
    }
}
