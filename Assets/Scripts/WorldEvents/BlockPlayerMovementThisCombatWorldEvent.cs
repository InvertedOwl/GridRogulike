using Cards;
using System.Collections.Generic;
using Entities;
using StateManager;

namespace WorldEvents
{
    public class BlockPlayerMovementThisCombatWorldEvent : AbstractWorldEvent
    {
        public override Dictionary<string, PreviewValue> GetPreviewValues()
        {
            return new Dictionary<string, PreviewValue>();
        }

        public override void Activate(AbstractEntity entity)
        {
            if (entity == null || entity.entityType != EntityType.Player)
                return;

            if (GameStateManager.Instance.GetCurrent<PlayingState>() is { } playingState)
                playingState.PlayerRestrictions.BlockMovementForCombat();
        }
    }
}
