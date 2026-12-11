using Cards;
using System.Collections.Generic;
using Entities;

namespace WorldEvents
{
    public class IfPreviousEventDefeatedEnemyWorldEvent : AbstractWorldEvent
    {
        private readonly List<AbstractWorldEvent> _events;

        public IfPreviousEventDefeatedEnemyWorldEvent(List<AbstractWorldEvent> events)
        {
            _events = events ?? new List<AbstractWorldEvent>();
        }

        public override Dictionary<string, PreviewValue> GetPreviewValues()
        {
            Dictionary<string, PreviewValue> values = new Dictionary<string, PreviewValue>();

            foreach (AbstractWorldEvent worldEvent in _events)
            {
                foreach (KeyValuePair<string, PreviewValue> kvp in worldEvent.GetPreviewValues())
                {
                    if (kvp.Value.Type != PreviewValueType.Int)
                    {
                        values[kvp.Key] = kvp.Value;
                        continue;
                    }

                    int currentValue = 0;
                    if (values.TryGetValue(kvp.Key, out PreviewValue existingValue))
                        existingValue.TryGetInt(out currentValue);

                    values[kvp.Key] = PreviewValue.Int(currentValue + kvp.Value.IntValue);
                }
            }

            return values;
        }

        public override void Activate(AbstractEntity entity)
        {
            ActivateWithResult(entity, new WorldEventContext());
        }

        public override WorldEventResult ActivateWithResult(AbstractEntity entity, WorldEventContext context)
        {
            WorldEventResult triggerResult = context?.PreviousResult;

            if (triggerResult?.DefeatedEnemy != true)
                return new WorldEventResult(this);

            WorldEventPipeline.ActivateResolved(_events, entity, context);
            return triggerResult;
        }
    }
}
