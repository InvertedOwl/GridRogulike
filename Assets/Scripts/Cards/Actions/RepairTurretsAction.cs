using System.Collections.Generic;
using WorldEvents;
using Entities;
using UnityEngine;

namespace Cards.Actions
{
    /// <summary>
    /// Heals every turret on the board to its max health. A turret is an ally spawned from the enemies database
    /// entry named <see cref="TurretName"/>.
    /// </summary>
    public class RepairTurretsAction : AbstractAction
    {
        public string TurretName { get; }

        public RepairTurretsAction(int baseCost, string color, AbstractEntity entity,
            string turretName = SpawnTurretAction.DefaultTurretName)
            : base(baseCost, color, entity)
        {
            TurretName = string.IsNullOrEmpty(turretName) ? SpawnTurretAction.DefaultTurretName : turretName;
        }

        public override List<AbstractWorldEvent> Activate(CardPlayContext context)
        {
            return new List<AbstractWorldEvent> { new HealAlliesToFullWorldEvent(TurretName) };
        }

        public override string GetText()
        {
            return TurretName == SpawnTurretAction.DefaultTurretName
                ? "Heal all turrets to full"
                : $"Heal all {TurretName}s to full";
        }

        public override string ToSimpleText()
        {
            return "Repair " + TurretName + "s";
        }

        public override List<RectTransform> UpdateGraphic(GameObject diagram, GameObject tilePrefab,
            GameObject arrowPrefab)
        {
            return new List<RectTransform>();
        }

        public override string ToString()
        {
            return "Repair Turrets " + TurretName;
        }
    }
}
