using System.Collections.Generic;
using Hearth.Voxels.Construction;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Os sete clãs orcs (EXTRA-11). No save vai o texto do id (ClanRules.IdOf), nunca o número.</summary>
    public enum ClanId : byte { None, CrimsonFang, ForestEye, BrokenSun, WhiteWolf, HollowMoon, BlackTide, CleftStone, Count }

    /// <summary>O que não muda num clã: o id do save, o nome e a cor do pano dele.</summary>
    public readonly struct ClanInfo
    {
        public readonly string Id, Name;
        /// <summary>A cor do pano (0 a 1): capa, tenda, totem e o nome na tela. Nunca o rosto.</summary>
        public readonly float3 Cloth;

        public ClanInfo(string id, string name, float r, float g, float b)
        {
            Id = id;
            Name = name;
            Cloth = new float3(r, g, b);
        }
    }

    public static class ClanRules
    {
        /// <summary>O clã do acampamento de frente. Até o sorteio pelos biomas (EXTRA-11, lote 3), em todo mundo.</summary>
        public const ClanId First = ClanId.CrimsonFang;

        static readonly ClanInfo[] All =
        {
            new ClanInfo("", "Orcs", 0.55f, 0.50f, 0.42f),
            new ClanInfo("presa-rubra", "Presa Rubra", 0.70f, 0.17f, 0.13f),
            new ClanInfo("olho-da-mata", "Olho da Mata", 0.13f, 0.50f, 0.45f),
            new ClanInfo("sol-partido", "Sol Partido", 0.78f, 0.55f, 0.18f),
            new ClanInfo("lobo-branco", "Lobo Branco", 0.42f, 0.62f, 0.82f),
            new ClanInfo("lua-oca", "Lua Oca", 0.47f, 0.27f, 0.62f),
            new ClanInfo("mare-negra", "Maré Negra", 0.12f, 0.30f, 0.52f),
            new ClanInfo("pedra-fendida", "Pedra Fendida", 0.80f, 0.40f, 0.15f),
        };

        public static ClanInfo Of(ClanId clan) => All[(int)clan < All.Length ? (int)clan : 0];
        public static string Name(ClanId clan) => Of(clan).Name;
        public static string IdOf(ClanId clan) => Of(clan).Id;

        /// <summary>De volta do texto do save (None: nenhum clã com esse id).</summary>
        public static ClanId Parse(string id)
        {
            for (int i = 1; i < All.Length; i++) if (All[i].Id == id) return (ClanId)i;
            return ClanId.None;
        }

        /// <summary>Um clã que ainda não tem acampamento de pé, pelo sorteio de quem pergunta.</summary>
        public static ClanId Another(EntityManager em, ref Random roll)
        {
            var free = new List<ClanId>();
            for (ClanId c = ClanId.CrimsonFang; c < ClanId.Count; c++) if (!OrcCamps.Stands(em, c)) free.Add(c);
            return free.Count == 0 ? First : free[roll.NextInt(free.Count)];
        }
    }
}
