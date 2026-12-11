using System.Collections.Generic;
using WorldEvents;
using Entities;
using UnityEngine;

namespace Cards.Actions
{
    public class PushEnemyAwayAction : AbstractAction
    {
        private const int DefaultPushDistance = 1;

        public int amount;

        public PushEnemyAwayAction(int baseCost, string color, AbstractEntity entity)
            : this(baseCost, color, entity, DefaultPushDistance)
        {
        }

        public PushEnemyAwayAction(int baseCost, string color, AbstractEntity entity, int amount)
            : base(baseCost, color, entity)
        {
            this.amount = amount;
        }

        public override List<AbstractWorldEvent> Activate(CardPlayContext context)
        {
            if (context?.Targets != null && context.Targets.TryGetFirstEntity(out AbstractEntity target))
                return new List<AbstractWorldEvent> { new PushEntityAwayWorldEvent(target, amount) };

            if (context?.Targets != null && context.Targets.TryGetFirstPosition(out Vector2Int targetPosition))
                return new List<AbstractWorldEvent> { new PushEntityAwayWorldEvent(targetPosition, amount) };

            return new List<AbstractWorldEvent>
            {
                new PushEntityAwayWorldEvent(null, amount)
            };
        }

        public override List<RectTransform> UpdateGraphic(GameObject diagram, GameObject tilePrefab, GameObject arrowPrefab)
        {
            return new List<RectTransform>();
        }

        public override string GetText()
        {
            return "Push target away " + amount + " tile" + (amount == 1 ? "" : "s");
        }

        public override string GetText(CardActionPreview preview)
        {
            int finalAmount = preview.GetTotalFinalValue(CardPreviewKeys.Distance, amount);
            return "Push target away " + preview.FormatValue("", amount, finalAmount) + " tile" + (finalAmount == 1 ? "" : "s");
        }

        public override string ToString()
        {
            return "Push Target Away " + amount;
        }
    }
}
