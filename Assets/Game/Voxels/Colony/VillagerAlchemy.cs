using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// H4-2: quem usa as poções, sempre de corpo: anda até a dose (ou a leva consigo), bebe ou dá.
    /// Cada regra automática respeita a reserva mínima da poção; a ordem direta não.
    /// </summary>
    public partial class VillagerSystem
    {
        /// <summary>Há dose desta poção acima da reserva (o que se pode gastar por regra).</summary>
        bool Spare(Entity v, Potion p) => Available(v, Alchemy.ItemOf(p), 1 + Alchemy.Reserve(EntityManager, p) + Pending(v, Alchemy.ItemOf(p)));

        /// <summary>Doses que outros já foram buscar e ainda estão no estoque (para a reserva não ser furada por dois ao mesmo tempo).</summary>
        int Pending(Entity v, Item item)
        {
            int n = 0;
            using NativeArray<Entity> all = _villagers.ToEntityArray(Allocator.Temp);
            foreach (Entity o in all)
            {
                if (o == v) continue;
                VillagerTask t = EntityManager.GetComponentData<VillagerTask>(o);
                if (t.Item != item || t.Kind is not (TaskKind.DrinkPotion or TaskKind.GivePotion or TaskKind.Fertilize or TaskKind.HelpUp or TaskKind.TreatPatient or TaskKind.TreatPen)) continue;
                if (Carried(o).Item == item && Carried(o).Count > 0) continue; // já saiu do estoque
                n++;
            }
            if (_anyJourney) n += TravelPacks.Pending(EntityManager, item, HomeOf(v)); // as que uma expedição de partida vai buscar
            return n;
        }

        /// <summary>O curandeiro usa esta poção pela regra (e há dose acima da reserva).</summary>
        bool HealerUsesPotion(Entity v, Potion p) => Alchemy.Rule(EntityManager, p) == PotionRule.Healer && Spare(v, p);

        /// <summary>Há aviso de ataque (o bando se reúne ou está a caminho) ou um ataque agora.</summary>
        bool Warned => _raid || EntityManager.HasComponent<RaidWarning>(_colony);

        /// <summary>Gasta uma dose que está na mão (true se havia).</summary>
        bool UseCarriedDose(Entity v, Item item)
        {
            Carrying c = Carried(v);
            if (c.Item != item || c.Count <= 0) return false;
            SetCarried(v, c.Item, c.Count - 1);
            return true;
        }

        void BeginDrink(Entity v, Potion p, int index, string status) =>
            Begin(v, new VillagerTask { Kind = TaskKind.DrinkPotion, Item = Alchemy.ItemOf(p), Count = 1, Index = index }, status);

        // ------------------------------------------------------------------ decisões

        /// <summary>Ordem direta da ficha: vai ao estoque, pega e bebe (recusada com o motivo se não dá mais).</summary>
        bool TryOrderedPotion(Entity v)
        {
            EntityManager em = EntityManager;
            if (!em.HasComponent<PotionOrder>(v)) return false;
            Potion p = em.GetComponentData<PotionOrder>(v).Kind;
            em.RemoveComponent<PotionOrder>(v);
            string why = Alchemy.CannotDrink(em, v, p);
            if (why == null && !Available(v, Alchemy.ItemOf(p), 1)) why = $"sem {Alchemy.Name(p).ToLowerInvariant()} no estoque";
            if (why != null)
            {
                ColonyLog.Post(em, $"{Alchemy.Name(p)} recusada: {why}.", MessageKind.Work, null, v);
                return false;
            }
            BeginDrink(v, p, 0, "indo tomar " + Alchemy.Name(p).ToLowerInvariant());
            return true;
        }

        /// <summary>Um lutador com a dose de cura no bolso, abaixo de 30%: bebe ali (3 s).</summary>
        bool TryDrinkCarried(Entity v)
        {
            EntityManager em = EntityManager;
            if (em.GetComponentData<VillagerNeeds>(v).Health >= AlchemyRules.WoundedBelow || GroupPotions.Carried(em, v, Potion.Healing) <= 0) return false;
            BeginDrink(v, Potion.Healing, 1, "bebendo a poção de cura");
            return true;
        }

        /// <summary>Lutadores, pelas regras: no aviso, pegam a cura para levar e passam o óleo na
        /// arma; os de corpo a corpo bebem a pele de pedra com o inimigo a 20 blocos.</summary>
        bool TryArmPotions(Entity v, in Villager villager)
        {
            EntityManager em = EntityManager;
            if (em.HasComponent<Child>(v)) return false;
            bool warned = Warned;
            bool lasting = em.HasComponent<PotionEffect>(v);
            // H2-6: a milícia só passa o óleo, e só pela regra "lutadores e milícia".
            if (!Professions.Fights(villager.Profession))
            {
                if (warned && !lasting && Alchemy.Rule(em, Potion.Oil) == PotionRule.FightersAndMilitiaOil && Spare(v, Potion.Oil))
                {
                    BeginDrink(v, Potion.Oil, 0, "passando óleo na arma");
                    return true;
                }
                return false;
            }
            if (warned && Alchemy.Rule(em, Potion.Healing) == PotionRule.FightersCarry && !em.HasComponent<CarriedPotion>(v) && Spare(v, Potion.Healing))
            {
                BeginDrink(v, Potion.Healing, 2, "pegando uma poção de cura");
                return true;
            }
            PotionRule oil = Alchemy.Rule(em, Potion.Oil);
            if (warned && !lasting && (oil == PotionRule.FightersOil || oil == PotionRule.FightersAndMilitiaOil) && Spare(v, Potion.Oil))
            {
                BeginDrink(v, Potion.Oil, 0, "passando óleo na arma");
                return true;
            }
            // H4-4: o veneno de lâmina ocupa o lugar do óleo (um preparo por arma).
            if (warned && !lasting && Alchemy.Rule(em, Potion.BladePoison) == PotionRule.FightersOil && Spare(v, Potion.BladePoison))
            {
                BeginDrink(v, Potion.BladePoison, 0, "passando veneno na lâmina");
                return true;
            }
            if (!lasting && Alchemy.Rule(em, Potion.Stoneskin) == PotionRule.MeleeNear && !Combat.Ranged(villager.Profession)
                && Spare(v, Potion.Stoneskin) && EnemyWithin(v, AlchemyRules.StoneskinEnemyReach))
            {
                BeginDrink(v, Potion.Stoneskin, 0, "tomando a pele de pedra");
                return true;
            }
            return false;
        }

        /// <summary>
        /// Quem leva poções do grupo, antes de voltar à luta: a cura abaixo de 30%, o antídoto, e o que se passa na arma ou
        /// se bebe para lutar.
        /// </summary>
        bool TryGroupPotion(Entity v, in Villager villager)
        {
            EntityManager em = EntityManager;
            if (GroupPotions.Unpack(em, v)) return false; // de volta em casa: as doses vão para o estoque
            if (em.GetComponentData<VillagerNeeds>(v).Health < AlchemyRules.WoundedBelow && GroupPotions.Carried(em, v, Potion.Healing) > 0)
            {
                BeginDrink(v, Potion.Healing, 1, "bebendo a poção de cura");
                return true;
            }
            if (em.HasComponent<SpiderPoison>(v) && GroupPotions.Carried(em, v, Potion.Antidote) > 0)
            {
                BeginDrink(v, Potion.Antidote, 1, "bebendo o antídoto");
                return true;
            }
            return !em.HasComponent<PotionEffect>(v) && (Professions.Fights(villager.Profession) || Militia.Fights(em, v)) && TryBagPotion(v, villager);
        }

        /// <summary>Um inimigo a tantos blocos, em qualquer lugar (o acampamento, a estrada, um posto).</summary>
        bool FoeWithin(Entity v, float reach)
        {
            if (EnemyWithin(v, reach)) return true;
            float3 at = EntityManager.GetComponentData<VillagerBody>(v).Position;
            using var q = EntityManager.CreateEntityQuery(ComponentType.ReadOnly<Raider>(), ComponentType.Exclude<Travelling>());
            using var all = q.ToComponentDataArray<Raider>(Allocator.Temp);
            foreach (Raider r in all) if (r.Health > 0f && math.distance(r.Position, at) <= reach) return true;
            return false;
        }

        /// <summary>Longe de casa, com o inimigo a 20 blocos: a poção que o grupo leva, pelas mesmas regras de uso.</summary>
        bool TryBagPotion(Entity v, in Villager villager)
        {
            EntityManager em = EntityManager;
            bool trade = Professions.Fights(villager.Profession);
            PotionRule oil = Alchemy.Rule(em, Potion.Oil);
            Potion p;
            if (GroupPotions.Carried(em, v, Potion.Stoneskin) > 0 && trade && !Combat.Ranged(villager.Profession) && Alchemy.Rule(em, Potion.Stoneskin) == PotionRule.MeleeNear) p = Potion.Stoneskin;
            else if (GroupPotions.Carried(em, v, Potion.Oil) > 0 && (oil == PotionRule.FightersAndMilitiaOil || (trade && oil == PotionRule.FightersOil))) p = Potion.Oil;
            else if (GroupPotions.Carried(em, v, Potion.BladePoison) > 0 && trade && Alchemy.Rule(em, Potion.BladePoison) == PotionRule.FightersOil) p = Potion.BladePoison;
            else return false;
            if (!FoeWithin(v, AlchemyRules.StoneskinEnemyReach)) return false;
            BeginDrink(v, p, 1, p == Potion.Stoneskin ? "tomando a pele de pedra" : p == Potion.Oil ? "passando óleo na arma" : "passando veneno na lâmina");
            return true;
        }

        bool EnemyWithin(Entity v, float reach)
        {
            EntityManager em = EntityManager;
            float3 at = em.GetComponentData<VillagerBody>(v).Position;
            if (_raid)
            {
                using var q = em.CreateEntityQuery(typeof(Raider));
                using var raiders = q.ToEntityArray(Allocator.Temp);
                foreach (Entity r in raiders)
                    if (!Defense.AwayFromTheVillage(em, r) && math.distance(em.GetComponentData<Raider>(r).Position, at) <= reach) return true;
            }
            foreach (Entity e in _localEnemies)
                if (EnemyPosition(e, out float3 p) && math.distance(p, at) <= reach) return true;
            return false;
        }

        /// <summary>Regra do elixir de visão: quem está num salão profundo bebe um (se ainda não está sob efeito).</summary>
        bool TrySightBeforeDeep(Entity v)
        {
            EntityManager em = EntityManager;
            if (Alchemy.Rule(em, Potion.Sight) != PotionRule.BeforeDeep || em.HasComponent<PotionEffect>(v) || !Spare(v, Potion.Sight)) return false;
            WorldMap map = DeepHalls.Map(em);
            if (!DeepHalls.Any(map) || DeepHalls.At(map, em.GetComponentData<VillagerBody>(v).Position) < 0) return false;
            BeginDrink(v, Potion.Sight, 0, "indo tomar o elixir de visão");
            return true;
        }

        /// <summary>H4-5: o chá da lua, pela regra, antes de dormir (se não está sob outro efeito).</summary>
        bool TryMoonTea(Entity v)
        {
            EntityManager em = EntityManager;
            if (Alchemy.Rule(em, Potion.MoonTea) != PotionRule.BeforeSleep || em.HasComponent<PotionEffect>(v) || !Spare(v, Potion.MoonTea)) return false;
            BeginDrink(v, Potion.MoonTea, 0, "tomando o chá da lua antes de dormir");
            return true;
        }

        /// <summary>O curandeiro, pela regra da cura: leva a poção a um ferido abaixo de 30% (de pé).
        /// H4-5: com o bálsamo de seiva pela regra, leva o bálsamo (a vida volta inteira em uma hora).</summary>
        bool TryGiveCure(Entity v)
        {
            EntityManager em = EntityManager;
            Potion cure = HealerUsesPotion(v, Potion.SapBalm) ? Potion.SapBalm : Potion.Healing;
            if (!IsHealerAble(v) || !HealerUsesPotion(v, cure)) return false;
            float3 at = em.GetComponentData<VillagerBody>(v).Position;
            using NativeArray<Entity> all = _villagers.ToEntityArray(Allocator.Temp);
            Entity best = Entity.Null;
            float bestD = float.MaxValue;
            foreach (Entity o in all)
            {
                if (o == v || IsVisitor(o) || em.HasComponent<KnockedOut>(o) || !Neighbours(v, o)) continue;
                if (em.GetComponentData<VillagerNeeds>(o).Health >= AlchemyRules.WoundedBelow) continue;
                int3 f = em.GetComponentData<VillagerBody>(o).Feet + new int3(0, 1, 0);
                if (IsReserved(f, v)) continue;
                float d = math.distancesq(at, em.GetComponentData<VillagerBody>(o).Position);
                if (d < bestD) { bestD = d; best = o; }
            }
            if (best == Entity.Null) return false;
            int3 mark = em.GetComponentData<VillagerBody>(best).Feet + new int3(0, 1, 0);
            if (!Reserve(mark, v)) return false;
            Begin(v, new VillagerTask { Kind = TaskKind.GivePotion, Entity = best, Target = mark, Item = Alchemy.ItemOf(cure), Count = 1 },
                cure == Potion.SapBalm ? "levando o bálsamo de seiva a um ferido" : "levando a poção de cura a um ferido");
            return true;
        }

        /// <summary>O lavrador, no canteiro marcado que ainda tem bloco sem adubo: o adubo alquímico, pela
        /// regra dele; sem ele, a cinza (H4-6).</summary>
        bool TryFertilize(Entity v)
        {
            EntityManager em = EntityManager;
            bool dose = Alchemy.Rule(em, Potion.Fertilizer) == PotionRule.FarmerFields && Spare(v, Potion.Fertilizer);
            if (!dose && !Available(v, Item.Ash, VolcanoRecipes.AshPerPlot + Pending(v, Item.Ash))) return false;
            using NativeArray<Entity> fields = _fields.ToEntityArray(Allocator.Temp);
            foreach (Entity f in fields)
            {
                if (dose ? !Alchemy.NeedsFertilizer(em, f) : !Alchemy.NeedsAsh(em, f)) continue;
                Field field = em.GetComponentData<Field>(f);
                int3 ground = field.Ground(0);
                if (!Ours(v, ground) || IsReserved(field.Min + new int3(0, 2, 0), v) || !Reserve(field.Min + new int3(0, 2, 0), v)) continue;
                Begin(v, new VillagerTask { Kind = TaskKind.Fertilize, Entity = f, Target = ground, Item = dose ? Item.Fertilizer : Item.Ash, Count = dose ? 1 : VolcanoRecipes.AshPerPlot },
                    dose ? "levando adubo ao canteiro" : "levando cinza ao canteiro");
                return true;
            }
            return false;
        }

        // ------------------------------------------------------------------ execução

        void DoDrinkPotion(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (!Alchemy.Of(task.Item, out Potion p)) { Finish(v); return; }
            int3 feet = em.GetComponentData<VillagerBody>(v).Feet;
            if (task.Index == 1)
            {
                // A dose que leva consigo: bebe ali mesmo.
                if (GroupPotions.Carried(em, v, p) <= 0) { Finish(v); return; }
                if (task.Step == 0) { Next(v, ref task, 2, AlchemyRules.DrinkSeconds); return; }
                if (!Work(v, ref task, feet + new int3(0, 0, 1))) return;
                GroupPotions.Use(em, v, p);
                Alchemy.Apply(em, v, p, _now, feet);
                Finish(v);
                return;
            }
            if (task.Step <= 1)
            {
                if (!Fetch(v, ref task, task.Item, 1)) return;
                if (task.Index == 2)
                {
                    // Para levar: vai no bolso, não na mão.
                    UseCarriedDose(v, task.Item);
                    Alchemy.Carry(em, v, p, 1);
                    Finish(v);
                    return;
                }
                Next(v, ref task, 2, AlchemyRules.DrinkSeconds);
                SetStatus(v, p == Potion.Oil ? "passando óleo na arma" : "bebendo " + Alchemy.Name(p).ToLowerInvariant());
                return;
            }
            if (!Work(v, ref task, feet + new int3(0, 0, 1))) return;
            string why = Alchemy.CannotDrink(em, v, p);
            if (!UseCarriedDose(v, task.Item)) { Finish(v); return; }
            if (why != null)
            {
                // Mudou no caminho (outra poção entrou, a vida encheu): a dose volta ao estoque.
                StockpileOps.Drop(em, task.Item, 1, feet);
                ColonyLog.Post(em, $"{Alchemy.Name(p)} recusada: {why}.", MessageKind.Work, null, v);
                Finish(v);
                return;
            }
            Alchemy.Apply(em, v, p, _now, feet);
            Finish(v);
        }

        void DoGivePotion(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (!em.Exists(task.Entity) || !Alchemy.Of(task.Item, out Potion p) || Alchemy.CannotDrink(em, task.Entity, p) != null) { Finish(v); return; }
            if (task.Step <= 1)
            {
                if (!Fetch(v, ref task, task.Item, 1)) return;
                Next(v, ref task, 2);
                return;
            }
            int3 patient = em.GetComponentData<VillagerBody>(task.Entity).Feet;
            if (task.Step == 2)
            {
                if (!WalkToWork(v, patient)) { Fail(v, patient, "sem caminho até o ferido"); return; }
                Next(v, ref task, 3, AlchemyRules.DrinkSeconds);
                return;
            }
            if (math.distance(em.GetComponentData<VillagerBody>(v).Position, em.GetComponentData<VillagerBody>(task.Entity).Position) > 2.5f)
            {
                Next(v, ref task, 2);
                return;
            }
            if (!Work(v, ref task, patient)) return;
            if (!UseCarriedDose(v, task.Item)) { Fail(v, patient, "sem a poção"); return; }
            Alchemy.Apply(em, task.Entity, p, _now, em.GetComponentData<VillagerBody>(v).Feet);
            Deeds.Add(em, v, DeedKind.Treated);
            GainExperience(v);
            Finish(v);
        }

        void DoFertilize(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            bool ash = task.Item == Item.Ash; // H4-6
            if (!em.Exists(task.Entity) || !(ash ? Alchemy.NeedsAsh(em, task.Entity) : Alchemy.NeedsFertilizer(em, task.Entity))) { Finish(v); return; }
            if (task.Step <= 1)
            {
                if (!Fetch(v, ref task, task.Item, task.Count)) return;
                Next(v, ref task, 2);
                return;
            }
            if (task.Step == 2)
            {
                if (!WalkToWork(v, task.Target, includeTarget: true)) { Fail(v, task.Target, "sem caminho até o canteiro"); return; }
                Next(v, ref task, 3, AlchemyRules.FertilizeSeconds);
                SetStatus(v, ash ? "espalhando cinza" : "espalhando adubo");
                return;
            }
            if (!Work(v, ref task, task.Target)) return;
            if (!UseCarriedDose(v, task.Item)) { Fail(v, task.Target, "sem adubo"); return; }
            if (ash)
            {
                Alchemy.SpreadAsh(em, task.Entity);
                GainExperience(v);
                Finish(v);
                return;
            }
            if (Alchemy.Fertilize(em, task.Entity, out string why) == 0)
            {
                StockpileOps.Drop(em, Item.Fertilizer, 1, em.GetComponentData<VillagerBody>(v).Feet);
                ColonyLog.Post(em, $"Adubo recusado: {why}.", MessageKind.Work, task.Target, v);
            }
            else
            {
                StockpileOps.Drop(em, Item.Flask, 1, em.GetComponentData<VillagerBody>(v).Feet);
                Pieces.Spent(em, v, Item.Fertilizer); // Ofícios
            }
            GainExperience(v);
            Finish(v);
        }
    }
}
