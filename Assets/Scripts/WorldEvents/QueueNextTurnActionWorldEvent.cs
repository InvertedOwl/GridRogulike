using Cards;
using System.Collections.Generic;
using Cards.Actions;
using Entities;

namespace WorldEvents
{
    public class QueueNextTurnActionWorldEvent : AbstractWorldEvent
    {
        private readonly AbstractAction _action;
        private readonly Dictionary<string, PreviewValue> _previewValues;

        public QueueNextTurnActionWorldEvent(AbstractAction action, Dictionary<string, PreviewValue> previewValues = null)
        {
            _action = action;
            _previewValues = previewValues ?? new Dictionary<string, PreviewValue>();
        }

        public override Dictionary<string, PreviewValue> GetPreviewValues()
        {
            return new Dictionary<string, PreviewValue>(_previewValues);
        }

        public override void Activate(AbstractEntity entity)
        {
            if (entity == null || _action == null)
                return;

            entity.nextTurnActions.Add(_action);
        }
    }
}
