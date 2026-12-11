using System.Collections.Generic;
using WorldEvents;
using Entities;
using UnityEngine;

namespace Cards.Actions
{
    public class AddCardStatusToNextHandAction : AbstractAction
    {
        public AbstractEntity target;
        public string StatusKey { get; }

        public AddCardStatusToNextHandAction(
            int baseCost,
            string color,
            AbstractEntity entity,
            AbstractEntity target,
            string statusKey) : base(baseCost, color, entity)
        {
            this.target = target;
            StatusKey = statusKey;
        }

        private string StatusName =>
            string.IsNullOrEmpty(StatusKey) ? "" : char.ToUpperInvariant(StatusKey[0]) + StatusKey.Substring(1);

        public override List<AbstractWorldEvent> Activate(CardPlayContext context)
        {
            if (target == null || target.Health <= 0)
                return new List<AbstractWorldEvent>();

            return new List<AbstractWorldEvent>
            {
                new AddCardStatusToNextHandWorldEvent(
                    target,
                    StatusKey,
                    GetStableActionRandom(context, "cardstatus"))
            };
        }

        public override string GetText()
        {
            return $"A random card in target's next hand gains {StatusName}";
        }

        public override string ToSimpleText()
        {
            return $"<sprite name=draw> {StatusName}";
        }

        public override List<RectTransform> UpdateGraphic(
            GameObject diagram,
            GameObject tilePrefab,
            GameObject arrowPrefab)
        {
            return new List<RectTransform>();
        }

        public override string ToString()
        {
            return $"Add card status {StatusKey} to next hand";
        }
    }
}
