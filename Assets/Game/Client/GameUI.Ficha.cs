using System.Collections.Generic;
using Hearth.Fighting;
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
    /// A ficha de uma pessoa (interface lote 5; pranchas ficha-agora e ficha-vida): em cima, quem é, a vida
    /// e o ofício. "Agora" tem os atributos, as necessidades e o ânimo com o que ajuda e o que pesa, a
    /// aptidão, o ofício com as ferramentas, os trabalhos permitidos e a rotina. "Vida" está em
    /// GameUI.FichaVida.cs e "Magias", só do Druida e do Mago, em GameUI.Magias.cs. "Ordens" só aparece quando há o que mandar fora da vila. No pé, a
    /// cama, do que gosta e o que se pode pedir. "Equipamentos" está em GameUI.Equipamento.cs.
    /// </summary>
    public partial class GameUI
    {
        /// <summary>Whose sheet the trade grid belongs to, whether it is open and the trade picked in it.</summary>
        Entity _sheetOf;
        bool _jobGrid;
        Profession _jobPick;

        /// <summary>The sheet's open tab, kept while the game runs.</summary>
        const string SheetNow = "Agora", SheetLife = "Vida", SheetGear = "Equipamentos";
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
            s_sheetTab = tab == SheetLife || tab == SheetGear || tab == SheetDeeds || tab == SheetSpells ? tab : SheetNow;
            RenderWindow();
        }

        /// <summary>A terceira aba, só quando há o que mandar fora da vila (o altar, a floresta, a bruxa, o troll).</summary>
        const string SheetDeeds = "Ordens";

        void FichaWindow()
        {
            EntityManager em = Em;
            Entity v = ColonyRenderSystem.Selected;
            _windowTitle.text = "Ficha";
            if (v == Entity.Null || !em.Exists(v) || !em.HasComponent<Villager>(v))
            {
                Add(Cozy.Txt("Escolha alguém.", 16f, Cozy.CremeSuave));
                return;
            }
            if (v != _sheetOf) { _sheetOf = v; _jobGrid = false; _gearTry = null; }
            if (!_jobGrid) _treeFramed = false;
            Villager villager = em.GetComponentData<Villager>(v);
            VillagerNeeds needs = em.GetComponentData<VillagerNeeds>(v);
            _window.style.width = _jobGrid && !villager.IsTrader ? 1330 : 1172;
            if (_jobGrid && !villager.IsTrader) { JobGrid(em, v, villager); return; } // GameUI.TradeTree.cs
            Add(SheetIdentity(em, v, villager, needs));
            if (villager.IsTrader) return;

            var orders = new List<VisualElement>();
            foreach (VisualElement strip in new[] { SheetVolcano(em, v), SheetForest(em, v), SheetSwamp(em, v), SheetOffering(em, v) })
                if (strip != null) orders.Add(strip);
            bool spells = HasSpells(em, v);
            string tab = (s_sheetTab == SheetDeeds && orders.Count == 0) || (s_sheetTab == SheetSpells && !spells) || (s_sheetTab == SheetGear && em.HasComponent<Child>(v)) ? SheetNow : s_sheetTab;
            Add(SheetTabs(em, v, tab, orders.Count > 0, spells));
            if (tab == SheetLife) Add(SheetLifeTab(em, v, villager));
            else if (tab == SheetGear) Add(SheetGearTab(em, v, villager)); // GameUI.Equipamento.cs
            else if (tab == SheetSpells) Add(SheetSpellsTab(em, v, villager));
            else if (tab == SheetDeeds)
                foreach (VisualElement strip in orders)
                {
                    VisualElement box = SheetBox(null);
                    box.style.paddingTop = 9;
                    strip.style.marginTop = 0;
                    box.Add(strip);
                    Add(box);
                }
            else
            {
                if (em.HasComponent<Illness>(v)) Add(SheetIllness(em, v, em.GetComponentData<Illness>(v)));
                foreach (VisualElement strip in new[] { SheetWarmth(em, v), SheetPotions(em, v) })
                {
                    if (strip == null) continue;
                    strip.style.marginTop = 0;
                    strip.style.marginBottom = 8;
                    Add(strip);
                }
                var columns = Cozy.Row(0);
                columns.name = "ficha-agora";
                columns.style.alignItems = Align.FlexStart;
                columns.style.marginBottom = -14;
                void Column(VisualElement column, float share, bool last = false)
                {
                    column.style.flexGrow = share;
                    column.style.flexShrink = 1;
                    column.style.flexBasis = 0;
                    column.style.minWidth = 0;
                    column.style.marginRight = last ? 0 : 14;
                    columns.Add(column);
                }
                Column(SheetAttributes(villager.Stats), 1f);
                Column(SheetMood(em, v, villager, needs), 1.08f);
                Column(SheetTrade(em, v, villager), 1f, last: true);
                Add(columns);
            }
            SheetFooter(em, v, villager);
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
            using var query = Lookup.Of<Villager, VillagerNeeds>(em);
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

            Button Arrow(int step)
            {
                var target = residents[(index + step + residents.Count) % residents.Count];
                Button button = Cozy.BotaoGuia("", () =>
                {
                    if (!Em.Exists(target.Id)) { RenderWindow(); return; }
                    ColonyRenderSystem.Selected = target.Id;
                    _refresh = 0f;
                    RenderWindow();
                }, altura: 38f);
                button.name = step < 0 ? "resident-prev" : "resident-next";
                button.tooltip = (step < 0 ? "Voltar para " : "Ir para ") + target.Name;
                button.Add(Cozy.Simbolo(step < 0 ? Cozy.Sinal.Esquerda : Cozy.Sinal.Direita, Cozy.Creme, 12f));
                button.style.justifyContent = Justify.Center;
                button.style.width = 32;
                button.style.paddingLeft = button.style.paddingRight = 0;
                button.style.marginRight = step < 0 ? 6 : 14;
                return button;
            }
            bust.style.marginRight = 6;
            band.Insert(0, Arrow(-1));
            band.Insert(2, Arrow(1));
        }

        // ------------------------------------------------------------------ as peças da ficha

        static readonly Color SheetBand = Cozy.Hex(0x383027), SheetSlab = Cozy.Hex(0x352A23), SheetEdge = Cozy.Hex(0x291F19), SheetBlue = Cozy.Hex(0x95B9C5);

        /// <summary>A altura livre das colunas da ficha: a janela até a barra, menos o cabeçalho, as abas e o pé.</summary>
        float SheetHeight()
        {
            float h = _hud.layout.height;
            if (float.IsNaN(h) || h <= 0f) h = 900f;
            return Mathf.Max(300f, h - TopoLivre - BaseLivre - 226f);
        }

        /// <summary>Uma caixa da ficha: o título em mel, algo à direita dele e o conteúdo embaixo.</summary>
        static VisualElement SheetBox(string title, string name = null, VisualElement right = null)
        {
            VisualElement box = Cozy.Column();
            box.name = name;
            box.style.backgroundColor = SheetSlab;
            Cozy.Border(box, SheetEdge, 2f);
            box.style.paddingLeft = box.style.paddingRight = 13;
            box.style.paddingTop = 5;
            box.style.paddingBottom = 9;
            box.style.marginBottom = 8;
            box.style.flexShrink = 0;
            if (title == null) return box;
            var head = Cozy.Row(0);
            head.style.marginBottom = 2;
            head.style.minHeight = 28;
            Label t = Cozy.Heading(title, 19f);
            t.style.flexGrow = 1;
            t.style.flexShrink = 1;
            head.Add(t);
            if (right != null) head.Add(right);
            box.Add(head);
            return box;
        }

        /// <summary>Uma linha com o nome, a barra e o número.</summary>
        static VisualElement SheetBar(string name, float share, string value, Color color, string tip)
        {
            var row = Cozy.Row(0);
            row.style.marginBottom = 0;
            row.style.height = 23;
            Label n = Cozy.Curto(Cozy.Txt(name, 15f));
            n.style.width = 142;
            n.style.flexShrink = 0;
            row.Add(n);
            VisualElement m = Cozy.Medida(share, color, 9f);
            m.style.flexGrow = 1;
            m.style.flexShrink = 1;
            row.Add(m);
            Label v = Cozy.Txt(value, 15f);
            v.style.width = 48;
            v.style.unityTextAlign = TextAnchor.MiddleRight;
            row.Add(v);
            row.tooltip = tip;
            row.pickingMode = PickingMode.Position;
            return row;
        }

        // ------------------------------------------------------------------ o cabeçalho

        /// <summary>Quem é: o rosto, o nome e o sobrenome, o traço, o ânimo e o que está acontecendo com a
        /// pessoa; a vida e o ofício; seguir, ver no mapa e fechar.</summary>
        VisualElement SheetIdentity(EntityManager em, Entity v, in Villager villager, in VillagerNeeds needs)
        {
            _headOwn = true;
            Entity self = v;
            var band = Cozy.Row(0);
            band.name = "ficha-cabecalho";
            band.style.marginBottom = 0;
            band.style.marginLeft = band.style.marginRight = -16;
            band.style.marginTop = -14;
            band.style.minHeight = 92;
            band.style.paddingLeft = band.style.paddingRight = 14;
            band.style.paddingTop = band.style.paddingBottom = 6;
            band.style.backgroundColor = SheetBand;
            band.style.borderBottomWidth = 3;
            band.style.borderBottomColor = Cozy.Hex(0x231D19);
            VisualElement bust = Portraits.Element(villager.VisualLook, villager.Profession, 76f, villager.IsTrader);
            bust.style.flexShrink = 0;
            bust.style.marginRight = 14;
            band.Add(bust);

            var who = Cozy.Column();
            who.style.flexGrow = 1;
            who.style.flexShrink = 1;
            who.style.flexBasis = 0;
            who.style.minWidth = 0;
            who.style.marginRight = 16;
            var full = Cozy.Row(0);
            full.style.marginBottom = 0;
            full.style.alignItems = Align.FlexEnd;
            Label first = Cozy.Heading(villager.Name.ToString(), 27f);
            first.style.marginRight = 9;
            full.Add(first);
            string surname = Lives.Surname(em, v);
            if (surname.Length > 0)
            {
                Label family = Cozy.Curto(Cozy.Heading(surname, 21f, Cozy.CremeSuave));
                family.style.marginBottom = 2;
                full.Add(family);
            }
            who.Add(full);
            var states = Cozy.Row(0);
            states.name = "ficha-estados";
            states.style.marginBottom = 0;
            states.style.flexWrap = Wrap.Wrap;
            void State(string text, Color color, string tip, VisualElement after = null)
            {
                if (states.childCount > 0)
                {
                    Label dot = Cozy.Txt("·", 15f, Cozy.CremeSuave);
                    dot.style.marginLeft = dot.style.marginRight = 8;
                    states.Add(dot);
                }
                Label l = Cozy.Txt(text, 15f, color);
                l.tooltip = tip;
                l.pickingMode = PickingMode.Position;
                states.Add(l);
                if (after == null) return;
                after.style.marginLeft = 5;
                states.Add(after);
            }
            if (villager.IsTrader)
            {
                State("Comerciante de passagem", Cozy.Creme, null);
                who.Add(states);
                band.Add(who);
                band.Add(SheetClose());
                return band;
            }
            AddResidentArrows(em, v, band, bust);
            State(Traits.Name(villager.Trait), Cozy.Ganho, Capital(Traits.Description(villager.Trait)) + ".");
            MoodLevel level = MoodLevels.Of(needs.Mood);
            int trend = em.HasComponent<MoodHistory>(v) ? MoodLevels.Trend(em.GetComponentData<MoodHistory>(v).HourAgo, needs.Mood) : 0;
            // O traço e o ânimo podem ter o mesmo nome (Alegre): aí o segundo diz que é o ânimo.
            string mood = MoodLevels.Name(level);
            if (mood == Traits.Name(villager.Trait)) mood = "Ânimo " + mood.ToLowerInvariant();
            State(mood, level >= MoodLevel.Content ? Cozy.Creme : Cozy.Falta, $"Ânimo {Mathf.RoundToInt(needs.Mood * 100f)}%" + (trend > 0 ? ", melhorando" : trend < 0 ? ", piorando" : ""),
                trend == 0 ? null : Cozy.Simbolo(trend > 0 ? Cozy.Sinal.Cima : Cozy.Sinal.Baixo, trend > 0 ? Cozy.Ganho : Cozy.Falta, 8f));
            double clock = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;
            bool child = em.HasComponent<Child>(v);
            if (em.HasComponent<KnockedOut>(v) || em.HasComponent<Captive>(v) || child)
            {
                (string text, string why, bool bad) = Doing(em, v, clock);
                State(text, bad ? Cozy.Falta : Cozy.Creme, why);
            }
            if (em.HasComponent<Illness>(v))
            {
                Illness ill = em.GetComponentData<Illness>(v);
                State(Colds.Name(ill.Kind), Cozy.Falta, Colds.NeedsTreatment(ill.Kind) ? "De cama, sem trabalhar." : "Anda e trabalha mais devagar.");
            }
            Entity home = Settlements.HomeOf(em, v);
            if (home != Entity.Null && home != Settlements.Village(em)) State("Mora em " + Settlements.Name(em, home), Cozy.Creme, null);
            else if (em.HasComponent<OnJourney>(v)) State("Em viagem", Cozy.Creme, Capital(Travel.Status(em, v)) + ".");
            if (Mayors.MayorId(em) == villager.Id) State("Prefeitura", Cozy.Mel, "Governa a vila, e isso anima um pouco todo mundo.");
            if (villager.Retired) State("Aposentadoria", Cozy.Creme, "Descansa e conversa, e quem segue no mesmo ofício trabalha 5% mais rápido.");
            string title = Deeds.TitleOf(em, v);
            if (title != null) State(title, Cozy.Mel, "O apelido que ganhou na vila.");
            if (em.HasComponent<MealBuff>(v))
            {
                MealBuff buff = em.GetComponentData<MealBuff>(v);
                if (buff.Kind != BuffKind.None && clock < buff.Until) State("Bem alimentado", Cozy.Ganho, Capital(MealBuff.Describe(buff.Kind)) + ".");
            }
            who.Add(states);
            band.Add(who);

            var health = Cozy.Column();
            health.style.width = 208;
            health.style.flexShrink = 0;
            health.style.marginRight = 14;
            var line = Cozy.Row(0);
            line.style.marginBottom = 3;
            Label life = Cozy.Txt("Vida", 15f);
            life.style.flexGrow = 1;
            line.Add(life);
            int most = villager.Stats.MaxHealth;
            line.Add(Cozy.Txt($"{Mathf.RoundToInt(needs.Health * most)} / {most}", 15f));
            health.Add(line);
            health.Add(Cozy.Medida(needs.Health, needs.Health < 0.5f ? Cozy.Falta : Cozy.Hex(0xA8CF6C), 9f));
            Label trade = Cozy.Curto(Cozy.Txt(child ? "Criança" : villager.Profession == Profession.Worker ? Professions.Name(villager.Profession) : $"{Professions.Name(villager.Profession)} · {Capital(Professions.LevelName(villager.Experience))}", 14f, Cozy.CremeSuave));
            trade.style.marginTop = 4;
            health.Add(trade);
            band.Add(health);

            Button follow = Cozy.BotaoGuia("Seguir", () => { CloseWindow(); Focus(self); if (_followed != self) ToggleFollow(self); }, altura: 38f);
            follow.name = "ficha-seguir";
            follow.tooltip = $"A câmera acompanha a pessoa. Atalho: {KeyBindings.Label(GameAction.Follow)}.";
            follow.style.marginRight = 9;
            band.Add(follow);
            Button find = Cozy.BotaoGuia("Ver no mapa", () => { CloseWindow(); Focus(self); }, altura: 38f);
            find.name = "ficha-ver";
            find.style.marginRight = 9;
            band.Add(find);
            band.Add(SheetClose());
            return band;
        }

        Button SheetClose()
        {
            Button close = Cozy.BotaoGuia("", () => CloseWindow(), altura: 38f);
            close.Add(Cozy.Simbolo(Cozy.Sinal.Fechar, Cozy.Creme, 13f));
            close.name = "ficha-fechar";
            close.style.width = 38;
            close.style.paddingLeft = close.style.paddingRight = 0;
            close.style.justifyContent = Justify.Center;
            close.tooltip = "Fechar (Esc)";
            return close;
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

        // ------------------------------------------------------------------ atributos

        static VisualElement SheetAttributes(in VillagerStats stats)
        {
            var column = Cozy.Column();
            for (int main = 0; main < VillagerStats.Count; main++)
            {
                VisualElement box = SheetBox($"{VillagerStats.Name(main)}  {stats[main]}");
                box[0].tooltip = MainTip(stats, main);
                box[0].pickingMode = PickingMode.Position;
                for (int i = 0; i < VillagerStats.AttributeCount; i++)
                {
                    var a = (VillagerStats.Attribute)i;
                    if (VillagerStats.MainOf(a) != main) continue;
                    box.Add(SheetBar(VillagerStats.Name(a), stats.Value(a) / 100f, stats.Value(a).ToString(), SheetBlue, AttributeTip(stats, a)));
                }
                column.Add(box);
            }
            return column;
        }

        // ------------------------------------------------------------------ necessidades, ânimo e aptidão

        VisualElement SheetMood(EntityManager em, Entity v, in Villager villager, in VillagerNeeds needs)
        {
            var column = Cozy.Column();
            VisualElement box = SheetBox("Necessidades");
            void Need(string name, float value, Color color, string tip) =>
                box.Add(SheetBar(name, value, $"{Mathf.RoundToInt(value * 100f)}%", value < 0.25f ? Cozy.Falta : color, tip));
            Need("Saciedade", needs.Food, Cozy.MedidaMel, $"Para para comer abaixo de {Mathf.RoundToInt(VillagerRules.EatBelow(em, v) * 100f)}%.");
            Need("Descanso", needs.Energy, SheetBlue, null);
            Need("Ânimo", needs.Mood, Cozy.Hex(0xA8CF6C), null);
            column.Add(box);

            // O ânimo: o que ajuda, depois o que pesa; o que não couber vai numa linha só.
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
            double clock = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;
            VisualElement mood = SheetBox($"Ânimo · {(sum == 0 ? "0" : Cozy.Signed(sum / 100f))}", "ficha-animo");
            const int room = 5;
            int badLines = Mathf.Min(bad.Count, good.Count == 0 ? room : 3);
            int goodLines = Mathf.Min(good.Count, room - badLines);
            badLines = Mathf.Min(bad.Count, room - goodLines);
            SheetThoughts(mood, good, goodLines, clock, true);
            SheetThoughts(mood, bad, badLines, clock, false);
            if (good.Count + bad.Count == 0) mood.Add(Cozy.Txt("Nada ajuda nem pesa", 15f, Cozy.CremeSuave));
            column.Add(mood);

            // Os ofícios em que os atributos ajudam mais.
            var ranked = new List<Profession>();
            for (int p = 1; p < Professions.Count; p++)
                if (Professions.Selectable((Profession)p) && Deeds.Known(em, (Profession)p)) ranked.Add((Profession)p);
            VillagerStats stats = villager.Stats;
            ranked.Sort((a, b) => stats.Aptitude(b).CompareTo(stats.Aptitude(a)));
            VisualElement suits = SheetBox("Aptidão por ofício");
            for (int i = 0; i < 3 && i < ranked.Count; i++)
                suits.Add(SheetBar(Professions.Name(ranked[i]), stats.Aptitude(ranked[i]) / 100f, Mathf.RoundToInt(stats.Aptitude(ranked[i])).ToString(), SheetBlue, null));
            column.Add(suits);
            return column;
        }

        static void SheetThoughts(VisualElement into, List<Thought> list, int lines, double clock, bool helping)
        {
            int shown = list.Count > lines ? Mathf.Max(0, lines - 1) : list.Count;
            Color color = helping ? Cozy.Ganho : Cozy.Falta;
            void Line(string name, string note, int value, string tip)
            {
                var row = Cozy.Row(0);
                row.style.marginBottom = 0;
                row.style.height = 23;
                row.Add(Cozy.Curto(Cozy.Txt(name, 15f)));
                if (note != null)
                {
                    Label n = Cozy.Txt(note, 13f, Cozy.CremeSuave);
                    n.style.marginLeft = 10;
                    n.style.flexShrink = 0;
                    row.Add(n);
                }
                row.Add(Cozy.Grow());
                row.Add(Cozy.Txt(Cozy.Signed(value / 100f), 15f, color));
                row.tooltip = tip;
                if (tip != null) row.pickingMode = PickingMode.Position;
                into.Add(row);
            }
            for (int i = 0; i < shown; i++)
            {
                float hours = Thoughts.HoursLeft(list[i], clock);
                Line(Thoughts.Name(list[i].Kind), hours <= 0f ? null : hours >= 48f ? $"{Mathf.RoundToInt(hours / 24f)} dias" : $"{Mathf.CeilToInt(hours)} h", list[i].Value, null);
            }
            if (shown >= list.Count || lines <= 0) return;
            int rest = 0;
            var all = new System.Text.StringBuilder();
            for (int i = shown; i < list.Count; i++)
            {
                rest += list[i].Value;
                if (all.Length > 0) all.Append('\n');
                all.Append(Cozy.Signed(list[i].Value / 100f)).Append("  ").Append(Thoughts.Name(list[i].Kind));
            }
            Line($"Mais {list.Count - shown}", null, rest, all.ToString());
        }

        // ------------------------------------------------------------------ ofício, trabalhos e rotina

        VisualElement SheetTrade(EntityManager em, Entity v, in Villager villager)
        {
            var column = Cozy.Column();
            Entity self = v;
            bool child = em.HasComponent<Child>(v);
            if (!child) column.Add(SheetJob(em, v, villager));

            // Os trabalhos que aceita, e a milícia.
            VisualElement work = SheetBox("Trabalhos permitidos", "ficha-trabalhos");
            ColonyRules rules = WorkRules.Rules(em);
            var grid = Cozy.Row(0);
            grid.style.flexWrap = Wrap.Wrap;
            grid.style.marginBottom = 0;
            void Cell(string name, string label, bool on, bool dim, string locked, string tip, System.Action flip)
            {
                var cell = Cozy.Row(0);
                cell.name = name;
                cell.style.width = Length.Percent(50);
                cell.style.height = 27;
                cell.style.marginBottom = 0;
                VisualElement box = locked != null ? Locked(null, 20f) : Cozy.Caixa(on, null, 20f);
                if (dim) box.style.opacity = 0.5f;
                box.style.marginRight = 9;
                cell.Add(box);
                Label l = Cozy.Curto(Cozy.Txt(label, 15f, locked != null || dim ? Cozy.CremeSuave : Cozy.Creme));
                cell.Add(l);
                cell.tooltip = locked ?? tip;
                cell.pickingMode = PickingMode.Position;
                if (locked == null) cell.RegisterCallback<ClickEvent>(_ => { Sounds.Ui("select", 0.3f); if (Em.Exists(self)) flip(); RenderWindow(); _refresh = 0f; });
                grid.Add(cell);
            }
            for (int k = 0; k < WorkRules.Count; k++)
            {
                var kind = (WorkKind)k;
                bool suspended = WorkRules.Suspended(rules, kind);
                Cell("ficha-trabalho-" + kind, WorkRules.Name(kind), WorkRules.Own(villager, kind), suspended, WorkRules.CannotBecause(villager, kind),
                    WorkTip(kind, villager.Profession) + (suspended ? " (suspenso para todos)" : ""), () =>
                    {
                        Villager changed = Em.GetComponentData<Villager>(self);
                        WorkRules.SetOwn(ref changed, kind, !WorkRules.Own(changed, kind));
                        Em.SetComponentData(self, changed);
                    });
            }
            bool marked = Militia.Of(em, v).Marked;
            string cannot = Militia.CannotServe(em, v);
            Cell("ficha-trabalho-Milicia", "Milícia", marked, false, cannot != null && !marked ? Capital(cannot) + "." : null,
                $"Convocado, pega lança (ataque {MilitiaRules.SpearAttack.ToString("0.#", PtBr)}) ou funda (alcance {MilitiaRules.SlingReach:0}) no suporte e para o trabalho.",
                () => { if (!Militia.Mark(Em, self, !Militia.Of(Em, self).Marked, out string why)) Say(why); });
            work.Add(grid);
            if (!child) column.Add(work); // criança não trabalha
            column.Add(SheetRoutine(em, v));
            return column;
        }

        /// <summary>O ofício: a experiência até o próximo nível, trocar, o que usa (com o ganho de verdade),
        /// a oficina e a fila.</summary>
        VisualElement SheetJob(EntityManager em, Entity v, in Villager villager)
        {
            Entity self = v;
            int xp = villager.Experience, next = TradeLevels.Next(xp);
            Button change = Cozy.BotaoGuia("Trocar ofício", () => { _jobGrid = true; _jobPick = Em.Exists(self) ? Em.GetComponentData<Villager>(self).Profession : Profession.Worker; RenderWindow(); }, altura: 32f, tamanho: 15f);
            change.name = "ficha-trocar-oficio";
            VisualElement trade = SheetBox(Professions.Name(villager.Profession), "ficha-oficio", change);
            VisualElement sign = Cozy.ProfessionIcon(villager.Profession, 24f);
            sign.style.marginRight = 8;
            trade[0].Insert(0, sign);
            var top = Cozy.Row(0);
            top.style.marginTop = 3;
            top.style.marginBottom = 0;
            Label points = Cozy.Txt(villager.Profession == Profession.Worker ? "Sem ofício" : next > 0 ? $"{xp} / {next} XP" : $"{xp} XP", 15f);
            points.style.marginRight = 12;
            points.tooltip = next > 0 ? $"Faltam {next - xp} XP para chegar a {TradeLevels.Name(Professions.Level(xp) + 1)}." : "O nível mais alto do ofício.";
            points.pickingMode = PickingMode.Position;
            top.Add(points);
            if (villager.Profession != Profession.Worker)
            {
                VisualElement bar = Cozy.Medida(next > 0 ? xp / (float)next : 1f, Cozy.MedidaMel, 9f);
                bar.style.flexGrow = 1;
                bar.style.flexShrink = 1;
                top.Add(bar);
            }
            trade.Add(top);

            ProfessionRequest request = em.GetComponentData<ProfessionRequest>(v);
            if (request.Pending && request.Wanted != villager.Profession)
            {
                Label going = Cozy.Txt($"Vai ser {Professions.Name(request.Wanted).ToLowerInvariant()}" + (Professions.Tool(request.Wanted, out Item fetch) ? $", busca {ItemCatalog.Name(fetch).ToLowerInvariant()} no estoque" : ""), 14f, Cozy.Ganho, wrap: true);
                going.style.marginTop = 5;
                trade.Add(going);
            }

            void Gear(string name, Item item, string gain, string tip)
            {
                var row = Cozy.Row(0);
                row.name = name;
                row.style.marginBottom = 0;
                row.style.marginTop = 4;
                row.style.height = 24;
                VisualElement icon = Cozy.ItemIcon(item, 24f);
                icon.style.marginRight = 8;
                row.Add(icon);
                Label l = Cozy.Curto(Cozy.Txt(ItemCatalog.Name(item), 15f));
                l.style.flexGrow = 1;
                row.Add(l);
                if (gain != null)
                {
                    Label g = Cozy.Txt(gain, 15f, Cozy.Ganho);
                    g.style.flexShrink = 0;
                    row.Add(g);
                }
                row.tooltip = tip;
                row.pickingMode = PickingMode.Position;
                trade.Add(row);
            }
            void Fact(string name, string label, string value, string tip)
            {
                var row = Cozy.Row(0);
                row.name = name;
                row.style.marginBottom = 0;
                row.style.marginTop = 4;
                row.style.height = 24;
                Label l = Cozy.Txt(label, 15f);
                l.style.flexGrow = 1;
                row.Add(l);
                Label worth = Cozy.Txt(value, 15f, Cozy.CremeSuave);
                worth.style.flexShrink = 0;
                row.Add(worth);
                row.tooltip = tip;
                row.pickingMode = PickingMode.Position;
                trade.Add(row);
            }
            if (villager.Profession is Profession.Guard or Profession.Archer && Professions.Tool(villager.Profession, out Item plainWeapon))
            {
                Professions.BetterWeapon(villager.Profession, int.MaxValue, out Item betterWeapon);
                Equipment armed = em.HasComponent<Equipment>(v) ? em.GetComponentData<Equipment>(v) : default;
                Item blade = Combat.BladeOf(villager.Profession, armed);
                Item inHand = blade != default ? blade : villager.IronSword ? betterWeapon : plainWeapon;
                Gear("ficha-arma", inHand, null, PiecesNote(em, v, inHand).TrimStart('\n'));
                if (villager.Profession == Profession.Archer && armed.ObsidianArrow) Gear("ficha-flecha", Item.ObsidianArrow, $"ataque +{VolcanoRecipes.ArrowAttack:0}", null);
            }
            // A picareta e o machado que leva, com o ganho de verdade (material vezes qualidade).
            if (em.HasComponent<ToolGrade>(v))
            {
                ToolGrade tools = em.GetComponentData<ToolGrade>(v);
                foreach (TaskKind work in new[] { TaskKind.Mine, TaskKind.Chop })
                {
                    Item tool = tools.Best(work == TaskKind.Mine);
                    if (tool == default) continue;
                    string note = PiecesNote(em, v, tool).TrimStart('\n');
                    Gear("tool-" + work, tool, (work == TaskKind.Mine ? "mineração " : "corte ") + Cozy.Change(tools.Speed(work == TaskKind.Mine) * Pieces.ToolFactor(em, v, work)),
                        note.Length > 0 ? note : "De qualidade comum.");
                }
            }

            // BASE-5, 3.15: em quanto tempo sai de um golpe marcado no chão.
            if (Combat.Fighter(em, v))
            {
                int level = VillagerSystem.ReflexLevel(em, v);
                float reflex = VillagerSystem.ReflexOf(em, v);
                string tip = $"Percebe um golpe marcado no chão em {reflex.ToString("0.0", PtBr)} s.";
                if (level < TradeLevels.Master) tip += $" Como {TradeLevels.Name(level + 1)}, em {Hearth.Fighting.DodgeRules.Notices(level + 1).ToString("0.0", PtBr)} s.";
                if (reflex > Hearth.Fighting.DodgeRules.Notices(level) + 0.01f) tip += " Ferido, doente ou exausto, demora mais.";
                Fact("ficha-reflexo", "Reflexo", $"{reflex.ToString("0.0", PtBr)} s", tip);
            }

            // O papel na luta (3.16): o que o jogo escolheu e por quê; um clique fixa outro.
            if (TacticsRules.On && (Combat.Fighter(em, v) || villager.Profession == Profession.Healer))
            {
                FightRole role = VillagerSystem.RoleOf(em, v, out string why), picked = Squads.Picked(em, villager.Id);
                Button set = Cozy.BotaoGuia(Squads.RoleName(role) + (picked != FightRole.None ? " (fixado)" : ""), () =>
                {
                    if (!Em.Exists(self)) return;
                    int id = Em.GetComponentData<Villager>(self).Id;
                    Squads.Pick(Em, id, (FightRole)(((int)Squads.Picked(Em, id) + 1) % 5));
                    RenderWindow();
                }, altura: 28f, tamanho: 14f);
                set.name = "ficha-papel";
                set.tooltip = (picked != FightRole.None ? "Fixado por você." : why) + " Clique para escolher outro papel.";
                var row = Cozy.Row(0);
                row.style.marginTop = 4;
                row.style.marginBottom = 0;
                Label l = Cozy.Txt("Papel na luta", 15f);
                l.style.flexGrow = 1;
                row.Add(l);
                row.Add(set);
                trade.Add(row);
            }

            // As oficinas do ofício: abrir a que há, ou colocar.
            var shops = Cozy.Row(0);
            shops.style.marginBottom = 0;
            shops.style.flexWrap = Wrap.Wrap;
            var stations = new HashSet<PartKind>();
            foreach (RecipeDef r in Recipes.All)
            {
                if (r.Profession != villager.Profession || !stations.Add(r.Station)) continue;
                PartKind kind = r.Station;
                Entity bench = Recipes.StationFor(em, kind, villager.Id);
                bool have = bench != Entity.Null;
                Button shop = Cozy.BotaoGuia((have ? "Abrir " : "Colocar ") + PartCatalog.Name(kind), () =>
                {
                    if (have) { OpenWorkshop(bench); return; }
                    if (ToolController.Instance == null) return;
                    ToolController.Instance.PlaceKind = kind;
                    ToolController.Instance.Orientation = 0;
                    _window.style.display = DisplayStyle.None;
                    _windowKind = "";
                    ToolController.Instance.SetTool(Tool.Place);
                }, altura: 32f, tamanho: 14f);
                shop.style.marginTop = 6;
                shop.style.marginRight = 6;
                shop.style.maxWidth = Length.Percent(100);
                if (have) shop.tooltip = em.GetComponentData<MechanicalPart>(bench).OwnerId > 0 ? "Só esta pessoa usa." : "Livre para qualquer um do ofício.";
                shops.Add(shop);
            }
            if (shops.childCount > 0) trade.Add(shops);

            // A fila, da primeira à última; um clique adianta uma.
            DynamicBuffer<QueuedCraft> queue = em.GetBuffer<QueuedCraft>(v);
            if (queue.Length > 0)
            {
                var row = Cozy.Row(0);
                row.name = "ficha-fila";
                row.style.marginTop = 6;
                row.style.marginBottom = 0;
                row.style.flexWrap = Wrap.Wrap;
                Label q = Cozy.Txt($"Fila · {queue.Length}", 14f, Cozy.CremeSuave);
                q.style.marginRight = 8;
                bool resting = em.GetComponentData<VillagerNeeds>(v).Food < VillagerRules.EatBelow(em, v) || em.GetComponentData<VillagerBody>(v).Sleeping;
                if (resting) q.text += ", em pausa";
                row.Add(q);
                const int most = 8;
                for (int i = 0; i < queue.Length && i < most; i++)
                {
                    int at = i;
                    bool paused = em.Exists(queue[i].Order) && em.GetComponentData<ProductionOrder>(queue[i].Order).Paused;
                    var slot = new VisualElement();
                    slot.style.width = slot.style.height = 28;
                    slot.style.marginRight = 3;
                    slot.style.alignItems = Align.Center;
                    slot.style.justifyContent = Justify.Center;
                    slot.style.backgroundColor = Cozy.PocoFundo;
                    if (paused) slot.style.opacity = 0.5f;
                    VisualElement icon = Cozy.ItemIcon(Recipes.All[queue[i].Recipe].Out, 24f);
                    icon.style.marginRight = 0;
                    slot.Add(icon);
                    slot.tooltip = Recipes.All[queue[i].Recipe].Name + (paused ? ", pausado" : "") + (i > 0 ? ". Clique para adiantar." : "");
                    if (i > 0)
                        slot.RegisterCallback<ClickEvent>(_ =>
                        {
                            if (Em.Exists(self)) ProductionApi.MoveInQueue(Em.GetBuffer<QueuedCraft>(self), at, at - 1);
                            RenderWindow();
                        });
                    row.Add(slot);
                }
                if (queue.Length > most) row.Add(Cozy.Txt($"+{queue.Length - most}", 14f, Cozy.CremeSuave));
                trade.Add(row);
            }
            return trade;
        }

        const string RoutineList = "ficha-rotina-aberta";

        /// <summary>Quando para o trabalho para comer e para dormir: como a vila, ou o limite só dela.</summary>
        VisualElement SheetRoutine(EntityManager em, Entity v)
        {
            Entity self = v;
            VisualElement box = SheetBox("Rotina", "ficha-rotina");
            NeedsPolicy village = NeedsPolicy.Of(em);
            VillagerPolicy mine = em.GetComponentData<VillagerPolicy>(v);
            int open = Kept(RoutineList, -1);
            for (int need = 0; need < 2; need++)
            {
                int n = need;
                float[] choices = need == 0 ? NeedsPolicy.Choices : NeedsPolicy.SleepChoices;
                float own = need == 0 ? mine.EatBelow : mine.SleepBelow, town = need == 0 ? village.EatBelow : village.SleepBelow;
                int chosen = 0;
                string villageName = "";
                for (int c = 0; c < choices.Length; c++)
                {
                    if (own > 0f && Mathf.Abs(own - choices[c]) < 0.001f) chosen = c + 1;
                    if (Mathf.Abs(town - choices[c]) < 0.001f) villageName = PolicyName(c);
                }
                var row = Cozy.Row(0);
                row.style.marginBottom = 0;
                row.style.marginTop = need == 0 ? 0 : 5;
                Label l = Cozy.Txt(need == 0 ? "Come com fome de" : "Dorme com cansaço de", 15f);
                l.style.flexGrow = 1;
                row.Add(l);
                var holder = new VisualElement();
                holder.style.width = 146;
                holder.style.flexShrink = 0;
                Button pick = Cozy.BotaoGuia(chosen == 0 ? "Como a vila" : PolicyName(chosen - 1), () => { Keep(RoutineList, open == n ? -1 : n); RenderWindow(); }, depois: open == n ? Cozy.Sinal.Cima : Cozy.Sinal.Baixo, altura: 32f, tamanho: 15f);
                pick.name = "ficha-rotina-" + (need == 0 ? "comer" : "dormir");
                pick.tooltip = chosen == 0 ? "Agora a vila: " + villageName : null;
                holder.Add(pick);
                if (open == n)
                {
                    ScrollView list = Cozy.ListaEscolha(true, 240f);
                    list.name = "ficha-rotina-lista";
                    list.style.left = StyleKeyword.Auto;
                    list.style.width = 210;
                    for (int c = 0; c <= choices.Length; c++)
                    {
                        int at = c;
                        VisualElement option = Cozy.Opcao(new VisualElement(), c == 0 ? "Como a vila" : PolicyName(c - 1), c == 0 ? villageName : null, c == chosen ? Cozy.Simbolo(Cozy.Sinal.Certo, Cozy.Ganho, 16f) : null, c == chosen, () =>
                        {
                            Keep(RoutineList, -1);
                            SetPolicy(self, n, at == 0 ? 0f : choices[at - 1]);
                            RenderWindow();
                        });
                        option.name = "ficha-rotina-opcao-" + c;
                        list.Add(option);
                    }
                    holder.Add(list);
                }
                row.Add(holder);
                box.Add(row);
            }
            return box;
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

        /// <summary>The name of the house someone's bed stands in, or null (no bed, or a bed outside a house).</summary>
        static string HouseOf(EntityManager em, int villagerId)
        {
            Entity bed = Entity.Null;
            using (var bq = Lookup.Of<BedOwner, MechanicalPart>(em))
            using (var beds = bq.ToEntityArray(Allocator.Temp))
                foreach (Entity b in beds)
                    if (em.GetComponentData<BedOwner>(b).OwnerId == villagerId) { bed = b; break; }
            if (bed == Entity.Null) return null;
            var inside = new List<Entity>();
            using var hq = Lookup.Of<BuildingSpec>(em);
            using var houses = hq.ToEntityArray(Allocator.Temp);
            int3 at = em.GetComponentData<MechanicalPart>(bed).Anchor;
            foreach (Entity h in houses)
            {
                RoomSpec room = em.GetComponentData<BuildingSpec>(h).Room;
                if (!InRoom(room, at)) continue; // as camas só se contam na casa certa
                BedsIn(em, room, inside);
                if (inside.Contains(bed)) return HouseName(em, h, inside);
            }
            return null;
        }

        void SheetFooter(EntityManager em, Entity v, in Villager villager)
        {
            Entity self = v;
            bool child = em.HasComponent<Child>(v);
            Entity bed = Entity.Null;
            using (var bq = Lookup.Of<BedOwner, MechanicalPart>(em))
            using (var beds = bq.ToEntityArray(Allocator.Temp))
                foreach (Entity b in beds)
                    if (em.GetComponentData<BedOwner>(b).OwnerId == villager.Id) { bed = b; break; }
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
            var about = Cozy.Column();
            about.name = "ficha-pe";
            about.style.flexGrow = 1;
            about.style.flexShrink = 1;
            about.style.minWidth = 0;
            Label bedLine = Cozy.Curto(Cozy.Txt(bedText, 15f, bed == Entity.Null ? Cozy.Falta : Cozy.CremeSuave));
            bedLine.tooltip = bed == Entity.Null ? "Dorme no chão até uma cama ficar livre." : "Um quarto bonito aumenta o ânimo.";
            bedLine.pickingMode = PickingMode.Position;
            about.Add(bedLine);
            // Do que gosta, conforme a vila descobre.
            if (em.HasComponent<Tastes>(v))
            {
                Tastes t = em.GetComponentData<Tastes>(v);
                bool knowsFood = (t.Known & Tastes.KnowsFood) != 0;
                Label food = Cozy.Curto(Cozy.Txt("Comida favorita: " + (knowsFood ? ItemCatalog.Name(t.LovesFood).ToLowerInvariant() : "?"), 14f, Cozy.CremeSuave));
                string thing = (t.Known & Tastes.KnowsThing) != 0 ? PartCatalog.Name(t.LovesThing) : "?";
                string dislikes = (t.Known & Tastes.KnowsDislike) != 0 ? ItemCatalog.Name(t.DislikesFood).ToLowerInvariant() : "?";
                food.tooltip = $"Objeto favorito: {thing} (anima num cômodo com ele).\nComida de que não gosta: {dislikes} (sem o bônus da refeição).";
                food.pickingMode = PickingMode.Position;
                about.Add(food);
            }
            Foot(about);
            void Action(VisualElement e)
            {
                e.style.marginLeft = 7;
                e.style.flexShrink = 0;
                Foot(e);
            }
            Button Act(string name, string label, System.Action go, string tip, string blocked = null, bool on = false)
            {
                Button b = Cozy.BotaoGuia(label, () => { go(); RenderWindow(); }, on ? Cozy.BotaoTipo.Escolhido : Cozy.BotaoTipo.Normal, altura: 36f, ligado: blocked == null, tamanho: 15f);
                b.name = name;
                b.tooltip = blocked ?? tip;
                Action(b);
                return b;
            }
            if (em.HasComponent<KnockedOut>(v)) Action(PriorityButton(v, "Priorizar socorro"));
            else
                Act("ficha-ir", "Ir até…", () =>
                {
                    ToolController tools = ToolController.Instance;
                    if (tools == null) return;
                    CloseWindow();
                    tools.DirectedVillager = self;
                    tools.SetTool(Tool.DirectVillager);
                    tools.Message = "Clique no chão para escolher o destino.";
                }, null, VillagerSystem.CanDirect(em, v) ? null : "Não pode receber ordens agora.");
            // EXTRA-2: mudar o caminho do grupo da vila já na estrada.
            if (Travel.InGroup(em, v, out Entity journey, out TravelGroup trip) && trip.Faction == TravelFaction.Village && !trip.Homeward
                && trip.State != TravelState.Planning && em.GetBuffer<TravelStep>(journey).Length > 0)
            {
                int3 tail = em.GetBuffer<TravelStep>(journey)[TravelSystem.TailOf(em, journey)].Cell;
                Action(WayButton("grupo", trip.Destination.ToString(), tail, trip.To, em.HasComponent<TravelCart>(journey), null, group: journey));
            }
            // EXTRA-4: a ficha do grupo com quem viaja, e chamar de volta (com o que se perde na dica).
            if (journey != Entity.Null && trip.Faction == TravelFaction.Village)
            {
                void Trip(string name, string label, bool call, string tip, bool can)
                {
                    Button b = Cozy.BotaoGuia(label, () => { CloseWindow(); AbrirGrupo(journey, chamar: call); }, altura: 36f, ligado: can, tamanho: 15f);
                    b.name = name;
                    b.tooltip = tip;
                    Action(b);
                }
                Trip("ver-grupo", "Ver grupo", false, null, true);
                RecallBlock block = Recalls.Blocked(em, journey);
                if (block is RecallBlock.None or RecallBlock.Returning or RecallBlock.NobodyStanding)
                    Trip("ficha-chamar", "Chamar de volta", true,
                        Capital(block == RecallBlock.None ? Recalls.LossText(Recalls.Loss(em, journey, out float relation), relation) : Recalls.Why(block)), block == RecallBlock.None);
            }
            PetActions(em, self, villager, Action); // EXTRA-3: o mascote, o estado, adotar com o motivo
            if (child) return;
            // A prefeitura: um por vez. No Reinado, com o governante vivo, nem se nomeia outro nem ele deixa o cargo.
            int mayor = Mayors.MayorId(em);
            if (mayor == villager.Id)
                Act("deixar-cargo", "Deixar o cargo", () => { if (Mayors.AppointProblem(Em, 0) == null) Mayors.Appoint(Em, 0); }, null, Mayors.AppointProblem(em, 0));
            else
                Act("nomear-prefeito", mayor == 0 ? "Dar a prefeitura" : "Passar a prefeitura", () =>
                {
                    if (Em.Exists(self) && Mayors.AppointProblem(Em, Em.GetComponentData<Villager>(self).Id) == null) Mayors.Appoint(Em, Em.GetComponentData<Villager>(self).Id);
                }, (Mayors.Suggest(em) == v ? "É quem a vila sugere, pela compaixão e pela força de vontade.\n" : "") + "Anima a vila, e gente nova chega com ânimo médio de 50% em vez de 55%.", Mayors.AppointProblem(em, villager.Id));
            // H2-6: a expedição em grupo: o cartógrafo parte com quem estiver marcado para ir.
            bool onTrip = em.HasComponent<OnJourney>(v) || Journeys.PartyOf(em, villager.Id) != Entity.Null;
            if (villager.Profession == Profession.Cartographer && !onTrip)
            {
                int going = Journeys.Companions(em, v).Count;
                Act("ficha-partir", going > 0 ? $"Partir em expedição (+{going})" : "Partir em expedição", () => { if (!Journeys.Send(Em, self, out string why)) Say(why); },
                    "Vai para a região desconhecida mais próxima. Para escolher outra, abra Cidade › Mapa. Gasta 1 comida por pessoa ao dia, ou metade com um caçador no grupo.");
            }
            else if (villager.Profession != Profession.Cartographer && !onTrip)
            {
                bool companion = em.HasComponent<ExpeditionCompanion>(v);
                Item[] finds = JourneyRules.Finds(villager.Profession, out int min, out int max);
                Act("ficha-companhia", companion ? "Vai na expedição" : "Ir na expedição", () => Journeys.SetCompanion(Em, self, !Em.HasComponent<ExpeditionCompanion>(self)),
                    finds == null ? "Enfrenta os perigos da estrada." : finds.Length == 1 ? $"Traz de {min} a {ItemCatalog.CountName(finds[0], max)}."
                        : $"Traz de {min} a {max} de {string.Join(", ", System.Array.ConvertAll(finds, f => ItemCatalog.Name(f).ToLowerInvariant()))}.", null, companion);
            }
            if (villager.Retired) Act("ficha-voltar", "Voltar a trabalhar", () => SetRetired(self, false), null);
            else if (Retirement.CanRetire(villager))
                Act("ficha-aposentar", "Aposentar", () => SetRetired(self, true), "Deixa de trabalhar. Cada aposentado aumenta em 5% o ritmo de quem continua no mesmo ofício (até +30%).");
        }
    }
}
