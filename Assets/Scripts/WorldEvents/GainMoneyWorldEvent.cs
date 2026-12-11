using Cards;
using System.Collections.Generic;
using Entities;
using Grid;
using StateManager;

namespace WorldEvents
{
    public class GainMoneyWorldEvent: AbstractWorldEvent
    {
        public int amount;


        public GainMoneyWorldEvent(int amount)
        {
            this.amount = amount;
        }

        public override Dictionary<string, PreviewValue> GetPreviewValues()
        {
            return new Dictionary<string, PreviewValue>
            {
                [CardPreviewKeys.Money] = PreviewValue.Int(amount)
            };
        }


        public override void Activate(AbstractEntity entity)
        {
            if (entity.entityType == EntityType.Friendly || entity.entityType == EntityType.Player)
                RunInfo.Instance.Money += amount;

        }
    }
}
