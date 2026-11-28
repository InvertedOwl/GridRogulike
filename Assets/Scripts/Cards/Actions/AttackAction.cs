using System.Collections.Generic;
using Entities;
using Cards.CardEvents;
using UnityEngine;

namespace Cards.Actions
{
    public class AttackAction: AbstractAction
    {
        
        public override string Icon
        {
            get
            {
                return "Damage4";
            }
        }

        public int _amount;
        public int Amount { get { return _amount; } set { _amount = value; } }
        public string HitFxKey { get; set; }

        public AttackAction(
            int baseCost,
            string color,
            AbstractEntity entity,
            int amount,
            string hitFxKey = AttackCardEvent.DefaultAttackHitFxKey) : base(baseCost, color, entity)
        {
            _amount = amount;
            HitFxKey = hitFxKey;
        }

        public override List<AbstractCardEvent> Activate(CardPlayContext context)
        {
            List<AbstractCardEvent> cardEvents = new List<AbstractCardEvent>();
            if (context?.Targets == null)
                return cardEvents;

            foreach (AbstractEntity target in context.Targets.TargetEntities)
            {
                if (target != null && target.Health > 0)
                    cardEvents.Add(
                        new AttackCardEvent(target.positionRowCol, _amount, manual: false, hitFxKey: HitFxKey));
            }

            return cardEvents;
        }

        public string arrowUUID;

        public override List<RectTransform> UpdateGraphic(GameObject diagram, GameObject tilePrefab, GameObject arrowPrefab)
        {
            GameObject basic = GameObject.Instantiate(tilePrefab, diagram.transform);
            return new List<RectTransform> { basic.GetComponent<RectTransform>() };
        }

        public override string GetText()
        {
            return Amount + " <attack>";
        }

        public override string GetText(CardActionPreview preview)
        {
            int finalAmount = preview.GetFirstFinalValue(CardPreviewKeys.Damage, Amount);
            return preview.FormatValue("<attack>", Amount, finalAmount);
        }

        public override string ToString()
        {
            return "Attack D:" + this._amount;
        }
    }
}
