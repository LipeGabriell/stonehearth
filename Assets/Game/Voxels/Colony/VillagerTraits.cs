using System;
using Unity.Burst;

namespace Hearth.Village
{
    /// <summary>A family tradition passed on at birth. Values are saved.</summary>
    public enum FamilyTrait : byte { None, Workshop, Garden, Hearth, Trail }

    /// <summary>Permanent personal skills earned through accomplishments. Bits are saved.</summary>
    [Flags]
    public enum VillagerMerit : byte
    {
        None = 0,
        Builder = 1 << 0,
        Artisan = 1 << 1,
        Grower = 1 << 2,
        Trailblazer = 1 << 3,
        Rescuer = 1 << 4,
    }

    /// <summary>Bonuses from the two additional layers. The original personality applies independently.</summary>
    [BurstCompile]
    public static class VillagerTraits
    {
        public static FamilyTrait Inherit(in Villager first, in Villager second, bool preferFirst)
        {
            if (first.Lineage != FamilyTrait.None && second.Lineage == FamilyTrait.None) return first.Lineage;
            if (second.Lineage != FamilyTrait.None && first.Lineage == FamilyTrait.None) return second.Lineage;
            Villager parent = preferFirst ? first : second;
            if (parent.Lineage != FamilyTrait.None) return parent.Lineage;
            return parent.Trait switch
            {
                Trait.Diligent or Trait.Artist => FamilyTrait.Workshop,
                Trait.GreenThumb or Trait.NatureLover => FamilyTrait.Garden,
                Trait.Nimble or Trait.EarlyRiser or Trait.Loner => FamilyTrait.Trail,
                _ => FamilyTrait.Hearth,
            };
        }

        public static float WorkFactor(in Villager villager, TaskKind task) => task switch
        {
            TaskKind.Build or TaskKind.Scaffold or TaskKind.TakeDown =>
                (villager.Merit & VillagerMerit.Builder) != 0 ? 1.12f : 1f,
            TaskKind.Craft or TaskKind.BuildObject =>
                (villager.Lineage == FamilyTrait.Workshop ? 1.08f : 1f)
                * ((villager.Merit & VillagerMerit.Artisan) != 0 ? 1.12f : 1f),
            TaskKind.Till or TaskKind.Plant or TaskKind.Harvest =>
                (villager.Lineage == FamilyTrait.Garden ? 1.08f : 1f)
                * ((villager.Merit & VillagerMerit.Grower) != 0 ? 1.12f : 1f),
            _ => 1f,
        };

        public static float FoodFactor(in Villager villager) => villager.Lineage == FamilyTrait.Hearth ? 0.92f : 1f;

        public static float WalkFactor(in Villager villager) => (villager.Lineage == FamilyTrait.Trail ? 1.08f : 1f)
            * ((villager.Merit & VillagerMerit.Trailblazer) != 0 ? 1.10f : 1f);

        public static float MendFactor(in Villager villager) => (villager.Merit & VillagerMerit.Rescuer) != 0 ? 1.15f : 1f;

        public static readonly VillagerMerit[] Merits =
        {
            VillagerMerit.Builder, VillagerMerit.Artisan, VillagerMerit.Grower, VillagerMerit.Trailblazer, VillagerMerit.Rescuer,
        };

        public static string Name(FamilyTrait trait) => trait switch
        {
            FamilyTrait.Workshop => "Tradição de oficina",
            FamilyTrait.Garden => "Tradição de horta",
            FamilyTrait.Hearth => "Tradição de despensa",
            FamilyTrait.Trail => "Tradição de trilha",
            _ => "Sem tradição registrada",
        };

        public static string Effect(FamilyTrait trait) => trait switch
        {
            FamilyTrait.Workshop => "Fabrica itens e monta objetos 8% mais rápido.",
            FamilyTrait.Garden => "Prepara a terra, planta e colhe 8% mais rápido.",
            FamilyTrait.Hearth => "Sente fome 8% mais devagar.",
            FamilyTrait.Trail => "Anda 8% mais rápido.",
            _ => "Crianças herdam uma tradição da família ao nascer.",
        };

        public static string Name(VillagerMerit merit) => merit switch
        {
            VillagerMerit.Builder => "Prática de construção",
            VillagerMerit.Artisan => "Prática artesanal",
            VillagerMerit.Grower => "Prática no campo",
            VillagerMerit.Trailblazer => "Desbravador(a)",
            VillagerMerit.Rescuer => "Resgatista",
            _ => "",
        };

        public static string Effect(VillagerMerit merit) => merit switch
        {
            VillagerMerit.Builder => "Constrói, monta andaimes e desmonta estruturas 12% mais rápido.",
            VillagerMerit.Artisan => "Fabrica itens e monta objetos 12% mais rápido.",
            VillagerMerit.Grower => "Prepara a terra, planta e colhe 12% mais rápido.",
            VillagerMerit.Trailblazer => "Anda 10% mais rápido.",
            VillagerMerit.Rescuer => "Recupera vida 15% mais rápido.",
            _ => "",
        };
    }
}
