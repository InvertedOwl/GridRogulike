using System.Collections.Generic;
using WorldEvents;
namespace Types.Statuses
{
    public class SleepyStatus : AbstractStatus
    {
        public SleepyStatus(int amount)
        {
            Amount = amount;
        }

        public override int ModifyDrawCount(int drawCount)
        {
            return drawCount - Amount;
        }

        public override List<AbstractWorldEvent> Modify(List<AbstractWorldEvent> worldEvent)
        {
            return worldEvent;
        }

        public override void OnEndTurn()
        {
        }
    }
}
