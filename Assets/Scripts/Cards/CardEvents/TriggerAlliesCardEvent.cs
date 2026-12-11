using StateManager;
using Entities;

namespace Cards.CardEvents
{
    /// <summary>
    /// Makes every living ally spawned from the named enemies database entry take an extra turn now
    /// (see <see cref="PlayingState.TriggerAllies"/>). The allies act over the next moments, not
    /// instantly, and the player can't act until they're done.
    /// </summary>
    public class TriggerAlliesCardEvent : AbstractCardEvent
    {
        public string AllyName { get; }

        public TriggerAlliesCardEvent(string allyName)
        {
            AllyName = allyName;
        }

        public override void Activate(AbstractEntity entity)
        {
            if (GameStateManager.Instance == null || !GameStateManager.Instance.IsCurrent<PlayingState>())
                return;

            GameStateManager.Instance.GetCurrent<PlayingState>().TriggerAllies(AllyName);
        }
    }
}
