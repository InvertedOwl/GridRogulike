namespace StateManager.Combat
{
    /// <summary>Where a fight stands.</summary>
    public enum FightOutcome
    {
        Ongoing,
        // Every enemy is dead.
        PlayerWon,
        // The player is dead, or out of turns.
        EnemyWon
    }
}
