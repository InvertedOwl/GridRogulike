using System.Collections.Generic;
using Entities;
using StateManager;
using WorldEvents;
using UnityEngine;

namespace Cards.Actions
{


    public class AttackAllAction: AbstractAction
    {
        public override string Icon
        {
            get
            {
                return "DamageAll";
            }
        }

        public int _amount;
        public string HitFxKey { get; set; }

        public AttackAllAction(
            int baseCost,
            string color,
            AbstractEntity entity,
            int amount,
            string hitFxKey = AttackWorldEvent.DefaultAttackHitFxKey) : base(baseCost, color, entity)
        {
            _amount = amount;
            HitFxKey = hitFxKey;
            this.entity = entity;
        }

        public override List<AbstractWorldEvent> Activate(CardPlayContext context)
        {
            List<AbstractWorldEvent> worldEvents = new List<AbstractWorldEvent>();
            if (context?.Targets == null)
                return AttackEveryEnemyOnBoard();

            foreach (AbstractEntity target in context.Targets.TargetEntities)
            {
                if (target != null && target.Health > 0)
                    worldEvents.Add(
                        new AttackWorldEvent(target.positionRowCol, _amount, manual: false, hitFxKey: HitFxKey));
            }

            return worldEvents;
        }

        // Fallback when there is no target list at all: hit everything the player can attack.
        private List<AbstractWorldEvent> AttackEveryEnemyOnBoard()
        {
            List<AbstractWorldEvent> worldEvents = new List<AbstractWorldEvent>();
            if (GameStateManager.Instance.IsCurrent<PlayingState>())
            {
                PlayingState playing = GameStateManager.Instance.GetCurrent<PlayingState>();
                foreach (AbstractEntity ent in playing.GetEntities())
                {
                    if (!playing.IsPlayerAttackTarget(ent))
                        continue;

                    worldEvents.Add(
                        new AttackWorldEvent(ent.positionRowCol, _amount, manual: false, hitFxKey: HitFxKey));

                }
            }

            return worldEvents;
        }

        public override List<AbstractWorldEvent> Preview(CardPlayContext context)
        {
            return Activate(context);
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
            return "Attack All " + _amount + " <attack>";
        }

        public override string GetText(CardActionPreview preview)
        {
            int finalAmount = preview.GetFirstFinalValue(CardPreviewKeys.Damage, _amount);
            return "Attack All " + preview.FormatValue("<attack>", _amount, finalAmount);
        }

        public override string ToString()
        {
            return "Attack All " + _amount ;
        }
    }
}
