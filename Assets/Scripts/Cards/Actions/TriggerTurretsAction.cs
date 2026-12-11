using System.Collections.Generic;
using Cards.CardEvents;
using Entities;
using UnityEngine;

namespace Cards.Actions
{
    /// <summary>
    /// Every turret on the board fires right now, one after another, as an extra attack: each still takes
    /// its own turn afterwards. A turret is an ally spawned from the enemies database entry named
    /// <see cref="TurretName"/>.
    /// </summary>
    public class TriggerTurretsAction : AbstractAction
    {
        public string TurretName { get; }

        public TriggerTurretsAction(int baseCost, string color, AbstractEntity entity,
            string turretName = SpawnTurretAction.DefaultTurretName)
            : base(baseCost, color, entity)
        {
            TurretName = string.IsNullOrEmpty(turretName) ? SpawnTurretAction.DefaultTurretName : turretName;
        }

        public override List<AbstractCardEvent> Activate(CardPlayContext context)
        {
            return new List<AbstractCardEvent> { new TriggerAlliesCardEvent(TurretName) };
        }

        public override string GetText()
        {
            return TurretName == SpawnTurretAction.DefaultTurretName
                ? "All turrets fire"
                : $"All {TurretName}s fire";
        }

        public override string ToSimpleText()
        {
            return "Trigger " + TurretName + "s";
        }

        public override List<RectTransform> UpdateGraphic(GameObject diagram, GameObject tilePrefab,
            GameObject arrowPrefab)
        {
            return new List<RectTransform>();
        }

        public override string ToString()
        {
            return "Trigger Turrets " + TurretName;
        }
    }
}
