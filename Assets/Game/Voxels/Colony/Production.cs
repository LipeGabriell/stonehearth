using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;

namespace Hearth.Village
{
    /// <summary>One recipe: who makes it, where, from what, and how long it takes by hand.</summary>
    public struct RecipeDef
    {
        public string Name;
        public Profession Profession;
        /// <summary>The station it is made at; a machine (the millstone) works faster with power.</summary>
        public PartKind Station;
        public Item In1;
        public int N1;
        public Item In2;
        public int N2;
        public Item Out;
        public int OutCount;
        public float Seconds;
        /// <summary>O nível (TradeLevels) que o artesão precisa: 0 qualquer, 1 Praticante, 2 Experiente.</summary>
        public int MinLevel;
        /// <summary>A recipe of one origin only (1 + ColonySetup.Origin); 0 for every village.</summary>
        public int Origin;
        /// <summary>Forged (Smithing): made at the anvil with a forge near it, the metal heated in
        /// the forge, shaped on the anvil and quenched in the forge's water.</summary>
        public bool Forged;
        /// <summary>H4-1: a tábua de ruína que libera a receita (None: nenhuma).</summary>
        public Knowledge Knowledge;
        /// <summary>H4-2: uma poção, que gasta 1 frasco por dose (e o Experiente tira 1 dose a mais).</summary>
        public bool Alchemy;
        /// <summary>H4-5: a receita que o espírito da floresta ensina (bit em ForestState.Taught; 0: nenhuma).</summary>
        public byte Spirit;
        /// <summary>H4-4: a receita do pântano que só a bruxa ensina (bit em SwampState.Taught; 0: nenhuma).</summary>
        public byte Witch;
        /// <summary>H4-7: só depois da primeira chuva de meteoros (o ferro-do-céu e o que ele abre).</summary>
        public bool Sky;
    }

    public static class Recipes
    {
        /// <summary>Is this part a station some recipe is made at (workbench, oven, millstone…)?</summary>
        public static Entity StationFor(EntityManager em, PartKind kind, int owner)
        {
            using var q = em.CreateEntityQuery(typeof(MechanicalPart));
            using var parts = q.ToEntityArray(Allocator.Temp);
            Entity shared = Entity.Null;
            foreach (var e in parts)
            {
                var part = em.GetComponentData<MechanicalPart>(e);
                if (part.Kind != kind || !MechanicsSystem.IsBuilt(em, e)) continue;
                if (owner > 0 && part.OwnerId == owner) return e;
                if (part.OwnerId == 0) shared = e;
            }
            return shared;
        }

        public static void AssignStation(EntityManager em, Entity station, int id)
        {
            if (!em.HasComponent<MechanicalPart>(station)) return;
            var part = em.GetComponentData<MechanicalPart>(station);
            if (!IsStation(part.Kind)) return;
            using var q = em.CreateEntityQuery(typeof(MechanicalPart));
            using var all = q.ToEntityArray(Allocator.Temp);
            if (id > 0)
                foreach (var e in all)
                {
                    var other = em.GetComponentData<MechanicalPart>(e);
                    if (other.Kind != part.Kind || other.OwnerId != id) continue;
                    other.OwnerId = 0;
                    em.SetComponentData(e, other);
                }
            part.OwnerId = id;
            em.SetComponentData(station, part);
        }

        public static bool IsStation(PartKind kind)
        {
            foreach (RecipeDef r in All)
                if (r.Station == kind) return true;
            return false;
        }

