using System.Collections.Generic;

namespace Hearth.Sheets
{
    /// <summary>As áreas do jogo que usam fichas. Uma área nova entra aqui, com
    /// uma linha; o carregador, o conferidor, a recarga e o LEIA-ME já a tratam.</summary>
    public static class SheetDomains
    {
        public static void Register(List<SheetDomain> domains)
        {
            domains.Add(Hearth.Voxels.Construction.ItemSheets.Domain());
            domains.Add(Hearth.Village.RecipeSheets.Domain());
            domains.Add(Hearth.Village.ThoughtSheets.Domain());
            domains.Add(Hearth.Fighting.CombatSheets.Domain());
            domains.Add(Hearth.Village.AnimalSheets.Domain());
        }
    }
}
