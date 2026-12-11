using System.Collections.Generic;
using Entities;
using Grid;
using WorldEvents;
using UnityEngine;

namespace Cards.Actions
{
    public class ShieldAction : AbstractAction
    {
        public int _amount;
        public int Amount { get { return _amount; } set { _amount = value; } }
        public ShieldAction(int baseCost, string color, AbstractEntity entity, int _amount) : base(baseCost, color, entity)
        {
            this._amount = _amount;

        }

        public override List<AbstractWorldEvent> Activate(CardPlayContext context)
        {
            return new List<AbstractWorldEvent> { new ShieldWorldEvent(_amount) };
        }

        public override string GetText()
        {
            return "Gain " + Amount + " <shield>";
        }

        public override string GetText(CardActionPreview preview)
        {
            int finalAmount = preview.GetTotalFinalValue(CardPreviewKeys.Shield, Amount);
            return "Gain " + preview.FormatValue("<shield>", Amount, finalAmount);
        }

        public override string ToSimpleText()
        {
            return Amount + " <sprite name=shield>";
        }

        public override List<RectTransform> UpdateGraphic(GameObject diagram, GameObject tilePrefab,
            GameObject arrowPrefab)
        {
            return new List<RectTransform>();
        }

        public override string ToString()
        {
            return "Shield " + this._amount;
        }

    }
}
