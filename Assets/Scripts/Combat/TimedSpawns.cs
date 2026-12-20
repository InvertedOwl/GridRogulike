using System.Collections.Generic;
using Entities.Enemies;
using UnityEngine;

namespace StateManager.Combat
{
    /// <summary>
    /// Keeps a fight's timed spawns (see <see cref="TimedSpawn"/>) on schedule: counts the player turns that have
    /// ended and remembers which spawns have arrived. Once the last one is in, the list starts over and its turn
    /// counts run again from there, for as long as the fight lasts. PlayingState does the spawning itself. None of
    /// this is saved: a fight always starts over from turn 1.
    /// </summary>
    public class TimedSpawns
    {
        private List<TimedSpawn> _schedule = new();
        // Indices into the schedule, for this time through it.
        private readonly HashSet<int> _arrived = new();

        private int _turnsEnded;
        // The player turns that had ended when this time through the list began.
        private int _roundStart;

        // Player turns since this time through the list began, which the spawns' turn counts are measured against.
        private int TurnsIntoRound => _turnsEnded - _roundStart;

        public void Start(List<TimedSpawn> schedule)
        {
            _schedule = schedule ?? new List<TimedSpawn>();
            _arrived.Clear();
            _turnsEnded = 0;
            _roundStart = 0;
        }

        public void EndPlayerTurn()
        {
            _turnsEnded++;
        }

        /// <summary>
        /// The spawns whose turn has come and that haven't arrived yet. From here on they count as arrived. When
        /// that's the last of them, the list starts over from this turn.
        /// </summary>
        public List<TimedSpawn> TakeDue()
        {
            List<TimedSpawn> due = new();
            for (int i = 0; i < _schedule.Count; i++)
            {
                if (!IsPending(i) || _schedule[i].AfterTurns > TurnsIntoRound)
                    continue;

                _arrived.Add(i);
                due.Add(_schedule[i]);
            }

            if (due.Count > 0 && !AnyPending())
            {
                _arrived.Clear();
                _roundStart = _turnsEnded;
            }

            return due;
        }

        /// <summary>
        /// Turns until the next spawn arrives, counting the current one: 1 means they arrive once this turn is over.
        /// Null when the encounter has no timed spawns.
        /// </summary>
        public int? TurnsUntilNext
        {
            get
            {
                int? nextTurn = null;
                for (int i = 0; i < _schedule.Count; i++)
                {
                    if (IsPending(i))
                        nextTurn = Mathf.Min(nextTurn ?? int.MaxValue, _schedule[i].AfterTurns);
                }

                // Between the end of the player's turn and the start of the next, a spawn can be due but not here yet.
                return nextTurn.HasValue ? Mathf.Max(1, nextTurn.Value - TurnsIntoRound) : null;
            }
        }

        private bool AnyPending()
        {
            for (int i = 0; i < _schedule.Count; i++)
            {
                if (IsPending(i))
                    return true;
            }

            return false;
        }

        private bool IsPending(int index)
        {
            TimedSpawn spawn = _schedule[index];
            return spawn != null && spawn.IsSet && !_arrived.Contains(index);
        }
    }
}
