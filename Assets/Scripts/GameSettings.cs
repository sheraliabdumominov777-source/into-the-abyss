using UnityEngine;

namespace IntoTheAbyss
{
    /// <summary>Player options kept between runs (PlayerPrefs): name, diver colour, volume, mouse sensitivity, screen.</summary>
    public static class GameSettings
    {
        public static string PlayerName
        {
            get
            {
                if (!PlayerPrefs.HasKey("ita.name")) PlayerPrefs.SetString("ita.name", "Diver " + Random.Range(10, 99));
                return PlayerPrefs.GetString("ita.name");
            }
            set { PlayerPrefs.SetString("ita.name", value); PlayerPrefs.Save(); }
        }

        /// <summary>Diver colour (0 Blue, 1 Red, 2 Yellow, 3 White, 4 Brown, 5 Black).</summary>
        public static int Variant
        {
            get => Mathf.Clamp(PlayerPrefs.GetInt("ita.variant", 0), 0, 5);
            set { PlayerPrefs.SetInt("ita.variant", Mathf.Clamp(value, 0, 5)); PlayerPrefs.Save(); }
        }

        public static float Volume
        {
            get => PlayerPrefs.GetFloat("ita.volume", 0.8f);
            set { PlayerPrefs.SetFloat("ita.volume", Mathf.Clamp01(value)); Apply(); }
        }

        /// <summary>Mouse look multiplier (1 = default).</summary>
        public static float Sensitivity
        {
            get => PlayerPrefs.GetFloat("ita.sens", 1f);
            set { PlayerPrefs.SetFloat("ita.sens", Mathf.Clamp(value, 0.2f, 3f)); Apply(); }
        }

        public static bool Fullscreen
        {
            get => PlayerPrefs.GetInt("ita.full", 1) == 1;
            set { PlayerPrefs.SetInt("ita.full", value ? 1 : 0); Apply(); Screen.fullScreen = value; }
        }

        public static int Quality
        {
            get => Mathf.Clamp(PlayerPrefs.GetInt("ita.quality", QualitySettings.GetQualityLevel()), 0, QualitySettings.names.Length - 1);
            set { PlayerPrefs.SetInt("ita.quality", value); QualitySettings.SetQualityLevel(Mathf.Clamp(value, 0, QualitySettings.names.Length - 1), true); PlayerPrefs.Save(); }
        }

        public static void Apply()
        {
            AudioListener.volume = Volume;
            PlayerPrefs.Save();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Init()
        {
            AudioListener.volume = Volume;
            if (PlayerPrefs.HasKey("ita.quality")) QualitySettings.SetQualityLevel(Quality, true);
        }
    }
}
