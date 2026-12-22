using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>EXTRA-3: as espécies de mascote, cada uma uma linha de <see cref="PetRules.Species"/>.
    /// Salvo pelo número (no <see cref="WildAnimal.Pet"/>): novas no fim.</summary>
    public enum PetSpeciesId : byte { None = 0, Rabbit = 1, SnowHare = 2, Wolf = 3, Fox = 4, WildCat = 5 }

    /// <summary>Quem pode adotar uma espécie.</summary>
    public enum PetAdopter : byte { AnyAdult, Trapper }

    /// <summary>O que o mascote come (e o que o adotante leva na mão).</summary>
    public enum PetFood : byte { Vegetal, Meat }

    /// <summary>O que o mascote está fazendo (salvo pelo número).</summary>
    public enum PetState : byte { Follow, Wait, Sleep, Play, Flee, Home, Hunt, Aboard }

    /// <summary>Uma linha da tabela de espécies: tudo o que muda de um bicho para outro. Uma espécie
    /// nova é uma linha nova aqui (e a arte); nenhum outro lugar pergunta "é coelho?".</summary>
    public sealed class PetSpecies
    {
        public PetSpeciesId Id;
        /// <summary>O nome do bicho na ficha ("coelho").</summary>
        public string Name;
        /// <summary>Ligada: tem modelo hoje. Desligada: a linha espera a arte (e o bicho selvagem) do Astra.</summary>
        public bool On;
        /// <summary>De que bicho selvagem vem: o tipo e a variante (<see cref="FaunaVariant"/>); AnyVariant aceita todas.</summary>
        public WildAnimalKind From;
        public byte Variant;
        public bool AnyVariant;
        public PetFood Food;
        public int EatEveryDays;
        /// <summary>Passo (blocos/s) ao seguir; e a distância que guarda do dono (o corpo dele).</summary>
        public float Speed, Gap;
        /// <summary>O que dá ao dono: o pensamento de brincar, o sono a mais com ele ao lado da cama, os dias a menos de luto.</summary>
        public sbyte PlayMood;
        public float SleepBonus, MourningCutDays;
        /// <summary>A adoção: cada tentativa (segundos), a chance dela e quantas antes de o bicho fugir.</summary>
        public float AdoptSeconds, AdoptChance;
        public int AdoptTries;
        public PetAdopter Adopter;
        /// <summary>O nível de ofício que o adotante precisa (só para quem não é "qualquer adulto").</summary>
        public int AdopterLevel;
        public int PerOwner;
        /// <summary>Foge de ameaça; é presa do lobo selvagem; luta como o lobo domado (GuardWolves.Fight);
        /// vai junto do dono à caça; come da presa abatida.</summary>
        public bool Flees, Prey, Fights, JoinsHunt, EatsKill;
        /// <summary>A chave da arte (o retrato e o desenho do bicho).</summary>
        public string Art;
    }

    /// <summary>Os números do mascote (EXTRA-3). Todos de teste, à espera do balanceamento com o Felipe.</summary>
    public static class PetRules
    {
        /// <summary>A tabela de espécies, na ordem do <see cref="PetSpeciesId"/> (a linha N é o id N).</summary>
        public static readonly PetSpecies[] Species =
        {
            new PetSpecies
            {
                Id = PetSpeciesId.Rabbit, Name = "coelho", On = true, From = WildAnimalKind.Rabbit, Variant = FaunaVariant.Normal,
                Food = PetFood.Vegetal, EatEveryDays = 2, Speed = 2.6f, Gap = 1.5f,
                PlayMood = PetRules.PlayMood, SleepBonus = 0.10f, MourningCutDays = 1f,
                AdoptSeconds = 10f, AdoptChance = 0.5f, AdoptTries = 3, Adopter = PetAdopter.AnyAdult, PerOwner = 1,
                Flees = true, Prey = true, Art = "rabbit",
            },
            new PetSpecies
            {
                // H4-3: a lebre-das-neves do maciço (o modelo do coelho, como no mato).
                Id = PetSpeciesId.SnowHare, Name = "lebre-das-neves", On = true, From = WildAnimalKind.Rabbit, Variant = FaunaVariant.Snow,
                Food = PetFood.Vegetal, EatEveryDays = 2, Speed = 2.8f, Gap = 1.5f,
                PlayMood = PetRules.PlayMood, SleepBonus = 0.10f, MourningCutDays = 1f,
                AdoptSeconds = 10f, AdoptChance = 0.4f, AdoptTries = 3, Adopter = PetAdopter.AnyAdult, PerOwner = 1,
                Flees = true, Prey = true, Art = "rabbit",
            },
            new PetSpecies
            {
                // O lobo do Caçador: domado pelo caminho de domar (TaskKind.Tame, 1 carne), até 3 por caçador.
                Id = PetSpeciesId.Wolf, Name = "lobo", On = true, From = WildAnimalKind.Wolf, AnyVariant = true,
                Food = PetFood.Meat, EatEveryDays = 1, Speed = 3f, Gap = 2f,
                PlayMood = PetRules.PlayMood, SleepBonus = 0.10f, MourningCutDays = 1f,
                AdoptSeconds = 6f, AdoptChance = 1f, AdoptTries = 1, Adopter = PetAdopter.Trapper, AdopterLevel = 2, PerOwner = 3,
                Fights = true, JoinsHunt = true, EatsKill = true, Art = "wolf",
            },
            new PetSpecies
            {
                // Desligada: espera o modelo da raposa e a raposa selvagem (WildAnimalKind novo) do Astra.
                Id = PetSpeciesId.Fox, Name = "raposa", On = false, From = WildAnimalKind.Rabbit, Variant = 255,
                Food = PetFood.Meat, EatEveryDays = 2, Speed = 3f, Gap = 1.5f,
                PlayMood = PetRules.PlayMood, SleepBonus = 0.10f, MourningCutDays = 1f,
                AdoptSeconds = 10f, AdoptChance = 0.35f, AdoptTries = 3, Adopter = PetAdopter.AnyAdult, PerOwner = 1,
                Flees = true, Prey = true, Art = "fox",
            },
            new PetSpecies
            {
                // Desligada: espera o modelo do gato-do-mato e o bicho selvagem do Astra.
                Id = PetSpeciesId.WildCat, Name = "gato-do-mato", On = false, From = WildAnimalKind.Rabbit, Variant = 255,
                Food = PetFood.Meat, EatEveryDays = 2, Speed = 2.8f, Gap = 1.5f,
                PlayMood = PetRules.PlayMood, SleepBonus = 0.10f, MourningCutDays = 1f,
                AdoptSeconds = 10f, AdoptChance = 0.3f, AdoptTries = 3, Adopter = PetAdopter.AnyAdult, PerOwner = 1,
                Flees = true, Prey = true, Art = "wildcat",
            },
        };

        /// <summary>"Brincou com o mascote" (meio dia); era +4 só por estar perto.</summary>
        public const sbyte PlayMood = 6;
        public const float WorkWait = 6f;
        public const float PlaySeconds = 20f;
        /// <summary>A que distância do mascote quem brinca senta.</summary>
        public const int PlayGap = 2;
        public const float SleepNear = 2f;
        public const int LeaveAfterDays = 3;
        public const float FleeReach = 12f;
        /// <summary>O adotante que não alcança o bicho em tanto tempo desiste (a comida volta ao estoque).</summary>
        public const float GiveUpSeconds = 30f;
        /// <summary>Até onde se procura o bicho a adotar a partir de quem vai adotar.</summary>
        public const float AdoptSight = 40f;
        /// <summary>Junto do dono a tanto quando ele entra na estrada (BASE-2): vai na viagem com ele.</summary>
        public const float BoardReach = 4f;
        /// <summary>Longe do dono (blocos), corre: o passo vezes RunFactor; fugindo, FleeFactor.</summary>
        public const float FarFollow = 4f, RunFactor = 1.5f, FleeFactor = 1.6f;
        /// <summary>A defesa do mascote contra os golpes (a do lobo).</summary>
        public const float Defense = 0.5f;
        public const float HealPerDay = 0.15f;
        /// <summary>A conta de cada mascote (ameaça, cama, caminho) roda a cada tanto (segundos).</summary>
        public const float ThinkEvery = 1f;

        // A caça com os lobos do Caçador (decisão de 22/12). VALORES DE TESTE: "depois vemos os números".
        /// <summary>Cada lobo junto do caçador: o arco alcança tantos blocos a mais...</summary>
        public const float HuntReachPerWolf = 2f;
        /// <summary>...e a mira leva esta fração a menos.</summary>
        public const float HuntAimCutPerWolf = 0.10f;
        public const int HuntWolvesMost = 3;
        /// <summary>Um lobo a até tanto do caçador conta como junto dele.</summary>
        public const float HuntWolfNear = 8f;
        /// <summary>A presa que revida (lobo selvagem) a até tanto do lobo: ele vai a ela.</summary>
        public const float HuntCharge = 6f;
        /// <summary>A mira do caçador (s), como era.</summary>
        public const float HuntAim = 0.8f;

        /// <summary>Os nomes (sem repetir na vila enquanto houver livre).</summary>
        public static readonly string[] Names =
        {
            "Pipoca", "Algodão", "Biscoito", "Bolota", "Pingo", "Farofa", "Nuvem", "Paçoca", "Tico", "Mel",
            "Fubá", "Canela", "Trufa", "Pitoco", "Quindim", "Cocada", "Pudim", "Fumaça", "Brisa", "Tapioca",
            "Jujuba", "Pururuca", "Cacau", "Bento", "Chico", "Lua", "Faísca", "Graveto", "Pantufa", "Feijão",
        };

        /// <summary>A comida vegetal (fruta, legume ou grão); o adotante leva a mais barata que houver.</summary>
        public static readonly Item[] Vegetal = { Item.Grain, Item.Turnip, Item.Carrot, Item.Corn, Item.Berries, Item.Apple, Item.Orange, Item.Pumpkin };

        public static PetSpecies Of(byte id) => id > 0 && id <= Species.Length ? Species[id - 1] : null;
        public static PetSpecies Of(PetSpeciesId id) => Of((byte)id);

        /// <summary>A espécie ligada que vem deste bicho selvagem (null: nenhuma).</summary>
        public static PetSpecies For(in WildAnimal a)
        {
            foreach (PetSpecies s in Species)
                if (s.On && s.From == a.Kind && (s.AnyVariant || s.Variant == a.Variant)) return s;
            return null;
        }

        public static int HuntWolves(int wolves) => math.clamp(wolves, 0, HuntWolvesMost);
        public static float HuntReach(int wolves) => HuntWolves(wolves) * HuntReachPerWolf;
        public static float HuntAimSeconds(int wolves) => HuntAim * (1f - HuntWolves(wolves) * HuntAimCutPerWolf);
    }

    /// <summary>No dono, posto em dia a cada segundo pela conta dos mascotes (não é salvo): o sono a mais
    /// com o mascote ao lado da cama, os dias a menos de luto, os lobos junto dele na caça.</summary>
    public struct PetBond : IComponentData
    {
        public byte Count;
        public float SleepBonus;
        public float MourningCut;
        public byte HuntWolves;
    }

    /// <summary>What the trapper does with a catch: let it go (the default) or, only if the player
    /// says so, meat. EXTRA-3: o laço não dá mais mascote.</summary>
    public enum CatchPolicy : byte { Release, Meat }

    public struct TrapperRules : IComponentData
    {
        public CatchPolicy Policy;

        public static CatchPolicy Of(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(TrapperRules));
            return q.IsEmpty ? CatchPolicy.Release : q.GetSingleton<TrapperRules>().Policy;
        }

        public static void Set(EntityManager em, CatchPolicy policy)
        {
            Entity colony = Colony.Ensure(em);
            if (em.HasComponent<TrapperRules>(colony)) em.SetComponentData(colony, new TrapperRules { Policy = policy });
            else em.AddComponentData(colony, new TrapperRules { Policy = policy });
        }
    }

    /// <summary>
    /// EXTRA-3 · o mascote é um bicho de verdade: um <see cref="WildAnimal"/> domado (Tamed, KeeperId
    /// = o dono, Pet = a espécie), no mesmo movimento da fauna (o passo do WildMovementJob: degrau
    /// de 2, nunca salto). Adotado a pé com comida na mão, segue o dono, espera enquanto ele trabalha,
    /// deita ao lado da cama, brinca no lazer, come o que o dono leva, foge do perigo e pode morrer;
    /// sem dono passa ao parceiro ou a um filho, senão vai embora em 3 dias.
    /// </summary>
    public static class Pets
    {
        public static bool IsPet(in WildAnimal a) => a.Pet != 0 && a.Tamed && a.Health > 0f;

        public static PetSpecies SpeciesOf(in WildAnimal a) => PetRules.Of(a.Pet);

        /// <summary>Um mascote que luta (o lobo do Caçador), pela regra de luta do lobo domado.</summary>
        public static bool Fights(in WildAnimal a) => IsPet(a) && !a.Aboard && PetRules.Of(a.Pet)?.Fights == true;

        public static string NameOf(in WildAnimal a) => a.PetName > 0 && a.PetName <= PetRules.Names.Length ? PetRules.Names[a.PetName - 1] : "";

        static int Today(EntityManager em) => em.GetComponentData<WorldTime>(Colony.Ensure(em)).Day;
        static double Now(EntityManager em) => em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;

        /// <summary>Os mascotes de um dono (vivos).</summary>
        public static void Of(EntityManager em, int ownerId, List<Entity> pets)
        {
            pets.Clear();
            if (ownerId == 0) return;
            using var q = em.CreateEntityQuery(typeof(WildAnimal));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                WildAnimal a = em.GetComponentData<WildAnimal>(e);
                if (IsPet(a) && a.KeeperId == ownerId) pets.Add(e);
            }
        }

        public static int Count(EntityManager em, int ownerId, PetSpeciesId species = PetSpeciesId.None)
        {
            if (ownerId == 0) return 0;
            int n = 0;
            using var q = em.CreateEntityQuery(typeof(WildAnimal));
            using var all = q.ToComponentDataArray<WildAnimal>(Allocator.Temp);
            foreach (WildAnimal a in all)
                if (IsPet(a) && a.KeeperId == ownerId && (species == PetSpeciesId.None || a.Pet == (byte)species)) n++;
            return n;
        }

        /// <summary>O primeiro mascote de um dono (Null: nenhum).</summary>
        public static Entity PetOf(EntityManager em, int ownerId)
        {
            var pets = new List<Entity>();
            Of(em, ownerId, pets);
            return pets.Count > 0 ? pets[0] : Entity.Null;
        }

        // ------------------------------------------------------------------ fome

        public static bool Hungry(in WildAnimal a, int today) => today - a.FedDay >= (PetRules.Of(a.Pet)?.EatEveryDays ?? 2);

        /// <summary>Dias até a próxima refeição (0 ou menos: com fome).</summary>
        public static int DaysToEat(in WildAnimal a, int today) => a.FedDay + (PetRules.Of(a.Pet)?.EatEveryDays ?? 2) - today;

        /// <summary>Dias com fome até hoje (0: não está).</summary>
        public static int HungryDays(in WildAnimal a, int today) => math.max(0, -DaysToEat(a, today) + 1);

        /// <summary>O que o mascote come, em ordem: a carne, ou a comida vegetal mais barata que houver no estoque.</summary>
        public static bool FoodIn(PetSpecies s, in ColonyStock stock, out Item food)
        {
            food = Item.Meat;
            if (s.Food == PetFood.Meat) return stock.Get(Item.Meat) > 0;
            int best = int.MaxValue;
            bool found = false;
            foreach (Item item in PetRules.Vegetal)
            {
                if (stock.Get(item) <= 0) continue;
                int value = ItemCatalog.Value(item);
                if (value < best) { best = value; food = item; found = true; }
            }
            return found;
        }

        /// <summary>Esta comida serve à espécie?</summary>
        public static bool Eats(PetSpecies s, Item item) =>
            s.Food == PetFood.Meat ? item == Item.Meat : System.Array.IndexOf(PetRules.Vegetal, item) >= 0;

        public static string FoodName(PetSpecies s) => s.Food == PetFood.Meat ? "1 carne" : "1 comida vegetal";

        // ------------------------------------------------------------------ adotar

        static bool Candidate(in WildAnimal a, PetSpecies s) =>
            !a.Tamed && !a.Taming && !a.Marked && a.Health > 0f && a.Pet == 0 && a.Kind == s.From && (s.AnyVariant || a.Variant == s.Variant);

        /// <summary>Por que este aldeão não pode adotar um desta espécie agora (null: pode); o bicho
        /// selvagem mais perto dele, se houver.</summary>
        public static string AdoptBlocked(EntityManager em, Entity v, PetSpeciesId species, out Entity animal, Entity only = default)
        {
            animal = Entity.Null;
            PetSpecies s = PetRules.Of(species);
            if (s == null || !s.On) return "sem arte ainda";
            if (!em.HasComponent<Villager>(v)) return "sem dono";
            Villager who = em.GetComponentData<Villager>(v);
            if (em.HasComponent<Child>(v)) return "criança não adota";
            if (who.IsTrader) return "não mora aqui";
            if (s.Adopter == PetAdopter.Trapper)
            {
                if (who.Profession != Profession.Trapper) return "só o caçador";
                if (Professions.Level(who.Experience) < s.AdopterLevel) return $"caçador de nível {s.AdopterLevel}";
            }
            int have = Count(em, who.Id, species);
            if (have >= s.PerOwner) return s.PerOwner == 1 ? "já tem mascote" : $"já tem {s.PerOwner}";
            if (s.PerOwner == 1 && Count(em, who.Id) > 0) return "já tem mascote";
            using var q = em.CreateEntityQuery(typeof(WildAnimal));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                WildAnimal w = em.GetComponentData<WildAnimal>(e);
                if (w.AdoptBy == who.Id && w.Taming && !w.Tamed) return "já está adotando";
            }
            if (!FoodIn(s, Settlements.Stock(em, Lives.HomeEntity(em, v)), out _))
                return s.Food == PetFood.Meat ? "sem carne" : "sem comida vegetal";
            if (em.HasComponent<Away>(v) || em.HasComponent<Travelling>(v) || em.HasComponent<Captive>(v)) return "fora da vila";
            float3 at = em.GetComponentData<VillagerBody>(v).Position;
            float best = PetRules.AdoptSight * PetRules.AdoptSight;
            foreach (Entity e in all)
            {
                if (only != Entity.Null && e != only) continue;
                WildAnimal a = em.GetComponentData<WildAnimal>(e);
                if (!Candidate(a, s)) continue;
                float d = math.distancesq(a.Position, at);
                if (d < best) { best = d; animal = e; }
            }
            return animal == Entity.Null ? $"sem {s.Name} à vista" : null;
        }

        /// <summary>A ordem de adotar: o bicho mais perto fica esperando quem vai até ele com a comida
        /// (VillagerSystem.TryAdoptPet). Nada nasce aqui.</summary>
        public static bool RequestAdopt(EntityManager em, Entity v, PetSpeciesId species, out string why)
        {
            why = AdoptBlocked(em, v, species, out Entity animal);
            if (why != null) return false;
            WildAnimal a = em.GetComponentData<WildAnimal>(animal);
            a.Taming = true;
            a.AdoptBy = em.GetComponentData<Villager>(v).Id;
            a.Marked = false;
            em.SetComponentData(animal, a);
            em.World.GetExistingSystemManaged<VillagerSystem>()?.RequestRecheck();
            return true;
        }

        /// <summary>Quem adota este bicho selvagem (a ficha dele): de quem pode, quem não tem mascote
        /// primeiro, depois o mais perto. Null e o motivo quando ninguém pode.</summary>
        public static string AdopterFor(EntityManager em, Entity animal, out Entity adopter)
        {
            adopter = Entity.Null;
            if (!em.HasComponent<WildAnimal>(animal)) return "sem bicho";
            WildAnimal a = em.GetComponentData<WildAnimal>(animal);
            PetSpecies s = PetRules.For(a);
            if (s == null) return "não é bicho de mascote";
            string first = null;
            float best = float.MaxValue;
            using var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerBody));
            using var people = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in people)
            {
                string why = AdoptBlocked(em, v, s.Id, out _, animal);
                if (why != null) { first ??= why; continue; }
                float d = math.distancesq(em.GetComponentData<VillagerBody>(v).Position, a.Position)
                    + (Count(em, em.GetComponentData<Villager>(v).Id) > 0 ? 1e6f : 0f);
                if (d < best) { best = d; adopter = v; }
            }
            return adopter != Entity.Null ? null : first ?? "ninguém pode adotar";
        }

        /// <summary>Adotar a partir da ficha do bicho selvagem.</summary>
        public static bool RequestAdoptOf(EntityManager em, Entity animal, out string why)
        {
            why = AdopterFor(em, animal, out Entity adopter);
            if (why != null) return false;
            WildAnimal a = em.GetComponentData<WildAnimal>(animal);
            a.Taming = true;
            a.AdoptBy = em.GetComponentData<Villager>(adopter).Id;
            a.AdoptTry = 0;
            a.Marked = false;
            em.SetComponentData(animal, a);
            em.World.GetExistingSystemManaged<VillagerSystem>()?.RequestRecheck();
            return true;
        }

        /// <summary>A ordem cancelada (ou que acabou sem mascote): o bicho segue selvagem.</summary>
        public static void CancelAdopt(EntityManager em, Entity animal)
        {
            if (!em.HasComponent<WildAnimal>(animal)) return;
            WildAnimal a = em.GetComponentData<WildAnimal>(animal);
            if (a.Tamed || a.AdoptBy == 0) return;
            a.Taming = false;
            a.AdoptBy = 0;
            a.AdoptTry = 0;
            em.SetComponentData(animal, a);
        }

        /// <summary>A adoção acabou bem: o bicho fica manso, ganha nome e passa a seguir o dono. A
        /// contagem da região cai em 1 (o lobo sai da toca: KeepDens).</summary>
        public static void Bond(EntityManager em, Entity animal, Entity owner, int day)
        {
            WildAnimal a = em.GetComponentData<WildAnimal>(animal);
            PetSpecies s = PetRules.For(a);
            if (s == null) return;
            Villager who = em.GetComponentData<Villager>(owner);
            if (a.Prey && !a.OfTheForest) Fauna.Take(em, Colony.Ensure(em), a.HomeRegion, a.Kind == WildAnimalKind.Deer, a.Female);
            a.Tamed = true;
            a.Taming = false;
            a.AdoptBy = 0;
            a.AdoptTry = 0;
            a.Marked = false;
            a.Pet = (byte)s.Id;
            a.PetName = FreeName(em, (uint)(animal.Index * 131 + day * 7 + who.Id));
            a.PetState = (byte)PetState.Follow;
            a.KeeperId = who.Id;
            a.KeeperlessDays = 0;
            a.FedDay = day;
            a.DaysUnfed = 0;
            a.State = WildAnimalState.Roam;
            a.AtPen = 0f;
            a.Den = a.Position;
            a.WanderTarget = a.Position;
            a.Owner = owner;
            em.SetComponentData(animal, a);
            if (!em.HasComponent<PetBond>(owner)) em.AddComponentData(owner, new PetBond());
            ColonyLog.Post(em, $"{who.Name} adotou {NameOf(a)} ({s.Name}).", MessageKind.Villager, null, owner);
        }

        /// <summary>Um nome da lista que nenhum mascote vivo usa (da posição sorteada em diante); todos
        /// usados, o sorteado.</summary>
        static byte FreeName(EntityManager em, uint seed)
        {
            var used = new HashSet<int>();
            using (var q = em.CreateEntityQuery(typeof(WildAnimal)))
            using (var all = q.ToComponentDataArray<WildAnimal>(Allocator.Temp))
                foreach (WildAnimal a in all) if (IsPet(a)) used.Add(a.PetName);
            int n = PetRules.Names.Length;
            int start = (int)(math.hash(new uint2(seed, 0x9E37u)) % (uint)n);
            for (int k = 0; k < n; k++)
            {
                int name = (start + k) % n + 1;
                if (!used.Contains(name)) return (byte)name;
            }
            return (byte)(start + 1);
        }

        /// <summary>O sorteio de uma tentativa de adotar: por hash (do bicho, do aldeão, da tentativa e do
        /// dia), sem mexer na sequência de nenhum outro sistema.</summary>
        public static bool AdoptRoll(Entity animal, int villagerId, int attempt, int day, float chance) =>
            chance >= 1f || (math.hash(new int4(animal.Index, villagerId, attempt, day)) & 0xFFFF) / 65536f < chance;

        /// <summary>As tentativas acabaram: o bicho foge do adotante e segue selvagem.</summary>
        public static void Refused(EntityManager em, Entity animal, float3 from)
        {
            if (!em.HasComponent<WildAnimal>(animal)) return;
            WildAnimal a = em.GetComponentData<WildAnimal>(animal);
            a.Taming = false;
            a.AdoptBy = 0;
            a.AdoptTry = 0;
            a.State = WildAnimalState.Flee;
            a.WanderTarget = a.Position + math.normalizesafe(new float3(a.Position.x - from.x, 0f, a.Position.z - from.z), new float3(1, 0, 0)) * 8f;
            a.NextDecision = Now(em) + 4.0;
            em.SetComponentData(animal, a);
        }

        // ------------------------------------------------------------------ comer, ir embora, morrer

        /// <summary>O dono (ou o parceiro dele) trouxe a comida.</summary>
        public static void Fed(EntityManager em, Entity pet, int day)
        {
            WildAnimal a = em.GetComponentData<WildAnimal>(pet);
            a.FedDay = day;
            a.DaysUnfed = 0;
            em.SetComponentData(pet, a);
        }

        /// <summary>Os lobos do caçador junto dele comem da presa que ele abateu: cada um que ainda não
        /// comeu hoje tira 1 carne dela (o que sobra vai ao chão).</summary>
        public static void FedByKill(EntityManager em, Entity hunter, ref WildAnimal prey, int day)
        {
            if (!em.HasComponent<Villager>(hunter) || !em.HasComponent<VillagerBody>(hunter)) return;
            int id = em.GetComponentData<Villager>(hunter).Id;
            float3 at = em.GetComponentData<VillagerBody>(hunter).Position;
            int meat = prey.Meat;
            using var q = em.CreateEntityQuery(typeof(WildAnimal));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                if (prey.Eaten >= meat) return;
                WildAnimal w = em.GetComponentData<WildAnimal>(e);
                PetSpecies s = PetRules.Of(w.Pet);
                if (!IsPet(w) || w.KeeperId != id || s == null || !s.EatsKill || w.FedDay == day) continue;
                if (math.distance(w.Position.xz, at.xz) > PetRules.HuntWolfNear) continue;
                w.FedDay = day;
                w.DaysUnfed = 0;
                em.SetComponentData(e, w);
                prey.Eaten++;
            }
        }

        /// <summary>Volta a ser selvagem ali (anda para longe da vila); com a comida faltando o dono
        /// sente a perda.</summary>
        static void Leave(EntityManager em, Entity e, ref WildAnimal a, string why, bool thought)
        {
            string name = NameOf(a);
            PetSpecies s = SpeciesOf(a);
            int owner = a.KeeperId;
            Entity keeper = owner != 0 ? ColonyLog.Find(em, owner) : Entity.Null;
            if (thought && keeper != Entity.Null && em.Exists(keeper))
                Thoughts.Add(em, keeper, ThoughtKind.LostAnAnimal, Now(em));
            ColonyLog.Post(em, $"{name} ({s?.Name ?? "mascote"}) foi embora: {why}.", MessageKind.Danger, (int3)math.floor(a.Position));
            if (a.Prey && !a.OfTheForest)
            {
                // De volta à contagem da região.
                Entity colony = Colony.Ensure(em);
                FaunaPopulation p = Fauna.Get(em, colony, a.HomeRegion);
                p.Rabbits = (byte)math.min(255, p.Rabbits + 1);
                if (a.Female) p.RabbitFemales = (byte)math.min(255, p.RabbitFemales + 1);
                Fauna.Set(em, colony, p);
            }
            float3 away = default;
            using (var bq = em.CreateEntityQuery(typeof(ColonyBanner)))
                if (!bq.IsEmpty) away = math.normalizesafe(a.Position - (float3)bq.GetSingleton<ColonyBanner>().Cell, new float3(1, 0, 0));
            a.Tamed = false;
            a.Pet = 0;
            a.PetName = 0;
            a.PetState = 0;
            a.PlayBy = 0;
            a.KeeperId = 0;
            a.KeeperlessDays = 0;
            a.Aboard = false;
            a.Guarding = false;
            a.Lair = 0;
            a.State = WildAnimalState.Roam;
            a.Den = a.Position;
            a.WanderTarget = a.Position + new float3(away.x, 0f, away.z) * 10f;
            a.NextDecision = Now(em) + 6.0;
            a.Owner = Entity.Null;
            if (em.HasBuffer<PatrolStep>(e)) em.RemoveComponent<PatrolStep>(e);
            ClearBond(em, keeper);
        }

        /// <summary>Soltar (a ficha): volta ao mato, sem pensamento.</summary>
        public static void Release(EntityManager em, Entity pet)
        {
            if (!em.HasComponent<WildAnimal>(pet)) return;
            WildAnimal a = em.GetComponentData<WildAnimal>(pet);
            if (!IsPet(a)) return;
            Leave(em, pet, ref a, "foi solto", thought: false);
            em.SetComponentData(pet, a);
        }

        static void ClearBond(EntityManager em, Entity owner)
        {
            if (owner != Entity.Null && em.Exists(owner) && em.HasComponent<PetBond>(owner)) em.SetComponentData(owner, new PetBond());
        }

        /// <summary>Morreu (um lobo, urso, orc, o dragão, a lava): o diário diz o nome e o dono sente a perda.</summary>
        public static void Died(EntityManager em, in WildAnimal a, int3 at, string how = null)
        {
            PetSpecies s = SpeciesOf(a);
            Entity keeper = a.KeeperId != 0 ? ColonyLog.Find(em, a.KeeperId) : Entity.Null;
            string whose = keeper != Entity.Null && em.Exists(keeper) ? $" ({s?.Name ?? "mascote"} de {em.GetComponentData<Villager>(keeper).Name})" : "";
            ColonyLog.Post(em, $"{NameOf(a)}{whose} morreu{(how != null ? " " + how : "")}.", MessageKind.Danger, at);
            if (keeper != Entity.Null && em.Exists(keeper))
            {
                Thoughts.Add(em, keeper, ThoughtKind.LostAnAnimal, Now(em));
                ClearBond(em, keeper);
            }
        }

        // ------------------------------------------------------------------ o dono que falta

        /// <summary>Quem herda um mascote de um dono: o parceiro; senão o filho mais velho que não tem
        /// mascote; os dois só se a espécie aceita (o lobo, só um caçador). Null: ninguém.</summary>
        public static Entity Heir(EntityManager em, Entity owner, int ownerId, PetSpecies s)
        {
            bool May(Entity h)
            {
                if (h == Entity.Null || !em.Exists(h) || h == owner || !em.HasComponent<Villager>(h)) return false;
                if (em.HasComponent<Captive>(h)) return false;
                Villager who = em.GetComponentData<Villager>(h);
                if (who.IsTrader) return false;
                if (s.Adopter == PetAdopter.Trapper && (who.Profession != Profession.Trapper || Professions.Level(who.Experience) < s.AdopterLevel)) return false;
                int have = Count(em, who.Id);
                return s.PerOwner == 1 ? have == 0 : Count(em, who.Id, s.Id) < s.PerOwner && have == Count(em, who.Id, s.Id);
            }
            int partner = owner != Entity.Null && em.Exists(owner) && em.HasComponent<Family>(owner) ? em.GetComponentData<Family>(owner).PartnerId : 0;
            if (partner != 0)
            {
                Entity p = ColonyLog.Find(em, partner);
                if (May(p)) return p;
            }
            Entity eldest = Entity.Null;
            int eldestId = int.MaxValue;
            using var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerLife));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity c in all)
            {
                VillagerLife life = em.GetComponentData<VillagerLife>(c);
                if (life.ParentA != ownerId && life.ParentB != ownerId) continue;
                int id = em.GetComponentData<Villager>(c).Id;
                if (id < eldestId && May(c)) { eldestId = id; eldest = c; }
            }
            return eldest;
        }

        /// <summary>O dono morreu (Lives.OnDeath): cada mascote dele passa ao herdeiro, ou fica junto da
        /// cama vazia esperando 3 dias.</summary>
        public static void OwnerGone(EntityManager em, Entity owner)
        {
            if (!em.HasComponent<Villager>(owner)) return;
            int ownerId = em.GetComponentData<Villager>(owner).Id;
            var pets = new List<Entity>();
            Of(em, ownerId, pets);
            foreach (Entity e in pets) PassOn(em, e, owner, ownerId);
        }

        static void PassOn(EntityManager em, Entity e, Entity owner, int ownerId)
        {
            WildAnimal a = em.GetComponentData<WildAnimal>(e);
            PetSpecies s = SpeciesOf(a);
            if (s == null) return;
            Entity heir = Heir(em, owner, ownerId, s);
            if (heir != Entity.Null)
            {
                a.KeeperId = em.GetComponentData<Villager>(heir).Id;
                a.KeeperlessDays = 0;
                a.Owner = heir;
                a.PetState = (byte)PetState.Follow;
                em.SetComponentData(e, a);
                if (!em.HasComponent<PetBond>(heir)) em.AddComponentData(heir, new PetBond());
                ColonyLog.Post(em, $"{NameOf(a)} agora é de {em.GetComponentData<Villager>(heir).Name}.", MessageKind.Villager, null, heir);
                return;
            }
            a.KeeperId = 0;
            a.KeeperlessDays = 0;
            a.Owner = Entity.Null;
            a.PetState = (byte)PetState.Home;
            em.SetComponentData(e, a);
        }

        // ------------------------------------------------------------------ o dia

        /// <summary>Uma vez por dia: a fome (3 dias com fome, vai embora), o dono que falta (3 dias sem
        /// dono ou com ele preso pelos orcs: herdeiro ou mato), e a ferida que sara.</summary>
        public static void Day(EntityManager em, int day)
        {
            using var q = em.CreateEntityQuery(typeof(WildAnimal));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                WildAnimal a = em.GetComponentData<WildAnimal>(e);
                if (!IsPet(a)) continue;
                PetSpecies s = SpeciesOf(a);
                if (s == null) continue;
                a.DaysUnfed = (byte)math.min(255, HungryDays(a, day));
                if (day - a.FedDay >= s.EatEveryDays + PetRules.LeaveAfterDays)
                {
                    Leave(em, e, ref a, "três dias com fome", thought: true);
                    em.SetComponentData(e, a);
                    continue;
                }
                Entity owner = a.KeeperId != 0 ? ColonyLog.Find(em, a.KeeperId) : Entity.Null;
                bool gone = owner == Entity.Null || !em.Exists(owner);
                bool taken = !gone && em.HasComponent<Captive>(owner);
                if (gone || taken)
                {
                    if (++a.KeeperlessDays >= PetRules.LeaveAfterDays)
                    {
                        if (taken)
                        {
                            // Levado e não resgatado: passa ao herdeiro, como se tivesse morrido.
                            a.KeeperlessDays = 0;
                            em.SetComponentData(e, a);
                            PassOn(em, e, owner, a.KeeperId);
                            a = em.GetComponentData<WildAnimal>(e);
                            if (a.KeeperId != 0) continue;
                            a.KeeperlessDays = PetRules.LeaveAfterDays;
                        }
                        Leave(em, e, ref a, "ficou sem dono", thought: false);
                        em.SetComponentData(e, a);
                        continue;
                    }
                }
                else a.KeeperlessDays = 0;
                a.Health = math.min(a.MaxHealth, a.Health + a.MaxHealth * PetRules.HealPerDay);
                em.SetComponentData(e, a);
            }
        }

        // ------------------------------------------------------------------ o passo (WildFaunaSystem)

        static readonly List<int3> s_path = new List<int3>();
        static readonly int3[] s_goal = new int3[1];

        /// <summary>Uma ameaça desta conta: onde está, o golpe, o alcance dele, e se é fera ou orc (que o
        /// lobo domado já enfrenta em GuardWolves.Fight).</summary>
        struct Foe { public float3 At; public float Attack, Reach; public bool Beast; }
        static readonly List<Foe> s_foes = new List<Foe>();

        /// <summary>Idle tasks: the owner is not at work (the pet follows instead of waiting).</summary>
        static bool AtWork(TaskKind k) => k is not (TaskKind.None or TaskKind.Wander or TaskKind.Leisure or TaskKind.Eat
            or TaskKind.TakeLunch or TaskKind.Sleep or TaskKind.MoveOrder or TaskKind.Visit or TaskKind.Shelter or TaskKind.Hunt);

        static float3 Forward(float heading) => new float3(math.sin(heading), 0f, math.cos(heading));

        /// <summary>
        /// Antes do movimento da fauna, a cada quadro: para onde cada mascote vai (o dono, a cama, o
        /// caminho achado), a que passo; e, a cada <see cref="PetRules.ThinkEvery"/>, a conta de cada um
        /// (o que está fazendo, o perigo e as feridas, a lava, o caminho, a viagem) e o que vale no dono
        /// (PetBond). O passo em si é o do WildMovementJob: degrau de 2, nunca salto.
        /// </summary>
        public static void Think(EntityManager em, NativeArray<Entity> entities, NativeArray<WildAnimal> animals, double now, ref VoxelReader world)
        {
            Dictionary<int, Entity> byId = null;
            Dictionary<int, int3> beds = null;
            Dictionary<Entity, PetBond> bonds = null;
            bool lava = false;
            LavaState lavaState = default;
            bool anyPet = false;
            for (int i = 0; i < animals.Length; i++)
            {
                WildAnimal a = animals[i];
                if (a.Pet == 0 || !a.Tamed || a.Health <= 0f) continue;
                PetSpecies s = PetRules.Of(a.Pet);
                if (s == null) continue;
                if (!anyPet)
                {
                    anyPet = true;
                    byId = new Dictionary<int, Entity>();
                    using (var q = em.CreateEntityQuery(typeof(Villager)))
                    using (var people = q.ToEntityArray(Allocator.Temp))
                        foreach (Entity v in people) byId[em.GetComponentData<Villager>(v).Id] = v;
                    beds = new Dictionary<int, int3>();
                    using (var q = em.CreateEntityQuery(typeof(BedOwner), typeof(MechanicalPart)))
                    using (var all = q.ToEntityArray(Allocator.Temp))
                        foreach (Entity b in all)
                        {
                            int id = em.GetComponentData<BedOwner>(b).OwnerId;
                            if (id > 0) beds[id] = em.GetComponentData<MechanicalPart>(b).Anchor;
                        }
                    bonds = new Dictionary<Entity, PetBond>();
                    lava = Lava.TryState(em, out lavaState) && lavaState.Cells.Count > 0;
                    s_foes.Clear();
                    using (var rq = em.CreateEntityQuery(typeof(Raider)))
                    using (var raiders = rq.ToComponentDataArray<Raider>(Allocator.Temp))
                        foreach (Raider r in raiders)
                            if (r.Health > 0f && r.State != RaiderState.Gone)
                                s_foes.Add(new Foe { At = r.Position, Attack = Combat.RaiderAttack(r.Kind), Reach = Combat.MeleeReach, Beast = true });
                    for (int j = 0; j < animals.Length; j++)
                    {
                        WildAnimal w = animals[j];
                        if (w.Tamed || w.Health <= 0f || !(w.Kind == WildAnimalKind.Wolf || w.Kind == WildAnimalKind.Bear || w.Kind == WildAnimalKind.MossBoar)) continue;
                        s_foes.Add(new Foe { At = w.Position, Attack = w.Kind == WildAnimalKind.MossBoar ? ForestRules.BoarAttack : MassifFaunaRules.Attack(w.Kind, w.Variant), Reach = Combat.MeleeReach, Beast = true });
                    }
                    Entity colony = Colony.Ensure(em);
                    DragonData dragon = em.HasComponent<DragonData>(colony) ? em.GetComponentData<DragonData>(colony) : default;
                    if (dragon.Alive) s_foes.Add(new Foe { At = dragon.Position, Attack = DragonRules.Attack, Reach = DragonRules.BiteReach });
                }
                Think(em, entities[i], ref a, s, now, ref world, byId, beds, bonds, lava, lavaState);
                animals[i] = a;
            }
            WriteBonds(em, bonds);
        }

        /// <summary>Every frame (after <see cref="Think"/> on its second): the goal and the pace. Lookups
        /// taken after any structural change of the reckoning.</summary>
        public static void Steer(NativeArray<Entity> entities, NativeArray<WildAnimal> animals, ComponentLookup<VillagerBody> bodies, BufferLookup<PatrolStep> routes)
        {
            for (int i = 0; i < animals.Length; i++)
            {
                WildAnimal a = animals[i];
                if (a.Pet == 0 || !a.Tamed || a.Health <= 0f) continue;
                PetSpecies s = PetRules.Of(a.Pet);
                if (s == null) continue;
                if (a.Aboard) { a.SteerSpeed = 0f; animals[i] = a; continue; }
                Follow(entities[i], ref a, s, bodies, routes);
                animals[i] = a;
            }
        }

        /// <summary>Per frame: the goal (and the route to it) and the pace.</summary>
        static void Follow(Entity e, ref WildAnimal a, PetSpecies s, ComponentLookup<VillagerBody> bodies, BufferLookup<PatrolStep> routes)
        {
            a.Guarding = true; // steered: the job keeps the target
            a.FollowingRoute = false;
            float3 goal = a.Position;
            float speed = s.Speed;
            Entity owner = a.Owner;
            // Away, on the road or taken: OwnerHere is false (set once a second by the pet's reckoning).
            VillagerBody body = default;
            bool ownerHere = a.OwnerHere && owner != Entity.Null && bodies.TryGetComponent(owner, out body);
            float3 ownerAt = ownerHere ? body.Position : default;
            bool hold = false;
            switch ((PetState)a.PetState)
            {
                case PetState.Follow:
                case PetState.Hunt:
                    if (!ownerHere) { hold = true; break; }
                    if (a.PetState == (byte)PetState.Hunt && a.Charging) { goal = a.ChargeAt; speed *= PetRules.RunFactor; break; }
                    float d = math.distance(a.Position.xz, ownerAt.xz);
                    if (d <= s.Gap + 0.3f) { hold = true; break; }
                    goal = ownerAt - Forward(body.Heading) * s.Gap;
                    if (d > PetRules.FarFollow || a.PetState == (byte)PetState.Hunt) speed *= PetRules.RunFactor;
                    break;
                case PetState.Sleep:
                    if (!ownerHere) { hold = true; break; }
                    if (math.distance(a.Position.xz, ownerAt.xz) <= PetRules.SleepNear * 0.7f) { hold = true; break; }
                    goal = ownerAt;
                    break;
                case PetState.Home:
                    if (math.distance(a.Position.xz, a.Den.xz) <= 1.2f) { hold = true; break; }
                    goal = a.Den;
                    break;
                case PetState.Flee:
                    goal = a.ChargeAt;
                    speed *= PetRules.FleeFactor;
                    break;
                default: // Wait, Play
                    hold = true;
                    break;
            }
            if (hold)
            {
                if (routes.TryGetBuffer(e, out DynamicBuffer<PatrolStep> stale) && stale.Length > 0) stale.Clear();
                goal = a.Position;
            }
            else if (routes.TryGetBuffer(e, out DynamicBuffer<PatrolStep> route))
            {
                while (route.Length > 0)
                {
                    float3 next = VillagerBody.Centre(route[route.Length - 1].Cell);
                    if (math.distancesq(a.Position.xz, next.xz) > .07f)
                    {
                        a.FollowingRoute = true;
                        goal = next;
                        break;
                    }
                    route.RemoveAt(route.Length - 1);
                }
            }
            // Never into its owner.
            if (ownerHere && !hold && math.distance(goal.xz, ownerAt.xz) < 0.9f && !a.FollowingRoute)
                goal = ownerAt + math.normalizesafe(new float3(a.Position.x - ownerAt.x, 0f, a.Position.z - ownerAt.z), new float3(1, 0, 0)) * 1f;
            a.WanderTarget = goal;
            a.SteerSpeed = speed;
        }

        /// <summary>Once a second for each pet: what it is doing, the danger, the bed, the road.</summary>
        static void Think(EntityManager em, Entity e, ref WildAnimal a, PetSpecies s, double now, ref VoxelReader world,
            Dictionary<int, Entity> byId, Dictionary<int, int3> beds, Dictionary<Entity, PetBond> bonds, bool lava, in LavaState lavaState)
        {
            Entity owner = a.KeeperId != 0 && byId.TryGetValue(a.KeeperId, out Entity o) ? o : Entity.Null;
            a.Owner = owner;
            bool ownerAlive = owner != Entity.Null && em.HasComponent<VillagerBody>(owner);
            a.OwnerHere = ownerAlive && !em.HasComponent<Travelling>(owner) && !em.HasComponent<Away>(owner) && !em.HasComponent<Captive>(owner);
            // Na estrada com o dono (BASE-2): volta ao mundo atrás dele quando ele volta.
            if (a.Aboard)
            {
                if (!ownerAlive) { a.Aboard = false; a.PetState = (byte)PetState.Home; return; }
                if (em.HasComponent<Travelling>(owner)) return;
                VillagerBody b = em.GetComponentData<VillagerBody>(owner);
                int3 feet = b.Feet;
                int2 behind = (int2)math.floor(b.Position.xz - Forward(b.Heading).xz * s.Gap);
                if (!Nav.TryStandNear(ref world, behind, feet.y, Nav.MaxClimb, out int3 spot)) spot = feet;
                a.Position = VillagerBody.Centre(spot);
                a.WanderTarget = a.Position;
                a.Aboard = false;
                a.PetState = (byte)PetState.Follow;
                if (em.HasBuffer<PatrolStep>(e)) em.GetBuffer<PatrolStep>(e).Clear();
                return;
            }
            // The spot beside the owner's bed: where it lies at night and waits when they are away
            // (no bed: where it was when they went).
            byte was = a.PetState;
            int3 bed = default;
            bool hasBed = ownerAlive && beds.TryGetValue(a.KeeperId, out bed);
            if (hasBed && math.distance(a.Den.xz, (float2)bed.xz + 0.5f) > 2.5f
                && Nav.TryStandNear(ref world, bed.xz + new int2(1, 0), bed.y, Nav.MaxClimb, out int3 beside))
                a.Den = VillagerBody.Centre(beside);
            // The danger: flee from it (the rabbit), take the blows of what stands within reach, the lava.
            float3 threat = default;
            float nearest = PetRules.FleeReach * PetRules.FleeReach;
            bool threatened = false;
            foreach (Foe f in s_foes)
            {
                float d = math.distancesq(f.At, a.Position);
                // A fera e o lobo que luta já trocam golpes em GuardWolves.Fight.
                if (d <= f.Reach * f.Reach && !(f.Beast && s.Fights))
                    a.Health -= Combat.Hit(f.Attack, PetRules.Defense) * PetRules.ThinkEvery;
                if (d < nearest) { nearest = d; threat = f.At; threatened = true; }
            }
            if (lava && lavaState.Cells.ContainsKey((int3)math.floor(a.Position + new float3(0f, 0.01f, 0f))))
                a.Health -= a.MaxHealth * LavaRules.HurtPerSecond * PetRules.ThinkEvery;
            if (a.Health <= 0f) return;
            // Playing: while whoever plays with it is still at it.
            if (a.PlayBy != 0)
            {
                Entity player = byId.TryGetValue(a.PlayBy, out Entity p) ? p : Entity.Null;
                VillagerTask t = player != Entity.Null && em.HasComponent<VillagerTask>(player) ? em.GetComponentData<VillagerTask>(player) : default;
                if (t.Kind == TaskKind.Leisure && t.Index == Leisure.PetPlay && t.Entity == e && !threatened)
                {
                    a.PetState = (byte)PetState.Play;
                    Bond(bonds, owner, s, a, em);
                    return;
                }
                a.PlayBy = 0;
            }
            a.Charging = false;
            if (threatened && s.Flees)
            {
                a.PetState = (byte)PetState.Flee;
                float3 from = a.Position;
                if (owner != Entity.Null && ownerAlive && !em.HasComponent<Travelling>(owner) && !em.HasComponent<Away>(owner))
                {
                    float3 at = em.GetComponentData<VillagerBody>(owner).Position;
                    a.ChargeAt = at + math.normalizesafe(new float3(at.x - threat.x, 0f, at.z - threat.z), new float3(1, 0, 0)) * 2f;
                }
                else if (math.distancesq(a.Den, threat) > math.distancesq(from, threat)) a.ChargeAt = a.Den;
                else a.ChargeAt = from + math.normalizesafe(new float3(from.x - threat.x, 0f, from.z - threat.z), new float3(1, 0, 0)) * 8f;
                Plan(em, e, ref a, (int3)math.floor(a.ChargeAt), ref world);
                Bond(bonds, owner, s, a, em);
                return;
            }
            if (!ownerAlive || em.HasComponent<Captive>(owner) || em.HasComponent<Away>(owner))
            {
                a.PetState = (byte)PetState.Home;
            }
            else if (em.HasComponent<Travelling>(owner))
            {
                // Na estrada: vai junto se o dono só muda de lugar (BASE-2 sem missão) e ele estava junto
                // dele; em missão (expedição, ataque, carroça, emissário) fica em casa.
                VillagerBody ob = em.GetComponentData<VillagerBody>(owner);
                bool move = Travel.InGroup(em, owner, out _, out TravelGroup g) && g.Errand == TravelErrand.None;
                if (move && a.PetState != (byte)PetState.Home && math.distance(a.Position.xz, ob.Position.xz) <= PetRules.BoardReach)
                {
                    a.Aboard = true;
                    a.PetState = (byte)PetState.Aboard;
                    return;
                }
                a.PetState = (byte)PetState.Home;
            }
            else
            {
                VillagerBody ob = em.GetComponentData<VillagerBody>(owner);
                VillagerTask task = em.GetComponentData<VillagerTask>(owner);
                float d = math.distance(a.Position.xz, ob.Position.xz);
                if (ob.Sleeping) a.PetState = (byte)PetState.Sleep;
                else if (task.Kind == TaskKind.Hunt && s.JoinsHunt)
                {
                    a.PetState = (byte)PetState.Hunt;
                    // A presa que revida (um lobo selvagem) perto: vai a ela (a luta é a do lobo domado).
                    if (em.HasComponent<WildAnimal>(task.Entity))
                    {
                        WildAnimal prey = em.GetComponentData<WildAnimal>(task.Entity);
                        if (!prey.Prey && prey.Health > 0f && math.distance(prey.Position.xz, a.Position.xz) <= PetRules.HuntCharge)
                        {
                            a.Charging = true;
                            a.ChargeAt = prey.Position;
                        }
                    }
                }
                // At work in a place (not walking to it): it waits within six blocks.
                else if (AtWork(task.Kind) && !em.GetComponentData<PathState>(owner).Active && d <= PetRules.WorkWait) a.PetState = (byte)PetState.Wait;
                else a.PetState = (byte)PetState.Follow;
            }
            if (a.PetState == (byte)PetState.Home && was != (byte)PetState.Home && !hasBed) a.Den = a.Position;
            // The way there, on foot (the job walks it a step at a time).
            switch ((PetState)a.PetState)
            {
                case PetState.Follow:
                case PetState.Hunt:
                case PetState.Sleep:
                    if (!a.Charging) Plan(em, e, ref a, em.GetComponentData<VillagerBody>(owner).Feet, ref world);
                    break;
                case PetState.Home:
                    Plan(em, e, ref a, (int3)math.floor(a.Den + new float3(0f, 0.01f, 0f)), ref world);
                    break;
            }
            Bond(bonds, owner, s, a, em);
        }

        /// <summary>A route on foot to a goal more than a few blocks away (again when the goal moved
        /// off the end of the one it has).</summary>
        static void Plan(EntityManager em, Entity e, ref WildAnimal a, int3 goal, ref VoxelReader world)
        {
            if (math.distance(a.Position.xz, (float2)goal.xz + 0.5f) <= 3f) return;
            if (em.HasBuffer<PatrolStep>(e))
            {
                DynamicBuffer<PatrolStep> old = em.GetBuffer<PatrolStep>(e);
                if (old.Length > 0 && math.distance((float2)old[0].Cell.xz, (float2)goal.xz) <= 2.5f) return;
            }
            int3 from = (int3)math.floor(a.Position + new float3(0f, 0.01f, 0f));
            s_goal[0] = goal;
            if (!Nav.IsStandable(ref world, goal) && Nav.TryStandNear(ref world, goal.xz, goal.y, Nav.MaxClimb, out int3 near)) s_goal[0] = near;
            if (!Nav.FindPath(ref world, from, s_goal, s_path)) return;
            DynamicBuffer<PatrolStep> route = em.HasBuffer<PatrolStep>(e) ? em.GetBuffer<PatrolStep>(e) : em.AddBuffer<PatrolStep>(e);
            route.Clear();
            for (int i = s_path.Count - 1; i >= 0; i--) route.Add(new PatrolStep { Cell = s_path[i] });
        }

        /// <summary>What this pet gives its owner now (PetBond, written once a second).</summary>
        static void Bond(Dictionary<Entity, PetBond> bonds, Entity owner, PetSpecies s, in WildAnimal a, EntityManager em)
        {
            if (owner == Entity.Null || !em.Exists(owner)) return;
            bonds.TryGetValue(owner, out PetBond b);
            b.Count++;
            bool away = em.HasComponent<Travelling>(owner) || em.HasComponent<Away>(owner);
            if (!away) b.MourningCut = math.max(b.MourningCut, s.MourningCutDays);
            if (a.PetState == (byte)PetState.Sleep && em.HasComponent<VillagerBody>(owner)
                && math.distance(a.Position, em.GetComponentData<VillagerBody>(owner).Position) <= PetRules.SleepNear)
                b.SleepBonus = math.max(b.SleepBonus, s.SleepBonus);
            if (a.PetState == (byte)PetState.Hunt && em.HasComponent<VillagerBody>(owner)
                && math.distance(a.Position.xz, em.GetComponentData<VillagerBody>(owner).Position.xz) <= PetRules.HuntWolfNear)
                b.HuntWolves++;
            bonds[owner] = b;
        }

        static void WriteBonds(EntityManager em, Dictionary<Entity, PetBond> bonds)
        {
            using (var q = em.CreateEntityQuery(typeof(PetBond)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity v in all) if (bonds == null || !bonds.ContainsKey(v)) em.SetComponentData(v, new PetBond());
            if (bonds == null) return;
            foreach (var pair in bonds)
            {
                if (!em.Exists(pair.Key)) continue;
                if (em.HasComponent<PetBond>(pair.Key)) em.SetComponentData(pair.Key, pair.Value);
                else em.AddComponentData(pair.Key, pair.Value);
            }
        }

        /// <summary>A wolf carried a pet off (the pen rule, EXTRA-1): it is dead.</summary>
        public static void CarriedOff(EntityManager em, Entity pet)
        {
            if (!em.Exists(pet) || !em.HasComponent<WildAnimal>(pet)) return;
            WildAnimal a = em.GetComponentData<WildAnimal>(pet);
            if (!IsPet(a)) return;
            Died(em, a, (int3)math.floor(a.Position), "levado por um lobo");
            em.DestroyEntity(pet);
        }

        // ------------------------------------------------------------------ o que vale no dono

        /// <summary>O sono do dono rende mais com o mascote deitado ao lado da cama (1 sem).</summary>
        public static float SleepFactor(EntityManager em, Entity v) =>
            em.HasComponent<PetBond>(v) ? 1f + em.GetComponentData<PetBond>(v).SleepBonus : 1f;

        /// <summary>Os dias a menos de luto e de amigo morto, com o mascote no mesmo assentamento.</summary>
        public static float MourningCut(EntityManager em, Entity v) =>
            em.HasComponent<PetBond>(v) ? em.GetComponentData<PetBond>(v).MourningCut : 0f;

        /// <summary>Os lobos do caçador junto dele na caça agora (até 3).</summary>
        public static int HuntWolves(EntityManager em, Entity hunter) =>
            em.HasComponent<PetBond>(hunter) ? PetRules.HuntWolves(em.GetComponentData<PetBond>(hunter).HuntWolves) : 0;

        /// <summary>Brincou com o mascote: o pensamento, no valor da espécie.</summary>
        public static void Played(EntityManager em, Entity v, Entity pet, double now)
        {
            if (!em.HasBuffer<Thought>(v) || !em.HasComponent<WildAnimal>(pet)) return;
            PetSpecies s = SpeciesOf(em.GetComponentData<WildAnimal>(pet));
            DynamicBuffer<Thought> thoughts = em.GetBuffer<Thought>(v);
            Thoughts.Add(thoughts, ThoughtKind.PlayedWithPet, now);
            for (int i = 0; i < thoughts.Length; i++)
            {
                if (thoughts[i].Kind != ThoughtKind.PlayedWithPet) continue;
                Thought t = thoughts[i];
                t.Value = s?.PlayMood ?? Thoughts.Value(ThoughtKind.PlayedWithPet);
                thoughts[i] = t;
            }
        }

        // ------------------------------------------------------------------ a ficha

        /// <summary>O estado em uma palavra (a ficha).</summary>
        public static string StateWord(EntityManager em, in WildAnimal a, int today)
        {
            if (Hungry(a, today)) return "com fome";
            if (a.KeeperId == 0) return $"sem dono · {a.KeeperlessDays} de {PetRules.LeaveAfterDays} dias";
            return (PetState)a.PetState switch
            {
                PetState.Wait => "espera",
                PetState.Sleep => "dorme",
                PetState.Play => "brinca",
                PetState.Flee => "fugindo",
                PetState.Home => a.KeeperlessDays > 0 ? $"dono fora · {a.KeeperlessDays} dias" : "em casa, dono fora",
                PetState.Hunt => "na caça",
                PetState.Aboard => "em viagem",
                _ => "segue",
            };
        }
    }
}
