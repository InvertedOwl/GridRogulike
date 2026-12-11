using Cards;
using System.Collections.Generic;
using Entities;
using StateManager;

namespace WorldEvents
{
    public class DrawCardWorldEvent : AbstractWorldEvent
    {
        public int _cardsToDraw = 1;

        public DrawCardWorldEvent(int cardsToDraw = 1)
        {
            this._cardsToDraw = cardsToDraw;
        }

        public override Dictionary<string, PreviewValue> GetPreviewValues()
        {
            return new Dictionary<string, PreviewValue>
            {
                [CardPreviewKeys.Draw] = PreviewValue.Int(_cardsToDraw)
            };
        }


        public override void Activate(AbstractEntity entity)
        {
            if (GameStateManager.Instance.GetCurrent<PlayingState>() is { } playing && entity.entityType == EntityType.Player)
            {
                Deck.Instance.FullDrawHand(_cardsToDraw);
            }

        }
    }
}
