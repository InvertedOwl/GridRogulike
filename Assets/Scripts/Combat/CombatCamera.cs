using System;
using Entities;
using Grid;
using UnityEngine;
using UnityEngine.EventSystems;
using Util;

namespace StateManager.Combat
{
    /// <summary>
    /// Moves the camera rig to follow one entity during a fight (whoever is taking their turn, or one the
    /// player right-clicked), and lights the selection circle on that entity's tile. Dragging with the right
    /// mouse button pans away from that entity until the camera moves on to another one.
    /// </summary>
    public class CombatCamera
    {
        // How many hexes away from its tile a sprite can be and still have the camera follow it there.
        private const float MaxFollowedSlideHexes = 6f;
        // How far the mouse has to move with the right button held before it pans instead of clicking, when
        // there's no EventSystem to ask.
        private const float DefaultPanThresholdPixels = 10f;
        // How far past the board's outermost tiles the camera can be panned, in hexes.
        private const float PanMarginHexes = 1.5f;

        private readonly float _followSpeed;
        private readonly float _resetDuration;
        private readonly Func<AbstractEntity> _fallbackFocus;
        private Transform _rig;
        private ZoomCamera _zoomCamera;

        private Vector3 _resetPosition;
        private bool _hasResetPosition;
        // Where hex (0, 0) is in the world; the scene camera is framed on it.
        private Vector3 _worldOrigin;
        // The world distance between neighboring hexes.
        private float _hexWorldSpacing;
        private bool _following;
        private GameObject _selectedHexCircle;

        // The board's plane, which mouse rays are dropped onto to pan.
        private Plane _boardPlane = new Plane(Vector3.forward, Vector3.zero);
        // How far the player has dragged the camera away from the focus, and how far it has eased so far. Both
        // are cleared whenever the focus changes.
        private Vector3 _panTargetOffset;
        private Vector3 _panOffset;
        private readonly float _panSmoothSpeed;
        // The right button went down over the board (not over UI), so moving it may pan.
        private bool _rightPressOverBoard;
        private bool _panning;
        private Vector2 _rightPressMousePosition;
        private Vector2 _lastPanMousePosition;
        // The area the camera's focus can be panned around in: the board's tiles plus a margin.
        private Vector2 _panMin;
        private Vector2 _panMax;

        /// <summary>The entity the camera follows. Falls back to <c>fallbackFocus</c> once it's destroyed.</summary>
        public AbstractEntity Focus { get; private set; }

        /// <summary>
        /// Whether the right button's latest press dragged the camera. It stays set after the release, until the
        /// next press, so a right-click handled on release can tell a click from the end of a pan.
        /// </summary>
        public bool RightPressPanned { get; private set; }

        public CombatCamera(Transform rig, ZoomCamera zoomCamera, float followSpeed, float resetDuration,
            float panSmoothSpeed, Func<AbstractEntity> fallbackFocus)
        {
            _rig = rig;
            _zoomCamera = zoomCamera;
            _followSpeed = followSpeed;
            _resetDuration = resetDuration;
            _panSmoothSpeed = panSmoothSpeed;
            _fallbackFocus = fallbackFocus;
        }

        /// <summary>
        /// Follows an entity (null for none) and moves the selection circle to its tile. Drops any pan, so the
        /// camera centers on it.
        /// </summary>
        public void Follow(AbstractEntity entity)
        {
            Focus = entity;
            _panTargetOffset = Vector3.zero;
            _panOffset = Vector3.zero;
            RefreshSelectionCircle();
        }

