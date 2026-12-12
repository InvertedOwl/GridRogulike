using Entities;
using StateManager;

namespace WorldEvents
{
    /// <summary>
    /// A crystal bursting, a beat after the hit that set it off (see <see cref="StateManager.Combat.CrystalBursts"/>).
    /// Resolve it with the crystal as the source entity.
    /// </summary>
    public class CrystalBurstWorldEvent : AbstractWorldEvent
    {
        public override float DurationSeconds => WorldEventTiming.BeatSeconds;

        public override void Activate(AbstractEntity entity)
        {
            ActivateWithResult(entity, new WorldEventContext());
        }

        public override WorldEventResult ActivateWithResult(AbstractEntity entity, WorldEventContext context)
        {
            if (GameStateManager.Instance != null && GameStateManager.Instance.GetCurrent<PlayingState>() is { } playing)
                playing.Crystals.Burst(entity, context ?? new WorldEventContext());

            return new WorldEventResult(this);
        }
    }
}
