using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;

/// <summary>
/// The one owner of the player's settings. It reads PlayerPrefs and applies everything once,
/// before the first scene loads. The settings screen exists in every scene, so it only shows
/// these values and sends the player's changes through the Set methods here; loading a scene
/// never re-applies anything (no window moves, resolution resets or fullscreen flicker).
/// </summary>
public static class GameSettings
{
    private const string ScreenModeKey = "screen";
    private const string ResolutionKey = "resolution";
    private const string DisplayKey = "display";
    private const string FpsLimitKey = "fps";
    private const string AntialiasingKey = "antialiasing";
    private const string VSyncKey = "vsync";

    private const string MasterVolumeKey = "masterVolume";
    private const string MusicVolumeKey = "musicVolume";
    private const string SfxVolumeKey = "sfxVolume";
    private const string UiVolumeKey = "uiVolume";
    private const string MuteWhenUnfocusedKey = "muteWhenUnfocused";

    private const string AnimationSpeedKey = "speed";
    private const string AutoEndTurnKey = "endturn";

    private const string DisableScreenShakeKey = "disableScreenShake";

    private const float MinAnimationSpeed = 0.1f;

    private static bool _loaded;

    private static string _screenMode;
    private static string _resolution;
    private static int _display;
    private static string _fpsLimit;
    private static string _antialiasing;
    private static bool _vSync;

    private static float _masterVolume;
    private static float _musicVolume;
    private static float _sfxVolume;
    private static float _uiVolume;
    private static bool _muteWhenUnfocused;

    private static float _animationSpeed = 1f;
    private static bool _autoEndTurn;

    private static bool _disableScreenShake;

    private static AudioMixer _mixer;
    private static string _masterParameter;
    private static string _musicParameter;
    private static string _sfxParameter;
    private static string _uiParameter;

    private static bool _hasFocus = true;

    private static readonly List<DisplayInfo> _displays = new List<DisplayInfo>();

    // Video
    public static string ScreenMode { get { EnsureLoaded(); return _screenMode; } }
    public static string Resolution { get { EnsureLoaded(); return _resolution; } }
    public static int Display { get { EnsureLoaded(); return _display; } }
    public static string FpsLimit { get { EnsureLoaded(); return _fpsLimit; } }
    public static string Antialiasing { get { EnsureLoaded(); return _antialiasing; } }
    public static bool VSync { get { EnsureLoaded(); return _vSync; } }
    public static bool IsBorderlessFullscreen => ParseScreenMode(ScreenMode) == FullScreenMode.FullScreenWindow;

    // Audio
    public static float MasterVolume { get { EnsureLoaded(); return _masterVolume; } }
    public static float MusicVolume { get { EnsureLoaded(); return _musicVolume; } }
    public static float SfxVolume { get { EnsureLoaded(); return _sfxVolume; } }
    public static float UiVolume { get { EnsureLoaded(); return _uiVolume; } }
    public static bool MuteWhenUnfocused { get { EnsureLoaded(); return _muteWhenUnfocused; } }

    // Gameplay
    public static float AnimationSpeed { get { EnsureLoaded(); return _animationSpeed; } }
    public static bool AutoEndTurn { get { EnsureLoaded(); return _autoEndTurn; } }

    // Accessibility
    public static bool DisableScreenShake { get { EnsureLoaded(); return _disableScreenShake; } }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        // Needed when Enter Play Mode Options skip the domain reload.
        Application.focusChanged -= OnFocusChanged;
        _loaded = false;
        _mixer = null;
        _hasFocus = true;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void ApplyOnStartup()
    {
        EnsureLoaded();

        ApplyWindow();
        ApplyFrameRate();
        ApplyAntialiasing();

        Application.focusChanged -= OnFocusChanged;
        Application.focusChanged += OnFocusChanged;
        ApplyFocusMute();
    }