        /// <summary>Pans the camera while the right mouse button is dragged over the board. Call every frame.</summary>
        public void UpdatePanInput()
        {
            if (Input.GetMouseButtonDown(1))
            {
                RightPressPanned = false;
                _panning = false;
                _rightPressOverBoard = _following && _rig != null && !IsPointerBlocked();
                _rightPressMousePosition = Input.mousePosition;
                _lastPanMousePosition = _rightPressMousePosition;
            }

            if (!_rightPressOverBoard)
                return;

            if (!Input.GetMouseButton(1))
            {
                _rightPressOverBoard = false;
                _panning = false;
                return;
            }

            Vector2 mousePosition = Input.mousePosition;
            if (!_panning)
            {
                // Small wobbles during a right-click stay a click.
                float threshold = GetPanThresholdPixels();
                if ((mousePosition - _rightPressMousePosition).sqrMagnitude < threshold * threshold)
                    return;

                _panning = true;
                RightPressPanned = true;
                UpdatePanBounds();
            }

            PanByMouse(_lastPanMousePosition, mousePosition);
            _lastPanMousePosition = mousePosition;
        }

        // Sets where the pan is headed: far enough that the spot grabbed ends up under the mouse once the camera
        // catches up. Both points are dropped onto the board with the camera as it is now, so the camera still
        // easing behind the mouse doesn't skew the pan.
        private void PanByMouse(Vector2 fromScreen, Vector2 toScreen)
        {
            Camera camera = GetCamera();
            if (camera == null ||
                !TryGetBoardPoint(camera, fromScreen, out Vector3 fromWorld) ||
                !TryGetBoardPoint(camera, toScreen, out Vector3 toWorld))
            {
                return;
            }

            Vector3 delta = fromWorld - toWorld;
            Vector3 focus = GetFocusWorldPosition();
            Vector3 panned = focus + _panTargetOffset + delta;
            _panTargetOffset = new Vector3(
                Mathf.Clamp(panned.x, _panMin.x, _panMax.x) - focus.x,
                Mathf.Clamp(panned.y, _panMin.y, _panMax.y) - focus.y,
                0f);
        }

        // Eases the pan toward where it was dragged, moving the rig by each step directly. Going through the follow
        // ease instead would tie the pan's feel to the animation speed setting and stack a second lag on top.
        private void EasePan()
        {
            Vector3 next = _panSmoothSpeed <= 0f
                ? _panTargetOffset
                : Vector3.Lerp(_panOffset, _panTargetOffset, 1f - Mathf.Exp(-_panSmoothSpeed * Time.unscaledDeltaTime));

            if ((next - _panTargetOffset).sqrMagnitude < 0.000001f)
                next = _panTargetOffset;

            _rig.position += next - _panOffset;
            _panOffset = next;
        }

        private bool TryGetBoardPoint(Camera camera, Vector2 screenPosition, out Vector3 point)
        {
            Ray ray = camera.ScreenPointToRay(screenPosition);
            if (_boardPlane.Raycast(ray, out float distance))
            {
                point = ray.GetPoint(distance);
                return true;
            }

            point = default;
            return false;
        }

        private void UpdatePanBounds()
        {
            _panMin = _panMax = _worldOrigin;
            bool any = false;
            if (HexGridManager.Instance != null)
            {
                foreach (GameObject hexObject in HexGridManager.Instance._hexObjects.Values)
                {
                    if (hexObject == null)
                        continue;

                    Vector2 position = hexObject.transform.position;
                    _panMin = any ? Vector2.Min(_panMin, position) : position;
                    _panMax = any ? Vector2.Max(_panMax, position) : position;
                    any = true;
                }
            }

            Vector2 margin = Vector2.one * (PanMarginHexes * _hexWorldSpacing);
            _panMin -= margin;
            _panMax += margin;
        }

        private bool IsPointerBlocked()
        {
            ResolveZoomCamera();
            if (_zoomCamera != null)
                return _zoomCamera.IsPointerBlocked();

            Vector3 mousePosition = Input.mousePosition;
            return mousePosition.x < 0f || mousePosition.y < 0f ||
                   mousePosition.x > Screen.width || mousePosition.y > Screen.height;
        }

        private Camera GetCamera()
        {
            ResolveZoomCamera();
            return _zoomCamera != null && _zoomCamera.targetCamera != null ? _zoomCamera.targetCamera : Camera.main;
        }

        private static float GetPanThresholdPixels()
        {
            EventSystem eventSystem = EventSystem.current;
            return eventSystem != null ? eventSystem.pixelDragThreshold : DefaultPanThresholdPixels;
        }

