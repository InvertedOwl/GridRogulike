using System;
using System.Collections;
using System.Collections.Generic;
using Entities;
using UnityEngine;

namespace WorldEvents
{
    /// <summary>
    /// How long world events take. An event's <see cref="AbstractWorldEvent.DurationSeconds"/> is in seconds at
    /// animation speed 1, and the animation speed setting scales it.
    /// </summary>
    public static class WorldEventTiming
    {
        /// <summary>One beat: how long the board shows an attack, a move, or anything else you watch happen.</summary>
        public const float BeatSeconds = 1f / 3f;

        public static float Scaled(float seconds)
        {
            return seconds / Mathf.Max(0.01f, GameSettings.AnimationSpeed);
        }
    }

    /// <summary>Lets the caller of a play check and react to each of its events as it lands.</summary>
    public sealed class WorldEventHooks
    {
        /// <summary>Whether the event can still happen now. An event it turns down doesn't land or take time.</summary>
        public Func<AbstractWorldEvent, bool> CanActivate;

        public Action<AbstractWorldEvent> BeforeActivate;
        public Action<AbstractWorldEvent, WorldEventResult> AfterActivate;
    }

    /// <summary>
    /// Resolves world events over time during a fight, so the events set the pace instead of fixed waits.
    /// <para>
    /// A play (a card, an enemy action, a tile or power firing) lands one action at a time: the events that came
    /// from the same action (same <see cref="AbstractWorldEvent.PreviewSourceActionIndex"/>) land together, and the
    /// board gets the longest of their <see cref="AbstractWorldEvent.DurationSeconds"/> before the next action
    /// lands. Plays resolve in the order they started. Whatever an event sets off while it lands (a crystal
    /// bursting, a tile the player was pushed onto) goes next, before the rest of its play. A reaction that passes
    /// the play's context joins that play, so the play only counts as resolved once its reactions have landed.
    /// </para>
    /// </summary>
    public sealed class WorldEventRunner
    {
        /// <summary>One play's progress. Resolved once every step of it, and every reaction that joined it, landed.</summary>
        public sealed class Play
        {
            internal Play(WorldEventContext context, bool reportsResolved)
            {
                Context = context;
                ReportsResolved = reportsResolved;
            }

            public WorldEventContext Context { get; }
            public bool IsResolved { get; internal set; }

            // Only the call that made the context tells statuses the play resolved (see
            // WorldEventPipeline.NotifyCardResolved); a caller that passed its own context is still mid-play.
            internal bool ReportsResolved { get; }
            internal int PendingSteps;
            internal Action<WorldEventContext> OnResolved;

            /// <summary>Waits until the play and its reactions have landed (or the fight ended).</summary>
            public IEnumerator WaitUntilResolved()
            {
                while (!IsResolved)
                    yield return null;
            }
        }

        // Events that land together, then wait.
        private sealed class Step
        {
            public Step(Play play, AbstractEntity source, WorldEventHooks hooks, List<AbstractWorldEvent> events)
            {
                Play = play;
                Source = source;
                Hooks = hooks;
                Events = events;
            }

            public Play Play { get; }
            public AbstractEntity Source { get; }
            public WorldEventHooks Hooks { get; }
            public List<AbstractWorldEvent> Events { get; }
        }

        private readonly MonoBehaviour _host;
        private readonly List<Step> _steps = new List<Step>();
        private Coroutine _routine;
        private bool _running;

        // The step landing right now. Plays started while it lands are its reactions, and go next.
        private Step _landingStep;
        private int _reactionInsertIndex;

        // Goes up with every Clear, so a run that was cleared mid-step stops instead of landing the rest.
        private int _generation;

        public WorldEventRunner(MonoBehaviour host)
        {
            _host = host;
        }

        /// <summary>Raised whenever the last queued event has landed and its time has passed.</summary>
        public event Action Settled;

        /// <summary>Whether events are landing or waiting to land.</summary>
        public bool IsBusy => _running || _steps.Count > 0;

        /// <summary>
        /// Queues a play. If nothing else is resolving, its first action lands right away. Passing a context that a
        /// queued play already uses adds these events to that play.
        /// </summary>
        /// <param name="landTogether">Land every event at once, whatever action it came from.</param>
        public Play Enqueue(
            List<AbstractWorldEvent> events,
            AbstractEntity source,
            WorldEventContext context = null,
            WorldEventHooks hooks = null,
            Action<WorldEventContext> onResolved = null,
            bool landTogether = false)
        {
            Play play = FindPlay(context) ?? new Play(context ?? new WorldEventContext(), reportsResolved: context == null);
            if (onResolved != null)
                play.OnResolved += onResolved;

            // A play with no events still resolves in its turn, so statuses hear about it in order.
            List<List<AbstractWorldEvent>> groups = landTogether
                ? new List<List<AbstractWorldEvent>> { events != null ? new List<AbstractWorldEvent>(events) : new List<AbstractWorldEvent>() }
                : GroupByAction(events);

            foreach (List<AbstractWorldEvent> group in groups)
            {
                Step step = new Step(play, source, hooks, group);
                play.PendingSteps++;

                if (_landingStep != null)
                    _steps.Insert(_reactionInsertIndex++, step);
                else
                    _steps.Add(step);
            }

            if (!_running)
            {
                // Set first: the first step lands inside StartCoroutine, and anything it queues must not start
                // a second run.
                _running = true;
                if (_host != null && _host.isActiveAndEnabled)
                {
                    Coroutine routine = _host.StartCoroutine(Run());
                    if (_running)
                        _routine = routine;
                }
                else
                {
                    // Nothing can wait without a running host, so land everything now.
                    RunImmediately();
                }
            }

            return play;
        }

