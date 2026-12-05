using System;
using UnityEngine;

public static class GamePreferences
{
    private const string VolumeKey = "phasma.volume.v1", SensitivityKey = "phasma.sensitivity.v1";
    private const string QualityKey = "phasma.quality.v1", VSyncKey = "phasma.vsync.v1", FrameRateKey = "phasma.fps.v1";
    private static readonly int[] FrameRateOptions = { -1, 30, 60, 90, 120, 144, 165, 240 };
    private static bool loaded;
    private static float volume, sensitivity;
    public static bool VSync { get; private set; }
    public static int FrameRate { get; private set; }
    public static int Quality { get; private set; }
    public static float Volume { get { Load(); return volume; } }
    public static float Sensitivity { get { Load(); return sensitivity; } }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset() => loaded = false;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Initialize()
    {
        Load();
        AudioListener.volume = volume;
        if (Quality != QualitySettings.GetQualityLevel()) QualitySettings.SetQualityLevel(Quality, true);
        ApplyFramePacing();
    }
    private static void Load()
    {
        if (loaded) return;
        loaded = true;
        volume = Mathf.Clamp01(PlayerPrefs.GetFloat(VolumeKey, 1f));
        sensitivity = Mathf.Clamp(PlayerPrefs.GetFloat(SensitivityKey, 1f), 0.25f, 3f);
        Quality = Mathf.Clamp(PlayerPrefs.GetInt(QualityKey, QualitySettings.GetQualityLevel()), 0, QualitySettings.names.Length - 1);
        VSync = PlayerPrefs.GetInt(VSyncKey, QualitySettings.vSyncCount > 0 ? 1 : 0) != 0;
        FrameRate = PlayerPrefs.GetInt(FrameRateKey, -1);
        if (Array.IndexOf(FrameRateOptions, FrameRate) < 0) FrameRate = -1;
    }
    public static void SetVolume(float value)
    {
        Load(); volume = Mathf.Clamp01(value);
        AudioListener.volume = volume;
        PlayerPrefs.SetFloat(VolumeKey, volume);
    }
    public static void SetSensitivity(float value)
    {
        Load(); sensitivity = Mathf.Clamp(value, 0.25f, 3f);
        PlayerPrefs.SetFloat(SensitivityKey, sensitivity);
    }

    public static void SetVSync(bool enabled)
    {
        VSync = enabled;
        PlayerPrefs.SetInt(VSyncKey, enabled ? 1 : 0);
        ApplyFramePacing();
    }

    public static void CycleFrameRate()
    {
        int next = (Array.IndexOf(FrameRateOptions, FrameRate) + 1) % FrameRateOptions.Length;
        FrameRate = FrameRateOptions[next];
        PlayerPrefs.SetInt(FrameRateKey, FrameRate);
        ApplyFramePacing();
    }

    public static void CycleQuality()
    {
        Quality = (Quality + 1) % QualitySettings.names.Length;
        QualitySettings.SetQualityLevel(Quality, true);
        PlayerPrefs.SetInt(QualityKey, Quality);
        ApplyFramePacing();
    }

    private static void ApplyFramePacing()
    {
        bool useVSync = VSync && !Application.isMobilePlatform;
        QualitySettings.vSyncCount = useVSync ? 1 : 0;
        Application.targetFrameRate = useVSync ? -1 : FrameRate;
    }

    public static void Save() => PlayerPrefs.Save();
}
