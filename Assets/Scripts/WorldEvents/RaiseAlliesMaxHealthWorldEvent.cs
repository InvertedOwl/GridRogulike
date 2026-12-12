using Entities;
using StateManager;

namespace WorldEvents
{
    /// <summary>
    /// Every living ally spawned from the named enemies database entry (like "Turret") gains <see cref="Amount"/>
    /// max health, and the same amount of health. Allies only last one combat, so this does too.
    /// </summary>
    public class RaiseAlliesMaxHealthWorldEvent : AbstractWorldEvent
    {
        public override float DurationSeconds => WorldEventTiming.BeatSeconds;

        public string AllyName { get; }
        public int Amount { get; }

        public RaiseAlliesMaxHealthWorldEvent(string allyName, int amount)
        {
            AllyName = allyName;
            Amount = amount;
        }

        public override void Activate(AbstractEntity entity)
        {
            if (GameStateManager.Instance == null || !GameStateManager.Instance.IsCurrent<PlayingState>())
                return;

            foreach (NonPlayerEntity ally in GameStateManager.Instance.GetCurrent<PlayingState>().LivingAllies(AllyName))
            {
                // Max first: health can't go above it.
                ally.initialHealth += Amount;
                ally.Health += Amount;
            }
        }
    }
}
