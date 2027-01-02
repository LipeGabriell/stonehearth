using System;
using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Bancada, família Vila: aldeões, estoque, necessidades, saúde, idade, XP, milícia,
    /// posto, cidade, peças prontas e um cômodo pronto. Usa as mesmas chamadas dos testes.</summary>
    static class BenchVillage
    {
        const string F = "vila";

        static readonly Dictionary<string, Quality> Qualities = new Dictionary<string, Quality>
        {
            { "comum", Quality.Common }, { "fina", Quality.Fine }, { "excelente", Quality.Excellent }, { "obra-prima", Quality.Masterpiece },
        };

        public static void Register()
        {
            DebugBench.Register(F, "vila", "[aldeoes=12] [comida=200] [tora=0] [pedra=0]", "Completa a vila: aldeões até N (trabalhadores), pão e materiais no estoque, necessidades cheias.", Village);
            DebugBench.Register(F, "aldeoes","n=1 [oficio=trabalhador] [nivel=0] [em=vila]", "Cria N aldeões (nível de 0, Aprendiz, a 4, Mestre).", Spawn);
            DebugBench.Register(F, "esquadrao", "[nivel=4] [entrosamento=90] [em=vila] [frente=leste]", "Dez guerreiros com o mesmo equipamento, já num esquadrão: um cavaleiro, cinco guardas (dois de elmo), três arqueiros e um curandeiro. Só o nível e o entrosamento mudam.", Squad_);
            DebugBench.Register(F, "bando", "[n=14] [em=aqui]", "Orcs em fileiras, cada um no seu lugar, já atrás da vila.", Band);
            DebugBench.Register(F, "placar", "[zerar=nao]", "A conta da luta desde a última vez que se zerou: tempo, vida perdida, caídos, trocas, golpes em área desviados e tiros com aliado na linha.", Tally);
            DebugBench.Register(F, "dar", "item=pao [n=20] [qualidade=comum]", "Põe itens no estoque (nas pilhas da vila; sem lugar, numa pilha nova junto do estandarte). qualidade= vale para móveis.", Give);
            DebugBench.Register(F, "tirar", "item=pao [n=20]", "Tira itens das pilhas da vila.", Take);
            DebugBench.Register(F, "encher", "[quem=todos]", "Enche as necessidades (comida, energia, humor e saúde em 1).", Fill);
            DebugBench.Register(F, "adoecer", "[quem=1] [tipo=resfriado|febre]", "Adoece (resfriado de 2 dias, ou febre).", Sicken);
            DebugBench.Register(F, "curar", "[quem=todos]", "Cura a doença e levanta quem está caído.", Cure);
            DebugBench.Register(F, "ferir", "[quem=1]", "Derruba (caído e ferido, como numa luta).", Hurt);
            DebugBench.Register(F, "matar", "[quem=1]", "Mata o aldeão (Defense.Die).", Kill);
            DebugBench.Register(F, "crianca", "[quem=1] [idade=0]", "Torna criança (idade em dias; cresce em 10).", MakeChild);
            DebugBench.Register(F, "idoso", "[quem=1]", "Não há idoso no jogo: aposenta o aldeão (só lazer), o mais perto disso.", MakeOld);
            DebugBench.Register(F, "xp", "[quem=1] n=200", "Soma XP ao ofício atual (200 praticante, 600 experiente, 1500 especialista, 3500 mestre).", GiveXp);
            DebugBench.Register(F, "milicia", "[acao=chamar|dispensar] [n=todos] [lancas=4]", "Marca adultos para a milícia, põe um suporte com lanças junto do estandarte e convoca.", Militia_);
            DebugBench.Register(F, "posto", "[em=aqui] [moradores=2]", "Funda um posto avançado pronto no ponto, com moradores levados da vila.", Outpost);
            DebugBench.Register(F, "cidade", "[em=aqui] [moradores=4]", "Funda um posto e dá a carta de cidade na hora (com a mesa do prefeito e o prefeito).", City);
            DebugBench.Register(F, "por", "tipo=Workbench [em=aqui] [rot=0] [forcar=nao]", "Põe uma peça pronta (sem obra): oficina, móvel, máquina, estrutura (nome do PartKind).", Put);
            DebugBench.Register(F, "comodo", "[em=aqui] [largura=6] [fundo=5]", "Ergue um cômodo simples pronto (paredes, telhado e porta), sem obra nem material.", Room);
        }

        // --------------------------------------------------------------- aldeões

        static string Village(BenchCall c)
        {
            int want = math.clamp(c.Int("aldeoes", 12), 0, 200);
            int have = c.Villagers().Count;
            var random = Unity.Mathematics.Random.CreateFromIndex((uint)(c.Now * 5.0) + 3u);
            Profession[] trades = { Profession.Worker, Profession.Farmer, Profession.Carpenter, Profession.Guard, Profession.Worker, Profession.Mason, Profession.Archer, Profession.Cook };
            for (int i = have; i < want; i++)
            {
                int3 feet = c.Ground(c.Banner.xz + new int2(random.NextInt(-5, 6), random.NextInt(-5, 6)), c.Banner.y);
                ColonySetup.SpawnVillager(c.Em, ColonySetup.RandomName(ref random), feet, trades[i % trades.Length], random.NextUInt(1, uint.MaxValue));
            }
            var gifts = new List<string>();
            foreach ((string key, Item item) in new[] { ("comida", Item.Bread), ("tora", Item.Log), ("pedra", Item.Stone) })
            {
                int n = c.Int(key, key == "comida" ? 200 : 0);
                if (n <= 0) continue;
                Deposit(c, item, n);
                gifts.Add($"{n} {ItemCatalog.Name(item)}");
            }
            foreach (Entity v in c.Villagers()) c.Em.SetComponentData(v, new VillagerNeeds { Food = 1f, Energy = 1f, Mood = 1f, Health = 1f });
            return $"Vila com {c.Villagers().Count} aldeões{(gifts.Count > 0 ? "; " + string.Join(", ", gifts) : "")}.";
        }

        static string Spawn(BenchCall c)
        {
            int n = math.clamp(c.Int("n", 1), 1, 200);
            Profession p = c.Has("oficio") ? BenchCall.ProfessionNamed(c.Str("oficio")) : Profession.Worker;
            int level = math.clamp(c.Int("nivel", 0), 0, 4);
            int3 at = c.Pos("em", "vila");
            var random = Unity.Mathematics.Random.CreateFromIndex((uint)(c.Now * 7.0) + 17u);
            var made = new List<Entity>();
            for (int i = 0; i < n; i++)
            {
                int3 feet = c.Ground(at.xz + new int2(random.NextInt(-3, 4), random.NextInt(-3, 4)), at.y);
                Entity v = ColonySetup.SpawnVillager(c.Em, ColonySetup.RandomName(ref random), feet, p, random.NextUInt(1, uint.MaxValue));
                Villager who = c.Em.GetComponentData<Villager>(v);
                who.Experience = XpFor(level);
                c.Em.SetComponentData(v, who);
                made.Add(v);
            }
            DebugBench.LastSpot = at;
            return $"{n} aldeão(ões) ({Professions.Name(p)}, nível {level}): {c.Names(made)}.";
        }

        static string Squad_(BenchCall c)
        {
            int level = math.clamp(c.Int("nivel", 4), 0, 4);
            float bond = math.clamp(c.Float("entrosamento", 90f), 0f, 100f);
            int3 at = c.Pos("em", "vila");
            int2 ahead = c.Str("frente", "leste") switch { "norte" => new int2(0, 1), "sul" => new int2(0, -1), "oeste" => new int2(-1, 0), _ => new int2(1, 0) }, side = new int2(-ahead.y, ahead.x);
            Profession[] trades = { Profession.Knight, Profession.Archer, Profession.Guard, Profession.Healer, Profession.Guard, Profession.Archer, Profession.Guard, Profession.Guard, Profession.Archer, Profession.Guard };
            var random = Unity.Mathematics.Random.CreateFromIndex(77u);
            var ids = new List<int>();
            for (int i = 0; i < trades.Length; i++)
            {
                int3 feet = c.Ground(at.xz + side * (i % 5 * 3 - 6) - ahead * (i / 5 * 3), at.y);
                Entity v = ColonySetup.SpawnVillager(c.Em, ColonySetup.RandomName(ref random), feet, trades[i], random.NextUInt(1, uint.MaxValue));
                Villager who = c.Em.GetComponentData<Villager>(v);
                who.Experience = XpFor(level);
                who.Stats = new VillagerStats { Mind = 3, Body = 3, Spirit = 3 };
                who.Trait = default;
                c.Em.SetComponentData(v, who);
                var gear = new Equipment { Helmet = i is 0 or 2 or 4 };
                if (c.Em.HasComponent<Equipment>(v)) c.Em.SetComponentData(v, gear); else c.Em.AddComponentData(v, gear);
                c.Em.SetComponentData(v, new VillagerNeeds { Food = 1f, Energy = 1f, Mood = 1f, Health = 1f });
                ids.Add(who.Id);
            }
            int squad = Squads.Make(c.Em, ids);
            Squads.SetBond(c.Em, squad, bond);
            DebugBench.LastSpot = at;
            return $"Dez guerreiros de nível {level} e entrosamento {bond:0} em {at}.";
        }

        static string Band(BenchCall c)
        {
            int n = math.clamp(c.Int("n", 14), 1, 60);
            int3 at = c.Pos("em", "aqui");
            RaidSystem raids = c.Em.World.GetExistingSystemManaged<RaidSystem>() ?? throw new BenchError("Este mundo não tem ataques.");
            int2 ahead = c.Banner.xz - at.xz;
            ahead = math.abs(ahead.x) >= math.abs(ahead.y) ? new int2(ahead.x >= 0 ? 1 : -1, 0) : new int2(0, ahead.y >= 0 ? 1 : -1);
            var side = new int2(-ahead.y, ahead.x);
            for (int i = 0; i < n; i++) raids.Spawn(c.Ground(at.xz + side * (i % 5 * 3 - 6) - ahead * (i / 5 * 3), at.y), RaiderKind.Raider);
            DebugBench.LastSpot = at;
            return $"{n} orcs em fileiras em {at}.";
        }

        static string Tally(BenchCall c)
        {
            VillagerSystem sim = c.Em.World.GetExistingSystemManaged<VillagerSystem>();
            if (sim == null) throw new BenchError("Este mundo não tem a vila.");
            string said = sim.Tally.ToString();
            if (c.Bool("zerar", false)) sim.Tally = new BattleTally();
            return said;
        }

        /// <summary>XP do nível (TradeLevels: 0 Aprendiz a 4 Mestre).</summary>
        public static int XpFor(int level) => TradeLevels.XpAt(level);

        static List<Entity> Piles(EntityManager em)
        {
            List<Entity> piles = BenchCall.All<Stockpile>(em);
            piles.RemoveAll(e => !em.HasBuffer<StockpileSlot>(e));
            return piles;
        }

        static string Give(BenchCall c)
        {
            Item item = BenchCall.ItemNamed(c.Word("item"));
            int n = math.clamp(c.Int("n", 20), 1, 100000);
            int left = n - Deposit(c, item, n);
            string q = "";
            if (c.Has("qualidade"))
            {
                Quality quality = c.Pick("qualidade", c.Str("qualidade"), Qualities);
                // Gancho de qualidade: hoje só móveis têm qualidade (FineGoods); o ramo de ofícios amplia.
                if (quality != Quality.Common && Hearth.Village.Qualities.Applies(item)) { FineStock.Add(FineStock.Of(c.Em), item, quality, n - left); q = $" ({Hearth.Village.Qualities.Name(quality)})"; }
                else if (quality != Quality.Common) q = " (sem qualidade: este item não tem)";
            }
            return $"+{n - left} {ItemCatalog.Name(item)}{q} no estoque.";
        }

        /// <summary>Nas pilhas da vila; o que sobrar, numa pilha nova junto do estandarte. Devolve quanto entrou.</summary>
        static int Deposit(BenchCall c, Item item, int n)
        {
            int left = n;
            foreach (Entity pile in Piles(c.Em))
            {
                if (left <= 0) break;
                left -= StockpileOps.Deposit(c.Em.GetBuffer<StockpileSlot>(pile), item, left);
            }
            if (left > 0)
            {
                // Uma pilha nova ao lado do estandarte, do tamanho que precisa.
                int cells = (left + Stockpile.SlotCapacity - 1) / Stockpile.SlotCapacity;
                int side = math.max(2, (int)math.ceil(math.sqrt(cells)));
                int3 corner = FreeCorner(c, side);
                Entity pile = StockpileOps.Create(c.Em, corner, new int2(side, side));
                left -= StockpileOps.Deposit(c.Em.GetBuffer<StockpileSlot>(pile), item, left);
            }
            return n - left;
        }

        /// <summary>Um canto ao lado do estandarte sem outra pilha: duas no mesmo lugar e quem busca olha sempre a errada.</summary>
        static int3 FreeCorner(BenchCall c, int side)
        {
            for (int k = 0; ; k++)
            {
                int3 corner = c.Ground(c.Banner.xz + new int2(-side - 3, 3 + k * (side + 1)), c.Banner.y);
                bool free = true;
                foreach (Entity other in Piles(c.Em))
                {
                    Stockpile sp = c.Em.GetComponentData<Stockpile>(other);
                    for (int x = 0; x < side && free; x++)
                        for (int z = 0; z < side && free; z++) free = !sp.Contains(new int3(corner.x + x, sp.Min.y, corner.z + z));
                }
                if (free || k == 20) return corner;
            }
        }

        static string Take(BenchCall c)
        {
            Item item = BenchCall.ItemNamed(c.Word("item"));
            int n = math.clamp(c.Int("n", 20), 1, 100000);
            int taken = 0;
            foreach (Entity pile in Piles(c.Em))
            {
                if (taken >= n) break;
                taken += StockpileOps.Withdraw(c.Em.GetBuffer<StockpileSlot>(pile), item, n - taken);
            }
            return $"-{taken} {ItemCatalog.Name(item)} do estoque.";
        }

        static string Fill(BenchCall c)
        {
            List<Entity> who = c.Who("todos");
            foreach (Entity v in who)
                c.Em.SetComponentData(v, new VillagerNeeds { Food = 1f, Energy = 1f, Mood = 1f, Health = 1f });
            return $"Necessidades cheias: {who.Count} aldeão(ões).";
        }

        static string Sicken(BenchCall c)
        {
            List<Entity> who = c.Who("1");
            string kind = DebugBench.Normalize(c.Str("tipo", "resfriado"));
            foreach (Entity v in who)
            {
                Illness ill = kind switch
                {
                    "febre" => Colds.Fever(c.Time.Day),
                    "resfriado" => Colds.Cold(c.Now),
                    _ => throw new BenchError("tipo= resfriado ou febre."),
                };
                if (c.Em.HasComponent<Illness>(v)) c.Em.SetComponentData(v, ill);
                else c.Em.AddComponentData(v, ill);
            }
            return $"Doente(s) ({kind}): {c.Names(who)}.";
        }

        static string Cure(BenchCall c)
        {
            List<Entity> who = c.Who("todos");
            int n = 0;
            foreach (Entity v in who)
            {
                if (c.Em.HasComponent<Illness>(v)) { Colds.Recover(c.Em, v, c.Now); n++; }
                if (c.Em.HasComponent<KnockedOut>(v)) { c.Em.RemoveComponent<KnockedOut>(v); n++; }
                VillagerNeeds needs = c.Em.GetComponentData<VillagerNeeds>(v);
                needs.Health = 1f;
                c.Em.SetComponentData(v, needs);
            }
            return $"Curado(s): {n} caso(s).";
        }

        static string Hurt(BenchCall c)
        {
            List<Entity> who = c.Who("1");
            foreach (Entity v in who) Defense.KnockDown(c.Em, v, c.Now);
            return $"Caído(s): {c.Names(who)}.";
        }

        static string Kill(BenchCall c)
        {
            List<Entity> who = c.Who("1");
            string names = c.Names(who);
            foreach (Entity v in who) Defense.Die(c.Em, v, "pela bancada de testes");
            return $"Morto(s): {names}.";
        }

        static string MakeChild(BenchCall c)
        {
            List<Entity> who = c.Who("1");
            foreach (Entity v in who)
            {
                Villager villager = c.Em.GetComponentData<Villager>(v);
                villager.CanHaul = villager.CanBuild = false;
                villager.Profession = Profession.Worker;
                c.Em.SetComponentData(v, villager);
                var child = new Child { AgeDays = c.Float("idade", 0f) };
                if (c.Em.HasComponent<Child>(v)) c.Em.SetComponentData(v, child);
                else c.Em.AddComponentData(v, child);
            }
            return $"Criança(s): {c.Names(who)}.";
        }

        static string MakeOld(BenchCall c)
        {
            List<Entity> who = c.Who("1");
            foreach (Entity v in who)
            {
                Villager villager = c.Em.GetComponentData<Villager>(v);
                villager.Retired = true;
                c.Em.SetComponentData(v, villager);
            }
            return $"Aposentado(s) (o jogo não tem idoso): {c.Names(who)}.";
        }

        static string GiveXp(BenchCall c)
        {
            List<Entity> who = c.Who("1");
            int n = c.Int("n", TradeLevels.PractitionerAt);
            foreach (Entity v in who)
            {
                Villager villager = c.Em.GetComponentData<Villager>(v);
                villager.Experience = math.max(0, villager.Experience + n);
                c.Em.SetComponentData(v, villager);
            }
            return $"+{n} XP: {c.Names(who)}.";
        }

        static string Militia_(BenchCall c)
        {
            Entity colony = c.ColonyEntity;
            string action = DebugBench.Normalize(c.Str("acao", c.Positional(0, "chamar")));
            if (action == "dispensar") { Militia.Dismiss(c.Em, colony); return "Milícia dispensada."; }
            int spears = math.clamp(c.Int("lancas", 4), 1, 8);
            // O suporte num lugar livre perto do estandarte (a conferência normal de peça: fora de pilha e de obra).
            int3 rackAt = default;
            Entity rack = Entity.Null;
            for (int i = 0; i < 40 && rack == Entity.Null; i++)
            {
                int2 off = new int2(3 + i % 5 * 2, -3 - i / 5 * 2) * (i % 2 == 0 ? 1 : -1);
                rackAt = c.Ground(c.Banner.xz + off, c.Banner.y);
                if (MechanicsApi.TryPlace(c.Em, PartKind.WeaponRack, rackAt, 0, out Entity placed, built: true) == PlaceError.None) rack = placed;
            }
            if (rack == Entity.Null) throw new BenchError("Não achei lugar livre para o suporte de armas perto do estandarte.");
            Militia.SetRack(c.Em, rack, new WeaponRack { Spears = (byte)spears });
            List<Entity> adults = c.Villagers().FindAll(v => !c.Em.HasComponent<Child>(v));
            int max = c.Int("n", adults.Count);
            int marked = 0;
            foreach (Entity v in adults)
            {
                if (marked >= max) break;
                if (Militia.Mark(c.Em, v, true, out _)) marked++;
            }
            if (!Militia.Call(c.Em, colony, out string why)) throw new BenchError($"A milícia não veio: {why} ({marked} marcados).");
            return $"Milícia convocada: {marked} marcados, suporte com {spears} lanças em {rackAt}.";
        }

        // --------------------------------------------------------------- lugares prontos

        static List<Entity> TakeResidents(BenchCall c, int n)
        {
            List<Entity> all = c.Villagers().FindAll(v => !c.Em.HasComponent<Child>(v));
            all.Reverse(); // os últimos criados: os primeiros (fundadores) ficam na vila
            if (all.Count - n < 1) n = math.max(0, all.Count - 1);
            return all.GetRange(0, n);
        }

        /// <summary>Põe os moradores já no lugar (sem a viagem), em volta do marco.</summary>
        static void Bring(BenchCall c, List<Entity> people, int3 at)
        {
            for (int i = 0; i < people.Count; i++)
            {
                VillagerBody body = c.Em.GetComponentData<VillagerBody>(people[i]);
                body.Position = VillagerBody.Centre(c.Ground(at.xz + new int2(2 + i % 4, -2 + i / 4 * 2), at.y));
                c.Em.SetComponentData(people[i], body);
                if (c.Em.HasBuffer<PathStep>(people[i])) c.Em.GetBuffer<PathStep>(people[i]).Clear();
            }
        }

        static string Outpost(BenchCall c)
        {
            int3 at = c.Pos("em", "aqui");
            List<Entity> people = TakeResidents(c, math.clamp(c.Int("moradores", 2), 0, 20));
            Entity post = Outposts.FoundForTests(c.Em, at, people);
            if (post == Entity.Null) throw new BenchError($"O posto não coube em {at}.");
            Bring(c, people, at);
            DebugBench.LastSpot = at;
            return $"Posto fundado em {at} com {people.Count} morador(es): {c.Names(people)}.";
        }

        static string City(BenchCall c)
        {
            int3 at = c.Pos("em", "aqui");
            Entity colony = c.ColonyEntity;
            var rank = new ColonyRank { Rank = math.max(CityRules.CharterVillageRank, c.Em.HasComponent<ColonyRank>(colony) ? c.Em.GetComponentData<ColonyRank>(colony).Rank : 0) };
            if (c.Em.HasComponent<ColonyRank>(colony)) c.Em.SetComponentData(colony, rank);
            else c.Em.AddComponentData(colony, rank);
            if (BenchCall.All<Cart>(c.Em).Count == 0) Carts.Make(c.Em, Carts.ParkingSpot(c.Em));
            int want = math.clamp(c.Int("moradores", 4), 1, 30);
            List<Entity> people = TakeResidents(c, want);
            if (people.Count == 0) throw new BenchError("A vila precisa de mais aldeões (crie com aldeoes n=4).");
            Entity post = Outposts.FoundForTests(c.Em, at, null);
            if (post == Entity.Null) throw new BenchError($"O posto não coube em {at}.");
            Entity place = c.Em.GetComponentData<Outpost>(post).Place;
            foreach (Entity v in people)
            {
                Settlements.SetHome(c.Em, v, place);
            }
            Bring(c, people, at);
            int3 desk = c.Ground(at.xz + new int2(3, 5), at.y);
            bool placed = false;
            for (int i = 0; i < 40 && !placed; i++)
            {
                desk = c.Ground(at.xz + new int2(3 + i % 5, 3 + i / 5), at.y);
                placed = MechanicsApi.TryPlace(c.Em, PartKind.MayorDesk, desk, 0, out _, built: true) == PlaceError.None;
            }
            Cities.CharterForTests(c.Em, post, people[0]);
            DebugBench.LastSpot = at;
            return $"Cidade fundada em {at}{(placed ? $" (mesa do prefeito em {desk})" : " (a mesa do prefeito não coube)")}: prefeito(a) {c.Em.GetComponentData<Villager>(people[0]).Name}, {people.Count} morador(es).";
        }

        static string Put(BenchCall c)
        {
            string s = c.Word("tipo");
            if (s == null || !Enum.TryParse(s, true, out PartKind kind))
                throw new BenchError($"tipo= um PartKind (Workbench, Bed, Forge, Well, MayorDesk, Ballista, Windmill...). Veio \"{s}\".");
            int3 at = c.Pos("em", "aqui");
            byte rot = (byte)math.clamp(c.Int("rot", 0), 0, 3);
            PlaceError error = MechanicsApi.TryPlace(c.Em, kind, at, rot, out Entity part, built: true, check: !c.Bool("forcar", false));
            if (error != PlaceError.None) throw new BenchError($"{kind} não coube em {at}: {error} (forcar=sim para pôr assim mesmo).");
            DebugBench.LastSpot = at;
            return $"{kind} pronto em {at}.";
        }

        static string Room(BenchCall c)
        {
            int3 at = c.Pos("em", "aqui");
            RoomSpec spec = RoomSpec.Cottage(at);
            spec.Size = new int2(math.clamp(c.Int("largura", 6), 3, 16), math.clamp(c.Int("fundo", 5), 3, 16));
            VoxelReader reader = VoxelReader.Create(c.Em);
            var plan = new NativeList<PlannedVoxel>(512, Allocator.Temp);
            BuildPlanner.Room(spec, ref reader, plan);
            // O chão da obra limpo antes (o que estiver no caminho sai), depois os blocos do plano.
            for (int x = 0; x < spec.Size.x; x++)
            for (int z = 0; z < spec.Size.y; z++)
            for (int y = 0; y < spec.WallHeight + 1; y++)
                VoxelWorldBootstrap.RequestEdit(c.Em, at + new int3(x, y, z), BlockIds.Air);
            foreach (PlannedVoxel v in plan) VoxelWorldBootstrap.RequestEdit(c.Em, v.Voxel, v.Block);
            int count = plan.Length;
            DebugBench.LastSpot = at;
            plan.Dispose();
            return $"Cômodo {spec.Size.x}×{spec.Size.y} pronto em {at} ({count} blocos).";
        }
    }
}
