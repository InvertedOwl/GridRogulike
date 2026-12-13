using System;
using System.Collections.Generic;
using System.Linq;
using Grid;
using UnityEngine;

namespace Entities.Enemies
{
    public enum EnemyBrainTargetSelector
    {
        Player,
        Self,
        ClosestOpponent,
        ClosestAlly,
        LowestHealthAlly,
        ClosestNeutral,
        RandomOpponent,

        // Tile selectors pick a board tile instead of an entity. Only fields marked
        // [AllowTileTargets] offer them; rules that need an entity find nothing with them.
        RandomEmptyTileInRange,
        RandomEmptyTileOnBoard
    }

    // Marks a target selector field whose rule can act on a tile, so the tile selectors are offered.
    [AttributeUsage(AttributeTargets.Field)]
    public sealed class AllowTileTargetsAttribute : Attribute
    {
    }

    public static class EnemyBrainTargeting
    {
        public static bool IsTileSelector(EnemyBrainTargetSelector selector)
        {
            return selector == EnemyBrainTargetSelector.RandomEmptyTileInRange ||
                   selector == EnemyBrainTargetSelector.RandomEmptyTileOnBoard;
        }

        /// <summary>
        /// Picks a board tile. Entity selectors give the tile the entity will stand on; the tile selectors
        /// pick at random among empty tiles (no entity, no battle tile), within <paramref name="range"/>
        /// steps of the enemy for <see cref="EnemyBrainTargetSelector.RandomEmptyTileInRange"/>.
        /// <paramref name="canUseTile"/> narrows the choice to tiles the rule can act on.
        /// </summary>
        public static bool TrySelectTargetTile(
            EnemyTurnContext context,
            EnemyBrainTargetSelector selector,
            int range,
            Func<Vector2Int, bool> canUseTile,
            out Vector2Int tile)
        {
            tile = default;
            if (context == null || context.Self == null || context.State == null)
                return false;

            if (!IsTileSelector(selector))
            {
                if (!TrySelectTarget(context, selector, out AbstractEntity target))
                    return false;

                tile = context.GetEntityPosition(target);
                return canUseTile == null || canUseTile(tile);
            }

            int maxDistance = selector == EnemyBrainTargetSelector.RandomEmptyTileInRange
                ? Mathf.Max(1, range)
                : -1;
            List<Vector2Int> candidates = GetEmptyTiles(context, maxDistance)
                .Where(candidate => canUseTile == null || canUseTile(candidate))
                .ToList();

            if (candidates.Count == 0)
                return false;

            tile = candidates[context.PlanningRandom.Next(0, candidates.Count)];
            return true;
        }

        // Empty board tiles, all of them or those at most maxDistance steps from the enemy (walls block
        // the way, height doesn't add to it). Sorted so the same board always gives the same order.
        private static IEnumerable<Vector2Int> GetEmptyTiles(EnemyTurnContext context, int maxDistance)
        {
            if (HexGridManager.Instance == null)
                return Enumerable.Empty<Vector2Int>();

            IEnumerable<Vector2Int> tiles = maxDistance >= 0
                ? HexGridManager.Instance
                    .CalculateDistanceMap(context.SimulatedPosition, new List<Vector2Int>())
                    .Where(entry => entry.Value >= 1 && entry.Value <= maxDistance)
                    .Select(entry => entry.Key)
                : HexGridManager.Instance.GetAllGridPositions();

            return tiles
                .Where(tile => IsEmptyTile(context, tile))
                .OrderBy(tile => tile.x)
                .ThenBy(tile => tile.y);
        }

        private static bool IsEmptyTile(EnemyTurnContext context, Vector2Int tile)
        {
            return context.IsBoardPosition(tile) &&
                   tile != context.SimulatedPosition &&
                   !context.IsOccupied(tile) &&
                   !context.State.BattleTiles.Has(tile);
        }

        public static bool TrySelectTarget(
            EnemyTurnContext context,
            EnemyBrainTargetSelector selector,
            out AbstractEntity target)
        {
            target = null;
            if (context == null || context.Self == null || context.State == null)
                return false;

            switch (selector)
            {
                case EnemyBrainTargetSelector.Player:
                    target = IsLiving(context.State.player) ? context.State.player : null;
                    return target != null;

                case EnemyBrainTargetSelector.Self:
                    target = context.Self;
                    return IsLiving(target);

                case EnemyBrainTargetSelector.ClosestOpponent:
                    return TryGetClosest(context, IsOpponent, out target);

                case EnemyBrainTargetSelector.ClosestAlly:
                    return TryGetClosest(context, IsAlly, out target);

                case EnemyBrainTargetSelector.LowestHealthAlly:
                    return TryGetLowestHealth(context, IsAlly, out target);

                case EnemyBrainTargetSelector.ClosestNeutral:
                    return TryGetClosest(context, IsNeutral, out target);

                case EnemyBrainTargetSelector.RandomOpponent:
                    return TryGetRandom(context, IsOpponent, out target);

                default:
                    return false;
            }
        }

