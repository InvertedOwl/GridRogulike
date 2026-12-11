using Serializer;
using UnityEngine;

public class MainMenu : MonoBehaviour
{
    public EaseScale fadeScale;

    public GameObject SaveExists;
    public GameObject SaveDoesntExist;
    
    public void Start()
    {
        UpdateMainMenu();

        // Load everything a run needs while the player is on the menu, so Start doesn't sit loading.
        RunPreloader.Begin();
    }

    public void AbandonRun()
    {
        DeleteSave();
        UpdateMainMenu();
    }
    
    public void DeleteSave()
    {
        SaveGameObject.DeleteSaveFiles();
        StaticResetManager.ResetRunStatics();
    }

    public void UpdateMainMenu()
    {
        bool saveExists = SaveGameObject.HasValidSave();

        SetMenuGroupVisible(SaveExists, saveExists);
        SetMenuGroupVisible(SaveDoesntExist, !saveExists);
    }

    private void SetMenuGroupVisible(GameObject group, bool isVisible)
    {
        if (group == null)
            return;

        group.SetActive(true);

        CanvasGroup canvasGroup = group.GetComponent<CanvasGroup>();
        if (canvasGroup == null)
            canvasGroup = group.AddComponent<CanvasGroup>();

        canvasGroup.alpha = isVisible ? 1f : 0f;
        canvasGroup.interactable = isVisible;
        canvasGroup.blocksRaycasts = isVisible;
    }
    
    public void StartRun()
    {
        StaticResetManager.ResetRunStatics();
        // TEMP just send to run
        fadeScale.SetScale(new Vector3(1, 1, 1), RunPreloader.Enter);
    }

    public void QuitGame()
    {
        Application.Quit();
    }
}
