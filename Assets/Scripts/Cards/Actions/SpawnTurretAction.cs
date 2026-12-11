using Entities;
using ScriptableObjects;

namespace Cards.Actions
{
    /// <summary>
    /// Builds a turret ally on the card's target tile. Give the card an EmptyTile target with a range. The turret is
    /// the enemies database entry named <see cref="TurretName"/>, and its side must be Ally.
    /// </summary>
    public class SpawnTurretAction : PlaceEntityAction
    {
        public const string DefaultTurretName = "Turret";

        public string TurretName => EntryName;

        public SpawnTurretAction(int baseCost, string color, AbstractEntity entity, string turretName = DefaultTurretName)
            : base(baseCost, color, entity,
                string.IsNullOrEmpty(turretName) ? DefaultTurretName : turretName,
                EnemiesData.Side.Ally)
        {
        }

        public override string GetText()
        {
            return TurretName == DefaultTurretName ? "Build a turret" : $"Build a {TurretName}";
        }

        public override string ToSimpleText()
        {
            return "Build " + TurretName;
        }
    }
}
