using System.Collections.Generic;
using System.Linq;
using Cards;
using Cards.CardStatuses;
using Entities;
using Grid;
using Passives;
using StateManager;
using Types.Statuses;
using Types.Tiles;
using Unity.Mathematics.Geometry;
using UnityEngine;

namespace Cards.CardEvents
{
    public static class CardEventPipeline
    {
        // Temporarily off. When true, attacks from higher ground deal 125% damage and attacks from
        // lower ground deal 75% (see HeightDifferenceModifier). Set back to true to restore it.
        private static readonly bool HeightDamageModifierEnabled = false;

        public static List<AbstractCardEvent> Apply(
            List<AbstractCardEvent> eventQueue,
            AbstractEntity sourceEntity,
            Card? card = null,
            CardStatusDatabase.CardStatus cardStatus = null,
            bool previewMode = false)
        {
            List<AbstractCardEvent> modifiedEvents = new List<AbstractCardEvent>(eventQueue);

            if (card.HasValue && cardStatus != null && cardStatus.ModifyPlay != null)
            {
                modifiedEvents = cardStatus.ModifyPlay(modifiedEvents, card.Value);
            }

            if (sourceEntity is Player)
            {
                modifiedEvents = ApplyEnvironmentModifiers(modifiedEvents, sourceEntity, card, previewMode);
            }

            if (sourceEntity?.statusManager != null)
            {
                foreach (AbstractStatus status in sourceEntity.statusManager.statusList)
                {
                    modifiedEvents = status.Modify(modifiedEvents, previewMode);
                }
            }
            
            // Height diff
            modifiedEvents = HeightDifferenceModifier(modifiedEvents, sourceEntity, card, previewMode);

            if (sourceEntity is Player && HexGridManager.Instance != null)
            {
                string tileId = HexGridManager.Instance.HexType(sourceEntity.positionRowCol);
                TileEntry tile = TileData.tiles[tileId];
                TileContext tileContext = new TileContext(
                    sourceEntity.positionRowCol,
                    tileId,
                    sourceEntity,
                    previewMode);
                PlayingState playingState = GameStateManager.Instance.GetCurrent<PlayingState>();
                if (playingState.CanTriggerTile(sourceEntity.positionRowCol, tile))
                {
                    if (card != null)
                    {
                        modifiedEvents = tile.cardModifier.Invoke(modifiedEvents, card.Value, tileContext);
                        if (!previewMode &&
                            tile.shouldMarkAsTriggered != null &&
                            tile.shouldMarkAsTriggered.Invoke(modifiedEvents, card.Value, tileContext))
                        {
                            playingState.MarkTileTriggered(sourceEntity.positionRowCol, tile);     
                        }
                    }

                }
            }

            if (sourceEntity != null &&
                sourceEntity.entityType == EntityType.Enemy &&
                GameStateManager.Instance != null &&
                GameStateManager.Instance.IsCurrent<PlayingState>())
            {
                modifiedEvents = GameStateManager.Instance
                    .GetCurrent<PlayingState>()
                    .ApplyEnemyDamageScaling(modifiedEvents);
            }

            modifiedEvents = ApplyIncomingTileModifiers(modifiedEvents, sourceEntity, previewMode);

            if (previewMode)
                modifiedEvents = ApplyIncomingStatusModifiers(modifiedEvents, sourceEntity, previewMode);

            return modifiedEvents;
        }

