using System.Collections;
using System.Collections.Generic;
using Cards.Actions;
using WorldEvents;
using Grid;
using StateManager;
using UnityEngine;

namespace Entities.Enemies
{
    public abstract class AbstractEntityBehavior : MonoBehaviour
    {
        public NonPlayerEntity self;
        protected static readonly string[] HexDirections = HexGridManager.HexDirections;

        public virtual IEnumerator MakeTurn()
        {
            if (self.plannedAction == null || self.plannedAction.Count == 0)
            {
                yield break;
            }

            foreach (AbstractAction action in self.plannedAction)
            {
                OnBeforeAction(action);

                WorldEventContext context = new WorldEventContext();
                foreach (AbstractWorldEvent modifiedEvent in self.ModifyEvents(action.Activate(Cards.CardPlayContext.ForEntity(self, previewMode: false))))
                {
                    OnBeforeEvent(modifiedEvent);
                    WorldEventResult result = modifiedEvent.ActivateWithResult(self, context);
                    context.Record(result);

                    if (modifiedEvent is AttackWorldEvent || modifiedEvent is MoveWorldEvent)
                        self.ClearNextTurnActionPreviewForAction(action);

                    yield return new WaitForSeconds(GetActionDelay(action));
                }

                WorldEventPipeline.NotifyCardResolved(context);
                OnAfterAction(action);
            }

            self.plannedAction.Clear();
        }

        protected virtual float GetActionDelay(AbstractAction action)
        {
            return 2f * (1 / (GameSettings.AnimationSpeed * 6));
        }

        protected virtual void OnBeforeAction(AbstractAction action) { }

        protected virtual void OnBeforeEvent(AbstractWorldEvent worldEvent)
        {
            if (worldEvent is not AttackWorldEvent attackWorldEvent)
            {
                return;
            }

            Vector2Int targetPos = attackWorldEvent.usePosition
                ? attackWorldEvent.position
                : HexGridManager.MoveHex(
                    self.positionRowCol,
                    attackWorldEvent.direction,
                    attackWorldEvent.distance
                );

            if (!HexGridManager.Instance.BoardDictionary.ContainsKey(targetPos))
                return;

            Vector3 targetWorldPosition = HexGridManager.Instance.GetWorldHexObject(targetPos).transform.position;
            Vector3 worldOffset = (targetWorldPosition - transform.position).normalized * 0.5f;
            transform.localPosition += transform.parent != null
                ? transform.parent.InverseTransformVector(worldOffset)
                : worldOffset;
        }

        protected virtual void OnAfterAction(AbstractAction action) { }

        protected int CountLivingEnemies()
        {
            PlayingState state = GameStateManager.Instance.GetCurrent<PlayingState>();
            int count = 0;

            foreach (AbstractEntity entity in state.GetEntities())
            {
                if (entity != null && entity.entityType == EntityType.Enemy && entity.Health > 0)
                {
                    count++;
                }
            }

            return count;
        }

        protected bool IsOnlyLivingEnemy()
        {
            return CountLivingEnemies() <= 1;
        }

        public abstract List<AbstractAction> NextTurn();

        public virtual string PrePlan()
        {
            return string.Empty;
        }

        public virtual List<AbstractAction> NextTurn(
            IReadOnlyDictionary<AbstractEntity, Vector2Int> plannedEntityPositions)
        {
            return NextTurn();
        }

        public virtual bool TryGetPlannedActionSource(
            AbstractAction action,
            out Vector2Int sourcePosition)
        {
            sourcePosition = Vector2Int.zero;
            return false;
        }
    }
}
