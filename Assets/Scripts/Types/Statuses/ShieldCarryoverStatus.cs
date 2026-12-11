using System.Collections.Generic;
using WorldEvents;
using Entities;

namespace Types.Statuses
{
    public class ShieldCarryoverStatus : AbstractStatus
    {
        public ShieldCarryoverStatus(int amount)
        {
            Amount = amount;
        }

        public override List<AbstractWorldEvent> Modify(List<AbstractWorldEvent> worldEvent)
        {
            return worldEvent;
        }

        public override bool PreservesShieldOnStartTurn(AbstractEntity entity)
        {
            return Amount > 0;
        }

        public override void OnShieldPreservedStartTurn()
        {
            Amount -= 1;
        }

        public override void OnEndTurn()
        {
        }
    }
}
