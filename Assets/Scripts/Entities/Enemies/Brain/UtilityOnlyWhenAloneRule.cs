using UnityEngine;

namespace Entities.Enemies
{
    public class UtilityOnlyWhenAloneRule : EnemyBrainUtilityRule
    {
        [SerializeField] private EnemyBrainUtilityRule innerRule;

        public override bool TryPlan(EnemyTurnContext context)
        {
            if (innerRule == null || innerRule == this || !IsAlone(context))
                return false;

            return innerRule.TryPlan(context);
        }
    }
}
