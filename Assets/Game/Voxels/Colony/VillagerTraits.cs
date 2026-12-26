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
        public static FamilyTrait Inherit(in Villager first, in Villager second, bool preferFirst) =>
            Inherit(first, second, preferFirst, out _);

        /// <summary>The child's tradition, and whether it came from the first parent (whose
        /// surname the child takes).</summary>
        public static FamilyTrait Inherit(in Villager first, in Villager second, bool preferFirst, out bool fromFirst)
        {
            fromFirst = preferFirst;
            if (first.Lineage != FamilyTrait.None && second.Lineage == FamilyTrait.None) { fromFirst = true; return first.Lineage; }
            if (second.Lineage != FamilyTrait.None && first.Lineage == FamilyTrait.None) { fromFirst = false; return second.Lineage; }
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

        /// <summary>A tradition's bonus: the usual one, or the strong one when both parents had it.</summary>
        public static float Lineage(in Villager villager, FamilyTrait trait) =>
            villager.Lineage != trait ? 1f : villager.StrongLineage ? FamilyRules.StrongLineageBonus : FamilyRules.LineageBonus;

        public static bool HasTitle(in Villager villager, DeedKind kind) => (villager.Titles & (1 << (int)kind)) != 0;

        static float Title(in Villager villager, DeedKind kind, float factor) => HasTitle(villager, kind) ? factor : 1f;

        public static float WorkFactor(in Villager villager, TaskKind task) => task switch
        {
            TaskKind.Build or TaskKind.Scaffold or TaskKind.TakeDown or TaskKind.BuildFire =>
                ((villager.Merit & VillagerMerit.Builder) != 0 ? 1.12f : 1f) * Title(villager, DeedKind.Built, TitleRules.BuildFactor),
            TaskKind.Craft or TaskKind.BuildObject =>
                Lineage(villager, FamilyTrait.Workshop)
                * ((villager.Merit & VillagerMerit.Artisan) != 0 ? 1.12f : 1f),
            TaskKind.Till or TaskKind.Plant or TaskKind.Harvest =>
                Lineage(villager, FamilyTrait.Garden)
                * ((villager.Merit & VillagerMerit.Grower) != 0 ? 1.12f : 1f),
            TaskKind.Chop => Title(villager, DeedKind.Felled, TitleRules.ChopFactor),
            TaskKind.Mine => Title(villager, DeedKind.Mined, TitleRules.MineFactor),
            TaskKind.Forage => Title(villager, DeedKind.Foraged, TitleRules.ForageFactor),
            TaskKind.Fish => Title(villager, DeedKind.Fished, TitleRules.FishFactor),
            TaskKind.TreatPatient or TaskKind.HelpUp => Title(villager, DeedKind.Treated, TitleRules.TreatFactor),
            _ => 1f,
        };

        public static float FoodFactor(in Villager villager) => (2f - Lineage(villager, FamilyTrait.Hearth))
            * ((villager.Marks & VillagerMark.HungerHardened) != 0 ? MarkRules.HungerHardenedFood : 1f);

        public static float WalkFactor(in Villager villager) => Lineage(villager, FamilyTrait.Trail)
            * ((villager.Merit & VillagerMerit.Trailblazer) != 0 ? 1.10f : 1f);

        public static float MendFactor(in Villager villager) => (villager.Merit & VillagerMerit.Rescuer) != 0 ? 1.15f : 1f;

        /// <summary>Quality bands added to what they make (the dedicated artisan's title).</summary>
        public static int QualityBands(in Villager villager) => HasTitle(villager, DeedKind.Crafted) ? TitleRules.CraftQualityBands : 0;

        /// <summary>Crops more at a harvest, from a roll in [0, 1) (the green hand's title).</summary>
        public static int ExtraCrop(in Villager villager, float roll) =>
            HasTitle(villager, DeedKind.Harvested) && roll < TitleRules.ExtraCropChance ? TitleRules.ExtraCrops : 0;

        /// <summary>Attack added against orcs: the orcs' terror and whoever came back from their camp.</summary>
        public static float OrcAttack(in Villager villager) =>
            (HasTitle(villager, DeedKind.Beaten) ? TitleRules.OrcAttack : 0f)
            + ((villager.Marks & VillagerMark.Freed) != 0 ? MarkRules.FreedOrcAttack : 0f);

        /// <summary>Defence added by a scar.</summary>
        public static float DefenseBonus(in Villager villager) => (villager.Marks & VillagerMark.Scar) != 0 ? MarkRules.ScarDefense : 0f;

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

        /// <summary>The tradition's effect as this villager has it (12% when strong).</summary>
        public static string Effect(in Villager villager)
        {
            string effect = Effect(villager.Lineage);
            return villager.StrongLineage && villager.Lineage != FamilyTrait.None ? effect.Replace("8%", "12%") : effect;
        }

        public static string Name(VillagerMerit merit) => merit switch
        {
            VillagerMerit.Builder => "Prática de construção",
            VillagerMerit.Artisan => "Prática artesanal",
            VillagerMerit.Grower => "Prática no campo",
            VillagerMerit.Trailblazer => "Prática na estrada",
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
