using System;
using System.Collections.Generic;
using Cards.Actions;
using WorldEvents;
using UnityEngine;

namespace Types.Statuses
{
    public class BuffedStatus : AbstractStatus
    {
        public BuffedStatus(int amount)
        {
            this.Amount = amount;
        }
        
        public override List<AbstractWorldEvent> Modify(List<AbstractWorldEvent> worldEvents)
        {
            foreach (AbstractWorldEvent worldEvent in worldEvents)
            {
                if (worldEvent is AttackWorldEvent attackWorldEvent)
                {
                    attackWorldEvent.amount += Amount;
                }
            }
            
            return worldEvents;
        }

        public override void OnEndTurn()
        {
        }
    }
}