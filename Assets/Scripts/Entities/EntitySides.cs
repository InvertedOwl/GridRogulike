namespace Entities
{
    /// <summary>
    /// Who fights whom. The player and allies (EntityType.Friendly) are one side and enemies are the
    /// other. Neutrals belong to neither side.
    /// </summary>
    public static class EntitySides
    {
        public static bool IsPlayerSide(EntityType type)
        {
            return type == EntityType.Player || type == EntityType.Friendly;
        }

        /// <summary>On the same side: the same type, or the player and an ally.</summary>
        public static bool AreAllies(AbstractEntity first, AbstractEntity second)
        {
            if (first == null || second == null)
                return false;

            return first.entityType == second.entityType ||
                   (IsPlayerSide(first.entityType) && IsPlayerSide(second.entityType));
        }

        /// <summary>
        /// Whether an attack from attacker passes over target. The player and allies never hurt each other, and
        /// enemies can't hurt a neutral that's immune to them (like a crystal). Enemies still hit each other, and an
        /// attack with no attacker (like an exploding tile) hits everyone.
        /// </summary>
        public static bool IsSpared(AbstractEntity attacker, AbstractEntity target)
        {
            if (attacker == null || target == null || attacker == target)
                return false;

            if (IsPlayerSide(attacker.entityType) && IsPlayerSide(target.entityType))
                return true;

            return attacker.entityType == EntityType.Enemy && target is NonPlayerEntity { ImmuneToEnemies: true };
        }

        /// <summary>
        /// Whether this entity stops a line attack (a shot or beam) passing through its tile. Only enemies do: the
        /// player, allies and neutrals (like turrets and crystals) let it through. Rush charges are different: the
        /// rusher can't move through anyone (see EnemyTurnContext.IsPathBlocked).
        /// </summary>
        public static bool BlocksLineAttacks(AbstractEntity entity)
        {
            return entity != null && entity.Health > 0 && entity.entityType == EntityType.Enemy;
        }

        /// <summary>On opposite sides: an enemy and the player or one of the player's allies.</summary>
        public static bool AreOpponents(AbstractEntity first, AbstractEntity second)
        {
            if (first == null || second == null)
                return false;

            return (first.entityType == EntityType.Enemy && IsPlayerSide(second.entityType)) ||
                   (second.entityType == EntityType.Enemy && IsPlayerSide(first.entityType));
        }
    }
}
