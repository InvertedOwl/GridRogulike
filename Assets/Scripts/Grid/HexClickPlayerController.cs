using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Cards;
using WorldEvents;
using Entities;
using StateManager;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Grid
{
    /// <summary>
    /// Turns the player's clicks and hovers on the board into actions: walking, picking a card's target, and
    /// playing a previewed attack card. Owns the tile highlights that go with them.
    /// </summary>
    public class HexClickPlayerController : MonoBehaviour
    {
        public static HexClickPlayerController instance;

        public bool isMoving = false;

        private readonly TileHighlights _highlights = new TileHighlights();
        // A card waiting for the player to click one of its target tiles.
        private CardMonobehaviour _pendingTargetCard;
        private readonly HashSet<Vector2Int> _pendingTargetPositions = new HashSet<Vector2Int>();
        // A card whose attack preview is showing: clicking one of its tiles plays it.
        private CardMonobehaviour _pendingPreviewCard;
        private readonly HashSet<Vector2Int> _pendingPreviewPositions = new HashSet<Vector2Int>();
        private int _lastHexClickFrame = -1;
        private string _arrowId;

        public static void ResetStatics()
        {
            instance = null;
        }

        public static void StaticHexClickCallback(Vector2Int hexPosition, GameObject go, PointerEventData.InputButton input)
        {
            if (input == PointerEventData.InputButton.Left)
                instance.HexClickCallback(hexPosition);
        }

        public static void StaticHexHoverOnCallback(Vector2Int hexPosition, GameObject go)
        {
            instance.HexHoverOnCallback(hexPosition);
        }

        public static void StaticHexHoverOffCallback(Vector2Int hexPosition, GameObject go)
        {
            instance.HexHoverOffCallback(hexPosition);
        }

        private void Awake()
        {
            instance = this;
        }

        private void LateUpdate()
        {
            DeselectCardOnMissedClick();
        }

        #region Starting and clearing card interactions

        // areaPositions: every tile in an area card's radius, highlighted along with the tiles it attacks.
        public void PreviewAttackEvents(IEnumerable<AttackWorldEvent> worldEvents, IEnumerable<Vector2Int> areaPositions = null)
        {
            ClearAttackGlow();
            if (!TryGetPlayingState(out PlayingState state))
                return;

            foreach (Vector2Int position in AttackedTiles(worldEvents, areaPositions, state))
                _highlights.GlowAttackTile(position);
        }

        // areaPositions: clicking any tile in an area card's radius also plays it, though it isn't required.
        public void BeginAttackPreview(
            IEnumerable<AttackWorldEvent> worldEvents,
            CardMonobehaviour card,
            IEnumerable<Vector2Int> areaPositions = null)
        {
            _pendingPreviewCard = card;
            _pendingPreviewPositions.Clear();

            if (TryGetPlayingState(out PlayingState state))
                _pendingPreviewPositions.UnionWith(AttackedTiles(worldEvents, areaPositions, state));
        }

        public void BeginCardTargeting(CardMonobehaviour card)
        {
            ClearPendingCardActions();
            ClearPendingCardTargeting(false);
            ClearAttackGlow();

            _pendingTargetCard = card;
            _pendingTargetPositions.Clear();
            if (card != null && TryGetPlayingState(out _))
            {
                foreach (Vector2Int position in card.ResolveAvailableTargets(false).TargetPositions)
                {
                    _pendingTargetPositions.Add(position);
                    _highlights.GlowAttackTile(position);
                }
            }

            SetEnemyPreviewArrowsVisible(false);
        }

        /// <summary>Drops a card's pending target pick and attack preview, and their highlights.</summary>
        public void ClearPendingCardActions()
        {
            ClearPendingCardTargeting();
            ClearPendingAttackPreview();
            ClearAttackGlow();
            if (SpriteArrowManager.Instance != null)
                SpriteArrowManager.Instance.DestroyArrow(_arrowId);
            SetEnemyPreviewArrowsVisible(true);
        }

        public void ClearPendingCardTargeting(bool cancelCard = true)
        {
            if (_pendingTargetCard != null)
            {
                _pendingTargetCard.ClearHoveredTargetPreview();
                if (cancelCard)
                    _pendingTargetCard.CancelTargeting();
            }

            _pendingTargetCard = null;
            _pendingTargetPositions.Clear();
            SetEnemyPreviewArrowsVisible(true);
        }

        public void ClearPendingAttackPreview()
        {
            _pendingPreviewCard = null;
            _pendingPreviewPositions.Clear();
        }

        #endregion

        #region Tile highlights

        public void ClearAttackGlow()
        {
            _highlights.ClearAttackGlow();
        }

        public void UpdateMovableParticles(PlayingState state)
        {
            _highlights.ShowMovableTiles(state);
        }

        public void ClearMovableParticles()
        {
            _highlights.HideMovableTiles();
        }

        // The tiles some attacks from the player land on, plus an area card's whole radius.
        private static IEnumerable<Vector2Int> AttackedTiles(
            IEnumerable<AttackWorldEvent> attacks,
            IEnumerable<Vector2Int> areaPositions,
            PlayingState state)
        {
            foreach (AttackWorldEvent attack in attacks)
            {
                if (TryGetAttackedTile(attack, state.player.positionRowCol, out Vector2Int position))
                    yield return position;
            }

            if (areaPositions == null)
                yield break;

            foreach (Vector2Int position in areaPositions)
                yield return position;
        }

        // The tile an attack from origin lands on. False when it has no tile, or lands off the board.
        private static bool TryGetAttackedTile(AttackWorldEvent attack, Vector2Int origin, out Vector2Int position)
        {
            if (!attack.usePosition && string.IsNullOrEmpty(attack.direction) && attack.distance > 0)
            {
                position = Vector2Int.zero;
                return false;
            }

            position = attack.usePosition
                ? attack.position
                : HexGridManager.MoveHex(origin, attack.direction, attack.distance);

            return HexGridManager.Instance.BoardDictionary.ContainsKey(position);
        }

        #endregion

        #region Hover

        private void HexHoverOnCallback(Vector2Int hexPosition)
        {
            _highlights.HideStepsHere();

            if (!TryGetPlayingState(out PlayingState state))
                return;

            _highlights.ShowStepsHere(hexPosition, state);

            if (_pendingTargetCard != null && _pendingTargetPositions.Contains(hexPosition))
                PreviewCardTarget(hexPosition, state);
        }

        private void HexHoverOffCallback(Vector2Int hexPosition)
        {
            _highlights.HideStepsHere();
            if (_pendingTargetCard != null)
                _pendingTargetCard.ClearHoveredTargetPreview();
            SpriteArrowManager.Instance.DestroyArrow(_arrowId);
        }

        // Shows the card's effect on the hovered target, and an arrow with the damage it would deal.
        private void PreviewCardTarget(Vector2Int hexPosition, PlayingState state)
        {
            if (!CardTargetResolver.TryResolveSelectionForClick(
                    _pendingTargetCard,
                    _pendingTargetCard.Card,
                    state.player,
                    state,
                    hexPosition,
                    out TargetSelection selection))
            {
                return;
            }

            _pendingTargetCard.SetHoveredTargetPreview(selection);

            int amount = _pendingTargetCard
                .BuildPreviewEventsForSelection(selection)
                .OfType<AttackWorldEvent>()
                .Sum(attack => attack.amount);

            _arrowId = SpriteArrowManager.Instance.CreateArrow(
                state.player.ArrowOrigin(state.player.positionRowCol),
                SpriteArrowManager.TileCenter(hexPosition),
                SpriteArrowManager.ArrowKind.Attack,
                "AttackIcon",
                amount);
        }

        #endregion

        #region Click

        private void HexClickCallback(Vector2Int hexPosition)
        {
            _lastHexClickFrame = Time.frameCount;
            PlayingState state = GameStateManager.Instance.GetCurrent<PlayingState>();

            if (state.CurrentTurn.entityType != EntityType.Player || !state.AllowUserInput)
                return;

            // A card can be aimed while events land (it waits in the play queue), but walking waits for them.
            if (TryPlayPendingPreviewCard(hexPosition, state) || TryPlayPendingCardTarget(hexPosition, state))
                return;

            if (state.IsResolvingEvents)
                return;

            TryWalkTo(hexPosition, state);
            state.CaptureFinish();
        }

        private bool TryPlayPendingPreviewCard(Vector2Int hexPosition, PlayingState state)
        {
            if (_pendingPreviewCard == null || !_pendingPreviewPositions.Contains(hexPosition))
                return false;

            CardMonobehaviour card = _pendingPreviewCard;
            ClearPendingAttackPreview();

            bool played = card != null && card.TryPlayPreviewedAttack();
            ClearAttackGlow();
            if (played)
            {
                UpdateMovableParticles(state);
                state.CaptureFinish();
            }

            return true;
        }

        // While a card waits for a target, clicks anywhere else on the board do nothing.
        private bool TryPlayPendingCardTarget(Vector2Int hexPosition, PlayingState state)
        {
            if (_pendingTargetCard == null)
                return false;

            if (_pendingTargetPositions.Contains(hexPosition))
                TryPlayCardAtTarget(_pendingTargetCard, hexPosition, state);

            return true;
        }

        public bool TryPlayDraggedCardAtScreenPosition(CardMonobehaviour card, Vector2 screenPosition)
        {
            if (card == null || card != _pendingTargetCard || EventSystem.current == null ||
                !TryGetPlayingState(out PlayingState state) ||
                state.player == null || !state.CanPlayerPlayCards)
            {
                return false;
            }

            PointerEventData pointerData = new PointerEventData(EventSystem.current) { position = screenPosition };
            List<RaycastResult> results = new List<RaycastResult>();
            EventSystem.current.RaycastAll(pointerData, results);

            foreach (RaycastResult result in results)
            {
                GameObject hitObject = result.gameObject;
                if (hitObject == null || hitObject.transform == card.transform ||
                    hitObject.transform.IsChildOf(card.transform))
                {
                    continue;
                }

                // Match clicking the topmost hit; other UI must continue to block the board.
                HexClickForwarder hex = hitObject.GetComponentInParent<HexClickForwarder>();
                return hex != null && TryPlayCardAtTarget(card, hex.GridPos, state);
            }

            return false;
        }

        private bool TryPlayCardAtTarget(CardMonobehaviour card, Vector2Int hexPosition, PlayingState state)
        {
            if (!CardTargetResolver.TryResolveSelectionForClick(
                    card,
                    card.Card,
                    state.player,
                    state,
                    hexPosition,
                    out TargetSelection selection))
            {
                return false;
            }

            ClearPendingCardTargeting(false);
            ClearAttackGlow();

            if (!card.TryPlayWithTargets(selection))
            {
                ClearAttackGlow();
                return false;
            }

            SpriteArrowManager.Instance.DestroyArrow(_arrowId);
            UpdateMovableParticles(state);
            state.CaptureFinish();
            return true;
        }

        // Clicking off the board and off any UI puts a selected hand card back.
        private void DeselectCardOnMissedClick()
        {
            if (!Input.GetMouseButtonDown(0) ||
                _lastHexClickFrame == Time.frameCount ||
                !TryGetPlayingState(out _) ||
                Deck.Instance == null ||
                !Deck.Instance.Hand.Any(card => card != null && card.used && !card.played && !card.IsQueued) ||
                (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()))
            {
                return;
            }

            Deck.Instance.SetHandToUnused();
        }

        #endregion

        #region Walking

        private void TryWalkTo(Vector2Int hexPosition, PlayingState state)
        {
            if (isMoving || state.PlayerRestrictions.MovementBlocked || !state.CanPlayerMove)
                return;

            if (state.PlayerWalkDistances(hexPosition).TryGetValue(state.player.positionRowCol, out int steps) &&
                steps <= RunInfo.Instance.CurrentSteps)
            {
                StartCoroutine(WalkPlayer(state, hexPosition));
            }
        }

        // Walks the player one tile at a time down the distances to the target, until it gets there, runs out of
        // steps, can't move, or a tile moves it somewhere else.
        private IEnumerator WalkPlayer(PlayingState state, Vector2Int target)
        {
            state.AllowUserInput = false;
            isMoving = true;
            Dictionary<Vector2Int, int> distances = state.PlayerWalkDistances(target);

            while (distances.TryGetValue(state.player.positionRowCol, out int distanceLeft) &&
                   distanceLeft != 0 &&
                   RunInfo.Instance.CurrentSteps > 0)
            {
                Vector2Int from = state.player.positionRowCol;
                Vector2Int? stepTo = null;
                int cost = 0;
                foreach (Vector2Int next in HexGridManager.AdjacentHexes(from))
                {
                    cost = HexGridManager.Instance.GetMovementCost(from, next);
                    if (distances.TryGetValue(next, out int nextDistance) &&
                        nextDistance + cost == distanceLeft &&
                        RunInfo.Instance.CurrentSteps >= cost &&
                        state.MoveEntity(state.player, next))
                    {
                        stepTo = next;
                        break;
                    }
                }

                if (stepTo == null)
                    break;

                RunInfo.Instance.CurrentSteps -= cost;

                if (state.player == null || state.player.Health <= 0)
                {
                    isMoving = false;
                    state.CaptureFinish();
                    yield break;
                }

                yield return new WaitForSeconds(0.3f / GameSettings.AnimationSpeed);

                // A tile the player stepped on lands its events before the next step.
                if (state.IsResolvingEvents)
                    yield return state.EventRunner.WaitUntilIdle();
                if (!GameStateManager.Instance.IsCurrent<PlayingState>())
                {
                    isMoving = false;
                    yield break;
                }

                if (state.player == null || state.player.Health <= 0)
                {
                    isMoving = false;
                    state.CaptureFinish();
                    yield break;
                }

                if (state.player.positionRowCol != stepTo.Value)
                    break;

                distances = state.PlayerWalkDistances(target);
            }

            isMoving = false;
            state.AllowUserInput = true;
            UpdateMovableParticles(state);
        }

        #endregion

        private static bool TryGetPlayingState(out PlayingState state)
        {
            state = GameStateManager.Instance != null && GameStateManager.Instance.IsCurrent<PlayingState>()
                ? GameStateManager.Instance.GetCurrent<PlayingState>()
                : null;
            return state != null;
        }

        private static void SetEnemyPreviewArrowsVisible(bool visible)
        {
            if (SpriteArrowManager.Instance != null)
                SpriteArrowManager.Instance.SetEnemyPreviewArrowsVisible(visible);
        }
    }
}
