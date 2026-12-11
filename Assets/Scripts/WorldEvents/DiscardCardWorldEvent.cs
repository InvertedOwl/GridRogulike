using Cards;
using System.Collections.Generic;
using Entities;
using StateManager;

namespace WorldEvents
{
    public class DiscardCardWorldEvent : AbstractWorldEvent
    {

        public DiscardCardWorldEvent()
        {
        }

        public override Dictionary<string, PreviewValue> GetPreviewValues()
        {
            return new Dictionary<string, PreviewValue>
            {
                [CardPreviewKeys.Discard] = PreviewValue.Int(1)
            };
        }


        public override void Activate(AbstractEntity entity)
        {
            if (entity.entityType == EntityType.Player)
            {
                Deck.Instance.DiscardRandomFromHand();
            }

        }
    }
}