        private void StopPanning()
        {
            _panTargetOffset = Vector3.zero;
            _panOffset = Vector3.zero;
            _rightPressOverBoard = false;
            _panning = false;
        }

        public void HideAllSelectionCircles()
        {
            _selectedHexCircle = null;
            foreach (GameObject hexObject in HexGridManager.Instance._hexObjects.Values)
            {
                GOList list = hexObject != null ? hexObject.GetComponent<GOList>() : null;
                if (list != null && list.TryGetValue("CircleThing", out GameObject circle) && circle != null)
                    circle.SetActive(false);
            }
        }

        // Call after everything has moved this frame: it reads the followed entity's final tile.
        public void RefreshSelectionCircle()
        {
            GameObject nextCircle = null;
            if (Focus != null && Focus.Health > 0 &&
                HexGridManager.Instance != null &&
                HexGridManager.Instance._hexObjects.TryGetValue(Focus.positionRowCol, out GameObject hex) &&
                hex != null)
            {
                GOList list = hex.GetComponent<GOList>();
                if (list != null)
                    list.TryGetValue("CircleThing", out nextCircle);
            }

            if (_selectedHexCircle == nextCircle)
                return;

            if (_selectedHexCircle != null)
                _selectedHexCircle.SetActive(false);

            _selectedHexCircle = nextCircle;
            if (_selectedHexCircle != null)
                _selectedHexCircle.SetActive(true);
        }

        public void LateUpdate()
        {
            if (_rig == null || !_following)
                return;

            EasePan();

            // Keeps pace with the turns, which also speed up with the animation speed setting.
            _rig.position = Vector3.Lerp(
                _rig.position,
                GetFollowTarget(),
                EaseT(_followSpeed * GameSettings.AnimationSpeed));
        }

        public void Begin()
        {
            ResolveRig();
            if (_rig == null || _fallbackFocus() == null || HexGridManager.Instance == null)
                return;

            if (!_hasResetPosition)
            {
                _resetPosition = _rig.position;
                _hasResetPosition = true;
            }

            // The scene camera is framed on hex (0, 0). Keep that fixed baseline so the camera shifts with the
            // player wherever they spawn. Work it out from the grid rather than the tile there: a map can have a
            // wall or hole at (0, 0), and falling back to the player's tile pinned the camera.
            _worldOrigin = HexGridManager.Instance.GetHexWorldPosition(Vector2Int.zero);
            Vector3 firstNeighbor = HexGridManager.Instance.GetHexWorldPosition(
                HexGridManager.MoveHex(Vector2Int.zero, HexGridManager.HexDirections[0], 1));
            Vector3 secondNeighbor = HexGridManager.Instance.GetHexWorldPosition(
                HexGridManager.MoveHex(Vector2Int.zero, HexGridManager.HexDirections[1], 1));
            _hexWorldSpacing = Vector3.Distance(_worldOrigin, firstNeighbor);
            Vector3 boardNormal = Vector3.Cross(firstNeighbor - _worldOrigin, secondNeighbor - _worldOrigin);
            _boardPlane = new Plane(
                boardNormal.sqrMagnitude > 0.0001f ? boardNormal.normalized : Vector3.forward,
                _worldOrigin);
            StopPanning();
            _following = true;

            EasePosition resetEase = _rig.GetComponent<EasePosition>();
            if (resetEase != null)
            {
                resetEase.isLocal = false;
                resetEase.InstantSend(_rig.position);
            }
        }

        // Stops following and eases the rig back to where it was before the fight.
        public void End()
        {
            _following = false;
            StopPanning();
            if (!_hasResetPosition || _rig == null)
                return;

            EasePosition resetEase = _rig.GetComponent<EasePosition>();
            if (resetEase == null)
                resetEase = _rig.gameObject.AddComponent<EasePosition>();

            resetEase.isLocal = false;
            resetEase.durationSeconds = _resetDuration;
            resetEase.targetLocation = _resetPosition;
        }

