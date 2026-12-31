using Cards;
using System.Collections.Generic;
using System.Linq;
using Entities;
using Grid;
using StateManager;
using StateManager.Combat;
using Types.Statuses;
using UnityEngine;

namespace WorldEvents
{
    public class AttackWorldEvent: AbstractWorldEvent
    {
        public override float DurationSeconds => WorldEventTiming.BeatSeconds;

        public const string DefaultAttackHitFxKey = "SmallExplosionFire";

        public Vector2Int position;
        public int distance;
        public string direction;
        public int amount;
        public AbstractStatus status;
        public bool manual = true;
        public string hitFxKey;

        public bool usePosition = false;

        /// <summary>The crystal chain this attack is part of, if a crystal's burst made it. Null for other attacks.</summary>
        public CrystalBursts.Chain crystalChain;

        public AttackWorldEvent(
            int distance,
            string direction,
            int amount,
            AbstractStatus status = null,
            bool manual = true,
            string hitFxKey = DefaultAttackHitFxKey)
        {
            this.distance = distance;
            this.direction = direction;
            this.amount = amount;
            this.status = status;
            this.manual = manual;
            this.hitFxKey = hitFxKey;
        }

        public AttackWorldEvent(
            Vector2Int position,
            int amount,
            AbstractStatus status = null,
            bool manual = true,
            string hitFxKey = DefaultAttackHitFxKey)
        {
            this.amount = amount;
            this.position = position;
            this.status = status;
            this.usePosition = true;
            this.manual = manual;
            this.hitFxKey = hitFxKey;
        }

        public AttackWorldEvent Copy()
        {
            AttackWorldEvent copy = usePosition
                ? new AttackWorldEvent(position, amount, status, manual, hitFxKey)
                : new AttackWorldEvent(distance, direction, amount, status, manual, hitFxKey);

            copy.PreviewSourceActionIndex = PreviewSourceActionIndex;
            copy.crystalChain = crystalChain;
            return copy;
        }

        public override Dictionary<string, PreviewValue> GetPreviewValues()
        {
            Dictionary<string, PreviewValue> values = new Dictionary<string, PreviewValue>
            {
                [CardPreviewKeys.Damage] = PreviewValue.Int(amount),
                [CardPreviewKeys.Direction] = PreviewValue.Text(direction)
            };

            if (!usePosition)
                values[CardPreviewKeys.Distance] = PreviewValue.Int(distance);

            if (status != null)
            {
                values[CardPreviewKeys.StatusAmount] = PreviewValue.Int(status.Amount);
                values[CardPreviewKeys.StatusName] = PreviewValue.Text(status.GetType().Name);
            }

            return values;
        }


        public override void Activate(AbstractEntity entity)
        {
            ActivateWithResult(entity, new WorldEventContext());
        }

        public override WorldEventResult ActivateWithResult(AbstractEntity entity, WorldEventContext context)
        {
            if (entity == null)
                return new WorldEventResult(this);

            if (GameStateManager.Instance.GetCurrent<PlayingState>() is { } playing)
            {
                Vector2Int targetPosition;
                if (usePosition)
                {
                    targetPosition = position;
                }
                else
                {
                    targetPosition = HexGridManager.MoveHex(entity.positionRowCol, direction, distance);
                }

                List<AbstractWorldEvent> modifiedEvents = WorldEventPipeline.ApplyIncomingStatusModifiersForTarget(
                    new List<AbstractWorldEvent> { this },
                    targetPosition,
                    entity);
                AttackWorldEvent modifiedAttack = modifiedEvents.OfType<AttackWorldEvent>().FirstOrDefault() ?? this;
                WorldEventResult result = playing.DamageEntities(
                    targetPosition,
                    modifiedAttack.amount,
                    modifiedAttack.status,
                    modifiedAttack,
                    entity);
                PlayAttackHitFx(playing, targetPosition, hitFxKey);
                RangedStatus.ConsumeAfterAttack(entity);

                // A crystal that was hit bursts, which can set off other crystals.
                playing.Crystals.OnAttacked(result.DamagedEntities, this, context);
                return result;
            }

            return new WorldEventResult(this);
        }

        public static void PlayAttackHitFx(
            PlayingState playing,
            Vector2Int targetPosition,
            string hitFxKey = DefaultAttackHitFxKey)
        {
            if (FXManager.Instance == null || string.IsNullOrWhiteSpace(hitFxKey))
                return;

            Vector3 spawnPosition = HexGridManager.GetHexCenter(targetPosition.x, targetPosition.y);

            if (playing.EntitiesOnHex(targetPosition, out List<AbstractEntity> entities) && entities.Count > 0)
            {
                spawnPosition = entities[0].transform.position;
            }
            else if (HexGridManager.Instance != null &&
                     HexGridManager.Instance._hexObjects.TryGetValue(targetPosition, out GameObject hexObject) &&
                     hexObject != null)
            {
                spawnPosition = hexObject.transform.position;
            }

            FXManager.Instance.TryPlay(hitFxKey, spawnPosition);
        }
    }
}
