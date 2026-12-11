using System.Collections.Generic;
using Cards.CardEvents;
using Entities;
using StateManager;
using Types.Statuses;
using UnityEngine;

namespace Grid
{
    /// <summary>Rules for manual attacks: attacks the player aims by clicking an enemy.</summary>
    public static class ManualAttack
    {
        /// <summary>The tile an attack from origin lands on. False when it has no tile, or lands off the board.</summary>
        public static bool TryGetTargetTile(AttackCardEvent attack, Vector2Int origin, out Vector2Int position)
        {
            if (!attack.usePosition && string.IsNullOrEmpty(attack.direction) && attack.distance > 0)
            {
                position = Vector2Int.zero;
                return false;
            }

            position = attack.usePosition
                ? attack.position
                : HexGridManager.MoveHex(origin, attack.direction, attack.distance);

            return HexGridManager.Instance.BoardDictionary.ContainsKey(position);
        }

        /// <summary>
        /// Whether the next queued attack hits the previous one's target without another click: it's the same
        /// attack, or it comes from the same action on the card.
        /// </summary>
        public static bool SharesTarget(AttackCardEvent previous, AttackCardEvent next)
        {
            if (previous == null || next == null)
                return false;

            if (ReferenceEquals(previous, next))
                return true;

            return previous.PreviewSourceActionIndex >= 0 &&
                   previous.PreviewSourceActionIndex == next.PreviewSourceActionIndex;
        }

        /// <summary>The attack after the target tile's and target's modifiers. previewMode changes a copy.</summary>
        public static AttackCardEvent WithIncomingModifiers(
            AttackCardEvent attack,
            PlayingState state,
            Vector2Int targetPosition,
            bool previewMode)
        {
            AttackCardEvent attackToModify = previewMode ? attack.Copy() : attack;
            List<AbstractCardEvent> modifiedEvents = CardEventPipeline.ApplyIncomingTileModifiersForTarget(
                new List<AbstractCardEvent> { attackToModify },
                state.player,
                targetPosition,
                previewMode);
            modifiedEvents = CardEventPipeline.ApplyIncomingStatusModifiersForTarget(
                modifiedEvents,
                targetPosition,
                previewMode);

            foreach (AbstractCardEvent cardEvent in modifiedEvents)
            {
                if (cardEvent is AttackCardEvent modifiedAttack)
                    return modifiedAttack;
            }

            return attackToModify;
        }

        /// <summary>
        /// The player hits the target with a queued attack: damage and status, then the card's follow-ups for
        /// that hit, then the hit effects.
        /// </summary>
        public static void Resolve(
            AttackCardEvent queuedAttack,
            AbstractEntity target,
            PlayingState state,
            CardMonobehaviour card)
        {
            if (queuedAttack == null || target == null || target.Health <= 0)
                return;

            Vector2Int targetPosition = target.positionRowCol;
            AttackCardEvent attack = WithIncomingModifiers(queuedAttack, state, targetPosition, false);

            CardEventResult result = state.DamageEntities(
                targetPosition, attack.amount, attack.status, attack, state.player);
            card?.ActivateManualAttackFollowUps(queuedAttack, target, result);

            // This path resolves outside ActivateResolved, so report the attack as a finished play.
            CardEventContext context = new CardEventContext();
            context.Record(result);
            CardEventPipeline.NotifyCardResolved(context);

            AttackCardEvent.PlayAttackHitFx(state, targetPosition, attack.hitFxKey);
            RangedStatus.ConsumeAfterAttack(state.player);
            NudgeToward(state.player.transform, target.transform.position);
        }

        // The attacker lunges half a unit toward the target; its LerpPosition eases it back.
        private static void NudgeToward(Transform attacker, Vector3 targetWorldPosition)
        {
            Vector3 worldOffset = (targetWorldPosition - attacker.position).normalized * 0.5f;
            attacker.localPosition += attacker.parent != null
                ? attacker.parent.InverseTransformVector(worldOffset)
                : worldOffset;
        }
    }
}
