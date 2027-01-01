using UnityEngine;

namespace Hearth.Voxels
{
    /// <summary>
    /// As cores que o chão, as construções e as folhas têm à noite (specs/ILUMINACAO.md): a prévia aprovada
    /// foi pintada com um chão já frio (grama 3d5446, estrada 5a4a4b, terra 40343d). A paleta do dia não
    /// muda; esta sai dela por conta, numa textura à parte que só o shader da noite lê (_NightMap).
    /// </summary>
    public static class NightPalette
    {
        public static readonly int MapId = Shader.PropertyToID("_NightMap");

        /// <summary>A cor da noite de uma face de bloco, a partir da cor de dia dela (já com a estação).</summary>
        public static Color32 Block(ushort block, Color32 day)
        {
            switch (block)
            {
                case BlockIds.Grass: case BlockIds.GrassDark: case BlockIds.ColdGrass: case BlockIds.Moss: case BlockIds.DeadGrass:
                case BlockIds.Dirt: case BlockIds.Farmland: case BlockIds.Mud: case BlockIds.CorruptMud: case BlockIds.Peat:
                case BlockIds.Sand: case BlockIds.SandDark: case BlockIds.Sandstone: case BlockIds.SandstoneDark: case BlockIds.Clay:
                case BlockIds.WillowLeaves: case BlockIds.AncientLeaves: case BlockIds.Reed:
                    return Ground(day, 0.53f);
                case BlockIds.Road: case BlockIds.Trail:
                    return Mauve(day, 0.47f); // a estrada da prévia puxa para o vinho
                case BlockIds.Stone: case BlockIds.StoneDark: case BlockIds.LooseStone: case BlockIds.Dripstone: case BlockIds.Bedrock:
                case BlockIds.Basalt: case BlockIds.Ash: case BlockIds.Crust:
                    return Ground(day, 0.62f);
                case BlockIds.Snow: case BlockIds.Ice:
                    return Ground(day, 0.66f);
                case BlockIds.Water:
                    return Tint(day, 0.52f, 0.50f, 0.42f);
                default:
                    return Tint(day, 0.86f, 0.82f, 0.90f); // o que se constrói guarda a cor, um pouco mais frio
            }
        }

        /// <summary>O desconhecido debaixo da terra, os veios: como a rocha.</summary>
        public static Color32 Rock(Color32 day) => Ground(day, 0.62f);

        static float Light(Color32 c) => 0.299f * c.r + 0.587f * c.g + 0.114f * c.b;

        static Color32 Rgb(float r, float g, float b) =>
            new Color32((byte)Mathf.Clamp(r, 1f, 255f), (byte)Mathf.Clamp(g, 1f, 255f), (byte)Mathf.Clamp(b, 1f, 255f), 255);

        /// <summary>O chão: mais escuro e quase sem o amarelo (é ele que faz o verde do dia ficar quente).</summary>
        static Color32 Ground(Color32 c, float dark)
        {
            float l = Light(c);
            return Rgb(dark * (l + (c.r - l) * 0.8f), dark * (l + (c.g - l) * 0.6f), dark * (l + (c.b - l) * 0.1f));
        }

        static Color32 Mauve(Color32 c, float dark)
        {
            float l = Light(c) * dark;
            return Rgb(l * 1.12f, l * 0.93f, l * 0.95f);
        }

        static Color32 Tint(Color32 c, float r, float g, float b) => Rgb(c.r * r, c.g * g, c.b * b);

        /// <summary>A cor da noite de uma folha, casca ou flor da vegetação, pelo nome dela na paleta.</summary>
        public static Color32 Plant(string name, Color32 c)
        {
            if (name.StartsWith("PINE")) return Tint(c, 0.78f, 0.90f, 0.94f); // a tinta das copas da prévia (0,80 0,93 0,98), um fio abaixo
            if (c.g <= c.r * 1.03f || c.g <= c.b * 1.08f) return Light(c) > 170f ? Tint(c, 0.70f, 0.67f, 0.74f) : Tint(c, 0.88f, 0.83f, 0.93f); // casca, flor, fruta (a bétula é quase branca)
            // As outras folhas vão para perto das do pinheiro, sem ficar iguais.
            float l = Light(c) * 0.62f;
            return Rgb((l + (c.r - Light(c)) * 0.56f) * 0.86f, l + (c.g - Light(c)) * 0.43f, l * 0.98f + (c.b - Light(c)) * 0.12f);
        }
    }
}