        // Statuses on the target modify each incoming attack. A status that reacts to being attacked
        // (like Mark) waits for OnCardResolved to change itself, so every hit from one card is
        // treated the same, in previews and real plays alike.
        public static List<AbstractCardEvent> ApplyIncomingStatusModifiersForTarget(
            List<AbstractCardEvent> eventQueue,
            Vector2Int targetPosition,
            bool previewMode = false)
        {
            if (eventQueue == null ||
                GameStateManager.Instance == null ||
                !GameStateManager.Instance.IsCurrent<PlayingState>())
            {
                return eventQueue;
            }

            PlayingState playingState = GameStateManager.Instance.GetCurrent<PlayingState>();
            if (!playingState.EntitiesOnHex(targetPosition, out List<AbstractEntity> entities) || entities.Count == 0)
                return eventQueue;

            AbstractEntity targetEntity = entities.FirstOrDefault(entity => entity != null && entity.statusManager != null);
            if (targetEntity?.statusManager == null)
                return eventQueue;

            foreach (AbstractCardEvent cardEvent in eventQueue)
            {
                if (cardEvent is not AttackCardEvent attackEvent)
                    continue;

                foreach (AbstractStatus status in targetEntity.statusManager.statusList.ToList())
                {
                    if (status.Amount <= 0)
                        continue;

                    status.ModifyIncomingAttack(attackEvent, previewMode);
                }
            }

            return eventQueue;
        }

        private static List<AbstractCardEvent> ApplyIncomingStatusModifiers(
            List<AbstractCardEvent> eventQueue,
            AbstractEntity sourceEntity,
            bool previewMode)
        {
            List<AbstractCardEvent> modifiedEvents = new List<AbstractCardEvent>();

            foreach (AbstractCardEvent cardEvent in eventQueue)
            {
                if (TryGetIncomingTarget(cardEvent, sourceEntity, out Vector2Int targetPosition))
                {
                    modifiedEvents.AddRange(ApplyIncomingStatusModifiersForTarget(
                        new List<AbstractCardEvent> { cardEvent },
                        targetPosition,
                        previewMode));
                }
                else
                {
                    modifiedEvents.Add(cardEvent);
                }
            }

            return modifiedEvents;
        }

        public static void Activate(
            List<AbstractCardEvent> eventQueue,
            AbstractEntity sourceEntity,
            Card? card = null,
            CardStatusDatabase.CardStatus cardStatus = null)
        {
            ActivateResolved(
                Apply(eventQueue, sourceEntity, card, cardStatus),
                sourceEntity);
        }

        public static CardEventContext ActivateResolved(
            List<AbstractCardEvent> eventQueue,
            AbstractEntity sourceEntity,
            CardEventContext context = null)
        {
            // A caller that passes its own context (nested events) is still mid-play, so only the
            // call that created the context reports the play as resolved.
            bool ownsPlay = context == null;
            context ??= new CardEventContext();

            if (eventQueue != null)
            {
                foreach (AbstractCardEvent cardEvent in eventQueue)
                {
                    CardEventResult result = cardEvent.ActivateWithResult(sourceEntity, context);
                    context.Record(result);
                }
            }

            if (ownsPlay)
                NotifyCardResolved(context);

            return context;
        }

        /// <summary>
        /// Tells every status on every entity that a play has finished (see
        /// <see cref="AbstractStatus.OnCardResolved"/>). Anything that resolves a play's events
        /// without going through <see cref="ActivateResolved"/> must call this when it's done,
        /// or statuses that wait for the end of a play (like Mark) never hear about it.
        /// </summary>
        public static void NotifyCardResolved(CardEventContext context)
        {
            if (GameStateManager.Instance == null || !GameStateManager.Instance.IsCurrent<PlayingState>())
                return;

            context ??= new CardEventContext();
            PlayingState playingState = GameStateManager.Instance.GetCurrent<PlayingState>();

            foreach (AbstractEntity entity in playingState.GetEntities().ToList())
            {
                if (entity?.statusManager == null)
                    continue;

                foreach (AbstractStatus status in entity.statusManager.statusList.ToList())
                    status.OnCardResolved(context);
            }
        }

        private static List<AbstractCardEvent> HeightDifferenceModifier(List<AbstractCardEvent> eventQueue,
            AbstractEntity sourceEntity,
            Card? card,
            bool previewMode)
        {
            if (!HeightDamageModifierEnabled)
                return eventQueue;

            foreach (AbstractCardEvent cardevent in eventQueue)
            {
                if (cardevent is AttackCardEvent attackCardEvent)
                {
                    if (sourceEntity != null)
                    {
                        if (!(TryGetIncomingTarget(attackCardEvent, sourceEntity, out Vector2Int targetPosition)))
                        {
                            continue;
                        }
                        
                        int heightDiff = HexGridManager.Instance.GetHeight(sourceEntity.positionRowCol) 
                                         - HexGridManager.Instance.GetHeight(targetPosition);

                        if (heightDiff < 0)
                        {
                            attackCardEvent.amount = Mathf.RoundToInt(attackCardEvent.amount * .75f);
                        }
                        else if (heightDiff > 0)
                        {
                            attackCardEvent.amount = Mathf.RoundToInt(attackCardEvent.amount * 1.25f);
                        }
                    }
                }
            }

            return eventQueue;
        }

