using Cards;
using System.Collections.Generic;
using Entities;

namespace WorldEvents
{
    public class HealSelfWorldEvent : AbstractWorldEvent
    {
        public override float DurationSeconds => WorldEventTiming.BeatSeconds;

        private readonly int _heal;
        public int Heal => _heal;

        public HealSelfWorldEvent(int heal)
        {
            _heal = heal;
        }

        public override Dictionary<string, PreviewValue> GetPreviewValues()
        {
            return new Dictionary<string, PreviewValue>
            {
                [CardPreviewKeys.Heal] = PreviewValue.Int(_heal)
            };
        }

        public override void Activate(AbstractEntity entity)
        {
            if (entity == null)
                return;

            entity.Health += _heal;
        }
    }
}
