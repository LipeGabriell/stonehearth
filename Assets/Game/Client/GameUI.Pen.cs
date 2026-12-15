using Hearth.Village;
using Hearth.Voxels;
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
                _windowTitle.text = "Animal";
                Add(Cozy.Text("Este animal não está mais aqui.", 13f, Cozy.InkSoft));
                return;
            }
            if (em.HasComponent<Pet>(_animal))
            {
                Pet pet = em.GetComponentData<Pet>(_animal);
                _windowTitle.text = pet.Name.ToString();
                Entity owner = ColonyLog.Find(em, pet.OwnerId);
                string whose = owner != Entity.Null && em.Exists(owner) ? $"Mascote de {em.GetComponentData<Hearth.Village.Villager>(owner).Name}" : "Mascote da vila";
                Add(Cozy.Text(whose, 15f, Cozy.Creme, bold: true));
                return;
            }
            Animal a = em.GetComponentData<Animal>(_animal);
            bool hen = a.Kind == AnimalKind.Hen;
            _windowTitle.text = hen ? "Galinha" : "Ovelha";
            var head = Cozy.Row(8);
            head.style.alignItems = Align.Center;
            head.Add(Cozy.Icon(hen ? "icons/galinha" : "icons/ovelha", Cozy.Creme, 30f));
            head.Add(Cozy.Text(a.Fed ? "Comeu hoje" : "Sem ração hoje", 14f, a.Fed ? Cozy.Creme : Cozy.Telha, bold: true));
            Add(head);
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
                bond.Add(Cozy.Text($"Amizade com {em.GetComponentData<Hearth.Village.Villager>(keeper).Name}", 13f, Cozy.Creme));
                VisualElement meter = Cozy.Meter(a.Friendship, Cozy.Mel, 8f, 120f);
                meter.tooltip = hen ? "Quanto mais amiga, mais vezes põe um ovo a mais" : "Quanto mais amiga, mais rápido a lã cresce";
                bond.Add(meter);
            }
            else bond.Add(Cozy.Text("Ninguém cuida dela ainda", 13f, Cozy.InkSoft));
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
                _windowTitle.text = "Árvore";
                Add(Cozy.Text("Esta árvore já foi cortada.", 13f, Cozy.InkSoft));
                return;
            }
            TreeSite t = em.GetComponentData<StandingTree>(_tree).Site;
            _windowTitle.text = TreeEntitySystem.KindName(t.Kind);
            var facts = Cozy.Row(8);
            facts.style.alignItems = Align.Center;
            facts.Add(Cozy.ItemIcon(Hearth.Voxels.Construction.Item.Log, 24f));
            facts.Add(Cozy.Text($"{Capitalised(TreeEntitySystem.SizeName(t.Size))} · {t.Logs} toras", 14f, Cozy.Creme, bold: true));
            Add(facts);
            Entity colony = Hearth.Voxels.Construction.Colony.Ensure(em);
            DynamicBuffer<HarvestOrder> orders = em.GetBuffer<HarvestOrder>(colony);
            int marked = -1;
            for (int i = 0; i < orders.Length; i++)
                if (orders[i].Kind == HarvestKind.Tree && orders[i].Voxel.Equals(t.Base)) marked = i;
            int3 trunk = t.Base;
            Button fell = Cozy.Button(marked >= 0 ? "Não cortar" : "Cortar", () =>
            {
                DynamicBuffer<HarvestOrder> o = Em.GetBuffer<HarvestOrder>(Hearth.Voxels.Construction.Colony.Ensure(Em));
                bool found = false;
                for (int i = o.Length - 1; i >= 0; i--)
                    if (o[i].Kind == HarvestKind.Tree && o[i].Voxel.Equals(trunk)) { o.RemoveAt(i); found = true; }
                if (!found) o.Add(new HarvestOrder { Kind = HarvestKind.Tree, Voxel = trunk });
                RenderWindow();
            }, marked >= 0 ? Cozy.CreamDark : Cozy.Sage, 13f);
            var buttons = Cozy.Row(6);
            buttons.style.marginTop = 10;
            buttons.Add(fell);
            buttons.Add(NowButton("Cortar já", HarvestKind.Tree, trunk));
            int ripe = 0;
            if (t.BearsFruit)
            {
                FruitSystem.Count(em, t, _fruitCount, out ripe, out int growing);
                Hearth.Voxels.Construction.Item fruitItem = t.Kind == TreeKind.Orange ? Hearth.Voxels.Construction.Item.Orange : Hearth.Voxels.Construction.Item.Apple;
                var crop = Cozy.Row(8);
                crop.style.alignItems = Align.Center;
                crop.Add(Cozy.ItemIcon(fruitItem, 24f));
                crop.Add(Cozy.Text(ripe > 0 ? $"{ripe} maduras" + (growing > 0 ? $" · {growing} crescendo" : "")
                    : growing > 0 ? $"Sem frutas maduras · {growing} crescendo" : "Sem frutas · floresce em alguns dias", 14f, Cozy.Creme, bold: ripe > 0));
                Add(crop);
            }
            if (t.BearsFruit && ripe > 0)
            {
                bool picking = false;
                for (int i = 0; i < orders.Length; i++)
                    if (orders[i].Kind == HarvestKind.Fruit && orders[i].Voxel.Equals(t.Base)) picking = true;
                Button pick = Cozy.Button(picking ? "Não colher" : "Colher", () =>
                {
                    DynamicBuffer<HarvestOrder> o = Em.GetBuffer<HarvestOrder>(Hearth.Voxels.Construction.Colony.Ensure(Em));
                    bool found = false;
                    for (int i = o.Length - 1; i >= 0; i--)
                        if (o[i].Kind == HarvestKind.Fruit && o[i].Voxel.Equals(trunk)) { o.RemoveAt(i); found = true; }
                    if (!found) o.Add(new HarvestOrder { Kind = HarvestKind.Fruit, Voxel = trunk });
                    RenderWindow();
                }, picking ? Cozy.CreamDark : Cozy.Honey, 13f);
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
                _windowTitle.text = "Moita";
                Add(Cozy.Text("Já foi colhida.", 13f, Cozy.InkSoft));
                return;
            }
            _windowTitle.text = mushrooms ? "Cogumelos" : "Arbusto de frutinhas";
            var facts = Cozy.Row(8);
            facts.style.alignItems = Align.Center;
            facts.Add(Cozy.ItemIcon(mushrooms ? Hearth.Voxels.Construction.Item.Mushroom : Hearth.Voxels.Construction.Item.Berries, 24f));
            facts.Add(Cozy.Text(mushrooms ? "3 cogumelos" : "4 frutinhas e ervas", 14f, Cozy.Creme, bold: true));
            Add(facts);
            int3 at = _bush;
            bool marked = false;
            foreach (HarvestOrder o in em.GetBuffer<HarvestOrder>(Hearth.Voxels.Construction.Colony.Ensure(em)))
                if (o.Kind == HarvestKind.Bush && o.Voxel.Equals(at)) marked = true;
            Button pick = Cozy.Button(marked ? "Não colher" : "Colher", () =>
            {
                DynamicBuffer<HarvestOrder> orders = Em.GetBuffer<HarvestOrder>(Hearth.Voxels.Construction.Colony.Ensure(Em));
                bool found = false;
                for (int i = orders.Length - 1; i >= 0; i--)
                    if (orders[i].Kind == HarvestKind.Bush && orders[i].Voxel.Equals(at)) { orders.RemoveAt(i); found = true; }
                if (!found) orders.Add(new HarvestOrder { Kind = HarvestKind.Bush, Voxel = at });
                RenderWindow();
            }, marked ? Cozy.CreamDark : Cozy.Honey, 13f);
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
            Button now = Cozy.Button(label, () =>
            {
                DynamicBuffer<HarvestOrder> o = Em.GetBuffer<HarvestOrder>(Hearth.Voxels.Construction.Colony.Ensure(Em));
                for (int i = o.Length - 1; i >= 0; i--)
                    if (o[i].Kind == kind && o[i].Voxel.Equals(voxel)) o.RemoveAt(i);
                o.Add(new HarvestOrder { Kind = kind, Voxel = voxel, Urgent = true });
                if (ToolController.Instance != null) ToolController.Instance.Message = "Prioridade: o próximo morador livre que pode fazer isso vai agora.";
                RenderWindow();
            }, Cozy.Honey, 13f);
            now.tooltip = "Passa na frente de tudo o que está marcado";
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
            Hearth.Voxels.Construction.Item item = ore ? Hearth.Voxels.Construction.ItemCatalog.OreOf(_blocksKind) : Hearth.Voxels.Construction.Item.Stone;
            _windowTitle.text = ore ? $"Veio de {Hearth.Voxels.Construction.ItemCatalog.Name(item).ToLowerInvariant()}" : "Pedras soltas";
            if (left.Count == 0)
            {
                Add(Cozy.Text("Já foi escavado.", 13f, Cozy.InkSoft));
                return;
            }
            int gives = left.Count * (ore ? 1 : VillagerSystem.LooseStoneYield);
            var facts = Cozy.Row(8);
            facts.style.alignItems = Align.Center;
            facts.Add(Cozy.ItemIcon(item, 24f));
            facts.Add(Cozy.Text(Hearth.Voxels.Construction.ItemCatalog.CountName(item, gives), 14f, Cozy.Creme, bold: true));
            Add(facts);
            bool marked = Hearth.Voxels.Construction.ConstructionApi.MarkedForDigging(em, left[0]);
            Button dig = Cozy.Button(marked ? "Marcado para escavar" : "Escavar", () =>
            {
                Hearth.Voxels.Construction.ConstructionApi.SubmitDigCells(Em, left, out _);
                RenderWindow();
            }, marked ? Cozy.CreamDark : Cozy.Sage, 13f);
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
                _windowTitle.text = hens ? "Galinheiro" : "Pasto";
                int animals = Pens.Count(em, _pen);
                var row = Cozy.Row(8);
                row.style.alignItems = Align.Center;
                row.Add(Cozy.Icon(hens ? "icons/galinha" : "icons/ovelha", Cozy.Creme, 34f));
                row.Add(Cozy.Text($"{animals} de {p.Cap} {(hens ? "galinhas" : "ovelhas")} · {p.Size.x} × {p.Size.y}", 16f, Cozy.Creme, bold: true));
                Add(row);
                var feed = Cozy.Text($"No cocho: {p.Feed} de grão · uma ração por animal a cada manhã{(hens ? " · galinha alimentada põe um ovo" : " · ovelhas dão lã")}", 12f, Cozy.InkSoft);
                feed.tooltip = "O fazendeiro traz; cada animal come uma ração por manhã" + (hens ? " e cada galinha alimentada põe um ovo." : ".");
                feed.pickingMode = PickingMode.Position;
                feed.style.whiteSpace = WhiteSpace.Normal;
                feed.style.marginTop = 4;
                Add(feed);
                var policy = Cozy.Row(4);
                policy.style.marginTop = 10;
                policy.style.alignItems = Align.Center;
                policy.style.flexWrap = Wrap.Wrap;
                var label = Cozy.Text("Passou do limite", 14f, Cozy.Creme, bold: true);
                label.style.width = 140;
                label.tooltip = "O que fazer com os animais que nascem além do que o cercado comporta.";
                policy.Add(label);
                Entity pen = _pen;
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
                var outcome = Cozy.Text(p.Policy == SurplusPolicy.Sell ? "Os de sobra vão ao próximo comerciante"
                    : p.Policy == SurplusPolicy.Slaughter ? "Os de sobra viram carne (e lã, das ovelhas)" : "Os de sobra vão embora para o mato", 12f, Cozy.InkSoft);
                outcome.style.marginTop = 2;
                Add(outcome);
                Button undo = Cozy.Button(hens ? "Desfazer o galinheiro" : "Desfazer o pasto", () =>
                {
                    // The animals go off into the wild; the fence stays, ready for something else.
                    using (var q = Em.CreateEntityQuery(typeof(Animal)))
                    using (var all = q.ToEntityArray(Unity.Collections.Allocator.Temp))
                        foreach (Entity a in all) if (Em.GetComponentData<Animal>(a).Pen == pen) Em.DestroyEntity(a);
                    Em.DestroyEntity(pen);
                    _pen = Entity.Null;
                    Sounds.Ui("close", 0.4f);
                    RenderWindow();
                }, Cozy.Terracotta, 12f);
                undo.tooltip = "Os animais vão embora; a cerca fica.";
                undo.style.marginTop = 12;
                undo.style.alignSelf = Align.FlexStart;
                Add(undo);
                return;
            }

            _windowTitle.text = "Cercado";
            Enclosures.Result found = Enclosures.Find(em, _penCell, out int3 min, out int2 size);
            if (found != Enclosures.Result.Closed)
            {
                Add(Cozy.Text(found switch
                {
                    Enclosures.Result.NotARectangle => "O cercado precisa ser um retângulo (os animais andam no retângulo dentro da cerca).",
                    Enclosures.Result.TooSmall => "Pequeno demais: pelo menos 2 × 2 dentro da cerca.",
                    _ => "A cerca não fecha: falta um pedaço (ou ela é grande demais, mais de 16 × 16).",
                }, 13f, Cozy.InkSoft));
                return;
            }
            Add(Cozy.Text($"{size.x} × {size.y}", 15f, Cozy.Creme, bold: true));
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
                b.tooltip = k == AnimalKind.Hen ? "Uma galinha a cada 4 lugares; põem ovos. O fazendeiro leva grão ao cocho."
                                                : "Uma ovelha a cada 8 lugares; o pastor cuida, dão lã. O fazendeiro leva grão ao cocho.";
                b.style.paddingLeft = b.style.paddingRight = 10;
                b.style.height = 40;
                choices.Add(b);
            }
            Add(choices);
            var yields = Cozy.Text("Galinhas: uma a cada 4 lugares, põem ovos · Ovelhas: uma a cada 8, dão lã", 12f, Cozy.InkSoft);
            yields.style.whiteSpace = WhiteSpace.Normal;
            yields.style.marginTop = 4;
            Add(yields);
        }

        /// <summary>Captures: make the open fenced ground a pen (0 a coop, 1 a pasture).</summary>
        void MakePenForTest(int kind)
        {
            if (Enclosures.Find(Em, _penCell, out int3 min, out int2 size) == Enclosures.Result.Closed)
                MakePen(min, size, kind == 0 ? AnimalKind.Hen : AnimalKind.Sheep);
        }

        void MakePen(int3 min, int2 size, AnimalKind kind)
        {
            EntityManager em = Em;
            bool first = true;
            using (var q = em.CreateEntityQuery(typeof(Pen)))
            using (var pens = q.ToComponentDataArray<Pen>(Unity.Collections.Allocator.Temp))
                foreach (Pen other in pens) if (other.Kind == kind) first = false;
            Entity pen = Pens.Create(em, min, size, kind);
            // The first one of each kind: a neighbour gives two animals to start with.
            if (first)
            {
                Pens.Add(em, pen, kind, 11u);
                Pens.Add(em, pen, kind, 29u);
                ColonyLog.Post(em, kind == AnimalKind.Hen ? "Galinheiro pronto: um vizinho deu duas galinhas para começar." : "Pasto pronto: um vizinho deu duas ovelhas para começar.", MessageKind.Villager, min);
            }
            Sounds.Ui("confirm", 0.45f);
            _pen = pen;
            RenderWindow();
        }
    }
}
