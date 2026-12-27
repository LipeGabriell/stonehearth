using System;
using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Regions the village has seen (from journeys): their ratings are known for good.</summary>
    [InternalBufferCapacity(0)]
    public struct KnownRegion : IBufferElementData
    {
        public int2 Region;
    }

    /// <summary>H2-6: marcado na ficha para ir com o cartógrafo na próxima expedição.</summary>
    public struct ExpeditionCompanion : IComponentData { }

    /// <summary>
    /// H2-6: uma expedição em grupo (entidade própria, ao lado do grupo de viagem de BASE-2): o
    /// cartógrafo, o rumo, o destino, quando partiu, até quando explora lá, e as rolagens de perigo
    /// já feitas.
    /// </summary>
    public struct ExpeditionParty : IComponentData
    {
        public int Cartographer;
        public int2 Toward;
        public int3 Home, Destination;
        public double Left;
        /// <summary>0: ainda indo. Depois: até quando explora no destino.</summary>
        public double ExploreUntil;
        public int Rolled;
        /// <summary>O cartógrafo morreu: o grupo volta já, e as regiões não ficam conhecidas.</summary>
        public bool Lost;
        /// <summary>EXTRA-4: chamada de volta pelo jogador: volta sem achados, com o caminho andado no mapa.</summary>
        public bool CalledBack;
        public uint Seed;
        /// <summary>O que aconteceu (para a entrada do diário na volta).</summary>
        public FixedString512Bytes Story;
    }

    /// <summary>H2-6: um membro da expedição: o ofício com que partiu, a pilha que traz, a ferida e se morreu.</summary>
    [InternalBufferCapacity(4)]
    public struct ExpeditionMember : IBufferElementData
    {
        public int Id;
        public Profession Job;
        public Item Find;
        public int Count;
        public bool Wounded, Dead;
    }

    /// <summary>H2-6: as regiões por onde o grupo passou (conhecidas na volta, se o cartógrafo voltar).</summary>
    [InternalBufferCapacity(0)]
    public struct ExpeditionRegion : IBufferElementData
    {
        public int2 Region;
    }

    /// <summary>Os números da expedição (H2-6, com BASE-4 Parte C).</summary>
    public static class JourneyRules
    {
        public const int MostCompanions = 3;
        /// <summary>Até 5 regiões além da última conhecida no rumo.</summary>
        public const int RegionsBeyond = 5;
        /// <summary>Meio dia explorando no destino.</summary>
        public const float ExploreDays = 0.5f;
        /// <summary>1 comida por pessoa por dia de viagem prevista; com Caçador, metade (para cima).</summary>
        public const int FoodPerPersonPerDay = 1;
        /// <summary>Chance de perigo por rolagem (uma por dia fora): Normal, Pacífica, Desafiador.</summary>
        public const float DangerNormal = 0.2f, DangerPeaceful = 0f, DangerChallenging = 0.3f;
        /// <summary>Com lutador: o grupo vence, e 30% de um lutador voltar com metade da vida.</summary>
        public const float FighterWoundChance = 0.3f, FighterWoundHealth = 0.5f;
        /// <summary>Sem lutador: um membro volta com 30% da vida e uma pilha se perde.</summary>
        public const float WoundHealth = 0.3f;
        /// <summary>Sem lutador e sem curandeiro: 25% de o ferido morrer na estrada.</summary>
        public const float DeathChance = 0.25f;
        /// <summary>Com curandeiro, todo ferido volta com 20% de vida a mais.</summary>
        public const float HealerBonus = 0.2f;

        /// <summary>Testes: força a rolagem de perigo e a de morte (null: o dado decide).</summary>
        public static bool? ForceDanger, ForceDeath;

        public static float DangerChance(Difficulty d) => d switch
        {
            Difficulty.Peaceful => DangerPeaceful,
            Difficulty.Challenging => DangerChallenging,
            _ => DangerNormal,
        };

        public static bool Fighter(Profession p) => p is Profession.Guard or Profession.Archer or Profession.Knight;

        /// <summary>
        /// A pilha que cada ofício traz (null: nada, o lutador). LEITURA ASSUMIDA: "minerador" é o
        /// Trabalhador (quem minera, na raiz da árvore de ofícios); "lavrador" é o Fazendeiro.
        /// </summary>
        public static Item[] Finds(Profession p, out int min, out int max)
        {
            switch (p)
            {
                case Profession.Cartographer: min = 2; max = 4; return Common;
                case Profession.Worker: min = 3; max = 5; return new[] { Item.IronOre, Item.CopperOre, Item.SilverOre };
                case Profession.Trapper: min = 3; max = 5; return new[] { Item.Hide, Item.Meat };
                case Profession.Farmer: min = 2; max = 3; return new[] { Item.Sapling };
                case Profession.Healer: min = 3; max = 5; return new[] { Item.Herbs };
                case Profession.Guard: case Profession.Archer: case Profession.Knight: min = max = 0; return null;
                default: min = 1; max = 2; return Common;
            }
        }

        /// <summary>A lista de achados de sempre (a do cartógrafo).</summary>
        public static readonly Item[] Common = { Item.IronOre, Item.CopperOre, Item.Herbs, Item.Sapling, Item.Mushroom, Item.SilverOre };

        /// <summary>Provisões para o grupo: 1 por pessoa por dia; com Caçador, metade arredondando para cima.</summary>
        public static int Provisions(int people, int days, bool hunter)
        {
            int all = people * math.max(1, days) * FoodPerPersonPerDay;
            return hunter ? (all + 1) / 2 : all;
        }

        /// <summary>Dias previstos de viagem: ida e volta a pé, mais o meio dia no destino (para cima).</summary>
        public static int Days(float blocksOneWay) =>
            math.max(1, (int)math.ceil((2f * blocksOneWay / VillagerRules.WalkSpeed + ExploreDays * WorldTime.DayLength) / WorldTime.DayLength));
    }

    /// <summary>
    /// A expedição (H2-6 com BASE-4): o cartógrafo e até três acompanhantes pegam provisões, viajam
    /// de verdade (BASE-2) até 5 regiões além da última conhecida no rumo escolhido, exploram meio
    /// dia lá, voltam e deixam no estoque o que acharam; as regiões por onde o cartógrafo passou
    /// ficam conhecidas.
    /// </summary>
    public static class Journeys
    {
        /// <summary>A duração antiga, para textos: hoje a expedição leva o que a viagem leva.</summary>
        public const float Days = 2f;

        public static bool Send(EntityManager em, Entity v, out string why) => Send(em, v, int2.zero, out why);

        public static bool Send(EntityManager em, Entity v, int2 toward, out string why) => Send(em, v, toward, null, out why);

        /// <summary>
        /// O cartógrafo parte no rumo dado (um passo das 8 direções, ou zero para a região não
        /// conhecida mais perto) com os acompanhantes marcados. <paramref name="to"/>: um destino
        /// dado (testes); sem ele, o centro da região a 5 além da última conhecida naquele rumo.
        /// </summary>
        public static bool Send(EntityManager em, Entity v, int2 toward, int3? to, out string why)
        {
            why = null;
            if (!em.Exists(v) || !em.HasComponent<Villager>(v)) { why = "ninguém para mandar"; return false; }
            Villager villager = em.GetComponentData<Villager>(v);
            if (villager.Profession != Profession.Cartographer) { why = "só um cartógrafo parte em expedição"; return false; }
            if (em.HasComponent<OnJourney>(v) || PartyOf(em, villager.Id) != Entity.Null) { why = "já está fora"; return false; }
            if (!VillagerSystem.CanDirect(em, v)) { why = "não pode agora"; return false; }
            Entity colony = Colony.Ensure(em);
            double now = em.GetComponentData<WorldTime>(colony).Seconds;
            int3 at = em.GetComponentData<VillagerBody>(v).Feet;

            var members = new List<Entity> { v };
            members.AddRange(Companions(em, v));
            bool hunter = false;
            foreach (Entity m in members) hunter |= em.GetComponentData<Villager>(m).Profession == Profession.Trapper;

            int3 destination = to ?? Destination(em, colony, at, ref toward);
            int days = JourneyRules.Days(math.distance(at.xz, destination.xz));
            int need = JourneyRules.Provisions(members.Count, days, hunter);
            Entity place = TravelPacks.PlaceOf(em, v); // o estoque de onde o grupo parte
            int food = FoodInStock(em, place); // o que não está reservado por outro grupo (TravelPacks)
            if (food < need) { why = $"faltam {need - food} de comida para as provisões ({need} para {members.Count} em {days} {(days == 1 ? "dia" : "dias")})"; return false; }

            if (!Travel.Send(em, members, destination, TravelFaction.Village, "a expedição", TravelErrand.Expedition, out Entity group, out why)) return false;
            if (group == Entity.Null) { why = "o destino é perto demais"; return false; }

            // As provisões: cada um leva a sua no farnel (o que a estrada come). Lacuna M-005: cada um
            // anda até a pilha e as pega antes de ir para a estrada (TravelPacks).
            GiveProvisions(em, group, members, place, need);
            // H4-2: cada um leva uma dose de cura, se houver acima da reserva; também a busca na pilha.
            int spare = TravelPacks.Free(em, Item.HealingPotion, place) - Alchemy.Reserve(em, Potion.Healing);
            foreach (Entity m in members)
            {
                if (spare <= 0 || em.HasComponent<CarriedPotion>(m)) continue;
                TravelPacks.Add(em, group, m, place, Item.HealingPotion, 1, PackInto.Dose);
                spare--;
            }

            Entity party = em.CreateEntity(typeof(ExpeditionParty), typeof(ExpeditionMember), typeof(ExpeditionRegion));
            em.SetName(party, "Expedição");
            em.SetComponentData(party, new ExpeditionParty
            {
                Cartographer = villager.Id, Toward = toward, Home = at, Destination = destination, Left = now,
                Seed = math.hash(new int3(villager.Id, (int)now, destination.x)) | 1u,
            });
            DynamicBuffer<ExpeditionMember> list = em.GetBuffer<ExpeditionMember>(party);
            foreach (Entity m in members)
                list.Add(new ExpeditionMember { Id = em.GetComponentData<Villager>(m).Id, Job = em.GetComponentData<Villager>(m).Profession });
            foreach (Entity m in members)
                if (em.HasComponent<ExpeditionCompanion>(m)) em.RemoveComponent<ExpeditionCompanion>(m);
            string who = members.Count == 1 ? villager.Name.ToString() : $"{villager.Name} e mais {members.Count - 1}";
            ColonyLog.Post(em, $"{who} partiram em expedição, com {need} de comida. Volta em uns {days} {(days == 1 ? "dia" : "dias")}.", MessageKind.Villager, at, v);
            return true;
        }

        /// <summary>Os acompanhantes marcados (até 3): adultos de qualquer ofício, na vila, livres.</summary>
        public static List<Entity> Companions(EntityManager em, Entity cartographer)
        {
            var list = new List<(int id, Entity v)>();
            using var q = em.CreateEntityQuery(typeof(Villager), typeof(ExpeditionCompanion));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                if (e == cartographer || em.HasComponent<Child>(e) || em.HasComponent<OnJourney>(e) || !VillagerSystem.CanDirect(em, e)) continue;
                if (Settlements.HomeOf(em, e) != Settlements.HomeOf(em, cartographer)) continue;
                list.Add((em.GetComponentData<Villager>(e).Id, e));
            }
            list.Sort((a, b) => a.id.CompareTo(b.id));
            var chosen = new List<Entity>();
            foreach ((int _, Entity e) in list) if (chosen.Count < JourneyRules.MostCompanions) chosen.Add(e);
            return chosen;
        }

        public static void SetCompanion(EntityManager em, Entity v, bool on)
        {
            if (on && !em.HasComponent<ExpeditionCompanion>(v)) em.AddComponent<ExpeditionCompanion>(v);
            else if (!on && em.HasComponent<ExpeditionCompanion>(v)) em.RemoveComponent<ExpeditionCompanion>(v);
        }

        /// <summary>O destino: o centro da região 5 além da última conhecida no rumo (dentro do mundo).</summary>
        /// <summary>EXTRA-2: o destino que a expedição de quem está ali teria nesse rumo (para a ficha do caminho).</summary>
        public static int3 DestinationFor(EntityManager em, Entity v, int2 toward) =>
            Destination(em, Colony.Ensure(em), em.GetComponentData<VillagerBody>(v).Feet, ref toward);

        static int3 Destination(EntityManager em, Entity colony, int3 at, ref int2 toward)
        {
            int2 here = Regions.Of(at.xz);
            if (toward.Equals(int2.zero))
            {
                // Sem rumo: o da região ainda não conhecida mais perto.
                toward = new int2(1, 0);
                for (int ring = 1; ring <= 4; ring++)
                {
                    bool found = false;
                    for (int dz = -1; dz <= 1 && !found; dz++)
                    for (int dx = -1; dx <= 1 && !found; dx++)
                    {
                        if (dx == 0 && dz == 0) continue;
                        if (!Known(em, colony, here + new int2(dx, dz) * ring)) { toward = new int2(dx, dz); found = true; }
                    }
                    if (found) break;
                }
            }
            toward = math.clamp(toward, -1, 1);
            int2 last = here;
            for (int k = 1; k <= 64 && Known(em, colony, here + toward * k); k++) last = here + toward * k;
            int2 target = last + toward * JourneyRules.RegionsBeyond;
            int2 cell = Regions.Centre(target);
            using (var q = em.CreateEntityQuery(typeof(VoxelWorldConfig)))
                if (!q.IsEmpty)
                {
                    VoxelWorldConfig config = q.GetSingleton<VoxelWorldConfig>();
                    int2 size = config.WorldSizeInColumns * config.SubchunkSize.xz;
                    if (math.all(size > 0)) cell = math.clamp(cell, 8, size - 9);
                }
            return new int3(cell.x, at.y, cell.y);
        }

        static int FoodInStock(EntityManager em, Entity place)
        {
            int n = 0;
            foreach (Item f in ItemCatalog.Foods) n += TravelPacks.Free(em, f, place);
            return n;
        }

        /// <summary>A comida mais farta do estoque de um assentamento fora do que já está reservado (default: nenhuma).</summary>
        public static Item PlentifulFood(EntityManager em, Entity place, out int most)
        {
            Item best = default;
            most = 0;
            foreach (Item f in ItemCatalog.Foods)
            {
                int free = TravelPacks.Free(em, f, place);
                if (free > most) { most = free; best = f; }
            }
            return best;
        }

        /// <summary>A parte de cada um nas provisões, da comida mais farta, para buscar na pilha antes de partir.</summary>
        static void GiveProvisions(EntityManager em, Entity group, List<Entity> members, Entity place, int need)
        {
            int each = (need + members.Count - 1) / members.Count;
            int left = need;
            foreach (Entity m in members)
            {
                int want = math.min(each, left);
                if (want <= 0) break;
                // Um farnel é de uma comida só.
                Item best = PlentifulFood(em, place, out int most);
                if (most <= 0) break;
                int take = math.min(want, most);
                TravelPacks.Add(em, group, m, place, best, take, PackInto.Lunch);
                left -= take;
            }
        }

        public static Entity PartyOf(EntityManager em, int villagerId)
        {
            using var q = em.CreateEntityQuery(typeof(ExpeditionParty), typeof(ExpeditionMember));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity p in all)
                foreach (ExpeditionMember m in em.GetBuffer<ExpeditionMember>(p))
                    if (m.Id == villagerId && !m.Dead) return p;
            return Entity.Null;
        }

        /// <summary>O grupo de viagem da expedição (Null se ninguém dela está na estrada).</summary>
        static Entity GroupOf(EntityManager em, Entity party)
        {
            foreach (ExpeditionMember m in em.GetBuffer<ExpeditionMember>(party))
            {
                if (m.Dead) continue;
                Entity v = ColonyLog.Find(em, m.Id);
                if (v != Entity.Null && Travel.InGroup(em, v, out Entity g, out _)) return g;
            }
            return Entity.Null;
        }

        // ------------------------------------------------------------------ no destino

        /// <summary>
        /// Chamado pela viagem quando o grupo da expedição chega ao destino (ainda na estrada, sem
        /// corpo): a primeira vez marca o meio dia de exploração e sorteia as pilhas; true quando a
        /// exploração acabou e o grupo deve voltar.
        /// </summary>
        public static bool Explore(EntityManager em, Entity group, double now)
        {
            Entity party = Entity.Null;
            using (var q = em.CreateEntityQuery(typeof(ExpeditionParty)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity p in all) if (GroupOf(em, p) == group) { party = p; break; }
            if (party == Entity.Null) return true;
            ExpeditionParty e = em.GetComponentData<ExpeditionParty>(party);
            if (e.Lost) return true;
            if (e.ExploreUntil > 0) return now >= e.ExploreUntil;
            e.ExploreUntil = now + JourneyRules.ExploreDays * WorldTime.DayLength;
            // As pilhas: uma por membro que tenha o que trazer.
            var random = Unity.Mathematics.Random.CreateFromIndex(e.Seed);
            DynamicBuffer<ExpeditionMember> members = em.GetBuffer<ExpeditionMember>(party);
            for (int i = 0; i < members.Length; i++)
            {
                ExpeditionMember m = members[i];
                Item[] finds = JourneyRules.Finds(m.Job, out int min, out int max);
                if (finds == null || m.Dead) continue;
                if (m.Count < 0) { m.Count = 0; members[i] = m; continue; } // perdida num perigo antes de chegar
                m.Find = finds[random.NextInt(finds.Length)];
                m.Count = random.NextInt(min, max + 1);
                members[i] = m;
            }
            // As regiões por onde passou: as da rota, e a faixa de 3 de largura no destino.
            DynamicBuffer<ExpeditionRegion> seen = em.GetBuffer<ExpeditionRegion>(party);
            var set = new HashSet<int2>();
            foreach (TravelStep s in em.GetBuffer<TravelStep>(group, true)) set.Add(Regions.Of(s.Cell.xz));
            int2 end = Regions.Of(e.Destination.xz);
            int2 across = new int2(-e.Toward.y, e.Toward.x);
            for (int w = -1; w <= 1; w++) set.Add(end + across * w);
            foreach (int2 r in set) seen.Add(new ExpeditionRegion { Region = r });
            em.SetComponentData(party, e);
            ColonyLog.Post(em, "A expedição chegou ao destino e explora por meio dia.", MessageKind.Villager, e.Destination);
            return false;
        }

        /// <summary>
        /// EXTRA-4: chamada de volta na estrada. As regiões da rota até ali ficam para o mapa; o que já
        /// tivesse sido achado no destino fica por lá (a exploração não acabou).
        /// </summary>
        internal static void CalledBack(EntityManager em, Entity group)
        {
            Entity party = Entity.Null;
            using (var q = em.CreateEntityQuery(typeof(ExpeditionParty)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity p in all) if (GroupOf(em, p) == group) { party = p; break; }
            if (party == Entity.Null) return;
            ExpeditionParty e = em.GetComponentData<ExpeditionParty>(party);
            e.CalledBack = true;
            em.SetComponentData(party, e);
            DynamicBuffer<ExpeditionMember> members = em.GetBuffer<ExpeditionMember>(party);
            for (int i = 0; i < members.Length; i++)
            {
                ExpeditionMember m = members[i];
                m.Count = 0;
                members[i] = m;
            }
            if (e.ExploreUntil > 0) return; // chegou: as da rota inteira já estão anotadas
            var set = new HashSet<int2>();
            int lead = (int)em.GetComponentData<TravelGroup>(group).Progress;
            DynamicBuffer<TravelStep> route = em.GetBuffer<TravelStep>(group, true);
            for (int i = 0; i <= lead && i < route.Length; i++) set.Add(Regions.Of(route[i].Cell.xz));
            DynamicBuffer<ExpeditionRegion> seen = em.GetBuffer<ExpeditionRegion>(party);
            foreach (int2 r in set) seen.Add(new ExpeditionRegion { Region = r });
        }

        // ------------------------------------------------------------------ a cada instante

        /// <summary>Perigos por dia fora, a chegada em casa e o fim da expedição (VillagerSystem, a cada quadro).</summary>
        public static void Tick(EntityManager em, double now)
        {
            using var q = em.CreateEntityQuery(typeof(ExpeditionParty));
            if (q.IsEmpty) return;
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity party in all)
            {
                ExpeditionParty e = em.GetComponentData<ExpeditionParty>(party);
                Entity group = GroupOf(em, party);
                // Os perigos: uma rolagem por dia fora (a primeira, no mais tardar, ao chegar).
                int due = (int)math.floor((now - e.Left) / WorldTime.DayLength);
                if (e.ExploreUntil > 0) due = math.max(1, due);
                while (group != Entity.Null && !e.Lost && e.Rolled < due)
                {
                    e.Rolled++;
                    em.SetComponentData(party, e);
                    Danger(em, party, now);
                    e = em.GetComponentData<ExpeditionParty>(party);
                    if (e.Lost) Travel.Recall(em, group);
                }
                if (group != Entity.Null) continue;
                // Ninguém na estrada: em casa (ou não partiu).
                bool walking = false;
                foreach (ExpeditionMember m in em.GetBuffer<ExpeditionMember>(party))
                {
                    Entity v = ColonyLog.Find(em, m.Id);
                    if (v != Entity.Null && em.HasComponent<OnJourney>(v)) walking = true;
                }
                if (walking) continue;
                if (e.ExploreUntil <= 0 && !e.Lost && !e.CalledBack)
                {
                    ColonyLog.Post(em, "A expedição não partiu.", MessageKind.Villager, e.Home);
                    em.DestroyEntity(party);
                    continue;
                }
                Back(em, party, now);
            }
        }

        /// <summary>Uma rolagem de perigo: com lutador o grupo vence; sem, um volta ferido e uma pilha se perde.</summary>
        static void Danger(EntityManager em, Entity party, double now)
        {
            ExpeditionParty e = em.GetComponentData<ExpeditionParty>(party);
            var random = Unity.Mathematics.Random.CreateFromIndex(e.Seed + (uint)e.Rolled * 7919u);
            float chance = JourneyRules.DangerChance(Defense.Rules(em).Difficulty);
            bool danger = JourneyRules.ForceDanger ?? random.NextFloat() < chance;
            if (!danger) return;
            DynamicBuffer<ExpeditionMember> members = em.GetBuffer<ExpeditionMember>(party);
            var fighters = new List<int>();
            var alive = new List<int>();
            bool healer = false;
            for (int i = 0; i < members.Length; i++)
            {
                if (members[i].Dead) continue;
                alive.Add(i);
                if (JourneyRules.Fighter(members[i].Job)) fighters.Add(i);
                healer |= members[i].Job == Profession.Healer;
            }
            if (alive.Count == 0) return;
            string story;
            if (fighters.Count > 0)
            {
                story = "Enfrentaram um perigo e venceram";
                if (random.NextFloat() < JourneyRules.FighterWoundChance)
                {
                    int i = fighters[random.NextInt(fighters.Count)];
                    story += Wound(em, party, i, JourneyRules.FighterWoundHealth, healer, mayDie: false, ref random) ? "; um lutador se feriu" : "";
                }
            }
            else
            {
                int i = alive[random.NextInt(alive.Count)];
                // Uma pilha se perde (a primeira que houver).
                members = em.GetBuffer<ExpeditionMember>(party);
                for (int k = 0; k < members.Length; k++)
                {
                    ExpeditionMember m = members[k];
                    if (m.Count <= 0 || m.Dead) continue;
                    m.Count = 0;
                    members[k] = m;
                    break;
                }
                // Sem pilha sorteada ainda (antes do destino): a primeira que for achada se perde.
                e = em.GetComponentData<ExpeditionParty>(party);
                if (e.ExploreUntil <= 0) LoseNextPile(em, party);
                Wound(em, party, i, JourneyRules.WoundHealth, healer, mayDie: !healer, ref random);
                story = "Um perigo na estrada: houve ferido e perderam parte do que traziam";
            }
            e = em.GetComponentData<ExpeditionParty>(party);
            string text = e.Story.ToString();
            text = string.IsNullOrEmpty(text) ? story : text + ". " + story;
            e.Story = default;
            e.Story.CopyFromTruncated(text);
            em.SetComponentData(party, e);
        }

        /// <summary>Marca para perder a primeira pilha que o grupo achar (o perigo veio antes do destino).</summary>
        static void LoseNextPile(EntityManager em, Entity party)
        {
            DynamicBuffer<ExpeditionMember> members = em.GetBuffer<ExpeditionMember>(party);
            for (int k = 0; k < members.Length; k++)
            {
                ExpeditionMember m = members[k];
                if (m.Dead || JourneyRules.Finds(m.Job, out _, out _) == null || m.Count < 0) continue;
                m.Count = -1; // -1: a pilha dele já se perdeu
                members[k] = m;
                return;
            }
        }

        /// <summary>Fere um membro (vida a esta fração; com curandeiro, mais 20%). Uma dose de cura
        /// levada anula a ferida (H4-2). Pode morrer na estrada (25%). True se ficou ferido.</summary>
        static bool Wound(EntityManager em, Entity party, int index, float health, bool healer, bool mayDie, ref Unity.Mathematics.Random random)
        {
            DynamicBuffer<ExpeditionMember> members = em.GetBuffer<ExpeditionMember>(party);
            ExpeditionMember m = members[index];
            Entity v = ColonyLog.Find(em, m.Id);
            if (v == Entity.Null) return false;
            if (em.HasComponent<CarriedPotion>(v) && em.GetComponentData<CarriedPotion>(v).Kind == Potion.Healing && em.GetComponentData<CarriedPotion>(v).Count > 0)
            {
                // A dose de cura levada anula o "volta ferido" (e salva quem morreria).
                CarriedPotion c = em.GetComponentData<CarriedPotion>(v);
                if (--c.Count <= 0) em.RemoveComponent<CarriedPotion>(v);
                else em.SetComponentData(v, c);
                return false;
            }
            bool dies = mayDie && (JourneyRules.ForceDeath ?? random.NextFloat() < JourneyRules.DeathChance);
            if (dies)
            {
                m.Dead = true;
                m.Count = 0;
                members[index] = m;
                bool cartographer = m.Id == em.GetComponentData<ExpeditionParty>(party).Cartographer;
                string name = em.GetComponentData<Villager>(v).Name.ToString();
                ColonyLog.Post(em, $"{name} morreu na estrada, na expedição.", MessageKind.Danger, null, m.Id);
                Defense.Die(em, v, "na expedição");
                if (cartographer)
                {
                    ExpeditionParty e = em.GetComponentData<ExpeditionParty>(party);
                    e.Lost = true;
                    em.SetComponentData(party, e);
                }
                return false;
            }
            m.Wounded = true;
            members[index] = m;
            VillagerNeeds n = em.GetComponentData<VillagerNeeds>(v);
            n.Health = math.min(n.Health, math.saturate(health + (healer ? JourneyRules.HealerBonus : 0f)));
            em.SetComponentData(v, n);
            return true;
        }

        /// <summary>Em casa: cada um traz na mão a sua pilha (ferido fraco demais deixa no chão), as
        /// regiões ficam conhecidas (se o cartógrafo voltou), o feito e o pensamento, e o diário conta.</summary>
        static void Back(EntityManager em, Entity party, double now)
        {
            ExpeditionParty e = em.GetComponentData<ExpeditionParty>(party);
            Entity colony = Colony.Ensure(em);
            var members = new List<ExpeditionMember>();
            foreach (ExpeditionMember m in em.GetBuffer<ExpeditionMember>(party)) members.Add(m);
            var regions = new List<int2>();
            foreach (ExpeditionRegion r in em.GetBuffer<ExpeditionRegion>(party)) regions.Add(r.Region);
            em.DestroyEntity(party);

            bool cartographerBack = !e.Lost;
            foreach (ExpeditionMember m in members) if (m.Id == e.Cartographer && m.Dead) cartographerBack = false;
            if (cartographerBack)
            {
                if (!em.HasBuffer<KnownRegion>(colony)) em.AddBuffer<KnownRegion>(colony);
                foreach (int2 r in regions)
                    if (!Known(em, colony, r)) em.GetBuffer<KnownRegion>(colony).Add(new KnownRegion { Region = r });
                Meet(em, colony);
            }
            // M-016: com a vila sem estandarte o grupo chega a outro lugar de pé: quem mora na vila passa a morar ali.
            var map = new SettlementMap();
            map.Refresh(em);
            string refuge = null;
            foreach (ExpeditionMember m in members)
            {
                Entity v = m.Dead || map.Single ? Entity.Null : ColonyLog.Find(em, m.Id);
                if (v == Entity.Null) continue;
                Entity at = map.Of(em.GetComponentData<VillagerBody>(v).Position);
                if (at == map.Village || at == Settlements.HomeOf(em, v) || !SettlementRules.Lived(em.GetComponentData<Settlement>(at).Kind)) continue;
                Settlements.SetHome(em, v, at);
                refuge = Settlements.Name(em, at);
            }
            var brought = new List<string>();
            int piles = 0;
            foreach (ExpeditionMember m in members)
            {
                if (m.Dead) continue;
                Entity v = ColonyLog.Find(em, m.Id);
                if (v == Entity.Null) continue;
                if (!e.CalledBack)
                {
                    Deeds.Add(em, v, DeedKind.Explored);
                    Marks.OnExpeditionReturned(em, v); // H3-4: three make them Travelled
                }
                Thoughts.Add(em, v, ThoughtKind.ReturnedFromJourney, now);
                if (m.Count <= 0) continue;
                piles++;
                brought.Add($"{m.Count} {ItemCatalog.Name(m.Find).ToLowerInvariant()}");
                int3 feet = em.GetComponentData<VillagerBody>(v).Feet;
                bool weak = em.HasComponent<KnockedOut>(v) || em.GetComponentData<VillagerNeeds>(v).Health < VillagerRules.WeakBelow;
                Carrying c = em.GetComponentData<Carrying>(v);
                if (weak || c.Count > 0)
                {
                    // Ferido demais para carregar (ou com as mãos ocupadas): a pilha fica no chão para um carregador.
                    StockpileOps.Drop(em, m.Find, m.Count, feet, FlowCause.Found);
                    continue;
                }
                em.SetComponentData(v, new Carrying { Item = m.Find, Count = m.Count, UnitCost = ItemCatalog.Value(m.Find), From = FlowCause.Found });
            }
            string story = e.Story.ToString();
            string text = (e.CalledBack ? "A expedição chamada de volta chegou" : $"A expedição voltou com {piles} {(piles == 1 ? "pilha" : "pilhas")}") + (brought.Count > 0 ? ": " + string.Join(", ", brought) : "") + "."
                + (string.IsNullOrEmpty(story) ? "" : " " + story + ".")
                + (cartographerBack ? " As regiões do caminho ficaram no mapa." : " Sem o cartógrafo, nada ficou no mapa.");
            if (refuge != null) text += $" O grupo passa a morar em {refuge}.";
            ColonyLog.Post(em, text, MessageKind.Villager, e.Home, e.Cartographer);
        }

        // ------------------------------------------------------------------ vizinhos e regiões

        /// <summary>Any town not met yet whose region is next to one the village knows is met now:
        /// its first trader is on the way, and the diary says so.</summary>
        public static int Meet(EntityManager em, Entity colony)
        {
            using var q = em.CreateEntityQuery(typeof(Town));
            using var towns = q.ToEntityArray(Allocator.Temp);
            double now = em.GetComponentData<WorldTime>(colony).Seconds;
            int met = 0;
            foreach (Entity e in towns)
            {
                Town t = em.GetComponentData<Town>(e);
                if (t.Known) continue;
                int2 r = Regions.Of(t.Location);
                bool near = false;
                for (int dz = -1; dz <= 1 && !near; dz++)
                for (int dx = -1; dx <= 1 && !near; dx++)
                    near = Known(em, colony, r + new int2(dx, dz));
                if (!near) continue;
                t.Known = true;
                t.NextTrader = now + WorldTime.DayLength * 0.5;
                t.NextDay = now + WorldTime.DayLength;
                em.SetComponentData(e, t);
                met++;
                ColonyLog.Post(em, $"Primeiro contato: {t.Name}, {t.Description}. Um mercador deles deve chegar logo.", MessageKind.Trade);
            }
            return met;
        }

        /// <summary>Tests and old habits: every town met at once.</summary>
        public static void MeetAll(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(Town));
            using var towns = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in towns)
            {
                Town t = em.GetComponentData<Town>(e);
                t.Known = true;
                em.SetComponentData(e, t);
            }
        }

        public static bool Known(EntityManager em, Entity colony, int2 region)
        {
            if (!em.HasBuffer<KnownRegion>(colony)) return false;
            foreach (KnownRegion k in em.GetBuffer<KnownRegion>(colony)) if (k.Region.Equals(region)) return true;
            return false;
        }

        // ------------------------------------------------------------------ save

        [Serializable]
        public sealed class MemberSave { public int id, job, find, count; public bool wounded, dead; }

        [Serializable]
        public sealed class PartySave
        {
            public int cartographer, towardX, towardZ, rolled;
            public GameSave.V3 home, destination;
            public double left, exploreUntil;
            public bool lost, calledBack;
            public uint seed;
            public string story;
            public List<MemberSave> members = new List<MemberSave>();
            public List<int> regions = new List<int>();
        }

        public static List<PartySave> Capture(EntityManager em)
        {
            var list = new List<PartySave>();
            using var q = em.CreateEntityQuery(typeof(ExpeditionParty));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity p in all)
            {
                ExpeditionParty e = em.GetComponentData<ExpeditionParty>(p);
                var dto = new PartySave
                {
                    cartographer = e.Cartographer, towardX = e.Toward.x, towardZ = e.Toward.y, rolled = e.Rolled,
                    home = new GameSave.V3(e.Home), destination = new GameSave.V3(e.Destination),
                    left = e.Left, exploreUntil = e.ExploreUntil, lost = e.Lost, calledBack = e.CalledBack, seed = e.Seed, story = e.Story.ToString(),
                };
                foreach (ExpeditionMember m in em.GetBuffer<ExpeditionMember>(p))
                    dto.members.Add(new MemberSave { id = m.Id, job = (int)m.Job, find = (int)m.Find, count = m.Count, wounded = m.Wounded, dead = m.Dead });
                foreach (ExpeditionRegion r in em.GetBuffer<ExpeditionRegion>(p)) { dto.regions.Add(r.Region.x); dto.regions.Add(r.Region.y); }
                list.Add(dto);
            }
            return list;
        }

        public static void Restore(EntityManager em, List<PartySave> saved)
        {
            using (var q = em.CreateEntityQuery(typeof(ExpeditionParty)))
                em.DestroyEntity(q);
            if (saved == null) return;
            foreach (PartySave dto in saved)
            {
                Entity p = em.CreateEntity(typeof(ExpeditionParty), typeof(ExpeditionMember), typeof(ExpeditionRegion));
                em.SetName(p, "Expedição");
                var e = new ExpeditionParty
                {
                    Cartographer = dto.cartographer, Toward = new int2(dto.towardX, dto.towardZ), Rolled = dto.rolled,
                    Home = dto.home.I, Destination = dto.destination.I, Left = dto.left, ExploreUntil = dto.exploreUntil, Lost = dto.lost, CalledBack = dto.calledBack, Seed = dto.seed,
                };
                e.Story.CopyFromTruncated(dto.story ?? "");
                em.SetComponentData(p, e);
                DynamicBuffer<ExpeditionMember> members = em.GetBuffer<ExpeditionMember>(p);
                foreach (MemberSave m in dto.members)
                    members.Add(new ExpeditionMember { Id = m.id, Job = (Profession)m.job, Find = (Item)m.find, Count = m.count, Wounded = m.wounded, Dead = m.dead });
                DynamicBuffer<ExpeditionRegion> regions = em.GetBuffer<ExpeditionRegion>(p);
                for (int i = 0; i + 1 < dto.regions.Count; i += 2) regions.Add(new ExpeditionRegion { Region = new int2(dto.regions[i], dto.regions[i + 1]) });
            }
        }
    }
}
