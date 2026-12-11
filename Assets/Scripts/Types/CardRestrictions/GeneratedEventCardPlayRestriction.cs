using System.Collections.Generic;
using System.Linq;
using Cards;
using WorldEvents;
using StateManager;

namespace Types.CardRestrictions
{
    public enum RestrictedWorldEventKind
    {
        Attack,
        Shield,
        Movement
    }

    public class GeneratedEventCardPlayRestriction : ICardPlayRestriction
    {
        private readonly RestrictedWorldEventKind _eventKind;

        public GeneratedEventCardPlayRestriction(RestrictedWorldEventKind eventKind, string reason)
        {
            _eventKind = eventKind;
            Reason = reason;
        }

        public string Reason { get; }

        public bool Blocks(Card card, List<AbstractWorldEvent> previewEvents, PlayingState playingState)
        {
            return previewEvents != null && previewEvents.Any(BlocksEvent);
        }

        private bool BlocksEvent(AbstractWorldEvent worldEvent)
        {
            return _eventKind switch
            {
                RestrictedWorldEventKind.Attack => worldEvent is AttackWorldEvent,
                RestrictedWorldEventKind.Shield => worldEvent is ShieldWorldEvent shieldWorldEvent &&
                                                  shieldWorldEvent.amount > 0,
                RestrictedWorldEventKind.Movement => worldEvent is GainStepsWorldEvent or
                                                    MoveWorldEvent or
                                                    RandomMoveWorldEvent or
                                                    TeleportPlayerToStartingTileWorldEvent,
                _ => false
            };
        }
    }
}
