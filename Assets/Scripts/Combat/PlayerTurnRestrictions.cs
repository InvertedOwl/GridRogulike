using System.Collections.Generic;
using Grid;
using Types.CardRestrictions;
using Types.Statuses;

namespace StateManager.Combat
{
    /// <summary>
    /// What the player may not do right now: move (blocked for the turn or the whole combat) or play certain
    /// cards. Also counts the player's moves this turn, which some restrictions depend on.
    /// </summary>
    public class PlayerTurnRestrictions
    {
        private readonly PlayingState _state;
        private readonly List<ICardPlayRestriction> _temporary = new();
        private readonly List<ICardPlayRestriction> _combat = new();
        // Bumped whenever the restrictions change, so the hand knows to recheck which cards are playable.
        private int _version;

        public bool MovementBlockedThisTurn { get; private set; }
        public bool MovementBlockedThisCombat { get; private set; }
        public bool MovementBlocked => MovementBlockedThisTurn || MovementBlockedThisCombat;
        public int PlayerMovesThisTurn { get; private set; }

        public PlayerTurnRestrictions(PlayingState state)
        {
            _state = state;
        }

        public void ResetForCombat()
        {
            _combat.Clear();
            MovementBlockedThisCombat = false;
            ResetForTurn();
        }

        public void ResetForTurn()
        {
            _temporary.Clear();
            MovementBlockedThisTurn = false;
            PlayerMovesThisTurn = 0;
            _version++;
        }

        // The block lifts as the turn ends; its card restriction stays until the next turn's reset.
        public void EndPlayerTurn()
        {
            MovementBlockedThisTurn = false;
        }

        public void RecordPlayerMoves(int moves)
        {
            PlayerMovesThisTurn += moves;
        }

        public void BlockMovementForTurn()
        {
            MovementBlockedThisTurn = true;
            AddTemporary(new GeneratedEventCardPlayRestriction(
                RestrictedWorldEventKind.Movement,
                "Cannot move this turn."));
            OnMovementBlocked();
        }

        public void BlockMovementForCombat()
        {
            MovementBlockedThisCombat = true;
            AddForCombat(new GeneratedEventCardPlayRestriction(
                RestrictedWorldEventKind.Movement,
                "Cannot move this combat."));
            OnMovementBlocked();
        }

        /// <summary>A restriction that lasts until the player's next turn starts.</summary>
        public void AddTemporary(ICardPlayRestriction restriction)
        {
            Add(restriction, _temporary);
        }

        public void AddForCombat(ICardPlayRestriction restriction)
        {
            Add(restriction, _combat);
        }

        /// <summary>Every restriction in force: the player's restricting statuses, then turn and combat ones.</summary>
        public List<ICardPlayRestriction> GetActive()
        {
            List<ICardPlayRestriction> restrictions = new List<ICardPlayRestriction>();

            if (_state.player?.statusManager != null)
            {
                foreach (AbstractStatus status in _state.player.statusManager.statusList)
                {
                    if (status is ICardPlayRestriction restriction)
                        restrictions.Add(restriction);
                }
            }

            restrictions.AddRange(_temporary);
            restrictions.AddRange(_combat);
            return restrictions;
        }

        /// <summary>Changes whenever which cards the restrictions allow could have changed.</summary>
        public int GetSignature()
        {
            unchecked
            {
                int hash = 17;
                hash = hash * 31 + PlayerMovesThisTurn;
                hash = hash * 31 + _version;

                if (_state.player?.statusManager != null)
                {
                    foreach (AbstractStatus status in _state.player.statusManager.statusList)
                    {
                        if (status is not ICardPlayRestriction)
                            continue;

                        hash = hash * 31 + status.GetType().GetHashCode();
                        hash = hash * 31 + status.Amount;
                    }
                }

                return hash;
            }
        }

        private void Add(ICardPlayRestriction restriction, List<ICardPlayRestriction> list)
        {
            if (restriction == null)
                return;

            list.Add(restriction);
            _version++;
            Deck.Instance?.MarkPlayabilityDirty();
        }

        // The player loses any steps left, and the board stops showing where they can move.
        private void OnMovementBlocked()
        {
            if (RunInfo.Instance != null)
                RunInfo.Instance.CurrentSteps = 0;

            HexClickPlayerController.instance?.UpdateMovableParticles(_state);
            Deck.Instance?.MarkPlayabilityDirty();
        }
    }
}
