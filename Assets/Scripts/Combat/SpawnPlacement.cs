using System;
using System.Collections.Generic;
using System.Linq;
using Grid;
using UnityEngine;

namespace StateManager.Combat
{
    /// <summary>
    /// Picks the tiles a fight's player and enemies start on. Spawns painted on the board's map come first;
    /// otherwise enemies start the map's enemy distance (in steps) away from the player.
    /// </summary>
    public class SpawnPlacement
    {
        private readonly GeneratedBoard _board;
        private readonly HexGridManager _grid;
        private readonly RandomState _random;

        public SpawnPlacement(GeneratedBoard board, HexGridManager grid, RandomState random)
        {
            _board = board;
            _grid = grid;
            _random = random;
        }

        private int EnemyMinDistance => _board?.EnemyMinDistance ?? BoardMapData.DefaultEnemyMinDistance;

        private int EnemyMaxDistance => _board?.EnemyMaxDistance ?? BoardMapData.DefaultEnemyMaxDistance;

        /// <summary>Every board tile, in a stable order (by row, then column).</summary>
        public static List<Vector2Int> OrderedBoardPositions(HexGridManager grid)
        {
            return grid.BoardDictionary.Keys
                .OrderBy(p => p.x)
                .ThenBy(p => p.y)
                .ToList();
        }

        // A spawn painted on the board's map wins. Otherwise pick any tile that leaves room for every enemy to
        // start the map's enemy distance away. If no tile does, pick from the roomiest ones.
        public Vector2Int ChoosePlayerSpawn(List<Vector2Int> boardPositions, int enemyCount)
        {
            if (_board != null && _board.PlayerSpawns.Count > 0)
                return _board.PlayerSpawns[_random.Next(_board.PlayerSpawns.Count)];

            List<Vector2Int> roomiest = new();
            int mostRoom = -1;

            foreach (Vector2Int candidate in boardPositions)
            {
                Dictionary<Vector2Int, int> distances = _grid.CalculateDistanceMap(candidate, new List<Vector2Int>());
                int room = Mathf.Min(enemyCount, PaintedEnemySpots(candidate)
                    .Union(EnemySpotsInRange(boardPositions, candidate, distances))
                    .Count());

                if (room < mostRoom)
                    continue;

                if (room > mostRoom)
                {
                    roomiest.Clear();
                    mostRoom = room;
                }

                roomiest.Add(candidate);
            }

            if (roomiest.Count == 0)
                throw new Exception("The board has no tiles to start the player on.");

            if (mostRoom < enemyCount)
            {
                Debug.LogWarning($"No tile on this board has {enemyCount} tiles {EnemyMinDistance}-{EnemyMaxDistance} " +
                                 "steps away, so some enemies start outside the map's enemy distance.");
            }

            return roomiest[_random.Next(roomiest.Count)];
        }

        // Enemy spawns painted on the map come first (in painted order, or shuffled). Then, for any enemies left
        // over, tiles the map's enemy distance from the player. If the board runs out of those, the rest start
        // as close to that distance as it allows.
        public List<Vector2Int> ChooseEnemySpawns(List<Vector2Int> boardPositions, Vector2Int playerPosition,
            int enemyCount)
        {
            Dictionary<Vector2Int, int> playerDistances =
                _grid.CalculateDistanceMap(playerPosition, new List<Vector2Int>());
            List<Vector2Int> defaultSpots = EnemySpotsInRange(boardPositions, playerPosition, playerDistances)
                .OrderBy(_ => _random.Next())
                .ToList();

            List<Vector2Int> spots = PaintedEnemySpots(playerPosition).ToList();
            if (_board != null && !_board.EnemySpawnsInOrder)
                spots = spots.OrderBy(_ => _random.Next()).ToList();

            spots.AddRange(defaultSpots.Where(position => !spots.Contains(position)));

            if (spots.Count < enemyCount)
            {
                spots.AddRange(boardPositions
                    .Where(position => position != playerPosition &&
                                       !spots.Contains(position) &&
                                       playerDistances.TryGetValue(position, out int distance) && distance > 0)
                    .OrderBy(position => StepsOutsideEnemyDistance(playerDistances[position]))
                    .ThenBy(_ => _random.Next())
                    .ToList());
            }

            return spots;
        }

        private IEnumerable<Vector2Int> PaintedEnemySpots(Vector2Int playerPosition)
        {
            if (_board == null)
                return Enumerable.Empty<Vector2Int>();

            return _board.EnemySpawns.Where(position => position != playerPosition);
        }

        private IEnumerable<Vector2Int> EnemySpotsInRange(
            List<Vector2Int> boardPositions,
            Vector2Int playerPosition,
            Dictionary<Vector2Int, int> playerDistances)
        {
            return boardPositions.Where(position =>
                position != playerPosition &&
                playerDistances.TryGetValue(position, out int distance) &&
                distance >= EnemyMinDistance &&
                distance <= EnemyMaxDistance);
        }

        private int StepsOutsideEnemyDistance(int distance)
        {
            if (distance < EnemyMinDistance)
                return EnemyMinDistance - distance;

            return Mathf.Max(0, distance - EnemyMaxDistance);
        }
    }
}