    private static void EnsureLoaded()
    {
        if (_loaded)
            return;

        _screenMode = PlayerPrefs.GetString(ScreenModeKey, "Fullscreen");
        _resolution = PlayerPrefs.GetString(ResolutionKey, "1920x1080");
        _display = PlayerPrefs.GetInt(DisplayKey, 0);
        _fpsLimit = PlayerPrefs.GetString(FpsLimitKey, "60");
        _antialiasing = PlayerPrefs.GetString(AntialiasingKey, "None");
        _vSync = PlayerPrefs.GetInt(VSyncKey, 1) == 1;

        _masterVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(MasterVolumeKey, 1f));
        _musicVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(MusicVolumeKey, 1f));
        _sfxVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(SfxVolumeKey, 1f));
        _uiVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(UiVolumeKey, 1f));
        _muteWhenUnfocused = PlayerPrefs.GetInt(MuteWhenUnfocusedKey, 0) == 1;

        _animationSpeed = Mathf.Max(MinAnimationSpeed, PlayerPrefs.GetFloat(AnimationSpeedKey, 1f));
        _autoEndTurn = PlayerPrefs.GetInt(AutoEndTurnKey, 0) == 1;

        _disableScreenShake = PlayerPrefs.GetInt(DisableScreenShakeKey, 0) == 1;

        _loaded = true;
    }

    // ---------------------------------------------------------------- Video

    public static void SetScreenMode(string value)
    {
        EnsureLoaded();
        if (_screenMode == value)
            return;

        _screenMode = value;
        PlayerPrefs.SetString(ScreenModeKey, value);
        PlayerPrefs.Save();
        ApplyResolution();
    }

    public static void SetResolution(string value)
    {
        EnsureLoaded();
        if (_resolution == value)
            return;

        _resolution = value;
        PlayerPrefs.SetString(ResolutionKey, value);
        PlayerPrefs.Save();
        ApplyResolution();
    }

    public static void SetDisplay(int value)
    {
        EnsureLoaded();
        if (_display == value)
            return;

        _display = value;
        PlayerPrefs.SetInt(DisplayKey, value);
        PlayerPrefs.Save();
        ApplyWindow();
    }

    public static void SetFpsLimit(string value)
    {
        EnsureLoaded();
        if (_fpsLimit == value)
            return;

        _fpsLimit = value;
        PlayerPrefs.SetString(FpsLimitKey, value);
        PlayerPrefs.Save();
        ApplyFrameRate();
    }

    public static void SetAntialiasing(string value)
    {
        EnsureLoaded();
        if (_antialiasing == value)
            return;

        _antialiasing = value;
        PlayerPrefs.SetString(AntialiasingKey, value);
        PlayerPrefs.Save();
        ApplyAntialiasing();
    }

    public static void SetVSync(bool value)
    {
        EnsureLoaded();
        if (_vSync == value)
            return;

        _vSync = value;
        PlayerPrefs.SetInt(VSyncKey, value ? 1 : 0);
        PlayerPrefs.Save();
        ApplyFrameRate();
    }

    /// <summary>The connected displays, in the same order the Display setting indexes them.</summary>
    public static IReadOnlyList<DisplayInfo> GetDisplays()
    {
        _displays.Clear();
        UnityEngine.Device.Screen.GetDisplayLayout(_displays);
        return _displays;
    }

    private static void ApplyWindow()
    {
        IReadOnlyList<DisplayInfo> displays = GetDisplays();
        int display = ClampDisplay(_display, displays.Count);

        if (display >= 0 && !IsMainWindowOn(displays[display]))
        {
            AsyncOperation move = UnityEngine.Device.Screen.MoveMainWindowTo(displays[display], Vector2Int.zero);
            if (move != null && !move.isDone)
            {
                // Set the resolution once the window has landed on the new display.
                move.completed += _ => ApplyResolution();
                return;
            }
        }

        ApplyResolution();
    }

    private static void ApplyResolution()
    {
        FullScreenMode mode = ParseScreenMode(_screenMode);

        if (!TryGetTargetResolution(mode, out int width, out int height))
            return;

        if (UnityEngine.Device.Screen.fullScreenMode == mode &&
            UnityEngine.Device.Screen.width == width &&
            UnityEngine.Device.Screen.height == height)
            return;

        UnityEngine.Device.Screen.SetResolution(width, height, mode);
    }

    private static void ApplyFrameRate()
    {
        QualitySettings.vSyncCount = _vSync ? 1 : 0;

        if (_vSync)
            Application.targetFrameRate = -1;
        else if (int.TryParse(_fpsLimit, out int fpsLimit))
            Application.targetFrameRate = fpsLimit;
    }

    private static void ApplyAntialiasing()
    {
        switch (_antialiasing)
        {
            case "None": QualitySettings.antiAliasing = 0; break;
            case "2x": QualitySettings.antiAliasing = 2; break;
            case "4x": QualitySettings.antiAliasing = 4; break;
            case "8x": QualitySettings.antiAliasing = 8; break;
        }
    }

    private static FullScreenMode ParseScreenMode(string screenMode)
    {
        switch (screenMode)
        {
            case "Fullscreen": return FullScreenMode.ExclusiveFullScreen;
            case "Borderless Fullscreen": return FullScreenMode.FullScreenWindow;
            default: return FullScreenMode.Windowed;
        }
    }

    private static bool TryGetTargetResolution(FullScreenMode mode, out int width, out int height)
    {
        width = 0;
        height = 0;

        if (mode == FullScreenMode.FullScreenWindow)
        {
            IReadOnlyList<DisplayInfo> displays = GetDisplays();
            int display = ClampDisplay(_display, displays.Count);
            if (display >= 0)
            {
                width = displays[display].width;
                height = displays[display].height;
                return true;
            }
        }

        string[] split = _resolution.Split('x');
        if (split.Length != 2 ||
            !int.TryParse(split[0], out width) ||
            !int.TryParse(split[1], out height))
            return false;

        return width > 0 && height > 0;
    }

    private static int ClampDisplay(int display, int displayCount)
    {
        return displayCount == 0 ? -1 : Mathf.Clamp(display, 0, displayCount - 1);
    }

    private static bool IsMainWindowOn(DisplayInfo display)
    {
        DisplayInfo current = UnityEngine.Device.Screen.mainWindowDisplayInfo;
        return current.name == display.name &&
               current.width == display.width &&
               current.height == display.height &&
               current.workArea.Equals(display.workArea);
    }

    // ---------------------------------------------------------------- Audio

    /// <summary>
    /// Hands over the mixer the volume settings drive. The settings screen in every scene calls
    /// this, but volumes are only pushed the first time a given mixer is seen; holding it here
    /// also keeps it loaded across scene changes so the values stick.
    /// </summary>
    public static void RegisterAudioMixer(AudioMixer mixer, string masterParameter, string musicParameter,
        string sfxParameter, string uiParameter)
    {
        EnsureLoaded();
        if (mixer == null || mixer == _mixer)
            return;

        _mixer = mixer;
        _masterParameter = masterParameter;
        _musicParameter = musicParameter;
        _sfxParameter = sfxParameter;
        _uiParameter = uiParameter;

        ApplyMixerVolume(_masterParameter, _masterVolume);
        ApplyMixerVolume(_musicParameter, _musicVolume);
        ApplyMixerVolume(_sfxParameter, _sfxVolume);
        ApplyMixerVolume(_uiParameter, _uiVolume);
    }

    public static void SetMasterVolume(float value)
    {
        EnsureLoaded();
        _masterVolume = SaveVolume(MasterVolumeKey, value);
        ApplyMixerVolume(_masterParameter, _masterVolume);
    }

    public static void SetMusicVolume(float value)
    {
        EnsureLoaded();
        _musicVolume = SaveVolume(MusicVolumeKey, value);
        ApplyMixerVolume(_musicParameter, _musicVolume);
    }

    public static void SetSfxVolume(float value)
    {
        EnsureLoaded();
        _sfxVolume = SaveVolume(SfxVolumeKey, value);
        ApplyMixerVolume(_sfxParameter, _sfxVolume);
    }

    public static void SetUiVolume(float value)
    {
        EnsureLoaded();
        _uiVolume = SaveVolume(UiVolumeKey, value);
        ApplyMixerVolume(_uiParameter, _uiVolume);
    }

    public static void SetMuteWhenUnfocused(bool value)
    {
        EnsureLoaded();
        _muteWhenUnfocused = value;
        PlayerPrefs.SetInt(MuteWhenUnfocusedKey, value ? 1 : 0);
        PlayerPrefs.Save();
        ApplyFocusMute();
    }

    private static float SaveVolume(string key, float value)
    {
        value = Mathf.Clamp01(value);
        PlayerPrefs.SetFloat(key, value);
        PlayerPrefs.Save();
        return value;
    }

    private static void ApplyMixerVolume(string parameter, float value)
    {
        if (_mixer == null || string.IsNullOrWhiteSpace(parameter))
            return;

        _mixer.SetFloat(parameter, value <= 0f ? -80f : Mathf.Log10(value) * 20f);
    }

    private static void OnFocusChanged(bool hasFocus)
    {
        _hasFocus = hasFocus;
        ApplyFocusMute();
    }

    private static void ApplyFocusMute()
    {
        AudioListener.volume = _muteWhenUnfocused && !_hasFocus ? 0f : 1f;
    }

    // ---------------------------------------------------------------- Gameplay

    public static void SetAnimationSpeed(float value)
    {
        EnsureLoaded();
        _animationSpeed = Mathf.Max(MinAnimationSpeed, value);
        PlayerPrefs.SetFloat(AnimationSpeedKey, _animationSpeed);
        PlayerPrefs.Save();
    }

    public static void SetAutoEndTurn(bool value)
    {
        EnsureLoaded();
        _autoEndTurn = value;
        PlayerPrefs.SetInt(AutoEndTurnKey, value ? 1 : 0);
        PlayerPrefs.Save();
    }

    // ---------------------------------------------------------------- Accessibility

    public static void SetDisableScreenShake(bool value)
    {
        EnsureLoaded();
        _disableScreenShake = value;
        PlayerPrefs.SetInt(DisableScreenShakeKey, value ? 1 : 0);
        PlayerPrefs.Save();

        if (value && ScreenShake.Instance != null)
            ScreenShake.Instance.StopShake();
    }
}
