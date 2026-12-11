using Cards.Actions;
using Types.Tiles;
using UnityEngine;

namespace Entities.Enemies
{
    [CreateAssetMenu(fileName = "PlaceBattleTileRule", menuName = "Game/Enemy Brain/Rules/Utility/Place Battle Tile")]
    public class PlaceBattleTileRule : EnemyBrainUtilityRule
    {
        [SerializeField, AllowTileTargets] private EnemyBrainTargetSelector targetSelector = EnemyBrainTargetSelector.Player;
        [SerializeField, Min(1), Tooltip("Used by Random Empty Tile In Range: how many steps from the enemy the tile can be. Walls block the way; height doesn't count.")]
        private int tileRange = 3;
        [SerializeField] private string battleTileId = BattleTileData.PrimedAttackId;
        [SerializeField, Tooltip("Use -1 to use the battle tile definition's default power.")]
        private int power = -1;
        [SerializeField] private bool replaceExisting = true;
        [SerializeField] private int baseCost = 1;
        [SerializeField] private string color = "basic";

        public override bool TryPlan(EnemyTurnContext context)
        {
            if (context == null ||
                context.State == null ||
                !BattleTileData.TryGet(battleTileId, out _) ||
                !TrySelectTargetTile(
                    context,
                    targetSelector,
                    tileRange,
                    tile => CanPlaceAt(context, tile),
                    out Vector2Int targetPosition))
            {
                return false;
            }

            return TryAddUtilityAction(
                context,
                new PlaceBattleTileAction(
                    baseCost,
                    color,
                    context.Self,
                    battleTileId,
                    targetPosition,
                    power,
                    replaceExisting));
        }

        private bool CanPlaceAt(EnemyTurnContext context, Vector2Int tile)
        {
            if (!context.State.BattleTiles.CanPlace(battleTileId, tile, context.Self, replaceExisting))
                return false;

            // Entity targets keep their tile even when another placement is planned there.
            return !EnemyBrainTargeting.IsTileSelector(targetSelector) ||
                   !IsClaimedByPlannedBattleTile(context, tile);
        }

        // A tile some enemy (this one included) already plans to place a battle tile on, so random
        // picks spread out instead of stacking on one tile.
        private static bool IsClaimedByPlannedBattleTile(EnemyTurnContext context, Vector2Int tile)
        {
            foreach (AbstractAction action in context.PlannedActions)
            {
                if (action is PlaceBattleTileAction place && place.TargetPosition == tile)
                    return true;
            }

            foreach (AbstractEntity entity in context.State.GetEntities())
            {
                if (entity == null || entity == context.Self || entity.Health <= 0 || entity.plannedAction == null)
                    continue;

                foreach (AbstractAction action in entity.plannedAction)
                {
                    if (action is PlaceBattleTileAction place && place.TargetPosition == tile)
                        return true;
                }
            }

            return false;
        }
    }
}
