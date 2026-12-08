using UnityEngine;

namespace Entities.Enemies
{

    public abstract class EnemyBrainRule : ScriptableObject
    {
        public abstract bool TryPlan(EnemyTurnContext context);

        protected bool TrySelectTarget(
            EnemyTurnContext context,
            EnemyBrainTargetSelector selector,
            out AbstractEntity target)
        {
            return EnemyBrainTargeting.TrySelectTarget(context, selector, out target);
        }

        // For rules that act on a tile: mark the selector field [AllowTileTargets] to offer the tile selectors.
        protected bool TrySelectTargetTile(
            EnemyTurnContext context,
            EnemyBrainTargetSelector selector,
            int range,
            System.Func<Vector2Int, bool> canUseTile,
            out Vector2Int tile)
        {
            return EnemyBrainTargeting.TrySelectTargetTile(context, selector, range, canUseTile, out tile);
        }

        // The last living enemy, or for an ally the last living ally.
        protected bool IsAlone(EnemyTurnContext context)
        {
            return EnemyBrainTargeting.CountLivingOfOwnType(context) <= 1;
        }
    }
}