        /// <summary>Every recipe. A recipe's index is its identity (saved orders and tests use it):
        /// new recipes always go at the end, never in between. Costs follow Stonehearth's: logs are
        /// used whole (there are no planks), and most things take one to three of something.</summary>
        public static readonly RecipeDef[] All =
        {
            new RecipeDef { Name = "Machado", Profession = Profession.Carpenter, Station = PartKind.Workbench, In1 = Item.Log, N1 = 1, In2 = Item.Stone, N2 = 1, Out = Item.Axe, OutCount = 1, Seconds = 14f },
            new RecipeDef { Name = "Picareta", Profession = Profession.Carpenter, Station = PartKind.Workbench, In1 = Item.Log, N1 = 1, In2 = Item.Stone, N2 = 2, Out = Item.Pickaxe, OutCount = 1, Seconds = 14f },
            new RecipeDef { Name = "Enxada", Profession = Profession.Carpenter, Station = PartKind.Workbench, In1 = Item.Log, N1 = 2, Out = Item.Hoe, OutCount = 1, Seconds = 14f },
            new RecipeDef { Name = "Serrote", Profession = Profession.Carpenter, Station = PartKind.Workbench, In1 = Item.Log, N1 = 1, In2 = Item.Stone, N2 = 2, Out = Item.Saw, OutCount = 1, Seconds = 14f },
            new RecipeDef { Name = "Concha", Profession = Profession.Mason, Station = PartKind.MasonBench, In1 = Item.Stone, N1 = 1, Out = Item.Ladle, OutCount = 1, Seconds = 10f },
            new RecipeDef { Name = "Cama", Profession = Profession.Carpenter, Station = PartKind.Workbench, In1 = Item.Log, N1 = 2, Out = Item.Bed, OutCount = 1, Seconds = 20f },
            new RecipeDef { Name = "Mesa", Profession = Profession.Carpenter, Station = PartKind.Workbench, In1 = Item.Log, N1 = 1, Out = Item.Table, OutCount = 1, Seconds = 16f },
            new RecipeDef { Name = "Cadeira", Profession = Profession.Carpenter, Station = PartKind.Workbench, In1 = Item.Log, N1 = 1, Out = Item.Chair, OutCount = 1, Seconds = 12f },
            new RecipeDef { Name = "Farinha", Profession = Profession.Cook, Station = PartKind.Millstone, In1 = Item.Grain, N1 = 3, Out = Item.Flour, OutCount = 1, Seconds = 12f },
            // Stonehearth's: a sack of flour is three of grain, a peasant bread two sacks; a loaf is cut
            // into portions (each a meal), as Stonehearth's dishes come in servings.
            new RecipeDef { Name = "Pão", Profession = Profession.Cook, Station = PartKind.Oven, In1 = Item.Flour, N1 = 2, Out = Item.Bread, OutCount = 2, Seconds = 10f },
            new RecipeDef { Name = "Pão de frutinhas", Profession = Profession.Cook, Station = PartKind.Oven, In1 = Item.Flour, N1 = 2, In2 = Item.Berries, N2 = 2, Out = Item.Bread, OutCount = 2, Seconds = 12f },
            new RecipeDef { Name = "Baú", Profession = Profession.Carpenter, Station = PartKind.Workbench, In1 = Item.Log, N1 = 2, Out = Item.Chest, OutCount = 1, Seconds = 18f },
            new RecipeDef { Name = "Caixote", Profession = Profession.Carpenter, Station = PartKind.Workbench, In1 = Item.Log, N1 = 1, Out = Item.Crate, OutCount = 1, Seconds = 10f },
            new RecipeDef { Name = "Carrinho de mão", Profession = Profession.Carpenter, Station = PartKind.Workbench, In1 = Item.Log, N1 = 1, In2 = Item.Stone, N2 = 1, Out = Item.Wheelbarrow, OutCount = 1, Seconds = 16f },
            new RecipeDef { Name = "Ensopado", Profession = Profession.Cook, Station = PartKind.Oven, In1 = Item.Grain, N1 = 2, In2 = Item.Apple, N2 = 1, Out = Item.Stew, OutCount = 2, Seconds = 14f },
            new RecipeDef { Name = "Torta de maçã", Profession = Profession.Cook, Station = PartKind.Oven, In1 = Item.Flour, N1 = 1, In2 = Item.Apple, N2 = 2, Out = Item.ApplePie, OutCount = 2, Seconds = 14f },
            // The smith's hammer from the mason, the mason's chisel from the carpenter (as in Stonehearth).
            new RecipeDef { Name = "Martelo", Profession = Profession.Mason, Station = PartKind.MasonBench, In1 = Item.Stone, N1 = 1, Out = Item.Hammer, OutCount = 1, Seconds = 10f },
            new RecipeDef { Name = "Cinzel", Profession = Profession.Carpenter, Station = PartKind.Workbench, In1 = Item.Log, N1 = 1, In2 = Item.Stone, N2 = 1, Out = Item.Chisel, OutCount = 1, Seconds = 8f },
            new RecipeDef { Name = "Barra de ferro", Profession = Profession.Smith, Station = PartKind.Smelter, In1 = Item.IronOre, N1 = 2, In2 = Item.Log, N2 = 1, Out = Item.IronBar, OutCount = 1, Seconds = 12f },
            new RecipeDef { Name = "Barra de cobre", Profession = Profession.Smith, Station = PartKind.Smelter, In1 = Item.CopperOre, N1 = 2, In2 = Item.Log, N2 = 1, Out = Item.CopperBar, OutCount = 1, Seconds = 12f },
            new RecipeDef { Name = "Picareta de ferro", Profession = Profession.Smith, Station = PartKind.Anvil, In1 = Item.IronBar, N1 = 2, In2 = Item.Log, N2 = 1, Out = Item.IronPickaxe, OutCount = 1, Seconds = 16f, MinLevel = 1, Forged = true },
            new RecipeDef { Name = "Machado de ferro", Profession = Profession.Smith, Station = PartKind.Anvil, In1 = Item.IronBar, N1 = 2, In2 = Item.Log, N2 = 1, Out = Item.IronAxe, OutCount = 1, Seconds = 16f, MinLevel = 1, Forged = true },
            new RecipeDef { Name = "Espada de ferro", Profession = Profession.Smith, Station = PartKind.Anvil, In1 = Item.IronBar, N1 = 3, In2 = Item.Log, N2 = 1, Out = Item.Sword, OutCount = 1, Seconds = 20f, MinLevel = 2, Forged = true },
            new RecipeDef { Name = "Tijolos de pedra", Profession = Profession.Mason, Station = PartKind.MasonBench, In1 = Item.Stone, N1 = 2, Out = Item.StoneBrick, OutCount = 3, Seconds = 10f },
            // The origins' own recipes.
            new RecipeDef { Name = "Ensopado do vale", Profession = Profession.Cook, Station = PartKind.Oven, In1 = Item.Grain, N1 = 1, In2 = Item.Berries, N2 = 2, Out = Item.Stew, OutCount = 2, Seconds = 10f, Origin = 1 + (int)ColonySetup.Origin.Valley },
            new RecipeDef { Name = "Picareta de pedra", Profession = Profession.Carpenter, Station = PartKind.Workbench, In1 = Item.Stone, N1 = 3, Out = Item.Pickaxe, OutCount = 1, Seconds = 10f, Origin = 1 + (int)ColonySetup.Origin.Mountain },
            new RecipeDef { Name = "Caixotes da costa", Profession = Profession.Carpenter, Station = PartKind.Workbench, In1 = Item.Log, N1 = 1, Out = Item.Crate, OutCount = 2, Seconds = 12f, Origin = 1 + (int)ColonySetup.Origin.Coast },
            new RecipeDef { Name = "Liga de bronze", Profession = Profession.Smith, Station = PartKind.Smelter, In1 = Item.CopperOre, N1 = 1, In2 = Item.TinOre, N2 = 1, Out = Item.BronzeBar, OutCount = 1, Seconds = 12f },
            new RecipeDef { Name = "Lanterna", Profession = Profession.Carpenter, Station = PartKind.Workbench, In1 = Item.Log, N1 = 1, In2 = Item.Coal, N2 = 1, Out = Item.Lantern, OutCount = 1, Seconds = 8f },
            new RecipeDef { Name = "Sopa de legumes", Profession = Profession.Cook, Station = PartKind.Oven, In1 = Item.Carrot, N1 = 2, In2 = Item.Turnip, N2 = 1, Out = Item.Stew, OutCount = 2, Seconds = 10f },
            new RecipeDef { Name = "Torta de abóbora", Profession = Profession.Cook, Station = PartKind.Oven, In1 = Item.Pumpkin, N1 = 1, In2 = Item.Flour, N2 = 1, Out = Item.ApplePie, OutCount = 2, Seconds = 12f },
            new RecipeDef { Name = "Vara de pescar", Profession = Profession.Carpenter, Station = PartKind.Workbench, In1 = Item.Log, N1 = 1, Out = Item.FishingRod, OutCount = 1, Seconds = 8f },
            new RecipeDef { Name = "Peixe assado", Profession = Profession.Cook, Station = PartKind.Oven, In1 = Item.Fish, N1 = 2, Out = Item.RoastFish, OutCount = 2, Seconds = 8f },
            new RecipeDef { Name = "Velas", Profession = Profession.Carpenter, Station = PartKind.Workbench, In1 = Item.Wax, N1 = 1, Out = Item.Candle, OutCount = 2, Seconds = 6f },
            new RecipeDef { Name = "Chá de ervas", Profession = Profession.Cook, Station = PartKind.Oven, In1 = Item.Herbs, N1 = 2, Out = Item.HerbalTea, OutCount = 2, Seconds = 6f },
            new RecipeDef { Name = "Pão com ovo", Profession = Profession.Cook, Station = PartKind.Oven, In1 = Item.Flour, N1 = 2, In2 = Item.Egg, N2 = 1, Out = Item.Bread, OutCount = 2, Seconds = 10f },
            new RecipeDef { Name = "Cajado de pastor", Profession = Profession.Carpenter, Station = PartKind.Workbench, In1 = Item.Log, N1 = 2, In2 = Item.Leather, N2 = 1, Out = Item.Crook, OutCount = 1, Seconds = 8f },
            new RecipeDef { Name = "Faca e laços do caçador", Profession = Profession.Mason, Station = PartKind.MasonBench, In1 = Item.Stone, N1 = 2, In2 = Item.Log, N2 = 1, Out = Item.Snare, OutCount = 1, Seconds = 8f },
            new RecipeDef { Name = "Arco", Profession = Profession.Carpenter, Station = PartKind.Workbench, In1 = Item.Log, N1 = 2, In2 = Item.Leather, N2 = 1, Out = Item.Bow, OutCount = 1, Seconds = 10f },
            new RecipeDef { Name = "Escudo", Profession = Profession.Smith, Station = PartKind.Anvil, In1 = Item.IronBar, N1 = 1, In2 = Item.Log, N2 = 1, Out = Item.Shield, OutCount = 1, Seconds = 14f, Forged = true },
            new RecipeDef { Name = "Ataduras", Profession = Profession.Cook, Station = PartKind.Oven, In1 = Item.Flax, N1 = 1, In2 = Item.Herbs, N2 = 1, Out = Item.Bandage, OutCount = 3, Seconds = 6f },
            new RecipeDef { Name = "Elmo de ferro", Profession = Profession.Smith, Station = PartKind.Anvil, In1 = Item.IronBar, N1 = 2, Out = Item.Helmet, OutCount = 1, Seconds = 16f, MinLevel = 1, Forged = true },
            new RecipeDef { Name = "Colete acolchoado", Profession = Profession.Carpenter, Station = PartKind.Workbench, In1 = Item.Wool, N1 = 3, Out = Item.Vest, OutCount = 1, Seconds = 10f },
            new RecipeDef { Name = "Bússola", Profession = Profession.Carpenter, Station = PartKind.Workbench, In1 = Item.CopperBar, N1 = 1, In2 = Item.Log, N2 = 1, Out = Item.Compass, OutCount = 1, Seconds = 10f },
            new RecipeDef { Name = "Fuso", Profession = Profession.Carpenter, Station = PartKind.Workbench, In1 = Item.Log, N1 = 1, In2 = Item.Flax, N2 = 1, Out = Item.Spindle, OutCount = 1, Seconds = 8f },
            new RecipeDef { Name = "Tijolos de barro", Profession = Profession.Mason, Station = PartKind.Kiln, In1 = Item.Clay, N1 = 2, Out = Item.ClayBrick, OutCount = 4, Seconds = 10f, MinLevel = 1 },
            new RecipeDef { Name = "Pote de barro", Profession = Profession.Mason, Station = PartKind.Kiln, In1 = Item.Clay, N1 = 2, Out = Item.Pot, OutCount = 1, Seconds = 10f, MinLevel = 1 },
            new RecipeDef { Name = "Vaso pintado", Profession = Profession.Mason, Station = PartKind.Kiln, In1 = Item.Clay, N1 = 3, In2 = Item.Dye, N2 = 1, Out = Item.Vase, OutCount = 1, Seconds = 14f, MinLevel = 1 },
            new RecipeDef { Name = "Tecido de linho", Profession = Profession.Weaver, Station = PartKind.Loom, In1 = Item.Flax, N1 = 2, Out = Item.Cloth, OutCount = 1, Seconds = 10f },
            new RecipeDef { Name = "Tecido de lã", Profession = Profession.Weaver, Station = PartKind.Loom, In1 = Item.Wool, N1 = 2, Out = Item.Cloth, OutCount = 2, Seconds = 10f },
            new RecipeDef { Name = "Fumigador", Profession = Profession.Carpenter, Station = PartKind.Workbench, In1 = Item.Log, N1 = 1, In2 = Item.CopperBar, N2 = 1, Out = Item.Smoker, OutCount = 1, Seconds = 8f },
            new RecipeDef { Name = "Ataduras de tecido", Profession = Profession.Weaver, Station = PartKind.Loom, In1 = Item.Cloth, N1 = 1, In2 = Item.Herbs, N2 = 1, Out = Item.Bandage, OutCount = 4, Seconds = 6f },
            new RecipeDef { Name = "Corrente de ferro", Profession = Profession.Smith, Station = PartKind.Anvil, In1 = Item.IronBar, N1 = 2, Out = Item.Chain, OutCount = 1, Seconds = 12f, Forged = true },
            new RecipeDef { Name = "Alaúde", Profession = Profession.Carpenter, Station = PartKind.Workbench, In1 = Item.Log, N1 = 2, In2 = Item.Flax, N2 = 1, Out = Item.Lute, OutCount = 1, Seconds = 10f },
            new RecipeDef { Name = "Funda", Profession = Profession.Weaver, Station = PartKind.Loom, In1 = Item.Flax, N1 = 2, Out = Item.Sling, OutCount = 1, Seconds = 8f },
            new RecipeDef { Name = "Faca de curtidor", Profession = Profession.Carpenter, Station = PartKind.Workbench, In1 = Item.Log, N1 = 1, In2 = Item.Stone, N2 = 1, Out = Item.TanningKnife, OutCount = 1, Seconds = 8f },
            new RecipeDef { Name = "Curtir couro", Profession = Profession.Tanner, Station = PartKind.Workbench, In1 = Item.Hide, N1 = 2, Out = Item.Leather, OutCount = 1, Seconds = 10f },
            new RecipeDef { Name = "Besta", Profession = Profession.Carpenter, Station = PartKind.Workbench, In1 = Item.Log, N1 = 2, In2 = Item.IronBar, N2 = 1, Out = Item.Crossbow, OutCount = 1, Seconds = 12f },
            new RecipeDef { Name = "Esquadro de engenheiro", Profession = Profession.Carpenter, Station = PartKind.Workbench, In1 = Item.Log, N1 = 1, In2 = Item.IronBar, N2 = 1, Out = Item.EngineerSquare, OutCount = 1, Seconds = 10f },
            new RecipeDef { Name = "Cofre", Profession = Profession.Carpenter, Station = PartKind.Workbench, In1 = Item.Log, N1 = 1, In2 = Item.Stone, N2 = 2, Out = Item.Strongbox, OutCount = 1, Seconds = 14f },
            new RecipeDef { Name = "Barraca de venda", Profession = Profession.Carpenter, Station = PartKind.Workbench, In1 = Item.Log, N1 = 2, Out = Item.MarketStall, OutCount = 1, Seconds = 14f },
            new RecipeDef { Name = "Boneco de treino", Profession = Profession.Carpenter, Station = PartKind.Workbench, In1 = Item.Log, N1 = 2, In2 = Item.Grain, N2 = 2, Out = Item.TrainingDummy, OutCount = 1, Seconds = 14f },
            new RecipeDef { Name = "Bancada de aprendiz", Profession = Profession.Carpenter, Station = PartKind.Workbench, In1 = Item.Log, N1 = 1, Out = Item.ApprenticeBench, OutCount = 1, Seconds = 14f },
            new RecipeDef { Name = "Poste de luz", Profession = Profession.Carpenter, Station = PartKind.Workbench, In1 = Item.Log, N1 = 1, In2 = Item.Coal, N2 = 1, Out = Item.LampPost, OutCount = 1, Seconds = 14f },
            new RecipeDef { Name = "Tear", Profession = Profession.Carpenter, Station = PartKind.Workbench, In1 = Item.Log, N1 = 2, Out = Item.Loom, OutCount = 1, Seconds = 14f },
            new RecipeDef { Name = "Bancada do artesão de pedra", Profession = Profession.Mason, Station = PartKind.MasonBench, In1 = Item.Stone, N1 = 1, Out = Item.MasonBench, OutCount = 1, Seconds = 14f },
            new RecipeDef { Name = "Tapete", Profession = Profession.Weaver, Station = PartKind.Loom, In1 = Item.Grain, N1 = 3, Out = Item.Rug, OutCount = 1, Seconds = 14f },
            new RecipeDef { Name = "Vaso de flores", Profession = Profession.Mason, Station = PartKind.MasonBench, In1 = Item.Stone, N1 = 2, In2 = Item.Berries, N2 = 1, Out = Item.FlowerPot, OutCount = 1, Seconds = 14f },
            new RecipeDef { Name = "Lamparina", Profession = Profession.Carpenter, Station = PartKind.Workbench, In1 = Item.Log, N1 = 1, In2 = Item.Coal, N2 = 1, Out = Item.Lamp, OutCount = 1, Seconds = 14f },
            new RecipeDef { Name = "Estandarte de tecido", Profession = Profession.Weaver, Station = PartKind.Loom, In1 = Item.Cloth, N1 = 2, In2 = Item.Log, N2 = 1, Out = Item.ClothBanner, OutCount = 1, Seconds = 14f },
            new RecipeDef { Name = "Forno", Profession = Profession.Mason, Station = PartKind.MasonBench, In1 = Item.Stone, N1 = 5, In2 = Item.Log, N2 = 1, Out = Item.Oven, OutCount = 1, Seconds = 14f },
            new RecipeDef { Name = "Moinho", Profession = Profession.Mason, Station = PartKind.MasonBench, In1 = Item.Stone, N1 = 6, Out = Item.Millstone, OutCount = 1, Seconds = 14f },
            new RecipeDef { Name = "Forja", Profession = Profession.Mason, Station = PartKind.MasonBench, In1 = Item.Stone, N1 = 6, In2 = Item.Coal, N2 = 2, Out = Item.Forge, OutCount = 1, Seconds = 14f },
            new RecipeDef { Name = "Bigorna", Profession = Profession.Mason, Station = PartKind.MasonBench, In1 = Item.Stone, N1 = 3, In2 = Item.IronOre, N2 = 3, Out = Item.Anvil, OutCount = 1, Seconds = 14f },
            new RecipeDef { Name = "Forno de oleiro", Profession = Profession.Mason, Station = PartKind.MasonBench, In1 = Item.Clay, N1 = 6, In2 = Item.Stone, N2 = 2, Out = Item.Kiln, OutCount = 1, Seconds = 14f },
            new RecipeDef { Name = "Fornalha de fundição", Profession = Profession.Mason, Station = PartKind.MasonBench, In1 = Item.Stone, N1 = 10, In2 = Item.Clay, N2 = 4, Out = Item.Smelter, OutCount = 1, Seconds = 14f },
            new RecipeDef { Name = "Espada de madeira", Profession = Profession.Carpenter, Station = PartKind.Workbench, In1 = Item.Log, N1 = 1, Out = Item.WoodenSword, OutCount = 1, Seconds = 8f },
            // EXTRA-1: cheese keeps the milk; the plough is for an ox.
            new RecipeDef { Name = "Queijo", Profession = Profession.Cook, Station = PartKind.Oven, In1 = Item.Milk, N1 = HerdRules.CheeseMilk, Out = Item.Cheese, OutCount = 1, Seconds = 10f },
            new RecipeDef { Name = "Arado", Profession = Profession.Carpenter, Station = PartKind.Workbench, In1 = Item.Log, N1 = 3, In2 = Item.IronBar, N2 = 1, Out = Item.Plough, OutCount = 1, Seconds = 14f },
            // H4-1: a prata e o ouro fundidos como o ferro; o que as tábuas das ruínas liberam; o pedestal.
            new RecipeDef { Name = "Barra de prata", Profession = Profession.Smith, Station = PartKind.Smelter, In1 = Item.SilverOre, N1 = 2, In2 = Item.Log, N2 = 1, Out = Item.SilverBar, OutCount = 1, Seconds = 12f },
            new RecipeDef { Name = "Barra de ouro", Profession = Profession.Smith, Station = PartKind.Smelter, In1 = Item.GoldOre, N1 = 2, In2 = Item.Log, N2 = 1, Out = Item.GoldBar, OutCount = 1, Seconds = 12f },
            new RecipeDef { Name = "Pedestal", Profession = Profession.Mason, Station = PartKind.MasonBench, In1 = Item.StoneBrick, N1 = 4, Out = Item.Pedestal, OutCount = 1, Seconds = 14f },
            new RecipeDef { Name = "Lampião de cristal", Profession = Profession.Mason, Station = PartKind.MasonBench, In1 = Item.Crystal, N1 = 1, In2 = Item.Stone, N2 = 2, Out = Item.CrystalLamp, OutCount = 1, Seconds = 14f, Knowledge = Knowledge.Lamp },
            new RecipeDef { Name = "Lente de cristal", Profession = Profession.Engineer, Station = PartKind.Workbench, In1 = Item.Crystal, N1 = 2, In2 = Item.IronBar, N2 = 1, Out = Item.CrystalLens, OutCount = 1, Seconds = 16f, Knowledge = Knowledge.Lens },
            new RecipeDef { Name = "Sino de prata", Profession = Profession.Smith, Station = PartKind.Anvil, In1 = Item.SilverBar, N1 = 4, In2 = Item.Log, N2 = 2, Out = Item.SilverBell, OutCount = 1, Seconds = 20f, Forged = true, Knowledge = Knowledge.Bell },
            new RecipeDef { Name = "Joia de ouro", Profession = Profession.Smith, Station = PartKind.Anvil, In1 = Item.GoldBar, N1 = 2, Out = Item.Jewel, OutCount = 1, Seconds = 16f, Forged = true, Knowledge = Knowledge.Crown },
            // H2-2: a carroça é do Engenheiro (H2-6); o arreio, do Curtidor.
            new RecipeDef { Name = "Carroça", Profession = Profession.Engineer, Station = PartKind.Workbench, In1 = Item.Log, N1 = CartRules.CartLogs, In2 = Item.IronBar, N2 = CartRules.CartIron, Out = Item.Cart, OutCount = 1, Seconds = CartRules.CartCraftSeconds },
            new RecipeDef { Name = "Arreio", Profession = Profession.Tanner, Station = PartKind.Workbench, In1 = Item.Leather, N1 = CartRules.HarnessLeather, Out = Item.Harness, OutCount = 1, Seconds = CartRules.HarnessCraftSeconds },
            // H4-2: a alquimia (tudo pede a tábua do alambique).
            new RecipeDef { Name = "Almofariz", Profession = Profession.Mason, Station = PartKind.MasonBench, In1 = Item.Stone, N1 = 2, Out = Item.Mortar, OutCount = 1, Seconds = 10f, Knowledge = Knowledge.Alembic },
            new RecipeDef { Name = "Frascos", Profession = Profession.Mason, Station = PartKind.Kiln, In1 = Item.Clay, N1 = 1, Out = Item.Flask, OutCount = 2, Seconds = 8f, MinLevel = 1, Knowledge = Knowledge.Alembic },
            new RecipeDef { Name = "Bancada de alquimia", Profession = Profession.Carpenter, Station = PartKind.Workbench, In1 = Item.Log, N1 = 3, In2 = Item.Crystal, N2 = 1, Out = Item.AlchemyBench, OutCount = 1, Seconds = 16f, Knowledge = Knowledge.Alembic },
            new RecipeDef { Name = "Poção de cura", Profession = Profession.Alchemist, Station = PartKind.AlchemyBench, In1 = Item.Herbs, N1 = 2, In2 = Item.Mushroom, N2 = 1, Out = Item.HealingPotion, OutCount = 2, Seconds = 12f, Knowledge = Knowledge.Alembic, Alchemy = true },
            new RecipeDef { Name = "Tônico de febre", Profession = Profession.Alchemist, Station = PartKind.AlchemyBench, In1 = Item.Herbs, N1 = 2, In2 = Item.BlindFish, N2 = 1, Out = Item.FeverTonic, OutCount = 2, Seconds = 12f, Knowledge = Knowledge.Alembic, Alchemy = true },
            new RecipeDef { Name = "Elixir de visão", Profession = Profession.Alchemist, Station = PartKind.AlchemyBench, In1 = Item.GlowMushroom, N1 = 2, Out = Item.SightElixir, OutCount = 2, Seconds = 14f, Knowledge = Knowledge.Alembic, Alchemy = true },
            new RecipeDef { Name = "Óleo de rastejante", Profession = Profession.Alchemist, Station = PartKind.AlchemyBench, In1 = Item.CrawlerGland, N1 = 1, In2 = Item.Wax, N2 = 1, Out = Item.CrawlerOil, OutCount = 3, Seconds = 14f, Knowledge = Knowledge.Alembic, Alchemy = true },
            new RecipeDef { Name = "Tônico de vigor", Profession = Profession.Alchemist, Station = PartKind.AlchemyBench, In1 = Item.Herbs, N1 = 2, In2 = Item.Honey, N2 = 1, Out = Item.VigorTonic, OutCount = 2, Seconds = 12f, Knowledge = Knowledge.Alembic, Alchemy = true },
            new RecipeDef { Name = "Pele de pedra", Profession = Profession.Alchemist, Station = PartKind.AlchemyBench, In1 = Item.StoneHeart, N1 = 1, In2 = Item.Crystal, N2 = 1, Out = Item.StoneskinPotion, OutCount = 4, Seconds = 20f, Knowledge = Knowledge.Alembic, Alchemy = true },
            new RecipeDef { Name = "Adubo alquímico", Profession = Profession.Alchemist, Station = PartKind.AlchemyBench, In1 = Item.Mushroom, N1 = 2, In2 = Item.BlindFish, N2 = 1, Out = Item.Fertilizer, OutCount = 3, Seconds = 12f, Knowledge = Knowledge.Alembic, Alchemy = true },
            // H2-6: as armas da milícia e o suporte onde ficam (a funda continua do tecelão).
            new RecipeDef { Name = "Lança de milícia", Profession = Profession.Carpenter, Station = PartKind.Workbench, In1 = Item.Log, N1 = MilitiaRules.SpearLogs, Out = Item.MilitiaSpear, OutCount = 1, Seconds = MilitiaRules.SpearSeconds },
            new RecipeDef { Name = "Suporte de armas", Profession = Profession.Carpenter, Station = PartKind.Workbench, In1 = Item.Log, N1 = MilitiaRules.RackLogs, Out = Item.WeaponRack, OutCount = 1, Seconds = MilitiaRules.RackSeconds },
            new RecipeDef { Name = "Mesa do prefeito", Profession = Profession.Carpenter, Station = PartKind.Workbench, In1 = Item.Log, N1 = CityRules.DeskLogs, In2 = Item.Cloth, N2 = CityRules.DeskCloth, Out = Item.MayorDesk, OutCount = 1, Seconds = CityRules.DeskSeconds },
            // H4-3: o que o frio pede e o que a montanha dá.
            new RecipeDef { Name = "Casaco de pele", Profession = Profession.Tanner, Station = PartKind.Workbench, In1 = Item.ThickPelt, N1 = FrostRules.CoatPelts, In2 = Item.Wool, N2 = FrostRules.CoatWool, Out = Item.FurCoat, OutCount = 1, Seconds = 14f },
            new RecipeDef { Name = "Tenda", Profession = Profession.Weaver, Station = PartKind.Loom, In1 = Item.Cloth, N1 = FrostRules.TentCloth, In2 = Item.Log, N2 = FrostRules.TentLogs, Out = Item.Tent, OutCount = 1, Seconds = 14f },
            new RecipeDef { Name = "Caixa de gelo", Profession = Profession.Carpenter, Station = PartKind.Workbench, In1 = Item.Log, N1 = ColdStoreRules.IceBoxLogs, Out = Item.IceBox, OutCount = 1, Seconds = 12f },
            new RecipeDef { Name = "Câmara fria", Profession = Profession.Mason, Station = PartKind.MasonBench, In1 = Item.StoneBrick, N1 = ColdStoreRules.ChamberBricks, In2 = Item.GlacialCrystal, N2 = ColdStoreRules.ChamberCrystals, Out = Item.ColdChamber, OutCount = 1, Seconds = 20f },
            new RecipeDef { Name = "Elixir de calor", Profession = Profession.Alchemist, Station = PartKind.AlchemyBench, In1 = Item.Snowflower, N1 = 2, In2 = Item.Honey, N2 = 1, Out = Item.WarmthElixir, OutCount = 2, Seconds = 12f, Knowledge = Knowledge.Alembic, Alchemy = true },
            new RecipeDef { Name = "Tapete de pele", Profession = Profession.Tanner, Station = PartKind.Workbench, In1 = Item.GiantBearPelt, N1 = 1, Out = Item.FurRug, OutCount = 1, Seconds = 12f },
            // H4-6: o vulcão, o dragão e o Mago de Fogo.
            new RecipeDef { Name = "Traje de salamandra", Profession = Profession.Tanner, Station = PartKind.Workbench, In1 = Item.SalamanderHide, N1 = VolcanoRecipes.SuitHides, Out = Item.SalamanderSuit, OutCount = 1, Seconds = 16f },
            new RecipeDef { Name = "Flechas de obsidiana", Profession = Profession.Carpenter, Station = PartKind.Workbench, In1 = Item.Obsidian, N1 = 1, In2 = Item.Log, N2 = 1, Out = Item.ObsidianArrow, OutCount = VolcanoRecipes.Arrows, Seconds = 12f },
            new RecipeDef { Name = "Barra de aço negro", Profession = Profession.Smith, Station = PartKind.Smelter, In1 = Item.BlackIronOre, N1 = 2, In2 = Item.Coal, N2 = 1, Out = Item.BlackSteelBar, OutCount = 1, Seconds = 16f },
            new RecipeDef { Name = "Pote incendiário", Profession = Profession.Engineer, Station = PartKind.Workbench, In1 = Item.Sulfur, N1 = 1, In2 = Item.Wax, N2 = 1, Out = Item.FirePot, OutCount = VolcanoRecipes.Pots, Seconds = 12f },
            new RecipeDef { Name = "Armadura de escamas", Profession = Profession.Smith, Station = PartKind.Anvil, In1 = Item.DragonScale, N1 = DragonRules.ArmorScales, In2 = Item.BlackSteelBar, N2 = DragonRules.ArmorBars, Out = Item.ScaleArmor, OutCount = 1, Seconds = 30f, MinLevel = 2, Forged = true },
            new RecipeDef { Name = "Poste de oferenda", Profession = Profession.Carpenter, Station = PartKind.Workbench, In1 = Item.Log, N1 = VolcanoRecipes.PostLogs, Out = Item.OfferingPost, OutCount = 1, Seconds = 12f },
            new RecipeDef { Name = "Picareta de aço negro", Profession = Profession.Smith, Station = PartKind.Anvil, In1 = Item.BlackSteelBar, N1 = 2, In2 = Item.Log, N2 = 1, Out = Item.BlackPickaxe, OutCount = 1, Seconds = 20f, MinLevel = 2, Forged = true },
            new RecipeDef { Name = "Machado de aço negro", Profession = Profession.Smith, Station = PartKind.Anvil, In1 = Item.BlackSteelBar, N1 = 2, In2 = Item.Log, N2 = 1, Out = Item.BlackAxe, OutCount = 1, Seconds = 20f, MinLevel = 2, Forged = true },
            new RecipeDef { Name = "Espada de aço negro", Profession = Profession.Smith, Station = PartKind.Anvil, In1 = Item.BlackSteelBar, N1 = 3, In2 = Item.Log, N2 = 1, Out = Item.BlackSword, OutCount = 1, Seconds = 24f, MinLevel = 2, Forged = true },
            new RecipeDef { Name = "Catalisador", Profession = Profession.Alchemist, Station = PartKind.AlchemyBench, In1 = Item.IgneousCore, N1 = MageRules.CatalystCores, In2 = Item.IgneousCrystal, N2 = MageRules.CatalystCrystals, Out = Item.Catalyst, OutCount = 1, Seconds = 30f, Knowledge = Knowledge.Alembic },
            new RecipeDef { Name = "Altar ígneo", Profession = Profession.Mason, Station = PartKind.MasonBench, In1 = Item.Obsidian, N1 = MageRules.AltarObsidian, In2 = Item.Catalyst, N2 = MageRules.AltarCatalyst, Out = Item.IgneousAltar, OutCount = 1, Seconds = 40f },
            // H4-5: as duas receitas que o espírito ensina, o arco longo e a pedra de pé do bosque do druida.
            new RecipeDef { Name = "Chá da lua", Profession = Profession.Alchemist, Station = PartKind.AlchemyBench, In1 = Item.Moonflower, N1 = 2, In2 = Item.Honey, N2 = 1, Out = Item.MoonTea, OutCount = 2, Seconds = 12f, Knowledge = Knowledge.Alembic, Alchemy = true, Spirit = 1 },
            new RecipeDef { Name = "Bálsamo de seiva", Profession = Profession.Alchemist, Station = PartKind.AlchemyBench, In1 = Item.Sap, N1 = 2, In2 = Item.Herbs, N2 = 1, Out = Item.SapBalm, OutCount = 2, Seconds = 14f, Knowledge = Knowledge.Alembic, Alchemy = true, Spirit = 2 },
            new RecipeDef { Name = "Arco longo", Profession = Profession.Carpenter, Station = PartKind.Workbench, In1 = Item.AncientLog, N1 = 3, In2 = Item.Flax, N2 = 1, Out = Item.Longbow, OutCount = 1, Seconds = 18f },
            new RecipeDef { Name = "Pedra de pé", Profession = Profession.Mason, Station = PartKind.MasonBench, In1 = Item.Stone, N1 = 6, Out = Item.StandingStone, OutCount = 1, Seconds = 16f },
            // H4-4: o pântano. As quatro poções só depois de pagas à bruxa; a turfa no lugar do carvão (2 por 1).
            new RecipeDef { Name = "Máscara de ervas", Profession = Profession.Weaver, Station = PartKind.Loom, In1 = Item.Cloth, N1 = SwampRules.MaskCloth, In2 = Item.Herbs, N2 = SwampRules.MaskHerbs, Out = Item.HerbMask, OutCount = 1, Seconds = 10f },
            new RecipeDef { Name = "Colete de escamas", Profession = Profession.Tanner, Station = PartKind.Workbench, In1 = Item.ScaledHide, N1 = SwampRules.ScaleVestHides, Out = Item.ScaleVest, OutCount = 1, Seconds = 14f },
            new RecipeDef { Name = "Marco de contenção", Profession = Profession.Mason, Station = PartKind.MasonBench, In1 = Item.StoneBrick, N1 = SwampRules.MarkerBricks, In2 = Item.Crystal, N2 = SwampRules.MarkerCrystals, Out = Item.ContainmentMarker, OutCount = 1, Seconds = 16f },
            new RecipeDef { Name = "Tecido de seda", Profession = Profession.Weaver, Station = PartKind.Loom, In1 = Item.Silk, N1 = 2, Out = Item.Cloth, OutCount = 1, Seconds = 10f },
            new RecipeDef { Name = "Antídoto", Profession = Profession.Alchemist, Station = PartKind.AlchemyBench, In1 = Item.SwampFlower, N1 = 1, In2 = Item.Herbs, N2 = 2, Out = Item.Antidote, OutCount = 2, Seconds = 12f, Knowledge = Knowledge.Alembic, Alchemy = true, Witch = Swamps.AntidoteBit },
            new RecipeDef { Name = "Incenso repelente", Profession = Profession.Alchemist, Station = PartKind.AlchemyBench, In1 = Item.Resin, N1 = 1, In2 = Item.Herbs, N2 = 1, Out = Item.RepellentIncense, OutCount = 2, Seconds = 10f, Knowledge = Knowledge.Alembic, Alchemy = true, Witch = Swamps.IncenseBit },
            new RecipeDef { Name = "Veneno de lâmina", Profession = Profession.Alchemist, Station = PartKind.AlchemyBench, In1 = Item.ToxicFungus, N1 = 1, In2 = Item.Resin, N2 = 1, Out = Item.BladePoison, OutCount = 3, Seconds = 12f, Knowledge = Knowledge.Alembic, Alchemy = true, Witch = Swamps.PoisonBit },
            new RecipeDef { Name = "Tônico de sangue", Profession = Profession.Alchemist, Station = PartKind.AlchemyBench, In1 = Item.Essence, N1 = 1, In2 = Item.WitchWeed, N2 = 1, Out = Item.BloodTonic, OutCount = 2, Seconds = 14f, Knowledge = Knowledge.Alembic, Alchemy = true, Witch = Swamps.TonicBit },
            new RecipeDef { Name = "Lanterna (turfa)", Profession = Profession.Carpenter, Station = PartKind.Workbench, In1 = Item.Log, N1 = 1, In2 = Item.Peat, N2 = SwampRules.PeatPerCoal, Out = Item.Lantern, OutCount = 1, Seconds = 8f },
            new RecipeDef { Name = "Barra de aço negro (turfa)", Profession = Profession.Smith, Station = PartKind.Smelter, In1 = Item.BlackIronOre, N1 = 2, In2 = Item.Peat, N2 = SwampRules.PeatPerCoal, Out = Item.BlackSteelBar, OutCount = 1, Seconds = 16f },
            // H4-7: o ferro-do-céu dos meteoros (só depois da primeira chuva), e o estilhaço no lugar do núcleo ígneo.
            new RecipeDef { Name = "Barra de ferro-do-céu", Profession = Profession.Smith, Station = PartKind.Smelter, In1 = Item.SkyIronOre, N1 = WorldEventRules.BarOre, In2 = Item.Coal, N2 = WorldEventRules.BarCoal, Out = Item.SkyIronBar, OutCount = 1, Seconds = 16f, Sky = true },
            new RecipeDef { Name = "Lâmina estelar", Profession = Profession.Smith, Station = PartKind.Anvil, In1 = Item.SkyIronBar, N1 = WorldEventRules.BladeBars, Out = Item.StarBlade, OutCount = 1, Seconds = 24f, Forged = true, Sky = true },
            new RecipeDef { Name = "Astrolábio", Profession = Profession.Engineer, Station = PartKind.Workbench, In1 = Item.SkyIronBar, N1 = WorldEventRules.AstrolabeBars, In2 = Item.StoneBrick, N2 = WorldEventRules.AstrolabeBricks, Out = Item.Astrolabe, OutCount = 1, Seconds = 30f, Sky = true },
            new RecipeDef { Name = "Catalisador (estilhaço)", Profession = Profession.Alchemist, Station = PartKind.AlchemyBench, In1 = Item.StarShard, N1 = MageRules.CatalystCores, In2 = Item.IgneousCrystal, N2 = MageRules.CatalystCrystals, Out = Item.Catalyst, OutCount = 1, Seconds = 30f, Knowledge = Knowledge.Alembic },
        };

