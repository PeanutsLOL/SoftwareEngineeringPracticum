using UnityEngine;

/// <summary>Player preferences shared by the main menu, battle HUD and battle camera.</summary>
public static class GameSettings
{
    private const string MasterVolumeKey = "Tower6.Settings.MasterVolume";
    private const string CameraSensitivityKey = "Tower6.Settings.CameraSensitivity";
    private const string FullscreenKey = "Tower6.Settings.Fullscreen";

    private static bool loaded;
    private static float masterVolume = 0.8f;
    private static float cameraSensitivity = 1f;
    private static bool fullscreen = true;

    public static float MasterVolume
    {
        get
        {
            EnsureLoaded();
            return masterVolume;
        }
        set
        {
            EnsureLoaded();
            masterVolume = Mathf.Clamp01(value);
            AudioListener.volume = masterVolume;
            PlayerPrefs.SetFloat(MasterVolumeKey, masterVolume);
        }
    }

    public static float CameraSensitivity
    {
        get
        {
            EnsureLoaded();
            return cameraSensitivity;
        }
        set
        {
            EnsureLoaded();
            cameraSensitivity = Mathf.Clamp(value, 0.35f, 2f);
            PlayerPrefs.SetFloat(CameraSensitivityKey, cameraSensitivity);
        }
    }

    public static bool Fullscreen
    {
        get
        {
            EnsureLoaded();
            return fullscreen;
        }
        set
        {
            EnsureLoaded();
            fullscreen = value;
            Screen.fullScreen = fullscreen;
            PlayerPrefs.SetInt(FullscreenKey, fullscreen ? 1 : 0);
        }
    }

    public static void Load()
    {
        loaded = true;
        masterVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(MasterVolumeKey, 0.8f));
        cameraSensitivity = Mathf.Clamp(PlayerPrefs.GetFloat(CameraSensitivityKey, 1f), 0.35f, 2f);
        fullscreen = PlayerPrefs.GetInt(FullscreenKey, Screen.fullScreen ? 1 : 0) == 1;
        AudioListener.volume = masterVolume;
        if (PlayerPrefs.HasKey(FullscreenKey))
            Screen.fullScreen = fullscreen;
    }

    private static void EnsureLoaded()
    {
        if (!loaded)
            Load();
    }
}
