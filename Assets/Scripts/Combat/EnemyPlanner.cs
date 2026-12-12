using System.Collections.Generic;
using Cards.Actions;
using Entities;
using Grid;
using UnityEngine;

namespace StateManager.Combat
{
    /// <summary>
    /// Plans what every non-player entity will do on its turn and shows it as intents. Each one plans around
    /// where the entities acting before it will have moved by then.
    /// </summary>
    public class EnemyPlanner
    {
        private readonly PlayingState _state;
        private readonly TurnOrder _turnOrder;
        private readonly HashSet<NonPlayerEntity> _needingIntentRefresh = new();
        private readonly HashSet<NonPlayerEntity> _needingIntentReshow = new();
        // Where each planned entity will stand once its planned moves are done.
        private readonly Dictionary<AbstractEntity, Vector2Int> _plannedPositions = new();

        public EnemyPlanner(PlayingState state, TurnOrder turnOrder)
        {
            _state = state;
            _turnOrder = turnOrder;
        }

        public void Reset()
        {
            _needingIntentRefresh.Clear();
            _needingIntentReshow.Clear();
            _plannedPositions.Clear();
        }

        /// <summary>
        /// Hides an entity's intent until it's planned again, after something else changed what its plan would do:
        /// it was moved (like a push) or given a status (like Buffed). An entity changed during its own turn is
        /// following its plan: its tile warnings already allow for it, and each clears as its attack lands.
        /// </summary>
        public void QueueIntentRefresh(AbstractEntity changedEntity)
        {
            if (changedEntity is not NonPlayerEntity entity || _turnOrder.IsTakingTurn(entity))
                return;

            entity.ClearIntentVisuals();

            if (entity.Health > 0 && _state.IsPlayerTurnActive())
                _needingIntentRefresh.Add(entity);
        }

        /// <summary>
        /// Shows an entity's planned intent again with its numbers worked out afresh, without planning again: for a
        /// change to how hard its plan hits but not to what it does (like Marking an enemy while the player has
        /// Vigilance). Only while the player is playing cards, when every plan is shown in full.
        /// </summary>
        public void QueueIntentReshow(AbstractEntity changedEntity)
        {
            if (changedEntity is NonPlayerEntity entity && entity.Health > 0 && _state.IsCardPhaseActive)
                _needingIntentReshow.Add(entity);
        }

        // Runs every frame: re-plans the entities queued by QueueIntentRefresh and shows again the ones queued by
        // QueueIntentReshow. They wait until the move phase is over, since the player is still moving.
        public void RefreshQueuedIntents()
        {
            if ((_needingIntentRefresh.Count == 0 && _needingIntentReshow.Count == 0) || _state.IsMovePhaseActive)
                return;

            if (_state.IsPlayerTurnActive())
            {
                foreach (NonPlayerEntity entity in _needingIntentRefresh)
                {
                    if (entity != null && entity.Health > 0 && _state.entities.Contains(entity))
                        Plan(entity, showIntent: true);
                }

                // One that was just planned again already shows its new numbers.
                foreach (NonPlayerEntity entity in _needingIntentReshow)
                {
                    if (entity != null &&
                        entity.Health > 0 &&
                        _state.entities.Contains(entity) &&
                        _state.IsCardPhaseActive &&
                        !_needingIntentRefresh.Contains(entity) &&
                        entity.plannedAction is { Count: > 0 })
                    {
                        ShowIntent(entity);
                    }
                }
            }

            _needingIntentRefresh.Clear();
            _needingIntentReshow.Clear();
        }

        // In turn order, so each one plans around where the ones acting before it will have moved.
        public void PlanAll()
        {
            Reset();
            foreach (NonPlayerEntity entity in _turnOrder.LivingNonPlayers())
                Plan(entity, showIntent: true);
        }

        public void PrePlanAll()
        {
            Reset();
            foreach (NonPlayerEntity entity in _turnOrder.LivingNonPlayers())
                PrePlan(entity, showIntent: true);
        }

        // Everyone plans again around a newly spawned entity.
        public void ReplanAllAfterSpawn()
        {
            _plannedPositions.Clear();
            foreach (NonPlayerEntity entity in _turnOrder.LivingNonPlayers())
            {
                if (_state.IsMovePhaseActive)
                    PrePlan(entity, showIntent: true);
                else
                    Plan(entity, _state.IsPlayerTurnActive());
            }
        }

        /// <summary>
        /// Plans an entity's turn. actingNow: it's planning at the start of its own turn, so everyone acting
        /// before it has already moved and it plans against the board as it is.
        /// </summary>
        public void Plan(NonPlayerEntity entity, bool showIntent, bool actingNow = false)
        {
            if (entity == null)
                return;

            if (entity.behavior == null || entity.Health <= 0)
            {
                _plannedPositions.Remove(entity);
                return;
            }

            PruneStalePositions();
            entity.behavior.NextTurn(actingNow
                ? new Dictionary<AbstractEntity, Vector2Int>()
                : PlannedPositionsActingBefore(entity));
            _plannedPositions[entity] = GetPlannedFinalPosition(entity);

            if (showIntent)
            {
                ShowIntent(entity);
            }
            else
            {
                entity.ClearIntentVisuals();
            }
        }

        private static void ShowIntent(NonPlayerEntity entity)
        {
            entity.HandleNextTurnActions(entity.plannedAction);
            entity.SetIntent();
        }

        // Before the player moves, entities only show which kind of thing they'll do, not where.
        private void PrePlan(NonPlayerEntity entity, bool showIntent)
        {
            if (entity == null)
                return;

            entity.ClearIntentVisuals();
            if (entity.behavior == null || entity.Health <= 0)
            {
                _plannedPositions.Remove(entity);
                return;
            }

            string prePlanOption = entity.behavior.PrePlan();
            if (showIntent)
                entity.SetPrePlanOption(prePlanOption);
        }

        // Where the entities that act before this one will have moved to by its turn. The ones acting after it
        // haven't moved yet when it acts, so it plans around where they are now. This keeps an ally (which acts
        // first) from aiming at where an enemy is only going to be.
        private Dictionary<AbstractEntity, Vector2Int> PlannedPositionsActingBefore(AbstractEntity planner)
        {
            Dictionary<AbstractEntity, Vector2Int> positions = new Dictionary<AbstractEntity, Vector2Int>();
            foreach (KeyValuePair<AbstractEntity, Vector2Int> entry in _plannedPositions)
            {
                if (entry.Key != planner && _turnOrder.ActsBefore(entry.Key, planner))
                    positions[entry.Key] = entry.Value;
            }

            return positions;
        }

        private void PruneStalePositions()
        {
            List<AbstractEntity> stale = new List<AbstractEntity>();
            foreach (AbstractEntity entity in _plannedPositions.Keys)
            {
                if (entity == null || entity.Health <= 0 || !_state.entities.Contains(entity))
                    stale.Add(entity);
            }

            foreach (AbstractEntity entity in stale)
                _plannedPositions.Remove(entity);
        }

        private static Vector2Int GetPlannedFinalPosition(NonPlayerEntity entity)
        {
            Vector2Int finalPosition = entity.positionRowCol;
            if (entity.plannedAction == null)
                return finalPosition;

            foreach (AbstractAction action in entity.plannedAction)
            {
                if (action is MoveAction moveAction)
                    finalPosition = HexGridManager.MoveHex(finalPosition, moveAction.Direction, moveAction.Distance);
            }

            return finalPosition;
        }
    }
}
