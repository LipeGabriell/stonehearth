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
    /// H4-6, provisório até o Felipe escolher entre os mockups (Dragao-A, Mago-A, Mapa-Ameacas-A):
    /// a ficha do dragão ao clicar nele (o que está fazendo, a Ira numa barra e o que a move, o
    /// território), os poderes do Mago na ficha dele (com o custo em Brasa e onde ela se refaz), o
    /// rito e o roubo do tesouro como ordens na ficha de quem as faz.
    /// </summary>
    public partial class GameUI
    {
        /// <summary>O poder escolhido que espera o clique no alvo (o Mago que o lança).</summary>
        Entity _mageArmed;
        MagePower _mageArmedPower;

        public void OpenDragon() => OpenWindow("dragao");

        /// <summary>Um clique a até 6 blocos do dragão é um clique nele.</summary>
        public static bool IsDragonUnder(EntityManager em, Ray ray)
        {
            Entity colony = Colony.Ensure(em);
            if (!em.HasComponent<DragonData>(colony)) return false;
            DragonData d = em.GetComponentData<DragonData>(colony);
            if (!d.Alive || (!d.Seen && !d.InAir)) return false;
            Vector3 p = (Vector3)d.Position + Vector3.up * 2f;
            Vector3 to = p - ray.origin;
            float along = Vector3.Dot(to, ray.direction);
            return along > 0f && (to - ray.direction * along).magnitude <= 6f;
        }

        void DragonWindow()
        {
            EntityManager em = Em;
            DragonData d = Dragon.State(em);
            _windowTitle.text = d.Set ? d.Name.ToString() : "Dragão";
            WindowIcon("icons/campfire");
            if (!d.Set) { Add(Cozy.Chip("nenhum", Cozy.ChipKind.Plain)); return; }
            var body = Cozy.Column();
            Add(body);
            var top = Cozy.Row(4);
            top.style.flexWrap = Wrap.Wrap;
            top.Add(Cozy.Chip(Dragon.StateName(d), d.Gone ? Cozy.ChipKind.Good : d.Ire >= DragonRules.AngryAt ? Cozy.ChipKind.Alarm : Cozy.ChipKind.Info));
            if (!d.Doing.IsEmpty) top.Add(Cozy.Chip(d.Doing.ToString(), Cozy.ChipKind.Plain));
            top.Add(Cozy.Chip($"vida {Mathf.RoundToInt(d.Health)} de {DragonRules.Health:0}", Cozy.ChipKind.Plain));
            // H4-6 Fúria Vulcânica: a fase e o especial em preparação (o que vem e em quanto tempo).
            if (d.Alive && d.Fury)
            {
                top.Add(Cozy.Chip("Fúria Vulcânica", Cozy.ChipKind.Alarm));
                DragonFuryState fury = DragonFury.Get(em);
                if (fury.Special != DragonSpecial.None)
                {
                    double left = fury.Ends - em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;
                    top.Add(Cozy.Chip($"{DragonFury.Name(fury.Special)} em {math.max(0.0, left):0.0} s", Cozy.ChipKind.Alarm));
                }
            }
            body.Add(top);
            if (d.Gone) return;
            // A Ira numa barra, com a marca dos 60 (irado) e dos 90 (todo dia).
            body.Add(Cozy.Txt($"Ira {Mathf.RoundToInt(d.Ire)} de {DragonRules.MaxIre:0} · irado com {DragonRules.AngryAt:0}, todo dia com {DragonRules.FuriousAt:0} · cai {DragonRules.IreFallPerDay:0} por dia", 12f));
            var bar = new VisualElement();
            bar.style.height = 10; bar.style.marginTop = 4; bar.style.marginBottom = 8;
            bar.style.backgroundColor = new Color(0.2f, 0.16f, 0.13f);
            var fill = new VisualElement();
            fill.style.width = Length.Percent(d.Ire / DragonRules.MaxIre * 100f);
            fill.style.height = 10;
            fill.style.backgroundColor = d.Ire >= DragonRules.AngryAt ? new Color(0.85f, 0.3f, 0.2f) : new Color(0.9f, 0.6f, 0.25f);
            bar.Add(fill);
            body.Add(bar);
            if (!d.LastReason.IsEmpty) body.Add(Cozy.Txt("Por último: " + d.LastReason, 11f, Cozy.CremeSuave));
            body.Add(Cozy.Txt($"Sobe: gente na cratera ou no ninho +{DragonRules.IreVisitorPerHour:0}/h · cristal ígneo +{DragonRules.IreCrystal:0} · peça do tesouro +{DragonRules.IreTreasure:0} · ferido +{DragonRules.IreWounded:0} · elemental morto +{DragonRules.IreElemental:0} · sem caça +{DragonRules.HungryIre:0}", 11f, Cozy.CremeSuave));
            body.Add(Cozy.Txt($"Cai: oferenda no poste −{DragonRules.IreOffering:0} · o Mago −{DragonRules.IreCalm:0}", 11f, Cozy.CremeSuave));
            double now = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;
            if (d.State == DragonState.Sleeping)
                body.Add(Cozy.Txt($"Próximo voo em {(d.NextFlight - now) / WorldTime.DayLength:0.0} dias", 12f));
            body.Add(Cozy.Txt($"Território: {d.Territory:0} blocos em volta do vulcão · tesouro: {Dragon.Treasure(em).Pieces} peças", 12f));
            // A oferenda: um animal do cercado amarrado no poste (o tratador leva).
            using var q = em.CreateEntityQuery(typeof(MechanicalPart));
            using var parts = q.ToEntityArray(Allocator.Temp);
            foreach (Entity post in parts)
            {
                if (em.GetComponentData<MechanicalPart>(post).Kind != PartKind.OfferingPost || em.HasComponent<OfferingTie>(post) || !MechanicsSystem.IsBuilt(em, post)) continue;
                if (Dragon.BeingLed(em, post)) { body.Add(Cozy.Chip("levando um animal ao poste", Cozy.ChipKind.Info)); break; }
                Entity post1 = post;
                body.Add(Cozy.Btn($"Amarrar um animal no poste (Ira −{DragonRules.IreOffering:0} no próximo voo)", () =>
                {
                    Entity who = NearestIdle(em, em.GetComponentData<MechanicalPart>(post1).Anchor);
                    if (who != Entity.Null) em.AddComponentData(who, new TieOrder { Post = post1 });
                    RenderWindow();
                }, Cozy.BtnKind.Secondary, small: true));
                break;
            }
        }

        static Entity NearestIdle(EntityManager em, int3 at)
        {
            using var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerBody));
            using var all = q.ToEntityArray(Allocator.Temp);
            Entity best = Entity.Null;
            float bestD = float.MaxValue;
            foreach (Entity v in all)
            {
                if (!VillagerSystem.CanDirect(em, v)) continue;
                float d = math.distance(em.GetComponentData<VillagerBody>(v).Position, (float3)at);
                if (d < bestD) { bestD = d; best = v; }
            }
            return best;
        }

        /// <summary>Na ficha: o Mago (a Brasa, onde se refaz, os poderes com o custo, a regra da lança);
        /// e, para todos, o rito no altar e tirar uma peça do tesouro, quando há.</summary>
        VisualElement SheetVolcano(EntityManager em, Entity v)
        {
            var strip = Cozy.Column();
            strip.style.marginTop = 8;
            bool any = false;
            if (FireMage.Is(em, v))
            {
                any = true;
                FireMage m = em.GetComponentData<FireMage>(v);
                var row = Cozy.Row(4);
                row.style.flexWrap = Wrap.Wrap;
                float refill = FireMages.RefillPerHour(em, v);
                row.Add(Cozy.Chip($"Brasa {Mathf.RoundToInt(m.Brasa)} de {MageRules.MaxBrasa:0}", Cozy.ChipKind.Honey));
                row.Add(Cozy.Chip(refill > 0f ? $"+{refill:0}/h aqui" : $"não se refaz aqui (a até {MageRules.RefillReach:0} de lava ou do altar)", refill > 0f ? Cozy.ChipKind.Good : Cozy.ChipKind.Alarm));
                strip.Add(row);
                var powers = Cozy.Row(4);
                powers.style.flexWrap = Wrap.Wrap;
                foreach (MagePower p in new[] { MagePower.Lance, MagePower.Wall, MagePower.Cool, MagePower.Call, MagePower.Calm })
                {
                    MagePower power = p;
                    Button b = Cozy.Btn($"{FireMages.PowerName(p)} · {FireMages.Cost(p):0}", () =>
                    {
                        _mageArmed = v;
                        _mageArmedPower = power;
                        if (ToolController.Instance != null) ToolController.Instance.Message = $"{FireMages.PowerName(power)}: clique no alvo.";
                    }, Cozy.BtnKind.Secondary, small: true);
                    b.SetEnabled(m.Brasa >= FireMages.Cost(p));
                    powers.Add(b);
                }
                strip.Add(powers);
                strip.Add(Cozy.Btn(m.AutoLance ? "Lutar com lança de fogo quando há ataque: ligado" : "Lutar com lança de fogo quando há ataque: desligado", () =>
                {
                    FireMage mm = em.GetComponentData<FireMage>(v);
                    mm.AutoLance = !mm.AutoLance;
                    em.SetComponentData(v, mm);
                    RenderWindow();
                }, Cozy.BtnKind.Ghost, small: true));
            }
            else if (em.HasComponent<RiteState>(v))
            {
                any = true;
                RiteState r = em.GetComponentData<RiteState>(v);
                double days = (em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds - r.Since) / WorldTime.DayLength;
                strip.Add(Cozy.Chip($"No rito · dia {Mathf.FloorToInt((float)days) + 1} de {MageRules.RiteDays:0}" + (r.Suited ? "" : " · sem traje: falha"), r.Suited ? Cozy.ChipKind.Honey : Cozy.ChipKind.Alarm));
            }
            else
            {
                Entity altar = Altar.Find(em);
                if (altar != Entity.Null && Altar.CanStartRite(em, altar, out _))
                {
                    any = true;
                    bool suit = Heat.Suited(em, v) || Colony.Stock(em).Get(Item.SalamanderSuit) > 0; // ele o veste antes de ir
                    strip.Add(Cozy.Btn($"Rito no altar ígneo ({MageRules.RiteDays:0} dias, {MageRules.RiteFood} de comida" + (suit ? ")" : "; sem traje, falha)"), () =>
                    {
                        if (!Altar.Order(Em, v, out string why)) ColonyLog.Post(Em, $"Rito recusado: {why}.", MessageKind.Work, null, v);
                        RenderWindow();
                    }, suit ? Cozy.BtnKind.Primary : Cozy.BtnKind.Danger, small: true));
                }
            }
            DragonData d = Dragon.State(em);
            if (d.Set && Dragon.NestKnown(em) && Dragon.Treasure(em).Pieces > 0 && !FireMage.Is(em, v))
            {
                any = true;
                string risk = d.Alive && d.State == DragonState.Sleeping ? $"; {DragonRules.WakeChance * 100f:0}% de acordá-lo" : "";
                strip.Add(Cozy.Btn($"Tirar uma peça do tesouro (Ira +{DragonRules.IreTreasure:0}{risk})", () =>
                {
                    if (!em.HasComponent<StealOrder>(v)) em.AddComponent<StealOrder>(v);
                    RenderWindow();
                }, Cozy.BtnKind.Secondary, small: true));
            }
            return any ? strip : null;
        }

        /// <summary>O clique depois de escolher um poder: o alvo. True quando o clique foi usado.</summary>
        public bool TryMageTarget(EntityManager em, int3 voxel, Entity target)
        {
            if (_mageArmed == Entity.Null || !em.Exists(_mageArmed)) { _mageArmed = Entity.Null; return false; }
            if (!FireMages.Order(em, _mageArmed, _mageArmedPower, voxel, target, out string why) && ToolController.Instance != null)
                ToolController.Instance.Message = $"{FireMages.PowerName(_mageArmedPower)}: {why}.";
            _mageArmed = Entity.Null;
            return true;
        }
    }
}
