using System.Linq;
using Cards.CardStatuses;
using UnityEngine;

namespace Entities.Enemies
{
    // Gives a random card in the target's hand a card status (Burning, Sticky, ...). Only the player has
    // a hand, so the rule passes when the target isn't the player. The status lands when the player
    // next draws, since their hand is already discarded by the time enemies act.
    [CreateAssetMenu(fileName = "AddCardStatusToTargetRule", menuName = "Game/Enemy Brain/Rules/Utility/Add Card Status To Target")]
    public class AddCardStatusToTargetRule : EnemyBrainUtilityRule
    {
        [SerializeField] private EnemyBrainTargetSelector targetSelector = EnemyBrainTargetSelector.Player;
        [SerializeField, Tooltip("Use -1 for any distance.")] private int range = -1;
        [SerializeField, CardStatusKey] private string cardStatus = "burning";
        [SerializeField] private int baseCost = 1;
        [SerializeField] private string color = "basic";

        public override bool TryPlan(EnemyTurnContext context)
        {
            if (!CardStatusDatabase.StatusKeys.Contains(cardStatus))
                return false;

            if (!TrySelectUtilityTarget(context, targetSelector, out AbstractEntity target) ||
                target.entityType != EntityType.Player)
            {
                return false;
            }

            if (range >= 0 && !IsTargetInRange(context, target, range, out _))
                return false;

            return TryAddCardStatusToTarget(context, target, cardStatus, baseCost, color);
        }
    }
}
