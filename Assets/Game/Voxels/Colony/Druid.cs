using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>As formas do Druida. Salvas pelo número.</summary>
    public enum DruidForm : byte { Human, Wolf, Bear, Deer, Owl }

    /// <summary>Os poderes, cada um uma ordem dada ao Druida. Salvos pelo número.</summary>
    public enum DruidPower : byte { Human, Wolf, Bear, Deer, Owl, Grow, Calm, HealLand, Roots, OakSkin, Thorns, Flock, Pack, Storm }

    /// <summary>O Druida (H4-5, Parte C): Vigor, forma, calado, e o voo da coruja. Os modos e a reserva das
    /// magias dele estão em <see cref="Spellbook"/>.</summary>
    public struct Druid : IComponentData
    {
        public float Vigor;
        public DruidForm Form;
        /// <summary>Favor abaixo de 0: nenhum poder, Vigor parado, até o Favor voltar a 40.</summary>
        public bool Silenced;
        /// <summary>Virou bicho sozinho, no automático: passado o motivo, volta sozinho a ser gente.</summary>
        public bool AutoForm;
        /// <summary>A coruja voa até aqui.</summary>
        public float3 OwlGoal;
        public bool OwlGoing;
        /// <summary>A muda ancestral do bosque dele foi derrubada: calado até outra crescer.</summary>
        public bool GroveLost;
    }

    /// <summary>Uma ordem de poder ao Druida, com alvo (um canteiro, uma muda, um bicho, um ponto).</summary>
    public struct DruidOrder : IComponentData
    {
        public DruidPower Power;
        public Entity Target;
        public int3 Cell;
        /// <summary>Foi ele que decidiu, no automático.</summary>
        public bool Auto;
    }

    /// <summary>
    /// O Druida como regra: o Vigor que se refaz na floresta ou no bosque, as formas e o que custam,
    /// os poderes (sobre gente, bicho e planta; nunca sobre máquina, oficina ou construção), o calar
    /// e o voltar. Ganchos de luta: <see cref="Attack"/>, <see cref="DefenseOf"/>, <see cref="HealthFactor"/>.
    /// </summary>
    public static class Druids
    {
        public static bool Is(EntityManager em, Entity v) => em.Exists(v) && em.HasComponent<Druid>(v);

        public static Druid Of(EntityManager em, Entity v) => em.HasComponent<Druid>(v) ? em.GetComponentData<Druid>(v) : default;

        public static DruidForm Form(EntityManager em, Entity v) => Is(em, v) ? em.GetComponentData<Druid>(v).Form : DruidForm.Human;

        public static string FormName(DruidForm f) => f switch
        {
            DruidForm.Wolf => "lobo",
            DruidForm.Bear => "urso",
            DruidForm.Deer => "cervo",
            DruidForm.Owl => "coruja",
            _ => "gente",
        };

        public static string PowerName(DruidPower p) => p == DruidPower.Human ? "Voltar a ser gente" : Spells.Def(Spells.Of(p)).Name;

        /// <summary>O que o poder custa ao virar (ou usar).</summary>
        public static float Cost(DruidPower p) => p == DruidPower.Human ? 0f : Spells.Def(Spells.Of(p)).Cost;

        public static float PerHour(DruidForm f) => f switch
        {
            DruidForm.Wolf => ForestRules.WolfPerHour,
            DruidForm.Bear => ForestRules.BearPerHour,
            DruidForm.Deer => ForestRules.DeerPerHour,
            DruidForm.Owl => ForestRules.OwlPerHour,
            _ => 0f,
        };

        /// <summary>O efeito, numa linha (o que a ordem dá).</summary>
        public static string Effect(DruidPower p) => p switch
        {
            DruidPower.Wolf => $"ataque {ForestRules.WolfAttack:0}, passo rápido, vida ×{ForestRules.WolfHealth:0.#} · {ForestRules.WolfPerHour:0} de Vigor por hora",
            DruidPower.Bear => $"ataque {ForestRules.BearAttack:0}, defesa {ForestRules.BearDefense:0}, vida ×{ForestRules.BearHealth:0.#}, passo lento · {ForestRules.BearPerHour:0} por hora",
            DruidPower.Deer => $"passo ×{ForestRules.DeerWalk:0.#}, não luta · {ForestRules.DeerPerHour:0} por hora",
            DruidPower.Owl => $"voa por cima de tudo e mostra o que vê; só à noite · {ForestRules.OwlPerHour:0} por hora",
            DruidPower.Grow => $"canteiro de até {ForestRules.GrowCells} blocos avança um estágio; muda vira árvore",
            DruidPower.Calm => "um animal selvagem para de atacar e vai embora",
            DruidPower.HealLand => $"raio {ForestRules.HealLandRadius:0} da mancha volta a ser são por {ForestRules.HealLandDays:0} dias",
            _ => "de graça",
        };

        public static DruidForm FormOf(DruidPower p) => p switch
        {
            DruidPower.Wolf => DruidForm.Wolf,
            DruidPower.Bear => DruidForm.Bear,
            DruidPower.Deer => DruidForm.Deer,
            DruidPower.Owl => DruidForm.Owl,
            _ => DruidForm.Human,
        };

        public static bool IsForm(DruidPower p) => p is DruidPower.Wolf or DruidPower.Bear or DruidPower.Deer or DruidPower.Owl;

        // ------------------------------------------------------------------ luta

        /// <summary>Em forma de lobo ou urso, ele luta (como um lutador corpo a corpo).</summary>
        public static bool Fights(EntityManager em, Entity v) => Form(em, v) is DruidForm.Wolf or DruidForm.Bear;

        /// <summary>O ataque de quem luta: a forma do Druida, ou o do ofício.</summary>
        public static float Attack(EntityManager em, Entity v, Profession p, bool better) => Form(em, v) switch
        {
            DruidForm.Wolf => ForestRules.WolfAttack,
            DruidForm.Bear => ForestRules.BearAttack,
            _ => Combat.Armed(em, v, p, better),
        };

        public static float DefenseOf(EntityManager em, Entity v, Profession p, in Equipment gear) =>
            Form(em, v) == DruidForm.Bear ? ForestRules.BearDefense : Combat.Defense(p, gear);

        /// <summary>A vida na forma: o ferimento passa para ele na mesma proporção (lobo ×1,5, urso ×2,5).</summary>
        public static float HealthFactor(EntityManager em, Entity v) => Form(em, v) switch
        {
            DruidForm.Wolf => ForestRules.WolfHealth,
            DruidForm.Bear => ForestRules.BearHealth,
            _ => 1f,
        };

        public static float WalkFactor(EntityManager em, Entity v) => Form(em, v) switch
        {
            DruidForm.Wolf => ForestRules.WolfWalk,
            DruidForm.Bear => ForestRules.BearWalk,
            DruidForm.Deer => ForestRules.DeerWalk,
            _ => 1f,
        };

        /// <summary>Em forma de bicho não trabalha, não carrega e não usa outros poderes.</summary>
        public static bool InAnimalForm(EntityManager em, Entity v) => Form(em, v) != DruidForm.Human;

        /// <summary>Fora das formas, cura como um curandeiro (levanta quem caiu sem atadura).</summary>
        public static bool Heals(EntityManager em, Entity v) => Is(em, v) && Form(em, v) == DruidForm.Human;

        // ------------------------------------------------------------------ onde o Vigor se refaz

        /// <summary>Dentro da floresta ancestral, ou junto a um bosque do druida.</summary>
        public static bool Renews(EntityManager em, float3 at) => AncientForests.Inside(em, at) || NearGrove(em, at);

        /// <summary>A pedra de pé construída com pelo menos 6 árvores vivas a até 10 blocos, uma delas a muda ancestral crescida.</summary>
        public static bool NearGrove(EntityManager em, float3 at)
        {
            using var q = em.CreateEntityQuery(typeof(MechanicalPart));
            using var parts = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in parts)
            {
                MechanicalPart part = em.GetComponentData<MechanicalPart>(e);
                if (part.Kind != PartKind.StandingStone || !MechanicsSystem.IsBuilt(em, e)) continue;
                float3 stone = (float3)part.Anchor + 0.5f;
                if (math.distance(stone.xz, at.xz) > ForestRules.GroveReach) continue;
                if (IsGrove(em, stone)) return true;
            }
            return false;
        }

        /// <summary>Árvores vivas a até 10 blocos da pedra (as do mundo, as plantadas crescidas e as mudas
        /// ancestrais crescidas), e se uma delas é a muda ancestral crescida.</summary>
        public static bool IsGrove(EntityManager em, float3 stone)
        {
            float r2 = ForestRules.GroveReach * ForestRules.GroveReach;
            int trees = 0;
            bool ancient = false;
            Entity colony = Colony.Ensure(em);
            if (em.HasBuffer<AncientSapling>(colony))
                foreach (AncientSapling a in em.GetBuffer<AncientSapling>(colony))
                    if (a.Stage >= AncientSaplings.Grown && math.distancesq(((float3)a.Spot).xz, stone.xz) <= r2) { trees++; ancient = true; }
            if (!ancient) return false;
            var seen = new HashSet<int3>();
            if (em.HasBuffer<PlantedTree>(colony))
                foreach (PlantedTree p in em.GetBuffer<PlantedTree>(colony))
                    if (p.Stage >= 0 && math.distancesq(((float3)p.Tree.Base).xz, stone.xz) <= r2 && seen.Add(p.Tree.Base)) trees++;
            using (var q = em.CreateEntityQuery(typeof(StandingTree)))
            using (var standing = q.ToComponentDataArray<StandingTree>(Allocator.Temp))
                foreach (StandingTree t in standing)
                    if (math.distancesq(((float3)t.Site.Base).xz, stone.xz) <= r2 && seen.Add(t.Site.Base)) trees++;
            return trees >= ForestRules.GroveTrees;
        }

        // ------------------------------------------------------------------ o dom

        /// <summary>O Favor mudou: abaixo de 0 o Druida fica calado; com 40, volta.</summary>
        public static void FavorChanged(EntityManager em, int before, int after)
        {
            using var q = em.CreateEntityQuery(typeof(Druid), typeof(Villager));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in all)
            {
                Druid d = em.GetComponentData<Druid>(v);
                string name = em.GetComponentData<Villager>(v).Name.ToString();
                if (!d.Silenced && after < 0)
                {
                    d.Silenced = true;
                    d.Form = DruidForm.Human;
                    d.OwlGoing = false;
                    ColonyLog.Post(em, $"{name} ficou calado: a floresta tirou o dom (volta com Favor {ForestRules.FriendlyFrom}).", MessageKind.Danger, null, v);
                }
                else if (d.Silenced && !d.GroveLost && after >= ForestRules.FriendlyFrom)
                {
                    d.Silenced = false;
                    ColonyLog.Post(em, $"{name} voltou a ouvir a floresta: o dom voltou.", MessageKind.Goal, null, v);
                }
                em.SetComponentData(v, d);
            }
        }

        /// <summary>Por que o Druida não usa este poder agora (null: pode).</summary>
        public static string Cannot(EntityManager em, Entity v, DruidPower p, bool night)
        {
            if (!Is(em, v)) return "não é Druida";
            if (em.HasComponent<Captive>(v)) return "está preso pelos orcs";
            if (em.HasComponent<KnockedOut>(v)) return "está caído";
            Druid d = em.GetComponentData<Druid>(v);
            if (p == DruidPower.Human) return d.Form == DruidForm.Human ? "já está em forma de gente" : null;
            if (d.Silenced) return "está calado (Favor abaixo de 0)";
            if (p == DruidPower.HealLand && !Swamps.Exists(em)) return "só vale na mancha do pântano, e este mundo não tem pântano";
            if (d.Form != DruidForm.Human) return "em forma de bicho não usa outros poderes";
            if (p == DruidPower.Owl && !night) return "a coruja só voa à noite";
            return Spells.Cannot(em, v, Spells.Of(p), em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds);
        }

        /// <summary>Por que o poder não teria efeito ali (null: teria).</summary>
        public static string NoTarget(EntityManager em, DruidPower p, Entity target, int3 cell, float3 at)
        {
            switch (p)
            {
                case DruidPower.Calm:
                    return CalmTarget(em, target);
                case DruidPower.Grow:
                    return Grows(em, target) || GrowSapling(em, cell, dryRun: true) ? null : "sem lavoura crescendo nem muda ali";
                case DruidPower.HealLand:
                    return Swamps.InBlight(em, at) ? null : "ali não há mancha";
                default:
                    return DruidSpells.NoTarget(em, Spells.Of(p), target, cell, at);
            }
        }

        /// <summary>Onde está o alvo: o inimigo ou o amigo, se é alguém; senão a célula.</summary>
        static float3 PointOf(EntityManager em, Entity target, int3 cell)
        {
            if (SpellTargets.Is(em, target, out SpellTarget t)) return t.At;
            return target != Entity.Null && em.Exists(target) && em.HasComponent<VillagerBody>(target) ? em.GetComponentData<VillagerBody>(target).Position : VillagerBody.Centre(cell);
        }

        /// <summary>O canteiro tem o que crescer?</summary>
        static bool Grows(EntityManager em, Entity field)
        {
            if (field == Entity.Null || !em.Exists(field) || !em.HasBuffer<FieldCell>(field)) return false;
            foreach (FieldCell c in em.GetBuffer<FieldCell>(field, true)) if (c.Stage == CropStage.Growing) return true;
            return false;
        }

        /// <summary>A ordem do jogador: recusada com o motivo, ou guardada para ele cumprir.</summary>
        public static bool Order(EntityManager em, Entity v, DruidPower p, Entity target, int3 cell, out string why)
        {
            bool night = em.GetComponentData<WorldTime>(Colony.Ensure(em)).IsNight;
            why = Cannot(em, v, p, night);
            if (why == null) why = NoTarget(em, p, target, cell, PointOf(em, target, cell));
            if (why != null) return false;
            var order = new DruidOrder { Power = p, Target = target, Cell = cell };
            if (em.HasComponent<DruidOrder>(v)) em.SetComponentData(v, order);
            else em.AddComponentData(v, order);
            em.World.GetExistingSystemManaged<VillagerSystem>()?.RequestRecheck();
            return true;
        }

        /// <summary>Acalmar fera vale para lobo, urso, javali e os bichos selvagens; não para orc, guardião, nem domesticado.</summary>
        public static string CalmTarget(EntityManager em, Entity target)
        {
            if (target == Entity.Null || !em.Exists(target)) return "sem alvo";
            if (em.HasComponent<Raider>(target)) return "não vale para orcs";
            if (em.HasComponent<ForestCreature>(target)) return "não vale para o guardião";
            if (!em.HasComponent<WildAnimal>(target)) return "não é um animal selvagem";
            WildAnimal a = em.GetComponentData<WildAnimal>(target);
            if (a.Tamed || a.Health <= 0f) return "não é um animal selvagem";
            return null;
        }

        /// <summary>Vira a forma (o Vigor do virar sai na hora); voltar a ser gente é de graça.</summary>
        public static void Become(EntityManager em, Entity v, DruidForm form, bool auto = false)
        {
            Druid d = em.GetComponentData<Druid>(v);
            if (form != DruidForm.Human)
            {
                DruidPower p = form switch { DruidForm.Wolf => DruidPower.Wolf, DruidForm.Bear => DruidPower.Bear, DruidForm.Deer => DruidPower.Deer, _ => DruidPower.Owl };
                d.Vigor = math.max(0f, d.Vigor - Cost(p));
                // Em forma de bicho não carrega: o que leva fica no chão.
                if (em.HasComponent<Carrying>(v))
                {
                    Carrying c = em.GetComponentData<Carrying>(v);
                    if (c.Count > 0) StockpileOps.Drop(em, c.Item, c.Count, em.GetComponentData<VillagerBody>(v).Feet);
                    em.SetComponentData(v, new Carrying());
                }
            }
            DruidForm was = d.Form;
            d.Form = form;
            d.AutoForm = auto && form != DruidForm.Human;
            if (form != DruidForm.Owl) d.OwlGoing = false;
            em.SetComponentData(v, d);
            if (was == DruidForm.Owl && form != DruidForm.Owl) Land(em, v);
            ColonyLog.Post(em, $"{em.GetComponentData<Villager>(v).Name} virou {FormName(form)}.", MessageKind.Villager, null, v);
        }

        /// <summary>Parte sozinho em viagem: com a Forma de cervo no automático, vai como cervo e volta a ser gente na chegada.</summary>
        public static void TravelAsDeer(EntityManager em, Entity v)
        {
            if (!Is(em, v) || Carries(em, v) || Cannot(em, v, DruidPower.Deer, night: false) != null) return;
            if (Spells.AutoReady(em, v, Spell.DeerForm, em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds)) Become(em, v, DruidForm.Deer, auto: true);
        }

        static bool Carries(EntityManager em, Entity v) => em.HasComponent<Carrying>(v) && em.GetComponentData<Carrying>(v).Count > 0;

        /// <summary>A coruja pousa no chão firme mais perto de onde está.</summary>
        public static void Land(EntityManager em, Entity v)
        {
            VillagerBody body = em.GetComponentData<VillagerBody>(v);
            VoxelReader w = VoxelReader.Create(em);
            int2 col = (int2)math.floor(body.Position.xz);
            int y = (int)math.floor(body.Position.y);
            for (int r = 0; r <= 8; r++)
                for (int dz = -r; dz <= r; dz++)
                for (int dx = -r; dx <= r; dx++)
                {
                    if (math.max(math.abs(dx), math.abs(dz)) != r) continue;
                    if (!Nav.TryStandNear(ref w, col + new int2(dx, dz), y, 40, out int3 feet)) continue;
                    body.Position = VillagerBody.Centre(feet);
                    em.SetComponentData(v, body);
                    em.SetComponentData(v, new PathState());
                    return;
                }
        }

        /// <summary>O Vigor no tempo: refaz 10 por hora nos dois lugares, gasta na forma; a zero, volta a
        /// ser gente onde estiver. Calado: parado. A coruja ao amanhecer pousa.</summary>
        public static void Tick(EntityManager em, Entity v, float hours, bool night)
        {
            Druid d = em.GetComponentData<Druid>(v);
            if (d.Silenced || em.HasComponent<Captive>(v)) return;
            float3 at = em.GetComponentData<VillagerBody>(v).Position;
            if (d.Form == DruidForm.Human)
            {
                if (Renews(em, at)) d.Vigor = math.min(ForestRules.VigorMax, d.Vigor + ForestRules.VigorPerHour * hours);
                em.SetComponentData(v, d);
                return;
            }
            d.Vigor = math.max(0f, d.Vigor - PerHour(d.Form) * hours);
            em.SetComponentData(v, d);
            // Em forma de bicho ele aprende lutando ou viajando.
            if (em.HasComponent<OnJourney>(v) || em.HasComponent<VillagerTask>(v) && em.GetComponentData<VillagerTask>(v).Kind == TaskKind.Defend)
                Spells.Practise(em, v, hours);
            if (d.Vigor <= 0f) Become(em, v, DruidForm.Human);
            else if (d.Form == DruidForm.Owl && !night)
            {
                ColonyLog.Post(em, $"Amanheceu: a coruja de {em.GetComponentData<Villager>(v).Name} pousou.", MessageKind.Villager, null, v);
                Become(em, v, DruidForm.Human);
            }
        }

        // ------------------------------------------------------------------ poderes sobre planta e bicho

        /// <summary>Fazer crescer num canteiro: até 9 blocos que crescem avançam um estágio (o que está
        /// mais atrasado primeiro). Devolve quantos.</summary>
        public static int GrowField(EntityManager em, Entity field)
        {
            if (!em.Exists(field) || !em.HasBuffer<FieldCell>(field)) return 0;
            DynamicBuffer<FieldCell> cells = em.GetBuffer<FieldCell>(field);
            int done = 0;
            foreach (int i in MostBehind(cells))
            {
                FieldCell c = cells[i];
                c.Growth = NextStage(c.Growth);
                if (c.Growth >= 1f) { c.Growth = 1f; c.Stage = CropStage.Ripe; }
                cells[i] = c;
                done++;
            }
            return done;
        }

        /// <summary>Os blocos que a magia adianta: os que crescem, do mais atrasado ao mais adiantado (empate, pela ordem do canteiro).</summary>
        public static List<int> MostBehind(DynamicBuffer<FieldCell> cells)
        {
            var order = new List<int>();
            var growth = new List<float>(cells.Length);
            for (int i = 0; i < cells.Length; i++)
            {
                growth.Add(cells[i].Growth);
                if (cells[i].Stage == CropStage.Growing) order.Add(i);
            }
            order.Sort((x, y) => growth[x] != growth[y] ? growth[x].CompareTo(growth[y]) : x.CompareTo(y));
            if (order.Count > ForestRules.GrowCells) order.RemoveRange(ForestRules.GrowCells, order.Count - ForestRules.GrowCells);
            return order;
        }

        /// <summary>O próximo estágio da lavoura (os três desenhos: até 0,3, até 0,65, e madura em 1).</summary>
        public static float NextStage(float growth) => growth < 0.3f ? 0.3f : growth < 0.65f ? 0.65f : 1f;

        /// <summary>Fazer crescer numa muda (comum ou ancestral): vira árvore.</summary>
        public static bool GrowSapling(EntityManager em, int3 cell, bool dryRun = false)
        {
            Entity colony = Colony.Ensure(em);
            if (em.HasBuffer<PlantedTree>(colony))
            {
                DynamicBuffer<PlantedTree> trees = em.GetBuffer<PlantedTree>(colony);
                for (int i = 0; i < trees.Length; i++)
                {
                    PlantedTree t = trees[i];
                    if (math.distancesq(((float3)t.Tree.Base).xz, ((float3)cell).xz) > 4f || t.Stage >= (int)TreeSize.Large) continue;
                    if (dryRun) return true;
                    t.Days = math.max(t.Days, Saplings.LargeAfter);
                    trees[i] = t;
                    return true;
                }
            }
            if (em.HasBuffer<AncientSapling>(colony))
            {
                DynamicBuffer<AncientSapling> saplings = em.GetBuffer<AncientSapling>(colony);
                for (int i = 0; i < saplings.Length; i++)
                {
                    AncientSapling a = saplings[i];
                    if (math.distancesq(((float3)a.Spot).xz, ((float3)cell).xz) > 4f || a.Stage >= AncientSaplings.Grown) continue;
                    if (dryRun) return true;
                    a.Days = math.max(a.Days, ForestRules.SaplingGrowDays);
                    saplings[i] = a;
                    return true;
                }
            }
            return false;
        }

        /// <summary>Acalmar fera: o bicho para de atacar e vai embora; um lobo acalmado pode ser domado na hora,
        /// e o que já foi escolhido para domar chega perto de quem o acalmou e espera.</summary>
        public static void Calm(EntityManager em, Entity target, double now, float3 by = default)
        {
            WildAnimal a = em.GetComponentData<WildAnimal>(target);
            a.CalmUntil = now + ForestRules.CalmSeconds;
            a.CalmAt = a.Position;
            if (a.Kind == WildAnimalKind.Wolf && a.Taming && math.any(by != default))
                a.CalmAt = by + math.normalizesafe(a.Position - by, new float3(0f, 0f, 1f)) * CalmGap;
            a.State = WildAnimalState.Roam;
            a.NextDecision = 0;
            em.SetComponentData(target, a);
        }

        /// <summary>O lobo que vai ser domado para a tanto de quem o acalmou (blocos).</summary>
        const float CalmGap = 3.8f;

        public static bool Calmed(in WildAnimal a, double now) => now < a.CalmUntil;

        // ------------------------------------------------------------------ o rito e a morte

        /// <summary>O rito terminou: ele é Druida (deixa o ofício que tinha, recebe o cajado).</summary>
        public static void Make(EntityManager em, Entity v)
        {
            Villager who = em.GetComponentData<Villager>(v);
            // A ferramenta do ofício que ele deixa fica para outro.
            Belongings.LeaveTrade(em, v, ref who);
            who.Profession = Profession.Druid;
            who.Experience = 0;
            em.SetComponentData(v, who);
            if (em.HasComponent<VillagerBody>(v)) Pieces.Shed(em, v);
            var d = new Druid { Vigor = ForestRules.VigorStart };
            if (em.HasComponent<Druid>(v)) em.SetComponentData(v, d);
            else em.AddComponentData(v, d);
            Spells.SetBook(em, v, Spellbook.New);
        }

        // ------------------------------------------------------------------ o cajado de quem morreu

        public const byte FromTree = 1, FromStock = 2;

        /// <summary>Há um cajado à espera do próximo Druida: na árvore-mãe ou no estoque (não pede toras).</summary>
        public static bool StaffWaits(EntityManager em) =>
            AncientForests.Of(em).StaffsKept > 0 || Colony.Stock(em).Get(Hearth.Voxels.Construction.Item.DruidStaff) > 0;

        /// <summary>Um cajado caiu no chão: a floresta o chama de volta em 3 dias (StaffHome).</summary>
        public static void StaffFell(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            if (!em.HasComponent<ForestState>(colony)) return;
            ForestState s = em.GetComponentData<ForestState>(colony);
            s.StaffFellAt = em.GetComponentData<WorldTime>(colony).Seconds;
            em.SetComponentData(colony, s);
        }

        public static void KeepStaff(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            if (!em.HasComponent<ForestState>(colony)) return;
            ForestState s = em.GetComponentData<ForestState>(colony);
            s.StaffsKept++;
            em.SetComponentData(colony, s);
        }

        /// <summary>O cajado que ninguém pegou em 3 dias volta para a árvore-mãe. Recolhido, não há o que buscar.</summary>
        public static void StaffHome(EntityManager em, double now)
        {
            Entity colony = Colony.Ensure(em);
            ForestState s = em.GetComponentData<ForestState>(colony);
            if (s.StaffFellAt <= 0 || now - s.StaffFellAt < ForestRules.StaffDays * WorldTime.DayLength) return;
            using var q = em.CreateEntityQuery(typeof(GroundItem));
            using var all = q.ToEntityArray(Allocator.Temp);
            int back = 0;
            foreach (Entity e in all)
            {
                GroundItem g = em.GetComponentData<GroundItem>(e);
                if (g.Item != Hearth.Voxels.Construction.Item.DruidStaff) continue;
                if (g.ReservedBy != Entity.Null && em.Exists(g.ReservedBy)) return; // alguém já vai buscá-lo
                back += g.Count;
                em.DestroyEntity(e);
            }
            s.StaffFellAt = 0;
            s.StaffsKept = (byte)math.min(255, s.StaffsKept + back);
            em.SetComponentData(colony, s);
            if (back > 0) ColonyLog.Post(em, "O cajado do Druida voltou para a árvore-mãe, à espera do próximo.", MessageKind.Work);
        }

        /// <summary>Quantos druidas vivos (na floresta, um só).</summary>
        public static int Count(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(Druid), typeof(Villager));
            return q.CalculateEntityCount();
        }

        public static Entity Find(EntityManager em, int id)
        {
            if (id == 0) return Entity.Null;
            using var q = em.CreateEntityQuery(typeof(Villager));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in all) if (em.GetComponentData<Villager>(v).Id == id) return v;
            return Entity.Null;
        }
    }

    /// <summary>A muda ancestral plantada na vila: os quatro estágios, os blocos, a sombra e a lavoura perto.</summary>
    public static class AncientSaplings
    {
        public const int Grown = 3;

        public static int StageFor(float days) =>
            days >= ForestRules.SaplingGrowDays ? 3 : days >= ForestRules.SaplingGrowDays * 0.6f ? 2 : days >= ForestRules.SaplingGrowDays * 0.25f ? 1 : 0;

        /// <summary>A forma de cada estágio, como uma árvore ancestral pequena (sem raízes); crescida,
        /// 2 × 2 e 14 de altura.</summary>
        public static AncientTree Shape(int3 spot, int stage) => new AncientTree
        {
            Corner = spot.xz, Base = spot.y - 1,
            Trunk = (byte)(stage >= 2 ? 2 : 1),
            Height = (short)(stage switch { 0 => 1, 1 => 4, 2 => 9, _ => 14 }),
            Crown = (byte)(stage switch { 0 => 1, 1 => 2, 2 => 4, _ => 6 }),
        };

        public static void Plant(EntityManager em, int3 spot)
        {
            Entity colony = Colony.Ensure(em);
            DynamicBuffer<AncientSapling> all = em.HasBuffer<AncientSapling>(colony) ? em.GetBuffer<AncientSapling>(colony) : em.AddBuffer<AncientSapling>(colony);
            all.Add(new AncientSapling { Spot = spot, Stage = -1 });
        }

        /// <summary>Os pontos das mudas ancestrais crescidas (a sombra e a lavoura perto).</summary>
        public static NativeArray<float3> GrownSpots(EntityManager em, Allocator allocator)
        {
            Entity colony = Colony.Ensure(em);
            var list = new List<float3>();
            if (em.HasBuffer<AncientSapling>(colony))
                foreach (AncientSapling a in em.GetBuffer<AncientSapling>(colony))
                    if (a.Stage >= Grown) list.Add((float3)a.Spot + new float3(1f, 0f, 1f));
            return new NativeArray<float3>(list.ToArray(), allocator);
        }

        static readonly List<int3> s_cells = new List<int3>();

        /// <summary>Os blocos de um estágio (tronco e copa em blocos grandes).</summary>
        public static void Cells(int3 spot, int stage, List<int3> into, List<ushort> blocks)
        {
            into.Clear();
            blocks.Clear();
            AncientTree t = Shape(spot, stage);
            int r = t.Crown + 1;
            for (int y = spot.y; y <= t.Highest; y++)
            for (int z = spot.z - r; z <= spot.z + r + 1; z++)
            for (int x = spot.x - r; x <= spot.x + r + 1; x++)
            {
                var p = new int3(x, y, z);
                ushort b = AncientGrove.BlockAt(t, p, spot.y - 1);
                if (b == BlockIds.Air) continue;
                into.Add(p);
                blocks.Add(b);
            }
        }

        static readonly List<ushort> s_blocks = new List<ushort>();

        /// <summary>O tempo passa: cada muda cresce (fadas da floresta Amiga, mais depressa); um estágio novo
        /// troca os blocos. Uma crescida cujo pé sumiu foi derrubada: −30 de Favor e o Druida do bosque calado.</summary>
        public static void Grow(EntityManager em, float days, ref VoxelReader w, DynamicBuffer<VoxelEditRequest> edits)
        {
            Entity colony = Colony.Ensure(em);
            if (!em.HasBuffer<AncientSapling>(colony)) return;
            bool fairies = AncientForests.Has(em) && AncientForests.Mood(em) >= ForestMood.Friendly;
            DynamicBuffer<AncientSapling> all = em.GetBuffer<AncientSapling>(colony);
            for (int i = all.Length - 1; i >= 0; i--)
            {
                AncientSapling a = all[i];
                if (a.Stage >= 0 && w.IsLoaded(a.Spot))
                {
                    if (w.Block(a.Spot) == BlockIds.AncientWood || w.Block(a.Spot) == BlockIds.AncientLeaves) a.Standing = true;
                    else if (a.Standing)
                    {
                        bool grown = a.Stage >= Grown;
                        all.RemoveAt(i);
                        if (grown) Felled(em);
                        all = em.GetBuffer<AncientSapling>(colony);
                        continue;
                    }
                }
                a.Days += days * (fairies ? ForestRules.FairyGrowth : 1f);
                int stage = StageFor(a.Days);
                if (stage > a.Stage && w.IsLoaded(a.Spot))
                {
                    if (a.Stage >= 0)
                    {
                        Cells(a.Spot, a.Stage, s_cells, s_blocks);
                        for (int k = 0; k < s_cells.Count; k++)
                            if (w.Block(s_cells[k]) == s_blocks[k]) edits.Add(new VoxelEditRequest { Voxel = s_cells[k], Block = BlockIds.Air });
                    }
                    Cells(a.Spot, stage, s_cells, s_blocks);
                    for (int k = 0; k < s_cells.Count; k++)
                    {
                        ushort now = w.Block(s_cells[k]);
                        if (now == BlockIds.Air || now == BlockIds.AncientWood || now == BlockIds.AncientLeaves)
                            edits.Add(new VoxelEditRequest { Voxel = s_cells[k], Block = s_blocks[k] });
                    }
                    if (stage >= Grown && a.Stage < Grown)
                        ColonyLog.Post(em, "A muda ancestral cresceu: a lavoura perto dela cresce mais depressa.", MessageKind.Goal, a.Spot);
                    a.Stage = stage;
                    a.Standing = false;
                }
                all = em.GetBuffer<AncientSapling>(colony);
                all[i] = a;
            }
        }

        /// <summary>A muda ancestral crescida foi derrubada: −30, e o Druida de bosque fica calado até outra crescer.</summary>
        public static void Felled(EntityManager em)
        {
            AncientForests.Change(em, ForestRules.FellAncientSapling, "a muda ancestral foi derrubada");
            Entity colony = Colony.Ensure(em);
            bool another = false;
            if (em.HasBuffer<AncientSapling>(colony))
                foreach (AncientSapling a in em.GetBuffer<AncientSapling>(colony)) another |= a.Stage >= Grown;
            if (another) return;
            using var q = em.CreateEntityQuery(typeof(Druid), typeof(Villager));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in all)
            {
                Druid d = em.GetComponentData<Druid>(v);
                d.GroveLost = true;
                d.Silenced = true;
                d.Form = DruidForm.Human;
                em.SetComponentData(v, d);
                ColonyLog.Post(em, $"{em.GetComponentData<Villager>(v).Name} ficou calado: a muda ancestral do bosque caiu.", MessageKind.Danger, null, v);
            }
        }

        /// <summary>Outra muda ancestral cresceu: o Druida calado pelo bosque volta (se o Favor deixar).</summary>
        public static void GroveBack(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            bool grown = false;
            if (em.HasBuffer<AncientSapling>(colony))
                foreach (AncientSapling a in em.GetBuffer<AncientSapling>(colony)) grown |= a.Stage >= Grown;
            if (!grown) return;
            int favor = AncientForests.Has(em) ? AncientForests.Of(em).Favor : 0;
            using var q = em.CreateEntityQuery(typeof(Druid), typeof(Villager));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in all)
            {
                Druid d = em.GetComponentData<Druid>(v);
                if (!d.GroveLost) continue;
                d.GroveLost = false;
                if (favor >= 0) d.Silenced = false;
                em.SetComponentData(v, d);
            }
        }

        /// <summary>A muda crescida a até tantos blocos (a sombra).</summary>
        public static bool ShadeNear(EntityManager em, float3 at, float reach)
        {
            Entity colony = Colony.Ensure(em);
            if (!em.HasBuffer<AncientSapling>(colony)) return false;
            foreach (AncientSapling a in em.GetBuffer<AncientSapling>(colony))
                if (a.Stage >= Grown && math.distancesq(((float3)a.Spot).xz + 1f, at.xz) <= reach * reach) return true;
            return false;
        }

        /// <summary>A muda ancestral cujo pé é este voxel (o índice), -1 nenhuma.</summary>
        public static int At(EntityManager em, int3 foot)
        {
            Entity colony = Colony.Ensure(em);
            if (!em.HasBuffer<AncientSapling>(colony)) return -1;
            DynamicBuffer<AncientSapling> all = em.GetBuffer<AncientSapling>(colony);
            for (int i = 0; i < all.Length; i++)
            {
                int3 s = all[i].Spot;
                if (all[i].Stage >= 0 && foot.y == s.y && foot.x >= s.x && foot.x <= s.x + 1 && foot.z >= s.z && foot.z <= s.z + 1) return i;
            }
            return -1;
        }
    }
}
