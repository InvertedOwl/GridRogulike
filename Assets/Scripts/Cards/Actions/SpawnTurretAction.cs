using System.Collections.Generic;
using Cards.CardEvents;
using Entities;
using UnityEngine;

namespace Cards.Actions
{
    /// <summary>
    /// Spawns a turret ally on the card's target tile. Give the card an EmptyTile target with a range.
    /// The turret is the enemies database entry named <see cref="TurretName"/>, and its side must be Ally.
    /// </summary>
    public class SpawnTurretAction : AbstractAction
    {
        public const string DefaultTurretName = "Turret";

        public string TurretName { get; }

        public SpawnTurretAction(int baseCost, string color, AbstractEntity entity, string turretName = DefaultTurretName)
            : base(baseCost, color, entity)
        {
            TurretName = string.IsNullOrEmpty(turretName) ? DefaultTurretName : turretName;
        }

        public override List<AbstractCardEvent> Activate(CardPlayContext context)
        {
            if (context?.Targets != null && context.Targets.TryGetFirstPosition(out Vector2Int targetPosition))
                return new List<AbstractCardEvent> { new SpawnAllyCardEvent(TurretName, targetPosition) };

            return new List<AbstractCardEvent>();
        }

        public override string GetText()
        {
            return TurretName == DefaultTurretName ? "Build a turret" : $"Build a {TurretName}";
        }

        public override string ToSimpleText()
        {
            return "Build " + TurretName;
        }

        public override List<RectTransform> UpdateGraphic(GameObject diagram, GameObject tilePrefab,
            GameObject arrowPrefab)
        {
            return new List<RectTransform>();
        }

        public override string ToString()
        {
            return "Spawn Turret " + TurretName;
        }
    }
}
