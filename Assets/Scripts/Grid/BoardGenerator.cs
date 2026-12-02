using System.Collections.Generic;
using System.Linq;
using Types.Tiles;
using UnityEngine;

namespace Grid
{
    // Everything a fight needs to build its board: walkable tiles, their heights, walls and spawns.
    public sealed class GeneratedBoard
    {
        public readonly Dictionary<Vector2Int, string> Tiles = new Dictionary<Vector2Int, string>();
        public readonly Dictionary<Vector2Int, int> Heights = new Dictionary<Vector2Int, int>();
        public readonly HashSet<Vector2Int> Walls = new HashSet<Vector2Int>();
        public readonly List<Vector2Int> PlayerSpawns = new List<Vector2Int>();
        public readonly List<Vector2Int> EnemySpawns = new List<Vector2Int>();
        public bool EnemySpawnsInOrder;

        // How many steps from the player enemies without a spawn tile start.
        public int EnemyMinDistance = BoardMapData.DefaultEnemyMinDistance;
        public int EnemyMaxDistance = BoardMapData.DefaultEnemyMaxDistance;

        // The map's colors, or null when it doesn't use custom colors.
        public BoardColorScheme Colors;
    }

    public static class BoardGenerator
    {
        // Builds the board for a fight. With no map (or an empty one) this is the default
        // hexagon of plain tiles with random heights. The same seed always gives the same board.
        public static GeneratedBoard Generate(
            BoardMapData map,
            int defaultRadius,
            string defaultTileId,
            int seed,
            float noiseScale)
        {
            GeneratedBoard board = new GeneratedBoard();
            Vector2 noiseOffset = GetNoiseOffset(seed);

            if (map?.tiles == null || !map.tiles.Any(tile => tile != null && tile.kind == BoardMapTileKind.Floor))
            {
                foreach (Vector2Int position in HexGridManager.HexesInRadius(defaultRadius))
                {
                    board.Tiles[position] = defaultTileId;
                    board.Heights[position] = GetNoiseHeight(position, noiseOffset, noiseScale);
                }

                return board;
            }

            foreach (BoardMapTile tile in map.tiles)
            {
                if (tile == null)
                    continue;

                if (tile.kind == BoardMapTileKind.Wall)
                {
                    board.Walls.Add(tile.position);
                    continue;
                }

                board.Tiles[tile.position] = ResolveTileId(tile.tileId, defaultTileId);
                board.Heights[tile.position] = map.useNoiseHeights
                    ? GetNoiseHeight(tile.position, noiseOffset, noiseScale)
                    : Mathf.Clamp(tile.height, 0, BoardMapData.MaxHeight);
            }

            // A position painted as both keeps the floor.
            board.Walls.ExceptWith(board.Tiles.Keys);

            if (map.playerSpawns != null)
                board.PlayerSpawns.AddRange(map.playerSpawns.Where(board.Tiles.ContainsKey).Distinct());

            if (map.enemySpawns != null)
                board.EnemySpawns.AddRange(map.enemySpawns.Where(board.Tiles.ContainsKey).Distinct());

            board.EnemySpawnsInOrder = map.enemySpawnsInOrder;
            board.EnemyMinDistance = Mathf.Max(1, map.enemyMinDistance);
            board.EnemyMaxDistance = Mathf.Max(board.EnemyMinDistance, map.enemyMaxDistance);
            board.Colors = map.colors != null && map.colors.enabled ? map.colors : null;
            return board;
        }

        private static string ResolveTileId(string tileId, string defaultTileId)
        {
            if (string.IsNullOrWhiteSpace(tileId))
                return defaultTileId;

            if (TileData.tiles.ContainsKey(tileId) && tileId != HexGridManager.WallTileId)
                return tileId;

            Debug.LogWarning($"Board map uses unknown tile type '{tileId}'. Using '{defaultTileId}' instead.");
            return defaultTileId;
        }

        private static Vector2 GetNoiseOffset(int seed)
        {
            RandomState noiseOffsetRandom = new RandomState(seed);
            return new Vector2(
                (float)noiseOffsetRandom.NextDouble() * 10000f,
                (float)noiseOffsetRandom.NextDouble() * 10000f);
        }

        private static int GetNoiseHeight(Vector2Int position, Vector2 noiseOffset, float noiseScale)
        {
            Vector2 center = HexGridManager.GetHexCenter(position.x, position.y);
            float noise = Mathf.PerlinNoise(
                center.x * noiseScale + noiseOffset.x,
                center.y * noiseScale + noiseOffset.y);
            return Mathf.Min(BoardMapData.MaxHeight, Mathf.FloorToInt(noise * 3f));
        }
    }
}
