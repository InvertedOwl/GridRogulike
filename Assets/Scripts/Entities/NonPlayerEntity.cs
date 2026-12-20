using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Cards.Actions;
using WorldEvents;
using Entities.Enemies;
using Grid;
using ScriptableObjects;
using StateManager;
using TMPro;
using Types.Statuses;
using UnityEngine;
using UnityEngine.UI;
using Util;

namespace Entities
{
    public class NonPlayerEntity: AbstractEntity
    {
        private const float IntentDefaultScale = 0.5f;
        private const float IntentHoveredScale = 1f;
        private static readonly Vector3 IntentDefaultLocalPosition = new Vector3(0f, -31f, 0f);
        private static readonly Vector3 IntentHoveredLocalPosition = Vector3.zero;
        private static readonly Vector3 IntentDefaultLocalScale = Vector3.one * IntentDefaultScale;
        private static readonly Vector3 IntentHoveredLocalScale = Vector3.one * IntentHoveredScale;

        public Image plannedActionSprite;
        public SpriteDatabase SpriteDatabase;
        private bool _intentVisible;
        private bool? _intentHovered;
        
        public List<AbstractAction> AvailableActions = new List<AbstractAction>();

        // The enemies database entry this was spawned from (like "Turret"), so cards can find every one of a kind.
        public string EntryName { get; set; } = string.Empty;

        // A neutral whose database entry says enemies can't hit it (like a crystal). See EntitySides.IsSpared.
        public bool ImmuneToEnemies { get; set; }


        public override void Damage(int damage, bool triggerDamageReceivedStatuses = true)
        {
            // A load balancer nearby spreads the hit across everyone it covers, each taking a share as their own
            // damage (see LoadBalancerStatus). Split before the stats below, so the damage counts once.
            if (damage > 0 && !_takingSharedDamage)
            {
                List<NonPlayerEntity> sharers = LoadBalancerStatus.SharersOf(this).OfType<NonPlayerEntity>().ToList();
                if (sharers.Count > 1)
                {
                    int share = Mathf.CeilToInt(damage / (float)sharers.Count);
                    foreach (NonPlayerEntity sharer in sharers)
                        sharer.TakeSharedDamage(share, triggerDamageReceivedStatuses);
                    return;
                }
            }

            // Hitting a neutral never counted as damage dealt (they used to be a separate entity class).
            if (entityType == EntityType.Enemy)
            {
                BattleStats.DamageDoneThisBattle += damage;
                BattleStats.DamageDoneThisTurn += damage;
            }

            base.Damage(damage, triggerDamageReceivedStatuses);
        }

        // Set while taking a share of a load-balanced hit, so the share isn't split again.
        private bool _takingSharedDamage;

        private void TakeSharedDamage(int damage, bool triggerDamageReceivedStatuses)
        {
            _takingSharedDamage = true;
            try
            {
                Damage(damage, triggerDamageReceivedStatuses);
            }
            finally
            {
                _takingSharedDamage = false;
            }
        }

        public override void Die()
        {
            base.Die();
            RemoveIntent();
            
        }

        
        // public abstract IEnumerator MakeTurn();
        // public abstract List<AbstractAction> NextTurn();

        public void SetIntent()
        {
            if (plannedAction == null || plannedAction.Count == 0)
            {
                HideIntentIndicator();
                return;
            }
            
            ShowIntentText(GetAllIntentText());
        }

        public string GetAllIntentText()
        {
            List<String> intents = new List<string>();
            foreach (AbstractAction action in plannedAction)
            {
                if (action is AttackAction || action is MoveAction)
                    continue;
                
                intents.Add(action.ToSimpleText());
            }
            
            if (TryGetLargestPlannedAttackAmount(out int attackAmount))
                intents.Add(attackAmount + " <sprite name=Damage4>");

            StringBuilder intentText = new StringBuilder();
            for (int i = 0; i < intents.Count; i++)
            {
                intentText.Append(intents[i]);
                if (i < intents.Count - 1)
                    intentText.Append("    ");
            }
            
            return intentText.ToString();
        }
        
        public void SetPrePlanOption(string prePlanOption)
        {
            ClearNextTurnActionPreviews();

            string displayName = EnemyBrainData.NormalizePrePlanOption(prePlanOption);
            if (string.IsNullOrEmpty(displayName))
            {
                HideIntentIndicator();
                return;
            }

            ShowIntentText($"({displayName})");
        }

