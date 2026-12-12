using Cards;
using System.Collections.Generic;
using Entities;
using Grid;
using StateManager;
using Types.Statuses;
using UnityEngine;

namespace WorldEvents
{
    public class ApplyStatusSelfWorldEvent: AbstractWorldEvent
    {
        public override float DurationSeconds => WorldEventTiming.BeatSeconds;

        public AbstractStatus status;

        public ApplyStatusSelfWorldEvent(AbstractStatus status)
        {

            this.status = status;
        }

        public override Dictionary<string, PreviewValue> GetPreviewValues()
        {
            return new Dictionary<string, PreviewValue>
            {
                [CardPreviewKeys.StatusAmount] = PreviewValue.Int(status?.Amount ?? 0),
                [CardPreviewKeys.StatusName] = PreviewValue.Text(status?.GetType().Name ?? "")
            };
        }

        public override void Activate(AbstractEntity entity)
        {
            if (GameStateManager.Instance.GetCurrent<PlayingState>() is { } playing)
            {
                entity.ApplyStatus(status);
                StatusApplicationFx.TryPlay(status, entity);
            }

        }
    }
}
