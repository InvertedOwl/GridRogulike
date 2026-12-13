using Entities;
using StateManager;

namespace WorldEvents
{
    /// <summary>
    /// A crystal bursting, a beat after the hit that set it off (see <see cref="StateManager.Combat.CrystalBursts"/>):
    /// it attacks every enemy and every other crystal within <see cref="radius"/> for <see cref="damage"/>.
    /// It goes through the pipeline with the crystal as the source before it lands, so a status can change the
    /// burst there (a power that makes crystals hit harder raises <see cref="damage"/>).
    /// Resolve it with the crystal as the source entity.
    /// </summary>
    public class CrystalBurstWorldEvent : AbstractWorldEvent
    {
        public override float DurationSeconds => WorldEventTiming.BeatSeconds;

        /// <summary>How far the burst reaches, in tiles from the crystal.</summary>
        public int radius;

        /// <summary>How much each target the burst reaches is attacked for.</summary>
        public int damage;

        public CrystalBurstWorldEvent(int radius, int damage)
        {
            this.radius = radius;
            this.damage = damage;
        }

        public override void Activate(AbstractEntity entity)
        {
            ActivateWithResult(entity, new WorldEventContext());
        }

        public override WorldEventResult ActivateWithResult(AbstractEntity entity, WorldEventContext context)
        {
            if (GameStateManager.Instance != null && GameStateManager.Instance.GetCurrent<PlayingState>() is { } playing)
                playing.Crystals.Burst(entity, radius, damage, context ?? new WorldEventContext());

            return new WorldEventResult(this);
        }
    }
}