        private bool TryGetLargestPlannedAttackAmount(out int amount)
        {
            amount = 0;

            if (plannedAction == null || plannedAction.Count == 0)
                return false;

            bool foundAttack = false;
            List<AbstractStatus> plannedSelfStatuses = new List<AbstractStatus>();

            foreach (AbstractAction action in plannedAction)
            {
                // Aimed from where its planned moves leave it, like the intent's arrows.
                Vector2Int? plannedSource = behavior != null &&
                                            behavior.TryGetPlannedActionSource(action, out Vector2Int source)
                    ? source
                    : null;
                List<AbstractWorldEvent> modifiedEvents = ModifyEvents(
                    action.Activate(Cards.CardPlayContext.ForEntity(this, previewMode: true)),
                    previewMode: true,
                    sourcePosition: plannedSource,
                    plannedStatuses: plannedSelfStatuses
                );

                foreach (AbstractWorldEvent worldEvent in modifiedEvents)
                {
                    if (worldEvent is ApplyStatusToEntityWorldEvent applyStatusEvent &&
                        applyStatusEvent.target == this &&
                        applyStatusEvent.status != null)
                    {
                        plannedSelfStatuses.Add(applyStatusEvent.status);
                    }

                    if (worldEvent is not AttackWorldEvent attackWorldEvent)
                        continue;

                    amount = Mathf.Max(amount, attackWorldEvent.amount);
                    foundAttack = true;
                }
            }

            return foundAttack;
        }

        private void ShowIntentText(string text)
        {
            if (plannedActionSprite == null)
                return;

            plannedActionSprite.transform.GetChild(0).GetComponent<TextMeshProUGUI>().text = text;
            LayoutRebuilder.ForceRebuildLayoutImmediate(plannedActionSprite.GetComponent<RectTransform>());
            _intentVisible = true;
            ApplyIntentHoverState(IsMouseOverEntity(), force: true);
        }

        /// <summary>
        /// Puts the intent bubble straight where it rests when the enemy isn't hovered, without easing.
        /// The enemy inspector's preview uses this to show the bubble the way you usually see it.
        /// </summary>
        public void SnapIntentToRest()
        {
            if (plannedActionSprite == null)
                return;

            plannedActionSprite.transform.localPosition = IntentDefaultLocalPosition;
            plannedActionSprite.transform.localScale = IntentDefaultLocalScale;
        }

        private void HideIntentIndicator()
        {
            if (plannedActionSprite == null)
                return;

            EaseScale easeScale = plannedActionSprite.GetComponent<EaseScale>();
            if (easeScale != null)
            {
                easeScale.SetScale(Vector3.zero);
            }
            else
            {
                plannedActionSprite.transform.localScale = Vector3.zero;
            }

            _intentVisible = false;
            _intentHovered = null;
        }

        protected override void UpdateEntityHoverState()
        {
            if (!_intentVisible || plannedActionSprite == null)
                return;

            ApplyIntentHoverState(IsMouseOverEntity());
        }

        private void ApplyIntentHoverState(bool isHovered, bool force = false)
        {
            if (!force && _intentHovered.HasValue && _intentHovered.Value == isHovered)
                return;

            _intentHovered = isHovered;

            Vector3 targetPosition = isHovered
                ? IntentHoveredLocalPosition
                : IntentDefaultLocalPosition;
            SendIntentToPosition(targetPosition);

            // An ally's intent bubble only shows while it's hovered (see HidesPlanUntilHovered).
            Vector3 targetScale = isHovered
                ? IntentHoveredLocalScale
                : HidesPlanUntilHovered ? Vector3.zero : IntentDefaultLocalScale;

            EaseScale easeScale = plannedActionSprite.GetComponent<EaseScale>();
            if (easeScale != null)
            {
                easeScale.SetScale(targetScale);
            }
            else
            {
                plannedActionSprite.transform.localScale = targetScale;
            }
        }

        private void SendIntentToPosition(Vector3 targetPosition)
        {
            EasePosition easePosition = plannedActionSprite.GetComponent<EasePosition>();
            if (easePosition == null)
            {
                easePosition = plannedActionSprite.gameObject.AddComponent<EasePosition>();
                easePosition.isLocal = true;
            }

            easePosition.SendToLocation(targetPosition);
        }

        public void ClearIntentVisuals()
        {
            ClearNextTurnActionPreviews();
            HideIntentIndicator();
        }

        public void RemoveIntent()
        {
            StartCoroutine(RemoveIntentLate());
        }

        public IEnumerator RemoveIntentLate()
        {
            yield return new WaitForSeconds(0.1f);
            HideIntentIndicator();
        }
    }
}
