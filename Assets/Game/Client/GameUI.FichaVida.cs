using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// The sheet's tabs, the illness strip on top of "Agora", and the "Vida" tab: traits (the
    /// personality, the family's tradition, titles and merits, each with what it gives) and marks;
    /// the family tree (parents, the partner and theirs, children; the dead in grey, the cause in
    /// the tooltip; a click on someone alive opens their sheet) and the friends; what they lived
    /// through, by day, from what the game keeps (the diary's lines about them, the book of the
    /// dead, the children's age).
    /// </summary>
    public partial class GameUI
    {
        readonly float[] _lifeScroll = new float[3];
        Entity _lifeOf;


        // ------------------------------------------------------------------ tabs

        /// <summary>As abas da ficha, e à direita o que a pessoa faz agora e o que leva consigo.</summary>
        VisualElement SheetTabs(EntityManager em, Entity v, string open, bool orders, bool spells)
        {
            var strip = Cozy.Row(0);
            strip.style.marginTop = 10;
            strip.style.marginBottom = 9;
            var keys = new List<string> { SheetNow, SheetLife };
            if (!em.HasComponent<Child>(v)) keys.Add(SheetGear);
            if (spells) keys.Add(SheetSpells);
            if (orders) keys.Add(SheetDeeds);
            foreach (string key in keys)
            {
                string pick = key;
                VisualElement tab = Cozy.Aba(key, null, open == key, () => { s_sheetTab = pick; RenderWindow(); });
                tab.name = "sheet-tab-" + key;
                tab.style.width = 175;
                tab.style.height = 40;
                tab.style.flexGrow = 0;
                tab.style.flexShrink = 0;
                strip.Add(tab);
            }
            strip.Add(Cozy.Grow());
            void Held(Item item, string count, string tip)
            {
                var one = Cozy.Row(0);
                one.style.marginBottom = 0;
                one.style.marginLeft = 12;
                one.style.flexShrink = 0;
                one.Add(Cozy.ItemIcon(item, 26f));
                if (count != null) one.Add(Cozy.Txt(count, 15f));
                one.tooltip = tip;
                one.pickingMode = PickingMode.Position;
                strip.Add(one);
            }
            // Ferido, preso e criança já estão no cabeçalho: aqui, só o que a pessoa faz.
            bool told = em.HasComponent<KnockedOut>(v) || em.HasComponent<Captive>(v);
            bool child = em.HasComponent<Child>(v);
            (string doing, string why, bool bad) = told ? ("", null, false) : child ? (Capital(em.GetComponentData<VillagerStatus>(v).Text.ToString()), null, false) : Doing(em, v, em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds);
            Label now = Cozy.Curto(Cozy.Txt(doing, 15f, bad ? Cozy.Falta : Cozy.CremeSuave));
            now.name = "ficha-fazendo";
            now.tooltip = why;
            now.pickingMode = PickingMode.Position;
            strip.Add(now);
            Carrying carrying = em.GetComponentData<Carrying>(v);
            if (carrying.Count > 0) Held(carrying.Item, carrying.Count.ToString(), $"Carrega {ItemCatalog.CountName(carrying.Item, carrying.Count)}");
            if (em.HasComponent<Lunch>(v) && em.GetComponentData<Lunch>(v).Count > 0) Held(em.GetComponentData<Lunch>(v).Food, null, "Lanche: " + ItemCatalog.Name(em.GetComponentData<Lunch>(v).Food).ToLowerInvariant());
            if (em.HasComponent<HaulGear>(v) && em.GetComponentData<HaulGear>(v).Cart) Held(Item.Wheelbarrow, null, "Com o carrinho de mão: leva mais por viagem");
            return strip;
        }

        // ------------------------------------------------------------------ the illness strip


        /// <summary>In an infirmary bed now (asleep in it).</summary>
        static bool InInfirmary(EntityManager em, Entity v)
        {
            VillagerTask task = em.GetComponentData<VillagerTask>(v);
            return task.Kind == TaskKind.Sleep && task.Entity != Entity.Null && em.Exists(task.Entity) && Colds.IsInfirmary(em, task.Entity);
        }

        static int Pct(float f) => Mathf.RoundToInt(f * 100f);

        /// <summary>H4-3, provisório até o mockup da barra de Calor: o Calor e a faixa (com o que ela
        /// tira do trabalho), o frio do lugar e a roupa com o que ela protege. Só aparece com frio.</summary>
        VisualElement SheetWarmth(EntityManager em, Entity v)
        {
            if (!em.HasComponent<Warmth>(v)) return null;
            Warmth w = em.GetComponentData<Warmth>(v);
            int clothes = Frost.Clothing(em, v);
            if (w.Value >= FrostRules.Full && w.Level <= 0) return null;
            var strip = Cozy.Row(4);
            strip.name = "sheet-warmth";
            strip.style.marginTop = 8;
            strip.style.flexWrap = Wrap.Wrap;
            strip.style.alignItems = Align.Center;
            WarmthBand band = Frost.Band(w.Value);
            string text = $"Calor {Mathf.RoundToInt(w.Value)}";
            if (band != WarmthBand.Fine) text += $" · {Frost.BandName(band)} · trabalho {Cozy.Change(Frost.WorkFactor(w.Value))}";
            if (band == WarmthBand.Hypothermia) text += $" · vida −{Pct(FrostRules.HypothermiaPerHour)}%/h";
            strip.Add(Cozy.Chip(text, band == WarmthBand.Fine ? Cozy.ChipKind.Info : Cozy.ChipKind.Alarm));
            strip.Add(Cozy.Chip($"frio {w.Level} · sente {w.Felt}", Cozy.ChipKind.Info));
            Equipment gear = em.HasComponent<Equipment>(v) ? em.GetComponentData<Equipment>(v) : default;
            string worn = gear.Coat ? $"casaco de pele (frio −{FrostRules.CoatLevels}; sem armadura)" : gear.Vest ? $"colete (frio −{FrostRules.VestLevels})" : "sem roupa de frio";
            strip.Add(Cozy.Chip(worn, clothes > 0 ? Cozy.ChipKind.Good : Cozy.ChipKind.Alarm));
            return strip;
        }

        /// <summary>H4-3, provisório até haver tela do maciço: a ordem "Deixar oferenda" (com o que
        /// custa e o que dá), só depois de alguém ter visto o troll, e o tempo que ainda vale.</summary>
        VisualElement SheetOffering(EntityManager em, Entity v)
        {
            MassifState s = Massif.State(em);
            if (!s.TrollFound || s.TrollDead) return null;
            WorldTime time = em.GetComponentData<WorldTime>(Colony.Ensure(em));
            var strip = Cozy.Row(4);
            strip.name = "sheet-offering";
            strip.style.marginTop = 8;
            strip.style.alignItems = Align.Center;
            if (Massif.OfferingHolds(s, time.Seconds))
            {
                float days = (float)((s.OfferingUntil - time.Seconds) / WorldTime.DayLength);
                strip.Add(Cozy.Chip($"Troll alimentado · {days.ToString("0.#", PtBr)} dias", Cozy.ChipKind.Good));
            }
            Button give = Cozy.Btn($"Deixar oferenda ({MassifCreatureRules.OfferingFood} de comida → {MassifCreatureRules.OfferingDays:0} dias de passagem)", () =>
            {
                if (!Massif.OrderOffering(Em, v, out string why)) ColonyLog.Post(Em, $"Oferenda recusada: {why}.", MessageKind.Work, null, v);
                RenderWindow();
            }, Cozy.BtnKind.Secondary, small: true);
            strip.Add(give);
            return strip;
        }

        /// <summary>H4-2, provisório até o mockup da ficha: o efeito de poção com o tempo que resta, a
        /// ressaca, a dose levada e "Dar poção" (uma por poção no estoque, com o que ela dá).</summary>
        VisualElement SheetPotions(EntityManager em, Entity v)
        {
            WorldTime time = em.GetComponentData<WorldTime>(Colony.Ensure(em));
            ColonyStock stock = Colony.Stock(em);
            bool any = em.HasComponent<PotionEffect>(v) || Alchemy.InHangover(em, v, time.Seconds) || em.HasComponent<CarriedPotion>(v);
            foreach (Potion p in Alchemy.All) any |= Alchemy.Drinkable(p) && stock.Get(Alchemy.ItemOf(p)) > 0;
            if (!any) return null;
            var strip = Cozy.Row(4);
            strip.name = "sheet-potions";
            strip.style.marginTop = 8;
            strip.style.flexWrap = Wrap.Wrap;
            strip.style.alignItems = Align.Center;
            if (em.HasComponent<PotionEffect>(v))
            {
                PotionEffect e = em.GetComponentData<PotionEffect>(v);
                float hours = Mathf.Max(0f, (float)((e.Until - time.Seconds) / WorldTime.DayLength * 24.0));
                strip.Add(Cozy.Chip($"{Alchemy.Name(e.Kind)} · {hours.ToString("0.#", PtBr)} h", Cozy.ChipKind.Good));
            }
            if (Alchemy.InHangover(em, v, time.Seconds))
                strip.Add(Cozy.Chip($"Ressaca · trabalho {Cozy.Change(AlchemyRules.HangoverWork)}", Cozy.ChipKind.Alarm));
            if (em.HasComponent<CarriedPotion>(v))
            {
                CarriedPotion c = em.GetComponentData<CarriedPotion>(v);
                strip.Add(Cozy.Chip($"leva {ItemCatalog.CountName(Alchemy.ItemOf(c.Kind), c.Count)}", Cozy.ChipKind.Info));
            }
            foreach (Potion p in Alchemy.All)
            {
                if (!Alchemy.Drinkable(p) || stock.Get(Alchemy.ItemOf(p)) <= 0) continue;
                Potion which = p;
                Button give = Cozy.Btn($"Dar {Alchemy.Name(p).ToLowerInvariant()}", () =>
                {
                    if (!Alchemy.Order(Em, v, which, out string why)) ColonyLog.Post(Em, $"{Alchemy.Name(which)} recusada: {why}.", MessageKind.Work, null, v);
                    RenderWindow();
                }, Cozy.BtnKind.Secondary, small: true);
                give.tooltip = Alchemy.Effect(p);
                strip.Add(give);
            }
            return strip;
        }

        /// <summary>A faixa da doença: a febre (ou a podridão) com o dia, as doses dadas e as que faltam,
        /// o que custa um dia sem tratamento e quem leva o chá hoje; o resfriado com quando passa, o que
        /// atrasa e se pode virar febre.</summary>
        VisualElement SheetIllness(EntityManager em, Entity v, in Illness ill)
        {
            bool fever = Colds.NeedsTreatment(ill.Kind); // febre ou podridão: de cama, sem prazo
            var strip = Cozy.Row(0);
            strip.name = "sheet-illness";
            strip.style.minHeight = 40;
            strip.style.marginBottom = 9;
            strip.style.paddingLeft = strip.style.paddingRight = 13;
            strip.style.paddingTop = strip.style.paddingBottom = 4;
            strip.style.flexWrap = Wrap.Wrap;
            strip.style.backgroundColor = Cozy.Hex(0x49251E);
            Cozy.Border(strip, Cozy.Hex(0xAC583C), 2f);
            void Piece(VisualElement e, float gap)
            {
                e.style.marginRight = gap;
                strip.Add(e);
            }
            WorldTime time = em.GetComponentData<WorldTime>(Colony.Ensure(em));
            Villager villager = em.GetComponentData<Villager>(v);
            if (fever)
            {
                Piece(Cozy.Txt(Colds.Name(ill.Kind) + (ill.StartedDay > 0 ? $" · dia {time.Day - ill.StartedDay + 1}" : ""), 16f, Cozy.Falta), 12);
                bool infirmary = InInfirmary(em, v);
                int need = infirmary ? IllnessRules.TreatmentsToCureInInfirmary : IllnessRules.TreatmentsToCure;
                var doses = Cozy.Row(0);
                doses.name = "ficha-doses";
                doses.style.marginBottom = 0;
                for (int i = 0; i < need; i++) doses.Add(Dose(ill.HalfTreatments - 2 * i));
                doses.tooltip = "O tratamento de quem não é curandeiro vale meia dose." + (ill.Kind == IllnessKind.Rot ? " Um antídoto cura na hora." : "");
                doses.pickingMode = PickingMode.Position;
                Piece(doses, 12);
                int left = Colds.TreatmentsLeft(ill, infirmary);
                Piece(Cozy.Txt((left == 1 ? "Falta 1 dose" : $"Faltam {left} doses") + (infirmary ? ", na enfermaria" : $" ({Colds.TreatmentsLeft(ill, true)} na enfermaria)"), 15f), 18);
                Piece(Cozy.Txt($"−{Pct(Colds.LossPerDay(ill.Kind))}% de vida por dia sem dose", 15f, Cozy.Falta), 18);
                strip.Add(Cozy.Grow());
                strip.Add(WhoTreats(em, v, ill, time.Day));
            }
            else
            {
                float days = Mathf.Max(0f, (float)((ill.Until - time.Seconds) / WorldTime.DayLength));
                Piece(Cozy.Txt($"{Colds.Name(ill.Kind)} · passa em {days.ToString("0.#", PtBr)} {(days > 0f && days <= 1f ? "dia" : "dias")}", 16f, Cozy.Falta), 18);
                Piece(Cozy.Txt($"Trabalho {Cozy.Change(Colds.WorkFactor)} · passo {Cozy.Change(Colds.WalkFactor)}", 15f), 18);
                strip.Add(Cozy.Grow());
                bool safe = ill.SleptInBed || ill.HadTea || Marks.Has(villager, VillagerMark.Cured);
                strip.Add(safe
                    ? Cozy.Txt(ill.HadTea ? "Tomou chá: não vira febre" : ill.SleptInBed ? "Dormiu em cama: não vira febre" : "Já teve febre: não vira outra", 15f, Cozy.Ganho)
                    : Cozy.Txt($"Sem cama nem chá: {Pct(IllnessRules.FeverChance)}% de virar febre", 15f, Cozy.Falta));
            }
            return strip;
        }

        /// <summary>Uma dose: cheia, meia ou por dar.</summary>
        static VisualElement Dose(int halves)
        {
            var e = new VisualElement { pickingMode = PickingMode.Ignore };
            e.style.width = e.style.height = 14;
            e.style.marginRight = 5;
            Cozy.Border(e, Cozy.Creme, 2f);
            var fill = new VisualElement { pickingMode = PickingMode.Ignore };
            fill.style.width = Length.Percent(halves >= 2 ? 100 : halves == 1 ? 50 : 0);
            fill.style.height = Length.Percent(100);
            fill.style.backgroundColor = Cozy.Creme;
            e.Add(fill);
            return e;
        }

        /// <summary>Quem trata hoje: já feito, alguém a caminho com o chá, o curandeiro, ou ninguém.</summary>
        static VisualElement WhoTreats(EntityManager em, Entity v, in Illness ill, int today)
        {
            if (ill.TreatedDay == today) return Cozy.Txt("A dose de hoje já foi dada", 15f, Cozy.Ganho);
            Entity carer = Entity.Null, healer = Entity.Null;
            using (var q = Lookup.Of<Villager, VillagerTask>(em))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity o in all)
                {
                    if (o == v) continue;
                    VillagerTask task = em.GetComponentData<VillagerTask>(o);
                    if (task.Kind == TaskKind.TreatPatient && task.Entity == v) carer = o;
                    Villager who = em.GetComponentData<Villager>(o);
                    if (healer == Entity.Null && who.Profession == Profession.Healer && !who.IsTrader && !Colds.HasFever(em, o) && !em.HasComponent<Child>(o)) healer = o;
                }
            if (carer != Entity.Null) return Cozy.Txt($"{em.GetComponentData<Villager>(carer).Name} já vem com o chá", 15f, Cozy.Ganho);
            int tea = Colony.Stock(em).Get(Item.HerbalTea);
            if (tea == 0) return Cozy.Txt("Sem chá no estoque", 15f, Cozy.Falta);
            string stock = tea == 1 ? "1 chá" : $"{tea} chás";
            return healer != Entity.Null
                ? Cozy.Txt($"{em.GetComponentData<Villager>(healer).Name} trata · {stock}", 15f)
                : Cozy.Txt($"Sem curandeiro, meia dose · {stock}", 15f, Cozy.Falta);
        }

        // ------------------------------------------------------------------ the life tab

        VisualElement SheetLifeTab(EntityManager em, Entity v, in Villager villager)
        {
            if (_lifeOf != v)
            {
                _lifeOf = v;
                System.Array.Clear(_lifeScroll, 0, _lifeScroll.Length);
            }
            Dictionary<int, Entity> byId = Lives.ById(em);
            var columns = Cozy.Row(0);
            columns.name = "sheet-life";
            columns.style.alignItems = Align.FlexStart;
            columns.style.marginBottom = -14;
            VisualElement left = LifeColumn(0, 1f);
            left.Add(LifeTraits(villager));
            left.Add(LifeMarks(villager));
            columns.Add(left);
            VisualElement middle = LifeColumn(1, 1.15f);
            middle.style.marginLeft = middle.style.marginRight = 14;
            middle.Add(LifeFamily(em, v, villager, byId));
            middle.Add(LifeFriends(em, v, byId));
            columns.Add(middle);
            VisualElement right = LifeColumn(2, 1f);
            right.Add(LifeStory(em, v, villager, byId));
            columns.Add(right);
            return columns;
        }

        /// <summary>Uma coluna da aba Vida: da altura da janela, rola sozinha se passar disso (o lugar fica
        /// guardado enquanto a janela se refaz).</summary>
        VisualElement LifeColumn(int index, float share)
        {
            var view = new ScrollView(ScrollViewMode.Vertical);
            view.name = "vida-coluna-" + index;
            view.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            Cozy.StyleScroll(view);
            view.style.height = SheetHeight();
            view.style.flexGrow = share;
            view.style.flexShrink = 1;
            view.style.flexBasis = 0;
            view.style.minWidth = 0;
            float keep = _lifeScroll[index];
            view.verticalScroller.valueChanged += value => _lifeScroll[index] = value;
            view.schedule.Execute(() => view.scrollOffset = new Vector2(0f, keep));
            return view;
        }

        /// <summary>Um traço ou uma marca: o ícone, o nome e, embaixo, o que dá.</summary>
        static VisualElement TraitLine(string icon, Color tint, string name, string effect, string kind = null)
        {
            var row = Cozy.Row(0);
            row.style.marginBottom = 0;
            row.style.paddingTop = row.style.paddingBottom = 4;
            VisualElement i = Cozy.Icon(icon, tint, 30f);
            i.style.marginRight = 11;
            i.style.flexShrink = 0;
            row.Add(i);
            var words = Cozy.Column();
            words.style.flexGrow = 1;
            words.style.flexShrink = 1;
            words.style.flexBasis = 0;
            words.Add(Cozy.Txt(name, 16f, Cozy.Creme, wrap: true));
            words.Add(Cozy.Txt(effect, 14f, Cozy.CremeSuave, wrap: true));
            row.Add(words);
            row.tooltip = kind;
            if (kind != null) row.pickingMode = PickingMode.Position;
            return row;
        }

        /// <summary>Um efeito como a lista o escreve: maiúscula no começo, sem ponto no fim.</summary>
        static string EffectText(string effect) => string.IsNullOrEmpty(effect) ? "" : Capital(effect.TrimEnd('.', ' '));

        static VisualElement LifeTraits(in Villager villager)
        {
            VisualElement box = SheetBox("Traços", "vida-tracos");
            void Line(string icon, string name, string kind, string effect) => box.Add(TraitLine(icon, Cozy.Ganho, name, EffectText(effect), kind));
            Line(TraitIcon(villager.Trait), Traits.Name(villager.Trait), "Personalidade", Traits.Description(villager.Trait));
            if (villager.Lineage != FamilyTrait.None)
                Line(LineageIcon(villager.Lineage), VillagerTraits.Name(villager.Lineage) + (villager.StrongLineage ? ", forte" : ""), "Tradição da família", VillagerTraits.Effect(villager));
            foreach (Deeds.Title t in Deeds.TitlesOf(villager)) Line(TitleIcon(t.Kind), t.Name, "Título", t.Effect);
            foreach (VillagerMerit merit in VillagerTraits.Merits)
                if ((villager.Merit & merit) != 0) Line(MeritIcon(merit), VillagerTraits.Name(merit), "Mérito", VillagerTraits.Effect(merit));
            return box;
        }

        static VisualElement LifeMarks(in Villager villager)
        {
            List<VillagerMark> marks = Marks.Of(villager);
            VisualElement box = SheetBox($"Marcas · {marks.Count} de {MarkRules.Most}", "vida-marcas");
            foreach (VillagerMark mark in marks) box.Add(TraitLine(LifeMarkIcon(mark), Cozy.Mel, Marks.Name(mark), EffectText(Marks.Effect(mark))));
            int free = MarkRules.Most - marks.Count;
            if (free > 0) box.Add(Cozy.Txt(free == 1 ? "1 livre" : $"{free} livres", 15f, Cozy.CremeSuave));
            return box;
        }

        // ------------------------------------------------------------------ family and friends

        /// <summary>Someone of the family: alive (their entity), or in the book of the dead.</summary>
        struct Kin
        {
            public int Id;
            public string Name;
            public uint Look;
            public Profession Profession;
            public Entity Alive;
            public bool Dead;
            public int Day;
            public string Cause;
        }

        static bool Resolve(EntityManager em, int id, Dictionary<int, Entity> byId, out Kin kin)
        {
            kin = default;
            if (id == 0) return false;
            if (byId.TryGetValue(id, out Entity e))
            {
                Villager who = em.GetComponentData<Villager>(e);
                kin = new Kin { Id = id, Name = who.Name.ToString(), Look = who.VisualLook, Profession = who.Profession, Alive = e };
                return true;
            }
            if (VillageRecord.TryGet(em, id, out RecordEntry r))
            {
                kin = new Kin { Id = id, Name = r.Name.ToString(), Look = r.Face, Profession = r.Profession, Dead = true, Day = r.Day, Cause = r.Cause.ToString() };
                return true;
            }
            return false;
        }

        /// <summary>The parents of someone alive or dead (ids).</summary>
        static (int, int) ParentsOf(EntityManager em, in Kin kin)
        {
            if (kin.Alive != Entity.Null)
            {
                VillagerLife life = Lives.Life(em, kin.Alive);
                return (life.ParentA, life.ParentB);
            }
            return VillageRecord.ParentsOf(em, kin.Id);
        }

        /// <summary>Alguém na árvore ou entre os amigos: o rosto (cinza se já morreu) e o nome; um clique em
        /// quem vive abre a ficha.</summary>
        VisualElement Person(in Kin kin, string caption, bool self = false, string relation = null)
        {
            var person = Cozy.Column();
            person.name = "parente-" + kin.Id;
            person.style.width = 82;
            person.style.alignItems = Align.Center;
            person.style.flexShrink = 0;
            VisualElement face = Portraits.Element(kin.Look, kin.Profession, 42f);
            if (kin.Dead)
            {
                face.style.backgroundColor = new Color(0.45f, 0.43f, 0.41f);
                if (face.childCount > 0) face[0].style.unityBackgroundImageTintColor = new Color(0.62f, 0.62f, 0.62f);
                face.style.opacity = 0.6f;
            }
            if (self) Cozy.Border(face, Cozy.Mel, 2f);
            person.Add(face);
            Label name = Cozy.Curto(Cozy.Txt(kin.Name, 14f, kin.Dead ? Cozy.CremeSuave : self ? Cozy.Mel : Cozy.Creme));
            name.style.maxWidth = 82;
            name.style.unityTextAlign = TextAnchor.MiddleCenter;
            person.Add(name);
            if (!string.IsNullOrEmpty(caption))
            {
                Label c = Cozy.Txt(caption, 13f, Cozy.CremeSuave);
                c.style.unityTextAlign = TextAnchor.MiddleCenter;
                person.Add(c);
            }
            string about = relation != null ? $"{kin.Name}, {relation}. " : "";
            if (kin.Dead) person.tooltip = about + $"Morreu no dia {kin.Day}" + (string.IsNullOrEmpty(kin.Cause) ? "" : ", " + kin.Cause) + ".";
            else if (!self) person.tooltip = about.Length > 0 ? about.TrimEnd() : null;
            person.pickingMode = PickingMode.Position;
            if (kin.Dead || self || kin.Alive == Entity.Null) return person;
            Entity target = kin.Alive;
            person.RegisterCallback<PointerEnterEvent>(_ => face.style.borderBottomColor = face.style.borderTopColor = face.style.borderLeftColor = face.style.borderRightColor = Cozy.Mel);
            person.RegisterCallback<PointerLeaveEvent>(_ => face.style.borderBottomColor = face.style.borderTopColor = face.style.borderLeftColor = face.style.borderRightColor = Cozy.Moldura);
            person.RegisterCallback<ClickEvent>(_ =>
            {
                if (!Em.Exists(target)) return;
                Sounds.Ui("select", 0.3f);
                OpenSheet(target);
            });
            return person;
        }

        static VisualElement FamilyRow()
        {
            var row = Cozy.Row(0);
            row.style.marginBottom = 0;
            row.style.alignItems = Align.FlexStart;
            row.style.justifyContent = Justify.Center;
            row.style.flexWrap = Wrap.Wrap;
            return row;
        }

        /// <summary>A linha da árvore entre uma geração e a de baixo: das pontas ao meio (ou só um traço, de um para um).</summary>
        static VisualElement FamilyLink(float width)
        {
            var link = new VisualElement { pickingMode = PickingMode.Ignore };
            link.style.width = Mathf.Max(2f, width);
            link.style.height = 14;
            link.style.marginTop = 2;
            link.style.marginBottom = 3;
            void Bar(float x, float y, float w, float h)
            {
                var b = new VisualElement { pickingMode = PickingMode.Ignore };
                b.style.position = Position.Absolute;
                b.style.left = x;
                b.style.top = y;
                b.style.width = w;
                b.style.height = h;
                b.style.backgroundColor = Cozy.Hex(0xB98E54);
                link.Add(b);
            }
            if (width <= 2f) { Bar(0f, 0f, 2f, 14f); return link; }
            Bar(0f, 0f, 2f, 7f);
            Bar(width - 2f, 0f, 2f, 7f);
            Bar(0f, 5f, width, 2f);
            Bar(width * 0.5f - 1f, 5f, 2f, 9f);
            return link;
        }

        VisualElement LifeFamily(EntityManager em, Entity v, in Villager villager, Dictionary<int, Entity> byId)
        {
            string surname = Lives.Surname(em, v);
            VisualElement tree = SheetBox(surname.Length > 0 ? "Família " + surname : "Família", "sheet-family");
            var body = Cozy.Column();
            body.style.alignItems = Align.Center;
            tree.Add(body);

            Resolve(em, villager.Id, byId, out Kin me);
            int partnerId = em.HasComponent<Family>(v) ? em.GetComponentData<Family>(v).PartnerId : 0;
            bool hasPartner = Resolve(em, partnerId, byId, out Kin partner);

            // Cada um com os pais em cima.
            VisualElement Branch(in Kin who, bool self, string relation)
            {
                var branch = Cozy.Column();
                branch.style.width = 172;
                branch.style.alignItems = Align.Center;
                branch.style.justifyContent = Justify.FlexEnd;
                var parents = FamilyRow();
                var (a, b) = ParentsOf(em, who);
                foreach (int id in new[] { a, b })
                    if (Resolve(em, id, byId, out Kin p)) parents.Add(Person(p, null, relation: self ? "pai ou mãe" : "sogro ou sogra"));
                if (parents.childCount > 0)
                {
                    branch.Add(parents);
                    branch.Add(FamilyLink(parents.childCount > 1 ? 82f : 2f));
                }
                branch.Add(Person(who, null, self, relation));
                return branch;
            }
            var couple = Cozy.Row(0);
            couple.style.marginBottom = 0;
            couple.style.alignItems = Align.FlexEnd;
            couple.Add(Branch(me, true, null));
            if (hasPartner) couple.Add(Branch(partner, false, "par"));
            body.Add(couple);

            // Os filhos: os que vivem (a idade de quem ainda é criança), depois os do livro.
            var children = FamilyRow();
            foreach (var pair in byId)
            {
                if (pair.Key == villager.Id || !em.HasComponent<VillagerLife>(pair.Value)) continue;
                VillagerLife l = em.GetComponentData<VillagerLife>(pair.Value);
                if (l.ParentA != villager.Id && l.ParentB != villager.Id) continue;
                Resolve(em, pair.Key, byId, out Kin c);
                string age = null;
                if (em.HasComponent<Child>(pair.Value))
                {
                    int days = Mathf.FloorToInt(em.GetComponentData<Child>(pair.Value).AgeDays);
                    age = days == 1 ? "1 dia" : $"{days} dias";
                }
                children.Add(Person(c, age, relation: "filho ou filha"));
            }
            foreach (RecordEntry r in RecordOf(em))
                if ((r.ParentA == villager.Id || r.ParentB == villager.Id) && Resolve(em, r.Id, byId, out Kin c))
                    children.Add(Person(c, null, relation: "filho ou filha"));
            if (children.childCount > 0)
            {
                body.Add(FamilyLink(hasPartner ? 172f : 2f));
                body.Add(children);
            }
            // EXTRA-10: as alianças que usa.
            FamilyRings rings = Rings.Of(em, v);
            if (hasPartner || rings.Kept > 0)
            {
                string worn = !hasPartner ? "" : rings.Wedding > 0 ? $"Usa aliança, ânimo {Cozy.Signed(RingRules.Mood / 100f)}" : "Sem aliança: pede 1 joia de ouro";
                if (rings.Kept > 0) worn += (worn.Length > 0 ? " · " : "") + (rings.Kept == 1 ? "guarda 1 aliança da família" : $"guarda {rings.Kept} alianças da família");
                Label ring = Cozy.Txt(Capital(worn), 14f, Cozy.CremeSuave, wrap: true);
                ring.name = "sheet-rings";
                ring.style.unityTextAlign = TextAnchor.MiddleCenter;
                ring.style.marginTop = 5;
                body.Add(ring);
            }
            return tree;
        }

        /// <summary>The book of the dead, copied (the buffer may move while it is read).</summary>
        static List<RecordEntry> RecordOf(EntityManager em)
        {
            var list = new List<RecordEntry>();
            Entity colony = Colony.Ensure(em);
            if (em.HasBuffer<RecordEntry>(colony))
                foreach (RecordEntry r in em.GetBuffer<RecordEntry>(colony)) list.Add(r);
            return list;
        }

        VisualElement LifeFriends(EntityManager em, Entity v, Dictionary<int, Entity> byId)
        {
            List<int> friends = Bonds.Friends(em, v, byId);
            VisualElement box = SheetBox($"Amigos · {friends.Count} de {BondRules.MostFriends}", "sheet-friends");
            box[0].tooltip = $"Por perto, ânimo {Cozy.Signed(BondRules.FriendNearby / 100f)} cada (até {Cozy.Signed(BondRules.MostFriendNearby / 100f)}).\nLutando a até {BondRules.Reach:0} blocos de um, Coragem +{BondRules.FriendCourage}.";
            box[0].pickingMode = PickingMode.Position;
            if (friends.Count == 0) { box.Add(Cozy.Txt("Nenhum ainda", 15f, Cozy.CremeSuave)); return box; }
            var row = FamilyRow();
            foreach (int id in friends)
                if (Resolve(em, id, byId, out Kin f)) row.Add(Person(f, $"Laço {Bonds.Of(em, v, id)}"));
            box.Add(row);
            return box;
        }

        // ------------------------------------------------------------------ what they lived through

        /// <summary>
        /// What they lived through, newest first. The game keeps no story per villager: this is
        /// what can be known — the diary's lines about them still in it (the last 40 of the
        /// village: titles, marks, the fever, a pairing, a child, a journey), the deaths of their
        /// family from the book, and the day each child still a child was born.
        /// </summary>
        VisualElement LifeStory(EntityManager em, Entity v, in Villager villager, Dictionary<int, Entity> byId)
        {
            var events = new List<(int Day, double Time, string Text)>();
            string name = villager.Name.ToString();
            int me = villager.Id;

            // The family: parents, partner, children (alive or not).
            var kin = new List<(int Id, string Relation)>();
            VillagerLife life = Lives.Life(em, v);
            if (life.ParentA != 0) kin.Add((life.ParentA, "pai ou mãe"));
            if (life.ParentB != 0) kin.Add((life.ParentB, "pai ou mãe"));
            if (em.HasComponent<Family>(v)) kin.Add((em.GetComponentData<Family>(v).PartnerId, "par"));
            foreach (var pair in byId)
                if (em.HasComponent<VillagerLife>(pair.Value))
                {
                    VillagerLife l = em.GetComponentData<VillagerLife>(pair.Value);
                    if (pair.Key != me && (l.ParentA == me || l.ParentB == me)) kin.Add((pair.Key, "filho ou filha"));
                }
            List<RecordEntry> book = RecordOf(em);
            foreach (RecordEntry r in book)
                if (r.ParentA == me || r.ParentB == me) kin.Add((r.Id, "filho ou filha"));

            // The diary: lines about them, and lines about their family that name them.
            using (var q = Lookup.Of<ColonyMessage>(em))
                if (!q.IsEmpty)
                    foreach (ColonyMessage m in em.GetBuffer<ColonyMessage>(q.GetSingletonEntity()))
                    {
                        if (m.Who == 0) continue;
                        string text = m.Text.ToString();
                        bool about = m.Who == me || kin.Exists(k => k.Id == m.Who) && text.Contains(name);
                        if (!about) continue;
                        events.Add(((int)(m.Time / WorldTime.DayLength) + 1, m.Time, AboutThem(text, name)));
                    }
            // Deaths in the family, from the book.
            foreach (var k in kin)
                foreach (RecordEntry r in book)
                    if (r.Id == k.Id)
                    {
                        string cause = r.Cause.ToString();
                        events.Add((r.Day, r.Day * (double)WorldTime.DayLength - 1, $"Morreu {r.Name} ({k.Relation})" + (cause.Length > 0 ? ": " + cause : "")));
                    }
            // Children still children: the day they came (unless the diary has it).
            int today = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Day;
            foreach (var k in kin)
            {
                if (!byId.TryGetValue(k.Id, out Entity c) || !em.HasComponent<Child>(c) || k.Relation != "filho ou filha") continue;
                int day = today - Mathf.FloorToInt(em.GetComponentData<Child>(c).AgeDays);
                string childName = em.GetComponentData<Villager>(c).Name.ToString();
                if (events.Exists(e => e.Day == day && e.Text.Contains(childName))) continue;
                events.Add((day, day * (double)WorldTime.DayLength - 2, "Nasceu " + childName));
            }
            events.RemoveAll(e => e.Day < 1); // antes de a vila existir
            events.Sort((a, b) => b.Time.CompareTo(a.Time));

            VisualElement list = SheetBox("O que viveu", "sheet-story");
            if (events.Count == 0) list.Add(Cozy.Txt("Nada ainda", 15f, Cozy.CremeSuave));
            for (int i = 0; i < events.Count; i++)
            {
                var row = Cozy.Row(0);
                row.style.marginBottom = 0;
                row.style.minHeight = 36;
                row.style.paddingTop = row.style.paddingBottom = 5;
                if (i < events.Count - 1)
                {
                    row.style.borderBottomWidth = 1;
                    row.style.borderBottomColor = Cozy.Linha;
                }
                Label day = Cozy.Txt($"Dia {events[i].Day}", 14f, Cozy.CremeSuave);
                day.style.width = 58;
                day.style.flexShrink = 0;
                row.Add(day);
                Label text = Cozy.Txt(events[i].Text.TrimEnd('.'), 15f, Cozy.Creme, wrap: true);
                text.style.flexGrow = 1;
                text.style.flexShrink = 1;
                text.style.flexBasis = 0;
                row.Add(text);
                list.Add(row);
            }
            return list;
        }

        /// <summary>A diary line about someone, without their name in front ("Laura agora é
        /// Viajado." becomes "Agora é Viajado."); lines that start with two names stay whole.</summary>
        static string AboutThem(string text, string name)
        {
            if (!text.StartsWith(name + " ")) return text;
            string rest = text.Substring(name.Length + 1);
            if (rest.StartsWith("e ") || rest.Length == 0 || !char.IsLower(rest[0])) return text;
            return Capital(rest);
        }

        // ------------------------------------------------------------------ icons

        static string TraitIcon(Trait t) => t switch
        {
            Trait.Diligent => "icons/hammer",
            Trait.Hearty or Trait.Glutton => "icons/apple",
            Trait.Sleepyhead => "icons/lua",
            Trait.Cheerful => "icons/mood_4",
            Trait.Nimble => "icons/bussola",
            Trait.GreenThumb => "icons/planta",
            Trait.Loner => "icons/person",
            Trait.EarlyRiser => "icons/sol",
            Trait.Artist => "icons/pincel",
            Trait.Timid => "icons/campfire",
            _ => "icons/folha",
        };

        static string LineageIcon(FamilyTrait t) => t switch
        {
            FamilyTrait.Workshop => "icons/hammer",
            FamilyTrait.Garden => "icons/farm",
            FamilyTrait.Hearth => "icons/forno",
            FamilyTrait.Trail => "icons/estrada",
            _ => "icons/house",
        };

        static string TitleIcon(DeedKind kind) => kind switch
        {
            DeedKind.Felled => "marcas/lenhador",
            DeedKind.Mined => "marcas/toupeira",
            DeedKind.Built => "marcas/construtor",
            DeedKind.Crafted => "marcas/artesao",
            DeedKind.Harvested => "marcas/maoverde",
            DeedKind.Foraged => "marcas/catador",
            DeedKind.Fished => "marcas/pescador",
            DeedKind.Beaten => "marcas/orcs",
            DeedKind.Treated => "marcas/anjo",
            _ => "icons/award",
        };

        static string MeritIcon(VillagerMerit merit) => merit switch
        {
            VillagerMerit.Builder => "icons/bloco",
            VillagerMerit.Artisan => "icons/hammer",
            VillagerMerit.Grower => "icons/planta",
            VillagerMerit.Trailblazer => "icons/bussola",
            VillagerMerit.Rescuer => "icons/heart",
            _ => "icons/estrela",
        };

        static string LifeMarkIcon(VillagerMark mark) => mark switch
        {
            VillagerMark.Veteran => "marcas/veterano",
            VillagerMark.Scar => "marcas/cicatriz",
            VillagerMark.Freed => "marcas/liberto",
            VillagerMark.Mourner => "marcas/enlutado",
            VillagerMark.Cured => "marcas/curado",
            VillagerMark.HungerHardened => "marcas/fome",
            VillagerMark.Master => "marcas/mestre",
            VillagerMark.Travelled => "marcas/viajado",
            VillagerMark.Parent => "marcas/familia",
            VillagerMark.Founder => "marcas/fundador",
            _ => "icons/award",
        };
    }
}