        // Every living opponent of this entity: the player and allies for an enemy, enemies for an ally.
        public static List<AbstractEntity> LivingOpponents(EnemyTurnContext context)
        {
            List<AbstractEntity> opponents = new List<AbstractEntity>();
            if (context?.State == null || context.Self == null)
                return opponents;

            foreach (AbstractEntity entity in context.State.GetEntities())
            {
                if (IsOpponent(context, entity))
                    opponents.Add(entity);
            }

            return opponents;
        }

        // Living entities of the same type as this one, itself included: enemies for an enemy, allies for
        // an ally. The player doesn't count for an ally, so an ally is alone once it's the last ally left.
        public static int CountLivingOfOwnType(EnemyTurnContext context)
        {
            if (context?.State == null || context.Self == null)
                return 0;

            int count = 0;
            foreach (AbstractEntity entity in context.State.GetEntities())
            {
                if (IsLiving(entity) && entity.entityType == context.Self.entityType)
                    count++;
            }

            return count;
        }

        private delegate bool TargetFilter(EnemyTurnContext context, AbstractEntity entity);

        private static bool TryGetClosest(EnemyTurnContext context, TargetFilter filter, out AbstractEntity target)
        {
            target = null;
            int bestDistance = int.MaxValue;

            foreach (AbstractEntity entity in context.State.GetEntities())
            {
                if (!filter(context, entity))
                    continue;

                if (!TryGetPathDistance(context, entity, out int distance))
                    continue;

                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    target = entity;
                }
            }

            return target != null;
        }

        private static bool TryGetLowestHealth(EnemyTurnContext context, TargetFilter filter, out AbstractEntity target)
        {
            target = null;
            float lowestHealth = float.MaxValue;

            foreach (AbstractEntity entity in context.State.GetEntities())
            {
                if (!filter(context, entity))
                    continue;

                if (entity.Health < lowestHealth)
                {
                    lowestHealth = entity.Health;
                    target = entity;
                }
            }

            return target != null;
        }

        private static bool TryGetRandom(EnemyTurnContext context, TargetFilter filter, out AbstractEntity target)
        {
            target = null;
            List<AbstractEntity> candidates = new List<AbstractEntity>();

            foreach (AbstractEntity entity in context.State.GetEntities())
            {
                if (filter(context, entity))
                    candidates.Add(entity);
            }

            if (candidates.Count == 0)
                return false;

            int index = context.PlanningRandom.Next(0, candidates.Count);
            target = candidates[index];
            return true;
        }

        private static bool TryGetPathDistance(
            EnemyTurnContext context,
            AbstractEntity target,
            out int distance)
        {
            distance = -1;
            if (target == null || HexGridManager.Instance == null)
                return false;

            Dictionary<Vector2Int, int> distanceMap =
                HexGridManager.Instance.CalculateDistanceMap(
                    context.GetEntityPosition(target),
                    context.GetBlockers(target));

            return distanceMap.TryGetValue(context.SimulatedPosition, out distance) && distance >= 0;
        }

        private static bool IsLiving(AbstractEntity entity)
        {
            return entity != null && entity.Health > 0;
        }

        // An enemy's opponents are the player and allies; an ally's are the enemies.
        private static bool IsOpponent(EnemyTurnContext context, AbstractEntity entity)
        {
            return IsLiving(entity) &&
                   entity != context.Self &&
                   EntitySides.AreOpponents(context.Self, entity);
        }

        // An enemy's allies are the other enemies; an ally's are the other allies and the player.
        private static bool IsAlly(EnemyTurnContext context, AbstractEntity entity)
        {
            return IsLiving(entity) &&
                   entity != context.Self &&
                   EntitySides.AreAllies(context.Self, entity);
        }

        // Neutrals this brain's attacks would pass over (like a crystal, for an enemy) aren't worth aiming at.
        private static bool IsNeutral(EnemyTurnContext context, AbstractEntity entity)
        {
            return IsLiving(entity) &&
                   entity.entityType == EntityType.Neutral &&
                   !EntitySides.IsSpared(context.Self, entity);
        }
    }
}
