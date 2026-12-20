using Cards;
using Entities;
using ScriptableObjects;
using StateManager;
using UnityEngine;

namespace WorldEvents
{
    /// <summary>
    /// Places an entity from the enemies database on a tile (see <see cref="PlayingState.TryPlaceEntity"/>). The
    /// entry's side must match. Nothing is placed if someone is standing on the tile by the time the event resolves.
    /// </summary>
    public class PlaceEntityWorldEvent : AbstractWorldEvent
    {
        public override float DurationSeconds => WorldEventTiming.BeatSeconds;

        public string EntryName { get; }
        public EnemiesData.Side Side { get; }
        public Vector2Int TargetPosition { get; }

        public PlaceEntityWorldEvent(string entryName, EnemiesData.Side side, Vector2Int targetPosition)
        {
            EntryName = entryName;
            Side = side;
            TargetPosition = targetPosition;
        }
    
        public override void Activate(AbstractEntity entity)
        {
            if (GameStateManager.Instance == null)
                return;

            PlayingState state = GameStateManager.Instance.GetCurrent<PlayingState>();
            state?.TryPlaceEntity(EntryName, Side, TargetPosition, out _);
        }
    }
}
