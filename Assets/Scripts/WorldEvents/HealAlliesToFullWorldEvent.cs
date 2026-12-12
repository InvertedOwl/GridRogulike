using Entities;
using StateManager;

namespace WorldEvents
{
    /// <summary>
    /// Heals every living ally spawned from the named enemies database entry (like "Turret") to its max health.
    /// </summary>
    public class HealAlliesToFullWorldEvent : AbstractWorldEvent
    {
        public override float DurationSeconds => WorldEventTiming.BeatSeconds;

        public string AllyName { get; }

        public HealAlliesToFullWorldEvent(string allyName)
        {
            AllyName = allyName;
        }

        public override void Activate(AbstractEntity entity)
        {
            if (GameStateManager.Instance == null || !GameStateManager.Instance.IsCurrent<PlayingState>())
                return;

            foreach (NonPlayerEntity ally in GameStateManager.Instance.GetCurrent<PlayingState>().LivingAllies(AllyName))
                ally.Health = ally.initialHealth;
        }
    }
}
