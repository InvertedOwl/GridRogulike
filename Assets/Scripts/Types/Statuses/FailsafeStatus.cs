using System.Collections.Generic;
using UnityEngine;
using WorldEvents;

namespace Types.Statuses
{
    /// <summary>
    /// The holder locks down once it has lost Amount health in a turn: anything past that is ignored until its own
    /// next turn starts. Bursting it down in one turn doesn't work; steady damage over several turns does. Shield
    /// soaks damage as usual before this counts anything.
    /// </summary>
    public class FailsafeStatus : AbstractStatus
    {
        private float _takenThisTurn;

        public FailsafeStatus(int amount)
        {
            Amount = amount;
        }

        public override string IconKey => "hourglass";

        public override float LimitHealthDamage(float damage)
        {
            float allowed = Mathf.Min(damage, Mathf.Max(0f, Amount - _takenThisTurn));
            _takenThisTurn += allowed;
            return allowed;
        }

        public override void OnStartTurn()
        {
            _takenThisTurn = 0f;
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
