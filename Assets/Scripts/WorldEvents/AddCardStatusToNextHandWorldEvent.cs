using Cards;
using System.Collections.Generic;
using Entities;

namespace WorldEvents
{
    /// <summary>
    /// Gives a random card in the target's next hand a card status. Enemies act after the player
    /// has discarded their hand, so the status waits on the deck until the next hand is drawn.
    /// </summary>
    public class AddCardStatusToNextHandWorldEvent : AbstractWorldEvent
    {
        public readonly AbstractEntity target;
        public readonly string statusKey;
        private readonly RandomState _random;

        public AddCardStatusToNextHandWorldEvent(AbstractEntity target, string statusKey, RandomState random = null)
        {
            this.target = target;
            this.statusKey = statusKey;
            _random = random;
        }

        public override Dictionary<string, PreviewValue> GetPreviewValues()
        {
            return new Dictionary<string, PreviewValue>
            {
                [CardPreviewKeys.CardCount] = PreviewValue.Int(1),
                [CardPreviewKeys.StatusName] = PreviewValue.Text(statusKey ?? "")
            };
        }

        public override void Activate(AbstractEntity entity)
        {
            if (target == null ||
                target.Health <= 0 ||
                target.entityType != EntityType.Player ||
                Deck.Instance == null ||
                string.IsNullOrWhiteSpace(statusKey))
            {
                return;
            }

            Deck.Instance.QueueCardStatusForNextHand(statusKey, _random);
        }
    }
}