        /// <summary>H4-2: as doses que um lote rende a quem o faz (do nível Experiente em diante, uma a mais).</summary>
        public static int Doses(in RecipeDef r, int experience) =>
            r.OutCount + (r.Alchemy && Professions.Level(experience) >= AlchemyRules.BonusDoseLevel ? 1 : 0);

        /// <summary>H4-2: os frascos que um lote gasta (um por dose).</summary>
        public static int Flasks(in RecipeDef r, int experience) => r.Alchemy ? Doses(r, experience) : 0;

        /// <summary>Is a recipe made in this village (an origin's own recipe only in that origin's)?</summary>
        public static bool ForVillage(EntityManager em, int recipe) =>
            (All[recipe].Origin == 0 || All[recipe].Origin == 1 + (int)ColonyOrigin.Of(em))
            && DeepKnowledge.Has(em, All[recipe].Knowledge)
            && AncientForests.Taught(em, All[recipe].Spirit) // H4-5: só depois de o espírito ensinar
            && Swamps.Taught(em, All[recipe].Witch) // H4-4: só depois de pagar à bruxa
            && (!All[recipe].Sky || WorldEvents.SkyIronKnown(em)); // H4-7: só depois da primeira chuva de meteoros

        static string LevelWord(int level) => TradeLevels.Name(level);

