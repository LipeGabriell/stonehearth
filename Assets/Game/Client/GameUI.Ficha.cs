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
    /// The villager's sheet (the mockup "Ficha C"): on top, fixed, the portrait, the name and
    /// surname, the trait, health and mood as tags, the experience bar, and following or finding
    /// them; then two tabs. "Agora" (all in view, no scrolling): the illness, when there is one,
    /// in a strip; then three columns: the attributes; needs, what they do now and the mood; the
    /// trade (changing it in a grid of the trades), what they are best at, the work they take and
    /// their own rules for eating and sleeping. "Vida" (GameUI.FichaVida.cs): traits and marks,
    /// the family and friends, what they lived through. The bed and house and the rarer actions
    /// sit in the footer.
    /// </summary>
    public partial class GameUI
    {
        /// <summary>Whose sheet the trade grid belongs to, whether it is open and the trade picked in it.</summary>
        Entity _sheetOf;
        bool _jobGrid;
        Profession _jobPick;

        /// <summary>The sheet's open tab, kept while the game runs.</summary>
        const string SheetNow = "Agora", SheetLife = "Vida";
        static string s_sheetTab = SheetNow;

        /// <summary>Captures: the sheet's trade grid open.</summary>
        void OpenJobGrid()
        {
            _jobGrid = true;
            if (_sheetOf != Entity.Null && Em.Exists(_sheetOf)) _jobPick = Em.GetComponentData<Villager>(_sheetOf).Profession;
            RenderWindow();
        }

        /// <summary>Captures: one of the sheet's tabs.</summary>
        void ShowSheetTab(string tab)
        {
            s_sheetTab = tab == SheetLife ? SheetLife : SheetNow;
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
            if (!_jobGrid) _treeFramed = false;
            Villager villager = em.GetComponentData<Villager>(v);
            VillagerNeeds needs = em.GetComponentData<VillagerNeeds>(v);
            Add(SheetIdentity(em, v, villager, needs));
            if (villager.IsTrader) return;
            Add(SheetTabs());
            if (s_sheetTab == SheetLife)
            {
                Add(SheetLifeTab(em, v, villager));
                SheetFooter(em, v, villager);
                return;
            }
            if (em.HasComponent<Illness>(v)) Add(SheetIllness(em, v, em.GetComponentData<Illness>(v)));
            VisualElement potions = SheetPotions(em, v);
            if (potions != null) Add(potions);
            VisualElement warmth = SheetWarmth(em, v); // H4-3
            if (warmth != null) Add(warmth);
            VisualElement offering = SheetOffering(em, v); // H4-3
            if (offering != null) Add(offering);
            VisualElement volcano = SheetVolcano(em, v); // H4-6
            if (volcano != null) Add(volcano);
            VisualElement forest = SheetForest(em, v); // H4-5 (provisório até o mockup)
            if (forest != null) Add(forest);
            VisualElement druid = SheetDruid(em, v);
            if (druid != null) Add(druid);
            VisualElement swamp = SheetSwamp(em, v); // H4-4 (provisório até as telas novas)
            if (swamp != null) Add(swamp);

            var columns = Cozy.Row(0);
            columns.style.alignItems = Align.FlexStart;
            columns.style.marginTop = 8;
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
            columns.style.marginBottom = -14; // into the body's bottom padding: all of it in view
            Add(columns);
            SheetFooter(em, v, villager);
            if (_jobGrid) _windowOverlay.Add(JobGrid(em, v, villager));
        }

        // ------------------------------------------------------------------ identity

        void ObjectIdentity(string name, VisualElement portrait, string state, bool danger = false)
        {
            _windowTitle.text = "Ficha";
            WindowIcon("icons/ficha");
            VisualElement band = SheetIdentityBand(name, portrait, out VisualElement identity);
            band.style.marginBottom = 10;
            if (!string.IsNullOrEmpty(state))
            {
                VisualElement chip = Cozy.Chip(state, danger ? Cozy.ChipKind.Alarm : Cozy.ChipKind.Info);
                chip.style.alignSelf = Align.FlexStart;
                chip.style.maxWidth = Length.Percent(100);
                chip.style.minHeight = 24;
                chip.style.height = StyleKeyword.Auto;
                chip.Q<Label>().style.whiteSpace = WhiteSpace.Normal;
                identity.Add(chip);
            }
            Add(band);
        }

        static VisualElement SheetIcon(string icon) => SheetIconFrame(Cozy.Icon(icon, Cozy.Creme, 56f));

        static VisualElement SheetItem(Item item) => SheetIconFrame(Cozy.ItemIcon(item, 56f));

        static VisualElement SheetIconFrame(VisualElement icon)
        {
            var frame = new VisualElement();
            frame.style.width = frame.style.height = 80;
            frame.style.alignItems = Align.Center;
            frame.style.justifyContent = Justify.Center;
            frame.style.backgroundColor = Cozy.Ceu;
            Cozy.Border(frame, Cozy.Moldura, 2f);
            icon.style.marginRight = 0;
            frame.Add(icon);
            return frame;
        }

        static VisualElement SheetIdentityBand(string title, VisualElement portrait, out VisualElement identity, string surname = null)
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
            portrait.style.flexShrink = 0;
            portrait.style.marginRight = 14;
            band.Add(portrait);

            identity = Cozy.Column();
            identity.style.flexGrow = 1;
            identity.style.flexShrink = 1;
            Label name = Cozy.Title(title, 28f);
            name.style.whiteSpace = WhiteSpace.Normal;
            name.style.paddingTop = name.style.paddingBottom = 0;
            name.style.marginTop = -4;
            name.style.marginBottom = 2;
            if (string.IsNullOrEmpty(surname)) identity.Add(name);
            else
            {
                // The surname after the name, smaller and in creme-suave.
                var full = Cozy.Row(0);
                full.style.alignItems = Align.FlexEnd;
                full.style.marginBottom = 0;
                name.style.marginRight = 8;
                full.Add(name);
                Label family = Cozy.Title(surname, 21f, Cozy.CremeSuave);
                family.style.paddingTop = family.style.paddingBottom = 0;
                family.style.marginBottom = 5;
                full.Add(family);
                identity.Add(full);
            }
            band.Add(identity);
            return band;
        }

        void AddResidentArrows(EntityManager em, Entity current, VisualElement band, VisualElement bust)
        {
            using var query = em.CreateEntityQuery(typeof(Villager), typeof(VillagerNeeds));
            using var all = query.ToEntityArray(Allocator.Temp);
            var residents = new List<(Entity Id, string Name)>();
            foreach (Entity id in all)
            {
                Villager person = em.GetComponentData<Villager>(id);
                if (!person.IsTrader) residents.Add((id, person.Name.ToString()));
            }
            if (residents.Count < 2) return;
            residents.Sort((a, b) =>
            {
                int order = System.StringComparer.CurrentCultureIgnoreCase.Compare(a.Name, b.Name);
                return order != 0 ? order : a.Id.Index.CompareTo(b.Id.Index);
            });
            int index = residents.FindIndex(p => p.Id == current);
            if (index < 0) return;

            Button Arrow(string symbol, int step)
            {
                var target = residents[(index + step + residents.Count) % residents.Count];
                Button button = Cozy.Btn(symbol, () =>
                {
                    if (!Em.Exists(target.Id)) { RenderWindow(); return; }
                    ColonyRenderSystem.Selected = target.Id;
                    _refresh = 0f;
                    RenderWindow();
                });
                button.name = step < 0 ? "resident-prev" : "resident-next";
                button.tooltip = (step < 0 ? "Anterior · " : "Próximo · ") + target.Name;
                button.style.width = 32;
                button.style.paddingLeft = button.style.paddingRight = 0;
                button.style.marginRight = step < 0 ? 6 : 14;
                return button;
            }
            bust.style.marginRight = 6;
            band.Insert(0, Arrow("◀", -1));
            band.Insert(2, Arrow("▶", 1));
        }

        VisualElement SheetIdentity(EntityManager em, Entity v, in Villager villager, in VillagerNeeds needs)
        {
            VisualElement bust = Portraits.Element(villager.VisualLook, villager.Profession, 80f, villager.IsTrader);
            VisualElement band = SheetIdentityBand(villager.Name.ToString(), bust, out VisualElement who, Lives.Surname(em, v));
            band.style.paddingTop = 7;
            band.style.paddingBottom = 7;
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
                return band;
            }
            AddResidentArrows(em, v, band, bust);
            Chip(Cozy.Chip(Traits.Name(villager.Trait), Cozy.ChipKind.Good, TraitIcon(villager.Trait)), Capital(Traits.Description(villager.Trait)) + ".");
            int maxHealth = villager.Stats.MaxHealth;
            Chip(Cozy.Chip($"{Mathf.RoundToInt(needs.Health * maxHealth)}/{maxHealth}", Cozy.ChipKind.Bad, "icons/heart", Cozy.Telha), "Vida");
            MoodLevel level = MoodLevels.Of(needs.Mood);
            int trend = em.HasComponent<MoodHistory>(v) ? MoodLevels.Trend(em.GetComponentData<MoodHistory>(v).HourAgo, needs.Mood) : 0;
            Chip(Cozy.Chip(MoodLevels.Name(level) + (trend > 0 ? " ▲" : trend < 0 ? " ▼" : ""), Cozy.ChipKind.Honey),
                $"Ânimo {Mathf.RoundToInt(needs.Mood * 100f)}%" + (trend > 0 ? " · melhorando" : trend < 0 ? " · piorando" : ""));
            // States worth a tag: in danger, ill, away, the mayor, retired, a title earned, a meal's lift.
            if (em.HasComponent<KnockedOut>(v)) Chip(Cozy.Chip("Caído", Cozy.ChipKind.Alarm, "icons/heart", Cozy.Creme), "Precisa de alguém que o levante.");
            if (em.HasComponent<Captive>(v)) Chip(Cozy.Chip("Levado pelos orcs", Cozy.ChipKind.Alarm), "Resgate em Defesa.");
            if (em.HasComponent<Illness>(v))
            {
                Illness ill = em.GetComponentData<Illness>(v);
                double now = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;
                if (ill.Kind == IllnessKind.Fever)
                {
                    Chip(Cozy.Chip("Febre", Cozy.ChipKind.Alarm), $"De cama, sem trabalhar. Faltam {Colds.TreatmentsLeft(ill, false)} tratamentos do curandeiro ({Colds.TreatmentsLeft(ill, true)} na enfermaria); sem tratamento, perde {Mathf.RoundToInt(IllnessRules.UntreatedLossPerDay * 100f)}% da vida por dia.");
                }
                else if (ill.Kind == IllnessKind.Rot) // H4-4
                    Chip(Cozy.Chip("Podridão", Cozy.ChipKind.Alarm), $"De cama, sem trabalhar. Faltam {Colds.TreatmentsLeft(ill, false)} tratamentos do curandeiro ({Colds.TreatmentsLeft(ill, true)} na enfermaria), ou um antídoto; sem tratamento, perde {Mathf.RoundToInt(SwampRules.RotLossPerDay * 100f)}% da vida por dia.");
                else Chip(Cozy.Chip("Resfriado", Cozy.ChipKind.Bad), $"Anda e trabalha mais devagar; passa em {Mathf.Max(0f, (float)((ill.Until - now) / WorldTime.DayLength)).ToString("0.#", PtBr)} dias.");
            }
            Entity home = Settlements.HomeOf(em, v);
            if (home != Entity.Null && home != Settlements.Village(em)) Chip(Cozy.Chip(Settlements.Name(em, home), Cozy.ChipKind.Info, "icons/mapa"), "Mora neste posto avançado.");
            else if (em.HasComponent<Away>(v)) Chip(Cozy.Chip("Em expedição", Cozy.ChipKind.Info, "icons/mapa"), "Fora da vila até o retorno do grupo.");
            else if (em.HasComponent<OnJourney>(v)) Chip(Cozy.Chip("Em viagem", Cozy.ChipKind.Info, "icons/mapa"), Capital(Travel.Status(em, v)) + ".");
            if (Mayors.MayorId(em) == villager.Id) Chip(Cozy.Chip("Prefeitura", Cozy.ChipKind.Outline, "icons/crown", Cozy.Mel), "Governa a vila, e isso anima um pouco todo mundo.");
            if (villager.Retired) Chip(Cozy.Chip("Aposentadoria", Cozy.ChipKind.Info), "Descansa e conversa, e ajuda quem segue no mesmo ofício a trabalhar mais rápido.");
            string title = Deeds.TitleOf(em, v);
            if (title != null) Chip(Cozy.Chip(title, Cozy.ChipKind.Outline, "icons/estrela", Cozy.Mel), "É o apelido que ganhou na vila.");
            if (em.HasComponent<MealBuff>(v))
            {
                MealBuff buff = em.GetComponentData<MealBuff>(v);
                if (buff.Kind != BuffKind.None && em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds < buff.Until)
                    Chip(Cozy.Chip("Bem alimentado", Cozy.ChipKind.Good, "icons/apple"), Capital(MealBuff.Describe(buff.Kind)) + ".");
            }
            var move = Cozy.Btn("Ir até…", () =>
            {
                var tools = ToolController.Instance;
                if (tools == null) return;
                CloseWindow();
                tools.DirectedVillager = v;
                tools.SetTool(Tool.DirectVillager);
                tools.Message = "Clique no chão para escolher o destino.";
            }, Cozy.BtnKind.Secondary, "icons/flag", small: true);
            move.SetEnabled(VillagerSystem.CanDirect(em, v));
            VisualElement goTo = em.HasComponent<KnockedOut>(v) ? PriorityButton(v, "Priorizar socorro") : move;
            goTo.style.marginRight = 6;
            chips.Add(goTo);
            // EXTRA-2: mudar o caminho do grupo da vila já na estrada.
            if (Travel.InGroup(em, v, out Entity journey, out TravelGroup trip) && trip.Faction == TravelFaction.Village && !trip.Homeward
                && trip.State != TravelState.Planning && em.GetBuffer<TravelStep>(journey).Length > 0)
            {
                int3 tail = em.GetBuffer<TravelStep>(journey)[TravelSystem.TailOf(em, journey)].Cell;
                chips.Add(WayButton("grupo", trip.Destination.ToString(), tail, trip.To, em.HasComponent<TravelCart>(journey), null, group: journey));
            }
            // EXTRA-4: a ficha do grupo com quem viaja, e chamar de volta (com o que se perde na dica).
            if (journey != Entity.Null && trip.Faction == TravelFaction.Village)
            {
                Button group = Cozy.Btn("Ver grupo", () => { CloseWindow(); AbrirGrupo(journey); }, Cozy.BtnKind.Secondary, "icons/people", small: true);
                group.name = "ver-grupo";
                group.style.marginRight = 6;
                chips.Add(group);
                RecallBlock block = Recalls.Blocked(em, journey);
                if (block is RecallBlock.None or RecallBlock.Returning or RecallBlock.NobodyStanding)
                {
                    Button back = Cozy.Btn("Chamar de volta", () => { CloseWindow(); AbrirGrupo(journey, chamar: true); }, Cozy.BtnKind.Secondary, small: true);
                    back.SetEnabled(block == RecallBlock.None);
                    back.tooltip = block == RecallBlock.None ? Capital(Recalls.LossText(Recalls.Loss(em, journey, out float relation), relation)) : Capital(Recalls.Why(block));
                    chips.Add(back);
                }
            }
            if (villager.Profession is Profession.Guard or Profession.Archer && Professions.Tool(villager.Profession, out Item plainWeapon))
            {
                Professions.BetterWeapon(villager.Profession, int.MaxValue, out Item betterWeapon);
                Equipment armed = em.HasComponent<Equipment>(v) ? em.GetComponentData<Equipment>(v) : default;
                Item blade = Combat.BladeOf(villager.Profession, armed);
                Item inHand = blade != default ? blade : villager.IronSword ? betterWeapon : plainWeapon;
                bool arrow = villager.Profession == Profession.Archer && armed.ObsidianArrow;
                Label weapon = Cozy.Txt(ItemCatalog.Name(inHand) + (arrow ? $" · {ItemCatalog.Name(Item.ObsidianArrow).ToLowerInvariant()} (ataque +{VolcanoRecipes.ArrowAttack:0})" : ""), 12f, Cozy.Creme);
                weapon.tooltip = PiecesNote(em, v, inHand).TrimStart('\n'); // Ofícios
                chips.Add(weapon);
            }
            // A picareta e o machado que ele leva, com o ganho de verdade (material vezes qualidade).
            if (em.HasComponent<ToolGrade>(v))
            {
                ToolGrade tools = em.GetComponentData<ToolGrade>(v);
                foreach (TaskKind work in new[] { TaskKind.Mine, TaskKind.Chop })
                {
                    Item tool = tools.Best(work == TaskKind.Mine);
                    if (tool == default) continue;
                    string gain = (work == TaskKind.Mine ? "mineração " : "corte ") + Cozy.Change(tools.Speed(work == TaskKind.Mine) * Pieces.ToolFactor(em, v, work));
                    string note = PiecesNote(em, v, tool).TrimStart('\n');
                    VisualElement chip = Cozy.Chip($"{ItemCatalog.Name(tool)} · {gain}", Cozy.ChipKind.Info);
                    chip.name = "tool-" + work;
                    Chip(chip, note.Length > 0 ? note : $"{ItemCatalog.Name(tool)} de qualidade comum.");
                }
            }
            who.Add(chips);
            // Experience in the trade, to the next level.
            int xp = villager.Experience;
            int lvl = Professions.Level(xp);
            int next = TradeLevels.Next(xp);
            var xpRow = Cozy.Row(0);
            xpRow.style.marginBottom = 0;
            VisualElement bar = Cozy.Meter(next > 0 ? xp / (float)next : 1f, Cozy.Broto, 10f);
            bar.style.marginRight = 10;
            xpRow.Add(bar);
            xpRow.Add(Cozy.Txt(next > 0 ? $"{xp}/{next} xp" : $"{xp} xp", 12f, Cozy.CremeSuave));
            xpRow.tooltip = next > 0 ? $"Faltam {next - xp} XP em {Professions.Name(villager.Profession).ToLowerInvariant()} para chegar a {TradeLevels.Name(lvl + 1)}."
                                     : $"Nível máximo de experiência em {Professions.Name(villager.Profession).ToLowerInvariant()}.";
            who.Add(xpRow);

            var actions = Cozy.Column();
            actions.style.marginLeft = 16;
            actions.style.alignItems = Align.Stretch;
            Entity self = v;
            Button follow = Cozy.Btn("Seguir", () => { CloseWindow(); Focus(self); if (_followed != self) ToggleFollow(self); }, Cozy.BtnKind.Secondary, "icons/person", small: true);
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
                _ => "Ajuda na aptidão de cozinheiros, pastores e curandeiros. Junto com a força de vontade, conta na escolha do prefeito.",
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
            needsSection.style.marginBottom = 8;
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
            // Room for eight lines in all (six under a strip): what weighs gets up to three, what helps the rest.
            // (Two fewer with the illness strip over the columns.)
            int room = em.HasComponent<Illness>(v) ? 6 : 8;
            int badLines = math.clamp(bad.Count, 1, 3);
            int goodLines = math.clamp(good.Count, 1, room - badLines);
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

        /// <summary>Um nome comprido ("Colocar bancada do artesão de pedra") quebra em duas linhas dentro do botão.</summary>
        static void WrapButton(Button b)
        {
            Label l = b.Q<Label>();
            if (l == null) return;
            b.style.height = StyleKeyword.Auto;
            b.style.minHeight = 36;
            b.style.paddingTop = b.style.paddingBottom = 4;
            l.style.whiteSpace = WhiteSpace.Normal;
            l.style.flexShrink = 1;
            l.style.unityTextAlign = TextAnchor.MiddleCenter;
        }

        VisualElement SheetTrade(EntityManager em, Entity v, in Villager villager)
        {
            var column = Cozy.Column();
            Entity self = v;

            // The trade now, and the way to change it.
            VisualElement trade = Cozy.Section("Ofício", "icons/hammer");
            var now = Cozy.Row(0);
            now.style.alignItems = Align.FlexStart;
            now.style.marginBottom = 0;
            VisualElement tile = Cozy.Tile(116f, 0f, null, chosen: true); // a altura é a do ícone, do ofício e do nível, inteiros
            tile.name = "ficha-oficio";
            tile.Add(Cozy.ProfessionIcon(villager.Profession, 28f));
            tile[tile.childCount - 1].style.marginRight = 0;
            Label job = Cozy.Txt(Professions.Name(villager.Profession), 12f, wrap: true);
            job.style.unityTextAlign = TextAnchor.MiddleCenter;
            job.style.marginTop = 2;
            tile.Add(job);
            tile.Add(Cozy.Txt(Capital(Professions.LevelName(villager.Experience)), 11f, Cozy.CremeSuave));
            tile.style.marginRight = 10;
            now.Add(tile);
            var side = Cozy.Column();
            side.style.flexGrow = 1;
            side.style.flexShrink = 1;
            side.style.flexBasis = 0;
            side.style.minWidth = 0;
            Button change = Cozy.Btn("Trocar de ofício ▼", () => { _jobGrid = !_jobGrid; _jobPick = Em.Exists(self) ? Em.GetComponentData<Villager>(self).Profession : Profession.Worker; RenderWindow(); });
            change.style.marginBottom = 6;
            side.Add(change);
            var stations = new HashSet<PartKind>();
            foreach (RecipeDef r in Recipes.All)
            {
                if (r.Profession != villager.Profession || !stations.Add(r.Station)) continue;
                PartKind kind = r.Station;
                Entity bench = Recipes.StationFor(em, kind, villager.Id);
                string stationName = Capital(PartCatalog.Name(kind));
                if (bench != Entity.Null)
                {
                    bool own = em.GetComponentData<MechanicalPart>(bench).OwnerId > 0;
                    var open = Cozy.Btn(stationName + (own ? " · Pessoal" : " · Livre"), () => OpenWorkshop(bench));
                    open.style.marginBottom = 6;
                    WrapButton(open);
                    side.Add(open);
                    continue;
                }
                var shop = Cozy.Btn("Colocar " + PartCatalog.Name(kind), () =>
                {
                    if (ToolController.Instance == null) return;
                    ToolController.Instance.PlaceKind = kind;
                    ToolController.Instance.Orientation = 0;
                    _window.style.display = DisplayStyle.None;
                    _windowKind = "";
                    ToolController.Instance.SetTool(Tool.Place);
                });
                shop.style.marginBottom = 6;
                WrapButton(shop);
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
                Label q = Cozy.Txt($"Fila · {queue.Length}", 12f, Cozy.CremeSuave);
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
            trade.style.marginBottom = 8;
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
                row.style.marginBottom = i < 2 ? 3 : 0;
                VisualElement icon = Cozy.ProfessionIcon(p, 18f);
                icon.style.marginRight = 8;
                row.Add(icon);
                Label n = Cozy.Txt(Professions.Name(p), 13f);
                n.style.width = 116;
                n.style.flexShrink = 0;
                row.Add(n);
                row.Add(Cozy.Meter(stats.Aptitude(p) / 100f, i == 0 ? Cozy.Mel : Cozy.Ceu, 10f));
                Label value = Cozy.Txt(Mathf.RoundToInt(stats.Aptitude(p)).ToString(), 13f);
                value.style.width = 30;
                value.style.unityTextAlign = TextAnchor.MiddleRight;
                row.Add(value);
                suits.Add(row);
            }
            suits.style.marginBottom = 8;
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
            work.style.marginBottom = 8;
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

        /// <summary>Um botão que não vale agora: apagado, com o motivo no tooltip (null: fica como está).</summary>
        static void Bloquear(Button b, string motivo)
        {
            if (motivo == null) return;
            b.SetEnabled(false);
            b.style.opacity = 0.5f;
            b.tooltip = motivo;
        }

        /// <summary>The name of the house someone's bed stands in, or null (no bed, or a bed outside a house).</summary>
        static string HouseOf(EntityManager em, int villagerId)
        {
            Entity bed = Entity.Null;
            using (var bq = em.CreateEntityQuery(typeof(BedOwner), typeof(MechanicalPart)))
            using (var beds = bq.ToEntityArray(Allocator.Temp))
                foreach (Entity b in beds)
                    if (em.GetComponentData<BedOwner>(b).OwnerId == villagerId) { bed = b; break; }
            if (bed == Entity.Null) return null;
            var inside = new List<Entity>();
            using var hq = em.CreateEntityQuery(typeof(BuildingSpec));
            using var houses = hq.ToEntityArray(Allocator.Temp);
            foreach (Entity h in houses)
            {
                BedsIn(em, em.GetComponentData<BuildingSpec>(h).Room, inside);
                if (inside.Contains(bed)) return HouseName(em, h, inside);
            }
            return null;
        }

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
                string house = HouseOf(em, villager.Id);
                if (house != null) bedText += " · " + house;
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
            PetActions(em, self, villager, Action); // EXTRA-3: o mascote, o estado, adotar com o motivo
            // The mayor: one at a time.
            int mayor = Mayors.MayorId(em);
            // H3-3: no Reinado, com o governante vivo, nem se nomeia outro nem ele deixa o cargo (o motivo no botão).
            if (mayor == villager.Id)
            {
                Button resign = Cozy.Btn("Deixar o cargo", () =>
                {
                    if (Mayors.AppointProblem(Em, 0) == null) Mayors.Appoint(Em, 0);
                    RenderWindow();
                }, Cozy.BtnKind.Ghost, "icons/crown", small: true);
                resign.name = "deixar-cargo";
                Bloquear(resign, Mayors.AppointProblem(em, 0));
                Action(resign);
            }
            else
            {
                Button appoint = Cozy.Btn(mayor == 0 ? "Nomear prefeito" : "Trocar o prefeito", () =>
                {
                    if (Em.Exists(self) && Mayors.AppointProblem(Em, Em.GetComponentData<Villager>(self).Id) == null)
                        Mayors.Appoint(Em, Em.GetComponentData<Villager>(self).Id);
                    RenderWindow();
                }, Cozy.BtnKind.Secondary, "icons/crown", small: true);
                appoint.name = "nomear-prefeito";
                appoint.tooltip = Mayors.Suggest(em) == v ? "A vila sugere este morador pela soma de compaixão e força de vontade. O prefeito melhora o ânimo da vila e facilita a chegada de novos moradores." : "O prefeito melhora o ânimo da vila e reduz de 55% para 50% o ânimo médio necessário para atrair novos moradores.";
                Bloquear(appoint, Mayors.AppointProblem(em, villager.Id));
                Action(appoint);
            }
            // H2-6: a expedição em grupo: o cartógrafo parte com quem estiver marcado para ir.
            bool onTrip = em.HasComponent<OnJourney>(v) || Journeys.PartyOf(em, villager.Id) != Entity.Null;
            if (villager.Profession == Profession.Cartographer && !onTrip)
            {
                int going = Journeys.Companions(em, v).Count;
                Button go = Cozy.Btn(going > 0 ? $"Partir em expedição (+{going})" : "Partir em expedição", () =>
                {
                    if (!Journeys.Send(Em, self, out string why) && ToolController.Instance != null) ToolController.Instance.Message = "Não deu: " + why + ".";
                    RenderWindow();
                }, Cozy.BtnKind.Secondary, "icons/mapa", small: true);
                go.tooltip = "Vai para a região desconhecida mais próxima. Para escolher outra, abra Cidade › Mapa. Gasta 1 comida por pessoa ao dia, ou metade com um caçador no grupo.";
                Action(go);
            }
            else if (villager.Profession != Profession.Cartographer && !em.HasComponent<Child>(v) && !onTrip && !villager.IsTrader)
            {
                bool companion = em.HasComponent<ExpeditionCompanion>(v);
                Item[] finds = JourneyRules.Finds(villager.Profession, out int min, out int max);
                Button with = Cozy.Btn(companion ? "Vai na expedição" : "Ir na expedição", () => { Journeys.SetCompanion(Em, self, !Em.HasComponent<ExpeditionCompanion>(self)); RenderWindow(); },
                    companion ? Cozy.BtnKind.Secondary : Cozy.BtnKind.Ghost, "icons/mapa", small: true);
                with.tooltip = finds == null ? "Enfrenta os perigos da estrada." : finds.Length == 1 ? $"Traz {min}–{ItemCatalog.CountName(finds[0], max)}."
                    : $"Traz {min}–{max} de {string.Join(", ", System.Array.ConvertAll(finds, f => ItemCatalog.Name(f).ToLowerInvariant()))}.";
                Action(with);
            }
            // H2-6: a marca de milícia.
            if (!villager.IsTrader && !em.HasComponent<Child>(v))
            {
                bool marked = Militia.Of(em, v).Marked;
                string cannot = Militia.CannotServe(em, v);
                Button militia = Cozy.Btn(marked ? "Na milícia" : "Milícia", () =>
                {
                    if (!Militia.Mark(Em, self, !Militia.Of(Em, self).Marked, out string why) && ToolController.Instance != null) ToolController.Instance.Message = "Não pode: " + why + ".";
                    RenderWindow();
                }, marked ? Cozy.BtnKind.Secondary : Cozy.BtnKind.Ghost, "uiicons/espadas", small: true);
                militia.tooltip = cannot != null ? Capital(cannot) + "." : $"Convocado, pega lança (ataque {MilitiaRules.SpearAttack.ToString("0.#", PtBr)}) ou funda (alcance {MilitiaRules.SlingReach:0}) no suporte e para o trabalho.";
                if (cannot == null || marked) Action(militia);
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
    }
}
