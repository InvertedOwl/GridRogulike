using System.Collections.Generic;
using Entities;
using WorldEvents;
using UnityEngine;

namespace Cards.Actions
{
    public class ShieldDetonationAction : AbstractAction
    {
        private const float ShieldDamageMultiplier = 0.75f;
        public string HitFxKey { get; set; }

        public ShieldDetonationAction(
            int baseCost,
            string color,
            AbstractEntity entity,
            string hitFxKey = AttackWorldEvent.DefaultAttackHitFxKey) : base(baseCost, color, entity)
        {
            HitFxKey = hitFxKey;
        }

        public override List<AbstractWorldEvent> Activate(CardPlayContext context)
        {
            List<AbstractWorldEvent> worldEvents = new List<AbstractWorldEvent>();
            int amount = CurrentDetonationDamage(context?.SourceEntity);

            if (amount <= 0)
                return worldEvents;

            if (context?.Targets == null)
                return worldEvents;

            if (context.Targets.TryGetFirstEntity(out AbstractEntity target))
                worldEvents.Add(
                    new AttackWorldEvent(target.positionRowCol, amount, manual: false, hitFxKey: HitFxKey));
            else if (context.Targets.TryGetFirstPosition(out Vector2Int targetPosition))
                worldEvents.Add(
                    new AttackWorldEvent(targetPosition, amount, manual: false, hitFxKey: HitFxKey));

            return worldEvents;
        }

        public override List<AbstractWorldEvent> Preview(CardPlayContext context)
        {
            return Activate(context);
        }

        public override string GetText()
        {
            return "Deal <attack> to target equal to 75% of current <shield>";
        }

        public override string GetText(CardActionPreview preview)
        {
            int amount = CurrentDetonationDamage();
            int finalAmount = preview.GetFirstFinalValue(CardPreviewKeys.Damage, amount);
            return "Deal <attack> to target equal to 75% of current <shield> (" +
                   preview.FormatValue("", amount, finalAmount) + ")";
        }

        public override string ToSimpleText()
        {
            return "<sprite name=Damage4>";
        }

        public override List<RectTransform> UpdateGraphic(GameObject diagram, GameObject tilePrefab,
            GameObject arrowPrefab)
        {
            return new List<RectTransform>();
        }

        public override string ToString()
        {
            return "Shield Detonation";
        }

        private int CurrentDetonationDamage()
        {
            return CurrentDetonationDamage(entity);
        }

        private int CurrentDetonationDamage(AbstractEntity source)
        {
            if (source == null)
                return 0;

            return Mathf.FloorToInt(source.Shield * ShieldDamageMultiplier);
        }

    }
}
