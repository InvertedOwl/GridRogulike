using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Accessibility tab of the settings screen. It only shows <see cref="GameSettings"/> and
/// passes the player's changes to it.
/// </summary>
public class AccessibilityNavSettings : MonoBehaviour
{
    public Toggle DisableScreenShakeToggle;

    public void Start()
    {
        RefreshFromSettings();
    }

    public void RefreshFromSettings()
    {
        if (DisableScreenShakeToggle != null)
            DisableScreenShakeToggle.SetIsOnWithoutNotify(GameSettings.DisableScreenShake);
    }

    public void SetDisableScreenShake()
    {
        if (DisableScreenShakeToggle != null)
            GameSettings.SetDisableScreenShake(DisableScreenShakeToggle.isOn);
    }
}
