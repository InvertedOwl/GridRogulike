using Entities;
using WorldEvents;

namespace Cards.Actions
{
    /// <summary>
    /// Arms the targeted turret: every shot it fires deals <see cref="Damage"/> more for the rest of the combat. It
    /// gives the turret that much Buffed (which stacks and never wears off), so give the card a target limited to
    /// turrets.
    /// </summary>
    public class ArmTurretAction : ApplyStatusToEntityAction
    {
        public int Damage => amount;

        public ArmTurretAction(int baseCost, string color, AbstractEntity entity, int damage)
            : base(baseCost, color, entity, StatusApplicationType.Buffed, damage)
        {
        }

        public override string GetText()
        {
            return "Increase turret's damage by " + Damage;
        }

        public override string GetText(CardActionPreview preview)
        {
            int finalDamage = preview.GetTotalFinalValue(CardPreviewKeys.StatusAmount, Damage);
            return "Increase turret's damage by " + preview.FormatValue("", Damage, finalDamage);
        }

        public override string ToSimpleText()
        {
            return "+" + Damage + " turret damage";
        }

        public override string ToString()
        {
            return "Arm Turret " + Damage;
        }
    }
}
