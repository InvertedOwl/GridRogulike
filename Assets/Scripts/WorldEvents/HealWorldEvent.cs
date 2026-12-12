using Cards;
using System.Collections.Generic;
using Entities;
using StateManager;

namespace WorldEvents
{
    public class HealWorldEvent : AbstractWorldEvent
    {
        public override float DurationSeconds => WorldEventTiming.BeatSeconds;

        private int _heal;

        public HealWorldEvent(int heal)
        {
            this._heal = heal;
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
            if (GameStateManager.Instance.GetCurrent<PlayingState>() is { } playing && entity.entityType == EntityType.Friendly)
            {
                entity.Health += this._heal;
            }

        }
    }
}
