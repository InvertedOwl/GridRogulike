using StateManager;
using Entities;
using UnityEngine;

namespace Cards.CardEvents
{
    /// <summary>
    /// Spawns an ally from the enemies database on a tile. The name must be an entry whose side is
    /// Ally. Nothing spawns if someone is standing on the tile by the time the event resolves.
    /// </summary>
    public class SpawnAllyCardEvent : AbstractCardEvent
    {
        public string AllyName { get; }
        public Vector2Int TargetPosition { get; }

        public SpawnAllyCardEvent(string allyName, Vector2Int targetPosition)
        {
            AllyName = allyName;
            TargetPosition = targetPosition;
        }

        public override void Activate(AbstractEntity entity)
        {
            if (GameStateManager.Instance == null)
                return;

            PlayingState state = GameStateManager.Instance.GetCurrent<PlayingState>();
            state?.TrySpawnAlly(AllyName, TargetPosition, out _);
        }
    }
}
