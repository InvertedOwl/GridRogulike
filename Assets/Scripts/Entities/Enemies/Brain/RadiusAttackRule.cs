using System.Collections.Generic;
using System.Linq;
using Grid;
using UnityEngine;

namespace Entities.Enemies
{
    // Hits every tile within the radius of the enemy at once, like a blast around it. Distance is counted
    // in steps across the board, so walls block the blast; height doesn't change it. Tiles holding the
    // enemy's allies are left out.
    [CreateAssetMenu(fileName = "RadiusAttackRule", menuName = "Game/Enemy Brain/Rules/Attack/Radius Attack")]
    public class RadiusAttackRule : EnemyBrainAttackRule
    {
        [SerializeField] private EnemyBrainTargetSelector targetSelector = EnemyBrainTargetSelector.Player;
        [SerializeField] private int damage = 10;
        [SerializeField, Min(1), Tooltip("Every tile this many steps or fewer from the enemy is hit.")]
        private int radius = 2;
        [SerializeField] private int baseCost = 1;
        [SerializeField] private string color = "basic";

        public override bool TryPlan(EnemyTurnContext context)
        {
            if (context == null ||
                HexGridManager.Instance == null ||
                !TrySelectAttackTarget(context, targetSelector, out AbstractEntity target))
            {
                return false;
            }

            Vector2Int targetPosition = context.GetEntityPosition(target);
            List<Vector2Int> tiles = GetTilesInRadius(context, Mathf.Max(1, radius), targetPosition);

            // Without Always Plan, only blast when the target is caught in it.
            if (!tiles.Contains(targetPosition) && !AlwaysPlan)
                return false;

            return TryAddAreaAttack(context, tiles, damage, baseCost, color);
        }

        // The tiles in range, the target's tile first so the enemy's wind-up leans toward it.
        private List<Vector2Int> GetTilesInRadius(EnemyTurnContext context, int range, Vector2Int targetPosition)
        {
            Dictionary<Vector2Int, int> distances =
                HexGridManager.Instance.CalculateDistanceMap(context.SimulatedPosition, new List<Vector2Int>());

            return distances
                .Where(entry => entry.Value >= 1 && entry.Value <= range && CanPlanAttackAt(context, entry.Key))
                .OrderBy(entry => entry.Key == targetPosition ? 0 : 1)
                .ThenBy(entry => entry.Value)
                .Select(entry => entry.Key)
                .ToList();
        }
    }
}
