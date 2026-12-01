using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Video tab of the settings screen. It only shows <see cref="GameSettings"/> and passes the
/// player's changes to it; GameSettings applies them, so loading a scene changes nothing.
/// </summary>
public class VideoNavSettings : MonoBehaviour
{
    public TMP_Dropdown Screen;
    public TMP_Dropdown Resolution;
    public TMP_Dropdown Display;
    public TMP_Dropdown FPSLimit;
    public TMP_Dropdown Antialiasing;
    public Toggle VSync;

    public void Start()
    {
        PopulateDisplayDropdown();
        RefreshFromSettings();
    }

    public void RefreshFromSettings()
    {
        SetDropdownString(Screen, GameSettings.ScreenMode);
        SetDropdownString(Resolution, GameSettings.Resolution);
        SetDropdownInt(Display, GameSettings.Display);
        SetDropdownString(FPSLimit, GameSettings.FpsLimit);
        SetDropdownString(Antialiasing, GameSettings.Antialiasing);
        VSync.SetIsOnWithoutNotify(GameSettings.VSync);

        RefreshInteractable();
    }

    private void PopulateDisplayDropdown()
    {
        IReadOnlyList<DisplayInfo> displays = GameSettings.GetDisplays();
        List<string> options = new List<string>();

        for (int i = 0; i < displays.Count; i++)
        {
            DisplayInfo display = displays[i];

            string name = string.IsNullOrEmpty(display.name)
                ? $"Monitor {i + 1}"
                : display.name;

            options.Add($"{name} - {display.width}x{display.height}");
        }

        Display.ClearOptions();
        Display.AddOptions(options);
        Display.RefreshShownValue();
    }

    private void RefreshInteractable()
    {
        if (Resolution != null)
            Resolution.interactable = !GameSettings.IsBorderlessFullscreen;
        if (FPSLimit != null)
            FPSLimit.interactable = !GameSettings.VSync;
    }

    public void SetDropdownString(TMP_Dropdown dropdown, string str)
    {
        int index = dropdown.options.FindIndex(option => option.text == str);
        dropdown.SetValueWithoutNotify(index >= 0 ? index : 0);
        dropdown.RefreshShownValue();
    }

    public void SetDropdownInt(TMP_Dropdown dropdown, int index)
    {
        dropdown.SetValueWithoutNotify(index >= 0 && index < dropdown.options.Count ? index : 0);
        dropdown.RefreshShownValue();
    }

    public void SetScreen()
    {
        GameSettings.SetScreenMode(Screen.options[Screen.value].text);
        RefreshInteractable();
    }

    public void SetResolution()
    {
        GameSettings.SetResolution(Resolution.options[Resolution.value].text);
    }

    public void SetDisplay()
    {
        GameSettings.SetDisplay(Display.value);
    }

    public void SetFPSLimit()
    {
        GameSettings.SetFpsLimit(FPSLimit.options[FPSLimit.value].text);
    }

    public void SetAntialiasing()
    {
        GameSettings.SetAntialiasing(Antialiasing.options[Antialiasing.value].text);
    }

    public void SetVSync()
    {
        GameSettings.SetVSync(VSync.isOn);
        RefreshInteractable();
    }
}
