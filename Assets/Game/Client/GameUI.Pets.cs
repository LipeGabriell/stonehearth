using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// EXTRA-3, o mínimo de tela (a ficha inteira é de outro lote): na ficha do aldeão, os mascotes
    /// com o estado e o botão de adotar de cada espécie (o custo, ou o motivo do bloqueio); na ficha do
    /// bicho, o mascote (dono, estado, comida, vida, Soltar) e o Adotar do bicho selvagem.
    /// </summary>
    public partial class GameUI
    {
        static readonly List<Entity> s_petList = new List<Entity>();

        /// <summary>Ficha do aldeão: um chip por mascote e o Adotar.</summary>
        void PetActions(EntityManager em, Entity self, Hearth.Village.Villager villager, System.Action<VisualElement> action)
        {
            int today = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Day;
            Pets.Of(em, villager.Id, s_petList);
            foreach (Entity pet in s_petList)
            {
                WildAnimal a = em.GetComponentData<WildAnimal>(pet);
                PetSpecies s = Pets.SpeciesOf(a);
                Entity target = pet;
                VisualElement chip = Cozy.Chip($"{Pets.NameOf(a)} · {Pets.StateWord(em, a, today)}", Pets.Hungry(a, today) ? Cozy.ChipKind.Outline : Cozy.ChipKind.Plain,
                    "icons/coelho", Pets.Hungry(a, today) ? Cozy.Telha : Cozy.Creme);
                chip.tooltip = $"{s?.Name}: brincar +{s?.PlayMood} · sono +{(s?.SleepBonus ?? 0f) * 100f:0}% · luto −{s?.MourningCutDays:0} dia";
                chip.RegisterCallback<ClickEvent>(_ => OpenWildAnimal(target));
                action(chip);
            }
            // Uma ordem de adotar em andamento: cancelar.
            Entity adopting = Entity.Null;
            using (var q = em.CreateEntityQuery(typeof(WildAnimal)))
            using (var all = q.ToEntityArray(Unity.Collections.Allocator.Temp))
                foreach (Entity e in all)
                {
                    WildAnimal w = em.GetComponentData<WildAnimal>(e);
                    if (w.AdoptBy == villager.Id && w.Taming && !w.Tamed) adopting = e;
                }
            if (adopting != Entity.Null)
            {
                Entity animal = adopting;
                action(Cozy.Btn("Cancelar adoção", () => { Pets.CancelAdopt(Em, animal); RenderWindow(); }, Cozy.BtnKind.Ghost, "icons/coelho", small: true, iconTint: Cozy.Creme));
                return;
            }
            foreach (PetSpecies s in PetRules.Species)
            {
                if (!s.On) continue;
                if (s.Adopter == PetAdopter.Trapper && villager.Profession != Profession.Trapper) continue;
                string why = Pets.AdoptBlocked(em, self, s.Id, out _);
                // Só a espécie à vista; e, sem nenhuma, o motivo de uma (a primeira) para não sumir o botão.
                if (why != null && why.EndsWith("à vista") && s.Id != PetSpeciesId.Rabbit) continue;
                PetSpeciesId chosen = s.Id;
                Button adopt = Cozy.Btn($"Adotar {s.Name}", () =>
                {
                    if (!Pets.RequestAdopt(Em, self, chosen, out string blocked) && ToolController.Instance != null)
                        ToolController.Instance.Message = "Não deu para adotar: " + blocked + ".";
                    RenderWindow();
                }, Cozy.BtnKind.Ghost, "icons/coelho", small: true, iconTint: Cozy.Creme);
                adopt.SetEnabled(why == null);
                adopt.tooltip = why ?? Pets.FoodName(s);
                action(adopt);
            }
        }

        /// <summary>A ficha do bicho quando ele é mascote.</summary>
        void PetWindow(Entity target, WildAnimal a)
        {
            EntityManager em = Em;
            int today = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Day;
            PetSpecies s = Pets.SpeciesOf(a);
            Entity owner = a.KeeperId != 0 ? ColonyLog.Find(em, a.KeeperId) : Entity.Null;
            bool hungry = Pets.Hungry(a, today);
            ObjectIdentity(Pets.NameOf(a), AnimalPortrait(s?.Art ?? "rabbit"), Pets.StateWord(em, a, today), hungry || a.PetState == (byte)PetState.Flee);
            if (owner != Entity.Null && em.Exists(owner))
            {
                Entity who = owner;
                Button ownerButton = Cozy.Btn(em.GetComponentData<Hearth.Village.Villager>(owner).Name.ToString(), () => OpenSheet(who), Cozy.BtnKind.Ghost, small: true);
                Add(ownerButton);
            }
            if (s != null)
            {
                int days = Pets.DaysToEat(a, today);
                string food = s.Food == PetFood.Meat ? "carne" : "comida vegetal";
                if (!hungry) Add(Cozy.Txt($"Come em {days} {(days == 1 ? "dia" : "dias")} · {food}", 13f, Cozy.Creme));
                else
                {
                    bool stock = Pets.FoodIn(s, Settlements.Stock(em, owner != Entity.Null && em.Exists(owner) ? Lives.HomeEntity(em, owner) : Colony.Ensure(em)), out _);
                    int left = s.EatEveryDays + PetRules.LeaveAfterDays - (today - a.FedDay);
                    Add(Cozy.Txt(stock ? $"Com fome · vai embora em {left} {(left == 1 ? "dia" : "dias")}" : $"Com fome · sem {food} no estoque", 13f, Cozy.Telha));
                }
            }
            Add(Cozy.Text($"Vida  {Mathf.CeilToInt(a.Health)}/{a.MaxHealth:0}", 14f, Cozy.Creme));
            Add(Cozy.Meter(a.Health / Mathf.Max(1f, a.MaxHealth), Cozy.Mel, 8f, 180f));
            Button release = Cozy.Button("Soltar", () => { Pets.Release(Em, target); CloseWindow(); }, Cozy.CreamDark, 14f);
            release.style.marginTop = 10;
            Add(release);
        }

        /// <summary>A ficha do bicho selvagem: Adotar, por quem pode (sem mascote primeiro).</summary>
        void WildAdoptRow(Entity target, WildAnimal a)
        {
            PetSpecies s = PetRules.For(a);
            if (s == null || a.Tamed || a.Taming || a.Marked) return;
            string why = Pets.AdopterFor(Em, target, out Entity adopter);
            Button adopt = Cozy.Button(adopter != Entity.Null ? $"Adotar · {Em.GetComponentData<Hearth.Village.Villager>(adopter).Name}" : "Adotar", () =>
            {
                if (!Pets.RequestAdoptOf(Em, target, out string blocked) && ToolController.Instance != null)
                    ToolController.Instance.Message = "Não deu para adotar: " + blocked + ".";
                RenderWindow();
            }, Cozy.Honey, 14f);
            adopt.SetEnabled(why == null);
            adopt.tooltip = why ?? Pets.FoodName(s);
            adopt.style.marginTop = 6;
            Add(adopt);
        }
    }
}
