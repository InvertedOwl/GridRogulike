using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Cards;
using Cards.CardEvents;
using Entities;
using StateManager;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Grid
{
    /// <summary>
    /// Turns the player's clicks and hovers on the board into actions: walking, aiming manual attacks, picking a
    /// card's target, and playing a previewed attack card. Owns the tile highlights that go with them.
    /// </summary>
    public class HexClickPlayerController : MonoBehaviour
    {
        public static HexClickPlayerController instance;

        public bool isMoving = false;
        public bool isAttacking = false;
        // Manual attacks waiting for the player to click a target, in order.
        public List<AttackCardEvent> ToAttack = new List<AttackCardEvent>();

        private readonly TileHighlights _highlights = new TileHighlights();
        // The card whose manual attacks are queued, and whether it has been paid for and started.
        private CardMonobehaviour _pendingCard;
        private bool _pendingCardHasStarted;
        // A card waiting for the player to click one of its target tiles.
        private CardMonobehaviour _pendingTargetCard;
        private readonly HashSet<Vector2Int> _pendingTargetPositions = new HashSet<Vector2Int>();
        // A non-manual attack card whose preview is showing: clicking one of its tiles plays it.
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

        private void Update()
        {
            if (ToAttack.Count > 0 && !isAttacking)
                AimNextAttack();

            if (ToAttack.Count == 0)
                isAttacking = false;
        }

        private void LateUpdate()
        {
            DeselectCardOnMissedClick();
        }

        #region Starting and clearing card interactions

        /// <summary>Queues a card's manual attacks; the card is paid for and played on the first hit.</summary>
        public void BeginCardAttack(List<AttackCardEvent> cardEvents, CardMonobehaviour card)
        {
            ClearPendingAttacks();
            SetEnemyPreviewArrowsVisible(false);

            ToAttack.AddRange(cardEvents);
            _pendingCard = card;
            _pendingCardHasStarted = false;
            AimNextAttack();
        }

        // areaPositions: every tile in an area card's radius, highlighted along with the tiles it attacks.
        public void PreviewAttackEvents(IEnumerable<AttackCardEvent> cardEvents, IEnumerable<Vector2Int> areaPositions = null)
        {
            ClearAttackGlow();
            if (!TryGetPlayingState(out PlayingState state))
                return;

            foreach (Vector2Int position in AttackedTiles(cardEvents, areaPositions, state))
                _highlights.GlowAttackTile(position);
        }

        // areaPositions: clicking any tile in an area card's radius also plays it, though it isn't required.
        public void BeginNonManualAttackPreview(
            IEnumerable<AttackCardEvent> cardEvents,
            CardMonobehaviour card,
            IEnumerable<Vector2Int> areaPositions = null)
        {
            _pendingPreviewCard = card;
            _pendingPreviewPositions.Clear();

            if (TryGetPlayingState(out PlayingState state))
                _pendingPreviewPositions.UnionWith(AttackedTiles(cardEvents, areaPositions, state));
        }

        public void BeginCardTargeting(CardMonobehaviour card)
        {
            ClearPendingAttacks();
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

        /// <summary>Drops every queued attack, target pick and preview, cancelling a card that hasn't started.</summary>
        public void ClearPendingAttacks()
        {
            ClearPendingCardTargeting();
            ClearPendingNonManualAttackPreview();

            if (_pendingCard != null)
            {
                if (_pendingCardHasStarted)
                    _pendingCard.FinishManualAttackResolution();
                else
                    _pendingCard.CancelManualAttackTargeting();
            }

            ClearAttackGlow();
            if (SpriteArrowManager.Instance != null)
                SpriteArrowManager.Instance.DestroyArrow(_arrowId);
            SetEnemyPreviewArrowsVisible(true);
            ToAttack.Clear();
            _pendingCard = null;
            _pendingCardHasStarted = false;
            isAttacking = false;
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

        public void ClearPendingNonManualAttackPreview()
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

        #endregion

        #region Hover

        private void HexHoverOnCallback(Vector2Int hexPosition)
        {
            _highlights.HideStepsHere();

            if (!TryGetPlayingState(out PlayingState state))
                return;

            _highlights.ShowStepsHere(hexPosition, state);

            if (_pendingTargetCard != null && _pendingTargetPositions.Contains(hexPosition))
            {
                PreviewCardTarget(hexPosition, state);
                return;
            }

            if (!isAttacking)
                return;

            bool hoveringTarget = state.GetEntities()
                .Any(entity => entity.positionRowCol == hexPosition && state.IsPlayerAttackTarget(entity));
            if (!hoveringTarget || !IsInAttackRange(hexPosition, AttackReach(state)))
                return;

            AttackCardEvent preview = ManualAttack.WithIncomingModifiers(ToAttack[0], state, hexPosition, true);
            ShowAttackArrow(state, hexPosition, preview.amount);
        }

        private void HexHoverOffCallback(Vector2Int hexPosition)
        {
            _highlights.HideStepsHere();
            if (_pendingTargetCard != null)
                _pendingTargetCard.ClearHoveredTargetPreview();
            SpriteArrowManager.Instance.DestroyArrow(_arrowId);
        }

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
                .OfType<AttackCardEvent>()
                .Sum(attack => attack.amount);
            ShowAttackArrow(state, hexPosition, amount);
        }

        private void ShowAttackArrow(PlayingState state, Vector2Int target, int amount)
        {
            _arrowId = SpriteArrowManager.Instance.CreateArrow(
                state.player.ArrowOrigin(state.player.positionRowCol),
                SpriteArrowManager.TileCenter(target),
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

            if (state.CurrentTurn.entityType != EntityType.Player || (!state.AllowUserInput && !isAttacking))
                return;

            if (TryPlayPendingPreviewCard(hexPosition, state) || TryPlayPendingCardTarget(hexPosition, state))
                return;

            if (isAttacking)
            {
                AttackHex(hexPosition, state);
                return;
            }

            TryWalkTo(hexPosition, state);
            state.CaptureFinish();
        }

        private bool TryPlayPendingPreviewCard(Vector2Int hexPosition, PlayingState state)
        {
            if (_pendingPreviewCard == null || !_pendingPreviewPositions.Contains(hexPosition))
                return false;

            CardMonobehaviour card = _pendingPreviewCard;
            ClearPendingNonManualAttackPreview();

            bool played = card != null && card.TryPlayNonManualAttackPreview();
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
                !Deck.Instance.Hand.Any(card => card != null && card.used && !card.played) ||
                (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()))
            {
                return;
            }

            Deck.Instance.SetHandToUnused();
        }

        #endregion

        #region Manual attacks

        // Glows every target the next queued attack can reach. With none in reach the attack is dropped, or the
        // whole card cancelled if it hasn't started yet.
        private void AimNextAttack()
        {
            if (ToAttack.Count == 0)
            {
                isAttacking = false;
                return;
            }

            PlayingState state = GameStateManager.Instance.GetCurrent<PlayingState>();
            Dictionary<Vector2Int, int> reach = AttackReach(state);

            int targetsInReach = 0;
            foreach (AbstractEntity entity in state.GetEntities())
            {
                if (!state.IsPlayerAttackTarget(entity) || !IsInAttackRange(entity.positionRowCol, reach))
                    continue;

                _highlights.GlowAttackTile(entity.positionRowCol);
                targetsInReach++;
            }

            if (targetsInReach > 0)
            {
                isAttacking = true;
                return;
            }

            if (_pendingCard != null)
                ClearPendingAttacks();
            else
                DropNextAttack();

            isAttacking = false;
        }

        private void AttackHex(Vector2Int hexPosition, PlayingState state)
        {
            state.EntitiesOnHex(hexPosition, out List<AbstractEntity> entitiesOnHex);
            AbstractEntity target = entitiesOnHex.Find(state.IsPlayerAttackTarget);
            if (target == null || !IsInAttackRange(hexPosition, AttackReach(state)))
                return;

            // The card is paid for and played on the first click that hits something.
            if (_pendingCard != null && !_pendingCardHasStarted)
            {
                if (!_pendingCard.TryStartManualAttackPlay(out List<AttackCardEvent> attackCardEvents))
                {
                    ClearPendingAttacks();
                    return;
                }

                ToAttack.Clear();
                ToAttack.AddRange(attackCardEvents);
                _pendingCardHasStarted = true;

                if (ToAttack.Count == 0)
                {
                    ClearAttackGlow();
                    FinishPendingCardAttack();
                    state.CaptureFinish();
                    return;
                }
            }

            AttackCardEvent attack = ToAttack[0];
            ManualAttack.Resolve(attack, target, state, _pendingCard);

            SpriteArrowManager.Instance.DestroyArrow(_arrowId);
            DropNextAttack();
            ClearAttackGlow();

            // Following attacks from the same card action hit the same target without another click.
            while (ToAttack.Count > 0 && ManualAttack.SharesTarget(attack, ToAttack[0]))
            {
                attack = ToAttack[0];
                ManualAttack.Resolve(attack, target, state, _pendingCard);
                DropNextAttack();
            }

            if (ToAttack.Count > 0)
                AimNextAttack();
            else
                FinishPendingCardAttack();

            state.CaptureFinish();
        }

        private void DropNextAttack()
        {
            if (ToAttack.Count > 0)
                ToAttack.RemoveAt(0);
        }

        private void FinishPendingCardAttack()
        {
            if (_pendingCard != null)
                _pendingCard.FinishManualAttackResolution();

            SetEnemyPreviewArrowsVisible(true);
            _pendingCard = null;
            _pendingCardHasStarted = false;
            isAttacking = false;
        }

        // Steps from the player ignoring everyone in the way: a manual attack reaches over them.
        private static Dictionary<Vector2Int, int> AttackReach(PlayingState state)
        {
            return HexGridManager.Instance.CalculateDistanceMap(state.player.positionRowCol, new List<Vector2Int>());
        }

        private bool IsInAttackRange(Vector2Int position, Dictionary<Vector2Int, int> reach)
        {
            return ToAttack.Count > 0 &&
                   reach.TryGetValue(position, out int distance) &&
                   distance >= 0 &&
                   distance <= ToAttack[0].distance;
        }

        // The tiles some attacks from the player land on, plus an area card's whole radius.
        private static IEnumerable<Vector2Int> AttackedTiles(
            IEnumerable<AttackCardEvent> attacks,
            IEnumerable<Vector2Int> areaPositions,
            PlayingState state)
        {
            foreach (AttackCardEvent attack in attacks)
            {
                if (ManualAttack.TryGetTargetTile(attack, state.player.positionRowCol, out Vector2Int position))
                    yield return position;
            }

            if (areaPositions == null)
                yield break;

            foreach (Vector2Int position in areaPositions)
                yield return position;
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
