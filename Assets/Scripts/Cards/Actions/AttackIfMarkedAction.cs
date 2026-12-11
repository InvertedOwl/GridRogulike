using System.Collections.Generic;
using System.Linq;
using Entities;
using WorldEvents;
using Types.Statuses;
using UnityEngine;

namespace Cards.Actions
{
    // Deals damage to each targeted enemy that is Marked. Whether an enemy is Marked is checked
    // when the card's events are built, before any of them resolve, so an earlier hit on the same
    // card doesn't stop this one: Mark stays on until the whole card has resolved.
    public class AttackIfMarkedAction : AbstractAction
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

        public AttackIfMarkedAction(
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
            if (context?.Targets == null)
                return worldEvents;

            foreach (AbstractEntity target in context.Targets.TargetEntities)
            {
                if (IsMarked(target))
                    worldEvents.Add(
                        new AttackWorldEvent(target.positionRowCol, _amount, manual: false, hitFxKey: HitFxKey));
            }

            return worldEvents;
        }

        // Drives the card's condition glow. When the context already has targets (a hovered or
        // chosen target), check those; otherwise the card hasn't been aimed yet, so glow if any
        // enemy the card could reach right now is Marked.
        public override bool TryEvaluateCurrentCondition(CardPlayContext context, out bool isMet)
        {
            isMet = false;
            if (context?.SourceEntity == null || context.PlayingState == null)
                return true;

            IEnumerable<AbstractEntity> candidates = context.Targets != null && context.Targets.TargetEntities.Count > 0
                ? context.Targets.TargetEntities
                : CardTargetResolver.ResolveAvailableTargets(
                    context.TargetDefinition,
                    context.SourceEntity,
                    context.PlayingState).TargetEntities;

            isMet = candidates.Any(IsMarked);
            return true;
        }

        private static bool IsMarked(AbstractEntity entity)
        {
            return entity != null &&
                   entity.Health > 0 &&
                   entity.statusManager != null &&
                   entity.statusManager.statusList.Any(status => status is MarkedStatus && status.Amount > 0);
        }

        public override List<RectTransform> UpdateGraphic(GameObject diagram, GameObject tilePrefab, GameObject arrowPrefab)
        {
            GameObject basic = GameObject.Instantiate(tilePrefab, diagram.transform);
            return new List<RectTransform> { basic.GetComponent<RectTransform>() };
        }

        public override string GetText()
        {
            return "Deal " + Amount + " <attack> if enemy marked";
        }

        public override string GetText(CardActionPreview preview)
        {
            int finalAmount = preview.GetFirstFinalValue(CardPreviewKeys.Damage, Amount);
            return "Deal " + preview.FormatValue("<attack>", Amount, finalAmount) + " if enemy marked";
        }

        public override string ToString()
        {
            return "Attack If Marked D:" + this._amount;
        }
    }
}
