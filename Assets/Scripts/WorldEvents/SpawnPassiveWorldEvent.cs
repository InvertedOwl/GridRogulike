using Cards;
using System.Collections.Generic;
using Entities;
using Passives;
using StateManager;
using Types.Passives;

namespace WorldEvents
{
    public class SpawnPassiveWorldEvent : AbstractWorldEvent
    {
        public override float DurationSeconds => WorldEventTiming.BeatSeconds;

        private string _passive;

        public SpawnPassiveWorldEvent(string passive)
        {
            this._passive = passive;
        }

        public override Dictionary<string, PreviewValue> GetPreviewValues()
        {
            return new Dictionary<string, PreviewValue>
            {
                [CardPreviewKeys.PassiveName] = PreviewValue.Text(_passive)
            };
        }

        public override void Activate(AbstractEntity entity)
        {
            if (GameStateManager.Instance.GetCurrent<PlayingState>() is { } playingState)
            {
                playingState.AddEnvironmentPassive(PassiveData.GetPassiveEntry(_passive));
            }
        }
    }
}
