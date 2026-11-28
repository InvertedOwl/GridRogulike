using System.Collections.Generic;
using Cards.CardEvents;
using Entities;

namespace Types.Statuses
{
    public class MarkedStatus : AbstractStatus
    {
        public MarkedStatus()
        {
            Amount = 1;
        }

        public override void OnApply(AbstractEntity entity, int amountAdded)
        {
            // Mark is a state, not a stackable status.
            Amount = 1;
            entity.GetComponent<Entities.MarkIndicator>()?.SetMarked(true);
        }

        public override bool ModifyIncomingAttack(AttackCardEvent attackEvent, bool previewMode)
        {
            if (Amount <= 0 || attackEvent == null)
                return false;

            attackEvent.amount *= 2;

            if (!previewMode)
            {
                Amount = 0;
                Entity?.GetComponent<Entities.MarkIndicator>()?.SetMarked(false);
                if (Entity?.statusManager != null)
                    Entity.statusManager.UpdateStatuses(Entity.statusManager.statusList);
            }

            return true;
        }

        public override List<AbstractCardEvent> Modify(List<AbstractCardEvent> cardEvents)
        {
            return cardEvents;
        }

        public override void OnEndTurn()
        {
            // Mark persists until the enemy is attacked.
        }
    }
}