        /// <summary>Waits until nothing is landing or queued (or the fight ended).</summary>
        public IEnumerator WaitUntilIdle()
        {
            while (IsBusy)
                yield return null;
        }

        /// <summary>
        /// Drops everything queued, for the end of a fight. Every unfinished play counts as resolved so nothing
        /// waits on it forever; whoever waited checks the fight is still on before going on.
        /// </summary>
        public void Clear()
        {
            if (_routine != null && _host != null)
                _host.StopCoroutine(_routine);

            if (_landingStep != null)
                _landingStep.Play.IsResolved = true;

            foreach (Step step in _steps)
                step.Play.IsResolved = true;

            _steps.Clear();
            _routine = null;
            _running = false;
            _landingStep = null;
            _reactionInsertIndex = 0;
            _generation++;
        }

        private IEnumerator Run()
        {
            int generation = _generation;
            while (_steps.Count > 0)
            {
                Step step = _steps[0];
                _steps.RemoveAt(0);

                float seconds = Land(step);
                if (generation != _generation)
                    yield break;

                if (seconds > 0f)
                    yield return new WaitForSeconds(WorldEventTiming.Scaled(seconds));

                FinishStep(step);
            }

            _running = false;
            _routine = null;
            Settled?.Invoke();
        }

        private void RunImmediately()
        {
            int generation = _generation;
            while (_steps.Count > 0)
            {
                Step step = _steps[0];
                _steps.RemoveAt(0);
                Land(step);
                if (generation != _generation)
                    return;

                FinishStep(step);
            }

            _running = false;
            Settled?.Invoke();
        }

        // Lands the step's events and returns how long the board needs to show them.
        private float Land(Step step)
        {
            float longest = 0f;
            int generation = _generation;
            _landingStep = step;
            _reactionInsertIndex = 0;

            try
            {
                foreach (AbstractWorldEvent worldEvent in step.Events)
                {
                    if (generation != _generation)
                        break;

                    if (worldEvent == null)
                        continue;

                    // One broken event mustn't stop the fight: the runner would stay busy and lock the input.
                    try
                    {
                        if (step.Hooks?.CanActivate != null && !step.Hooks.CanActivate(worldEvent))
                            continue;

                        step.Hooks?.BeforeActivate?.Invoke(worldEvent);
                        WorldEventResult result = worldEvent.ActivateWithResult(step.Source, step.Play.Context);
                        step.Play.Context.Record(result);
                        step.Hooks?.AfterActivate?.Invoke(worldEvent, result);
                        longest = Mathf.Max(longest, worldEvent.DurationSeconds);
                    }
                    catch (Exception exception)
                    {
                        Debug.LogException(exception);
                    }
                }
            }
            finally
            {
                _landingStep = null;
            }

            return longest;
        }

        private void FinishStep(Step step)
        {
            Play play = step.Play;
            play.PendingSteps--;
            if (play.PendingSteps > 0 || play.IsResolved)
                return;

            try
            {
                if (play.ReportsResolved)
                    WorldEventPipeline.NotifyCardResolved(play.Context);

                play.OnResolved?.Invoke(play.Context);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
            finally
            {
                play.IsResolved = true;
            }
        }

        private Play FindPlay(WorldEventContext context)
        {
            if (context == null)
                return null;

            if (_landingStep != null && _landingStep.Play.Context == context)
                return _landingStep.Play;

            foreach (Step step in _steps)
            {
                if (step.Play.Context == context)
                    return step.Play;
            }

            return null;
        }

        // Splits a play into steps: neighboring events from the same action land together.
        private static List<List<AbstractWorldEvent>> GroupByAction(List<AbstractWorldEvent> events)
        {
            List<List<AbstractWorldEvent>> groups = new List<List<AbstractWorldEvent>>();
            if (events == null || events.Count == 0)
            {
                groups.Add(new List<AbstractWorldEvent>());
                return groups;
            }

            List<AbstractWorldEvent> current = null;
            int currentAction = int.MinValue;
            foreach (AbstractWorldEvent worldEvent in events)
            {
                int action = worldEvent?.PreviewSourceActionIndex ?? -1;
                if (current == null || action != currentAction)
                {
                    current = new List<AbstractWorldEvent>();
                    groups.Add(current);
                    currentAction = action;
                }

                current.Add(worldEvent);
            }

            return groups;
        }
    }
}
