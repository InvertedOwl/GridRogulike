using System;

namespace Cards.CardList
{
    public enum TargetType
    {
        None,
        Self,
        AnyEnemy,
        EveryEnemy,
        RandomEnemy,
        AnyEntity,
        AnyTile,
        EmptyTile
    }

    [Serializable]
    public class TargetDefinition
    {
        public TargetType TargetType;
        public int? MaxRange;
        // Only entities spawned from this enemies database entry (like "Turret") can be targeted. Null for any.
        public string EntryName;

        public TargetDefinition(TargetType targetType, int? maxRange = null, string entryName = null)
        {
            TargetType = targetType;
            MaxRange = maxRange;
            EntryName = entryName;
        }

        public static TargetDefinition None => new TargetDefinition(TargetType.None);

        // EveryEnemy isn't here: it hits everything in its radius, so the player never picks a tile.
        public bool RequiresWorldTarget =>
            TargetType == TargetType.AnyEnemy ||
            TargetType == TargetType.AnyEntity ||
            TargetType == TargetType.AnyTile ||
            TargetType == TargetType.EmptyTile;

        public bool CanPlayFromCardClick =>
            TargetType == TargetType.None ||
            TargetType == TargetType.Self ||
            TargetType == TargetType.EveryEnemy ||
            TargetType == TargetType.RandomEnemy;

        public TargetDefinition Copy()
        {
            return new TargetDefinition(TargetType, MaxRange, EntryName);
        }
    }
}
