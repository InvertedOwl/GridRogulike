using Cards;
using System.Collections.Generic;
using Entities;

namespace WorldEvents
{
    public class DamageSelfWorldEvent : AbstractWorldEvent
    {
        public override float DurationSeconds => WorldEventTiming.BeatSeconds;

        public int Amount { get; }

        public DamageSelfWorldEvent(int amount)
        {
            Amount = amount;
        }

        public override Dictionary<string, PreviewValue> GetPreviewValues()
        {
            return new Dictionary<string, PreviewValue>
            {
                [CardPreviewKeys.SelfDamage] = PreviewValue.Int(Amount)
            };
        }

        public override void Activate(AbstractEntity entity)
        {
            if (entity == null)
                return;

            entity.Damage(Amount);
        }
    }
}
