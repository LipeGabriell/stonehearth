using Hearth.Village;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Client
{
    /// <summary>A imagem de um recorte do mapa (EXTRA-4): uma textura que só é refeita quando o recorte ou a
    /// pintura mudam. Um ponto da textura é um ponto da tela, sem suavizar.</summary>
    public sealed class MapaImagem
    {
        static readonly Color32 Coberto = Cozy.Hex(0x2B221C), CobertoOutro = Cozy.Hex(0x302620), Fora = Cozy.Hex(0x1B1410);

        public static double JobMs;
        public readonly Texture2D Textura;
        readonly int _largura, _altura;

        public MapaImagem(int largura, int altura)
        {
            _largura = largura;
            _altura = altura;
            Textura = new Texture2D(largura, altura, TextureFormat.RGBA32, false) { name = "Mapa", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
        }

        /// <summary>O recorte pintado, do canto de baixo à esquerda (em blocos), a tantos blocos por ponto.</summary>
        public bool Pintar(MapPaintSystem pintura, float2 origem, float blocosPorPonto)
        {
            long antes = System.Diagnostics.Stopwatch.GetTimestamp();
            if (pintura == null || !pintura.Draw(Textura.GetRawTextureData<Color32>(), _largura, _altura, origem, blocosPorPonto, Coberto, CobertoOutro, Fora)) return false;
            JobMs += (System.Diagnostics.Stopwatch.GetTimestamp() - antes) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            Textura.Apply(false);
            return true;
        }

        /// <summary>A grade de regiões: a vista mais afastada do mapa grande.</summary>
        public void Regioes(NativeArray<byte> regioes, int2 quantas, float2 origem, float blocosPorPonto)
        {
            MapPaintSystem.DrawRegions(Textura.GetRawTextureData<Color32>(), _largura, _altura, origem, blocosPorPonto, regioes, quantas,
                Cozy.Fundo, Cozy.MadeiraClara, Cozy.Musgo, Cozy.Barra);
            Textura.Apply(false);
        }

        public void Soltar()
        {
            if (Textura != null) Object.Destroy(Textura);
        }
    }
}
