using System.Linq;
using Entities;
using StateManager;
using UnityEngine;
using Util;
using WorldEvents;

namespace Types.Statuses
{
    /// <summary>
    /// The player takes half damage, rounded down, from attacks made by Marked enemies. Neutrals, allies and the
    /// player's own attacks are unchanged. More stacks don't halve it again.
    /// </summary>
    public class VigilancePower : PowerStatus
    {
        public VigilancePower(int amount = 1) : base(amount)
        {
        }

        public override string PowerName => "Vigilance";

        public override string Description => "Take 50% less <attack> from Marked enemies";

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

            // Integer division rounds down: 5 becomes 2, 1 becomes 0.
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
