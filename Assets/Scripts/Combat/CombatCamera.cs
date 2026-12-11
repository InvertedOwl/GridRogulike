using System;
using Entities;
using Grid;
using UnityEngine;
using Util;

namespace StateManager.Combat
{
    /// <summary>
    /// Moves the camera rig to follow one entity during a fight (whoever is taking their turn, or one the
    /// player right-clicked), and lights the selection circle on that entity's tile.
    /// </summary>
    public class CombatCamera
    {
        // How many hexes away from its tile a sprite can be and still have the camera follow it there.
        private const float MaxFollowedSlideHexes = 6f;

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

        /// <summary>The entity the camera follows. Falls back to <c>fallbackFocus</c> once it's destroyed.</summary>
        public AbstractEntity Focus { get; private set; }

        public CombatCamera(Transform rig, ZoomCamera zoomCamera, float followSpeed, float resetDuration,
            Func<AbstractEntity> fallbackFocus)
        {
            _rig = rig;
            _zoomCamera = zoomCamera;
            _followSpeed = followSpeed;
            _resetDuration = resetDuration;
            _fallbackFocus = fallbackFocus;
        }

        /// <summary>Follows an entity (null for none) and moves the selection circle to its tile.</summary>
        public void Follow(AbstractEntity entity)
        {
            Focus = entity;
            RefreshSelectionCircle();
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
            _hexWorldSpacing = Vector3.Distance(
                _worldOrigin,
                HexGridManager.Instance.GetHexWorldPosition(
                    HexGridManager.MoveHex(Vector2Int.zero, HexGridManager.HexDirections[0], 1)));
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
            Vector3 focusOffset = GetFocusWorldPosition() - _worldOrigin;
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
