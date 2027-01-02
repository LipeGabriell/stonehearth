using System.Collections.Generic;
using Hearth.Voxels.Construction;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Os espaços de equipamento de um aldeão. A ferramenta são dois: a picareta e o machado, uma de cada.</summary>
    public enum GearSlot : byte { Weapon = 0, OffHand = 1, Head = 2, Body = 3, Accessory = 4, Pickaxe = 5, Axe = 6 }

    /// <summary>
    /// O que o jogador escolheu para um espaço (I-005): esta peça, e não outra. Até vesti-la, o aldeão vai buscá-la;
    /// vestida, fica: a troca automática daquele espaço para, até o jogador devolvê-lo ao automático. Um por espaço.
    /// </summary>
    [InternalBufferCapacity(0)]
    public struct GearPick : IBufferElementData
    {
        public GearSlot Slot;
        /// <summary>Sem nada naquele espaço (Item não vale).</summary>
        public bool Bare;
        public Item Item;
        /// <summary>A peça exata, com autor e qualidade (Count 0: uma comum, sem registro).</summary>
        public Piece Record;
        /// <summary>Já veste (ou já tirou).</summary>
        public bool Done;
    }

    /// <summary>O que um aldeão usa, tirado do mundo: serve para experimentar uma peça sem mexer nele.</summary>
    public struct Worn
    {
        public Profession Trade;
        public Equipment Gear;
        public bool Better;
        public ToolGrade Tools;
        public List<Piece> Pieces;

        public static Worn Of(EntityManager em, Entity v)
        {
            Villager who = em.GetComponentData<Villager>(v);
            return new Worn
            {
                Trade = who.Profession,
                Gear = em.HasComponent<Equipment>(v) ? em.GetComponentData<Equipment>(v) : default,
                Better = who.IronSword,
                Tools = em.HasComponent<ToolGrade>(v) ? em.GetComponentData<ToolGrade>(v) : default,
                Pieces = Village.Pieces.Of(em, v),
            };
        }
    }

    /// <summary>
    /// Os seis espaços, num lugar só: o que vai em cada um, quem pode usar, o que há no estoque que sirva, e a troca
    /// (uma peça por espaço: quem entra tira a de antes, que volta ao estoque com o autor e a qualidade dela).
    /// </summary>
    public static class Loadout
    {
        public static readonly GearSlot[] Slots = { GearSlot.Weapon, GearSlot.OffHand, GearSlot.Pickaxe, GearSlot.Axe, GearSlot.Head, GearSlot.Body, GearSlot.Accessory };

        public static string Name(GearSlot s) => s switch
        {
            GearSlot.Weapon => "Arma",
            GearSlot.OffHand => "Mão livre",
            GearSlot.Head => "Cabeça",
            GearSlot.Body => "Corpo",
            GearSlot.Accessory => "Acessório",
            GearSlot.Pickaxe => "Picareta",
            _ => "Machado",
        };

        static readonly Item[][] s_bySlot =
        {
            new[] { Item.WoodenSword, Item.Sword, Item.BlackSword, Item.StarBlade, Item.Bow, Item.Longbow, Item.Crossbow },
            new[] { Item.ObsidianArrow },
            new[] { Item.Helmet },
            BodyClothing.All,
            new[] { Item.HerbMask },
            new[] { Item.Pickaxe, Item.IronPickaxe, Item.BlackPickaxe },
            new[] { Item.Axe, Item.IronAxe, Item.BlackAxe },
        };

        public static Item[] ItemsOf(GearSlot s) => s_bySlot[(int)s];

        public static bool SlotOf(Item item, out GearSlot slot)
        {
            foreach (GearSlot s in Slots)
                if (System.Array.IndexOf(s_bySlot[(int)s], item) >= 0) { slot = s; return true; }
            slot = default;
            return false;
        }

        // ------------------------------------------------------------------ o que usa

        /// <summary>A arma do ofício que está com ele: a melhor das que tem, ou a simples. Quem não luta de ofício não tem.</summary>
        public static bool WeaponOf(in Worn w, out Item item)
        {
            item = default;
            if (w.Trade is not (Profession.Guard or Profession.Archer)) return false;
            if (w.Trade == Profession.Guard && w.Gear.StarBlade) item = Item.StarBlade;
            else if (w.Trade == Profession.Guard && w.Gear.BlackSword) item = Item.BlackSword;
            else if (w.Better && Professions.BetterWeapon(w.Trade, int.MaxValue, out Item better)) item = better;
            else if (w.Trade == Profession.Archer && w.Gear.Longbow) item = Item.Longbow;
            else Professions.Tool(w.Trade, out item);
            return true;
        }

        /// <summary>O que há num espaço (false: nada).</summary>
        public static bool In(in Worn w, GearSlot s, out Item item)
        {
            item = default;
            switch (s)
            {
                case GearSlot.Weapon: return WeaponOf(w, out item);
                case GearSlot.OffHand: item = Item.ObsidianArrow; return w.Gear.ObsidianArrow;
                case GearSlot.Head: item = Item.Helmet; return w.Gear.Helmet;
                case GearSlot.Body: return BodyClothing.Worn(w.Gear, out item);
                case GearSlot.Accessory: item = Item.HerbMask; return w.Gear.Mask;
                default:
                    item = w.Tools.Best(s == GearSlot.Pickaxe);
                    return item != default;
            }
        }

        /// <summary>O registro (autor e qualidade) da peça que ele usa deste item; Count 0 numa comum.</summary>
        public static Piece RecordOf(in Worn w, Item item)
        {
            Piece best = default;
            if (w.Pieces != null)
                foreach (Piece p in w.Pieces)
                    if (p.Item == item && p.Count > 0 && (best.Count == 0 || p.Quality > best.Quality)) best = p;
            return best;
        }

        // ------------------------------------------------------------------ quem pode

        /// <summary>Este aldeão pode usar este item? Se não, por quê.</summary>
        public static bool Allowed(EntityManager em, Entity v, Item item, out string why)
        {
            why = null;
            Villager who = em.GetComponentData<Villager>(v);
            if (who.IsTrader || !SlotOf(item, out GearSlot slot)) why = "não serve a esta pessoa";
            else if (em.HasComponent<Child>(v)) why = "é coisa de adulto";
            else if (slot == GearSlot.Weapon)
            {
                Profession of = item is Item.Bow or Item.Longbow or Item.Crossbow ? Profession.Archer : Profession.Guard;
                if (who.Profession != of) why = of == Profession.Archer ? "só o Arqueiro usa" : "só o Guarda usa";
                else if (item == Item.Crossbow && !Professions.BetterWeapon(Profession.Archer, who.Experience, out _))
                    why = "só um Arqueiro " + TradeLevels.Name(TradeLevels.SeniorLevel) + " usa";
            }
            else if (slot == GearSlot.OffHand && who.Profession != Profession.Archer) why = "só o Arqueiro usa";
            else if (item == Item.ScaleArmor && !Professions.Fights(who.Profession)) why = "fica para quem luta de ofício";
            return why == null;
        }

        /// <summary>Um espaço que esta pessoa pode mudar (a arma, só quem luta de ofício com ela).</summary>
        public static bool CanChange(EntityManager em, Entity v, GearSlot s)
        {
            if (!em.Exists(v) || !em.HasComponent<Villager>(v)) return false;
            foreach (Item item in ItemsOf(s)) if (Allowed(em, v, item, out _)) return true;
            return false;
        }

        // ------------------------------------------------------------------ o que há no estoque

        /// <summary>Uma peça do estoque que serve a um espaço; Record.Count 0 é uma comum, sem autor guardado.</summary>
        public struct Option
        {
            public Item Item;
            public Piece Record;
            public int Count;
        }

        /// <summary>O que o estoque de onde ele mora tem para este espaço, a melhor qualidade primeiro em cada item.</summary>
        public static List<Option> Options(EntityManager em, Entity v, GearSlot s)
        {
            var list = new List<Option>();
            Entity home = Settlements.HomeOf(em, v);
            if (home == Entity.Null) return list;
            ColonyStock stock = Settlements.Stock(em, home);
            List<Piece> records = Pieces.Of(em, home);
            records.Sort((a, b) => b.Quality.CompareTo(a.Quality));
            Item[] items = ItemsOf(s);
            for (int i = items.Length - 1; i >= 0; i--) // as melhores de material no fim da lista
            {
                int left = stock.Get(items[i]);
                if (left <= 0 || !Allowed(em, v, items[i], out _)) continue;
                foreach (Piece p in records)
                {
                    if (p.Item != items[i] || left <= 0) continue;
                    int n = math.min(left, p.Count);
                    list.Add(new Option { Item = p.Item, Record = One(p), Count = n });
                    left -= n;
                }
                if (left > 0) list.Add(new Option { Item = items[i], Count = left });
            }
            return list;
        }

        static Piece One(Piece p) { p.Count = 1; return p; }

        // ------------------------------------------------------------------ a troca

        /// <summary>Uma lendária por pessoa: a que já usa, em outro espaço.</summary>
        public static bool OtherLegendary(in Worn w, GearSlot s, out Item item)
        {
            foreach (GearSlot other in Slots)
                if (other != s && In(w, other, out item) && RecordOf(w, item).Quality == CraftQuality.Legendary) return true;
            item = default;
            return false;
        }

        /// <summary>
        /// Põe a peça no espaço dela, só nas contas: devolve o que saiu. A arma simples do ofício também sai (X-010: antes
        /// ela sobrava, e o Guarda que largava o ofício devolvia uma espada de madeira que já tinha devolvido).
        /// </summary>
        public static List<Item> Put(ref Worn w, Item item, in Piece record)
        {
            var off = new List<Item>();
            if (!SlotOf(item, out GearSlot slot)) return off;
            Clear(ref w, slot, off);
            switch (slot)
            {
                case GearSlot.Weapon:
                    w.Gear.StarBlade = item == Item.StarBlade;
                    w.Gear.BlackSword = item == Item.BlackSword;
                    w.Gear.Longbow = item == Item.Longbow;
                    w.Better = item is Item.Sword or Item.Crossbow;
                    break;
                case GearSlot.OffHand: w.Gear.ObsidianArrow = true; break;
                case GearSlot.Head: w.Gear.Helmet = true; break;
                case GearSlot.Body: BodyClothing.Set(ref w.Gear, item, true); break;
                case GearSlot.Accessory: w.Gear.Mask = true; w.Gear.MaskLeft = Hearth.Voxels.SwampRules.MaskDays; break;
                default: w.Tools.Take(item); break;
            }
            if (record.Count > 0) w.Pieces.Add(One(record));
            return off;
        }

        /// <summary>Esvazia um espaço, só nas contas: o que havia nele vai para `off`, e os registros saem.</summary>
        public static void Clear(ref Worn w, GearSlot slot, List<Item> off)
        {
            switch (slot)
            {
                case GearSlot.Weapon:
                    // Um save antigo pode trazer a de ferro guardada junto com a lâmina: saem as duas.
                    if (w.Gear.StarBlade) off.Add(Item.StarBlade);
                    if (w.Gear.BlackSword) off.Add(Item.BlackSword);
                    if (w.Gear.Longbow) off.Add(Item.Longbow);
                    if (w.Better && Professions.BetterWeapon(w.Trade, int.MaxValue, out Item better)) off.Add(better);
                    if (off.Count == 0 && w.Trade is Profession.Guard or Profession.Archer && Professions.Tool(w.Trade, out Item plain)) off.Add(plain);
                    w.Gear.StarBlade = w.Gear.BlackSword = w.Gear.Longbow = w.Better = false;
                    break;
                case GearSlot.OffHand: if (w.Gear.ObsidianArrow) off.Add(Item.ObsidianArrow); w.Gear.ObsidianArrow = false; break;
                case GearSlot.Head: if (w.Gear.Helmet) off.Add(Item.Helmet); w.Gear.Helmet = false; break;
                case GearSlot.Body:
                    foreach (Item i in BodyClothing.All)
                        if (BodyClothing.Has(w.Gear, i)) { off.Add(i); BodyClothing.Set(ref w.Gear, i, false); }
                    break;
                case GearSlot.Accessory: if (w.Gear.Mask) off.Add(Item.HerbMask); w.Gear.Mask = false; w.Gear.MaskLeft = 0f; break;
                case GearSlot.Pickaxe:
                    if (w.Tools.Best(true) != default) off.Add(w.Tools.Best(true));
                    w.Tools.Pickaxe = w.Tools.IronPickaxe = w.Tools.BlackPickaxe = false;
                    break;
                case GearSlot.Axe:
                    if (w.Tools.Best(false) != default) off.Add(w.Tools.Best(false));
                    w.Tools.Axe = w.Tools.IronAxe = w.Tools.BlackAxe = false;
                    break;
            }
            if (w.Pieces == null) w.Pieces = new List<Piece>();
            foreach (Item item in off) w.Pieces.RemoveAll(p => p.Item == item);
        }

        /// <summary>
        /// Veste de verdade a peça que ele já tem na mão (a unidade já saiu da mão por quem chama). `record`: a peça exata
        /// (Count 0: a melhor que houver do item, como no automático; com `plain`, uma comum). Devolve o que saiu, para
        /// quem chama largar no chão ou levar de volta; os registros do que saiu já voltaram ao assentamento.
        /// </summary>
        public static List<Item> Wear(EntityManager em, Entity v, Item item, Piece record, bool plain = false)
        {
            Worn w = Worn.Of(em, v);
            List<Item> off = Put(ref w, item, default);
            Write(em, v, w);
            foreach (Piece p in Pieces.Of(em, v)) if (off.Contains(p.Item)) GiveBack(em, v, p.Item);
            if (record.Count > 0) { if (!Pieces.EquipExact(em, v, record)) Pieces.Equip(em, v, item); }
            else if (!plain && CraftQualities.IsGear(item)) Pieces.Equip(em, v, item);
            return off;
        }

        /// <summary>Tira o que há num espaço. Devolve o que saiu.</summary>
        public static List<Item> TakeOff(EntityManager em, Entity v, GearSlot slot)
        {
            var off = new List<Item>();
            Worn w = Worn.Of(em, v);
            Clear(ref w, slot, off);
            Write(em, v, w);
            foreach (Item item in off) GiveBack(em, v, item);
            return off;
        }

        /// <summary>Todos os registros deste item que ele tinha voltam para onde ele mora (o que saiu era a única unidade dele).</summary>
        static void GiveBack(EntityManager em, Entity v, Item item)
        {
            Entity home = Settlements.HomeOf(em, v);
            if (home == Entity.Null) home = Settlements.Of(em, em.GetComponentData<VillagerBody>(v).Position);
            Pieces.Move(em, v, home, item, Pieces.Count(em, v, item), best: true);
        }

        static void Write(EntityManager em, Entity v, in Worn w)
        {
            Villager who = em.GetComponentData<Villager>(v);
            if (who.IronSword != w.Better) { who.IronSword = w.Better; em.SetComponentData(v, who); }
            if (em.HasComponent<Equipment>(v)) em.SetComponentData(v, w.Gear); else em.AddComponentData(v, w.Gear);
            if (em.HasComponent<ToolGrade>(v)) em.SetComponentData(v, w.Tools); else em.AddComponentData(v, w.Tools);
        }

        // ------------------------------------------------------------------ a escolha do jogador

        public static bool PickOf(EntityManager em, Entity v, GearSlot slot, out GearPick pick)
        {
            pick = default;
            if (!em.HasBuffer<GearPick>(v)) return false;
            foreach (GearPick p in em.GetBuffer<GearPick>(v, true)) if (p.Slot == slot) { pick = p; return true; }
            return false;
        }

        /// <summary>O jogador fixou este espaço: a troca automática não mexe nele.</summary>
        public static bool Picked(EntityManager em, Entity v, GearSlot slot) => PickOf(em, v, slot, out _);

        static void SetPick(EntityManager em, Entity v, GearPick pick)
        {
            DynamicBuffer<GearPick> all = em.HasBuffer<GearPick>(v) ? em.GetBuffer<GearPick>(v) : em.AddBuffer<GearPick>(v);
            for (int i = all.Length - 1; i >= 0; i--) if (all[i].Slot == pick.Slot) all.RemoveAt(i);
            all.Add(pick);
        }

        /// <summary>O jogador mandou usar esta peça: ele vai buscá-la quando puder. Falso, com o motivo, se não dá.</summary>
        public static bool Choose(EntityManager em, Entity v, Item item, Piece record, out string why)
        {
            if (!Allowed(em, v, item, out why) || !SlotOf(item, out GearSlot slot)) return false;
            Worn w = Worn.Of(em, v);
            if (record.Count > 0 && record.Quality == CraftQuality.Legendary && OtherLegendary(w, slot, out Item legendary))
            {
                why = $"já usa uma lendária: {ItemCatalog.Name(legendary).ToLowerInvariant()}";
                return false;
            }
            if (record.Count > 0) record.Count = 1;
            SetPick(em, v, new GearPick { Slot = slot, Item = item, Record = record, Done = Wears(w, item, record) });
            return true;
        }

        /// <summary>O jogador mandou deixar o espaço vazio. A arma do ofício não sai: troca-se por outra.</summary>
        public static bool ChooseBare(EntityManager em, Entity v, GearSlot slot)
        {
            if (slot == GearSlot.Weapon || !CanChange(em, v, slot)) return false;
            SetPick(em, v, new GearPick { Slot = slot, Bare = true, Done = !In(Worn.Of(em, v), slot, out _) });
            return true;
        }

        /// <summary>De volta ao automático: o aldeão escolhe por conta própria, como antes.</summary>
        public static void Free(EntityManager em, Entity v, GearSlot slot)
        {
            if (!em.HasBuffer<GearPick>(v)) return;
            DynamicBuffer<GearPick> all = em.GetBuffer<GearPick>(v);
            for (int i = all.Length - 1; i >= 0; i--) if (all[i].Slot == slot) all.RemoveAt(i);
        }

        /// <summary>É exatamente esta peça que ele usa?</summary>
        public static bool Wears(in Worn w, Item item, in Piece record)
        {
            if (!SlotOf(item, out GearSlot slot) || !In(w, slot, out Item on) || on != item) return false;
            Piece mine = RecordOf(w, item);
            return record.Count == 0 ? mine.Count == 0 : mine.Count > 0 && mine.SameAs(record);
        }

        // ------------------------------------------------------------------ o que cada peça dá

        /// <summary>Um número da comparação: o que é, quanto vale com a peça e como se escreve.</summary>
        public struct Trait
        {
            public string Name;
            public float Value;
            /// <summary>"0.0" um número; "%" um ganho em porcentagem; "n" inteiro.</summary>
            public string Format;
        }

        /// <summary>O que este espaço muda, com as contas do jogo (Combat, Frost, Professions): na mesma ordem para qualquer peça.</summary>
        public static List<Trait> Traits(in Worn w, GearSlot slot)
        {
            var list = new List<Trait>();
            void Say(string name, float value, string format = "0.0") => list.Add(new Trait { Name = name, Value = value, Format = format });
            switch (slot)
            {
                case GearSlot.Weapon:
                case GearSlot.OffHand:
                    Say("Ataque", Combat.Armed(w.Trade, w.Better, w.Gear) * Factor(w, weapon: true) + Combat.ArrowBonus(w.Trade, w.Gear));
                    Say("Alcance", Combat.Reach(w.Trade, w.Better) + (w.Trade == Profession.Archer && !w.Better && w.Gear.Longbow ? Combat.LongbowBonus : 0f));
                    break;
                case GearSlot.Head:
                    Say("Defesa", Combat.Defense(w.Trade, w.Gear) * Factor(w, weapon: false));
                    break;
                case GearSlot.Body:
                    Say("Defesa", Combat.Defense(w.Trade, w.Gear) * Factor(w, weapon: false));
                    Say("Contra o frio", w.Gear.Coat ? FrostRules.CoatLevels : w.Gear.Vest ? FrostRules.VestLevels : 0, "n");
                    Say("Contra o calor", w.Gear.Suit ? 1f : w.Gear.Scales ? 0.5f : 0f, "%");
                    Say("Contra o Miasma", Miasma(w), "%");
                    break;
                case GearSlot.Accessory:
                    Say("Contra o Miasma", Miasma(w), "%");
                    Say("Dias de uso", w.Gear.Mask ? w.Gear.MaskLeft : 0f);
                    break;
                default:
                    bool mining = slot == GearSlot.Pickaxe;
                    float quality = 1f;
                    TaskKind work = mining ? TaskKind.Mine : TaskKind.Chop;
                    if (w.Pieces != null)
                        foreach (Piece p in w.Pieces) if (CraftQualities.ToolFor(p.Item, work)) quality = math.max(quality, CraftQualities.ToolEffect(p.Quality));
                    Say(mining ? "Mineração" : "Corte", w.Tools.Speed(mining) * quality - 1f, "%");
                    break;
            }
            return list;
        }

        /// <summary>Quanto do Miasma da mancha a máscara e o colete seguram.</summary>
        static float Miasma(in Worn w) => 1f - Swamps.PerHour(true, w.Gear.Mask, w.Gear.ScaleVest) / Swamps.PerHour(true, false, false);

        /// <summary>A mesma conta de Pieces.GearFactor, sobre o que se experimenta.</summary>
        static float Factor(in Worn w, bool weapon)
        {
            Item held = weapon ? Combat.BladeOf(w.Trade, w.Gear) : default;
            CraftQuality best = CraftQuality.Common;
            if (w.Pieces != null)
                foreach (Piece p in w.Pieces)
                {
                    if (!(weapon ? CraftQualities.IsWeapon(p.Item) : CraftQualities.IsArmor(p.Item))) continue;
                    if (held != default && p.Item != held) continue;
                    if (p.Quality > best) best = p.Quality;
                }
            return GearQuality.Factor(best);
        }
    }
}
