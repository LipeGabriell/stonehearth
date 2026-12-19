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
            bool sick = em.Exists(a.Pen) && em.HasComponent<Pen>(a.Pen) && em.GetComponentData<Pen>(a.Pen).IsSick;
            string named = HerdNames.Of(a.Name);
            ObjectIdentity(named.Length > 0 ? named : AnimalName(a), AnimalPortrait(hen ? "chicken" : "sheep"),
                sick ? "Doente" : !a.Adult ? $"Filhote · cresce em {a.Grow} {(a.Grow == 1 ? "dia" : "dias")}"
                : a.Ate == 1 ? "Pastou hoje" : a.Fed ? "Comeu hoje" : "Sem ração hoje", danger: sick || !a.Fed);
            if (named.Length > 0) Add(Cozy.Txt(AnimalName(a), 13f, Cozy.CremeSuave));
            if (a.Milk) Add(Cozy.Txt("Leite para tirar", 13f, Cozy.Creme));
            if (a.IsOx) OxUseRow(_animal, a);
            if (a.Kind == AnimalKind.Sheep)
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

        /// <summary>Kind, sex and age in a word ("Carneiro", "Bezerro"...).</summary>
        static string AnimalName(in Animal a) => a.Kind switch
        {
            AnimalKind.Hen => !a.Adult ? "Pinto" : a.Female ? "Galinha" : "Galo",
            AnimalKind.Cattle => !a.Adult ? "Bezerro" : a.Female ? "Vaca" : "Boi",
            AnimalKind.Goat => !a.Adult ? "Cabrito" : a.Female ? "Cabra" : "Bode",
            _ => !a.Adult ? "Cordeiro" : a.Female ? "Ovelha" : "Carneiro",
        };

        /// <summary>An ox's use (EXTRA-1 C): the pen or the plough; the cart waits for H2-2.</summary>
        void OxUseRow(Entity ox, in Animal a)
        {
            var row = Cozy.Row(4);
            row.style.marginTop = 6;
            row.style.alignItems = Align.Center;
            var label = Cozy.Text("Uso", 13f, Cozy.Creme, bold: true);
            label.style.width = 40;
            row.Add(label);
            foreach ((string name, OxUse use) in new[] { ("Cercado", OxUse.Pen), ("Arado", OxUse.Plough), ("Carroça", OxUse.Cart) })
            {
                OxUse choice = use;
                Button b = Cozy.Button(name, () =>
                {
                    Ploughing.SetUse(Em, ox, choice);
                    RenderWindow();
                }, a.Use == use ? Cozy.Honey : Cozy.CreamDark, 12f);
                if (use == OxUse.Cart && !HerdRules.CartEnabled)
                {
                    b.SetEnabled(false);
                    b.tooltip = "Falta a carroça com condutor.";
                }
                row.Add(b);
            }
            Add(row);
            if (a.Yoke != Entity.Null && Em.Exists(a.Yoke) && Em.HasComponent<Villager>(a.Yoke))
                Add(Cozy.Txt($"No arado com {Em.GetComponentData<Villager>(a.Yoke).Name}", 13f, Cozy.Creme));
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
                Entity pen = _pen;
                int day = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Day;
                bool sick = p.IsSick;
                HerdCount herd = HerdCount.Of(em, _pen);
                ObjectIdentity(PenName(p.Kind), SheetIcon(hens ? "icons/galinha" : "icons/ovelha"),
                    $"{herd.Load:0.#}/{p.Cap}" + (sick ? " · Doença no cercado" : ""), danger: sick);
                // EXTRA-1: who is in it, whether there is a couple, the pasture in days (lines until the sheet is redrawn).
                Add(Cozy.Txt($"{herd.Males} {(hens ? "galos" : p.Kind == AnimalKind.Cattle ? "bois" : "machos")} · {herd.Females} {(hens ? "galinhas" : p.Kind == AnimalKind.Cattle ? "vacas" : "fêmeas")} · {herd.Young} filhotes"
                    + (herd.Couple ? "" : " · sem casal"), 13f, herd.Couple ? Cozy.Creme : Cozy.Telha));
                float pasture = Pasture.DaysLeft(p, herd.Males + herd.Females);
                string grass = pasture < 0f ? "" : $" · pasto para {pasture:0.#} {(pasture == 1f ? "dia" : "dias")}";
                var feed = Cozy.Txt($"{p.Size.x} × {p.Size.y} · {ItemCatalog.CountName(Item.Grain, p.Feed)} no cocho" + grass, 13f, Cozy.CremeSuave);
                feed.pickingMode = PickingMode.Position;
                feed.style.whiteSpace = WhiteSpace.Normal;
                feed.style.marginTop = 4;
                Add(feed);
                int heads = 0;
                Entity home = Settlements.Of(em, p.Centre);
                using (var pq = em.CreateEntityQuery(typeof(Pen)))
                using (var all = pq.ToEntityArray(Unity.Collections.Allocator.Temp))
                    foreach (Entity other in all)
                        if (Settlements.Of(em, em.GetComponentData<Pen>(other).Centre) == home) heads += Pens.Count(em, other);
                if (heads > HerdRules.MostPerSettlement)
                    Add(Cozy.Txt($"{heads} animais no lugar: o excedente sai até {HerdRules.MostPerSettlement}.", 12f, Cozy.Telha, wrap: true));
                PenControls(pen, p, herd);
                if (sick)
                {
                    string state = p.TreatedDay > 0 ? "Tratado com chá: sara amanhã."
                        : $"Doente há {p.DaysSick(day)} {(p.DaysSick(day) == 1 ? "dia" : "dias")} ({PenCause.Name(p.Cause)}). Sem ovos, lã nem crias; "
                          + $"a partir do {IllnessRules.PenDaysBeforeLosses + 1}º dia sem chá, morre um animal por dia.";
                    Add(Cozy.Txt(state, 12f, Cozy.Telha, wrap: true));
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
            foreach ((string name, AnimalKind kind, string icon) in new[] { ("Pasto de ovelhas", AnimalKind.Sheep, "icons/ovelha"), ("Galinheiro", AnimalKind.Hen, "icons/galinha"), ("Pasto de gado", AnimalKind.Cattle, "icons/ovelha") })
            {
                AnimalKind k = kind;
                // Cattle need a side of four (EXTRA-1 C).
                if (math.any(size < HerdRules.SmallestSide(kind))) continue;
                int cap = math.max(1, size.x * size.y / HerdRules.CellsPerHead(kind));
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
                b.tooltip = k == AnimalKind.Hen ? "Produz ovos." : k == AnimalKind.Cattle ? "Produz leite; o boi puxa o arado." : "Produz lã.";
                b.style.paddingLeft = b.style.paddingRight = 10;
                b.style.height = 40;
                choices.Add(b);
            }
            Add(choices);
        }

        static string PenName(AnimalKind kind) => kind switch
        {
            AnimalKind.Hen => "Galinheiro",
            AnimalKind.Cattle => "Pasto de gado",
            AnimalKind.Goat => "Pasto de cabras",
            _ => "Pasto",
        };

        /// <summary>The pen's own choices (EXTRA-1): males kept by the surplus, the brood in a coop,
        /// moving the herd to the pen next door.</summary>
        void PenControls(Entity pen, Pen p, HerdCount herd)
        {
            var row = Cozy.Row(4);
            row.style.marginTop = 8;
            row.style.alignItems = Align.Center;
            row.style.flexWrap = Wrap.Wrap;
            int keep = HerdCount.KeepMales(p, herd.Females);
            var label = Cozy.Text($"Manter {keep} {(keep == 1 ? "macho" : "machos")}" + (p.KeepMales == 0 ? " (padrão)" : ""), 13f, Cozy.Creme, bold: true);
            label.style.width = 170;
            row.Add(label);
            void Keep(int to)
            {
                Pen q = Em.GetComponentData<Pen>(pen);
                q.KeepMales = (byte)math.clamp(to, 0, 255);
                Em.SetComponentData(pen, q);
                RenderWindow();
            }
            row.Add(Cozy.Button("−", () => Keep(math.max(1, keep - 1)), Cozy.CreamDark, 12f));
            row.Add(Cozy.Button("+", () => Keep(keep + 1), Cozy.CreamDark, 12f));
            if (p.KeepMales != 0) row.Add(Cozy.Button("Padrão", () => Keep(0), Cozy.CreamDark, 12f));
            Add(row);
            if (p.Kind == AnimalKind.Hen)
            {
                Button brood = Cozy.Button(p.Brood ? "Choco: sim" : "Choco: não", () =>
                {
                    Pen q = Em.GetComponentData<Pen>(pen);
                    q.Brood = !q.Brood;
                    Em.SetComponentData(pen, q);
                    RenderWindow();
                }, p.Brood ? Cozy.Honey : Cozy.CreamDark, 12f);
                brood.tooltip = "Metade dos ovos vira pinto.";
                brood.style.marginTop = 6;
                brood.style.alignSelf = Align.FlexStart;
                Add(brood);
                return;
            }
            Rotation.Neighbour(Em, pen, out _, out byte blocked);
            var move = Cozy.Row(6);
            move.style.marginTop = 6;
            move.style.alignItems = Align.Center;
            Button go = Cozy.Button(p.MoveOrder ? "Cancelar mudança" : "Mudar o rebanho", () =>
            {
                Pen q = Em.GetComponentData<Pen>(pen);
                q.MoveOrder = !q.MoveOrder;
                Em.SetComponentData(pen, q);
                RenderWindow();
            }, p.MoveOrder ? Cozy.CreamDark : Cozy.Sage, 12f);
            go.SetEnabled(p.MoveOrder || blocked != Rotation.NoPen);
            move.Add(go);
            byte why = p.MoveOrder && p.MoveBlocked != 0 ? p.MoveBlocked : blocked;
            if (why != Rotation.Free) move.Add(Cozy.Txt(Rotation.Why(why), 12f, p.MoveOrder ? Cozy.Telha : Cozy.CremeSuave));
            Add(move);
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
