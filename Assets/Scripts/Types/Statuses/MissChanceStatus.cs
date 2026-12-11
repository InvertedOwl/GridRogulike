using System.Collections.Generic;
using System.Linq;
using WorldEvents;
using UnityEngine;

namespace Types.Statuses
{
    public abstract class MissChanceStatus : AbstractStatus
    {
        private readonly RandomState _random;

        protected MissChanceStatus(int amount, RandomState random, string randomKey)
        {
            Amount = Mathf.Max(1, amount);
            _random = random ?? RunInfo.NewRandom(randomKey);
        }

        protected abstract int MissChancePercent { get; }

        public override List<AbstractWorldEvent> Modify(List<AbstractWorldEvent> worldEvents)
        {
            return Modify(worldEvents, false);
        }

        public override List<AbstractWorldEvent> Modify(List<AbstractWorldEvent> worldEvents, bool previewMode)
        {
            if (previewMode || Amount <= 0)
                return worldEvents;

            List<AbstractWorldEvent> modifiedEvents = new List<AbstractWorldEvent>(worldEvents);
            int missChance = Mathf.Clamp(MissChancePercent, 0, 100);
            foreach (AttackWorldEvent attackWorldEvent in worldEvents.OfType<AttackWorldEvent>())
            {
                if (_random.Next(100) < missChance)
                    modifiedEvents.Remove(attackWorldEvent);
            }

            return modifiedEvents;
        }

        public override void OnEndTurn()
        {
        }
    }
}
