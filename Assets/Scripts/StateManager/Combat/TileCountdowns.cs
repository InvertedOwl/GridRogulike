using System.Collections.Generic;
using System.Linq;
using Grid;
using Serializer;
using Types.Tiles;
using UnityEngine;

namespace StateManager.Combat
{
    /// <summary>
    /// Counts down tiles that have a countdown effect, one step at the end of each player turn, and explodes
    /// them when they reach zero. The turn after exploding, a tile shows its inactive icon for good.
    /// </summary>
    public class TileCountdowns
    {
        private class Countdown
        {
            public int turnsRemaining;
            public bool exploded;
            public bool iconCleared;
        }

        private readonly PlayingState _state;
        private readonly Dictionary<Vector2Int, Countdown> _countdowns = new();

        public TileCountdowns(PlayingState state)
        {
            _state = state;
        }

        /// <summary>
        /// Starts this fight's countdowns: from a save when there is one, and fresh for any countdown tile the
        /// save doesn't cover.
        /// </summary>
        public void Restore(List<TileCountdownSaveData> saved)
        {
            _countdowns.Clear();

            if (saved != null)
            {
                foreach (TileCountdownSaveData saveData in saved)
                {
                    if (!TryGetEffect(saveData.position, out _))
                        continue;

                    _countdowns[saveData.position] = new Countdown
                    {
                        turnsRemaining = saveData.turnsRemaining,
                        exploded = saveData.exploded,
                        iconCleared = saveData.iconCleared
                    };
                }
            }

            Synchronize();
            foreach (Vector2Int position in _countdowns.Keys.ToList())
                _state.RefreshTileIcon(position);
        }

        public void Tick()
        {
            Synchronize();

            foreach (Vector2Int position in _countdowns.Keys.ToList())
            {
                if (!TryGetEffect(position, out TileCountdownEffect effect) ||
                    !_countdowns.TryGetValue(position, out Countdown countdown) ||
                    countdown.iconCleared)
                {
                    continue;
                }

                if (countdown.exploded)
                {
                    countdown.iconCleared = true;
                }
                else if (--countdown.turnsRemaining <= 0)
                {
                    countdown.turnsRemaining = 0;
                    countdown.exploded = true;
                    PlayExplosionFx(position);
                    _state.DamageEntities(position, effect.explosionDamage, null);
                }

                _state.RefreshTileIcon(position);
            }
        }

        public List<TileCountdownSaveData> Capture()
        {
            Synchronize();

            return _countdowns.Select(entry => new TileCountdownSaveData
            {
                position = entry.Key,
                turnsRemaining = entry.Value.turnsRemaining,
                exploded = entry.Value.exploded,
                iconCleared = entry.Value.iconCleared
            }).ToList();
        }

        public bool TryGetIcon(Vector2Int position, out string icon)
        {
            icon = null;
            if (!TryGetEffect(position, out TileCountdownEffect effect) ||
                !_countdowns.TryGetValue(position, out Countdown countdown))
            {
                return false;
            }

            icon = countdown.iconCleared
                ? effect.inactiveIcon
                : countdown.exploded
                    ? effect.explosionIcon
                    : effect.IconForTurnsRemaining(countdown.turnsRemaining);
            return true;
        }

        // Drops countdowns whose tile no longer has the effect, and starts one for every tile that does.
        private void Synchronize()
        {
            if (HexGridManager.Instance == null)
                return;

            foreach (Vector2Int stale in _countdowns.Keys.Where(position => !TryGetEffect(position, out _)).ToList())
                _countdowns.Remove(stale);

            foreach (KeyValuePair<Vector2Int, string> boardTile in HexGridManager.Instance.BoardDictionary)
            {
                if (_countdowns.ContainsKey(boardTile.Key) ||
                    !TileData.tiles.TryGetValue(boardTile.Value, out TileEntry tile) ||
                    tile.countdownEffect == null)
                {
                    continue;
                }

                _countdowns[boardTile.Key] = new Countdown { turnsRemaining = tile.countdownEffect.startTurns };
            }
        }

        private static bool TryGetEffect(Vector2Int position, out TileCountdownEffect effect)
        {
            effect = null;

            if (HexGridManager.Instance == null ||
                !HexGridManager.Instance.BoardDictionary.TryGetValue(position, out string tileId) ||
                !TileData.tiles.TryGetValue(tileId, out TileEntry tile))
            {
                return false;
            }

            effect = tile.countdownEffect;
            return effect != null;
        }

        private static void PlayExplosionFx(Vector2Int position)
        {
            if (FXManager.Instance == null)
                return;

            Vector3 spawnPosition = HexGridManager.GetHexCenter(position.x, position.y);
            if (HexGridManager.Instance != null &&
                HexGridManager.Instance._hexObjects.TryGetValue(position, out GameObject hexObject) &&
                hexObject != null)
            {
                spawnPosition = hexObject.transform.position;
            }

            FXManager.Instance.TryPlay("NukeExplosionFire", spawnPosition);
        }
    }
}
