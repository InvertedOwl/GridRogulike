using System;
using System.Collections.Generic;
using Cards.Actions;
using Cards.CardEvents;
using StateManager;
using UnityEngine;
using Util;

namespace Cards
{
    /// <summary>
    /// Builds the events a hand card makes, with its modifiers applied (its card status, the player's
    /// statuses, the environment and tiles): for a real play, for previews, and for restriction checks.
    /// </summary>
    public class CardEventBuilder
    {
        private readonly CardMonobehaviour _cardObject;

        public CardEventBuilder(CardMonobehaviour cardObject)
        {
            _cardObject = cardObject;
        }

        private Card Card => _cardObject.Card;

        private static PlayingState State => GameStateManager.Instance.GetCurrent<PlayingState>();

        /// <summary>The events of a real play against the chosen targets.</summary>
        public List<AbstractCardEvent> ForPlay(TargetSelection selection)
        {
            PlayingState state = State;
            CardPlayContext context = new CardPlayContext(_cardObject, Card, state.player, selection, state, false);
            return ApplyModifiers(Build(context, out _), previewMode: false);
        }

        /// <summary>
        /// The events if the card were played on this selection, for hover previews. An action without a preview
        /// of its own shows what playing it would do.
        /// </summary>
        public List<AbstractCardEvent> ForTargetPreview(TargetSelection selection)
        {
            if (State is not { } state)
                return new List<AbstractCardEvent>();

            CardPlayContext context = new CardPlayContext(_cardObject, Card, state.player, selection, state, true);
            List<AbstractCardEvent> eventQueue = new List<AbstractCardEvent>();
            for (int actionIndex = 0; actionIndex < Card.Actions.Count; actionIndex++)
            {
                CardPlayContext actionContext = context.WithActionIndex(actionIndex);
                List<AbstractCardEvent> cardEvents = Card.Actions[actionIndex].Preview(actionContext);
                if (cardEvents == null || cardEvents.Count == 0)
                    cardEvents = Card.Actions[actionIndex].Activate(actionContext);

                foreach (AbstractCardEvent cardEvent in cardEvents)
                {
                    cardEvent.PreviewSourceActionIndex = actionIndex;
                    eventQueue.Add(cardEvent);
                }
            }

            return ApplyModifiers(eventQueue, previewMode: true);
        }

        /// <summary>The card's previewed events, for restriction checks. Empty if they can't be built.</summary>
        public List<AbstractCardEvent> ForRestrictionCheck()
        {
            try
            {
                return WhileCountedAsPlayed(() => ApplyModifiers(Build(PreviewContext(), out _), previewMode: true));
            }
            catch (Exception exception)
            {
                Debug.LogWarning("Could not build card restriction preview events for " + _cardObject.name + ": " +
                                 exception.Message);
                return new List<AbstractCardEvent>();
            }
        }

        /// <summary>Each action's events before and after modifiers, for the numbers in the card's text.</summary>
        public Dictionary<AbstractAction, CardActionPreview> ActionPreviews()
        {
            Dictionary<AbstractAction, CardActionPreview> previews = new Dictionary<AbstractAction, CardActionPreview>();
            if (Card.Actions == null ||
                GameStateManager.Instance == null ||
                !GameStateManager.Instance.IsCurrent<PlayingState>())
            {
                return previews;
            }

            for (int i = 0; i < Card.Actions.Count; i++)
            {
                previews[Card.Actions[i]] = new CardActionPreview(
                    i, new List<CardEventPreviewSnapshot>(), new List<AbstractCardEvent>());
            }

            try
            {
                WhileCountedAsPlayed(() =>
                {
                    List<AbstractCardEvent> modified = ApplyModifiers(
                        Build(PreviewContext(), out List<CardEventPreviewSnapshot> snapshots),
                        previewMode: true);

                    for (int i = 0; i < Card.Actions.Count; i++)
                        previews[Card.Actions[i]] = new CardActionPreview(i, snapshots, modified);

                    return previews;
                });
            }
            catch
            {
                // Runs every frame for the card text, so a preview that can't be built (say, mid board change)
                // just shows the plain numbers instead of logging each frame.
            }

            return previews;
        }

        // The selection a text preview uses: the hovered target if there is one. Otherwise targets the card picks
        // itself (like every enemy in range), or none: a card the player aims has no target until they pick one,
        // and previewing it against the first nearby entity would show numbers for a target they didn't choose.
        private CardPlayContext PreviewContext()
        {
            PlayingState state = State;
            TargetSelection availableTargets = _cardObject.ResolveAvailableTargets(true);
            TargetSelection selection = _cardObject.HoveredTargetPreview ??
                                        (availableTargets.Definition.CanPlayFromCardClick
                                            ? availableTargets
                                            : TargetSelection.Empty(availableTargets.Definition));

            return new CardPlayContext(_cardObject, Card, state?.player, selection, state, true);
        }

        private List<AbstractCardEvent> Build(CardPlayContext context, out List<CardEventPreviewSnapshot> snapshots)
        {
            snapshots = new List<CardEventPreviewSnapshot>();
            List<AbstractCardEvent> eventQueue = new List<AbstractCardEvent>();

            for (int actionIndex = 0; actionIndex < Card.Actions.Count; actionIndex++)
            {
                foreach (AbstractCardEvent cardEvent in Card.Actions[actionIndex].Activate(context.WithActionIndex(actionIndex)))
                {
                    cardEvent.PreviewSourceActionIndex = actionIndex;
                    snapshots.Add(new CardEventPreviewSnapshot(cardEvent));
                    eventQueue.Add(cardEvent);
                }
            }

            return eventQueue;
        }

        private List<AbstractCardEvent> ApplyModifiers(List<AbstractCardEvent> eventQueue, bool previewMode)
        {
            return CardEventPipeline.Apply(eventQueue, State?.player, Card, _cardObject.CardStatus, previewMode);
        }

        // A real play bumps the played-card counts before building its events, so previews count this card as
        // played too. The counts are put back afterwards.
        private static T WhileCountedAsPlayed<T>(Func<T> build)
        {
            int playedThisBattle = BattleStats.CardsPlayedThisBattle;
            int playedThisTurn = BattleStats.CardsPlayedThisTurn;

            try
            {
                BattleStats.CardsPlayedThisBattle += 1;
                BattleStats.CardsPlayedThisTurn += 1;
                return build();
            }
            finally
            {
                BattleStats.CardsPlayedThisBattle = playedThisBattle;
                BattleStats.CardsPlayedThisTurn = playedThisTurn;
            }
        }
    }
}
