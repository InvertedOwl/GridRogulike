using System.Collections.Generic;
using Cards.CardEvents;
using Entities;
using ScriptableObjects;
using UnityEngine;

namespace Cards.Actions
{
    /// <summary>
    /// Places an entity from the enemies database on the card's target tile, like a turret or a crystal. Give the
    /// card an EmptyTile target with a range. Each placed archetype has its own subclass, which names the entry and
    /// says what the card does.
    /// </summary>
    public abstract class PlaceEntityAction : AbstractAction
    {
        /// <summary>The enemies database entry to place.</summary>
        public string EntryName { get; }

        /// <summary>The side the entry must have in the database.</summary>
        public EnemiesData.Side Side { get; }

        protected PlaceEntityAction(int baseCost, string color, AbstractEntity entity, string entryName,
            EnemiesData.Side side)
            : base(baseCost, color, entity)
        {
            EntryName = entryName;
            Side = side;
        }

        public override List<AbstractCardEvent> Activate(CardPlayContext context)
        {
            if (context?.Targets != null && context.Targets.TryGetFirstPosition(out Vector2Int targetPosition))
                return new List<AbstractCardEvent> { new PlaceEntityCardEvent(EntryName, Side, targetPosition) };

            return new List<AbstractCardEvent>();
        }

        public override List<RectTransform> UpdateGraphic(GameObject diagram, GameObject tilePrefab,
            GameObject arrowPrefab)
        {
            return new List<RectTransform>();
        }

        public override string ToString()
        {
            return "Place " + EntryName;
        }
    }
}
