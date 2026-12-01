using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Gameplay tab of the settings screen. It only shows <see cref="GameSettings"/> and passes the
/// player's changes to it. Game code reads GameSettings.AnimationSpeed / AutoEndTurn directly.
/// </summary>
public class GameplayNavSettings : MonoBehaviour
{
    public Slider Speed;
    public Toggle autoendturn;

    public void Start()
    {
        RefreshFromSettings();
    }

    public void RefreshFromSettings()
    {
        if (Speed != null)
            Speed.SetValueWithoutNotify(GameSettings.AnimationSpeed);
        if (autoendturn != null)
            autoendturn.SetIsOnWithoutNotify(GameSettings.AutoEndTurn);
    }

    public void ChangeSliderSpeed()
    {
        if (Speed != null)
            GameSettings.SetAnimationSpeed(Speed.value);
    }

    public void ChangeAutoEndTurn()
    {
        if (autoendturn != null)
            GameSettings.SetAutoEndTurn(autoendturn.isOn);
    }
}
