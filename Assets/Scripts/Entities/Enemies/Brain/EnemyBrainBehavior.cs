using System.Collections;
using System.Collections.Generic;
using Cards.Actions;
using WorldEvents;
using StateManager;
using UnityEngine;

namespace Entities.Enemies
{
    public class EnemyBrainBehavior : AbstractEntityBehavior
    {
        [SerializeField] private EnemyBrainData brainData;
        [SerializeField] private int moveBudget = 3;

        private readonly Dictionary<AbstractAction, Vector2Int> _plannedActionSources =
            new Dictionary<AbstractAction, Vector2Int>();
        private readonly Dictionary<string, int> _conditionCycleIndices =
            new Dictionary<string, int>();
        private bool _hasPrePlanned;

        // The cycle positions and planning random from just before this turn's first plan. A turn can be
        // planned again (after a push, a spawn, or an ally's turn start), and every re-plan starts from
        // here, so a cycle still advances once per turn and an unchanged board gives the same plan.
        private readonly Dictionary<string, int> _cycleIndicesBeforePlan =
            new Dictionary<string, int>();
        private RandomState _randomBeforePlan;
        private bool _hasPlanSnapshot;

        public string CurrentPrePlanOption { get; private set; } = string.Empty;

        public EnemyBrainData BrainData => brainData;
        public int MoveBudget => moveBudget;

        // Called by EnemyRig when an enemy spawns, with the brain from its Enemies Database entry.
        public void Configure(EnemyBrainData brain, int budget)
        {
            brainData = brain;
            moveBudget = budget;
        }

        private void Awake()
        {
            if (self == null)
                self = GetComponent<NonPlayerEntity>();
        }

        public override List<AbstractAction> NextTurn()
        {
            return PlanNextTurn(null);
        }

        public override List<AbstractAction> NextTurn(
            IReadOnlyDictionary<AbstractEntity, Vector2Int> plannedEntityPositions)
        {
            return PlanNextTurn(plannedEntityPositions);
        }

        public override string PrePlan()
        {
            if (_hasPrePlanned)
                return CurrentPrePlanOption;

            CurrentPrePlanOption = string.Empty;
            _hasPlanSnapshot = false;

            if (self == null)
                self = GetComponent<NonPlayerEntity>();

            ClearConcretePlan();

            if (brainData == null || self == null || self.Health <= 0)
                return CurrentPrePlanOption;

            PlayingState state = GameStateManager.Instance.GetCurrent<PlayingState>();
            if (state == null)
                return CurrentPrePlanOption;

            EnemyTurnContext context = new EnemyTurnContext(
                self,
                state,
                moveBudget,
                conditionCycleIndices: _conditionCycleIndices);
            if (brainData.PrePlan(context, out string selectedOption))
                CurrentPrePlanOption = selectedOption;

            context.CommitPlanningRandom();
            _hasPrePlanned = true;
            return CurrentPrePlanOption;
        }

        private List<AbstractAction> PlanNextTurn(
            IReadOnlyDictionary<AbstractEntity, Vector2Int> plannedEntityPositions)
        {
            if (self == null)
                self = GetComponent<NonPlayerEntity>();

            if (!_hasPrePlanned)
                PrePlan();

            ClearConcretePlan();

            if (self == null)
                return new List<AbstractAction>();

            TakeOrRestorePlanSnapshot();

            if (brainData == null || self == null || self.Health <= 0)
                return self.plannedAction;

            PlayingState state = GameStateManager.Instance.GetCurrent<PlayingState>();
            if (state == null)
                return self.plannedAction;

            EnemyTurnContext context = new EnemyTurnContext(
                self,
                state,
                moveBudget,
                plannedEntityPositions,
                _conditionCycleIndices);

            brainData.Plan(context, CurrentPrePlanOption);

            context.CommitPlanningRandom();

            self.plannedAction.AddRange(context.PlannedActions);
            foreach (KeyValuePair<AbstractAction, Vector2Int> entry in context.ActionSourcePositions)
            {
                _plannedActionSources[entry.Key] = entry.Value;
            }

            return self.plannedAction;
        }

        private void TakeOrRestorePlanSnapshot()
        {
            if (!_hasPlanSnapshot)
            {
                _cycleIndicesBeforePlan.Clear();
                foreach (KeyValuePair<string, int> entry in _conditionCycleIndices)
                    _cycleIndicesBeforePlan[entry.Key] = entry.Value;

                _randomBeforePlan = self.EntityRandom?.Clone();
                _hasPlanSnapshot = true;
                return;
            }

            _conditionCycleIndices.Clear();
            foreach (KeyValuePair<string, int> entry in _cycleIndicesBeforePlan)
                _conditionCycleIndices[entry.Key] = entry.Value;

            if (_randomBeforePlan != null && self.EntityRandom != null)
                self.EntityRandom.CopyFrom(_randomBeforePlan);
        }

        private void ClearConcretePlan()
        {
            _plannedActionSources.Clear();
            if (self == null)
                return;

            self.plannedAction ??= new List<AbstractAction>();
            self.plannedAction.Clear();
        }

        public override bool TryGetPlannedActionSource(
            AbstractAction action,
            out Vector2Int sourcePosition)
        {
            sourcePosition = Vector2Int.zero;
            return action != null && _plannedActionSources.TryGetValue(action, out sourcePosition);
        }

