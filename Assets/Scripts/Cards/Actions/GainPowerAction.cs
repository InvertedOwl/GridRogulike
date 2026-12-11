using System;
using System.Collections.Generic;
using Cards.CardEvents;
using Entities;
using Types.Statuses;
using UnityEngine;

namespace Cards.Actions
{
    /// <summary>
    /// Gives the player a power for the rest of the combat. Cards show it as a power panel (name and
    /// description) instead of an action line; see CardMonobehaviour.UpdateTypes.
    /// </summary>
    public class GainPowerAction : AbstractAction
    {
        private readonly Func<PowerStatus> _createPower;
        private PowerStatus _shownPower;

        public GainPowerAction(int baseCost, string color, AbstractEntity entity, Func<PowerStatus> createPower)
            : base(baseCost, color, entity)
        {
            _createPower = createPower;
        }

        /// <summary>A copy of the power this gives, for the card's text. Never applied.</summary>
        public PowerStatus ShownPower => _shownPower ??= _createPower?.Invoke();

        public override List<AbstractCardEvent> Activate(CardPlayContext context)
        {
            PowerStatus power = _createPower?.Invoke();
            if (power == null)
                return new List<AbstractCardEvent>();

            return new List<AbstractCardEvent> { new ApplyStatusSelfCardEvent(power) };
        }

        public override List<RectTransform> UpdateGraphic(GameObject diagram, GameObject tilePrefab, GameObject arrowPrefab)
        {
            return new List<RectTransform>();
        }

        public override string GetText()
        {
            return ShownPower?.Description ?? "";
        }

        public override string ToSimpleText()
        {
            return "Power: " + (ShownPower?.PowerName ?? "");
        }

        public override string ToString()
        {
            return "Gain the power " + (ShownPower?.PowerName ?? "");
        }
    }
}
