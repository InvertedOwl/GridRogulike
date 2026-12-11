using System.Collections.Generic;
using WorldEvents;

namespace Types.Statuses
{
    public class PoisonStatus : AbstractStatus
    {
        public PoisonStatus(int amount)
        {
            this.Amount = amount;
        }
        
        public override List<AbstractWorldEvent> Modify(List<AbstractWorldEvent> worldEvent)
        {
            return worldEvent;
        }

        public override void OnEndTurn()
        {
            this.Entity.Damage(Amount);
            Amount -= 1;
        }
    }
}