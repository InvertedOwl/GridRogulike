using System.Collections.Generic;
using WorldEvents;
using Entities;
using Grid;
using StateManager;
using UnityEngine;

namespace Cards.Actions
{
    public class AttackRadiusAction : AbstractAction
    {
        public override string Icon
        {
            get
            {
                return "DamageAll";
            }
        }

        public int Radius;
        public int Amount;
        public string HitFxKey { get; set; }

        public AttackRadiusAction(
            int baseCost,
            string color,
            AbstractEntity entity,
            int radius,
            int amount,
            string hitFxKey = AttackWorldEvent.DefaultAttackHitFxKey)
            : base(baseCost, color, entity)
        {
            Radius = radius;
            Amount = amount;
            HitFxKey = hitFxKey;
        }

        public override List<AbstractWorldEvent> Activate(CardPlayContext context)
        {
            List<AbstractWorldEvent> worldEvents = new List<AbstractWorldEvent>();

            if (context?.PlayingState == null || context.SourceEntity == null || HexGridManager.Instance == null)
                return worldEvents;

            Dictionary<Vector2Int, int> distanceMap =
                HexGridManager.Instance.CalculateDistanceMap(context.SourceEntity.positionRowCol, new List<Vector2Int>());

            foreach (AbstractEntity ent in context.PlayingState.GetEntities())
            {
                if (!context.PlayingState.IsPlayerAttackTarget(ent))
                    continue;

                if (!distanceMap.TryGetValue(ent.positionRowCol, out int distance))
                    continue;

                if (distance >= 0 && distance <= Radius)
                    worldEvents.Add(
                        new AttackWorldEvent(ent.positionRowCol, Amount, manual: false, hitFxKey: HitFxKey));
            }

            return worldEvents;
        }

        public override List<AbstractWorldEvent> Preview(CardPlayContext context)
        {
            List<AbstractWorldEvent> worldEvents = new List<AbstractWorldEvent>();

            if (context?.SourceEntity == null ||
                context.PlayingState == null ||
                HexGridManager.Instance == null)
            {
                return worldEvents;
            }

            Dictionary<Vector2Int, int> distanceMap =
                HexGridManager.Instance.CalculateDistanceMap(context.SourceEntity.positionRowCol, new List<Vector2Int>());

            foreach (KeyValuePair<Vector2Int, int> entry in distanceMap)
            {
                if (entry.Value >= 0 && entry.Value <= Radius)
                    worldEvents.Add(
                        new AttackWorldEvent(entry.Key, Amount, manual: false, hitFxKey: HitFxKey));
            }

            return worldEvents;
        }

        public override void HoverOn()
        {
        }

        public override void HoverOff()
        {
        }

        public override List<RectTransform> UpdateGraphic(GameObject diagram, GameObject tilePrefab, GameObject arrowPrefab)
        {
            GameObject basic = GameObject.Instantiate(tilePrefab, diagram.transform);
            return new List<RectTransform> { basic.GetComponent<RectTransform>() };
        }

        public override string GetText()
        {
            return  Amount + " <attack> within " + Radius + "<within>";
        }

        public override string GetText(CardActionPreview preview)
        {
            int finalAmount = preview.GetFirstFinalValue(CardPreviewKeys.Damage, Amount);
            return preview.FormatValue("<attack>", Amount, finalAmount) + " within " + Radius + "<within>";
        }

        public override string ToString()
        {
            return "Attack enemies within " + Radius + " for " + Amount;
        }
    }
}
