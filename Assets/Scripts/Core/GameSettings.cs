using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// The player's settings: loaded before the first scene, applied straight away and saved with PlayerPrefs.
/// SettingsMenu changes them. Nothing needs to be placed in a scene.
/// Sound effects need no setup: the AudioListener volume is the effects volume, and BackgroundMusic
/// ignores it and uses MusicGain instead.
/// </summary>
public static class GameSettings
{
    public enum QualityPreset { Low, Medium, High }

    public const float MinSensitivity = 0.1f, MaxSensitivity = 3f;
    public const float MinFieldOfView = 50f, MaxFieldOfView = 90f;
    public const float MaxBrightness = 0.5f;

    private const float DefaultFieldOfView = 60f; // what the scenes' cameras use
    private const string Prefix = "Settings.";

    private static float masterVolume = 1f;
    private static float musicVolume = 1f;
    private static float sfxVolume = 1f;
    private static float mouseSensitivity = 1f;
    private static float fieldOfView = DefaultFieldOfView;
    private static float brightness;
    private static bool vSync;
    private static QualityPreset quality = QualityPreset.High;

    private static float soundFade = 1f;
    private static Volume brightnessVolume;
    private static LiftGammaGain brightnessGamma;

    // High quality is whatever the project's render pipeline asset is set to.
    private static UniversalRenderPipelineAsset pipeline;
    private static float fullRenderScale;
    private static int fullShadowCascades;
    private static int fullMainShadowMap;
    private static int fullLampShadowMap;
    private static int projectVSyncCount;

    /// <summary>Raised when the field of view changes, so the player's camera can follow.</summary>
    public static event Action<float> FieldOfViewChanged;

    public static float MasterVolume
    {
        get => masterVolume;
        set { masterVolume = SaveFloat(nameof(MasterVolume), Mathf.Clamp01(value)); ApplySound(); }
    }

    public static float MusicVolume
    {
        get => musicVolume;
        set => musicVolume = SaveFloat(nameof(MusicVolume), Mathf.Clamp01(value));
    }

    public static float SfxVolume
    {
        get => sfxVolume;
        set { sfxVolume = SaveFloat(nameof(SfxVolume), Mathf.Clamp01(value)); ApplySound(); }
    }

    /// <summary>Multiplies MouseLook's own sensitivity. 1 = as set in the Inspector.</summary>
    public static float MouseSensitivity
    {
        get => mouseSensitivity;
        set => mouseSensitivity = SaveFloat(nameof(MouseSensitivity), Mathf.Clamp(value, MinSensitivity, MaxSensitivity));
    }

    public static float FieldOfView
    {
        get => fieldOfView;
        set
        {
            fieldOfView = SaveFloat(nameof(FieldOfView), Mathf.Clamp(value, MinFieldOfView, MaxFieldOfView));
            FieldOfViewChanged?.Invoke(fieldOfView);
        }
    }

    /// <summary>0 = as designed, negative is darker, positive is brighter.</summary>
    public static float Brightness
    {
        get => brightness;
        set { brightness = SaveFloat(nameof(Brightness), Mathf.Clamp(value, -MaxBrightness, MaxBrightness)); ApplyBrightness(); }
    }

    public static bool VSync
    {
        get => vSync;
        set { vSync = value; PlayerPrefs.SetInt(Prefix + nameof(VSync), value ? 1 : 0); ApplyVSync(); }
    }

    public static QualityPreset Quality
    {
        get => quality;
        set { quality = value; PlayerPrefs.SetInt(Prefix + nameof(Quality), (int)value); ApplyQuality(); }
    }

    /// <summary>Fades every sound, music included, without touching the player's volumes. Used by SceneFader.</summary>
    public static float SoundFade
    {
        get => soundFade;
        set { soundFade = Mathf.Clamp01(value); ApplySound(); }
    }

