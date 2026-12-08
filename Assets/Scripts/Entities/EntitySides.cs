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
