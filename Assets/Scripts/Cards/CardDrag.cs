using StateManager;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Util;

namespace Cards
{
    /// <summary>
    /// Dragging a hand card to play it. The card selects as the drag starts, follows the pointer (slowing down
    /// the farther it goes), and plays when let go above the bottom third of the screen; a card that needs a
    /// target plays on the tile it's dropped on. A drag shorter than the click grace distance counts as a click.
    /// </summary>
    public class CardDrag
    {
        // Past this many pixels the card follows the pointer at FollowAmount speed, up to MaxDistance further.
        private const float SlowStartDistance = 150f;
        private const float FollowAmount = 0.1f;
        private const float MaxDistance = 200f;

        private readonly CardMonobehaviour _card;
        private readonly float _clickGraceDistance;

        private int _pointerId;
        private RectTransform _parent;
        private Vector3 _startPosition;
        private Vector2 _pressPosition;
        private LerpPosition _lerp;
        private bool _lerpWasEnabled;
        private GraphicRaycaster _raycaster;
        private bool _raycasterWasEnabled;
        private bool _wasSelectedAtStart;
        private float _farthestPointerDistance;

        public bool IsDragging { get; private set; }

        public CardDrag(CardMonobehaviour card, float clickGraceDistance)
        {
            _card = card;
            _clickGraceDistance = clickGraceDistance;
        }

        public void Begin(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left || IsDragging)
                return;

            eventData.eligibleForClick = false;
            if (!_card.CanDragCard())
                return;

            bool wasSelected = _card.used;

            RectTransform parentRect = _card.transform.parent as RectTransform;
            if (parentRect == null || !RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    parentRect, eventData.pressPosition, eventData.pressEventCamera, out Vector2 pressPosition))
            {
                return;
            }

            if (!_card.used)
                _card.HandleCardUsage(true);
            if (!_card.used)
                return;

            _parent = parentRect;
            _startPosition = _card.transform.localPosition;
            _pressPosition = pressPosition;
            _pointerId = eventData.pointerId;
            _lerp = _card.GetComponent<LerpPosition>();
            _raycaster = _card.GetComponent<GraphicRaycaster>();
            _lerpWasEnabled = _lerp != null && _lerp.enabled;
            _raycasterWasEnabled = _raycaster != null && _raycaster.enabled;
            _wasSelectedAtStart = wasSelected;
            _farthestPointerDistance = 0f;

            _card.ResetHoverEffects();
            _card.ClearPointerOver();
            IsDragging = true;

            // The card stands up straight while it's dragged, though the hand fans it.
            _card.GetFrontLerp().targetRotation = Quaternion.Inverse(_card.GetHandFanTilt());

            // Keep the deck's return destination while applying the drag's limited offset.
            if (_lerp != null)
                _lerp.enabled = false;
            // Let the board beneath the card receive target hover and release raycasts.
            if (_raycaster != null)
                _raycaster.enabled = false;

            Canvas canvas = _card.GetComponent<Canvas>();
            canvas.overrideSorting = true;
            canvas.sortingOrder = _card.sortingLayer;
            Drag(eventData);
        }

        public void Drag(PointerEventData eventData)
        {
            if (!IsDragging || eventData.pointerId != _pointerId || _parent == null)
                return;

            Vector2 dragOffset = eventData.position - eventData.pressPosition;
            float dragDistance = dragOffset.magnitude;
            _farthestPointerDistance = Mathf.Max(_farthestPointerDistance, dragDistance);

            Vector2 shownPointerPosition = eventData.position;
            if (dragDistance > SlowStartDistance)
            {
                Vector2 dragDirection = dragOffset.normalized;
                Vector2 slowStartPosition = eventData.pressPosition + dragDirection * SlowStartDistance;
                float slowedDistance = Mathf.Min((dragDistance - SlowStartDistance) * FollowAmount, MaxDistance);
                shownPointerPosition = slowStartPosition + dragDirection * slowedDistance;
            }

            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    _parent, shownPointerPosition, eventData.pressEventCamera, out Vector2 pointerPosition))
            {
                _card.transform.localPosition = _startPosition + (Vector3)(pointerPosition - _pressPosition);
            }
        }

        public void End(PointerEventData eventData)
        {
            if (!IsDragging || eventData.pointerId != _pointerId)
                return;

            eventData.eligibleForClick = false;
            if (_farthestPointerDistance <= _clickGraceDistance)
            {
                bool completeSecondClick = _wasSelectedAtStart;
                RestoreVisuals();

                // The press selected the card in Begin. If it was already selected, this was its second click.
                if (completeSecondClick)
                    _card.HandleCardUsage(true);
                return;
            }

            try
            {
                Vector2 releasePosition = eventData.position;
                bool isAbovePlayLine = releasePosition.y > Screen.height / 3f &&
                                       releasePosition.y <= Screen.height &&
                                       releasePosition.x >= 0f && releasePosition.x <= Screen.width;
                if (!isAbovePlayLine || !_card.used || !_card.CanDragCard() || !_card.TryPlayFromDrag(releasePosition))
                    Cancel();
            }
            finally
            {
                RestoreVisuals();
            }
        }

        /// <summary>Drops the card back into the hand, deselected.</summary>
        public void Cancel()
        {
            if (!IsDragging)
                return;

            bool wasSelected = _card.used;
            RestoreVisuals();
            if (wasSelected)
                Deck.Instance?.SetHandToUnused();
            _card.CancelTargeting();
        }

        public void RestoreVisuals()
        {
            if (!IsDragging)
                return;

            IsDragging = false;
            if (_lerp != null)
                _lerp.enabled = _lerpWasEnabled;
            if (_raycaster != null)
                _raycaster.enabled = _raycasterWasEnabled;

            Canvas canvas = _card.GetComponent<Canvas>();
            if (canvas != null)
                canvas.overrideSorting = false;

            _parent = null;
            _wasSelectedAtStart = false;
            _farthestPointerDistance = 0f;
            _card.ClearPointerOver();
            _card.ClearHoveredTargetPreview();
            Deck.Instance?.MarkHandLayoutDirty();
            Deck.Instance?.MarkPlayabilityDirty();
        }
    }
}