        /// <summary>
        /// The world point where the camera follow places its focus once it catches up: hex (0, 0)'s spot in
        /// the reset framing, carried along with the rig. It sits still relative to the rig, so zooming toward
        /// it moves along a fixed line instead of chasing the focus while the rig is still moving.
        /// </summary>
        public bool TryGetAnchorWorldPosition(out Vector3 anchor)
        {
            anchor = default;
            if (!_following || _rig == null)
                return false;

            anchor = _rig.position + (_worldOrigin - _resetPosition);
            return true;
        }

        private void ResolveRig()
        {
            if (_rig != null)
                return;

            Camera mainCamera = Camera.main;
            if (mainCamera == null)
                return;

            Transform cameraTransform = mainCamera.transform;
            _rig = cameraTransform.parent != null && cameraTransform.parent.parent != null
                ? cameraTransform.parent.parent
                : cameraTransform.parent != null
                    ? cameraTransform.parent
                    : cameraTransform;
        }

        private Vector3 GetFollowTarget()
        {
            Vector3 focusOffset = GetFocusWorldPosition() + _panOffset - _worldOrigin;
            return new Vector3(
                _resetPosition.x + focusOffset.x,
                _resetPosition.y + focusOffset.y,
                _resetPosition.z);
        }

        // What the camera centers on (and zooms toward). At the default zoom it's the followed entity; zooming
        // out slides it toward hex (0, 0), reaching it at full zoom out.
        private Vector3 GetFocusWorldPosition()
        {
            // A followed entity that died and was destroyed mid-turn hands the camera back to the fallback.
            AbstractEntity focus = Focus != null ? Focus : _fallbackFocus();
            return Vector3.Lerp(GetEntityFocusWorldPosition(focus), _worldOrigin, GetZoomOutFocusBlend());
        }

        private float GetZoomOutFocusBlend()
        {
            // The (0, 0) origin is only known once the camera starts following this fight.
            if (!_following)
                return 0f;

            ResolveZoomCamera();
            return _zoomCamera != null ? Mathf.SmoothStep(0f, 1f, _zoomCamera.ZoomOutAmount) : 0f;
        }

        private void ResolveZoomCamera()
        {
            if (_zoomCamera != null)
                return;

            if (_rig != null)
                _zoomCamera = _rig.GetComponentInChildren<ZoomCamera>(true);

            if (_zoomCamera == null)
                _zoomCamera = UnityEngine.Object.FindFirstObjectByType<ZoomCamera>();
        }

        // Where the camera looks for an entity: its tile, shifted by however far its sprite still has to slide
        // to get there. A move changes the tile at once while the sprite eases over, so following the tile alone
        // made the camera lurch ahead at every step. A sprite far from its tile (like one sliding onto the board
        // as a fight starts) isn't followed.
        private Vector3 GetEntityFocusWorldPosition(AbstractEntity entity)
        {
            Vector3 tilePosition = GetEntityTileWorldPosition(entity);
            if (entity == null || !entity.TryGetComponent(out LerpPosition lerpPosition))
                return tilePosition;

            Transform entityTransform = entity.transform;
            Vector3 restPosition = lerpPosition.isLocal && entityTransform.parent != null
                ? entityTransform.parent.TransformPoint(lerpPosition.targetLocation)
                : lerpPosition.targetLocation;
            Vector3 slideLeft = entityTransform.position - restPosition;

            return slideLeft.magnitude <= MaxFollowedSlideHexes * _hexWorldSpacing
                ? tilePosition + slideLeft
                : tilePosition;
        }

        private static Vector3 GetEntityTileWorldPosition(AbstractEntity entity)
        {
            if (entity != null &&
                HexGridManager.Instance != null &&
                HexGridManager.Instance._hexObjects.TryGetValue(entity.positionRowCol, out GameObject tile) &&
                tile != null)
            {
                return tile.transform.position;
            }

            return entity != null ? entity.transform.position : Vector3.zero;
        }

        private static float EaseT(float speed)
        {
            return speed <= 0f ? 1f : 1f - Mathf.Exp(-speed * Time.deltaTime);
        }
    }
}