        private static List<AbstractCardEvent> ApplyEnvironmentModifiers(
            List<AbstractCardEvent> eventQueue,
            AbstractEntity sourceEntity,
            Card? card,
            bool previewMode)
        {
            if (EnvironmentManager.instance == null)
            {
                return eventQueue;
            }

            foreach (PassiveEntry entry in EnvironmentManager.instance.GetPassiveEntries())
            {
                if (entry == null || entry.ModifyEvents == null)
                    continue;

                PassiveContext passiveContext = new PassiveContext(entry.Name, sourceEntity, previewMode);
                eventQueue = entry.ModifyEvents.Invoke(eventQueue, card, passiveContext) ?? eventQueue;
            }

            return eventQueue;
        }

        private static List<AbstractCardEvent> ApplyIncomingTileModifiers(
            List<AbstractCardEvent> eventQueue,
            AbstractEntity sourceEntity,
            bool previewMode)
        {
            List<AbstractCardEvent> modifiedEvents = new List<AbstractCardEvent>();

            foreach (AbstractCardEvent cardEvent in eventQueue)
            {
                if (TryGetIncomingTarget(cardEvent, sourceEntity, out Vector2Int targetPosition))
                {
                    modifiedEvents.AddRange(ApplyIncomingTileModifiersForTarget(
                        new List<AbstractCardEvent> { cardEvent },
                        sourceEntity,
                        targetPosition,
                        previewMode));
                }
                else
                {
                    modifiedEvents.Add(cardEvent);
                }
            }

            return modifiedEvents;
        }

        public static List<AbstractCardEvent> ApplyIncomingTileModifiersForTarget(
            List<AbstractCardEvent> eventQueue,
            AbstractEntity sourceEntity,
            Vector2Int targetPosition,
            bool previewMode = false)
        {
            if (eventQueue == null ||
                HexGridManager.Instance == null ||
                GameStateManager.Instance == null ||
                !GameStateManager.Instance.IsCurrent<PlayingState>())
            {
                return eventQueue;
            }

            string tileId = HexGridManager.Instance.HexType(targetPosition);
            if (!TileData.tiles.TryGetValue(tileId, out TileEntry tile) || tile.incomingEventModifier == null)
                return eventQueue;

            AbstractEntity targetEntity = null;
            PlayingState playingState = GameStateManager.Instance.GetCurrent<PlayingState>();
            if (playingState.EntitiesOnHex(targetPosition, out List<AbstractEntity> entities) && entities.Count > 0)
            {
                targetEntity = entities[0];
            }

            TileContext tileContext = new TileContext(targetPosition, tileId, targetEntity, previewMode);
            return tile.incomingEventModifier.Invoke(eventQueue, tileContext) ?? eventQueue;
        }

        private static bool TryGetIncomingTarget(
            AbstractCardEvent cardEvent,
            AbstractEntity sourceEntity,
            out Vector2Int targetPosition)
        {
            targetPosition = default;

            if (cardEvent is not AttackCardEvent attackCardEvent)
                return false;

            if (attackCardEvent.usePosition)
            {
                targetPosition = attackCardEvent.position;
                return true;
            }

            if (sourceEntity is Player && attackCardEvent.manual)
                return false;

            if (sourceEntity == null || string.IsNullOrEmpty(attackCardEvent.direction))
                return false;

            targetPosition = HexGridManager.MoveHex(
                sourceEntity.positionRowCol,
                attackCardEvent.direction,
                attackCardEvent.distance);
            return true;
        }
    }
}
