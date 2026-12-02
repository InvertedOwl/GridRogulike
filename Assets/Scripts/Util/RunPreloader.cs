using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Loads the Run scene in the background from the moment the main menu opens, so starting a run only
/// has to switch to it. Everything a run uses (cards, enemies, sounds, effects) hangs off that scene, so
/// all of it loads while the player is still on the menu instead of after they press Start.
/// </summary>
public static class RunPreloader
{
    private const string RunScene = "Scenes/Run";

    private static AsyncOperation _load;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        _load = null;
    }

    /// <summary>Starts loading the run behind the menu. Does nothing if it's already loading.</summary>
    public static void Begin()
    {
        if (_load != null)
            return;

        _load = SceneManager.LoadSceneAsync(RunScene, LoadSceneMode.Single);
        if (_load == null)
            return;

        // Hold the switch until the player starts a run. Unity stops this load at 90% until then: that's
        // everything loaded, with only waking the scene's objects left.
        _load.allowSceneActivation = false;
        _load.completed += _ =>
        {
            _load = null;
            Application.backgroundLoadingPriority = ThreadPriority.Normal;
        };

        // Load gently so the menu stays smooth while it happens.
        Application.backgroundLoadingPriority = ThreadPriority.BelowNormal;
    }

    /// <summary>
    /// Switches to the run: at once if it finished loading, otherwise as soon as it does, loading
    /// flat out from now on. Safe to call more than once.
    /// </summary>
    public static void Enter()
    {
        Begin();
        if (_load == null)
        {
            SceneManager.LoadScene(RunScene);
            return;
        }

        Application.backgroundLoadingPriority = ThreadPriority.High;
        _load.allowSceneActivation = true;
    }
}
