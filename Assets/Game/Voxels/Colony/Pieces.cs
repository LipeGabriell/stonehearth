using System.Collections.Generic;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// Qualidade de fabricação (lote 1 de Ofícios), separada do material: uma espada de ferro pode
    /// ser épica. Vale para equipamentos e ferramentas (ferreiro, carpinteiro no que é equipamento,
    /// tecelão, curtidor), poções (alquimista) e refeições (cozinheiro). Os móveis seguem com a regra
    /// de antes (Quality: comum, fina, excelente, obra-prima). Valores salvos.
    /// </summary>
    public enum CraftQuality : byte
    {
        Common = 0,
        Uncommon = 1,
        Rare = 2,
        Epic = 3,
        /// <summary>Só vem do mundo: nunca sai do sorteio de fabricação.</summary>
        Legendary = 4,
    }

    /// <summary>O efeito da qualidade de uma peça, sem tabela gerenciada: serve ao código Burst.</summary>
    public static class GearQuality
    {
        /// <summary>Quanto a peça melhora o que o item já dá: Comum, Incomum, Rara, Épica, Lendária.</summary>
        public static float Factor(CraftQuality q) => q switch
        {
            CraftQuality.Uncommon => 1.1f,
            CraftQuality.Rare => 1.2f,
            CraftQuality.Epic => 1.35f,
            CraftQuality.Legendary => 1.5f,
            _ => 1f,
        };

        /// <summary>O fator da melhor entre as peças que alguém usa, das que estão no conjunto (as armas ou as
        /// roupas: <see cref="ItemSheets.Weapons"/>); com a lâmina na mão (held), só a dela conta, não a da
        /// espada guardada. O conjunto vem pronto porque a ficha não se lê de dentro do Burst.</summary>
        public static float Best(in DynamicBuffer<Piece> worn, in ItemSet among, Item held = default)
        {
            CraftQuality best = CraftQuality.Common;
            for (int i = 0; i < worn.Length; i++)
            {
                Piece p = worn[i];
                if (held != default && p.Item != held) continue;
                if (among.Has(p.Item) && p.Quality > best) best = p.Quality;
            }
            return Factor(best);
        }
    }

    /// <summary>As tabelas da qualidade de fabricação (números de teste, sem balanceamento final).</summary>
    public static class CraftQualities
    {
        public const int Count = 5;

        /// <summary>Chance (em %) de Comum, Incomum, Rara e Épica por nível (Aprendiz a Mestre), a
        /// tabela do arquivo de 22/12. Lendária fica de fora.</summary>
        static readonly int[,] Chances =
        {
            { 95, 5, 0, 0 },
            { 80, 18, 2, 0 },
            { 60, 30, 9, 1 },
            { 40, 35, 22, 3 },
            { 20, 40, 32, 8 },
        };

        /// <summary>Quanto a peça melhora o que o item já dá: dano da arma, defesa da armadura,
        /// duração e força da poção, valor da refeição. Comum, Incomum, Rara, Épica, Lendária.</summary>
        // Os valores estão em GearQuality.Factor (também usados em código Burst).

        /// <summary>Preço de venda (como os móveis: ×1,5, ×2, ×3; a lendária ×5).</summary>
        static readonly float[] Prices = { 1f, 1.5f, 2f, 3f, 5f };

        public static float Chance(int level, CraftQuality q) =>
            q == CraftQuality.Legendary ? 0f : Chances[math.clamp(level, 0, TradeLevels.Count - 1), (int)q] / 100f;

        public static float Effect(CraftQuality q) => GearQuality.Factor(q);
        public static float Price(CraftQuality q) => Prices[math.clamp((int)q, 0, Count - 1)];

        public static string Name(CraftQuality q) => q switch
        {
            CraftQuality.Uncommon => "incomum",
            CraftQuality.Rare => "rara",
            CraftQuality.Epic => "épica",
            CraftQuality.Legendary => "lendária",
            _ => "comum",
        };

        /// <summary>A qualidade de uma peça pelo nível de quem a fez e um número em [0, 1). Nunca lendária.</summary>
        public static CraftQuality Roll(int level, float roll)
        {
            int l = math.clamp(level, 0, TradeLevels.Count - 1);
            float acc = 0f;
            for (int q = (int)CraftQuality.Epic; q > (int)CraftQuality.Common; q--)
            {
                acc += Chances[l, q] / 100f;
                if (roll < acc) return (CraftQuality)q;
            }
            return CraftQuality.Common;
        }

        /// <summary>O número do sorteio de uma peça, do hash de quem a fez, do dia e da contagem de
        /// peças dele (não mexe na sequência aleatória de nenhum sistema).</summary>
        public static float RollOf(int makerId, int day, int piece) =>
            (math.hash(new int4(makerId, day, piece, 0x0F1C105)) >> 8) / (float)(1 << 24);

        /// <summary>Equipamento e ferramenta (dura e muda de mão): guarda autoria mesmo comum.</summary>
        public static bool IsGear(Item item) => ItemSheets.Of(item).Gear is ItemGear.Weapon or ItemGear.Clothing or ItemGear.Tool;

        public static bool IsWeapon(Item item) => ItemSheets.Of(item).Gear == ItemGear.Weapon;

        public static bool IsArmor(Item item) => ItemSheets.Of(item).Gear == ItemGear.Clothing;

        public static bool IsTool(Item item) => ItemSheets.Of(item).Gear == ItemGear.Tool;

        public static bool IsPotion(Item item) => Alchemy.Of(item, out _);

        /// <summary>VALOR DE TESTE: a velocidade de trabalho da tarefa da ferramenta, por qualidade.</summary>
        static readonly float[] ToolEffects = { 1f, 1.1f, 1.2f, 1.35f, 1.5f };
        public static float ToolEffect(CraftQuality q) => ToolEffects[math.clamp((int)q, 0, Count - 1)];

        /// <summary>A ferramenta serve a esta tarefa.</summary>
        public static bool ToolFor(Item tool, TaskKind task) => task switch
        {
            TaskKind.Mine => tool is Item.IronPickaxe or Item.BlackPickaxe or Item.Pickaxe,
            TaskKind.Chop => tool is Item.IronAxe or Item.BlackAxe or Item.Axe,
            TaskKind.Till or TaskKind.Plant or TaskKind.Harvest => tool == Item.Hoe,
            TaskKind.Fish => tool == Item.FishingRod,
            TaskKind.Craft => tool is Item.Saw or Item.Chisel or Item.Spindle or Item.TanningKnife,
            _ => false,
        };

        /// <summary>A receita faz peça com qualidade: equipamento, ferramenta, poção ou refeição dos
        /// ofícios do arquivo (ferreiro, carpinteiro, tecelão, curtidor, alquimista, cozinheiro).</summary>
        public static bool Applies(in RecipeDef r) => r.Profession switch
        {
            Profession.Smith or Profession.Carpenter or Profession.Weaver or Profession.Tanner => IsGear(r.Out),
            Profession.Alchemist => IsPotion(r.Out),
            Profession.Cook => ItemCatalog.IsFood(r.Out),
            _ => false,
        };

        /// <summary>Do item (sem a receita): o que pode ter qualidade.</summary>
        public static bool AppliesTo(Item item) => IsGear(item) || IsPotion(item) || ItemCatalog.IsFood(item);

        /// <summary>A peça vira registro (com autoria): acima de comum, ou equipamento e ferramenta.</summary>
        public static bool Notable(Item item, CraftQuality q) => q > CraftQuality.Common || IsGear(item);

        /// <summary>Decisão do Felipe (22/12): toda peça Épica é assinada por quem a fez, qualquer que seja o nível.</summary>
        public static bool Signs(CraftQuality q, int makerLevel) => q == CraftQuality.Epic;
    }

    /// <summary>
    /// Uma peça notável (ou várias iguais): tipo, qualidade e quem a fez, com o nome e o nível de
    /// quem fez guardados na própria peça (continuam legíveis depois da morte do artesão).
    /// Fica num buffer de quem a guarda: o assentamento (no estoque dele), a carroça, a carga do
    /// posto ou o aldeão que a usa.
    /// </summary>
    /// <summary>Marca a entidade que guarda as peças levadas pelos orcs.</summary>
    public struct OrcLootPieces : IComponentData { }

    [InternalBufferCapacity(0)]
    public struct Piece : IBufferElementData
    {
        public Item Item;
        public CraftQuality Quality;
        /// <summary>O nível (TradeLevels) de quem fez, na hora.</summary>
        public byte MakerLevel;
        /// <summary>Assinada por quem fez (toda épica; sem arte ainda).</summary>
        public byte Signed;
        public Profession MakerTrade;
        /// <summary>Villager.Id de quem fez (0: do mundo).</summary>
        public int MakerId;
        public FixedString32Bytes MakerName;
        public int Count;

        public bool SameAs(in Piece o) => Item == o.Item && Quality == o.Quality && MakerLevel == o.MakerLevel
            && Signed == o.Signed && MakerTrade == o.MakerTrade && MakerId == o.MakerId && MakerName.Equals(o.MakerName);
    }

    /// <summary>
    /// As peças notáveis e quem as guarda. Itens comuns continuam só contagem (pilhas, carga, mãos);
    /// a peça notável é um registro preso a um guardião, e cada guardião tem no máximo tantos
    /// registros de um item quantas unidades dele de fato tem (nada é duplicado). Quando unidades
    /// saem de um guardião para outro (carroça, carga do posto), vão primeiro as comuns: só os
    /// registros que sobram passam junto. Quem usa (come, bebe, veste, vende) pega a melhor.
    /// Uma vez por dia, registros sem unidade que os sustente saem (as piores primeiro).
    /// Tudo fora de Burst e só em eventos: nada roda por quadro. Todo guardião nasce com o buffer
    /// (colônia, assentamento, carroça, posto, aldeão, vila vizinha, orcs): os eventos correm com
    /// buffers de outros sistemas na mão, e uma mudança estrutural ali os invalidaria.
    /// </summary>
    public static class Pieces
    {
        public static bool Has(EntityManager em, Entity holder) =>
            holder != Entity.Null && em.Exists(holder) && em.HasBuffer<Piece>(holder);

        static DynamicBuffer<Piece> Ensure(EntityManager em, Entity holder)
        {
            if (!em.HasBuffer<Piece>(holder)) em.AddBuffer<Piece>(holder);
            return em.GetBuffer<Piece>(holder);
        }

        public static void Add(EntityManager em, Entity holder, Piece p)
        {
            if (holder == Entity.Null || !em.Exists(holder) || p.Count <= 0) return;
            DynamicBuffer<Piece> list = Ensure(em, holder);
            for (int i = 0; i < list.Length; i++)
            {
                if (!list[i].SameAs(p)) continue;
                Piece e = list[i];
                e.Count += p.Count;
                list[i] = e;
                return;
            }
            list.Add(p);
        }

        public static int Count(EntityManager em, Entity holder, Item item)
        {
            if (!Has(em, holder)) return 0;
            int n = 0;
            foreach (Piece p in em.GetBuffer<Piece>(holder, true)) if (p.Item == item) n += p.Count;
            return n;
        }

        public static int CountAll(EntityManager em, Entity holder)
        {
            if (!Has(em, holder)) return 0;
            int n = 0;
            foreach (Piece p in em.GetBuffer<Piece>(holder, true)) n += p.Count;
            return n;
        }

        /// <summary>As peças de um guardião (cópia).</summary>
        public static List<Piece> Of(EntityManager em, Entity holder)
        {
            var list = new List<Piece>();
            if (!Has(em, holder)) return list;
            foreach (Piece p in em.GetBuffer<Piece>(holder, true)) list.Add(p);
            return list;
        }

        /// <summary>Tira uma unidade de um item: a melhor (best) ou a pior. False se não há registro.</summary>
        public static bool Take(EntityManager em, Entity holder, Item item, bool best, out Piece one)
        {
            one = default;
            if (!Has(em, holder)) return false;
            DynamicBuffer<Piece> list = em.GetBuffer<Piece>(holder);
            int pick = -1;
            for (int i = 0; i < list.Length; i++)
            {
                if (list[i].Item != item || list[i].Count <= 0) continue;
                if (pick < 0 || (best ? list[i].Quality > list[pick].Quality : list[i].Quality < list[pick].Quality)) pick = i;
            }
            if (pick < 0) return false;
            Piece p = list[pick];
            one = p;
            one.Count = 1;
            p.Count--;
            if (p.Count <= 0) list.RemoveAt(pick);
            else list[pick] = p;
            return true;
        }

        /// <summary>Passa até n unidades de um item de um guardião a outro; quantas passaram.</summary>
        public static int Move(EntityManager em, Entity from, Entity to, Item item, int n, bool best)
        {
            int moved = 0;
            if (to == Entity.Null || !em.Exists(to)) return 0;
            for (; moved < n; moved++)
            {
                if (!Take(em, from, item, best, out Piece one)) break;
                Add(em, to, one);
            }
            return moved;
        }

        // ------------------------------------------------------------------ unidades de fato

        /// <summary>Quantas unidades de um item o guardião tem de fato: um assentamento (pilhas,
        /// chão e mãos dos moradores na área), uma carroça (a carga), um posto (a carga da linha)
        /// ou um aldeão (o que usa).</summary>
        public static int Physical(EntityManager em, Entity holder, Item item)
        {
            if (holder == Entity.Null || !em.Exists(holder)) return 0;
            if (em.HasComponent<Cart>(holder)) return Carts.Count(em, holder, item);
            if (em.HasComponent<Villager>(holder)) return Worn(em, holder, item);
            if (em.HasComponent<OrcLootPieces>(holder)) return OrcLoot(em, item);
            if (em.HasComponent<Town>(holder)) return Count(em, holder, item); // a vila vizinha guarda o que recebeu
            if (em.HasBuffer<OutpostCargo>(holder))
            {
                int c = 0;
                foreach (OutpostCargo g in em.GetBuffer<OutpostCargo>(holder, true)) if (g.Item == item) c += g.Count;
                return c;
            }
            if (!em.HasComponent<Settlement>(holder) && holder != Settlements.Village(em)) return 0;
            var map = new SettlementMap();
            map.Refresh(em);
            int n = 0;
            using (var q = Lookup.Of<Stockpile, StockpileSlot>(em))
            using (var piles = q.ToEntityArray(Allocator.Temp))
                foreach (Entity p in piles)
                    if (map.Single || map.Of(em.GetComponentData<Stockpile>(p).Min) == holder)
                        n += StockpileOps.Count(em.GetBuffer<StockpileSlot>(p, true), item);
            if (item == Item.MilitiaSpear || item == Item.Sling)
                using (var q = Lookup.Of<WeaponRack, Hearth.Voxels.Mechanics.MechanicalPart>(em))
                using (var racks = q.ToEntityArray(Allocator.Temp))
                    foreach (Entity r in racks)
                    {
                        if (!map.Single && map.Of(em.GetComponentData<Hearth.Voxels.Mechanics.MechanicalPart>(r).Anchor) != holder) continue;
                        WeaponRack rack = em.GetComponentData<WeaponRack>(r);
                        n += item == Item.MilitiaSpear ? rack.Spears : rack.Slings;
                    }
            using (var q = Lookup.Of<GroundItem>(em))
            using (var ground = q.ToComponentDataArray<GroundItem>(Allocator.Temp))
                foreach (GroundItem g in ground)
                    if (g.Item == item && (map.Single || map.Of(g.Cell) == holder)) n += g.Count;
            using (var q = Lookup.Of<Villager, Carrying>(em))
            using (var people = q.ToEntityArray(Allocator.Temp))
                foreach (Entity v in people)
                {
                    if (HomeEvenAway(em, v) != holder) continue; // quem viaja leva na mão o que é do lugar dele
                    Carrying c = em.GetComponentData<Carrying>(v);
                    if (c.Item == item) n += c.Count;
                    if (em.HasComponent<CarriedPotion>(v))
                    {
                        CarriedPotion dose = em.GetComponentData<CarriedPotion>(v);
                        if (dose.Count > 0 && Alchemy.ItemOf(dose.Kind) == item) n += dose.Count;
                    }
                    if (em.HasBuffer<PotionBag>(v))
                        foreach (PotionBag b in em.GetBuffer<PotionBag>(v, true)) if (Alchemy.ItemOf(b.Kind) == item) n += b.Count;
                }
            return n;
        }

        /// <summary>O assentamento do aldeão mesmo em viagem (HomeOf é Null na estrada, e o que ele leva na mão sumiria da conta).</summary>
        static Entity HomeEvenAway(EntityManager em, Entity v)
        {
            if (em.HasComponent<Home>(v))
            {
                Entity home = em.GetComponentData<Home>(v).Settlement;
                if (home != Entity.Null && em.Exists(home) && em.HasComponent<Settlement>(home)) return home;
            }
            return Settlements.Village(em);
        }

        /// <summary>Uma unidade na mão foi gasta sem efeito de qualidade (oferenda, rito, adubo): o
        /// registro que sobra sai com ela.</summary>
        public static void Spent(EntityManager em, Entity v, Item item) => Trim(em, HomeEvenAway(em, v), item);

        /// <summary>O aldeão mudou de assentamento: o que leva na mão passa a contar no novo.</summary>
        public static void Moved(EntityManager em, Entity v, Entity from)
        {
            Entity to = HomeEvenAway(em, v);
            if (from == to || !em.HasComponent<Carrying>(v)) return;
            Carrying c = em.GetComponentData<Carrying>(v);
            if (c.Count > 0) Pass(em, from, to, c.Item, c.Count);
        }

        /// <summary>Caiu no chão, longe ou perto de casa, o que ele levava na mão: a peça passa ao lugar onde caiu.</summary>
        public static void Fell(EntityManager em, Entity v, Item item, int n, float3 at)
        {
            Entity from = HomeEvenAway(em, v), to = Settlements.Of(em, at);
            if (from != to) Pass(em, from, to, item, n);
        }

        /// <summary>O que um aldeão usa (arma, armadura, ferramenta do ofício, ferramenta de ferro).</summary>
        public static int Worn(EntityManager em, Entity v, Item item)
        {
            Villager who = em.GetComponentData<Villager>(v);
            int n = 0;
            if (Professions.Tool(who.Profession, out Item tool))
            {
                bool better = Professions.BetterWeapon(who.Profession, int.MaxValue, out Item weapon) && who.IronSword;
                // X-010: quem usa a lâmina ou o arco longo já devolveu a arma simples do ofício.
                if (better ? weapon == item : tool == item && !Combat.PlainGivenUp(em, v, who.Profession)) n++;
            }
            if (em.HasComponent<ToolGrade>(v) && em.GetComponentData<ToolGrade>(v).Has(item)) n++;
            if (em.HasComponent<Equipment>(v))
            {
                Equipment g = em.GetComponentData<Equipment>(v);
                if (item == Item.Helmet && g.Helmet || item == Item.Vest && g.Vest || item == Item.ScaleArmor && g.Scales
                    || item == Item.ScaleVest && g.ScaleVest || item == Item.FurCoat && g.Coat || item == Item.SalamanderSuit && g.Suit
                    || item == Item.Longbow && g.Longbow || item == Item.HerbMask && g.Mask || item == Item.StarBlade && g.StarBlade
                    || item == Item.BlackSword && g.BlackSword) n++;
            }
            // O farnel (a refeição levada para o trabalho ou para a viagem).
            if (em.HasComponent<Lunch>(v))
            {
                Lunch lunch = em.GetComponentData<Lunch>(v);
                if (lunch.Food == item) n += lunch.Count;
            }
            // A arma da milícia na mão do miliciano.
            MilitiaWeapon w = Militia.Of(em, v).Weapon;
            if (w == MilitiaWeapon.Spear && item == Item.MilitiaSpear || w == MilitiaWeapon.Sling && item == Item.Sling) n++;
            return n;
        }

        /// <summary>
        /// Unidades saíram de "from" para "to" (carroça, carga do posto, descarga): passam junto os
        /// registros que "from" tem a mais do que as unidades que lhe restam (as piores primeiro),
        /// sem passar do que "to" de fato recebeu.
        /// </summary>
        public static int Settle(EntityManager em, Entity from, Entity to, Item item)
        {
            if (!Has(em, from)) return 0;
            int excess = Count(em, from, item) - Physical(em, from, item);
            if (excess <= 0) return 0;
            int room = math.max(0, Physical(em, to, item) - Count(em, to, item));
            return Move(em, from, to, item, math.min(excess, room), best: false);
        }

        /// <summary>Tira os registros que passam das unidades de fato (as piores primeiro). Devolve os tirados.</summary>
        public static List<Piece> Trim(EntityManager em, Entity holder, Item item)
        {
            var removed = new List<Piece>();
            if (!Has(em, holder)) return removed;
            int excess = Count(em, holder, item) - Physical(em, holder, item);
            for (int i = 0; i < excess; i++)
                if (Take(em, holder, item, best: false, out Piece one)) removed.Add(one);
            return removed;
        }

        /// <summary>Uma unidade foi usada (comida, bebida, vendida): sai a melhor peça dela, se há.
        /// Devolve a qualidade (Comum sem registro).</summary>
        public static CraftQuality Use(EntityManager em, Entity holder, Item item)
        {
            if (holder == Entity.Null) holder = Settlements.Village(em);
            return Take(em, holder, item, best: true, out Piece one) ? one.Quality : CraftQuality.Common;
        }

        /// <summary>O aldeão passou a usar uma unidade do assentamento: a melhor peça dela vai com ele.</summary>
        public static void Equip(EntityManager em, Entity villager, Item item)
        {
            Entity home = Settlements.HomeOf(em, villager);
            if (home == Entity.Null || Count(em, villager, item) >= Worn(em, villager, item)) return;
            Move(em, home, villager, item, 1, best: true);
        }

        /// <summary>O aldeão passou a usar esta peça do assentamento, e não outra igual. Falso se ela já não está lá.</summary>
        public static bool EquipExact(EntityManager em, Entity villager, in Piece wanted)
        {
            Entity home = Settlements.HomeOf(em, villager);
            if (!Has(em, home) || Count(em, villager, wanted.Item) >= Worn(em, villager, wanted.Item)) return false;
            DynamicBuffer<Piece> list = em.GetBuffer<Piece>(home);
            for (int i = 0; i < list.Length; i++)
            {
                if (!list[i].SameAs(wanted) || list[i].Count <= 0) continue;
                Piece one = list[i], rest = one;
                one.Count = 1;
                rest.Count--;
                if (rest.Count <= 0) list.RemoveAt(i); else list[i] = rest;
                Add(em, villager, one);
                return true;
            }
            return false;
        }

        /// <summary>O aldeão largou uma unidade (no estoque ou no chão do assentamento): a peça volta.</summary>
        public static void Unequip(EntityManager em, Entity villager, Item item)
        {
            Entity home = Settlements.HomeOf(em, villager);
            if (home == Entity.Null) home = Settlements.Of(em, em.GetComponentData<VillagerBody>(villager).Position);
            int excess = Count(em, villager, item) - Worn(em, villager, item);
            if (excess > 0) Move(em, villager, home, item, excess, best: true);
        }

        /// <summary>Largou onde está o que não usa mais: as peças ficam no assentamento daquele lugar.</summary>
        public static void Shed(EntityManager em, Entity villager)
        {
            Entity place = Settlements.Of(em, em.GetComponentData<VillagerBody>(villager).Position);
            foreach (Piece p in Of(em, villager))
            {
                int excess = Count(em, villager, p.Item) - Worn(em, villager, p.Item);
                if (excess > 0) Move(em, villager, place, p.Item, excess, best: true);
            }
        }

        /// <summary>O aldeão levou n de uma comida no farnel: as melhores peças dela vão com ele.</summary>
        public static void Pack(EntityManager em, Entity villager, Item item, int n)
        {
            Entity home = Settlements.HomeOf(em, villager);
            if (home == Entity.Null) home = Settlements.Village(em);
            int room = Worn(em, villager, item) - Count(em, villager, item);
            if (room > 0 && n > 0) Move(em, home, villager, item, math.min(room, n), best: true);
        }

        /// <summary>
        /// Unidades saíram de "from" para quem ainda não as contou (o orc que acabou de pegar a pilha):
        /// os registros que "from" tem a mais vão, os piores primeiro, até "n".
        /// </summary>
        public static int Pass(EntityManager em, Entity from, Entity to, Item item, int n)
        {
            if (!Has(em, from) || n <= 0) return 0;
            int excess = Count(em, from, item) - Physical(em, from, item);
            return excess <= 0 ? 0 : Move(em, from, to, item, math.min(excess, n), best: false);
        }

        // ------------------------------------------------------------------ o saque dos orcs

        /// <summary>O guardião de tudo o que os orcs levam (nas mãos e no depósito do acampamento).</summary>
        public static Entity Orcs(EntityManager em)
        {
            using (var q = Lookup.Of<OrcLootPieces>(em))
                if (!q.IsEmpty) return q.GetSingletonEntity();
            Entity e = em.CreateEntity(typeof(OrcLootPieces), typeof(Piece));
            em.SetName(e, "Peças com os orcs");
            return e;
        }

        /// <summary>Quanto de um item os orcs têm: nas mãos de quem leva saque e no depósito.</summary>
        public static int OrcLoot(EntityManager em, Item item)
        {
            int n = 0;
            using (var q = Lookup.Of<Raider>(em))
            using (var raiders = q.ToComponentDataArray<Raider>(Allocator.Temp))
                foreach (Raider r in raiders) if (r.LootCount > 0 && r.Loot == item) n += r.LootCount;
            foreach (Entity camp in OrcCamps.All(em))
                foreach (CampLoot l in em.GetBuffer<CampLoot>(camp, true)) if (l.Item == item) n += l.Count;
            return n;
        }

        /// <summary>Um orc pegou n de um item de uma pilha (ou da carga): a peça vai com o saque.</summary>
        public static void Stolen(EntityManager em, Entity from, Item item, int n) => Pass(em, from, Orcs(em), item, n);

        /// <summary>Orcs sumiram do mapa com o que levavam: as peças sem unidade vão com eles.</summary>
        public static void OrcsGone(EntityManager em)
        {
            Entity orcs = Orcs(em);
            foreach (Piece p in Of(em, orcs)) Trim(em, orcs, p.Item);
        }

        /// <summary>O saque caiu no chão (orc ferido ou morto) ou foi recuperado (para as mãos de
        /// quem o leva para casa): até n peças voltam ao assentamento daquele lugar.</summary>
        public static void Recovered(EntityManager em, Item item, int n, Entity place)
        {
            Entity orcs = Orcs(em);
            if (place == Entity.Null) place = Settlements.Village(em);
            if (n > 0) Move(em, orcs, place, item, math.min(n, Count(em, orcs, item)), best: true);
        }

        /// <summary>Queimou (fogo, lava): no assentamento do lugar, as peças sem unidade saem, as piores primeiro.</summary>
        public static void Burned(EntityManager em, float3 at)
        {
            Entity place = Settlements.Of(em, at);
            var items = new HashSet<Item>();
            foreach (Piece p in Of(em, place)) items.Add(p.Item);
            foreach (Item item in items) Trim(em, place, item);
        }

        /// <summary>O fator da melhor arma (ou armadura) que o aldeão usa, sobre o ataque (ou a defesa).</summary>
        public static float GearFactor(EntityManager em, Entity v, bool weapon)
        {
            if (!Has(em, v)) return 1f;
            Item held = weapon && em.HasComponent<Equipment>(v) ? Combat.BladeOf(em.GetComponentData<Villager>(v).Profession, em.GetComponentData<Equipment>(v)) : default;
            return GearQuality.Best(em.GetBuffer<Piece>(v, true), weapon ? ItemSheets.Weapons : ItemSheets.Clothing, weapon ? held : default);
        }

        /// <summary>
        /// O fator da ferramenta de qualidade no trabalho da tarefa dela (VALOR DE TESTE, a mesma
        /// tabela de efeito: ×1 a ×1,5): picareta ao minerar, machado ao cortar, enxada na lavoura,
        /// vara na pesca, a ferramenta do ofício (serrote, cinzel, fuso, faca) ao fabricar. Lê só o
        /// buffer pequeno do próprio aldeão (vazio na maioria), sem varredura.
        /// </summary>
        public static float ToolFactor(EntityManager em, Entity v, TaskKind task)
        {
            if (!em.HasBuffer<Piece>(v)) return 1f;
            DynamicBuffer<Piece> list = em.GetBuffer<Piece>(v, true);
            if (list.Length == 0) return 1f;
            CraftQuality best = CraftQuality.Common;
            foreach (Piece p in list)
                if (CraftQualities.ToolFor(p.Item, task) && p.Quality > best) best = p.Quality;
            return CraftQualities.ToolEffect(best);
        }

        /// <summary>Uma vez por dia: em cada guardião, os registros que passam das unidades saem.</summary>
        public static int Reconcile(EntityManager em)
        {
            int removed = 0;
            try { return removed = ReconcileAll(em); }
            finally { Reconciled += removed; }
        }

        /// <summary>Testes: quantos registros a conferência do dia já apagou (rede de segurança; nenhum caminho ligado deveria depender dela).</summary>
        public static int Reconciled;

        static int ReconcileAll(EntityManager em)
        {
            int removed = 0;
            using var q = Lookup.Of<Piece>(em);
            using var holders = q.ToEntityArray(Allocator.Temp);
            var items = new HashSet<Item>();
            foreach (Entity h in holders)
            {
                items.Clear();
                foreach (Piece p in em.GetBuffer<Piece>(h, true)) items.Add(p.Item);
                foreach (Item item in items) removed += Trim(em, h, item).Count;
            }
            return removed;
        }

        /// <summary>A peça feita agora por quem a fez.</summary>
        public static Piece Made(in Villager maker, Item item, CraftQuality q)
        {
            int level = Professions.Level(maker.Experience);
            var p = new Piece
            {
                Item = item, Quality = q, MakerLevel = (byte)level, MakerTrade = maker.Profession, MakerId = maker.Id, Count = 1,
                Signed = (byte)(CraftQualities.Signs(q, level) ? 1 : 0),
            };
            p.MakerName.CopyFromTruncated(maker.Name.ToString());
            return p;
        }

        /// <summary>"machado de ferro de qualidade épica · obra de Brita, ferreiro mestre · com assinatura"
        /// (sem concordar com o gênero do item).</summary>
        public static string Describe(in Piece p)
        {
            string s = $"{ItemCatalog.Name(p.Item).ToLowerInvariant()} de qualidade {CraftQualities.Name(p.Quality)}";
            if (p.MakerId != 0 || p.MakerName.Length > 0)
                s += $" · obra de {p.MakerName}, {Professions.Name(p.MakerTrade).ToLowerInvariant()} {TradeLevels.Name(p.MakerLevel)}";
            if (p.Signed != 0) s += " · com assinatura";
            return s;
        }
    }
}
