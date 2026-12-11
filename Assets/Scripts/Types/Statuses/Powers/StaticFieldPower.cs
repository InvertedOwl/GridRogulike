using System.Collections.Generic;
using Cards.Actions;
using UnityEngine;
using Util;

namespace Types.Statuses
{
    /// <summary>At the end of your turn, deals Amount damage to every enemy within 1.</summary>
    public class StaticFieldPower : PowerStatus
    {
        private const int Radius = 1;
        private const string HitFxKey = "LaserExplosionBlue";

        public StaticFieldPower(int amount) : base(amount)
        {
        }

        public override string PowerName => "Static Field";

        public override string Description =>
            "At the end of your turn, " + Amount + " <attack> within " + Radius + "<within>";

        public override Color Color => HexColorUtility.HexToColor("#2f5fb8");

        protected override List<AbstractAction> CreateTriggerActions()
        {
            return new List<AbstractAction>
            {
                new AttackRadiusAction(0, "basic", Entity, Radius, Amount, HitFxKey)
            };
        }

        public override void OnEndTurn()
        {
            Fire();
        }
    }
}
