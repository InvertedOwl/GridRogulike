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

            PlayingState state = GameStateManager.Instance.GetCurrent<PlayingState>();
            foreach (AbstractAction action in new List<AbstractAction>(self.plannedAction))
            {
                yield return ResolveActionsTogether(new List<AbstractAction> { action }, state);
                if (!GameStateManager.Instance.IsCurrent<PlayingState>())
                    yield break;
            }

            self.plannedAction.Clear();
        }

        /// <summary>
        /// Lands the events of these actions together, as one play on the fight's
        /// <see cref="WorldEventRunner"/>: one wind-up, then as long as the longest of the events takes. Waits until
        /// they, and anything they set off, have landed. An action or event that can no longer happen is skipped,
        /// and its warning on the board cleared.
        /// </summary>
        protected IEnumerator ResolveActionsTogether(List<AbstractAction> actions, PlayingState state)
        {
            if (state == null)
                yield break;

            List<AbstractAction> acting = new List<AbstractAction>();
            List<AbstractWorldEvent> events = new List<AbstractWorldEvent>();
            Dictionary<AbstractWorldEvent, AbstractAction> eventActions = new Dictionary<AbstractWorldEvent, AbstractAction>();

            foreach (AbstractAction action in actions)
            {
                if (!CanStillExecute(action, state))
                {
                    self.ClearNextTurnActionPreviewForAction(action);
                    continue;
                }

                OnBeforeAction(action);
                acting.Add(action);
                foreach (AbstractWorldEvent worldEvent in self.ModifyEvents(
                             action.Activate(Cards.CardPlayContext.ForEntity(self, previewMode: false))))
                {
                    if (worldEvent == null)
                        continue;

                    events.Add(worldEvent);
                    eventActions[worldEvent] = action;
                }
            }

            if (events.Count > 0)
            {
                bool windupUsed = false;
                WorldEventHooks hooks = new WorldEventHooks
                {
                    CanActivate = worldEvent =>
                    {
                        if (CanStillExecute(worldEvent, state))
                            return true;

                        if (worldEvent is AttackWorldEvent)
                            self.ClearNextTurnActionPreviewForAction(eventActions[worldEvent]);

                        return false;
                    },
                    BeforeActivate = worldEvent =>
                    {
                        // Attacks that land together share one wind-up.
                        if (worldEvent is AttackWorldEvent)
                        {
                            if (windupUsed)
                                return;

                            windupUsed = true;
                        }

                        OnBeforeEvent(worldEvent);
                    },
                    AfterActivate = (worldEvent, _) =>
                    {
                        // The warning goes once the attack or move it showed has happened.
                        if (worldEvent is AttackWorldEvent || worldEvent is MoveWorldEvent)
                            self.ClearNextTurnActionPreviewForAction(eventActions[worldEvent]);
                    }
                };

                WorldEventRunner.Play play = state.EventRunner.Enqueue(events, self, hooks: hooks, landTogether: true);
                yield return play.WaitUntilResolved();
            }

            foreach (AbstractAction action in acting)
                OnAfterAction(action);
        }

        /// <summary>Whether a planned action can still happen now (its target may have moved or died).</summary>
        protected virtual bool CanStillExecute(AbstractAction action, PlayingState state)
        {
            return true;
        }

        /// <summary>Whether one of an action's events can still happen as it lands.</summary>
        protected virtual bool CanStillExecute(AbstractWorldEvent worldEvent, PlayingState state)
        {
            return true;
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
