using System.Collections.Generic;
using Cards;
using Cards.CardList;
using Entities;
using Types;

namespace WorldEvents
{
    public class GainRandomCardWorldEvent : AbstractWorldEvent
    {
        private readonly Rarity _rarity;
        private readonly RandomState _random;

        public GainRandomCardWorldEvent(Rarity rarity, RandomState random)
        {
            _rarity = rarity;
            _random = random;
        }

        public override Dictionary<string, PreviewValue> GetPreviewValues()
        {
            return new Dictionary<string, PreviewValue>
            {
                [CardPreviewKeys.CardCount] = PreviewValue.Int(1)
            };
        }

        public override void Activate(AbstractEntity entity)
        {
            if (entity.entityType != EntityType.Player || Deck.Instance == null)
                return;

            List<Card> cardData = CardData.GetCardsByRarity(_rarity);
            if (cardData.Count == 0)
                return;

            RandomState random = _random ?? RunInfo.NewRandom("gainrandomcard");
            Card card = cardData[random.Next(0, cardData.Count - 1)];
            Deck.Instance.Hand.Add(Deck.Instance.CreateCardMono(card));
        }
    }
}
