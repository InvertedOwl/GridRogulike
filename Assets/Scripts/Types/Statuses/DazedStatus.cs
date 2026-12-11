using System.Collections.Generic;
using System.Linq;
using WorldEvents;

namespace Types.Statuses
{
    public class DazedStatus : AbstractStatus
    {
        private RandomState random;
        public DazedStatus(int amount, RandomState random)
        {
            this.Amount = amount;
            this.random = random;
        }
        
        public override List<AbstractWorldEvent> Modify(List<AbstractWorldEvent> worldEvents)
        {
            return Modify(worldEvents, false);
        }

        public override List<AbstractWorldEvent> Modify(List<AbstractWorldEvent> worldEvents, bool previewMode)
        {
            List<AbstractWorldEvent> gainStepsWorldEvents = new List<AbstractWorldEvent>();
            RandomState modifyRandom = GetModifyRandom(previewMode);

            int amounttodaze = Amount;
            
            foreach (AbstractWorldEvent worldEvent in worldEvents)
            {
                if (amounttodaze == 0)
                {
                    continue;
                }
                
                if (worldEvent is GainStepsWorldEvent gainStepsWorldEvent)
                {
                    gainStepsWorldEvents.Add(gainStepsWorldEvent);
                    amounttodaze--;

                }
                if (worldEvent is MoveWorldEvent || worldEvent is RandomMoveWorldEvent)
                {
                    gainStepsWorldEvents.Add(worldEvent);
                    amounttodaze--;
                }
            }

            foreach (AbstractWorldEvent blockedEvent in gainStepsWorldEvents)
            {
                worldEvents.Add(new RandomMoveWorldEvent(1, modifyRandom)
                {
                    PreviewSourceActionIndex = blockedEvent.PreviewSourceActionIndex
                });
            }

            if (gainStepsWorldEvents.Count > 0)
                worldEvents.Add(new ModifyStatusAmountWorldEvent(this, -gainStepsWorldEvents.Count));
            
            worldEvents = worldEvents.Except(gainStepsWorldEvents).ToList();
            
            return worldEvents;
        }

        private RandomState GetModifyRandom(bool previewMode)
        {
            if (random == null)
            {
                random = RunInfo.NewRandom("dazed");
            }

            return previewMode ? random.Clone() : random;
        }

        public override void OnEndTurn()
        {
        }
    }
}
