using System.Linq;
using Entities;
using StateManager;
using UnityEngine;
using Util;
using WorldEvents;

namespace Types.Statuses
{
    /// <summary>
    /// The player takes half damage, rounded down, from attacks made by Marked enemies, halved again for each
    /// further stack (50% less, then 75%, then 88%...). Neutrals, allies and the player's own attacks are unchanged.
    /// </summary>
    public class VigilancePower : PowerStatus
    {
        public VigilancePower(int amount = 1) : base(amount)
        {
        }

        public override string PowerName => "Vigilance";

        public override string Description => "Take " + ReductionPercent + "% less <attack> from Marked enemies";

        // 50 for one stack, 75 for two, 88 for three: each stack halves what's left.
        private int ReductionPercent => Mathf.RoundToInt(100f * (1f - Mathf.Pow(0.5f, Mathf.Max(Amount, 1))));

        public override Color Color => HexColorUtility.HexToColor("#b8443f");

        public override void OnApply(AbstractEntity entity, int amountAdded)
        {
            // Marked enemies already planned to hit harder than they now will.
            if (!TryGetFight(out PlayingState playing))
                return;

            foreach (AbstractEntity other in playing.GetEntities().ToList())
            {
                if (IsMarkedEnemy(other))
                    playing.ReshowIntent(other);
            }
        }

        public override bool ModifyIncomingAttack(AttackWorldEvent attackEvent, AbstractEntity attacker, bool previewMode)
        {
            if (Amount <= 0 || attackEvent == null || attackEvent.amount <= 0 || !IsMarkedEnemy(attacker))
                return false;

            // Halved once per stack. Integer division rounds down each time: 5 becomes 2, then 1, then 0.
            for (int i = 0; i < Amount && attackEvent.amount > 0; i++)
                attackEvent.amount /= 2;

            if (!previewMode)
                AnnounceTrigger();

            return true;
        }

        /// <summary>
        /// A Mark on an enemy came or went, so the hit it plans on a player with this power changed:
        /// shows its intent again with the new numbers.
        /// </summary>
        public static void OnMarkChanged(AbstractEntity markedEntity)
        {
            if (markedEntity == null || markedEntity.entityType != EntityType.Enemy || !PlayerHasIt())
                return;

            if (TryGetFight(out PlayingState playing))
                playing.ReshowIntent(markedEntity);
        }

        private static bool TryGetFight(out PlayingState playing)
        {
            playing = GameStateManager.Instance != null
                ? GameStateManager.Instance.GetCurrent<PlayingState>()
                : null;
            return playing != null;
        }

        private static bool PlayerHasIt()
        {
            Player player = Player.Instance;
            return player != null &&
                   player.statusManager != null &&
                   player.statusManager.statusList.Any(status => status is VigilancePower && status.Amount > 0);
        }

        private static bool IsMarkedEnemy(AbstractEntity entity)
        {
            return entity != null &&
                   entity.entityType == EntityType.Enemy &&
                   MarkedStatus.GetActiveMark(entity) != null;
        }
    }
}
