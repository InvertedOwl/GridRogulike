using System.Collections.Generic;
using System.Linq;
using Entities;
using WorldEvents;
using Grid;
using UnityEngine;

namespace Cards.Actions
{
    // Deals damage only when the target isn't next to the attacker. The player controls this
    // fully: enemies don't move between the move phase and the card phase, so where you stand
    // decides it.
    public class AttackIfNotAdjacentAction : AbstractAction
    {
        public override string Icon
        {
            get
            {
                return "Damage4";
            }
        }

        public int _amount;
        public int Amount { get { return _amount; } set { _amount = value; } }
        public string HitFxKey { get; set; }

        public AttackIfNotAdjacentAction(
            int baseCost,
            string color,
            AbstractEntity entity,
            int amount,
            string hitFxKey = AttackWorldEvent.DefaultAttackHitFxKey) : base(baseCost, color, entity)
        {
            _amount = amount;
            HitFxKey = hitFxKey;
        }

        public override List<AbstractWorldEvent> Activate(CardPlayContext context)
        {
            List<AbstractWorldEvent> worldEvents = new List<AbstractWorldEvent>();
            if (context?.Targets == null || context.SourceEntity == null)
                return worldEvents;

            Vector2Int source = context.SourceEntity.positionRowCol;

            if (context.Targets.TryGetFirstEntity(out AbstractEntity target))
            {
                if (IsNotAdjacent(source, target.positionRowCol))
                    worldEvents.Add(new AttackWorldEvent(target.positionRowCol, _amount, manual: false, hitFxKey: HitFxKey));

                return worldEvents;
            }

            if (context.Targets.TryGetFirstPosition(out Vector2Int targetPosition) &&
                IsNotAdjacent(source, targetPosition))
            {
                worldEvents.Add(new AttackWorldEvent(targetPosition, _amount, manual: false, hitFxKey: HitFxKey));
            }

            return worldEvents;
        }

        // Drives the card's condition glow. With a hovered or chosen target, check that one;
        // before the card is aimed, glow if any enemy it could reach right now is not adjacent.
        public override bool TryEvaluateCurrentCondition(CardPlayContext context, out bool isMet)
        {
            isMet = false;
            if (context?.SourceEntity == null || context.PlayingState == null)
                return true;

            Vector2Int source = context.SourceEntity.positionRowCol;
            IEnumerable<AbstractEntity> candidates = context.Targets != null && context.Targets.TargetEntities.Count > 0
                ? context.Targets.TargetEntities
                : CardTargetResolver.ResolveAvailableTargets(
                    context.TargetDefinition,
                    context.SourceEntity,
                    context.PlayingState).TargetEntities;

            isMet = candidates.Any(candidate => candidate != null && IsNotAdjacent(source, candidate.positionRowCol));
            return true;
        }

        private static bool IsNotAdjacent(Vector2Int source, Vector2Int target)
        {
            return target != source && !HexGridManager.AdjacentHexes(source).Contains(target);
        }

        public override List<RectTransform> UpdateGraphic(GameObject diagram, GameObject tilePrefab, GameObject arrowPrefab)
        {
            GameObject basic = GameObject.Instantiate(tilePrefab, diagram.transform);
            return new List<RectTransform> { basic.GetComponent<RectTransform>() };
        }

        public override string GetText()
        {
            return Amount + " <attack> if the target is not adjacent.";
        }

        public override string GetText(CardActionPreview preview)
        {
            int finalAmount = preview.GetFirstFinalValue(CardPreviewKeys.Damage, Amount);
            return preview.FormatValue("<attack>", Amount, finalAmount) + " if the target is not adjacent.";
        }

        public override string ToString()
        {
            return "Attack If Not Adjacent D:" + this._amount;
        }
    }
}
