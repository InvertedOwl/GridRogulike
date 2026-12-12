using System.Collections.Generic;
using WorldEvents;
using Entities;
using UnityEngine;

namespace Cards.Actions
{
    /// <summary>
    /// Every turret on the board gains <see cref="Amount"/> max health (and that much health) for the rest of the
    /// combat. Turrets built afterwards don't. A turret is an ally spawned from the enemies database entry named
    /// <see cref="TurretName"/>.
    /// </summary>
    public class ReinforceTurretsAction : AbstractAction
    {
        public string TurretName { get; }
        public int Amount { get; }

        public ReinforceTurretsAction(int baseCost, string color, AbstractEntity entity, int amount,
            string turretName = SpawnTurretAction.DefaultTurretName)
            : base(baseCost, color, entity)
        {
            Amount = amount;
            TurretName = string.IsNullOrEmpty(turretName) ? SpawnTurretAction.DefaultTurretName : turretName;
        }

        public override List<AbstractWorldEvent> Activate(CardPlayContext context)
        {
            return new List<AbstractWorldEvent> { new RaiseAlliesMaxHealthWorldEvent(TurretName, Amount) };
        }

        public override string GetText()
        {
            return TurretName == SpawnTurretAction.DefaultTurretName
                ? $"All turrets gain {Amount} max HP"
                : $"All {TurretName}s gain {Amount} max HP";
        }

        public override string ToSimpleText()
        {
            return "+" + Amount + " " + TurretName + " max HP";
        }

        public override List<RectTransform> UpdateGraphic(GameObject diagram, GameObject tilePrefab,
            GameObject arrowPrefab)
        {
            return new List<RectTransform>();
        }

        public override string ToString()
        {
            return "Reinforce Turrets " + Amount + " " + TurretName;
        }
    }
}
