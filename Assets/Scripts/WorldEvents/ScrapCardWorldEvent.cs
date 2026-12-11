using Cards;
using System.Collections.Generic;
using Entities;
using StateManager;

namespace WorldEvents
{
    public class ScrapCardWorldEvent : AbstractWorldEvent
    {
        private string cardId;

        public ScrapCardWorldEvent(string cardId)
        {
            this.cardId = cardId;
        }

        public override Dictionary<string, PreviewValue> GetPreviewValues()
        {
            return new Dictionary<string, PreviewValue>
            {
                [CardPreviewKeys.Scrap] = PreviewValue.Int(1)
            };
        }


        public override void Activate(AbstractEntity entity)
        {
            if (entity.entityType == EntityType.Player)
                Deck.Instance.ScrapCard(cardId);
        }
    }
}
