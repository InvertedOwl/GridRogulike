using System.Collections.Generic;
using Cards.CardEvents;
using Entities;
using UnityEngine;

namespace Cards.Actions
{
    // Removes the Mark from every entity on the board, whatever the card targets.
    public class ConsumeAllMarksAction : AbstractAction
    {
        public ConsumeAllMarksAction(int baseCost, string color, AbstractEntity entity) : base(baseCost, color, entity)
        {
        }

        public override List<AbstractCardEvent> Activate(CardPlayContext context)
        {
            return new List<AbstractCardEvent> { new ConsumeAllMarksCardEvent() };
        }

        public override string GetText()
        {
            return "Consume all marks";
        }

        public override List<RectTransform> UpdateGraphic(GameObject diagram, GameObject tilePrefab,
            GameObject arrowPrefab)
        {
            return new List<RectTransform>();
        }

        public override string ToString()
        {
            return "Consume All Marks";
        }
    }
}
