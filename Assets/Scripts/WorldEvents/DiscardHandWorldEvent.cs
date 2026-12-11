using Cards;
using System.Collections.Generic;
using Entities;
using StateManager;

namespace WorldEvents
{
    public class DiscardHandWorldEvent : AbstractWorldEvent
    {

        public DiscardHandWorldEvent()
        {
        }

        public override Dictionary<string, PreviewValue> GetPreviewValues()
        {
            return new Dictionary<string, PreviewValue>
            {
                [CardPreviewKeys.DiscardHand] = PreviewValue.Bool(true)
            };
        }


        public override void Activate(AbstractEntity entity)
        {
            if (entity.entityType == EntityType.Player)
            {
                Deck.Instance.DiscardHand();
            }

        }
    }
}
