using System;
using System.Collections.Generic;
using System.Linq;

namespace Cards
{
    /// <summary>
    /// Cards the player plays while an earlier play's events are still landing. They wait in line, and each plays
    /// once everything before it has landed (PlayingState plays the next one whenever its events settle). A queued
    /// card finds its targets again when its turn comes, against the board as it is by then. If it can't be played
    /// anymore (it left the hand, can't be paid for, or lost its target), it goes back into the hand unplayed. Its
    /// energy is set aside while it waits, so the player can't queue more than they can pay for.
    /// </summary>
    public sealed class CardPlayQueue
    {
        private readonly struct QueuedPlay
        {
            public QueuedPlay(CardMonobehaviour card, Func<TargetSelection> findTargets)
            {
                Card = card;
                FindTargets = findTargets;
            }

            public CardMonobehaviour Card { get; }
            // Finds the card's targets on the board as it is now, or returns null if it has none left.
            public Func<TargetSelection> FindTargets { get; }
        }

        private readonly List<QueuedPlay> _plays = new List<QueuedPlay>();

        /// <summary>
        /// No card is waiting. A card that left the hand while it waited (a discard, say) stops waiting, though it
        /// stays in line until its turn comes and it's skipped.
        /// </summary>
        public bool IsEmpty => !Waiting.Any();

        /// <summary>The energy the waiting cards will cost.</summary>
        public int ReservedEnergy => Waiting.Sum(play => (int)play.Card.CurrentCost);

        private IEnumerable<QueuedPlay> Waiting => _plays.Where(play => play.Card != null && play.Card.IsQueued);

        public void Enqueue(CardMonobehaviour card, Func<TargetSelection> findTargets)
        {
            if (card != null && findTargets != null)
                _plays.Add(new QueuedPlay(card, findTargets));
        }

        /// <summary>
        /// Plays the first queued card that can still be played; any before it that can't go back into the hand.
        /// False when none could, which leaves the queue empty.
        /// </summary>
        public bool TryPlayNext()
        {
            while (_plays.Count > 0)
            {
                // Out of the line first: its own playability check mustn't count it as set-aside energy.
                QueuedPlay play = _plays[0];
                _plays.RemoveAt(0);

                if (play.Card != null && play.Card.PlayFromQueue(play.FindTargets))
                    return true;
            }

            return false;
        }

        /// <summary>Puts every queued card back into the hand, unplayed.</summary>
        public void Clear()
        {
            List<QueuedPlay> plays = new List<QueuedPlay>(_plays);
            _plays.Clear();

            foreach (QueuedPlay play in plays)
            {
                if (play.Card != null)
                    play.Card.ReturnFromQueue();
            }
        }
    }
}
