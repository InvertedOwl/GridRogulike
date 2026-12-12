using Cards;
using System.Collections.Generic;
using Entities;
using StateManager;
using Types.Statuses;

namespace WorldEvents
{
    public class ApplyStatusToEntityWorldEvent : AbstractWorldEvent
    {
        public override float DurationSeconds => WorldEventTiming.BeatSeconds;

        public AbstractEntity target;
        public AbstractStatus status;

        public ApplyStatusToEntityWorldEvent(AbstractEntity target, AbstractStatus status)
        {
            this.target = target;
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
            if (target == null || target.Health <= 0)
                return;

            target.ApplyStatus(status);
            StatusApplicationFx.TryPlay(status, target);

            // An ally's planned shot shows its new numbers (like Arm's extra damage) right away, not at its turn.
            if (target.entityType == EntityType.Friendly &&
                GameStateManager.Instance != null &&
                GameStateManager.Instance.GetCurrent<PlayingState>() is { } playingState)
            {
                playingState.RefreshIntent(target);
            }
        }
    }
}
