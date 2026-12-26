using Hearth.Village;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// H4-5, provisório até os mockups (janela do espírito, ficha do Druida): duas faixas na ficha do
    /// aldeão, no jeito da faixa de poções. A da floresta (depois de achada): o Favor e a faixa (depois
    /// de alguém falar com o espírito) e as ordens de "Falar com o espírito", cada uma com o que dá ou
    /// custa; seiva e muda ancestral. A do Druida: Vigor, forma, calado, os poderes com custo e as duas
    /// regras automáticas.
    /// </summary>
    public partial class GameUI
    {
        VisualElement SheetForest(EntityManager em, Entity v)
        {
            if (!AncientForests.Exists(em) || !AncientForests.Has(em)) return null;
            ForestState s = AncientForests.Of(em);
            if (!s.Found && !s.Known) return null;
            if (em.HasComponent<Child>(v)) return null;
            var strip = Cozy.Row(4);
            strip.name = "sheet-forest";
            strip.style.marginTop = 8;
            strip.style.flexWrap = Wrap.Wrap;
            strip.style.alignItems = Align.Center;
            ForestMood mood = AncientForests.MoodOf(s.Favor);
            if (s.Known)
            {
                var chip = Cozy.Chip($"Floresta {AncientForests.MoodName(mood).ToLowerInvariant()} · Favor {s.Favor:+0;-0;0}",
                    mood <= ForestMood.Wary ? Cozy.ChipKind.Alarm : mood >= ForestMood.Friendly ? Cozy.ChipKind.Good : Cozy.ChipKind.Info);
                chip.tooltip = AncientForests.MoodGives(mood);
                strip.Add(chip);
                if (s.PactGuard) strip.Add(Cozy.Chip("pacto da guarda", Cozy.ChipKind.Honey));
                if (s.PactBranches) strip.Add(Cozy.Chip("pacto dos galhos", Cozy.ChipKind.Honey));
            }
            if (em.HasComponent<InRite>(v)) strip.Add(Cozy.Chip("no rito do Druida", Cozy.ChipKind.Honey));
            foreach (SpiritAsk ask in new[] { SpiritAsk.Listen, SpiritAsk.Offering, SpiritAsk.Recipe, SpiritAsk.Sapling, SpiritAsk.PactGuard, SpiritAsk.PactBranches, SpiritAsk.Druid })
            {
                if (!s.Known && ask != SpiritAsk.Listen) continue;
                SpiritAsk which = ask;
                Button b = Cozy.Btn(AncientForests.AskName(ask), () =>
                {
                    if (!AncientForests.Order(Em, v, which, out string why)) ColonyLog.Post(Em, $"{AncientForests.AskName(which)} recusado: {why}.", MessageKind.Work, null, v);
                    RenderWindow();
                }, ask == SpiritAsk.Druid ? Cozy.BtnKind.Primary : Cozy.BtnKind.Secondary, small: true);
                b.tooltip = ask switch
                {
                    SpiritAsk.Offering => $"+{ForestRules.Offering} de Favor, uma por dia ({ForestRules.OfferFood} de comida, {ForestRules.OfferHoney} de mel ou 1 poção)",
                    SpiritAsk.Recipe => $"chá da lua com Favor {ForestRules.RecipeFrom}, bálsamo de seiva com {ForestRules.BalmFrom}",
                    SpiritAsk.Sapling => $"muda ancestral com Favor {ForestRules.SaplingFrom}",
                    SpiritAsk.PactGuard => $"não derrubar árvore ancestral (quebrar: {ForestRules.BreakGuardPact}); um guardião defende a vila a até {ForestRules.GuardPactReach:0} blocos",
                    SpiritAsk.PactBranches => $"uma oferenda a cada 3 dias ({ForestRules.MissBranchOffering} por falta); {ForestRules.PactBranches} galhos por dia no círculo",
                    SpiritAsk.Druid => $"Favor {ForestRules.DruidFrom}; {ForestRules.RiteDays:0} dias no círculo com {ForestRules.RiteFood} de comida; " + (Druids.StaffWaits(em) ? "o cajado do Druida anterior está à espera" : $"{ForestRules.StaffLogs} toras ancestrais para o cajado"),
                    _ => "o Favor da floresta",
                };
                strip.Add(b);
            }
            int cost = AncientForests.TapCost(s.Favor);
            Button sap = Cozy.Btn("Sangrar seiva", () =>
            {
                float3 at = Em.GetComponentData<VillagerBody>(v).Position;
                if (!AncientForests.OrderSap(Em, at, out string why)) ColonyLog.Post(Em, $"Seiva recusada: {why}.", MessageKind.Work, null, v);
                RenderWindow();
            }, cost < 0 ? Cozy.BtnKind.Danger : Cozy.BtnKind.Secondary, small: true);
            sap.tooltip = cost < 0 ? $"{cost} de Favor (sem Favor {ForestRules.TapFreeFrom})" : "sem custo";
            strip.Add(sap);
            if (Colony.Stock(em).Get(Item.AncientSapling) > 0)
            {
                Button plant = Cozy.Btn("Plantar a muda ancestral aqui", () =>
                {
                    int3 spot = Em.GetComponentData<VillagerBody>(v).Feet;
                    var order = new PlantAncientOrder { Spot = spot };
                    if (Em.HasComponent<PlantAncientOrder>(v)) Em.SetComponentData(v, order); else Em.AddComponentData(v, order);
                    RenderWindow();
                }, Cozy.BtnKind.Secondary, small: true);
                plant.tooltip = $"em {ForestRules.SaplingGrowDays:0} dias: lavoura a até {ForestRules.ShadeReach:0} blocos cresce +{(ForestRules.ShadeGrowth - 1f) * 100f:0}%; derrubá-la custa {ForestRules.FellAncientSapling}";
                strip.Add(plant);
            }
            return strip;
        }

        VisualElement SheetDruid(EntityManager em, Entity v)
        {
            if (!em.HasComponent<Druid>(v)) return null;
            Druid d = em.GetComponentData<Druid>(v);
            bool night = em.GetComponentData<WorldTime>(Colony.Ensure(em)).IsNight;
            var strip = Cozy.Row(4);
            strip.name = "sheet-druid";
            strip.style.marginTop = 8;
            strip.style.flexWrap = Wrap.Wrap;
            strip.style.alignItems = Align.Center;
            strip.Add(Cozy.Chip($"Vigor {d.Vigor:0}", d.Vigor < ForestRules.CalmCost ? Cozy.ChipKind.Alarm : Cozy.ChipKind.Good));
            if (d.Form != DruidForm.Human) strip.Add(Cozy.Chip($"forma de {Druids.FormName(d.Form)} · −{Druids.PerHour(d.Form):0} por hora", Cozy.ChipKind.Honey));
            if (d.Silenced) strip.Add(Cozy.Chip(d.GroveLost ? "calado: a muda ancestral caiu" : $"calado até Favor {ForestRules.FriendlyFrom}", Cozy.ChipKind.Alarm));
            float3 at = em.GetComponentData<VillagerBody>(v).Position;
            if (!d.Silenced && d.Form == DruidForm.Human)
                strip.Add(Cozy.Chip(Druids.Renews(em, at) ? $"+{ForestRules.VigorPerHour:0} por hora aqui" : "o Vigor não se refaz aqui", Cozy.ChipKind.Info));
            foreach (DruidPower p in new[] { DruidPower.Wolf, DruidPower.Bear, DruidPower.Deer, DruidPower.Owl, DruidPower.Grow, DruidPower.Calm, DruidPower.HealLand, DruidPower.Human })
            {
                if (p == DruidPower.Human && d.Form == DruidForm.Human) continue;
                DruidPower which = p;
                string label = p == DruidPower.Human ? Druids.PowerName(p) : $"{Druids.PowerName(p)} · {Druids.Cost(p):0}";
                string why = Druids.Cannot(em, v, p, night);
                Button b = Cozy.Btn(label, () =>
                {
                    Entity target = Entity.Null;
                    int3 cell = Em.GetComponentData<VillagerBody>(v).Feet;
                    if (which == DruidPower.Grow) target = NearestField(Em, Em.GetComponentData<VillagerBody>(v).Position);
                    if (which == DruidPower.Calm) target = NearestBeast(Em, Em.GetComponentData<VillagerBody>(v).Position);
                    if (which == DruidPower.Owl) cell = int3.zero; // a coruja voa para onde for mandada (ordem de mover)
                    if (!Druids.Order(Em, v, which, target, cell, out string no)) ColonyLog.Post(Em, $"{Druids.PowerName(which)} recusada: {no}.", MessageKind.Work, null, v);
                    RenderWindow();
                }, why == null ? Cozy.BtnKind.Secondary : Cozy.BtnKind.Ghost, small: true);
                b.tooltip = why ?? Druids.Effect(p);
                strip.Add(b);
            }
            Button fight = Cozy.Btn(d.AutoFight ? "Lobo no ataque: sim" : "Lobo no ataque: não", () =>
            {
                Druid x = Em.GetComponentData<Druid>(v);
                x.AutoFight = !x.AutoFight;
                Em.SetComponentData(v, x);
                RenderWindow();
            }, Cozy.BtnKind.Ghost, small: true);
            Button grow = Cozy.Btn(d.AutoGrow ? $"Crescer acima de {ForestRules.AutoGrowAbove:0}: sim" : $"Crescer acima de {ForestRules.AutoGrowAbove:0}: não", () =>
            {
                Druid x = Em.GetComponentData<Druid>(v);
                x.AutoGrow = !x.AutoGrow;
                Em.SetComponentData(v, x);
                RenderWindow();
            }, Cozy.BtnKind.Ghost, small: true);
            strip.Add(fight);
            strip.Add(grow);
            return strip;
        }

        static Entity NearestField(EntityManager em, float3 at)
        {
            using var q = em.CreateEntityQuery(typeof(Field));
            using var all = q.ToEntityArray(Allocator.Temp);
            Entity best = Entity.Null;
            float bestD = float.MaxValue;
            foreach (Entity f in all)
            {
                float d = math.distancesq(((float3)em.GetComponentData<Field>(f).Min).xz, at.xz);
                if (d < bestD) { bestD = d; best = f; }
            }
            return best;
        }

        /// <summary>O bicho selvagem que ataca mais perto (a até 30 blocos), ou o mais perto.</summary>
        static Entity NearestBeast(EntityManager em, float3 at)
        {
            using var q = em.CreateEntityQuery(typeof(WildAnimal));
            using var all = q.ToEntityArray(Allocator.Temp);
            Entity best = Entity.Null;
            float bestD = 30f * 30f;
            foreach (Entity e in all)
            {
                WildAnimal a = em.GetComponentData<WildAnimal>(e);
                if (a.Tamed || a.Health <= 0f) continue;
                float d = math.distancesq(a.Position, at) - (a.State == WildAnimalState.Hunt ? 400f : 0f);
                if (d < bestD) { bestD = d; best = e; }
            }
            return best;
        }
    }
}
