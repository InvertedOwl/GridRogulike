using Cards;
using System.Collections.Generic;
using Entities;
using StateManager;
using UnityEngine;

namespace WorldEvents
{
    public class TeleportPlayerToStartingTileWorldEvent : AbstractWorldEvent
    {
        public override float DurationSeconds => WorldEventTiming.BeatSeconds;

        public override Dictionary<string, PreviewValue> GetPreviewValues()
        {
            return new Dictionary<string, PreviewValue>();
        }

        public override void Activate(AbstractEntity entity)
        {
            if (entity == null || entity.entityType != EntityType.Player)
                return;

            if (GameStateManager.Instance.GetCurrent<PlayingState>() is not { } playingState)
                return;

            playingState.MoveEntity(entity, playingState.PlayerStartPosition);
        }
    }
}
