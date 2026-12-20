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
    /// Caça A (escolhida em 20/12): a ficha da zona de caça, com o que há na região (total e fêmeas
    /// por espécie), a chave Poupar fêmeas, o que isso dá e quem caça. Lobo A: a ficha do lobo de
    /// guarda (tratador, vida, carne, posto, par, Mudar o posto, Soltar).
    /// </summary>
    public partial class GameUI
    {
        public void OpenHunting() => OpenWindow("caca");

        /// <summary>Um clique dentro da zona de caça abre a ficha dela.</summary>
        public bool OpenHuntingAt(int3 cell)
        {
            HuntingArea? area = Hunting.Area(Em, Colony.Ensure(Em));
            if (!area.HasValue || !area.Value.Contains(VillagerBody.Centre(cell))) return false;
            OpenHunting();
            return true;
        }

        void HuntWindow()
        {
            EntityManager em = Em;
            Entity colony = Colony.Ensure(em);
            _windowTitle.text = "Zona de caça";
            HuntingArea? zone = Hunting.Area(em, colony);
            if (!zone.HasValue) { CloseWindow(); return; }
            HuntingArea area = zone.Value;
            int2 region = Regions.Of((int2)math.floor((float2)(area.Min.xz + area.Max.xz) * 0.5f));
            FaunaPopulation p = Fauna.Get(em, colony, region);
            int2 cap = Fauna.Cap(Fauna.RatingOf(em, region));

            VisualElement here = Cozy.Section("Na região", "icons/coelho");
            foreach (bool deer in new[] { false, true })
            {
                int total = p.Total(deer), females = p.Females(deer);
                var line = Cozy.Row(10);
                line.style.marginTop = 6;
                line.Add(deer ? Cozy.ItemIcon(Item.Meat, 20f) : Cozy.Icon("icons/coelho", Color.white, 20f));
                Label name = Cozy.Txt(deer ? "Cervos" : "Coelhos", 13f, Cozy.Creme);
                name.style.width = 70;
                line.Add(name);
                int most = math.max(1, deer ? cap.y : cap.x);
                var bar = new VisualElement();
                bar.style.flexGrow = 1;
                bar.style.height = 14;
                bar.style.backgroundColor = Cozy.Fundo;
                Cozy.Border(bar, Cozy.Moldura, 2f);
                var all = new VisualElement();
                all.style.position = Position.Absolute;
                all.style.left = 0;
                all.style.top = 0;
                all.style.bottom = 0;
                all.style.width = Length.Percent(math.min(100f, 100f * total / most));
                all.style.backgroundColor = Cozy.Hex(0xE2B45A);
                bar.Add(all);
                var share = new VisualElement();
                share.style.position = Position.Absolute;
                share.style.left = 0;
                share.style.top = 0;
                share.style.bottom = 0;
                share.style.width = Length.Percent(math.min(100f, 100f * females / most));
                share.style.backgroundColor = Cozy.Telha;
                bar.Add(share);
                bar.tooltip = $"{females} fêmeas de {total}";
                line.Add(bar);
                line.Add(Cozy.Chip(total.ToString()));
                VisualElement f = Cozy.Chip($"{females} fêmeas", Cozy.ChipKind.Bad);
                line.Add(f);
                here.Add(line);
            }
            Add(here);

            var spare = Cozy.Row(8);
            spare.style.marginTop = 14;
            spare.Add(Cozy.Icon("icons/heart", Cozy.Creme, 18f));
            spare.Add(Cozy.Txt("Poupar fêmeas", 13f, Cozy.Creme));
            spare.Add(Cozy.Grow());
            VisualElement key = Cozy.Switch(area.SpareFemales, () =>
            {
                HuntingArea h = Em.GetComponentData<HuntingArea>(colony);
                h.SpareFemales = !h.SpareFemales;
                Em.SetComponentData(colony, h);
                RenderWindow();
            });
            key.name = "hunt-spare";
            spare.Add(key);
            Add(spare);

            // O que dá: a cria por dia das fêmeas (um macho cobre oito), a espécie que acaba, quem caça.
            var facts = Cozy.Row(6);
            facts.style.marginTop = 12;
            facts.style.flexWrap = Wrap.Wrap;
            foreach (bool deer in new[] { true, false })
            {
                int total = p.Total(deer), females = p.Females(deer);
                int mothers = math.min(females, (total - females) * FaunaRules.FemalesPerWildMale);
                float perDay = mothers * (deer ? FaunaRules.DeerBirthsPerFemale : FaunaRules.RabbitBirthsPerFemale);
                string kind = deer ? "cervos" : "coelhos";
                bool breeds = !deer || total >= FaunaRules.DeerToBreed;
                if (breeds && perDay > 0f)
                {
                    float days = 1f / perDay;
                    VisualElement birth = Cozy.Chip(days <= 1f ? $"{kind}: +{perDay:0.#} por dia" : $"{kind}: +1 a cada {Mathf.CeilToInt(days)} dias", Cozy.ChipKind.Good);
                    if (area.SpareFemales) birth.tooltip = "Com as fêmeas poupadas";
                    facts.Add(birth);
                }
                if (total == 0 || !breeds || p.FewMales(deer))
                {
                    VisualElement ending = Cozy.Chip($"{kind} acabando", Cozy.ChipKind.Alarm);
                    ending.tooltip = p.FewMales(deer) ? "Poucos machos" : $"Só {females} fêmeas";
                    facts.Add(ending);
                }
            }
            using (var q = em.CreateEntityQuery(typeof(Villager)))
            using (var people = q.ToComponentDataArray<Villager>(Allocator.Temp))
                foreach (Villager v in people)
                    if (v.Profession == Profession.Trapper && !v.IsTrader && !v.Retired)
                        facts.Add(Cozy.Chip($"{v.Name} · caçador", Cozy.ChipKind.Plain, "items/bow", Color.white));
            Add(facts);

            var foot = Cozy.Row(8);
            foot.style.marginTop = 14;
            foot.style.justifyContent = Justify.FlexEnd;
            foot.Add(Cozy.Btn("Desfazer zona", () =>
            {
                if (Em.HasComponent<HuntingArea>(colony)) Em.RemoveComponent<HuntingArea>(colony);
                CloseWindow();
            }, Cozy.BtnKind.Alarm, small: true));
            Add(foot);
        }

        // ------------------------------------------------------------------ Lobo A

        void GuardWolfWindow(Entity wolf, WildAnimal a)
        {
            EntityManager em = Em;
            string named = HerdNames.Of(a.Name);
            _windowTitle.text = (named.Length > 0 ? named + " · " : "") + (a.Female ? "loba de guarda" : "lobo de guarda");

            Entity keeper = a.KeeperId != 0 ? ColonyLog.Find(em, a.KeeperId) : Entity.Null;
            bool hasKeeper = keeper != Entity.Null && em.Exists(keeper) && em.HasComponent<Villager>(keeper);
            var head = Cozy.Row(8);
            if (hasKeeper) head.Add(Portrait(em, keeper));
            var who = Cozy.Column();
            who.style.flexGrow = 1;
            who.Add(Cozy.Txt(hasKeeper ? em.GetComponentData<Villager>(keeper).Name.ToString() : "sem tratador", 14f, Cozy.Creme));
            if (hasKeeper)
                who.Add(Cozy.Txt($"tratador · {GuardWolves.Count(em, a.KeeperId)} de {FaunaRules.GuardsPerKeeper} lobos", 11f, Cozy.CremeSuave));
            head.Add(who);
            head.Add(Cozy.Btn("Trocar", () => { NextKeeper(wolf); RenderWindow(); }, Cozy.BtnKind.Primary, small: true));
            Add(head);

            VisualElement Line(string icon, string label, float value, Color color, VisualElement chip)
            {
                var line = Cozy.Row(10);
                line.style.marginTop = 10;
                line.Add(Cozy.Icon(icon, Cozy.Creme, 18f));
                Label l = Cozy.Txt(label, 13f, Cozy.Creme);
                l.style.width = 60;
                line.Add(l);
                VisualElement bar = Cozy.Meter(value, color, 14f);
                bar.style.flexGrow = 1;
                line.Add(bar);
                line.Add(chip);
                return line;
            }
            VisualElement back = Cozy.Chip($"recua em {FaunaRules.GuardRetreat * 100f:0}%");
            back.tooltip = $"Abaixo de {FaunaRules.GuardRetreat * 100f:0}% ele recua";
            Add(Line("icons/heart", "Vida", a.MaxHealth > 0f ? a.Health / a.MaxHealth : 0f, Cozy.Telha, back));
            int left = math.max(0, FaunaRules.GuardStarveDays - a.DaysUnfed);
            VisualElement hunger = a.DaysUnfed > 0
                ? Cozy.Chip($"vai embora em {left} {(left == 1 ? "dia" : "dias")}", Cozy.ChipKind.Alarm)
                : Cozy.Chip("comeu hoje");
            hunger.tooltip = "Três dias sem comer e ele vai embora";
            Add(Line("items/meat", "Carne", left / (float)FaunaRules.GuardStarveDays, Cozy.Hex(0xE2B45A), hunger));

            var facts = Cozy.Row(6);
            facts.style.marginTop = 12;
            facts.Add(Cozy.Chip($"posto · {FaunaRules.GuardReach:0} blocos"));
            facts.Add(Cozy.Chip(a.Female ? "fêmea" : "macho"));
            if (a.Grow > 0) facts.Add(Cozy.Chip($"filhote · {a.Grow} {(a.Grow == 1 ? "dia" : "dias")}"));
            bool paired = false;
            using (var q = em.CreateEntityQuery(typeof(WildAnimal)))
            using (var all = q.ToComponentDataArray<WildAnimal>(Allocator.Temp))
                foreach (WildAnimal o in all)
                    if (GuardWolves.IsGuard(o) && o.Female != a.Female && o.Grow == 0 && math.distance(o.Den.xz, a.Den.xz) <= FaunaRules.GuardSamePost) paired = true;
            VisualElement pair = Cozy.Chip(paired ? "com par" : "sem par", paired ? Cozy.ChipKind.Plain : Cozy.ChipKind.Honey);
            pair.tooltip = $"Um casal no mesmo posto dá filhote a cada {FaunaRules.GuardPupDays} dias";
            facts.Add(pair);
            Add(facts);

            var foot = Cozy.Row(8);
            foot.style.marginTop = 14;
            foot.style.justifyContent = Justify.FlexEnd;
            foot.Add(Cozy.Btn("Mudar o posto", () =>
            {
                CloseWindow();
                var tools = ToolController.Instance;
                tools.PatrolWolf = wolf;
                tools.SetTool(Tool.WolfPatrol);
                tools.Message = "Clique perto do rebanho. Esc cancela.";
            }, Cozy.BtnKind.Secondary, "icons/flag", small: true));
            foot.Add(Cozy.Btn("Soltar", () => { GuardWolves.Release(Em, wolf); CloseWindow(); }, small: true));
            Add(foot);
        }

        /// <summary>Trocar: o próximo morador que pode tratar lobos (com lugar para mais um) passa a ser o tratador.</summary>
        void NextKeeper(Entity wolf)
        {
            EntityManager em = Em;
            WildAnimal a = em.GetComponentData<WildAnimal>(wolf);
            var able = new List<Villager>();
            using (var q = em.CreateEntityQuery(typeof(Villager)))
            using (var all = q.ToComponentDataArray<Villager>(Allocator.Temp))
                foreach (Villager v in all)
                    if (WolfTraining.Qualified(v) && (v.Id == a.KeeperId || GuardWolves.Count(em, v.Id) < FaunaRules.GuardsPerKeeper)) able.Add(v);
            if (able.Count == 0) return;
            able.Sort((x, y) => x.Id.CompareTo(y.Id));
            int at = able.FindIndex(v => v.Id == a.KeeperId);
            int next = able[(at + 1) % able.Count].Id;
            if (next == a.KeeperId) return;
            a.KeeperId = next;
            a.Friendship *= 0.5f;
            a.KeeperlessDays = 0;
            em.SetComponentData(wolf, a);
        }
    }
}
