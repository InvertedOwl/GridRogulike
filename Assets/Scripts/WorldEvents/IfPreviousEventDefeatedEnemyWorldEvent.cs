using Cards;
using System.Collections.Generic;
using Entities;

namespace WorldEvents
{
    public class IfPreviousEventDefeatedEnemyWorldEvent : AbstractWorldEvent
    {
        private readonly List<AbstractWorldEvent> _events;

        // Whether the follow-up events ran the last time this landed.
        private bool _fired;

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

        /// <summary>The follow-up events land with this one, so it takes as long as the longest of them.</summary>
        public override float DurationSeconds
        {
            get
            {
                if (!_fired)
                    return 0f;

                float longest = 0f;
                foreach (AbstractWorldEvent worldEvent in _events)
                {
                    if (worldEvent != null)
                        longest = System.Math.Max(longest, worldEvent.DurationSeconds);
                }

                return longest;
            }
        }

        public override WorldEventResult ActivateWithResult(AbstractEntity entity, WorldEventContext context)
        {
            _fired = false;
            WorldEventResult triggerResult = context?.PreviousResult;

            if (triggerResult?.DefeatedEnemy != true)
                return new WorldEventResult(this);

            // The follow-ups are part of this action, so they land now, together, as part of the same play.
            context ??= new WorldEventContext();
            foreach (AbstractWorldEvent worldEvent in _events)
            {
                if (worldEvent != null)
                    context.Record(worldEvent.ActivateWithResult(entity, context));
            }

            _fired = true;
            return triggerResult;
        }
    }
}
