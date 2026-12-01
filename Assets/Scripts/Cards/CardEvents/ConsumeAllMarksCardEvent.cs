using System.Linq;
using Entities;
using StateManager;
using Types.Statuses;

namespace Cards.CardEvents
{
    // Clears the Mark from every entity on the board. The entity the event runs for is ignored:
    // the event finds the Marked entities itself.
    public class ConsumeAllMarksCardEvent : AbstractCardEvent
    {
        public override void Activate(AbstractEntity entity)
        {
            if (GameStateManager.Instance == null || !GameStateManager.Instance.IsCurrent<PlayingState>())
                return;

            PlayingState playingState = GameStateManager.Instance.GetCurrent<PlayingState>();
            if (playingState?.GetEntities() == null)
                return;

            // Consuming a Mark updates the entity's status list, so walk a copy of the board.
            foreach (AbstractEntity boardEntity in playingState.GetEntities().ToList())
                MarkedStatus.GetActiveMark(boardEntity)?.Consume();
        }
    }
}
