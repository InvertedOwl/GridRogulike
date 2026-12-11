using System.Collections.Generic;
using System.Linq;
using Cards.CardEvents;
using Entities;
using Serializer;
using Types.Tiles;
using UnityEngine;

namespace StateManager.Combat
{
    /// <summary>
    /// The battle tiles entities have placed on the board this fight. A battle tile belongs to the entity that
    /// placed it and fires its events when the player lands on it, until its triggers run out.
    /// </summary>
    public class BattleTileTracker
    {
        private readonly PlayingState _state;
        private readonly Dictionary<Vector2Int, BattleTileInstance> _tiles = new();

        public IReadOnlyDictionary<Vector2Int, BattleTileInstance> All => _tiles;

        public BattleTileTracker(PlayingState state)
        {
            _state = state;
        }

        public bool CanPlace(string definitionId, Vector2Int position, AbstractEntity owner, bool replaceExisting = true)
        {
            return BattleTileData.TryGet(definitionId, out _) &&
                   owner != null &&
                   owner.Health > 0 &&
                   _state.entities.Contains(owner) &&
                   _state.IsBoardHex(position) &&
                   (replaceExisting || !_tiles.ContainsKey(position));
        }

        /// <summary>Places a battle tile. A negative power uses the definition's default power.</summary>
        public bool TryPlace(
            string definitionId,
            Vector2Int position,
            AbstractEntity owner,
            int power = -1,
            bool replaceExisting = true)
        {
            if (!CanPlace(definitionId, position, owner, replaceExisting) ||
                !BattleTileData.TryGet(definitionId, out BattleTileDefinition definition))
            {
                return false;
            }

            _tiles[position] = new BattleTileInstance(
                definitionId,
                position,
                owner,
                power < 0 ? definition.DefaultPower : power,
                definition.DefaultTriggerCount);
            _state.RefreshTileIcon(position);
            return true;
        }

        public bool TryGet(Vector2Int position, out BattleTileInstance battleTile)
        {
            return _tiles.TryGetValue(position, out battleTile);
        }

        public bool Has(Vector2Int position)
        {
            return _tiles.ContainsKey(position);
        }

        public bool Remove(Vector2Int position)
        {
            if (!_tiles.Remove(position))
                return false;

            _state.RefreshTileIcon(position);
            return true;
        }

        public int RemoveOwnedBy(AbstractEntity owner)
        {
            return owner == null ? 0 : RemoveWhere(tile => tile.Owner == owner);
        }

        // Tiles whose definition says they go when their owner dies (or whose definition is gone).
        public void RemoveForDeadOwner(AbstractEntity owner)
        {
            if (owner == null)
                return;

            RemoveWhere(tile =>
                tile.Owner == owner &&
                (!BattleTileData.TryGet(tile.DefinitionId, out BattleTileDefinition definition) ||
                 definition.RemoveWhenOwnerDies));
        }

        /// <summary>Removes every tile and restores the board's own tile icons.</summary>
        public void Clear()
        {
            RemoveWhere(_ => true);
        }

        // Forgets every tile without touching icons, for a fight starting on a fresh board.
        public void Reset()
        {
            _tiles.Clear();
        }

        /// <summary>The player landed here: fire the battle tile's events, if it still has triggers.</summary>
        public void TriggerLand(Vector2Int position, AbstractEntity enteringEntity)
        {
            if (!_tiles.TryGetValue(position, out BattleTileInstance battleTile))
                return;

            if (!BattleTileData.TryGet(battleTile.DefinitionId, out BattleTileDefinition definition) ||
                battleTile.Owner == null ||
                battleTile.Owner.Health <= 0)
            {
                Remove(position);
                return;
            }

            if (!battleTile.CanTrigger)
                return;

            List<AbstractCardEvent> events = definition.CreateLandEvents(
                new BattleTileTriggerContext(_state, battleTile, enteringEntity));
            if (events.Count == 0)
                return;

            battleTile.ConsumeTrigger();
            if (!battleTile.CanTrigger)
                Remove(position);

            CardEventPipeline.Activate(events, battleTile.Owner);
        }

        /// <summary>Puts back a saved fight's tiles. Call once the fight's entities are in place.</summary>
        public void Restore(List<BattleTileSaveData> saved)
        {
            if (saved == null)
                return;

            List<AbstractEntity> entities = _state.entities;
            foreach (BattleTileSaveData saveData in saved)
            {
                if (saveData == null ||
                    saveData.ownerEntityIndex < 0 ||
                    saveData.ownerEntityIndex >= entities.Count ||
                    saveData.remainingTriggers == 0 ||
                    !BattleTileData.TryGet(saveData.definitionId, out _) ||
                    !_state.IsBoardHex(saveData.position))
                {
                    continue;
                }

                AbstractEntity owner = entities[saveData.ownerEntityIndex];
                if (owner == null || owner.Health <= 0)
                    continue;

                _tiles[saveData.position] = new BattleTileInstance(
                    saveData.definitionId,
                    saveData.position,
                    owner,
                    saveData.power,
                    saveData.remainingTriggers);
                _state.RefreshTileIcon(saveData.position);
            }
        }

        public List<BattleTileSaveData> Capture()
        {
            List<BattleTileSaveData> saveData = new List<BattleTileSaveData>();
            foreach (KeyValuePair<Vector2Int, BattleTileInstance> entry in _tiles
                         .OrderBy(entry => entry.Key.x)
                         .ThenBy(entry => entry.Key.y))
            {
                BattleTileInstance tile = entry.Value;
                int ownerIndex = _state.entities.IndexOf(tile.Owner);
                if (ownerIndex < 0 || tile.Owner == null || tile.Owner.Health <= 0)
                    continue;

                saveData.Add(new BattleTileSaveData
                {
                    position = entry.Key,
                    definitionId = tile.DefinitionId,
                    ownerEntityIndex = ownerIndex,
                    power = tile.Power,
                    remainingTriggers = tile.RemainingTriggers
                });
            }

            return saveData;
        }

        public bool TryGetIcon(Vector2Int position, out string icon)
        {
            icon = null;
            if (!_tiles.TryGetValue(position, out BattleTileInstance battleTile) ||
                !BattleTileData.TryGet(battleTile.DefinitionId, out BattleTileDefinition definition))
            {
                return false;
            }

            icon = definition.Icon;
            return true;
        }

        private int RemoveWhere(System.Func<BattleTileInstance, bool> predicate)
        {
            List<Vector2Int> positions = _tiles
                .Where(entry => predicate(entry.Value))
                .Select(entry => entry.Key)
                .ToList();

            foreach (Vector2Int position in positions)
            {
                _tiles.Remove(position);
                _state.RefreshTileIcon(position);
            }

            return positions.Count;
        }
    }
}
