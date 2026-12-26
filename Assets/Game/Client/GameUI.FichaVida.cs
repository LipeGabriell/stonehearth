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
        /// <summary>The height of the "Vida" columns (each scrolls on its own past it).</summary>
        const float LifeHeight = 470f;
        readonly float[] _lifeScroll = new float[3];
        Entity _lifeOf;


        // ------------------------------------------------------------------ tabs

        /// <summary>The two folder tabs on a moldura strip across the window, as the window's own
        /// tabs are drawn (here under the identity, which stays above both).</summary>
        VisualElement SheetTabs()
        {
            var strip = Cozy.Row(0);
            strip.style.marginLeft = strip.style.marginRight = -16;
            strip.style.marginBottom = 0;
            strip.style.alignItems = Align.FlexEnd;
            strip.style.backgroundColor = Cozy.Moldura;
            strip.style.paddingLeft = 12;
            strip.style.paddingTop = 4;
            foreach ((string key, string icon) in new[] { (SheetNow, "icons/sol"), (SheetLife, "icons/book") })
            {
                bool on = s_sheetTab == key;
                var tab = Cozy.Row(0);
                tab.name = "sheet-tab-" + key;
                tab.style.marginBottom = 0;
                tab.style.height = 34;
                tab.style.paddingLeft = tab.style.paddingRight = 14;
                tab.style.borderBottomWidth = 2;
                tab.style.borderBottomColor = on ? Cozy.Mel : Color.clear;
                tab.style.borderTopLeftRadius = tab.style.borderTopRightRadius = 0;
                tab.style.marginRight = 2;
                tab.style.backgroundColor = on ? Cozy.Madeira : new Color(0, 0, 0, 0);
                VisualElement i = Cozy.Icon(icon, on ? Cozy.Mel : Cozy.CremeSuave, 17f);
                i.style.marginRight = 6;
                tab.Add(i);
                Label l = Cozy.Txt(key, 13f, on ? Cozy.Mel : Cozy.CremeSuave);
                l.pickingMode = PickingMode.Ignore;
                tab.Add(l);
                if (!on)
                {
                    string pick = key;
                    tab.RegisterCallback<PointerEnterEvent>(_ => { tab.style.backgroundColor = new Color(Cozy.MadeiraClara.r, Cozy.MadeiraClara.g, Cozy.MadeiraClara.b, 0.45f); l.style.color = Cozy.Creme; });
                    tab.RegisterCallback<PointerLeaveEvent>(_ => { tab.style.backgroundColor = new Color(0, 0, 0, 0); l.style.color = Cozy.CremeSuave; });
                    tab.RegisterCallback<ClickEvent>(_ => { Sounds.Ui("click", 0.3f); s_sheetTab = pick; RenderWindow(); });
                }
                strip.Add(tab);
            }
            return strip;
        }

        // ------------------------------------------------------------------ the illness strip

        /// <summary>The day a fever began, from the diary's line about it (0 when it is no longer there).</summary>
        static int FeverSince(EntityManager em, int id)
        {
            using var q = em.CreateEntityQuery(typeof(ColonyMessage));
            if (q.IsEmpty) return 0;
            DynamicBuffer<ColonyMessage> log = em.GetBuffer<ColonyMessage>(q.GetSingletonEntity());
            for (int i = log.Length - 1; i >= 0; i--)
                if (log[i].Who == id && log[i].Text.ToString().Contains("com febre")) return (int)(log[i].Time / WorldTime.DayLength) + 1;
            return 0;
        }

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

        /// <summary>The illness in a strip over the columns: a fever with its day, the treatments
        /// given and still to give, what a day without one costs and who brings the tea today; a
        /// cold with when it passes, what it slows and whether it may turn into a fever.</summary>
        VisualElement SheetIllness(EntityManager em, Entity v, in Illness ill)
        {
            bool fever = ill.Kind == IllnessKind.Fever;
            VisualElement strip = Cozy.Inset();
            strip.name = "sheet-illness";
            strip.style.flexDirection = FlexDirection.Row;
            strip.style.alignItems = Align.Center;
            strip.style.marginTop = 8;
            strip.style.minHeight = 40;
            strip.style.paddingLeft = strip.style.paddingRight = 12;
            strip.style.paddingTop = strip.style.paddingBottom = 3;
            Cozy.Border(strip, fever ? Cozy.Alarme : Cozy.Telha, 2f, 6f);
            void Piece(VisualElement e, float gap)
            {
                e.style.marginRight = gap;
                strip.Add(e);
            }
            Piece(Cozy.Icon("icons/aviso", fever ? Cozy.AlarmeVivo : Cozy.Telha, 24f), 10);
            Piece(Cozy.Heading(fever ? "Febre" : "Resfriado", 17f, Cozy.Creme), 10);
            WorldTime time = em.GetComponentData<WorldTime>(Colony.Ensure(em));
            Villager villager = em.GetComponentData<Villager>(v);
            if (fever)
            {
                int since = FeverSince(em, villager.Id);
                if (since > 0) Piece(Cozy.Chip($"dia {time.Day - since + 1}", Cozy.ChipKind.Alarm), 10);
                bool infirmary = InInfirmary(em, v);
                int need = infirmary ? IllnessRules.TreatmentsToCureInInfirmary : IllnessRules.TreatmentsToCure;
                var doses = Cozy.Row(0);
                doses.style.marginBottom = 0;
                for (int i = 0; i < need; i++)
                {
                    int halves = ill.HalfTreatments - 2 * i;
                    VisualElement dose = halves >= 2 ? Cozy.Chip("feito", Cozy.ChipKind.Good)
                        : halves == 1 ? Cozy.Chip("meio", Cozy.ChipKind.Info)
                        : Cozy.Chip("falta", Cozy.ChipKind.Outline);
                    dose.style.marginRight = 4;
                    doses.Add(dose);
                }
                doses.tooltip = $"Tratamentos do curandeiro: {need}. O de outra pessoa vale meio.";
                Piece(doses, 8);
                Piece(Cozy.Txt(infirmary ? "na enfermaria" : $"{IllnessRules.TreatmentsToCureInInfirmary} na enfermaria", 12f, Cozy.CremeSuave), 14);
                Piece(Cozy.Txt($"sem tratamento: −{Pct(IllnessRules.UntreatedLossPerDay)}% de vida por dia", 12f, Cozy.Telha), 10);
                strip.Add(Cozy.Grow());
                strip.Add(WhoTreats(em, v, ill, time.Day));
            }
            else
            {
                float days = Mathf.Max(0f, (float)((ill.Until - time.Seconds) / WorldTime.DayLength));
                Piece(Cozy.Chip($"passa em {days.ToString("0.#", PtBr)} {(days > 0f && days <= 1f ? "dia" : "dias")}", Cozy.ChipKind.Info), 10);
                Piece(Cozy.Txt($"trabalho {Cozy.Change(Colds.WorkFactor)} · passo {Cozy.Change(Colds.WalkFactor)}", 12f, Cozy.Telha), 10);
                strip.Add(Cozy.Grow());
                bool safe = ill.SleptInBed || ill.HadTea || Marks.Has(villager, VillagerMark.Cured);
                strip.Add(safe
                    ? Cozy.Chip(ill.HadTea ? "tomou chá: não vira febre" : ill.SleptInBed ? "dormiu em cama: não vira febre" : "curado: não vira febre", Cozy.ChipKind.Good)
                    : Cozy.Txt($"sem cama nem chá: {Pct(IllnessRules.FeverChance)}% de virar febre", 12f, Cozy.CremeSuave));
            }
            return strip;
        }

        /// <summary>Who treats the fever today: done already, someone on the way with tea, the
        /// healer, or nobody (no tea, or no healer and anyone's tea counts half).</summary>
        static VisualElement WhoTreats(EntityManager em, Entity v, in Illness ill, int today)
        {
            if (ill.TreatedDay == today) return Cozy.Chip("tratamento de hoje feito", Cozy.ChipKind.Good, "icons/folha");
            Entity carer = Entity.Null, healer = Entity.Null;
            using (var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerTask)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity o in all)
                {
                    if (o == v) continue;
                    VillagerTask task = em.GetComponentData<VillagerTask>(o);
                    if (task.Kind == TaskKind.TreatPatient && task.Entity == v) carer = o;
                    Villager who = em.GetComponentData<Villager>(o);
                    if (healer == Entity.Null && who.Profession == Profession.Healer && !who.IsTrader && !Colds.HasFever(em, o) && !em.HasComponent<Child>(o)) healer = o;
                }
            var row = Cozy.Row(0);
            row.style.marginBottom = 0;
            VisualElement leaf = Cozy.Icon("icons/folha", Cozy.Broto, 16f);
            leaf.style.marginRight = 6;
            row.Add(leaf);
            if (carer != Entity.Null)
            {
                row.Add(Cozy.Txt($"{em.GetComponentData<Villager>(carer).Name} trata hoje · leva chá", 13f));
                return row;
            }
            int tea = 0;
            using (var q = em.CreateEntityQuery(typeof(StockpileSlot)))
            using (var piles = q.ToEntityArray(Allocator.Temp))
                foreach (Entity p in piles) tea += StockpileOps.Count(em.GetBuffer<StockpileSlot>(p), Item.HerbalTea);
            if (tea == 0)
            {
                row.Clear();
                row.Add(Cozy.Chip("sem chá no estoque", Cozy.ChipKind.Bad, "icons/folha"));
                return row;
            }
            row.Add(healer != Entity.Null
                ? Cozy.Txt($"{em.GetComponentData<Villager>(healer).Name} trata · {tea} chá{(tea == 1 ? "" : "s")} no estoque", 13f)
                : Cozy.Txt("sem curandeiro: o chá de outro vale meio", 13f, Cozy.CremeSuave));
            return row;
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
            columns.style.marginTop = 10;
            columns.style.marginBottom = 0;
            VisualElement left = LifeColumn(0, 330f);
            left.Add(LifeTraits(villager));
            left.Add(LifeMarks(villager));
            columns.Add(left);
            VisualElement middle = LifeColumn(1, -1f);
            middle.style.marginLeft = middle.style.marginRight = 20;
            middle.Add(LifeFamily(em, v, villager, byId));
            middle.Add(LifeFriends(em, v, byId));
            columns.Add(middle);
            VisualElement right = LifeColumn(2, 330f);
            right.Add(LifeStory(em, v, villager, byId));
            columns.Add(right);
            return columns;
        }

        /// <summary>A column of the life tab: as high as the "Agora" columns, scrolling past that
        /// (its place kept while the window is redrawn).</summary>
        VisualElement LifeColumn(int index, float width)
        {
            var view = new ScrollView(ScrollViewMode.Vertical);
            view.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            Cozy.StyleScroll(view);
            view.style.height = LifeHeight;
            if (width > 0f)
            {
                view.style.width = width;
                view.style.flexShrink = 0;
            }
            else
            {
                view.style.flexGrow = 1;
                view.style.flexShrink = 1;
            }
            float keep = _lifeScroll[index];
            view.verticalScroller.valueChanged += value => _lifeScroll[index] = value;
            view.schedule.Execute(() => view.scrollOffset = new Vector2(0f, keep));
            return view;
        }

        /// <summary>An effect as the lists write it, after the kind: lower case, no final stop.</summary>
        static string EffectText(string effect)
        {
            if (string.IsNullOrEmpty(effect)) return "";
            effect = effect.TrimEnd('.', ' ');
            return char.ToLowerInvariant(effect[0]) + effect.Substring(1);
        }

        /// <summary>A line of a traits or marks list: icon, name, and under it the kind and what it gives.</summary>
        static VisualElement TraitLine(string icon, Color tint, string name, string effect, bool first)
        {
            var row = Cozy.Row(0);
            row.style.marginBottom = 0;
            row.style.alignItems = Align.Center;
            row.style.paddingLeft = row.style.paddingRight = 10;
            row.style.paddingTop = row.style.paddingBottom = 6;
            if (!first)
            {
                row.style.borderTopWidth = 2;
                row.style.borderTopColor = Cozy.Divisor;
            }
            VisualElement i = Cozy.Icon(icon, tint, 22f);
            i.style.marginRight = 10;
            row.Add(i);
            var words = Cozy.Column();
            words.style.flexGrow = 1;
            words.style.flexShrink = 1;
            words.Add(Cozy.Txt(name, 13f, Cozy.Creme, wrap: true));
            Label e = Cozy.Txt(effect, 12f, Cozy.CremeSuave, wrap: true);
            e.style.marginTop = 2;
            words.Add(e);
            row.Add(words);
            return row;
        }

        static VisualElement LifeTraits(in Villager villager)
        {
            VisualElement section = Cozy.Section("Traços", "icons/estrela");
            section.style.marginBottom = 14;
            VisualElement list = Cozy.Inset();
            bool first = true;
            void Line(string icon, string name, string kind, string effect)
            {
                list.Add(TraitLine(icon, Cozy.Broto, name, kind + " · " + EffectText(effect), first));
                first = false;
            }
            Line(TraitIcon(villager.Trait), Traits.Name(villager.Trait), "personalidade", Traits.Description(villager.Trait));
            if (villager.Lineage != FamilyTrait.None)
                Line(LineageIcon(villager.Lineage), VillagerTraits.Name(villager.Lineage) + (villager.StrongLineage ? " · forte" : ""), "linhagem", VillagerTraits.Effect(villager));
            foreach (Deeds.Title t in Deeds.TitlesOf(villager)) Line(TitleIcon(t.Kind), t.Name, "título", t.Effect);
            foreach (VillagerMerit merit in VillagerTraits.Merits)
                if ((villager.Merit & merit) != 0) Line(MeritIcon(merit), VillagerTraits.Name(merit), "mérito", VillagerTraits.Effect(merit));
            section.Add(list);
            return section;
        }

        static VisualElement LifeMarks(in Villager villager)
        {
            List<VillagerMark> marks = Marks.Of(villager);
            VisualElement section = Cozy.Section("Marcas", "icons/award", null, $"{marks.Count}/{MarkRules.Most}");
            if (marks.Count > 0)
            {
                VisualElement list = Cozy.Inset();
                for (int i = 0; i < marks.Count; i++)
                    list.Add(TraitLine(LifeMarkIcon(marks[i]), Cozy.Mel, Marks.Name(marks[i]), EffectText(Marks.Effect(marks[i])), i == 0));
                list.style.marginBottom = 8;
                section.Add(list);
            }
            int free = MarkRules.Most - marks.Count;
            if (free > 0)
                section.Add(Dashed(free == 1 ? "cabe mais uma marca" : marks.Count == 0 ? $"cabem {free} marcas" : $"cabem mais {free} marcas"));
            return section;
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

        /// <summary>A person in the tree or among the friends: the face (grey for the dead), the
        /// name and what they are to them; a click on someone alive opens their sheet.</summary>
        VisualElement Person(in Kin kin, string caption, bool self = false)
        {
            var person = Cozy.Column();
            person.style.width = 74;
            person.style.alignItems = Align.Center;
            person.style.flexShrink = 0;
            VisualElement face = Portraits.Element(kin.Look, kin.Profession, 44f);
            if (kin.Dead)
            {
                face.style.backgroundColor = new Color(0.45f, 0.43f, 0.41f);
                if (face.childCount > 0) face[0].style.unityBackgroundImageTintColor = new Color(0.62f, 0.62f, 0.62f);
                face.style.opacity = 0.6f;
            }
            if (self) Cozy.Border(face, Cozy.Mel, 2f);
            face.style.marginBottom = 3;
            person.Add(face);
            Label name = Cozy.Txt(kin.Name, 11f, kin.Dead ? Cozy.CremeSuave : Cozy.Creme);
            name.style.unityTextAlign = TextAnchor.MiddleCenter;
            person.Add(name);
            if (!string.IsNullOrEmpty(caption))
            {
                Label c = Cozy.Txt(caption, 10f, Cozy.CremeSuave, wrap: true);
                c.style.unityTextAlign = TextAnchor.MiddleCenter;
                c.style.marginTop = 1;
                person.Add(c);
            }
            if (kin.Dead) person.tooltip = $"Morreu no dia {kin.Day}" + (string.IsNullOrEmpty(kin.Cause) ? "" : ", " + kin.Cause) + ".";
            else if (!self && kin.Alive != Entity.Null)
            {
                Entity target = kin.Alive;
                person.tooltip = "Abrir a ficha";
                person.RegisterCallback<PointerEnterEvent>(_ => face.style.borderBottomColor = face.style.borderTopColor = face.style.borderLeftColor = face.style.borderRightColor = Cozy.Mel);
                person.RegisterCallback<PointerLeaveEvent>(_ => face.style.borderBottomColor = face.style.borderTopColor = face.style.borderLeftColor = face.style.borderRightColor = Cozy.Moldura);
                person.RegisterCallback<ClickEvent>(_ =>
                {
                    if (!Em.Exists(target)) return;
                    Sounds.Ui("select", 0.3f);
                    OpenSheet(target);
                });
            }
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

        static VisualElement FamilyLine(float width)
        {
            var line = new VisualElement { pickingMode = PickingMode.Ignore };
            line.style.width = width;
            line.style.height = 2;
            line.style.backgroundColor = Cozy.MadeiraClara;
            line.style.marginTop = line.style.marginBottom = 5;
            return line;
        }

        static void Spaced(VisualElement row, VisualElement e)
        {
            if (row.childCount > 0) e.style.marginLeft = 14;
            row.Add(e);
        }

        VisualElement LifeFamily(EntityManager em, Entity v, in Villager villager, Dictionary<int, Entity> byId)
        {
            string surname = Lives.Surname(em, v);
            VisualElement section = Cozy.Section(surname.Length > 0 ? "Família " + surname : "Família", "icons/house", null, HouseOf(em, villager.Id));
            section.style.marginBottom = 10;
            VisualElement tree = Cozy.Inset(8f);
            tree.name = "sheet-family";
            tree.style.alignItems = Align.Center;

            Resolve(em, villager.Id, byId, out Kin me);
            int partnerId = em.HasComponent<Family>(v) ? em.GetComponentData<Family>(v).PartnerId : 0;
            bool hasPartner = Resolve(em, partnerId, byId, out Kin partner);

            // The elders: their parents, a gap, the partner's.
            var elders = FamilyRow();
            var (pa, pb) = ParentsOf(em, me);
            foreach (int id in new[] { pa, pb })
                if (Resolve(em, id, byId, out Kin p)) Spaced(elders, Person(p, "pai ou mãe"));
            int mine = elders.childCount;
            if (hasPartner)
            {
                var (qa, qb) = ParentsOf(em, partner);
                bool gap = mine > 0;
                foreach (int id in new[] { qa, qb })
                    if (Resolve(em, id, byId, out Kin p))
                    {
                        VisualElement e = Person(p, "sogro ou sogra");
                        if (gap) { e.style.marginLeft = 40; gap = false; }
                        Spaced(elders, e);
                    }
            }
            if (elders.childCount > 0)
            {
                tree.Add(elders);
                tree.Add(FamilyLine(Mathf.Min(320f, elders.childCount * 80f + 20f)));
            }

            var couple = FamilyRow();
            couple.Add(Person(me, null, self: true));
            if (hasPartner) Spaced(couple, Person(partner, "par"));
            tree.Add(couple);
            // EXTRA-10: as alianças que usa.
            FamilyRings rings = Rings.Of(em, v);
            if (hasPartner || rings.Kept > 0)
            {
                var worn = Cozy.Row(0);
                worn.name = "sheet-rings";
                worn.style.flexWrap = Wrap.Wrap;
                worn.style.justifyContent = Justify.Center;
                worn.style.marginTop = 6;
                void Ring(string text)
                {
                    VisualElement chip = Cozy.Chip(text, Cozy.ChipKind.Plain, "icons/coins", Cozy.Mel);
                    chip.style.marginLeft = chip.style.marginRight = 3;
                    worn.Add(chip);
                }
                if (hasPartner) Ring(rings.Wedding > 0 ? $"Usa aliança · ânimo {Cozy.Signed(RingRules.Mood / 100f)}" : "Sem aliança: pede 1 joia de ouro");
                if (rings.Kept > 0) Ring(rings.Kept == 1 ? "Guarda 1 aliança da família" : $"Guarda {rings.Kept} alianças da família");
                tree.Add(worn);
            }

            // The children: alive (a child's age in days), then those in the book.
            var children = FamilyRow();
            foreach (var pair in byId)
            {
                if (pair.Key == villager.Id || !em.HasComponent<VillagerLife>(pair.Value)) continue;
                VillagerLife l = em.GetComponentData<VillagerLife>(pair.Value);
                if (l.ParentA != villager.Id && l.ParentB != villager.Id) continue;
                Resolve(em, pair.Key, byId, out Kin c);
                string caption = em.HasComponent<Child>(pair.Value)
                    ? $"filho ou filha · {Mathf.FloorToInt(em.GetComponentData<Child>(pair.Value).AgeDays)} dias"
                    : "filho ou filha";
                Spaced(children, Person(c, caption));
            }
            foreach (RecordEntry r in RecordOf(em))
                if ((r.ParentA == villager.Id || r.ParentB == villager.Id) && Resolve(em, r.Id, byId, out Kin c))
                    Spaced(children, Person(c, "filho ou filha"));
            if (children.childCount > 0)
            {
                tree.Add(FamilyLine(120f));
                tree.Add(children);
            }
            section.Add(tree);
            return section;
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
            VisualElement section = Cozy.Section("Amigos", "icons/heart", Cozy.Telha, $"{friends.Count}/{BondRules.MostFriends}");
            var row = Cozy.Row(0);
            row.name = "sheet-friends";
            row.style.alignItems = Align.FlexStart;
            row.style.marginBottom = 6;
            foreach (int id in friends)
                if (Resolve(em, id, byId, out Kin f)) Spaced(row, Person(f, $"laço {Bonds.Of(em, v, id)}/{BondRules.Max}"));
            for (int i = friends.Count; i < BondRules.MostFriends; i++)
            {
                VisualElement free = Dashed("vaga", 56f);
                free.style.height = 44;
                Spaced(row, free);
            }
            section.Add(row);
            section.Add(Cozy.Txt($"Por perto, ânimo {Cozy.Signed(BondRules.FriendNearby / 100f)} cada (até {Cozy.Signed(BondRules.MostFriendNearby / 100f)}). " +
                $"Lutando a até {BondRules.Reach:0} blocos de um, Coragem +{BondRules.FriendCourage}.", 12f, Cozy.CremeSuave, wrap: true));
            return section;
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
            VisualElement section = Cozy.Section("O que viveu", "icons/book");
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
            using (var q = em.CreateEntityQuery(typeof(ColonyMessage)))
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
            events.Sort((a, b) => b.Time.CompareTo(a.Time));

            VisualElement list = Cozy.Inset();
            list.name = "sheet-story";
            if (events.Count == 0)
            {
                var row = Cozy.ListRow(true, 36f);
                row.Add(Cozy.Txt("Nada ainda.", 12f, Cozy.CremeSuave));
                list.Add(row);
            }
            for (int i = 0; i < events.Count; i++)
            {
                var row = Cozy.ListRow(i == 0, 40f);
                row.style.paddingLeft = row.style.paddingRight = 10;
                VisualElement day = Cozy.Chip($"dia {events[i].Day}", Cozy.ChipKind.Info);
                day.style.minWidth = 56;
                day.style.justifyContent = Justify.Center;
                day.style.marginRight = 10;
                row.Add(day);
                Label text = Cozy.Txt(events[i].Text, 13f, Cozy.Creme, wrap: true);
                text.style.flexGrow = 1;
                text.style.flexShrink = 1;
                row.Add(text);
                list.Add(row);
            }
            section.Add(list);
            return section;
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

        // ------------------------------------------------------------------ dashed boxes

        /// <summary>A free place: a dashed frame (drawn in 2 px dashes, the pixel way) round a word.</summary>
        static VisualElement Dashed(string text, float width = -1f)
        {
            var box = new VisualElement();
            box.style.alignItems = Align.Center;
            box.style.justifyContent = Justify.Center;
            box.style.paddingLeft = box.style.paddingRight = 10;
            box.style.paddingTop = box.style.paddingBottom = 7;
            box.style.flexShrink = 0;
            if (width > 0f) box.style.width = width;
            box.Add(Cozy.Txt(text, 12f, Cozy.CremeSuave));
            var dashes = new VisualElement { pickingMode = PickingMode.Ignore };
            dashes.style.position = Position.Absolute;
            dashes.style.left = dashes.style.top = dashes.style.right = dashes.style.bottom = 0;
            box.Add(dashes);
            box.RegisterCallback<GeometryChangedEvent>(e => DrawDashes(dashes, e.newRect.width, e.newRect.height));
            return box;
        }

        static void DrawDashes(VisualElement layer, float w, float h)
        {
            layer.Clear();
            var color = new Color(Cozy.CremeSuave.r, Cozy.CremeSuave.g, Cozy.CremeSuave.b, 0.4f);
            const float dash = 6f, gap = 4f, thick = 2f;
            void Piece(float x, float y, float pw, float ph)
            {
                var p = new VisualElement { pickingMode = PickingMode.Ignore };
                p.style.position = Position.Absolute;
                p.style.left = x;
                p.style.top = y;
                p.style.width = pw;
                p.style.height = ph;
                p.style.backgroundColor = color;
                layer.Add(p);
            }
            for (float x = 0f; x < w; x += dash + gap)
            {
                Piece(x, 0f, Mathf.Min(dash, w - x), thick);
                Piece(x, h - thick, Mathf.Min(dash, w - x), thick);
            }
            for (float y = 0f; y < h; y += dash + gap)
            {
                Piece(0f, y, thick, Mathf.Min(dash, h - y));
                Piece(w - thick, y, thick, Mathf.Min(dash, h - y));
            }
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
            DeedKind.Felled => "icons/lumber",
            DeedKind.Mined => "icons/ore",
            DeedKind.Built => "icons/bloco",
            DeedKind.Crafted => "icons/hammer",
            DeedKind.Harvested => "icons/harvest",
            DeedKind.Foraged => "icons/berries",
            DeedKind.Fished => "icons/gota",
            DeedKind.Beaten => "icons/espadas",
            DeedKind.Treated => "icons/heart",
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
            VillagerMark.Veteran => "icons/espadas",
            VillagerMark.Scar => "icons/sword",
            VillagerMark.Freed => "icons/porta_saida",
            VillagerMark.Mourner => "icons/vela",
            VillagerMark.Cured => "icons/heart",
            VillagerMark.HungerHardened => "icons/apple",
            VillagerMark.Master => "icons/estrela",
            VillagerMark.Travelled => "icons/mapa",
            VillagerMark.Parent => "icons/people",
            VillagerMark.Founder => "icons/flag",
            _ => "icons/award",
        };
    }
}