    /// <summary>What the music multiplies its own volume by.</summary>
    public static float MusicGain => masterVolume * musicVolume * soundFade;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        FieldOfViewChanged = null;
        soundFade = 1f;
        brightnessVolume = null;
        brightnessGamma = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Load()
    {
        masterVolume = Mathf.Clamp01(LoadFloat(nameof(MasterVolume), 1f));
        musicVolume = Mathf.Clamp01(LoadFloat(nameof(MusicVolume), 1f));
        sfxVolume = Mathf.Clamp01(LoadFloat(nameof(SfxVolume), 1f));
        mouseSensitivity = Mathf.Clamp(LoadFloat(nameof(MouseSensitivity), 1f), MinSensitivity, MaxSensitivity);
        fieldOfView = Mathf.Clamp(LoadFloat(nameof(FieldOfView), DefaultFieldOfView), MinFieldOfView, MaxFieldOfView);
        brightness = Mathf.Clamp(LoadFloat(nameof(Brightness), 0f), -MaxBrightness, MaxBrightness);

        projectVSyncCount = QualitySettings.vSyncCount;
        vSync = PlayerPrefs.GetInt(Prefix + nameof(VSync), projectVSyncCount > 0 ? 1 : 0) != 0;
        quality = (QualityPreset)Mathf.Clamp(
            PlayerPrefs.GetInt(Prefix + nameof(Quality), (int)QualityPreset.High), 0, (int)QualityPreset.High);

        pipeline = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        if (pipeline != null)
        {
            fullRenderScale = pipeline.renderScale;
            fullShadowCascades = pipeline.shadowCascadeCount;
            fullMainShadowMap = pipeline.mainLightShadowmapResolution;
            fullLampShadowMap = pipeline.additionalLightsShadowmapResolution;
        }

        ApplySound();
        ApplyBrightness();
        ApplyVSync();
        ApplyQuality();

#if UNITY_EDITOR
        // These live in project files, so put them back when Play mode ends.
        Application.quitting -= RestoreProjectSettings;
        Application.quitting += RestoreProjectSettings;
#endif
    }

    /// <summary>Everything back to how the game ships. The screen mode is SettingsMenu's, as Unity saves that itself.</summary>
    public static void ResetToDefaults()
    {
        MasterVolume = 1f;
        MusicVolume = 1f;
        SfxVolume = 1f;
        MouseSensitivity = 1f;
        FieldOfView = DefaultFieldOfView;
        Brightness = 0f;
        VSync = projectVSyncCount > 0;
        Quality = QualityPreset.High;
    }

    public static void Save() => PlayerPrefs.Save();

    private static float LoadFloat(string key, float fallback) => PlayerPrefs.GetFloat(Prefix + key, fallback);

    private static float SaveFloat(string key, float value)
    {
        PlayerPrefs.SetFloat(Prefix + key, value);
        return value;
    }

    private static void ApplySound() => AudioListener.volume = masterVolume * sfxVolume * soundFade;

    private static void ApplyVSync() => QualitySettings.vSyncCount = vSync ? 1 : 0;

    // The shadow distance is left alone: shortening it lets the lamps shine through the walls.
    private static void ApplyQuality()
    {
        if (pipeline == null)
            return;

        switch (quality)
        {
            case QualityPreset.Low:
                SetPipeline(0.65f, 1, 2);
                break;
            case QualityPreset.Medium:
                SetPipeline(0.85f, 2, 1);
                break;
            default:
                SetPipeline(1f, fullShadowCascades, 1);
                break;
        }
    }

    private static void SetPipeline(float renderScale, int shadowCascades, int shadowMapDivisor)
    {
        pipeline.renderScale = fullRenderScale * renderScale;
        pipeline.shadowCascadeCount = Mathf.Min(shadowCascades, fullShadowCascades);
        pipeline.mainLightShadowmapResolution = fullMainShadowMap / shadowMapDivisor;
        pipeline.additionalLightsShadowmapResolution = fullLampShadowMap / shadowMapDivisor;
    }

    // Uses gamma, not exposure: LightSwitch owns the exposure for the dark room.
    private static void ApplyBrightness()
    {
        if (brightnessVolume == null)
        {
            if (Mathf.Approximately(brightness, 0f))
                return;

            var go = new GameObject("Brightness (GameSettings)");
            UnityEngine.Object.DontDestroyOnLoad(go);
            VolumeProfile profile = ScriptableObject.CreateInstance<VolumeProfile>();
            brightnessGamma = profile.Add<LiftGammaGain>(false);
            brightnessVolume = go.AddComponent<Volume>();
            brightnessVolume.isGlobal = true;
            brightnessVolume.priority = 2000f; // above the scene's volumes and LightSwitch's
            brightnessVolume.sharedProfile = profile;
        }

        // The rooms are dark already, so darkening is gentler or they'd turn black.
        float gamma = brightness < 0f ? brightness * 0.4f : brightness;
        brightnessGamma.gamma.Override(new Vector4(1f, 1f, 1f, gamma));
    }

#if UNITY_EDITOR
    private static void RestoreProjectSettings()
    {
        Application.quitting -= RestoreProjectSettings;
        QualitySettings.vSyncCount = projectVSyncCount;
        if (pipeline != null)
            SetPipeline(1f, fullShadowCascades, 1);
        PlayerPrefs.Save();
    }
#endif
}