        /// <summary>What stops a recipe being made in the village now, said plainly ("precisa de uma
        /// bigorna", "precisa de um ferreiro praticante"); null when nothing does.</summary>
        public static string Missing(EntityManager em, int recipe)
        {
            RecipeDef r = All[recipe];
            if (All[recipe].Knowledge != Knowledge.None && !DeepKnowledge.Has(em, All[recipe].Knowledge))
                return $"pede a {DeepKnowledge.Name(All[recipe].Knowledge).ToLowerInvariant()}, de uma ruína";
            if (All[recipe].Spirit != 0 && !AncientForests.Taught(em, All[recipe].Spirit)) return "o espírito da floresta ainda não a ensinou";
            if (All[recipe].Witch != 0 && !Swamps.Taught(em, All[recipe].Witch)) return "só a bruxa do brejo ensina esta receita";
            if (All[recipe].Sky && !WorldEvents.SkyIronKnown(em)) return "só depois de uma chuva de meteoros";
            if (!ForVillage(em, recipe)) return "é uma receita de outra origem";
            bool any = false, skilled = false;
            using (var q = em.CreateEntityQuery(typeof(Villager)))
            using (var all = q.ToComponentDataArray<Villager>(Allocator.Temp))
                foreach (Villager v in all)
                {
                    if (v.IsTrader || v.Retired || v.Profession != r.Profession) continue;
                    any = true;
                    skilled |= Professions.Level(v.Experience) >= r.MinLevel;
                }
            string who = Professions.Name(r.Profession).ToLowerInvariant();
            if (!any) return $"precisa de um {who}";
            if (!skilled) return $"precisa de um {who} {LevelWord(r.MinLevel)}";
            bool station = false;
            using (var q = em.CreateEntityQuery(typeof(MechanicalPart)))
            using (var parts = q.ToEntityArray(Allocator.Temp))
                foreach (Entity p in parts)
                    station |= em.GetComponentData<MechanicalPart>(p).Kind == r.Station && MechanicsSystem.IsBuilt(em, p);
            if (!station) return $"precisa de {Article(r.Station)} {PartCatalog.Name(r.Station)}";
            if (r.Forged && !AnvilWithForge(em)) return "precisa de uma forja perto da bigorna";
            if (r.Station == PartKind.AlchemyBench && !Alchemy.AnyBenchRoofed(em)) return AlchemyRules.NoRoof;
            if (r.Alchemy && Colony.Stock(em).Get(Item.Flask) < r.OutCount) return AlchemyRules.NoFlask;
            return null;
        }

