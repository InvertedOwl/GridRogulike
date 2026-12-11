using System.Collections.Generic;
using WorldEvents;
using Entities;
using UnityEngine;
using Util;

namespace Cards.Actions
{
    public class AttackFromSteps: AttackAction
    {
        public override string Icon
        {
            get
            {
                return "Damage4";
            }
        }

        public AttackFromSteps(
            int baseCost,
            string color,
            AbstractEntity entity,
            string hitFxKey = AttackWorldEvent.DefaultAttackHitFxKey)
            : base(baseCost, color, entity, 0, hitFxKey)
        {
        }

        public override List<AbstractWorldEvent> Activate(CardPlayContext context)
        {
            int amount = BattleStats.TilesMovedThisTurn * 4;
            if (context?.Targets == null)
                return new List<AbstractWorldEvent>();

            if (context.Targets.TryGetFirstEntity(out AbstractEntity target))
                return new List<AbstractWorldEvent>
                {
                    new AttackWorldEvent(target.positionRowCol, amount, manual: false, hitFxKey: HitFxKey)
                };

            if (context.Targets.TryGetFirstPosition(out Vector2Int targetPosition))
                return new List<AbstractWorldEvent>
                {
                    new AttackWorldEvent(targetPosition, amount, manual: false, hitFxKey: HitFxKey)
                };

            return new List<AbstractWorldEvent>();
        }

        public override string GetText()
        {
            return "Deal 4 damage for each tile moved this turn (0)";
        }

        public override string GetText(CardActionPreview preview)
        {
            int amount = BattleStats.TilesMovedThisTurn * 4;
            int finalAmount = preview.GetTotalFinalValue(CardPreviewKeys.Damage, amount);
            return "Deal 4 <sprite name=\"Damage4\"> for each tile moved this turn (" +
                   preview.FormatValue("", amount, finalAmount) +
                   ")";
        }

        public override string ToString()
        {
            return "Attack From Steps";
        }
    }
}
