using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Entities;
using Unity.Mathematics;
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

        /// <summary>O que a espécie dá ao dono.</summary>
        static string Gives(PetSpecies s) => $"Brincar com ele dá +{s.PlayMood} de ânimo. Com ele ao lado da cama, o sono rende {s.SleepBonus * 100f:0}% a mais.";

        /// <summary>Ficha do aldeão: um chip por mascote e o Adotar.</summary>
        void PetActions(EntityManager em, Entity self, Hearth.Village.Villager villager, System.Action<VisualElement> action)
        {
            int today = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Day;
            Pets.Of(em, villager.Id, s_petList);
            // Um chip só: com vários (os lobos do Caçador), a ficha de um leva às dos outros.
            PetSpecies own = null;
            if (s_petList.Count > 0)
            {
                Entity target = s_petList[0];
                bool hungry = false;
                var lines = new List<string>();
                foreach (Entity pet in s_petList)
                {
                    WildAnimal a = em.GetComponentData<WildAnimal>(pet);
                    own = Pets.SpeciesOf(a);
                    if (Pets.Hungry(a, today)) { hungry = true; target = pet; }
                    lines.Add($"{Pets.NameOf(a)}: {Pets.StateWord(em, a, today)}.");
                }
                lines.Add(Gives(own));
                string hunt = Pets.HuntLine(own, s_petList.Count);
                if (hunt != null) lines.Add(hunt);
                string label = s_petList.Count == 1 ? Pets.NameOf(em.GetComponentData<WildAnimal>(target)) : $"{s_petList.Count} mascotes";
                Button chip = Cozy.BotaoGuia(hungry ? label + ", com fome" : label, () => OpenWildAnimal(target), altura: 36f, tamanho: 15f);
                VisualElement paw = Cozy.Icon("uiicons/" + own.Id.ToString().ToLowerInvariant(), Color.white, 20f);
                paw.style.marginRight = 7;
                paw.style.flexShrink = 0;
                chip.Insert(0, paw);
                if (hungry) chip.Query<Label>().ForEach(l => l.style.color = Cozy.Falta);
                chip.name = "ficha-mascote";
                chip.tooltip = string.Join("\n", lines);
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
                action(Cozy.BotaoGuia("Cancelar adoção", () => { Pets.CancelAdopt(Em, animal); RenderWindow(); }, altura: 36f, tamanho: 15f));
                return;
            }
            foreach (PetSpecies s in PetRules.Species)
            {
                if (!s.On) continue;
                if (s.Adopter == PetAdopter.Trapper && villager.Profession != Profession.Trapper) continue;
                // Quem já tem mascote só vê o botão se ainda cabe outro da mesma espécie.
                if (own != null && (own != s || s_petList.Count >= s.PerOwner)) continue;
                string why = Pets.AdoptBlocked(em, self, s.Id, out _);
                // Só a espécie à vista; e, sem nenhuma, o motivo de uma (a primeira) para não sumir o botão.
                if (s.Id != PetSpeciesId.Rabbit && !InSight(em, self, s)) continue;
                PetSpeciesId chosen = s.Id;
                Button adopt = Cozy.BotaoGuia($"Adotar {s.OneOf}", () =>
                {
                    if (!Pets.RequestAdopt(Em, self, chosen, out string blocked) && ToolController.Instance != null)
                        ToolController.Instance.Message = blocked;
                    RenderWindow();
                }, altura: 36f, tamanho: 15f, ligado: why == null);
                adopt.name = "ficha-adotar-" + s.Id;
                adopt.tooltip = why ?? $"Gasta {Pets.FoodName(s)} do estoque.";
                action(adopt);
            }
        }

        /// <summary>Há um bicho desta espécie perto dele, para o botão aparecer?</summary>
        static bool InSight(EntityManager em, Entity self, PetSpecies s)
        {
            float3 at = em.GetComponentData<VillagerBody>(self).Position;
            using var q = em.CreateEntityQuery(typeof(WildAnimal));
            using var all = q.ToComponentDataArray<WildAnimal>(Unity.Collections.Allocator.Temp);
            foreach (WildAnimal a in all)
                if (!a.Tamed && a.Health > 0f && PetRules.For(a) == s && math.distance(a.Position, at) <= PetRules.AdoptSight) return true;
            return false;
        }

        static Label PetLine(string text, Color color)
        {
            Label line = Cozy.Txt(text, 13f, color, wrap: true);
            line.style.marginTop = 6;
            return line;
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
                Button ownerButton = Cozy.Btn($"Mascote de {em.GetComponentData<Hearth.Village.Villager>(owner).Name}", () => OpenSheet(who), Cozy.BtnKind.Ghost, small: true);
                Add(ownerButton);
            }
            if (s != null)
            {
                int days = Pets.DaysToEat(a, today);
                string food = s.Food == PetFood.Meat ? "carne" : "comida vegetal";
                if (!hungry) Add(PetLine($"Come {food} e precisa comer de novo {(days == 1 ? "amanhã" : $"em {days} dias")}.", Cozy.Creme));
                else
                {
                    bool stock = Pets.FoodIn(s, Settlements.Stock(em, owner != Entity.Null && em.Exists(owner) ? Lives.HomeEntity(em, owner) : Colony.Ensure(em)), out _);
                    int left = s.EatEveryDays + PetRules.LeaveAfterDays - (today - a.FedDay);
                    Add(PetLine(stock ? $"Vai embora em {left} {(left == 1 ? "dia" : "dias")} se não comer {food}." : $"{Pets.NoFood(s)} Vai embora em {left} {(left == 1 ? "dia" : "dias")}.", Cozy.Telha));
                }
            }
            if (s != null)
            {
                Add(PetLine(Gives(s), Cozy.Creme));
                string hunt = Pets.HuntLine(s, a.KeeperId != 0 ? Pets.Count(em, a.KeeperId, s.Id) : 1);
                if (hunt != null) Add(PetLine(hunt, Cozy.Creme));
            }
            // Os outros mascotes do mesmo dono.
            Pets.Of(em, a.KeeperId, s_petList);
            if (s_petList.Count > 1)
            {
                VisualElement others = Cozy.Row(6);
                others.style.marginTop = 8;
                foreach (Entity other in s_petList)
                {
                    if (other == target) continue;
                    Entity next = other;
                    others.Add(Cozy.Btn(Pets.NameOf(em.GetComponentData<WildAnimal>(other)), () => OpenWildAnimal(next), Cozy.BtnKind.Ghost, small: true));
                }
                Add(others);
            }
            Label life = Cozy.Text($"Vida  {Mathf.CeilToInt(a.Health)}/{a.MaxHealth:0}", 14f, Cozy.Creme);
            life.style.marginTop = 8;
            Add(life);
            Add(Cozy.Meter(a.Health / Mathf.Max(1f, a.MaxHealth), Cozy.Mel, 8f, 410f));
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
            Button adopt = Cozy.Button(adopter != Entity.Null ? $"Mandar {Em.GetComponentData<Hearth.Village.Villager>(adopter).Name} adotar" : "Adotar", () =>
            {
                if (!Pets.RequestAdoptOf(Em, target, out string blocked) && ToolController.Instance != null)
                    ToolController.Instance.Message = blocked;
                RenderWindow();
            }, Cozy.Honey, 14f);
            adopt.SetEnabled(why == null);
            adopt.style.marginTop = 6;
            Add(adopt);
            Add(PetLine(why ?? $"Gasta {Pets.FoodName(s)} do estoque.", Cozy.CremeSuave));
        }
    }
}
