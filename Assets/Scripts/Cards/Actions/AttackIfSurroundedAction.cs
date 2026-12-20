using System.Collections.Generic;
using Entities;
using WorldEvents;
using UnityEngine;
using Util;

namespace Cards.Actions
{
    public class AttackIfSurroundedAction: AbstractAction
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

        public AttackIfSurroundedAction(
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
            if (context?.Targets == null)
                return new List<AbstractWorldEvent>();

            TryEvaluateCurrentCondition(context, out bool conditionIsMet);
            if (!conditionIsMet)
                return new List<AbstractWorldEvent>();

            
            if (context.Targets.TryGetFirstEntity(out AbstractEntity target))
                return new List<AbstractWorldEvent>
                {
                    new AttackWorldEvent(target.positionRowCol, _amount, manual: false, hitFxKey: HitFxKey)
                };

            if (context.Targets.TryGetFirstPosition(out Vector2Int targetPosition))
                return new List<AbstractWorldEvent>
                {
                    new AttackWorldEvent(targetPosition, _amount, manual: false, hitFxKey: HitFxKey)
                };

            return new List<AbstractWorldEvent>();
        }

        public override bool TryEvaluateCurrentCondition(CardPlayContext context, out bool isMet)
        {
            isMet = context?.SourceEntity is Player &&
                    context.PlayingState != null &&
                    context.PlayingState.GetAdjacentEnemies(context.SourceEntity.positionRowCol).Count >= 2;
            return true;
        }

        public string arrowUUID;
        
        public override void HoverOn()
        {
            Debug.Log("Hovering on attack actions");
        }

        public override void HoverOff()
        {
            Debug.Log("Hovering off attack actions");
        }

        public override List<RectTransform> UpdateGraphic(GameObject diagram, GameObject tilePrefab, GameObject arrowPrefab)
        {
            GameObject basic = GameObject.Instantiate(tilePrefab, diagram.transform);
            return new List<RectTransform> { basic.GetComponent<RectTransform>() };
        }

        public override string GetText()
        {
            return Amount + " <attack> If there are 2+ adjacent enemies.";
        }

        public override string GetText(CardActionPreview preview)
        {
            int finalAmount = preview.GetFirstFinalValue(CardPreviewKeys.Damage, Amount);
            return preview.FormatValue("<attack>", Amount, finalAmount) + " If there are 2+ adjacent enemies.";
        }

        public override string ToString()
        {
            return "Attack D:" + this._amount;
        }
    }
}