        /// <summary>Is there a built anvil with a forge near enough to it (Smithing)?</summary>
        public static bool AnvilWithForge(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(MechanicalPart));
            using var parts = q.ToEntityArray(Allocator.Temp);
            foreach (Entity p in parts)
                if (em.GetComponentData<MechanicalPart>(p).Kind == PartKind.Anvil && MechanicsSystem.IsBuilt(em, p)
                    && Smithing.ForgeNear(em, p) != Entity.Null) return true;
            return false;
        }

        static string Article(PartKind kind) => PartCatalog.Name(kind).Split(' ')[0].EndsWith("a") ? "uma" : "um";

        /// <summary>A receita é da oficina aberta: do ofício e da estação escolhidos (null: qualquer).
        /// É o filtro da janela da oficina, das receitas e dos pedidos.</summary>
        public static bool InWorkshop(in RecipeDef r, Profession? trade, PartKind? station) =>
            (!trade.HasValue || r.Profession == trade.Value) && (!station.HasValue || r.Station == station.Value);

        /// <summary>The first recipe that makes an item (for automatic sub-orders), or -1.</summary>
        public static int Making(Item item)
        {
            for (int i = 0; i < All.Length; i++)
                if (All[i].Out == item) return i;
            return -1;
        }
    }

    public enum OrderMode : byte
    {
        /// <summary>Make Amount, then the order is done.</summary>
        Once,
        /// <summary>Make one batch after another, forever.</summary>
        Repeat,
        /// <summary>Keep at least Amount of the output in stock.</summary>
        KeepStock,
    }

    /// <summary>A production order from the colony's central panel.</summary>
    public struct ProductionOrder : IComponentData
    {
        public int Recipe;
        public OrderMode Mode;
        public int Amount;
        public int Made;
        /// <summary>Batches assigned to villagers' queues and not finished yet.</summary>
        public int Assigned;
        public bool Finished;
        /// <summary>Created to supply another order's missing input.</summary>
        public bool Automatic;
        /// <summary>Put on hold by the player: no new batches, queued ones wait in place.</summary>
        public bool Paused;
        /// <summary>Its place in the order list (lower first); the player moves orders up and down.</summary>
        public int Sequence;
        /// <summary>Wanted now (the notebook's temporary priority): its batches go to the front
        /// of a qualified worker's queue, ahead of repeating work, which carries on afterwards.</summary>
        public bool Urgent;
        public FixedString64Bytes Blocked;
        /// <summary>The settlement whose workers, stations and stock it uses (BASE-3); null: the village.</summary>
        public Entity Settlement;
        /// <summary>Ofícios: o artesão a quem o pedido está reservado (Villager.Id; 0: Automático) e o
        /// nome dele, para dizer o motivo mesmo depois que ele se for (OrderArtisans).</summary>
        public int ArtisanId;
        public FixedString32Bytes ArtisanName;
        /// <summary>O aviso de "parado: o escolhido não pode" já foi ao diário.</summary>
        public bool ArtisanWarned;

        public bool Wants(in ColonyStock stock)
        {
            if (Finished || Paused) return false;
            RecipeDef r = Recipes.All[Recipe];
            return Mode switch
            {
                OrderMode.Once => Made + Assigned < Amount,
                OrderMode.Repeat => Assigned == 0,
                _ => stock.Get(r.Out) + Assigned * r.OutCount < Amount,
            };
        }
    }

    public static class ProductionApi
    {
        /// <summary>The orders in list order: urgent ones first, then by Sequence.</summary>
        public static System.Collections.Generic.List<Entity> InOrder(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(ProductionOrder));
            using var all = q.ToEntityArray(Allocator.Temp);
            var list = new System.Collections.Generic.List<Entity>(all.Length);
            foreach (Entity e in all) list.Add(e);
            list.Sort((a, b) =>
            {
                ProductionOrder x = em.GetComponentData<ProductionOrder>(a), y = em.GetComponentData<ProductionOrder>(b);
                if (x.Urgent != y.Urgent) return x.Urgent ? -1 : 1;
                return x.Sequence.CompareTo(y.Sequence);
            });
            return list;
        }

        /// <summary>Move an order up (-1) or down (+1) the list, or to the top (int.MinValue).</summary>
        public static void Move(EntityManager em, Entity order, int step)
        {
            if (!em.Exists(order)) return;
            var list = InOrder(em);
            int i = list.IndexOf(order);
            if (i < 0) return;
            ProductionOrder o = em.GetComponentData<ProductionOrder>(order);
            if (step == int.MinValue)
            {
                int first = int.MaxValue;
                foreach (Entity e in list) first = System.Math.Min(first, em.GetComponentData<ProductionOrder>(e).Sequence);
                o.Sequence = first - 1;
                em.SetComponentData(order, o);
                return;
            }
            int j = i + step;
            if (j < 0 || j >= list.Count) return;
            ProductionOrder other = em.GetComponentData<ProductionOrder>(list[j]);
            (o.Sequence, other.Sequence) = (other.Sequence, o.Sequence);
            if (o.Sequence == other.Sequence) o.Sequence += step;
            em.SetComponentData(order, o);
            em.SetComponentData(list[j], other);
        }

        /// <summary>Põe um pedido logo antes (ou depois) de outro da lista: é o arrastar da fila. Os
        /// urgentes continuam na frente dos outros.</summary>
        public static void Place(EntityManager em, Entity order, Entity other, bool after)
        {
            if (order == other || !em.Exists(order) || !em.Exists(other)) return;
            var list = InOrder(em);
            if (!list.Remove(order)) return;
            int at = list.IndexOf(other);
            if (at < 0) return;
            list.Insert(after ? at + 1 : at, order);
            for (int i = 0; i < list.Count; i++)
            {
                ProductionOrder o = em.GetComponentData<ProductionOrder>(list[i]);
                o.Sequence = i + 1;
                em.SetComponentData(list[i], o);
            }
        }

        /// <summary>A menor quantidade que um pedido aceita: o que já saiu e o que está sendo feito
        /// (pelo menos mais um lote, senão ele não teria como acabar).</summary>
        public static int LeastAmount(in ProductionOrder o) =>
            o.Mode == OrderMode.Once ? System.Math.Max(1, o.Made + System.Math.Max(1, o.Assigned)) : 1;

        /// <summary>Muda a quantidade de um pedido em andamento (lotes, ou unidades a manter no estoque).</summary>
        public static void SetAmount(EntityManager em, Entity order, int amount)
        {
            if (!em.Exists(order)) return;
            ProductionOrder o = em.GetComponentData<ProductionOrder>(order);
            if (o.Finished || o.Mode == OrderMode.Repeat) return;
            int least = LeastAmount(o);
            o.Amount = System.Math.Max(least, System.Math.Min(System.Math.Max(99, least), amount));
            em.SetComponentData(order, o);
        }

        /// <summary>Mark an order urgent (or not). Being urgent never replaces the trade, tool or
        /// station it needs: without them it stays blocked, saying what is missing.</summary>
        public static void SetUrgent(EntityManager em, Entity order, bool urgent)
        {
            if (!em.Exists(order)) return;
            ProductionOrder o = em.GetComponentData<ProductionOrder>(order);
            o.Urgent = urgent;
            if (urgent) em.World.GetExistingSystemManaged<VillagerSystem>()?.RequestRecheck();
            em.SetComponentData(order, o);
        }

        /// <summary>Hold an order or let it go on. Batches already queued keep their place.</summary>
        public static void SetPaused(EntityManager em, Entity order, bool paused)
        {
            if (!em.Exists(order)) return;
            ProductionOrder o = em.GetComponentData<ProductionOrder>(order);
            o.Paused = paused;
            em.SetComponentData(order, o);
        }

        /// <summary>Move a job in a villager's queue (the first is done first). Returns false if
        /// either place is out of the queue.</summary>
        public static bool MoveInQueue(DynamicBuffer<QueuedCraft> queue, int from, int to)
        {
            if (from < 0 || from >= queue.Length || to < 0 || to >= queue.Length) return false;
            if (from == to) return true;
            QueuedCraft job = queue[from];
            queue.RemoveAt(from);
            queue.Insert(to, job);
            return true;
        }

        public static bool ToolOnOrder(EntityManager em, int recipe)
        {
            using var q = em.CreateEntityQuery(typeof(ProductionOrder));
            using var orders = q.ToComponentDataArray<ProductionOrder>(Allocator.Temp);
            foreach (var order in orders)
                if (order.Recipe == recipe && !order.Paused &&
                    (order.Mode != OrderMode.Once || order.Made < order.Amount)) return true;
            return false;
        }

        public static bool RequestTool(EntityManager em, Profession trade)
        {
            if (!Professions.Tool(trade, out Item tool) || Colony.Stock(em).Get(tool) > 0) return false;
            int recipe = Recipes.Making(tool);
            if (recipe < 0 || ToolOnOrder(em, recipe)) return false;
            AddOrder(em, recipe, OrderMode.Once, 1);
            return true;
        }

        public static Entity AddOrder(EntityManager em, int recipe, OrderMode mode, int amount, bool automatic = false, Entity settlement = default)
        {
            int last = 0;
            using (var q = em.CreateEntityQuery(typeof(ProductionOrder)))
            using (var all = q.ToComponentDataArray<ProductionOrder>(Allocator.Temp))
                foreach (ProductionOrder o in all) last = System.Math.Max(last, o.Sequence);
            Entity e = em.CreateEntity(typeof(ProductionOrder));
            em.SetName(e, "Order " + Recipes.All[recipe].Name);
            em.SetComponentData(e, new ProductionOrder { Recipe = recipe, Mode = mode, Amount = amount, Automatic = automatic, Sequence = last + 1, Settlement = settlement });
            return e;
        }
    }
}
