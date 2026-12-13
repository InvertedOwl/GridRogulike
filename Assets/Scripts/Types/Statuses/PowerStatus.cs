using System;
using System.Collections.Generic;
using Cards;
using Cards.Actions;
using Entities;
using WorldEvents;
using UnityEngine;

namespace Types.Statuses
{
    /// <summary>
    /// A status that lasts the rest of the combat instead of ticking down: what a power card gives
    /// (see <see cref="GainPowerAction"/>). Amount is its stack count, so playing the same power again
    /// adds to it, and it is cleared with the player's other statuses when combat ends.
    /// It shows on the power shelf (<see cref="Util.PowerShelf"/>) rather than as an icon on the entity,
    /// and the shelf pops out its trigger actions each time it fires.
    /// </summary>
    public abstract class PowerStatus : AbstractStatus
    {
        /// <summary>Raised when any power fires, with the actions it ran (for the trigger pop-out).</summary>
        public static event Action<PowerStatus, IReadOnlyList<AbstractAction>> Triggered;

        private List<AbstractAction> _triggerActions;
        private int _triggerActionsAmount = int.MinValue;
        private bool _firing;

        protected PowerStatus(int amount)
        {
            Amount = amount;
        }

        public abstract string PowerName { get; }

        /// <summary>What the power does, for its card and shelf panel. Card tags like &lt;attack&gt; work.</summary>
        public abstract string Description { get; }

        public virtual Color Color => new Color(0.42f, 0.3f, 0.66f);

        /// <summary>
        /// The actions the power runs when it fires, for its current Amount. Built again only when Amount
        /// changes, since creating actions advances the deterministic action ids.
        /// </summary>
        public IReadOnlyList<AbstractAction> TriggerActions
        {
            get
            {
                if (_triggerActions == null || _triggerActionsAmount != Amount)
                {
                    _triggerActions = CreateTriggerActions() ?? new List<AbstractAction>();
                    _triggerActionsAmount = Amount;
                }

                return _triggerActions;
            }
        }

        protected virtual List<AbstractAction> CreateTriggerActions()
        {
            return new List<AbstractAction>();
        }

        public override List<AbstractWorldEvent> Modify(List<AbstractWorldEvent> worldEvent)
        {
            return worldEvent;
        }

        // Powers never tick down.
        public override void OnEndTurn()
        {
        }

        /// <summary>
        /// Runs the trigger actions as this power's entity, through the same pipeline as a card (so other
        /// statuses still modify them), then announces the trigger. A power that fires on
        /// <see cref="AbstractStatus.OnCardResolved"/> hears its own play resolve; this ignores that. In a fight
        /// the play lands over time, so the power counts as firing until it has.
        /// </summary>
        protected void Fire()
        {
            if (_firing || Entity == null || Amount <= 0)
                return;

            IReadOnlyList<AbstractAction> actions = TriggerActions;
            _firing = true;
            bool resolving = false;
            try
            {
                CardPlayContext context = CardPlayContext.ForEntity(Entity, previewMode: false);
                List<AbstractWorldEvent> events = new List<AbstractWorldEvent>();
                for (int i = 0; i < actions.Count; i++)
                {
                    AbstractAction action = actions[i];
                    action.entity = Entity;
                    List<AbstractWorldEvent> actionEvents = action.Activate(context.WithActionIndex(i));
                    if (actionEvents == null)
                        continue;

                    // Each action's events land together, and the next action waits for them.
                    foreach (AbstractWorldEvent worldEvent in actionEvents)
                    {
                        if (worldEvent != null)
                            worldEvent.PreviewSourceActionIndex = i;
                    }

                    events.AddRange(actionEvents);
                }

                if (events.Count > 0)
                {
                    resolving = true;
                    WorldEventPipeline.Activate(events, Entity, onResolved: _ => _firing = false);
                }
            }
            catch
            {
                _firing = false;
                throw;
            }
            finally
            {
                if (!resolving)
                    _firing = false;
            }

            AnnounceTrigger(actions);
        }

        /// <summary>Shows the trigger on the power shelf without running anything (for powers that only modify).</summary>
        protected void AnnounceTrigger(IReadOnlyList<AbstractAction> shownActions = null)
        {
            Triggered?.Invoke(this, shownActions ?? TriggerActions);
        }
    }
}
