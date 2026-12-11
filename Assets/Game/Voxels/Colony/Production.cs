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
        /// <summary>The station it is made at; a machine (sawmill, millstone) works faster with power.</summary>
        public PartKind Station;
        public Item In1;
        public int N1;
        public Item In2;
        public int N2;
        public Item Out;
        public int OutCount;
        public float Seconds;
    }

    public static class Recipes
    {
        public static readonly RecipeDef[] All =
        {
            new RecipeDef { Name = "Tábuas", Profession = Profession.Carpenter, Station = PartKind.Workbench, In1 = Item.Log, N1 = 1, Out = Item.Plank, OutCount = 4, Seconds = 10f },
            new RecipeDef { Name = "Tábuas na serraria", Profession = Profession.Carpenter, Station = PartKind.Sawmill, In1 = Item.Log, N1 = 2, Out = Item.Plank, OutCount = 8, Seconds = 12f },
            new RecipeDef { Name = "Machado", Profession = Profession.Carpenter, Station = PartKind.Workbench, In1 = Item.Plank, N1 = 2, In2 = Item.Stone, N2 = 1, Out = Item.Axe, OutCount = 1, Seconds = 14f },
            new RecipeDef { Name = "Picareta", Profession = Profession.Carpenter, Station = PartKind.Workbench, In1 = Item.Plank, N1 = 2, In2 = Item.Stone, N2 = 2, Out = Item.Pickaxe, OutCount = 1, Seconds = 14f },
            new RecipeDef { Name = "Enxada", Profession = Profession.Carpenter, Station = PartKind.Workbench, In1 = Item.Plank, N1 = 2, In2 = Item.Stone, N2 = 1, Out = Item.Hoe, OutCount = 1, Seconds = 14f },
            new RecipeDef { Name = "Serrote", Profession = Profession.Carpenter, Station = PartKind.Workbench, In1 = Item.Plank, N1 = 2, In2 = Item.Stone, N2 = 2, Out = Item.Saw, OutCount = 1, Seconds = 14f },
            new RecipeDef { Name = "Concha", Profession = Profession.Carpenter, Station = PartKind.Workbench, In1 = Item.Plank, N1 = 2, Out = Item.Ladle, OutCount = 1, Seconds = 10f },
            new RecipeDef { Name = "Cama", Profession = Profession.Carpenter, Station = PartKind.Workbench, In1 = Item.Plank, N1 = 6, Out = Item.Bed, OutCount = 1, Seconds = 20f },
            new RecipeDef { Name = "Mesa", Profession = Profession.Carpenter, Station = PartKind.Workbench, In1 = Item.Plank, N1 = 4, Out = Item.Table, OutCount = 1, Seconds = 16f },
            new RecipeDef { Name = "Cadeira", Profession = Profession.Carpenter, Station = PartKind.Workbench, In1 = Item.Plank, N1 = 2, Out = Item.Chair, OutCount = 1, Seconds = 12f },
            new RecipeDef { Name = "Farinha", Profession = Profession.Cook, Station = PartKind.Millstone, In1 = Item.Grain, N1 = 2, Out = Item.Flour, OutCount = 1, Seconds = 12f },
            new RecipeDef { Name = "Pão", Profession = Profession.Cook, Station = PartKind.Oven, In1 = Item.Flour, N1 = 1, Out = Item.Bread, OutCount = 2, Seconds = 10f },
            new RecipeDef { Name = "Pão de frutinhas", Profession = Profession.Cook, Station = PartKind.Oven, In1 = Item.Flour, N1 = 1, In2 = Item.Berries, N2 = 2, Out = Item.Bread, OutCount = 3, Seconds = 12f },
        };

        /// <summary>The first recipe that makes an item (for automatic sub-orders), or -1.</summary>
        public static int Making(Item item)
        {
            for (int i = 0; i < All.Length; i++)
                if (All[i].Out == item && All[i].Station != PartKind.Sawmill) return i;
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
        public FixedString64Bytes Blocked;

        public bool Wants(in ColonyStock stock)
        {
            if (Finished) return false;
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
        public static Entity AddOrder(EntityManager em, int recipe, OrderMode mode, int amount, bool automatic = false)
        {
            Entity e = em.CreateEntity(typeof(ProductionOrder));
            em.SetName(e, "Order " + Recipes.All[recipe].Name);
            em.SetComponentData(e, new ProductionOrder { Recipe = recipe, Mode = mode, Amount = amount, Automatic = automatic });
            return e;
        }
    }
}
