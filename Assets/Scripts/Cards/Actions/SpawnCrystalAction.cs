using Entities;
using ScriptableObjects;
using StateManager.Combat;

namespace Cards.Actions
{
    /// <summary>
    /// Places a crystal on the card's target tile. Give the card an EmptyTile target with a range. The crystal is the
    /// enemies database entry named <see cref="CrystalName"/>, and its side must be Neutral: it never takes a turn.
    /// When attacked it bursts (see <see cref="CrystalBursts"/>).
    /// </summary>
    public class SpawnCrystalAction : PlaceEntityAction
    {
        public const string DefaultCrystalName = CrystalBursts.CrystalEntryName;

        public string CrystalName => EntryName;

        public SpawnCrystalAction(int baseCost, string color, AbstractEntity entity, string crystalName = DefaultCrystalName)
            : base(baseCost, color, entity,
                string.IsNullOrEmpty(crystalName) ? DefaultCrystalName : crystalName,
                EnemiesData.Side.Neutral)
        {
        }

        public override string GetText()
        {
            return CrystalName == DefaultCrystalName ? "Place a crystal" : $"Place a {CrystalName}";
        }

        public override string ToSimpleText()
        {
            return "Place " + CrystalName;
        }
    }
}
