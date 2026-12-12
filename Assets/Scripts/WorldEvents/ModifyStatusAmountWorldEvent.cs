using Cards;
using System.Collections.Generic;
using Entities;
using Types.Statuses;
using UnityEngine;

namespace WorldEvents
{
    public class ModifyStatusAmountWorldEvent : AbstractWorldEvent
    {
        public override float DurationSeconds => WorldEventTiming.BeatSeconds;

        private readonly AbstractStatus _status;
        private readonly int _delta;

        public ModifyStatusAmountWorldEvent(AbstractStatus status, int delta)
        {
            _status = status;
            _delta = delta;
        }

        public override Dictionary<string, PreviewValue> GetPreviewValues()
        {
            return new Dictionary<string, PreviewValue>
            {
                [CardPreviewKeys.StatusDelta] = PreviewValue.Int(_delta),
                [CardPreviewKeys.StatusName] = PreviewValue.Text(_status?.GetType().Name ?? "")
            };
        }

        public override void Activate(AbstractEntity entity)
        {
            if (_status == null)
                return;

            _status.Amount = Mathf.Max(0, _status.Amount + _delta);
        }
    }
}
