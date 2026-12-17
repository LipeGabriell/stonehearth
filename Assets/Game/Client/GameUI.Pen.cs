using Hearth.Village;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// A pen's window: a click inside ground a fence closes in. Fenced ground that is not a pen yet
    /// can become a pasture (sheep) or a coop (hens); a pen shows its animals, the grain in its
    /// trough and what to do with the animals past its cap, and can be let go (the fence stays).
    /// </summary>
    public partial class GameUI
    {
        Entity _pen;
        int3 _penCell;

        public void OpenPen(Entity pen, int3 cell)
        {
            _pen = pen;
            _penCell = cell;
            OpenWindow("cercado");
        }

        Entity _animal;

        public void OpenAnimal(Entity animal)
        {
            _animal = animal;
            OpenWindow("animal");
        }

        /// <summary>An animal's window (a click on it): a pen animal's day and how friendly it is
        /// with its keeper; a pet, whose it is.</summary>
        void AnimalWindow()
        {
            EntityManager em = Em;
            if (_animal == Entity.Null || !em.Exists(_animal))
            {
                ObjectIdentity("Animal", SheetIcon("icons/galinha"), "Animal ausente");
                return;
            }
            if (em.HasComponent<Pet>(_animal))
            {
                Pet pet = em.GetComponentData<Pet>(_animal);
                Entity owner = ColonyLog.Find(em, pet.OwnerId);
                string whose = owner != Entity.Null && em.Exists(owner) ? $"Mascote de {em.GetComponentData<Villager>(owner).Name}" : "Mascote da vila";
                ObjectIdentity(pet.Name.Length > 0 ? pet.Name.ToString() : "Coelho", AnimalPortrait("rabbit"), whose);
                return;
            }
            Animal a = em.GetComponentData<Animal>(_animal);
            bool hen = a.Kind == AnimalKind.Hen;
            bool sick = em.Exists(a.Pen) && em.HasComponent<Pen>(a.Pen)
                && em.GetComponentData<Pen>(a.Pen).IsSick(em.GetComponentData<WorldTime>(Colony.Ensure(em)).Day);
            ObjectIdentity(hen ? "Galinha" : "Ovelha", AnimalPortrait(hen ? "chicken" : "sheep"),
                sick ? "Doente" : a.Fed ? "Comeu hoje" : "Sem ração hoje", danger: sick || !a.Fed);
            if (!hen)
            {
                var wool = Cozy.Row(6);
                wool.style.marginTop = 6;
                wool.style.alignItems = Align.Center;
                wool.Add(Cozy.Text("Lã", 13f, Cozy.Creme));
                wool.Add(Cozy.Meter(a.Wool, Cozy.Creme, 8f, 160f));
                Add(wool);
            }
            Entity keeper = a.KeeperId != 0 ? ColonyLog.Find(em, a.KeeperId) : Entity.Null;
            var bond = Cozy.Row(6);
            bond.style.marginTop = 6;
            bond.style.alignItems = Align.Center;
            if (keeper != Entity.Null && em.Exists(keeper))
            {
                bond.Add(Cozy.Text($"Amizade com {em.GetComponentData<Villager>(keeper).Name}", 13f, Cozy.Creme));
                VisualElement meter = Cozy.Meter(a.Friendship, Cozy.Mel, 8f, 120f);
                meter.tooltip = hen ? "A amizade aumenta a chance de um ovo extra." : "A amizade acelera o crescimento da lã.";
                bond.Add(meter);
            }
            else bond.Add(Cozy.Txt("Sem cuidador", 13f, Cozy.CremeSuave));
            Add(bond);
        }

        Entity _tree;
        readonly System.Collections.Generic.List<int3> _fruitCount = new System.Collections.Generic.List<int3>();

        public void OpenTree(Entity tree)
        {
            _tree = tree;
            OpenWindow("arvore");
        }

        /// <summary>A tree's window (a click on it): what it is, the logs it gives, and felling it.</summary>
        void TreeWindow()
        {
            EntityManager em = Em;
            if (_tree == Entity.Null || !em.Exists(_tree))
            {
                ObjectIdentity("Árvore", SheetIcon("icons/arvore"), "Cortada");
                return;
            }
            TreeSite t = em.GetComponentData<StandingTree>(_tree).Site;
            Entity colony = Colony.Ensure(em);
            DynamicBuffer<HarvestOrder> orders = em.GetBuffer<HarvestOrder>(colony);
            bool marked = false, picking = false;
            foreach (HarvestOrder order in orders)
            {
                if (!order.Voxel.Equals(t.Base)) continue;
                marked |= order.Kind == HarvestKind.Tree;
                picking |= order.Kind == HarvestKind.Fruit;
            }
            string state = marked && picking ? "Corte e colheita marcados" : marked ? "Corte marcado"
                : picking ? "Colheita marcada" : Capitalised(TreeEntitySystem.SizeName(t.Size));
            ObjectIdentity(TreeEntitySystem.KindName(t.Kind), SheetIcon("icons/arvore"), state);
            var facts = Cozy.Row(8);
            facts.style.alignItems = Align.Center;
            facts.Add(Cozy.ItemIcon(Item.Log, 24f));
            facts.Add(Cozy.Txt(ItemCatalog.CountName(Item.Log, t.Logs), 14f, Cozy.Creme));
            Add(facts);
            int3 trunk = t.Base;
            Button fell = Cozy.Btn(marked ? "Cancelar corte" : "Cortar", () =>
            {
                DynamicBuffer<HarvestOrder> o = Em.GetBuffer<HarvestOrder>(Colony.Ensure(Em));
                bool found = false;
                for (int i = o.Length - 1; i >= 0; i--)
                    if (o[i].Kind == HarvestKind.Tree && o[i].Voxel.Equals(trunk)) { o.RemoveAt(i); found = true; }
                if (!found) o.Add(new HarvestOrder { Kind = HarvestKind.Tree, Voxel = trunk });
                RenderWindow();
            }, marked ? Cozy.BtnKind.Ghost : Cozy.BtnKind.Secondary, small: true);
            var buttons = Cozy.Row(6);
            buttons.style.marginTop = 10;
            buttons.style.flexWrap = Wrap.Wrap;
            buttons.Add(fell);
            buttons.Add(NowButton("Cortar já", HarvestKind.Tree, trunk));
            int ripe = 0;
            if (t.BearsFruit)
            {
                FruitSystem.Count(em, t, _fruitCount, out ripe, out int growing);
                Item fruitItem = t.Kind == TreeKind.Orange ? Item.Orange : Item.Apple;
                var crop = Cozy.Row(8);
                crop.style.alignItems = Align.Center;
                crop.Add(Cozy.ItemIcon(fruitItem, 24f));
                crop.Add(Cozy.Text(ripe > 0 ? $"{ripe} maduras" + (growing > 0 ? $" · {growing} crescendo" : "")
                    : growing > 0 ? $"{growing} crescendo" : "Sem frutas", 14f, Cozy.Creme, bold: ripe > 0));
                Add(crop);
            }
            if (t.BearsFruit && ripe > 0)
            {
                Button pick = Cozy.Btn(picking ? "Cancelar colheita" : "Colher", () =>
                {
                    DynamicBuffer<HarvestOrder> o = Em.GetBuffer<HarvestOrder>(Colony.Ensure(Em));
                    bool found = false;
                    for (int i = o.Length - 1; i >= 0; i--)
                        if (o[i].Kind == HarvestKind.Fruit && o[i].Voxel.Equals(trunk)) { o.RemoveAt(i); found = true; }
                    if (!found) o.Add(new HarvestOrder { Kind = HarvestKind.Fruit, Voxel = trunk });
                    RenderWindow();
                }, picking ? Cozy.BtnKind.Ghost : Cozy.BtnKind.Primary, small: true);
                buttons.Add(pick);
                buttons.Add(NowButton("Colher já", HarvestKind.Fruit, trunk));
            }
            Add(buttons);
        }

        int3 _bush;

        public void OpenBush(int3 bush)
        {
            _bush = bush;
            OpenWindow("moita");
        }

        /// <summary>A berry bush or a clump of mushrooms (a click on it): what it gives, picking it.</summary>
        void BushWindow()
        {
            EntityManager em = Em;
            ushort block = VoxelReader.Create(em).Block(_bush);
            bool mushrooms = block == BlockIds.Mushroom;
            if (block != BlockIds.BerryBush && !mushrooms)
            {
                ObjectIdentity("Moita", SheetIcon("icons/folha"), "Colhida");
                return;
            }
            int3 at = _bush;
            bool marked = false;
            foreach (HarvestOrder o in em.GetBuffer<HarvestOrder>(Colony.Ensure(em)))
                if (o.Kind == HarvestKind.Bush && o.Voxel.Equals(at)) marked = true;
            ObjectIdentity(mushrooms ? "Cogumelos" : "Arbusto de frutinhas", SheetItem(mushrooms ? Item.Mushroom : Item.Berries),
                marked ? "Colheita marcada" : "Pronto para colher");
            Add(Cozy.Txt(mushrooms ? "1 cogumelo" : "1 frutinha e ervas", 14f, Cozy.Creme));
            Button pick = Cozy.Btn(marked ? "Cancelar colheita" : "Colher", () =>
            {
                DynamicBuffer<HarvestOrder> orders = Em.GetBuffer<HarvestOrder>(Colony.Ensure(Em));
                bool found = false;
                for (int i = orders.Length - 1; i >= 0; i--)
                    if (orders[i].Kind == HarvestKind.Bush && orders[i].Voxel.Equals(at)) { orders.RemoveAt(i); found = true; }
                if (!found) orders.Add(new HarvestOrder { Kind = HarvestKind.Bush, Voxel = at });
                RenderWindow();
            }, marked ? Cozy.BtnKind.Ghost : Cozy.BtnKind.Primary, small: true);
            var row = Cozy.Row(6);
            row.style.marginTop = 10;
            row.Add(pick);
            row.Add(NowButton("Colher já", HarvestKind.Bush, at));
            Add(row);
        }

        /// <summary>A "já" button: the order made (or kept) and put before every other, so the
        /// nearest villager who may do it goes next.</summary>
        Button NowButton(string label, HarvestKind kind, int3 voxel)
        {
            Button now = Cozy.Btn(label, () =>
            {
                DynamicBuffer<HarvestOrder> o = Em.GetBuffer<HarvestOrder>(Colony.Ensure(Em));
                for (int i = o.Length - 1; i >= 0; i--)
                    if (o[i].Kind == kind && o[i].Voxel.Equals(voxel)) o.RemoveAt(i);
                o.Add(new HarvestOrder { Kind = kind, Voxel = voxel, Urgent = true });
                if (ToolController.Instance != null) ToolController.Instance.Message = "Ordem priorizada.";
                RenderWindow();
            }, Cozy.BtnKind.Secondary, "icons/urgente", small: true);
            now.tooltip = "Põe esta ordem na frente da fila.";
            return now;
        }

        System.Collections.Generic.List<int3> _blocks = new System.Collections.Generic.List<int3>();
        ushort _blocksKind;

        public void OpenBlocks(System.Collections.Generic.List<int3> blocks, ushort kind)
        {
            _blocks = blocks;
            _blocksKind = kind;
            OpenWindow("rocha");
        }

        /// <summary>A pile of loose stones or an ore vein (a click on it): what digging it gives.</summary>
        void BlocksWindow()
        {
            EntityManager em = Em;
            VoxelReader reader = VoxelReader.Create(em);
            var left = new System.Collections.Generic.List<int3>();
            foreach (int3 v in _blocks) if (reader.Block(v) == _blocksKind) left.Add(v);
            bool ore = BlockIds.IsOre(_blocksKind);
            Item item = ore ? ItemCatalog.OreOf(_blocksKind) : Item.Stone;
            string name = ore ? $"Veio de {ItemCatalog.Name(item).ToLowerInvariant()}" : "Pedras soltas";
            bool marked = left.Count > 0 && ConstructionApi.MarkedForDigging(em, left[0]);
            int gives = ore ? left.Count : (left.Count + BuildCredit.Of(em).Recovered(item) * BuildCredit.LoosePerStone / BuildCredit.RockPerStone) / BuildCredit.LoosePerStone;
            ObjectIdentity(name, SheetItem(item), left.Count == 0 ? "Escavado" : marked ? "Escavação marcada" : ItemCatalog.CountName(item, gives));
            if (left.Count == 0) return;
            if (marked) Add(Cozy.Txt(ItemCatalog.CountName(item, gives), 14f, Cozy.Creme));
            if (!ore) Add(Cozy.Txt($"Cada {BuildCredit.LoosePerStone} fragmentos rendem 1 pedra. As sobras se acumulam.", 12f, Cozy.CremeSuave, wrap: true));
            Button dig = Cozy.Btn("Escavar", () =>
            {
                ConstructionApi.SubmitDigCells(Em, left, out _);
                RenderWindow();
            }, Cozy.BtnKind.Primary, small: true);
            dig.SetEnabled(!marked);
            dig.style.marginTop = 10;
            dig.style.alignSelf = Align.FlexStart;
            Add(dig);
        }

        void PenWindow()
        {
            EntityManager em = Em;
            if (_pen != Entity.Null && em.Exists(_pen) && em.HasComponent<Pen>(_pen))
            {
                Pen p = em.GetComponentData<Pen>(_pen);
                bool hens = p.Kind == AnimalKind.Hen;
                int animals = Pens.Count(em, _pen);
                Entity pen = _pen;
                int day = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Day;
                bool sick = p.IsSick(day);
                ObjectIdentity(hens ? "Galinheiro" : "Pasto", SheetIcon(hens ? "icons/galinha" : "icons/ovelha"),
                    $"{animals}/{p.Cap} {(hens ? "galinhas" : "ovelhas")}" + (sick ? " · Doença no cercado" : ""), danger: sick);
                var feed = Cozy.Txt($"{p.Size.x} × {p.Size.y} · {ItemCatalog.CountName(Item.Grain, p.Feed)} no cocho", 13f, Cozy.CremeSuave);
                feed.tooltip = hens ? "Cada galinha consome uma ração de manhã e põe um ovo." : "Cada ovelha consome uma ração de manhã.";
                feed.pickingMode = PickingMode.Position;
                feed.style.whiteSpace = WhiteSpace.Normal;
                feed.style.marginTop = 4;
                Add(feed);
                if (sick)
                {
                    var care = Cozy.Row(6);
                    care.style.flexWrap = Wrap.Wrap;
                    care.style.alignItems = Align.Center;
                    care.Add(Cozy.Txt($"Produção e reprodução em pausa até o dia {p.SickUntilDay}.", 12f, Cozy.Telha, wrap: true));
                    Button treat = Cozy.Btn("Tratar com chá", () =>
                    {
                        if (!Pens.Treat(Em, pen, out string why) && ToolController.Instance != null)
                            ToolController.Instance.Message = why;
                        RenderWindow();
                    }, Cozy.BtnKind.Secondary, small: true);
                    treat.tooltip = "Um curandeiro usa um chá de ervas do estoque para tratar o cercado.";
                    care.Add(treat);
                    Add(care);
                }
                var policy = Cozy.Row(4);
                policy.style.marginTop = 10;
                policy.style.alignItems = Align.Center;
                policy.style.flexWrap = Wrap.Wrap;
                var label = Cozy.Text("Animais excedentes", 14f, Cozy.Creme, bold: true);
                label.style.width = 140;
                policy.Add(label);
                foreach ((string name, SurplusPolicy what, string tip) in new[]
                {
                    ("Vender", SurplusPolicy.Sell, "Vendidos ao próximo comerciante."),
                    ("Abater", SurplusPolicy.Slaughter, "Viram carne (e lã, das ovelhas)."),
                    ("Soltar", SurplusPolicy.Release, "Vão embora para o mato."),
                })
                {
                    SurplusPolicy choice = what;
                    Button b = Cozy.Button(name, () =>
                    {
                        Pen q = Em.GetComponentData<Pen>(pen);
                        q.Policy = choice;
                        Em.SetComponentData(pen, q);
                        RenderWindow();
                    }, p.Policy == what ? Cozy.Honey : Cozy.CreamDark, 12f);
                    b.tooltip = tip;
                    policy.Add(b);
                }
                Add(policy);
                Button undo = Cozy.Button(hens ? "Excluir galinheiro" : "Excluir pasto", () =>
                {
                    Pens.Remove(Em, pen);
                    CloseWindow();
                }, Cozy.Terracotta, 12f);
                undo.tooltip = "Os animais vão embora.";
                undo.style.marginTop = 12;
                undo.style.alignSelf = Align.FlexStart;
                Add(undo);
                return;
            }

            Enclosures.Result found = Enclosures.Find(em, _penCell, out int3 min, out int2 size);
            ObjectIdentity("Cercado", SheetIcon("icons/cerca"), found == Enclosures.Result.Closed
                ? $"{size.x} × {size.y}" : "Cercado inválido", danger: found != Enclosures.Result.Closed);
            if (found != Enclosures.Result.Closed)
            {
                Add(Cozy.Text(found switch
                {
                    Enclosures.Result.NotARectangle => "Faça uma cerca retangular.",
                    Enclosures.Result.TooSmall => "Deixe pelo menos 2 × 2 livres dentro da cerca.",
                    _ => "Feche a cerca e respeite o limite de 16 × 16.",
                }, 13f, Cozy.InkSoft));
                return;
            }
            var choices = Cozy.Row(8);
            choices.style.marginTop = 10;
            foreach ((string name, AnimalKind kind, string icon) in new[] { ("Pasto de ovelhas", AnimalKind.Sheep, "icons/ovelha"), ("Galinheiro", AnimalKind.Hen, "icons/galinha") })
            {
                AnimalKind k = kind;
                int cap = math.max(1, size.x * size.y / (kind == AnimalKind.Hen ? 4 : 8));
                // The animal's icon and the words side by side inside the button.
                Button b = Cozy.Button("", () => MakePen(min, size, k), Cozy.Sage, 15f);
                var inside = Cozy.Row(6);
                inside.style.alignItems = Align.Center;
                inside.pickingMode = PickingMode.Ignore;
                inside.Add(Cozy.Icon(icon, Cozy.Creme, 26f));
                var words = Cozy.Text($"{name} (até {cap})", 15f, Cozy.Moldura, bold: true);
                words.pickingMode = PickingMode.Ignore;
                inside.Add(words);
                b.Add(inside);
                b.tooltip = k == AnimalKind.Hen ? "Produz ovos." : "Produz lã.";
                b.style.paddingLeft = b.style.paddingRight = 10;
                b.style.height = 40;
                choices.Add(b);
            }
            Add(choices);
        }

        /// <summary>Captures: make the open fenced ground a pen (0 a coop, 1 a pasture).</summary>
        void MakePenForTest(int kind)
        {
            if (Enclosures.Find(Em, _penCell, out int3 min, out int2 size) == Enclosures.Result.Closed)
                MakePen(min, size, kind == 0 ? AnimalKind.Hen : AnimalKind.Sheep);
        }

        void MakePen(int3 min, int2 size, AnimalKind kind)
        {
            _pen = Pens.Found(Em, min, size, kind);
            Sounds.Ui("confirm", 0.45f);
            RenderWindow();
        }
    }
}
