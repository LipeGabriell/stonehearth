using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Inputs a crafter has already brought to its station, and the order it works for.</summary>
    public struct CraftBag : IComponentData
    {
        public Entity Order;
        public Item A;
        public int NA;
        public Item B;
        public int NB;
        /// <summary>H4-2: frascos já levados à bancada de alquimia (um por dose).</summary>
        public int NC;
    }

    /// <summary>The player asked this villager to take up a profession (it fetches the tool).</summary>
    public struct ProfessionRequest : IComponentData
    {
        public Profession Wanted;
        public bool Pending;
    }

    public partial class VillagerSystem
    {
        // ================================================================== decisions

        void Decide(Entity v)
        {
            EntityManager em = EntityManager;
            Villager villager = em.GetComponentData<Villager>(v);
            if (villager.IsTrader)
            {
                // H2-3: o mercador e os guardas da caravana vizinha, num encontro na estrada.
                // H3-2: um morador da vila vizinha à vista (figurante; o guarda luta contra orcs por perto).
                if (em.HasComponent<TownFigurant>(v) || em.HasComponent<Envoy>(v)) { Begin(v, new VillagerTask { Kind = TaskKind.Visit }, "na vila"); return; }
                if (em.HasComponent<NeighbourFolk>(v)) { NeighbourFight(v); return; }
                Visit(v);
                return;
            }
            Belongings.Unload(em, v); // o que trouxe de quem morreu na viagem
            // Lacunas M-003 a M-005: de partida, busca na pilha o que a viagem leva antes de tudo.
            if (TryPack(v)) return;
            // H2-1: a founder at the outpost's marker raises it (or waits there) before anything else.
            if (TryOutpostFounder(v)) return;
            if (LeavingAPost(v)) return;
            // F-016: quem foi buscar o que sobrou numa ruína, lá: carrega a carroça e espera nela.
            if (RuinFetch(v)) return;
            // H4-2: as poções que o grupo leva, antes da luta longe de casa.
            if (em.HasBuffer<PotionBag>(v) && TryGroupPotion(v, villager)) return;
            // At the orc camp with the attack (H1-3): the fight and the objective, nothing else.
            if (_anyAssault && Assault(v)) return;
            // Mandado a um posto (H2-4: reforço ou retomada), lá: a luta e o marco, nada mais.
            if (Relief(v)) return;
            // H3-2: em socorro numa vila vizinha, lá: a luta, nada mais.
            if (TownRescueWork(v)) return;
            VillagerNeeds needs = em.GetComponentData<VillagerNeeds>(v);
            Carrying carried = Carried(v);
            ColonyRules rules = _rules;
            bool mayBuild = WorkRules.Allowed(villager, rules, WorkKind.Build);
            bool mayHaul = WorkRules.Allowed(villager, rules, WorkKind.Haul);
            bool mayTrade = WorkRules.Allowed(villager, rules, WorkKind.Trade);
            bool mayMine = WorkRules.Allowed(villager, rules, WorkKind.Mine);
            bool mayChop = WorkRules.Allowed(villager, rules, WorkKind.Chop);
            if ((villager.Profession != Profession.Worker || !mayHaul) && em.GetComponentData<HaulGear>(v).Cart)
            {
                ReturnCart(v);
                carried = Carried(v);
                if (carried.Count > 0 && carried.Item == Item.Wheelbarrow && TryStore(v)) return;
            }

            bool hungry = needs.Food < VillagerRules.EatBelow(em, v) || (VillagerRules.MealTime(_time.Hour) && needs.Food < VillagerRules.MealBelow);
            // An early riser also goes to bed early, from the evening.
            bool evening = villager.Trait == Trait.EarlyRiser && _time.Hour >= WorldTime.NightStarts - 2f;
            bool hasRoute = Patrols.Next(em, v, villager, out int3 patrolPoint); // EXTRA-2: o miliciano convocado também
            bool onDuty = hasRoute && Patrols.OnShift(villager,_time.IsNight);
            bool sleepy = (needs.Energy < VillagerRules.SleepBelow(em, v) ||
                ((hasRoute ? !onDuty : _time.IsNight || evening) && needs.Energy < 0.9f)) && !Alchemy.Wakeful(em, v); // H4-2: o vigor tira o sono
            // H2-6: convocado, só come ou dorme na emergência.
            bool mustered = Militia.Mustered(em, v);
            if (mustered)
            {
                hungry = needs.Food <= MilitiaRules.EmergencyFood;
                sleepy = needs.Energy <= MilitiaRules.EmergencyEnergy;
            }
            // A safe point first: what they carry goes to the stock before a meal or a nap, so
            // nothing is left lying about, unless they are starving or exhausted.
            if ((hungry || sleepy) && carried.Count > 0 && !ItemCatalog.IsFood(carried.Item)
                && needs.Food > 0f && needs.Energy > 0f && TryStore(v)) return;
            // A fever: no work, in bed; food only if it is near (unless everyone has it: then the
            // least ill one is up to treat and eat).
            if (Colds.HasFever(em, v))
            {
                if (v == _feverHelper && HelperUp(v)) return;
                if (hungry && TryEatNearby(v)) return;
                BedRest(v);
                return;
            }
            // H4-3: a 0 de Calor, larga tudo e vai ao fogo ou ao teto.
            if (TryWarmUp(v, urgent: true)) return;
            if (hungry)
            {
                if (TryEat(v)) { SetNoFood(v, false); return; }
            }
            else SetNoFood(v, false);
            // A friend fallen in sight: helped up before anything else, unless fighting (H3-4).
            if (TryHelpUpFriend(v)) return;
            // H4-5: perdido na floresta, o Druida, falar com o espírito, plantar a muda ancestral.
            if (_anyForestCare && ForestDecide(v, villager)) return;
            // H4-4: visitar a bruxa; o antídoto levado; o curandeiro com o antídoto.
            if (SwampDecide(v, villager)) return;
            // H4-2: a dose que leva, abaixo de 30%; a ordem direta; o que os lutadores pegam no aviso.
            if (TryDrinkCarried(v) || TryOrderedPotion(v)) return;
            // H2-6: a milícia convocada vai pegar a arma; dispensada, devolve.
            if (TryMilitiaDuty(v)) return;
            if (TryOffering(v)) return; // H4-3: a ordem "Deixar oferenda" ao troll
            if (TryVolcanoOrder(v)) return; // H4-6: roubar o tesouro, amarrar a oferenda, o rito, um poder do Mago
            bool fighter = Professions.Fights(villager.Profession) || Militia.Fights(em, v);
            if (fighter && TryArmPotions(v, villager)) return;
            // H4-6 Fúria: intimidado pelo rugido, recua do dragão antes de qualquer luta.
            if (fighter && TryCower(v)) return;
            // A raid: fighters defend; with the alert on, everyone else goes under a roof.
            if (fighter && TryDefend(v)) return;
            if (!fighter && TrySupport(v)) return; // BASE-5, 3.16: o curandeiro do esquadrão
            if (TryMilitiaHold(v)) return; // armada e sem inimigo: no ponto de reunião até a dispensa
            // Whoever is on an engine's crew goes to it, fighter or not.
            if (TryManEngine(v, villager)) return;
            if (sleepy && TryMoonTea(v)) return; // H4-5: o chá da lua antes de dormir
            if (sleepy && TrySleep(v)) return;
            if (TryShelter(v)) return;
            // H3-1: o prefeito da cidade vai despachar na hora.
            if (TryDispatch(v)) return;
            // H4-3: com frio e sentindo frio, aquecer-se antes do trabalho.
            if (TryWarmUp(v, urgent: false)) return;
            // H3-3: o governante proclama, os adultos vão à assembleia, a Fortaleza treina.
            if (TryGovern(v) || TryDrill(v)) return;
            // H1-4: the banner out of its place: whoever carries it takes it home; lying here, someone fetches it.
            if (_bannerOut && TryBanner(v)) return;
            if (TryHelpUp(v)) return;
            if (TryGiveCure(v)) return;
            if (TryTreatFever(v)) return;
            if (TryBringFood(v)) return;
            if (TryDrinkTea(v)) return;
            // EXTRA-3: a ordem de adotar e a comida do mascote (qualquer adulto, aposentado também).
            if (!em.HasComponent<Child>(v) && (TryAdoptPet(v) || (carried.Count == 0 && TryFeedPet(v)))) return;
            if (em.HasComponent<Child>(v))
            {
                // A child eats, sleeps and plays: never work.
                if (TryLeisure(v)) return;
                Wander(v);
                return;
            }
            if (villager.Retired)
            {
                // Retired: they put away what they carry, then only take their ease.
                if (carried.Count > 0 && TryStore(v)) return;
                if (TryLeisure(v)) return;
                Wander(v);
                return;
            }
            if (onDuty && !villager.Retired && carried.Count == 0 && _defense.Stance != Stance.Retreat)
            {
                if (TryTakeProfession(v) || TryChosenGear(v) || TryUpgradeTool(v, carried, mayMine, mayChop)) return;
                bool arrived = em.GetComponentData<VillagerBody>(v).Feet.Equals(patrolPoint);
                bool ok = arrived || (Nav.IsStandable(ref _w,patrolPoint) && StartWalk(v,patrolPoint));
                bool watch = Patrols.Assigned(em,villager).Watch;
                var points = Patrols.Points(em);
                int count = 0;
                foreach (var p in points) if (p.Group == villager.PatrolGroup) count++;
                villager.PatrolNext = (villager.PatrolNext + 1) % math.max(1,count);
                em.SetComponentData(v,villager);
                Begin(v,new VillagerTask { Kind = TaskKind.Patrol, Target = patrolPoint, Timer = ok ? (watch ? 12f : 2f) : 4f },
                    ok ? $"patrulhando · rota {villager.PatrolGroup}" : "ponto de patrulha inacessível");
                return;
            }
            if (carried.Count == 0 && TryPriority(v, villager)) return;
            if (carried.Count == 0 && mayHaul && TryCartWork(v)) return; // H2-1: an outpost's cart standing here
            if (TryTakeLunch(v, needs)) return;
            if (TryTakeProfession(v)) return;
            if (TryChosenGear(v)) return; // I-005: a peça que o jogador escolheu na ficha
            if (TryUpgradeTool(v, carried, mayMine, mayChop)) return;
            if (TryTakeLantern(v)) return;
            if (carried.Count == 0 && TryDress(v)) return; // a roupa de corpo que o perigo de agora pede (BodyClothing)
            if (carried.Count == 0 && TryDressForBlight(v)) return; // H4-4: máscara, antídoto
            // H4-1: a vela acabou no escuro: primeiro ao claro; quem entrou sem vela vai buscar uma.
            if (TryLeaveDark(v)) return;
            if (carried.Count == 0 && TryTakeCandle(v)) return;
            if (carried.Count == 0 && TrySightBeforeDeep(v)) return;
            if (TryShowRelic(v, carried)) return;
            if (carried.Count == 0 && TryGiveRing(v)) return; // EXTRA-10: a aliança do par
            // Quem espera para entrar na estrada fica com o que leva para a viagem (a madeira da escada).
            if (carried.Count > 0 && !(_anyJourney && em.HasComponent<OnJourney>(v)))
            {
                bool material = carried.Item == Item.Log || carried.Item == Item.Stone;
                if ((mayBuild || (_workParty && !fighter)) && material && TryBuild(v)) return;
                if (TryStore(v)) return;
            }
            if (TryForestWork(v, villager)) return; // H4-5: seiva e flor-da-lua
            if (TrySwampWork(v, villager, mayChop, mayHaul)) return; // H4-4: cortar a corrupção, resina, incenso, plantas
            if (mayTrade && villager.Profession == Profession.Trapper && TryHunt(v)) return;
            // H3-3 · Mutirão: todo adulto que não luta ajuda nas obras; as oficinas param.
            if (_workParty && !fighter && (TryFireWork(v) || TryBuildObject(v) || TryBuild(v))) return;
            if (mayTrade && !_workParty && TryCraft(v)) return;
            if (mayChop && TryChop(v)) return;
            if (mayMine && TryMine(v)) return;
            if (TryShutter(v)) return;
            switch (villager.Profession)
            {
                case Profession.Farmer: if (mayTrade && (TryYoke(v) || TryFertilize(v) || TryFarm(v) || TryGatherHoney(v) || TryFeedAnimals(v, Profession.Farmer) || TryPlantTree(v))) return; break;
                case Profession.Fisher: if (mayTrade && TryFish(v)) return; break;
                case Profession.Shepherd: if (mayTrade && (TryTendWolf(v) || TryLeadAnimal(v) || TryTreatPen(v) || TryMoveHerd(v) || TryMilk(v) || TryShear(v)
                    || TryFeedAnimals(v, Profession.Shepherd))) return; break;
                case Profession.Trapper: if (mayTrade && (TryTendWolf(v) || TryCheckSnares(v))) return; break;
                case Profession.Archer: if (TryLookout(v)) return; break;
                case Profession.Healer: if (mayTrade && (TryTreatPen(v) || TryGatherHerbs(v))) return; break;
                case Profession.Bard: if (mayTrade && TryPlayMusic(v)) return; break;
            }
            if (mayBuild && (TryFireWork(v) || TryBuildObject(v) || TryBuild(v))) return;
            if (TryForage(v)) return;
            if (mayHaul && villager.Profession == Profession.Worker && TryTakeCart(v)) return;
            if (mayHaul && TryStockRack(v)) return; // H2-6: lanças e fundas aos suportes
            if (carried.Count == 0 && mayHaul && TryHarnessCart(v)) return; // M-012: o arreio à carroça
            if (carried.Count == 0 && mayHaul && TryLeadAnimal(v)) return; // EXTRA-7: o animal comprado ao cercado
            if (mayHaul && TryHaul(v)) return;
            if (mayHaul && TryRestock(v)) return;
            if (mayHaul && TryFillIceBox(v)) return; // H4-3
            if (TryTendStall(v)) return;
            if (TryGetDown(v)) return;
            if (TryDrill(v, villager)) return;
            if (villager.Profession == Profession.Engineer && TryTeach(v)) return;
            if (TryTrain(v)) return;
            if (TryLeisure(v)) return;
            Wander(v);
            // A fisher with no water near says so, rather than "idle".
            if (villager.Profession == Profession.Fisher && CoolingDown(v, TaskKind.Fish)) SetStatus(v, "sem água para pescar", IdleReason.NoWork);
        }

        readonly List<int3> _shelterStart = new List<int3>(1), _shelterRegion = new List<int3>(512);

        // ------------------------------------------------------------------ animals

        /// <summary>A pen whose trough holds less than a day and a half of what its animals ask of it
        /// gets grain (a pasture that feeds them asks for none: EXTRA-1 B).</summary>
        bool TryFeedAnimals(Entity v, Profession keeper)
        {
            foreach (AnimalSpecies s in AnimalSheets.All)
                if (s.Keeper == keeper && TryFeedAnimals(v, s.Kind)) return true;
            return false;
        }

        bool TryFeedAnimals(Entity v, AnimalKind kind)
        {
            EntityManager em = EntityManager;
            using var q = Lookup.Of<Pen>(em);
            if (q.IsEmpty || !Available(v, Item.Grain, 1)) return false;
            using var pens = q.ToEntityArray(Allocator.Temp);
            foreach (Entity pen in pens)
            {
                Pen p = em.GetComponentData<Pen>(pen);
                if (p.Kind != kind || !Ours(v, p.Min)) continue;
                int animals = Pens.Count(em, pen);
                int daily = p.GrainNeed >= 0 ? p.GrainNeed : animals * HerdRules.GrainPerDay(kind);
                if (animals == 0 || daily == 0 || p.Feed * 2 >= daily * 3) continue;
                if (IsReserved(p.Min, v) || !Reserve(p.Min, v)) continue;
                int want = math.min(Hearth.Voxels.Construction.ItemCatalog.CarryLimit(Item.Grain), daily * 3 - p.Feed);
                Begin(v, new VillagerTask { Kind = TaskKind.FeedAnimals, Entity = pen, Item = Item.Grain, Count = want, Target = p.Min }, "levando grão aos bichos");
                return true;
            }
            return false;
        }

        void DoFeedAnimals(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (!em.Exists(task.Entity)) { Finish(v); return; }
            if (task.Step <= 1)
            {
                if (!Fetch(v, ref task, Item.Grain, task.Count)) return;
                Next(v, ref task, 2);
                return;
            }
            if (task.Step == 2)
            {
                Pen p = em.GetComponentData<Pen>(task.Entity);
                if (!Nav.TryStandNear(ref _w, p.Min.xz - 1, p.Min.y, 3, out int3 spot) || !StartWalk(v, spot)) { Fail(v, p.Min, "sem caminho até o cercado"); return; }
                Next(v, ref task, 3, 1.5f);
                return;
            }
            if (!Work(v, ref task, task.Target)) return;
            Carrying c = Carried(v);
            Pen pen = em.GetComponentData<Pen>(task.Entity);
            if (c.Item == Item.Grain) { pen.Feed += c.Count; SetCarried(v, c.Item, 0); }
            em.SetComponentData(task.Entity, pen);
            // Feeding them, the keeper makes friends with the pen's animals.
            int keeper = em.GetComponentData<Villager>(v).Id;
            using (var aq = Lookup.Of<Animal>(em))
            using (var all = aq.ToEntityArray(Allocator.Temp))
                foreach (Entity a in all)
                {
                    Animal animal = em.GetComponentData<Animal>(a);
                    if (animal.Pen != task.Entity) continue;
                    animal.Tend(keeper, HerdRules.FeedGain);
                    em.SetComponentData(a, animal);
                }
            Finish(v);
        }

        /// <summary>O bicho é do lugar do cercado dele, esteja onde estiver (BASE-3).</summary>
        bool OurHerd(Entity v, in Animal a) =>
            Ours(v, a.Pen != Entity.Null && EntityManager.Exists(a.Pen) ? EntityManager.GetComponentData<Pen>(a.Pen).Centre : a.Position);

        /// <summary>A sheep with a full fleece is shorn.</summary>
        bool TryShear(Entity v)
        {
            EntityManager em = EntityManager;
            using var q = Lookup.Of<Animal>(em);
            using var animals = q.ToEntityArray(Allocator.Temp);
            foreach (Entity a in animals)
            {
                Animal sheep = em.GetComponentData<Animal>(a);
                if (sheep.Wool < 1f || !OurHerd(v, sheep)) continue;
                int3 at = (int3)math.floor(sheep.Position);
                if (IsReserved(at, v) || !Reserve(at, v)) continue;
                Begin(v, new VillagerTask { Kind = TaskKind.Shear, Entity = a, Target = at }, "tosquiando");
                return true;
            }
            return false;
        }

        void DoShear(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (!em.Exists(task.Entity)) { Finish(v); return; }
            Animal sheep = em.GetComponentData<Animal>(task.Entity);
            if (task.Step == 0)
            {
                Pen p = em.GetComponentData<Pen>(sheep.Pen);
                if (!Nav.TryStandNear(ref _w, p.Min.xz - 1, p.Min.y, 3, out int3 spot) || !StartWalk(v, spot)) { Fail(v, p.Min, "sem caminho até o pasto"); return; }
                Next(v, ref task, 1, 4f);
                return;
            }
            if (!Work(v, ref task, (int3)math.floor(sheep.Position))) return;
            sheep.Wool = 0f;
            sheep.Tend(em.GetComponentData<Villager>(v).Id, HerdRules.ShearGain);
            em.SetComponentData(task.Entity, sheep);
            StockpileOps.Drop(em, AnimalSheets.Of(sheep.Kind).Product, 2, em.GetComponentData<VillagerBody>(v).Feet);
            GainExperience(v);
            Finish(v);
        }

        bool TryTame(Entity v)
        {
            if (CoolingDown(v, TaskKind.Tame) || !Available(v, Item.Meat, 1)) return false;
            var em = EntityManager;
            // A keeper looks after two guard wolves at most (EXTRA-1 D).
            if (GuardWolves.Count(em, em.GetComponentData<Villager>(v).Id) >= FaunaRules.GuardsPerKeeper) return false;
            using var q = Lookup.Of<WildAnimal>(em);
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (var e in all)
            {
                var a = em.GetComponentData<WildAnimal>(e);
                if (!a.Taming || a.Tamed || a.Health <= 0 || a.Kind != WildAnimalKind.Wolf || a.AdoptBy != 0) continue; // EXTRA-3: a adoção é de quem foi chamado
                if (_objectUse.TryGetValue(e, out var owner) && em.Exists(owner) && owner != v) continue;
                var cell = (int3)math.floor(a.Position);
                if (Unreachable(cell)) continue;
                _objectUse[e] = v;
                Begin(v, new VillagerTask { Kind = TaskKind.Tame, Entity = e, Target = cell, Timer = 3f }, "domesticando lobo");
                return true;
            }
            return false;
        }

        void DoTame(Entity v, VillagerTask task)
        {
            if (task.Block == AdoptTask) { DoAdopt(v, task); return; } // EXTRA-3: adotar um mascote (o mesmo caminho de domar)
            var em = EntityManager;
            var who = em.GetComponentData<Villager>(v);
            if (!em.HasComponent<WildAnimal>(task.Entity) || !WolfTraining.Qualified(who) ||
                !WorkRules.Allowed(who, _rules, WorkKind.Trade)) { Finish(v); return; }
            var a = em.GetComponentData<WildAnimal>(task.Entity);
            if (!a.Taming || a.Health <= 0 || a.Tamed) { Finish(v); return; }
            if (task.Step < 2)
            {
                if (!Fetch(v, ref task, Item.Meat, 1)) return;
                // H4-5: um lobo que o Druida acalmou se doma na hora.
                Next(v, ref task, 2, Druids.Calmed(a, _now) ? 0f : math.clamp(6f - who.Stats.Compassion * 0.05f, 2f, 6f));
                return;
            }
            var food = Carried(v);
            if (food.Item != Item.Meat || food.Count < 1) { Finish(v); return; }
            var cell = (int3)math.floor(a.Position);
            if (math.distancesq(em.GetComponentData<VillagerBody>(v).Position, a.Position) > 9f)
            {
                if (Nav.Expansions > PathBudget) return;
                if (++task.Index > 5 || !StartWalk(v, cell)) { Fail(v, cell, "lobo fora de alcance"); return; }
                task.Target = cell;
                Begin(v, task, "levando carne ao lobo");
                return;
            }
            if (!Work(v, ref task, cell)) return;
            SetCarried(v, food.Item, food.Count - 1);
            GuardWolves.Tamed(em, ref a, who.Id, _time.Day);
            a.AtPen = 0;
            a.State = WildAnimalState.Roam;
            a.Den = a.Position;
            using var pens = Lookup.Of<Pen>(em);
            using var pastures = pens.ToComponentDataArray<Pen>(Allocator.Temp);
            float best = float.MaxValue;
            foreach (var pen in pastures)
            {
                if (!Ours(v, pen.Centre)) continue; // o pasto do lugar de quem domou
                float3 center = pen.Min + new float3(pen.Size.x * 0.5f, 0f, pen.Size.y * 0.5f);
                float d = math.distancesq(center, a.Position);
                if (d < best) { best = d; a.Den = center; }
            }
            a.WanderTarget = a.Den;
            a.NextDecision = 0;
            em.SetComponentData(task.Entity, a);
            ColonyLog.Post(em, pastures.Length > 0 ? "Lobo domesticado. Ele vai proteger o pasto." : "Lobo domesticado. Ele vai vigiar a área.", MessageKind.Villager, cell, v);
            Finish(v);
        }

        // ------------------------------------------------------------------ the herd (EXTRA-1)

        /// <summary>A cow with milk: the shepherd milks her beside the pen.</summary>
        bool TryMilk(Entity v)
        {
            EntityManager em = EntityManager;
            using var q = Lookup.Of<Animal>(em);
            using var animals = q.ToEntityArray(Allocator.Temp);
            foreach (Entity a in animals)
            {
                Animal cow = em.GetComponentData<Animal>(a);
                if (!cow.Milk || !em.Exists(cow.Pen) || !OurHerd(v, cow)) continue;
                int3 at = (int3)math.floor(cow.Position);
                if (IsReserved(at, v) || !Reserve(at, v)) continue;
                Begin(v, new VillagerTask { Kind = TaskKind.Milk, Entity = a, Target = at }, "ordenhando");
                return true;
            }
            return false;
        }

        void DoMilk(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (!em.Exists(task.Entity) || !em.HasComponent<Animal>(task.Entity)) { Finish(v); return; }
            Animal cow = em.GetComponentData<Animal>(task.Entity);
            if (!cow.Milk || !em.Exists(cow.Pen)) { Finish(v); return; }
            if (task.Step == 0)
            {
                Pen p = em.GetComponentData<Pen>(cow.Pen);
                if (!Nav.TryStandNear(ref _w, p.Min.xz - 1, p.Min.y, 3, out int3 spot) || !StartWalk(v, spot)) { Fail(v, p.Min, "sem caminho até o cercado"); return; }
                Next(v, ref task, 1, HerdRules.MilkSeconds);
                return;
            }
            if (!Work(v, ref task, (int3)math.floor(cow.Position))) return;
            cow.Milk = false;
            cow.Tend(em.GetComponentData<Villager>(v).Id, HerdRules.MilkGain);
            em.SetComponentData(task.Entity, cow);
            StockpileOps.Drop(em, AnimalSheets.Of(cow.Kind).Product, 1, em.GetComponentData<VillagerBody>(v).Feet);
            GainExperience(v);
            Finish(v);
        }

        /// <summary>A pen with the order to move its herd: the shepherd goes to the gate and sees them
        /// through; with no gate, or a gate shut or broken, the order waits and says why.</summary>
        bool TryMoveHerd(Entity v)
        {
            EntityManager em = EntityManager;
            using var q = Lookup.Of<Pen>(em);
            using var pens = q.ToEntityArray(Allocator.Temp);
            foreach (Entity pen in pens)
            {
                Pen p = em.GetComponentData<Pen>(pen);
                if (!p.MoveOrder || !Ours(v, p.Min)) continue;
                Rotation.Neighbour(em, pen, out int3 gate, out byte blocked);
                if (p.MoveBlocked != blocked) { p.MoveBlocked = blocked; em.SetComponentData(pen, p); }
                if (blocked != Rotation.Free || IsReserved(gate, v) || !Reserve(gate, v)) continue;
                Begin(v, new VillagerTask { Kind = TaskKind.MoveHerd, Entity = pen, Target = gate }, "mudando o rebanho de pasto");
                return true;
            }
            return false;
        }

        void DoMoveHerd(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (!em.Exists(task.Entity) || !em.HasComponent<Pen>(task.Entity)) { Finish(v); return; }
            if (task.Step == 0)
            {
                if (!Nav.TryStandNear(ref _w, task.Target.xz, task.Target.y, 3, out int3 spot) || !StartWalk(v, spot)) { Fail(v, task.Target, "sem caminho até o portão"); return; }
                Next(v, ref task, 1, HerdRules.YokeSeconds);
                return;
            }
            if (!Work(v, ref task, task.Target)) return;
            Pen p = em.GetComponentData<Pen>(task.Entity);
            Entity to = Rotation.Neighbour(em, task.Entity, out int3 gate, out byte blocked);
            p.MoveBlocked = blocked;
            if (blocked == Rotation.Free && Rotation.Move(em, task.Entity, to, gate))
            {
                p.MoveOrder = false;
                ColonyLog.Post(em, "O rebanho mudou de pasto.", MessageKind.Work, gate, v);
            }
            em.SetComponentData(task.Entity, p);
            Finish(v);
        }

        /// <summary>A guard wolf of theirs (or one with no keeper) hungry, or hurt and not bandaged
        /// today: its keeper takes it a meat or a bandage (EXTRA-1 D).</summary>
        bool TryTendWolf(Entity v)
        {
            EntityManager em = EntityManager;
            Villager who = em.GetComponentData<Villager>(v);
            if (!WolfTraining.Qualified(who)) return false;
            using var q = Lookup.Of<WildAnimal>(em);
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                WildAnimal a = em.GetComponentData<WildAnimal>(e);
                if (!GuardWolves.IsGuard(a)) continue;
                bool mine = a.KeeperId == who.Id;
                if (!mine && (GuardWolves.HasKeeper(em, a) || GuardWolves.Count(em, who.Id) >= FaunaRules.GuardsPerKeeper)) continue;
                if (_objectUse.TryGetValue(e, out Entity other) && em.Exists(other) && other != v) continue;
                Item item;
                if (a.DaysUnfed >= 1 && a.FedDay != _time.Day && Available(v, Item.Meat, FaunaRules.GuardMeatPerDay)) item = Item.Meat;
                else if (a.Health < a.MaxHealth && a.TreatedDay != _time.Day && Available(v, Item.Bandage, 1)) item = Item.Bandage;
                else continue;
                int3 cell = (int3)math.floor(a.Position);
                if (Unreachable(cell)) continue;
                _objectUse[e] = v;
                Begin(v, new VillagerTask { Kind = TaskKind.TendWolf, Entity = e, Target = cell, Item = item, Count = item == Item.Meat ? FaunaRules.GuardMeatPerDay : 1 },
                    item == Item.Meat ? "levando carne ao lobo" : "tratando o lobo");
                return true;
            }
            return false;
        }

        void DoTendWolf(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            // EXTRA-3: a mesma tarefa leva a comida do mascote (Item a comida dele).
            bool pet = em.HasComponent<WildAnimal>(task.Entity) && Pets.IsPet(em.GetComponentData<WildAnimal>(task.Entity));
            if (!em.HasComponent<WildAnimal>(task.Entity) || !(pet || GuardWolves.IsGuard(em.GetComponentData<WildAnimal>(task.Entity)))) { _objectUse.Remove(task.Entity); Finish(v); return; }
            WildAnimal a = em.GetComponentData<WildAnimal>(task.Entity);
            if (task.Step < 2)
            {
                if (!Fetch(v, ref task, task.Item, task.Count)) return;
                Next(v, ref task, 2, task.Item != Item.Bandage ? FaunaRules.GuardFeedSeconds : FaunaRules.GuardTreatSeconds);
                return;
            }
            Carrying held = Carried(v);
            if (held.Item != task.Item || held.Count < task.Count) { _objectUse.Remove(task.Entity); Finish(v); return; }
            int3 cell = (int3)math.floor(a.Position);
            if (math.distancesq(em.GetComponentData<VillagerBody>(v).Position, a.Position) > 9f)
            {
                if (Nav.Expansions > PathBudget) return;
                if (++task.Index > 5 || !StartWalk(v, cell)) { _objectUse.Remove(task.Entity); Fail(v, cell, pet ? "mascote fora de alcance" : "lobo fora de alcance"); return; }
                task.Target = cell;
                Begin(v, task, pet ? "levando comida ao mascote" : task.Item == Item.Meat ? "levando carne ao lobo" : "tratando o lobo");
                return;
            }
            if (!Work(v, ref task, cell)) return;
            SetCarried(v, held.Item, held.Count - task.Count);
            int keeper = em.GetComponentData<Villager>(v).Id;
            if (pet) Pets.Fed(em, task.Entity, _time.Day);
            else if (task.Item == Item.Meat) GuardWolves.Fed(em, task.Entity, keeper, _time.Day);
            else GuardWolves.Treated(em, task.Entity, keeper, _time.Day);
            _objectUse.Remove(task.Entity);
            Finish(v);
        }

        /// <summary>Ground of their own fields left to till, in a season for sowing.</summary>
        bool AnyUntilled(Entity v)
        {
            if (!Seasons.CanSow(_time.Season)) return false;
            EntityManager em = EntityManager;
            using NativeArray<Entity> fields = _fields.ToEntityArray(Allocator.Temp);
            foreach (Entity f in fields)
            {
                Field field = em.GetComponentData<Field>(f);
                if (field.Crop == Crop.Fallow) continue;
                DynamicBuffer<FieldCell> cells = em.GetBuffer<FieldCell>(f, true);
                for (int i = 0; i < cells.Length; i++)
                    if (cells[i].Stage == CropStage.Untilled && Ours(v, field.Ground(i))) return true;
            }
            return false;
        }

        /// <summary>A farmer with ground to till, a plough in the stock and an ox chosen for the
        /// plough puts the ox to it first (EXTRA-1 C); by day only.</summary>
        bool TryYoke(Entity v)
        {
            EntityManager em = EntityManager;
            if (_time.IsNight || Ploughing.OxOf(em, v) != Entity.Null || !Available(v, Item.Plough, 1) || !AnyUntilled(v)) return false;
            using var q = Lookup.Of<Animal>(em);
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                Animal ox = em.GetComponentData<Animal>(e);
                if (!ox.IsOx || ox.Use != OxUse.Plough || ox.Yoke != Entity.Null || !em.Exists(ox.Pen) || !OurHerd(v, ox)) continue;
                if (_objectUse.TryGetValue(e, out Entity other) && em.Exists(other) && other != v) continue;
                _objectUse[e] = v;
                Begin(v, new VillagerTask { Kind = TaskKind.Yoke, Entity = e, Target = (int3)math.floor(ox.Position), Item = Item.Plough, Count = 1 }, "buscando o arado");
                return true;
            }
            return false;
        }

        void DoYoke(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            bool free = em.HasComponent<Animal>(task.Entity) && em.GetComponentData<Animal>(task.Entity).Yoke == Entity.Null
                        && em.GetComponentData<Animal>(task.Entity).Use == OxUse.Plough && em.Exists(em.GetComponentData<Animal>(task.Entity).Pen);
            if (!free) { _objectUse.Remove(task.Entity); Finish(v); return; }
            Animal ox = em.GetComponentData<Animal>(task.Entity);
            if (task.Step < 2)
            {
                if (!Fetch(v, ref task, Item.Plough, 1)) return;
                Next(v, ref task, 2);
                return;
            }
            if (task.Step == 2)
            {
                Pen p = em.GetComponentData<Pen>(ox.Pen);
                if (!Nav.TryStandNear(ref _w, p.Min.xz - 1, p.Min.y, 3, out int3 spot) || !StartWalk(v, spot)) { _objectUse.Remove(task.Entity); Fail(v, p.Min, "sem caminho até o cercado"); return; }
                Next(v, ref task, 3, HerdRules.YokeSeconds);
                SetStatus(v, "atrelando o boi ao arado");
                return;
            }
            if (!Work(v, ref task, (int3)math.floor(ox.Position))) return;
            Carrying held = Carried(v);
            if (held.Item != Item.Plough || held.Count < 1) { _objectUse.Remove(task.Entity); Finish(v); return; }
            SetCarried(v, held.Item, held.Count - 1);
            Ploughing.Yoke(em, task.Entity, v);
            _objectUse.Remove(task.Entity);
            Finish(v);
        }

        // ------------------------------------------------------------------ the trapper

        /// <summary>Out to the snares, a fair way from the banner, now and then.</summary>
        bool TryHunt(Entity v)
        {
            EntityManager em = EntityManager;
            if (CoolingDown(v, TaskKind.Hunt)) return false;
            HuntingArea? area = Hunting.Area(em, _colony);
            using var q = Lookup.Of<WildAnimal>(em);
            using var animals = q.ToEntityArray(Allocator.Temp);
            float3 at = em.GetComponentData<VillagerBody>(v).Position;
            Entity target = Entity.Null;
            float best = float.MaxValue;
            foreach (Entity e in animals)
            {
                WildAnimal a = em.GetComponentData<WildAnimal>(e);
                if (!Hunting.IsTarget(a, area) || Unreachable((int3)math.floor(a.Position))) continue;
                if (_objectUse.TryGetValue(e, out Entity other) && em.Exists(other) && other != v) continue;
                float d = math.distancesq(a.Position, at);
                if (d < best) { best = d; target = e; }
            }
            if (target == Entity.Null) return TryHuntSwamp(v, area);
            _objectUse[target] = v;
            Begin(v, new VillagerTask { Kind = TaskKind.Hunt, Entity = target, Timer = PetRules.HuntAimSeconds(Pets.HuntWolves(em, v)) }, "caçando");
            return true;
        }

        bool HuntActive(Entity v, Entity target) =>
            EntityManager.HasComponent<WildAnimal>(target) &&
            Hunting.IsTarget(EntityManager.GetComponentData<WildAnimal>(target), Hunting.Area(EntityManager, _colony)) &&
            Hunting.Eligible(EntityManager, v, _rules);

        bool InHuntingRange(Entity v, WildAnimal a)
        {
            float3 from = EntityManager.GetComponentData<VillagerBody>(v).Position + new float3(0, 1.5f, 0);
            float3 delta = a.Position + new float3(0, a.Kind == WildAnimalKind.Deer ? 1f : 0.4f, 0) - from;
            float d = math.length(delta);
            // EXTRA-3: cada lobo do caçador junto dele (até 3) alcança mais longe.
            if (d > Combat.BowReach + PetRules.HuntReach(Pets.HuntWolves(EntityManager, v))) return false;
            for (float i = 0.25f; i < d; i += 0.25f)
            {
                int3 cell = (int3)math.floor(from + delta * (i / d));
                if (!_w.IsLoaded(cell) || _w.IsSolid(cell) || _w.HasObject(cell)) return false;
            }
            return true;
        }

        void DoHunt(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (!em.HasComponent<WildAnimal>(task.Entity)) { DoHuntSwamp(v, task); return; }
            if (!HuntActive(v, task.Entity)) { Finish(v); return; }
            WildAnimal a = em.GetComponentData<WildAnimal>(task.Entity);
            if (a.Health <= 0f) { Finish(v); return; }
            int3 cell = (int3)math.floor(a.Position);
            if (!InHuntingRange(v, a))
            {
                if (Nav.Expansions > PathBudget) return;
                if (++task.Index > 5 || !StartWalk(v, cell))
                {
                    Hunting.Mark(em, task.Entity, false);
                    ColonyLog.Post(em, "Caça cancelada. O animal está fora de alcance.", MessageKind.Villager, cell, v);
                    Fail(v, cell, "presa fora de alcance");
                    return;
                }
                task.Timer = PetRules.HuntAimSeconds(Pets.HuntWolves(em, v)); // EXTRA-3: mira mais curta com os lobos
                task.Target = cell;
                Begin(v, task, "seguindo a presa");
                return;
            }
            if (!Work(v, ref task, cell)) return;
            a.Health = 0;
            a.Marked = false;
            Pets.FedByKill(em, v, ref a, _time.Day); // EXTRA-3: os lobos do caçador comem da presa
            em.SetComponentData(task.Entity, a);
            GainExperience(v);
            Finish(v);
        }

        bool TryCheckSnares(Entity v)
        {
            if (CoolingDown(v, TaskKind.CheckSnares)) return false;
            EntityManager em = EntityManager;
            if (!HomeSpot(v, out int3 banner)) return false; // round their own settlement (BASE-3)
            float angle = _random.NextFloat(0f, 6.283f);
            var column = (int2)math.round(banner.xz + new float2(math.cos(angle), math.sin(angle)) * _random.NextFloat(14f, 24f));
            if (!Nav.TryStandNear(ref _w, column, banner.y, 8, out int3 spot) || Unreachable(spot)) { _needCooldown[(v, TaskKind.CheckSnares)] = _now + 20.0; return false; }
            Begin(v, new VillagerTask { Kind = TaskKind.CheckSnares, Target = spot }, "indo ver as armadilhas");
            return true;
        }

        void DoCheckSnares(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (task.Step == 0)
            {
                if (!StartWalk(v, task.Target)) { Fail(v, task.Target, "sem caminho até as armadilhas"); return; }
                Next(v, ref task, 1, 15f);
                return;
            }
            if (!Work(v, ref task, task.Target)) return;
            _needCooldown[(v, TaskKind.CheckSnares)] = _now + 60.0;
            Finish(v);
            // Half the time something is in a snare, if the region has animals.
            if (_random.NextFloat() >= 0.5f) return;
            int2 region = Regions.Of(task.Target.xz);
            FaunaPopulation wild = Fauna.Get(em, _colony, region);
            if (wild.Rabbits == 0) return;
            GainExperience(v);
            switch (TrapperRules.Of(em))
            {
                case CatchPolicy.Meat:
                    // Sparing the females, a snared doe is let go (EXTRA-1 E).
                    if (Hunting.Spares(Hunting.Area(em, _colony)) ? Fauna.TakeMale(em, _colony, region, deer: false) : Fauna.Take(em, _colony, region, deer: false))
                    {
                        StockpileOps.Drop(em, Item.Meat, 2, em.GetComponentData<VillagerBody>(v).Feet);
                        StockpileOps.Drop(em, Item.Hide, 1, em.GetComponentData<VillagerBody>(v).Feet);
                    }
                    break;
                default:
                    SetStatus(v, "soltou um coelho da armadilha");
                    break; // caught and let go: nobody is harmed
            }
        }

        // ------------------------------------------------------------------ colds

        bool TryDrinkTea(Entity v)
        {
            // Tea cures a cold at once; a fever needs treating beside the bed.
            if (!EntityManager.HasComponent<Illness>(v) || EntityManager.GetComponentData<Illness>(v).Kind != IllnessKind.Cold
                || !Available(v, Item.HerbalTea, 1)) return false;
            Begin(v, new VillagerTask { Kind = TaskKind.DrinkTea, Item = Item.HerbalTea, Count = 1 }, "indo tomar um chá");
            return true;
        }

        void DoDrinkTea(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (task.Step <= 1)
            {
                if (!Fetch(v, ref task, Item.HerbalTea, 1)) return;
                Next(v, ref task, 2, 2f);
                return;
            }
            task.Timer -= _dt;
            em.SetComponentData(v, task);
            if (task.Timer > 0f) { SetStatus(v, "tomando chá"); return; }
            Carrying c = Carried(v);
            if (c.Item == Item.HerbalTea && c.Count > 0) SetCarried(v, c.Item, c.Count - 1);
            if (em.HasComponent<Illness>(v) && em.GetComponentData<Illness>(v).Kind == IllnessKind.Cold)
            {
                Illness ill = em.GetComponentData<Illness>(v);
                ill.HadTea = true;
                em.SetComponentData(v, ill);
                Colds.Recover(em, v, _now);
            }
            Finish(v);
        }

        // ------------------------------------------------------------------ fever

        /// <summary>In bed with a fever: the infirmary's, else their own, else the floor; and there they stay.</summary>
        void BedRest(Entity v)
        {
            Entity bed = ChooseBed(v);
            if (bed != Entity.Null) _objectUse[bed] = v;
            if (bed != Entity.Null) _sleepingIn[v] = bed; else _sleepingIn.Remove(v);
            Begin(v, new VillagerTask { Kind = TaskKind.Sleep, Entity = bed }, "de cama, com febre");
        }

        /// <summary>A food in a stockpile within reach of a bedridden villager, if any.</summary>
        bool FoodNearby(Entity v, out Item food)
        {
            EntityManager em = EntityManager;
            food = default;
            bool found = false;
            float3 at = em.GetComponentData<VillagerBody>(v).Position;
            using NativeArray<Entity> piles = _stockpiles.ToEntityArray(Allocator.Temp);
            foreach (Entity p in piles)
            {
                Stockpile sp = em.GetComponentData<Stockpile>(p);
                DynamicBuffer<StockpileSlot> slots = em.GetBuffer<StockpileSlot>(p, true);
                for (int i = 0; i < slots.Length; i++)
                {
                    if (slots[i].Outside || slots[i].Count <= 0 || !ItemCatalog.IsFood(slots[i].Item)) continue;
                    if (math.distance(at, sp.SlotCell(i)) > IllnessRules.FoodReach || !Ours(v, sp.Min)) continue;
                    food = slots[i].Item;
                    found = true;
                    if (!ItemCatalog.IsRaw(food)) return true; // o cru só se não houver outra coisa por perto
                }
            }
            return found;
        }

        bool TryEatNearby(Entity v)
        {
            if (CoolingDown(v, TaskKind.Eat) || !FoodNearby(v, out Item food)) return false;
            Begin(v, new VillagerTask { Kind = TaskKind.Eat, Item = food, Count = 1 }, "indo comer");
            return true;
        }

        /// <summary>Someone has a fever and has not been treated today: the healer takes tea to
        /// them; with no healer able to (none, or ill), anyone takes it, slower and to half effect.</summary>
        bool TryTreatFever(Entity v)
        {
            if (!_anyFever) return false;
            EntityManager em = EntityManager;
            if (em.HasComponent<Child>(v) || IsVisitor(v)) return false;
            bool ill = Colds.HasFever(em, v);
            if (ill && v != _feverHelper) return false;
            bool healer = IsHealerAble(v);
            // H4-2: o curandeiro usa o tônico de febre (pela regra, acima da reserva): cura num tratamento.
            Item remedy = healer && HealerUsesPotion(v, Potion.Fever) ? Item.FeverTonic : Item.HerbalTea;
            if (!Available(v, remedy, 1)) return false;
            if (!healer && HealerAble()) return false; // the healer will see to it
            float3 at = em.GetComponentData<VillagerBody>(v).Position;
            Entity best = Entity.Null;
            float bestD = float.MaxValue;
            using NativeArray<Entity> all = _villagers.ToEntityArray(Allocator.Temp);
            foreach (Entity o in all)
            {
                if (o == v || !Colds.HasFever(em, o) || !Neighbours(v, o)) continue;
                if (em.GetComponentData<Illness>(o).TreatedDay == _time.Day) continue; // once a day
                int3 f = (int3)math.floor(em.GetComponentData<VillagerBody>(o).Position);
                if (IsReserved(f, v)) continue;
                // The nearest; up from a fever bed themself, the one most ill (least health).
                float d = ill ? em.GetComponentData<VillagerNeeds>(o).Health : math.distancesq(at, em.GetComponentData<VillagerBody>(o).Position);
                if (d < bestD) { bestD = d; best = o; }
            }
            if (best == Entity.Null) return false;
            int3 feet = (int3)math.floor(em.GetComponentData<VillagerBody>(best).Position);
            if (!Reserve(feet, v)) return false;
            Begin(v, new VillagerTask { Kind = TaskKind.TreatPatient, Entity = best, Target = feet, Item = remedy, Count = 1 },
                remedy == Item.FeverTonic ? "levando o tônico a quem tem febre" : "levando chá a quem tem febre");
            return true;
        }

        /// <summary>Everyone has a fever: the least ill gets up at most once a day and does one
        /// thing, treating the one most ill or, without tea, eating; then back to bed.</summary>
        bool HelperUp(Entity v)
        {
            if (_helperUpDay.TryGetValue(v, out int day) && day == _time.Day) return false;
            _helperUpDay[v] = _time.Day; // up today, whether or not there is anything to do
            return TryTreatFever(v) || TryEat(v);
        }

        /// <summary>Someone in bed with a fever is hungry and no food is within their reach: the
        /// healer (or, with none up to it, anyone free) takes them a food from the stock.</summary>
        bool TryBringFood(Entity v)
        {
            if (!_anyFever) return false;
            EntityManager em = EntityManager;
            if (em.HasComponent<Child>(v) || IsVisitor(v) || Colds.HasFever(em, v)) return false;
            if (!IsHealerAble(v) && HealerAble()) return false; // the healer will see to it
            Item food = default;
            foreach (Item f in ItemCatalog.Foods)
                if (Available(v, f, 1)) { food = f; break; }
            if (!ItemCatalog.IsFood(food)) return false;
            using NativeArray<Entity> all = _villagers.ToEntityArray(Allocator.Temp);
            foreach (Entity o in all)
            {
                if (o == v || !Colds.HasFever(em, o) || o == _feverHelper || !Neighbours(v, o)) continue;
                if (em.GetComponentData<VillagerNeeds>(o).Food >= VillagerRules.EatBelow(em, o) || FoodNearby(o, out _)) continue;
                // Reserved a step above their feet, so a treatment on its way does not keep the food back.
                int3 mark = (int3)math.floor(em.GetComponentData<VillagerBody>(o).Position) + new int3(0, 2, 0);
                if (IsReserved(mark, v) || !Reserve(mark, v)) continue;
                Begin(v, new VillagerTask { Kind = TaskKind.BringFood, Entity = o, Target = mark, Item = food, Count = 1 }, "levando comida a quem tem febre");
                return true;
            }
            return false;
        }

        void DoBringFood(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (!em.Exists(task.Entity) || !Colds.HasFever(em, task.Entity)) { Finish(v); return; }
            if (task.Step <= 1)
            {
                if (!Fetch(v, ref task, task.Item, 1)) return;
                Next(v, ref task, 2);
                return;
            }
            int3 patient = (int3)math.floor(em.GetComponentData<VillagerBody>(task.Entity).Position);
            if (task.Step == 2)
            {
                if (!WalkToWork(v, patient)) { Fail(v, task.Target, "sem caminho até quem tem febre"); return; }
                Next(v, ref task, 3, IllnessRules.FoodHandSeconds);
                SetStatus(v, "levando comida a quem tem febre");
                return;
            }
            if (math.distance(em.GetComponentData<VillagerBody>(v).Position, em.GetComponentData<VillagerBody>(task.Entity).Position) > 2.5f)
            {
                Next(v, ref task, 2);
                return;
            }
            if (!Work(v, ref task, patient)) return;
            Carrying c = Carried(v);
            if (c.Item != task.Item || c.Count <= 0) { Fail(v, task.Target, "sem comida"); return; }
            SetCarried(v, c.Item, c.Count - 1);
            // Eaten there, in bed.
            VillagerNeeds needs = em.GetComponentData<VillagerNeeds>(task.Entity);
            needs.Food = math.min(1f, needs.Food + ItemCatalog.FoodValue(task.Item) * Governance.MealFactor(_rationing) // H3-3: Racionamento
                * CraftQualities.Effect(Pieces.Use(em, HomeOf(task.Entity), task.Item))); // Ofícios: a qualidade da refeição
            em.SetComponentData(task.Entity, needs);
            if (em.HasBuffer<MealMemory>(task.Entity)) Meals.Remember(em.GetBuffer<MealMemory>(task.Entity), task.Item);
            Finish(v);
        }

        bool IsHealerAble(Entity v)
        {
            Villager who = EntityManager.GetComponentData<Villager>(v);
            return who.Profession == Profession.Healer && !who.Retired && !who.IsTrader && !Colds.HasFever(EntityManager, v);
        }

        /// <summary>A healer of the village who is up to treating (not ill with a fever themself).</summary>
        bool HealerAble()
        {
            using NativeArray<Entity> all = _villagers.ToEntityArray(Allocator.Temp);
            foreach (Entity o in all)
                if (!EntityManager.HasComponent<Child>(o) && IsHealerAble(o)) return true;
            return false;
        }

        void DoTreatPatient(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (!em.Exists(task.Entity) || !Colds.HasFever(em, task.Entity)
                || em.GetComponentData<Illness>(task.Entity).TreatedDay == _time.Day) { Finish(v); return; }
            Item remedy = task.Item == Item.FeverTonic ? Item.FeverTonic : Item.HerbalTea;
            if (task.Step <= 1)
            {
                if (!Fetch(v, ref task, remedy, 1)) return;
                Next(v, ref task, 2);
                return;
            }
            int3 patient = (int3)math.floor(em.GetComponentData<VillagerBody>(task.Entity).Position);
            if (task.Step == 2)
            {
                if (!WalkToWork(v, patient, includeTarget: false)) { Fail(v, patient, "sem caminho até quem tem febre"); return; }
                task.Target = patient;
                Next(v, ref task, 3, IsHealerAble(v) ? IllnessRules.HealerTreatSeconds : IllnessRules.LaymanTreatSeconds);
                SetStatus(v, "tratando a febre");
                return;
            }
            // The patient may have been carried to a bed meanwhile: beside them, or walk again.
            if (math.distance(em.GetComponentData<VillagerBody>(v).Position, em.GetComponentData<VillagerBody>(task.Entity).Position) > 2.5f)
            {
                Next(v, ref task, 2);
                return;
            }
            if (!Work(v, ref task, patient)) return;
            Carrying c = Carried(v);
            if (c.Item != remedy || c.Count <= 0) { Fail(v, patient, "sem " + ItemCatalog.Name(remedy).ToLowerInvariant()); return; }
            SetCarried(v, c.Item, c.Count - 1);
            if (remedy == Item.FeverTonic)
            {
                Alchemy.Apply(em, task.Entity, Potion.Fever, _now, em.GetComponentData<VillagerBody>(v).Feet);
                Lives.OnCuredBy(em, task.Entity, v);
                Deeds.Add(em, v, DeedKind.Treated);
                GainExperience(v);
                Finish(v);
                return;
            }
            bool healer = IsHealerAble(v);
            VillagerBody lying = em.GetComponentData<VillagerBody>(task.Entity);
            bool infirmary = lying.Sleeping && _sleepingIn.TryGetValue(task.Entity, out Entity bed) && em.Exists(bed) && Colds.IsInfirmary(em, bed);
            string name = em.GetComponentData<Villager>(task.Entity).Name.ToString();
            if (Colds.Treat(em, task.Entity, healer, infirmary, _time.Day, _now))
            {
                ColonyLog.Post(em, $"{name} sarou da febre.", MessageKind.Villager, null, task.Entity);
                Lives.OnCuredBy(em, task.Entity, v); // H3-4: a tie with who cured them
            }
            Deeds.Add(em, v, DeedKind.Treated);
            if (healer) GainExperience(v);
            Finish(v);
        }

        // ------------------------------------------------------------------ sick pens

        /// <summary>A sick pen nobody has treated yet, and tea in stock: the healer or the shepherd takes it there.</summary>
        bool TryTreatPen(Entity v)
        {
            EntityManager em = EntityManager;
            using var q = Lookup.Of<Pen>(em);
            // H4-2: o tônico de febre cura o cercado de uma vez (o curandeiro, pela regra).
            Item remedy = IsHealerAble(v) && HealerUsesPotion(v, Potion.Fever) ? Item.FeverTonic : Item.HerbalTea;
            if (q.IsEmpty || !Available(v, remedy, 1)) return false;
            using var pens = q.ToEntityArray(Allocator.Temp);
            foreach (Entity pen in pens)
            {
                Pen p = em.GetComponentData<Pen>(pen);
                if (!p.Sick || p.TreatedDay > 0 || !Ours(v, p.Min)) continue;
                if (IsReserved(p.Min, v) || !Reserve(p.Min, v)) continue;
                Begin(v, new VillagerTask { Kind = TaskKind.TreatPen, Entity = pen, Item = remedy, Count = 1, Target = p.Min },
                    remedy == Item.FeverTonic ? "levando o tônico ao cercado" : "levando chá ao cercado");
                return true;
            }
            return false;
        }

        void DoTreatPen(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (!em.Exists(task.Entity) || !em.HasComponent<Pen>(task.Entity)) { Finish(v); return; }
            Pen pen = em.GetComponentData<Pen>(task.Entity);
            if (!pen.Sick || pen.TreatedDay > 0) { Finish(v); return; }
            Item remedy = task.Item == Item.FeverTonic ? Item.FeverTonic : Item.HerbalTea;
            if (task.Step <= 1)
            {
                if (!Fetch(v, ref task, remedy, 1)) return;
                Next(v, ref task, 2);
                return;
            }
            if (task.Step == 2)
            {
                if (!Nav.TryStandNear(ref _w, pen.Min.xz - 1, pen.Min.y, 3, out int3 spot) || !StartWalk(v, spot)) { Fail(v, pen.Min, "sem caminho até o cercado"); return; }
                Next(v, ref task, 3, IllnessRules.PenTreatSeconds);
                SetStatus(v, "tratando os animais");
                return;
            }
            if (!Work(v, ref task, task.Target)) return;
            Carrying c = Carried(v);
            if (c.Item != remedy || c.Count <= 0) { Fail(v, pen.Min, "sem " + ItemCatalog.Name(remedy).ToLowerInvariant()); return; }
            SetCarried(v, c.Item, c.Count - 1);
            if (remedy == Item.FeverTonic)
            {
                Pens.CuredNow(em, task.Entity);
                StockpileOps.Drop(em, Item.Flask, 1, em.GetComponentData<VillagerBody>(v).Feet);
                Deeds.Add(em, v, DeedKind.Treated);
                ColonyLog.Post(em, $"{em.GetComponentData<Villager>(v).Name} curou os animais do cercado com o tônico de febre.", MessageKind.Work, pen.Min, v);
                Finish(v);
                return;
            }
            Pens.Treated(em, task.Entity, _time.Day);
            Deeds.Add(em, v, DeedKind.Treated);
            ColonyLog.Post(em, $"{em.GetComponentData<Villager>(v).Name} tratou os animais do cercado com chá de ervas.", MessageKind.Work, pen.Min, v);
            Finish(v);
        }

        // ------------------------------------------------------------------ bees

        /// <summary>A farmer gathers a hive holding at least a whole comb.</summary>
        bool TryGatherHoney(Entity v)
        {
            EntityManager em = EntityManager;
            using NativeArray<Entity> parts = _objects.ToEntityArray(Allocator.Temp);
            foreach (Entity e in parts)
            {
                if (!em.HasComponent<Hive>(e) || em.GetComponentData<Hive>(e).Stored < 1f) continue;
                int3 at = em.GetComponentData<MechanicalPart>(e).Anchor;
                if (!Ours(v, at) || IsReserved(at, v) || Unreachable(at) || !Reserve(at, v)) continue;
                Begin(v, new VillagerTask { Kind = TaskKind.GatherHoney, Entity = e, Target = at }, "colhendo mel");
                return true;
            }
            return false;
        }

        void DoGatherHoney(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (!em.Exists(task.Entity) || !em.HasComponent<Hive>(task.Entity)) { Finish(v); return; }
            if (task.Step == 0)
            {
                if (!WalkToStation(v, task.Entity, task.Target)) { Fail(v, task.Target, "sem caminho até a colmeia"); return; }
                Next(v, ref task, 1, 3f);
                return;
            }
            if (!Work(v, ref task, task.Target)) return;
            Hive hive = em.GetComponentData<Hive>(task.Entity);
            int combs = (int)hive.Stored;
            hive.Stored -= combs;
            em.SetComponentData(task.Entity, hive);
            int3 feet = em.GetComponentData<VillagerBody>(v).Feet;
            if (combs > 0)
            {
                // An experienced farmer with a smoker in the village calms the bees: half as much again.
                Villager keeper = em.GetComponentData<Villager>(v);
                bool smoke = Professions.Level(keeper.Experience) >= 1 && Settlements.Stock(em, HomeOf(v)).Get(Item.Smoker) > 0;
                int honey = smoke ? combs + (combs + 1) / 2 : combs;
                StockpileOps.Drop(em, Item.Honey, honey, feet);
                StockpileOps.Drop(em, Item.Wax, honey, feet);
                GainExperience(v);
            }
            Finish(v);
        }

        // ------------------------------------------------------------------ fishing

        readonly List<int3> _fishStart = new List<int3>(1), _fishRegion = new List<int3>(600);
        readonly Dictionary<int3, int> _fishTaken = new Dictionary<int3, int>();
        int _fishDay = -1;

        /// <summary>Fish a pond spot gives a day before it thins out (it comes back the next day).</summary>
        public const int FishPerSpotPerDay = 6;

        /// <summary>Is this water deep and wide enough to fish in (half full, twenty connected cells)?</summary>
        bool FishableWater(int3 water)
        {
            if (_w.Water(water) < Water.Max / 2) return false;
            var seen = new HashSet<int3> { water };
            var queue = new Queue<int3>();
            queue.Enqueue(water);
            while (queue.Count > 0 && seen.Count < 20)
            {
                int3 p = queue.Dequeue();
                for (int d = 0; d < 6; d++)
                {
                    int3 n = p + VoxelMath.FaceDirections[d];
                    if (seen.Contains(n) || _w.Water(n) < Water.Max / 2) continue;
                    seen.Add(n);
                    queue.Enqueue(n);
                }
            }
            return seen.Count >= 20;
        }

        /// <summary>A fisher with a rod looks for a bank near them: a cell they can stand on beside
        /// fishable water at their feet or just below.</summary>
        bool TryFish(Entity v)
        {
            if (CoolingDown(v, TaskKind.Fish)) return false;
            EntityManager em = EntityManager;
            if (_time.Day != _fishDay) { _fishDay = _time.Day; _fishTaken.Clear(); }
            _fishStart.Clear();
            _fishStart.Add(em.GetComponentData<VillagerBody>(v).Feet);
            Nav.Flood(ref _w, _fishStart, 600, _fishRegion);
            foreach (int3 bank in _fishRegion)
            for (int s = 0; s < 4; s++)
            {
                int2 d = s == 0 ? new int2(1, 0) : s == 1 ? new int2(-1, 0) : s == 2 ? new int2(0, 1) : new int2(0, -1);
                for (int dy = 0; dy >= -1; dy--)
                {
                    int3 water = bank + new int3(d.x, dy, d.y);
                    if (!FishableWater(water)) continue;
                    if (Surge.Contaminated(em, ((float3)water).xz + 0.5f)) continue; // H4-7: não se pesca na água contaminada
                    if (IsReserved(water, v) || !Reserve(water, v)) continue;
                    Begin(v, new VillagerTask { Kind = TaskKind.Fish, Target = water, Index = s }, "indo pescar");
                    if (!StartWalk(v, bank)) { Finish(v); continue; }
                    return true;
                }
            }
            SetStatus(v, "sem água para pescar", IdleReason.NoWork);
            _needCooldown[(v, TaskKind.Fish)] = _now + 30.0;
            return false;
        }

        void DoFish(Entity v, VillagerTask task)
        {
            if (task.Step == 0)
            {
                // At the bank: a fish takes 20 to 40 s; longer where the spot has been fished today.
                int3 region = Exploration.RegionOf(task.Target);
                _fishTaken.TryGetValue(region, out int taken);
                float wait = _random.NextFloat(20f, 40f) * (taken >= FishPerSpotPerDay ? 2.5f : 1f);
                Next(v, ref task, 1, wait);
                SetStatus(v, "pescando");
                return;
            }
            if (!Work(v, ref task, task.Target)) return;
            int3 spot = Exploration.RegionOf(task.Target);
            _fishTaken.TryGetValue(spot, out int n);
            _fishTaken[spot] = n + 1;
            // H4-1: no lago de um salão profundo só há peixe cego.
            bool blind = DeepHalls.At(DeepHalls.Map(EntityManager), (float3)task.Target + 0.5f) >= 0;
            StockpileOps.Drop(EntityManager, blind ? Item.BlindFish : Item.Fish, 1, EntityManager.GetComponentData<VillagerBody>(v).Feet);
            Deeds.Add(EntityManager, v, DeedKind.Fished);
            GainExperience(v);
            Finish(v);
        }

        /// <summary>A farmer who knows the trade plants saplings at the spots the player marked.</summary>
        bool TryPlantTree(Entity v)
        {
            EntityManager em = EntityManager;
            if (!em.HasBuffer<TreePlantOrder>(_colony) || !Seasons.CanSow(_time.Season)) return false;
            if (Professions.Level(em.GetComponentData<Villager>(v).Experience) < 1) return false;
            DynamicBuffer<TreePlantOrder> orders = em.GetBuffer<TreePlantOrder>(_colony);
            if (orders.Length == 0 || !Available(v, Item.Sapling, 1)) return false;
            for (int i = 0; i < orders.Length; i++)
            {
                int3 spot = orders[i].Spot;
                if (!Ours(v, spot) || IsReserved(spot, v) || Unreachable(spot) || !Reserve(spot, v)) continue;
                Begin(v, new VillagerTask { Kind = TaskKind.PlantTree, Item = Item.Sapling, Count = 1, Target = spot }, "plantando uma árvore");
                return true;
            }
            return false;
        }

        void DoPlantTree(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (task.Step <= 1)
            {
                if (!Fetch(v, ref task, Item.Sapling, 1)) return;
                Next(v, ref task, 2);
                return;
            }
            if (task.Step == 2)
            {
                if (!WalkToWork(v, task.Target, includeTarget: true)) { Fail(v, task.Target, "sem caminho até a cova"); return; }
                Next(v, ref task, 3, 2f);
                return;
            }
            if (!Work(v, ref task, task.Target)) return;
            Carrying c = Carried(v);
            if (c.Item != Item.Sapling || c.Count <= 0) { Next(v, ref task, 0); return; }
            SetCarried(v, c.Item, c.Count - 1);
            Saplings.Plant(em, _colony, task.Target);
            AncientForests.Planted(em, task.Target, _time.Day); // H4-5: +1 dentro da floresta, até +3 por dia
            DynamicBuffer<TreePlantOrder> orders = em.GetBuffer<TreePlantOrder>(_colony);
            for (int i = orders.Length - 1; i >= 0; i--)
                if (orders[i].Spot.Equals(task.Target)) orders.RemoveAt(i);
            GainExperience(v);
            Finish(v);
        }

        /// <summary>A storm and nothing over their head: off to the nearest covered cell.</summary>
        bool TryShelter(Entity v)
        {
            // H2-4: num posto atacado, quem não luta foge para dentro de casa.
            bool alert = (_defense.Alert || PostAttacked(v)) && !Combat.Fighter(EntityManager, v) && !Militia.Mustered(EntityManager, v);
            if (!_storm && !alert) return false;
            EntityManager em = EntityManager;
            int3 feet = em.GetComponentData<VillagerBody>(v).Feet;
            if (Nav.IsSheltered(ref _w, feet)) return false;
            if (CoolingDown(v, TaskKind.Shelter)) return false;
            _shelterStart.Clear();
            _shelterStart.Add(feet);
            Nav.Flood(ref _w, _shelterStart, 400, _shelterRegion);
            foreach (int3 cell in _shelterRegion)
            {
                if (!Nav.IsSheltered(ref _w, cell)) continue;
                if (!StartWalk(v, cell)) { _needCooldown[(v, TaskKind.Shelter)] = _now + 30.0; return false; }
                Begin(v, new VillagerTask { Kind = TaskKind.Shelter, Target = cell, Step = 1 }, "correndo da tempestade");
                return true;
            }
            _needCooldown[(v, TaskKind.Shelter)] = _now + 30.0; // nowhere covered near: they carry on, and look again later
            return false;
        }

        void DoShelter(Entity v, VillagerTask task)
        {
            bool post = PostAttacked(v);
            SetStatus(v, post ? "abrigado (orcs no posto)" : _defense.Alert ? "abrigado (alerta da vila)" : "abrigado da tempestade");
            if (!_storm && !_defense.Alert && !post) Finish(v);
        }

        // ------------------------------------------------------------------ defence

        /// <summary>A fighter in a raid: by the stance, hold round the rally point (engaging raiders
        /// that come near), chase the nearest raider, or fall back. Badly hurt, by their courage,
        /// they fall back too. Out of a raid: put on the gear in the stock.</summary>
        readonly List<Entity> _localEnemies = new();
        double _nextWatch, _nextPatrolWarning;

        // Patrols and wildlife only sound the alarm close to residents. A distant camp
        // must not keep the whole settlement in raid mode or prevent sleep.
        void CheckWatch(NativeArray<Entity> people)
        {
            if (_now < _nextWatch) return;
            _nextWatch = _now + 0.5;
            var em = EntityManager;
            foreach (Entity v in _alarmed) if (em.Exists(v) && Defense.FacesThreat(em, v)) Rouse(v);
            _alarmed.Clear();
            _localEnemies.Clear();
            using var patrols = Lookup.Of<Raider, OrcPatrol>(em);
            using var beasts = Lookup.Of<WildAnimal>(em);
            using var orcs = patrols.ToEntityArray(Allocator.Temp);
            using var animals = beasts.ToEntityArray(Allocator.Temp);
            bool Near(float3 at, float range)
            {
                foreach (var person in people)
                {
                    // The attack on the camp (H1-3) fights its own fight there: no alarm in the village for it.
                    if (em.HasComponent<Captive>(person) || em.HasComponent<Travelling>(person)
                        || em.HasComponent<Assaulting>(person) || (em.GetComponentData<Villager>(person).IsTrader && !em.HasComponent<NeighbourFolk>(person))) continue;
                    if (math.distancesq(em.GetComponentData<VillagerBody>(person).Position, at) <= range * range) return true;
                }
                return false;
            }
            foreach (var orc in orcs)
                if (Near(em.GetComponentData<Raider>(orc).Position, ProtectRadius)) _localEnemies.Add(orc);
            // H2-4: o bando num posto e a guarnição de um posto tomado: inimigos de quem está por perto.
            using (var posts = em.CreateEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Raider>() },
                Any = new[] { ComponentType.ReadOnly<PostRaider>(), ComponentType.ReadOnly<OrcGarrison>() },
                None = new[] { ComponentType.ReadOnly<Travelling>(), ComponentType.ReadOnly<OnJourney>() },
            }))
            using (var raiding = posts.ToEntityArray(Allocator.Temp))
                foreach (var orc in raiding)
                    if (Near(em.GetComponentData<Raider>(orc).Position, OutpostRules.DefendReach)) _localEnemies.Add(orc);
            // The orcs at their camp (H1-1) likewise: fought by whoever is near them, nobody else.
            using (var home = Lookup.Of<Raider, AtCamp>(em))
            using (var dwellers = home.ToEntityArray(Allocator.Temp))
                foreach (var orc in dwellers)
                    if (Near(em.GetComponentData<Raider>(orc).Position, ProtectRadius)) _localEnemies.Add(orc);
            // The camp's scout (H1-2) likewise, wherever it is in the world.
            using (var scouts = Lookup.Without<Travelling>.With<Raider, OrcScout>(em))
            using (var lookers = scouts.ToEntityArray(Allocator.Temp))
                foreach (var orc in lookers)
                    if (Near(em.GetComponentData<Raider>(orc).Position, ProtectRadius)) _localEnemies.Add(orc);
            // Orcs of a group met on the road (BASE-2) are fought there, by those near, like a patrol.
            using (var met = Lookup.Without<Travelling>.With<Raider, OnJourney>(em))
            using (var wayfarers = met.ToEntityArray(Allocator.Temp))
                foreach (var orc in wayfarers)
                    if (Near(em.GetComponentData<Raider>(orc).Position, ProtectRadius)) _localEnemies.Add(orc);
            foreach (var animal in animals)
            {
                var a = em.GetComponentData<WildAnimal>(animal);
                if (!a.Prey && !a.Tamed && !a.Taming && a.Health > 0 && Near(a.Position, 6)) _localEnemies.Add(animal);
            }
            // H4-3: o troll que ataca e os elementais de gelo, como os bichos: por quem está perto.
            using (var massif = Lookup.Of<MassifCreature>(em))
            using (var creatures = massif.ToEntityArray(Allocator.Temp))
                foreach (var c in creatures)
                    if (EnemyPosition(c, out float3 where) && Near(where, ProtectRadius)) _localEnemies.Add(c);
            // BASE-5, fase 2: quem luta pelas fichas contra a vila, por quem está perto.
            using (var fighters = Lookup.Of<Hearth.Fighting.Fighter>(em))
                if (!fighters.IsEmpty)
                    using (var creatures = fighters.ToEntityArray(Allocator.Temp))
                        foreach (var c in creatures)
                            if (EnemyPosition(c, out float3 where) && Near(where, ProtectRadius)) _localEnemies.Add(c);
            foreach (var person in people)
            {
                var who = em.GetComponentData<Villager>(person);
                if (!(Professions.Fights(who.Profession) || Militia.Fights(em, person)) || who.Retired || !CanDirect(em,person)) continue;
                // BASE-3/H2-4: um inimigo perto de outro assentamento não chama quem mora longe dele.
                bool alarm = _raid || _defense.Alert || LocalEnemyFor(person);
                var task = em.GetComponentData<VillagerTask>(person);
                if (!alarm)
                {
                    bool onDuty = Patrols.OnShift(who,_time.IsNight) && Patrols.Next(em,person,who,out _);
                    if (task.Kind == TaskKind.Patrol ? onDuty : !onDuty) continue;
                    if (task.Kind == TaskKind.Sleep && em.GetComponentData<VillagerNeeds>(person).Energy <= 0.5f) continue;
                    if (task.Kind == TaskKind.Equip || Carried(person).Count > 0) continue;
                }
                Rouse(person);
            }
        }

        /// <summary>Quem luta larga o que faz (menos o que não se larga) e decide já.</summary>
        void Rouse(Entity person)
        {
            var em = EntityManager;
            if (!em.HasComponent<VillagerTask>(person) || em.HasComponent<KnockedOut>(person)) return;
            var task = em.GetComponentData<VillagerTask>(person);
            if (task.Kind is TaskKind.Defend or TaskKind.MoveOrder or TaskKind.HelpUp or TaskKind.Craft
                or TaskKind.TakeProfession or TaskKind.Eat or TaskKind.TendStall or TaskKind.Dodge) return;
            if (task.Kind == TaskKind.Equip && FarFromEnemies(person)) return; // termina de vestir a armadura
            if (task.Kind == TaskKind.DrinkPotion && task.Step >= 2) return; // com a dose na mão, termina (3 s): senão, na luta, nunca beberia
            if (task.Kind == TaskKind.Haul) Release(task.Entity,person);
            if (task.Kind == TaskKind.BuildObject) UnreserveObject(task.Entity,person);
            if (task.Kind == TaskKind.Sleep)
            {
                _sleepingIn.Remove(person);
                var body = em.GetComponentData<VillagerBody>(person);
                body.Sleeping = false;
                body.Position = VillagerBody.Centre(body.Feet);
                em.SetComponentData(person,body);
            }
            DropTask(person);
            em.SetComponentData(person, new PathState());
            _think[person] = 0;
            _urgent.Add(person);
        }

        /// <summary>O corpo de quem é grande: bate-se nele de mais longe.</summary>
        float EnemyRadius(Entity e) => EntityManager.HasComponent<Hearth.Fighting.CombatBody>(e) ? EntityManager.GetComponentData<Hearth.Fighting.CombatBody>(e).Radius : 0f;

        bool EnemyPosition(Entity e, out float3 position)
        {
            var em = EntityManager;
            position = default;
            if (em.HasComponent<Raider>(e))
            {
                var r = em.GetComponentData<Raider>(e);
                position = r.Position;
                return r.Health > 0;
            }
            if (em.HasComponent<MassifCreature>(e))
            {
                // H4-3: o troll (quando ataca) e os elementais de gelo.
                MassifCreature c = em.GetComponentData<MassifCreature>(e);
                position = c.Position;
                return c.Health > 0 && (c.Kind == MassifCreatureKind.IceElemental || c.Target != 0);
            }
            if (em.HasComponent<Hearth.Fighting.Fighter>(e))
            {
                position = em.GetComponentData<Hearth.Fighting.CombatBody>(e).Position;
                return em.GetComponentData<Hearth.Fighting.Vitals>(e).Health > 0f && Hearth.Fighting.CombatFighters.AgainstTheVillage(em, e);
            }
            if (!em.HasComponent<WildAnimal>(e)) return false;
            var a = em.GetComponentData<WildAnimal>(e);
            position = a.Position;
            return !a.Tamed && !a.Taming && !a.Prey && a.Health > 0;
        }

        bool TryDefend(Entity v)
        {
            EntityManager em = EntityManager;
            if (!_raid && !_defense.Alert && !LocalEnemyFor(v)) return TryEquip(v); // H2-4: inimigo no seu assentamento
            if (TryArmour(v)) return true; // em ataque a armadura ganha, enquanto o inimigo está longe
            Villager villager = em.GetComponentData<Villager>(v);
            // An archer with a lookout post to go to fights from up there, the bow reaching farther.
            if (villager.Profession == Profession.Archer && TryLookout(v)) return true;
            float3 at = em.GetComponentData<VillagerBody>(v).Position;
            int3 rally = Defense.RallyPoint(em, HomeOf(v)); // H2-4: o de um posto é o marco
            if (_defense.Stance != Stance.Retreat && Patrols.OnShift(villager,_time.IsNight) &&
                Patrols.Next(em,v,villager,out var assignedPoint)) rally = assignedPoint;
            float health = em.GetComponentData<VillagerNeeds>(v).Health;
            float retreatBelow = 0.25f + (1f - math.saturate(Lives.FightCourage(em, v, villager) / 100f)) * 0.25f; // H3-4: marks, friends
            byte policy = Patrols.OnShift(villager, _time.IsNight) ? Patrols.Assigned(em,villager).Policy : (byte)0;
            // BASE-5, 3.16: quem luta em grupo sabe quando sair (a troca, o apoio); os outros saem sozinhos.
            bool inGroup = _fightOrders.TryGetValue(v, out var part) && part.Move != Hearth.Fighting.FightMove.Free;
            if (inGroup && part.HasStand && part.Move is Hearth.Fighting.FightMove.Behind or Hearth.Fighting.FightMove.Gather)
            {
                Begin(v, new VillagerTask { Kind = TaskKind.Defend, Timer = 1.5f }, Doing(part));
                return true;
            }
            bool fallBack = _defense.Stance == Stance.Retreat || policy == 3 || (health < retreatBelow && !inGroup) || (inGroup && part.Move == Hearth.Fighting.FightMove.Leave);
            if (fallBack) rally = Defense.RallyPoint(em, HomeOf(v));
            Entity target = Entity.Null;
            float best = float.MaxValue, bestScore = float.MaxValue;
            if (!fallBack && _raid)
            {
                // The nearest orc, but one nobody else is on yet, and first one carrying someone
                // off or running with what it stole.
                using var q = Lookup.Of<Raider>(em);
                using var raiders = q.ToEntityArray(Allocator.Temp);
                using var tq = Lookup.Of<VillagerTask, Villager>(em);
                using var tasks = tq.ToComponentDataArray<VillagerTask>(Allocator.Temp);
                using var pq = Lookup.Of<Villager, VillagerBody>(em);
                using var people = pq.ToComponentDataArray<VillagerBody>(Allocator.Temp);
                foreach (Entity r in raiders)
                {
                    if (Defense.AwayFromTheVillage(em, r)) continue;
                    Raider raider = em.GetComponentData<Raider>(r);
                    float3 rp = raider.Position;
                    if (policy == 2 && math.distance(rp, at) > HoldRadius) continue;
                    if (policy == 0 && _defense.Stance == Stance.Defensive && math.distance(rp, (float3)rally) > HoldRadius + 6f
                        && raider.Carrying == Entity.Null && raider.LootCount == 0)
                    {
                        // Holding the rally point is not watching a neighbour be beaten: an orc
                        // on top of anyone in the village is theirs to stop, wherever that is.
                        bool onSomeone = false;
                        foreach (VillagerBody body in people)
                            if (math.distancesq(body.Position, rp) <= ProtectRadius * ProtectRadius && math.distancesq(body.Position, at) > 0.01f) { onSomeone = true; break; }
                        if (!onSomeone) continue;
                    }
                    float d = math.distancesq(rp, at);
                    int takenBy = 0;
                    foreach (VillagerTask t in tasks) if (t.Kind == TaskKind.Defend && t.Entity == r) takenBy++;
                    float score = (d + 1f) * (1f + 2f * takenBy) * (raider.Carrying != Entity.Null ? 0.25f : raider.LootCount > 0 ? 0.5f : 1f);
                    if (score < bestScore) { bestScore = score; best = d; target = r; }
                }
            }
            if (!fallBack)
                foreach (Entity local in _localEnemies)
                {
                    if (!EnemyPosition(local,out var pos)) continue;
                    if (!_places.Single && _places.Of(pos) != HomeOf(v)) continue; // de outro assentamento (H2-4)
                    float d = math.distancesq(pos, at);
                    if (policy == 2 && d > HoldRadius * HoldRadius) continue;
                    // H2-3: a escolta protege a carroça: primeiro o orc que está pegando carga (ou que a leva).
                    float score = d * (Ambushes.Looting(em, local) ? 0.25f : 1f);
                    if (score < bestScore) { bestScore = score; best = d; target = local; }
                }
            // A tática do grupo escolhe entre os que a postura e a ronda deixam enfrentar.
            if (target != Entity.Null && _fightOrders.TryGetValue(v, out var told) && told.Foe != 0 && _foeOf.TryGetValue(told.Foe, out Entity wanted) && wanted != target && Reasonable(target, wanted) && EnemyPosition(wanted, out var there))
            {
                target = wanted;
                best = math.distancesq(there, at);
            }
            if (policy == 2 && target != Entity.Null && _now >= _nextPatrolWarning)
            {
                _nextPatrolWarning = _now + 30;
                ColonyLog.Post(em,$"Ronda {villager.PatrolGroup} avistou uma ameaça.",MessageKind.Danger,
                    em.GetComponentData<VillagerBody>(v).Feet,v);
            }
            if (target != Entity.Null && EnemyPosition(target,out var targetPosition))
            {
                bool ranged = Combat.RangedOf(em, v, villager.Profession); // H2-6: a funda da milícia também
                float reach = (ranged ? Combat.ReachOf(em, v, villager.Profession, false) - 1f : Combat.StandReach) + EnemyRadius(target);
                int3 rf = (int3)math.floor(targetPosition);
                // Perto, no mesmo andar, vai direto ao lugar dele em volta do inimigo (FightStep), sem procurar caminho.
                bool near = (!ranged || _fightOrders.TryGetValue(v, out var shoot) && shoot.Move == Hearth.Fighting.FightMove.Shoot) && math.sqrt(best) <= SteerFrom && math.abs(targetPosition.y - at.y) <= SteerHeight && !_detour.ContainsKey(v);
                if (!near && math.sqrt(best) > reach)
                {
                    Nav.WorkSpots(ref _w, rf, _goals);
                    if (_goals.Count == 0 || !StartWalk(v, _goals)) return false;
                }
                Begin(v, new VillagerTask { Kind = TaskKind.Defend, Entity = target, Target = rf, Extra = (int3)math.floor(at), Timer = 1.5f }, ranged ? "atirando" : "defendendo a vila");
                return true;
            }
            // Nobody to fight here: hold (or fall back to) the rally point.
            if (rally.Equals(Defense.RallyPoint(em, HomeOf(v))))
            {
                if (!TakePost(v, at, rally, fallBack ? 2f : HoldRadius)) return false; // cada um no seu lugar, em fileiras
            }
            else if (math.distance(at, (float3)rally) > (fallBack ? 2f : HoldRadius))
            {
                if (!Nav.TryStandNear(ref _w, rally.xz + new int2(1, 1), rally.y, 4, out int3 spot) || !StartWalk(v, spot)) return false;
            }
            Begin(v, new VillagerTask { Kind = TaskKind.Defend, Timer = 2f }, fallBack ? "recuando" : "de guarda no ponto de reunião");
            return true;
        }

        /// <summary>How far a defensive fighter strays from the rally point.</summary>
        public const float HoldRadius = 8f;
        /// <summary>An orc this near a villager is engaged even by fighters holding the rally point.</summary>
        public const float ProtectRadius = 9f;

        /// <summary>A fighter walking at an orc follows it: in reach, they stop to fight (false);
        /// when the orc has moved on from where the walk leads, the walk turns after it.</summary>
        bool Chase(Entity v)
        {
            EntityManager em = EntityManager;
            VillagerTask task = em.GetComponentData<VillagerTask>(v);
            if (task.Kind != TaskKind.Defend || task.Entity == Entity.Null || !EnemyPosition(task.Entity, out var enemy)) return true;
            float3 at = em.GetComponentData<VillagerBody>(v).Position;
            Profession job = em.GetComponentData<Villager>(v).Profession;
            float reach = (Combat.RangedOf(em, v, job) ? Combat.ReachOf(em, v, job, false) - 1f : Combat.StandReach) + EnemyRadius(task.Entity);
            if (math.distance(at, enemy) <= reach)
            {
                em.SetComponentData(v, new PathState());
                return false;
            }
            if (math.distance(enemy.xz, (float2)task.Target.xz + 0.5f) > 1.5f)
            {
                Nav.WorkSpots(ref _w, (int3)math.floor(enemy), _goals);
                if (_goals.Count > 0 && StartWalk(v, _goals))
                {
                    task.Target = (int3)math.floor(enemy);
                    em.SetComponentData(v, task);
                }
            }
            return true;
        }

        /// <summary>Ainda vai atrás do mesmo inimigo? Falso quando ele caiu, foi embora ou saiu do que a ronda guarda: a
        /// tarefa acaba e ele decide de novo já.</summary>
        bool StillAfter(Entity v)
        {
            EntityManager em = EntityManager;
            VillagerTask task = em.GetComponentData<VillagerTask>(v);
            if (task.Kind != TaskKind.Defend || task.Entity == Entity.Null) return true;
            if (!EnemyPosition(task.Entity, out var enemy) ||
                ((Defense.AwayFromTheVillage(em, task.Entity) || em.HasComponent<WildAnimal>(task.Entity) || em.HasComponent<Hearth.Fighting.Fighter>(task.Entity))
                 && !_localEnemies.Contains(task.Entity) && !em.HasComponent<Assaulting>(v) && !em.HasComponent<PostRelief>(v)
                 && !em.HasComponent<TownRescue>(v) && !em.HasComponent<NeighbourFolk>(v))) // H3-2: socorro e guardas vizinhos vão atrás dos orcs da vila vizinha
            {
                em.SetComponentData(v, new PathState());
                Finish(v);
                _think[v] = 0;
                return false;
            }
            var defender = em.GetComponentData<Villager>(v);
            if (Patrols.OnShift(defender,_time.IsNight) && Patrols.Assigned(em,defender).Policy == 2 &&
                math.distance(enemy, (float3)task.Extra) > HoldRadius + 2)
            {
                em.SetComponentData(v,new PathState());
                Finish(v);
                return false;
            }
            return true;
        }

        void DoDefend(Entity v, VillagerTask task)
        {
            // The blows are traded by the raid system while they stand in reach; here they only
            // turn to face it and look again in a moment.
            if (task.Entity != Entity.Null && EnemyPosition(task.Entity, out var at))
            {
                Face(v, (int3)math.floor(at));
                var em = EntityManager;
                if (HoldingFire.Count > 0 && HoldingFire.Contains(v))
                {
                    VillagerBody waits = em.GetComponentData<VillagerBody>(v);
                    waits.Working = false;
                    em.SetComponentData(v, waits);
                }
                Villager who = em.GetComponentData<Villager>(v);
                float reach = Combat.ReachOf(em, v, who.Profession, who.IronSword);
                float3 mine = em.GetComponentData<VillagerBody>(v).Position;
                float far = _bodyOf.TryGetValue(task.Entity, out var enemy) ? FarFrom(mine, enemy) : math.distance(mine, at) - EnemyRadius(task.Entity);
                if (far > reach)
                { task.Timer = 0; _think[v] = 0; }
            }
            else if (task.Entity != Entity.Null) { task.Timer = 0; _think[v] = 0; }
            task.Timer -= _dt;
            EntityManager.SetComponentData(v, task);
            if (task.Timer <= 0f) Finish(v);
        }

        /// <summary>A helmet or a vest in the stock and a fighter without one: they put it on.</summary>
        bool TryEquip(Entity v)
        {
            EntityManager em = EntityManager;
            Equipment gear = em.HasComponent<Equipment>(v) ? em.GetComponentData<Equipment>(v) : default;
            // I-005: o espaço que o jogador fixou não troca sozinho.
            bool head = !Loadout.Picked(em, v, GearSlot.Head), arms = !Loadout.Picked(em, v, GearSlot.Weapon), off = !Loadout.Picked(em, v, GearSlot.OffHand);
            Item want = head && !gear.Helmet && Available(v, Item.Helmet, 1) ? Item.Helmet : default;
            // A roupa de corpo: uma por vez, a que o perigo de agora pede (BodyClothing).
            if (want == default && TryDress(v)) return true;
            // H4-5: o arqueiro sem besta pega o arco longo.
            Villager archer = em.GetComponentData<Villager>(v);
            if (want == default && arms && archer.Profession == Profession.Archer && !archer.IronSword && !gear.Longbow && Available(v, Item.Longbow, 1)) want = Item.Longbow;
            // H4-7: o Guarda pega a lâmina estelar.
            if (want == default && arms && archer.Profession == Profession.Guard && !gear.StarBlade && Available(v, Item.StarBlade, 1)) want = Item.StarBlade;
            // H4-6: a espada de aço negro, ao Guarda sem a estelar; uma flecha de obsidiana por ataque, ao Arqueiro.
            if (want == default && arms && archer.Profession == Profession.Guard && !gear.StarBlade && !gear.BlackSword && Available(v, Item.BlackSword, 1)) want = Item.BlackSword;
            if (want == default && off && archer.Profession == Profession.Archer && !gear.ObsidianArrow && Available(v, Item.ObsidianArrow, 1)) want = Item.ObsidianArrow;
            if (want == default) return false;
            bool arm = want is Item.Longbow or Item.StarBlade or Item.BlackSword or Item.ObsidianArrow;
            Begin(v, new VillagerTask { Kind = TaskKind.Equip, Item = want, Count = 1 }, (arm ? "buscando " : "vestindo ") + ItemCatalog.Name(want).ToLowerInvariant());
            return true;
        }

        void DoEquip(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (!Fetch(v, ref task, task.Item, 1)) return;
            if (task.Index == ChosenGear) { WearChosen(v, task); return; }
            Equipment gear = em.HasComponent<Equipment>(v) ? em.GetComponentData<Equipment>(v) : default;
            // Já veste uma destas: a peça buscada fica na mão e volta ao estoque.
            if (Pieces.Worn(em, v, task.Item) > 0) { Finish(v); return; }
            Carrying c = Carried(v);
            if (c.Item == task.Item && c.Count > 0) SetCarried(v, c.Item, c.Count - 1);
            if (BodyClothing.Wear(em, v, task.Item, ref gear)) // uma roupa de corpo por vez: a que estava volta ao estoque
            {
                if (em.HasComponent<Equipment>(v)) em.SetComponentData(v, gear); else em.AddComponentData(v, gear);
                WornChanged(v, task.Item); // Ofícios: a peça vestida vai com ele; a tirada volta
            }
            else if (Loadout.SlotOf(task.Item, out _)) LayDown(v, Loadout.Wear(em, v, task.Item, default)); // uma por espaço: a de antes volta ao estoque
            else SetCarried(v, c.Item, c.Count); // nada que se vista: não some, volta ao estoque
            Finish(v);
        }

        /// <summary>O que saiu do corpo fica aos pés, para alguém guardar.</summary>
        void LayDown(Entity v, List<Item> off)
        {
            int3 feet = EntityManager.GetComponentData<VillagerBody>(v).Feet;
            foreach (Item item in off) StockpileOps.Drop(EntityManager, item, 1, feet, FlowCause.Moved);
        }

        // ------------------------------------------------------------------ o que o jogador escolheu (I-005)

        /// <summary>VillagerTask.Index de quem busca a peça que o jogador escolheu na ficha.</summary>
        const int ChosenGear = 1;

        /// <summary>A peça que o jogador escolheu para um espaço: vai buscar. Se ela já não existe, o espaço volta ao automático, com um aviso.</summary>
        bool TryChosenGear(Entity v)
        {
            EntityManager em = EntityManager;
            if (!em.HasBuffer<GearPick>(v) || em.GetBuffer<GearPick>(v, true).Length == 0 || Carried(v).Count > 0 || CoolingDown(v, TaskKind.Equip)) return false;
            using NativeArray<GearPick> picks = em.GetBuffer<GearPick>(v).ToNativeArray(Allocator.Temp);
            foreach (GearPick pick in picks)
            {
                if (pick.Bare)
                {
                    if (!pick.Done) { LayDown(v, Loadout.TakeOff(em, v, pick.Slot)); MarkPicked(v, pick.Slot, true); }
                    continue;
                }
                bool on = Loadout.Wears(Worn.Of(em, v), pick.Item, pick.Record);
                if (on != pick.Done) MarkPicked(v, pick.Slot, on); // a flecha gasta se busca outra vez
                if (on) continue;
                if (!Loadout.Allowed(em, v, pick.Item, out string why) || !StillThere(v, pick, out why))
                {
                    Loadout.Free(em, v, pick.Slot);
                    ColonyLog.Post(em, $"{em.GetComponentData<Villager>(v).Name} não vai usar {ItemCatalog.Name(pick.Item).ToLowerInvariant()}: {why}.", MessageKind.Villager, null, v);
                    continue;
                }
                if (!Available(v, pick.Item, 1)) continue; // está na mão de alguém ou reservada: espera
                Begin(v, new VillagerTask { Kind = TaskKind.Equip, Item = pick.Item, Count = 1, Index = ChosenGear }, "buscando " + ItemCatalog.Name(pick.Item).ToLowerInvariant());
                return true;
            }
            return false;
        }

        /// <summary>A peça exata ainda está onde ele mora?</summary>
        bool StillThere(Entity v, in GearPick pick, out string why)
        {
            EntityManager em = EntityManager;
            Entity home = Settlements.HomeOf(em, v);
            why = "não há mais no estoque";
            if (home == Entity.Null) return false;
            int units = Pieces.Physical(em, home, pick.Item);
            if (units <= 0) return false;
            if (pick.Record.Count == 0) return units > Pieces.Count(em, home, pick.Item);
            foreach (Piece p in Pieces.Of(em, home)) if (p.Count > 0 && p.SameAs(pick.Record)) return true;
            why = "outra pessoa ficou com a peça escolhida";
            return false;
        }

        void MarkPicked(Entity v, GearSlot slot, bool done)
        {
            DynamicBuffer<GearPick> all = EntityManager.GetBuffer<GearPick>(v);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i].Slot != slot) continue;
                GearPick p = all[i];
                p.Done = done;
                all[i] = p;
            }
        }

        void WearChosen(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            // Mudou de ideia enquanto ele ia buscar: a peça fica na mão e volta ao estoque.
            if (!Loadout.SlotOf(task.Item, out GearSlot slot) || !Loadout.PickOf(em, v, slot, out GearPick pick) || pick.Bare || pick.Item != task.Item) { Finish(v); return; }
            Carrying c = Carried(v);
            if (c.Item == task.Item && c.Count > 0) SetCarried(v, c.Item, c.Count - 1);
            LayDown(v, Loadout.Wear(em, v, pick.Item, pick.Record, plain: pick.Record.Count == 0));
            MarkPicked(v, slot, true);
            Finish(v);
        }

        /// <summary>Someone knocked down nearby: the healer goes at once; anyone else once the raid is over.</summary>
        bool TryHelpUp(Entity v, bool urgentOnly = false)
        {
            if (!_anyKnockedOut) return false;
            EntityManager em = EntityManager;
            Villager villager = em.GetComponentData<Villager>(v);
            if (_raid && villager.Profession != Profession.Healer) return false;
            if (!Defense.CanTreat(em, v)) return false; // the healer, or anyone with a bandage in stock
            float3 at = em.GetComponentData<VillagerBody>(v).Position;
            using var q = Lookup.Of<KnockedOut, VillagerBody>(em);
            using var down = q.ToEntityArray(Allocator.Temp);
            Entity best = Entity.Null;
            float bestD = float.MaxValue;
            foreach (Entity d in down)
            {
                if (d == v || (urgentOnly && !em.HasComponent<WorkFirst>(d))) continue;
                int3 f = em.GetComponentData<VillagerBody>(d).Feet;
                if (IsReserved(f, v) || !Ours(v, f)) continue;
                float dist = math.distancesq(at, em.GetComponentData<VillagerBody>(d).Position);
                if (em.HasComponent<WorkFirst>(d)) dist -= 1e7f;
                if (dist < bestD) { bestD = dist; best = d; }
            }
            if (best == Entity.Null) return false;
            int3 feet = em.GetComponentData<VillagerBody>(best).Feet;
            if (!Reserve(feet, v)) return false;
            // H4-2: o curandeiro leva a poção de cura, se a regra manda e sobra acima da reserva: levanta com 50%.
            bool potion = villager.Profession == Profession.Healer && HealerUsesPotion(v, Potion.Healing);
            Begin(v, new VillagerTask { Kind = TaskKind.HelpUp, Entity = best, Target = feet, Item = potion ? Item.HealingPotion : default, Count = potion ? 1 : 0 }, "indo tratar quem caiu");
            return true;
        }

        /// <summary>A friend down within sight: go and get them up first (not while on a raider).</summary>
        bool TryHelpUpFriend(Entity v)
        {
            if (!_anyKnockedOut) return false;
            EntityManager em = EntityManager;
            VillagerTask now = em.GetComponentData<VillagerTask>(v);
            if (now.Kind == TaskKind.HelpUp || (now.Kind == TaskKind.Defend && now.Entity != Entity.Null)) return false;
            if (!Defense.CanTreat(em, v)) return false;
            Entity friend = Lives.FallenFriendInSight(em, v, ref _w);
            if (friend == Entity.Null) return false;
            int3 feet = em.GetComponentData<VillagerBody>(friend).Feet;
            if (IsReserved(feet, v) || !Reserve(feet, v)) return false;
            Begin(v, new VillagerTask { Kind = TaskKind.HelpUp, Entity = friend, Target = feet }, "indo levantar um amigo");
            return true;
        }

        void DoHelpUp(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (!em.Exists(task.Entity) || !em.HasComponent<KnockedOut>(task.Entity)) { Finish(v); return; }
            if (task.Count > 0 && task.Item == Item.HealingPotion && task.Index == 0)
            {
                // H4-2: primeiro a poção, do estoque.
                if (!Fetch(v, ref task, Item.HealingPotion, 1)) return;
                task.Index = 1;
                Next(v, ref task, 0);
                return;
            }
            if (task.Step == 0)
            {
                if (!WalkToWork(v, task.Target)) { Fail(v, task.Target, "sem caminho até quem caiu"); return; }
                bool healer = em.GetComponentData<Villager>(v).Profession == Profession.Healer;
                Next(v, ref task, 1, healer ? 2f : 5f);
                return;
            }
            if (!Work(v, ref task, task.Target)) return;
            if (task.Count > 0 && task.Item == Item.HealingPotion && UseCarriedDose(v, Item.HealingPotion))
            {
                Alchemy.Apply(em, task.Entity, Potion.Healing, _now, em.GetComponentData<VillagerBody>(v).Feet);
                Lives.OnRaisedUp(em, task.Entity, v);
                Deeds.Add(em, v, DeedKind.Treated);
                Finish(v);
                return;
            }
            if (!Defense.Treat(em, task.Entity, v)) { Fail(v, task.Target, "sem ataduras para tratar quem caiu"); return; }
            Deeds.Add(em, v, DeedKind.Treated);
            Finish(v);
        }

        /// <summary>Nothing else to do: practise the trade at a dummy or an apprentice's bench.</summary>
        bool TryTrain(Entity v)
        {
            EntityManager em = EntityManager;
            Villager villager = em.GetComponentData<Villager>(v);
            if (!Training.CanTrain(villager)) return false;
            Entity piece = FreeObject(Training.PieceFor(villager.Profession), v);
            if (piece == Entity.Null) return false;
            int3 at = em.GetComponentData<MechanicalPart>(piece).Anchor;
            if (!WalkToStation(v, piece, at)) return false;
            _objectUse[piece] = v;
            Begin(v, new VillagerTask { Kind = TaskKind.Train, Entity = piece, Target = at, Step = 1, Timer = Training.SecondsPerPoint }, "indo treinar");
            return true;
        }

        void DoTrain(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (!em.Exists(task.Entity)) { Finish(v); return; }
            Villager villager = em.GetComponentData<Villager>(v);
            if (!Training.CanTrain(villager)) { _objectUse.Remove(task.Entity); Finish(v); return; }
            Face(v, task.Target); // at work: the practice swing or the bench
            SetStatus(v, "treinando");
            // An expert of the same trade working near doubles the pace.
            float pace = MentorNear(v, villager.Profession) ? 2f : 1f;
            task.Timer -= _dt * pace;
            if (task.Timer > 0f) { em.SetComponentData(v, task); return; }
            GainExperience(v);
            Villager after = em.GetComponentData<Villager>(v);
            if (after.Experience > Training.Cap)
            {
                after.Experience = Training.Cap; // practice never makes an expert, not even with luck
                em.SetComponentData(v, after);
            }
            _objectUse.Remove(task.Entity);
            Finish(v); // one point at a time, so real work comes first again
        }

        bool MentorNear(Entity v, Profession p)
        {
            EntityManager em = EntityManager;
            float3 at = em.GetComponentData<VillagerBody>(v).Position;
            using NativeArray<Entity> all = _villagers.ToEntityArray(Allocator.Temp);
            foreach (Entity o in all)
            {
                if (o == v) continue;
                Villager other = em.GetComponentData<Villager>(o);
                if (other.Profession != p || other.Retired || Professions.Level(other.Experience) < TradeLevels.SeniorLevel) continue;
                if (em.GetComponentData<VillagerTask>(o).Kind == TaskKind.None || em.GetComponentData<VillagerTask>(o).Kind == TaskKind.Wander) continue;
                if (math.distance(at, em.GetComponentData<VillagerBody>(o).Position) <= Training.MentorReach) return true;
            }
            return false;
        }

        void Begin(Entity v, VillagerTask task, string status)
        {
            EntityManager.SetComponentData(v, task);
            SetStatus(v, status);
            if (IsFieldWork(task.Kind)) _lastWorkAt[v] = task.Target;
            if (task.Kind is TaskKind.Chop or TaskKind.Forage or TaskKind.Harvest or TaskKind.Plant or TaskKind.Till
                && EntityManager.GetComponentData<Villager>(v).Trait == Trait.NatureLover)
                Thoughts.Add(EntityManager, v, ThoughtKind.TimeInNature, _now);
        }

        // ================================================================== execution

        void Execute(Entity v)
        {
            VillagerTask task = EntityManager.GetComponentData<VillagerTask>(v);
            switch (task.Kind)
            {
                case TaskKind.Patrol:
                case TaskKind.MoveOrder:
                case TaskKind.Wander: DoWander(v, task); break;
                case TaskKind.Leisure: DoLeisure(v, task); break;
                case TaskKind.Train: DoTrain(v, task); break;
                case TaskKind.Shelter: DoShelter(v, task); break;
                case TaskKind.WarmUp: DoWarmUp(v, task); break;
                case TaskKind.FillIceBox: DoFillIceBox(v, task); break;
                case TaskKind.Offering: DoOffering(v, task); break;
                case TaskKind.StealTreasure: DoSteal(v, task); break; // H4-6
                case TaskKind.TieOffering: DoTieOffering(v, task); break;
                case TaskKind.Rite: DoRite(v, task); break;
                case TaskKind.MagePower: DoMagePower(v, task); break;
                case TaskKind.PlantTree: DoPlantTree(v, task); break;
                case TaskKind.WaterField: WaterField(v,task); break;
                case TaskKind.Fish: DoFish(v, task); break;
                case TaskKind.GatherHoney: DoGatherHoney(v, task); break;
                case TaskKind.DrinkTea: DoDrinkTea(v, task); break;
                case TaskKind.DrinkPotion: DoDrinkPotion(v, task); break;
                case TaskKind.GivePotion: DoGivePotion(v, task); break;
                case TaskKind.Fertilize: DoFertilize(v, task); break;
                case TaskKind.Militia: DoMilitia(v, task); break;
                case TaskKind.Dispatch: DoDispatch(v, task); break;
                case TaskKind.TalkToSpirit: DoTalkToSpirit(v, task); break;
                case TaskKind.TapSap: DoTapSap(v, task); break;
                case TaskKind.PickMoonflower: DoPickMoonflower(v, task); break;
                case TaskKind.DruidPower: DoDruidPower(v, task); break;
                case TaskKind.PlantAncient: DoPlantAncient(v, task); break;
                case TaskKind.LeaveForest: DoLeaveForest(v, task); break;
                case TaskKind.Govern: DoGovern(v, task); break;
                case TaskKind.VisitWitch: DoVisitWitch(v, task); break; // H4-4
                case TaskKind.CutCorruption: DoCutCorruption(v, task); break;
                case TaskKind.TapWillow: DoTapWillow(v, task); break;
                case TaskKind.PickSwamp: DoPickSwamp(v, task); break;
                case TaskKind.BurnIncense: DoBurnIncense(v, task); break;
                case TaskKind.BuildFire: DoFireWork(v, task); break; // EXTRA-10
                case TaskKind.GiveRing: DoGiveRing(v, task); break;
                case TaskKind.Dodge: DoDodge(v, task); break;
                case TaskKind.TreatPatient: DoTreatPatient(v, task); break;
                case TaskKind.TreatPen: DoTreatPen(v, task); break;
                case TaskKind.BringFood: DoBringFood(v, task); break;
                case TaskKind.FeedAnimals: DoFeedAnimals(v, task); break;
                case TaskKind.Shear: DoShear(v, task); break;
                case TaskKind.Tame: DoTame(v, task); break;
                case TaskKind.Milk: DoMilk(v, task); break;
                case TaskKind.MoveHerd: DoMoveHerd(v, task); break;
                case TaskKind.TendWolf: DoTendWolf(v, task); break;
                case TaskKind.Yoke: DoYoke(v, task); break;
                case TaskKind.Hunt: DoHunt(v, task); break;
                case TaskKind.CheckSnares: DoCheckSnares(v, task); break;
                case TaskKind.Defend: DoDefend(v, task); break;
                case TaskKind.HelpUp: DoHelpUp(v, task); break;
                case TaskKind.Equip: DoEquip(v, task); break;
                case TaskKind.TendStall: DoTendStall(v, task); break;
                case TaskKind.Lookout: DoLookout(v, task); break;
                case TaskKind.Operate: DoOperate(v, task); break;
                case TaskKind.Eat: DoEat(v, task); break;
                case TaskKind.Sleep: DoSleep(v, task); break;
                case TaskKind.Haul: DoHaul(v, task); break;
                case TaskKind.Restock: DoRestock(v, task); break;
                case TaskKind.LoadCart: DoLoadCart(v, task); break;
                case TaskKind.PackForJourney: DoPackForJourney(v, task); break;
                case TaskKind.HarnessCart: DoHarnessCart(v, task); break;
                case TaskKind.MendCart: DoMendCart(v, task); break;
                case TaskKind.LeadAnimal: DoLeadAnimal(v, task); break; // EXTRA-7
                case TaskKind.UnloadCart: DoUnloadCart(v, task); break;
                case TaskKind.RaiseMarker: DoRaiseMarker(v, task); break;
                case TaskKind.FetchBanner: DoFetchBanner(v, task); break;
                case TaskKind.RaiseBanner: DoRaiseBanner(v, task); break;
                case TaskKind.TakeCart: DoTakeCart(v, task); break;
                case TaskKind.TakeLunch: DoTakeLunch(v, task); break;
                case TaskKind.Build:
                case TaskKind.Mine: DoBuild(v, task); break;
                case TaskKind.Scaffold: DoScaffold(v, task); break;
                case TaskKind.TakeDown: DoTakeDown(v, task); break;
                case TaskKind.Chop:
                case TaskKind.Forage: DoHarvest(v, task); break;
                case TaskKind.Till:
                case TaskKind.Plant:
                case TaskKind.Harvest: DoFarm(v, task); break;
                case TaskKind.Craft: DoCraft(v, task); break;
                case TaskKind.BuildObject: DoBuildObject(v, task); break;
                case TaskKind.TakeProfession: DoTakeProfession(v, task); break;
                case TaskKind.Visit: DoVisit(v, task); break;
                case TaskKind.Shutter: DoShutter(v, task); break;
                default: Finish(v); break;
            }
        }

        /// <summary>Count a work timer down; true when done.</summary>
        bool Work(Entity v, ref VillagerTask task, int3 target)
        {
            Face(v, target);
            task.Timer -= _dt * WorkSpeed(v);
            EntityManager.SetComponentData(v, task);
            return task.Timer <= 0f;
        }

        void Next(Entity v, ref VillagerTask task, byte step, float timer = 0f)
        {
            task.Step = step;
            task.Timer = timer;
            EntityManager.SetComponentData(v, task);
        }

        /// <summary>Walk to a free cell beside a placed object's footprint (Workplaces), not into it;
        /// if no side is free, as close as the old rule allows.</summary>
        bool WalkToStation(Entity v, Entity station, int3 target)
        {
            if (!EntityManager.Exists(station) || !EntityManager.HasComponent<MechanicalPart>(station))
                return WalkToWork(v, target, includeTarget: true);
            Workplaces.Spots(EntityManager, ref _w, station, _goals);
            return _goals.Count > 0 ? StartWalk(v, _goals) : WalkToWork(v, target);
        }

        /// <summary>The footprint cell of a station to face while working at it.</summary>
        int3 StationFacing(Entity v, Entity station, int3 target) =>
            EntityManager.Exists(station) && EntityManager.HasComponent<MechanicalPart>(station)
                ? Workplaces.Facing(EntityManager, station, EntityManager.GetComponentData<VillagerBody>(v).Feet)
                : target;

        bool WalkToWork(Entity v, int3 target, bool includeTarget = false)
        {
            Nav.WorkSpots(ref _w, target, _goals);
            if (includeTarget && Nav.IsWalkable(ref _w, target)) _goals.Add(target);
            return _goals.Count > 0 && StartWalk(v, _goals);
        }

        // ------------------------------------------------------------------ idle

        /// <summary>No other villager within this many cells.</summary>
        bool Alone(Entity v, float radius)
        {
            float3 at = EntityManager.GetComponentData<VillagerBody>(v).Position;
            using NativeArray<Entity> all = _villagers.ToEntityArray(Allocator.Temp);
            foreach (Entity o in all)
                if (o != v && math.distance(at, EntityManager.GetComponentData<VillagerBody>(o).Position) < radius) return false;
            return true;
        }

        void Wander(Entity v)
        {
            EntityManager em = EntityManager;
            int3 home = em.GetComponentData<VillagerBody>(v).Feet;
            bool village = HomeOf(v) == _colony; // the campfire is the village's (BASE-3)
            if (HomeSpot(v, out int3 gather)) home = gather;
            int2 offset = _random.NextInt2(-7, 8);
            Trait trait = em.GetComponentData<Villager>(v).Trait;
            if (trait == Trait.Timid && _time.IsNight && village)
            {
                // Close to the campfire after dark.
                home = (int3)math.floor(VillageSpots.Campfire(EntityManager));
                offset = _random.NextInt2(-2, 3);
            }
            if (trait == Trait.Loner && Alone(v, 6f)) Thoughts.Add(em, v, ThoughtKind.EnjoyingSolitude, _now);
            if (Nav.TryStandNear(ref _w, home.xz + offset, home.y, 4, out int3 spot) && StartWalk(v, spot))
            {
                Begin(v, new VillagerTask { Kind = TaskKind.Wander, Step = 1, Timer = _random.NextFloat(2f, 6f) }, "à toa");
                SetStatus(v, "à toa", IdleReason.NoWork);
                return;
            }
            SetStatus(v, "à toa", IdleReason.NoWork);
        }

        // ------------------------------------------------------------------ free time

        static bool IsFruit(Item item) => ItemSheets.Of(item).Fruit;

        /// <summary>Free time, where it would otherwise be wandering: by the campfire after dark,
        /// a chat with another idle villager nearby (handing over a fruit if they carry one), now
        /// and then a stretch.</summary>
        bool TryLeisure(Entity v)
        {
            EntityManager em = EntityManager;
            using (var bq = Lookup.Of<ColonyBanner>(em))
            {
                if (_time.IsNight && !bq.IsEmpty && HomeOf(v) == _colony)
                {
                    float3 fire = VillageSpots.Campfire(em);
                    int2 around = AroundFire((int2)math.floor(fire.xz));
                    if (Nav.TryStandNear(ref _w, around, (int)fire.y, 2, out int3 spot) && StartWalk(v, spot))
                    {
                        Begin(v, new VillagerTask { Kind = TaskKind.Leisure, Index = Leisure.Campfire, Timer = _random.NextFloat(20f, 40f), Target = (int3)math.floor(fire) }, "perto da fogueira");
                        return true;
                    }
                }
            }
            if (TryPlayWithPet(v)) return true; // EXTRA-3: o dono, ou um filho dele, brinca com o mascote
            float roll = _random.NextFloat();
            if (roll < 0.45f)
            {
                Entity partner = IdleNeighbour(v);
                if (partner != Entity.Null)
                {
                    int3 at = em.GetComponentData<VillagerBody>(partner).Feet;
                    // Two blocks apart, facing each other: any closer and their heads meet.
                    if (Nav.TryStandNear(ref _w, at.xz + new int2(ChatGap, 0), at.y, 1, out int3 spot) && math.lengthsq(spot.xz - at.xz) >= ChatGap * ChatGap && StartWalk(v, spot))
                    {
                        bool fruit = IsFruit(Carried(v).Item) && Carried(v).Count > 0;
                        int kind = fruit ? Leisure.GiveFruit : Leisure.Chat;
                        float length = _random.NextFloat(6f, 10f);
                        Begin(v, new VillagerTask { Kind = TaskKind.Leisure, Index = kind, Entity = partner, Timer = length }, fruit ? "dando uma fruta" : "conversando");
                        // The partner waits, facing them, and ends with them.
                        em.SetComponentData(partner, new PathState());
                        em.SetComponentData(partner, new VillagerTask { Kind = TaskKind.Leisure, Index = kind, Entity = v, Step = 1, Timer = length + 30f });
                        SetStatus(partner, "conversando");
                        return true;
                    }
                }
            }
            else if (roll < 0.6f)
            {
                Begin(v, new VillagerTask { Kind = TaskKind.Leisure, Index = Leisure.Stretch, Step = 1, Timer = 4f }, "se espreguiçando");
                return true;
            }
            return false;
        }

        /// <summary>The bard plays where the villagers gather: by the campfire (at the banner),
        /// or where they stand when there is none. Those who hear it cheer up and walk livelier.</summary>
        bool TryPlayMusic(Entity v)
        {
            if (CoolingDown(v, TaskKind.Leisure)) return false;
            EntityManager em = EntityManager;
            _needCooldown[(v, TaskKind.Leisure)] = _now + MusicPause;
            using (var bq = Lookup.Of<ColonyBanner>(em))
            {
                if (!bq.IsEmpty && HomeOf(v) == _colony)
                {
                    float3 fire = VillageSpots.Campfire(em);
                    int2 around = (int2)math.floor(fire.xz) + new int2(_fire.Level >= FireRules.Stone ? FireRules.Half + 2 : 2, 0);
                    if (Nav.TryStandNear(ref _w, around, (int)fire.y, 2, out int3 spot) && StartWalk(v, spot))
                    {
                        Begin(v, new VillagerTask { Kind = TaskKind.Leisure, Index = Leisure.Music, Timer = MusicSeconds, Target = (int3)math.floor(fire) }, "tocando alaúde");
                        return true;
                    }
                }
            }
            Begin(v, new VillagerTask { Kind = TaskKind.Leisure, Index = Leisure.Music, Step = 1, Timer = MusicSeconds, Target = em.GetComponentData<VillagerBody>(v).Feet }, "tocando alaúde");
            return true;
        }

        /// <summary>A song lasts this long; the bard rests this long between songs.</summary>
        public const float MusicSeconds = 30f;
        /// <summary>How far apart two villagers stand to chat.</summary>
        public const int ChatGap = 2;
        public const double MusicPause = 90.0;

        /// <summary>Everyone (not asleep) in earshot of the bard: a good thought, and a livelier step
        /// for those without a meal's lift on.</summary>
        void FinishSong(Entity bard)
        {
            EntityManager em = EntityManager;
            float3 at = em.GetComponentData<VillagerBody>(bard).Position;
            int heard = 0;
            using NativeArray<Entity> all = _villagers.ToEntityArray(Allocator.Temp);
            foreach (Entity o in all)
            {
                if (o == bard || em.GetComponentData<Villager>(o).IsTrader) continue;
                VillagerBody body = em.GetComponentData<VillagerBody>(o);
                if (body.Sleeping || math.distance(at, body.Position) > Leisure.MusicRadius) continue;
                Thoughts.Add(em, o, ThoughtKind.HeardMusic, _now);
                if (em.HasComponent<MealBuff>(o))
                {
                    MealBuff buff = em.GetComponentData<MealBuff>(o);
                    if (buff.Kind == BuffKind.None || _now >= buff.Until)
                        em.SetComponentData(o, new MealBuff { Kind = BuffKind.Walk, Until = _now + WorldTime.DayLength * 0.25 });
                }
                heard++;
            }
            if (heard > 0) GainExperience(bard);
        }

        /// <summary>Another villager with nothing to do (idle or wandering), close by.</summary>
        Entity IdleNeighbour(Entity v)
        {
            EntityManager em = EntityManager;
            float3 at = em.GetComponentData<VillagerBody>(v).Position;
            using NativeArray<Entity> all = _villagers.ToEntityArray(Allocator.Temp);
            foreach (Entity o in all)
            {
                if (o == v || em.GetComponentData<Villager>(o).IsTrader || !Neighbours(v, o)) continue;
                VillagerTask t = em.GetComponentData<VillagerTask>(o);
                if (t.Kind != TaskKind.None && t.Kind != TaskKind.Wander) continue;
                if (em.GetComponentData<VillagerBody>(o).Sleeping) continue;
                if (math.distance(at, em.GetComponentData<VillagerBody>(o).Position) <= Leisure.PairRadius) return o;
            }
            return Entity.Null;
        }

        void DoLeisure(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            switch (task.Index)
            {
                case Leisure.PetPlay: DoPlayWithPet(v, task); return; // EXTRA-3
                case Leisure.Campfire:
                {
                    Face(v, task.Target);
                    task.Timer -= _dt;
                    em.SetComponentData(v, task);
                    if (task.Timer > 0f && _time.IsNight) return;
                    Thoughts.Add(em, v, ThoughtKind.SatByTheFire, _now);
                    Finish(v);
                    return;
                }
                case Leisure.Music:
                {
                    Face(v, task.Target);
                    VillagerBody player = em.GetComponentData<VillagerBody>(v);
                    player.Working = true;
                    em.SetComponentData(v, player);
                    task.Timer -= _dt;
                    em.SetComponentData(v, task);
                    if (task.Timer > 0f) return;
                    FinishSong(v);
                    Finish(v);
                    return;
                }
                case Leisure.Stretch:
                {
                    VillagerBody body = em.GetComponentData<VillagerBody>(v);
                    body.Working = true;
                    em.SetComponentData(v, body);
                    task.Timer -= _dt;
                    em.SetComponentData(v, task);
                    if (task.Timer <= 0f) Finish(v);
                    return;
                }
                default:
                {
                    // A chat (or a fruit handed over): the two face each other; the one who came
                    // over ends it for both.
                    Entity partner = task.Entity;
                    bool partnerHere = partner != Entity.Null && em.Exists(partner)
                        && em.GetComponentData<VillagerTask>(partner).Kind == TaskKind.Leisure && em.GetComponentData<VillagerTask>(partner).Entity == v;
                    if (!partnerHere) { Finish(v); return; }
                    Face(v, em.GetComponentData<VillagerBody>(partner).Feet);
                    task.Timer -= _dt;
                    em.SetComponentData(v, task);
                    if (task.Step == 1) // the one who waits: until the other ends it (or gives up)
                    {
                        if (task.Timer <= 0f) Finish(v);
                        return;
                    }
                    if (task.Timer > 0f) return;
                    if (task.Index == Leisure.GiveFruit)
                    {
                        Carrying c = Carried(v);
                        if (IsFruit(c.Item) && c.Count > 0)
                        {
                            SetCarried(v, c.Item, c.Count - 1);
                            VillagerNeeds n = em.GetComponentData<VillagerNeeds>(partner);
                            n.Food = math.min(1f, n.Food + ItemCatalog.FoodValue(c.Item));
                            em.SetComponentData(partner, n);
                            Thoughts.Add(em, partner, ThoughtKind.GotAFruit, _now);
                            Balloons.Cue(em, v, BalloonCueKind.GaveFruit, 0, c.Item);
                            Balloons.Cue(em, partner, BalloonCueKind.GotFruit, 0, c.Item);
                        }
                    }
                    Thoughts.Add(em, v, ThoughtKind.HadAChat, _now);
                    Thoughts.Add(em, partner, ThoughtKind.HadAChat, _now);
                    Finish(partner);
                    Finish(v);
                    return;
                }
            }
        }

        void DoWander(Entity v, VillagerTask task)
        {
            task.Timer -= _dt;
            EntityManager.SetComponentData(v, task);
            if (task.Timer <= 0f) Finish(v);
        }

        // ------------------------------------------------------------------ windows

        EntityQuery _windows;

        /// <summary>Windows stand open by day (6:30 to 20:00) and shut at night and in the rain.</summary>
        bool WindowsWantOpen => _time.Hour >= 6.5f && _time.Hour < 20f && !WeatherSystem.IsRaining(EntityManager);

        /// <summary>Whoever is free sees to a window that is not as it should be: walks to it from
        /// inside the house and opens or shuts it.</summary>
        bool TryShutter(Entity v)
        {
            EntityManager em = EntityManager;
            if (_windows == default) _windows = em.CreateEntityQuery(typeof(MechanicalPart), typeof(Hinged));
            if (_windows.IsEmpty) return false;
            bool open = WindowsWantOpen;
            int3 feet = em.GetComponentData<VillagerBody>(v).Feet;
            using NativeArray<Entity> windows = _windows.ToEntityArray(Allocator.Temp);
            Entity best = Entity.Null;
            float bestDistance = float.MaxValue;
            foreach (Entity w in windows)
            {
                if (em.GetComponentData<MechanicalPart>(w).Kind != PartKind.Window) continue; // doors open by themselves
                if (em.GetComponentData<Hinged>(w).Open == open || !Ours(v, em.GetComponentData<MechanicalPart>(w).Anchor)) continue;
                if (_objectUse.TryGetValue(w, out Entity user) && user != v && em.Exists(user)) continue;
                float d = math.lengthsq(em.GetComponentData<MechanicalPart>(w).Anchor - feet);
                if (d < bestDistance) { bestDistance = d; best = w; }
            }
            if (best == Entity.Null) return false;
            MechanicalPart window = em.GetComponentData<MechanicalPart>(best);
            PartCatalog.WindowStand(window.Anchor, window.Orientation, out int3 stand, out _);
            if (!StartWalk(v, stand)) return false;
            _objectUse[best] = v;
            Begin(v, new VillagerTask { Kind = TaskKind.Shutter, Entity = best, Index = open ? 1 : 0, Target = stand },
                open ? "abrindo a janela" : "fechando a janela");
            return true;
        }

        void DoShutter(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (!em.Exists(task.Entity) || !em.HasComponent<Hinged>(task.Entity)) { Finish(v); return; }
            if (task.Step == 0)
            {
                // Arrived inside, in front of it: face it and reach out.
                MechanicalPart window = em.GetComponentData<MechanicalPart>(task.Entity);
                PartCatalog.WindowStand(window.Anchor, window.Orientation, out _, out float heading);
                VillagerBody body = em.GetComponentData<VillagerBody>(v);
                body.Position = PartCatalog.WindowStandPoint(window.Anchor, window.Orientation); // in front of its middle
                body.Heading = heading;
                body.Working = true;
                em.SetComponentData(v, body);
                Next(v, ref task, 1, 1.2f);
                return;
            }
            task.Timer -= _dt;
            em.SetComponentData(v, task);
            if (task.Timer > 0f) return;
            em.SetComponentData(task.Entity, new Hinged { Open = task.Index == 1 });
            Finish(v);
        }

        // ------------------------------------------------------------------ food and sleep

        bool CoolingDown(Entity v, TaskKind kind) => _needCooldown.TryGetValue((v, kind), out double until) && until > _now;

        /// <summary>Where each villager last went to work (mining, felling, building, farming):
        /// far from the stock means a lunch is worth taking.</summary>
        readonly Dictionary<Entity, int3> _lastWorkAt = new Dictionary<Entity, int3>();

        static bool IsFieldWork(TaskKind kind) => kind is TaskKind.Mine or TaskKind.Chop or TaskKind.Build or TaskKind.Till
            or TaskKind.Plant or TaskKind.Harvest or TaskKind.Forage;

        bool FarFromStock(Entity v, int3 at)
        {
            if (!HasStockpiles) return false;
            using NativeArray<Entity> piles = _stockpiles.ToEntityArray(Allocator.Temp);
            float nearest = float.MaxValue;
            foreach (Entity p in piles)
            {
                Stockpile sp = EntityManager.GetComponentData<Stockpile>(p);
                if (!Ours(v, sp.Min)) continue;
                float2 centre = (float2)sp.Min.xz + (float2)sp.Size * 0.5f;
                nearest = math.min(nearest, math.distance(centre, (float2)at.xz));
            }
            return nearest > VillagerRules.LunchDistance;
        }

        /// <summary>Going back to work far away, not quite full: take something to eat along.</summary>
        bool TryTakeLunch(Entity v, in VillagerNeeds needs)
        {
            if (needs.Food >= VillagerRules.LunchBelow || EntityManager.GetComponentData<Lunch>(v).Count > 0) return false;
            if (!_lastWorkAt.TryGetValue(v, out int3 at) || !FarFromStock(v, at)) return false;
            foreach (Item f in ItemCatalog.Foods)
            {
                if (!Available(v, f, 1)) continue;
                Begin(v, new VillagerTask { Kind = TaskKind.TakeLunch, Item = f, Count = 1 }, "pegando um lanche");
                return true;
            }
            return false;
        }

        void DoTakeLunch(Entity v, VillagerTask task)
        {
            if (!Fetch(v, ref task, task.Item, 1)) return;
            Carrying c = Carried(v);
            SetCarried(v, c.Item, c.Count - 1);
            EntityManager.SetComponentData(v, new Lunch { Food = task.Item, Count = 1 });
            Pieces.Pack(EntityManager, v, task.Item, 1); // Ofícios: a refeição de qualidade vai no farnel
            Finish(v);
        }

        bool TryEat(Entity v)
        {
            if (CoolingDown(v, TaskKind.Eat)) return false;
            Lunch lunch = EntityManager.GetComponentData<Lunch>(v);
            if (lunch.Count > 0)
            {
                // A lunch along: eaten right here, no walk back to the stock.
                Begin(v, new VillagerTask { Kind = TaskKind.Eat, Item = lunch.Food, Count = 1, Block = 1, Step = 2, Timer = 4f }, "comendo o lanche");
                return true;
            }
            // What they fancy most: filling food, but not the same thing over and over.
            Item food = default;
            float best = float.MinValue;
            DynamicBuffer<MealMemory> memory = EntityManager.GetBuffer<MealMemory>(v);
            foreach (Item f in ItemCatalog.Foods)
            {
                if (!Available(v, f, 1)) continue;
                float appeal = Meals.Appeal(f, memory, EntityManager.GetComponentData<Tastes>(v));
                if (appeal > best) { best = appeal; food = f; }
            }
            if (!ItemCatalog.IsFood(food) || !Available(v, food, 1))
            {
                SetStatus(v, "com fome, sem comida", IdleReason.NoFood);
                SetNoFood(v, true);
                return false;
            }
            Begin(v, new VillagerTask { Kind = TaskKind.Eat, Item = food, Count = 1 }, "indo comer");
            return true;
        }

        void DoEat(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (task.Step <= 1)
            {
                if (!Fetch(v, ref task, task.Item, 1)) return;
                // A chair at a table, if there is a free one; otherwise eat here.
                task.Index = 0;
                Entity chair = FreeObject(PartKind.Chair, v, requireTable: true);
                if (chair != Entity.Null && StartWalk(v, em.GetComponentData<MechanicalPart>(chair).Anchor))
                {
                    _objectUse[chair] = v;
                    task.Index = 1;
                    task.Entity = chair;
                }
                Next(v, ref task, 2, 4f);
                SetStatus(v, "comendo");
                return;
            }
            if (task.Index == 1 && em.Exists(task.Entity) && em.HasComponent<MechanicalPart>(task.Entity))
            {
                // Seated on the chair's use spot, facing as it does.
                MechanicalPart chairPart = em.GetComponentData<MechanicalPart>(task.Entity);
                VillagerBody seated = em.GetComponentData<VillagerBody>(v);
                PartCatalog.UseInWorld(chairPart.Kind, chairPart.Anchor, chairPart.Orientation, out seated.Position, out seated.Heading, out _);
                seated.Working = true;
                em.SetComponentData(v, seated);
                task.Timer -= _dt * WorkSpeed(v);
                em.SetComponentData(v, task);
                if (task.Timer > 0f) return;
            }
            else if (!Work(v, ref task, em.GetComponentData<VillagerBody>(v).Feet + new int3(0, 0, 1))) return;
            if (task.Block == 1)
            {
                // The lunch they brought.
                Lunch lunch = em.GetComponentData<Lunch>(v);
                lunch.Count = (byte)math.max(0, lunch.Count - 1);
                em.SetComponentData(v, lunch);
            }
            else
            {
                Carrying c = Carried(v);
                if (c.Item == task.Item && c.Count > 0) SetCarried(v, c.Item, c.Count - 1);
            }
            VillagerNeeds needs = em.GetComponentData<VillagerNeeds>(v);
            // Ofícios: a refeição de qualidade sustenta mais (a melhor do estoque vai primeiro).
            needs.Food = math.min(1f, needs.Food + ItemCatalog.FoodValue(task.Item) * Governance.MealFactor(_rationing) // H3-3: Racionamento
                * CraftQualities.Effect(Pieces.Use(em, task.Block == 1 ? v : HomeOf(v), task.Item)));
            em.SetComponentData(v, needs);
            // Tastes: a favourite is a treat; a food they dislike just takes the meal's good thoughts away.
            Tastes tastes = em.GetComponentData<Tastes>(v);
            bool disliked = task.Item == tastes.DislikesFood;
            if (task.Item == tastes.LovesFood) { tastes.Known |= Tastes.KnowsFood; Thoughts.Add(em, v, ThoughtKind.AteFavouriteFood, _now); }
            if (disliked) tastes.Known |= Tastes.KnowsDislike;
            em.SetComponentData(v, tastes);
            if (task.Index == 1 && !disliked) Thoughts.Add(em, v, ThoughtKind.AteAtTable, _now);
            if (task.Index == 1 && em.Exists(task.Entity) && em.HasComponent<PartQuality>(task.Entity))
                Thoughts.Add(em, v, ThoughtKind.SatInAFineChair, _now); // a good chair makes the meal
            if (ItemCatalog.IsDish(task.Item))
            {
                // A cooked dish: a lift until bedtime, and a good thought.
                em.SetComponentData(v, new MealBuff { Kind = MealBuff.Of(task.Item), Until = _now + WorldTime.DayLength });
                if (!disliked) Thoughts.Add(em, v, ThoughtKind.SavoredAMeal, _now);
            }
            else if (task.Item == Item.Bread && em.GetComponentData<Villager>(v).Trait == Trait.Glutton && !disliked)
                Thoughts.Add(em, v, ThoughtKind.SavoredAMeal, _now); // a glutton savours even bread
            int eatStars = RoomStars(v, out RoomInfo eatRoom);
            if (!disliked && eatStars >= 2) Thoughts.Add(em, v, ThoughtKind.AteInALovelyPlace, _now);
            else if (!disliked && eatStars == 1) Thoughts.Add(em, v, ThoughtKind.AteInANicePlace, _now);
            NoticeFavourite(v, eatRoom);
            DynamicBuffer<MealMemory> meals = em.GetBuffer<MealMemory>(v);
            Meals.Remember(meals, task.Item);
            if (Meals.Variety(meals) >= 3) Thoughts.Add(em, v, ThoughtKind.VariedMenu, _now); // only good: the same food never hurts
            Finish(v);
        }

        /// <summary>Their favourite piece of furniture or decoration in the room: a good thought,
        /// and now they know it is their favourite.</summary>
        void NoticeFavourite(Entity v, in RoomInfo room)
        {
            EntityManager em = EntityManager;
            if (!room.Enclosed) return;
            Tastes tastes = em.GetComponentData<Tastes>(v);
            if ((int)tastes.LovesThing >= 64 || (room.Kinds & (1ul << (int)tastes.LovesThing)) == 0) return;
            tastes.Known |= Tastes.KnowsThing;
            em.SetComponentData(v, tastes);
            Thoughts.Add(em, v, ThoughtKind.FavouriteThingNearby, _now);
        }

        /// <summary>Stars of the room around a villager (0 outdoors), an artist seeing a little more.</summary>
        int RoomStars(Entity v, out RoomInfo room)
        {
            EntityManager em = EntityManager;
            int3 at = (int3)math.floor(em.GetComponentData<VillagerBody>(v).Position + new float3(0f, 0.1f, 0f));
            if (!Rooms.Find(em, ref _w, at, out room)) return 0;
            float beauty = room.Beauty * (em.GetComponentData<Villager>(v).Trait == Trait.Artist ? 1.5f : 1f);
            return beauty >= 3f ? 3 : beauty >= 2f ? 2 : beauty >= 1f ? 1 : 0;
        }

        readonly HashSet<int> _ids = new HashSet<int>();
        int _idsOf = -1;

        /// <summary>Existe um morador com este número? O conjunto é montado uma vez por quadro (ou quando alguém chega ou parte).</summary>
        bool IsVillager(int id)
        {
            int count = _villagers.CalculateEntityCount();
            if (_idsOf != count)
            {
                _ids.Clear();
                using NativeArray<Villager> all = _villagers.ToComponentDataArray<Villager>(Allocator.Temp);
                foreach (Villager o in all) _ids.Add(o.Id);
                _idsOf = count;
            }
            return _ids.Contains(id);
        }

        /// <summary>The owner of a bed, if that villager still lives in the village; 0 for none.</summary>
        int OwnerOf(Entity bed)
        {
            EntityManager em = EntityManager;
            if (!em.HasComponent<BedOwner>(bed)) return 0;
            int id = em.GetComponentData<BedOwner>(bed).OwnerId;
            if (id == 0) return 0;
            if (id == Travellers.BedForTravellers) return id; // set aside, not a villager who left
            return IsVillager(id) ? id : 0; // they left: the bed is free to take
        }

        /// <summary>
        /// A bed for the night: one's own if it is free; else a free bed nobody owns, which becomes
        /// theirs; else someone else's free bed (borrowed, no hard feelings); else the floor.
        /// </summary>
        Entity ChooseBed(Entity v)
        {
            EntityManager em = EntityManager;
            int id = em.GetComponentData<Villager>(v).Id;
            float3 at = em.GetComponentData<VillagerBody>(v).Position;
            using NativeArray<Entity> objects = _objects.ToEntityArray(Allocator.Temp);
            // The sick and the weak go to the nearest free infirmary bed first (no one owns those).
            bool needsCare = em.HasComponent<Illness>(v) || em.GetComponentData<VillagerNeeds>(v).Health < VillagerRules.WeakBelow;
            if (needsCare)
            {
                Entity care = Entity.Null;
                float careD = float.MaxValue;
                foreach (Entity o in objects)
                {
                    MechanicalPart part = em.GetComponentData<MechanicalPart>(o);
                    if (part.Kind != PartKind.Bed || !Colds.IsInfirmary(em, o) || !MechanicsSystem.IsBuilt(em, o) || !Ours(v, part.Anchor)) continue;
                    if (_objectUse.TryGetValue(o, out Entity user) && user != v && em.Exists(user)) continue;
                    if (Unreachable(part.Anchor)) continue;
                    float d = math.distancesq(at, part.Anchor);
                    if (d < careD) { careD = d; care = o; }
                }
                if (care != Entity.Null) return care;
            }
            Entity own = Entity.Null, unowned = Entity.Null, borrowed = Entity.Null;
            float unownedD = float.MaxValue, borrowedD = float.MaxValue;
            foreach (Entity o in objects)
            {
                MechanicalPart part = em.GetComponentData<MechanicalPart>(o);
                if (part.Kind != PartKind.Bed || !MechanicsSystem.IsBuilt(em, o) || !Ours(v, part.Anchor)) continue;
                if (Colds.IsInfirmary(em, o)) continue; // the healthy never take an infirmary bed
                if (_objectUse.TryGetValue(o, out Entity user) && user != v && em.Exists(user)) continue;
                if (Unreachable(part.Anchor)) continue;
                int owner = OwnerOf(o);
                if (owner == Travellers.BedForTravellers) continue; // set aside for travellers
                float d = math.distancesq(at, part.Anchor);
                if (owner == id) own = o;
                else if (owner == 0 && d < unownedD) { unownedD = d; unowned = o; }
                else if (owner != 0 && d < borrowedD) { borrowedD = d; borrowed = o; }
            }
            if (own != Entity.Null) return own;
            if (unowned != Entity.Null)
            {
                // Has a bed of their own already (taken tonight)? Borrow; otherwise this one is theirs now.
                bool hasOwn = false;
                foreach (Entity o in objects)
                    if (em.GetComponentData<MechanicalPart>(o).Kind == PartKind.Bed && OwnerOf(o) == id) hasOwn = true;
                if (!hasOwn)
                {
                    if (em.HasComponent<BedOwner>(unowned)) em.SetComponentData(unowned, new BedOwner { OwnerId = id });
                    else em.AddComponentData(unowned, new BedOwner { OwnerId = id });
                }
                return unowned;
            }
            return borrowed;
        }

        bool TrySleep(Entity v)
        {
            if (CoolingDown(v, TaskKind.Sleep)) return false;
            Entity bed = ChooseBed(v);
            if (bed != Entity.Null) _objectUse[bed] = v;
            if (bed != Entity.Null) _sleepingIn[v] = bed; else _sleepingIn.Remove(v);
            Begin(v, new VillagerTask { Kind = TaskKind.Sleep, Entity = bed }, "indo dormir");
            return true;
        }

        void DoSleep(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (task.Step == 0)
            {
                if (task.Entity != Entity.Null && em.Exists(task.Entity)
                    && StartWalk(v, em.GetComponentData<MechanicalPart>(task.Entity).Anchor))
                {
                    Next(v, ref task, 1);
                    return;
                }
                task.Entity = Entity.Null;
                Next(v, ref task, 1);
                return;
            }
            VillagerBody body = em.GetComponentData<VillagerBody>(v);
            body.Sleeping = true;
            if (task.Entity != Entity.Null && em.Exists(task.Entity))
            {
                // Laid in the bed's use spot (the drawing lays them down from there).
                MechanicalPart bed = em.GetComponentData<MechanicalPart>(task.Entity);
                PartCatalog.UseInWorld(bed.Kind, bed.Anchor, bed.Orientation, out body.Position, out body.Heading, out _);
            }
            em.SetComponentData(v, body);
            SetStatus(v, Colds.HasFever(em, v) ? "de cama, com febre" : task.Entity != Entity.Null ? "dormindo na cama" : "dormindo no chão");
            VillagerNeeds needs = em.GetComponentData<VillagerNeeds>(v);
            // An early riser is up before dawn once half rested; the rest at daybreak.
            bool early = em.GetComponentData<Villager>(v).Trait == Trait.EarlyRiser
                && _time.Hour >= WorldTime.NightEnds - 1.5f && _time.Hour < 12f && needs.Energy > 0.5f;
            var sleeper = em.GetComponentData<Villager>(v);
            bool assigned = Patrols.Next(em,v,sleeper,out _);
            bool rested = needs.Energy >= 0.99f || (assigned
                ? Patrols.OnShift(sleeper,_time.IsNight) && needs.Energy > 0.5f
                : (!_time.IsNight && needs.Energy > 0.65f) || early);
            // A fever keeps them in bed; up only for food within reach, or when it is gone.
            if (Colds.HasFever(em, v))
                rested = (needs.Food < VillagerRules.EatBelow(em, v) && !CoolingDown(v, TaskKind.Eat) && FoodNearby(v, out _))
                    || (v == _feverHelper && (!_helperUpDay.TryGetValue(v, out int upOn) || upOn != _time.Day));
            if (!rested) return;
            if (task.Entity != Entity.Null)
            {
                Thoughts.Add(em, v, ThoughtKind.SleptInBed, _now);
                int id = em.GetComponentData<Villager>(v).Id;
                if (em.Exists(task.Entity) && OwnerOf(task.Entity) == id)
                    Thoughts.Add(em, v, ThoughtKind.SleptInOwnBed, _now);
                int sleepStars = RoomStars(v, out RoomInfo room);
                if (sleepStars >= 2) Thoughts.Add(em, v, ThoughtKind.SleptInALovelyRoom, _now);
                else if (sleepStars == 1) Thoughts.Add(em, v, ThoughtKind.SleptInACozyRoom, _now);
                if (room.Enclosed && room.Beds > 0 && room.SoleBedOwner == id) Thoughts.Add(em, v, ThoughtKind.SleptInOwnRoom, _now);
                NoticeFavourite(v, room);
            }
            em.SetComponentData(v, new MealBuff()); // a dish's lift lasts until they wake
            if (Alchemy.Active(em, v, Potion.MoonTea))
            {
                // H4-5: o chá da lua vale até acordar.
                em.RemoveComponent<PotionEffect>(v);
                Thoughts.Add(em, v, ThoughtKind.DreamtWell, _now);
            }
            body.Sleeping = false;
            body.Position = VillagerBody.Centre(body.Feet);
            em.SetComponentData(v, body);
            Finish(v);
        }

        /// <summary>A built object of a kind nobody else is using (a chair: next to a table), nearest first.</summary>
        Entity FreeObject(PartKind kind, Entity v, bool requireTable = false)
        {
            EntityManager em = EntityManager;
            float3 at = em.GetComponentData<VillagerBody>(v).Position;
            Entity best = Entity.Null;
            float bestDistance = float.MaxValue;
            using NativeArray<Entity> objects = _objects.ToEntityArray(Allocator.Temp);
            foreach (Entity o in objects)
            {
                MechanicalPart part = em.GetComponentData<MechanicalPart>(o);
                if (part.Kind != kind || !MechanicsSystem.IsBuilt(em, o) || !Ours(v, part.Anchor)) continue;
                if (_objectUse.TryGetValue(o, out Entity user) && user != v && em.Exists(user)) continue;
                if (Unreachable(part.Anchor)) continue;
                if (requireTable && !NextTo(PartKind.Table, part.Anchor) && !NextTo(PartKind.SideTable, part.Anchor)) continue;
                float d = math.distancesq(at, part.Anchor);
                if (d < bestDistance) { bestDistance = d; best = o; }
            }
            return best;
        }

        /// <summary>A part of this kind beside the cell (any of its cells, a table being two by two).</summary>
        bool NextTo(PartKind kind, int3 cell)
        {
            using NativeArray<MechanicalPart> parts = _objects.ToComponentDataArray<MechanicalPart>(Allocator.Temp);
            var footprint = new NativeList<int3>(8, Allocator.Temp);
            bool found = false;
            foreach (MechanicalPart p in parts)
            {
                if (p.Kind != kind) continue;
                footprint.Clear();
                PartCatalog.Footprint(p.Kind, p.Anchor, p.Orientation, footprint);
                foreach (int3 c in footprint)
                    if (c.y == cell.y && math.cmax(math.abs(c - cell)) <= 1) { found = true; break; }
                if (found) break;
            }
            footprint.Dispose();
            return found;
        }

        // ------------------------------------------------------------------ professions

        bool TryTakeProfession(Entity v)
        {
            EntityManager em = EntityManager;
            if (!em.HasComponent<ProfessionRequest>(v)) return false;
            ProfessionRequest request = em.GetComponentData<ProfessionRequest>(v);
            if (!request.Pending) return false;
            Villager villager = em.GetComponentData<Villager>(v);
            if (villager.Profession == request.Wanted)
            {
                em.SetComponentData(v, new ProfessionRequest());
                return false;
            }
            string cannot = Professions.Requirement(request.Wanted, villager,
                em.HasComponent<TradeExperience>(v) ? em.GetComponentData<TradeExperience>(v) : default);
            if (villager.Profession == Profession.Druid) cannot = "o Druida não deixa de ser Druida"; // H4-5
            if (cannot == null && !Deeds.Known(em, request.Wanted)) cannot = "esse ofício ainda não foi descoberto";
            if (cannot != null)
            {
                em.SetComponentData(v, new ProfessionRequest());
                ColonyLog.Post(em, $"{villager.Name} não pode ser {Professions.Name(request.Wanted).ToLowerInvariant()}: {cannot}.", MessageKind.Work, null, v);
                return false;
            }
            if (!Professions.Tool(request.Wanted, out Item tool))
            {
                // Finish returning any earlier tool before taking this one off.
                if (Carried(v).Count > 0 && TryStore(v)) return true;
                bool returningTool = ReturnProfessionTool(v, villager.Profession);
                villager.IronSword = false;
                TradeExperience kept = em.HasComponent<TradeExperience>(v) ? em.GetComponentData<TradeExperience>(v) : default;
                TradeExperience.Switch(ref villager, ref kept, Profession.Worker);
                if (em.HasComponent<TradeExperience>(v)) em.SetComponentData(v, kept);
                em.SetComponentData(v, villager);
                em.SetComponentData(v, new ProfessionRequest());
                WornChanged(v, default);
                return returningTool;
            }
            if (!Available(v, tool, 1))
            {
                SetStatus(v, "esperando " + ItemCatalog.Name(tool).ToLowerInvariant(), IdleReason.NoTool);
                return false;
            }
            Begin(v, new VillagerTask { Kind = TaskKind.TakeProfession, Item = tool, Count = 1 }, "buscando ferramenta");
            return true;
        }

        /// <summary>Towards evening, someone without a lantern takes one from the stock if there is one.</summary>
        bool TryTakeLantern(Entity v)
        {
            if (_time.Hour < 18f && !_time.IsNight) return false;
            if (EntityManager.GetComponentData<Villager>(v).Lantern || !Available(v, Item.Lantern, 1)) return false;
            Begin(v, new VillagerTask { Kind = TaskKind.TakeProfession, Item = Item.Lantern, Count = 1, Index = 2 }, "buscando uma lanterna");
            return true;
        }

        /// <summary>H4-1: entrou na caverna sem vela (ou a dele acabou): pega uma do estoque, se houver.</summary>
        bool TryTakeCandle(Entity v)
        {
            EntityManager em = EntityManager;
            if (!em.HasComponent<CandleWanted>(v) || em.HasComponent<Candle>(v)) return false;
            if (!Available(v, Item.Candle, 1)) return false;
            Begin(v, new VillagerTask { Kind = TaskKind.TakeProfession, Item = Item.Candle, Count = 1, Index = 4 }, "buscando uma vela");
            return true;
        }

        /// <summary>H4-1: sozinho no escuro e a vela acabou: volta ao claro mais perto antes de qualquer tarefa.</summary>
        bool TryLeaveDark(Entity v)
        {
            EntityManager em = EntityManager;
            if (!em.HasComponent<CandleWanted>(v) || !em.GetComponentData<CandleWanted>(v).Out) return false;
            if (Alchemy.SeesInDark(em, v)) return false; // H4-2: com o elixir de visão o escuro não pesa
            em.SetComponentData(v, new CandleWanted());
            DeepLight light = DeepLight.For(em);
            if (!light.InTheDark(em, ref _w, v)) return false;
            int3 feet = em.GetComponentData<VillagerBody>(v).Feet;
            _leaveStart.Clear();
            _leaveStart.Add(feet);
            _leaveRegion.Clear();
            Nav.Flood(ref _w, _leaveStart, 600, _leaveRegion);
            int3 best = default;
            int bestD = int.MaxValue;
            foreach (int3 c in _leaveRegion)
            {
                int d = math.abs(c.x - feet.x) + math.abs(c.y - feet.y) + math.abs(c.z - feet.z);
                if (d >= bestD || !light.IsLit(em, ref _w, c)) continue;
                bestD = d;
                best = c;
            }
            if (bestD == int.MaxValue || !StartWalk(v, best)) return false;
            Begin(v, new VillagerTask { Kind = TaskKind.Wander, Step = 1, Timer = 1f }, "voltando ao claro");
            return true;
        }

        readonly List<int3> _leaveStart = new List<int3>(1), _leaveRegion = new List<int3>(600);

        /// <summary>H4-1: um pedestal vazio e uma relíquia no estoque: alguém a leva e a expõe.</summary>
        bool TryShowRelic(Entity v, in Carrying carried)
        {
            EntityManager em = EntityManager;
            if (carried.Count > 0 && carried.Item != Item.Relic) return false;
            if (carried.Count == 0 && !Available(v, Item.Relic, 1)) return false;
            using var q = Lookup.Of<MechanicalPart>(em);
            using var parts = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in parts)
            {
                MechanicalPart p = em.GetComponentData<MechanicalPart>(e);
                if (p.Kind != PartKind.Pedestal || em.HasComponent<RelicShown>(e) || !MechanicsSystem.IsBuilt(em, e)) continue;
                if (!Ours(v, p.Anchor) || Unreachable(p.Anchor) || IsReserved(p.Anchor, v) || !Reserve(p.Anchor, v)) continue;
                Begin(v, new VillagerTask { Kind = TaskKind.TakeProfession, Item = Item.Relic, Count = 1, Index = 5, Entity = e, Target = p.Anchor,
                    Step = carried.Count > 0 ? (byte)2 : (byte)0 }, "levando uma relíquia ao pedestal");
                return true;
            }
            return false;
        }

        bool TryUpgradeTool(Entity v, in Carrying carried, bool mayMine, bool mayChop)
        {
            EntityManager em = EntityManager;
            var soldier = em.GetComponentData<Villager>(v);
            if (!soldier.IronSword && !Combat.HasBlade(em, v) && !Loadout.Picked(em, v, GearSlot.Weapon) && Professions.BetterWeapon(soldier.Profession, soldier.Experience, out Item better) &&
                (carried.Count == 0 ? Available(v, better, 1) : carried.Item == better))
            {
                Begin(v, new VillagerTask { Kind = TaskKind.TakeProfession, Item = better, Count = 1, Index = 3 },
                    "buscando " + ItemCatalog.Name(better).ToLowerInvariant());
                return true;
            }
            if (!em.HasComponent<ToolGrade>(v)) return false;
            ToolGrade tools = em.GetComponentData<ToolGrade>(v);
            Carrying held = carried;

            bool Take(WorkKind work)
            {
                // A melhor primeiro (aço negro, ferro, comum); ninguém troca a que tem por uma pior.
                if (Loadout.Picked(em, v, work == WorkKind.Mine ? GearSlot.Pickaxe : GearSlot.Axe)) return false;
                float has = tools.Speed(work == WorkKind.Mine);
                Professions.IronTool(work, out Item iron);
                return Better(Professions.BlackTool(work)) || Better(iron) || Better(Professions.CommonTool(work));
                bool Better(Item tool) => Professions.ToolSpeed(tool) > has && Fetches(tool);
            }

            bool Fetches(Item iron)
            {
                if (tools.Has(iron)) return false;
                if (held.Count > 0 ? held.Item != iron : !Available(v, iron, 1) || !FindSlotWith(v, iron, out _, out _))
                    return false;
                Begin(v, new VillagerTask { Kind = TaskKind.TakeProfession, Item = iron, Count = 1, Index = 1 },
                    "buscando " + ItemCatalog.Name(iron).ToLowerInvariant());
                return true;
            }

            return mayMine && Take(WorkKind.Mine) || mayChop && Take(WorkKind.Chop);
        }

        bool ReturnProfessionTool(Entity v, Profession profession)
        {
            if (!Professions.Tool(profession, out Item oldTool)) return false;
            bool some = !Combat.PlainGivenUp(EntityManager, v, profession); // X-010: a arma simples já voltou quando ele pegou a melhor
            if (Professions.BetterWeapon(profession, int.MaxValue, out Item better))
            {
                var who = EntityManager.GetComponentData<Villager>(v);
                if (who.IronSword) { oldTool = better; some = true; }
                who.IronSword = false;
                EntityManager.SetComponentData(v, who);
            }
            Loadout.Free(EntityManager, v, GearSlot.Weapon);
            Loadout.Free(EntityManager, v, GearSlot.OffHand);
            // H4-6: as armas especiais e a flecha não gasta ficam para quem luta.
            if (EntityManager.HasComponent<Equipment>(v))
            {
                Equipment gear = EntityManager.GetComponentData<Equipment>(v);
                int3 feet = EntityManager.GetComponentData<VillagerBody>(v).Feet;
                if (gear.BlackSword) StockpileOps.Drop(EntityManager, Item.BlackSword, 1, feet);
                if (gear.StarBlade) StockpileOps.Drop(EntityManager, Item.StarBlade, 1, feet);
                if (gear.Longbow) StockpileOps.Drop(EntityManager, Item.Longbow, 1, feet);
                if (gear.ObsidianArrow) StockpileOps.Drop(EntityManager, Item.ObsidianArrow, 1, feet);
                gear.BlackSword = gear.StarBlade = gear.Longbow = gear.ObsidianArrow = false;
                EntityManager.SetComponentData(v, gear);
            }
            if (!some) { }
            else if (Carried(v).Count == 0) SetCarried(v, oldTool, 1);
            else StockpileOps.Drop(EntityManager, oldTool, 1, EntityManager.GetComponentData<VillagerBody>(v).Feet, FlowCause.Moved);
            WornChanged(v, default);
            return true;
        }

        /// <summary>Ofícios: o que ele usa mudou. As peças que ele não usa mais voltam ao assentamento;
        /// a que passou a usar (put) vem de lá, a melhor que houver.</summary>
        void WornChanged(Entity v, Item put)
        {
            BodyClothing.Follow(EntityManager, v, put);
        }

        /// <summary>H4-1: buscar a relíquia, ir ao pedestal e expô-la.</summary>
        void ShowRelic(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (!em.Exists(task.Entity) || em.HasComponent<RelicShown>(task.Entity)) { Finish(v); return; }
            if (task.Step <= 1)
            {
                if (!Fetch(v, ref task, Item.Relic, 1)) return;
                Next(v, ref task, 2);
                return;
            }
            if (task.Step == 2)
            {
                if (!WalkToWork(v, task.Target)) { Fail(v, task.Target, "sem caminho até o pedestal"); return; }
                Next(v, ref task, 3, 2f);
                return;
            }
            if (!Work(v, ref task, task.Target)) return;
            Carrying held = Carried(v);
            if (held.Item != Item.Relic || held.Count <= 0) { Next(v, ref task, 0); return; }
            SetCarried(v, held.Item, held.Count - 1);
            em.AddComponentData(task.Entity, new RelicShown { Look = (byte)(math.hash(task.Target) % CaveRules.RelicLooks) });
            ColonyLog.Post(em, $"Uma relíquia exposta no pedestal: +{CaveRules.PedestalRank} no rank.", MessageKind.Goal, task.Target, v);
            Finish(v);
        }

        void DoTakeProfession(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (task.Index == 0)
            {
                ProfessionRequest pending = em.GetComponentData<ProfessionRequest>(v);
                if (!pending.Pending || !Professions.Tool(pending.Wanted, out Item wanted) || wanted != task.Item)
                {
                    Finish(v);
                    return;
                }
            }
            if (task.Index == 5)
            {
                ShowRelic(v, task);
                return;
            }
            if (!Fetch(v, ref task, task.Item, 1)) return;
            if (task.Index == 4)
            {
                // H4-1: a vela, para a caverna; acesa só lá dentro (DeepCaveSystem).
                em.AddComponentData(v, new Candle { Left = CaveRules.CandleDays });
                if (em.HasComponent<CandleWanted>(v)) em.RemoveComponent<CandleWanted>(v);
                Carrying candle = Carried(v);
                SetCarried(v, candle.Item, candle.Count - 1);
                Finish(v);
                return;
            }
            if (task.Index == 3)
            {
                var guard = em.GetComponentData<Villager>(v);
                if (!guard.IronSword && Professions.BetterWeapon(guard.Profession, guard.Experience, out Item better) && better == task.Item
                    && Professions.Tool(guard.Profession, out _))
                {
                    SetCarried(v, better, 0);
                    List<Item> off = Loadout.Wear(em, v, better, default); // a simples (ou o arco longo) volta na mão
                    if (off.Count > 0) { SetCarried(v, off[0], 1); off.RemoveAt(0); LayDown(v, off); }
                }
                Finish(v);
                return;
            }
            if (task.Index == 2)
            {
                // The lantern: kept from now on (it hangs at the belt by day).
                Villager holder = em.GetComponentData<Villager>(v);
                holder.Lantern = true;
                em.SetComponentData(v, holder);
                Carrying lantern = Carried(v);
                SetCarried(v, lantern.Item, lantern.Count - 1);
                Finish(v);
                return;
            }
            if (task.Index == 1)
            {
                // Work tools are personal equipment, separate from the tool used to take up a trade.
                Villager owner = em.GetComponentData<Villager>(v);
                ToolGrade tools = em.GetComponentData<ToolGrade>(v);
                // A melhor no lugar da que tinha, que fica para outro.
                Item old = tools.Take(task.Item);
                em.SetComponentData(v, tools);
                Carrying held = Carried(v);
                SetCarried(v, held.Item, held.Count - 1);
                if (old != default) StockpileOps.Drop(em, old, 1, em.GetComponentData<VillagerBody>(v).Feet, FlowCause.Moved);
                WornChanged(v, task.Item); // Ofícios: a peça nova vai com ele; a antiga fica com a que largou
                // A comum é de todo dia: sem aviso (a ficha mostra).
                if (Professions.ToolSpeed(task.Item) > Professions.CommonToolSpeed)
                    ColonyLog.Post(em, $"{owner.Name} agora trabalha com {ItemCatalog.Name(task.Item).ToLowerInvariant()}.", MessageKind.Villager, null, v);
                Finish(v);
                return;
            }
            ProfessionRequest request = em.GetComponentData<ProfessionRequest>(v);
            Villager villager = em.GetComponentData<Villager>(v);
            Profession previous = villager.Profession;
            TradeExperience kept = em.HasComponent<TradeExperience>(v) ? em.GetComponentData<TradeExperience>(v) : default;
            TradeExperience.Switch(ref villager, ref kept, request.Wanted); // what they knew of it comes back
            if (em.HasComponent<TradeExperience>(v)) em.SetComponentData(v, kept);
            em.SetComponentData(v, villager);
            Lives.OnTookTrade(em, v); // H3-4: a parent's trade, learned at home
            em.SetComponentData(v, new ProfessionRequest());
            Carrying c = Carried(v);
            SetCarried(v, c.Item, c.Count - 1);
            ReturnProfessionTool(v, previous);
            if (Professions.Tool(villager.Profession, out Item newTool)) WornChanged(v, newTool);
            ColonyLog.Post(em, $"{villager.Name} agora é {Professions.Name(villager.Profession).ToLowerInvariant()}.", MessageKind.Villager, null, v);
            Finish(v);
        }

        // ------------------------------------------------------------------ hauling

        bool TryStore(Entity v)
        {
            Carrying c = Carried(v);
            if (c.Count <= 0 || (_anyJourney && EntityManager.HasComponent<OnJourney>(v))) return false;
            if (!FindSlotFor(v, c.Item, out _, out _))
            {
                StockpileOps.Drop(EntityManager, c.Item, c.Count, EntityManager.GetComponentData<VillagerBody>(v).Feet, c.From);
                SetCarried(v, c.Item, 0);
                SetStatus(v, "estoque cheio", IdleReason.StockFull);
                return false;
            }
            Begin(v, new VillagerTask { Kind = TaskKind.Haul, Step = 2 }, "guardando " + ItemCatalog.Name(c.Item).ToLowerInvariant());
            return true;
        }

        bool TryPriority(Entity v, Villager who)
        {
            if (!_urgentAid.IsEmpty && TryHelpUp(v, true)) return true;
            if (WorkRules.Allowed(who, _rules, WorkKind.Trade) && EntityManager.GetBuffer<QueuedCraft>(v).Length > 0 && TryCraft(v, true)) return true;
            if (WolfTraining.Qualified(who) && WorkRules.Allowed(who, _rules, WorkKind.Trade) && TryTame(v)) return true;
            if (TryAdoptPet(v)) return true; // EXTRA-3
            if (!_urgentGoods.IsEmpty && WorkRules.Allowed(who, _rules, WorkKind.Haul) && TryHaul(v, true)) return true;
            if (WorkRules.Allowed(who, _rules, WorkKind.Build))
            {
                if (!_urgentObjects.IsEmpty && TryBuildObject(v, true)) return true;
                if (!_urgentSites.IsEmpty && TrySites(v, false, true)) return true;
            }
            return !_urgentSites.IsEmpty && WorkRules.Allowed(who, _rules, WorkKind.Mine) && TrySites(v, true, true);
        }

        // Only interrupt ordinary work after we have actually secured a more urgent job.
        void Reconsider(Entity v)
        {
            var em = EntityManager;
            if (!CanDirect(em, v) || em.HasComponent<Child>(v) || Carried(v).Count != 0) return;
            var who = em.GetComponentData<Villager>(v);
            if (who.Retired || (_raid && Professions.Fights(who.Profession))) return;
            var old = em.GetComponentData<VillagerTask>(v);
            if (old.Kind is not (TaskKind.Wander or TaskKind.Chop or TaskKind.Forage or TaskKind.Mine
                or TaskKind.Build or TaskKind.Haul or TaskKind.BuildObject or TaskKind.Train or TaskKind.None)) return;
            if (old.Entity != Entity.Null && (em.HasComponent<WorkFirst>(old.Entity) || em.HasComponent<HaulFirst>(old.Entity))) return;
            if (!TryPriority(v, who)) return;
            if (old.Kind == TaskKind.Haul) Release(old.Entity, v);
            if (old.Kind == TaskKind.BuildObject) UnreserveObject(old.Entity, v);
            if (old.Kind == TaskKind.Train) _objectUse.Remove(old.Entity);
            if (_reserved.TryGetValue(old.Target, out var owner) && owner == v &&
                !old.Target.Equals(em.GetComponentData<VillagerTask>(v).Target)) _reserved.Remove(old.Target);
            em.SetComponentData(v, new PathState());
            var body = em.GetComponentData<VillagerBody>(v);
            body.Working = false;
            em.SetComponentData(v, body);
        }

        bool TryHaul(Entity v, bool urgentOnly = false)
        {
            if (!HasStockpiles || _groundItems.IsEmpty) return false;
            EntityManager em = EntityManager;
            float3 at = em.GetComponentData<VillagerBody>(v).Position;
            Entity best = Entity.Null;
            float bestDistance = float.MaxValue;
            using NativeArray<Entity> items = (urgentOnly ? _urgentGoods : _groundItems).ToEntityArray(Allocator.Temp);
            // A slot lookup answers the same question for all stacks of a kind during this decision.
            System.Span<byte> room = stackalloc byte[ColonyStock.ItemCount];
            room.Clear();
            foreach (Entity e in items)
            {
                GroundItem g = em.GetComponentData<GroundItem>(e);
                if (g.ReservedBy != Entity.Null && g.ReservedBy != v && em.Exists(g.ReservedBy)) continue;
                if (Unreachable(g.Cell) || !Ours(v, g.Cell)) continue;
                float d = math.distancesq(at, g.Cell);
                if (em.HasComponent<HaulFirst>(e)) d -= 1e7f; // asked for: before anything else
                // (O que cai numa célula do próprio estoque também é guardado: antes ficava ali para sempre, sem contar.)
                if (d >= bestDistance) continue;
                ref byte fits = ref room[(int)g.Item];
                if (fits == 0) fits = FindSlotFor(v, g.Item, out _, out _) ? (byte)1 : (byte)2;
                if (fits == 1) { bestDistance = d; best = e; }
            }
            if (best == Entity.Null) return false;
            GroundItem item = em.GetComponentData<GroundItem>(best);
            item.ReservedBy = v;
            em.SetComponentData(best, item);
            Begin(v, new VillagerTask { Kind = TaskKind.Haul, Entity = best, Target = item.Cell }, "carregando " + ItemCatalog.Name(item.Item).ToLowerInvariant());
            return true;
        }

        void DoHaul(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            switch (task.Step)
            {
                case 0:
                    if (!em.Exists(task.Entity)) { Finish(v); return; }
                    if (_allowHaulBatch)
                    {
                        Nav.WorkSpots(ref _w, task.Target, _goals);
                        if (Nav.IsWalkable(ref _w, task.Target)) _goals.Add(task.Target);
                        RequestHaulRoute(v, task);
                        return;
                    }
                    if (!WalkToWork(v, task.Target, includeTarget: true))
                    {
                        Release(task.Entity, v);
                        Fail(v, task.Target, "sem caminho até o item");
                        return;
                    }
                    Next(v, ref task, 1);
                    return;
                case 1:
                {
                    if (!em.Exists(task.Entity)) { Finish(v); return; }
                    GroundItem g = em.GetComponentData<GroundItem>(task.Entity);
                    Carrying c = Carried(v);
                    if (c.Count > 0 && c.Item != g.Item)
                    {
                        StockpileOps.Drop(em, c.Item, c.Count, em.GetComponentData<VillagerBody>(v).Feet, c.From);
                        c = default;
                    }
                    int limit = CarryLimitFor(v, g.Item);
                    int take = math.min(g.Count, limit - c.Count);
                    SetCarried(v, g.Item, c.Count + take);
                    if (c.Count <= 0) CarriedFrom(v, g.From);
                    g.Count -= take;
                    g.ReservedBy = Entity.Null;
                    if (g.Count <= 0) em.DestroyEntity(task.Entity);
                    else em.SetComponentData(task.Entity, g);
                    GatherNearby(v, g.Item, g.Cell, limit);
                    task.Entity = Entity.Null;
                    Next(v, ref task, 2);
                    return;
                }
                case 2:
                {
                    Carrying c = Carried(v);
                    if (c.Count <= 0) { Finish(v); return; }
                    if (!FindSlotFor(v, c.Item, out Entity pile, out int slot))
                    {
                        StockpileOps.Drop(em, c.Item, c.Count, em.GetComponentData<VillagerBody>(v).Feet, c.From);
                        SetCarried(v, c.Item, 0);
                        SetStatus(v, "estoque cheio", IdleReason.StockFull);
                        Finish(v);
                        return;
                    }
                    int3 cell = em.GetComponentData<Stockpile>(pile).SlotCell(slot);
                    if (_allowHaulBatch && em.GetComponentData<Stockpile>(pile).Container == Entity.Null)
                    {
                        task.Extra = cell;
                        _goals.Clear();
                        _goals.Add(cell);
                        RequestHaulRoute(v, task);
                        return;
                    }
                    if (!WalkToPile(v, pile, cell))
                    {
                        MarkUnreachable(cell);
                        SetStatus(v, "sem caminho até o estoque", IdleReason.NoPath);
                        Finish(v);
                        return;
                    }
                    task.Extra = cell;
                    Next(v, ref task, 3);
                    return;
                }
                default:
                {
                    Carrying c = Carried(v);
                    Entity pile = PileAt(task.Extra);
                    if (pile != Entity.Null && c.Count > 0)
                    {
                        int put = StockpileOps.Deposit(em.GetBuffer<StockpileSlot>(pile), c.Item, c.Count, em.GetComponentData<Stockpile>(pile).PerSlot, c.UnitCost);
                        StockFlows.Put(em, _places.Of(em.GetComponentData<Stockpile>(pile).Min), c.Item, c.From, put);
                        SetCarried(v, c.Item, c.Count - put, c.UnitCost);
                        if (put > 0) ContainerUse.Touch(em.GetComponentData<Stockpile>(pile).Container); // a chest's lid opens
                    }
                    if (Carried(v).Count > 0) { Next(v, ref task, 2); return; }
                    if (em.HasBuffer<ExtraLoad>(v))
                    {
                        var loads = em.GetBuffer<ExtraLoad>(v);
                        while (loads.Length > 0)
                        {
                            var load = loads[0];
                            loads.RemoveAt(0);
                            if (pile != Entity.Null)
                            {
                                var sp = em.GetComponentData<Stockpile>(pile);
                                if (sp.Accepts(load.Item))
                                {
                                    int kept = StockpileOps.Deposit(em.GetBuffer<StockpileSlot>(pile), load.Item, load.Count, sp.PerSlot);
                                    StockFlows.Put(em, _places.Of(sp.Min), load.Item, load.From, kept);
                                    load.Count -= kept;
                                }
                            }
                            if (load.Count == 0) continue;
                            SetCarried(v, load.Item, load.Count);
                            CarriedFrom(v, load.From);
                            Next(v, ref task, 2);
                            return;
                        }
                    }
                    Finish(v);
                    return;
                }
            }
        }

        /// <summary>
        /// Items in a pile that has a better place: a pile that no longer takes them (its filter
        /// changed) sends them to any pile that does; otherwise they go up to a pile of higher
        /// priority that takes them. Never between piles of the same priority, so nothing shuttles
        /// back and forth.
        /// </summary>
        readonly HashSet<Item> _settled = new HashSet<Item>();

        bool TryRestock(Entity v)
        {
            if (!HasStockpiles) return false;
            EntityManager em = EntityManager;
            using NativeArray<Entity> piles = _stockpiles.ToEntityArray(Allocator.Temp);
            if (piles.Length < 2) return false;
            foreach (Entity p in piles)
            {
                Stockpile sp = em.GetComponentData<Stockpile>(p);
                if (!Ours(v, sp.Min)) continue;
                DynamicBuffer<StockpileSlot> slots = em.GetBuffer<StockpileSlot>(p, true);
                _settled.Clear(); // o que esta pilha guarda e nenhuma outra quer: a resposta é a mesma para todas as vagas do item
                for (int i = 0; i < slots.Length; i++)
                {
                    StockpileSlot s = slots[i];
                    if (s.Count <= 0 || _settled.Contains(s.Item)) continue;
                    int3 cell = sp.SlotCell(i);
                    if (IsReserved(cell, v) || Unreachable(cell)) continue;
                    int above = sp.Accepts(s.Item) ? sp.Rank : 0;
                    if (!FindSlotFor(v, s.Item, out _, out _, above, except: p)) { _settled.Add(s.Item); continue; }
                    if (!Reserve(cell, v)) continue;
                    Begin(v, new VillagerTask { Kind = TaskKind.Restock, Entity = p, Index = i, Target = cell, Item = s.Item },
                        "levando " + ItemCatalog.Name(s.Item).ToLowerInvariant() + " para outro estoque");
                    return true;
                }
            }
            return false;
        }

        /// <summary>Restocking: walk to the source slot, take what can be carried, then deliver it
        /// like any hauled item (the best pile that takes it, which is better than the source).</summary>
        void DoRestock(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (!em.Exists(task.Entity)) { Finish(v); return; }
            if (task.Step == 0)
            {
                if (!WalkToPile(v, task.Entity, task.Target)) { Fail(v, task.Target, "sem caminho até o estoque"); return; }
                Next(v, ref task, 1);
                return;
            }
            DynamicBuffer<StockpileSlot> slots = em.GetBuffer<StockpileSlot>(task.Entity);
            if (task.Index >= slots.Length || slots[task.Index].Count <= 0 || slots[task.Index].Item != task.Item) { Finish(v); return; }
            Carrying c = Carried(v);
            if (c.Count > 0 && c.Item != task.Item)
            {
                StockpileOps.Drop(em, c.Item, c.Count, em.GetComponentData<VillagerBody>(v).Feet, c.From);
                c = default;
            }
            StockpileSlot slot = slots[task.Index];
            int take = math.min(slot.Count, CarryLimitFor(v, task.Item) - c.Count);
            if (take <= 0) { Finish(v); return; }
            slot.Count -= take;
            slots[task.Index] = slot;
            StockFlows.Take(em, _places.Of(em.GetComponentData<Stockpile>(task.Entity).Min), task.Item, FlowCause.Moved, take);
            float unitCost = c.Count > 0 ? c.UnitCost : slot.UnitCost > 0f ? slot.UnitCost : ItemCatalog.Value(task.Item);
            SetCarried(v, task.Item, c.Count + take, unitCost);
            CarriedFrom(v, FlowCause.Moved);
            task.Kind = TaskKind.Haul;
            task.Entity = Entity.Null;
            Next(v, ref task, 2);
        }

        // Two side loads for loose materials. Tools and furniture need both hands.
        void GatherNearby(Entity v, Item item, int3 at, int limit)
        {
            EntityManager em = EntityManager;
            Carrying c = Carried(v);
            bool mixed = ItemCatalog.CarryLimit(item) > 1 && em.HasBuffer<ExtraLoad>(v);
            if (c.Count >= limit && !mixed) return;
            using var items = _groundItems.ToEntityArray(Allocator.Temp);
            using var piles = _stockpiles.ToEntityArray(Allocator.Temp);
            foreach (Entity e in items)
            {
                GroundItem g = em.GetComponentData<GroundItem>(e);
                if (g.ReservedBy != Entity.Null && g.ReservedBy != v && em.Exists(g.ReservedBy)) continue;
                int3 d = math.abs(g.Cell - at);
                if (d.x > 3 || d.z > 3 || d.y > 1 || PileAt(g.Cell, piles) != Entity.Null || !Ours(v, g.Cell)) continue;
                int take;
                if (g.Item == item)
                {
                    take = math.min(g.Count, limit - c.Count);
                    if (take <= 0) continue;
                    c.Count += take;
                }
                else
                {
                    if (!mixed || ItemCatalog.CarryLimit(g.Item) <= 1 || Spoilage.PerDay(g.Item) > 0) continue;
                    var loads = em.GetBuffer<ExtraLoad>(v);
                    int i = 0;
                    while (i < loads.Length && loads[i].Item != g.Item) i++;
                    if (i >= 2) continue;
                    if (i == loads.Length)
                    {
                        if (!FindSlotFor(v, g.Item, out _, out _)) continue;
                        loads.Add(new ExtraLoad { Item = g.Item, From = g.From });
                    }
                    var extra = loads[i];
                    take = math.min(g.Count, math.min(5, CarryLimitFor(v, g.Item)) - extra.Count);
                    if (take <= 0) continue;
                    extra.Count += take;
                    loads[i] = extra;
                }
                g.Count -= take;
                if (g.Count == 0) em.DestroyEntity(e);
                else em.SetComponentData(e, g);
            }
            SetCarried(v, item, c.Count);
        }

        /// <summary>A general worker who hauls takes a wheelbarrow from the stock when there is
        /// hauling to do (one villager, one wheelbarrow).</summary>
        bool TryTakeCart(Entity v)
        {
            EntityManager em = EntityManager;
            if (em.GetComponentData<HaulGear>(v).Cart || _groundItems.IsEmpty || !Available(v, Item.Wheelbarrow, 1)) return false;
            Begin(v, new VillagerTask { Kind = TaskKind.TakeCart, Item = Item.Wheelbarrow, Count = 1 }, "buscando o carrinho de mão");
            return true;
        }

        void DoTakeCart(Entity v, VillagerTask task)
        {
            if (!Fetch(v, ref task, Item.Wheelbarrow, 1)) return;
            Carrying c = Carried(v);
            SetCarried(v, c.Item, c.Count - 1);
            EntityManager.SetComponentData(v, new HaulGear { Cart = true });
            Finish(v);
        }

        /// <summary>Someone who took up a trade leaves the wheelbarrow for the haulers.</summary>
        void ReturnCart(Entity v)
        {
            EntityManager.SetComponentData(v, new HaulGear());
            int3 here = EntityManager.GetComponentData<VillagerBody>(v).Feet;
            Entity pile = PileAt(here);
            if (pile != Entity.Null)
            {
                Stockpile store = EntityManager.GetComponentData<Stockpile>(pile);
                if (store.Accepts(Item.Wheelbarrow) && StockpileOps.Deposit(EntityManager.GetBuffer<StockpileSlot>(pile),
                    Item.Wheelbarrow, 1, store.PerSlot) == 1) return;
            }
            // Ground stacks inside a pile are deliberately ignored by haulers.
            if (Carried(v).Count == 0 && FindSlotFor(v, Item.Wheelbarrow, out _, out _))
                SetCarried(v, Item.Wheelbarrow, 1);
            else StockpileOps.Drop(EntityManager, Item.Wheelbarrow, 1, here, FlowCause.Moved);
        }

        void Release(Entity item, Entity v)
        {
            if (!EntityManager.Exists(item) || !EntityManager.HasComponent<GroundItem>(item)) return;
            GroundItem g = EntityManager.GetComponentData<GroundItem>(item);
            if (g.ReservedBy != v) return;
            g.ReservedBy = Entity.Null;
            EntityManager.SetComponentData(item, g);
        }

        // ------------------------------------------------------------------ construction and mining

        bool TryBuild(Entity v) => TrySites(v, mining: false);

        bool TryMine(Entity v) => TrySites(v, mining: true);

        /// <summary>Is anyone up on a site (on its walls, roof or scaffolding, above its floor)? Its
        /// scaffolds stay up until they are down: they may be their only way down.</summary>
        /// <summary>Nothing to do up on a building's scaffolding or roof: come down (the scaffolding
        /// only comes down once nobody is up there).</summary>
        bool TryGetDown(Entity v)
        {
            if (_construction == null || CoolingDown(v, TaskKind.None)) return false;
            EntityManager em = EntityManager;
            int3 feet = em.GetComponentData<VillagerBody>(v).Feet;
            using NativeArray<Entity> sites = _sites.ToEntityArray(Allocator.Temp);
            foreach (Entity site in sites)
            {
                if (em.GetComponentData<ConstructionSite>(site).Status == SiteStatus.Complete) continue;
                if (em.GetBuffer<ScaffoldTower>(site).Length == 0 || !OurSite(v, site)) continue;
                DynamicBuffer<BuildTask> tasks = em.GetBuffer<BuildTask>(site);
                if (tasks.Length == 0) continue;
                _construction.BoxOf(site, out int3 lo, out int3 hi);
                bool up = feet.y > lo.y + 3 && feet.x >= lo.x - 2 && feet.x <= hi.x + 2 && feet.z >= lo.z - 2 && feet.z <= hi.z + 2;
                if (!up) continue;
                // Down beside the building, on the ground.
                foreach (int r in new[] { 3, 6 })
                    if (Nav.TryStandNear(ref _w, new int2(lo.x - r, lo.z - r), lo.y + 1, 4, out int3 spot) && StartWalk(v, spot))
                    {
                        SetStatus(v, "descendo da obra");
                        return true;
                    }
                _needCooldown[(v, TaskKind.None)] = _now + 20.0; // no way down found: look again later
            }
            return false;
        }

        /// <summary>A traveller in the village who has not bought yet, and goods on a stall nobody
        /// minds: someone goes in behind its counter to sell.</summary>
        bool TryTendStall(Entity v)
        {
            EntityManager em = EntityManager;
            if (!Stalls.ShopperAround(em)) return false;
            using NativeArray<Entity> objects = _objects.ToEntityArray(Allocator.Temp);
            foreach (Entity o in objects)
            {
                MechanicalPart part = em.GetComponentData<MechanicalPart>(o);
                if (part.Kind != PartKind.MarketStall || !MechanicsSystem.IsBuilt(em, o) || !Ours(v, part.Anchor)) continue;
                if (_objectUse.TryGetValue(o, out Entity user) && user != v && em.Exists(user)) continue;
                if (Unreachable(part.Anchor) || !Stalls.HasGoods(em, o)) continue;
                _objectUse[o] = v;
                Begin(v, new VillagerTask { Kind = TaskKind.TendStall, Entity = o, Target = part.Anchor }, "indo vender na barraca");
                return true;
            }
            return false;
        }

        void DoTendStall(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (!em.Exists(task.Entity) || !em.HasComponent<MechanicalPart>(task.Entity)) { StepOutOfStall(v, Entity.Null); Finish(v); return; }
            MechanicalPart stall = em.GetComponentData<MechanicalPart>(task.Entity);
            switch (task.Step)
            {
                case 0:
                    // To a way in: an open side, or a corner beside one.
                    Stalls.Entrances(em, ref _w, task.Entity, _goals);
                    if (_goals.Count == 0 || !StartWalk(v, _goals)) { Fail(v, task.Target, "sem entrada livre na barraca"); return; }
                    Next(v, ref task, 1);
                    return;
                case 1:
                {
                    // In, to the middle behind the counter, facing out over it.
                    VillagerBody body = em.GetComponentData<VillagerBody>(v);
                    body.Position = VillagerBody.Centre(Stalls.Middle(stall));
                    body.Heading = Stalls.CounterHeading(stall);
                    body.Working = true;
                    em.SetComponentData(v, body);
                    em.SetComponentData(v, new PathState());
                    SetStatus(v, "vendendo na barraca");
                    Next(v, ref task, 2, Stalls.LongestShift);
                    return;
                }
                case 2:
                {
                    // Selling while someone may still come to buy (and there is something to sell).
                    VillagerBody body = em.GetComponentData<VillagerBody>(v);
                    body.Heading = Stalls.CounterHeading(stall);
                    body.Working = true;
                    em.SetComponentData(v, body);
                    task.Timer -= _dt;
                    em.SetComponentData(v, task);
                    bool stay = task.Timer > 0f && Stalls.ShopperAround(em) && Stalls.HasGoods(em, task.Entity);
                    if (stay) return;
                    StepOutOfStall(v, task.Entity);
                    Finish(v);
                    return;
                }
            }
        }

        /// <summary>Out from behind a stall's counter, by its nearest way in.</summary>
        void StepOutOfStall(Entity v, Entity stall)
        {
            EntityManager em = EntityManager;
            VillagerBody body = em.GetComponentData<VillagerBody>(v);
            if (stall == Entity.Null && !Stalls.Inside(em, body.Feet, out stall)) return;
            if (stall == Entity.Null || !em.Exists(stall)) return;
            Stalls.Entrances(em, ref _w, stall, _goals);
            int3 to;
            if (_goals.Count > 0) to = _goals[0];
            else if (!Nav.TryRescue(ref _w, body.Feet, out to)) return;
            body.Position = VillagerBody.Centre(to);
            body.Working = false;
            em.SetComponentData(v, body);
            em.SetComponentData(v, new PathState());
        }

        /// <summary>Lookout posts nobody could get up to, until when (they are tried again then).</summary>
        readonly Dictionary<int3, double> _lookoutBlocked = new Dictionary<int3, double>();
        /// <summary>When each post's "cannot get there" was last told (once a day at most).</summary>
        readonly Dictionary<int3, double> _lookoutTold = new Dictionary<int3, double>();

        /// <summary>An archer goes up to the nearest free lookout post and keeps watch there.</summary>
        /// <summary>A raid or the alert: the crew of a siege engine go to it and stay while it lasts.</summary>
        bool TryManEngine(Entity v, in Villager villager)
        {
            if (!_raid && !_defense.Alert) return false;
            EntityManager em = EntityManager;
            Entity engine = SiegeEngines.EngineOf(em, villager.Id, out int seat);
            if (engine == Entity.Null || !MechanicsSystem.IsBuilt(em, engine)) return false;
            MechanicalPart part = em.GetComponentData<MechanicalPart>(engine);
            if (!EnginePost(engine, seat, out int3 post)) return false;
            Begin(v, new VillagerTask { Kind = TaskKind.Operate, Entity = engine, Target = post },
                part.Kind == PartKind.Catapult ? "indo à catapulta" : "indo à balista");
            return true;
        }

        /// <summary>With nothing else to do, an engine's crew practise at it (Index 1): a point of
        /// handling a minute, two with an engineer teaching. Practice stops short of expert.</summary>
        bool TryDrill(Entity v, in Villager villager)
        {
            EntityManager em = EntityManager;
            Entity engine = SiegeEngines.EngineOf(em, villager.Id, out int seat);
            if (engine == Entity.Null || !MechanicsSystem.IsBuilt(em, engine) || SiegeEngines.Handling(em, v) >= Training.Cap) return false;
            if (!EnginePost(engine, seat, out int3 post)) return false;
            Begin(v, new VillagerTask { Kind = TaskKind.Operate, Entity = engine, Target = post, Index = 1, Timer = Training.SecondsPerPoint }, "indo treinar na máquina");
            return true;
        }

        /// <summary>An idle engineer goes to an engine someone is at and teaches (Index 2).</summary>
        bool TryTeach(Entity v)
        {
            EntityManager em = EntityManager;
            using var q = Lookup.Of<EngineCrew, MechanicalPart>(em);
            using var engines = q.ToEntityArray(Allocator.Temp);
            int id = em.GetComponentData<Villager>(v).Id;
            foreach (Entity engine in engines)
            {
                MechanicalPart part = em.GetComponentData<MechanicalPart>(engine);
                EngineCrew crew = em.GetComponentData<EngineCrew>(engine);
                if (crew.Shooter == id || crew.Loader == id || !Ours(v, part.Anchor)) continue;
                if (!SiegeEngines.AtPost(em, part, crew.Shooter, out _) && !SiegeEngines.AtPost(em, part, crew.Loader, out _)) continue;
                if (!Nav.TryStandNear(ref _w, part.Anchor.xz + new int2(-1, -2), part.Anchor.y, 3, out int3 post) || Unreachable(post)) continue;
                Begin(v, new VillagerTask { Kind = TaskKind.Operate, Entity = engine, Target = post, Index = 2, Timer = Training.SecondsPerPoint }, "indo ensinar o manejo da máquina");
                return true;
            }
            return false;
        }

        bool EnginePost(Entity engine, int seat, out int3 post)
        {
            MechanicalPart part = EntityManager.GetComponentData<MechanicalPart>(engine);
            // Behind the engine, the loader beside the shooter.
            int3 around = part.Anchor + new int3(seat == 0 ? 0 : 2, 0, -1);
            return Nav.TryStandNear(ref _w, around.xz, part.Anchor.y, 3, out post) && !Unreachable(post);
        }

        void DoOperate(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            bool drill = task.Index == 1, teach = task.Index == 2;
            int seat = 0;
            if (!em.Exists(task.Entity) || (!drill && !teach && !_raid && !_defense.Alert)
                || (!teach && SiegeEngines.EngineOf(em, em.GetComponentData<Villager>(v).Id, out seat) != task.Entity))
            { Finish(v); return; }
            MechanicalPart part = em.GetComponentData<MechanicalPart>(task.Entity);
            if (task.Step == 0)
            {
                if (!em.GetComponentData<VillagerBody>(v).Feet.Equals(task.Target))
                {
                    _goals.Clear();
                    _goals.Add(task.Target);
                    if (!StartWalk(v, _goals)) { Fail(v, task.Target, "sem caminho até a máquina"); return; }
                }
                Next(v, ref task, 1, task.Timer);
                return;
            }
            if (!em.GetComponentData<VillagerBody>(v).Feet.Equals(task.Target)) { Next(v, ref task, 0, task.Timer); return; }
            Face(v, part.Anchor + new int3(1, 0, 1));
            bool catapult = part.Kind == PartKind.Catapult;
            if (teach)
            {
                SetStatus(v, "ensinando o manejo da máquina");
                task.Timer -= _dt;
                em.SetComponentData(v, task);
                if (task.Timer <= 0f || (!SiegeEngines.AtPost(em, part, SiegeEngines.CrewOf(em, task.Entity).Shooter, out _)
                    && !SiegeEngines.AtPost(em, part, SiegeEngines.CrewOf(em, task.Entity).Loader, out _))) Finish(v);
                return;
            }
            if (drill && !_raid && !_defense.Alert)
            {
                SetStatus(v, catapult ? "treinando na catapulta" : "treinando na balista");
                task.Timer -= _dt * (SiegeEngines.Taught(em, part) ? 2f : 1f);
                em.SetComponentData(v, task);
                if (task.Timer > 0f) return;
                if (SiegeEngines.Handling(em, v) < Training.Cap) SiegeEngines.Practise(em, v, 1);
                Finish(v); // one point at a time, so real work comes first again
                return;
            }
            SetStatus(v, catapult ? (seat == 1 ? "carregando a catapulta" : "na catapulta") : "na balista");
        }

        bool TryLookout(Entity v)
        {
            EntityManager em = EntityManager;
            if (!em.HasBuffer<LookoutPost>(_colony)) return false;
            DynamicBuffer<LookoutPost> posts = em.GetBuffer<LookoutPost>(_colony);
            float3 at = em.GetComponentData<VillagerBody>(v).Position;
            int3 best = default;
            float bestD = float.MaxValue;
            for (int i = 0; i < posts.Length; i++)
            {
                int3 cell = posts[i].Cell;
                if (IsReserved(cell, v) || !Ours(v, cell)) continue;
                if (_lookoutBlocked.TryGetValue(cell, out double until) && until > _now) continue;
                float d = math.distancesq(at, cell);
                if (d < bestD) { bestD = d; best = cell; }
            }
            if (bestD == float.MaxValue) return false;
            Reserve(best, v);
            Begin(v, new VillagerTask { Kind = TaskKind.Lookout, Target = best }, "subindo ao posto de vigia");
            return true;
        }

        void DoLookout(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (!Lookouts.IsPost(em, task.Target)) { Finish(v); return; } // the post was taken away
            int3 post = task.Target;
            switch (task.Step)
            {
                case 0:
                {
                    if (em.GetComponentData<VillagerBody>(v).Feet.Equals(post)) { Next(v, ref task, 1); return; }
                    _goals.Clear();
                    _goals.Add(post);
                    if (!Nav.IsWalkable(ref _w, post) || !StartWalk(v, _goals))
                    {
                        // Nobody climbs a wall: without a way up (a ladder, stairs) they cannot get there.
                        SetStatus(v, "não consigo chegar ao posto de vigia");
                        if (!_lookoutTold.TryGetValue(post, out double told) || _now - told >= WorldTime.DayLength)
                        {
                            _lookoutTold[post] = _now;
                            ColonyLog.Post(em, $"{em.GetComponentData<Villager>(v).Name} não consegue chegar ao posto de vigia: falta uma escada ou um caminho até lá em cima.",
                                MessageKind.Work, null, v);
                        }
                        _lookoutBlocked[post] = _now + WorldTime.DayLength / 8.0;
                        Finish(v, failed: true);
                        return;
                    }
                    Next(v, ref task, 1);
                    return;
                }
                case 1:
                    // The walk ends at the post, or short of it (something in the way): try again.
                    if (!em.GetComponentData<VillagerBody>(v).Feet.Equals(post)) { Next(v, ref task, 0); return; }
                    _lookoutBlocked.Remove(post);
                    SetStatus(v, "de vigia no alto");
                    Next(v, ref task, 2, Lookouts.WatchSeconds);
                    return;
                case 2:
                {
                    // Keeping watch, looking out over the land, away from the village.
                    VillagerBody body = em.GetComponentData<VillagerBody>(v);
                    float3 away = (float3)post - (float3)Defense.RallyPoint(em);
                    if (math.lengthsq(away.xz) > 0.01f) body.Heading = math.atan2(away.x, away.z);
                    body.Working = false;
                    em.SetComponentData(v, body);
                    if (_raid) return; // through a raid they stay up there and shoot from the height
                    task.Timer -= _dt;
                    em.SetComponentData(v, task);
                    if (task.Timer <= 0f) Finish(v); // a break: eat, sleep, then back up
                    return;
                }
            }
        }

        /// <summary>Segundos da vila que quem procura obra espera quando o chão dali acabou de mudar.</summary>
        const float SettlingWait = 0.2f;
        /// <summary>Quantos caminhos uma pessoa procura de verdade numa obra, por vez.</summary>
        const int SiteSearches = 3;
        /// <summary>Quanto leva pôr um bloco.</summary>
        const float LayingSeconds = 1.2f;
        /// <summary>Quantos blocos possíveis da obra a pessoa olha de cada vez.</summary>
        const int OpenPage = 8;

        bool SomeoneUpOn(Entity site)
        {
            if (!_construction.BoxOf(site, out int3 lo, out int3 hi)) return false;
            foreach (int3 f in _feet)
                if (f.y > lo.y + 3 && f.x >= lo.x - 2 && f.x <= hi.x + 2 && f.z >= lo.z - 2 && f.z <= hi.z + 2)
                    return true;
            return false;
        }

        bool TrySites(Entity v, bool mining, bool urgentOnly = false)
        {
            if (_construction == null) return false;
            EntityManager em = EntityManager;
            using NativeArray<Entity> sites = (urgentOnly ? _urgentSites : _sites).ToEntityArray(Allocator.Temp);
            foreach (Entity site in sites)
            {
                ConstructionSite s = em.GetComponentData<ConstructionSite>(site);
                if (s.Status == SiteStatus.Complete || s.Draft || s.Paused || s.Builders > 0 || s.Mining != mining) continue;
                if (!OurSite(v, site)) continue; // another settlement's work (BASE-3)

                if (!SomeoneUpOn(site) && _construction.FindTakeDown(site, out ConstructionSystem.SiteWork down) && Reserve(down.TowerBase, v))
                {
                    Begin(v, new VillagerTask { Kind = TaskKind.TakeDown, Entity = site, Target = down.TowerBase }, "desmontando andaime");
                    return true;
                }

                if (mining)
                {
                    if (TryDig(v, site)) return true;
                    continue;
                }
                if (KnownOutOfReach(v, site)) continue; // outra pessoa daqui já viu que não se chega, e nada mudou

                if (TryOpenBlocks(v, site, out SiteTry seen)) return true;
                if (!seen.Any && !seen.AnyStuck)
                {
                    if (_construction.TreeInTheWay.y != int.MinValue) _construction.ReportBlocked(site, BlockReason.TreeInTheWay, _construction.TreeInTheWay);
                    continue;
                }
                int3 stuck = seen.AnyStuck ? em.GetBuffer<BuildTask>(site, true)[seen.StuckTask].Voxel : default;
                if (seen.AnyStuck && ScaffoldWorthATry(v, site, stuck))
                {
                    if (PlanReachableScaffold(v, site, stuck, out ConstructionSystem.SiteWork scaffold))
                    {
                        if (BeginScaffold(v, site, scaffold, stuck)) return true;
                        continue;
                    }
                    RememberNoScaffold(v, site, stuck);
                    if (!seen.NoMaterial) MarkOutOfReach(v, site, stuck);
                }
                // O motivo aparece na obra. Ela só se fecha para os dali quando um andaime foi procurado agora e não deu.
                if (seen.NoMaterial) _construction.ReportBlocked(site, BlockReason.NoMaterial, seen.Missing);
                else if (seen.AnyStuck) _construction.ReportBlocked(site, BlockReason.Unreachable, stuck);
            }
            return false;
        }

        /// <summary>O que uma pessoa viu numa obra em que não achou bloco para pôr.</summary>
        struct SiteTry
        {
            /// <summary>Havia bloco possível, com a mão livre?</summary>
            public bool Any;
            public bool NoMaterial;
            public int3 Missing;
            /// <summary>A primeira tarefa da obra a que não se chega, mais um (0: nenhuma).</summary>
            int _stuck;

            public bool AnyStuck => _stuck > 0;
            public int StuckTask => _stuck - 1;
            public void Stands(int task)
            {
                Any = true;
                if (_stuck == 0 || task < _stuck - 1) _stuck = task + 1;
            }
        }

        /// <summary>Começa o primeiro bloco da obra a que esta pessoa chega. Verdadeiro também quando ela deve parar por
        /// aqui neste quadro: o chão acabou de mudar, ou já se procurou caminho demais.</summary>
        bool TryOpenBlocks(Entity v, Entity site, out SiteTry seen)
        {
            EntityManager em = EntityManager;
            DynamicBuffer<BuildTask> tasks = em.GetBuffer<BuildTask>(site);
            seen = default;
            ApartBlocks apart = ApartFrom(v, site);
            foreach (int index in apart.Tasks) seen.Stands(index);
            int tried = 0;
            for (int page = 0; page >= 0;)
            {
                _construction.Candidates(site, (index, voxel) => apart.Tasks.Contains(index) || IsReserved(voxel, v) || _occupied.Contains(voxel),
                    _candidates, OpenPage, ref page);
                seen.Any |= _candidates.Count > 0;
                foreach (var (index, spots) in _candidates)
                {
                    BuildTask t = tasks[index];
                    bool costs = Colony.CostOf(t.Block, out Item cost) && t.Block != BlockIds.Air;
                    // Blocks already paid for (a log lays four) need nothing fetched.
                    BuildCredit paid = costs ? BuildCredit.Of(em, _places.Of(t.Voxel)) : default;
                    bool needs = costs && paid.Get(cost) <= 0;
                    bool missing = false;
                    if (costs && Colony.AlsoCosts(t.Block, out Item also) && paid.Get(also) <= 0)
                    {
                        // H4-4: o passadiço leva dois materiais: sem um deles, nem se começa; traz-se um de cada vez.
                        missing = !Available(v, also, 1);
                        if (!needs) { cost = also; needs = true; }
                    }
                    if (missing || (needs && !Available(v, cost, 1)))
                    {
                        if (!seen.NoMaterial) { seen.NoMaterial = true; seen.Missing = t.Voxel; }
                        continue;
                    }
                    bool searched = false, wait = false, otherIsland = false;
                    if (Unreachable(t.Voxel) || !WayToWork(v, spots, out searched, out wait, out otherIsland))
                    {
                        if (wait) { _think[v] = SettlingWait; return true; }
                        if (otherIsland) apart.Tasks.Add(index);
                        seen.Stands(index);
                        if (!searched) continue; // o que já se sabia não gasta a vez dos outros blocos
                        if (Nav.Expansions > PathBudget)
                        {
                            // O quadro já procurou o bastante: esta pessoa segue daqui no próximo. O que falhou fica
                            // lembrado, então cada vez sobra menos a procurar.
                            _think[v] = 0f;
                            return true;
                        }
                        if (++tried == SiteSearches) return false;
                        continue;
                    }
                    if (!Reserve(t.Voxel, v)) continue;
                    // Sem nada a buscar, já sai pelo caminho que acabou de achar.
                    if (!needs) TakePath(v);
                    Begin(v, new VillagerTask
                    {
                        Kind = TaskKind.Build,
                        Entity = site,
                        Index = index,
                        Target = t.Voxel,
                        Block = t.Block,
                        Item = needs ? cost : default,
                        Count = needs ? 1 : 0,
                        Step = needs ? (byte)0 : (byte)3,
                        Timer = needs ? 0f : LayingSeconds,
                    }, "construindo");
                    return true;
                }
            }
            int aloft = _construction.Aloft(site);
            if (aloft >= 0) seen.Stands(aloft);
            return false;
        }

        /// <summary>Is a site (a building or a dig) in the villager's settlement? By its first block.</summary>
        bool OurSite(Entity v, Entity site)
        {
            if (_places.Single) return true;
            DynamicBuffer<BuildTask> tasks = EntityManager.GetBuffer<BuildTask>(site, true);
            return tasks.Length == 0 || Ours(v, tasks[0].Voxel);
        }

        bool BeginScaffold(Entity v, Entity site, in ConstructionSystem.SiteWork scaffold, int3 stuck)
        {
            bool newTower = scaffold.TowerIndex < 0;
            if (!CanGetTo(v, scaffold.TowerBase))
            {
                _construction.RejectScaffoldBase(scaffold.TowerBase); // nenhuma tora sai do estoque para um pé que não se alcança
                return false;
            }
            if (newTower && !Available(v, Item.Log, 1))
            {
                _construction.ReportBlocked(site, BlockReason.NoScaffoldMaterial, stuck);
                return false;
            }
            if (!Reserve(scaffold.TowerBase, v)) return false;
            Begin(v, new VillagerTask
            {
                Kind = TaskKind.Scaffold,
                Entity = site,
                Target = scaffold.TowerBase,
                Count = scaffold.TowerTop,
                Index = scaffold.TowerIndex,
                Item = Item.Log,
                Step = newTower ? (byte)0 : (byte)2,
            }, "montando andaime");
            return true;
        }

        const int DigPathTries = 8;
        const double DigRetrySeconds = 2.0;
        readonly Dictionary<Entity, double> _digRetry = new Dictionary<Entity, double>();
        readonly List<int3> _digSpots = new List<int3>(), _digStuck = new List<int3>();

        /// <summary>Dig the highest block of a site that can be walked to; with none, put up
        /// scaffolding to the highest one out of reach.</summary>
        bool TryDig(Entity v, Entity site)
        {
            if (_digRetry.TryGetValue(site, out double until) && _now < until) return false;
            int3 feet = EntityManager.GetComponentData<VillagerBody>(v).Feet;
            DynamicBuffer<BuildTask> tasks = EntityManager.GetBuffer<BuildTask>(site);
            _digStuck.Clear();
            int paths = 0;
            // Blocks closed in on every side wait for their neighbours, unless there is nothing else.
            for (int pass = 0; pass < 2; pass++)
            {
                int next = 0;
                bool any = false;
                while (paths < DigPathTries && _construction.DigLayer(site, voxel => IsReserved(voxel, v) || _occupied.Contains(voxel), pass == 1, ref next, _candidates, _digStuck, 8))
                {
                    any = true;
                    _digSpots.Clear();
                    foreach (var (index, spots) in _candidates)
                        if (!Unreachable(tasks[index].Voxel)) _digSpots.AddRange(spots);
                    if (_digSpots.Count > 0) paths++;
                    if (_digSpots.Count == 0 || !Nav.FindPath(ref _w, feet, _digSpots, _path))
                    {
                        _digStuck.Add(tasks[_candidates[0].Index].Voxel);
                        continue;
                    }
                    int3 end = _path.Count > 0 ? _path[_path.Count - 1] : feet;
                    foreach (var (index, spots) in _candidates)
                    {
                        int3 voxel = tasks[index].Voxel;
                        // H4-1: cristal só com picareta de ferro; o bloco diz o motivo.
                        if (CaveRules.NeedsIronPickaxe(_construction.CurrentBlock(voxel)) && !HasIronPickaxe(v))
                        {
                            _construction.ReportBlocked(site, BlockReason.NeedsIronPickaxe, voxel);
                            continue;
                        }
                        if (Unreachable(voxel) || !spots.Contains(end) || !Reserve(voxel, v)) continue;
                        Begin(v, new VillagerTask { Kind = TaskKind.Mine, Entity = site, Index = index, Target = voxel, Block = BlockIds.Air, Step = 2 }, "escavando");
                        return true;
                    }
                }
                if (any || _digStuck.Count > 0) break;
            }
            if (_digStuck.Count == 0) return false;

            foreach (int3 stuck in _digStuck)
                if (_construction.PlanScaffoldFor(site, stuck, out ConstructionSystem.SiteWork reach)
                    && BeginScaffold(v, site, reach, stuck)) return true;
            foreach (int3 stuck in _digStuck)
            {
                _digSpots.Clear();
                _construction.StandSpots(site, stuck, _digSpots);
                bool planned = _construction.PlanAccessScaffold(site, _digSpots, out ConstructionSystem.SiteWork access);
                if (planned && BeginScaffold(v, site, access, stuck)) return true;
            }
            _digRetry[site] = _now + DigRetrySeconds;
            _construction.ReportBlocked(site, BlockReason.Unreachable, _digStuck[0]);
            return false;
        }

        /// <summary>Gasta do que já foi entregue o que um bloco leva; falso (e nada gasto) se falta algum material.</summary>
        static bool Lay(ref BuildCredit credit, ushort block)
        {
            if (Colony.AlsoCosts(block, out Item also) && credit.Get(also) <= 0) return false;
            if (!Colony.CostOf(block, out Item cost) || !credit.TryUse(cost)) return false;
            if (also != default) credit.TryUse(also);
            return true;
        }

        void DoBuild(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (!em.Exists(task.Entity) || em.GetComponentData<ConstructionSite>(task.Entity).Paused) { Finish(v); return; }
            DynamicBuffer<BuildTask> tasks = em.GetBuffer<BuildTask>(task.Entity);
            if (task.Index >= tasks.Length || tasks[task.Index].Done) { Finish(v); return; }
            if (task.Step <= 1)
            {
                if (task.Count > 0 && !Fetch(v, ref task, task.Item, 1)) return;
                Next(v, ref task, 2);
                return;
            }
            if (task.Step == 2)
            {
                var spots = new List<int3>();
                _construction.StandSpots(task.Entity, task.Target, spots);
                if (spots.Count == 0 || !StartWalk(v, spots))
                {
                    Fail(v, task.Target, "não alcança a obra");
                    return;
                }
                float seconds = task.Kind == TaskKind.Mine ? 2.5f : LayingSeconds;
                // H4-1: a porta da ruína e o ninho levam o tempo deles a picareta.
                if (task.Kind == TaskKind.Mine && CaveRules.MineSeconds(_construction.CurrentBlock(task.Target)) > 0f)
                    seconds = CaveRules.MineSeconds(_construction.CurrentBlock(task.Target));
                Next(v, ref task, 3, seconds);
                return;
            }
            int3 delta = task.Target - em.GetComponentData<VillagerBody>(v).Feet;
            if (math.cmax(math.abs(delta.xz)) > CharacterScale.ReachRadius || delta.y < -1 || delta.y > CharacterScale.Reach)
            {
                Next(v, ref task, 2);
                return;
            }
            if (!Work(v, ref task, task.Target)) return;
            // Never lay a block on someone: wait for them to step out (they always do, sooner or
            // later; past a while it goes down anyway and they are pulled out at once).
            if (task.Kind == TaskKind.Build && Someone(task.Target)
                && _w.IsSolidBlock(em.GetBuffer<BuildTask>(task.Entity)[task.Index].Block))
            {
                _waitedFor.TryGetValue(v, out int waited);
                if (waited < 20)
                {
                    _waitedFor[v] = waited + 1;
                    Next(v, ref task, 3, 0.5f);
                    SetStatus(v, "esperando alguém sair da frente");
                    return;
                }
                _unburyAll = 3;
            }
            _waitedFor.Remove(v);
            ushort before = _construction.CurrentBlock(task.Target);
            if (task.Kind == TaskKind.Build && task.Count > 0)
            {
                Carrying c = Carried(v);
                if (c.Item != task.Item || c.Count <= 0) { Next(v, ref task, 0); return; }
                SetCarried(v, c.Item, c.Count - 1);
                BuildCredit credit = BuildCredit.Of(em, _places.Of(task.Target));
                credit.Deliver(task.Item, Colony.BlocksPerUnit(task.Block));
                bool laid = Lay(ref credit, task.Block);
                BuildCredit.Save(em, credit, _places.Of(task.Target));
                if (!laid) { Finish(v); return; } // o outro material ainda não veio: fica ali, entregue
            }
            else if (task.Kind == TaskKind.Build && task.Block != BlockIds.Air && Colony.CostOf(task.Block, out _))
            {
                // Consume only when placing. A paused or cancelled trip costs nothing.
                BuildCredit credit = BuildCredit.Of(em, _places.Of(task.Target));
                if (!Lay(ref credit, task.Block)) { Finish(v); return; }
                BuildCredit.Save(em, credit, _places.Of(task.Target));
            }
            _construction.CompletePlace(task.Entity, task.Index);
            if (task.Kind == TaskKind.Build) Deeds.Add(em, v, DeedKind.Built);
            // Taking something built down returns its material at the construction rate.
            if (task.Kind == TaskKind.Build && em.GetComponentData<ConstructionSite>(task.Entity).Refund && Colony.CostOf(before, out Item back))
            {
                BuildCredit returned = BuildCredit.Of(em, _places.Of(task.Target));
                if (returned.GiveBack(back)) StockpileOps.Drop(em, back, 1, em.GetComponentData<VillagerBody>(v).Feet, FlowCause.Moved);
                BuildCredit.Save(em, returned, _places.Of(task.Target));
            }
            if (task.Kind == TaskKind.Mine)
            {
                Item? drop = DropFor(before);
                int count = 1;
                if (drop.HasValue && Scarce(before))
                {
                    BuildCredit dug = BuildCredit.Of(em, _places.Of(task.Target));
                    if (!dug.Recover(drop.Value, BlocksPerDrop(before))) count = 0;
                    BuildCredit.Save(em, dug, _places.Of(task.Target));
                }
                if (drop.HasValue && count > 0) StockpileOps.Drop(em, drop.Value, count, em.GetComponentData<VillagerBody>(v).Feet);
                LakeIce.NoteCut(em, ref _w, task.Target, before); // H4-3: o gelo de lago se refaz no inverno
                if (before == BlockIds.IgneousCrystal) Dragon.CrystalMined(em); // H4-6: Ira +10
                if (before == BlockIds.Sulfur) VolcanoLife.SulfurTaken(em, task.Target, _now); // H4-6: renasce em 6 dias
                if (before == BlockIds.SkyIron) Meteors.OreMined(em, task.Target); // H4-7: o que resta na cratera
                Deeds.Add(em, v, DeedKind.Mined);
                GainExperience(v);
            }
            Finish(v);
        }

        bool HasIronPickaxe(Entity v) =>
            EntityManager.HasComponent<ToolGrade>(v) && EntityManager.GetComponentData<ToolGrade>(v).HardPick;

        public static int BlocksPerDrop(ushort block) => block switch
        {
            BlockIds.Stone or BlockIds.StoneDark or BlockIds.Sandstone or BlockIds.SandstoneDark or BlockIds.Dripstone => BuildCredit.RockPerStone,
            BlockIds.Log => BuildCredit.TrunkPerLog,
            BlockIds.LooseStone => BuildCredit.LoosePerStone,
            BlockIds.Clay => 1,
            BlockIds.Crystal => 1,
            BlockIds.Ice or BlockIds.GlacialCrystal => 1, // H4-3: um bloco, um item
            // H4-6: basalto como rocha; obsidiana, cristal ígneo e enxofre um a um; ferro negro como minério; cinza por bloco.
            BlockIds.Basalt or BlockIds.Crust => BuildCredit.RockPerStone,
            BlockIds.Obsidian or BlockIds.IgneousCrystal or BlockIds.Sulfur or BlockIds.Ash => 1,
            BlockIds.Peat => 1, // H4-4: um bloco de turfa, uma turfa
            BlockIds.SkyIron => 1, // H4-7: um bloco, um minério de ferro-do-céu
            BlockIds.BlackIron => 4,
            _ => BlockIds.IsOre(block) ? 4 : BuildCredit.BlocksPerResource,
        };

        public static bool Scarce(ushort block) => BlocksPerDrop(block) > 1;

        /// <summary>What digging out a block gives: ore its ore, each rock its own stone, wood logs.</summary>
        public static Item? DropFor(ushort block) => BlockIds.IsOre(block) ? ItemCatalog.OreOf(block) : block switch
        {
            BlockIds.Stone or BlockIds.StoneBrick or BlockIds.Road or BlockIds.Dripstone or BlockIds.LooseStone => Item.Stone,
            BlockIds.StoneDark or BlockIds.StoneBrickDark => Item.DarkStone,
            BlockIds.Sandstone or BlockIds.SandstoneDark or BlockIds.SandstoneBrick => Item.Sandstone,
            BlockIds.Clay or BlockIds.Plaster => Item.Clay,
            BlockIds.Thatch => Item.Grain,
            BlockIds.ClayBrick => Item.ClayBrick,
            // H4-1: um bloco de cristal dá um cristal; o tijolo antigo, pedra escura.
            BlockIds.Crystal => Item.Crystal,
            BlockIds.MossyBrick => Item.DarkStone,
            BlockIds.Ice => Item.Ice,
            BlockIds.GlacialCrystal => Item.GlacialCrystal,
            // H4-6.
            BlockIds.Basalt or BlockIds.Crust => Item.Stone,
            BlockIds.Obsidian => Item.Obsidian,
            BlockIds.BlackIron => Item.BlackIronOre,
            BlockIds.IgneousCrystal => Item.IgneousCrystal,
            BlockIds.Sulfur => Item.Sulfur,
            BlockIds.Ash => Item.Ash,
            BlockIds.Log or BlockIds.Planks or BlockIds.RoofTiles or BlockIds.DarkWood => Item.Log,
            BlockIds.AncientPlanks => Item.AncientLog, // H4-5: o bloco construído volta a ser tora ancestral
            BlockIds.RuneStone => Item.Stone,
            // H4-4: a turfa; a madeira do salgueiro, tora; o passadiço desfeito, tora.
            BlockIds.Peat => Item.Peat,
            BlockIds.WillowWood or BlockIds.Boardwalk => Item.Log,
            BlockIds.SkyIron => Item.SkyIronOre, // H4-7
            _ => null,
        };

        readonly Dictionary<Entity, int> _waitedFor = new Dictionary<Entity, int>();

        /// <summary>Is a villager's body in this voxel (as they stood at the start of the frame)?</summary>
        bool Someone(int3 voxel) => _occupied.Contains(voxel);

        void DoScaffold(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (!em.Exists(task.Entity) || em.GetComponentData<ConstructionSite>(task.Entity).Paused) { Finish(v); return; }
            bool newTower = task.Index < 0;
            if (task.Step <= 1)
            {
                if (newTower && !Fetch(v, ref task, Item.Log, 1)) return;
                Next(v, ref task, 2);
                return;
            }
            if (task.Step == 2)
            {
                if (!WalkToWork(v, task.Target))
                {
                    _construction.RejectScaffoldBase(task.Target);
                    Fail(v, task.Target, "sem lugar para o andaime");
                    return;
                }
                Next(v, ref task, 3, 3f);
                return;
            }
            if (!Work(v, ref task, task.Target)) return;
            if (newTower)
            {
                Carrying c = Carried(v);
                if (c.Item != Item.Log || c.Count <= 0) { Next(v, ref task, 0); return; }
                SetCarried(v, c.Item, c.Count - 1);
            }
            _construction.CompleteScaffold(task.Entity, new ConstructionSystem.SiteWork
            {
                Kind = ConstructionSystem.WorkKind.Scaffold,
                TowerBase = task.Target,
                TowerTop = task.Count,
                TowerIndex = task.Index,
            });
            Finish(v);
        }

        void DoTakeDown(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (!em.Exists(task.Entity)) { Finish(v); return; }
            if (task.Step == 0)
            {
                if (!WalkToWork(v, task.Target)) { Fail(v, task.Target, "não alcança o andaime"); return; }
                Next(v, ref task, 1, 3f);
                return;
            }
            if (!Work(v, ref task, task.Target)) return;
            DynamicBuffer<ScaffoldTower> towers = em.GetBuffer<ScaffoldTower>(task.Entity);
            for (int i = 0; i < towers.Length; i++)
            {
                if (!towers[i].Base.Equals(task.Target)) continue;
                _construction.CompleteTakeDown(task.Entity, i);
                Carrying c = Carried(v);
                if (c.Count > 0 && c.Item != Item.Log)
                    StockpileOps.Drop(em, c.Item, c.Count, em.GetComponentData<VillagerBody>(v).Feet, c.From);
                SetCarried(v, Item.Log, (c.Item == Item.Log ? c.Count : 0) + 1);
                break;
            }
            Finish(v);
        }

        // ------------------------------------------------------------------ trees and bushes

        double _nextAutoMark;

        /// <summary>Marked trees first; with none marked and wood running low, the woodcutter picks
        /// the nearest trees itself.</summary>
        bool TryChop(Entity v)
        {
            if (TryHarvestOrder(v, HarvestKind.Tree)) return true;
            if (_now < _nextAutoMark || StockOf(HomeOf(v)).Get(Item.Log) >= 2) return false;
            _nextAutoMark = _now + 15.0;
            int marked = ColonySetup.MarkNearbyTrees(EntityManager, EntityManager.GetComponentData<VillagerBody>(v).Feet, 1, logs: 3);
            if (marked > 0) ColonyLog.Post(EntityManager, $"{EntityManager.GetComponentData<Villager>(v).Name} foi buscar mais madeira.", MessageKind.Work, null, v);
            return marked > 0 && TryHarvestOrder(v, HarvestKind.Tree);
        }

        double _nextAutoForage;

        /// <summary>Marked bushes and fruit trees; with none marked and food running low, villagers
        /// pick the nearest ones.</summary>
        bool TryForage(Entity v)
        {
            if (TryHarvestOrder(v, HarvestKind.Bush) || TryHarvestOrder(v, HarvestKind.Fruit)) return true;
            int food = StockOf(HomeOf(v)).Food;
            if (_now < _nextAutoForage || food >= _villagers.CalculateEntityCount()) return false;
            _nextAutoForage = _now + 20.0;
            int3 feet = EntityManager.GetComponentData<VillagerBody>(v).Feet;
            int marked = ColonySetup.MarkNearbyBushes(EntityManager, feet, 1);
            if (marked == 0) marked = ColonySetup.MarkNearbyFruitTrees(EntityManager, feet, 1);
            if (marked > 0) ColonyLog.Post(EntityManager, "A comida está acabando: os aldeões foram colher frutas.", MessageKind.Danger, feet);
            return marked > 0 && (TryHarvestOrder(v, HarvestKind.Bush) || TryHarvestOrder(v, HarvestKind.Fruit));
        }

        /// <summary>The herbalist (healer) keeps the stock in herbs: with few left, they go and
        /// pick the berry bushes nearest, where herbs grow, and find three times as many.</summary>
        bool TryGatherHerbs(Entity v)
        {
            if (StockOf(HomeOf(v)).Get(Item.Herbs) >= HerbsWanted || CoolingDown(v, TaskKind.Forage)) return false;
            if (TryHarvestOrder(v, HarvestKind.Bush)) return true;
            // The herbalist's own ground first, if the player drew one; else round where they stand.
            int marked = 0;
            if (EntityManager.HasComponent<HerbArea>(_colony))
            {
                HerbArea area = EntityManager.GetComponentData<HerbArea>(_colony);
                marked = ColonySetup.MarkBushesIn(EntityManager, area.Min, area.Max, 2);
            }
            if (marked == 0) marked = ColonySetup.MarkNearbyBushes(EntityManager, EntityManager.GetComponentData<VillagerBody>(v).Feet, 2);
            if (marked > 0 && TryHarvestOrder(v, HarvestKind.Bush)) return true;
            _needCooldown[(v, TaskKind.Forage)] = _now + 60.0;
            return false;
        }

        /// <summary>The herbalist stops gathering once the stock has this many herbs.</summary>
        public const int HerbsWanted = 8;

        bool TryHarvestOrder(Entity v, HarvestKind kind)
        {
            EntityManager em = EntityManager;
            DynamicBuffer<HarvestOrder> orders = em.GetBuffer<HarvestOrder>(_colony);
            float3 at = em.GetComponentData<VillagerBody>(v).Position;
            int best = -1;
            float bestDistance = float.MaxValue;
            for (int i = orders.Length - 1; i >= 0; i--)
            {
                HarvestOrder o = orders[i];
                if (o.Kind != kind) continue;
                ushort block = _w.Block(o.Voxel);
                bool present = kind == HarvestKind.Bush ? block == BlockIds.BerryBush || block == BlockIds.Mushroom || block == BlockIds.GlowMushroom || block == BlockIds.Snowflower
                    : block == BlockIds.Log || (kind == HarvestKind.Tree && block == BlockIds.AncientWood); // H4-5: a árvore ancestral
                float d = math.distancesq(at, o.Voxel) - (o.Urgent ? 1e7f : 0f);
                if (present && kind == HarvestKind.Fruit)
                {
                    // Contar as frutas é caro: só da árvore que ainda pode ser a escolhida.
                    if (d >= bestDistance || IsReserved(o.Voxel, v)) continue;
                    present = HasRipeFruit(o.Voxel);
                }
                if (!present && _w.IsLoaded(o.Voxel))
                {
                    orders.RemoveAt(i);
                    if (best > i) best--;
                    continue;
                }
                if (IsReserved(o.Voxel, v) || Unreachable(o.Voxel) || !Ours(v, o.Voxel)) continue;
                if (d < bestDistance) { bestDistance = d; best = i; }
            }
            if (best < 0) return false;
            HarvestOrder chosen = orders[best];
            if (!Reserve(chosen.Voxel, v)) return false;
            Begin(v, new VillagerTask
            {
                Kind = kind == HarvestKind.Tree ? TaskKind.Chop : TaskKind.Forage,
                Target = chosen.Voxel,
            }, kind == HarvestKind.Tree ? "cortando árvore" : kind == HarvestKind.Fruit ? "colhendo frutas" : "colhendo frutinhas");
            return true;
        }

        void DoHarvest(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (task.Step == 0)
            {
                if (!WalkToWork(v, task.Target)) { Fail(v, task.Target, "sem caminho até a árvore"); return; }
                // H4-5: a árvore ancestral leva 10 vezes o tempo de uma comum.
                bool ancient = task.Kind == TaskKind.Chop && _w.Block(task.Target) == BlockIds.AncientWood;
                Next(v, ref task, 1, task.Kind == TaskKind.Chop ? 6f * (ancient ? ForestRules.FellTimes : 1f) : 2f);
                return;
            }
            if (!Work(v, ref task, task.Target)) return;
            DynamicBuffer<VoxelEditRequest> edits = em.GetBuffer<VoxelEditRequest>(SystemAPI.GetSingletonEntity<VoxelWorldState>());
            int3 feet = em.GetComponentData<VillagerBody>(v).Feet;
            if (task.Kind == TaskKind.Forage)
            {
                Deeds.Add(em, v, DeedKind.Foraged);
                if (_w.Block(task.Target) == BlockIds.BerryBush)
                {
                    edits.Add(new VoxelEditRequest { Voxel = task.Target, Block = BlockIds.Air });
                    StockpileOps.Drop(em, Item.Berries, 1, feet);
                    // Herbs grow among the berries; the herbalist knows where to look.
                    bool herbalist = em.GetComponentData<Villager>(v).Profession == Profession.Healer;
                    StockpileOps.Drop(em, Item.Herbs, herbalist ? 3 : 1, feet);
                    if (herbalist) GainExperience(v);
                }
                else if (_w.Block(task.Target) == BlockIds.Mushroom)
                {
                    edits.Add(new VoxelEditRequest { Voxel = task.Target, Block = BlockIds.Air });
                    StockpileOps.Drop(em, Item.Mushroom, 1, feet);
                }
                else if (_w.Block(task.Target) == BlockIds.Snowflower)
                {
                    // H4-3: a flor-da-neve, ingrediente do elixir de calor.
                    edits.Add(new VoxelEditRequest { Voxel = task.Target, Block = BlockIds.Air });
                    StockpileOps.Drop(em, Item.Snowflower, 1, feet);
                }
                else if (_w.Block(task.Target) == BlockIds.GlowMushroom)
                {
                    // H4-1: colhido como o comum; não é comida, é ingrediente.
                    edits.Add(new VoxelEditRequest { Voxel = task.Target, Block = BlockIds.Air });
                    StockpileOps.Drop(em, Item.GlowMushroom, 1, feet);
                }
                else if (_w.Block(task.Target) == BlockIds.Log)
                {
                    int picked = PickFruit(task.Target, edits, out Item fruit);
                    if (picked > 0) StockpileOps.Drop(em, fruit, picked, feet);
                }
            }
            else if (_w.Block(task.Target) == BlockIds.AncientWood)
            {
                // H4-5: árvore ancestral (ou a muda ancestral crescida): toras ancestrais e Favor.
                int ancientLogs = FellAncient(task.Target, edits);
                if (ancientLogs > 0) StockpileOps.Drop(em, Item.AncientLog, ancientLogs, feet);
                Deeds.Add(em, v, DeedKind.Felled);
                GainExperience(v);
            }
            else
            {
                int logs = Fell(task.Target, edits);
                StockpileOps.Drop(em, Item.Log, math.max(1, logs), feet);
                // H4-5: dentro da floresta ancestral, −2, e o toco vira muda sozinho em 2 dias.
                if (AncientForests.Exists(em) && AncientForests.Inside(em, task.Target))
                {
                    AncientForests.FelledCommon(em, task.Target);
                    DynamicBuffer<ForestStump> stumps = em.HasBuffer<ForestStump>(_colony) ? em.GetBuffer<ForestStump>(_colony) : em.AddBuffer<ForestStump>(_colony);
                    stumps.Add(new ForestStump { Foot = task.Target, At = _now + ForestRules.StumpDays * WorldTime.DayLength });
                    edits = em.GetBuffer<VoxelEditRequest>(SystemAPI.GetSingletonEntity<VoxelWorldState>());
                }
                // Now and then a felled tree leaves a sapling to plant again.
                if ((math.hash(task.Target) & 0xFFFF) < Saplings.SaplingChance * 0x10000)
                    StockpileOps.Drop(em, Item.Sapling, 1, feet);
                Deeds.Add(em, v, DeedKind.Felled);
                GainExperience(v);
            }
            RemoveHarvestOrder(task.Target);
            Finish(v);
        }

        /// <summary>Pick every fruit still hanging on the fruit tree standing at this trunk corner.</summary>
        int PickFruit(int3 trunkBase, DynamicBuffer<VoxelEditRequest> edits, out Item fruit)
        {
            fruit = Item.Apple;
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(EntityManager);
            if (!TreeLookupJob.Find(ctx, trunkBase, false, out TreeSite tree) || !tree.BearsFruit) return 0;
            fruit = tree.Kind == TreeKind.Orange ? Item.Orange : Item.Apple;
            Flora.FruitCells(tree, _fruitCells);
            int picked = 0;
            foreach (int3 c in _fruitCells)
            {
                if (_w.Block(c) != BlockIds.Fruit) continue;
                edits.Add(new VoxelEditRequest { Voxel = c, Block = BlockIds.Air });
                picked++;
            }
            return picked;
        }

        readonly List<int3> _fruitCells = new List<int3>();

        bool HasRipeFruit(int3 trunkBase)
        {
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(EntityManager);
            if (!TreeLookupJob.Find(ctx, trunkBase, false, out TreeSite tree) || !tree.BearsFruit) return false;
            FruitSystem.Count(EntityManager, tree, _fruitCells, out int ripe, out _);
            return ripe > 0;
        }
        readonly HashSet<int3> _felled = new HashSet<int3>();

        /// <summary>Remove a tree: its own trunk and crown if it is a generated one (giving the wood
        /// its size gives: 2, 5, 10 or 20 logs), else the log column.</summary>
        int Fell(int3 trunkVoxel, DynamicBuffer<VoxelEditRequest> edits)
        {
            int logs = 0;
            int3 trunkBase = trunkVoxel;
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(EntityManager);
            // Orders stand at a tree's trunk corner: found straight away; any other log of a tree
            // (a root, a branch) takes a look round. A tree the village planted is its own.
            // (The quick way first: its foot log in the world says it stands.)
            bool planted = Saplings.TryPlantedAt(EntityManager, _colony, trunkVoxel, out TreeSite tree, out int plantedIndex);
            if (planted) EntityManager.GetBuffer<PlantedTree>(_colony).RemoveAt(plantedIndex);
            if (planted || TreeLookupJob.Find(ctx, trunkVoxel, false, out tree) || TreeLookupJob.Find(ctx, trunkVoxel, true, out tree))
            {
                // Its own boxes, block by block: what is still there of it goes.
                _felled.Clear();
                for (int i = 0, n = Flora.BoxCount(tree); i < n; i++)
                {
                    Flora.Box(tree, i, out int3 lo, out int3 hi, out ushort block);
                    for (int y = lo.y; y <= hi.y; y++)
                    for (int z = lo.z; z <= hi.z; z++)
                    for (int x = lo.x; x <= hi.x; x++)
                    {
                        var p = new int3(x, y, z);
                        if (_w.Block(p) == block && _felled.Add(p))
                            edits.Add(new VoxelEditRequest { Voxel = p, Block = BlockIds.Air });
                    }
                }
                return tree.Logs;
            }
            for (int3 p = trunkBase; _w.Block(p) == BlockIds.Log; p.y++)
            {
                edits.Add(new VoxelEditRequest { Voxel = p, Block = BlockIds.Air });
                logs++;
            }
            return logs;
        }

        /// <summary>H4-5: derruba a árvore ancestral (ou a muda ancestral) cujo pé é este voxel: todos os
        /// blocos dela saem; de 40 a 80 toras pelo tamanho; −15 de Favor (ou −30 a muda crescida).</summary>
        int FellAncient(int3 foot, DynamicBuffer<VoxelEditRequest> edits)
        {
            EntityManager em = EntityManager;
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            int sapling = AncientSaplings.At(em, foot);
            if (sapling >= 0)
            {
                DynamicBuffer<AncientSapling> all = em.GetBuffer<AncientSapling>(_colony);
                AncientSapling a = all[sapling];
                all.RemoveAt(sapling);
                var cells = new List<int3>();
                var blocks = new List<ushort>();
                AncientSaplings.Cells(a.Spot, math.max(0, a.Stage), cells, blocks);
                for (int i = 0; i < cells.Count; i++)
                    if (_w.Block(cells[i]) == blocks[i]) edits.Add(new VoxelEditRequest { Voxel = cells[i], Block = BlockIds.Air });
                if (a.Stage >= AncientSaplings.Grown) AncientSaplings.Felled(em);
                return a.Stage >= AncientSaplings.Grown ? ForestRules.SaplingLogs : 1;
            }
            int index = AncientGrove.TreeWithFoot(ctx.Map, foot);
            if (index < 0) return 0;
            AncientTree t = ctx.Map.AncientTrees[index];
            AncientGrove.Bounds(t, out int3 lo, out int3 hi);
            for (int z = lo.z; z <= hi.z; z++)
            for (int x = lo.x; x <= hi.x; x++)
            {
                int ground = TerrainGenerator.Column(x, z, ctx).Surface;
                for (int y = math.max(lo.y, ground + 1); y <= hi.y; y++)
                {
                    var p = new int3(x, y, z);
                    ushort b = AncientGrove.BlockAt(t, p, ground);
                    // O que não está carregado sai como edição guardada (a copa alta, longe do chão carregado).
                    if (b != BlockIds.Air && (!_w.IsLoaded(p) || _w.Block(p) == b)) edits.Add(new VoxelEditRequest { Voxel = p, Block = BlockIds.Air });
                }
            }
            AncientForests.FelledAncient(em, index);
            return AncientLogs(t);
        }

        /// <summary>As toras de uma árvore ancestral, de 40 a 80 pelo tamanho (tronco e altura); a árvore-mãe dá o máximo.</summary>
        public static int AncientLogs(in AncientTree t)
        {
            if (t.Mother) return ForestRules.AncientLogsMax;
            float size = 0.5f * math.saturate((t.Trunk - AncientGroveRules.TrunkMin) / (float)(AncientGroveRules.TrunkMax - AncientGroveRules.TrunkMin))
                       + 0.5f * math.saturate((t.Height - AncientGroveRules.HeightMin) / (float)(AncientGroveRules.HeightMax - AncientGroveRules.HeightMin));
            return ForestRules.AncientLogsMin + (int)math.round(size * (ForestRules.AncientLogsMax - ForestRules.AncientLogsMin));
        }

        void RemoveHarvestOrder(int3 voxel)
        {
            DynamicBuffer<HarvestOrder> orders = EntityManager.GetBuffer<HarvestOrder>(_colony);
            for (int i = orders.Length - 1; i >= 0; i--)
                if (orders[i].Voxel.Equals(voxel)) orders.RemoveAt(i);
        }

        // ------------------------------------------------------------------ farming

        public void GrowCrops()
        {
            if (Seasons.Growth(_time.Season) <= 0f || _fields.IsEmpty) return;
            Weather weather = WeatherSystem.Of(EntityManager);
            VoxelWorldState world = SystemAPI.GetSingleton<VoxelWorldState>();
            var grow = new CropGrowthJob
            {
                Days = _dt / WorldTime.DayLength,
                Season = _time.Season,
                WeatherFactor = WeatherSystem.GrowthFactor(weather, _now),
                Config = _w.Config,
                Loaded = world.LoadedSubchunks,
                KeptWater = world.WaterKept,
                Edits = world.Deltas,
                Map = SystemAPI.GetSingleton<WorldMapData>().Map,
                WaterCells = GetBufferLookup<WaterCell>(true),
                Shade = AncientSaplings.GrownSpots(EntityManager, Allocator.TempJob),
                Fairies = AncientForests.Has(EntityManager) && AncientForests.Mood(EntityManager) >= ForestMood.Friendly,
                // H4-7: a cinza da erupção freia a lavoura nos primeiros 5 dias.
                AshReach = Eruption.SlowsCrops(EntityManager, _now, out float2 ashAt) ? WorldEventRules.AshRadius : 0f,
                AshAt = ashAt,
            };
            if (_fields.CalculateEntityCount() < 8) grow.Run(_fields);
            else grow.ScheduleParallel(_fields, Dependency).Complete();
            grow.Shade.Dispose();
        }

        bool TryFarm(Entity v)
        {
            EntityManager em = EntityManager;
            bool season = Seasons.CanSow(_time.Season);
            bool water = !CoolingDown(v,TaskKind.WaterField);
            float3 at = em.GetComponentData<VillagerBody>(v).Position;
            using NativeArray<Entity> fields = _fields.ToEntityArray(Allocator.Temp);
            Entity bestField = Entity.Null;
            int bestCell = -1, bestRank = int.MaxValue;
            float bestDistance = float.MaxValue;
            foreach (Entity f in fields)
            {
                Field field = em.GetComponentData<Field>(f);
                DynamicBuffer<FieldCell> cells = em.GetBuffer<FieldCell>(f, true);
                for (int i = 0; i < cells.Length; i++)
                {
                    CropStage stage = cells[i].Stage;
                    int rank = stage == CropStage.Ripe ? 0 : stage == CropStage.Tilled ? 1 : stage == CropStage.Untilled ? 2 :
                        stage == CropStage.Growing && water && cells[i].NeedsWater ? 3 : int.MaxValue;
                    if (rank > 0 && (!season || field.Crop == Crop.Fallow)) continue; // winter or fallow: only the harvest left
                    if (rank == int.MaxValue) continue;
                    int3 ground = field.Ground(i);
                    if (IsReserved(ground, v) || Unreachable(ground) || !Ours(v, ground)) continue;
                    float d = math.distancesq(at, ground);
                    if (rank < bestRank || (rank == bestRank && d < bestDistance))
                    {
                        bestRank = rank;
                        bestDistance = d;
                        bestField = f;
                        bestCell = i;
                    }
                }
            }
            if (bestField == Entity.Null) return false;
            int3 cell = em.GetComponentData<Field>(bestField).Ground(bestCell);
            if (bestRank == 3) return FetchWater(v,bestField,bestCell,cell);
            if (!Reserve(cell, v)) return false;
            TaskKind kind = bestRank == 0 ? TaskKind.Harvest : bestRank == 1 ? TaskKind.Plant : TaskKind.Till;
            Begin(v, new VillagerTask { Kind = kind, Entity = bestField, Index = bestCell, Target = cell },
                kind == TaskKind.Harvest ? "colhendo " + Crops.Name(em.GetComponentData<Field>(bestField).Crop) : kind == TaskKind.Plant ? "plantando" : "arando");
            return true;
        }

        bool FetchWater(Entity v, Entity field, int index, int3 ground)
        {
            _fishStart.Clear();
            _fishStart.Add(EntityManager.GetComponentData<VillagerBody>(v).Feet);
            Nav.Flood(ref _w,_fishStart,1200,_fishRegion);
            float best = float.MaxValue;
            int3 source = default, stand = default;
            foreach (int3 bank in _fishRegion)
            {
                float score = math.distance((float3)bank,ground) + math.distance((float3)bank,_fishStart[0]);
                if (score >= best) continue;
                for (int i=0;i<4;i++)
                {
                    int sign = i<2 ? 1 : -1;
                    int3 side = bank + (i%2==0 ? new int3(sign,0,0) : new int3(0,0,sign));
                    if (_w.Water(side)<Water.Max/2) side.y--;
                    if (_w.Water(side)<Water.Max/2) continue;
                    source=side;
                    stand=bank;
                    best=score;
                    break;
                }
            }
            // A well serves anywhere, a bucket at a time (slower to draw than dipping in a stream).
            Entity well = Entity.Null;
            using (NativeArray<Entity> objects = _objects.ToEntityArray(Allocator.Temp))
                foreach (Entity o in objects)
                {
                    MechanicalPart part = EntityManager.GetComponentData<MechanicalPart>(o);
                    if (part.Kind != PartKind.Well || !MechanicsSystem.IsBuilt(EntityManager, o) || Unreachable(part.Anchor)) continue;
                    float score = math.distance((float3)part.Anchor,ground) + math.distance((float3)part.Anchor,_fishStart[0]);
                    if (score >= best) continue;
                    best = score;
                    well = o;
                    source = part.Anchor;
                }
            if (best == float.MaxValue)
            {
                _needCooldown[(v,TaskKind.WaterField)] = _now+30;
                return false;
            }
            if (!Reserve(ground,v)) return false;
            Begin(v,new VillagerTask { Kind=TaskKind.WaterField, Entity=field, Index=index, Target=ground, Extra=source, Block=(ushort)(well != Entity.Null ? 1 : 0) },
                well != Entity.Null ? "buscando água no poço" : "buscando água");
            if (well != Entity.Null ? WalkToStation(v,well,source) : StartWalk(v,stand)) return true;
            Finish(v);
            return false;
        }

        /// <summary>Seconds to fill a bucket: from a well, longer in a drought; from open water, a moment.</summary>
        float DrawSeconds(in VillagerTask task) =>
            task.Block == 1 ? (WeatherSystem.Of(EntityManager).Drought ? WeatherRules.WellDroughtSeconds : WeatherRules.WellSeconds) : 1.5f;

        void WaterField(Entity v, VillagerTask task)
        {
            var em = EntityManager;
            if (!em.HasBuffer<FieldCell>(task.Entity)) { Finish(v); return; }
            var cells = em.GetBuffer<FieldCell>(task.Entity);
            if ((uint)task.Index >= (uint)cells.Length || !cells[task.Index].NeedsWater ||
                cells[task.Index].Stage != CropStage.Growing) { Finish(v); return; }
            if (task.Step==0)
            {
                if (task.Block==1 && MechanicsApi.State(em).Occupancy.TryGetValue(task.Extra, out Entity well) && em.Exists(well))
                {
                    // F-003: ao lado do poço de 2 x 2, virado para o bloco em frente, um pouco para trás.
                    VillagerBody body = em.GetComponentData<VillagerBody>(v);
                    task.Extra = Workplaces.Facing(em, well, body.Feet);
                    if (math.csum(math.abs(body.Feet.xz - task.Extra.xz)) == 1)
                    {
                        body.Position = Workplaces.WellStandPoint(body.Feet, task.Extra);
                        em.SetComponentData(v, body);
                    }
                }
                Next(v,ref task,1,DrawSeconds(task));
                return;
            }
            if (task.Step==1)
            {
                if (task.Block!=1 && _w.Water(task.Extra)<Water.Max/2) { Finish(v); return; }
                if (!Work(v,ref task,task.Extra)) return;
                if (!WalkToWork(v,task.Target + new int3(0,1,0),true)) { Fail(v,task.Target,"sem caminho até o campo"); return; }
                Next(v,ref task,2,2f);
                SetStatus(v,"regando");
                return;
            }
            if (!Work(v,ref task,task.Target)) return;
            var field = em.GetComponentData<Field>(task.Entity);
            // H4-4: água tirada de dentro da mancha é contaminada (a contaminação é do lugar): o canteiro regado com ela morre.
            bool tainted = task.Block != 1 && (Swamps.InBlight(em, (float3)task.Extra + 0.5f)
                || Surge.Contaminated(em, ((float3)task.Extra).xz + 0.5f)); // H4-7: no surto, a água rio abaixo também
            for (int i=0;i<cells.Length;i++)
            {
                var cell=cells[i];
                if (cell.Stage!=CropStage.Growing || !cell.NeedsWater ||
                    math.cmax(math.abs(field.Ground(i).xz-task.Target.xz))>1) continue;
                if (tainted) { cell.Stage = CropStage.Tilled; cell.Growth = 0f; cell.NeedsWater = false; cells[i] = cell; continue; }
                cell.WaterDays=1f;
                cell.NeedsWater=false;
                cells[i]=cell;
            }
            if (tainted) ColonyLog.Post(em, "O canteiro regado com água da mancha morreu.", MessageKind.Danger, task.Target, v);
            Finish(v);
        }

        void DoFarm(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (!em.Exists(task.Entity)) { Finish(v); return; }
            if (task.Step == 0)
            {
                int3 above = task.Target + new int3(0, 1, 0);
                if (!WalkToWork(v, above, includeTarget: true)) { Fail(v, task.Target, "sem caminho até o campo"); return; }
                // An ox at the plough beside the farmer tills three times as fast (EXTRA-1 C).
                Next(v, ref task, 1, task.Kind == TaskKind.Plant ? 1.5f : task.Kind == TaskKind.Till ? 2f / Ploughing.TillSpeed(em, v) : 2f);
                return;
            }
            if (!Work(v, ref task, task.Target)) return;
            DynamicBuffer<FieldCell> cells = em.GetBuffer<FieldCell>(task.Entity);
            FieldCell cell = cells[task.Index];
            switch (task.Kind)
            {
                case TaskKind.Till:
                {
                    ushort ground = _w.Block(task.Target);
                    bool soil = ground == BlockIds.Grass || ground == BlockIds.GrassDark || ground == BlockIds.Dirt
                                || ground == BlockIds.ColdGrass || ground == BlockIds.Moss || ground == BlockIds.Farmland || ground == BlockIds.Sand || ground == BlockIds.SandDark;
                    if (!soil) { Fail(v, task.Target, "chão que não dá para arar"); return; }
                    em.GetBuffer<VoxelEditRequest>(SystemAPI.GetSingletonEntity<VoxelWorldState>())
                        .Add(new VoxelEditRequest { Voxel = task.Target, Block = BlockIds.Farmland });
                    cell.Stage = CropStage.Tilled;
                    break;
                }
                case TaskKind.Plant:
                    cell.Stage = CropStage.Growing;
                    cell.WaterDays = 0;
                    cell.NeedsWater = false;
                    cell.Growth = 0f;
                    break;
                default:
                    if (cell.Stage == CropStage.Ripe)
                    {
                        Item crop = Crops.Yield(em.GetComponentData<Field>(task.Entity).Crop, out int count);
                        count += VillagerTraits.ExtraCrop(em.GetComponentData<Villager>(v), _random.NextFloat()); // the green hand's title
                        StockpileOps.Drop(em, crop, count, task.Target + new int3(0, 1, 0));
                        Deeds.Add(em, v, DeedKind.Harvested);
                        cell.Stage = CropStage.Tilled;
                        cell.Growth = 0f;
                        cell.Fertilized = false; // H4-2: o adubo vale uma colheita
                        cell.Ashen = false; // H4-7: a cinza vale uma colheita
                    }
                    break;
            }
            cells[task.Index] = cell;
            GainExperience(v);
            Finish(v);
        }

        // ------------------------------------------------------------------ placed objects

        bool TryBuildObject(Entity v, bool urgentOnly = false)
        {
            EntityManager em = EntityManager;
            using NativeArray<Entity> objects = (urgentOnly ? _urgentObjects : _objects).ToEntityArray(Allocator.Temp);
            foreach (Entity o in objects)
            {
                if (!em.HasComponent<ObjectBuild>(o)) continue;
                ObjectBuild b = em.GetComponentData<ObjectBuild>(o);
                if (b.Built || (b.ReservedBy != Entity.Null && b.ReservedBy != v && em.Exists(b.ReservedBy))) continue;
                if (Wreckage.Waits(em, o)) continue;
                int3 anchor = em.GetComponentData<MechanicalPart>(o).Anchor;
                if (Unreachable(anchor) || !Ours(v, anchor)) continue;
                // H2-6: máquina de cerco: qualquer um traz o material; montar e consertar, só o Engenheiro.
                if (SiegeEngines.Is(em.GetComponentData<MechanicalPart>(o).Kind) && b.Have1 >= b.Need1 && b.Have2 >= b.Need2 && !EngineerFree(v)) continue;
                if (em.GetComponentData<MechanicalPart>(o).Kind == PartKind.MasonBench && b.Have1 == 0)
                {
                    b.Cost1 = Available(v, Item.MasonBench, 1) ? Item.MasonBench : Item.Stone;
                    if (b.Cost1 == Item.Stone && em.GetComponentData<Villager>(v).Profession != Profession.Mason) continue;
                }
                // Bootstrap a missing bench without requiring a working bench to make it.
                if (em.GetComponentData<MechanicalPart>(o).Kind == PartKind.Workbench && b.Have1 == 0)
                {
                    b.Cost1 = Available(v, Item.Workbench, 1) ? Item.Workbench : Item.Log;
                    if (b.Cost1 == Item.Log && em.GetComponentData<Villager>(v).Profession != Profession.Carpenter) continue;
                }
                bool needOne = b.Have1 < b.Need1, needTwo = b.Have2 < b.Need2;
                if (needOne && !Available(v, b.Cost1, 1)) continue;
                if (!needOne && needTwo && !Available(v, b.Cost2, 1)) continue;
                b.ReservedBy = v;
                em.SetComponentData(o, b);
                Begin(v, new VillagerTask { Kind = TaskKind.BuildObject, Entity = o, Target = anchor }, "montando " + PartCatalog.Name(em.GetComponentData<MechanicalPart>(o).Kind));
                return true;
            }
            return !urgentOnly && (TryEngineerWork(v) || TryMendCart(v)); // EXTRA-8: a carroça
        }

        /// <summary>H2-6: um Engenheiro livre para obra (tripulando máquina com inimigo à vista, não sai).</summary>
        bool EngineerFree(Entity v)
        {
            EntityManager em = EntityManager;
            Villager who = em.GetComponentData<Villager>(v);
            if (who.Profession != Profession.Engineer) return false;
            if ((_raid || _localEnemies.Count > 0) && SiegeEngines.EngineOf(em, who.Id, out _) != Entity.Null) return false;
            return true;
        }

        /// <summary>H2-6: o Engenheiro desmonta a máquina marcada ou monta a lente pedida (Index 1 e 2 da obra).</summary>
        bool TryEngineerWork(Entity v)
        {
            EntityManager em = EntityManager;
            if (!EngineerFree(v)) return false;
            using NativeArray<Entity> objects = _objects.ToEntityArray(Allocator.Temp);
            foreach (Entity o in objects)
            {
                if (!em.HasComponent<EngineBuild>(o)) continue;
                EngineBuild eb = em.GetComponentData<EngineBuild>(o);
                bool lens = eb.LensOrdered && !eb.Lens && !eb.Dismantling;
                if (!eb.Dismantling && !lens) continue;
                if (lens && !Available(v, Item.CrystalLens, 1)) continue;
                int3 anchor = em.GetComponentData<MechanicalPart>(o).Anchor;
                if (Unreachable(anchor) || !Ours(v, anchor) || !MechanicsSystem.IsBuilt(em, o)) continue;
                if (em.HasComponent<ObjectBuild>(o))
                {
                    ObjectBuild b = em.GetComponentData<ObjectBuild>(o);
                    if (b.ReservedBy != Entity.Null && b.ReservedBy != v && em.Exists(b.ReservedBy)) continue;
                    b.ReservedBy = v;
                    em.SetComponentData(o, b);
                }
                Begin(v, new VillagerTask { Kind = TaskKind.BuildObject, Entity = o, Target = anchor, Index = lens ? 2 : 1, Item = Item.CrystalLens, Count = 1 },
                    lens ? "montando a lente na balista" : "desmontando a " + PartCatalog.Name(em.GetComponentData<MechanicalPart>(o).Kind));
                return true;
            }
            return false;
        }

        /// <summary>H2-6: desmontar (Index 1) ou montar a lente (Index 2), no lugar, pelo Engenheiro.</summary>
        void DoEngineerWork(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (!em.Exists(task.Entity) || !em.HasComponent<MechanicalPart>(task.Entity)) { Finish(v); return; }
            EngineBuild eb = Engineers.Of(em, task.Entity);
            PartKind kind = em.GetComponentData<MechanicalPart>(task.Entity).Kind;
            bool lens = task.Index == 2;
            if (lens ? !eb.LensOrdered || eb.Lens : !eb.Dismantling) { UnreserveObject(task.Entity, v); Finish(v); return; }
            if (lens && task.Step <= 1)
            {
                if (!Fetch(v, ref task, Item.CrystalLens, 1)) return;
                Next(v, ref task, 2);
                return;
            }
            if (task.Step <= 2)
            {
                if (!WalkToStation(v, task.Entity, task.Target)) { UnreserveObject(task.Entity, v); Fail(v, task.Target, "sem caminho até a máquina"); return; }
                Next(v, ref task, 3);
                return;
            }
            Face(v, StationFacing(v, task.Entity, task.Target));
            int level = EngineerRules.Rank(em.GetComponentData<Villager>(v).Experience);
            if (lens)
            {
                eb.LensProgress += _dt / EngineerRules.LensSeconds;
                if (eb.LensProgress < 1f) { Engineers.Set(em, task.Entity, eb); return; }
                Carrying c = Carried(v);
                if (c.Item != Item.CrystalLens || c.Count <= 0) { Next(v, ref task, 0); return; }
                SetCarried(v, c.Item, c.Count - 1);
                eb.Lens = true;
                eb.LensOrdered = false;
                eb.LensProgress = 0f;
                Engineers.Set(em, task.Entity, eb);
                GainExperience(v, EngineerRules.LensExperience);
                UnreserveObject(task.Entity, v);
                ColonyLog.Post(em, "A lente de cristal foi montada na balista: alcança mais longe.", MessageKind.Work, task.Target, v);
                Finish(v);
                return;
            }
            eb.DismantleProgress += _dt / (EngineerRules.Seconds(kind, level) * EngineerRules.DismantleShare);
            Engineers.Set(em, task.Entity, eb);
            if (eb.DismantleProgress < 1f) return;
            GainExperience(v, EngineerRules.DismantleExperience);
            Engineers.Finish(em, task.Entity);
            Finish(v);
        }

        void DoBuildObject(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (!em.Exists(task.Entity)) { Finish(v); return; }
            if (task.Index != 0) { DoEngineerWork(v, task); return; } // H2-6: desmontar, a lente
            ObjectBuild b = em.GetComponentData<ObjectBuild>(task.Entity);
            if (b.Built) { Finish(v); return; }
            // H2-6: a máquina de cerco nova é montada pelo Engenheiro, no lugar, pelo tempo dela.
            bool engine = SiegeEngines.Is(em.GetComponentData<MechanicalPart>(task.Entity).Kind);
            bool assembly = engine && !em.HasComponent<Broken>(task.Entity);
            if (task.Step == 5) { Assemble(v, task, b); return; }
            bool needOne = b.Have1 < b.Need1, needTwo = b.Have2 < b.Need2;
            if (task.Step <= 1)
            {
                if (!needOne && !needTwo) { Next(v, ref task, 2); return; }
                Item item = needOne ? b.Cost1 : b.Cost2;
                int count = math.min(needOne ? b.Need1 - b.Have1 : b.Need2 - b.Have2, CarryLimitFor(v, item));
                if (!Fetch(v, ref task, item, count)) return;
                Next(v, ref task, 2);
                return;
            }
            if (task.Step == 2)
            {
                if (!WalkToStation(v, task.Entity, task.Target)) { UnreserveObject(task.Entity, v); Fail(v, task.Target, "sem caminho até a obra"); return; }
                Next(v, ref task, 3, 3f);
                return;
            }
            if (task.Step == 3)
            {
                // Hand over what was brought.
                Carrying c = Carried(v);
                if (needOne && c.Item == b.Cost1)
                {
                    int put = math.min(c.Count, b.Need1 - b.Have1);
                    b.Have1 += put;
                    SetCarried(v, c.Item, c.Count - put);
                }
                else if (needTwo && c.Item == b.Cost2)
                {
                    int put = math.min(c.Count, b.Need2 - b.Have2);
                    b.Have2 += put;
                    SetCarried(v, c.Item, c.Count - put);
                }
                em.SetComponentData(task.Entity, b);
                if (b.Have1 < b.Need1 || b.Have2 < b.Need2) { Next(v, ref task, 0); return; }
                if (engine && !EngineerFree(v))
                {
                    // Trouxe o material: a montagem (ou o conserto) espera o Engenheiro.
                    UnreserveObject(task.Entity, v);
                    Finish(v);
                    return;
                }
                if (assembly) { Next(v, ref task, 5); SetStatus(v, "montando a " + PartCatalog.Name(em.GetComponentData<MechanicalPart>(task.Entity).Kind)); return; }
                Next(v, ref task, 4, 3f);
                return;
            }
            if (!Work(v, ref task, StationFacing(v, task.Entity, task.Target))) return;
            if (engine) GainExperience(v, EngineerRules.MendExperience); // H2-6: o conserto da máquina
            Built(v, task, b);
        }

        /// <summary>H2-6: o Engenheiro monta a máquina: o progresso fica na peça (outro continua dali);
        /// cada nível dele tira 10% do tempo; ao fim, a máquina guarda o nível dele.</summary>
        void Assemble(Entity v, VillagerTask task, ObjectBuild b)
        {
            EntityManager em = EntityManager;
            Face(v, StationFacing(v, task.Entity, task.Target));
            PartKind kind = em.GetComponentData<MechanicalPart>(task.Entity).Kind;
            int level = EngineerRules.Rank(em.GetComponentData<Villager>(v).Experience);
            EngineBuild eb = Engineers.Of(em, task.Entity);
            eb.Progress += _dt / EngineerRules.Seconds(kind, level);
            if (eb.Progress < 1f) { Engineers.Set(em, task.Entity, eb); return; }
            eb.Progress = 1f;
            eb.MasterLevel = (byte)level;
            Engineers.Set(em, task.Entity, eb);
            GainExperience(v, EngineerRules.AssembleExperience);
            Built(v, task, b);
        }

        void Built(Entity v, VillagerTask task, ObjectBuild b)
        {
            EntityManager em = EntityManager;
            b.Built = true;
            b.ReservedBy = Entity.Null;
            em.SetComponentData(task.Entity, b);
            Wreckage.Mended(em, task.Entity);
            if (em.HasComponent<WorkFirst>(task.Entity)) em.RemoveComponent<WorkFirst>(task.Entity);
            if (Qualities.Applies(b.Cost1))
            {
                // The piece put up is the best one the stock had.
                Quality q = FineStock.TakeBest(FineStock.Of(em), b.Cost1);
                if (q != Quality.Common) em.AddComponentData(task.Entity, new PartQuality { Quality = q });
            }
            using (var stateQuery = Lookup.Of<MechanicsState>(em))
            {
                if (!stateQuery.IsEmpty)
                {
                    Entity se = stateQuery.GetSingletonEntity();
                    MechanicsState state = em.GetComponentData<MechanicsState>(se);
                    state.Dirty = true;
                    em.SetComponentData(se, state);
                }
            }
            Finish(v);
        }

        void UnreserveObject(Entity o, Entity v)
        {
            if (!EntityManager.Exists(o) || !EntityManager.HasComponent<ObjectBuild>(o)) return;
            ObjectBuild b = EntityManager.GetComponentData<ObjectBuild>(o);
            if (b.ReservedBy != v) return;
            b.ReservedBy = Entity.Null;
            EntityManager.SetComponentData(o, b);
        }

        // ------------------------------------------------------------------ crafting

        int StationOwner(PartKind kind, Entity v, NativeArray<Entity> objects)
        {
            int id = EntityManager.GetComponentData<Villager>(v).Id;
            foreach (var e in objects)
            {
                var p = EntityManager.GetComponentData<MechanicalPart>(e);
                if (p.Kind == kind && p.OwnerId == id) return id;
            }
            return 0;
        }

        Entity Station(PartKind kind, Entity v)
        {
            EntityManager em = EntityManager;
            float3 at = em.GetComponentData<VillagerBody>(v).Position;
            Entity best = Entity.Null;
            float bestDistance = float.MaxValue;
            using NativeArray<Entity> objects = _objects.ToEntityArray(Allocator.Temp);
            int owner = StationOwner(kind, v, objects);
            foreach (Entity o in objects)
            {
                MechanicalPart part = em.GetComponentData<MechanicalPart>(o);
                if (part.OwnerId != owner || part.Kind != kind || !MechanicsSystem.IsBuilt(em, o) || !Ours(v, part.Anchor)) continue;
                if (_objectUse.TryGetValue(o, out Entity user) && user != v && em.Exists(user)) continue;
                if (Unreachable(part.Anchor)) continue;
                float d = math.distancesq(at, part.Anchor);
                if (d < bestDistance) { bestDistance = d; best = o; }
            }
            return best;
        }

        /// <summary>The nearest free built anvil with a forge near it (Smithing), for a forged recipe.</summary>
        Entity ForgedAnvil(Entity v)
        {
            EntityManager em = EntityManager;
            float3 at = em.GetComponentData<VillagerBody>(v).Position;
            Entity best = Entity.Null;
            float bestDistance = float.MaxValue;
            using NativeArray<Entity> objects = _objects.ToEntityArray(Allocator.Temp);
            int owner = StationOwner(PartKind.Anvil, v, objects);
            foreach (Entity o in objects)
            {
                MechanicalPart part = em.GetComponentData<MechanicalPart>(o);
                if (part.OwnerId != owner || part.Kind != PartKind.Anvil || !MechanicsSystem.IsBuilt(em, o) || !Ours(v, part.Anchor)) continue;
                if (_objectUse.TryGetValue(o, out Entity user) && user != v && em.Exists(user)) continue;
                if (Unreachable(part.Anchor) || Smithing.ForgeNear(em, o) == Entity.Null) continue;
                float d = math.distancesq(at, part.Anchor);
                if (d < bestDistance) { bestDistance = d; best = o; }
            }
            return best;
        }

        readonly HashSet<(PartKind kind, int owner)> _availableStations = new();

        bool CanUseStation(PartKind kind, int id) => _availableStations.Contains((kind, 0)) || _availableStations.Contains((kind, id));

        bool StationExists(PartKind kind, Entity place)
        {
            using NativeArray<Entity> objects = _objects.ToEntityArray(Allocator.Temp);
            foreach (Entity o in objects)
                if (EntityManager.GetComponentData<MechanicalPart>(o).Kind == kind && MechanicsSystem.IsBuilt(EntityManager, o)
                    && (_places.Single || _places.Of(EntityManager.GetComponentData<MechanicalPart>(o).Anchor) == place)) return true;
            return false;
        }

        bool TryCraft(Entity v, bool urgentOnly = false)
        {
            EntityManager em = EntityManager;
            DynamicBuffer<QueuedCraft> queue = em.GetBuffer<QueuedCraft>(v);
            for (int i = 0; i < queue.Length; i++)
            {
                QueuedCraft job = queue[i];
                if (!em.Exists(job.Order)) { queue.RemoveAt(i); i--; continue; }
                RecipeDef r = Recipes.All[job.Recipe];
                if (em.GetComponentData<Villager>(v).Profession != r.Profession) { queue.RemoveAt(i); i--; CraftReleased(job.Order); continue; }
                if (!CanUseStation(r.Station, em.GetComponentData<Villager>(v).Id))
                { queue.RemoveAt(i--); CraftReleased(job.Order); continue; }
                // Ofícios: o pedido reservado a outro artesão não é deste.
                int reservedTo = em.GetComponentData<ProductionOrder>(job.Order).ArtisanId;
                if (reservedTo != 0 && reservedTo != em.GetComponentData<Villager>(v).Id) { queue.RemoveAt(i--); CraftReleased(job.Order); continue; }
                if (urgentOnly && !em.GetComponentData<ProductionOrder>(job.Order).Urgent) continue;
                if (em.GetComponentData<ProductionOrder>(job.Order).Paused) continue; // held by the player: keeps its place
                Entity station = r.Forged ? ForgedAnvil(v) : Station(r.Station, v);
                if (station == Entity.Null) continue; // paused: keeps its place in the queue
                r = Heat.AtStation(em, station, r); // H4-6: junto à lava, sem combustível
                if (r.Station == PartKind.AlchemyBench && !Alchemy.Roofed(em, ref _w, station)) continue; // H4-2: sem teto, para
                if (!Available(v, r.In1, r.N1) || (r.N2 > 0 && !Available(v, r.In2, r.N2))) continue;
                int flasks = Recipes.Flasks(r, em.GetComponentData<Villager>(v).Experience);
                if (flasks > 0 && !Available(v, Item.Flask, flasks)) continue;
                queue.RemoveAt(i);
                _objectUse[station] = v;
                em.SetComponentData(v, new CraftBag { Order = job.Order, A = r.In1, B = r.In2 });
                Begin(v, new VillagerTask { Kind = TaskKind.Craft, Entity = station, Index = job.Recipe, Target = em.GetComponentData<MechanicalPart>(station).Anchor },
                    "fazendo " + r.Name.ToLowerInvariant());
                return true;
            }
            return false;
        }

        void DoCraft(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (!em.Exists(task.Entity)) { Fail(v, task.Target, "oficina sumiu"); return; }
            RecipeDef r = Heat.AtStation(em, task.Entity, Recipes.All[task.Index]); // H4-6: junto à lava, sem combustível
            CraftBag bag = em.GetComponentData<CraftBag>(v);
            switch (task.Step)
            {
                case 0:
                case 1:
                {
                    int flasks = Recipes.Flasks(r, em.GetComponentData<Villager>(v).Experience);
                    bool missA = bag.NA < r.N1, missB = r.N2 > 0 && bag.NB < r.N2, missC = bag.NC < flasks;
                    if (!missA && !missB && !missC) { Next(v, ref task, 4); return; }
                    Item item = missA ? r.In1 : missB ? r.In2 : Item.Flask;
                    int count = missA ? r.N1 - bag.NA : missB ? r.N2 - bag.NB : flasks - bag.NC;
                    if (!Fetch(v, ref task, item, count)) return;
                    Next(v, ref task, 2);
                    return;
                }
                case 2:
                    if (!WalkToStation(v, task.Entity, task.Target)) { Fail(v, task.Target, "sem caminho até a oficina"); return; }
                    Next(v, ref task, 3);
                    return;
                case 3:
                {
                    Carrying c = Carried(v);
                    if (c.Item == r.In1 && bag.NA < r.N1) { int put = math.min(c.Count, r.N1 - bag.NA); bag.NA += put; c.Count -= put; }
                    if (r.N2 > 0 && c.Item == r.In2 && bag.NB < r.N2) { int put = math.min(c.Count, r.N2 - bag.NB); bag.NB += put; c.Count -= put; }
                    int flaskNeed = Recipes.Flasks(r, em.GetComponentData<Villager>(v).Experience);
                    if (flaskNeed > 0 && c.Item == Item.Flask && bag.NC < flaskNeed) { int put = math.min(c.Count, flaskNeed - bag.NC); bag.NC += put; c.Count -= put; }
                    SetCarried(v, c.Item, c.Count);
                    em.SetComponentData(v, bag);
                    Next(v, ref task, 0);
                    return;
                }
                case 4:
                    if (r.Forged)
                    {
                        // First the metal is heated in the forge beside the anvil.
                        if (!WalkToForge(v, task.Entity)) return;
                        SetStatus(v, "esquentando o metal na forja");
                        Next(v, ref task, 6, r.Seconds * Smithing.HeatShare);
                        return;
                    }
                    if (!WalkToStation(v, task.Entity, task.Target)) { Fail(v, task.Target, "sem caminho até a oficina"); return; }
                    if (r.Station == PartKind.AlchemyBench && !Alchemy.Roofed(em, ref _w, task.Entity)) { Fail(v, task.Target, AlchemyRules.NoRoof); return; }
                    Next(v, ref task, 5, r.Seconds);
                    return;
                case 6:
                {
                    // Heating: then to the anvil, to shape it while it is hot.
                    Entity forge = Smithing.ForgeNear(em, task.Entity);
                    if (forge == Entity.Null) { Fail(v, task.Target, "sem forja perto da bigorna"); return; }
                    Smithing.Light(forge);
                    task.Timer -= _dt * FireSpells.Faster(em, forge) * WorkSpeed(v); // EXTRA-13: o Coração da forja
                    if (!Work(v, ref task, StationFacing(v, forge, task.Target))) return;
                    if (!WalkToStation(v, task.Entity, task.Target)) { Fail(v, task.Target, "sem caminho até a bigorna"); return; }
                    SetStatus(v, "dando forma na bigorna");
                    Next(v, ref task, 5, r.Seconds * Smithing.ShapeShare);
                    return;
                }
                case 7:
                {
                    // Quenching in the forge's water: then it is done.
                    Entity forge = Smithing.ForgeNear(em, task.Entity);
                    if (forge == Entity.Null) { Fail(v, task.Target, "sem forja perto da bigorna"); return; }
                    Smithing.Light(forge);
                    task.Timer -= _dt * FireSpells.Faster(em, forge) * WorkSpeed(v); // EXTRA-13: o Coração da forja
                    if (!Work(v, ref task, StationFacing(v, forge, task.Target))) return;
                    FinishCraft(v, task, r, bag);
                    return;
                }
                case 5:
                {
                    float boost = 1f;
                    if (em.HasComponent<Machine>(task.Entity))
                    {
                        Machine machine = em.GetComponentData<Machine>(task.Entity);
                        boost = 1f + 2f * machine.Satisfaction; // manual 1x, full power 3x
                        machine.HasWork = true;
                        em.SetComponentData(task.Entity, machine);
                    }
                    boost += FireSpells.Faster(em, task.Entity); // EXTRA-13: o Coração da forja
                    task.Timer -= _dt * (boost - 1f) * WorkSpeed(v); // the extra speed from power
                    if (!Work(v, ref task, StationFacing(v, task.Entity, task.Target))) return;
                    if (r.Forged)
                    {
                        // Shaped: back to the forge to quench it.
                        if (!WalkToForge(v, task.Entity)) return;
                        SetStatus(v, "temperando no balde d'água");
                        Next(v, ref task, 7, r.Seconds * Smithing.QuenchShare);
                        return;
                    }
                    FinishCraft(v, task, r, bag);
                    return;
                }
            }
        }

        /// <summary>To the forge near an anvil (Smithing); false (and the task given up) if there is none or no way.</summary>
        bool WalkToForge(Entity v, Entity anvil)
        {
            EntityManager em = EntityManager;
            Entity forge = Smithing.ForgeNear(em, anvil);
            int3 target = em.GetComponentData<VillagerTask>(v).Target;
            if (forge == Entity.Null) { Fail(v, target, "sem forja perto da bigorna"); return false; }
            if (!WalkToStation(v, forge, em.GetComponentData<MechanicalPart>(forge).Anchor)) { Fail(v, target, "sem caminho até a forja"); return false; }
            return true;
        }

        /// <summary>A craft is done: the output goes to the stockpile.</summary>
        void FinishCraft(Entity v, VillagerTask task, RecipeDef r, CraftBag bag)
        {
            EntityManager em = EntityManager;
            Carrying c = Carried(v);
            if (c.Count > 0 && c.Item != r.Out)
                StockpileOps.Drop(em, c.Item, c.Count, em.GetComponentData<VillagerBody>(v).Feet, c.From);
            int oldCount = c.Item == r.Out ? c.Count : 0;
            // H4-2: o alquimista Experiente tira uma dose a mais (e gastou um frasco a mais).
            int made = r.Alchemy ? math.max(1, math.min(Recipes.Doses(r, em.GetComponentData<Villager>(v).Experience), bag.NC)) : r.OutCount;
            float materialCost = (MarketExchange.Price(em, r.In1) * r.N1 + (r.N2 > 0 ? MarketExchange.Price(em, r.In2) * r.N2 : 0f)) / made;
            float unitCost = oldCount > 0 ? (c.UnitCost * oldCount + materialCost * made) / (oldCount + made) : materialCost;
            SetCarried(v, r.Out, oldCount + made, unitCost);
            MakePieces(v, r, made); // Ofícios: a qualidade e a autoria de cada peça
            if (Qualities.Applies(r.Out))
            {
                // Each piece comes out common or better, by the maker's skill.
                Villager maker = em.GetComponentData<Villager>(v);
                DynamicBuffer<FineGoods> fine = FineStock.Of(em);
                for (int n = 0; n < r.OutCount; n++)
                {
                    int band = TradeLevels.Furniture(Professions.Level(maker.Experience)) + (_craftPath ? 1 : 0) + VillagerTraits.QualityBands(maker); // the path of Ofício, the title
                    Quality q = Qualities.Roll(math.min(2, band), _random.NextFloat());
                    if (q == Quality.Common) continue;
                    FineStock.Add(fine, r.Out, q);
                    ColonyLog.Post(em, $"{maker.Name} fez {ItemCatalog.Name(r.Out).ToLowerInvariant()} {Qualities.Name(q)}!", MessageKind.Work, null, v);
                }
            }
            em.SetComponentData(v, new CraftBag());
            CraftDone(bag.Order, task.Index);
            FireSpells.Made(em, task.Entity);
            Deeds.Add(em, v, DeedKind.Crafted);
            if (em.HasComponent<Machine>(task.Entity))
            {
                Machine machine = em.GetComponentData<Machine>(task.Entity);
                machine.Produced++;
                em.SetComponentData(task.Entity, machine);
            }
            GainExperience(v);
            ReleaseAll(v);
            Begin(v, new VillagerTask { Kind = TaskKind.Haul, Step = 2 }, "guardando " + ItemCatalog.Name(r.Out).ToLowerInvariant());
        }

        /// <summary>Ofícios (lote 1): cada peça feita sorteia a qualidade pelo nível de quem fez
        /// (hash de quem, do dia e da contagem de peças dele: não mexe no sorteio de ninguém) e,
        /// sendo notável, vira registro com a autoria no estoque do assentamento de quem fez.</summary>
        void MakePieces(Entity v, in RecipeDef r, int made)
        {
            EntityManager em = EntityManager;
            if (!CraftQualities.Applies(r)) return;
            Villager maker = em.GetComponentData<Villager>(v);
            Entity home = HomeOf(v);
            if (home == Entity.Null) home = Settlements.Village(em);
            int level = Professions.Level(maker.Experience);
            int day = (int)(_now / WorldTime.DayLength) + 1;
            int crafted = Deeds.Count(em, v, DeedKind.Crafted);
            for (int n = 0; n < made; n++)
            {
                CraftQuality q = CraftQualities.Roll(level, CraftQualities.RollOf(maker.Id, day, crafted * 16 + n));
                if (!CraftQualities.Notable(r.Out, q)) continue;
                Piece piece = Pieces.Made(maker, r.Out, q);
                Pieces.Add(em, home, piece);
                if (q >= CraftQuality.Rare)
                    ColonyLog.Post(em, $"{maker.Name} fez {Pieces.Describe(piece)}!", MessageKind.Work, null, v);
            }
        }

        void CraftDone(Entity order, int recipe)
        {
            EntityManager em = EntityManager;
            if (!em.Exists(order)) return;
            ProductionOrder o = em.GetComponentData<ProductionOrder>(order);
            o.Made++;
            o.Assigned = math.max(0, o.Assigned - 1);
            if (o.Mode == OrderMode.Once && o.Made >= o.Amount)
            {
                o.Finished = true;
                if (!o.Automatic) ColonyLog.Post(em, $"Pedido pronto: {Recipes.All[recipe].Name} ×{o.Made}.", MessageKind.Work);
            }
            em.SetComponentData(order, o);
        }

        void CraftReleased(Entity order)
        {
            if (!EntityManager.Exists(order)) return;
            ProductionOrder o = EntityManager.GetComponentData<ProductionOrder>(order);
            o.Assigned = math.max(0, o.Assigned - 1);
            EntityManager.SetComponentData(order, o);
        }

        void CraftFailed(Entity v, in VillagerTask task)
        {
            EntityManager em = EntityManager;
            CraftBag bag = em.GetComponentData<CraftBag>(v);
            int3 at = em.GetComponentData<VillagerBody>(v).Feet;
            StockpileOps.Drop(em, bag.A, bag.NA, at, FlowCause.Moved);
            StockpileOps.Drop(em, bag.B, bag.NB, at, FlowCause.Moved);
            StockpileOps.Drop(em, Item.Flask, bag.NC, at, FlowCause.Moved);
            em.SetComponentData(v, new CraftBag());
            CraftReleased(bag.Order);
        }

        /// <summary>
        /// Hands production orders to qualified villagers' queues. An order waits, with the reason
        /// shown, when nobody has the profession, its station is missing, or inputs are short; a
        /// missing input that can be made gets an automatic order of its own.
        /// </summary>
        readonly Dictionary<Profession, List<(Entity Who, Villager Data)>> _byTrade = new Dictionary<Profession, List<(Entity, Villager)>>();

        void ScheduleOrders()
        {
            EntityManager em = EntityManager;
            RequestBuildingMaterials();
            RequestTea();
            if (_orders.IsEmpty) return;
            // In list order: urgent first, then as the player arranged them, so inputs are
            // reserved for the first ones first.
            _availableStations.Clear();
            using (var stations = _objects.ToEntityArray(Allocator.Temp))
                foreach (var station in stations)
                {
                    var part = em.GetComponentData<MechanicalPart>(station);
                    if (MechanicsSystem.IsBuilt(em, station)) _availableStations.Add((part.Kind, part.OwnerId));
                }
            List<Entity> orders = ProductionApi.InOrder(em);
            // Quem trabalha em quê, separado uma vez: cada pedido só olha os do ofício dele.
            foreach (List<(Entity, Villager)> few in _byTrade.Values) few.Clear();
            using (NativeArray<Entity> villagers = _villagers.ToEntityArray(Allocator.Temp))
                foreach (Entity v in villagers)
                {
                    Villager who = em.GetComponentData<Villager>(v);
                    if (who.IsTrader || who.Retired) continue;
                    if (!_byTrade.TryGetValue(who.Profession, out var list)) _byTrade[who.Profession] = list = new List<(Entity, Villager)>();
                    list.Add((v, who));
                }
            foreach (Entity e in orders)
            {
                ProductionOrder o = em.GetComponentData<ProductionOrder>(e);
                if (o.Finished)
                {
                    if (o.Automatic && o.Assigned == 0) em.DestroyEntity(e);
                    continue;
                }
                RecipeDef r = Heat.AnyStation(em, Recipes.All[o.Recipe]); // H4-6: oficina junto à lava, sem combustível
                // An order is a settlement's: its workers, stations and stock (BASE-3).
                Entity place = OrderPlace(o);
                ColonyStock stock = StockOf(place);
                if (!Recipes.ForVillage(em, o.Recipe))
                {
                    o.Blocked = default;
                    o.Blocked.CopyFromTruncated("receita de outra origem");
                    em.SetComponentData(e, o);
                    continue;
                }
                if (o.Paused)
                {
                    o.Blocked = default;
                    o.Blocked.CopyFromTruncated("pausado");
                    em.SetComponentData(e, o);
                    continue;
                }
                // Ofícios: o pedido reservado espera o escolhido; se ele não pode mais, para com o motivo.
                string unavailable = OrderArtisans.Unavailable(em, o, place, _places.Single);
                if (unavailable != null)
                {
                    if (!o.ArtisanWarned)
                    {
                        o.ArtisanWarned = true;
                        ColonyLog.Post(em, $"Pedido de {r.Name.ToLowerInvariant()} parado: {unavailable}.", MessageKind.Work);
                    }
                    o.Blocked = default;
                    o.Blocked.CopyFromTruncated(unavailable);
                    em.SetComponentData(e, o);
                    continue;
                }
                o.ArtisanWarned = false;
                string blocked = "";
                Entity worker = Entity.Null;
                int shortest = int.MaxValue;
                bool anyQualified = false;
                if (_byTrade.TryGetValue(r.Profession, out var able))
                foreach ((Entity v, Villager villager) in able)
                {
                    if (o.ArtisanId != 0 && villager.Id != o.ArtisanId) continue; // reservado: só ele
                    if (!_places.Single && HomeOf(v) != place) continue;
                    if (Professions.Level(villager.Experience) < r.MinLevel) continue; // not skilled enough yet
                    anyQualified = true;
                    if (!CanUseStation(r.Station, villager.Id)) continue;
                    int length = em.GetBuffer<QueuedCraft>(v).Length;
                    if (length < shortest) { shortest = length; worker = v; }
                }
                if (!anyQualified) blocked = "precisa de " + Professions.Name(r.Profession).ToLowerInvariant();
                else if (!StationExists(r.Station, place)) blocked = "precisa de " + PartCatalog.Name(r.Station);
                else if (!o.Wants(stock)) blocked = "";
                else if (stock.Get(r.In1) < r.N1) { blocked = "esperando " + ItemCatalog.Name(r.In1).ToLowerInvariant(); RequestInput(r.In1, r.N1 - stock.Get(r.In1), o.Urgent, place); }
                else if (r.N2 > 0 && stock.Get(r.In2) < r.N2) { blocked = "esperando " + ItemCatalog.Name(r.In2).ToLowerInvariant(); RequestInput(r.In2, r.N2 - stock.Get(r.In2), o.Urgent, place); }
                // H4-2: a bancada de alquimia sem teto, e o frasco de cada dose.
                else if (r.Station == PartKind.AlchemyBench && !Alchemy.AnyBenchRoofed(em)) blocked = AlchemyRules.NoRoof;
                else if (r.Alchemy && stock.Get(Item.Flask) < r.OutCount) { blocked = AlchemyRules.NoFlask; RequestInput(Item.Flask, r.OutCount - stock.Get(Item.Flask), o.Urgent, place); }
                else if (worker == Entity.Null) blocked = "sem oficina disponível para este profissional";
                else
                {
                    DynamicBuffer<QueuedCraft> queue = em.GetBuffer<QueuedCraft>(worker);
                    if (o.Urgent)
                    {
                        // To the front, behind other urgent jobs already there.
                        int at = 0;
                        while (at < queue.Length && em.Exists(queue[at].Order) && em.GetComponentData<ProductionOrder>(queue[at].Order).Urgent) at++;
                        queue.Insert(at, new QueuedCraft { Order = e, Recipe = o.Recipe });
                    }
                    else queue.Add(new QueuedCraft { Order = e, Recipe = o.Recipe });
                    o.Assigned++;
                    // Reserve the inputs against the next orders this round.
                    ReserveStock(place, r.In1, r.N1);
                    if (r.N2 > 0) ReserveStock(place, r.In2, r.N2);
                    if (r.Alchemy) ReserveStock(place, Item.Flask, r.OutCount);
                }
                o.Blocked = default;
                o.Blocked.CopyFromTruncated(blocked);
                em.SetComponentData(e, o);
            }
        }

        /// <summary>Sites (and objects being built) short of material ask for it: an automatic
        /// order to the profession that makes it, if the colony can make it at all.</summary>
        void RequestBuildingMaterials()
        {
            EntityManager em = EntityManager;
            // By settlement and item: each settlement's sites ask against its own stock (BASE-3).
            var need = new Dictionary<(Entity Place, Item Item), int>();
            var urgent = new HashSet<(Entity, Item)>();
            using (NativeArray<Entity> sites = _sites.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity site in sites)
                {
                    ConstructionSite s = em.GetComponentData<ConstructionSite>(site);
                    if (s.Status == SiteStatus.Complete || s.Draft || s.Paused || s.Builders > 0 || s.Mining) continue;
                    DynamicBuffer<BuildTask> tasks = em.GetBuffer<BuildTask>(site, true);
                    Entity place = tasks.Length > 0 ? _places.Of(tasks[0].Voxel) : _colony;
                    for (int i = 0; i < tasks.Length; i++)
                    {
                        if (tasks[i].Done || !Colony.CostOf(tasks[i].Block, out Item cost)) continue;
                        need.TryGetValue((place, cost), out int n);
                        need[(place, cost)] = n + 1;
                        if (em.HasComponent<WorkFirst>(site)) urgent.Add((place, cost));
                    }
                }
            }
            foreach (var blocksOf in new List<(Entity, Item)>(need.Keys)) need[blocksOf] = BuildCredit.Resources(need[blocksOf]);
            // A confirmed house can commission its furniture while the shell is going up.
            // WindowFittingSystem converts these to ObjectBuild when the house is ready.
            using (var q = Lookup.Of<SiteFixture, ConstructionSite>(em))
            using (var furnished = q.ToEntityArray(Allocator.Temp))
                foreach (Entity site in furnished)
                {
                    var s = em.GetComponentData<ConstructionSite>(site);
                    if (s.Draft || s.Paused) continue;
                    Entity place = em.HasBuffer<BuildTask>(site) && em.GetBuffer<BuildTask>(site, true).Length > 0
                        ? _places.Of(em.GetBuffer<BuildTask>(site, true)[0].Voxel) : _colony;
                    foreach (var f in em.GetBuffer<SiteFixture>(site, true))
                    {
                        var cost = ObjectCosts.For(f.Kind, f.Style);
                        if (em.HasComponent<WorkFirst>(site)) { urgent.Add((place, cost.Cost1)); if (cost.Need2 > 0) urgent.Add((place, cost.Cost2)); }
                        need.TryGetValue((place, cost.Cost1), out int n);
                        need[(place, cost.Cost1)] = n + cost.Need1;
                        if (cost.Need2 <= 0) continue;
                        need.TryGetValue((place, cost.Cost2), out int extra);
                        need[(place, cost.Cost2)] = extra + cost.Need2;
                    }
                }
            using (NativeArray<Entity> objects = _objects.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity o in objects)
                {
                    if (!em.HasComponent<ObjectBuild>(o)) continue;
                    ObjectBuild b = em.GetComponentData<ObjectBuild>(o);
                    if (b.Built) continue;
                    Entity place = _places.Of(em.GetComponentData<MechanicalPart>(o).Anchor);
                    if (em.HasComponent<WorkFirst>(o)) { urgent.Add((place, b.Cost1)); if (b.Need2 > b.Have2) urgent.Add((place, b.Cost2)); }
                    need.TryGetValue((place, b.Cost1), out int n1);
                    need[(place, b.Cost1)] = n1 + b.Need1 - b.Have1;
                    if (b.Need2 > 0)
                    {
                        need.TryGetValue((place, b.Cost2), out int n2);
                        need[(place, b.Cost2)] = n2 + b.Need2 - b.Have2;
                    }
                }
            }
            AddFireNeeds(need); // EXTRA-10
            if (need.Count == 0) return;
            // A finished piece on its way to the warehouse or the installation already exists.
            using (var workers = _villagers.ToEntityArray(Allocator.Temp))
                foreach (Entity worker in workers)
                {
                    var load = Carried(worker);
                    Entity place = HomeOf(worker);
                    if (load.Count > 0 && ItemCatalog.IsFurniture(load.Item) && need.TryGetValue((place, load.Item), out int pending))
                        need[(place, load.Item)] = pending - load.Count;
                }
            foreach (var pair in need)
            {
                int missing = pair.Value - StockOf(pair.Key.Place).Get(pair.Key.Item);
                if (missing > 0) RequestInput(pair.Key.Item, math.min(missing, 24), urgent.Contains(pair.Key), pair.Key.Place);
            }
        }

        /// <summary>While anyone (or any pen) is ill, herbal tea is kept in stock: an automatic order
        /// tops it up to the reserve.</summary>
        void RequestTea()
        {
            EntityManager em = EntityManager;
            int have = _stock.Get(Item.HerbalTea);
            if (have >= IllnessRules.TeaReserve) return;
            bool ill = false;
            using (var q = Lookup.Of<Illness>(em)) ill = !q.IsEmpty;
            if (!ill)
                using (var q = Lookup.Of<Pen>(em))
                using (var pens = q.ToComponentDataArray<Pen>(Allocator.Temp))
                    foreach (Pen p in pens) ill |= p.Sick && _places.Of(p.Centre) == _colony;
            if (ill) RequestInput(Item.HerbalTea, IllnessRules.TeaReserve - have);
        }

        /// <summary>An input is short: an automatic order makes just what is missing. For an urgent
        /// order its inputs are urgent too (only the steps it depends on).</summary>
        void RequestInput(Item item, int missing, bool urgent = false, Entity place = default)
        {
            int recipe = Recipes.Making(item);
            if (recipe < 0 || missing <= 0 || item == Item.MasonBench) return;
            EntityManager em = EntityManager;
            if (place == Entity.Null) place = _colony;
            using NativeArray<Entity> existing = _orders.ToEntityArray(Allocator.Temp);
            foreach (Entity e in existing)
            {
                ProductionOrder o = em.GetComponentData<ProductionOrder>(e);
                if (o.Finished || Recipes.All[o.Recipe].Out != item || OrderPlace(o) != place) continue;
                if (urgent && o.Automatic && !o.Urgent) { o.Urgent = true; em.SetComponentData(e, o); }
                return;
            }
            int batches = (missing + Recipes.All[recipe].OutCount - 1) / Recipes.All[recipe].OutCount;
            Entity made = ProductionApi.AddOrder(em, recipe, OrderMode.Once, batches, automatic: true, settlement: place == _colony ? Entity.Null : place);
            if (urgent) ProductionApi.SetUrgent(em, made, true);
        }

        /// <summary>The settlement an order is for (the village unless it names a live outpost).</summary>
        Entity OrderPlace(in ProductionOrder o) =>
            o.Settlement != Entity.Null && EntityManager.Exists(o.Settlement) && EntityManager.HasComponent<Settlement>(o.Settlement) ? o.Settlement : _colony;

        // ------------------------------------------------------------------ visitors

        /// <summary>A traveller's stay: the stall first, then a stroll; at night the travellers'
        /// bed if there is one; and off again when the time comes, maybe leaving a present.</summary>
        void DoTravel(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            Traveller t = em.GetComponentData<Traveller>(v);
            VillagerBody body = em.GetComponentData<VillagerBody>(v);
            string name = em.GetComponentData<Villager>(v).Name.ToString();
            bool night = _time.IsNight || _time.Hour >= WorldTime.NightStarts - 1f;
            if (body.Sleeping && (!night || t.Leaving || _now >= t.LeaveAt))
            {
                body.Sleeping = false;
                em.SetComponentData(v, body);
            }
            if (t.Leaving || _now >= t.LeaveAt)
            {
                if (!t.Leaving)
                {
                    t.Leaving = true;
                    if (t.Slept && Travellers.Gift(ref _random, out Item gift, out int count))
                    {
                        StockpileOps.Drop(em, gift, count, body.Feet);
                        ColonyLog.Post(em, $"{name} deixou um presente antes de partir: {count} {ItemCatalog.Name(gift).ToLowerInvariant()}.", MessageKind.Trade, body.Feet, v);
                    }
                    em.SetComponentData(v, t);
                    task = new VillagerTask { Kind = TaskKind.Visit };
                }
                if (task.Step < 10)
                {
                    if (!StartWalk(v, t.Exit)) { em.DestroyEntity(v); return; }
                    Next(v, ref task, 10);
                    SetStatus(v, "seguindo viagem");
                    return;
                }
                em.DestroyEntity(v);
                return;
            }
            if (night && t.Bed != Entity.Null && em.Exists(t.Bed) && em.HasComponent<MechanicalPart>(t.Bed))
            {
                MechanicalPart bed = em.GetComponentData<MechanicalPart>(t.Bed);
                PartCatalog.UseInWorld(bed.Kind, bed.Anchor, bed.Orientation, out float3 point, out float heading, out _);
                if (task.Step < 20)
                {
                    if (!StartWalk(v, (int3)math.floor(point)))
                    {
                        t.Bed = Entity.Null; // no way to the bed: they go on tonight instead
                        t.LeaveAt = _now;
                        em.SetComponentData(v, t);
                        return;
                    }
                    task.Entity = t.Bed;
                    Next(v, ref task, 20);
                    SetStatus(v, "indo dormir na cama de viajantes");
                    return;
                }
                body.Sleeping = true;
                body.Position = point;
                body.Heading = heading;
                em.SetComponentData(v, body);
                if (!t.Slept)
                {
                    t.Slept = true;
                    em.SetComponentData(v, t);
                }
                SetStatus(v, "dormindo na cama de viajantes");
                return;
            }
            if (!t.Shopped)
            {
                Entity stall = Travellers.StallWithGoods(em, out int3 at, out int3 front);
                if (stall != Entity.Null && task.Step < 30)
                {
                    if (!Nav.TryStandNear(ref _w, front.xz, front.y, 3, out int3 spot) || !StartWalk(v, spot))
                    {
                        t.Shopped = true;
                        em.SetComponentData(v, t);
                        return;
                    }
                    Next(v, ref task, 30);
                    SetStatus(v, "indo à barraca de venda");
                    return;
                }
                if (stall != Entity.Null)
                {
                    Face(v, at);
                    int paid = Travellers.Buy(em, stall, out FixedString128Bytes bought);
                    if (paid > 0)
                    {
                        ColonyLog.Post(em, $"{name} comprou {bought} na barraca (+{paid} moedas).", MessageKind.Trade, at, v);
                        Balloons.Cue(em, v, BalloonCueKind.Sale, paid);
                    }
                }
                t.Shopped = true;
                em.SetComponentData(v, t);
                Finish(v);
                return;
            }
            // A stroll round the village until it is time to go.
            if (task.Step < 40)
            {
                int3 banner = em.GetComponentData<ColonyBanner>(_colony).Cell;
                int2 around = banner.xz + new int2(_random.NextInt(-8, 9), _random.NextInt(-8, 9));
                if (!Nav.TryStandNear(ref _w, around, banner.y, 4, out int3 spot) || !StartWalk(v, spot)) { Next(v, ref task, 40, 3f); return; }
                Next(v, ref task, 40, 4f);
                SetStatus(v, "passeando pela vila");
                return;
            }
            task.Timer -= _dt;
            if (task.Timer > 0f) { em.SetComponentData(v, task); return; }
            Finish(v);
        }

        void Visit(Entity v)
        {
            Begin(v, new VillagerTask { Kind = TaskKind.Visit }, "visitando");
        }

        void DoVisit(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (em.HasComponent<Traveller>(v)) { DoTravel(v, task); return; }
            if (em.HasComponent<TownFigurant>(v)) { DoFigurant(v, task); return; } // H3-2
            if (Envoys.Is(em, v)) { DoEnvoy(v, task); return; } // H3-2: o enviado vizinho no estandarte
            if (!em.HasComponent<TraderVisit>(v)) { Finish(v); return; }
            TraderVisit visit = em.GetComponentData<TraderVisit>(v);
            if (visit.Leaving)
            {
                if (task.Step < 10)
                {
                    if (!StartWalk(v, visit.Exit)) { em.DestroyEntity(v); return; }
                    Next(v, ref task, 10);
                    SetStatus(v, "voltando para casa");
                    return;
                }
                em.DestroyEntity(v);
                return;
            }
            if (task.Step == 0)
            {
                int3 banner = em.GetComponentData<ColonyBanner>(_colony).Cell;
                if (!Nav.TryStandNear(ref _w, banner.xz + new int2(-2, 2), banner.y, 4, out int3 spot) || !StartWalk(v, spot))
                {
                    visit.Leaving = true;
                    em.SetComponentData(v, visit);
                    return;
                }
                Next(v, ref task, 1);
                SetStatus(v, "a caminho da vila");
                return;
            }
            if (!visit.Arrived)
            {
                visit.Arrived = true;
                em.SetComponentData(v, visit);
                string town = em.Exists(visit.Town) ? em.GetComponentData<Town>(visit.Town).Name.ToString() : "longe";
                ColonyLog.Post(em, $"Chegou um comerciante de {town}.", MessageKind.Trade, em.GetComponentData<VillagerBody>(v).Feet, v, MessageCue.Trader);
            }
            SetStatus(v, "negociando");
            Face(v, em.GetComponentData<ColonyBanner>(_colony).Cell);
        }
    }
}
