using Cards.CardList;
using Entities;
using StateManager;

namespace Cards
{
    public class CardPlayContext
    {
        public CardMonobehaviour CardMono { get; }
        public Card Card { get; }
        public AbstractEntity SourceEntity { get; }
        public TargetSelection Targets { get; }
        public PlayingState PlayingState { get; }
        public bool PreviewMode { get; }
        public int ActionIndex { get; }

        public TargetDefinition TargetDefinition => Targets?.Definition ?? Card.TargetDefinition ?? Cards.CardList.TargetDefinition.None;

        public CardPlayContext(
            CardMonobehaviour cardMono,
            Card card,
            AbstractEntity sourceEntity,
            TargetSelection targets,
            PlayingState playingState,
            bool previewMode,
            int actionIndex = -1)
        {
            CardMono = cardMono;
            Card = card;
            SourceEntity = sourceEntity;
            Targets = targets ?? TargetSelection.Empty(card.TargetDefinition);
            PlayingState = playingState;
            PreviewMode = previewMode;
            ActionIndex = actionIndex;
        }

        /// <summary>
        /// A context for an action an entity runs on its own (enemy turns, intent previews, queued
        /// next-turn actions): no card, no card object and no targets, with the entity as the source.
        /// </summary>
        public static CardPlayContext ForEntity(AbstractEntity sourceEntity, bool previewMode)
        {
            PlayingState playingState =
                GameStateManager.Instance != null && GameStateManager.Instance.IsCurrent<PlayingState>()
                    ? GameStateManager.Instance.GetCurrent<PlayingState>()
                    : null;

            return new CardPlayContext(
                null,
                default,
                sourceEntity,
                TargetSelection.Empty(),
                playingState,
                previewMode);
        }

        public CardPlayContext WithActionIndex(int actionIndex)
        {
            return new CardPlayContext(
                CardMono,
                Card,
                SourceEntity,
                Targets,
                PlayingState,
                PreviewMode,
                actionIndex);
        }

        public RandomState GetStableActionRandom(string actionTypeName, string stream = "default")
        {
            string safeStream = string.IsNullOrEmpty(stream) ? "default" : stream;
            string safeActionType = string.IsNullOrEmpty(actionTypeName) ? "action" : actionTypeName;
            string key = $"card:{Card.UniqueId}:action:{ActionIndex}:{safeActionType}:{safeStream}";
            RandomState random = RunInfo.NewRandom(key);
            return PreviewMode ? random.Clone() : random;
        }
    }
}
