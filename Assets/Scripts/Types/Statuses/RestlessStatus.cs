using System.Collections.Generic;
using Cards;
using WorldEvents;
using StateManager;
using Types.CardRestrictions;

namespace Types.Statuses
{
    public class RestlessStatus : AbstractStatus, ICardPlayRestriction
    {
        public RestlessStatus(int amount)
        {
            Amount = amount;
        }

        public string Reason => "Must move before attacking.";

        public bool Blocks(Card card, List<AbstractWorldEvent> previewEvents, PlayingState playingState)
        {
            if (Amount <= 0)
                return false;

            return new MoveBeforeCardsRestriction(0, true, Reason)
                .Blocks(card, previewEvents, playingState);
        }

        public override List<AbstractWorldEvent> Modify(List<AbstractWorldEvent> worldEvent)
        {
            return worldEvent;
        }

        public override void OnEndTurn()
        {
        }
    }
}
