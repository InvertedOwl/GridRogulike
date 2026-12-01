using System.Collections.Generic;
using System.Linq;
using Cards.CardEvents;
using Entities;
using StateManager;
using Types.Statuses;
using UnityEngine;

namespace Cards.Actions
{
    // Meant for self-targeted cards: the energy goes to the player, and the action finds the
    // Marked enemies on the board itself. They are counted when the card's events are built,
    // before any of them resolve, so attacks or "Consume all marks" on the same card that remove
    // Marks don't lower the energy gained.
    public class GainEnergyPerMarkedEnemyAction : AbstractAction
    {
        public int _amountPerEnemy;
        public int AmountPerEnemy { get { return _amountPerEnemy; } set { _amountPerEnemy = value; } }

        public GainEnergyPerMarkedEnemyAction(int baseCost, string color, AbstractEntity entity, int amountPerEnemy = 1)
            : base(baseCost, color, entity)
        {
            _amountPerEnemy = amountPerEnemy;
        }

        public override List<AbstractCardEvent> Activate(CardPlayContext context)
        {
            int energy = CountMarkedEnemies(context) * _amountPerEnemy;
            if (energy <= 0)
                return new List<AbstractCardEvent>();

            return new List<AbstractCardEvent> { new GainEnergyCardEvent(energy) };
        }

        // Glows while at least one enemy on the board is Marked.
        public override bool TryEvaluateCurrentCondition(CardPlayContext context, out bool isMet)
        {
            isMet = CountMarkedEnemies(context) > 0;
            return true;
        }

        private static int CountMarkedEnemies(CardPlayContext context)
        {
            PlayingState playingState = context?.PlayingState;
            if (playingState == null && GameStateManager.Instance != null)
                playingState = GameStateManager.Instance.GetCurrent<PlayingState>();

            if (playingState?.GetEntities() == null)
                return 0;

            return playingState.GetEntities().Count(boardEntity =>
                boardEntity != null &&
                boardEntity.entityType == EntityType.Enemy &&
                boardEntity.Health > 0 &&
                MarkedStatus.GetActiveMark(boardEntity) != null);
        }

        public override string GetText()
        {
            return "Gain " + _amountPerEnemy + " <energy> per marked enemy";
        }

        public override string GetText(CardActionPreview preview)
        {
            int baseTotal = preview.GetTotalBaseValue(CardPreviewKeys.Energy, 0);
            int finalTotal = preview.GetTotalFinalValue(CardPreviewKeys.Energy, baseTotal);
            return GetText() + " (" + preview.FormatValue("<energy>", baseTotal, finalTotal) + ")";
        }

        public override List<RectTransform> UpdateGraphic(GameObject diagram, GameObject tilePrefab,
            GameObject arrowPrefab)
        {
            return new List<RectTransform>();
        }

        public override string ToString()
        {
            return "Energy Per Marked Enemy " + _amountPerEnemy;
        }
    }
}
