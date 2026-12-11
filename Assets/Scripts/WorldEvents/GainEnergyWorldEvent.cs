using Cards;
using System.Collections.Generic;
using Entities;
using StateManager;

namespace WorldEvents
{
    public class GainEnergyWorldEvent : AbstractWorldEvent
    {
        private int _amount;

        public GainEnergyWorldEvent(int amount)
        {
            this._amount = amount;
        }

        public override Dictionary<string, PreviewValue> GetPreviewValues()
        {
            return new Dictionary<string, PreviewValue>
            {
                [CardPreviewKeys.Energy] = PreviewValue.Int(_amount)
            };
        }


        public override void Activate(AbstractEntity entity)
        {
            if (entity.entityType == EntityType.Player)
                RunInfo.Instance.CurrentEnergy += this._amount;
        }
    }
}
