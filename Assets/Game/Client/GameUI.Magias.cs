using System.Collections.Generic;
using Hearth.Fighting;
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
    /// EXTRA-13: a aba Magias da ficha, só do Druida e do Mago de Fogo (a energia, a reserva, a experiência e
    /// uma linha por magia com o custo, a recarga, o modo e Usar), os botões de ordem no cartão de quem está
    /// selecionado, e a mira: o alcance e a área no chão antes do clique, em vermelho o que vai queimar.
    /// </summary>
    public partial class GameUI
    {
        const string SheetSpells = "Magias";

        static readonly string[] SpellModeNames = { "Automático", "Sob comando", "Desativado" };
        static readonly SpellMode[] SpellModeOrder = { SpellMode.Auto, SpellMode.Command, SpellMode.Off };

        static bool HasSpells(EntityManager em, Entity v) => Spells.Casts(em, v);

        static Profession SpellTrade(EntityManager em, Entity v) => FireMage.Is(em, v) ? Profession.FireMage : Profession.Druid;

        // ------------------------------------------------------------------ a aba

        VisualElement SheetSpellsTab(EntityManager em, Entity v, in Villager villager)
        {
            var tab = Cozy.Column();
            tab.name = "ficha-magias";
            tab.style.marginBottom = -14; // como as colunas da aba Vida
            tab.style.height = SheetHeight(); // a energia e a reserva ficam; só a lista rola
            tab.Add(SpellEnergy(em, v, villager));
            double now = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;
            VisualElement box = SheetBox(null, "ficha-magias-lista");
            var table = new Cozy.Tabela(new[] { "", "", "", "" }, new[] { 0f, 104f, 386f, 78f });
            table[0].style.display = DisplayStyle.None; // as linhas se explicam sozinhas
            foreach (SpellDef d in Spells.All)
                if (d.Trade == SpellTrade(em, v) && !Spells.IsHeld(d.Spell)) SpellRow(em, v, d, now, table);
            box.style.flexShrink = 1;
            box.style.minHeight = 0;
            box.style.marginBottom = 0;
            var view = new ScrollView(ScrollViewMode.Vertical) { name = "magias-rolagem-" + villager.Id }; // a janela repõe a rolagem pelo nome: cada um com a sua
            view.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            Cozy.StyleScroll(view);
            view.style.flexShrink = 1;
            view.style.minHeight = 0;
            table.style.flexShrink = 0;
            foreach (VisualElement line in table.Children()) line.style.flexShrink = 0;
            view.Add(table);
            box.Add(view);
            tab.Add(box);
            return tab;
        }

        /// <summary>Em cima: quanto tem de Vigor ou Brasa e se ela se refaz ali, a reserva do automático e a experiência.</summary>
        VisualElement SpellEnergy(EntityManager em, Entity v, in Villager villager)
        {
            bool mage = FireMage.Is(em, v);
            Entity self = v;
            VisualElement box = SheetBox(null, "ficha-magias-energia");
            var row = Cozy.Row(0);
            row.style.marginTop = 4;
            row.style.marginBottom = 0;
            row.style.alignItems = Align.FlexStart;
            box.Add(row);

            VisualElement Part(string title, string value, float share, Color color, string note, Color noteColor, string name)
            {
                var part = Cozy.Column();
                part.name = name;
                part.style.flexGrow = 1;
                part.style.flexShrink = 1;
                part.style.flexBasis = 0;
                part.style.marginRight = 26;
                var head = Cozy.Row(0);
                head.style.marginBottom = 3;
                Label t = Cozy.Txt(title, 15f);
                t.style.flexGrow = 1;
                head.Add(t);
                head.Add(Cozy.Txt(value, 15f));
                part.Add(head);
                part.Add(Cozy.Medida(share, color, 9f));
                if (note != null)
                {
                    Label n = Cozy.Txt(note, 14f, noteColor, wrap: true);
                    n.style.marginTop = 4;
                    part.Add(n);
                }
                row.Add(part);
                return part;
            }

            float energy = Spells.Energy(em, v);
            if (mage)
            {
                float refill = FireMages.RefillPerHour(em, v);
                Part("Brasa", $"{energy:0} / {MageRules.MaxBrasa:0}", energy / MageRules.MaxBrasa, Cozy.Falta,
                    refill > 0f ? $"+{refill:0} por hora aqui" : $"Só se refaz a até {MageRules.RefillReach:0} blocos de lava ou do altar", refill > 0f ? Cozy.Ganho : Cozy.CremeSuave, "magias-energia");
            }
            else
            {
                Druid d = em.GetComponentData<Druid>(v);
                bool renews = Druids.Renews(em, em.GetComponentData<VillagerBody>(v).Position);
                string note = d.Silenced ? (d.GroveLost ? "Sem o dom: a muda ancestral caiu" : $"Sem o dom até o Favor voltar a {ForestRules.FriendlyFrom}")
                    : d.Form != DruidForm.Human ? $"Em forma de {Druids.FormName(d.Form)}, gasta {Druids.PerHour(d.Form):0} por hora"
                    : renews ? $"+{ForestRules.VigorPerHour:0} por hora aqui" : "Só se refaz na floresta ancestral ou num bosque do druida";
                Part("Vigor", $"{energy:0} / {ForestRules.VigorMax:0}", energy / ForestRules.VigorMax, Cozy.Hex(0xA8CF6C), note,
                    d.Silenced ? Cozy.Falta : d.Form == DruidForm.Human && renews ? Cozy.Ganho : Cozy.CremeSuave, "magias-energia");
            }

            int xp = villager.Experience, next = TradeLevels.Next(xp);
            Part(Capital(Professions.LevelName(xp)), next > 0 ? $"{xp} / {next} XP" : $"{xp} XP", next > 0 ? xp / (float)next : 1f, Cozy.MedidaMel, null, Cozy.CremeSuave, "magias-experiencia");

            // A reserva: um passo por clique.
            Spellbook book = Spells.Book(em, v);
            var reserve = Cozy.Column();
            reserve.style.flexShrink = 0;
            Label title = Cozy.Txt("Reserva", 15f);
            title.style.marginBottom = 3;
            reserve.Add(title);
            var steps = Cozy.Row(0);
            steps.style.marginBottom = 0;
            Button Step(string name, Cozy.Sinal sign, float by, bool on)
            {
                Button b = Cozy.BotaoGuia("", () => { if (Em.Exists(self)) Spells.SetReserve(Em, self, Spells.Book(Em, self).Reserve + by); RenderWindow(); }, altura: 32f, ligado: on);
                b.Add(Cozy.Simbolo(sign, Cozy.Creme, 11f));
                b.name = name;
                return b;
            }
            steps.Add(Step("magias-reserva-menos", Cozy.Sinal.Esquerda, -Spells.ReserveStep, book.Reserve > 0f));
            Label amount = Cozy.Txt($"{book.Reserve:0}", 17f);
            amount.name = "magias-reserva";
            amount.style.width = 44;
            amount.style.unityTextAlign = TextAnchor.MiddleCenter;
            steps.Add(amount);
            steps.Add(Step("magias-reserva-mais", Cozy.Sinal.Direita, Spells.ReserveStep, book.Reserve < Spells.MostReserve));
            reserve.Add(steps);
            reserve.tooltip = $"No automático, nenhuma magia deixa {(mage ? "a Brasa" : "o Vigor")} abaixo disto.";
            reserve.pickingMode = PickingMode.Position;
            row.Add(reserve);

            if (!mage && em.GetComponentData<Druid>(v).Form != DruidForm.Human)
            {
                Button human = Cozy.BotaoGuia("Voltar a ser gente", () => { UseSpell(self, DruidPower.Human); RenderWindow(); }, altura: 36f);
                human.name = "magias-voltar-gente";
                human.style.marginLeft = 26;
                human.style.alignSelf = Align.Center;
                row.Add(human);
            }
            return box;
        }

        void SpellRow(EntityManager em, Entity v, in SpellDef d, double now, Cozy.Tabela table)
        {
            Entity self = v;
            Spell spell = d.Spell;
            bool known = Spells.Knows(em, v, spell);
            SpellMode mode = Spells.Mode(em, v, spell);
            double left = Spells.Left(em, v, spell, now);

            // O que já sabe tem o efeito embaixo do nome; o que falta, só o que o libera, no lugar do modo.
            Label note = Cozy.Txt(!known ? "Pede " + TradeLevels.Name(d.Level) + (d.Special ? " e ter visto o dragão no ninho" : "")
                : left > 0 ? "Recarrega em " + WaitText(em, left) : SpellEffect(em, spell), 14f, known && left > 0 ? Cozy.Mel : Cozy.CremeSuave);
            note.name = "magia-nota-" + spell;
            var what = Cozy.Row(0);
            what.style.marginBottom = 0;
            what.style.flexGrow = 1;
            VisualElement icon = SpellIcon(spell, 30f);
            icon.style.marginRight = 11;
            what.Add(icon);
            var text = Cozy.Column();
            text.Add(Cozy.Txt(d.Name, 16f));
            if (known) { note.style.marginTop = -4; text.Add(note); }
            what.Add(text);

            VisualElement picker = known ? null : note;
            Button use = null;
            if (known)
            {
                picker = Cozy.Seletor(SpellModeNames, System.Array.IndexOf(SpellModeOrder, mode), i =>
                {
                    if (Em.Exists(self)) Spells.SetMode(Em, self, spell, SpellModeOrder[i]);
                    RenderWindow();
                });
                for (int i = 0; i < picker.childCount; i++) picker[i].style.height = 34;
                for (int i = 0; i < picker.childCount; i++) picker[i].name = $"magia-{spell}-{SpellModeOrder[i]}";
                string why = SpellRefused(em, v, spell, now);
                use = Cozy.BotaoGuia("Usar", () => BeginSpell(self, spell), altura: 34f, ligado: why == null, tamanho: 15f);
                use.name = "magia-usar-" + spell;
                use.tooltip = why == null ? null : Capital(why) + ".";
            }
            VisualElement row = table.Linha(what, Cozy.Txt($"{d.Cost:0} de {(d.Trade == Profession.FireMage ? "Brasa" : "Vigor")}", 15f), picker, use);
            row.name = "magia-" + spell;
            row.style.paddingTop = row.style.paddingBottom = 0;
            row.style.minHeight = known ? 40 : 36;
            if (!known) row.style.opacity = 0.5f;
        }

        /// <summary>Por que não dá para usar agora (null: dá).</summary>
        static string SpellRefused(EntityManager em, Entity v, Spell spell, double now)
        {
            if (em.HasComponent<Druid>(v)) return Druids.Cannot(em, v, Spells.DruidPowerOf(spell), em.GetComponentData<WorldTime>(Colony.Ensure(em)).IsNight);
            return VillagerSystem.CanDirect(em, v) ? Spells.Cannot(em, v, spell, now) : "não pode agora";
        }

        static string WaitText(EntityManager em, double left)
        {
            double hour = WorldTime.DayLength / 24.0;
            if (left >= WorldTime.DayLength) { int days = (int)math.ceil(left / WorldTime.DayLength); return days == 1 ? "1 dia" : days + " dias"; }
            if (left >= hour) return (int)math.ceil(left / hour) + " h";
            return (int)math.ceil(left / CombatClock.Rate(em)) + " s";
        }

        static VisualElement SpellIcon(Spell spell, float size)
        {
            string animal = spell switch { Spell.WolfForm => "wolf", Spell.BearForm => "bear", Spell.DeerForm => "deer", Spell.OwlForm => "fauna/owl_a", _ => null };
            if (animal != null)
            {
                var face = new VisualElement();
                face.style.width = face.style.height = size;
                face.style.flexShrink = 0;
                face.style.backgroundImage = VoxPortrait.Animal(animal);
                return face;
            }
            return Cozy.Icon("uiicons/" + spell switch
            {
                Spell.Grow => "sapling",
                Spell.Calm => "coelho",
                Spell.HealLand => "folha",
                Spell.Fireball => "campfire",
                Spell.FireWall => "forno",
                Spell.CoolLava => "neve",
                Spell.FireLance => "raio",
                Spell.EmberStep => "dir",
                Spell.Roots => "cadeado",
                Spell.Flock => "galinha",
                Spell.Thorns => "cerca",
                Spell.OakSkin => "wood",
                Spell.AshAegis => "parede",
                Spell.ForgeHeart => "hammer",
                Spell.SpiritPack => "people",
                Spell.Tempest => "tempestade",
                Spell.Phoenix => "sol",
                Spell.CallLava => "gota",
                _ => "lua",
            }, spell == Spell.CallLava ? Cozy.Hex(0xF27A2A) : Color.white, size);
        }

        /// <summary>O que a magia dá, com os números, numa linha.</summary>
        static string SpellEffect(EntityManager em, Spell spell) => spell switch
        {
            Spell.Grow => $"Um estágio em {ForestRules.GrowCells} blocos, ou uma muda vira árvore",
            Spell.Calm => $"O animal larga o ataque e vai embora por {ForestRules.CalmSeconds / CombatClock.Rate(em):0} s",
            Spell.WolfForm => $"Ataque {ForestRules.WolfAttack:0}, vida ×{ForestRules.WolfHealth:0.#}, passo ×{ForestRules.WolfWalk:0.#}; gasta {ForestRules.WolfPerHour:0} por hora",
            Spell.BearForm => $"Ataque {ForestRules.BearAttack:0}, defesa {ForestRules.BearDefense:0}, vida ×{ForestRules.BearHealth:0.#}, passo ×{ForestRules.BearWalk:0.#}; {ForestRules.BearPerHour:0} por hora",
            Spell.DeerForm => $"Passo ×{ForestRules.DeerWalk:0.#}, sem lutar; gasta {ForestRules.DeerPerHour:0} por hora",
            Spell.OwlForm => $"Voa de noite e mostra o que vê; gasta {ForestRules.OwlPerHour:0} por hora",
            Spell.HealLand => $"Raio {ForestRules.HealLandRadius:0} da mancha fica são por {ForestRules.HealLandDays:0} dias",
            Spell.Fireball => $"{MageRules.BallDamage:0} de dano a até {MageRules.BallReach:0} blocos, e queima madeira",
            Spell.FireLance => $"{SpellTargets.Power * FireSpells.LanceWeight:0} de dano em todos numa linha de {FireSpells.LanceReach:0} blocos",
            Spell.EmberStep => $"Some e reaparece a até {FireSpells.StepReach:0} blocos, sem atravessar parede",
            Spell.Roots => $"{SpellTargets.Power * DruidSpells.RootsWeight:0} de dano e prende por {DruidSpells.RootsSeconds:0} s em raio {DruidSpells.RootsRadius:0}; chefe fica lento",
            Spell.Flock => $"Por {DruidSpells.FlockSeconds:0} s o alvo erra, anda a {DruidSpells.FlockPace * 100f:0}% e perde {SpellTargets.Power * DruidSpells.FlockWeight:0.#} por segundo",
            Spell.Thorns => $"{MageRules.WallLength} blocos por {DruidSpells.ThornSeconds:0} s; barra os orcs e fere quem encosta",
            Spell.OakSkin => $"Defesa +{DruidSpells.OakDefense:0} por {DruidSpells.OakSeconds:0} s; não soma com a poção pele de pedra",
            Spell.AshAegis => $"Segura {FireSpells.AegisCharges} tiros ou dura {FireSpells.AegisSeconds:0} s; uma pedra gasta tudo",
            Spell.ForgeHeart => $"Forja {FireSpells.HeartFaster * 100f:0}% mais rápida e metade do combustível por {FireSpells.HeartHours:0} h",
            Spell.SpiritPack => $"{WildSpells.PackWolves} lobos espirituais lutam por {WildSpells.PackSeconds:0} s",
            Spell.Tempest => $"{WildSpells.StormSeconds:0} s em raio {WildSpells.StormRadius:0}: {SpellTargets.Power * WildSpells.StormWeight:0} de dano a cada {WildSpells.StormEvery:0.#} s; apaga o fogo",
            Spell.Phoenix => $"{SpellTargets.Power * FireSpells.PhoenixWeight:0} de dano em {FireSpells.PhoenixReach:0} × {FireSpells.PhoenixHalf * 2f:0}; onde ela some, cura {FireSpells.PhoenixHealShare * 100f:0}% da vida",
            Spell.FireWall => $"{MageRules.WallLength} blocos por {MageRules.WallSeconds / CombatClock.Rate(em):0} s; quem passa perde {MageRules.WallHurt * 100f:0}% da vida",
            Spell.CoolLava => $"A lava vira basalto num raio de {MageRules.CoolRadius}",
            Spell.CallLava => $"Acorda uma boca de lava a até {MageRules.CallReach:0} blocos por {MageRules.CallDays:0} dia",
            Spell.CalmDragon => $"No ninho, Ira −{DragonRules.IreCalm:0}; irado, o dragão ataca o Mago",
            _ => "",
        };

        // ------------------------------------------------------------------ usar

        Entity _spellBy;
        Spell _spellArmed;
        /// <summary>A faixa da Fênix já escolhida; falta o lugar da cura.</summary>
        int3? _phoenixLine;

        public bool SpellArmed => _spellBy != Entity.Null && Em.Exists(_spellBy);

        static bool NeedsTarget(Spell s) => s is Spell.Grow or Spell.Calm or Spell.HealLand or Spell.Fireball or Spell.FireWall or Spell.CoolLava or Spell.CallLava or Spell.FireLance or Spell.EmberStep
            or Spell.Roots or Spell.Flock or Spell.OakSkin or Spell.Thorns or Spell.AshAegis or Spell.ForgeHeart or Spell.SpiritPack or Spell.Tempest or Spell.Phoenix;

        /// <summary>Usar: as de alvo fecham a ficha e esperam o clique; as outras saem na hora.</summary>
        void BeginSpell(Entity v, Spell spell)
        {
            if (!Em.Exists(v)) return;
            if (!NeedsTarget(spell))
            {
                if (spell == Spell.CalmDragon)
                {
                    if (!FireMages.Order(Em, v, MagePower.Calm, Em.GetComponentData<VillagerBody>(v).Feet, Entity.Null, out string why)) SpellSays(spell, why);
                }
                else UseSpell(v, Spells.DruidPowerOf(spell));
                RenderWindow();
                return;
            }
            _spellBy = v;
            _spellArmed = spell;
            _phoenixLine = null;
            CloseWindow();
            if (ToolController.Instance == null) return;
            ToolController.Instance.SetTool(Tool.Select);
            ToolController.Instance.Message = Spells.Def(spell).Name + ": clique no alvo. Botão direito cancela.";
        }

        void UseSpell(Entity v, DruidPower power)
        {
            if (!Druids.Order(Em, v, power, Entity.Null, int3.zero, out string why)) SpellSays(Spells.Of(power), why);
        }

        void SpellSays(Spell spell, string why)
        {
            if (ToolController.Instance != null) ToolController.Instance.Message = $"{Spells.Def(spell).Name}: {why}.";
        }

        /// <summary>O botão direito e o Esc largam a mira. True: havia uma.</summary>
        public bool CancelSpell()
        {
            if (!SpellArmed) return false;
            _spellBy = Entity.Null;
            if (ToolController.Instance != null) ToolController.Instance.Message = "";
            return true;
        }

        /// <summary>O clique com uma magia na mão: o alvo. True quando o clique foi usado.</summary>
        public bool TrySpellTarget(EntityManager em, Ray ray, bool hasCell, int3 cell)
        {
            if (!SpellArmed) return false;
            Entity target = SpellTargetUnder(em, _spellArmed, ray, hasCell, cell);
            if (target == Entity.Null && !hasCell) return true;
            if (target != Entity.Null && SpellTargetCell(em, target, out int3 at)) cell = at;
            if (_spellArmed == Spell.Phoenix)
            {
                // Dois cliques: primeiro a faixa, depois onde ela se desfaz e cura.
                if (_phoenixLine == null)
                {
                    _phoenixLine = cell;
                    Sounds.Ui("place", 0.45f);
                    if (ToolController.Instance != null) ToolController.Instance.Message = "Agora o lugar da cura. Botão direito cancela.";
                    return true;
                }
                FireSpells.SetRest(em, _spellBy, cell);
                cell = _phoenixLine.Value;
                target = Entity.Null;
                _phoenixLine = null;
            }
            bool ok = em.HasComponent<Druid>(_spellBy)
                ? Druids.Order(em, _spellBy, Spells.DruidPowerOf(_spellArmed), target, cell, out string why)
                : FireMages.Order(em, _spellBy, Spells.MagePowerOf(_spellArmed), cell, target, out why);
            if (!ok) { SpellSays(_spellArmed, why); Sounds.Ui("error", 0.45f); return true; }
            Sounds.Ui("place", 0.45f);
            CancelSpell();
            return true;
        }

        static bool SpellTargetCell(EntityManager em, Entity target, out int3 cell)
        {
            cell = default;
            if (em.HasComponent<Raider>(target)) cell = (int3)math.floor(em.GetComponentData<Raider>(target).Position);
            else if (em.HasComponent<VolcanoCreature>(target)) cell = (int3)math.floor(em.GetComponentData<VolcanoCreature>(target).Position);
            else if (em.HasComponent<WildAnimal>(target)) cell = (int3)math.floor(em.GetComponentData<WildAnimal>(target).Position);
            else if (SpellTargets.Is(em, target, out SpellTarget foe)) cell = (int3)math.floor(foe.At);
            else if (em.HasComponent<VillagerBody>(target)) cell = em.GetComponentData<VillagerBody>(target).Feet;
            else return false;
            return true;
        }

        static readonly List<SpellTarget> s_spellFoes = new List<SpellTarget>();

        /// <summary>O alvo vivo debaixo do cursor (o que a magia aceita), ou o canteiro do bloco.</summary>
        static Entity SpellTargetUnder(EntityManager em, Spell spell, Ray ray, bool hasCell, int3 cell)
        {
            Entity best = Entity.Null;
            float bestOff = 1.3f;
            void Look(Entity e, float3 at)
            {
                Vector3 to = (Vector3)at + Vector3.up - ray.origin;
                float along = Vector3.Dot(to, ray.direction);
                if (along <= 0f || ViewSlice.HidesThingAt(at.y)) return;
                float off = (to - ray.direction * along).magnitude;
                if (off < bestOff) { bestOff = off; best = e; }
            }
            if (spell is Spell.Fireball or Spell.FireLance)
            {
                using (var q = em.CreateEntityQuery(typeof(Raider)))
                using (var all = q.ToEntityArray(Allocator.Temp))
                    foreach (Entity e in all) if (em.GetComponentData<Raider>(e).Health > 0f) Look(e, em.GetComponentData<Raider>(e).Position);
                using (var q = em.CreateEntityQuery(typeof(VolcanoCreature)))
                using (var all = q.ToEntityArray(Allocator.Temp))
                    foreach (Entity e in all) if (em.GetComponentData<VolcanoCreature>(e).Health > 0f) Look(e, em.GetComponentData<VolcanoCreature>(e).Position);
            }
            else if (spell is Spell.Roots or Spell.Flock)
            {
                SpellTargets.Near(em, hasCell ? VillagerBody.Centre(cell) : (float3)ray.origin, 6f, s_spellFoes);
                foreach (SpellTarget foe in s_spellFoes) Look(foe.E, foe.At);
            }
            else if (spell is Spell.OakSkin or Spell.AshAegis)
            {
                using var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerBody));
                using var all = q.ToEntityArray(Allocator.Temp);
                foreach (Entity e in all) if (!em.GetComponentData<Villager>(e).IsTrader) Look(e, em.GetComponentData<VillagerBody>(e).Position);
            }
            else if (spell == Spell.Calm)
            {
                using var q = em.CreateEntityQuery(typeof(WildAnimal));
                using var all = q.ToEntityArray(Allocator.Temp);
                foreach (Entity e in all) if (Druids.CalmTarget(em, e) == null) Look(e, em.GetComponentData<WildAnimal>(e).Position);
            }
            else if (spell == Spell.Grow && hasCell)
            {
                using var q = em.CreateEntityQuery(typeof(Field));
                using var all = q.ToEntityArray(Allocator.Temp);
                foreach (Entity e in all)
                {
                    Field f = em.GetComponentData<Field>(e);
                    if (cell.x >= f.Min.x && cell.z >= f.Min.z && cell.x < f.Min.x + f.Size.x && cell.z < f.Min.z + f.Size.y && math.abs(cell.y - f.Min.y) <= 2) return e;
                }
            }
            return best;
        }

        // ------------------------------------------------------------------ a mira no chão

        static readonly Color SpellMark = new Color(1.9f, 1.45f, 0.55f), SpellReachMark = new Color(0.95f, 0.85f, 0.6f), SpellBurnMark = new Color(2.6f, 0.35f, 0.2f);
        static readonly List<int3> s_spellCells = new List<int3>();

        /// <summary>Todo quadro com uma magia na mão: até onde ela vai, a área no alvo e, em vermelho, o que vai queimar.</summary>
        public void DrawSpellAim(EntityManager em, Ray ray, bool hasCell, int3 cell)
        {
            if (!SpellArmed) return;
            float3 from = em.GetComponentData<VillagerBody>(_spellBy).Position;
            float reach = Spells.Def(_spellArmed).Reach;
            VoxelReader w = VoxelReader.Create(em);
            Ring(ref w, from, reach, SpellReachMark, 0.14f);
            Entity target = SpellTargetUnder(em, _spellArmed, ray, hasCell, cell);
            if (target != Entity.Null && SpellTargetCell(em, target, out int3 at)) cell = at;
            else if (!hasCell) return;
            float3 centre = VillagerBody.Centre(cell);
            switch (_spellArmed)
            {
                case Spell.Grow:
                    if (target != Entity.Null)
                    {
                        Field f = em.GetComponentData<Field>(target);
                        ZoneMarks.Rect(f.Min - new int3(0, 1, 0), f.Min + new int3(f.Size.x - 1, -1, f.Size.y - 1), Cozy.Mel);
                    }
                    else Ring(ref w, centre, 1f, SpellMark, 0.16f);
                    break;
                case Spell.HealLand: Ring(ref w, centre, ForestRules.HealLandRadius, SpellMark, 0.18f); break;
                case Spell.CoolLava: Ring(ref w, centre, MageRules.CoolRadius, SpellMark, 0.18f); break;
                case Spell.CallLava: Ring(ref w, centre, MageRules.CallReach, SpellMark, 0.18f); break;
                case Spell.Roots: Ring(ref w, centre, DruidSpells.RootsRadius, SpellMark, 0.18f); break;
                case Spell.Tempest: Ring(ref w, centre, WildSpells.StormRadius, SpellMark, 0.2f); break;
                case Spell.SpiritPack: Ring(ref w, centre, 1.5f, SpellMark, 0.18f); break;
                case Spell.ForgeHeart: Ring(ref w, centre, 1.5f, FireSpells.HeartNoTarget(em, cell) == null ? SpellMark : SpellBurnMark, 0.18f); break;
                case Spell.Flock:
                case Spell.AshAegis:
                case Spell.OakSkin: Ring(ref w, centre, 0.8f, SpellMark, 0.16f); break;
                case Spell.FireWall:
                case Spell.Thorns:
                    FireMages.WallCells(from, cell, s_spellCells);
                    foreach (int3 c in s_spellCells) CubeFx.Add((Vector3)VillagerBody.Centre(c) + Vector3.up * 0.12f, 0.5f, SpellMark, true);
                    break;
                case Spell.FireLance:
                    s_spellCells.Clear();
                    FireSpells.LanceCells(em, from, cell, s_spellCells);
                    foreach (int3 c in s_spellCells) CubeFx.Add(new Vector3(c.x + 0.5f, from.y + 0.12f, c.z + 0.5f), 0.3f, SpellMark, true);
                    break;
                case Spell.Phoenix:
                    s_spellCells.Clear();
                    FireSpells.FlightCells(from, _phoenixLine ?? cell, s_spellCells);
                    foreach (int3 c in s_spellCells) CubeFx.Add(new Vector3(c.x + 0.5f, from.y + 0.12f, c.z + 0.5f), 0.22f, SpellMark, true);
                    if (_phoenixLine != null) Ring(ref w, centre, FireSpells.PhoenixHealRadius, SpellMark, 0.18f);
                    break;
                case Spell.EmberStep:
                    Ring(ref w, centre, 0.7f, FireSpells.CannotStep(em, from, cell) == null ? SpellMark : SpellBurnMark, 0.16f);
                    break;
                default: Ring(ref w, centre, Spells.BallRadius, SpellMark, 0.18f); break;
            }
            Spells.WillBurn(em, _spellArmed, from, _phoenixLine ?? cell, s_spellCells);
            foreach (int3 c in s_spellCells) ZoneMarks.Box(c, c, Cozy.Terracotta);
            for (int i = 0; i < s_spellCells.Count && i < 60; i++) CubeFx.Add((Vector3)(float3)s_spellCells[i] + new Vector3(0.5f, 1.12f, 0.5f), 0.3f, SpellBurnMark, true);
        }

        /// <summary>Um círculo de cubinhos deitado no chão de cada coluna.</summary>
        static void Ring(ref VoxelReader w, float3 centre, float radius, Color color, float size)
        {
            int n = Mathf.Clamp(Mathf.RoundToInt(radius * 6.28f * 1.6f), 10, 90);
            for (int i = 0; i < n; i++)
            {
                float a = i * Mathf.PI * 2f / n;
                float x = centre.x + Mathf.Cos(a) * radius, z = centre.z + Mathf.Sin(a) * radius;
                int cx = Mathf.FloorToInt(x), cz = Mathf.FloorToInt(z), y = Mathf.FloorToInt(centre.y) + 4;
                for (int k = 0; k < 10 && !w.IsSolid(new int3(cx, y - 1, cz)); k++) y--;
                CubeFx.Add(new Vector3(x, y + size * 0.5f, z), size, color, true);
            }
        }

        // ------------------------------------------------------------------ no cartão de quem está selecionado

        /// <summary>Um botão por magia que ele sabe e não está desativada.</summary>
        VisualElement SpellButtons(EntityManager em, Entity v)
        {
            if (!HasSpells(em, v)) return null;
            double now = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;
            var row = Cozy.Row(0);
            row.name = "cartao-magias";
            row.style.flexWrap = Wrap.Wrap;
            row.style.marginTop = 4;
            row.style.marginBottom = 0;
            foreach (SpellDef d in Spells.All)
            {
                if (d.Trade != SpellTrade(em, v) || !Spells.Knows(em, v, d.Spell) || Spells.Mode(em, v, d.Spell) == SpellMode.Off) continue;
                Spell spell = d.Spell;
                string why = SpellRefused(em, v, spell, now);
                Button b = Cozy.BotaoGuia("", () => BeginSpell(v, spell), altura: 36f, ligado: why == null);
                b.Add(SpellIcon(spell, 24f));
                b.name = "cartao-magia-" + spell;
                b.tooltip = why == null ? $"{d.Name}: {d.Cost:0}" : $"{d.Name}: {why}";
                b.style.marginRight = b.style.marginBottom = 4;
                row.Add(b);
            }
            return row.childCount > 0 ? row : null;
        }
    }
}
