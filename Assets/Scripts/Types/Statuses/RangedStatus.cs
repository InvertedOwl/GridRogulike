using System.Collections.Generic;
using Cards;
using Cards.CardList;
using WorldEvents;
using Entities;

namespace Types.Statuses
{
    public class RangedStatus : AbstractStatus
    {
        public RangedStatus(int amount)
        {
            Amount = amount;
        }

        public override List<AbstractWorldEvent> Modify(List<AbstractWorldEvent> worldEvents)
        {
            foreach (AbstractWorldEvent worldEvent in worldEvents)
            {
                if (worldEvent is AttackWorldEvent attackWorldEvent &&
                    !attackWorldEvent.usePosition &&
                    attackWorldEvent.distance > 0)
                {
                    attackWorldEvent.distance += Amount;
                }
            }

            return worldEvents;
        }

        public override void OnEndTurn()
        {
        }

        public override TargetDefinition ModifyTargetDefinition(TargetDefinition targetDefinition, CardPlayContext context)
        {
            if (targetDefinition == null ||
                Amount <= 0 ||
                !targetDefinition.MaxRange.HasValue ||
                targetDefinition.TargetType is not (TargetType.AnyEnemy or TargetType.EveryEnemy or TargetType.RandomEnemy))
            {
                return targetDefinition;
            }

            TargetDefinition modified = targetDefinition.Copy();
            modified.MaxRange = modified.MaxRange.Value + Amount;
            return modified;
        }

        public static void ConsumeAfterAttack(AbstractEntity entity)
        {
            if (entity == null ||
                entity.entityType != EntityType.Player ||
                entity.statusManager == null)
            {
                return;
            }

            foreach (AbstractStatus status in entity.statusManager.statusList)
            {
                if (status is RangedStatus rangedStatus && rangedStatus.Amount > 0)
                {
                    rangedStatus.Amount = 0;
                    return;
                }
            }
        }
    }
}
