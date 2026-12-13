using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Hearth.Client
{
    /// <summary>
    /// The player's settings, kept on this computer (PlayerPrefs) and applied at start and when
    /// changed: picture quality (how sharp, how far the shadows reach, the soft edges), the sounds'
    /// volume, the brightness. The menu's Configurações screen edits them.
    /// </summary>
    public static class GameSettings
    {
        public enum Quality { Low, Medium, High }

        const string QualityKey = "aconchego.quality", VolumeKey = "aconchego.volume", BrightnessKey = "aconchego.brightness";

        public static Quality Picture
        {
            get => (Quality)PlayerPrefs.GetInt(QualityKey, (int)Quality.High);
            set { PlayerPrefs.SetInt(QualityKey, (int)value); PlayerPrefs.Save(); Apply(); }
        }

        /// <summary>0..1, every sound of the game.</summary>
        public static float Volume
        {
            get => PlayerPrefs.GetFloat(VolumeKey, 0.6f);
            set { PlayerPrefs.SetFloat(VolumeKey, Mathf.Clamp01(value)); PlayerPrefs.Save(); Apply(); }
        }

        /// <summary>0.7..1.3, the light of the whole picture (DayNight scales the sun and the ambient by it).</summary>
        public static float Brightness
        {
            get => PlayerPrefs.GetFloat(BrightnessKey, 1f);
            set { PlayerPrefs.SetFloat(BrightnessKey, Mathf.Clamp(value, 0.7f, 1.3f)); PlayerPrefs.Save(); Apply(); }
        }

        public static string Name(Quality q) => q switch { Quality.Low => "Baixa", Quality.Medium => "Média", _ => "Alta" };

        public static string Describe(Quality q) => q switch
        {
            Quality.Low => "Imagem um pouco menos nítida, sombras só por perto: para computadores mais simples.",
            Quality.Medium => "Sombras até meia distância.",
            _ => "Tudo nítido, sombras até longe.",
        };

        /// <summary>Put the settings into effect.</summary>
        public static void Apply()
        {
            Sounds.Volume = Volume;
            AudioListener.volume = Mathf.Clamp01(Volume / 0.6f);
            if (UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
            {
                Quality q = Picture;
                urp.renderScale = q == Quality.Low ? 0.8f : 1f;
                urp.shadowDistance = q == Quality.Low ? 70f : q == Quality.Medium ? 115f : 160f;
                urp.msaaSampleCount = q == Quality.High ? 4 : q == Quality.Medium ? 2 : 1;
            }
        }
    }
}
