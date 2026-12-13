using System.Collections.Generic;
using System.Linq;
using Entities;
using StateManager;
using UnityEngine;
using Util;
using WorldEvents;

namespace Types.Statuses
{
    public class ResonancePower : PowerStatus
    {
        public ResonancePower(int amount = 1) : base(amount)
        {
        }

        public override string PowerName => "Resonance";

        public override string Description => "Crystals deal an additional " + 5 * Amount + " damage";
        public override Color Color => HexColorUtility.HexToColor("#5f769c");
    

        public override List<AbstractWorldEvent> ModifyAnyPlay(List<AbstractWorldEvent> worldEvent, AbstractEntity owner, AbstractEntity actor, bool previewMode)
        {
            foreach (AbstractWorldEvent ev in worldEvent)
            {
                if (ev is CrystalBurstWorldEvent crystalBurst)
                {
                    crystalBurst.damage += 5 * Amount;
                }
            }


            return worldEvent;
        }
    }
}
