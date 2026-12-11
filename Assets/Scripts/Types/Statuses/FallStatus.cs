using System.Collections.Generic;
using WorldEvents;

namespace Types.Statuses
{
    public class FallStatus : AbstractStatus
    {
        private const int FallDamage = 999;

        public FallStatus(int amount)
        {
            Amount = amount;
        }

        public override List<AbstractWorldEvent> Modify(List<AbstractWorldEvent> worldEvent)
        {
            return worldEvent;
        }

        public override void OnEndTurn()
        {
            Amount -= 1;

            if (Amount <= 0)
                Entity?.Damage(FallDamage);
        }
    }
}
