using Cards;
using System.Collections.Generic;
using Entities;
using StateManager;
using Types.CardRestrictions;

namespace WorldEvents
{
    public enum CardPlayRestrictionDuration
    {
        Turn,
        Combat
    }

    public class AddGeneratedEventCardRestrictionWorldEvent : AbstractWorldEvent
    {
        private readonly RestrictedWorldEventKind _eventKind;
        private readonly CardPlayRestrictionDuration _duration;
        private readonly string _reason;

        public AddGeneratedEventCardRestrictionWorldEvent(
            RestrictedWorldEventKind eventKind,
            CardPlayRestrictionDuration duration,
            string reason)
        {
            _eventKind = eventKind;
            _duration = duration;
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

            GeneratedEventCardPlayRestriction restriction =
                new GeneratedEventCardPlayRestriction(_eventKind, _reason);

            if (_duration == CardPlayRestrictionDuration.Combat)
                playingState.PlayerRestrictions.AddForCombat(restriction);
            else
                playingState.PlayerRestrictions.AddTemporary(restriction);
        }
    }
}
