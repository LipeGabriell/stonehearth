using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// A storage's window (a click on a chest, a crate, the strongbox or a stockpile on the
    /// ground): what is in it, slot by slot, each thing drawn from its own model with how many;
    /// how full it is; what it takes (by kind of thing, or thing by thing); its priority (haulers
    /// carry things from lower to higher). A chest keeps food from spoiling as fast; the strongbox
    /// holds the village's coins.
    /// </summary>
    public partial class GameUI
    {
        Entity _storageOpen;
        bool _storageItems;

        /// <summary>Open the window of a storage: a stockpile, a chest or crate (its own stockpile),
        /// or the strongbox.</summary>
        public void OpenStorage(Entity entity)
        {
            _storageOpen = entity;
            OpenWindow("armazem");
        }

        /// <summary>Captures: the storage window's item-by-item list open.</summary>
        void ShowStorageItems() { _storageItems = true; RenderWindow(); }

        /// <summary>The kinds of things, as the storage's filter groups them.</summary>
        static readonly string[] StorageKinds = { "Comida", "Madeira", "Pedra e minério", "Ferramentas e armas", "Móveis e objetos", "Outros" };

        static int KindOf(Item item)
        {
            if (ItemCatalog.IsFurniture(item)) return 4;
            if (ItemCatalog.IsFood(item) || item == Item.Grain || item == Item.Flour) return 0;
            switch (item)
            {
                case Item.Log: case Item.Sapling:
                    return 1;
                case Item.Stone: case Item.StoneBrick: case Item.DarkStone: case Item.Sandstone: case Item.Clay: case Item.ClayBrick:
                case Item.Coal: case Item.CopperOre: case Item.IronOre: case Item.GoldOre: case Item.TinOre: case Item.SilverOre:
                case Item.IronBar: case Item.CopperBar: case Item.BronzeBar:
                    return 2;
                case Item.Axe: case Item.Pickaxe: case Item.Hoe: case Item.Saw: case Item.Ladle: case Item.IronPickaxe: case Item.IronAxe:
                case Item.WoodenSword: case Item.Sword: case Item.Hammer: case Item.Chisel: case Item.FishingRod: case Item.Crook: case Item.Snare: case Item.Bow:
                case Item.Shield: case Item.Helmet: case Item.Vest: case Item.Spindle: case Item.Smoker: case Item.Bandage:
                case Item.Lute: case Item.Sling: case Item.MilitiaSpear: case Item.TanningKnife: case Item.Crossbow: case Item.EngineerSquare:
                case Item.BlackPickaxe: case Item.BlackAxe: case Item.BlackSword: case Item.ObsidianArrow:
                    return 3;
                case Item.Bed: case Item.Table: case Item.Chair: case Item.Chest: case Item.Crate: case Item.Wheelbarrow: case Item.Vase:
                case Item.Pot: case Item.Trophy: case Item.Candle: case Item.Lantern: case Item.Compass: case Item.Chain:
                    return 4;
                default:
                    return 5;
            }
        }

        static IEnumerable<Item> AllItems()
        {
            foreach (Item item in System.Enum.GetValues(typeof(Item)))
                if (!string.IsNullOrEmpty(ItemCatalog.Name(item))) yield return item;
        }

        /// <summary>The stockpile a storage keeps its things in (a chest's own), or Null.</summary>
        Entity StockpileOf(Entity entity)
        {
            EntityManager em = Em;
            if (entity == Entity.Null || !em.Exists(entity)) return Entity.Null;
            if (em.HasComponent<Stockpile>(entity)) return entity;
            using var q = em.CreateEntityQuery(typeof(Stockpile));
            using var piles = q.ToEntityArray(Unity.Collections.Allocator.Temp);
            foreach (Entity p in piles)
                if (em.GetComponentData<Stockpile>(p).Container == entity) return p;
            return Entity.Null;
        }

        void StorageWindow()
        {
            EntityManager em = Em;
            Entity entity = _storageOpen;
            if (entity == Entity.Null || !em.Exists(entity))
            {
                ObjectIdentity("Estoque", SheetIcon("icons/zone_stock"), "Estoque removido");
                return;
            }
            PartKind? kind = em.HasComponent<MechanicalPart>(entity) ? em.GetComponentData<MechanicalPart>(entity).Kind : (PartKind?)null;

            // The strongbox: the village's coins.
            if (kind == PartKind.Strongbox)
            {
                int coins = em.GetComponentData<Treasury>(Colony.Ensure(em)).Coins;
                ObjectIdentity("Cofre", SheetIcon("icons/coins"), coins == 1 ? "1 moeda" : $"{coins} moedas");
                PartActions(entity);
                return;
            }

            string title = kind.HasValue ? Capital(PartCatalog.Name(kind.Value)) : "Estoque";
            VisualElement portrait = kind switch
            {
                PartKind.Chest => SheetItem(Item.Chest),
                PartKind.Crate => SheetItem(Item.Crate),
                _ => SheetIcon("icons/zone_stock"),
            };
            Entity pile = StockpileOf(entity);
            if (pile == Entity.Null)
            {
                ObjectIdentity(title, portrait, kind.HasValue && !MechanicsSystem.IsBuilt(em, entity) ? "Em construção" : "Sem espaço para guardar");
                return;
            }
            Stockpile sp = em.GetComponentData<Stockpile>(pile);
            DynamicBuffer<StockpileSlot> slots = em.GetBuffer<StockpileSlot>(pile);

            // ---- what is in it
            int used = 0, things = 0;
            int places = 0;
            foreach (StockpileSlot s in slots)
            {
                if (!s.Outside) places++;
                if (s.Count > 0) { used++; things += s.Count; }
            }
            ObjectIdentity(title, portrait, $"{used}/{places} espaços ocupados");
            PartActions(entity);
            string units = things == 1 ? "1 unidade" : $"{things} unidades";
            Add(Cozy.Txt($"{units} · até {sp.PerSlot} por espaço", 13f, Cozy.Creme));
            if (sp.Protected) Add(Cozy.Txt("Alimentos duram mais aqui", 12f, Cozy.Broto));
            if (used > 1)
                Add(Cozy.Button("Organizar pilhas", () =>
                {
                    if (!Em.HasBuffer<StockpileSlot>(pile)) return;
                    StockpileOps.Organize(Em.GetBuffer<StockpileSlot>(pile), Em.GetComponentData<Stockpile>(pile).PerSlot);
                    RenderWindow();
                }, Cozy.Sage, 12f));
            var grid = Cozy.Row(4);
            grid.style.flexWrap = Wrap.Wrap;
            grid.style.marginTop = 6;
            for (int i = 0; i < slots.Length; i++)
            {
                StockpileSlot s = slots[i];
                if (s.Outside) continue;
                var tile = new VisualElement();
                tile.style.width = 52;
                tile.style.height = 52;
                tile.style.marginBottom = 4;
                tile.style.alignItems = Align.Center;
                tile.style.justifyContent = Justify.Center;
                tile.style.backgroundColor = s.Count > 0 ? new Color(0.98f, 0.95f, 0.87f, 0.9f) : new Color(0f, 0f, 0f, 0.18f);
                Cozy.Border(tile, s.Count > 0 ? Cozy.Moldura : new Color(0f, 0f, 0f, 0.25f), 2f, 0f);
                if (s.Count > 0)
                {
                    tile.Add(Cozy.ItemIcon(s.Item, 34f));
                    var count = Cozy.Text(s.Count.ToString(), 12f, Cozy.Moldura, bold: true);
                    count.style.position = Position.Absolute;
                    count.style.right = 3;
                    count.style.bottom = 1;
                    tile.Add(count);
                    tile.tooltip = $"{ItemCatalog.Name(s.Item)} · {s.Count}" + (ItemCatalog.IsFood(s.Item) && s.Spoil > 0.6f ? " · quase estragando" : "")
                        + (ToolNote(s.Item).Length > 0 ? "\n" + Capital(ToolNote(s.Item)) : "")
                        + PiecesNote(em, Settlements.Of(em, sp.Min), s.Item); // Ofícios: qualidade e autor das peças do lugar
                    if (ItemCatalog.IsFood(s.Item) && s.Spoil > 0.6f) Cozy.Border(tile, Cozy.Terracotta, 2f, 0f);
                }
                grid.Add(tile);
            }
            Add(grid);

            // ---- priority
            var priority = Cozy.Row(4);
            priority.style.marginTop = 10;
            priority.style.alignItems = Align.Center;
            var pLabel = Cozy.Text("Prioridade", 14f, Cozy.Creme, bold: true);
            pLabel.style.width = 110;
            pLabel.tooltip = "Os carregadores abastecem primeiro os estoques de maior prioridade.";
            priority.Add(pLabel);
            for (int p = 1; p <= 5; p++)
            {
                byte level = (byte)p;
                Button b = Cozy.Button(p.ToString(), () => SetStorage(pile, (ref Stockpile s2) => s2.Priority = level), sp.Rank == p ? Cozy.Honey : Cozy.CreamDark, 13f);
                priority.Add(b);
            }
            Add(priority);

            // ---- what it takes
            var takes = Cozy.Row(4);
            takes.style.marginTop = 8;
            takes.style.alignItems = Align.Center;
            takes.style.flexWrap = Wrap.Wrap;
            var tLabel = Cozy.Text("Aceita", 14f, Cozy.Creme, bold: true);
            tLabel.style.width = 110;
            takes.Add(tLabel);
            takes.Add(Cozy.Button("Tudo", () => SetStorage(pile, (ref Stockpile s2) => { s2.Allowed = 0; s2.Allowed2 = 0; s2.Allowed3 = 0; s2.Allowed4 = 0; }), sp.TakesAll ? Cozy.Honey : Cozy.CreamDark, 12f));
            for (int k = 0; k < StorageKinds.Length; k++)
            {
                int group = k;
                int all = 0, on = 0;
                foreach (Item item in AllItems()) if (KindOf(item) == group) { all++; if (sp.Accepts(item)) on++; }
                Color fill = on == all ? Cozy.Honey : on > 0 ? Cozy.MadeiraClara : Cozy.CreamDark;
                Button b = Cozy.Button(StorageKinds[k], () => ToggleKind(pile, group), fill, 12f);
                b.tooltip = on == all ? "Tudo aceito" : on > 0 ? "Alguns itens aceitos" : "Nenhum item aceito";
                takes.Add(b);
            }
            Add(takes);
            Button detail = Cozy.Btn(_storageItems ? "Ocultar itens" : "Escolher itens", () => { _storageItems = !_storageItems; RenderWindow(); },
                Cozy.BtnKind.Secondary, small: true);
            detail.style.marginTop = 6;
            detail.style.alignSelf = Align.FlexStart;
            Add(detail);
            if (_storageItems)
            {
                var list = Cozy.Row(3);
                list.style.flexWrap = Wrap.Wrap;
                list.style.marginTop = 4;
                foreach (Item item in AllItems())
                {
                    Item it = item;
                    bool yes = sp.Accepts(item);
                    var cell = new Button(() => ToggleItem(pile, it));
                    cell.style.width = 40;
                    cell.style.height = 40;
                    cell.style.paddingLeft = cell.style.paddingRight = cell.style.paddingTop = cell.style.paddingBottom = 2;
                    cell.style.backgroundColor = yes ? new Color(0.98f, 0.95f, 0.87f, 0.95f) : new Color(0f, 0f, 0f, 0.25f);
                    Cozy.Border(cell, yes ? Cozy.Honey : new Color(0f, 0f, 0f, 0.3f), 2f, 0f);
                    VisualElement icon = Cozy.ItemIcon(item, 30f);
                    icon.style.opacity = yes ? 1f : 0.35f;
                    cell.Add(icon);
                    cell.tooltip = ItemCatalog.Name(item) + (yes ? " · aceita" : " · não aceita");
                    list.Add(cell);
                }
                Add(list);
            }

            if (sp.Container != Entity.Null) return;
            Entity beside = Zones.StockpileBeside(em, pile);
            ZoneButtons("Juntar com o estoque ao lado", beside, () => OpenStorage(Zones.JoinStockpiles(Em, pile, beside)),
                "Excluir estoque", "O que está guardado fica no chão.", () => Zones.RemoveStockpile(Em, pile));
        }

        delegate void StorageChange(ref Stockpile s);

        void SetStorage(Entity pile, StorageChange change)
        {
            EntityManager em = Em;
            if (!em.Exists(pile)) return;
            Stockpile s = em.GetComponentData<Stockpile>(pile);
            change(ref s);
            em.SetComponentData(pile, s);
            Sounds.Ui("click", 0.35f);
            RenderWindow();
        }

        /// <summary>Which items a storage takes, every item: from its two masks (both 0: all).</summary>
        static void SetAccepts(ref Stockpile s, System.Func<Item, bool> takes)
        {
            ulong a = 0, b = 0, c3 = 0, c4 = 0;
            bool every = true;
            foreach (Item item in AllItems())
            {
                bool yes = takes(item);
                every &= yes;
                int i = (int)item;
                if (!yes) continue;
                if (i < 64) a |= 1ul << i;
                else if (i < 128) b |= 1ul << (i - 64);
                else if (i < 192) c3 |= 1ul << (i - 128);
                else c4 |= 1ul << (i - 192); // H4-7: itens de 192 em diante
            }
            if (every) { a = 0; b = 0; c3 = 0; c4 = 0; }
            else if (a == 0 && b == 0 && c3 == 0 && c4 == 0) c4 = 1ul << 63; // takes nothing: the bit of item 255, which no item is
            s.Allowed = a;
            s.Allowed2 = b;
            s.Allowed3 = c3;
            s.Allowed4 = c4;
        }

        void ToggleKind(Entity pile, int group)
        {
            SetStorage(pile, (ref Stockpile s) =>
            {
                Stockpile before = s;
                bool allOn = true;
                foreach (Item item in AllItems()) if (KindOf(item) == group && !before.Accepts(item)) allOn = false;
                SetAccepts(ref s, item => KindOf(item) == group ? !allOn : before.Accepts(item));
            });
        }

        void ToggleItem(Entity pile, Item which)
        {
            SetStorage(pile, (ref Stockpile s) =>
            {
                Stockpile before = s;
                SetAccepts(ref s, item => item == which ? !before.Accepts(item) : before.Accepts(item));
            });
        }
    }
}
