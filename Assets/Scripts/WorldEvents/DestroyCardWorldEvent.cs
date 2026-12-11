using Cards;
using System.Collections.Generic;
using Entities;
using StateManager;

namespace WorldEvents
{
    public class DestroyCardWorldEvent : AbstractWorldEvent
    {
        private string cardId;

        public DestroyCardWorldEvent(string cardId)
        {
            this.cardId = cardId;
        }

        public override Dictionary<string, PreviewValue> GetPreviewValues()
        {
            return new Dictionary<string, PreviewValue>
            {
                [CardPreviewKeys.Destroy] = PreviewValue.Int(1)
            };
        }


        public override void Activate(AbstractEntity entity)
        {
            if (entity.entityType == EntityType.Player)
                Deck.Instance.DestroyCard(cardId);
        }
    }
}
