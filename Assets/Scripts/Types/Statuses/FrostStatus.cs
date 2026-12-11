using System.Collections.Generic;
using WorldEvents;
using Entities;
using UnityEngine;

namespace Types.Statuses
{
    public class FrostStatus : AbstractStatus
    {
        public FrostStatus(int amount)
        {
            this.Amount = amount;
        }
        
        public override List<AbstractWorldEvent> Modify(List<AbstractWorldEvent> worldEvents)
        {
            List<AbstractWorldEvent> newEvents = new List<AbstractWorldEvent>(worldEvents);
            List<AbstractWorldEvent> stepOrMove = new List<AbstractWorldEvent>();
            foreach (AbstractWorldEvent worldEvent in worldEvents)
            {
                if (worldEvent is GainStepsWorldEvent || worldEvent is MoveWorldEvent || worldEvent is RandomMoveWorldEvent){
                    stepOrMove.Add(worldEvent);
                }
            }
            
            if (stepOrMove.Count > 0)
                newEvents.Add(new ModifyStatusAmountWorldEvent(this, -stepOrMove.Count));

            newEvents.RemoveAll((item) => stepOrMove.Contains(item));
            return newEvents;
        }

        public override bool BlocksMovement(AbstractEntity entity, int distance)
        {
            if (Amount <= 0)
                return false;

            Amount -= Mathf.Max(1, distance);
            return true;
        }

        public override void OnEndTurn()
        {
        }
    }
}
