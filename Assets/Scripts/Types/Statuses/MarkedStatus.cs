using System.Collections.Generic;
using WorldEvents;
using Entities;

namespace Types.Statuses
{
    // Marked enemies take double damage from every attack in the next card that attacks them,
    // then the Mark is removed. Mark lasts between turns until that happens.
    public class MarkedStatus : AbstractStatus
    {
        // Set when this Mark doubles an attack during the current play. The Mark stays on until
        // the play finishes, so every hit from that card is doubled, then OnCardResolved removes it.
        private bool _usedThisCard;

        public MarkedStatus()
        {
            Amount = 1;
        }

        public override void OnApply(AbstractEntity entity, int amountAdded)
        {
            // Mark is a state, not a stackable status.
            Amount = 1;

            // A Mark applied (or re-applied) mid-card is a fresh Mark. This is what lets the Mark
            // card hit an already-marked enemy, use up that Mark, and leave it marked again.
            _usedThisCard = false;

            entity.GetComponent<GOList>().GetValue("MarkedIcon").SetActive(true);
            VigilancePower.OnMarkChanged(entity);
        }

        public override bool ModifyIncomingAttack(AttackWorldEvent attackEvent, AbstractEntity attacker, bool previewMode)
        {
            if (Amount <= 0 || attackEvent == null)
                return false;

            attackEvent.amount *= 2;

            if (!previewMode)
                _usedThisCard = true;

            return true;
        }

        public override void OnCardResolved(WorldEventContext context)
        {
            if (!_usedThisCard)
                return;

            _usedThisCard = false;
            Remove();
        }

        // The entity's Mark if it is currently Marked, otherwise null.
        public static MarkedStatus GetActiveMark(AbstractEntity entity)
        {
            if (entity?.statusManager == null)
                return null;

            foreach (AbstractStatus status in entity.statusManager.statusList)
            {
                if (status is MarkedStatus mark && mark.Amount > 0)
                    return mark;
            }

            return null;
        }

        // Removes the Mark without an attack using it up (see ConsumeAllMarksWorldEvent).
        public void Consume()
        {
            if (Amount <= 0)
                return;

            _usedThisCard = false;
            Remove();
        }

        private void Remove()
        {
            Amount = 0;
            Entity?.GetComponent<Entities.MarkIndicator>()?.SetMarked(false);
            if (Entity?.statusManager != null)
                Entity.statusManager.UpdateStatuses(Entity.statusManager.statusList);

            Entity?.GetComponent<GOList>().GetValue("MarkedIcon").SetActive(false);
            VigilancePower.OnMarkChanged(Entity);
        }

        public override List<AbstractWorldEvent> Modify(List<AbstractWorldEvent> worldEvents)
        {
            return worldEvents;
        }

        public override void OnEndTurn()
        {
            // Mark persists between turns until a card attacks the marked entity.
        }
    }
}