        public override IEnumerator MakeTurn()
        {
            if (self.plannedAction == null || self.plannedAction.Count == 0)
            {
                CurrentPrePlanOption = string.Empty;
                _hasPrePlanned = false;
                yield break;
            }

            PlayingState state = GameStateManager.Instance.GetCurrent<PlayingState>();
            List<AbstractAction> actions = new List<AbstractAction>(self.plannedAction);

            for (int i = 0; i < actions.Count;)
            {
                AbstractAction action = actions[i];
                if (action is DirectionalAttackAction)
                {
                    int runStartIndex = i;
                    while (i < actions.Count && actions[i] is DirectionalAttackAction)
                        i++;

                    foreach (DirectionalAttackActionGroup group in BuildDirectionalAttackGroups(actions, runStartIndex, i))
                    {
                        bool activatedAny = false;
                        bool attackWindupUsed = false;
                        float delay = 0f;

                        foreach (AbstractAction groupedAction in group.Actions)
                        {
                            if (!TryExecuteActionWithoutDelay(
                                    groupedAction,
                                    state,
                                    suppressRepeatedAttackWindup: true,
                                    ref attackWindupUsed))
                            {
                                continue;
                            }

                            activatedAny = true;
                            delay = Mathf.Max(delay, GetActionDelay(groupedAction));
                        }

                        if (activatedAny)
                            yield return new WaitForSeconds(delay);
                    }

                    continue;
                }

                if (action is AreaAttackAction)
                {
                    // Every tile lands together, with one wind-up and one pause, instead of a pause per tile.
                    i++;
                    bool areaWindupUsed = false;
                    if (TryExecuteActionWithoutDelay(
                            action,
                            state,
                            suppressRepeatedAttackWindup: true,
                            ref areaWindupUsed))
                    {
                        yield return new WaitForSeconds(GetActionDelay(action));
                    }

                    continue;
                }

                i++;
                yield return ExecuteActionWithDefaultDelay(action, state);
            }

            self.plannedAction.Clear();
            _plannedActionSources.Clear();
            CurrentPrePlanOption = string.Empty;
            _hasPrePlanned = false;
        }

        private IEnumerator ExecuteActionWithDefaultDelay(AbstractAction action, PlayingState state)
        {
            _plannedActionSources.TryGetValue(action, out Vector2Int plannedSource);
            Vector2Int? source = _plannedActionSources.ContainsKey(action) ? plannedSource : null;

            if (!EnemyActionValidator.CanExecuteAction(action, self, state, source))
            {
                self.ClearNextTurnActionPreviewForAction(action);
                yield break;
            }

            OnBeforeAction(action);

            WorldEventContext context = new WorldEventContext();
            foreach (AbstractWorldEvent modifiedEvent in self.ModifyEvents(action.Activate(Cards.CardPlayContext.ForEntity(self, previewMode: false))))
            {
                if (!EnemyActionValidator.CanExecuteEvent(modifiedEvent, self, state))
                {
                    if (modifiedEvent is AttackWorldEvent)
                        self.ClearNextTurnActionPreviewForAction(action);

                    continue;
                }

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

        private bool TryExecuteActionWithoutDelay(
            AbstractAction action,
            PlayingState state,
            bool suppressRepeatedAttackWindup,
            ref bool attackWindupUsed)
        {
            _plannedActionSources.TryGetValue(action, out Vector2Int plannedSource);
            Vector2Int? source = _plannedActionSources.ContainsKey(action) ? plannedSource : null;

            if (!EnemyActionValidator.CanExecuteAction(action, self, state, source))
            {
                self.ClearNextTurnActionPreviewForAction(action);
                return false;
            }

            OnBeforeAction(action);

            bool activatedAny = false;
            WorldEventContext context = new WorldEventContext();
            foreach (AbstractWorldEvent modifiedEvent in self.ModifyEvents(action.Activate(Cards.CardPlayContext.ForEntity(self, previewMode: false))))
            {
                if (!EnemyActionValidator.CanExecuteEvent(modifiedEvent, self, state))
                {
                    if (modifiedEvent is AttackWorldEvent)
                        self.ClearNextTurnActionPreviewForAction(action);

                    continue;
                }

                bool isAttackEvent = modifiedEvent is AttackWorldEvent;
                if (!isAttackEvent || !suppressRepeatedAttackWindup || !attackWindupUsed)
                {
                    OnBeforeEvent(modifiedEvent);
                    if (isAttackEvent)
                        attackWindupUsed = true;
                }

                WorldEventResult result = modifiedEvent.ActivateWithResult(self, context);
                context.Record(result);
                activatedAny = true;

                if (isAttackEvent)
                    self.ClearNextTurnActionPreviewForAction(action);
            }

            WorldEventPipeline.NotifyCardResolved(context);
            OnAfterAction(action);
            return activatedAny;
        }

        private static List<DirectionalAttackActionGroup> BuildDirectionalAttackGroups(
            List<AbstractAction> actions,
            int startIndex,
            int endIndex)
        {
            List<DirectionalAttackActionGroup> groups = new List<DirectionalAttackActionGroup>();
            for (int i = startIndex; i < endIndex; i++)
            {
                if (actions[i] is not DirectionalAttackAction attackAction)
                    continue;

                string direction = attackAction.Direction ?? "";
                DirectionalAttackActionGroup group = groups.Find(entry => entry.Direction == direction);
                if (group == null)
                {
                    group = new DirectionalAttackActionGroup(direction);
                    groups.Add(group);
                }

                group.Actions.Add(actions[i]);
            }

            return groups;
        }

        private class DirectionalAttackActionGroup
        {
            public string Direction { get; }
            public List<AbstractAction> Actions { get; } = new List<AbstractAction>();

            public DirectionalAttackActionGroup(string direction)
            {
                Direction = direction;
            }
        }
    }
}
