using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// The villager's sheet, everything in view at once (no scrolling): on top the portrait, the
    /// name, the trait, health and mood as tags, the experience bar, and following or finding them;
    /// then three columns: the attributes (mind, body and spirit, each attribute with its bar);
    /// needs, what they do now and the mood (the five steps, the thoughts that help and weigh);
    /// the trade (changing it in a grid of the trades), what they are best at, the work they take
    /// and their own rules for eating and sleeping. The bed, the favourite food and the rarer
    /// actions sit in the footer. What a name means is in its tooltip, never on the sheet.
    /// </summary>
    public partial class GameUI
    {
        /// <summary>Whose sheet the trade grid belongs to, whether it is open and the trade picked in it.</summary>
        Entity _sheetOf;
        bool _jobGrid;
        Profession _jobPick;

        /// <summary>Captures: the sheet's trade grid open.</summary>
        void OpenJobGrid()
        {
            _jobGrid = true;
            if (_sheetOf != Entity.Null && Em.Exists(_sheetOf)) _jobPick = Em.GetComponentData<Villager>(_sheetOf).Profession;
            RenderWindow();
        }

        void FichaWindow()
        {
            EntityManager em = Em;
            Entity v = ColonyRenderSystem.Selected;
            _windowTitle.text = "Ficha";
            if (v == Entity.Null || !em.Exists(v) || !em.HasComponent<Villager>(v))
            {
                Add(Cozy.Txt("Escolha um aldeão.", 13f, Cozy.CremeSuave));
                return;
            }
            if (v != _sheetOf) { _sheetOf = v; _jobGrid = false; }
            Villager villager = em.GetComponentData<Villager>(v);
            VillagerNeeds needs = em.GetComponentData<VillagerNeeds>(v);
            Add(SheetIdentity(em, v, villager, needs));
            if (villager.IsTrader) return;

            var columns = Cozy.Row(0);
            columns.style.alignItems = Align.FlexStart;
            columns.style.marginTop = 12;
            columns.style.marginBottom = 0;
            VisualElement left = SheetAttributes(villager.Stats);
            left.style.width = 330;
            left.style.flexShrink = 0;
            columns.Add(left);
            VisualElement middle = SheetMood(em, v, villager, needs);
            middle.style.flexGrow = 1;
            middle.style.flexShrink = 1;
            middle.style.marginLeft = middle.style.marginRight = 20;
            columns.Add(middle);
            VisualElement right = SheetTrade(em, v, villager);
            right.style.width = 330;
            right.style.flexShrink = 0;
            columns.Add(right);
            Add(columns);
            SheetFooter(em, v, villager);
            if (_jobGrid) _windowOverlay.Add(JobGrid(em, v, villager));
        }

        // ------------------------------------------------------------------ identity

        VisualElement SheetIdentity(EntityManager em, Entity v, in Villager villager, in VillagerNeeds needs)
        {
            var band = Cozy.Row(0);
            band.style.alignItems = Align.Center;
            band.style.marginBottom = 0;
            // Across the whole window, under the title: the body's padding taken back.
            band.style.marginLeft = band.style.marginRight = -16;
            band.style.marginTop = -12;
            band.style.paddingLeft = band.style.paddingRight = 16;
            band.style.paddingTop = 10;
            band.style.paddingBottom = 10;
            band.style.borderBottomWidth = 2;
            band.style.borderBottomColor = Cozy.Moldura;
            VisualElement bust = Portraits.Element(villager.VisualLook, villager.Profession, 80f, villager.IsTrader);
            bust.style.marginRight = 14;
            band.Add(bust);

            var who = Cozy.Column();
            who.style.flexGrow = 1;
            who.style.flexShrink = 1;
            Label name = Cozy.Title(villager.Name.ToString(), 28f);
            name.style.paddingTop = name.style.paddingBottom = 0;
            name.style.marginTop = -4;
            name.style.marginBottom = 2;
            who.Add(name);
            var chips = Cozy.Row(0);
            chips.style.flexWrap = Wrap.Wrap;
            chips.style.marginBottom = 6;
            void Chip(VisualElement chip, string tip)
            {
                chip.style.marginRight = 6;
                chip.style.marginBottom = 2;
                chip.tooltip = tip;
                chips.Add(chip);
            }
            if (villager.IsTrader)
            {
                Chip(Cozy.Chip("Comerciante de passagem", Cozy.ChipKind.Honey, "icons/coins", Cozy.Tinta), null);
                who.Add(chips);
                band.Add(who);
                return band;
            }
            Chip(Cozy.Chip(Traits.Name(villager.Trait), Cozy.ChipKind.Good, "icons/folha"), Capital(Traits.Description(villager.Trait)) + ".");
            int maxHealth = villager.Stats.MaxHealth;
            Chip(Cozy.Chip($"{Mathf.RoundToInt(needs.Health * maxHealth)}/{maxHealth}", Cozy.ChipKind.Bad, "icons/heart", Cozy.Telha), "Vida");
            MoodLevel level = MoodLevels.Of(needs.Mood);
            int trend = em.HasComponent<MoodHistory>(v) ? MoodLevels.Trend(em.GetComponentData<MoodHistory>(v).HourAgo, needs.Mood) : 0;
            Chip(Cozy.Chip(MoodLevels.Name(level) + (trend > 0 ? " ▲" : trend < 0 ? " ▼" : ""), Cozy.ChipKind.Honey),
                $"Ânimo {Mathf.RoundToInt(needs.Mood * 100f)}%" + (trend > 0 ? " · melhorando" : trend < 0 ? " · piorando" : ""));
            // States worth a tag: in danger, ill, away, the mayor, retired, a title earned, a meal's lift.
            if (em.HasComponent<KnockedOut>(v)) Chip(Cozy.Chip("Caído", Cozy.ChipKind.Alarm, "icons/heart", Cozy.Creme), "Precisa de alguém que o levante.");
            if (em.HasComponent<Captive>(v)) Chip(Cozy.Chip("Levado pelos orcs", Cozy.ChipKind.Alarm), "Resgate em Defesa.");
            if (em.HasComponent<Illness>(v)) Chip(Cozy.Chip("Resfriado", Cozy.ChipKind.Bad), "Anda e trabalha mais devagar até sarar.");
            if (em.HasComponent<Away>(v)) Chip(Cozy.Chip("Em expedição", Cozy.ChipKind.Info, "icons/mapa"), "Além da borda do mapa.");
            if (Mayors.MayorId(em) == villager.Id) Chip(Cozy.Chip("Prefeito(a)", Cozy.ChipKind.Outline, "icons/crown", Cozy.Mel), "Representa a vila: todos se animam um pouco.");
            if (villager.Retired) Chip(Cozy.Chip("Aposentado(a)", Cozy.ChipKind.Info), "Só descansa e conversa; anima quem segue no ofício.");
            string title = Deeds.TitleOf(em, v);
            if (title != null) Chip(Cozy.Chip(title, Cozy.ChipKind.Outline, "icons/estrela", Cozy.Mel), "Conhecido(a) assim na vila.");
            if (em.HasComponent<MealBuff>(v))
            {
                MealBuff buff = em.GetComponentData<MealBuff>(v);
                if (buff.Kind != BuffKind.None && em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds < buff.Until)
                    Chip(Cozy.Chip("Bem alimentado", Cozy.ChipKind.Good, "icons/apple"), Capital(MealBuff.Describe(buff.Kind)) + ".");
            }
            who.Add(chips);
            // Experience in the trade, to the next level.
            int xp = villager.Experience;
            int lvl = Professions.Level(xp);
            int next = lvl == 0 ? 20 : lvl == 1 ? 60 : 0;
            var xpRow = Cozy.Row(0);
            xpRow.style.marginBottom = 0;
            VisualElement bar = Cozy.Meter(next > 0 ? xp / (float)next : 1f, Cozy.Broto, 10f);
            bar.style.marginRight = 10;
            xpRow.Add(bar);
            xpRow.Add(Cozy.Txt(next > 0 ? $"{xp}/{next} xp" : $"{xp} xp", 12f, Cozy.CremeSuave));
            xpRow.tooltip = next > 0 ? $"Faltam {next - xp} XP em {Professions.Name(villager.Profession).ToLowerInvariant()} para chegar a {(lvl == 0 ? "experiente" : "especialista")}."
                                     : $"Nível máximo de experiência em {Professions.Name(villager.Profession).ToLowerInvariant()}.";
            who.Add(xpRow);
            band.Add(who);

            var actions = Cozy.Column();
            actions.style.marginLeft = 16;
            actions.style.alignItems = Align.Stretch;
            Entity self = v;
            Button follow = Cozy.Btn("Seguir", () => { CloseWindow(); if (_followed != self) ToggleFollow(self); Focus(self); }, Cozy.BtnKind.Secondary, "icons/person", small: true);
            follow.tooltip = $"A câmera acompanha este morador. Atalho: {KeyBindings.Label(GameAction.Follow)}.";
            follow.style.marginBottom = 6;
            actions.Add(follow);
            Button find = Cozy.Btn("Ver no mapa", () => { CloseWindow(); Focus(self); }, Cozy.BtnKind.Ghost, "icons/olho", small: true);
            actions.Add(find);
            band.Add(actions);
            return band;
        }

        // ------------------------------------------------------------------ attributes

        /// <summary>What an attribute does, short and plain, with this villager's own number.</summary>
        static string AttributeTip(in VillagerStats stats, VillagerStats.Attribute a)
        {
            int value = stats.Value(a);
            return a switch
            {
                VillagerStats.Attribute.Diligence => $"Recuperação de energia ao dormir: {Cozy.Change(stats.RestFactor)}.",
                VillagerStats.Attribute.Curiosity => $"Chance de ganhar +1 XP ao receber experiência: {Mathf.RoundToInt(stats.BonusExperienceChance * 100f)}%.",
                VillagerStats.Attribute.Muscle => $"Ritmo ao cortar, minerar e carregar: {Cozy.Change(VillagerStats.FromAttribute(value))}.",
                VillagerStats.Attribute.Speed => $"Velocidade ao andar: {Cozy.Change(stats.WalkFactor)} (90 pontos = normal).",
                VillagerStats.Attribute.Stamina => $"Vida máxima: {stats.MaxHealth} pontos.",
                VillagerStats.Attribute.Courage => $"Recua quando a vida cai abaixo de {Mathf.RoundToInt((0.25f + (1f - Mathf.Clamp01(value / 100f)) * 0.25f) * 100f)}%.",
                VillagerStats.Attribute.Willpower => $"Recuperação da vida: {Cozy.Change(stats.MendFactor)}.",
                _ => "Ajuda na aptidão de cozinheiros, pastores e curandeiros; com força de vontade, conta para escolher prefeito(a).",
            };
        }

        /// <summary>What a main stat does, short, with this villager's own number.</summary>
        static string MainTip(in VillagerStats stats, int i) => i switch
        {
            0 => $"Ritmo ao fabricar e montar objetos: {Cozy.Change(VillagerStats.FromMain(stats.Mind))}.",
            1 => $"Ritmo ao construir e trabalhar no campo: {Cozy.Change(VillagerStats.FromMain(stats.Body))}.",
            _ => "Influencia a aptidão de pescadores, pastores e curandeiros.",
        };

        static VisualElement SheetAttributes(in VillagerStats stats)
        {
            VisualElement section = Cozy.Section("Atributos", "icons/estrela");
            for (int main = 0; main < VillagerStats.Count; main++)
            {
                VisualElement inset = Cozy.Inset();
                inset.style.paddingLeft = inset.style.paddingRight = 10;
                inset.style.paddingTop = 6;
                inset.style.paddingBottom = 8;
                inset.style.marginBottom = main < VillagerStats.Count - 1 ? 8 : 0;
                var head = Cozy.Row(0);
                head.style.marginBottom = 2;
                var icon = new VisualElement { pickingMode = PickingMode.Ignore };
                icon.style.width = icon.style.height = 16;
                icon.style.marginRight = 8;
                icon.style.backgroundImage = Portraits.StatIcon(main);
                head.Add(icon);
                Label title = Cozy.Heading(VillagerStats.Name(main), 15f);
                title.style.flexGrow = 1;
                head.Add(title);
                head.Add(Cozy.Heading(stats[main].ToString(), 20f, Cozy.Creme));
                head.tooltip = MainTip(stats, main);
                inset.Add(head);
                for (int i = 0; i < VillagerStats.AttributeCount; i++)
                {
                    var a = (VillagerStats.Attribute)i;
                    if (VillagerStats.MainOf(a) != main) continue;
                    var line = Cozy.Column();
                    line.style.marginTop = 4;
                    var top = Cozy.Row(0);
                    top.style.marginBottom = 3;
                    Label n = Cozy.Txt(VillagerStats.Name(a), 13f);
                    n.style.flexGrow = 1;
                    top.Add(n);
                    top.Add(Cozy.Txt(stats.Value(a).ToString(), 13f));
                    line.Add(top);
                    line.Add(Cozy.Meter(stats.Value(a) / 100f, Cozy.Ceu, 8f));
                    line.tooltip = AttributeTip(stats, a);
                    inset.Add(line);
                }
                section.Add(inset);
            }
            return section;
        }

        // ------------------------------------------------------------------ needs and mood

        VisualElement SheetMood(EntityManager em, Entity v, in Villager villager, in VillagerNeeds needs)
        {
            var column = Cozy.Column();
            VisualElement needsSection = Cozy.Section("Necessidades", "icons/apple", Cozy.Telha);
            void Meter(string icon, Color tint, string tip, float value, Color color)
            {
                var row = Cozy.Row(0);
                row.style.marginBottom = 8;
                VisualElement i = Cozy.Icon(icon, tint, 20f);
                i.style.marginRight = 8;
                row.Add(i);
                row.Add(Cozy.Meter(value, color, 14f));
                Label n = Cozy.Txt($"{Mathf.RoundToInt(value * 100f)}%", 13f);
                n.style.width = 46;
                n.style.unityTextAlign = TextAnchor.MiddleRight;
                row.Add(n);
                row.tooltip = tip;
                needsSection.Add(row);
            }
            Meter("icons/apple", Cozy.Telha, $"Barriga cheia · come abaixo de {Mathf.RoundToInt(VillagerRules.EatBelow(em, v) * 100f)}%", needs.Food, Cozy.Mel);
            Meter("icons/lua", Cozy.Ceu, "Energia", needs.Energy, Cozy.Ceu);
            Meter(MoodIcon(MoodLevels.Of(needs.Mood)), MoodColor(MoodLevels.Of(needs.Mood)), "Ânimo", needs.Mood, Cozy.Broto);
            // What they do now, as a tag (a standstill in telha), and what they have on them.
            var now = Cozy.Row(0);
            now.style.flexWrap = Wrap.Wrap;
            now.style.marginBottom = 0;
            Label nowLabel = Cozy.Txt("Agora", 12f, Cozy.CremeSuave);
            nowLabel.style.marginRight = 8;
            now.Add(nowLabel);
            VillagerStatus status = em.GetComponentData<VillagerStatus>(v);
            VisualElement doing = Cozy.Chip(status.Text.ToString(), status.IsProblem ? Cozy.ChipKind.Bad : Cozy.ChipKind.Good);
            if (status.IsProblem) doing.tooltip = Capital(IdleReasons.Name(status.Shown));
            doing.style.marginRight = 6;
            now.Add(doing);
            Carrying carrying = em.GetComponentData<Carrying>(v);
            if (carrying.Count > 0)
            {
                VisualElement held = Cozy.Chip(carrying.Count.ToString(), Cozy.ChipKind.Plain);
                held.Insert(0, Cozy.ItemIcon(carrying.Item, 16f));
                held.tooltip = $"Carregando {ItemCatalog.Name(carrying.Item).ToLowerInvariant()}";
                held.style.marginRight = 6;
                now.Add(held);
            }
            if (em.HasComponent<Lunch>(v) && em.GetComponentData<Lunch>(v).Count > 0)
            {
                VisualElement lunch = Cozy.Chip("", Cozy.ChipKind.Plain);
                lunch.Add(Cozy.ItemIcon(em.GetComponentData<Lunch>(v).Food, 16f));
                lunch.tooltip = "Lanche: " + ItemCatalog.Name(em.GetComponentData<Lunch>(v).Food).ToLowerInvariant();
                lunch.style.marginRight = 6;
                now.Add(lunch);
            }
            if (em.HasComponent<HaulGear>(v) && em.GetComponentData<HaulGear>(v).Cart)
            {
                VisualElement cart = Cozy.Chip("", Cozy.ChipKind.Plain);
                cart.Add(Cozy.ItemIcon(Item.Wheelbarrow, 16f));
                cart.tooltip = "Com o carrinho de mão: leva mais por viagem";
                now.Add(cart);
            }
            needsSection.Add(now);
            needsSection.style.marginBottom = 12;
            column.Add(needsSection);

            // The mood: its five steps, then the thoughts that help and those that weigh.
            int sum = 0;
            var good = new List<Thought>();
            var bad = new List<Thought>();
            if (em.HasBuffer<Thought>(v))
                foreach (Thought t in em.GetBuffer<Thought>(v))
                {
                    sum += t.Value;
                    (t.Value >= 0 ? good : bad).Add(t);
                }
            good.Sort((a, b) => b.Value.CompareTo(a.Value));
            bad.Sort((a, b) => a.Value.CompareTo(b.Value));
            VisualElement moodSection = Cozy.Section("Ânimo", MoodIcon(MoodLevels.Of(needs.Mood)), MoodColor(MoodLevels.Of(needs.Mood)), Cozy.Signed(sum / 100f) + " no total");
            MoodLevel level = MoodLevels.Of(needs.Mood);
            int trend = em.HasComponent<MoodHistory>(v) ? MoodLevels.Trend(em.GetComponentData<MoodHistory>(v).HourAgo, needs.Mood) : 0;
            var scale = Cozy.Row(0);
            scale.style.marginBottom = 10;
            for (int l = 0; l < MoodLevels.Count; l++)
            {
                var step = (MoodLevel)l;
                bool on = step == level;
                VisualElement chip = Cozy.Chip(MoodLevels.Name(step) + (on && trend != 0 ? (trend > 0 ? " ▲" : " ▼") : ""), on ? Cozy.ChipKind.Honey : Cozy.ChipKind.Plain);
                chip.style.marginRight = l < MoodLevels.Count - 1 ? 3 : 0;
                chip.style.flexGrow = 1;
                chip.style.flexShrink = 1;
                chip.style.paddingLeft = chip.style.paddingRight = 2;
                chip.style.justifyContent = Justify.Center;
                ((Label)chip[chip.childCount - 1]).style.fontSize = 11;
                if (!on) chip.style.opacity = 0.75f;
                scale.Add(chip);
            }
            moodSection.Add(scale);
            double clock = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;
            // Room for eight lines in all: what weighs gets up to three, what helps the rest.
            int badLines = math.clamp(bad.Count, 1, 3);
            int goodLines = math.clamp(good.Count, 1, 8 - badLines);
            moodSection.Add(ThoughtList("Ajudando", good, goodLines, clock, true));
            VisualElement weighing = ThoughtList("Pesando", bad, badLines, clock, false);
            weighing.style.marginTop = 10;
            moodSection.Add(weighing);
            column.Add(moodSection);
            return column;
        }

        /// <summary>An inset of thoughts: its name and their sum, then one line each (value, name,
        /// the hours a memory still lasts); what does not fit goes in the last line's tooltip.</summary>
        static VisualElement ThoughtList(string title, List<Thought> list, int lines, double clock, bool helping)
        {
            VisualElement inset = Cozy.Inset();
            int sum = 0;
            foreach (Thought t in list) sum += t.Value;
            var head = Cozy.ListRow(true, 30f);
            Label name = Cozy.Heading(title, 14f);
            name.style.flexGrow = 1;
            head.Add(name);
            head.Add(Cozy.Txt(list.Count == 0 ? "0" : Cozy.Signed(sum / 100f), 13f, list.Count == 0 ? Cozy.Creme : helping ? Cozy.Broto : Cozy.Telha));
            inset.Add(head);
            if (list.Count == 0)
            {
                var row = Cozy.ListRow(false, 26f);
                row.Add(Cozy.Txt(helping ? "Nada ajudando." : "Nada pesando.", 12f, Cozy.CremeSuave));
                inset.Add(row);
                return inset;
            }
            int shown = list.Count > lines ? lines - 1 : list.Count;
            for (int i = 0; i < shown; i++)
            {
                Thought t = list[i];
                var row = Cozy.ListRow(false, 26f);
                Label value = Cozy.Txt(Cozy.Signed(t.Value / 100f), 13f, helping ? Cozy.Broto : Cozy.Telha);
                value.style.width = 46;
                row.Add(value);
                Label n = Cozy.Txt(Thoughts.Name(t.Kind), 13f);
                n.style.flexGrow = 1;
                n.style.flexShrink = 1;
                n.style.overflow = Overflow.Hidden;
                row.Add(n);
                float hours = Thoughts.HoursLeft(t, clock);
                if (hours >= 0f) row.Add(Cozy.Chip($"{Mathf.CeilToInt(hours)} h", Cozy.ChipKind.Info));
                inset.Add(row);
            }
            if (shown < list.Count)
            {
                var more = Cozy.ListRow(false, 26f);
                var rest = new System.Text.StringBuilder();
                int restSum = 0;
                for (int i = shown; i < list.Count; i++)
                {
                    restSum += list[i].Value;
                    if (rest.Length > 0) rest.Append('\n');
                    rest.Append(Cozy.Signed(list[i].Value / 100f)).Append("  ").Append(Thoughts.Name(list[i].Kind));
                }
                Label value = Cozy.Txt(Cozy.Signed(restSum / 100f), 13f, helping ? Cozy.Broto : Cozy.Telha);
                value.style.width = 46;
                more.Add(value);
                more.Add(Cozy.Txt($"+{list.Count - shown} {(list.Count - shown == 1 ? "outro" : "outros")}", 13f, Cozy.CremeSuave));
                more.tooltip = rest.ToString();
                inset.Add(more);
            }
            return inset;
        }

        // ------------------------------------------------------------------ the trade

        VisualElement SheetTrade(EntityManager em, Entity v, in Villager villager)
        {
            var column = Cozy.Column();
            Entity self = v;

            // The trade now, and the way to change it.
            VisualElement trade = Cozy.Section("Ofício", "icons/hammer");
            var now = Cozy.Row(0);
            now.style.alignItems = Align.FlexStart;
            now.style.marginBottom = 0;
            VisualElement tile = Cozy.Tile(96f, 70f, null, chosen: true);
            tile.Add(Cozy.ProfessionIcon(villager.Profession, 28f));
            tile[tile.childCount - 1].style.marginRight = 0;
            Label job = Cozy.Txt(Professions.Name(villager.Profession), 12f);
            job.style.marginTop = 4;
            tile.Add(job);
            tile.Add(Cozy.Txt(Capital(Professions.LevelName(villager.Experience)), 11f, Cozy.CremeSuave));
            tile.style.marginRight = 10;
            now.Add(tile);
            var side = Cozy.Column();
            side.style.flexGrow = 1;
            Button change = Cozy.Btn("Trocar de ofício ▾", () => { _jobGrid = !_jobGrid; _jobPick = Em.Exists(self) ? Em.GetComponentData<Villager>(self).Profession : Profession.Worker; RenderWindow(); });
            change.style.marginBottom = 6;
            side.Add(change);
            // A crafter sets up his own workshop (Stonehearth's): his station, placed where the player clicks.
            PartKind? station = null;
            foreach (RecipeDef r in Recipes.All) if (r.Profession == villager.Profession) { station = r.Station; break; }
            if (station.HasValue)
            {
                PartKind kind = station.Value;
                ObjectBuild cost = ObjectCosts.For(kind);
                Button shop = Cozy.Btn($"Montar oficina ({PartCatalog.Name(kind)})", () =>
                {
                    if (ToolController.Instance == null) return;
                    ToolController.Instance.PlaceKind = kind;
                    ToolController.Instance.Orientation = 0;
                    _window.style.display = DisplayStyle.None;
                    _windowKind = "";
                    ToolController.Instance.SetTool(Tool.Place);
                });
                shop.tooltip = $"Escolha onde: os aldeões trazem {ItemCatalog.CountName(cost.Cost1, cost.Need1)}" + (cost.Need2 > 0 ? $" e {ItemCatalog.CountName(cost.Cost2, cost.Need2)}" : "") + " e montam. R gira.";
                shop.style.marginBottom = 6;
                side.Add(shop);
            }
            ProfessionRequest request = em.GetComponentData<ProfessionRequest>(v);
            if (request.Pending && request.Wanted != villager.Profession)
            {
                VisualElement going = Cozy.Chip("→ " + Professions.Name(request.Wanted), Cozy.ChipKind.Info);
                going.style.alignSelf = Align.FlexStart;
                going.tooltip = Professions.Tool(request.Wanted, out Item tool) ? $"Vai buscar {ItemCatalog.Name(tool).ToLowerInvariant()} no estoque" : "Volta a ser trabalhador";
                side.Add(going);
            }
            // The crafting queue: the recipes, first to last; a click brings one forward.
            DynamicBuffer<QueuedCraft> queue = em.GetBuffer<QueuedCraft>(v);
            if (queue.Length > 0)
            {
                var row = Cozy.Row(0);
                row.style.marginTop = 4;
                row.style.flexWrap = Wrap.Wrap;
                Label q = Cozy.Txt($"Fila {queue.Length}/{VillagerRules.QueueLimit}", 12f, Cozy.CremeSuave);
                q.style.marginRight = 6;
                bool resting = em.GetComponentData<VillagerNeeds>(v).Food < VillagerRules.EatBelow(em, v) || em.GetComponentData<VillagerBody>(v).Sleeping;
                if (resting) q.tooltip = "Em pausa enquanto come ou dorme";
                row.Add(q);
                for (int i = 0; i < queue.Length; i++)
                {
                    int at = i;
                    var slot = new VisualElement();
                    slot.style.width = slot.style.height = 24;
                    slot.style.marginRight = 2;
                    slot.style.alignItems = Align.Center;
                    slot.style.justifyContent = Justify.Center;
                    slot.style.backgroundColor = Cozy.Fundo;
                    Cozy.Border(slot, Cozy.Moldura, 2f);
                    VisualElement icon = Cozy.ItemIcon(Recipes.All[queue[i].Recipe].Out, 18f);
                    icon.style.marginRight = 0;
                    slot.Add(icon);
                    bool paused = em.Exists(queue[i].Order) && em.GetComponentData<ProductionOrder>(queue[i].Order).Paused;
                    if (paused) slot.style.opacity = 0.5f;
                    slot.tooltip = Recipes.All[queue[i].Recipe].Name + (paused ? " · pausado" : "") + (i > 0 ? " · clique: adiantar" : "");
                    if (i > 0)
                        slot.RegisterCallback<ClickEvent>(_ =>
                        {
                            if (Em.Exists(self)) ProductionApi.MoveInQueue(Em.GetBuffer<QueuedCraft>(self), at, at - 1);
                            RenderWindow();
                        });
                    row.Add(slot);
                }
                side.Add(row);
            }
            now.Add(side);
            trade.Add(now);
            trade.style.marginBottom = 12;
            column.Add(trade);

            // What these stats suit best: the three trades with the highest aptitude.
            VisualElement suits = Cozy.Section("Aptidão por ofício", "icons/estrela", null, "dos atributos");
            var ranked = new List<Profession>();
            for (int p = 1; p < Professions.Count; p++)
                if (Professions.Selectable((Profession)p) && Deeds.Known(em, (Profession)p)) ranked.Add((Profession)p);
            VillagerStats stats = villager.Stats;
            ranked.Sort((a, b) => stats.Aptitude(b).CompareTo(stats.Aptitude(a)));
            for (int i = 0; i < 3 && i < ranked.Count; i++)
            {
                Profession p = ranked[i];
                var row = Cozy.Row(0);
                row.style.marginBottom = i < 2 ? 5 : 0;
                VisualElement icon = Cozy.ProfessionIcon(p, 18f);
                icon.style.marginRight = 8;
                row.Add(icon);
                Label n = Cozy.Txt(Professions.Name(p), 13f);
                n.style.width = 96;
                row.Add(n);
                row.Add(Cozy.Meter(stats.Aptitude(p) / 100f, i == 0 ? Cozy.Mel : Cozy.Ceu, 10f));
                Label value = Cozy.Txt(Mathf.RoundToInt(stats.Aptitude(p)).ToString(), 13f);
                value.style.width = 30;
                value.style.unityTextAlign = TextAnchor.MiddleRight;
                row.Add(value);
                suits.Add(row);
            }
            suits.style.marginBottom = 12;
            column.Add(suits);

            // The work they take: carrying, building, digging and their trade's own.
            VisualElement work = Cozy.Section("Trabalhos que aceita", "icons/hand");
            ColonyRules rules = WorkRules.Rules(em);
            var grid = Cozy.Row(0);
            grid.style.flexWrap = Wrap.Wrap;
            grid.style.marginBottom = 0;
            for (int k = 0; k < WorkRules.Count; k++)
            {
                var kind = (WorkKind)k;
                var cell = Cozy.Row(0);
                cell.style.width = Length.Percent(50);
                cell.style.marginBottom = k < 2 ? 6 : 0;
                string cannot = WorkRules.CannotBecause(villager, kind);
                bool own = WorkRules.Own(villager, kind);
                VisualElement control;
                if (cannot != null)
                {
                    control = new VisualElement();
                    control.style.width = 46;
                    control.style.height = 26;
                    control.style.alignItems = Align.Center;
                    control.style.justifyContent = Justify.Center;
                    control.style.backgroundColor = Cozy.Fundo;
                    Cozy.Border(control, Cozy.Moldura, 2f);
                    control.Add(Cozy.Icon("icons/cadeado", Cozy.CremeSuave, 14f));
                    control.style.opacity = 0.6f;
                }
                else
                {
                    WorkKind which = kind;
                    control = Cozy.Switch(own, () =>
                    {
                        if (!Em.Exists(self)) return;
                        Villager changed = Em.GetComponentData<Villager>(self);
                        WorkRules.SetOwn(ref changed, which, !WorkRules.Own(changed, which));
                        Em.SetComponentData(self, changed);
                        RenderWindow();
                        _refresh = 0f;
                    });
                }
                control.style.marginRight = 8;
                cell.Add(control);
                Label n = Cozy.Txt(WorkRules.Name(kind), 13f, cannot != null ? Cozy.CremeSuave : Cozy.Creme);
                cell.Add(n);
                bool suspended = WorkRules.Suspended(rules, kind);
                cell.tooltip = (cannot != null ? cannot : WorkTip(kind, villager.Profession)) + (suspended ? " · suspenso para todos" : "");
                if (suspended && cannot == null) cell.Add(Cozy.Icon("icons/pausa", Cozy.Telha, 14f));
                grid.Add(cell);
            }
            work.Add(grid);
            work.style.marginBottom = 12;
            column.Add(work);

            // Their own thresholds to stop and eat or sleep, or the village's.
            VisualElement own2 = Cozy.Section("Regras dele", "icons/lua", Cozy.Ceu);
            NeedsPolicy village = NeedsPolicy.Of(em);
            VillagerPolicy mine = em.GetComponentData<VillagerPolicy>(v);
            for (int need = 0; need < 2; need++)
            {
                int n = need;
                var label = Cozy.Row(0);
                label.style.marginBottom = 3;
                VisualElement i = need == 0 ? Cozy.Icon("icons/apple", Cozy.Telha, 16f) : Cozy.ItemIcon(Item.Bed, 16f);
                i.style.marginRight = 6;
                label.Add(i);
                label.Add(Cozy.Txt(need == 0 ? "Come com fome de" : "Dorme com cansaço de", 13f, Cozy.CremeSuave));
                own2.Add(label);
                float[] choices = need == 0 ? NeedsPolicy.Choices : NeedsPolicy.SleepChoices;
                float own = need == 0 ? mine.EatBelow : mine.SleepBelow;
                float town = need == 0 ? village.EatBelow : village.SleepBelow;
                var names = new string[choices.Length + 1];
                var tips = new string[choices.Length + 1];
                names[0] = "como a vila";
                int townIndex = 0;
                for (int c = 0; c < choices.Length; c++)
                {
                    names[c + 1] = PolicyName(c);
                    if (Mathf.Abs(town - choices[c]) < 0.001f) townIndex = c;
                }
                tips[0] = "Agora a vila: " + PolicyName(townIndex);
                int chosen = 0;
                if (own > 0f)
                    for (int c = 0; c < choices.Length; c++)
                        if (Mathf.Abs(own - choices[c]) < 0.001f) chosen = c + 1;
                VisualElement seg = Cozy.Seg(names, chosen, index => SetPolicy(self, n, index == 0 ? 0f : choices[index - 1]), small: true, tips: tips);
                seg.style.marginBottom = need == 0 ? 6 : 0;
                own2.Add(seg);
            }
            column.Add(own2);
            return column;
        }

        /// <summary>A threshold choice's name without the "(padrão)".</summary>
        static string PolicyName(int i)
        {
            string name = NeedsPolicy.ChoiceName(i);
            int cut = name.IndexOf(' ');
            return cut > 0 ? name.Substring(0, cut) : name;
        }

        /// <summary>What a kind of work is, for the switches' tooltips.</summary>
        static string WorkTip(WorkKind kind, Profession trade) => kind switch
        {
            WorkKind.Haul => "Leva coisas ao estoque e às obras",
            WorkKind.Build => "Ergue e desmancha obras",
            WorkKind.Mine => "Cava e escava",
            _ => "O trabalho do ofício: " + Professions.Name(trade).ToLowerInvariant(),
        };

        // ------------------------------------------------------------------ footer

        void SheetFooter(EntityManager em, Entity v, in Villager villager)
        {
            Entity self = v;
            // The bed and its room.
            Entity bed = Entity.Null;
            using (var bq = em.CreateEntityQuery(typeof(BedOwner), typeof(MechanicalPart)))
            using (var beds = bq.ToEntityArray(Allocator.Temp))
                foreach (Entity b in beds)
                    if (em.GetComponentData<BedOwner>(b).OwnerId == villager.Id) { bed = b; break; }
            var bedInfo = Cozy.Row(0);
            bedInfo.style.marginBottom = 0;
            VisualElement bedIcon = Cozy.ItemIcon(Item.Bed, 18f);
            bedIcon.style.marginRight = 6;
            bedInfo.Add(bedIcon);
            string bedText = "Sem cama";
            if (bed != Entity.Null)
            {
                VoxelReader reader = VoxelReader.Create(em);
                bedText = Rooms.Find(em, ref reader, em.GetComponentData<MechanicalPart>(bed).Anchor, out RoomInfo room)
                    ? "Quarto " + (room.Stars == 0 ? "simples" : new string('★', room.Stars))
                    : "Cama ao ar livre";
            }
            bedInfo.Add(Cozy.Txt(bedText, 12f, Cozy.CremeSuave));
            bedInfo.tooltip = bed == Entity.Null ? "Ainda não tem cama atribuída; dorme no chão até uma cama ficar livre." : "Esta cama é dele. Um quarto bonito aumenta o ânimo.";
            Foot(bedInfo);
            Label dot = Cozy.Txt("·", 12f, Cozy.CremeSuave);
            dot.style.marginLeft = dot.style.marginRight = 10;
            Foot(dot);
            // Tastes, found out as they meet them ("?" until then).
            var food = Cozy.Row(0);
            food.style.marginBottom = 0;
            if (em.HasComponent<Tastes>(v))
            {
                Tastes t = em.GetComponentData<Tastes>(v);
                bool knowsFood = (t.Known & Tastes.KnowsFood) != 0;
                food.Add(Cozy.ItemIcon(knowsFood ? t.LovesFood : Item.Bread, 18f));
                food.Add(Cozy.Txt("Comida favorita: " + (knowsFood ? ItemCatalog.Name(t.LovesFood).ToLowerInvariant() : "?"), 12f, Cozy.CremeSuave));
                string thing = (t.Known & Tastes.KnowsThing) != 0 ? PartCatalog.Name(t.LovesThing) : "?";
                string dislikes = (t.Known & Tastes.KnowsDislike) != 0 ? ItemCatalog.Name(t.DislikesFood).ToLowerInvariant() : "?";
                food.tooltip = $"Comida favorita: {(knowsFood ? ItemCatalog.Name(t.LovesFood).ToLowerInvariant() : "?")} (dá um pensamento positivo quando come).\nObjeto favorito: {thing} (anima quando está num cômodo fechado com ele).\nComida de que não gosta: {dislikes} (tira o bônus da refeição, mas não reduz o ânimo).";
            }
            Foot(food);
            Foot(Cozy.Grow());
            void Action(VisualElement e)
            {
                e.style.marginLeft = 8;
                Foot(e);
            }
            // A pet: theirs, or a rabbit from around here to take in.
            Entity pet = Pets.PetOf(em, villager.Id);
            if (pet != Entity.Null)
            {
                VisualElement chip = Cozy.Chip(em.GetComponentData<Pet>(pet).Name.ToString(), Cozy.ChipKind.Outline, "icons/coelho", Cozy.Creme);
                chip.tooltip = "Segue o dono; quando descansam juntos, aumenta o ânimo dele.";
                Action(chip);
            }
            else
            {
                Button adopt = Cozy.Btn("Adotar um coelho", () =>
                {
                    if (Pets.Adopt(Em, self, out string why) == Entity.Null && ToolController.Instance != null)
                        ToolController.Instance.Message = "Não deu para adotar: " + why + ".";
                    RenderWindow();
                }, Cozy.BtnKind.Ghost, "icons/coelho", small: true, iconTint: Cozy.Creme);
                adopt.tooltip = "Adota um coelho da região. Ele segue o dono e aumenta o ânimo dele quando descansam juntos.";
                Action(adopt);
            }
            // The mayor: one at a time.
            int mayor = Mayors.MayorId(em);
            if (mayor == villager.Id)
                Action(Cozy.Btn("Deixar o cargo", () => { Mayors.Appoint(Em, 0); RenderWindow(); }, Cozy.BtnKind.Ghost, "icons/crown", small: true));
            else
            {
                Button appoint = Cozy.Btn(mayor == 0 ? "Nomear prefeito(a)" : "Trocar o prefeito(a)", () =>
                {
                    if (Em.Exists(self)) Mayors.Appoint(Em, Em.GetComponentData<Villager>(self).Id);
                    RenderWindow();
                }, Cozy.BtnKind.Secondary, "icons/crown", small: true);
                appoint.tooltip = Mayors.Suggest(em) == v ? "A vila sugere este morador pela soma de compaixão e força de vontade. O prefeito melhora o ânimo da vila e facilita a chegada de novos moradores." : "O prefeito melhora o ânimo da vila e reduz de 55% para 50% o ânimo médio necessário para atrair novos moradores.";
                Action(appoint);
            }
            // The cartographer's journey beyond the edge.
            if (villager.Profession == Profession.Cartographer && !em.HasComponent<Away>(v))
            {
                Button go = Cozy.Btn("Partir em expedição", () =>
                {
                    if (!Journeys.Send(Em, self, out string why) && ToolController.Instance != null) ToolController.Instance.Message = "Não deu: " + why + ".";
                    RenderWindow();
                }, Cozy.BtnKind.Secondary, "icons/mapa", small: true);
                go.tooltip = $"Vai à região ainda desconhecida mais próxima. Leva {Journeys.Days:0} dias; na volta, traz recursos e revela a região no mapa. Para escolher o rumo, use Cidade › Mapa.";
                Action(go);
            }
            // Retirement, for a specialist.
            if (villager.Retired)
                Action(Cozy.Btn("Voltar a trabalhar", () => SetRetired(self, false), Cozy.BtnKind.Ghost, small: true));
            else if (Retirement.CanRetire(villager))
            {
                Button retire = Cozy.Btn("Aposentar", () => SetRetired(self, true), Cozy.BtnKind.Ghost, small: true);
                retire.tooltip = "Deixa de trabalhar e passa a descansar e conversar. Cada aposentado aumenta em 5% o ritmo de quem continua no mesmo ofício (até +30%).";
                Action(retire);
            }
        }

        // ------------------------------------------------------------------ the trade tree

        /// <summary>
        /// The trades as a tree, the way Stonehearth shows its jobs: the worker at the root, the
        /// basic trades in a row under it, and each advanced trade hanging below the one it grows
        /// from, with the level that one must reach. A tile shows the icon, the name, the level the
        /// villager has in it (if any) and an aptitude bar; the current trade's name in mel, the
        /// picked one bracketed, the closed ones dimmed with a lock. Below, what the change means
        /// for the picked trade (experience from nothing, or the old experience back), and the stamp.
        /// </summary>
        VisualElement JobGrid(EntityManager em, Entity v, in Villager villager)
        {
            var layer = new VisualElement();
            layer.style.position = Position.Absolute;
            layer.style.left = layer.style.right = layer.style.top = layer.style.bottom = 0;
            // A click beside the tree puts it away.
            layer.RegisterCallback<ClickEvent>(e => { if (e.target == layer) { _jobGrid = false; RenderWindow(); } });

            var panel = Cozy.Column();
            panel.style.position = Position.Absolute;
            panel.style.right = 26;
            panel.style.top = 110;
            panel.style.width = 960; // eleven basic trades side by side
            panel.style.backgroundColor = Cozy.Madeira;
            Cozy.Border(panel, Cozy.Moldura, 4f);
            var head = Cozy.Row(0);
            head.style.marginBottom = 0;
            head.style.minHeight = 40;
            head.style.backgroundColor = Cozy.Musgo;
            head.style.borderTopWidth = 3;
            head.style.borderTopColor = Cozy.MusgoClaro;
            head.style.borderBottomWidth = 4;
            head.style.borderBottomColor = Cozy.Moldura;
            head.style.paddingLeft = 14;
            head.style.paddingRight = 6;
            Label title = Cozy.Title($"Árvore de ofícios · {villager.Name}", 17f);
            title.style.flexGrow = 1;
            title.style.paddingTop = title.style.paddingBottom = 0;
            head.Add(title);
            Button close = Cozy.Btn("", () => { _jobGrid = false; RenderWindow(); }, Cozy.BtnKind.Secondary, "icons/x", small: true, iconTint: Cozy.Creme);
            close.style.backgroundColor = Cozy.Moldura;
            close.tooltip = "Fechar";
            head.Add(close);
            panel.Add(head);

            var body = Cozy.Column();
            body.style.paddingLeft = body.style.paddingRight = 16;
            body.style.paddingTop = body.style.paddingBottom = 14;
            ColonyStock stock = em.GetComponentData<ColonyStock>(Colony.Ensure(em));
            TradeExperience kept = em.HasComponent<TradeExperience>(v) ? em.GetComponentData<TradeExperience>(v) : default;
            bool masonsBench = false;
            using (var q = em.CreateEntityQuery(typeof(MechanicalPart)))
            using (var parts = q.ToEntityArray(Allocator.Temp))
                foreach (Entity part in parts)
                    if (em.GetComponentData<MechanicalPart>(part).Kind == PartKind.MasonBench && MechanicsSystem.IsBuilt(em, part)) { masonsBench = true; break; }
            Villager self = villager;
            bool Shown(Profession p) => Professions.Selectable(p) && Deeds.Known(em, p);
            string Missing(Profession p) =>
                p != self.Profession && Professions.Tool(p, out Item tool) && stock.Get(tool) <= 0 ? "falta " + ItemCatalog.Name(tool).ToLowerInvariant() + " no estoque" : null;
            string Rule(Profession p) => p == self.Profession ? null : Professions.Requirement(p, self, kept, masonsBench);

            VisualElement Tile(Profession prof)
            {
                bool current = self.Profession == prof;
                string missing = Missing(prof), rule = Rule(prof);
                bool locked = missing != null || rule != null;
                Profession chosen = prof;
                VisualElement tile = Cozy.Tile(84f, 0f, () => { _jobPick = chosen; RenderWindow(); }, chosen: prof == _jobPick, off: locked);
                tile.style.paddingTop = 6;
                tile.style.paddingBottom = 4;
                VisualElement icon = Cozy.ProfessionIcon(prof, 26f);
                icon.style.marginRight = 0;
                tile.Add(icon);
                Label name = Cozy.Txt(Professions.Name(prof), 11f, current ? Cozy.Mel : Cozy.Creme);
                name.style.marginTop = 3;
                tile.Add(name);
                int xp = Professions.ExperienceIn(prof, self, kept);
                Label level = Cozy.Txt(xp > 0 ? Professions.LevelName(xp) : "-", 10f, Cozy.CremeSuave);
                level.style.marginBottom = 3;
                tile.Add(level);
                tile.Add(Cozy.Meter(self.Stats.Aptitude(prof) / 100f, Cozy.Ceu, 5f, 60f));
                if (locked)
                {
                    VisualElement lockIcon = Cozy.Icon("icons/cadeado", Cozy.Creme, 13f);
                    lockIcon.style.position = Position.Absolute;
                    lockIcon.style.right = 3;
                    lockIcon.style.top = 3;
                    tile.Add(lockIcon);
                }
                tile.tooltip = $"{Professions.Name(prof)} · aptidão {Mathf.RoundToInt(self.Stats.Aptitude(prof))}"
                               + (xp > 0 ? $" · experiência {xp} ({Professions.LevelName(xp)})" : "")
                               + (current ? " · ofício atual" : "")
                               + (rule != null ? " · " + rule : missing != null ? " · " + missing : "");
                return tile;
            }

            // A short stalk under a tile, with the level the trade above must reach.
            VisualElement Stalk(Profession child)
            {
                var stalk = Cozy.Column();
                stalk.style.alignItems = Align.Center;
                var line = new VisualElement();
                line.style.width = 3;
                line.style.height = 8;
                line.style.backgroundColor = Cozy.Moldura;
                stalk.Add(line);
                int level = Professions.ParentLevel(child);
                stalk.Add(Cozy.Txt(level >= 2 ? "especialista" : "experiente", 10f, Cozy.CremeSuave));
                if (Professions.AltParent(child, out Profession alt))
                    stalk.Add(Cozy.Txt($"(ou {Professions.Name(alt).ToLowerInvariant()})", 10f, Cozy.CremeSuave));
                var line2 = new VisualElement();
                line2.style.width = 3;
                line2.style.height = 6;
                line2.style.backgroundColor = Cozy.Moldura;
                stalk.Add(line2);
                return stalk;
            }

            void Branch(VisualElement column, Profession prof)
            {
                column.Add(Tile(prof));
                for (int c = 0; c < Professions.Count; c++)
                {
                    var child = (Profession)c;
                    if (child == prof || Professions.Parent(child) != prof || !Shown(child)) continue;
                    column.Add(Stalk(child));
                    Branch(column, child);
                }
            }

            // The root, the rail under it, then a column per basic trade.
            var root = Cozy.Row(0);
            root.style.justifyContent = Justify.Center;
            root.style.marginBottom = 0;
            root.Add(Tile(Profession.Worker));
            body.Add(root);
            var trunk = new VisualElement();
            trunk.style.alignSelf = Align.Center;
            trunk.style.width = 3;
            trunk.style.height = 10;
            trunk.style.backgroundColor = Cozy.Moldura;
            body.Add(trunk);
            var rail = new VisualElement();
            rail.style.height = 3;
            rail.style.marginLeft = rail.style.marginRight = 42;
            rail.style.backgroundColor = Cozy.Moldura;
            body.Add(rail);
            var columns = Cozy.Row(0);
            columns.style.alignItems = Align.FlexStart;
            columns.style.justifyContent = Justify.SpaceBetween;
            columns.style.marginBottom = 12;
            for (int p = 0; p < Professions.Count; p++)
            {
                var prof = (Profession)p;
                if (prof == Profession.Worker || Professions.Parent(prof) != Profession.Worker || !Shown(prof)) continue;
                var column = Cozy.Column();
                column.style.alignItems = Align.Center;
                var drop = new VisualElement();
                drop.style.width = 3;
                drop.style.height = 8;
                drop.style.backgroundColor = Cozy.Moldura;
                column.Add(drop);
                Branch(column, prof);
                columns.Add(column);
            }
            body.Add(columns);

            // What changing to the picked trade means.
            Profession pick = _jobPick;
            string pickMissing = Missing(pick), pickRule = Rule(pick);
            bool pickOpen = pickMissing == null && pickRule == null;
            int pickXp = Professions.ExperienceIn(pick, self, kept);
            string about;
            if (pick == self.Profession) about = $"{Professions.Name(pick)} é o ofício atual ({self.Experience} de experiência, {Professions.LevelName(self.Experience)}).";
            else if (pickRule != null) about = $"{Professions.Name(pick)}: {pickRule}.";
            else if (pickMissing != null) about = $"{Professions.Name(pick)}: {pickMissing}.";
            else if (pickXp > 0) about = $"Volta a ser {Professions.Name(pick).ToLowerInvariant()}: retoma {pickXp} de experiência ({Professions.LevelName(pickXp)}). O ofício atual guarda o que já aprendeu.";
            else about = $"Vira {Professions.Name(pick).ToLowerInvariant()} começando do zero. O ofício atual guarda o que já aprendeu, caso volte a ele.";
            Label detail = Cozy.Txt(about, 12f, pickOpen ? Cozy.Creme : Cozy.Telha, wrap: true);
            detail.style.marginBottom = 8;
            body.Add(detail);

            var foot = Cozy.Row(0);
            foot.style.marginBottom = 0;
            VisualElement legend = Cozy.Chip("fechado: falta ferramenta ou nível", Cozy.ChipKind.Outline, "icons/cadeado", Cozy.Creme);
            legend.style.marginRight = 6;
            foot.Add(legend);
            foot.Add(Cozy.Chip("barra: aptidão", Cozy.ChipKind.Outline));
            foot.Add(Cozy.Grow());
            Entity who = v;
            foot.Add(Cozy.Stamp("Trocar", () =>
            {
                if (Em.Exists(who)) Em.SetComponentData(who, new ProfessionRequest { Wanted = pick, Pending = true });
                _jobGrid = false;
                RenderWindow();
            }, pickOpen && pick != self.Profession));
            body.Add(foot);
            panel.Add(body);
            layer.Add(panel);
            return layer;
        }
    }
}
