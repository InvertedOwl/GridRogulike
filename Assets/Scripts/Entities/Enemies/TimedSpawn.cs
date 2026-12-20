using System;
using Newtonsoft.Json;
using UnityEngine;

namespace Entities.Enemies
{
    /// <summary>
    /// Enemies that join an encounter partway through the fight. They arrive at the start of the player's turn once
    /// their number of player turns has passed, so the player sees them and what they plan before they act. Spawns
    /// with the same turn count arrive together as one wave. Once the last wave is in, the list starts over and the
    /// turn counts run again from there: with waves after 3 and 6 turns, enemies arrive after 3, 6, 9, 12 and so on.
    /// </summary>
    [Serializable]
    public class TimedSpawn
    {
        [Tooltip("The enemies database entry to spawn, like \"Spy\".")]
        public string enemy;

        [Tooltip("How many of them arrive.")]
        [Min(1)]
        public int count = 1;

        [Tooltip("Player turns that pass before they arrive, counted from the start of the fight or from when the " +
                 "list last started over. 3 means they first appear at the start of turn 4.")]
        [Min(1)]
        public int afterTurns = 3;

        // Unity can leave a new list row at 0 before the inspector clamps it, so the rules read through these.
        // The save file only needs the fields.
        [JsonIgnore] public int Count => Mathf.Max(1, count);
        [JsonIgnore] public int AfterTurns => Mathf.Max(1, afterTurns);
        // A row whose enemy hasn't been filled in yet does nothing.
        [JsonIgnore] public bool IsSet => !string.IsNullOrWhiteSpace(enemy);

        public TimedSpawn Copy()
        {
            return new TimedSpawn { enemy = enemy, count = count, afterTurns = afterTurns };
        }
    }
}
