using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using StateManager;

public class ZoomCamera : MonoBehaviour
{
    public Camera targetCamera;
    public Transform zoomTransform;
    public float zoomSpeed = 2f;
    public float zoomEaseSpeed = 10f;
    public float minMoveDistance = -5f;
    public float maxMoveDistance = 5f;
    public bool requireMouseOnScreen = true;

    private float _currentMoveDistance;
    private float _targetMoveDistance;
    private Vector3 _currentWorldOffset;
    // Local position at zoom 0. Zoom moves along the line from here toward the camera anchor.
    private Vector3 _zoomBaseLocalPosition;
    private readonly List<RaycastResult> _uiRaycastResults = new();

    public Transform ZoomTransform
    {
        get
        {
            ResolveReferences();
            return zoomTransform;
        }
    }

    // 0 at the default zoom (or zoomed in), rising smoothly to 1 when zoomed all the way out.
    public float ZoomOutAmount => minMoveDistance < 0f
        ? Mathf.Clamp01(_currentMoveDistance / minMoveDistance)
        : 0f;

    public Vector3 CurrentWorldOffset
    {
        get
        {
            ResolveReferences();
            return zoomTransform != null ? _currentWorldOffset : Vector3.zero;
        }
    }

    private void Awake()
    {
        ResolveReferences();
        if (zoomTransform != null)
            _zoomBaseLocalPosition = zoomTransform.localPosition;
    }

    private void Update()
    {
        ResolveReferences();

        if (!IsCameraInputAllowed())
        {
            return;
        }

        float scroll = GetScroll();
        if (Mathf.Approximately(scroll, 0f))
        {
            return;
        }

        if (IsPointerBlocked())
        {
            return;
        }

        SetZoomTarget(scroll);
    }

    /// <summary>
    /// Whether the mouse is somewhere the camera controls (zoom, pan) should leave alone: off screen, over UI,
    /// or with the deck view open.
    /// </summary>
    public bool IsPointerBlocked()
    {
        if (requireMouseOnScreen && !IsMouseOnScreen())
        {
            return true;
        }

        return ShouldIgnoreScroll();
    }

    private void LateUpdate()
    {
        ResolveReferences();
        EaseZoom();
    }

    private void SetZoomTarget(float scroll)
    {
        if (zoomTransform == null)
        {
            return;
        }

        _targetMoveDistance = Mathf.Clamp(_targetMoveDistance + scroll * zoomSpeed, minMoveDistance, maxMoveDistance);
    }

    private void ResolveReferences()
    {
        if (targetCamera == null)
        {
            targetCamera = GetComponent<Camera>();

            if (targetCamera == null)
                targetCamera = GetComponentInChildren<Camera>();

            if (targetCamera == null)
                targetCamera = GetComponentInParent<Camera>();

            if (targetCamera == null)
                targetCamera = Camera.main;
        }

        if (zoomTransform == null)
        {
            zoomTransform = targetCamera != null ? targetCamera.transform : transform;
        }
    }

    private void EaseZoom()
    {
        if (zoomTransform == null)
            return;

        float nextMoveDistance = Mathf.Lerp(_currentMoveDistance, _targetMoveDistance, GetEaseT());

        if (Mathf.Abs(nextMoveDistance - _targetMoveDistance) < 0.001f)
            nextMoveDistance = _targetMoveDistance;

        ApplyZoomDelta(nextMoveDistance - _currentMoveDistance);
        _currentMoveDistance = nextMoveDistance;
    }

    // Moves in the parent's local space by nudging, not by setting the position, so ScreenShake's
    // offset on the same transform is left alone.
    private void ApplyZoomDelta(float delta)
    {
        if (Mathf.Approximately(delta, 0f))
            return;

        Vector3 localDelta = GetZoomDirectionLocal() * delta;
        zoomTransform.localPosition += localDelta;
        _currentWorldOffset += zoomTransform.parent != null
            ? zoomTransform.parent.TransformVector(localDelta)
            : localDelta;
    }

    // A fixed line: from the zoom-0 position toward the camera anchor (where the follow keeps its
    // focus). Aiming at the moving focus itself made each step slightly sideways while the camera
    // rig caught up, and those sideways bits added up into a slow drift.
    private Vector3 GetZoomDirectionLocal()
    {
        Vector3 forward = zoomTransform.localRotation * Vector3.forward;
        if (!TryGetZoomAnchorWorldPosition(out Vector3 anchorWorld))
            return forward;

        Vector3 anchorLocal = zoomTransform.parent != null
            ? zoomTransform.parent.InverseTransformPoint(anchorWorld)
            : anchorWorld;
        Vector3 direction = anchorLocal - _zoomBaseLocalPosition;
        return direction.sqrMagnitude > 0.001f ? direction.normalized : forward;
    }

    private bool TryGetZoomAnchorWorldPosition(out Vector3 anchorPosition)
    {
        anchorPosition = Vector3.zero;

        PlayingState playingState = GameStateManager.Instance != null
            ? GameStateManager.Instance.GetCurrent<PlayingState>()
            : null;

        return playingState != null && playingState.CombatCamera.TryGetAnchorWorldPosition(out anchorPosition);
    }

    private float GetEaseT()
    {
        return 1f - Mathf.Exp(-zoomEaseSpeed * Time.deltaTime);
    }

    private float GetScroll()
    {
        float scroll = Input.mouseScrollDelta.y;

        if (Mathf.Approximately(scroll, 0f))
            scroll = Input.GetAxis("Mouse ScrollWheel");

        return scroll;
    }

    private bool IsMouseOnScreen()
    {
        Vector3 mousePosition = Input.mousePosition;
        return mousePosition.x >= 0f &&
               mousePosition.y >= 0f &&
               mousePosition.x <= Screen.width &&
               mousePosition.y <= Screen.height;
    }

    private bool IsCameraInputAllowed()
    {
        return GameStateManager.Instance != null &&
               GameStateManager.Instance.IsCurrent<PlayingState>();
    }

    private bool ShouldIgnoreScroll()
    {
        if (DeckView.Instance != null && DeckView.Instance.IsOpen)
        {
            return true;
        }

        return IsPointerOverBlockingUi();
    }

    private bool IsPointerOverBlockingUi()
    {
        if (EventSystem.current == null)
            return false;

        _uiRaycastResults.Clear();
        PointerEventData pointerData = new PointerEventData(EventSystem.current)
        {
            position = Input.mousePosition
        };

        EventSystem.current.RaycastAll(pointerData, _uiRaycastResults);

        foreach (RaycastResult result in _uiRaycastResults)
        {
            if (result.gameObject != null && result.gameObject.GetComponentInParent<Canvas>() != null)
                return true;
        }

        return false;
    }

    private void OnValidate()
    {
        if (maxMoveDistance < minMoveDistance)
            maxMoveDistance = minMoveDistance;

        if (zoomEaseSpeed < 0f)
            zoomEaseSpeed = 0f;
    }
}
