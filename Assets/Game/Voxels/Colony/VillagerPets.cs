using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// EXTRA-3 do lado dos aldeões, sempre a pé: adotar (pegar a comida no estoque, ir até o bicho,
    /// tentar), levar a comida do mascote, e brincar com ele no lazer.
    /// </summary>
    public partial class VillagerSystem
    {
        /// <summary>VillagerTask.Block de uma tarefa Tame que é adoção de mascote (o caminho de domar).</summary>
        const ushort AdoptTask = 1;

        /// <summary>Um bicho esperando este aldeão para ser adotado: ele busca a comida e vai.</summary>
        bool TryAdoptPet(Entity v)
        {
            EntityManager em = EntityManager;
            int me = em.GetComponentData<Villager>(v).Id;
            Carrying held = Carried(v);
            using var q = em.CreateEntityQuery(typeof(WildAnimal));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                WildAnimal a = em.GetComponentData<WildAnimal>(e);
                if (a.AdoptBy != me || a.Tamed || !a.Taming || a.Health <= 0f) continue;
                PetSpecies s = PetRules.For(a);
                if (s == null) { Pets.CancelAdopt(em, e); continue; }
                if (_objectUse.TryGetValue(e, out Entity other) && em.Exists(other) && other != v) continue;
                int3 cell = (int3)math.floor(a.Position + new float3(0f, 0.01f, 0f));
                // A comida já na mão (a adoção salva no meio) serve; outra coisa na mão, primeiro ao estoque.
                Item food = held.Item;
                bool inHand = held.Count > 0 && Pets.Eats(s, held.Item);
                if (held.Count > 0 && !inHand) return false;
                if (!inHand && !Pets.FoodIn(s, StockOf(HomeOf(v)), out food))
                {
                    Pets.CancelAdopt(em, e);
                    ColonyLog.Post(em, $"{em.GetComponentData<Villager>(v).Name} desistiu de adotar {s.OneOf}. {Pets.NoFood(s)}", MessageKind.Villager, cell, v);
                    continue;
                }
                if (Unreachable(cell))
                {
                    Pets.CancelAdopt(em, e);
                    ColonyLog.Post(em, $"{em.GetComponentData<Villager>(v).Name} desistiu de adotar {s.OneOf} porque não há caminho até lá.", MessageKind.Villager, cell, v);
                    continue;
                }
                _objectUse[e] = v;
                Begin(v, new VillagerTask { Kind = TaskKind.Tame, Block = AdoptTask, Entity = e, Target = cell, Item = food }, $"indo adotar {s.OneOf}");
                return true;
            }
            return false;
        }

        /// <summary>A adoção, passo a passo: 1 comida do estoque na mão, a pé até o bicho (que fica
        /// manso enquanto a comida está perto: o "isca" do domar), as tentativas da espécie. A comida só
        /// se gasta no acerto; falhando todas, o bicho foge e a comida volta ao estoque com o aldeão.</summary>
        void DoAdopt(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (!em.HasComponent<WildAnimal>(task.Entity)) { Finish(v); return; }
            WildAnimal a = em.GetComponentData<WildAnimal>(task.Entity);
            Villager who = em.GetComponentData<Villager>(v);
            PetSpecies s = PetRules.For(a);
            if (a.Tamed || !a.Taming || a.AdoptBy != who.Id || a.Health <= 0f || s == null) { Finish(v); return; }
            if (task.Step < 2)
            {
                if (!Fetch(v, ref task, task.Item, 1)) return;
                task.Extra = new int3((int)_now, 0, 0);
                Next(v, ref task, 2, s.AdoptSeconds);
                SetStatus(v, "levando comida ao bicho");
                return;
            }
            Carrying food = Carried(v);
            if (food.Item != task.Item || food.Count < 1) { Finish(v); return; }
            int3 cell = (int3)math.floor(a.Position + new float3(0f, 0.01f, 0f));
            if (math.distancesq(em.GetComponentData<VillagerBody>(v).Position, a.Position) > 9f)
            {
                if (_now - task.Extra.x > PetRules.GiveUpSeconds || ++task.Index > 8)
                {
                    Pets.CancelAdopt(em, task.Entity);
                    Fail(v, cell, "o bicho foi para longe demais");
                    return;
                }
                if (Nav.Expansions > PathBudget) return;
                if (!StartWalk(v, cell))
                {
                    Pets.CancelAdopt(em, task.Entity);
                    Fail(v, cell, "não há caminho até o bicho");
                    return;
                }
                task.Target = cell;
                Begin(v, task, "levando comida ao bicho");
                return;
            }
            if (!Work(v, ref task, cell)) return;
            int attempt = a.AdoptTry + 1;
            if (Pets.AdoptRoll(task.Entity, who.Id, attempt, _time.Day, s.AdoptChance))
            {
                SetCarried(v, food.Item, food.Count - 1);
                Pets.Bond(em, task.Entity, v, _time.Day);
                Finish(v);
                return;
            }
            a.AdoptTry = (byte)attempt; // no bicho: a tentativa vai no save
            em.SetComponentData(task.Entity, a);
            if (attempt >= s.AdoptTries)
            {
                Pets.Refused(em, task.Entity, em.GetComponentData<VillagerBody>(v).Position);
                ColonyLog.Post(em, $"{who.Name} tentou {s.AdoptTries} vezes, mas {s.The} fugiu.", MessageKind.Villager, cell, v);
                Finish(v);
                return;
            }
            task.Timer = s.AdoptSeconds;
            Begin(v, task, $"tentando adotar {s.OneOf}, tentativa {attempt + 1} de {s.AdoptTries}");
        }

        /// <summary>O mascote com fome: o dono leva a comida dele do estoque (com o dono fora, o
        /// parceiro); é a tarefa de levar a carne ao lobo de guarda, com a comida da espécie.</summary>
        bool TryFeedPet(Entity v)
        {
            EntityManager em = EntityManager;
            int me = em.GetComponentData<Villager>(v).Id;
            int partner = em.HasComponent<Family>(v) ? em.GetComponentData<Family>(v).PartnerId : 0;
            using var q = em.CreateEntityQuery(typeof(WildAnimal));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                WildAnimal a = em.GetComponentData<WildAnimal>(e);
                if (!Pets.IsPet(a) || a.Aboard || !Pets.Hungry(a, _time.Day)) continue;
                bool mine = a.KeeperId == me;
                if (!mine)
                {
                    if (partner == 0 || a.KeeperId != partner) continue;
                    Entity owner = a.Owner != Entity.Null && em.Exists(a.Owner) ? a.Owner : ColonyLog.Find(em, partner);
                    bool away = owner == Entity.Null || em.HasComponent<Away>(owner) || em.HasComponent<Travelling>(owner) || em.HasComponent<Captive>(owner);
                    if (!away) continue;
                }
                PetSpecies s = Pets.SpeciesOf(a);
                if (s == null || !Pets.FoodIn(s, StockOf(HomeOf(v)), out Item food)) continue;
                if (_objectUse.TryGetValue(e, out Entity other) && em.Exists(other) && other != v) continue;
                int3 cell = (int3)math.floor(a.Position + new float3(0f, 0.01f, 0f));
                if (Unreachable(cell)) continue;
                _objectUse[e] = v;
                Begin(v, new VillagerTask { Kind = TaskKind.TendWolf, Entity = e, Target = cell, Item = food, Count = 1 }, "levando comida ao mascote");
                return true;
            }
            return false;
        }

        /// <summary>No lazer: o dono, ou um filho dele, vai até o mascote e brinca (uma vez a cada
        /// meio dia, o tempo do pensamento).</summary>
        bool TryPlayWithPet(Entity v)
        {
            EntityManager em = EntityManager;
            if (!em.HasBuffer<Thought>(v) || Thoughts.Has(em.GetBuffer<Thought>(v), ThoughtKind.PlayedWithPet)) return false;
            int me = em.GetComponentData<Villager>(v).Id;
            VillagerLife life = em.HasComponent<VillagerLife>(v) ? em.GetComponentData<VillagerLife>(v) : default;
            float3 at = em.GetComponentData<VillagerBody>(v).Position;
            using var q = em.CreateEntityQuery(typeof(WildAnimal));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                WildAnimal a = em.GetComponentData<WildAnimal>(e);
                if (!Pets.IsPet(a) || a.Aboard || a.PlayBy != 0 || a.PetState == (byte)PetState.Flee) continue;
                bool ours = a.KeeperId == me || (a.KeeperId != 0 && (a.KeeperId == life.ParentA || a.KeeperId == life.ParentB));
                if (!ours || math.distance(a.Position, at) > 30f) continue;
                int3 pet = (int3)math.floor(a.Position + new float3(0f, 0.01f, 0f));
                if (!Nav.TryStandNear(ref _w, pet.xz + new int2(PetRules.PlayGap, 0), pet.y, 1, out int3 spot)
                    || math.lengthsq(spot.xz - pet.xz) < PetRules.PlayGap * PetRules.PlayGap || !StartWalk(v, spot)) continue;
                a.PlayBy = me;
                a.PetState = (byte)PetState.Play;
                em.SetComponentData(e, a);
                Begin(v, new VillagerTask { Kind = TaskKind.Leisure, Index = Leisure.PetPlay, Entity = e, Target = pet, Timer = PetRules.PlaySeconds },
                    $"brincando com {Pets.NameOf(a)}");
                return true;
            }
            return false;
        }

        /// <summary>Brincando: sentado no chão diante do mascote, o tempo da brincadeira; no fim o pensamento.</summary>
        void DoPlayWithPet(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            int me = em.GetComponentData<Villager>(v).Id;
            if (!em.HasComponent<WildAnimal>(task.Entity)) { Finish(v); return; }
            WildAnimal a = em.GetComponentData<WildAnimal>(task.Entity);
            VillagerBody body = em.GetComponentData<VillagerBody>(v);
            if (!Pets.IsPet(a) || a.PlayBy != me || math.distance(a.Position.xz, body.Position.xz) > PetRules.PlayGap + 1.5f)
            {
                if (Pets.IsPet(a) && a.PlayBy == me) { a.PlayBy = 0; em.SetComponentData(task.Entity, a); }
                Finish(v);
                return;
            }
            Face(v, (int3)math.floor(a.Position + new float3(0f, 0.01f, 0f)));
            body = em.GetComponentData<VillagerBody>(v);
            body.Working = true;
            em.SetComponentData(v, body);
            task.Timer -= _dt;
            em.SetComponentData(v, task);
            if (task.Timer > 0f) return;
            Pets.Played(em, v, task.Entity, _now);
            a.PlayBy = 0;
            a.PetState = (byte)PetState.Follow;
            em.SetComponentData(task.Entity, a);
            Finish(v);
        }
    }
}
