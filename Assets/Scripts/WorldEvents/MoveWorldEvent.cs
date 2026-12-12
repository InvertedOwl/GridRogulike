using Cards;
using System.Collections.Generic;
using Entities;
using StateManager;

namespace WorldEvents
{
    public class MoveWorldEvent : AbstractWorldEvent
    {
        public override float DurationSeconds => WorldEventTiming.BeatSeconds;

        public int distance;
        public string direction;

        public MoveWorldEvent(int distance, string direction)
        {
            this.distance = distance;
            this.direction = direction;
        }

        public override Dictionary<string, PreviewValue> GetPreviewValues()
        {
            return new Dictionary<string, PreviewValue>
            {
                [CardPreviewKeys.Distance] = PreviewValue.Int(distance),
                [CardPreviewKeys.Direction] = PreviewValue.Text(direction)
            };
        }

        public override void Activate(AbstractEntity entity)
        {
            if (!entity) return;

            if (GameStateManager.Instance.GetCurrent<PlayingState>() is { } playing)
                playing.MoveEntity(entity, this.direction, distance);

        }
    }
}
