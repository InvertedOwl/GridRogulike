using UnityEngine.Audio;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Audio tab of the settings screen. It only shows <see cref="GameSettings"/> and passes the
/// player's changes to it. The mixer reference lives here because GameSettings has no assets
/// of its own; it is handed over once and GameSettings ignores it on later scene loads.
/// </summary>
public class AudioNavSettings : MonoBehaviour
{
    [Header("Mixer")]
    public AudioMixer AudioMixer;
    public string MasterVolumeParameter = "MasterVolume";
    public string MusicVolumeParameter = "MusicVolume";
    public string SfxVolumeParameter = "SFXVolume";
    public string UiVolumeParameter = "UIVolume";

    [Header("Controls")]
    public Slider MasterVolume;
    public Slider MusicVolume;
    public Slider SfxVolume;
    public Slider UiVolume;
    public Toggle MuteWhenUnfocused;

    // AudioMixer.SetFloat is ignored in Awake, so the mixer is handed over in Start.
    public void Start()
    {
        GameSettings.RegisterAudioMixer(AudioMixer, MasterVolumeParameter, MusicVolumeParameter,
            SfxVolumeParameter, UiVolumeParameter);
        RefreshFromSettings();
    }

    public void RefreshFromSettings()
    {
        SetSliderWithoutNotify(MasterVolume, GameSettings.MasterVolume);
        SetSliderWithoutNotify(MusicVolume, GameSettings.MusicVolume);
        SetSliderWithoutNotify(SfxVolume, GameSettings.SfxVolume);
        SetSliderWithoutNotify(UiVolume, GameSettings.UiVolume);

        if (MuteWhenUnfocused != null)
            MuteWhenUnfocused.SetIsOnWithoutNotify(GameSettings.MuteWhenUnfocused);
    }

    public void SetMasterVolume()
    {
        if (MasterVolume != null)
            GameSettings.SetMasterVolume(MasterVolume.value);
    }

    public void SetMusicVolume()
    {
        if (MusicVolume != null)
            GameSettings.SetMusicVolume(MusicVolume.value);
    }

    public void SetSfxVolume()
    {
        if (SfxVolume != null)
            GameSettings.SetSfxVolume(SfxVolume.value);
    }

    public void SetSFXVolume()
    {
        SetSfxVolume();
    }

    public void SetUiVolume()
    {
        if (UiVolume != null)
            GameSettings.SetUiVolume(UiVolume.value);
    }

    public void SetUIVolume()
    {
        SetUiVolume();
    }

    public void SetMuteWhenUnfocused()
    {
        if (MuteWhenUnfocused != null)
            GameSettings.SetMuteWhenUnfocused(MuteWhenUnfocused.isOn);
    }

    private static void SetSliderWithoutNotify(Slider slider, float value)
    {
        if (slider != null)
            slider.SetValueWithoutNotify(value);
    }
}
