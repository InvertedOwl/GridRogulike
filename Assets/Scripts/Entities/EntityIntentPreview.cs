using System.Collections.Generic;
using Cards;
using Cards.Actions;
using WorldEvents;
using Grid;
using Types.Statuses;
using UnityEngine;

namespace Entities
{
    /// <summary>
    /// Shows what an entity plans to do on its turn: an arrow for each planned attack and move, and a warning
    /// on each tile it will hit. Arrows only show while the entity (or, for enemies, the arrow's tile) is hovered.
    /// </summary>
    public class EntityIntentPreview
    {
        private readonly AbstractEntity _entity;
        private readonly List<string> _arrowIds = new List<string>();
        private readonly Dictionary<string, Vector2Int> _arrowTargets = new Dictionary<string, Vector2Int>();
        private readonly Dictionary<int, List<string>> _arrowIdsByActionIndex = new Dictionary<int, List<string>>();

        public bool HasArrows => _arrowIds.Count > 0;

        public EntityIntentPreview(AbstractEntity entity)
        {
            _entity = entity;
        }

        /// <summary>Replaces the preview with one for these planned actions.</summary>
        public void Show(List<AbstractAction> actions)
        {
            ClearAll();

            // A status the entity plans to give itself (like a buff) changes its later actions' numbers.
            List<AbstractStatus> plannedSelfStatuses = new List<AbstractStatus>();

            for (int actionIndex = 0; actionIndex < actions.Count; actionIndex++)
            {
                AbstractAction action = actions[actionIndex];
                Vector2Int source = _entity.positionRowCol;
                if (_entity.behavior != null &&
                    _entity.behavior.TryGetPlannedActionSource(action, out Vector2Int plannedSource))
                {
                    source = plannedSource;
                }

                List<AbstractWorldEvent> events = _entity.ModifyEvents(
                    action.Activate(CardPlayContext.ForEntity(_entity, previewMode: true)),
                    previewMode: true,
                    sourcePosition: source);
                foreach (AbstractStatus plannedSelfStatus in plannedSelfStatuses)
                    events = plannedSelfStatus.Modify(events, previewMode: true);

                foreach (AbstractWorldEvent worldEvent in events)
                {
                    if (worldEvent.PreviewSourceActionIndex < 0)
                        worldEvent.PreviewSourceActionIndex = actionIndex;

                    if (worldEvent is ApplyStatusToEntityWorldEvent applyStatus &&
                        applyStatus.target == _entity &&
                        applyStatus.status != null)
                    {
                        plannedSelfStatuses.Add(applyStatus.status);
                    }

                    ShowEventOnTile(worldEvent, actionIndex, source);
                }
            }
        }

        public void ClearAll()
        {
            foreach (string arrowId in _arrowIds)
                SpriteArrowManager.Instance.DestroyArrow(arrowId);

            _arrowIds.Clear();
            _arrowTargets.Clear();
            _arrowIdsByActionIndex.Clear();

            foreach (Vector2Int position in HexGridManager.Instance._hexObjects.Keys)
                HexGridManager.Instance.GetWorldHexObject(position).GetComponent<HexPreviewHandler>().RemoveEventsForEntity(_entity);
        }

        /// <summary>Clears one planned action's preview, once it has happened (or can't).</summary>
        public void ClearAction(int actionIndex)
        {
            if (_arrowIdsByActionIndex.TryGetValue(actionIndex, out List<string> actionArrowIds))
            {
                foreach (string arrowId in actionArrowIds)
                {
                    SpriteArrowManager.Instance.DestroyArrow(arrowId);
                    _arrowIds.Remove(arrowId);
                    _arrowTargets.Remove(arrowId);
                }

                _arrowIdsByActionIndex.Remove(actionIndex);
            }

            foreach (Vector2Int position in HexGridManager.Instance._hexObjects.Keys)
            {
                HexGridManager.Instance.GetWorldHexObject(position)
                    .GetComponent<HexPreviewHandler>()
                    .RemoveEventsForEntityAction(_entity, actionIndex);
            }
        }

        /// <summary>
        /// Shows each arrow while its entity is hovered. An enemy's arrow also shows while its target tile is
        /// hovered; an entity that hides its plan until hovered only shows them while it is.
        /// </summary>
        public void UpdateArrowVisibility(bool entityHovered, bool hidesPlanUntilHovered)
        {
            if (_arrowIds.Count == 0 || SpriteArrowManager.Instance == null)
                return;

            foreach (string arrowId in _arrowIds)
            {
                bool visible = entityHovered ||
                               (!hidesPlanUntilHovered &&
                                _arrowTargets.TryGetValue(arrowId, out Vector2Int target) &&
                                _entity.IsMouseOverHex(target));

                SpriteArrowManager.Instance.SetEnemyPreviewArrowVisible(arrowId, visible);
            }
        }

        // An attack or move lands on a tile: warn on the tile and draw an arrow to it.
        private void ShowEventOnTile(AbstractWorldEvent worldEvent, int actionIndex, Vector2Int source)
        {
            Vector2Int target;
            if (worldEvent is AttackWorldEvent attack)
            {
                target = attack.usePosition
                    ? attack.position
                    : HexGridManager.MoveHex(source, attack.direction, attack.distance);
            }
            else if (worldEvent is MoveWorldEvent move)
            {
                target = HexGridManager.MoveHex(source, move.direction, move.distance);
            }
            else
            {
                return;
            }

            if (!HexGridManager.Instance.GetAllGridPositions().Contains(target))
                return;

            HexGridManager.Instance.GetWorldHexObject(target).GetComponent<HexPreviewHandler>()
                .AddPreviewEvent(_entity, worldEvent);

            if (worldEvent is AttackWorldEvent attackEvent)
                AddArrow(actionIndex, source, target, SpriteArrowManager.ArrowKind.Attack, "AttackIcon", attackEvent.amount);
            else
                AddArrow(actionIndex, source, target, SpriteArrowManager.ArrowKind.Move, "", 0);
        }

        private void AddArrow(
            int actionIndex,
            Vector2Int tail,
            Vector2Int head,
            SpriteArrowManager.ArrowKind kind,
            string icon,
            int amount)
        {
            if (SpriteArrowManager.Instance == null)
                return;

            // Move arrows run along the hex floor; attack arrows come out of the body.
            string arrowId = SpriteArrowManager.Instance.CreateArrow(
                kind == SpriteArrowManager.ArrowKind.Move ? SpriteArrowManager.TileCenter(tail) : _entity.ArrowOrigin(tail),
                SpriteArrowManager.TileCenter(head),
                kind,
                icon,
                amount,
                enemyPreview: true);

            _arrowIds.Add(arrowId);
            _arrowTargets[arrowId] = head;
            if (!_arrowIdsByActionIndex.TryGetValue(actionIndex, out List<string> actionArrowIds))
            {
                actionArrowIds = new List<string>();
                _arrowIdsByActionIndex[actionIndex] = actionArrowIds;
            }

            actionArrowIds.Add(arrowId);
        }
    }
}
