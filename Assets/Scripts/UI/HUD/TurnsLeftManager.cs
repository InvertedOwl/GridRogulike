using TMPro;
using UnityEngine;

/// <summary>
/// The fight HUD's countdown to the encounter's next timed spawn (see StateManager.Combat.TimedSpawns). It counts
/// the current turn, so 1 means they arrive once this turn is over.
/// </summary>
public class TurnsLeftManager : MonoBehaviour
{
    [SerializeField] private TextMeshProUGUI text;

    [SerializeField] private Color baseColor;
    [SerializeField] private Color warningColor;

    /// <summary>Shows the turns until the next spawn, or hides the countdown when null (the encounter has none).</summary>
    public void ShowTurnsUntilNextSpawn(int? turns)
    {
        text.gameObject.SetActive(turns.HasValue);
        if (turns.HasValue)
            text.text = turns.Value.ToString();
    }
}
