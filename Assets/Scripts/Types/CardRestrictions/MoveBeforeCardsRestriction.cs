using System.Collections.Generic;
using System.Linq;
using Cards;
using WorldEvents;
using StateManager;

namespace Types.CardRestrictions
{
    public class MoveBeforeCardsRestriction : ICardPlayRestriction
    {
        private readonly int _moveCountWhenCreated;
        private readonly bool _attackCardsOnly;

        public MoveBeforeCardsRestriction(int moveCountWhenCreated, bool attackCardsOnly, string reason)
        {
            _moveCountWhenCreated = moveCountWhenCreated;
            _attackCardsOnly = attackCardsOnly;
            Reason = reason;
        }

        public string Reason { get; }

        public bool Blocks(Card card, List<AbstractWorldEvent> previewEvents, PlayingState playingState)
        {
            if (playingState == null || playingState.PlayerRestrictions.PlayerMovesThisTurn > _moveCountWhenCreated)
                return false;

            if (!_attackCardsOnly)
                return true;

            return previewEvents.Any(worldEvent => worldEvent is AttackWorldEvent);
        }
    }
}
