using System.Collections.Generic;
using Cards.CardEvents;
using Entities;
using Grid;
using Types.Tiles;
using UnityEngine;
using Util;

namespace StateManager.Combat
{
    /// <summary>
    /// Fires a tile's own events when the player starts a turn on it, ends a turn on it, or lands on it, and
    /// enforces tiles that only trigger once per turn or once per combat. Used-up tiles are dimmed.
    /// </summary>
    public class TileTriggerTracker
    {
        private readonly float _disabledTileOpacity;
        private readonly HashSet<Vector2Int> _usedThisTurn = new();
        private readonly HashSet<Vector2Int> _usedThisCombat = new();

        public TileTriggerTracker(float disabledTileOpacity)
        {
            _disabledTileOpacity = disabledTileOpacity;
        }

        public void ResetForCombat()
        {
            _usedThisTurn.Clear();
            _usedThisCombat.Clear();
            RefreshAllDimming();
        }

        public void ResetForTurn()
        {
            _usedThisTurn.Clear();
            RefreshAllDimming();
        }

        /// <summary>Fires the tile's events for this moment, if the player is the one on it.</summary>
        public void TriggerPlayerTile(Vector2Int position, AbstractEntity entity, TriggerEventTime time)
        {
            if (entity == null || entity.entityType != EntityType.Player)
                return;

            string tileId = HexGridManager.Instance.HexType(position);
            if (!TileData.tiles.TryGetValue(tileId, out TileEntry tile) ||
                !CanTrigger(position, tile) ||
                !tile.triggerEvents.ContainsKey(time))
            {
                return;
            }

            MarkTriggered(position, tile);
            TileContext context = new TileContext(position, tileId, entity, false);
            CardEventPipeline.Activate(tile.triggerEvents[time].Invoke(context), entity);
        }

        public bool CanTrigger(Vector2Int position, TileEntry tile)
        {
            return !IsUsedUp(position, tile);
        }

        public void MarkTriggered(Vector2Int position, TileEntry tile)
        {
            if (tile.triggerLimit == TileTriggerLimit.OncePerTurn)
                _usedThisTurn.Add(position);
            else if (tile.triggerLimit == TileTriggerLimit.OncePerCombat)
                _usedThisCombat.Add(position);
            else
                return;

            RefreshDimming(position);
        }

        private bool IsUsedUp(Vector2Int position, TileEntry tile)
        {
            return tile.triggerLimit switch
            {
                TileTriggerLimit.OncePerTurn => _usedThisTurn.Contains(position),
                TileTriggerLimit.OncePerCombat => _usedThisCombat.Contains(position),
                _ => false
            };
        }

        private void RefreshAllDimming()
        {
            if (HexGridManager.Instance == null)
                return;

            foreach (Vector2Int position in HexGridManager.Instance.BoardDictionary.Keys)
                RefreshDimming(position);
        }

        private void RefreshDimming(Vector2Int position)
        {
            if (HexGridManager.Instance == null ||
                !HexGridManager.Instance.BoardDictionary.ContainsKey(position) ||
                !HexGridManager.Instance._hexObjects.TryGetValue(position, out GameObject hexObject) ||
                hexObject == null)
            {
                return;
            }

            GOList goList = hexObject.GetComponent<GOList>();
            if (goList == null)
                goList = hexObject.GetComponentInChildren<GOList>(true);

            if (goList == null || !goList.HasValue("Disable"))
                return;

            GameObject disableObject = goList.GetValue("Disable");
            if (disableObject == null)
                return;

            EaseColor easeColor = disableObject.GetComponent<EaseColor>();
            if (easeColor == null)
                easeColor = disableObject.GetComponentInChildren<EaseColor>(true);

            if (easeColor == null)
                return;

            disableObject.SetActive(true);
            bool usedUp = TileData.tiles.TryGetValue(HexGridManager.Instance.HexType(position), out TileEntry tile) &&
                          IsUsedUp(position, tile);
            Color color = easeColor.targetColor;
            color.a = usedUp ? _disabledTileOpacity : 0f;
            easeColor.SendToColor(color);
        }
    }
}
