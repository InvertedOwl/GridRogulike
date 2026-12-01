using System.Collections;
using Spine.Unity;
using StateManager;
using UnityEngine;
using UnityEngine.UI;
using Util;

public class IntroCutsceneManager : MonoBehaviour
{
    private static readonly Vector3 HiddenPosition = new Vector3(0, -50, 0);

    [Header("Cutscene Objects")]
    [SerializeField] private EaseColor easeColor;
    [SerializeField] private EasePosition contentEasePosition;
    [SerializeField] private SkeletonAnimation skeletonAnimation;

    // The cutscene is a world object, so it can't stop UI clicks by itself. This invisible
    // overlay sits above every canvas while the cutscene is up and swallows UI clicks and hovers.
    private GameObject _uiBlocker;
    private Coroutine _removeBlockerRoutine;

    void Awake()
    {
        if (GameStateManager.GameLoaded == true)
        {
            transform.position = HiddenPosition;
        }
        else
        {
            CreateUiBlocker();
            StartCoroutine(PlayCutscene());
        }
    }

    IEnumerator PlayCutscene()
    {
        yield return new WaitForSeconds(0.5f);
        skeletonAnimation.AnimationState.SetAnimation(0, "invert", false);
        yield return new WaitForSeconds(1.5f);
        easeColor.SendToColor(new Color(0, 0, 0, 0));
        contentEasePosition.SendToLocation(HiddenPosition);
        yield return new WaitForSeconds(0.5f);
        Hide();
    }

    private void OnMouseDown()
    {
        Hide();
    }

    private void Hide()
    {
        transform.position = HiddenPosition;

        if (_uiBlocker != null && _removeBlockerRoutine == null)
            _removeBlockerRoutine = StartCoroutine(RemoveUiBlockerOnRelease());
    }

    // The click that skips the cutscene is still held down at this point. Keep blocking until
    // it's released so neither the press nor the release can land on a button underneath.
    private IEnumerator RemoveUiBlockerOnRelease()
    {
        while (Input.GetMouseButton(0) || Input.GetMouseButton(1) || Input.GetMouseButton(2))
            yield return null;

        Destroy(_uiBlocker);
        _uiBlocker = null;
    }

    private void CreateUiBlocker()
    {
        _uiBlocker = new GameObject("Intro Cutscene UI Blocker", typeof(Canvas), typeof(GraphicRaycaster));
        Canvas canvas = _uiBlocker.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = short.MaxValue;

        GameObject fill = new GameObject("Blocker", typeof(RectTransform), typeof(Image));
        RectTransform rect = fill.GetComponent<RectTransform>();
        rect.SetParent(_uiBlocker.transform, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;

        Image image = fill.GetComponent<Image>();
        image.color = Color.clear;
        image.raycastTarget = true;
    }

    private void OnDestroy()
    {
        if (_uiBlocker != null)
            Destroy(_uiBlocker);
    }
}
