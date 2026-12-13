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

namespace WorldEvents
{
    public static class WorldEventPipeline
    {
        // When true, attacks from higher ground deal 125% damage and attacks from lower ground
        // deal 75% (see HeightDifferenceModifier). Set to false to turn it off.
        private static readonly bool HeightDamageModifierEnabled = true;

        /// <param name="sourcePosition">
        /// Where the source will stand when these events land, if not where it stands now: an entity's intent
        /// previews each planned attack from where its planned moves leave it. Used to find the tile each attack
        /// hits (for height, the target's tile and the target's statuses).
        /// </param>
        /// <param name="plannedSourceStatuses">
        /// Statuses the source will have given itself by the time these events land, but doesn't have yet: an
        /// entity's intent previews a buff from an earlier planned action on its later ones. They modify the
        /// events as if they were already on the source, at the same step as its other statuses.
        /// </param>
        public static List<AbstractWorldEvent> Apply(
            List<AbstractWorldEvent> eventQueue,
            AbstractEntity sourceEntity,
            Card? card = null,
            CardStatusDatabase.CardStatus cardStatus = null,
            bool previewMode = false,
            Vector2Int? sourcePosition = null,
            IReadOnlyList<AbstractStatus> plannedSourceStatuses = null)
        {
            List<AbstractWorldEvent> modifiedEvents = new List<AbstractWorldEvent>(eventQueue);

            if (card.HasValue && cardStatus != null && cardStatus.ModifyPlay != null)
            {
                modifiedEvents = cardStatus.ModifyPlay(modifiedEvents, card.Value);
            }

            if (sourceEntity is Player)
            {
                modifiedEvents = ApplyEnvironmentModifiers(modifiedEvents, sourceEntity, card, previewMode);
            }

            // Statuses/Powers
            // Every entity's statuses should get a say in every world event so we let every entity modify events
            // ModifyAnyPlay only passes a status its own entity's plays unless the status overrides it to reach
            // other entities' plays, so self buffs don't need to check whose play it is

            // The main goal is to allow the player to buff crystals and turrets with their own status
            if (sourceEntity?.statusManager != null && GameStateManager.Instance != null && GameStateManager.Instance.IsCurrent<PlayingState>())
            {
                foreach (AbstractEntity entity in GameStateManager.Instance.GetCurrent<PlayingState>().entities)
                {
                    foreach (AbstractStatus status in entity.statusManager.statusList)
                    {
                        modifiedEvents = status.ModifyAnyPlay(modifiedEvents, entity, sourceEntity, previewMode);
                    }

                    if (entity == sourceEntity && plannedSourceStatuses != null)
                    {
                        foreach (AbstractStatus status in plannedSourceStatuses)
                        {
                            modifiedEvents = status.ModifyAnyPlay(modifiedEvents, entity, sourceEntity, previewMode);
                        }
                    }
                }
            }
            
            // Height diff
            modifiedEvents = HeightDifferenceModifier(modifiedEvents, sourceEntity, card, previewMode, sourcePosition);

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
                if (playingState.TileTriggers.CanTrigger(sourceEntity.positionRowCol, tile))
                {
                    if (card != null)
                    {
                        modifiedEvents = tile.cardModifier.Invoke(modifiedEvents, card.Value, tileContext);
                        if (!previewMode &&
                            tile.shouldMarkAsTriggered != null &&
                            tile.shouldMarkAsTriggered.Invoke(modifiedEvents, card.Value, tileContext))
                        {
                            playingState.TileTriggers.MarkTriggered(sourceEntity.positionRowCol, tile);     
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
                    .EnemyScaling.ApplyDamage(modifiedEvents);
            }

            modifiedEvents = ApplyIncomingTileModifiers(modifiedEvents, sourceEntity, sourcePosition, previewMode);

            if (previewMode)
                modifiedEvents = ApplyIncomingStatusModifiers(modifiedEvents, sourceEntity, sourcePosition, previewMode);

            return modifiedEvents;
        }

        // Statuses on the target modify each incoming attack, knowing who made it (the attacker, or null).
        // A status that reacts to being attacked (like Mark) waits for OnCardResolved to change itself,
        // so every hit from one card is treated the same, in previews and real plays alike.
        public static List<AbstractWorldEvent> ApplyIncomingStatusModifiersForTarget(
            List<AbstractWorldEvent> eventQueue,
            Vector2Int targetPosition,
            AbstractEntity attacker,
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

            foreach (AbstractWorldEvent worldEvent in eventQueue)
            {
                if (worldEvent is not AttackWorldEvent attackEvent)
                    continue;

                foreach (AbstractStatus status in targetEntity.statusManager.statusList.ToList())
                {
                    if (status.Amount <= 0)
                        continue;

                    status.ModifyIncomingAttack(attackEvent, attacker, previewMode);
                }
            }

            return eventQueue;
        }

        private static List<AbstractWorldEvent> ApplyIncomingStatusModifiers(
            List<AbstractWorldEvent> eventQueue,
            AbstractEntity sourceEntity,
            Vector2Int? sourcePosition,
            bool previewMode)
        {
            List<AbstractWorldEvent> modifiedEvents = new List<AbstractWorldEvent>();

            foreach (AbstractWorldEvent worldEvent in eventQueue)
            {
                if (TryGetIncomingTarget(worldEvent, sourceEntity, sourcePosition, out Vector2Int targetPosition))
                {
                    modifiedEvents.AddRange(ApplyIncomingStatusModifiersForTarget(
                        new List<AbstractWorldEvent> { worldEvent },
                        targetPosition,
                        sourceEntity,
                        previewMode));
                }
                else
                {
                    modifiedEvents.Add(worldEvent);
                }
            }

            return modifiedEvents;
        }

        public static void Activate(
            List<AbstractWorldEvent> eventQueue,
            AbstractEntity sourceEntity,
            Card? card = null,
            CardStatusDatabase.CardStatus cardStatus = null,
            System.Action<WorldEventContext> onResolved = null)
        {
            ActivateResolved(
                Apply(eventQueue, sourceEntity, card, cardStatus),
                sourceEntity,
                onResolved: onResolved);
        }

        /// <summary>
        /// Resolves events whose modifiers are already applied. In a fight they go to the fight's
        /// <see cref="WorldEventRunner"/> and land over time, one action at a time: after whatever is already
        /// resolving, or right after the event landing now if that event set them off. Outside a fight they land
        /// at once. <paramref name="onResolved"/> runs once they have all landed.
        /// </summary>
        /// <returns>The play's context. In a fight its results fill in as the events land.</returns>
        public static WorldEventContext ActivateResolved(
            List<AbstractWorldEvent> eventQueue,
            AbstractEntity sourceEntity,
            WorldEventContext context = null,
            System.Action<WorldEventContext> onResolved = null)
        {
            if (TryGetRunner(out WorldEventRunner runner))
                return runner.Enqueue(eventQueue, sourceEntity, context, onResolved: onResolved).Context;

            // A caller that passes its own context (nested events) is still mid-play, so only the
            // call that created the context reports the play as resolved.
            bool ownsPlay = context == null;
            context ??= new WorldEventContext();

            if (eventQueue != null)
            {
                foreach (AbstractWorldEvent worldEvent in eventQueue)
                {
                    WorldEventResult result = worldEvent.ActivateWithResult(sourceEntity, context);
                    context.Record(result);
                }
            }

            if (ownsPlay)
                NotifyCardResolved(context);

            onResolved?.Invoke(context);
            return context;
        }

        // The fight's runner, if a fight is on.
        private static bool TryGetRunner(out WorldEventRunner runner)
        {
            runner = null;
            if (GameStateManager.Instance == null || !GameStateManager.Instance.IsCurrent<PlayingState>())
                return false;

            runner = GameStateManager.Instance.GetCurrent<PlayingState>().EventRunner;
            return runner != null;
        }

        /// <summary>
        /// Tells every status on every entity that a play has finished (see
        /// <see cref="AbstractStatus.OnCardResolved"/>). Anything that resolves a play's events
        /// without going through <see cref="ActivateResolved"/> must call this when it's done,
        /// or statuses that wait for the end of a play (like Mark) never hear about it.
        /// </summary>
        public static void NotifyCardResolved(WorldEventContext context)
        {
            if (GameStateManager.Instance == null || !GameStateManager.Instance.IsCurrent<PlayingState>())
                return;

            context ??= new WorldEventContext();
            PlayingState playingState = GameStateManager.Instance.GetCurrent<PlayingState>();

            foreach (AbstractEntity entity in playingState.GetEntities().ToList())
            {
                if (entity?.statusManager == null)
                    continue;

                foreach (AbstractStatus status in entity.statusManager.statusList.ToList())
                    status.OnCardResolved(context);
            }
        }

        private static List<AbstractWorldEvent> HeightDifferenceModifier(List<AbstractWorldEvent> eventQueue,
            AbstractEntity sourceEntity,
            Card? card,
            bool previewMode,
            Vector2Int? sourcePosition)
        {
            if (!HeightDamageModifierEnabled)
                return eventQueue;

            foreach (AbstractWorldEvent worldEvent in eventQueue)
            {
                if (worldEvent is AttackWorldEvent attackWorldEvent)
                {
                    if (sourceEntity != null)
                    {
                        if (!(TryGetIncomingTarget(attackWorldEvent, sourceEntity, sourcePosition, out Vector2Int targetPosition)))
                        {
                            continue;
                        }
                        
                        int heightDiff = HexGridManager.Instance.GetHeight(sourcePosition ?? sourceEntity.positionRowCol) 
                                         - HexGridManager.Instance.GetHeight(targetPosition);

                        if (heightDiff < 0)
                        {
                            attackWorldEvent.amount = Mathf.RoundToInt(attackWorldEvent.amount * .75f);
                        }
                        else if (heightDiff > 0)
                        {
                            attackWorldEvent.amount = Mathf.RoundToInt(attackWorldEvent.amount * 1.25f);
                        }
                    }
                }
            }

            return eventQueue;
        }

        private static List<AbstractWorldEvent> ApplyEnvironmentModifiers(
            List<AbstractWorldEvent> eventQueue,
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

        private static List<AbstractWorldEvent> ApplyIncomingTileModifiers(
            List<AbstractWorldEvent> eventQueue,
            AbstractEntity sourceEntity,
            Vector2Int? sourcePosition,
            bool previewMode)
        {
            List<AbstractWorldEvent> modifiedEvents = new List<AbstractWorldEvent>();

            foreach (AbstractWorldEvent worldEvent in eventQueue)
            {
                if (TryGetIncomingTarget(worldEvent, sourceEntity, sourcePosition, out Vector2Int targetPosition))
                {
                    modifiedEvents.AddRange(ApplyIncomingTileModifiersForTarget(
                        new List<AbstractWorldEvent> { worldEvent },
                        sourceEntity,
                        targetPosition,
                        previewMode));
                }
                else
                {
                    modifiedEvents.Add(worldEvent);
                }
            }

            return modifiedEvents;
        }

        public static List<AbstractWorldEvent> ApplyIncomingTileModifiersForTarget(
            List<AbstractWorldEvent> eventQueue,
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

        // The tile an attack lands on. A directional attack is aimed from sourcePosition when it's given,
        // otherwise from where the source stands now.
        private static bool TryGetIncomingTarget(
            AbstractWorldEvent worldEvent,
            AbstractEntity sourceEntity,
            Vector2Int? sourcePosition,
            out Vector2Int targetPosition)
        {
            targetPosition = default;

            if (worldEvent is not AttackWorldEvent attackWorldEvent)
                return false;

            if (attackWorldEvent.usePosition)
            {
                targetPosition = attackWorldEvent.position;
                return true;
            }

            if (sourceEntity is Player && attackWorldEvent.manual)
                return false;

            if (sourceEntity == null || string.IsNullOrEmpty(attackWorldEvent.direction))
                return false;

            targetPosition = HexGridManager.MoveHex(
                sourcePosition ?? sourceEntity.positionRowCol,
                attackWorldEvent.direction,
                attackWorldEvent.distance);
            return true;
        }
    }
}
