using System.Collections.Generic;
using Cards;
using WorldEvents;
using StateManager;

namespace Types.CardRestrictions
{
    public interface ICardPlayRestriction
    {
        string Reason { get; }
        bool Blocks(Card card, List<AbstractWorldEvent> previewEvents, PlayingState playingState);
    }
}
