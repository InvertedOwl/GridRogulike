using Cards;
using System.Collections.Generic;
using Entities;
using StateManager;
using Types.CardRestrictions;

namespace WorldEvents
{
    public class AddMoveBeforeCardRestrictionWorldEvent : AbstractWorldEvent
    {
        private readonly bool _attackCardsOnly;
        private readonly string _reason;

        public AddMoveBeforeCardRestrictionWorldEvent(
            bool attackCardsOnly = false,
            string reason = "Must move before playing cards.")
        {
            _attackCardsOnly = attackCardsOnly;
            _reason = reason;
        }

        public override Dictionary<string, PreviewValue> GetPreviewValues()
        {
            return new Dictionary<string, PreviewValue>();
        }

        public override void Activate(AbstractEntity entity)
        {
            if (entity == null || entity.entityType != EntityType.Player)
                return;

            if (GameStateManager.Instance.GetCurrent<PlayingState>() is not { } playingState)
                return;

            playingState.PlayerRestrictions.AddTemporary(
                new MoveBeforeCardsRestriction(
                    playingState.PlayerRestrictions.PlayerMovesThisTurn,
                    _attackCardsOnly,
                    _reason));
        }
    }
}
